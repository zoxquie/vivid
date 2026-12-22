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
        public List<string> Show { get; set; } = new List<string> { "Fps", "Ping", "Cpu", "Gpu", "GpuTemp", "Memory" };
        /// <summary>0 top left, 1 top right, 2 bottom left, 3 bottom right.</summary>
        public int Corner { get; set; } = 1;
        /// <summary>One line instead of a list.</summary>
        public bool Line { get; set; }
        public int Size { get; set; } = 100;
        /// <summary>How solid the background is, 0–100.</summary>
        public int Back { get; set; } = 65;
        /// <summary>Numbers turn amber and red when they're bad.</summary>
        public bool Colors { get; set; } = true;
        public Hotkey ToggleKey { get; set; } = new Hotkey(Keys.S, Native.MOD_CONTROL | Native.MOD_ALT);
        /// <summary>A Rust server's address to measure ping to, or empty for the internet in general.</summary>
        public string PingTo { get; set; } = "";

        public void Sanitize()
        {
            Show = (Show ?? new List<string>()).Where(s => Enum.TryParse(s, out StatKind _)).Distinct().ToList();
            Corner = Math.Max(0, Math.Min(3, Corner)); Size = Math.Max(70, Math.Min(200, Size)); Back = Math.Max(0, Math.Min(100, Back));
            ToggleKey = ToggleKey ?? new Hotkey(); PingTo = PingTo ?? "";
        }
        public bool Shows(StatKind k) => Show.Contains(k.ToString());
    }

    public enum StatKind { Fps, Ping, Cpu, Gpu, GpuTemp, Memory, Session, Clock }

    /// <summary>One set of readings. Anything unknown is negative.</summary>
    public sealed class StatValues
    {
        public double Fps = -1, Cpu = -1, Gpu = -1, GpuTemp = -1, Memory = -1, Ping = -1;
        public TimeSpan Session = TimeSpan.MinValue;
        public DateTime Clock = DateTime.Now;

        public static string NameOf(StatKind k) { switch (k) { case StatKind.GpuTemp: return "GPU temperature"; case StatKind.Memory: return "Memory"; case StatKind.Session: return "Time played"; case StatKind.Clock: return "Clock"; case StatKind.Ping: return "Ping"; default: return k.ToString().ToUpperInvariant(); } }
        public static string ShortOf(StatKind k) { switch (k) { case StatKind.GpuTemp: return "TEMP"; case StatKind.Memory: return "MEM"; case StatKind.Session: return "TIME"; default: return k.ToString().ToUpperInvariant(); } }

        public string Text(StatKind k)
        {
            string P(double v) => v < 0 ? "–" : Math.Round(v * 100) + "%";
            switch (k)
            {
                case StatKind.Fps: return Fps < 0 ? "–" : Math.Round(Fps).ToString();
                case StatKind.Ping: return Ping < 0 ? "–" : Math.Round(Ping) + " ms";
                case StatKind.Cpu: return P(Cpu);
                case StatKind.Gpu: return P(Gpu);
                case StatKind.Memory: return P(Memory);
                case StatKind.GpuTemp: return GpuTemp < 0 ? "–" : Math.Round(GpuTemp) + "°C";
                case StatKind.Session: return Session < TimeSpan.Zero ? "–" : (int)Session.TotalHours + ":" + Session.Minutes.ToString("00");
                default: return Clock.ToShortTimeString();
            }
        }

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
        const string Name = "FjordVisionFps", GroupSid = "S-1-5-32-559";
        static readonly Guid Dxgi = new Guid("CA11C036-0102-4A2D-A6AD-F03CFED5D3C9");

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern uint StartTrace(out ulong handle, string name, IntPtr props);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern uint ControlTrace(ulong handle, string name, IntPtr props, uint code);
        [DllImport("advapi32.dll")] static extern uint EnableTraceEx2(ulong handle, ref Guid provider, uint code, byte level, ulong any, ulong all, uint timeout, IntPtr param);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern ulong OpenTrace(IntPtr logfile);
        [DllImport("advapi32.dll")] static extern uint ProcessTrace(ulong[] handles, uint count, IntPtr start, IntPtr end);
        [DllImport("advapi32.dll")] static extern uint CloseTrace(ulong handle);
        delegate void OnRecord(IntPtr record);

        ulong session, trace = ulong.MaxValue; OnRecord cb; Thread thread; IntPtr logfile, namePtr;
        int pid, frames; long newest, last;
        public bool Running { get; private set; }
        /// <summary>Windows said no.</summary>
        public bool Blocked { get; private set; }

        /// <summary>This user may listen, as of when they signed in.</summary>
        public static bool Allowed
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
            pid = processId; frames = 0; last = newest = 0;
            if (!Running && !Open()) return;
            Filter();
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

        /// <summary>Asks Windows for only this game's "frame shown" events, so there's next to nothing to process.</summary>
        void Filter()
        {
            IntPtr mem = Marshal.AllocHGlobal(128);
            try
            {
                for (int i = 0; i < 128; i += 4) Marshal.WriteInt32(mem, i, 0);
                IntPtr desc = mem + 48, pidData = mem + 80, idData = mem + 88;
                Marshal.WriteInt32(mem, 0, 2);                       // ENABLE_TRACE_PARAMETERS version 2
                Marshal.WriteIntPtr(mem, 32, desc); Marshal.WriteInt32(mem, 40, 2);
                Marshal.WriteIntPtr(desc, 0, pidData); Marshal.WriteInt32(desc, 8, 4); Marshal.WriteInt32(desc, 12, unchecked((int)0x80000004)); // by program
                Marshal.WriteInt32(pidData, pid);
                Marshal.WriteIntPtr(desc, 16, idData); Marshal.WriteInt32(desc, 24, 8); Marshal.WriteInt32(desc, 28, unchecked((int)0x80000200)); // by event
                Marshal.WriteByte(idData, 0, 1); Marshal.WriteInt16(idData, 2, 2); Marshal.WriteInt16(idData, 4, 42); Marshal.WriteInt16(idData, 6, 55);
                var g = Dxgi;
                if (EnableTraceEx2(session, ref g, 1, 5, 0, 0, 0, mem) != 0) EnableTraceEx2(session, ref g, 1, 5, 0, 0, 0, IntPtr.Zero);
            }
            catch { }
            finally { Marshal.FreeHGlobal(mem); }
        }

        void Record(IntPtr r)
        {
            int id = Marshal.ReadInt16(r, 40);
            if ((id == 42 || id == 55) && Marshal.ReadInt32(r, 12) == pid) { Interlocked.Increment(ref frames); newest = Marshal.ReadInt64(r, 16); Count?.Add(newest); }
        }

        /// <summary>Also gets every frame's time, for the 1% low.</summary>
        public volatile FrameCounter Count;
        double smooth = -1; int quiet;
        /// <summary>Frames a second since the last call, or -1.</summary>
        public double Read()
        {
            if (!Running) return -1;
            // frames come in batches, so use the frames' own times rather than when they got here
            int n = Interlocked.Exchange(ref frames, 0); long now = newest, was = last;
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
            thread = null; Running = false; pid = 0; smooth = -1;
            if (done && logfile != IntPtr.Zero) { Marshal.FreeHGlobal(logfile); Marshal.FreeHGlobal(namePtr); }
            logfile = namePtr = IntPtr.Zero;
        }
        public void Retry() { Blocked = false; }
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
        LayeredWindow win; string shown = ""; int busy, ticks; double ping = -1; int pinging; string pingOf = "";
        bool demo;
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);

        public StatsOverlay(AppController c) { ctl = c; timer.Tick += (s, e) => Tick(); }

        StatsSettings S => ctl.Settings.Stats;
        public bool Visible => win != null && !win.IsDisposed && win.Visible;
        public StatValues Last { get; private set; } = new StatValues();

        bool Wanted
        {
            get
            {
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
            if (!Wanted || S.Show.Count == 0) { HidePanel(); if (!Recording) { Stop(); return; } }
            if (!timer.Enabled) { meter.Read(); ticks = 0; timer.Start(); }
            shown = "";
            Tick();
        }

        /// <summary>A session is being noted, so readings are needed even with the panel hidden.</summary>
        bool Recording => ctl.Recorder.Now != null;
        void HidePanel() { if (Visible) win.Hide(); shown = ""; }
        void Stop() { timer.Stop(); Fps.Count = null; if (Fps.Running) Fps.Stop(); }

        void Tick()
        {
            bool game = ctl.GameInFront, rec = Recording && game, panel = Wanted && S.Show.Count > 0;
            if (rec || S.Shows(StatKind.Cpu) || S.Shows(StatKind.Memory)) meter.Read();
            Fps.Count = rec ? ctl.Recorder.Frames : null;
            if ((rec || S.Shows(StatKind.Fps)) && game && Native.IsWindows) { GetWindowThreadProcessId(ctl.Games.FrontWindow, out uint p); if (FpsMeter.Allowed || Fps.Running) Fps.Watch((int)p); }
            if ((rec || S.Shows(StatKind.Gpu) || S.Shows(StatKind.GpuTemp)) && Interlocked.CompareExchange(ref busy, 1, 0) == 0)
                ThreadPool.QueueUserWorkItem(_ => { try { gpu.ReadNow(); } finally { busy = 0; } });
            if (panel && S.Shows(StatKind.Ping) && (ticks % 5 == 0 || pingOf != S.PingTo)) Ping();
            ticks++;
            var v = Last = new StatValues
            {
                Cpu = meter.Cpu, Memory = meter.MemoryTotal > 0 ? meter.MemoryUsed / (double)meter.MemoryTotal : -1, Gpu = gpu.Load, GpuTemp = gpu.Temp,
                Fps = Fps.Read(), Ping = ping, Session = ctl.Runs.Running.Length > 0 ? DateTime.Now - ctl.Runs.Since : TimeSpan.MinValue,
            };
            if (Recording) ctl.RecordTick(game ? v : null);
            if (panel) Draw(v);
        }

        void Ping()
        {
            if (pingOf != S.PingTo) { ping = -1; pingOf = S.PingTo; }
            if (Interlocked.CompareExchange(ref pinging, 1, 0) != 0) return;
            string to = S.PingTo;
            var sv = ctl.Settings.Rust.Servers.FirstOrDefault(x => x.Address == to);
            ThreadPool.QueueUserWorkItem(_ =>
            {
                double ms = -1;
                try
                {
                    if (sv != null) ms = RustQuery.Ask(sv.Query, 1500)?.Ms ?? -1;
                    else using (var p = new System.Net.NetworkInformation.Ping()) { var r = p.Send("1.1.1.1", 1500); if (r.Status == System.Net.NetworkInformation.IPStatus.Success) ms = r.RoundtripTime; }
                }
                catch { }
                ping = ms; pinging = 0;
            });
        }

        void Draw(StatValues v)
        {
            if (!Native.IsWindows) return;
            string key = string.Join("|", S.Show.Select(k => v.Text((StatKind)Enum.Parse(typeof(StatKind), k)))) + "|" + S.Corner + S.Line + S.Size + "," + S.Back + S.Colors + Theme.Accent.ToArgb();
            if (key == shown && Visible) return; // the same numbers: leave the picture alone
            shown = key;
            try
            {
                using (var b = Render(S, v))
                {
                    IntPtr w = ctl.GameInFront ? ctl.Games.FrontWindow : IntPtr.Zero;
                    var scr = (w != IntPtr.Zero ? Screen.FromHandle(w) : Screen.PrimaryScreen).Bounds;
                    int m = (int)(14 * Theme.Dpi);
                    int x = S.Corner % 2 == 0 ? scr.X + m : scr.Right - m - b.Width, y = S.Corner < 2 ? scr.Y + m : scr.Bottom - m - b.Height;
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

        static Color ColorOf(StatsSettings s, StatValues v, StatKind k) { int l = s.Colors ? v.Level(k) : 0; return l == 2 ? Theme.Red : l == 1 ? Theme.Amber : Color.White; }

        /// <summary>The panel as a picture (also used for the sample on the Stats page).</summary>
        public static Bitmap Render(StatsSettings s, StatValues v)
        {
            float k = Theme.Dpi * s.Size / 100f, fs = 14 * k, pad = 11 * k, lh = 22 * k, gap = 16 * k;
            var kinds = Enum.GetValues(typeof(StatKind)).Cast<StatKind>().Where(s.Shows).ToList();
            using (var fn = new Font(Theme.SemiboldFamily, fs * 0.76f, FontStyle.Regular, GraphicsUnit.Pixel))
            using (var fv = new Font(Theme.SemiboldFamily, fs, FontStyle.Regular, GraphicsUnit.Pixel))
            using (var one = new Bitmap(1, 1))
            using (var mg = Graphics.FromImage(one))
            {
                var tf = StringFormat.GenericTypographic;
                float NameW(StatKind x) => mg.MeasureString(StatValues.ShortOf(x), fn, 999, tf).Width;
                float ValW(StatKind x) => Math.Max(mg.MeasureString(v.Text(x), fv, 999, tf).Width, mg.MeasureString(x == StatKind.Clock ? "00:00" : "100%", fv, 999, tf).Width);
                float nw = kinds.Count == 0 ? 0 : kinds.Max(NameW), vw = kinds.Count == 0 ? 0 : kinds.Max(ValW);
                float w = s.Line ? kinds.Sum(x => NameW(x) + 6 * k + ValW(x)) + gap * Math.Max(0, kinds.Count - 1) + 2 * pad : nw + 20 * k + vw + 2 * pad;
                float h = s.Line ? lh + pad : lh * kinds.Count + pad * 1.4f;
                var b = new Bitmap(Math.Max(1, (int)Math.Ceiling(w)), Math.Max(1, (int)Math.Ceiling(h)), PixelFormat.Format32bppPArgb);
                using (var g = Graphics.FromImage(b))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                    if (s.Back > 0)
                        using (var path = Theme.Round(new RectangleF(0.5f, 0.5f, b.Width - 1, b.Height - 1), 9 * k))
                        using (var br = new SolidBrush(Theme.WithAlpha(Theme.Mix(Theme.Bg, Color.Black, 0.3f), (int)(255 * s.Back / 100f))))
                        using (var pn = new Pen(Theme.WithAlpha(Theme.Accent, (int)(90 * s.Back / 100f)), Math.Max(1, k))) { g.FillPath(br, path); g.DrawPath(pn, path); }
                    void Txt(string t, Font f, Color c, float x, float y)
                    {
                        float yy = y + (lh - f.GetHeight(g)) / 2;
                        using (var sh = new SolidBrush(Color.FromArgb(190, 0, 0, 0))) g.DrawString(t, f, sh, x + k, yy + k, tf);
                        using (var br = new SolidBrush(c)) g.DrawString(t, f, br, x, yy, tf);
                    }
                    float cx = pad, cy = s.Line ? pad / 2 : pad * 0.7f;
                    foreach (var x in kinds)
                    {
                        string val = v.Text(x); var c = ColorOf(s, v, x);
                        Txt(StatValues.ShortOf(x), fn, Theme.Accent, cx, cy);
                        if (s.Line) { cx += NameW(x) + 6 * k; Txt(val, fv, c, cx, cy); cx += ValW(x) + gap; }
                        else { Txt(val, fv, c, b.Width - pad - mg.MeasureString(val, fv, 999, tf).Width, cy); cy += lh; }
                    }
                }
                return b;
            }
        }

        public void Dispose() { HidePanel(); Stop(); timer.Dispose(); Fps.Dispose(); gpu.Dispose(); if (win != null && !win.IsDisposed) win.Close(); }
    }
}
