using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Stats.Monitoring;

namespace Stats.UI
{
    internal sealed partial class Widget
    {
        readonly Border cardBody = new Border();
        ScrollViewer scroll;
        readonly TextBlock caption = Ui.Label("", 16, "Text", true);
        Module Current { get { return prefs.Find(CardId); } }
        Button back, details;
        Action updateClock;
        string signature;
        int range = 60;
        FrameworkElement CardShell(Action showMini)
        {
            back = IconButton("Back", L.T("组合总览"), () => SwitchCard("Overview"));
            details = Ui.Action("", () => Go(DetailPage));
            details.Background = Ui.Color("Hover");
            var tools = Ui.Row(pause, IconButton("Monitor", L.T("打开悬浮窗"), () => { Hide(); showMini(); }),
                IconButton("Settings", L.T("设置任务栏模块"), () => Go("Settings")));
            var header = Ui.Pair(Ui.Row(back, mark.Gap(0, 0, 8), caption, status.Gap(9, 1)), tools);
            SelectCard("Overview");
            return Ui.Stack(header, Ui.Rule().Gap(0, 8, 0, 0), cardBody, Ui.Rule().Gap(0, 0, 0, 11), details);
        }
        string DetailPage { get { return CardId == "Clock" || CardId == "Bluetooth" ? "Settings" : CardId; } }
        void SwitchCard(string id)
        {
            SelectCard(id); Update(paused);
            if (IsVisible) PositionCard();
        }
        string Structure()
        {
            string options = CardId == "Overview" ? string.Join(",", prefs.Modules) : Current.ToString();
            return options + "|" + HardwareSignature();
        }
        string HardwareSignature()
        {
            var s = history.Latest;
            if (s == null) return "";
            switch (CardId)
            {
                case "Gpu": return string.Join(",", s.Gpus.Select(g => g.Id)) + ":" + history.CardId + "|" + InspectedGpu;
                case "Overview": return s.CpuTemperature.HasValue.ToString();
                case "Cooling": return string.Join(",", s.Fans.Select(f => f.Id)) + ":" + s.CpuTemperature.HasValue + ":" + string.Join(",", s.Gpus.Select(g => g.Id)) + ":" + (history.Gpu != null && history.Gpu.Temperature.HasValue);
                case "Power": return s.HasBattery.ToString();
                case "Network": return string.Join(",", s.Links.Select(l => l.Name));
                case "Disk": return string.Join(",", s.Volumes.Select(v => v.Name));
                default: return "";
            }
        }
        bool StructureChanged() { return signature != Structure(); }
        internal void SelectCard(string id, bool rebuild = false)
        {
            if (!rebuild && CardId == id && id != "Clock" && !StructureChanged()) return;
            if (id != "Gpu" || history.Latest == null || !history.Latest.Gpus.Any(g => g.Id == InspectedGpu)) InspectedGpu = null;
            var module = prefs.Find(id);
            range = module.Range;
            CardId = id; signature = Structure();
            updates.Clear(); charts.Clear(); updateClock = null;
            back.Visibility = id == "Overview" ? Visibility.Collapsed : Visibility.Visible;
            mark.Kind = id; mark.Stroke = Ui.Color(module.Tint); mark.StrokeThickness = 2;
            caption.Text = module.Name;
            Title = "Stats · " + module.Name;
            string link = id == "Overview" ? L.T("打开主窗口") : DetailPage == "Settings" ? L.T("设置任务栏模块") : L.T("打开") + module.Name + L.T("详情");
            details.Content = Ui.Row(Ui.Label(link, 13, "Text", true), Ui.Icon("Next", "Muted", 15).Gap(7));
            System.Windows.Automation.AutomationProperties.SetName(details, link);
            FrameworkElement body;
            switch (id)
            {
                case "Cpu": body = CpuCard(); break;
                case "Memory": body = MemoryCard(); break;
                case "Gpu": body = GpuCard(); break;
                case "Network": body = NetworkCard(); break;
                case "Disk": body = DiskCard(); break;
                case "Cooling": body = CoolingCard(); break;
                case "Power": body = PowerCard(); break;
                case "Clock": body = ClockCard(); break;
                case "Bluetooth": body = BluetoothCard(); break;
                default: body = OverviewCard(); break;
            }
            scroll = new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = body.Gap(0, 11, 0, 12) };
            cardBody.Child = scroll;
            if (Panel != null) { Panel.Child.InvalidateMeasure(); Panel.InvalidateMeasure(); }
            CardDemand();
        }
        FrameworkElement HeatInfo(string title, Func<Reading, double?> get)
        {
            return Ui.Pair(Ui.Label(title, 12.5, "Muted"), Ui.Heat(updates, get, 13).Gap(8)).Gap(0, 3, 0, 3);
        }
        FrameworkElement Info(string title, Func<Reading, string> read, string color = "Text")
        {
            var value = Live(read, 13, color, true);
            value.TextAlignment = TextAlignment.Right;
            return Ui.Pair(Ui.Label(title, 12.5, "Muted"), value.Gap(8)).Gap(0, 3, 0, 3);
        }
        static FrameworkElement Section(string title, FrameworkElement right = null)
        {
            if (right != null) return Ui.Pair(Ui.Label(title, 12.5, "Muted", true), right).Gap(0, 13, 0, 6);
            var label = Ui.Label(title, 12.5, "Muted", true);
            var dock = new DockPanel(); dock.Children.Add(label);
            var rule = Ui.Rule().Gap(10); rule.VerticalAlignment = VerticalAlignment.Center; dock.Children.Add(rule);
            return dock.Gap(0, 13, 0, 6);
        }
        FrameworkElement Gauge(string color, Func<Reading, double?> load, Func<Reading, double?> part = null)
        {
            var ring = new Ring(color, 94);
            var stack = new Grid { Width = 96, Height = 96 };
            stack.Children.Add(ring);
            var label = Live(s => Display.Percent(load(s)), 21, "Text", true);
            label.HorizontalAlignment = HorizontalAlignment.Center;
            stack.Children.Add(label);
            updates.Add(s => ring.Set(load(s), part == null ? null : part(s)));
            return stack;
        }
        FrameworkElement Hero(FrameworkElement gauge, params FrameworkElement[] content)
        {
            var data = Ui.Stack(content); data.VerticalAlignment = VerticalAlignment.Center;
            return Ui.Columns(new[] { -96.0, 1 }, gauge, data.Gap(19)).Gap(0, 3, 0, 4);
        }
        Trend Chart(Metric metric, string color, int height, Metric? other = null, string second = null)
        {
            var plot = new Trend { Height = height };
            if (CardId == "Gpu") plot.Adapter = InspectedGpu;
            plot.Configure(history, metric, Ui.Color(color), false, other, second == null ? null : Ui.Color(second));
            charts.Add(plot); return plot;
        }
        FrameworkElement Timeline(string title, Metric field, string color, Metric? other = null, string second = null)
        {
            var module = prefs.Find(CardId);
            if (!module.Timeline) return new Border { Height = 0 };
            var chart = Chart(field, color, 76, other, second);
            range = module.Range; chart.RangeSeconds = range;
            var choices = Module.Ranges;
            var segments = Ui.Segments(new[] { L.T("1 分"), L.T("5 分"), L.T("15 分") }, Array.IndexOf(choices, range), i =>
            {
                range = choices[i]; module.Range = range; chart.RangeSeconds = range; chart.InvalidateVisual(); signature = Structure();
                if (SettingsChanged != null) SettingsChanged();
            });
            foreach (RadioButton b in ((StackPanel)segments.Child).Children) b.Padding = new Thickness(8, 3, 8, 3);
            return Ui.Stack(Section(title, segments), chart);
        }
        FrameworkElement Meter(string name, Func<Reading, double?> used, Func<Reading, double?> total, string color)
        {
            var bar = new ProgressBar { Foreground = Ui.Color(color), Height = 7 };
            updates.Add(s => bar.Value = total(s) > 0 ? Measures.Clamp(100 * (used(s) ?? 0) / total(s).Value) : 0);
            return Ui.Stack(Info(name, s => Display.Bytes(used(s)) + " / " + Display.Bytes(total(s))), bar.Gap(0, 4, 0, 5));
        }
        FrameworkElement Ranking(bool memory)
        {
            if (Current.Rows == 0) return new Border();
            var stack = Ui.Stack(Section(memory ? L.T("内存占用最高的进程") : L.T("CPU 占用最高的进程"), Ui.More(L.T("全部"), () => Go("Processes"))));
            var rows = new List<TextBlock[]>();
            for (int i = 1; i <= Current.Rows; i++)
            {
                var name = Ui.Label("", 12.5); var value = Ui.Label("", 12.5, memory ? "Lavender" : "Mint", true);
                rows.Add(new[] { name, value });
                stack.Children.Add(Ui.Pair(Ui.Columns(new[] { -24.0, 1 }, Ui.Label("0" + i, 11, "Subtle"), name), value).Gap(0, 4, 0, 4));
            }
            List<AppUsage> shown = null;
            double shownAt = double.NegativeInfinity;
            updates.Add(s =>
            {
                // A visible dashboard may request fresh process samples more often than this card.
                if (shown != null && !history.Frames.Last().BreakBefore && s.Apps.Count > 0 &&
                    (shown == s.Apps || s.Time - shownAt < Current.RankingRefresh - .05)) return;
                var top = s.Apps.Where(a => (memory ? a.Ram : a.Cpu).HasValue).OrderByDescending(a => memory ? a.Ram : a.Cpu).Take(rows.Count).ToList();
                shown = top.Count == 0 ? null : s.Apps;
                shownAt = s.Time;
                for (int i = 0; i < rows.Count; i++)
                {
                    var app = i < top.Count ? top[i] : null;
                    rows[i][0].Text = app != null ? app.Name : i == 0 ? (paused ? L.T("采集已暂停") : L.T("等待进程采样…")) : Display.Missing;
                    rows[i][1].Text = app == null ? "" : memory ? Display.Bytes(app.Ram) : Display.Percent(app.Cpu, true);
                }
            });
            return stack;
        }
        FrameworkElement CpuCard()
        {
            var processors = Ui.Stack();
            if (Current.Details)
            {
                var cores = new CoreBars { Height = 38 };
                updates.Add(s => { cores.Values = s.Cores; cores.InvalidateVisual(); });
                processors.Children.Add(Section(L.T("逻辑处理器"), Live(s => s.Cores.Length == 0 ? L.T("暂无读数") : s.Cores.Length + L.T(" 线程"), 12, "Muted")));
                processors.Children.Add(cores);
            }
            return Ui.Stack(Live(s => s.CpuName ?? Display.Missing, 12, "Muted").Gap(0, 0, 0, 9),
                Hero(Gauge("Mint", s => s.Cpu, s => s.CpuKernel), HeatInfo(L.T("温度"), s => s.CpuTemperature),
                    Info(L.T("估算频率"), s => Display.Ghz(s.FrequencyMHz)), Info(L.T("已运行"), s => Display.Uptime(s.Uptime))),
                Timeline(L.T("CPU 使用率"), Metric.Cpu, "Mint"),
                processors,
                Ui.Equal(Info(L.T("用户"), s => Display.Percent(s.CpuUser), "Mint"), Info(L.T("内核"), s => Display.Percent(s.CpuKernel), "Coral"),
                    Info(L.T("空闲"), s => Display.Percent(100 - s.Cpu))).Gap(0, 9), Ranking(false));
        }
        FrameworkElement MemoryCard()
        {
            return Ui.Stack(Hero(Gauge("Lavender", s => s.Memory), Info(L.T("已用"), s => Display.Bytes(s.RamUsed)),
                Info(L.T("可用"), s => Display.Bytes(s.RamAvailable)), Info(L.T("物理内存"), s => Display.Bytes(s.RamTotal))),
                Timeline(L.T("内存使用率"), Metric.Memory, "Lavender"), Meter(L.T("已提交"), s => s.Commit, s => s.CommitLimit, "Blue").Gap(0, 10),
                Current.Details ? (FrameworkElement)Ui.Stack(Info(L.T("系统缓存"), s => Display.Bytes(s.Cache)), Info(L.T("进程 / 线程"), s => s.Processes + " / " + s.Threads)) : new Border(), Ranking(true));
        }
        FrameworkElement GpuCard()
        {
            var list = Ui.Stack(); var s = history.Latest;
            if (s == null || s.Gpus.Count == 0) return Ui.Label(s == null ? L.T("正在读取显卡…") : L.T("未检测到支持的显示适配器。"), 13, "Muted");
            var selected = s.Card(InspectedGpu ?? history.CardId);
            int index = s.Gpus.IndexOf(selected);
            string accent = Current.Cards.ColorFor(selected, index, Current.Tint);
            mark.Stroke = Ui.Color(accent);
            if (s.Gpus.Count > 1)
            {
                double[] widths = { 1, -42, -62, -47, -42 };
                Func<string, TextBlock> title = text => Ui.Label(text, 11.5, "Muted");
                list.Children.Add(Ui.Columns(widths, title(L.T("设备")), title(L.T("负载")), title(L.T("已用显存")), title(L.T("温度")), title(L.T("功耗"))).Gap(7, 0, 7, 4));
                for (int i = 0; i < s.Gpus.Count; i++)
                {
                    int n = i;
                    var gpu = s.Gpus[n];
                    string color = Current.Cards.ColorFor(gpu, n, Current.Tint);
                    var row = Ui.Action("", () => { InspectedGpu = gpu.Id; SwitchCard("Gpu"); }, "Shortcut");
                    row.Content = Ui.Columns(widths, Ui.Columns(new[] { -24.0, 1 }, Ui.Brand(gpu), Ui.Label(gpu.Label(s, true), 12.5, color, true)),
                        Live(r => Display.Percent(r.Gpus[n].Load), 12.5, "Text", true),
                        Live(r => Display.Bytes(r.Gpus[n].MemoryUsed), 12),
                        Ui.Heat(updates, r => r.Gpus[n].Temperature, 12),
                        Live(r => Display.Number(r.Gpus[n].Watts, "0", " W"), 12));
                    row.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                    row.Background = i == index ? Ui.Color("Raised") : Brushes.Transparent;
                    row.ToolTip = gpu.Caption;
                    row.Margin = new Thickness(0); row.Padding = new Thickness(7, 6, 7, 6);
                    System.Windows.Automation.AutomationProperties.SetName(row, L.T("查看 GPU ") + n);
                    list.Children.Add(row);
                }
                var tag = Ui.Label(selected.Label(s) + (selected == history.Gpu ? L.T("   ·   主卡") : ""), 13, accent, true);
                list.Children.Add(Ui.Rule().Gap(0, 7, 0, 9));
                if (selected == history.Gpu) list.Children.Add(tag);
                else list.Children.Add(Ui.Pair(tag, Ui.More(L.T("设为主卡"), () => { if (GpuSelected != null) GpuSelected(selected.Id); })));
            }
            var caption = Ui.Label(selected.Caption, 12.5, "Muted");
            caption.TextWrapping = TextWrapping.Wrap;
            list.Children.Add(caption.Gap(0, 5, 0, 9));
            list.Children.Add(Hero(Gauge(accent, r => r.Gpus[index].Load), HeatInfo(L.T("温度"), r => r.Gpus[index].Temperature),
                Info(L.T("图形频率"), r => Display.Ghz(r.Gpus[index].Clock)), Info(L.T("功耗"), r => Display.Number(r.Gpus[index].Watts, "0.#", " W"))));
            list.Children.Add(Timeline(L.T("GPU 使用率"), Metric.Gpu, accent));
            list.Children.Add(Meter(L.T("专用显存"), r => r.Gpus[index].MemoryUsed, r => r.Gpus[index].MemoryTotal, accent).Gap(0, 11));
            if (!Current.Details) return list;
            list.Children.Add(Info(L.T("风扇转速"), r => Display.Percent(r.Gpus[index].Fan)));
            list.Children.Add(Info(L.T("数据来源"), r => r.Gpus[index].Source));
            return list;
        }
        FrameworkElement NetworkCard()
        {
            var m = Current;
            var down = Speed(L.T("下载"), "Down", "Blue", r => r.Download, m.Bits);
            var up = Speed(L.T("上传"), "Up", "Coral", r => r.Upload, m.Bits);
            var content = Ui.Stack((m.Invert ? Ui.Equal(up, down) : Ui.Equal(down, up)).Gap(0, 4),
                m.Invert ? Timeline(L.T("上传 / 下载"), Metric.Upload, "Coral", Metric.Download, "Blue") : Timeline(L.T("下载 / 上传"), Metric.Download, "Blue", Metric.Upload, "Coral"),
                Section(L.T("本次会话")), Info(L.T("累计下载"), r => Display.Bytes(r.Received)), Info(L.T("累计上传"), r => Display.Bytes(r.Sent)),
                Info(L.T("下载峰值"), r => Display.NetworkRate(history.Peak(Metric.Download, range), m.Bits)), Info(L.T("上传峰值"), r => Display.NetworkRate(history.Peak(Metric.Upload, range), m.Bits)));
            if (!m.Details) return content;
            content.Children.Add(Section(L.T("已连接接口")));
            if (history.Latest == null || history.Latest.Links.Count == 0) content.Children.Add(Ui.Label(L.T("暂无已连接的网络接口"), 13, "Muted"));
            else for (int i = 0; i < history.Latest.Links.Count; i++)
            {
                int index = i;
                content.Children.Add(Ui.Stack(Info(history.Latest.Links[i].Name, r => r.Links[index].Speed > 0 && r.Links[index].Speed < ulong.MaxValue ?
                    Display.Number(r.Links[index].Speed / 1000000.0, "0.#", " Mbps") : Display.Missing),
                    Live(r => Rates(r.Links[index].Download, r.Links[index].Upload, m, "      "), 12)).Gap(0, 0, 0, 6));
            }
            return content;
        }
        static string Rates(double? download, double? upload, Module m, string separator)
        {
            string down = "↓  " + Display.NetworkRate(download, m.Bits), up = "↑  " + Display.NetworkRate(upload, m.Bits);
            return m.Invert ? up + separator + down : down + separator + up;
        }
        FrameworkElement Speed(string label, string icon, string color, Func<Reading, double?> read, bool bits = false)
        {
            return Ui.Stack(Ui.Row(Ui.Icon(icon, color, 16), Ui.Label(label, 13, "Muted").Gap(6)), Live(s => Display.NetworkRate(read(s), bits), 19, color, true).Gap(0, 4));
        }
        FrameworkElement DiskCard()
        {
            string drive = Current.Capacity ? Current.Volume : "";
            Func<Metric, double?> read = key => history.Frames.Last().Get(key, null, drive);
            var view = Ui.Stack(Ui.Label(drive == "" ? L.T("全部本地卷") : drive + L.T(":  容量"), 12, "Muted").Gap(0, 0, 0, 6),
                Hero(Gauge("Coral", s => read(Metric.DiskUsed)), Info(L.T("已用"), s => Display.Bytes(read(Metric.DiskBytes))),
                Info(L.T("剩余"), s => Display.Bytes(read(Metric.DiskFree))), Info(L.T("全机活动时间"), s => Display.Percent(s.DiskBusy))),
                Timeline(L.T("全机读取 / 写入"), Metric.Read, "Blue", Metric.Write, "Coral"),
                Ui.Equal(Speed(L.T("全机读取"), "Down", "Blue", s => s.DiskRead), Speed(L.T("全机写入"), "Up", "Coral", s => s.DiskWrite)).Gap(0, 9));
            if (!Current.Details) return view;
            view.Children.Add(Section(L.T("本地卷")));
            if (history.Latest == null || history.Latest.Volumes.Count == 0) view.Children.Add(Ui.Label(L.T("未检测到本地卷"), 13, "Muted"));
            else for (int i = 0; i < history.Latest.Volumes.Count; i++)
            {
                int index = i; var v = history.Latest.Volumes[i];
                view.Children.Add(Meter(v.Name + "  " + v.Format, r => r.Volumes[index].Used, r => r.Volumes[index].Total, "Coral"));
            }
            return view;
        }
        FrameworkElement CoolingCard()
        {
            bool cpu = Current.Data == "CpuTemp" || Current.Data == "Auto" && history.Latest != null && history.Latest.CpuTemperature.HasValue;
            var view = Ui.Stack(Ui.Equal(Ui.Stack(Ui.Label(L.T("CPU 温度"), 12, "Muted"), Ui.Heat(updates, s => s.CpuTemperature, 21).Gap(0, 4)),
                Ui.Stack(Ui.Label(L.T("所选 GPU 温度"), 12, "Muted"), Ui.Heat(updates, s => history.Gpu == null ? null : history.Gpu.Temperature, 21).Gap(0, 4))));
            var latest = history.Latest;
            if (Current.Data == "Rpm") view.Children.Add(Timeline(L.T("最高转速 · RPM"), Metric.FanRpm, "Gold"));
            else if (cpu || (history.Gpu != null && history.Gpu.Temperature.HasValue))
                view.Children.Add(Timeline(cpu ? L.T("CPU 温度") : L.T("GPU 温度"), cpu ? Metric.CpuTemperature : Metric.GpuTemperature, cpu ? "Gold" : "Blue"));
            if (Current.Details)
            {
                view.Children.Add(Section(L.T("温度传感器")));
                view.Children.Add(Info("CPU", s => s.CpuTemperature.HasValue ? Display.Temperature(s.CpuTemperature) : L.T("无可用读数")));
                if (latest != null) for (int i = 0; i < latest.Gpus.Count; i++)
                {
                    int index = i;
                    var row = HeatInfo(latest.Gpus[i].Label(latest), s => s.Gpus[index].Temperature);
                    row.ToolTip = latest.Gpus[i].Name; view.Children.Add(row);
                }
            }
            view.Children.Add(Section(L.T("风扇转速")));
            if (latest == null || latest.Fans.Count == 0) view.Children.Add(Ui.Label(L.T("未检测到风扇传感器"), 13, "Muted"));
            else for (int i = 0; i < latest.Fans.Count; i++)
            {
                int index = i; var fan = latest.Fans[i];
                var bar = new ProgressBar { Foreground = Ui.Color("Gold"), Height = 5 };
                updates.Add(s => { var f = s.Fans[index]; bar.Visibility = f.Percent.HasValue ? Visibility.Visible : Visibility.Collapsed; bar.Value = f.Percent ?? 0; });
                var row = Info(fan.GpuId == null ? fan.Category + " · " + fan.Name : fan.Name, s => {
                    var f = s.Fans[index];
                    return (f.Rpm.HasValue ? Display.Number(f.Rpm, "0", " RPM") + "    " : "") + (f.Percent.HasValue ? Display.Percent(f.Percent) : f.Rpm.HasValue ? "" : Display.Missing);
                });
                row.ToolTip = fan.Hardware;
                view.Children.Add(Ui.Stack(row, bar.Gap(0, 3, 0, 7)));
            }
            return view;
        }
        FrameworkElement PowerCard()
        {
            bool battery = history.Latest != null && history.Latest.HasBattery;
            var view = Ui.Stack();
            if (battery)
            {
                view.Children.Add(Hero(Gauge("Mint", s => s.Charge), Info(L.T("供电"), s => s.Power), Info(L.T("状态"), s => s.Charging ? L.T("正在充电") : L.T("未充电")),
                    Info(L.T("预计剩余"), s => s.RemainingSeconds.HasValue ? Display.Uptime(TimeSpan.FromSeconds(s.RemainingSeconds.Value)) : Display.Missing)));
                if (Current.Data != "Watts") view.Children.Add(Timeline(L.T("剩余电量"), Metric.Charge, "Mint"));
            }
            else view.Children.Add(Ui.Row(Ui.Icon("Power", "Mint", 35), Ui.Stack(Live(s => s.Power, 22, "Text", true), Ui.Label(L.T("未检测到系统电池"), 12, "Muted")).Gap(14)).Gap(0, 8, 0, 8));
            if (Current.Data == "Watts") view.Children.Add(Timeline(L.T("所选 GPU 功耗 · W"), Metric.Watts, "Gold"));
            if (Current.Details)
            {
                view.Children.Add(Section(L.T("电源状态")));
                view.Children.Add(Info(L.T("节电模式"), r => r.Saving ? L.T("开启") : L.T("关闭")));
                view.Children.Add(Info(L.T("已运行"), r => Display.Uptime(r.Uptime)));
            }
            view.Children.Add(Info(L.T("所选 GPU 功耗"), r => Display.Number(history.Gpu == null ? null : history.Gpu.Watts, "0.#", " W")));
            return view;
        }
        FrameworkElement OverviewCard()
        {
            var view = Ui.Stack();
            foreach (var m in prefs.Modules.Where(m => m.Id != "Overview"))
            {
                var item = m;
                Metric? field = null;
                Func<Reading, string> format;
                switch (m.Id)
                {
                    case "Cpu": field = Metric.Cpu; format = r => Display.Percent(r.Cpu); break;
                    case "Gpu": field = Metric.Gpu; format = r => Display.Percent(history.Gpu == null ? null : history.Gpu.Load); break;
                    case "Memory": field = Metric.Memory; format = r => Display.Percent(r.Memory); break;
                    case "Disk": field = Metric.Disk; format = r => Display.Percent(r.DiskBusy); break;
                    case "Network": field = Metric.Download; format = r => Rates(r.Download, r.Upload, item, "\n"); break;
                    case "Cooling":
                        field = history.Latest != null && history.Latest.CpuTemperature.HasValue ? Metric.CpuTemperature : Metric.GpuTemperature;
                        format = r => r.CpuTemperature.HasValue ? "CPU  " + Display.Temperature(r.CpuTemperature) : history.Gpu != null && history.Gpu.Temperature.HasValue ? "GPU  " + Display.Temperature(history.Gpu.Temperature) : Display.Missing; break;
                    case "Power": format = Display.PowerText; break;
                    case "Bluetooth": format = r => L.T("查看设备"); break;
                    default: format = r => DateTime.Now.ToString("MM/dd  HH:mm"); break;
                }
                var button = Ui.Action("", () => SwitchCard(item.Id), "Shortcut");
                button.Margin = new Thickness(0); button.Padding = new Thickness(4, 6, 4, 6);
                button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                var label = Ui.Row(Ui.Icon(m.Id, m.Tint, 17), Ui.Label(m.Id == "Disk" ? L.T("磁盘活动") : m.Name, 13).Gap(9));
                bool network = field == Metric.Download;
                var value = Live(format, network ? 11.5 : 13, "Text", true); value.TextAlignment = TextAlignment.Right;
                var graph = Current.Details && field.HasValue ? (FrameworkElement)Chart(field.Value, m.Tint, 30,
                    network ? Metric.Upload : (Metric?)null, network ? "Coral" : null) : new Border { Height = 30 };
                button.Content = Ui.Columns(new[] { -100.0, 1, -105, -20 }, label, graph, value, Ui.Icon("Chevron", "Subtle", 13).Gap(7));
                System.Windows.Automation.AutomationProperties.SetName(button, m.Name + L.T("卡片"));
                view.Children.Add(button);
            }
            return view;
        }
        FrameworkElement BluetoothCard()
        {
            var view = Ui.Stack();
            var note = Ui.Label(L.T("显示 Windows 已记录的蓝牙设备和最近电量。设备可能已离线，未上报电量时显示“—”。"), 12, "Muted");
            note.TextWrapping = TextWrapping.Wrap;
            BluetoothMeter.Device[] last = null;
            view.Children.Add(Ui.Label(L.T("读取设备中…"), 13, "Muted"));
            updateClock = () =>
            {
                BluetoothMeter.Refresh(); var devices = BluetoothMeter.Devices;
                if (devices == null || devices == last) return;
                last = devices; view.Children.Clear();
                if (!Current.Details) devices = devices.Where(d => d.Level.HasValue).ToArray();
                if (devices.Length == 0) view.Children.Add(Ui.Label(L.T("暂无可显示的蓝牙设备"), 14, "Text", true).Gap(0, 10));
                foreach (var d in devices)
                {
                    view.Children.Add(Ui.Pair(Ui.Label(d.Name), Ui.Label(Display.Percent(d.Level), 14, "Blue", true)).Gap(0, 9, 0, 6));
                    if (d.Level.HasValue) view.Children.Add(new ProgressBar { Value = d.Level.Value, Foreground = Ui.Color("Blue") });
                }
            };
            return Ui.Stack(view, note.Gap(0, 16));
        }
        FrameworkElement ClockCard()
        {
            var time = Ui.Label("", 32, "Text", true); var month = Ui.Label("", 14, "Text", true);
            var days = new UniformGrid { Columns = 7 };
            DateTime current = DateTime.MinValue;
            int offset = 0;
            Action fill = () =>
            {
                current = DateTime.Today;
                var first = new DateTime(current.Year, current.Month, 1).AddMonths(offset);
                month.Text = first.ToString(L.T("yyyy 年 M 月"), L.Culture); days.Children.Clear();
                foreach (char day in Current.Details ? L.T("一二三四五六日") : L.T("日一二三四五六")) days.Children.Add(Ui.Label(day.ToString(), 12, "Muted").CenterDate());
                int skip = ((int)first.DayOfWeek + (Current.Details ? 6 : 0)) % 7;
                for (int i = 0; i < 42; i++)
                {
                    DateTime date = first.AddDays(i - skip);
                    bool today = date == current;
                    var text = Ui.Label(date.Day.ToString(), 13, today ? "Canvas" : date.Month != first.Month ? "Subtle" : "Text", today);
                    days.Children.Add(new Border { Width = 30, Height = 30, CornerRadius = new CornerRadius(15),
                        Margin = new Thickness(0, 2, 0, 2), Background = today ? Ui.Color("Lavender") : Brushes.Transparent, Child = text.CenterDate() });
                }
            };
            var todayBtn = Ui.Action(L.T("今天"), () => { offset = 0; fill(); }, "Shortcut"); todayBtn.Margin = new Thickness(1);
            var nav = Ui.Row(IconButton("Back", L.T("上月"), () => { offset = Math.Max(-1200, offset - 1); fill(); }), todayBtn,
                IconButton("Chevron", L.T("下月"), () => { offset = Math.Min(1200, offset + 1); fill(); }));
            updateClock = () => { time.Text = DateTime.Now.ToString(Current.Seconds ? "HH:mm:ss" : "HH:mm"); if (current != DateTime.Today) fill(); };
            updateClock();
            return Ui.Stack(Ui.Pair(time, Ui.Label(L.T("本地时间"), 13, "Lavender")), Ui.Label(TimeZoneInfo.Local.DisplayName, 12, "Muted"),
                Ui.Rule().Gap(0, 13, 0, 6), Ui.Pair(month, nav).Gap(0, 2, 0, 9), days);
        }
    }
    internal static class DateLabels
    {
        internal static TextBlock CenterDate(this TextBlock text) { text.TextAlignment = TextAlignment.Center; return text; }
    }
}
