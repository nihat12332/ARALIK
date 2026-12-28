using UnityEngine;

namespace Aralik
{
    /// <summary>Level 4: one water level for everything, four numbers between the tiles and a gate at the bottom of the pool.</summary>
    public sealed class LogicPools : LevelLogic
    {
        EntityDef pump, pad, hatch;
        int level;
        float settle;

        protected override void Setup()
        {
            pump = Find("pump");
            pad = Find("pad");
            hatch = Find("hatch");
            level = L.waterInit;
        }

        public override void Welcome(PlayerInfo info)
        {
            base.Welcome(info);
            S.TellWater(info, level);
        }

        public override void Tick(float delta)
        {
            base.Tick(delta);
            if (settle > 0f)
            {
                settle -= delta;
                if (settle <= 0f)
                {
                    // the gate only gives way without the weight of the water on it
                    S.SetState(pad.id, level == 0 && S.Get(pad.id) != 2 ? 1 : S.Get(pad.id) == 2 ? 2 : 0);
                }
            }
        }

        protected override bool OnInteract(PlayerInfo who, EntityDef e, int arg, uint items)
        {
            switch (e.kind)
            {
                case EntityKind.Pump:
                    if (arg < 1 || arg > L.waterLevels.Length || arg - 1 == level)
                    {
                        return true;
                    }
                    settle = Mathf.Abs(L.waterLevels[arg - 1] - L.waterLevels[level]) / 0.35f + 0.5f;
                    level = arg - 1;
                    S.SetState(e.id, arg);
                    S.SetWater(level);
                    S.Cue(e.id, 2);
                    S.ToastAll("toast.water");
                    Noise(e.pos, 30f, NoiseKind.Machine, who);
                    director.Progress();
                    return true;
                case EntityKind.Symbol:
                    if (e.text == "digit")
                    {
                        S.SetState(e.id, 1);
                        S.ToastAll("toast.symbol", e.c.ToString(), e.b.ToString());
                    }
                    return true;
                case EntityKind.Keypad:
                    if (S.Get(e.id) == 2)
                    {
                        return true;
                    }
                    if (level != 0)
                    {
                        S.Cue(e.id, 3);
                    }
                    else if (arg == e.b)
                    {
                        S.Cue(e.id, 2);
                        S.SetState(e.id, 2);
                        S.SetState(hatch.id, 0);
                        S.ToastAll("toast.hatch");
                        Noise(e.pos, 26f, NoiseKind.Machine, who);
                        director.Progress();
                    }
                    else
                    {
                        S.Cue(e.id, 1);
                        Noise(e.pos, 13f, NoiseKind.Machine, who);
                    }
                    return true;
            }
            return false;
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
