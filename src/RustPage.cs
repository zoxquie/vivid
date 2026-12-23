using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace Vivid
{
    /// <summary>One server: how full it is, when it wiped, and a way in.</summary>
    public sealed class ServerRow : Row
    {
        readonly RustServer sv; readonly Func<RustStatus> now; readonly Button main, more, bell; readonly bool saved;

        public ServerRow(RustServer s, Func<RustStatus> status, bool saved, string text, Action act, Action<PointF> menu, Action alerts = null)
        {
            sv = s; now = status; this.saved = saved; H = 68;
            main = Add(new Button { Text = text, Style = saved ? BtnStyle.Primary : BtnStyle.Secondary, Radius = 10, OnClick = act });
            if (menu != null) more = Add(new Button { Icon = Icons.More, Style = BtnStyle.Ghost, IconSize = 18, Radius = 9, OnClick = () => menu(new PointF(more.Bounds.X, more.Bounds.Bottom + 4 * S)) });
            if (alerts != null) bell = Add(new Button { Icon = Icons.Bell, Style = BtnStyle.Ghost, IconSize = 18, Radius = 9, Hint = s.Alerts == null ? "Tell me when it wipes, fills up or has a short queue" : "Alerts are on", IconColorFn = () => s.Alerts != null ? Theme.Accent : Theme.TextDim, OnClick = alerts });
        }

        public override void Layout(RectangleF r)
        {
            Bounds = r; float x = r.Right, b = 34 * S, y = r.Y + (r.Height - b) / 2;
            if (more != null) { more.Bounds = new RectangleF(x - b, y, b, b); x -= b + 4 * S; }
            if (bell != null) { bell.Bounds = new RectangleF(x - b, y, b, b); x -= b + 6 * S; }
            main.Bounds = new RectangleF(x - 70 * S, y, 70 * S, b);
        }

        protected override void PaintSelf(Graphics g)
        {
            var s = now(); var r = Bounds; float right = main.Bounds.X - 14 * S, cw = 108 * S, w = right - cw - 12 * S - r.X;
            Theme.Txt(g, sv.Name, Theme.F(14, semibold: true), Theme.Text, new RectangleF(r.X, r.Y + 13 * S, w, 21 * S));
            string sub = s == null ? (sv.Asked || !saved ? "No answer right now" : "Asking…") : string.Join("  ·  ", new[] { s.Wiped.HasValue ? "Wiped " + ForcedWipe.Ago(HomePage.Now - s.Wiped.Value) : null, s.Ms >= 0 ? Math.Round(s.Ms) + " ms" : null, s.Map.Length > 0 && s.Wiped == null ? s.Map : null }.Where(t => t != null));
            Theme.Txt(g, sub, Theme.F(12.5f), Theme.TextMuted, new RectangleF(r.X, r.Y + 35 * S, w, 19 * S));
            if (s == null) return;
            var c = new RectangleF(right - cw, r.Y + 13 * S, cw, 21 * S);
            Theme.Txt(g, s.Players + " / " + s.Max + (s.Queue > 0 ? "  +" + s.Queue : ""), Theme.F(13.5f, semibold: true), s.Queue > 0 ? Theme.Amber : Theme.Text, c, Theme.H.Right);
            var bar = new RectangleF(c.X, r.Y + 42 * S, cw, 4 * S);
            Theme.FillRound(g, bar, 2 * S, Theme.White(20));
            float f = s.Max > 0 ? Math.Min(1, s.Players / (float)s.Max) : 0;
            if (f > 0) Theme.FillRound(g, new RectangleF(bar.X, bar.Y, Math.Max(4 * S, bar.Width * f), bar.Height), 2 * S, s.Queue > 0 ? Theme.Amber : Theme.Accent);
        }
    }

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

    public sealed class SearchRow : Row
    {
        public readonly SearchBox Box;
        public SearchRow(SearchBox b) { Box = Add(b); H = 58; }
        public override void Layout(RectangleF r) { Bounds = r; Box.Bounds = new RectangleF(r.X, r.Y + 8 * S, r.Width, 42 * S); }
    }

    public sealed class RustPage : FlowPage
    {
        readonly Timer timer = new Timer { Interval = 60000 }, typing = new Timer { Interval = 700 };
        readonly SearchBox box = new SearchBox { Placeholder = "Server name, or an address like 1.2.3.4:28015" };
        List<RustQuery.Found> found; string note = "Search by name, or paste an address from the server's Discord."; int job, asking;
        static List<RustServer> Mine => Ctl.Settings.Rust.Servers;

        public RustPage()
        {
            Title = "Rust"; Subtitle = "Your servers, how full they are, and when the map wipes."; Split = 0.54f;
            timer.Tick += (s, e) => { if (Showing(PageId.Rust)) AskAll(); else timer.Stop(); };
            typing.Tick += (s, e) => { typing.Stop(); Search(); };
            box.Changed = () => { typing.Stop(); job++; if (box.Text.Trim().Length == 0) { found = null; note = "Search by name, or paste an address from the server's Discord."; Rebuild(); } else typing.Start(); };
        }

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
            var mine = Card(0, "Favorites", "Your servers", Icons.Heart, Theme.Hex("#FF8A4C"));
            foreach (var s in Mine)
            {
                var sv = s;
                mine.AddRow(new ServerRow(sv, () => sv.Now, true, "Join", () => Join(sv), at => Menu(sv, at), () => Ui.Form.OpenDialog(new AlertsDialog(sv, Rebuild))));
            }
            if (Mine.Count == 0) mine.AddRow(new ControlRow("Nothing here yet", () => "Find a server on the right and add it.", new Label(), 1, 1));
            mine.FooterNote = () => Mine.Count == 0 ? "" : "Asked directly, once a minute, only while this page is open. A number after the plus is the queue. Press the bell for alerts: those also work while " + AppInfo.Name + " is in the tray.";

            var find = Card(1, "Find", "Add a server", Icons.Search, Theme.Blue);
            find.AddRow(new SearchRow(box));
            if (found != null)
                foreach (var f in found.Take(12))
                {
                    var x = f; bool have = Mine.Any(m => m.Address == x.Server.Address);
                    find.AddRow(new ServerRow(x.Server, () => x.Status, false, have ? "Added" : "Add", () => Keep(x.Server, x.Status), null));
                }
            if (failed.Length > 0) find.AddRow(new ControlRow("Look it up on BattleMetrics", () => "Opens in your browser. Copy the server's address there and paste it here.", new Button { Text = "Open", Icon = Icons.Link, IconSize = 15, Style = BtnStyle.Secondary, OnClick = () => Program.OpenUrl("https://www.battlemetrics.com/servers/rust?q=" + Uri.EscapeDataString(failed)) }, 96, 36));
            find.FooterNote = () => note;

            var raid = Card(1, "Raid costs", "What it takes", Icons.Bolt, Theme.Red);
            raid.AddRow(new ControlRow("Break through", null, Picker(() => Raid.All[target].Name, () => Raid.All.Select((x, i) => (x.Name, i == target, (Action)(() => { target = i; Rebuild(); })))), 220, 38));
            raid.AddRow(new RaidRow(() => Raid.All[target], () => count, v => { count = v; Ui.Invalidate(); }));
            raid.FooterNote = () => "From the hard side, at full health. Modded servers and new updates can change these.";
        }

        void Keep(RustServer s, RustStatus now)
        {
            if (Mine.Any(m => m.Address == s.Address)) return;
            if (Mine.Count >= 30) { Ui.Form.ShowToast("That's the most it keeps. Remove one first"); return; }
            s.Now = now; Mine.Add(s); Ctl.SaveSoon();
            Ui.Form.ShowToast("Added " + s.Name);
            Rebuild(); AskAll();
        }

        static int target = 3, count = 1; string failed = "";
        void Search()
        {
            string t = box.Text.Trim(); int id = ++job; bool bad = false;
            bool address = RustQuery.TryAddress(t, out _, out _) && (t.Contains(":") || System.Text.RegularExpressions.Regex.IsMatch(t, @"\d+\.\d+\.\d+\.\d+"));
            if (!address && t.Length < 3) return;
            note = address ? "Asking the server…" : "Searching…"; Ui.Invalidate();
            BoostPage.Work(() =>
            {
                List<RustQuery.Found> l = null; string n;
                try
                {
                    if (address) { var s = RustQuery.Find(t); l = new List<RustQuery.Found>(); if (s != null) l.Add(new RustQuery.Found { Server = s, Status = s.Now }); n = s == null ? "That server didn't answer. Check the address, or try again later." : ""; }
                    else { l = RustQuery.Search(t); n = l.Count == 0 ? "No servers with that name are online." : "Results from BattleMetrics."; }
                }
                catch (Exception ex) { Program.Log(ex, quiet: true); bad = true; n = "BattleMetrics doesn't let apps search right now. Adding a server by its address works."; }
                return () => { if (id != job) return; found = l; note = n; failed = bad ? t : ""; Rebuild(); };
            });
        }

        void AskAll()
        {
            if (!Native.IsWindows || asking > 0) return;
            var list = Mine.ToList(); asking = list.Count;
            foreach (var s in list)
            {
                var sv = s;
                BoostPage.Work(() => { RustStatus r = null; try { r = RustQuery.Ask(sv.Query); } catch { } return () => { asking--; sv.Asked = true; sv.Now = r; }; });
            }
        }

        static void Join(RustServer s)
        {
            string l = RustQuery.JoinLink(s);
            Ui.Form.ShowToast(l != null && GameLauncher.Start(l) ? "Opening Rust…" : "Steam didn't open");
        }

        void Menu(RustServer s, PointF at)
        {
            var m = Ui.Form.NewMenu();
            m.Items.Add("Copy console command", null, (a, b) => { try { Clipboard.SetText("client.connect " + s.Address); Ui.Form.ShowToast("Copied. Paste it in Rust's F1 console"); } catch { } });
            m.Items.Add("Show its ping in the stats overlay", null, (a, b) => { Ctl.Settings.Stats.PingTo = s.Address; Ctl.StatsEdited(); Ui.Form.ShowToast("Ping now goes to " + s.Name); });
            m.Items.Add("Move to the top", null, (a, b) => { Mine.Remove(s); Mine.Insert(0, s); Ctl.SaveSoon(); Rebuild(); });
            m.Items.Add(new ToolStripSeparator());
            var del = m.Items.Add("Remove", null, (a, b) => { Mine.Remove(s); if (Ctl.Settings.Stats.PingTo == s.Address) Ctl.Settings.Stats.PingTo = ""; Ctl.Servers.Sync(); Ctl.SaveSoon(); Rebuild(); });
            del.ForeColor = Theme.Red;
            Ui.Form.ShowMenu(m, at);
        }

        public void Demo(List<RustQuery.Found> f, string text, string n) { found = f; box.Text = text; note = n; Rebuild(); }

        public override void Paint(Graphics g) { if (!timer.Enabled && Native.IsWindows) { timer.Start(); AskAll(); } base.Paint(g); }
        public override void Left() { timer.Stop(); }
        public override void Release() { job++; timer.Dispose(); typing.Dispose(); }
    }

    // ================================================================== sharing

    /// <summary>Tick what goes into the code.</summary>
    public sealed class ShareDialog : Dialog
    {
        static AppController Ctl => Ui.Form.Ctl;
        readonly List<(string name, Func<string> desc, Action<Pack> add, bool on)> parts = new List<(string, Func<string>, Action<Pack>, bool)>();
        readonly List<bool> on = new List<bool>(); readonly List<ControlRow> rows = new List<ControlRow>();
        Label lt, lm; Button copy, save, cancel;

        public ShareDialog()
        {
            var s = Ctl.Settings;
            void P(string n, Func<string> d, Action<Pack> a, bool def) { parts.Add((n, d, a, def)); on.Add(def); }
            var game = s.Setups.FirstOrDefault(g => !g.Empty && g.Program == Ctl.Runs.Running) ?? s.Setups.FirstOrDefault(g => !g.Empty && GameLauncher.IsRust(g.Program)) ?? s.Setups.FirstOrDefault(g => !g.Empty);
            // first, so its filter and crosshair are number 0
            if (game != null) P(GameWatch.Pretty(game.Program) + " setup", () => GamesPage.Summary(Ctl, game), p => { var q = Pack.ForGame(Ctl, game); p.Game = q.Game; p.Filters.AddRange(q.Filters); p.Crosshairs.AddRange(q.Crosshairs); }, true);
            P("Filter on screen", () => Ctl.Selected.Name, p => { if (!p.Filters.Any(x => x.Name == Pack.Copy(Ctl, Ctl.Selected).Name)) p.Filters.Add(Pack.Copy(Ctl, Ctl.Selected)); }, true);
            if (s.UserProfiles.Count > 0) P("All my filters", () => s.UserProfiles.Count == 1 ? "1 filter" : s.UserProfiles.Count + " filters", p => { foreach (var f in s.UserProfiles) if (!p.Filters.Any(x => x.Name == f.Name)) p.Filters.Add(Pack.Copy(Ctl, f)); }, false);
            if (s.Crosshair.Picked) P("Crosshair in use", () => s.Crosshair.Name, p => { if (!p.Crosshairs.Any(x => x.Data == s.Crosshair.Data)) p.Crosshairs.Add(new Pack.Cross { Name = s.Crosshair.Name, Data = s.Crosshair.Data }); }, true);
            if (Ctl.Cross.Made.Any()) P("Crosshairs I made", () => Ctl.Cross.Made.Count() + " in total", p => { foreach (var c in Ctl.Cross.Made) if (!p.Crosshairs.Any(x => x.Data == c.Data)) p.Crosshairs.Add(new Pack.Cross { Name = c.Name, Data = c.Data }); }, false);
            P("Stats overlay", () => "Its look and what it shows", p => p.Stats = s.Stats, false);
            P("App theme", () => "Colors, corners and font", p => p.Look = s.Look.Clone(), false);
            Hh = 172 + parts.Count * 56;
        }

        Pack Make()
        {
            var p = new Pack { Name = "Setup" };
            for (int i = 0; i < parts.Count; i++) if (on[i]) parts[i].add(p);
            return p;
        }

        public override void Build()
        {
            Children.Clear(); rows.Clear();
            lt = Add(new Label { Text = "Share your setup", Font = Theme.F(18, semibold: true) });
            lm = Add(new Label { Text = "Pick what goes in the code.", Font = Theme.F(13), Color = Theme.TextMuted });
            for (int i = 0; i < parts.Count; i++) { int k = i; rows.Add(Add(new ControlRow(parts[i].name, parts[i].desc, new Toggle { Get = () => on[k], Set = v => { on[k] = v; Ui.Invalidate(); } }, 44, 24))); }
            cancel = Add(new Button { Text = "Cancel", Style = BtnStyle.Ghost, OnClick = () => Ui.Form.CloseDialog() });
            save = Add(new Button { Text = "Save file…", Style = BtnStyle.Secondary, EnabledWhen = () => on.Any(x => x), OnClick = () => { var p = Make(); Ui.Form.CloseDialog(); Ui.Form.SavePack(p); } });
            copy = Add(new Button { Text = "Copy code", Style = BtnStyle.Primary, EnabledWhen = () => on.Any(x => x), OnClick = Accept });
        }
        public override void Accept() { if (!on.Any(x => x)) return; var p = Make(); Ui.Form.CloseDialog(); Ui.Form.CopyPack(p); }

        public override void Layout(RectangleF full)
        {
            base.Layout(full);
            float p = 26 * S, y = Card.Y + 22 * S;
            lt.Bounds = new RectangleF(Card.X + p, y, Card.Width - 2 * p, 28 * S);
            lm.Bounds = new RectangleF(Card.X + p, y + 30 * S, Card.Width - 2 * p, 22 * S);
            y += 58 * S;
            foreach (var r in rows) { r.Layout(new RectangleF(Card.X + p, y, Card.Width - 2 * p, 54 * S)); y += 56 * S; }
            float bh = 40 * S, by = Card.Bottom - p + 4 * S - bh;
            copy.Bounds = new RectangleF(Card.Right - p - 116 * S, by, 116 * S, bh);
            save.Bounds = new RectangleF(copy.Bounds.X - 10 * S - 110 * S, by, 110 * S, bh);
            cancel.Bounds = new RectangleF(save.Bounds.X - 6 * S - 84 * S, by, 84 * S, bh);
        }
    }
}
