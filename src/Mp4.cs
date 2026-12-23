using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Vivid
{
    /// <summary>One compressed picture or bit of sound. Times are in 100 ns steps.</summary>
    public struct Packet { public long Time; public int Offset, Length; public bool Key; }

    /// <summary>
    /// Writes H.264 and AAC that's already compressed into an ordinary MP4. The index goes first, so a clip starts
    /// playing in a browser or in Discord before it has loaded completely.
    /// </summary>
    public static class Mp4
    {
        sealed class Box
        {
            readonly MemoryStream s = new MemoryStream(); public long Length => s.Length;
            public Box U8(int v) { s.WriteByte((byte)v); return this; }
            public Box U16(int v) => U8(v >> 8).U8(v);
            public Box U32(long v) => U16((int)(v >> 16 & 0xFFFF)).U16((int)(v & 0xFFFF));
            public Box Zero(int n) { for (int i = 0; i < n; i++) s.WriteByte(0); return this; }
            public Box Put(params byte[] b) { s.Write(b, 0, b.Length); return this; }
            public Box Str(string t) => Put(Encoding.ASCII.GetBytes(t));
            public Box Add(string type, Box b) { U32(b.Length + 8).Str(type); b.s.WriteTo(s); return this; }
            public void To(Stream f) => s.WriteTo(f);
        }

        // ---------------- H.264 as encoders write it: units behind a 00 00 01 ----------------

        /// <summary>Calls "unit" with where each unit starts, how long it is and its type.</summary>
        public static void Units(byte[] d, int from, int length, Action<int, int, int> unit)
        {
            int end = from + length, at = Next(d, from, end);
            while (at < end) { int start = at + 3, next = Next(d, start, end), stop = next; while (stop > start && d[stop - 1] == 0) stop--; if (stop > start) unit(start, stop - start, d[start] & 31); at = next; }
        }
        static int Next(byte[] d, int i, int end) { for (; i + 2 < end; i++) { if (d[i + 2] > 1) i += 2; else if (d[i] == 0 && d[i + 1] == 0 && d[i + 2] == 1) return i; } return end; }
        public static bool HasKey(byte[] d, int from, int length) { bool k = false; Units(d, from, length, (a, n, t) => k |= t == 5); return k; }
        static bool Keeps(int type) => type != 7 && type != 8 && type != 9;

        const int VideoScale = 90000, AudioRate = 48000;

        /// <summary>"video" has to start with a key picture. "sound" may be empty.</summary>
        public static void Write(string path, int w, int h, byte[] vd, List<Packet> video, byte[] ad, List<Packet> sound, byte[] header = null)
        {
            if (video.Count == 0 || !video[0].Key) throw new InvalidDataException("the clip has no beginning");
            byte[] sps = null, pps = null;
            foreach (var p in video) { if (sps != null && pps != null) break; Units(vd, p.Offset, p.Length, (a, n, t) => { if (t == 7 && sps == null) sps = Cut(vd, a, n); if (t == 8 && pps == null) pps = Cut(vd, a, n); }); }
            if (header != null && (sps == null || pps == null)) Units(header, 0, header.Length, (a, n, t) => { if (t == 7 && sps == null) sps = Cut(header, a, n); if (t == 8 && pps == null) pps = Cut(header, a, n); });
            if (sps == null || pps == null || sps.Length < 4) throw new InvalidDataException("the video has no description");
            sound = (sound ?? new List<Packet>()).Where(p => p.Time < video[video.Count - 1].Time + 166667).ToList();

            // sizes as they'll be in the file
            var vs = video.Select(p => { int n = 0; Units(vd, p.Offset, p.Length, (a, l, t) => { if (Keeps(t)) n += l + 4; }); return n; }).ToArray();
            long t0 = video[0].Time; var shown = video.Select(p => ((p.Time - t0) * VideoScale + 5000000) / 10000000).ToArray(); var decode = shown.OrderBy(x => x).ToArray();
            long last = decode.Length > 1 ? Math.Max(1, (decode[decode.Length - 1] - decode[0]) / (decode.Length - 1)) : VideoScale / 60, videoTime = decode[decode.Length - 1] + last, soundTime = sound.Count * 1024L;

            // half a second of picture, half a second of sound, and so on
            var order = new List<(bool sound, int from, int n)>(); int iv = 0, ia = 0; long lead = sound.Count > 0 ? Math.Max(0, sound[0].Time - t0) : 0;
            for (long until = 5000000; iv < video.Count || ia < sound.Count; until += 5000000)
            {
                int a = iv; while (iv < video.Count && (video[iv].Time - t0 < until)) iv++; if (iv > a) order.Add((false, a, iv - a));
                a = ia; while (ia < sound.Count && (sound[ia].Time - t0 < until)) ia++; if (ia > a) order.Add((true, a, ia - a));
            }

            var ftyp = new Box().Add("ftyp", new Box().Str("isom").U32(0x200).Str("isomiso2avc1mp41"));
            Box Moov(long data)
            {
                var vc = new List<long>(); var ac = new List<long>(); long at = data;
                foreach (var (snd, from, n) in order) { (snd ? ac : vc).Add(at); for (int i = from; i < from + n; i++) at += snd ? sound[i].Length : vs[i]; }
                long ms(long t, int scale) => (t * 1000 + scale - 1) / scale;
                long len = Math.Max(ms(videoTime, VideoScale), sound.Count > 0 ? lead / 10000 + ms(soundTime, AudioRate) : 0);
                var m = new Box().Add("mvhd", Full(0, 0).Zero(8).U32(1000).U32(len).U32(0x10000).U16(0x100).Zero(10).Put(Matrix).Zero(24).U32(3));

                var avcC = new Box().U8(1).U8(sps[1]).U8(sps[2]).U8(sps[3]).U8(0xFF).U8(0xE1).U16(sps.Length).Put(sps).U8(1).U16(pps.Length).Put(pps);
                var avc1 = new Box().Zero(6).U16(1).Zero(16).U16(w).U16(h).U32(0x480000).U32(0x480000).Zero(4).U16(1).Zero(32).U16(24).U16(0xFFFF)
                    .Add("avcC", avcC).Add("colr", new Box().Str("nclx").U16(1).U16(1).U16(1).U8(0));
                var vt = new Box().Add("stsd", Full(0, 0).U32(1).Add("avc1", avc1)).Add("stts", Runs(decode.Select((d, i) => i + 1 < decode.Length ? decode[i + 1] - d : last)));
                if (shown.Where((t, i) => t != decode[i]).Any()) vt.Add("ctts", Runs(shown.Select((t, i) => t - decode[i]), 1));
                var keys = Enumerable.Range(0, video.Count).Where(i => video[i].Key).ToArray(); var stss = Full(0, 0).U32(keys.Length); foreach (int k in keys) stss.U32(k + 1);
                vt.Add("stss", stss).Add("stsc", Chunks(order.Where(o => !o.sound).Select(o => o.n))).Add("stsz", Sizes(vs)).Add("stco", Offsets(vc));
                m.Add("trak", Track(1, w, h, 0, ms(videoTime, VideoScale), VideoScale, videoTime, "vide", "Video", new Box().Add("vmhd", Full(0, 1).Zero(8)), vt, 0));

                if (sound.Count > 0)
                {
                    var dec = new Box().U8(0x40).U8(0x15).Zero(3).U32(192000).U32(192000).Put(5, 2, 0x11, 0x90); // AAC-LC, 48 kHz, stereo
                    var es = new Box().U16(1).U8(0).U8(4).U8((int)dec.Length); To2(dec, es); es.Put(6, 1, 2);
                    var esds = Full(0, 0).U8(3).U8((int)es.Length); To2(es, esds);
                    var mp4a = new Box().Zero(6).U16(1).Zero(8).U16(2).U16(16).Zero(4).U32((long)AudioRate << 16).Add("esds", esds);
                    var at_ = new Box().Add("stsd", Full(0, 0).U32(1).Add("mp4a", mp4a)).Add("stts", Full(0, 0).U32(1).U32(sound.Count).U32(1024))
                        .Add("stsc", Chunks(order.Where(o => o.sound).Select(o => o.n))).Add("stsz", Sizes(sound.Select(p => p.Length).ToArray())).Add("stco", Offsets(ac));
                    m.Add("trak", Track(2, 0, 0, 0x100, lead / 10000 + ms(soundTime, AudioRate), AudioRate, soundTime, "soun", "Sound", new Box().Add("smhd", Full(0, 0).Zero(4)), at_, lead / 10000));
                }
                return new Box().Add("moov", m);
            }
            long start = ftyp.Length + Moov(0).Length + 8, total = vs.Sum(x => (long)x) + sound.Sum(p => (long)p.Length);
            if (start + total > uint.MaxValue) throw new InvalidDataException("the clip is too big");
            using (var f = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read, 1 << 20))
            {
                ftyp.To(f); Moov(start).To(f); new Box().U32(total + 8).Str("mdat").To(f); var len = new byte[4];
                foreach (var (snd, from, n) in order)
                    for (int i = from; i < from + n; i++)
                        if (snd) f.Write(ad, sound[i].Offset, sound[i].Length);
                        else Units(vd, video[i].Offset, video[i].Length, (a, l, t) => { if (!Keeps(t)) return; len[0] = (byte)(l >> 24); len[1] = (byte)(l >> 16); len[2] = (byte)(l >> 8); len[3] = (byte)l; f.Write(len, 0, 4); f.Write(vd, a, l); });
            }
        }

        /// <summary>How long an MP4 plays, in seconds.</summary>
        public static double LengthOf(string path)
        {
            using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) using (var r = new BinaryReader(f))
            {
                uint U() { var b = r.ReadBytes(4); if (b.Length < 4) throw new EndOfStreamException(); return (uint)(b[0] << 24 | b[1] << 16 | b[2] << 8 | b[3]); }
                long end = f.Length;
                while (f.Position + 8 <= end)
                {
                    long at = f.Position, n = U(); string type = Encoding.ASCII.GetString(r.ReadBytes(4)); if (n == 1) { long hi = U(); n = hi << 32 | U(); } else if (n == 0) n = end - at; if (n < 8) return 0;
                    if (type == "moov") { end = Math.Min(end, at + n); continue; } // look inside
                    if (type == "mvhd") { int v = r.ReadByte(); r.ReadBytes(v == 1 ? 19 : 11); double scale = U(), len = v == 1 ? U() * 4294967296.0 + U() : U(); return scale > 0 ? len / scale : 0; }
                    f.Position = at + n;
                }
                return 0;
            }
        }

        static byte[] Cut(byte[] d, int a, int n) { var r = new byte[n]; Buffer.BlockCopy(d, a, r, 0, n); return r; }
        static void To2(Box from, Box to) { using (var m = new MemoryStream()) { from.To(m); to.Put(m.ToArray()); } }
        static Box Full(int version, int flags) => new Box().U8(version).U8(flags >> 16).U16(flags & 0xFFFF);
        static readonly byte[] Matrix = { 0, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0x40, 0, 0, 0 };

        static Box Track(int id, int w, int h, int volume, long shownMs, int scale, long time, string kind, string name, Box media, Box table, long leadMs)
        {
            var t = new Box().Add("tkhd", Full(0, 3).Zero(8).U32(id).Zero(4).U32(shownMs).Zero(8).U16(0).U16(0).U16(volume).Zero(2).Put(Matrix).U32((long)w << 16).U32((long)h << 16));
            if (leadMs > 0) t.Add("edts", new Box().Add("elst", Full(0, 0).U32(2).U32(leadMs).U32(0xFFFFFFFF).U32(0x10000).U32(shownMs - leadMs).U32(0).U32(0x10000)));
            media.Add("dinf", new Box().Add("dref", Full(0, 0).U32(1).Add("url ", Full(0, 1)))).Add("stbl", table);
            return t.Add("mdia", new Box().Add("mdhd", Full(0, 0).Zero(8).U32(scale).U32(time).U16(0x55C4).U16(0)).Add("hdlr", Full(0, 0).Zero(4).Str(kind).Zero(12).Str(name).U8(0)).Add("minf", media));
        }
        static Box Runs(IEnumerable<long> v, int version = 0)
        {
            var r = new List<(long n, long v)>(); foreach (long x in v) if (r.Count > 0 && r[r.Count - 1].v == x) r[r.Count - 1] = (r[r.Count - 1].n + 1, x); else r.Add((1, x));
            var b = Full(version, 0).U32(r.Count); foreach (var (n, x) in r) b.U32(n).U32(x & 0xFFFFFFFF); return b;
        }
        static Box Chunks(IEnumerable<int> n)
        {
            var r = new List<(int first, int n)>(); int i = 0; foreach (int x in n) { i++; if (r.Count == 0 || r[r.Count - 1].n != x) r.Add((i, x)); }
            var b = Full(0, 0).U32(r.Count); foreach (var (f, c) in r) b.U32(f).U32(c).U32(1); return b;
        }
        static Box Sizes(int[] s) { var b = Full(0, 0).U32(0).U32(s.Length); foreach (int x in s) b.U32(x); return b; }
        static Box Offsets(List<long> o) { var b = Full(0, 0).U32(o.Count); foreach (long x in o) b.U32(x); return b; }
    }

    /// <summary>
    /// The last stretch of compressed video or sound, in one block of memory that's reused over and over: the newest
    /// packet takes the place of the oldest.
    /// </summary>
    public sealed class ClipRing
    {
        readonly byte[] buf; readonly Queue<Packet> q = new Queue<Packet>(); int at; readonly object io = new object();
        public ClipRing(int bytes) { buf = new byte[bytes]; }
        public int Bytes => buf.Length;
        public int Count { get { lock (io) return q.Count; } }
        public void Clear() { lock (io) { q.Clear(); at = 0; } }

        public void Add(byte[] d, int from, int n, long time, bool key)
        {
            if (n <= 0 || n > buf.Length) return;
            lock (io)
            {
                if (at + n > buf.Length) { while (q.Count > 0 && q.Peek().Offset >= at) q.Dequeue(); at = 0; }
                while (q.Count > 0) { var o = q.Peek(); if (o.Offset < at + n && o.Offset + o.Length > at) q.Dequeue(); else break; }
                Buffer.BlockCopy(d, from, buf, at, n); q.Enqueue(new Packet { Time = time, Offset = at, Length = n, Key = key }); at += n;
            }
        }

        /// <summary>A copy of everything from "from" on. With "keyed" it starts at the last key picture before that.</summary>
        public List<Packet> Since(long from, bool keyed, out byte[] data)
        {
            lock (io)
            {
                var all = q.ToList(); int first = -1;
                for (int i = 0; i < all.Count; i++)
                    if (keyed) { if (all[i].Key && (first < 0 || all[i].Time <= from)) first = i; }
                    else if (all[i].Time >= from) { first = i; break; }
                if (first < 0) { data = new byte[0]; return new List<Packet>(); }
                all.RemoveRange(0, first); data = new byte[all.Sum(p => p.Length)]; int to = 0;
                for (int i = 0; i < all.Count; i++) { var p = all[i]; Buffer.BlockCopy(buf, p.Offset, data, to, p.Length); p.Offset = to; to += p.Length; all[i] = p; }
                return all;
            }
        }
        public long Oldest { get { lock (io) return q.Count > 0 ? q.Peek().Time : -1; } }
    }
}
