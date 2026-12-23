using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace Vivid
{
    /// <summary>
    /// A whole setup in one code: filters, crosshairs, a game's setup, the stats overlay and the app's look, or any
    /// mix of them. It's only ever settings: nothing in a pack can run or change files.
    /// </summary>
    public sealed class Pack
    {
        public sealed class Cross { public string Name { get; set; } = ""; public string Data { get; set; } = ""; }

        public string Name { get; set; } = "";
        public List<Profile> Filters { get; set; } = new List<Profile>();
        public List<Cross> Crosshairs { get; set; } = new List<Cross>();
        /// <summary>For one game. Its filter and crosshair are "#0" for the first one in this pack, or a built-in's id.</summary>
        public GameSetup Game { get; set; }
        public StatsSettings Stats { get; set; }
        public LookSettings Look { get; set; }

        [ScriptIgnore] public bool Empty => Filters.Count == 0 && Crosshairs.Count == 0 && Game == null && Stats == null && Look == null;

        public const string Prefix = "BATWARE1:";
        const int MaxSize = 4 << 20;

        public string Json() { if (Look != null) { Look = Look.Clone(); NoFiles(Look); } return Write(); }
        string Write() => new JavaScriptSerializer { MaxJsonLength = MaxSize }.Serialize(this);

        public string Code()
        {
            if (Look != null) { Look = Look.Clone(); NoFiles(Look); }
            var raw = Encoding.UTF8.GetBytes(Write());
            using (var m = new MemoryStream())
            {
                using (var z = new DeflateStream(m, CompressionLevel.Optimal, true)) z.Write(raw, 0, raw.Length);
                return Prefix + Convert.ToBase64String(m.ToArray()).TrimEnd('=').Replace('+', '-').Replace('/', '_');
            }
        }

        /// <summary>Reads a code or a saved pack file. Null when it isn't one.</summary>
        public static Pack Read(string text)
        {
            try
            {
                text = (text ?? "").Trim().Trim('`').Trim(); // Discord code marks
                var m = Regex.Match(text, @"(?:BATWARE1|FJORD1):\s*([A-Za-z0-9_\-\s]+)", RegexOptions.IgnoreCase);
                string json = text;
                if (m.Success)
                {
                    string b = Regex.Replace(m.Groups[1].Value, @"\s", "").Replace('-', '+').Replace('_', '/');
                    if (b.Length > MaxSize) return null;
                    b += new string('=', (4 - b.Length % 4) % 4);
                    using (var z = new DeflateStream(new MemoryStream(Convert.FromBase64String(b)), CompressionMode.Decompress))
                    using (var o = new MemoryStream())
                    {
                        var buf = new byte[8192]; int n;
                        while ((n = z.Read(buf, 0, buf.Length)) > 0) { o.Write(buf, 0, n); if (o.Length > MaxSize) return null; }
                        json = Encoding.UTF8.GetString(o.ToArray());
                    }
                }
                else if (!text.StartsWith("{", StringComparison.Ordinal) || !text.Contains("\"Crosshairs\"")) return null;
                var p = new JavaScriptSerializer { MaxJsonLength = MaxSize }.Deserialize<Pack>(json);
                if (p == null) return null;
                p.Sanitize();
                return p.Empty ? null : p;
            }
            catch { return null; }
        }

        void Sanitize()
        {
            Name = Clean(Name);
            Filters = (Filters ?? new List<Profile>()).Where(f => f != null && f.Values != null).Take(50).ToList();
            foreach (var f in Filters) { f.Id = Guid.NewGuid().ToString("N"); f.Name = Clean(f.Name); if (f.Name.Length == 0) f.Name = "Imported"; f.BuiltIn = false; f.Values.Sanitize(); }
            Crosshairs = (Crosshairs ?? new List<Cross>()).Where(c => c != null && !string.IsNullOrEmpty(c.Data)).Take(100).ToList();
            foreach (var c in Crosshairs) { c.Name = Sight.CleanName(c.Name); c.Data = Sight.Unpack(c.Data).Pack(); } // re-written from what could be read
            if (Game != null) { Game.Sanitize(); Game.Path = Game.Launch = ""; if (Game.Program.Length == 0) Game = null; }
            if (Stats != null) { Stats.Sanitize(); Stats.PingTo = ""; }
            if (Look != null) { Look.Sanitize(); NoFiles(Look); }
        }
        /// <summary>A file on one PC means nothing on another, and its folder is nobody's business.</summary>
        static void NoFiles(LookSettings l)
        {
            l.Picture = ""; l.MyBackdrops.RemoveAll(m => m.Look.Kind == "media");
            foreach (var b in l.MyBackdrops.Select(m => m.Look).Concat(new[] { l.Backdrop })) { b.File = ""; b.Sanitize(); }
        }
        static string Clean(string s) { s = Regex.Replace(s ?? "", @"[\p{C}\s]+", " ").Trim(); return s.Length > 40 ? s.Substring(0, 40) : s; }

        /// <summary>"2 filters, 1 crosshair, a setup for Rust"</summary>
        public string Contents()
        {
            var l = new List<string>();
            if (Filters.Count > 0) l.Add(Filters.Count == 1 ? "the filter \"" + Filters[0].Name + "\"" : Filters.Count + " filters");
            if (Crosshairs.Count > 0) l.Add(Crosshairs.Count == 1 ? "a crosshair" : Crosshairs.Count + " crosshairs");
            if (Game != null) l.Add("a game setup for " + GameWatch.Pretty(Game.Program));
            if (Stats != null) l.Add("a stats overlay");
            if (Look != null) l.Add("an app theme");
            return l.Count < 2 ? string.Join("", l) : string.Join(", ", l.Take(l.Count - 1)) + " and " + l.Last();
        }

        // ---------------- making and using one ----------------

        /// <summary>The setup for one game with everything it uses, so it works on someone else's PC.</summary>
        public static Pack ForGame(AppController c, GameSetup g)
        {
            var p = new Pack { Name = GameWatch.Pretty(g.Program), Game = g.Clone() };
            p.Game.Path = p.Game.Launch = "";
            var f = c.Find(g.Filter);
            if (f != null && (!f.BuiltIn || f.Id == Presets.CustomId)) { p.Filters.Add(Copy(c, f)); p.Game.Filter = "#0"; }
            var s = c.Cross.Find(g.Crosshair);
            if (s != null) { p.Crosshairs.Add(new Cross { Name = s.Name, Data = s.Data }); p.Game.Crosshair = "#0"; }
            return p;
        }

        public static Profile Copy(AppController c, Profile f) => new Profile { Name = f.Id == Presets.CustomId ? "My filter" : f.Name, Values = c.ValuesOf(f).Clone() };

        /// <summary>Adds what's in the pack. Your own things are never replaced, except the parts you said yes to.</summary>
        public void Use(AppController c, bool look = true, bool stats = true, bool game = true)
        {
            var filters = Filters.Select(f => { var n = new Profile { Name = f.Name, Values = f.Values.Clone() }; c.Import(new List<Profile> { n }); return n.Id; }).ToList();
            var sights = Crosshairs.Select(x =>
            {
                var have = c.Settings.Crosshair.Library.FirstOrDefault(l => l.Data == x.Data);
                return (have ?? c.Cross.AddMade(Sight.Unpack(x.Data), x.Name)).Id;
            }).ToList();
            if (Game != null && game)
            {
                var g = Game.Clone();
                string At(string v, List<string> l) => v.StartsWith("#", StringComparison.Ordinal) ? (int.TryParse(v.Substring(1), out int i) && i >= 0 && i < l.Count ? l[i] : "") : v;
                g.Filter = At(g.Filter, filters); g.Crosshair = At(g.Crosshair, sights);
                c.UseSetup(g);
            }
            if (Stats != null && stats)
            {
                var o = c.Settings.Stats; var n = Stats;
                o.Show = n.Show; o.Corner = n.Corner; o.Style = n.Style; o.Graph = n.Graph; o.Names = n.Names; o.Tint = n.Tint; o.GapX = n.GapX; o.GapY = n.GapY; o.Size = n.Size; o.Back = n.Back; o.Colors = n.Colors;
                c.StatsEdited();
            }
            if (Look != null && look) { var n = Look.Clone(); var was = c.Settings.Look; foreach (var m in was.MyBackdrops) if (!n.MyBackdrops.Any(x => x.Look.SameAs(m.Look))) n.MyBackdrops.Add(m); n.Use = was.Use; n.UseGpu = was.UseGpu; n.BackFps = was.BackFps; n.BackAway = was.BackAway; n.Hidden = was.Hidden; n.StartPage = was.StartPage; n.Size = was.Size; n.Sanitize(); c.Settings.Look = n; }
            c.SaveSoon();
        }
    }
}
