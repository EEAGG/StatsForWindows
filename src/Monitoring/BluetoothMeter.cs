using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace Stats.Monitoring
{
    // Read Windows' existing PnP records only when the module is requested. No pairing,
    // radio inquiry or device connections. A cached battery level need not be current.
    internal static class BluetoothMeter
    {
        internal sealed class Device { internal string Name; internal int? Level; }
        [StructLayout(LayoutKind.Sequential)] struct DeviceInfo { public int Size; public Guid Class; public int Instance; public IntPtr Reserved; }
        [StructLayout(LayoutKind.Sequential)] struct Property { public Guid Guid; public int Key; }
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode)] static extern IntPtr SetupDiGetClassDevs(IntPtr cls, string source, IntPtr window, uint flags);
        [DllImport("setupapi.dll")] static extern bool SetupDiEnumDeviceInfo(IntPtr list, int index, ref DeviceInfo device);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode)] static extern bool SetupDiGetDeviceInstanceId(IntPtr list, ref DeviceInfo device, StringBuilder id, int length, out int needed);
        [DllImport("setupapi.dll")] static extern bool SetupDiGetDevicePropertyW(IntPtr list, ref DeviceInfo device, ref Property key, out uint type, [Out] byte[] bytes, int length, out int needed, int flags);
        [DllImport("setupapi.dll")] static extern bool SetupDiDestroyDeviceInfoList(IntPtr list);
        static Property friendly = new Property { Guid = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), Key = 14 };
        static Property level = new Property { Guid = new Guid("104ea319-6ee2-4701-bd47-8ddbf425bbe5"), Key = 2 };
        static Property container = new Property { Guid = new Guid("8c7ed206-3f8a-4827-b3ab-ae9e1faefc6c"), Key = 2 };
        internal static volatile Device[] Devices;
        static double next;
        static volatile bool running;
        internal static string Summary
        {
            get
            {
                var devices = Devices;
                if (devices == null) return Display.Missing;
                var low = devices.Select(d => d.Level).Min();
                return low.HasValue ? Display.Percent(low) : devices.Length.ToString();
            }
        }
        internal static void Refresh()
        {
            if (running || Sampler.Now < next) return;
            running = true; next = Sampler.Now + 60;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try { Devices = Read(); }
                catch (Exception) { Devices = new Device[0]; }
                finally { running = false; }
            });
        }
        static Device[] Read()
        {
            var names = new Dictionary<string, string>();
            var levels = new Dictionary<string, int>();
            var buffer = new byte[1024];
            var id = new StringBuilder(512);
            foreach (string source in new[] { "BTHENUM", "BTHLE" })
            {
                var list = SetupDiGetClassDevs(IntPtr.Zero, source, IntPtr.Zero, 6); // PRESENT | ALLCLASSES
                if (list == new IntPtr(-1)) continue;
                try
                {
                    var device = new DeviceInfo { Size = Marshal.SizeOf(typeof(DeviceInfo)) };
                    for (int i = 0; SetupDiEnumDeviceInfo(list, i, ref device); i++)
                    {
                        uint type; int bytes;
                        if (!SetupDiGetDeviceInstanceId(list, ref device, id, id.Capacity, out bytes)) continue;
                        string path = id.ToString(), key = path;
                        if (SetupDiGetDevicePropertyW(list, ref device, ref container, out type, buffer, buffer.Length, out bytes, 0) && type == 13 && bytes == 16)
                            key = BitConverter.ToString(buffer, 0, 16);
                        if (SetupDiGetDevicePropertyW(list, ref device, ref level, out type, buffer, buffer.Length, out bytes, 0) && type == 3 && bytes == 1 && buffer[0] <= 100)
                            levels[key] = buffer[0];
                        if (!path.StartsWith(source + @"\DEV_", StringComparison.OrdinalIgnoreCase)) continue;
                        if (SetupDiGetDevicePropertyW(list, ref device, ref friendly, out type, buffer, buffer.Length, out bytes, 0) && type == 18 && bytes > 2)
                            names[key] = Encoding.Unicode.GetString(buffer, 0, bytes - 2);
                    }
                }
                finally { SetupDiDestroyDeviceInfoList(list); }
            }
            return names.Select(p => new Device { Name = p.Value, Level = levels.ContainsKey(p.Key) ? (int?)levels[p.Key] : null }).ToArray();
        }
    }
}
