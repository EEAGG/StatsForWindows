using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

namespace Stats.Monitoring
{
    internal sealed class NetworkMeter
    {
        // MIB_IF_ROW2. Use 64-bit octet counters, not the wrapping legacy IPv4 statistics.
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct InterfaceRow
        {
            public ulong Luid;
            public uint Index;
            public Guid Id;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 257)] public string Name;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 257)] public string Description;
            public uint AddressLength;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 64)] public byte[] Addresses;
            public uint Mtu, Type, Tunnel, Media, PhysicalMedium, Access, Direction;
            public byte Flags;
            public uint Status, Admin, MediaState;
            public Guid Network;
            public uint Connection;
            public ulong TransmitSpeed, ReceiveSpeed, InOctets, InUnicast, InOther, InDiscards, InErrors,
                InUnknown, InUnicastOctets, InMulticastOctets, InBroadcastOctets, OutOctets, OutUnicast,
                OutOther, OutDiscards, OutErrors, OutUnicastOctets, OutMulticastOctets, OutBroadcastOctets, Queue;
        }

        [DllImport("iphlpapi.dll")] static extern int GetIfTable2(out IntPtr table);
        [DllImport("iphlpapi.dll")] static extern void FreeMibTable(IntPtr table);
        static readonly int Stride = Marshal.SizeOf(typeof(InterfaceRow));
        Dictionary<ulong, InterfaceRow> previous = new Dictionary<ulong, InterfaceRow>();
        double lastTime, received, sent;

        public void ResetBaseline() { previous.Clear(); }

        public void Read(Reading sample)
        {
            IntPtr table;
            sample.Received = received;
            sample.Sent = sent;
            if (GetIfTable2(out table) != 0) return;
            var current = new Dictionary<ulong, InterfaceRow>();
            try
            {
                int count = Marshal.ReadInt32(table);
                for (int i = 0; i < count; i++)
                {
                    // Entries start at offset 8, after NumEntries and alignment padding on x64.
                    var row = (InterfaceRow)Marshal.PtrToStructure(IntPtr.Add(table, 8 + i * Stride), typeof(InterfaceRow));
                    // Skip loopback, tunnels, filter drivers, low-power and endpoint rows.
                    const int excluded = 0x02 | 0x40 | 0x80;
                    if (row.Status == 1 && row.Type != 24 && row.Type != 131 && (row.Flags & excluded) == 0 && row.ReceiveSpeed != 0)
                        current[row.Luid] = row;
                }
            }
            finally { FreeMibTable(table); }

            double elapsed = sample.Time - lastTime;
            bool hardware = current.Values.Any(r => (r.Flags & 1) != 0);
            foreach (var row in current.Values.OrderBy(r => r.Index))
            {
                var link = new Link { Name = row.Name, Description = row.Description, Speed = row.ReceiveSpeed,
                    Physical = (row.Flags & 1) != 0 };
                // Avoid counting the same packets on both a virtual switch/VPN and its underlying NIC.
                link.Included = link.Physical || !hardware;
                InterfaceRow old;
                if (previous.TryGetValue(row.Luid, out old))
                {
                    link.Download = Measures.Rate(old.InOctets, row.InOctets, elapsed);
                    link.Upload = Measures.Rate(old.OutOctets, row.OutOctets, elapsed);
                    if (link.Included)
                    {
                        if (link.Download.HasValue) received += row.InOctets - old.InOctets;
                        if (link.Upload.HasValue) sent += row.OutOctets - old.OutOctets;
                    }
                }
                sample.Links.Add(link);
            }
            var active = sample.Links.Where(l => l.Included).ToList();
            if (active.Any(l => l.Download.HasValue)) sample.Download = active.Sum(l => l.Download);
            if (active.Any(l => l.Upload.HasValue)) sample.Upload = active.Sum(l => l.Upload);
            sample.Received = received;
            sample.Sent = sent;
            previous = current;
            lastTime = sample.Time;
        }
    }
}
