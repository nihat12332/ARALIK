using System.Collections.Generic;
using UnityEngine;

namespace Aralik
{
    /// <summary>Level 1. Blind, but it hears everything. Walking slowly right past it is possible.</summary>
    public sealed class Listener : Creature
    {
        float listen;

        public override void Begin()
        {
            hearing = 1.15f + 0.12f * Hard;
            run = 4.7f + 0.15f * Hard;
            walk = 1.1f;
            strikeDamage = 42f;
            strikeWindup = 0.6f;
        }

        /// <summary>It only finds who it bumps into.</summary>
        protected override PlayerInfo Look()
        {
            foreach (PlayerInfo info in Prey())
            {
                float touch = info.Has(PoseFlags.Hidden) ? 0f : info.Has(PoseFlags.Crouch) ? 0.75f : 1.1f;
                if (Flat(pos, info.pose.pos) < touch && Mathf.Abs(info.pose.pos.y - pos.y) < 1.5f)
                {
                    return info;
                }
            }
            return null;
        }

        public override void Hear(Vector3 source, float loudness, NoiseKind noise, PlayerInfo who)
        {
            if (mood == Mood.Chase)
            {
                // it follows the newest sound
                float way = Nav.SoundDistance(source, pos, loudness * hearing);
                if (way <= loudness * hearing)
                {
                    lastKnown = source;
                    unseen = 0f;
                    if (who != null)
                    {
                        target = who;
                    }
                }
                return;
            }
            base.Hear(source, loudness, noise, who);
            if (mood == Mood.Investigate && who != null && Flat(pos, source) < 9f && loudness > 6f)
            {
                target = who;
                unseen = 0f;
                Set(Mood.Chase);
            }
        }

        protected override void Idle(float delta)
        {
            // stands still with a tilted head, the classic moment to hold one's breath
            listen += delta;
            flags = 1;
            if (listen > 5.5f)
            {
                listen = 0f;
                flags = 0;
                Set(Mood.Patrol);
            }
        }

        protected override void Changed(Mood before)
        {
            base.Changed(before);
            flags = 0;
        }

        protected override void Chase(float delta)
        {
            if (target == null || !target.Active)
            {
                Set(Mood.Search);
                return;
            }
            unseen += delta;
            float distance = Flat(pos, target.pose.pos);
            if (distance < strikeRange && !target.Has(PoseFlags.Hidden) && cooldown <= 0f)
            {
                Set(Mood.Attack);
                return;
            }
            if (!HasPath || Flat(Goal, lastKnown) > 1f)
            {
                if (!Go(lastKnown) && unseen > 1.5f)
                {
                    Set(Mood.Search);
                    return;
                }
            }
            if (Follow(run, delta) || unseen > 6f)
            {
                Set(Mood.Search);
            }
        }
    }

    /// <summary>Level 2. Eats light. Strong in the dark, helpless in a bright beam.</summary>
    public sealed class Dimmed : Creature
    {
        float burned;
        float swallow;

        public override void Begin()
        {
            sight = 21f;
            sightAngle = 200f;
            strikeDamage = 34f;
        }

        float Lit()
        {
            float light = R.Brightness(pos + Vector3.up * 1.2f);
            foreach (PlayerInfo info in Prey())
            {
                if (!info.Has(PoseFlags.Torch))
                {
                    continue;
                }
                Vector3 to = pos + Vector3.up * 1.3f - info.Head;
                float distance = to.magnitude;
                if (distance < 13f && Vector3.Angle(info.Aim, to) < 17f && Clear(info))
                {
                    light += 1.6f * (1f - distance / 16f);
                }
            }
            return light;
        }

        protected override float Visibility(PlayerInfo info)
        {
            // it does not see people, it sees lamps
            float factor = info.Has(PoseFlags.Torch) ? 1.3f : 0.38f;
            return factor * (info.Has(PoseFlags.Crouch) ? 0.75f : 1f);
        }

        protected override void Think(float delta)
        {
            float lit = Lit();
            float dark = Mathf.Clamp01(1f - lit * 1.4f);
            run = Mathf.Lerp(2.1f, 5.1f + 0.12f * Hard, dark);
            walk = Mathf.Lerp(0.9f, 1.7f, dark);
            if (lit > 0.9f && mood != Mood.Retreat)
            {
                burned += delta;
                flags = 2;
                if (burned > 2.4f + 0.5f * Hard)
                {
                    burned = 0f;
                    S.CreatureCue(id, CreatureView.CuePain, 0);
                    Set(Mood.Retreat);
                    return;
                }
            }
            else
            {
                burned = Mathf.Max(0f, burned - delta * 0.6f);
                flags = 0;
            }
            swallow -= delta;
            if (swallow <= 0f && mood == Mood.Chase && target != null && Flat(pos, target.pose.pos) < 8f)
            {
                swallow = 9f;
                S.CreatureCue(id, CreatureView.CueTorch, target.id);
            }
            base.Think(delta);
        }

        protected override void Patrol(float delta)
        {
            base.Patrol(delta);
        }
    }

    /// <summary>Level 3. Sits in the ventilation, waits for steps and searches the lockers.</summary>
    public sealed class Soot : Creature
    {
        readonly List<EntityDef> vents = new List<EntityDef>();
        EntityDef vent;
        float patience;
        EntityDef locker;

        public override void Begin()
        {
            foreach (EntityDef entity in R.level.entities)
            {
                if (entity.kind == EntityKind.Symbol && entity.text == "vent")
                {
                    vents.Add(entity);
                }
            }
            hearing = 1.05f;
            run = 5.0f + 0.12f * Hard;
            strikeDamage = 36f;
            sight = 13f;
            if (vents.Count > 0)
            {
                Enter(vents[Random.Next(vents.Count)]);
            }
        }

        void Enter(EntityDef where)
        {
            vent = where;
            pos = where.pos;
            flags = 1;      // not visible, only sounds
            patience = Range(6f, 16f);
            Set(Mood.Special);
        }

        protected override void Special(float delta)
        {
            // inside the duct: nobody can be hurt, but it moves along under the ceiling
            pace = 0f;
            patience -= delta;
            PlayerInfo prey = Nearest(out float distance);
            if (prey == null || vents.Count == 0)
            {
                return;
            }
            if (flags == 2)
            {
                // the grate rattles before it drops down
                if (timer > 1.7f)
                {
                    flags = 0;
                    pos = Nav.Snap(vent.pos, out Vector3 point, use, 6) ? point : vent.pos;
                    target = prey;
                    lastKnown = prey.pose.pos;
                    unseen = 0f;
                    Set(Mood.Chase);
                }
                return;
            }
            if (distance < 5.5f && Mathf.Abs(prey.pose.pos.y - vent.pos.y) < 3f && patience < 4f && !prey.Has(PoseFlags.Hidden)
                && (prey.Has(PoseFlags.Crouch) ? distance < 2.2f : true))
            {
                flags = 2;
                timer = 0f;
                S.CreatureCue(id, CreatureView.CueVent, vent.id);
                return;
            }
            if (patience <= 0f)
            {
                // crawl to a vent closer to the players, never closer than nine metres
                EntityDef best = null;
                float score = float.MaxValue;
                foreach (EntityDef option in vents)
                {
                    float d = Flat(option.pos, prey.pose.pos);
                    float s = Mathf.Abs(d - 12f) + Range(0f, 9f) + (d < 9f ? 40f : 0f) + (option == vent ? 8f : 0f);
                    if (s < score)
                    {
                        score = s;
                        best = option;
                    }
                }
                vent = best ?? vent;
                pos = vent.pos;
                patience = Range(7f, 15f);
                S.CreatureCue(id, CreatureView.CueCrawl, 0);
            }
        }

        public override void Hear(Vector3 source, float loudness, NoiseKind noise, PlayerInfo who)
        {
            if (mood == Mood.Special && flags == 1)
            {
                if (loudness > 9f && Flat(source, pos) < loudness * 1.6f)
                {
                    patience = Mathf.Min(patience, 1.5f);
                }
                return;
            }
            base.Hear(source, loudness, noise, who);
        }

        protected override void Search(float delta)
        {
            // lockers close to the place where the trail ended are opened one after the other
            if (locker == null && timer < 0.2f)
            {
                float best = 11f;
                foreach (EntityDef entity in R.level.entities)
                {
                    if (entity.kind == EntityKind.Hide && Flat(entity.pos, lastKnown) < best && Random.NextDouble() < 0.62 + 0.08 * Hard)
                    {
                        best = Flat(entity.pos, lastKnown);
                        locker = entity;
                    }
                }
                if (locker != null)
                {
                    Go(locker.pos + Quaternion.Euler(0f, locker.yaw, 0f) * Vector3.forward * 1.1f);
                }
            }
            if (locker != null)
            {
                if (!HasPath || Follow(2.6f, delta))
                {
                    Face(locker.pos, delta);
                    if (timer > 0.5f && Flat(pos, locker.pos) < 2.2f)
                    {
                        int inside = S.Get(locker.id);
                        S.Sound("locker", locker.pos + Vector3.up, 1f);
                        if (inside > 0 && S.players.TryGetValue((byte)(inside - 1), out PlayerInfo found))
                        {
                            S.Hurt(found, strikeDamage * 0.7f, HurtKind.Creature, pos);
                            target = found;
                            unseen = 0f;
                            locker = null;
                            Set(Mood.Chase);
                            return;
                        }
                    }
                    locker = null;
                    searches = 1;
                    timer = 1f;
                    Halt();
                }
                return;
            }
            base.Search(delta);
        }

        protected override void Changed(Mood before)
        {
            base.Changed(before);
            if (mood != Mood.Search)
            {
                locker = null;
            }
        }

        protected override void Patrol(float delta) => Home(delta);
        protected override void Retreat(float delta) => Home(delta);

        void Home(float delta)
        {
            if (vents.Count == 0)
            {
                base.Patrol(delta);
                return;
            }
            if (!HasPath)
            {
                EntityDef nearest = vents[0];
                foreach (EntityDef option in vents)
                {
                    if (Flat(option.pos, pos) < Flat(nearest.pos, pos))
                    {
                        nearest = option;
                    }
                }
                vent = nearest;
                if (!Go(vent.pos))
                {
                    Enter(vent);
                    return;
                }
            }
            if (Follow(2.4f, delta))
            {
                S.CreatureCue(id, CreatureView.CueVent, vent.id);
                Enter(vent);
            }
        }
    }

    /// <summary>Level 4. Drifts below the surface and freezes while somebody looks at it.</summary>
    public sealed class Still : Creature
    {
        float seenFor;
        float unseenFor;

        public override void Begin()
        {
            use = NavUse.Swim | NavUse.OpenDoors;
            sight = 26f;
            sightAngle = 360f;
            walk = 1.3f;
            run = 3.1f + 0.15f * Hard;
            strikeDamage = 45f;
            strikeWindup = 0.35f;
            strikeRange = 1.5f;
        }

        bool Wet(Vector3 p)
        {
            Vector2Int cell = R.level.CellOf(p);
            return R.water != null && R.level.C(cell.x, cell.y).Has(CellFlags.Water) && R.water.Depth(new Vector3(p.x, R.level.FloorAt(p), p.z)) > 0.35f;
        }

        protected override float Visibility(PlayerInfo info)
        {
            // ripples give swimmers away
            bool wet = Wet(info.pose.pos);
            return (wet ? 1.25f : 0.55f) * (info.Has(PoseFlags.Sprint) ? 1.3f : 1f);
        }

        protected override void Think(float delta)
        {
            bool watched = Watched(26f, out PlayerInfo watcher, 26f);
            flags = (byte)(watched ? 1 : 0);
            if (watched && mood != Mood.Attack && mood != Mood.Retreat)
            {
                seenFor += delta;
                unseenFor = 0f;
                Face(watcher.pose.pos, delta * 0.4f);
                // staring for a long time makes it sink away
                if (seenFor > 7f)
                {
                    seenFor = 0f;
                    S.CreatureCue(id, CreatureView.CueSink, 0);
                    Set(Mood.Retreat);
                }
                return;
            }
            unseenFor += delta;
            seenFor = Mathf.Max(0f, seenFor - delta * 0.5f);
            base.Think(delta);
        }

        protected override void Chase(float delta)
        {
            if (target != null && !Wet(target.pose.pos) && Flat(pos, target.pose.pos) > 2.4f)
            {
                // it does not leave the water for long
                unseen += delta * 1.5f;
            }
            base.Chase(delta);
        }

        public override void PlayerFell(PlayerInfo info)
        {
            base.PlayerFell(info);
            seenFor = 0f;
        }
    }

    /// <summary>Level 5. A polite guest without a face. It walks when nobody looks, and it hates being stared at.</summary>
    public sealed class Guest : Creature
    {
        float stare;
        float visit;

        public override void Begin()
        {
            sight = 24f;
            sightAngle = 240f;
            walk = 1.5f;
            run = 4.4f + 0.12f * Hard;
            strikeDamage = 40f;
        }

        protected override void Think(float delta)
        {
            bool watched = Watched(20f, out PlayerInfo watcher, 30f);
            if (mood == Mood.Special)
            {
                // offended: straight at whoever stared
                flags = 2;
                base.Think(delta);
                return;
            }
            if (watched)
            {
                stare += delta;
                flags = 1;
                Face(watcher.pose.pos, delta);
                S.CreatureCue(id, CreatureView.CueStare, watcher.id);
                if (stare > 3.6f - 0.35f * Hard)
                {
                    stare = 0f;
                    target = watcher;
                    lastKnown = watcher.pose.pos;
                    unseen = 0f;
                    visit = Range(9f, 15f);
                    Set(Mood.Special);
                    S.CreatureCue(id, CreatureView.CueAlert, 1);
                }
                return;
            }
            stare = Mathf.Max(0f, stare - delta * 0.8f);
            flags = 0;
            base.Think(delta);
        }

        protected override void Notice(PlayerInfo info)
        {
            if (mood == Mood.Special)
            {
                return;
            }
            base.Notice(info);
        }

        protected override void Chase(float delta)
        {
            // comes closer in silence, always just out of the corner of the eye
            if (target != null && Flat(pos, target.pose.pos) < 2.2f && cooldown <= 0f && timer > 5f)
            {
                S.Hurt(target, 12f, HurtKind.Creature, pos);
                S.CreatureCue(id, CreatureView.CueTouch, target.id);
                cooldown = 14f;
                Set(Mood.Retreat);
                return;
            }
            run = 2.3f;
            base.Chase(delta);
        }

        protected override void Special(float delta)
        {
            visit -= delta;
            run = 4.5f + 0.12f * Hard;
            base.Chase(delta);
            if (mood == Mood.Chase || mood == Mood.Search || visit <= 0f)
            {
                Set(visit <= 0f ? Mood.Retreat : Mood.Search);
            }
        }
    }

    /// <summary>Level 6. Calls with stolen voices and waits where the call came from.</summary>
    public sealed class Announcer : Creature
    {
        float call = 25f;
        Vector3 stage;

        public override void Begin()
        {
            sight = 18f;
            sightAngle = 120f;
            run = 4.5f + 0.12f * Hard;
            strikeDamage = 36f;
        }

        protected override void Think(float delta)
        {
            call -= delta;
            if (call <= 0f && (mood == Mood.Patrol || mood == Mood.Idle))
            {
                PlayerInfo prey = Loneliest();
                if (prey != null)
                {
                    call = Range(38f, 70f) - 4f * Hard;
                    // calls from around a corner, never from right behind somebody
                    if (Nav.RandomPoint(Random, prey.pose.pos, 9f, 20f, out stage, use))
                    {
                        Set(Mood.Special);
                    }
                }
            }
            base.Think(delta);
        }

        PlayerInfo Loneliest()
        {
            PlayerInfo best = null;
            float far = -1f;
            foreach (PlayerInfo info in Prey())
            {
                float nearest = 60f;
                foreach (PlayerInfo other in Prey())
                {
                    if (other != info)
                    {
                        nearest = Mathf.Min(nearest, Flat(info.pose.pos, other.pose.pos));
                    }
                }
                if (nearest > far)
                {
                    far = nearest;
                    best = info;
                }
            }
            return best;
        }

        protected override void Special(float delta)
        {
            if (flags == 0)
            {
                if (!HasPath && !Go(stage))
                {
                    Set(Mood.Patrol);
                    return;
                }
                if (Follow(2.6f, delta))
                {
                    flags = 1;
                    timer = 0f;
                    S.CreatureCue(id, CreatureView.CueMimic, Random.Next(1 << 20));
                }
                return;
            }
            // stands behind the shelf and repeats the call
            PlayerInfo prey = Nearest(out float distance);
            if (prey != null)
            {
                Face(prey.pose.pos, delta * 0.5f);
            }
            if (timer > 8f && searches > 0)
            {
                timer = 0f;
                searches--;
                S.CreatureCue(id, CreatureView.CueMimic, Random.Next(1 << 20));
            }
            if (timer > 14f)
            {
                flags = 0;
                Set(Mood.Patrol);
            }
        }

        protected override void Changed(Mood before)
        {
            base.Changed(before);
            flags = 0;
            if (mood == Mood.Special)
            {
                searches = 2;
            }
        }
    }

    /// <summary>Level 7. Keeps its distance, always at the end of the platform. Leaving somebody alone invites it closer.</summary>
    public sealed class Passenger : Creature
    {
        float bold;
        float place;

        public override void Begin()
        {
            sight = 34f;
            sightAngle = 360f;
            run = 5.0f + 0.12f * Hard;
            walk = 1.4f;
            strikeDamage = 44f;
        }

        protected override PlayerInfo Look() => mood == Mood.Special || mood == Mood.Chase || mood == Mood.Attack ? base.Look() : null;

        protected override void Think(float delta)
        {
            PlayerInfo prey = Nearest(out float distance);
            if (prey == null)
            {
                base.Think(delta);
                return;
            }
            float friends = 0f;
            foreach (PlayerInfo other in Prey())
            {
                if (other != prey && Flat(other.pose.pos, prey.pose.pos) < 13f)
                {
                    friends += 1f;
                }
            }
            bool watched = Watched(24f, out _, 38f);
            float growth = friends > 0f ? 0.35f : S.ConnectedCount > 1 ? 1.5f : 0.8f;
            bold = Mathf.Clamp(bold + delta * (watched ? -1.6f : growth * (0.8f + 0.2f * Hard)), 0f, 60f);
            flags = (byte)(watched ? 1 : 0);
            if (mood == Mood.Patrol || mood == Mood.Idle || mood == Mood.Investigate || mood == Mood.Search)
            {
                Stalk(prey, distance, watched, delta);
                return;
            }
            base.Think(delta);
        }

        /// <summary>The wanted distance shrinks with its courage.</summary>
        void Stalk(PlayerInfo prey, float distance, bool watched, float delta)
        {
            float wanted = Mathf.Lerp(27f, 7f, bold / 42f);
            if (bold > 42f && distance < 13f)
            {
                target = prey;
                lastKnown = prey.pose.pos;
                unseen = 0f;
                bold = 0f;
                Set(Mood.Chase);
                return;
            }
            place -= delta;
            if (watched && distance > 9f)
            {
                Halt();
                Face(prey.pose.pos, delta);
                return;
            }
            if (place <= 0f || !HasPath)
            {
                place = Range(2.5f, 5f);
                if (Mathf.Abs(distance - wanted) > 4f)
                {
                    if (Nav.RandomPoint(Random, prey.pose.pos, wanted * 0.85f, wanted * 1.2f, out Vector3 point, use))
                    {
                        Go(point);
                    }
                }
                else
                {
                    Halt();
                }
            }
            if (HasPath)
            {
                Follow(distance > wanted + 12f ? 3.6f : distance < wanted - 5f ? 3.2f : walk, delta);
            }
            else
            {
                Face(prey.pose.pos, delta);
            }
        }

        protected override void Changed(Mood before)
        {
            base.Changed(before);
            if (mood == Mood.Retreat)
            {
                bold = 0f;
            }
        }
    }

    /// <summary>Level 8. Friendly as long as everybody behaves. Runs in pairs, looks under beds and into sheds.</summary>
    public sealed class Neighbour : Creature
    {
        float suspicion;
        float greet;
        EntityDef place;

        public override void Begin()
        {
            sight = 22f;
            sightAngle = 150f;
            run = 4.6f + 0.12f * Hard;
            walk = 1.15f;
            strikeDamage = 34f;
        }

        protected override void Notice(PlayerInfo info)
        {
            if (mood == Mood.Chase || mood == Mood.Attack)
            {
                base.Notice(info);
                return;
            }
            // running, crawling through gardens and torches in the face are not what good neighbours do
            float distance = Flat(pos, info.pose.pos);
            float rude = 0.12f;
            rude += info.Has(PoseFlags.Sprint) ? 0.9f : 0f;
            rude += info.Has(PoseFlags.Crouch) ? 0.35f : 0f;
            rude += info.Has(PoseFlags.Torch) && Vector3.Angle(info.Aim, pos + Vector3.up * 1.5f - info.Head) < 16f ? 0.8f : 0f;
            rude += distance < 4f ? 0.7f : 0f;
            suspicion += rude * 0.033f * (0.8f + 0.25f * Hard) * 2f;
            lastKnown = info.pose.pos;
            target = info;
            flags = (byte)(suspicion > 0.55f ? 2 : 1);
            greet -= 0.033f;
            if (greet <= 0f)
            {
                greet = 9f;
                S.CreatureCue(id, CreatureView.CueGreet, info.id);
            }
            if (suspicion >= 1f)
            {
                suspicion = 0.6f;
                unseen = 0f;
                Set(Mood.Chase);
                foreach (Creature other in H.list)
                {
                    if (other != this && other is Neighbour friend && Flat(other.pos, pos) < 30f)
                    {
                        friend.Called(info);
                    }
                }
            }
        }

        void Called(PlayerInfo info)
        {
            target = info;
            lastKnown = info.pose.pos;
            unseen = 0.5f;
            Set(Mood.Chase);
        }

        protected override void Think(float delta)
        {
            suspicion = Mathf.Max(0f, suspicion - delta * 0.05f);
            if (mood != Mood.Chase && mood != Mood.Attack && target != null && target.Active && !target.Has(PoseFlags.Hidden)
                && Flat(pos, target.pose.pos) < 9f && Clear(target) && suspicion > 0.05f)
            {
                // stands there and waves
                PlayerInfo seen = Look();
                if (seen != null)
                {
                    Notice(seen);
                    if (mood != Mood.Chase)
                    {
                        Halt();
                        Face(target.pose.pos, delta);
                        return;
                    }
                }
            }
            else if (mood != Mood.Chase)
            {
                flags = 0;
            }
            base.Think(delta);
        }

        protected override void Search(float delta)
        {
            if (place == null && timer < 0.2f)
            {
                float best = 13f;
                foreach (EntityDef entity in R.level.entities)
                {
                    if (entity.kind == EntityKind.Hide && Flat(entity.pos, lastKnown) < best)
                    {
                        best = Flat(entity.pos, lastKnown);
                        place = entity;
                    }
                }
                if (place != null && !Go(place.pos + Quaternion.Euler(0f, place.yaw, 0f) * Vector3.forward * 1.1f))
                {
                    place = null;
                }
            }
            if (place == null)
            {
                base.Search(delta);
                return;
            }
            if (HasPath && !Follow(2.2f, delta))
            {
                return;
            }
            // knocks first, that is the chance to get out
            Face(place.pos, delta);
            if (timer < 40f)
            {
                timer = 40f;
                S.CreatureCue(id, CreatureView.CueKnock, place.id);
            }
            if (timer < 43f)
            {
                return;
            }
            int inside = S.Get(place.id);
            S.Sound("locker", place.pos + Vector3.up, 1f);
            if (inside > 0 && S.players.TryGetValue((byte)(inside - 1), out PlayerInfo found))
            {
                S.Hurt(found, strikeDamage, HurtKind.Creature, pos);
                target = found;
                unseen = 0f;
                place = null;
                Set(Mood.Chase);
                return;
            }
            place = null;
            searches = 1;
            timer = 1f;
        }
    }

    /// <summary>Hidden level. Copies of the team that do what the team does, a moment later.</summary>
    public sealed class Double : Creature
    {
        readonly Queue<Vector3> trail = new Queue<Vector3>();
        float sample;
        float anger;

        public override void Begin()
        {
            sight = 14f;
            sightAngle = 160f;
            run = 4.6f;
            walk = 1.6f;
            strikeDamage = 30f;
        }

        protected override void Patrol(float delta)
        {
            PlayerInfo prey = Nearest(out float distance);
            if (prey == null)
            {
                base.Patrol(delta);
                return;
            }
            sample -= delta;
            if (sample <= 0f)
            {
                sample = 0.4f;
                trail.Enqueue(prey.pose.pos);
            }
            if (trail.Count > 24 && !HasPath)
            {
                Go(trail.Dequeue());
            }
            if (HasPath)
            {
                Follow(walk, delta);
            }
            anger += distance < 7f ? delta : -delta * 0.3f;
            anger = Mathf.Max(0f, anger);
            if (anger > 5f)
            {
                anger = 0f;
                target = prey;
                lastKnown = prey.pose.pos;
                Set(Mood.Chase);
            }
        }

        protected override PlayerInfo Look() => mood == Mood.Chase || mood == Mood.Attack ? base.Look() : null;
    }
}
