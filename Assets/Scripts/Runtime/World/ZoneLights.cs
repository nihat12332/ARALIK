using System.Collections.Generic;
using UnityEngine;

namespace Aralik
{
    /// <summary>Brightness of every lamp circuit. All baked light follows this table, so a flicker costs nothing.</summary>
    public sealed class ZoneLights
    {
        static readonly int ZoneLight = Shader.PropertyToID("_ZoneLight");

        public readonly Vector4[] values = new Vector4[256];
        public readonly float[] level = new float[256];     // flicker x circuit x dimming, without the colour
        public readonly float[] dim = new float[256];       // set by creatures and events, 1 = untouched
        readonly float[] power = new float[256];
        readonly bool[] circuits = new bool[256];
        readonly List<ZoneDef> zones;

        public float global = 1f;                           // blackout events
        public float unease;                                // extra flicker near danger

        public ZoneLights(LevelBlueprint blueprint)
        {
            zones = blueprint.zones;
            for (int i = 0; i < 256; i++)
            {
                dim[i] = 1f;
                circuits[i] = i == 0;
            }
            for (int i = 0; i < zones.Count; i++)
            {
                power[i] = circuits[zones[i].circuit] ? 1f : 0f;
            }
        }

        public int Count => zones.Count;

        public Vector3 Centre(int zone) => zones[zone].center;

        public bool Circuit(int circuit) => circuits[circuit];

        public void SetCircuit(int circuit, bool on) => circuits[circuit] = on || circuit == 0;

        static float Hash(float n)
        {
            float s = Mathf.Sin(n * 12.9898f) * 43758.5453f;
            return s - Mathf.Floor(s);
        }

        static float Noise(float t)
        {
            float i = Mathf.Floor(t);
            float f = t - i;
            f = f * f * (3f - 2f * f);
            return Mathf.Lerp(Hash(i), Hash(i + 1f), f);
        }

        public static float Shape(Flicker flicker, float time, float phase)
        {
            float t = time + phase;
            switch (flicker)
            {
                case Flicker.Nervous:
                {
                    float slot = Mathf.Floor(t * 0.45f);
                    if (Hash(slot + phase) < 0.72f)
                    {
                        return 1f;
                    }
                    float inside = Hash(Mathf.Floor(t * 19f) + phase * 3f);
                    return inside < 0.35f ? 0.25f : inside < 0.5f ? 0.65f : 1f;
                }
                case Flicker.Broken:
                {
                    float slot = Mathf.Floor(t * 0.31f);
                    float mode = Hash(slot * 1.7f + phase);
                    if (mode < 0.35f)
                    {
                        return 1f;
                    }
                    if (mode < 0.55f)
                    {
                        return 0.05f;
                    }
                    return Hash(Mathf.Floor(t * 14f) + phase) < 0.45f ? 0.08f : 0.9f;
                }
                case Flicker.Dying:
                {
                    float slot = Mathf.Floor(t * 0.7f);
                    if (Hash(slot + phase * 2f) < 0.7f)
                    {
                        return 0.05f + 0.03f * Hash(Mathf.Floor(t * 22f));
                    }
                    return Hash(Mathf.Floor(t * 24f) + phase) < 0.6f ? 0.06f : 0.7f;
                }
                case Flicker.Pulse: return 0.62f + 0.38f * Mathf.Sin(t * 1.1f);
                case Flicker.Candle: return 0.68f + 0.32f * Noise(t * 7f) * (0.6f + 0.4f * Noise(t * 1.3f));
                case Flicker.Strobe: return Hash(Mathf.Floor(t * 9f) + phase) < 0.5f ? 0.02f : 1.2f;
                default: return 1f;
            }
        }

        public void Tick(float time, float delta)
        {
            int count = Mathf.Min(zones.Count, 256);
            for (int i = 1; i < count; i++)
            {
                ZoneDef zone = zones[i];
                bool on = circuits[zone.circuit];
                // lamps strike with a short stutter
                float target = on ? 1f : 0f;
                power[i] = Mathf.MoveTowards(power[i], target, delta * (on ? 0.8f : 5f));
                float start = power[i];
                if (on && start < 1f)
                {
                    start = Hash(Mathf.Floor((time + zone.phase) * 17f)) < start ? 1f : 0.04f;
                }
                float shape = Shape(zone.flicker, time, zone.phase);
                if (unease > 0.01f && zone.flicker != Flicker.Candle)
                {
                    float shake = Hash(Mathf.Floor((time + zone.phase) * 15f) + zone.phase);
                    shape *= 1f - unease * (shake < 0.4f ? 0.7f : 0.1f);
                }
                level[i] = shape * start * dim[i] * global;
                Color c = zone.color * (zone.level * level[i]);
                values[i] = new Vector4(c.r, c.g, c.b, 1f);
            }
            values[0] = Vector4.zero;
            Shader.SetGlobalVectorArray(ZoneLight, values);
        }
    }
}
