using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace Aralik
{
    /// <summary>Pooled one shot and looping sounds. Resources/audio.txt lists every name with its number of variants.</summary>
    public static class Sfx
    {
        sealed class Entry
        {
            public string name;
            public int count;
            public float volume = 1f;
            public float pitch = 0.06f;     // random spread
            public AudioClip[] clips;
            public int last = -1;
        }

        static readonly Dictionary<string, Entry> entries = new Dictionary<string, Entry>();
        static readonly List<AudioSource> pool = new List<AudioSource>();
        static Transform root;
        static AudioSource flat;
        static int next;
        static readonly HashSet<string> missing = new HashSet<string>();

        public static void Init(Transform parent)
        {
            if (root != null)
            {
                return;
            }
            root = new GameObject("Sounds").transform;
            root.SetParent(parent, false);
            for (int i = 0; i < 36; i++)
            {
                pool.Add(Source(root));
            }
            flat = root.gameObject.AddComponent<AudioSource>();
            flat.playOnAwake = false;
            flat.spatialBlend = 0f;
            flat.bypassListenerEffects = true;
            entries.Clear();
            TextAsset list = Resources.Load<TextAsset>("audio");
            if (list == null)
            {
                return;
            }
            foreach (string line in list.text.Split('\n'))
            {
                string[] parts = line.Trim().Split(' ');
                if (parts.Length < 2)
                {
                    continue;
                }
                entries[parts[0]] = new Entry
                {
                    name = parts[0], count = int.Parse(parts[1], CultureInfo.InvariantCulture),
                    volume = parts.Length > 2 ? float.Parse(parts[2], CultureInfo.InvariantCulture) : 1f,
                    pitch = parts.Length > 3 ? float.Parse(parts[3], CultureInfo.InvariantCulture) : 0.06f,
                };
            }
        }

        public static AudioSource Source(Transform parent)
        {
            var go = new GameObject("Sound");
            go.transform.SetParent(parent, false);
            var source = go.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 1f;
            source.dopplerLevel = 0f;
            source.rolloffMode = AudioRolloffMode.Custom;
            source.SetCustomCurve(AudioSourceCurveType.CustomRolloff, Falloff);
            source.spread = 25f;
            return source;
        }

        static AnimationCurve falloff;

        /// <summary>Close to inverse distance but reaching silence at the maximum distance.</summary>
        public static AnimationCurve Falloff
        {
            get
            {
                if (falloff == null)
                {
                    falloff = new AnimationCurve();
                    for (int i = 0; i <= 14; i++)
                    {
                        float x = i / 14f;
                        float y = Mathf.Pow(1f - x, 1.4f) / (1f + 9f * x);
                        falloff.AddKey(new Keyframe(x, y));
                    }
                }
                return falloff;
            }
        }

        public static bool Has(string name) => entries.ContainsKey(name);

        /// <summary>One long sound that travels with a thing. It has a source of its own, so the owner may stop it at any time.</summary>
        public static AudioSource Attach(string name, Transform parent, float volume, float range)
        {
            AudioClip clip = Clip(name);
            if (clip == null)
            {
                return null;
            }
            AudioSource source = Source(parent);
            source.clip = clip;
            source.maxDistance = range;
            source.minDistance = 1f;
            source.volume = volume * Volume(name) * Settings.Data.effects;
            source.Play();
            Object.Destroy(source.gameObject, clip.length + 0.5f);
            return source;
        }

        /// <summary>Loads the short sounds in the background, so that the first step or scream does not stall the game.</summary>
        public static System.Collections.IEnumerator Preload()
        {
            foreach (Entry entry in entries.Values)
            {
                if (entry.name.StartsWith("amb_") || entry.name.StartsWith("music_") || entry.name.StartsWith("train_"))
                {
                    continue;
                }
                entry.clips ??= new AudioClip[Mathf.Max(1, entry.count)];
                for (int i = 0; i < entry.clips.Length; i++)
                {
                    if (entry.clips[i] != null)
                    {
                        continue;
                    }
                    ResourceRequest request = Resources.LoadAsync<AudioClip>("Audio/" + entry.name + "_" + (i + 1));
                    yield return request;
                    if (entry.clips[i] == null)
                    {
                        entry.clips[i] = request.asset as AudioClip;
                    }
                }
            }
        }

        public static AudioClip Clip(string name)
        {
            if (!entries.TryGetValue(name, out Entry entry))
            {
                if (missing.Add(name) && entries.Count > 0)
                {
                    Debug.LogWarning("sound missing: " + name);
                }
                return null;
            }
            entry.clips ??= new AudioClip[Mathf.Max(1, entry.count)];
            int pick = entry.count <= 1 ? 0 : Random.Range(0, entry.count);
            if (pick == entry.last && entry.count > 1)
            {
                pick = (pick + 1) % entry.count;
            }
            entry.last = pick;
            if (entry.clips[pick] == null)
            {
                entry.clips[pick] = Resources.Load<AudioClip>("Audio/" + name + "_" + (pick + 1));
            }
            return entry.clips[pick];
        }

        static float Volume(string name) => entries.TryGetValue(name, out Entry entry) ? entry.volume : 1f;
        static float Pitch(string name) => entries.TryGetValue(name, out Entry entry) ? 1f + Random.Range(-entry.pitch, entry.pitch) : 1f;

        static AudioSource Free()
        {
            for (int i = 0; i < pool.Count; i++)
            {
                next = (next + 1) % pool.Count;
                if (!pool[next].isPlaying)
                {
                    return pool[next];
                }
            }
            next = (next + 1) % pool.Count;
            return pool[next];
        }

        /// <summary>Plays a sound in the world, muffled by walls between it and the listener.</summary>
        public static AudioSource At(string name, Vector3 position, float volume = 1f, float range = 18f, float pitch = 1f)
        {
            AudioClip clip = Clip(name);
            if (clip == null || root == null)
            {
                return null;
            }
            AudioSource source = Free();
            source.transform.position = position;
            source.clip = clip;
            source.loop = false;
            source.pitch = pitch * Pitch(name);
            source.maxDistance = range;
            source.minDistance = 0.8f;
            float muffled = Hearing.Muffle(position);
            source.volume = Mathf.Clamp01(volume * Volume(name) * Settings.Data.effects * Mathf.Lerp(1f, 0.35f, muffled));
            Hearing.Filter(source, muffled);
            source.Play();
            return source;
        }

        /// <summary>Interface and head sounds without a position.</summary>
        public static void Flat(string name, float volume = 1f, float pitch = 1f, bool isInterface = false)
        {
            AudioClip clip = Clip(name);
            if (clip == null || flat == null)
            {
                return;
            }
            flat.pitch = pitch;
            flat.PlayOneShot(clip, volume * Volume(name) * (isInterface ? Settings.Data.interfaceVolume : Settings.Data.effects));
        }

        public static void Ui(string name) => Flat(name, 1f, 1f, true);

        /// <summary>Looping source attached to something. The caller owns the object.</summary>
        public static LoopSound Loop(string name, Transform parent, float volume, float range, bool ambience = false)
        {
            AudioSource source = Source(parent);
            var loop = source.gameObject.AddComponent<LoopSound>();
            loop.Setup(source, Clip(name), volume * Volume(name), range, ambience);
            return loop;
        }

        public static void StopAll()
        {
            foreach (AudioSource source in pool)
            {
                source.Stop();
            }
        }
    }

    /// <summary>Music of the menu and the endings, fades between pieces.</summary>
    public sealed class Music : MonoBehaviour
    {
        static Music I;
        AudioSource source;
        string playing = "";
        string wanted = "";
        bool repeat;
        float level;

        public static void Play(string name, bool repeat)
        {
            if (I == null)
            {
                var go = new GameObject("Music");
                DontDestroyOnLoad(go);
                I = go.AddComponent<Music>();
                I.source = go.AddComponent<AudioSource>();
                I.source.playOnAwake = false;
                I.source.spatialBlend = 0f;
                I.source.bypassListenerEffects = true;
                I.source.bypassReverbZones = true;
                I.source.ignoreListenerPause = true;
                I.source.priority = 0;
            }
            I.wanted = name;
            I.repeat = repeat;
        }

        public static void Stop()
        {
            if (I != null)
            {
                I.wanted = "";
            }
        }

        void Update()
        {
            bool change = wanted != playing;
            level = Mathf.MoveTowards(level, change ? 0f : 1f, Time.unscaledDeltaTime * (change ? 0.7f : 0.45f));
            if (change && level <= 0f)
            {
                playing = wanted;
                source.Stop();
                source.clip = playing.Length > 0 ? Sfx.Clip(playing) : null;
                source.loop = repeat;
                if (source.clip != null)
                {
                    source.Play();
                }
            }
            source.volume = level * level * Settings.Data.music * 0.8f;
        }
    }

    /// <summary>Loop with a smooth volume that is only real while the listener is close enough.</summary>
    public sealed class LoopSound : MonoBehaviour
    {
        AudioSource source;
        float volume;
        public float level = 1f;            // target, 0 to 1
        public float pitch = 1f;
        float current;
        float muffle;
        float check;
        bool ambience;

        public void Setup(AudioSource source, AudioClip clip, float volume, float range, bool ambience)
        {
            this.source = source;
            this.volume = volume;
            this.ambience = ambience;
            source.clip = clip;
            source.loop = true;
            source.volume = 0f;
            source.maxDistance = range;
            source.minDistance = 0.8f;
            if (clip != null)
            {
                source.time = Random.value * Mathf.Max(0f, clip.length - 0.1f);
            }
        }

        void Update()
        {
            if (source.clip == null)
            {
                return;
            }
            float distance = (Hearing.Position - transform.position).magnitude;
            bool near = distance < source.maxDistance && level > 0.001f;
            check -= Time.deltaTime;
            if (near && check <= 0f)
            {
                check = 0.3f;
                muffle = Hearing.Muffle(transform.position);
            }
            current = Mathf.MoveTowards(current, near ? level * Mathf.Lerp(1f, 0.35f, muffle) : 0f, Time.deltaTime * 2f);
            if (current > 0.002f)
            {
                if (!source.isPlaying)
                {
                    source.Play();
                }
                source.volume = current * volume * (ambience ? Settings.Data.ambience : Settings.Data.effects);
                source.pitch = pitch;
                Hearing.Filter(source, muffle);
            }
            else if (source.isPlaying)
            {
                source.Pause();
            }
        }
    }
}
