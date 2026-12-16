using System;
using System.Collections.Generic;
using System.Management;

namespace Stats.Monitoring
{
    // Read the firmware inventory once on the sampling thread, outside the polling loop.
    internal sealed class HardwareProfile
    {
        internal string Board, Bios, Processor;
        internal readonly List<string> Drives = new List<string>();
        internal readonly List<string[]> Modules = new List<string[]>();
        internal HardwareProfile(bool scan = true)
        {
            if (!scan) return;
            Query("Manufacturer,Product FROM Win32_BaseBoard", r => Board = r["Manufacturer"] + "  " + r["Product"]);
            Query("SMBIOSBIOSVersion FROM Win32_BIOS", r => Bios = Convert.ToString(r["SMBIOSBIOSVersion"]));
            Query("NumberOfCores,NumberOfLogicalProcessors FROM Win32_Processor", r => Processor = r["NumberOfCores"] + L.T(" 核 / ") + r["NumberOfLogicalProcessors"] + L.T(" 线程"));
            Query("Model,Size FROM Win32_DiskDrive", r => Drives.Add(r["Model"] + "   ·   " + Display.Bytes(Convert.ToDouble(r["Size"]))));
            Query("BankLabel,DeviceLocator,Capacity,Manufacturer,PartNumber,ConfiguredClockSpeed,SMBIOSMemoryType FROM Win32_PhysicalMemory", r =>
            {
                int type = Convert.ToInt32(r["SMBIOSMemoryType"]);
                string kind = type == 34 ? "DDR5" : type == 26 ? "DDR4" : type == 24 ? "DDR3" : type == 35 ? "LPDDR5" : type == 30 ? "LPDDR4" : "";
                int speed = Convert.ToInt32(r["ConfiguredClockSpeed"]);
                Modules.Add(new[] { (r["BankLabel"] + "   " + r["DeviceLocator"]).Trim(),
                    (r["Manufacturer"] + "   " + r["PartNumber"]).Trim(), Display.Bytes(Convert.ToDouble(r["Capacity"])),
                    kind + (speed > 0 ? "   " + speed + " MT/s" : "") });
            });
        }

        static void Query(string fields, Action<ManagementObject> read)
        {
            try
            {
                using (var query = new ManagementObjectSearcher("SELECT " + fields))
                {
                    query.Options.Timeout = TimeSpan.FromSeconds(2);
                    using (var rows = query.Get())
                        foreach (ManagementObject row in rows) using (row) read(row);
                }
            }
            catch (Exception) { /* Optional firmware data may be unavailable. */ }
        }
    }
}
