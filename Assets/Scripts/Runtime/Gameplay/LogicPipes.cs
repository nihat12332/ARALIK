using UnityEngine;

namespace Aralik
{
    /// <summary>Level 3: three pressures open the boiler room, two release valves held together open the way out.</summary>
    public sealed class LogicPipes : LevelLogic
    {
        const float Spring = 2.4f;      // seconds until a release valve snaps shut
        readonly EntityDef[] valves = new EntityDef[3];
        readonly EntityDef[] release = new EntityDef[2];
        readonly float[] open = new float[2];
        EntityDef door, hatch;
        bool pressure, released;

        protected override void Setup()
        {
            for (int i = 0; i < 3; i++)
            {
                valves[i] = Find("valve" + i);
            }
            release[0] = Find("release0");
            release[1] = Find("release1");
            door = Find("door");
            hatch = Find("hatch");
        }

        public override void Tick(float delta)
        {
            base.Tick(delta);
            for (int i = 0; i < 2 && !released; i++)
            {
                if (S.Get(release[i].id) != 1)
                {
                    continue;
                }
                open[i] -= delta;
                if (open[i] <= 0f)
                {
                    S.SetState(release[i].id, 0);
                }
            }
        }

        protected override bool OnInteract(PlayerInfo who, EntityDef e, int arg, uint items)
        {
            if (e.kind != EntityKind.Valve)
            {
                return false;
            }
            if (e.a >= 10)
            {
                Release(who, e.a - 10, items);
            }
            else
            {
                Turn(who, e);
            }
            return true;
        }

        void Turn(PlayerInfo who, EntityDef valve)
        {
            int state = (S.Get(valve.id) + 1) & 3;
            S.SetState(valve.id, state);
            Noise(valve.pos, 11f, NoiseKind.Machine, who);
            // an open line leaks
            foreach (EntityDef machine in All(EntityKind.Machine))
            {
                if (machine.text == "line" + valve.a)
                {
                    S.SetState(machine.id, state > 0 ? 0 : 1);
                }
            }
            if (pressure)
            {
                return;
            }
            for (int i = 0; i < 3; i++)
            {
                if (S.Get(valves[i].id) != L.vars["v" + i])
                {
                    return;
                }
            }
            pressure = true;
            S.SetState(door.id, DoorView.Open);
            S.ToastAll("toast.pressure");
            Noise(door.pos, 28f, NoiseKind.Machine, null);
            director.Progress();
        }

        void Release(PlayerInfo who, int index, uint items)
        {
            if (released)
            {
                return;
            }
            EntityDef valve = release[index];
            int other = S.Get(release[1 - index].id);
            if (S.Get(valve.id) == 2)
            {
                return;
            }
            if (other == 0 && Holds(items, Item.Wrench))
            {
                // the wrench braces the wheel, so one person can do the work of two
                S.Take(who, Item.Wrench);
                S.SetState(valve.id, 2);
                S.ToastAll("toast.valve.jam");
            }
            else
            {
                S.SetState(valve.id, 1);
                open[index] = Spring;
                if (other == 0)
                {
                    S.Toast(who, "toast.valve.hold");
                }
            }
            Noise(valve.pos, 16f, NoiseKind.Machine, who);
            if (other == 0)
            {
                return;
            }
            released = true;
            S.SetState(release[0].id, 2);
            S.SetState(release[1].id, 2);
            S.SetState(hatch.id, 0);
            S.ToastAll("toast.boiler");
            S.Event(WorldEvent.Surge, 0, 0, valve.pos);
            Noise(valve.pos, 40f, NoiseKind.Machine, who);
            director.Progress();
        }

        protected override void OnLeave(EntityDef exit)
        {
            if (exit != null && exit != hatch)
            {
                S.run.flags |= RunInfo.FlagStairs;
            }
        }
    }
}
