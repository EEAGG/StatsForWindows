using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization.Json;
using System.Threading.Tasks;

namespace Stats.Monitoring
{
    // Only the compact snapshot is persisted. Never serialize a Reading, a full
    // process list, hardware identifiers, network interfaces or file paths.
    [Serializable]
    internal sealed class LoadSnapshot
    {
        [Serializable] internal sealed class Adapter
        {
            public string Name;
            public double? Load, Temp, Watts, Vram;
        }
        [Serializable] internal sealed class ProcessRow
        {
            public string Name;
            public int Pid;
            public double? Cpu, Ram;
        }
        [Serializable] internal sealed class Point
        {
            public double Age;
            public double? Cpu, Ram, Gpu;
        }
        public string Stamp, Reason;
        public double? Cpu, Temp, Ram, Used, Read, Write, Down, Up;
        public int Hold;
        public Adapter[] Cards;
        public ProcessRow[] Apps;
        public Point[] Trend;

        public LoadSnapshot(History history, string reason, int hold)
        {
            var s = history.Latest;
            Stamp = s.LocalTime.ToString("yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture);
            Reason = reason; Hold = hold;
            Cpu = s.Cpu; Temp = s.CpuTemperature; Ram = s.Memory; Used = s.RamUsed;
            Read = s.DiskRead; Write = s.DiskWrite; Down = s.Download; Up = s.Upload;
            Cards = s.Gpus.Select(g => new Adapter { Name = g.Model + " · " + g.Badge(s),
                Load = g.Load, Temp = g.Temperature, Watts = g.Watts, Vram = g.MemoryUsed }).ToArray();
            Apps = s.Apps.Where(a => a.Cpu > 0).OrderByDescending(a => a.Cpu).Take(5)
                .Union(s.Apps.Where(a => a.Ram > 0).OrderByDescending(a => a.Ram).Take(5))
                .Select(a => new ProcessRow { Name = a.Name, Pid = a.Id, Cpu = a.Cpu, Ram = a.Ram }).ToArray();
            var points = new List<Point>();
            for (int i = history.Frames.Count - 1; i >= 0 && points.Count < 32; i--)
            {
                var frame = history.Frames[i];
                if (s.Time - frame.Time > 30) break;
                points.Add(new Point { Age = s.Time - frame.Time, Cpu = frame.Get(Metric.Cpu, null),
                    Ram = frame.Get(Metric.Memory, null), Gpu = s.Gpus.Max(g => frame.Get(Metric.Gpu, g.Id)) });
                if (frame.BreakBefore) break;
            }
            points.Reverse();
            Trend = points.ToArray();
        }
    }

    internal sealed class LoadLog
    {
        readonly Dictionary<string, double> since = new Dictionary<string, double>();
        readonly Dictionary<string, double> last = new Dictionary<string, double>();
        readonly string path;
        internal readonly List<LoadSnapshot> Items = new List<LoadSnapshot>();
        internal volatile bool Failed;
        bool unreadable;
        Task pending;

        static DataContractJsonSerializer Serializer()
        {
            return new DataContractJsonSerializer(typeof(LoadSnapshot[]), new DataContractJsonSerializerSettings { MaxItemsInObjectGraph = 500000 });
        }
        internal LoadLog(string settingsPath)
        {
            path = settingsPath + ".load.json";
            if (!File.Exists(path)) return;
            try
            {
                using (var input = File.OpenRead(path))
                {
                    if (input.Length > 16 * 1024 * 1024) throw new InvalidDataException();
                    var data = (LoadSnapshot[])Serializer().ReadObject(input);
                    if (data == null || data.Length > Preferences.Counts.Max() || data.Any(x =>
                        x == null || x.Stamp == null || x.Reason == null || x.Cards == null || x.Apps == null || x.Trend == null ||
                        x.Apps.Length > 10 || x.Trend.Length > 32 || x.Cards.Any(c => c == null) || x.Apps.Any(a => a == null) || x.Trend.Any(t => t == null || !(t.Age >= 0 && t.Age <= 30))))
                        throw new InvalidDataException();
                    Items.AddRange(data);
                }
            }
            catch (Exception) { Failed = unreadable = true; }
        }

        internal void Reset() { since.Clear(); last.Clear(); }
        internal bool Capture(History history, Preferences prefs, bool gap)
        {
            if (gap || !prefs.RecordLoad) Reset();
            if (!prefs.RecordLoad || unreadable) return false;
            var s = history.Latest;
            var reasons = new List<string>();
            var active = new HashSet<string>();
            Action<string,string,double?,int> check = (key, label, value, limit) => {
                if (limit == 0 || !(value >= limit)) return;
                active.Add(key);
                if (!since.ContainsKey(key)) since[key] = s.Time;
                if (s.Time - since[key] < prefs.HoldSeconds ||
                    (last.ContainsKey(key) && s.Time - last[key] < 60)) return;
                last[key] = s.Time;
                reasons.Add(label + " ≥ " + limit + "%");
            };
            check("cpu", "CPU", s.Cpu, prefs.CpuLimit);
            check("ram", "RAM", s.Memory, prefs.RamLimit);
            foreach (var card in s.Gpus)
                check("gpu/" + card.Key, "GPU " + card.Badge(s), card.Load, prefs.GpuLimit);
            foreach (var key in since.Keys.Where(k => !active.Contains(k)).ToArray()) since.Remove(key);
            if (reasons.Count == 0) return false;
            Items.Insert(0, new LoadSnapshot(history, string.Join("   ·   ", reasons), prefs.HoldSeconds));
            Trim(prefs.KeepCount);
            Persist();
            return true;
        }
        bool Trim(int limit)
        {
            if (Items.Count <= limit) return false;
            Items.RemoveRange(limit, Items.Count - limit);
            return true;
        }
        internal void Limit(int count) { if (Trim(count)) Persist(); }
        internal void Clear()
        {
            Reset(); Items.Clear(); unreadable = false; Persist();
        }
        internal void Flush() { if (pending != null) pending.Wait(); }

        void Persist()
        {
            // Serialize immutable snapshots in order, away from the sampling and UI threads.
            var data = Items.ToArray();
            Action write = () => {
                string temp = path + ".tmp";
                try
                {
                    if (data.Length == 0) { File.Delete(temp); File.Delete(path); }
                    else
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(path));
                        using (var output = File.Create(temp)) Serializer().WriteObject(output, data);
                        if (File.Exists(path)) File.Replace(temp, path, null); else File.Move(temp, path);
                    }
                    Failed = false;
                }
                catch (Exception) { Failed = true; }
            };
            pending = pending == null || pending.IsCompleted ? Task.Run(write) :
                pending.ContinueWith(_ => write(), TaskScheduler.Default);
        }
    }
}
