using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Management;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Security.Principal;
using LibreHardwareMonitor.Hardware;

namespace Stats.Monitoring
{
    // Register the resolver before the JIT touches any type in the optional sensor library.
    internal static class SensorAssemblies
    {
        static SensorAssemblies()
        {
            var host = typeof(SensorAssemblies).Assembly;
            AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs args)
            {
                string resource = "Stats.Sensors." + new AssemblyName(args.Name).Name + ".dll";
                using (var stream = host.GetManifestResourceStream(resource))
                {
                    if (stream == null) return null;
                    using (var data = new MemoryStream()) { stream.CopyTo(data); return Assembly.Load(data.ToArray()); }
                }
            };
        }
        public static void Register() { }
    }

    // Only CPU temperatures are eligible, not ACPI thermal zones or the GPU on the same package.
    internal static class CpuThermometer
    {
        internal static int Rank(string name)
        {
            string text = (name ?? "").ToLowerInvariant();
            if (text.Contains("distance") || text.Contains("tjmax") || text.Contains("offset") || text.Contains("limit")) return 0;
            if (text.Contains("tctl/tdie") || text.Contains("package")) return 5;
            if (text.Contains("tdie") || text.Contains("tctl")) return 4;
            if (text.Contains("core max") || text.Contains("cores max")) return 3;
            if (text.Contains("core") || text.Contains("cpu") || text.Contains("ccd")) return 2;
            return 0;
        }
        internal static void Consider(Reading sample, string name, double? value, ref int best)
        {
            int rank = Rank(name);
            if (!(value > 1 && value <= 120) || rank == 0 || rank < best || (rank == best && sample.CpuTemperature >= value)) return;
            sample.CpuTemperature = value;
            sample.TemperatureSource = name;
            best = rank;
        }
    }

    internal sealed class HardwareSensors : IDisposable
    {
        BoardReader reader;
        string status, wmiSource;
        double nextProbe;
        public HardwareSensors()
        {
            SensorAssemblies.Register();
            try { reader = BoardReader.Open(out status); }
            catch (Exception ex) { status = L.T("硬件模块加载失败 · ") + ex.GetBaseException().Message; }
        }
        public void Read(Reading sample, List<FanChannel> channels)
        {
            sample.HardwareStatus = status;
            if (reader != null)
            {
                try { reader.Read(sample, channels); }
                catch (Exception ex)
                {
                    sample.CpuTemperature = null;
                    sample.HardwareStatus = L.T("硬件读取失败 · ") + ex.GetBaseException().Message;
                }
            }
            if ((!sample.CpuTemperature.HasValue || !channels.Any(c => c.Info.Rpm.HasValue)) && sample.Time >= nextProbe)
                ReadPublishedSensors(sample, channels);
            if (sample.CpuTemperature.HasValue) sample.HardwareStatus = sample.TemperatureSource;
        }
        // An existing Libre/Open Hardware Monitor instance can expose a read-only WMI feed
        // to the unprivileged desktop app. Do not poll missing namespaces on every tick.
        void ReadPublishedSensors(Reading sample, List<FanChannel> channels)
        {
            foreach (string source in wmiSource == null ? new[] { "LibreHardwareMonitor", "OpenHardwareMonitor" } : new[] { wmiSource })
            {
                try
                {
                    int best = 0;
                    bool needCpu = !sample.CpuTemperature.HasValue, needFans = !channels.Any(c => c.Info.Rpm.HasValue);
                    bool found = false;
                    using (var query = new ManagementObjectSearcher(@"root\" + source, "SELECT Identifier, Name, Parent, Value, SensorType FROM Sensor WHERE SensorType='Temperature' OR SensorType='Fan'"))
                    {
                        query.Options.Timeout = TimeSpan.FromSeconds(1);
                        using (var rows = query.Get())
                            foreach (ManagementObject row in rows)
                            using (row)
                            {
                                string parent = Convert.ToString(row["Parent"]).ToLowerInvariant();
                                if (row["Value"] == null) continue;
                                if (Convert.ToString(row["SensorType"]) == "Fan")
                                {
                                    double rpm = Convert.ToDouble(row["Value"]);
                                    if (needFans && !parent.Contains("gpu") && rpm >= 0 && rpm < 50000)
                                    {
                                        channels.Add(new FanChannel { Info = new FanSensor { Id = "wmi:" + row["Identifier"],
                                            Hardware = source + " · " + parent, Name = Convert.ToString(row["Name"]), Rpm = rpm } });
                                        found = true;
                                    }
                                    continue;
                                }
                                if (!needCpu) continue;
                                if (!parent.StartsWith("/amdcpu/") && !parent.StartsWith("/intelcpu/") && !parent.StartsWith("/cpu/")) continue;
                                CpuThermometer.Consider(sample, Convert.ToString(row["Name"]), Convert.ToDouble(row["Value"]), ref best);
                            }
                    }
                    if (found || best > 0)
                    {
                        wmiSource = source;
                        if (best > 0) sample.TemperatureSource += " · " + source + " WMI";
                        return;
                    }
                }
                catch (Exception) { /* Optional namespace absent or inaccessible. */ }
            }
            wmiSource = null;
            nextProbe = sample.Time + 60;
        }
        public void Dispose() { if (reader != null) reader.Dispose(); }
    }

    internal sealed class BoardReader : IDisposable
    {
        // LHM 0.9.6 writes the previous software value on switching modes, before
        // writing the requested value. Seed it at full duty, never persist a mode.
        sealed class SensorDefaults : ISettings
        {
            public bool Contains(string name) { return false; }
            public void Remove(string name) { }
            public void SetValue(string name, string value) { }
            public string GetValue(string name, string value)
            {
                return name.EndsWith("/control/value", StringComparison.OrdinalIgnoreCase) ? "100" : value;
            }
        }
        readonly Computer computer = new Computer(new SensorDefaults());
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static BoardReader Open(out string status)
        {
            bool installed = LibreHardwareMonitor.PawnIo.PawnIo.IsInstalled;
            var board = new BoardReader();
            board.computer.IsCpuEnabled = installed;
            try
            {
                board.computer.Open();
                bool admin = new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);
                status = admin ? L.T("未读取到 CPU 温度。请检查驱动和处理器兼容性。") : L.T("暂无温度读数。请尝试以管理员身份运行 Stats。");
                if (!installed) status = L.T("未检测到 PawnIO。安装后请重新启动 Stats。");
                else try { board.computer.IsMotherboardEnabled = true; }
                catch (Exception) { status = L.T("无法读取主板控制器，请检查硬件和访问权限。"); }
                try { board.computer.IsControllerEnabled = true; }
                catch (Exception) { /* Optional USB controllers. */ }
                return board;
            }
            catch { board.Dispose(); throw; }
        }
        public void Read(Reading sample, List<FanChannel> channels)
        {
            int best = 0;
            var board = new List<FanChannel>();
            foreach (var hardware in computer.Hardware)
            {
                try { Collect(hardware, board, sample, ref best); }
                catch (Exception) { sample.HardwareStatus = L.T("部分控制器无法读取，请检查权限或设备连接。"); }
            }
            foreach (var channel in board) channel.Info.Temperature = sample.CpuTemperature;
            channels.AddRange(board);
        }
        static void Collect(IHardware node, List<FanChannel> channels, Reading sample, ref int best)
        {
            node.Update();
            foreach (ISensor sensor in node.Sensors)
            {
                if (node.HardwareType == HardwareType.Cpu && sensor.SensorType == SensorType.Temperature)
                    CpuThermometer.Consider(sample, sensor.Name, sensor.Value, ref best);
                if (sensor.SensorType == SensorType.Fan && sensor.Value >= 0 && sensor.Value < 50000)
                {
                    channels.Add(new FanChannel { Info = new FanSensor { Id = "rpm:" + sensor.Identifier,
                        Hardware = node.Name, Name = sensor.Name, Rpm = sensor.Value } });
                    continue;
                }
                if (node.HardwareType != HardwareType.SuperIO) continue;
                var control = sensor.Control;
                if (sensor.SensorType != SensorType.Control || control == null) continue;
                string key = sensor.Name.ToLowerInvariant();
                if ((!key.Contains("fan") && !key.Contains("pwm")) || key.Contains("pump") || key.Contains("aio") || key.Contains("水泵")) continue;
                int min = Math.Max(40, (int)Math.Ceiling(control.MinSoftwareValue));
                int max = Math.Min(100, (int)Math.Floor(control.MaxSoftwareValue));
                var info = new FanSensor { Id = "board:" + control.Identifier, Name = sensor.Name, Hardware = node.Name,
                    Min = min, Max = max, CanControl = min <= max && sensor.Value >= 0 && sensor.Value <= 100,
                    Percent = sensor.Value, ExternalManual = control.ControlMode == ControlMode.Software };
                channels.Add(new FanChannel { Info = info, Set = p => control.SetSoftware(p), Reset = () =>
                {
                    // A failed hardware callback can leave LHM in Default internally, in
                    // which case SetDefault would silently do nothing on a retry.
                    if (control.ControlMode == ControlMode.Default)
                        throw new InvalidOperationException(L.T("无法确认主板控制器已恢复。"));
                    control.SetDefault();
                }});
            }
            foreach (var child in node.SubHardware) Collect(child, channels, sample, ref best);
        }
        public void Dispose() { try { computer.Close(); } catch (Exception) { } }
    }
}
