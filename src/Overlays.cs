using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Windows.Forms;

namespace Vivid
{
    public class LayeredWindow : Form
    {
        /// <summary>The mouse goes straight through to what's underneath.</summary>
        protected bool ClickThrough = true;

        public LayeredWindow()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            Text = "";
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= Native.WS_EX_LAYERED | (ClickThrough ? Native.WS_EX_TRANSPARENT : 0) | Native.WS_EX_TOOLWINDOW | Native.WS_EX_TOPMOST | Native.WS_EX_NOACTIVATE;
                return cp;
            }
        }

        protected override bool ShowWithoutActivation => true;

        /// <summary>Kept out of recordings, screenshots and streams (Windows 10 version 2004 and later).</summary>
        /// <summary>Never in a recording, whatever the setting.</summary>
        public bool Private;
        static bool hidden; static readonly System.Collections.Generic.List<WeakReference> all = new System.Collections.Generic.List<WeakReference>();
        public static void HideAll(bool on) { hidden = on; all.RemoveAll(w => !w.IsAlive); foreach (var w in all) if (w.Target is LayeredWindow l && l.IsHandleCreated && !l.IsDisposed) Native.SetWindowDisplayAffinity(l.Handle, on || l.Private ? 0x11u : 0); }
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); if (!Native.IsWindows) return; all.RemoveAll(w => !w.IsAlive || w.Target == this); all.Add(new WeakReference(this)); if (hidden || Private) Native.SetWindowDisplayAffinity(Handle, 0x11); }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_NCHITTEST && ClickThrough) { m.Result = new IntPtr(-1); return; } // HTTRANSPARENT
            base.WndProc(ref m);
        }

        /// <summary>Shows a premultiplied 32-bit GDI bitmap. The caller keeps owning it.</summary>
        public void SetHandle(IntPtr hBmp, int w, int h, int x, int y)
        {
            if (!Native.IsWindows || !IsHandleCreated || hBmp == IntPtr.Zero) return;
            IntPtr screenDc = Native.GetDC(IntPtr.Zero), memDc = Native.CreateCompatibleDC(screenDc), old = Native.SelectObject(memDc, hBmp);
            try
            {
                var size = new Native.SIZE(w, h);
                var src = new Native.POINT(0, 0);
                var dst = new Native.POINT(x, y);
                var blend = new Native.BLENDFUNCTION { BlendOp = Native.AC_SRC_OVER, SourceConstantAlpha = 255, AlphaFormat = Native.AC_SRC_ALPHA };
                Native.UpdateLayeredWindow(Handle, screenDc, ref dst, ref size, memDc, ref src, 0, ref blend, Native.ULW_ALPHA);
            }
            finally
            {
                Native.SelectObject(memDc, old);
                Native.DeleteDC(memDc);
                Native.ReleaseDC(IntPtr.Zero, screenDc);
            }
        }

        public void SetBitmap(Bitmap bmp, int x, int y, byte opacity = 255)
        {
            if (!Native.IsWindows || !IsHandleCreated) return;
            IntPtr screenDc = Native.GetDC(IntPtr.Zero);
            IntPtr memDc = Native.CreateCompatibleDC(screenDc);
            IntPtr hBmp = IntPtr.Zero, old = IntPtr.Zero;
            try
            {
                hBmp = bmp.GetHbitmap(Color.FromArgb(0));
                old = Native.SelectObject(memDc, hBmp);
                var size = new Native.SIZE(bmp.Width, bmp.Height);
                var src = new Native.POINT(0, 0);
                var dst = new Native.POINT(x, y);
                var blend = new Native.BLENDFUNCTION { BlendOp = Native.AC_SRC_OVER, SourceConstantAlpha = opacity, AlphaFormat = Native.AC_SRC_ALPHA };
                Native.UpdateLayeredWindow(Handle, screenDc, ref dst, ref size, memDc, ref src, 0, ref blend, Native.ULW_ALPHA);
            }
            finally
            {
                Native.ReleaseDC(IntPtr.Zero, screenDc);
                if (hBmp != IntPtr.Zero) { Native.SelectObject(memDc, old); Native.DeleteObject(hBmp); }
                Native.DeleteDC(memDc);
            }
        }

        public void KeepOnTop()
        {
            if (!Native.IsWindows || !IsHandleCreated || !Visible) return;
            Native.SetWindowPos(Handle, Native.HWND_TOPMOST, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
        }
    }

    /// <summary>A short message over whatever is on screen, with a bar when it's about a volume.</summary>
    public sealed class OsdToast : IDisposable
    {
        LayeredWindow win; readonly Timer timer; DateTime shownAt; Bitmap current; int x, y; bool fresh; double level = -1, levelTo = -1; string title = "", detail = ""; Color dot;
        const int FadeMs = 260;
        public LookSettings Look = new LookSettings(); public AppController Ctl;

        public OsdToast() { timer = new Timer { Interval = 15 }; timer.Tick += Tick; }

        public void Show(string title, string detail, Color dot) => Show(title, detail, dot, -1);

        /// <summary>"level" is 0–1. Showing the same thing again moves the bar instead of starting over.</summary>
        int hold;
        public void Show(string title, string detail, Color dot, double level, int hold = 0)
        {
            this.hold = hold;
            if (!Native.IsWindows) return;
            bool same = win != null && !win.IsDisposed && win.Visible && level >= 0 && this.level >= 0 && title == this.title;
            this.title = title; this.detail = detail; this.dot = dot; levelTo = level; if (!same) this.level = level;
            fresh = !same; if (!same) shownAt = DateTime.UtcNow; else shownAt = DateTime.UtcNow.AddMilliseconds(-FadeMs);
            Draw(same ? 1 : 0); win.KeepOnTop();
            timer.Start();
        }

        void Draw(double shown)
        {
            var spot = Ctl?.SpotOf("message"); current?.Dispose(); current = Render(spot != null && spot.Size > 0 ? Look.With(spot.Size) : Look, title, detail, dot, level);
            var b = (Ctl != null && Ctl.GameInFront ? Screen.FromHandle(Ctl.Games.FrontWindow) : Screen.PrimaryScreen).Bounds; int slide = (int)((1 - shown) * 16 * Theme.Dpi);
            var r = spot != null ? spot.In(b, current.Size) : OverlayEditor.Usual(Ctl, "message", b, current.Size); x = r.X; y = r.Y + (r.Y - b.Y > b.Height / 2 ? slide : -slide);
            if (win == null || win.IsDisposed) win = new LayeredWindow { Text = AppInfo.Name + " message" };
            if (!win.Visible) { win.Bounds = new Rectangle(x, y, current.Width, current.Height); win.Show(); }
            if (win.WindowState != FormWindowState.Normal || Native.IsIconic(win.Handle)) Native.ShowWindow(win.Handle, Native.SW_SHOWNOACTIVATE);
            win.SetBitmap(current, x, y, (byte)(255 * shown));
        }

        void Tick(object s, EventArgs e)
        {
            double ms = (DateTime.UtcNow - shownAt).TotalMilliseconds, hold = FadeMs + Math.Max(this.hold, Look.OsdTime); bool move = Look.Motion;
            if (ms > hold + FadeMs) { timer.Stop(); win?.Hide(); current?.Dispose(); current = null; level = -1; return; }
            bool bar = level >= 0 && Math.Abs(level - levelTo) > .002; if (bar) level += (levelTo - level) * .35;
            double inn = move ? Math.Min(1, ms / FadeMs) : 1, outt = ms > hold ? 1 - (ms - hold) / FadeMs : 1, k = Math.Min(1 - Math.Pow(1 - inn, 3), outt);
            if (fresh || bar || ms > hold) { Draw(Math.Max(0, k)); if (inn >= 1) fresh = false; }
        }

        public static Bitmap Render(LookSettings l, string title, string detail, Color dot, double level)
        {
            float u = Theme.Dpi * l.OsdSize / 100f; bool card = l.OsdStyle == 1, bare = l.OsdStyle == 2, bar = level >= 0;
            using (var ft = new Font(Theme.SemiboldFamily, (card ? 16 : 15) * u, FontStyle.Regular, GraphicsUnit.Pixel))
            using (var fd = new Font(Theme.RegularFamily, 13 * u, FontStyle.Regular, GraphicsUnit.Pixel))
            using (var one = new Bitmap(1, 1)) using (var mg = Graphics.FromImage(one))
            {
                var tf = StringFormat.GenericTypographic; detail = detail ?? "";
                SizeF st = mg.MeasureString(title, ft, 2000, tf), sd = detail.Length == 0 ? SizeF.Empty : mg.MeasureString(detail, fd, 2000, tf);
                float pad = (card ? 20 : 19) * u, d = 9 * u, gap = 11 * u, barW = 128 * u, w, h;
                if (card) { w = Math.Max(210 * u, Math.Max(st.Width, sd.Width + (bar ? 60 * u : 0)) + 2 * pad + 14 * u); h = (bar ? 74 : detail.Length > 0 ? 66 : 48) * u; }
                else { w = pad + (bare ? 0 : d + gap) + st.Width + (bar ? gap * 1.5f + barW : 0) + (sd.Width > 0 ? gap + sd.Width : 0) + pad; h = 44 * u; }
                var b = new Bitmap(Math.Max(1, (int)Math.Ceiling(w)), Math.Max(1, (int)Math.Ceiling(h)), PixelFormat.Format32bppPArgb);
                using (var g = Graphics.FromImage(b))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit; var r = new RectangleF(.5f, .5f, b.Width - 1, b.Height - 1);
                    void T(string t, Font f, Color c, float tx, float ty) { if (bare) using (var sh = new SolidBrush(Color.FromArgb(200, 0, 0, 0))) g.DrawString(t, f, sh, tx + u, ty + u, tf); using (var br = new SolidBrush(c)) g.DrawString(t, f, br, tx, ty, tf); }
                    void Bar(float bx, float by, float bw) { Theme.FillRound(g, new RectangleF(bx, by, bw, 4 * u), 2 * u, Theme.White(bare ? 70 : 34)); if (level > .005) Theme.FillRound(g, new RectangleF(bx, by, Math.Max(4 * u, bw * (float)Math.Min(1, level)), 4 * u), 2 * u, dot); }
                    if (!bare)
                        using (var path = Theme.Round(r, card ? 14 * u : h / 2)) using (var br = new SolidBrush(Theme.WithAlpha(Theme.Solid, 242))) using (var pn = new Pen(Theme.WithAlpha(Theme.Accent, 110), Math.Max(1, u)))
                        { g.FillPath(br, path); var sv = g.Save(); g.SetClip(path); Theme.RadialGlow(g, new PointF(0, h / 2), 130 * u, h, dot, 40); g.Restore(sv); g.DrawPath(pn, path); }
                    if (card)
                    {
                        Theme.FillRound(g, new RectangleF(0, 12 * u, 3 * u, h - 24 * u), 1.5f * u, dot);
                        T(title, ft, Theme.Text, pad, 13 * u); if (detail.Length > 0) { if (bar) T(detail, fd, Theme.TextMuted, b.Width - pad - sd.Width, 16 * u); else T(detail, fd, Theme.TextMuted, pad, 37 * u); }
                        if (bar) Bar(pad, 50 * u, b.Width - 2 * pad); return b;
                    }
                    float cx = pad; if (!bare) { using (var br = new SolidBrush(dot)) g.FillEllipse(br, cx, (h - d) / 2, d, d); cx += d + gap; }
                    T(title, ft, Theme.Text, cx, (h - st.Height) / 2); cx += st.Width + gap;
                    if (bar) { cx += gap / 2; Bar(cx, h / 2 - 2 * u, barW); cx += barW + gap; }
                    if (detail.Length > 0) T(detail, fd, bare ? Color.White : Theme.TextMuted, cx, (h - sd.Height) / 2 + .5f * u);
                }
                return b;
            }
        }

        public void Dispose() { timer.Stop(); timer.Dispose(); current?.Dispose(); if (win != null && !win.IsDisposed) win.Close(); }
    }
}
