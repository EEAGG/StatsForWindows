using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

namespace Stats.Monitoring
{
    // PDH's English API also works when Windows' performance counter names are localized.
    internal sealed class Counters : IDisposable
    {
        const uint DoubleFormat = 0x200 | 0x8000; // PDH_FMT_DOUBLE | PDH_FMT_NOCAP100
        const uint MoreData = 0x800007D2;
        IntPtr query;

        [StructLayout(LayoutKind.Sequential)]
        struct Value { public uint Status; public double Number; }
        [StructLayout(LayoutKind.Sequential)]
        struct Item { public IntPtr Name; public Value Value; }

        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        static extern uint PdhOpenQuery(string source, IntPtr user, out IntPtr handle);
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        static extern uint PdhAddEnglishCounter(IntPtr query, string path, IntPtr user, out IntPtr counter);
        [DllImport("pdh.dll")]
        static extern uint PdhCollectQueryData(IntPtr handle);
        [DllImport("pdh.dll")]
        static extern uint PdhCloseQuery(IntPtr handle);
        [DllImport("pdh.dll")]
        static extern uint PdhGetFormattedCounterValue(IntPtr counter, uint format, IntPtr type, out Value value);
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        static extern uint PdhGetFormattedCounterArray(IntPtr counter, uint format, ref int bytes, out int count, IntPtr items);

        public Counters()
        {
            if (PdhOpenQuery(null, IntPtr.Zero, out query) != 0) query = IntPtr.Zero;
        }

        public IntPtr Add(string path)
        {
            IntPtr handle;
            if (query == IntPtr.Zero || PdhAddEnglishCounter(query, path, IntPtr.Zero, out handle) != 0)
                return IntPtr.Zero;
            return handle;
        }

        public bool Collect() { return query != IntPtr.Zero && PdhCollectQueryData(query) == 0; }

        public static double? Get(IntPtr counter)
        {
            Value data;
            if (counter == IntPtr.Zero || PdhGetFormattedCounterValue(counter, DoubleFormat, IntPtr.Zero, out data) != 0)
                return null;
            return Valid(data) ? data.Number : (double?)null;
        }

        static bool Valid(Value value)
        {
            return value.Status <= 1 && !double.IsInfinity(value.Number) && !double.IsNaN(value.Number);
        }

        public static Dictionary<string, double> Items(IntPtr counter, bool numberInstances = false)
        {
            var result = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            var occurrences = numberInstances ? new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase) : null;
            if (counter == IntPtr.Zero) return result;
            int bytes = 0, count;
            if (PdhGetFormattedCounterArray(counter, DoubleFormat, ref bytes, out count, IntPtr.Zero) != MoreData || bytes <= 0)
                return result;
            IntPtr buffer = Marshal.AllocHGlobal(bytes);
            try
            {
                if (PdhGetFormattedCounterArray(counter, DoubleFormat, ref bytes, out count, buffer) != 0) return result;
                int stride = Marshal.SizeOf(typeof(Item));
                for (int i = 0; i < count; i++)
                {
                    var item = (Item)Marshal.PtrToStructure(IntPtr.Add(buffer, i * stride), typeof(Item));
                    if (item.Name == IntPtr.Zero) continue;
                    string name = Marshal.PtrToStringUni(item.Name);
                    // Some Windows builds omit the #N suffix on duplicate PDH instances.
                    // Count invalid entries too to keep PID, CPU and RAM arrays aligned.
                    if (numberInstances)
                    {
                        int n;
                        occurrences.TryGetValue(name, out n);
                        occurrences[name] = n + 1;
                        if (n > 0) name += "#" + n;
                    }
                    if (Valid(item.Value)) result[name] = item.Value.Number;
                }
                return result;
            }
            finally { Marshal.FreeHGlobal(buffer); }
        }

        public void Dispose()
        {
            if (query != IntPtr.Zero) PdhCloseQuery(query);
            query = IntPtr.Zero;
        }
    }

    internal sealed class SystemCounters : IDisposable
    {
        readonly Counters query = new Counters();
        readonly IntPtr read, write, idle, cores, frequency, performance;
        readonly int baseMHz;

        public SystemCounters(int mhz)
        {
            baseMHz = mhz;
            read = query.Add(@"\PhysicalDisk(_Total)\Disk Read Bytes/sec");
            write = query.Add(@"\PhysicalDisk(_Total)\Disk Write Bytes/sec");
            idle = query.Add(@"\PhysicalDisk(_Total)\% Idle Time");
            cores = query.Add(@"\Processor Information(*)\% Processor Time");
            frequency = query.Add(@"\Processor Information(_Total)\Processor Frequency");
            performance = query.Add(@"\Processor Information(_Total)\% Processor Performance");
        }

        public void Read(Reading sample)
        {
            if (!query.Collect()) return;
            sample.DiskRead = Counters.Get(read);
            sample.DiskWrite = Counters.Get(write);
            double? diskIdle = Counters.Get(idle);
            if (diskIdle.HasValue) sample.DiskBusy = Measures.Clamp(100 - diskIdle.Value);
            double? speed = Counters.Get(performance);
            sample.FrequencyMHz = baseMHz > 0 && speed > 0 ? baseMHz * speed / 100 : Counters.Get(frequency);
            var values = Counters.Items(cores);
            double aggregate;
            if (Environment.ProcessorCount > 64 && values.TryGetValue("_Total", out aggregate)) sample.Cpu = Measures.Clamp(aggregate);
            sample.Cores = values.Where(p => !p.Key.Contains("_"))
                .OrderBy(p => p.Key.Split(',').First().PadLeft(4, '0'))
                .ThenBy(p => p.Key.Split(',').Last().PadLeft(4, '0'))
                .Select(p => (double?)Measures.Clamp(p.Value)).ToArray();
        }
        public void Dispose() { query.Dispose(); }
    }

    // This heavier query only runs while a view showing processes is open.
    internal sealed class ProcessCounters : IDisposable
    {
        readonly Counters query = new Counters();
        readonly IntPtr cpu, ram, pid;
        Dictionary<string, double> lastPids;
        public ProcessCounters()
        {
            pid = query.Add(@"\Process(*)\ID Process");
            cpu = query.Add(@"\Process(*)\% Processor Time");
            ram = query.Add(@"\Process(*)\Working Set - Private");
        }

        public List<AppUsage> Read()
        {
            var apps = new List<AppUsage>();
            if (!query.Collect()) return apps;
            var ids = Counters.Items(pid, true);
            var times = Counters.Items(cpu, true);
            var sizes = Counters.Items(ram, true);
            foreach (var pair in ids)
            {
                if (pair.Value <= 0 || pair.Key == "_Total") continue;
                double old, percent, memory;
                string name = pair.Key;
                int number = name.LastIndexOf('#');
                int ignored;
                if (number > 0 && int.TryParse(name.Substring(number + 1), out ignored)) name = name.Substring(0, number);
                var app = new AppUsage { Name = name, Id = (int)pair.Value };
                // Process#N instance numbers can be reused when a sibling exits.
                if (lastPids != null && lastPids.TryGetValue(pair.Key, out old) && old == pair.Value && times.TryGetValue(pair.Key, out percent))
                    app.Cpu = Measures.Clamp(percent / Environment.ProcessorCount);
                if (sizes.TryGetValue(pair.Key, out memory)) app.Ram = memory;
                if (app.Cpu.HasValue || app.Ram.HasValue) apps.Add(app);
            }
            lastPids = ids;
            return apps;
        }
        public void Dispose() { query.Dispose(); }
    }
}

