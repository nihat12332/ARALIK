using System.Collections.Generic;
using UnityEngine;

namespace Aralik
{
    /// <summary>Level 8: find what is wrong with the houses, switch on three stabilisers and do not go home.</summary>
    public sealed class LogicSuburb : LevelLogic
    {
        EntityDef exit, fake;
        int running;
        bool angry;
        readonly List<EntityDef> rifts = new List<EntityDef>();

        protected override void Setup()
        {
            exit = Find("exit");
            fake = Find("fake");
            Circuit(GenSuburb.Porch, false);
            for (int i = 0; i < 3; i++)
            {
                Circuit(GenSuburb.Device + i, false);
            }
            foreach (EntityDef machine in All(EntityKind.Machine))
            {
                if (machine.text == "rift")
                {
                    rifts.Add(machine);
                }
            }
        }

        public override void Tick(float delta)
        {
            base.Tick(delta);
            foreach (Creature creature in creatures.list)
            {
                angry |= creature.mood == Mood.Chase;
            }
        }

        protected override bool OnInteract(PlayerInfo who, EntityDef e, int arg, uint items)
        {
            switch (e.kind)
            {
                case EntityKind.Console when e.text == "stabiliser":
                    if (S.Get(e.id) == 0)
                    {
                        S.SetState(e.id, 1);
                        running++;
                        Circuit(e.b, true);
                        S.ToastAll("toast.stabiliser", running.ToString());
                        S.Event(WorldEvent.Surge, 25, 0, e.pos);
                        // the whole street has noticed
                        Noise(e.pos, 55f, NoiseKind.Machine, who);
                        director.Progress();
                        Mend(e.pos, running == 3 ? 99 : Mathf.CeilToInt(rifts.Count / 3f));
                        if (running == 3)
                        {
                            Circuit(GenSuburb.Porch, true);
                            S.SetState(exit.id, 0);
                            S.ToastAll("toast.stabiliser.done");
                        }
                    }
                    return true;
                case EntityKind.FakeExit:
                    if (who.status == PlayerStatus.Alive)
                    {
                        ArriveAt(who, e);
                    }
                    return true;
            }
            return false;
        }

        /// <summary>Every stabiliser closes the holes that are nearest to it.</summary>
        void Mend(Vector3 from, int count)
        {
            var open = rifts.FindAll(rift => S.Get(rift.id) != 1);
            open.Sort((a, b) => (a.pos - from).sqrMagnitude.CompareTo((b.pos - from).sqrMagnitude));
            for (int i = 0; i < count && i < open.Count; i++)
            {
                S.SetState(open[i].id, 1);
            }
        }

        protected override void OnLeave(EntityDef way)
        {
            if (way == null)
            {
                return;
            }
            if (!angry && way != fake)
            {
                S.Event(WorldEvent.Achievement, Save.IndexOf("good_neighbour"), 0, Vector3.zero);
            }
            if (way.a == 1 && way != exit && way != fake)
            {
                S.run.flags |= RunInfo.FlagStairs;
            }
        }
    }
}
