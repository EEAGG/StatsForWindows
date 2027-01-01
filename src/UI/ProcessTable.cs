using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Stats.Monitoring;

namespace Stats.UI
{
    internal sealed class ProcessTable
    {
        readonly List<ProcessRow> rows = new List<ProcessRow>();
        readonly StackPanel contents = Ui.Stack();
        readonly TextBlock empty = Ui.Label(L.T("正在读取进程…"), 13, "Muted");
        readonly bool compact;
        readonly int limit;
        readonly TextBox filter;

        List<AppUsage> apps;
        bool byMemory;
        public readonly FrameworkElement View;

        public ProcessTable(int limit, bool memory, Action<bool> more)
        {
            this.limit = limit;
            byMemory = memory;
            compact = more != null;
            var header = Ui.Label(compact ? L.T("活跃进程") : L.T("资源占用"), 15, "Text", true);
            var sort = Ui.Segments(new[] { "CPU", L.T("内存") }, memory ? 1 : 0, index => { byMemory = index == 1; Render(); });
            FrameworkElement tools;
            if (compact) tools = Ui.Row(sort, Ui.More(L.T("查看全部"), () => more(byMemory)).Gap(12, 0, -5));
            else
            {
                filter = new TextBox { Background = Brushes.Transparent, BorderThickness = new Thickness(0),
                    CaretBrush = Ui.Color("Text"), Foreground = Ui.Color("Text"), Width = 156, FontSize = 13,
                    VerticalContentAlignment = VerticalAlignment.Center, Padding = new Thickness(3, 0, 0, 0) };
                var hint = Ui.Label(L.T("搜索进程或 PID"), 12.5, "Subtle").Gap(5);
                hint.IsHitTestVisible = false;
                var search = new Grid(); search.Children.Add(filter); search.Children.Add(hint);
                filter.TextChanged += delegate { hint.Visibility = filter.Text == "" ? Visibility.Visible : Visibility.Hidden; Render(); };
                var input = new Border { Background = Ui.Color("Canvas"), CornerRadius = new CornerRadius(7),
                    Padding = new Thickness(10, 6, 6, 6), Child = Ui.Row(Ui.Icon("Search", "Subtle", 16), search) };
                tools = Ui.Row(input.Gap(0, 0, 12), sort);
            }
            var gridHeader = Ui.Columns(Widths, Ui.Label(L.T("进程名称"), 12, "Subtle"), Ui.Label("PID", 12, "Subtle"),
                Ui.Label("CPU", 12, "Subtle"), Ui.Label(L.T("内存占用"), 12, "Subtle"));
            gridHeader.ToolTip = L.T("CPU 为占全部逻辑处理器的比例，内存为专用工作集。");
            var top = Ui.Stack(Ui.Pair(header, tools), gridHeader.Gap(0, 12, 0, 8), Ui.Rule());
            if (!compact)
            {
                var scroller = new ScrollViewer { Content = contents, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
                var dock = new DockPanel();
                DockPanel.SetDock(top, Dock.Top);
                dock.Children.Add(top); dock.Children.Add(scroller);
                View = Ui.Panel(dock);
            }
            else View = Ui.Panel(Ui.Stack(top, contents));
            contents.Children.Add(empty.Gap(0, 18));
        }

        static readonly double[] Widths = { 36, 14, 26, 24 };
        public void Update(Reading sample) { apps = sample.Apps; Render(); }
        void Render()
        {
            if (apps == null) return;
            IEnumerable<AppUsage> list = apps;
            string query = compact ? "" : filter.Text.Trim();
            if (query != "") list = list.Where(p => p.Name.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 || p.Id.ToString().Contains(query));
            int index = 0;
            foreach (var app in list.OrderByDescending(p => byMemory ? p.Ram : p.Cpu).ThenByDescending(p => p.Ram).Take(limit))
            {
                if (index == rows.Count)
                {
                    var row = new ProcessRow(compact);
                    rows.Add(row); contents.Children.Add(row.View);
                }
                rows[index++].Update(app);
            }
            for (int j = index; j < rows.Count; j++) rows[j].View.Visibility = Visibility.Collapsed;
            empty.Text = apps.Count == 0 ? L.T("暂无可用进程数据") : L.T("没有匹配的进程");
            empty.Visibility = index == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        static readonly string[] Accents = { "Mint", "Blue", "Lavender", "Gold", "Coral" };
        internal static string Accent(string name) { return Accents[(uint)(name ?? "").GetHashCode() % Accents.Length]; }

        sealed class ProcessRow
        {
            readonly TextBlock initial = Ui.Label("", 12.5, "Text", true);
            readonly TextBlock name = Ui.Label("", 13.5);
            readonly TextBlock id = Ui.Label("", 13, "Muted");
            readonly TextBlock load = Ui.Label("");
            readonly TextBlock memory = Ui.Label("");
            readonly ProgressBar bar = new ProgressBar { Height = 4, VerticalAlignment = VerticalAlignment.Center };
            readonly Border token;
            public readonly Grid View;

            public ProcessRow(bool compact)
            {
                initial.HorizontalAlignment = HorizontalAlignment.Center;
                token = new Border { Child = initial, Width = 22, Height = 22, CornerRadius = new CornerRadius(6) };
                load.Width = 58;
                View = Ui.Columns(Widths,
                    Ui.Columns(new[] { -32.0, 1 }, token.Gap(0, 0, 10), name.Gap(0, 0, 14)), id,
                    Ui.Columns(new[] { -58.0, 1 }, load, bar.Gap(0, 0, 30)), memory);
                View.Height = compact ? 34 : 39;
            }
            public void Update(AppUsage app)
            {
                View.Visibility = Visibility.Visible;
                if (name.Text != app.Name)
                {
                    name.Text = app.Name;
                    name.ToolTip = app.Name;
                    initial.Text = string.IsNullOrEmpty(app.Name) ? "·" : System.Globalization.StringInfo.GetNextTextElement(app.Name).ToUpperInvariant();
                    var color = (SolidColorBrush)Ui.Color(Accent(app.Name));
                    initial.Foreground = color;
                    token.Background = new SolidColorBrush(color.Color) { Opacity = 0.13 };
                }
                id.Text = app.Id.ToString();
                load.Text = Display.Percent(app.Cpu, true);
                bar.Value = app.Cpu ?? 0;
                memory.Text = Display.Bytes(app.Ram);
            }
        }
    }
}

