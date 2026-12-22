using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace Vivid
{
    /// <summary>Plays a picture, GIF or video of yours as the background. Videos use Windows' own player parts, without sound.</summary>
    public sealed unsafe class BackdropMedia : IDisposable
    {
        const int MaxW = 1920, MaxH = 1200;
        readonly Compositor to; readonly string file; readonly Thread thread; volatile bool quit; readonly ManualResetEvent run = new ManualResetEvent(true);
        /// <summary>Raised on the reading thread when the file can't be shown.</summary>
        public Action<string> Failed;

        public BackdropMedia(Compositor c, string file)
        {
            to = c; this.file = file;
            thread = new Thread(Work) { IsBackground = true, Name = "Background file", Priority = ThreadPriority.BelowNormal };
            thread.SetApartmentState(ApartmentState.MTA);
        }
        public void Start() => thread.Start();
        public string File => file;
        public bool Playing { set { if (value) run.Set(); else run.Reset(); } }

        void Work()
        {
            try
            {
                if (!System.IO.File.Exists(file)) throw new FileNotFoundException();
                if (Backdrops.IsVideo(file)) Video(); else Picture();
            }
            catch (Exception ex) { if (!quit) { Program.Log(ex, quiet: true); Failed?.Invoke(Path.GetFileName(file)); } }
        }

        public static Size Fit(int w, int h) { double k = Math.Min(1, Math.Min(MaxW / (double)w, MaxH / (double)h)); return new Size(Math.Max(2, (int)(w * k) & ~1), Math.Max(2, (int)(h * k) & ~1)); }

        void Picture()
        {
            using (var img = Image.FromFile(file))
            {
                var size = Fit(img.Width, img.Height); int n = 1; int[] wait = null; FrameDimension dim = null;
                if (Backdrops.IsGif(file))
                {
                    dim = new FrameDimension(img.FrameDimensionsList[0]); n = img.GetFrameCount(dim);
                    if (n > 1) { wait = new int[n]; try { var t = img.GetPropertyItem(0x5100).Value; for (int i = 0; i < n; i++) wait[i] = BitConverter.ToInt32(t, i * 4) * 10; } catch { } for (int i = 0; i < n; i++) if (wait[i] < 20) wait[i] = 100; }
                }
                using (var b = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppRgb))
                using (var g = Graphics.FromImage(b))
                {
                    g.InterpolationMode = n > 1 ? System.Drawing.Drawing2D.InterpolationMode.Bilinear : System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
                    for (int i = 0; !quit; i = (i + 1) % n)
                    {
                        run.WaitOne(); if (quit) return;
                        var c = Stopwatch.StartNew();
                        if (n > 1) img.SelectActiveFrame(dim, i);
                        g.Clear(Color.Black); g.DrawImage(img, new Rectangle(0, 0, size.Width, size.Height)); g.Flush();
                        var d = b.LockBits(new Rectangle(0, 0, size.Width, size.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
                        to.SetMedia(d.Scan0, size.Width, size.Height, d.Stride);
                        b.UnlockBits(d);
                        if (n == 1) return;
                        Nap(wait[i] - (int)c.ElapsedMilliseconds);
                    }
                }
            }
        }

        void Nap(double ms) { while (ms > 0 && !quit) { int k = (int)Math.Min(ms, 200); Thread.Sleep(Math.Max(1, k)); ms -= Math.Max(1, k); } }

        // ---------------- video ----------------

        [DllImport("mfplat.dll")] static extern int MFStartup(uint version, uint flags);
        [DllImport("mfplat.dll")] static extern int MFShutdown();
        [DllImport("mfplat.dll")] static extern int MFCreateAttributes(out IntPtr a, uint n);
        [DllImport("mfplat.dll")] static extern int MFCreateMediaType(out IntPtr t);
        [DllImport("mfreadwrite.dll", CharSet = CharSet.Unicode)] static extern int MFCreateSourceReaderFromURL(string url, IntPtr attributes, out IntPtr reader);

        static readonly Guid Major = new Guid("48eba18e-f8c9-4687-bf11-0a74c9f96a8f"), Sub = new Guid("f7e34c9a-42e8-4714-b74b-cb29d72c35e5"), IsVideo = new Guid("73646976-0000-0010-8000-00AA00389B71"), Rgb32 = new Guid("00000016-0000-0010-8000-00AA00389B71"),
            Nv12 = new Guid("3231564E-0000-0010-8000-00AA00389B71"), FrameSize = new Guid("1652c33d-d6b2-4012-b834-72030849a37d"), StrideOf = new Guid("644b4e48-1e02-4516-b0eb-c01ca9d49ac6"), Convert = new Guid("fb394f3d-ccf1-42ee-bbb3-f9b845d5681d"), ConvertAndScale = new Guid("0f81da2c-b537-4672-a8b2-a681b17307a3");
        const uint FirstVideo = 0xFFFFFFFC, AllStreams = 0xFFFFFFFE;

        static IntPtr Fn(IntPtr o, int i) => ((IntPtr*)*(IntPtr*)o)[i];
        static void Ok(int hr, string what) { if (hr < 0) throw new InvalidOperationException(what + " 0x" + hr.ToString("X8")); }
        static void SetInt(IntPtr a, Guid k, uint v) => ((delegate* unmanaged[Stdcall]<IntPtr, Guid*, uint, int>)Fn(a, 21))(a, &k, v);
        static void SetLong(IntPtr a, Guid k, ulong v) => ((delegate* unmanaged[Stdcall]<IntPtr, Guid*, ulong, int>)Fn(a, 22))(a, &k, v);
        static void SetId(IntPtr a, Guid k, Guid v) => ((delegate* unmanaged[Stdcall]<IntPtr, Guid*, Guid*, int>)Fn(a, 24))(a, &k, &v);
        static bool GetInt(IntPtr a, Guid k, out uint v) { uint x = 0; bool ok = ((delegate* unmanaged[Stdcall]<IntPtr, Guid*, uint*, int>)Fn(a, 7))(a, &k, &x) >= 0; v = x; return ok; }
        static bool GetLong(IntPtr a, Guid k, out ulong v) { ulong x = 0; bool ok = ((delegate* unmanaged[Stdcall]<IntPtr, Guid*, ulong*, int>)Fn(a, 8))(a, &k, &x) >= 0; v = x; return ok; }

        void Video()
        {
            Ok(MFStartup(0x20070, 0), "video start");
            IntPtr reader = IntPtr.Zero;
            try
            {
                reader = OpenVideo(true, false); if (reader == IntPtr.Zero) reader = OpenVideo(false, false); bool raw = false;
                if (reader == IntPtr.Zero) { raw = true; reader = OpenVideo(false, true); } // frames as the decoder makes them, converted here
                if (reader == IntPtr.Zero) throw new InvalidOperationException("this video can't be read, " + why);
                IntPtr t; Ok(((delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr*, int>)Fn(reader, 6))(reader, FirstVideo, &t), "video type");
                GetLong(t, FrameSize, out ulong wh); int stride = GetInt(t, StrideOf, out uint st) ? (int)st : 0; Marshal.Release(t);
                int w = (int)(wh >> 32), h = (int)(wh & 0xFFFFFFFF); if (w < 2 || h < 2 || w > 8192 || h > 8192) throw new InvalidOperationException("video size");
                if (stride == 0) stride = raw ? w : w * 4;
                var clock = Stopwatch.StartNew(); double start = 0; bool fresh = true; int shown = 0;
                while (!quit)
                {
                    if (!run.WaitOne(0)) { run.WaitOne(); fresh = true; }
                    if (quit) return;
                    uint idx, flags; long at; IntPtr s = IntPtr.Zero;
                    Ok(((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, uint*, uint*, long*, IntPtr*, int>)Fn(reader, 9))(reader, FirstVideo, 0, &idx, &flags, &at, &s), "video frame");
                    if ((flags & 1) != 0) throw new InvalidOperationException("video stream");
                    if (s != IntPtr.Zero)
                    {
                        try
                        {
                            double ms = at / 1e4; if (fresh) { start = clock.Elapsed.TotalMilliseconds - ms; fresh = false; }
                            double early = start + ms - clock.Elapsed.TotalMilliseconds;
                            if (early > 1500) { start -= early; early = 0; }
                            if (early < -80) { if (early < -1000) fresh = true; if (shown % 3 != 0) { shown++; continue; } } // behind: skip some
                            Nap(early); Show(s, w, h, stride, raw); shown++;
                        }
                        finally { Marshal.Release(s); }
                    }
                    if ((flags & 2) != 0)
                    {
                        if (shown == 0) throw new InvalidOperationException("no frames"); // back to the start
                        var none = Guid.Empty; var pv = stackalloc long[3]; pv[0] = 20; pv[1] = 0; pv[2] = 0;
                        Ok(((delegate* unmanaged[Stdcall]<IntPtr, Guid*, long*, int>)Fn(reader, 8))(reader, &none, pv), "loop"); fresh = true;
                    }
                }
            }
            finally { if (reader != IntPtr.Zero) Marshal.Release(reader); MFShutdown(); }
        }

        string why = "";
        IntPtr OpenVideo(bool scale, bool raw)
        {
            Ok(MFCreateAttributes(out var a, 1), "attributes"); IntPtr r = IntPtr.Zero, t = IntPtr.Zero;
            try
            {
                if (!raw) SetInt(a, scale ? ConvertAndScale : Convert, 1);
                int hr = MFCreateSourceReaderFromURL(file, a, out r); why = "open 0x" + hr.ToString("X8"); if (hr < 0) return IntPtr.Zero;
                ((delegate* unmanaged[Stdcall]<IntPtr, uint, int, int>)Fn(r, 4))(r, AllStreams, 0);
                ((delegate* unmanaged[Stdcall]<IntPtr, uint, int, int>)Fn(r, 4))(r, FirstVideo, 1);
                Ok(MFCreateMediaType(out t), "type"); SetId(t, Major, IsVideo); SetId(t, Sub, raw ? Nv12 : Rgb32);
                if (scale)
                {
                    IntPtr nt; if (((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, IntPtr*, int>)Fn(r, 5))(r, FirstVideo, 0, &nt) >= 0)
                    { if (GetLong(nt, FrameSize, out ulong wh)) { var f = Fit((int)(wh >> 32), (int)(wh & 0xFFFFFFFF)); SetLong(t, FrameSize, (ulong)f.Width << 32 | (uint)f.Height); } Marshal.Release(nt); }
                }
                hr = ((delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr, IntPtr, int>)Fn(r, 7))(r, FirstVideo, IntPtr.Zero, t); why = "format 0x" + hr.ToString("X8");
                if (hr >= 0) { var ok = r; r = IntPtr.Zero; return ok; }
                return IntPtr.Zero;
            }
            finally { if (t != IntPtr.Zero) Marshal.Release(t); if (r != IntPtr.Zero) Marshal.Release(r); Marshal.Release(a); }
        }

        void Show(IntPtr sample, int w, int h, int stride, bool raw)
        {
            IntPtr b; if (((delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, int>)Fn(sample, 41))(sample, &b) < 0) return;
            try
            {
                IntPtr d; uint max, n; if (((delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, uint*, uint*, int>)Fn(b, 3))(b, &d, &max, &n) < 0) return;
                int row = Math.Abs(stride); if (raw) FromNv12((byte*)d, n, w, h, row); else if (n >= (long)row * h) to.SetMedia(stride < 0 ? d + (h - 1) * row : d, w, h, stride); // some videos are stored bottom row first
                ((delegate* unmanaged[Stdcall]<IntPtr, int>)Fn(b, 4))(b);
            }
            finally { Marshal.Release(b); }
        }

        int[] rgb;
        /// <summary>Brightness for every pixel, color for every 2×2 block (BT.709). Big videos are halved on the way.</summary>
        void FromNv12(byte* d, uint n, int w, int h, int row)
        {
            row = Math.Max(row, w); int rows = (int)(n * 2L / 3 / row); if (rows < h) return; // the decoder may pad the height
            int half = w > 1400 ? 2 : 1, ow = w / half, oh = h / half; if (rgb == null || rgb.Length != ow * oh) rgb = new int[ow * oh];
            byte* uv = d + (long)row * rows;
            fixed (int* o = rgb)
            {
                for (int y = 0; y < oh; y++)
                {
                    byte* yp = d + (long)(y * half) * row, cp = uv + (long)(y * half / 2) * row; int* q = o + y * ow;
                    for (int x = 0; x < ow; x++)
                    {
                        int sx = x * half, c = (yp[sx] - 16) * 298, u = cp[sx & ~1] - 128, v = cp[(sx & ~1) + 1] - 128;
                        int r = c + 459 * v + 128 >> 8, g = c - 55 * u - 136 * v + 128 >> 8, b = c + 541 * u + 128 >> 8;
                        q[x] = (r < 0 ? 0 : r > 255 ? 255 : r) << 16 | (g < 0 ? 0 : g > 255 ? 255 : g) << 8 | (b < 0 ? 0 : b > 255 ? 255 : b) | unchecked((int)0xFF000000);
                    }
                }
                to.SetMedia((IntPtr)o, ow, oh, ow * 4);
            }
        }

        public void Dispose() { quit = true; run.Set(); if (thread.IsAlive && Thread.CurrentThread != thread) thread.Join(800); }
    }
}
