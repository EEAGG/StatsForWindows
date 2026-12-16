using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Stats.Monitoring;

namespace Stats.UI
{
    internal sealed class Tray : IDisposable
    {
        readonly NotifyIcon icon;
        readonly Icon logo;
        readonly ContextMenuStrip menu;
        readonly ToolStripMenuItem pauseItem, miniItem;
        readonly ToolStripMenuItem updateItem;
        bool updateBalloon;
        string lastKey;
        bool light;
        double themeCheck;
        Icon current;
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr icon);

        public Tray(Action togglePanel, Action main, Action mini, Action pause, Action settings, Action quit, Func<bool> miniVisible, Action lite, Func<bool> liteVisible, Action cooling, Action updates)
        {
            logo = Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location);
            menu = new ContextMenuStrip { ShowImageMargin = false, ShowCheckMargin = true };
            menu.Items.Add(L.T("打开 Stats"), null, delegate { main(); });
            miniItem = new ToolStripMenuItem(L.T("显示悬浮窗"), null, delegate { mini(); });
            var liteItem = new ToolStripMenuItem(L.T("轻量模式 · 任务栏"), null, delegate { lite(); });
            menu.Items.Add(liteItem);
            menu.Opening += delegate { liteItem.Checked = liteVisible(); };
            menu.Items.Add(miniItem);
            menu.Items.Add(L.T("温度与风扇"), null, delegate { cooling(); });
            menu.Opening += delegate { miniItem.Text = miniVisible() ? L.T("隐藏悬浮窗") : L.T("显示悬浮窗"); };
            pauseItem = new ToolStripMenuItem(L.T("暂停采集"), null, delegate { pause(); });
            menu.Items.Add(pauseItem);
            menu.Items.Add(L.T("设置"), null, delegate { settings(); });
            updateItem = new ToolStripMenuItem(L.T("更新"), null, delegate { updates(); });
            menu.Items.Add(updateItem);
            menu.Items.Add("GitHub", null, delegate { ReleaseUpdates.Open(ReleaseUpdates.Home); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(L.T("退出 Stats"), null, delegate { quit(); });
            icon = new NotifyIcon { Text = L.T("Stats · 正在采样"), Icon = logo, ContextMenuStrip = menu, Visible = true };
            icon.BalloonTipClicked += delegate { if (updateBalloon) updates(); };
            icon.MouseClick += delegate(object sender, MouseEventArgs e) { if (e.Button == MouseButtons.Left) togglePanel(); };
            icon.MouseDoubleClick += delegate(object sender, MouseEventArgs e) { if (e.Button == MouseButtons.Left) main(); };
        }

        public void ShowMenu() { menu.Show(Cursor.Position); }
        public void NotifyUpdate(Version version, bool notify)
        {
            updateItem.Text = version == null ? L.T("更新") : L.T("发现新版") + "  v" + version;
            if (!notify) return;
            updateBalloon = true;
            icon.ShowBalloonTip(7000, "Stats  ·  v" + version, L.T("发现新版，点击查看更新。"), ToolTipIcon.Info);
        }
        public void Warn(string text) { updateBalloon = false; icon.ShowBalloonTip(6000, L.T("Stats · 风扇控制"), text, ToolTipIcon.Warning); }

        public void Update(History history, Preferences prefs, bool paused)
        {
            string metric = prefs.Tray;
            pauseItem.Text = paused ? L.T("继续采集") : L.T("暂停采集");
            Reading s = history.Latest;
            if (s == null) return;
            double? gpu = history.Gpu == null ? null : history.Gpu.Load;
            string tip = (paused ? L.T("已暂停 · ") : "") + "CPU " + Display.Percent(s.Cpu) + (s.CpuTemperature.HasValue ? " " + Display.Temperature(s.CpuTemperature) : "") + L.T("   内存 ") + Display.Percent(s.Memory)
                + "   GPU " + Display.Percent(gpu) + "\n↓ " + Display.Rate(s.Download) + "   ↑ " + Display.Rate(s.Upload);
            icon.Text = tip.Length <= 63 ? tip : tip.Substring(0, 63);
            double? reading = metric == "Cpu" ? s.Cpu : metric == "Gpu" ? gpu : metric == "Memory" ? s.Memory : null;
            if (Sampler.Now >= themeCheck) { light = TaskbarStrip.LightTaskbar(); themeCheck = Sampler.Now + 4; }
            int size = Math.Max(16, SystemInformation.SmallIconSize.Width);
            string text = paused ? "Ⅱ" : Display.Number(reading.HasValue ? Measures.Clamp(reading.Value) : (double?)null);
            string key = metric + text + prefs.Badge + light + size;
            if (key == lastKey) return;
            Icon next = paused || metric != "Logo" ? Badge(text, paused ? "Pause" : metric, prefs.Badge, light, size) : null;
            icon.Icon = next ?? logo;
            if (current != null) current.Dispose();
            current = next; lastKey = key;
        }

        internal static Bitmap Digits(string text, string mode, TrayStyle style, bool light, int size)
        {
            var tint = light ? (mode == "Memory" ? Color.FromArgb(91, 58, 172) : mode == "Gpu" ? Color.FromArgb(13, 82, 165)
                : mode == "Pause" ? Color.FromArgb(155, 80, 0) : Color.FromArgb(0, 105, 81))
                : (mode == "Memory" ? Color.FromArgb(197, 178, 255) : mode == "Gpu" ? Color.FromArgb(120, 193, 255)
                : mode == "Pause" ? Color.FromArgb(245, 189, 105) : Color.FromArgb(90, 231, 195));
            var fg = light ? Color.FromArgb(26, 30, 37) : Color.FromArgb(249, 251, 255);
            var image = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (var graphics = Graphics.FromImage(image))
            using (var accent = new SolidBrush(tint))
            using (var ink = new SolidBrush(style == TrayStyle.Accent ? tint : fg))
            using (var font = new FontFamily("Segoe UI"))
            using (var path = new GraphicsPath())
            {
                int level;
                int unit = Math.Max(1, (int)Math.Round(size / 16.0));
                if (mode == "Pause")
                {
                    graphics.FillRectangle(accent, size / 4, size / 6, size / 5, size * 2 / 3);
                    graphics.FillRectangle(accent, size * 3 / 4 - size / 5, size / 6, size / 5, size * 2 / 3);
                    return image;
                }
                if (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out level))
                {
                    graphics.FillRectangle(ink, size / 4, size / 2 - unit, size / 2, unit * 2);
                    return image;
                }
                bool meter = style == TrayStyle.Meter;
                int rail = Math.Max(2, (int)Math.Round(size / 8.0));
                int area = meter ? size - rail - unit : size;
                // Fit the actual outlines, not a font's line box. This preserves the
                // baseline across digit changes and avoids a second shell resampling.
                path.AddString(text, font, (int)FontStyle.Bold, 100, PointF.Empty, StringFormat.GenericTypographic);
                var bounds = path.GetBounds();
                bool triple = text.Length == 3;
                float height = (float)Math.Round(triple ? size * .56 : area * (meter ? .81 : .76));
                float sy = height / bounds.Height;
                float sx = Math.Min(sy, (size - unit) / bounds.Width);
                using (var fit = new Matrix(sx, 0, 0, sy, (size - bounds.Width * sx) / 2 - bounds.X * sx,
                    (float)Math.Round((area - height) / 2) - bounds.Y * sy)) path.Transform(fit);
                graphics.SmoothingMode = SmoothingMode.AntiAlias;
                graphics.PixelOffsetMode = PixelOffsetMode.Half;
                graphics.FillPath(ink, path);
                if (triple)
                {
                    // The two narrow zeros need slightly heavier stems than the full-width digits.
                    using (var stroke = new Pen(ink, size / 48f) { LineJoin = LineJoin.Round }) graphics.DrawPath(stroke, path);
                }
                if (meter)
                {
                    graphics.SmoothingMode = SmoothingMode.None;
                    using (var track = new SolidBrush(Color.FromArgb(66, fg)))
                        graphics.FillRectangle(track, unit, size - rail, size - 2 * unit, rail);
                    int width = (int)Math.Round((size - 2 * unit) * Measures.Clamp(level) / 100);
                    if (level > 0) graphics.FillRectangle(accent, unit, size - rail, Math.Max(unit, width), rail);
                }
            }
            return image;
        }
        internal static System.Windows.Media.Imaging.BitmapSource Preview(string text, string mode, TrayStyle style, bool light, int size)
        {
            using (var icon = Badge(text, mode, style, light, size))
            {
                return System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(icon.Handle, System.Windows.Int32Rect.Empty,
                    System.Windows.Media.Imaging.BitmapSizeOptions.FromEmptyOptions());
            }
        }
        internal static Icon Badge(string text, string mode, TrayStyle style = TrayStyle.Meter, bool light = false, int size = 32)
        {
            using (var image = Digits(text, mode, style, light, size))
            {
                IntPtr handle = image.GetHicon();
                try { using (var wrapper = Icon.FromHandle(handle)) return (Icon)wrapper.Clone(); }
                finally { DestroyIcon(handle); }
            }
        }
        public void Dispose()
        {
            icon.Visible = false;
            icon.Dispose(); menu.Dispose();
            if (current != null) current.Dispose();
            if (logo != null) logo.Dispose();
        }
    }
}
