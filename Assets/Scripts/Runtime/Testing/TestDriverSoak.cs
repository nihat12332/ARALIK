using System.Collections;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace Aralik
{
    /// <summary>Tests that run for a long time and write down what the game costs every ten seconds.</summary>
    public sealed partial class TestDriver
    {
        StreamWriter soakFile;

        /// <summary>Counts what could pile up. Slow, so it happens once a minute and outside of the frame statistics.</summary>
        static string Objects()
        {
            GameObject[] things = FindObjectsByType<GameObject>(FindObjectsInactive.Include);
            AudioSource[] sounds = FindObjectsByType<AudioSource>(FindObjectsInactive.Include);
            int playing = 0;
            foreach (AudioSource source in sounds)
            {
                playing += source.isPlaying ? 1 : 0;
            }
            ParticleSystem[] effects = FindObjectsByType<ParticleSystem>(FindObjectsInactive.Include);
            int particles = 0;
            foreach (ParticleSystem system in effects)
            {
                particles += system.particleCount;
            }
            Light[] lights = FindObjectsByType<Light>(FindObjectsInactive.Exclude);
            return string.Format(CultureInfo.InvariantCulture, "{0},{1},{2},{3},{4},{5},{6},{7},{8},{9}",
                things.Length, sounds.Length, playing, effects.Length, particles, lights.Length,
                Resources.FindObjectsOfTypeAll<Material>().Length, Resources.FindObjectsOfTypeAll<Mesh>().Length,
                Resources.FindObjectsOfTypeAll<Texture>().Length, Resources.FindObjectsOfTypeAll<RenderTexture>().Length);
        }

        // Wall-clock co-op endurance test: both real players run their usual networking, AI and voice.
        IEnumerator NetSoak(bool host, int expected)
        {
            yield return WaitFor(() => Game.I.phase == Game.Phase.Playing && Net.Started, 150f, "soak join");
            if (failed) yield break;
            int serial = -1;
            int transitions = 0;
            int intervals = 0;
            bool driftChecked = false;
            float start = Time.realtimeSinceStartup;
            float length = Mathf.Max(30f, Launch.Float("netsoak", 60f) * 60f);
            float leg = Mathf.Max(30f, Launch.Float("leg", 480f));
            float next = start + leg;
            // Clients finish first, so a graceful host close does not falsify their last sample.
            float stop = start + length + (host ? 12f : 0f);
            while (Time.realtimeSinceStartup < stop)
            {
                if (Net == null || !Net.Ready) { failed = true; Write("SOAK lost session"); yield break; }
                if (Game.I.phase == Game.Phase.Playing && Net.Started && Player != null)
                {
                    if (serial != Net.levelSerial)
                    {
                        serial = Net.levelSerial;
                        Take(Player, true);
                        Write($"SOAK serial {serial} biome {Net.run.biome} map {WorldHash()}");
                        transitions++;
                    }
                    // Test-only: deliberately straddle a position-check rounding boundary.
                    // Real event, real reliable serialization, no local imitation on the client.
                    if (host && Launch.Has("checkdrift") && !driftChecked && Time.realtimeSinceStartup > start + 7f)
                    {
                        var world = LevelRuntime.Current;
                        int index = world.level.props.FindIndex(prop => (prop.flags & PropDef.Drift) != 0);
                        if (index < 0) index = world.level.props.Count - 1;
                        if (index < 0) { failed = true; Write("DRIFT missing test prop"); yield break; }
                        Vector3 from = world.props.PositionOf(index);
                        Vector3 wanted = new Vector3(Mathf.Floor(from.x) + 0.067f, from.y, Mathf.Floor(from.z) + 0.187f);
                        Net.Event(WorldEvent.Drift, index, 716, wanted);
                        Vector3 actual = world.props.PositionOf(index);
                        Vector3 wire = NetWriter.WirePosition(wanted);
                        bool exact = actual.x.Equals(wire.x) && actual.z.Equals(wire.z);
                        Write($"DRIFT wire_match={exact} index={index}");
                        failed |= !exact;
                        driftChecked = true;
                    }
                    Player.yaw += Time.deltaTime * 16f;
                    Player.botMove = new Vector2(0f, Mathf.Sin(Net.Now * 0.23f));
                    if (host && Time.realtimeSinceStartup >= next && Time.realtimeSinceStartup < stop - 25f)
                    {
                        next += leg;
                        Net.run.biome = (Biome)(((int)Net.run.biome + 1) % 8);
                        Net.run.seed = (ulong)(1987 + transitions);
                        Net.LoadLevel();
                    }
                    if (Time.realtimeSinceStartup > start + 10f * intervals)
                    {
                        if (Time.realtimeSinceStartup < start + length - 2f && Net.ConnectedCount < expected) failed = true;
                        intervals++;
                    }
                }
                yield return null;
            }
            Write($"SOAK end seconds {Time.realtimeSinceStartup-start:F0} levels {transitions} intervals {intervals} voices {Game.I.voice.received}");
            if (host && Launch.Has("checkdrift")) failed |= !driftChecked;
            failed |= intervals < length / 15f || transitions < Mathf.Max(1, Mathf.FloorToInt(length / leg) - 1);
        }

        IEnumerator Sampler()
        {
            string name = Launch.Text("name", "solo");
            soakFile = new StreamWriter(Path.Combine(folder, $"soak_{name}.csv"), false, new UTF8Encoding(false)) { AutoFlush = true };
            soakFile.WriteLine("s,phase,level,serial,fps,low1,worst_ms,cpu_ms,gpu_ms,draws,setpass,tris,used_mb,system_mb,managed_mb,gfx_mb,gc,ai_ms,fear_ms,net_ms,vis_ms,phys_ms,ui_ms,creatures,players,kb_in,kb_out,"
                + "objects,sources,playing,systems,particles,lights,materials,meshes,textures,rendertextures,gc_alloc_last_frame_bytes");
            Perf.Read();
            int minute = 0;
            float next = Time.realtimeSinceStartup + 10f;
            while (true)
            {
                if (Time.realtimeSinceStartup < next)
                {
                    yield return null;
                    continue;
                }
                next += 10f;
                Perf.Reading r = Perf.Read();
                Session session = Game.I.session;
                var text = new StringBuilder();
                text.AppendFormat(CultureInfo.InvariantCulture, "{0:F0},{1},{2},{3},{4:F1},{5:F1},{6:F1},{7:F2},{8:F2},{9},{10},{11},{12:F0},{13:F0},{14:F1},{15:F0},{16},",
                    Time.realtimeSinceStartup, Game.I.phase, session != null ? (int)session.run.biome + 1 : 0, session != null ? session.levelSerial : 0,
                    r.fps, r.low, r.worst, r.cpu, r.gpu, r.draws, r.passes, r.triangles, r.usedMb, r.systemMb, r.managedMb, r.graphicsMb, System.GC.CollectionCount(0));
                text.AppendFormat(CultureInfo.InvariantCulture, "{0:F3},{1:F3},{2:F3},{3:F3},{4:F3},{5:F3},{6},{7},{8},{9},",
                    r.ai, r.fear, r.net, r.visibility, r.physics, r.ui, Game.I.creatures.Count, session != null ? session.ConnectedCount : 0,
                    session != null ? session.bytesIn / 1024 : 0, session != null ? session.bytesOut / 1024 : 0);
                bool full = minute-- <= 0;
                if (full)
                {
                    minute = 5;
                }
                text.Append(full ? Objects() : ",,,,,,,,,");
                soakFile.WriteLine(text.Append(',').Append(Perf.AllocBytes).ToString());
                if (full)
                {
                    yield return null;
                    Perf.Read();        // the count itself must not show up in the numbers
                }
            }
        }

        /// <summary>
        /// menu: stays in the main menu. level: one level the whole time. cycle: level after level with a death, a retry and the menu in between.
        /// </summary>
        IEnumerator Soak()
        {
            float end = Time.realtimeSinceStartup + Launch.Float("soak", 60f) * 60f;
            string mode = Launch.Text("soakmode", "level");
            float leg = Launch.Float("leg", 150f);
            StartCoroutine(Sampler());
            if (mode == "menu")
            {
                Game.I.ToMenu();
                while (Time.realtimeSinceStartup < end)
                {
                    yield return null;
                }
                yield break;
            }
            int level = Launch.Int("level", 1) - 1;
            int round = 0;
            while (Time.realtimeSinceStartup < end)
            {
                RunInfo run = Launch.NewRun((Biome)level, Launch.Int("difficulty", 1), false);
                run.seed = (ulong)(1987 + round);
                Game.I.StartAlone(run);
                yield return WaitFor(() => Game.I.phase == Game.Phase.Playing, 120f, "soak level");
                if (failed)
                {
                    yield break;
                }
                Take(Player, true);
                Write($"round {round} level {level + 1}");
                float stop = mode == "cycle" ? Mathf.Min(end, Time.realtimeSinceStartup + leg) : end;
                yield return Tour(stop - Time.realtimeSinceStartup);
                Player.botMove = Vector2.zero;
                if (mode != "cycle")
                {
                    continue;
                }
                // die, start the level again, leave to the menu
                Player.Invulnerable = false;
                float limit = Time.realtimeSinceStartup + 60f;
                while (Game.I.phase == Game.Phase.Playing && Time.realtimeSinceStartup < limit)
                {
                    Player.Hurt(60f, HurtKind.Creature, Player.Feet);
                    yield return new WaitForSeconds(0.5f);
                }
                Write($"died: {Game.I.phase}");
                yield return new WaitForSeconds(3f);
                Game.I.Retry();
                yield return WaitFor(() => Game.I.phase == Game.Phase.Playing, 120f, "retry");
                if (failed)
                {
                    yield break;
                }
                yield return new WaitForSeconds(6f);
                Game.I.ToMenu();
                yield return new WaitForSeconds(24f);
                round++;
                level = (level + 1) % 8;
            }
        }

        /// <summary>Pictures of every creature inside a level: standing, walking and running past the camera.</summary>
        IEnumerator Parade()
        {
            int level = Launch.Int("level", 1) - 1;
            RunInfo run = Launch.NewRun((Biome)level, 1, false);
            run.seed = 1987;
            Game.I.StartAlone(run);
            yield return WaitFor(() => Game.I.phase == Game.Phase.Playing, 120f, "parade level");
            if (failed)
            {
                yield break;
            }
            Take(Player, true);
            yield return new WaitForSeconds(6f);
            Net.logic.creatures.list.Clear();
            Vector3 spot = Player.Feet;
            float best = 0f;
            var random = new System.Random(2);
            for (int i = 0; i < 60; i++)
            {
                if (!LevelRuntime.Current.nav.RandomPoint(random, LevelRuntime.Current.level.start, 2f, 60f, out Vector3 point))
                {
                    continue;
                }
                float yaw = Longest(point);
                float reach = Physics.Raycast(point + Vector3.up * 1.2f, Quaternion.Euler(0f, yaw, 0f) * Vector3.forward, out RaycastHit hit, 40f, LocalPlayer.Solid) ? hit.distance : 40f;
                float light = LevelRuntime.Current.Brightness(point + Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * 4f + Vector3.up);
                if (reach > 9f && light + Mathf.Min(reach, 16f) * 0.03f > best)
                {
                    best = light + Mathf.Min(reach, 16f) * 0.03f;
                    spot = point;
                }
            }
            Player.Teleport(spot, Longest(spot));
            Player.pitch = 2f;
            yield return new WaitForSeconds(2f);
            Vector3 ahead = Quaternion.Euler(0f, Player.yaw, 0f) * Vector3.forward;
            Vector3 side = Quaternion.Euler(0f, Player.yaw, 0f) * Vector3.right;
            int id = 200;
            for (int k = 0; k < CreatureKinds.Count; k++)
            {
                string kind = CreatureKinds.NameOf(k);
                if (kind == "esik" || (Launch.Has("only") && Launch.Text("only", "") != kind))
                {
                    continue;
                }
                CreatureView view = CreatureView.Create(id, kind, LevelRuntime.Current);
                Game.I.creatures[id] = view;
                id++;
                for (int pose = 0; pose < 4; pose++)
                {
                    // 0 stands and looks, 1 walks towards the camera, 2 runs, 3 strikes
                    float speed = pose == 1 ? 1.2f : pose == 2 ? 4.2f : 0f;
                    float from = pose == 1 ? 6.5f : pose == 2 ? 9.5f : pose == 3 ? 2.2f : 3.1f;
                    float length = pose == 2 ? 1.5f : 2.4f;
                    float begin = Net.Now;
                    float shown = Time.time + length;
                    bool cued = false;
                    while (Time.time < shown)
                    {
                        float at = from - (Net.Now - begin) * speed;
                        Vector3 place = spot + ahead * at + side * (pose == 0 ? 0.35f : 0f);
                        place.y = LevelRuntime.Current.level.FloorAt(place);
                        view.Push(Net.Now, place, Player.yaw + 180f, pose == 2 ? Mood.Chase : pose == 3 ? Mood.Attack : Mood.Patrol, 0, speed);
                        if (pose == 3 && !cued && Time.time > shown - 0.75f)
                        {
                            cued = true;
                            view.Cue(CreatureView.CueAttack, 0);
                        }
                        yield return null;
                    }
                    yield return new WaitForEndOfFrame();
                    Texture2D shot = ScreenCapture.CaptureScreenshotAsTexture();
                    File.WriteAllBytes(Path.Combine(folder, $"{kind}_{pose}.jpg"), shot.EncodeToJPG(88));
                    Destroy(shot);
                }
                Game.I.creatures.Remove(id - 1);
                Destroy(view.gameObject);
                yield return null;
            }
        }
    }
}
