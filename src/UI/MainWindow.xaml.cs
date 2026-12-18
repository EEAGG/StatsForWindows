using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Stats.Monitoring;
using Stats.UI;

namespace Stats
{
    public partial class MainWindow : Window
    {
        readonly Preferences prefs;
        readonly string settingsPath;
        readonly History history;
        readonly Dictionary<string, RadioButton> navigation = new Dictionary<string, RadioButton>();
        readonly List<Action<Reading>> updates = new List<Action<Reading>>();
        readonly List<Trend> charts = new List<Trend>();
        internal string Page { get; private set; }
        internal bool Paused { get; private set; }
        internal bool WantsProcesses { get { return IsVisible && WindowState != WindowState.Minimized && (Page == "Overview" || Page == "Processes" || Page == "Memory" || Page == "Cpu" || (Page == "Settings" && settingsTab == 0 && selectedModule == "Memory")); } }
        internal event Action OptionsChanged, PauseChanged, MiniRequested, QuitRequested, DemandChanged;
        internal bool Exiting;
        string displayedGpu;
        bool byMemory;

        internal MainWindow(Preferences options, History data, string savePath = null)
        {
            prefs = options;
            settingsPath = savePath ?? Preferences.FileName;
            history = data;
            Log = new LoadLog(settingsPath);
            history.Range = prefs.Range;
            history.CardId = prefs.GpuId ?? history.CardId;
            InitializeComponent();
            string windows = Environment.OSVersion.Version.Build >= 22000 ? "Windows 11" : "Windows 10";
            SystemVersion.Text = windows + "   ·   x64";
            Width = Math.Max(MinWidth, Math.Min(Width, SystemParameters.WorkArea.Width - 30));
            Height = Math.Max(MinHeight, Math.Min(Height, SystemParameters.WorkArea.Height - 30));
            foreach (var button in Nav.Children.OfType<RadioButton>().Concat(new[] { SettingsNav }))
            {
                string page = (string)button.Tag;
                navigation.Add(page, button);
                button.Checked += delegate { ShowPage(page); };
            }
            foreach (var radio in RangeOptions.Children.OfType<RadioButton>())
            {
                int range = int.Parse((string)radio.Tag);
                radio.IsChecked = range == prefs.Range;
                radio.Checked += delegate
                {
                    history.Range = prefs.Range = range;
                    Save();
                    Refresh();
                };
            }
            Root.SizeChanged += delegate { AdaptHeight(); };
            StateChanged += delegate
            {
                MaxIcon.Kind = WindowState == WindowState.Maximized ? "Restore" : "Maximize";
                Root.Margin = new Thickness(WindowState == WindowState.Maximized ? SystemParameters.WindowResizeBorderThickness.Top + SystemParameters.WindowNonClientFrameThickness.Left : 0);
                if (WindowState != WindowState.Minimized) Refresh();
                ReportDemand();
            };
            IsVisibleChanged += delegate { if (IsVisible) Refresh(); ReportDemand(); };
            Closing += delegate(object sender, System.ComponentModel.CancelEventArgs e)
            {
                if (Exiting) return;
                if (prefs.ToTray) { e.Cancel = true; Hide(); }
                else if (QuitRequested != null) { e.Cancel = true; Dispatcher.BeginInvoke(QuitRequested); }
            };
            PreviewKeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.Key == Key.Escape && !(Keyboard.FocusedElement is TextBox)) Hide();
                if (e.Key == Key.Space && Keyboard.Modifiers == ModifierKeys.Control) { TogglePaused(); e.Handled = true; }
            };
            CloseButton.ToolTip = prefs.ToTray ? L.T("隐藏到系统托盘") : L.T("退出 Stats");
            Navigate("Overview");
        }

        internal void Navigate(string page)
        {
            if (navigation[page].IsChecked == true) ShowPage(page);
            else navigation[page].IsChecked = true;
        }
        void ShowPage(string page)
        {
            if (page != "Gpu") inspectedGpu = null;
            Page = page;
            Heading.Text = (string)navigation[Page].Content;
            ModuleOptions.Visibility = page == "LoadLog" || page == "Settings" || page == "Processes" ? Visibility.Collapsed : Visibility.Visible;
            RangeBox.Visibility = page == "LoadLog" || page == "Processes" || page == "Settings" || (page == "Power" && history.Latest != null && !history.Latest.HasBattery) ? Visibility.Collapsed : Visibility.Visible;
            PauseButton.Visibility = page == "Settings" ? Visibility.Collapsed : Visibility.Visible;
            charts.Clear(); updates.Clear();
            fanNotice = liteDescription = null; liteSwitch = null;
            Scroll.ScrollToTop();
            FrameworkElement body;
            switch (page)
            {
                case "Overview": body = OverviewWithHardware(); break;
                case "Cpu": body = CpuPage(); break;
                case "Cooling": body = CoolingPage(); break;
                case "Memory": body = MemoryPage(); break;
                case "Gpu": body = GpuPage(); break;
                case "Disk": body = DiskPage(); break;
                case "Network": body = NetworkPage(); break;
                case "Power": body = PowerPage(); break;
                case "LoadLog": body = LoadPage(); break;
                case "Settings": body = SettingsPage(); break;
                default: body = Processes(int.MaxValue, byMemory, false); byMemory = false; break;
            }
            if (Page == "Overview" || Page == "Memory") displayedGpu = HardwareKey(history.Latest);
            Body.Content = body;
            ReportDemand();
            AdaptHeight();
            Refresh();
        }
        void ReportDemand() { if (DemandChanged != null) DemandChanged(); }
        void AdaptHeight()
        {
            SystemInfo.Visibility = Root.ActualHeight < 683 ? Visibility.Collapsed : Visibility.Visible;
            if (Page == "Processes" && Body.Content != null) ((FrameworkElement)Body.Content).Height = Math.Max(330, Root.ActualHeight - 134);
        }
        static string HardwareKey(Reading s)
        {
            return s == null ? null : (s.Profile == null ? "" : "profile") + ":" + string.Join(",", s.Gpus.Select(g => g.Key + "/" + g.Id));
        }
        internal void Refresh()
        {
            Reading sample = history.Latest;
            if (sample == null)
            {
                StatusText.Text = Paused ? L.T("已暂停") : L.T("正在采样");
                StatusDot.Fill = Ui.Color(Paused ? "Gold" : "Mint");
                return;
            }
            if ((Page == "Overview" || Page == "Memory") && displayedGpu != HardwareKey(sample)) { ShowPage(Page); return; }
            if (Page == "Gpu" && displayedGpu != string.Join(",", sample.Gpus.Select(g => g.Id))) { ShowPage(Page); return; }
            if (Page == "Settings" && RefreshSources(sample)) return;
            if (Page == "Power" && sample.HasBattery != (RangeBox.Visibility == Visibility.Visible)) { ShowPage(Page); return; }
            Uptime.Text = L.T("已运行 ") + Display.Uptime(sample.Uptime);
            StatusText.Text = Paused ? L.T("已暂停") : L.T("实时监控");
            StatusDot.Fill = Ui.Color(Paused ? "Gold" : "Mint");
            StatusText.ToolTip = L.T("上次采集 ") + sample.LocalTime.ToString("HH:mm:ss") + L.T("  ·  间隔 ") + prefs.Interval + L.T(" 秒");
            foreach (var update in updates) update(sample);
            foreach (var chart in charts) chart.InvalidateVisual();
        }
        internal void Error(string reason)
        {
            StatusDot.Fill = Ui.Color("Coral"); StatusText.Text = L.T("采集失败，正在重试"); StatusText.ToolTip = reason;
        }
        internal void Save()
        {
            try { prefs.Save(settingsPath); }
            catch (Exception ex) { MessageBox.Show(this, L.T("无法保存设置：") + ex.Message, "Stats"); }
            if (OptionsChanged != null) OptionsChanged();
        }
        internal void TogglePaused()
        {
            Paused = !Paused;
            PauseIcon.Kind = Paused ? "Play" : "Pause";
            PauseButton.ToolTip = Paused ? L.T("继续采集") : L.T("暂停采集");
            Refresh();
            if (PauseChanged != null) PauseChanged();
        }
        void TogglePause(object sender, RoutedEventArgs e) { TogglePaused(); }
        void TogglePin(object sender, RoutedEventArgs e)
        {
            Topmost = !Topmost;
            PinWindow.Foreground = Ui.Color(Topmost ? "Mint" : "Muted");
            PinWindow.ToolTip = Topmost ? L.T("取消置顶") : L.T("窗口置顶");
        }
        void ShowMini(object sender, RoutedEventArgs e) { if (MiniRequested != null) MiniRequested(); }
        void DragTitle(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Left || e.LeftButton != MouseButtonState.Pressed) return;
            if (e.ClickCount == 2) Maximize(sender, e);
            else if (WindowState == WindowState.Normal) DragMove();
        }
        void Maximize(object sender, RoutedEventArgs e) { WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized; }
        void Minimize(object sender, RoutedEventArgs e) { WindowState = WindowState.Minimized; }
        void CloseWindow(object sender, RoutedEventArgs e) { Close(); }
    }
}
