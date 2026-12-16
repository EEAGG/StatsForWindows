using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace Stats.Monitoring
{
    // Enumerate by device handle, never by a non-unique marketing name.
    internal sealed partial class Nvidia : IDisposable
    {
        const string Library = "nvml.dll";
        [DllImport(Library)] static extern int nvmlInit_v2();
        [DllImport(Library)] static extern int nvmlShutdown();
        [DllImport(Library)] static extern int nvmlDeviceGetCount_v2(out uint count);
        [DllImport(Library)] static extern int nvmlDeviceGetHandleByIndex_v2(uint index, out IntPtr device);
        [DllImport(Library)] static extern int nvmlDeviceGetName(IntPtr device, StringBuilder name, uint length);
        [DllImport(Library)] static extern int nvmlDeviceGetPciInfo_v3(IntPtr device, out PciInfo info);
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
        struct PciInfo
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 16)] public string Legacy;
            public uint Domain, Bus, Device, DeviceId, SubsystemId;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string BusId;
        }
        [DllImport(Library)] static extern int nvmlDeviceGetUtilizationRates(IntPtr device, out Utilization usage);
        [DllImport(Library)] static extern int nvmlDeviceGetMemoryInfo(IntPtr device, out Memory memory);
        [DllImport(Library)] static extern int nvmlDeviceGetTemperature(IntPtr device, uint sensor, out uint degrees);
        [DllImport(Library)] static extern int nvmlDeviceGetPowerUsage(IntPtr device, out uint milliwatts);
        [DllImport(Library)] static extern int nvmlDeviceGetFanSpeed(IntPtr device, out uint percent);
        [DllImport(Library)] static extern int nvmlDeviceGetClockInfo(IntPtr device, uint clock, out uint mhz);
        [StructLayout(LayoutKind.Sequential)] struct Utilization { public uint Gpu, Memory; }
        [StructLayout(LayoutKind.Sequential)] struct Memory { public ulong Total, Free, Used; }

        readonly List<IntPtr> devices = new List<IntPtr>();
        readonly List<GraphicsCard> cards = new List<GraphicsCard>();
        bool initialized;
        public int Count { get { return devices.Count; } }

        public Nvidia()
        {
            try
            {
                initialized = nvmlInit_v2() == 0;
                uint count;
                if (!initialized || nvmlDeviceGetCount_v2(out count) != 0) return;
                for (uint i = 0; i < count; i++)
                {
                    IntPtr device;
                    if (nvmlDeviceGetHandleByIndex_v2(i, out device) != 0) continue;
                    var name = new StringBuilder(128);
                    var card = new GraphicsCard { Name = nvmlDeviceGetName(device, name, 128) == 0 ? name.ToString() : "NVIDIA GPU" };
                    try
                    {
                        PciInfo pci;
                        if (nvmlDeviceGetPciInfo_v3(device, out pci) == 0 && !string.IsNullOrEmpty(pci.BusId))
                        {
                            string address = pci.BusId.ToUpperInvariant();
                            card.Location = "PCI " + (pci.Domain == 0 ? address.Substring(address.IndexOf(':') + 1) : address);
                            card.DeviceKey = "pci-" + address;
                        }
                    }
                    catch (EntryPointNotFoundException) { /* Older NVML: keep the numbered card. */ }
                    cards.Add(card);
                    devices.Add(device);
                }
            }
            catch (DllNotFoundException) { }
            catch (BadImageFormatException) { }
            catch (EntryPointNotFoundException) { devices.Clear(); }
        }

        public IEnumerable<GraphicsCard> Read()
        {
            for (int i = 0; i < devices.Count; i++)
            {
                var gpu = new GraphicsCard { Id = "nv:" + i, Name = cards[i].Name, Vendor = 0x10de, Integrated = false, Source = "NVIDIA NVML",
                    Location = cards[i].Location, DeviceKey = cards[i].DeviceKey };
                IntPtr device = devices[i];
                Utilization usage;
                Memory memory;
                uint value;
                if (nvmlDeviceGetUtilizationRates(device, out usage) == 0) gpu.Load = usage.Gpu;
                if (nvmlDeviceGetMemoryInfo(device, out memory) == 0)
                {
                    gpu.MemoryTotal = memory.Total;
                    gpu.MemoryUsed = memory.Used;
                }
                if (nvmlDeviceGetTemperature(device, 0, out value) == 0) gpu.Temperature = value;
                if (nvmlDeviceGetPowerUsage(device, out value) == 0) gpu.Watts = value / 1000.0;
                if (nvmlDeviceGetFanSpeed(device, out value) == 0) gpu.Fan = value;
                if (nvmlDeviceGetClockInfo(device, 0, out value) == 0) gpu.Clock = value;
                yield return gpu;
            }
        }
        public void Disable() { devices.Clear(); }
        public void Dispose() { if (initialized) nvmlShutdown(); initialized = false; }
    }

    internal sealed class GraphicsMeter : IDisposable
    {
        readonly Nvidia nvidia = new Nvidia();
        readonly List<GraphicsCard> adapters = new List<GraphicsCard>();
        readonly Counters query = new Counters();
        IntPtr engines, dedicated;

        public GraphicsMeter()
        {
            ConfigureAdapters();
        }

        void ConfigureAdapters()
        {
            adapters.Clear();
            foreach (var adapter in Dxgi.Enumerate())
            {
                if (adapter.Vendor == 0x10de && nvidia.Count > 0) continue;
                // DXGI LUIDs can change after a reboot. Keep otherwise identical adapters distinct.
                string model = string.Format("dx-{0:X4}-{1:X4}-{2:X8}-", adapter.Vendor, adapter.Device, adapter.Subsystem);
                int ordinal = adapters.Count(a => a.DeviceKey.StartsWith(model, StringComparison.Ordinal));
                adapters.Add(new GraphicsCard { Name = adapter.Name.Trim(), Id = adapter.Key, DeviceKey = model + ordinal,
                    Vendor = adapter.Vendor, Integrated = Dxgi.IntegratedFlag(adapter), Luid = ((ulong)adapter.High << 32) | adapter.Low, Source = "Windows WDDM", MemoryTotal = adapter.Dedicated.ToUInt64() });
            }
            if (engines == IntPtr.Zero && dedicated == IntPtr.Zero && (adapters.Count != 0 || nvidia.Count == 0))
            {
                engines = query.Add(@"\GPU Engine(*)\Utilization Percentage");
                dedicated = query.Add(@"\GPU Adapter Memory(*)\Dedicated Usage");
            }
        }

        // A PDH instance is pid_N_luid_H_L_phys_N_eng_N_engtype_T. Sum processes on the
        // same engine, then take the busiest engine, not the sum of independent engines.
        internal static Dictionary<string, double> Loads(Dictionary<string, double> instances)
        {
            var sums = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            foreach (var pair in instances)
            {
                if (pair.Value <= 0) continue;
                int start = pair.Key.IndexOf("luid_", StringComparison.OrdinalIgnoreCase);
                int end = pair.Key.IndexOf("_engtype_", StringComparison.OrdinalIgnoreCase);
                if (start < 0 || end <= start) continue;
                string engine = pair.Key.Substring(start, end - start);
                double previous;
                sums.TryGetValue(engine, out previous);
                sums[engine] = previous + pair.Value;
            }
            var loads = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            foreach (var pair in sums)
            {
                int end = pair.Key.IndexOf("_phys_", StringComparison.OrdinalIgnoreCase);
                if (end < 0) continue;
                string key = pair.Key.Substring(0, end);
                double previous;
                loads.TryGetValue(key, out previous);
                loads[key] = Measures.Clamp(Math.Max(previous, pair.Value));
            }
            return loads;
        }

        public void Read(Reading sample)
        {
            try { sample.Gpus.AddRange(nvidia.Read()); }
            catch (EntryPointNotFoundException)
            {
                // A driver may only implement a subset of NVML. Keep all other meters live.
                sample.Gpus.Clear();
                nvidia.Disable();
                ConfigureAdapters();
            }
            if (adapters.Count == 0 && nvidia.Count > 0) return;
            bool valid = query.Collect();
            var instances = valid ? Counters.Items(engines) : new Dictionary<string, double>();
            var usage = Loads(instances);
            var memory = valid ? Counters.Items(dedicated) : new Dictionary<string, double>();
            if (adapters.Count == 0)
            {
                foreach (string name in memory.Keys)
                {
                    int end = name.IndexOf("_phys_", StringComparison.OrdinalIgnoreCase);
                    if (end > 0) adapters.Add(new GraphicsCard { Id = name.Substring(0, end), Name = L.T("显示适配器"), Source = "Windows WDDM" });
                }
            }
            foreach (var adapter in adapters)
            {
                var gpu = new GraphicsCard { Id = adapter.Id, DeviceKey = adapter.DeviceKey, Name = adapter.Name, Vendor = adapter.Vendor, Integrated = adapter.Integrated, Source = adapter.Source, MemoryTotal = adapter.MemoryTotal };
                double value;
                gpu.Temperature = Dxgi.Temperature(adapter.Luid);
                if (memory.TryGetValue(adapter.Id + "_phys_0", out value)) gpu.MemoryUsed = value;
                if (usage.TryGetValue(adapter.Id, out value)) gpu.Load = value;
                else if (instances.Count > 0 && gpu.MemoryUsed.HasValue) gpu.Load = 0;
                sample.Gpus.Add(gpu);
            }
        }
        public void ReadFans(Reading sample, List<FanChannel> channels) { nvidia.ReadFans(sample, channels); }
        public void Dispose() { query.Dispose(); nvidia.Dispose(); }
    }

    internal static class Dxgi
    {
        // Only the two DXGI 1.1 methods required to enumerate adapters. Slots include IUnknown.
        [DllImport("dxgi.dll")] static extern int CreateDXGIFactory1(ref Guid iid, out IntPtr factory);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int EnumAdapters1(IntPtr self, uint index, out IntPtr adapter);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int GetDesc1(IntPtr self, out Description description);
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        internal struct Description
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Name;
            public uint Vendor, Device, Subsystem, Revision;
            public UIntPtr Dedicated, System, Shared;
            public uint Low, High, Flags;
            public string Key { get { return string.Format("luid_0x{0:X8}_0x{1:X8}", High, Low); } }
        }

        static Delegate Method(IntPtr obj, int slot, Type signature)
        {
            return Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(Marshal.ReadIntPtr(obj), slot * IntPtr.Size), signature);
        }

        [StructLayout(LayoutKind.Sequential)] struct OpenAdapter { public ulong Luid; public uint Handle; }
        [StructLayout(LayoutKind.Sequential)] struct QueryInfo { public uint Handle, Type; public IntPtr Data; public uint Size; }
        [DllImport("gdi32.dll")] static extern int D3DKMTOpenAdapterFromLuid(ref OpenAdapter adapter);
        [DllImport("gdi32.dll")] static extern int D3DKMTQueryAdapterInfo(ref QueryInfo info);
        [DllImport("gdi32.dll")] static extern int D3DKMTCloseAdapter(ref uint handle);
        internal static double? Temperature(ulong luid)
        {
            if (luid == 0) return null;
            var adapter = new OpenAdapter { Luid = luid };
            if (D3DKMTOpenAdapterFromLuid(ref adapter) != 0) return null;
            try
            {
                // WDDM 2.4 D3DKMT_ADAPTER_PERFDATA (x64), first physical node.
                var query = new QueryInfo { Handle = adapter.Handle, Type = 62, Size = 64, Data = Marshal.AllocHGlobal(64) };
                try
                {
                    Marshal.WriteInt32(query.Data, 0, 0);
                    Marshal.WriteInt32(query.Data, 56, 0);
                    if (D3DKMTQueryAdapterInfo(ref query) != 0) return null;
                    int tenths = Marshal.ReadInt32(query.Data, 56);
                    if (tenths > 0 && tenths <= 1300) return tenths / 10.0;
                }
                finally { Marshal.FreeHGlobal(query.Data); }
            }
            finally { D3DKMTCloseAdapter(ref adapter.Handle); }
            return null;
        }
        [DllImport("dxcore.dll")] static extern int DXCoreCreateAdapterFactory(ref Guid iid, out IntPtr factory);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int ByLuid(IntPtr factory, ref ulong luid, ref Guid iid, out IntPtr adapter);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int Property(IntPtr adapter, uint property, UIntPtr size, out byte value);
        internal static bool? IntegratedFlag(Description desc)
        {
            IntPtr factory = IntPtr.Zero, adapter = IntPtr.Zero;
            try
            {
                Guid factoryId = new Guid("78ee5945-c36e-4b13-a669-005dd11c0f06");
                Guid adapterId = new Guid("f0db4c7f-fe5a-42a2-bd62-f2a6cf6fc83e");
                if (DXCoreCreateAdapterFactory(ref factoryId, out factory) < 0) return null;
                ulong luid = ((ulong)desc.High << 32) | desc.Low;
                if (((ByLuid)Method(factory, 4, typeof(ByLuid)))(factory, ref luid, ref adapterId, out adapter) < 0) return null;
                byte flag;
                // IDXCoreAdapter::GetProperty(IsIntegrated). Dedicated memory is not a reliable proxy.
                if (((Property)Method(adapter, 6, typeof(Property)))(adapter, 12, new UIntPtr(1), out flag) >= 0) return flag != 0;
            }
            catch (DllNotFoundException) { }
            catch (EntryPointNotFoundException) { }
            finally
            {
                if (adapter != IntPtr.Zero) Marshal.Release(adapter);
                if (factory != IntPtr.Zero) Marshal.Release(factory);
            }
            return null;
        }

        internal static IEnumerable<Description> Enumerate()
        {
            var iid = new Guid("770aae78-f26f-4dba-a829-253c83d1b387");
            IntPtr factory;
            if (CreateDXGIFactory1(ref iid, out factory) < 0) yield break;
            try
            {
                var next = (EnumAdapters1)Method(factory, 12, typeof(EnumAdapters1));
                IntPtr adapter;
                for (uint i = 0; next(factory, i, out adapter) >= 0; i++)
                {
                    try
                    {
                        var describe = (GetDesc1)Method(adapter, 10, typeof(GetDesc1));
                        Description desc;
                        if (describe(adapter, out desc) >= 0 && (desc.Flags & 3) == 0) yield return desc;
                    }
                    finally { Marshal.Release(adapter); }
                }
            }
            finally { Marshal.Release(factory); }
        }
    }
}
