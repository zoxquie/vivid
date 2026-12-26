using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Vivid
{
    public sealed class FocusSettings
    {
        public bool On { get; set; }
        /// <summary>The Windows key does nothing while the game is in front.</summary>
        public bool WinKey { get; set; } = true;
        /// <summary>No Sticky Keys question after pressing Shift five times.</summary>
        public bool Popups { get; set; } = true;
        public bool Toasts { get; set; } = true;
        /// <summary>How dark the other screens get while you play, percent. 0: not at all.</summary>
        public int Dim { get; set; }
        /// <summary>Minutes between reminders to take a break. 0: never.</summary>
        public int Break { get; set; }
        /// <summary>A line about how it went when a game closes.</summary>
        public bool Recap { get; set; } = true;

        // How things were before they were changed, so they can be put back even after a crash. Empty: nothing to put back.
        public string ToastsBefore { get; set; } = "";
        public string QuietBefore { get; set; } = "";
        public string SpeakerBefore { get; set; } = "";
        public string SpeakerSet { get; set; } = "";
        public string MicBefore { get; set; } = "";
        public string MicSet { get; set; } = "";
        public string HdrBefore { get; set; } = "";

        public static readonly int[] Breaks = { 0, 60, 90, 120, 180 };
        public void Sanitize()
        {
            Dim = Math.Max(0, Math.Min(95, Dim)); Break = Breaks.Contains(Break) ? Break : 0;
            ToastsBefore = ToastsBefore ?? ""; QuietBefore = QuietBefore ?? ""; SpeakerBefore = SpeakerBefore ?? ""; SpeakerSet = SpeakerSet ?? ""; MicBefore = MicBefore ?? ""; MicSet = MicSet ?? ""; HdrBefore = HdrBefore ?? "";
        }
    }

    public interface IFocusSystem : IDisposable
    {
        void BlockWinKey(bool on);
        /// <summary>The Shift, Num Lock and right Shift shortcuts that open accessibility questions. Lasts until sign-out at most.</summary>
        void QuietKeys(bool on);
        /// <summary>Whether Windows shows notifications. Null: never set, which means yes.</summary>
        int? Toasts { get; set; }
        /// <summary>Windows' own "do not disturb": which of its profiles is on. "" when this Windows doesn't tell.</summary>
        string Quiet { get; set; }
        /// <summary>Pointer speed 1–20 and whether acceleration is on. Not saved in Windows, so a restart always brings yours back.</summary>
        int PointerSpeed { get; set; }
        int[] PointerCurve { get; set; }
        void Dim(Rectangle keep, int percent);
    }

    public sealed class WindowsFocus : IFocusSystem
    {
        // ---------------- the Windows key ----------------

        delegate IntPtr Hook(int code, IntPtr message, IntPtr info);
        [DllImport("user32.dll", SetLastError = true)] static extern IntPtr SetWindowsHookExW(int kind, Hook fn, IntPtr module, uint thread);
        [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr h, int code, IntPtr message, IntPtr info);
        [DllImport("user32.dll")] static extern int GetMessageW(out Msg m, IntPtr window, uint first, uint last);
        [DllImport("user32.dll")] static extern bool PostThreadMessageW(uint thread, uint message, IntPtr a, IntPtr b);
        [DllImport("user32.dll")] static extern bool PeekMessageW(out Msg m, IntPtr window, uint first, uint last, uint remove);
        [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandleW(string name);
        [StructLayout(LayoutKind.Sequential)] struct Msg { public IntPtr Window; public uint Message; public IntPtr A, B; public uint Time; public int X, Y; }

        Thread keys; uint keysId;
        public void BlockWinKey(bool on)
        {
            if (on == (keys != null)) return;
            if (!on) { PostThreadMessageW(keysId, 0x12, IntPtr.Zero, IntPtr.Zero); keys.Join(500); keys = null; return; }
            // its own thread: Windows asks here before every key press, so it has to answer right away whatever the app is doing
            var ready = new ManualResetEvent(false);
            keys = new Thread(() =>
            {
                keysId = GetCurrentThreadId(); PeekMessageW(out _, IntPtr.Zero, 0, 0, 0); ready.Set(); bool left = false, right = false; IntPtr h = IntPtr.Zero;
                Hook fn = (code, message, info) =>
                {
                    if (code == 0)
                    {
                        int key = Marshal.ReadInt32(info); bool down = message == (IntPtr)0x100 || message == (IntPtr)0x104;
                        if (key == 0x5B) { if (down) { left = true; return (IntPtr)1; } if (left) { left = false; return (IntPtr)1; } } // a press from before is let go normally
                        if (key == 0x5C) { if (down) { right = true; return (IntPtr)1; } if (right) { right = false; return (IntPtr)1; } }
                    }
                    return CallNextHookEx(h, code, message, info);
                };
                h = SetWindowsHookExW(13, fn, GetModuleHandleW(null), 0); if (h == IntPtr.Zero) return;
                while (GetMessageW(out _, IntPtr.Zero, 0, 0) > 0) { }
                UnhookWindowsHookEx(h); GC.KeepAlive(fn);
            }) { IsBackground = true, Name = "Windows key", Priority = ThreadPriority.Highest };
            keys.Start(); ready.WaitOne(1000);
        }

        // ---------------- questions about sticky keys ----------------

        [DllImport("user32.dll", SetLastError = true)] static extern bool SystemParametersInfo(uint action, uint size, [In, Out] uint[] value, uint how);
        [DllImport("user32.dll", SetLastError = true)] static extern bool SystemParametersInfo(uint action, uint a, out int value, uint how);
        [DllImport("user32.dll", SetLastError = true)] static extern bool SystemParametersInfo(uint action, uint a, IntPtr value, uint how);
        static readonly (uint get, uint set, int n)[] Access = { (0x3A, 0x3B, 2), (0x34, 0x35, 2), (0x32, 0x33, 6) }; readonly uint[][] before = new uint[3][];
        public void QuietKeys(bool on)
        {
            for (int i = 0; i < 3; i++)
            {
                var (get, set, n) = Access[i]; uint size = (uint)(n * 4);
                if (!on) { if (before[i] != null) SystemParametersInfo(set, size, before[i], 0); before[i] = null; continue; }
                if (before[i] != null) continue; var v = new uint[n]; v[0] = size; if (!SystemParametersInfo(get, size, v, 0)) continue;
                if ((v[1] & 1) != 0 || (v[1] & 4) == 0) continue; // you use it, or it doesn't ask anyway
                before[i] = (uint[])v.Clone(); v[1] &= ~4u; SystemParametersInfo(set, size, v, 0);
            }
        }

        const string Push = @"Software\Microsoft\Windows\CurrentVersion\PushNotifications";
        public int? Toasts
        {
            get { using (var k = Registry.CurrentUser.OpenSubKey(Push)) return k?.GetValue("ToastEnabled") as int?; }
            set { using (var k = Registry.CurrentUser.CreateSubKey(Push)) if (value.HasValue) k.SetValue("ToastEnabled", value.Value, RegistryValueKind.DWord); else k.DeleteValue("ToastEnabled", false); }
        }

        // the switch in Windows' notification panel; there's no official way to flip it, so it's checked afterwards
        [ComImport, Guid("6bff4732-81ec-4ffb-ae67-b6c1bc29631f"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IQuietHours { [PreserveSig] int Get([MarshalAs(UnmanagedType.LPWStr)] out string id); [PreserveSig] int Set([MarshalAs(UnmanagedType.LPWStr)] string id); }
        static T Hours<T>(Func<IQuietHours, T> f, T none)
        {
            object o = null; try { o = Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("f53321fa-34f8-4b7f-b9a3-361877cb94cf"))); return o is IQuietHours q ? f(q) : none; }
            catch (Exception ex) when (ex is COMException || ex is InvalidCastException || ex is TypeLoadException || ex is UnauthorizedAccessException) { return none; }
            finally { if (o != null && Marshal.IsComObject(o)) Marshal.ReleaseComObject(o); }
        }
        public string Quiet { get => Hours(q => q.Get(out string id) == 0 ? id ?? "" : "", ""); set => Hours(q => q.Set(value), 0); }

        public int PointerSpeed { get => SystemParametersInfo(0x70, 0, out int v, 0) && v >= 1 && v <= 20 ? v : 10; set => SystemParametersInfo(0x71, 0, new IntPtr(Math.Max(1, Math.Min(20, value))), 0); }
        [DllImport("user32.dll", SetLastError = true)] static extern bool SystemParametersInfo(uint action, uint a, [In, Out] int[] value, uint how);
        public int[] PointerCurve { get { var v = new int[3]; SystemParametersInfo(3, 0, v, 0); return v; } set => SystemParametersInfo(4, 0, value, 0); }

        // ---------------- the other screens ----------------

        sealed class Dark : Form
        {
            public Dark() { FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; BackColor = Color.Black; Text = AppInfo.Name + " dimmer"; }
            protected override bool ShowWithoutActivation => true;
            protected override CreateParams CreateParams { get { var p = base.CreateParams; p.ExStyle |= 0x20 | 0x80 | 0x08000000 | 0x80000 | 0x8; return p; } } // clicks go through, no taskbar button, never takes the focus, on top
        }
        readonly List<Dark> dark = new List<Dark>();
        public void Dim(Rectangle keep, int percent)
        {
            var want = percent <= 0 ? new List<Rectangle>() : Screen.AllScreens.Select(s => s.Bounds).Where(b => b != keep && b != SecondScreen.Taken).ToList();
            while (dark.Count > want.Count) { dark[dark.Count - 1].Close(); dark.RemoveAt(dark.Count - 1); }
            for (int i = 0; i < want.Count; i++)
            {
                if (i == dark.Count) dark.Add(new Dark()); var d = dark[i]; d.Opacity = percent / 100.0; if (!d.Visible) { d.Bounds = want[i]; d.Show(); }
                Native.SetWindowPos(d.Handle, new IntPtr(-1), want[i].X, want[i].Y, want[i].Width, want[i].Height, 0x10 /* don't activate */);
            }
        }

        public void Dispose() { BlockWinKey(false); QuietKeys(false); Dim(Rectangle.Empty, 0); }
    }

    public sealed class PretendFocus : IFocusSystem
    {
        public bool Win, Keys; public int Dark; public int? Toasts { get; set; } public string Quiet { get; set; } = ""; public int PointerSpeed { get; set; } = 10; public int[] PointerCurve { get; set; } = { 6, 10, 1 };
        public void BlockWinKey(bool on) => Win = on; public void QuietKeys(bool on) => Keys = on; public void Dim(Rectangle keep, int percent) => Dark = percent; public void Dispose() { Win = Keys = false; Dark = 0; }
    }

    /// <summary>
    /// What changes on the PC while a game runs, beside its filter and resolution: no interruptions, the right headset,
    /// the pointer, HDR and the other screens. Everything goes back when it closes, or at the next start after a crash.
    /// </summary>
    public sealed class FocusMode : IDisposable
    {
        readonly AppController ctl; public readonly IFocusSystem Sys; readonly System.Windows.Forms.Timer minute = new System.Windows.Forms.Timer { Interval = 60000 }; int told; int? speedBefore; int[] curveBefore;
        FocusSettings S => ctl.Settings.Focus;
        public FocusMode(AppController c, IFocusSystem sys) { ctl = c; Sys = sys; minute.Tick += (s, e) => Remind(DateTime.Now); }

        /// <summary>Something is being held back right now.</summary>
        public bool Active => S.On && ctl.GameInFront;

        void Try(Action a) { try { a(); } catch (Exception ex) { Program.Log(ex, quiet: true); } }

        /// <summary>Another program came to the front, a game started or closed, or a switch was flipped.</summary>
        public void Sync()
        {
            bool front = ctl.GameInFront, runs = ctl.Runs.Running.Length > 0; var g = ctl.Runs.Setup;
            Try(() => Sys.BlockWinKey(S.On && S.WinKey && front)); Try(() => Sys.QuietKeys(S.On && S.Popups && front));
            Try(() => Sys.Dim(front && Native.IsWindows ? Screen.FromHandle(ctl.Games.FrontWindow).Bounds : Rectangle.Empty, front ? S.Dim : 0));
            Try(() => Toasts(S.On && S.Toasts && runs || ctl.Stream.Live && ctl.Settings.Stream.Quiet)); Try(() => Pointer(front ? g : null)); Try(() => Device(false, runs ? g?.Speaker : "")); Try(() => Device(true, runs ? g?.Mic : "")); Try(() => Hdr(runs ? g?.Hdr ?? GameChoice.Keep : GameChoice.Keep));
            if (!runs) told = 0; minute.Enabled = runs && S.Break > 0;
        }

        internal const string AllOn = "Microsoft.QuietHoursProfile.Unrestricted", NoneOn = "Microsoft.QuietHoursProfile.AlarmsOnly";
        void Toasts(bool quiet)
        {
            // do not disturb first: what you miss waits in Windows' list. Where that can't be switched, notifications are off until the game closes
            if (!quiet && S.QuietBefore.Length > 0) { string back = S.QuietBefore; S.QuietBefore = ""; ctl.SaveNow(); if (Sys.Quiet == NoneOn) Sys.Quiet = back; }
            if (quiet && S.QuietBefore.Length == 0 && S.ToastsBefore.Length == 0)
            {
                string now = Sys.Quiet; if (now.Length > 0 && now != AllOn) return; // it's already quiet
                if (now == AllOn) { S.QuietBefore = now; ctl.SaveNow(); Sys.Quiet = NoneOn; if (Sys.Quiet == NoneOn) return; S.QuietBefore = ""; ctl.SaveNow(); }
            }
            if (quiet && S.QuietBefore.Length > 0 || quiet == S.ToastsBefore.Length > 0) return;
            if (quiet) { int? now = Sys.Toasts; if (now == 0) return; S.ToastsBefore = now?.ToString() ?? "-"; ctl.SaveNow(); Sys.Toasts = 0; }
            else { if (Sys.Toasts == 0) Sys.Toasts = int.TryParse(S.ToastsBefore, out int v) ? v : (int?)null; S.ToastsBefore = ""; ctl.SaveNow(); }
        }

        void Pointer(GameSetup g)
        {
            bool speed = g != null && g.Pointer > 0, flat = g != null && g.NoAccel;
            if (speed) { if (speedBefore == null) speedBefore = Sys.PointerSpeed; Sys.PointerSpeed = g.Pointer; } else if (speedBefore != null) { Sys.PointerSpeed = speedBefore.Value; speedBefore = null; }
            if (flat) { if (curveBefore == null) curveBefore = Sys.PointerCurve; Sys.PointerCurve = new[] { 0, 0, 0 }; } else if (curveBefore != null) { Sys.PointerCurve = curveBefore; curveBefore = null; }
        }

        void Device(bool mic, string want)
        {
            string before = mic ? S.MicBefore : S.SpeakerBefore, set = mic ? S.MicSet : S.SpeakerSet; var snd = ctl.Sound.Sys; void Keep(string b, string s) { if (mic) { S.MicBefore = b; S.MicSet = s; } else { S.SpeakerBefore = b; S.SpeakerSet = s; } ctl.SaveNow(); }
            if (string.IsNullOrEmpty(want))
            {
                if (before.Length == 0) return; Keep("", ""); if (snd.DefaultDevice(mic) == set) snd.UseDevice(before); return; // you picked another one meanwhile: that stays
            }
            string now = snd.DefaultDevice(mic); if (now == want || now.Length == 0 || set == want) return;
            if (!snd.Devices(mic).Any(d => d.Id == want)) return; // not plugged in
            Keep(before.Length > 0 ? before : now, want); snd.UseDevice(want);
        }

        void Hdr(GameChoice want)
        {
            if (want == GameChoice.Keep)
            {
                if (S.HdrBefore.Length == 0) return; var p = S.HdrBefore.Split('|'); S.HdrBefore = ""; ctl.SaveNow(); if (p.Length == 2) ctl.Monitors.SetHdr(p[0], p[1] == "1"); return;
            }
            string dev = ctl.Screens.Sys.DeviceOf(ctl.Games.FrontWindow); if (S.HdrBefore.Length > 0 || dev == null) return; bool? now = ctl.Monitors.HdrNow(dev); if (now == null || now == (want == GameChoice.On)) return;
            S.HdrBefore = dev + "|" + (now.Value ? "1" : "0"); ctl.SaveNow(); ctl.Monitors.SetHdr(dev, want == GameChoice.On);
        }

        /// <summary>A quiet line after every stretch of playing, never in the way.</summary>
        public bool Remind(DateTime now)
        {
            if (S.Break <= 0 || ctl.Runs.Running.Length == 0) return false; int n = (int)((now - ctl.Runs.Since).TotalMinutes / S.Break); if (n <= told) return false; told = n;
            ctl.ShowOsd("You've played for " + Long(n * S.Break), "a good moment to stand up and drink something", Theme.Blue, -1, 9000); return true;
        }
        static string Long(int min) => min % 60 == 0 ? min / 60 + (min == 60 ? " hour" : " hours") : min < 60 ? min + " minutes" : min / 60 + " h " + min % 60 + " min";

        public void Dispose()
        {
            minute.Dispose(); Try(() => Toasts(false)); Try(() => Pointer(null)); Try(() => Device(false, "")); Try(() => Device(true, "")); Try(() => Hdr(GameChoice.Keep)); Try(Sys.Dispose);
        }
    }

    // ================================================================== before you play

    public sealed class ReadyItem { public string Id, Title, Text, Button; /// <summary>0 fine, 1 worth a look, 2 in the way.</summary>
        public int Level; public Action Fix; }

    /// <summary>The state of the PC right before a game.</summary>
    public sealed class ReadyFacts
    {
        public double Down = -1; public long Free = -1; public string Drive = "C:"; public double Memory = -1; public string BusyApp = ""; public long BusyBytes; public bool MicMuted, HasMic, SoundMuted, OnBattery; public string Speaker = ""; public double Ping = -1; public bool Online = true;
        /// <summary>What the game will switch to, and whether that's there.</summary>
        public string Wanted = ""; public bool WantedMissing;
    }

    public static class ReadyCheck
    {
        public static List<ReadyItem> Look(ReadyFacts f)
        {
            var l = new List<ReadyItem>(); void Add(string id, int level, string title, string text, string button = null) => l.Add(new ReadyItem { Id = id, Level = level, Title = title, Text = text, Button = button });
            if (!f.Online) Add("net", 2, "No internet", "Nothing answers. Check the cable or Wi-Fi.", "Check"); else if (f.Down > 1.5e6) Add("net", 2, "Something is downloading", "At " + (f.Down / 1e6).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " MB a second. Pause Steam, Windows Update or the browser, or you'll have lag spikes.", "Check"); else if (f.Ping > 90) Add("net", 1, "The internet is slow to answer", Math.Round(f.Ping) + " ms right now.", "Check"); else Add("net", 0, "Internet", f.Ping > 0 ? Math.Round(f.Ping) + " ms, and nothing is downloading." : "Nothing is downloading.");
            if (f.Memory >= .8) Add("memory", f.Memory >= .9 ? 2 : 1, "Memory is " + Math.Round(f.Memory * 100) + "% full", (f.BusyApp.Length > 0 ? f.BusyApp + " uses the most, " + TempFiles.Size(f.BusyBytes) + ". " : "") + "Close what you don't need.", "Show me"); else if (f.Memory >= 0) Add("memory", 0, "Memory", Math.Round((1 - f.Memory) * 100) + "% is free for the game.");
            if (f.Free >= 0) { bool low = f.Free < 10L << 30; Add("drive", low ? 2 : 0, low ? "Drive " + f.Drive + " is nearly full" : "Drive", TempFiles.Size(f.Free) + " free" + (low ? ". Games hitch and crash without room." : "."), low ? "Clean up" : null); }
            if (f.SoundMuted) Add("sound", 2, "Your sound is muted", "You won't hear anything.", "Unmute"); else if (f.WantedMissing) Add("sound", 1, f.Wanted + " isn't connected", "The game is set to use it. Right now sound goes to " + f.Speaker + ".", "Sound"); else if (f.Speaker.Length > 0) Add("sound", 0, "Sound", f.Wanted.Length > 0 ? "Switches to " + f.Wanted + " when the game opens." : "Goes to " + f.Speaker + ".");
            if (f.HasMic && f.MicMuted) Add("mic", 1, "Your microphone is muted", "Your team won't hear you.", "Unmute");
            if (f.OnBattery) Add("battery", 2, "Running on battery", "Laptops slow down a lot without the charger.");
            return l.OrderByDescending(x => x.Level).ToList();
        }

        /// <summary>Asks the PC. Takes a second or two: call it from a background thread.</summary>
        public static ReadyFacts Read(AppController c, GameSetup g)
        {
            var f = new ReadyFacts(); if (!Native.IsWindows) return f; void Try(Action a) { try { a(); } catch (Exception ex) { Program.Log(ex, quiet: true); } }
            var net = new NetMeter(); net.Read(); var clock = Stopwatch.StartNew(); double ping = NetCheck.Internet(1200); if (ping < 0) ping = NetCheck.Internet(1200); f.Ping = ping;
            Try(() => { var m = new SystemMeter(); m.Read(); m.ReadDisk(); f.Memory = m.MemoryTotal > 0 ? m.MemoryUsed / (double)m.MemoryTotal : -1; f.Free = m.DiskTotal > 0 ? m.DiskFree : -1; f.Drive = m.Drive; });
            Try(() => { var a = BoostPage.Closable(c.Boost.Sys.OpenApps(), c.Settings.Games.ToList(), AppInfo.Exe).FirstOrDefault(); if (a != null) { f.BusyApp = BoostPage.Pretty(a.Name); f.BusyBytes = a.Bytes; } });
            Try(() =>
            {
                var s = c.Sound.Sys; f.SoundMuted = s.MasterMute; f.HasMic = s.Mic >= 0; f.MicMuted = f.HasMic && s.MicMute; string id = s.DefaultDevice(false); var all = s.Devices(false); f.Speaker = all.FirstOrDefault(d => d.Id == id)?.Name ?? "";
                if (!string.IsNullOrEmpty(g?.Speaker) && g.Speaker != id) { f.Wanted = g.SpeakerName; f.WantedMissing = all.All(d => d.Id != g.Speaker); }
            });
            Try(() => f.OnBattery = c.Boost.Sys.OnBattery);
            Thread.Sleep((int)Math.Max(0, 1300 - clock.ElapsedMilliseconds)); net.Read(); Thread.Sleep(120); f.Down = net.Down;
            f.Online = ping >= 0 || System.Net.NetworkInformation.NetworkInterface.GetIsNetworkAvailable(); return f; // some networks don't answer pings
        }
    }

    /// <summary>What the Game ready button found, with a way to fix each thing.</summary>
    public sealed class ReadyDialog : Dialog
    {
        static AppController Ctl => Ui.Form.Ctl; readonly string game; List<ReadyItem> items; readonly List<FindingRow> rows = new List<FindingRow>(); Label lt, lm; Button ok, play, again; string playText = "";
        public ReadyDialog(string game) { this.game = game; W = 520; Hh = 250; }
        public void Show(List<ReadyItem> l) { items = l; Wire(l); Build(); if (Ui.Form != null) Ui.Form.DoLayout(); Ui.Invalidate(); }

        public void Look()
        {
            if (!Native.IsWindows) return; var c = Ctl; var g = game.Length > 0 ? c.Runs.SetupFor(game) : null;
            BoostPage.Work(() => { var f = ReadyCheck.Read(c, g); return () => { Show(ReadyCheck.Look(f)); }; });
        }

        void Wire(List<ReadyItem> l)
        {
            void Go(PageId p) { Ui.Form.CloseDialog(); Ui.Form.ShowPage(p); }
            foreach (var x in l) switch (x.Id)
                {
                    case "net": x.Fix = () => Go(PageId.Net); break; case "memory": x.Fix = () => Go(PageId.Boost); break; case "drive": x.Fix = () => Go(PageId.Clean); break;
                    case "sound": x.Fix = () => { if (Ctl.Sound.Sys.MasterMute) { Ctl.Sound.Sys.MasterMute = false; Look(); } else Go(PageId.Sound); }; break;
                    case "mic": x.Fix = () => { Ctl.Sound.Sys.MicMute = false; Look(); }; break;
                }
        }

        public override void Build()
        {
            Children.Clear(); rows.Clear(); int bad = items?.Count(i => i.Level > 0) ?? 0;
            lt = Add(new Label { Text = items == null ? "Checking…" : bad == 0 ? "Ready to play" : bad == 1 ? "One thing before you play" : bad + " things before you play", Font = Theme.F(19, semibold: true) });
            lm = Add(new Label { Text = items == null ? "Downloads, memory, drive, sound and microphone." : "Your filter, crosshair and boost are on.", Font = Theme.F(13), Color = Theme.TextMuted });
            foreach (var x in items ?? new List<ReadyItem>()) rows.Add(Add(new FindingRow(new Finding { Title = x.Title, Text = x.Text, Level = x.Level, Button = x.Button ?? "" }, x.Fix)));
            playText = "Play " + GameWatch.Pretty(game); bool can = game.Length > 0 && Ctl.Runs.Running.Length == 0 && GameLauncher.CommandFor(Ctl.Runs.SetupFor(game)) != null;
            ok = Add(new Button { Text = can ? "Close" : "OK", Style = can ? BtnStyle.Secondary : BtnStyle.Primary, OnClick = () => Ui.Form.CloseDialog() });
            again = Add(new Button { Text = "Check again", Style = BtnStyle.Ghost, EnabledWhen = () => items != null, OnClick = () => { items = null; Build(); Ui.Form.DoLayout(); Look(); } });
            play = can ? Add(new Button { Text = playText, Icon = Icons.Play, IconSize = 14, Style = BtnStyle.Primary, OnClick = Accept }) : null;
        }
        public override void Accept() { Ui.Form.CloseDialog(); if (play != null) GamesPage.Play(game); }

        public override void Layout(RectangleF full)
        {
            float w = (W - 52) * S, h = 0; foreach (var r in rows) h += r.Measure(w); Hh = Math.Min(full.Height / S - 20, 158 + (rows.Count == 0 ? 60 : h / S)); base.Layout(full); float p = 26 * S, y = Card.Y + 20 * S;
            lt.Bounds = new RectangleF(Card.X + p, y, w, 28 * S); lm.Bounds = new RectangleF(Card.X + p, y + 28 * S, w, 22 * S); y += 60 * S; foreach (var r in rows) { float rh = r.Measure(w); r.Layout(new RectangleF(Card.X + p, y, w, rh)); y += rh; }
            float bh = 40 * S, by = Card.Bottom - 20 * S - bh, x = Card.Right - p; if (play != null) { float pw = Theme.Measure(playText, Theme.F(13.5f, true)).Width + 58 * S; play.Bounds = new RectangleF(x - pw, by, pw, bh); x -= pw + 10 * S; }
            ok.Bounds = new RectangleF(x - 96 * S, by, 96 * S, bh); again.Bounds = new RectangleF(Card.X + p - 8 * S, by, 116 * S, bh);
        }
    }

    // ================================================================== page

    public sealed class FocusPage : FlowPage
    {
        static FocusSettings T => Ctl.Settings.Focus;
        public FocusPage() { Title = "Focus"; Subtitle = "Nothing gets between you and the game. Everything goes back when you leave it."; }
        static void Edited() { Ctl.Focus.Sync(); Ctl.SaveSoon(); Ctl.RaiseChanged(); Ui.Invalidate(); }

        sealed class Hero : Widget
        {
            readonly Toggle on; public Hero() { on = Add(new Toggle { Get = () => T.On, Set = v => { T.On = v; Edited(); } }); }
            public void Layout(RectangleF r) { Bounds = r; on.Bounds = new RectangleF(r.Right - 82 * S, r.Y + (r.Height - 29 * S) / 2, 54 * S, 29 * S); }
            protected override void PaintSelf(Graphics g)
            {
                var r = Bounds; Theme.Card(g, r, 20); float t = Anim.To(this, "on", T.On ? 1 : 0, 8f), d = 62 * S, cx = r.X + 28 * S + d / 2, cy = r.Y + r.Height / 2; bool now = Ctl.Focus.Active;
                if (t > 0) Theme.RadialGlow(g, new PointF(cx, cy), 90 * S, 90 * S, now ? Theme.Green : Theme.Accent, (int)(46 * t));
                for (int i = 0; i < 3; i++) { float s = d * (1 - i * .3f) * (1 + (1 - t) * .12f * i); using (var p = new Pen(Theme.Mix(Theme.White(40), now ? Theme.Green : Theme.Accent, t * (1 - i * .15f)), 2.6f * S)) g.DrawEllipse(p, cx - s / 2, cy - s / 2, s, s); }
                float x = r.X + 28 * S + d + 24 * S, w = on.Bounds.X - x - 20 * S; Theme.Txt(g, !T.On ? "Focus mode is off" : now ? "Focus mode is holding things back" : "Focus mode is ready", Theme.F(20, semibold: true), Theme.Text, new RectangleF(x, r.Y + 28 * S, w, 28 * S));
                Theme.Txt(g, T.On ? "It switches on by itself when a game from your list is in front." : "Turn it on and the Windows key, pop-ups and notifications stay out of your games.", Theme.F(13), Theme.TextMuted, new RectangleF(x, r.Y + 58 * S, w, 40 * S), Theme.H.Left, false, true);
            }
        }

        protected override void BuildCards()
        {
            var hero = new Hero(); SetTop(hero, w => 116 * S, hero.Layout); Func<bool> on = () => T.On;
            var hold = Card(0, "While you play", "What stays away", Icons.Shield, Theme.Accent);
            hold.AddRow(SwitchRow("Windows key", () => "No more Start menu when you miss Ctrl. Alt+Tab still works.", () => T.WinKey, v => { T.WinKey = v; Edited(); }, on));
            hold.AddRow(SwitchRow("Sticky Keys questions", () => "Pressing Shift five times does nothing. If you use Sticky Keys, they stay on.", () => T.Popups, v => { T.Popups = v; Edited(); }, on));
            hold.AddRow(SwitchRow("Notifications", () => "Mail, chats and Windows' own messages don't pop up until the game closes.", () => T.Toasts, v => { T.Toasts = v; Edited(); }, on));

            var dim = Card(0, "Other screens", "Dim them", Icons.Monitor, Theme.Blue);
            dim.AddRow(new SliderRow("How dark", 0, 95, 0, 5, () => T.Dim, v => { T.Dim = (int)v; Edited(); }, v => v < 1 ? "Off" : Math.Round(v) + "%", SliderLook.Accent));
            dim.FooterNote = () => "Only while the game is in front. Alt+Tab and they're bright again. The screens' own brightness and HDR are on the Resolution page.";

            var rest = Card(1, "Breaks", "A nudge now and then", Icons.Clock, Theme.Green);
            rest.AddRow(new ChoiceRow("Remind me every", 5, 34, 5, i => i == 0 ? "Never" : FocusSettings.Breaks[i] == 90 ? "1½ h" : FocusSettings.Breaks[i] / 60 + " h", i => T.Break == FocusSettings.Breaks[i], i => { T.Break = FocusSettings.Breaks[i]; Edited(); }));
            rest.FooterNote = () => "One line on your screen that goes away by itself.";

            var game = Card(1, "For each game", "Headset, mouse and HDR", Icons.Pad, Theme.Amber);
            foreach (var x in Ctl.Settings.Games.Take(5)) { var n = x; game.AddRow(new ControlRow(GameWatch.Pretty(n), () => Extras(Ctl.Runs.SetupFor(n)), new Button { Text = "Set up", Style = BtnStyle.Secondary, OnClick = () => { GamesPage.Open(n); Ui.Form.ShowPage(PageId.Games); } }, 96, 36)); }
            game.FooterNote = () => Ctl.Settings.Games.Count == 0 ? "Add a game on the Games page first." : "";
        }

        /// <summary>"Headset (HyperX), pointer speed 8, HDR on".</summary>
        public static string Extras(GameSetup g)
        {
            var l = new List<string>(); if (g.Speaker.Length > 0) l.Add(g.SpeakerName); if (g.Mic.Length > 0) l.Add("mic: " + g.MicName); if (g.Pointer > 0) l.Add("pointer speed " + g.Pointer); if (g.NoAccel) l.Add("no mouse acceleration"); if (g.Hdr != GameChoice.Keep) l.Add(g.Hdr == GameChoice.On ? "HDR on" : "HDR off");
            if (l.Count == 0) return "Uses what your PC uses."; string t = string.Join(", ", l); return char.ToUpperInvariant(t[0]) + t.Substring(1) + ".";
        }
    }
}
