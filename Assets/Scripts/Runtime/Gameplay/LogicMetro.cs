using System.Collections.Generic;
using UnityEngine;

namespace Aralik
{
    /// <summary>Level 7: three fuses, a switch and a train that waits for nobody. Until the line is alive a ghost of it keeps passing.</summary>
    public sealed class LogicMetro : LevelLogic
    {
        EntityDef lever, rail, exit;
        int fuses;
        bool called;
        float arriveIn;
        float ghostIn = 48f;
        float hold;
        float send;
        bool riders, warned, left;
        readonly HashSet<byte> struck = new HashSet<byte>();

        static TrainRuntime Train => TrainRuntime.I;

        protected override void Setup()
        {
            lever = Find("lever");
            rail = Find("rail");
            exit = Find("train");
            for (int circuit = GenMetro.StationA; circuit <= GenMetro.Tunnel; circuit++)
            {
                Circuit(circuit, false);
            }
        }

        public override void Tick(float delta)
        {
            base.Tick(delta);
            if (Train == null || left)
            {
                return;
            }
            Drive(delta);
            send -= delta;
            if (send <= 0f)
            {
                send = Train.state == TrainRuntime.Away ? 1f : 0.1f;
                S.SendTrain(Train.at, Train.speed, Train.state);
            }
        }

        float Stop => L.vars["trackStop"] * 0.01f;
        float Length => L.W * L.cs;

        void Drive(float delta)
        {
            TrainRuntime train = Train;
            switch (train.state)
            {
                case TrainRuntime.Away:
                    if (called)
                    {
                        arriveIn -= delta;
                        if (arriveIn <= 0f)
                        {
                            Begin(TrainRuntime.Arriving, Stop - 235f, 13f);
                        }
                    }
                    else
                    {
                        ghostIn -= delta;
                        if (ghostIn <= 0f)
                        {
                            ghostIn = 75f + (float)random.NextDouble() * 65f - S.run.difficulty * 10f;
                            Begin(TrainRuntime.Ghost, -130f, 17f);
                        }
                    }
                    break;
                case TrainRuntime.Ghost:
                    Strike();
                    if (train.at > Length + train.Half + 6f)
                    {
                        train.Drive(TrainRuntime.Away, 0f);
                    }
                    break;
                case TrainRuntime.Arriving:
                    Arrive(train);
                    break;
                case TrainRuntime.Open:
                    Wait(train, delta);
                    break;
                case TrainRuntime.Closing:
                    hold -= delta;
                    if (hold <= 0f)
                    {
                        riders = Riders(out _) > 0;
                        struck.Clear();
                        train.Drive(TrainRuntime.Leaving, 0.1f);
                        if (riders)
                        {
                            Audience();
                        }
                    }
                    break;
                case TrainRuntime.Leaving:
                    Leave(train, delta);
                    break;
            }
        }

        void Begin(int state, float from, float speed)
        {
            struck.Clear();
            Train.at = from;
            Train.Drive(state, speed);
            S.SendTrain(from, speed, state);
        }

        void Arrive(TrainRuntime train)
        {
            float way = Stop - train.at;
            Strike();
            if (way < 0.06f)
            {
                train.at = Stop;
                train.Drive(TrainRuntime.Open, 0f);
                hold = 50f;
                warned = false;
                S.ToastAll("toast.train.open");
                Noise(exit.pos, 60f, NoiseKind.Machine, null);
                director.Progress();
                return;
            }
            train.Drive(TrainRuntime.Arriving, Mathf.Min(13f, Mathf.Sqrt(2.3f * way) + 0.05f));
        }

        /// <summary>Fifty seconds, or less when nobody is missing.</summary>
        void Wait(TrainRuntime train, float delta)
        {
            hold -= delta;
            int aboard = Riders(out int able);
            if (aboard > 0 && aboard >= able)
            {
                hold = Mathf.Min(hold, 3.5f);
            }
            if (hold < 6f && !warned)
            {
                warned = true;
                S.ToastAll("toast.train");
            }
            if (hold <= 0f)
            {
                hold = 3.6f;
                train.Drive(TrainRuntime.Closing, 0f);
            }
        }

        int Riders(out int able)
        {
            int aboard = 0;
            able = 0;
            foreach (PlayerInfo info in S.players.Values)
            {
                if (info.connected && info.loaded && info.status != PlayerStatus.Dead)
                {
                    able++;
                    bool on = info.local ? Train.Aboard : info.Has(PoseFlags.OnTrain);
                    aboard += on ? 1 : 0;
                    if (info.atExit != on)
                    {
                        info.atExit = on;
                        S.MarkAtExit(info);
                    }
                }
            }
            return aboard;
        }

        void Leave(TrainRuntime train, float delta)
        {
            Strike();
            train.Drive(TrainRuntime.Leaving, Mathf.Min(15f, train.speed + delta * 0.85f));
            if (riders && train.at > L.vars["trackLeave"] * 0.01f)
            {
                left = true;
                LeaveBy(exit);
            }
            else if (!riders && train.at > Length + train.Half + 6f)
            {
                train.Drive(TrainRuntime.Away, 0f);
                arriveIn = 22f;
                S.ToastAll("toast.train.missed");
            }
        }

        /// <summary>"I am waiting on the platform. A little older every time."</summary>
        void Audience()
        {
            float middle = L.vars["farPlatform"] * 0.01f;
            bool mirrored = L.vars["mirrored"] == 1;
            for (int i = 0; i < 4; i++)
            {
                float x = middle - 9f + i * 6f;
                var place = new Vector3(mirrored ? Length - x : x, 0f, 17.4f);
                S.Event(WorldEvent.Figure, random.Next(1 << 16), 0, place);
            }
        }

        void Strike()
        {
            foreach (PlayerInfo info in S.players.Values)
            {
                if (info.Active && !info.Has(PoseFlags.OnTrain) && !(info.local && Train.Aboard) && Train.Hits(info.pose.pos) && struck.Add(info.id))
                {
                    S.Hurt(info, 88f, HurtKind.Train, Train.transform.position);
                }
            }
        }

        // ------------------------------------------------------------------ power

        protected override bool OnInteract(PlayerInfo who, EntityDef e, int arg, uint items)
        {
            int state = S.Get(e.id);
            switch (e.kind)
            {
                case EntityKind.FuseBox:
                    if (state < e.a && Holds(items, Item.Fuse))
                    {
                        S.Take(who, Item.Fuse);
                        S.SetState(e.id, state + 1);
                        Noise(e.pos, 16f, NoiseKind.Machine, who);
                        if (state + 1 >= e.a)
                        {
                            fuses++;
                            Circuit(e.b, true);
                            S.ToastAll("toast.fuse", fuses.ToString());
                            director.Progress();
                            if (fuses == 3)
                            {
                                S.SetState(rail.id, 0);
                                S.ToastAll("toast.rails");
                            }
                        }
                    }
                    return true;
                case EntityKind.Switch when e.text == "lever":
                    if (state == 1)
                    {
                        return true;
                    }
                    if (fuses < 3)
                    {
                        S.Cue(e.id, 1);
                        S.Toast(who, "toast.rails.dead", fuses.ToString());
                        return true;
                    }
                    S.SetState(e.id, 1);
                    called = true;
                    arriveIn = 9f;
                    S.ToastAll("toast.switch");
                    Noise(e.pos, 34f, NoiseKind.Machine, who);
                    director.Progress();
                    return true;
            }
            return false;
        }

        protected override void OpenAll()
        {
            base.OpenAll();
            called = true;
            arriveIn = 3f;
        }

        protected override void OnLeave(EntityDef way)
        {
            if (way != null && way.a == 1)
            {
                S.run.flags |= RunInfo.FlagStairs;
            }
        }
    }
}
