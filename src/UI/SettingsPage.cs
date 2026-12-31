using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Stats.UI;
using Stats.Monitoring;

namespace Stats
{
    public partial class MainWindow
    {
        static DockPanel Option(string name, string description, FrameworkElement control)
        {
            var text = Ui.Label(description, 12.5, "Muted");
            text.TextWrapping = TextWrapping.Wrap;
            control.VerticalAlignment = VerticalAlignment.Center;
            System.Windows.Automation.AutomationProperties.SetName(control, name);
            return Ui.Pair(Ui.Stack(Ui.Label(name, 14, "Text", true), text.Gap(0, 4, 20)), control).Gap(0, 15, 0, 15);
        }
        static CheckBox Switch(bool state, Action<bool> changed)
        {
            var toggle = new CheckBox { Style = Ui.Style("Switch"), IsChecked = state };
            toggle.Click += delegate { changed(toggle.IsChecked == true); };
            return toggle;
        }
        CheckBox liteSwitch;
        TextBlock liteDescription;
        string liteStatus;
        internal void SetLiteStatus(string message)
        {
            liteStatus = message;
            if (liteDescription != null) liteDescription.Text = prefs.Lite ? message ?? L.T("正在连接主任务栏…") : L.T("将实时数据嵌入主任务栏。隐藏主窗口后，刷新间隔至少为 2 秒。");
        }
        internal void ToggleLite()
        {
            prefs.Lite = !prefs.Lite;
            if (liteSwitch != null) liteSwitch.IsChecked = prefs.Lite;
            SetLiteStatus(liteStatus);
            Save();
        }
        internal event Action<string> PreviewRequested;
        static string FieldName(string value)
        {
            switch (value)
            {
                case "Load": return L.T("使用率"); case "User": return L.T("用户占用"); case "Kernel": return L.T("内核占用");
                case "Clock": return L.T("频率"); case "CpuTemp": return L.T("CPU 温度"); case "Used": return L.T("已用");
                case "Free": return L.T("可用"); case "Commit": return L.T("已提交"); case "Vram": return L.T("显存占用");
                case "GpuTemp": return L.T("GPU 温度"); case "Watts": return L.T("功耗"); case "Auto": return L.T("自动温度");
                case "VramUsed": return L.T("已用显存");
                case "Rpm": return L.T("风扇转速"); case "Busy": return L.T("活动时间"); case "IO": return L.T("读 / 写");
                case "Both": return L.T("上下行"); case "Down": return L.T("仅下载"); case "Up": return L.T("仅上传");
                case "Charge": return L.T("电量"); case "Supply": return L.T("电源状态"); case "Low": return L.T("最低电量");
                case "Count": return L.T("设备数量"); case "Date": return L.T("日期"); case "Weekday": return L.T("星期");
                case "Time": return L.T("时钟"); case "CpuRam": return "CPU + RAM"; case "CpuGpu": return "CPU + GPU";
                case "GpuRam": return "GPU + RAM"; default: return value;
            }
        }
        FrameworkElement StartupOptions()
        {
            var startup = Switch(false, enabled =>
            {
                try { Preferences.LaunchAtLogin = enabled; }
                catch (Exception ex) { MessageBox.Show(this, L.T("无法更改登录启动项：") + ex.Message, "Stats"); ShowPage("Settings"); }
            });
            try { startup.IsChecked = Preferences.LaunchAtLogin; }
            catch (System.Security.SecurityException) { startup.IsEnabled = false; }
            var language = Ui.Segments(new[] { L.T("跟随系统"), "简体中文", "繁體中文", "English" },
                Array.IndexOf(L.Options, prefs.Language), i => { prefs.Language = L.Options[i]; Save(); });
            var restart = Ui.Action(L.T("重新启动"), () => { if (RestartRequested != null) RestartRequested(false); });
            var languages = Ui.Panel(Ui.Stack(Ui.Pair(Ui.Label(L.Culture.TwoLetterISOLanguageName == "en" ? "Language" : L.T("界面语言") + "  /  Language", 14, "Text", true), language),
                Ui.Pair(Ui.Label(L.T("重启 Stats 后生效。"), 12.5, "Muted"), restart).Gap(0, 8)));
            var behavior = Ui.Panel(Ui.Stack(Ui.Title(L.T("启动与窗口"), "Monitor", "Blue").Gap(0, 0, 0, 4),
                Option(L.T("登录 Windows 时启动"), L.T("仅为当前用户启用，登录后静默运行到托盘。"), startup), Ui.Rule(),
                Option(L.T("手动启动时隐藏主窗口"), L.T("从托盘图标打开 Stats。"), Switch(prefs.StartHidden, enabled => { prefs.StartHidden = enabled; Save(); })), Ui.Rule(),
                Option(L.T("关闭窗口时最小化到托盘"), L.T("关闭此选项后，点击窗口关闭按钮将退出程序。"), Switch(prefs.ToTray, enabled =>
                {
                    prefs.ToTray = enabled;
                    CloseButton.ToolTip = enabled ? L.T("隐藏到系统托盘") : L.T("退出 Stats");
                    Save();
                }))));
            var quit = Ui.Action(L.T("退出 Stats"), () => { if (QuitRequested != null) QuitRequested(); });

            var version = typeof(MainWindow).Assembly.GetName().Version.ToString(3);
            return Ui.Stack(languages.Gap(0, 0, 0, 14), behavior.Gap(0, 0, 0, 14), Ui.Panel(Ui.Pair(Ui.Stack(Ui.Label("Stats for Windows   " + version, 14, "Text", true),
                Ui.Label(L.T("监控数据仅在本机处理。"), 12.5, "Muted").Gap(0, 5)), quit)));
        }

        int settingsTab;
        string selectedModule;
        bool examplePresets;
        string sourceSignature;
        string SettingsSources(Reading sample)
        {
            if (sample == null || selectedModule == null) return "";
            var m = prefs.Find(selectedModule);
            string key = m.Range.ToString() + "|" + NeedsSample(m) + "|" + history.CardId + "|" + string.Join(",", sample.Gpus.Select(g => g.Id));
            if (m.Id == "Disk") return key + string.Join(",", sample.Volumes.Select(v => v.Name));
            if (m.Id == "Power") return key + sample.HasBattery;
            if (m.Data == "CpuTemp") return key + sample.CpuTemperature.HasValue;
            return key;
        }
        bool RefreshSources(Reading sample)
        {
            if (settingsTab != 0 || sourceSignature == SettingsSources(sample)) return false;
            double offset = Scroll.VerticalOffset;
            ShowPage("Settings");
            Scroll.ScrollToVerticalOffset(offset);
            return true;
        }
        void OpenModuleOptions(object sender, RoutedEventArgs e) { ConfigureModule(Page); }
        internal void ConfigureModule(string id)
        {
            selectedModule = id;
            OpenSettingsTab(0);
        }
        internal void OpenSettingsTab(int index)
        {
            settingsTab = index;
            Navigate("Settings");
        }
        void ApplySettings()
        {
            double offset = Scroll.VerticalOffset;
            Save();
            ShowPage("Settings");
            Scroll.ScrollToVerticalOffset(offset);
        }
        static T Named<T>(T control, string label) where T : FrameworkElement
        {
            System.Windows.Automation.AutomationProperties.SetName(control, label);
            return control;
        }
        static FrameworkElement Hint(string text)
        {
            var hint = Ui.Label(text, 12, "Muted");
            hint.TextWrapping = TextWrapping.Wrap;
            return hint.Gap(0, 2, 0, 5);
        }
        static FrameworkElement Setting(string title, FrameworkElement choice)
        {
            choice.VerticalAlignment = VerticalAlignment.Center;
            return Ui.Pair(Ui.Label(title, 13), Named(choice, title)).Gap(0, 5, 0, 5);
        }
        static Border Choices(string[] names, int index, Action<int> change)
        {
            var box = Ui.Segments(names, index, change);
            foreach (RadioButton b in ((StackPanel)box.Child).Children) b.Padding = new Thickness(9, 4, 9, 4);
            return box;
        }
        static Button ChoiceCard(string name, FrameworkElement content, bool active, Action choose)
        {
            var button = Named(Ui.Action("", choose), name);
            button.Content = content;
            button.Padding = new Thickness(4, 6, 4, 6);
            button.Background = Ui.Color(active ? "MintBg" : "Canvas");
            button.BorderBrush = Ui.Color(active ? "Mint" : "Edge");
            button.ToolTip = name + (active ? L.T(" · 已选") : "");
            return button;
        }
        static Border BadgeExamples(string metric, TrayStyle style, bool light)
        {
            var row = Ui.Row(); row.HorizontalAlignment = HorizontalAlignment.Center;
            foreach (var n in new[] { "7", "56", "100" })
            {
                var image = new Image { Source = Tray.Preview(n, metric, style, light, 24), Width = 24, Height = 24, SnapsToDevicePixels = true };
                row.Children.Add(image.Gap(10, 0, 10));
            }
            return new Border { Background = light ? Brushes.WhiteSmoke : Ui.Color("Rail"), CornerRadius = new CornerRadius(6), Padding = new Thickness(7, 10, 7, 10), Child = row };
        }
        FrameworkElement TrayOptions()
        {
            int[] seconds = { 1, 2, 5 };
            string[] icons = { "Cpu", "Memory", "Gpu", "Logo" };
            var intervals = Ui.Segments(new[] { L.T("1 秒"), L.T("2 秒"), L.T("5 秒") }, Array.IndexOf(seconds, prefs.Interval), i => { prefs.Interval = seconds[i]; Save(); });
            var tray = Ui.Segments(new[] { "CPU", L.T("内存"), "GPU", L.T("应用图标") }, Array.IndexOf(icons, prefs.Tray), i => { prefs.Tray = icons[i]; ApplySettings(); });
            var body = Ui.Stack(Ui.Title(L.T("系统托盘"), "Monitor", "Lavender"),
                Option(L.T("托盘内容"), L.T("单击托盘图标打开组合总览，右键可暂停采集或退出。"), tray));
            if (prefs.Tray != "Logo")
            {
                var samples = new List<FrameworkElement>();
                foreach (var kind in new[] { TrayStyle.Meter, TrayStyle.Plain, TrayStyle.Accent })
                {
                    var style = kind;
                    string title = style == TrayStyle.Meter ? L.T("数字 + 进度条") : style == TrayStyle.Plain ? L.T("纯数字") : L.T("彩色数字");
                    var label = Ui.Label(title, 13, prefs.Badge == style ? "Mint" : "Text", true);
                    label.TextAlignment = TextAlignment.Center;
                    var content = Ui.Stack(BadgeExamples(prefs.Tray, style, false), BadgeExamples(prefs.Tray, style, true).Gap(0, 5), label.Gap(0, 9, 0, 3));
                    var button = ChoiceCard(title, content, prefs.Badge == style, () => { prefs.Badge = style; ApplySettings(); });
                    button.Padding = new Thickness(10); button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                    samples.Add(button);
                }
                body.Children.Add(Ui.Rule());
                body.Children.Add(Ui.Label(L.T("数字样式"), 14, "Text", true).Gap(0, 15, 0, 6));
                body.Children.Add(Hint(L.T("数字代表使用率百分比。下方示例展示深浅色任务栏中的效果，实际颜色自动跟随系统。")));
                body.Children.Add(Ui.Equal(samples.ToArray()).Gap(0, 10, 0, 4));
            }
            return Ui.Stack(Ui.Panel(body), Ui.Panel(Ui.Stack(Ui.Title(L.T("数据采集"), "Processes", "Mint"),
                Option(L.T("全局采样间隔"), L.T("轻量模式下，隐藏或最小化主窗口后至少间隔 2 秒。"), intervals), Ui.Rule(),
                Hint(L.T("各模块按设定间隔显示最新样本，刷新速度受全局采样间隔和设备上报频率限制。")).Gap(0, 13))).Gap(0, 14));
        }
        FrameworkElement SettingsPage()
        {
            var tabs = Choices(new[] { L.T("任务栏模块"), L.T("托盘与采集"), L.T("启动与窗口"), L.T("更新"), L.T("浏览器") }, settingsTab, OpenSettingsTab);
            tabs.Background = Ui.Color("Surface"); tabs.HorizontalAlignment = HorizontalAlignment.Left;
            liteSwitch = Named(Switch(prefs.Lite, _ => ToggleLite()), L.T("轻量模式"));
            var header = Ui.Pair(tabs, Ui.Row(Ui.Label(L.T("轻量模式"), 13, "Text", true).Gap(0, 0, 10), liteSwitch));
            return Ui.Stack(header.Gap(0, 0, 0, 13), settingsTab == 0 ? TaskbarOptions() : settingsTab == 1 ? TrayOptions() : settingsTab == 2 ? StartupOptions() : settingsTab == 3 ? UpdatesPage() : DashboardPage());
        }
        FrameworkElement TaskbarOptions()
        {
            if (selectedModule == null) selectedModule = prefs.Modules.First(m => m.Enabled).Id;
            sourceSignature = SettingsSources(history.Latest);
            var selected = prefs.Find(selectedModule);
            var image = new Image { Height = 38, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Left, SnapsToDevicePixels = true };
            var strip = new TaskbarTiles(prefs, 1600, history);
            string hovered = null;
            Action preview = () => image.Source = strip.Render(history, strip.Width, 38, false, false, hovered);
            Func<double, TaskbarTiles.Cell> at = x => strip.At((int)Math.Floor(x), (int)Math.Round(image.ActualWidth));
            image.Cursor = System.Windows.Input.Cursors.Hand;
            image.MouseMove += (sender, e) =>
            {
                var cell = at(e.GetPosition(image).X);
                var id = cell == null ? null : cell.Target;
                if (id == hovered) return;
                hovered = id;
                preview();
            };
            image.MouseLeave += delegate { hovered = null; preview(); };
            image.MouseLeftButtonUp += (sender, e) =>
            {
                var cell = at(e.GetPosition(image).X);
                if (cell != null) ConfigureModule(cell.Id);
            };
            preview();
            updates.Add(s => {
                if (selected.Id == "Bluetooth" || prefs.Find("Bluetooth").Enabled) BluetoothMeter.Refresh();
                preview();
            });
            liteDescription = Ui.Label("", 12, "Muted");
            SetLiteStatus(liteStatus);
            var reset = Ui.Action(L.T("恢复默认"), () => {
                prefs.Modules = Module.Defaults(); selectedModule = "Cpu"; prefs.Monochrome = false; ApplySettings();
            }, "Shortcut");
            var color = Choices(new[] { L.T("彩色"), L.T("单色") }, prefs.Monochrome ? 1 : 0, i => { prefs.Monochrome = i == 1; ApplySettings(); });
            var previewBar = Ui.Panel(Ui.Stack(Ui.Pair(Ui.Pair(Ui.Row(Ui.Label(L.T("任务栏预览"), 14, "Text", true), Ui.Label(L.T("悬停查看读数，点击配置模块"), 12, "Muted").Gap(12)), reset.Gap(0, 0, 10)), color),
                image.Gap(0, 7, 0, 6), Ui.Pair(liteDescription, Named(Choices(new[] { L.T("左侧"), L.T("右侧") }, prefs.TaskbarLeft ? 0 : 1, i => { prefs.TaskbarLeft = i == 0; Save(); }), L.T("任务栏位置")))));
            previewBar.Padding = new Thickness(16, 10, 16, 11);
            var rail = Ui.Stack();
            int enabled = prefs.Modules.Count(m => m.Enabled);
            rail.Children.Add(Ui.Pair(Ui.Label(L.T("显示模块"), 13, "Muted", true), Ui.Label(enabled + " / " + prefs.Modules.Count, 12, "Muted")).Gap(9, 7, 9, 10));
            foreach (var item in prefs.Modules)
            {
                var m = item;
                var show = Named(Switch(m.Enabled, flag => { m.Enabled = flag; selectedModule = m.Id; ApplySettings(); }), L.T("显示") + m.Name);
                show.IsEnabled = !m.Enabled || enabled > 1;
                if (!show.IsEnabled) show.ToolTip = L.T("请至少保留一个任务栏模块");
                var select = Named(Ui.Action("", () => ConfigureModule(m.Id), "Shortcut"), L.T("配置") + m.Name);
                select.Content = Ui.Row(Ui.Icon(m.Id, m.Tint, 16), Ui.Label(m.Name, 13, m == selected ? "Mint" : "Text", m == selected).Gap(8));
                select.HorizontalContentAlignment = HorizontalAlignment.Left; select.Margin = new Thickness(0);
                select.Padding = new Thickness(9, 9, 4, 9);
                rail.Children.Add(new Border { Background = m == selected ? Ui.Color("MintBg") : Brushes.Transparent, CornerRadius = new CornerRadius(7),
                    Child = Ui.Pair(select, show.Gap(0, 0, 8)), Margin = new Thickness(0, 1, 0, 1) });
            }
            var list = Ui.Panel(rail); list.VerticalAlignment = VerticalAlignment.Top; list.Padding = new Thickness(7);
            var editor = Ui.Panel(ModuleEditor(selected)); editor.Padding = new Thickness(16, 11, 16, 13); editor.VerticalAlignment = VerticalAlignment.Top;
            return Ui.Stack(previewBar, Ui.Columns(new[] { -193.0, 1 }, list.Gap(0, 0, 12), editor).Gap(0, 12));
        }
        Button MoveModule(Module m, int delta)
        {
            int from = prefs.Modules.IndexOf(m), to = from + delta;
            string name = (delta < 0 ? L.T("上移") : L.T("下移")) + m.Name;
            var button = Named(Ui.Action("", () =>
            {
                prefs.Modules.RemoveAt(from); prefs.Modules.Insert(to, m); ApplySettings();
            }, "IconButton"), name);
            button.Content = Ui.Icon(delta < 0 ? "Up" : "Down", "Muted", 15);
            button.IsEnabled = to >= 0 && to < prefs.Modules.Count;
            button.ToolTip = name + L.T(" · 靠前的模块优先显示");
            return button;
        }
        static string StyleName(Module m, TileStyle style)
        {
            switch (style)
            {
                case TileStyle.Compact: return L.T("紧凑读数");
                case TileStyle.Value: return L.T("图标读数");
                case TileStyle.Device:
                    switch (m.Id)
                    {
                        case "Cpu": return L.T("芯片填充");
                        case "Memory": return L.T("内存条");
                        case "Gpu": return L.T("显卡面板");
                        case "Disk": return L.T("磁盘面板");
                        default: return L.T("电池电量");
                    }
                case TileStyle.Cores: return L.T("逐核负载");
                case TileStyle.Heat: return L.T("核心热图");
                case TileStyle.Graph: return L.T("趋势图");
                case TileStyle.Activity: return L.T("历史柱图");
                case TileStyle.Bar: return L.T("分段条");
                case TileStyle.Ring: return L.T("圆环");
                case TileStyle.Pie: return m.CpuLoad ? L.T("负载构成") : L.T("饼图");
                case TileStyle.Dial: return L.T("指针表");
                case TileStyle.Analog: return L.T("模拟时钟");
                case TileStyle.Twin: return L.T("双圆环");
                case TileStyle.GpuPair: return L.T("双行读数");
                case TileStyle.GpuRings: return L.T("负载与显存");
                default: throw new ArgumentOutOfRangeException("style");
            }
        }
        bool NeedsSample(Module m)
        {
            var first = m.Cards == null ? null : m.Cards.Visible(history.Latest, history.CardId).FirstOrDefault();
            if (m.Cards != null && first == null) return true;
            var reading = TileReadout.Read(m, history, DateTime.Now, first == null ? null : first.Id);
            return reading.Value == Display.Missing || reading.SecondValue == Display.Missing ||
                (m.Data == "Charge" && !reading.Level.HasValue) ||
                (m.CpuLoad && !TileGraphic.Available(TileStyle.Cores, reading));
        }
        FrameworkElement StyleOptions(Module m)
        {
            var styles = m.Styles.ToArray();
            int columns = styles.Length > 5 ? (styles.Length + 1) / 2 : styles.Length;
            var choices = new System.Windows.Controls.Primitives.UniformGrid { Columns = columns };
            bool missing = NeedsSample(m);
            bool demo = missing || (examplePresets && m.Id != "Clock");
            var source = demo ? PresetSamples.Create(m) : history;
            var example = demo ? PresetSamples.Read(m, source) : null;
            var gpu = m.Cards == null ? null : demo ? source.Gpu : m.Cards.Visible(source.Latest, source.CardId).FirstOrDefault();
            foreach (var kind in styles)
            {
                var style = kind;
                string name = StyleName(m, style);
                var tile = new TaskbarTiles(m, style, prefs.Monochrome, example, source.Latest, gpu);
                var sample = new Image { Height = 38, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly,
                    SnapsToDevicePixels = true, HorizontalAlignment = HorizontalAlignment.Center };
                Action draw = () => sample.Source = tile.Render(source, tile.Width, 38, false, false);
                draw();
                if (!demo) updates.Add(s => draw());
                var label = Ui.Label(name, 12, m.Style == style ? "Mint" : "Muted", true);
                label.TextAlignment = TextAlignment.Center;
                var b = ChoiceCard(name, Ui.Stack(sample, label.Gap(0, 2)), m.Style == style, () => { m.Style = style; ApplySettings(); });
                b.Padding = new Thickness(3, 4, 3, 6);
                b.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                b.Margin = new Thickness(3);
                choices.Children.Add(b);
            }
            var heading = Ui.Label(L.T("样式预设"), 13);
            FrameworkElement header = heading;
            if (missing)
                header = Ui.Pair(heading, Ui.Label(L.T("读数不全，下方预设使用示例数据"), 12, "Gold"));
            else if (m.Id != "Clock")
            {
                var modes = Choices(new[] { L.T("实时"), L.T("示例数据") }, demo ? 1 : 0, i =>
                {
                    examplePresets = i == 1;
                    double offset = Scroll.VerticalOffset;
                    ShowPage("Settings");
                    Scroll.ScrollToVerticalOffset(offset);
                });
                header = Ui.Pair(heading, modes);
                if (demo) heading.Text += L.T("   ·   示例仅用于下方对比");
            }
            return Ui.Stack(header.Gap(0, 1, 0, 4), choices.Gap(-3, 0, -3, 4));
        }
        void AddGraphicOptions(StackPanel editor, Module m)
        {
            if (!m.IsGraphic) return;
            if (m.Cards != null)
            {
                bool numbered = history.Latest != null && history.Latest.Gpus.Count > 1;
                if (m.Style == TileStyle.GpuPair || (numbered && m.Style == TileStyle.Device))
                {
                    var extras = GpuOptions.Extras.Where(k => k != m.Data).ToArray();
                    editor.Children.Add(Setting(m.Style == TileStyle.GpuPair ? L.T("第二行") : L.T("悬停附加读数"),
                        Choices(extras.Select(FieldName).ToArray(), Array.IndexOf(extras, m.Cards.Extra(m.Data)),
                            i => { m.Cards.Secondary = extras[i]; ApplySettings(); })));
                    return;
                }
                if (m.Style == TileStyle.GpuRings)
                    editor.Children.Add(Hint(L.T("外圈为 GPU 使用率，内圈为专用显存占用率。中心标记对应核显或独显，悬停可查看型号。")));
            }
            if (m.CpuLoad && (m.Style == TileStyle.Ring || m.Style == TileStyle.Pie))
            {
                string[] colors = { m.Tint, m.Tint == "Coral" ? "Blue" : "Coral", "Muted" };
                var key = Ui.Row();
                for (int i = 0; i < 3; i++)
                {
                    var sample = new Border { Width = 9, Height = 9, CornerRadius = new CornerRadius(2),
                        Background = prefs.Monochrome ? Brushes.WhiteSmoke : Ui.Color(colors[i]),
                        Opacity = i == 2 ? .33 : prefs.Monochrome && i == 1 ? .62 : 1 };
                    key.Children.Add(sample.Gap(i == 0 ? 0 : 15, 0, 6));
                    key.Children.Add(Ui.Label(new[] { L.T("用户"), L.T("内核"), L.T("空闲") }[i], 12, "Muted"));
                }
                editor.Children.Add(key.Gap(0, 3, 0, 5));
            }
            if (m.Style == TileStyle.Cores)
            {
                editor.Children.Add(Setting(L.T("最多显示列数"), Choices(new[] { L.T("8 列"), L.T("16 列"), L.T("32 列") },
                    Array.IndexOf(Module.CoreLimits, m.CoreLimit), i => { m.CoreLimit = Module.CoreLimits[i]; ApplySettings(); })));
                editor.Children.Add(Hint(L.T("每列代表一个逻辑处理器。超出列数时，按相邻分组显示组内最高负载。")));
            }
            if (m.Style == TileStyle.Heat) editor.Children.Add(Hint(L.T("每格代表一个逻辑处理器，颜色越浓，负载越高。超过 16 个时按组显示峰值。")));
            if (m.IsGraph)
            {
                editor.Children.Add(Setting(L.T("图表宽度"), Choices(new[] { L.T("窄"), L.T("标准"), L.T("宽") },
                    Array.IndexOf(Module.GraphWidths, m.GraphWidth), i => { m.GraphWidth = Module.GraphWidths[i]; ApplySettings(); })));
                if (m.Data == "Both" || m.Data == "IO") editor.Children.Add(Hint(L.T("上下两侧共用同一刻度，按所选时段内的最大速率缩放。")));
            }
            editor.Children.Add(Setting(L.T("精确读数"), Choices(new[] { L.T("悬停显示"), L.T("始终显示") }, m.WithValue ? 1 : 0,
                i => { m.WithValue = i == 1; ApplySettings(); })));
        }
        FrameworkElement Swatches(Module m, GraphicsCard card = null, int index = 0)
        {
            var swatches = Ui.Row();
            var chosen = card == null ? m.Tint : m.Cards.ColorFor(card, index, m.Tint);
            var names = new[] { L.T("青绿"), L.T("蓝色"), L.T("紫色"), L.T("金色"), L.T("珊瑚") };
            foreach (var key in Module.Palette)
            {
                var shade = key;
                string name = (card == null ? "" : "GPU " + index + " · ") + names[Array.IndexOf(Module.Palette, key)];
                var b = Named(Ui.Action("", () => {
                    if (card == null) m.Accent = shade;
                    else m.Cards.Colors[card.Key] = shade;
                    ApplySettings();
                }, "IconButton"), name);
                b.ToolTip = name; b.Height = 26;
                if (card != null) b.Width = 25;
                b.Content = new Border { Width = 22, Height = 22, BorderThickness = new Thickness(1.5), CornerRadius = new CornerRadius(11),
                    BorderBrush = chosen == shade ? Ui.Color(shade) : Brushes.Transparent,
                    Child = new System.Windows.Shapes.Ellipse { Fill = Ui.Color(shade), Width = 14, Height = 14 } };
                swatches.Children.Add(b);
            }
            return swatches;
        }
        FrameworkElement IntervalSetting(string title, int seconds, Action<int> change)
        {
            return Setting(title, Choices(new[] { L.T("跟随采样"), L.T("2 秒"), L.T("5 秒"), L.T("10 秒") }, Array.IndexOf(Module.Intervals, seconds),
                i => { change(Module.Intervals[i]); ApplySettings(); }));
        }
        FrameworkElement ModuleEditor(Module m)
        {
            var preview = Ui.More(L.T("预览卡片"), () => { if (PreviewRequested != null) PreviewRequested(m.Id); });
            var name = Ui.Title(m.Name, m.Id, m.Tint);
            if (!m.Enabled) name.Children.Add(Ui.Label(L.T("未在任务栏显示"), 12, "Muted").Gap(10));
            var editor = Named(Ui.Stack(Ui.Pair(name, Ui.Row(MoveModule(m, -1), MoveModule(m, 1), preview.Gap(9)))), m.Name + L.T("任务栏显示选项"));
            if (m.Id == "Gpu") AddGpuOptions(editor, m);
            editor.Children.Add(Setting(L.T("显示数据"), Choices(m.Choices.Select(f => m.Id == "Power" && f == "Watts" ? L.T("GPU 功耗") : FieldName(f)).ToArray(),
                Array.IndexOf(m.Choices, m.Data), i => { m.SelectData(m.Choices[i]); ApplySettings(); })));
            editor.Children.Add(StyleOptions(m));
            AddGraphicOptions(editor, m);
            AddSourceOptions(editor, m);
            bool timeline = m.HasTimeline && (m.Id != "Power" || m.Data == "Watts" || history.Latest == null || history.Latest.HasBattery);
            if (!prefs.Monochrome || m.CanRound)
            {
                var palette = prefs.Monochrome || m.Id == "Gpu" ? Ui.Row() : Ui.Row(Ui.Label(L.T("强调色")).Gap(0, 0, 9), Swatches(m));
                if (m.CanRound) editor.Children.Add(Ui.Pair(palette, Ui.Row(Ui.Label(L.T("保留一位小数")).Gap(0, 0, 10),
                    Named(Switch(m.Precise, v => { m.Precise = v; ApplySettings(); }), L.T("保留一位小数")))).Gap(0, 5, 0, 5));
                else editor.Children.Add(palette.Gap(0, 5, 0, 5));
            }
            if (m.Id != "Clock" && m.Id != "Bluetooth") editor.Children.Add(IntervalSetting(L.T("读数刷新间隔"), m.Refresh, v => m.Refresh = v));
            if ((timeline && m.Timeline) || m.IsGraph) editor.Children.Add(Setting(L.T("图表时段"), Choices(new[] { L.T("1 分钟"), L.T("5 分钟"), L.T("15 分钟") },
                Array.IndexOf(Module.Ranges, m.Range), i => { m.Range = Module.Ranges[i]; ApplySettings(); })));
            editor.Children.Add(Ui.Rule().Gap(0, 9, 0, 10));
            editor.Children.Add(Ui.Label(L.T("弹出卡片"), 14, "Text", true).Gap(0, 0, 0, 4));
            var detail = Setting(DetailName(m.Id), Switch(m.Details, v => { m.Details = v; Save(); }));
            if (timeline)
                editor.Children.Add(Ui.Equal(Setting(L.T("历史图表"), Switch(m.Timeline, v => { m.Timeline = v; ApplySettings(); })), detail).Gap(0, 5, 0, 6));
            else editor.Children.Add(detail);
            if (m.Id == "Cpu" || m.Id == "Memory")
            {
                editor.Children.Add(Setting(L.T("高占用进程数"), Choices(new[] { L.T("关闭"), L.T("4 项"), L.T("6 项"), L.T("8 项") }, Array.IndexOf(Module.RowCounts, m.Rows),
                    i => { m.Rows = Module.RowCounts[i]; ApplySettings(); })));
                if (m.Rows > 0) editor.Children.Add(IntervalSetting(L.T("排行刷新间隔"), m.RankingRefresh, v => m.RankingRefresh = v));
            }
            return editor;
        }
        static string DetailName(string id)
        {
            switch (id)
            {
                case "Cpu": return L.T("逐核负载");
                case "Memory": return L.T("缓存和进程统计");
                case "Gpu": return L.T("风扇和数据来源");
                case "Disk": return L.T("本地卷列表");
                case "Network": return L.T("已连接接口");
                case "Cooling": return L.T("温度传感器列表");
                case "Power": return L.T("节电模式和运行时间");
                case "Bluetooth": return L.T("显示未上报电量的设备");
                case "Clock": return L.T("以周一作为每周第一天");
                default: return L.T("各模块的迷你趋势图");
            }
        }
        void AddGpuOptions(StackPanel editor, Module m)
        {
            var s = history.Latest;
            if (s == null || s.Gpus.Count == 0)
            {
                editor.Children.Add(Hint(s == null ? L.T("正在读取显卡…") : L.T("未检测到可用的显卡。")));
                return;
            }
            var cards = s.Gpus;
            var options = m.Cards;
            int visible = options.Visible(s, history.CardId).Count();
            bool multiple = cards.Count > 1;
            if (multiple)
            {
                editor.Children.Add(Setting(L.T("任务栏显卡"), Choices(new[] { L.T("并排显示"), L.T("跟随主卡") }, options.Follow ? 1 : 0,
                    i => { options.Follow = i == 1; ApplySettings(); })));
                if (options.Follow)
                {
                    var choices = Choices(cards.Select(g => g.Label(s)).ToArray(), cards.IndexOf(history.Gpu), i => SelectGpu(cards[i].Id));
                    editor.Children.Add(Setting(L.T("主卡"), ScrollChoices(choices)));
                }
            }
            for (int i = 0; i < cards.Count; i++)
            {
                int index = i;
                var card = cards[i];
                if (options.Follow && card != history.Gpu) continue;
                string label = "GPU " + i;
                var model = Ui.Label(card.Label(s) + (card.Location == null ? "" : "   ·   " + card.Location), 12.5);
                model.ToolTip = card.Caption + "   ·   " + card.Source;
                var title = Ui.Columns(new[] { -28.0, 1 }, Ui.Brand(card), model);
                var tools = Ui.Row();
                if (!prefs.Monochrome) tools.Children.Add(Swatches(m, card, index));
                if (!options.Follow && (multiple || visible == 0))
                {
                    bool on = !options.Hidden.Contains(card.Key);
                    var show = Named(Switch(on, enabled => {
                        if (enabled) options.Hidden.Remove(card.Key);
                        else options.Hidden.Add(card.Key);
                        ApplySettings();
                    }), L.T("显示 ") + label);
                    show.IsEnabled = !on || visible > 1;
                    show.ToolTip = show.IsEnabled ? L.T("在任务栏显示 ") + card.Label(s) : L.T("请至少保留一张显卡");
                    tools.Children.Add(show.Gap(14));
                }
                editor.Children.Add(Ui.Pair(title.Gap(0, 0, 5), tools).Gap(0, 3, 0, 3));
            }
            if (multiple)
                editor.Children.Add(Hint(options.Follow ? L.T("主卡也用于总览、托盘和悬浮窗。") :
                    L.T("单击任一显卡对比全部读数，双击打开对应详情。扩展卡代表独显，带引脚的芯片代表核显。")));
            if (visible == 0) editor.Children.Add(Hint(L.T("先前选择的设备已离线，请打开上方的显卡开关。")));
            editor.Children.Add(Ui.Rule().Gap(0, 4, 0, 4));
        }
        void AddSourceOptions(StackPanel editor, Module m)
        {
            var sample = history.Latest;
            if (m.Capacity)
            {
                var drives = new List<string> { "" };
                if (sample != null) drives.AddRange(sample.Volumes.Where(v => !string.IsNullOrEmpty(v.Name)).Select(v => v.Name.TrimEnd(':')));
                bool offline = !drives.Contains(m.Volume);
                if (offline) drives.Add(m.Volume);
                var choices = Choices(drives.Select(d => d == "" ? L.T("全部本地卷") : d + ":" + (offline && d == m.Volume ? L.T(" 离线") : "")).ToArray(),
                    drives.IndexOf(m.Volume), i => { m.Volume = drives[i]; ApplySettings(); });
                editor.Children.Add(Setting(L.T("容量来源"), ScrollChoices(choices)));
                editor.Children.Add(Hint(L.T("容量按所选卷显示，每 10 秒检查一次。活动时间和读写速率统计整台电脑。")));
            }
            else if (m.Id == "Disk") editor.Children.Add(Hint(L.T("活动时间和读写速率统计整台电脑。选择容量指标后可指定盘符。")));
            if (m.Id == "Network")
            {
                editor.Children.Add(Setting(L.T("速率单位"), Choices(new[] { L.T("字节 / 秒"), L.T("比特 / 秒") }, m.Bits ? 1 : 0, i => { m.Bits = i == 1; ApplySettings(); })));
                if (m.Data == "Both") editor.Children.Add(Setting(L.T("排列顺序"), Choices(new[] { L.T("下载优先"), L.T("上传优先") }, m.Invert ? 1 : 0, i => { m.Invert = i == 1; ApplySettings(); })));
            }
            if (m.Id == "Clock") editor.Children.Add(Setting(L.T("显示秒数"), Switch(m.Seconds, v => { m.Seconds = v; ApplySettings(); })));
            if (m.Id == "Bluetooth") editor.Children.Add(Hint(L.T("使用 Windows 记录的设备和最近电量。未上报电量时显示横线。")));
            if (m.Data == "Auto") editor.Children.Add(Hint(L.T("优先显示 CPU 温度，无法读取时显示所选 GPU 温度。")));
            if (m.Data == "CpuTemp" && (sample == null || !sample.CpuTemperature.HasValue)) editor.Children.Add(Hint(L.T("当前没有 CPU 温度读数。可在“温度与风扇”页检查传感器状态。")));
            if (m.Data == "Rpm") editor.Children.Add(Hint(L.T("显示所有已上报转速的风扇中的最高值。")));
            if (m.Data == "Charge" && sample != null && !sample.HasBattery) editor.Children.Add(Hint(L.T("未检测到电池，任务栏显示当前供电状态。")));
        }
        static FrameworkElement ScrollChoices(Border choices)
        {
            return new ScrollViewer { Content = choices, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, MaxWidth = 315 };
        }
    }
}
