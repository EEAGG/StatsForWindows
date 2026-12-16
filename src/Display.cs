using System;
using System.Globalization;
using Stats.Monitoring;

namespace Stats
{
    internal static class Display
    {
        public const string Missing = "—";
        static readonly string[] Units = { "B", "KB", "MB", "GB", "TB", "PB" };

        public static string Number(double? value, string format = "0", string suffix = "")
        {
            return value.HasValue ? value.Value.ToString(format, CultureInfo.InvariantCulture) + suffix : Missing;
        }
        public static string Temperature(double? value) { return Number(value, "0.#", " °C"); }
        public static string Percent(double? value, bool precise = false)
        {
            return Number(value, precise ? "0.0" : "0", "%");
        }
        public static string Bytes(double? bytes, bool rate = false)
        {
            if (!bytes.HasValue) return Missing;
            double value = Math.Max(0, bytes.Value);
            int unit = 0;
            while (value >= 1024 && unit < Units.Length - 1) { unit++; value /= 1024; }
            return Number(value, unit == 0 || value >= 100 ? "0" : rate && value < 10 ? "0.00" : "0.0", " " + Units[unit] + (rate ? "/s" : ""));
        }
        public static string Rate(double? value) { return Bytes(value, true); }
        public static string NetworkRate(double? bytes, bool bits)
        {
            if (!bits) return Rate(bytes);
            if (!bytes.HasValue) return Missing;
            double n = Math.Max(0, bytes.Value * 8);
            string[] units = { " b/s", " Kb/s", " Mb/s", " Gb/s", " Tb/s" };
            int i = 0;
            while (n >= 1000 && i < units.Length - 1) { i++; n /= 1000; }
            return Number(n, i == 0 || n >= 100 ? "0" : n >= 10 ? "0.0" : "0.00", units[i]);
        }
        public static string Ghz(double? mhz) { return Number(mhz / 1000, "0.00", " GHz"); }
        public static string Uptime(TimeSpan value)
        {
            return (value.Days > 0 ? value.Days + L.T(" 天 ") : "") + value.ToString(@"hh\:mm\:ss");
        }
        public static string PowerText(Reading reading)
        {
            return reading.HasBattery ? Percent(reading.Charge) + (reading.Charging ? L.T(" · 充电中") : " · " + reading.Power) : reading.Power;
        }
    }
}
