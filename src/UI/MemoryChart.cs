using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Stats.Monitoring;

namespace Stats.UI
{
    internal sealed class MemoryChart : FrameworkElement
    {
        internal sealed class Slice
        {
            internal string Name, Color;
            internal double Bytes, Percent;
        }

        static readonly string[] Palette = { "Lavender", "Mint", "Gold", "Blue", "Coral" };
        internal static Slice[] Split(Reading sample, string other = null)
        {
            if (!(sample.RamTotal > 0 && sample.RamUsed > 0)) return new Slice[0];
            var apps = sample.Apps.Where(a => a.Ram > 0 && !string.IsNullOrEmpty(a.Name))
                .GroupBy(a => a.Name, StringComparer.OrdinalIgnoreCase)
                .Select(g => new Slice { Name = g.Key, Bytes = g.Sum(a => a.Ram.Value) })
                .OrderByDescending(a => a.Bytes).ThenBy(a => a.Name, StringComparer.OrdinalIgnoreCase)
                .Take(Palette.Length).ToList();
            double used = Math.Min(sample.RamTotal.Value, sample.RamUsed.Value);
            double sum = apps.Sum(a => a.Bytes);
            // Process and system counters are sampled separately. Keep the total arc exact.
            double scale = sum > used ? used / sum : 1;
            for (int i = 0; i < apps.Count; i++)
            {
                apps[i].Color = Palette[i];
                apps[i].Percent = 100 * apps[i].Bytes * scale / sample.RamTotal.Value;
            }
            if (sum < used) apps.Add(new Slice { Name = other ?? L.T("其他已用"), Bytes = used - sum,
                Color = "Subtle", Percent = 100 * (used - sum) / sample.RamTotal.Value });
            return apps.ToArray();
        }

        Slice[] parts = new Slice[0];
        internal static void Paint(DrawingContext dc, Point center, double radius, double thickness,
            Brush track, Slice[] parts, bool light)
        {
            dc.DrawEllipse(null, new Pen(track, thickness), center, radius, radius);
            double pos = 0;
            Func<double, Point> at = v => new Point(center.X + radius * Math.Sin(v * Math.PI / 50),
                center.Y - radius * Math.Cos(v * Math.PI / 50));
            foreach (var slice in parts)
            {
                double end = pos + slice.Percent;
                var pen = new Pen(TaskbarTiles.Tint(slice.Color, light), thickness);
                if (slice.Percent >= 99.999) { dc.DrawEllipse(null, pen, center, radius, radius); break; }
                var path = new StreamGeometry();
                using (var g = path.Open())
                {
                    g.BeginFigure(at(pos), false, false);
                    g.ArcTo(at(end), new Size(radius, radius), 0, slice.Percent > 50, SweepDirection.Clockwise, true, false);
                }
                dc.DrawGeometry(null, pen, path);
                pos = end;
            }
        }

        protected override void OnRender(DrawingContext dc)
        {
            double r = ActualWidth / 2;
            if (r > 1) Paint(dc, new Point(r, r), r * .88, r * .2, Ui.Color("Raised"), parts, false);
        }

        internal static FrameworkElement Create(List<Action<Reading>> updates, bool small)
        {
            double side = small ? 96 : 128;
            var ring = new MemoryChart { Width = side, Height = side };
            var label = Ui.Label("", small ? 20 : 26, "Text", true);
            label.HorizontalAlignment = HorizontalAlignment.Center;
            var gauge = new Grid { Width = side, Height = side, VerticalAlignment = VerticalAlignment.Center };
            gauge.Children.Add(ring); gauge.Children.Add(label);
            var legend = Ui.Stack();
            var names = new TextBlock[6]; var sizes = new TextBlock[6]; var dots = new Border[6];
            for (int i = 0; i < 6; i++)
            {
                names[i] = Ui.Label("", 12.5);
                sizes[i] = Ui.Label("", 12.5, "Text", true);
                dots[i] = new Border { Width = 8, Height = 8, CornerRadius = new CornerRadius(2) };
                var row = new DockPanel();
                row.Children.Add(dots[i].Gap(0, 0, 7)); row.Children.Add(names[i]);
                legend.Children.Add(Ui.Pair(row, sizes[i].Gap(8)).Gap(0, small ? 1 : 3));
            }
            updates.Add(s => {
                label.Text = Display.Percent(s.Memory);
                ring.parts = Split(s);
                ring.InvalidateVisual();
                for (int i = 0; i < names.Length; i++)
                {
                    bool show = i < ring.parts.Length;
                    legend.Children[i].Visibility = show ? Visibility.Visible : Visibility.Collapsed;
                    if (!show) continue;
                    var a = ring.parts[i];
                    names[i].Text = a.Name; names[i].ToolTip = a.Name;
                    sizes[i].Text = Display.Bytes(a.Bytes);
                    dots[i].Background = Ui.Color(a.Color);
                }
            });
            return Ui.Columns(new[] { -side, 1 }, gauge, legend.Gap(small ? 16 : 28));
        }
    }
}
