using UnityEngine;

namespace Aralik
{
    /// <summary>Sound bed of a biome, humming lamps close to the listener and distant one shots.</summary>
    public sealed class LevelAmbience : MonoBehaviour
    {
        LevelRuntime runtime;
        LoopSound bed, second, hum;
        float oneShot = 8f;
        string prefix;

        public static void Play(LevelRuntime runtime)
        {
            if (runtime == null || runtime.GetComponent<LevelAmbience>() != null)
            {
                return;
            }
            var ambience = runtime.gameObject.AddComponent<LevelAmbience>();
            ambience.runtime = runtime;
            ambience.prefix = runtime.level.biome.ToString().ToLowerInvariant();
            ambience.bed = ambience.Flat("amb_" + ambience.prefix, 0.6f);
            ambience.second = ambience.Flat("amb_low", 0.4f);
            ambience.hum = Sfx.Loop("lamp_hum", runtime.transform, 0.5f, 7f, true);
        }

        LoopSound Flat(string name, float volume)
        {
            LoopSound loop = Sfx.Loop(name, transform, volume, 100000f, true);
            var source = loop.GetComponent<AudioSource>();
            source.spatialBlend = 0f;
            source.bypassListenerEffects = false;
            return loop;
        }

        void Update()
        {
            if (runtime == null || !runtime.ready)
            {
                return;
            }
            Vector3 ear = Hearing.Position;
            bed.transform.position = ear;
            second.transform.position = ear;
            float fear = LocalPlayer.I != null ? Mathf.Max(LocalPlayer.I.fear, LocalPlayer.I.vitals.Unease) : 0f;
            second.level = Mathf.MoveTowards(second.level, 0.25f + 0.75f * fear, Time.deltaTime * 0.3f);
            second.pitch = 0.9f + fear * 0.15f;
            bed.level = 1f - fear * 0.35f;
            Hum(ear);
            oneShot -= Time.deltaTime;
            if (oneShot <= 0f)
            {
                oneShot = Random.Range(9f, 26f);
                Vector2 c = Random.insideUnitCircle.normalized * Random.Range(12f, 26f);
                Sfx.At("far_" + prefix, ear + new Vector3(c.x, 1f, c.y), Random.Range(0.4f, 0.9f), 44f);
            }
        }

        float search;

        void Hum(Vector3 ear)
        {
            search -= Time.deltaTime;
            if (search <= 0f)
            {
                search = 0.4f;
                LampDef best = null;
                float score = 49f;
                foreach (LampDef lamp in runtime.level.lamps)
                {
                    if (lamp.kind == LampKind.Moon || lamp.power < 0.05f)
                    {
                        continue;
                    }
                    float d = (lamp.pos - ear).sqrMagnitude;
                    if (d < score)
                    {
                        score = d;
                        best = lamp;
                    }
                }
                nearest = best;
            }
            if (nearest != null)
            {
                hum.transform.position = nearest.pos;
                hum.level = Mathf.Clamp01(runtime.zones.level[nearest.zone]) * (nearest.kind == LampKind.Panel || nearest.kind == LampKind.Tube ? 1f : 0.35f);
            }
            else
            {
                hum.level = 0f;
            }
        }

        LampDef nearest;
    }

    /// <summary>Loudspeaker messages of the market and the metro. Real ones start with three notes, false ones with two.</summary>
    public static class Announcements
    {
        public static void Play(int line, int genuine)
        {
            Sfx.Flat(genuine == 1 ? "chime3" : "chime2", 0.8f);
            string key = "announce." + line;
            Game.I.Later(1.6f, () =>
            {
                AudioClip clip = Resources.Load<AudioClip>("Audio/Voice/" + key + "_" + Loc.Language);
                float length = clip != null ? clip.length : 5f;
                if (clip != null && Hearing.I != null)
                {
                    AudioSource source = Sfx.Source(Hearing.I.transform);
                    source.spatialBlend = 0f;
                    source.clip = clip;
                    source.volume = 0.8f * Settings.Data.effects;
                    source.Play();
                    Object.Destroy(source.gameObject, clip.length + 1f);
                }
                Game.I.ui?.Subtitles(key, length, null);
            });
        }
    }
}
