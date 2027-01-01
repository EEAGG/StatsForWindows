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
        internal readonly LoadLog Log;
        bool editLoad;
        LoadSnapshot selectedLoad;
        ContentControl records;
        internal void CaptureLoad(bool gap)
        {
            if (Log.Capture(history, prefs, gap) && Page == "LoadLog" && !editLoad)
                records.Content = LoadRecords();
        }
        FrameworkElement LoadPage()
        {
            var tabs = Choices(new[] { L.T("历史快照"), L.T("记录条件") }, editLoad ? 1 : 0,
                i => { editLoad = i == 1; ShowPage(Page); });
            var enabled = Named(Switch(prefs.RecordLoad, value => {
                prefs.RecordLoad = value; Log.Reset(); Save();
            }), L.T("自动记录"));
            var header = Ui.Pair(tabs, Ui.Row(Ui.Label(L.T("自动记录"), 13, "Text", true).Gap(0, 0, 10), enabled));
            var error = Ui.Label(L.T("本地记录读取或保存失败，请检查文件权限或清空记录。"), 12, "Coral");
            error.Visibility = Log.Failed ? Visibility.Visible : Visibility.Collapsed;
            updates.Add(s => error.Visibility = Log.Failed ? Visibility.Visible : Visibility.Collapsed);
            records = new ContentControl { Content = editLoad ? LoadOptions() : LoadRecords(),
                HorizontalContentAlignment = HorizontalAlignment.Stretch };
            return Ui.Stack(header.Gap(0, 0, 0, 12), error, records);
        }

        FrameworkElement Threshold(string name, int value, Action<int> change)
        {
            return Setting(name, Choices(Preferences.Limits.Select(n => n == 0 ? L.T("关闭") : n + "%").ToArray(),
                Array.IndexOf(Preferences.Limits, value), i => { change(Preferences.Limits[i]); Log.Reset(); Save(); }));
        }
        FrameworkElement LoadOptions()
        {
            return Ui.Panel(Ui.Stack(
                Ui.Title(L.T("触发阈值"), "LoadLog", "Gold").Gap(0, 0, 0, 9),
                Threshold("CPU", prefs.CpuLimit, n => prefs.CpuLimit = n),
                Threshold("RAM", prefs.RamLimit, n => prefs.RamLimit = n),
                Threshold("GPU", prefs.GpuLimit, n => prefs.GpuLimit = n),
                Setting(L.T("持续时间"), Choices(Preferences.Delays.Select(n => n == 0 ? L.T("立即") : n + L.T(" 秒")).ToArray(),
                    Array.IndexOf(Preferences.Delays, prefs.HoldSeconds), i => {
                        prefs.HoldSeconds = Preferences.Delays[i]; Log.Reset(); Save();
                    })),
                Setting(L.T("最多保留"), Choices(Preferences.Counts.Select(n => n.ToString()).ToArray(),
                    Array.IndexOf(Preferences.Counts, prefs.KeepCount), i => {
                        int count = Preferences.Counts[i];
                        if (Log.Items.Count > count && !ConfirmLog(L.T("将删除超出上限的较早快照，继续吗？")))
                        { ShowPage(Page); return; }
                        prefs.KeepCount = count; Log.Limit(count); Save();
                    })),
                Ui.Rule().Gap(0, 10, 0, 10),
                Hint(L.T("任一指标持续达到阈值时记录，每张显卡独立计时。同一指标每分钟最多记录一次。")),
                Hint(L.T("仅在本机保存系统读数、进程名和 PID。关闭后保留已有记录，可在历史快照中清空。"))));
        }
        bool ConfirmLog(string question)
        {
            return MessageBox.Show(this, question, L.T("高占用记录"), MessageBoxButton.YesNo,
                MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;
        }

        FrameworkElement LoadRecords()
        {
            var clear = Ui.Action(L.T("清空记录"), () => {
                if (!ConfirmLog(L.T("永久删除本机所有高占用快照？"))) return;
                Log.Clear(); PublishDashboard(); selectedLoad = null; records.Content = LoadRecords();
            }, "Shortcut");
            clear.IsEnabled = Log.Items.Count > 0 || Log.Failed;
            var header = Ui.Pair(Ui.Label(L.T("历史快照") + "   " + Log.Items.Count + " / " + prefs.KeepCount,
                13, "Muted", true), clear);
            if (Log.Items.Count == 0)
                return Ui.Panel(Ui.Stack(header, Ui.Title(L.T("暂无记录"), "LoadLog", "Gold").Gap(0, 16, 0, 8),
                    Hint(L.T("在记录条件中设置阈值并开启自动记录，可回看触发时的系统状态和此前 30 秒的趋势。")),
                    Hint(L.T("仅在本机保存系统读数、进程名和 PID。关闭后保留已有记录，可在历史快照中清空。")),
                    Ui.Action(L.T("记录条件"), () => { editLoad = true; ShowPage(Page); }).Gap(0, 8)));
            if (!Log.Items.Contains(selectedLoad)) selectedLoad = null;
            var chosen = selectedLoad ?? Log.Items[0];
            int index = Log.Items.IndexOf(chosen), first = index / 7 * 7;
            Action<int> select = i => { selectedLoad = i <= 0 ? null : Log.Items[i]; records.Content = LoadRecords(); };
            var recent = Ui.Action("‹", () => select(first - 7));
            var older = Ui.Action("›", () => select(first + 7));
            recent.IsEnabled = first > 0; older.IsEnabled = first + 7 < Log.Items.Count;
            var list = Ui.Stack(Ui.Pair(Ui.Label((first / 7 + 1) + " / " + ((Log.Items.Count + 6) / 7), 13, "Muted"),
                Ui.Row(recent, older.Gap(5))).Gap(0, 0, 0, 5));
            foreach (var item in Log.Items.Skip(first).Take(7))
            {
                var caption = Ui.Label(item.Reason, 12, item == chosen ? "Mint" : "Muted");
                caption.Width = 150; caption.ToolTip = item.Reason;
                var button = ChoiceCard(item.Stamp, Ui.Stack(Ui.Label(item.Stamp, 13, "Text", true), caption.Gap(0, 3)),
                    item == chosen, () => select(Log.Items.IndexOf(item)));
                list.Children.Add(button.Gap(0, 5));
            }
            return Ui.Stack(header.Gap(0, 0, 0, 8), Ui.Columns(new[] { -185.0, 1 }, list.Gap(0, 0, 12), SnapshotDetail(chosen)));
        }

        static FrameworkElement SnapshotDetail(LoadSnapshot d)
        {
            var box = Ui.Stack(Ui.Pair(Ui.Label(d.Stamp, 16, "Text", true),
                Ui.Label(d.Hold == 0 ? L.T("立即") : "≥ " + d.Hold + L.T(" 秒"), 12, "Muted")),
                new TextBlock { Text = d.Reason, Foreground = Ui.Color("Gold"), TextWrapping = TextWrapping.Wrap, FontSize = 13 }.Gap(0, 4, 0, 10));
            var labels = Ui.Row(Ui.Label("● CPU", 12, "Mint"), Ui.Label("● RAM", 12, "Lavender").Gap(14),
                Ui.Label("● " + L.T("最高 GPU 占用"), 12, "Gold").Gap(14));
            box.Children.Add(Ui.Pair(labels, Ui.Label("−30 s    →    0 s", 12, "Muted")));
            box.Children.Add(new LoadPlot(d).Gap(0, 5, 0, 7));
            Action<string,string,string> pair = (title, value, color) =>
                box.Children.Add(Ui.Pair(Ui.Label(title, 12.5, color, true), Ui.Label(value, 12.5)).Gap(0, 3, 0, 3));
            pair("CPU", Display.Percent(d.Cpu) + "    " + Display.Temperature(d.Temp), "Mint");
            pair("RAM", Display.Percent(d.Ram) + "    " + Display.Bytes(d.Used), "Lavender");
            foreach (var card in d.Cards)
                pair(card.Name, Display.Percent(card.Load) + "   " + Display.Bytes(card.Vram) + "   " +
                    Display.Temperature(card.Temp) + "   " + Display.Number(card.Watts, "0.#", " W"), "Gold");
            pair(L.T("读 / 写"), Display.Rate(d.Read) + "  /  " + Display.Rate(d.Write), "Muted");
            pair(L.T("网络"), "↓ " + Display.Rate(d.Down) + "    ↑ " + Display.Rate(d.Up), "Muted");
            box.Children.Add(Ui.Rule().Gap(0, 10, 0, 8));
            Action<string,string,string,string> row = (app, pid, cpu, ram) =>
                box.Children.Add(Ui.Columns(new[] { 2.0, 1, 1, 1 }, Ui.Label(app, 12.5), Ui.Label(pid, 12, "Muted"),
                    Ui.Label(cpu, 12.5, "Mint"), Ui.Label(ram, 12.5, "Lavender")).Gap(0, 2, 0, 2));
            row(L.T("高占用进程"), "PID", "CPU", "RAM");
            foreach (var app in d.Apps) row(app.Name, app.Pid.ToString(), Display.Percent(app.Cpu, true), Display.Bytes(app.Ram));
            return Ui.Panel(box);
        }

        sealed class LoadPlot : FrameworkElement
        {
            readonly LoadSnapshot data;
            internal LoadPlot(LoadSnapshot d) { data = d; Height = 85; }
            protected override void OnRender(DrawingContext dc)
            {
                dc.DrawRoundedRectangle(Ui.Color("Canvas"), null, new Rect(RenderSize), 5, 5);
                Action<Func<LoadSnapshot.Point,double?>,string> line = (get, key) => {
                    Point? last = null;
                    var pen = new Pen(Ui.Color(key), 1.7);
                    foreach (var frame in data.Trend)
                    {
                        double? value = get(frame);
                        if (!value.HasValue) { last = null; continue; }
                        var pt = new Point(3 + (ActualWidth - 6) * (1 - frame.Age / 30),
                            3 + (Height - 6) * (1 - Measures.Clamp(value.Value) / 100));
                        if (last.HasValue) dc.DrawLine(pen, last.Value, pt);
                        if (!last.HasValue || frame.Age == 0) dc.DrawEllipse(pen.Brush, null, pt, 2, 2);
                        last = pt;
                    }
                };
                line(t => t.Cpu, "Mint"); line(t => t.Ram, "Lavender"); line(t => t.Gpu, "Gold");
            }
        }
    }
}
