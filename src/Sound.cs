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
        /// <summary>Volumes from before quiet mode, until they've been put back. Kept on disk in case the app is cut off.</summary>
        public Dictionary<string, double> Saved { get; set; } = new Dictionary<string, double>();

        public void Sanitize()
        {
            QuietLevel = Math.Max(0, Math.Min(90, QuietLevel));
            Keep = (Keep ?? new List<string>()).Select(GameWatch.CleanName).Where(k => k.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            QuietKey = QuietKey ?? new Hotkey();
            Saved = (Saved ?? new Dictionary<string, double>()).Where(p => p.Value >= 0 && p.Value <= 1).ToDictionary(p => p.Key, p => p.Value);
        }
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

    public interface ISoundSystem
    {
        /// <summary>Null when Windows' sound can't be read.</summary>
        List<SoundApp> Apps();
        void SetVolume(string key, double v);
        void SetMute(string key, bool m);
        double Master { get; set; }
        bool MasterMute { get; set; }
        double VolumeOf(string key);
    }

    /// <summary>Windows' own volume mixer.</summary>
    public sealed class WindowsSound : ISoundSystem
    {
        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class Enumerator { }
        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDevices { [PreserveSig] int List(int flow, int mask, out IntPtr l); [PreserveSig] int Default(int flow, int role, out IDevice d); }
        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDevice { [PreserveSig] int Activate(ref Guid id, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o); }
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

        static void WithDevice(Action<IDevice> act)
        {
            object e = null; IDevice d = null;
            try { e = new Enumerator(); if (((IDevices)e).Default(0, 1, out d) == 0 && d != null) act(d); }
            finally { Free(d); Free(e); }
        }

        static bool Each(Action<ISession, IVolume> act)
        {
            bool ok = false;
            WithDevice(d =>
            {
                var id = typeof(IManager).GUID;
                if (d.Activate(ref id, 23, IntPtr.Zero, out object m) != 0) return;
                ISessions s = null;
                try
                {
                    if (((IManager)m).Sessions(out s) != 0 || s.Count(out int n) != 0) return;
                    ok = true;
                    for (int i = 0; i < n; i++)
                    {
                        if (s.Get(i, out object o) != 0) continue;
                        try { if (o is ISession x && o is IVolume v) act(x, v); } finally { Free(o); }
                    }
                }
                finally { Free(s); Free(m); }
            });
            return ok;
        }

        static T Endpoint<T>(Func<IEndpoint, T> f, T none)
        {
            T r = none;
            try
            {
                WithDevice(d => { var id = typeof(IEndpoint).GUID; if (d.Activate(ref id, 23, IntPtr.Zero, out object o) == 0) try { r = f((IEndpoint)o); } finally { Free(o); } });
            }
            catch { }
            return r;
        }

        public List<SoundApp> Apps()
        {
            try
            {
                var byName = new Dictionary<string, SoundApp>(StringComparer.OrdinalIgnoreCase);
                Dictionary<int, string> names = null;
                bool ok = Each((s, v) =>
                {
                    s.State(out int state);
                    if (state == 2) return; // already closed
                    s.Pid(out uint pid); s.Id(out string key); v.Get(out float vol); v.GetMute(out bool mute);
                    bool sys = s.IsSystem() == 0 || pid == 0;
                    string name = "Windows";
                    if (!sys)
                    {
                        if (names == null) { names = new Dictionary<int, string>(); foreach (var p in Process.GetProcesses()) using (p) try { names[p.Id] = p.ProcessName; } catch { } }
                        if (!names.TryGetValue((int)pid, out name)) return;
                    }
                    if (!byName.TryGetValue(name, out var a))
                        byName[name] = a = new SoundApp { Program = name, Title = sys ? "Windows sounds" : TitleOf(name), System = sys, Volume = vol, Muted = mute };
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

        void For(string key, Action<IVolume> act) { try { Each((s, v) => { if (s.Id(out string k) == 0 && k == key) act(v); }); } catch (Exception ex) { Vivid.Program.Log(ex, quiet: true); } }
        public void SetVolume(string key, double x) { var none = IntPtr.Zero; For(key, v => v.Set((float)Math.Max(0, Math.Min(1, x)), none)); }
        public void SetMute(string key, bool m) => For(key, v => v.SetMute(m, IntPtr.Zero));
        public double VolumeOf(string key) { double r = -1; For(key, v => { v.Get(out float f); r = f; }); return r; }
        public double Master { get => Endpoint(e => { e.GetLevel(out float v); return (double)v; }, -1); set => Endpoint(e => e.SetLevel((float)Math.Max(0, Math.Min(1, value)), IntPtr.Zero), 0); }
        public bool MasterMute { get => Endpoint(e => { e.GetMute(out bool m); return m; }, false); set => Endpoint(e => e.SetMute(value, IntPtr.Zero), 0); }
    }

    public sealed class PretendSound : ISoundSystem
    {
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
    public sealed class Mixer
    {
        readonly AppSettings set; readonly Action saveNow;
        public readonly ISoundSystem Sys;
        public Mixer(AppSettings s, ISoundSystem sys, Action save) { set = s; Sys = sys; saveNow = save; }

        SoundSettings S => set.Sound;
        public bool Quiet { get; private set; }
        /// <summary>The program quiet mode leaves at full volume.</summary>
        public string Loud { get; private set; } = "";
        /// <summary>Some app was closed while it was turned down; its volume is put back when it's open again.</summary>
        public bool Owes => !Quiet && S.Saved.Count > 0;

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
            foreach (var k in a.Keys) { S.Saved.Remove(k); Sys.SetVolume(k, v); if (Quiet && !Spared(a)) S.Saved[k] = v; }
        }
        public void SetMute(SoundApp a, bool m) { a.Muted = m; foreach (var k in a.Keys) Sys.SetMute(k, m); }
    }
}
