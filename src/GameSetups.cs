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
        public GameChoice Power { get; set; }
        public GameChoice Stats { get; set; }
        /// <summary>Turn other apps down while it runs.</summary>
        public bool Quiet { get; set; }
        /// <summary>Where the game is, for the Play button. Learned the first time it's seen or picked.</summary>
        public string Path { get; set; } = "";

        [ScriptIgnore] public bool HasSize => Width > 0 && Height > 0;
        [ScriptIgnore] public bool Empty => Filter.Length == 0 && Crosshair.Length == 0 && !HasSize && Power == GameChoice.Keep && Stats == GameChoice.Keep && !Quiet;
        public GameSetup Clone() => (GameSetup)MemberwiseClone();

        public void Sanitize()
        {
            Program = GameWatch.CleanName(Program); Filter = Filter ?? ""; Crosshair = Crosshair ?? ""; Path = Path ?? "";
            if (Width < 640 || Height < 480 || Width > 16384 || Height > 16384) Width = Height = 0;
            if (!Enum.IsDefined(typeof(GameChoice), Power)) Power = GameChoice.Keep;
            if (!Enum.IsDefined(typeof(GameChoice), Stats)) Stats = GameChoice.Keep;
        }
    }

    public sealed class ScreenMode
    {
        public int W, H, Hz;
        public ScreenMode(int w, int h, int hz) { W = w; H = h; Hz = hz; }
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

    /// <summary>The part that really changes the monitor, so tests can use a pretend one.</summary>
    public interface IScreens
    {
        /// <summary>The monitor a window is on, or the main one.</summary>
        string DeviceOf(IntPtr window);
        ScreenMode Current(string device);
        /// <summary>Every size this monitor offers, each at its fastest rate.</summary>
        List<ScreenMode> Modes(string device);
        /// <summary>Until the PC restarts or <see cref="Restore"/> is called. Never saved in Windows.</summary>
        bool Set(string device, ScreenMode m);
        void Restore(string device);
    }

    public sealed class WindowsScreens : IScreens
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

        const uint BPP = 0x40000, W_ = 0x80000, H_ = 0x100000, HZ = 0x400000, FIXED = 0x20000000, INTERLACED = 2, TEST = 2, STRETCH = 1;
        static DEVMODE New() => new DEVMODE { Size = (ushort)Marshal.SizeOf(typeof(DEVMODE)) };

        public string DeviceOf(IntPtr window) => (window == IntPtr.Zero ? Screen.PrimaryScreen : Screen.FromHandle(window)).DeviceName;

        public ScreenMode Current(string device)
        {
            var m = New();
            return EnumDisplaySettings(device, -1, ref m) ? new ScreenMode((int)m.W, (int)m.H, (int)m.Hz) : null;
        }

        public List<ScreenMode> Modes(string device)
        {
            var best = new Dictionary<(int, int), int>();
            var now = New(); EnumDisplaySettings(device, -1, ref now);
            var m = New();
            for (int i = 0; EnumDisplaySettings(device, i, ref m); i++)
            {
                if ((m.DisplayFlags & INTERLACED) != 0 || m.BitsPerPel != now.BitsPerPel || m.W < 800 || m.H < 600) continue;
                var k = ((int)m.W, (int)m.H);
                if (!best.TryGetValue(k, out int hz) || hz < m.Hz) best[k] = (int)m.Hz;
            }
            return best.Select(b => new ScreenMode(b.Key.Item1, b.Key.Item2, b.Value)).OrderByDescending(x => x.W * (long)x.H).ThenByDescending(x => x.W).ToList();
        }

        public bool Set(string device, ScreenMode s)
        {
            var m = New();
            if (!EnumDisplaySettings(device, -1, ref m)) return false;
            m.W = (uint)s.W; m.H = (uint)s.H;
            uint basic = BPP | W_ | H_;
            // best first: fastest rate and stretched over the whole screen, then with less asked of the driver
            foreach (var (hz, stretch) in new[] { (true, true), (true, false), (false, true), (false, false) })
            {
                if (hz && s.Hz <= 1) continue;
                m.Fields = basic | (hz ? HZ : 0) | (stretch ? FIXED : 0);
                m.Hz = hz ? (uint)s.Hz : 0; m.FixedOutput = stretch ? STRETCH : 0;
                if (ChangeDisplaySettingsEx(device, ref m, IntPtr.Zero, TEST, IntPtr.Zero) != 0) continue;
                if (ChangeDisplaySettingsEx(device, ref m, IntPtr.Zero, 0, IntPtr.Zero) == 0) return true;
            }
            return false;
        }

        public void Restore(string device) => ChangeDisplaySettingsEx(device, IntPtr.Zero, IntPtr.Zero, 0, IntPtr.Zero);
    }

    public sealed class PretendScreens : IScreens
    {
        public ScreenMode Now = new ScreenMode(2560, 1440, 165), Home = new ScreenMode(2560, 1440, 165);
        public List<ScreenMode> All = new List<ScreenMode> { new ScreenMode(2560, 1440, 165), new ScreenMode(1920, 1440, 165), new ScreenMode(1920, 1080, 165), new ScreenMode(1680, 1050, 144), new ScreenMode(1440, 1080, 165), new ScreenMode(1280, 1024, 165), new ScreenMode(1280, 960, 165) };
        public int Changes;
        public string DeviceOf(IntPtr w) => "1";
        public ScreenMode Current(string d) => Now;
        public List<ScreenMode> Modes(string d) => All;
        public bool Set(string d, ScreenMode m) { if (!All.Any(a => a.W == m.W && a.H == m.H)) return false; Now = m; Changes++; return true; }
        public void Restore(string d) { Now = Home; Changes++; }
    }

    /// <summary>
    /// Changes the resolution while a game runs and always puts it back: when the game closes, when the app closes,
    /// and the next time the app starts if it was cut off.
    /// </summary>
    public sealed class ScreenSwitcher
    {
        readonly AppSettings set; readonly Action saveNow;
        public readonly IScreens Sys;
        public ScreenSwitcher(AppSettings s, IScreens sys, Action save) { set = s; Sys = sys; saveNow = save; }

        public bool Changed => set.ScreenChanged.Length > 0;

        public bool Apply(int w, int h, IntPtr window)
        {
            try
            {
                string dev = Changed ? set.ScreenChanged : Sys.DeviceOf(window);
                var now = Sys.Current(dev);
                if (now == null) return false;
                if (now.W == w && now.H == h) return true;
                var mode = Sys.Modes(dev).FirstOrDefault(m => m.W == w && m.H == h);
                if (mode == null) return false;
                bool first = !Changed;
                if (first) { set.ScreenChanged = dev; saveNow(); } // on disk before the screen changes
                if (Sys.Set(dev, mode)) return true;
                if (first) { set.ScreenChanged = ""; saveNow(); }
            }
            catch (Exception ex) { Program.Log(ex, quiet: true); }
            return false;
        }

        public void Restore()
        {
            if (!Changed) return;
            try { Sys.Restore(set.ScreenChanged); } catch (Exception ex) { Program.Log(ex, quiet: true); }
            set.ScreenChanged = "";
            saveNow();
        }
    }

    /// <summary>Starting a game the way you would yourself: through Steam when it's a Steam game, so its anti-cheat starts too.</summary>
    public static class GameLauncher
    {
        public const string RustId = "252490";

        public static bool IsRust(string program) => string.Equals(program, "RustClient", StringComparison.OrdinalIgnoreCase) || string.Equals(program, "Rust", StringComparison.OrdinalIgnoreCase);

        /// <summary>"steam://rungameid/…", a path, or null when there's no way to start it yet.</summary>
        public static string CommandFor(GameSetup g)
        {
            if (IsRust(g.Program)) return "steam://rungameid/" + RustId;
            if (g.Path.Length == 0) return null;
            string id = SteamIdFor(g.Path);
            return id != null ? "steam://rungameid/" + id : File.Exists(g.Path) ? g.Path : null;
        }

        /// <summary>A Steam game lives in …\steamapps\common\&lt;folder&gt;\; the manifest naming that folder has its number.</summary>
        public static string SteamIdFor(string exe)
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

        public static bool Start(string command)
        {
            if (!Native.IsWindows) return true;
            try
            {
                var psi = new ProcessStartInfo(command) { UseShellExecute = true };
                if (!command.StartsWith("steam:", StringComparison.Ordinal)) psi.WorkingDirectory = Path.GetDirectoryName(command);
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
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);

        public string Running { get; private set; } = "";
        public GameSetup Setup { get; private set; }
        public DateTime Since { get; private set; }
        IntPtr window;
        /// <summary>You picked something yourself while playing: your pick wins until the game closes.</summary>
        public bool FilterHeld, CrosshairHeld, StatsHeld;
        /// <summary>Raised when a game starts or closes.</summary>
        public event Action Changed;
        /// <summary>Tests decide for themselves whether a game is still open.</summary>
        public Func<string, IntPtr, bool> StillOpen = Open;

        public GameRuns(AppController c)
        {
            ctl = c;
            timer.Tick += (s, e) => Check();
            waitTimer.Tick += (s, e) => { waitTimer.Stop(); if (Running.Length == 0) ctl.Screens.Restore(); }; // it never opened
        }

        public GameSetup SetupFor(string program)
        {
            var l = ctl.Settings.Setups;
            var g = l.FirstOrDefault(x => string.Equals(x.Program, program, StringComparison.OrdinalIgnoreCase));
            if (g == null) l.Add(g = new GameSetup { Program = program });
            return g;
        }

        bool InFront => Running.Length > 0 && string.Equals(ctl.Games.Front, Running, StringComparison.OrdinalIgnoreCase);
        /// <summary>The running game's own filter ("off" or an id) while it's in front, otherwise empty.</summary>
        public string Filter => Setup != null && !FilterHeld && InFront ? Setup.Filter : "";
        public string Crosshair => Setup != null && !CrosshairHeld && InFront ? Setup.Crosshair : "";
        public GameChoice Stats => Setup != null && !StatsHeld && InFront ? Setup.Stats : GameChoice.Keep;
        public GameChoice Power => Setup != null ? Setup.Power : GameChoice.Keep;

        public void FrontChanged()
        {
            if (!ctl.GameInFront) return;
            string g = ctl.Games.Front;
            if (string.Equals(g, Running, StringComparison.OrdinalIgnoreCase)) { window = ctl.Games.FrontWindow; return; }
            Begin(g, ctl.Games.FrontWindow);
        }

        void Begin(string program, IntPtr hwnd)
        {
            bool switching = Running.Length > 0;
            Running = program; window = hwnd; Setup = SetupFor(program); Since = DateTime.Now;
            FilterHeld = CrosshairHeld = StatsHeld = false;
            waitTimer.Stop();
            if (Setup.Path.Length == 0 && !GameLauncher.IsRust(program)) { string p = ctl.Games.FrontPath; if (p.Length > 0) { Setup.Path = p; ctl.SaveSoon(); } }
            if (Setup.HasSize) { if (!ctl.Screens.Apply(Setup.Width, Setup.Height, hwnd)) ctl.RaiseToast("Your monitor didn't accept " + Setup.Width + " × " + Setup.Height); }
            else ctl.Screens.Restore(); // left over from Play or from the game before this one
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
            FilterHeld = CrosshairHeld = StatsHeld = false;
            ctl.Screens.Restore();
            ctl.EndAutoQuiet();
            Changed?.Invoke();
        }

        /// <summary>The setup of the running game was edited: bring what's on screen in line.</summary>
        public void SetupEdited(GameSetup g)
        {
            if (Setup != g) return;
            FilterHeld = CrosshairHeld = StatsHeld = false;
            if (g.HasSize) ctl.Screens.Apply(g.Width, g.Height, window); else ctl.Screens.Restore();
            if (g.Quiet) ctl.SetQuiet(true, auto: true); else ctl.EndAutoQuiet();
        }

        /// <summary>Starts a game with its resolution already set, so it opens at the right size.</summary>
        public bool Play(string program)
        {
            var g = SetupFor(program);
            string cmd = GameLauncher.CommandFor(g);
            if (cmd == null || Running.Length > 0) return false;
            if (g.HasSize) ctl.Screens.Apply(g.Width, g.Height, IntPtr.Zero);
            if (!GameLauncher.Start(cmd)) { ctl.Screens.Restore(); return false; }
            waitTimer.Stop(); waitTimer.Start();
            return true;
        }

        public void Dispose() { timer.Dispose(); waitTimer.Dispose(); }
    }
}
