using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

namespace Vivid
{
    /// <summary>
    /// The custom resolutions made in the NVIDIA Control Panel, asked from the driver itself. Only reads the list:
    /// switching still goes through Windows, like for every other size.
    /// </summary>
    public static class NvCustom
    {
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate IntPtr QueryFn(uint id);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int InitFn();
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int IdFn([MarshalAs(UnmanagedType.LPStr)] string name, out uint id);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int EnumFn(uint display, uint index, byte[] info);

        /// <summary>NV_CUSTOM_DISPLAY, version 1: 144 bytes.</summary>
        public const int Size = 144;
        static bool tried; static IdFn idOf; static EnumFn next;

        /// <summary>There's an NVIDIA driver that answers.</summary>
        public static bool Here { get { try { return Ready(); } catch { return false; } } }

        static bool Ready()
        {
            if (tried) return next != null; tried = true; if (!Native.IsWindows || !Environment.Is64BitProcess) return false;
            IntPtr lib = Native.LoadLibrary("nvapi64.dll"); if (lib == IntPtr.Zero) return false; IntPtr q = Native.GetProcAddress(lib, "nvapi_QueryInterface"); if (q == IntPtr.Zero) return false;
            var query = (QueryFn)Marshal.GetDelegateForFunctionPointer(q, typeof(QueryFn)); IntPtr a = query(0x0150E828), b = query(0xAE457190), c = query(0xA2072D59); if (a == IntPtr.Zero || b == IntPtr.Zero || c == IntPtr.Zero) return false;
            if (((InitFn)Marshal.GetDelegateForFunctionPointer(a, typeof(InitFn)))() != 0) return false;
            idOf = (IdFn)Marshal.GetDelegateForFunctionPointer(b, typeof(IdFn)); next = (EnumFn)Marshal.GetDelegateForFunctionPointer(c, typeof(EnumFn)); return true;
        }

        /// <summary>The ones for this monitor. Empty without an NVIDIA card.</summary>
        public static List<ScreenMode> List(string device)
        {
            var l = new List<ScreenMode>();
            try
            {
                if (!Ready() || idOf(device, out uint id) != 0) return l;
                for (uint i = 0; i < 64; i++) { var b = new byte[Size]; BitConverter.GetBytes(Size | 1 << 16).CopyTo(b, 0); if (next(id, i, b) != 0) break; var m = Read(b); if (m != null) l.Add(m); }
            }
            catch (Exception ex) { Program.Log(ex, quiet: true); }
            return l;
        }

        /// <summary>One entry of the driver's list, or null when it's nothing usable.</summary>
        public static ScreenMode Read(byte[] b)
        {
            int U(int at) => BitConverter.ToInt32(b, at); int W(int at) => BitConverter.ToUInt16(b, at); if (b == null || b.Length < Size) return null;
            int w = U(4), h = U(8), hz = W(80); if (w <= 0 || h <= 0) { w = W(44); h = W(56); } if (hz == 0) hz = (int)Math.Round(U(84) / 1000.0);
            return W(68) != 0 || w < 640 || h < 480 || w > 16384 || h > 16384 || hz < 0 || hz > 1000 ? null : new ScreenMode(w, h, hz) { Custom = true };
        }

        /// <summary>Marks which of the sizes Windows offers are yours, and adds the ones it doesn't offer.</summary>
        public static List<ScreenMode> Merge(List<ScreenMode> offered, List<ScreenMode> mine)
        {
            var l = offered.Select(m => new ScreenMode(m.W, m.H, m.Hz) { Custom = mine.Any(c => c.W == m.W && c.H == m.H) }).ToList();
            foreach (var g in mine.Where(c => !offered.Any(m => m.W == c.W && m.H == c.H)).GroupBy(c => (c.W, c.H))) l.Add(new ScreenMode(g.Key.W, g.Key.H, g.Max(c => c.Hz)) { Custom = true, Hidden = true });
            return l.OrderByDescending(m => m.Custom).ThenBy(m => m.Hidden).ThenByDescending(m => m.W * (long)m.H).ThenByDescending(m => m.W).ToList();
        }
    }
}
