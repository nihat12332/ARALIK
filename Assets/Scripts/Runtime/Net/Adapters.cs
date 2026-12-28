using System;
using System.Collections.Generic;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace Aralik
{
    /// <summary>Finds the addresses other machines can really reach this one at.</summary>
    public static class Adapters
    {
        public enum Kind { Lan, Vpn, Other }

        public sealed class Entry
        {
            public string name = "";
            public IPAddress address, mask;
            public Kind kind;
            public bool main;           // the way to the internet
        }

        static readonly string[] vpn = { "radmin", "hamachi", "zerotier", "tailscale", "wireguard", "openvpn", "tap-", "tun", "nordlynx", "softether", "vpn" };
        static readonly string[] useless = { "hyper-v", "vethernet", "virtualbox", "vmware", "wsl", "docker", "bluetooth", "loopback", "npcap", "teredo", "isatap", "wi-fi direct" };

        static bool Contains(string text, string[] words)
        {
            foreach (string word in words)
            {
                if (text.Contains(word))
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>The system picks the route; connecting a datagram socket sends nothing.</summary>
        static IPAddress Main()
        {
            try
            {
                using var probe = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
                probe.Connect(new IPEndPoint(IPAddress.Parse("1.1.1.1"), 53));
                return ((IPEndPoint)probe.LocalEndPoint).Address;
            }
            catch (SocketException)
            {
                return null;
            }
        }

        /// <summary>Best first: the adapter with the internet, then VPN adapters, then other local networks.</summary>
        public static List<Entry> All()
        {
            var list = new List<Entry>();
            IPAddress main = Main();
            try
            {
                foreach (NetworkInterface adapter in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (adapter.OperationalStatus != OperationalStatus.Up || adapter.NetworkInterfaceType == NetworkInterfaceType.Loopback)
                    {
                        continue;
                    }
                    string text = (adapter.Name + " " + adapter.Description).ToLowerInvariant();
                    foreach (UnicastIPAddressInformation unicast in adapter.GetIPProperties().UnicastAddresses)
                    {
                        IPAddress address = unicast.Address;
                        if (address.AddressFamily != AddressFamily.InterNetwork)
                        {
                            continue;
                        }
                        byte[] b = address.GetAddressBytes();
                        bool isMain = address.Equals(main);
                        if (b[0] == 169 && b[1] == 254 || b[0] == 127 || (!isMain && Contains(text, useless)))
                        {
                            continue;       // no lease, or a network that only exists inside this machine
                        }
                        // 26/8 is Radmin, 25/8 Hamachi, 100.64/10 Tailscale
                        bool tunnel = Contains(text, vpn) || b[0] == 26 || b[0] == 25 || b[0] == 100 && b[1] >= 64 && b[1] < 128;
                        bool local = b[0] == 10 || b[0] == 192 && b[1] == 168 || b[0] == 172 && b[1] >= 16 && b[1] < 32;
                        list.Add(new Entry
                        {
                            name = adapter.Name, address = address, mask = unicast.IPv4Mask, main = isMain,
                            kind = tunnel ? Kind.Vpn : local ? Kind.Lan : Kind.Other,
                        });
                    }
                }
            }
            catch (Exception e)
            {
                NetLog.Write("adaptör", "okunamadı: " + e.Message);
            }
            if (list.Count == 0 && main != null)
            {
                list.Add(new Entry { name = "", address = main, kind = Kind.Lan, main = true });
            }
            int Rank(Entry e) => e.main ? 0 : e.kind == Kind.Vpn ? 1 : e.kind == Kind.Lan ? 2 : 3;
            list.Sort((a, c) => Rank(a).CompareTo(Rank(c)));
            return list;
        }

        public static string Primary()
        {
            List<Entry> all = All();
            // a VPN that swallows all traffic is still not the address of the home network
            Entry lan = all.Find(e => e.main && e.kind != Kind.Vpn) ?? all.Find(e => e.kind == Kind.Lan) ?? (all.Count > 0 ? all[0] : null);
            return lan != null ? lan.address.ToString() : "127.0.0.1";
        }

        public static IPAddress Broadcast(Entry entry)
        {
            if (entry.mask == null || entry.mask.Equals(IPAddress.Any))
            {
                return IPAddress.Broadcast;
            }
            byte[] a = entry.address.GetAddressBytes();
            byte[] m = entry.mask.GetAddressBytes();
            for (int i = 0; i < 4; i++)
            {
                a[i] |= (byte)~m[i];
            }
            return new IPAddress(a);
        }
    }
}
