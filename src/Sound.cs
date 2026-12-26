using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Vivid
{
    public sealed class SoundSettings
    {
        /// <summary>How loud other apps are in quiet mode, percent of their normal volume.</summary>
        public int QuietLevel { get; set; } = 20;
        /// <summary>It has been used at least once; until then its key is left free.</summary>
        public bool Used { get; set; }
        /// <summary>Programs quiet mode leaves alone (Discord, so you still hear friends).</summary>
        public List<string> Keep { get; set; } = new List<string>();
        public Hotkey QuietKey { get; set; } = new Hotkey(Keys.M, Native.MOD_CONTROL | Native.MOD_ALT);
        /// <summary>Volumes you saved together, to bring back with one click or key.</summary>
        public List<SoundMix> Mixes { get; set; } = new List<SoundMix>();
        /// <summary>Volumes from before quiet mode, until they've been put back. Kept on disk in case the app is cut off.</summary>
        public Dictionary<string, double> Saved { get; set; } = new Dictionary<string, double>();
        /// <summary>Between chat (-100) and game (100). 0 leaves both as they are.</summary>
        public int Balance { get; set; }
        /// <summary>The apps on the chat side.</summary>
        public List<string> Chat { get; set; } = new List<string>(ClipSound.VoiceApps);
        /// <summary>Volumes in the middle position, for everything that's turned down by the balance.</summary>
        public Dictionary<string, double> Even { get; set; } = new Dictionary<string, double>();

        public void Sanitize()
        {
            Balance = Math.Max(-100, Math.Min(100, Balance)); Chat = (Chat ?? new List<string>(ClipSound.VoiceApps)).Select(GameWatch.CleanName).Where(k => k.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).Take(40).ToList();
            Even = (Even ?? new Dictionary<string, double>()).Where(p => p.Value >= 0 && p.Value <= 1).ToDictionary(p => p.Key, p => p.Value);
            QuietLevel = Math.Max(0, Math.Min(90, QuietLevel));
            Keep = (Keep ?? new List<string>()).Select(GameWatch.CleanName).Where(k => k.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            QuietKey = QuietKey ?? new Hotkey();
            Mixes = (Mixes ?? new List<SoundMix>()).Where(m => m != null && m.Apps != null).Take(20).ToList();
            foreach (var m in Mixes) { m.Name = Sight.CleanName(m.Name); if (m.Name.Length == 0) m.Name = "Mix"; if (string.IsNullOrEmpty(m.Id)) m.Id = Guid.NewGuid().ToString("N").Substring(0, 8); }
            Saved = (Saved ?? new Dictionary<string, double>()).Where(p => p.Value >= 0 && p.Value <= 1).ToDictionary(p => p.Key, p => p.Value);
        }
    }

    /// <summary>A saved set of volumes. Apps are kept by program name.</summary>
    public sealed class SoundMix
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N").Substring(0, 8);
        public string Name { get; set; } = "";
        /// <summary>The main volume, or -1 to leave it alone.</summary>
        public double Main { get; set; } = -1;
        public Dictionary<string, double> Apps { get; set; } = new Dictionary<string, double>();
    }

    /// <summary>One program making sound. Its sessions are handled together.</summary>
    public sealed class SoundApp
    {
        public string Program = "", Title = "";
        public bool System, Muted, Active;
        public double Volume;
        /// <summary>Windows' own names for its streams, the same every time it runs.</summary>
        public List<string> Keys = new List<string>();
    }

    /// <summary>A headset, speakers or a microphone.</summary>
    public sealed class SoundDevice { public string Id = "", Name = ""; }

    public interface ISoundSystem
    {
        /// <summary>Null when Windows' sound can't be read.</summary>
        List<SoundApp> Apps();
        void SetVolume(string key, double v);
        void SetMute(string key, bool m);
        double Master { get; set; }
        bool MasterMute { get; set; }
        double VolumeOf(string key);
        /// <summary>The microphone's volume, or -1 without one.</summary>
        double Mic { get; set; }
        bool MicMute { get; set; }
        /// <summary>Everything sound can come out of (or go into) right now.</summary>
        List<SoundDevice> Devices(bool mic);
        /// <summary>The one Windows uses, or "".</summary>
        string DefaultDevice(bool mic);
        bool UseDevice(string id);
        /// <summary>Changes are made in the background; this waits until they're done.</summary>
        void Flush();
    }

    /// <summary>Windows' own volume mixer.</summary>
    public sealed class WindowsSound : ISoundSystem
    {
        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class Enumerator { }
        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDevices { [PreserveSig] int List(int flow, int mask, out IList l); [PreserveSig] int Default(int flow, int role, out IDevice d); }
        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDevice { [PreserveSig] int Activate(ref Guid id, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o); [PreserveSig] int Store(int access, out IStore s); [PreserveSig] int Id([MarshalAs(UnmanagedType.LPWStr)] out string id); }
        [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IList { [PreserveSig] int Count(out int n); [PreserveSig] int Item(int i, out IDevice d); }
        [StructLayout(LayoutKind.Sequential)] struct PropKey { public Guid Set; public int Id; }
        [StructLayout(LayoutKind.Sequential)] struct PropValue { public ushort Kind, A, B, C; public IntPtr Value, More; }
        [ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IStore { [PreserveSig] int Count(out int n); [PreserveSig] int At(int i, out PropKey k); [PreserveSig] int Get(ref PropKey k, out PropValue v); }
        [DllImport("ole32.dll")] static extern int PropVariantClear(ref PropValue v);
        // Windows has no public way to change the default device; its own settings page and every device switcher use this one
        [ComImport, Guid("870af99c-171d-4f9e-af0d-e63df40c2bc9")] class PolicyClient { }
        [ComImport, Guid("f8679f50-850a-41cf-9c72-430f290290c8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPolicy { [PreserveSig] int A(); [PreserveSig] int B(); [PreserveSig] int C(); [PreserveSig] int D(); [PreserveSig] int E(); [PreserveSig] int F(); [PreserveSig] int G(); [PreserveSig] int H(); [PreserveSig] int I(); [PreserveSig] int J(); [PreserveSig] int Use([MarshalAs(UnmanagedType.LPWStr)] string id, int role); }

        public List<SoundDevice> Devices(bool mic)
        {
            var r = new List<SoundDevice>(); object e = null; IList l = null;
            try
            {
                e = new Enumerator(); if (((IDevices)e).List(mic ? 1 : 0, 1 /* plugged in */, out l) != 0 || l.Count(out int n) != 0) return r;
                for (int i = 0; i < n; i++)
                {
                    IDevice d = null; IStore s = null;
                    try
                    {
                        if (l.Item(i, out d) != 0 || d.Id(out string id) != 0) continue; string name = "";
                        if (d.Store(0, out s) == 0) { var k = new PropKey { Set = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), Id = 14 }; if (s.Get(ref k, out var v) == 0) { if (v.Kind == 31) name = Marshal.PtrToStringUni(v.Value); PropVariantClear(ref v); } }
                        r.Add(new SoundDevice { Id = id, Name = string.IsNullOrEmpty(name) ? "Device " + (i + 1) : name });
                    }
                    finally { Free(s); Free(d); }
                }
            }
            catch (Exception ex) { Vivid.Program.Log(ex, quiet: true); }
            finally { Free(l); Free(e); }
            return r;
        }
        public string DefaultDevice(bool mic) { string r = ""; try { WithDevice(d => { if (d.Id(out string id) == 0) r = id ?? ""; }, mic); } catch (Exception ex) { Vivid.Program.Log(ex, quiet: true); } return r; }
        /// <summary>For everything: sound, games and calls.</summary>
        public bool UseDevice(string id)
        {
            object p = null; try { p = new PolicyClient(); int hr = 0; for (int role = 0; role < 3; role++) hr |= ((IPolicy)p).Use(id, role); return hr == 0; }
            catch (Exception ex) { Vivid.Program.Log(ex, quiet: true); return false; } finally { Free(p); }
        }
        [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IManager { [PreserveSig] int A(); [PreserveSig] int B(); [PreserveSig] int Sessions(out ISessions s); }
        [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ISessions { [PreserveSig] int Count(out int n); [PreserveSig] int Get(int i, [MarshalAs(UnmanagedType.IUnknown)] out object s); }
        [ComImport, Guid("bfb7ff88-7239-4fc9-8fa2-07c950be9c6d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ISession
        {
            [PreserveSig] int State(out int s);
            [PreserveSig] int Name([MarshalAs(UnmanagedType.LPWStr)] out string n);
            [PreserveSig] int SetName(); [PreserveSig] int Icon(); [PreserveSig] int SetIcon(); [PreserveSig] int Group(); [PreserveSig] int SetGroup(); [PreserveSig] int Reg(); [PreserveSig] int Unreg();
            [PreserveSig] int Id([MarshalAs(UnmanagedType.LPWStr)] out string id);
            [PreserveSig] int InstanceId([MarshalAs(UnmanagedType.LPWStr)] out string id);
            [PreserveSig] int Pid(out uint pid);
            [PreserveSig] int IsSystem();
        }
        [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IVolume { [PreserveSig] int Set(float v, IntPtr ctx); [PreserveSig] int Get(out float v); [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool m, IntPtr ctx); [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool m); }
        [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IEndpoint
        {
            [PreserveSig] int A(); [PreserveSig] int B(); [PreserveSig] int C(); [PreserveSig] int D();
            [PreserveSig] int SetLevel(float v, IntPtr ctx); [PreserveSig] int E(); [PreserveSig] int GetLevel(out float v);
            [PreserveSig] int F(); [PreserveSig] int G(); [PreserveSig] int H(); [PreserveSig] int I();
            [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool m, IntPtr ctx); [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool m);
        }

        static void Free(object o) { if (o != null && Marshal.IsComObject(o)) Marshal.ReleaseComObject(o); }

        static void WithDevice(Action<IDevice> act, bool mic = false)
        {
            object e = null; IDevice d = null;
            try { e = new Enumerator(); if (((IDevices)e).Default(mic ? 1 : 0, mic ? 2 : 1, out d) == 0 && d != null) act(d); }
            finally { Free(d); Free(e); }
        }

        /// <summary>Every app on everything sound comes out of: Discord on the headset and music on the speakers both count.</summary>
        static bool Each(Action<ISession, IVolume> act)
        {
            bool ok = false; object e = null; IList l = null;
            try
            {
                e = new Enumerator(); if (((IDevices)e).List(0, 1 /* plugged in */, out l) != 0 || l.Count(out int n) != 0) return false;
                for (int i = 0; i < n; i++) { IDevice d = null; try { if (l.Item(i, out d) == 0 && d != null) ok |= Sessions(d, act); } catch (COMException) { } finally { Free(d); } } // one that was just pulled out doesn't stop the others
            }
            finally { Free(l); Free(e); }
            return ok;
        }
        static bool Sessions(IDevice d, Action<ISession, IVolume> act)
        {
            var id = typeof(IManager).GUID;
            if (d.Activate(ref id, 23, IntPtr.Zero, out object m) != 0) return false;
            ISessions s = null;
            try
            {
                if (((IManager)m).Sessions(out s) != 0 || s.Count(out int n) != 0) return false;
                for (int i = 0; i < n; i++)
                {
                    if (s.Get(i, out object o) != 0) continue;
                    try { if (o is ISession x && o is IVolume v) act(x, v); } finally { Free(o); }
                }
                return true;
            }
            finally { Free(s); Free(m); }
        }

        /// <summary>The microphone games use and the one calls use can be two: what's changed is changed on both.</summary>
        static void Mics(Func<IEndpoint, int> act)
        {
            var done = new HashSet<string>(); object e = null;
            try
            {
                e = new Enumerator(); foreach (int role in new[] { 2, 0 })
                {
                    IDevice d = null; try { if (((IDevices)e).Default(1, role, out d) != 0 || d == null || d.Id(out string which) != 0 || !done.Add(which)) continue; var id = typeof(IEndpoint).GUID; if (d.Activate(ref id, 23, IntPtr.Zero, out object o) == 0) try { act((IEndpoint)o); } finally { Free(o); } }
                    finally { Free(d); }
                }
            }
            finally { Free(e); }
        }

        static T Endpoint<T>(Func<IEndpoint, T> f, T none, bool mic = false)
        {
            T r = none;
            try
            {
                WithDevice(d => { var id = typeof(IEndpoint).GUID; if (d.Activate(ref id, 23, IntPtr.Zero, out object o) == 0) try { r = f((IEndpoint)o); } finally { Free(o); } }, mic);
            }
            catch (Exception ex) { Vivid.Program.Log(ex, quiet: true); }
            return r;
        }

        static readonly uint own = (uint)Process.GetCurrentProcess().Id;
        public List<SoundApp> Apps()
        {
            Flush();
            try
            {
                var byName = new Dictionary<string, SoundApp>(StringComparer.OrdinalIgnoreCase);
                Dictionary<int, string> names = null;
                bool ok = Each((s, v) =>
                {
                    s.State(out int state);
                    if (state == 2) return; // already closed
                    s.Pid(out uint pid); s.Id(out string key); v.Get(out float vol); v.GetMute(out bool mute);
                    if (pid == own) return; // our own bass isn't an app to turn down
                    bool sys = s.IsSystem() == 0 || pid == 0;
                    string name = "Windows";
                    if (!sys)
                    {
                        if (names == null) { names = new Dictionary<int, string>(); foreach (var p in Process.GetProcesses()) using (p) try { names[p.Id] = p.ProcessName; } catch { } }
                        if (!names.TryGetValue((int)pid, out name)) return;
                    }
                    if (!byName.TryGetValue(name, out var a))
                        byName[name] = a = new SoundApp { Program = name, Title = sys ? "Windows sounds" : TitleOf(name), System = sys, Volume = vol, Muted = mute };
                    if (state == 1 && !a.Active) { a.Volume = vol; a.Muted = mute; } // on two devices: the one that plays counts
                    a.Active |= state == 1;
                    if (key != null && !a.Keys.Contains(key)) a.Keys.Add(key);
                });
                return ok ? byName.Values.OrderBy(a => a.System).ThenByDescending(a => a.Active).ThenBy(a => a.Title, StringComparer.OrdinalIgnoreCase).ToList() : null;
            }
            catch (Exception ex) { Vivid.Program.Log(ex, quiet: true); return null; }
        }

        public static string TitleOf(string program)
        {
            switch (program.ToLowerInvariant())
            {
                case "rustclient": return "Rust"; case "chrome": return "Chrome"; case "msedge": return "Edge"; case "firefox": return "Firefox"; case "brave": return "Brave"; case "opera": return "Opera";
                case "steamwebhelper": case "steam": return "Steam"; case "cs2": return "Counter-Strike 2"; case "vlc": return "VLC"; case "obs64": return "OBS";
            }
            return program.Length > 1 && char.IsLower(program[0]) ? char.ToUpper(program[0]) + program.Substring(1) : program;
        }

        // ---- writing: a slider sends dozens of changes a second, so only the latest one per volume is written,
        // away from the window's thread
        sealed class Todo { public double V = -1; public bool? Mute; }
        const string MainKey = "\0main", MicKey = "\0mic";
        readonly object io = new object(); Dictionary<string, Todo> todo = new Dictionary<string, Todo>(); bool working;

        void Put(string key, double v, bool? mute)
        {
            lock (todoLock)
            {
                if (!todo.TryGetValue(key, out var t)) todo[key] = t = new Todo();
                if (v >= 0) t.V = Math.Min(1, v); if (mute.HasValue) t.Mute = mute;
                if (working) return;
                working = true;
            }
            System.Threading.ThreadPool.QueueUserWorkItem(_ => { while (Drain()) { } });
        }
        readonly object todoLock = new object();

        /// <summary>Writes what's waiting. False when there was nothing left.</summary>
        bool Drain()
        {
            lock (io)
            {
                Dictionary<string, Todo> now;
                lock (todoLock) { if (todo.Count == 0) { working = false; return false; } now = todo; todo = new Dictionary<string, Todo>(); }
                try
                {
                    foreach (var mic in new[] { false, true })
                        if (now.TryGetValue(mic ? MicKey : MainKey, out var m))
                        {
                            now.Remove(mic ? MicKey : MainKey);
                            int Set(IEndpoint e) { int hr = 0; if (m.V >= 0) hr = e.SetLevel((float)m.V, IntPtr.Zero); if (m.Mute.HasValue) hr |= e.SetMute(m.Mute.Value, IntPtr.Zero); if (hr < 0) Vivid.Program.Log(new InvalidOperationException("volume 0x" + hr.ToString("X8")), quiet: true); return 0; }
                            if (mic) Mics(Set); else Endpoint(Set, 0);
                        }
                    if (now.Count > 0) Each((s, v) => { if (s.Id(out string k) == 0 && k != null && now.TryGetValue(k, out var t)) { if (t.V >= 0) v.Set((float)t.V, IntPtr.Zero); if (t.Mute.HasValue) v.SetMute(t.Mute.Value, IntPtr.Zero); } });
                }
                catch (Exception ex) { Vivid.Program.Log(ex, quiet: true); }
                return true;
            }
        }
        public void Flush() { while (Drain()) { } }

        public void SetVolume(string key, double x) => Put(key, Math.Max(0, x), null);
        public void SetMute(string key, bool m) => Put(key, -1, m);
        public double VolumeOf(string key) { Flush(); double r = -1; try { Each((s, v) => { if (s.Id(out string k) == 0 && k == key) { v.Get(out float f); r = f; } }); } catch (Exception ex) { Vivid.Program.Log(ex, quiet: true); } return r; }
        double Level(bool mic) { Flush(); return Endpoint(e => e.GetLevel(out float v) >= 0 ? (double)v : -1, -1, mic); }
        bool Muted(bool mic) { Flush(); return Endpoint(e => { e.GetMute(out bool m); return m; }, false, mic); }
        public double Master { get => Level(false); set => Put(MainKey, Math.Max(0, value), null); }
        public bool MasterMute { get => Muted(false); set => Put(MainKey, -1, value); }
        public double Mic { get => Level(true); set => Put(MicKey, Math.Max(0, value), null); }
        public bool MicMute { get => Muted(true); set => Put(MicKey, -1, value); }
    }

    public sealed class PretendSound : ISoundSystem
    {
        public double Mic { get; set; } = 0.8;
        public bool MicMute { get; set; }
        public List<SoundDevice> Outs = new List<SoundDevice> { new SoundDevice { Id = "speakers", Name = "Speakers" }, new SoundDevice { Id = "headset", Name = "Headset" } }, Ins = new List<SoundDevice> { new SoundDevice { Id = "webcam", Name = "Webcam microphone" }, new SoundDevice { Id = "headsetmic", Name = "Headset microphone" } };
        public string Out = "speakers", In = "webcam";
        public List<SoundDevice> Devices(bool mic) => (mic ? Ins : Outs).ToList();
        public string DefaultDevice(bool mic) => mic ? In : Out;
        public bool UseDevice(string id) { if (Outs.Any(d => d.Id == id)) Out = id; else if (Ins.Any(d => d.Id == id)) In = id; else return false; return true; }
        public void Flush() { }
        public readonly List<SoundApp> List = new List<SoundApp>();
        public double Master { get; set; } = 0.62;
        public bool MasterMute { get; set; }
        public SoundApp Add(string program, double v, bool active = true) { var a = new SoundApp { Program = program, Title = WindowsSound.TitleOf(program), Volume = v, Active = active, Keys = { "k:" + program } }; List.Add(a); return a; }
        SoundApp Of(string key) => List.FirstOrDefault(a => a.Keys.Contains(key));
        public List<SoundApp> Apps() => List.ToList();
        public void SetVolume(string key, double v) { var a = Of(key); if (a != null) a.Volume = v; }
        public void SetMute(string key, bool m) { var a = Of(key); if (a != null) a.Muted = m; }
        public double VolumeOf(string key) => Of(key)?.Volume ?? -1;
    }

    /// <summary>Volumes per app, and "quiet": everything but the game turned down until you turn it off again.</summary>
    public sealed partial class Mixer
    {
        readonly AppSettings set; readonly Action saveNow;
        public readonly ISoundSystem Sys;
        public Mixer(AppSettings s, ISoundSystem sys, Action save) { set = s; Sys = sys; saveNow = save; }

        SoundSettings S => set.Sound;
        public bool Quiet { get; private set; }
        /// <summary>The program quiet mode leaves at full volume.</summary>
        public string Loud { get; private set; } = "";
        /// <summary>Some app was closed while it was turned down; its volume is put back when it's open again.</summary>
        public bool Owes => !Quiet && S.Saved.Count > 0 || S.Balance == 0 && S.Even.Count > 0;

        bool Spared(SoundApp a) => a.System || GameWatch.Matches(set.Games, a.Program) || string.Equals(a.Program, Loud, StringComparison.OrdinalIgnoreCase) || GameWatch.Matches(S.Keep, a.Program);

        public void SetQuiet(bool on, string front)
        {
            if (on) { Loud = front ?? ""; Quiet = true; LowerNew(); }
            else { Quiet = false; PutBack(); }
        }

        /// <summary>Turns down whatever isn't yet. Also catches apps that started making sound since.</summary>
        public void LowerNew()
        {
            if (!Quiet) return;
            var todo = new List<(string key, double to)>();
            foreach (var a in Sys.Apps() ?? new List<SoundApp>())
                if (!Spared(a))
                    foreach (var k in a.Keys)
                        if (!S.Saved.ContainsKey(k)) { double v = Sys.VolumeOf(k); if (v < 0) continue; S.Saved[k] = v; todo.Add((k, v * S.QuietLevel / 100)); }
            if (todo.Count == 0) return;
            saveNow(); // the old volumes are safe on disk before anything changes
            foreach (var (k, to) in todo) Sys.SetVolume(k, to);
        }

        public void PutBack()
        {
            if (S.Balance == 0 && S.Even.Count > 0) SetBalance(0, true);
            if (Quiet || S.Saved.Count == 0) return;
            var open = new HashSet<string>((Sys.Apps() ?? new List<SoundApp>()).SelectMany(a => a.Keys));
            var done = S.Saved.Where(p => open.Contains(p.Key)).ToList();
            foreach (var p in done) { Sys.SetVolume(p.Key, p.Value); S.Saved.Remove(p.Key); }
            if (S.Saved.Count > 40) S.Saved.Clear(); // apps long gone
            if (done.Count > 0) saveNow();
        }

        /// <summary>The quiet level or the exceptions changed while it's on.</summary>
        public void Relevel()
        {
            if (!Quiet) return;
            foreach (var a in Sys.Apps() ?? new List<SoundApp>())
                foreach (var k in a.Keys)
                    if (S.Saved.TryGetValue(k, out double was)) { if (Spared(a)) { Sys.SetVolume(k, was); S.Saved.Remove(k); } else Sys.SetVolume(k, was * S.QuietLevel / 100); }
            LowerNew();
            saveNow();
        }

        /// <summary>You moved an app's slider: that's its volume now, quiet or not.</summary>
        public void SetVolume(SoundApp a, double v)
        {
            a.Volume = v;
            foreach (var k in a.Keys) { S.Saved.Remove(k); Sys.SetVolume(k, v); if (Quiet && !Spared(a)) S.Saved[k] = v; Moved(a, k, v); }
        }
        /// <summary>Turns apps down (or up) by a share of what they are now, so their balance stays the same.</summary>
        public int Step(Func<SoundApp, bool> which, double by)
        {
            int n = 0, now = Environment.TickCount;
            if (stepping == null || unchecked(now - steppedAt) > 1500 || unchecked(now - steppedAt) < 0) { stepping = Sys.Apps() ?? new List<SoundApp>(); steppedAt = now; } // a held key asks many times a second
            foreach (var a in stepping)
            {
                if (a.System || !which(a)) continue;
                double v = by < 0 ? a.Volume * (1 + by) : a.Volume / Math.Max(0.05, 1 - by);
                if (by > 0 && a.Volume < 0.02) v = by; // from silent there's nothing to multiply
                v = Math.Round(Math.Max(0, Math.Min(1, v)), 2); if (Math.Abs(v - a.Volume) < 0.01) v = Math.Max(0, Math.Min(1, Math.Round(a.Volume, 2) + (by < 0 ? -0.01 : 0.01))); // rounding never holds it in place
                SetVolume(a, v); n++;
            }
            return n;
        }
        List<SoundApp> stepping; int steppedAt;
        public bool IsGame(SoundApp a) => GameWatch.Matches(set.Games, a.Program);

        public SoundMix Capture(string name)
        {
            var m = new SoundMix { Name = name, Main = Sys.Master };
            foreach (var a in Sys.Apps() ?? new List<SoundApp>()) if (!a.System) m.Apps[a.Program] = Math.Round(a.Volume, 2);
            return m;
        }
        /// <summary>Apps that aren't open keep whatever they have.</summary>
        public void Load(SoundMix m)
        {
            if (Quiet) SetQuiet(false, ""); if (S.Balance != 0) SetBalance(0);
            if (m.Main >= 0) Sys.Master = m.Main;
            foreach (var a in Sys.Apps() ?? new List<SoundApp>())
                foreach (var p in m.Apps) if (string.Equals(p.Key, a.Program, StringComparison.OrdinalIgnoreCase)) SetVolume(a, Math.Max(0, Math.Min(1, p.Value)));
        }
        public void SetMute(SoundApp a, bool m) { a.Muted = m; foreach (var k in a.Keys) Sys.SetMute(k, m); }
    }
}
