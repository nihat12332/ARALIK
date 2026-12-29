using System.Collections.Generic;
using UnityEngine;

namespace Aralik
{
    /// <summary>
    /// The Watcher. Stands at the far end of a dark corridor and looks. Whenever nobody pays attention it is a little closer.
    /// A glance keeps it in its place, walking towards it makes it step back into the dark.
    /// </summary>
    public sealed class Watcher : Creature
    {
        const int Patient = 5;

        PlayerInfo chosen;
        int stage;              // how often it has come closer without being noticed
        float looked;           // seconds somebody has looked at it here
        float ignored;          // seconds nobody has
        float wait;

        protected override float EyeHeight => 2.1f;

        public override void Begin()
        {
            sight = 40f;
            sightAngle = 360f;
            walk = 1.5f;
            run = 5.3f + 0.15f * Hard;
            strikeDamage = 26f + 3f * Hard;
            strikeWindup = 0.45f;
            strikeRange = 1.7f;
            wait = Range(25f, 45f) - 5f * Hard;
            flags = 3;          // not here yet
            Set(Mood.Special);
        }

        protected override PlayerInfo Look() => null;       // it decides itself when to come

        public override void Hear(Vector3 source, float loudness, NoiseKind noise, PlayerInfo who) { }

        float Distance => Mathf.Lerp(30f, 7.5f, stage / (float)Patient);

        /// <summary>A dark place with a free view of somebody who is looking elsewhere.</summary>
        bool Place()
        {
            chosen = null;
            foreach (PlayerInfo info in Prey())
            {
                if (!info.Has(PoseFlags.Hidden) && (chosen == null || Random.NextDouble() < 0.5))
                {
                    chosen = info;
                }
            }
            if (chosen == null)
            {
                return false;
            }
            float wanted = Distance;
            Vector3 best = Vector3.zero;
            float score = float.MaxValue;
            for (int i = 0; i < 18; i++)
            {
                if (!Nav.RandomPoint(Random, chosen.pose.pos, Mathf.Max(6f, wanted - 5f), wanted + 7f, out Vector3 point, NavUse.OpenDoors))
                {
                    continue;
                }
                Vector3 head = point + Vector3.up * EyeHeight;
                if (!R.occlusion.Clear(head, chosen.Head) || !H.logic.director.Unseen(point, 6f))
                {
                    continue;
                }
                float s = R.Brightness(point + Vector3.up) * 9f + Mathf.Abs(Flat(point, chosen.pose.pos) - wanted) * 0.5f + Range(0f, 3f);
                if (s < score)
                {
                    score = s;
                    best = point;
                }
            }
            if (score == float.MaxValue)
            {
                return false;
            }
            pos = best;
            Face(chosen.pose.pos, 10f);
            flags = 1;
            looked = ignored = 0f;
            return true;
        }

        void Leave(float seconds)
        {
            flags = 3;
            wait = seconds;
            timer = 0f;
        }

        protected override void Special(float delta)
        {
            if (flags == 3)
            {
                wait -= delta;
                if (wait <= 0f && !Place())
                {
                    wait = Range(3f, 7f);
                }
                return;
            }
            PlayerInfo near = Nearest(out float distance);
            if (near == null || chosen == null || !chosen.Active)
            {
                Leave(Range(12f, 25f));
                return;
            }
            Face(chosen.pose.pos, delta * 0.25f);
            bool watched = Watched(30f, out _, 42f);
            flags = (byte)(watched ? 1 : 2);
            if (watched)
            {
                looked += delta;
                ignored = 0f;
                if (distance < 6.5f || looked > 6.5f)
                {
                    // noticed. It takes one step back into the dark and waits
                    S.CreatureCue(id, CreatureView.CueVanish, 0);
                    stage = Mathf.Max(0, stage - 2);
                    Leave(Range(14f, 30f) - 3f * Hard);
                }
                return;
            }
            ignored += delta;
            if (ignored < 5f - 0.6f * Hard)
            {
                return;
            }
            stage++;
            if (stage > Patient && S.run.difficulty > 0 && distance < 16f)
            {
                stage = 1;
                target = chosen;
                lastKnown = chosen.pose.pos;
                unseen = 0f;
                flags = 0;
                Set(Mood.Chase);
                return;
            }
            stage = Mathf.Min(stage, Patient);
            if (!Place())
            {
                Leave(Range(6f, 12f));
            }
        }

        protected override void Chase(float delta)
        {
            flags = 0;
            // a short rush, not a hunt
            if (timer > 6.5f)
            {
                Set(Mood.Retreat);
                return;
            }
            base.Chase(delta);
        }

        protected override void Strike(PlayerInfo info)
        {
            base.Strike(info);
            S.DrainMind(info, 22f);
            Set(Mood.Retreat);
        }

        protected override void Search(float delta) => Set(Mood.Retreat);
        protected override void Patrol(float delta) => Set(Mood.Special);

        protected override void Retreat(float delta)
        {
            S.CreatureCue(id, CreatureView.CueVanish, 0);
            Leave(Range(30f, 50f) - 4f * Hard);
            Set(Mood.Special);
        }

        protected override void Changed(Mood before)
        {
            if (mood == Mood.Chase)
            {
                base.Changed(before);
            }
        }
    }

    /// <summary>
    /// The Gatekeeper. Chained to one place that the team needs. Too strong to fight and slow to forget,
    /// but its chain is short, it sees badly through the sack and every loud noise pulls it away from its post.
    /// </summary>
    public sealed class Gatekeeper : Creature
    {
        Vector3 post;
        const float Chain = 19f;
        float lured;

        public override void Begin()
        {
            post = pos;
            sight = 9.5f;
            sightAngle = 100f;
            hearing = 1.35f;
            walk = 0.95f;
            run = 3.9f + 0.2f * Hard;
            strikeDamage = 62f;
            strikeWindup = 0.85f;
            strikeRange = 1.9f;
            turnRate = 190f;
        }

        protected override float EyeHeight => 1.9f;

        public override void Hear(Vector3 source, float loudness, NoiseKind noise, PlayerInfo who)
        {
            // a device that keeps ringing holds it much longer than a step
            if (who == null && loudness > 8f && Flat(source, post) < Chain + 4f)
            {
                lured = 9f;
            }
            base.Hear(source, loudness, noise, who);
        }

        protected override void Think(float delta)
        {
            lured -= delta;
            bool far = Flat(pos, post) > Chain;
            if (far && (mood == Mood.Chase || mood == Mood.Investigate || mood == Mood.Search))
            {
                // the chain is tight
                S.CreatureCue(id, CreatureView.CueChain, 0);
                target = null;
                Set(Mood.Retreat);
                return;
            }
            base.Think(delta);
        }

        protected override void Patrol(float delta)
        {
            if (!HasPath)
            {
                if (timer < 2.5f)
                {
                    yaw += Mathf.Sin(timer * 1.7f) * 40f * delta;
                    return;
                }
                timer = 0f;
                if (Nav.RandomPoint(Random, post, 0f, 7f, out Vector3 point, use))
                {
                    Go(point);
                }
                return;
            }
            if (Follow(walk, delta))
            {
                timer = 0f;
            }
        }

        protected override void Search(float delta)
        {
            if (lured > 0f)
            {
                yaw += Mathf.Sin(timer * 3f) * 70f * delta;
                return;
            }
            base.Search(delta);
        }

        protected override void Retreat(float delta)
        {
            if (!HasPath && !Go(post))
            {
                Set(Mood.Patrol);
                return;
            }
            if (Follow(1.7f, delta) || timer > 25f)
            {
                Set(Mood.Patrol);
            }
        }
    }

    /// <summary>
    /// The Puppeteer. Never comes close. Its puppets do, as long as nobody looks at them.
    /// Finding it and shining a light at it cuts the strings for a while.
    /// </summary>
    public sealed class Puppeteer : Creature
    {
        float lit;
        float trick = 20f;
        public float Asleep { get; private set; }

        public override void Begin()
        {
            sight = 0f;
            walk = 1.6f;
            run = 4.6f;
        }

        protected override PlayerInfo Look() => null;
        public override void Hear(Vector3 source, float loudness, NoiseKind noise, PlayerInfo who) { }

        protected override void Think(float delta)
        {
            Asleep -= delta;
            flags = (byte)(Asleep > 0f ? 2 : 0);
            PlayerInfo near = Nearest(out float distance);
            bool beam = false;
            foreach (PlayerInfo info in Prey())
            {
                Vector3 to = pos + Vector3.up * 1.4f - info.Head;
                beam |= info.Has(PoseFlags.Torch) && to.magnitude < 14f && Vector3.Angle(info.Aim, to) < 15f && Clear(info);
            }
            lit = beam ? lit + delta : Mathf.Max(0f, lit - delta);
            if (lit > 1.1f && Asleep <= 0f)
            {
                lit = 0f;
                Asleep = 75f - 12f * Hard;
                S.CreatureCue(id, CreatureView.CuePain, 0);
                Set(Mood.Retreat);
                return;
            }
            trick -= delta;
            if (trick <= 0f && near != null && Asleep <= 0f)
            {
                // something falls over where the team is not looking
                trick = Range(16f, 34f) - 3f * Hard;
                if (Nav.RandomPoint(Random, near.pose.pos, 6f, 15f, out Vector3 point, use))
                {
                    S.Sound(Random.NextDouble() < 0.5 ? "knock" : "drop", point + Vector3.up, 0.8f);
                }
            }
            if (mood != Mood.Retreat && near != null && distance < 15f && (mood == Mood.Idle || !HasPath))
            {
                Set(Mood.Retreat);
                return;
            }
            base.Think(delta);
        }

        protected override void Patrol(float delta)
        {
            // keeps a gallery distance to the team
            PlayerInfo near = Nearest(out float distance);
            if (!HasPath)
            {
                if (timer < 5f || near == null)
                {
                    return;
                }
                timer = 0f;
                if (Nav.RandomPoint(Random, near.pose.pos, 20f, 36f, out Vector3 point, use))
                {
                    Go(point);
                }
                return;
            }
            if (Follow(walk, delta))
            {
                timer = 0f;
            }
        }

        protected override void Chase(float delta) => Set(Mood.Patrol);
        protected override void Attack(float delta) => Set(Mood.Patrol);
        public override void PlayerFell(PlayerInfo info) { }
    }

    /// <summary>A mannequin on strings. Only moves while nobody can see it, and it always wants to stand behind somebody.</summary>
    public sealed class Puppet : Creature
    {
        Puppeteer master;
        float rest;
        float busy;

        public override void Begin()
        {
            sight = 0f;
            walk = 1.7f;
            run = 2.9f + 0.25f * Hard;
            rest = Range(4f, 14f);
        }

        protected override PlayerInfo Look() => null;
        public override void Hear(Vector3 source, float loudness, NoiseKind noise, PlayerInfo who) { }
        public override void PlayerFell(PlayerInfo info) { }

        protected override void Think(float delta)
        {
            if (master == null)
            {
                foreach (Creature other in H.list)
                {
                    master ??= other as Puppeteer;
                }
            }
            bool asleep = master != null && master.Asleep > 0f;
            bool watched = Watched(48f, out _, 34f);
            flags = 1;
            if (watched)
            {
                busy = 0f;
            }
            if (asleep || watched)
            {
                Halt();
                return;
            }
            rest -= delta;
            if (rest > 0f)
            {
                return;
            }
            PlayerInfo prey = Nearest(out float distance);
            if (prey == null || distance > 42f)
            {
                return;
            }
            flags = 0;
            busy += delta;
            if (distance < 1.35f && Clear(prey))
            {
                // a hand on the shoulder, and a scream that others hear
                rest = Range(18f, 32f) - 3f * Hard;
                flags = 1;
                Halt();
                S.CreatureCue(id, CreatureView.CueTouch, prey.id);
                S.Hurt(prey, 9f + 3f * Hard, HurtKind.Creature, pos);
                S.DrainMind(prey, 16f);
                H.logic.Noise(pos, 13f, NoiseKind.Impact, null);
                return;
            }
            if (!HasPath || busy > 1.2f)
            {
                busy = 0f;
                Vector3 behind = prey.pose.pos - Quaternion.Euler(0f, prey.pose.yaw, 0f) * Vector3.forward * 0.9f;
                if (!Go(Nav.Snap(behind, out Vector3 free, use, 3) ? free : prey.pose.pos))
                {
                    rest = 3f;
                    return;
                }
            }
            Follow(distance < 9f ? walk : run, delta);
        }
    }

    /// <summary>Which strangers walk through which level, besides the ones that live there.</summary>
    public static class Visitors
    {
        public static List<string> For(Biome biome, int difficulty, bool endless)
        {
            var list = new List<string>();
            switch (biome)
            {
                case Biome.Office:
                    list.Add("gozcu");
                    break;
                case Biome.Underground:
                    list.Add("bekci");
                    break;
                case Biome.Pipes:
                    list.Add("gozcu");
                    break;
                case Biome.Hotel:
                    list.Add("gozcu");
                    if (difficulty >= 2)
                    {
                        AddPuppets(list, 2);
                    }
                    break;
                case Biome.Market:
                    AddPuppets(list, difficulty >= 2 ? 4 : 3);
                    break;
                case Biome.Metro:
                    list.Add("bekci");
                    break;
                case Biome.Suburb:
                    list.Add("gozcu");
                    break;
            }
            if (difficulty >= 3 && !list.Contains("gozcu") && biome != Biome.Threshold)
            {
                list.Add("gozcu");
            }
            return list;
        }

        static void AddPuppets(List<string> list, int count)
        {
            list.Add("kuklaci");
            for (int i = 0; i < count; i++)
            {
                list.Add("kukla");
            }
        }
    }
}
