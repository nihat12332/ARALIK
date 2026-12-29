using System;
using System.Collections.Generic;
using UnityEngine;

namespace Aralik
{
    public enum Msg : byte
    {
        Hello, Welcome, Refuse, Player, Left, Lobby, Chat, Load, Loaded, Start, Snapshot, Pose, Poses, Interact, State, Cue, Give, Take,
        Toast, LooseAdd, LooseRemove, DropItem, HandOver, Noise, Creatures, CreatureCue, Hurt, Vitals, Revive, Revived, AtExit, Mark, Voice,
        Event, Sound, Ending, Ping, Pong, Ready, Bag, TakeLoose, GameOver, Leave, Water, Train, Clear, Where,
    }

    /// <summary>One game, alone or with others. The host owns the world, every player owns his own body.</summary>
    public sealed partial class Session : IDisposable
    {
        public const int Version = 13;
        public const int MaxPlayers = 8;

        public readonly SortedDictionary<byte, PlayerInfo> players = new SortedDictionary<byte, PlayerInfo>();
        public RunInfo run = new RunInfo();
        public bool Host { get; private set; }
        public byte LocalId { get; private set; }
        public bool Online => link != null;
        public bool Ready { get; private set; }             // the host accepted us
        public string Error { get; private set; }
        public string LobbyName = "";
        public string Password = "";
        public bool IsPublic;
        public int Limit = MaxPlayers;
        public ILink link;
        public bool InLevel { get; private set; }
        public int levelSerial;
        public LevelLogic logic;
        public float voiceTime;
        public long bytesIn, bytesOut;

        public PlayerInfo Me => players.TryGetValue(LocalId, out PlayerInfo info) ? info : null;

        public event Action PlayersChanged;
        public event Action<PlayerInfo, string> ChatReceived;
        public event Action<string> Closed;

        readonly Dictionary<int, byte> peerToPlayer = new Dictionary<int, byte>();
        readonly Dictionary<int, NetWriter> outgoing = new Dictionary<int, NetWriter>();
        readonly NetWriter scratch = new NetWriter();
        readonly NetReader reader = new NetReader();
        readonly HashSet<int> greeted = new HashSet<int>();
        bool disposed;

        // ------------------------------------------------------------------ clock shared by everybody

        double localClock;
        double clockOffset;
        bool clockKnown;
        public float Now => (float)(localClock + clockOffset);

        // ------------------------------------------------------------------ opening and joining

        /// <summary>Tells a player who comes back from a second copy of the game that shares his settings.</summary>
        static readonly string instance = Guid.NewGuid().ToString("N").Substring(0, 12);

        public static Session Alone(RunInfo run)
        {
            var session = new Session { Host = true, Ready = true, run = run, Limit = 1 };
            session.AddLocal(0);
            return session;
        }

        public static Session Open(RunInfo run, ILink link)
        {
            var session = new Session { Host = true, Ready = true, run = run, link = link };
            session.AddLocal(0);
            session.Hook();
            return session;
        }

        public static Session Join(ILink link, string password)
        {
            var session = new Session { Host = false, link = link, Password = password };
            session.Hook();
            return session;
        }

        void AddLocal(byte id)
        {
            LocalId = id;
            players[id] = new PlayerInfo
            {
                id = id, name = Settings.Data.playerName, guid = Settings.Data.playerId, local = true,
                color = PlayerInfo.Palette[id % PlayerInfo.Palette.Length],
            };
        }

        void Hook()
        {
            link.Connected += OnConnected;
            link.Disconnected += OnDisconnected;
            link.Received += OnReceived;
        }

        void OnConnected(int peer)
        {
            if (Host)
            {
                return;     // wait for the hello
            }
            NetWriter w = Begin(Msg.Hello);
            w.Int(Version + Launch.Int("fakeversion", 0)).Text(Settings.Data.playerName).Text(Settings.Data.playerId).Text(Password ?? "").Text(instance);
            ToHost(w);
            greetedAt = heardAt = localClock;
            NetLog.Write("katılım", "kurucuya ulaşıldı, karşılama bekleniyor");
        }

        double greetedAt = -1.0, heardAt;
        readonly Dictionary<int, double> heardFrom = new Dictionary<int, double>();
        readonly Dictionary<int, double> doomed = new Dictionary<int, double>();
        readonly List<int> scrap = new List<int>();

        /// <summary>Seconds since the host has been heard, for the warning on the screen.</summary>
        public float Silence => Host || !Ready ? 0f : (float)(localClock - heardAt);

        /// <summary>Lets the last message arrive before the connection is closed. Otherwise the player would only read that it broke.</summary>
        void Doom(int peer)
        {
            doomed[peer] = localClock + 1.0;
        }

        void OnDisconnected(int peer, string reason)
        {
            if (!Host)
            {
                NetLog.Write("oturum", $"bağlantı bitti: {Error ?? reason}, {localClock - heardAt:F1} sn önce son veri, gelen {bytesIn / 1024} KB, giden {bytesOut / 1024} KB");
                Close(Error ?? reason);
                return;
            }
            greeted.Remove(peer);
            outgoing.Remove(peer);
            heardFrom.Remove(peer);
            doomed.Remove(peer);
            NetLog.Write("kurucu", $"bağlantı #{peer} bitti: {reason}");
            if (!peerToPlayer.TryGetValue(peer, out byte id))
            {
                return;
            }
            peerToPlayer.Remove(peer);
            PlayerInfo info = players[id];
            info.connected = false;
            info.loaded = false;
            info.atExit = false;
            info.peer = -1;
            info.leftAt = Now;
            info.mayReturn = Lobby.CanRecover(reason);
            NetLog.Write("kurucu", $"oyuncu {info.id} \"{info.name}\" ayrıldı ({reason})");
            logic?.PlayerLeft(info);
            Broadcast(Begin(Msg.Left).Byte(id));
            ToastAll("toast.left", info.name);
            Changed();
        }

        void Close(string reason)
        {
            if (disposed)
            {
                return;
            }
            Error = reason;
            Closed?.Invoke(reason);
        }

        void Changed() => PlayersChanged?.Invoke();

        // ------------------------------------------------------------------ sending

        /// <summary>Starts a message in the shared scratch buffer. It has to be sent before the next one begins.</summary>
        NetWriter Begin(Msg type)
        {
            scratch.Reset().Byte((int)type);
            return scratch;
        }

        void Queue(int peer, NetWriter w)
        {
            if (!outgoing.TryGetValue(peer, out NetWriter pack))
            {
                pack = new NetWriter();
                outgoing[peer] = pack;
            }
            if (pack.length + w.length + 3 > 1100 && pack.length > 0)
            {
                link.Send(peer, pack.data, pack.length, true);
                bytesOut += pack.length;
                pack.Reset();
            }
            pack.UShort(w.length & 0x7FFF);
            if (w.length > 0x7FFF)
            {
                throw new InvalidOperationException("message too long");
            }
            pack.Bytes(w.data, 0, w.length);
        }

        void ToHost(NetWriter w)
        {
            if (link != null)
            {
                Queue(0, w);
            }
        }

        void ToPlayer(PlayerInfo info, NetWriter w)
        {
            if (info.peer >= 0)
            {
                Queue(info.peer, w);
            }
        }

        void Broadcast(NetWriter w, byte except = 255)
        {
            foreach (PlayerInfo info in players.Values)
            {
                if (info.peer >= 0 && info.id != except)
                {
                    Queue(info.peer, w);
                }
            }
        }

        void Fast(int peer, NetWriter w)
        {
            // unreliable packets carry a single message with the same framing
            var pack = fastPack.Reset();
            pack.UShort(w.length).Bytes(w.data, 0, w.length);
            link.Send(peer, pack.data, pack.length, false);
            bytesOut += pack.length;
        }

        readonly NetWriter fastPack = new NetWriter();

        void FastBroadcast(NetWriter w, byte except = 255)
        {
            foreach (PlayerInfo info in players.Values)
            {
                if (info.peer >= 0 && info.id != except && info.loaded)
                {
                    Fast(info.peer, w);
                }
            }
        }

        void Flush()
        {
            if (link == null)
            {
                return;
            }
            foreach (KeyValuePair<int, NetWriter> item in outgoing)
            {
                if (item.Value.length > 0)
                {
                    link.Send(item.Key, item.Value.data, item.Value.length, true);
                    bytesOut += item.Value.length;
                    item.Value.Reset();
                }
            }
        }

        // ------------------------------------------------------------------ frame

        float poseTimer, vitalsTimer, pingTimer;
        double lastPollRealtime = -1;


        public void Tick(float delta)
        {
            if (disposed)
            {
                return;
            }
            double realNow = Time.realtimeSinceStartupAsDouble;
            if (!Host && Ready && lastPollRealtime >= 0 && realNow - lastPollRealtime > UtpLink.SilenceLimit * 0.001 + 2)
            {
                NetLog.Write("oturum", $"istemci {realNow-lastPollRealtime:F1} sn askıda kaldı; güncel dünya yeniden isteniyor");
                Close("net.resume");
                return;
            }
            lastPollRealtime = realNow;
            localClock += delta;
            Perf.Begin(Perf.Part.Net);
            link?.Poll();
            Perf.End(Perf.Part.Net);
            if (disposed)
            {
                return;
            }
            if (!Host && !Ready && greetedAt >= 0.0 && localClock - greetedAt > 12.0)
            {
                Close("net.nowelcome");
                return;
            }
            if (doomed.Count > 0)
            {
                scrap.Clear();
                foreach (KeyValuePair<int, double> item in doomed)
                {
                    if (localClock > item.Value)
                    {
                        scrap.Add(item.Key);
                    }
                }
                foreach (int peer in scrap)
                {
                    link.Kick(peer);
                    OnDisconnected(peer, "net.kicked");
                }
            }
            if (link != null)
            {
                pingTimer -= delta;
                if (pingTimer <= 0f && Ready)
                {
                    pingTimer = clockKnown || Host ? 1f : 0.2f;
                    if (Host)
                    {
                        Broadcast(Begin(Msg.Ping).Float((float)localClock));
                    }
                    else
                    {
                        ToHost(Begin(Msg.Ping).Float((float)localClock));
                    }
                }
            }
            if (InLevel)
            {
                TickLevel(delta);
            }
            Perf.Begin(Perf.Part.Net);
            Flush();
            Perf.End(Perf.Part.Net);
        }

        void OnReceived(int peer, byte[] data, int length)
        {
            bytesIn += length;
            if (Host)
            {
                if (doomed.ContainsKey(peer))
                {
                    return;
                }
                heardFrom[peer] = localClock;
            }
            else
            {
                heardAt = localClock;
            }
            var outer = new NetReader().Set(data, 0, length);
            while (outer.Left >= 3)
            {
                int size = outer.UShort();
                if (size > outer.Left)
                {
                    return;
                }
                int start = outer.Position;
                outer.Skip(size);
                var type = (Msg)255;
                try
                {
                    reader.Set(data, start, size);
                    type = (Msg)reader.Byte();
                    Handle(peer, type, reader);
                }
                catch (IndexOutOfRangeException)
                {
                    NetLog.Write("oturum", $"bozuk mesaj {type} #{peer}, {size} bayt");
                }
                catch (Exception e)
                {
                    // one message that fails must not take the rest of the packet with it
                    NetLog.Write("oturum", $"{type} işlenemedi #{peer}: {e}");
                    Debug.LogException(e);
                }
                if (disposed)
                {
                    return;
                }
            }
        }

        void Handle(int peer, Msg type, NetReader r)
        {
            if (Host)
            {
                if (type == Msg.Hello)
                {
                    OnHello(peer, r);
                    return;
                }
                if (!peerToPlayer.TryGetValue(peer, out byte id) || !players.TryGetValue(id, out PlayerInfo from))
                {
                    return;
                }
                HandleFromClient(from, type, r);
            }
            else
            {
                HandleFromHost(type, r);
            }
        }

        // ------------------------------------------------------------------ joining, seen from the host

        void OnHello(int peer, NetReader r)
        {
            int version = r.Int();
            if (!greeted.Add(peer))
            {
                return;
            }
            if (version != Version)
            {
                // older games only know the plain key
                Refuse(peer, version < 11 ? "net.version" : $"net.version|{Version}|{version}");
                return;
            }
            string name = r.Text();
            string guid = r.Text();
            string password = r.Text();
            string copy = r.Text();
            string refuse = !string.IsNullOrEmpty(Password) && password != Password ? "net.password" : null;
            PlayerInfo info = null;
            PlayerInfo stale = null;
            foreach (PlayerInfo known in players.Values)
            {
                if (known.guid != guid || known.local)
                {
                    continue;
                }
                if (!known.connected)
                {
                    info = known;       // somebody comes back
                }
                else if (known.copy == copy || (heardFrom.TryGetValue(known.peer, out double last) && localClock - last > 3.0))
                {
                    stale = known;      // he is back before his old connection has timed out
                }
            }
            if (refuse == null && stale != null)
            {
                NetLog.Write("kurucu", $"oyuncu {stale.id} eski bağlantısı kapanmadan döndü");
                int old = stale.peer;
                link.Kick(old);
                OnDisconnected(old, "net.lost");
                info = stale;
            }
            int connected = 0;
            foreach (PlayerInfo known in players.Values)
            {
                connected += known.connected ? 1 : 0;
            }
            if (refuse == null && connected >= Limit)
            {
                refuse = $"net.full|{connected}|{Limit}";
            }
            byte free = 255;
            for (byte i = 0; i < MaxPlayers && info == null; i++)
            {
                if (!players.ContainsKey(i))
                {
                    free = i;
                    break;
                }
            }
            if (refuse == null && info == null && free == 255)
            {
                // give away the seat of the player who has been gone the longest
                foreach (PlayerInfo known in players.Values)
                {
                    if (!known.connected && (info == null || known.leftAt < info.leftAt))
                    {
                        info = known;
                    }
                }
                if (info == null)
                {
                    refuse = $"net.full|{connected}|{Limit}";
                }
                else
                {
                    info.bag = null;
                    info.status = PlayerStatus.Alive;
                }
            }
            if (refuse != null)
            {
                Refuse(peer, refuse);
                return;
            }
            bool back = info != null && info.guid == guid;
            if (info == null)
            {
                info = new PlayerInfo { id = free, color = PlayerInfo.Palette[free % PlayerInfo.Palette.Length] };
                players[free] = info;
            }
            info.name = string.IsNullOrWhiteSpace(name) ? "Oyuncu " + (info.id + 1) : name.Substring(0, Mathf.Min(name.Length, 20));
            info.guid = guid;
            info.copy = copy;
            info.returned = back;
            info.connected = true;
            info.loaded = false;
            info.peer = peer;
            info.ClearPoses();
            peerToPlayer[peer] = info.id;
            lastPose.Remove(info.id);       // his counter starts again, old numbers would hide every new pose
            NetLog.Write("kurucu", $"oyuncu {info.id} \"{info.name}\" {(back ? "geri döndü" : "katıldı")} (#{peer})");
            NetWriter w = Begin(Msg.Welcome).Byte(info.id).Text(LobbyName).Bool(InLevel);
            run.Write(w);
            ToPlayer(info, w);
            foreach (PlayerInfo known in players.Values)
            {
                if (known.connected || known.id == info.id)
                {
                    WritePlayer(Begin(Msg.Player), known);
                    if (known.id == info.id)
                    {
                        Broadcast(scratch);
                    }
                    else
                    {
                        ToPlayer(info, scratch);
                    }
                }
            }
            SendCodes(info);
            logic?.PlayerBack();
            ToastAll(back ? "toast.back" : "toast.joined", info.name);
            if (InLevel)
            {
                SendLoad(info);
            }
            Changed();
        }

        void Refuse(int peer, string reason)
        {
            NetLog.Write("kurucu", $"bağlantı #{peer} reddedildi: {reason}");
            Queue(peer, Begin(Msg.Refuse).Text(reason));
            Doom(peer);
        }

        void SendCodes(PlayerInfo info) => ToPlayer(info, Begin(Msg.Where).Text(Lobby.NetCode).Text(Lobby.LocalCode));

        /// <summary>Host: everybody knows all ways in, so a lost player finds back even when the first one has closed.</summary>
        public void ShareCodes()
        {
            if (!Host || link == null)
            {
                return;
            }
            foreach (PlayerInfo info in players.Values)
            {
                SendCodes(info);
            }
        }

        static NetWriter WritePlayer(NetWriter w, PlayerInfo info) => w.Byte(info.id).Text(info.name).Color(info.color).Bool(info.ready)
            .Byte((int)info.status).Bool(info.loaded).Text(info.guid.Length > 8 ? info.guid.Substring(0, 8) : info.guid);

        void HandleFromClient(PlayerInfo from, Msg type, NetReader r)
        {
            switch (type)
            {
                case Msg.Ping:
                    ToPlayer(from, Begin(Msg.Pong).Float(r.Float()).Float((float)localClock));
                    break;
                case Msg.Pong:
                    from.ping = Mathf.RoundToInt((float)(localClock - r.Float()) * 1000f);
                    break;
                case Msg.Ready:
                    from.ready = r.Bool();
                    WritePlayer(Begin(Msg.Player), from);
                    Broadcast(scratch);
                    Changed();
                    break;
                case Msg.Chat:
                {
                    string text = r.Text();
                    Broadcast(Begin(Msg.Chat).Byte(from.id).Text(text));
                    ChatReceived?.Invoke(from, text);
                    break;
                }
                case Msg.Player:
                {
                    string name = r.Text();
                    from.name = string.IsNullOrWhiteSpace(name) ? from.name : name.Substring(0, Mathf.Min(name.Length, 20));
                    from.color = r.Color();
                    WritePlayer(Begin(Msg.Player), from);
                    Broadcast(scratch);
                    Changed();
                    break;
                }
                case Msg.Leave:
                {
                    int peer = from.peer;
                    link.Kick(peer);
                    OnDisconnected(peer, "net.left");
                    break;
                }
                default:
                    LevelFromClient(from, type, r);
                    break;
            }
        }

        // ------------------------------------------------------------------ joining, seen from the client

        void HandleFromHost(Msg type, NetReader r)
        {
            switch (type)
            {
                case Msg.Welcome:
                {
                    byte id = r.Byte();
                    LobbyName = r.Text();
                    r.Bool();
                    run.Read(r);
                    AddLocal(id);
                    Ready = true;
                    heardAt = localClock;
                    NetLog.Write("katılım", $"odaya girildi, oyuncu {id}");
                    Lobby.Recovered();
                    Changed();
                    break;
                }
                case Msg.Refuse:
                {
                    string reason = r.Text();
                    NetLog.Write("katılım", "kurucu reddetti: " + reason);
                    Close(reason);
                    break;
                }
                case Msg.Where:
                {
                    string net = r.Text();
                    Lobby.Learn(net, r.Text());
                    break;
                }
                case Msg.Ping:
                    ToHost(Begin(Msg.Pong).Float(r.Float()));
                    break;
                case Msg.Pong:
                {
                    double sent = r.Float();
                    double host = r.Float();
                    double trip = localClock - sent;
                    double offset = host + trip * 0.5 - localClock;
                    // small corrections glide, large ones jump
                    clockOffset = !clockKnown || Math.Abs(offset - clockOffset) > 0.4 ? offset : clockOffset + (offset - clockOffset) * 0.15;
                    clockKnown = true;
                    if (Me != null)
                    {
                        Me.ping = Mathf.RoundToInt((float)trip * 1000f);
                    }
                    break;
                }
                case Msg.Player:
                {
                    byte id = r.Byte();
                    if (!players.TryGetValue(id, out PlayerInfo info))
                    {
                        info = new PlayerInfo { id = id };
                        players[id] = info;
                    }
                    info.name = r.Text();
                    info.color = r.Color();
                    info.ready = r.Bool();
                    var status = (PlayerStatus)r.Byte();
                    if (!info.local)
                    {
                        info.status = status;
                    }
                    bool loaded = r.Bool();
                    if (!info.local)
                    {
                        info.loaded = loaded;
                    }
                    info.connected = true;
                    if (!info.local)
                    {
                        info.guid = r.Text();
                    }
                    info.avatar?.Refresh(info);
                    Changed();
                    break;
                }
                case Msg.Left:
                {
                    if (players.TryGetValue(r.Byte(), out PlayerInfo info))
                    {
                        info.connected = false;
                        info.loaded = false;
                        info.atExit = false;
                        Changed();
                    }
                    break;
                }
                case Msg.Chat:
                {
                    if (players.TryGetValue(r.Byte(), out PlayerInfo info))
                    {
                        ChatReceived?.Invoke(info, r.Text());
                    }
                    break;
                }
                case Msg.Lobby:
                    LobbyName = r.Text();
                    run.Read(r);
                    Changed();
                    break;
                default:
                    LevelFromHost(type, r);
                    break;
            }
        }

        // ------------------------------------------------------------------ lobby actions

        public void SetReady(bool value)
        {
            Me.ready = value;
            if (Host)
            {
                WritePlayer(Begin(Msg.Player), Me);
                Broadcast(scratch);
            }
            else
            {
                ToHost(Begin(Msg.Ready).Bool(value));
            }
            Changed();
        }

        public void SetLook(string name, Color32 color)
        {
            Me.name = name;
            Me.color = color;
            if (Host)
            {
                WritePlayer(Begin(Msg.Player), Me);
                Broadcast(scratch);
            }
            else
            {
                ToHost(Begin(Msg.Player).Text(name).Color(color));
            }
            Changed();
        }

        public void SendChat(string text)
        {
            text = text.Trim();
            if (text.Length == 0)
            {
                return;
            }
            text = text.Substring(0, Mathf.Min(text.Length, 200));
            if (Host)
            {
                Broadcast(Begin(Msg.Chat).Byte(LocalId).Text(text));
                ChatReceived?.Invoke(Me, text);
            }
            else
            {
                ToHost(Begin(Msg.Chat).Text(text));
            }
        }

        public void PublishLobby()
        {
            if (!Host)
            {
                return;
            }
            NetWriter w = Begin(Msg.Lobby).Text(LobbyName);
            run.Write(w);
            Broadcast(w);
            Changed();
        }

        public void Kick(byte id)
        {
            if (Host && players.TryGetValue(id, out PlayerInfo info) && info.peer >= 0)
            {
                Refuse(info.peer, "net.kicked");
            }
        }

        public int ConnectedCount
        {
            get
            {
                int count = 0;
                foreach (PlayerInfo info in players.Values)
                {
                    count += info.connected ? 1 : 0;
                }
                return count;
            }
        }

        public void Dispose()
        {
            if (disposed)
            {
                return;
            }
            disposed = true;  // disconnect callbacks must not re-enter teardown
            if (link != null)
            {
                link.Connected -= OnConnected;
                link.Received -= OnReceived;
                link.Disconnected -= OnDisconnected;
                if (!Host && Ready && Error == null)
                {
                    ToHost(Begin(Msg.Leave));
                    Flush();
                    link.Poll();
                }
                link.Dispose();
            }
            logic?.Dispose();
            logic = null;
            InLevel = false;
        }
    }
}
