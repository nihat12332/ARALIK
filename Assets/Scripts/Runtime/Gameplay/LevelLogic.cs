using System;
using System.Collections.Generic;
using UnityEngine;

namespace Aralik
{
    /// <summary>Rules of a level. Only the host runs this. Subclasses add the puzzles of their biome.</summary>
    public abstract class LevelLogic : IDisposable
    {
        protected Session S;
        protected LevelRuntime R;
        protected LevelBlueprint L;
        public CreatureHost creatures;
        public Director director;
        public System.Random random;
        protected float time;
        int lastExit = -1;
        float exitCountdown = -1f;

        public Session Session => S;
        public LevelRuntime Runtime => R;

        public static LevelLogic Create(Biome biome)
        {
            switch (biome)
            {
                case Biome.Office: return new LogicOffice();
                case Biome.Underground: return new LogicUnderground();
                case Biome.Pipes: return new LogicPipes();
                case Biome.Pools: return new LogicPools();
                case Biome.Hotel: return new LogicHotel();
                case Biome.Market: return new LogicMarket();
                case Biome.Metro: return new LogicMetro();
                case Biome.Suburb: return new LogicSuburb();
                default: return new LogicThreshold();
            }
        }

        public void Begin(Session session, LevelRuntime runtime)
        {
            S = session;
            R = runtime;
            L = runtime.level;
            random = new System.Random((int)(L.seed & 0x7FFFFFFF) ^ Environment.TickCount);
            creatures = new CreatureHost(this);
            director = new Director(this);
            Setup();
            foreach (SpawnDef spawn in L.spawns)
            {
                creatures.Spawn(spawn);
            }
            Invite();
        }

        /// <summary>Strangers that are not at home in this level. Only the host decides, the map itself stays the same.</summary>
        void Invite()
        {
            Vector3 post = Vector3.zero;
            float far = -1f;
            foreach (PlanStep step in L.plan)
            {
                EntityDef entity = L.Entity(step.entity);
                bool worth = entity.kind == EntityKind.Generator || entity.kind == EntityKind.FuseBox || entity.kind == EntityKind.Breakers || entity.kind == EntityKind.Console;
                float distance = Creature.Flat(entity.pos, L.start);
                if (worth && distance > 24f && distance > far)
                {
                    far = distance;
                    post = entity.pos;
                }
            }
            foreach (string kind in Visitors.For(L.biome, S.run.difficulty, S.run.endless))
            {
                Vector3 place;
                if (kind == "bekci")
                {
                    if (far < 0f)
                    {
                        continue;
                    }
                    place = post;
                }
                else if (!R.nav.RandomPoint(random, L.start, 26f, 90f, out place))
                {
                    continue;
                }
                creatures.Spawn(new SpawnDef { creature = kind, pos = place, yaw = random.Next(360) });
            }
        }

        protected virtual void Setup() { }

        public virtual void Tick(float delta)
        {
            time += delta;
            TickFloor(delta);
            Perf.Begin(Perf.Part.Ai);
            creatures.Tick(delta);
            Perf.End(Perf.Part.Ai);
            Perf.Begin(Perf.Part.Fear);
            director.Tick(delta);
            Perf.End(Perf.Part.Fear);
            TickExit(delta);
        }

        /// <summary>Sends state that is not part of the normal snapshot to a player who joins late.</summary>
        public virtual void Welcome(PlayerInfo info)
        {
            ResendCircuits();
            tellFloor = 0f;
        }

        public virtual void Dispose()
        {
            creatures?.Dispose();
        }

        public void Noise(Vector3 position, float loudness, NoiseKind kind, PlayerInfo who)
        {
            if (S.Started)
            {
                creatures.Noise(position, loudness, kind, who);
                director.Noise(loudness, who);
            }
        }

        public void PlayerLeft(PlayerInfo info)
        {
            foreach (EntityDef entity in L.entities)
            {
                if (entity.kind == EntityKind.Hide && S.Get(entity.id) == info.id + 1)
                {
                    S.SetState(entity.id, 0);
                }
            }
            info.atExit = false;
            CheckLost();
            RecountExit();
        }

        /// <summary>Those already waiting at the way out must not wait for somebody who is gone.</summary>
        void RecountExit()
        {
            if (exitCountdown > 0f)
            {
                ExitChanged();
            }
        }

        public void StatusChanged(PlayerInfo info, PlayerStatus before)
        {
            if (info.status != PlayerStatus.Alive)
            {
                info.atExit = false;
                creatures.PlayerFell(info);
                S.ToastAll(info.status == PlayerStatus.Down ? "toast.down" : "toast.dead", info.name);
            }
            CheckLost();
            RecountExit();
        }

        float lostTimer = -1f;

        void CheckLost()
        {
            bool anyone = false;
            bool away = false;
            foreach (PlayerInfo info in S.players.Values)
            {
                bool canRise = info.status == PlayerStatus.Down;
                anyone |= info.connected && (info.status == PlayerStatus.Alive || canRise);
                away |= !info.connected && info.mayReturn && info.status == PlayerStatus.Alive;
            }
            if (!anyone && away && lostTimer < 3f)
            {
                S.ToastAll("toast.waiting");
            }
            // the last one standing may only have lost his connection
            lostTimer = anyone ? -1f : away ? 60f : 2.5f;
        }

        public void PlayerBack() => CheckLost();

        // ------------------------------------------------------------------ endless mode

        float collapse;
        float falling;
        float tellFloor;
        float hurtFloor;
        int tuned;
        bool floorOpen;
        bool floorBegun;

        /// <summary>Every floor of the endless mode falls apart after a while. Three anchors open all ways out.</summary>
        void TickFloor(float delta)
        {
            if (!S.run.endless)
            {
                return;
            }
            if (!floorBegun)
            {
                floorBegun = true;
                collapse = Mathf.Max(240f, 440f - 13f * S.run.depth - 15f * S.run.difficulty);
            }
            collapse -= delta;
            tellFloor -= delta;
            if (tellFloor <= 0f)
            {
                tellFloor = 20f;
                S.Event(WorldEvent.Collapse, Mathf.Max(0, Mathf.CeilToInt(collapse)), Mathf.Max(0, 3 - tuned), Vector3.zero);
            }
            if (collapse > 0f)
            {
                return;
            }
            falling += delta;
            hurtFloor -= delta;
            if (hurtFloor > 0f)
            {
                return;
            }
            hurtFloor = 2.5f;
            S.Event(WorldEvent.Surge, 20, 0, Vector3.zero);
            foreach (PlayerInfo info in S.players.Values)
            {
                if (info.Active)
                {
                    S.Hurt(info, 4f + falling * 0.22f, HurtKind.Void, info.pose.pos);
                }
            }
        }

        void TuneFloor(EntityDef anchor, PlayerInfo who)
        {
            tuned++;
            tellFloor = 0f;
            Noise(anchor.pos, 26f, NoiseKind.Machine, who);
            director.Progress();
            if (floorOpen)
            {
                return;
            }
            S.ToastAll("toast.floor.anchor", tuned.ToString());
            if (tuned >= 3)
            {
                floorOpen = true;
                S.ToastAll("toast.floor.open");
                OpenAll();
            }
        }

        /// <summary>Unlocks everything between the team and a way out.</summary>
        protected virtual void OpenAll()
        {
            foreach (EntityDef e in L.entities)
            {
                int state = S.Get(e.id);
                switch (e.kind)
                {
                    case EntityKind.Door when state == DoorView.Locked: S.SetState(e.id, DoorView.Closed); break;
                    case EntityKind.Gate: S.SetState(e.id, 1); break;
                    case EntityKind.Boards: S.SetState(e.id, 3); break;
                    case EntityKind.Exit when e.a == 0: S.SetState(e.id, 1); break;
                    case EntityKind.Exit when e.a == 1 && state == 2: S.SetState(e.id, 0); break;
                }
            }
            for (int circuit = 1; circuit <= 6; circuit++)
            {
                Circuit(circuit, true);
            }
        }

        // ------------------------------------------------------------------ leaving

        void TickExit(float delta)
        {
            if (lostTimer > 0f)
            {
                lostTimer -= delta;
                if (lostTimer <= 0f)
                {
                    lostTimer = -1f;
                    S.AllLost();
                }
            }
            if (exitCountdown > 0f)
            {
                exitCountdown -= delta;
                if (exitCountdown <= 0f)
                {
                    Leave();
                }
            }
        }

        public void ExitChanged()
        {
            int here = 0;
            int able = 0;
            foreach (PlayerInfo info in S.players.Values)
            {
                if (info.connected && info.loaded && info.status == PlayerStatus.Alive)
                {
                    able++;
                    here += info.atExit ? 1 : 0;
                }
            }
            if (here == 0)
            {
                exitCountdown = -1f;
                return;
            }
            if (here >= able)
            {
                exitCountdown = 1.2f;
            }
            else if (exitCountdown < 0f)
            {
                // friends get time to come, nobody can block the others forever
                exitCountdown = 45f;
                S.ToastAll("toast.waiting", here.ToString(), able.ToString());
            }
        }

        /// <summary>Somebody stands at a way out. The others follow or have to hurry.</summary>
        protected void ArriveAt(PlayerInfo who, EntityDef exit)
        {
            lastExit = exit.id;
            who.atExit = true;
            S.MarkAtExit(who);
            ExitChanged();
        }

        protected void Achieve(string key) => S.Event(WorldEvent.Achievement, Save.IndexOf(key), 0, Vector3.zero);

        /// <summary>For ways out that nobody has to touch, like a train.</summary>
        protected void LeaveBy(EntityDef exit)
        {
            lastExit = exit.id;
            Leave();
        }

        void Leave()
        {
            exitCountdown = -1f;
            OnLeave(L.Entity(lastExit));
            Game.I.NextLevel(L.Entity(lastExit));
        }

        /// <summary>Last chance to write decisions into the run.</summary>
        protected virtual void OnLeave(EntityDef exit) { }

        // ------------------------------------------------------------------ interaction

        protected static bool Holds(uint items, Item item) => (items & (1u << (int)item)) != 0;

        public void Interact(PlayerInfo who, int id, int arg, uint items)
        {
            EntityDef e = L.Entity(id);
            if (e == null || who.status == PlayerStatus.Dead)
            {
                return;
            }
            // generous distance check, the position may lag behind
            Vector3 position = who.Has(PoseFlags.OnTrain) && TrainRuntime.I != null ? TrainRuntime.I.ToWorld(who.pose.pos) : who.pose.pos;
            if ((position - e.pos).sqrMagnitude > 64f && e.kind != EntityKind.Train)
            {
                return;
            }
            if (OnInteract(who, e, arg, items))
            {
                return;
            }
            int state = S.Get(id);
            switch (e.kind)
            {
                case EntityKind.Door:
                    if (state == DoorView.Locked)
                    {
                        if (e.a == 1 && Holds(items, Item.Key))
                        {
                            S.Take(who, Item.Key);
                            S.SetState(id, DoorView.Open);
                            Noise(e.pos, 8f, NoiseKind.Door, who);
                            director.Progress();
                        }
                        else
                        {
                            S.Cue(id, 1);
                            Noise(e.pos, 7f, NoiseKind.Door, who);
                        }
                    }
                    else
                    {
                        S.SetState(id, state == DoorView.Open ? DoorView.Closed : DoorView.Open);
                        Noise(e.pos, who.Has(PoseFlags.Crouch) ? 3f : 7.5f, NoiseKind.Door, who);
                    }
                    break;
                case EntityKind.Pickup:
                    if (state == 0)
                    {
                        S.SetState(id, 1);
                        S.Give(who, e.item, Mathf.Max(1, e.a));
                        who.score++;
                        Noise(e.pos, 2.5f, NoiseKind.Item, who);
                    }
                    break;
                case EntityKind.Container:
                    if (state == 0)
                    {
                        S.SetState(id, 1);
                        Noise(e.pos, 6f, NoiseKind.Item, who);
                        if (e.item != Item.None)
                        {
                            S.Give(who, e.item, Mathf.Max(1, e.a));
                            who.score++;
                        }
                        else
                        {
                            S.Toast(who, "toast.empty");
                        }
                    }
                    break;
                case EntityKind.Document:
                    S.SetState(id, 1);
                    break;
                case EntityKind.Tape:
                    S.Cue(id, 1);
                    Noise(e.pos, 9f, NoiseKind.Machine, who);
                    if (state == 0)
                    {
                        S.SetState(id, 1);
                        S.run.tapes |= 1 << (int)L.biome;
                        S.ToastAll("toast.tape");
                        S.PublishLobby();
                        if (RunInfo.Count(S.run.tapes) >= 8)
                        {
                            Achieve("all_tapes");
                        }
                    }
                    break;
                case EntityKind.Anchor:
                    if (state == 0 && S.run.endless)
                    {
                        S.SetState(id, 1);
                        TuneFloor(e, who);
                    }
                    else if (state == 0)
                    {
                        S.SetState(id, 1);
                        S.run.anchors |= 1 << (int)L.biome;
                        S.ToastAll("toast.anchor", RunInfo.Count(S.run.anchors).ToString());
                        S.PublishLobby();
                        if (RunInfo.Count(S.run.anchors) >= 8)
                        {
                            Achieve("all_anchors");
                        }
                    }
                    break;
                case EntityKind.Hide:
                    if (arg == 1 && state == 0)
                    {
                        S.SetState(id, who.id + 1);
                        creatures.Hidden(who, e);
                    }
                    else if (arg == 0 && state == who.id + 1)
                    {
                        S.SetState(id, 0);
                    }
                    break;
                case EntityKind.Boards:
                    if (state < 3 && Holds(items, e.a == 1 ? Item.Cutters : Item.Crowbar))
                    {
                        S.SetState(id, e.a == 1 ? 3 : state + 1);
                        Noise(e.pos, 24f, NoiseKind.Machine, who);
                    }
                    break;
                case EntityKind.Exit:
                    bool shut = e.a == 0 ? state != 1 : state == 2;
                    EntityDef barrier = e.b > 0 ? L.Entity(e.b) : null;
                    shut |= barrier != null && barrier.kind == EntityKind.Boards && S.Get(barrier.id) < 3;
                    if (arg == 1 && who.status == PlayerStatus.Alive && !shut)
                    {
                        ArriveAt(who, e);
                    }
                    break;
                case EntityKind.Bell:
                    S.Cue(id, 3);
                    Noise(e.pos, 14f, NoiseKind.Machine, who);
                    break;
            }
        }

        /// <summary>Returns true when the biome has dealt with the request itself.</summary>
        protected virtual bool OnInteract(PlayerInfo who, EntityDef e, int arg, uint items) => false;

        protected EntityDef Find(string key) => L.vars.TryGetValue(key, out int id) ? L.Entity(id) : null;

        protected IEnumerable<EntityDef> All(EntityKind kind)
        {
            foreach (EntityDef entity in L.entities)
            {
                if (entity.kind == kind)
                {
                    yield return entity;
                }
            }
        }

        protected void Circuit(int circuit, bool on)
        {
            S.Event(WorldEvent.Circuit, circuit, on ? 1 : 0, Vector3.zero);
            circuits[circuit] = on;
        }

        readonly Dictionary<int, bool> circuits = new Dictionary<int, bool>();

        public void ResendCircuits()
        {
            foreach (KeyValuePair<int, bool> item in circuits)
            {
                S.Event(WorldEvent.Circuit, item.Key, item.Value ? 1 : 0, Vector3.zero);
            }
        }
    }

    public enum WorldEvent : byte
    {
        Circuit,        // a: circuit, b: on
        Blackout,       // a: tenths of seconds, b: zone or 0 for everything
        Surge,          // lamps go wild for a moment
        Whisper, Steps, Knock, Scream, Announce, Phone, Breath,
        Drift,          // furniture has moved: a = seed
        Collapse,       // endless mode: a = seconds left
        Figure,         // somebody stands where nobody should be
        Alarm, Anomaly,
        Achievement,    // a: number of the achievement, everybody in the team gets it
    }

    /// <summary>Level 1.</summary>
    public sealed class LogicOffice : LevelLogic
    {
        bool power;

        protected override void Setup()
        {
            Circuit(GenOffice.LiftCircuit, false);
        }

        protected override bool OnInteract(PlayerInfo who, EntityDef e, int arg, uint items)
        {
            switch (e.kind)
            {
                case EntityKind.Breakers:
                    if (S.Get(e.id) == 0)
                    {
                        S.SetState(e.id, 1);
                        power = true;
                        Circuit(GenOffice.LiftCircuit, true);
                        S.SetState(L.vars["pad"], 1);
                        // the same breaker feeds the broken lamps above the wet carpet
                        foreach (EntityDef machine in All(EntityKind.Machine))
                        {
                            S.SetState(machine.id, 1);
                        }
                        S.ToastAll("toast.lift.power");
                        Noise(e.pos, 13f, NoiseKind.Machine, who);
                        director.Progress();
                    }
                    return true;
                case EntityKind.Keypad:
                    if (!power)
                    {
                        S.Cue(e.id, 3);
                    }
                    else if (arg == e.b)
                    {
                        S.Cue(e.id, 2);
                        S.SetState(e.id, 2);
                        S.SetState(L.vars["lift"], 1);
                        S.ToastAll("toast.lift.open");
                        Noise(e.pos, 20f, NoiseKind.Machine, who);
                        director.Progress();
                    }
                    else
                    {
                        S.Cue(e.id, 1);
                        Noise(e.pos, 12f, NoiseKind.Machine, who);
                    }
                    return true;
                case EntityKind.Clock:
                    return true;
                case EntityKind.Passage:
                    return true;
            }
            return false;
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
