using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Stats.Monitoring;

namespace Stats.UI
{
    // Common building blocks for the overview, detail pages and tray panel.
    internal static class Ui
    {
        internal static string HeatKey(double? degrees)
        {
            return !degrees.HasValue ? "Muted" : degrees >= 85 ? "Coral" : degrees >= 70 ? "Gold" : degrees >= 50 ? "Mint" : "Blue";
        }
        internal static TextBlock Heat(List<Action<Reading>> updates, Func<Reading, double?> get, double size)
        {
            var label = Label(Display.Missing, size, "Muted", true);
            label.ToolTip = L.T("温度色阶  ·  蓝 <50°C   绿 ≥50°C   黄 ≥70°C   红 ≥85°C\n仅用于比较读数，具体温限取决于设备。");
            updates.Add(s => { var t = get(s); label.Text = Display.Temperature(t); label.Foreground = Color(HeatKey(t)); });
            return label;
        }
        internal static Brush BrandInk(uint vendor)
        {
            return vendor == 0x10de ? Color("GeForce") : vendor == 0x1002 ? Color("Radeon") : vendor == 0x8086 ? Color("Blue") : Color("Muted");
        }
        static readonly Dictionary<uint, Geometry> marks = new Dictionary<uint, Geometry>();
        internal static Geometry Mark(uint vendor)
        {
            lock (marks)
            {
                Geometry shape;
                if (!marks.TryGetValue(vendor, out shape))
                {
                    shape = Geometry.Parse(MarkPath(vendor));
                    shape.Freeze();
                    marks[vendor] = shape;
                }
                return shape;
            }
        }
        internal static string MarkPath(uint vendor)
        {
            return vendor == 0x10de ? "M0,8 Q9,-3 18,8 Q9,19 0,8 Z M3,8 Q9,1 15,8 Q9,15 3,8 Z M7,8 A2,2 0 1 0 11,8 A2,2 0 1 0 7,8" :
                    vendor == 0x1002 ? "M2,0 L16,0 16,14 12,10 12,4 6,4 Z M0,8 L4,4 4,12 12,12 8,16 0,16 Z" :
                    vendor == 0x8086 ? "M0,0 H6 V6 H0 Z M8,2 H16 V16 H2 V8 H5 V13 H13 V5 H8 Z" : "M8,0 L16,8 8,16 0,8 Z";
        }
        internal static FrameworkElement Brand(GraphicsCard gpu)
        {
            var path = new System.Windows.Shapes.Path { Width = 18, Height = 16, Stretch = Stretch.Uniform,
                Fill = BrandInk(gpu.Vendor), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Data = Mark(gpu.Vendor) };
            path.ToolTip = gpu.Name;
            return path;
        }
        public static Brush Color(string key) { return (Brush)Application.Current.Resources[key]; }
        public static Style Style(string key) { return (Style)Application.Current.Resources[key]; }
        public static TextBlock Label(string text, double size = 13, string color = "Text", bool bold = false)
        {
            return new TextBlock { Text = text, FontSize = size, Foreground = Color(color),
                FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
                TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        }
        public static Glyph Icon(string kind, string color = "Muted", double size = 18)
        {
            return new Glyph { Kind = kind, Stroke = Color(color), Width = size, Height = size };
        }
        public static StackPanel Stack(params UIElement[] children)
        {
            var stack = new StackPanel();
            foreach (var control in children) stack.Children.Add(control);
            return stack;
        }
        public static StackPanel Row(params UIElement[] children)
        {
            var row = Stack(children);
            row.Orientation = Orientation.Horizontal;
            return row;
        }
        public static T Gap<T>(this T item, double left = 0, double top = 0, double right = 0, double bottom = 0) where T : FrameworkElement
        {
            item.Margin = new Thickness(left, top, right, bottom);
            return item;
        }
        public static DockPanel Pair(UIElement left, UIElement right)
        {
            var dock = new DockPanel();
            DockPanel.SetDock(right, Dock.Right);
            dock.Children.Add(right); dock.Children.Add(left);
            return dock;
        }
        public static Border Panel(UIElement child)
        {
            return new Border { Style = Style("Card"), Child = child };
        }
        public static Border Rule()
        {
            return new Border { Height = 1, Background = Color("Edge") };
        }
        public static Grid Columns(double[] weights, params UIElement[] cells)
        {
            var grid = new Grid();
            for (int i = 0; i < cells.Length; i++)
            {
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Abs(weights[i]), weights[i] > 0 ? GridUnitType.Star : GridUnitType.Pixel) });
                Grid.SetColumn(cells[i], i); grid.Children.Add(cells[i]);
            }
            return grid;
        }
        public static Grid Equal(params FrameworkElement[] cells)
        {
            for (int i = 0; i < cells.Length; i++) cells[i].Gap(i == 0 ? 0 : 7, 0, i == cells.Length - 1 ? 0 : 7);
            return Columns(Enumerable.Repeat(1.0, cells.Length).ToArray(), cells);
        }
        public static Button Action(string caption, Action click, string style = "Action")
        {
            var button = new Button { Content = caption, Style = Style(style) };
            button.Click += delegate { click(); };
            return button;
        }
        public static Button More(string caption, Action click)
        {
            var b = Action(caption, click, "Shortcut");
            b.Content = Row(Label(caption, 12.5, "Muted"), Icon("Chevron", "Muted", 14).Gap(4));
            return b;
        }
        public static Border Segments(string[] names, int selected, Action<int> changed)
        {
            var row = Row();
            for (int i = 0; i < names.Length; i++)
            {
                int index = i;
                var radio = new RadioButton { Style = Style("Segment"), Content = names[i], IsChecked = i == selected };
                radio.Checked += delegate { changed(index); };
                row.Children.Add(radio);
            }
            return new Border { Style = Style("Segments"), Background = Color("Canvas"), Child = row };
        }
        public static StackPanel Title(string title, string icon, string color)
        {
            return Row(Icon(icon, color, 19).Gap(0, 0, 9), Label(title, 15, "Text", true));
        }
    }
}
