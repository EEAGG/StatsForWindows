using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Stats.Monitoring;

namespace Stats.UI
{
    // Each chart is one visual. No per-point controls, timers or background animations.
    public sealed class Trend : FrameworkElement
    {
        static readonly Brush GridBrush = BrushOf("#30353E");
        static readonly Brush LabelBrush = BrushOf("#9BA5B5");
        static readonly Brush PopupBrush = BrushOf("#272D36");
        static readonly Typeface Font = new Typeface("Segoe UI");
        static readonly Pen GridPen = new Pen(GridBrush, 1) { DashStyle = new DashStyle(new double[] { 3, 4 }, 0) };
        History history;
        Metric primary;
        Metric? secondary;
        Brush first, second;
        bool axes;
        double? cursor;
        internal int? RangeSeconds;
        internal string Adapter;
        double? Read(Frame frame, Metric field) { return frame.Get(field, Adapter ?? history.CardId); }

        static Brush BrushOf(string hex)
        {
            var brush = (SolidColorBrush)new BrushConverter().ConvertFromString(hex);
            brush.Freeze();
            return brush;
        }
        internal void Configure(History source, Metric field, Brush color, bool detailed = false,
            Metric? other = null, Brush otherColor = null)
        {
            history = source; primary = field; first = color;
            secondary = other; second = otherColor; axes = detailed;
            IsHitTestVisible = detailed;
            InvalidateVisual();
        }
        protected override void OnMouseMove(MouseEventArgs e) { cursor = e.GetPosition(this).X; InvalidateVisual(); }
        protected override void OnMouseLeave(MouseEventArgs e) { cursor = null; InvalidateVisual(); }

        FormattedText Text(string text, Brush brush, double size = 11.5)
        {
            return new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Font, size, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        }

        protected override void OnRender(DrawingContext dc)
        {
            if (history == null || ActualWidth < 12 || ActualHeight < 12 || history.Frames.Count == 0) return;
            var data = history.Frames;
            double end = data[data.Count - 1].Time;
            double span = RangeSeconds ?? (axes ? history.Range : Math.Min(history.Range, Math.Max(5, end - data[0].Time)));
            int start = data.FindIndex(f => f.Time >= end - span);
            bool rate = primary == Metric.Download || primary == Metric.Upload || primary == Metric.Read;
            bool sensor = primary == Metric.FanRpm || primary == Metric.Watts;
            bool degrees = primary == Metric.CpuTemperature || primary == Metric.GpuTemperature;
            double max = degrees ? 120 : 100;
            if (rate || sensor)
            {
                double peak = 0;
                for (int i = start; i < data.Count; i++)
                {
                    peak = Math.Max(peak, Read(data[i], primary) ?? 0);
                    if (secondary.HasValue) peak = Math.Max(peak, Read(data[i], secondary.Value) ?? 0);
                }
                max = Math.Max(rate ? 1024 : 1, peak * 1.12);
            }
            double left = axes ? (rate ? 86 : degrees ? 52 : 45) : 3;
            var plot = new Rect(left, axes ? 10 : 4, Math.Max(1, ActualWidth - left - (axes ? 6 : 4)), Math.Max(1, ActualHeight - (axes ? 35 : 8)));
            Func<double, double> x = t => plot.Right - plot.Width * (end - t) / span;
            Func<double, double> y = value => plot.Bottom - plot.Height * Math.Min(1, Math.Max(0, value / max));
            Func<double?, string> format = v => sensor ? Display.Number(v, "0", primary == Metric.FanRpm ? " RPM" : " W") : rate ? Display.Rate(v) : degrees ? Display.Temperature(v) : Display.Percent(v, true);
            int rows = axes ? 4 : 3;
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
            for (int j = axes ? 0 : 1; j <= rows; j++)
            {
                double value = max * j / rows;
                double lineY = y(value);
                if (axes || ActualHeight > 40) dc.DrawLine(GridPen, new Point(plot.Left, lineY), new Point(plot.Right, lineY));
                if (axes)
                {
                    var label = Text(sensor ? Display.Number(value) : rate ? Display.Rate(value) : degrees ? Display.Number(value, "0", " °C") : Display.Percent(value), LabelBrush);
                    dc.DrawText(label, new Point(0, lineY - label.Height / 2));
                    var time = Text(history.Latest.LocalTime.AddSeconds(-span * (1 - j / (double)rows)).ToString("HH:mm:ss"), LabelBrush);
                    dc.DrawText(time, new Point(plot.Left + j * (plot.Width - time.Width) / rows, plot.Bottom + 8));
                }
            }
            int nearest = -1;
            double closest = double.MaxValue;
            if (cursor.HasValue && axes)
            {
                for (int i = start; i < data.Count; i++)
                {
                    double distance = Math.Abs(x(data[i].Time) - cursor.Value);
                    if (distance < closest) { nearest = i; closest = distance; }
                }
                if (closest > Math.Max(8, plot.Width * 6 / span)) nearest = -1;
                if (nearest >= 0)
                {
                    double cx = x(data[nearest].Time);
                    dc.DrawLine(new Pen(LabelBrush, 1), new Point(cx, plot.Top), new Point(cx, plot.Bottom));
                }
            }
            if (secondary.HasValue) DrawSeries(dc, secondary.Value, second, start, nearest, x, y, plot);
            DrawSeries(dc, primary, first, start, nearest, x, y, plot);
            if (nearest >= 0)
            {
                Frame frame = data[nearest];
                string text = frame.Stamp.ToString("HH:mm:ss") + "    " + format(Read(frame, primary));
                if (secondary.HasValue) text += "   /   " + format(Read(frame, secondary.Value));
                var tooltip = Text(text, Brushes.White, 12.5);
                double origin = x(frame.Time) + 10;
                if (origin + tooltip.Width + 20 > plot.Right) origin = x(frame.Time) - tooltip.Width - 30;
                dc.DrawRoundedRectangle(PopupBrush, new Pen(GridBrush, 1), new Rect(origin, plot.Top, tooltip.Width + 20, tooltip.Height + 14), 6, 6);
                dc.DrawText(tooltip, new Point(origin + 10, plot.Top + 7));
            }
        }

        void DrawSeries(DrawingContext dc, Metric field, Brush color, int start, int nearest,
            Func<double, double> x, Func<double, double> y, Rect plot)
        {
            var stroke = new Pen(color, axes ? 2 : 1.8) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            var rgb = ((SolidColorBrush)color).Color;
            var gradient = new LinearGradientBrush(Color.FromArgb(64, rgb.R, rgb.G, rgb.B), Color.FromArgb(2, rgb.R, rgb.G, rgb.B), 90);
            var line = new StreamGeometry();
            var data = history.Frames;
            var area = new StreamGeometry();
            Point? previous = null, dot = null;
            using (var trace = line.Open())
            using (var fill = area.Open())
            {
                for (int i = start; i < data.Count; i++)
                {
                    double? value = Read(data[i], field);
                    if (!value.HasValue || data[i].BreakBefore)
                    {
                        if (previous.HasValue) fill.LineTo(new Point(previous.Value.X, plot.Bottom), false, false);
                        previous = null;
                        if (!value.HasValue) continue;
                    }
                    var p = new Point(x(data[i].Time), y(value.Value));
                    if (!previous.HasValue)
                    {
                        fill.BeginFigure(new Point(p.X, plot.Bottom), true, true);
                        fill.LineTo(p, false, false);
                        trace.BeginFigure(p, false, false);
                    }
                    else
                    {
                        Point prev = previous.Value;
                        double inset = (p.X - prev.X) * 0.30;
                        var c1 = new Point(prev.X + inset, prev.Y);
                        var c2 = new Point(p.X - inset, p.Y);
                        trace.BezierTo(c1, c2, p, true, true);
                        fill.BezierTo(c1, c2, p, false, true);
                    }
                    previous = p;
                    if (i == (nearest < 0 ? data.Count - 1 : nearest)) dot = p;
                }
                if (previous.HasValue) fill.LineTo(new Point(previous.Value.X, plot.Bottom), false, false);
            }
            dc.DrawGeometry(gradient, null, area);
            dc.DrawGeometry(null, stroke, line);
            if (dot.HasValue) dc.DrawEllipse(color, null, dot.Value, axes ? 3.5 : 2.7, axes ? 3.5 : 2.7);
        }
    }
}
