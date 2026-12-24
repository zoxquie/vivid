using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace Vivid
{
    public sealed class MontageChoice
    {
        /// <summary>0 wide (16:9), 1 tall for phones (9:16), 2 square.</summary>
        public int Shape { get; set; }
        /// <summary>Tall and square: the whole picture over a blurred copy of itself, instead of cutting off the sides.</summary>
        public bool Whole { get; set; }
        /// <summary>0 cut, 1 blend, 2 through black, 3 flash.</summary>
        public int Join { get; set; } = 1;
        public int GameLevel { get; set; } = 100;
        public int MusicLevel { get; set; } = 60;
        public string Music { get; set; } = "";
        public bool Fast { get; set; } = true;
        public void Sanitize() { Shape = Math.Max(0, Math.Min(2, Shape)); Join = Math.Max(0, Math.Min(3, Join)); GameLevel = Math.Max(0, Math.Min(200, GameLevel)); MusicLevel = Math.Max(0, Math.Min(200, MusicLevel)); Music = Music ?? ""; }
    }

    /// <summary>One clip in a montage: which part, and once it's planned, where it comes.</summary>
    public sealed class MontagePart { public string Path; public double From, Until; public double At, Length, In, Out; }

    /// <summary>Several clips after each other in one video, with joins between them and music under it.</summary>
    public sealed class Montage
    {
        public const double JoinTime = .5; public const int Rate = 48000, Block = 1024;
        public readonly List<MontagePart> Parts; public readonly MontageChoice C; public int W, H, Fps; public double Seconds { get; private set; }

        public Montage(IEnumerable<MontagePart> parts, MontageChoice c, int fps = 60, int tall = 1080)
        {
            Parts = parts.ToList(); C = c; Fps = c.Fast ? Math.Min(60, fps) : 30; int s = Math.Max(360, Math.Min(1080, tall)) & ~1; if (c.Shape == 1) { W = s; H = s * 16 / 9 & ~1; } else if (c.Shape == 2) W = H = s; else { H = s; W = s * 16 / 9 & ~1; } Plan();
        }
        void Plan()
        {
            double at = 0; for (int i = 0; i < Parts.Count; i++)
            {
                var p = Parts[i]; p.Length = Math.Max(.2, p.Until - p.From); double join(int a) => a < 0 || a + 1 >= Parts.Count || C.Join == 0 ? 0 : Math.Min(JoinTime, Math.Min(Parts[a].Until - Parts[a].From, Parts[a + 1].Until - Parts[a + 1].From) / 3); p.In = join(i - 1); p.Out = join(i);
                p.At = at - (C.Join == 1 ? p.In : 0); at = p.At + p.Length;
            }
            Seconds = at;
        }

        public long Bytes => (long)((ClipJob.Rate(W, H, Fps, 1) + 160000) / 8.0 * Seconds);

        // ---------------- the picture ----------------

        sealed class Reader : IDisposable
        {
            readonly VideoFile f; readonly long step; long last = -1; bool ended; public readonly byte[] Pic; readonly Montage m;
            public Reader(Montage m, MontagePart p) { this.m = m; var mv = Movie.Open(p.Path); step = mv.Step; f = new VideoFile(p.Path, mv.W, mv.H); f.Seek(mv.KeyBefore(p.From)); Pic = new byte[m.W * m.H * 3 / 2]; for (int i = m.W * m.H; i < Pic.Length; i++) Pic[i] = 128; for (int i = 0; i < m.W * m.H; i++) Pic[i] = 16; }
            /// <summary>The picture closest to this moment of the clip.</summary>
            public void Go(double t) { long want = (long)(t * 1e7) - step / 2; bool any = false; while (!ended && (last < 0 || last < want)) { if (!f.Next(out long at)) { ended = true; break; } last = at; any = true; } if (any) f.Into(Pic, m.W, m.H, m.C.Whole && m.C.Shape != 0); }
            public void Dispose() => f.Dispose();
        }

        static void Blend(byte[] a, byte[] b, double k, byte[] to) { int q = (int)Math.Round(k * 256), r = 256 - q; for (int i = 0; i < to.Length; i++) to[i] = (byte)(a[i] * r + b[i] * q + 128 >> 8); }
        /// <summary>Towards black or white. k 0 leaves it alone.</summary>
        static void Fade(byte[] a, int luma, double k, bool white, byte[] to) { int q = (int)Math.Round(k * 256), r = 256 - q, y = white ? 235 : 16; for (int i = 0; i < luma; i++) to[i] = (byte)(a[i] * r + y * q + 128 >> 8); for (int i = luma; i < to.Length; i++) to[i] = (byte)(a[i] * r + 128 * q + 128 >> 8); }
        static double Ease(double x) { x = Math.Max(0, Math.Min(1, x)); return x * x * (3 - 2 * x); }

        /// <summary>
        /// Goes through the whole montage in order: "video" gets every picture (brightness, then color), "sound" gets
        /// blocks of 1024 samples, never later than the picture. Return false from "tell" to stop.
        /// </summary>
        public void Run(Action<byte[], long> video, Action<short[], long> sound, Func<double, bool> tell)
        {
            var open = new Dictionary<MontagePart, Reader>(); var mix = new Mix(this); var made = new byte[W * H * 3 / 2]; long frames = Math.Max(1, (long)Math.Round(Seconds * Fps)), blocks = 0;
            try
            {
                for (long n = 0; n < frames; n++)
                {
                    double t = n / (double)Fps; var now = Parts.Where(p => t >= p.At - 1e-9 && t < p.At + p.Length - 1e-9).ToList(); if (now.Count == 0) now.Add(Parts[Parts.Count - 1]); foreach (var gone in open.Keys.Where(p => !now.Contains(p)).ToList()) { open[gone].Dispose(); open.Remove(gone); }
                    foreach (var p in now) { if (!open.TryGetValue(p, out var r)) open[p] = r = new Reader(this, p); r.Go(p.From + Math.Max(0, t - p.At)); }
                    var a = now[0]; byte[] pic = open[a].Pic; double into = t - a.At, left = a.At + a.Length - t;
                    if (now.Count > 1) { var b = now[1]; Blend(pic, open[b].Pic, Ease((t - b.At) / Math.Max(.01, b.In)), made); pic = made; }
                    else if (C.Join >= 2) { double k = 0; if (a.Out > 0 && left < a.Out / 2) k = 1 - left / (a.Out / 2); if (a.In > 0 && into < a.In / 2) k = Math.Max(k, 1 - into / (a.In / 2)); if (k > 0) { Fade(pic, W * H, C.Join == 3 ? k * k * .92 : Ease(k), C.Join == 3, made); pic = made; } }
                    video(pic, n); while (sound != null && blocks * Block < (n + 1) * Rate / Fps) { sound(mix.Next(), blocks); blocks++; }
                    if ((n & 7) == 0 && !tell(n / (double)frames)) throw new OperationCanceledException();
                }
            }
            finally { foreach (var r in open.Values) r.Dispose(); mix.Dispose(); }
        }

        // ---------------- the sound ----------------

        sealed class Mix : IDisposable
        {
            readonly Montage m; readonly Dictionary<MontagePart, SoundFile> open = new Dictionary<MontagePart, SoundFile>(); SoundFile music; long at; readonly double[] sum = new double[Block * 2]; readonly short[] got = new short[Block * 2]; readonly double game, song;
            public Mix(Montage m) { this.m = m; game = m.C.GameLevel / 100.0; song = m.C.MusicLevel / 100.0; if (m.C.Music.Length > 0 && song > 0) music = SoundFile.Try(m.C.Music, 0); }
            public short[] Next()
            {
                Array.Clear(sum, 0, sum.Length); double t0 = at / (double)Rate;
                foreach (var p in m.Parts)
                {
                    double a = p.At, z = p.At + p.Length; if (t0 + Block / (double)Rate <= a || t0 >= z) { if (t0 >= z && open.TryGetValue(p, out var old)) { old?.Dispose(); open[p] = null; } continue; } if (game <= 0) continue;
                    int skip = (int)Math.Max(0, Math.Round((a - t0) * Rate)); if (!open.TryGetValue(p, out var f)) open[p] = f = SoundFile.Try(p.Path, p.From); if (f == null) continue; int n = f.Read(got, Block - skip); double fi = Math.Max(.012, m.C.Join == 0 ? .012 : p.In * (m.C.Join == 1 ? 1 : .5)), fo = Math.Max(.012, m.C.Join == 0 ? .012 : p.Out * (m.C.Join == 1 ? 1 : .5));
                    for (int i = 0; i < n; i++) { double t = t0 + (skip + i) / (double)Rate, g = game * Math.Max(0, Math.Min(1, Math.Min((t - a) / fi, (z - t) / fo))); sum[(skip + i) * 2] += got[i * 2] * g; sum[(skip + i) * 2 + 1] += got[i * 2 + 1] * g; }
                }
                if (music != null)
                {
                    int n = music.Read(got, Block); if (n < Block) { music.Dispose(); music = SoundFile.Try(m.C.Music, 0); if (music != null) { var rest = new short[(Block - n) * 2]; int k = music.Read(rest, Block - n); Array.Copy(rest, 0, got, n * 2, k * 2); n += k; } } // shorter than the video: from the start again, without a gap
                    for (int i = 0; i < n; i++) { double t = t0 + i / (double)Rate, g = song * Math.Min(1, Math.Min(t / .4, Math.Max(0, m.Seconds - t) / 1.6)); sum[i * 2] += got[i * 2] * g; sum[i * 2 + 1] += got[i * 2 + 1] * g; }
                }
                var r = new short[Block * 2]; for (int i = 0; i < r.Length; i++) { double v = sum[i], q = Math.Abs(v); if (q > 26000) v = Math.Sign(v) * (26000 + 6767 * Math.Tanh((q - 26000) / 6767)); r[i] = (short)v; } at += Block; return r; // loud spots are rounded off instead of cracking
            }
            public void Dispose() { music?.Dispose(); foreach (var f in open.Values) f?.Dispose(); }
        }

        // ---------------- into a file ----------------

        /// <summary>Makes the video. Slow: its own thread only.</summary>
        public void Save(string to, Func<double, bool> tell)
        {
            if (MediaWriter.Pretend == null) MediaWriter.Startup(); Mp4.Live file = null; MediaWriter v = null, s = null; long step = 10000000L / Fps; var early = new List<(byte[] d, long t)>(); bool done = false;
            try
            {
                v = MediaWriter.Video(W, H, Fps, ClipJob.Rate(W, H, Fps, 1), false, IntPtr.Zero, (d, n, t, dur) =>
                {
                    bool key = Mp4.HasKey(d, 0, n); if (file == null) { if (!key) return; file = new Mp4.Live(to, W, H, new[] { "Everything" }, v?.Header); } file.Video(d, n, t, key); foreach (var e in early) file.Sound(0, e.d, e.d.Length, e.t); early.Clear();
                });
                s = MediaWriter.Sound((d, n, t, dur) => { if (file != null) file.Sound(0, d, n, t); else { var c = new byte[n]; Buffer.BlockCopy(d, 0, c, 0, n); early.Add((c, t)); } }); var bytes = new byte[Block * 4];
                Run((pic, n) => { v.Write(pic, n * step, step, true); if (file != null && file.Error.Length > 0) throw new IOException(file.Error); }, (pcm, n) => { Buffer.BlockCopy(pcm, 0, bytes, 0, bytes.Length); s.Write(bytes, n * Block * 10000000L / Rate, Block * 10000000L / Rate, true); }, tell);
                v.Finish(); s.Finish(); if (file == null || !file.Finish()) throw new InvalidDataException("Windows couldn't compress it"); done = true;
            }
            finally { v?.Dispose(); s?.Dispose(); file?.Dispose(); if (!done) try { File.Delete(to); } catch { } }
        }
    }

    /// <summary>Reads any sound Windows can play, piece by piece, as 48 kHz stereo.</summary>
    public sealed unsafe class SoundFile : IDisposable
    {
        [DllImport("mfplat.dll")] static extern int MFCreateMediaType(out IntPtr t); [DllImport("mfreadwrite.dll", CharSet = CharSet.Unicode)] static extern int MFCreateSourceReaderFromURL(string url, IntPtr attributes, out IntPtr reader);
        static IntPtr Fn(IntPtr o, int i) => ((IntPtr*)*(IntPtr*)o)[i]; static void Check(int hr, string what) { if (hr < 0) throw new COMException(what + " 0x" + hr.ToString("X8"), hr); }
        static readonly Guid Major = new Guid("48eba18e-f8c9-4687-bf11-0a74c9f96a8f"), Sub = new Guid("f7e34c9a-42e8-4714-b74b-cb29d72c35e5"), IsSound = new Guid("73647561-0000-0010-8000-00AA00389B71"), Pcm = new Guid("00000001-0000-0010-8000-00AA00389B71"), Channels = new Guid("37e48bf5-645e-4c5b-89de-ada9e29b696a"), RateOf = new Guid("5faeeae7-0290-4c31-9e8a-c534f68d9dba"), Bits = new Guid("f2deb57f-40fa-4764-aa33-ed4f2d1ff669");
        const uint First = 0xFFFFFFFD, All = 0xFFFFFFFE; IntPtr r; int channels = 2, rate = Montage.Rate; bool ended; double skip; /// <summary>Tests: makes the sound itself, from the file's name and the sample's number.</summary>
        internal static Func<string, long, double> Pretend; internal static double FakeSeconds = 30; long fake; readonly string path;
        // samples waiting to be used, already in stereo but still at the file's own rate
        float[] wait = new float[1 << 14]; int from, have; double pos;

        public static SoundFile Try(string path, double at) { try { return new SoundFile(path, at); } catch (Exception ex) { Program.Log(ex, quiet: true); return null; } } // a clip without sound is just quiet
        public SoundFile(string path, double at)
        {
            this.path = path; if (Pretend != null) { fake = (long)(at * rate); return; } MediaWriter.Startup(); Check(MFCreateSourceReaderFromURL(path, IntPtr.Zero, out r), "open");
            try
            {
                ((delegate* unmanaged[Stdcall]<IntPtr, uint, int, int>)Fn(r, 4))(r, All, 0); Check(((delegate* unmanaged[Stdcall]<IntPtr, uint, int, int>)Fn(r, 4))(r, First, 1), "sound"); Check(MFCreateMediaType(out IntPtr t), "type");
                try { Id(t, Major, IsSound); Id(t, Sub, Pcm); Number(t, Bits, 16); Check(((delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr, IntPtr, int>)Fn(r, 7))(r, First, IntPtr.Zero, t), "decode"); } finally { Marshal.Release(t); }
                IntPtr now = IntPtr.Zero; Check(((delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr*, int>)Fn(r, 6))(r, First, &now), "format"); channels = Get(now, Channels); rate = Get(now, RateOf); int bits = Get(now, Bits); Marshal.Release(now); if (channels < 1 || channels > 16 || rate < 4000 || bits != 16) throw new InvalidDataException("this kind of sound can't be read");
                if (at > 0) { var none = Guid.Empty; var v = stackalloc long[3]; v[0] = 20; v[1] = (long)(at * 1e7); v[2] = 0; if (((delegate* unmanaged[Stdcall]<IntPtr, Guid*, long*, int>)Fn(r, 8))(r, &none, v) >= 0) skip = at; }
            }
            catch { Dispose(); throw; }
        }
        static void Id(IntPtr a, Guid k, Guid v) => ((delegate* unmanaged[Stdcall]<IntPtr, Guid*, Guid*, int>)Fn(a, 24))(a, &k, &v); static void Number(IntPtr a, Guid k, uint v) => ((delegate* unmanaged[Stdcall]<IntPtr, Guid*, uint, int>)Fn(a, 21))(a, &k, v);
        static int Get(IntPtr a, Guid k) { uint v = 0; return ((delegate* unmanaged[Stdcall]<IntPtr, Guid*, uint*, int>)Fn(a, 7))(a, &k, &v) < 0 ? 0 : (int)v; }

        void Room(int more) { if (from > 0) { Array.Copy(wait, from * 2, wait, 0, have * 2); from = 0; } if ((have + more) * 2 > wait.Length) Array.Resize(ref wait, (have + more) * 3); }
        bool More()
        {
            if (ended) return false; if (Pretend != null) { if (fake >= FakeSeconds * rate) { ended = true; return false; } Room(512); for (int i = 0; i < 512; i++, fake++) wait[(from + have) * 2] = wait[(from + have++) * 2 + 1] = (float)Pretend(path, fake); return true; }
            for (int tries = 0; tries < 200; tries++)
            {
                uint i, flags; long at; IntPtr s = IntPtr.Zero; if (((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, uint*, uint*, long*, IntPtr*, int>)Fn(r, 9))(r, First, 0, &i, &flags, &at, &s) < 0) { ended = true; return false; } if (s == IntPtr.Zero) { if ((flags & 3) != 0) { ended = true; return false; } continue; }
                IntPtr b = IntPtr.Zero; try
                {
                    Check(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, int>)Fn(s, 41))(s, &b), "sound"); byte* p; uint max, n; Check(((delegate* unmanaged[Stdcall]<IntPtr, byte**, uint*, uint*, int>)Fn(b, 3))(b, &p, &max, &n), "sound"); int count = (int)n / 2 / channels, start = 0; var x = (short*)p;
                    if (skip > 0) { double off = skip - at / 1e7; start = Math.Max(0, Math.Min(count, (int)Math.Round(off * rate))); if (start < count) skip = 0; } // decoders begin a little before the place that was asked for
                    Room(count - start); for (int k = start; k < count; k++) { short* f = x + k * channels; float l = f[0], q = channels > 1 ? f[1] : l; if (channels >= 6) { l = (l + f[2] * .7f + f[4] * .5f) * .6f; q = (q + f[2] * .7f + f[5] * .5f) * .6f; } wait[(from + have) * 2] = l; wait[(from + have) * 2 + 1] = q; have++; }
                    ((delegate* unmanaged[Stdcall]<IntPtr, int>)Fn(b, 4))(b);
                }
                finally { if (b != IntPtr.Zero) Marshal.Release(b); Marshal.Release(s); }
                if (have > 0) return true;
            }
            return false;
        }

        /// <summary>The next samples, left and right in turn. Fewer than asked for only at the end.</summary>
        public int Read(short[] to, int n)
        {
            int done = 0; double step = rate / (double)Montage.Rate; bool same = rate == Montage.Rate;
            while (done < n)
            {
                int k = (int)pos; if (k + (same ? 0 : 3) >= have) { if (More()) continue; if (k + 1 >= have) break; }
                for (int c = 0; c < 2; c++) { float v; if (same) v = wait[(from + k) * 2 + c]; else { float A(int i) => wait[(from + Math.Max(0, Math.Min(have - 1, i))) * 2 + c]; float f = (float)(pos - k), a = A(k - 1), b = A(k), d = A(k + 1), e = A(k + 2); v = b + .5f * f * (d - a + f * (2 * a - 5 * b + 4 * d - e + f * (3 * (b - d) + e - a))); } to[done * 2 + c] = (short)Math.Max(-32768, Math.Min(32767, v)); }
                done++; pos += step; if (pos > 4096) { int whole = (int)pos - 2; from += whole; have -= whole; pos -= whole; }
            }
            return done;
        }
        public void Dispose() { if (r != IntPtr.Zero) Marshal.Release(r); r = IntPtr.Zero; ended = true; }
    }
}
