using System;
using System.Collections.Generic;
using System.Linq;
using Stats.Monitoring;

namespace Stats
{
    // The taskbar can follow the dashboard or keep its own set of visible adapters.
    // Exclusions let newly detected devices appear automatically, including after an upgrade.
    internal sealed class GpuOptions
    {
        internal bool Follow;
        internal string Secondary = "VramUsed";
        internal static readonly string[] Extras = { "VramUsed", "GpuTemp", "Watts", "Load" };
        internal readonly HashSet<string> Hidden = new HashSet<string>();
        internal readonly Dictionary<string, string> Colors = new Dictionary<string, string>();
        internal string Extra(string data) { return data == Secondary ? "VramUsed" : Secondary; }

        internal string ColorFor(GraphicsCard card, int index, string first)
        {
            string color;
            if (Colors.TryGetValue(card.Key, out color)) return color;
            var colors = new[] { "Blue", "Mint", "Gold", "Lavender", "Coral" };
            return colors[(Array.IndexOf(colors, first) + index) % colors.Length];
        }

        internal IEnumerable<GraphicsCard> Visible(Reading sample, string selected)
        {
            if (sample == null || sample.Gpus.Count == 0) return Enumerable.Empty<GraphicsCard>();
            return Follow ? new[] { sample.Card(selected) } : sample.Gpus.Where(g => !Hidden.Contains(g.Key));
        }

        // Encode the device keys independently of the delimiters of the module list.
        public override string ToString()
        {
            return (Follow ? "one" : "all") + "|" + Secondary + "|" +
                string.Join("|", Hidden.OrderBy(k => k).Select(k => Uri.EscapeDataString(k) + "=off")
                    .Concat(Colors.OrderBy(p => p.Key).Select(p => Uri.EscapeDataString(p.Key) + "=" + p.Value)));
        }
        internal static GpuOptions Parse(string value)
        {
            var options = new GpuOptions();
            if (string.IsNullOrEmpty(value)) return options;
            string[] fields = value.Split('|');
            options.Follow = fields[0] == "one";
            if (fields.Length > 1 && Extras.Contains(fields[1])) options.Secondary = fields[1];
            foreach (string field in fields.Skip(2))
            {
                var pair = field.Split('=');
                if (pair.Length != 2 || pair[0].Length == 0 || pair[0].Length > 256) continue;
                string key = Uri.UnescapeDataString(pair[0]);
                if (pair[1] == "off") options.Hidden.Add(key);
                else if (Module.Palette.Contains(pair[1])) options.Colors[key] = pair[1];
            }
            return options;
        }
    }
}
