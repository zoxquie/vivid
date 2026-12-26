using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace Vivid
{
    /// <summary>The index of one of our own clips: where every compressed picture and bit of sound is in the file.</summary>
    public sealed class Movie
    {
        public string Path; public int W, H;
        /// <summary>Offsets are places in the file. Times start at 0, in 100 ns steps.</summary>
        public List<Packet> Video = new List<Packet>();
        /// <summary>Its sound tracks by name; the first is the one players use.</summary>
        public List<Mp4.SoundTrack> Sounds = new List<Mp4.SoundTrack>(); public List<Packet> Sound => Sounds.Count > 0 ? Sounds[0].Packets : new List<Packet>();
        /// <summary>The stream's description, as the units in front of the first picture.</summary>
        public byte[] Header = new byte[0];
        public double Seconds => Video.Count == 0 ? 0 : (Video.Max(p => p.Time) + Step) / 1e7;
        public long Step => Video.Count < 2 ? 166667 : (Video.Max(p => p.Time) - Video[0].Time) / (Video.Count - 1);
        public int Fps => Math.Max(1, (int)Math.Round(1e7 / Step));

        static int I(byte[] d, int at) => d[at] << 24 | d[at + 1] << 16 | d[at + 2] << 8 | d[at + 3];
        static long U(byte[] d, int at) => (uint)I(d, at);
        /// <summary>The boxes inside a stretch: type, start of the contents, end.</summary>
        static IEnumerable<(string type, int from, int to)> Boxes(byte[] d, int from, int to)
        {
            while (from + 8 <= to) { long n = U(d, from); string t = Encoding.ASCII.GetString(d, from + 4, 4); int head = 8; if (n == 1) { n = U(d, from + 8) << 32 | U(d, from + 12); head = 16; } else if (n == 0) n = to - from; if (n < head || from + n > to) yield break; yield return (t, from + head, (int)(from + n)); from += (int)n; }
        }
        static (int from, int to) Find(byte[] d, (int from, int to) at, params string[] path) { foreach (var p in path) { bool ok = false; foreach (var b in Boxes(d, at.from, at.to)) if (b.type == p) { at = (b.from, b.to); ok = true; break; } if (!ok) return (0, 0); } return at; }

        public static Movie Open(string path)
        {
            byte[] d = null; long size;
            using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                size = f.Length; var h = new byte[16]; long at = 0;
                while (at + 8 <= size) { f.Position = at; if (f.Read(h, 0, 16) < 8) break; long n = U(h, 0); if (n == 1) n = U(h, 8) << 32 | U(h, 12); else if (n == 0) n = size - at; if (n < 8) break; if (Encoding.ASCII.GetString(h, 4, 4) == "moov") { if (n > 64 << 20) break; d = new byte[n - 8]; f.Position = at + 8; int got = 0, k; while (got < d.Length && (k = f.Read(d, got, d.Length - got)) > 0) got += k; break; } at += n; }
            }
            if (d == null) throw new InvalidDataException("this isn't a complete MP4"); var m = new Movie { Path = path };
            foreach (var t in Boxes(d, 0, d.Length).Where(b => b.type == "trak"))
            {
                var all = (t.from, t.to); var hd = Find(d, all, "mdia", "mdhd"); var kind = Find(d, all, "mdia", "hdlr"); var st = Find(d, all, "mdia", "minf", "stbl"); if (hd.to == 0 || kind.to == 0 || st.to == 0) continue;
                int scale = I(d, hd.from + (d[hd.from] == 1 ? 20 : 12)); string k = Encoding.ASCII.GetString(d, kind.from + 8, 4); var sd = Find(d, st, "stsd"); if (sd.to == 0 || scale <= 0) continue; long lead = 0;
                var el = Find(d, all, "edts", "elst"); if (el.to > 0 && I(d, el.from + 4) > 1 && I(d, el.from + 12) == -1) lead = U(d, el.from + 8) * 10000;
                if (k == "vide")
                {
                    var a = Find(d, (sd.from + 8, sd.to), "avc1"); if (a.to == 0) throw new InvalidDataException("only H.264 video can be cut"); m.W = d[a.from + 24] << 8 | d[a.from + 25]; m.H = d[a.from + 26] << 8 | d[a.from + 27]; var c = Find(d, (a.from + 78, a.to), "avcC"); if (c.to == 0 || (d[c.from + 4] & 3) != 3) throw new InvalidDataException("the video has no description");
                    var head = new List<byte>(); int p = c.from + 5; for (int round = 0; round < 2; round++) { int n = d[p++] & (round == 0 ? 31 : 255); for (int i = 0; i < n; i++) { int len = d[p] << 8 | d[p + 1]; head.AddRange(new byte[] { 0, 0, 0, 1 }); head.AddRange(new ArraySegment<byte>(d, p + 2, len)); p += 2 + len; } } m.Header = head.ToArray();
                    m.Video = Table(d, st, scale, 0, size);
                }
                else if (k == "soun")
                {
                    var a = Find(d, (sd.from + 8, sd.to), "mp4a"); if (a.to == 0 || (d[a.from + 16] << 8 | d[a.from + 17]) != 2 || (d[a.from + 24] << 8 | d[a.from + 25]) != 48000) throw new InvalidDataException("the sound isn't one of ours"); string n = Encoding.UTF8.GetString(d, kind.from + 24, Math.Max(0, kind.to - kind.from - 24)).TrimEnd('\0'); m.Sounds.Add(new Mp4.SoundTrack { Name = n, Packets = Table(d, st, scale, lead, size) });
                }
            }
            if (m.Video.Count == 0) throw new InvalidDataException("there's no video in it"); return m;
        }

        static List<Packet> Table(byte[] d, (int from, int to) st, int scale, long lead, long size)
        {
            var sz = Find(d, st, "stsz"); var sc = Find(d, st, "stsc"); var ts = Find(d, st, "stts"); var ct = Find(d, st, "ctts"); var ss = Find(d, st, "stss"); var co = Find(d, st, "stco"); bool wide = co.to == 0; if (wide) co = Find(d, st, "co64");
            if (sz.to == 0 || sc.to == 0 || ts.to == 0 || co.to == 0) throw new InvalidDataException("the index is incomplete"); int one = I(d, sz.from + 4), n = I(d, sz.from + 8), chunks = I(d, co.from + 4), runs = I(d, sc.from + 4); if (n < 0 || n > 4000000) throw new InvalidDataException("the index is broken"); var l = new List<Packet>(n);
            var keys = ss.to == 0 ? null : new HashSet<int>(Enumerable.Range(0, I(d, ss.from + 4)).Select(i => I(d, ss.from + 8 + i * 4) - 1)); int at = 0, tr = 0, tl = I(d, ts.from + 8), cr = 0, cl = ct.to > 0 ? I(d, ct.from + 8) : 0; long time = 0;
            for (int c = 0, r = 0; c < chunks && at < n; c++)
            {
                while (r + 1 < runs && I(d, sc.from + 8 + (r + 1) * 12) <= c + 1) r++; int per = I(d, sc.from + 12 + r * 12); long pos = wide ? U(d, co.from + 8 + c * 8) << 32 | U(d, co.from + 12 + c * 8) : U(d, co.from + 8 + c * 4);
                for (int i = 0; i < per && at < n; i++, at++)
                {
                    int len = one > 0 ? one : I(d, sz.from + 12 + at * 4); if (len < 0 || pos + len > size ) throw new InvalidDataException("the index is broken"); long shown = time + (ct.to > 0 ? I(d, ct.from + 12 + cr * 8) : 0);
                    l.Add(new Packet { Offset = pos, Length = len, Key = keys == null || keys.Contains(at), Time = lead + (long)Math.Round(shown * 1e7 / scale) }); pos += len; time += U(d, ts.from + 12 + tr * 8);
                    if (--tl <= 0 && tr + 1 < I(d, ts.from + 4)) tl = I(d, ts.from + 8 + ++tr * 8); if (ct.to > 0 && --cl <= 0 && cr + 1 < I(d, ct.from + 4)) cl = I(d, ct.from + 8 + ++cr * 8);
                }
            }
            return l;
        }

        /// <summary>The last key picture at or before a moment: a clip can only begin at one.</summary>
        public long KeyBefore(double seconds) { long t = (long)(seconds * 1e7) + Step / 2, k = Video[0].Time; foreach (var p in Video) if (p.Key && p.Time <= t) k = p.Time; return k; }

        /// <summary>Reads packets out of the file, with their places in the block that comes back.</summary>
        byte[] Load(List<Packet> l, bool units)
        {
            var o = new MemoryStream(l.Sum(p => p.Length + 16)); var b = new byte[0];
            using (var f = new FileStream(Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 20))
                for (int i = 0; i < l.Count; i++)
                {
                    var p = l[i]; if (b.Length < p.Length) b = new byte[p.Length * 2]; f.Position = p.Offset; int got = 0, k; while (got < p.Length && (k = f.Read(b, got, p.Length - got)) > 0) got += k; int start = (int)o.Length;
                    if (!units) o.Write(b, 0, got); else for (int a = 0; a + 4 <= got;) { int n = I(b, a); if (n <= 0 || a + 4 + n > got) break; o.Write(new byte[] { 0, 0, 0, 1 }, 0, 4); o.Write(b, a + 4, n); a += 4 + n; }
                    p.Offset = start; p.Length = (int)o.Length - start; l[i] = p;
                }
            return o.ToArray();
        }

        /// <summary>For "sound": every track there is, or none. Otherwise the number of the only one to keep.</summary>
        public const int AllSound = -1, NoSound = -2;
        List<Mp4.SoundTrack> Pick(int sound, int slow) => slow > 1 || sound == NoSound ? new List<Mp4.SoundTrack>() : sound >= 0 && sound < Sounds.Count ? new List<Mp4.SoundTrack> { Sounds[sound] } : Sounds;
        List<Mp4.SoundTrack> Part(List<Mp4.SoundTrack> l, long a, long b, long move) => l.Select(t => { var p = t.Packets.Where(x => x.Time >= a && x.Time < b).ToList(); var d = Load(p, false); if (move != 0) for (int i = 0; i < p.Count; i++) { var x = p[i]; x.Time -= move; p[i] = x; } return new Mp4.SoundTrack { Name = t.Name, Data = d, Packets = p }; }).ToList();

        /// <summary>Bytes a cut takes when nothing is compressed again.</summary>
        public long SizeOf(double from, double to, int slow = 1, int sound = AllSound) { long a = KeyBefore(from), b = (long)(to * 1e7); return Video.Where(p => p.Time >= a && p.Time < b).Sum(p => (long)p.Length) + Pick(sound, slow).Sum(t => t.Packets.Where(p => p.Time >= a && p.Time < b).Sum(p => (long)p.Length)) + 20000; }

        /// <summary>Copies a part into a new file, exactly as good as it was. "slow" stretches the time: 240 frames a second at 4 play as smooth slow motion. Returns its length.</summary>
        public double Cut(string to, double from, double until, int slow = 1, int sound = AllSound)
        {
            long a = KeyBefore(from), b = (long)(until * 1e7); var v = Video.Where(p => p.Time >= a && p.Time < b).ToList(); if (v.Count == 0) throw new InvalidDataException("there's nothing in that part"); if (v.Sum(p => (long)p.Length) > 1800L << 20) throw new InvalidDataException("that part is too long to cut in one go"); var vd = Load(v, true); var s = Part(Pick(sound, slow), a, b, 0);
            if (slow > 1) for (int i = 0; i < v.Count; i++) { var p = v[i]; p.Time = a + (p.Time - a) * slow; v[i] = p; }
            Mp4.Write(to, W, H, vd, v, s, Header); return (v.Max(p => p.Time) - v[0].Time + Step * slow) / 1e7;
        }

        // ---------------- smaller ----------------

        /// <summary>The picture size, frames and data rate that still look good at this many bytes.</summary>
        public static (int w, int h, int fps, int rate) Plan(int w, int h, int fps, double seconds, long bytes)
        {
            double bits = bytes * 8.0 * .93 / Math.Max(1, seconds) - 162000; // what's left after the sound and the index
            foreach (var (tall, f, need) in new[] { (1440, 120, 20e6), (1080, 120, 11e6), (1440, 60, 11e6), (1080, 60, 6.0e6), (720, 60, 3.0e6), (1080, 30, 3.6e6), (720, 30, 1.7e6), (540, 30, 1.0e6), (432, 30, .5e6) })
            {
                if (f > fps + 5 || tall > h + 8 && h >= 432) continue; if (bits < need) continue; int hh = Math.Min(tall, h), ww = (int)Math.Round(w * (double)hh / h / 2) * 2;
                return (ww, hh & ~1, Math.Min(f, fps), (int)Math.Min(bits, ClipJob.Rate(ww, hh, Math.Min(f, fps), 1.2)));
            }
            int th = Math.Min(360, h) & ~1; return ((int)Math.Round(w * (double)th / h / 2) * 2, th, Math.Min(30, fps), (int)Math.Max(150000, bits));
        }

        /// <summary>Compresses a part again so it fits in this many bytes. "tell" gets 0–1; return false from it to stop.</summary>
        public double Shrink(string to, double from, double until, long bytes, Func<double, bool> tell, int slow = 1, int sound = AllSound)
        {
            if (SizeOf(from, until, slow, sound) <= bytes) return Cut(to, from, until, slow, sound); long a = KeyBefore(from), b = (long)(until * 1e7); double len = Math.Max(.1, (b - a) / 1e7 * slow), squeeze = 1; int real = Math.Max(1, Fps / slow);
            for (int round = 0; ; round++)
            {
                var (w, h, fps, rate) = Plan(W, H, real, len, (long)(bytes * squeeze)); var v = new List<Packet>(); var data = new MemoryStream(); byte[] header = null; long step = 10000000L / fps, last = -1; bool go = true;
                MediaWriter.Startup();
                using (var file = new VideoFile(Path, W, H)) using (var o = MediaWriter.Video(w, h, fps, rate, false, IntPtr.Zero, (d, n, t, dur) => { v.Add(new Packet { Time = t, Offset = (int)data.Length, Length = n, Key = Mp4.HasKey(d, 0, n) }); data.Write(d, 0, n); }))
                {
                    file.Seek(a);
                    while (go && file.Next(out long at))
                    {
                        if (at < a - 1000) continue; if (at >= b) break; long slot = ((at - a) * slow + step / 2) / step; if (slot <= last) continue; last = slot; o.Write(file.Scaled(w, h), slot * step, step, true); if ((slot & 7) == 0) go = tell(Math.Min(.99, (at - a) / (double)(b - a)));
                    }
                    if (go) o.Finish(); header = o.Header;
                }
                if (!go) throw new OperationCanceledException(); if (v.Count == 0 || !v[0].Key) throw new InvalidDataException("Windows couldn't compress it");
                var one = Pick(sound, slow); if (sound == AllSound) one = one.Take(1).ToList(); // small files are for posting, and only the first track plays there
                Mp4.Write(to, w, h, data.ToArray(), v, Part(one, a, b, a), header); long size = new FileInfo(to).Length; if (size <= bytes || round == 2) return (v.Max(p => p.Time) + step) / 1e7;
                squeeze *= bytes / (double)size * .95; // it took more than asked for: once more with less
            }
        }
    }

    /// <summary>Reads a video picture by picture with Windows' own decoder, straight from its brightness and color planes.</summary>
    public sealed unsafe class VideoFile : IDisposable
    {
        [DllImport("mfplat.dll")] static extern int MFCreateMediaType(out IntPtr t);
        [DllImport("mfreadwrite.dll", CharSet = CharSet.Unicode)] static extern int MFCreateSourceReaderFromURL(string url, IntPtr attributes, out IntPtr reader);
        static IntPtr Fn(IntPtr o, int i) => ((IntPtr*)*(IntPtr*)o)[i]; static void Check(int hr, string what) { if (hr < 0) throw new COMException(what + " 0x" + hr.ToString("X8"), hr); }
        static readonly Guid Major = new Guid("48eba18e-f8c9-4687-bf11-0a74c9f96a8f"), Sub = new Guid("f7e34c9a-42e8-4714-b74b-cb29d72c35e5"), IsVideo = new Guid("73646976-0000-0010-8000-00AA00389B71"), Nv12 = new Guid("3231564E-0000-0010-8000-00AA00389B71"), StrideOf = new Guid("644b4e48-1e02-4516-b0eb-c01ca9d49ac6");
        const uint FirstVideo = 0xFFFFFFFC, All = 0xFFFFFFFE; IntPtr r; readonly int w, h; int stride; byte[] now; int rows; /// <summary>Tests: makes the pictures itself.</summary>
        internal static Func<long, byte[]> Pretend; long fake = -1; internal static long FakeEnd, FakeStep = 166667;

        public VideoFile(string path, int w, int h)
        {
            this.w = w; this.h = h; if (Pretend != null) { stride = w; rows = h; return; }
            MediaWriter.Startup(); Check(MFCreateSourceReaderFromURL(path, IntPtr.Zero, out r), "open");
            try
            {
                ((delegate* unmanaged[Stdcall]<IntPtr, uint, int, int>)Fn(r, 4))(r, All, 0); ((delegate* unmanaged[Stdcall]<IntPtr, uint, int, int>)Fn(r, 4))(r, FirstVideo, 1); Check(MFCreateMediaType(out IntPtr t), "type");
                try { Id(t, Major, IsVideo); Id(t, Sub, Nv12); Check(((delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr, IntPtr, int>)Fn(r, 7))(r, FirstVideo, IntPtr.Zero, t), "decode"); } finally { Marshal.Release(t); } ReadStride();
            }
            catch { Dispose(); throw; }
        }
        static void Id(IntPtr a, Guid k, Guid v) => ((delegate* unmanaged[Stdcall]<IntPtr, Guid*, Guid*, int>)Fn(a, 24))(a, &k, &v);
        void ReadStride() { IntPtr t = IntPtr.Zero; stride = 0; if (((delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr*, int>)Fn(r, 6))(r, FirstVideo, &t) < 0) return; var k = StrideOf; uint v = 0; if (((delegate* unmanaged[Stdcall]<IntPtr, Guid*, uint*, int>)Fn(t, 7))(t, &k, &v) >= 0) stride = Math.Abs((int)v); Marshal.Release(t); }

        /// <summary>To the key picture at or before this time.</summary>
        public void Seek(long time) { if (Pretend != null) { fake = time - 1; return; } var none = Guid.Empty; var v = stackalloc long[3]; v[0] = 20; v[1] = time; v[2] = 0; Check(((delegate* unmanaged[Stdcall]<IntPtr, Guid*, long*, int>)Fn(r, 8))(r, &none, v), "seek"); }

        /// <summary>Decodes the next picture. False at the end.</summary>
        public bool Next(out long time)
        {
            time = 0; if (Pretend != null) { long n = (fake + FakeStep) / FakeStep * FakeStep; if (n >= FakeEnd) return false; fake = time = n; now = Pretend(n); return true; }
            for (int tries = 0; tries < 200; tries++)
            {
                uint i, flags; long at; IntPtr s = IntPtr.Zero; Check(((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, uint*, uint*, long*, IntPtr*, int>)Fn(r, 9))(r, FirstVideo, 0, &i, &flags, &at, &s), "read"); if ((flags & 0x20) != 0 || (flags & 0x10) != 0) ReadStride();
                if (s == IntPtr.Zero) { if ((flags & 3) != 0) return false; continue; }
                IntPtr b = IntPtr.Zero;
                try
                {
                    Check(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, int>)Fn(s, 41))(s, &b), "picture"); byte* p; uint max, n; Check(((delegate* unmanaged[Stdcall]<IntPtr, byte**, uint*, uint*, int>)Fn(b, 3))(b, &p, &max, &n), "picture");
                    if (now == null || now.Length != n) now = new byte[n]; Marshal.Copy((IntPtr)p, now, 0, (int)n); ((delegate* unmanaged[Stdcall]<IntPtr, int>)Fn(b, 4))(b); if (stride < w) stride = w; rows = (int)(n * 2L / 3 / stride); if (rows < h) { stride = w; rows = (int)(n * 2L / 3 / w); if (rows < h) throw new InvalidDataException("the pictures have another size"); }
                }
                finally { if (b != IntPtr.Zero) Marshal.Release(b); Marshal.Release(s); }
                time = at; return true;
            }
            return false;
        }

        byte[] small;
        /// <summary>This picture at another size, brightness first and then color, without gaps.</summary>
        public byte[] Scaled(int tw, int th)
        {
            int need = tw * th * 3 / 2; if (small == null || small.Length != need) small = new byte[need];
            fixed (byte* s = now) fixed (byte* d = small) { Plane(s, stride, w, h, 1, d, tw, th); Plane(s + (long)stride * rows, stride, w / 2, h / 2, 2, d + tw * th, tw / 2, th / 2); } return small;
        }
        /// <summary>Every new dot is the average of the ones it covers.</summary>
        static void Plane(byte* s, int stride, int sw, int sh, int n, byte* d, int dw, int dh)
        {
            if (sw == dw && sh == dh) { for (int y = 0; y < dh; y++) Buffer.MemoryCopy(s + (long)y * stride, d + (long)y * dw * n, dw * n, dw * n); return; }
            var xa = stackalloc int[dw + 1]; for (int x = 0; x <= dw; x++) xa[x] = (int)((long)x * sw * 256 / dw); var line = new int[dw * n];
            fixed (int* sum = line)
                for (int y = 0; y < dh; y++)
                {
                    int y0 = (int)((long)y * sh * 256 / dh), y1 = (int)((long)(y + 1) * sh * 256 / dh); int tall = 0; for (int i = 0; i < dw * n; i++) sum[i] = 0;
                    for (int sy = y0 >> 8; sy << 8 < y1 && sy < sh; sy++)
                    {
                        int wy = Math.Min(y1, sy + 1 << 8) - Math.Max(y0, sy << 8) + 2 >> 2; byte* row = s + (long)sy * stride; if (wy <= 0) continue; tall += wy;
                        for (int x = 0; x < dw; x++)
                        {
                            int a = xa[x], b = xa[x + 1]; for (int c = 0; c < n; c++) { int t = 0; for (int sx = a >> 8; sx << 8 < b && sx < sw; sx++) t += row[sx * n + c] * (Math.Min(b, sx + 1 << 8) - Math.Max(a, sx << 8)); sum[x * n + c] += (int)((long)t * wy >> 6); }
                        }
                    }
                    byte* o = d + (long)y * dw * n; double all = tall / 64.0; for (int x = 0; x < dw; x++) { double k = 1 / (all * (xa[x + 1] - xa[x])); for (int c = 0; c < n; c++) { int v = (int)(sum[x * n + c] * k + .5); o[x * n + c] = (byte)(v > 255 ? 255 : v); } }
                }
        }

        // ---------------- another shape, for montages ----------------

        byte[] part;
        /// <summary>One plane from any size to any size, into a place in a bigger picture.</summary>
        void Fit(byte* s, int stride, int sw, int sh, int n, byte* d, int dstride, int dw, int dh)
        {
            if (sw >= dw && sh >= dh)
            {
                int need = dw * dh * n; if (part == null || part.Length < need) part = new byte[need]; fixed (byte* p = part) { Plane(s, stride, sw, sh, n, p, dw, dh); for (int y = 0; y < dh; y++) Buffer.MemoryCopy(p + (long)y * dw * n, d + (long)y * dstride, dw * n, dw * n); } return;
            }
            // bigger: in between four dots
            var xi = new int[dw]; var xf = new int[dw]; for (int x = 0; x < dw; x++) { double q = Math.Max(0, Math.Min(sw - 1, (x + .5) * sw / dw - .5)); xi[x] = Math.Min(sw - 2 < 0 ? 0 : sw - 2, (int)q); xf[x] = (int)((q - xi[x]) * 256); }
            fixed (int* pi = xi) fixed (int* pf = xf)
                for (int y = 0; y < dh; y++)
                {
                    double q = Math.Max(0, Math.Min(sh - 1, (y + .5) * sh / dh - .5)); int y0 = Math.Min(Math.Max(0, sh - 2), (int)q), fy = (int)((q - y0) * 256); byte* a = s + (long)y0 * stride, b = sh > 1 ? a + stride : a, o = d + (long)y * dstride;
                    for (int x = 0; x < dw; x++) { int i = pi[x] * n, f = pf[x], j = sw > 1 ? i + n : i; for (int c = 0; c < n; c++) { int t = a[i + c] * (256 - f) + a[j + c] * f, u = b[i + c] * (256 - f) + b[j + c] * f; o[x * n + c] = (byte)(t * (256 - fy) + u * fy + 32768 >> 16); } }
                }
        }

        /// <summary>This picture filling another shape: cut to fit from the middle, or whole on top of a dark, blurred copy.</summary>
        public void Into(byte[] to, int tw, int th, bool whole)
        {
            fixed (byte* s = now) fixed (byte* d = to)
            {
                byte* sc = s + (long)stride * rows, dc = d + tw * th; double want = tw / (double)th, is_ = w / (double)h; int cw = w, ch = h; if (is_ > want) cw = Math.Min(w, (int)Math.Round(h * want / 2) * 2); else ch = Math.Min(h, (int)Math.Round(w / want / 2) * 2); int cx = (w - cw) / 4 * 2, cy = (h - ch) / 4 * 2; bool alike = Math.Abs(is_ / want - 1) < .02;
                if (!whole || alike) { Fit(s + (long)cy * stride + cx, stride, cw, ch, 1, d, tw, tw, th); Fit(sc + (long)(cy / 2) * stride + cx, stride, cw / 2, ch / 2, 2, dc, tw, tw / 2, th / 2); return; }
                int bw = Math.Max(4, tw / 40), bh = Math.Max(4, th / 40); var a = new byte[bw * bh]; var b = new byte[bw * bh * 2]; fixed (byte* pa = a) fixed (byte* pb = b)
                {
                    Fit(s + (long)cy * stride + cx, stride, cw, ch, 1, pa, bw, bw, bh); Fit(sc + (long)(cy / 2) * stride + cx, stride, cw / 2, ch / 2, 2, pb, bw * 2, bw, bh); Soften(a, bw, bh, 1); Soften(b, bw, bh, 2); for (int i = 0; i < a.Length; i++) a[i] = (byte)(16 + (a[i] - 16) * 45 / 100); for (int i = 0; i < b.Length; i++) b[i] = (byte)(128 + (b[i] - 128) * 70 / 100);
                    Fit(pa, bw, bw, bh, 1, d, tw, tw, th); Fit(pb, bw * 2, bw, bh, 2, dc, tw, tw / 2, th / 2);
                }
                int fw = tw, fh = th; if (is_ > want) fh = Math.Min(th, (int)Math.Round(tw / is_ / 4) * 4); else fw = Math.Min(tw, (int)Math.Round(th * is_ / 4) * 4); int fx = (tw - fw) / 4 * 2, fy = (th - fh) / 4 * 2; Fit(s, stride, w, h, 1, d + (long)fy * tw + fx, tw, fw, fh); Fit(sc, stride, w / 2, h / 2, 2, dc + (long)(fy / 2) * tw + fx, tw, fw / 2, fh / 2);
            }
        }
        static void Soften(byte[] p, int w, int h, int n)
        {
            for (int round = 0; round < 2; round++) { var o = (byte[])p.Clone(); for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) for (int c = 0; c < n; c++) { int t = 0, k = 0; for (int j = Math.Max(0, y - 1); j <= Math.Min(h - 1, y + 1); j++) for (int i = Math.Max(0, x - 1); i <= Math.Min(w - 1, x + 1); i++) { t += o[(j * w + i) * n + c]; k++; } p[(y * w + x) * n + c] = (byte)(t / k); } }
        }

        /// <summary>This picture for the screen, this many dots wide.</summary>
        public Bitmap Picture(int tw)
        {
            int th = Math.Max(2, tw * h / w); var b = new Bitmap(tw, th, PixelFormat.Format32bppRgb); var l = b.LockBits(new Rectangle(0, 0, tw, th), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
            fixed (byte* s = now)
            {
                byte* uv = s + (long)stride * rows;
                for (int y = 0; y < th; y++)
                {
                    int sy = (int)((y + .5) * h / th), y2 = Math.Min(h - 1, sy + (h / th > 1 ? 1 : 0)); byte* a = s + (long)sy * stride, a2 = s + (long)y2 * stride, c = uv + (long)(sy / 2) * stride; int* o = (int*)((byte*)l.Scan0 + y * l.Stride);
                    for (int x = 0; x < tw; x++)
                    {
                        int sx = (int)((x + .5) * w / tw), x2 = Math.Min(w - 1, sx + (w / tw > 1 ? 1 : 0)), Y = ((a[sx] + a[x2] + a2[sx] + a2[x2] >> 2) - 16) * 298, u = c[sx & ~1] - 128, v = c[(sx & ~1) + 1] - 128, r = Y + 459 * v + 128 >> 8, g = Y - 55 * u - 136 * v + 128 >> 8, bl = Y + 541 * u + 128 >> 8;
                        o[x] = (r < 0 ? 0 : r > 255 ? 255 : r) << 16 | (g < 0 ? 0 : g > 255 ? 255 : g) << 8 | (bl < 0 ? 0 : bl > 255 ? 255 : bl) | unchecked((int)0xFF000000);
                    }
                }
            }
            b.UnlockBits(l); return b;
        }
        public void Dispose() { if (r != IntPtr.Zero) Marshal.Release(r); r = IntPtr.Zero; }
    }

    // ================================================================== window

    /// <summary>Cut out the good part, and make it small enough to post.</summary>
    public sealed class TrimDialog : Dialog
    {
        /// <summary>Discord's limits: 20 MB for everyone, 50 with Nitro Basic. 10 is for servers and apps with a lower one.</summary>
        static readonly int[] Limits = { 0, 10, 20, 50 }; static int limit = 2;
        readonly ClipFile clip; readonly Action done; Movie movie; double from, until, at; string trouble = ""; double progress = -1; volatile bool stop, gone; int slow = 1, sound = Movie.AllSound; Button save, copy, cancel, play, still, track; readonly Button[] speeds = new Button[4];  readonly Button[] sizes = new Button[4]; Strip strip; Bitmap picture; readonly Bitmap[] thumbs = new Bitmap[10];
        Thread worker; readonly AutoResetEvent wake = new AutoResetEvent(false); double want = -1; volatile bool playing; readonly object gate = new object(); string saved = "";

        public TrimDialog(ClipFile f, Action done) { clip = f; this.done = done; W = 860; Hh = 744; }
        public void Demo(Bitmap b, double len) { picture = b; for (int i = 0; i < 10; i++) thumbs[i] = new Bitmap(b, 160, 90); movie = new Movie { W = 1920, H = 1080 }; for (int i = 0; i < len * 60; i++) movie.Video.Add(new Packet { Time = i * 166667L, Length = 32000, Key = i % 60 == 0 }); from = 9.2; until = 24.4; at = 14; }

        sealed class Strip : Widget
        {
            readonly TrimDialog d; int held; public Strip(TrimDialog d) { this.d = d; }
            public override bool Interactive => true; float X(double t) => Bounds.X + 12 * S + (float)(t / Math.Max(.1, d.movie.Seconds)) * (Bounds.Width - 24 * S); double T(float x) => Math.Max(0, Math.Min(1, (x - Bounds.X - 12 * S) / (Bounds.Width - 24 * S))) * d.movie.Seconds;
            public override void MouseDown(PointF p, System.Windows.Forms.MouseButtons b) { if (d.movie == null || d.progress >= 0) return; float a = Math.Abs(p.X - X(d.from) + 5 * S), z = Math.Abs(p.X - X(d.until) - 5 * S); held = Math.Min(a, z) > 16 * S ? 3 : a < z ? 1 : 2; d.playing = false; MouseDrag(p); }
            public override void MouseDrag(PointF p)
            {
                if (held == 0 || d.movie == null) return; double t = T(p.X); if (held == 1) d.from = Math.Min(t, d.until - 1); else if (held == 2) d.until = Math.Max(t, d.from + 1); d.from = Math.Max(0, d.from); d.until = Math.Min(d.movie.Seconds, d.until); d.Show(held == 1 ? d.from : held == 2 ? d.until - .02 : t); Ui.Invalidate();
            }
            public override void MouseUp(PointF p, bool inside, System.Windows.Forms.MouseButtons b) => held = 0;
            protected override void PaintSelf(Graphics g)
            {
                var r = Bounds; var film = new RectangleF(r.X + 12 * S, r.Y, r.Width - 24 * S, r.Height); var st = g.Save(); using (var c = Theme.Round(film, 8 * S)) g.SetClip(c, CombineMode.Intersect); using (var b = new SolidBrush(Theme.Surface3)) g.FillRectangle(b, film); float w = film.Width / 10;
                for (int i = 0; i < 10; i++) lock (d.gate) if (d.thumbs[i] != null) Scene.DrawCover(g, d.thumbs[i], new RectangleF(film.X + i * w, film.Y, w + 1, film.Height)); if (d.movie == null) { g.Restore(st); return; }
                float a = X(d.from), z = X(d.until); using (var b = new SolidBrush(Theme.Black(170))) { g.FillRectangle(b, film.X, film.Y, a - film.X, film.Height); g.FillRectangle(b, z, film.Y, film.Right - z, film.Height); } g.Restore(st);
                using (var p = new Pen(Theme.Accent, 3 * S)) { g.DrawLine(p, a, r.Y + 1.5f * S, z, r.Y + 1.5f * S); g.DrawLine(p, a, r.Bottom - 1.5f * S, z, r.Bottom - 1.5f * S); }
                void Grip(float x) { var h = new RectangleF(x - 6 * S, r.Y - 3 * S, 12 * S, r.Height + 6 * S); Theme.FillRound(g, h, 5 * S, Theme.Accent); using (var p = new Pen(Theme.WithAlpha(Theme.Solid, 170), 1.6f * S)) g.DrawLine(p, x, r.Y + r.Height * .35f, x, r.Y + r.Height * .65f); } Grip(a - 5 * S); Grip(z + 5 * S);
                if (d.at >= d.from && d.at <= d.until) using (var p = new Pen(Color.White, 2 * S)) g.DrawLine(p, X(d.at), r.Y - 5 * S, X(d.at), r.Bottom + 5 * S);
            }
        }

        static string Time(double t) => (int)t / 60 + ":" + (t % 60).ToString("00.0", System.Globalization.CultureInfo.InvariantCulture);
        long Bytes => Limits[limit] * 1000L * 1000; // a bit under what Discord counts, so it always fits

        public override void Build()
        {
            Children.Clear(); strip = Add(new Strip(this)); bool Ok() => movie != null && progress < 0;
            for (int i = 0; i < 4; i++) { int n = i; sizes[i] = Add(new Button { Text = i == 0 ? "Full quality" : "Under " + Limits[i] + " MB", Style = BtnStyle.Subtle, Radius = 17, SelectedWhen = () => limit == n, EnabledWhen = Ok, OnClick = () => { limit = n; Ui.Invalidate(); } }); }
            for (int i = 0; i < 4; i++) { int k = 1 << i; speeds[i] = Add(new Button { Text = i == 0 ? "Normal speed" : "1/" + k + " speed", Style = BtnStyle.Subtle, Radius = 17, SelectedWhen = () => slow == k, EnabledWhen = () => Ok() && (k == 1 || movie.Fps / k >= 24), Hint = i == 0 ? null : "Needs a clip with at least " + 24 * k + " frames a second", OnClick = () => { slow = k; Ui.Invalidate(); } }); }
            track = Add(new Button { TextFn = () => slow > 1 ? "No sound" : sound == Movie.NoSound ? "No sound" : sound >= 0 && movie != null && sound < movie.Sounds.Count ? "Only " + Low(movie.Sounds[sound].Name) : movie != null && movie.Sounds.Count > 1 ? "All sound tracks" : "With sound", Icon = Icons.Chevron, IconSize = 14, Dropdown = true, Style = BtnStyle.Secondary, EnabledWhen = () => Ok() && slow == 1, OnClick = () =>
            {
                var m = Ui.Form.NewMenu(); m.ShowCheckMargin = true; void Item(string t, int v) => m.Items.Add(new System.Windows.Forms.ToolStripMenuItem(t, null, (s, e) => { sound = v; Ui.Invalidate(); }) { Checked = sound == v });
                Item(movie.Sounds.Count > 1 ? "All sound tracks, for editing" : "With sound", Movie.AllSound); if (movie.Sounds.Count > 1) for (int i = 0; i < movie.Sounds.Count; i++) Item("Only " + Low(movie.Sounds[i].Name), i); Item("No sound", Movie.NoSound); Ui.Form.ShowMenu(m, new PointF(track.Bounds.X, track.Bounds.Bottom + 4 * S));
            } });
            still = Add(new Button { Text = "Save this picture", Icon = Icons.Camera, IconSize = 15, Style = BtnStyle.Ghost, EnabledWhen = Ok, OnClick = SavePicture });
            play = Add(new Button { TextFn = () => playing ? "Pause" : "Play", Icon = Icons.Play, IconSize = 14, Style = BtnStyle.Secondary, EnabledWhen = Ok, OnClick = () => { playing = !playing; if (playing) { if (at < from || at > until - .3) at = from; } wake.Set(); } });
            cancel = Add(new Button { TextFn = () => progress >= 0 ? "Stop" : "Close", Style = BtnStyle.Ghost, OnClick = () => { if (progress >= 0) stop = true; else Ui.Form.CloseDialog(); } });
            copy = Add(new Button { Text = "Save and copy", Style = BtnStyle.Secondary, Hint = "Then paste it in a Discord chat", EnabledWhen = Ok, OnClick = () => Save(true) }); save = Add(new Button { Text = "Save clip", Icon = Icons.Film, IconSize = 16, Style = BtnStyle.Primary, EnabledWhen = Ok, OnClick = () => Save(false) });
            if (worker == null && Native.IsWindows) { worker = new Thread(Work) { IsBackground = true, Name = "Clip preview" }; worker.SetApartmentState(ApartmentState.MTA); worker.Start(); }
        }
        static string Low(string n) => n.Length == 0 ? "sound" : char.ToLowerInvariant(n[0]) + n.Substring(1);
        void SavePicture()
        {
            var m = movie; double t = at; string name = System.Text.RegularExpressions.Regex.Replace(clip.Name, @"\s\d{4}-\d\d-\d\d \d\d\.\d\d\.\d\d$", "").Trim(), to = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(clip.Path), name + " " + DateTime.Now.ToString("yyyy-MM-dd HH.mm.ss", System.Globalization.CultureInfo.InvariantCulture) + ".png");
            var th = new Thread(() =>
            {
                bool ok = false; try { using (var v = new VideoFile(clip.Path, m.W, m.H)) { v.Seek(m.KeyBefore(t)); long goal = (long)(t * 1e7) - m.Step / 2; bool any = false; while (v.Next(out long x)) { any = true; if (x >= goal) break; } if (any) using (var b = v.Picture(m.W)) b.Save(to, ImageFormat.Png); ok = any; } } catch (Exception ex) { Program.Log(ex, quiet: true); }
                Post(() => Ui.Form.ShowToast(ok ? "Picture saved next to the clip" : "It couldn't be saved"));
            }) { IsBackground = true }; th.SetApartmentState(ApartmentState.MTA); th.Start();
        }
        public override void Accept() { }

        RectangleF Screen_; RectangleF text;
        public override void Layout(RectangleF full)
        {
            Hh = Math.Min(744, full.Height / S - 24); W = Math.Min(860, full.Width / S - 40); base.Layout(full); float p = 24 * S, w = Card.Width - 2 * p, bottom = Card.Bottom - 20 * S, bh = 40 * S;
            save.Bounds = new RectangleF(Card.Right - p - 128 * S, bottom - bh, 128 * S, bh); copy.Bounds = new RectangleF(save.Bounds.X - 146 * S, bottom - bh, 136 * S, bh); cancel.Bounds = new RectangleF(Card.X + p - 6 * S, bottom - bh, 90 * S, bh); float y = bottom - bh - 48 * S, x = Card.X + p; foreach (var b in speeds) { b.Bounds = new RectangleF(x, y, (b == speeds[0] ? 124 : 96) * S, 34 * S); x += b.Bounds.Width + 8 * S; } track.Bounds = new RectangleF(Card.Right - p - 190 * S, y, 190 * S, 34 * S); y -= 42 * S; x = Card.X + p;
            foreach (var b in sizes) { b.Bounds = new RectangleF(x, y, 124 * S, 34 * S); x += 132 * S; } text = new RectangleF(x + 6 * S, y - 3 * S, Card.Right - p - x - 6 * S, 40 * S); y -= 78 * S; strip.Bounds = new RectangleF(Card.X + p - 12 * S, y, w + 24 * S, 58 * S);
            float top = Card.Y + 58 * S, ph = y - 18 * S - top, pw = Math.Min(w, ph * 16 / 9); ph = Math.Min(ph, pw * 9 / 16); Screen_ = new RectangleF(Card.X + (Card.Width - pw) / 2, top, pw, ph); play.Bounds = new RectangleF(Card.Right - p - 92 * S, Card.Y + 14 * S, 92 * S, 34 * S); still.Bounds = new RectangleF(play.Bounds.X - 170 * S, Card.Y + 14 * S, 162 * S, 34 * S);
        }

        protected override void PaintSelf(Graphics g)
        {
            base.PaintSelf(g); float p = 24 * S; Theme.Txt(g, "Trim", Theme.F(18, semibold: true), Theme.Text, new RectangleF(Card.X + p, Card.Y + 15 * S, 200 * S, 30 * S)); var r = Screen_; Theme.FillRound(g, r, 12 * S, Color.Black);
            lock (gate) if (picture != null) { var st = g.Save(); using (var c = Theme.Round(r, 12 * S)) g.SetClip(c, CombineMode.Intersect); var im = g.InterpolationMode; g.InterpolationMode = InterpolationMode.Bilinear; float k = Math.Min(r.Width / picture.Width, r.Height / picture.Height); g.DrawImage(picture, r.X + (r.Width - picture.Width * k) / 2, r.Y + (r.Height - picture.Height * k) / 2, picture.Width * k, picture.Height * k); g.InterpolationMode = im; g.Restore(st); }
            if (trouble.Length > 0) Theme.Txt(g, trouble, Theme.F(14), Theme.Amber, RectangleF.Inflate(r, -40 * S, 0), Theme.H.Center, false, true); else if (movie == null) Theme.Txt(g, "Opening…", Theme.F(14), Theme.TextMuted, r, Theme.H.Center);
            Theme.StrokeRound(g, r, 12 * S, Theme.White(30), Math.Max(1, S)); if (movie == null) return; double len = (until - movie.KeyBefore(from) / 1e7) * slow; long raw = movie.SizeOf(from, until, slow, sound);
            Theme.Txt(g, Time(from) + " – " + Time(until), Theme.F(13.5f), Theme.TextMuted, new RectangleF(Card.X + p + 60 * S, Card.Y + 16 * S, 300 * S, 30 * S)); string a = Time(len) + " long", b;
            if (limit == 0 || raw <= Bytes) b = "About " + Math.Round(raw / 1e6) + " MB, " + movie.H + "p at " + movie.Fps / slow + " FPS, untouched"; else { var q = Movie.Plan(movie.W, movie.H, Math.Max(1, movie.Fps / slow), len, Bytes); b = q.h + "p, " + q.fps + " frames a second"; }
            Theme.Txt(g, a, Theme.F(13.5f, semibold: true), Theme.Text, new RectangleF(text.X, text.Y, text.Width, 20 * S), Theme.H.Right); Theme.Txt(g, b, Theme.F(12.5f), Theme.TextMuted, new RectangleF(text.X, text.Y + 20 * S, text.Width, 18 * S), Theme.H.Right);
            if (progress >= 0) { var bar = new RectangleF(cancel.Bounds.Right + 14 * S, cancel.Bounds.Y + 17 * S, copy.Bounds.X - cancel.Bounds.Right - 80 * S, 6 * S); Theme.FillRound(g, bar, 3 * S, Theme.White(24)); Theme.FillRound(g, new RectangleF(bar.X, bar.Y, Math.Max(6 * S, (float)(bar.Width * progress)), bar.Height), 3 * S, Theme.Accent); Theme.Txt(g, Math.Round(progress * 100) + "%", Theme.F(13, semibold: true), Theme.Text, new RectangleF(bar.Right + 6 * S, bar.Y - 8 * S, 50 * S, 22 * S)); }
        }

        // ---------------- pictures ----------------

        void Show(double t) { at = t; want = t; wake.Set(); }
        void Post(Action a) { var f = Ui.Form; if (gone || f == null || f.IsDisposed || !f.IsHandleCreated) return; try { f.BeginInvoke(new Action(() => { if (gone) return; a(); Ui.Invalidate(); })); } catch { } }
        void Put(Bitmap b, double t) { lock (gate) { picture?.Dispose(); picture = b; } Post(() => { if (playing) at = t; }); }

        void Work()
        {
            try
            {
                var m = Movie.Open(clip.Path);
                using (var v = new VideoFile(clip.Path, m.W, m.H))
                {
                    if (v.Next(out _)) Put(v.Picture(960), 0); Post(() => { movie = m; until = m.Seconds; from = 0; });
                    for (int i = 0; i < 10 && !gone; i++) { v.Seek(m.KeyBefore((i + .5) * m.Seconds / 10)); if (!v.Next(out _)) break; var b = v.Picture(200); lock (gate) thumbs[i] = b; Post(() => { }); }
                    while (!gone)
                    {
                        if (playing)
                        {
                            double start = at, end = until; v.Seek(m.KeyBefore(start)); var clock = System.Diagnostics.Stopwatch.StartNew(); bool first = true;
                            while (playing && !gone && v.Next(out long t)) { double s = t / 1e7; if (s < start - .001) continue; if (s >= end) break; if (first) { clock.Restart(); first = false; } double early = (s - start) * slow - clock.Elapsed.TotalSeconds; if (early < -.05) continue; if (early > 0) Thread.Sleep((int)(early * 1000)); Put(v.Picture(800), s); Thread.Sleep(1); }
                            playing = false; Post(() => { }); continue;
                        }
                        if (want < 0) { wake.WaitOne(); continue; }
                        double w = want; want = -1; long goal = (long)(w * 1e7) - m.Step / 2, latest = -1; v.Seek(m.KeyBefore(w)); bool any = false; while (!gone && want < 0 && !playing && v.Next(out latest)) { any = true; if (latest >= goal) break; }
                        if (any) Put(v.Picture(960), w);
                    }
                }
            }
            catch (Exception ex) { Program.Log(ex, quiet: true); Post(() => trouble = ex is InvalidDataException ? "This clip can't be trimmed: " + ex.Message + "." : "Windows couldn't open this clip."); }
        }

        void Save(bool toClipboard)
        {
            if (movie == null || progress >= 0) return; playing = false; stop = false; progress = 0; var m = movie; double a = from, b = until; int k = slow, snd = sound; long max = Limits[limit] == 0 ? long.MaxValue : Bytes; string dir = System.IO.Path.GetDirectoryName(clip.Path); string name = System.Text.RegularExpressions.Regex.Replace(clip.Name, @"\s\d{4}-\d\d-\d\d \d\d\.\d\d\.\d\d$", "").Trim(); if (!name.EndsWith(" short", StringComparison.Ordinal)) name += slow > 1 ? " slow" : " short";
            string path = System.IO.Path.Combine(dir, name + " " + DateTime.Now.ToString("yyyy-MM-dd HH.mm.ss", System.Globalization.CultureInfo.InvariantCulture) + ".mp4"), part = path + ".part";
            var t = new Thread(() =>
            {
                string error = ""; double got = 0; Native.KeepUp(true);
                try
                {
                    got = max == long.MaxValue ? m.Cut(part, a, b, k, snd) : m.Shrink(part, a, b, max, x => { Post(() => progress = x); return !stop && !gone; }, k, snd); File.Move(part, path);
                    ClipFile.MakePicture(path);
                }
                catch (OperationCanceledException) { error = "Stopped"; }
                catch (Exception ex) { Program.Log(ex, quiet: true); error = "It couldn't be saved: " + ex.Message; }
                Native.KeepUp(false); if (error.Length > 0) try { File.Delete(part); } catch { }
                Post(() =>
                {
                    progress = -1; if (error.Length > 0) { Ui.Form.ShowToast(error); return; } saved = path; Ui.Form.Ctl.Clips.RaiseLibrary(); string size = Math.Round(new FileInfo(path).Length / 1e6, 1).ToString(System.Globalization.CultureInfo.InvariantCulture) + " MB";
                    if (toClipboard) try { System.Windows.Forms.Clipboard.SetFileDropList(new System.Collections.Specialized.StringCollection { path }); } catch { toClipboard = false; }
                    Ui.Form.CloseDialog(); Ui.Form.ShowToast(toClipboard ? "Saved, " + size + ". Paste it in a chat" : "Saved, " + size); done?.Invoke();
                });
            }) { IsBackground = true, Name = "Clip save", Priority = ThreadPriority.BelowNormal }; t.SetApartmentState(ApartmentState.MTA); t.Start();
        }

        public override bool Busy => progress >= 0;
        public override void Closed() { gone = true; stop = true; playing = false; wake.Set(); lock (gate) { picture?.Dispose(); picture = null; for (int i = 0; i < 10; i++) { thumbs[i]?.Dispose(); thumbs[i] = null; } } }
    }
}
