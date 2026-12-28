using UnityEngine;

namespace Aralik
{
    /// <summary>Level 2: fuel, a generator and nine kilowatts for five consumers.</summary>
    public sealed class LogicUnderground : LevelLogic
    {
        const int GateBit = 2, LiftBit = 3, VentBit = 4;
        EntityDef generator, breakers, gate, lift, gas;
        bool power;
        int mask;
        float gateDelay = -1f;
        float fresh;                // seconds the fans have been running

        protected override void Setup()
        {
            generator = Find("generator");
            breakers = Find("breakers");
            gate = Find("gate");
            lift = Find("lift");
            gas = Find("gas");
            for (int circuit = GenUnderground.LightsA; circuit <= GenUnderground.Vent; circuit++)
            {
                Circuit(circuit, false);
            }
        }

        public override void Tick(float delta)
        {
            base.Tick(delta);
            if (gateDelay > 0f)
            {
                gateDelay -= delta;
                if (gateDelay <= 0f && (mask & (1 << GateBit)) != 0)
                {
                    S.SetState(gate.id, 1);
                    S.ToastAll("toast.gate");
                    Noise(gate.pos, 34f, NoiseKind.Machine, null);
                    director.Progress();
                }
            }
            if (power && (mask & (1 << VentBit)) != 0 && S.Get(gas.id) == 0)
            {
                fresh += delta;
                if (fresh > 60f)
                {
                    S.SetState(gas.id, 1);
                    S.ToastAll("toast.gas");
                }
            }
        }

        protected override bool OnInteract(PlayerInfo who, EntityDef e, int arg, uint items)
        {
            int state = S.Get(e.id);
            switch (e.kind)
            {
                case EntityKind.Generator:
                    if (state >= 100)
                    {
                        return true;
                    }
                    if (state < e.a)
                    {
                        if (Holds(items, Item.FuelCan))
                        {
                            S.Take(who, Item.FuelCan);
                            S.SetState(e.id, state + 1);
                            S.ToastAll("toast.fuel");
                            Noise(e.pos, 9f, NoiseKind.Item, who);
                            director.Progress();
                        }
                    }
                    else
                    {
                        power = true;
                        S.SetState(e.id, 100);
                        S.ToastAll("toast.generator");
                        Noise(e.pos, 30f, NoiseKind.Machine, who);
                        director.Progress();
                    }
                    return true;
                case EntityKind.Breakers:
                    Lever(who, arg - 1);
                    return true;
            }
            return false;
        }

        void Lever(PlayerInfo who, int index)
        {
            if (index < 0 || index > VentBit)
            {
                return;
            }
            if (!power)
            {
                S.Cue(breakers.id, 1);
                S.Toast(who, "pad.nopower");
                return;
            }
            mask ^= 1 << index;
            int load = 0;
            for (int i = 0; i <= VentBit; i++)
            {
                if ((mask & (1 << i)) != 0)
                {
                    load += L.vars["load" + i];
                }
            }
            if (load > breakers.b)
            {
                // the main fuse goes, and everything in the car park hears it
                mask = 0;
                S.ToastAll("toast.trip");
                S.Event(WorldEvent.Surge, 0, 0, breakers.pos);
                Noise(breakers.pos, 44f, NoiseKind.Machine, who);
                S.Cue(breakers.id, 1);
            }
            else
            {
                S.Cue(breakers.id, 2);
                Noise(breakers.pos, 8f, NoiseKind.Machine, who);
            }
            S.SetState(breakers.id, mask);
            for (int i = 0; i <= VentBit; i++)
            {
                Circuit(i + 1, (mask & (1 << i)) != 0);
            }
            gateDelay = (mask & (1 << GateBit)) != 0 && S.Get(gate.id) == 0 ? 0.8f : -1f;
            bool ready = (mask & (1 << LiftBit)) != 0;
            if (S.Get(lift.id) != (ready ? 1 : 0))
            {
                S.SetState(lift.id, ready ? 1 : 0);
                if (ready)
                {
                    S.ToastAll("toast.freight");
                    Noise(lift.pos, 20f, NoiseKind.Machine, who);
                    director.Progress();
                }
            }
        }

        protected override void OnLeave(EntityDef exit)
        {
            if (exit != null && exit.a == 1)
            {
                S.run.flags |= RunInfo.FlagStairs;
            }
        }
    }
}
