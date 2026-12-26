using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace Vivid
{
    /// <summary>One suggestion and why.</summary>
    public sealed class GamePick { public ShelfGame Game; public string Why = ""; public double Score; }

    /// <summary>Picks something to play out of what's installed, from how long you have and what you feel like.</summary>
    public static class PickGame
    {
        public static readonly string[] Times = { "Half an hour", "1 to 2 hours", "All evening" }, Moods = { "Surprise me", "Something new", "Go on with one", "One I forgot" };

        /// <summary>How long you usually play it in one go, in minutes. 0 when that isn't known yet.</summary>
        public static int Usual(ShelfGame g, IEnumerable<Session> sessions)
        {
            if (g.Game.Program.Length == 0) return 0; var l = sessions.Where(s => s.Seconds >= 300 && string.Equals(s.Game, g.Game.Program, StringComparison.OrdinalIgnoreCase)).Select(s => s.Seconds / 60).OrderBy(x => x).ToList(); return l.Count < 3 ? 0 : l[l.Count / 2];
        }

        public static List<GamePick> Make(IEnumerable<ShelfGame> games, IList<Session> sessions, Func<string, int> mark, int time, int mood, DateTime now, int seed)
        {
            var r = new Random(seed); var l = new List<GamePick>();
            foreach (var g in games)
            {
                int m = mark(g.Key), u = Usual(g, sessions); double jitter = r.NextDouble() * 2.2; if (m == 3 || m == 4) continue; double days = g.Last == default ? 9999 : (now - g.Last).TotalDays, s = jitter; var why = new List<(double w, string t)>(); void Add(double w, string t) { s += w; if (t != null) why.Add((w, t)); }
                bool fresh = g.Minutes < 120, old = !fresh && days > 60 && days < 9000;
                if (m == 1) Add(1.6, "You wanted to play this one."); if (m == 2) Add(mood == 1 || mood == 3 ? -2 : 1.4, "You're in the middle of it.");
                if (time == 0 && u > 0) Add(u <= 45 ? 1.8 : u > 80 ? -3 : -.6, u <= 45 ? "You usually play it for about " + Round(u) + " minutes." : null); if (time == 1 && u > 0) Add(u >= 40 && u <= 140 ? 1 : -.4, u >= 40 && u <= 140 ? "Your sessions usually take about " + Long(u) + "." : null); if (time == 2 && u > 0) Add(u >= 90 ? 1.5 : -.8, u >= 90 ? "You can get lost in it: about " + Long(u) + " at a time." : null);
                if (mood == 1) Add(fresh ? 4 : -5, !fresh ? null : g.Minutes == 0 ? "You have it, but haven't played it yet." : "You've only given it " + ShelfGame.Played(g.Minutes) + " so far.");
                if (mood == 2) Add(days < 45 && g.Minutes > 0 ? 4 : m == 2 ? 3 : -4, days < 45 && g.Minutes > 0 ? "You played it " + ShelfGame.Since(g.Last, now) + (g.Minutes >= 60 ? ", " + ShelfGame.Played(g.Minutes) + " so far." : ".") : null);
                if (mood == 3) Add(old ? 4.5 : -5, old ? ShelfGame.Played(g.Minutes) + " played, but not since " + (days > 300 ? g.Last.ToString("MMMM yyyy", System.Globalization.CultureInfo.InvariantCulture) : g.Last.ToString("MMMM", System.Globalization.CultureInfo.InvariantCulture)) + "." : null);
                if (mood == 0) { if (days < 2) Add(-1.5, null); if (old) Add(.6, "You haven't opened it since " + g.Last.ToString(days > 300 ? "MMMM yyyy" : "MMMM", System.Globalization.CultureInfo.InvariantCulture) + "."); else if (fresh) Add(.4, g.Minutes == 0 ? "You have it, but haven't played it yet." : "Only " + ShelfGame.Played(g.Minutes) + " so far. Give it a real go."); else Add(.3, ShelfGame.Played(g.Minutes) + " played, so you know you like it."); }
                l.Add(new GamePick { Game = g, Score = s, Why = string.Join(" ", why.Where(w => w.w > 0).OrderByDescending(w => w.w).Take(2).Select(w => w.t)) });
            }
            return l.OrderByDescending(p => p.Score).ToList();
        }
        static int Round(int m) => Math.Max(5, (int)Math.Round(m / 5.0) * 5);
        static string Long(int m) => m < 75 ? Round(m) + " minutes" : (Math.Round(m / 30.0) / 2).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " hours";
    }

    public sealed class PickGameDialog : Dialog
    {
        static AppController Ctl => Ui.Form.Ctl; static int time = 1, mood; int seed, at; List<GamePick> picks = new List<GamePick>(); ChoiceRow times, moods; Button play, other, close, done; readonly List<Small> small = new List<Small>(); RectangleF cover;
        public PickGameDialog(int seed = 0) { W = 800; Hh = 500; Loose = true; this.seed = seed != 0 ? seed : Environment.TickCount | 1; }

        sealed class Small : Widget
        {
            public GamePick P; public Action Pick; public override bool Interactive => true; public override void Click() => Pick(); public override string Tooltip => P.Game.Game.Name;
            protected override void PaintSelf(Graphics g) { LibraryPage.Picture(g, P.Game, Bounds, 8 * S); Theme.StrokeRound(g, Bounds, 8 * S, Theme.Mix(Theme.White(30), Theme.Accent, HoverT), Math.Max(1, S)); }
        }
        GamePick Now => at < picks.Count ? picks[at] : null;
        void Make() { picks = PickGame.Make(LibraryPage.Games ?? new List<ShelfGame>(), Ctl.History.All.ToList(), k => Ctl.Settings.Shelf.MarkOf(k), time, mood, HomePage.Now, seed).Take(24).ToList(); at = 0; Small_(); }
        void Small_() { foreach (var s in small) Children.Remove(s); small.Clear(); for (int i = 1; i <= 4 && at + i < picks.Count; i++) { int n = at + i; small.Add(Add(new Small { P = picks[n], Pick = () => { at = n; Small_(); } })); } if (Bounds.Width > 0) Layout(Bounds); Ui.Invalidate(); }

        public override void Build()
        {
            Children.Clear(); small.Clear(); times = Add(new ChoiceRow("How long do you have?", 3, 34, 3, i => PickGame.Times[i], i => time == i, i => { time = i; Make(); })); moods = Add(new ChoiceRow("What do you feel like?", 4, 34, 4, i => PickGame.Moods[i], i => mood == i, i => { mood = i; Make(); }));
            play = Add(new Button { Text = "Play", Icon = Icons.Play, IconSize = 15, Style = BtnStyle.Primary, EnabledWhen = () => Now != null && Ctl.Runs.Running.Length == 0, OnClick = () => { var g = Now.Game; Ui.Form.CloseDialog(); if (LibraryPage.Start(g.Game)) g.Last = DateTime.UtcNow; } });
            other = Add(new Button { Text = "Another one", Icon = Icons.Dice, IconSize = 16, Style = BtnStyle.Secondary, EnabledWhen = () => picks.Count > 1, OnClick = () => { if (at + 1 < Math.Min(picks.Count, 8)) { at++; Small_(); } else { seed = seed * 31 + 7; Make(); } } });
            done = Add(new Button { Text = "I'm done with it", Style = BtnStyle.Ghost, Hint = "Marks it as finished, so it isn't suggested again", EnabledWhen = () => Now != null, OnClick = () => { LibraryPage.Mark(Now.Game, 3); Ui.Form.ShowToast(Now.Game.Game.Name + " is marked as finished"); Make(); } }); close = Add(new Button { Text = "Close", Style = BtnStyle.Ghost, OnClick = () => Ui.Form.CloseDialog() }); Make();
        }
        public override void Closed() { if (Ui.Form.Current == PageId.Library) (Ui.Form.CurrentPage as LibraryPage)?.Rebuild(); }
        public override void Accept() { if (play.Enabled) play.OnClick(); }
        public override void Layout(RectangleF full)
        {
            W = Math.Min(800, full.Width / S - 40); Hh = Math.Min(500, full.Height / S - 30); base.Layout(full); float p = 28 * S, x = Card.X + p, w = Card.Width - 2 * p, y = Card.Y + 66 * S; times.Layout(new RectangleF(x, y, w * .39f, times.H * S)); moods.Layout(new RectangleF(x + w * .41f, y, w * .59f, moods.H * S));
            float top = y + 88 * S, ch = Card.Bottom - 28 * S - top; float cw = Math.Min(ch / 1.5f, 212 * S); cover = new RectangleF(x, top, cw, cw * 1.5f); float tx = cover.Right + 26 * S, by = cover.Bottom - 42 * S; play.Bounds = new RectangleF(tx, by, 122 * S, 42 * S); other.Bounds = new RectangleF(play.Bounds.Right + 8 * S, by, 148 * S, 42 * S); done.Bounds = new RectangleF(other.Bounds.Right + 4 * S, by, 130 * S, 42 * S);
            close.Bounds = new RectangleF(Card.Right - p - 70 * S, Card.Y + 18 * S, 76 * S, 34 * S); float sy = by - 116 * S; for (int i = 0; i < small.Count; i++) small[i].Bounds = new RectangleF(tx + i * 74 * S, sy, 62 * S, 93 * S);
        }
        protected override void PaintSelf(Graphics g)
        {
            base.PaintSelf(g); Theme.Txt(g, "What should I play?", Theme.F(21, semibold: true), Theme.Text, new RectangleF(Card.X + 28 * S, Card.Y + 20 * S, 400 * S, 30 * S)); var n = Now; float tx = cover.Right + 26 * S, w = Card.Right - 28 * S - tx;
            if (n == null) { Theme.FillRound(g, cover, 14 * S, Theme.White(8)); Icons.Dice(g, new RectangleF(cover.X + cover.Width / 2 - 20 * S, cover.Y + cover.Height / 2 - 20 * S, 40 * S, 40 * S), Theme.TextDim); Theme.Txt(g, "Nothing fits", Theme.F(20, semibold: true), Theme.Text, new RectangleF(tx, cover.Y + 4 * S, w, 30 * S)); Theme.Txt(g, "Games you marked as finished or dropped aren't suggested.", Theme.F(13.5f), Theme.TextMuted, new RectangleF(tx, cover.Y + 38 * S, w, 40 * S), Theme.H.Left, false, true); return; }
            Theme.Glow(g, cover, 14 * S, Theme.Accent, 14 * S, 60); LibraryPage.Picture(g, n.Game, cover, 14 * S); Theme.Txt(g, n.Game.Game.Name, Theme.F(24, semibold: true), Theme.Text, new RectangleF(tx, cover.Y + 2 * S, w, 34 * S)); Theme.Txt(g, n.Why, Theme.F(14.5f), Theme.TextMuted, new RectangleF(tx, cover.Y + 40 * S, w, 62 * S), Theme.H.Left, false, true);
            if (small.Count > 0) Theme.Txt(g, "Or one of these", Theme.F(12), Theme.TextDim, new RectangleF(tx, small[0].Bounds.Y - 22 * S, w, 18 * S));
        }
    }
}
