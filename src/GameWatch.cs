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
                string name = NameOf(w, out string path);
                FrontWindow = w; FrontPath = path;
                if (string.Equals(name, Front, StringComparison.OrdinalIgnoreCase)) return;
                Front = name;
                Changed?.Invoke();
            }
            catch (Exception ex) { Program.Log(ex); }
        }

        static string NameOf(IntPtr hwnd, out string path)
        {
            path = "";
            GetWindowThreadProcessId(hwnd, out uint pid);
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
            string.Equals(program, "RustClient", StringComparison.OrdinalIgnoreCase) ? "Rust" : program;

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
