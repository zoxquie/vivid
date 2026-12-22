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
            Theme.Txt(g, "Normal Windows settings, each with its own switch below. Mostly it means steadier frames, not a much higher FPS number.",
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

    /// <summary>Windows settings that help games, the screen's refresh rate, open programs and old files.</summary>
    public sealed class BoostPage : Page
    {
        ScrollPanel scroll;
        BoostHero hero;
        Section secTune, secScreen, secApps, secClean;
        readonly List<Row> appRows = new List<Row>();

        public readonly SystemMeter Meter = new SystemMeter();
        public List<DisplayRate> Displays = new List<DisplayRate>();
        public List<OpenApp> Apps = new List<OpenApp>();
        public long TempBytes = -1;
        public int Done, Total;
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
        }

        public void ReadSettings()
        {
            foreach (var t in Booster.Tweaks) on[t.Id] = Ctl.Boost.IsOn(t);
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
                try { string me; using (var p = Process.GetCurrentProcess()) me = p.ProcessName; l = Closable(sys.OpenApps(), games, me); }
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

        void Clean()
        {
            if (Interlocked.Exchange(ref scanning, 1) != 0) return;
            Ui.Form.ShowToast("Cleaning…");
            Work(() =>
            {
                long n;
                try { n = TempFiles.Run(TempFiles.Folder, true, DateTime.UtcNow); } finally { scanning = 0; }
                return () => { Ui.Form.ShowToast("Freed " + TempFiles.Size(n)); Meter.ReadDisk(); ScanTemp(); };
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

            secTune = scroll.Add(new Section("Tuning", "Set up for games", Icons.Gauge, Theme.Accent));
            foreach (var tweak in Booster.Tweaks)
            {
                var t = tweak;
                secTune.AddRow(new ControlRow(t.Title, () => t.Desc, new Toggle { Get = () => IsOn(t), Set = v => SetTweak(t, v) }, 44, 24));
                if (t.Id != "gamemode") continue;
                secTune.AddRow(new ControlRow("Full power while you play",
                    () => Ctl.Boost.PowerBlocked ?? "Uses the High performance plan while " + Ctl.GameNames + " is in front, so the processor doesn't slow down between frames. Your normal plan comes back when you stop.",
                    new Toggle { Get = () => Ctl.Settings.BoostPower && Ctl.Boost.PowerBlocked == null, Set = v => Ctl.SetBoostPower(v), EnabledWhen = () => Ctl.Boost.PowerBlocked == null }, 44, 24));
            }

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

            secClean = scroll.Add(new Section("Cleanup", "Space and startup", Icons.Trash, Theme.Amber));
            secClean.AddRow(new ControlRow("Old temporary files",
                () => (TempBytes < 0 ? "Looking…" : TempBytes < 1 << 20 ? "Nothing worth cleaning." : TempFiles.Size(TempBytes) + " that no program has touched for a week.") + " This frees space. It doesn't raise FPS.",
                new Button { Text = "Clean", Style = BtnStyle.Secondary, EnabledWhen = () => TempBytes >= 1 << 20, OnClick = () => Ui.Form.Confirm("Delete old temporary files", "Deletes " + TempFiles.Size(TempBytes) + " from your temp folder that nothing has touched for a week. This can't be undone.", "Delete", Clean) }, 100, 38));
            secClean.AddRow(new ControlRow("Startup programs", () => "Fewer programs starting with Windows means more memory left for your game. Turn off the ones you don't need.",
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

        static void OpenSettings(string page)
        {
            try { Process.Start(new ProcessStartInfo(page) { UseShellExecute = true }); }
            catch { Ui.Form.ShowToast("Couldn't open Windows settings"); }
        }

        public override void Layout(RectangleF area)
        {
            Area = area;
            float top = area.Y + HeaderH * S;
            scroll.Bounds = new RectangleF(area.X, top, area.Width + 12 * S, area.Bottom - top);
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
            Put(secTune, 0);
            Put(secClean, 0);
            Put(secScreen, 1);
            Put(secApps, 1);
            scroll.ContentHeight = y.Max() - gap + scroll.Offset - r.Y;
            if (scroll.Offset > scroll.MaxOffset) { scroll.ClampOffset(); LayoutScroll(); }
        }

        public override void Paint(Graphics g)
        {
            if (Native.IsWindows && !timer.Enabled)
            {
                timer.Start();
                Ui.Form.BeginInvoke(new Action(Refresh)); // not in the middle of painting: it can rebuild the page
            }
            PaintHeader(g, "Boost", "Get Windows out of your game's way. No admin needed, and every setting can be put back.");
            base.Paint(g);
        }
    }
}
