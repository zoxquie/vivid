using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.Threading;
using System.Windows.Forms;

namespace Vivid
{
    /// <summary>Test pictures for the monitor: dead dots, ghosting, sharpness, dark and light steps, and color bands. Full screen, on its own thread.</summary>
    public sealed class GearScreen : Form
    {
        public sealed class Start { public Rectangle Screen; public float Dpi = 1; public Color Accent = Color.White, Ink = Color.White, Dim = Color.Silver; public string Bold = "Segoe UI", Plain = "Segoe UI"; public Action<string> Closed; public int Test; }
        public static readonly string[] Names = { "Dead dots", "Ghosting", "Sharpness", "Dark and light", "Color bands", "Even light" };
        public static readonly string[] Notes =
        {
            "Look for a dot that stays dark or has another color. Wipe the screen first.",
            "Follow a block with your eyes. A pale copy behind it is ghosting, a bright one means overdrive is too high.",
            "The first field should look even gray, the lines equally strong. If not, the size isn't the screen's own, or its sharpness is too high.",
            "Top: from which square on can you see them? Bottom: up to which? The first few may be invisible. More than five: raise or lower black level.",
            "Each bar should run smoothly from dark to bright, without steps.",
            "Look at the corners. A little lighter or darker is normal, especially on black.",
        };
        static readonly Color[] Solid = { Color.Red, Color.Lime, Color.Blue, Color.White, Color.Black }, Even = { Color.FromArgb(128, 128, 128), Color.FromArgb(13, 13, 13), Color.Black, Color.White };
        static readonly int[] Speeds = { 960, 480, 1920 };
        public static int Variants(int test) => test == 0 ? Solid.Length : test == 1 ? Speeds.Length : test == 5 ? Even.Length : 1;
        static string Variant(int test, int v) => test == 0 ? new[] { "Red", "Green", "Blue", "White", "Black" }[v] : test == 1 ? Speeds[v] + " dots a second" : test == 5 ? new[] { "Gray", "Dark gray", "Black", "White" }[v] : "";

        readonly Start go; Gpu gpu; Gpu.Tex hud; bool over, front; int test, kind; double shown, hz; float label = 1; string trouble = ""; bool hide; readonly Stopwatch clock = Stopwatch.StartNew(); static int running; public static bool Running => running != 0;

        public static bool Open(Start s)
        {
            if (!Native.IsWindows || Interlocked.CompareExchange(ref running, 1, 0) != 0) return false;
            var t = new Thread(() => { string bad = ""; try { using (var f = new GearScreen(s)) { f.Loop(); bad = f.trouble; } } catch (Exception ex) { Program.Log(ex); bad = "It couldn't open. It needs a graphics card with DirectX 10 or newer."; } finally { running = 0; s.Closed?.Invoke(bad); } }) { IsBackground = true, Name = "Monitor test" };
            t.SetApartmentState(ApartmentState.STA); t.Start(); return true;
        }
        GearScreen(Start s) { go = s; test = s.Test; Text = AppInfo.Name + " monitor test"; FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.Manual; Bounds = s.Screen; TopMost = true; ShowInTaskbar = false; BackColor = Color.Black; SetStyle(ControlStyles.Opaque | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true); }
        protected override void OnPaint(PaintEventArgs e) { } protected override void OnPaintBackground(PaintEventArgs e) { }

        void Go(int d) { test = (test + d + Names.Length) % Names.Length; kind = 0; Say(); }
        void Say() { shown = clock.Elapsed.TotalSeconds; Hud(); }
        /// <summary>Here, because arrow keys never get to OnKeyDown in a window without controls.</summary>
        protected override bool ProcessCmdKey(ref Message m, Keys data)
        {
            var k = data & Keys.KeyCode; if (k == Keys.Escape) over = true; else if (k == Keys.Right) Go(1); else if (k == Keys.Left) Go(-1); else if (k == Keys.Up || k == Keys.Down) { int n = Variants(test); kind = (kind + (k == Keys.Up ? 1 : n - 1)) % n; Say(); } else if (k == Keys.H || k == Keys.Space) { hide = !hide; if (!hide) Say(); } else return base.ProcessCmdKey(ref m, data); return true;
        }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Right) { Go(-1); return; } if (++kind >= Variants(test)) Go(1); else Say(); }
        protected override void OnDeactivate(EventArgs e) { base.OnDeactivate(e); if (front) over = true; }
        protected override void OnFormClosing(FormClosingEventArgs e) { over = true; base.OnFormClosing(e); }

        void Loop()
        {
            Show(); Activate(); Native.SetForegroundWindow(Handle); Focus(); front = true; gpu = new Gpu(Handle, ClientSize.Width, ClientSize.Height); IntPtr shader = gpu.Shader("PS_Test"), constants = gpu.Constants(16); var v = new float[16]; hud = gpu.Texture((int)(760 * go.Dpi), (int)(128 * go.Dpi)); Cursor.Hide(); double last = clock.Elapsed.TotalSeconds, from = last, moved = 0; int frames = 0, hid = 0; Say();
            try
            {
                while (!over && !IsDisposed)
                {
                    Application.DoEvents(); if (over) break; double now = clock.Elapsed.TotalSeconds; frames++; if (now - from >= 1) { double h = frames / (now - from); bool tell = Math.Abs(h - hz) > .6; hz = h; frames = 0; from = now; if (tell) Hud(); }
                    // steps of whole dots per picture, or the movement itself would look blurry
                    if (test == 1 && hz > 20) moved += Math.Max(1, Math.Round(Speeds[kind] * go.Dpi / hz)); moved %= 560 * go.Dpi * 60;
                    bool stays = test == 1 || test == 2 || test == 3; float want = hide || !stays && now - shown > 5 ? 0 : 1; label += (want - label) * (1 - (float)Math.Exp(-(now - last) * 9)); last = now; float w = gpu.Width, hh = gpu.Height; var c = test == 0 ? Solid[kind] : test == 5 ? Even[kind] : Color.Black;
                    float[] n = { w, hh, test, (float)moved, c.R / 255f, c.G / 255f, c.B / 255f, 1, (int)((w - hud.W) / 2), (int)(hh - hud.H - 26 * go.Dpi), hud.W, hud.H, label < .01f ? 0 : label, go.Dpi, 0, 0 }; Array.Copy(n, v, 16);
                    gpu.Set(constants, v); gpu.Target(null); gpu.Draw(shader, IntPtr.Zero, constants, hud); if (!gpu.Present(1)) { Thread.Sleep(50); if (++hid > 40) break; } else hid = 0;
                }
            }
            finally { front = false; Cursor.Show(); Hide(); Gpu.Release(shader); Gpu.Release(constants); gpu.Free(hud); gpu.Dispose(); gpu = null; }
        }

        void Hud()
        {
            if (gpu == null) return; using (var b = Label(go, hud.W, hud.H, test, kind, hz)) { var d = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb); try { gpu.Upload(hud, d.Scan0, d.Stride, 0, 0, b.Width, b.Height); } finally { b.UnlockBits(d); } }
        }
        public static Bitmap Label(Start go, int w, int h, int test, int kind, double hz)
        {
            var b = new Bitmap(w, h, PixelFormat.Format32bppPArgb); float u = go.Dpi;
            using (var g = Graphics.FromImage(b))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias; using (var p = Theme.Round(new RectangleF(.5f, .5f, w - 1, h - 1), 18 * u)) { using (var br = new SolidBrush(Color.FromArgb(232, 10, 12, 15))) g.FillPath(br, p); using (var q = new Pen(Color.FromArgb(50, 255, 255, 255), Math.Max(1, u))) g.DrawPath(q, p); }
                void T(string s, bool bold, float px, Color c, float x, float y, float tw, float th, StringAlignment a = StringAlignment.Near) { using (var f = new Font(bold ? go.Bold : go.Plain, px * u, GraphicsUnit.Pixel)) using (var br = new SolidBrush(c)) using (var sf = new StringFormat(StringFormat.GenericTypographic) { Alignment = a }) g.DrawString(s, f, br, new RectangleF(x * u, y * u, tw * u, th * u), sf); }
                string v = Variant(test, kind); T(Names[test] + (v.Length > 0 ? "  ·  " + v : ""), true, 18, go.Ink, 24, 15, 480, 26); T(test + 1 + " of " + Names.Length + (hz > 20 ? "  ·  " + hz.ToString("0.0", CultureInfo.InvariantCulture) + " Hz" : ""), false, 13.5f, go.Dim, 510, 18, 226, 20, StringAlignment.Far); T(Notes[test], false, 13.5f, go.Dim, 24, 43, 712, 42); T("Click or ← → next" + (Variants(test) > 1 ? "     ↑ ↓ change" : "") + "     Space hide this     Esc leave", false, 13, go.Accent, 24, 97, 712, 20);
            }
            return b;
        }
    }
}
