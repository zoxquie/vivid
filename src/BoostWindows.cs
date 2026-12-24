using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Vivid
{
    /// <summary>The Windows side of the Boost page.</summary>
    public sealed class WindowsBoostSystem : IBoostSystem
    {
        // ---------------- registry ----------------

        public int? Read(string key, string name)
        {
            using (var k = Registry.CurrentUser.OpenSubKey(key)) return k?.GetValue(name) as int?;
        }

        public void Write(string key, string name, int? value)
        {
            if (value.HasValue)
                using (var k = Registry.CurrentUser.CreateSubKey(key)) k.SetValue(name, value.Value, RegistryValueKind.DWord);
            else
                using (var k = Registry.CurrentUser.OpenSubKey(key, true)) k?.DeleteValue(name, false);
        }

        public string ReadText(string key, string name) { using (var k = Registry.CurrentUser.OpenSubKey(key)) return k?.GetValue(name) as string; }
        public void WriteText(string key, string name, string value)
        {
            if (!string.IsNullOrEmpty(value)) using (var k = Registry.CurrentUser.CreateSubKey(key)) k.SetValue(name, value, RegistryValueKind.String);
            else using (var k = Registry.CurrentUser.OpenSubKey(key, true)) k?.DeleteValue(name, false);
        }

        [StructLayout(LayoutKind.Sequential)] struct AnimationInfo { public int Size, On; }
        [DllImport("user32.dll", SetLastError = true)] static extern bool SystemParametersInfo(uint action, uint param, ref AnimationInfo value, uint flags);
        [DllImport("user32.dll", SetLastError = true)] static extern bool SystemParametersInfo(uint action, uint param, out int value, uint flags);
        [DllImport("user32.dll", SetLastError = true)] static extern bool SystemParametersInfo(uint action, uint param, IntPtr value, uint flags);
        const string Taskbar = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";
        /// <summary>Two settings: what happens inside windows, and windows themselves opening and closing.</summary>
        public bool Animations
        {
            get { if (!SystemParametersInfo(0x1042, 0, out int inside, 0)) throw new System.ComponentModel.Win32Exception(); return inside != 0; }
            set
            {
                if (!SystemParametersInfo(0x1043, 0, new IntPtr(value ? 1 : 0), 3)) throw new System.ComponentModel.Win32Exception();
                var a = new AnimationInfo { Size = 8, On = value ? 1 : 0 }; SystemParametersInfo(0x49, 8, ref a, 3);
                Write(Taskbar, "TaskbarAnimations", value ? 1 : 0);
            }
        }
        public int Build { get { using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion")) return int.TryParse(k?.GetValue("CurrentBuildNumber") as string, out int n) ? n : 0; } }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr SendMessageTimeout(IntPtr hwnd, uint msg, IntPtr wp, string lp, uint flags, uint timeout, out IntPtr result);

        public void AppearanceChanged() =>
            System.Threading.ThreadPool.QueueUserWorkItem(_ =>
            {
                try { SendMessageTimeout(Native.HWND_BROADCAST, 0x001A /* WM_SETTINGCHANGE */, IntPtr.Zero, "ImmersiveColorSet", 2 /* skip hung windows */, 300, out IntPtr r); } catch { }
            });

        // ---------------- mouse ----------------

        [DllImport("user32.dll", SetLastError = true)]
        static extern bool SystemParametersInfo(uint action, uint param, [In, Out] int[] value, uint flags);

        public int[] Mouse
        {
            get
            {
                var v = new int[3];
                if (!SystemParametersInfo(3 /* SPI_GETMOUSE */, 0, v, 0)) throw new System.ComponentModel.Win32Exception();
                return v;
            }
            set { if (!SystemParametersInfo(4 /* SPI_SETMOUSE */, 0, value, 3 /* save it and tell other programs */)) throw new System.ComponentModel.Win32Exception(); }
        }

        // ---------------- pointer and keyboard ----------------

        [DllImport("user32.dll", SetLastError = true)] static extern bool SystemParametersInfo(uint action, uint size, [In, Out] uint[] value, uint flags);
        static void Done(bool ok) { if (!ok) throw new System.ComponentModel.Win32Exception(); }
        public int PointerSpeed { get { Done(SystemParametersInfo(0x70, 0, out int v, 0)); return v; } set => Done(SystemParametersInfo(0x71, 0, new IntPtr(value), 3)); }
        public int[] KeyRepeat
        {
            get { Done(SystemParametersInfo(0x16, 0, out int d, 0)); Done(SystemParametersInfo(0x0A, 0, out int s, 0)); return new[] { d, s }; }
            set { Done(SystemParametersInfo(0x17, (uint)value[0], IntPtr.Zero, 3)); Done(SystemParametersInfo(0x0B, (uint)value[1], IntPtr.Zero, 3)); }
        }
        // Sticky Keys, Toggle Keys and Filter Keys: bit 4 is "the shortcut works"
        static readonly (uint get, uint set, int words)[] Ask = { (0x3A, 0x3B, 2), (0x34, 0x35, 2), (0x32, 0x33, 6) };
        static uint[] AskRead(int i) { var v = new uint[Ask[i].words]; v[0] = (uint)v.Length * 4; Done(SystemParametersInfo(Ask[i].get, v[0], v, 0)); return v; }
        public int[] AskKeys
        {
            get => Enumerable.Range(0, 3).Select(i => (AskRead(i)[1] & 4) != 0 ? 1 : 0).ToArray();
            set { for (int i = 0; i < 3; i++) { var v = AskRead(i); uint want = value[i] != 0 ? v[1] | 4u : v[1] & ~4u; if (want == v[1]) continue; v[1] = want; Done(SystemParametersInfo(Ask[i].set, v[0], v, 3)); } }
        }

        // ---------------- power ----------------

        [DllImport("powrprof.dll")] static extern uint PowerReadACValueIndex(IntPtr root, ref Guid scheme, ref Guid group, ref Guid setting, out uint value);
        [DllImport("powrprof.dll")] static extern uint PowerWriteACValueIndex(IntPtr root, ref Guid scheme, ref Guid group, ref Guid setting, uint value);
        /// <summary>For the plan that's on now, while plugged in. On battery Windows keeps its own choice.</summary>
        public int UsbSleep
        {
            get { var p = PowerPlan; Guid g = new Guid("2a737441-1930-4402-8d77-b2bebba308a3"), s = new Guid("48e6b7a6-50f5-4782-a5d4-53bb8f07e226"); return PowerReadACValueIndex(IntPtr.Zero, ref p, ref g, ref s, out uint v) == 0 ? (int)v : -1; }
            set { var p = PowerPlan; Guid g = new Guid("2a737441-1930-4402-8d77-b2bebba308a3"), s = new Guid("48e6b7a6-50f5-4782-a5d4-53bb8f07e226"); uint e = PowerWriteACValueIndex(IntPtr.Zero, ref p, ref g, ref s, (uint)value); if (e != 0) throw new System.ComponentModel.Win32Exception((int)e); PowerPlan = p; }
        }

        [DllImport("powrprof.dll")] static extern uint PowerGetActiveScheme(IntPtr root, out IntPtr scheme);
        [DllImport("powrprof.dll")] static extern uint PowerSetActiveScheme(IntPtr root, ref Guid scheme);
        [DllImport("powrprof.dll")] static extern uint PowerEnumerate(IntPtr root, IntPtr scheme, IntPtr sub, uint access, uint index, byte[] buffer, ref uint size);
        [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr p);

        public Guid PowerPlan
        {
            get
            {
                uint e = PowerGetActiveScheme(IntPtr.Zero, out IntPtr p);
                if (e != 0) throw new System.ComponentModel.Win32Exception((int)e);
                try { return (Guid)Marshal.PtrToStructure(p, typeof(Guid)); } finally { LocalFree(p); }
            }
            set
            {
                var g = value;
                uint e = PowerSetActiveScheme(IntPtr.Zero, ref g);
                if (e != 0) throw new System.ComponentModel.Win32Exception((int)e);
            }
        }

        public bool HasPlan(Guid plan)
        {
            for (uint i = 0; i < 64; i++)
            {
                var b = new byte[16]; uint n = 16;
                if (PowerEnumerate(IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 16 /* ACCESS_SCHEME */, i, b, ref n) != 0) return false;
                if (new Guid(b) == plan) return true;
            }
            return false;
        }

        public bool OnBattery => SystemInformation.PowerStatus.PowerLineStatus == PowerLineStatus.Offline;

        public string Processor
        {
            get { using (var k = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0")) return k?.GetValue("ProcessorNameString") as string ?? ""; }
        }

        // ---------------- monitors ----------------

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
            public uint BitsPerPel, PelsWidth, PelsHeight, DisplayFlags, DisplayFrequency;
            public uint ICMMethod, ICMIntent, MediaType, DitherType, Reserved1, Reserved2, PanningWidth, PanningHeight;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern bool EnumDisplaySettings(string device, int mode, ref DEVMODE dm);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern int ChangeDisplaySettingsEx(string device, ref DEVMODE dm, IntPtr hwnd, uint flags, IntPtr param);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern int ChangeDisplaySettingsEx(string device, IntPtr dm, IntPtr hwnd, uint flags, IntPtr param);

        const int ENUM_CURRENT = -1;
        const uint INTERLACED = 2, CDS_UPDATEREGISTRY = 1, CDS_TEST = 2;
        const uint DM_BITSPERPEL = 0x40000, DM_PELSWIDTH = 0x80000, DM_PELSHEIGHT = 0x100000, DM_DISPLAYFREQUENCY = 0x400000;

        static DEVMODE NewMode() => new DEVMODE { Size = (ushort)Marshal.SizeOf(typeof(DEVMODE)) };

        public List<DisplayRate> Displays()
        {
            var list = new List<DisplayRate>();
            foreach (var s in Screen.AllScreens)
            {
                var now = NewMode();
                if (!EnumDisplaySettings(s.DeviceName, ENUM_CURRENT, ref now) || now.DisplayFrequency <= 1) continue;
                uint best = now.DisplayFrequency;
                var m = NewMode();
                for (int i = 0; EnumDisplaySettings(s.DeviceName, i, ref m); i++)
                    if (m.PelsWidth == now.PelsWidth && m.PelsHeight == now.PelsHeight && m.BitsPerPel == now.BitsPerPel && (m.DisplayFlags & INTERLACED) == 0)
                        best = Math.Max(best, m.DisplayFrequency);
                list.Add(new DisplayRate { Device = s.DeviceName, Primary = s.Primary, Width = (int)now.PelsWidth, Height = (int)now.PelsHeight, Hz = (int)now.DisplayFrequency, MaxHz = (int)best });
            }
            return list.OrderByDescending(d => d.Primary).ThenBy(d => d.Device, StringComparer.Ordinal).ToList();
        }

        public bool SetHz(string device, int hz, bool keep)
        {
            var m = NewMode();
            if (!EnumDisplaySettings(device, ENUM_CURRENT, ref m)) return false;
            m.DisplayFrequency = (uint)hz;
            m.Fields = DM_BITSPERPEL | DM_PELSWIDTH | DM_PELSHEIGHT | DM_DISPLAYFREQUENCY;
            if (ChangeDisplaySettingsEx(device, ref m, IntPtr.Zero, CDS_TEST, IntPtr.Zero) != 0) return false;
            return ChangeDisplaySettingsEx(device, ref m, IntPtr.Zero, keep ? CDS_UPDATEREGISTRY : 0, IntPtr.Zero) == 0;
        }

        public void ForgetHz(string device) => ChangeDisplaySettingsEx(device, IntPtr.Zero, IntPtr.Zero, 0, IntPtr.Zero);

        // ---------------- open apps ----------------

        delegate bool EnumProc(IntPtr hwnd, IntPtr param);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc proc, IntPtr param);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr hwnd, uint cmd);
        [DllImport("user32.dll")] static extern int GetWindowTextLength(IntPtr hwnd);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr hwnd, StringBuilder text, int max);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out int value, int size);

        public List<OpenApp> OpenApps()
        {
            var windows = new Dictionary<uint, List<IntPtr>>();
            EnumWindows((h, _) =>
            {
                if (!IsWindowVisible(h) || GetWindow(h, 4 /* owner */) != IntPtr.Zero || GetWindowTextLength(h) == 0) return true;
                if (DwmGetWindowAttribute(h, 14 /* cloaked: open but not really there */, out int cloaked, 4) == 0 && cloaked != 0) return true;
                GetWindowThreadProcessId(h, out uint pid);
                if (!windows.TryGetValue(pid, out var l)) windows[pid] = l = new List<IntPtr>();
                l.Add(h);
                return true;
            }, IntPtr.Zero);

            var apps = new Dictionary<string, OpenApp>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in Process.GetProcesses())
                using (p)
                    try
                    {
                        // name and memory come from Windows' own process list; the program itself is never opened
                        if (!apps.TryGetValue(p.ProcessName, out var a)) apps[p.ProcessName] = a = new OpenApp { Name = p.ProcessName };
                        a.Bytes += p.WorkingSet64;
                        if (windows.TryGetValue((uint)p.Id, out var w)) a.Windows.AddRange(w);
                    }
                    catch { }
            var list = apps.Values.Where(a => a.Windows.Count > 0).OrderByDescending(a => a.Bytes).ToList();
            foreach (var a in list)
            {
                var sb = new StringBuilder(200);
                GetWindowText(a.Windows[0], sb, sb.Capacity);
                a.Title = sb.ToString();
            }
            return list;
        }

        /// <summary>The same as pressing X on its windows, so programs still ask about unsaved work.</summary>
        public void AskToClose(OpenApp app)
        {
            foreach (var h in app.Windows) Native.PostMessage(h, 0x0010 /* WM_CLOSE */, IntPtr.Zero, IntPtr.Zero);
        }

        public bool IsRunning(string name)
        {
            var l = Process.GetProcessesByName(name);
            foreach (var p in l) p.Dispose();
            return l.Length > 0;
        }
    }

    /// <summary>Processor, memory and disk numbers for the tiles on the Boost page.</summary>
    public sealed class SystemMeter
    {
        [StructLayout(LayoutKind.Sequential)]
        struct MEMORYSTATUSEX { public uint Length, Load; public ulong Total, Free, PageTotal, PageFree, VirtTotal, VirtFree, Ext; }
        [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX m);
        [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out long idle, out long kernel, out long user);

        long lastIdle, lastTotal;
        /// <summary>0–1, or -1 before there are two readings.</summary>
        public double Cpu = -1;
        public ulong MemoryUsed, MemoryTotal;
        public long DiskFree, DiskTotal;
        public string Drive = "C:";

        public void Read()
        {
            if (!Native.IsWindows) return;
            if (GetSystemTimes(out long idle, out long kernel, out long user))
            {
                long total = kernel + user; // kernel time includes idle time
                if (lastTotal != 0 && total > lastTotal) Cpu = ColorMath.Clamp01(1 - (idle - lastIdle) / (double)(total - lastTotal));
                lastIdle = idle; lastTotal = total;
            }
            var m = new MEMORYSTATUSEX { Length = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX)) };
            if (GlobalMemoryStatusEx(ref m)) { MemoryTotal = m.Total; MemoryUsed = m.Total - m.Free; }
        }

        public void ReadDisk()
        {
            if (!Native.IsWindows) return;
            try
            {
                var d = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory));
                Drive = d.Name.TrimEnd('\\'); DiskFree = d.AvailableFreeSpace; DiskTotal = d.TotalSize;
            }
            catch { }
        }
    }
}
