using System;
using System.Collections.Generic;
using System.Linq;

namespace Stats.Monitoring
{
    // Only immutable-by-convention snapshots cross the dispatcher boundary. Native handles and
    // control delegates stay on the sampler thread, even when the UI changes devices.
    internal sealed class FanSensor
    {
        internal string Category
        {
            get
            {
                string key = ((Name ?? "") + " " + Hardware).ToLowerInvariant();
                if (GpuId != null) return L.T("显卡");
                if (key.Contains("pump") || key.Contains("水泵")) return L.T("水泵");
                if (key.Contains("cpu") || key.Contains("处理器")) return L.T("CPU 风扇");
                if (key.Contains("aio") || key.Contains("kraken") || key.Contains("radiator")) return L.T("水冷");
                if (key.Contains("chassis") || key.Contains("cha_fan") || key.Contains("system fan") || key.Contains("sys_fan")) return L.T("机箱");
                return L.T("其他通道");
            }
        }
        public string Id, Name, Hardware, GpuId;
        public double? Rpm, Percent, Temperature;
        public int Min, Max;
        public bool ExternalManual, CanControl, RestorePending, RestoreRequested;
        public int? Target;
        public int SecondsLeft;
        public int Limit { get { return GpuId == null ? 85 : 78; } }
        public bool SafeToSet { get { return CanControl && !ExternalManual && !RestorePending && !RestoreRequested && Temperature > 1 && Temperature < Limit; } }
    }

    internal sealed class FanChannel
    {
        public FanSensor Info;
        public Action<int> Set;
        public Action Reset;
    }

    internal sealed class FanCommand
    {
        public string Id;
        public int? Percent; // null restores only a channel Stats took over
        public double IssuedAt;
    }

    internal sealed class FanRegulator
    {
        sealed class Lease
        {
            public FanChannel Channel;
            public int Target;
            public double Until;
            public bool Releasing;
        }
        readonly Dictionary<string, Lease> owned = new Dictionary<string, Lease>();
        public bool Active { get { return owned.Count > 0; } }
        public Action<string> Notify;
        void Report(string message) { if (Notify != null) Notify(message); }

        bool Release(string id, string reason)
        {
            Lease entry;
            if (!owned.TryGetValue(id, out entry)) return true;
            bool retry = entry.Releasing;
            entry.Releasing = true;
            try
            {
                entry.Channel.Reset();
                owned.Remove(id);
                Report(entry.Channel.Info.Name + L.T(" 已请求恢复自动控制") + reason);
                return true;
            }
            catch (Exception ex)
            {
                // Keep the original handle for retries even if the sensor disappears.
                if (!retry) Report(entry.Channel.Info.Name + L.T(" 恢复失败，正在重试。请检查散热或重启电脑。") + ex.Message);
                return false;
            }
        }
        public void RestoreAll(string reason)
        {
            foreach (var id in owned.Keys.ToArray()) Release(id, reason);
        }
        public void Update(List<FanChannel> channels, Reading sample, FanCommand command, double? controlTime = null, bool cancelled = false)
        {
            double now = controlTime ?? sample.Time;
            bool stale = now - sample.Time > 3;
            if (cancelled || stale)
            {
                if (command != null && command.Percent.HasValue && !cancelled) Report(L.T("采集耗时过长，已取消调速。请重新确认。"));
                command = null;
            }
            foreach (var id in owned.Keys.ToArray())
            {
                var lease = owned[id];
                var channel = channels.FirstOrDefault(c => c.Info.Id == id);
                if (lease.Releasing) Release(id, "");
                else if (cancelled || stale) Release(id, L.T("（采集中断）"));
                else if (now >= lease.Until) Release(id, L.T("（已到时）"));
                else if (channel == null || !channel.Info.CanControl || !(channel.Info.Temperature > 1)) Release(id, L.T("（读数中断）"));
                else if (channel.Info.Temperature >= channel.Info.Limit) Release(id, L.T("（温度达到保护阈值）"));
                if (channel != null && !owned.ContainsKey(id)) channel.Info.RestoreRequested = true;
            }
            if (command != null)
            {
                var channel = channels.FirstOrDefault(c => c.Info.Id == command.Id);
                if (!command.Percent.HasValue)
                {
                    if (owned.ContainsKey(command.Id) && Release(command.Id, "") && channel != null) channel.Info.RestoreRequested = true;
                }
                else if (channel == null || !(now >= command.IssuedAt && now - command.IssuedAt <= 6)) Report(L.T("通道不可用或请求已过期，请重新确认。"));
                else Apply(channel, command.Percent.Value, now);
            }
            foreach (var channel in channels)
            {
                var sensor = channel.Info;
                Lease lease;
                if (owned.TryGetValue(sensor.Id, out lease))
                {
                    sensor.ExternalManual = false;
                    sensor.Target = lease.Target;
                    sensor.RestorePending = lease.Releasing;
                    sensor.SecondsLeft = Math.Max(0, (int)Math.Ceiling(lease.Until - now));
                }
                sample.Fans.Add(sensor);
            }
        }
        void Apply(FanChannel channel, int target, double now)
        {
            var sensor = channel.Info;
            Lease lease;
            bool mine = owned.TryGetValue(sensor.Id, out lease);
            if (mine) sensor.ExternalManual = false;
            if (!sensor.SafeToSet || (mine && lease.Releasing) || target < Math.Max(40, sensor.Min) || target > Math.Min(100, sensor.Max))
            {
                Report(L.T("未调速。请检查温度、控制模式及通道允许范围。"));
                return;
            }
            // Register before the first write: some controllers can throw after changing mode.
            owned[sensor.Id] = new Lease { Channel = channel, Target = target, Until = now + 600 };
            try
            {
                channel.Set(target);
                Report(sensor.Name + L.T(" 已请求 ") + target + L.T("% · 10 分钟后请求恢复自动控制"));
            }
            catch (Exception ex)
            {
                if (Release(sensor.Id, "")) Report(L.T("调速失败，已请求恢复自动控制。") + ex.Message);
            }
        }
    }
}
