using System;
using Stats.Monitoring;

namespace Stats.UI
{
    // Only the gallery opts into these samples. The taskbar, combined preview and
    // detail cards always observe the live History owned by the session.
    internal static class PresetSamples
    {
        internal static TileReadout Read(Module module, History samples)
        {
            if (module.Id == "Bluetooth")
                return module.Data == "Count" ? new TileReadout { Title = "BT", Value = "3" } :
                    new TileReadout { Title = "BT MIN", Level = 68, Value = "68%" };
            return TileReadout.Read(module, samples, DateTime.Now);
        }

        internal static History Create(Module module)
        {
            const double gb = 1073741824;
            double[] load = { 8, 28, 13, 24, 19, 43, 92, 58, 61, 24, 30, 15, 6, 32, 27, 65, 43, 55, 83, 27, 8, 13, 46, 26, 37 };
            var history = new History();
            for (int i = 0; i < load.Length; i++)
            {
                double cpu = load[i], gpu = load[(i + 7) % load.Length];
                var s = new Reading {
                    Time = i * module.Range / (load.Length - 1.0),
                    Cpu = cpu, CpuKernel = cpu * .27, CpuUser = cpu * .73, FrequencyMHz = 2400 + 24 * cpu,
                    CpuTemperature = 47 + cpu * .5, Cores = new double?[] { 75, 63, 11, 32, 52, 15, 9, 89, 48, 17, 34, 5, 8, 64, 27, 43 },
                    RamTotal = 32 * gb, RamAvailable = (15 - i * .15) * gb, Commit = 19 * gb, CommitLimit = 40 * gb,
                    DiskBusy = gpu, DiskRead = gpu * 300000, DiskWrite = cpu * 120000,
                    Download = cpu * 90000, Upload = gpu * 41000,
                    HasBattery = true, Charge = 56 + i, Power = L.T("电池供电")
                };
                s.Gpus.Add(new GraphicsCard { Id = "sample", Name = "NVIDIA GeForce RTX 4060", Vendor = 0x10de, Integrated = false, Load = gpu, MemoryTotal = 8 * gb, MemoryUsed = 4.5 * gb,
                    Temperature = 43 + gpu * .4, Watts = 35 + gpu });
                if (module.Id == "Gpu")
                {
                    s.Gpus.Add(new GraphicsCard { Id = "sample2", Name = "NVIDIA GeForce RTX 4060", Vendor = 0x10de, Integrated = false, Load = cpu, MemoryTotal = 8 * gb, MemoryUsed = 1.8 * gb,
                        Temperature = 39 + cpu * .4, Watts = 19 + cpu });
                    s.Gpus.Add(new GraphicsCard { Id = "sample3", Name = "AMD Radeon Graphics", Vendor = 0x1002, Integrated = true, Load = cpu * .25, MemoryTotal = gb, MemoryUsed = .12 * gb });
                }
                s.Volumes.Add(new Volume { Name = (module.Volume == "" ? "C" : module.Volume) + ":", Total = 512 * gb, Free = 182 * gb });
                s.Fans.Add(new FanSensor { Rpm = 900 + cpu * 12 });
                history.Add(s);
            }
            if (module.Id == "Memory")
            {
                history.Latest.Apps.Add(new AppUsage { Name = "Browser", Ram = 5 * gb });
                history.Latest.Apps.Add(new AppUsage { Name = "Editor", Ram = 3 * gb });
                history.Latest.Apps.Add(new AppUsage { Name = "Player", Ram = 2 * gb });
            }
            return history;
        }
    }
}
