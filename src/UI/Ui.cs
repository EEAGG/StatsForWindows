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
