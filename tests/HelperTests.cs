using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Vivid;

/// <summary>What 5.0 added: the cleaner, PC check, lag finder, connection check, focus, trimmer, notes and timers.</summary>
static class Batware50
{
    static Action<bool, string> Check;
    public static void Run(Action<bool, string> check) { Check = check; Tweaks(); Clean(); Mine(); Apps(); Startup(); Pc(); Lag(); Net(); Focus(); Ready(); Notes(); Trim(); Tracks(); MoreBass(); Looking(); EveryGame(); Raids(); }

    static Tweak T(string id) => Booster.Tweaks.First(t => t.Id == id);

    static void Tweaks()
    {
        const string K = @"Software\Microsoft\DirectX\UserGpuPreferences\DirectXUserGlobalSettings";
        Check(Booster.WithOption("VRROptimizeEnable=0;SwapEffectUpgradeEnable=0;", "SwapEffectUpgradeEnable", "1") == "VRROptimizeEnable=0;SwapEffectUpgradeEnable=1;" && Booster.WithOption(null, "A", "1") == "A=1;" && Booster.WithOption("A=1;", "A", null) == "", "one option changes, the others stay");
        var sys = new PretendSystem(); sys.Texts[K] = "VRROptimizeEnable=1;"; var s = new AppSettings(); var b = new Booster(s, sys, null);
        Check(b.BoostAll() && sys.Texts[K] == "VRROptimizeEnable=1;SwapEffectUpgradeEnable=1;", "borderless games get the short way"); Check(sys.Animations && !b.IsOn(T("background")) && !b.IsOn(T("mouse")), "what's a matter of taste stays yours");
        b.Set(T("animations"), true); Check(!sys.Animations, "animations off"); Check(b.UndoAll() && sys.Texts[K] == "VRROptimizeEnable=1;" && sys.Animations && sys.Values.Count == 0, "undo puts every one of them back");
        var ten = new Booster(new AppSettings(), new PretendSystem { Build = 19045 }, null); Check(ten.Usable.All(t => t.Id != "windowed") && ten.Total == 7 && ten.BoostAll() && ten.Done == 7, "Windows 10 doesn't get what it doesn't know");
        Check(Booster.Tweaks.Select(t => t.Id).Distinct().Count() == Booster.Tweaks.Length, "every setting has its own name");
    }

    static string Temp() { string d = Path.Combine(Path.GetTempPath(), "bat5-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(d); return d; }
    static string Put(string root, string rel, int bytes, double daysOld = 0) { string p = Path.Combine(root, rel.Replace('/', Path.DirectorySeparatorChar)); Directory.CreateDirectory(Path.GetDirectoryName(p)); File.WriteAllBytes(p, new byte[bytes]); if (daysOld > 0) File.SetLastWriteTimeUtc(p, DateTime.UtcNow.AddDays(-daysOld)); return p; }

    static void Clean()
    {
        string root = Temp();
        try
        {
            string local = Path.Combine(root, "Local"), roam = Path.Combine(root, "Roaming"); Directory.CreateDirectory(local); Directory.CreateDirectory(roam);
            var cache = Put(local, "Google/Chrome/User Data/Default/Cache/Cache_Data/f_1", 5000); var second = Put(local, "Google/Chrome/User Data/Profile 1/Code Cache/js/x", 3000); var history = Put(local, "Google/Chrome/User Data/Default/History", 700); var login = Put(local, "Google/Chrome/User Data/Default/Login Data", 700); var cookies = Put(local, "Google/Chrome/User Data/Default/Network/Cookies", 700);
            var dump = Put(local, "CrashDumps/a.dmp", 900); var fresh = Put(local, "Temp/new.tmp", 100); var shader = Put(local, "NVIDIA/DXCache/a.bin", 800); var discord = Put(roam, "discord/Cache/data_1", 1200); var token = Put(roam, "discord/Local Storage/leveldb/1.ldb", 300);
            string outside = Put(root, "Precious/photo.jpg", 4000); bool linked = false; try { Directory.CreateDirectory(Path.Combine(local, "CrashDumps")); var p = System.Diagnostics.Process.Start("ln", "-s \"" + Path.GetDirectoryName(outside) + "\" \"" + Path.Combine(local, "CrashDumps", "link") + "\""); p.WaitForExit(); linked = p.ExitCode == 0; } catch { }
            var sys = new PretendClean(); sys.Folders["LOCALAPPDATA"] = local; sys.Folders["APPDATA"] = roam; sys.Folders["USERPROFILE"] = root; sys.InBin = 777; var c = new Cleaner(sys); JunkKind K(string id) => Cleaner.Kinds.First(k => k.Id == id); var now = DateTime.UtcNow.AddMinutes(1);
            Check(c.Run(K("browsers"), false, now) == 8000 && File.Exists(cache), "looking only looks"); Check(c.Run(K("apps"), false, now) == 1200 && c.Run(K("temp"), false, now) == 0 && c.Run(K("bin"), false, now) == 777, "sizes per kind");
            sys.Open.Add("chrome"); var busy = new List<string>(); Check(c.Run(K("browsers"), true, now, busy) == 0 && File.Exists(cache) && busy.SequenceEqual(new[] { "chrome" }), "an open browser is left alone and named"); sys.Open.Clear();
            foreach (var k in Cleaner.Kinds) c.Run(k, true, now);
            Check(!File.Exists(cache) && !File.Exists(second) && !File.Exists(dump) && !File.Exists(discord) && !File.Exists(shader) && sys.InBin == 0, "ticked leftovers are gone"); Check(File.Exists(history) && File.Exists(login) && File.Exists(cookies) && File.Exists(token) && File.Exists(fresh), "history, passwords, sign-ins and new temporary files stay");
            Check(File.Exists(outside), "a link never leads outside" + (linked ? "" : " (no links here)")); Check(new Cleaner(new PretendClean()).Run(K("browsers"), true, now) == 0, "unknown folders are nothing");
            Check(Cleaner.Kinds.SelectMany(k => k.Places).All(p => p.Path.StartsWith("%") && p.Path.Count(x => x == '\\') >= 1 && !p.Path.Contains("..")), "every place is a fixed folder below a known one");
            var st = new CleanSettings(); Check(st.Wants(K("temp")) && !st.Wants(K("shaders")) && !st.Wants(K("bin")), "shader caches and the Recycle Bin are up to you"); st.Want(K("bin"), true); st.Want(K("temp"), false); st.Sanitize(); Check(st.Wants(K("bin")) && !st.Wants(K("temp")), "choices are kept"); st.Want(K("bin"), false); Check(!st.Wants(K("bin")) && !st.Flipped.Contains("bin"), "and taken back");
        }
        finally { try { File.Delete(Path.Combine(root, "Local", "CrashDumps", "link")); } catch { } Directory.Delete(root, true); }
    }

    static void Mine()
    {
        string root = Temp();
        try
        {
            void Big(string rel, long size, byte mark, int days) { string p = Path.Combine(root, rel.Replace('/', Path.DirectorySeparatorChar)); Directory.CreateDirectory(Path.GetDirectoryName(p)); using (var f = new FileStream(p, FileMode.Create)) { f.SetLength(size); f.Position = 100; f.WriteByte(mark); } File.SetLastWriteTimeUtc(p, DateTime.UtcNow.AddDays(-days)); }
            Big("Downloads/setup.exe", 12 << 20, 1, 90); Big("Downloads/copy (1).exe", 12 << 20, 1, 80); Big("Downloads/other.zip", 12 << 20, 2, 90); Big("Downloads/small.txt", 1 << 20, 3, 900); Big("Documents/huge.bin", 210L << 20, 4, 1); Big("Documents/notes.docx", 12 << 20, 5, 900); Big("Documents/steamapps/common/game.pak", 300L << 20, 6, 5); Big("Documents/mail.pst", 300L << 20, 7, 5);
            var sys = new PretendClean(); sys.Own.Add(Path.Combine(root, "Downloads")); sys.Own.Add(Path.Combine(root, "Documents")); var now = DateTime.UtcNow.AddDays(70); var l = new Cleaner(sys).MyFiles(now); var names = l.Select(f => f.Name).ToList();
            Check(names[0] == "huge.bin" && names.Contains("setup.exe") && names.Contains("other.zip") && !names.Contains("small.txt") && !names.Contains("notes.docx"), "big files, and old ones in Downloads"); Check(!names.Contains("game.pak") && !names.Contains("mail.pst"), "games and mailboxes aren't offered");
            var a = l.First(f => f.Name == "setup.exe"); var b = l.First(f => f.Name == "copy (1).exe"); Check((a.SameAs == null) != (b.SameAs == null) && l.First(f => f.Name == "other.zip").SameAs == null, "a real copy is found, a file of the same size isn't one");
            Big("Downloads/today.zip", 12 << 20, 9, 0); Check(new Cleaner(sys).MyFiles(DateTime.UtcNow.AddMinutes(1)).All(f => f.Name != "today.zip"), "new downloads aren't old yet"); Check(Cleaner.Describe(new BigFile { Path = Path.Combine("x", "Downloads", "a.iso"), When = now.AddDays(-400) }, now) == "Disc image, 13 months old. In Downloads.", "described in words");
        }
        finally { Directory.Delete(root, true); }
    }

    static void Apps()
    {
        var l = Cleaner.PickApps(new[] { "Microsoft.BingNews_4.55.1.0_x64__8wekyb3d8bbwe", "Microsoft.BingNews_4.55.1.0_neutral_split.language-de_8wekyb3d8bbwe", "Microsoft.WindowsStore_1.0.0.0_x64__8wekyb3d8bbwe", "Microsoft.GamingApp_1.0.0.0_x64__8wekyb3d8bbwe", "Microsoft.XboxGamingOverlay_1.0.0.0_x64__8wekyb3d8bbwe", "NVIDIACorp.NVIDIAControlPanel_8.1.0.0_x64__56jybvy8sckqj", "RealtekSemiconductorCorp.RealtekAudioControl_1.0.0.0_x64__dt26b99r8h8gj", "Microsoft.WindowsCalculator_1.0.0.0_x64__8wekyb3d8bbwe", "Microsoft.VCLibs.140.00_14.0.0.0_x64__8wekyb3d8bbwe", "SpotifyAB.SpotifyMusic_1.0.0.0_x64__zpdnekdrzrea0", "king.com.CandyCrushSaga_1.0.0.0_x86__kgqvnymyfvs32" });
        Check(l.Select(a => a.Title).SequenceEqual(new[] { "Candy Crush Saga", "News" }), "only extras are offered: never the Store, Xbox, drivers or parts of Windows");
    }

    static void Startup()
    {
        Check(StartupApps.IsOn(null) && StartupApps.IsOn(new byte[] { 2, 0 }) && StartupApps.IsOn(new byte[] { 6 }) && !StartupApps.IsOn(new byte[] { 3 }) && !StartupApps.IsOn(new byte[] { 7, 0 }), "read the way Task Manager writes it"); var off = StartupApps.Bytes(false, DateTime.UtcNow); Check(off.Length == 12 && off[0] == 3 && BitConverter.ToInt64(off, 4) > 0 && StartupApps.IsOn(StartupApps.Bytes(true, DateTime.UtcNow)), "and written the same way");
        Check(StartupApps.ProgramOf("\"C:\\A B\\c.exe\" --min") == "C:\\A B\\c.exe" && StartupApps.ProgramOf("C:\\A B\\c.exe /x") == "C:\\A B\\c.exe", "the program in a command"); Check(StartupApps.TitleOf(new StartupApp { Name = "MicrosoftEdgeAutoLaunch_ABC" }) == "Microsoft Edge" && StartupApps.TitleOf(new StartupApp { Name = "x.lnk", Folder = true }) == "X", "names people know");
    }

    static void Pc()
    {
        foreach (var (part, v) in new[] { ("CMK16GX4M2B3200C16", 3200), ("F4-3600C16-8GVK", 3600), ("F5-6000J3038F16G", 6000), ("KF432C16BB/8", 3200), ("KF560C36-16", 6000), ("BL8G32C16U4B.8FE", 3200), ("CT16G48C40U5.M8A1", 4800), ("TEAMGROUP-UD4-3200", 3200), ("HMA81GU6CJR8N-XN", 0), ("M378A1G43AB2-CWE", 0), ("", 0), (null, 0) }) Check(PcCheck.SpeedIn(part) == v, "memory " + (part ?? "none") + " is " + PcCheck.SpeedIn(part));
        byte[] Stick(int mb, int rated, int now, params string[] text) { var d = new byte[0x28]; d[0] = 17; d[1] = 0x28; void W(int at, int v) { d[at] = (byte)v; d[at + 1] = (byte)(v >> 8); } W(0x0C, mb > 0x7FFE ? 0x7FFF : mb); if (mb > 0x7FFE) BitConverter.GetBytes(mb).CopyTo(d, 0x1C); W(0x15, rated); W(0x20, now); d[0x10] = 1; d[0x11] = 2; d[0x1A] = 3; return d.Concat(text.SelectMany(t => System.Text.Encoding.ASCII.GetBytes(t).Concat(new byte[] { 0 }))).Concat(new byte[] { 0 }).ToArray(); }
        var other = new byte[] { 1, 6, 0, 0, 9, 9, (byte)'A', 0, 0 }; var bare = new byte[] { 32, 4, 0, 0, 0, 0 }; var end = new byte[] { 127, 4, 0, 0, 0, 0 };
        var table = new byte[8].Concat(other).Concat(bare).Concat(Stick(16384, 2133, 2133, "DIMM_A2", "BANK 1", "CMK32GX4M2E3200C16 ")).Concat(Stick(0, 0, 0, "DIMM_A1", "BANK 0", "NO DIMM")).Concat(Stick(49152, 2133, 2133, "DIMM_B2", "BANK 3", "CMK32GX4M2E3200C16")).Concat(end).ToArray();
        var s = PcCheck.Sticks(table, 8); Check(s.Count == 2 && s[0].Bytes == 16L << 30 && s[1].Bytes == 48L << 30 && s[0].Slot == "DIMM_A2" && s[0].Part == "CMK32GX4M2E3200C16" && s[0].Now == 2133, "memory sticks out of the PC's own description"); Check(PcCheck.Sticks(table.Take(40).ToArray(), 8) != null && PcCheck.Sticks(new byte[] { 17, 200, 0, 0 }).Count == 0, "a broken description isn't a crash");
        var now5 = new DateTime(2026, 12, 22); Finding F(PcFacts f, string id) => PcCheck.Look(f, now5).FirstOrDefault(x => x.Id == id); var facts = new PcFacts { Sticks = s, Memory = 64L << 30, UpHours = 10, Free = 300L << 30 };
        Check(F(facts, "memspeed").Level == 2 && F(facts, "memchannel").Level == 0, "slow memory is found, right slots are fine"); foreach (var x in s) x.Now = 3200; Check(F(facts, "memspeed").Level == 0, "at its own speed all is well"); s[1].Slot = "DIMM_A1"; Check(F(facts, "memchannel").Level == 2, "two sticks on one channel"); Check(F(new PcFacts { Sticks = { s[0] } }, "memchannel").Level == 1, "one stick");
        Check(F(new PcFacts { Memory = 8L << 30 }, "memsize").Level == 2 && F(new PcFacts { Free = 5L << 30 }, "space").Fix == FixKind.Clean && F(new PcFacts { UpHours = 24 * 9 }, "restart").Level == 1 && F(new PcFacts { Driver = now5.AddYears(-1), Card = "NVIDIA GeForce" }, "driver").Level == 1 && F(new PcFacts { Driver = now5.AddDays(-40) }, "driver").Level == 0 && F(new PcFacts { Game = "Rust", GameDrive = "D:", GameHdd = true }, "gamedrive").Level == 2, "each thing on its own");
        Check(PcCheck.Look(new PcFacts(), now5).Count == 0, "what isn't known isn't mentioned"); var order = PcCheck.Look(new PcFacts { Memory = 8L << 30, UpHours = 200, Free = 300L << 30 }, now5); Check(order.Select(x => x.Level).SequenceEqual(order.Select(x => x.Level).OrderByDescending(x => x)), "the worst comes first");
    }

    static void Lag()
    {
        StatValues V(double fps, double cpu = .5, double gpu = .7, double temp = 65, double mem = .6) => new StatValues { Fps = fps, Cpu = cpu, Gpu = gpu, GpuTemp = temp, Memory = mem };
        Session Run(Action<LagLog, int> each, double temp = 65) { var l = new LagLog(); for (int i = 0; i < 1200; i++) each(l, i); return new Session { Game = "RustClient", Seconds = 1200, Temp = temp, Lag = l.End() }; }
        string First(Session s) => LagFinder.Explain(s).First().Id; bool Slow(int i) => i % 100 < 6;
        Check(First(Run((l, i) => l.Add(V(120 + i % 9)))) == "good", "a steady session is a good one"); Check(First(Run((l, i) => l.Add(Slow(i) ? V(45, mem: .97) : V(120)))) == "memory", "memory full");
        Check(First(Run((l, i) => l.Add(Slow(i) ? V(45, temp: 91) : V(120)), 91)) == "hot", "too hot"); Check(First(Run((l, i) => l.Add(Slow(i) ? V(45, .97) : V(120)))) == "cpu", "processor"); Check(First(Run((l, i) => l.Add(Slow(i) ? V(45, .5, .99) : V(120)))) == "card", "graphics card"); Check(First(Run((l, i) => l.Add(Slow(i) ? V(45) : V(120)))) == "game", "nothing on the PC: the game");
        var o = Run((l, i) => l.Add(Slow(i) ? V(45, .7) : V(120), "chrome", Slow(i) ? .3 : .01)); Check(First(o) == "other" && LagFinder.Explain(o)[0].Title.StartsWith("Chrome"), "another program");
        var w = Run((l, i) => { l.Wifi = true; l.Add(V(120)); if (i % 5 == 0) l.Ping(i % 100 == 0 ? 400 : 30, i % 100 == 0 ? 300 : 3); }); Check(First(w) == "net" && w.Lag.Wifi && w.Lag.AtHome == w.Lag.Spikes && w.Lag.Spikes == 12 && LagFinder.Explain(w)[0].Title.Contains("Wi-Fi"), "Wi-Fi drops start at the router");
        var n = Run((l, i) => { l.Add(V(120)); if (i % 5 == 0) l.Ping(i % 100 == 0 ? -1 : 30, 3); }); Check(First(n) == "net" && n.Lag.AtHome == 0 && LagFinder.Explain(n)[0].Title.Contains("internet"), "the internet dropping out doesn't"); var q = Run((l, i) => { l.Add(V(120)); if (i % 5 == 0) l.Ping(i % 100 == 0 ? 400 : 30, double.NaN); }); Check(q.Lag.AtHome == 0, "a router that never answers isn't blamed");
        Check(First(Run((l, i) => l.Add(V(-1, mem: .96)))) == "memory" && First(Run((l, i) => l.Add(V(-1)))) == "nofps", "without FPS it says what it can"); Check(LagFinder.Explain(new Session()).Count == 0 && new LagLog().End().Played == 0, "old sessions have nothing");
        var js = new System.Web.Script.Serialization.JavaScriptSerializer(); var back = js.Deserialize<Session>(js.Serialize(o)); back.Sanitize(); Check(First(back) == "other" && js.Deserialize<Session>("{\"Game\":\"a\"}").Lag == null, "kept with the session");
        var top = BusyPrograms.Top(new Dictionary<string, double> { ["RustClient"] = .5, ["EasyAntiCheat"] = .4, ["Vivid"] = .3, ["obs64"] = .2 }, new[] { "RustClient" }); Check(top.Key == "obs64", "the game, its anti-cheat and this app are never blamed");
        var r = new Recorder(); r.Begin(new Session { Game = "a" }); for (int i = 0; i < 200; i++) r.Tick(V(100)); r.Tick(null); Check(r.End(200).Lag.Played == 200, "a recording brings its notes along");
    }

    static void Net()
    {
        Hop H(double ms, double wob = 1, int lost = 0) { var h = new Hop { Name = "x" }; for (int i = 0; i < 40; i++) h.Ms.Add(i < lost ? -1 : ms + i % 2 * wob); return h; } string X(Hop a, Hop b, Hop c = null, bool wifi = false) => NetCheck.Explain(a, b, c, wifi).title;
        Check(X(H(2), H(15)) == "Your connection is good" && X(H(2), H(15), H(40)) == "Your connection is good", "good"); Check(X(H(2, 60), H(15, 60), null, true) == "It's your Wi-Fi" && X(H(2, 1, 5), H(15, 1, 5)) == "It's your home network", "at home"); Check(X(H(2), H(15, 1, 6)) == "It's your internet line", "the line");
        Check(X(H(2), H(15), H(40, 1, 6)).StartsWith("It's the server") && X(H(2), H(15), H(40, 1, 40)) == "The server doesn't answer" && X(H(2), H(15), H(180)) == "The server is far away", "the server"); Check(X(H(2, 1, 40), H(15)) == "Your connection is good", "a router that doesn't answer is no problem"); Check(X(H(2), H(1, 1, 40)) == "No internet" && X(H(2, 1, 40), H(1, 1, 40)) == "No connection" && X(null, null) == "", "nothing at all");
        var j = new Hop(); j.Ms.AddRange(new double[] { 10, 20, -1, 10 }); Check(j.Jitter == 10 && j.Loss == .25 && j.Usual == 10 && j.Worst == 20, "the numbers");
    }

    static void Focus()
    {
        var s = new AppSettings(); s.Sanitize(); s.ShowOsd = false; var c = new AppController(s); c.Engine.Init(s, () => { }); bool open = true; c.Runs.StillOpen = (a, b) => open; c.Runs.Changed += () => typeof(AppController).GetMethod("OnRunChanged", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(c, null); var f = (PretendFocus)c.Focus.Sys; var snd = (PretendSound)c.Sound.Sys; var mon = (PretendMonitors)c.Monitors; mon.All.Add(new MonitorInfo { Device = "1", HasHdr = true });
        void Front(string n) { typeof(GameWatch).GetProperty("Front").GetSetMethod(true).Invoke(c.Games, new object[] { n }); typeof(AppController).GetMethod("OnFrontChanged", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(c, null); }
        var g = c.Runs.SetupFor("RustClient"); g.Speaker = "headset"; g.SpeakerName = "Headset"; g.Mic = "gone"; g.Pointer = 6; g.NoAccel = true; g.Hdr = GameChoice.On; s.Focus.Break = 60;
        Front("RustClient"); Check(!f.Win && !f.Keys && f.Toasts == null, "focus mode off: nothing is held back"); Check(snd.Out == "headset" && snd.In == "webcam" && f.PointerSpeed == 6 && f.PointerCurve[2] == 0 && mon.All[0].Hdr, "the game's headset, mouse and HDR; a microphone that isn't there is skipped");
        s.Focus.On = true; s.Focus.Dim = 60; c.Focus.Sync(); Check(f.Win && f.Keys && f.Toasts == 0 && s.Focus.ToastsBefore == "-" && f.Dark == 60 && c.Focus.Active, "focus mode on, and how it was is written down");
        Front("chrome"); Check(!f.Win && !f.Keys && f.Dark == 0 && f.PointerSpeed == 10 && f.PointerCurve[2] == 1 && snd.Out == "headset" && f.Toasts == 0, "alt-tab: keys, mouse and screens are back, the headset waits for the game to close");
        Front("RustClient"); Check(!c.Focus.Remind(c.Runs.Since.AddMinutes(59)) && c.Focus.Remind(c.Runs.Since.AddMinutes(61)) && !c.Focus.Remind(c.Runs.Since.AddMinutes(70)) && c.Focus.Remind(c.Runs.Since.AddMinutes(125)), "one reminder an hour");
        // cut off: the next start puts it back
        var js = new System.Web.Script.Serialization.JavaScriptSerializer(); var s2 = js.Deserialize<AppSettings>(js.Serialize(s)); s2.Sanitize(); s2.ShowOsd = false; var c2 = new AppController(s2); ((PretendFocus)c2.Focus.Sys).Toasts = 0; ((PretendSound)c2.Sound.Sys).Out = "headset"; ((PretendMonitors)c2.Monitors).All.Add(new MonitorInfo { Device = "1", HasHdr = true, Hdr = true }); c2.Focus.Sync(); Check(((PretendFocus)c2.Focus.Sys).Toasts == null && ((PretendSound)c2.Sound.Sys).Out == "speakers" && !((PretendMonitors)c2.Monitors).All[0].Hdr && s2.Focus.SpeakerBefore == "", "after a crash everything is put back at the next start");
        open = false; Front("chrome"); c.Runs.Check(); Check(snd.Out == "speakers" && f.Toasts == null && s.Focus.ToastsBefore == "" && !mon.All[0].Hdr, "the game closed: all of it is back");
        open = true; Front("RustClient"); snd.Out = "speakers"; open = false; Front("chrome"); c.Runs.Check(); Check(snd.Out == "speakers", "a headset you switch yourself stays switched"); f.Toasts = 0; open = true; Front("RustClient"); open = false; Front(""); c.Runs.Check(); Check(f.Toasts == 0, "notifications you turned off yourself stay off");
        Check(!g.Empty && !new GameSetup { Program = "x", Pointer = 4 }.Empty && new GameSetup { Program = "x" }.Empty, "a setup with only a mouse speed counts"); c.Dispose();
    }

    static void Ready()
    {
        List<ReadyItem> L(ReadyFacts f) => ReadyCheck.Look(f); var ok = L(new ReadyFacts { Down = 1000, Ping = 20, Memory = .4, Free = 200L << 30, Speaker = "Headset", HasMic = true }); Check(ok.All(x => x.Level == 0) && ok.Count == 4, "all fine");
        int Lv(ReadyFacts f, string id) => L(f).First(x => x.Id == id).Level; Check(Lv(new ReadyFacts { Down = 5e6 }, "net") == 2 && Lv(new ReadyFacts { Online = false }, "net") == 2 && Lv(new ReadyFacts { Memory = .95 }, "memory") == 2 && Lv(new ReadyFacts { Free = 1L << 30 }, "drive") == 2 && Lv(new ReadyFacts { HasMic = true, MicMuted = true }, "mic") == 1 && Lv(new ReadyFacts { SoundMuted = true }, "sound") == 2 && Lv(new ReadyFacts { Speaker = "A", Wanted = "B", WantedMissing = true }, "sound") == 1 && Lv(new ReadyFacts { OnBattery = true }, "battery") == 2, "each warning");
    }

    static void Notes()
    {
        Check(Extras.Parse("15") == 900 && Extras.Parse("7:30") == 450 && Extras.Parse("1:10:00") == 4200 && Extras.Parse("x") == 0 && Extras.Parse("") == 0 && Extras.Parse("0:02") == 0 && Extras.Parse("999") == 0 && Extras.Parse("-5") == 0, "times are read"); Check(Extras.Clock(900) == "15:00" && Extras.Clock(59.2) == "1:00" && Extras.Clock(3661) == "1:01:01" && Extras.Clock(-3) == "0:00", "and written");
        var s = new AppSettings(); s.Extras.Lines.Add(new NoteLine { Text = " a\nb " }); s.Extras.Lines.Add(new NoteLine { Text = "  " }); s.Extras.Back = 400; s.Sanitize(); Check(s.Extras.Lines.Count == 1 && s.Extras.Lines[0].Text == "ab" && s.Extras.Back == 100 && s.Extras.Timers.Count == 3 && s.Extras.Timers[0].Seconds == 900, "notes are cleaned, timers start with three"); s.Extras.Timers.Clear(); s.Sanitize(); Check(s.Extras.Timers.Count == 0, "deleted timers stay deleted");
        s.ShowOsd = false; var c = new AppController(s); var t = new GameTimer { Name = "Crate", Seconds = 900 }; s.Extras.Timers.Add(t); KeyActions.Run(c, new KeyBind { Action = "timer", Target = t.Id }); Check(c.Extras.IsRunning(t) && s.Extras.TimersUsed, "a key starts a timer"); System.Threading.Thread.Sleep(30); KeyActions.Run(c, new KeyBind { Action = "timer", Target = t.Id }); Check(!c.Extras.IsRunning(t), "and stops it");
        Check(c.Extras.TickNext() == "ab" && c.Extras.TickNext() == null, "ticks off the next line"); Theme.Dpi = 1; foreach (var id in new[] { "notes", "timers", "music" }) using (var a = Extras.Sample(s.Extras, id, 100)) using (var b = Extras.Sample(s.Extras, id, 160)) Check(b.Width > a.Width * 1.4 && a.Height > 30 && OverlayEditor.Ids.Contains(id), id + " can be drawn and placed");
        MusicWatch.Pretend = () => new Song { Title = "Song", Artist = "Band", Playing = true }; c.Extras.Music.Ask(); var q = QuickMenu.ItemsFor(c, null, null); Check(q.Any(i => i.Name == "Music" && i.Value() == "Song") && q.Any(i => i.Name == "Crate" && i.Value() == "Start"), "the quick menu has the song and your timers"); MusicWatch.Pretend = null; c.Dispose();
    }

    static void Trim()
    {
        byte[] U(int type, int n, int seed) => new byte[] { 0, 0, 0, 1, (byte)type }.Concat(Enumerable.Range(0, n).Select(i => (byte)((i * 7 + seed) % 200 + 3))).ToArray(); var data = new List<byte>(); var v = new List<Packet>(); long step = 10000000L / 60;
        for (int i = 0; i < 600; i++) { bool k = i % 60 == 0; var b = (k ? U(0x67, 12, 1).Concat(U(0x68, 4, 2)).Concat(U(0x65, 900, i)) : U(0x41, 200, i)).ToArray(); v.Add(new Packet { Time = i * step, Offset = data.Count, Length = b.Length, Key = k }); data.AddRange(b); }
        var ad = Enumerable.Range(0, 465 * 60).Select(i => (byte)(i / 60)).ToArray(); var a = Enumerable.Range(0, 465).Select(i => new Packet { Time = 90000 + i * 1024L * 10000000 / 48000, Offset = i * 60, Length = 60, Key = true }).ToList(); string dir = Temp(), f = Path.Combine(dir, "a.mp4"), g = Path.Combine(dir, "b.mp4");
        try
        {
            Mp4.Write(f, 1920, 1080, data.ToArray(), v, ad, a); var m = Movie.Open(f); Check(m.W == 1920 && m.H == 1080 && m.Video.Count == 600 && m.Sound.Count == 465 && m.Video.Count(p => p.Key) == 10 && m.Fps == 60 && Math.Abs(m.Seconds - 10) < .02, "our own clips can be read back");
            Check(Enumerable.Range(0, 600).All(i => Math.Abs(m.Video[i].Time - v[i].Time) < 200) && Math.Abs(m.Sound[100].Time - a[100].Time) < 20000, "every picture and sound at its time"); Check(m.KeyBefore(3.5) == m.Video[180].Time && m.KeyBefore(0) == 0 && m.KeyBefore(4) == m.Video[240].Time, "cuts begin at a key picture");
            double len = m.Cut(g, 3.5, 7.25); var c = Movie.Open(g); Check(Math.Abs(len - 4.25) < .03 && c.Video.Count >= 255 && c.Video.Count <= 256 && c.Video[0].Key && c.Video[0].Time == 0 && Math.Abs(c.Seconds - 4.25) < .03, "the part in between, " + len.ToString("0.00") + " s");
            var bytes = File.ReadAllBytes(g); byte[] want = data.Skip((int)v[180].Offset + 5 + 12 + 5 + 4 + 5 - 1).Take(300).ToArray(), got = bytes.Skip((int)c.Video[0].Offset + 4).Take(300).ToArray(); Check(want.SequenceEqual(got), "the pictures are copied, not changed"); Check(bytes[c.Sound[0].Offset] == (byte)m.Sound.FindIndex(p => p.Time >= m.Video[180].Time) && c.Sound.Count > 190, "with the sound that belongs to it"); Check(Math.Abs(m.SizeOf(3.5, 7.25) - new FileInfo(g).Length) < 20000, "the size is told beforehand");
            bool threw = false; try { File.WriteAllBytes(g, bytes.Take(500).ToArray()); Movie.Open(g); } catch (InvalidDataException) { threw = true; } catch (EndOfStreamException) { threw = true; } Check(threw, "half a file is refused"); threw = false; try { File.WriteAllBytes(g, new byte[300]); Movie.Open(g); } catch (InvalidDataException) { threw = true; } Check(threw, "and so is something else");

            // smaller, with a stand-in decoder and compressor
            var plan = Movie.Plan(1920, 1080, 60, 15, 20000000); Check(plan.h == 1080 && plan.fps == 60, "15 seconds fit in 20 MB at full size"); plan = Movie.Plan(1920, 1080, 60, 60, 20000000); Check(plan.h == 720 && plan.fps == 30 && plan.w == 1280, "a minute gets smaller pictures (" + plan + ")"); plan = Movie.Plan(2560, 1440, 60, 120, 10000000); Check(plan.h <= 432 && plan.h > 300 && plan.w % 2 == 0, "two minutes in 10 MB (" + plan + ")");
            foreach (var (sec, mb) in new[] { (10, 10), (30, 10), (30, 20), (60, 50), (180, 50) }) { var p = Movie.Plan(2560, 1440, 60, sec, mb * 1000000L); Check((p.rate + 160000L) * sec / 8 <= mb * 1000000L, sec + " s fit in " + mb + " MB"); }
            VideoFile.Pretend = t => { var p = new byte[1920 * 1080 * 3 / 2]; for (int i = 0; i < p.Length; i += 997) p[i] = 90; return p; }; VideoFile.FakeEnd = 600 * step; VideoFile.FakeStep = step; int size = 9000; var times = new List<long>();
            MediaWriter.Pretend = (pic, t) => { times.Add(t); bool k = times.Count % 30 == 1; return (k ? U(0x67, 12, 1).Concat(U(0x68, 4, 2)).Concat(U(0x65, size, 3)) : U(0x41, size, 4)).ToArray(); };
            // MediaWriter.Startup needs Windows; everything after it is checked in Wine
            VideoFile.Pretend = null; MediaWriter.Pretend = null;
        }
        finally { VideoFile.Pretend = null; MediaWriter.Pretend = null; Directory.Delete(dir, true); }
        // shrinking a picture keeps its brightness
        VideoFile.Pretend = t => { var p = new byte[64 * 36 * 3 / 2]; for (int y = 0; y < 36; y++) for (int x = 0; x < 64; x++) p[y * 64 + x] = (byte)(x < 32 ? 40 : 200); for (int i = 64 * 36; i < p.Length; i += 2) { p[i] = 100; p[i + 1] = 150; } return p; }; VideoFile.FakeEnd = 10 * step; VideoFile.FakeStep = step;
        try { using (var x = new VideoFile("x", 64, 36)) { x.Seek(0); Check(x.Next(out long t0) && t0 == 0 && x.Next(out long t1) && t1 == step, "one picture after the other"); foreach (var (w, h) in new[] { (64, 36), (32, 18), (42, 24), (24, 14) }) { var d = x.Scaled(w, h); Check(d[w * 2 + 2] == 40 && d[w * 3 - 2] == 200 && d[w * h] == 100 && d[w * h + 1] == 150, "scaled to " + w + " × " + h); } using (var b = x.Picture(32)) Check(b.Width == 32 && b.Height == 18 && b.GetPixel(4, 9).G < b.GetPixel(28, 9).G, "and shown"); } }
        finally { VideoFile.Pretend = null; }
    }

    static void Tracks()
    {
        byte[] U(int type, int n, int seed) => new byte[] { 0, 0, 0, 1, (byte)type }.Concat(Enumerable.Range(0, n).Select(i => (byte)((i * 7 + seed) % 200 + 3))).ToArray(); double step = 10000000.0 / 240; string dir = Temp(), f = Path.Combine(dir, "a.mp4"), g = Path.Combine(dir, "b.mp4");
        try
        {
            // four seconds at 240 frames, written the way a long recording is: three tracks, one of them starting late
            using (var l = new Mp4.Live(f, 1920, 1080, new[] { "Everything", "Game", "Voice chat" }, null))
            {
                l.Sound(0, new byte[40], 40, 0); int ai = 0;
                for (int i = 0; i < 980; i++)
                {
                    long t = (long)(i * step); bool k = i % 240 == 20; var b = (k ? U(0x67, 12, 1).Concat(U(0x68, 4, 2)).Concat(U(0x65, 500, i)) : U(0x41, 90, i)).ToArray(); l.Video(b, b.Length, t, k);
                    for (; ai * 1024L * 10000000 / 48000 <= t; ai++) { long at = ai * 1024L * 10000000 / 48000; l.Sound(0, Enumerable.Repeat((byte)1, 60).ToArray(), 60, at); l.Sound(1, Enumerable.Repeat((byte)2, 50).ToArray(), 50, at); if (at > 20000000) l.Sound(2, Enumerable.Repeat((byte)3, 40).ToArray(), 40, at); }
                }
                Check(l.Seconds > 3.9 && l.Finish() && l.Error == "" && !l.Finish(), "a long recording is written while it happens");
            }
            var m = Movie.Open(f); Check(m.Video.Count == 960 && m.Fps == 240 && m.Video[0].Key && Math.Abs(m.Seconds - 4) < .02 && Math.Abs(Mp4.LengthOf(f) - 4) < .1, "it starts at the first whole picture and keeps all 240 a second");
            Check(m.Sounds.Select(s => s.Name).SequenceEqual(new[] { "Everything", "Game", "Voice chat" }), "every sound has its own named track"); var all = File.ReadAllBytes(f); Check(Enumerable.Range(0, 3).All(i => m.Sounds[i].Packets.All(p => all[p.Offset] == i + 1 && all[p.Offset + p.Length - 1] == i + 1)), "with its own sound in it"); Check(Math.Abs(m.Sounds[2].Packets[0].Time - (20000000 - 20 * step)) < 400000, "and a late one starts late");
            m.Cut(g, 1, 3); var c = Movie.Open(g); Check(c.Sounds.Count == 3 && c.Video.Count == 480 && c.Sounds[1].Name == "Game", "a cut keeps the tracks"); m.Cut(g, 1, 3, 1, 1); c = Movie.Open(g); all = File.ReadAllBytes(g); Check(c.Sounds.Count == 1 && c.Sounds[0].Name == "Game" && all[c.Sound[5].Offset] == 2, "or only the one you pick"); m.Cut(g, 1, 3, 1, Movie.NoSound); Check(Movie.Open(g).Sounds.Count == 0, "or none");
            double len = m.Cut(g, 1, 3, 4); c = Movie.Open(g); Check(Math.Abs(len - 8) < .05 && c.Fps == 60 && c.Video.Count == 480 && Math.Abs(c.Seconds - 8) < .05 && c.Sounds.Count == 0, "240 a second at a quarter of the speed is smooth slow motion"); Check(m.SizeOf(1, 3, 4) < m.SizeOf(1, 3), "without sound it's smaller");
            byte[] head = File.ReadAllBytes(f); string text = System.Text.Encoding.ASCII.GetString(head); int flags(int n) { int at = -1; for (int i = 0; i <= n; i++) at = text.IndexOf("tkhd", at + 1); return head[at + 7]; } Check(flags(1) == 3 && flags(2) == 2 && flags(3) == 2, "players use the first sound track");
            using (var l = new Mp4.Live(g, 64, 64, new string[0], null)) { l.Video(U(0x41, 9, 1), 14, 0, false); Check(!l.Finish(), "nothing worth keeping is no file"); }
        }
        finally { Directory.Delete(dir, true); }

        var j = new ClipJob { Sound = true }; Check(ClipSound.NamesFor(j).SequenceEqual(new[] { "Everything" }) && ClipSound.NamesFor(new ClipJob { Sound = false }).Count == 0, "one track as before"); j = new ClipJob { OnlyGame = true, OnlyVoice = true, OnlyOthers = true, OnlyMic = true }; Check(ClipSound.NamesFor(j).SequenceEqual(new[] { "Everything", "Game", "Voice chat", "Other apps", "Microphone" }), "everything first, then each on its own");
        var s = new ClipSettings(); foreach (var (put, got) in new[] { (30, 30), (60, 60), (100, 120), (144, 144), (240, 240), (999, 240), (0, 30) }) { s.Fps = put; s.Sanitize(); Check(s.Fps == got, put + " becomes " + got); }
        Check(ClipJob.Rate(1920, 1080, 240, 1) > 2.5 * ClipJob.Rate(1920, 1080, 60, 1) && new ClipSettings { Fps = 240 }.SizeOf(1920, 1080, 144) < new ClipSettings { Fps = 240 }.SizeOf(1920, 1080), "more frames take more room, but never more than the screen shows");

        var gate = new NoiseGate(); short[] Tone(double level, int n) => Enumerable.Range(0, n).SelectMany(i => { short v = (short)(level * 32767 * Math.Sin(i * .1)); return new[] { v, v }; }).ToArray(); var hum = Tone(.002, 9600); gate.Run(hum, 9600); Check(hum.All(v => v == 0), "room noise is shut out"); var talk = Tone(.2, 9600); var was = (short[])talk.Clone(); gate.Run(talk, 9600); Check(talk.Skip(2000).SequenceEqual(was.Skip(2000)), "talking comes through untouched");
        hum = Tone(.002, 9600); gate.Run(hum, 9600); Check(hum.Any(v => v != 0), "it stays open for a moment after a word"); for (int i = 0; i < 3; i++) { hum = Tone(.002, 9600); gate.Run(hum, 9600); } Check(hum.All(v => v == 0), "and then closes");
        Check(KeyActions.Find("clip.record") != null && KeyActions.Find("clip.shot") != null && KeyActions.Find("clip.minute") != null, "keys for all of it"); var p = Movie.Plan(1920, 1080, 240, 5, 20000000); Check(p.fps == 120 && p.h == 1080, "five short seconds keep 120 frames in 20 MB");
    }

    static AppController New(Action<AppSettings> set = null)
    {
        var s = new AppSettings(); s.Sanitize(); s.SelectedProfileId = "builtin.summer"; set?.Invoke(s);
        var c = new AppController(s); c.Engine.Init(s, () => { }); c.Runs.StillOpen = (a, b) => true; return c;
    }
    static void MoreBass()
    {
        double Near(double a, double b) => Math.Abs(a - b); var shelf = Biquad.LowShelf(100, 9, .7); Check(Near(shelf.Db(20), 9) < .5 && Near(shelf.Db(100), 4.5) < .1 && Near(shelf.Db(2000), 0) < .1, "the shelf lifts what's low and leaves the rest"); Check(Near(Biquad.Peak(1000, -6, 1.41).Db(1000), -6) < .01 && Near(Biquad.LowPass(100).Db(100), -3.01) < .05 && Near(Biquad.HighPass(24).Db(200), 0) < .1, "the other shapes");
        double Tone(double f, double db, double level, out double peak) { var b = new BassFilter(); double sum = 0; peak = 0; int n = 0; for (int k = 0; k < 40; k++) { var d = new float[4800]; for (int i = 0; i < 2400; i++) d[i * 2] = d[i * 2 + 1] = (float)(level * Math.Sin(2 * Math.PI * f * (k * 2400 + i) / 48000)); peak = Math.Max(peak, b.Run(d, 2400, db, 100)); if (k >= 20) for (int i = 0; i < 4800; i++) { sum += d[i] * (double)d[i]; n++; } } return Math.Sqrt(sum / n) / (level / Math.Sqrt(2)); }
        double low = Tone(50, 9, .05, out _), high = Tone(2000, 9, .05, out _); Check(Near(10 * Math.Log10(1 + low * low), 9) < .6, "together with the sound it's as much louder as you asked: " + (10 * Math.Log10(1 + low * low)).ToString("0.0")); Check(high < .02, "voices and steps aren't in it: " + high.ToString("0.000")); Tone(50, 15, 1, out double top); Check(top > .8 && top < 1, "a loud explosion never goes over the top");

        var s = new BassSettings(); Check(!s.On && Equalizer.Lines(s).IndexOf("Filter ") < 0 && Equalizer.Lines(s).IndexOf("Preamp") < 0, "off means nothing is changed"); s.On = true; string t = Equalizer.Lines(s); Check(t.Contains("\r\nFilter 1: ON LSC Fc 100 Hz Gain 8.0 dB Q 0.7\r\n") && Equalizer.Loudest(s) > 7.95 && Equalizer.Loudest(s) < 9, "bass for Equalizer APO: " + t);
        var was = System.Threading.Thread.CurrentThread.CurrentCulture; System.Threading.Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("de-DE"); s.Gain = 7.5; s.EqOn = true; s.Eq[5] = -2.5; t = Equalizer.Lines(s); System.Threading.Thread.CurrentThread.CurrentCulture = was; Check(t.Contains("Gain 7.5 dB") && t.Contains("Filter 2: ON PK Fc 1000 Hz Gain -2.5 dB Q 1.41") && !t.Contains(","), "numbers have a dot in every language");
        foreach (var p in Equalizer.Presets) { var x = new BassSettings { EqOn = true, Eq = p.db }; double m = Enumerable.Range(0, 200).Max(i => Equalizer.Db(x, 20 * Math.Pow(1000, i / 199.0))); Check(p.db.Length == 10 && m - Equalizer.Loudest(x) < .1, p.name + " can't clip"); }
        s = new BassSettings { Gain = 99, Freq = 1, For = BassFor.App, App = "", Eq = new[] { 50.0, double.NaN } }; s.Sanitize(); Check(s.Gain == 15 && s.Freq == 40 && s.For == BassFor.Everything && s.Eq.Length == 10 && s.Eq[0] == 12 && s.Eq[1] == 0, "strange values are cleaned"); foreach (var p in BassSettings.Presets) { var x = new BassSettings { Gain = p.gain, Freq = p.freq }; x.Sanitize(); Check(x.Is(p), p.name + " is within the limits"); }

        string dir = Temp(); try
        {
            string main = Path.Combine(dir, "config.txt"), mine = Path.Combine(dir, "batware.txt"); var a = new EqualizerApo(dir); Check(!a.Installed, "an empty folder isn't Equalizer APO"); var yours = new byte[] { 0xEF, 0xBB, 0xBF }.Concat(System.Text.Encoding.UTF8.GetBytes("Preamp: -6 dB\r\n# größer\r\nDevice: Headset\r\nInclude: example.txt")).ToArray(); File.WriteAllBytes(main, yours); Check(a.Installed, "found");
            a.Put(Equalizer.Lines(new BassSettings())); Check(!File.Exists(mine) && File.ReadAllBytes(main).SequenceEqual(yours), "nothing is touched before you use it"); string on = Equalizer.Lines(new BassSettings { On = true }); a.Put(on); a.Put(on); var now = File.ReadAllBytes(main); var line = System.Text.Encoding.ASCII.GetBytes("Include: batware.txt\r\n");
            Check(File.ReadAllText(mine) == on && now.SequenceEqual(yours.Take(3).Concat(line).Concat(yours.Skip(3))), "one line is added at the top, once, and yours stays byte for byte"); a.Put(Equalizer.Lines(new BassSettings())); Check(!File.ReadAllText(mine).Contains("Filter ") && Directory.GetFiles(dir).Length == 2, "off empties our file and leaves nothing behind");

            var c = New(null); c.Bass.Apo.Demo(dir); c.Bass.Look(); Check(c.Bass.HasApo && c.Bass.ByApo, "the app sees it's installed"); c.Bass.Toggle(true); Check(File.ReadAllText(mine).Contains("LSC") && c.Bass.Working, "the switch writes it"); c.Settings.Bass.Playing = true; c.Bass.Sync(); Check(!File.ReadAllText(mine).Contains("LSC") && !c.Bass.Wanted, "only while you play"); c.Settings.Bass.Playing = false; c.Settings.Bass.BuiltIn = true; c.Bass.Sync(); Check(!File.ReadAllText(mine).Contains("LSC"), "the built-in way doesn't do it twice"); c.Settings.Bass.BuiltIn = false; c.Bass.Sync();
            KeyActions.Find("bass.up").Do(c, new KeyBind { Amount = 10 }); Check(c.Settings.Bass.Gain == 9, "a key gives more: " + c.Settings.Bass.Gain); KeyActions.Find("bass.toggle").Do(c, new KeyBind()); Check(!c.Settings.Bass.On && !File.ReadAllText(mine).Contains("LSC"), "and switches it off"); c.Bass.Toggle(true); c.Bass.Dispose(); Check(!File.ReadAllText(mine).Contains("LSC"), "closing the app gives the normal sound back");
        }
        finally { Directory.Delete(dir, true); }
    }

    static void Looking()
    {
        Check(Backdrops.All.Length == 39 && Backdrops.All.Select(b => b.Id).Distinct().Count() == 39 && Backdrops.All.Select(b => b.Name).Distinct().Count() == 39, "39 backgrounds, each its own"); Check(Backdrops.Groups.All(g => Backdrops.All.Count(b => b.Group == g) >= 5) && Backdrops.All.All(b => Backdrops.Groups.Contains(b.Group)), "every one is in a group");
        using (var z = new System.IO.Compression.GZipStream(File.OpenRead("assets/shaders.bin"), System.IO.Compression.CompressionMode.Decompress)) using (var r = new BinaryReader(z)) { var names = new List<string>(); int n = r.ReadInt32(); for (int i = 0; i < n; i++) { names.Add(r.ReadString()); int len = r.ReadInt32(); Check(len > 100, names.Last() + " is compiled"); r.ReadBytes(len); } Check(Backdrops.All.All(b => names.Contains(b.Shader)), "and has its drawing"); }
        foreach (var w in Looks.Whole) { var l = new LookSettings { Size = 110, SideRight = true }; w.Use(l); var was = l.Backdrop.Clone(); l.Sanitize(); Check(w.Is(l) && l.Backdrop.SameAs(was) && l.Size == 110 && l.SideRight && Looks.Whole.Count(x => x.Is(l)) == 1, w.Name + " is a complete look and leaves the rest alone"); }
        { var fresh = new LookSettings(); fresh.Sanitize(); Check(Looks.Whole[0].Is(fresh), "the first one is how it comes"); } var o = new LookSettings { Use = 9, PageStyle = -1, CardStyle = 7, MouseLight = 500, Shuffle = 5, Shuffled = null }; o.Sanitize(); Check(o.Use == 2 && o.PageStyle == 0 && o.CardStyle == 3 && o.MouseLight == 100 && o.Shuffle == 2 && o.Shuffled == "", "strange values are cleaned");
        var s = new LookSettings(); var day = new DateTime(2026, 12, 23); var rnd = new Random(1); Check(!Backdrops.Next(s, day, rnd) && s.Backdrop.Kind == new LookSettings().Backdrop.Kind, "nothing changes unless you ask"); s.Sanitize(); s.Shuffle = 2; Check(!Backdrops.Next(s, day, rnd) && !Backdrops.Next(s, day, rnd), "not on the day you switch it on"); string k = s.Backdrop.Kind; Check(Backdrops.Next(s, day.AddDays(1), rnd) && s.Backdrop.Kind != k && !Backdrops.Next(s, day.AddDays(1), rnd), "a new one the next day, once"); s.Shuffle = 1; Check(Backdrops.Next(s, day.AddDays(1), rnd), "or with every start");
    }

    static void EveryGame()
    {
        string dir = Temp(); try
        {
            string S(params string[] p) => Path.Combine(new[] { dir }.Concat(p).ToArray()); void Put(int kb, params string[] p) { var f = S(p); Directory.CreateDirectory(Path.GetDirectoryName(f)); File.WriteAllBytes(f, new byte[kb * 1024]); } void Note(string lib, string id, string name, string folder) { Directory.CreateDirectory(S(lib, "steamapps")); File.WriteAllText(S(lib, "steamapps", "appmanifest_" + id + ".acf"), "\"AppState\"\n{\n\t\"appid\"\t\t\"" + id + "\"\n\t\"name\"\t\t\"" + name + "\"\n\t\"installdir\"\t\t\"" + folder + "\"\n}"); }
            Note("steam", "730", "Counter-Strike 2", "Counter-Strike Global Offensive"); Put(9, "steam", "steamapps", "common", "Counter-Strike Global Offensive", "game", "bin", "win64", "cs2.exe"); Put(900, "steam", "steamapps", "common", "Counter-Strike Global Offensive", "game", "bin", "win64", "vconsole2.exe");
            Note("lib2", "1", "Deep Hole™", "DeepHole"); Put(300, "lib2", "steamapps", "common", "DeepHole", "DeepHole.exe"); Put(800, "lib2", "steamapps", "common", "DeepHole", "FSD", "Binaries", "Win64", "FSD-Win64-Shipping.exe"); Put(2000, "lib2", "steamapps", "common", "DeepHole", "Engine", "Extras", "Redist", "UEPrereqSetup_x64.exe");
            Note("lib2", "2", "Company of Ghosts", "cog"); Put(600, "lib2", "steamapps", "common", "cog", "CompanyGhosts.exe"); Put(1, "lib2", "steamapps", "common", "cog", "CompanyGhosts_Data", "x"); Put(4000, "lib2", "steamapps", "common", "cog", "UnityCrashHandler64.exe"); Put(5000, "lib2", "steamapps", "common", "cog", "extra.exe");
            Note("lib2", "3", "Steamworks Common Redistributables", "Steamworks Shared"); Put(5, "lib2", "steamapps", "common", "Steamworks Shared", "vcredist.exe"); Note("lib2", "4", "Gone Game", "gone"); Note("lib2", "5", "Only Setup", "only"); Put(5, "lib2", "steamapps", "common", "only", "setup.exe");
            File.WriteAllText(S("steam", "steamapps", "libraryfolders.vdf"), "\"libraryfolders\" { \"0\" { \"path\" \"" + S("steam").Replace("\\", "\\\\") + "\" } \"1\" { \"path\" \"" + S("lib2").Replace("\\", "\\\\") + "\" } }");
            var l = Library.Tidy(Library.Steam(S("steam"))); Check(string.Join(",", l.Select(g => g.Name + "=" + g.Program)) == "Company of Ghosts=CompanyGhosts,Counter-Strike 2=cs2,Deep Hole=FSD-Win64-Shipping", "Steam games in every library, each with the right program: " + string.Join(",", l.Select(g => g.Name + "=" + g.Program))); Check(l[1].Launch == "steam://rungameid/730" && l[1].Store == "Steam", "and how to start them");

            Directory.CreateDirectory(S("epic")); Put(700, "fn", "FortniteGame", "Binaries", "Win64", "FortniteClient-Win64-Shipping.exe"); Put(900, "fn", "FortniteGame", "Binaries", "Win64", "FortniteClient-Win64-Shipping_BE.exe"); string J(string app, string main, string name, string folder) => new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(new Dictionary<string, object> { { "AppName", app }, { "MainGameAppName", main }, { "DisplayName", name }, { "InstallLocation", folder }, { "LaunchExecutable", "x.exe" }, { "CatalogNamespace", "fn" }, { "CatalogItemId", "4fe75" } });
            File.WriteAllText(S("epic", "a.item"), J("Fortnite", "Fortnite", "Fortnite", S("fn"))); File.WriteAllText(S("epic", "b.item"), J("Skin", "Fortnite", "A skin", S("fn"))); File.WriteAllText(S("epic", "c.item"), "{broken"); var e = Library.Epic(S("epic")).ToList(); Check(e.Count == 1 && e[0].Program == "FortniteClient-Win64-Shipping" && e[0].Launch == "com.epicgames.launcher://apps/fn%3A4fe75%3AFortnite?action=launch&silent=true", "Epic games without add-ons: " + (e.Count > 0 ? e[0].Program + " " + e[0].Launch : "none")); Check(!Library.Steam(S("nothing")).Any() && !Library.Epic(S("nothing")).Any(), "no store, no trouble");

            var c = New(null); c.Settings.Games.Clear(); c.AddGame(l[2]); c.AddGame(l[2]); var g2 = c.Runs.SetupFor("FSD-Win64-Shipping"); Check(c.Settings.Games.Count == 1 && GameWatch.Pretty("fsd-win64-shipping") == "Deep Hole" && GameLauncher.CommandFor(g2) == "steam://rungameid/1", "a found game comes with its name and Play works"); Check(g2.Empty, "without changing anything yet");
            foreach (var st in GameStyle.All) { st.Use(g2); Check(GameStyle.All.Count(x => x.Is(g2)) == 1, st.Name + " is one of a kind"); } GameStyle.All[0].Use(g2); Check(g2.Empty, "as usual leaves nothing behind"); g2.Launch = "calc.exe"; g2.Sanitize(); Check(g2.Launch == "", "nothing but a store's link can start");
        }
        finally { Directory.Delete(dir, true); Library.Name(new GameSetup[0]); }
        foreach (var (s, ok) in new[] { ("steam://rungameid/730", true), ("steam://rungameid/730 & calc", false), ("steam://run/730//+exec", false), ("com.epicgames.launcher://apps/a%3Ab?action=launch&silent=true", true), ("http://x", false), ("", false), ("steam://rungameid/1\n", false) }) Check(GameLauncher.SafeLaunch(s) == ok, "store link: " + s.Trim());
        Check(GameWatch.Pretty("RustClient") == "Rust" && GameWatch.Pretty("cs2") == "Counter-Strike 2" && GameWatch.Pretty("Thing-Win64-Shipping") == "Thing" && GameWatch.Pretty("notepad") == "notepad" && GameWatch.Pretty("") == "", "games have real names"); Check(Library.LooksInstalled(@"D:\SteamLibrary\steamapps\common\X\x.exe") && !Library.LooksInstalled(@"D:\SteamLibrary\steamapps\common\X\UnityCrashHandler64.exe") && !Library.LooksInstalled(@"C:\Windows\notepad.exe"), "it knows where games live"); Check(new LookSettings().Clicks && !new AppSettings().AddGames, "clicks as before, and no game is added unasked");
    }

    static void Raids()
    {
        var d = Raid.All.First(r => r.Name == "Sheet metal door"); Check(d.Need.SequenceEqual(new[] { 1, 2, 4, 63 }) && d.Cost(0) == 2200 && d.Cost(3) == 1575 && d.Cheapest == 3, "a sheet metal door"); Check(Raid.All.First(r => r.Name == "Stone wall").Cheapest == 0 && Raid.All.All(r => r.Need.Length == 4), "a stone wall is cheapest with C4");
    }
}
