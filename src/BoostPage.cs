using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace Vivid
{
    /// <summary>How much is set up, the one-click button, and what the PC is doing right now.</summary>
    public sealed class BoostHero : Widget
    {
        static AppController Ctl => Ui.Form.Ctl;
        readonly Button boost, undo;
        readonly BoostPage page;

        public BoostHero(BoostPage p)
        {
            page = p;
            boost = Add(new Button { TextFn = () => AllDone ? "Boosted" : "Boost my PC", Icon = Icons.Bolt, IconSize = 16, Style = BtnStyle.Primary, EnabledWhen = () => !AllDone, OnClick = () => Ctl.BoostAll() });
            undo = Add(new Button { Text = "Undo everything", Icon = Icons.Reset, IconSize = 14, Style = BtnStyle.Ghost, EnabledWhen = () => Ctl.Boost.CanUndo, Hint = "Put back every setting this page changed", OnClick = () => Ctl.UndoBoost() });
        }

        bool AllDone => page.Done >= page.Total;

        public void Layout(RectangleF r)
        {
            Bounds = r;
            float x = r.X + 172 * S, y = r.Bottom - 24 * S - 42 * S;
            boost.Bounds = new RectangleF(x, y, 156 * S, 42 * S);
            undo.Bounds = new RectangleF(boost.Bounds.Right + 8 * S, y, 166 * S, 42 * S);
        }

        protected override void PaintSelf(Graphics g)
        {
            var r = Bounds;
            RenderCache.Draw(g, RenderCache.Key("boosthero", r.Width, r.Height), RectangleF.Inflate(r, 1, 1), gg =>
            {
                Theme.Card(gg, r, 20);
                var st = gg.Save();
                using (var clip = Theme.Round(r, 20 * S)) gg.SetClip(clip, CombineMode.Intersect);
                Theme.RadialGlow(gg, new PointF(r.X + 92 * S, r.Y + r.Height / 2), 260 * S, 150 * S, Theme.Accent, 34);
                gg.Restore(st);
            });

            // the ring
            int done = page.Done, total = page.Total;
            float t = Anim.To(this, "ring", total == 0 ? 0 : done / (float)total, 7f);
            float d = 116 * S;
            var ring = new RectangleF(r.X + 30 * S, r.Y + (r.Height - d) / 2, d, d);
            using (var p = new Pen(Theme.White(22), 9 * S)) g.DrawEllipse(p, ring);
            if (t > 0.005f)
                using (var b = Theme.Gradient(RectangleF.Inflate(ring, 6 * S, 6 * S), Theme.AccentLight, Theme.AccentEnd, 90f))
                using (var p = new Pen(b, 9 * S) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    g.DrawArc(p, ring, -90, 359.9f * t);
            Theme.Txt(g, done + " of " + total, Theme.F(21, semibold: true), Theme.Text, new RectangleF(ring.X, ring.Y + 32 * S, d, 30 * S), Theme.H.Center);
            Theme.Txt(g, "set", Theme.F(12.5f), Theme.TextMuted, new RectangleF(ring.X, ring.Y + 60 * S, d, 20 * S), Theme.H.Center);

            float x = r.X + 172 * S, w = TilesX - 20 * S - x;
            Theme.Txt(g, AllDone ? "Your PC is set up for games" : total - done == 1 ? "One thing left to set" : (total - done) + " things left to set", Theme.F(19, semibold: true), Theme.Text, new RectangleF(x, r.Y + 24 * S, w, 28 * S));
            Theme.Txt(g, "Normal Windows settings, each with its own switch. Expect steadier frames, not a much higher FPS.",
                Theme.F(13), Theme.TextMuted, new RectangleF(x, r.Y + 54 * S, w, 40 * S), Theme.H.Left, false, true);

            PaintTiles(g);
        }

        float TilesX => Bounds.Right - Math.Min(480 * S, Bounds.Width * 0.4f);

        void PaintTiles(Graphics g)
        {
            var r = Bounds;
            var m = page.Meter;
            float gap = 10 * S, x0 = TilesX, pad = 16 * S;
            float w = (r.Right - pad - x0 - gap) / 2, h = (r.Height - 2 * pad - gap) / 2;
            RectangleF At(int i) => new RectangleF(x0 + (i % 2) * (w + gap), r.Y + pad + (i / 2) * (h + gap), w, h);
            const double GB = 1L << 30;
            var inv = System.Globalization.CultureInfo.InvariantCulture;

            Tile(g, At(0), "cpu", "Processor", m.Cpu < 0 ? "…" : Math.Round(m.Cpu * 100) + "%", m.Cpu, Theme.Accent);
            double mem = m.MemoryTotal == 0 ? -1 : m.MemoryUsed / (double)m.MemoryTotal;
            Tile(g, At(1), "mem", "Memory", mem < 0 ? "…" : (m.MemoryUsed / GB).ToString("0.0", inv) + " of " + Math.Round(m.MemoryTotal / GB) + " GB", mem, mem > 0.85 ? Theme.Amber : Theme.Accent);
            double disk = m.DiskTotal == 0 ? -1 : 1 - m.DiskFree / (double)m.DiskTotal;
            Tile(g, At(2), "disk", "Drive " + m.Drive, disk < 0 ? "…" : TempFiles.Size(m.DiskFree) + " free", disk, disk > 0.9 ? Theme.Amber : Theme.Accent);
            var scr = page.Displays.FirstOrDefault();
            Tile(g, At(3), "hz", "Screen", scr == null ? "…" : scr.Hz + " Hz", scr == null ? -1 : scr.Hz / (double)Math.Max(1, scr.MaxHz), scr != null && scr.CanGoFaster ? Theme.Amber : Theme.Accent);
        }

        void Tile(Graphics g, RectangleF r, string id, string name, string value, double fill, Color c)
        {
            Theme.FillRound(g, r, 12 * S, Theme.Black(70));
            Theme.StrokeRound(g, r, 12 * S, Theme.White(16), Math.Max(1, S));
            float p = 14 * S;
            Theme.Txt(g, name, Theme.F(12.5f), Theme.TextMuted, new RectangleF(r.X + p, r.Y + 9 * S, r.Width - 2 * p, 18 * S));
            Theme.Txt(g, value, Theme.F(16, semibold: true), Theme.Text, new RectangleF(r.X + p, r.Y + 26 * S, r.Width - 2 * p, 24 * S));
            var bar = new RectangleF(r.X + p, r.Bottom - 15 * S, r.Width - 2 * p, 4 * S);
            Theme.FillRound(g, bar, 2 * S, Theme.White(20));
            float t = (float)Math.Max(0, Math.Min(1, fill));
            if (t > 0.01f) Theme.FillRound(g, new RectangleF(bar.X, bar.Y, Math.Max(4 * S, bar.Width * t), bar.Height), 2 * S, c);
        }
    }

    /// <summary>An open program, how much memory it uses and a button to close it.</summary>
    public sealed class AppRow : Row
    {
        readonly Button close;
        readonly Func<OpenApp> get;
        readonly Func<long> most;

        public AppRow(Func<OpenApp> get, Func<long> most, Action<OpenApp> onClose)
        {
            this.get = get; this.most = most;
            H = 50;
            close = Add(new Button { Text = "Close", Style = BtnStyle.Ghost, Radius = 9, OnClick = () => { var a = get(); if (a != null) onClose(a); } });
        }

        public override void Layout(RectangleF r)
        {
            Bounds = r;
            close.Bounds = new RectangleF(r.Right - 72 * S, r.Y + (r.Height - 32 * S) / 2, 72 * S, 32 * S);
        }

        protected override void PaintSelf(Graphics g)
        {
            var a = get();
            if (a == null) return;
            var r = Bounds;
            float vw = 74 * S, right = close.Bounds.X - 10 * S;
            Theme.Txt(g, BoostPage.Pretty(a.Name), Theme.F(14), Theme.Text, new RectangleF(r.X, r.Y + 6 * S, right - vw - r.X, 24 * S));
            Theme.Txt(g, TempFiles.Size(a.Bytes), Theme.F(13), Theme.TextMuted, new RectangleF(right - vw, r.Y + 6 * S, vw, 24 * S), Theme.H.Right);
            var bar = new RectangleF(r.X, r.Y + 34 * S, right - r.X, 4 * S);
            Theme.FillRound(g, bar, 2 * S, Theme.White(16));
            float t = most() <= 0 ? 0 : a.Bytes / (float)most();
            Theme.FillRound(g, new RectangleF(bar.X, bar.Y, Math.Max(4 * S, bar.Width * t), bar.Height), 2 * S, Theme.WithAlpha(Theme.Blue, 210));
        }
    }

    /// <summary>One thing the PC check found, with a dot that says how bad it is.</summary>
    public sealed class FindingRow : Row
    {
        readonly ControlRow inner; readonly Finding f; readonly Widget none = new Label();
        public FindingRow(Finding f, Action fix) { this.f = f; inner = Add(new ControlRow(f.Title, () => f.Text, f.Button.Length > 0 && fix != null ? new Button { Text = f.Button, Style = BtnStyle.Secondary, OnClick = fix } : none, f.Button.Length > 0 ? Math.Max(76, 34 + f.Button.Length * 8) : 1, f.Button.Length > 0 ? 36 : 1)); }
        public override float Measure(float w) { float h = inner.Measure(w - 24 * S); H = h / S; return h; }
        public override void Layout(RectangleF r) { Bounds = r; inner.Layout(new RectangleF(r.X + 24 * S, r.Y, r.Width - 24 * S, r.Height)); }
        protected override void PaintSelf(Graphics g)
        {
            var c = f.Level == 2 ? Theme.Red : f.Level == 1 ? Theme.Amber : Theme.Green; float d = 8 * S; var at = new PointF(Bounds.X + 7 * S, Bounds.Y + 24 * S);
            Theme.RadialGlow(g, at, 11 * S, 11 * S, c, 70); using (var b = new SolidBrush(c)) g.FillEllipse(b, at.X - d / 2, at.Y - d / 2, d, d);
        }
    }

    /// <summary>Windows settings that help games, the screen's refresh rate, open programs and old files.</summary>
    public sealed class BoostPage : Page
    {
        ScrollPanel scroll;
        BoostHero hero;
        Section secCheck, secTune, secBack, secLook, secStart, secScreen, secApps, secClean;
        readonly List<Row> appRows = new List<Row>();

        public readonly SystemMeter Meter = new SystemMeter();
        public List<DisplayRate> Displays = new List<DisplayRate>();
        public List<OpenApp> Apps = new List<OpenApp>();
        public long TempBytes = -1;
        public int Done, Total;
        public List<Finding> Findings; public List<StartupApp> Startup = new List<StartupApp>(); static bool showFine, showStartup; string card = "";
        // the switches read Windows' settings, so look them up when something changes instead of on every frame
        readonly Dictionary<string, bool> on = new Dictionary<string, bool>();

        readonly System.Windows.Forms.Timer timer;
        int ticks, reading, scanning;
        const int MaxApps = 5;

        public BoostPage()
        {
            timer = new System.Windows.Forms.Timer { Interval = 1000 };
            timer.Tick += (s, e) => Tick();
        }

        // ---------------- reading ----------------

        static bool Showing => Ui.Form.Current == PageId.Boost && Ui.Form.Visible && Ui.Form.WindowState != FormWindowState.Minimized;

        void Tick()
        {
            if (!Showing) { timer.Stop(); return; } // costs nothing while you play
            if (Ui.Form.Rest()) return;
            Meter.Read();
            if (++ticks % 3 == 0) { ReadApps(); ReadSettings(); }
            Ui.Invalidate();
        }

        public override void Refreshed() => ReadSettings();
        public override void Release() { timer.Dispose(); }

        /// <summary>Called when the page opens and when the window comes back.</summary>
        public void Refresh()
        {
            ReadSettings();
            ReadDisplays();
            Meter.Read();
            Meter.ReadDisk();
            ReadApps();
            ScanTemp();
            CheckPc();
        }

        /// <summary>The slower questions: memory sticks, drives, driver and what starts with Windows.</summary>
        public void CheckPc()
        {
            if (!Native.IsWindows) return; var sys = Ctl.Boost.Sys; string game = Ctl.Settings.Games.FirstOrDefault(GameLauncher.IsRust) ?? Ctl.Settings.Games.FirstOrDefault() ?? "", path = game.Length == 0 ? "" : Ctl.Runs.SetupFor(game).Path;
            Work(() =>
            {
                if (path.Length == 0 && GameLauncher.IsRust(game)) path = GameLauncher.SteamFolder(GameLauncher.RustId);
                var f = PcCheck.Read(sys, path, GameWatch.Pretty(game)); var l = PcCheck.Look(f, DateTime.Now); var st = StartupApps.Read();
                return () => { string was = Look(Findings, Startup); Findings = l; Startup = st; card = f.Card; if (Look(l, st) != was) Rebuild(); };
            });
        }
        static string Look(List<Finding> f, List<StartupApp> s) => string.Join("|", (f ?? new List<Finding>()).Select(x => x.Id + x.Level + x.Text)) + string.Join("|", s.Select(x => x.Name + x.On));

        void Fix(Finding f)
        {
            switch (f.Fix)
            {
                case FixKind.Graphics: OpenSettings("ms-settings:display-advancedgraphics"); break;
                case FixKind.Update: OpenSettings("ms-settings:windowsupdate"); break;
                case FixKind.Clean: Ui.Form.ShowPage(PageId.Clean); break;
                case FixKind.Driver: OpenSettings(PcCheck.DriverPage(card)); break;
                case FixKind.Rate: { var d = Displays.FirstOrDefault(x => x.CanGoFaster); if (d != null) Faster(d); break; }
                case FixKind.Power: try { Ctl.Boost.Sys.PowerPlan = Booster.Balanced; Ui.Form.ShowToast("Back on the Balanced plan"); } catch { Ui.Form.ShowToast("Windows didn't allow that change"); } CheckPc(); break;
                case FixKind.Guide: Ui.Form.Confirm("Turning on XMP or EXPO", "Restart and press Del or F2 as the PC starts. Look for XMP, EXPO or DOCP on the first screen, pick profile 1, then save and exit (F10). If the PC won't start after, it goes back by itself after a few tries.", "Got it", () => { }); break;
            }
        }

        public void ReadSettings()
        {
            foreach (var t in Ctl.Boost.Usable) on[t.Id] = Ctl.Boost.IsOn(t);
            Done = Ctl.Boost.Done;
            Total = Ctl.Boost.Total;
        }

        bool IsOn(Tweak t) => on.TryGetValue(t.Id, out bool v) && v;

        static string Shape(List<DisplayRate> l) => string.Join(";", l.Select(d => d.Device + d.CanGoFaster));

        public void ReadDisplays()
        {
            string was = Shape(Displays);
            try { Displays = Ctl.Boost.Sys.Displays(); } catch (Exception ex) { Program.Log(ex, quiet: true); }
            if (Shape(Displays) != was) Rebuild();
        }

        static readonly HashSet<string> Hidden = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "explorer", "ApplicationFrameHost", "TextInputHost", "ShellExperienceHost", "StartMenuExperienceHost", "SearchHost", "SearchApp",
            "SystemSettings", "LockApp", "Taskmgr", "dwm", "csrss", "winlogon", "EasyAntiCheat", "EasyAntiCheat_EOS", "start_protected_game",
        };

        /// <summary>Open programs worth closing: not Windows' own, not a game and not this app.</summary>
        public static List<OpenApp> Closable(IEnumerable<OpenApp> all, IEnumerable<string> games, string me) =>
            all.Where(a => !Hidden.Contains(a.Name) && !GameWatch.Matches(games, a.Name) && !string.Equals(a.Name, me, StringComparison.OrdinalIgnoreCase))
               .OrderByDescending(a => a.Bytes).Take(MaxApps).ToList();

        void ReadApps()
        {
            if (Interlocked.Exchange(ref reading, 1) != 0) return;
            var sys = Ctl.Boost.Sys;
            var games = Ctl.Settings.Games.ToList();
            Work(() =>
            {
                List<OpenApp> l = null;
                try { l = Closable(sys.OpenApps(), games, AppInfo.Exe); }
                finally { reading = 0; }
                return () =>
                {
                    // don't move the rows around under the mouse
                    for (var w = Ui.Hover; w != null; w = w.Parent) if (w is AppRow) return;
                    int n = Apps.Count;
                    Apps = l;
                    if (n != l.Count) Relayout();
                };
            });
        }

        void ScanTemp()
        {
            if (!Native.IsWindows || Interlocked.Exchange(ref scanning, 1) != 0) return;
            Work(() =>
            {
                long n;
                try { n = TempFiles.Run(TempFiles.Folder, false, DateTime.UtcNow); } finally { scanning = 0; }
                return () => { TempBytes = n; Relayout(); };
            });
        }

        /// <summary>Runs work off the UI thread, then the returned action on it.</summary>
        internal static void Work(Func<Action> work)
        {
            if (!Native.IsWindows) { work()(); return; }
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    var then = work();
                    var f = Ui.Form;
                    if (f != null && f.IsHandleCreated && !f.IsDisposed) f.BeginInvoke(new Action(() => { then(); Ui.Invalidate(); }));
                }
                catch (Exception ex) { Program.Log(ex, quiet: true); }
            });
        }

        // ---------------- page ----------------

        public static string Pretty(string name)
        {
            switch (name.ToLowerInvariant())
            {
                case "chrome": return "Chrome";
                case "msedge": return "Edge";
                case "firefox": return "Firefox";
                case "opera": return "Opera";
                case "brave": return "Brave";
                case "discord": return "Discord";
                case "steamwebhelper": case "steam": return "Steam";
                case "epicgameslauncher": return "Epic Games";
                case "spotify": return "Spotify";
                case "obs64": return "OBS Studio";
                case "code": return "VS Code";
                case "ms-teams": case "teams": return "Teams";
                default: return name.Length > 0 && char.IsLower(name[0]) ? char.ToUpperInvariant(name[0]) + name.Substring(1) : name;
            }
        }

        public override void Build()
        {
            Children.Clear();
            appRows.Clear();
            scroll = Add(new ScrollPanel { Relayout = LayoutScroll });
            hero = scroll.Add(new BoostHero(this));

            secCheck = scroll.Add(new Section("Check", "What holds this PC back", Icons.Search, Theme.Amber));
            var bad = Findings?.Where(f => f.Level > 0).ToList(); var fine = Findings?.Where(f => f.Level == 0).ToList();
            if (Findings == null) secCheck.AddRow(new ControlRow("Looking…", () => "Memory, drives, driver and screen.", new Label(), 1, 1));
            else
            {
                foreach (var x in bad) { var f = x; secCheck.AddRow(new FindingRow(f, () => Fix(f))); }
                if (fine.Count > 0) secCheck.AddRow(new ControlRow(bad.Count == 0 ? "Everything looks good" : fine.Count + (fine.Count == 1 ? " thing is fine" : " things are fine"), () => showFine ? "" : string.Join(", ", fine.Select(f => f.Title)) + ".",
                    new Button { Text = showFine ? "Hide" : "Show", Style = BtnStyle.Ghost, OnClick = () => { showFine = !showFine; Rebuild(); } }, 76, 34));
                if (showFine) foreach (var f in fine) secCheck.AddRow(new FindingRow(f, null));
            }

            void Tweaks(Section sec, int group)
            {
                foreach (var tweak in Ctl.Boost.Usable.Where(x => x.Group == group))
                {
                    var t = tweak;
                    sec.AddRow(new ControlRow(t.Title, () => t.Desc, new Toggle { Get = () => IsOn(t), Set = v => SetTweak(t, v) }, 44, 24));
                    if (t.Id != "gamemode") continue;
                    sec.AddRow(new ControlRow("Full power while you play",
                        () => Ctl.Boost.PowerBlocked ?? "Uses the High performance plan while " + Ctl.GameNames + " is in front, so the processor doesn't slow down between frames. Your normal plan comes back when you stop.",
                        new Toggle { Get = () => Ctl.Settings.BoostPower && Ctl.Boost.PowerBlocked == null, Set = v => Ctl.SetBoostPower(v), EnabledWhen = () => Ctl.Boost.PowerBlocked == null }, 44, 24));
                }
            }
            Tweaks(secTune = scroll.Add(new Section("Tuning", "Set up for games", Icons.Gauge, Theme.Accent)), 0);
            Tweaks(secBack = scroll.Add(new Section("Background", "Less going on", Icons.Mute, Theme.Green)), 1);
            Tweaks(secLook = scroll.Add(new Section("Feel", "Windows itself", Icons.Brush, Theme.Blue)), 2);

            secStart = scroll.Add(new Section("Startup", Startup.Count == 0 ? "Starts with Windows" : Startup.Count(x => x.On) + " start with Windows", Icons.Power, Theme.Amber));
            foreach (var x in Startup.Take(showStartup ? 99 : 6))
            {
                var a = x;
                secStart.AddRow(new ControlRow(StartupApps.TitleOf(a), () => a.Shared ? "Set for everyone on this PC. Task Manager can switch it." : a.On ? "Starts when you sign in." : "Stays closed until you open it.",
                    new Toggle { Get = () => a.On, EnabledWhen = () => !a.Shared, Set = v => { if (!StartupApps.Set(a, v)) Ui.Form.ShowToast("Windows didn't allow that change"); Rebuild(); } }, 44, 24));
            }
            if (Startup.Count > 6) secStart.AddRow(new ControlRow(showStartup ? "That's all of them" : Startup.Count - 6 + " more", null, new Button { Text = showStartup ? "Show less" : "Show all", Style = BtnStyle.Ghost, OnClick = () => { showStartup = !showStartup; Rebuild(); } }, 100, 34));
            if (Startup.Any(x => x.Shared && x.On)) secStart.AddRow(new ControlRow("The ones you can't switch here", () => "They were set for everyone on this PC. Task Manager has their switch.", new Button { Text = "Open", Style = BtnStyle.Ghost, OnClick = () => { try { using (Process.Start(new ProcessStartInfo("taskmgr.exe", "/0 /startup") { UseShellExecute = true })) { } } catch { Ui.Form.ShowToast("Press Ctrl+Shift+Esc, then Startup apps"); } } }, 76, 34));
            secStart.FooterNote = () => Startup.Count == 0 ? "Nothing that can be switched here starts with Windows." : "Each one uses memory from the moment you sign in. Switching it off doesn't remove it. Leave on what your mouse, keyboard or headset came with.";

            secScreen = scroll.Add(new Section("Screen", "Refresh rate", Icons.Monitor, Theme.Blue));
            for (int i = 0; i < Displays.Count; i++)
            {
                var d = Displays[i];
                string name = Displays.Count == 1 ? "Your screen" : d.Primary ? "Main screen" : "Screen " + (i + 1);
                secScreen.AddRow(new ControlRow(name,
                    () => d.CanGoFaster ? d.Width + "×" + d.Height + " at " + d.Hz + " Hz, but it can do " + d.MaxHz + " Hz. Switching makes everything look smoother."
                        : d.Width + "×" + d.Height + " at " + d.Hz + " Hz, the fastest it offers at this size.",
                    new Button { Text = d.CanGoFaster ? "Use " + d.MaxHz + " Hz" : "Fastest", Style = d.CanGoFaster ? BtnStyle.Primary : BtnStyle.Secondary, EnabledWhen = () => d.CanGoFaster, OnClick = () => Faster(d) }, 118, 38));
            }

            secApps = scroll.Add(new Section("Open programs", "Using the most memory", Icons.Sliders, Theme.Blue));
            for (int i = 0; i < MaxApps; i++)
            {
                int n = i;
                appRows.Add(secApps.AddRow(new AppRow(() => n < Apps.Count ? Apps[n] : null, () => Apps.Count == 0 ? 0 : Apps[0].Bytes, CloseApp)));
            }
            secApps.FooterNote = () => Apps.Count == 0 ? "Nothing big is open." : "";

            secClean = scroll.Add(new Section("More", "Space and settings", Icons.Trash, Theme.Amber));
            secClean.AddRow(new ControlRow("Clean up", () => (TempBytes < 0 ? "Looking…" : TempBytes >= 1 << 20 ? TempFiles.Size(TempBytes) + " of old temporary files alone." : "No old temporary files right now.") + " Caches, big files and apps you don't want are there too.",
                new Button { Text = "Open", Style = BtnStyle.Primary, OnClick = () => Ui.Form.ShowPage(PageId.Clean) }, 100, 38));
            secClean.AddRow(new ControlRow("Startup apps from the Store", () => "Those have their switch in Windows' own settings.",
                new Button { Text = "Open", Style = BtnStyle.Secondary, OnClick = () => OpenSettings("ms-settings:startupapps") }, 100, 38));
            secClean.AddRow(new ControlRow("Windows graphics settings", () => "GPU scheduling, variable refresh rate and which graphics card each game uses.",
                new Button { Text = "Open", Style = BtnStyle.Secondary, OnClick = () => OpenSettings("ms-settings:display-advancedgraphics") }, 100, 38));
        }

        void Rebuild() { Build(); if (Ui.Form.Current == PageId.Boost) Ui.Form.DoLayout(); Ui.Invalidate(); }

        void SetTweak(Tweak t, bool v)
        {
            if (!Ctl.Boost.Set(t, v)) Ui.Form.ShowToast("Windows didn't allow that change");
            else if (v && t.Id == "recording") Ui.Form.ShowToast("Restart your game if it's open");
            ReadSettings();
            Ui.Invalidate();
        }

        void Faster(DisplayRate d)
        {
            if (!Ctl.Boost.TryFastest(d)) { Ui.Form.ShowToast("Your screen didn't accept " + d.MaxHz + " Hz"); return; }
            Ui.Form.OpenDialog(new KeepDialog("Keep " + d.MaxHz + " Hz?", "If the picture looks right, keep it.", 12, keep =>
            {
                if (!keep) Ctl.Boost.RevertHz();
                else Ui.Form.ShowToast(Ctl.Boost.KeepHz() ? "Now running at " + d.MaxHz + " Hz" : "Windows didn't save the new rate");
                ReadDisplays();
            }));
            ReadDisplays();
        }

        void CloseApp(OpenApp a)
        {
            string name = Pretty(a.Name);
            Ui.Form.Confirm("Close " + name + "?", "Same as pressing X on " + (a.Windows.Count > 1 ? "all " + a.Windows.Count + " of its windows" : "its window") + ". Save anything you're working on first.", "Close it", () =>
            {
                try { Ctl.Boost.Sys.AskToClose(a); } catch (Exception ex) { Program.Log(ex, quiet: true); }
                var t = new System.Windows.Forms.Timer { Interval = 4000 };
                t.Tick += (s, e) =>
                {
                    t.Dispose();
                    bool still = false;
                    try { still = Ctl.Boost.Sys.IsRunning(a.Name); } catch { }
                    Ui.Form.ShowToast(still ? name + " is still running, maybe in the tray" : name + " closed");
                    ReadApps();
                };
                t.Start();
            });
        }

        internal static void OpenSettings(string page)
        {
            try { Process.Start(new ProcessStartInfo(page) { UseShellExecute = true }); }
            catch { Ui.Form.ShowToast("Couldn't open Windows settings"); }
        }

        public override void Layout(RectangleF area)
        {
            Area = area;
            float top = area.Y + HeaderH * S;
            scroll.Bounds = new RectangleF(area.X, top, area.Width + 12 * S, area.Bottom + Under * S - top);
            LayoutScroll();
        }

        void LayoutScroll()
        {
            for (int i = 0; i < appRows.Count; i++) appRows[i].Visible = i < Apps.Count;
            secScreen.Visible = Displays.Count > 0;
            var r = scroll.Bounds;
            float gap = 16 * S, w = Area.Width, cw = (w - gap) / 2, y0 = r.Y - scroll.Offset, heroH = 180 * S;
            hero.Layout(new RectangleF(r.X, y0, w, heroH));
            y0 += heroH + gap;
            var y = new[] { y0, y0 };
            void Put(Section s, int col)
            {
                if (!s.Visible) return;
                float h = s.MeasureHeight(cw);
                s.Layout(new RectangleF(r.X + col * (cw + gap), y[col], cw, h));
                y[col] += h + gap;
            }
            Put(secCheck, 0);
            Put(secTune, 0);
            Put(secLook, 0);
            Put(secScreen, 1);
            Put(secApps, 1);
            Put(secStart, 1);
            Put(secBack, 1);
            Put(secClean, 1);
            scroll.ContentHeight = y.Max() - gap + scroll.Offset - r.Y + Under * S;
            if (scroll.Offset > scroll.MaxOffset) { scroll.ClampOffset(); LayoutScroll(); }
        }

        public override void Paint(Graphics g)
        {
            if (Native.IsWindows && !timer.Enabled)
            {
                timer.Start();
                Ui.Form.BeginInvoke(new Action(Refresh)); // not in the middle of painting: it can rebuild the page
            }
            PaintHeader(g, "Boost", "See what holds the PC back, and get Windows out of your game's way. Every switch can be put back.");
            base.Paint(g);
        }
    }
}
