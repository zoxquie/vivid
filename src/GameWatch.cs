using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace Vivid
{
    /// <summary>
    /// Knows which program is in front. Windows calls us when that changes, so nothing is polled and it costs
    /// nothing while you play. It only asks Windows for the program's name; it never opens the game itself.
    /// </summary>
    public sealed class GameWatch : IDisposable
    {
        delegate void WinEventProc(IntPtr hook, uint ev, IntPtr hwnd, int obj, int child, uint thread, uint time);
        [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr mod, WinEventProc proc, uint pid, uint tid, uint flags);
        [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr hook);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
        [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool QueryFullProcessImageName(IntPtr h, uint flags, StringBuilder name, ref uint size);

        const uint EVENT_SYSTEM_FOREGROUND = 3, EVENT_SYSTEM_MINIMIZEEND = 0x17, PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;

        readonly WinEventProc proc; // kept in a field so it isn't collected while Windows still calls it
        IntPtr hook, hookMin;

        /// <summary>Raised on the UI thread when another program comes to the front.</summary>
        public event Action Changed;
        public string Front { get; private set; } = "";
        public IntPtr FrontWindow { get; private set; }
        /// <summary>Where the program in front is on disk, when Windows says.</summary>
        public string FrontPath { get; private set; } = "";
        public int FrontPid { get; private set; }

        public GameWatch() { proc = (h, ev, hwnd, obj, child, thread, time) => Refresh(); }

        public void Start()
        {
            if (!Native.IsWindows || hook != IntPtr.Zero) return;
            hook = SetWinEventHook(EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND, IntPtr.Zero, proc, 0, 0, 0);
            hookMin = SetWinEventHook(EVENT_SYSTEM_MINIMIZEEND, EVENT_SYSTEM_MINIMIZEEND, IntPtr.Zero, proc, 0, 0, 0);
            Refresh();
        }

        public void Refresh()
        {
            if (!Native.IsWindows) return;
            try
            {
                var w = GetForegroundWindow();
                if (w == IntPtr.Zero) return; // happens for a moment while windows switch
                string name = NameOf(w, out string path, out int pid);
                FrontWindow = w; FrontPath = path; FrontPid = pid;
                if (string.Equals(name, Front, StringComparison.OrdinalIgnoreCase)) return;
                Front = name;
                Changed?.Invoke();
            }
            catch (Exception ex) { Program.Log(ex); }
        }

        delegate bool EnumProc(IntPtr h, IntPtr l);
        [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr parent, EnumProc each, IntPtr l);
        [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
        [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr h, ref Native.POINT p);

        /// <summary>The picture inside a window's frame, in screen coordinates. Empty when it has none.</summary>
        public static System.Drawing.Rectangle Inside(IntPtr hwnd)
        {
            if (!Native.IsWindows || hwnd == IntPtr.Zero) return System.Drawing.Rectangle.Empty; var p = new Native.POINT(0, 0);
            return GetClientRect(hwnd, out var r) && ClientToScreen(hwnd, ref p) ? new System.Drawing.Rectangle(p.X, p.Y, r.R, r.B) : System.Drawing.Rectangle.Empty;
        }

        /// <summary>Store apps sit in a window of Windows' own; the program is the one its inner window belongs to.</summary>
        static uint Hosted(IntPtr hwnd, uint host) { uint found = host; EnumChildWindows(hwnd, (h, l) => { GetWindowThreadProcessId(h, out uint p); if (p == 0 || p == host) return true; found = p; return false; }, IntPtr.Zero); return found; }

        static string NameOf(IntPtr hwnd, out string path, out int id)
        {
            GetWindowThreadProcessId(hwnd, out uint pid); string name = NameOf(pid, out path);
            if (string.Equals(name, "ApplicationFrameHost", StringComparison.OrdinalIgnoreCase)) { uint inner = Hosted(hwnd, pid); if (inner != pid) { string n = NameOf(inner, out string p); if (n.Length > 0) { pid = inner; name = n; path = p; } } }
            id = (int)pid; return name;
        }

        static string NameOf(uint pid, out string path)
        {
            path = "";
            if (pid == 0) return "";
            var h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
            if (h != IntPtr.Zero)
            {
                try
                {
                    var sb = new StringBuilder(1024); uint n = (uint)sb.Capacity;
                    if (QueryFullProcessImageName(h, 0, sb, ref n)) { path = sb.ToString(); return CleanName(path); }
                }
                finally { CloseHandle(h); }
            }
            try { using (var p = Process.GetProcessById((int)pid)) return CleanName(p.ProcessName); } catch { return ""; }
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct PROCESSENTRY32 { public int Size; public uint Usage, Pid; public IntPtr Heap; public uint Module, Threads, Parent; public int Priority; public uint Flags; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string File; }
        [DllImport("kernel32.dll")] static extern IntPtr CreateToolhelp32Snapshot(uint flags, uint pid);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "Process32FirstW")] static extern bool Process32First(IntPtr h, ref PROCESSENTRY32 e);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "Process32NextW")] static extern bool Process32Next(IntPtr h, ref PROCESSENTRY32 e);
        /// <summary>The program that opened this one, a game's launcher for example. "" when it's gone, or when it was only Windows or a script.</summary>
        public static string StartedBy(int pid)
        {
            if (!Native.IsWindows || pid <= 0) return "";
            try
            {
                uint parent = 0; var h = CreateToolhelp32Snapshot(2, 0); if (h == new IntPtr(-1)) return "";
                try { var e = new PROCESSENTRY32 { Size = Marshal.SizeOf(typeof(PROCESSENTRY32)) }; for (bool ok = Process32First(h, ref e); ok; ok = Process32Next(h, ref e)) if (e.Pid == pid) { parent = e.Parent; break; } } finally { CloseHandle(h); }
                if (NameOf(parent, out string path).Length == 0 || path.Length == 0 || Library.IsJava(path) || path.IndexOf(@":\Windows\", StringComparison.OrdinalIgnoreCase) > 0) return "";
                using (var a = Process.GetProcessById((int)parent)) using (var b = Process.GetProcessById(pid)) return a.StartTime <= b.StartTime ? path : ""; // Windows uses numbers again
            }
            catch { return ""; }
        }

        /// <summary>"C:\\Games\\Rust\\RustClient.exe" and "rustclient" both name the same program.</summary>
        public static string CleanName(string s)
        {
            s = (s ?? "").Trim().Trim('"');
            int cut = s.LastIndexOfAny(new[] { '\\', '/' });
            if (cut >= 0) s = s.Substring(cut + 1);
            return s.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? s.Substring(0, s.Length - 4) : s;
        }

        public static bool Matches(IEnumerable<string> games, string program) =>
            !string.IsNullOrEmpty(program) && games.Any(g => string.Equals(g, program, StringComparison.OrdinalIgnoreCase));

        /// <summary>Name to show for a program ("RustClient" is just Rust).</summary>
        public static string Pretty(string program) =>
            Library.NameOf(program);

        /// <summary>Programs with a window open right now, for the "add a game" menu.</summary>
        public static List<string> OpenPrograms()
        {
            var list = new List<string>();
            if (!Native.IsWindows) return list;
            int me = Process.GetCurrentProcess().Id;
            foreach (var p in Process.GetProcesses())
                using (p)
                    try { if (p.Id != me && p.MainWindowHandle != IntPtr.Zero && p.MainWindowTitle.Length > 0) list.Add(p.ProcessName); } catch { }
            return list.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList();
        }

        public void Dispose()
        {
            if (hook != IntPtr.Zero) UnhookWinEvent(hook);
            if (hookMin != IntPtr.Zero) UnhookWinEvent(hookMin);
            hook = hookMin = IntPtr.Zero;
        }
    }
}
