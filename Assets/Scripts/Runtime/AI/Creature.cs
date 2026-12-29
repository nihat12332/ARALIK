using System;
using System.Collections.Generic;
using UnityEngine;

namespace Aralik
{
    public enum Mood : byte { Idle, Patrol, Investigate, Chase, Search, Attack, Retreat, Special }

    /// <summary>Mind of a creature. Runs on the host only; every peer sees it through a CreatureView.</summary>
    public abstract class Creature
    {
        public CreatureHost H;
        public int id;
        public string kind;
        public Vector3 pos;
        public float yaw;
        public Mood mood = Mood.Patrol;
        public byte flags;                  // meaning depends on the creature, sent to the views
        public float pace;                  // current ground speed

        protected NavGrid Nav => H.logic.Runtime.nav;
        protected LevelRuntime R => H.logic.Runtime;
        protected Session S => H.logic.Session;
        protected System.Random Random => H.logic.random;
        protected float Hard => H.logic.Session.run.difficulty;

        protected NavUse use = NavUse.OpenDoors;
        protected float turnRate = 300f;
        protected float strikeRange = 1.35f;
        protected float strikeDamage = 38f;
        protected float strikeWindup = 0.55f;
        protected float sight = 17f;
        protected float sightAngle = 130f;
        protected float hearing = 1f;
        protected float walk = 1.25f, run = 4.3f;

        readonly List<Vector3> path = new List<Vector3>();
        int step;
        Vector3 pathGoal;
        float repath;
        protected float timer;              // time in the current mood
        protected float cooldown;
        protected PlayerInfo target;
        protected Vector3 lastKnown;
        protected float unseen;             // seconds since the target was sensed
        protected int searches;
        float stuck;
        Vector3 stuckAt;
        float doorWait;

        protected float Range(float a, float b) => a + (float)Random.NextDouble() * (b - a);

        public virtual void Begin() { }

        public void Update(float delta)
        {
            timer += delta;
            cooldown = Mathf.Max(0f, cooldown - delta);
            pace = 0f;
            Think(delta);
            Stuck(delta);
        }

        protected virtual void Think(float delta)
        {
            PlayerInfo seen = mood == Mood.Retreat ? null : Look();
            if (seen != null)
            {
                Notice(seen);
            }
            switch (mood)
            {
                case Mood.Idle: Idle(delta); break;
                case Mood.Patrol: Patrol(delta); break;
                case Mood.Investigate: Investigate(delta); break;
                case Mood.Chase: Chase(delta); break;
                case Mood.Search: Search(delta); break;
                case Mood.Attack: Attack(delta); break;
                case Mood.Retreat: Retreat(delta); break;
                case Mood.Special: Special(delta); break;
            }
        }

        public void Set(Mood next)
        {
            if (mood == next)
            {
                return;
            }
            Mood before = mood;
            mood = next;
            timer = 0f;
            path.Clear();
            Changed(before);
        }

        /// <summary>Audible reaction so that players always know when something has changed its mind.</summary>
        protected virtual void Changed(Mood before)
        {
            if (mood == Mood.Chase && before != Mood.Attack)
            {
                S.CreatureCue(id, CreatureView.CueAlert, 0);
            }
            else if (mood == Mood.Search && before == Mood.Chase)
            {
                S.CreatureCue(id, CreatureView.CueLost, 0);
                searches = 2 + Random.Next(3);
            }
        }

        // ------------------------------------------------------------------ senses

        protected IEnumerable<PlayerInfo> Prey()
        {
            foreach (PlayerInfo info in S.players.Values)
            {
                if (info.Active && !info.Has(PoseFlags.OnTrain))
                {
                    yield return info;
                }
            }
        }

        public static float Flat(Vector3 a, Vector3 b)
        {
            float x = a.x - b.x;
            float z = a.z - b.z;
            return Mathf.Sqrt(x * x + z * z);
        }

        protected virtual float EyeHeight => 1.6f;

        protected bool Clear(PlayerInfo info) => R.occlusion.Clear(pos + Vector3.up * EyeHeight, info.Head);

        /// <summary>How far away a player can be made out. Light, movement and stance matter.</summary>
        protected virtual float Visibility(PlayerInfo info)
        {
            float light = Mathf.Clamp01(R.Brightness(info.Head) * 1.6f);
            float factor = Mathf.Lerp(0.42f, 1f, light);
            if (info.Has(PoseFlags.Torch))
            {
                factor = Mathf.Max(factor, 1.15f);
            }
            if (info.Has(PoseFlags.Crouch))
            {
                factor *= 0.62f;
            }
            if (info.Has(PoseFlags.Sprint))
            {
                factor *= 1.2f;
            }
            return factor;
        }

        protected virtual PlayerInfo Look()
        {
            PlayerInfo best = null;
            float bestScore = float.MaxValue;
            Vector3 forward = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            foreach (PlayerInfo info in Prey())
            {
                if (info.Has(PoseFlags.Hidden))
                {
                    continue;
                }
                float distance = Flat(pos, info.pose.pos);
                float limit = sight * Visibility(info) * (mood == Mood.Chase ? 1.35f : 1f);
                if (distance > limit)
                {
                    continue;
                }
                Vector3 to = info.pose.pos - pos;
                to.y = 0f;
                float angle = Vector3.Angle(forward, to);
                if (distance > 1.8f && angle > sightAngle * 0.5f * (mood == Mood.Chase ? 1.5f : 1f))
                {
                    continue;
                }
                if (!Clear(info))
                {
                    continue;
                }
                float score = distance * (info == target ? 0.7f : 1f);
                if (score < bestScore)
                {
                    bestScore = score;
                    best = info;
                }
            }
            return best;
        }

        protected virtual void Notice(PlayerInfo info)
        {
            target = info;
            lastKnown = info.pose.pos;
            unseen = 0f;
            if (mood != Mood.Chase && mood != Mood.Attack)
            {
                Set(Mood.Chase);
            }
        }

        /// <summary>Loudness is the distance in metres at which a sound is just audible.</summary>
        public virtual void Hear(Vector3 source, float loudness, NoiseKind noise, PlayerInfo who)
        {
            if (mood == Mood.Attack || mood == Mood.Retreat || mood == Mood.Special)
            {
                return;
            }
            float limit = loudness * hearing;
            float way = Nav.SoundDistance(source, pos, limit);
            if (way > limit)
            {
                return;
            }
            if (mood == Mood.Chase && unseen < 1.2f && noise != NoiseKind.Decoy)
            {
                return;
            }
            // the further away, the less exact
            float error = Mathf.Clamp(way * 0.14f, 0f, 4f);
            Vector3 guess = source + new Vector3(Range(-error, error), 0f, Range(-error, error));
            lastKnown = Nav.Snap(guess, out Vector3 point, use, 8) ? point : source;
            unseen = 0.5f;
            Set(Mood.Investigate);
            path.Clear();
            timer = 0f;
        }

        // ------------------------------------------------------------------ moods

        protected virtual void Idle(float delta)
        {
            if (timer > Range(2.5f, 5f))
            {
                Set(Mood.Patrol);
            }
        }

        protected virtual void Patrol(float delta)
        {
            if (path.Count == 0)
            {
                Vector3 goal = H.logic.director.PatrolPoint(this, pos, use);
                if (!Go(goal))
                {
                    return;
                }
            }
            if (Follow(walk, delta))
            {
                Set(Mood.Idle);
            }
        }

        protected virtual void Investigate(float delta)
        {
            if (path.Count == 0 && !Go(lastKnown))
            {
                Set(Mood.Search);
                return;
            }
            if (Follow(Mathf.Lerp(walk, run, 0.55f), delta) || timer > 25f)
            {
                searches = 1 + Random.Next(3);
                Set(Mood.Search);
            }
        }

        protected virtual void Chase(float delta)
        {
            if (target == null || !target.Active)
            {
                Set(Mood.Search);
                return;
            }
            bool seen = !target.Has(PoseFlags.Hidden) && Clear(target) && Flat(pos, target.pose.pos) < sight * 1.5f;
            if (seen)
            {
                lastKnown = target.pose.pos;
                unseen = 0f;
            }
            else
            {
                unseen += delta;
                if (unseen < 0.8f)
                {
                    lastKnown = target.pose.pos;    // it heard where the steps went
                }
            }
            float distance = Flat(pos, target.pose.pos);
            if (seen && distance < strikeRange && Mathf.Abs(target.pose.pos.y - pos.y) < 1.6f && cooldown <= 0f)
            {
                Set(Mood.Attack);
                return;
            }
            repath -= delta;
            if (repath <= 0f || path.Count == 0)
            {
                repath = 0.35f;
                if (!Go(lastKnown) && unseen > 2f)
                {
                    Set(Mood.Search);
                    return;
                }
            }
            if (Follow(run, delta) && !seen)
            {
                Set(Mood.Search);
            }
            else if (unseen > 9f)
            {
                Set(Mood.Search);
            }
        }

        protected virtual void Search(float delta)
        {
            if (path.Count == 0)
            {
                if (timer < 1.3f)
                {
                    yaw += Mathf.Sin(timer * 4f) * 90f * delta;
                    return;
                }
                if (searches-- <= 0)
                {
                    Set(Mood.Patrol);
                    return;
                }
                if (Nav.RandomPoint(Random, lastKnown, 2f, 9f, out Vector3 point, use))
                {
                    Go(point);
                }
                timer = 0f;
                return;
            }
            if (Follow(Mathf.Lerp(walk, run, 0.35f), delta))
            {
                timer = 0f;
                path.Clear();
            }
        }

        bool struck;

        protected virtual void Attack(float delta)
        {
            if (target == null)
            {
                Set(Mood.Search);
                return;
            }
            if (timer <= delta * 1.5f)
            {
                struck = false;
                S.CreatureCue(id, CreatureView.CueAttack, Mathf.RoundToInt(strikeWindup * 100f));
            }
            Face(target.pose.pos, delta * 1.4f);
            if (!struck && timer >= strikeWindup)
            {
                struck = true;
                // stepping back in time is rewarded
                if (target.Active && Flat(pos, target.pose.pos) < strikeRange + 0.55f && Clear(target))
                {
                    Strike(target);
                }
            }
            if (timer > strikeWindup + 0.75f)
            {
                cooldown = 0.9f;
                Set(Mood.Chase);
            }
        }

        protected virtual void Strike(PlayerInfo info)
        {
            S.Hurt(info, strikeDamage * (0.8f + 0.2f * Hard), HurtKind.Creature, pos);
            if (info.hp - strikeDamage <= 5f)
            {
                PlayerFell(info);
            }
        }

        /// <summary>After somebody went down the creature leaves so that friends have a chance to help.</summary>
        public virtual void PlayerFell(PlayerInfo info)
        {
            if (Flat(pos, info.pose.pos) < 14f)
            {
                target = null;
                Set(Mood.Retreat);
            }
        }

        protected virtual void Retreat(float delta)
        {
            if (path.Count == 0)
            {
                Nav.RandomPoint(Random, pos, 14f, 34f, out Vector3 point, use);
                if (!Go(point) && timer > 3f)
                {
                    Set(Mood.Patrol);
                    return;
                }
            }
            if (Follow(Mathf.Lerp(walk, run, 0.7f), delta) || timer > 16f)
            {
                Set(Mood.Patrol);
            }
        }

        protected virtual void Special(float delta) => Set(Mood.Patrol);

        /// <summary>A player has just climbed into a hiding place. Being watched while doing so is a bad idea.</summary>
        public virtual void Hidden(PlayerInfo info, EntityDef place)
        {
            if (mood == Mood.Chase && target == info && Flat(pos, place.pos) < 9f && R.occlusion.Clear(pos + Vector3.up * EyeHeight, place.pos + Vector3.up))
            {
                S.Hurt(info, strikeDamage * 0.6f, HurtKind.Creature, pos);
            }
        }

        // ------------------------------------------------------------------ moving

        protected bool Go(Vector3 goal)
        {
            pathGoal = goal;
            step = 1;
            if (!Nav.FindPath(pos, goal, path, use) || path.Count < 2)
            {
                path.Clear();
                return false;
            }
            return true;
        }

        protected bool HasPath => path.Count > 0;
        protected void Halt() => path.Clear();
        protected Vector3 Goal => pathGoal;

        /// <summary>Walks along the path. True at the end of it.</summary>
        protected bool Follow(float speed, float delta)
        {
            if (step >= path.Count)
            {
                path.Clear();
                return true;
            }
            if (doorWait > 0f)
            {
                doorWait -= delta;
                return false;
            }
            Vector3 next = path[step];
            Vector3 to = next - pos;
            to.y = 0f;
            float distance = to.magnitude;
            float travel = speed * delta;
            if (distance <= Mathf.Max(travel, 0.12f))
            {
                pos = new Vector3(next.x, pos.y, next.z);
                step++;
            }
            else
            {
                Vector3 direction = to / distance;
                Face(pos + direction, delta);
                // slow down for sharp turns, bodies have weight
                float facing = Vector3.Dot(Quaternion.Euler(0f, yaw, 0f) * Vector3.forward, direction);
                float eased = travel * Mathf.Lerp(0.25f, 1f, Mathf.Clamp01(facing * 1.4f));
                Door(pos, pos + direction * 0.7f);
                pos += direction * eased;
            }
            float floor = R.level.FloorAt(pos);
            pos.y = Mathf.MoveTowards(pos.y, floor, delta * 5f);
            pace = speed;
            return false;
        }

        void Door(Vector3 a, Vector3 b)
        {
            Vector2Int from = R.level.CellOf(a);
            Vector2Int to = R.level.CellOf(b);
            if (from == to)
            {
                return;
            }
            int dir = to.x > from.x ? 0 : to.y > from.y ? 1 : to.x < from.x ? 2 : 3;
            if (Nav.EdgeState(from.x, from.y, dir) != 1)
            {
                return;
            }
            foreach (EntityDef entity in R.level.entities)
            {
                if (entity.kind != EntityKind.Door)
                {
                    continue;
                }
                bool same = entity.x == from.x && entity.z == from.y && entity.dir == dir;
                bool other = entity.x == to.x && entity.z == to.y && entity.dir == LevelBlueprint.Opposite(dir);
                if ((same || other) && S.Get(entity.id) == DoorView.Closed)
                {
                    S.SetState(entity.id, DoorView.Open);
                    doorWait = mood == Mood.Chase ? 0.35f : 0.8f;
                    return;
                }
            }
        }

        protected void Face(Vector3 point, float delta)
        {
            Vector3 to = point - pos;
            if (to.x * to.x + to.z * to.z > 0.0004f)
            {
                yaw = Mathf.MoveTowardsAngle(yaw, Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg, turnRate * delta);
            }
        }

        void Stuck(float delta)
        {
            if (pace < 0.2f)
            {
                stuck = 0f;
                stuckAt = pos;
                return;
            }
            if ((pos - stuckAt).sqrMagnitude > 0.35f)
            {
                stuckAt = pos;
                stuck = 0f;
                return;
            }
            stuck += delta;
            if (stuck > 3f)
            {
                stuck = 0f;
                path.Clear();
                if (Nav.Snap(pos, out Vector3 free, use, 10))
                {
                    pos = free;
                }
            }
        }

        /// <summary>Is any player looking roughly at this creature with a free line of sight?</summary>
        protected bool Watched(float cone, out PlayerInfo watcher, float far = 40f)
        {
            watcher = null;
            foreach (PlayerInfo info in Prey())
            {
                Vector3 to = pos + Vector3.up * 1.2f - info.Head;
                float distance = to.magnitude;
                if (distance > far || Vector3.Angle(info.Aim, to) > cone)
                {
                    continue;
                }
                float light = R.Brightness(pos + Vector3.up) + (info.Has(PoseFlags.Torch) && distance < 22f ? 1f : 0f);
                if (light > 0.05f && Clear(info))
                {
                    watcher = info;
                    return true;
                }
            }
            return false;
        }

        protected PlayerInfo Nearest(out float distance)
        {
            PlayerInfo best = null;
            distance = float.MaxValue;
            foreach (PlayerInfo info in Prey())
            {
                float d = Flat(pos, info.pose.pos);
                if (d < distance)
                {
                    distance = d;
                    best = info;
                }
            }
            return best;
        }

        public virtual void Dispose() { }
    }

    /// <summary>Owns all creatures of the level, spreads their thinking over time and sends them to the clients.</summary>
    public sealed class CreatureHost : IDisposable
    {
        public readonly LevelLogic logic;
        public readonly List<Creature> list = new List<Creature>();
        readonly NetWriter snapshot = new NetWriter();
        readonly Dictionary<int, float> debt = new Dictionary<int, float>();
        float sendTimer;
        int nextId = 1;
        public float quiet = 20f;           // nobody is hunted during the first seconds

        public CreatureHost(LevelLogic logic)
        {
            this.logic = logic;
        }

        public Creature Spawn(SpawnDef spawn)
        {
            Creature creature = CreatureKinds.Make(spawn.creature);
            if (creature == null)
            {
                return null;
            }
            creature.H = this;
            creature.id = nextId++;
            creature.kind = spawn.creature;
            creature.pos = logic.Runtime.nav.Snap(spawn.pos, out Vector3 point, NavUse.Swim | NavUse.OpenDoors, 10) ? point : spawn.pos;
            creature.yaw = spawn.yaw;
            list.Add(creature);
            creature.Begin();
            return creature;
        }

        public void Noise(Vector3 position, float loudness, NoiseKind kind, PlayerInfo who)
        {
            if (quiet > 0f)
            {
                return;
            }
            foreach (Creature creature in list)
            {
                creature.Hear(position, loudness, kind, who);
            }
        }

        public void Hidden(PlayerInfo who, EntityDef place)
        {
            foreach (Creature creature in list)
            {
                creature.Hidden(who, place);
            }
        }

        public void PlayerFell(PlayerInfo who)
        {
            foreach (Creature creature in list)
            {
                creature.PlayerFell(who);
            }
        }

        public void Tick(float delta)
        {
            quiet -= delta;
            foreach (Creature creature in list)
            {
                debt.TryGetValue(creature.id, out float waited);
                waited += delta;
                float nearest = float.MaxValue;
                foreach (PlayerInfo info in logic.Session.players.Values)
                {
                    if (info.connected && info.loaded)
                    {
                        nearest = Mathf.Min(nearest, Creature.Flat(creature.pos, info.pose.pos));
                    }
                }
                // far creatures think less often
                float interval = nearest < 24f ? 0.033f : nearest < 48f ? 0.1f : 0.25f;
                if (waited >= interval)
                {
                    creature.Update(Mathf.Min(waited, 0.3f));
                    waited = 0f;
                }
                debt[creature.id] = waited;
            }
            sendTimer -= delta;
            if (sendTimer <= 0f)
            {
                sendTimer = 0.08f;
                Send();
            }
        }

        void Send()
        {
            snapshot.Reset();
            snapshot.Float(logic.Session.Now).Byte(list.Count);
            foreach (Creature creature in list)
            {
                snapshot.Byte(creature.id).Byte(CreatureKinds.IndexOf(creature.kind)).Pos(creature.pos).Angle(creature.yaw)
                    .Byte((int)creature.mood).Byte(creature.flags).Byte(Mathf.RoundToInt(Mathf.Clamp(creature.pace, 0f, 12f) * 20f));
            }
            logic.Session.SendCreatures(snapshot);
            Game.I.CreatureSnapshot(new NetReader().Set(snapshot.data, 0, snapshot.length));
        }

        public void Dispose()
        {
            foreach (Creature creature in list)
            {
                creature.Dispose();
            }
            list.Clear();
        }
    }

    public static class CreatureKinds
    {
        static readonly string[] names =
        {
            "dinleyen", "sonuk", "kurum", "durgun", "konuk", "anonscu", "yolcu", "komsu_e", "komsu_k", "esik",
            "gozcu", "bekci", "kuklaci", "kukla",
        };

        public static int IndexOf(string kind) => Mathf.Max(0, Array.IndexOf(names, kind));
        public static string NameOf(int index) => names[Mathf.Clamp(index, 0, names.Length - 1)];
        public static int Count => names.Length;

        public static Creature Make(string kind)
        {
            switch (kind)
            {
                case "dinleyen": return new Listener();
                case "sonuk": return new Dimmed();
                case "kurum": return new Soot();
                case "durgun": return new Still();
                case "konuk": return new Guest();
                case "anonscu": return new Announcer();
                case "yolcu": return new Passenger();
                case "komsu_e":
                case "komsu_k": return new Neighbour();
                case "esik": return new Double();
                case "gozcu": return new Watcher();
                case "bekci": return new Gatekeeper();
                case "kuklaci": return new Puppeteer();
                case "kukla": return new Puppet();
                default: return null;
            }
        }
    }
}
