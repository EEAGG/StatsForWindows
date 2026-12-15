using System;
using System.Windows;
using System.Windows.Media;
using Stats.Monitoring;

namespace Stats.UI
{
    internal sealed partial class TileGraphic
    {
        // Both directions share a scale and a baseline. The arrow / R-W marker
        // stays on its own side when the user reverses the order or disables colour.
        void HistoryPlot(TaskbarTiles.Cell cell, TileReadout t, History h, int width)
        {
            var m = cell.Settings;
            int start = h.Frames.FindIndex(f => f.Time >= t.Time - m.Range);
            int end = h.Frames.FindLastIndex(f => f.Time <= t.Time);
            if (start < 0 || end < start) return;
            double max = 1;
            if (m.CanGauge && m.Data != "Free" && m.Data != "Used") max = 100;
            else if (t.Field == Metric.CpuTemperature || t.Field == Metric.GpuTemperature) max = 120;
            else for (int i = start; i <= end; i++)
            {
                var f = h.Frames[i];
                max = Math.Max(max, f.Get(t.Field.Value, t.Card, m.Volume) ?? 0);
                if (t.Other.HasValue) max = Math.Max(max, f.Get(t.Other.Value, t.Card, m.Volume) ?? 0);
            }
            bool both = t.Other.HasValue;
            double baseline = both ? 19 : 31;
            // During warm-up, use the available history. Once the window is full
            // the time scale stays fixed, including across gaps and missing samples.
            double span = m.Range;
            if (t.Time - h.Frames[0].Time < m.Range)
            {
                while (start < end && !h.Frames[start].Get(t.Field.Value, t.Card, m.Volume).HasValue &&
                    (!both || !h.Frames[start].Get(t.Other.Value, t.Card, m.Volume).HasValue)) start++;
                span = Math.Max(.001, t.Time - h.Frames[start].Time);
            }
            const double left = 26;
            double right = width - 6;
            dc.DrawLine(new Pen(track, 1.2), new Point(left, baseline), new Point(right, baseline));
            for (int pass = 0; pass < (both ? 2 : 1); pass++)
            {
                var field = pass == 0 ? t.Field.Value : t.Other.Value;
                var color = pass == 0 ? accent : secondary;
                double height = both ? (pass == 0 ? 13 : -13) : 24;
                double y = both ? (pass == 0 ? 11 : 27) : 19;
                if (field == Metric.Download || field == Metric.Upload)
                    Symbol(field == Metric.Download ? "Down" : "Up", 14, y, both ? 15 : 19, color);
                else if (field == Metric.Read || field == Metric.Write)
                    TaskbarTiles.Text(dc, field == Metric.Read ? "R" : "W", 5, y, 18, 11, color, dpi, true);
                else Symbol(cell.Id, 14, y, 19, color);

                bool bars = cell.Style == TileStyle.Activity;
                var line = new StreamGeometry();
                double lastX = 0;
                Point? last = null;
                using (var g = line.Open())
                {
                    for (int i = start; i <= end; i++)
                    {
                        var f = h.Frames[i];
                        double? value = f.Get(field, t.Card, m.Volume);
                        if (f.BreakBefore || !value.HasValue)
                        {
                            if (last.HasValue && !bars) g.LineTo(new Point(lastX, baseline), false, false);
                            last = null;
                        }
                        if (!value.HasValue) continue;
                        double dx = (right - left) * (t.Time - f.Time) / span;
                        double length = height * Math.Min(1, Math.Max(0, value.Value / max));
                        double x = right - dx;
                        var p = new Point(x, baseline - length);
                        if (bars)
                        {
                            // Collapse samples in the same column to their peak.
                            x = right - 1 - 3 * Math.Floor(dx / 3);
                            if (last.HasValue && x == lastX && Math.Abs(last.Value.Y - baseline) >= Math.Abs(length)) continue;
                            p.X = x;
                            dc.DrawRectangle(color, null, new Rect(x - 1, Math.Min(p.Y, baseline), 2, Math.Abs(length)));
                        }
                        else
                        {
                            if (!last.HasValue) g.BeginFigure(new Point(x, baseline), true, false);
                            g.LineTo(p, last.HasValue, true);
                        }
                        lastX = x;
                        last = p;
                    }
                    if (last.HasValue && !bars) g.LineTo(new Point(lastX, baseline), false, false);
                }
                if (!bars)
                {
                    var rgb = ((SolidColorBrush)color).Color;
                    var shade = new LinearGradientBrush(Color.FromArgb(153, rgb.R, rgb.G, rgb.B),
                        Color.FromArgb(30, rgb.R, rgb.G, rgb.B), height > 0 ? 90 : 270);
                    dc.DrawGeometry(shade, Stroke(color, 1.55), line);
                }
                if (last.HasValue) dc.DrawEllipse(color, null, last.Value, bars ? 1.25 : 1.85, bars ? 1.25 : 1.85);
            }
        }
    }
}
