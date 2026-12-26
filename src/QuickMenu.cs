using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Vivid
{
    public sealed class QuickSettings
    {
        public bool On { get; set; } = true;
        public Hotkey Key { get; set; } = new Hotkey(Keys.F10);
        /// <summary>0 left, 1 middle, 2 right.</summary>
        public int Place { get; set; } = 2;
        public int Size { get; set; } = 100;
        /// <summary>How solid it is, percent.</summary>
        public int Back { get; set; } = 88;
        /// <summary>Seconds without a key before it closes; 0 for never.</summary>
        public int Wait { get; set; } = 8;
        public List<string> Hide { get; set; } = new List<string>();

        public static readonly string[] Parts = { "Filter", "Crosshair", "Stats", "Screen", "Quiet", "Master", "Apps", "Music", "Timers", "Record", "Bass", "Balance" };
        public static readonly string[] PartNames = { "Filter", "Crosshair", "Stats overlay", "Resolution", "Quiet others", "Main volume", "App volumes", "Music", "Timers", "Recording", "Bass boost", "Game and chat" };

        public void Sanitize()
        {
            Key = Key ?? new Hotkey(); Place = Math.Max(0, Math.Min(2, Place)); Size = Math.Max(80, Math.Min(160, Size)); Back = Math.Max(40, Math.Min(100, Back)); Wait = Math.Max(0, Math.Min(60, Wait));
            Hide = (Hide ?? new List<string>()).Where(Parts.Contains).Distinct().ToList();
        }
        public QuickSettings With(int size) { var q = (QuickSettings)MemberwiseClone(); q.Size = size; return q; }
        public bool Shows(string p) => !Hide.Contains(p);
    }

    /// <summary>
    /// A small panel over the game. It never takes the keyboard away from the game: while it's open the arrow keys are
    /// ours, like any other hotkey, and the mouse works too whenever the game shows a cursor.
    /// </summary>
    public sealed class QuickMenu : IDisposable
    {
        public sealed class Item
        {
            public string Name; public Icons.Drawer Icon;
            public Func<string> Value;
            /// <summary>0–1 for a volume bar, otherwise null.</summary>
            public Func<double> Level;
            /// <summary>Lit up when something is on.</summary>
            public Func<bool> On;
            public Action<int> Change;
        }

        sealed class Panel : LayeredWindow
        {
            public Action<Point, MouseButtons> Down; public Action<Point> Over; public Action<int> Turn;
            public Panel() { ClickThrough = false; Text = AppInfo.Name + " quick menu"; }
            protected override void WndProc(ref Message m)
            {
                if (m.Msg == 0x21) { m.Result = new IntPtr(3); return; } // a click doesn't activate it, so the game stays in front
                base.WndProc(ref m);
            }
            protected override void OnMouseDown(MouseEventArgs e) => Down?.Invoke(e.Location, e.Button);
            protected override void OnMouseMove(MouseEventArgs e) => Over?.Invoke(e.Location);
            protected override void OnMouseWheel(MouseEventArgs e) => Turn?.Invoke(Math.Sign(e.Delta));
        }

        readonly AppController ctl; Panel win; readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 10 };
        List<Item> items = new List<Item>(); int at; float barY = -1, shown; bool open; DateTime used, lastTick; int second = -1; float[] pulse = new float[0];
        public bool Open => open;

        public QuickMenu(AppController c) { ctl = c; timer.Tick += (s, e) => Tick(); }
        QuickSettings S { get { var p = ctl.SpotOf("menu"); return p != null && p.Size > 0 ? ctl.Settings.Quick.With(p.Size) : ctl.Settings.Quick; } }

        // ---------------- what's in it ----------------

        public static List<Item> ItemsFor(AppController c, List<SoundApp> apps, SoundApp main)
        {
            var q = c.Settings.Quick; var l = new List<Item>();
            if (q.Shows("Filter")) l.Add(new Item { Name = "Filter", Icon = Icons.Sliders, Value = () => c.FilterShowing ? c.OnScreen.Name : "Off", On = () => c.FilterShowing, Change = d => StepFilter(c, d) });
            if (q.Shows("Crosshair")) l.Add(new Item { Name = "Crosshair", Icon = Icons.Crosshair, Value = () => CrosshairName(c), On = () => c.Cross.OnScreen, Change = d => StepCrosshair(c, d) });
            if (q.Shows("Stats")) l.Add(new Item { Name = "Stats overlay", Icon = Icons.Pulse, Value = () => c.StatsSwitch ? "On" : "Off", On = () => c.StatsSwitch, Change = d => c.SetStats(!c.StatsSwitch) });
            if (q.Shows("Screen") && (c.Settings.Screen.Picked || c.Screens.Yours != null)) l.Add(new Item { Name = "Resolution", Icon = Icons.Stretch, Value = () => c.Screens.Busy ? "Switching" : c.Screens.Wanted != null ? c.Screens.Wanted.Name : "Normal", On = () => c.Screens.Wanted != null, Change = d => c.ToggleStretch() });
            if (q.Shows("Quiet")) l.Add(new Item { Name = "Quiet others", Icon = Icons.Mute, Value = () => c.QuietNow ? "On" : "Off", On = () => c.QuietNow, Change = d => c.SetQuiet(!c.QuietNow) });
            var song = c.Extras?.Music.Now;
            if (q.Shows("Music") && song != null) l.Add(new Item { Name = "Music", Icon = Icons.Play, Value = () => c.Extras.Music.Now?.Title ?? "–", On = () => c.Extras.Music.Now?.Playing == true, Change = d => c.Extras.Music.Press(d) });
            if (q.Shows("Music") && song != null) l.Add(new Item { Name = "Play / pause", Icon = Icons.Speaker, Value = () => c.Extras.Music.Now?.Playing == true ? "Playing" : "Paused", On = () => c.Extras.Music.Now?.Playing == true, Change = d => c.Extras.Music.Press(0) });
            if (q.Shows("Record") && c.Settings.Clips.On) l.Add(new Item { Name = "Record", Icon = Icons.Film, Value = () => c.Clips.Filing ? Extras.Clock(c.Clips.FileSeconds) : "Start", On = () => c.Clips.Filing, Change = d => c.Clips.ToggleFile() });
            if (q.Shows("Timers") && c.Settings.Extras.TimersUsed) foreach (var t in c.Settings.Extras.Timers.Take(3)) { var x = t; l.Add(new Item { Name = x.Name, Icon = Icons.Clock, Value = () => { var r = c.Extras.Clocks.FirstOrDefault(k => k.Timer.Id == x.Id); return r == null ? "Start" : Extras.Clock((r.End - DateTime.UtcNow).TotalSeconds); }, On = () => c.Extras.IsRunning(x), Change = d => c.Extras.Toggle(x) }); }
            if (q.Shows("Bass") && c.Settings.Bass.On) l.Add(new Item { Name = "Bass", Icon = Icons.Pulse, Value = () => "+" + c.Settings.Bass.Gain.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " dB", Level = () => (c.Settings.Bass.Gain - 3) / 12, Change = d => { c.Settings.Bass.Gain = Math.Max(3, Math.Min(15, c.Settings.Bass.Gain + d)); c.Bass.Edited(); } });
            if (q.Shows("Balance") && apps != null && (c.Settings.Sound.Balance != 0 || apps.Any(c.Sound.IsChat))) l.Add(new Item { Name = "Chat / game", Icon = Icons.People, Value = () => Mixer.BalanceText(c.Settings.Sound.Balance), Level = () => (c.Settings.Sound.Balance + 100) / 200.0, Change = d => { c.Sound.SetBalance(c.Settings.Sound.Balance + d * 10); c.SaveSoon(); } });
            if (q.Shows("Master") && main != null) l.Add(new Item { Name = "Main volume", Icon = Icons.Speaker, Value = () => Pct(main.Volume), Level = () => main.Volume, Change = d => c.Sound.Sys.Master = main.Volume = Snap(main.Volume, d) });
            if (q.Shows("Apps") && apps != null)
                foreach (var a in apps.Where(a => !a.System).OrderByDescending(a => GameWatch.Matches(c.Settings.Games, a.Program)).ThenByDescending(a => a.Active).Take(5))
                { var x = a; l.Add(new Item { Name = x.Title, Icon = GameWatch.Matches(c.Settings.Games, x.Program) ? (Icons.Drawer)Icons.Pad : Icons.Speaker, Value = () => x.Muted ? "Muted" : Pct(x.Volume), Level = () => x.Muted ? 0 : x.Volume, Change = d => { if (x.Muted) c.Sound.SetMute(x, false); c.Sound.SetVolume(x, Snap(x.Volume, d)); } }); }
            return l;
        }
        static string Pct(double v) => Math.Round(v * 100) + "%";
        /// <summary>5% steps, landing on round numbers.</summary>
        public static double Snap(double v, int d) => Math.Max(0, Math.Min(1, (d > 0 ? Math.Floor(v * 20 + 1.001) : Math.Ceiling(v * 20 - 1.001)) / 20));
        static string CrosshairName(AppController c) => c.Cross.OnScreen ? c.Cross.ShownName : "Off";

        /// <summary>Off, one after another, and off again (0). From "off" the first step brings back the one you had, unless you just stepped onto "off".</summary>
        static int Next(string what, int now, int mine, int count, int d)
        {
            int n = count + 1; if (now == 0 && mine > 0 && edge != what) { edge = ""; return mine; }
            int i = ((now + d) % n + n) % n; edge = i == 0 ? what : ""; return i;
        }
        static string edge = ""; static (string id, string name, Sight sight) had;
        /// <summary>The menu opens: what you have now is what "off" goes back to.</summary>
        internal static void Fresh() { edge = ""; had = default; }

        public static void StepFilter(AppController c, int d)
        {
            // Off, then every filter
            var l = c.AllProfiles().Where(p => p.Id != Presets.CustomId || !c.ValuesOf(p).IsNeutral).ToList();
            string mine = c.Runs.OwnFilter && c.Runs.FilterPick.Length > 0 ? c.Runs.FilterPick : c.Runs.OwnFilter && c.Runs.Setup.Filter != "off" ? c.Runs.Setup.Filter : c.Settings.SelectedProfileId;
            int i = Next("filter", c.FilterShowing ? l.FindIndex(p => p.Id == c.OnScreen.Id) + 1 : 0, l.FindIndex(p => p.Id == mine) + 1, l.Count, d);
            if (i == 0) { c.SetFiltersOn(false); return; }
            c.Select(l[i - 1], fromHotkey: true);
        }

        public static void StepCrosshair(AppController c, int d)
        {
            var l = c.Cross.Lineup(); string id = c.Runs.Crosshair.Length > 0 && c.Runs.Crosshair != "mine" && c.Runs.Crosshair != "off" ? c.Runs.Crosshair : c.Settings.Crosshair.From;
            // the one you came with stays in the row, also when it isn't one of "My crosshairs"
            if (had.sight == null && c.Cross.ById(id) is Sight now) had = (id, c.Cross.NameById(id), now); if (had.sight != null && l.All(x => x.id != had.id)) l.Insert(0, had);
            int i = Next("crosshair", c.Cross.OnScreen ? Math.Max(0, l.FindIndex(x => x.id == id)) + 1 : 0, l.FindIndex(x => x.id == id) + 1, l.Count, d);
            if (i == 0) c.Cross.SetOn(false); else c.Cross.Use(l[i - 1].sight, l[i - 1].name, l[i - 1].id);
        }

        // ---------------- opening and keys ----------------

        public void Toggle(bool fromPad = false) { if (open) Close(); else { pad = fromPad; Show(); } }
        /// <summary>The controller moves in it: up and down with y, left and right with x.</summary>
        public void Press(int x, int y) { if (!open) return; used = DateTime.UtcNow; if (y != 0) Move(y); else Change(at, x); }
        bool pad;

        void Show()
        {
            if (!Native.IsWindows) return; Fresh();
            Fill(null, null);
            if (at >= items.Count) at = 0;
            ReadSound();
            if (items.Count == 0 && !S.Shows("Apps") && !S.Shows("Master")) return;
            open = true; barY = at; used = lastTick = DateTime.UtcNow;
            TakeKeys();
            timer.Interval = 10; timer.Start(); Tick();
        }

        void Fill(List<SoundApp> a, SoundApp main)
        {
            string was = at < items.Count ? items[at].Name : "";
            items = ItemsFor(ctl, a, main); Array.Resize(ref pulse, items.Count);
            int i = items.FindIndex(x => x.Name == was); if (i >= 0) at = i;
        }

        /// <summary>Asking Windows about sound can take a moment, so the menu is already open when the volumes arrive.</summary>
        void ReadSound()
        {
            if (!S.Shows("Apps") && !S.Shows("Master") && !S.Shows("Music")) return;
            var ui = System.Threading.SynchronizationContext.Current; bool wantApps = S.Shows("Apps");
            System.Threading.ThreadPool.QueueUserWorkItem(_ =>
            {
                List<SoundApp> a = null; double m = -1;
                try { m = ctl.Sound.Sys.Master; if (wantApps) a = ctl.Sound.Sys.Apps(); } catch { }
                if (ctl.Settings.Quick.Shows("Music")) ctl.Extras.Music.Ask();
                ui?.Post(o => { if (!open) return; Fill(a, m >= 0 ? new SoundApp { Volume = m } : null); timer.Interval = 10; second = -1; Tick(); }, null);
            });
        }

        public void Close() { if (!open) return; open = false; ctl.Hotkeys?.ClearExtra(); timer.Interval = 10; timer.Start(); }

        /// <summary>Also called after the normal hotkeys were registered again.</summary>
        public void TakeKeys()
        {
            if (!open || ctl.Hotkeys == null) return;
            ctl.Hotkeys.ClearExtra();
            void K(Keys k, Action a) => ctl.Hotkeys.AddExtra(k, () => { used = DateTime.UtcNow; a(); });
            K(Keys.Up, () => Move(-1)); K(Keys.Down, () => Move(1)); K(Keys.Left, () => Change(at, -1)); K(Keys.Right, () => Change(at, 1));
        }

        void Move(int d) { if (items.Count == 0) return; at = ((at + d) % items.Count + items.Count) % items.Count; timer.Interval = 10; timer.Start(); }
        void Change(int i, int d) { if (i < 0 || i >= items.Count) return; items[i].Change(d); pulse[i] = 1; timer.Interval = 10; timer.Start(); Draw(); }

        void Tick()
        {
            var now = DateTime.UtcNow; float dt = (float)Math.Min(.05, (now - lastTick).TotalSeconds); lastTick = now; bool move = ctl.Settings.Look.Motion;
            if (open && S.Wait > 0 && (now - used).TotalSeconds > S.Wait) Close();
            float to = open ? 1 : 0, k = move ? 1 - (float)Math.Exp(-dt * 15) : 1; bool still = true;
            if (Math.Abs(shown - to) > .004f) { shown += (to - shown) * k; still = false; } else shown = to;
            if (Math.Abs(barY - at) > .004f) { barY += (at - barY) * (move ? 1 - (float)Math.Exp(-dt * 20) : 1); still = false; } else barY = at;
            for (int i = 0; i < pulse.Length; i++) if (pulse[i] > 0) { pulse[i] = Math.Max(0, pulse[i] - dt * 4); still = false; }
            if (shown <= 0 && !open) { timer.Stop(); win?.Hide(); items = new List<Item>(); return; }
            int s = now.Second;
            if (!still || s != second) { second = s; Draw(); } // standing still: once a second, for the clock and FPS
            timer.Interval = still ? 200 : 10;
        }

        float U => Theme.Dpi * S.Size / 100f;
        int WidthOf(QuickSettings q) => (int)(344 * Theme.Dpi * q.Size / 100f);
        const float Head = 74, RowH = 46, Foot = 38;

        void Draw()
        {
            try
            {
                using (var b = Render(ctl, S, items, barY, pulse, ctl.Stats.Last, pad))
                {
                    IntPtr w = ctl.Games.FrontWindow; var scr = (w != IntPtr.Zero ? Screen.FromHandle(w) : Screen.PrimaryScreen).Bounds; float u = U; int slide = (int)((1 - shown) * 34 * u);
                    var to = OverlayEditor.Place(ctl, "menu", scr, b.Size); int side = to.X + to.Width / 2 < scr.X + scr.Width * .4 ? -1 : to.X + to.Width / 2 > scr.X + scr.Width * .6 ? 1 : 0, x = to.X + side * slide, y = to.Y + (side == 0 ? slide : 0);
                    if (win == null || win.IsDisposed) { win = new Panel(); win.Down = Down; win.Over = Over; win.Turn = d => { used = DateTime.UtcNow; Change(at, d); }; }
                    if (!win.Visible) { win.Bounds = new Rectangle(x, y, b.Width, b.Height); win.Show(); }
                    if (win.WindowState != FormWindowState.Normal || Native.IsIconic(win.Handle)) Native.ShowWindow(win.Handle, Native.SW_SHOWNOACTIVATE);
                    win.SetBitmap(b, x, y, (byte)(255 * Math.Min(1, shown)));
                    win.KeepOnTop();
                }
            }
            catch (Exception ex) { Program.Log(ex, quiet: true); }
        }

        int RowAt(Point p) { float y = p.Y / U - Head; int i = (int)Math.Floor(y / RowH); return y >= 0 && i < items.Count ? i : -1; }
        void Over(Point p) { int i = RowAt(p); if (i >= 0 && i != at) { at = i; used = DateTime.UtcNow; timer.Interval = 10; timer.Start(); } }
        void Down(Point p, MouseButtons b)
        {
            used = DateTime.UtcNow; int i = RowAt(p); if (i < 0) return; at = i;
            Change(i, b == MouseButtons.Right || p.X > win.Width * .45f && p.X < win.Width * .62f ? -1 : 1);
        }

        /// <summary>The panel as a picture (also the preview on the Quick menu page).</summary>
        public static Bitmap Render(AppController c, QuickSettings q, List<Item> items, float bar, float[] pulse, StatValues v, bool pad = false)
        {
            float u = Theme.Dpi * q.Size / 100f; int w = (int)(344 * u), h = (int)((Head + items.Count * RowH + Foot) * u);
            var b = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(b))
            using (var f1 = new Font(Theme.SemiboldFamily, 17 * u, FontStyle.Regular, GraphicsUnit.Pixel)) using (var f2 = new Font(Theme.SemiboldFamily, 13.5f * u, FontStyle.Regular, GraphicsUnit.Pixel))
            using (var f3 = new Font(Theme.RegularFamily, 12 * u, FontStyle.Regular, GraphicsUnit.Pixel)) using (var fm = new StringFormat(StringFormat.GenericTypographic) { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap, LineAlignment = StringAlignment.Center })
            {
                Theme.Prepare(g); var r = new RectangleF(.5f, .5f, w - 1, h - 1);
                void T(string s, Font f, Color col, float x, float y, float tw, float th, StringAlignment al = StringAlignment.Near) { fm.Alignment = al; using (var br = new SolidBrush(col)) g.DrawString(s, f, br, new RectangleF(x * u, y * u, tw * u, th * u), fm); }
                using (var path = Theme.Round(r, 18 * u))
                {
                    using (var br = new SolidBrush(Theme.WithAlpha(Theme.Solid, (int)(255 * q.Back / 100f)))) g.FillPath(br, path);
                    var st = g.Save(); g.SetClip(path); Theme.RadialGlow(g, new PointF(40 * u, 0), 260 * u, 130 * u, Theme.Accent, 50); g.Restore(st);
                    using (var p = new Pen(Theme.WithAlpha(Theme.Accent, 120), Math.Max(1, u))) g.DrawPath(p, path);
                }
                string game = c.Runs.Running;
                T(game.Length > 0 ? GameWatch.Pretty(game) : AppInfo.Name, f1, Theme.Text, 22, 15, 190, 24);
                T(game.Length > 0 ? "Playing for " + History.Time((int)(DateTime.Now - c.Runs.Since).TotalSeconds) : "Quick menu", f3, Theme.TextMuted, 22, 39, 190, 18);
                T(DateTime.Now.ToShortTimeString(), f2, Theme.Text, 200, 17, 122, 20, StringAlignment.Far);
                if (v.Fps > 0) T(Math.Round(v.Fps) + " FPS", f3, Theme.Accent, 200, 39, 122, 18, StringAlignment.Far);

                var hi = new RectangleF(9 * u, (Head + bar * RowH + 2) * u, w - 18 * u, (RowH - 4) * u);
                using (var br = Theme.Gradient(hi, Theme.WithAlpha(Theme.Accent, 72), Theme.WithAlpha(Theme.Accent, 20), 0f)) Theme.FillRound(g, hi, 11 * u, br);
                Theme.FillRound(g, new RectangleF(hi.X, hi.Y + 10 * u, 3 * u, hi.Height - 20 * u), 1.5f * u, Theme.Accent);
                for (int i = 0; i < items.Count; i++)
                {
                    var it = items[i]; float y = Head + i * RowH, near = Math.Max(0, 1 - Math.Abs(bar - i)), p = i < pulse.Length ? pulse[i] : 0; bool on = it.On?.Invoke() ?? true;
                    it.Icon(g, new RectangleF(24 * u, (y + 13.5f) * u, 19 * u, 19 * u), Theme.Mix(Theme.TextMuted, Theme.AccentLight, near));
                    T(it.Name, f2, Theme.Mix(Theme.TextMuted, Theme.Text, .55f + .45f * near), 56, y + 1, 118, RowH - 2);
                    var val = Theme.Mix(on ? Theme.Text : Theme.TextDim, Theme.Accent, p);
                    if (it.Level != null)
                    {
                        var bg = new RectangleF(176 * u, (y + RowH / 2 - 2.5f) * u, 92 * u, 5 * u); float lv = (float)Math.Max(0, Math.Min(1, it.Level()));
                        Theme.FillRound(g, bg, 2.5f * u, Theme.White(26)); if (lv > .01f) Theme.FillRound(g, new RectangleF(bg.X, bg.Y, Math.Max(5 * u, bg.Width * lv), bg.Height), 2.5f * u, Theme.Mix(Theme.TextMuted, Theme.Accent, .35f + .65f * near));
                        T(it.Value(), f3, val, 270, y + 1, 52, RowH - 2, StringAlignment.Far);
                    }
                    else
                    {
                        T(it.Value(), f2, val, 190, y + 1, 116, RowH - 2, StringAlignment.Center);
                        if (near > .02f) { var ac = Theme.WithAlpha(Theme.AccentLight, (int)(255 * near)); T("‹", f1, ac, 172, y, 14, RowH - 3, StringAlignment.Center); T("›", f1, ac, 310, y, 14, RowH - 3, StringAlignment.Center); }
                    }
                }
                using (var p = new Pen(Theme.White(22), Math.Max(1, u))) g.DrawLine(p, 20 * u, (Head + items.Count * RowH + 4) * u, w - 20 * u, (Head + items.Count * RowH + 4) * u);
                T(pad ? "D-pad  choose and change     B  close" : "↑ ↓  choose     ← →  change" + (q.Key.IsEmpty ? "" : "     " + q.Key + "  close"), f3, Theme.TextDim, 20, Head + items.Count * RowH + 6, 304, Foot - 10, StringAlignment.Center);
            }
            return b;
        }

        public void Dispose() { open = false; timer.Dispose(); if (win != null && !win.IsDisposed) win.Close(); }
    }
}
