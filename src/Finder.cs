using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace Vivid
{
    /// <summary>Finds pages, settings, filters, games and actions by what you type.</summary>
    public static class Finder
    {
        public sealed class Hit
        {
            public string Name = "", Where = "", Words = "", Kind = "Setting"; public Icons.Drawer Icon; public Action Go; public PageId Page; public int Tab; public string Group = "", Row = ""; public double Lift;
            internal string[] name, words, where;
        }

        /// <summary>Lower case, without accents or signs: "Wi-Fi" and "wifi" are the same.</summary>
        public static string Plain(string s)
        {
            var b = new StringBuilder(); foreach (char c in (s ?? "").Replace("'", "").Replace("’", "").Replace("-", "").Normalize(NormalizationForm.FormD)) if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) b.Append(char.IsLetterOrDigit(c) || c == '%' || c == ':' ? char.ToLowerInvariant(c) : ' '); return b.ToString().Normalize(NormalizationForm.FormC);
        }
        static string[] Split(string s) => Plain(s).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);

        static Hit H(string name, string where, string words, string kind, Icons.Drawer icon, double lift = 0) => new Hit { Name = name, Where = where, Words = words, Kind = kind, Icon = icon, Lift = lift, name = Split(name), words = Split(words), where = Split(where) };

        /// <summary>The part that's the same for everyone.</summary>
        public static List<Hit> Fixed()
        {
            var l = new List<Hit>();
            foreach (var line in Lines(SearchIndex.Pages)) { var p = line.Split('|'); if (!Enum.TryParse(p[0], out PageId id)) continue; var it = SideBar.All.First(i => i.Id == id); var h = H(it.Name, it.Group, p[1], "Page", it.Icon, 12); h.Page = id; l.Add(h); }
            foreach (var line in Lines(SearchIndex.Rows)) { var p = line.Split('|'); if (p.Length != 5 || !Enum.TryParse(p[0], out PageId id)) continue; var it = SideBar.All.First(i => i.Id == id); int cut = p[3].IndexOf('>'); string shown = cut < 0 ? p[3] : p[3].Substring(0, cut); var h = H(shown, it.Name + (p[2].Length > 0 ? "  ·  " + p[2] : ""), p[4], "Setting", it.Icon); h.Row = cut < 0 ? shown : p[3].Substring(cut + 1); h.words = h.words.Concat(Split(h.Row)).ToArray(); h.Page = id; h.Group = p[2]; int.TryParse(p[1], out h.Tab); l.Add(h); }
            foreach (var t in Booster.Tweaks) { var h = H(t.Title, "Boost", "windows tweak optimize " + t.Desc, "Setting", Icons.Gauge); h.Row = t.Title; h.Page = PageId.Boost; l.Add(h); }
            foreach (var t in GearTweaks.All) { var h = H(t.Title, "Gear", "windows tweak optimize " + t.Desc, "Setting", Icons.Mouse); h.Row = t.Title; h.Page = PageId.Gear; l.Add(h); }
            { var h = H("Copy a look", "Filters", "match colors picture image movie filter from photo screenshot", "Action", Icons.Camera); h.Go = () => { Ui.Form.ShowPage(PageId.Filters); Ui.Form.OpenDialog(new CopyLookDialog()); }; l.Add(h); }
            { var h = H("Mic check", "Sound", "microphone test hear myself voice record quiet loud noise friends", "Action", Icons.Mic); h.Go = () => { Ui.Form.ShowPage(PageId.Sound); Ui.Form.OpenDialog(new MicDialog()); }; l.Add(h); }
            { var h = H("What should I play?", "Picks a game for you", "random choose pick bored suggestion backlog library roulette", "Action", Icons.Dice); h.Go = () => LibraryPage.Suggest(); l.Add(h); }
            { var h = H("What's on and what's off", "Every switch in one list", "all switches overview status disabled enabled off not working why toggle features doesnt work", "Action", Icons.Power); h.Go = () => Ui.Form.OpenDialog(new SwitchesDialog()); l.Add(h); }
            { var h = H("What you changed", "Undo, also from last week", "undo history revert restore changes ctrl z", "Action", Icons.Reset); h.Go = () => Ui.Form.OpenDialog(new ChangesDialog()); l.Add(h); }
            return l;
        }
        static IEnumerable<string> Lines(string s) => s.Split('\n').Select(x => x.Trim()).Where(x => x.Length > 0);

        /// <summary>Your own things: filters, games and what a key could do.</summary>
        public static List<Hit> Yours(AppController c)
        {
            var l = new List<Hit>();
            foreach (var p in c.AllProfiles().Where(p => p.Id != Presets.CustomId)) { var x = p; var h = H(p.Name, "Filter  ·  put it on", "filter use apply color", "Filter", Icons.Sliders, 4); h.Go = () => c.Select(x, fromHotkey: true); l.Add(h); }
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var g in c.Settings.Games) { var n = g; seen.Add(n); var h = H(GameWatch.Pretty(n), "Game  ·  its setup", "game setup " + n, "Game", Icons.Pad, 6); h.Go = () => { GamesPage.Open(n); Ui.Form.ShowPage(PageId.Games); }; l.Add(h); }
            foreach (var g in Library.WithYours(Library.Everything ?? new List<FoundGame>(), c.Settings).Where(g => g.Store != Library.Yours || System.IO.File.Exists(g.Path))) { var x = g; var h = H("Play " + g.Name, "Game  ·  starts it", "launch start open " + g.Store, "Game", Icons.Play, g.Program.Length > 0 && seen.Contains(g.Program) ? 1 : 3); h.Go = () => LibraryPage.Start(x); l.Add(h); }
            foreach (var r in c.Settings.Routines.List) { var x = r; var h = H("Start " + r.Name, "Routine  ·  " + r.Sum(), "routine launch open begin", "Action", Icons.Play, 6); h.Go = () => c.Routines.Run(x); l.Add(h); }
            foreach (var a in KeyActions.All.Where(a => a.Target == BindTarget.None && a.Id != "menu")) { var x = a; var h = H(a.Name, "Do it now  ·  " + a.Group, a.Group + " " + (a.Hint ?? ""), "Action", a.Icon, -4); h.Go = () => x.Do(c, new KeyBind { Action = x.Id }); l.Add(h); }
            return l;
        }

        /// <summary>The best ones first. Every word you typed has to fit somewhere.</summary>
        public static List<Hit> Search(IEnumerable<Hit> all, string text, int most = 9)
        {
            var q = Split(text); if (q.Length == 0) return new List<Hit>(); var list = all.ToList(); string whole = string.Join(" ", q);
            var r = list.Select(h => (h, s: Score(h, q, whole, false))).Where(x => x.s > 0).ToList();
            // "bass not working": what it's about, and the two places that say why
            var about = q.Where(w => !Woes.Contains(w)).ToArray(); if (r.Count == 0 && about.Length > 0 && about.Length < q.Length) { var found = Search(list, string.Join(" ", about), most - 2); if (found.Count > 0) return found.Concat(list.Where(h => h.words.Contains("doesnt") || h.words.Contains("diagnose"))).Distinct().ToList(); }
            if (r.Count == 0 && q.Any(w => w.Length > 3)) r = list.Select(h => (h, s: Score(h, q, whole, true))).Where(x => x.s > 0).ToList(); // nothing: maybe a typo
            return r.OrderByDescending(x => x.s).ThenBy(x => x.h.Name.Length).Select(x => x.h).GroupBy(h => h.Name + "|" + h.Where).Select(g => g.First()).Take(most).ToList();
        }
        static readonly HashSet<string> Woes = new HashSet<string> { "not", "no", "working", "works", "work", "doesnt", "doesn", "dont", "didnt", "broken", "wont", "cant", "isnt", "bug", "bugged", "buggy", "problem", "issue", "error", "why", "fix", "help", "is", "the", "my", "t", "does", "do" };
        static double Score(Hit h, string[] q, string whole, bool loose)
        {
            double sum = 0; foreach (var w in q) { double s = Math.Max(Best(h.name, w, loose) * 1.0, Math.Max(Best(h.words, w, loose) * .55, Best(h.where, w, loose) * .35)); if (s <= 0) return 0; sum += s; }
            string n = string.Join(" ", h.name); if (n == whole) sum += 60; else if (n.StartsWith(whole, StringComparison.Ordinal)) sum += 30; return sum / q.Length + h.Lift - Math.Min(8, h.name.Length);
        }
        static double Best(string[] words, string w, bool loose)
        {
            double b = 0; for (int i = 0; i < words.Length; i++) { string x = words[i]; double s = x == w ? 100 : x.StartsWith(w, StringComparison.Ordinal) ? 72 + 20.0 * w.Length / x.Length : w.Length > 2 && x.Contains(w) ? 40 : loose && w.Length > 3 && Near(x, w) ? 45 : 0; b = Math.Max(b, s - Math.Min(3, i)); } return b;
        }
        /// <summary>One letter wrong, missing, too many or swapped, also at the start of a longer word.</summary>
        public static bool Near(string x, string w)
        {
            bool One(string a, string b)
            {
                if (Math.Abs(a.Length - b.Length) > 1) return false; int i = 0; while (i < a.Length && i < b.Length && a[i] == b[i]) i++; string p = a.Substring(i), r = b.Substring(i);
                return p.Length == r.Length ? p.Length == 0 || p.Substring(1) == r.Substring(1) || p.Length > 1 && p[0] == r[1] && p[1] == r[0] && p.Substring(2) == r.Substring(2) : p.Length > r.Length ? p.Substring(1) == r : r.Substring(1) == p;
            }
            if (One(x, w)) return true; for (int n = w.Length - 1; n <= w.Length + 1; n++) if (n > 0 && n < x.Length && One(x.Substring(0, n), w)) return true; return false;
        }

        // ---------------- going there ----------------

        static string spot = "", spotGroup = ""; static PageId spotPage; static DateTime since; static bool moved; static Timer beat;
        const double Glow = 2.6;
        /// <summary>0 when this row isn't the one that was looked for, otherwise how bright its frame is.</summary>
        public static float Shine(Row r)
        {
            if (spot.Length == 0 || r.Name != spot || Ui.Form == null || Ui.Form.Current != spotPage || spotGroup.Length > 0 && r.Parent is Section s && s.Caption != spotGroup && Find(Ui.Form.CurrentPage, true) != null) return 0;
            double t = (DateTime.UtcNow - since).TotalSeconds; return t > Glow ? 0 : (float)Math.Min(1, Math.Min(t / .15, (Glow - t) / .8));
        }
        static Row Find(Widget w, bool strict)
        {
            foreach (var c in w.Children) { if (!c.Visible) continue; if (c is Row r && r.Name == spot && (!strict || !(r.Parent is Section s) || s.Caption == spotGroup)) return r; var f = Find(c, strict); if (f != null) return f; } return null;
        }

        public static void Open(Hit h)
        {
            if (h.Go != null) { h.Go(); return; } if (h.Page == PageId.Settings && h.Kind != "Page") SettingsPage.OpenOn(h.Tab); Ui.Form.ShowPage(h.Page, stay: true); if (h.Kind == "Page") return;
            spot = h.Row; spotGroup = h.Group; spotPage = h.Page; since = DateTime.UtcNow; moved = false; if (beat == null) { beat = new Timer { Interval = 40 }; beat.Tick += (s, e) => Beat(); } beat.Start(); Beat();
        }
        /// <summary>Whether the row it went to is on the page (for checking the list).</summary>
        public static bool There => Find(Ui.Form.CurrentPage, false) != null;
        static void Beat()
        {
            double t = (DateTime.UtcNow - since).TotalSeconds; if (t > Glow || Ui.Form == null || Ui.Form.IsDisposed || Ui.Form.Current != spotPage) { beat.Stop(); spot = ""; Ui.Invalidate(); return; }
            // some pages are filled a moment later, so it looks again until it's in view
            if (!moved || t < 1) { var r = Find(Ui.Form.CurrentPage, true) ?? Find(Ui.Form.CurrentPage, false); if (r != null) for (var p = r.Parent; p != null; p = p.Parent) if (p is ScrollPanel sp) { if (r.Bounds.Y < sp.Bounds.Y || r.Bounds.Bottom > sp.Bounds.Bottom) sp.Reveal(r.Bounds); moved = true; break; } }
            Ui.Invalidate();
        }
    }

    /// <summary>The search field in the top bar and the list under it.</summary>
    public sealed class FinderBar : Widget
    {
        List<Finder.Hit> fixedOnes, all, hits = new List<Finder.Hit>(); int at; string text = ""; public bool Showing { get; private set; } readonly Drop drop;
        public FinderBar() { drop = new Drop(this); }
        public Widget List => Showing ? drop : null; const float RowH = 46;
        static readonly string[] Ideas = { "bass", "stretched", "screenshot", "black bars", "sensitivity", "notifications" };
        public override bool Interactive => true; public override Cursor Cursor => Cursors.IBeam; public override string Tooltip => Showing ? null : "Ctrl+K";
        RectangleF Field => new RectangleF(Bounds.X + 26 * S, Bounds.Y, Bounds.Width - 30 * S, Bounds.Height);
        public override void Click() { if (!Showing) Begin(); }

        public void Begin()
        {
            if (fixedOnes == null) fixedOnes = Finder.Fixed(); all = fixedOnes.Where(h => SideBar.Shown(h.Page)).Concat(Finder.Yours(Ui.Form.Ctl)).ToList(); text = ""; at = 0; hits.Clear(); Showing = true; if (Library.Everything == null) Library.Look(() => { if (!Showing) return; all = fixedOnes.Where(h => SideBar.Shown(h.Page)).Concat(Finder.Yours(Ui.Form.Ctl)).ToList(); if (text.Length > 0) { hits = Finder.Search(all, text); drop.Place(); Ui.Invalidate(); } }); drop.Place();
            Ui.Form.BeginTextEdit(Field, "", t => End(), changed: t => { text = t; at = 0; hits = Finder.Search(all, t); drop.Place(); Ui.Invalidate(); });
        }
        public void End() { if (!Showing) return; Showing = false; all = null; Ui.Invalidate(); }
        public void Demo(string t) { if (fixedOnes == null) fixedOnes = Finder.Fixed(); text = t; all = fixedOnes.Concat(Finder.Yours(Ui.Form.Ctl)).ToList(); hits = Finder.Search(all, t); at = 0; Showing = t.Length > 0; drop.Place(); }
        void Take(int i) { if (i < 0 || i >= hits.Count) return; var h = hits[i]; End(); Ui.Form.EndTextEdit(false); Finder.Open(h); }

        /// <summary>True when the key was for the list.</summary>
        public bool Key(Keys k)
        {
            if (!Showing) return false; if (k == Keys.Down || k == Keys.Up) { if (hits.Count > 0) at = (at + (k == Keys.Down ? 1 : hits.Count - 1)) % hits.Count; Ui.Invalidate(); return true; }
            if (k == Keys.Enter) { if (hits.Count > 0) Take(at); return true; } if (k == Keys.Escape) { End(); Ui.Form.EndTextEdit(false); return true; } return false;
        }

        protected override void PaintSelf(Graphics g)
        {
            var r = Bounds; Theme.FillRound(g, r, 11 * S, Showing ? Theme.Surface2 : Theme.Surface); if (Showing) using (var b = Theme.AccentBrush(r, 230)) Theme.StrokeRound(g, r, 11 * S, b, Math.Max(1, 1.2f * S)); else Theme.StrokeRound(g, r, 11 * S, Theme.White((int)(26 + 26 * HoverT)), Math.Max(1, S));
            Icons.Search(g, new RectangleF(r.X + 12 * S, r.Y + (r.Height - 16 * S) / 2, 16 * S, 16 * S), Showing ? Theme.Accent : Theme.TextMuted); if (Ui.Form.IsEditing(Field)) return;
            Theme.Txt(g, Showing ? text : r.Width > 190 * S ? "Search settings, games, filters…" : "Search", Theme.F(13.5f), Showing ? Theme.Text : Theme.TextDim, new RectangleF(r.X + 37 * S, r.Y, r.Width - (r.Width > 250 * S ? 90 : 42) * S, r.Height));
            if (!Showing && r.Width > 250 * S) { var k = new RectangleF(r.Right - 52 * S, r.Y + (r.Height - 22 * S) / 2, 42 * S, 22 * S); Theme.StrokeRound(g, k, 6 * S, Theme.White(34), Math.Max(1, S)); Theme.Txt(g, "Ctrl K", Theme.F(11), Theme.TextDim, k, Theme.H.Center); }
        }

        sealed class Drop : Widget
        {
            readonly FinderBar f; public Drop(FinderBar b) { f = b; } public override bool Interactive => true; public override Cursor Cursor => f.hits.Count > 0 || f.text.Trim().Length == 0 ? Cursors.Hand : Cursors.Default;
            public void Place() { float w = Math.Max(f.Bounds.Width, 440 * S), h = (f.hits.Count == 0 ? 92 : f.hits.Count * RowH + 16) * S; Bounds = new RectangleF(Math.Max(8 * S, Math.Min(f.Bounds.X, Ui.Form.ClientSize.Width - w - 8 * S)), f.Bounds.Bottom + 8 * S, w, h); }
            int RowAt(PointF p) { int i = (int)Math.Floor((p.Y - Bounds.Y - 8 * S) / (RowH * S)); return i >= 0 && i < f.hits.Count ? i : -1; }
            RectangleF Chip(int i) { float w = (Bounds.Width - 32 * S - 5 * 6 * S) / 6; return new RectangleF(Bounds.X + 16 * S + i * (w + 6 * S), Bounds.Y + 44 * S, w, 30 * S); }
            public override void MouseHover(PointF p) { int i = RowAt(p); if (i >= 0 && i != f.at) { f.at = i; Ui.Invalidate(); } }
            // on the way down: letting go of the text field already closes the list
            public override void MouseDown(PointF p, MouseButtons b) { if (b != MouseButtons.Left) return; if (f.hits.Count > 0) { f.Take(RowAt(p)); return; } if (f.text.Trim().Length == 0) for (int i = 0; i < Ideas.Length; i++) if (Chip(i).Contains(p)) { f.Begin(); Ui.Form.SetEditText(Ideas[i]); return; } }
            protected override void PaintSelf(Graphics g)
            {
                var r = Bounds; Theme.Glow(g, r, 16 * S, Theme.Black(255), 16 * S, 110); Theme.Card(g, r, 16, Theme.Solid, Theme.WithAlpha(Theme.Accent, 110));
                if (f.hits.Count == 0)
                {
                    bool none = f.text.Trim().Length > 0; Theme.Txt(g, none ? "Nothing found for \"" + f.text.Trim() + "\"" : "Type what you want to change, or try", Theme.F(13.5f), Theme.TextMuted, new RectangleF(r.X + 18 * S, r.Y + 14 * S, r.Width - 36 * S, 22 * S)); if (none) { Theme.Txt(g, "Try another word, for example what it does.", Theme.F(12.5f), Theme.TextDim, new RectangleF(r.X + 18 * S, r.Y + 44 * S, r.Width - 36 * S, 20 * S)); return; }
                    for (int i = 0; i < Ideas.Length; i++) { var c = Chip(i); Theme.FillRound(g, c, 15 * S, Theme.White(16)); Theme.Txt(g, Ideas[i], Theme.F(11.5f), Theme.Text, c, Theme.H.Center); } return;
                }
                for (int i = 0; i < f.hits.Count; i++)
                {
                    var h = f.hits[i]; var q = new RectangleF(r.X + 8 * S, r.Y + 8 * S + i * RowH * S, r.Width - 16 * S, RowH * S); bool on = i == f.at; if (on) { Theme.FillRound(g, RectangleF.Inflate(q, 0, -1 * S), 10 * S, Theme.WithAlpha(Theme.Accent, 38)); }
                    var ic = new RectangleF(q.X + 12 * S, q.Y + (q.Height - 18 * S) / 2, 18 * S, 18 * S); h.Icon?.Invoke(g, ic, on ? Theme.AccentLight : Theme.TextMuted); float tag = Theme.Measure(h.Kind, Theme.F(11)).Width + 16 * S; Theme.Txt(g, h.Name, Theme.F(14, semibold: true), Theme.Text, new RectangleF(q.X + 44 * S, q.Y + 5 * S, q.Width - 60 * S - tag, 20 * S)); Theme.Txt(g, h.Where, Theme.F(12), Theme.TextMuted, new RectangleF(q.X + 44 * S, q.Y + 24 * S, q.Width - 60 * S - tag, 17 * S));
                    var c = h.Kind == "Action" ? Theme.Amber : h.Kind == "Filter" ? Theme.Green : h.Kind == "Game" ? Theme.Blue : Theme.TextDim; Theme.Txt(g, h.Kind, Theme.F(11), c, new RectangleF(q.Right - tag - 4 * S, q.Y, tag, q.Height), Theme.H.Right);
                }
            }
        }
    }
}
