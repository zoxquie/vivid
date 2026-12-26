using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Threading;
using System.Windows.Forms;

namespace Vivid
{
    public sealed class StatsSettings
    {
        public bool On { get; set; }
        /// <summary>It has been switched on at least once; until then its key is left free.</summary>
        public bool Used { get; set; }
        public bool OnlyInGame { get; set; } = true;
        /// <summary>What to show, in <see cref="StatKind"/> order.</summary>
        public List<string> Show { get; set; } = new List<string>(Usual);
        public static readonly string[] Usual = { "Fps", "Low", "Ping", "Cpu", "Gpu", "GpuTemp", "Memory" };
        /// <summary>0 top left, 1 top right, 2 bottom left, 3 bottom right.</summary>
        public int Corner { get; set; } = 1;
        /// <summary>From before 4.0, when there were only two shapes.</summary>
        public bool Line { get; set; }
        public static readonly string[] Styles = { "Panel", "Bar", "Tiles", "Plain" };
        public int Style { get; set; }
        /// <summary>The FPS of the last minute as a line.</summary>
        public bool Graph { get; set; } = true;
        /// <summary>Names next to the numbers.</summary>
        public bool Names { get; set; } = true;
        /// <summary>Color for the graph and bars: -1 follows the theme.</summary>
        public int Tint { get; set; } = -1;
        /// <summary>Distance from the corner.</summary>
        public int GapX { get; set; } = 14;
        public int GapY { get; set; } = 14;
        public int Size { get; set; } = 100;
        /// <summary>How solid the background is, 0–100.</summary>
        public int Back { get; set; } = 65;
        /// <summary>Numbers turn amber and red when they're bad.</summary>
        public bool Colors { get; set; } = true;
        public Hotkey ToggleKey { get; set; } = new Hotkey(Keys.S, Native.MOD_CONTROL | Native.MOD_ALT);
        /// <summary>A Rust server's address to measure ping to, or empty for the internet in general.</summary>

        public StatsSettings With(int size) { var s = (StatsSettings)MemberwiseClone(); s.Size = size; return s; }
        public void Sanitize()
        {
            Show = (Show ?? new List<string>()).Where(s => Enum.TryParse(s, out StatKind _)).Distinct().ToList();
            Corner = Math.Max(0, Math.Min(3, Corner)); Size = Math.Max(70, Math.Min(200, Size)); Back = Math.Max(0, Math.Min(100, Back));
            if (Line) { Style = 1; Line = false; }
            Style = Math.Max(0, Math.Min(Styles.Length - 1, Style)); GapX = Math.Max(0, Math.Min(600, GapX)); GapY = Math.Max(0, Math.Min(600, GapY)); if (Tint >= 0) Tint &= 0xFFFFFF; else Tint = -1;
            ToggleKey = ToggleKey ?? new Hotkey();
        }
        public bool Shows(StatKind k) => Show.Contains(k.ToString());
    }

    public enum StatKind { Fps, Low, FrameTime, Ping, Cpu, Gpu, GpuTemp, Memory, Net, Session, Clock }

    /// <summary>One set of readings. Anything unknown is negative.</summary>
    public sealed class StatValues
    {
        public double Fps = -1, Cpu = -1, Gpu = -1, GpuTemp = -1, Memory = -1, Ping = -1, Low = -1, Down = -1;
        /// <summary>FPS over the last minute, oldest first.</summary>
        public float[] Line = new float[0];
        public TimeSpan Session = TimeSpan.MinValue;
        public DateTime Clock = DateTime.Now;

        public static string NameOf(StatKind k) { switch (k) { case StatKind.GpuTemp: return "GPU temperature"; case StatKind.Memory: return "Memory"; case StatKind.Session: return "Time played"; case StatKind.Clock: return "Clock"; case StatKind.Ping: return "Ping"; case StatKind.Low: return "1% low"; case StatKind.FrameTime: return "Frame time"; case StatKind.Net: return "Download"; default: return k.ToString().ToUpperInvariant(); } }
        public static string ShortOf(StatKind k) { switch (k) { case StatKind.GpuTemp: return "TEMP"; case StatKind.Memory: return "MEM"; case StatKind.Session: return "TIME"; case StatKind.Low: return "1% LOW"; case StatKind.FrameTime: return "FRAME"; case StatKind.Net: return "NET"; default: return k.ToString().ToUpperInvariant(); } }

        public string Text(StatKind k)
        {
            string P(double v) => v < 0 ? "–" : Math.Round(v * 100) + "%";
            switch (k)
            {
                case StatKind.Fps: return Fps < 0 ? "–" : Math.Round(Fps).ToString();
                case StatKind.Low: return Low < 0 ? "–" : Math.Round(Low).ToString();
                case StatKind.FrameTime: return Fps <= 0 ? "–" : (1000 / Fps).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " ms";
                case StatKind.Net: return Down < 0 ? "–" : Down < 1e6 ? Math.Round(Down / 1e3) + " KB/s" : (Down / 1e6).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " MB/s";
                case StatKind.Ping: return Ping < 0 ? "–" : Math.Round(Ping) + " ms";
                case StatKind.Cpu: return P(Cpu);
                case StatKind.Gpu: return P(Gpu);
                case StatKind.Memory: return P(Memory);
                case StatKind.GpuTemp: return GpuTemp < 0 ? "–" : Math.Round(GpuTemp) + "°C";
                case StatKind.Session: return Session < TimeSpan.Zero ? "–" : (int)Session.TotalHours + ":" + Session.Minutes.ToString("00");
                default: return Clock.ToShortTimeString();
            }
        }

        /// <summary>0–1 for the ones that have a top, otherwise -1.</summary>
        public double Share(StatKind k) { switch (k) { case StatKind.Cpu: return Cpu; case StatKind.Gpu: return Gpu; case StatKind.Memory: return Memory; case StatKind.GpuTemp: return GpuTemp < 0 ? -1 : Math.Min(1, GpuTemp / 95); default: return -1; } }

        /// <summary>0 fine, 1 worth a look, 2 bad.</summary>
        public int Level(StatKind k)
        {
            int Up(double v, double warn, double bad) => v >= bad ? 2 : v >= warn ? 1 : 0;
            switch (k)
            {
                case StatKind.Fps: return Fps < 0 ? 0 : Fps < 40 ? 2 : Fps < 60 ? 1 : 0;
                case StatKind.Ping: return Up(Ping, 80, 150);
                case StatKind.Cpu: return Up(Cpu, 0.85, 0.96);
                case StatKind.GpuTemp: return Up(GpuTemp, 80, 88);
                case StatKind.Memory: return Up(Memory, 0.85, 0.94);
                default: return 0; // a busy GPU is what you want
            }
        }
    }

    /// <summary>Reads the graphics card: NVIDIA's own driver first, Windows' counters for any other card.</summary>
    public sealed class GpuMeter : IDisposable
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Ansi)] static extern IntPtr LoadLibrary(string n);
        [DllImport("kernel32.dll", CharSet = CharSet.Ansi)] static extern IntPtr GetProcAddress(IntPtr l, string n);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate IntPtr Query(uint id);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Init();
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int EnumGpus([Out] IntPtr[] h, out int n);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Read(IntPtr gpu, IntPtr data);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int ReadAt(IntPtr gpu, int sensor, IntPtr data);

        [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern uint PdhOpenQuery(string src, IntPtr user, out IntPtr q);
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern uint PdhAddEnglishCounter(IntPtr q, string path, IntPtr user, out IntPtr c);
        [DllImport("pdh.dll")] static extern uint PdhCollectQueryData(IntPtr q);
        [DllImport("pdh.dll")] static extern uint PdhCloseQuery(IntPtr q);
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern uint PdhGetFormattedCounterArray(IntPtr c, uint fmt, ref uint size, out uint count, IntPtr buf);

        bool started; IntPtr gpu; Read pstates; ReadAt thermal; IntPtr query, counter;
        int loadSize = 72;
        public double Load = -1, Temp = -1;

        void Start()
        {
            started = true;
            try
            {
                IntPtr lib = LoadLibrary("nvapi64.dll"), qi = lib == IntPtr.Zero ? IntPtr.Zero : GetProcAddress(lib, "nvapi_QueryInterface");
                if (qi != IntPtr.Zero)
                {
                    var q = Marshal.GetDelegateForFunctionPointer<Query>(qi);
                    T Get<T>(uint id) where T : class { var p = q(id); return p == IntPtr.Zero ? null : Marshal.GetDelegateForFunctionPointer<T>(p); }
                    var list = new IntPtr[64];
                    if (Get<Init>(0x0150E828)?.Invoke() == 0 && Get<EnumGpus>(0xE5AC921F)?.Invoke(list, out int n) == 0 && list[0] != IntPtr.Zero)
                    { gpu = list[0]; pstates = Get<Read>(0x60DED2ED); thermal = Get<ReadAt>(0xE3640A56); }
                }
            }
            catch { gpu = IntPtr.Zero; }
            if (gpu != IntPtr.Zero && pstates != null) return;
            try
            {
                if (PdhOpenQuery(null, IntPtr.Zero, out query) != 0) { query = IntPtr.Zero; return; }
                if (PdhAddEnglishCounter(query, @"\GPU Engine(*engtype_3D)\Utilization Percentage", IntPtr.Zero, out counter) != 0) { PdhCloseQuery(query); query = IntPtr.Zero; return; }
                PdhCollectQueryData(query);
            }
            catch { query = IntPtr.Zero; }
        }

        /// <summary>Called from a background thread, one call at a time.</summary>
        public void ReadNow()
        {
            if (!Native.IsWindows || IntPtr.Size != 8) return;
            if (!started) { Start(); if (query != IntPtr.Zero) return; } // Windows' counters need two readings
            IntPtr b = Marshal.AllocHGlobal(136);
            try
            {
                if (gpu != IntPtr.Zero && pstates != null)
                {
                    // version, flags, then pairs of (present, percent); the first pair is the graphics engine
                    foreach (int size in new[] { loadSize, 136 })
                    {
                        for (int i = 0; i < 136; i += 4) Marshal.WriteInt32(b, i, 0);
                        Marshal.WriteInt32(b, size | 1 << 16);
                        if (pstates(gpu, b) != 0) continue;
                        loadSize = size;
                        if ((Marshal.ReadInt32(b, 8) & 1) != 0) Load = Math.Min(100, Marshal.ReadInt32(b, 12)) / 100.0;
                        break;
                    }
                    if (thermal != null)
                    {
                        for (int i = 0; i < 68; i += 4) Marshal.WriteInt32(b, i, 0);
                        Marshal.WriteInt32(b, 68 | 2 << 16);
                        // version, count, then sensors of (controller, min, max, current, target)
                        if (thermal(gpu, 15, b) == 0 && Marshal.ReadInt32(b, 4) > 0) { int t = Marshal.ReadInt32(b, 20); Temp = t > 0 && t < 130 ? t : -1; }
                    }
                }
                else if (query != IntPtr.Zero) ReadPdh();
            }
            catch { gpu = query = IntPtr.Zero; Load = Temp = -1; }
            finally { Marshal.FreeHGlobal(b); }
        }

        void ReadPdh()
        {
            if (PdhCollectQueryData(query) != 0) return;
            uint size = 0;
            PdhGetFormattedCounterArray(counter, 0x200, ref size, out uint n, IntPtr.Zero);
            if (size == 0) return;
            IntPtr buf = Marshal.AllocHGlobal((int)size);
            try
            {
                if (PdhGetFormattedCounterArray(counter, 0x200, ref size, out n, buf) != 0) return;
                // one entry per program and engine: add up each engine, then take the busiest
                var sum = new Dictionary<string, double>();
                for (int i = 0; i < n; i++)
                {
                    IntPtr it = buf + i * 24; // name pointer, status, value
                    string name = Marshal.PtrToStringUni(Marshal.ReadIntPtr(it)) ?? "";
                    int cut = name.IndexOf("_luid", StringComparison.Ordinal);
                    string eng = cut >= 0 ? name.Substring(cut) : name;
                    double v = BitConverter.Int64BitsToDouble(Marshal.ReadInt64(it, 16));
                    sum.TryGetValue(eng, out double was); sum[eng] = was + v;
                }
                if (sum.Count > 0) Load = Math.Max(0, Math.Min(1, sum.Values.Max() / 100));
            }
            finally { Marshal.FreeHGlobal(buf); }
        }

        public void Dispose() { if (query != IntPtr.Zero) { PdhCloseQuery(query); query = IntPtr.Zero; } started = false; gpu = IntPtr.Zero; pstates = null; thermal = null; Load = Temp = -1; }
    }

    /// <summary>
    /// Counts frames by listening to Windows' own graphics log, the way Intel's PresentMon does. Nothing is put into
    /// the game. Windows only lets administrators and its "Performance Log Users" group listen, so it needs a yes once.
    /// </summary>
    public sealed class FpsMeter : IDisposable
    {
        const string Name = "BatwareFps", GroupSid = "S-1-5-32-559";
        /// <summary>DirectX 10 to 12 says itself when a frame is shown. For DirectX 9, OpenGL and Vulkan only Windows' graphics kernel knows.</summary>
        static readonly Guid Dxgi = new Guid("CA11C036-0102-4A2D-A6AD-F03CFED5D3C9"), Kernel = new Guid("802EC45A-1E99-4B83-9920-87C98277BA9D"); const int DxgiMark = unchecked((int)0xCA11C036), KernelMark = unchecked((int)0x802EC45A);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern uint StartTrace(out ulong handle, string name, IntPtr props);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern uint ControlTrace(ulong handle, string name, IntPtr props, uint code);
        [DllImport("advapi32.dll")] static extern uint EnableTraceEx2(ulong handle, ref Guid provider, uint code, byte level, ulong any, ulong all, uint timeout, IntPtr param);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern ulong OpenTrace(IntPtr logfile);
        [DllImport("advapi32.dll")] static extern uint ProcessTrace(ulong[] handles, uint count, IntPtr start, IntPtr end);
        [DllImport("advapi32.dll")] static extern uint CloseTrace(ulong handle);
        delegate void OnRecord(IntPtr record);

        ulong session, trace = ulong.MaxValue; OnRecord cb; Thread thread; IntPtr logfile, namePtr;
        int pid, frames, silent; long newest, last; volatile bool direct, kernel;
        public bool Running { get; private set; }
        DateTime no;
        /// <summary>Windows said no a moment ago. It's asked again after a while.</summary>
        public bool Blocked { get => (DateTime.UtcNow - no).TotalSeconds < 60; private set => no = value ? DateTime.UtcNow : DateTime.MinValue; }

        static bool? allowed;
        /// <summary>This user may listen, as of when they signed in (so it can't change while the app runs).</summary>
        public static bool Allowed => allowed ?? (allowed = MayListen).Value;
        static bool MayListen
        {
            get
            {
                if (!Native.IsWindows) return false;
                try
                {
                    using (var id = WindowsIdentity.GetCurrent())
                        return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator) || id.Groups.Any(g => g.Value == GroupSid);
                }
                catch { return false; }
            }
        }

        /// <summary>The one-time change, made by Windows after you say yes: add this user to (or take it out of) the group.</summary>
        public static bool Grant(bool add)
        {
            try
            {
                string me; using (var id = WindowsIdentity.GetCurrent()) me = id.User.Value;
                string cmd = (add ? "Add" : "Remove") + "-LocalGroupMember -SID " + GroupSid + " -Member " + me + " -ErrorAction Stop";
                var psi = new ProcessStartInfo("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -Command \"try { " + cmd + " } catch { if ($_.FullyQualifiedErrorId -like '*MemberExists*' -or $_.FullyQualifiedErrorId -like '*MemberNotFound*') { exit 0 }; exit 1 }\"")
                { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden };
                using (var p = Process.Start(psi)) return p != null && p.WaitForExit(30000) && p.ExitCode == 0;
            }
            catch { return false; }
        }

        static IntPtr Props()
        {
            const int size = 120 + 2 * 64;
            IntPtr p = Marshal.AllocHGlobal(size);
            for (int i = 0; i < size; i += 4) Marshal.WriteInt32(p, i, 0);
            Marshal.WriteInt32(p, 0, size);           // buffer size
            Marshal.WriteInt32(p, 40, 1);             // clock: performance counter
            Marshal.WriteInt32(p, 44, 0x20000);       // WNODE_FLAG_TRACED_GUID
            Marshal.WriteInt32(p, 48, 16);            // 16 KB buffers
            Marshal.WriteInt32(p, 52, 4); Marshal.WriteInt32(p, 56, 16);
            Marshal.WriteInt32(p, 64, 0x100);         // real time, no file
            Marshal.WriteInt32(p, 68, 1);             // hand events over every second
            Marshal.WriteInt32(p, 116, 120);          // where the name goes
            return p;
        }

        public void Watch(int processId)
        {
            if (processId <= 0 || !Native.IsWindows || IntPtr.Size != 8 || Blocked) return;
            if (Running && processId == pid) return;
            if (kernel) Ask(Kernel, false, 0, 0); kernel = direct = false; silent = 0;
            pid = processId; frames = 0; last = newest = 0; recentN = recentAt = 0; recentLast = 0;
            if (!Running && !Open()) return;
            Ask(Dxgi, true, 0, pid, 42, 55);
        }

        bool Open()
        {
            IntPtr p = Props();
            try
            {
                uint r = StartTrace(out session, Name, p);
                if (r == 183) // left over from a run that was cut off
                {
                    IntPtr q = Props(); ControlTrace(0, Name, q, 1); Marshal.FreeHGlobal(q);
                    Marshal.FreeHGlobal(p); p = Props();
                    r = StartTrace(out session, Name, p);
                }
                if (r != 0) { session = 0; Blocked = true; return false; }
            }
            catch { Blocked = true; return false; }
            finally { Marshal.FreeHGlobal(p); }

            cb = Record;
            logfile = Marshal.AllocHGlobal(448);
            for (int i = 0; i < 448; i += 4) Marshal.WriteInt32(logfile, i, 0);
            namePtr = Marshal.StringToHGlobalUni(Name);
            Marshal.WriteIntPtr(logfile, 8, namePtr);
            Marshal.WriteInt32(logfile, 28, 0x100 | 0x10000000); // real time, new-style records
            Marshal.WriteIntPtr(logfile, 424, Marshal.GetFunctionPointerForDelegate(cb));
            trace = OpenTrace(logfile);
            if (trace == ulong.MaxValue) { Stop(); Blocked = true; return false; }
            var t = new[] { trace };
            thread = new Thread(() => { try { ProcessTrace(t, 1, IntPtr.Zero, IntPtr.Zero); } catch { } }) { IsBackground = true, Name = "fps" };
            thread.Start();
            return Running = true;
        }

        /// <summary>Asks Windows for only these events, and only this program's if it's given, so there's next to nothing to process.</summary>
        void Ask(Guid from, bool on, ulong kind, int program, params short[] ids)
        {
            if (session == 0) return; if (!on) { try { EnableTraceEx2(session, ref from, 0, 0, 0, 0, 0, IntPtr.Zero); } catch { } return; }
            IntPtr mem = Marshal.AllocHGlobal(128);
            try
            {
                for (int i = 0; i < 128; i += 4) Marshal.WriteInt32(mem, i, 0);
                IntPtr desc = mem + 48, pidData = mem + 80, idData = mem + 88; int n = 0;
                void By(IntPtr data, int size, uint what) { Marshal.WriteIntPtr(desc, n * 16, data); Marshal.WriteInt32(desc, n * 16 + 8, size); Marshal.WriteInt32(desc, n * 16 + 12, unchecked((int)what)); n++; }
                if (program > 0) { Marshal.WriteInt32(pidData, program); By(pidData, 4, 0x80000004); }
                Marshal.WriteByte(idData, 0, 1); Marshal.WriteInt16(idData, 2, (short)ids.Length); for (int i = 0; i < ids.Length; i++) Marshal.WriteInt16(idData, 4 + i * 2, ids[i]); By(idData, 4 + 2 * ids.Length, 0x80000200);
                Marshal.WriteInt32(mem, 0, 2); Marshal.WriteIntPtr(mem, 32, desc); Marshal.WriteInt32(mem, 40, n); // ENABLE_TRACE_PARAMETERS version 2
                if (EnableTraceEx2(session, ref from, 1, 5, kind, 0, 0, mem) != 0) EnableTraceEx2(session, ref from, 1, 5, kind, 0, 0, IntPtr.Zero);
            }
            catch { }
            finally { Marshal.FreeHGlobal(mem); }
        }

        void Record(IntPtr r)
        {
            if (Marshal.ReadInt32(r, 12) != pid) return; int id = Marshal.ReadInt16(r, 40), from = Marshal.ReadInt32(r, 24);
            if (from == DxgiMark && (id == 42 || id == 55)) direct = true; else if (direct || from != KernelMark || id != 184) return; // never both: a frame would count twice
            Interlocked.Increment(ref frames); newest = Marshal.ReadInt64(r, 16); Count?.Add(newest); Recent(newest);
        }

        /// <summary>Also gets every frame's time, for the 1% low.</summary>
        public volatile FrameCounter Count;
        // the last few thousand frames, for the live 1% low
        readonly float[] recent = new float[4096]; int recentAt, recentN; long recentLast;
        void Recent(long at)
        {
            if (recentLast != 0 && at > recentLast) { float ms = (at - recentLast) / 1e4f; if (ms < 1000) { recent[recentAt] = ms; recentAt = (recentAt + 1) % recent.Length; if (recentN < recent.Length) recentN++; } }
            recentLast = at;
        }
        public double Low()
        {
            int n = recentN; if (!Running || n < 200) return -1;
            var a = new float[n]; Array.Copy(recent, a, n); Array.Sort(a); int k = Math.Max(1, n / 100); double t = 0; for (int i = 0; i < k; i++) t += a[n - 1 - i];
            return k * 1000.0 / t;
        }
        double smooth = -1; int quiet;
        /// <summary>Frames a second since the last call, or -1.</summary>
        public double Read()
        {
            if (!Running) return -1;
            // frames come in batches, so use the frames' own times rather than when they got here
            int n = Interlocked.Exchange(ref frames, 0); long now = newest, was = last;
            // a few seconds and not one frame: this game doesn't use DirectX 10 or newer, so listen to the kernel for it
            if (!direct && !kernel && ++silent == 4) { kernel = true; Ask(Kernel, true, 0x8000000, 0, 184); } else if (direct && kernel) { kernel = false; Ask(Kernel, false, 0, 0); }
            if (n == 0) { if (++quiet > 3) smooth = -1; return smooth; }
            quiet = 0; last = now;
            if (was == 0 || now <= was) return smooth;
            double fps = n * 1e7 / (now - was);
            return smooth = smooth < 0 ? fps : (smooth + fps) / 2;
        }

        public void Stop()
        {
            if (session != 0) { IntPtr p = Props(); try { ControlTrace(session, null, p, 1); } catch { } Marshal.FreeHGlobal(p); session = 0; }
            if (trace != ulong.MaxValue) { try { CloseTrace(trace); } catch { } trace = ulong.MaxValue; }
            bool done = thread == null || thread.Join(1500);
            thread = null; Running = false; pid = 0; smooth = -1; direct = kernel = false; silent = 0;
            if (done && logfile != IntPtr.Zero) { Marshal.FreeHGlobal(logfile); Marshal.FreeHGlobal(namePtr); }
            logfile = namePtr = IntPtr.Zero;
        }
        public void Dispose() => Stop();
    }

    /// <summary>The small panel in the corner of the screen. It's our own click-through window; the game isn't touched.</summary>
    public sealed class StatsOverlay : IDisposable
    {
        readonly AppController ctl;
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 1000 };
        readonly SystemMeter meter = new SystemMeter();
        readonly GpuMeter gpu = new GpuMeter();
        public readonly FpsMeter Fps = new FpsMeter();
        readonly Queue<float> line = new Queue<float>(); NetMeter net = new NetMeter();
        LayeredWindow win; string shown = ""; int busy, ticks; double ping = -1; int pinging;
        bool demo;

        public StatsOverlay(AppController c) { ctl = c; timer.Tick += (s, e) => Tick(); }

        StatsSettings S => ctl.Settings.Stats;
        public bool Visible => win != null && !win.IsDisposed && win.Visible;
        public StatValues Last { get; private set; } = new StatValues();

        /// <summary>The overlay editor shows its own copy.</summary>
        public bool Hidden;
        bool Wanted
        {
            get
            {
                if (Hidden) return false;
                if (demo) return true;
                var g = ctl.Runs.Stats;
                if (g == GameChoice.Off) return false;
                if (g == GameChoice.On) return true;
                return S.On && (!S.OnlyInGame || ctl.GameInFront);
            }
        }

        /// <summary>Show it while the Stats page is open, so you can place it.</summary>
        public void Demo(bool on) { if (demo == on) return; demo = on; Sync(); }

        public void Sync()
        {
            if (!Wanted || S.Show.Count == 0) { HidePanel(); if (!Recording && ctl.Second?.Visible != true && !Told) { Stop(); return; } }
            if (!timer.Enabled) { meter.Read(); ticks = 0; timer.Start(); }
            shown = "";
            Tick();
        }

        /// <summary>A session is being noted, so readings are needed even with the panel hidden.</summary>
        bool Recording => ctl.Recorder.Now != null;
        void HidePanel() { if (Visible) win.Hide(); shown = ""; }
        void Stop() { timer.Stop(); Fps.Count = null; if (Fps.Running) Fps.Stop(); }

        /// <summary>Your Discord status says how many FPS you have.</summary>
        bool Told => ctl.GameInFront && ctl.Discord?.WantsFps == true;
        bool Also(StatKind k) => ctl.Second?.Wants(k) == true || k == StatKind.Fps && Told; bool Shows(StatKind k) => S.Shows(k) || Also(k);
        void Tick()
        {
            bool game = ctl.GameInFront, rec = Recording && game, panel = Wanted && S.Show.Count > 0;
            if (rec || Shows(StatKind.Cpu) || Shows(StatKind.Memory)) meter.Read();
            Fps.Count = rec ? ctl.Recorder.Frames : null;
            if ((rec || Shows(StatKind.Fps)) && game && Native.IsWindows && (FpsMeter.Allowed || Fps.Running)) Fps.Watch(ctl.Games.FrontPid);
            if ((rec || Shows(StatKind.Gpu) || Shows(StatKind.GpuTemp)) && Interlocked.CompareExchange(ref busy, 1, 0) == 0)
                ThreadPool.QueueUserWorkItem(_ => { try { gpu.ReadNow(); } finally { busy = 0; } });
            if (panel && S.Shows(StatKind.Net)) net.Read();
            if ((rec || panel && S.Shows(StatKind.Ping) || Also(StatKind.Ping)) && ticks % 5 == 0) Ping(rec);
            if (rec && ticks % (ctl.Settings.Look.Use == 2 ? 2 : ctl.Settings.Look.Use == 1 ? 4 : 8) == 0 && Interlocked.CompareExchange(ref looking, 1, 0) == 0)
            {
                var games = ctl.Settings.Games.ToList(); // which other program is busy, for the lag finder
                ThreadPool.QueueUserWorkItem(_ => { try { var t = BusyPrograms.Top(programs.Read(), games); busyName = t.Key ?? ""; busyShare = t.Value; } catch (Exception ex) { Program.Log(ex, quiet: true); } finally { looking = 0; } });
            }
            ticks++;
            var v = Last = new StatValues
            {
                Cpu = meter.Cpu, Memory = meter.MemoryTotal > 0 ? meter.MemoryUsed / (double)meter.MemoryTotal : -1, Gpu = gpu.Load, GpuTemp = gpu.Temp,
                Fps = Fps.Read(), Low = Fps.Low(), Down = net.Down, Ping = ping, Session = ctl.Runs.Running.Length > 0 ? DateTime.Now - ctl.Runs.Since : TimeSpan.MinValue,
            };
            if (v.Fps > 0) { line.Enqueue((float)v.Fps); while (line.Count > 60) line.Dequeue(); } else if (!game) line.Clear();
            v.Line = line.ToArray();
            if (Recording) ctl.RecordTick(game ? v : null, busyName, busyShare);
            if (panel && game && !hinted && S.Shows(StatKind.Fps) && Native.IsWindows && !FpsMeter.Allowed) { hinted = true; ctl.ShowOsd("FPS needs your OK once", "on the Stats page in " + AppInfo.Name, Theme.Amber, -1, 6000); }
            if (panel) Draw(v);
        }
        bool hinted;

        readonly BusyPrograms programs = new BusyPrograms(); int looking; volatile string busyName = ""; double busyShare; string router; bool routerAnswers, wifi; Session pingFor;
        void Ping(bool note)
        {
            var log = note ? ctl.Recorder.Lag : null; if (note && pingFor != ctl.Recorder.Now) { pingFor = ctl.Recorder.Now; router = null; routerAnswers = false; }
            if (Interlocked.CompareExchange(ref pinging, 1, 0) != 0) return;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                double ms = -1;
                try
                {
                    ms = NetCheck.Internet(1500);
                }
                catch { }
                if (log != null)
                    try
                    {
                        if (router == null) { NetCheck.Home(out string at, out bool w, out string c); router = at; wifi = w; }
                        double home = router.Length > 0 ? NetCheck.Ping(router, 700) : -1; routerAnswers |= home >= 0;
                        ctl.Later(() => { log.Wifi = wifi; log.Ping(ms, routerAnswers ? home : double.NaN); });
                    }
                    catch { }
                ping = ms; pinging = 0;
            });
        }

        void Draw(StatValues v)
        {
            if (!Native.IsWindows) return;
            string key = string.Join("|", S.Show.Select(k => v.Text((StatKind)Enum.Parse(typeof(StatKind), k)))) + "|" + (S.Graph ? string.Join(",", v.Line.Select(x => (int)x)) : "") + LookKey(S);
            if (key == shown && Visible) return; // the same numbers: leave the picture alone
            shown = key;
            try
            {
                var spot = ctl.SpotOf("stats");
                using (var b = Render(spot != null && spot.Size > 0 ? S.With(spot.Size) : S, v))
                {
                    IntPtr w = ctl.GameInFront ? ctl.Games.FrontWindow : IntPtr.Zero;
                    var scr = (w != IntPtr.Zero ? Screen.FromHandle(w) : Screen.PrimaryScreen).Bounds;
                    var at = OverlayEditor.Place(ctl, "stats", scr, b.Size); int x = at.X, y = at.Y;
                    if (win == null || win.IsDisposed) win = new LayeredWindow { Text = AppInfo.Name + " stats" };
                    if (!win.Visible) { win.Bounds = new Rectangle(x, y, b.Width, b.Height); win.Show(); }
                    if (win.WindowState != FormWindowState.Normal || Native.IsIconic(win.Handle)) Native.ShowWindow(win.Handle, Native.SW_SHOWNOACTIVATE);
                    win.SetBitmap(b, x, y);
                    win.KeepOnTop();
                }
            }
            catch (Exception ex) { Program.Log(ex, quiet: true); }
        }

        public void KeepOnTop() { if (Visible) win.KeepOnTop(); }

        public static string LookKey(StatsSettings s) => "|" + s.Corner + s.Style + s.Graph + s.Names + s.Tint + "," + s.GapX + "," + s.GapY + "," + s.Size + "," + s.Back + s.Colors + Theme.Accent.ToArgb() + Theme.RegularFamily;
        static Color ColorOf(StatsSettings s, StatValues v, StatKind k, Color fine) { int l = s.Colors ? v.Level(k) : 0; return l == 2 ? Theme.Red : l == 1 ? Theme.Amber : fine; }

        /// <summary>The overlay as a picture (also used for the sample on the Stats page).</summary>
        public static Bitmap Render(StatsSettings s, StatValues v)
        {
            float u = Theme.Dpi * s.Size / 100f; var tint = s.Tint < 0 ? Theme.Accent : Backdrops.Rgb(s.Tint);
            var kinds = Enum.GetValues(typeof(StatKind)).Cast<StatKind>().Where(s.Shows).ToList();
            using (var p = new Painter(s, v, u, tint)) return kinds.Count == 0 ? new Bitmap(1, 1, PixelFormat.Format32bppPArgb) : s.Style == 1 ? p.Bar(kinds) : s.Style == 2 ? p.Tiles(kinds) : s.Style == 3 ? p.Plain(kinds) : p.Panel(kinds);
        }

        sealed class Painter : IDisposable
        {
            readonly StatsSettings s; readonly StatValues v; readonly float u; readonly Color tint; readonly Font big, val, small, tiny; readonly Graphics mg; readonly Bitmap one = new Bitmap(1, 1); readonly StringFormat tf = StringFormat.GenericTypographic; Graphics g;
            static readonly Color Soft = Color.FromArgb(255, 168, 174, 182);
            Color Ink => Color.White; int Alpha => (int)(255 * s.Back / 100f);

            public Painter(StatsSettings s, StatValues v, float u, Color tint)
            {
                this.s = s; this.v = v; this.u = u; this.tint = tint; mg = Graphics.FromImage(one);
                Font F(string fam, float px) => new Font(fam, px * u, FontStyle.Regular, GraphicsUnit.Pixel);
                big = F(Theme.SemiboldFamily, 30); val = F(Theme.SemiboldFamily, 13.5f); small = F(Theme.RegularFamily, 12); tiny = F(Theme.SemiboldFamily, 9.5f);
            }
            public void Dispose() { big.Dispose(); val.Dispose(); small.Dispose(); tiny.Dispose(); mg.Dispose(); one.Dispose(); }

            Bitmap Begin(float w, float h) { var b = new Bitmap(Math.Max(1, (int)Math.Ceiling(w)), Math.Max(1, (int)Math.Ceiling(h)), PixelFormat.Format32bppPArgb); g = Graphics.FromImage(b); g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.HighQuality; g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit; return b; }
            Bitmap End(Bitmap b) { g.Dispose(); return b; }
            float W(string t, Font f) => mg.MeasureString(t, f, 9999, tf).Width;
            /// <summary>Text with its middle at y. Shadowed where there's no background to read it on.</summary>
            void T(string t, Font f, Color c, float x, float y, int align = 0)
            {
                if (align != 0) x -= align == 1 ? W(t, f) : W(t, f) / 2; y -= f.GetHeight(g) / 2;
                if (s.Back < 45 || s.Style == 3) { using (var o = new SolidBrush(Color.FromArgb(120, 0, 0, 0))) foreach (var (dx, dy) in new[] { (-1f, 0f), (1f, 0f), (0f, -1f), (0f, 1.4f) }) g.DrawString(t, f, o, x + dx * u, y + dy * u, tf); }
                using (var b = new SolidBrush(c)) g.DrawString(t, f, b, x, y, tf);
            }
            void Glass(RectangleF r, float rad, bool light = true)
            {
                if (s.Back <= 0) return;
                using (var p = Theme.Round(RectangleF.Inflate(r, -.5f, -.5f), rad * u))
                {
                    using (var b = new SolidBrush(Theme.WithAlpha(Theme.Mix(Theme.Bg, Color.Black, .35f), Alpha))) g.FillPath(b, p);
                    if (light) { var st = g.Save(); g.SetClip(p); Theme.RadialGlow(g, new PointF(r.X + 20 * u, r.Y), 130 * u, 70 * u, tint, (int)(34 * s.Back / 100f)); g.Restore(st); }
                    using (var pn = new Pen(Color.FromArgb((int)(38 * s.Back / 100f), 255, 255, 255), Math.Max(1, u))) g.DrawPath(pn, p);
                }
            }
            void Meter(float x, float y, float w, double f, Color c) { Theme.FillRound(g, new RectangleF(x, y, w, 2.5f * u), 1.25f * u, Color.FromArgb(38, 255, 255, 255)); if (f > .01) Theme.FillRound(g, new RectangleF(x, y, Math.Max(2.5f * u, w * (float)f), 2.5f * u), 1.25f * u, c); }
            bool CanGraph => s.Graph && s.Shows(StatKind.Fps);

            /// <summary>FPS over the last minute, newest at the right, the last point lit.</summary>
            void Spark(RectangleF r)
            {
                var l = v.Line; using (var b = new Pen(Color.FromArgb(26, 255, 255, 255), Math.Max(1, u))) g.DrawLine(b, r.X, r.Bottom, r.Right, r.Bottom);
                if (l.Length < 2) return; float max = l.Max() * 1.08f, min = Math.Min(l.Min() * .82f, max - 12); var pts = new PointF[l.Length];
                for (int i = 0; i < l.Length; i++) pts[i] = new PointF(r.Right - (l.Length - 1 - i) * r.Width / 59f, r.Bottom - (l[i] - min) / (max - min) * r.Height);
                using (var br = new LinearGradientBrush(RectangleF.Inflate(r, 1, 2), Theme.WithAlpha(tint, 90), Theme.WithAlpha(tint, 0), 90f)) g.FillPolygon(br, pts.Concat(new[] { new PointF(pts.Last().X, r.Bottom), new PointF(pts[0].X, r.Bottom) }).ToArray());
                using (var pn = new Pen(tint, 1.6f * u) { LineJoin = LineJoin.Round }) g.DrawLines(pn, pts);
                float d = 2.4f * u; using (var br = new SolidBrush(Color.White)) g.FillEllipse(br, pts.Last().X - d, pts.Last().Y - d, 2 * d, 2 * d);
            }

            public Bitmap Panel(List<StatKind> kinds)
            {
                bool fps = kinds.Contains(StatKind.Fps); var rows = kinds.Where(k => k != StatKind.Fps && !(fps && k == StatKind.Low)).ToList(); float w = 186 * u, pad = 14 * u, head = fps ? (CanGraph ? 88 : 52) * u : 6 * u; float RowH(StatKind k) => (v.Share(k) >= 0 ? 29 : 23) * u;
                var b = Begin(w, head + rows.Sum(RowH) + 8 * u); Glass(new RectangleF(0, 0, b.Width, b.Height), 15);
                if (fps)
                {
                    string t = v.Text(StatKind.Fps); T(t, big, ColorOf(s, v, StatKind.Fps, Ink), pad, 27 * u); if (s.Names) T("FPS", tiny, tint, pad + W(t, big) + 6 * u, 33 * u);
                    if (kinds.Contains(StatKind.Low)) { T(v.Text(StatKind.Low), val, Ink, w - pad, 22 * u, 1); T("1% LOW", tiny, Soft, w - pad, 36 * u, 1); }
                    if (CanGraph) Spark(new RectangleF(pad, 52 * u, w - 2 * pad, 26 * u));
                }
                float y = head;
                foreach (var k in rows)
                {
                    double f = v.Share(k); var c = ColorOf(s, v, k, Ink); float my = y + 11 * u; if (s.Names) T(StatValues.NameOf(k) == "GPU temperature" ? "GPU temp" : StatValues.NameOf(k), small, Soft, pad, my); T(v.Text(k), val, c, s.Names ? w - pad : pad, my, s.Names ? 1 : 0);
                    if (f >= 0) Meter(pad, y + 21.5f * u, w - 2 * pad, f, ColorOf(s, v, k, tint)); y += RowH(k);
                }
                return End(b);
            }

            public Bitmap Bar(List<StatKind> kinds)
            {
                float pad = 15 * u, gap = 14 * u, h = 34 * u, spark = CanGraph ? 58 * u : 0; float Item(StatKind k) => Math.Max(W(v.Text(k), val), W(k == StatKind.Ping ? "100 ms" : k == StatKind.Net ? "10.0 MB/s" : "100", val)) + (s.Names ? 5 * u + W(StatValues.ShortOf(k), tiny) : 0);
                var b = Begin(2 * pad + kinds.Sum(Item) + gap * (kinds.Count - 1) + (spark > 0 ? spark + gap : 0), h); Glass(new RectangleF(0, 0, b.Width, b.Height), 17); float x = pad;
                for (int i = 0; i < kinds.Count; i++)
                {
                    var k = kinds[i]; float iw = Item(k), nx = x; if (i > 0) using (var pn = new Pen(Color.FromArgb(34, 255, 255, 255), Math.Max(1, u))) g.DrawLine(pn, x - gap / 2, h * .3f, x - gap / 2, h * .7f);
                    if (s.Names) { string n = StatValues.ShortOf(k); T(n, tiny, tint, x, h / 2 + .5f * u); nx += W(n, tiny) + 5 * u; } T(v.Text(k), val, ColorOf(s, v, k, Ink), nx, h / 2); x += iw + gap;
                    if (k == StatKind.Fps && spark > 0) { Spark(new RectangleF(x - 4 * u, h * .27f, spark - 4 * u, h * .46f)); x += spark + gap - 4 * u; }
                }
                return End(b);
            }

            public Bitmap Tiles(List<StatKind> kinds)
            {
                float tw = 86 * u, th = 48 * u, gap = 6 * u; bool fps = kinds.Contains(StatKind.Fps); var rest = kinds.Where(k => k != StatKind.Fps).ToList(); float top = fps ? (CanGraph ? 82 : 52) * u + gap : 0; int rows = (rest.Count + 1) / 2, cols = fps || rest.Count > 1 ? 2 : 1;
                var b = Begin(cols * tw + (cols - 1) * gap, Math.Max(1, top + rows * th + Math.Max(0, rows - 1) * gap)); float pad = 11 * u;
                if (fps) { var r = new RectangleF(0, 0, b.Width, top - gap); Glass(r, 13); string t = v.Text(StatKind.Fps); T(t, big, ColorOf(s, v, StatKind.Fps, Ink), pad, 26 * u); if (s.Names) T("FPS", tiny, tint, pad + W(t, big) + 5 * u, 32 * u); if (CanGraph) Spark(new RectangleF(pad, 48 * u, r.Width - 2 * pad, 24 * u)); }
                for (int i = 0; i < rest.Count; i++)
                {
                    var k = rest[i]; bool wide = i == rest.Count - 1 && rest.Count % 2 == 1 && cols == 2; var r = new RectangleF(i % 2 * (tw + gap), top + i / 2 * (th + gap), wide ? b.Width : tw, th); double f = v.Share(k); Glass(r, 11, false); float mid = s.Names ? (f >= 0 ? 27 : 29) : 22;
                    if (s.Names) T(StatValues.ShortOf(k), tiny, Soft, r.X + pad, r.Y + 12.5f * u); T(v.Text(k), val, ColorOf(s, v, k, Ink), r.X + pad, r.Y + mid * u); if (f >= 0) Meter(r.X + pad, r.Y + 39 * u, r.Width - 2 * pad, f, ColorOf(s, v, k, tint));
                }
                return End(b);
            }

            public Bitmap Plain(List<StatKind> kinds)
            {
                bool right = s.Corner % 2 == 1, fps = kinds.Contains(StatKind.Fps); var rest = kinds.Where(k => k != StatKind.Fps).ToList(); float nameW = s.Names ? rest.Select(k => W(StatValues.ShortOf(k), tiny)).DefaultIfEmpty(0).Max() + 9 * u : 0, valW = rest.Select(k => Math.Max(W(v.Text(k), val), W("100 ms", val))).DefaultIfEmpty(0).Max(), w = Math.Max(nameW + valW, W("240", big) + 30 * u) + 6 * u, y = 3 * u;
                var b = Begin(w, (fps ? (CanGraph ? 60 : 36) * u : 0) + rest.Count * 19 * u + 8 * u); float ex = right ? w - 3 * u : 3 * u;
                if (fps) { string t = v.Text(StatKind.Fps); float tw = W(t, big), lw = s.Names ? W("FPS", tiny) + 5 * u : 0; T(t, big, ColorOf(s, v, StatKind.Fps, Ink), right ? ex - lw - tw : ex, y + 16 * u); if (s.Names) T("FPS", tiny, tint, right ? ex - lw + 5 * u : ex + tw + 5 * u, y + 22 * u); y += 34 * u; if (CanGraph) { Spark(new RectangleF(3 * u, y, w - 6 * u, 18 * u)); y += 24 * u; } }
                foreach (var k in rest) { float my = y + 9.5f * u; if (right) { T(v.Text(k), val, ColorOf(s, v, k, Ink), ex, my, 1); if (s.Names) T(StatValues.ShortOf(k), tiny, tint, ex - valW - 9 * u, my + .5f * u, 1); } else { if (s.Names) T(StatValues.ShortOf(k), tiny, tint, ex, my + .5f * u); T(v.Text(k), val, ColorOf(s, v, k, Ink), ex + nameW, my); } y += 19 * u; }
                return End(b);
            }
        }

        public void Dispose() { HidePanel(); Stop(); timer.Dispose(); Fps.Dispose(); gpu.Dispose(); if (win != null && !win.IsDisposed) win.Close(); }
    }

    /// <summary>How much is coming in over the network, from Windows' own counters.</summary>
    public sealed class NetMeter
    {
        System.Net.NetworkInformation.NetworkInterface[] cards; long[] last; int age, busy; long at; public double Down = -1;
        public void Read()
        {
            if (Interlocked.CompareExchange(ref busy, 1, 0) != 0) return;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    if (cards == null || ++age > 30) { age = 0; cards = System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces().Where(c => c.OperationalStatus == System.Net.NetworkInformation.OperationalStatus.Up && c.NetworkInterfaceType != System.Net.NetworkInformation.NetworkInterfaceType.Loopback && c.NetworkInterfaceType != System.Net.NetworkInformation.NetworkInterfaceType.Tunnel).ToArray(); last = null; }
                    var n = cards.Select(c => c.GetIPStatistics().BytesReceived).ToArray(); long now = Stopwatch.GetTimestamp();
                    // virtual cards repeat what the real one carries: the busiest one counts
                    if (last != null && n.Length > 0) Down = Math.Max(0, n.Select((x, i) => x - last[i]).Max()) * (double)Stopwatch.Frequency / (now - at);
                    last = n; at = now;
                }
                catch { Down = -1; }
                finally { busy = 0; }
            });
        }
    }
}
