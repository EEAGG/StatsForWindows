using System;
using System.Drawing;
using System.Linq;
using Microsoft.Win32;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Automation;
using System.Windows.Forms;
using System.Windows.Threading;
using Stats.Monitoring;

namespace Stats.UI
{
    // Explorer can return an empty automation tree for as long as Start is open.
    // Keep the last measured edge in taskbar-relative pixels while the host is stable.
    internal sealed class TaskbarLayout
    {
        internal IntPtr Bar { get; private set; }
        internal int Revision { get; private set; }
        internal int LeftStart, LeftEnd;
        int width, tray, rebar, measuredRebar, measuredEnd;
        uint dpi;

        internal bool Update(IntPtr host, int total, uint scale, int notification, int buttons)
        {
            if (Bar != host || width != total || dpi != scale) measuredEnd = LeftStart = LeftEnd = 0;
            else if (tray == notification && rebar == buttons) return false;
            Bar = host; width = total; dpi = scale; tray = notification; rebar = buttons;
            Revision++;
            return true;
        }
        internal void Record(int revision, int edge, int start = 0, int end = 0)
        {
            if (revision != Revision || edge <= 0) return;
            LeftStart = start; LeftEnd = end;
            measuredEnd = edge; measuredRebar = rebar;
        }
        internal int LeftRoom { get { return Math.Max(0, LeftEnd - LeftStart - (ButtonEnd - measuredEnd)); } }
        internal int ButtonEnd
        {
            get
            {
                // Reserve growth of the native button area until the next successful probe.
                if (measuredEnd == 0 || measuredRebar <= 0) return measuredEnd;
                return measuredEnd + Math.Max(0, rebar - measuredRebar);
            }
        }
    }

    // A native child of the primary taskbar. It follows Explorer's visibility, autohide and
    // z-order. Never move shell controls or draw outside the free space before TrayNotifyWnd.
    internal sealed class TaskbarStrip : NativeWindow, IDisposable
    {
        [StructLayout(LayoutKind.Sequential)] struct Rect { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] struct Tracking { public int Size, Flags; public IntPtr Window; public uint Time; }
        [DllImport("user32.dll")] static extern bool TrackMouseEvent(ref Tracking tracking);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string name);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string name);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr handle, out Rect rect);
        [DllImport("user32.dll")] static extern bool ScreenToClient(IntPtr handle, ref Point point);
        [DllImport("user32.dll")] static extern IntPtr GetParent(IntPtr handle);
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point point);
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr handle);
        [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr handle);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr handle, IntPtr after, int x, int y, int width, int height, uint flags);

        readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        readonly Action<TaskbarTiles.Cell> panel, open;
        readonly Action menu;
        readonly Preferences prefs;
        readonly TaskbarSurface surface = new TaskbarSurface();
        TaskbarTiles tiles;
        string hovered, pressed;
        bool light;
        double themeCheck;
        int lastMinute = -1;
        readonly History history;
        bool paused, enabled, probing;
        readonly TaskbarLayout layout = new TaskbarLayout();
        double nextProbe;
        Size size;
        Point position;
        string status;
        public event Action<string> StatusChanged;
        public string Status
        {
            get { return status; }
            private set { if (status == value) return; status = value; if (StatusChanged != null) StatusChanged(value); }
        }
        public bool Attached { get { return Handle != IntPtr.Zero && layout.Bar != IntPtr.Zero && GetParent(Handle) == layout.Bar; } }
        internal int Offset { get { return position.X; } }
        internal bool HitTest()
        {
            Rect r;
            return Attached && GetWindowRect(Handle, out r) && WindowFromPoint(new Point((r.Left+r.Right)/2, (r.Top+r.Bottom)/2)) == Handle;
        }
        public TaskbarStrip(History source, Preferences options, Action<TaskbarTiles.Cell> toggle, Action context, Action<TaskbarTiles.Cell> dashboard)
        {
            history = source; prefs = options; panel = toggle; menu = context; open = dashboard;
            timer.Tick += delegate { PositionStrip(false); };
        }
        public void Update(bool visible, bool isPaused)
        {
            paused = isPaused;
            if (enabled != visible)
            {
                enabled = visible;
                if (enabled) timer.Start();
                else { timer.Stop(); Detach(); layout.Update(IntPtr.Zero, 0, 0, 0, 0); Status = null; }
            }
            if (enabled) PositionStrip(true);
        }
        internal static bool LightTaskbar()
        {
            try { return object.Equals(Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "SystemUsesLightTheme", 0), 1); }
            catch (System.Security.SecurityException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
            catch (System.IO.IOException) { return false; }
        }
        void Detach()
        {
            pressed = hovered = null; tiles = null; surface.Dispose();
            if (Handle != IntPtr.Zero)
            {
                if (IsWindow(Handle)) DestroyHandle(); else ReleaseHandle();
            }
            size = Size.Empty;
        }
        // UI Automation runs off the WPF dispatcher. Only cache control types and bounds.
        // On Win11, the legacy rebar rectangle alone does not include every running app.
        // Prefer the open span before centered buttons, after any left-side widgets.
        internal static int Measure(Rectangle[] items, out int start, out int end)
        {
            start = end = 0;
            int edge = 0;
            foreach (var item in items.OrderBy(r => r.Left))
            {
                if (item.Left - edge > end - start) { start = edge; end = item.Left; }
                edge = Math.Max(edge, item.Right);
            }
            return edge;
        }
        static int MeasureButtons(IntPtr taskbar, int left, int notification, out int start, out int end)
        {
            var cache = new CacheRequest { AutomationElementMode = AutomationElementMode.None };
            cache.Add(AutomationElement.BoundingRectangleProperty);
            var root = AutomationElement.FromHandle(taskbar);
            var filter = new OrCondition(new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button),
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ListItem),
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.TabItem));
            var items = new System.Collections.Generic.List<Rectangle>();
            using (cache.Activate())
            {
                foreach (AutomationElement item in root.FindAll(TreeScope.Descendants, filter))
                {
                    var r = item.Cached.BoundingRectangle;
                    if (!r.IsEmpty && r.Width > 0 && r.Left < notification - 2 && r.Right > left)
                        items.Add(Rectangle.FromLTRB((int)Math.Floor(r.Left) - left, 0, (int)Math.Ceiling(r.Right) - left, 1));
                }
            }
            return Measure(items.ToArray(), out start, out end);
        }
        void Probe(IntPtr bar, int left, int notification)
        {
            if (probing) return;
            probing = true;
            int current = layout.Revision;
            var dispatcher = timer.Dispatcher;
            ThreadPool.QueueUserWorkItem(delegate
            {
                int edge = 0, start = 0, end = 0;
                try { edge = MeasureButtons(bar, left, notification, out start, out end); }
                catch (Exception) { /* Explorer can disappear while querying the layout. */ }
                dispatcher.BeginInvoke(new Action(delegate
                {
                    probing = false;
                    if (!enabled) return;
                    layout.Record(current, edge, start, end);
                    if (current == layout.Revision) nextProbe = Sampler.Now + (edge > 0 ? 4 : 1);
                    PositionStrip(false);
                }));
            });
        }
        void PositionStrip(bool redraw)
        {
            if (!enabled) return;
            var bar = FindWindow("Shell_TrayWnd", null);
            Rect bounds, tray, buttons;
            if (bar == IntPtr.Zero || !GetWindowRect(bar, out bounds) || !GetWindowRect(FindWindowEx(bar, IntPtr.Zero, "TrayNotifyWnd", null), out tray)
                || bounds.Right - bounds.Left < bounds.Bottom - bounds.Top || tray.Left <= bounds.Left || tray.Left >= bounds.Right)
            {
                Status = L.T("等待可用的水平主任务栏，当前使用托盘图标。");
                Detach(); layout.Update(IntPtr.Zero, 0, 0, 0, 0); return;
            }
            int buttonEdge = GetWindowRect(FindWindowEx(bar, IntPtr.Zero, "ReBarWindow32", null), out buttons) ? buttons.Right - bounds.Left : 0;
            int right = tray.Left - bounds.Left, total = bounds.Right - bounds.Left;
            uint dpi = 96;
            try { dpi = Math.Max(96u, GetDpiForWindow(bar)); } catch (EntryPointNotFoundException) { }
            if (layout.Bar != bar) Detach();
            if (layout.Update(bar, total, dpi, right, buttonEdge)) nextProbe = 0;
            if (Sampler.Now >= nextProbe) Probe(bar, bounds.Left, tray.Left);
            int taskEnd = layout.ButtonEnd;
            if (taskEnd == 0) { Status = L.T("正在检测任务栏空位，当前使用托盘图标。"); Detach(); return; }
            double scale = dpi / 96.0;
            int height = Math.Min((int)Math.Round(38 * scale), bounds.Bottom - bounds.Top - 4);
            int start = taskEnd;
            int room = right - taskEnd;
            if (prefs.TaskbarLeft && layout.LeftRoom >= 60 * scale)
            {
                start = layout.LeftStart;
                room = Math.Min(right - start, layout.LeftRoom);
            }
            var nextTiles = new TaskbarTiles(prefs, room / scale - 18, history);
            if (nextTiles.Width == 0 && start != taskEnd)
            {
                start = taskEnd;
                nextTiles = new TaskbarTiles(prefs, (right - taskEnd) / scale - 18, history);
            }
            int width = (int)Math.Round(nextTiles.Width * scale);
            if (width == 0 || height < 22)
            {
                Status = L.T("任务栏空间不足，已收至托盘。腾出位置后自动恢复。");
                Detach(); return;
            }
            var point = new Point(prefs.TaskbarLeft ? bounds.Left + start + (int)(8 * scale) : tray.Left - width - (int)(8 * scale), bounds.Top + (bounds.Bottom - bounds.Top - height) / 2);
            if (!ScreenToClient(bar, ref point)) { Detach(); return; }
            try
            {
                if (!Attached)
                {
                    Detach();
                    // On Windows 11 a conventional GDI child can hit-test correctly yet be
                    // hidden behind the taskbar's XAML surface. Use a per-pixel alpha layer.
                    const int WS_CHILD = 0x40000000, WS_CLIPSIBLINGS = 0x04000000;
                    const int WS_EX_NOACTIVATE = 0x08000000, WS_EX_LAYERED = 0x00080000;
                    CreateHandle(new CreateParams { Caption = "Stats Taskbar", Parent = bar,
                        Style = WS_CHILD | WS_CLIPSIBLINGS, ExStyle = WS_EX_NOACTIVATE | WS_EX_LAYERED, ClassStyle = 8 });
                    redraw = true;
                }
                if (Sampler.Now >= themeCheck)
                {
                    bool current = LightTaskbar();
                    redraw |= current != light; light = current; themeCheck = Sampler.Now + 4;
                }
                if (!nextTiles.Matches(tiles))
                {
                    tiles = nextTiles; pressed = hovered = null; redraw = true;
                }
                if (nextTiles.Cells.Any(c => c.Id == "Clock" && (c.Settings.Seconds || lastMinute != DateTime.Now.Minute)))
                {
                    lastMinute = DateTime.Now.Minute; redraw = true;
                }
                if (nextTiles.Cells.Any(c => c.Id == "Bluetooth")) BluetoothMeter.Refresh();
                var nextSize = new Size(width, height);
                if (size != nextSize || position != point || !HitTest())
                {
                    position = point; size = nextSize;
                    if (!SetWindowPos(Handle, IntPtr.Zero, point.X, point.Y, width, height, 0x50))
                    {
                        Detach(); Status = L.T("系统未允许嵌入，当前使用托盘图标。"); return;
                    }
                    redraw = true;
                }
                if (redraw && !Present()) { Detach(); Status = L.T("任务栏图层暂时不可用，正在重试。"); return; }
                Status = nextTiles.Collapsed ? L.T("任务栏空间有限，其他项目可从托盘查看。") : prefs.TaskbarLeft ? L.T("已靠左对齐任务栏空位") : L.T("已嵌入主任务栏右侧");
            }
            catch (System.ComponentModel.Win32Exception) { Detach(); Status = L.T("无法嵌入任务栏，当前使用托盘图标。"); }
        }
        bool Present()
        {
            return tiles != null && Attached && surface.Present(Handle, tiles.Render(history, size.Width, size.Height, paused, light, hovered));
        }
        internal TaskbarTiles.Cell CellAt(int x)
        {
            return tiles == null ? null : tiles.At(x, size.Width);
        }
        internal string ModuleAt(int x)
        {
            var cell = CellAt(x);
            return cell == null ? null : cell.Target;
        }
        protected override void WndProc(ref Message m)
        {
            switch (m.Msg)
            {
                case 0x14: m.Result = new IntPtr(1); return;
                case 0x21: m.Result = new IntPtr(3); return; // MA_NOACTIVATE
                case 0x200: // WM_MOUSEMOVE
                    string id = ModuleAt((short)m.LParam.ToInt64());
                    if (id != hovered)
                    {
                        var track = new Tracking { Size = Marshal.SizeOf(typeof(Tracking)), Flags = 2, Window = Handle };
                        TrackMouseEvent(ref track);
                        hovered = id; Present();
                    }
                    return;
                case 0x2A3: hovered = pressed = null; Present(); return; // WM_MOUSELEAVE
                case 0x201: pressed = ModuleAt((short)m.LParam.ToInt64()); return;
                case 0x202:
                    var clicked = CellAt((short)m.LParam.ToInt64());
                    if (clicked != null && clicked.Target == pressed) timer.Dispatcher.BeginInvoke(panel, clicked);
                    pressed = null; return;
                case 0x205: timer.Dispatcher.BeginInvoke(menu); return;
                case 0x203:
                    pressed = null;
                    var target = CellAt((short)m.LParam.ToInt64());
                    if (target != null) timer.Dispatcher.BeginInvoke(open, target);
                    return;
                case 0x1F: pressed = null; break;
            }
            base.WndProc(ref m);
        }
        public void Dispose() { Update(false, false); }
    }
}
