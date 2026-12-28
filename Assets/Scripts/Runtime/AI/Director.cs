using System.Collections.Generic;
using UnityEngine;

namespace Aralik
{
    /// <summary>Paces the horror. Reads how the team plays and decides when to press and when to let go.</summary>
    public sealed class Director
    {
        enum Phase { Calm, Build, Peak, Relief }

        readonly LevelLogic logic;
        readonly System.Random random;
        Phase phase = Phase.Calm;
        float phaseTime;
        float phaseLength = 45f;
        float tension;
        float noise;
        float shiftTimer = 18f;
        float eventTimer = 35f;
        float elapsed;
        readonly List<EntityDef> shifts = new List<EntityDef>();
        WorldEvent lastEvent;

        public float Tension => tension;

        public Director(LevelLogic logic)
        {
            this.logic = logic;
            random = logic.random;
            foreach (EntityDef entity in logic.Runtime.level.entities)
            {
                if (entity.kind == EntityKind.Shift)
                {
                    shifts.Add(entity);
                }
            }
        }

        float Range(float a, float b) => a + (float)random.NextDouble() * (b - a);

        public void Noise(float loudness, PlayerInfo who)
        {
            if (who != null)
            {
                noise = Mathf.Min(40f, noise + loudness * 0.02f);
            }
        }

        /// <summary>The team has solved something. Good moments are followed by bad ones.</summary>
        public void Progress()
        {
            tension = Mathf.Min(1f, tension + 0.2f);
            if (phase == Phase.Calm || phase == Phase.Relief)
            {
                Enter(Phase.Build);
            }
        }

        void Enter(Phase next)
        {
            phase = next;
            phaseTime = 0f;
            float hard = logic.Session.run.difficulty;
            switch (next)
            {
                case Phase.Calm: phaseLength = Range(35f, 60f) - hard * 6f; break;
                case Phase.Build: phaseLength = Range(45f, 80f); break;
                case Phase.Peak: phaseLength = Range(20f, 40f) + hard * 5f; break;
                case Phase.Relief: phaseLength = Range(25f, 45f) - hard * 4f; break;
            }
        }

        public void Tick(float delta)
        {
            elapsed += delta;
            phaseTime += delta;
            noise = Mathf.Max(0f, noise - delta * 0.35f);
            float pressure = 0f;
            foreach (Creature creature in logic.creatures.list)
            {
                pressure = Mathf.Max(pressure, creature.mood == Mood.Chase || creature.mood == Mood.Attack ? 1f : creature.mood == Mood.Investigate ? 0.45f : 0f);
            }
            tension = Mathf.MoveTowards(tension, Mathf.Clamp01(pressure + noise * 0.02f), delta * (pressure > tension ? 0.4f : 0.035f));
            if (phase == Phase.Build && tension > 0.8f)
            {
                Enter(Phase.Peak);
            }
            if (phaseTime > phaseLength)
            {
                Enter(phase == Phase.Calm ? Phase.Build : phase == Phase.Build ? Phase.Peak : phase == Phase.Peak ? Phase.Relief : Phase.Calm);
            }
            TickShifts(delta);
            TickEvents(delta);
        }

        // ------------------------------------------------------------------ creatures

        /// <summary>Patrols circle around the team while tension builds and drift away while it should rest.</summary>
        public Vector3 PatrolPoint(Creature creature, Vector3 from, NavUse use)
        {
            NavGrid nav = logic.Runtime.nav;
            var players = new List<PlayerInfo>();
            foreach (PlayerInfo info in logic.Session.players.Values)
            {
                if (info.Active)
                {
                    players.Add(info);
                }
            }
            if (players.Count > 0 && phase != Phase.Relief && random.NextDouble() < (phase == Phase.Peak ? 0.85 : phase == Phase.Build ? 0.6 : 0.25))
            {
                PlayerInfo near = players[random.Next(players.Count)];
                float inner = phase == Phase.Peak ? 7f : 13f;
                if (nav.RandomPoint(random, near.pose.pos, inner, inner + 14f, out Vector3 point, use))
                {
                    return point;
                }
            }
            for (int i = 0; i < 6; i++)
            {
                if (!nav.RandomPoint(random, from, 8f, 34f, out Vector3 point, use))
                {
                    continue;
                }
                bool crowded = false;
                foreach (PlayerInfo info in players)
                {
                    crowded |= phase == Phase.Relief && Creature.Flat(point, info.pose.pos) < 26f;
                }
                if (!crowded)
                {
                    return point;
                }
            }
            return from;
        }

        // ------------------------------------------------------------------ walls

        /// <summary>May the surroundings of this point change without anybody noticing?</summary>
        public bool Unseen(Vector3 point, float near)
        {
            GridOcclusion sight = logic.Runtime.occlusion;
            foreach (PlayerInfo info in logic.Session.players.Values)
            {
                if (!info.connected || !info.loaded)
                {
                    continue;
                }
                float distance = Creature.Flat(point, info.pose.pos);
                if (distance < near)
                {
                    return false;
                }
                Vector3 to = point + Vector3.up * 1.3f - info.Head;
                if (Vector3.Angle(info.Aim, to) < 68f && distance < 45f && sight.Clear(info.Head, point + Vector3.up * 1.3f))
                {
                    return false;
                }
            }
            return true;
        }

        /// <summary>Nobody sees any part of this wall or shelf, and nobody stands where it would appear.</summary>
        bool Hidden(EntityDef shift)
        {
            if (shift.text != "aisle")
            {
                return Unseen(shift.pos, 2.6f);
            }
            for (int k = -1; k <= 1; k++)
            {
                // the shelves are low, so the test looks at a point above them
                Vector3 point = shift.pos + (shift.a == 0 ? Vector3.forward * (k * 3.4f) : Vector3.zero) + Vector3.up * 0.8f;
                if (!Unseen(point, 3.4f))
                {
                    return false;
                }
            }
            return true;
        }

        /// <summary>Several places change at once, as far as nobody is looking.</summary>
        public void Rearrange(int count)
        {
            var options = new List<EntityDef>(shifts);
            while (count > 0 && options.Count > 0)
            {
                int at = random.Next(options.Count);
                EntityDef shift = options[at];
                options.RemoveAt(at);
                if (Hidden(shift))
                {
                    logic.Session.SetState(shift.id, logic.Session.Get(shift.id) == 1 ? 0 : 1);
                    count--;
                }
            }
        }

        void TickShifts(float delta)
        {
            shiftTimer -= delta;
            if (shiftTimer > 0f || shifts.Count == 0)
            {
                return;
            }
            shiftTimer = Range(7f, 17f) - logic.Session.run.difficulty;
            // prefer places the team has just walked through
            EntityDef best = null;
            float score = float.MaxValue;
            foreach (EntityDef shift in shifts)
            {
                if (!Hidden(shift))
                {
                    continue;
                }
                float nearest = 80f;
                foreach (PlayerInfo info in logic.Session.players.Values)
                {
                    if (info.Active)
                    {
                        nearest = Mathf.Min(nearest, Creature.Flat(shift.pos, info.pose.pos));
                    }
                }
                float s = nearest + Range(0f, 22f);
                if (s < score)
                {
                    score = s;
                    best = shift;
                }
            }
            if (best != null)
            {
                logic.Session.SetState(best.id, logic.Session.Get(best.id) == 1 ? 0 : 1);
            }
        }

        // ------------------------------------------------------------------ events

        void TickEvents(float delta)
        {
            eventTimer -= delta;
            if (eventTimer > 0f)
            {
                return;
            }
            float mind = 0f;
            int count = 0;
            PlayerInfo chosen = null;
            foreach (PlayerInfo info in logic.Session.players.Values)
            {
                if (!info.Active)
                {
                    continue;
                }
                count++;
                mind += info.sanity;
                if (chosen == null || random.Next(count) == 0)
                {
                    chosen = info;
                }
            }
            if (chosen == null)
            {
                eventTimer = 5f;
                return;
            }
            mind /= count;
            eventTimer = Mathf.Lerp(16f, 46f, mind / 100f) * Range(0.7f, 1.4f) * (phase == Phase.Peak ? 0.6f : phase == Phase.Relief ? 1.8f : 1f);
            Fire(chosen);
        }

        void Fire(PlayerInfo near)
        {
            NavGrid nav = logic.Runtime.nav;
            Session session = logic.Session;
            for (int attempt = 0; attempt < 6; attempt++)
            {
                WorldEvent kind = Pick();
                if (kind == lastEvent)
                {
                    continue;
                }
                Vector3 place = near.pose.pos;
                switch (kind)
                {
                    case WorldEvent.Blackout:
                        session.Event(kind, Mathf.RoundToInt(Range(50f, 120f)), 0, place);
                        break;
                    case WorldEvent.Surge:
                        session.Event(kind, Mathf.RoundToInt(Range(15f, 40f)), 0, place);
                        break;
                    case WorldEvent.Drift:
                        if (!Drift(near))
                        {
                            continue;
                        }
                        break;
                    case WorldEvent.Figure:
                        if (!nav.RandomPoint(random, near.pose.pos, 12f, 24f, out place) || !Unseen(place, 9f))
                        {
                            continue;
                        }
                        session.Event(kind, random.Next(1 << 16), 0, place);
                        break;
                    default:
                        // sounds come from somewhere that cannot be seen
                        if (!nav.RandomPoint(random, near.pose.pos, 6f, 17f, out place) || logic.Runtime.occlusion.Clear(near.Head, place + Vector3.up))
                        {
                            continue;
                        }
                        session.Event(kind, random.Next(1 << 16), 0, place);
                        break;
                }
                lastEvent = kind;
                return;
            }
        }

        WorldEvent Pick()
        {
            double roll = random.NextDouble();
            if (roll < 0.20)
            {
                return WorldEvent.Steps;
            }
            if (roll < 0.36)
            {
                return WorldEvent.Whisper;
            }
            if (roll < 0.50)
            {
                return WorldEvent.Knock;
            }
            if (roll < 0.66)
            {
                return WorldEvent.Drift;
            }
            if (roll < 0.76)
            {
                return WorldEvent.Surge;
            }
            if (roll < 0.85)
            {
                return elapsed > 60f ? WorldEvent.Blackout : WorldEvent.Surge;
            }
            if (roll < 0.94)
            {
                return WorldEvent.Figure;
            }
            return WorldEvent.Scream;
        }

        /// <summary>Chairs have turned around, a box stands in the way.</summary>
        bool Drift(PlayerInfo near)
        {
            LevelBlueprint level = logic.Runtime.level;
            var options = new List<int>();
            for (int i = 0; i < level.props.Count; i++)
            {
                PropDef prop = level.props[i];
                if ((prop.flags & PropDef.Drift) != 0 && Creature.Flat(prop.pos, near.pose.pos) < 26f && Unseen(prop.pos, 3f))
                {
                    options.Add(i);
                }
            }
            if (options.Count == 0)
            {
                return false;
            }
            int index = options[random.Next(options.Count)];
            Vector3 at = level.props[index].pos;
            Vector3 to = at + new Vector3(Range(-1.4f, 1.4f), 0f, Range(-1.4f, 1.4f));
            if (level.CellOf(to) != level.CellOf(at))
            {
                to = at;
            }
            // it faces the player when he comes back
            float yaw = Mathf.Atan2(near.pose.pos.x - to.x, near.pose.pos.z - to.z) * Mathf.Rad2Deg;
                logic.Session.Event(WorldEvent.Drift, index, Mathf.RoundToInt(yaw * 10f), to);
            return true;
        }
    }
}
