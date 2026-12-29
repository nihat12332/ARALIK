using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Networking.Transport;
using Unity.Networking.Transport.Error;
using Unity.Networking.Transport.Relay;
using Unity.Networking.Transport.Utilities;
using UnityEngine;

namespace Aralik
{
    /// <summary>Moves packets between peers. The host is peer 0 for clients, clients are numbered from 1 on the host.</summary>
    public interface ILink : IDisposable
    {
        event Action<int> Connected;
        event Action<int, string> Disconnected;
        event Action<int, byte[], int> Received;
        void Poll();
        void Send(int peer, byte[] data, int length, bool reliable);
        void Kick(int peer);
        string Address { get; }
        bool Failed { get; }
    }

    /// <summary>Unity Transport: direct connections over UDP (LAN, VPN, address) or through Unity Relay.</summary>
    public sealed class UtpLink : ILink
    {
        public const ushort DefaultPort = 27870;

        public event Action<int> Connected;
        public event Action<int, string> Disconnected;
        public event Action<int, byte[], int> Received;

        NetworkDriver driver;
        NetworkPipeline reliable, unreliable;
        readonly bool server;
        readonly Dictionary<int, NetworkConnection> peers = new Dictionary<int, NetworkConnection>();
        readonly Dictionary<int, Queue<byte[]>> waiting = new Dictionary<int, Queue<byte[]>>();
        const int ReliableBacklogLimit = 512 * 1024;
        readonly Dictionary<int, int> queuedBytes = new Dictionary<int, int>();
        readonly HashSet<int> congested = new HashSet<int>();
        readonly List<int> dead = new List<int>();
        readonly Dictionary<int, string> why = new Dictionary<int, string>();
        readonly List<int> polled = new List<int>();
        bool polling;

        // A disconnection can close the session from inside a callback. Do not drive the transport recursively.
        void PumpOnce()
        {
            if (polling) return;
            polling = true;
            try { PollOnce(); }
            finally { polling = false; }
        }
        int nextPeer = 1;
        byte[] buffer = new byte[1024];

        public string Address { get; private set; } = "";
        public bool Failed { get; private set; }

        public bool Relay { get; }
        /// <summary>The relay server has answered this machine.</summary>
        public bool RelayUp => Relay && driver.IsCreated && driver.GetRelayConnectionStatus() == RelayConnectionStatus.Established;
        /// <summary>The place on the relay server is gone, for example after a longer outage. A new one is needed.</summary>
        public bool RelayLost => Relay && driver.IsCreated && driver.GetRelayConnectionStatus() == RelayConnectionStatus.AllocationInvalid;

        UtpLink(bool server, RelayServerData? relay = null, bool web = false)
        {
            this.server = server;
            Relay = relay.HasValue;
            var settings = new NetworkSettings();
            settings.WithNetworkConfigParameters(connectTimeoutMS: 1000, maxConnectAttempts: 12, disconnectTimeoutMS: SilenceLimit, heartbeatTimeoutMS: 500);
            settings.WithReliableStageParameters(windowSize: 64);
            settings.WithFragmentationStageParameters(payloadCapacity: 96 * 1024);
            if (relay.HasValue)
            {
                RelayServerData data = relay.Value;
                settings.WithRelayParameters(ref data, relayConnectionTimeMS: 2500);
            }
            driver = web ? NetworkDriver.Create(new WebSocketNetworkInterface(), settings) : NetworkDriver.Create(settings);
            reliable = driver.CreatePipeline(typeof(FragmentationPipelineStage), typeof(ReliableSequencedPipelineStage));
            unreliable = driver.CreatePipeline(typeof(FragmentationPipelineStage), typeof(UnreliableSequencedPipelineStage));
        }

        /// <summary>A slow disk or a short outage must not end the game, so the other side may be quiet this long (ms).</summary>
        public const int SilenceLimit = 30000;

        public static UtpLink Host(ushort port, out ushort bound)
        {
            var link = new UtpLink(true);
            for (ushort offset = 0; offset < 12; offset++)
            {
                bound = (ushort)(port + offset);
                NetworkEndpoint local = Launch.Has("loopback") ? NetworkEndpoint.LoopbackIpv4 : NetworkEndpoint.AnyIpv4;
                if (link.driver.Bind(local.WithPort(bound)) == 0 && link.driver.Listen() == 0)
                {
                    link.Address = "*:" + bound;
                    NetLog.Write("kurucu", $"UDP {bound} dinleniyor");
                    return link;
                }
                NetLog.Write("kurucu", $"UDP {bound} dolu, sonraki deneniyor");
            }
            link.Dispose();
            bound = 0;
            return null;
        }

        public static UtpLink HostRelay(RelayServerData data, bool web)
        {
            var link = new UtpLink(true, data, web) { Address = "relay" };
            if (link.driver.Bind(NetworkEndpoint.AnyIpv4) == 0 && link.driver.Listen() == 0)
            {
                return link;
            }
            link.Dispose();
            return null;
        }

        public static UtpLink JoinRelay(RelayServerData data, bool web)
        {
            var link = new UtpLink(false, data, web) { Address = web ? "relay-wss" : "relay-dtls" };
            if (link.driver.Bind(NetworkEndpoint.AnyIpv4) != 0)
            {
                link.Dispose();
                throw new NetFault("net.bind.client", false);
            }
            NetworkConnection peer = link.driver.Connect();
            if (!peer.IsCreated)
            {
                link.Dispose();
                throw new NetFault("net.relay.unreachable", false);
            }
            link.peers[0] = peer;
            return link;
        }

        public static UtpLink Join(IPEndPoint target)
        {
            if (!NetworkEndpoint.TryParse(target.Address.ToString(), (ushort)target.Port, out NetworkEndpoint endpoint))
            {
                return null;
            }
            var link = new UtpLink(false) { Address = target.ToString() };
            link.peers[0] = link.driver.Connect(endpoint);
            return link;
        }

        string Why(DisconnectReason reason)
        {
            if (RelayLost)
            {
                return "net.relay.lost";
            }
            switch (reason)
            {
                case DisconnectReason.Timeout: return "net.silent|" + SilenceLimit / 1000;
                case DisconnectReason.MaxConnectionAttempts: return Relay ? "net.relay.unreachable" : "net.unreachable|" + Address;
                case DisconnectReason.ClosedByRemote: return "net.closed";
                case DisconnectReason.AuthenticationFailure:
                case DisconnectReason.ProtocolError: return "net.secure";
                default: return "net.lost";
            }
        }

        public void Poll() => PumpOnce();

        void PollOnce()
        {
            if (!driver.IsCreated)
            {
                return;
            }
            driver.ScheduleUpdate().Complete();
            if (server)
            {
                NetworkConnection incoming;
                while ((incoming = driver.Accept()) != default)
                {
                    int id = nextPeer++;
                    peers[id] = incoming;
                    NetLog.Write("kurucu", $"yeni bağlantı #{id} {(Relay ? "relay" : driver.GetRemoteEndpoint(incoming).ToString())}");
                    Connected?.Invoke(id);
                }
            }
            dead.Clear();
            polled.Clear();
            foreach (int peer in peers.Keys) polled.Add(peer);
            foreach (int id in polled)
            {
                if (!peers.TryGetValue(id, out NetworkConnection connection)) continue;
                if (congested.Remove(id))
                {
                    driver.Disconnect(connection);
                    why[id] = "net.backlog";
                    dead.Add(id);
                    continue;
                }
                NetworkEvent.Type type;
                while ((type = driver.PopEventForConnection(connection, out DataStreamReader reader)) != NetworkEvent.Type.Empty)
                {
                    if (type == NetworkEvent.Type.Connect)
                    {
                        Connected?.Invoke(id);
                    }
                    else if (type == NetworkEvent.Type.Data)
                    {
                        int count = reader.Length;
                        if (buffer.Length < count)
                        {
                            buffer = new byte[count * 2];
                        }
                        reader.ReadBytes(new Span<byte>(buffer, 0, count));
                        Received?.Invoke(id, buffer, count);
                    }
                    else if (type == NetworkEvent.Type.Disconnect)
                    {
                        why[id] = Why(reader.IsCreated && reader.Length > 0 ? (DisconnectReason)reader.ReadByte() : DisconnectReason.Default);
                        dead.Add(id);
                        break;
                    }
                    if (!peers.ContainsKey(id) || !driver.IsCreated)
                    {
                        break;
                    }
                }
                if (!driver.IsCreated)
                {
                    return;
                }
                Flush(id);
            }
            foreach (int id in dead)
            {
                if (peers.Remove(id))
                {
                    waiting.Remove(id);
                    queuedBytes.Remove(id);
                    Failed |= !server;
                    string reason = why.TryGetValue(id, out string cause) ? cause : "net.lost";
                    why.Remove(id);
                    Disconnected?.Invoke(id, reason);
                    if (!driver.IsCreated) return;
                }
            }
        }

        void Flush(int peer)
        {
            if (!waiting.TryGetValue(peer, out Queue<byte[]> queue))
            {
                return;
            }
            while (queue.Count > 0 && Push(peer, queue.Peek(), queue.Peek().Length, true))
            {
                queuedBytes[peer] -= queue.Dequeue().Length;
            }
        }

        bool Push(int peer, byte[] data, int length, bool isReliable)
        {
            if (!peers.TryGetValue(peer, out NetworkConnection connection)
                || driver.GetConnectionState(connection) != NetworkConnection.State.Connected)
            {
                return true;        // nobody is listening any more
            }
            int status = driver.BeginSend(isReliable ? reliable : unreliable, connection, out DataStreamWriter writer, length);
            if (status != 0)
            {
                return false;
            }
            unsafe
            {
                fixed (byte* source = data)
                {
                    writer.WriteBytesUnsafe(source, length);
                }
            }
            if (writer.HasFailedWrites)
            {
                driver.AbortSend(writer);
                return true;
            }
            return driver.EndSend(writer) >= 0;
        }

        public void Send(int peer, byte[] data, int length, bool isReliable)
        {
            if (!driver.IsCreated)
            {
                return;
            }
            if (!isReliable)
            {
                Push(peer, data, length, false);
                return;
            }
            if (!waiting.TryGetValue(peer, out Queue<byte[]> queue))
            {
                queue = new Queue<byte[]>();
                waiting[peer] = queue;
            }
            if (queue.Count == 0 && Push(peer, data, length, true))
            {
                return;
            }
            queuedBytes.TryGetValue(peer, out int pending);
            if (pending + length > ReliableBacklogLimit)
            {
                if (congested.Add(peer)) NetLog.Write("taşıma", $"#{peer}: güvenilir gönderme kuyruğu sınırda ({pending} bayt)");
                return;  // fail explicitly on the next poll instead of silently losing ordered game state
            }
            var copy = new byte[length];
            Buffer.BlockCopy(data, 0, copy, 0, length);
            queuedBytes[peer] = pending + length;
            queue.Enqueue(copy);
        }

        public void Kick(int peer)
        {
            if (peers.TryGetValue(peer, out NetworkConnection connection))
            {
                Flush(peer);
                driver.ScheduleUpdate().Complete();
                driver.Disconnect(connection);
                peers.Remove(peer);
                waiting.Remove(peer);
                queuedBytes.Remove(peer);
                congested.Remove(peer);
            }
        }

        public void Dispose()
        {
            if (!driver.IsCreated)
            {
                return;
            }
            foreach (NetworkConnection connection in peers.Values)
            {
                driver.Disconnect(connection);
            }
            driver.ScheduleUpdate().Complete();
            driver.Dispose();
            peers.Clear();
        }
    }

    /// <summary>The host listens in several places at once: directly on UDP and through the relay. Peers of all of them share one numbering.</summary>
    public sealed class MultiLink : ILink
    {
        const int Span = 100000;

        sealed class Part
        {
            public UtpLink link;
            public int first;
            public readonly HashSet<int> peers = new HashSet<int>();
        }

        readonly List<Part> parts = new List<Part>();
        int made;
        bool disposed;

        public event Action<int> Connected;
        public event Action<int, string> Disconnected;
        public event Action<int, byte[], int> Received;
        public string Address => parts.Count > 0 ? parts[0].link.Address : "";
        public bool Failed => false;
        public bool Disposed => disposed;

        public void Add(UtpLink link)
        {
            var part = new Part { link = link, first = made++ * Span };
            link.Connected += id =>
            {
                part.peers.Add(id);
                Connected?.Invoke(part.first + id);
            };
            link.Disconnected += (id, reason) =>
            {
                part.peers.Remove(id);
                Disconnected?.Invoke(part.first + id, reason);
            };
            link.Received += (id, data, length) => Received?.Invoke(part.first + id, data, length);
            parts.Add(part);
        }

        /// <summary>Gives up one way in. Everybody who came through it counts as disconnected and may come back another way.</summary>
        public void Remove(UtpLink link, string reason)
        {
            Part part = parts.Find(p => p.link == link);
            if (part == null)
            {
                return;
            }
            parts.Remove(part);
            link.Dispose();
            foreach (int id in new List<int>(part.peers))
            {
                Disconnected?.Invoke(part.first + id, reason);
            }
        }

        public void Poll()
        {
            for (int i = 0; i < parts.Count && !disposed; i++)
            {
                parts[i].link.Poll();
            }
        }

        Part Of(int peer) => parts.Find(p => peer >= p.first && peer < p.first + Span);
        public void Send(int peer, byte[] data, int length, bool reliable)
        {
            Part part = Of(peer);
            part?.link.Send(peer - part.first, data, length, reliable);
        }

        public void Kick(int peer)
        {
            Part part = Of(peer);
            if (part != null)
            {
                part.peers.Remove(peer - part.first);
                part.link.Kick(peer - part.first);
            }
        }

        public void Dispose()
        {
            disposed = true;
            foreach (Part part in parts)
            {
                part.link.Dispose();
            }
            parts.Clear();
        }
    }

    /// <summary>Tries several addresses of the same host at once. The first one that answers wins, so the wrong adapter cannot be chosen.</summary>
    public sealed class RaceLink : ILink
    {
        readonly List<UtpLink> runners = new List<UtpLink>();
        readonly string tried;
        UtpLink winner;
        bool disposed;

        public event Action<int> Connected;
        public event Action<int, string> Disconnected;
        public event Action<int, byte[], int> Received;
        public string Address => winner != null ? winner.Address : tried;
        public bool Failed { get; private set; }

        public RaceLink(List<IPEndPoint> targets)
        {
            tried = string.Join(", ", targets);
            foreach (IPEndPoint target in targets)
            {
                UtpLink runner = UtpLink.Join(target);
                if (runner == null)
                {
                    continue;
                }
                NetLog.Write("katılım", "deneniyor: " + target);
                runner.Connected += id => Won(runner);
                runner.Disconnected += (id, reason) => Lost(runner, reason);
                runner.Received += (id, data, length) => Received?.Invoke(0, data, length);
                runners.Add(runner);
            }
            if (runners.Count == 0)
            {
                throw new NetFault("net.address", true);
            }
        }

        void Won(UtpLink runner)
        {
            if (winner != null)
            {
                return;
            }
            winner = runner;
            NetLog.Write("katılım", "yanıt veren adres: " + runner.Address);
            foreach (UtpLink other in runners)
            {
                if (other != runner)
                {
                    other.Dispose();
                }
            }
            Connected?.Invoke(0);
        }

        void Lost(UtpLink runner, string reason)
        {
            NetLog.Write("katılım", $"{runner.Address}: {reason}");
            if (winner == null)
            {
                runners.Remove(runner);
                runner.Dispose();
                if (runners.Count > 0)
                {
                    return;
                }
                reason = reason.StartsWith("net.unreachable") ? "net.unreachable|" + tried : reason;
            }
            Failed = true;
            Disconnected?.Invoke(0, reason);
        }

        public void Poll()
        {
            if (winner != null)
            {
                winner.Poll();
                return;
            }
            for (int i = runners.Count - 1; i >= 0 && winner == null && !disposed; i--)
            {
                if (i < runners.Count)
                {
                    runners[i].Poll();
                }
            }
        }

        public void Send(int peer, byte[] data, int length, bool reliable) => winner?.Send(0, data, length, reliable);
        public void Kick(int peer) => winner?.Kick(0);

        public void Dispose()
        {
            disposed = true;
            foreach (UtpLink runner in runners)
            {
                runner.Dispose();
            }
        }
    }

    /// <summary>A connection that is still being looked for. Works through a list of ways to the host until one of them answers.</summary>
    public sealed class JoinLink : ILink
    {
        public sealed class Way
        {
            public string status;
            public Func<Task<ILink>> open;
        }

        readonly Queue<Way> ways;
        Task<ILink> opening;
        float deadline;
        ILink inner;
        bool up, disposed, over;
        string first;           // the first reason is the most useful one

        public event Action<int> Connected;
        public event Action<int, string> Disconnected;
        public event Action<int, byte[], int> Received;
        public string Address => inner != null ? inner.Address : "";
        public bool Failed => over;
        /// <summary>Localisation key of what is being done right now.</summary>
        public string Status { get; private set; } = "net.connecting";

        public JoinLink(IEnumerable<Way> ways)
        {
            this.ways = new Queue<Way>(ways);
        }

        public void Poll()
        {
            if (disposed || over)
            {
                return;
            }
            if (inner == null && opening == null)
            {
                Next(null, false);
                return;
            }
            if (opening != null)
            {
                if (!opening.IsCompleted)
                {
                    if (Time.realtimeSinceStartup > deadline)
                    {
                        Forget(opening);
                        opening = null;
                        Next("net.setup.timeout", false);
                    }
                    return;
                }
                Task<ILink> done = opening;
                opening = null;
                if (done.Status != TaskStatus.RanToCompletion || done.Result == null)
                {
                    var fault = done.Exception?.GetBaseException() as NetFault;
                    if (fault == null && done.Exception != null)
                    {
                        NetLog.Write("katılım", "beklenmeyen hata: " + done.Exception.GetBaseException());
                    }
                    Next(fault?.Reason ?? "net.lost", fault != null && fault.Final);
                    return;
                }
                Take(done.Result);
            }
            inner.Poll();
        }

        void Take(ILink link)
        {
            inner = link;
            link.Connected += id =>
            {
                up = true;
                NetLog.Write("katılım", "taşıma bağlantısı kuruldu: " + link.Address);
                Connected?.Invoke(0);
            };
            link.Received += (id, data, length) => Received?.Invoke(0, data, length);
            link.Disconnected += (id, reason) =>
            {
                if (inner != link || disposed)
                {
                    return;
                }
                if (up)
                {
                    over = true;
                    Disconnected?.Invoke(0, reason);
                    return;
                }
                inner = null;
                link.Dispose();
                Next(reason, false);
            };
        }

        void Next(string reason, bool final)
        {
            if (reason != null)
            {
                NetLog.Write("katılım", $"yol kapandı: {reason}{(final ? " (kesin)" : "")}, kalan {ways.Count}");
                first ??= reason;
            }
            if (ways.Count == 0)
            {
                over = true;
                Disconnected?.Invoke(0, first ?? "net.lost");
                return;
            }
            Way way = ways.Dequeue();
            Status = way.status;
            deadline = Time.realtimeSinceStartup + 25f;
            try { opening = way.open(); }
            catch (Exception error) { opening = Task.FromException<ILink>(error); }
        }

        public void Send(int peer, byte[] data, int length, bool reliable) => inner?.Send(0, data, length, reliable);
        public void Kick(int peer) => inner?.Kick(0);

        public void Dispose()
        {
            disposed = true;
            inner?.Dispose();
            if (opening != null)
            {
                Forget(opening);
            }
        }

        static async void Forget(Task<ILink> task)
        {
            try
            {
                (await task)?.Dispose();
            }
            catch (Exception)
            {
                // nobody waits for it any more
            }
        }
    }

    /// <summary>Adds delay and loss for tests on one machine.</summary>
    public sealed class LagLink : ILink
    {
        readonly ILink inner;
        readonly float delay, jitter, loss;
        readonly System.Random random = new System.Random(5);
        readonly LinkedList<(double due, int peer, byte[] data, bool reliable)> queue = new LinkedList<(double, int, byte[], bool)>();
        double lastReliable;

        public event Action<int> Connected { add => inner.Connected += value; remove => inner.Connected -= value; }
        public event Action<int, string> Disconnected { add => inner.Disconnected += value; remove => inner.Disconnected -= value; }
        public event Action<int, byte[], int> Received { add => inner.Received += value; remove => inner.Received -= value; }

        /// <summary>Tests: nothing gets through while this is true, like a pulled cable.</summary>
        public static bool Cut;

        public LagLink(ILink inner, float delay, float jitter, float loss)
        {
            this.inner = inner;
            this.delay = delay;
            this.jitter = jitter;
            this.loss = loss;
        }

        public string Address => inner.Address;
        public bool Failed => inner.Failed;

        static double Now => System.Diagnostics.Stopwatch.GetTimestamp() / (double)System.Diagnostics.Stopwatch.Frequency;

        public void Poll()
        {
            if (Cut)
            {
                return;
            }
            double now = Now;
            LinkedListNode<(double due, int peer, byte[] data, bool reliable)> node = queue.First;
            while (node != null)
            {
                LinkedListNode<(double due, int peer, byte[] data, bool reliable)> next = node.Next;
                if (node.Value.due <= now)
                {
                    inner.Send(node.Value.peer, node.Value.data, node.Value.data.Length, node.Value.reliable);
                    queue.Remove(node);
                }
                node = next;
            }
            inner.Poll();
        }

        public void Send(int peer, byte[] data, int length, bool reliable)
        {
            if (Cut)
            {
                return;
            }
            if (!reliable && random.NextDouble() < loss)
            {
                return;
            }
            var copy = new byte[length];
            Buffer.BlockCopy(data, 0, copy, 0, length);
            double due = Now + delay + random.NextDouble() * jitter;
            if (reliable)
            {
                due = Math.Max(due, lastReliable);
                lastReliable = due;
            }
            queue.AddLast((due, peer, copy, reliable));
        }

        public void Kick(int peer) => inner.Kick(peer);
        public void Dispose() => inner.Dispose();
    }
}
