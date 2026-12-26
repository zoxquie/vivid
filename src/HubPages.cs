using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace Vivid
{
    // ================================================================== home

    /// <summary>One thing with its switch. A press anywhere else on the tile opens its page.</summary>
    public sealed class HubTile : Widget
    {
        public Icons.Drawer Icon; public string Name; public Func<string> State; public Func<bool> On; public Action Flip, Open; public string Hint; readonly Switch sw;
        /// <summary>Small to look at, but it takes presses around it too.</summary>
        sealed class Switch : Toggle { public override Widget HitTest(PointF p) => Visible && RectangleF.Inflate(Bounds, 11 * S, 13 * S).Contains(p) ? this : null; }
        public HubTile(Func<bool> can) { sw = Add(new Switch { Get = () => On(), Set = v => Flip(), EnabledWhen = can }); }
        public override bool Interactive => true;
        public override string Tooltip => Hint;
        public override void Click() => Open();
        /// <summary>Narrow tiles keep less room around things.</summary>
        float Pad => (Bounds.Width < 112 * S ? 11 : 16) * S;
        public void Layout(RectangleF r) { Bounds = r; bool slim = r.Width < 112 * S; float w = (slim ? 34 : 40) * S, h = (slim ? 19 : 22) * S; sw.Bounds = new RectangleF(r.Right - Pad - w, r.Y + 16 * S + (22 * S - h) / 2, w, h); }
        protected override string CacheKey() => RenderCache.Key("hub", Name, State(), Q(Anim.To(this, "on", On() ? 1 : 0, 12f)), Q(HoverT), Bounds.Width, Bounds.Height, Theme.Accent);
        protected override float CachePad => 2 * S;
        protected override void PaintSelf(Graphics g)
        {
            float t = Anim.To(this, "on", On() ? 1 : 0, 12f), h = HoverT; var r = Bounds;
            Theme.FillRound(g, r, 16 * S, Theme.Surface);
            if (t > 0) using (var b = Theme.Gradient(r, Theme.WithAlpha(Theme.Accent, (int)(62 * t)), Theme.WithAlpha(Theme.Accent, (int)(14 * t)), 60f)) Theme.FillRound(g, r, 16 * S, b);
            if (h > 0) Theme.FillRound(g, r, 16 * S, Theme.White((int)(9 * h)));
            Theme.StrokeRound(g, r, 16 * S, Theme.Mix(Theme.WithAlpha(Theme.Border, 255), Theme.Accent, t * 0.75f), Math.Max(1, S));
            float ic = 22 * S, p = Pad;
            Icon(g, new RectangleF(r.X + p, r.Y + 16 * S, ic, ic), Theme.Mix(Theme.TextMuted, Theme.AccentLight, t));
            Theme.Txt(g, Name, Theme.F(14, semibold: true), Theme.Text, new RectangleF(r.X + p, r.Bottom - 48 * S, r.Width - 2 * p, 20 * S));
            Theme.Txt(g, State(), Theme.F(12), Theme.Mix(Theme.TextMuted, Theme.AccentLight, t * 0.6f), new RectangleF(r.X + p, r.Bottom - 29 * S, r.Width - 2 * p, 18 * S));
        }
    }

    public sealed class HomeTop : Widget
    {
        static AppController Ctl => Ui.Form.Ctl;
        readonly HomePage page;
        readonly Button ready, play, all; readonly ShelfGame game;
        /// <summary>What you played before that, as covers.</summary>
        readonly List<LibraryPage.Tile> covers = new List<LibraryPage.Tile>();
        readonly List<HubTile> tiles = new List<HubTile>();

        public HomeTop(HomePage p)
        {
            page = p;
            ready = Add(new Button { Text = "Game ready", Icon = Icons.Bolt, IconSize = 16, Style = BtnStyle.Primary, Hint = "Turns on your filter, crosshair and boost, and checks the PC", OnClick = () => { Ctl.GameReady(); var d = new ReadyDialog(page.MainGame); Ui.Form.OpenDialog(d); d.Look(); } });
            game = LibraryPage.Latest; ready.Style = game != null && !LibraryPage.Running(game) ? BtnStyle.Secondary : BtnStyle.Primary;
            play = Add(new Button { TextFn = () => "Play " + (game != null ? "" : GameWatch.Pretty(page.MainGame)), Icon = Icons.Play, IconSize = 15, Style = game != null ? BtnStyle.Primary : BtnStyle.Secondary, OnClick = () => { if (game != null) LibraryPage.Start(game.Game); else GamesPage.Play(page.MainGame); } });
            foreach (var x in (LibraryPage.Games ?? new List<ShelfGame>()).Where(x => x != game).Take(12)) { var y = x; covers.Add(Add(new LibraryPage.Tile(y, at => LibraryPage.Menu(y, at, () => LibraryPage.Read(page.Rebuild))))); }
            if (covers.Count > 0) all = Add(new Button { Text = "Whole library", Style = BtnStyle.Link, OnClick = () => Ui.Form.ShowPage(PageId.Library) });
            foreach (var id in Ctl.Settings.Look.Tiles?.ToArray() ?? Usual) { var t = Make(id); if (t != null) tiles.Add(Add(t)); }
        }

        public static readonly string[] Usual = { "Filters", "Crosshair", "Clips", "Screen", "Stats", "Quiet", "Power" };
        public static readonly string[] TileIds = { "Filters", "Crosshair", "Screen", "Stats", "Quiet", "Power", "Mute", "Mic", "Quick", "Record", "Clips", "Bass" };
        public static string TileName(string id) { switch (id) { case "Screen": return "Resolution"; case "Stats": return "Stats overlay"; case "Quiet": return "Quiet others"; case "Power": return "Full power"; case "Mute": return "All sound"; case "Mic": return "Microphone"; case "Quick": return "Quick menu"; case "Bass": return "Bass boost"; case "Record": return "Recording"; default: return id; } }

        static HubTile Make(string id)
        {
            var s = Ctl.Settings; HubTile T(Icons.Drawer icon, Func<string> state, Func<bool> on, Action flip, string hint, PageId page, string group = "", string row = "", Func<bool> can = null) => new HubTile(can) { Name = TileName(id), Icon = icon, State = state, On = on, Flip = flip, Hint = hint, Open = () => { if (row.Length == 0) Ui.Form.ShowPage(page); else Finder.Open(new Finder.Hit { Page = page, Group = group, Row = row }); } };
            var snd = Ctl.Sound.Sys;
            switch (id)
            {
                case "Filters": return T(Icons.Sliders, () => Ctl.FilterShowing ? Ctl.OnScreen.Name : Ctl.Waiting ? "Waiting for " + Ctl.GameNames : "Off", () => Ctl.FilterSwitch, () => Ctl.SetFiltersOn(!Ctl.FilterSwitch), "Your screen filter", PageId.Filters);
                case "Crosshair": return T(Icons.Crosshair, () => Ctl.CrosshairSwitch ? Ctl.Cross.ShownName : s.Crosshair.Picked ? "Off" : "Pick one first", () => Ctl.CrosshairSwitch, () => { if (!s.Crosshair.Picked && !Ctl.Runs.OwnCrosshair) Ui.Form.ShowPage(PageId.Crosshair); else Ctl.Cross.SetOn(!Ctl.CrosshairSwitch); }, "The crosshair over your game", PageId.Crosshair);
                case "Screen": return T(Icons.Stretch, () => Ctl.Screens.Busy ? "Switching" : Ctl.Screens.Wanted != null ? Ctl.Screens.Wanted.Name : s.Screen.Picked ? "Normal" : "Pick one first", () => Ctl.Screens.Wanted != null, () => { if (!s.Screen.Picked && Ctl.Screens.Wanted == null) Ui.Form.ShowPage(PageId.Screen); else if (Ctl.Screens.Wanted != null) ResolutionPage.SwitchTo(null, null); else ResolutionPage.SwitchTo(new ScreenMode(s.Screen.W, s.Screen.H, s.Screen.Hz), ResolutionPage.Device(Ctl)); }, "The resolution picked on the Resolution page", PageId.Screen);
                case "Stats": return T(Icons.Pulse, () => !Ctl.StatsSwitch ? "Off" : s.Stats.OnlyInGame ? "On while you play" : "On", () => Ctl.StatsSwitch, () => Ctl.SetStats(!Ctl.StatsSwitch), "FPS, ping and temperatures in a corner", PageId.Stats);
                case "Quiet": return T(Icons.Speaker, () => Ctl.QuietNow ? "Only your game" : "Off", () => Ctl.QuietNow, () => Ctl.SetQuiet(!Ctl.QuietNow), "Turns every other app down", PageId.Sound, "Quiet", "Turn other apps down");
                case "Power": return T(Icons.Gauge, () => Ctl.Boost.PowerBlocked != null ? "Not on this PC" : s.BoostPower ? "On while you play" : Ctl.Runs.Power == GameChoice.On ? "On for " + GameWatch.Pretty(Ctl.Runs.Running) : "Off", () => (s.BoostPower || Ctl.Runs.Power == GameChoice.On) && Ctl.Boost.PowerBlocked == null, () => { if (Ctl.Boost.PowerBlocked == null) Ctl.SetBoostPower(!s.BoostPower); }, "High performance power plan in game", PageId.Boost, "Tuning", "Full power while you play", () => Ctl.Boost.PowerBlocked == null);
                case "Mute": { bool m = snd.MasterMute; return T(Icons.Speaker, () => m ? "Muted" : "On", () => !m, () => { m = !m; snd.MasterMute = m; Ui.Invalidate(); }, "Sound of the whole PC", PageId.Sound); }
                case "Mic": { bool m = snd.MicMute, has = snd.Mic >= 0; return T(Icons.Mic, () => !has ? "None found" : m ? "Muted" : "On", () => has && !m, () => { if (!has) return; m = !m; snd.MicMute = m; Ui.Invalidate(); }, "Your microphone, in every app", PageId.Sound, "Devices", "Microphone", () => has); }
                case "Quick": return T(Icons.List, () => s.Quick.On ? s.Quick.Key.IsEmpty ? "No key yet" : s.Quick.Key.ToString() : "Off", () => s.Quick.On, () => { s.Quick.On = !s.Quick.On; Ctl.RegisterHotkeys(); Ctl.SaveSoon(); Ui.Invalidate(); }, "The panel over your game", PageId.Quick);
                case "Clips": return T(Icons.Film, () => !s.Clips.On ? "Off" : Ctl.Clips.Trouble.Length > 0 ? "Can't record" : Ctl.Clips.Recording ? "Recording" : "On while you play", () => s.Clips.On, () => { s.Clips.On = !s.Clips.On; if (s.Clips.On && !s.Clips.Used) { s.Clips.Used = true; Ctl.RegisterHotkeys(); } Ctl.Clips.Sync(); Ctl.SaveSoon(); Ui.Invalidate(); }, "Keeps the last seconds of your game ready to save", PageId.Clips);
                case "Record": return T(Icons.Clock, () => s.Record ? "Notes how games run" : "Off", () => s.Record, () => Ctl.SetRecord(!s.Record), "Notes your FPS and playtime for the History page", PageId.History);
                case "Bass": return T(Icons.Pulse, () => Ctl.Bass.Wanted ? Ctl.Bass.Trouble.Length > 0 ? "Not working" : "+" + s.Bass.Gain.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " dB" : s.Bass.On ? "On while you play" : "Off", () => s.Bass.On, () => { Ctl.Bass.Toggle(!s.Bass.On); Ui.Invalidate(); }, "More punch for everything you hear", PageId.Sound, "Bass boost", "How much");
                default: return null;
            }
        }

        const float HeroH = 196, TileH = 104, Gap = 14, Between = 12;
        /// <summary>One line when they fit, otherwise lines of the same length.</summary>
        int Across(float w) { int most = Math.Max(1, (int)((w + Between * S) / ((104 + Between) * S))), lines = (tiles.Count + most - 1) / most; return lines == 0 ? 1 : (tiles.Count + lines - 1) / lines; }
        float TilesH(float w) { int n = tiles.Count == 0 ? 0 : (tiles.Count + Across(w) - 1) / Across(w); return n == 0 ? 0 : (16 + n * TileH + (n - 1) * Between) * S; }
        static int Cols(float w) => Math.Max(4, (int)((w + Gap * S) / ((122 + Gap) * S))); static float Wide(float w) => (w - Gap * S * (Cols(w) - 1)) / Cols(w);
        public float Measure(float w) => HeroH * S + TilesH(w) + (covers.Count == 0 ? 0 : 52 * S + Wide(w) * 1.5f + 46 * S);

        public void Layout(RectangleF r)
        {
            Bounds = r;
            float y = r.Y + (HeroH - 24 - 42) * S, x = r.X + 28 * S; bool on = Ctl.Runs.Running.Length > 0;
            play.Visible = !on && (game != null || page.MainGame.Length > 0 && GameLauncher.CommandFor(Ctl.Runs.SetupFor(page.MainGame)) != null);
            float pw = game != null ? 112 * S : Theme.Measure("Play " + GameWatch.Pretty(page.MainGame), Theme.F(13.5f, true)).Width + 58 * S;
            if (game != null && play.Visible) { play.Bounds = new RectangleF(x, y, pw, 42 * S); x = play.Bounds.Right + 10 * S; }
            ready.Bounds = new RectangleF(x, y, 146 * S, 42 * S); if (game == null) play.Bounds = new RectangleF(ready.Bounds.Right + 10 * S, y, pw, 42 * S);
            if (covers.Count > 0)
            {
                float cy = r.Y + (HeroH + 16) * S + TilesH(r.Width); int n = Cols(r.Width); float cw = Wide(r.Width); all.Bounds = new RectangleF(r.Right - 116 * S, cy + 2 * S, 116 * S, 28 * S);
                for (int i = 0; i < covers.Count; i++) { covers[i].Visible = i < n; covers[i].Bounds = new RectangleF(r.X + i * (cw + Gap * S), cy + 36 * S, cw, cw * 1.5f + 46 * S); }
            }
            float gap = Between * S, ty = r.Y + (HeroH + 16) * S; int cols = Across(r.Width); float w = (r.Width - gap * (cols - 1)) / cols;
            for (int i = 0; i < tiles.Count; i++) tiles[i].Layout(new RectangleF(r.X + i % cols * (w + gap), ty + i / cols * (TileH * S + gap), w, TileH * S));
        }

        protected override void PaintSelf(Graphics g)
        {
            var r = new RectangleF(Bounds.X, Bounds.Y, Bounds.Width, HeroH * S);
            string run = Ctl.Runs.Running; int pw = Math.Max(1, (int)r.Width), ph = Math.Max(1, (int)r.Height); var wide = game == null ? null : Covers.Get("wide|" + game.Key + "|" + pw + "x" + ph, () => Covers.Banner(game, pw, ph));
            if (wide != null) RenderCache.Draw(g, RenderCache.Key("homewide", Scene.IdOf(wide)), RectangleF.Inflate(r, 1, 1), gg =>
            {
                // the game's own picture, dark where the words and the rings are
                using (var path = Theme.Round(r, 20 * S)) { using (var t = new TextureBrush(wide)) { t.TranslateTransform(r.X, r.Y); gg.FillPath(t, path); } using (var b = Theme.Gradient(r, Theme.WithAlpha(Theme.Bg, 238), Theme.WithAlpha(Theme.Bg, 60), 0f)) { b.InterpolationColors = new ColorBlend(4) { Colors = new[] { Theme.WithAlpha(Theme.Bg, 236), Theme.WithAlpha(Theme.Bg, 150), Theme.WithAlpha(Theme.Bg, 90), Theme.WithAlpha(Theme.Bg, 150) }, Positions = new[] { 0f, .42f, .6f, 1f } }; gg.FillPath(b, path); } }
                Theme.StrokeRound(gg, r, 20 * S, Theme.White(30), Math.Max(1, S));
            }, snap: true);
            else RenderCache.Draw(g, RenderCache.Key("homehero", r.Width, r.Height), RectangleF.Inflate(r, 1, 1), gg =>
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
            Theme.Txt(g, run.Length > 0 ? "PLAYING" : game != null ? "JUMP BACK IN" : "NO GAME OPEN", Theme.F(11, semibold: true), run.Length > 0 ? Theme.Green : Theme.TextMuted, new RectangleF(x + 18 * S, r.Y + 26 * S, w, 18 * S));
            Theme.Txt(g, run.Length > 0 ? game != null && LibraryPage.Running(game) ? game.Game.Name : GameWatch.Pretty(run) : game != null ? game.Game.Name : "Ready when you are", Theme.F(26, semibold: true), Theme.Text, new RectangleF(x, r.Y + 46 * S, w, 36 * S));
            string sub = run.Length > 0 ? "For " + Played(DateTime.Now - Ctl.Runs.Since) + (Ctl.Runs.Setup != null && !Ctl.Runs.Setup.Empty ? ", with its own setup on" : "")
                : game != null ? Past(game) : page.MainGame.Length == 0 ? "Add a game to give it its own setup." : "Your setup switches on by itself when the game opens.";
            Theme.Txt(g, sub, Theme.F(13.5f), Theme.TextMuted, new RectangleF(x, r.Y + 83 * S, w, 22 * S));
            if (covers.Count > 0) Theme.Txt(g, "Your games", Theme.F(17, semibold: true), Theme.Text, new RectangleF(Bounds.X + 2 * S, Bounds.Y + (HeroH + 18) * S + TilesH(Bounds.Width), 300 * S, 26 * S));

            var m = page.Meter; float pad = 16 * S, gap = 10 * S, gw = (r.Right - pad - mx - 2 * gap) / 3;
            double mem = m.MemoryTotal == 0 ? -1 : m.MemoryUsed / (double)m.MemoryTotal;
            Gauge(g, new RectangleF(mx, r.Y + pad, gw, r.Height - 2 * pad), "Processor", "", m.Cpu, page.Cpus, m.Cpu > .9);
            Gauge(g, new RectangleF(mx + gw + gap, r.Y + pad, gw, r.Height - 2 * pad), "Graphics", page.Gpu.Temp > 0 ? Math.Round(page.Gpu.Temp) + "°C" : "", page.Gpu.Load, page.Gpus, page.Gpu.Temp > 84);
            Gauge(g, new RectangleF(mx + 2 * (gw + gap), r.Y + pad, gw, r.Height - 2 * pad), "Memory", m.MemoryTotal == 0 ? "" : (m.MemoryUsed / 1073741824.0).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " GB", mem, page.Mems, mem > .9);
        }

        static string Past(ShelfGame x) { string p = ShelfGame.Played(x.Minutes), l = ShelfGame.Since(x.Last, HomePage.Now); return p.Length > 0 && l.Length > 0 ? p + "  ·  last played " + l : p.Length > 0 ? p + " played" : l.Length > 0 ? "Last played " + l : "Not played yet"; }

        /// <summary>A ring with the number in it, its name, and the last minute as a soft line along the bottom.</summary>
        static void Gauge(Graphics g, RectangleF r, string name, string more, double v, List<float> past, bool warn)
        {
            var c = warn ? Theme.Amber : Theme.Accent;
            Theme.FillRound(g, r, 14 * S, Theme.Black(110));
            if (past.Count > 1)
            {
                float lh = 18 * S; var pts = new PointF[past.Count]; for (int i = 0; i < pts.Length; i++) pts[i] = new PointF(r.Right - (pts.Length - 1 - i) * r.Width / (HomePage.Past - 1f), r.Bottom - 3 * S - past[i] * lh);
                var st = g.Save(); using (var clip = Theme.Round(r, 14 * S)) g.SetClip(clip, CombineMode.Intersect);
                using (var b = new LinearGradientBrush(new RectangleF(r.X, r.Bottom - lh - 6 * S, r.Width, lh + 8 * S), Theme.WithAlpha(c, 46), Theme.WithAlpha(c, 4), 90f)) g.FillPolygon(b, pts.Concat(new[] { new PointF(pts[pts.Length - 1].X, r.Bottom), new PointF(pts[0].X, r.Bottom) }).ToArray());
                using (var p = new Pen(Theme.WithAlpha(c, 120), Math.Max(1, 1.3f * S)) { LineJoin = LineJoin.Round }) g.DrawLines(p, pts);
                g.Restore(st);
            }
            Theme.StrokeRound(g, r, 14 * S, Theme.White(16), Math.Max(1, S));
            float d = Math.Min(78 * S, r.Width - 26 * S), w = 6 * S; var ring = new RectangleF(r.X + (r.Width - d) / 2, r.Y + 12 * S, d, d); var inn = RectangleF.Inflate(ring, -w / 2, -w / 2);
            using (var p = new Pen(Theme.White(22), w)) g.DrawEllipse(p, inn);
            if (v > .005) using (var b = new LinearGradientBrush(RectangleF.Inflate(ring, 1, 1), warn ? c : Theme.AccentLight, warn ? c : Theme.SliderEnd, 90f)) using (var p = new Pen(b, w) { StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawArc(p, inn, -90, Math.Max(2, 360 * (float)Math.Min(1, v)));
            Theme.Txt(g, v < 0 ? "–" : Math.Round(v * 100) + "%", Theme.F(18, semibold: true), Theme.Text, ring, Theme.H.Center);
            float ty = ring.Bottom + 7 * S; bool two = more.Length > 0;
            Theme.Txt(g, name, Theme.F(12.5f, semibold: true), Theme.Text, new RectangleF(r.X, ty, r.Width, 17 * S), Theme.H.Center);
            if (two) Theme.Txt(g, more, Theme.F(12), warn ? c : Theme.TextMuted, new RectangleF(r.X, ty + 17 * S, r.Width, 16 * S), Theme.H.Center);
        }
        public RectangleF Meters => new RectangleF(MeterX, Bounds.Y, Bounds.Right - MeterX, HeroH * S);
        float MeterX => Bounds.Right - Math.Min(430 * S, Bounds.Width * 0.44f);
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
        /// <summary>The last minute or so, 0–1, oldest first.</summary>
        public readonly List<float> Cpus = new List<float>(), Gpus = new List<float>(), Mems = new List<float>(); public const int Past = 40;
        readonly Timer timer = new Timer { Interval = 1500 };
        int busy;

        public HomePage() { Title = "Home"; Subtitle = "Everything for your next game in one place."; timer.Tick += (s, e) => Tick(); }

        /// <summary>The one the Play button is for: what you played last, otherwise the first that can be started.</summary>
        public string MainGame => Ctl.History.All.AsEnumerable().Reverse().Take(20).Select(h => h.Game).FirstOrDefault(g => GameWatch.Matches(Ctl.Settings.Games, g) && GameLauncher.CommandFor(Ctl.Runs.SetupFor(g)) != null) ?? Ctl.Settings.Games.FirstOrDefault(g => GameLauncher.CommandFor(Ctl.Runs.SetupFor(g)) != null) ?? Ctl.Settings.Games.FirstOrDefault() ?? "";

        void Tick()
        {
            if (!Showing(PageId.Home)) { timer.Stop(); return; } if (Ui.Form.Rest()) return;
            Meter.Read();
            void Note(List<float> l, double v) { if (v < 0) return; l.Add((float)Math.Min(1, v)); if (l.Count > Past) l.RemoveAt(0); }
            Note(Cpus, Meter.Cpu); Note(Gpus, Gpu.Load); if (Meter.MemoryTotal > 0) Note(Mems, Meter.MemoryUsed / (double)Meter.MemoryTotal);
            if (Native.IsWindows && System.Threading.Interlocked.CompareExchange(ref busy, 1, 0) == 0)
                System.Threading.ThreadPool.QueueUserWorkItem(_ => { try { Gpu.ReadNow(); } finally { busy = 0; } });
            Ui.Form.Invalidate(Rectangle.Ceiling(((HomeTop)Top).Meters));
        }

        protected override void BuildCards()
        {
            Covers.Family = Theme.F(14).Name; var top = SetTop(new HomeTop(this), w => 0, null);
            TopHeight = top.Measure; TopLayout = top.Layout;

            var todo = Ctl.Settings.Todo; if (Ctl.Settings.Welcomed)
            {
                // the same ones until you leave the page, so a line doesn't run away under the mouse
                if (idle == null) idle = Switches.Idle(Ctl).Where(x => !todo.Skip.Contains("idle." + x.Id)).Select(x => x.Id).ToList(); var off = Switches.All(Ctl).Where(x => idle.Contains(x.Id)).Take(4).ToList(); if (off.Count > 0)
                {
                    var card = Card(0, "Switched off", "Set up, but not on", Icons.Power, Theme.Blue); foreach (var o in off) { var x = o; card.AddRow(SwitchRow(x.Name, () => x.Needs() is string n && n.Length > 0 ? n : x.Say(), x.On, v => { x.Set(v); Relayout(); Ui.Invalidate(); }, x.Can)); }
                    card.AddRow(new ControlRow("That's how you want it?", null, new Button { Text = "Leave them off", Style = BtnStyle.Ghost, OnClick = () => { foreach (var x in Switches.Idle(Ctl)) if (!todo.Skip.Contains("idle." + x.Id)) todo.Skip.Add("idle." + x.Id); idle = null; Ctl.SaveSoon(); Rebuild(); Ui.Form.ShowToast("They won't come up here again"); } }, 140, 36));
                }
            }
            var open = todo.Left(); if (open.Count > 0)
            {
                var look = Card(0, "This PC", open.Count == 1 ? "One thing to improve" : open.Count + " things to improve", Icons.Search, open[0].Level == 2 ? Theme.Red : Theme.Amber);
                foreach (var i in open.Take(more ? 30 : 3)) { var x = i; look.AddRow(new TodoRow(x, () => { todo.Skip.Add(x.Id); Ctl.SaveSoon(); Rebuild(); Ui.Form.ShowToast("Left alone. It won't come back"); })); }
                if (open.Count > 3) look.AddRow(new ControlRow(more ? "That's all of them" : open.Count - 3 == 1 ? "One more" : open.Count - 3 + " more", null, new Button { Text = more ? "Fewer" : "Show all", Style = BtnStyle.Ghost, OnClick = () => { more = !more; Rebuild(); } }, 96, 34));
            }
            else if (todo.At > 0) { var look = Card(0, "This PC", "Nothing to improve", Icons.Check, Theme.Green); look.AddRow(new ControlRow("Everything looks good", () => "Windows, your drives, your screen and your gear are set up well for games.", new Button { Text = "Look closer", Style = BtnStyle.Secondary, OnClick = () => Ui.Form.ShowPage(PageId.Boost) }, 116, 36)); }

            var rt = Ctl.Settings.Routines.List.Where(x => x.Plays || x.Apps.Count > 0).Take(4).ToList(); if (rt.Count > 0 && Ctl.Runs.Running.Length == 0) { var card = Card(1, "Routines", "Start your evening", Icons.Play, Theme.Accent); foreach (var x in rt) { var r = x; card.AddRow(new ControlRow(r.Name, () => r.Sum(), new Button { TextFn = () => Ctl.Routines.Doing == r.Id ? "Starting…" : "Start", Style = BtnStyle.Primary, EnabledWhen = () => !Ctl.Routines.Busy, OnClick = () => Ctl.Routines.Run(r) }, 96, 36)); } }
            if (Ctl.Settings.Notes.OnHome) { var fresh = (GameNews.All ?? new List<NewsItem>()).Where(n => n.Patch && (DateTime.Now - n.When).TotalDays < 10).Take(3).ToList(); if (fresh.Count > 0) { var card = Card(1, "Patch notes", "Updates for your games", Icons.Bell, Theme.Blue); foreach (var n in fresh) { var x = n; card.AddRow(new ControlRow(x.Title.Length > 46 ? x.Title.Substring(0, 45).TrimEnd() + "…" : x.Title, () => x.Game + ", " + HistoryPage.Day(x.When).Split(',')[0] + (GameNews.New(x) ? ". New since you last played." : "."), new Button { Text = "Read", Style = BtnStyle.Secondary, OnClick = () => NewsPage.Open(x) }, 80, 34)); } } }
            if (Ctl.Settings.Welcomed && Ctl.Settings.News != Seven)
            {
                var news = Card(1, "New in " + Seven, "Good to know", Icons.Star, Theme.Accent); Button Go(string t, Action a) => new Button { Text = t, Style = BtnStyle.Secondary, OnClick = a };
                news.AddRow(new ControlRow("Every switch in one list", () => "What's on, what's off, and what something still needs.", Go("Open", () => Ui.Form.OpenDialog(new SwitchesDialog())), 96, 36));
                news.AddRow(new ControlRow("Keys while you run", () => "Your keys now also work in a game while you hold Shift, Ctrl or Alt.", Go("Keys", () => Ui.Form.ShowPage(PageId.Keys)), 96, 36));
                news.AddRow(new ControlRow("Games add themselves", () => "Open one and it's in your list, whatever store it's from.", Go("Games", () => Ui.Form.ShowPage(PageId.Games)), 96, 36));
                news.AddRow(new ControlRow("And a lot of repairs", () => "FPS counts in more games, and your settings and recordings survive a crash.", new Button { Text = "Got it", Style = BtnStyle.Primary, OnClick = () => { Ctl.Settings.News = Seven; Ctl.SaveSoon(); Rebuild(); } }, 96, 36));
            }
            if (newest.Count > 0) { var cl = Card(1, "Clips", "Your newest", Icons.Film, Theme.Red); cl.AddRow(new ClipStrip(newest.Take(2).ToList())); cl.AddRow(new ControlRow("All your clips", () => "Trim them, or put a few together with music.", new Button { Text = "Open", Style = BtnStyle.Secondary, OnClick = () => Ui.Form.ShowPage(PageId.Clips) }, 96, 36)); }

            var games = Card(0, "Games", "What each game gets", Icons.Pad, Theme.Accent);
            foreach (var g in Ctl.Settings.Games.Take(4))
            {
                var name = g;
                games.AddRow(new ControlRow(GameWatch.Pretty(name), () => GamesPage.Summary(Ctl, Ctl.Runs.SetupFor(name)),
                    new Button { Text = "Set up", Style = BtnStyle.Secondary, OnClick = () => { GamesPage.Open(name); Ui.Form.ShowPage(PageId.Games); } }, 96, 36));
            }
            if (Ctl.Settings.Games.Count == 0)
                games.AddRow(new ControlRow("No games yet", () => "They're found by themselves on the Games page. Each gets its own filter, crosshair and resolution.", new Button { Text = "Add", Style = BtnStyle.Primary, OnClick = () => Ui.Form.ShowPage(PageId.Games) }, 96, 36));

            if (SideBar.Shown(PageId.Rust)) { var rust = Card(1, "Rust", "Next forced wipe", Icons.Clock, Theme.Hex("#FF8A4C"));
            rust.AddRow(new ControlRow(ForcedWipe.Until(ForcedWipe.Next(Now) - Now) + " to go", () => RustPage.WipeText(Now),
                new Button { Text = "Open", Style = BtnStyle.Secondary, OnClick = () => Ui.Form.ShowPage(PageId.Rust) }, 96, 36)); }

            var last = Ctl.History.All.LastOrDefault();
            if (last != null)
            {
                var why = LagFinder.Explain(last).FirstOrDefault(); var rec = Card(1, "Last time", GameWatch.Pretty(last.Game) + ", " + History.Time(last.Seconds), Icons.Pulse, why == null || why.Good ? Theme.Green : Theme.Amber);
                rec.AddRow(new ControlRow(why?.Title ?? HistoryPage.Day(last), () => (last.HasFps ? Math.Round(last.Fps) + " FPS on average, " + Math.Round(last.Low) + " at its slowest. " : "") + (why != null && !why.Good ? why.Fix : ""), new Button { Text = "See it", Style = BtnStyle.Secondary, OnClick = () => { Ui.Form.ShowPage(PageId.History); (Ui.Form.CurrentPage as HistoryPage)?.Newest(); } }, 96, 36));
            }

            var wk = Recap.Make(Ctl.History.All, Ctl.Settings.Aim.Scores, Native.IsWindows ? DateTime.Now : Now); if (!wk.Empty) { var week = Card(0, "Your week", wk.Dates, Icons.Clock, Theme.Green); week.AddRow(new ControlRow(Recap.Hours(wk.Total) + " played", () => wk.Games.Count == 0 ? "" : "Mostly " + GameWatch.Pretty(wk.Games[0].game) + ". Your best moments on one card to share.", new Button { Text = "Show it", Style = BtnStyle.Secondary, OnClick = () => Ui.Form.OpenDialog(new RecapDialog()) }, 96, 36)); }

            var share = Card(1, "Share", "Setup codes", Icons.Link, Theme.Blue);
            share.AddRow(new CodesRow());
        }

        /// <summary>Fixed in previews so they always look the same.</summary>
        public static DateTime Now => Native.IsWindows ? DateTime.UtcNow : new DateTime(2026, 12, 22, 12, 0, 0, DateTimeKind.Utc);

        public override void Paint(Graphics g)
        {
            if (!timer.Enabled && Native.IsWindows) { timer.Start(); Tick(); }
            if (away) { away = false; if (Native.IsWindows) Arrive(); }
            base.Paint(g);
        }
        string shape = ""; bool more, away = true; List<string> idle; static List<ClipFile> newest = new List<ClipFile>(); static int clipJob;
        const string Seven = "7.3"; public static void DemoClips(List<ClipFile> l) => newest = l;
        /// <summary>The page is in front again: see what's new, away from the window's thread.</summary>
        void Arrive()
        {
            void Again() { if (Ui.Form != null && !Ui.Form.IsDisposed && Ui.Form.Current == PageId.Home) Rebuild(); }
            LibraryPage.Read(() => { Again(); if (Ctl.Settings.Notes.OnHome && !Ctl.GameInFront) GameNews.Look(LibraryPage.Games, Again); }); Todo.Look(Ctl, Again); int my = ++clipJob; string dir = Ctl.Settings.Clips.Place;
            BoostPage.Work(() => { List<ClipFile> l; try { l = ClipFile.In(dir, 2, out _); } catch { l = new List<ClipFile>(); } return () => { string K(List<ClipFile> x) => string.Join("|", x.Select(f => f.Path + (f.Picture != null))); if (my != clipJob || K(l) == K(newest)) { foreach (var f in l) f.Picture?.Dispose(); return; } foreach (var f in newest) f.Picture?.Dispose(); newest = l; Again(); }; });
        }
        public override void Refreshed()
        {
            string s = string.Join(",", Ctl.Settings.Games) + Ctl.Runs.Running + Ctl.History.All.Count + string.Join(",", Ctl.Settings.Routines.List.Select(x => x.Name + x.Sum()));
            if (s != shape) { shape = s; Rebuild(); }
        }
        public override void Left() { timer.Stop(); if (away) return; away = true; idle = null; Covers.Unload(); }
        public override void Release() { timer.Dispose(); Gpu.Dispose(); }
    }

    // ================================================================== games

    /// <summary>A quick start for a game's setup. Filter, crosshair, resolution and devices stay as they are.</summary>
    public sealed class GameStyle
    {
        public string Name, Note; public GameChoice Power, Stats, Hdr, Bass; public bool Quiet, NoAccel;
        public static readonly GameStyle[] All =
        {
            new GameStyle { Name = "As usual", Note = "Uses your normal settings" },
            new GameStyle { Name = "Competitive", Note = "Full power, stats on, other apps quiet, no mouse acceleration, no extra bass", Power = GameChoice.On, Stats = GameChoice.On, Bass = GameChoice.Off, Quiet = true, NoAccel = true },
            new GameStyle { Name = "Story", Note = "HDR and bass on, stats off, other apps quiet", Hdr = GameChoice.On, Bass = GameChoice.On, Stats = GameChoice.Off, Quiet = true },
        };
        public void Use(GameSetup g) { g.Power = Power; g.Stats = Stats; g.Hdr = Hdr; g.Bass = Bass; g.Quiet = Quiet; g.NoAccel = NoAccel; }
        public bool Is(GameSetup g) => g.Power == Power && g.Stats == Stats && g.Hdr == Hdr && g.Bass == Bass && g.Quiet == Quiet && g.NoAccel == NoAccel;
    }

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

        static string Upper(string s) => s.Length == 0 ? s : char.ToUpper(s[0]) + s.Substring(1);
        public static string Summary(AppController c, GameSetup g)
        {
            var l = new List<string>();
            if (g.Filter == "off") l.Add("no filter"); else if (c.Find(g.Filter) is Profile p) l.Add(p.Name);
            if (g.Crosshair == "off") l.Add("no crosshair"); else if (g.Crosshair.Length > 0) l.Add(c.Cross.NameById(g.Crosshair));
            if (g.HasSize) l.Add(g.Width + " × " + g.Height + (g.Hz > 0 ? " at " + g.Hz + " Hz" : ""));
            if (g.Power == GameChoice.On) l.Add("full power");
            if (g.Stats == GameChoice.On) l.Add("stats");
            if (g.Quiet) l.Add("others quiet");
            if (g.Speaker.Length > 0) l.Add("own headset"); if (g.Pointer > 0 || g.NoAccel) l.Add("own mouse settings"); if (g.Hdr != GameChoice.Keep) l.Add(g.Hdr == GameChoice.On ? "HDR" : "no HDR");
            if (g.Bass != GameChoice.Keep) l.Add(g.Bass == GameChoice.On ? "bass boost" : "no bass boost");
            if (g.Layout != null) l.Add("own layout");
            return l.Count == 0 ? "Uses your normal filter and crosshair." : Upper(string.Join(", ", l)) + ".";
        }

        public static void Play(string program)
        {
            var c = Ui.Form.Ctl;
            Ui.Form.ShowToast(c.Runs.Play(program) ? "Starting " + GameWatch.Pretty(program) : "Couldn't start " + GameWatch.Pretty(program));
        }

        GameSetup G => Ctl.Runs.SetupFor(open);
        void Edit(Action<GameSetup> change) { var g = G; change(g); Ctl.SetupEdited(g); Ctl.SaveSoon(); Ui.Invalidate(); }

        protected override void BuildCards()
        {
            var games = Ctl.Settings.Games;
            if (!GameWatch.Matches(games, open)) open = Ctl.Runs.Running.Length > 0 && GameWatch.Matches(games, Ctl.Runs.Running) ? Ctl.Runs.Running : games.FirstOrDefault() ?? "";
            var shelf = new Shelf();
            foreach (var x in games) { var n = x; shelf.Add(new GameChip { Program = n, On = () => open == n, Pick = () => { open = n; Rebuild(); } }); }
            Button add = null;
            add = shelf.Add(new Button { Text = "Add a game", Icon = Icons.Plus, IconSize = 15, Style = BtnStyle.Subtle, Radius = 14, OnClick = () => Ui.Form.GameMenu(new PointF(add.Bounds.X, add.Bounds.Bottom + 4 * S), () => { open = Ctl.Settings.Games.LastOrDefault() ?? ""; Rebuild(); }) });
            Library.Look(() => { if (Showing(PageId.Games)) Rebuild(); }); int more = Library.Last?.Count(g => !GameWatch.Matches(games, g.Program)) ?? 0;
            if (open.Length > 0) shelf.Add(new Button { Text = finding ? "Done" : more > 0 ? more + " more on this PC" : "Games on this PC", Icon = finding ? Icons.Check : Icons.Search, IconSize = 15, Style = BtnStyle.Subtle, Radius = 14, SelectedWhen = () => finding, OnClick = () => { finding = !finding; all = false; Rebuild(); } });
            SetTop(shelf, shelf.Measure, shelf.Layout);
            if (open.Length == 0 || finding) Installed(0); if (open.Length == 0) return;
            string name = GameWatch.Pretty(open);

            var look = Card(0, name, "On your screen", Icons.Monitor, Theme.Accent);
            look.AddRow(new ControlRow("Filter", () => "Put on while " + name + " is in front.", Picker(() => G.Filter.Length == 0 ? "As usual" : G.Filter == "off" ? "None" : Ctl.Find(G.Filter)?.Name ?? "As usual", () =>
                new (string, bool, Action)[] { ("As usual", G.Filter == "", () => Edit(g => g.Filter = "")), ("None", G.Filter == "off", () => Edit(g => g.Filter = "off")), ("-", false, null) }
                .Concat(Ctl.AllProfiles().Select(p => (p.Name, G.Filter == p.Id, (Action)(() => Edit(g => g.Filter = p.Id)))))), 176, 38));
            look.AddRow(new ControlRow("Crosshair", () => "Any saved crosshair, or the one you're using now.", Picker(() => G.Crosshair.Length == 0 ? "As usual" : G.Crosshair == "off" ? "None" : Ctl.Cross.NameById(G.Crosshair), CrosshairChoices), 176, 38));
            look.AddRow(new ControlRow("Resolution", SizeNote, SizePicker(open, Rebuild), 176, 38));
            if (G.HasSize) look.AddRow(new ControlRow("Refresh rate", null, Picker(() => G.Hz > 0 ? G.Hz + " Hz" : "Same as now", () => new (string, bool, Action)[] { ("Same as now, or the closest", G.Hz == 0, () => Edit(g => g.Hz = 0)) }.Concat(Ctl.Screens.Sys.Rates(ResolutionPage.Device(Ctl), G.Width, G.Height).Select(h => (h + " Hz", G.Hz == h, (Action)(() => Edit(g => g.Hz = h)))))), 176, 38));
            look.AddRow(new ControlRow("Try the resolution", () => "Shows it for 10 seconds, then goes back.", new Button { Text = "Try it", Icon = Icons.Stretch, IconSize = 16, Style = BtnStyle.Secondary, EnabledWhen = () => G.HasSize && !Ctl.Screens.Busy && Ctl.Runs.Running.Length == 0, OnClick = TrySize }, 110, 38));
            look.FooterNote = () => "In exclusive fullscreen the game picks its own resolution, so choose the same one in its settings. Borderless and windowed follow this one. Stretching or black bars are set on the Resolution page.";

            var run = Card(1, name, "While it runs", Icons.Bolt, Theme.Blue);
            Segmented Choice(Func<GameChoice> get, Action<GameChoice> set) => new Segmented { Options = new[] { "As usual", "On", "Off" }, Get = () => (int)get(), Set = i => set((GameChoice)i) };
            run.AddRow(new ChoiceRow("Start with", 3, 34, GameStyle.All.Length, i => GameStyle.All[i].Name, i => GameStyle.All[i].Is(G), i => { Edit(GameStyle.All[i].Use); Ui.Form.ShowToast(GameStyle.All[i].Note); }));
            run.AddRow(new ControlRow("Full power", () => "The High performance power plan.", Choice(() => G.Power, v => Edit(g => g.Power = v)), 210));
            run.AddRow(new ControlRow("Stats overlay", () => "FPS, ping and temperatures.", Choice(() => G.Stats, v => Edit(g => g.Stats = v)), 210));
            run.AddRow(SwitchRow("Turn other apps down", () => "Music, browser and chat go quiet until you're done.", () => G.Quiet, v => Edit(g => g.Quiet = v)));

            run.AddRow(new ControlRow("Bass boost", () => "As set on the Sound page.", Choice(() => G.Bass, v => Edit(g => g.Bass = v)), 210));
            run.AddRow(new ControlRow("HDR", () => "Windows' HDR on this game's screen, if the screen has it.", Choice(() => G.Hdr, v => Edit(g => g.Hdr = v)), 210));
            run.AddRow(new ControlRow("Overlay layout", () => G.Layout != null ? "Its own: " + string.Join(", ", G.Layout.Keys.Select(OverlayEditor.NameOf)) + "." : "Where stats, messages and the quick menu go.", new Button { Text = G.Layout != null ? "Change" : "Arrange", Icon = Icons.Layout, IconSize = 16, Style = BtnStyle.Secondary, OnClick = () => OverlayEditor.Open(Ctl, open, Rebuild) }, 124, 38));

            var gear = Card(0, name, "Headset and mouse", Icons.Speaker, Theme.Amber);
            gear.AddRow(new ControlRow("Sound comes from", () => G.Speaker.Length == 0 ? "Whatever Windows uses." : "Switches when the game opens, and back when it closes.", DevicePicker(false), 210, 38));
            gear.AddRow(new ControlRow("Microphone", null, DevicePicker(true), 210, 38));
            gear.AddRow(new SliderRow("Pointer speed", 0, 20, 0, 1, () => G.Pointer, v => Edit(g => g.Pointer = (int)v), v => v < 1 ? "As usual" : v == 10 ? "10, normal" : Math.Round(v).ToString(), SliderLook.Accent));
            gear.AddRow(SwitchRow("No mouse acceleration", () => "The same hand movement always moves the same distance.", () => G.NoAccel, v => Edit(g => g.NoAccel = v)));
            gear.FooterNote = () => "Many shooters read the mouse directly while you aim. There this only changes menus and the inventory.";

            var act = Card(1, name, "Play and share", Icons.Play, Theme.Green);
            act.AddRow(new ControlRow("Play", () => GameLauncher.CommandFor(G) is string cmd ? (GameLauncher.SafeLaunch(cmd) ? "Opens through " + (cmd[0] == 's' ? "Steam" : "Epic") + ", at the right resolution from the start." : G.Path) : Library.IsJava(open) ? "Open it once from its launcher. From then on this opens the launcher for you." : "Open it once yourself and it can be started from here.",
                new Button { Text = "Play", Icon = Icons.Play, IconSize = 14, Style = BtnStyle.Primary, EnabledWhen = () => Ctl.Runs.Running.Length == 0 && GameLauncher.CommandFor(G) != null, OnClick = () => Play(open) }, 110, 38));
            act.AddRow(new ControlRow("Share this setup", () => "One code with the filter and crosshair in it.", new Button { Text = "Copy code", Style = BtnStyle.Secondary, EnabledWhen = () => !G.Empty, OnClick = () => Ui.Form.CopyPack(Pack.ForGame(Ctl, G)) }, 110, 38));
            act.AddRow(new ControlRow("Remove " + name, () => "Takes it off the list, and it stays off. The game itself isn't touched.", new Button { Text = "Remove", Style = BtnStyle.Ghost, OnClick = () => { string n = open; Ui.Form.Confirm("Remove " + name + "?", "Its setup goes with it.", "Remove", () => { Ctl.RemoveGame(n); open = ""; Rebuild(); }, true); } }, 110, 38));
        }

        static bool all, finding; public static void Finding(bool on) { finding = on; }
        /// <summary>Games on this PC that aren't in the list yet.</summary>
        void Installed(int column)
        {
            var have = Library.Last; var l = have?.Where(g => !GameWatch.Matches(Ctl.Settings.Games, g.Program)).ToList(); var c = Card(column, "On this PC", l == null ? "Looking for your games" : l.Count == 0 ? "All your games are in the list" : l.Count == 1 ? "1 more game" : l.Count + " more games", Icons.Search, Theme.Green);
            foreach (var g in (l ?? new List<FoundGame>()).Take(all ? 60 : 6)) { var x = g; c.AddRow(new ControlRow(x.Name, () => x.Store, new Button { Text = "Add", Style = BtnStyle.Secondary, OnClick = () => { open = x.Program; Ctl.AddGame(x); Rebuild(); } }, 84, 34)); }
            if (l != null && l.Count > 6 && !all) c.AddRow(new ControlRow("And " + (l.Count - 6) + " more", null, new Button { Text = "Show all", Style = BtnStyle.Secondary, OnClick = () => { all = true; Rebuild(); } }, 104, 34));
            if (l != null && l.Count > 1) c.AddRow(new ControlRow("Take them all", null, new Button { Text = "Add all " + l.Count, Style = BtnStyle.Primary, OnClick = () => { foreach (var g in l) Ctl.AddGame(g); if (open.Length == 0) open = l[0].Program; finding = false; Rebuild(); } }, 104, 36));
            c.AddRow(SwitchRow("Add new games by themselves", () => "Open a game and it joins the list, whatever store it's from. One you remove stays off it.", () => Ctl.Settings.AddGames, v => { Ctl.Settings.AddGames = v; Ctl.SaveSoon(); Ui.Invalidate(); }));
            c.FooterNote = () => "Found with Steam, Epic, GOG, Ubisoft, Riot and Roblox. Is one missing? Open it and it's noticed, or press Add a game.";
        }

        Button DevicePicker(bool mic)
        {
            string Id() => mic ? G.Mic : G.Speaker; void Put(SoundDevice d) => Edit(g => { if (mic) { g.Mic = d?.Id ?? ""; g.MicName = d?.Name ?? ""; } else { g.Speaker = d?.Id ?? ""; g.SpeakerName = d?.Name ?? ""; } });
            return Picker(() => Id().Length == 0 ? "As usual" : mic ? G.MicName : G.SpeakerName, () =>
            {
                var l = new List<(string, bool, Action)> { ("As usual", Id().Length == 0, () => Put(null)), ("-", false, null) }; var all = Ctl.Sound.Sys.Devices(mic);
                foreach (var d in all) { var x = d; l.Add((x.Name, x.Id == Id(), () => Put(x))); } if (Id().Length > 0 && all.All(d => d.Id != Id())) l.Add(((mic ? G.MicName : G.SpeakerName) + " (not connected)", true, null)); return l;
            });
        }

        string SizeNote()
        {
            if (!G.HasSize) return "Lower or stretched while you play, back to normal after.";
            string shape = new ScreenMode(G.Width, G.Height, 0).Shape; ScreenMode now = null; try { now = Ctl.Screens.Sys.Normal(ResolutionPage.Device(Ctl)); } catch { }
            bool stretch = now != null && Math.Abs(now.W / (double)now.H - G.Width / (double)G.Height) > 0.05;
            return (shape.Length > 0 ? shape + ". " : "") + (!stretch ? "Same shape as your screen." : Ctl.Settings.Screen.Fill == Fill.KeepShape ? "With black bars." : "Stretched to fill the screen.");
        }

        /// <summary>The resolution a game gets, as a button (also on the Resolution page).</summary>
        public static Button SizePicker(string program, Action after)
        {
            GameSetup At() => Ctl.Runs.SetupFor(program);
            void Put(int w, int h) { var g = At(); g.Width = w; g.Height = h; g.Hz = 0; Ctl.SetupEdited(g); Ctl.SaveSoon(); after(); }
            IEnumerable<(string, bool, Action)> Choices()
            {
                var g = At(); yield return ("As usual", !g.HasSize, () => Put(0, 0)); yield return ("-", false, null);
                bool mine = false; foreach (var m in ResolutionPage.ModesOf(Ctl).Take(70))
                {
                    if (mine && !m.Custom) yield return ("-", false, null); mine = m.Custom;
                    yield return (m.Name + (m.Shape.Length > 0 ? "   " + m.Shape : "") + (m.Custom ? "   custom" : ""), g.Width == m.W && g.Height == m.H, () => Put(m.W, m.H));
                }
            }
            return Picker(() => At().HasSize ? At().Width + " × " + At().Height : "As usual", Choices);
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
            var g = G; var m = new ScreenMode(g.Width, g.Height, g.Hz);
            Ctl.UseSize(m, null, ok =>
            {
                if (!ok) { Ui.Form.ShowToast(ResolutionPage.Refused(Ctl, m)); return; }
                Ui.Form.OpenDialog(new KeepDialog(m.Name, "This is how it looks. It's only used while you play.", 10, k => Ctl.UseSize(null)) { OkText = "Looks good" });
            });
        }

        string shape = "";
        public override void Refreshed()
        {
            string s = string.Join(",", Ctl.Settings.Games);
            if (s != shape) { bool first = shape.Length == 0; shape = s; if (!first) Rebuild(); }
        }
        public override void Left() => ResolutionPage.Forget();
    }

    // ================================================================== stats overlay

    public sealed class StatsPage : FlowPage
    {
        public StatsPage() { Title = "Stats overlay"; Subtitle = "FPS, ping and temperatures in a corner of the screen, over any game in borderless or windowed mode."; Split = 0.44f; }
        static StatsSettings T => Ctl.Settings.Stats;
        internal static readonly StatValues Sample = new StatValues { Fps = 143, Low = 112, Down = 1.4e6, Line = Enumerable.Range(0, 60).Select(i => (float)(141 + 9 * Math.Sin(i * .33) + 6 * Math.Sin(i * .9 + 1) - (i > 33 && i < 37 ? 32 : 0))).ToArray(), Cpu = 0.41, Gpu = 0.96, GpuTemp = 68, Memory = 0.62, Ping = 34, Session = new TimeSpan(1, 12, 0), Clock = new DateTime(2026, 12, 22, 20, 41, 0) };

        sealed class Stage : Widget
        {
            Bitmap pic; string key = "";
            public void Drop() { pic?.Dispose(); pic = null; key = ""; }
            protected override void PaintSelf(Graphics g)
            {
                var r = Bounds;
                Scene.Cover(g, Scene.PreviewPicture(Ctl.OnScreen, Presets.All[0]), r, 18 * S); var st = g.Save(); g.SetClip(r, CombineMode.Intersect);
                var s = T;
                string k = string.Join(",", s.Show) + StatsOverlay.LookKey(s) + Theme.Scale;
                Spot sp = null; Ctl.Settings.Layout?.TryGetValue("stats", out sp); k += sp?.Size;
                if (k != key || pic == null) { pic?.Dispose(); pic = StatsOverlay.Render(sp != null && sp.Size > 0 ? s.With(sp.Size) : s, Sample); key = k; }
                float mx = Math.Min(s.GapX * S, r.Width * .4f), my = Math.Min(s.GapY * S, Math.Max(0, r.Height - pic.Height - 6 * S)), x = s.Corner % 2 == 0 ? r.X + mx : r.Right - mx - pic.Width, y = s.Corner < 2 ? r.Y + my : r.Bottom - my - pic.Height;
                if (sp != null) { x = r.X + (r.Width - pic.Width) * (float)sp.X; y = r.Y + Math.Max(0, r.Height - pic.Height) * (float)sp.Y; }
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
            stage = SetTop(new Stage(), w => { using (var p = StatsOverlay.Render(T, Sample)) return Math.Max(250 * S, p.Height + 34 * S); }, r => stage.Bounds = r);

            var on = Card(0, "Overlay", "When it shows", Icons.Pulse, Theme.Accent);
            on.AddRow(SwitchRow("Stats overlay", () => "Updates once a second and uses next to nothing.", () => Ctl.StatsSwitch, v => Ctl.SetStats(v)));
            if (!Native.IsWindows || !FpsMeter.Allowed || asked)
                on.AddRow(new ControlRow("Allow the FPS counter", () => asked ? "Done. Sign out of Windows and back in once, and FPS works." : "Without it FPS shows a dash: Windows only lets some users read frame times. This adds you to its \"Performance Log Users\" group, and Windows asks you to confirm.",
                    new Button { TextFn = () => asked ? "Done" : "Allow", Style = BtnStyle.Primary, EnabledWhen = () => !asked, OnClick = Allow }, 90, 38));
            on.AddRow(SwitchRow("Only while you play", () => "Hidden on the desktop.", () => T.OnlyInGame, v => { T.OnlyInGame = v; Edited(); }));
            on.AddRow(new ControlRow("Show / hide key", () => T.Used ? "Works while you play." : "Starts working once you've switched the overlay on.", new KeyBindButton { Get = () => T.ToggleKey, Set = k => Ctl.SetGlobalKey("stats", k) }, 170, 38));

            var look = Card(0, "Look", "How it looks", Icons.Brush, Theme.Blue);
            look.AddRow(new ChoiceRow("Corner", 4, 34, 4, i => new[] { "Top left", "Top right", "Bottom left", "Bottom right" }[i], i => T.Corner == i && Ctl.Settings.Layout?.ContainsKey("stats") != true, i => { T.Corner = i; Ctl.Unplace("stats"); Edited(); }));
            look.AddRow(new ControlRow("Anywhere else", () => Ctl.Settings.Layout?.ContainsKey("stats") == true ? "It's where you dragged it. Pick a corner to undo that." : "Drag it on your real screen, with another spot for each game if you like.", new Button { Text = "Arrange", Icon = Icons.Layout, IconSize = 16, Style = BtnStyle.Secondary, OnClick = () => OverlayEditor.Open(Ctl, "", Rebuild) }, 124, 38));
            look.AddRow(new ChoiceRow("Style", 4, 96, 4, i => StatsSettings.Styles[i], i => T.Style == i, i => { T.Style = i; Edited(); Relayout(); }, DrawStyle));
            look.AddRow(new SliderRow("Size", 70, 200, 100, 5, () => T.Size, v => { T.Size = (int)v; Edited(); }, v => Math.Round(v) + "%", SliderLook.Accent));
            look.AddRow(new SliderRow("Background", 0, 100, 65, 5, () => T.Back, v => { T.Back = (int)v; Edited(); }, v => Math.Round(v) + "%", SliderLook.Accent));
            look.AddRow(new SliderRow("From the side", 0, 300, 14, 2, () => Math.Min(300, T.GapX), v => { T.GapX = (int)v; Ctl.Unplace("stats"); Edited(); }, v => Math.Round(v) + " px", SliderLook.Accent));
            look.AddRow(new SliderRow("From the top or bottom", 0, 300, 14, 2, () => Math.Min(300, T.GapY), v => { T.GapY = (int)v; Ctl.Unplace("stats"); Edited(); }, v => Math.Round(v) + " px", SliderLook.Accent));
            look.AddRow(new PaletteRow("Color", new[] { ("Like the app", -1) }.Concat(Looks.Accents.Select(a => (a.Name, a.Color.ToArgb() & 0xFFFFFF))).ToArray(), () => T.Tint, v => { T.Tint = v; Edited(); }));
            look.AddRow(SwitchRow("FPS graph", () => "The last minute as a line.", () => T.Graph, v => { T.Graph = v; Edited(); Relayout(); }));
            look.AddRow(SwitchRow("Names", () => "FPS, CPU and so on next to the numbers.", () => T.Names, v => { T.Names = v; Edited(); Relayout(); }));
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
            }
            what.FooterNote = () => "It's a window on top of the game, like the crosshair. FPS comes from Windows' own graphics log, so nothing is put into the game.";
        }
        /// <summary>The real thing in small, with a few numbers.</summary>
        static void DrawStyle(int i, Graphics g, RectangleF r, Color c)
        {
            var box = RectangleF.Inflate(r, -6 * S, -3 * S);
            RenderCache.Draw(g, RenderCache.Key("statstyle" + i + (T.Tint < 0 ? Theme.Accent.ToArgb() : T.Tint) + Theme.RegularFamily, box.Width, box.Height), box, gg =>
            {
                var s = new StatsSettings { Style = i, Show = (i == 1 ? new[] { "Fps", "Gpu" } : new[] { "Fps", "Cpu", "Gpu" }).ToList(), Tint = T.Tint, Back = 80, Size = 150 };
                using (var p = StatsOverlay.Render(s, Sample)) { float k = Math.Min(box.Width / p.Width, box.Height / p.Height); gg.InterpolationMode = InterpolationMode.HighQualityBicubic; gg.DrawImage(p, new RectangleF(box.X + (box.Width - p.Width * k) / 2, box.Y + (box.Height - p.Height * k) / 2, p.Width * k, p.Height * k)); }
            });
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
                case StatKind.Low: return () => "FPS in the slowest moments. Close to your FPS means smooth.";
                case StatKind.FrameTime: return () => "How long one frame takes.";
                case StatKind.Net: return () => "What the PC is downloading right now.";
                default: return null;
            }
        }
        public override void Release() { stage?.Drop(); }
    }

    // ================================================================== sound

    /// <summary>One app in the mixer: name, volume, mute, and "stays loud in quiet mode".</summary>
    public sealed class SoundRow : Row
    {
        readonly Func<SoundApp> get; readonly Slider slider; readonly Button mute, keep; readonly string what;

        /// <summary>"what" replaces Playing/Silent for the main volume and the microphone.</summary>
        public SoundRow(Func<SoundApp> app, Action<SoundApp, double> volume, Action<SoundApp, bool> muted, Func<bool> kept, Action toggleKeep, string what = null, Icons.Drawer icon = null)
        {
            get = app; H = 62; this.what = what; normal = icon ?? Icons.Speaker;
            slider = Add(new Slider { Min = 0, Max = 100, Default = 100, FillFrom = 0, Step = 1, Get = () => get() is SoundApp a ? Math.Round(a.Volume * 100) : 0, Set = v => { var a = get(); if (a == null) return; volume(a, v / 100); a.Volume = v / 100; if (a.Muted && v > 0) { muted(a, false); a.Muted = false; } }, Look = SliderLook.Accent, Format = v => Math.Round(v) + "%" });
            mute = Add(new Button { Icon = normal, Style = BtnStyle.Ghost, IconSize = 18, Radius = 9, OnClick = () => { var a = get(); if (a != null) { bool m = !a.Muted; muted(a, m); a.Muted = m; } Ui.Invalidate(); } });
            if (kept != null) keep = Add(new Button { Icon = Icons.Shield, Style = BtnStyle.Ghost, IconSize = 17, Radius = 9, Hint = "Stays loud in quiet mode", OnClick = toggleKeep, SelectedWhen = kept });
            if (keep != null) keep.IconColorFn = () => kept() ? Theme.Accent : Theme.TextDim;
        }
        readonly Icons.Drawer normal;
        public Slider Slider => slider;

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
            mute.Icon = a.Muted && normal == Icons.Speaker ? (Icons.Drawer)Icons.Mute : normal;
            mute.IconColorFn = () => a.Muted ? Theme.Red : Theme.TextMuted;
            float w = slider.Bounds.X - Bounds.X - 14 * S;
            Theme.Txt(g, a.Title, Theme.F(14), Theme.Text, new RectangleF(Bounds.X, Bounds.Y + 11 * S, w, 21 * S));
            Theme.Txt(g, a.Muted ? "Muted" : what != null ? what : a.Active ? "Playing" : "Silent", Theme.F(12), a.Active && !a.Muted ? Theme.Accent : Theme.TextDim, new RectangleF(Bounds.X, Bounds.Y + 31 * S, w, 18 * S));
            Theme.Txt(g, Math.Round(a.Volume * 100) + "%", Theme.F(13, semibold: true), Theme.TextMuted, new RectangleF(slider.Bounds.Right, Bounds.Y, mute.Bounds.X - slider.Bounds.Right - 6 * S, Bounds.Height), Theme.H.Right);
        }
        public bool Dragging => Ui.Pressed == slider;
    }

    /// <summary>One saved mix: load it, give it a key, or remove it.</summary>
    public sealed class MixRow : Row
    {
        readonly SoundMix m; readonly Button load, del; readonly KeyBindButton key;
        public MixRow(SoundMix mix, Action changed)
        {
            m = mix; H = 60; var c = Ui.Form.Ctl; KeyBind Bind() => c.Settings.Binds.FirstOrDefault(b => b.Action == "mix" && b.Target == m.Id);
            load = Add(new Button { Text = "Load", Style = BtnStyle.Secondary, OnClick = () => { c.Sound.Load(m); c.SaveSoon(); changed(); Ui.Form.ShowToast(m.Name + " loaded"); } });
            key = Add(new KeyBindButton { Get = () => Bind()?.Key ?? new Hotkey(), Set = k => { var b = Bind(); if (b == null) c.Settings.Binds.Add(b = new KeyBind { Action = "mix", Target = m.Id }); c.SetBindKey(b, k); } });
            del = Add(new Button { Icon = Icons.Trash, Style = BtnStyle.Ghost, IconSize = 16, Radius = 9, Hint = "Remove", OnClick = () => { c.Settings.Sound.Mixes.Remove(m); c.Settings.Binds.RemoveAll(b => b.Action == "mix" && b.Target == m.Id); c.RegisterHotkeys(); c.SaveSoon(); changed(); } });
        }
        public override void Layout(RectangleF r)
        {
            Bounds = r; float y = r.Y + (r.Height - 36 * S) / 2, x = r.Right; del.Bounds = new RectangleF(x - 34 * S, y + S, 34 * S, 34 * S); x -= 40 * S;
            float kw = Math.Min(150 * S, r.Width * .36f); key.Bounds = new RectangleF(x - kw, y, kw, 36 * S); x -= kw + 8 * S; load.Bounds = new RectangleF(x - 70 * S, y, 70 * S, 36 * S);
        }
        protected override void PaintSelf(Graphics g)
        {
            float w = load.Bounds.X - Bounds.X - 10 * S; int n = m.Apps.Count;
            Theme.Txt(g, m.Name, Theme.F(14), Theme.Text, new RectangleF(Bounds.X, Bounds.Y + 10 * S, w, 21 * S));
            Theme.Txt(g, (m.Main >= 0 ? Math.Round(m.Main * 100) + "%, " : "") + n + (n == 1 ? " app" : " apps"), Theme.F(12), Theme.TextMuted, new RectangleF(Bounds.X, Bounds.Y + 31 * S, w, 18 * S));
        }
    }

    public sealed partial class SoundPage : FlowPage
    {
        readonly Timer timer = new Timer { Interval = 1500 };
        List<SoundApp> apps; readonly SoundApp all = new SoundApp { Title = "Everything", Active = true }, mic = new SoundApp { Title = "Microphone", Active = true }; bool hasMic, way; readonly List<SoundRow> rows = new List<SoundRow>();
        SoundSettings T => Ctl.Settings.Sound; List<SoundDevice> outs = new List<SoundDevice>(), ins = new List<SoundDevice>(); string outId = "", inId = "";

        public SoundPage() { Title = "Sound"; Subtitle = "More bass, a volume for every app, and one key that turns everything but your game down."; Split = 0.58f; timer.Tick += (s, e) => Tick(); }

        void Tick()
        {
            if (!Showing(PageId.Sound)) { timer.Stop(); return; } if (Ui.Form.Rest()) return;
            if (rows.Any(r => r.Dragging) || Ui.Pressed != null) return; if (T.Balance != 0) Ctl.Sound.KeepBalance();
            Ctl.Bass.Look(); if (way != Ctl.Bass.HasApo) Rebuild();
            Glance();
        }

        /// <summary>What Windows says about sound right now. Asking takes a moment, so the regular looks do it away from the window.</summary>
        sealed class Heard
        {
            public List<SoundApp> Apps; public double Main, Mic; public bool Muted, MicMuted; public List<SoundDevice> Outs, Ins; public string Out, In;
            public Heard(ISoundSystem s) { Apps = s.Apps(); Main = s.Master; Muted = s.MasterMute; Outs = s.Devices(false); Ins = s.Devices(true); Out = s.DefaultDevice(false); In = s.DefaultDevice(true); Mic = s.Mic; MicMuted = Mic >= 0 && s.MicMute; }
        }
        bool glancing;
        void Glance()
        {
            if (!Native.IsWindows) { Read(); return; } if (glancing) return; glancing = true; var s = Ctl.Sound.Sys;
            BoostPage.Work(() => { Heard h = null; try { h = new Heard(s); } catch (Exception ex) { Program.Log(ex, quiet: true); } return () => { glancing = false; if (h == null || !Showing(PageId.Sound) || Ui.Pressed != null) return; Take(h); Ui.Invalidate(); }; });
        }
        void Take(Heard h)
        {
            string was = Shape(apps) + hasMic + Devs; Put(h);
            if (Shape(apps) + hasMic + Devs != was) Rebuild();
        }
        void Read() => Take(new Heard(Ctl.Sound.Sys));
        void Load() => Put(new Heard(Ctl.Sound.Sys));
        void Put(Heard h)
        {
            apps = h.Apps; all.Volume = Math.Max(0, h.Main); all.Muted = h.Muted; outs = h.Outs; ins = h.Ins; outId = h.Out; inId = h.In; hasMic = h.Mic >= 0; mic.Volume = Math.Max(0, h.Mic); mic.Muted = h.MicMuted;
        }
        string Devs => outId + inId + outs.Count + "," + ins.Count;
        static string Shape(List<SoundApp> l) => l == null ? "none" : string.Join(",", l.Select(a => a.Program));

        protected override void BuildCards()
        {
            rows.Clear(); if (apps == null) Load(); var sys = Ctl.Sound.Sys; way = Ctl.Bass.HasApo;
            var mix = Card(0, "Mixer", "Volumes", Icons.Speaker, Theme.Accent);
            rows.Add(mix.AddRow(new SoundRow(() => all, (a, v) => sys.Master = v, (a, m) => sys.MasterMute = m, null, null, "Main volume")));
            if (hasMic) rows.Add(mix.AddRow(new SoundRow(() => mic, (a, v) => sys.Mic = v, (a, m) => sys.MicMute = m, null, null, "How loud others hear you", Icons.Mic)));
            foreach (var a in apps ?? new List<SoundApp>())
            {
                string p = a.Program;
                rows.Add(mix.AddRow(new SoundRow(() => apps?.FirstOrDefault(x => x.Program == p), Ctl.Sound.SetVolume, Ctl.Sound.SetMute, a.System || GameWatch.Matches(Ctl.Settings.Games, p) ? null : (Func<bool>)(() => GameWatch.Matches(T.Keep, p)), () =>
                {
                    if (T.Keep.RemoveAll(k => string.Equals(k, p, StringComparison.OrdinalIgnoreCase)) == 0) T.Keep.Add(p);
                    Ctl.Sound.Relevel(); Ctl.SaveSoon(); Read(); Ui.Invalidate();
                })));
            }
            mix.FooterNote = () => apps == null ? "Windows' sound couldn't be read." : apps.Count == 0 ? "Apps show up here once they play something." : "These are Windows' own volumes, so they stay how you set them.";

            BalanceCard(); BassCards();

            var dev = Card(1, "Devices", "Headset and microphone", Icons.Mic, Theme.Amber);
            Button Which(bool m) => Picker(() => { string id = m ? inId : outId; return (m ? ins : outs).FirstOrDefault(d => d.Id == id)?.Name ?? "None"; }, () => (m ? ins : outs).Select(d => (d.Name, d.Id == (m ? inId : outId), (Action)(() => { if (!sys.UseDevice(d.Id)) Ui.Form.ShowToast("Windows didn't switch"); apps = null; Load(); Rebuild(); }))));
            dev.AddRow(new ControlRow("Sound comes from", null, Which(false), 220, 38)); dev.AddRow(new ControlRow("Microphone", null, Which(true), 220, 38)); if (hasMic) dev.AddRow(new ControlRow("Mic check", () => "Hear yourself the way your friends do.", new Button { Text = "Check", Icon = Icons.Mic, IconSize = 15, Style = BtnStyle.Primary, OnClick = () => Ui.Form.OpenDialog(new MicDialog()) }, 104, 38));
            dev.FooterNote = () => "For the whole PC. A game can have its own on the Games page.";

            var mixes = Card(1, "Mixes", "Saved volumes", Icons.Sliders, Theme.Green);
            foreach (var x in T.Mixes) mixes.AddRow(new MixRow(x, () => { Load(); Rebuild(); }));
            mixes.AddRow(new ControlRow("Save these volumes", () => T.Mixes.Count == 0 ? "One for playing, one for music, and a key to load each." : null, new Button { Text = "Save", Icon = Icons.Plus, IconSize = 14, Style = BtnStyle.Secondary, EnabledWhen = () => T.Mixes.Count < 20, OnClick = () =>
                Ui.Form.OpenDialog(new PromptDialog("Name this mix", "It remembers the main volume and every app that's playing now.", T.Mixes.Count == 0 ? "Gaming" : "Mix " + (T.Mixes.Count + 1), "Save", n => { T.Mixes.Add(Ctl.Sound.Capture(n)); Ctl.SaveSoon(); Rebuild(); })) }, 100, 36));
            mixes.AddRow(new ControlRow("Volume keys", () => "Turn everything, one app or just your game up and down.", new Button { Text = "Keybinds", Style = BtnStyle.Secondary, OnClick = () => Ui.Form.ShowPage(PageId.Keys) }, 100, 36));

            var q = Card(1, "Quiet", "Just the game", Icons.Mute, Theme.Blue);
            q.AddRow(SwitchRow("Turn other apps down", () => Ctl.QuietNow ? (Ctl.Sound.Loud.Length > 0 && GameWatch.Matches(Ctl.Settings.Games, Ctl.Sound.Loud) ? "Only " + GameWatch.Pretty(Ctl.Sound.Loud) + " is at full volume." : "Your games stay at full volume.") : "Everything except your games.", () => Ctl.QuietNow, v => { Ctl.SetQuiet(v); Read(); }));
            q.AddRow(new SliderRow("Down to", 0, 90, 20, 5, () => T.QuietLevel, v => { T.QuietLevel = (int)v; Ctl.Sound.Relevel(); Ctl.SaveSoon(); Ui.Invalidate(); }, v => v < 1 ? "Silent" : Math.Round(v) + "%", SliderLook.Accent));
            q.AddRow(new ControlRow("Key", () => T.Used ? "Works while you play." : "Starts working once you've used quiet mode here.", new KeyBindButton { Get = () => T.QuietKey, Set = k => Ctl.SetGlobalKey("quiet", k) }, 160, 38));
            q.FooterNote = () => "Press the shield next to an app, like Discord, to keep it loud. Volumes go back to how they were when you turn this off, when you quit, or the next time " + AppInfo.Name + " starts. To do it automatically, switch it on for a game on the Games page.";
        }

        public override void Paint(Graphics g) { if (!timer.Enabled && Native.IsWindows) { timer.Start(); } base.Paint(g); }
        public override void Refreshed() { if (Ui.Form.Current == PageId.Sound && !rows.Any(r => r.Dragging)) Glance(); }
        public override void Left() { timer.Stop(); }
        public override void Release() { timer.Dispose(); }
    }
}
