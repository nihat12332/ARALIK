using System;
using System.Collections.Generic;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Networking.Transport;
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

    /// <summary>Unity Transport over UDP: direct connections, LAN and forwarded ports.</summary>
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
        readonly List<int> dead = new List<int>();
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

        UtpLink(bool server)
        {
            this.server = server;
            var settings = new NetworkSettings();
            settings.WithNetworkConfigParameters(connectTimeoutMS: 700, maxConnectAttempts: 14, disconnectTimeoutMS: 12000,
                heartbeatTimeoutMS: 700);
            settings.WithReliableStageParameters(windowSize: 64);
            settings.WithFragmentationStageParameters(payloadCapacity: 96 * 1024);
            driver = NetworkDriver.Create(settings);
            reliable = driver.CreatePipeline(typeof(FragmentationPipelineStage), typeof(ReliableSequencedPipelineStage));
            unreliable = driver.CreatePipeline(typeof(FragmentationPipelineStage), typeof(UnreliableSequencedPipelineStage));
        }

        public static UtpLink Host(ushort port, out ushort bound)
        {
            var link = new UtpLink(true);
            for (ushort offset = 0; offset < 12; offset++)
            {
                bound = (ushort)(port + offset);
                NetworkEndpoint local = Launch.Has("loopback") ? NetworkEndpoint.LoopbackIpv4 : NetworkEndpoint.AnyIpv4;
                if (link.driver.Bind(local.WithPort(bound)) == 0 && link.driver.Listen() == 0)
                {
                    link.Address = LocalAddress() + ":" + bound;
                    return link;
                }
            }
            link.Dispose();
            bound = 0;
            return null;
        }

        public static UtpLink Join(string address, ushort port)
        {
            var link = new UtpLink(false);
            if (!NetworkEndpoint.TryParse(address, port, out NetworkEndpoint endpoint))
            {
                try
                {
                    foreach (IPAddress ip in Dns.GetHostAddresses(address))
                    {
                        if (ip.AddressFamily == AddressFamily.InterNetwork && NetworkEndpoint.TryParse(ip.ToString(), port, out endpoint))
                        {
                            break;
                        }
                    }
                }
                catch (SocketException)
                {
                    // handled below, the endpoint stays invalid
                }
            }
            if (!endpoint.IsValid)
            {
                link.Dispose();
                return null;
            }
            link.peers[0] = link.driver.Connect(endpoint);
            link.Address = address + ":" + port;
            return link;
        }

        /// <summary>Address other machines in the same network can use.</summary>
        public static string LocalAddress()
        {
            string fallback = "127.0.0.1";
            try
            {
                foreach (NetworkInterface adapter in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (adapter.OperationalStatus != OperationalStatus.Up || adapter.NetworkInterfaceType == NetworkInterfaceType.Loopback)
                    {
                        continue;
                    }
                    IPInterfaceProperties properties = adapter.GetIPProperties();
                    foreach (UnicastIPAddressInformation unicast in properties.UnicastAddresses)
                    {
                        if (unicast.Address.AddressFamily != AddressFamily.InterNetwork)
                        {
                            continue;
                        }
                        if (properties.GatewayAddresses.Count > 0)
                        {
                            return unicast.Address.ToString();
                        }
                        fallback = unicast.Address.ToString();
                    }
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("network adapters: " + e.Message);
            }
            return fallback;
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
                    Connected?.Invoke(id);
                }
            }
            dead.Clear();
            polled.Clear();
            foreach (int peer in peers.Keys) polled.Add(peer);
            foreach (int id in polled)
            {
                if (!peers.TryGetValue(id, out NetworkConnection connection)) continue;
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
                    Failed |= !server;
                    Disconnected?.Invoke(id, "net.lost");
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
                queue.Dequeue();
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
            var copy = new byte[length];
            Buffer.BlockCopy(data, 0, copy, 0, length);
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
