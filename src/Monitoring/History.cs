using System;
using System.Collections.Generic;
using System.Linq;

namespace Stats.Monitoring
{
    internal enum Metric { Cpu, User, Kernel, Frequency, Memory, MemoryUsed, Available, Commit, Disk, DiskUsed,
        DiskBytes, DiskFree, Read, Write, Download, Upload, Charge, CpuTemperature, FanRpm, Gpu, GpuTemperature, Vram, Watts }

    // Retain only graph data; never keep process lists or interface details in history.
    internal sealed class Frame
    {
        public readonly double Time;
        public readonly DateTime Stamp;
        public readonly bool BreakBefore;
        readonly double?[] values;
        readonly Dictionary<string, double?[]> gpus;
        readonly List<Volume> volumes;

        public Frame(Reading s, bool gap)
        {
            Time = s.Time;
            Stamp = s.LocalTime;
            BreakBefore = gap;
            values = new double?[(int)Metric.Gpu];
            values[(int)Metric.Cpu] = s.Cpu;
            values[(int)Metric.User] = s.CpuUser;
            values[(int)Metric.Kernel] = s.CpuKernel;
            values[(int)Metric.Frequency] = s.FrequencyMHz;
            values[(int)Metric.CpuTemperature] = s.CpuTemperature;
            values[(int)Metric.FanRpm] = s.Fans.Max(f => f.Rpm);
            values[(int)Metric.Memory] = s.Memory;
            values[(int)Metric.MemoryUsed] = s.RamUsed;
            values[(int)Metric.Available] = s.RamAvailable;
            if (s.CommitLimit > 0) values[(int)Metric.Commit] = 100 * s.Commit / s.CommitLimit;
            // Sampler replaces the entire volume snapshot on refresh, never mutates it.
            volumes = s.Volumes;
            values[(int)Metric.Disk] = s.DiskBusy;
            values[(int)Metric.DiskUsed] = s.Disk;
            values[(int)Metric.DiskBytes] = s.DiskUsed;
            values[(int)Metric.DiskFree] = s.DiskCapacity - s.DiskUsed;
            values[(int)Metric.Read] = s.DiskRead;
            values[(int)Metric.Write] = s.DiskWrite;
            values[(int)Metric.Download] = s.Download;
            values[(int)Metric.Upload] = s.Upload;
            values[(int)Metric.Charge] = s.Charge;
            gpus = new Dictionary<string, double?[]>();
            foreach (var gpu in s.Gpus) gpus[gpu.Id] = new double?[] { gpu.Load, gpu.Temperature,
                gpu.MemoryTotal > 0 ? 100 * gpu.MemoryUsed / gpu.MemoryTotal : null, gpu.Watts };
        }

        public double? Get(Metric metric, string card, string volume = null)
        {
            if (metric >= Metric.Gpu)
            {
                double?[] gpu;
                return card != null && gpus.TryGetValue(card, out gpu) ? gpu[metric - Metric.Gpu] : null;
            }
            if (!string.IsNullOrEmpty(volume) && (metric == Metric.DiskUsed || metric == Metric.DiskFree || metric == Metric.DiskBytes))
            {
                var v = volumes.FirstOrDefault(d => d.Name != null && string.Equals(d.Name.TrimEnd(':'), volume.TrimEnd(':'), StringComparison.OrdinalIgnoreCase));
                if (v == null || v.Total <= 0) return null;
                return metric == Metric.DiskUsed ? v.Percent : metric == Metric.DiskFree ? v.Free : v.Used;
            }
            return values[(int)metric];
        }
    }

    internal sealed class History
    {
        internal readonly List<Frame> Frames = new List<Frame>();
        internal int Range = 60;
        internal string CardId;
        public Reading Latest { get; private set; }
        public GraphicsCard Gpu { get { return Latest == null ? null : Latest.Card(CardId); } }
        public void Add(Reading sample, bool gap = false)
        {
            Latest = sample;
            var gpu = Gpu;
            CardId = gpu == null ? null : gpu.Id;
            Frames.Add(new Frame(sample, gap));
            Frames.RemoveAll(f => f.Time < sample.Time - 905);
        }
        public double? Get(Frame frame, Metric metric) { return frame.Get(metric, CardId); }
        public double? Peak(Metric metric, int? range = null)
        {
            return Frames.Where(f => f.Time >= Latest.Time - (range ?? Range)).Max(f => Get(f, metric));
        }
    }
}
