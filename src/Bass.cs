using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace Vivid
{
    public enum BassFor { Everything, Game, App }

    public sealed class BassSettings
    {
        public bool On { get; set; }
        /// <summary>How much louder the bass gets, in dB.</summary>
        public double Gain { get; set; } = 8;
        /// <summary>Where bass ends, in Hz.</summary>
        public int Freq { get; set; } = 100;
        public BassFor For { get; set; } public string App { get; set; } = "";
        /// <summary>Only while a game from your list runs.</summary>
        public bool Playing { get; set; }
        /// <summary>Stay with the built-in way even when Equalizer APO is there.</summary>
        public bool BuiltIn { get; set; }
        public bool EqOn { get; set; }
        /// <summary>dB for each of <see cref="Equalizer.Bands"/>.</summary>
        public double[] Eq { get; set; } = new double[Equalizer.Bands.Length];

        public const double Least = 3, Most = 15; public const int Low = 40, High = 200;
        static double Fit(double v, double a, double b, double usual) => double.IsNaN(v) || double.IsInfinity(v) ? usual : Math.Max(a, Math.Min(b, v));
        public void Sanitize()
        {
            Gain = Fit(Gain, Least, Most, 8); Freq = Math.Max(Low, Math.Min(High, Freq)); App = GameWatch.CleanName(App ?? ""); if (!Enum.IsDefined(typeof(BassFor), For) || For == BassFor.App && App.Length == 0) For = BassFor.Everything;
            var e = new double[Equalizer.Bands.Length]; for (int i = 0; i < e.Length; i++) e[i] = Eq != null && i < Eq.Length ? Fit(Eq[i], -12, 12, 0) : 0; Eq = e;
        }

        public static readonly (string name, double gain, int freq)[] Presets = { ("Soft", 5, 110), ("Punchy", 8, 130), ("Deep", 10, 70), ("Heavy", 13, 90) };
        public bool Is((string name, double gain, int freq) p) => Math.Abs(p.gain - Gain) < .1 && p.freq == Freq;
    }

    /// <summary>One second-order filter, with the usual textbook formulas.</summary>
    public struct Biquad
    {
        double b0, b1, b2, a1, a2, x, y; const double Rate = 48000;
        static Biquad Of(double b0, double b1, double b2, double a0, double a1, double a2) => new Biquad { b0 = b0 / a0, b1 = b1 / a0, b2 = b2 / a0, a1 = a1 / a0, a2 = a2 / a0 };
        public static Biquad LowPass(double f, double q = .7071) { double w = 2 * Math.PI * f / Rate, c = Math.Cos(w), k = Math.Sin(w) / (2 * q); return Of((1 - c) / 2, 1 - c, (1 - c) / 2, 1 + k, -2 * c, 1 - k); }
        public static Biquad HighPass(double f, double q = .7071) { double w = 2 * Math.PI * f / Rate, c = Math.Cos(w), k = Math.Sin(w) / (2 * q); return Of((1 + c) / 2, -(1 + c), (1 + c) / 2, 1 + k, -2 * c, 1 - k); }
        public static Biquad Peak(double f, double db, double q) { double a = Math.Pow(10, db / 40), w = 2 * Math.PI * f / Rate, c = Math.Cos(w), k = Math.Sin(w) / (2 * q); return Of(1 + k * a, -2 * c, 1 - k * a, 1 + k / a, -2 * c, 1 - k / a); }
        public static Biquad LowShelf(double f, double db, double q) { double a = Math.Pow(10, db / 40), w = 2 * Math.PI * f / Rate, c = Math.Cos(w), k = Math.Sin(w) / (2 * q), r = 2 * Math.Sqrt(a) * k; return Of(a * (a + 1 - (a - 1) * c + r), 2 * a * (a - 1 - (a + 1) * c), a * (a + 1 - (a - 1) * c - r), a + 1 + (a - 1) * c + r, -2 * (a - 1 + (a + 1) * c), a + 1 + (a - 1) * c - r); }
        public double Next(double v) { double o = b0 * v + x; x = b1 * v - a1 * o + y; y = b2 * v - a2 * o; return o; }
        /// <summary>The same shape, going on from what this one remembers.</summary>
        public Biquad From(Biquad was) { var b = this; b.x = was.x; b.y = was.y; return b; }
        /// <summary>How much it changes a tone, in dB.</summary>
        public double Db(double f)
        {
            double w = 2 * Math.PI * f / Rate, c = Math.Cos(w), s = Math.Sin(w), c2 = Math.Cos(2 * w), s2 = Math.Sin(2 * w); double nr = b0 + b1 * c + b2 * c2, ni = b1 * s + b2 * s2, dr = 1 + a1 * c + a2 * c2, di = a1 * s + a2 * s2;
            return 10 * Math.Log10(Math.Max(1e-20, (nr * nr + ni * ni) / (dr * dr + di * di)));
        }
    }

    /// <summary>What the sliders mean as filters, and as lines Equalizer APO reads.</summary>
    public static class Equalizer
    {
        public static readonly int[] Bands = { 31, 62, 125, 250, 500, 1000, 2000, 4000, 8000, 16000 };
        public const double Width = 1.41, Slope = .7;
        public static readonly (string name, double[] db)[] Presets =
        {
            ("Flat", new double[10]), ("Footsteps", new double[] { -6, -5, -3, -1, 0, 2, 5, 6, 3, 0 }), ("Voices", new double[] { -4, -3, -1, 1, 3, 4, 4, 2, 0, -1 }), ("Music", new double[] { 3, 3, 2, 0, -1, -1, 0, 2, 3, 3 }), ("Less harsh", new double[] { 0, 0, 0, 0, 0, 0, -1, -4, -4, -2 }),
        };
        static IEnumerable<Biquad> Filters(BassSettings s)
        {
            if (s.On) yield return Biquad.LowShelf(s.Freq, s.Gain, Slope); if (s.EqOn) for (int i = 0; i < Bands.Length; i++) if (Math.Abs(s.Eq[i]) >= .05) yield return Biquad.Peak(Bands[i], s.Eq[i], Width);
        }
        public static double Db(BassSettings s, double f) => Filters(s).Sum(x => x.Db(f));
        /// <summary>The loudest it gets anywhere. Everything is turned down by that much, or loud moments would crackle.</summary>
        public static double Loudest(BassSettings s) { var l = Filters(s).ToList(); double m = 0; for (double f = 3; f < 20000; f *= 1.06) m = Math.Max(m, l.Sum(x => x.Db(f))); return m; }
        static string N(double v) => v.ToString("0.0#", CultureInfo.InvariantCulture);
        public static string Lines(BassSettings s)
        {
            var b = new StringBuilder("# Written by " + AppInfo.Name + " (Sound page). Changes you make here are replaced.\r\n"); if (!s.On && !(s.EqOn && s.Eq.Any(e => Math.Abs(e) >= .05))) return b.ToString(); int n = 0;
            b.Append("Preamp: " + N(-Math.Ceiling(Loudest(s) * 10) / 10) + " dB\r\n"); if (s.On) b.Append("Filter " + ++n + ": ON LSC Fc " + s.Freq + " Hz Gain " + N(s.Gain) + " dB Q " + N(Slope) + "\r\n");
            if (s.EqOn) for (int i = 0; i < Bands.Length; i++) if (Math.Abs(s.Eq[i]) >= .05) b.Append("Filter " + ++n + ": ON PK Fc " + Bands[i] + " Hz Gain " + N(s.Eq[i]) + " dB Q " + N(Width) + "\r\n");
            return b.ToString();
        }
    }

    /// <summary>
    /// Equalizer APO, a free equalizer that runs inside Windows' own sound service. If you've installed it, the bass and
    /// the equalizer are written to a small file of ours that it reads.
    /// </summary>
    public sealed class EqualizerApo
    {
        public const string File = "batware.txt", Site = "https://sourceforge.net/projects/equalizerapo/"; string given; public void Demo(string folder) => given = folder; public EqualizerApo(string folder = null) { given = folder; }
        static string Reg(string name) { try { using (var b = Microsoft.Win32.RegistryKey.OpenBaseKey(Microsoft.Win32.RegistryHive.LocalMachine, Microsoft.Win32.RegistryView.Registry64)) using (var k = b.OpenSubKey(@"SOFTWARE\EqualizerAPO")) return k?.GetValue(name) as string ?? ""; } catch { return ""; } }
        public string Folder => given ?? Reg("ConfigPath"); public string Configurator { get { string p = Reg("InstallPath"); foreach (var n in new[] { "DeviceSelector.exe", "Configurator.exe" }) if (p.Length > 0 && System.IO.File.Exists(Path.Combine(p, n))) return Path.Combine(p, n); return ""; } }
        public bool Installed { get { string f = Folder; return f.Length > 0 && System.IO.File.Exists(Path.Combine(f, "config.txt")); } }

        /// <summary>Writes our file, and once a line in its main file that reads ours. Yours stays as it was otherwise.</summary>
        public void Put(string lines)
        {
            string dir = Folder, mine = Path.Combine(dir, File), main = Path.Combine(dir, "config.txt"); bool plain = !lines.Contains("Filter ");
            if (plain && !System.IO.File.Exists(mine)) return; if (!System.IO.File.Exists(mine) || System.IO.File.ReadAllText(mine) != lines) System.IO.File.WriteAllText(mine, lines, Encoding.ASCII); if (plain) return;
            var now = System.IO.File.ReadAllBytes(main); int bom = now.Length > 2 && now[0] == 0xEF && now[1] == 0xBB && now[2] == 0xBF ? 3 : 0; if (Encoding.ASCII.GetString(now, bom, now.Length - bom).Split('\n').Any(l => string.Equals(l.Trim(), "Include: " + File, StringComparison.OrdinalIgnoreCase))) return;
            // at the top, before anything that would limit it to one device or channel; the other bytes aren't touched
            var line = Encoding.ASCII.GetBytes("Include: " + File + "\r\n"); string temp = main + ".batware";
            System.IO.File.WriteAllBytes(temp, now.Take(bom).Concat(line).Concat(now.Skip(bom)).ToArray()); try { System.IO.File.Replace(temp, main, null); } finally { if (System.IO.File.Exists(temp)) System.IO.File.Delete(temp); }
        }
    }

    /// <summary>The bass out of a sound, made louder, never above what a speaker can take.</summary>
    public sealed class BassFilter
    {
        Biquad l1, l2, r1, r2; double freq, now;
        /// <summary>How loud the layer has to be so that both together are this much louder. They don't line up exactly, so they add up like two separate sounds.</summary>
        public static double Share(double db) => Math.Sqrt(Math.Pow(10, Math.Max(5, db) / 10) - 1);
        static double Soft(double v) { double a = Math.Abs(v); return a < .7 ? v : Math.Sign(v) * (.7 + .28 * Math.Tanh((a - .7) / .28)); }
        /// <summary>Stereo pairs, in place. Returns the loudest value.</summary>
        public double Run(float[] d, int pairs, double db, double f)
        {
            if (f != freq) { var lp = Biquad.LowPass(f * 1.15); var hp = Biquad.HighPass(24); l1 = lp.From(l1); r1 = lp.From(r1); l2 = hp.From(l2); r2 = hp.From(r2); freq = f; }
            double to = Share(db), top = 0;
            for (int i = 0; i < pairs; i++)
            {
                now += (to - now) * .0008; double a = Soft(l2.Next(l1.Next(d[i * 2])) * now), b = Soft(r2.Next(r1.Next(d[i * 2 + 1])) * now); d[i * 2] = (float)a; d[i * 2 + 1] = (float)b; top = Math.Max(top, Math.Max(Math.Abs(a), Math.Abs(b)));
            }
            return top;
        }
    }

    /// <summary>
    /// The built-in bass boost: listens to what Windows plays, keeps the low part and plays that on top. Needs nothing
    /// installed, and programs aren't opened or touched. It sleeps while nothing plays.
    /// </summary>
    public sealed unsafe class BassLayer : IDisposable
    {
        [ComImport, Guid("F294ACFC-3146-4483-A7BF-ADDCA7C260E2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IRender { [PreserveSig] int Get(uint n, out IntPtr p); [PreserveSig] int Release(uint n, uint flags); }
        [DllImport("avrt.dll", CharSet = CharSet.Unicode)] static extern IntPtr AvSetMmThreadCharacteristicsW(string task, ref uint index);
        const int Rate = 48000, Room = Rate; readonly int program; readonly bool others; readonly Thread thread; volatile bool stop; readonly AutoResetEvent heard = new AutoResetEvent(false), wanted = new AutoResetEvent(false);
        double gain, freq; public double Gain { get => Volatile.Read(ref gain); set => Volatile.Write(ref gain, value); } public double Freq { get => Volatile.Read(ref freq); set => Volatile.Write(ref freq, value); }
        /// <summary>Why it isn't working, or empty.</summary>
        public volatile string Error = ""; public volatile bool Running, Playing; volatile float level; public double Level => level;
        /// <summary>Tests put their own sound in here: fills pairs, returns how many.</summary>
        internal static Func<float[], int> Pretend;

        /// <summary>"others": everything but that program (us, so the layer never hears itself). Otherwise only that program.</summary>
        public BassLayer(int program, bool others, double gain, double freq) { this.program = program; this.others = others; Gain = gain; Freq = freq; thread = new Thread(Run) { IsBackground = true, Name = "Batware bass", Priority = ThreadPriority.Highest }; thread.Start(); }

        ClipSound.IClient ic, oc; ClipSound.ICapture cap; IRender ren; uint buffer; string device = "";
        readonly float[] ring = new float[Room * 2]; int from, held; float[] part = new float[0]; readonly BassFilter filter = new BassFilter();
        static void Free<T>(ref T o) where T : class { if (o != null && Marshal.IsComObject(o)) Marshal.ReleaseComObject(o); o = null; }
        static void Check(int hr, string what) { if (hr < 0) throw new COMException(what + " 0x" + hr.ToString("X8"), hr); }
        static void Format(byte* f) { *(ushort*)f = 3; *(ushort*)(f + 2) = 2; *(uint*)(f + 4) = Rate; *(uint*)(f + 8) = Rate * 8; *(ushort*)(f + 12) = 8; *(ushort*)(f + 14) = 32; *(ushort*)(f + 16) = 0; }

        void OpenIn()
        {
            if (Pretend != null) return; ic = ClipSound.OpenProgram(program, others, out string why); if (ic == null) throw new NotSupportedException(why); var f = stackalloc byte[18]; Format(f);
            Check(ic.Initialize(0, 0x88060000, 1000000, 0, f, IntPtr.Zero), "listening"); Check(ic.Event(heard.SafeWaitHandle.DangerousGetHandle()), "listening"); var id = typeof(ClipSound.ICapture).GUID; Check(ic.Service(ref id, out object o), "listening"); cap = (ClipSound.ICapture)o; Check(ic.Start(), "listening");
        }
        void OpenOut()
        {
            var d = ClipSound.Speakers(); if (d == null) throw new InvalidOperationException("no speakers or headset"); object o;
            try { d.Id(out device); var id = typeof(ClipSound.IClient).GUID; Check(d.Activate(ref id, 23, IntPtr.Zero, out o), "playing"); } finally { Marshal.ReleaseComObject(d); }
            oc = (ClipSound.IClient)o; var f = stackalloc byte[18]; Format(f); Check(oc.Initialize(0, 0x88040000, 0, 0, f, IntPtr.Zero), "playing"); Check(oc.Event(wanted.SafeWaitHandle.DangerousGetHandle()), "playing"); Check(oc.BufferSize(out buffer), "playing"); var r = typeof(IRender).GUID; Check(oc.Service(ref r, out o), "playing"); ren = (IRender)o;
        }
        void CloseOut() { try { oc?.Stop(); } catch { } Free(ref ren); Free(ref oc); Playing = false; held = 0; level = 0; }
        void Close() { CloseOut(); try { ic?.Stop(); } catch { } Free(ref cap); Free(ref ic); Running = false; }

        void Take(int n)
        {
            double top = filter.Run(part, n, Gain, Freq); level = (float)Math.Max(top, level * .9);
            for (int i = 0; i < n; i++) { if (held == Room) break; int k = (from + held++) % Room * 2; ring[k] = part[i * 2]; ring[k + 1] = part[i * 2 + 1]; }
        }
        /// <summary>Takes in what was played since. Returns whether any of it could be heard.</summary>
        bool Listen()
        {
            bool loud = false; if (Pretend != null) { if (part.Length < 9600) part = new float[9600]; int n = Pretend(part); if (n > 0) { for (int i = 0; i < n * 2; i++) if (Math.Abs(part[i]) > 1e-4) loud = true; Take(n); } return loud; }
            while (true)
            {
                Check(cap.Next(out uint n), "listening"); if (n == 0) return loud; int hr = cap.Get(out IntPtr p, out n, out uint flags, out _, out _); Check(hr, "listening"); if (hr != 0) return loud;
                if (part.Length < n * 2) part = new float[n * 2]; if ((flags & 2) != 0) Array.Clear(part, 0, (int)n * 2); else { Marshal.Copy(p, part, 0, (int)n * 2); for (int i = 0; i < n * 2 && !loud; i++) loud = Math.Abs(part[i]) > 1e-4; }
                cap.Release(n); Take((int)n);
            }
        }
        void Play()
        {
            Check(oc.Padding(out uint waiting), "playing"); int most = Rate * 45 / 1000 - (int)waiting; if (held > most && held > 480) { int skip = held - Math.Max(480, most); from = (from + skip) % Room; held -= skip; } // the two clocks drift: never fall behind
            int n = Math.Min(held, (int)(buffer - waiting)); if (n <= 0) return; Check(ren.Get((uint)n, out IntPtr p), "playing"); var o = (float*)p;
            for (int i = 0; i < n; i++) { int k = from * 2; o[i * 2] = ring[k]; o[i * 2 + 1] = ring[k + 1]; from = (from + 1) % Room; } held -= n; Check(ren.Release((uint)n, 0), "playing");
        }

        void Run()
        {
            try { uint i = 0; AvSetMmThreadCharacteristicsW("Pro Audio", ref i); } catch { }
            var on = new WaitHandle[] { heard, wanted }; var clock = Stopwatch.StartNew(); double quiet = 0, look = 0;
            while (!stop)
            {
                try
                {
                    if (!Running) { OpenIn(); Running = true; Error = ""; quiet = clock.Elapsed.TotalSeconds; }
                    WaitHandle.WaitAny(on, Pretend != null ? 5 : 100); double t = clock.Elapsed.TotalSeconds;
                    if (Listen()) { quiet = t; if (oc == null) { OpenOut(); held = Math.Min(held, Rate / 100); Play(); Check(oc.Start(), "playing"); Playing = true; look = t; } }
                    else if (oc != null && t - quiet > 4) CloseOut(); // nothing plays: let the sound card and the PC sleep
                    if (oc == null) { held = 0; continue; }
                    Play(); if (t - look > 2) { look = t; var d = ClipSound.Speakers(); string id = ""; d?.Id(out id); if (d != null) Marshal.ReleaseComObject(d); if (id != device) CloseOut(); } // another headset
                }
                catch (Exception ex)
                {
                    Close(); if (Error != ex.Message) { Error = ex.Message; Program.Log(new InvalidOperationException("bass: " + ex.Message), quiet: true); } if (ex is NotSupportedException) return; for (int i = 0; i < 20 && !stop; i++) Thread.Sleep(100);
                }
            }
            Close();
        }
        public void Dispose() { stop = true; wanted.Set(); thread.Join(1500); }
    }

    /// <summary>Decides when there's more bass and which way it's made.</summary>
    public sealed class BassBoost : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)] struct Basic { public IntPtr A, Peb, B, C, Id, Parent; }
        [DllImport("ntdll.dll")] static extern int NtQueryInformationProcess(IntPtr p, int what, ref Basic b, int size, out int got);
        /// <summary>We were started by that program, so its sound includes ours.</summary>
        static bool AboveUs(int id) { try { int at = Process.GetCurrentProcess().Id; for (int i = 0; i < 12 && at > 4; i++) { if (at == id) return true; using (var p = Process.GetProcessById(at)) { var b = new Basic(); if (NtQueryInformationProcess(p.Handle, 0, ref b, Marshal.SizeOf(b), out _) != 0) return false; at = (int)b.Parent; } } } catch { } return false; }
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint id);

        readonly AppController ctl; public readonly EqualizerApo Apo; BassLayer layer; string layerFor = ""; string wrote; readonly System.Windows.Forms.Timer soon = new System.Windows.Forms.Timer { Interval = 120 }, check = new System.Windows.Forms.Timer { Interval = 3000 }; int game; string gameName = "";
        BassSettings S => ctl.Settings.Bass; bool installed; string trouble = "";
        public BassBoost(AppController c, EqualizerApo apo) { ctl = c; Apo = apo; installed = apo.Installed; soon.Tick += (s, e) => { soon.Stop(); Sync(); }; check.Tick += (s, e) => Sync(); }

        public bool HasApo => installed;
        /// <summary>Equalizer APO does the work.</summary>
        public bool ByApo => installed && !S.BuiltIn;
        public BassLayer Layer => layer;
        /// <summary>Wanted right now: switched on, or by the game that runs.</summary>
        public bool Wanted { get { bool runs = ctl.Runs.Running.Length > 0; var g = runs ? ctl.Runs.Setup?.Bass ?? GameChoice.Keep : GameChoice.Keep; return g != GameChoice.Keep ? g == GameChoice.On : S.On && (runs || !S.Playing); } }
        public string Trouble => trouble.Length > 0 ? trouble : !ByApo && layer != null ? layer.Error : "";
        /// <summary>You can hear it, if something plays.</summary>
        public bool Working => Wanted && Trouble.Length == 0 && (ByApo || layer != null && layer.Running);
        public void Look() { bool now = Apo.Installed; if (now != installed) { installed = now; wrote = null; Sync(); } }

        public void Toggle(bool on) { S.On = on; Sync(); ctl.SaveSoon(); ctl.RaiseChanged(); }
        /// <summary>A slider moved: at once for the built-in one, a moment later for the file.</summary>
        public void Edited() { if (layer != null) { layer.Gain = S.Gain; layer.Freq = S.Freq; } soon.Stop(); soon.Start(); ctl.SaveSoon(); }

        int Target()
        {
            if (S.For == BassFor.Game)
            {
                if (ctl.GameInFront && Native.IsWindows) { GetWindowThreadProcessId(ctl.Games.FrontWindow, out uint id); if (id != 0) { game = (int)id; gameName = ctl.Games.Front; } }
                if (game != 0 && !string.Equals(gameName, ctl.Runs.Running, StringComparison.OrdinalIgnoreCase)) game = 0; return game;
            }
            return S.For == BassFor.App ? ClipSound.FirstOf(S.App) : 0;
        }

        /// <summary>A setting, the game or the program in front changed.</summary>
        public void Sync()
        {
            bool on = Wanted; File(on);
            if (!Native.IsWindows) return; bool mine = on && !ByApo; if (!mine) { Drop(); check.Stop(); return; }
            int id = S.For == BassFor.Everything ? Process.GetCurrentProcess().Id : Target(); check.Enabled = S.For != BassFor.Everything; if (id == 0) { Drop(); return; }
            if (S.For != BassFor.Everything && AboveUs(id)) { trouble = "that program started " + AppInfo.Name + ", so it would hear itself"; Drop(); return; }
            string f = S.For + "|" + id; if (layer != null && f == layerFor) { layer.Gain = S.Gain; layer.Freq = S.Freq; return; }
            Drop(); layerFor = f; layer = new BassLayer(id, S.For == BassFor.Everything, S.Gain, S.Freq);
        }
        void Drop() { var l = layer; layer = null; layerFor = ""; if (l != null) ThreadPool.QueueUserWorkItem(_ => l.Dispose()); }

        void File(bool on, bool end = false)
        {
            trouble = ""; if (!installed) return; var s = new BassSettings { On = on && !S.BuiltIn && !end, Gain = S.Gain, Freq = S.Freq, EqOn = S.EqOn && !end && !S.BuiltIn && (ctl.Runs.Running.Length > 0 || !S.Playing), Eq = S.Eq }; string t = Equalizer.Lines(s); if (t == wrote) return;
            try { Apo.Put(t); wrote = t; } catch (Exception ex) { trouble = ex is UnauthorizedAccessException ? "Windows doesn't let " + AppInfo.Name + " write to Equalizer APO's folder" : "Equalizer APO's settings couldn't be written"; Program.Log(ex, quiet: true); }
        }

        /// <summary>Everything sounds like before.</summary>
        public void Dispose() { soon.Dispose(); check.Dispose(); layer?.Dispose(); layer = null; File(false, end: true); }
    }
}
