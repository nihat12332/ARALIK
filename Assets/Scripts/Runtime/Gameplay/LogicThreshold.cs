using System.Collections.Generic;
using UnityEngine;

namespace Aralik
{
    /// <summary>The hidden level: eight voices, three consoles that only stay on for half a minute, and a door in the middle.</summary>
    public sealed class LogicThreshold : LevelLogic
    {
        EntityDef slots, gate, exit;
        readonly List<EntityDef> consoles = new List<EntityDef>();
        readonly Dictionary<int, float> left = new Dictionary<int, float>();
        bool awake, done;
        float open = -1f;

        float Window => (S.ConnectedCount > 1 ? 30f : 44f) - S.run.difficulty * 2f;

        protected override void Setup()
        {
            slots = Find("slots");
            gate = Find("gate");
            exit = Find("exit");
            Circuit(GenThreshold.Consoles, false);
            Circuit(GenThreshold.Core, false);
            foreach (EntityDef entity in L.entities)
            {
                if (entity.kind == EntityKind.Console)
                {
                    consoles.Add(entity);
                }
                // only the voices that the team has missed are still lying around
                if (entity.kind == EntityKind.Tape && entity.b > 0 && (S.run.tapes & (1 << (entity.b - 1))) != 0)
                {
                    S.SetState(entity.id, TapeView.Gone);
                }
            }
        }

        public override void Tick(float delta)
        {
            base.Tick(delta);
            if (open > 0f)
            {
                open -= delta;
                if (open <= 0f)
                {
                    S.SetState(gate.id, 1);
                    S.SetState(exit.id, 0);
                    Noise(gate.pos, 40f, NoiseKind.Machine, null);
                }
            }
            if (done)
            {
                return;
            }
            foreach (EntityDef console in consoles)
            {
                if (S.Get(console.id) != 1)
                {
                    continue;
                }
                left[console.id] -= delta;
                if (left[console.id] <= 0f)
                {
                    S.SetState(console.id, 0);
                    S.Cue(console.id, 1);
                    S.ToastAll("toast.balance.off");
                }
            }
        }

        protected override bool OnInteract(PlayerInfo who, EntityDef e, int arg, uint items)
        {
            switch (e.kind)
            {
                case EntityKind.Tape when e.b > 0:
                    if (S.Get(e.id) == TapeView.Gone)
                    {
                        return true;
                    }
                    S.Cue(e.id, 1);
                    S.SetState(e.id, TapeView.Gone);
                    S.run.tapes |= 1 << (e.b - 1);
                    S.ToastAll("toast.tape");
                    S.PublishLobby();
                    if (RunInfo.Count(S.run.tapes & 0xFF) >= 8)
                    {
                        Achieve("all_tapes");
                    }
                    return true;
                case EntityKind.Station:
                    Insert(who);
                    return true;
                case EntityKind.Console:
                    Balance(who, e);
                    return true;
            }
            return false;
        }

        void Insert(PlayerInfo who)
        {
            if (awake)
            {
                return;
            }
            int count = RunInfo.Count(S.run.tapes & 0xFF);
            S.SetState(slots.id, Mathf.Max(1, count));
            S.ToastAll("toast.slots", count.ToString());
            Noise(slots.pos, 14f, NoiseKind.Machine, who);
            if (count < 8)
            {
                S.Cue(slots.id, 1);
                return;
            }
            awake = true;
            S.Cue(slots.id, 2);
            Circuit(GenThreshold.Consoles, true);
            S.Event(WorldEvent.Surge, 30, 0, slots.pos);
            director.Progress();
        }

        void Balance(PlayerInfo who, EntityDef console)
        {
            if (done)
            {
                return;
            }
            if (!awake)
            {
                S.Cue(console.id, 1);
                S.Toast(who, "toast.balance.dead");
                return;
            }
            S.SetState(console.id, 1);
            left[console.id] = Window;
            Noise(console.pos, 26f, NoiseKind.Machine, who);
            int running = 0;
            foreach (EntityDef other in consoles)
            {
                running += S.Get(other.id) == 1 ? 1 : 0;
            }
            S.ToastAll("toast.balance", running.ToString());
            if (running < consoles.Count)
            {
                return;
            }
            done = true;
            open = 2.4f;
            Circuit(GenThreshold.Core, true);
            S.ToastAll("toast.core");
            S.Event(WorldEvent.Surge, 45, 0, exit.pos);
            director.Progress();
        }
    }
}
