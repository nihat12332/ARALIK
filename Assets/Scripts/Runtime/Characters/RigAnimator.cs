using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace Aralik
{
    public sealed class Clip
    {
        public string name;
        public float length;
        public int frames;
        public bool loop;
        public float speed;         // metres per second the feet are made for
        public int offset;          // first frame in the shared data block
    }

    /// <summary>All motion capture clips in one block: pelvis position and quantised joint rotations.</summary>
    public static class ClipLibrary
    {
        public static string[] joints;
        public static int stride;           // bytes per frame
        public static byte[] data;
        static readonly Dictionary<string, Clip> clips = new Dictionary<string, Clip>();

        public static void Load()
        {
            if (data != null)
            {
                return;
            }
            var source = Resources.Load<TextAsset>("Anim/clips");
            if (source == null)
            {
                Debug.LogError("animation data missing");
                joints = new string[0];
                data = new byte[0];
                return;
            }
            byte[] bytes = source.bytes;
            Resources.UnloadAsset(source);
            using var reader = new BinaryReader(new MemoryStream(bytes));
            if (Encoding.ASCII.GetString(reader.ReadBytes(4)) != "ARCL" || reader.ReadInt32() != 1)
            {
                throw new InvalidDataException("not a clip file");
            }
            joints = new string[reader.ReadInt32()];
            for (int i = 0; i < joints.Length; i++)
            {
                joints[i] = Encoding.ASCII.GetString(reader.ReadBytes(reader.ReadByte()));
            }
            stride = 12 + joints.Length * 8;
            int count = reader.ReadInt32();
            for (int i = 0; i < count; i++)
            {
                var clip = new Clip { name = Encoding.ASCII.GetString(reader.ReadBytes(reader.ReadByte())) };
                clip.length = reader.ReadSingle();
                clip.frames = reader.ReadInt32();
                clip.loop = reader.ReadByte() != 0;
                clip.speed = reader.ReadSingle();
                clip.offset = (int)reader.BaseStream.Position;
                reader.BaseStream.Seek(clip.frames * (long)stride, SeekOrigin.Current);
                clips[clip.name] = clip;
            }
            data = bytes;
            // measured from the contact foot, these two came out wrong
            Fix("run-stealth", 3.6f);
            Fix("moonwalk", 0.9f);
        }

        static void Fix(string name, float speed)
        {
            if (clips.TryGetValue(name, out Clip clip))
            {
                clip.speed = speed;
            }
        }

        public static Clip Get(string name)
        {
            Load();
            if (clips.TryGetValue(name, out Clip clip))
            {
                return clip;
            }
            Debug.LogWarning("clip missing: " + name);
            foreach (Clip any in clips.Values)
            {
                return any;
            }
            return null;
        }

        public static bool Has(string name)
        {
            Load();
            return clips.ContainsKey(name);
        }

        public static unsafe void Sample(Clip clip, float time, Quaternion[] pose, out Vector3 pelvis)
        {
            float at = clip.frames <= 1 ? 0f : time / Mathf.Max(0.001f, clip.length) * (clip.frames - 1);
            if (clip.loop)
            {
                at = Mathf.Repeat(at, Mathf.Max(1, clip.frames - 1));
            }
            at = Mathf.Clamp(at, 0f, clip.frames - 1);
            int a = (int)at;
            int b = Mathf.Min(a + 1, clip.frames - 1);
            float k = at - a;
            const float unit = 1f / 32767f;
            fixed (byte* block = data)
            {
                byte* fa = block + clip.offset + a * stride;
                byte* fb = block + clip.offset + b * stride;
                float* pa = (float*)fa;
                float* pb = (float*)fb;
                pelvis = new Vector3(pa[0] + (pb[0] - pa[0]) * k, pa[1] + (pb[1] - pa[1]) * k, pa[2] + (pb[2] - pa[2]) * k);
                short* qa = (short*)(fa + 12);
                short* qb = (short*)(fb + 12);
                for (int i = 0; i < pose.Length; i++)
                {
                    float x = (qa[0] + (qb[0] - qa[0]) * k) * unit;
                    float y = (qa[1] + (qb[1] - qa[1]) * k) * unit;
                    float z = (qa[2] + (qb[2] - qa[2]) * k) * unit;
                    float w = (qa[3] + (qb[3] - qa[3]) * k) * unit;
                    float n = 1f / Mathf.Sqrt(x * x + y * y + z * z + w * w + 1e-9f);
                    pose[i] = new Quaternion(x * n, y * n, z * n, w * n);
                    qa += 4;
                    qb += 4;
                }
            }
        }
    }

    /// <summary>Small animation player: cross fading base clip, one shot, masked upper body layer and procedural corrections.</summary>
    public sealed class RigAnimator
    {
        sealed class Track
        {
            public Clip clip;
            public float time;
            public float rate = 1f;
            public float weight;
        }

        readonly CharacterRig rig;
        readonly int[] boneOf;          // clip joint -> rig bone
        readonly bool[] upper;          // joints above the pelvis
        readonly Quaternion[] result, buffer;
        readonly int pelvisBone, headBone, neckBone, spineBone;
        readonly Track current = new Track();
        readonly Track previous = new Track();
        readonly Track shot = new Track();
        readonly Track layer = new Track();
        float fade, fadeLength;
        float shotFadeIn, shotFadeOut;
        bool shotHold;
        float layerTarget;
        readonly float pelvisScale;

        public float jitter;            // nervous twitching of creatures
        public float headTilt;          // degrees
        public float pitch;             // bends spine and head, used for looking up and down
        public Vector3? lookAt;
        public float lookWeight = 1f;
        float lookBlend;
        Quaternion lookCurrent = Quaternion.identity;
        public float lift;              // moves the pelvis up
        public Vector3 lean;            // degrees, whole body
        float noiseTime;
        public bool frozen;

        public string Playing => current.clip?.name;
        public bool ShotActive => shot.clip != null;
        public float ShotTime => shot.clip != null ? shot.time : 0f;

        public RigAnimator(CharacterRig rig)
        {
            this.rig = rig;
            ClipLibrary.Load();
            int count = ClipLibrary.joints.Length;
            boneOf = new int[count];
            upper = new bool[count];
            result = new Quaternion[count];
            buffer = new Quaternion[count];
            for (int i = 0; i < count; i++)
            {
                string name = ClipLibrary.joints[i];
                boneOf[i] = rig.asset.index.TryGetValue(name, out int bone) ? bone : -1;
                upper[i] = !(name == "root" || name == "pelvis" || name.StartsWith("thigh") || name.StartsWith("calf")
                    || name.StartsWith("foot") || name.StartsWith("ball"));
            }
            pelvisBone = Index("pelvis");
            headBone = Index("head");
            neckBone = Index("neck_01");
            spineBone = Index("spine_02");
            pelvisScale = rig.asset.pelvis / 0.917f;
            noiseTime = Random.value * 100f;
        }

        int Index(string name) => rig.asset.index.TryGetValue(name, out int i) ? i : -1;

        /// <summary>Changes the base clip. Calling it every frame with the same clip only updates the rate.</summary>
        public void Play(string name, float fadeTime = 0.25f, float rate = 1f, float start = -1f)
        {
            if (current.clip != null && current.clip.name == name)
            {
                current.rate = rate;
                return;
            }
            Clip clip = ClipLibrary.Get(name);
            if (current.clip != null && fadeTime > 0.001f)
            {
                previous.clip = current.clip;
                previous.time = current.time;
                previous.rate = current.rate;
                fade = 0f;
                fadeLength = fadeTime;
            }
            else
            {
                previous.clip = null;
            }
            // walking clips keep their phase so the feet do not jump
            float phase = previous.clip != null && previous.clip.speed > 0f && clip.speed > 0f
                ? previous.time / previous.clip.length % 1f * clip.length : 0f;
            current.clip = clip;
            current.time = start >= 0f ? start : phase;
            current.rate = rate;
        }

        /// <summary>Walk or run clip with the playback rate matched to the ground speed.</summary>
        public void Move(string name, float speed, float fadeTime = 0.25f, float stride = 1f)
        {
            Clip clip = ClipLibrary.Get(name);
            float rate = clip.speed > 0.01f ? speed / (clip.speed * stride * pelvisScale) : 1f;
            Play(name, fadeTime, Mathf.Clamp(rate, 0.35f, 2.6f));
        }

        /// <summary>Full body action on top of the base clip. Returns its duration.</summary>
        public float Shot(string name, float fadeIn = 0.12f, float fadeOut = 0.25f, float rate = 1f, bool hold = false)
        {
            shot.clip = ClipLibrary.Get(name);
            shot.time = 0f;
            shot.rate = rate;
            shot.weight = 0f;
            shotFadeIn = fadeIn;
            shotFadeOut = fadeOut;
            shotHold = hold;
            return shot.clip.length / Mathf.Max(0.01f, rate);
        }

        public void StopShot() => shotHold = false;

        /// <summary>Upper body pose, for example an arm holding a torch.</summary>
        public void Layer(string name, float weight, float rate = 1f)
        {
            if (name != null && (layer.clip == null || layer.clip.name != name))
            {
                layer.clip = ClipLibrary.Get(name);
                layer.time = 0f;
            }
            layer.rate = rate;
            layerTarget = weight;
        }

        static void Blend(Quaternion[] into, Quaternion[] from, float k, bool[] mask)
        {
            for (int i = 0; i < into.Length; i++)
            {
                if (mask != null && !mask[i])
                {
                    continue;
                }
                into[i] = Quaternion.SlerpUnclamped(into[i], from[i], k);
            }
        }

        public void Tick(float delta)
        {
            if (current.clip == null || frozen)
            {
                return;
            }
            current.time += delta * current.rate;
            ClipLibrary.Sample(current.clip, current.time, result, out Vector3 pelvis);
            if (previous.clip != null)
            {
                fade += delta / Mathf.Max(0.01f, fadeLength);
                if (fade >= 1f)
                {
                    previous.clip = null;
                }
                else
                {
                    previous.time += delta * previous.rate;
                    ClipLibrary.Sample(previous.clip, previous.time, buffer, out Vector3 other);
                    float k = 1f - Mathf.SmoothStep(0f, 1f, fade);
                    Blend(result, buffer, k, null);
                    pelvis = Vector3.Lerp(pelvis, other, k);
                }
            }
            layer.weight = Mathf.MoveTowards(layer.weight, layerTarget, delta * 5f);
            if (layer.clip != null && layer.weight > 0.001f)
            {
                layer.time += delta * layer.rate;
                ClipLibrary.Sample(layer.clip, layer.time, buffer, out _);
                Blend(result, buffer, layer.weight, upper);
            }
            if (shot.clip != null)
            {
                shot.time += delta * shot.rate;
                float left = (shot.clip.length - shot.time) / Mathf.Max(0.01f, shot.rate);
                float goal = shotHold || left > shotFadeOut ? 1f : 0f;
                shot.weight = Mathf.MoveTowards(shot.weight, goal, delta / Mathf.Max(0.01f, goal > 0.5f ? shotFadeIn : shotFadeOut));
                if (!shotHold && left <= 0f && shot.weight <= 0f)
                {
                    shot.clip = null;
                }
                else
                {
                    ClipLibrary.Sample(shot.clip, Mathf.Min(shot.time, shot.clip.length), buffer, out Vector3 other);
                    Blend(result, buffer, shot.weight, null);
                    pelvis = Vector3.Lerp(pelvis, other, shot.weight);
                }
            }
            Transform[] bones = rig.bones;
            for (int i = 0; i < result.Length; i++)
            {
                if (boneOf[i] > 0)
                {
                    bones[boneOf[i]].localRotation = result[i];
                }
            }
            if (pelvisBone >= 0)
            {
                // clip space has z up inside the root joint
                bones[pelvisBone].localPosition = pelvis * pelvisScale + new Vector3(0f, 0f, lift);
            }
            Corrections(delta, bones);
        }

        void Corrections(float delta, Transform[] bones)
        {
            noiseTime += delta;
            if (jitter > 0.001f)
            {
                float t = noiseTime * 13f;
                Twitch(bones, headBone, t, 26f, 0.62f);
                Twitch(bones, spineBone, t * 0.7f + 40f, 11f, 0.7f);
                Twitch(bones, neckBone, t * 0.9f + 90f, 14f, 0.66f);
            }
            Quaternion body = rig.transform.rotation;
            if (Mathf.Abs(pitch) > 0.1f && spineBone >= 0)
            {
                Vector3 right = body * Vector3.right;
                bones[spineBone].rotation = Quaternion.AngleAxis(pitch * 0.45f, right) * bones[spineBone].rotation;
                if (headBone >= 0)
                {
                    bones[headBone].rotation = Quaternion.AngleAxis(pitch * 0.45f, right) * bones[headBone].rotation;
                }
            }
            if (headBone < 0)
            {
                return;
            }
            lookBlend = Mathf.MoveTowards(lookBlend, lookAt.HasValue ? lookWeight : 0f, delta * 2.2f);
            if (lookBlend > 0.01f)
            {
                if (lookAt.HasValue)
                {
                    Vector3 to = rig.transform.InverseTransformPoint(lookAt.Value) - rig.transform.InverseTransformPoint(bones[headBone].position);
                    float yaw = Mathf.Clamp(Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg, -82f, 82f);
                    float down = Mathf.Clamp(-Mathf.Atan2(to.y, new Vector2(to.x, to.z).magnitude) * Mathf.Rad2Deg, -45f, 45f);
                    lookCurrent = Quaternion.Slerp(lookCurrent, Quaternion.Euler(down, yaw, 0f), 1f - Mathf.Exp(-delta * 7f));
                }
                Quaternion world = body * Quaternion.Slerp(Quaternion.identity, lookCurrent, lookBlend) * Quaternion.Inverse(body);
                Quaternion half = Quaternion.Slerp(Quaternion.identity, world, 0.4f);
                if (neckBone >= 0)
                {
                    bones[neckBone].rotation = half * bones[neckBone].rotation;
                }
                bones[headBone].rotation = Quaternion.Slerp(Quaternion.identity, world, 0.6f) * bones[headBone].rotation;
            }
            if (Mathf.Abs(headTilt) > 0.1f)
            {
                bones[headBone].rotation = Quaternion.AngleAxis(headTilt, body * Vector3.forward) * bones[headBone].rotation;
            }
        }

        void Twitch(Transform[] bones, int bone, float t, float degrees, float threshold)
        {
            if (bone < 0)
            {
                return;
            }
            float slot = Mathf.Floor(t * 0.6f);
            float strength = Mathf.PerlinNoise(slot * 0.37f, 3.3f);
            if (strength < threshold)
            {
                return;
            }
            float k = (strength - threshold) / (1f - threshold) * jitter;
            var angles = new Vector3(Mathf.PerlinNoise(t, 0.5f) - 0.5f, Mathf.PerlinNoise(t, 7.5f) - 0.5f, Mathf.PerlinNoise(t, 13.5f) - 0.5f);
            bones[bone].localRotation *= Quaternion.Euler(angles * (2f * degrees * k));
        }
    }
}
