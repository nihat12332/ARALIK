using System.Collections.Generic;
using UnityEngine;

namespace Aralik
{
    /// <summary>Body, voice and tricks of a creature on every machine.</summary>
    public sealed class CreatureView : MonoBehaviour
    {
        public const int CueAlert = 1, CueLost = 2, CueAttack = 3, CuePain = 4, CueTorch = 5, CueVent = 6, CueCrawl = 7, CueSink = 8,
            CueStare = 9, CueTouch = 10, CueMimic = 11, CueGreet = 12, CueKnock = 13, CueVanish = 14, CueChain = 15;

        struct Style
        {
            public string idle, walk, run, attack, alert;
            public float jitter, stride, dread;     // dread: how fast its sight eats at the mind
            public string steps;
        }

        static readonly Dictionary<string, Style> styles = new Dictionary<string, Style>
        {
            { "dinleyen", new Style { idle = "idle-listening", walk = "zombie-walk-3", run = "zombie-run", attack = "zombie-scratch", alert = "zombie-yell", jitter = 0.35f, stride = 1.15f, dread = 1f } },
            { "sonuk", new Style { idle = "levitate-idle", walk = "walk-stealth", run = "run-stealth", attack = "zombie-scratch", alert = "", jitter = 0.3f, stride = 1.25f, dread = 1.1f } },
            { "kurum", new Style { idle = "crouch-idle", walk = "crawl", run = "crawl", attack = "zombie-scratch", alert = "zombie-rise", jitter = 0.5f, stride = 1.1f, dread = 1.1f } },
            { "durgun", new Style { idle = "levitate-idle", walk = "levitate-idle", run = "levitate-idle", attack = "two-hand-blast", alert = "", jitter = 0.05f, stride = 1f, dread = 1f } },
            { "konuk", new Style { idle = "idle-subtle", walk = "walk-formal", run = "jog", attack = "melee-hook", alert = "", jitter = 0.08f, stride = 1.05f, dread = 1.3f } },
            { "anonscu", new Style { idle = "idle-talking", walk = "walk-relaxed", run = "jog", attack = "melee-hook", alert = "insult", jitter = 0.28f, stride = 1.05f, dread = 0.9f } },
            { "yolcu", new Style { idle = "idle-a", walk = "walk-relaxed", run = "sprint", attack = "melee-hook", alert = "", jitter = 0.1f, stride = 1.15f, dread = 0.8f } },
            { "komsu_e", new Style { idle = "idle-subtle", walk = "walk-relaxed", run = "jog", attack = "melee-hook", alert = "", jitter = 0.16f, stride = 1f, dread = 0.9f } },
            { "komsu_k", new Style { idle = "idle-subtle", walk = "walk-formal", run = "run-female", attack = "melee-hook", alert = "", jitter = 0.16f, stride = 1f, dread = 0.9f } },
            { "gozcu", new Style { idle = "idle-subtle", walk = "walk-stealth", run = "zombie-run", attack = "zombie-scratch", alert = "zombie-yell", jitter = 0.14f, stride = 1.5f, dread = 1.25f } },
            { "bekci", new Style { idle = "zombie-idle-2", walk = "walk-large", run = "zombie-walk-2", attack = "attack-ground-pound", alert = "zombie-yell", jitter = 0.2f, stride = 1.3f, dread = 1.2f } },
            { "kuklaci", new Style { idle = "idle-listening", walk = "walk-formal", run = "jog", attack = "melee-hook", alert = "", jitter = 0.4f, stride = 1.1f, dread = 1f } },
            { "kukla", new Style { idle = "idle-a", walk = "zombie-walk-3", run = "zombie-walk-3", attack = "interact", alert = "", jitter = 0.9f, stride = 1f, dread = 0.7f } },
            { "esik", new Style { idle = "idle-subtle", walk = "walk", run = "jog", attack = "melee-hook", alert = "", jitter = 0.3f, stride = 1f, dread = 1f } },
        };

        struct Point
        {
            public float time;
            public Vector3 pos;
            public float yaw;
        }

        public string kind;
        public int id;
        public Mood mood;
        public byte flags;
        public float pace;
        public CharacterRig rig;
        readonly List<Point> buffer = new List<Point>();
        Style style;
        LoopSound murmur;
        Light glow;
        Light glow2;
        float stepDistance;
        Vector3 last;
        float debt;
        float speakTimer;
        float fade;
        bool visible;
        LevelRuntime runtime;

        public static CreatureView Create(int id, string kind, LevelRuntime runtime)
        {
            var go = new GameObject($"Creature {kind} {id}") { layer = 12 };
            go.transform.SetParent(runtime.transform, false);
            var view = go.AddComponent<CreatureView>();
            view.id = id;
            view.kind = kind;
            view.runtime = runtime;
            view.style = styles.TryGetValue(kind, out Style s) ? s : styles["esik"];
            CharacterAsset asset = CharacterAsset.Get(kind);
            view.rig = asset.Spawn(go.transform, kind == "esik");
            view.rig.animator.Play(view.style.idle, 0f);
            view.rig.animator.jitter = view.style.jitter;
            view.Extras();
            return view;
        }

        void Extras()
        {
            murmur = Sfx.Loop(kind + "_loop", transform, 0.75f, 22f);
            murmur.transform.localPosition = Vector3.up * 1.5f;
            speakTimer = Random.Range(4f, 10f);
            if (kind == "yolcu")
            {
                glow = Lamp(rig.Bone("head"), new Vector3(0f, 0.08f, 0.16f), new Color(1f, 0.9f, 0.7f), 7f, 0.9f);
            }
            if (kind == "esik")
            {
                // a copy of the team that light shines out of
                rig.material.SetFloat("_Rim", 0.8f);
                glow = Lamp(rig.Bone("spine_03"), new Vector3(0f, 0.1f, 0.25f), new Color(0.4f, 0.8f, 1f), 4f, 0.6f);
            }
        }

        Light Lamp(Transform parent, Vector3 at, Color color, float range, float power)
        {
            var go = new GameObject("Glow");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = at;
            var light = go.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = color;
            light.range = range;
            light.intensity = power;
            light.shadows = LightShadows.None;
            return light;
        }

        public void Push(float time, Vector3 position, float yaw, Mood mood, byte flags, float pace)
        {
            if (buffer.Count == 0)
            {
                transform.position = last = position;
                transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            }
            if (buffer.Count > 0 && time <= buffer[buffer.Count - 1].time)
            {
                return;
            }
            buffer.Add(new Point { time = time, pos = position, yaw = yaw });
            if (buffer.Count > 16)
            {
                buffer.RemoveAt(0);
            }
            this.mood = mood;
            this.flags = flags;
            this.pace = pace;
        }

        void Update()
        {
            float delta = Time.deltaTime;
            Session net = Game.I.session;
            if (net == null || buffer.Count == 0)
            {
                return;
            }
            Place(net.Now - 0.14f);
            Vector3 moved = transform.position - last;
            last = transform.position;
            if (moved.sqrMagnitude > 9f)
            {
                moved = Vector3.zero;
            }
            float speed = new Vector2(moved.x, moved.z).magnitude / Mathf.Max(delta, 0.001f);
            smoothSpeed = Mathf.Lerp(smoothSpeed, speed, 1f - Mathf.Exp(-delta * 8f));
            bool hidden = (kind == "kurum" && flags != 0) || (kind == "gozcu" && flags == 3);
            float distance = Vector3.Distance(Hearing.Position, transform.position);
            visible = !hidden && distance < 75f && runtime.CellVisible(transform.position);
            rig.Show(visible);
            Animate(delta, distance);
            Steps(moved, distance, hidden);
            Speak(delta, hidden);
            Lights(delta, hidden);
            Dread(delta, distance, hidden);
        }

        float smoothSpeed;

        void Place(float time)
        {
            if (buffer.Count == 1)
            {
                transform.SetPositionAndRotation(buffer[0].pos, Quaternion.Euler(0f, buffer[0].yaw, 0f));
                return;
            }
            for (int i = buffer.Count - 1; i > 0; i--)
            {
                Point a = buffer[i - 1];
                Point b = buffer[i];
                if (time < a.time && i > 1)
                {
                    continue;
                }
                float k = Mathf.Clamp(Mathf.InverseLerp(a.time, b.time, time) + (time > b.time ? Mathf.Min((time - b.time) / Mathf.Max(0.02f, b.time - a.time), 1.5f) : 0f), 0f, 2.2f);
                bool jump = (a.pos - b.pos).sqrMagnitude > 9f;
                transform.position = jump ? b.pos : Vector3.LerpUnclamped(a.pos, b.pos, k);
                transform.rotation = Quaternion.Euler(0f, Mathf.LerpAngle(a.yaw, b.yaw, Mathf.Clamp01(k)), 0f);
                return;
            }
        }

        void Animate(float delta, float distance)
        {
            RigAnimator a = rig.animator;
            bool still = (kind == "durgun" || kind == "konuk" || kind == "kukla") && flags == 1;
            a.frozen = still;
            if (kind == "durgun" && runtime.water != null)
            {
                // only the head and the hair stay above the surface
                float depth = runtime.water.Depth(transform.position);
                float want = Mathf.Clamp(depth - 1.48f, -0.4f, 3f);
                sink = Mathf.MoveTowards(sink, want, delta * 1.2f);
                a.lift = sink;
            }
            if (smoothSpeed > 2.6f)
            {
                a.Move(style.run, smoothSpeed, 0.25f, style.stride);
            }
            else if (smoothSpeed > 0.2f)
            {
                a.Move(style.walk, smoothSpeed, 0.3f, style.stride);
            }
            else
            {
                a.Play(style.idle, 0.4f);
            }
            a.jitter = style.jitter * (mood == Mood.Chase ? 0.6f : 1f);
            if (kind == "dinleyen")
            {
                a.headTilt = Mathf.Lerp(a.headTilt, flags == 1 ? 27f : 0f, 1f - Mathf.Exp(-delta * 2.5f));
            }
            LocalPlayer player = LocalPlayer.I;
            bool interested = player != null && distance < 13f && kind != "dinleyen" && (mood == Mood.Chase || flags > 0 || kind == "konuk" || kind == "yolcu"
                || kind == "komsu_e" || kind == "komsu_k");
            interested |= player != null && kind == "gozcu";        // it always looks back
            a.lookAt = interested ? player.Eye : (Vector3?)null;
            debt += delta;
            float interval = !visible ? 0.3f : distance > 32f ? 0.09f : distance > 18f ? 0.035f : 0f;
            if (debt >= interval)
            {
                a.Tick(debt);
                debt = 0f;
            }
        }

        float sink;

        void Steps(Vector3 moved, float distance, bool hidden)
        {
            if (hidden || kind == "durgun" || kind == "sonuk" || (kind == "gozcu" && mood != Mood.Chase) || distance > 34f)
            {
                return;
            }
            stepDistance += new Vector2(moved.x, moved.z).magnitude;
            float length = smoothSpeed > 2.6f ? 1.35f : 0.85f;
            if (stepDistance > length)
            {
                stepDistance = 0f;
                Footsteps.Play(transform.position, smoothSpeed > 2.6f ? 1f : 0.62f, false);
                if (kind == "bekci")
                {
                    Sfx.At("chain", transform.position + Vector3.up * 0.3f, 0.75f, 26f);
                }
                if (kind == "dinleyen" || kind == "kukla")
                {
                    Sfx.At("creak", transform.position + Vector3.up, 0.35f, 14f, Random.Range(0.8f, 1.1f));
                }
            }
        }

        void Speak(float delta, bool hidden)
        {
            murmur.level = hidden ? 0.35f : mood == Mood.Chase ? 1f : flags == 1 && kind == "dinleyen" ? 0.15f : 0.6f;
            murmur.pitch = mood == Mood.Chase ? 1.15f : 1f;
            speakTimer -= delta;
            if (speakTimer > 0f)
            {
                return;
            }
            speakTimer = Random.Range(7f, 17f) * (mood == Mood.Chase ? 0.35f : 1f);
            Sfx.At(kind + "_idle", transform.position + Vector3.up * 1.5f, hidden ? 0.4f : 0.7f, 26f);
        }

        void Lights(float delta, bool hidden)
        {
            if (kind == "sonuk")
            {
                // swallows the lamps around it, on every machine in the same way
                ZoneLights zones = runtime.zones;
                for (int i = 1; i < zones.Count; i++)
                {
                    Vector3 centre = zones.Centre(i);
                    float d = Mathf.Sqrt((centre.x - transform.position.x) * (centre.x - transform.position.x) + (centre.z - transform.position.z) * (centre.z - transform.position.z));
                    float target = Mathf.Lerp(0.06f, 1f, Mathf.InverseLerp(5f, 14f, d));
                    zones.dim[i] = Mathf.MoveTowards(zones.dim[i], target, delta * 1.4f);
                }
            }
            if (glow == null)
            {
                return;
            }
            glow.enabled = visible && !hidden;
            float level = 0.65f + 0.35f * Mathf.PerlinNoise(Time.time * 3f + id, 0.5f);
            glow.intensity = (kind == "yolcu" ? 0.9f : 1.1f) * level;
        }

        /// <summary>Seeing it hurts the mind, being close to it even more.</summary>
        void Dread(float delta, float distance, bool hidden)
        {
            LocalPlayer player = LocalPlayer.I;
            if (player == null || !player.Alive || hidden || distance > 26f)
            {
                return;
            }
            bool seen = visible && Vector3.Angle(player.Aim, transform.position + Vector3.up * 1.3f - player.Eye) < 42f
                && runtime.occlusion.Clear(player.Eye, transform.position + Vector3.up * 1.4f);
            float close = Mathf.InverseLerp(20f, 2f, distance);
            float amount = (seen ? 0.35f + 0.65f * close : close * 0.35f) * style.dread * (mood == Mood.Chase ? 1f : 0.6f);
            player.fear = Mathf.Max(player.fear, Mathf.Clamp01(amount));
            if (seen)
            {
                Game.I.Stats.creatureSeen = true;
            }
            if (distance < 9f && Random.value < delta * 0.5f)
            {
                player.DisturbTorch(Random.Range(0.2f, 0.7f));
            }
        }

        public void Cue(int code, int arg)
        {
            Vector3 head = transform.position + Vector3.up * 1.5f;
            LocalPlayer player = LocalPlayer.I;
            bool forMe = player != null && Game.I.session != null && arg == Game.I.session.LocalId;
            switch (code)
            {
                case CueAlert:
                    Sfx.At(kind + "_alert", head, 1f, 46f);
                    if (!string.IsNullOrEmpty(style.alert) && smoothSpeed < 1.5f)
                    {
                        rig.animator.Shot(style.alert, 0.15f, 0.3f, 2.2f);
                    }
                    Game.I.feelings?.Alarm(transform.position);
                    break;
                case CueLost:
                    Sfx.At(kind + "_idle", head, 0.9f, 30f);
                    break;
                case CueAttack:
                    rig.animator.Shot(style.attack, 0.08f, 0.2f, ClipLibrary.Get(style.attack).length / 1.05f);
                    Sfx.At(kind + "_attack", head, 1f, 30f);
                    break;
                case CuePain:
                    Sfx.At(kind + "_alert", head, 0.9f, 36f, 1.3f);
                    break;
                case CueTorch:
                    if (forMe)
                    {
                        player.DisturbTorch(2.2f);
                        Sfx.Flat("electric_drop", 0.7f);
                    }
                    break;
                case CueVent:
                {
                    EntityDef vent = runtime.level.Entity(arg);
                    if (vent != null)
                    {
                        Sfx.At("vent_open", vent.pos + Vector3.up, 1f, 30f);
                    }
                    break;
                }
                case CueCrawl:
                    Sfx.At("vent_crawl", head, 0.8f, 24f);
                    break;
                case CueVanish:
                    Game.I.CreatureVanish(transform.position);
                    break;
                case CueChain:
                    Sfx.At("chain", transform.position + Vector3.up * 0.4f, 1f, 34f);
                    break;
                case CueSink:
                    Sfx.At("drain", transform.position, 0.7f, 26f);
                    runtime.water?.Ripple(transform.position, 0.8f);
                    break;
                case CueStare:
                    if (forMe && Time.time > stareNext)
                    {
                        stareNext = Time.time + 0.9f;
                        Sfx.Flat("strings", 0.6f);
                        player.fear = 1f;
                    }
                    break;
                case CueTouch:
                    if (forMe)
                    {
                        Sfx.Flat("whisper", 1f);
                        Game.I.feelings?.Ripple(1f);
                    }
                    break;
                case CueMimic:
                    Game.I.voice?.Mimic(head, arg);
                    rig.animator.Shot("greeting", 0.3f, 0.4f, 1.1f);
                    break;
                case CueGreet:
                    rig.animator.Shot("greeting", 0.3f, 0.4f, 1f);
                    Sfx.At(kind + "_greet_" + Loc.Language, head, 0.9f, 20f);
                    break;
                case CueKnock:
                {
                    EntityDef place = runtime.level.Entity(arg);
                    if (place != null)
                    {
                        Sfx.At("knock", place.pos + Vector3.up, 1f, 24f);
                    }
                    break;
                }
            }
        }

        float stareNext;
    }
}
