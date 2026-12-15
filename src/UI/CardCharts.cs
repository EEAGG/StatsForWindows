using System;
using System.Windows;
using System.Windows.Media;
using Stats.Monitoring;

namespace Stats.UI
{
    internal sealed class Ring : FrameworkElement
    {
        readonly Brush accent;
        double? value, part;
        internal Ring(string color, double size)
        {
            accent = Ui.Color(color); Width = Height = size;
        }
        internal void Set(double? total, double? secondary)
        {
            value = total; part = secondary; InvalidateVisual();
        }
        protected override void OnRender(DrawingContext dc)
        {
            double side = Math.Min(ActualWidth, ActualHeight);
            double thickness = Math.Max(3.5, side * .09), radius = (side - thickness) / 2 - 1;
            if (radius < 1) return;
            Draw(dc, new Point(side / 2, side / 2), radius, thickness, Ui.Color("Raised"), accent, value, part);
        }
        internal static void Draw(DrawingContext dc, Point center, double radius, double thickness, Brush track, Brush accent, double? value, double? part = null)
        {
            dc.DrawEllipse(null, new Pen(track, thickness), center, radius, radius);
            Action<double, Brush> arc = (percent, brush) =>
            {
                if (percent <= 0) return;
                var pen = new Pen(brush, thickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                if (percent >= 100) { dc.DrawEllipse(null, pen, center, radius, radius); return; }
                double angle = 2 * Math.PI * percent / 100;
                var end = new Point(center.X + radius * Math.Sin(angle), center.Y - radius * Math.Cos(angle));
                var path = new StreamGeometry();
                using (var g = path.Open())
                {
                    g.BeginFigure(new Point(center.X, center.Y - radius), false, false);
                    g.ArcTo(end, new Size(radius, radius), 0, percent > 50, SweepDirection.Clockwise, true, false);
                }
                dc.DrawGeometry(null, pen, path);
            };
            arc(value ?? 0, accent);
            if (part.HasValue) arc(Math.Min(value ?? 0, part.Value), Ui.Color("Coral"));
        }
    }

    internal sealed class CoreBars : FrameworkElement
    {
        internal double?[] Values = new double?[0];
        protected override void OnRender(DrawingContext dc)
        {
            if (Values.Length == 0) return;
            double slot = ActualWidth / Values.Length, width = slot * .78;
            for (int i = 0; i < Values.Length; i++)
            {
                double left = i * slot + slot * .11, h = Math.Max(1, ActualHeight * (Values[i] ?? 0) / 100);
                dc.DrawRoundedRectangle(Ui.Color("Raised"), null, new Rect(left, 0, width, ActualHeight), 2, 2);
                if (Values[i].HasValue) dc.DrawRoundedRectangle(Ui.Color("Mint"), null, new Rect(left, ActualHeight - h, width, h), 2, 2);
            }
        }
    }
}
