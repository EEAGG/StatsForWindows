using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Stats.Monitoring;
using Stats.UI;

namespace Stats
{
    public partial class MainWindow
    {
        bool inventory;
        FrameworkElement OverviewWithHardware()
        {
            var selector = Ui.Segments(new[] { L.T("实时概览"), L.T("硬件信息") }, inventory ? 1 : 0,
                i => { inventory = i == 1; ShowPage("Overview"); });
            selector.HorizontalAlignment = HorizontalAlignment.Left;
            if (!inventory) return Ui.Stack(selector.Gap(0, 0, 0, 12), OverviewPage());
            RangeBox.Visibility = Visibility.Collapsed;
            var s = history.Latest;
            var p = s == null ? null : s.Profile;
            var view = Ui.Stack(selector);
            if (s == null) return view;
            var system = Ui.Stack(Ui.Title(L.T("平台"), "Cpu", "Mint"));
            system.Children.Add(Spec(L.T("处理器"), s.CpuName, p == null ? "" : p.Processor));
            if (p != null)
            {
                system.Children.Add(Spec(L.T("主板"), p.Board, string.IsNullOrEmpty(p.Bios) ? "" : "BIOS  " + p.Bios));
                foreach (string drive in p.Drives) system.Children.Add(Spec(L.T("磁盘"), drive, ""));
            }
            view.Children.Add(Ui.Panel(system).Gap(0, 12, 0, 12));
            if (s.Gpus.Count > 0) view.Children.Add(GpuTable(s).Gap(0, 0, 0, 12));
            view.Children.Add(Dimms(s));
            return view;
        }
        static FrameworkElement Spec(string label, string value, string detail)
        {
            var text = Ui.Label(string.IsNullOrWhiteSpace(value) ? Display.Missing : value, 14, "Text", true);
            text.TextWrapping = TextWrapping.Wrap;
            return Ui.Columns(new[] { -86.0, 1 }, Ui.Label(label, 13, "Muted"),
                Ui.Pair(text, Ui.Label(detail, 13, "Muted").Gap(8))).Gap(0, 12);
        }
        FrameworkElement Dimms(Reading s)
        {
            var p = s == null ? null : s.Profile;
            var body = Ui.Stack(Ui.Pair(Ui.Title(L.T("物理内存条"), "Memory", "Lavender"),
                Ui.Label(p == null || p.Modules.Count == 0 ? L.T("固件未提供插槽信息") : p.Modules.Count + L.T(" 条已安装"), 13, "Muted")));
            if (p != null) for (int i = 0; i < p.Modules.Count; i++)
            {
                var m = p.Modules[i];
                body.Children.Add(Ui.Rule().Gap(0, 12, 0, 12));
                body.Children.Add(Ui.Pair(Ui.Stack(Ui.Label((i + 1).ToString("00") + "    " + m[0], 14, "Lavender", true),
                    Ui.Label(m[1], 13, "Muted").Gap(0, 4)), Ui.Stack(Ui.Label(m[2], 15, "Text", true), Ui.Label(m[3], 12, "Muted").Gap(0, 4))));
            }
            var hint = Ui.Label(L.T("占用量按系统统计。内存可能跨通道交错访问，当前接口未提供每条内存的占用量和实时读写带宽。"), 12, "Subtle");
            hint.TextWrapping = TextWrapping.Wrap;
            body.Children.Add(hint.Gap(0, 14));
            return Ui.Panel(body);
        }
        FrameworkElement GpuTable(Reading s)
        {
            double[] widths = { 2.8, 1.1, -60, -74, -67, -72 };
            var body = Ui.Stack(Ui.Columns(widths, new[] { L.T("显示适配器"), L.T("负载趋势"), L.T("使用率"), L.T("已用显存"), L.T("温度"), L.T("功耗") }
                .Select(h => Ui.Label(h, 12, "Muted")).ToArray()).Gap(10, 0, 10, 6));
            for (int i = 0; i < s.Gpus.Count; i++)
            {
                int n = i;
                var gpu = s.Gpus[n];
                var options = prefs.Find("Gpu");
                string color = options.Cards.ColorFor(gpu, n, options.Tint);
                var trend = Graph(Metric.Gpu, color, 38);
                trend.RangeSeconds = history.Range;
                trend.Adapter = gpu.Id;
                var row = Ui.Action("", () => InspectGpu(gpu.Id), "Shortcut");
                row.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                row.Padding = new Thickness(10, 8, 10, 8);
                row.Margin = new Thickness(0, 2, 0, 0);
                row.Background = Page == "Gpu" && gpu.Id == inspectedGpu ? Ui.Color("Raised") : Brushes.Transparent;
                var title = Ui.Label(gpu.Label(s) + (gpu == history.Gpu ? L.T("   ·   主卡") : ""), 13, "Text", true);
                title.TextWrapping = TextWrapping.Wrap;
                var sub = Ui.Label((gpu.Location ?? gpu.Source) + (gpu.MemoryTotal > 0 ? "   /   " + Display.Bytes(gpu.MemoryTotal) + L.T(" 专用") : ""), 11.5, "Muted");
                row.Content = Ui.Columns(widths,
                    Ui.Columns(new[] { -29.0, 1 }, Ui.Brand(gpu), Ui.Stack(title, sub.Gap(0, 3)).Gap(0, 0, 5)),
                    trend.Gap(0, 0, 12), Live(r => Display.Percent(r.Gpus[n].Load), 14, color, true),
                    Live(r => Display.Bytes(r.Gpus[n].MemoryUsed)), Ui.Heat(updates, r => r.Gpus[n].Temperature, 13),
                    Live(r => Display.Number(r.Gpus[n].Watts, "0", " W")));
                row.ToolTip = gpu.Caption + L.T("   ·   查看详情");
                System.Windows.Automation.AutomationProperties.SetName(row, gpu.Label(s));
                body.Children.Add(row);
            }
            return Ui.Panel(body);
        }
    }
}
