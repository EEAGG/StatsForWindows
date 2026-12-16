using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Stats.Monitoring
{
    internal sealed partial class Nvidia
    {
        [DllImport(Library)] static extern int nvmlDeviceGetNumFans(IntPtr device, out uint count);
        [DllImport(Library)] static extern int nvmlDeviceGetMinMaxFanSpeed(IntPtr device, out uint min, out uint max);
        [DllImport(Library)] static extern int nvmlDeviceGetFanSpeed_v2(IntPtr device, uint index, out uint percent);
        [DllImport(Library)] static extern int nvmlDeviceGetFanControlPolicy_v2(IntPtr device, uint index, out uint policy);
        [DllImport(Library)] static extern int nvmlDeviceSetFanSpeed_v2(IntPtr device, uint index, uint percent);
        [DllImport(Library)] static extern int nvmlDeviceSetDefaultFanSpeed_v2(IntPtr device, uint index);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);
        [DllImport("kernel32.dll", ExactSpelling = true)] static extern IntPtr GetProcAddress(IntPtr module, string name);
        [StructLayout(LayoutKind.Sequential)] struct FanSpeedInfo { public uint Version, Index, Rpm; }
        [DllImport(Library)] static extern int nvmlDeviceGetFanSpeedRPM(IntPtr device, ref FanSpeedInfo speed);
        bool? manualSupported;
        bool rpmSupported;

        double? ReadFanRpm(IntPtr device, uint index)
        {
            if (!rpmSupported) return null;
            // NVML_STRUCT_VERSION(FanSpeedInfo, 1) packs the version and structure size.
            var speed = new FanSpeedInfo { Version = (1u << 24) | (uint)Marshal.SizeOf(typeof(FanSpeedInfo)), Index = index };
            if (nvmlDeviceGetFanSpeedRPM(device, ref speed) == 0 && speed.Rpm < 100000) return speed.Rpm;
            return null;
        }

        public void ReadFans(Reading sample, List<FanChannel> channels)
        {
            if (devices.Count == 0) return;
            if (!manualSupported.HasValue)
            {
                var module = GetModuleHandle(Library);
                rpmSupported = module != IntPtr.Zero && GetProcAddress(module, "nvmlDeviceGetFanSpeedRPM") != IntPtr.Zero;
                manualSupported = module != IntPtr.Zero && GetProcAddress(module, "nvmlDeviceSetFanSpeed_v2") != IntPtr.Zero &&
                    GetProcAddress(module, "nvmlDeviceSetDefaultFanSpeed_v2") != IntPtr.Zero;
            }
            try
            {
                for (int i = 0; i < devices.Count; i++)
                {
                    IntPtr device = devices[i];
                    uint count, min, max;
                    if (nvmlDeviceGetNumFans(device, out count) != 0 || count > 32) continue;
                    bool bounds = nvmlDeviceGetMinMaxFanSpeed(device, out min, out max) == 0 && min <= max && max <= 100;
                    for (uint j = 0; j < count; j++)
                    {
                        uint index = j, percent, policy;
                        if (nvmlDeviceGetFanSpeed_v2(device, index, out percent) != 0) continue;
                        bool readable = nvmlDeviceGetFanControlPolicy_v2(device, index, out policy) == 0;
                        var card = sample.Gpus[i];
                        var info = new FanSensor {
                            Id = card.Id + ":fan:" + j, GpuId = card.Id, Name = card.Label(sample) + L.T("  ·  风扇 ") + (j + 1), Hardware = card.Name,
                            Percent = percent, Rpm = ReadFanRpm(device, index), Temperature = card.Temperature, ExternalManual = readable && policy != 0,
                            Min = bounds ? Math.Max(40, (int)min) : 40, Max = bounds ? (int)max : 100,
                            CanControl = bounds && max >= 40 && readable && manualSupported.Value
                        };
                        channels.Add(new FanChannel { Info = info,
                            Set = value => VerifyFanMode(device, index, nvmlDeviceSetFanSpeed_v2(device, index, (uint)value), 1),
                            Reset = () => VerifyFanMode(device, index, nvmlDeviceSetDefaultFanSpeed_v2(device, index), 0) });
                    }
                }
            }
            catch (EntryPointNotFoundException) { manualSupported = false; }
        }
        static void VerifyFanMode(IntPtr device, uint index, int result, uint expected)
        {
            uint mode;
            bool read = nvmlDeviceGetFanControlPolicy_v2(device, index, out mode) == 0;
            if (read && mode == expected && (result == 0 || expected == 0)) return;
            if (result == 4) throw new InvalidOperationException(L.T("驱动拒绝访问，请检查管理员权限。"));
            if (result == 3) throw new InvalidOperationException(L.T("此驱动不支持该调速操作。"));
            throw new InvalidOperationException(L.T("无法确认 NVIDIA 风扇模式（NVML ") + result + "）。");
        }
    }
}
