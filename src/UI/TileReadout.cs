using System;
using System.Globalization;
using System.Linq;
using Stats.Monitoring;

namespace Stats.UI
{
    // A tile has one labelled reading or two related readings (transfer rates / overview).
    // The sparkline uses the exact same counters and device as the adjacent text.
    internal sealed class TileReadout
    {
        internal MemoryChart.Slice[] MemoryParts;
        internal string Title, Value, SecondTitle, SecondValue;
        internal Metric? Field, Other;
        internal double? Level, Kernel, SecondLevel;
        internal DateTime Clock;
        internal double Time;
        internal string Card, ExtraValue;
        internal double? Vram, Degrees;
        internal double?[] Cores;
        internal bool Paired { get { return SecondTitle != null; } }

        internal static TileReadout Read(Module m, History history, DateTime now, string adapter = null)
        {
            var s = history.Latest ?? new Reading();
            var gpu = adapter == null ? history.Gpu : s.Gpus.FirstOrDefault(g => g.Id == adapter);
            var t = new TileReadout { Time = s.Time, Card = adapter ?? history.CardId, Cores = s.Cores, Clock = now };
            string data = m.Data;
            string number = m.Precise ? "0.0" : "0";
            switch (m.Id)
            {
                case "Cpu":
                    t.Title = "CPU"; t.Field = Metric.Cpu;
                    if (m.CpuLoad) t.Kernel = s.CpuKernel;
                    if (data == "User") { t.Title = "USER"; t.Field = Metric.User; }
                    if (data == "Kernel") { t.Title = "SYS"; t.Field = Metric.Kernel; }
                    if (data == "Clock") { t.Field = Metric.Frequency; t.Value = Display.Ghz(s.FrequencyMHz); }
                    if (data == "CpuTemp") t.Field = Metric.CpuTemperature;
                    break;
                case "Memory":
                    t.Title = "RAM"; t.Field = Metric.Memory;
                    if ((data == "Load" || data == "Used") && s.Apps.Count > 0)
                        t.MemoryParts = MemoryChart.Split(s);
                    if (data == "Used") { t.Value = Display.Bytes(s.RamUsed); t.Field = Metric.MemoryUsed; t.Level = s.Memory; }
                    if (data == "Free") { t.Title = "RAM FREE"; t.Value = Display.Bytes(s.RamAvailable); t.Field = Metric.Available; t.Level = 100 - s.Memory; }
                    if (data == "Commit") { t.Title = "COMMIT"; t.Field = Metric.Commit; }
                    break;
                case "Gpu":
                    t.Title = "GPU"; t.Field = Metric.Gpu;
                    if (data == "GpuTemp") t.Field = Metric.GpuTemperature;
                    if (data == "Vram") { t.Title = "VRAM"; t.Field = Metric.Vram; }
                    if (data == "Watts") t.Field = Metric.Watts;
                    t.ExtraValue = Display.Missing;
                    if (gpu != null)
                    {
                        if (gpu.MemoryTotal > 0) t.Vram = 100 * gpu.MemoryUsed / gpu.MemoryTotal;
                        switch (m.Cards.Extra(data))
                        {
                            case "GpuTemp": t.ExtraValue = Display.Number(gpu.Temperature, number, "°C"); break;
                            case "Watts": t.ExtraValue = Display.Number(gpu.Watts, number, " W"); break;
                            case "Load":
                                if (gpu.Load.HasValue) t.ExtraValue = "GPU " + Display.Percent(gpu.Load, m.Precise);
                                break;
                            default: t.ExtraValue = Display.Bytes(gpu.MemoryUsed); break;
                        }
                    }
                    break;
                case "Cooling":
                    bool cpu = data == "CpuTemp" || (data == "Auto" && (s.CpuTemperature.HasValue || gpu == null || !gpu.Temperature.HasValue));
                    t.Title = cpu ? "CPU" : "GPU";
                    t.Field = cpu ? Metric.CpuTemperature : Metric.GpuTemperature;
                    if (data == "Rpm") { t.Title = "FAN"; t.Field = Metric.FanRpm; t.Value = Display.Number(s.Fans.Max(f => f.Rpm), "0", " RPM"); }
                    break;
                case "Disk":
                    if (data == "IO")
                    {
                        t.Title = "R"; t.Value = Display.Rate(s.DiskRead); t.Field = Metric.Read;
                        t.SecondTitle = "W"; t.SecondValue = Display.Rate(s.DiskWrite); t.Other = Metric.Write;
                    }
                    else if (data == "Busy") { t.Title = "I/O"; t.Field = Metric.Disk; }
                    else
                    {
                        bool all = m.Volume.Length == 0;
                        string label = all ? "DISK" : m.Volume + ":";
                        var v = s.Volumes.FirstOrDefault(d => d.Name == label);
                        double? total = all ? s.DiskCapacity : v == null ? (double?)null : v.Total;
                        double? used = all ? s.DiskUsed : v == null ? (double?)null : v.Used;
                        t.Title = label; t.Field = Metric.DiskUsed;
                        if (data != "Load")
                        {
                            bool free = data == "Free";
                            double? bytes = free ? total - used : used;
                            t.Title = label + (free ? " FREE" : " USED");
                            t.Field = free ? Metric.DiskFree : Metric.DiskBytes;
                            t.Value = Display.Bytes(bytes); t.Level = total > 0 ? bytes * 100 / total : null;
                        }
                    }
                    break;
                case "Network":
                    bool up = data == "Up" || (data == "Both" && m.Invert);
                    t.Title = up ? "↑" : "↓"; t.Field = up ? Metric.Upload : Metric.Download;
                    t.Value = Display.NetworkRate(up ? s.Upload : s.Download, m.Bits);
                    if (data == "Both")
                    {
                        t.SecondTitle = up ? "↓" : "↑"; t.Other = up ? Metric.Download : Metric.Upload;
                        t.SecondValue = Display.NetworkRate(up ? s.Download : s.Upload, m.Bits);
                    }
                    else t.Title += up ? " UP" : " DOWN";
                    break;
                case "Overview":
                    t.Title = data == "GpuRam" ? "GPU" : "CPU";
                    t.Level = data == "GpuRam" ? (gpu == null ? null : gpu.Load) : s.Cpu;
                    t.Value = Display.Percent(t.Level);
                    t.SecondTitle = data == "CpuGpu" ? "GPU" : "RAM";
                    t.SecondLevel = data == "CpuGpu" ? (gpu == null ? null : gpu.Load) : s.Memory;
                    t.SecondValue = Display.Percent(t.SecondLevel);
                    break;
                case "Power":
                    if (data == "Watts") { t.Title = "GPU"; t.Field = Metric.Watts; }
                    else if (s.HasBattery && data == "Charge") { t.Title = s.Charging ? "BAT +" : "BAT"; t.Field = Metric.Charge; }
                    else { t.Title = "PWR"; t.Value = s.Power == L.T("交流电源") ? "AC" : s.Power == L.T("电池供电") ? "BAT" : Display.Missing; }
                    break;
                case "Clock":
                    t.Title = data == "Date" ? now.ToString("MM/dd", CultureInfo.InvariantCulture) : data == "Weekday" ?
                        now.ToString("ddd", L.Culture) : "";
                    t.Value = now.ToString(m.Seconds ? "HH:mm:ss" : "HH:mm", CultureInfo.InvariantCulture);
                    break;
                case "Bluetooth":
                    var devices = BluetoothMeter.Devices;
                    t.Title = data == "Low" ? "BT MIN" : "BT";
                    if (devices != null && data == "Low") t.Level = devices.Min(d => d.Level);
                    t.Value = data == "Low" ? Display.Percent(t.Level) : devices == null ? Display.Missing : devices.Length.ToString();
                    break;
            }
            if (t.Value == null && t.Field.HasValue)
            {
                var last = history.Frames.LastOrDefault();
                var value = last == null ? null : last.Get(t.Field.Value, t.Card, m.Volume);
                if (t.Field == Metric.Watts) t.Value = Display.Number(value, number, " W");
                else if (t.Field == Metric.CpuTemperature || t.Field == Metric.GpuTemperature) t.Value = Display.Number(value, number, "°C");
                else { t.Level = value; t.Value = Display.Percent(value, m.Precise); }
            }
            if (m.Id == "Cpu" || t.Field == Metric.CpuTemperature) t.Degrees = s.CpuTemperature;
            else if ((m.Id == "Gpu" || t.Field == Metric.GpuTemperature) && gpu != null) t.Degrees = gpu.Temperature;
            return t;
        }
    }
}
