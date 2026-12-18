using System;
using System.Collections.Generic;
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
        TextBlock Live(Func<Reading, string> text, double size = 13, string color = "Text", bool bold = false)
        {
            var label = Ui.Label(Display.Missing, size, color, bold);
            updates.Add(s => { string value = text(s); if (value != label.Text) label.Text = value; });
            return label;
        }
        Trend Graph(Metric metric, string color, double height, bool detail = false, Metric? other = null, string otherColor = null)
        {
            var chart = new Trend { Height = height };
            if (Page == "Gpu") chart.Adapter = inspectedGpu;
            chart.Configure(history, metric, Ui.Color(color), detail, other, otherColor == null ? null : Ui.Color(otherColor));
            charts.Add(chart);
            return chart;
        }
        FrameworkElement Processes(int count, bool memory = false, bool compact = true)
        {
            var table = new ProcessTable(count, memory, compact ? (Action<bool>)(order => { byMemory = order; Navigate("Processes"); }) : null);
            updates.Add(table.Update);
            return table.View;
        }
        FrameworkElement OverviewPage()
        {
            var cpu = Summary(L.T("处理器"), "Cpu", Metric.Cpu, "Mint", s => s.Cpu, s => s.CpuTemperature.HasValue ? Display.Temperature(s.CpuTemperature) : Display.Ghz(s.FrequencyMHz),
                s => (s.Cores.Length > 0 ? s.Cores.Length : Environment.ProcessorCount) + L.T(" 个逻辑处理器"), s => s.CpuName);
            var ram = Summary(L.T("内存"), "Memory", Metric.Memory, "Lavender", s => s.Memory, s => Display.Bytes(s.RamUsed) + L.T(" 已用"),
                s => L.T("可用 ") + Display.Bytes(s.RamAvailable), s => L.T("物理内存 ") + Display.Bytes(s.RamTotal));
            var gpu = Summary(L.T("显卡"), "Gpu", Metric.Gpu, "Blue", s => history.Gpu == null ? null : history.Gpu.Load,
                s => history.Gpu == null ? L.T("未检测到") : history.Gpu.Temperature.HasValue ? Display.Number(history.Gpu.Temperature, "0", " °C") : history.Gpu.Source,
                s => history.Gpu == null ? L.T("无可用设备") : history.Gpu.Label(s),
                s => history.Gpu == null ? L.T("没有可用的显示适配器") : history.Gpu.Name);
            return Ui.Stack(Ui.Equal(cpu, ram, gpu), Ui.Equal(NetworkOverview(), DiskOverview()).Gap(0, 14, 0, 14), Processes(5));
        }
        Button Summary(string title, string icon, Metric field, string accent, Func<Reading, double?> load,
            Func<Reading, string> right, Func<Reading, string> bottom, Func<Reading, string> hint)
        {
            var chart = Graph(field, accent, 52);
            var value = Live(s => Display.Number(load(s)), 32, "Text", true);
            var symbol = Ui.Label("%", 19, "Muted", true).Gap(3, 9);
            var extra = Live(right, 13, "Muted");
            if (icon == "Cpu" || icon == "Gpu") updates.Add(s => extra.Foreground = Ui.Color(Ui.HeatKey(icon == "Cpu" ? s.CpuTemperature : history.Gpu == null ? null : history.Gpu.Temperature)));
            var main = Ui.Pair(Ui.Row(value, symbol), extra.Gap(0, 10));
            var footer = Ui.Pair(Live(bottom, 12, "Subtle"), Live(s => L.T("峰值 ") + Display.Percent(history.Peak(field)), 12, "Subtle").Gap(6));
            var button = Ui.Action("", () => Navigate(icon), "CardButton");
            button.Content = Ui.Stack(Ui.Pair(Ui.Title(title, icon, accent), Ui.Icon("Chevron", "Subtle", 15)),
                main.Gap(0, 3), chart.Gap(0, 4, 0, 7), footer);
            updates.Add(s => { symbol.Visibility = load(s).HasValue ? Visibility.Visible : Visibility.Collapsed; button.ToolTip = hint(s); });
            System.Windows.Automation.AutomationProperties.SetName(button, title + L.T("详情"));
            return button;
        }
        StackPanel Speed(string name, string icon, string color, Func<Reading, double?> read)
        {
            return Ui.Stack(Ui.Row(Ui.Icon(icon, color, 14).Gap(0, 0, 4), Ui.Label(name, 12.5, "Muted")),
                Live(s => Display.Rate(read(s)), 21, "Text", true).Gap(0, 2));
        }
        Button NetworkOverview()
        {
            var header = Ui.Pair(Ui.Title(L.T("网络流量"), "Network", "Mint"), Ui.Icon("Chevron", "Subtle", 15));
            var content = Ui.Stack(header, Ui.Equal(Speed(L.T("下载"), "Down", "Mint", s => s.Download), Speed(L.T("上传"), "Up", "Lavender", s => s.Upload)).Gap(0, 15),
                Graph(Metric.Download, "Mint", 65, false, Metric.Upload, "Lavender").Gap(0, 10));
            var button = Ui.Action("", () => Navigate("Network"), "CardButton");
            button.Content = content;
            button.ToolTip = L.T("查看各网络接口与累计流量");
            System.Windows.Automation.AutomationProperties.SetName(button, L.T("网络流量详情"));
            return button;
        }
        Button DiskOverview()
        {
            var header = Ui.Pair(Ui.Title(L.T("磁盘空间"), "Disk", "Gold"), Ui.Icon("Chevron", "Subtle", 15));
            var drives = Ui.Stack();
            var footer = Ui.Equal(Ui.Row(Ui.Icon("Down", "Gold", 14), Ui.Label(L.T(" 读取  "), 12, "Muted"), Live(s => Display.Rate(s.DiskRead))),
                Ui.Row(Ui.Icon("Up", "Blue", 14), Ui.Label(L.T(" 写入  "), 12, "Muted"), Live(s => Display.Rate(s.DiskWrite))));
            var button = Ui.Action("", () => Navigate("Disk"), "CardButton");
            button.Content = Ui.Stack(header, drives.Gap(0, 11), Ui.Rule().Gap(0, 13, 0, 11), footer);
            button.ToolTip = L.T("查看磁盘活动与所有本地卷");
            System.Windows.Automation.AutomationProperties.SetName(button, L.T("磁盘空间详情"));
            List<Volume> last = null;
            updates.Add(s =>
            {
                if (s.Volumes == last) return;
                last = s.Volumes;
                drives.Children.Clear();
                var volumes = s.Volumes.Take(2).ToList();
                if (s.Volumes.Count > 2)
                {
                    var extra = s.Volumes.Skip(1);
                    volumes[1] = new Volume { Name = L.T("其他 ") + extra.Count() + L.T(" 个卷"), Free = extra.Sum(v => v.Free), Total = extra.Sum(v => v.Total) };
                }
                if (volumes.Count == 0) drives.Children.Add(Ui.Label(L.T("未检测到本地磁盘"), 13, "Muted").Gap(0, 29, 0, 29));
                foreach (var volume in volumes) drives.Children.Add(VolumeRow(volume, volumes.Count == 1));
            });
            return button;
        }
        static FrameworkElement VolumeRow(Volume volume, bool detailed)
        {
            var bar = new ProgressBar { Value = volume.Percent, Foreground = Ui.Color(volume.Percent > 90 ? "Coral" : "Gold") };
            string label = volume.Name + (detailed ? "   " + volume.Format : "");
            string text = Display.Bytes(volume.Used) + " / " + Display.Bytes(volume.Total);
            var line = Ui.Pair(Ui.Label(label, 13.5, "Text", true), Ui.Row(Ui.Label(text, 12.5, "Muted"), Ui.Label(Display.Percent(volume.Percent), 13, "Text", true).Gap(13)));
            var row = Ui.Stack(line, bar.Gap(0, detailed ? 10 : 6)).Gap(0, detailed ? 12 : 7);
            if (detailed) row.Children.Add(Ui.Label(L.T("可用 ") + Display.Bytes(volume.Free), 12.5, "Muted").Gap(0, 9, 0, 3));
            return row;
        }

        // Detail pages reuse the same time window and series as the overview.
        FrameworkElement Detail(string title, Metric field, string color, Func<Reading, string> value, Func<Reading, string> subtitle,
            Metric? other = null, string otherColor = null, Func<Reading, string> otherValue = null)
        {
            var primary = Live(value, 27, color, true);
            var values = Ui.Row(primary);
            if (other.HasValue) values.Children.Add(Live(otherValue, 22, otherColor, true).Gap(24, 4));
            var summary = Live(subtitle, 13, "Muted");
            var top = Ui.Pair(Ui.Label(title, 15, "Text", true), summary);
            return Ui.Panel(Ui.Stack(top, values.Gap(0, 4), Graph(field, color, 172, true, other, otherColor).Gap(0, 12)));
        }
        StackPanel Fact(string name, Func<Reading, string> get)
        {
            return Ui.Stack(Ui.Label(name, 12.5, "Muted"), Live(get, 18, "Text", true).Gap(0, 5));
        }
        Border Facts(params FrameworkElement[] children) { return Ui.Panel(Ui.Equal(children)).Gap(0, 14, 0, 14); }
        FrameworkElement CpuPage()
        {
            var detail = Detail(L.T("CPU 使用率"), Metric.Cpu, "Mint", s => Display.Percent(s.Cpu, true), s => s.CpuName);
            var cores = new System.Windows.Controls.Primitives.UniformGrid { Columns = 4 };
            var bars = new List<ProgressBar>();
            var labels = new List<TextBlock>();
            var hint = Ui.Label(L.T("正在读取逻辑处理器…"), 13, "Muted");
            updates.Add(s =>
            {
                hint.Visibility = s.Cores.Length > 0 ? Visibility.Collapsed : Visibility.Visible;
                hint.Text = s.Cpu.HasValue ? L.T("每核性能计数器不可用") : L.T("正在读取逻辑处理器…");
                if (s.Cores.Length != bars.Count)
                {
                    cores.Children.Clear(); bars.Clear(); labels.Clear();
                    cores.Columns = s.Cores.Length > 32 ? 6 : 4;
                    for (int i = 0; i < s.Cores.Length; i++)
                    {
                        var bar = new ProgressBar { VerticalAlignment = VerticalAlignment.Center };
                        var label = Ui.Label("", 12, "Muted"); label.TextAlignment = TextAlignment.Right;
                        var line = Ui.Columns(new[] { -36.0, 1, -39 }, Ui.Label("#" + (i + 1), 12, "Muted"), bar, label);
                        cores.Children.Add(line.Gap(0, 8, 18));
                        bars.Add(bar); labels.Add(label);
                    }
                }
                for (int i = 0; i < s.Cores.Length; i++) { bars[i].Value = s.Cores[i] ?? 0; labels[i].Text = Display.Percent(s.Cores[i]); }
            });
            return Ui.Stack(detail, Facts(Fact(L.T("估算频率"), s => Display.Ghz(s.FrequencyMHz)), Fact(L.T("用户态"), s => Display.Percent(s.CpuUser, true)),
                Fact(L.T("内核态"), s => Display.Percent(s.CpuKernel, true)), Fact(L.T("进程 / 线程"), s => s.Processes + " / " + s.Threads)),
                Ui.Panel(Ui.Pair(Ui.Row(Ui.Icon("Cooling", "Gold"), Ui.Label(L.T("CPU 温度"), 14, "Text", true).Gap(10),
                    Ui.Heat(updates, s => s.CpuTemperature, 17).Gap(15)), Ui.More(L.T("温度与风扇"), () => Navigate("Cooling")))).Gap(0, 0, 0, 14),
                Ui.Panel(Ui.Stack(Ui.Label(L.T("逻辑处理器"), 15, "Text", true), cores.Gap(0, 4, -18), hint.Gap(0, 8))).Gap(0, 0, 0, 14), Processes(5));
        }
        FrameworkElement MemoryPage()
        {
            var memory = Ui.Panel(Ui.Stack(Ui.Title(L.T("应用内存占用"), "Memory", "Lavender"),
                MemoryChart.Create(updates, false).Gap(0, 9), Hint(L.T("按进程名合并私有工作集。其余应用和系统用量归入其他已用。")).Gap(0, 10)));
            return Ui.Stack(memory.Gap(0, 0, 0, 14), Detail(L.T("物理内存使用率"), Metric.Memory, "Lavender", s => Display.Percent(s.Memory, true), s => L.T("总计 ") + Display.Bytes(s.RamTotal)),
                Facts(Fact(L.T("已使用"), s => Display.Bytes(s.RamUsed)), Fact(L.T("可用"), s => Display.Bytes(s.RamAvailable)),
                    Fact(L.T("系统缓存"), s => Display.Bytes(s.Cache)), Fact(L.T("已提交 / 限制"), s => Display.Bytes(s.Commit) + " / " + Display.Bytes(s.CommitLimit))), Dimms(history.Latest).Gap(0, 0, 0, 14), Processes(7, true));
        }
        string inspectedGpu;
        internal void InspectGpu(string id)
        {
            inspectedGpu = id;
            Navigate("Gpu");
        }
        internal void SelectGpu(string id)
        {
            inspectedGpu = null;
            history.CardId = prefs.GpuId = id;
            if (Page == "Gpu") ShowPage(Page);
            Save(); Refresh();
        }
        FrameworkElement GpuPage()
        {
            var s = history.Latest;
            displayedGpu = s == null ? "" : string.Join(",", s.Gpus.Select(g => g.Id));
            if (s == null || s.Gpus.Count == 0) return Ui.Panel(Live(r => L.T("未检测到支持的显示适配器。请确认已安装显卡驱动。"), 14, "Muted"));
            var top = Ui.Stack();
            var card = s.Card(inspectedGpu ?? history.CardId);
            int index = s.Gpus.IndexOf(card);
            inspectedGpu = card.Id;
            var module = prefs.Find("Gpu");
            string color = module.Cards.ColorFor(card, index, module.Tint);
            top.Children.Add(GpuTable(s).Gap(0, 0, 0, 12));
            if (s.Gpus.Count > 1 && card != history.Gpu)
                top.Children.Add(Ui.Pair(Ui.Label(card.Label(s), 14, "Text", true), Ui.Action(L.T("设为主卡"), () => SelectGpu(card.Id))).Gap(0, 0, 0, 12));
            top.Children.Add(Detail(L.T("GPU 利用率"), Metric.Gpu, color, r => Display.Percent(r.Gpus[index].Load, true), r => r.Gpus[index].Caption));
            top.Children.Add(Facts(Ui.Stack(Ui.Label(L.T("温度"), 12.5, "Muted"), Ui.Heat(updates, r => r.Gpus[index].Temperature, 18).Gap(0, 5)), Fact(L.T("功耗"), r => Display.Number(r.Gpus[index].Watts, "0.0", " W")),
                Fact(L.T("风扇转速"), r => Display.Percent(r.Gpus[index].Fan)), Fact(L.T("图形频率"), r => Display.Number(r.Gpus[index].Clock, "0", " MHz"))));
            var bar = new ProgressBar { Foreground = Ui.Color(color), Height = 8 };
            updates.Add(r => { var g = r.Gpus[index]; bar.Value = g.MemoryTotal > 0 ? 100 * (g.MemoryUsed ?? 0) / g.MemoryTotal.Value : 0; });
            top.Children.Add(Ui.Panel(Ui.Stack(Ui.Pair(Ui.Label(L.T("专用显存"), 15, "Text", true), Live(r => Display.Bytes(r.Gpus[index].MemoryUsed) + " / " + Display.Bytes(r.Gpus[index].MemoryTotal))),
                bar.Gap(0, 16, 0, 18), Live(r => L.T("读数来自 ") + r.Gpus[index].Source + L.T("。驱动未提供的读数显示为“—”。"), 12.5, "Muted"))));
            top.Children.Add(Ui.Panel(Ui.Pair(Ui.Title(L.T("散热控制"), "Cooling", "Gold"), Ui.More(L.T("温度与风扇"), () => Navigate("Cooling")))).Gap(0, 14));
            return top;
        }
        FrameworkElement DiskPage()
        {
            var list = Ui.Stack();
            List<Volume> last = null;
            updates.Add(s =>
            {
                if (last == s.Volumes) return;
                last = s.Volumes; list.Children.Clear();
                if (last.Count == 0) list.Children.Add(Ui.Label(L.T("暂无可用本地卷"), 13, "Muted").Gap(0, 12));
                foreach (var volume in last) list.Children.Add(VolumeRow(volume, true));
            });
            return Ui.Stack(Detail(L.T("磁盘吞吐量"), Metric.Read, "Gold", s => L.T("读 ") + Display.Rate(s.DiskRead), s => L.T("全部物理磁盘"), Metric.Write, "Blue", s => L.T("写 ") + Display.Rate(s.DiskWrite)),
                Facts(Fact(L.T("活动时间"), s => Display.Percent(s.DiskBusy, true)), Fact(L.T("本地总容量"), s => Display.Bytes(s.DiskCapacity)), Fact(L.T("已使用"), s => Display.Bytes(s.DiskUsed)),
                    Fact(L.T("剩余空间"), s => Display.Bytes(s.DiskCapacity - s.DiskUsed))), Ui.Panel(Ui.Stack(Ui.Title(L.T("本地卷"), "Disk", "Gold"), list)));
        }
        FrameworkElement NetworkPage()
        {
            var list = Ui.Stack();
            var rows = new List<TextBlock>();
            string previous = null;
            updates.Add(s =>
            {
                string signature = string.Join(";", s.Links.Select(n => n.Name + n.Included + n.Speed));
                if (signature != previous)
                {
                    previous = signature;
                    list.Children.Clear(); rows.Clear();
                    if (!s.Links.Any()) list.Children.Add(Ui.Label(L.T("当前没有已连接的网络接口"), 13, "Muted").Gap(0, 12));
                    foreach (var item in s.Links)
                    {
                        var rate = Ui.Label("");
                        var name = Ui.Label(item.Name + (item.Included ? L.T("  ·  计入总计") : L.T("  ·  虚拟接口")), 14, item.Included ? "Mint" : "Muted");
                        string speed = item.Speed > 0 && item.Speed < ulong.MaxValue ? Display.Number(item.Speed / 1000000.0, "0.#", " Mbps") + "  ·  " : "";
                        var desc = Ui.Label(speed + item.Description, 12, "Subtle");
                        list.Children.Add(Ui.Pair(Ui.Stack(name, desc.Gap(0, 3)), rate.Gap(15)).Gap(0, 16));
                        rows.Add(rate);
                    }
                }
                for (int i = 0; i < rows.Count; i++) rows[i].Text = "↓ " + Display.Rate(s.Links[i].Download) + "     ↑ " + Display.Rate(s.Links[i].Upload);
            });
            return Ui.Stack(Detail(L.T("网络速率"), Metric.Download, "Mint", s => "↓ " + Display.Rate(s.Download), s => L.T("下载 / 上传"), Metric.Upload, "Lavender", s => "↑ " + Display.Rate(s.Upload)),
                Facts(Fact(L.T("本次累计下载"), s => Display.Bytes(s.Received)), Fact(L.T("本次累计上传"), s => Display.Bytes(s.Sent)), Fact(L.T("下载峰值"), s => Display.Rate(history.Peak(Metric.Download))),
                    Fact(L.T("上传峰值"), s => Display.Rate(history.Peak(Metric.Upload)))), Ui.Panel(Ui.Stack(Ui.Title(L.T("已连接接口"), "Network", "Mint"), list)));
        }
        FrameworkElement PowerPage()
        {
            var stack = Ui.Stack();
            if (history.Latest != null && history.Latest.HasBattery)
            {
                stack.Children.Add(Detail(L.T("剩余电量"), Metric.Charge, "Mint", s => Display.Percent(s.Charge), s => s.Charging ? L.T("正在充电") : s.Power));
                stack.Children.Add(Facts(Fact(L.T("供电方式"), s => s.Power), Fact(L.T("预计剩余时间"), s => s.RemainingSeconds.HasValue ? Display.Uptime(TimeSpan.FromSeconds(s.RemainingSeconds.Value)) : Display.Missing),
                    Fact(L.T("节电模式"), s => s.Saving ? L.T("已开启") : L.T("未开启"))));
            }
            else stack.Children.Add(Ui.Panel(Ui.Stack(Ui.Title(L.T("供电状态"), "Power", "Gold"), Live(s => s.Power, 26, "Text", true).Gap(0, 15),
                Ui.Label(L.T("当前未检测到系统电池。"), 13, "Muted").Gap(0, 8))).Gap(0, 0, 0, 14));
            stack.Children.Add(Ui.Panel(Ui.Stack(Ui.Title(L.T("系统运行时间"), "Clock", "Mint"), Live(s => Display.Uptime(s.Uptime), 26, "Text", true).Gap(0, 14),
                Live(s => L.T("系统启动时间  ") + s.LocalTime.Subtract(s.Uptime).ToString("yyyy-MM-dd HH:mm"), 13, "Muted").Gap(0, 7))));
            return stack;
        }
    }
}
