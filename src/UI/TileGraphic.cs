using System;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using Stats.Monitoring;

namespace Stats.UI
{
    // The 38-DIP canvas is shared by the taskbar, preset gallery and combined preview.
    // Each standalone graphic encodes both identity (silhouette) and data (fill, position or history).
    internal sealed partial class TileGraphic
    {
        readonly DrawingContext dc;
        readonly Brush accent, ink, track, secondary;
        readonly double dpi;
        internal TileGraphic(DrawingContext context, Brush primary, Brush text, Brush background, Brush other, double scale)
        {
            dc = context; accent = primary; ink = text; track = background; secondary = other; dpi = scale;
        }

        internal static int Width(Module m, TileStyle style)
        {
            switch (style)
            {
                case TileStyle.Device: return m.Id == "Cpu" ? 42 : m.Id == "Bluetooth" ? 62 : 52;
                case TileStyle.Cores: return 22 + Math.Max(36, m.CoreLimit * 3);
                case TileStyle.Heat: case TileStyle.Ring: return 42;
                case TileStyle.Analog: return m.Seconds && !m.WithValue ? 62 : 42;
                case TileStyle.Graph: case TileStyle.Activity: return m.GraphWidth + 32;
                case TileStyle.Bar: return 68;
                case TileStyle.Pie: return 58;
                case TileStyle.Dial: return 64;
                case TileStyle.Twin: return 76;
                case TileStyle.GpuPair: return m.Precise ? 94 : 84;
                case TileStyle.GpuRings: return 48;
                default: throw new ArgumentOutOfRangeException("style");
            }
        }

        internal static bool Available(TileStyle style, TileReadout t)
        {
            switch (style)
            {
                case TileStyle.Graph: case TileStyle.Activity:
                    return t.Field.HasValue && t.Value != Display.Missing && t.SecondValue != Display.Missing;
                case TileStyle.Cores: case TileStyle.Heat: return t.Cores.Any(v => v.HasValue);
                case TileStyle.Twin: return t.Level.HasValue && t.SecondLevel.HasValue;
                case TileStyle.GpuPair: return true;
                case TileStyle.GpuRings: return t.Level.HasValue && t.Vram.HasValue;
                case TileStyle.Analog: return true;
                default: return t.Level.HasValue;
            }
        }
        internal static string DeviceId(string title) { return title == "RAM" ? "Memory" : title == "GPU" ? "Gpu" : "Cpu"; }
        static Pen Stroke(Brush color, double width)
        {
            return new Pen(color, width) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        }
        int adapterNumber = -1;
        void Symbol(string id, double x, double y, double side, Brush color)
        {
            if (id == "Gpu" && adapterNumber >= 0)
            {
                if (side >= 18)
                {
                    Glyph.Draw(dc, id, color, 2.3, new Rect(x - 9, y - 16, 18, 18));
                    y += 8;
                }
                TaskbarTiles.Text(dc, (side >= 18 ? "" : "G") + adapterNumber, x - 9, y, 18, 11, color, dpi, true);
                return;
            }
            Glyph.Draw(dc, id, color, side < 17 ? 2.45 : 2.05, new Rect(x - side / 2, y - side / 2, side, side));
        }
        internal void Draw(TaskbarTiles.Cell c, TileReadout t, History history, int width)
        {
            double level = Measures.Clamp(t.Level ?? 0);
            adapterNumber = c.Number;
            switch (c.Style)
            {
                case TileStyle.Graph: case TileStyle.Activity:
                    HistoryPlot(c, t, history, width); break;
                case TileStyle.Device:
                    if (adapterNumber >= 0) GpuBoard(t, level, width);
                    else Device(c.Id, level);
                    break;
                case TileStyle.GpuPair:
                    Symbol("Gpu", 14, 19, 20, accent);
                    TaskbarTiles.Text(dc, t.Title == "VRAM" ? "M " + t.Value : t.Value, 27, 10.5, width - 30, 13, ink, dpi);
                    TaskbarTiles.Text(dc, t.ExtraValue, 27, 26, width - 30, 12, accent, dpi);
                    break;
                case TileStyle.GpuRings:
                    Sector(new Point(24, 19), 15, 3, level, accent, null);
                    Sector(new Point(24, 19), 10.5, 2.6, Measures.Clamp(t.Vram.Value), ink, null);
                    if (adapterNumber >= 0) TaskbarTiles.Text(dc, adapterNumber.ToString(), 17, 19, 14, 11, ink, dpi, true);
                    else Symbol("Gpu", 24, 19, 14, accent);
                    break;
                case TileStyle.Heat: case TileStyle.Cores:
                    CoreMap(t.Cores, c.Style == TileStyle.Heat, c.Settings.CoreLimit, width); break;
                case TileStyle.Bar:
                    Symbol(c.Id, 14, 19, 20, accent);
                    Segments(28, 12, 35, 14, 10, level, 1); break;
                case TileStyle.Ring: Donut(c.Id, 21, level, t.Kernel, accent); break;
                case TileStyle.Pie:
                    Symbol(c.Id, 13, 19, 19, accent);
                    Sector(new Point(39, 19), 13, 0, level, accent, t.Kernel); break;
                case TileStyle.Dial: Dial(c.Id, level); break;
                case TileStyle.Twin:
                    Donut(DeviceId(t.Title), 20, level, null, accent);
                    Donut(DeviceId(t.SecondTitle), 56, Measures.Clamp(t.SecondLevel.Value), null, ink); break;
                case TileStyle.Analog: ClockFace(t.Clock, c.Settings.Seconds, width / 2); break;
            }
        }

        // Draw adjacent sectors without rounded end caps. At this size a rounded cap
        // alone can look like several percent, and can completely hide a second series.
        void Sector(Point center, double radius, double thickness, double total, Brush active, double? kernel)
        {
            double part = Math.Min(total, Measures.Clamp(kernel ?? 0));
            Slice(center, radius, thickness, total, 100, track);
            Slice(center, radius, thickness, part, total, active);
            Slice(center, radius, thickness, 0, part, secondary);
        }
        static Point Polar(Point center, double radius, double turn)
        {
            double angle = turn * 2 * Math.PI;
            return new Point(center.X + radius * Math.Sin(angle), center.Y - radius * Math.Cos(angle));
        }
        void Slice(Point center, double radius, double thickness, double start, double end, Brush color)
        {
            if (end <= start) return;
            bool pie = thickness == 0;
            var pen = pie ? null : new Pen(color, thickness);
            Brush fill = pie ? color : null;
            if (end - start >= 100) { dc.DrawEllipse(fill, pen, center, radius, radius); return; }
            var path = new StreamGeometry();
            using (var g = path.Open())
            {
                g.BeginFigure(Polar(center, radius, start / 100), pie, pie);
                g.ArcTo(Polar(center, radius, end / 100), new Size(radius, radius), 0, end - start > 50,
                    SweepDirection.Clockwise, true, false);
                if (pie) g.LineTo(center, false, false);
            }
            dc.DrawGeometry(fill, pen, path);
        }
        void Donut(string id, double x, double value, double? kernel, Brush color)
        {
            Sector(new Point(x, 19), 13.5, 3.5, value, color, kernel);
            Symbol(id, x, 19, 17, ink);
        }
        void Dial(string id, double value)
        {
            Symbol(id, 13, 19, 18, accent);
            var origin = new Point(42, 26);
            double end = -25 + .5 * value;
            Slice(origin, 15, 3.5, -25, end, accent);
            Slice(origin, 15, 3.5, end, 25, track);
            var tick = Stroke(ink, 1.15);
            for (int i = 0; i <= 4; i++)
            {
                double turn = i / 8.0 - .25;
                dc.DrawLine(tick, Polar(origin, 10, turn), Polar(origin, 11.5, turn));
            }
            dc.DrawLine(Stroke(ink, 2), origin, Polar(origin, 12.5, end / 100));
            dc.DrawEllipse(ink, null, origin, 2.5, 2.5);
        }
        void ClockFace(DateTime time, bool seconds, double x)
        {
            var center = new Point(x, 19);
            dc.DrawEllipse(null, Stroke(accent, 1.8), center, 14, 14);
            for (int i = 0; i < 12; i++)
            {
                double turn = i / 12.0;
                dc.DrawLine(Stroke(i % 3 == 0 ? ink : track, 1.25), Polar(center, 10.8, turn), Polar(center, 12, turn));
            }
            dc.DrawLine(Stroke(ink, 2.3), center, Polar(center, 6, (time.Hour + time.Minute / 60.0) / 12));
            dc.DrawLine(Stroke(ink, 1.7), center, Polar(center, 9.5, time.Minute / 60.0));
            if (seconds) dc.DrawLine(Stroke(accent, 1), center, Polar(center, 11, time.Second / 60.0));
            dc.DrawEllipse(accent, null, center, 1.6, 1.6);
        }

        // A partly filled last segment preserves small changes and distinguishes
        // a quiet processor from a completely idle one.
        void Segments(double x, double y, double width, double height, int count, double level, double gap)
        {
            double step = (width + gap) / count, bar = step - gap;
            for (int i = 0; i < count; i++)
            {
                var box = new Rect(x + step * i, y, bar, height);
                double fraction = Math.Min(1, count * level / 100 - i);
                if (fraction < 1) dc.DrawRoundedRectangle(track, null, box, .8, .8);
                if (fraction > 0)
                {
                    box.Width *= fraction;
                    dc.DrawRoundedRectangle(accent, null, box, .8, .8);
                }
            }
        }
        void Chip(int width, bool sidePinsOnly)
        {
            int left = sidePinsOnly ? 8 : 9, right = width - left;
            int top = sidePinsOnly ? 6 : 7;
            var pin = Stroke(accent, 1.65);
            dc.DrawRoundedRectangle(null, pin, new Rect(left, top, right - left, 38 - 2 * top), 3.5, 3.5);
            for (int i = -1; i <= 1; i++)
            {
                double y = 19 + i * 6;
                dc.DrawLine(pin, new Point(left - 3, y), new Point(left, y));
                dc.DrawLine(pin, new Point(right + 3, y), new Point(right, y));
                if (sidePinsOnly) continue;
                double x = width / 2 + i * 6;
                dc.DrawLine(pin, new Point(x, top - 3), new Point(x, top));
                dc.DrawLine(pin, new Point(x, 38 - top), new Point(x, 41 - top));
            }
        }
        void GpuBoard(TileReadout t, double level, int width)
        {
            // The index occupies the fan position. Text and fill share the same sample.
            var outline = Stroke(accent, 1.5);
            dc.DrawLine(outline, new Point(5, 5), new Point(5, 31));
            dc.DrawRoundedRectangle(null, outline, new Rect(5, 7, width - 10, 22), 3, 3);
            dc.DrawRectangle(accent, null, new Rect(12, 30, 16, 2));
            dc.DrawEllipse(track, null, new Point(16, 18), 8, 8);
            TaskbarTiles.Text(dc, adapterNumber.ToString(), 9, 17.5, 14, 11.5, accent, dpi, true);
            TaskbarTiles.Text(dc, t.Value, 26, 14.5, width - 34, 12, ink, dpi, true);
            Segments(27, 23, width - 36, 2.5, 1, level, 0);
        }
        void Device(string id, double level)
        {
            var outline = Stroke(accent, 1.65);
            switch (id)
            {
                case "Cpu":
                    Chip(42, false);
                    dc.DrawRoundedRectangle(track, null, new Rect(13, 11, 16, 16), 1.5, 1.5);
                    double fill = level * .16;
                    if (fill > 0) dc.DrawRoundedRectangle(accent, null, new Rect(13, 27 - fill, 16, fill), 1, 1);
                    break;
                case "Memory":
                    dc.DrawRoundedRectangle(null, outline, new Rect(6, 9, 40, 17), 2, 2);
                    Segments(9, 12, 34, 11, 6, level, 1.5);
                    for (int i = 0; i < 9; i++)
                        if (i != 5) dc.DrawRectangle(accent, null, new Rect(9 + 4 * i, 27.5, 2, 3));
                    break;
                case "Gpu":
                    dc.DrawLine(outline, new Point(6, 6), new Point(6, 30));
                    dc.DrawRoundedRectangle(null, outline, new Rect(6, 9, 40, 19), 2, 2);
                    dc.DrawRectangle(accent, null, new Rect(13, 29, 14, 2.5));
                    Symbol("Cooling", 17, 18.5, 16, accent);
                    Segments(27, 13, 15, 11, 4, level, 1);
                    break;
                case "Disk":
                    dc.DrawRoundedRectangle(null, outline, new Rect(6, 19, 40, 10), 3, 3);
                    dc.DrawLine(outline, new Point(6.5, 20.5), new Point(12, 9));
                    dc.DrawLine(outline, new Point(45.5, 20.5), new Point(40, 9));
                    dc.DrawLine(outline, new Point(12, 9), new Point(40, 9));
                    dc.DrawEllipse(accent, null, new Point(12, 24), 1.5, 1.5);
                    Segments(17, 22, 25, 4, 1, level, 0);
                    break;
                default: // Battery or Bluetooth device charge.
                    double x = id == "Bluetooth" ? 21 : 6;
                    if (id == "Bluetooth") Symbol(id, 11, 19, 18, accent);
                    dc.DrawRoundedRectangle(null, outline, new Rect(x, 10, 32, 18), 3.5, 3.5);
                    dc.DrawRoundedRectangle(accent, null, new Rect(x + 34, 16, 2.5, 6), 1, 1);
                    Segments(x + 3, 13, 26, 12, 1, level, 0);
                    break;
            }
        }
        internal static double? GroupPeak(double?[] cores, int count, int index)
        {
            double? peak = null;
            for (int j = index * cores.Length / count; j < (index + 1) * cores.Length / count; j++)
                if (cores[j].HasValue && (!peak.HasValue || cores[j] > peak)) peak = cores[j];
            return peak;
        }
        void CoreMap(double?[] cores, bool heat, int limit, int width)
        {
            int count = Math.Min(cores.Length, heat ? 16 : limit);
            Chip(width, !heat);
            int columns = heat ? (int)Math.Ceiling(Math.Sqrt(count)) : count;
            int rows = (count + columns - 1) / columns;
            double dx = heat ? 20.0 / columns : (width - 21.0) / count;
            double dy = heat ? 20.0 / rows : 21;
            for (int i = 0; i < count; i++)
            {
                double? v = GroupPeak(cores, count, i);
                double level = Measures.Clamp(v ?? 0) / 100;
                double x = (heat ? 11.5 : 11) + (i % columns) * dx;
                double y = (heat ? 9.5 : 9) + (i / columns) * dy;
                var box = new Rect(x, y, dx - 1, dy - 1);
                if (!v.HasValue)
                {
                    dc.DrawRectangle(track, null, new Rect(x, y + box.Height / 2, box.Width, 1));
                    continue;
                }
                dc.DrawRoundedRectangle(track, null, box, .5, .5);
                if (level <= 0) continue;
                if (heat) dc.PushOpacity(Math.Sqrt(level));
                else
                {
                    double fill = Math.Max(1, box.Height * level);
                    box.Y = box.Bottom - fill;
                    box.Height = fill;
                }
                dc.DrawRoundedRectangle(accent, null, box, .5, .5);
                if (heat) dc.Pop();
            }
        }
    }
}
