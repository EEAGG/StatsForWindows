using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Stats.Monitoring;
using Stats.UI;

namespace Stats
{
    public partial class MainWindow
    {
        internal event Action<string, int?> FanRequested;
        TextBlock fanNotice;
        string fanMessage;
        internal void SetFanMessage(string message)
        {
            fanMessage = message;
            if (fanNotice != null) fanNotice.Text = message;
        }

        FrameworkElement CoolingPage()
        {
            var temperature = Live(s => Display.Temperature(s.CpuTemperature), 26, "Gold", true);
            var peak = Live(s => "峰值  " + Display.Temperature(history.Peak(Metric.CpuTemperature)), 13, "Muted");
            var source = Live(s => s.HardwareStatus ?? "正在检查温度传感器…", 13, "Muted");
            source.TextWrapping = TextWrapping.Wrap;
            var chart = Graph(Metric.CpuTemperature, "Gold", 139, true);
            var driver = Ui.Action("复制驱动官网地址", delegate
            {
                try { Clipboard.SetText("https://pawnio.eu/"); SetFanMessage("已复制 https://pawnio.eu/ 。选择官方签名版，安装后重启 Stats。"); }
                catch (System.Runtime.InteropServices.COMException) { SetFanMessage("请在浏览器中打开 https://pawnio.eu/"); }
            });
            driver.ToolTip = "https://pawnio.eu/ · 选择官方签名版本";
            var thermal = Ui.Panel(Ui.Stack(Ui.Pair(Ui.Title("CPU 温度", "Cooling", "Gold"), peak),
                Ui.Pair(temperature, driver).Gap(0, 5), source.Gap(0, 4, 12), chart.Gap(0, 14)));
            var groups = Ui.Stack();
            var count = Live(s => s.Fans.Count(f => f.CanControl) + " 个调速通道", 13, "Muted");
            fanNotice = Ui.Label(fanMessage ?? "选择转速后点「应用」。每次最多 10 分钟，暂停或退出时请求恢复自动控制。", 12.5, "Muted");
            fanNotice.TextWrapping = TextWrapping.Wrap;
            var boardStatus = Ui.Label("未检测到主板调速通道。请检查 PawnIO、管理员权限及主板兼容性。", 12.5, "Subtle");
            boardStatus.TextWrapping = TextWrapping.Wrap;
            var fans = Ui.Panel(Ui.Stack(Ui.Pair(Ui.Title("风扇调速", "Cooling", "Mint"), count),
                fanNotice.Gap(0, 6, 0, 4), groups, boardStatus.Gap(0, 13)));
            string previous = null;
            var rows = new List<Action<FanSensor>>();
            updates.Add(s =>
            {
                bool present = s.CpuTemperature.HasValue;
                chart.Visibility = present || history.Peak(Metric.CpuTemperature).HasValue ? Visibility.Visible : Visibility.Collapsed;
                driver.Visibility = !present && (s.HardwareStatus ?? "").Contains("未检测到 PawnIO") ? Visibility.Visible : Visibility.Collapsed;
                peak.Visibility = chart.Visibility;
                boardStatus.Visibility = s.Fans.Any(f => f.GpuId == null && f.CanControl) ? Visibility.Collapsed : Visibility.Visible;
                var signature = string.Join(";", s.Fans.Select(f => f.Id + "/" + f.Min + "/" + f.Max + "/" + f.CanControl));
                if (signature != previous)
                {
                    groups.Children.Clear(); rows.Clear(); previous = signature;
                    foreach (var fan in s.Fans)
                    {
                        groups.Children.Add(Ui.Rule().Gap(0, 8, 0, 8));
                        groups.Children.Add(FanLine(fan, rows));
                    }
                }
                for (int i = 0; i < rows.Count; i++) rows[i](s.Fans[i]);
            });
            return Ui.Stack(thermal, fans.Gap(0, 14));
        }

        FrameworkElement FanLine(FanSensor initial, List<Action<FanSensor>> rows)
        {
            var title = Ui.Label(initial.Name, 14, "Text", true);
            title.ToolTip = initial.Hardware + "  ·  " + initial.Id;
            var subtitle = Ui.Label(initial.Hardware, 12, "Subtle");
            var readout = Ui.Label("", 14, "Blue", true);
            var name = Ui.Stack(title, subtitle.Gap(0, 3));
            readout.ToolTip = initial.GpuId == null ? "主板报告的转速或控制百分比" : "显卡驱动报告的转速，无法据此判断风扇是否被阻挡。";
            var state = Ui.Label("", 12, "Muted");
            var stats = Ui.Stack(readout, state.Gap(0, 3));
            var fields = Ui.Columns(new[] { 1.0, -112 }, name.Gap(0, 0, 8), stats);
            Action<FanSensor> refresh = f =>
            {
                readout.Text = f.Rpm.HasValue ? Display.Number(f.Rpm, "0", " RPM") : Display.Percent(f.Percent);
                state.Text = Paused ? "采集已暂停" : f.RestorePending ? "恢复重试中" : f.Target.HasValue
                    ? "目标 " + f.Target + "% · " + TimeSpan.FromSeconds(f.SecondsLeft).ToString(@"mm\:ss")
                    : f.RestoreRequested ? "已请求恢复" : f.ExternalManual ? "外部手动控制" : !f.CanControl ? "只读" : !f.Temperature.HasValue ? "温度不可用"
                    : f.Temperature >= f.Limit ? "温度保护" : f.GpuId == null ? "未接管" : "自动";
                state.Foreground = Ui.Color(f.RestorePending ? "Coral" : f.Target.HasValue ? "Gold" : "Muted");
                subtitle.Text = (f.Temperature.HasValue && f.Percent.HasValue ? Display.Temperature(f.Temperature) + "  ·  " : "")
                    + (f.Rpm.HasValue && f.Percent.HasValue ? Display.Percent(f.Percent) + "  ·  " : "")
                    + (f.GpuId != null ? f.Hardware.Replace("NVIDIA GeForce ", "") : f.Hardware);
                subtitle.ToolTip = subtitle.Text;
            };
            if (!initial.CanControl) { rows.Add(refresh); return fields.Gap(0, 4, 0, 4); }

            var slider = new Slider { Minimum = initial.Min, Maximum = initial.Max, Value = initial.Target ?? 60,
                TickFrequency = 1, LargeChange = 5, SmallChange = 1, IsSnapToTickEnabled = true,
                VerticalAlignment = VerticalAlignment.Center, IsMoveToPointEnabled = true,
                ToolTip = "手动范围 " + initial.Min + "% – " + initial.Max + "%  ·  单击应用后确认" };
            System.Windows.Automation.AutomationProperties.SetName(slider, initial.Name + " 风扇转速百分比");
            var value = Ui.Label(Display.Percent(slider.Value), 14, "Mint", true);
            value.TextAlignment = TextAlignment.Right;
            slider.ValueChanged += delegate { value.Text = Display.Percent(slider.Value); };
            var apply = Ui.Action("应用", () => ConfirmFan(initial.Id, (int)Math.Round(slider.Value)));
            apply.Background = Ui.Color("MintBg"); apply.Foreground = Ui.Color("Mint");
            var reset = Ui.Action("恢复自动", () => { if (FanRequested != null) FanRequested(initial.Id, null); });
            reset.ToolTip = "交还由 Stats 接管的通道";
            rows.Add(f =>
            {
                refresh(f);
                slider.IsEnabled = apply.IsEnabled = !Paused && f.SafeToSet;
                reset.IsEnabled = !Paused && f.Target.HasValue;
            });
            var actions = Ui.Row(apply, reset.Gap(7));
            return Ui.Columns(new[] { 1.45, 1.0, -54, -164 }, fields, slider.Gap(6, 0, 4), value.Gap(0, 0, 11), actions).Gap(0, 6, 0, 6);
        }
        void ConfirmFan(string id, int target)
        {
            var fan = history.Latest.Fans.FirstOrDefault(f => f.Id == id);
            if (Paused || fan == null || !fan.SafeToSet) return;
            var confirm = "将 " + fan.Hardware + " 的「" + fan.Name + "」设为 " + target + "%？\n\n" +
                "手动调速会接管自动温控，转速过低可能导致过热。请核对通道，勿选择水泵或与其他调速软件同时使用。强制结束进程可能无法恢复自动控制。\n\n" +
                "10 分钟后或温度达到 " + fan.Limit + " °C 时将请求恢复自动控制。请持续关注实际转速和温度。";
            if (MessageBox.Show(this, confirm, "确认风扇调速", MessageBoxButton.YesNo, MessageBoxImage.Warning,
                MessageBoxResult.No) == MessageBoxResult.Yes && !Paused && FanRequested != null) FanRequested(fan.Id, target);
        }
    }
}
