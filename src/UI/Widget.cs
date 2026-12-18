using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Runtime.InteropServices;
using Stats.Monitoring;
using Forms = System.Windows.Forms;

namespace Stats.UI
{
    // The tray panel is transient. The mini bar stays on top until explicitly dismissed.
    internal sealed partial class Widget : Window
    {
        readonly History history;
        readonly Preferences prefs;
        readonly Action<string> open;
        readonly List<Action<Reading>> updates = new List<Action<Reading>>();
        readonly List<Trend> charts = new List<Trend>();
        readonly TextBlock status = Ui.Label(L.T("采集中"), 12, "Muted");
        readonly bool mini;
        readonly Glyph mark = Ui.Icon("Logo", "Canvas", 19);
        readonly Border badge;
        readonly Button pause;
        double lastDismissed = double.NegativeInfinity;
        internal readonly Border Panel;
        internal bool Exiting;
        internal event Action DemandChanged;
        internal event Action<string> GpuSelected;
        internal event Action<string> GpuDetails;
        internal string InspectedGpu { get; private set; }
        internal event Action SettingsChanged;
        internal event Action<string> ConfigureModule;
        internal string CardId { get; private set; }
        internal bool WantsProcesses { get { return IsVisible && (CardId == "Memory" || (CardId == "Cpu" && prefs.Find(CardId).Rows > 0)); } }
        bool paused;
        System.Drawing.Point anchor;
        readonly System.Windows.Threading.DispatcherTimer clock = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };

        public Widget(History history, Preferences prefs, bool mini, Action<string> open, Action changePause, Action showMini)
        {
            this.history = history;
            this.prefs = prefs;
            this.mini = mini;
            this.open = open;
            Title = mini ? L.T("Stats 悬浮窗") : L.T("Stats 快捷面板");
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false; Topmost = true;
            Width = mini ? 496 : L.Culture.Name == "en-US" ? 378 : 352;
            SizeToContent = SizeToContent.Height;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            UseLayoutRounding = true;
            FontFamily = (FontFamily)Application.Current.Resources["BodyFont"];
            Foreground = Ui.Color("Text");
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
            mark.StrokeThickness = 3.1;
            if (mini) badge = new Border { CornerRadius = new CornerRadius(7), Width = 26, Height = 26, Background = Ui.Color("Mint"), Child = mark };
            pause = IconButton("Pause", L.T("暂停采集"), changePause);
            Panel = Ui.Panel(mini ? Mini() : CardShell(showMini));
            Panel.Padding = mini ? new Thickness(12, 8, 7, 8) : new Thickness(16, 12, 16, 13);
            Panel.BorderBrush = Ui.Color("Raised");
            Content = Panel;
            if (!mini)
            {
                Deactivated += delegate { DismissQuick(); };
                SizeChanged += delegate { if (IsVisible) PositionCard(); };
                clock.Tick += delegate { if (updateClock != null) updateClock(); };
                IsVisibleChanged += delegate { CardDemand(); };
            }
            Closing += delegate(object sender, System.ComponentModel.CancelEventArgs e)
            {
                if (!Exiting) { e.Cancel = true; Hide(); }
            };
            KeyDown += delegate(object sender, KeyEventArgs e) { if (e.Key == Key.Escape) Hide(); };
            PreviewMouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs e)
            {
                if (!mini) return;
                if (e.ClickCount == 2) { open("Overview"); e.Handled = true; }
            };
        }
        internal void DismissQuick()
        {
            if (Exiting || !IsVisible) return;
            lastDismissed = Sampler.Now;
            Hide();
        }
        internal void ToggleQuick(bool paused, bool fromTray, string id = "Overview", string adapter = null)
        {
            if (Exiting) return;
            if (IsVisible && CardId == id && (id != "Gpu" || InspectedGpu == adapter)) { Hide(); return; }
            // A tray click can deactivate the popup before mouse-up. The nonactivating
            // taskbar child sends its own clicks, including immediately after Start.
            if (!fromTray || Sampler.Now - lastDismissed > .25) ShowCard(id, paused, adapter);
        }
        void CardDemand()
        {
            if (IsVisible && (CardId == "Clock" || CardId == "Bluetooth")) clock.Start(); else clock.Stop();
            if (DemandChanged != null) DemandChanged();
        }
        internal void ShowCard(string id, bool isPaused, string adapter = null)
        {
            if (Exiting) return;
            anchor = Forms.Cursor.Position;
            InspectedGpu = adapter;
            SelectCard(id);
            Open(isPaused);
        }
        Button IconButton(string icon, string tip, Action click)
        {
            var button = Ui.Action("", click, "IconButton");
            button.Content = Ui.Icon(icon, "Muted", 16);
            button.ToolTip = tip;
            System.Windows.Automation.AutomationProperties.SetName(button, tip);
            return button;
        }
        TextBlock Live(Func<Reading, string> read, double size, string color = "Text", bool bold = false)
        {
            var text = Ui.Label(Display.Missing, size, color, bold);
            updates.Add(s => text.Text = read(s));
            return text;
        }
        FrameworkElement Mini()
        {
            var network = Ui.Stack(Ui.Row(Ui.Icon("Down", "Mint", 13), Live(s => Display.Rate(s.Download), 12).Gap(4)),
                Ui.Row(Ui.Icon("Up", "Lavender", 13), Live(s => Display.Rate(s.Upload), 12).Gap(4)));
            var data = Ui.Columns(new[] { -42.0, -111, -76, -112, 1 }, badge.Gap(0, 0, 16),
                Ui.Stack(Ui.Label("CPU", 11, "Mint", true), Live(s => Display.Percent(s.Cpu) + (s.CpuTemperature.HasValue ? Display.Number(s.CpuTemperature, "0", "°").PadLeft(7) : ""), 15, "Text", true)),
                Ui.Stack(Ui.Label("RAM", 11, "Lavender", true), Live(s => Display.Percent(s.Memory), 15, "Text", true)),
                Ui.Stack(Ui.Label("GPU", 11, "Blue", true), Live(s => history.Gpu == null ? Display.Missing : Display.Percent(history.Gpu.Load)
                    + (history.Gpu.Temperature.HasValue ? "   " + history.Gpu.Temperature + "°" : ""), 15, "Text", true)), network);
            data.Background = Brushes.Transparent;
            data.ToolTip = L.T("拖动移动，双击打开主窗口");
            data.Cursor = Cursors.SizeAll;
            data.MouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs e)
            {
                if (!e.Handled && e.LeftButton == MouseButtonState.Pressed) DragMove();
            };
            return Ui.Pair(data, IconButton("Close", L.T("关闭悬浮窗"), Hide));
        }
        void Go(string page)
        {
            Hide();
            if (page == "Settings" && ConfigureModule != null) ConfigureModule(CardId);
            else if (page == "Gpu" && GpuDetails != null) GpuDetails(InspectedGpu);
            else open(page);
        }
        public void Update(bool paused)
        {
            this.paused = paused;
            status.Text = paused ? L.T("已暂停") : history.Latest == null ? L.T("正在采样") : L.T("实时");
            status.Foreground = Ui.Color(paused ? "Gold" : "Mint");
            ((Glyph)pause.Content).Kind = paused ? "Play" : "Pause";
            pause.ToolTip = paused ? L.T("继续采集") : L.T("暂停采集");
            if (mini)
            {
                mark.Kind = paused ? "Pause" : "Logo";
                badge.Background = Ui.Color(paused ? "Gold" : "Mint");
            }
            else if (CardId != null && StructureChanged()) SelectCard(CardId, true);
            if (updateClock != null) updateClock();
            if (history.Latest == null) return;
            foreach (var update in updates) update(history.Latest);
            foreach (var chart in charts) chart.InvalidateVisual();
        }

        [DllImport("user32.dll")]
        static extern bool SetWindowPos(IntPtr window, IntPtr z, int x, int y, int width, int height, uint flags);
        public void Open(bool paused)
        {
            Update(paused);
            if (mini) anchor = Forms.Cursor.Position;
            var handle = new WindowInteropHelper(this).EnsureHandle();
            var area = Forms.Screen.FromPoint(anchor).WorkingArea;
            if (!IsVisible) SetWindowPos(handle, IntPtr.Zero, area.Left + 5, area.Top + 5, 0, 0, 0x15);
            PositionCard();
            if (!IsVisible) Show();
            if (ShowActivated) Activate();
        }
        void PositionCard()
        {
            var handle = new WindowInteropHelper(this).Handle;
            if (handle == IntPtr.Zero) return;
            var cursor = anchor;
            var area = Forms.Screen.FromPoint(cursor).WorkingArea;
            const uint NoSizeNoZNoActivate = 0x15;
            var dpi = VisualTreeHelper.GetDpi(this);
            if (!mini) cardBody.MaxHeight = Math.Max(100, (area.Height - 28) / dpi.DpiScaleY - 123);
            Panel.Measure(new Size(Width, double.PositiveInfinity));
            int width = (int)Math.Ceiling(Width * dpi.DpiScaleX);
            int height = (int)Math.Ceiling(Panel.DesiredSize.Height * dpi.DpiScaleY);
            int x = mini ? area.Right - width - 18 : Math.Min(cursor.X - width / 2, area.Right - width - 10);
            int y = mini ? area.Top + 18 : cursor.Y < area.Top + area.Height / 2 ? area.Top + 10 : area.Bottom - height - 10;
            SetWindowPos(handle, IntPtr.Zero, Math.Max(area.Left + 5, x), Math.Max(area.Top + 5, y), 0, 0, NoSizeNoZNoActivate);
        }
    }
}
