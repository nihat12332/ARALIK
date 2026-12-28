using System.Collections.Generic;
using UnityEngine;

namespace Aralik
{
    /// <summary>The moving train of the metro. The host decides about speed and state, everybody moves it locally and carries the people inside.
    /// Positions count along the track of the level before it was mirrored.</summary>
    [DefaultExecutionOrder(-40)]
    public sealed class TrainRuntime : MonoBehaviour
    {
        public static TrainRuntime I;
        public const int Away = 0, Ghost = 1, Arriving = 2, Open = 3, Closing = 4, Leaving = 5;
        public const int Cars = 2;
        const float Gap = 0.55f;

        public float at = -400f;
        public float speed;
        public int state;
        public float Half => (Cars * Wagon.Length + (Cars - 1) * Gap) * 0.5f;
        public bool Aboard { get; private set; }

        LevelRuntime runtime;
        LevelBlueprint level;
        readonly List<Wagon> wagons = new List<Wagon>();
        readonly List<Light> lamps = new List<Light>();
        Light head;
        LoopSound roll;
        AudioSource voice;
        bool mirrored;
        float track, bed, doors;
        float remoteAt;
        float remoteTime = -1f;
        bool shown = true;
        int platform;               // side of the doors, see Wagon.Doors

        public static TrainRuntime Create(LevelRuntime runtime)
        {
            var go = new GameObject("Train");
            go.transform.SetParent(runtime.transform, false);
            var train = go.AddComponent<TrainRuntime>();
            train.Build(runtime);
            return train;
        }

        void Build(LevelRuntime runtime)
        {
            I = this;
            this.runtime = runtime;
            level = runtime.level;
            track = level.vars["trackZ"] * 0.01f;
            bed = level.vars["trackY"] * 0.01f;
            mirrored = level.vars["mirrored"] == 1;
            platform = mirrored ? 0 : 1;
            // turned around, the front lamps still look where the train is going
            transform.localRotation = Quaternion.Euler(0f, mirrored ? 180f : 0f, 0f);
            var body = gameObject.AddComponent<Rigidbody>();
            body.isKinematic = true;
            for (int i = 0; i < Cars; i++)
            {
                float offset = (i - (Cars - 1) * 0.5f) * (Wagon.Length + Gap);
                wagons.Add(new Wagon(transform, offset));
                foreach (float x in new[] { -3.6f, 3.6f })
                {
                    lamps.Add(Lamp(new Vector3(offset + x, 2.75f, 0f), LightType.Point, 6.5f, new Color(0.88f, 1f, 0.94f)));
                }
            }
            head = Lamp(new Vector3(Half + 0.1f, 1.7f, 0f), LightType.Spot, 34f, new Color(1f, 0.94f, 0.80f));
            head.transform.localRotation = Quaternion.Euler(4f, 90f, 0f);
            head.spotAngle = 72f;
            head.innerSpotAngle = 24f;
            roll = Sfx.Loop("train_roll", transform, 1f, 60f);
            roll.level = 0f;
            Place();
            Dress();
        }

        Light Lamp(Vector3 position, LightType type, float range, Color color)
        {
            var go = new GameObject("Lamp");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = position;
            var lamp = go.AddComponent<Light>();
            lamp.type = type;
            lamp.range = range;
            lamp.color = color;
            lamp.shadows = LightShadows.None;
            lamp.enabled = false;
            return lamp;
        }

        void OnDestroy()
        {
            if (I == this)
            {
                I = null;
            }
        }

        public Vector3 ToWorld(Vector3 local) => transform.TransformPoint(local);
        public Vector3 ToLocal(Vector3 world) => transform.InverseTransformPoint(world);

        /// <summary>Place on the track that belongs to a world position.</summary>
        public float Along(Vector3 world) => mirrored ? level.W * level.cs - world.x : world.x;

        /// <summary>Is this position inside one of the wagons?</summary>
        public bool Contains(Vector3 world)
        {
            Vector3 p = ToLocal(world);
            return Mathf.Abs(p.x) < Half && Mathf.Abs(p.z) < Wagon.HalfWidth - 0.02f && p.y > Wagon.Floor - 0.35f && p.y < Wagon.Floor + 2f;
        }

        /// <summary>Would somebody on the rails be hit right now?</summary>
        public bool Hits(Vector3 world)
        {
            float along = Along(world);
            return Mathf.Abs(along - at) < Half + 0.7f && Mathf.Abs(world.z - track) < Wagon.HalfWidth + 0.22f && world.y < bed + 0.75f;
        }

        /// <summary>Point in front of a door on the platform, and the matching point inside.</summary>
        public Vector3 DoorPoint(int car, int door, float outside)
        {
            float offset = (car - (Cars - 1) * 0.5f) * (Wagon.Length + Gap);
            return ToWorld(new Vector3(offset + Wagon.DoorsAt[door], Wagon.Floor, (platform == 1 ? 1f : -1f) * (Wagon.HalfWidth + outside)));
        }

        /// <summary>Host: sets the movement. Clients get it as messages.</summary>
        public void Drive(int newState, float newSpeed)
        {
            speed = newSpeed;
            Enter(newState);
        }

        public void Receive(float position, float newSpeed, int newState)
        {
            if (Game.I.session != null && Game.I.session.Host)
            {
                return;
            }
            if (state == Away || Mathf.Abs(position - at) > 60f)
            {
                at = position;
            }
            remoteAt = position;
            remoteTime = Time.time;
            speed = newSpeed;
            Enter(newState);
        }

        void Enter(int next)
        {
            if (state == next)
            {
                return;
            }
            state = next;
            switch (state)
            {
                case Ghost: Say("train_pass", 1f); Horn(); break;
                case Arriving: Say("train_arrive", 1f); break;
                case Open: Sfx.At("train_doors", transform.position + Vector3.up * 2f, 1f, 45f); break;
                case Closing: Sfx.At("train_bell", transform.position + Vector3.up * 2f, 1f, 45f); break;
                case Leaving:
                    Say("train_leave", 1f);
                    if (Aboard)
                    {
                        Save.Achieve("last_train");
                    }
                    break;
            }
            Dress();
        }

        void Say(string name, float volume)
        {
            if (voice != null)
            {
                Destroy(voice.gameObject);
            }
            voice = Sfx.Attach(name, transform, volume, 95f);
        }

        void Horn() => Sfx.At("train_horn", new Vector3(mirrored ? level.W * level.cs - 6f : 6f, bed + 2f, track), 0.9f, 120f);

        /// <summary>Lamps, bodies and visibility that belong to the state.</summary>
        void Dress()
        {
            bool lit = state != Away && state != Ghost;
            foreach (Wagon wagon in wagons)
            {
                wagon.Light(lit ? 0 : 255);
            }
            foreach (Light lamp in lamps)
            {
                lamp.intensity = 1.35f;
            }
        }

        /// <summary>Puts the train somewhere without waiting for it. Used by the preview tools.</summary>
        public void Pose(float position, int newState, float open)
        {
            at = position;
            state = newState;
            Place();
            foreach (Wagon wagon in wagons)
            {
                wagon.Doors(platform, open);
                wagon.Solid(true);
                wagon.Show(true);
            }
            Dress();
            head.enabled = true;
            head.intensity = 18f;
            foreach (Light lamp in lamps)
            {
                lamp.enabled = newState >= Arriving;
            }
        }

        void Place()
        {
            float x = mirrored ? level.W * level.cs - at : at;
            transform.position = new Vector3(x, bed, track);
        }

        void Update()
        {
            float delta = Time.deltaTime;
            Session net = Game.I != null ? Game.I.session : null;
            bool host = net == null || net.Host;
            Vector3 before = transform.position;
            if (state != Away)
            {
                if (host || remoteTime < 0f)
                {
                    at += speed * delta;
                }
                else
                {
                    float expected = remoteAt + speed * (Time.time - remoteTime + 0.05f);
                    at = Mathf.Abs(expected - at) > 6f ? expected : Mathf.Lerp(at + speed * delta, expected, 1f - Mathf.Exp(-delta * 4f));
                }
            }
            Place();
            LocalPlayer player = LocalPlayer.I;
            bool inside = player != null && player.Alive && state >= Open && Inside(player.transform.position - before);
            Vector3 carry = transform.position - before;
            bool solid = state == Open || state == Closing || (Aboard && state == Leaving) || (inside && state == Leaving);
            foreach (Wagon wagon in wagons)
            {
                wagon.Solid(solid);
            }
            if (inside && carry.sqrMagnitude < 25f)
            {
                player.Carry(carry);
            }
            if (solid)
            {
                Physics.SyncTransforms();
            }
            Aboard = inside;
            if (player != null)
            {
                player.onTrain = inside;
            }
            Doors(delta, player);
            Lights();
            roll.level = Mathf.MoveTowards(roll.level, state == Away ? 0f : Mathf.Clamp01(speed / 9f), delta * 1.5f);
            roll.pitch = 0.75f + 0.3f * Mathf.Clamp01(speed / 14f);
        }

        /// <summary>Same test as Contains, relative to where the train was in the last frame.</summary>
        bool Inside(Vector3 offset)
        {
            Vector3 p = Quaternion.Inverse(transform.rotation) * offset;
            return Mathf.Abs(p.x) < Half && Mathf.Abs(p.z) < Wagon.HalfWidth - 0.02f && p.y > Wagon.Floor - 0.35f && p.y < Wagon.Floor + 2f;
        }

        void Doors(float delta, LocalPlayer player)
        {
            float want = state == Open ? 1f : 0f;
            if (Mathf.Abs(doors - want) > 0.001f)
            {
                doors = Mathf.MoveTowards(doors, want, delta * (want > 0.5f ? 0.8f : 0.55f));
                foreach (Wagon wagon in wagons)
                {
                    wagon.Doors(platform, doors);
                }
            }
            if (state == Closing && player != null && player.Alive)
            {
                // whoever stands in a door is pushed to the inside
                Vector3 p = ToLocal(player.transform.position);
                float side = platform == 1 ? 1f : -1f;
                if (Mathf.Abs(p.x) < Half && p.z * side > 0.85f && p.z * side < Wagon.HalfWidth + 0.35f && p.y > Wagon.Floor - 0.35f)
                {
                    player.Carry(transform.TransformDirection(new Vector3(0f, 0f, -side * delta * 2.4f)));
                }
            }
        }

        void Lights()
        {
            bool visible = false;
            if (state != Away)
            {
                for (int k = -4; k <= 4 && !visible; k++)
                {
                    Vector3 p = transform.position + transform.right * (k * Half * 0.25f);
                    visible = p.x > 0f && p.x < level.W * level.cs && (runtime.occlusion == null || runtime.occlusion.visible[level.IndexOf(p)]);
                }
            }
            if (visible != shown)
            {
                shown = visible;
                foreach (Wagon wagon in wagons)
                {
                    wagon.Show(visible);
                }
            }
            Vector3 nose = transform.position + transform.right * Half;
            bool front = nose.x > 1f && nose.x < level.W * level.cs - 1f;
            head.enabled = state != Away && front;
            head.intensity = state == Ghost ? 26f : 18f;
            bool lit = visible && state >= Arriving && !(state == Leaving && Mathf.PerlinNoise(Time.time * 5f, 0.3f) > 0.63f && !Settings.Data.reduceFlashes);
            foreach (Light lamp in lamps)
            {
                lamp.enabled = lit;
            }
        }
    }
}
