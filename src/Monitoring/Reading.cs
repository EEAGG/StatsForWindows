using System;
using System.Collections.Generic;
using System.Linq;

namespace Stats.Monitoring
{
    internal sealed class Reading
    {
        // Seconds since the start of the monotonic clock. Wall-clock changes must not change rates.
        public double Time;
        public DateTime LocalTime;
        public TimeSpan Uptime;
        public string CpuName;
        public HardwareProfile Profile;
        public double? Cpu, CpuUser, CpuKernel, FrequencyMHz, CpuTemperature;
        public double?[] Cores = new double?[0];
        public double? RamTotal, RamAvailable, Cache, Commit, CommitLimit;
        public double? RamUsed { get { return RamTotal - RamAvailable; } }
        public double? Memory { get { return RamTotal > 0 ? 100 * RamUsed / RamTotal : null; } }
        public int Processes, Threads, Handles;
        public List<AppUsage> Apps = new List<AppUsage>();
        public List<GraphicsCard> Gpus = new List<GraphicsCard>();
        public List<FanSensor> Fans = new List<FanSensor>();
        public string HardwareStatus, TemperatureSource;
        public List<Volume> Volumes = new List<Volume>();
        public double? DiskRead, DiskWrite, DiskBusy;
        public double? DiskCapacity { get { return Volumes.Count == 0 ? (double?)null : Volumes.Sum(v => v.Total); } }
        public double? DiskUsed { get { return DiskCapacity - Volumes.Sum(v => v.Free); } }
        public double? Disk { get { return DiskCapacity > 0 ? 100 * DiskUsed / DiskCapacity : null; } }
        public List<Link> Links = new List<Link>();
        public double? Download, Upload;
        public double Received, Sent;
        public string Power = L.T("未知");
        public bool HasBattery;
        public int? Charge, RemainingSeconds;
        public bool Charging, Saving;

        public GraphicsCard Card(string id)
        {
            return Gpus.FirstOrDefault(g => g.Id == id) ?? Gpus.FirstOrDefault();
        }
    }

    internal sealed class AppUsage
    {
        public string Name;
        public int Id;
        public double? Cpu, Ram;
    }

    internal sealed class Volume
    {
        public string Name, Format;
        public double Total, Free;
        public double Used { get { return Total - Free; } }
        public double Percent { get { return 100 * Used / Total; } }
    }

    internal sealed class Link
    {
        public string Name, Description;
        public bool Physical;
        public double? Download, Upload;
        public ulong Speed;
        public bool Included;
    }

    internal sealed class GraphicsCard
    {
        public string Id, Name, Source, Location, DeviceKey;
        public ulong Luid;
        public uint Vendor;
        public bool? Integrated;
        public string Kind { get { return Integrated == true ? L.T("核显") : Integrated == false ? L.T("独显") : L.T("显卡"); } }
        public string Model
        {
            get
            {
                var model = (Name ?? "GPU").Replace("NVIDIA GeForce ", "").Replace("AMD ", "").Replace("(TM)", "").Replace("(R)", "").Replace("Intel ", "").Replace(" Graphics", "").Trim();
                return model.Length == 0 ? "GPU" : model;
            }
        }
        string Suffix(Reading sample)
        {
            string model = Model;
            var twins = sample.Gpus.Where(g => g.Model == model).OrderBy(g => g.Key, StringComparer.Ordinal).ToList();
            return twins.Count > 1 ? ((char)('A' + Math.Max(0, twins.IndexOf(this)))).ToString() : "";
        }
        public string Badge(Reading sample)
        {
            string suffix = Suffix(sample);
            if (suffix.Length > 0) return (Integrated == true ? "i" : "") + suffix;
            var peers = sample.Gpus.Where(g => g.Integrated == Integrated).ToList();
            string role = Integrated == true ? "i" : Integrated == false ? "d" : "G";
            if (peers.Count == 1) return role;
            string compact = Label(sample, true);
            if (Integrated == false && compact.Length <= 6 && peers.Count(g => g.Label(sample, true) == compact) == 1)
                return compact;
            return role + (peers.IndexOf(this) + 1);
        }
        public string Label(Reading sample, bool compact = false)
        {
            string model = Model;
            string suffix = Suffix(sample);
            if (!compact) return Kind + "  " + model + (suffix == "" ? "" : " · " + suffix);
            if (Integrated == true) return sample.Gpus.Count(g => g.Integrated == true) == 1 ? L.T("核显") : model + suffix;
            var match = System.Text.RegularExpressions.Regex.Match(model, @"\d{3,4}(?:\s?(?:Ti(?:\s?SUPER)?|XTX|XT|SUPER|GRE))?", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            return (match.Success ? match.Value.Replace(" ", "") : model) + (suffix == "" ? "" : "·" + suffix);
        }
        // Frame lookup uses the runtime ID. Taskbar preferences survive re-enumeration.
        public string Key { get { return DeviceKey ?? Id; } }
        public string Caption { get { return Name + (string.IsNullOrEmpty(Location) ? "" : "  ·  " + Location); } }
        public double? Load, MemoryUsed, MemoryTotal, Temperature, Watts, Fan, Clock;
    }

    internal static class Measures
    {
        public static double Clamp(double number) { return Math.Min(100, Math.Max(0, number)); }

        public static double? Rate(ulong previous, ulong current, double elapsed)
        {
            if (elapsed <= 0 || current < previous) return null;
            return (current - previous) / elapsed;
        }

        public static void CpuTimes(Reading sample, long idle, long kernel, long user)
        {
            long total = kernel + user;
            if (idle < 0 || kernel < idle || user < 0 || total <= 0) return;
            sample.CpuUser = 100.0 * user / total;
            sample.CpuKernel = 100.0 * (kernel - idle) / total;
            sample.Cpu = Clamp(100.0 * (total - idle) / total);
        }
    }
}
