using System.Collections.Generic;
using System.Diagnostics;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.LowLevel;
using UnityEngine.PlayerLoop;

namespace Aralik
{
    /// <summary>Cheap clocks and counters that also work in the released game. Feeds the performance display and the long tests.</summary>
    public static class Perf
    {
        public enum Part { Ai, Fear, Net, Visibility, Physics, Interface }

        const int Parts = 6;
        static readonly long[] spent = new long[Parts];
        static readonly long[] started = new long[Parts];
        static readonly double ToMs = 1000.0 / Stopwatch.Frequency;
        static readonly float[] shown = new float[Parts];

        static ProfilerRecorder draws, passes, triangles, used, reserved, managed, graphics;
        static readonly FrameTiming[] timing = new FrameTiming[1];
        static double cpuSum, gpuSum;
        static int cpuCount, gpuCount;
        static readonly List<float> frames = new List<float>(4096);
        static bool ready, wrapped, sampleForTest;
        static ProfilerRecorder gcAlloc;
        public static long AllocBytes => ready && gcAlloc.Valid ? gcAlloc.LastValue : -1;

        public static void Configure()
        {
            bool want = sampleForTest || Settings.Data.showPerformance;
            if (want == ready) return;
            if (want) Enable();
            else Stop();
        }

        public static void Stop()
        {
            if (!ready) return;
            ready = false;
            draws.Dispose(); passes.Dispose(); triangles.Dispose(); used.Dispose(); reserved.Dispose();
            managed.Dispose(); graphics.Dispose(); gcAlloc.Dispose();
            frames.Clear(); cpuCount = gpuCount = 0; cpuSum = gpuSum = 0;
            System.Array.Clear(spent, 0, spent.Length);
        }

        public static void Start()
        {
            sampleForTest = Launch.Has("soak") || Launch.Has("soaklog");
            Configure();
        }

        static void Enable()
        {
            if (ready)
            {
                return;
            }
            ready = true;
            draws = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count");
            passes = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count");
            triangles = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
            used = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "Total Used Memory");
            reserved = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "System Used Memory");
            managed = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Used Memory");
            graphics = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "Gfx Used Memory");
            gcAlloc = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");
            if (!wrapped)
            {
                WrapPhysics();
                wrapped = true;
            }
        }

        public static void Begin(Part part) { if (ready) started[(int)part] = Stopwatch.GetTimestamp(); }
        public static void End(Part part) { if (ready) spent[(int)part] += Stopwatch.GetTimestamp() - started[(int)part]; }

        /// <summary>Physics has no callback of its own in a released game, so two tiny steps are put around it.</summary>
        static void WrapPhysics()
        {
            PlayerLoopSystem loop = PlayerLoop.GetCurrentPlayerLoop();
            for (int i = 0; i < loop.subSystemList.Length; i++)
            {
                if (loop.subSystemList[i].type != typeof(FixedUpdate))
                {
                    continue;
                }
                var steps = new List<PlayerLoopSystem>();
                foreach (PlayerLoopSystem step in loop.subSystemList[i].subSystemList)
                {
                    bool physics = step.type == typeof(FixedUpdate.PhysicsFixedUpdate);
                    if (physics)
                    {
                        steps.Add(new PlayerLoopSystem { type = typeof(Perf), updateDelegate = () => Begin(Part.Physics) });
                    }
                    steps.Add(step);
                    if (physics)
                    {
                        steps.Add(new PlayerLoopSystem { type = typeof(Perf), updateDelegate = () => End(Part.Physics) });
                    }
                }
                loop.subSystemList[i].subSystemList = steps.ToArray();
            }
            PlayerLoop.SetPlayerLoop(loop);
        }

        /// <summary>Called once per frame.</summary>
        public static void Frame()
        {
            Configure();
            if (!ready) return;
            if (frames.Count >= 60000)
            {
                frames.Clear();     // nobody is reading
            }
            frames.Add(Time.unscaledDeltaTime * 1000f);
            FrameTimingManager.CaptureFrameTimings();
            if (FrameTimingManager.GetLatestTimings(1, timing) == 0)
            {
                return;
            }
            double cpu = System.Math.Max(timing[0].cpuMainThreadFrameTime - timing[0].cpuMainThreadPresentWaitTime, timing[0].cpuRenderThreadFrameTime);
            if (cpu > 0.0)
            {
                cpuSum += cpu;
                cpuCount++;
            }
            if (timing[0].gpuFrameTime > 0.0)
            {
                gpuSum += timing[0].gpuFrameTime;
                gpuCount++;
            }
        }

        public struct Reading
        {
            public int frames;
            public float fps, low, worst;               // frames per second, mean of the slowest 1 %, slowest frame in ms
            public float cpu, gpu;                      // ms
            public long draws, passes, triangles;
            public float usedMb, systemMb, managedMb, graphicsMb;
            public float ai, fear, net, visibility, physics, ui;    // ms per frame
        }

        static float Take(Part part, int count)
        {
            float value = (float)(spent[(int)part] * ToMs / count);
            spent[(int)part] = 0;
            shown[(int)part] = value;
            return value;
        }

        /// <summary>Everything since the last call.</summary>
        public static Reading Read()
        {
            var r = new Reading { frames = frames.Count };
            int count = Mathf.Max(1, frames.Count);
            float sum = 0f;
            foreach (float f in frames)
            {
                sum += f;
            }
            frames.Sort();
            float tail = 0f;
            int slow = Mathf.Max(1, frames.Count / 100);
            for (int i = Mathf.Max(0, frames.Count - slow); i < frames.Count; i++)
            {
                tail += frames[i];
            }
            r.fps = sum > 0f ? 1000f * frames.Count / sum : 0f;
            r.low = tail > 0f ? 1000f * slow / tail : 0f;
            r.worst = frames.Count > 0 ? frames[frames.Count - 1] : 0f;
            frames.Clear();
            r.cpu = cpuCount > 0 ? (float)(cpuSum / cpuCount) : 0f;
            r.gpu = gpuCount > 0 ? (float)(gpuSum / gpuCount) : 0f;
            cpuSum = gpuSum = 0.0;
            cpuCount = gpuCount = 0;
            r.draws = draws.Valid ? draws.LastValue : -1;
            r.passes = passes.Valid ? passes.LastValue : -1;
            r.triangles = triangles.Valid ? triangles.LastValue : -1;
            const float mb = 1f / (1024f * 1024f);
            r.usedMb = used.Valid ? used.LastValue * mb : -1f;
            r.systemMb = reserved.Valid ? reserved.LastValue * mb : -1f;
            r.managedMb = managed.Valid ? managed.LastValue * mb : System.GC.GetTotalMemory(false) * mb;
            r.graphicsMb = graphics.Valid ? graphics.LastValue * mb : -1f;
            r.ai = Take(Part.Ai, count);
            r.fear = Take(Part.Fear, count);
            r.net = Take(Part.Net, count);
            r.visibility = Take(Part.Visibility, count);
            r.physics = Take(Part.Physics, count);
            r.ui = Take(Part.Interface, count);
            return r;
        }
    }
}
