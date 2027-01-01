using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;


namespace Stats.UI
{
    // All icons use the same 24-unit grid so that strokes also align at small sizes.
    public sealed class Glyph : FrameworkElement
    {
        static readonly Dictionary<string, Geometry> Paths = new Dictionary<string, Geometry>();
        internal static string Svg(string key)
        {
            return Paths[key].ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
        static Glyph()
        {
            Add("Bluetooth", "M5 6 L18 17 L12 22 V2 L18 7 L5 18");
            Add("Back", "M15 5 L8 12 L15 19");
            Add("Overview", "M3 4 Q3 3 4 3 H9 Q10 3 10 4 V9 Q10 10 9 10 H4 Q3 10 3 9 Z M14 4 Q14 3 15 3 H20 Q21 3 21 4 V9 Q21 10 20 10 H15 Q14 10 14 9 Z M3 15 Q3 14 4 14 H9 Q10 14 10 15 V20 Q10 21 9 21 H4 Q3 21 3 20 Z M14 15 Q14 14 15 14 H20 Q21 14 21 15 V20 Q21 21 20 21 H15 Q14 21 14 20 Z");
            Add("Processes", "M3 5 Q3 3.5 5 3.5 H19 Q21 3.5 21 5 V19 Q21 20.5 19 20.5 H5 Q3 20.5 3 19 Z M7.5 16 V12 M12 16 V8 M16.5 16 V10");
            Add("Cooling", "M14.5 12 A2.5 2.5 0 1 0 9.5 12 A2.5 2.5 0 1 0 14.5 12 M10 10 C4 4 11 1 15 3 C18 4 13 5 13 9 M14 10 C20 4 23 11 21 15 C20 18 19 13 15 13 M14 14 C20 20 13 23 9 21 C6 20 11 19 11 15 M10 14 C4 20 1 13 3 9 C4 6 5 11 9 11");
            Add("Cpu", "M5 7 Q5 5 7 5 H17 Q19 5 19 7 V17 Q19 19 17 19 H7 Q5 19 5 17 Z M9 9 H15 V15 H9 Z M9 2 V5 M15 2 V5 M9 19 V22 M15 19 V22 M2 9 H5 M2 15 H5 M19 9 H22 M19 15 H22");
            Add("Memory", "M3 6 H21 Q22 6 22 7 V15 Q22 16 21 16 H3 Q2 16 2 15 V7 Q2 6 3 6 Z M6 9.4 V12.6 M10 9.4 V12.6 M14 9.4 V12.6 M18 9.4 V12.6 M5 16 V19 M8.5 16 V19 M12 16 V19 M15.5 16 V19 M19 16 V19");
            Add("Gpu", "M2 4 V19 M2 6 H20 Q22 6 22 8 V15 Q22 17 20 17 H2 M7 17 V20 H15 V17 M11.5 11.5 A3 3 0 1 0 5.5 11.5 A3 3 0 1 0 11.5 11.5 M15.5 10 H18 M15.5 13 H18");
            Add("Disk", "M2 14 L5.3 5.7 Q5.6 5 6.5 5 H17.5 Q18.4 5 18.7 5.7 L22 14 M4 12.5 H20 Q22 12.5 22 14.5 V17 Q22 19 20 19 H4 Q2 19 2 17 V14.5 Q2 12.5 4 12.5 Z M6 15.8 H6.3 M10 15.8 H10.3");
            Add("Network", "M2 8 Q12 -0.2 22 8 M5.2 11.5 Q12 5.8 18.8 11.5 M8.5 15 Q12 12 15.5 15 M12 18.5 V19");
            Add("Power", "M13.5 2 L4.5 13 H11 L10.5 22 L19.5 10.5 H13 Z");
            Add("Settings", "M10 2 L14 2 14.8 4.7 17 5.9 19.6 5.3 21.6 8.8 19.7 10.8 V13.2 L21.6 15.2 19.6 18.7 17 18.1 14.8 19.3 14 22 H10 L9.2 19.3 7 18.1 4.4 18.7 2.4 15.2 4.3 13.2 V10.8 L2.4 8.8 4.4 5.3 7 5.9 9.2 4.7 Z M15.4 12 A3.4 3.4 0 1 0 8.6 12 A3.4 3.4 0 1 0 15.4 12");
            Add("Monitor", "M4 4 H20 Q22 4 22 6 V15 Q22 17 20 17 H4 Q2 17 2 15 V6 Q2 4 4 4 Z M12 17 V21 M8 21 H16");
            Add("LoadLog", "M3 11 A9 9 0 1 1 5 18 M3 5 V11 H9 M12 7 V12 L16 14");
            Add("Clock", "M21.5 12 A9.5 9.5 0 1 0 2.5 12 A9.5 9.5 0 1 0 21.5 12 M12 7 V12 L15.5 14");
            Add("Chevron", "M9 5.8 L15.2 12 9 18.2");
            Add("Next", "M5 12 H19 M13 6 L19 12 13 18");
            Add("Down", "M12 3 V21 M5 14 L12 21 19 14");
            Add("Up", "M12 21 V3 M5 10 L12 3 19 10");
            Add("Pause", "M8 5 V19 M16 5 V19");
            Add("Play", "M6.5 4 V20 L19 12 Z");
            Add("Close", "M5 5 L19 19 M19 5 L5 19");
            Add("Minimize", "M4 12 H20");
            Add("Maximize", "M5 5 H19 V19 H5 Z");
            Add("Restore", "M8 8 H19 V19 H8 Z M5 15 V5 H15");
            Add("Pin", "M13 3 L21 11 M14.5 4.5 L8 10 4.5 10.5 13.5 19.5 14 16 19.5 9.5 M9 15 L3 21");
            Add("Exit", "M12 2 V12 M6.5 5 A9 9 0 1 0 17.5 5");
            Add("Search", "M17.2 10.1 A7.1 7.1 0 1 0 3 10.1 A7.1 7.1 0 1 0 17.2 10.1 M15.2 15.2 L21 21");
            Add("Check", "M4 12 L10 18 20 6");
            Add("Logo", "M3.2 10 V15 M9 4 V20 M15 8 V16.5 M20.8 5.5 V12");
        }
        static void Add(string key, string data)
        {
            var path = Geometry.Parse(data);
            path.Freeze();
            Paths.Add(key, path);
        }
        public static readonly DependencyProperty KindProperty = DependencyProperty.Register("Kind", typeof(string), typeof(Glyph),
            new FrameworkPropertyMetadata("Overview", FrameworkPropertyMetadataOptions.AffectsRender));
        public string Kind { get { return (string)GetValue(KindProperty); } set { SetValue(KindProperty, value); } }
        public static readonly DependencyProperty StrokeProperty = DependencyProperty.Register("Stroke", typeof(Brush), typeof(Glyph),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
        public static readonly DependencyProperty StrokeThicknessProperty = DependencyProperty.Register("StrokeThickness", typeof(double), typeof(Glyph),
            new FrameworkPropertyMetadata(1.85, FrameworkPropertyMetadataOptions.AffectsRender));
        public Brush Stroke { get { return (Brush)GetValue(StrokeProperty); } set { SetValue(StrokeProperty, value); } }
        public double StrokeThickness { get { return (double)GetValue(StrokeThicknessProperty); } set { SetValue(StrokeThicknessProperty, value); } }
        internal static void Draw(DrawingContext dc, string kind, Brush stroke, double thickness, Rect box)
        {
            double scale = Math.Min(box.Width, box.Height) / 24;
            dc.PushTransform(new TranslateTransform(box.Left, box.Top));
            dc.PushTransform(new ScaleTransform(scale, scale));
            var pen = new Pen(stroke, thickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
            dc.DrawGeometry(null, pen, Paths[kind]);
            dc.Pop();
            dc.Pop();
        }
        protected override void OnRender(DrawingContext dc) { Draw(dc, Kind, Stroke, StrokeThickness, new Rect(RenderSize)); }
    }
}
