using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace Vivid
{
    public sealed class ClipJob
    {
        /// <summary>Any window on the monitor to record.</summary>
        public IntPtr Window;
        /// <summary>Picture height at most; 0 for the size of the screen.</summary>
        public int Tall = 1080;
        public int Fps = 60, Seconds = 30;
        /// <summary>1 is normal quality.</summary>
        public double Quality = 1;
        public bool Sound = true, Mic;
        /// <summary>Testing: 0 tries everything in order, otherwise only that way of compressing.</summary>
        public int Only = -1;

        /// <summary>Bits per second for a picture of this size.</summary>
        public static int Rate(int w, int h, int fps, double quality) => (int)Math.Max(2e6, Math.Min(80e6, w * (double)h * Math.Pow(fps / 60.0, .75) * 7.2 * quality));
    }

    /// <summary>
    /// Keeps the last stretch of the screen and the PC's sound, compressed, in memory. The picture comes from Windows'
    /// own screen duplication (what Snipping Tool and streaming apps use), so nothing touches the game. The graphics
    /// card shrinks, converts and compresses it; without a card that can, the processor does.
    /// </summary>
    public sealed unsafe class ClipEngine : IDisposable
    {
        readonly ClipJob job; readonly Thread thread; volatile bool stop, paused; ClipRing video, sound; ClipSound mic; long shift; readonly object clock = new object();
        public string Error { get; private set; } = "";
        /// <summary>How it's compressed, for the log and the Clips page.</summary>
        public string How { get; private set; } = "";
        public string Device { get; private set; } = "";
        public int Width { get; private set; }
        public int Height { get; private set; }
        public long Written, Missed;
        public bool Running { get; private set; }
        public int Megabytes => ((video?.Bytes ?? 0) + (sound?.Bytes ?? 0)) >> 20;
        public string SoundError => mic?.Error ?? "";

        public ClipEngine(ClipJob j) { job = j; thread = new Thread(Run) { IsBackground = true, Name = "Batware clips", Priority = ThreadPriority.AboveNormal }; thread.Start(); }

        [DllImport("kernel32.dll")] static extern bool QueryPerformanceCounter(out long n);
        [DllImport("kernel32.dll")] static extern bool QueryPerformanceFrequency(out long n);
        static readonly double Tick = Freq();
        static double Freq() { if (!Native.IsWindows) return 1e7 / Stopwatch.Frequency; QueryPerformanceFrequency(out long f); return 1e7 / f; }
        /// <summary>Windows' clock in 100 ns steps, the same one its sound uses.</summary>
        public static long Now { get { if (!Native.IsWindows) return (long)(Stopwatch.GetTimestamp() * Tick); QueryPerformanceCounter(out long n); return (long)(n * Tick); } }
        /// <summary>Time in the recording: stands still while paused.</summary>
        long Line(long t) { lock (clock) return t - shift; }

        /// <summary>The desktop isn't recorded: paused while the game isn't in front.</summary>
        public bool Paused { get => paused; set => paused = value; }

        // ---------------- Windows ----------------

        [DllImport("dxgi.dll")] static extern int CreateDXGIFactory1(ref Guid id, out IntPtr f);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h, uint f);
        [DllImport("kernel32.dll")] static extern IntPtr CreateWaitableTimerExW(IntPtr a, IntPtr name, uint flags, uint access);
        [DllImport("kernel32.dll")] static extern bool SetWaitableTimer(IntPtr h, ref long due, int period, IntPtr fn, IntPtr arg, bool resume);
        [DllImport("kernel32.dll")] static extern uint WaitForSingleObject(IntPtr h, uint ms);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint ms);
        [DllImport("winmm.dll")] static extern uint timeEndPeriod(uint ms);
        [StructLayout(LayoutKind.Sequential)] struct FrameInfo { public long Shown, Mouse; public uint Frames; public int Joined, Protected, X, Y, Visible; public uint A, B; }

        static IntPtr Fn(IntPtr o, int i) => ((IntPtr*)*(IntPtr*)o)[i];
        static void Check(int hr, string what) { if (hr < 0) throw new COMException(what + " 0x" + hr.ToString("X8"), hr); }
        static void Free(ref IntPtr o) { if (o != IntPtr.Zero) Marshal.Release(o); o = IntPtr.Zero; }

        Gpu gpu; IntPtr output, dup; Gpu.Tex desk; IntPtr luma, chroma, plain; int deskW, deskH; bool fresh;

        /// <summary>The graphics card and output the window's monitor hangs on.</summary>
        void Open()
        {
            var fid = new Guid("770aae78-f26f-4dba-a829-253c83d1b387"); var oid = new Guid("00cddea8-939b-4b83-a340-a685226666cc"); IntPtr want = MonitorFromWindow(job.Window, 1), first = IntPtr.Zero, firstOut = IntPtr.Zero;
            Check(CreateDXGIFactory1(ref fid, out IntPtr f), "graphics"); IntPtr adapter = IntPtr.Zero;
            try
            {
                for (uint a = 0; a < 16 && output == IntPtr.Zero; a++)
                {
                    IntPtr ad = IntPtr.Zero; if (((delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr*, int>)Fn(f, 12))(f, a, &ad) < 0) break;
                    for (uint i = 0; i < 16; i++)
                    {
                        IntPtr o = IntPtr.Zero; if (((delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr*, int>)Fn(ad, 7))(ad, i, &o) < 0) break;
                        var d = stackalloc byte[96]; ((delegate* unmanaged[Stdcall]<IntPtr, byte*, int>)Fn(o, 7))(o, d); IntPtr mon = *(IntPtr*)(d + 88), o1 = IntPtr.Zero;
                        ((delegate* unmanaged[Stdcall]<IntPtr, Guid*, IntPtr*, int>)Fn(o, 0))(o, &oid, &o1); Marshal.Release(o);
                        if (o1 == IntPtr.Zero) continue;
                        if (mon == want) { output = o1; adapter = ad; Marshal.AddRef(ad); break; }
                        if (firstOut == IntPtr.Zero) { firstOut = o1; first = ad; Marshal.AddRef(ad); } else Marshal.Release(o1);
                    }
                    Marshal.Release(ad);
                }
                if (output == IntPtr.Zero) { output = firstOut; adapter = first; firstOut = first = IntPtr.Zero; }
                if (output == IntPtr.Zero) throw new InvalidOperationException("no monitor");
                gpu = new Gpu(adapter); luma = gpu.Shader("PS_Luma"); chroma = gpu.Shader("PS_Chroma"); plain = gpu.Shader("PS_Plain");
            }
            finally { Free(ref first); Free(ref firstOut); Free(ref adapter); Free(ref f); }
        }

        /// <summary>False while Windows won't give the picture (a secure screen, or a game that's just changing mode).</summary>
        bool Attach()
        {
            if (dup != IntPtr.Zero) return true;
            if (MediaWriter.Pretend != null) { if (desk == null) { deskW = 1280; deskH = 720; desk = gpu.Texture(deskW, deskH, true); } return true; }
            IntPtr d = IntPtr.Zero; int hr = ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr*, int>)Fn(output, 22))(output, gpu.Device, &d);
            if (hr < 0) { lastHr = hr; return false; }
            var q = stackalloc uint[9]; ((delegate* unmanaged[Stdcall]<IntPtr, uint*, void>)Fn(d, 7))(d, q);
            if (q[7] > 1) { Marshal.Release(d); throw new InvalidOperationException("a turned screen can't be recorded"); }
            dup = d; int w = (int)q[0], h = (int)q[1];
            if (desk == null || w != deskW || h != deskH) { gpu.Free(desk); desk = gpu.Texture(w, h, true); deskW = w; deskH = h; fresh = false; }
            return true;
        }
        int lastHr;

        /// <summary>The newest picture, if there's one since last time.</summary>
        bool Grab()
        {
            if (MediaWriter.Pretend != null) { var px = new int[deskW * deskH]; int c = unchecked((int)0xFF203040) + (int)(Now / 200000 % 200) * 0x10101; for (int i = 0; i < px.Length; i++) px[i] = c; fixed (int* p = px) gpu.Upload(desk, (IntPtr)p, deskW * 4, 0, 0, deskW, deskH); return fresh = true; }
            FrameInfo info; IntPtr res = IntPtr.Zero; int hr = ((delegate* unmanaged[Stdcall]<IntPtr, uint, FrameInfo*, IntPtr*, int>)Fn(dup, 8))(dup, fresh ? 0u : 50u, &info, &res);
            if (hr == unchecked((int)0x887A0027)) return false; // nothing new
            if (hr < 0) { lastHr = hr; Free(ref dup); if (hr != unchecked((int)0x887A0026)) Check(hr, "frame"); return false; }
            bool news = false;
            try
            {
                if (info.Shown != 0)
                {
                    var tid = new Guid("6f15aaf2-d208-4e89-9ab4-489535d34f9c"); IntPtr t = IntPtr.Zero;
                    if (((delegate* unmanaged[Stdcall]<IntPtr, Guid*, IntPtr*, int>)Fn(res, 0))(res, &tid, &t) >= 0 && t != IntPtr.Zero) { gpu.CopyRaw(desk.T, t); Marshal.Release(t); news = fresh = true; }
                }
            }
            finally { Free(ref res); ((delegate* unmanaged[Stdcall]<IntPtr, int>)Fn(dup, 14))(dup); }
            return news;
        }

        // ---------------- compressing ----------------

        sealed class Slot { public Gpu.Tex Tex, Y, UV; public IntPtr Buffer; }
        MediaWriter writer; Slot[] slots; Gpu.Tex cy, cuv; readonly IntPtr[] sy = new IntPtr[2], suv = new IntPtr[2]; readonly long[] held = { -1, -1 }; int flip, way; IntPtr manager;
        static readonly string[] Ways = { "graphics card", "graphics card, copied", "processor" };

        void StartWriter()
        {
            int from = job.Only >= 0 ? job.Only : way; Exception last = null;
            for (way = from; way < Ways.Length && (job.Only < 0 || way == job.Only); way++)
            {
                try
                {
                    if (way == 0)
                    {
                        MediaWriter.Manager(gpu.Device, out manager); slots = new Slot[8];
                        for (int i = 0; i < slots.Length; i++) { var t = gpu.Surface(Width, Height, Gpu.NV12); slots[i] = new Slot { Tex = t }; slots[i].Y = gpu.Plane(t, false); slots[i].UV = gpu.Plane(t, true); slots[i].Buffer = MediaWriter.BufferOf(t.T, Width * Height * 3 / 2); }
                    }
                    else
                    {
                        cy = gpu.Surface(Width, Height, Gpu.R8); cuv = gpu.Surface(Width / 2, Height / 2, Gpu.RG8); for (int i = 0; i < 2; i++) { sy[i] = gpu.Staging(cy); suv[i] = gpu.Staging(cuv); held[i] = -1; }
                    }
                    writer = MediaWriter.Video(Width, Height, job.Fps, ClipJob.Rate(Width, Height, job.Fps, job.Quality), way < 2, manager, (d, n, t, dur) => video.Add(d, 0, n, t, Mp4.HasKey(d, 0, n)));
                    How = Ways[way]; Device = writer.Name; begun = Now; Written = Missed = 0; return;
                }
                catch (Exception ex) { last = ex; StopWriter(); Program.Log(new InvalidOperationException("clips, " + Ways[way] + ": " + ex.Message), quiet: true); }
            }
            throw last ?? new InvalidOperationException("this PC can't compress video");
        }
        long begun;

        void StopWriter()
        {
            writer?.Dispose(); writer = null;
            if (slots != null) foreach (var s in slots) if (s != null) { Free(ref s.Buffer); gpu.Free(s.Y); gpu.Free(s.UV); gpu.Free(s.Tex); }
            slots = null; gpu?.Free(cy); gpu?.Free(cuv); cy = cuv = null; for (int i = 0; i < 2; i++) { Free(ref sy[i]); Free(ref suv[i]); }
            Free(ref manager);
        }

        void Convert(Gpu.Tex y, Gpu.Tex uv) { gpu.Target(y); gpu.Draw(luma, IntPtr.Zero, IntPtr.Zero, desk); gpu.Target(uv); gpu.Draw(chroma, IntPtr.Zero, IntPtr.Zero, desk); }

        void Encode(long time)
        {
            long dur = 10000000L / job.Fps;
            if (way == 0)
            {
                Slot s = null; foreach (var x in slots) { Marshal.AddRef(x.Buffer); if (Marshal.Release(x.Buffer) == 1) { s = x; break; } } // still being read otherwise
                if (s == null) { Missed++; return; }
                Convert(s.Y, s.UV); gpu.Flush(); if (writer.Write(s.Buffer, time, dur)) Written++; else Missed++; return;
            }
            // read what was converted last time, so nothing waits for the card
            Convert(cy, cuv); gpu.CopyRaw(sy[flip], cy.T); gpu.CopyRaw(suv[flip], cuv.T); gpu.Flush(); held[flip] = time; flip ^= 1;
            if (held[flip] < 0) return;
            IntPtr b = MediaWriter.Memory(Width * Height * 3 / 2, out byte* p);
            try { gpu.ReadRows(sy[flip], p, Width, Height); gpu.ReadRows(suv[flip], p + Width * Height, Width, Height / 2); MediaWriter.Filled(b, Width * Height * 3 / 2); if (writer.Write(b, held[flip], dur)) Written++; else Missed++; }
            finally { Marshal.Release(b); }
        }

        // ---------------- the loop ----------------

        void Run()
        {
            IntPtr timer = IntPtr.Zero; bool fine = false;
            try
            {
                MediaWriter.Startup(); Open();
                timer = CreateWaitableTimerExW(IntPtr.Zero, IntPtr.Zero, 2, 0x1F0003); // the precise kind, on Windows 10 1803 and later
                if (timer == IntPtr.Zero) { fine = true; timeBeginPeriod(1); timer = CreateWaitableTimerExW(IntPtr.Zero, IntPtr.Zero, 0, 0x1F0003); }
                double frame = 1e7 / job.Fps; long next = Now, last = -1, lastPicture = 0; bool was = false; shift = Now; int lost = 0;
                while (!stop)
                {
                    long now = Now;
                    if (paused)
                    {
                        if (!was) { was = true; if (mic != null) mic.Muted = true; Free(ref dup); }
                        Thumb(); Thread.Sleep(30); continue;
                    }
                    if (was) { was = false; lock (clock) shift = now - (last + 1) * 10000000L / job.Fps; next = now; if (mic != null) mic.Muted = false; }
                    if (now < next) { long due = now - next; if (timer != IntPtr.Zero) { SetWaitableTimer(timer, ref due, 0, IntPtr.Zero, IntPtr.Zero, false); WaitForSingleObject(timer, 100); } else Thread.Sleep(1); }
                    next = Math.Max(next + (long)frame, Now - (long)frame);

                    if (!Attach()) { if (++lost > 100 && !Running) Check(lastHr, "Windows didn't hand over the picture,"); Thread.Sleep(100); next = Now; continue; }
                    lost = 0; bool news = Grab(); if (!fresh) continue;
                    int h = job.Tall > 0 && deskH > job.Tall ? job.Tall : deskH, w = (int)Math.Round(deskW * (double)h / deskH); w &= ~1; h &= ~1;
                    if (writer == null || w != Width || h != Height)
                    {
                        // first picture, or another resolution: a clip can't change size halfway
                        StopWriter(); Width = w; Height = h; int rate = ClipJob.Rate(w, h, job.Fps, job.Quality), secs = job.Seconds + 3;
                        if (video == null) video = new ClipRing((int)Math.Min(1500e6, rate / 8.0 * secs * 1.15)); else video.Clear();
                        if (sound == null && (job.Sound || job.Mic)) { sound = new ClipRing(24000 * secs); mic = new ClipSound(job.Sound, job.Mic, Line, (d, n, t) => sound.Add(d, 0, n, t, true)); } else sound?.Clear();
                        StartWriter(); Running = true;
                    }
                    now = Now; if (!news && now - lastPicture < 1000000) { Thumb(); continue; } // a still screen: ten a second is plenty
                    long at = (long)Math.Round(Line(now) / frame); if (at <= last) { Thumb(); continue; }
                    last = at; lastPicture = now; newest = (long)(at * frame); Encode(newest);
                    if (writer.Failed.Length > 0 || (video.Count == 0 && Written + Missed > job.Fps && Now - begun > 30000000))
                    {
                        // it took the pictures and gave nothing back
                        Program.Log(new InvalidOperationException("clips, " + How + ": " + (writer.Failed.Length > 0 ? writer.Failed : "no video came out")), quiet: true);
                        StopWriter(); way++; if (way >= Ways.Length || job.Only >= 0) throw new InvalidOperationException("this PC can't compress video"); StartWriter();
                    }
                    Thumb();
                }
            }
            catch (Exception ex) { Error = ex.Message; Program.Log(ex, quiet: true); }
            finally
            {
                Running = false; try { mic?.Dispose(); } catch { }
                try { StopWriter(); } catch { }
                if (fine) timeEndPeriod(1); if (timer != IntPtr.Zero) CloseHandle(timer);
                Gpu.Release(luma); Gpu.Release(chroma); Gpu.Release(plain); Free(ref dup); Free(ref output); try { gpu?.Free(desk); gpu?.Dispose(); } catch { }
            }
        }

        // ---------------- saving ----------------

        Bitmap thumb; volatile bool wantThumb; readonly ManualResetEvent thumbDone = new ManualResetEvent(false);
        void Thumb()
        {
            if (!wantThumb) return; wantThumb = false; Gpu.Tex t = null;
            try
            {
                if (!fresh) return; int w = 480, h = Math.Max(2, w * deskH / deskW); t = gpu.Texture(w, h, true); gpu.Target(t); gpu.Draw(plain, IntPtr.Zero, IntPtr.Zero, desk);
                var px = gpu.ReadBack(t); var b = new Bitmap(w, h, PixelFormat.Format32bppRgb); var l = b.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb); Marshal.Copy(px, 0, l.Scan0, px.Length); b.UnlockBits(l); thumb = b;
            }
            catch (Exception ex) { Program.Log(ex, quiet: true); }
            finally { gpu.Free(t); thumbDone.Set(); }
        }

        /// <summary>Seconds that can be saved right now.</summary>
        public double Ready { get { long o = video?.Oldest ?? -1; return o < 0 ? 0 : Math.Max(0, Math.Min(job.Seconds, (newest - o) / 1e7)); } }
        long newest;

        /// <summary>Writes the last seconds to a file. Blocks: call it from a background thread. Returns the length.</summary>
        public double Save(string path, double seconds, out Bitmap picture)
        {
            thumb = null; thumbDone.Reset(); wantThumb = true; thumbDone.WaitOne(700); picture = thumb;
            if (video == null) throw new InvalidOperationException("nothing recorded yet");
            var v = video.Since(0, true, out _); if (v.Count == 0) throw new InvalidOperationException("nothing recorded yet");
            long end = v.Max(p => p.Time); v = video.Since(end - (long)(seconds * 1e7), true, out var vd); var ad = new byte[0]; var a = sound?.Since(v[0].Time, false, out ad) ?? new List<Packet>();
            Mp4.Write(path, Width, Height, vd, v, ad, a, writer?.Header); return (v.Max(p => p.Time) - v[0].Time) / 1e7;
        }

        public void Dispose() { stop = true; if (Thread.CurrentThread != thread) thread.Join(3000); }
    }

    /// <summary>
    /// Windows' own video and sound compressors (Media Foundation), fed one picture or bit of sound at a time.
    /// Graphics cards bring their own; those work at their own pace and say when they want or have something.
    /// </summary>
    public sealed unsafe class MediaWriter : IDisposable
    {
        [DllImport("mfplat.dll")] static extern int MFStartup(uint v, uint f);
        [DllImport("mfplat.dll")] static extern int MFCreateMediaType(out IntPtr t);
        [DllImport("mfplat.dll")] static extern int MFCreateSample(out IntPtr s);
        [DllImport("mfplat.dll")] static extern int MFCreateMemoryBuffer(uint n, out IntPtr b);
        [DllImport("mfplat.dll")] static extern int MFCreateDXGISurfaceBuffer(ref Guid id, IntPtr tex, uint sub, bool bottomUp, out IntPtr b);
        [DllImport("mfplat.dll")] static extern int MFCreateDXGIDeviceManager(out uint token, out IntPtr m);
        [DllImport("mfplat.dll")] static extern int MFTEnumEx(Guid category, uint flags, Guid* input, Guid* output, IntPtr** list, uint* n);
        public delegate void Got(byte[] d, int n, long time, long dur);
        [StructLayout(LayoutKind.Sequential)] struct OutInfo { public uint Flags, Size, Align; }
        [StructLayout(LayoutKind.Sequential)] struct OutData { public uint Stream; public IntPtr Sample; public uint Status; public IntPtr Events; }
        [StructLayout(LayoutKind.Explicit, Size = 24)] struct Var { [FieldOffset(0)] public ushort Kind; [FieldOffset(8)] public uint Value; }

        static Guid G(string s) => new Guid(s);
        static Guid Four(uint c) => new Guid(c, 0, 0x10, 0x80, 0, 0, 0xAA, 0, 0x38, 0x9B, 0x71);
        static readonly Guid Major = G("48eba18e-f8c9-4687-bf11-0a74c9f96a8f"), Sub = G("f7e34c9a-42e8-4714-b74b-cb29d72c35e5"), VideoKind = Four(0x73646976), SoundKind = Four(0x73647561), H264 = Four(0x34363248), NV12 = Four(0x3231564E), AAC = Four(0x1610), PCM = Four(1),
            VideoEncoders = G("f79eac7d-e545-4387-bdee-d647d7bde42a"), SoundEncoders = G("91c64bd0-f91e-4d8c-9276-db248279d975"), Transform = G("bf94c121-5b05-4e6f-8000-ba598961414d");
        const int NeedMore = unchecked((int)0xC00D6D72), Changed = unchecked((int)0xC00D6D61), Full = unchecked((int)0xC00D36B5), NoEvents = unchecked((int)0xC00D3E80);
        static IntPtr Fn(IntPtr o, int i) => ((IntPtr*)*(IntPtr*)o)[i];
        static void Check(int hr, string what) { if (hr < 0) throw new COMException(what + " 0x" + hr.ToString("X8"), hr); }
        static void U32(IntPtr a, string k, uint v) { var g = G(k); Check(((delegate* unmanaged[Stdcall]<IntPtr, Guid*, uint, int>)Fn(a, 21))(a, &g, v), "attribute"); }
        static uint Get(IntPtr a, string k) { var g = G(k); uint v = 0; return ((delegate* unmanaged[Stdcall]<IntPtr, Guid*, uint*, int>)Fn(a, 7))(a, &g, &v) < 0 ? 0 : v; }
        static void U64(IntPtr a, string k, uint hi, uint lo) { var g = G(k); Check(((delegate* unmanaged[Stdcall]<IntPtr, Guid*, ulong, int>)Fn(a, 22))(a, &g, (ulong)hi << 32 | lo), "attribute"); }
        static void Id(IntPtr a, Guid k, Guid v) => Check(((delegate* unmanaged[Stdcall]<IntPtr, Guid*, Guid*, int>)Fn(a, 24))(a, &k, &v), "attribute");
        static void Free(ref IntPtr o) { if (o != IntPtr.Zero) Marshal.Release(o); o = IntPtr.Zero; }
        static IntPtr Ask(IntPtr o, string id) { var g = G(id); IntPtr r = IntPtr.Zero; return ((delegate* unmanaged[Stdcall]<IntPtr, Guid*, IntPtr*, int>)Fn(o, 0))(o, &g, &r) < 0 ? IntPtr.Zero : r; }

        static bool up; static readonly object once = new object();
        public static void Startup() { lock (once) { if (up) return; Check(MFStartup(0x00020070, 1), "Windows' media tools"); up = true; } }

        /// <summary>Lets the compressor read textures straight from the graphics card.</summary>
        public static void Manager(IntPtr device, out IntPtr m) { Check(MFCreateDXGIDeviceManager(out uint token, out m), "manager"); Check(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, uint, int>)Fn(m, 7))(m, device, token), "manager"); }
        public static IntPtr BufferOf(IntPtr texture, int bytes) { var id = G("6f15aaf2-d208-4e89-9ab4-489535d34f9c"); Check(MFCreateDXGISurfaceBuffer(ref id, texture, 0, false, out IntPtr b), "buffer"); Filled(b, bytes); return b; }
        static byte* Lock(IntPtr b, out int n) { byte* q; uint max, now; Check(((delegate* unmanaged[Stdcall]<IntPtr, byte**, uint*, uint*, int>)Fn(b, 3))(b, &q, &max, &now), "memory"); n = (int)now; return q; }
        static void Unlock(IntPtr b) => ((delegate* unmanaged[Stdcall]<IntPtr, int>)Fn(b, 4))(b);
        /// <summary>A block of memory to fill; call <see cref="Filled"/> when it is.</summary>
        public static IntPtr Memory(int n, out byte* p) { Check(MFCreateMemoryBuffer((uint)n, out IntPtr b), "memory"); p = Lock(b, out _); Unlock(b); return b; }
        public static void Filled(IntPtr b, int n) => Check(((delegate* unmanaged[Stdcall]<IntPtr, uint, int>)Fn(b, 6))(b, (uint)n), "length");

        // ---------------- finding one that works ----------------

        IntPtr t, act, events; int wants; bool own; byte[] buf = new byte[1 << 18]; readonly Got to; bool started;
        public string Failed { get; private set; } = "";
        public string Name { get; private set; } = "";
        MediaWriter(Got to) { this.to = to; }
        /// <summary>Tests: stands in for Windows' compressors. Gets "is it video" and the time, gives back a compressed piece.</summary>
        internal static Func<bool, long, byte[]> Pretend; bool pretend, picture;

        static MediaWriter Find(Guid category, uint flags, Guid[] input, Guid[] output, Got to, Action<MediaWriter> setUp)
        {
            IntPtr* list = null; uint n = 0; fixed (Guid* i = input) fixed (Guid* o = output) Check(MFTEnumEx(category, flags, i, o, &list, &n), "compressors");
            Exception last = null; MediaWriter found = null;
            for (int k = 0; k < n; k++)
            {
                if (found == null)
                {
                    var w = new MediaWriter(to) { act = list[k] }; Marshal.AddRef(w.act);
                    try
                    {
                        var id = Transform; IntPtr p = IntPtr.Zero; Check(((delegate* unmanaged[Stdcall]<IntPtr, Guid*, IntPtr*, int>)Fn(w.act, 33))(w.act, &id, &p), "compressor"); w.t = p; w.Name = NameOf(w.act);
                        setUp(w); w.Begin(); found = w;
                    }
                    catch (Exception ex) { last = ex; w.Dispose(); }
                }
                Marshal.Release(list[k]);
            }
            if (list != null) Marshal.FreeCoTaskMem((IntPtr)list);
            if (found == null) throw last ?? new InvalidOperationException("no compressor");
            return found;
        }
        static string NameOf(IntPtr a) { var g = G("314ffbae-5b41-4c95-9c19-4e7d586face3"); IntPtr p = IntPtr.Zero; uint n; if (((delegate* unmanaged[Stdcall]<IntPtr, Guid*, IntPtr*, uint*, int>)Fn(a, 13))(a, &g, &p, &n) < 0) return ""; string s = Marshal.PtrToStringUni(p); Marshal.FreeCoTaskMem(p); return s; }

        IntPtr Attributes() { IntPtr a = IntPtr.Zero; return ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, int>)Fn(t, 8))(t, &a) < 0 ? IntPtr.Zero : a; }
        int Tell(uint message, IntPtr v) => ((delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr, int>)Fn(t, 23))(t, message, v);
        int SetIn(IntPtr type) => ((delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr, uint, int>)Fn(t, 15))(t, 0, type, 0);
        int SetOut(IntPtr type) => ((delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr, uint, int>)Fn(t, 16))(t, 0, type, 0);
        void Types(IntPtr o, IntPtr i)
        {
            int hr = SetOut(o); if (hr >= 0) hr = SetIn(i); if (hr >= 0) return;
            int hr2 = SetIn(i); if (hr2 >= 0) hr2 = SetOut(o); Check(hr2 < 0 ? hr : 0, "format"); // some want it the other way around
        }

        void Begin()
        {
            Tell(0x10000000, IntPtr.Zero); Check(Tell(0x10000003, IntPtr.Zero), "start"); started = true;
        }

        public static MediaWriter Video(int width, int height, int fps, int rate, bool hardware, IntPtr manager, Got to)
        {
            if (Pretend != null) return new MediaWriter(to) { pretend = true, picture = true, Name = "pretend" };
            // card: at its own pace; processor: straight through
            return Find(VideoEncoders, hardware ? 0x44u : 0x41u, new[] { VideoKind, NV12 }, new[] { VideoKind, H264 }, to, w =>
            {
                IntPtr a = w.Attributes();
                if (a != IntPtr.Zero)
                    try
                    {
                        if (Get(a, "f81a699a-649a-497d-8c73-29f8fed6ad7a") != 0) { U32(a, "e5666d6b-3422-4eb6-a421-da7db1f8e207", 1); w.own = true; w.events = Ask(w.t, "2cd0bd52-bcd5-4b89-b62c-eadc0c031e7d"); if (w.events == IntPtr.Zero) throw new InvalidOperationException("no events"); }
                        if (manager != IntPtr.Zero) { if (Get(a, "206b4fc8-fcf9-4c51-afe3-9764369e33a0") == 0) throw new InvalidOperationException("can't read from the card"); Check(w.Tell(2, manager), "card"); }
                    }
                    finally { Free(ref a); }
                else if (manager != IntPtr.Zero) throw new InvalidOperationException("can't read from the card");

                IntPtr api = Ask(w.t, "901db4c7-31ce-41a2-85dc-8fa0bf41b8da");
                void Option(string id, uint v, bool flag = false) { if (api == IntPtr.Zero) return; var g = G(id); var x = new Var { Kind = (ushort)(flag ? 11 : 19), Value = flag ? 0xFFFFu : v }; ((delegate* unmanaged[Stdcall]<IntPtr, Guid*, Var*, int>)Fn(api, 9))(api, &g, &x); } // not every card knows every one
                void Options() { Option("1c0608e9-370c-4710-8a58-cb6181c42423", 0); Option("f7222374-2144-4815-b550-a37f8e12ee52", (uint)rate); Option("95f31b26-95a4-41aa-9303-246a7fc6eef1", (uint)fps); Option("8d390aac-dc5c-4200-b57f-814d04babab2", 0); Option("9c27891a-ed7a-40e1-88e8-b22727a024ee", 0, true); } // steady rate, a key picture every second, none that wait for later ones
                try
                {
                    Options(); COMException last = null; bool ok = false;
                    foreach (var (profile, colors) in new[] { (100u, true), (100u, false), (77u, false) })
                    {
                        IntPtr o = IntPtr.Zero, i = IntPtr.Zero;
                        try
                        {
                            Check(MFCreateMediaType(out o), "type"); Check(MFCreateMediaType(out i), "type");
                            foreach (var x in new[] { o, i })
                            {
                                Id(x, Major, VideoKind); Id(x, Sub, x == o ? H264 : NV12); U64(x, "1652c33d-d6b2-4012-b834-72030849a37d", (uint)width, (uint)height); U64(x, "c459a2e8-3d2c-4e44-b132-fee5156c7bb0", (uint)fps, 1); U64(x, "c6376a1e-8d0a-4027-be45-6d9a0ad39bb6", 1, 1); U32(x, "e2724bb8-e676-4806-b4b2-a8d6efb44ccd", 2);
                                if (colors) { U32(x, "c21b8ee5-b956-4071-8daf-325edf5cab11", 2); U32(x, "3e23d450-2c75-4d25-a00e-b91670d12327", 1); U32(x, "dbfbe4d7-0740-4ee0-8192-850ab0e21935", 2); U32(x, "5fb0fce9-be5c-4935-a811-ec838f8eed93", 5); }
                            }
                            U32(o, "20332624-fb0d-4d9e-bd0d-cbf6786c102e", (uint)rate); U32(o, "ad76a80b-2d5c-4e0b-b375-64e520137036", profile);
                            w.Types(o, i); ok = true; break;
                        }
                        catch (COMException ex) { last = ex; }
                        finally { Free(ref o); Free(ref i); }
                    }
                    if (!ok) throw last; Options();
                }
                finally { Free(ref api); }
            });
        }

        /// <summary>48 kHz, stereo, 16 bit in; 160 kbit/s AAC out.</summary>
        public static MediaWriter Sound(Got to) => Pretend != null ? new MediaWriter(to) { pretend = true } : Find(SoundEncoders, 0x41, new[] { SoundKind, PCM }, new[] { SoundKind, AAC }, to, w =>
        {
            IntPtr o = IntPtr.Zero, i = IntPtr.Zero;
            try
            {
                Check(MFCreateMediaType(out o), "type"); Check(MFCreateMediaType(out i), "type");
                foreach (var x in new[] { o, i }) { Id(x, Major, SoundKind); Id(x, Sub, x == o ? AAC : PCM); U32(x, "37e48bf5-645e-4c5b-89de-ada9e29b696a", 2); U32(x, "5faeeae7-0290-4c31-9e8a-c534f68d9dba", 48000); U32(x, "f2deb57f-40fa-4764-aa33-ed4f2d1ff669", 16); U32(x, "1aab75c8-cfef-451c-ab95-ac034b8e1731", x == o ? 20000u : 192000); if (x == i) U32(x, "322de230-9eeb-43bd-ab7a-ff412251541d", 4); }
                w.Types(o, i);
            }
            finally { Free(ref o); Free(ref i); }
        });

        // ---------------- working ----------------

        /// <summary>False when it's still busy with earlier ones and this one was left out.</summary>
        public bool Write(IntPtr buffer, long time, long dur)
        {
            if (pretend) { var d = Pretend(picture, time); if (d != null) to(d, d.Length, time, dur); return true; }
            if (own) { Pump(); for (int i = 0; wants == 0 && i < 6; i++) { Thread.Sleep(1); Pump(); } if (wants == 0) return false; }
            Check(MFCreateSample(out IntPtr s), "sample");
            try
            {
                Check(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int>)Fn(s, 42))(s, buffer), "sample"); ((delegate* unmanaged[Stdcall]<IntPtr, long, int>)Fn(s, 36))(s, time); ((delegate* unmanaged[Stdcall]<IntPtr, long, int>)Fn(s, 38))(s, dur);
                int hr = Put(s); if (hr == Full && !own) { Drain(); hr = Put(s); } Check(hr, "compress"); if (own) wants--;
            }
            finally { Marshal.Release(s); }
            if (own) Pump(); else Drain();
            return true;
        }
        /// <summary>The same from ordinary memory, waiting its turn.</summary>
        public void Write(byte[] picture, long time, long dur, bool wait)
        {
            if (pretend) { Write(IntPtr.Zero, time, dur); return; }
            IntPtr b = Memory(picture.Length, out byte* p); try { Marshal.Copy(picture, 0, (IntPtr)p, picture.Length); Filled(b, picture.Length); for (int i = 0; !Write(b, time, dur) && wait && i < 400; i++) Thread.Sleep(5); } finally { Marshal.Release(b); }
        }
        /// <summary>No more is coming: gets out what's still inside.</summary>
        public void Finish()
        {
            if (pretend) return; Tell(0x10000001, IntPtr.Zero); Tell(1, IntPtr.Zero);
            if (own) for (int i = 0; i < 100; i++) { Pump(); Thread.Sleep(5); } else Drain();
        }
        int Put(IntPtr s) => ((delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr, uint, int>)Fn(t, 24))(t, 0, s, 0);

        /// <summary>What a graphics card's compressor has to say: "give me another" or "here's one".</summary>
        void Pump()
        {
            for (int n = 0; n < 64; n++)
            {
                IntPtr e = IntPtr.Zero; int hr = ((delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr*, int>)Fn(events, 3))(events, 1, &e); if (hr == NoEvents || e == IntPtr.Zero) return;
                uint kind = 0; int status = 0; ((delegate* unmanaged[Stdcall]<IntPtr, uint*, int>)Fn(e, 33))(e, &kind); ((delegate* unmanaged[Stdcall]<IntPtr, int*, int>)Fn(e, 35))(e, &status); Marshal.Release(e);
                if (kind == 601) wants++; else if (kind == 602) Take(); else if (kind == 1) { Failed = "0x" + status.ToString("X8"); return; }
            }
        }
        void Drain() { while (Take()) { } }

        bool Take()
        {
            OutInfo info; Check(((delegate* unmanaged[Stdcall]<IntPtr, uint, OutInfo*, int>)Fn(t, 7))(t, 0, &info), "output"); bool theirs = (info.Flags & 0x300) != 0; IntPtr mine = IntPtr.Zero, mem = IntPtr.Zero;
            try
            {
                if (!theirs) { Check(MFCreateSample(out mine), "sample"); Check(MFCreateMemoryBuffer(Math.Max(info.Size, 1u << 16), out mem), "memory"); ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int>)Fn(mine, 42))(mine, mem); }
                var d = new OutData { Sample = mine }; uint st; int hr = ((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, OutData*, uint*, int>)Fn(t, 25))(t, 0, 1, &d, &st);
                if (d.Events != IntPtr.Zero) Marshal.Release(d.Events);
                if (hr == NeedMore) return false;
                if (hr == Changed) { IntPtr ty = IntPtr.Zero; Check(((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, IntPtr*, int>)Fn(t, 14))(t, 0, 0, &ty), "format"); hr = SetOut(ty); Marshal.Release(ty); Check(hr, "format"); return true; }
                Check(hr, "compress"); if (d.Sample == IntPtr.Zero) return true;
                try { Hand(d.Sample); } finally { if (d.Sample != mine) Marshal.Release(d.Sample); }
                return true;
            }
            finally { Free(ref mem); Free(ref mine); }
        }

        void Hand(IntPtr s)
        {
            long time, dur; ((delegate* unmanaged[Stdcall]<IntPtr, long*, int>)Fn(s, 35))(s, &time); ((delegate* unmanaged[Stdcall]<IntPtr, long*, int>)Fn(s, 37))(s, &dur); IntPtr b = IntPtr.Zero; Check(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, int>)Fn(s, 41))(s, &b), "output");
            if (Header == null) Header = ReadHeader();
            try { byte* p = Lock(b, out int n); if (n > buf.Length) buf = new byte[n * 3 / 2]; Marshal.Copy((IntPtr)p, buf, 0, n); Unlock(b); if (n > 0) to(buf, n, time, dur); } finally { Marshal.Release(b); }
        }

        /// <summary>The stream's description, for cards that don't repeat it in the pictures themselves.</summary>
        public byte[] Header { get; private set; }
        byte[] ReadHeader()
        {
            {
                byte[] header; IntPtr ty = IntPtr.Zero; if (((delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr*, int>)Fn(t, 18))(t, 0, &ty) < 0) return new byte[0];
                var g = G("3c036de7-3ad0-4c9e-9216-ee6d6ac21cb3"); IntPtr p = IntPtr.Zero; uint n = 0; header = new byte[0];
                if (((delegate* unmanaged[Stdcall]<IntPtr, Guid*, IntPtr*, uint*, int>)Fn(ty, 16))(ty, &g, &p, &n) >= 0 && p != IntPtr.Zero) { header = new byte[n]; Marshal.Copy(p, header, 0, (int)n); Marshal.FreeCoTaskMem(p); }
                Marshal.Release(ty); return header;
            }
        }

        public void Dispose()
        {
            if (t != IntPtr.Zero && started) { Tell(0, IntPtr.Zero); Tell(0x10000001, IntPtr.Zero); }
            if (t != IntPtr.Zero) Tell(2, IntPtr.Zero); started = false;
            Free(ref events); Free(ref t); if (act != IntPtr.Zero) ((delegate* unmanaged[Stdcall]<IntPtr, int>)Fn(act, 34))(act); Free(ref act);
        }
    }

    /// <summary>What the PC plays, and your microphone if you want, mixed on one time line and compressed.</summary>
    public sealed unsafe class ClipSound : IDisposable
    {
        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class Enumerator { }
        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IDevices { [PreserveSig] int List(int flow, int mask, out IntPtr l); [PreserveSig] int Default(int flow, int role, out IDevice d); }
        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IDevice { [PreserveSig] int Activate(ref Guid id, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o); [PreserveSig] int Props(int a, out IntPtr p); [PreserveSig] int Id([MarshalAs(UnmanagedType.LPWStr)] out string id); }
        [ComImport, Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IClient
        {
            [PreserveSig] int Initialize(int mode, uint flags, long length, long period, byte* format, IntPtr session); [PreserveSig] int BufferSize(out uint n); [PreserveSig] int Latency(out long l); [PreserveSig] int Padding(out uint n);
            [PreserveSig] int Supported(int mode, IntPtr f, IntPtr c); [PreserveSig] int MixFormat(out IntPtr f); [PreserveSig] int Period(out long a, out long b); [PreserveSig] int Start(); [PreserveSig] int Stop(); [PreserveSig] int Reset(); [PreserveSig] int Event(IntPtr h); [PreserveSig] int Service(ref Guid id, [MarshalAs(UnmanagedType.IUnknown)] out object o);
        }
        [ComImport, Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface ICapture { [PreserveSig] int Get(out IntPtr d, out uint n, out uint flags, out long pos, out long qpc); [PreserveSig] int Release(uint n); [PreserveSig] int Next(out uint n); }

        const int Rate = 48000, Len = Rate * 2; // two seconds to put things in place
        readonly int[] mix = new int[Len * 2]; long done = -1;

        sealed class Source
        {
            public bool Mic; public string Id = ""; IClient c; ICapture cap; long next = -1, retry, look; public string Error = "";
            void Close() { try { c?.Stop(); } catch { } if (cap != null) Marshal.ReleaseComObject(cap); if (c != null) Marshal.ReleaseComObject(c); c = null; cap = null; next = -1; }
            public void Dispose() => Close();
            static IDevice Default(bool mic) { object e = new Enumerator(); try { return ((IDevices)e).Default(mic ? 1 : 0, mic ? 2 : 0, out var d) == 0 ? d : null; } finally { Marshal.ReleaseComObject(e); } }

            void Open()
            {
                var d = Default(Mic); if (d == null) { Error = Mic ? "no microphone" : "no speakers"; return; }
                try
                {
                    d.Id(out Id); var id = typeof(IClient).GUID; int hr = d.Activate(ref id, 23, IntPtr.Zero, out object o); if (hr < 0) { Error = "sound 0x" + hr.ToString("X8"); return; } c = (IClient)o;
                    var f = stackalloc byte[18]; *(ushort*)f = 1; *(ushort*)(f + 2) = 2; *(uint*)(f + 4) = Rate; *(uint*)(f + 8) = Rate * 4; *(ushort*)(f + 12) = 4; *(ushort*)(f + 14) = 16; *(ushort*)(f + 16) = 0;
                    hr = c.Initialize(0, 0x88000000 | (Mic ? 0u : 0x20000), 10000000, 0, f, IntPtr.Zero); // Windows converts whatever the device uses
                    if (hr >= 0) { id = typeof(ICapture).GUID; hr = c.Service(ref id, out o); if (hr >= 0) { cap = (ICapture)o; hr = c.Start(); } }
                    if (hr < 0) { Error = "sound 0x" + hr.ToString("X8"); Close(); } else Error = "";
                }
                finally { Marshal.ReleaseComObject(d); }
            }

            public void Read(ClipSound to)
            {
                long now = ClipEngine.Now;
                if (now - look > 20000000) { look = now; if (c != null) { var d = Default(Mic); string id = ""; d?.Id(out id); if (d != null) Marshal.ReleaseComObject(d); if (id != Id) Close(); } } // another headset
                if (c == null) { if (now < retry) return; retry = now + 10000000; Open(); if (c == null) return; }
                while (true)
                {
                    int hr = cap.Next(out uint n); if (hr < 0) { Close(); return; } if (n == 0) return;
                    hr = cap.Get(out IntPtr p, out n, out uint flags, out _, out long qpc); if (hr < 0) { Close(); return; } if (hr != 0) return;
                    if (to.Muted) next = -1;
                    else
                    {
                        long at = to.At((flags & 4) != 0 || Math.Abs(now - qpc) > 10000000 ? now - n * 10000000L / Rate : qpc); if (next < 0 || Math.Abs(at - next) > Rate / 33) next = at; // more than 30 ms off: silence in between, or another clock
                        if ((flags & 2) == 0) to.Put((short*)p, next, (int)n); next += n;
                    }
                    cap.Release(n);
                }
            }
        }

        readonly List<Source> from = new List<Source>(); readonly Func<long, long> line; readonly Action<byte[], int, long> got; readonly Thread thread; volatile bool stop;
        public volatile bool Muted; public string Error => writerError.Length > 0 ? writerError : from.FirstOrDefault(s => s.Error.Length > 0)?.Error ?? ""; string writerError = "";

        public ClipSound(bool pc, bool mic, Func<long, long> line, Action<byte[], int, long> got)
        {
            this.line = line; this.got = got; if (pc) from.Add(new Source()); if (mic) from.Add(new Source { Mic = true });
            thread = new Thread(Run) { IsBackground = true, Name = "Batware clip sound", Priority = ThreadPriority.AboveNormal }; thread.Start();
        }
        long At(long t) => line(t) * Rate / 10000000;
        void Put(short* p, long at, int n) { for (int i = 0; i < n; i++, at++) if (at >= done && at < done + Len) { int k = (int)(at % Len) * 2; mix[k] += p[i * 2]; mix[k + 1] += p[i * 2 + 1]; } }

        void Run()
        {
            MediaWriter w = null;
            try
            {
                w = MediaWriter.Sound((d, n, t, dur) => got(d, n, t));
                while (!stop)
                {
                    long head = At(ClipEngine.Now); if (done < 0) done = Math.Max(0, head);
                    foreach (var s in from) s.Read(this);
                    // everything up to 80 ms ago is complete
                    if (!Muted) for (head = At(ClipEngine.Now) - Rate * 8 / 100; done + 1024 <= head; done += 1024)
                    {
                        IntPtr b = MediaWriter.Memory(4096, out byte* p); var o = (short*)p;
                        for (int i = 0; i < 1024; i++) { int k = (int)((done + i) % Len) * 2; o[i * 2] = Clip(mix[k]); o[i * 2 + 1] = Clip(mix[k + 1]); mix[k] = mix[k + 1] = 0; }
                        MediaWriter.Filled(b, 4096); try { w.Write(b, done * 10000000 / Rate, 1024 * 10000000L / Rate); } finally { Marshal.Release(b); }
                    }
                    Thread.Sleep(10);
                }
            }
            catch (Exception ex) { writerError = ex.Message; Program.Log(ex, quiet: true); }
            finally { foreach (var s in from) try { s.Dispose(); } catch { } w?.Dispose(); }
        }
        static short Clip(int v) => (short)Math.Max(-32768, Math.Min(32767, v));
        public void Dispose() { stop = true; thread.Join(2000); }
    }
}
