using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading;

namespace Vivid
{
    /// <summary>
    /// Draws the finished window on the graphics card, on its own thread: the background, frosted panels and page
    /// changes keep moving evenly even while a page is busy loading. The window itself only redraws what changed into
    /// a see-through picture and hands that over. When nothing moves, this thread sleeps.
    /// </summary>
    public sealed class Compositor : IDisposable
    {
        [DllImport("kernel32.dll", EntryPoint = "RtlMoveMemory")] static extern void CopyMemory(IntPtr to, IntPtr from, IntPtr bytes);

        // ---- shared with the window's thread, under "gate"
        readonly object gate = new object();
        IntPtr front; int fw, fh, frontBytes; Rectangle dirty; bool pageChange; RectangleF pageArea, title; float pageSlide; bool openAgain;
        BackdropSettings want = new BackdropSettings(); Color[] wantColors = { Color.Gray, Color.Gray, Color.Gray }; Color wantBase = Color.Black; float wantFrost = 1;
        IntPtr media; int mediaW, mediaH, mediaBytes; bool mediaNew;
        readonly Queue<(BackdropSettings b, Color[] c, Color bg, int w, int h, Action<int[]> done)> thumbs = new Queue<(BackdropSettings, Color[], Color, int, int, Action<int[]>)>();
        PointF mouse; readonly float[] rip = new float[24]; int ripAt; double[] ripTime = new double[6];
        volatile bool quit, moving = true; volatile int limit;
        readonly AutoResetEvent wake = new AutoResetEvent(false);

        // ---- the window's own picture
        GCHandle pin; int[] layerBits; Bitmap layer; Graphics layerG;

        readonly Thread thread; Gpu gpu;
        /// <summary>The graphics card stopped answering; raised on the drawing thread.</summary>
        public Action<string> Lost;
        public double Fps { get; private set; }

        public Compositor(IntPtr window, Size size)
        {
            gpu = new Gpu(window, size.Width, size.Height); // throws when there's no usable card
            Resize(size);
            thread = new Thread(Run) { IsBackground = true, Name = "Batware window", Priority = ThreadPriority.AboveNormal };
        }
        public void Start() => thread.Start();

        // ---------------- called by the window ----------------

        public Graphics Layer => layerG;

        public void Resize(Size s)
        {
            int w = Math.Max(1, s.Width), h = Math.Max(1, s.Height);
            if (layer != null && layer.Width == w && layer.Height == h) return;
            layerG?.Dispose(); layer?.Dispose(); if (pin.IsAllocated) pin.Free();
            layerBits = new int[w * h]; pin = GCHandle.Alloc(layerBits, GCHandleType.Pinned);
            layer = new Bitmap(w, h, w * 4, PixelFormat.Format32bppPArgb, pin.AddrOfPinnedObject());
            layerG = Graphics.FromImage(layer);
        }

        /// <summary>This part of the picture is finished: show it.</summary>
        /// <summary>What's drawn in this strip gets thinner toward its top (strength 0–1), so a page slides away under its title instead of being cut. Only inside "clip", where this frame drew.</summary>
        public unsafe void FadeTop(Rectangle r, Rectangle clip, float strength)
        {
            int w = layer.Width, h = layer.Height, height = r.Height, top = r.Y; r.Intersect(new Rectangle(0, 0, w, h)); r.Intersect(clip); if (r.Width <= 0 || r.Height <= 0 || strength <= 0) return;
            layerG.Flush(System.Drawing.Drawing2D.FlushIntention.Sync); byte* all = (byte*)pin.AddrOfPinnedObject();
            for (int y = r.Y; y < r.Bottom; y++)
            {
                float t = (y - top + .5f) / height; int k = (int)(256 * (1 - (1 - t) * (1 - t) * Math.Min(1, strength))); byte* p = all + (y * (long)w + r.X) * 4;
                for (int i = r.Width * 4; i > 0; i--, p++) *p = (byte)(*p * k >> 8);
            }
        }

        public void Commit(Rectangle r)
        {
            int w = layer.Width, h = layer.Height;
            layerG.Flush(System.Drawing.Drawing2D.FlushIntention.Sync);
            lock (gate)
            {
                if (fw != w || fh != h)
                {
                    if (front != IntPtr.Zero) Marshal.FreeHGlobal(front);
                    frontBytes = w * h * 4; front = Marshal.AllocHGlobal(frontBytes); fw = w; fh = h; r = new Rectangle(0, 0, w, h);
                    dirty = Rectangle.Empty;
                }
                r.Intersect(new Rectangle(0, 0, w, h));
                if (r.Width <= 0 || r.Height <= 0) return;
                IntPtr from = pin.AddrOfPinnedObject();
                if (r.Width == w) CopyMemory(front + r.Y * w * 4, from + r.Y * w * 4, (IntPtr)(r.Height * w * 4));
                else for (int y = r.Y; y < r.Bottom; y++) CopyMemory(front + (y * w + r.X) * 4, from + (y * w + r.X) * 4, (IntPtr)(r.Width * 4));
                dirty = dirty.IsEmpty ? r : Rectangle.Union(dirty, r);
            }
            wake.Set();
        }

        /// <summary>The next commit is a different page: blend from the old one. Slide 0 is a plain fade.</summary>
        public void ChangePage(RectangleF area, float slide) { lock (gate) { pageChange = true; pageArea = area; pageSlide = slide; } }
        /// <summary>The window was just opened: everything fades in.</summary>
        public void Open() { lock (gate) openAgain = true; wake.Set(); }

        public void SetLook(BackdropSettings b, Color[] c, Color bg, float frost, int fps) { lock (gate) { want = b.Clone(); wantColors = c; wantBase = bg; wantFrost = frost; limit = fps; } wake.Set(); }

        /// <summary>Where the page's title is.</summary>
        public void SetTitle(RectangleF r) { lock (gate) title = r; }

        /// <summary>Off: the background stands still and costs nothing.</summary>
        public bool Moving { get => moving; set { if (moving == value) return; moving = value; wake.Set(); } }

        /// <summary>How pages change (<see cref="LookSettings.PageStyle"/>) and how strong the light under the mouse is (0–1).</summary>
        public void SetFeel(int style, float light) { lock (gate) { pageStyle = style; wantLight = light; } wake.Set(); }
        /// <summary>Nobody touched the window for a while: the background slows down and stops, or runs at half speed ("cap" frames a second).</summary>
        public void Rest(bool still, int cap) { if (calm == still && idleCap == cap) return; calm = still; idleCap = cap; wake.Set(); }
        /// <summary>The mouse left the window.</summary>
        public void MouseAway() { inside = false; if (wantLight > 0) wake.Set(); }
        volatile bool calm, inside; volatile int idleCap; int pageStyle; float wantLight, light, lx, ly, run = 1;
        public void MouseAt(Point p) { mouse = p; if (!inside) { inside = true; } if (wantLight > 0) wake.Set(); if (moving && want.React && !Backdrops.Moves(want) && want.Kind != "still") wake.Set(); }
        public void Click(Point p)
        {
            lock (gate) { int k = ripAt++ % 6; rip[k * 4] = p.X / (float)Math.Max(1, fh); rip[k * 4 + 1] = p.Y / (float)Math.Max(1, fh); rip[k * 4 + 3] = 1; ripTime[k] = clock.Elapsed.TotalSeconds; }
            if (moving) wake.Set();
        }

        /// <summary>One frame of your picture, GIF or video (32-bit, top row first).</summary>
        public void SetMedia(IntPtr px, int w, int h, int stride)
        {
            lock (gate)
            {
                int n = w * h * 4;
                if (n != mediaBytes) { if (media != IntPtr.Zero) Marshal.FreeHGlobal(media); media = Marshal.AllocHGlobal(n); mediaBytes = n; }
                if (stride == w * 4) CopyMemory(media, px, (IntPtr)n);
                else for (int y = 0; y < h; y++) CopyMemory(media + y * w * 4, px + y * stride, (IntPtr)(w * 4));
                mediaW = w; mediaH = h; mediaNew = true;
            }
            wake.Set();
        }
        public void ForgetMedia() { lock (gate) { if (media != IntPtr.Zero) Marshal.FreeHGlobal(media); media = IntPtr.Zero; mediaBytes = mediaW = mediaH = 0; } }

        /// <summary>A small picture of a background. "done" gets the pixels on the drawing thread.</summary>
        public void Thumb(BackdropSettings b, Color[] c, Color bg, int w, int h, Action<int[]> done) { lock (gate) thumbs.Enqueue((b.Clone(), c, bg, w, h, done)); wake.Set(); }
        public void NoThumbs() { lock (gate) thumbs.Clear(); }

        // ---------------- the drawing thread ----------------

        readonly Stopwatch clock = Stopwatch.StartNew(); double now;
        IntPtr cb0, cb1, compose; readonly Dictionary<string, IntPtr> shaders = new Dictionary<string, IntPtr>();
        Gpu.Tex page, old, bg, mediaTex;
        readonly float[] p = new float[48], q = new float[24];
        string kind = ""; double time = 40, pageStart = -9, openStart; float dim, slide, mx, my, mspeed, quality = 1; RectangleF area; double lastFrame;
        readonly float[] col = new float[13]; float strength, detail = 1, stars, frost = 1; bool haveBg; double slowFor;

        IntPtr ShaderOf(string n) { if (!shaders.TryGetValue(n, out var s)) shaders[n] = s = gpu.Shader(n); return s; }

        void Run()
        {
            try
            {
                cb0 = gpu.Constants(p.Length); cb1 = gpu.Constants(q.Length); compose = ShaderOf("PS_Compose");
                bool busy = true; openStart = clock.Elapsed.TotalSeconds;
                while (!quit)
                {
                    if (!busy) { wake.WaitOne(); if (quit) break; lastFrame = clock.Elapsed.TotalSeconds - 1 / 60.0; }
                    busy = Frame();
                }
            }
            catch (Exception ex) { if (!quit) { Program.Log(ex, quiet: true); Lost?.Invoke(ex.Message); } }
            finally { Free(); }
        }

        static float Ease(ref float v, float to, float k) { v += (to - v) * k; if (Math.Abs(v - to) < 0.002f) v = to; return v; }

        /// <summary>Draws one frame. Returns whether another one should follow straight away.</summary>
        bool Frame()
        {
            now = clock.Elapsed.TotalSeconds; float dt = (float)Math.Max(0, Math.Min(0.1, now - lastFrame)); lastFrame = now;
            BackdropSettings b; bool settled = true; float base01 = 1 - (float)Math.Exp(-dt * 7);
            (BackdropSettings b, Color[] c, Color bg, int w, int h, Action<int[]> done) thumb = default;
            lock (gate)
            {
                if (front == IntPtr.Zero) return false;
                gpu.Resize(fw, fh);
                if (page == null || page.W != fw || page.H != fh) { gpu.Free(page); gpu.Free(old); page = gpu.Texture(fw, fh); old = null; dirty = new Rectangle(0, 0, fw, fh); pageChange = false; }
                if (!dirty.IsEmpty)
                {
                    if (pageChange) { if (old == null) old = gpu.Texture(fw, fh); gpu.Copy(old, page); pageStart = now; area = pageArea; slide = pageSlide; pageChange = false; }
                    gpu.Upload(page, front, fw * 4, dirty.X, dirty.Y, dirty.Width, dirty.Height); dirty = Rectangle.Empty;
                }
                if (openAgain) { openAgain = false; openStart = now; }
                b = want;
                var c = wantColors; var target = new[] { c[0], c[1], c[2], wantBase };
                for (int i = 0; i < 4; i++) { settled &= Near(ref col[i * 3], target[i].R / 255f, base01) & Near(ref col[i * 3 + 1], target[i].G / 255f, base01) & Near(ref col[i * 3 + 2], target[i].B / 255f, base01); }
                settled &= Near(ref strength, b.Strength / 100f, base01) & Near(ref detail, b.Detail / 100f, base01) & Near(ref frost, wantFrost, base01) & Near(ref stars, Backdrops.Find(b.Kind).Sky ? b.Stars / 100f : 0, base01);
                if (mediaNew && b.Kind == "media")
                {
                    if (mediaTex == null || mediaTex.W != mediaW || mediaTex.H != mediaH) { gpu.Free(mediaTex); mediaTex = gpu.Texture(mediaW, mediaH); }
                    gpu.Upload(mediaTex, media, mediaW * 4, 0, 0, mediaW, mediaH); mediaNew = false; haveBg = false;
                }
                if (thumbs.Count > 0) thumb = thumbs.Dequeue();
                for (int i = 0; i < 6; i++) { float age = (float)(now - ripTime[i]); rip[i * 4 + 2] = age; if (age > 3.2f) rip[i * 4 + 3] = 0; }
                Array.Copy(rip, 0, p, 24, 24);
            }

            // a different background: fade out, swap, fade in
            string k = b.Kind == "media" && mediaTex == null ? "still" : b.Kind;
            if (kind.Length == 0) kind = k;
            if (kind != k) { dim -= dt * 7; settled = false; if (dim <= 0) { dim = 0; kind = k; quality = 1; haveBg = false; slowFor = 0; } }
            else if (dim < 1) { dim = Math.Min(1, dim + dt * 3.2f); settled = false; }

            bool react = b.React && moving;
            float ax = fw / (float)fh, tx = react ? mouse.X / fh : ax * .5f, ty = react ? mouse.Y / fh : .5f, was = mx + my;
            float mk = 1 - (float)Math.Exp(-dt * 5); float ox = mx, oy = my; mx += (tx - mx) * mk; my += (ty - my) * mk;
            float sp = dt > 0 ? (float)Math.Sqrt((mx - ox) * (mx - ox) + (my - oy) * (my - oy)) / dt : 0; mspeed += (Math.Min(sp, 1.5f) - mspeed) * mk;

            // a background that stands still is only drawn again while the mouse pulls at it or a ripple is spreading
            bool stirred = react && b.Kind != "still" && (Math.Abs(tx - mx) + Math.Abs(ty - my) > .002f || mspeed > .02f);
            if (react && b.Kind != "still") for (int i = 0; i < 6; i++) stirred |= p[24 + i * 4 + 3] > 0;
            bool anim = moving && (Backdrops.Moves(b) || stirred);
            run += ((calm ? 0 : 1) - run) * (1 - (float)Math.Exp(-dt * 2.5)); if (calm && run < .01f) run = 0; else if (!calm && run > .99f) run = 1;
            anim = moving && (Backdrops.Moves(b) && run > 0 || stirred); if (moving) time += dt * b.Speed / 100.0 * run;
            var kd = Backdrops.Find(kind);
            if (anim || !settled || !haveBg)
            {
                // soft backgrounds are drawn smaller and scaled up; big windows don't cost much more than small ones
                double s = kd.Scale * quality, cap = kd.Scale < .8f ? 900000 : 2400000, px = fw * s * fh * s; if (px > cap) s *= Math.Sqrt(cap / px);
                int bw = Math.Max(16, (int)(fw * s)), bh = Math.Max(16, (int)(fh * s));
                if (bg == null || bg.W != bw || bg.H != bh) { gpu.Free(bg); bg = gpu.Texture(bw, bh, target: true, small: true, deep: true); }
                Params(bw, bh, b, col, strength * (dim * dim * (3 - 2 * dim)), detail, react);
                gpu.Set(cb0, p); gpu.Target(bg); gpu.Draw(ShaderOf(kd.Shader), cb0, cb1, kind == "media" ? mediaTex : null);
                gpu.Target(null); gpu.Blur(bg); haveBg = true;
            }

            float fade = old == null ? 1 : (float)Math.Min(1, (now - pageStart) / (slide == 0 ? .20 : pageStyle == 0 ? .44 : .30)), open = (float)Math.Min(1, (now - openStart) / .45);
            q[0] = fw; q[1] = fh; q[2] = frost; q[3] = stars * dim; q[4] = area.X; q[5] = area.Y; q[6] = area.Right; q[7] = area.Bottom;
            q[8] = fade; q[9] = slide; q[10] = open; q[11] = (float)(time % 1000); q[12] = col[9]; q[13] = col[10]; q[14] = col[11]; q[15] = strength; q[20] = title.X; q[21] = title.Y; q[22] = title.Width; q[23] = title.Height;
            // the light glides after the mouse and goes out when it leaves
            float lk = 1 - (float)Math.Exp(-dt * 13), wl = inside ? wantLight : 0; if (light < .01f && wl > 0) { lx = mouse.X; ly = mouse.Y; } lx += (mouse.X - lx) * lk; ly += (mouse.Y - ly) * lk; bool glide = wantLight > 0 && light > 0 && Math.Abs(mouse.X - lx) + Math.Abs(mouse.Y - ly) > .6f; glide |= !Near(ref light, wl, lk);
            q[16] = pageStyle; q[17] = light; q[18] = lx; q[19] = ly;
            gpu.Set(cb1, q); gpu.Target(null); gpu.Draw(compose, cb0, cb1, null, bg, page, old ?? page);
            if (fade >= 1 && old != null) { gpu.Target(null); gpu.Free(old); old = null; }

            bool more = anim || glide || !settled || fade < 1 || open < 1 || thumb.done != null;
            // while pages move, every refresh counts; the background alone can follow the frame limit
            int every = 1, hz = ScreenHz;
            int most = limit; if (idleCap > 0 && (most == 0 || most > idleCap)) most = idleCap; double gap = 0; // fast screens can't wait long enough by themselves
            if (fade >= 1 && open >= 1 && most > 0) { double n = hz / (double)most; if (n > 4.4) gap = 1.0 / most; else every = Math.Max(1, Math.Min(4, (int)Math.Round(n))); }
            double before = clock.Elapsed.TotalSeconds;
            if (!gpu.Present(every)) Thread.Sleep(120); // completely covered by another window
            else if (more && clock.Elapsed.TotalSeconds - now < .003) Thread.Sleep(6); // the screen doesn't keep time for us
            Pace(every / (double)hz, anim);
            if (gap > 0 && more && !glide) { int ms = (int)((gap - (clock.Elapsed.TotalSeconds - now)) * 1000) - 1; if (ms > 0) wake.WaitOne(ms); }

            if (thumb.done != null) MakeThumb(thumb);
            return more;
        }

        static bool Near(ref float v, float to, float k) { if (v == to) return true; Ease(ref v, to, k); return v == to; }

        public static int ScreenHz = 60;

        /// <summary>A graphics card that can't keep up gets a lighter background instead of a stuttering one.</summary>
        void Pace(double wanted, bool anim)
        {
            double took = clock.Elapsed.TotalSeconds - now; Fps = Fps <= 0 ? 1 / took : Fps * .95 + .05 / took;
            if (!anim) { slowFor = 0; return; }
            slowFor = took > Math.Max(.020, wanted * 1.7) ? slowFor + took : Math.Max(0, slowFor - took * 2);
            if (slowFor > 1.2 && quality > .4f) { quality *= .72f; slowFor = 0; }
        }

        void Params(int w, int h, BackdropSettings b, float[] c, float power, float zoom, bool react)
        {
            p[0] = w; p[1] = h; p[2] = (float)(time % 100000); p[3] = zoom;
            for (int i = 0; i < 4; i++) { p[4 + i * 4] = c[i * 3]; p[5 + i * 4] = c[i * 3 + 1]; p[6 + i * 4] = c[i * 3 + 2]; }
            p[7] = power; p[11] = react ? 1 : 0; p[15] = 1; p[19] = 1;
            p[20] = mx; p[21] = my; p[22] = mspeed; p[23] = b.Drift ? 1 : 0;
        }

        void MakeThumb((BackdropSettings b, Color[] c, Color bg, int w, int h, Action<int[]> done) t)
        {
            var tex = gpu.Texture(t.w, t.h, target: true); var keep = time;
            try
            {
                var c = new float[13]; var l = new[] { t.c[0], t.c[1], t.c[2], t.bg };
                for (int i = 0; i < 4; i++) { c[i * 3] = l[i].R / 255f; c[i * 3 + 1] = l[i].G / 255f; c[i * 3 + 2] = l[i].B / 255f; }
                time = 52; Params(t.w, t.h, t.b, c, 1, t.b.Detail / 100f, false); for (int i = 24; i < 48; i++) p[i] = 0;
                gpu.Set(cb0, p); gpu.Target(tex); gpu.Draw(ShaderOf(Backdrops.Find(t.b.Kind).Shader), cb0, cb1, t.b.Kind == "media" ? mediaTex : null); gpu.Target(null);
                t.done(gpu.ReadBack(tex));
            }
            finally { time = keep; gpu.Free(tex); }
        }

        void Free()
        {
            foreach (var s in shaders.Values) Gpu.Release(s); shaders.Clear();
            Gpu.Release(cb0); Gpu.Release(cb1);
            gpu.Free(page); gpu.Free(old); gpu.Free(bg); gpu.Free(mediaTex);
            gpu.Dispose();
        }

        public void Dispose()
        {
            if (quit) return;
            quit = true; wake.Set();
            if (thread.IsAlive) thread.Join(1500);
            layerG?.Dispose(); layer?.Dispose(); if (pin.IsAllocated) pin.Free(); layerBits = null;
            lock (gate) { if (front != IntPtr.Zero) Marshal.FreeHGlobal(front); front = IntPtr.Zero; fw = fh = 0; if (media != IntPtr.Zero) Marshal.FreeHGlobal(media); media = IntPtr.Zero; mediaBytes = 0; }
        }
    }
}
