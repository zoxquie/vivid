using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace Vivid
{
    /// <summary>Asks Windows what's connected. Devices are only asked for their name.</summary>
    public static unsafe class GearReader
    {
        [StructLayout(LayoutKind.Sequential)] struct Entry { public IntPtr Device; public uint Type; }
        [DllImport("user32.dll", SetLastError = true)] static extern uint GetRawInputDeviceList([Out] Entry[] l, ref uint n, uint size);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern uint GetRawInputDeviceInfoW(IntPtr device, uint what, IntPtr data, ref uint size);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateFileW(string name, uint access, uint share, IntPtr security, uint how, uint flags, IntPtr template);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("hid.dll", CharSet = CharSet.Unicode)] static extern bool HidD_GetProductString(IntPtr h, StringBuilder text, int bytes);
        [DllImport("hid.dll", CharSet = CharSet.Unicode)] static extern bool HidD_GetManufacturerString(IntPtr h, StringBuilder text, int bytes);

        public static string NameOf(IntPtr device)
        {
            uint n = 0; GetRawInputDeviceInfoW(device, 0x20000007, IntPtr.Zero, ref n); if (n == 0 || n > 4096) return ""; var p = Marshal.AllocHGlobal((int)n * 2 + 2);
            try { return (int)GetRawInputDeviceInfoW(device, 0x20000007, p, ref n) <= 0 ? "" : Marshal.PtrToStringUni(p) ?? ""; } finally { Marshal.FreeHGlobal(p); }
        }
        static int KeysOf(IntPtr device) { var b = stackalloc uint[8]; b[0] = 32; uint n = 32; return (int)GetRawInputDeviceInfoW(device, 0x2000000b, (IntPtr)b, ref n) > 0 && b[1] == 1 ? (int)b[7] : 0; }

        public static List<GearList.Raw> Devices()
        {
            var l = new List<GearList.Raw>(); if (!Native.IsWindows) return l; uint n = 0, size = (uint)Marshal.SizeOf(typeof(Entry)); GetRawInputDeviceList(null, ref n, size); if (n == 0) return l; var all = new Entry[n + 8]; n = (uint)all.Length; uint got = GetRawInputDeviceList(all, ref n, size); if (got == uint.MaxValue) return l;
            foreach (var e in all.Take((int)got).Where(e => e.Type <= 1))
            {
                var r = new GearList.Raw { Device = NameOf(e.Device), Mouse = e.Type == 0, Keys = e.Type == 1 ? KeysOf(e.Device) : 0 }; if (!GearList.Numbers(r.Device, out _, out _)) continue;
                var h = CreateFileW(r.Device, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero); // no reading or writing: enough for its name
                if (h != new IntPtr(-1)) try { var s = new StringBuilder(128); if (HidD_GetProductString(h, s, 254)) r.Product = Words.Line(s.ToString()); s.Clear(); s.EnsureCapacity(128); if (HidD_GetManufacturerString(h, s, 254)) r.Maker = Words.Line(s.ToString()); } catch { } finally { CloseHandle(h); }
                l.Add(r);
            }
            return l;
        }

        /// <summary>Everything the Gear page shows. Slow: background threads only.</summary>
        public static GearFacts Read(AppController c, PadInfo pad, bool clips)
        {
            var f = new GearFacts { ClipsOn = clips }; void Try(Action a) { try { a(); } catch (Exception ex) { Program.Log(ex, quiet: true); } }
            Try(() => f.Things.AddRange(GearList.Sort(Devices())));
            if (pad == null && Native.IsWindows) Try(() => pad = new WindowsPads().Find()); if (pad != null) f.Things.Add(new GearThing { Id = "pad", Kind = GearKind.Pad, Name = pad.Name, Main = true });
            Try(() =>
            {
                foreach (bool mic in new[] { false, true }) { string id = c.Sound.Sys.DefaultDevice(mic); var d = c.Sound.Sys.Devices(mic).FirstOrDefault(x => x.Id == id); if (d == null) continue; f.Things.Add(new GearThing { Id = id, Kind = mic ? GearKind.Mic : GearKind.Sound, Name = d.Name, Main = true }); if (!mic) f.PhoneSound = d.Name.IndexOf("Hands-Free", StringComparison.OrdinalIgnoreCase) >= 0; }
            });
            Try(() => { f.Screens = c.Boost.Sys.Displays(); var names = Monitors(); foreach (var s in f.Screens) f.Things.Add(new GearThing { Id = s.Device, Kind = GearKind.Screen, Main = s.Primary, Name = names.TryGetValue(s.Device, out var n) && n.Length > 0 ? n : s.Primary ? "Main screen" : "Second screen", Note = s.Width + " × " + s.Height + " at " + s.Hz + " Hz" }); });
            Try(() =>
            {
                var starts = StartupApps.Read(); var by = new Dictionary<GearSoft, GearProgram>(); GearProgram Of(GearSoft s) { if (!by.TryGetValue(s, out var p)) by[s] = p = new GearProgram { Soft = s }; return p; }
                foreach (var p in Process.GetProcesses()) using (p) try { var s = GearList.Of(p.ProcessName); if (s == null) continue; var g = Of(s); g.Running = true; g.Bytes += p.WorkingSet64; } catch { }
                foreach (var a in starts) { var s = GearList.Of(a.Program); if (s == null) continue; var g = Of(s); if (g.Starts == null || a.On && !g.Starts.On) g.Starts = a; if (g.Path.Length == 0 && System.IO.File.Exists(a.Program)) g.Path = a.Program; }
                f.Programs = by.Values.OrderByDescending(p => p.Running).ThenByDescending(p => p.Bytes).ThenBy(p => p.Soft.Name).ToList();
            });
            return f;
            Dictionary<string, string> Monitors() { var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); try { foreach (var m in c.Monitors.List()) d[m.Device] = m.Name; } catch { } return d; }
        }
    }

    /// <summary>
    /// Mouse and keyboard as they report, with the moment each report came in. Only runs while the test is open, only
    /// hears anything while this app is in front, and keeps no list of what was pressed.
    /// </summary>
    public sealed unsafe class RawGear : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)] struct RawDevice { public ushort Page, Use; public uint Flags; public IntPtr Window; }
        [DllImport("user32.dll", SetLastError = true)] static extern bool RegisterRawInputDevices(RawDevice[] d, uint n, uint size);
        [DllImport("user32.dll")] static extern uint GetRawInputData(IntPtr h, uint what, IntPtr data, ref uint size, uint header);

        sealed class Ear : NativeWindow { public Action<IntPtr> Heard; protected override void WndProc(ref Message m) { if (m.Msg == 0x8001) { Application.ExitThread(); return; } if (m.Msg == 0x00FF) Heard(m.LParam); base.WndProc(ref m); } }

        public readonly object Gate = new object(); public readonly RateMeter Rate = new RateMeter(); public readonly SwitchMeter Buttons = new SwitchMeter(), Keys = new SwitchMeter(); public readonly WheelMeter Wheel = new WheelMeter();
        /// <summary>The one that moved, or was pressed, last: maker and product.</summary>
        public string Mouse = "", Keyboard = ""; public int LastKey = -1; public double Path; readonly Dictionary<IntPtr, string> ids = new Dictionary<IntPtr, string>(); readonly Thread thread; Ear ear; volatile IntPtr at; static readonly double Tick = 1.0 / Stopwatch.Frequency; readonly IntPtr buf = Marshal.AllocHGlobal(256);

        public RawGear()
        {
            thread = new Thread(Run) { IsBackground = true, Name = "Gear test", Priority = ThreadPriority.Highest }; thread.SetApartmentState(ApartmentState.STA); thread.Start();
        }
        void Set(IntPtr w, bool on) { var d = new[] { new RawDevice { Page = 1, Use = 2, Flags = on ? 0u : 1u, Window = on ? w : IntPtr.Zero }, new RawDevice { Page = 1, Use = 6, Flags = on ? 0u : 1u, Window = on ? w : IntPtr.Zero } }; RegisterRawInputDevices(d, 2, (uint)Marshal.SizeOf(typeof(RawDevice))); }
        void Run()
        {
            try { ear = new Ear { Heard = Hear }; ear.CreateHandle(new CreateParams { Parent = new IntPtr(-3) }); Set(ear.Handle, true); at = ear.Handle; Application.Run(); Set(ear.Handle, false); ear.DestroyHandle(); }
            catch (Exception ex) { Program.Log(ex, quiet: true); } finally { Marshal.FreeHGlobal(buf); }
        }

        string IdOf(IntPtr device) { if (ids.TryGetValue(device, out var s)) return s; s = device == IntPtr.Zero ? "" : GearList.Numbers(GearReader.NameOf(device), out int v, out int p) ? v.ToString("X4") + ":" + p.ToString("X4") : ""; ids[device] = s; return s; }
        void Hear(IntPtr h)
        {
            uint size = 256; int head = IntPtr.Size == 8 ? 24 : 16; if (GetRawInputData(h, 0x10000003, buf, ref size, (uint)head) == uint.MaxValue) return; double t = Stopwatch.GetTimestamp() * Tick; int type = *(int*)buf; var device = *(IntPtr*)((byte*)buf + 8); byte* p = (byte*)buf + head;
            lock (Gate)
                if (type == 0)
                {
                    ushort flags = *(ushort*)p, keys = *(ushort*)(p + 4); int dx = *(int*)(p + 12), dy = *(int*)(p + 16); if ((dx | dy) != 0) { string id = IdOf(device); if (id != Mouse) { Mouse = id; Rate.Clear(); } Rate.Add(t); if ((flags & 1) == 0) Path += Math.Sqrt((double)dx * dx + (double)dy * dy); }
                    for (int i = 0; i < 5; i++) { if ((keys & 1 << i * 2) != 0) Buttons.Down(i, t); if ((keys & 2 << i * 2) != 0) Buttons.Up(i, t); } if ((keys & 0x400) != 0) Wheel.Turn(*(short*)(p + 6), t);
                }
                else if (type == 1)
                {
                    int code = *(ushort*)p, flags = *(ushort*)(p + 2), vk = *(ushort*)(p + 6); if (vk == 0xFF || code == 0) return; if ((flags & 4) != 0) code = 0x145; else if (code == 0x45 && vk == 0x13) code = 0x145; else if ((flags & 2) != 0) code |= 0x100; // Pause is the odd one out
                    string id = IdOf(device); if (id.Length > 0) Keyboard = id; if ((flags & 1) == 0) { Keys.Down(code, t); LastKey = code; } else Keys.Up(code, t);
                }
        }
        public void Clear() { lock (Gate) { Rate.Clear(); Buttons.Clear(); Keys.Clear(); Wheel.Clear(); LastKey = -1; Path = 0; } }
        public void Dispose() { for (int i = 0; at == IntPtr.Zero && i < 100 && thread.IsAlive; i++) Thread.Sleep(5); if (at != IntPtr.Zero) Native.PostMessage(at, 0x8001, IntPtr.Zero, IntPtr.Zero); thread.Join(500); }
    }
}
