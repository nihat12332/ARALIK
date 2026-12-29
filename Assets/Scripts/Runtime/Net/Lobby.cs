using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using UnityEngine;

namespace Aralik
{
    /// <summary>Opening, finding and joining games: Unity Relay for the internet, direct addresses for LAN and VPN, and the way back after a lost connection.</summary>
    public static class Lobby
    {
        public const int BeaconPort = 27871;

        public sealed class Entry
        {
            public string name, address, room;
            public ushort port;
            public int players, limit;
            public bool locked, playing;
            public float seen;
        }

        public static readonly List<Entry> Found = new List<Entry>();
        public static event Action FoundChanged;

        /// <summary>Works from any network, empty while the relay is not ready.</summary>
        public static string NetCode { get; private set; } = "";
        /// <summary>Holds the LAN and VPN addresses of this machine. Works in the same network, over a VPN or with a forwarded port.</summary>
        public static string LocalCode { get; private set; } = "";
        public static string Code => NetCode.Length > 0 ? NetCode : LocalCode;
        /// <summary>State of the relay and of the forwarded port: localisation keys, arguments after '|'.</summary>
        public static string NetStatus { get; private set; } = "";
        public static string PortStatus { get; private set; } = "";
        public static ushort Port { get; private set; }
        public static readonly List<string> Addresses = new List<string>();

        static readonly ConcurrentQueue<(string, string)> heard = new ConcurrentQueue<(string, string)>();
        static readonly ConcurrentQueue<Action> main = new ConcurrentQueue<Action>();
        static readonly List<(UdpClient client, IPAddress target)> beacons = new List<(UdpClient, IPAddress)>();
        static UdpClient listener;
        static float beaconTimer, adapterTimer;
        static string room = "";
        static Upnp mapper;

        // ------------------------------------------------------------------ hosting

        static MultiLink multi;
        static UtpLink relay;
        static bool relayWeb, relayBusy;
        static int relayGeneration;
        static string pendingCode = "";
        static float relaySince, relayAgain = -1f;
        static int relayTries, guests;

        public static bool Host(RunInfo run, string name, string password, bool isPublic, int limit, out string error)
        {
            error = null;
            StopRecovery();
            NetLog.Write("kurucu", $"oda kuruluyor: {(isPublic ? "herkese açık" : "davetle")}, en çok {limit}, parola {(string.IsNullOrEmpty(password) ? "yok" : "var")}");
            UtpLink direct = UtpLink.Host((ushort)Launch.Int("port", UtpLink.DefaultPort), out ushort bound);
            bool wantRelay = Settings.Data.relay && !Launch.Has("norelay");
            if (direct == null && !(wantRelay && Online.Linked))
            {
                error = "net.port.busy";
                NetLog.Write("kurucu", "hiçbir UDP kapısı açılamadı");
                return false;
            }
            var link = new MultiLink();
            if (direct != null)
            {
                link.Add(direct);
            }
            Session session = Session.Open(run, Lag(link));
            session.LobbyName = string.IsNullOrWhiteSpace(name) ? Settings.Data.playerName : name;
            session.Password = password ?? "";
            session.IsPublic = isPublic;
            session.Limit = Mathf.Clamp(limit, 2, Session.MaxPlayers);
            Game.I.Attach(session);         // closes what was open before
            multi = link;
            guests = session.Limit;         // one spare place for somebody who comes back before his old connection has ended
            Port = bound;
            room = Guid.NewGuid().ToString("N").Substring(0, 12);
            RefreshAddresses();
            PortStatus = "net.port.lan|" + bound;
            relayTries = 0;
            relayWeb = false;
            relayAgain = -1f;
            NetStatus = !wantRelay ? "net.relay.off" : Online.Linked ? "net.relay.starting" : "net.relay.unlinked";
            if (wantRelay && Online.Linked)
            {
                OpenRelay();
            }
            if (Settings.Data.routerMapping && direct != null && !Launch.Has("autotest") && !Launch.Has("loopback") && !Launch.Has("uitour"))
            {
                OpenRouter(bound);
            }
            return true;
        }

        static async void OpenRelay()
        {
            if (relayBusy)
            {
                return;
            }
            relayBusy = true;
            MultiLink mine = multi;
            int generation = relayGeneration;
            relayTries++;
            try
            {
                (UtpLink link, string code) = await Online.Host(guests, relayWeb);
                if (mine != multi || mine == null || mine.Disposed)
                {
                    link.Dispose();
                    return;
                }
                mine.Add(link);
                relay = link;
                relaySince = Time.unscaledTime;
                pendingCode = code;
                NetStatus = "net.relay.binding";
            }
            catch (Exception e)
            {
                if (mine == multi && mine != null && !mine.Disposed)
                {
                    var fault = e as NetFault;
                    NetStatus = fault?.Reason ?? "net.relay.service|" + e.GetType().Name;
                    // the room stays open for LAN and VPN, the internet is tried again
                    relayAgain = fault != null && fault.Final ? -1f : Time.unscaledTime + Mathf.Min(60f, 8f * relayTries);
                    NetLog.Write("kurucu", "Relay açılamadı: " + NetStatus);
                }
            }
            finally
            {
                if (generation == relayGeneration)
                {
                    relayBusy = false;
                    Game.I?.ui?.LobbyChanged();
                }
            }
        }

        static void TickRelay()
        {
            if (multi == null || multi.Disposed)
            {
                return;
            }
            if (relay != null && relay.RelayLost || relay != null && !relay.RelayUp && relaySince > 0f && Time.unscaledTime - relaySince > 9f)
            {
                bool never = !relay.RelayLost && relaySince > 0f;
                NetLog.Write("kurucu", never ? "Relay sunucusu yanıt vermiyor" : "Relay yeri kapandı, yenisi alınıyor");
                UtpLink old = relay;
                relay = null;
                NetCode = pendingCode = "";
                Game.I.session?.ShareCodes();
                NetStatus = "net.relay.starting";
                multi.Remove(old, "net.relay.lost");
                relayWeb = never ? !relayWeb : relayWeb;        // networks that block UDP usually let secure web traffic pass
                relayAgain = Time.unscaledTime + (relayTries < 3 ? 0.1f : 10f);
                Game.I?.ui?.LobbyChanged();
            }
            else if (relay != null && relay.RelayUp)
            {
                relaySince = 0f;
                if (pendingCode.Length > 0)
                {
                    NetCode = pendingCode;
                    pendingCode = "";
                    NetStatus = "net.relay.ready";
                    NetLog.Write("kurucu", "Relay bağı doğrulandı; kod kullanılabilir");
                    Game.I.session?.ShareCodes();
                    Game.I.ui?.LobbyChanged();
                    if (relayTries > 1) Game.I.ui?.Toast("toast.relay.new", NetCode);
                }
            }
            if (relayAgain > 0f && Time.unscaledTime > relayAgain && relay == null && !relayBusy)
            {
                relayAgain = -1f;
                OpenRelay();
            }
        }

        static void OpenRouter(ushort bound)
        {
            PortStatus = "net.port.trying|" + bound;
            mapper = new Upnp();
            Upnp current = mapper;
            Task.Run(() => current.Open(bound)).ContinueWith(result => main.Enqueue(() =>
            {
                if (mapper != current)
                {
                    return;
                }
                bool good = result.Status == TaskStatus.RanToCompletion && result.Result;
                PortStatus = (good ? "net.port.open|" : "net.port.closed|") + bound;
                NetLog.Write("kurucu", good ? "UPnP kapıyı açtı" : "UPnP kapıyı açamadı");
                if (good && IPAddress.TryParse(current.External, out IPAddress outside) && !Public(outside))
                {
                    // the provider shares one address between many homes, an open port in the own router does not help
                    PortStatus = "net.port.shared|" + outside;
                    NetLog.Write("kurucu", $"modemin dış adresi {outside} internete açık değil (CGNAT ya da çift modem)");
                }
                else if (good && IPAddress.TryParse(current.External, out outside))
                {
                    publicAddress = outside;
                    RefreshAddresses();
                }
                Game.I?.ui?.LobbyChanged();
            }));
        }

        static IPAddress publicAddress;

        static bool Public(IPAddress address)
        {
            byte[] b = address.GetAddressBytes();
            return b.Length == 4 && b[0] != 0 && b[0] != 10 && b[0] != 127 && !(b[0] == 172 && b[1] >= 16 && b[1] < 32)
                && !(b[0] == 192 && b[1] == 168) && !(b[0] == 100 && b[1] >= 64 && b[1] < 128) && !(b[0] == 169 && b[1] == 254);
        }

        /// <summary>Adapters come and go while a room is open, a VPN for example.</summary>
        static void RefreshAddresses()
        {
            if (Port == 0)
            {
                return;
            }
            var list = new List<IPAddress>();
            var shown = new List<string>();
            List<Adapters.Entry> interfaces = Adapters.All();
            void AddAddress(Adapters.Entry entry)
            {
                if (entry != null && list.Count < 3 && !list.Contains(entry.address)) list.Add(entry.address);
            }
            // Keep a route for the physical LAN even with several VPNs installed.
            AddAddress(interfaces.Find(e => e.kind == Adapters.Kind.Lan));
            AddAddress(interfaces.Find(e => e.kind == Adapters.Kind.Vpn));
            foreach (Adapters.Entry entry in interfaces)
            {
                AddAddress(entry);
                shown.Add($"{entry.name}: {entry.address}:{Port}");
            }
            if (publicAddress != null)
            {
                list.Remove(publicAddress);
                list.Insert(0, publicAddress);
                if (list.Count > 3)
                {
                    list.RemoveAt(3);
                }
            }
            string code = Encode(list, Port);
            if (code == LocalCode && shown.Count == Addresses.Count && shown.TrueForAll(Addresses.Contains)) return;
            LocalCode = code;
            Addresses.Clear();
            Addresses.AddRange(shown);
            NetLog.Write("kurucu", "ulaşılabilir adresler: " + string.Join(" | ", shown));
            Beacons(interfaces);
            Game.I?.session?.ShareCodes();
            Game.I?.ui?.LobbyChanged();
        }

        static ILink Lag(ILink link)
        {
            float delay = Launch.Float("netlag", 0f) * 0.001f;
            float loss = Launch.Float("netloss", 0f) * 0.01f;
            return delay > 0f || loss > 0f || Launch.Has("netcut") ? new LagLink(link, delay, delay * 0.35f, loss) : link;
        }

        // ------------------------------------------------------------------ joining

        static JoinLink joining;
        static string lastTarget = "", lastPassword = "";
        static readonly List<string> otherWays = new List<string>();

        public static string Status => joining != null ? joining.Status : "net.connecting";

        /// <summary>Accepts an internet code, a local code, an address or a host name, each with or without a port.</summary>
        public static bool Join(string target, string password, out string error)
        {
            StopRecovery();
            otherWays.Clear();
            return Open(target, password, out error);
        }

        static bool Open(string target, string password, out string error)
        {
            error = null;
            target = (target ?? "").Trim();
            var ways = new List<JoinLink.Way>();
            if (!Ways(target, ways, out error))
            {
                NetLog.Write("katılım", "hedef anlaşılamadı: " + error);
                return false;
            }
            var ignored = "";
            foreach (string other in otherWays)
            {
                if (other != target)
                {
                    Ways(other, ways, out ignored);
                }
            }
            lastTarget = target;
            lastPassword = password ?? "";
            var link = new JoinLink(ways);
            Game.I.Attach(Session.Join(Lag(link), lastPassword));
            joining = link;
            return true;
        }

        static bool Ways(string target, List<JoinLink.Way> ways, out string error)
        {
            error = null;
            string clean = Regex.Replace(target, "[\\s-]", "").ToUpperInvariant();
            bool plain = target.Length > 0 && target.IndexOf('.') < 0 && target.IndexOf(':') < 0;
            if (plain && Regex.IsMatch(clean, "^[0-9A-Z]{6,8}$") && clean != "LOCALHOST")
            {
                if (!Online.Linked)
                {
                    error = "net.relay.unlinked";
                    return false;
                }
                ways.Add(new JoinLink.Way { status = "net.step.relay", open = () => Online.Join(clean, false) });
                ways.Add(new JoinLink.Way { status = "net.step.web", open = () => Online.Join(clean, true) });
                return true;
            }
            if (plain && Decode(target, out List<IPEndPoint> points))
            {
                ways.Add(new JoinLink.Way { status = "net.step.direct", open = () => Task.FromResult<ILink>(new RaceLink(points)) });
                return true;
            }
            string address = target;
            ushort port = UtpLink.DefaultPort;
            int colon = target.LastIndexOf(':');
            if (colon > 0)
            {
                if (!ushort.TryParse(target.Substring(colon + 1), out port) || port == 0)
                {
                    error = "net.address";
                    return false;
                }
                address = target.Substring(0, colon);
            }
            if (!Regex.IsMatch(address, "^[A-Za-z0-9.-]+$") || (plain && !address.Equals("localhost", StringComparison.OrdinalIgnoreCase) && clean.Length >= 10))
            {
                error = target.Length == 0 ? "net.address.empty" : "net.address";
                return false;
            }
            ways.Add(new JoinLink.Way { status = "net.step.direct", open = () => Direct(address, port) });
            return true;
        }

        static async Task<ILink> Direct(string address, ushort port)
        {
            var points = new List<IPEndPoint>();
            if (IPAddress.TryParse(address, out IPAddress literal))
            {
                points.Add(new IPEndPoint(literal, port));
            }
            else
            {
                IPAddress[] all;
                try
                {
                    all = await Task.Run(() => Dns.GetHostAddresses(address));
                }
                catch (Exception e)
                {
                    throw new NetFault("net.dns|" + address, true, e.Message);
                }
                foreach (IPAddress ip in all)
                {
                    if (ip.AddressFamily == AddressFamily.InterNetwork && points.Count < 4)
                    {
                        points.Add(new IPEndPoint(ip, port));
                    }
                }
                if (points.Count == 0)
                {
                    throw new NetFault("net.dns|" + address, true);
                }
            }
            return new RaceLink(points);
        }

        // ------------------------------------------------------------------ coming back

        /// <summary>The host tells how else he can be reached. Used when the first way does not work any more.</summary>
        public static void Learn(string net, string local)
        {
            otherWays.Clear();
            if (net.Length > 0)
            {
                otherWays.Add(net);
            }
            if (local.Length > 0)
            {
                otherWays.Add(local);
            }
        }

        public const int RecoveryLimit = 8;
        public static bool Recovering { get; private set; }
        public static int RecoveryTry { get; private set; }
        public static string RecoveryReason { get; private set; } = "";
        static float recoveryAt;

        /// <summary>The room this player was in last. Survives a restart of the game, the password does not.</summary>
        public static string LastRoom => lastTarget.Length > 0 ? lastTarget : Settings.Data.lastRoom;

        public static bool CanRecover(string reason) => !Is(reason, "net.closed", "net.kicked", "net.left", "net.version", "net.password", "net.full",
            "net.address", "net.relay.unlinked", "net.relay.disabled");

        static bool Is(string reason, params string[] keys)
        {
            string key = (reason ?? "").Split('|')[0];
            return Array.IndexOf(keys, key) >= 0;
        }

        public static void BeginRecovery(string reason)
        {
            Recovering = true;
            RecoveryTry = 0;
            RecoveryReason = reason;
            recoveryAt = Time.unscaledTime + 1f;
            NetLog.Write("dönüş", "bağlantı kesildi, yeniden denenecek: " + reason);
        }

        /// <summary>True when another attempt follows.</summary>
        public static bool RecoveryFailed(string reason)
        {
            NetLog.Write("dönüş", $"deneme {RecoveryTry} sonuçsuz: {reason}");
            // a code that is not found may only mean that the host is still getting a new place
            if (RecoveryTry >= RecoveryLimit || !CanRecover(reason))
            {
                Recovering = false;
                return false;
            }
            RecoveryReason = reason;
            recoveryAt = Time.unscaledTime + Mathf.Min(8f, 1.5f * RecoveryTry);
            return true;
        }

        public static void Recovered()
        {
            if (Recovering)
            {
                NetLog.Write("dönüş", $"yeniden bağlandı, deneme {RecoveryTry}");
            }
            Recovering = false;
            Settings.Data.lastRoom = lastTarget;
            Settings.Save();
        }

        public static void StopRecovery() => Recovering = false;

        public static bool Rejoin(out string error)
        {
            string target = LastRoom;
            StopRecovery();
            return Open(target, lastTarget == target ? lastPassword : "", out error);
        }

        static void TickRecovery()
        {
            if (!Recovering || Game.I.session != null || Time.unscaledTime < recoveryAt)
            {
                return;
            }
            RecoveryTry++;
            NetLog.Write("dönüş", $"deneme {RecoveryTry} / {RecoveryLimit}");
            if (!Open(lastTarget, lastPassword, out string error))
            {
                Game.I.RecoveryEnded(error);
            }
        }

        /// <summary>Called whenever a session ends, whoever has started it.</summary>
        public static void Close()
        {
            foreach ((UdpClient client, _) in beacons)
            {
                client.Close();
            }
            beacons.Clear();
            if (mapper != null)
            {
                Upnp old = mapper;
                mapper = null;
                Task.Run(() => old.Close());
            }
            relayGeneration++;
            relayBusy = false;
            pendingCode = "";
            multi = null;
            relay = null;
            relayAgain = -1f;
            joining = null;
            publicAddress = null;
            Port = 0;
            NetCode = LocalCode = NetStatus = PortStatus = "";
            Addresses.Clear();
        }

        // ------------------------------------------------------------------ codes for direct connections

        const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
        static readonly byte[] veil = { 0x5A, 0x3C, 0x96, 0xC3, 0x71, 0x2E, 0xD4, 0x8B, 0x1F, 0x67, 0xA9, 0x42, 0xE5, 0x38, 0xBC, 0x0D };

        /// <summary>Up to three addresses, the port and a check byte in letters that cannot be confused.</summary>
        public static string Encode(List<IPAddress> addresses, ushort port)
        {
            int count = Mathf.Min(3, addresses.Count);
            if (count == 0 || port == 0)
            {
                return "";
            }
            var data = new List<byte> { (byte)(0xA0 | count) };
            for (int i = 0; i < count; i++)
            {
                data.AddRange(addresses[i].GetAddressBytes());
            }
            data.Add((byte)(port >> 8));
            data.Add((byte)port);
            data.Add(Check(data, data.Count));
            var text = new StringBuilder();
            int bits = 0, held = 0;
            for (int i = 0; i < data.Count; i++)
            {
                held = (held << 8) | (data[i] ^ veil[i]);
                bits += 8;
                while (bits >= 5)
                {
                    bits -= 5;
                    text.Append(Alphabet[(held >> bits) & 31]);
                }
                held &= (1 << bits) - 1;
            }
            if (bits > 0)
            {
                text.Append(Alphabet[(held << (5 - bits)) & 31]);
            }
            for (int i = text.Length - 1; i > 0; i--)
            {
                if (i % 5 == 0)
                {
                    text.Insert(i, '-');
                }
            }
            return text.ToString();
        }

        static byte Check(List<byte> data, int count)
        {
            int sum = 0x3D;
            for (int i = 0; i < count; i++)
            {
                sum = (sum * 31 + data[i]) & 0xFF;
            }
            return (byte)sum;
        }

        public static bool Decode(string code, out List<IPEndPoint> points)
        {
            points = new List<IPEndPoint>();
            string clean = Regex.Replace(code, "[\\s-]", "").ToUpperInvariant();
            int count = clean.Length == 13 ? 1 : clean.Length == 20 ? 2 : clean.Length == 26 ? 3 : 0;
            if (count == 0)
            {
                return false;
            }
            var data = new List<byte>();
            int bits = 0, held = 0;
            foreach (char c in clean)
            {
                int digit = Alphabet.IndexOf(c);
                if (digit < 0)
                {
                    return false;
                }
                held = (held << 5) | digit;
                bits += 5;
                if (bits >= 8)
                {
                    bits -= 8;
                    if (data.Count < 4 + count * 4)
                    {
                        data.Add((byte)((held >> bits) ^ veil[data.Count]));
                    }
                    held &= (1 << bits) - 1;
                }
            }
            int size = 4 + count * 4;
            if (data.Count < size || data[0] != (0xA0 | count) || data[size - 1] != Check(data, size - 1))
            {
                return false;
            }
            int port = (data[size - 3] << 8) | data[size - 2];
            for (int i = 0; i < count; i++)
            {
                points.Add(new IPEndPoint(new IPAddress(new[] { data[1 + i * 4], data[2 + i * 4], data[3 + i * 4], data[4 + i * 4] }), port));
            }
            return port > 0;
        }

        // ------------------------------------------------------------------ rooms in the same network

        public static void Search()
        {
            Found.Clear();
            if (listener != null)
            {
                return;
            }
            try
            {
                listener = new UdpClient { ExclusiveAddressUse = false };
                listener.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                listener.Client.Bind(new IPEndPoint(IPAddress.Any, BeaconPort));
                Receive();
            }
            catch (SocketException e)
            {
                NetLog.Write("arama", "yerel oda araması açılamadı: " + e.Message);
                listener = null;
            }
        }

        public static void StopSearch()
        {
            listener?.Close();
            listener = null;
        }

        static async void Receive()
        {
            UdpClient mine = listener;
            while (mine != null && mine == listener)
            {
                try
                {
                    UdpReceiveResult result = await mine.ReceiveAsync();
                    heard.Enqueue((result.RemoteEndPoint.Address.ToString(), Encoding.UTF8.GetString(result.Buffer)));
                }
                catch (Exception)
                {
                    return;     // closed
                }
            }
        }

        public static void Tick()
        {
            while (main.TryDequeue(out Action action))
            {
                action();
            }
            TickRelay();
            TickRecovery();
            Session session = Game.I.session;
            if (session != null && session.Host && session.Online)
            {
                adapterTimer -= Time.unscaledDeltaTime;
                if (adapterTimer <= 0f)
                {
                    adapterTimer = 8f;
                    RefreshAddresses();
                }
                beaconTimer -= Time.unscaledDeltaTime;
                if (beaconTimer <= 0f && session.IsPublic && !Launch.Has("loopback"))
                {
                    beaconTimer = 1f;
                    Shout(session);
                }
            }
            bool changed = false;
            while (heard.TryDequeue(out (string address, string text) item))
            {
                string[] parts = item.text.Split('|');
                if (parts.Length < 9 || parts[0] != "NORETURN" || parts[1] != Session.Version.ToString())
                {
                    continue;
                }
                ushort.TryParse(parts[2], out ushort port);
                // the same room is heard once per network, the first address that arrives is kept
                Entry entry = Found.Find(e => e.room == parts[8]);
                if (entry == null)
                {
                    entry = new Entry { address = item.address, port = port, room = parts[8] };
                    Found.Add(entry);
                }
                entry.seen = Time.unscaledTime;
                int.TryParse(parts[3], out entry.players);
                int.TryParse(parts[4], out entry.limit);
                entry.locked = parts[5] == "1";
                entry.playing = parts[6] == "1";
                entry.name = parts[7];
                changed = true;
            }
            changed |= Found.RemoveAll(e => Time.unscaledTime - e.seen > 4f) > 0;
            if (changed)
            {
                FoundChanged?.Invoke();
            }
        }

        /// <summary>One socket per adapter. A single one would only be heard in the network with the default route, never in a VPN.</summary>
        static void Beacons(List<Adapters.Entry> interfaces)
        {
            foreach ((UdpClient client, _) in beacons)
            {
                client.Close();
            }
            beacons.Clear();
            if (Launch.Has("loopback"))
            {
                return;
            }
            foreach (Adapters.Entry entry in interfaces)
            {
                try
                {
                    beacons.Add((new UdpClient(new IPEndPoint(entry.address, 0)) { EnableBroadcast = true }, Adapters.Broadcast(entry)));
                }
                catch (SocketException e)
                {
                    NetLog.Write("arama", $"{entry.name} duyuru açılamadı: {e.Message}");
                }
            }
        }

        static void Shout(Session session)
        {
            string name = session.LobbyName.Replace('|', ' ');
            byte[] data = Encoding.UTF8.GetBytes($"NORETURN|{Session.Version}|{Port}|{session.ConnectedCount}|{session.Limit}|"
                + $"{(session.Password.Length > 0 ? 1 : 0)}|{(session.InLevel ? 1 : 0)}|{name}|{room}");
            foreach ((UdpClient client, IPAddress target) in beacons)
            {
                try
                {
                    client.Send(data, data.Length, new IPEndPoint(target, BeaconPort));
                }
                catch (Exception)
                {
                    // the adapter has gone, the next look at the adapters drops it
                }
            }
        }
    }

    /// <summary>Asks the router to forward the game port (UPnP IGD). Everything here runs on a worker thread.</summary>
    public sealed class Upnp
    {
        string control, service;
        ushort port;
        public string External { get; private set; } = "";

        public bool Open(ushort port)
        {
            this.port = port;
            try
            {
                string location = Discover();
                if (location == null || !Describe(location))
                {
                    return false;
                }
                External = Tag(Call("GetExternalIPAddress", ""), "NewExternalIPAddress");
                string answer = Call("AddPortMapping",
                    $"<NewRemoteHost></NewRemoteHost><NewExternalPort>{port}</NewExternalPort><NewProtocol>UDP</NewProtocol>"
                    + $"<NewInternalPort>{port}</NewInternalPort><NewInternalClient>{Adapters.Primary()}</NewInternalClient>"
                    + "<NewEnabled>1</NewEnabled><NewPortMappingDescription>NO RETURN</NewPortMappingDescription><NewLeaseDuration>14400</NewLeaseDuration>");
                return answer.Contains("AddPortMappingResponse");
            }
            catch (Exception)
            {
                return false;
            }
        }

        public void Close()
        {
            if (control == null)
            {
                return;
            }
            try
            {
                Call("DeletePortMapping", $"<NewRemoteHost></NewRemoteHost><NewExternalPort>{port}</NewExternalPort><NewProtocol>UDP</NewProtocol>");
            }
            catch (Exception)
            {
                // the lease ends on its own
            }
        }

        static string Discover()
        {
            using var client = new UdpClient(AddressFamily.InterNetwork);
            client.Client.ReceiveTimeout = 2500;
            foreach (string target in new[] { "urn:schemas-upnp-org:service:WANIPConnection:1", "urn:schemas-upnp-org:device:InternetGatewayDevice:1" })
            {
                byte[] question = Encoding.ASCII.GetBytes("M-SEARCH * HTTP/1.1\r\nHOST: 239.255.255.250:1900\r\nMAN: \"ssdp:discover\"\r\nMX: 2\r\nST: " + target + "\r\n\r\n");
                client.Send(question, question.Length, new IPEndPoint(IPAddress.Parse("239.255.255.250"), 1900));
            }
            var from = new IPEndPoint(IPAddress.Any, 0);
            for (int i = 0; i < 12; i++)
            {
                string answer;
                try
                {
                    answer = Encoding.ASCII.GetString(client.Receive(ref from));
                }
                catch (SocketException)
                {
                    return null;
                }
                Match match = Regex.Match(answer, "LOCATION:\\s*(\\S+)", RegexOptions.IgnoreCase);
                if (match.Success && (answer.Contains("WANIPConnection") || answer.Contains("InternetGatewayDevice")))
                {
                    return match.Groups[1].Value;
                }
            }
            return null;
        }

        bool Describe(string location)
        {
            using var web = new WebClient();
            string xml = web.DownloadString(location);
            foreach (Match match in Regex.Matches(xml, "<service>(.*?)</service>", RegexOptions.Singleline))
            {
                string block = match.Groups[1].Value;
                string type = Tag(block, "serviceType");
                if (!type.Contains("WANIPConnection") && !type.Contains("WANPPPConnection"))
                {
                    continue;
                }
                service = type;
                control = new Uri(new Uri(location), Tag(block, "controlURL")).ToString();
                return true;
            }
            return false;
        }

        string Call(string action, string arguments)
        {
            string body = "<?xml version=\"1.0\"?><s:Envelope xmlns:s=\"http://schemas.xmlsoap.org/soap/envelope/\" s:encodingStyle=\"http://schemas.xmlsoap.org/soap/encoding/\"><s:Body>"
                + $"<u:{action} xmlns:u=\"{service}\">{arguments}</u:{action}></s:Body></s:Envelope>";
            var request = (HttpWebRequest)WebRequest.Create(control);
            request.Method = "POST";
            request.Timeout = 4000;
            request.ContentType = "text/xml; charset=\"utf-8\"";
            request.Headers.Add("SOAPACTION", $"\"{service}#{action}\"");
            byte[] data = Encoding.UTF8.GetBytes(body);
            using (Stream stream = request.GetRequestStream())
            {
                stream.Write(data, 0, data.Length);
            }
            using WebResponse response = request.GetResponse();
            using var reader = new StreamReader(response.GetResponseStream());
            return reader.ReadToEnd();
        }

        static string Tag(string xml, string name)
        {
            Match match = Regex.Match(xml, $"<{name}>(.*?)</{name}>", RegexOptions.Singleline);
            return match.Success ? match.Groups[1].Value.Trim() : "";
        }
    }
}
