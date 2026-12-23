using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Linq;
using System.Windows.Forms;

namespace Vivid
{
    /// <summary>Where you put something on the screen: 0–1 of the room it has, so it fits every resolution.</summary>
    public sealed class Spot
    {
        public double X { get; set; }
        public double Y { get; set; }
        /// <summary>Percent; 0 for the size set on its own page.</summary>
        public int Size { get; set; }

        public Rectangle In(Rectangle scr, Size s) => new Rectangle(scr.X + (int)Math.Round((scr.Width - s.Width) * X), scr.Y + (int)Math.Round((scr.Height - s.Height) * Y), s.Width, s.Height);
        public static Spot Of(Rectangle scr, Rectangle r, int size) => new Spot { X = Part(r.X - scr.X, scr.Width - r.Width), Y = Part(r.Y - scr.Y, scr.Height - r.Height), Size = size };
        static double Part(int at, int room) => room <= 0 ? 0 : Math.Round(Math.Max(0, Math.Min(1, at / (double)room)), 5);

        /// <summary>Drops things that aren't overlays or make no sense. Null when nothing is left.</summary>
        public static Dictionary<string, Spot> Clean(Dictionary<string, Spot> d)
        {
            if (d == null) return null; var r = new Dictionary<string, Spot>();
            foreach (var p in d) if (OverlayEditor.Ids.Contains(p.Key) && p.Value != null && p.Value.X >= 0 && p.Value.X <= 1 && p.Value.Y >= 0 && p.Value.Y <= 1) r[p.Key] = new Spot { X = p.Value.X, Y = p.Value.Y, Size = p.Value.Size <= 0 ? 0 : Math.Max(60, Math.Min(200, p.Value.Size)) };
            return r.Count == 0 ? null : r;
        }
    }

    /// <summary>
    /// Everything this app shows over a game, on your real screen, to drag and resize. One layout for everywhere and,
    /// if you want, another one for each game.
    /// </summary>
    public sealed class OverlayEditor : IDisposable
    {
        public static readonly string[] Ids = { "stats", "message", "menu", "notes", "timers", "music", "rec" };
        public static string NameOf(string id) => id == "stats" ? "Stats" : id == "menu" ? "Quick menu" : id == "notes" ? "Notes" : id == "timers" ? "Timers" : id == "music" ? "Music" : id == "rec" ? "Recording" : "Messages";
        static bool Small(string id) => id == "notes" || id == "timers" || id == "music" || id == "rec";
        static (int min, int max) Range(string id) => id == "stats" ? (70, 200) : id == "menu" ? (80, 160) : (70, 180);

        /// <summary>Where it goes when you haven't put it anywhere: the corner or side set on its page.</summary>
        public static Rectangle Usual(AppController c, string id, Rectangle scr, Size s)
        {
            int x, y;
            if (Small(id)) { int m = (int)(24 * Theme.Dpi); return new Rectangle(id == "rec" ? scr.X + (scr.Width - s.Width) / 2 : id == "timers" ? scr.Right - m - s.Width : scr.X + m, scr.Y + (int)(scr.Height * (id == "rec" ? .02 : id == "music" ? .2 : id == "notes" ? .34 : .28)), s.Width, s.Height); }
            if (id == "stats")
            {
                var t = c.Settings.Stats; int mx = (int)(t.GapX * Theme.Dpi), my = (int)(t.GapY * Theme.Dpi);
                x = t.Corner % 2 == 0 ? scr.X + mx : scr.Right - mx - s.Width; y = t.Corner < 2 ? scr.Y + my : scr.Bottom - my - s.Height;
            }
            else if (id == "menu") { var q = c.Settings.Quick; int m = (int)(28 * Theme.Dpi * q.Size / 100f); x = q.Place == 0 ? scr.X + m : q.Place == 1 ? scr.X + (scr.Width - s.Width) / 2 : scr.Right - m - s.Width; y = scr.Y + (scr.Height - s.Height) / 2; }
            else { var l = c.Settings.Look; int m = (int)(scr.Height * 0.055), col = l.OsdPlace % 3; x = col == 0 ? scr.X + m : col == 1 ? scr.X + (scr.Width - s.Width) / 2 : scr.Right - m - s.Width; y = l.OsdPlace > 2 ? scr.Bottom - m - (int)(scr.Height * 0.05) - s.Height : scr.Y + m; }
            return new Rectangle(x, y, s.Width, s.Height);
        }
        public static Rectangle Place(AppController c, string id, Rectangle scr, Size s) { var p = c.SpotOf(id); return p != null ? p.In(scr, s) : Usual(c, id, scr, s); }

        static Bitmap Draw(AppController c, string id, int size)
        {
            if (id == "rec") return Extras.Dot(size, "12:34"); if (Small(id)) return Extras.Sample(c.Settings.Extras, id, size);
            if (id == "stats") { var t = c.Settings.Stats.With(size); if (t.Show.Count == 0) t.Show = new List<string>(StatsSettings.Usual); return StatsOverlay.Render(t, StatsPage.Sample); }
            if (id == "message") return OsdToast.Render(c.Settings.Look.With(size), "Everything", "40%", Theme.Accent, .4);
            var apps = new List<SoundApp> { new SoundApp { Program = "RustClient", Title = "Rust", Volume = 1, Active = true }, new SoundApp { Program = "Discord", Title = "Discord", Volume = .8, Active = true } };
            return QuickMenu.Render(c, c.Settings.Quick.With(size), QuickMenu.ItemsFor(c, apps, new SoundApp { Volume = .6 }), 1, new float[0], StatsPage.Sample);
        }
        static int OwnSize(AppController c, string id) => Small(id) ? Extras.SizeOf(c.Settings.Extras, id) : id == "stats" ? c.Settings.Stats.Size : id == "menu" ? c.Settings.Quick.Size : c.Settings.Look.OsdSize;

        // ---------------- pieces ----------------

        sealed class Piece : LayeredWindow
        {
            public string Id; public int Percent; public Rectangle At; public bool Chosen, Moved; public Bitmap Pic; public static int Pad => (int)(7 * Theme.Dpi);
            public Action<Piece, MouseEventArgs> Down, Drag, Up; public Action<Piece, int> Turn;
            public Piece() { ClickThrough = false; }
            protected override void WndProc(ref Message m) { if (m.Msg == 0x21) { m.Result = new IntPtr(3); return; } base.WndProc(ref m); } // the shade keeps the keyboard
            protected override void OnMouseDown(MouseEventArgs e) => Down(this, e); protected override void OnMouseMove(MouseEventArgs e) { Cursor = Grip(e.Location) ? Cursors.SizeNWSE : Cursors.SizeAll; Drag(this, e); } protected override void OnMouseUp(MouseEventArgs e) => Up(this, e); protected override void OnMouseWheel(MouseEventArgs e) => Turn(this, Math.Sign(e.Delta));
            public bool Grip(Point p) => p.X > At.Width + Pad * 2 - Pad * 3 && p.Y > At.Height + Pad * 2 - Pad * 3;
            public Point Corner => new Point(At.X - Pad, At.Y - Pad);

            /// <summary>The overlay with a frame and a corner to pull.</summary>
            public Bitmap Framed()
            {
                int p = Pad; var b = new Bitmap(At.Width + 2 * p, At.Height + 2 * p, PixelFormat.Format32bppPArgb); float u = Theme.Dpi;
                using (var g = Graphics.FromImage(b))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias; g.Clear(Color.FromArgb(2, 0, 0, 0)); // almost nothing, but the mouse can grab it everywhere
                    g.DrawImage(Pic, p, p, Pic.Width, Pic.Height);
                    var r = new RectangleF(u, u, b.Width - 2 * u, b.Height - 2 * u); using (var pn = new Pen(Chosen ? Theme.Accent : Color.FromArgb(130, 255, 255, 255), Math.Max(1, (Chosen ? 1.6f : 1.1f) * u)) { DashPattern = Chosen ? new[] { 60f, .001f } : new[] { 4f, 4f } }) using (var path = Theme.Round(r, 10 * u)) g.DrawPath(pn, path);
                    if (Chosen) { float d = 11 * u; var h = new RectangleF(b.Width - d - u * .5f, b.Height - d - u * .5f, d, d); using (var br = new SolidBrush(Theme.Accent)) g.FillEllipse(br, h); using (var pn = new Pen(Color.FromArgb(200, 0, 0, 0), 1.4f * u)) g.DrawEllipse(pn, h); }
                }
                return b;
            }
            protected override void Dispose(bool d) { if (d) Pic?.Dispose(); base.Dispose(d); }
        }

        sealed class Shade : Form
        {
            public Action<Keys> Pressed; public Action<int> Turn; public Action Empty;
            public Shade(Rectangle r) { FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; Bounds = r; TopMost = true; BackColor = Color.Black; Opacity = .6; Text = AppInfo.Name + " overlay editor"; if (Program.AppIcon != null) Icon = Program.AppIcon; }
            protected override bool ProcessCmdKey(ref Message m, Keys k) { Pressed(k); return true; }
            protected override void OnMouseWheel(MouseEventArgs e) => Turn(Math.Sign(e.Delta)); protected override void OnMouseDown(MouseEventArgs e) => Empty();
        }

        sealed class Bar : LayeredWindow
        {
            public Action<Point> Clicked, Over; public Bar() { ClickThrough = false; }
            protected override void WndProc(ref Message m) { if (m.Msg == 0x21) { m.Result = new IntPtr(3); return; } base.WndProc(ref m); }
            protected override void OnMouseDown(MouseEventArgs e) => Clicked(e.Location); protected override void OnMouseMove(MouseEventArgs e) => Over(e.Location); protected override void OnMouseLeave(EventArgs e) => Over(new Point(-1, -1));
        }

        // ---------------- editing ----------------

        public static OverlayEditor Now { get; private set; }
        readonly AppController ctl; readonly Rectangle scr; readonly List<Piece> pieces = new List<Piece>(); Shade shade; Bar bar; LayeredWindow lineX, lineY; string scope; Piece held; bool sizing, closing; Point grab; Rectangle from; int fromSize; readonly Action closed;
        readonly Dictionary<string, Dictionary<string, Spot>> work = new Dictionary<string, Dictionary<string, Spot>>(StringComparer.OrdinalIgnoreCase); readonly List<string> scopes = new List<string>(); int hot = -1;

        public static void Open(AppController c, string game = "", Action closed = null)
        {
            if (Now != null || !Native.IsWindows) return;
            var h = c.GameInFront ? c.Games.FrontWindow : Ui.Form?.Handle ?? IntPtr.Zero; var s = h != IntPtr.Zero ? Screen.FromHandle(h) : Screen.PrimaryScreen;
            try { Now = new OverlayEditor(c, s.Bounds, game.Length > 0 ? game : c.GameInFront ? c.Runs.Running : "", closed); Now.Show(); } catch (Exception ex) { Program.Log(ex); Now?.Close(false); }
        }

        OverlayEditor(AppController c, Rectangle r, string game, Action closed)
        {
            ctl = c; scr = r; scope = game ?? ""; this.closed = closed; scopes.Add(""); work[""] = Copy(c.Settings.Layout);
            foreach (var g in c.Settings.Games.OrderByDescending(x => string.Equals(x, scope, StringComparison.OrdinalIgnoreCase)).Take(4)) { scopes.Add(g); work[g] = Copy(c.Settings.Setups.FirstOrDefault(s => string.Equals(s.Program, g, StringComparison.OrdinalIgnoreCase))?.Layout); }
            if (!work.ContainsKey(scope)) scope = "";
        }
        static Dictionary<string, Spot> Copy(Dictionary<string, Spot> d) => d == null ? new Dictionary<string, Spot>() : d.ToDictionary(p => p.Key, p => new Spot { X = p.Value.X, Y = p.Value.Y, Size = p.Value.Size });
        Spot Spotted(string id) => work[scope].TryGetValue(id, out var s) || work[""].TryGetValue(id, out s) ? s : null;
        IEnumerable<string> Shown => Ids.Where(i => i == "menu" ? ctl.Settings.Quick.On : i == "notes" ? ctl.Settings.Extras.Notes : i == "timers" ? ctl.Settings.Extras.TimersUsed : i == "rec" ? ctl.Settings.Clips.RecDot && ctl.Settings.Clips.On : i != "music" || ctl.Settings.Extras.Music);

        void Show()
        {
            ctl.Quick.Close(); ctl.Stats.Hidden = true; ctl.Stats.Sync(); ctl.Extras.Hidden = true; ctl.Extras.Sync();
            shade = new Shade(scr) { Pressed = Key, Turn = d => { if (Chosen != null) Resize(Chosen, Chosen.Percent + d * 5); }, Empty = () => Choose(null) };
            shade.FormClosed += (s, e) => { if (!closing) Close(false); }; shade.Show();
            LayeredWindow Line() { var l = new LayeredWindow(); l.Bounds = new Rectangle(scr.X, scr.Y, 1, 1); l.Show(shade); l.Hide(); return l; }
            lineX = Line(); lineY = Line();
            foreach (var id in Shown) { var p = new Piece { Id = id, Down = Down, Drag = Drag, Up = Up, Turn = (x, d) => { Choose(x); Resize(x, x.Percent + d * 5); } }; pieces.Add(p); Load(p); p.Bounds = new Rectangle(p.Corner, new Size(10, 10)); p.Show(shade); Paint(p); }
            bar = new Bar { Clicked = p => { int i = buttons.FindIndex(b => b.r.Contains(p)); if (i >= 0) buttons[i].act(); }, Over = p => { int i = buttons.FindIndex(b => b.r.Contains(p)); if (i != hot) { hot = i; bar.Cursor = i >= 0 ? Cursors.Hand : Cursors.Default; PaintBar(); } } };
            bar.Bounds = new Rectangle(scr.X, scr.Y, 10, 10); bar.Show(shade); PaintBar(); shade.Activate();
        }

        Piece Chosen => pieces.FirstOrDefault(p => p.Chosen);
        void Choose(Piece c) { foreach (var p in pieces) if (p.Chosen != (p == c)) { p.Chosen = p == c; Paint(p); } }

        void Load(Piece p)
        {
            var s = Spotted(p.Id); p.Percent = s != null && s.Size > 0 ? s.Size : OwnSize(ctl, p.Id); p.Pic?.Dispose(); p.Pic = Draw(ctl, p.Id, p.Percent); var sz = p.Pic.Size;
            p.At = s != null ? s.In(scr, sz) : Usual(ctl, p.Id, scr, sz); p.Moved = work[scope].ContainsKey(p.Id);
        }
        void Paint(Piece p) { using (var b = p.Framed()) p.SetBitmap(b, p.Corner.X, p.Corner.Y); }

        void Resize(Piece p, int percent)
        {
            var (min, max) = Range(p.Id); percent = Math.Max(min, Math.Min(max, percent)); if (percent == p.Percent) return;
            var old = p.At; var keep = Spot.Of(scr, old, 0); p.Percent = percent; p.Pic.Dispose(); p.Pic = Draw(ctl, p.Id, percent); var sz = p.Pic.Size;
            p.At = sizing ? Inside(new Rectangle(from.Location, sz)) : keep.In(scr, sz); Note(p); Paint(p); // the wheel keeps it against the edge it's at
        }
        Rectangle Inside(Rectangle r) => new Rectangle(Math.Max(scr.X, Math.Min(scr.Right - r.Width, r.X)), Math.Max(scr.Y, Math.Min(scr.Bottom - r.Height, r.Y)), r.Width, r.Height);
        void Note(Piece p) { p.Moved = true; work[scope][p.Id] = Spot.Of(scr, p.At, p.Percent == OwnSize(ctl, p.Id) ? 0 : p.Percent); }

        void Down(Piece p, MouseEventArgs e) { if (e.Button != MouseButtons.Left) return; Choose(p); held = p; sizing = p.Grip(e.Location); grab = Cursor.Position; from = p.At; fromSize = p.Percent; p.Capture = true; }
        void Drag(Piece p, MouseEventArgs e)
        {
            if (held != p) return; var c = Cursor.Position; int dx = c.X - grab.X, dy = c.Y - grab.Y;
            if (sizing) { double k = 1 + Math.Max(dx / (double)from.Width, dy / (double)from.Height); Resize(p, (int)Math.Round(fromSize * k)); return; }
            if (!p.Moved && Math.Abs(dx) + Math.Abs(dy) < 4) return;
            var r = Snap(Inside(new Rectangle(from.X + dx, from.Y + dy, from.Width, from.Height)), pieces.Where(x => x != p).Select(x => x.At), scr, (Control.ModifierKeys & Keys.Shift) != 0 ? 0 : (int)(9 * Theme.Dpi), out int gx, out int gy);
            p.At = r; p.Location = p.Corner; Guide(lineX, gx, true); Guide(lineY, gy, false); Note(p);
        }
        void Up(Piece p, MouseEventArgs e) { if (held == null) return; held = null; sizing = false; p.Capture = false; lineX.Hide(); lineY.Hide(); Paint(p); }

        /// <summary>Pulls it to the edges, a small margin from them, the middle, and lines with the others. gx and gy: where a line belongs, or int.MinValue.</summary>
        public static Rectangle Snap(Rectangle r, IEnumerable<Rectangle> others, Rectangle scr, int pull, out int gx, out int gy)
        {
            int m = (int)(14 * Theme.Dpi); var o = others.ToList();
            int One(int at, int len, int lo, int hi, IEnumerable<(int a, int b)> near, out int guide)
            {
                int best = pull + 1, to = at; guide = int.MinValue; int line = int.MinValue;
                void Try(int want, int mark) { int d = Math.Abs(want - at); if (d < best) { best = d; to = want; line = mark; } }
                Try(lo, int.MinValue); Try(hi - len, int.MinValue); Try(lo + m, lo + m); Try(hi - m - len, hi - m); Try((lo + hi - len) / 2, (lo + hi) / 2);
                foreach (var (a, b) in near) { Try(a, a); Try(b - len, b); Try((a + b - len) / 2, (a + b) / 2); }
                if (best <= pull) guide = line; return best <= pull ? to : at;
            }
            r.X = One(r.X, r.Width, scr.X, scr.Right, o.Select(x => (x.X, x.Right)), out gx); r.Y = One(r.Y, r.Height, scr.Y, scr.Bottom, o.Select(x => (x.Y, x.Bottom)), out gy); return r;
        }
        void Guide(LayeredWindow w, int at, bool upright)
        {
            if (at == int.MinValue) { if (w.Visible) w.Hide(); return; }
            if (w.Tag == null) { w.Tag = 1; using (var b = new Bitmap(upright ? 1 : scr.Width, upright ? scr.Height : 1, PixelFormat.Format32bppPArgb)) { using (var g = Graphics.FromImage(b)) g.Clear(Theme.WithAlpha(Theme.Accent, 170)); w.SetBitmap(b, scr.X, scr.Y); } }
            w.Location = upright ? new Point(Math.Min(at, scr.Right - 1), scr.Y) : new Point(scr.X, Math.Min(at, scr.Bottom - 1)); if (!w.Visible) w.Show();
        }

        void Key(Keys k)
        {
            var p = Chosen; int by = (k & Keys.Shift) != 0 ? 10 : 1; var c = k & Keys.KeyCode;
            if (c == Keys.Escape) { Close(false); return; } if (c == Keys.Enter) { Close(true); return; }
            if (c == Keys.Tab && pieces.Count > 0) { Choose(pieces[(pieces.IndexOf(p) + 1) % pieces.Count]); return; }
            if (p == null) return;
            if (c == Keys.Add || c == Keys.Oemplus) { Resize(p, p.Percent + 5); return; } if (c == Keys.Subtract || c == Keys.OemMinus) { Resize(p, p.Percent - 5); return; }
            int dx = c == Keys.Left ? -by : c == Keys.Right ? by : 0, dy = c == Keys.Up ? -by : c == Keys.Down ? by : 0; if (dx == 0 && dy == 0) return;
            p.At = Inside(new Rectangle(p.At.X + dx, p.At.Y + dy, p.At.Width, p.At.Height)); p.Location = p.Corner; Note(p);
        }

        // ---------------- the bar ----------------

        readonly List<(RectangleF r, Action act)> buttons = new List<(RectangleF, Action)>();
        void PaintBar() { using (var b = DrawBar()) bar.SetBitmap(b, scr.X + (scr.Width - b.Width) / 2, scr.Y + (int)(scr.Height * .62) - b.Height / 2); }

        Bitmap DrawBar()
        {
            float u = Theme.Dpi; buttons.Clear();
            using (var f1 = new Font(Theme.SemiboldFamily, 15 * u, FontStyle.Regular, GraphicsUnit.Pixel)) using (var f2 = new Font(Theme.RegularFamily, 13 * u, FontStyle.Regular, GraphicsUnit.Pixel)) using (var f3 = new Font(Theme.SemiboldFamily, 13 * u, FontStyle.Regular, GraphicsUnit.Pixel))
            using (var one = new Bitmap(1, 1)) using (var mg = Graphics.FromImage(one))
            {
                float W(string t, Font f) => mg.MeasureString(t, f, 9999, StringFormat.GenericTypographic).Width;
                string help = "Drag to move. Pull the corner or scroll to resize. Arrow keys nudge."; var tabs = scopes.Select(s => s.Length == 0 ? "Everywhere" : GameWatch.Pretty(s)).ToList();
                float pad = 22 * u, tabW = tabs.Sum(t => W(t, f3) + 34 * u), endW = 3 * 98 * u, w = Math.Max(W(help, f2), tabW + endW + 26 * u) + 2 * pad, h = 112 * u;
                var b = new Bitmap((int)w, (int)h, PixelFormat.Format32bppPArgb);
                using (var g = Graphics.FromImage(b))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit; var r = new RectangleF(.5f, .5f, b.Width - 1, b.Height - 1);
                    using (var path = Theme.Round(r, 18 * u)) { using (var br = new SolidBrush(Theme.WithAlpha(Theme.Solid, 250))) g.FillPath(br, path); using (var pn = new Pen(Theme.WithAlpha(Theme.Accent, 110), Math.Max(1, u))) g.DrawPath(pn, path); }
                    void T(string t, Font f, Color c, RectangleF q, bool mid) { using (var br = new SolidBrush(c)) using (var sf = new StringFormat(StringFormat.GenericTypographic) { LineAlignment = StringAlignment.Center, Alignment = mid ? StringAlignment.Center : StringAlignment.Near }) g.DrawString(t, f, br, q, sf); }
                    T("Overlay layout", f1, Theme.Text, new RectangleF(pad, 11 * u, w, 22 * u), false); T(help, f2, Theme.TextMuted, new RectangleF(pad, 33 * u, w, 18 * u), false);
                    float y = 63 * u, bh = 34 * u, x = pad;
                    void B(string t, float bw, bool on, bool main, Action act) { int i = buttons.Count; var q = new RectangleF(x, y, bw, bh); Theme.FillRound(g, q, 10 * u, main ? Theme.Accent : on ? Theme.WithAlpha(Theme.Accent, 60) : Theme.White(hot == i ? 26 : 12)); if (main && hot == i) Theme.FillRound(g, q, 10 * u, Theme.White(50)); if (!main) Theme.StrokeRound(g, q, 10 * u, on ? Theme.Accent : Theme.White(30), Math.Max(1, u)); T(t, f3, main ? Theme.OnAccent : on ? Theme.AccentLight : Theme.Text, q, true); buttons.Add((q, act)); x += bw + 6 * u; }
                    for (int i = 0; i < tabs.Count; i++) { string s = scopes[i]; B(tabs[i], W(tabs[i], f3) + 28 * u, s == scope, false, () => { scope = s; foreach (var p in pieces) { Load(p); Paint(p); } PaintBar(); }); }
                    x = w - pad - endW + 6 * u; B("Reset", 92 * u, false, false, () => { work[scope].Clear(); foreach (var p in pieces) { Load(p); Paint(p); } PaintBar(); }); B("Cancel", 92 * u, false, false, () => Close(false)); B("Done", 92 * u, false, true, () => Close(true));
                }
                return b;
            }
        }

        void Close(bool keep)
        {
            if (closing) return; closing = true;
            if (keep)
            {
                ctl.Settings.Layout = Spot.Clean(work[""]);
                foreach (var s in scopes.Where(s => s.Length > 0)) { var l = Spot.Clean(work[s]); if (l != null || ctl.Settings.Setups.Any(x => string.Equals(x.Program, s, StringComparison.OrdinalIgnoreCase))) ctl.Runs.SetupFor(s).Layout = l; }
                ctl.SaveSoon();
            }
            Now = null; Dispose(); ctl.Stats.Hidden = false; ctl.Stats.Sync(); ctl.Extras.Hidden = false; ctl.Extras.Sync(); ctl.RaiseChanged(); closed?.Invoke();
        }
        public void Dispose() { foreach (var p in pieces) p.Close(); pieces.Clear(); foreach (var w in new Form[] { bar, lineX, lineY, shade }) if (w != null && !w.IsDisposed) w.Close(); }

        /// <summary>The whole editor as a picture, for previews and tests.</summary>
        public static Bitmap Picture(AppController c, Rectangle scr, string game, Image back)
        {
            var e = new OverlayEditor(c, scr, game, null); var b = new Bitmap(scr.Width, scr.Height, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(b))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic; if (back != null) Scene.DrawCover(g, back, new RectangleF(0, 0, scr.Width, scr.Height)); using (var br = new SolidBrush(Color.FromArgb(153, 0, 0, 0))) g.FillRectangle(br, 0, 0, scr.Width, scr.Height);
                foreach (var id in e.Shown) using (var p = new Piece { Id = id, Chosen = id == "stats" }) { e.Load(p); using (var f = p.Framed()) g.DrawImage(f, p.Corner.X - scr.X, p.Corner.Y - scr.Y, f.Width, f.Height); }
                using (var q = e.DrawBar()) g.DrawImage(q, (scr.Width - q.Width) / 2, (int)(scr.Height * .62) - q.Height / 2, q.Width, q.Height);
            }
            return b;
        }
    }
}
