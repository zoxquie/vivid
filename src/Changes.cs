using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Vivid
{
    /// <summary>Which version of the game, the graphics driver and Windows is on this PC. Read from Steam's own list, the date of the game's file and the registry; a game's files are never opened.</summary>
    public static class PcVersions
    {
        /// <summary>"32.0.15.6614" is what everyone calls NVIDIA 566.14. Others keep their own number.</summary>
        public static string Driver(string card, string version)
        {
            card = card ?? ""; version = (version ?? "").Trim(); if (version.Length == 0) return ""; string brand = card.IndexOf("NVIDIA", StringComparison.OrdinalIgnoreCase) >= 0 ? "NVIDIA" : card.IndexOf("AMD", StringComparison.OrdinalIgnoreCase) >= 0 || card.IndexOf("Radeon", StringComparison.OrdinalIgnoreCase) >= 0 ? "AMD" : card.IndexOf("Intel", StringComparison.OrdinalIgnoreCase) >= 0 ? "Intel" : "";
            if (brand == "NVIDIA") { string d = version.Replace(".", ""); if (d.Length >= 5) { d = d.Substring(d.Length - 5); version = d.Substring(0, 3) + "." + d.Substring(3); } } return (brand + " " + version).Trim();
        }
        public static string DriverNow()
        {
            if (!Native.IsWindows) return ""; string found = "";
            using (var c = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}"))
                foreach (var n in c?.GetSubKeyNames() ?? new string[0]) { if (!Regex.IsMatch(n, @"^\d{4}$")) continue; try { using (var k = c.OpenSubKey(n)) { string id = k?.GetValue("MatchingDeviceId") as string ?? "", name = k?.GetValue("DriverDesc") as string ?? ""; if (!id.StartsWith("PCI\\", StringComparison.OrdinalIgnoreCase)) continue; string v = Driver(name, k.GetValue("DriverVersion") as string); if (v.Length == 0) continue; if (v.StartsWith("NVIDIA") || v.StartsWith("AMD")) return v; if (found.Length == 0) found = v; } } catch { } } // a card of its own counts before the one in the processor
            return found;
        }
        public static string WindowsNow() { if (!Native.IsWindows) return ""; using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion")) { string b = k?.GetValue("CurrentBuildNumber") as string ?? ""; return b.Length == 0 ? "" : b + "." + (k.GetValue("UBR") as int? ?? 0); } }

        /// <summary>Steam's number for the version that's installed, or the date of the game's program file.</summary>
        public static string GameNow(string exe)
        {
            if (string.IsNullOrEmpty(exe)) return "";
            try
            {
                var m = Regex.Match(exe.Replace('/', '\\'), @"^(.*\\steamapps)\\common\\([^\\]+)\\", RegexOptions.IgnoreCase); if (m.Success) { string dir = m.Groups[1].Value; if (Path.DirectorySeparatorChar == '/') dir = dir.Replace('\\', '/'); foreach (var f in Directory.GetFiles(dir, "appmanifest_*.acf")) { string b = BuildIn(File.ReadAllText(f), m.Groups[2].Value); if (b.Length > 0) return b; } }
                return File.Exists(exe) ? File.GetLastWriteTimeUtc(exe).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : "";
            }
            catch { return ""; }
        }
        public static string BuildIn(string manifest, string folder)
        {
            string V(string k) { var m = Regex.Match(manifest ?? "", "\"" + k + "\"\\s+\"([^\"]*)\"", RegexOptions.IgnoreCase); return m.Success ? m.Groups[1].Value.Replace(@"\\", @"\") : ""; } return string.Equals(V("installdir"), folder, StringComparison.OrdinalIgnoreCase) ? V("buildid") : "";
        }
    }

    public enum ChangeKind { Game, Driver, Windows, Resolution }

    /// <summary>Something that was updated between two sessions, and how the game ran before and after.</summary>
    public sealed class Change
    {
        public List<(ChangeKind kind, string from, string to)> What = new List<(ChangeKind, string, string)>(); public DateTime When; public string Game = "";
        public double Before, After, LowBefore, LowAfter; public int Sessions, SessionsBefore;
        /// <summary>Enough on both sides to say something.</summary>
        public bool Sure => Sessions >= 2 && SessionsBefore >= 2 && Before > 0 && After > 0;
        public double Percent => Before > 0 && After > 0 ? (After / Before - 1) * 100 : 0;
        /// <summary>Less than this is how much FPS differs anyway, from one evening to the next.</summary>
        public const double Noise = 6;
        public bool Worse => Sure && Percent <= -Noise; public bool Better => Sure && Percent >= Noise;
        public bool Has(ChangeKind k) => What.Any(w => w.kind == k);

        static string One((ChangeKind kind, string from, string to) w) => w.kind == ChangeKind.Game ? "Game update" : w.kind == ChangeKind.Driver ? "Graphics driver " + w.to : w.kind == ChangeKind.Windows ? "Windows update" : "Resolution " + w.to;
        public string Title { get { var l = What.Select(One).ToList(); string t = string.Join(" and ", l.Select((x, i) => i == 0 ? x : x.StartsWith("Windows") ? x : char.ToLowerInvariant(x[0]) + x.Substring(1))); return t; } }
        public string Words
        {
            get
            {
                string day = When.ToString("MMM d", CultureInfo.InvariantCulture) + ". "; if (Before <= 0) return day + "No FPS noted before it to compare with."; if (After <= 0) return day + "No FPS noted since."; string nums = Math.Round(Before) + " to " + Math.Round(After) + " FPS";
                if (!Sure) return day + "So far " + nums + ". Play a little more to be sure."; string p = Math.Abs(Math.Round(Percent)) + "%";
                return day + (Worse ? "FPS dropped " + p + " after it, from " + nums + "." : Better ? "FPS went up " + p + " after it, from " + nums + "." : "No real difference: " + nums + ".") + (What.Count > 1 && (Worse || Better) ? " They came together, so it could be either." : "");
            }
        }

        /// <summary>Every update seen in one game's sessions, newest first.</summary>
        public static List<Change> Find(IEnumerable<Session> all, string game)
        {
            var s = all.Where(x => string.Equals(x.Game, game, StringComparison.OrdinalIgnoreCase)).OrderBy(x => x.Start).ToList(); var l = new List<(int at, Change c)>(); var last = new Dictionary<ChangeKind, string>();
            for (int i = 0; i < s.Count; i++)
            {
                Change c = null; foreach (var (k, v) in new[] { (ChangeKind.Game, s[i].Build), (ChangeKind.Driver, s[i].Driver), (ChangeKind.Windows, s[i].Windows), (ChangeKind.Resolution, s[i].W > 0 ? s[i].W + " × " + s[i].H : "") })
                {
                    if (string.IsNullOrEmpty(v)) continue; if (last.TryGetValue(k, out var was) && was != v) { if (c == null) c = new Change { When = s[i].When, Game = game }; c.What.Add((k, was, v)); } last[k] = v;
                }
                if (c != null) l.Add((i, c));
            }
            for (int n = 0; n < l.Count; n++)
            {
                var (at, c) = l[n]; int from = n > 0 ? l[n - 1].at : 0, to = n + 1 < l.Count ? l[n + 1].at : s.Count; bool Good(Session x) => x.HasFps && x.Seconds >= 300; var before = s.Skip(from).Take(at - from).Where(Good).Reverse().Take(6).ToList(); var after = s.Skip(at).Take(to - at).Where(Good).Take(6).ToList();
                double Avg(List<Session> x, Func<Session, double> f) { double w = x.Sum(y => (double)y.Seconds); return w > 0 ? x.Sum(y => f(y) * y.Seconds) / w : 0; } c.Before = Avg(before, x => x.Fps); c.After = Avg(after, x => x.Fps); c.LowBefore = Avg(before, x => x.Low); c.LowAfter = Avg(after, x => x.Low); c.SessionsBefore = before.Count; c.Sessions = after.Count;
            }
            l.RemoveAll(x => x.c.What.All(w => w.kind == ChangeKind.Resolution)); return l.Select(x => x.c).Reverse().ToList(); // you know about that one yourself; it only keeps the others honest
        }

        /// <summary>For the message after a game: an update that has just turned out to cost FPS, or null.</summary>
        public static Change JustSeen(IEnumerable<Session> all, Session done) { if (done == null || !done.HasFps || done.Seconds < 300) return null; var c = Find(all, done.Game).FirstOrDefault(); return c != null && c.Worse && c.Sessions == 2 ? c : null; }
        public string Short => Title + ": " + Math.Abs(Math.Round(Percent)) + "% less FPS since";
    }
}
