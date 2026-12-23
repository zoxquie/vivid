using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace Vivid
{
    public sealed class PadSettings
    {
        /// <summary>Open the quick menu from the controller while a game is in front.</summary>
        public bool Menu { get; set; } = true;
        /// <summary>0: View and Menu together, 1: both sticks pressed in, 2: View held for a moment.</summary>
        public int Combo { get; set; }
        /// <summary>One message when its battery gets low.</summary>
        public bool Battery { get; set; } = true;
        public void Sanitize() { Combo = Math.Max(0, Math.Min(2, Combo)); }
    }

    [Flags]
    public enum PadKeys { None = 0, Up = 1, Down = 2, Left = 4, Right = 8, Menu = 16, View = 32, L3 = 64, R3 = 128, LB = 256, RB = 512, A = 0x1000, B = 0x2000, X = 0x4000, Y = 0x8000 }

    /// <summary>What a controller says right now. Sticks go from -1 to 1 with up as plus, triggers from 0 to 1.</summary>
    public struct PadState { public PadKeys Keys; public float LX, LY, RX, RY, LT, RT; }

    public enum PadPower { Unknown, Wired, Empty, Low, Medium, Full }

    public interface IPadSource
    {
        /// <summary>Looks for a controller. May take a moment, so not on the window's own thread. Null when there's none.</summary>
        PadInfo Find();
        bool Read(PadInfo p, out PadState s);
        PadPower Power(PadInfo p);
        void Buzz(PadInfo p, float strong, float light);
    }
    public sealed class PadInfo { public string Name = ""; public int Slot; public bool Xbox = true, Sony; public int[] Lo, Hi; }

    /// <summary>
    /// Xbox-style controllers through Windows' own XInput, the others through its older joystick interface. It only ever
    /// reads what the controller says (and makes it buzz for the test); nothing is pressed for you.
    /// </summary>
    public sealed class WindowsPads : IPadSource
    {
        [StructLayout(LayoutKind.Sequential)] struct XPad { public ushort Buttons; public byte LT, RT; public short LX, LY, RX, RY; }
        [StructLayout(LayoutKind.Sequential)] struct XState { public uint Packet; public XPad Pad; }
        [StructLayout(LayoutKind.Sequential)] struct XBuzz { public ushort Strong, Light; }
        [StructLayout(LayoutKind.Sequential)] struct XBattery { public byte Kind, Level; }
        [DllImport("xinput1_4.dll")] static extern int XInputGetState(int slot, out XState s);
        [DllImport("xinput1_4.dll")] static extern int XInputSetState(int slot, ref XBuzz b);
        [DllImport("xinput1_4.dll")] static extern int XInputGetBatteryInformation(int slot, byte what, out XBattery b);

        [StructLayout(LayoutKind.Sequential)] struct JoyInfo { public int Size, Flags, X, Y, Z, R, U, V, Buttons, Count, Pov, A, B; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct JoyCaps
        {
            public ushort Maker, Product; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name; public int X0, X1, Y0, Y1, Z0, Z1, Buttons, PeriodMin, PeriodMax, R0, R1, U0, U1, V0, V1, Caps, MaxAxes, Axes, MaxButtons;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Key; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Oem;
        }
        [DllImport("winmm.dll")] static extern int joyGetPosEx(int id, ref JoyInfo i);
        [DllImport("winmm.dll", CharSet = CharSet.Unicode)] static extern int joyGetDevCapsW(IntPtr id, out JoyCaps c, int size);

        public PadInfo Find()
        {
            try { for (int i = 0; i < 4; i++) if (XInputGetState(i, out _) == 0) return new PadInfo { Slot = i, Name = "Xbox controller" }; } catch (DllNotFoundException) { } catch (EntryPointNotFoundException) { }
            for (int i = 0; i < 16; i++)
            {
                var j = New(); if (joyGetPosEx(i, ref j) != 0 || joyGetDevCapsW((IntPtr)i, out var c, Marshal.SizeOf(typeof(JoyCaps))) != 0 || c.Axes < 2) continue; bool sony = c.Maker == 0x054C;
                return new PadInfo { Slot = i, Xbox = false, Sony = sony, Name = sony ? (c.Product == 0x0CE6 || c.Product == 0x0DF2 ? "PlayStation 5 controller" : "PlayStation controller") : c.Maker == 0x057E ? "Nintendo controller" : "Controller", Lo = new[] { c.X0, c.Y0, c.Z0, c.R0, c.U0, c.V0 }, Hi = new[] { c.X1, c.Y1, c.Z1, c.R1, c.U1, c.V1 } };
            }
            return null;
        }
        static JoyInfo New() => new JoyInfo { Size = Marshal.SizeOf(typeof(JoyInfo)), Flags = 0xFF };

        public bool Read(PadInfo p, out PadState s)
        {
            s = default;
            try
            {
                if (p.Xbox) { if (XInputGetState(p.Slot, out var x) != 0) return false; s = FromXbox(x.Pad.Buttons, x.Pad.LT, x.Pad.RT, x.Pad.LX, x.Pad.LY, x.Pad.RX, x.Pad.RY); return true; }
                var j = New(); if (joyGetPosEx(p.Slot, ref j) != 0) return false; s = FromJoystick(p, new[] { j.X, j.Y, j.Z, j.R, j.U, j.V }, j.Buttons, j.Pov); return true;
            }
            catch { return false; }
        }
        static float Axis(short v) => Math.Max(-1, v / 32767f);
        public static PadState FromXbox(int keys, byte lt, byte rt, short lx, short ly, short rx, short ry) => new PadState { Keys = (PadKeys)(keys & 0xF3FF), LT = lt / 255f, RT = rt / 255f, LX = Axis(lx), LY = Axis(ly), RX = Axis(rx), RY = Axis(ry) };
        // Square Cross Circle Triangle L1 R1 L2 R2 Share Options L3 R3
        static readonly PadKeys[] SonyKeys = { PadKeys.X, PadKeys.A, PadKeys.B, PadKeys.Y, PadKeys.LB, PadKeys.RB, 0, 0, PadKeys.View, PadKeys.Menu, PadKeys.L3, PadKeys.R3 };
        public static PadState FromJoystick(PadInfo p, int[] at, int buttons, int pov)
        {
            float V(int i) { double lo = p.Lo[i], hi = p.Hi[i]; return hi <= lo ? 0 : (float)Math.Max(-1, Math.Min(1, (at[i] - lo) / (hi - lo) * 2 - 1)); }
            var s = new PadState { LX = V(0), LY = -V(1), RX = V(2), RY = -V(3) }; if (p.Sony) { s.LT = (V(4) + 1) / 2; s.RT = (V(5) + 1) / 2; for (int i = 0; i < SonyKeys.Length; i++) if ((buttons & 1 << i) != 0) s.Keys |= SonyKeys[i]; }
            if (pov >= 0 && pov < 36000) { int d = (pov + 2250) / 4500 % 8; if (d == 7 || d <= 1) s.Keys |= PadKeys.Up; if (d >= 1 && d <= 3) s.Keys |= PadKeys.Right; if (d >= 3 && d <= 5) s.Keys |= PadKeys.Down; if (d >= 5) s.Keys |= PadKeys.Left; }
            return s;
        }

        public PadPower Power(PadInfo p) { if (!p.Xbox) return PadPower.Unknown; try { return XInputGetBatteryInformation(p.Slot, 0, out var b) != 0 ? PadPower.Unknown : PowerOf(b.Kind, b.Level); } catch { return PadPower.Unknown; } }
        public static PadPower PowerOf(int kind, int level) => kind == 1 ? PadPower.Wired : (kind == 2 || kind == 3) && level >= 0 && level <= 3 ? PadPower.Empty + level : PadPower.Unknown;
        public void Buzz(PadInfo p, float strong, float light) { if (!p.Xbox) return; var b = new XBuzz { Strong = (ushort)(65535 * strong), Light = (ushort)(65535 * light) }; try { XInputSetState(p.Slot, ref b); } catch { } }
    }

    /// <summary>One press from a held direction: right away, then again and again after a moment, like a keyboard.</summary>
    public sealed class PadRepeat
    {
        PadKeys held; double next;
        public PadKeys Step(PadState s, double now)
        {
            // the left stick works like the arrows
            var k = s.Keys & (PadKeys.Up | PadKeys.Down | PadKeys.Left | PadKeys.Right); if (k == 0) { if (Math.Abs(s.LY) > .6f && Math.Abs(s.LY) >= Math.Abs(s.LX)) k = s.LY > 0 ? PadKeys.Up : PadKeys.Down; else if (Math.Abs(s.LX) > .6f) k = s.LX > 0 ? PadKeys.Right : PadKeys.Left; }
            if ((k & (PadKeys.Up | PadKeys.Down)) != 0) k &= PadKeys.Up | PadKeys.Down; if (k == 0) { held = 0; return 0; }
            if (k != held) { held = k; next = now + .38; return k; } if (now < next) return 0; next = now + .11; return k;
        }
    }

    /// <summary>What a stick does while nobody touches it, and how far out it gets.</summary>
    public sealed class StickTest
    {
        double sx, sy; int n; public float Most; public readonly float[] Edge = new float[36];
        public void Rest(float x, float y) { sx += x; sy += y; n++; Most = Math.Max(Most, Length(x, y)); }
        public void Reach(float x, float y) { float r = Length(x, y); if (r < .5f) return; int i = (int)((Math.Atan2(y, x) / (2 * Math.PI) + 1) % 1 * 36) % 36; Edge[i] = Math.Max(Edge[i], r); }
        static float Length(float x, float y) => (float)Math.Sqrt(x * x + y * y);
        public int Count => n;
        /// <summary>Where it rests, as a share of the whole way.</summary>
        public float Offset => n == 0 ? 0 : Length((float)(sx / n), (float)(sy / n));
        public bool Around => Edge.All(e => e > 0); public float Weakest => Edge.Min();
        /// <summary>The smallest dead zone that hides it, in percent.</summary>
        public int DeadZone => Math.Max(3, (int)Math.Ceiling(Most * 100) + 2);
        /// <summary>0 fine, 1 a little, 2 drifts.</summary>
        public int Level => Most < .08f ? 0 : Most < .16f ? 1 : 2;
        public string Words => n == 0 ? "" : Level == 0 ? "No drift. It rests " + Math.Round(Offset * 100) + "% off the middle, which every game ignores." : (Level == 1 ? "A little: " : "It drifts: ") + "it rests up to " + Math.Round(Most * 100) + "% off the middle. A " + DeadZone + "% dead zone hides it.";
    }

    /// <summary>Keeps an eye on the controller: only while a game is in front or its page is open, and mostly asleep without one.</summary>
    public sealed class PadWatch : IDisposable
    {
        readonly AppController ctl; public IPadSource Source; readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 50 };
        public PadInfo Pad { get; private set; } public PadState Now { get; private set; } public PadPower Power { get; private set; } int looking; DateTime looked, asked; bool told, down; double since; PadState last; readonly PadRepeat repeat = new PadRepeat(); readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
        /// <summary>The Controller page is open.</summary>
        public bool Shown { get => shown; set { if (shown == value) return; shown = value; looked = default; Sync(); } } bool shown; public Action Moved;

        public PadWatch(AppController c, IPadSource s = null) { ctl = c; Source = s ?? (Native.IsWindows ? new WindowsPads() : null); timer.Tick += (o, e) => Tick(clock.Elapsed.TotalSeconds); }
        PadSettings T => ctl.Settings.Pad;
        bool Wanted => Source != null && (shown || ctl.Quick?.Open == true || ctl.GameInFront && (T.Menu || T.Battery));
        public void Sync() { if (Wanted == timer.Enabled) return; if (Wanted) { looked = default; timer.Interval = 50; timer.Start(); } else { timer.Stop(); down = false; } }

        /// <summary>Asking about empty places can take Windows a while, so that happens elsewhere.</summary>
        void Look()
        {
            if ((DateTime.UtcNow - looked).TotalSeconds < (shown ? 1.5 : 6) || Interlocked.CompareExchange(ref looking, 1, 0) != 0) return; looked = DateTime.UtcNow; var ui = SynchronizationContext.Current; var src = Source;
            void Got(PadInfo p) { looking = 0; Pad = p; asked = default; if (p != null) Moved?.Invoke(); }
            if (ui == null) { Got(src.Find()); return; }
            ThreadPool.QueueUserWorkItem(_ => { PadInfo p = null; try { p = src.Find(); } catch (Exception ex) { Program.Log(ex, quiet: true); } ui.Post(o => Got(p), null); });
        }

        public void Tick(double now)
        {
            if (!Wanted) { timer.Stop(); return; }
            if (Pad == null) { timer.Interval = 500; Look(); return; }
            if (!Source.Read(Pad, out var s)) { Pad = null; Now = default; Power = PadPower.Unknown; told = false; looked = default; Moved?.Invoke(); return; }
            Now = s; bool open = ctl.Quick?.Open == true; timer.Interval = shown || open ? 15 : 50;
            if ((DateTime.UtcNow - asked).TotalSeconds > (shown ? 5 : 60)) { asked = DateTime.UtcNow; Power = Source.Power(Pad); if (Power == PadPower.Medium || Power == PadPower.Full || Power == PadPower.Wired) told = false; else if ((Power == PadPower.Low || Power == PadPower.Empty) && !told && T.Battery) { told = true; ctl.ShowOsd("Controller battery low", Power == PadPower.Empty ? "it's about to turn off" : "plug it in soon", Theme.Amber, -1, 6000); } }
            if (shown) Moved?.Invoke();
            if (T.Menu && (ctl.GameInFront || open)) Menu(s, now, open); last = s;
        }

        void Menu(PadState s, double now, bool open)
        {
            PadKeys New(PadKeys k) => (s.Keys & k) & ~last.Keys;
            // held for a moment, so a game that uses the same buttons alone doesn't open it by accident
            var want = T.Combo == 1 ? PadKeys.L3 | PadKeys.R3 : T.Combo == 2 ? PadKeys.View : PadKeys.View | PadKeys.Menu; bool hold = (s.Keys & want) == want; if (!hold) { since = now; down = false; }
            else if (!down && now - since >= (T.Combo == 2 ? .6 : .18)) { down = true; ctl.Quick.Toggle(fromPad: true); return; }
            if (!open) return; var k = repeat.Step(s, now); if (k == PadKeys.Up) ctl.Quick.Press(0, -1); else if (k == PadKeys.Down) ctl.Quick.Press(0, 1); else if (k == PadKeys.Left) ctl.Quick.Press(-1, 0); else if (k == PadKeys.Right) ctl.Quick.Press(1, 0);
            if (New(PadKeys.A) != 0) ctl.Quick.Press(1, 0); if (New(PadKeys.B) != 0) ctl.Quick.Close();
        }

        public void Buzz(float strong, float light, int ms) { var p = Pad; if (p == null) return; Source.Buzz(p, strong, light); var t = new System.Windows.Forms.Timer { Interval = ms }; t.Tick += (o, e) => { t.Stop(); t.Dispose(); Source.Buzz(p, 0, 0); }; t.Start(); }
        public void Demo(PadInfo p, PadState s, PadPower w) { Pad = p; Now = s; Power = w; }
        public void Dispose() { timer.Dispose(); }
    }
}
