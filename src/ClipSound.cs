using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace Vivid
{
    /// <summary>Shuts the microphone while you don't talk: open at once, closed a moment after the last word, never with a click.</summary>
    public sealed class NoiseGate
    {
        /// <summary>Loudness that counts as talking, 0–1. About -42 dB.</summary>
        public double Level = .008; public int Rate = 48000; double open; int quiet = int.MaxValue / 2;
        /// <summary>Stereo pairs, changed in place.</summary>
        public void Run(short[] d, int pairs)
        {
            const int Block = 240; // 5 ms
            for (int at = 0; at < pairs; at += Block)
            {
                int n = Math.Min(Block, pairs - at); double sum = 0; for (int i = at * 2; i < (at + n) * 2; i++) sum += d[i] * (double)d[i]; bool talk = Math.Sqrt(sum / (n * 2)) / 32768 > Level; quiet = talk ? 0 : Math.Min(int.MaxValue / 2, quiet + n);
                double to = quiet < Rate * .3 ? 1 : 0, step = to > open ? 1 / (Rate * .004) : -1 / (Rate * .12);
                for (int i = at; i < at + n; i++) { open = to > open ? Math.Min(to, open + step) : to < open ? Math.Max(to, open + step) : open; d[i * 2] = (short)(d[i * 2] * open); d[i * 2 + 1] = (short)(d[i * 2 + 1] * open); }
            }
        }
    }

    /// <summary>
    /// The sound for clips, on one time line and compressed: everything together, and if you want the game, voice chat,
    /// other apps and your microphone each on a track of its own. Windows' sound service hands over what one program
    /// plays; the program itself isn't opened or touched.
    /// </summary>
    public sealed unsafe class ClipSound : IDisposable
    {
        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class Enumerator { }
        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IDevices { [PreserveSig] int List(int flow, int mask, out IntPtr l); [PreserveSig] int Default(int flow, int role, out IDevice d); }
        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] internal interface IDevice { [PreserveSig] int Activate(ref Guid id, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o); [PreserveSig] int Props(int a, out IntPtr p); [PreserveSig] int Id([MarshalAs(UnmanagedType.LPWStr)] out string id); }
        [ComImport, Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        internal interface IClient
        {
            [PreserveSig] int Initialize(int mode, uint flags, long length, long period, byte* format, IntPtr session); [PreserveSig] int BufferSize(out uint n); [PreserveSig] int Latency(out long l); [PreserveSig] int Padding(out uint n);
            [PreserveSig] int Supported(int mode, IntPtr f, IntPtr c); [PreserveSig] int MixFormat(out IntPtr f); [PreserveSig] int Period(out long a, out long b); [PreserveSig] int Start(); [PreserveSig] int Stop(); [PreserveSig] int Reset(); [PreserveSig] int Event(IntPtr h); [PreserveSig] int Service(ref Guid id, [MarshalAs(UnmanagedType.IUnknown)] out object o);
        }
        [ComImport, Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] internal interface ICapture { [PreserveSig] int Get(out IntPtr d, out uint n, out uint flags, out long pos, out long qpc); [PreserveSig] int Release(uint n); [PreserveSig] int Next(out uint n); }

        // one program's sound (Windows 10 from 2020, and 11)
        [ComImport, Guid("72A22D78-CDE4-431D-B8CC-843A71199B6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IOpening { [PreserveSig] int Result(out int hr, [MarshalAs(UnmanagedType.IUnknown)] out object o); }
        [ComImport, Guid("41D949AB-9862-444A-80F6-C261334DA5EB"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IOpened { void Completed(IOpening op); }
        [ComImport, Guid("94EA2B94-E9CC-49E0-C0FF-EE64CA8F5B90"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IAnyThread { }
        sealed class Opened : IOpened, IAnyThread { public readonly ManualResetEvent Done = new ManualResetEvent(false); public void Completed(IOpening op) => Done.Set(); }
        [DllImport("mmdevapi.dll", CharSet = CharSet.Unicode, ExactSpelling = true)] static extern int ActivateAudioInterfaceAsync(string path, ref Guid id, byte* how, IOpened done, out IOpening op);

        /// <summary>What one program and everything it started plays, or everything except that. Null when this Windows can't; not started yet.</summary>
        internal static IClient OpenProgram(int program, bool others, out string why)
        {
            why = "this Windows can't separate programs"; var id = typeof(IClient).GUID;
            var a = stackalloc int[3]; a[0] = 1; a[1] = program; a[2] = others ? 1 : 0; var v = stackalloc byte[24]; for (int i = 0; i < 24; i++) v[i] = 0; *(ushort*)v = 65; *(uint*)(v + 8) = 12; *(int**)(v + 16) = a;
            var done = new Opened();
            try { if (ActivateAudioInterfaceAsync("VAD\\Process_Loopback", ref id, v, done, out var op) < 0) return null; if (!done.Done.WaitOne(3000)) { why = "Windows' sound took too long"; return null; } int r = op.Result(out int hr, out object o); Marshal.ReleaseComObject(op); return r < 0 || hr < 0 ? null : o as IClient; }
            catch (EntryPointNotFoundException) { return null; }
        }
        internal static IDevice Speakers() => Source.Default(false);
        internal static IDevice Microphone() => Source.Default(true);
        /// <summary>The first process of a program: the others hang below it. 0 when it isn't running.</summary>
        internal static int FirstOf(string program)
        {
            int best = 0; DateTime when = DateTime.MaxValue; foreach (var p in Process.GetProcessesByName(program)) using (p) try { if (p.StartTime < when) { when = p.StartTime; best = p.Id; } } catch { }
            return best;
        }

        const int Rate = 48000, Len = Rate * 2; // two seconds to put things in place

        /// <summary>One track of the clip.</summary>
        public sealed class Track { public string Name; internal readonly int[] Mix = new int[Len * 2]; internal MediaWriter Writer; /// <summary>Something could be recorded for it.</summary>
            public volatile bool Open; }

        enum What { Pc, Mic, Game, Others, Voice }
        internal static readonly string[] VoiceApps = { "Discord", "DiscordPTB", "DiscordCanary", "ts3client_win64", "TeamSpeak", "Guilded" };

        sealed class Source
        {
            public What Is; public double Gain = 1; public int Game; public readonly List<Track> To = new List<Track>(); public NoiseGate Gate; public string Id = "", Error = ""; short[] pcm = new short[0];
            IClient c; ICapture cap; long next = -1, retry, look; int program; readonly AutoResetEvent ready = new AutoResetEvent(false);
            bool One => Is >= What.Game;
            void Close() { try { c?.Stop(); } catch { } if (cap != null) Marshal.ReleaseComObject(cap); if (c != null) Marshal.ReleaseComObject(c); c = null; cap = null; next = -1; }
            public void Dispose() => Close();
            internal static IDevice Default(bool mic) { object e = new Enumerator(); try { return ((IDevices)e).Default(mic ? 1 : 0, mic ? 2 : 0, out var d) == 0 ? d : null; } finally { Marshal.ReleaseComObject(e); } }

            static bool Alive(int id) { try { using (var p = Process.GetProcessById(id)) return true; } catch { return false; } }
            /// <summary>The first of its processes: the others hang below it.</summary>
            static int VoiceApp()
            {
                foreach (var n in VoiceApps) { int id = FirstOf(n); if (id != 0) return id; }
                return 0;
            }

            void Open()
            {
                object o; int hr; var id = typeof(IClient).GUID;
                if (One)
                {
                    program = Is == What.Voice ? VoiceApp() : Game; if (program == 0) { Error = Is == What.Voice ? "" : "no game"; return; }
                    c = OpenProgram(program, Is == What.Others, out string why); if (c == null) { Error = why; return; }
                }
                else
                {
                    var d = Default(Is == What.Mic); if (d == null) { Error = Is == What.Mic ? "no microphone" : "no speakers"; return; }
                    try { d.Id(out Id); hr = d.Activate(ref id, 23, IntPtr.Zero, out o); if (hr < 0) { Error = "sound 0x" + hr.ToString("X8"); return; } c = (IClient)o; } finally { Marshal.ReleaseComObject(d); }
                }
                var f = stackalloc byte[18]; *(ushort*)f = 1; *(ushort*)(f + 2) = 2; *(uint*)(f + 4) = Rate; *(uint*)(f + 8) = Rate * 4; *(ushort*)(f + 12) = 4; *(ushort*)(f + 14) = 16; *(ushort*)(f + 16) = 0;
                hr = c.Initialize(0, 0x88000000 | (Is == What.Mic ? 0u : 0x20000) | (One ? 0x40000u : 0), One ? 2000000 : 10000000, 0, f, IntPtr.Zero); // Windows converts whatever the device uses
                if (hr >= 0 && One) hr = c.Event(ready.SafeWaitHandle.DangerousGetHandle());
                if (hr >= 0) { id = typeof(ICapture).GUID; hr = c.Service(ref id, out o); if (hr >= 0) { cap = (ICapture)o; hr = c.Start(); } }
                if (hr < 0) { Error = "sound 0x" + hr.ToString("X8"); Close(); } else { Error = ""; foreach (var t in To) t.Open = true; }
            }

            public void Read(ClipSound to)
            {
                long now = ClipEngine.Now;
                if (now - look > 20000000)
                {
                    look = now;
                    if (c != null) if (One) { if (!Alive(program)) Close(); } else { var d = Default(Is == What.Mic); string id = ""; d?.Id(out id); if (d != null) Marshal.ReleaseComObject(d); if (id != Id) Close(); } // another headset
                }
                if (c == null) { if (now < retry) return; retry = now + (One ? 50000000 : 10000000); Open(); if (c == null) return; }
                while (true)
                {
                    int hr = cap.Next(out uint n); if (hr < 0) { Close(); return; } if (n == 0) return;
                    hr = cap.Get(out IntPtr p, out n, out uint flags, out _, out long qpc); if (hr < 0) { Close(); return; } if (hr != 0) return;
                    if (to.Muted) next = -1;
                    else
                    {
                        long at = to.At((flags & 4) != 0 || Math.Abs(now - qpc) > 10000000 ? now - n * 10000000L / Rate : qpc); if (next < 0 || Math.Abs(at - next) > Rate / 33) next = at; // more than 30 ms off: silence in between, or another clock
                        if (pcm.Length < n * 2) pcm = new short[n * 2]; if ((flags & 2) != 0) Array.Clear(pcm, 0, (int)n * 2); else Marshal.Copy(p, pcm, 0, (int)n * 2);
                        Gate?.Run(pcm, (int)n); if ((flags & 2) == 0) foreach (var t in To) to.Put(t, pcm, next, (int)n, Gain); next += n;
                    }
                    cap.Release(n);
                }
            }
        }

        readonly List<Source> from = new List<Source>(); readonly List<Track> tracks = new List<Track>(); readonly Func<long, long> line; readonly Action<int, byte[], int, long> got; readonly Thread thread; volatile bool stop; long done = -1;
        public volatile bool Muted; string writerError = "";
        public string Error => writerError.Length > 0 ? writerError : from.FirstOrDefault(s => s.Error.Length > 0)?.Error ?? "";
        public List<string> Names => tracks.Select(t => t.Name).ToList();
        /// <summary>The tracks that got something to record from.</summary>
        public IEnumerable<Track> Heard => tracks.Where(t => t.Open);

        public static bool Any(ClipJob j) => j.Sound || j.Mic || j.OnlyGame || j.OnlyVoice || j.OnlyOthers || j.OnlyMic;
        /// <summary>The names of the tracks a job makes, in order. The first is what players and Discord play.</summary>
        public static List<string> NamesFor(ClipJob j)
        {
            var l = new List<string>(); if (!Any(j)) return l; l.Add("Everything"); if (j.OnlyGame) l.Add("Game"); if (j.OnlyVoice) l.Add("Voice chat"); if (j.OnlyOthers) l.Add("Other apps"); if (j.OnlyMic) l.Add("Microphone"); return l;
        }

        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint id);

        public ClipSound(ClipJob j, Func<long, long> line, Action<int, byte[], int, long> got)
        {
            this.line = line; this.got = got; foreach (var n in NamesFor(j)) tracks.Add(new Track { Name = n }); Track T(string n) => tracks.First(t => t.Name == n); uint game = 0; if (j.Window != IntPtr.Zero && Native.IsWindows) GetWindowThreadProcessId(j.Window, out game);
            void Add(What w, double gain, params Track[] to) { var s = new Source { Is = w, Gain = gain, Game = (int)game }; s.To.AddRange(to.Where(t => t != null)); if (w == What.Mic && j.Gate) s.Gate = new NoiseGate(); if (s.To.Count > 0) from.Add(s); }
            Add(What.Pc, j.SoundGain, j.Sound ? tracks[0] : null); Add(What.Mic, j.MicGain, j.Mic ? tracks[0] : null, j.OnlyMic ? T("Microphone") : null);
            if (j.OnlyGame) Add(What.Game, j.SoundGain, T("Game")); if (j.OnlyVoice) Add(What.Voice, j.SoundGain, T("Voice chat")); if (j.OnlyOthers) Add(What.Others, j.SoundGain, T("Other apps"));
            thread = new Thread(Run) { IsBackground = true, Name = "Batware clip sound", Priority = ThreadPriority.AboveNormal }; thread.Start();
        }
        long At(long t) => line(t) * Rate / 10000000;
        void Put(Track t, short[] p, long at, int n, double gain)
        {
            var mix = t.Mix; if (Math.Abs(gain - 1) < .005) { for (int i = 0; i < n; i++, at++) if (at >= done && at < done + Len) { int k = (int)(at % Len) * 2; mix[k] += p[i * 2]; mix[k + 1] += p[i * 2 + 1]; } return; }
            int g = (int)(gain * 1024); for (int i = 0; i < n; i++, at++) if (at >= done && at < done + Len) { int k = (int)(at % Len) * 2; mix[k] += p[i * 2] * g >> 10; mix[k + 1] += p[i * 2 + 1] * g >> 10; }
        }

        void Run()
        {
            try
            {
                for (int i = 0; i < tracks.Count; i++) { int n = i; tracks[i].Writer = MediaWriter.Sound((d, len, t, dur) => got(n, d, len, t)); }
                while (!stop)
                {
                    long head = At(ClipEngine.Now); if (done < 0) done = Math.Max(0, head);
                    foreach (var s in from) s.Read(this);
                    // everything up to 80 ms ago is complete
                    if (!Muted) for (head = At(ClipEngine.Now) - Rate * 8 / 100; done + 1024 <= head; done += 1024)
                        foreach (var t in tracks)
                        {
                            if (!t.Open) continue; var mix = t.Mix; IntPtr b = MediaWriter.Memory(4096, out byte* p); var o = (short*)p;
                            for (int i = 0; i < 1024; i++) { int k = (int)((done + i) % Len) * 2; o[i * 2] = Clip(mix[k]); o[i * 2 + 1] = Clip(mix[k + 1]); mix[k] = mix[k + 1] = 0; }
                            MediaWriter.Filled(b, 4096); try { t.Writer.Write(b, done * 10000000 / Rate, 1024 * 10000000L / Rate); } finally { Marshal.Release(b); }
                        }
                    Thread.Sleep(10);
                }
            }
            catch (Exception ex) { writerError = ex.Message; Program.Log(ex, quiet: true); }
            finally { foreach (var s in from) try { s.Dispose(); } catch { } foreach (var t in tracks) t.Writer?.Dispose(); }
        }
        static short Clip(int v) => (short)Math.Max(-32768, Math.Min(32767, v));
        public void Dispose() { stop = true; thread.Join(2000); }
    }
}
