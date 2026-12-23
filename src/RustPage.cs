using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace Vivid
{
    /// <summary>How many of each explosive one wall or door takes.</summary>
    public sealed class Raid
    {
        public string Name; public int[] Need;
        public static readonly string[] Tools = { "C4", "Rockets", "Satchels", "Explosive ammo" }; public static readonly int[] Sulfur = { 2200, 1400, 480, 25 };
        static Raid R(string n, params int[] x) => new Raid { Name = n, Need = x };
        public static readonly Raid[] All =
        {
            R("Wooden door", 1, 1, 2, 19), R("Sheet metal door", 1, 2, 4, 63), R("Garage door", 2, 3, 9, 150), R("Armored door", 3, 5, 15, 250),
            R("Wood wall", 1, 2, 3, 49), R("Stone wall", 2, 4, 10, 185), R("Sheet metal wall", 4, 8, 23, 400), R("Armored wall", 8, 15, 46, 799), R("High external stone wall", 2, 4, 10, 185),
        };
        public int Cost(int tool) => Need[tool] * Sulfur[tool];
        public int Cheapest => Enumerable.Range(0, 4).OrderBy(Cost).First();
    }

    /// <summary>The four ways next to each other, with their sulfur, and how many walls you're going through.</summary>
    public sealed class RaidRow : Row
    {
        readonly Func<Raid> what; readonly Func<int> count; readonly Button less, more;
        public RaidRow(Func<Raid> what, Func<int> count, Action<int> set) { this.what = what; this.count = count; H = 134; less = Add(new Button { Text = "−", Style = BtnStyle.Ghost, Radius = 8, OnClick = () => set(Math.Max(1, count() - 1)) }); more = Add(new Button { Text = "+", Style = BtnStyle.Ghost, Radius = 8, OnClick = () => set(Math.Min(50, count() + 1)) }); }
        public override void Layout(RectangleF r) { Bounds = r; float b = 30 * S; more.Bounds = new RectangleF(r.Right - b, r.Y + 10 * S, b, b); less.Bounds = new RectangleF(more.Bounds.X - b - 36 * S, r.Y + 10 * S, b, b); }
        protected override void PaintSelf(Graphics g)
        {
            var r = Bounds; var x = what(); int n = count(); Theme.Txt(g, "How many", Theme.F(14), Theme.Text, new RectangleF(r.X, r.Y + 15 * S, 200 * S, 20 * S)); Theme.Txt(g, n.ToString(), Theme.F(14, semibold: true), Theme.Text, new RectangleF(less.Bounds.Right, less.Bounds.Y, more.Bounds.X - less.Bounds.Right, less.Bounds.Height), Theme.H.Center);
            float gap = 8 * S, w = (r.Width - 3 * gap) / 4; var c = System.Globalization.CultureInfo.InvariantCulture;
            for (int i = 0; i < 4; i++)
            {
                var b = new RectangleF(r.X + i * (w + gap), r.Y + 50 * S, w, 74 * S); bool best = i == x.Cheapest; Theme.FillRound(g, b, 11 * S, best ? Theme.WithAlpha(Theme.Green, 26) : Theme.Black(70)); Theme.StrokeRound(g, b, 11 * S, best ? Theme.WithAlpha(Theme.Green, 150) : Theme.White(16), Math.Max(1, S));
                Theme.Txt(g, Raid.Tools[i] == "Explosive ammo" ? "Expl. ammo" : Raid.Tools[i], Theme.F(12), Theme.TextMuted, new RectangleF(b.X + 11 * S, b.Y + 8 * S, b.Width - 14 * S, 17 * S)); Theme.Txt(g, (x.Need[i] * n).ToString("N0", c), Theme.F(19, semibold: true), Theme.Text, new RectangleF(b.X + 11 * S, b.Y + 24 * S, b.Width - 14 * S, 26 * S));
                Theme.Txt(g, (x.Cost(i) * n).ToString("N0", c) + " sulfur", Theme.F(11.5f), best ? Theme.Green : Theme.TextDim, new RectangleF(b.X + 11 * S, b.Y + 50 * S, b.Width - 13 * S, 17 * S));
            }
        }
    }

    public sealed class RustPage : FlowPage
    {
        static int target = 3, count = 1;
        public RustPage() { Title = "Rust"; Subtitle = "When the map wipes, and what it takes to get through a wall."; Split = 0.5f; }

        public static string WipeText(DateTime utcNow)
        {
            var w = ForcedWipe.Next(utcNow); var l = Native.IsWindows ? w.ToLocalTime() : w;
            return l.ToString("dddd, MMMM d", System.Globalization.CultureInfo.InvariantCulture) + " at about " + l.ToShortTimeString() + (Native.IsWindows ? " your time." : " UTC.");
        }

        sealed class Hero : Widget
        {
            readonly Button play;
            public Hero() { play = Add(new Button { TextFn = () => Ctl.Runs.Running.Length > 0 && GameLauncher.IsRust(Ctl.Runs.Running) ? "Rust is open" : "Play Rust", Icon = Icons.Play, IconSize = 15, Style = BtnStyle.Primary, EnabledWhen = () => Ctl.Runs.Running.Length == 0, OnClick = () => GamesPage.Play(Ctl.Settings.Games.FirstOrDefault(GameLauncher.IsRust) ?? "RustClient") }); }
            public void Layout(RectangleF r) { Bounds = r; play.Bounds = new RectangleF(r.Right - 28 * S - 140 * S, r.Y + (r.Height - 42 * S) / 2, 140 * S, 42 * S); }
            protected override void PaintSelf(Graphics g)
            {
                var r = Bounds; var hot = Theme.Hex("#FF8A4C");
                RenderCache.Draw(g, RenderCache.Key("rusthero", r.Width, r.Height), RectangleF.Inflate(r, 1, 1), gg =>
                {
                    Theme.Card(gg, r, 20);
                    var st = gg.Save(); using (var clip = Theme.Round(r, 20 * S)) gg.SetClip(clip, CombineMode.Intersect);
                    Theme.RadialGlow(gg, new PointF(r.X + 80 * S, r.Y + r.Height / 2), 380 * S, 170 * S, hot, 44); gg.Restore(st);
                });
                var now = HomePage.Now; var next = ForcedWipe.Next(now); var prev = ForcedWipe.ForMonth(next.AddMonths(-1).Year, next.AddMonths(-1).Month);
                Theme.Txt(g, "NEXT FORCED WIPE", Theme.F(11, semibold: true), hot, new RectangleF(r.X + 28 * S, r.Y + 20 * S, 300 * S, 16 * S));
                Theme.Txt(g, ForcedWipe.Until(next - now), Theme.F(27, semibold: true), Theme.Text, new RectangleF(r.X + 28 * S, r.Y + 36 * S, 300 * S, 36 * S));
                Theme.Txt(g, WipeText(now) + " Facepunch can move it.", Theme.F(13), Theme.TextMuted, new RectangleF(r.X + 28 * S, r.Y + 73 * S, r.Width - 230 * S, 20 * S));
                var bar = new RectangleF(r.X + 28 * S, r.Bottom - 22 * S, r.Width - 28 * S - 196 * S, 5 * S);
                Theme.FillRound(g, bar, 2.5f * S, Theme.White(20));
                float t = (float)Math.Max(0, Math.Min(1, (now - prev).TotalMinutes / (next - prev).TotalMinutes));
                Theme.FillRound(g, new RectangleF(bar.X, bar.Y, Math.Max(5 * S, bar.Width * t), bar.Height), 2.5f * S, hot);
            }
        }

        protected override void BuildCards()
        {
            var hero = new Hero(); SetTop(hero, w => 126 * S, hero.Layout);
            var raid = Card(0, "Raid costs", "What it takes", Icons.Bolt, Theme.Red);
            raid.AddRow(new ControlRow("Break through", null, Picker(() => Raid.All[target].Name, () => Raid.All.Select((x, i) => (x.Name, i == target, (Action)(() => { target = i; Rebuild(); })))), 220, 38));
            raid.AddRow(new RaidRow(() => Raid.All[target], () => count, v => { count = v; Ui.Invalidate(); }));
            raid.FooterNote = () => "From the hard side, at full health. Modded servers and new updates can change these.";

            var more = Card(1, "Shortcuts", "Set up for Rust", Icons.Bolt, Theme.Hex("#FF8A4C"));
            string rust = Ctl.Settings.Games.FirstOrDefault(GameLauncher.IsRust) ?? "RustClient";
            more.AddRow(new ControlRow("Filter, crosshair and resolution", () => GamesPage.Summary(Ctl, Ctl.Runs.SetupFor(rust)), new Button { Text = "Set up", Style = BtnStyle.Secondary, OnClick = () => { GamesPage.Open(rust); Ui.Form.ShowPage(PageId.Games); } }, 96, 36));
            more.AddRow(new ControlRow("Your sensitivity in other games", () => "The same turn for the same hand movement.", new Button { Text = "Convert", Style = BtnStyle.Secondary, OnClick = () => Ui.Form.ShowPage(PageId.Aim) }, 96, 36));
        }
    }
}
