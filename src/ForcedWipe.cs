using System;
using System.Text.RegularExpressions;

namespace Vivid
{
    public static class Words
    {
        /// <summary>One line without control characters, at most 80 long.</summary>
        public static string Line(string s) { s = Regex.Replace(s ?? "", @"[\p{C}\s]+", " ").Trim(); return s.Length > 80 ? s.Substring(0, 80) : s; }
    }

    /// <summary>Rust's monthly forced wipe: the first Thursday of the month, at 7 PM in the UK, where Facepunch is.</summary>
    public static class ForcedWipe
    {
        public static DateTime ForMonth(int year, int month)
        {
            var d = new DateTime(year, month, 1);
            while (d.DayOfWeek != DayOfWeek.Thursday) d = d.AddDays(1);
            return DateTime.SpecifyKind(d.AddHours(UkSummer(d) ? 18 : 19), DateTimeKind.Utc);
        }

        /// <summary>UK clocks: forward on the last Sunday of March, back on the last Sunday of October.</summary>
        static bool UkSummer(DateTime day)
        {
            DateTime LastSunday(int m) { var d = new DateTime(day.Year, m, 31); while (d.DayOfWeek != DayOfWeek.Sunday) d = d.AddDays(-1); return d; }
            return day >= LastSunday(3) && day < LastSunday(10);
        }

        public static DateTime Next(DateTime utc)
        {
            var w = ForMonth(utc.Year, utc.Month);
            if (utc < w) return w;
            var n = utc.AddMonths(1);
            return ForMonth(n.Year, n.Month);
        }

        /// <summary>"16 days", "5 h 12 min".</summary>
        public static string Until(TimeSpan t) => t.TotalDays >= 2 ? (int)t.TotalDays + " days" : t.TotalHours >= 1 ? (int)t.TotalHours + " h " + t.Minutes + " min" : Math.Max(0, (int)Math.Ceiling(t.TotalMinutes)) + " min";
        public static string Ago(TimeSpan t) => t.TotalDays >= 2 ? (int)t.TotalDays + " days ago" : t.TotalHours >= 2 ? (int)t.TotalHours + " hours ago" : t.TotalMinutes >= 2 ? (int)t.TotalMinutes + " min ago" : "just now";
    }
}
