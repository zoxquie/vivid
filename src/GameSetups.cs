using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Vivid
{
    public enum GameChoice { Keep, On, Off }

    /// <summary>What changes while one game is running. Everything defaults to "leave it alone".</summary>
    public sealed class GameSetup
    {
        public string Program { get; set; } = "";
        /// <summary>Empty: whatever you picked. "off": no filter. Otherwise a profile's id.</summary>
        public string Filter { get; set; } = "";
        /// <summary>Empty: whatever you picked. "off": none. Otherwise a built-in's or saved crosshair's id.</summary>
        public string Crosshair { get; set; } = "";
        /// <summary>0: leave the screen's resolution alone.</summary>
        public int Width { get; set; }
        public int Height { get; set; }
        /// <summary>0: as close as possible to what the screen runs at.</summary>
        public int Hz { get; set; }
        public GameChoice Power { get; set; }
        public GameChoice Stats { get; set; }
        /// <summary>Turn other apps down while it runs.</summary>
        public bool Quiet { get; set; }
        /// <summary>The headset and microphone it plays with. Empty: whatever Windows uses.</summary>
        public string Speaker { get; set; } = "";
        public string SpeakerName { get; set; } = "";
        public string Mic { get; set; } = "";
        public string MicName { get; set; } = "";
        /// <summary>Pointer speed 1–20 while it's in front; 0 leaves it alone.</summary>
        public int Pointer { get; set; }
        public bool NoAccel { get; set; }
        public GameChoice Hdr { get; set; }
        public GameChoice Bass { get; set; }
        /// <summary>Its own overlay layout. Null: the usual one.</summary>
        public Dictionary<string, Spot> Layout { get; set; }
        /// <summary>Where the game is, for the Play button. Learned the first time it's seen or picked.</summary>
        public string Path { get; set; } = "";
        /// <summary>What its store calls it, and the store's own link that starts it.</summary>
        public string Name { get; set; } = "";
        public string Launch { get; set; } = "";

        [ScriptIgnore] public bool HasSize => Width > 0 && Height > 0;
        [ScriptIgnore] public bool Empty => Filter.Length == 0 && Crosshair.Length == 0 && !HasSize && Power == GameChoice.Keep && Stats == GameChoice.Keep && !Quiet && Layout == null && Speaker.Length == 0 && Mic.Length == 0 && Pointer == 0 && !NoAccel && Hdr == GameChoice.Keep && Bass == GameChoice.Keep;
        public GameSetup Clone() => (GameSetup)MemberwiseClone();

        public void Sanitize()
        {
            Program = GameWatch.CleanName(Program); Filter = Filter ?? ""; Crosshair = Crosshair ?? ""; Path = Library.IsJava(Path) ? "" : Path ?? ""; Name = Library.Clean(Name); Launch = GameLauncher.SafeLaunch(Launch) ? Launch : ""; Speaker = Speaker ?? ""; SpeakerName = SpeakerName ?? ""; Mic = Mic ?? ""; MicName = MicName ?? ""; Pointer = Math.Max(0, Math.Min(20, Pointer)); if (!Enum.IsDefined(typeof(GameChoice), Hdr)) Hdr = GameChoice.Keep; Layout = Spot.Clean(Layout); Hz = Math.Max(0, Math.Min(1000, Hz));
            if (Width < 640 || Height < 480 || Width > 16384 || Height > 16384) Width = Height = 0;
            if (!Enum.IsDefined(typeof(GameChoice), Power)) Power = GameChoice.Keep;
            if (!Enum.IsDefined(typeof(GameChoice), Stats)) Stats = GameChoice.Keep;
            if (!Enum.IsDefined(typeof(GameChoice), Bass)) Bass = GameChoice.Keep;
        }
    }

    public sealed class ScreenMode
    {
        public int W, H, Hz;
        public ScreenMode(int w, int h, int hz) { W = w; H = h; Hz = hz; }
        /// <summary>Made by you in the NVIDIA panel.</summary>
        public bool Custom;
        /// <summary>The driver has it, but Windows doesn't offer it: its box in the NVIDIA panel isn't ticked.</summary>
        public bool Hidden;
        public string Name => W + " × " + H;

        /// <summary>"4:3", "16:9"…</summary>
        public string Shape
        {
            get
            {
                double r = W / (double)H;
                foreach (var (n, v) in new[] { ("5:4", 1.25), ("4:3", 4 / 3.0), ("3:2", 1.5), ("16:10", 1.6), ("5:3", 5 / 3.0), ("16:9", 16 / 9.0), ("21:9", 64 / 27.0), ("21:9", 43 / 18.0), ("32:9", 32 / 9.0) })
                    if (Math.Abs(r - v) < 0.018) return n;
                return "";
            }
        }
    }

    /// <summary>How a smaller picture is put on the monitor.</summary>
    public enum Fill { Stretch, KeepShape, Leave }

    /// <summary>The part that really changes the monitor, so tests can use a pretend one.</summary>
    public interface IScreens
    {
        /// <summary>The monitor a window is on, or the main one.</summary>
        string DeviceOf(IntPtr window);
        List<(string device, string name)> Monitors();
        ScreenMode Current(string device);
        /// <summary>The size and rate Windows goes back to.</summary>
        ScreenMode Normal(string device);
        /// <summary>Every size this monitor offers, each at its fastest rate, your custom ones first.</summary>
        List<ScreenMode> Modes(string device);
        /// <summary>The rates one size can do, fastest first.</summary>
        List<int> Rates(string device, int w, int h);
        /// <summary>Until the PC restarts or <see cref="Restore"/> is called. Never saved in Windows. Hz 0: the best one that works.</summary>
        bool Set(string device, ScreenMode m, Fill fill);
        void Restore(string device);
    }

    public sealed unsafe class WindowsScreens : IScreens
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct DEVMODE
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
            public ushort SpecVersion, DriverVersion, Size, DriverExtra;
            public uint Fields;
            public int X, Y;
            public uint Orientation, FixedOutput;
            public short Color, Duplex, YResolution, TTOption, Collate;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string FormName;
            public ushort LogPixels;
            public uint BitsPerPel, W, H, DisplayFlags, Hz;
            public uint ICMMethod, ICMIntent, MediaType, DitherType, Reserved1, Reserved2, PanningWidth, PanningHeight;
        }
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplaySettings(string device, int mode, ref DEVMODE dm);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int ChangeDisplaySettingsEx(string device, ref DEVMODE dm, IntPtr hwnd, uint flags, IntPtr param);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int ChangeDisplaySettingsEx(string device, IntPtr dm, IntPtr hwnd, uint flags, IntPtr param);
        [DllImport("user32.dll")] static extern int GetDisplayConfigBufferSizes(uint flags, out uint paths, out uint modes);
        [DllImport("user32.dll")] static extern int QueryDisplayConfig(uint flags, ref uint paths, byte* p, ref uint modes, byte* m, IntPtr topology);
        [DllImport("user32.dll")] static extern int SetDisplayConfig(uint paths, byte* p, uint modes, byte* m, uint flags);
        [DllImport("user32.dll")] static extern int DisplayConfigGetDeviceInfo(byte* info);

        const uint BPP = 0x40000, W_ = 0x80000, H_ = 0x100000, HZ = 0x400000, FIXED = 0x20000000, INTERLACED = 2, TEST = 2;
        static DEVMODE New() => new DEVMODE { Size = (ushort)Marshal.SizeOf(typeof(DEVMODE)) };

        public string DeviceOf(IntPtr window) => (window == IntPtr.Zero ? Screen.PrimaryScreen : Screen.FromHandle(window)).DeviceName;

        public List<(string device, string name)> Monitors()
        {
            var l = Screen.AllScreens.OrderByDescending(s => s.Primary).ThenBy(s => s.DeviceName, StringComparer.Ordinal).ToList();
            return l.Select((s, i) => (s.DeviceName, l.Count == 1 ? "Your screen" : s.Primary ? "Main screen" : "Screen " + (i + 1))).ToList();
        }

        static ScreenMode Read(string device, int which)
        {
            var m = New();
            return EnumDisplaySettings(device, which, ref m) && m.W > 0 ? new ScreenMode((int)m.W, (int)m.H, (int)m.Hz) : null;
        }
        public ScreenMode Current(string device) => Read(device, -1);
        public ScreenMode Normal(string device) => Read(device, -2) ?? Current(device);

        static IEnumerable<DEVMODE> All(string device)
        {
            var now = New(); EnumDisplaySettings(device, -1, ref now);
            var m = New();
            for (int i = 0; EnumDisplaySettings(device, i, ref m); i++)
                if ((m.DisplayFlags & INTERLACED) == 0 && m.BitsPerPel == now.BitsPerPel && m.W >= 640 && m.H >= 480) yield return m;
        }

        public List<ScreenMode> Modes(string device)
        {
            var best = new Dictionary<(int, int), int>(); var mine = NvCustom.List(device);
            foreach (var m in All(device).Where(m => m.W >= 800 && m.H >= 600 || mine.Any(c => c.W == m.W && c.H == m.H))) { var k = ((int)m.W, (int)m.H); if (!best.TryGetValue(k, out int hz) || hz < m.Hz) best[k] = (int)m.Hz; }
            return NvCustom.Merge(best.Select(b => new ScreenMode(b.Key.Item1, b.Key.Item2, b.Value)).ToList(), mine);
        }
        public List<int> Rates(string device, int w, int h) => All(device).Where(m => m.W == w && m.H == h).Select(m => (int)m.Hz).Distinct().OrderByDescending(x => x).ToList();

        public bool Set(string device, ScreenMode s, Fill fill)
        {
            var m = New();
            if (!EnumDisplaySettings(device, -1, ref m)) return false;
            var log = new System.Text.StringBuilder(s.W + "x" + s.H + ":");
            // the rate asked for, or the closest to what the screen runs at now; then slower ones; then whatever Windows likes
            var rates = Rates(device, s.W, s.H); int want = s.Hz > 1 ? s.Hz : (int)m.Hz;
            foreach (int hz in rates.OrderBy(r => Math.Abs(r - want)).Take(4).Concat(new[] { 0 }))
            {
                m.W = (uint)s.W; m.H = (uint)s.H; m.Hz = (uint)hz; m.FixedOutput = 0;
                m.Fields = BPP | W_ | H_ | (hz > 0 ? HZ : 0);
                int r = ChangeDisplaySettingsEx(device, ref m, IntPtr.Zero, TEST, IntPtr.Zero);
                if (r == 0) r = ChangeDisplaySettingsEx(device, ref m, IntPtr.Zero, 0, IntPtr.Zero);
                log.Append(' ').Append(hz).Append("Hz=").Append(r);
                if (r != 0) continue;
                // drivers sometimes say yes and do something else: look
                for (int i = 0; i < 20; i++) { var now = Current(device); if (now != null && now.W == s.W && now.H == s.H) { if (fill != Fill.Leave) Scale(device, fill == Fill.Stretch ? 3u : 4u); return true; } System.Threading.Thread.Sleep(50); }
                log.Append("(ignored)");
            }
            Program.Log(new InvalidOperationException("resolution " + log), quiet: true);
            return false;
        }

        /// <summary>
        /// Tells the graphics driver to fill the screen (or keep the shape), the setting the NVIDIA and AMD panels
        /// call scaling. Checked first and not saved, so a driver that doesn't want to simply keeps its own.
        /// </summary>
        static void Scale(string device, uint how)
        {
            try
            {
                if (GetDisplayConfigBufferSizes(2, out uint np, out uint nm) != 0) return;
                var pb = new byte[np * 72]; var mb = new byte[nm * 64];
                fixed (byte* p = pb) fixed (byte* m = mb)
                {
                    if (QueryDisplayConfig(2, ref np, p, ref nm, m, IntPtr.Zero) != 0) return;
                    bool changed = false;
                    for (uint i = 0; i < np; i++)
                    {
                        byte* path = p + i * 72; byte* info = stackalloc byte[84];
                        for (int k = 0; k < 84; k++) info[k] = 0;
                        *(uint*)info = 1; *(uint*)(info + 4) = 84; *(long*)(info + 8) = *(long*)path; *(uint*)(info + 16) = *(uint*)(path + 8);
                        if (DisplayConfigGetDeviceInfo(info) != 0 || new string((char*)(info + 20)) != device) continue;
                        uint* scaling = (uint*)(path + 44);
                        if (*scaling != how) { *scaling = how; changed = true; }
                    }
                    if (!changed) return;
                    const uint supplied = 0x20, allow = 0x400;
                    if (SetDisplayConfig(np, p, nm, m, 0x40 | supplied | allow) == 0) SetDisplayConfig(np, p, nm, m, 0x80 | supplied | allow);
                }
            }
            catch (Exception ex) { Program.Log(ex, quiet: true); }
        }

        public void Restore(string device) { if (ChangeDisplaySettingsEx(device, IntPtr.Zero, IntPtr.Zero, 0, IntPtr.Zero) != 0) ChangeDisplaySettingsEx(null, IntPtr.Zero, IntPtr.Zero, 0, IntPtr.Zero); }
    }

    public sealed class PretendScreens : IScreens
    {
        public ScreenMode Now = new ScreenMode(2560, 1440, 165), Home = new ScreenMode(2560, 1440, 165);
        public List<ScreenMode> All = new List<ScreenMode> { new ScreenMode(2560, 1440, 165), new ScreenMode(1920, 1440, 165), new ScreenMode(1920, 1080, 165), new ScreenMode(1680, 1050, 144), new ScreenMode(1440, 1080, 165), new ScreenMode(1280, 1024, 165), new ScreenMode(1280, 960, 165), new ScreenMode(1024, 768, 120) };
        public int Changes; public Fill Fill;
        public string DeviceOf(IntPtr w) => "1";
        public List<(string device, string name)> Monitors() => new List<(string, string)> { ("1", "Your screen") };
        public ScreenMode Current(string d) => Now;
        public ScreenMode Normal(string d) => Home;
        public List<ScreenMode> Modes(string d) => All;
        public List<int> Rates(string d, int w, int h) => All.Where(m => m.W == w && m.H == h).SelectMany(m => new[] { m.Hz, 60 }).ToList();
        public bool Set(string d, ScreenMode m, Fill f) { if (!All.Any(a => a.W == m.W && a.H == m.H)) return false; Now = new ScreenMode(m.W, m.H, m.Hz > 0 ? m.Hz : 165); Fill = f; Changes++; return true; }
        public void Restore(string d) { Now = Home; Changes++; }
    }

    /// <summary>What the Resolution page remembers.</summary>
    public sealed class ScreenSettings
    {
        /// <summary>The size your key and the Home tile switch to. 0: none picked yet.</summary>
        public int W { get; set; }
        public int H { get; set; }
        /// <summary>0: as close as possible to what the screen runs at.</summary>
        public int Hz { get; set; }
        public Fill Fill { get; set; }
        /// <summary>Sizes you said look right, so they aren't asked about again.</summary>
        public List<string> Good { get; set; } = new List<string>();
        /// <summary>Back to normal while you alt-tab out of a game.</summary>
        public bool DesktopNormal { get; set; }
        public void Sanitize() { if (W < 640 || H < 480 || W > 16384 || H > 16384) W = H = 0; Hz = Math.Max(0, Math.Min(1000, Hz)); if (!Enum.IsDefined(typeof(Fill), Fill)) Fill = Fill.Stretch; Good = (Good ?? new List<string>()).Where(g => !string.IsNullOrEmpty(g)).Distinct().Take(60).ToList(); }
        public bool Picked => W > 0;
    }

    /// <summary>
    /// Changes the resolution and always puts it back: when you say so, when the game or the app closes, and the next
    /// time the app starts if it was cut off. Two things can ask for a size, you and the running game; the last one to
    /// ask wins, and when it's done the other's comes back.
    /// </summary>
    public sealed class ScreenSwitcher
    {
        readonly AppSettings set; readonly Action saveNow; readonly object io = new object();
        public readonly IScreens Sys;
        /// <summary>Raised just before the normal resolution is left.</summary>
        public event Action Leaving;
        /// <summary>Raised when a switch is done.</summary>
        public event Action Switched;
        public ScreenSwitcher(AppSettings s, IScreens sys, Action save) { set = s; Sys = sys; saveNow = save; }

        public bool Changed => set.ScreenChanged.Length > 0;
        public bool Busy { get; private set; }
        /// <summary>What's asked for right now, or null for the normal one.</summary>
        public ScreenMode Yours { get; private set; }
        public ScreenMode Games { get; private set; }
        public ScreenMode Wanted => Games ?? Yours;
        public string Device { get; private set; } = "";
        string wantDevice = ""; int turn;

        /// <summary>"done" hears whether the screen really changed. Without a window to wait for (tests) it happens straight away.</summary>
        public void SetYours(ScreenMode m, string device, Action<bool> done = null)
        {
            if (Games != null) { Overruled = true; Games = null; } // you pressed it while playing: that wins until the game closes
            Yours = m; Go(m, device, done);
        }
        /// <summary>You changed the resolution yourself while a game had its own.</summary>
        public bool Overruled { get; set; }
        public void SetGame(ScreenMode m, IntPtr window, Action<bool> done = null)
        {
            if (m == null && Games == null) { done?.Invoke(true); return; }
            Games = m; Go(Wanted, m == null ? null : Changed ? set.ScreenChanged : Sys.DeviceOf(window), done);
        }

        void Go(ScreenMode m, string device, Action<bool> done)
        {
            string dev = !string.IsNullOrEmpty(device) ? device : Changed ? set.ScreenChanged : wantDevice.Length > 0 ? wantDevice : Sys.DeviceOf(IntPtr.Zero);
            if (m == null && !Changed) { done?.Invoke(true); return; }
            if (m != null)
            {
                // the note to put it back is on disk before anything changes
                if (Changed && set.ScreenChanged != dev) RestoreNow();
                if (!Changed) { Leaving?.Invoke(); set.ScreenChanged = dev; saveNow(); }
                wantDevice = dev;
            }
            int my = ++turn; Busy = true; var fill = set.Screen.Fill; string back = set.ScreenChanged; bool ok = false;
            void Work()
            {
                lock (io)
                {
                    if (my != turn) { ok = true; return; } // a newer wish came in while this one waited
                    try
                    {
                        if (m == null) { Sys.Restore(back); ok = true; return; }
                        var now = Sys.Current(dev);
                        ok = now != null && now.W == m.W && now.H == m.H && (m.Hz <= 1 || now.Hz == m.Hz) || Sys.Set(dev, m, fill);
                        if (!ok) Sys.Restore(back);
                    }
                    catch (Exception ex) { Program.Log(ex, quiet: true); }
                }
            }
            void Done()
            {
                if (my != turn) { done?.Invoke(ok); return; }
                Busy = false; Device = dev;
                if (m == null || !ok) { set.ScreenChanged = ""; if (!ok) { if (m == Games) Games = null; if (m == Yours) Yours = null; } saveNow(); }
                done?.Invoke(ok); Switched?.Invoke();
            }
            var ui = System.Threading.SynchronizationContext.Current;
            if (!Native.IsWindows || ui == null) { Work(); Done(); return; }
            System.Threading.ThreadPool.QueueUserWorkItem(_ => { Work(); ui.Post(o => Done(), null); });
        }

        void RestoreNow()
        {
            lock (io) try { Sys.Restore(set.ScreenChanged); } catch (Exception ex) { Program.Log(ex, quiet: true); }
            set.ScreenChanged = ""; saveNow();
        }

        /// <summary>Straight away, whatever was asked for: closing, crashed, or left over from last time.</summary>
        public void Restore()
        {
            turn++; Busy = false; Yours = Games = null;
            if (Changed) RestoreNow();
        }
    }

    /// <summary>Starting a game the way you would yourself: through Steam when it's a Steam game, so its anti-cheat starts too.</summary>
    public static class GameLauncher
    {
        public const string RustId = "252490";
        /// <summary>Only links that start a game in Steam or Epic, whatever a settings file says.</summary>
        public static bool SafeLaunch(string s) => Regex.IsMatch(s ?? "", @"^(steam://rungameid/\d{1,20}|com\.epicgames\.launcher://apps/[A-Za-z0-9%._\-]{1,300}\?action=launch&silent=true)$") && !s.EndsWith("\n", StringComparison.Ordinal);

        public static bool IsRust(string program) => string.Equals(program, "RustClient", StringComparison.OrdinalIgnoreCase) || string.Equals(program, "Rust", StringComparison.OrdinalIgnoreCase);

        /// <summary>"steam://rungameid/…", a path, or null when there's no way to start it yet.</summary>
        public static string CommandFor(GameSetup g)
        {
            if (IsRust(g.Program)) return "steam://rungameid/" + RustId; if (SafeLaunch(g.Launch)) return g.Launch;
            if (g.Path.Length == 0 || Library.IsJava(g.Path)) return null; // Java by itself starts nothing
            string id = SteamIdFor(g.Path);
            return id != null ? "steam://rungameid/" + id : File.Exists(g.Path) ? g.Path : null;
        }

        /// <summary>A Steam game lives in …\steamapps\common\&lt;folder&gt;\; the manifest naming that folder has its number.</summary>
        public static string SteamIdFor(string exe)
        {
            // Home asks while it's drawn, so the answer is kept; "not there" only for a while
            lock (ids) { if (ids.TryGetValue(exe, out var known) && (known.id != null || (DateTime.UtcNow - known.at).TotalSeconds < 30)) return known.id; string id = ReadSteamId(exe); ids[exe] = (id, DateTime.UtcNow); return id; }
        }
        static readonly Dictionary<string, (string id, DateTime at)> ids = new Dictionary<string, (string id, DateTime at)>(StringComparer.OrdinalIgnoreCase);
        static string ReadSteamId(string exe)
        {
            try
            {
                string p = exe.Replace('/', '\\');
                int i = p.IndexOf("\\steamapps\\common\\", StringComparison.OrdinalIgnoreCase);
                if (i < 0) return null;
                string apps = exe.Substring(0, i + "\\steamapps".Length), folder = p.Substring(i + "\\steamapps\\common\\".Length).Split('\\')[0];
                foreach (var f in Directory.GetFiles(apps, "appmanifest_*.acf"))
                {
                    var m = Regex.Match(File.ReadAllText(f), "\"installdir\"\\s*\"([^\"]*)\"");
                    if (m.Success && string.Equals(m.Groups[1].Value, folder, StringComparison.OrdinalIgnoreCase)) return Regex.Match(Path.GetFileName(f), "\\d+").Value;
                }
            }
            catch { }
            return null;
        }

        /// <summary>Where Steam put a game, or "". Looks through its libraries' own notes.</summary>
        public static string SteamFolder(string id)
        {
            if (!Native.IsWindows) return "";
            try
            {
                string steam; using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam")) steam = (k?.GetValue("SteamPath") as string ?? "").Replace('/', '\\');
                if (steam.Length == 0) return ""; var libs = new List<string> { steam }; string list = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
                if (File.Exists(list)) foreach (Match m in Regex.Matches(File.ReadAllText(list), "\"path\"\\s*\"([^\"]*)\"")) libs.Add(m.Groups[1].Value.Replace("\\\\", "\\"));
                foreach (var l in libs)
                {
                    string f = Path.Combine(l, "steamapps", "appmanifest_" + id + ".acf"); if (!File.Exists(f)) continue;
                    var m = Regex.Match(File.ReadAllText(f), "\"installdir\"\\s*\"([^\"]*)\""); if (m.Success) return Path.Combine(l, "steamapps", "common", m.Groups[1].Value);
                }
            }
            catch (Exception ex) { Vivid.Program.Log(ex, quiet: true); }
            return "";
        }

        public static bool Start(string command)
        {
            if (!Native.IsWindows) return true;
            try
            {
                var psi = new ProcessStartInfo(command) { UseShellExecute = true };
                if (!SafeLaunch(command)) psi.WorkingDirectory = Path.GetDirectoryName(command);
                using (Process.Start(psi)) { }
                return true;
            }
            catch { return false; }
        }
    }

    /// <summary>
    /// The game that's running right now, and everything its setup changed. While it runs, a slow timer asks Windows
    /// whether its window still exists; nothing else is checked.
    /// </summary>
    public sealed class GameRuns : IDisposable
    {
        readonly AppController ctl;
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 3000 };
        readonly System.Windows.Forms.Timer waitTimer = new System.Windows.Forms.Timer { Interval = 180000 };
        /// <summary>Leaving the game for less than this doesn't touch the resolution.</summary>
        readonly System.Windows.Forms.Timer deskTimer = new System.Windows.Forms.Timer { Interval = 2500 };
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);

        /// <summary>Puts the running game's resolution on screen, or your own when it has none.</summary>
        void Size(IntPtr hwnd)
        {
            var g = Setup; deskTimer.Stop();
            if (ctl.Screens.Overruled) return;
            if (g == null || !g.HasSize) { ctl.Screens.SetGame(null, hwnd); return; }
            ctl.Screens.SetGame(new ScreenMode(g.Width, g.Height, g.Hz), hwnd, ok => { if (!ok) ctl.RaiseToast(ResolutionPage.Refused(ctl, new ScreenMode(g.Width, g.Height, 0))); });
        }

        public string Running { get; private set; } = "";
        public GameSetup Setup { get; private set; }
        public DateTime Since { get; private set; }
        IntPtr window;
        /// <summary>For tests: as if this game runs.</summary>
        internal void Pretend(string g) { Running = g; Since = DateTime.Now; }
        /// <summary>You picked something in the window while a game runs: your pick wins until the game closes.</summary>
        public bool FilterHeld, CrosshairHeld, StatsHeld;
        /// <summary>What you changed with a key while a game with its own setup was in front. It's about that game only, so it's gone when the game closes and your desktop never hears of it.</summary>
        public string FilterPick = "", CrosshairPick = ""; public bool FilterOff, CrosshairOff; public GameChoice StatsNow; public FilterValues Tuned;
        void Forget() { FilterHeld = CrosshairHeld = StatsHeld = FilterOff = CrosshairOff = false; FilterPick = CrosshairPick = ""; StatsNow = GameChoice.Keep; Tuned = null; }
        /// <summary>Raised when a game starts or closes.</summary>
        public event Action Changed;
        /// <summary>Tests decide for themselves whether a game is still open.</summary>
        public Func<string, IntPtr, bool> StillOpen = Open;

        public GameRuns(AppController c)
        {
            ctl = c;
            timer.Tick += (s, e) => Check();
            waitTimer.Tick += (s, e) => { waitTimer.Stop(); if (Running.Length == 0) ctl.Screens.SetGame(null, IntPtr.Zero); }; // it never opened
            deskTimer.Tick += (s, e) => { deskTimer.Stop(); if (Running.Length > 0 && !InFront && ctl.Settings.Screen.DesktopNormal) ctl.Screens.SetGame(null, IntPtr.Zero); };
        }

        public GameSetup SetupFor(string program)
        {
            var l = ctl.Settings.Setups;
            var g = l.FirstOrDefault(x => string.Equals(x.Program, program, StringComparison.OrdinalIgnoreCase));
            if (g == null) l.Add(g = new GameSetup { Program = program });
            return g;
        }

        bool InFront => Running.Length > 0 && string.Equals(ctl.Games.Front, Running, StringComparison.OrdinalIgnoreCase);
        /// <summary>The game in front brings its own filter (or none on purpose), so keys are about that one.</summary>
        public bool OwnFilter => Setup != null && !FilterHeld && InFront && Setup.Filter.Length > 0;
        public bool OwnCrosshair => Setup != null && !CrosshairHeld && InFront && Setup.Crosshair.Length > 0;
        public bool OwnStats => Setup != null && !StatsHeld && InFront && Setup.Stats != GameChoice.Keep && !Prove.Testing(ctl, "stats");
        /// <summary>The running game's own filter ("off" or an id) while it's in front, otherwise empty.</summary>
        public string Filter
        {
            get
            {
                if (!OwnFilter) return ""; string f = FilterPick.Length > 0 ? FilterPick : Setup.Filter; if (!Prove.Testing(ctl, "filters")) return FilterOff ? "off" : f;
                return !ctl.Settings.FiltersOn ? "off" : f == "off" ? ctl.Settings.SelectedProfileId : f;
            }
        }
        /// <summary>The same for its crosshair. "mine": yours, switched on by key in a game that has none.</summary>
        public string Crosshair => !OwnCrosshair ? "" : CrosshairOff ? "off" : CrosshairPick.Length > 0 ? CrosshairPick : Setup.Crosshair;
        public GameChoice Stats => !OwnStats ? GameChoice.Keep : StatsNow != GameChoice.Keep ? StatsNow : Setup.Stats;
        public GameChoice Power => Setup != null && !Prove.Testing(ctl, "power") ? Setup.Power : GameChoice.Keep;

        public void FrontChanged()
        {
            if (!ctl.GameInFront) { if (Running.Length > 0 && ctl.Settings.Screen.DesktopNormal && ctl.Screens.Games != null) deskTimer.Start(); return; }
            string g = ctl.Games.Front;
            if (string.Equals(g, Running, StringComparison.OrdinalIgnoreCase)) { window = ctl.Games.FrontWindow; if (deskTimer.Enabled || (Setup != null && Setup.HasSize && ctl.Screens.Games == null && ctl.Settings.Screen.DesktopNormal)) Size(window); return; }
            Begin(g, ctl.Games.FrontWindow);
        }

        void Begin(string program, IntPtr hwnd)
        {
            bool switching = Running.Length > 0;
            Running = program; window = hwnd; Setup = SetupFor(program); Since = DateTime.Now;
            Forget();
            waitTimer.Stop(); ctl.Screens.Overruled = false;
            if (Setup.Path.Length == 0 && !GameLauncher.IsRust(program)) { string p = Library.IsJava(program) ? GameWatch.StartedBy(ctl.Games.FrontPid) : ctl.Games.FrontPath; if (p.Length > 0) { Setup.Path = p; ctl.SaveSoon(); } }
            Size(hwnd);
            if (Setup.Quiet) ctl.SetQuiet(true, auto: true); else if (switching) ctl.EndAutoQuiet();
            timer.Start();
            Changed?.Invoke();
        }

        public void Check()
        {
            if (Running.Length == 0) { timer.Stop(); return; }
            ctl.QuietNewApps();
            if (StillOpen(Running, window)) return;
            End();
        }

        static bool Open(string program, IntPtr window)
        {
            if (!Native.IsWindows) return true;
            if (window != IntPtr.Zero && IsWindow(window)) return true;
            var l = Process.GetProcessesByName(program); // games can swap their window while loading
            foreach (var p in l) p.Dispose();
            return l.Length > 0;
        }

        void End()
        {
            timer.Stop();
            Running = ""; Setup = null; window = IntPtr.Zero;
            Forget();
            deskTimer.Stop(); ctl.Screens.Overruled = false;
            ctl.Screens.SetGame(null, IntPtr.Zero);
            ctl.EndAutoQuiet();
            Changed?.Invoke();
        }

        /// <summary>The setup of the running game was edited: bring what's on screen in line.</summary>
        public void SetupEdited(GameSetup g)
        {
            if (Setup != g) return; ctl.Screens.Overruled = false;
            Forget();
            Size(window);
            if (g.Quiet) ctl.SetQuiet(true, auto: true); else ctl.EndAutoQuiet();
        }

        /// <summary>Starts a game with its resolution already set, so it opens at the right size.</summary>
        public bool Play(string program)
        {
            var g = SetupFor(program);
            string cmd = GameLauncher.CommandFor(g);
            if (cmd == null || Running.Length > 0) return false;
            void Launch() { if (!GameLauncher.Start(cmd)) { ctl.Screens.SetGame(null, IntPtr.Zero); ctl.RaiseToast("Couldn't start " + GameWatch.Pretty(program)); return; } waitTimer.Stop(); waitTimer.Start(); }
            // the game starts once the screen is ready, so it opens at the right size
            if (g.HasSize) ctl.Screens.SetGame(new ScreenMode(g.Width, g.Height, g.Hz), IntPtr.Zero, ok => Launch()); else Launch();
            return true;
        }

        public void Dispose() { timer.Dispose(); waitTimer.Dispose(); deskTimer.Dispose(); }
    }
}
