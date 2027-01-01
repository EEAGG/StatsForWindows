using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.Win32;

namespace Stats
{
    internal enum TileStyle { Compact, Value, Graph, Ring, Bar, Cores, Device, Heat, Pie, Dial, Activity, Twin, Analog, GpuPair, GpuRings }
    internal enum TrayStyle { Meter, Plain, Accent }

    // The order here is also the default priority when taskbar space is scarce.
    internal sealed class Module
    {
        public readonly string Id, Color;
        readonly string nameKey;
        public string Name { get { return L.T(nameKey); } }
        public bool Enabled;
        public TileStyle Style;
        public string Data, Accent, Volume = "";
        public int Refresh, Range = 60, Rows = 4, RankingRefresh;
        public bool WithValue;
        public int GraphWidth = 48, CoreLimit = 16;
        public GpuOptions Cards;
        public static readonly int[] GraphWidths = { 32, 48, 72 };
        public static readonly int[] CoreLimits = { 8, 16, 32 };
        public bool Precise, Bits, Invert, Seconds, Details = true, Timeline = true;
        public static readonly string[] Palette = { "Mint", "Blue", "Lavender", "Gold", "Coral" };
        public static readonly int[] Intervals = { 0, 2, 5, 10 };
        public static readonly int[] Ranges = { 60, 300, 900 };
        public static readonly int[] RowCounts = { 0, 4, 6, 8 };
        // Stable identifiers, independent of display language or option order.
        static readonly Dictionary<string, string[]> Fields = new Dictionary<string, string[]> {
            { "Cpu", new[] { "Load", "User", "Kernel", "Clock", "CpuTemp" } },
            { "Memory", new[] { "Load", "Used", "Free", "Commit" } },
            { "Gpu", new[] { "Load", "Vram", "GpuTemp", "Watts" } },
            { "Cooling", new[] { "Auto", "CpuTemp", "GpuTemp", "Rpm" } },
            { "Disk", new[] { "Load", "Free", "Used", "Busy", "IO" } },
            { "Network", new[] { "Both", "Down", "Up" } },
            { "Power", new[] { "Charge", "Supply", "Watts" } },
            { "Bluetooth", new[] { "Low", "Count" } },
            { "Clock", new[] { "Date", "Weekday", "Time" } },
            { "Overview", new[] { "CpuRam", "CpuGpu", "GpuRam" } }
        };
        public string[] Choices { get { return Fields[Id]; } }
        public string Tint { get { return Accent ?? Color; } }
        public bool HasTimeline { get { return Id != "Clock" && Id != "Bluetooth" && Id != "Overview"; } }
        public bool SupportsGraph { get { return HasTimeline && Data != "Supply"; } }
        public bool IsGraph { get { return Style == TileStyle.Graph || Style == TileStyle.Activity; } }
        public bool IsGraphic { get { return Style != TileStyle.Compact && Style != TileStyle.Value; } }
        public bool CanPin { get { return IsGraphic && Style != TileStyle.GpuPair; } }
        public bool CpuLoad { get { return Id == "Cpu" && Data == "Load"; } }
        public bool Capacity { get { return Id == "Disk" && Data != "Busy" && Data != "IO"; } }
        public bool CanGauge { get { return Data == "Load" || Data == "User" || Data == "Kernel" || Data == "Commit" ||
            Data == "Used" || Data == "Free" || Data == "Vram" || Data == "Busy" || Data == "Charge" || Data == "Low"; } }
        public bool CanRound { get { return Data == "Load" || Data == "User" || Data == "Kernel" || Data == "Commit" ||
            Data == "Auto" || Data == "CpuTemp" || Data == "GpuTemp" || Data == "Vram" || Data == "Busy" || Data == "Watts"; } }
        public IEnumerable<TileStyle> Styles
        {
            get
            {
                yield return TileStyle.Compact; yield return TileStyle.Value;
                if (Id == "Gpu") yield return TileStyle.GpuPair;
                if (CanGauge) yield return TileStyle.Device;
                if (CpuLoad) { yield return TileStyle.Cores; yield return TileStyle.Heat; }
                if (SupportsGraph) yield return TileStyle.Graph;
                if (Id == "Gpu" && Data == "Load") yield return TileStyle.GpuRings;
                if (CanGauge)
                {
                    yield return TileStyle.Bar;
                    yield return TileStyle.Ring;
                    yield return TileStyle.Pie;
                    yield return TileStyle.Dial;
                }
                else if (SupportsGraph) yield return TileStyle.Activity;
                if (Id == "Overview") yield return TileStyle.Twin;
                if (Id == "Clock") yield return TileStyle.Analog;
            }
        }
        public Module Copy() { return (Module)MemberwiseClone(); }
        public void SelectData(string key)
        {
            if (Choices.Contains(key)) Data = key;
            if (!Styles.Contains(Style)) Style = TileStyle.Compact;
        }
        Module(string id, string name, string color, bool enabled = true, TileStyle style = TileStyle.Value)
        {
            Id = id; nameKey = name; Color = color; Enabled = enabled; Style = style; Data = Choices[0];
            if (id == "Gpu") Cards = new GpuOptions();
        }
        public static List<Module> Defaults()
        {
            return new List<Module> {
                new Module("Cpu", "处理器", "Mint", true, TileStyle.Cores), new Module("Memory", "内存", "Lavender", true, TileStyle.Device),
                new Module("Gpu", "显卡", "Blue", true, TileStyle.Graph), new Module("Cooling", "温度与风扇", "Gold"),
                new Module("Disk", "磁盘", "Coral", true, TileStyle.Ring), new Module("Network", "网络", "Blue", true, TileStyle.Compact),
                new Module("Overview", "组合总览", "Mint", false, TileStyle.Twin),
                new Module("Power", "电源与电池", "Mint", false), new Module("Bluetooth", "蓝牙", "Blue", false),
                new Module("Clock", "时钟与日历", "Lavender", false) };
        }
        public override string ToString()
        {
            return string.Join(":", Id, Enabled ? "1" : "0", Style, Data, Accent, Refresh, Range, Rows, RankingRefresh,
                Precise, Bits, Invert, Seconds, Details, Timeline, Volume, WithValue, GraphWidth, CoreLimit) +
                (Cards == null ? "" : ":" + Cards);
        }
        static int ReadChoice(string[] parts, int index, int[] options, int fallback)
        {
            int parsed;
            return index < parts.Length && int.TryParse(parts[index], out parsed) && options.Contains(parsed) ? parsed : fallback;
        }
        public static List<Module> Parse(string value)
        {
            var rest = Defaults();
            var list = new List<Module>();
            foreach (string entry in value.Split(','))
            {
                var parts = entry.Split(':');
                var item = rest.FirstOrDefault(m => m.Id == parts[0]);
                if (item == null || parts.Length < 3 || (parts[1] != "1" && parts[1] != "0")) continue;
                item.Enabled = parts[1] == "1";
                if (parts.Length > 3) item.SelectData(parts[3]);
                if (parts[2] == "Icon") item.Style = TileStyle.Compact;
                else foreach (var style in item.Styles) if (parts[2] == style.ToString()) item.Style = style;
                if (parts.Length > 4 && Palette.Contains(parts[4])) item.Accent = parts[4];
                item.Refresh = ReadChoice(parts, 5, Intervals, 0);
                item.Range = ReadChoice(parts, 6, Ranges, 60);
                item.Rows = ReadChoice(parts, 7, RowCounts, 4);
                item.RankingRefresh = ReadChoice(parts, 8, Intervals, 0);
                item.Precise = parts.ElementAtOrDefault(9) == "True";
                item.Bits = parts.ElementAtOrDefault(10) == "True";
                item.Invert = parts.ElementAtOrDefault(11) == "True";
                item.Seconds = parts.ElementAtOrDefault(12) == "True";
                item.Details = parts.ElementAtOrDefault(13) != "False";
                item.Timeline = parts.ElementAtOrDefault(14) != "False";
                if (parts.Length > 15 && parts[15].Length == 1 && parts[15][0] >= 'A' && parts[15][0] <= 'Z') item.Volume = parts[15];
                item.WithValue = parts.ElementAtOrDefault(16) == "True";
                item.GraphWidth = ReadChoice(parts, 17, GraphWidths, 48);
                item.CoreLimit = ReadChoice(parts, 18, CoreLimits, 16);
                if (item.Cards != null) item.Cards = GpuOptions.Parse(parts.ElementAtOrDefault(19));
                rest.Remove(item); list.Add(item);
            }
            list.AddRange(rest);
            return list.Any(m => m.Enabled) ? list : Defaults();
        }
    }

    internal sealed class Preferences
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string LaunchName = "StatsForWindows";
        public static string FileName { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "StatsForWindows", "preferences.ini"); } }
        public int Interval = 1, Range = 60;
        public string Language = "auto";
        public bool WebEnabled;
        public string WebIp = "127.0.0.1";
        public int WebPort = 8765;
        public bool AutoCheck = true;
        public string Notified;
        public string Tray = "Cpu", GpuId;
        public TrayStyle Badge;
        public bool ToTray = true, StartHidden, Lite;
        public bool Monochrome, TaskbarLeft;
        public bool RecordLoad;
        public int CpuLimit = 90, RamLimit = 90, GpuLimit = 90, HoldSeconds = 5, KeepCount = 100;
        public static readonly int[] Limits = { 0, 50, 70, 80, 85, 90, 95, 99 };
        public static readonly int[] Delays = { 0, 5, 15, 30 };
        public static readonly int[] Counts = { 30, 100, 300 };
        static int Choice(string text, int[] values, int fallback)
        {
            int n;
            return int.TryParse(text, out n) && values.Contains(n) ? n : fallback;
        }
        public List<Module> Modules = Module.Defaults();
        public Module Find(string id) { return Modules.First(m => m.Id == id); }

        public static Preferences Read(string path)
        {
            var p = new Preferences();
            try
            {
                if (!File.Exists(path)) return p;
                foreach (string line in File.ReadLines(path))
                {
                    string[] pair = line.Split(new[] { '=' }, 2);
                    if (pair.Length != 2) continue;
                    string value = pair[1];
                    switch (pair[0])
                    {
                        case "WebDetailsEnabled": p.WebEnabled = value == "True"; break;
                        case "WebIp": p.WebIp = value; break;
                        case "WebPort": int.TryParse(value, out p.WebPort); break;
                        case "AutoCheck": p.AutoCheck = value != "False"; break;
                        case "Notified": p.Notified = value; break;
                        case "Language": if (L.Options.Contains(value)) p.Language = value; break;
                        case "Interval": if (value == "1" || value == "2" || value == "5") p.Interval = int.Parse(value); break;
                        case "Range": if (value == "60" || value == "300" || value == "900") p.Range = int.Parse(value); break;
                        case "Tray": if (value == "Memory" || value == "Gpu" || value == "Cpu" || value == "Logo") p.Tray = value; break;
                        case "Badge": if (value == "Plain") p.Badge = TrayStyle.Plain; else if (value == "Accent") p.Badge = TrayStyle.Accent; break;
                        case "Lite": p.Lite = value == "True"; break;
                        case "Modules": p.Modules = Module.Parse(value); break;
                        case "TaskbarLeft": p.TaskbarLeft = value == "True"; break;
                        case "RecordLoad": p.RecordLoad = value == "True"; break;
                        case "CpuLimit": p.CpuLimit = Choice(value, Limits, p.CpuLimit); break;
                        case "RamLimit": p.RamLimit = Choice(value, Limits, p.RamLimit); break;
                        case "GpuLimit": p.GpuLimit = Choice(value, Limits, p.GpuLimit); break;
                        case "HoldSeconds": p.HoldSeconds = Choice(value, Delays, p.HoldSeconds); break;
                        case "KeepCount": p.KeepCount = Choice(value, Counts, p.KeepCount); break;
                        case "Monochrome": p.Monochrome = value == "True"; break;
                        case "GpuId": p.GpuId = value; break;
                        case "ToTray": p.ToTray = value != "False"; break;
                        case "StartHidden": p.StartHidden = value == "True"; break;
                    }
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            if (!Dashboard.Valid(p.WebIp, p.WebPort)) { p.WebEnabled = false; p.WebIp = "127.0.0.1"; p.WebPort = 8765; }
            return p;
        }
        public void Save(string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp = path + ".tmp";
            File.WriteAllLines(temp, new[] { "WebIp=" + WebIp, "WebPort=" + WebPort, "WebDetailsEnabled=" + WebEnabled, "AutoCheck=" + AutoCheck, "Notified=" + Notified, "Language=" + Language, "Interval=" + Interval, "Range=" + Range, "Tray=" + Tray,
                "GpuId=" + GpuId, "ToTray=" + ToTray, "StartHidden=" + StartHidden, "Lite=" + Lite,
                "TaskbarLeft=" + TaskbarLeft, "RecordLoad=" + RecordLoad, "CpuLimit=" + CpuLimit, "RamLimit=" + RamLimit,
                "GpuLimit=" + GpuLimit, "HoldSeconds=" + HoldSeconds, "KeepCount=" + KeepCount,
                "Modules=" + string.Join(",", Modules), "Monochrome=" + Monochrome, "Badge=" + Badge });
            if (File.Exists(path)) File.Replace(temp, path, null); else File.Move(temp, path);
        }
        public static bool LaunchAtLogin
        {
            get { return Registry.GetValue(@"HKEY_CURRENT_USER\" + RunKey, LaunchName, null) != null; }
            set
            {
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (value) key.SetValue(LaunchName, "\"" + Assembly.GetExecutingAssembly().Location + "\" --tray");
                    else key.DeleteValue(LaunchName, false);
                }
            }
        }
    }
}
