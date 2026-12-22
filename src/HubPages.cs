using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace Vivid
{
    // ================================================================== home

    /// <summary>A big on/off tile.</summary>
    public sealed class HubTile : Widget
    {
        public Icons.Drawer Icon; public string Name; public Func<string> State; public Func<bool> On; public Action Toggle; public string Hint;
        public override bool Interactive => true;
        public override string Tooltip => Hint;
        public override void Click() => Toggle();
        protected override void PaintSelf(Graphics g)
        {
            float t = Anim.To(this, "on", On() ? 1 : 0, 12f), h = HoverT; var r = Bounds;
            Theme.FillRound(g, r, 16 * S, Theme.Surface);
            if (t > 0) using (var b = Theme.Gradient(r, Theme.WithAlpha(Theme.Accent, (int)(62 * t)), Theme.WithAlpha(Theme.Accent, (int)(14 * t)), 60f)) Theme.FillRound(g, r, 16 * S, b);
            if (h > 0) Theme.FillRound(g, r, 16 * S, Theme.White((int)(9 * h)));
            Theme.StrokeRound(g, r, 16 * S, Theme.Mix(Theme.WithAlpha(Theme.Border, 255), Theme.Accent, t * 0.75f), Math.Max(1, S));
            float ic = 22 * S, p = 16 * S;
            Icon(g, new RectangleF(r.X + p, r.Y + p, ic, ic), Theme.Mix(Theme.TextMuted, Theme.AccentLight, t));
            float d = 8 * S;
            using (var b = new SolidBrush(Theme.Mix(Theme.TextDim, Theme.SwitchB, t))) g.FillEllipse(b, r.Right - p - d, r.Y + p + (ic - d) / 2, d, d);
            Theme.Txt(g, Name, Theme.F(14, semibold: true), Theme.Text, new RectangleF(r.X + p, r.Bottom - 48 * S, r.Width - 2 * p, 20 * S));
            Theme.Txt(g, State(), Theme.F(12), Theme.Mix(Theme.TextMuted, Theme.AccentLight, t * 0.6f), new RectangleF(r.X + p, r.Bottom - 29 * S, r.Width - 2 * p, 18 * S));
        }
    }

    public sealed class HomeTop : Widget
    {
        static AppController Ctl => Ui.Form.Ctl;
        readonly HomePage page;
        readonly Button ready, play;
        readonly List<HubTile> tiles = new List<HubTile>();

        public HomeTop(HomePage p)
        {
            page = p;
            ready = Add(new Button { Text = "Game ready", Icon = Icons.Bolt, IconSize = 16, Style = BtnStyle.Primary, Hint = "Turns on your filter and crosshair and boosts the PC", OnClick = () => Ctl.GameReady() });
            play = Add(new Button { TextFn = () => "Play " + GameWatch.Pretty(page.MainGame), Icon = Icons.Play, IconSize = 15, Style = BtnStyle.Secondary, OnClick = () => GamesPage.Play(page.MainGame) });
            var s = Ctl.Settings;
            HubTile T(string name, Icons.Drawer icon, Func<string> state, Func<bool> on, Action toggle, string hint) { var t = Add(new HubTile { Name = name, Icon = icon, State = state, On = on, Toggle = toggle, Hint = hint }); tiles.Add(t); return t; }
            T("Filters", Icons.Sliders, () => Ctl.FilterShowing ? Ctl.OnScreen.Name : Ctl.Waiting ? "Waiting for " + Ctl.GameNames : "Off", () => s.FiltersOn, () => Ctl.SetFiltersOn(!s.FiltersOn), "Your screen filter");
            T("Crosshair", Icons.Crosshair, () => !s.Crosshair.Picked ? "Pick one first" : s.Crosshair.On ? s.Crosshair.Name : "Off", () => s.Crosshair.On && s.Crosshair.Picked,
                () => { if (!s.Crosshair.Picked) Ui.Form.ShowPage(PageId.Crosshair); else Ctl.Cross.SetOn(!s.Crosshair.On); }, "The crosshair over your game");
            T("Stats overlay", Icons.Pulse, () => !s.Stats.On ? "Off" : s.Stats.OnlyInGame ? "On while you play" : "On", () => s.Stats.On, () => Ctl.SetStats(!s.Stats.On), "FPS, ping and temperatures in a corner");
            T("Quiet others", Icons.Speaker, () => Ctl.QuietNow ? "Only the game is loud" : "Off", () => Ctl.QuietNow, () => Ctl.SetQuiet(!Ctl.QuietNow), "Turns every other app down");
            T("Full power", Icons.Gauge, () => Ctl.Boost.PowerBlocked != null ? "Not on this PC" : s.BoostPower ? "On while you play" : Ctl.Runs.Power == GameChoice.On ? "On for " + GameWatch.Pretty(Ctl.Runs.Running) : "Off", () => (s.BoostPower || Ctl.Runs.Power == GameChoice.On) && Ctl.Boost.PowerBlocked == null, () => { if (Ctl.Boost.PowerBlocked == null) Ctl.SetBoostPower(!s.BoostPower); }, "High performance power plan in game");
        }

        const float HeroH = 176, TileH = 106;
        public static float Height => (HeroH + 16 + TileH) * S;

        public void Layout(RectangleF r)
        {
            Bounds = r;
            float y = r.Y + (HeroH - 24 - 42) * S, x = r.X + 28 * S;
            ready.Bounds = new RectangleF(x, y, 150 * S, 42 * S);
            float pw = Theme.Measure("Play " + GameWatch.Pretty(page.MainGame), Theme.F(13.5f, true)).Width + 58 * S;
            play.Visible = page.MainGame.Length > 0 && Ctl.Runs.Running.Length == 0 && GameLauncher.CommandFor(Ctl.Runs.SetupFor(page.MainGame)) != null;
            play.Bounds = new RectangleF(ready.Bounds.Right + 10 * S, y, pw, 42 * S);
            float gap = 12 * S, w = (r.Width - gap * (tiles.Count - 1)) / tiles.Count, ty = r.Y + (HeroH + 16) * S;
            for (int i = 0; i < tiles.Count; i++) tiles[i].Bounds = new RectangleF(r.X + i * (w + gap), ty, w, TileH * S);
        }

        protected override void PaintSelf(Graphics g)
        {
            var r = new RectangleF(Bounds.X, Bounds.Y, Bounds.Width, HeroH * S);
            string run = Ctl.Runs.Running;
            RenderCache.Draw(g, RenderCache.Key("homehero", r.Width, r.Height), RectangleF.Inflate(r, 1, 1), gg =>
            {
                Theme.Card(gg, r, 20);
                var st = gg.Save();
                using (var clip = Theme.Round(r, 20 * S)) gg.SetClip(clip, CombineMode.Intersect);
                Theme.RadialGlow(gg, new PointF(r.X + 60 * S, r.Y), 420 * S, 190 * S, Theme.Accent, 38);
                Theme.RadialGlow(gg, new PointF(r.Right, r.Bottom), 380 * S, 200 * S, Theme.Cyan, 60);
                gg.Restore(st);
            });
            float x = r.X + 28 * S, mx = MeterX, w = mx - x - 20 * S;
            Theme.PulseDot(g, new PointF(x + 5 * S, r.Y + 35 * S), 8 * S, run.Length > 0 ? Theme.Green : Theme.TextDim, false);
            Theme.Txt(g, run.Length > 0 ? "PLAYING" : "NO GAME OPEN", Theme.F(11, semibold: true), run.Length > 0 ? Theme.Green : Theme.TextMuted, new RectangleF(x + 18 * S, r.Y + 26 * S, w, 18 * S));
            Theme.Txt(g, run.Length > 0 ? GameWatch.Pretty(run) : "Ready when you are", Theme.F(25, semibold: true), Theme.Text, new RectangleF(x, r.Y + 46 * S, w, 34 * S));
            string sub = run.Length > 0 ? "For " + Played(DateTime.Now - Ctl.Runs.Since) + (Ctl.Runs.Setup != null && !Ctl.Runs.Setup.Empty ? ", with its own setup on" : "")
                : page.MainGame.Length == 0 ? "Add a game to give it its own setup." : "Your setup switches on by itself when the game opens.";
            Theme.Txt(g, sub, Theme.F(13.5f), Theme.TextMuted, new RectangleF(x, r.Y + 80 * S, w, 22 * S));

            var m = page.Meter; float pad = 18 * S, gap = 10 * S, mh = (r.Height - 2 * pad - 2 * gap) / 3;
            double mem = m.MemoryTotal == 0 ? -1 : m.MemoryUsed / (double)m.MemoryTotal;
            var rows = new[] { ("Processor", m.Cpu, ""), ("Graphics card", page.Gpu.Load, page.Gpu.Temp > 0 ? Math.Round(page.Gpu.Temp) + "°C" : ""), ("Memory", mem, m.MemoryTotal == 0 ? "" : (m.MemoryUsed / 1073741824.0).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " GB") };
            for (int i = 0; i < 3; i++)
            {
                var (name, v, more) = rows[i];
                var t = new RectangleF(mx, r.Y + pad + i * (mh + gap), r.Right - pad - mx, mh);
                Theme.FillRound(g, t, 12 * S, Theme.Black(70));
                Theme.StrokeRound(g, t, 12 * S, Theme.White(16), Math.Max(1, S));
                float tx = t.X + 14 * S, tw = t.Width - 28 * S, ty = t.Y + (t.Height - 30 * S) / 2;
                Theme.Txt(g, name, Theme.F(12.5f), Theme.TextMuted, new RectangleF(tx, ty, tw * 0.6f, 18 * S));
                Theme.Txt(g, (more.Length > 0 ? more + "   " : "") + (v < 0 ? "–" : Math.Round(v * 100) + "%"), Theme.F(13, semibold: true), Theme.Text, new RectangleF(tx, ty, tw, 18 * S), Theme.H.Right);
                var bar = new RectangleF(tx, ty + 24 * S, tw, 4 * S);
                Theme.FillRound(g, bar, 2 * S, Theme.White(20));
                float f = (float)Math.Max(0, Math.Min(1, v)); // not animated: these change all the time and sliding them kept the window redrawing
                if (f > 0.01f) Theme.FillRound(g, new RectangleF(bar.X, bar.Y, Math.Max(4 * S, bar.Width * f), bar.Height), 2 * S, v > 0.9 && i != 1 ? Theme.Amber : Theme.Accent);
            }
        }
        public RectangleF Meters => new RectangleF(MeterX, Bounds.Y, Bounds.Right - MeterX, HeroH * S);
        float MeterX => Bounds.Right - Math.Min(330 * S, Bounds.Width * 0.38f);
        static string Played(TimeSpan t) => t.TotalMinutes < 1 ? "less than a minute" : t.TotalHours < 1 ? (int)t.TotalMinutes + " min" : (int)t.TotalHours + " h " + t.Minutes + " min";
    }

    /// <summary>Make a setup code, or use one you were given.</summary>
    public sealed class CodesRow : Row
    {
        readonly Button make, paste;
        public CodesRow()
        {
            H = 96;
            make = Add(new Button { Text = "Share my setup", Icon = Icons.Import, IconSize = 15, Style = BtnStyle.Secondary, OnClick = () => Ui.Form.OpenDialog(new ShareDialog()) });
            paste = Add(new Button { Text = "Paste a code", Icon = Icons.Export, IconSize = 15, Style = BtnStyle.Secondary, OnClick = () => Ui.Form.PastePack() });
        }
        public override void Layout(RectangleF r)
        {
            Bounds = r; float gap = 10 * S, w = (r.Width - gap) / 2, y = r.Y + 44 * S;
            make.Bounds = new RectangleF(r.X, y, w, 38 * S); paste.Bounds = new RectangleF(r.X + w + gap, y, w, 38 * S);
        }
        protected override void PaintSelf(Graphics g) => Theme.Txt(g, "Filters, crosshairs, game setup and theme in one code.", Theme.F(13), Theme.TextMuted, new RectangleF(Bounds.X, Bounds.Y + 12 * S, Bounds.Width, 22 * S));
    }

    public sealed class HomePage : FlowPage
    {
        public readonly SystemMeter Meter = new SystemMeter();
        public readonly GpuMeter Gpu = new GpuMeter();
        readonly Timer timer = new Timer { Interval = 1500 };
        int busy;

        public HomePage() { Title = "Home"; Subtitle = "Everything for your next game in one place."; timer.Tick += (s, e) => Tick(); }

        /// <summary>The one the Play button is for: Rust if it's in your list, otherwise the first that can be started.</summary>
        public string MainGame => Ctl.Settings.Games.FirstOrDefault(GameLauncher.IsRust) ?? Ctl.Settings.Games.FirstOrDefault(g => GameLauncher.CommandFor(Ctl.Runs.SetupFor(g)) != null) ?? Ctl.Settings.Games.FirstOrDefault() ?? "";

        void Tick()
        {
            if (!Showing(PageId.Home)) { timer.Stop(); return; }
            Meter.Read();
            if (Native.IsWindows && System.Threading.Interlocked.CompareExchange(ref busy, 1, 0) == 0)
                System.Threading.ThreadPool.QueueUserWorkItem(_ => { try { Gpu.ReadNow(); } finally { busy = 0; } });
            Ui.Form.Invalidate(Rectangle.Ceiling(((HomeTop)Top).Meters));
        }

        protected override void BuildCards()
        {
            var top = SetTop(new HomeTop(this), w => HomeTop.Height, null);
            TopLayout = top.Layout;

            var games = Card(0, "Games", "Your games", Icons.Pad, Theme.Accent);
            foreach (var g in Ctl.Settings.Games.Take(4))
            {
                var name = g;
                games.AddRow(new ControlRow(GameWatch.Pretty(name), () => GamesPage.Summary(Ctl, Ctl.Runs.SetupFor(name)),
                    new Button { Text = "Set up", Style = BtnStyle.Secondary, OnClick = () => { GamesPage.Open(name); Ui.Form.ShowPage(PageId.Games); } }, 96, 36));
            }
            if (Ctl.Settings.Games.Count == 0)
                games.AddRow(new ControlRow("No games yet", () => "Add one to give it its own filter, crosshair and resolution.", new Button { Text = "Add", Style = BtnStyle.Primary, OnClick = () => Ui.Form.ShowPage(PageId.Games) }, 96, 36));

            var rust = Card(1, "Rust", "Next forced wipe", Icons.Clock, Theme.Hex("#FF8A4C"));
            rust.AddRow(new ControlRow(ForcedWipe.Until(ForcedWipe.Next(Now) - Now) + " to go", () => RustPage.WipeText(Now),
                new Button { Text = "Servers", Style = BtnStyle.Secondary, OnClick = () => Ui.Form.ShowPage(PageId.Rust) }, 96, 36));

            var share = Card(1, "Share", "Setup codes", Icons.Link, Theme.Blue);
            share.AddRow(new CodesRow());
        }

        /// <summary>Fixed in previews so they always look the same.</summary>
        public static DateTime Now => Native.IsWindows ? DateTime.UtcNow : new DateTime(2026, 12, 22, 12, 0, 0, DateTimeKind.Utc);

        public override void Paint(Graphics g)
        {
            if (!timer.Enabled && Native.IsWindows) { timer.Start(); Tick(); }
            base.Paint(g);
        }
        string shape = "";
        public override void Refreshed()
        {
            string s = string.Join(",", Ctl.Settings.Games) + Ctl.Runs.Running;
            if (s != shape) { shape = s; Rebuild(); }
        }
        public override void Left() => timer.Stop();
        public override void Release() { timer.Dispose(); Gpu.Dispose(); }
    }

    // ================================================================== games

    public sealed class GamesPage : FlowPage
    {
        static string open = "";
        public static void Open(string program) { open = program; if (Ui.Form.Current == PageId.Games) (Ui.Form.PageOf(PageId.Games) as GamesPage)?.Rebuild(); }

        public GamesPage() { Title = "Games"; Subtitle = "Each game gets its own setup. It switches on when the game opens and everything goes back when it closes."; }

        sealed class GameChip : Widget
        {
            public string Program; public Func<bool> On; public Action Pick;
            public override bool Interactive => true;
            public override void Click() => Pick();
            protected override void PaintSelf(Graphics g)
            {
                float t = Anim.To(this, "on", On() ? 1 : 0, 14f), h = HoverT; var r = Bounds;
                bool run = string.Equals(Ui.Form.Ctl.Runs.Running, Program, StringComparison.OrdinalIgnoreCase);
                Theme.FillRound(g, r, 14 * S, Theme.Surface);
                Theme.FillRound(g, r, 14 * S, Theme.WithAlpha(Theme.Accent, (int)(40 * t)));
                if (h > 0) Theme.FillRound(g, r, 14 * S, Theme.White((int)(8 * h)));
                Theme.StrokeRound(g, r, 14 * S, Theme.Mix(Theme.Border, Theme.Accent, t * 0.8f), Math.Max(1, S));
                var tile = new RectangleF(r.X + 12 * S, r.Y + 12 * S, 36 * S, 36 * S);
                Theme.FillRound(g, tile, 10 * S, Theme.Mix(Theme.Surface3, Theme.Accent, 0.1f + 0.15f * t));
                string n = GameWatch.Pretty(Program);
                Theme.Txt(g, n.Substring(0, 1).ToUpperInvariant(), Theme.F(17, semibold: true), Theme.Mix(Theme.Text, Theme.AccentLight, t), tile, Theme.H.Center);
                Theme.Txt(g, n, Theme.F(14, semibold: true), Theme.Text, new RectangleF(tile.Right + 11 * S, r.Y + 11 * S, r.Right - tile.Right - 18 * S, 20 * S));
                Theme.Txt(g, run ? "Running" : Ui.Form.Ctl.Runs.SetupFor(Program).Empty ? "No setup yet" : "Set up", Theme.F(12), run ? Theme.Green : Theme.TextMuted, new RectangleF(tile.Right + 11 * S, r.Y + 30 * S, r.Right - tile.Right - 18 * S, 18 * S));
            }
        }

        sealed class Shelf : Widget
        {
            public float Measure(float w) => Rows(w) * 60 * S + (Rows(w) - 1) * 10 * S;
            int Cols(float w) => Math.Max(1, (int)((w + 10 * S) / (208 * S)));
            int Rows(float w) => (Children.Count + Cols(w) - 1) / Cols(w);
            public void Layout(RectangleF r)
            {
                Bounds = r; int c = Cols(r.Width); float gap = 10 * S, w = Math.Min(250 * S, (r.Width - gap * (c - 1)) / c);
                for (int i = 0; i < Children.Count; i++) Children[i].Bounds = new RectangleF(r.X + i % c * (w + gap), r.Y + i / c * (60 * S + gap), w, 60 * S);
            }
        }

        public static string Summary(AppController c, GameSetup g)
        {
            var l = new List<string>();
            if (g.Filter == "off") l.Add("no filter"); else if (c.Find(g.Filter) is Profile p) l.Add(p.Name);
            if (g.Crosshair == "off") l.Add("no crosshair"); else if (g.Crosshair.Length > 0) l.Add(c.Cross.NameById(g.Crosshair));
            if (g.HasSize) l.Add(g.Width + " × " + g.Height);
            if (g.Power == GameChoice.On) l.Add("full power");
            if (g.Stats == GameChoice.On) l.Add("stats");
            if (g.Quiet) l.Add("others quiet");
            return l.Count == 0 ? "Uses your normal filter and crosshair." : string.Join(", ", l) + ".";
        }

        public static void Play(string program)
        {
            var c = Ui.Form.Ctl;
            Ui.Form.ShowToast(c.Runs.Play(program) ? "Starting " + GameWatch.Pretty(program) : "Couldn't start " + GameWatch.Pretty(program));
        }

        GameSetup G => Ctl.Runs.SetupFor(open);
        void Edit(Action<GameSetup> change) { var g = G; change(g); Ctl.SetupEdited(g); Ctl.SaveSoon(); Ui.Invalidate(); }
        List<ScreenMode> modes;
        List<ScreenMode> Modes { get { if (modes == null) try { modes = Ctl.Screens.Sys.Modes(Ctl.Screens.Sys.DeviceOf(IntPtr.Zero)); } catch { modes = new List<ScreenMode>(); } return modes; } }

        protected override void BuildCards()
        {
            var games = Ctl.Settings.Games;
            if (!GameWatch.Matches(games, open)) open = Ctl.Runs.Running.Length > 0 && GameWatch.Matches(games, Ctl.Runs.Running) ? Ctl.Runs.Running : games.FirstOrDefault() ?? "";
            var shelf = new Shelf();
            foreach (var x in games) { var n = x; shelf.Add(new GameChip { Program = n, On = () => open == n, Pick = () => { open = n; Rebuild(); } }); }
            Button add = null;
            add = shelf.Add(new Button { Text = "Add a game", Icon = Icons.Plus, IconSize = 15, Style = BtnStyle.Subtle, Radius = 14, OnClick = () => Ui.Form.GameMenu(new PointF(add.Bounds.X, add.Bounds.Bottom + 4 * S), () => { open = Ctl.Settings.Games.LastOrDefault() ?? ""; Rebuild(); }) });
            SetTop(shelf, shelf.Measure, shelf.Layout);
            if (open.Length == 0) return;
            string name = GameWatch.Pretty(open);

            var look = Card(0, name, "On your screen", Icons.Monitor, Theme.Accent);
            look.AddRow(new ControlRow("Filter", () => "Put on while " + name + " is in front.", Picker(() => G.Filter.Length == 0 ? "As usual" : G.Filter == "off" ? "None" : Ctl.Find(G.Filter)?.Name ?? "As usual", () =>
                new (string, bool, Action)[] { ("As usual", G.Filter == "", () => Edit(g => g.Filter = "")), ("None", G.Filter == "off", () => Edit(g => g.Filter = "off")), ("-", false, null) }
                .Concat(Ctl.AllProfiles().Select(p => (p.Name, G.Filter == p.Id, (Action)(() => Edit(g => g.Filter = p.Id)))))), 176, 38));
            look.AddRow(new ControlRow("Crosshair", () => "Any saved crosshair, or the one you're using now.", Picker(() => G.Crosshair.Length == 0 ? "As usual" : G.Crosshair == "off" ? "None" : Ctl.Cross.NameById(G.Crosshair), CrosshairChoices), 176, 38));
            look.AddRow(new ControlRow("Resolution", SizeNote, Picker(() => G.HasSize ? G.Width + " × " + G.Height : "As usual", SizeChoices), 176, 38));
            look.AddRow(new ControlRow("Try the resolution", () => "Shows it for 10 seconds, then goes back.", new Button { Text = "Try it", Icon = Icons.Stretch, IconSize = 16, Style = BtnStyle.Secondary, EnabledWhen = () => G.HasSize && Ctl.Runs.Running.Length == 0, OnClick = TrySize }, 110, 38));
            look.FooterNote = () => "In exclusive fullscreen the game picks its own resolution, so choose the same one in its settings. Borderless and windowed follow this one. If the picture has black bars, set scaling to Full-screen in the NVIDIA or AMD panel.";

            var run = Card(1, name, "While it runs", Icons.Bolt, Theme.Blue);
            Segmented Choice(Func<GameChoice> get, Action<GameChoice> set) => new Segmented { Options = new[] { "As usual", "On", "Off" }, Get = () => (int)get(), Set = i => set((GameChoice)i) };
            run.AddRow(new ControlRow("Full power", () => "The High performance power plan.", Choice(() => G.Power, v => Edit(g => g.Power = v)), 210));
            run.AddRow(new ControlRow("Stats overlay", () => "FPS, ping and temperatures.", Choice(() => G.Stats, v => Edit(g => g.Stats = v)), 210));
            run.AddRow(SwitchRow("Turn other apps down", () => "Music, browser and chat go quiet until you're done.", () => G.Quiet, v => Edit(g => g.Quiet = v)));

            var act = Card(1, name, "Play and share", Icons.Play, Theme.Green);
            act.AddRow(new ControlRow("Play", () => GameLauncher.CommandFor(G) is string cmd ? (cmd.StartsWith("steam:", StringComparison.Ordinal) ? "Opens through Steam, at the right resolution from the start." : G.Path) : "Open it once yourself and it can be started from here.",
                new Button { Text = "Play", Icon = Icons.Play, IconSize = 14, Style = BtnStyle.Primary, EnabledWhen = () => Ctl.Runs.Running.Length == 0 && GameLauncher.CommandFor(G) != null, OnClick = () => Play(open) }, 110, 38));
            act.AddRow(new ControlRow("Share this setup", () => "One code with the filter and crosshair in it.", new Button { Text = "Copy code", Style = BtnStyle.Secondary, EnabledWhen = () => !G.Empty, OnClick = () => Ui.Form.CopyPack(Pack.ForGame(Ctl, G)) }, 110, 38));
            act.AddRow(new ControlRow("Remove " + name, () => "Takes it off the list. The game itself isn't touched.", new Button { Text = "Remove", Style = BtnStyle.Ghost, OnClick = () => { string n = open; Ui.Form.Confirm("Remove " + name + "?", "Its setup goes with it.", "Remove", () => { Ctl.RemoveGame(n); open = ""; Rebuild(); }, true); } }, 110, 38));
        }

        string SizeNote()
        {
            if (!G.HasSize) return "Lower or stretched while you play, back to normal after.";
            string shape = new ScreenMode(G.Width, G.Height, 0).Shape; var now = Modes.FirstOrDefault();
            bool stretch = now != null && Math.Abs(now.W / (double)now.H - G.Width / (double)G.Height) > 0.05;
            return (shape.Length > 0 ? shape + ". " : "") + (stretch ? "Stretched to fill the screen." : "Same shape as your screen.");
        }

        IEnumerable<(string, bool, Action)> SizeChoices()
        {
            yield return ("As usual", !G.HasSize, () => Edit(g => g.Width = g.Height = 0));
            yield return ("-", false, null);
            foreach (var m in Modes.Take(28)) yield return (m.Name + (m.Shape.Length > 0 ? "   " + m.Shape : "") + (m.Hz > 1 ? "   " + m.Hz + " Hz" : ""), G.Width == m.W && G.Height == m.H, () => Edit(g => { g.Width = m.W; g.Height = m.H; }));
            if (!Modes.Any(m => m.W == 1440 && m.H == 1080)) { yield return ("-", false, null); yield return ("Not listed? Add it as a custom resolution in the NVIDIA panel", false, null); }
        }

        IEnumerable<(string, bool, Action)> CrosshairChoices()
        {
            yield return ("As usual", G.Crosshair == "", () => Edit(g => g.Crosshair = ""));
            yield return ("None", G.Crosshair == "off", () => Edit(g => g.Crosshair = "off"));
            yield return ("-", false, null);
            var c = Ctl.Settings.Crosshair;
            if (c.Picked) yield return ("The one I'm using: " + c.Name, G.Crosshair == c.From && c.From.Length > 0, () =>
            {
                string id = Ctl.Cross.ById(c.From) != null ? c.From : Ctl.Cross.AddMade(Ctl.Cross.Current, c.Name).Id;
                Edit(g => g.Crosshair = id);
            });
            foreach (var s in Ctl.Cross.Made.Concat(Ctl.Cross.Saved).Take(24)) yield return (s.Name, G.Crosshair == s.Id, () => Edit(g => g.Crosshair = s.Id));
        }

        void TrySize()
        {
            var g = G;
            if (!Ctl.Screens.Apply(g.Width, g.Height, IntPtr.Zero)) { Ui.Form.ShowToast("Your monitor didn't accept that size"); return; }
            Ui.Form.OpenDialog(new KeepDialog(g.Width + " × " + g.Height, "This is how it looks. It's only used while you play.", 10, k => Ctl.Screens.Restore()) { OkText = "Looks good" });
        }

        string shape = "";
        public override void Refreshed()
        {
            string s = string.Join(",", Ctl.Settings.Games);
            if (s != shape) { bool first = shape.Length == 0; shape = s; if (!first) Rebuild(); }
        }
        public override void Left() { modes = null; }
    }

    // ================================================================== stats overlay

    public sealed class StatsPage : FlowPage
    {
        public StatsPage() { Title = "Stats overlay"; Subtitle = "FPS, ping and temperatures in a corner of the screen, over any game in borderless or windowed mode."; Split = 0.44f; }
        static StatsSettings T => Ctl.Settings.Stats;
        static readonly StatValues Sample = new StatValues { Fps = 143, Cpu = 0.41, Gpu = 0.96, GpuTemp = 68, Memory = 0.62, Ping = 34, Session = new TimeSpan(1, 12, 0), Clock = new DateTime(2026, 12, 22, 20, 41, 0) };

        sealed class Stage : Widget
        {
            Bitmap pic, back; string key = "";
            public void Drop() { pic?.Dispose(); back?.Dispose(); pic = back = null; key = ""; }
            protected override void PaintSelf(Graphics g)
            {
                var r = Bounds;
                var st = g.Save();
                using (var clip = Theme.Round(r, 18 * S)) g.SetClip(clip, CombineMode.Intersect);
                int bw = (int)Math.Ceiling(r.Width), bh = (int)Math.Ceiling(r.Height);
                if (back == null || back.Width != bw || back.Height != bh)
                {
                    back?.Dispose(); back = new Bitmap(bw, bh, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                    using (var bg = Graphics.FromImage(back)) { bg.InterpolationMode = InterpolationMode.HighQualityBicubic; Scene.DrawCover(bg, Scene.PreviewPicture(Ctl.OnScreen, Presets.All[0]), new RectangleF(0, 0, bw, bh), 0.5f, 0.5f); }
                }
                g.DrawImage(back, (int)r.X, (int)r.Y, bw, bh);
                var s = T;
                string k = string.Join(",", s.Show) + s.Corner + s.Line + s.Size + "," + s.Back + s.Colors + Theme.Scale + Theme.Accent.ToArgb();
                if (k != key || pic == null) { pic?.Dispose(); pic = StatsOverlay.Render(s, Sample); key = k; }
                float m = 14 * S, x = s.Corner % 2 == 0 ? r.X + m : r.Right - m - pic.Width, y = s.Corner < 2 ? r.Y + m : r.Bottom - m - pic.Height;
                if (s.Show.Count > 0) g.DrawImage(pic, (int)x, (int)y, pic.Width, pic.Height);
                g.Restore(st);
                Theme.StrokeRound(g, r, 18 * S, Theme.White(30), Math.Max(1, S));
            }
        }
        Stage stage;

        void Edited() { Ctl.StatsEdited(); Ui.Invalidate(); }

        protected override void BuildCards()
        {
            stage?.Drop();
            stage = SetTop(new Stage(), w => Math.Max(230 * S, 24 * S * (T.Line ? 1 : Math.Max(1, T.Show.Count)) * T.Size / 100f + 60 * S), r => stage.Bounds = r);

            var on = Card(0, "Overlay", "When it shows", Icons.Pulse, Theme.Accent);
            on.AddRow(SwitchRow("Stats overlay", () => "Updates once a second and uses next to nothing.", () => T.On, v => Ctl.SetStats(v)));
            on.AddRow(SwitchRow("Only while you play", () => "Hidden on the desktop.", () => T.OnlyInGame, v => { T.OnlyInGame = v; Edited(); }));
            on.AddRow(new ControlRow("Show / hide key", () => T.Used ? "Works while you play." : "Starts working once you've switched the overlay on.", new KeyBindButton { Get = () => T.ToggleKey, Set = k => Ctl.SetGlobalKey("stats", k) }, 170, 38));

            var look = Card(0, "Look", "How it looks", Icons.Brush, Theme.Blue);
            look.AddRow(new ChoiceRow("Corner", 4, 34, 4, i => new[] { "Top left", "Top right", "Bottom left", "Bottom right" }[i], i => T.Corner == i, i => { T.Corner = i; Edited(); }));
            look.AddRow(new ChoiceRow("Shape", 2, 34, 2, i => i == 0 ? "List" : "One line", i => T.Line == (i == 1), i => { T.Line = i == 1; Edited(); Relayout(); }));
            look.AddRow(new SliderRow("Size", 70, 200, 100, 5, () => T.Size, v => { T.Size = (int)v; Edited(); }, v => Math.Round(v) + "%", SliderLook.Accent));
            look.AddRow(new SliderRow("Background", 0, 100, 65, 5, () => T.Back, v => { T.Back = (int)v; Edited(); }, v => Math.Round(v) + "%", SliderLook.Accent));
            look.AddRow(SwitchRow("Warning colors", () => "Numbers turn amber or red when something's wrong.", () => T.Colors, v => { T.Colors = v; Edited(); }));

            var what = Card(1, "Numbers", "What it shows", Icons.Gauge, Theme.Green);
            foreach (StatKind k in Enum.GetValues(typeof(StatKind)))
            {
                var kind = k;
                what.AddRow(SwitchRow(StatValues.NameOf(k), DescOf(k), () => T.Shows(kind), v =>
                {
                    T.Show.RemoveAll(s => s == kind.ToString()); if (v) T.Show.Add(kind.ToString());
                    T.Show = T.Show.OrderBy(s => (int)Enum.Parse(typeof(StatKind), s)).ToList(); // always in the same order
                    Edited(); Relayout();
                }));
                if (k == StatKind.Fps && Native.IsWindows ? !FpsMeter.Allowed || asked : k == StatKind.Fps)
                    what.AddRow(new ControlRow("Allow the FPS counter", () => asked ? "Done. Sign out of Windows and back in once, and FPS works." : "Windows only lets some users read frame times. This adds you to its \"Performance Log Users\" group. Windows asks you to confirm.",
                        new Button { TextFn = () => asked ? "Done" : "Allow", Style = BtnStyle.Primary, EnabledWhen = () => !asked, OnClick = Allow }, 90, 38));
                if (k == StatKind.Ping)
                    what.AddRow(new ControlRow("Ping to", () => "One of your Rust servers, or the internet in general.", Picker(() => Ctl.Settings.Rust.Servers.FirstOrDefault(s => s.Address == T.PingTo)?.Name ?? "The internet", () =>
                        new (string, bool, Action)[] { ("The internet", T.PingTo == "", () => { T.PingTo = ""; Edited(); }) }.Concat(Ctl.Settings.Rust.Servers.Select(s => (s.Name, T.PingTo == s.Address, (Action)(() => { T.PingTo = s.Address; Edited(); }))))), 176, 38));
            }
            what.FooterNote = () => "It's a window on top of the game, like the crosshair. FPS comes from Windows' own graphics log, so nothing is put into the game. It counts DirectX games like Rust.";
        }
        static bool asked;

        void Allow()
        {
            BoostPage.Work(() => { bool ok = FpsMeter.Grant(true); return () => { if (ok) asked = true; Ui.Form.ShowToast(ok ? "Sign out and back in to finish" : "Not allowed, nothing changed"); Relayout(); }; });
        }

        static Func<string> DescOf(StatKind k)
        {
            switch (k)
            {
                case StatKind.Fps: return () => "Frames the game shows each second.";
                case StatKind.Gpu: return () => "How busy the graphics card is. Near 100% is normal in games.";
                case StatKind.GpuTemp: return () => "NVIDIA cards only.";
                case StatKind.Session: return () => "Since the game opened.";
                default: return null;
            }
        }
        public override void Release() { stage?.Drop(); }
    }

    // ================================================================== sound

    /// <summary>One app in the mixer: name, volume, mute, and "stays loud in quiet mode".</summary>
    public sealed class SoundRow : Row
    {
        readonly Func<SoundApp> get; readonly Slider slider; readonly Button mute, keep;

        public SoundRow(Func<SoundApp> app, Mixer mix, Func<bool> kept, Action toggleKeep)
        {
            get = app; H = 62;
            slider = Add(new Slider { Min = 0, Max = 100, Default = 100, FillFrom = 0, Step = 1, Get = () => get() is SoundApp a ? Math.Round(a.Volume * 100) : 0, Set = v => { var a = get(); if (a != null) mix.SetVolume(a, v / 100); }, Look = SliderLook.Accent, Format = v => Math.Round(v) + "%" });
            mute = Add(new Button { Icon = Icons.Speaker, Style = BtnStyle.Ghost, IconSize = 18, Radius = 9, OnClick = () => { var a = get(); if (a != null) mix.SetMute(a, !a.Muted); Ui.Invalidate(); } });
            if (kept != null) keep = Add(new Button { Icon = Icons.Shield, Style = BtnStyle.Ghost, IconSize = 17, Radius = 9, Hint = "Stays loud in quiet mode", OnClick = toggleKeep, SelectedWhen = kept });
            if (keep != null) keep.IconColorFn = () => kept() ? Theme.Accent : Theme.TextDim;
        }

        public override void Layout(RectangleF r)
        {
            Bounds = r; float b = 34 * S, y = r.Y + (r.Height - b) / 2, x = r.Right;
            if (keep != null) { keep.Bounds = new RectangleF(x - b, y, b, b); x -= b + 2 * S; }
            mute.Bounds = new RectangleF(x - b, y, b, b); x -= b + 58 * S;
            float nw = Math.Min(190 * S, r.Width * 0.3f);
            slider.Bounds = new RectangleF(r.X + nw, r.Y + (r.Height - 28 * S) / 2, x - r.X - nw, 28 * S);
        }

        protected override void PaintSelf(Graphics g)
        {
            var a = get(); if (a == null) return;
            mute.Icon = a.Muted ? (Icons.Drawer)Icons.Mute : Icons.Speaker;
            mute.IconColorFn = () => a.Muted ? Theme.Red : Theme.TextMuted;
            float w = slider.Bounds.X - Bounds.X - 14 * S;
            Theme.Txt(g, a.Title, Theme.F(14), Theme.Text, new RectangleF(Bounds.X, Bounds.Y + 11 * S, w, 21 * S));
            Theme.Txt(g, a.Muted ? "Muted" : keep == null && a.Program.Length == 0 ? "Master volume" : a.Active ? "Playing" : "Silent", Theme.F(12), a.Active && !a.Muted ? Theme.Accent : Theme.TextDim, new RectangleF(Bounds.X, Bounds.Y + 31 * S, w, 18 * S));
            Theme.Txt(g, Math.Round(a.Volume * 100) + "%", Theme.F(13, semibold: true), Theme.TextMuted, new RectangleF(slider.Bounds.Right, Bounds.Y, mute.Bounds.X - slider.Bounds.Right - 6 * S, Bounds.Height), Theme.H.Right);
        }
        public bool Dragging => Ui.Pressed == slider;
    }

    public sealed class SoundPage : FlowPage
    {
        readonly Timer timer = new Timer { Interval = 1500 };
        List<SoundApp> apps; SoundApp all; readonly List<SoundRow> rows = new List<SoundRow>();
        SoundSettings T => Ctl.Settings.Sound;

        public SoundPage() { Title = "Sound"; Subtitle = "A volume for every app, and one key that turns everything but your game down."; Split = 0.6f; timer.Tick += (s, e) => Tick(); }

        void Tick()
        {
            if (!Showing(PageId.Sound)) { timer.Stop(); return; }
            if (rows.Any(r => r.Dragging)) return;
            Read(); Ui.Invalidate();
        }

        void Read()
        {
            string was = Shape(apps);
            apps = Ctl.Sound.Sys.Apps();
            all = new SoundApp { Title = "Everything", Volume = Math.Max(0, Ctl.Sound.Sys.Master), Muted = Ctl.Sound.Sys.MasterMute, Active = true };
            if (Shape(apps) != was) Rebuild();
        }
        static string Shape(List<SoundApp> l) => l == null ? "none" : string.Join(",", l.Select(a => a.Program));

        /// <summary>The master volume, dressed up as an app so it can use the same row.</summary>
        sealed class MasterSound : ISoundSystem
        {
            public ISoundSystem S; public List<SoundApp> Apps() => null; public void SetVolume(string k, double v) => S.Master = v; public void SetMute(string k, bool m) => S.MasterMute = m;
            public double Master { get; set; } public bool MasterMute { get; set; } public double VolumeOf(string k) => S.Master;
        }

        protected override void BuildCards()
        {
            rows.Clear();
            if (apps == null) { apps = Ctl.Sound.Sys.Apps(); all = new SoundApp { Title = "Everything", Volume = Math.Max(0, Ctl.Sound.Sys.Master), Muted = Ctl.Sound.Sys.MasterMute, Active = true }; }
            all.Keys.Clear(); all.Keys.Add("master");
            var mix = Card(0, "Mixer", "Volumes", Icons.Speaker, Theme.Accent);
            var master = new Mixer(new AppSettings(), new MasterSound { S = Ctl.Sound.Sys }, () => { });
            rows.Add(mix.AddRow(new SoundRow(() => all, master, null, null)));
            foreach (var a in apps ?? new List<SoundApp>())
            {
                string p = a.Program; bool sys = a.System;
                rows.Add(mix.AddRow(new SoundRow(() => apps?.FirstOrDefault(x => x.Program == p), Ctl.Sound, sys || GameWatch.Matches(Ctl.Settings.Games, p) ? null : (Func<bool>)(() => GameWatch.Matches(T.Keep, p)), () =>
                {
                    if (T.Keep.RemoveAll(k => string.Equals(k, p, StringComparison.OrdinalIgnoreCase)) == 0) T.Keep.Add(p);
                    Ctl.Sound.Relevel(); Ctl.SaveSoon(); Read(); Ui.Invalidate();
                })));
            }
            mix.FooterNote = () => apps == null ? "Windows' sound couldn't be read." : apps.Count == 0 ? "Apps show up here once they play something." : "These are Windows' own volumes, so they stay how you set them.";

            var q = Card(1, "Quiet", "Just the game", Icons.Mute, Theme.Blue);
            q.AddRow(SwitchRow("Turn other apps down", () => Ctl.QuietNow ? (Ctl.Sound.Loud.Length > 0 && GameWatch.Matches(Ctl.Settings.Games, Ctl.Sound.Loud) ? "Only " + GameWatch.Pretty(Ctl.Sound.Loud) + " is at full volume." : "Your games stay at full volume.") : "Everything except your games.", () => Ctl.QuietNow, v => { Ctl.SetQuiet(v); Read(); }));
            q.AddRow(new SliderRow("Down to", 0, 90, 20, 5, () => T.QuietLevel, v => { T.QuietLevel = (int)v; Ctl.Sound.Relevel(); Ctl.SaveSoon(); Ui.Invalidate(); }, v => v < 1 ? "Silent" : Math.Round(v) + "%", SliderLook.Accent));
            q.AddRow(new ControlRow("Key", () => T.Used ? "Works while you play." : "Starts working once you've used quiet mode here.", new KeyBindButton { Get = () => T.QuietKey, Set = k => Ctl.SetGlobalKey("quiet", k) }, 160, 38));
            q.FooterNote = () => "Press the shield next to an app, like Discord, to keep it loud. Volumes go back to how they were when you turn this off, when you quit, or the next time " + AppInfo.Name + " starts. To do it automatically, switch it on for a game on the Games page.";
        }

        public override void Paint(Graphics g) { if (!timer.Enabled && Native.IsWindows) { timer.Start(); } base.Paint(g); }
        public override void Refreshed() { if (Ui.Form.Current == PageId.Sound && !rows.Any(r => r.Dragging)) Read(); }
        public override void Left() { timer.Stop(); }
        public override void Release() { timer.Dispose(); }
    }
}
