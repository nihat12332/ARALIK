using System.Collections.Generic;
using UnityEngine;

namespace Aralik
{
    /// <summary>The ears: muffling through walls, room reverb, diving and dizziness.</summary>
    public sealed class Hearing : MonoBehaviour
    {
        public static Hearing I;
        public static Vector3 Position => I != null ? I.transform.position : Vector3.zero;

        AudioReverbFilter reverb;
        AudioLowPassFilter lowPass;
        static readonly Dictionary<AudioSource, AudioLowPassFilter> filters = new Dictionary<AudioSource, AudioLowPassFilter>();
        float room = 0.4f;
        float cut = 22000f;
        float probe;
        public float dizzy;
        public bool under;

        void Awake()
        {
            I = this;
            gameObject.AddComponent<AudioListener>();
            lowPass = gameObject.AddComponent<AudioLowPassFilter>();
            lowPass.cutoffFrequency = 22000f;
            lowPass.enabled = false;
            reverb = gameObject.AddComponent<AudioReverbFilter>();
            reverb.reverbPreset = AudioReverbPreset.User;
            reverb.dryLevel = 0f;
            Apply(0.3f);
        }

        void OnDestroy()
        {
            if (I == this)
            {
                I = null;
            }
        }

        /// <summary>0 = heard freely, 1 = behind several walls.</summary>
        public static float Muffle(Vector3 source)
        {
            LevelRuntime runtime = LevelRuntime.Current;
            if (runtime == null || runtime.nav == null || runtime.occlusion == null || I == null)
            {
                return 0f;
            }
            Vector3 ear = Position;
            if ((source - ear).sqrMagnitude < 4f || runtime.occlusion.Clear(ear, source))
            {
                return 0f;
            }
            float direct = Vector3.Distance(source, ear);
            float way = runtime.nav.SoundDistance(source, ear, 60f);
            return way > 1e6f ? 1f : Mathf.Clamp01(0.25f + (way - direct) / 22f);
        }

        public static void Filter(AudioSource source, float muffle)
        {
            if (!filters.TryGetValue(source, out AudioLowPassFilter filter) || filter == null)
            {
                if (muffle < 0.02f)
                {
                    return;
                }
                filter = source.gameObject.GetComponent<AudioLowPassFilter>();
                if (filter == null)
                {
                    filter = source.gameObject.AddComponent<AudioLowPassFilter>();
                }
                filters[source] = filter;
            }
            filter.enabled = muffle > 0.02f;
            filter.cutoffFrequency = Mathf.Lerp(9000f, 620f, Mathf.Sqrt(muffle));
        }

        public static void Forget() => filters.Clear();

        /// <summary>Measures the space around the listener on the cell grid.</summary>
        void Update()
        {
            float delta = Time.unscaledDeltaTime;
            probe -= delta;
            LevelRuntime runtime = LevelRuntime.Current;
            if (probe <= 0f && runtime != null && runtime.level != null)
            {
                probe = 0.25f;
                Measure(runtime);
            }
            float target = under ? 520f : dizzy > 0.01f ? Mathf.Lerp(9000f, 900f, dizzy) : 22000f;
            cut = Mathf.Lerp(cut, target, 1f - Mathf.Exp(-delta * 9f));
            lowPass.enabled = cut < 20500f;
            lowPass.cutoffFrequency = cut;
        }

        void Measure(LevelRuntime runtime)
        {
            LevelBlueprint level = runtime.level;
            Vector2Int cell = level.CellOf(transform.position);
            if (!level.Open(cell.x, cell.y))
            {
                return;
            }
            float sum = 0f;
            for (int dir = 0; dir < 4; dir++)
            {
                int x = cell.x;
                int z = cell.y;
                int steps = 0;
                while (steps < 14 && level.Open(x, z) && !level.Slab(x, z, dir))
                {
                    x += LevelBlueprint.DX[dir];
                    z += LevelBlueprint.DZ[dir];
                    steps++;
                }
                sum += steps;
            }
            float width = sum * 0.25f * level.cs;
            Cell c = level.C(cell.x, cell.y);
            float height = c.Has(CellFlags.Outdoor) ? 0f : c.ceil - c.floor;
            float size = c.Has(CellFlags.Outdoor) ? 0.08f : Mathf.Clamp01((width + height * 1.6f) / 26f);
            float target = Mathf.Clamp01(size * 0.55f + level.style.reverbRoom * 0.75f);
            room = Mathf.Lerp(room, target, 0.35f);
            Apply(room);
        }

        void Apply(float amount)
        {
            float a = Mathf.Clamp01(amount);
            reverb.room = Mathf.Lerp(-3600f, -650f, Mathf.Sqrt(a));
            reverb.roomHF = Mathf.Lerp(-1600f, -350f, a);
            reverb.decayTime = Mathf.Lerp(0.35f, 5.2f, a * a);
            reverb.decayHFRatio = Mathf.Lerp(0.45f, 0.82f, a);
            reverb.reflectionsLevel = Mathf.Lerp(-2600f, -300f, a);
            reverb.reflectionsDelay = Mathf.Lerp(0.004f, 0.045f, a);
            reverb.reverbLevel = Mathf.Lerp(-2200f, 250f, a);
            reverb.reverbDelay = Mathf.Lerp(0.008f, 0.07f, a);
            reverb.diffusion = 88f;
            reverb.density = 90f;
        }
    }
}
