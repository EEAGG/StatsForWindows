using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace Stats.Monitoring
{
    internal sealed class Sampler : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)]
        struct PerformanceInfo
        {
            public uint Size;
            public UIntPtr Committed, Limit, Peak, Total, Available, Cache, Kernel, Paged, Nonpaged, PageSize;
            public int Handles, Processes, Threads;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct PowerStatus
        {
            public byte Line, Flags, Percent, Saving;
            public int Remaining, Lifetime;
        }
        [DllImport("psapi.dll")] static extern bool GetPerformanceInfo(out PerformanceInfo data, int size);
        [DllImport("kernel32.dll")] static extern bool GetSystemPowerStatus(out PowerStatus data);
        [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
        [DllImport("kernel32.dll")] static extern ulong GetTickCount64();

        readonly NetworkMeter network = new NetworkMeter();
        readonly SystemCounters counters;
        readonly GraphicsMeter graphics;
        readonly HardwareSensors hardware;
        internal readonly FanRegulator Fans = new FanRegulator();
        readonly string cpuName;
        readonly HardwareProfile profile = new HardwareProfile();
        ProcessCounters processes;
        List<AppUsage> lastApps;
        double appsTime;
        List<Volume> volumes = new List<Volume>();
        long lastIdle, lastKernel, lastUser;
        double refreshVolumes;

        public Sampler()
        {
            const string key = @"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0";
            cpuName = ((string)Registry.GetValue(key, "ProcessorNameString", L.T("处理器")) ?? L.T("处理器")).Trim();
            int mhz = Convert.ToInt32(Registry.GetValue(key, "~MHz", 0));
            counters = new SystemCounters(mhz);
            graphics = new GraphicsMeter();
            hardware = new HardwareSensors();
        }

        public static double Now { get { return (double)Stopwatch.GetTimestamp() / Stopwatch.Frequency; } }

        bool baseline;
        public void ResetBaseline()
        {
            baseline = true;
            lastKernel = 0;
            network.ResetBaseline();
            ClearProcesses();
        }

        void ClearProcesses()
        {
            if (processes != null) { processes.Dispose(); processes = null; }
            lastApps = null;
        }

        public Reading Sample(bool includeProcesses, FanCommand command = null, Func<bool> cancelled = null, int rankingSeconds = 0)
        {
            var sample = new Reading { Time = Now, LocalTime = DateTime.Now, CpuName = cpuName, Profile = profile,
                Uptime = TimeSpan.FromMilliseconds(GetTickCount64()) };
            long idle, kernel, user;
            if (GetSystemTimes(out idle, out kernel, out user))
            {
                if (lastKernel != 0) Measures.CpuTimes(sample, idle - lastIdle, kernel - lastKernel, user - lastUser);
                lastIdle = idle; lastKernel = kernel; lastUser = user;
            }
            ReadMemory(sample);
            ReadPower(sample);
            if (sample.Time >= refreshVolumes)
            {
                volumes = ReadVolumes();
                refreshVolumes = sample.Time + 10;
            }
            sample.Volumes = volumes;
            counters.Read(sample);
            network.Read(sample);
            if (includeProcesses)
            {
                if (processes == null) processes = new ProcessCounters();
                // PDH needs two samples for the first CPU rate. Never defer that second read.
                if (lastApps == null || sample.Time - appsTime >= rankingSeconds - .05 || !lastApps.Any(a => a.Cpu.HasValue))
                {
                    lastApps = processes.Read();
                    appsTime = sample.Time;
                }
                sample.Apps = lastApps;
            }
            else ClearProcesses();
            graphics.Read(sample);
            var channels = new List<FanChannel>();
            hardware.Read(sample, channels);
            graphics.ReadFans(sample, channels);
            Fans.Update(channels, sample, command, Now, cancelled != null && cancelled());
            if (baseline)
            {
                // The first PDH rate after a gap includes the paused period. Discard that delta.
                sample.DiskRead = sample.DiskWrite = sample.DiskBusy = null;
                sample.Cores = new double?[0];
                foreach (var gpu in sample.Gpus.Where(g => g.Source == "Windows WDDM")) gpu.Load = null;
                baseline = false;
            }
            return sample;
        }

        static void ReadMemory(Reading sample)
        {
            PerformanceInfo data;
            if (!GetPerformanceInfo(out data, Marshal.SizeOf(typeof(PerformanceInfo)))) return;
            double page = data.PageSize.ToUInt64();
            sample.RamTotal = data.Total.ToUInt64() * page;
            sample.RamAvailable = data.Available.ToUInt64() * page;
            sample.Cache = data.Cache.ToUInt64() * page;
            sample.Commit = data.Committed.ToUInt64() * page;
            sample.CommitLimit = data.Limit.ToUInt64() * page;
            sample.Processes = data.Processes;
            sample.Threads = data.Threads;
            sample.Handles = data.Handles;
        }

        static void ReadPower(Reading sample)
        {
            PowerStatus power;
            if (!GetSystemPowerStatus(out power)) return;
            sample.Power = power.Line == 1 ? L.T("交流电源") : power.Line == 0 ? L.T("电池供电") : L.T("未知电源");
            sample.HasBattery = power.Flags == 255 ? power.Percent <= 100 : (power.Flags & 128) == 0;
            if (sample.HasBattery && power.Percent <= 100) sample.Charge = power.Percent;
            sample.Charging = sample.HasBattery && power.Flags != 255 && (power.Flags & 8) != 0;
            sample.Saving = power.Saving == 1;
            if (power.Remaining >= 0) sample.RemainingSeconds = power.Remaining;
        }

        static List<Volume> ReadVolumes()
        {
            var list = new List<Volume>();
            foreach (var disk in DriveInfo.GetDrives())
            {
                try
                {
                    if (disk.DriveType != DriveType.Fixed || !disk.IsReady || disk.TotalSize <= 0) continue;
                    list.Add(new Volume { Name = disk.Name.TrimEnd('\\'), Format = disk.DriveFormat,
                        Total = disk.TotalSize, Free = disk.TotalFreeSpace });
                }
                catch (IOException) { } // e.g. volume went offline
                catch (UnauthorizedAccessException) { } // e.g. locked BitLocker volume
            }
            return list;
        }

        public void Dispose()
        {
            for (int i = 0; i < 3 && Fans.Active; i++) Fans.RestoreAll(L.T("（程序退出）"));
            hardware.Dispose();
            counters.Dispose();
            graphics.Dispose();
            if (processes != null) processes.Dispose();
        }
    }
}
