using System.Collections.Generic;
using UnityEngine;

namespace Aralik
{
    /// <summary>Level 6: a shopping list, a till that knows exactly what it wants and a loudspeaker that mostly lies.</summary>
    public sealed class LogicMarket : LevelLogic
    {
        readonly int[] list = new int[4];
        readonly bool[] paid = new bool[4];
        readonly List<EntityDef> cart = new List<EntityDef>();
        EntityDef register, gate, cold;
        float gateIn = -1f;
        float announceIn = 42f;
        float coldOpen;
        bool exact = true;
        int lastLine = -1;

        protected override void Setup()
        {
            register = Find("register");
            gate = Find("gate");
            cold = Find("cold");
            for (int i = 0; i < list.Length; i++)
            {
                list[i] = L.vars["p" + i];
            }
        }

        public override void Tick(float delta)
        {
            base.Tick(delta);
            if (gateIn > 0f)
            {
                gateIn -= delta;
                if (gateIn <= 0f)
                {
                    S.SetState(gate.id, 1);
                    Noise(gate.pos, 40f, NoiseKind.Machine, null);
                    director.Progress();
                }
            }
            SpringDoor(delta);
            announceIn -= delta;
            if (announceIn <= 0f)
            {
                announceIn = 52f + (float)random.NextDouble() * 48f;
                Announce();
            }
        }

        /// <summary>The door of the cold store closes by itself. Somebody standing in it keeps it open.</summary>
        void SpringDoor(float delta)
        {
            if (S.Get(cold.id) != DoorView.Open)
            {
                coldOpen = 0f;
                return;
            }
            coldOpen += delta;
            foreach (PlayerInfo info in S.players.Values)
            {
                if (info.connected && (info.pose.pos - cold.pos).sqrMagnitude < 1.7f)
                {
                    coldOpen = Mathf.Min(coldOpen, 3.5f);
                }
            }
            if (coldOpen > 6f)
            {
                S.SetState(cold.id, DoorView.Closed);
                Noise(cold.pos, 11f, NoiseKind.Door, null);
            }
        }

        // ------------------------------------------------------------------ loudspeakers

        bool Missing(int product)
        {
            int at = System.Array.IndexOf(list, product);
            return at >= 0 && !paid[at] && !cart.Exists(e => e.b == product);
        }

        void Announce()
        {
            var truth = new List<int>();
            if (Missing(list[0]))
            {
                truth.Add(6);
            }
            if (Missing(4))
            {
                truth.Add(7);
            }
            if (Missing(5))
            {
                truth.Add(8);
            }
            if (Missing(3))
            {
                truth.Add(9);
            }
            truth.Remove(lastLine);
            if (truth.Count > 0 && random.NextDouble() < 0.45)
            {
                lastLine = truth[random.Next(truth.Count)];
                S.Event(WorldEvent.Announce, lastLine, 1, Vector3.zero);
                return;
            }
            int line;
            do
            {
                line = random.Next(6);
            }
            while (line == lastLine);
            lastLine = line;
            S.Event(WorldEvent.Announce, line, 0, Vector3.zero);
            switch (line)
            {
                case 0: director.Rearrange(3 + S.run.difficulty); break;
                case 1: Lure("spotDesk"); break;
                case 3: Lure("spotCold"); break;
                case 4: S.Event(WorldEvent.Blackout, 90 + 20 * S.run.difficulty, 0, Vector3.zero); break;
                case 5: Lure("spotGate"); break;
            }
        }

        /// <summary>Whoever speaks with two notes goes to the place it has mentioned and waits there.</summary>
        void Lure(string spot)
        {
            if (!L.vars.TryGetValue(spot, out int cell) || creatures.list.Count == 0)
            {
                return;
            }
            Vector3 place = L.Center(cell % L.W, cell / L.W);
            creatures.list[0].Hear(place, 400f, NoiseKind.Machine, null);
        }

        // ------------------------------------------------------------------ shopping

        protected override bool OnInteract(PlayerInfo who, EntityDef e, int arg, uint items)
        {
            switch (e.kind)
            {
                case EntityKind.Pickup when e.item == Item.Product:
                    TakeProduct(who, e);
                    return true;
                case EntityKind.Register:
                    Pay(who);
                    return true;
                case EntityKind.Door when e.a == 3 && S.Get(e.id) == DoorView.Locked:
                    if (Holds(items, Item.Keycard))
                    {
                        S.Take(who, Item.Keycard);
                        S.SetState(e.id, DoorView.Open);
                        Noise(e.pos, 9f, NoiseKind.Door, who);
                        director.Progress();
                    }
                    else
                    {
                        S.Cue(e.id, 1);
                        Noise(e.pos, 7f, NoiseKind.Door, who);
                    }
                    return true;
            }
            return false;
        }

        void TakeProduct(PlayerInfo who, EntityDef e)
        {
            if (S.Get(e.id) != 0)
            {
                return;
            }
            int at = System.Array.IndexOf(list, e.b);
            if (cart.Exists(other => other.b == e.b) || (at >= 0 && paid[at]))
            {
                S.Toast(who, "toast.product.have", "@" + e.text);
                return;
            }
            S.SetState(e.id, 1);
            cart.Add(e);
            who.score++;
            S.ToastAll("toast.product", "@" + e.text);
            Noise(e.pos, 2.5f, NoiseKind.Item, who);
            if (at >= 0)
            {
                director.Progress();
            }
        }

        int PaidCount
        {
            get
            {
                int count = 0;
                foreach (bool p in paid)
                {
                    count += p ? 1 : 0;
                }
                return count;
            }
        }

        void Pay(PlayerInfo who)
        {
            if (PaidCount == list.Length)
            {
                return;
            }
            bool wrong = false;
            foreach (EntityDef e in cart)
            {
                int at = System.Array.IndexOf(list, e.b);
                if (at >= 0)
                {
                    paid[at] = true;
                    continue;
                }
                // back to the shelf it came from
                wrong = true;
                S.SetState(e.id, 0);
            }
            bool brought = cart.Count > 0;
            cart.Clear();
            if (wrong)
            {
                exact = false;
                S.Cue(register.id, 1);
                S.ToastAll("toast.register.wrong");
                S.Sound("register", register.pos, 1f, 48f, 34f);
            }
            else if (brought)
            {
                S.Cue(register.id, 2);
                S.Sound("register", register.pos, 0.9f, 22f, 28f);
            }
            int count = PaidCount;
            S.SetState(register.id, count + (exact ? 0 : 16));
            if (count == list.Length)
            {
                S.ToastAll("toast.register.done");
                gateIn = 2.2f;
            }
            else if (!wrong)
            {
                S.ToastAll("toast.register", count.ToString(), list.Length.ToString());
            }
        }

        protected override void OnLeave(EntityDef exit)
        {
            if (exit != null && exit.b > 0)
            {
                S.run.flags |= RunInfo.FlagStairs;
            }
        }
    }
}
