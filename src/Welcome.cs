using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;

namespace Vivid
{
    /// <summary>
    /// A short setup for new people. It's only an offer: a click next to it, Esc or "Not now" closes it, and nothing changes
    /// before the last step. What you picked stays there in case you open it again.
    /// </summary>
    public sealed class WelcomeDialog : Dialog
    {
        public sealed class Choice { public int Step; public readonly HashSet<string> Games = new HashSet<string>(StringComparer.OrdinalIgnoreCase); public bool Guessed; public int Style = 1; public string Filter = ""; public bool Clips, Focus, Start, Weekly = true; public int Look = -1; }
        static Choice now; readonly Choice c; static AppController Ctl => Ui.Form.Ctl; const int Steps = 5;
        static readonly string[] Heads = { "Welcome to " + AppInfo.Name, "Which games do you play?", "How should they run?", "Anything else?", "How should it look?" };
        static readonly string[] Subs = { "Set it up in a minute, or look around on your own.", "Each one you tick gets its own setup. You can add more later.", "For the games you ticked. It switches on with the game and off when you close it.", "All of this can be changed in the app at any time.", "Pick a look. There are 20 in Settings, and you can change every part." };
        public static readonly string[] LookNames = { "Original", "Eclipse", "Midnight", "Sakura", "Desert", "Paper" };
        Label lt, lm; Button next, prev, skip; readonly List<Widget> parts = new List<Widget>(); ScrollPanel list;

        public WelcomeDialog(Choice choice = null) { c = now = choice ?? now ?? new Choice(); W = 640; Hh = 560; Loose = true; }
        static List<(string program, string name, FoundGame found)> Games()
        {
            var l = (Library.Last ?? new List<FoundGame>()).Select(g => (g.Program, g.Name, g)).ToList(); foreach (var p in Ctl.Settings.Games) if (!l.Any(x => string.Equals(x.Item1, p, StringComparison.OrdinalIgnoreCase))) l.Insert(0, (p, GameWatch.Pretty(p), null)); return l;
        }

        /// <summary>A tile you tick.</summary>
        sealed class Tick : Widget
        {
            public string Name, Note = ""; public Func<bool> On; public Action Pick; public bool Round; public Bitmap Pic; public Action<Graphics, RectangleF> Art; public override bool Interactive => true; public override void Click() { Pick(); Ui.Invalidate(); }
            protected override void PaintSelf(Graphics g)
            {
                var r = Bounds; float t = Anim.To(this, "on", On() ? 1 : 0, 14f), h = HoverT; Theme.FillRound(g, r, 13 * S, Theme.Mix(Theme.Surface2, Theme.Surface3, h * .5f)); if (Pic != null || Art != null) { var st = g.Save(); using (var clip = Theme.Round(r, 13 * S)) g.SetClip(clip, CombineMode.Intersect); if (Art != null) Art(g, r); else { Scene.DrawCover(g, Pic, r); using (var b = Theme.Gradient(r, Theme.Black(40), Theme.Black(185), 90)) g.FillRectangle(b, r); } g.Restore(st); }
                else if (t > 0) Theme.FillRound(g, r, 13 * S, Theme.WithAlpha(Theme.Accent, (int)(34 * t))); Theme.StrokeRound(g, r, 13 * S, Theme.Mix(Theme.White(28 + (int)(20 * h)), Theme.Accent, t), Math.Max(1, (1 + t) * S)); float d = 20 * S; var o = new RectangleF(r.Right - d - 12 * S, Pic != null || Art != null ? r.Y + 10 * S : r.Y + (r.Height - d) / 2, d, d); float rad = Round ? d / 2 : 6 * S;
                if (t < 1) { if (Pic != null || Art != null) Theme.FillRound(g, o, rad, Theme.Black(110)); Theme.StrokeRound(g, o, rad, Theme.White(90), Math.Max(1, 1.3f * S)); } if (t > 0) { Theme.FillRound(g, o, rad, Theme.WithAlpha(Theme.Accent, (int)(255 * t))); Icons.Check(g, RectangleF.Inflate(o, -3 * S, -3 * S), Theme.WithAlpha(Theme.OnAccent, (int)(255 * t))); }
                bool two = Note.Length > 0; if (Pic != null || Art != null) Theme.TxtShadow(g, Name, Theme.F(14, semibold: true), Color.White, new RectangleF(r.X + 13 * S, r.Bottom - 31 * S, r.Width - 22 * S, 22 * S)); else { Theme.Txt(g, Name, Theme.F(14.5f, semibold: true), Theme.Text, new RectangleF(r.X + 16 * S, two ? r.Y + (r.Height - 42 * S) / 2 : r.Y, r.Width - 58 * S, two ? 22 * S : r.Height)); if (two) Theme.Txt(g, Note, Theme.F(12.5f), Theme.TextMuted, new RectangleF(r.X + 16 * S, r.Y + (r.Height - 42 * S) / 2 + 22 * S, r.Width - 58 * S, 20 * S)); }
            }
        }
        /// <summary>The first step: what it can do, in four lines.</summary>
        sealed class Hello : Widget
        {
            protected override void PaintSelf(Graphics g)
            {
                var r = Bounds; float d = 84 * S; Theme.RadialGlow(g, new PointF(r.X + r.Width / 2, r.Y + d / 2 + 6 * S), 200 * S, 90 * S, Theme.AccentMid, 60); Theme.DrawLogo(g, new RectangleF(r.X + (r.Width - d) / 2, r.Y + 6 * S, d, d)); var l = new (Icons.Drawer i, string t, string s)[] { (Icons.Sliders, "Filters and crosshairs", "for every game, on by themselves"), (Icons.Film, "Clips and stats", "the last seconds saved with one key"), (Icons.Speaker, "Sound, controller and aim", "bass boost, drift test, sensitivity"), (Icons.Gauge, "A faster PC", "one click, and one click to undo it") }; float y = r.Y + d + 34 * S, w = (r.Width - 12 * S) / 2, h = 66 * S;
                for (int i = 0; i < 4; i++) { var q = new RectangleF(r.X + i % 2 * (w + 12 * S), y + i / 2 * (h + 12 * S), w, h); Theme.FillRound(g, q, 13 * S, Theme.White(12)); l[i].i(g, new RectangleF(q.X + 16 * S, q.Y + (h - 22 * S) / 2, 22 * S, 22 * S), Theme.Accent); Theme.Txt(g, l[i].t, Theme.F(14, semibold: true), Theme.Text, new RectangleF(q.X + 52 * S, q.Y + 12 * S, w - 60 * S, 21 * S)); Theme.Txt(g, l[i].s, Theme.F(12.5f), Theme.TextMuted, new RectangleF(q.X + 52 * S, q.Y + 34 * S, w - 60 * S, 20 * S)); }
            }
        }

        public override void Build()
        {
            Children.Clear(); parts.Clear(); list = null; lt = Add(new Label { Text = Heads[c.Step], Font = Theme.F(22, semibold: true) }); lm = Add(new Label { Text = Subs[c.Step], Font = Theme.F(13.5f), Color = Theme.TextMuted }); T P<T>(T w) where T : Widget { parts.Add(w); return Add(w); }
            if (c.Step == 0) P(new Hello());
            else if (c.Step == 1)
            {
                list = Add(new ScrollPanel { Relayout = Place }); var l = Games(); if (!c.Guessed && Library.Last != null) { c.Guessed = true; foreach (var p in Ctl.Settings.Games) c.Games.Add(p); if (c.Games.Count == 0) foreach (var g in l.Take(6)) c.Games.Add(g.program); }
                foreach (var g in l) { var x = g; var w = new Tick { Name = x.name, Note = x.found?.Store ?? "", On = () => c.Games.Contains(x.program), Pick = () => { if (!c.Games.Remove(x.program)) c.Games.Add(x.program); } }; list.Add(w); parts.Add(w); }
            }
            else if (c.Step == 2)
            {
                for (int i = 0; i < 3; i++) { int k = i; string[] note = { "Your normal settings", "Full power and stats", "HDR and bass" }; P(new Tick { Name = GameStyle.All[i].Name, Note = note[i], Round = true, On = () => c.Style == k, Pick = () => c.Style = k }); }
                P(new Tick { Name = "No filter", Round = true, On = () => c.Filter.Length == 0, Pick = () => c.Filter = "" }); foreach (var p in Presets.All.Where(p => !Presets.ForRust(p))) { var x = p; P(new Tick { Name = x.Name, Round = true, Pic = CardArt.For(x), On = () => c.Filter == x.Id, Pick = () => c.Filter = x.Id }); }
            }
            else if (c.Step == 3)
            {
                void Y(string n, string t, Func<bool> on, Action<bool> set) => P(new Tick { Name = n, Note = t, On = on, Pick = () => set(!on()) }); Y("Clips", "Keep the last 30 seconds of a game ready. " + Ctl.Settings.Clips.Key + " saves them.", () => c.Clips, v => c.Clips = v); Y("Focus", "No Windows key, Sticky Keys questions or notifications while you play.", () => c.Focus, v => c.Focus = v); Y("Start with Windows", "Quietly in the tray, so your games' setups just work.", () => c.Start, v => c.Start = v); Y("Weekly backup", "A copy of your settings, kept on this PC.", () => c.Weekly, v => c.Weekly = v);
            }
            else for (int i = 0; i < LookNames.Length; i++) { int k = i; var w = Looks.Whole.FirstOrDefault(x => x.Name == LookNames[k]); if (w == null) continue; P(new Tick { Name = w.Name, Round = true, Art = (g, r) => Paint(g, r, w), On = () => c.Look == k, Pick = () => c.Look = c.Look == k ? -1 : k }); }
            skip = Add(new Button { Text = c.Step == 0 ? "Not now" : "Cancel", Style = BtnStyle.Ghost, OnClick = () => Ui.Form.CloseDialog() }); prev = Add(new Button { Text = "Back", Style = BtnStyle.Secondary, OnClick = () => Go(-1) }); prev.Visible = c.Step > 0; next = Add(new Button { Text = c.Step == 0 ? "Set it up" : c.Step == Steps - 1 ? "Finish" : "Next", Style = BtnStyle.Primary, OnClick = Accept });
        }
        static void Paint(Graphics g, RectangleF r, WholeLook w)
        {
            var bg = w.Back == "custom" ? Looks.FromColor(w.BackColor).Bg : (Looks.Backs.FirstOrDefault(b => b.Id == w.Back) ?? Looks.Backs[0]).Bg; var ac = (Looks.Accents.FirstOrDefault(a => a.Id == w.Accent) ?? Looks.Accents[0]).Color; var bd = Backdrops.Find(w.Kind); using (var b = new SolidBrush(bg)) g.FillRectangle(b, r); Theme.RadialGlow(g, new PointF(r.X + r.Width * .8f, r.Y + r.Height * .2f), r.Width * .7f, r.Height * .8f, w.Own ? Backdrops.Rgb(bd.A) : ac, 120); Theme.RadialGlow(g, new PointF(r.X + r.Width * .1f, r.Bottom), r.Width * .6f, r.Height * .7f, w.Own ? Backdrops.Rgb(bd.B) : ac, 70);
            Theme.FillRound(g, new RectangleF(r.X + 14 * S, r.Y + 16 * S, r.Width * .42f, 9 * S), 4.5f * S, ac); for (int i = 0; i < 2; i++) Theme.FillRound(g, new RectangleF(r.X + 14 * S, r.Y + (33 + i * 14) * S, r.Width * (.6f - i * .14f), 7 * S), 3.5f * S, Color.FromArgb(70, bg.GetBrightness() > .5f ? Color.Black : Color.White)); using (var b = Theme.Gradient(r, Theme.Black(0), Theme.Black(150), 90)) g.FillRectangle(b, r);
        }

        void Go(int d) { c.Step = Math.Max(0, Math.Min(Steps - 1, c.Step + d)); Ui.Form.Blend(); Build(); Layout(Bounds); if (c.Step == 1 && Library.Last == null) Library.Look(() => { if (Ui.Form.Showing(this) && c.Step == 1) { Build(); Layout(Bounds); Ui.Invalidate(); } }); Ui.Invalidate(); }
        public override void Opened() { Library.Look(() => { if (Ui.Form.Showing(this) && c.Step == 1) { Build(); Layout(Bounds); Ui.Invalidate(); } }); }
        public override void Accept() { if (c.Step < Steps - 1) { Go(1); return; } Ui.Form.CloseDialog(); Apply(Ctl, c, Library.Last); now = null; Ui.Form.LookChanged(); Ui.Form.RebuildAll(); Ui.Form.ShowPage(PageId.Home); Ui.Form.ShowToast(c.Games.Count == 0 ? "All set" : c.Games.Count == 1 ? "All set. " + GameWatch.Pretty(c.Games.First()) + " has its own setup" : "All set. " + c.Games.Count + " games have their own setup"); }

        public static void Apply(AppController a, Choice c, List<FoundGame> found)
        {
            foreach (var p in c.Games) { var f = found?.FirstOrDefault(g => string.Equals(g.Program, p, StringComparison.OrdinalIgnoreCase)); if (f != null) a.AddGame(f); else a.AddGame(p); var s = a.Runs.SetupFor(p); GameStyle.All[c.Style].Use(s); if (c.Filter.Length > 0) s.Filter = c.Filter; a.SetupEdited(s); }
            a.Settings.AddGames |= c.Games.Count > 0; if (c.Clips && !a.Settings.Clips.On) { a.Settings.Clips.On = a.Settings.Clips.Used = true; a.RegisterHotkeys(); a.Clips.Sync(); } if (c.Focus) { a.Settings.Focus.On = true; a.Focus.Sync(); } if (c.Start && !a.Settings.StartWithWindows) a.SetStartWithWindows(true); a.Settings.Safety.Weekly = c.Weekly; if (c.Look >= 0) Looks.Whole.FirstOrDefault(w => w.Name == LookNames[c.Look])?.Use(a.Settings.Look); a.SaveSoon();
        }

        public override void Layout(RectangleF full)
        {
            Hh = Math.Min(560, full.Height / S - 30); base.Layout(full); float p = 30 * S, x = Card.X + p, w = Card.Width - 2 * p; lt.Bounds = new RectangleF(x, Card.Y + 24 * S, w, 32 * S); lm.Bounds = new RectangleF(x, Card.Y + 57 * S, w, 22 * S); float bh = 42 * S, by = Card.Bottom - 24 * S - bh; next.Bounds = new RectangleF(Card.Right - p - 118 * S, by, 118 * S, bh); prev.Bounds = new RectangleF(next.Bounds.X - 94 * S, by, 84 * S, bh); skip.Bounds = new RectangleF(x - 12 * S, by, 92 * S, bh); Place();
        }
        void Place()
        {
            float p = 30 * S, x = Card.X + p, w = Card.Width - 2 * p, y = Card.Y + 96 * S, h = next.Bounds.Y - 16 * S - y, gap = 10 * S; void Grid(int from, int n, int cols, float top, float th) { float tw = (w - (cols - 1) * gap) / cols; for (int i = 0; i < n && from + i < parts.Count; i++) parts[from + i].Bounds = new RectangleF(x + i % cols * (tw + gap), top + i / cols * (th + gap), tw, th); }
            if (c.Step == 0) parts[0].Bounds = new RectangleF(x, y, w, h);
            else if (c.Step == 1) { list.Bounds = new RectangleF(x, y, w + 14 * S, h); Grid(0, parts.Count, 2, y - list.Offset, 58 * S); foreach (var t in parts) t.Clip = list.Bounds; list.ContentHeight = (parts.Count + 1) / 2 * 68 * S; list.ClampOffset(); }
            else if (c.Step == 2) { Grid(0, 3, 3, y, 66 * S); Grid(3, 6, 3, y + 96 * S, Math.Min(110 * S, (h - 96 * S - gap) / 2)); }
            else if (c.Step == 3) Grid(0, 4, 1, y, 70 * S); else Grid(0, parts.Count, 3, y + 6 * S, Math.Min(150 * S, (h - gap - 6 * S) / 2));
        }
        protected override void PaintSelf(Graphics g)
        {
            base.PaintSelf(g); float d = 7 * S, gap = 8 * S, x = Card.X + (Card.Width - Steps * d - (Steps - 1) * gap) / 2, y = Card.Bottom - 45 * S; if (c.Step > 0) x -= 40 * S; for (int i = 0; i < Steps; i++) { using (var b = new SolidBrush(i == c.Step ? Theme.Accent : i < c.Step ? Theme.WithAlpha(Theme.Accent, 110) : Theme.White(46))) g.FillEllipse(b, x + i * (d + gap), y, d, d); }
            if (c.Step == 2) Theme.Txt(g, "FILTER IN THESE GAMES", Theme.F(11, semibold: true), Theme.TextDim, new RectangleF(Card.X + 31 * S, Card.Y + 171 * S, 300 * S, 16 * S)); if (c.Step == 1 && parts.Count == 0) Theme.Txt(g, Library.Last == null ? "Looking for your games…" : "No installed games found. You can add any program on the Games page.", Theme.F(14), Theme.TextMuted, list.Bounds, Theme.H.Center);
        }
    }
}
