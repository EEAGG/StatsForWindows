using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Windows.Markup;

namespace Stats
{
    // The source language is also the fallback for new strings.
    internal static class L
    {
        internal static readonly string[] Options = { "auto", "zh-Hans", "zh-Hant", "en" };
        internal static CultureInfo Culture = CultureInfo.GetCultureInfo("zh-CN");
        static readonly Dictionary<string, string[]> Catalog = Load();
        static int column;

        static Dictionary<string, string[]> Load()
        {
            var catalog = new Dictionary<string, string[]>(StringComparer.Ordinal);
            using (var reader = new StreamReader(typeof(L).Assembly.GetManifestResourceStream("Stats.Languages.tsv")))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    var fields = line.Replace("\\s", " ").Replace("\\n", "\n").Split('\t');
                    if (fields.Length != 3 || Array.Exists(fields, string.IsNullOrEmpty))
                        throw new InvalidDataException("Invalid translation row: " + line);
                    catalog.Add(fields[0], fields);
                }
            }
            return catalog;
        }
        internal static string Resolve(string preference, CultureInfo system)
        {
            if (preference != "auto" && Array.IndexOf(Options, preference) > 0) return preference;
            if (system.TwoLetterISOLanguageName != "zh" && !system.Name.StartsWith("zh-", StringComparison.OrdinalIgnoreCase)) return "en";
            return system.Name.StartsWith("zh-Hant", StringComparison.OrdinalIgnoreCase) ||
                system.Name == "zh-TW" || system.Name == "zh-HK" || system.Name == "zh-MO" ? "zh-Hant" : "zh-Hans";
        }
        internal static void Use(string preference)
        {
            var language = Resolve(preference, CultureInfo.CurrentUICulture);
            column = Array.IndexOf(Options, language) - 1;
            Culture = CultureInfo.GetCultureInfo(column == 0 ? "zh-CN" : column == 1 ? "zh-TW" : "en-US");
        }
        internal static Dictionary<string, string[]> DashboardText(string html)
        {
            var result = new Dictionary<string, string[]>();
            foreach (var entry in Catalog)
                if (html.Contains("'" + entry.Key + "'")) result.Add(entry.Key, entry.Value);
            return result;
        }
        internal static string T(string key)
        {
            string[] values;
            return column != 0 && Catalog.TryGetValue(key, out values) ? values[column] : key;
        }
    }
}
namespace Stats.UI
{
    public sealed class TranslateExtension : MarkupExtension
    {
        readonly string key;
        public TranslateExtension(string key) { this.key = key; }
        public override object ProvideValue(IServiceProvider provider) { return L.T(key); }
    }
}
