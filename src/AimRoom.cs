using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace Vivid
{
    /// <summary>The trainer's own window: full screen, its own thread, and the mouse read directly so it turns exactly like in the game.</summary>
    public sealed class AimRoom : Form
    {
        public sealed class Start { public AimSettings S; public Rectangle Screen; public Sight Cross; public Color Accent = Color.White, Hot = Color.White, Ink = Color.White, Dim = Color.Gray; public string Bold = "Segoe UI", Plain = "Segoe UI"; public float Dpi = 1; public Action<AimScore> Ended; public Action<bool, string> Closed; public Action<string> Say; }

        [StructLayout(LayoutKind.Sequential)] struct Edges { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] struct RawDevice { public ushort Page, Use; public uint Flags; public IntPtr Window; }
        [DllImport("user32.dll", SetLastError = true)] static extern bool RegisterRawInputDevices(RawDevice[] d, uint n, uint size);
        [DllImport("user32.dll")] static extern uint GetRawInputData(IntPtr h, uint what, IntPtr data, ref uint size, uint header);
        [DllImport("user32.dll")] static extern bool ClipCursor(ref Edges r); [DllImport("user32.dll", EntryPoint = "ClipCursor")] static extern bool FreeCursor(IntPtr none);

        readonly Start go; Gpu gpu; IntPtr shader, constants; Gpu.Tex hud, card, cross; Size hudSize, cardSize; readonly float[] v = new float[(9 + 16) * 4]; AimRun run; readonly Stopwatch clock = Stopwatch.StartNew(); double last, said = -1, flash; bool held, over, inFront; long dx, dy; string trouble = ""; int round; float cardShow = 1; double endedAt; AimScore result, best, top; readonly double step;
        readonly System.Media.SoundPlayer hit, miss; readonly IntPtr raw = Marshal.AllocHGlobal(128);
        static int running; public static bool Running => running != 0;

        public static bool Open(Start s)
        {
            if (!Native.IsWindows || Interlocked.CompareExchange(ref running, 1, 0) != 0) return false;
            var t = new Thread(() => { string bad = ""; bool played = false; try { using (var f = new AimRoom(s)) { f.Loop(); bad = f.trouble; played = f.round > 0; } } catch (Exception ex) { Program.Log(ex); bad = "It couldn't open. It needs a graphics card with DirectX 10 or newer."; } finally { running = 0; s.Closed?.Invoke(played, bad); } }) { IsBackground = true, Name = "Aim trainer" };
            t.SetApartmentState(ApartmentState.STA); t.Start(); return true;
        }

        AimRoom(Start s)
        {
            go = s; top = s.S.Best(s.S.Mode, s.S.Seconds, s.S.Size); step = AimGame.Of(s.S.From).Step(s.S.Sens, s.S.Dpi); Text = AppInfo.Name + " aim trainer"; FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.Manual; Bounds = s.Screen; TopMost = true; ShowInTaskbar = false; BackColor = Color.Black; SetStyle(ControlStyles.Opaque | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true); if (s.S.Sound) { hit = Blip(1180, 1760, .055, .5); miss = Blip(190, 150, .05, .28); }
        }
        protected override bool ShowWithoutActivation => false; protected override void OnPaint(PaintEventArgs e) { } protected override void OnPaintBackground(PaintEventArgs e) { }

        /// <summary>A short tone that slides from one pitch to another.</summary>
        public static byte[] Tone(double from, double to, double seconds, double loud)
        {
            int rate = 44100, n = (int)(rate * seconds); var m = new MemoryStream(); var w = new BinaryWriter(m); w.Write(new[] { 'R', 'I', 'F', 'F' }); w.Write(36 + n * 2); w.Write("WAVEfmt ".ToCharArray()); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16); w.Write("data".ToCharArray()); w.Write(n * 2);
            double a = 0; for (int i = 0; i < n; i++) { double t = i / (double)n; a += (from + (to - from) * t) / rate * 2 * Math.PI; double env = Math.Min(1, t * 24) * Math.Pow(1 - t, 1.8); w.Write((short)(Math.Sin(a) * env * loud * 26000)); } w.Flush(); return m.ToArray();
        }
        static System.Media.SoundPlayer Blip(double from, double to, double s, double loud) { try { var p = new System.Media.SoundPlayer(new MemoryStream(Tone(from, to, s, loud))); p.Load(); return p; } catch { return null; } }

        void Raw(bool on) { var d = new[] { new RawDevice { Page = 1, Use = 2, Flags = on ? 0u : 1u, Window = on ? Handle : IntPtr.Zero } }; RegisterRawInputDevices(d, 1, (uint)Marshal.SizeOf(typeof(RawDevice))); }
        void Hold(bool on) { if (on) { var c = new Point(Left + Width / 2, Top + Height / 2); Cursor.Position = c; var r = new Edges { Left = c.X, Top = c.Y, Right = c.X + 1, Bottom = c.Y + 1 }; ClipCursor(ref r); } else FreeCursor(IntPtr.Zero); }

        protected override unsafe void WndProc(ref Message m)
        {
            if (m.Msg == 0x00FF)
            {
                uint size = 128; if (GetRawInputData(m.LParam, 0x10000003, raw, ref size, (uint)(IntPtr.Size == 8 ? 24 : 16)) != uint.MaxValue && *(int*)raw == 0)
                {
                    byte* p = (byte*)raw + (IntPtr.Size == 8 ? 24 : 16); ushort flags = *(ushort*)p, keys = *(ushort*)(p + 4); if ((flags & 1) == 0) { dx += *(int*)(p + 12); dy += *(int*)(p + 16); }
                    if ((keys & 1) != 0) { Look(); held = true; Click_(); } if ((keys & 2) != 0) held = false; // where you aimed at the moment of the click counts
                }
            }
            base.WndProc(ref m);
        }
        protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Escape) over = true; else if (e.KeyCode == Keys.R && run != null) Again(); e.Handled = true; }
        protected override void OnDeactivate(EventArgs e) { base.OnDeactivate(e); if (inFront) over = true; }
        protected override void OnFormClosing(FormClosingEventArgs e) { over = true; base.OnFormClosing(e); }

        void Again() { run = new AimRun(go.S.Mode, go.S.Seconds, go.S.Size, Environment.TickCount); said = -1; result = null; held = false; best = top; Card(); }
        void Look() { if (dx != 0 || dy != 0) { run.Turn(dx * step, -dy * step); dx = dy = 0; } }
        void Click_()
        {
            if (run.State == AimRun.Phase.Done) { if (clock.Elapsed.TotalSeconds - endedAt > .7) Again(); return; } bool ready = run.State == AimRun.Phase.Ready, ok = run.Shoot(); if (ready && !ok) return; if (ready) round++; if (run.Mode != 2) { (ok ? hit : miss)?.Play(); if (!ok) flash = 1; } said = -1;
        }

        void Loop()
        {
            Show(); Activate(); Native.SetForegroundWindow(Handle); inFront = true; gpu = new Gpu(Handle, ClientSize.Width, ClientSize.Height);
            try
            {
                shader = gpu.Shader("PS_Aim"); constants = gpu.Constants(v.Length); hudSize = new Size((int)(560 * go.Dpi), (int)(84 * go.Dpi)); cardSize = new Size((int)(620 * go.Dpi), (int)(250 * go.Dpi)); hud = gpu.Texture(hudSize.Width, hudSize.Height); card = gpu.Texture(cardSize.Width, cardSize.Height); Cross(); Raw(true); Hold(true); Cursor.Hide(); Again(); last = clock.Elapsed.TotalSeconds; int hid = 0;
                while (!over && !IsDisposed)
                {
                    Application.DoEvents(); if (over) break; double now = clock.Elapsed.TotalSeconds, dt = Math.Min(.1, now - last); last = now; Look(); bool was = run.State == AimRun.Phase.Going; run.Step(dt, held);
                    if (was && run.State == AimRun.Phase.Done) { endedAt = now; result = run.Score((long)(DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalSeconds); go.Ended?.Invoke(result); Card(); if (top == null || result.Points > top.Points) top = result; }
                    float want = run.State == AimRun.Phase.Going ? 0 : 1; cardShow += (want - cardShow) * (1 - (float)Math.Exp(-dt * 14)); flash = Math.Max(0, flash - dt * 4); double s = Math.Ceiling(run.Left * 10) + run.Hits * 1000.0 + run.Shots * 1e7 + (On ? 5e11 : 0); if (s != said) { said = s; Hud(); }
                    Draw(now); if (!gpu.Present(1)) { Thread.Sleep(50); if (++hid > 40) break; } else hid = 0;
                }
            }
            finally { inFront = false; Raw(false); Hold(false); Cursor.Show(); Hide(); hit?.Dispose(); miss?.Dispose(); Gpu.Release(shader); Gpu.Release(constants); gpu.Free(hud); gpu.Free(card); gpu.Free(cross); gpu.Dispose(); gpu = null; Marshal.FreeHGlobal(raw); }
        }

        // ---------------- drawing ----------------

        void V4(int i, float x, float y, float z, float w) { v[i * 4] = x; v[i * 4 + 1] = y; v[i * 4 + 2] = z; v[i * 4 + 3] = w; }
        void Rgb(int i, Color c, float w) => V4(i, c.R / 255f, c.G / 255f, c.B / 255f, w);
        void Draw(double now)
        {
            float w = gpu.Width, h = gpu.Height; double k = Math.PI / 180, fov = go.S.Fov * k; float tan = (float)(Math.Tan(fov / 2) / (16.0 / 9)); // the same up and down on every shape of screen, like most shooters
            double y = run.Yaw * k, p = run.Pitch * k; float sy = (float)Math.Sin(y), cy = (float)Math.Cos(y), sp = (float)Math.Sin(p), cp = (float)Math.Cos(p); V4(0, w, h, tan, (float)(now % 1000)); V4(1, sy * cp, sp, cy * cp, 0); V4(2, cy, 0, -sy, 0); V4(3, -sy * sp, cp, -cy * sp, 0); Rgb(4, go.Accent, 0); V4(5, 16, 8, 22, Math.Min(1, Math.Max(0, cardShow)));
            V4(6, (int)((w - hudSize.Width) / 2), (int)(18 * go.Dpi), hudSize.Width, hudSize.Height); V4(7, (int)((w - cardSize.Width) / 2), (int)(h * .5f + 70 * go.Dpi), cardSize.Width, cardSize.Height); if (cross != null) V4(8, (int)((w - cross.W) / 2), (int)((h - cross.H) / 2), cross.W, cross.H); else V4(8, -9, -9, 1, 1);
            for (int i = 0; i < 8; i++)
            {
                if (i >= run.Targets.Count) { V4(9 + i, 0, 0, 1, 0); V4(17 + i, 0, 0, 0, 0); continue; } var t = run.Targets[i]; double ty = t.Yaw * k, tp = t.Pitch * k, d = 18, grow = t.Alive ? Math.Min(1, .55 + (run.Time - t.Born) * 6) : 1; bool on = run.Mode == 2 && held && run.State == AimRun.Phase.Going && run.Under() == t;
                V4(9 + i, (float)(Math.Sin(ty) * Math.Cos(tp) * d), (float)(Math.Sin(tp) * d), (float)(Math.Cos(ty) * Math.Cos(tp) * d), (float)(d * Math.Sin(t.Radius * k) * grow)); Rgb(17 + i, on ? go.Hot : go.Accent, t.Alive ? 1 : 1 + (float)Math.Min(1, (run.Time - t.Gone) / .35) * .999f + .001f);
            }
            gpu.Set(constants, v); gpu.Target(null); gpu.Draw(shader, IntPtr.Zero, constants, hud, card, cross);
        }

        void Put(Gpu.Tex t, Action<Graphics> paint)
        {
            using (var b = new Bitmap(t.W, t.H, PixelFormat.Format32bppPArgb)) { using (var g = Graphics.FromImage(b)) { g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias; paint(g); } Put(t, b); }
        }
        void Put(Gpu.Tex t, Bitmap b) { var d = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb); try { gpu.Upload(t, d.Scan0, d.Stride, 0, 0, b.Width, b.Height); } finally { b.UnlockBits(d); } }
        /// <summary>Your own crosshair, as big as on the desktop.</summary>
        void Cross() { Bitmap b = null; try { if (go.Cross != null) b = SightDraw.Render(go.Cross, 1); } catch (Exception ex) { Program.Log(ex, quiet: true); } if (b == null) { b = new Bitmap(9, 9, PixelFormat.Format32bppPArgb); using (var g = Graphics.FromImage(b)) { g.SmoothingMode = SmoothingMode.AntiAlias; g.FillEllipse(Brushes.Black, .5f, .5f, 8, 8); g.FillEllipse(Brushes.White, 2, 2, 5, 5); } } using (b) { cross = gpu.Texture(b.Width, b.Height); Put(cross, b); } }

        void Text_(Graphics g, string s, bool bold, float px, Color c, RectangleF r, StringAlignment a = StringAlignment.Center) { using (var f = new Font(bold ? go.Bold : go.Plain, px * go.Dpi, GraphicsUnit.Pixel)) using (var b = new SolidBrush(c)) using (var sf = new StringFormat(StringFormat.GenericTypographic) { Alignment = a, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap }) g.DrawString(s, f, b, new RectangleF(r.X * go.Dpi, r.Y * go.Dpi, r.Width * go.Dpi, r.Height * go.Dpi), sf); }
        void Plate(Graphics g, float w, float h, int alpha) { using (var p = Theme.Round(new RectangleF(.5f, .5f, w - 1, h - 1), 18 * go.Dpi)) { using (var b = new SolidBrush(Color.FromArgb(alpha, 8, 14, 20))) g.FillPath(b, p); using (var q = new Pen(Color.FromArgb(40, 255, 255, 255), Math.Max(1, go.Dpi))) g.DrawPath(q, p); } }
        bool On => run.Mode == 2 && held && run.State == AimRun.Phase.Going && run.Under() != null;
        void Hud() => Put(hud, g =>
        {
            Plate(g, hudSize.Width, hudSize.Height, 150); bool follow = run.Mode == 2; string[] big = { Math.Ceiling(run.Left).ToString("0"), follow ? Math.Round(run.OnTarget * 100) + "%" : run.Hits.ToString(), follow ? (On ? "yes" : "no") : run.Shots == 0 ? "–" : Math.Round(run.Hits * 100.0 / run.Shots) + "%" }, small = { "seconds", follow ? "on target" : "hits", follow ? "on it now" : "accuracy" };
            for (int i = 0; i < 3; i++) { Text_(g, big[i], true, 30, i == 1 ? go.Accent : go.Ink, new RectangleF(10 + i * 180, 10, 180, 40)); Text_(g, small[i], false, 13, go.Dim, new RectangleF(10 + i * 180, 51, 180, 20)); }
        });
        void Card() => Put(card, g =>
        {
            Plate(g, cardSize.Width, cardSize.Height, 185); var s = go.S;
            if (result == null) { Text_(g, AimRun.Names[s.Mode], true, 28, go.Ink, new RectangleF(0, 26, 620, 40)); Text_(g, AimRun.Notes[s.Mode], false, 16, go.Dim, new RectangleF(0, 70, 620, 26)); Text_(g, s.Mode == 2 ? "Click the target to start" : "Hit a target to start", true, 19, go.Accent, new RectangleF(0, 122, 620, 30)); Text_(g, s.Cm.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " cm for a full turn" + (best == null ? "" : "   ·   best " + best.Points), false, 14, go.Dim, new RectangleF(0, 164, 620, 24)); Text_(g, "R  start over      Esc  leave", false, 14, go.Dim, new RectangleF(0, 204, 620, 24)); return; }
            bool top = result.Points > 0 && (best == null || result.Points > best.Points); Text_(g, result.Points.ToString(), true, 54, top ? go.Hot : go.Accent, new RectangleF(0, 18, 620, 66)); Text_(g, top ? "Your best so far" : "points   ·   best " + best?.Points, false, 15, top ? go.Hot : go.Dim, new RectangleF(0, 84, 620, 24)); Text_(g, Words(result), true, 18, go.Ink, new RectangleF(0, 128, 620, 28)); Text_(g, "Click  again      Esc  leave", false, 14, go.Dim, new RectangleF(0, 200, 620, 24));
        });
        public static string Words(AimScore s) => s.Mode == 2 ? Math.Round(s.Pace * 100) + "% of the time on target" : s.Hits + (s.Hits == 1 ? " hit" : " hits") + "   ·   " + Math.Round(s.Accuracy * 100) + "% accurate" + (s.Pace > 0 ? "   ·   " + Math.Round(s.Pace) + " ms per target" : "");
    }
}
