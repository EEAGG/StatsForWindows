using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Stats.Monitoring;

namespace Stats.UI
{
    // Layout is in DIPs. Drawing and mouse routing always use the same immutable cells.
    internal sealed class TaskbarTiles
    {
        internal sealed class Cell
        {
            internal string Id, Key;
            internal string Adapter, Model, Badge;
            internal uint Vendor;
            internal bool? Integrated;
            internal int Number = -1, More;
            internal string Target { get { return Adapter == null ? Id : Id + "/" + Adapter; } }
            internal Module Settings;
            internal int Left, Width;
            internal TileStyle Style;
            internal bool WithValue;
            internal TileReadout Cached, Example;
            internal TileReadout Current(History h, DateTime now)
            {
                if (Example != null) return Example;
                var last = h.Frames.LastOrDefault();
                if (Cached == null || Settings.Refresh == 0 || last == null || last.BreakBefore || Cached.Card != (Adapter ?? h.CardId) ||
                    last.Time - Cached.Time >= Settings.Refresh - .05 || Id == "Clock" || Id == "Bluetooth")
                    Cached = TileReadout.Read(Settings, h, now, Adapter);
                return Cached;
            }
        }
        const int Minimum = 36;
        internal readonly List<Cell> Cells = new List<Cell>();
        internal int Width { get; private set; }
        internal bool Collapsed { get; private set; }
        internal readonly bool Monochrome;
        static readonly Typeface Font = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
        static readonly Brush HitSurface = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0));

        public TaskbarTiles(Preferences prefs, double space, History history = null)
        {
            Monochrome = prefs.Monochrome;
            int available = Math.Max(0, (int)space);
            Reading sample = history == null ? null : history.Latest;
            GraphicsCard[] cards = null;
            // Reserve a usable target for each visible module first. Restore its graphic
            // before spending any spare space on persistent numbers beside the graphics.
            foreach (var m in prefs.Modules.Where(m => m.Enabled))
            {
                int minimum = Math.Min(Column(m), Preferred(m, m.Style));
                if (m.Id == "Gpu" && sample != null && sample.Gpus.Count > 0)
                {
                    cards = m.Cards.Visible(sample, history.CardId).ToArray();
                    if (sample.Gpus.Count > 1) minimum = Minimum;
                }
                if (minimum <= 46 && Cells.Count == 0) minimum = Math.Min(minimum, Math.Max(Minimum, available));
                if (available < minimum) { Collapsed = true; break; }
                Cells.Add(new Cell { Id = m.Id, Settings = m.Copy(), Key = m.ToString(), Width = minimum,
                    Style = m.Style == TileStyle.Compact ? TileStyle.Compact : TileStyle.Value });
                available -= minimum;
            }
            // Spend spare space on more adapters before widening individual tiles.
            // Keep the same numbering even when an intermediate device is hidden.
            if (cards != null)
            {
                int slot = Cells.FindIndex(c => c.Id == "Gpu");
                if (slot >= 0)
                {
                    var first = Cells[slot];
                    int count = Math.Min(cards.Length, 1 + available / Minimum);
                    if (count == 0) first.Adapter = ""; // Only hidden adapters are online.
                    for (int i = 0; i < count; i++)
                    {
                        var c = first;
                        if (i > 0)
                        {
                            c = new Cell { Id = "Gpu", Width = Minimum, Style = first.Style, Settings = prefs.Find("Gpu").Copy() };
                            Cells.Insert(slot + i, c);
                            available -= Minimum;
                        }
                        BindCard(c, sample, cards[i]);
                    }
                    if (count < cards.Length)
                    {
                        Collapsed = true;
                        Cells[slot + count - 1].More = cards.Length - count;
                    }
                }
            }
            var groups = Cells.GroupBy(c => c.Id).ToList();
            foreach (var group in groups)
            {
                var first = group.First();
                int width = Preferred(first.Settings, first.Settings.Style, first.Number);
                int cost = group.Sum(c => width - c.Width);
                if (cost > available || group.Any(c => c.More > 0)) continue;
                available -= cost;
                foreach (var c in group) { c.Style = c.Settings.Style; c.Width = width; }
            }
            foreach (var group in groups)
            {
                var first = group.First();
                int extra = Column(first.Settings);
                bool pin = first.Settings.WithValue && first.Settings.CanPin && first.Style == first.Settings.Style &&
                    !(first.Id == "Gpu" && first.Style == TileStyle.Device) && available >= extra * group.Count();
                foreach (var c in group)
                {
                    if (pin) { c.WithValue = true; c.Width += extra; available -= extra; }
                    c.Left = Width;
                    Width += c.Width;
                }
            }
        }

        // A preset swatch always shows just its defining shape. The combined preview
        // above the editor uses the actual layout, including optional pinned values.
        internal TaskbarTiles(Module item, TileStyle style, bool monochrome, TileReadout example = null, Reading sample = null, GraphicsCard card = null)
        {
            Monochrome = monochrome;
            var cell = new Cell { Id = item.Id, Key = item.ToString(), Style = style, Settings = item.Copy(), Example = example };
            if (card != null) BindCard(cell, sample, card);
            Width = cell.Width = Preferred(item, style, cell.Number);
            Cells.Add(cell);
        }
        static void BindCard(Cell cell, Reading sample, GraphicsCard gpu)
        {
            cell.Adapter = gpu.Id;
            cell.Integrated = gpu.Integrated;
            cell.Model = gpu.Integrated == true ? gpu.Model : gpu.Label(sample, true);
            cell.Vendor = gpu.Vendor;
            cell.Badge = gpu.Badge(sample);
            if (cell.Badge == "i" || cell.Badge == "d") cell.Badge = "";
            int index = sample.Gpus.IndexOf(gpu);
            if (sample.Gpus.Count > 1) cell.Number = index;
            cell.Settings.Accent = cell.Settings.Cards.ColorFor(gpu, index, cell.Settings.Tint);
            cell.Key = cell.Settings.ToString();
        }
        static int Column(Module m)
        {
            if (m.Id == "Network" || m.Data == "IO") return m.Data == "Both" || m.Data == "IO" ? 92 : 78;
            if (m.Id == "Overview") return 72;
            if (m.Id == "Clock") return m.Seconds ? 70 : 51;
            if (m.Data == "Clock" || m.Data == "Rpm" || m.Data == "Free" || m.Data == "Used") return 69;
            if (m.Data == "Watts" || (m.CanRound && m.Precise)) return 59;
            return m.Id == "Cooling" || m.Data == "CpuTemp" || m.Data == "GpuTemp" ? 51 : 46;
        }
        static int Preferred(Module m, TileStyle style, int number = -1)
        {
            if (m.Id == "Gpu" && style == TileStyle.Device) return m.Precise ? 76 : 62;
            if (style == TileStyle.Compact) return Column(m);
            if (style == TileStyle.Value) return Column(m) + 23;
            return TileGraphic.Width(m, style);
        }
        internal Cell At(int x, int pixels)
        {
            if (pixels <= 0 || x < 0 || x >= pixels) return null;
            double unit = x * (double)Width / pixels;
            return Cells.FirstOrDefault(c => unit >= c.Left && unit < c.Left + c.Width);
        }
        internal bool Matches(TaskbarTiles other)
        {
            return other != null && Monochrome == other.Monochrome && Cells.Count == other.Cells.Count && Width == other.Width &&
                Cells.Zip(other.Cells, (a, b) => a.Key == b.Key && a.Integrated == b.Integrated && a.Badge == b.Badge && a.Model == b.Model && a.Vendor == b.Vendor && a.Adapter == b.Adapter && a.Number == b.Number && a.More == b.More &&
                    a.Width == b.Width && a.Style == b.Style && a.WithValue == b.WithValue).All(same => same);
        }
        internal static Brush Tint(string key, bool light)
        {
            if (!light) return Ui.Color(key);
            var rgb = ((SolidColorBrush)Ui.Color(key)).Color;
            return new SolidColorBrush(Color.FromRgb((byte)(rgb.R * .42), (byte)(rgb.G * .42), (byte)(rgb.B * .50)));
        }
        internal static void Text(DrawingContext dc, string value, double x, double y, double maxWidth, double size, Brush brush, double dpi, bool center = false)
        {
            var text = new FormattedText(value, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Font, size, brush, dpi);
            double scale = Math.Min(1, maxWidth / Math.Max(1, text.Width));
            if (center) x += (maxWidth - text.Width * scale) / 2;
            dc.PushTransform(new TranslateTransform(Math.Round(x * dpi) / dpi, Math.Round((y - text.Height / 2) * dpi) / dpi));
            dc.PushTransform(new ScaleTransform(scale, 1));
            dc.DrawText(text, new Point());
            dc.Pop(); dc.Pop();
        }
        internal RenderTargetBitmap Render(History h, int width, int height, bool paused, bool light, string hovered = null)
        {
            var visual = new DrawingVisual();
            var dpi = width / (double)Width;
            var foreground = light ? Brushes.Black : Brushes.WhiteSmoke;
            var track = new SolidColorBrush(Color.FromArgb(52, foreground.Color.R, foreground.Color.G, foreground.Color.B));
            var now = DateTime.Now;
            using (var dc = visual.RenderOpen())
            {
                dc.PushTransform(new ScaleTransform(dpi, height / 38.0));
                // Zero-alpha pixels in layered windows pass clicks to Explorer. One unit of
                // alpha keeps the spaces inside a tile clickable without an opaque backdrop.
                dc.DrawRectangle(HitSurface, null, new Rect(0, 0, Width, 38));
                foreach (var c in Cells)
                {
                    Brush ink = foreground;
                    var accent = paused ? Tint("Gold", light) : Monochrome ? ink : Tint(c.Settings.Tint, light);
                    dc.PushTransform(new TranslateTransform(c.Left, 0));
                    if (hovered == c.Target) dc.DrawRoundedRectangle(accent, null, new Rect(c.Width / 2.0 - 8, 36, 16, 2), 1, 1);
                    var secondary = Monochrome ? new SolidColorBrush(Color.FromArgb(158, foreground.Color.R, foreground.Color.G, foreground.Color.B))
                        : Tint(c.Settings.Tint == "Coral" ? "Blue" : "Coral", light);
                    var reading = c.Current(h, now);
                    Brush brand = Monochrome ? ink : light && c.Vendor == 0x10de ? Tint("GeForce", true) : Ui.BrandInk(c.Vendor);
                    if (!paused && !Monochrome && reading.Degrees.HasValue)
                    {
                        var heat = Tint(Ui.HeatKey(reading.Degrees), light);
                        if (reading.Field == Metric.CpuTemperature || reading.Field == Metric.GpuTemperature) accent = ink = heat;
                        else dc.DrawRoundedRectangle(heat, null, new Rect(c.Width - 9, 1, 6, 2.5), 1, 1);
                    }
                    if (!paused && c.Model != null && (hovered == c.Target || c.Style == TileStyle.Compact || c.Style == TileStyle.Value || !TileGraphic.Available(c.Style, reading)))
                        Identity(dc, c, reading, accent, ink, dpi, brand, hovered == c.Target);
                    else
                    {
                        DrawCell(dc, c, reading, h, paused, hovered == c.Target, accent, ink, track, secondary, dpi, brand, Monochrome, light);
                    }
                    dc.Pop();
                }
                dc.Pop();
            }
            var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(visual);
            return bitmap;
        }
        internal static void DrawBrand(DrawingContext dc, uint vendor, Brush brand, double x, double y, double size)
        {
            var mark = Ui.Mark(vendor);
            var bounds = mark.Bounds;
            double scale = size / bounds.Width;
            dc.PushTransform(new TranslateTransform(x - bounds.X * scale, y - bounds.Y * scale));
            dc.PushTransform(new ScaleTransform(scale, scale));
            dc.DrawGeometry(brand, null, mark);
            dc.Pop(); dc.Pop();
        }
        static void Identity(DrawingContext dc, Cell c, TileReadout t, Brush accent, Brush ink, double dpi, Brush brand, bool hover)
        {
            string tag = hover ? c.Model : c.Badge;
            if (!hover && c.Width >= 60 && c.Model.Length <= 8) tag = c.Model;
            if (c.More > 0) tag = (hover ? c.Badge : tag) + " +" + c.More;
            double icon = tag.Length == 0 ? 19 : 16;
            double start = Math.Max(2, (c.Width - icon - (tag.Length == 0 ? 0 : 3 + tag.Length * 6.5)) / 2);
            TileGraphic.AdapterIcon(dc, c, brand, start, 10, icon, dpi, false);
            if (tag.Length > 0) Text(dc, tag, start + icon + 2, 10, c.Width - start - icon - 4, 11, accent, dpi);
            string value = (t.Title == "VRAM" ? "M " : "") + t.Value;
            if (hover && c.Width >= 60 && (c.Style == TileStyle.GpuPair || c.Style == TileStyle.Device)) value += "  " + t.ExtraValue;
            else if (hover && c.Style == TileStyle.GpuRings) value += "  M " + Display.Percent(t.Vram);
            Text(dc, value, 2, 26, c.Width - 4, 13, ink, dpi, true);
        }
        static void DrawCell(DrawingContext dc, Cell c, TileReadout t, History h, bool paused, bool hovered,
            Brush accent, Brush ink, Brush track, Brush secondary, double dpi, Brush brand, bool mono, bool light)
        {
            if (paused && c.Id != "Clock")
            {
                Glyph.Draw(dc, "Pause", accent, 3, new Rect(c.Width / 2.0 - 8, 3, 16, 16));
                Text(dc, c.Model ?? c.Settings.Name, 3, 26, c.Width - 6, 11, accent, dpi, true);
                return;
            }
            // Hover swaps content in place. It never moves a neighbour or changes
            // the click target between mouse-down and mouse-up.
            if (c.Style == TileStyle.Compact || c.Style == TileStyle.Value ||
                (hovered && !c.WithValue && c.Style != TileStyle.GpuPair && c.Style != TileStyle.GpuRings) || !TileGraphic.Available(c.Style, t))
            {
                Readout(dc, c, t, 0, c.Width, accent, ink, dpi, c.Style == TileStyle.Compact);
                return;
            }
            int width = c.Width - (c.WithValue ? Column(c.Settings) : 0);
            bool values = c.Style == TileStyle.GpuRings && hovered && !c.WithValue;
            if (!values) new TileGraphic(dc, accent, ink, track, secondary, dpi, brand).Draw(c, t, h, width, mono, light);
            if (c.Style == TileStyle.GpuRings && (values || c.WithValue))
            {
                int left = values ? 0 : width, room = c.Width - left;
                string prefix = values && c.Number >= 0 ? "G" + c.Number + " " : "";
                Text(dc, prefix + t.Value, left + 2, 11, room - 4, 12, accent, dpi, true);
                Text(dc, "M " + Display.Percent(t.Vram, c.Settings.Precise), left + 2, 26, room - 4, 12, ink, dpi, true);
            }
            else if (c.WithValue) Readout(dc, c, t, width - 3, c.Width - width, accent, ink, dpi, false, true);
        }
        static void Readout(DrawingContext dc, Cell c, TileReadout t, int left, int width, Brush accent, Brush ink,
            double dpi, bool label, bool beside = false)
        {
            bool symbol = !label && !beside && !(c.Id == "Clock" && width <= Column(c.Settings));
            bool wide = symbol && width >= Column(c.Settings) + 18;
            if (wide)
            {
                Glyph.Draw(dc, c.Id, accent, 2.1, new Rect(left + 5, 9, 20, 20));
                width -= 23; left += 23;
            }
            double x = left + 4, room = width - 8;
            if (t.Paired)
            {
                bool hardware = c.Id == "Overview" && !label;
                double slot = Math.Min(c.Id == "Overview" && !hardware ? 28 : 16, room * .42);
                for (int i = 0; i < 2; i++)
                {
                    double y = 11 + 16 * i;
                    string title = i == 0 ? t.Title : t.SecondTitle;
                    var color = i == 0 ? accent : ink;
                    if (hardware || c.Id == "Network")
                    {
                        string icon = hardware ? TileGraphic.DeviceId(title) : title == "↑" ? "Up" : "Down";
                        Glyph.Draw(dc, icon, color, 2.4, new Rect(x, y - 7, slot - 2, 14));
                    }
                    else Text(dc, title, x, y, slot - 2, 10.5, color, dpi);
                    Text(dc, i == 0 ? t.Value : t.SecondValue, x + slot, y, room - slot, 12, ink, dpi);
                }
                return;
            }
            string caption = t.Title;
            if (!label)
            {
                // Retain qualifiers that identify a submetric or a volume. A device
                // silhouette already identifies the hardware, including in monochrome.
                if ((c.Id == "Cpu" && caption == "CPU") || (c.Id == "Gpu" && caption == "GPU") ||
                    (c.Id == "Memory" && caption == "RAM") || (c.Id == "Disk" && caption == "DISK") ||
                    (c.Id == "Cooling" && caption == "FAN") || c.Id == "Bluetooth" || (c.Id == "Power" && caption == "PWR"))
                    caption = "";
                if (symbol && !wide)
                {
                    double iconX = caption == "" ? left + width / 2.0 - 8 : x;
                    Glyph.Draw(dc, c.Id, accent, 2.25, new Rect(iconX, 2, 16, 16));
                    if (caption != "") Text(dc, caption, x + 18, 10, room - 18, 10, accent, dpi, true);
                    Text(dc, t.Value, x, 26, room, 13, ink, dpi, true);
                    return;
                }
            }
            if (caption == "") Text(dc, t.Value, x, 19, room, 15, ink, dpi, true);
            else
            {
                Text(dc, caption, x, 11, room, 10.5, accent, dpi, true);
                Text(dc, t.Value, x, 26, room, 13, ink, dpi, true);
            }
        }
    }
}

