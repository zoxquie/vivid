using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace Vivid
{
    /// <summary>One compressed picture or bit of sound. Times are in 100 ns steps.</summary>
    public struct Packet { public long Time, Offset; public int Length; public bool Key; }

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
        public static void Units(byte[] d, long start0, int length, Action<int, int, int> unit)
        {
            int from = (int)start0, end = from + length, at = Next(d, from, end);
            while (at < end) { int start = at + 3, next = Next(d, start, end), stop = next; while (stop > start && d[stop - 1] == 0) stop--; if (stop > start) unit(start, stop - start, d[start] & 31); at = next; }
        }
        static int Next(byte[] d, int i, int end) { for (; i + 2 < end; i++) { if (d[i + 2] > 1) i += 2; else if (d[i] == 0 && d[i + 1] == 0 && d[i + 2] == 1) return i; } return end; }
        public static bool HasKey(byte[] d, int from, int length) { bool k = false; Units(d, from, length, (a, n, t) => k |= t == 5); return k; }
        static bool Keeps(int type) => type != 7 && type != 8 && type != 9;

        const int VideoScale = 90000, AudioRate = 48000;

        /// <summary>What the index says about one track.</summary>
        sealed class Info
        {
            public string Name = ""; public readonly List<long> Times = new List<long>(); public readonly List<int> Sizes = new List<int>(), Keys = new List<int>(); public readonly List<(long at, int n)> Chunks = new List<(long, int)>();
            public void Add(long time, int size, bool key) { if (key) Keys.Add(Times.Count); Times.Add(time); Sizes.Add(size); }
            /// <summary>Only what lies before this place in the file.</summary>
            public Info Upto(long end)
            {
                var r = new Info { Name = Name }; int i = 0; foreach (var (at, n) in Chunks) { long e = at; for (int k = i; k < i + n; k++) e += Sizes[k]; if (e > end) break; r.Chunks.Add((at, n)); i += n; }
                r.Times.AddRange(Times.GetRange(0, i)); r.Sizes.AddRange(Sizes.GetRange(0, i)); r.Keys.AddRange(Keys.TakeWhile(k => k < i)); return r;
            }
        }

        static void Describe(byte[] d, long from, int length, ref byte[] sps, ref byte[] pps) { byte[] a = sps, b = pps; if (a == null || b == null) Units(d, from, length, (at, n, t) => { if (t == 7 && a == null) a = Cut(d, at, n); if (t == 8 && b == null) b = Cut(d, at, n); }); sps = a; pps = b; }
        static int SizeOf(byte[] d, long from, int length) { int n = 0; Units(d, from, length, (a, l, t) => { if (Keeps(t)) n += l + 4; }); return n; }
        /// <summary>A picture the way MP4 wants it: every unit behind its length.</summary>
        static void Convert(byte[] d, long from, int length, Stream to) { var len = new byte[4]; Units(d, from, length, (a, l, t) => { if (!Keeps(t)) return; len[0] = (byte)(l >> 24); len[1] = (byte)(l >> 16); len[2] = (byte)(l >> 8); len[3] = (byte)l; to.Write(len, 0, 4); to.Write(d, a, l); }); }

        static Box Moov(int w, int h, byte[] sps, byte[] pps, Info video, List<Info> sounds)
        {
            long t0 = video.Times[0]; var shown = video.Times.Select(t => ((t - t0) * VideoScale + 5000000) / 10000000).ToArray(); var decode = shown.OrderBy(x => x).ToArray();
            long last = decode.Length > 1 ? Math.Max(1, (decode[decode.Length - 1] - decode[0]) / (decode.Length - 1)) : VideoScale / 60, videoTime = decode[decode.Length - 1] + last; long ms(long t, int scale) => (t * 1000 + scale - 1) / scale;
            long lead(Info s) => Math.Max(0, s.Times[0] - t0) / 10000; long len = Math.Max(ms(videoTime, VideoScale), sounds.Count == 0 ? 0 : sounds.Max(s => lead(s) + ms(s.Times.Count * 1024L, AudioRate)));
            var m = new Box().Add("mvhd", Full(0, 0).Zero(8).U32(1000).U32(len).U32(0x10000).U16(0x100).Zero(10).Put(Matrix).Zero(24).U32(2 + sounds.Count));

            var avcC = new Box().U8(1).U8(sps[1]).U8(sps[2]).U8(sps[3]).U8(0xFF).U8(0xE1).U16(sps.Length).Put(sps).U8(1).U16(pps.Length).Put(pps);
            var avc1 = new Box().Zero(6).U16(1).Zero(16).U16(w).U16(h).U32(0x480000).U32(0x480000).Zero(4).U16(1).Zero(32).U16(24).U16(0xFFFF)
                .Add("avcC", avcC).Add("colr", new Box().Str("nclx").U16(1).U16(1).U16(1).U8(0));
            var vt = new Box().Add("stsd", Full(0, 0).U32(1).Add("avc1", avc1)).Add("stts", Runs(decode.Select((d, i) => i + 1 < decode.Length ? decode[i + 1] - d : last)));
            if (shown.Where((t, i) => t != decode[i]).Any()) vt.Add("ctts", Runs(shown.Select((t, i) => t - decode[i]), 1));
            var stss = Full(0, 0).U32(video.Keys.Count); foreach (int k in video.Keys) stss.U32(k + 1);
            vt.Add("stss", stss); Places(vt, video);
            m.Add("trak", Track(1, w, h, 0, ms(videoTime, VideoScale), VideoScale, videoTime, "vide", "Video", new Box().Add("vmhd", Full(0, 1).Zero(8)), vt, 0));

            for (int i = 0; i < sounds.Count; i++)
            {
                var s = sounds[i]; long time = s.Times.Count * 1024L, late = lead(s);
                var dec = new Box().U8(0x40).U8(0x15).Zero(3).U32(192000).U32(192000).Put(5, 2, 0x11, 0x90); // AAC-LC, 48 kHz, stereo
                var es = new Box().U16(1).U8(0).U8(4).U8((int)dec.Length); To2(dec, es); es.Put(6, 1, 2);
                var esds = Full(0, 0).U8(3).U8((int)es.Length); To2(es, esds);
                var mp4a = new Box().Zero(6).U16(1).Zero(8).U16(2).U16(16).Zero(4).U32((long)AudioRate << 16).Add("esds", esds);
                var at_ = new Box().Add("stsd", Full(0, 0).U32(1).Add("mp4a", mp4a)).Add("stts", Full(0, 0).U32(1).U32(s.Times.Count).U32(1024)); Places(at_, s);
                m.Add("trak", Track(2 + i, 0, 0, 0x100, late + ms(time, AudioRate), AudioRate, time, "soun", s.Name.Length > 0 ? s.Name : "Sound", new Box().Add("smhd", Full(0, 0).Zero(4)), at_, late, sounds.Count > 1, i == 0));
            }
            return new Box().Add("moov", m);
        }

        static void Places(Box to, Info t)
        {
            to.Add("stsc", Chunks(t.Chunks.Select(c => c.n))).Add("stsz", Sizes(t.Sizes)); if (t.Chunks.Count == 0 || t.Chunks[t.Chunks.Count - 1].at < 0xF0000000L) { to.Add("stco", Offsets(t.Chunks.Select(c => c.at).ToList())); return; }
            var b = Full(0, 0).U32(t.Chunks.Count); foreach (var c in t.Chunks) b.U32(c.at >> 32).U32(c.at & 0xFFFFFFFF); to.Add("co64", b);
        }
        static Box Ftyp => new Box().Add("ftyp", new Box().Str("isom").U32(0x200).Str("isomiso2avc1mp41"));

        /// <summary>One track of sound: the first in a file is the one players use.</summary>
        public sealed class SoundTrack { public string Name = ""; public byte[] Data = new byte[0]; public List<Packet> Packets = new List<Packet>(); }

        /// <summary>"video" has to start with a key picture. "sound" may be empty.</summary>
        public static void Write(string path, int w, int h, byte[] vd, List<Packet> video, byte[] ad, List<Packet> sound, byte[] header = null) => Write(path, w, h, vd, video, new List<SoundTrack> { new SoundTrack { Data = ad, Packets = sound ?? new List<Packet>() } }, header);

        public static void Write(string path, int w, int h, byte[] vd, List<Packet> video, List<SoundTrack> sounds, byte[] header = null)
        {
            if (video.Count == 0 || !video[0].Key) throw new InvalidDataException("the clip has no beginning");
            byte[] sps = null, pps = null; foreach (var p in video) { if (sps != null && pps != null) break; Describe(vd, p.Offset, p.Length, ref sps, ref pps); }
            if (header != null) Describe(header, 0, header.Length, ref sps, ref pps);
            if (sps == null || pps == null || sps.Length < 4) throw new InvalidDataException("the video has no description");
            long t0 = video[0].Time, end = video[video.Count - 1].Time + 166667; sounds = sounds.Select(s => new SoundTrack { Name = s.Name, Data = s.Data, Packets = s.Packets.Where(p => p.Time < end).ToList() }).Where(s => s.Packets.Count > 0).ToList();

            var v = new Info(); foreach (var p in video) v.Add(p.Time, SizeOf(vd, p.Offset, p.Length), p.Key); var a = sounds.Select(s => { var i = new Info { Name = s.Name }; foreach (var p in s.Packets) i.Add(p.Time, p.Length, false); return i; }).ToList();
            // half a second of picture, half a second of each sound, and so on
            var order = new List<(int track, int from, int n)>(); var at = new int[1 + sounds.Count]; List<Packet> Of(int t) => t == 0 ? video : sounds[t - 1].Packets;
            for (long until = 5000000; Enumerable.Range(0, at.Length).Any(t => at[t] < Of(t).Count); until += 5000000)
                for (int t = 0; t < at.Length; t++) { int f = at[t]; var l = Of(t); while (at[t] < l.Count && l[at[t]].Time - t0 < until) at[t]++; if (at[t] > f) order.Add((t, f, at[t] - f)); }
            void Place(long pos) { v.Chunks.Clear(); foreach (var i in a) i.Chunks.Clear(); foreach (var (t, f, n) in order) { var i = t == 0 ? v : a[t - 1]; i.Chunks.Add((pos, n)); for (int k = f; k < f + n; k++) pos += i.Sizes[k]; } }

            var ftyp = Ftyp; long total = v.Sizes.Sum(x => (long)x) + a.Sum(i => i.Sizes.Sum(x => (long)x)); if (total > 0xE0000000L) throw new InvalidDataException("the clip is too big");
            Place(0); long start = ftyp.Length + Moov(w, h, sps, pps, v, a).Length + 8; Place(start);
            using (var f = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read, 1 << 20))
            {
                ftyp.To(f); Moov(w, h, sps, pps, v, a).To(f); new Box().U32(total + 8).Str("mdat").To(f);
                foreach (var (t, from, n) in order) for (int i = from; i < from + n; i++) if (t == 0) Convert(vd, video[i].Offset, video[i].Length, f); else { var p = sounds[t - 1].Packets[i]; f.Write(sounds[t - 1].Data, (int)p.Offset, p.Length); }
            }
        }

        // ---------------- long recordings ----------------

        /// <summary>
        /// A video that's written while it happens. Pieces of half a second go to the drive on their own thread, so a slow
        /// drive never holds up the recording, and the index comes at the end.
        /// </summary>
        public sealed class Live : IDisposable
        {
            readonly FileStream f; readonly int w, h; readonly Info video = new Info(); readonly List<Info> sounds; readonly MemoryStream[] held; readonly int[] count; readonly long[] since; byte[] sps, pps; long pos, first = -1; bool ended;
            readonly BlockingCollection<byte[]> line = new BlockingCollection<byte[]>(400); readonly Thread writer; readonly object io = new object(); public string Error { get; private set; } = ""; public readonly string Path;
            public long Bytes => pos; public double Seconds => video.Times.Count == 0 ? 0 : (video.Times[video.Times.Count - 1] - first) / 1e7;

            public Live(string path, int w, int h, IEnumerable<string> tracks, byte[] header)
            {
                Path = path; this.w = w; this.h = h; sounds = tracks.Select(n => new Info { Name = n }).ToList(); int n1 = 1 + sounds.Count; held = Enumerable.Range(0, n1).Select(_ => new MemoryStream()).ToArray(); count = new int[n1]; since = new long[n1]; if (header != null) Describe(header, 0, header.Length, ref sps, ref pps);
                f = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read, 1 << 16); var b = Ftyp; b.U32(1).Str("mdat").Zero(8); b.To(f); pos = b.Length;
                writer = new Thread(() => { long done = b.Length; foreach (var d in line.GetConsumingEnumerable()) if (Error.Length == 0) try { f.Write(d, 0, d.Length); done += d.Length; Note(done); } catch (Exception ex) { Error = ex.Message; } }) { IsBackground = true, Name = "Batware recording" }; writer.Start();
            }

            // ---------------- in case the PC goes down ----------------

            const long Every = 200000000; long noted; string Notes => Path + ".index";
            /// <summary>
            /// Now and then the index so far goes into a small file next to the recording. If the PC crashes, everything up to
            /// there can still be used.
            /// </summary>
            void Note(long done)
            {
                Info v; List<Info> a; if (!Monitor.TryEnter(io, 20)) return; // never hold up the recording for this
                try
                {
                    if (ended || first < 0 || sps == null || pps == null || video.Times.Count < 2) return; long len = video.Times[video.Times.Count - 1] - first; if (len - noted < Math.Max(Every, len / 25)) return; noted = len;
                    v = video.Upto(done); a = sounds.Select(s => s.Upto(done)).Where(s => s.Times.Count > 0).ToList();
                }
                finally { Monitor.Exit(io); }
                if (v.Times.Count < 2) return;
                try { f.Flush(true); using (var n = new FileStream(Notes + ".new", FileMode.Create, FileAccess.Write)) { n.Write(BitConverter.GetBytes(done), 0, 8); Moov(w, h, sps, pps, v, a).To(n); n.Flush(true); } File.Delete(Notes); File.Move(Notes + ".new", Notes); } catch (Exception ex) { Program.Log(ex, quiet: true); }
            }
            static void Forget(string path) { foreach (var x in new[] { path + ".index", path + ".index.new" }) try { File.Delete(x); } catch { } }

            /// <summary>Completes a recording that was cut off, up to its last note. False when there's nothing to go by.</summary>
            public static bool Rescue(string path)
            {
                foreach (var x in new[] { path + ".index", path + ".index.new" })
                {
                    if (!File.Exists(x)) continue; var n = File.ReadAllBytes(x); if (n.Length < 100 || Encoding.ASCII.GetString(n, 12, 4) != "moov" || (n[8] << 24 | n[9] << 16 | n[10] << 8 | n[11]) != n.Length - 8) continue; long end = BitConverter.ToInt64(n, 0), at = Ftyp.Length;
                    using (var f = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { if (end <= at + 16 || f.Length < end) continue; f.SetLength(end); f.Position = end; f.Write(n, 8, n.Length - 8); f.Position = at + 8; new Box().U32(end - at >> 32).U32(end - at & 0xFFFFFFFF).To(f); }
                    Forget(path); return true;
                }
                Forget(path); return false;
            }

            void Flush(int t) { if (count[t] == 0) return; var d = held[t].ToArray(); (t == 0 ? video : sounds[t - 1]).Chunks.Add((pos, count[t])); pos += d.Length; count[t] = 0; held[t].SetLength(0); if (!line.TryAdd(d, 4000)) Error = "the drive is too slow"; }
            void Put(int t, long time, Action<MemoryStream> write, bool key) { if (count[t] == 0) since[t] = time; long was = held[t].Length; write(held[t]); (t == 0 ? video : sounds[t - 1]).Add(time, (int)(held[t].Length - was), key); if (++count[t] >= 1 && time - since[t] >= 5000000) Flush(t); }

            /// <summary>Waits for the first key picture. Sound from before it is left out.</summary>
            public void Video(byte[] d, int n, long time, bool key) { lock (io) { if (ended || Error.Length > 0) return; if (first < 0) { if (!key) return; first = time; } if (sps == null || pps == null) Describe(d, 0, n, ref sps, ref pps); Put(0, time, m => Convert(d, 0, n, m), key); } }
            public void Sound(int track, byte[] d, int n, long time) { lock (io) { if (ended || Error.Length > 0 || first < 0 || time < first) return; Put(1 + track, time, m => m.Write(d, 0, n), false); } }

            /// <summary>Writes the index. False when there was nothing to keep.</summary>
            public bool Finish()
            {
                lock (io) { if (ended) return false; ended = true; for (int t = 0; t < held.Length; t++) Flush(t); } line.CompleteAdding(); writer.Join(30000); Forget(Path);
                if (video.Times.Count < 2 || sps == null || pps == null || Error.Length > 0 && video.Chunks.Count == 0) { f.Dispose(); return false; }
                using (f) { Moov(w, h, sps, pps, video, sounds.Where(s => s.Times.Count > 0).ToList()).To(f); f.Position = Ftyp.Length + 8; new Box().U32(pos - Ftyp.Length >> 32).U32(pos - Ftyp.Length & 0xFFFFFFFF).To(f); }
                return true;
            }
            public void Dispose() { lock (io) { if (ended) return; ended = true; } line.CompleteAdding(); writer.Join(2000); f.Dispose(); Forget(Path); }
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

        static Box Track(int id, int w, int h, int volume, long shownMs, int scale, long time, string kind, string name, Box media, Box table, long leadMs, bool oneOfMany = false, bool usual = true)
        {
            var t = new Box().Add("tkhd", Full(0, usual ? 3 : 2).Zero(8).U32(id).Zero(4).U32(shownMs).Zero(8).U16(0).U16(oneOfMany ? 1 : 0).U16(volume).Zero(2).Put(Matrix).U32((long)w << 16).U32((long)h << 16));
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
        static Box Sizes(List<int> s) { var b = Full(0, 0).U32(0).U32(s.Count); foreach (int x in s) b.U32(x); return b; }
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
                for (int i = 0; i < all.Count; i++) { var p = all[i]; Buffer.BlockCopy(buf, (int)p.Offset, data, to, p.Length); p.Offset = to; to += p.Length; all[i] = p; }
                return all;
            }
        }
        public long Oldest { get { lock (io) return q.Count > 0 ? q.Peek().Time : -1; } }
    }
}
