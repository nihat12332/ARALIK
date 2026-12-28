using System.Collections.Generic;
using UnityEngine;

namespace Aralik
{
    /// <summary>Level 5: three guests who never checked out, and closets that lead somewhere else.</summary>
    public sealed class LogicHotel : LevelLogic
    {
        EntityDef lift;
        int rung;                       // guests that have left
        float lift0 = -1f;
        readonly List<EntityDef> closets = new List<EntityDef>();
        readonly Dictionary<int, float> openFor = new Dictionary<int, float>();
        EntityDef phone;
        float phoneIn = 70f;

        protected override void Setup()
        {
            lift = Find("lift");
            phone = Find("phone");
            Circuit(1, false);
            foreach (EntityDef entity in All(EntityKind.Console))
            {
                if (entity.text == "portal")
                {
                    closets.Add(L.Entity(entity.c));
                }
            }
        }

        public override void Tick(float delta)
        {
            base.Tick(delta);
            if (lift0 > 0f)
            {
                lift0 -= delta;
                if (lift0 <= 0f)
                {
                    S.SetState(lift.id, 1);
                    Noise(lift.pos, 18f, NoiseKind.Machine, null);
                }
            }
            foreach (EntityDef door in closets)
            {
                Spring(door, delta);
            }
            Ring(delta);
        }

        /// <summary>Closet doors fall shut by themselves as soon as nobody stands in the way.</summary>
        void Spring(EntityDef door, float delta)
        {
            if (S.Get(door.id) != DoorView.Open)
            {
                openFor[door.id] = 0f;
                return;
            }
            openFor.TryGetValue(door.id, out float time);
            time += delta;
            foreach (PlayerInfo info in S.players.Values)
            {
                if (info.connected && (info.pose.pos - door.pos).sqrMagnitude < 0.9f)
                {
                    time = Mathf.Min(time, 1.4f);
                }
            }
            openFor[door.id] = time;
            if (time > 3f)
            {
                S.SetState(door.id, DoorView.Closed);
                openFor[door.id] = 0f;
            }
        }

        /// <summary>A telephone rings now and then until somebody lifts it.</summary>
        void Ring(float delta)
        {
            if (phone == null)
            {
                return;
            }
            phoneIn -= delta;
            if (phoneIn > 0f)
            {
                if (S.Get(phone.id) == 1 && Mathf.Repeat(phoneIn, 5f) < delta)
                {
                    Noise(phone.pos, 20f, NoiseKind.Machine, null);
                }
                return;
            }
            bool ringing = S.Get(phone.id) == 1;
            S.SetState(phone.id, ringing ? 0 : 1);
            phoneIn = ringing ? 80f + (float)random.NextDouble() * 90f : 24f;
        }

        protected override bool OnInteract(PlayerInfo who, EntityDef e, int arg, uint items)
        {
            switch (e.kind)
            {
                case EntityKind.Ledger:
                    S.SetState(e.id, 1);
                    return true;
                case EntityKind.Bell:
                    Bell(who, e);
                    return true;
                case EntityKind.Switch:
                    if (e.text == "bookcase" && S.Get(e.id) == 0)
                    {
                        S.SetState(e.id, 1);
                        Noise(e.pos, 18f, NoiseKind.Machine, who);
                    }
                    return true;
                case EntityKind.Portrait:
                    // the price of the answer is paid by the one who asked
                    S.Toast(who, "toast.portrait", e.c.ToString(), e.b.ToString());
                    S.Event(WorldEvent.Whisper, who.id, 0, e.pos);
                    Noise(e.pos, 6f, NoiseKind.Item, who);
                    return true;
                case EntityKind.Phone:
                    if (S.Get(e.id) == 1)
                    {
                        S.SetState(e.id, 0);
                        phoneIn = 120f;
                        S.Event(WorldEvent.Whisper, who.id, 0, e.pos);
                    }
                    return true;
            }
            return false;
        }

        void Bell(PlayerInfo who, EntityDef bell)
        {
            S.Cue(bell.id, 3);
            if (rung >= 3 || bell.c <= rung)
            {
                Noise(bell.pos, 12f, NoiseKind.Machine, who);
                return;
            }
            if (bell.c == rung + 1)
            {
                rung++;
                Noise(bell.pos, 12f, NoiseKind.Machine, who);
                director.Progress();
                if (rung == 3)
                {
                    S.ToastAll("toast.bell.all");
                    Circuit(1, true);
                    lift0 = 3f;
                }
                else
                {
                    S.ToastAll("toast.bell.right");
                }
                return;
            }
            // the other guest has heard it
            rung = 0;
            S.ToastAll("toast.bell.wrong");
            Noise(bell.pos, 60f, NoiseKind.Machine, who);
            S.Event(WorldEvent.Surge, 0, 0, bell.pos);
        }

        protected override void OnLeave(EntityDef exit)
        {
            if (exit != null && exit != lift)
            {
                S.run.flags |= RunInfo.FlagStairs;
            }
        }
    }
}
