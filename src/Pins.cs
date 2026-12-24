using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace Vivid
{
    /// <summary>A window of another program that could be pinned.</summary>
    public sealed class PinWindow { public long Handle; public int Pid; public string Program = "", Title = ""; }

    /// <summary>How that window was before it was pinned, so it can be put back, even after a crash.</summary>
    public sealed class PinBefore
    {
        public long Handle { get; set; }
        public int Pid { get; set; }
        public string Program { get; set; } = "";
        public int Style { get; set; }
        public bool Top { get; set; }
        /// <summary>-1: it had no see-through setting of its own.</summary>
        public int Alpha { get; set; } = -1;
        /// <summary>Normal, minimized or maximized, as Windows counts them, and its place while normal.</summary>
        public int Show { get; set; } = 1;
        public int[] Place { get; set; } = new int[4];
        /// <summary>Where it was on the screen: left, top, width, height.</summary>
        public int[] At { get; set; } = new int[4];
    }

    /// <summary>Where a program's window goes, in shares of the screen, so it fits every size.</summary>
    public sealed class PinSpot
    {
        public double X { get; set; } = .66; public double Y { get; set; } = .03; public double W { get; set; } = .32; public double H { get; set; } = .34;
        /// <summary>Percent. 100 is solid.</summary>
        public int Solid { get; set; } = 100;
        /// <summary>The mouse goes through it, to the game.</summary>
        public bool Through { get; set; }
        public void Sanitize()
        {
            double C(double v, double a, double b, double d) => double.IsNaN(v) || double.IsInfinity(v) ? d : Math.Max(a, Math.Min(b, v)); W = C(W, .08, 1, .32); H = C(H, .08, 1, .34); X = C(X, 0, 1 - W, .66); Y = C(Y, 0, 1 - H, .03); Solid = Math.Max(20, Math.Min(100, Solid));
        }
        public Rectangle On(Rectangle s) => new Rectangle(s.X + (int)Math.Round(X * s.Width), s.Y + (int)Math.Round(Y * s.Height), (int)Math.Round(W * s.Width), (int)Math.Round(H * s.Height));
        /// <summary>Into a corner: 0 to 3 for left top, right top, left bottom, right bottom. The size stays.</summary>
        public void Corner(int c) { const double m = .012; X = c % 2 == 0 ? m : 1 - W - m; Y = c < 2 ? m * 1.7 : 1 - H - m * 1.7; Sanitize(); }
        public PinSpot Copy() => new PinSpot { X = X, Y = Y, W = W, H = H, Solid = Solid, Through = Through };
    }

    public sealed class PinSettings
    {
        /// <summary>The last place of each program's window.</summary>
        public Dictionary<string, PinSpot> Spots { get; set; } = new Dictionary<string, PinSpot>();
        /// <summary>Windows that still have to be put back.</summary>
        public List<PinBefore> Owed { get; set; } = new List<PinBefore>();
        /// <summary>Let go of everything when the game closes.</summary>
        public bool LetGo { get; set; } = true;
        public void Sanitize() { Spots = Spots ?? new Dictionary<string, PinSpot>(); foreach (var k in Spots.Where(s => s.Value == null).Select(s => s.Key).ToList()) Spots.Remove(k); foreach (var s in Spots.Values) s.Sanitize(); if (Spots.Count > 60) Spots.Clear(); Owed = (Owed ?? new List<PinBefore>()).Where(o => o != null && o.Handle != 0 && o.Place?.Length == 4 && o.At?.Length == 4).Take(12).ToList(); }
    }

    public interface IPinSystem
    {
        List<PinWindow> Open();
        PinWindow Front();
        /// <summary>It's still the same window of the same program.</summary>
        bool Alive(PinBefore b);
        PinBefore Read(PinWindow w);
        /// <summary>False when Windows doesn't allow it.</summary>
        bool Put(PinBefore b, Rectangle at, int solid, bool through);
        void Keep(PinBefore b);
        void Back(PinBefore b);
        Rectangle Screen(IntPtr game);
    }

    public sealed class WindowsPins : IPinSystem
    {
        delegate bool EnumProc(IntPtr hwnd, IntPtr param);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc proc, IntPtr param); [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h); [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h); [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint cmd); [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow(); [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, uint how);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder t, int max); [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder t, int max); [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll", SetLastError = true)] static extern int GetWindowLong(IntPtr h, int i); [DllImport("user32.dll", SetLastError = true)] static extern int SetWindowLong(IntPtr h, int i, int v); [DllImport("user32.dll")] static extern bool GetLayeredWindowAttributes(IntPtr h, out uint key, out byte alpha, out uint flags); [DllImport("user32.dll", SetLastError = true)] static extern bool SetLayeredWindowAttributes(IntPtr h, uint key, byte alpha, uint flags);
        [StructLayout(LayoutKind.Sequential)] struct Placement { public int Size, Flags, Show, MinX, MinY, MaxX, MaxY, L, T, R, B; } [StructLayout(LayoutKind.Sequential)] struct Edges { public int L, T, R, B; }
        [DllImport("user32.dll")] static extern bool GetWindowPlacement(IntPtr h, ref Placement p); [DllImport("user32.dll")] static extern bool SetWindowPlacement(IntPtr h, ref Placement p); [DllImport("user32.dll")] static extern bool RedrawWindow(IntPtr h, IntPtr r, IntPtr region, uint flags); [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out Edges r);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out int value, int size); [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out Edges value, int size);
        const int EX = -20, Layered = 0x80000, Through = 0x20, Topmost = 8, Tool = 0x80; static readonly int me = Process.GetCurrentProcess().Id;

        static readonly HashSet<string> Not = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "ApplicationFrameHost_", "TextInputHost", "ShellExperienceHost", "StartMenuExperienceHost", "SearchHost", "SearchApp", "LockApp" };
        static PinWindow Of(IntPtr h)
        {
            GetWindowThreadProcessId(h, out uint pid); if (pid == 0 || pid == me) return null; var c = new StringBuilder(80); GetClassName(h, c, 80); string cls = c.ToString(); if (cls == "Progman" || cls == "WorkerW" || cls == "Shell_TrayWnd") return null; var t = new StringBuilder(200); GetWindowText(h, t, 200); if (t.Length == 0) return null;
            string name; try { using (var p = Process.GetProcessById((int)pid)) name = p.ProcessName; } catch { return null; } return Not.Contains(name) ? null : new PinWindow { Handle = (long)h, Pid = (int)pid, Program = name, Title = Words.Line(t.ToString()) };
        }
        public List<PinWindow> Open()
        {
            var l = new List<PinWindow>(); EnumWindows((h, _) => { if (IsWindowVisible(h) && GetWindow(h, 4) == IntPtr.Zero && (GetWindowLong(h, EX) & Tool) == 0 && !(DwmGetWindowAttribute(h, 14, out int cloaked, 4) == 0 && cloaked != 0)) { var w = Of(h); if (w != null) l.Add(w); } return true; }, IntPtr.Zero); return l;
        }
        public PinWindow Front() { var h = GetForegroundWindow(); h = h == IntPtr.Zero ? h : GetAncestor(h, 2); return h == IntPtr.Zero ? null : Of(h); }
        public bool Alive(PinBefore b) { var h = (IntPtr)b.Handle; if (!IsWindow(h)) return false; GetWindowThreadProcessId(h, out uint pid); return pid == b.Pid; }

        public PinBefore Read(PinWindow w)
        {
            var h = (IntPtr)w.Handle; int ex = GetWindowLong(h, EX); var p = new Placement { Size = 44 }; GetWindowPlacement(h, ref p); int alpha = -1; if ((ex & Layered) != 0 && GetLayeredWindowAttributes(h, out _, out byte a, out uint f) && (f & 2) != 0) alpha = a; GetWindowRect(h, out var o);
            return new PinBefore { Handle = w.Handle, Pid = w.Pid, Program = w.Program, Style = ex, Top = (ex & Topmost) != 0, Alpha = alpha, Show = p.Show, Place = new[] { p.L, p.T, p.R, p.B }, At = new[] { o.L, o.T, o.R - o.L, o.B - o.T } };
        }
        public bool Put(PinBefore b, Rectangle at, int solid, bool through)
        {
            var h = (IntPtr)b.Handle; var p = new Placement { Size = 44 }; if (GetWindowPlacement(h, ref p) && p.Show != 1) Native.ShowWindow(h, 4 /* its normal size, without going there */);
            // Windows 10 and 11 count an unseen edge as part of a window: add it, so the part you see lands where it should
            if (GetWindowRect(h, out var o) && DwmGetWindowAttribute(h, 9, out Edges s, 16) == 0 && s.R > s.L) at = Rectangle.FromLTRB(at.Left - (s.L - o.L), at.Top - (s.T - o.T), at.Right + (o.R - s.R), at.Bottom + (o.B - s.B));
            if (!Native.SetWindowPos(h, Native.HWND_TOPMOST, at.X, at.Y, at.Width, at.Height, Native.SWP_NOACTIVATE | 0x4000 /* don't wait for it */)) return false;
            int ex = GetWindowLong(h, EX), want = solid >= 100 && !through && (b.Style & Layered) == 0 ? ex & ~(Layered | Through) : (ex | Layered) & ~Through | (through ? Through : b.Style & Through); if (want != ex) { SetWindowLong(h, EX, want); if (GetWindowLong(h, EX) == ex) return !through && solid >= 100; }
            if ((want & Layered) != 0) SetLayeredWindowAttributes(h, 0, (byte)(255 * solid / 100), 2); else RedrawWindow(h, IntPtr.Zero, IntPtr.Zero, 0x485); return true;
        }
        public void Keep(PinBefore b) => Native.SetWindowPos((IntPtr)b.Handle, Native.HWND_TOPMOST, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | 0x4000);
        public void Back(PinBefore b)
        {
            if (!Alive(b)) return; var h = (IntPtr)b.Handle; int ex = GetWindowLong(h, EX), want = ex & ~(Layered | Through) | b.Style & (Layered | Through); if (b.Alpha >= 0 || (want & Layered) != 0) SetLayeredWindowAttributes(h, 0, (byte)(b.Alpha >= 0 ? b.Alpha : 255), 2); if (want != ex) SetWindowLong(h, EX, want);
            bool still = b.Show == 1 && b.At[2] > 0 && b.At[3] > 0; Native.SetWindowPos(h, b.Top ? Native.HWND_TOPMOST : new IntPtr(-2), b.At[0], b.At[1], b.At[2], b.At[3], (still ? 0 : Native.SWP_NOMOVE | Native.SWP_NOSIZE) | Native.SWP_NOACTIVATE | 0x4000);
            if (!still) { var p = new Placement { Size = 44, Flags = 4, Show = b.Show == 3 ? 3 : b.Show == 2 ? 7 : 4, L = b.Place[0], T = b.Place[1], R = b.Place[2], B = b.Place[3] }; SetWindowPlacement(h, ref p); } RedrawWindow(h, IntPtr.Zero, IntPtr.Zero, 0x485);
        }
        public Rectangle Screen(IntPtr game) => (game != IntPtr.Zero ? System.Windows.Forms.Screen.FromHandle(game) : System.Windows.Forms.Screen.PrimaryScreen).Bounds;
    }

    /// <summary>For tests and previews.</summary>
    public sealed class PretendPins : IPinSystem
    {
        public List<PinWindow> All = new List<PinWindow>(); public PinWindow InFront; public bool Refuse; public readonly Dictionary<long, (Rectangle at, int solid, bool through)> Now = new Dictionary<long, (Rectangle, int, bool)>(); public readonly List<long> PutBack = new List<long>();
        public List<PinWindow> Open() => All.ToList(); public PinWindow Front() => InFront; public bool Alive(PinBefore b) => All.Any(w => w.Handle == b.Handle && w.Pid == b.Pid); public PinBefore Read(PinWindow w) => new PinBefore { Handle = w.Handle, Pid = w.Pid, Program = w.Program };
        public bool Put(PinBefore b, Rectangle at, int solid, bool through) { if (Refuse) return false; Now[b.Handle] = (at, solid, through); return true; } public void Keep(PinBefore b) { } public void Back(PinBefore b) { Now.Remove(b.Handle); PutBack.Add(b.Handle); } public Rectangle Screen(IntPtr game) => new Rectangle(0, 0, 1920, 1080);
    }

    /// <summary>Keeps windows of other programs over the game: a map, a guide, a video, a chat. The game's own window is never touched.</summary>
    public sealed class Pins : IDisposable
    {
        public sealed class Pin { public PinWindow W; public PinBefore Before; public PinSpot Spot; }
        readonly AppController ctl; public IPinSystem Sys; readonly Timer timer = new Timer { Interval = 1500 }; public readonly List<Pin> All = new List<Pin>(); public bool Hidden { get; private set; } string game = ""; public const int Most = 6;
        PinSettings S => ctl.Settings.Pins; public event Action Changed;
        public Pins(AppController c) { ctl = c; Sys = Native.IsWindows ? new WindowsPins() : (IPinSystem)new PretendPins(); timer.Tick += (s, e) => Tick(); }

        /// <summary>After a crash: windows that were still pinned go back to normal.</summary>
        public void Start() { if (S.Owed.Count == 0) return; foreach (var b in S.Owed) try { if (Sys.Alive(b)) Sys.Back(b); } catch (Exception ex) { Program.Log(ex, quiet: true); } S.Owed.Clear(); ctl.SaveSoon(); }
        bool IsGame(PinWindow w) => GameWatch.Matches(ctl.Settings.Games, w.Program);
        public List<PinWindow> Choices() => Sys.Open().Where(w => !IsGame(w) && All.All(p => p.W.Handle != w.Handle)).OrderBy(w => w.Program, StringComparer.OrdinalIgnoreCase).ToList();
        Rectangle Where => Sys.Screen(ctl.GameInFront ? ctl.Games.FrontWindow : IntPtr.Zero);

        PinSpot NewSpot(string program)
        {
            if (S.Spots.TryGetValue(program, out var was)) return was.Copy(); var s = new PinSpot(); foreach (int c in new[] { 1, 3, 0, 2 }) { s.Corner(c); if (All.All(p => !new RectangleF((float)p.Spot.X, (float)p.Spot.Y, (float)p.Spot.W, (float)p.Spot.H).IntersectsWith(new RectangleF((float)s.X, (float)s.Y, (float)s.W, (float)s.H)))) return s; } s.Corner(1); return s;
        }

        /// <summary>"" when it worked, otherwise why not.</summary>
        public string Add(PinWindow w)
        {
            if (w == null) return "There's no window to pin"; if (IsGame(w)) return "That's your game. Pin something over it instead"; if (All.Any(p => p.W.Handle == w.Handle)) return "It's already pinned"; if (All.Count >= Most) return "Six windows is the most";
            var b = Sys.Read(w); S.Owed.Add(b); ctl.SaveNow(); var pin = new Pin { W = w, Before = b, Spot = NewSpot(w.Program) }; // written down first, so nothing can leave it stuck
            if (!Put(pin)) { Sys.Back(b); S.Owed.Remove(b); ctl.SaveNow(); return "Windows doesn't let it be pinned. Programs run as administrator can't be"; }
            All.Add(pin); game = ctl.Runs.Running; timer.Start(); Changed?.Invoke(); return "";
        }
        bool Put(Pin p) { p.Spot.Sanitize(); try { return Sys.Put(p.Before, p.Spot.On(Where), Hidden ? 1 : p.Spot.Solid, Hidden || p.Spot.Through); } catch (Exception ex) { Program.Log(ex, quiet: true); return false; } }
        /// <summary>Its place, see-through or click-through was changed.</summary>
        public void Edited(Pin p) { Put(p); S.Spots[p.W.Program] = p.Spot.Copy(); ctl.SaveSoon(); }
        public void Remove(Pin p) { if (!All.Remove(p)) return; try { Sys.Back(p.Before); } catch (Exception ex) { Program.Log(ex, quiet: true); } S.Owed.RemoveAll(o => o.Handle == p.Before.Handle); if (All.Count == 0) { timer.Stop(); Hidden = false; } ctl.SaveSoon(); Changed?.Invoke(); }
        public void Clear() { foreach (var p in All.ToList()) Remove(p); }

        public void Tick()
        {
            bool gone = false; foreach (var p in All.ToList()) if (!Sys.Alive(p.Before)) { All.Remove(p); S.Owed.RemoveAll(o => o.Handle == p.Before.Handle); gone = true; } else if (!Hidden && ctl.GameInFront) Sys.Keep(p.Before);
            string now = ctl.Runs.Running; if (game.Length > 0 && now.Length == 0 && S.LetGo && All.Count > 0) { Clear(); return; } if (now.Length > 0) game = now; if (All.Count == 0) { timer.Stop(); Hidden = false; } if (gone) { ctl.SaveSoon(); Changed?.Invoke(); }
        }

        // ---------------- keys ----------------

        public void ToggleFront()
        {
            var w = Sys.Front(); var p = w == null ? null : All.FirstOrDefault(x => x.W.Handle == w.Handle); if (p != null) { Remove(p); ctl.ShowOsd("Not pinned anymore", BoostPage.Pretty(w.Program), Theme.TextMuted); return; }
            string bad = w != null && IsGame(w) ? "go to the window you want, then press it there" : Add(w); ctl.ShowOsd(bad.Length == 0 ? "Pinned" : "Not pinned", bad.Length == 0 ? BoostPage.Pretty(w.Program) : bad, bad.Length == 0 ? Theme.Green : Theme.Amber, -1, bad.Length == 0 ? 0 : 4000);
        }
        public void ToggleHidden() { if (All.Count == 0) { ctl.ShowOsd("Nothing is pinned", "", Theme.Amber); return; } Hidden = !Hidden; foreach (var p in All) Put(p); ctl.ShowOsd(Hidden ? "Pinned windows hidden" : "Pinned windows back", "", Hidden ? Theme.TextMuted : Theme.Green); Changed?.Invoke(); }
        public void ToggleThrough() { if (All.Count == 0) { ctl.ShowOsd("Nothing is pinned", "", Theme.Amber); return; } bool on = All.Any(p => !p.Spot.Through); foreach (var p in All) { p.Spot.Through = on; Edited(p); } ctl.ShowOsd(on ? "Clicks go to the game" : "Clicks go to pinned windows", "", Theme.Accent); Changed?.Invoke(); }
        public void Fade(double by) { if (All.Count == 0) { ctl.ShowOsd("Nothing is pinned", "", Theme.Amber); return; } foreach (var p in All) { p.Spot.Solid = Math.Max(20, Math.Min(100, p.Spot.Solid + (int)Math.Round(by * 100))); Edited(p); } double v = All.Average(p => p.Spot.Solid) / 100; ctl.ShowOsd("Pinned windows", Math.Round(v * 100) + "% solid", Theme.Accent, v); }
        public void Dispose() { timer.Dispose(); Clear(); }
    }

    public sealed class PinPage : FlowPage
    {
        static List<PinWindow> open = new List<PinWindow>(); static int job; bool read; Stage stage; static PinSettings T => Ctl.Settings.Pins; static Pins P => Ctl.Pins;
        public PinPage() { Title = "Pinned windows"; Subtitle = "Keep a map, a guide, a video or a chat over your game."; Split = 0.52f; Ctl.Pins.Changed += Again; }
        void Again() { if (Ui.Form?.Current == PageId.Pin) Rebuild(); }
        public static void Demo(List<PinWindow> l) => open = l;

        void Read() { if (!Native.IsWindows) return; int my = ++job; var p = P; BoostPage.Work(() => { var l = p.Choices(); return () => { if (my != job) return; string Key(List<PinWindow> x) => string.Join("|", x.Select(w => w.Handle + w.Title)); if (Key(l) == Key(open)) return; for (var w = Ui.Hover; w != null; w = w.Parent) if (w is ControlRow) return; open = l; if (Ui.Form.Current == PageId.Pin) Rebuild(); }; }); }

        /// <summary>Your screen, small, with the pinned windows on it. Drag them, or their corner.</summary>
        sealed class Stage : Widget
        {
            Pins.Pin held; bool size; PointF from; PinSpot was; public override bool Interactive => true; RectangleF Pic { get { float h = Bounds.Height - 32 * S, w = Math.Min(Bounds.Width - 32 * S, h * 16 / 9); h = w * 9 / 16; return new RectangleF(Bounds.X + (Bounds.Width - w) / 2, Bounds.Y + (Bounds.Height - h) / 2, w, h); } }
            RectangleF Of(PinSpot s) { var p = Pic; return new RectangleF(p.X + (float)s.X * p.Width, p.Y + (float)s.Y * p.Height, (float)s.W * p.Width, (float)s.H * p.Height); }
            public override Cursor Cursor => Cursors.Default;
            public override void MouseDown(PointF p, MouseButtons b) { held = P.All.LastOrDefault(x => RectangleF.Inflate(Of(x.Spot), 5 * S, 5 * S).Contains(p)); if (held == null) return; var r = Of(held.Spot); size = p.X > r.Right - 18 * S && p.Y > r.Bottom - 18 * S; from = p; was = held.Spot.Copy(); }
            public override void MouseDrag(PointF p)
            {
                if (held == null) return; var r = Pic; double dx = (p.X - from.X) / r.Width, dy = (p.Y - from.Y) / r.Height; var s = held.Spot; if (size) { s.W = Math.Min(1 - was.X, was.W + dx); s.H = Math.Min(1 - was.Y, was.H + dy); } else { s.X = was.X + dx; s.Y = was.Y + dy; } s.Sanitize(); Ui.Invalidate();
            }
            public override void MouseUp(PointF p, bool inside, MouseButtons b) { if (held != null) P.Edited(held); held = null; }
            protected override void PaintSelf(Graphics g)
            {
                Theme.Card(g, Bounds, 20); var r = Pic; var st = g.Save(); using (var c = Theme.Round(r, 12 * S)) g.SetClip(c, CombineMode.Intersect); Scene.DrawCover(g, Scene.PreviewPicture(Ctl.OnScreen, Presets.All[0]), r); using (var b = new SolidBrush(Theme.Black(P.All.Count == 0 ? 120 : 40))) g.FillRectangle(b, r); g.Restore(st); Theme.StrokeRound(g, r, 12 * S, Theme.White(40), Math.Max(1, S));
                if (P.All.Count == 0) { Theme.Txt(g, "Nothing is pinned yet", Theme.F(18, semibold: true), Color.White, new RectangleF(r.X, r.Y + r.Height / 2 - 26 * S, r.Width, 28 * S), Theme.H.Center); Theme.Txt(g, "Pick an open window below. It shows up here, to drag where you want it.", Theme.F(13), Theme.White(190), new RectangleF(r.X, r.Y + r.Height / 2 + 4 * S, r.Width, 22 * S), Theme.H.Center); return; }
                foreach (var p in P.All)
                {
                    var o = Of(p.Spot); int a = P.Hidden ? 60 : 70 + (int)(1.75 * p.Spot.Solid); float rad = 7 * S; Theme.FillRound(g, o, rad, Theme.WithAlpha(Theme.Surface2, a)); var bar = new RectangleF(o.X, o.Y, o.Width, Math.Min(18 * S, o.Height * .3f)); Theme.FillRound(g, bar, rad, Theme.WithAlpha(Theme.Accent, a / 3)); Theme.StrokeRound(g, o, rad, Theme.WithAlpha(Theme.Accent, held == p ? 255 : 170), Math.Max(1, (held == p ? 2 : 1.3f) * S));
                    Theme.Txt(g, BoostPage.Pretty(p.W.Program), Theme.F(11, semibold: true), Color.White, new RectangleF(o.X + 7 * S, bar.Y, o.Width - 14 * S, bar.Height)); if (o.Height > 54 * S) Theme.Txt(g, p.Spot.Solid + "%" + (p.Spot.Through ? ", click-through" : ""), Theme.F(11.5f), Theme.White(200), new RectangleF(o.X, o.Y + bar.Height, o.Width, o.Height - bar.Height), Theme.H.Center);
                    using (var pn = new Pen(Theme.White(180), 1.6f * S) { StartCap = LineCap.Round, EndCap = LineCap.Round }) for (int i = 0; i < 2; i++) { float d = (6 + 5 * i) * S; g.DrawLine(pn, o.Right - d, o.Bottom - 3.5f * S, o.Right - 3.5f * S, o.Bottom - d); }
                }
            }
        }

        protected override void BuildCards()
        {
            stage = SetTop(new Stage(), w => Math.Min(400 * S, w * .42f), r => stage.Bounds = r); var full = AppInfo.Name;
            foreach (var pin in P.All)
            {
                var p = pin; var c = Card(0, BoostPage.Pretty(p.W.Program), p.W.Title.Length > 30 ? p.W.Title.Substring(0, 29).TrimEnd() + "…" : p.W.Title, Icons.Layout, Theme.Accent);
                c.AddRow(new SliderRow("How solid", 20, 100, 100, 5, () => p.Spot.Solid, v => { p.Spot.Solid = (int)v; P.Edited(p); Ui.Invalidate(); }, v => Math.Round(v) + "%", SliderLook.Accent));
                c.AddRow(new ChoiceRow("Corner", 4, 34, 4, i => new[] { "Left top", "Right top", "Left bottom", "Right bottom" }[i], i => { var t = p.Spot.Copy(); t.Corner(i); return Math.Abs(t.X - p.Spot.X) + Math.Abs(t.Y - p.Spot.Y) < .004; }, i => { p.Spot.Corner(i); P.Edited(p); Ui.Invalidate(); }));
                c.AddRow(new SliderRow("Size", 15, 80, 32, 1, () => p.Spot.W * 100, v => { double k = v / 100 / p.Spot.W; p.Spot.W = v / 100; p.Spot.H *= k; P.Edited(p); Ui.Invalidate(); }, v => Math.Round(v) + "%", SliderLook.Accent));
                c.AddRow(SwitchRow("Click through it", () => "Clicks land in the game. Switch it off here or with your key to use the window again.", () => p.Spot.Through, v => { p.Spot.Through = v; P.Edited(p); Ui.Invalidate(); }));
                c.AddRow(new ControlRow("Let go", () => "It goes back to where and how it was.", new Button { Text = "Unpin", Style = BtnStyle.Secondary, OnClick = () => P.Remove(p) }, 96, 36));
            }
            var l = Card(P.All.Count > 0 ? 1 : 0, "Open windows", open.Count == 0 ? "Nothing to pin" : "Pick one", Icons.List, Theme.Green); if (open.Count == 0) l.AddRow(new ControlRow("Open something first", () => "A browser with a map or video, Discord, a text file. It shows up here within a few seconds.", new Label(), 1, 1));
            foreach (var w in open.Take(12)) { var x = w; l.AddRow(new ControlRow(BoostPage.Pretty(x.Program), () => x.Title, new Button { Text = "Pin", Style = BtnStyle.Primary, OnClick = () => { string bad = P.Add(x); if (bad.Length > 0) Ui.Form.ShowToast(bad); else { open.Remove(x); Rebuild(); } } }, 76, 36)); }
            var k = Card(1, "Keys", "While you play", Icons.Keyboard, Theme.Blue);
            k.AddRow(new ControlRow("Pin the window in front", () => "Or let go of it.", ExtrasPage.Key("pin.front"), 160, 38)); k.AddRow(new ControlRow("Hide or show them", null, ExtrasPage.Key("pin.hide"), 160, 38)); k.AddRow(new ControlRow("Clicks through on / off", null, ExtrasPage.Key("pin.through"), 160, 38)); k.AddRow(new ControlRow("More see-through", null, ExtrasPage.Key("pin.less"), 160, 38)); k.AddRow(new ControlRow("More solid", null, ExtrasPage.Key("pin.more"), 160, 38));
            var o = Card(1, "Options", "Good to know", Icons.Gear, Theme.Amber); o.AddRow(SwitchRow("Let go when the game closes", () => "Everything goes back to its own place.", () => T.LetGo, v => { T.LetGo = v; Ctl.SaveSoon(); }));
            o.FooterNote = () => "Your game has to be borderless or in a window; nothing can sit on top of exclusive fullscreen. Each program's place is remembered. If " + full + " closes, the windows go back to normal. Your viewers do see pinned windows.";
        }

        readonly Timer again = new Timer { Interval = 3000 };
        public override void Paint(Graphics g) { if (!read) { read = true; Read(); again.Tick -= Look; again.Tick += Look; again.Start(); } base.Paint(g); }
        void Look(object s, EventArgs e) { if (Showing(PageId.Pin)) Read(); else again.Stop(); }
        public override void Left() { read = false; again.Stop(); job++; } public override void Release() { Left(); again.Dispose(); Ctl.Pins.Changed -= Again; }
    }
}
