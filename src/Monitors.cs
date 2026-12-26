using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace Vivid
{
    public sealed class MonitorInfo
    {
        /// <summary>Windows' name for it: \\.\DISPLAY1.</summary>
        public string Device = "", Name = "";
        /// <summary>0–100, or -1 when the monitor can't be told.</summary>
        public int Bright = -1, Contrast = -1;
        public bool HasHdr, Hdr;
    }

    public interface IMonitors
    {
        List<MonitorInfo> List();
        /// <summary>The monitor's own brightness and contrast, the same as its buttons. Slow, so it's done in the background.</summary>
        void SetBright(string device, int percent);
        void SetContrast(string device, int percent);
        bool SetHdr(string device, bool on);
        /// <summary>Null: this monitor can't do HDR.</summary>
        bool? HdrNow(string device);
    }

    public sealed unsafe class WindowsMonitors : IMonitors
    {
        delegate bool EnumFn(IntPtr monitor, IntPtr dc, IntPtr rect, IntPtr data);
        [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, EnumFn fn, IntPtr data);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool GetMonitorInfoW(IntPtr h, byte* info);
        [DllImport("dxva2.dll")] static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr h, out uint n);
        [DllImport("dxva2.dll")] static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr h, uint n, byte* list);
        [DllImport("dxva2.dll")] static extern bool DestroyPhysicalMonitor(IntPtr h);
        [DllImport("dxva2.dll")] static extern bool GetVCPFeatureAndVCPFeatureReply(IntPtr h, byte code, IntPtr kind, out uint now, out uint most);
        [DllImport("dxva2.dll")] static extern bool SetVCPFeature(IntPtr h, byte code, uint value);
        [DllImport("user32.dll")] static extern int GetDisplayConfigBufferSizes(uint flags, out uint paths, out uint modes);
        [DllImport("user32.dll")] static extern int QueryDisplayConfig(uint flags, ref uint paths, byte* p, ref uint modes, byte* m, IntPtr topology);
        [DllImport("user32.dll")] static extern int DisplayConfigGetDeviceInfo(byte* packet);
        [DllImport("user32.dll")] static extern int DisplayConfigSetDeviceInfo(byte* packet);

        static Dictionary<string, IntPtr> Handles()
        {
            var d = new Dictionary<string, IntPtr>();
            EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (h, dc, r, x) => { var b = stackalloc byte[104]; *(int*)b = 104; if (GetMonitorInfoW(h, b)) d[Marshal.PtrToStringUni((IntPtr)(b + 40))] = h; return true; }, IntPtr.Zero); return d;
        }

        static void With(IntPtr monitor, Action<IntPtr> act)
        {
            if (!GetNumberOfPhysicalMonitorsFromHMONITOR(monitor, out uint n) || n == 0) return; const int Size = 8 + 256; var b = new byte[n * Size];
            fixed (byte* p = b) { if (!GetPhysicalMonitorsFromHMONITOR(monitor, n, p)) return; for (int i = 0; i < n; i++) { var h = *(IntPtr*)(p + i * Size); try { if (i == 0) act(h); } finally { DestroyPhysicalMonitor(h); } } }
        }

        sealed class Path { public string Device, Name; public long Adapter; public uint Target; }
        static List<Path> Paths()
        {
            var l = new List<Path>(); if (GetDisplayConfigBufferSizes(2, out uint np, out uint nm) != 0) return l; var pb = new byte[np * 72]; var mb = new byte[Math.Max(1, nm) * 64];
            fixed (byte* p = pb) fixed (byte* m = mb)
            {
                if (QueryDisplayConfig(2, ref np, p, ref nm, m, IntPtr.Zero) != 0) return l;
                for (int i = 0; i < np; i++)
                {
                    byte* a = p + i * 72; var x = new Path { Adapter = *(long*)(a + 20), Target = *(uint*)(a + 28) };
                    var s = stackalloc byte[84]; *(uint*)s = 1; *(uint*)(s + 4) = 84; *(long*)(s + 8) = *(long*)a; *(uint*)(s + 16) = *(uint*)(a + 8); if (DisplayConfigGetDeviceInfo(s) != 0) continue; x.Device = Marshal.PtrToStringUni((IntPtr)(s + 20));
                    var t = stackalloc byte[420]; *(uint*)t = 2; *(uint*)(t + 4) = 420; *(long*)(t + 8) = x.Adapter; *(uint*)(t + 16) = x.Target; x.Name = DisplayConfigGetDeviceInfo(t) == 0 ? Marshal.PtrToStringUni((IntPtr)(t + 36)) : ""; l.Add(x);
                }
            }
            return l;
        }
        static bool HdrOf(Path p, out bool on)
        {
            // Windows 11 since 2024 tells HDR apart from its automatic color management; older ones don't know the question
            var n = stackalloc byte[36]; for (int i = 0; i < 36; i++) n[i] = 0; *(uint*)n = 15; *(uint*)(n + 4) = 36; *(long*)(n + 8) = p.Adapter; *(uint*)(n + 16) = p.Target;
            if (DisplayConfigGetDeviceInfo(n) == 0) { on = *(uint*)(n + 32) == 2; return (*(uint*)(n + 20) & 16) != 0; }
            return OldHdr(p, out on);
        }
        static bool OldHdr(Path p, out bool on) { var b = stackalloc byte[32]; *(uint*)b = 9; *(uint*)(b + 4) = 32; *(long*)(b + 8) = p.Adapter; *(uint*)(b + 16) = p.Target; on = false; if (DisplayConfigGetDeviceInfo(b) != 0) return false; uint v = *(uint*)(b + 20); on = (v & 2) != 0; return (v & 1) != 0 && (v & 8) == 0; }

        public List<MonitorInfo> List()
        {
            var l = new List<MonitorInfo>();
            try
            {
                var h = Handles();
                foreach (var p in Paths())
                {
                    if (l.Any(x => x.Device == p.Device)) continue; var m = new MonitorInfo { Device = p.Device, Name = p.Name.Length > 0 ? p.Name : "Built-in screen" }; m.HasHdr = HdrOf(p, out m.Hdr);
                    if (h.TryGetValue(p.Device, out var mon)) lock (io) With(mon, x => { if (GetVCPFeatureAndVCPFeatureReply(x, 0x10, IntPtr.Zero, out uint now, out uint most) && most > 0) m.Bright = (int)Math.Round(now * 100.0 / most); if (m.Bright >= 0 && GetVCPFeatureAndVCPFeatureReply(x, 0x12, IntPtr.Zero, out now, out most) && most > 0) m.Contrast = (int)Math.Round(now * 100.0 / most); });
                    l.Add(m);
                }
            }
            catch (Exception ex) { Program.Log(ex, quiet: true); }
            return l;
        }

        // a slider sends many values: only the newest is written, away from the window
        readonly object io = new object(), gate = new object(); Dictionary<(string, byte), int> todo = new Dictionary<(string, byte), int>(); bool working;
        void Put(string device, byte code, int percent)
        {
            lock (gate) { todo[(device, code)] = Math.Max(0, Math.Min(100, percent)); if (working) return; working = true; }
            ThreadPool.QueueUserWorkItem(_ =>
            {
                while (true)
                {
                    Dictionary<(string d, byte c), int> now; lock (gate) { if (todo.Count == 0) { working = false; return; } now = todo; todo = new Dictionary<(string, byte), int>(); }
                    try { lock (io) { var h = Handles(); foreach (var x in now) if (h.TryGetValue(x.Key.d, out var m)) With(m, p => { if (GetVCPFeatureAndVCPFeatureReply(p, x.Key.c, IntPtr.Zero, out uint current, out uint most) && most > 0) SetVCPFeature(p, x.Key.c, (uint)Math.Round(x.Value * most / 100.0)); }); } }
                    catch (Exception ex) { Program.Log(ex, quiet: true); }
                }
            });
        }
        public void SetBright(string device, int percent) => Put(device, 0x10, percent);
        public void SetContrast(string device, int percent) => Put(device, 0x12, percent);

        public bool? HdrNow(string device) { try { var p = Paths().FirstOrDefault(x => x.Device == device); return p != null && HdrOf(p, out bool on) ? on : (bool?)null; } catch { return null; } }

        public bool SetHdr(string device, bool on)
        {
            try
            {
                var p = Paths().FirstOrDefault(x => x.Device == device); if (p == null) return false;
                var s = stackalloc byte[24]; *(uint*)s = 16; *(uint*)(s + 4) = 24; *(long*)(s + 8) = p.Adapter; *(uint*)(s + 16) = p.Target; *(uint*)(s + 20) = on ? 1u : 0; if (DisplayConfigSetDeviceInfo(s) == 0) return true; // Windows 11 since 2024
                var b = stackalloc byte[24]; *(uint*)b = 10; *(uint*)(b + 4) = 24; *(long*)(b + 8) = p.Adapter; *(uint*)(b + 16) = p.Target; *(uint*)(b + 20) = on ? 1u : 0; return DisplayConfigSetDeviceInfo(b) == 0;
            }
            catch (Exception ex) { Program.Log(ex, quiet: true); return false; }
        }
    }

    public sealed class PretendMonitors : IMonitors
    {
        public List<MonitorInfo> All = new List<MonitorInfo>(); public List<MonitorInfo> List() => All.Select(m => new MonitorInfo { Device = m.Device, Name = m.Name, Bright = m.Bright, Contrast = m.Contrast, HasHdr = m.HasHdr, Hdr = m.Hdr }).ToList();
        MonitorInfo Of(string d) => All.FirstOrDefault(m => m.Device == d);
        public void SetBright(string device, int percent) { var m = Of(device); if (m != null) m.Bright = percent; }
        public void SetContrast(string device, int percent) { var m = Of(device); if (m != null) m.Contrast = percent; }
        public bool? HdrNow(string device) { var m = Of(device); return m == null || !m.HasHdr ? (bool?)null : m.Hdr; }
        public bool SetHdr(string device, bool on) { var m = Of(device); if (m == null || !m.HasHdr) return false; m.Hdr = on; return true; }
    }
}
