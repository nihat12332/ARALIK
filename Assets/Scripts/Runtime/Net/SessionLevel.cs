using System.Collections.Generic;
using UnityEngine;

namespace Aralik
{
    /// <summary>A thing that was not part of the generated level: dropped items, marks, ringing clocks, glow sticks.</summary>
    public sealed class Loose
    {
        public int id;
        public Item item;
        public int amount;
        public Vector3 pos;
        public float yaw;
        public byte mode;           // 0 lies around, 1 ringing or burning, 2 painted mark
        public byte owner;
        public float born;
        public LooseView view;
    }

    public sealed partial class Session
    {
        public readonly Dictionary<int, int> states = new Dictionary<int, int>();
        public readonly SortedDictionary<int, Loose> loose = new SortedDictionary<int, Loose>();
        int nextLoose = 1;
        uint poseSequence;
        readonly Dictionary<byte, uint> lastPose = new Dictionary<byte, uint>();
        float poseBroadcast;

        // ------------------------------------------------------------------ level flow

        /// <summary>Host: everybody builds the level described by the run.</summary>
        public void LoadLevel()
        {
            levelSerial++;
            InLevel = true;
            states.Clear();
            loose.Clear();
            moved.Clear();
            paint.Clear();
            logic?.Dispose();
            logic = null;
            run.players = Mathf.Max(1, ConnectedCount);
            foreach (PlayerInfo info in players.Values)
            {
                info.loaded = false;
                info.atExit = false;
                info.status = PlayerStatus.Alive;
                info.hp = 100f;
                info.ClearPoses();
                if (info.peer >= 0)
                {
                    SendLoad(info);
                }
            }
            Game.I.BeginLevel(run.Copy(), levelSerial);
        }

        void SendLoad(PlayerInfo info)
        {
            NetWriter w = Begin(Msg.Load).Int(levelSerial);
            run.Write(w);
            ToPlayer(info, w);
        }

        /// <summary>Called when the local machine has finished building.</summary>
        public void LocalLoaded(int serial)
        {
            if (serial != levelSerial)
            {
                return;
            }
            Me.loaded = true;
            if (Host)
            {
                logic = LevelLogic.Create(run.biome);
                logic.Begin(this, LevelRuntime.Current);
                TryStart();
            }
            else
            {
                ToHost(Begin(Msg.Loaded).Int(serial));
            }
        }

        public bool Started { get; private set; }
        float waitingSince;

        void TryStart()
        {
            bool all = true;
            foreach (PlayerInfo info in players.Values)
            {
                all &= !info.connected || info.loaded;
            }
            if (!Started && Me.loaded && (all || (waitingSince > 0f && Now - waitingSince > 45f)))
            {
                Started = true;
                foreach (PlayerInfo info in players.Values)
                {
                    if (info.peer >= 0 && info.loaded)
                    {
                        SendStart(info);
                    }
                }
                Game.I.LevelStarted();
            }
            else if (waitingSince <= 0f)
            {
                waitingSince = Now;
            }
        }

        // things that are not entity states but still change the level for good
        readonly Dictionary<int, (int yaw, Vector3 pos)> moved = new Dictionary<int, (int, Vector3)>();
        readonly Queue<(byte owner, Vector3 pos, Vector3 normal)> paint = new Queue<(byte, Vector3, Vector3)>();

        /// <summary>Client: the picture of the level has arrived. Until then single changes are skipped, the picture contains them.</summary>
        bool synced;

        void SendStart(PlayerInfo info)
        {
            SendSnapshot(info);
            ToPlayer(info, Begin(Msg.Start).Int(levelSerial));
        }

        public void ResetStart()
        {
            Started = false;
            waitingSince = 0f;
        }

        void SendSnapshot(PlayerInfo info)
        {
            NetWriter w = Begin(Msg.Snapshot);
            w.UShort(states.Count);
            foreach (KeyValuePair<int, int> item in states)
            {
                w.UShort(item.Key).Int(item.Value);
            }
            w.UShort(loose.Count);
            foreach (Loose item in loose.Values)
            {
                WriteLoose(w, item);
            }
            ToPlayer(info, w);
            foreach (KeyValuePair<int, (int yaw, Vector3 pos)> item in moved)
            {
                ToPlayer(info, Begin(Msg.Event).Byte((int)WorldEvent.Drift).Int(item.Key).Int(item.Value.yaw).Pos(item.Value.pos));
            }
            foreach ((byte owner, Vector3 pos, Vector3 normal) in paint)
            {
                ToPlayer(info, Begin(Msg.Mark).Byte(owner).Pos(pos).Unit(normal.x).Unit(normal.y).Unit(normal.z).Byte(1));
            }
            logic?.Welcome(info);
            if (info.returned && info.bag != null)
            {
                bool same = info.bagLevel == levelSerial;
                bool walks = same && !info.Has(PoseFlags.OnTrain) && info.pose.time > 0f;
                ToPlayer(info, Begin(Msg.Bag).Bool(same).UShort(info.bag.Length).Bytes(info.bag, 0, info.bag.Length)
                    .Byte(Mathf.RoundToInt(info.hp)).Byte(Mathf.RoundToInt(info.sanity)).Byte((int)info.status).Bool(walks).Pos(info.pose.pos).Angle(info.pose.yaw));
            }
            info.returned = false;
        }

        // ------------------------------------------------------------------ world state

        public int Get(int entity)
        {
            if (states.TryGetValue(entity, out int value))
            {
                return value;
            }
            EntityDef def = LevelRuntime.Current?.level?.Entity(entity);
            return def?.init ?? 0;
        }

        /// <summary>Host only.</summary>
        public void SetState(int entity, int value)
        {
            if (!Host || Get(entity) == value)
            {
                return;
            }
            states[entity] = value;
            Broadcast(Begin(Msg.State).UShort(entity).Int(value));
            ApplyState(entity, value, false);
        }

        void ApplyState(int entity, int value, bool instant)
        {
            LevelRuntime runtime = LevelRuntime.Current;
            if (runtime != null && runtime.entities.TryGetValue(entity, out EntityView view))
            {
                view.Change(value, instant);
            }
        }

        /// <summary>Short lived reaction of an entity that is not worth remembering, like a wrong code.</summary>
        public void Cue(int entity, int code)
        {
            Broadcast(Begin(Msg.Cue).UShort(entity).Byte(code));
            PlayCue(entity, code);
        }

        static void PlayCue(int entity, int code)
        {
            if (LevelRuntime.Current != null && LevelRuntime.Current.entities.TryGetValue(entity, out EntityView view))
            {
                view.Cue(code);
            }
        }

        // ------------------------------------------------------------------ requests of the local player

        int lastAsked = -1, lastArgument;
        float askedAt;

        public void Interact(int entity, int arg = 0)
        {
            uint items = Game.I.player != null ? Game.I.player.bag.Mask : 0u;
            if (Host)
            {
                logic?.Interact(Me, entity, arg, items);
            }
            else
            {
                // the answer needs a round trip; a second press before it arrives would use the same fuse twice
                float wait = Mathf.Clamp(Me.ping * 0.0013f, 0.15f, 0.9f);
                if (entity == lastAsked && arg == lastArgument && Now - askedAt < wait && Now >= askedAt)
                {
                    return;
                }
                lastAsked = entity;
                lastArgument = arg;
                askedAt = Now;
                ToHost(Begin(Msg.Interact).UShort(entity).Int(arg).UInt(items));
            }
        }

        public void MakeNoise(Vector3 position, float loudness, NoiseKind kind)
        {
            if (Host)
            {
                logic?.Noise(position, loudness, kind, Me);
            }
            else if (loudness > 1.5f)
            {
                ToHost(Begin(Msg.Noise).Pos(position).Byte(Mathf.RoundToInt(loudness * 4f)).Byte((int)kind));
            }
        }

        public void DropItem(Item item, int amount, Vector3 position, float yaw, byte mode)
        {
            if (Host)
            {
                AddLoose(item, amount, position, yaw, mode, LocalId);
            }
            else
            {
                ToHost(Begin(Msg.DropItem).Byte((int)item).Byte(amount).Pos(position).Angle(yaw).Byte(mode));
            }
        }

        public void TakeLoose(int id)
        {
            if (Host)
            {
                PickLoose(Me, id);
            }
            else
            {
                ToHost(Begin(Msg.TakeLoose).UShort(id));
            }
        }

        public void HandOver(byte target, Item item, int amount)
        {
            if (Host)
            {
                Pass(Me, target, item, amount);
            }
            else
            {
                ToHost(Begin(Msg.HandOver).Byte(target).Byte((int)item).Byte(amount));
            }
        }

        void Pass(PlayerInfo from, byte target, Item item, int amount)
        {
            if (players.TryGetValue(target, out PlayerInfo info) && info.connected && info.loaded)
            {
                Give(info, item, amount);
                Toast(info, "toast.received", from.name, "@" + ItemTable.Of(item).key);
            }
            else
            {
                Give(from, item, amount);
            }
        }

        public void Revive(byte target)
        {
            if (Host)
            {
                DoRevive(Me, target);
            }
            else
            {
                ToHost(Begin(Msg.Revive).Byte(target));
            }
        }

        void DoRevive(PlayerInfo by, byte target)
        {
            if (!players.TryGetValue(target, out PlayerInfo info) || info.status != PlayerStatus.Down)
            {
                return;
            }
            if (info.local)
            {
                Game.I.player.Revived(by);
            }
            else
            {
                ToPlayer(info, Begin(Msg.Revived).Byte(by.id));
            }
        }

        public void SetAtExit(bool value)
        {
            Me.atExit = value;
            if (Host)
            {
                logic?.ExitChanged();
                Broadcast(Begin(Msg.AtExit).Byte(LocalId).Bool(value));
            }
            else
            {
                ToHost(Begin(Msg.AtExit).Bool(value));
            }
        }

        /// <summary>Host: tells everybody that a player waits at an exit.</summary>
        public void MarkAtExit(PlayerInfo who)
        {
            Broadcast(Begin(Msg.AtExit).Byte(who.id).Bool(who.atExit));
            Changed();
        }

        void Remember(byte owner, Vector3 position, Vector3 normal, int kind)
        {
            if (kind == 1)
            {
                paint.Enqueue((owner, position, normal));
                if (paint.Count > 60)
                {
                    paint.Dequeue();        // the views keep sixty as well
                }
            }
        }

        public void PlaceMark(Vector3 position, Vector3 normal, int kind)
        {
            if (Host)
            {
                Remember(LocalId, position, normal, kind);
                Broadcast(Begin(Msg.Mark).Byte(LocalId).Pos(position).Unit(normal.x).Unit(normal.y).Unit(normal.z).Byte(kind));
                Game.I.ShowMark(Me, position, normal, kind);
            }
            else
            {
                ToHost(Begin(Msg.Mark).Pos(position).Unit(normal.x).Unit(normal.y).Unit(normal.z).Byte(kind));
            }
        }

        // ------------------------------------------------------------------ host services used by the level logic

        public void Give(PlayerInfo who, Item item, int amount)
        {
            if (who.local)
            {
                Game.I.player?.Receive(item, amount);
            }
            else
            {
                ToPlayer(who, Begin(Msg.Give).Byte((int)item).Byte(amount));
            }
        }

        public void Take(PlayerInfo who, Item item, int amount = 1)
        {
            if (who.local)
            {
                Game.I.player?.bag.Remove(item, amount);
            }
            else
            {
                ToPlayer(who, Begin(Msg.Take).Byte((int)item).Byte(amount));
            }
        }

        public void Toast(PlayerInfo who, string key, string a = "", string b = "")
        {
            if (who.local)
            {
                Game.I.ui?.Toast(key, a, b);
            }
            else
            {
                ToPlayer(who, Begin(Msg.Toast).Text(key).Text(a).Text(b));
            }
        }

        public void ToastAll(string key, string a = "", string b = "")
        {
            Broadcast(Begin(Msg.Toast).Text(key).Text(a).Text(b));
            Game.I.ui?.Toast(key, a, b);
        }

        /// <summary>Sound everybody hears at a place. Loudness above zero also reaches the creatures.</summary>
        public void Sound(string name, Vector3 position, float volume = 1f, float loudness = 0f, float range = 18f)
        {
            Broadcast(Begin(Msg.Sound).Text(name).Pos(position).Byte(Mathf.RoundToInt(volume * 100f)).Byte(Mathf.RoundToInt(range)));
            Sfx.At(name, position, volume, range);
            if (loudness > 0f)
            {
                logic?.Noise(position, loudness, NoiseKind.Machine, null);
            }
        }

        public void Hurt(PlayerInfo who, float amount, HurtKind kind, Vector3 from)
        {
            if (who.local)
            {
                Game.I.player?.Hurt(amount, kind, from);
            }
            else
            {
                ToPlayer(who, Begin(Msg.Hurt).Byte(Mathf.RoundToInt(amount)).Byte((int)kind).Pos(from));
            }
        }

        /// <summary>Takes reason, not blood.</summary>
        public void DrainMind(PlayerInfo who, float amount) => Hurt(who, amount, HurtKind.Mind, who.pose.pos);

        /// <summary>Director events: blackouts, moving furniture, whispers. Meaning of a and b depends on the kind.</summary>
        public void Event(WorldEvent kind, int a, int b, Vector3 position)
        {
            if (kind == WorldEvent.Drift)
            {
                position = NetWriter.WirePosition(position);
                moved[a] = (b, position);
            }
            Broadcast(Begin(Msg.Event).Byte((int)kind).Int(a).Int(b).Pos(position));
            Game.I.WorldEvent(kind, a, b, position);
        }

        public void SendCreatures(NetWriter payload)
        {
            FastBroadcast(Begin(Msg.Creatures).Bytes(payload.data, 0, payload.length));
        }

        public void CreatureCue(int creature, int code, int arg)
        {
            Broadcast(Begin(Msg.CreatureCue).Byte(creature).Byte(code).Int(arg));
            Game.I.CreatureCue(creature, code, arg);
        }

        public void SendTrain(float position, float speed, int state)
        {
            FastBroadcast(Begin(Msg.Train).Float(position).Float(speed).Byte(state));
        }

        public void SetWater(int index)
        {
            Broadcast(Begin(Msg.Water).Byte(index).Bool(false));
            LevelRuntime.Current?.water?.SetLevel(index, false);
        }

        /// <summary>For somebody who arrives late: the water already stands there.</summary>
        public void TellWater(PlayerInfo who, int index) => ToPlayer(who, Begin(Msg.Water).Byte(index).Bool(true));

        public void End(int ending)
        {
            Broadcast(Begin(Msg.Ending).Byte(ending));
            InLevel = false;
            Game.I.ShowEnding(ending);
        }

        public void AllLost()
        {
            Broadcast(Begin(Msg.GameOver));
            Game.I.GameOver();
        }

        // ------------------------------------------------------------------ loose things

        static void WriteLoose(NetWriter w, Loose item) => w.UShort(item.id).Byte((int)item.item).Byte(item.amount).Pos(item.pos).Angle(item.yaw)
            .Byte(item.mode).Byte(item.owner).Float(item.born);

        static Loose ReadLoose(NetReader r) => new Loose
        {
            id = r.UShort(), item = (Item)r.Byte(), amount = r.Byte(), pos = r.Pos(), yaw = r.Angle(), mode = r.Byte(), owner = r.Byte(),
            born = r.Float(),
        };

        public Loose AddLoose(Item item, int amount, Vector3 position, float yaw, byte mode, byte owner)
        {
            var added = new Loose
            {
                id = nextLoose++, item = item, amount = amount, pos = position, yaw = yaw, mode = mode, owner = owner, born = Now,
            };
            loose[added.id] = added;
            NetWriter w = Begin(Msg.LooseAdd);
            WriteLoose(w, added);
            Broadcast(w);
            added.view = LooseView.Create(added);
            return added;
        }

        public void RemoveLoose(int id)
        {
            if (!loose.TryGetValue(id, out Loose item))
            {
                return;
            }
            loose.Remove(id);
            Broadcast(Begin(Msg.LooseRemove).UShort(id));
            if (item.view != null)
            {
                Object.Destroy(item.view.gameObject);
            }
        }

        void PickLoose(PlayerInfo who, int id)
        {
            if (loose.TryGetValue(id, out Loose item) && item.mode != 2)
            {
                RemoveLoose(id);
                Give(who, item.item, item.amount);
            }
        }

        // ------------------------------------------------------------------ per frame

        void TickLevel(float delta)
        {
            if (Host)
            {
                if (!Started && Me.loaded)
                {
                    TryStart();
                }
                if (Started)
                {
                    logic?.Tick(delta);
                }
            }
            foreach (PlayerInfo info in players.Values)
            {
                if (!info.local && info.connected)
                {
                    info.Sample(Now - 0.12f);
                }
            }
            LocalPlayer me = Game.I.player;
            if (me == null || !Me.loaded)
            {
                return;
            }
            Me.pose = me.CurrentPose();
            Me.hp = me.vitals.hp;
            Me.sanity = me.vitals.sanity;
            Me.status = me.vitals.status;
            if (link == null)
            {
                return;
            }
            poseTimer -= delta;
            if (poseTimer <= 0f)
            {
                poseTimer = 0.05f;
                if (Host)
                {
                    BroadcastPoses();
                }
                else
                {
                    NetWriter w = Begin(Msg.Pose).UInt(++poseSequence);
                    WritePose(w, Me.pose, Now);
                    Fast(0, w);
                }
            }
            vitalsTimer -= delta;
            if (vitalsTimer <= 0f)
            {
                vitalsTimer = 0.4f;
                NetWriter w = Begin(Msg.Vitals).Byte(LocalId).Byte(Mathf.CeilToInt(Me.hp)).Byte(Mathf.CeilToInt(Me.sanity)).Byte((int)Me.status);
                if (Host)
                {
                    Broadcast(w);
                }
                else
                {
                    ToHost(w);
                    byte[] bag = me.bag.Pack();
                    ToHost(Begin(Msg.Bag).UShort(bag.Length).Bytes(bag, 0, bag.Length));
                }
            }
        }

        static void WritePose(NetWriter w, Pose pose, float time) => w.Float(time).Pos(pose.pos).Angle(pose.yaw).Unit(pose.pitch / 90f)
            .UShort((int)pose.flags).Byte((int)pose.held);

        static Pose ReadPose(NetReader r) => new Pose
        {
            time = r.Float(), pos = r.Pos(), yaw = r.Angle(), pitch = r.Unit() * 90f, flags = (PoseFlags)r.UShort(), held = (Item)r.Byte(),
        };

        /// <summary>Everybody gets the poses of the players that matter to them: near ones always, far ones at a quarter of the rate.</summary>
        void BroadcastPoses()
        {
            poseSequence++;
            Me.pose.time = Now;
            foreach (PlayerInfo target in players.Values)
            {
                if (target.peer < 0 || !target.loaded)
                {
                    continue;
                }
                NetWriter w = Begin(Msg.Poses).UInt(poseSequence);
                foreach (PlayerInfo info in players.Values)
                {
                    if (info.id == target.id || !info.connected || !info.loaded)
                    {
                        continue;
                    }
                    bool far = (info.pose.pos - target.pose.pos).sqrMagnitude > 1600f && target.status == PlayerStatus.Alive;
                    if (far && (poseSequence + info.id) % 4 != 0)
                    {
                        continue;
                    }
                    w.Byte(info.id);
                    WritePose(w, info.pose, info.local ? Now : info.pose.time);
                }
                Fast(target.peer, w);
            }
        }

        // ------------------------------------------------------------------ messages from clients

        void LevelFromClient(PlayerInfo from, Msg type, NetReader r)
        {
            switch (type)
            {
                case Msg.Loaded:
                    if (r.Int() != levelSerial)
                    {
                        return;
                    }
                    from.loaded = true;
                    WritePlayer(Begin(Msg.Player), from);
                    Broadcast(scratch);
                    if (Started)
                    {
                        SendStart(from);
                    }
                    else
                    {
                        TryStart();
                    }
                    break;
                case Msg.Pose:
                {
                    uint sequence = r.UInt();
                    if (lastPose.TryGetValue(from.id, out uint last) && sequence <= last && last - sequence < 1000)
                    {
                        return;
                    }
                    lastPose[from.id] = sequence;
                    from.Push(ReadPose(r));
                    break;
                }
                case Msg.Interact:
                {
                    int entity = r.UShort();
                    int arg = r.Int();
                    logic?.Interact(from, entity, arg, r.UInt());
                    break;
                }
                case Msg.Noise:
                {
                    Vector3 position = r.Pos();
                    float loudness = r.Byte() / 4f;
                    logic?.Noise(position, loudness, (NoiseKind)r.Byte(), from);
                    break;
                }
                case Msg.DropItem:
                {
                    var item = (Item)r.Byte();
                    int amount = r.Byte();
                    Vector3 position = r.Pos();
                    float yaw = r.Angle();
                    AddLoose(item, amount, position, yaw, r.Byte(), from.id);
                    break;
                }
                case Msg.TakeLoose:
                    PickLoose(from, r.UShort());
                    break;
                case Msg.HandOver:
                {
                    byte target = r.Byte();
                    var item = (Item)r.Byte();
                    Pass(from, target, item, r.Byte());
                    break;
                }
                case Msg.Revive:
                    DoRevive(from, r.Byte());
                    break;
                case Msg.AtExit:
                    from.atExit = r.Bool();
                    Broadcast(Begin(Msg.AtExit).Byte(from.id).Bool(from.atExit));
                    logic?.ExitChanged();
                    break;
                case Msg.Mark:
                {
                    Vector3 position = r.Pos();
                    var normal = new Vector3(r.Unit(), r.Unit(), r.Unit());
                    int kind = r.Byte();
                    Remember(from.id, position, normal, kind);
                    Broadcast(Begin(Msg.Mark).Byte(from.id).Pos(position).Unit(normal.x).Unit(normal.y).Unit(normal.z).Byte(kind));
                    Game.I.ShowMark(from, position, normal, kind);
                    break;
                }
                case Msg.Vitals:
                {
                    r.Byte();
                    from.hp = r.Byte();
                    from.sanity = r.Byte();
                    PlayerStatus before = from.status;
                    from.status = (PlayerStatus)r.Byte();
                    Broadcast(Begin(Msg.Vitals).Byte(from.id).Byte((int)from.hp).Byte((int)from.sanity).Byte((int)from.status), from.id);
                    if (before != from.status)
                    {
                        logic?.StatusChanged(from, before);
                        Changed();
                    }
                    break;
                }
                case Msg.Bag:
                {
                    int count = r.UShort();
                    var bag = new byte[count];
                    for (int i = 0; i < count; i++)
                    {
                        bag[i] = r.Byte();
                    }
                    from.bag = bag;
                    from.bagLevel = from.loaded ? levelSerial : -1;
                    break;
                }
                case Msg.Voice:
                    RelayVoice(from, r);
                    break;
            }
        }

        // ------------------------------------------------------------------ messages from the host

        static bool Waits(Msg type)
        {
            switch (type)
            {
                case Msg.State: case Msg.Cue: case Msg.LooseAdd: case Msg.LooseRemove: case Msg.Hurt: case Msg.Mark: case Msg.Creatures:
                case Msg.CreatureCue: case Msg.Event: case Msg.Sound: case Msg.Water: case Msg.Train: case Msg.Poses: case Msg.Revived:
                    return true;
                default:
                    return false;
            }
        }

        void LevelFromHost(Msg type, NetReader r)
        {
            if (!synced && Waits(type))
            {
                return;
            }
            switch (type)
            {
                case Msg.Load:
                {
                    levelSerial = r.Int();
                    run.Read(r);
                    states.Clear();
                    loose.Clear();
                    lastPose.Clear();
                    synced = false;
                    Started = false;
                    InLevel = true;
                    NetLog.Write("oturum", $"bölüm yükleniyor: {run.biome}, sıra {levelSerial}");
                    foreach (PlayerInfo info in players.Values)
                    {
                        info.atExit = false;
                        info.loaded = false;
                        info.status = PlayerStatus.Alive;
                        info.ClearPoses();
                    }
                    Game.I.BeginLevel(run.Copy(), levelSerial);
                    break;
                }
                case Msg.Snapshot:
                {
                    if (!Me.loaded)
                    {
                        break;      // belongs to the level before
                    }
                    synced = true;
                    int count = r.UShort();
                    for (int i = 0; i < count; i++)
                    {
                        int entity = r.UShort();
                        int value = r.Int();
                        states[entity] = value;
                        ApplyState(entity, value, true);
                    }
                    count = r.UShort();
                    for (int i = 0; i < count; i++)
                    {
                        Loose item = ReadLoose(r);
                        if (!loose.ContainsKey(item.id))
                        {
                            loose[item.id] = item;
                            item.view = LooseView.Create(item);
                        }
                    }
                    break;
                }
                case Msg.Start:
                    if (r.Int() == levelSerial && synced)
                    {
                        Started = true;
                        NetLog.Write("oturum", $"bölüm başladı, {states.Count} durum, {loose.Count} eşya");
                        Game.I.LevelStarted();
                    }
                    break;
                case Msg.State:
                {
                    int entity = r.UShort();
                    int value = r.Int();
                    states[entity] = value;
                    ApplyState(entity, value, false);
                    break;
                }
                case Msg.Cue:
                {
                    int entity = r.UShort();
                    PlayCue(entity, r.Byte());
                    break;
                }
                case Msg.Poses:
                {
                    uint sequence = r.UInt();
                    if (lastPose.TryGetValue(0, out uint last) && sequence <= last && last - sequence < 1000)
                    {
                        return;
                    }
                    lastPose[0] = sequence;
                    while (r.Left > 0)
                    {
                        byte id = r.Byte();
                        Pose pose = ReadPose(r);
                        if (players.TryGetValue(id, out PlayerInfo info) && !info.local)
                        {
                            info.loaded = true;
                            info.Push(pose);
                        }
                    }
                    break;
                }
                case Msg.Give:
                {
                    var item = (Item)r.Byte();
                    Game.I.player?.Receive(item, r.Byte());
                    break;
                }
                case Msg.Take:
                {
                    var item = (Item)r.Byte();
                    Game.I.player?.bag.Remove(item, r.Byte());
                    break;
                }
                case Msg.Toast:
                {
                    string key = r.Text();
                    string a = r.Text();
                    Game.I.ui?.Toast(key, a, r.Text());
                    break;
                }
                case Msg.LooseAdd:
                {
                    Loose item = ReadLoose(r);
                    if (!loose.ContainsKey(item.id))
                    {
                        loose[item.id] = item;
                        item.view = LooseView.Create(item);
                    }
                    break;
                }
                case Msg.LooseRemove:
                {
                    int id = r.UShort();
                    if (loose.TryGetValue(id, out Loose item))
                    {
                        loose.Remove(id);
                        if (item.view != null)
                        {
                            Object.Destroy(item.view.gameObject);
                        }
                    }
                    break;
                }
                case Msg.Hurt:
                {
                    float amount = r.Byte();
                    var kind = (HurtKind)r.Byte();
                    Game.I.player?.Hurt(amount, kind, r.Pos());
                    break;
                }
                case Msg.Vitals:
                {
                    if (players.TryGetValue(r.Byte(), out PlayerInfo info) && !info.local)
                    {
                        info.hp = r.Byte();
                        info.sanity = r.Byte();
                        var status = (PlayerStatus)r.Byte();
                        if (status != info.status)
                        {
                            info.status = status;
                            Changed();
                        }
                    }
                    break;
                }
                case Msg.Revived:
                {
                    players.TryGetValue(r.Byte(), out PlayerInfo by);
                    Game.I.player?.Revived(by);
                    break;
                }
                case Msg.AtExit:
                {
                    if (players.TryGetValue(r.Byte(), out PlayerInfo info))
                    {
                        info.atExit = r.Bool();
                        Changed();
                    }
                    break;
                }
                case Msg.Mark:
                {
                    players.TryGetValue(r.Byte(), out PlayerInfo info);
                    Vector3 position = r.Pos();
                    var normal = new Vector3(r.Unit(), r.Unit(), r.Unit());
                    Game.I.ShowMark(info, position, normal, r.Byte());
                    break;
                }
                case Msg.Creatures:
                    Game.I.CreatureSnapshot(r);
                    break;
                case Msg.CreatureCue:
                {
                    int creature = r.Byte();
                    int code = r.Byte();
                    Game.I.CreatureCue(creature, code, r.Int());
                    break;
                }
                case Msg.Event:
                {
                    var kind = (WorldEvent)r.Byte();
                    int a = r.Int();
                    int b = r.Int();
                    Game.I.WorldEvent(kind, a, b, r.Pos());
                    break;
                }
                case Msg.Sound:
                {
                    string name = r.Text();
                    Vector3 position = r.Pos();
                    float volume = r.Byte() / 100f;
                    Sfx.At(name, position, volume, r.Byte());
                    break;
                }
                case Msg.Water:
                {
                    int index = r.Byte();
                    LevelRuntime.Current?.water?.SetLevel(index, r.Bool());
                    break;
                }
                case Msg.Train:
                {
                    float position = r.Float();
                    float speed = r.Float();
                    Game.I.TrainUpdate(position, speed, r.Byte());
                    break;
                }
                case Msg.Bag:
                {
                    bool same = r.Bool();
                    int count = r.UShort();
                    var bag = new byte[count];
                    for (int i = 0; i < count; i++)
                    {
                        bag[i] = r.Byte();
                    }
                    var back = new Game.Comeback { same = same, hp = r.Byte(), sanity = r.Byte(), status = (PlayerStatus)r.Byte(), placed = r.Bool(), pos = r.Pos(), yaw = r.Angle() };
                    Game.I.ReturnBag(bag, back);
                    break;
                }
                case Msg.Ending:
                    InLevel = false;
                    Game.I.ShowEnding(r.Byte());
                    break;
                case Msg.GameOver:
                    Game.I.GameOver();
                    break;
                case Msg.Voice:
                    ReceiveVoice(r);
                    break;
            }
        }

        // ------------------------------------------------------------------ voice

        /// <summary>Encoded microphone data of the local player.</summary>
        public void SendVoice(byte[] data, int length, bool radio)
        {
            if (link == null)
            {
                return;
            }
            NetWriter w = Begin(Msg.Voice);
            if (Host)
            {
                w.Byte(LocalId).Bool(radio).UShort(length).Bytes(data, 0, length);
                foreach (PlayerInfo info in players.Values)
                {
                    if (info.peer >= 0 && info.loaded && Hears(Me, info, radio))
                    {
                        Fast(info.peer, w);
                    }
                }
            }
            else
            {
                w.Bool(radio).UShort(length).Bytes(data, 0, length);
                Fast(0, w);
            }
        }

        bool Hears(PlayerInfo speaker, PlayerInfo listener, bool radio) => !InLevel || radio || listener.status == PlayerStatus.Dead
            || (speaker.pose.pos - listener.pose.pos).sqrMagnitude < 34f * 34f;

        void RelayVoice(PlayerInfo from, NetReader r)
        {
            bool radio = r.Bool();
            int count = r.UShort();
            int start = r.Position;
            r.Skip(count);
            NetWriter w = Begin(Msg.Voice).Byte(from.id).Bool(radio).UShort(count).Bytes(r.Raw, start, count);
            foreach (PlayerInfo info in players.Values)
            {
                if (info.peer >= 0 && info.id != from.id && Hears(from, info, radio))
                {
                    Fast(info.peer, w);
                }
            }
            if (Hears(from, Me, radio))
            {
                Game.I.voice?.Receive(from, r.Raw, start, count, radio);
            }
        }

        void ReceiveVoice(NetReader r)
        {
            byte id = r.Byte();
            bool radio = r.Bool();
            int count = r.UShort();
            int start = r.Position;
            r.Skip(count);
            if (players.TryGetValue(id, out PlayerInfo from))
            {
                Game.I.voice?.Receive(from, r.Raw, start, count, radio);
            }
        }
    }
}
