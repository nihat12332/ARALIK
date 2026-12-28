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
    /// <summary>Opening, finding and joining games: LAN beacon, invitation codes and automatic port forwarding.</summary>
    public static class Lobby
    {
        public const int BeaconPort = 27871;

        public sealed class Entry
        {
            public string name, address;
            public ushort port;
            public int players, limit;
            public bool locked, playing;
            public float seen;
        }

        public static readonly List<Entry> Found = new List<Entry>();
        public static event Action FoundChanged;
        public static string PublicAddress = "";
        public static string PortStatus = "";       // localisation key: net.port.*
        public static string Code { get; private set; } = "";
        public static ushort Port { get; private set; }

        static UdpClient beacon, listener;
        static float beaconTimer;
        static readonly ConcurrentQueue<(string, string)> heard = new ConcurrentQueue<(string, string)>();
        static readonly ConcurrentQueue<Action> main = new ConcurrentQueue<Action>();
        static Upnp mapper;

        // ------------------------------------------------------------------ hosting

        public static bool Host(RunInfo run, string name, string password, bool isPublic, int limit, out string error)
        {
            error = null;
            UtpLink link = UtpLink.Host((ushort)Launch.Int("port", UtpLink.DefaultPort), out ushort bound);
            if (link == null)
            {
                error = "net.port.busy";
                return false;
            }
            Session session = Session.Open(run, Lag(link));
            session.LobbyName = string.IsNullOrWhiteSpace(name) ? Settings.Data.playerName : name;
            session.Password = password ?? "";
            session.IsPublic = isPublic;
            session.Limit = Mathf.Clamp(limit, 2, Session.MaxPlayers);
            Port = bound;
            Game.I.Attach(session);
            Code = Encode(UtpLink.LocalAddress(), bound);
            PublicAddress = "";
            PortStatus = "net.port.lan";
            if (Settings.Data.routerMapping && !Launch.Has("autotest") && !Launch.Has("loopback") && !Launch.Has("uitour"))
            {
                PortStatus = "net.port.trying";
                mapper = new Upnp();
                ushort wanted = bound;
                Upnp current = mapper;
                Task.Run(() => current.Open(wanted)).ContinueWith(result => main.Enqueue(() =>
                {
                    if (mapper != current)
                    {
                        return;
                    }
                    PublicAddress = current.External;
                    bool good = result.Status == TaskStatus.RanToCompletion && result.Result;
                    PortStatus = good ? "net.port.open" : "net.port.closed";
                    if (good && !string.IsNullOrEmpty(PublicAddress))
                    {
                        Code = Encode(PublicAddress, wanted);
                    }
                    Game.I?.ui?.LobbyChanged();
                }));
            }
            return true;
        }

        static ILink Lag(ILink link)
        {
            float delay = Launch.Float("netlag", 0f) * 0.001f;
            float loss = Launch.Float("netloss", 0f) * 0.01f;
            return delay > 0f || loss > 0f ? new LagLink(link, delay, delay * 0.35f, loss) : link;
        }

        /// <summary>Accepts an address, address:port or an invitation code.</summary>
        public static bool Join(string target, string password, out string error)
        {
            error = null;
            target = (target ?? "").Trim();
            string address = target;
            ushort port = UtpLink.DefaultPort;
            if (Decode(target, out string decoded, out ushort decodedPort))
            {
                address = decoded;
                port = decodedPort;
            }
            else
            {
                int colon = target.LastIndexOf(':');
                if (colon > 0 && ushort.TryParse(target.Substring(colon + 1), out ushort given))
                {
                    address = target.Substring(0, colon);
                    port = given;
                }
            }
            if (address.Length == 0)
            {
                error = "net.address";
                return false;
            }
            UtpLink link = UtpLink.Join(address, port);
            if (link == null)
            {
                error = "net.address";
                return false;
            }
            Game.I.Attach(Session.Join(Lag(link), password));
            return true;
        }

        public static void Close()
        {
            beacon?.Close();
            beacon = null;
            if (mapper != null)
            {
                Upnp old = mapper;
                mapper = null;
                Task.Run(() => old.Close());
            }
            Code = "";
            PortStatus = "";
        }

        // ------------------------------------------------------------------ invitation codes

        const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

        public static string Encode(string address, ushort port)
        {
            if (!IPAddress.TryParse(address, out IPAddress ip) || ip.AddressFamily != AddressFamily.InterNetwork)
            {
                return "";
            }
            byte[] b = ip.GetAddressBytes();
            ulong value = ((ulong)b[0] << 40) | ((ulong)b[1] << 32) | ((ulong)b[2] << 24) | ((ulong)b[3] << 16) | port;
            value ^= 0x5A3C96C35A3CUL;
            var text = new StringBuilder();
            for (int i = 0; i < 10; i++)
            {
                text.Insert(0, Alphabet[(int)(value & 31)]);
                value >>= 5;
            }
            return text.Insert(5, '-').ToString();
        }

        public static bool Decode(string code, out string address, out ushort port)
        {
            address = "";
            port = 0;
            string clean = code.Replace("-", "").Replace(" ", "").ToUpperInvariant();
            if (clean.Length != 10)
            {
                return false;
            }
            ulong value = 0;
            foreach (char c in clean)
            {
                int digit = Alphabet.IndexOf(c);
                if (digit < 0)
                {
                    return false;
                }
                value = (value << 5) | (uint)digit;
            }
            value ^= 0x5A3C96C35A3CUL;
            address = $"{(value >> 40) & 255}.{(value >> 32) & 255}.{(value >> 24) & 255}.{(value >> 16) & 255}";
            port = (ushort)(value & 0xFFFF);
            return port > 0;
        }

        // ------------------------------------------------------------------ local network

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
                Debug.LogWarning("LAN search: " + e.Message);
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
            Session session = Game.I.session;
            if (session != null && session.Host && session.Online && session.IsPublic && !Launch.Has("loopback"))
            {
                beaconTimer -= Time.unscaledDeltaTime;
                if (beaconTimer <= 0f)
                {
                    beaconTimer = 1f;
                    Shout(session);
                }
            }
            bool changed = false;
            while (heard.TryDequeue(out (string address, string text) item))
            {
                string[] parts = item.text.Split('|');
                if (parts.Length < 8 || parts[0] != "ARALIK" || parts[1] != Session.Version.ToString())
                {
                    continue;
                }
                ushort.TryParse(parts[2], out ushort port);
                Entry entry = Found.Find(e => e.address == item.address && e.port == port);
                if (entry == null)
                {
                    entry = new Entry { address = item.address, port = port };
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

        static void Shout(Session session)
        {
            try
            {
                beacon ??= new UdpClient { EnableBroadcast = true };
                string name = session.LobbyName.Replace('|', ' ');
                byte[] data = Encoding.UTF8.GetBytes($"ARALIK|{Session.Version}|{Port}|{session.ConnectedCount}|{session.Limit}|"
                    + $"{(session.Password.Length > 0 ? 1 : 0)}|{(session.InLevel ? 1 : 0)}|{name}");
                beacon.Send(data, data.Length, new IPEndPoint(IPAddress.Broadcast, BeaconPort));
                beacon.Send(data, data.Length, new IPEndPoint(IPAddress.Loopback, BeaconPort));
            }
            catch (SocketException)
            {
                // no network, the direct address may still work later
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
                    + $"<NewInternalPort>{port}</NewInternalPort><NewInternalClient>{UtpLink.LocalAddress()}</NewInternalClient>"
                    + "<NewEnabled>1</NewEnabled><NewPortMappingDescription>ARALIK</NewPortMappingDescription><NewLeaseDuration>14400</NewLeaseDuration>");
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
