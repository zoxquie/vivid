using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Vivid;

/// <summary>Tests for the parts added in 3.0: game setups, resolution, stats, sound, Rust servers, sharing, looks.</summary>
public static class HubTests
{
    static Action<bool, string> Check;

    public static void Run(Action<bool, string> check)
    {
        Check = check;
        Setups(); ScreenRecovery(); Launching(); Sound(); Stats(); Servers(); Wipes(); Sharing(); LooksTests(); Saving();
        Batware4.Run(Check); Batware41.Run(Check); Batware50.Run(Check);
    }

    static void Front(AppController c, string n) { typeof(GameWatch).GetProperty("Front").GetSetMethod(true).Invoke(c.Games, new object[] { n }); typeof(AppController).GetMethod("OnFrontChanged", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(c, null); }

    static AppController New(Action<AppSettings> set = null)
    {
        var s = new AppSettings(); s.Sanitize(); s.SelectedProfileId = "builtin.summer"; set?.Invoke(s);
        var c = new AppController(s); c.Engine.Init(s, () => { }); bool open = true; c.Runs.StillOpen = (a, b) => open;
        return c;
    }
    static void Close(AppController c) { c.Runs.StillOpen = (a, b) => false; c.Runs.Check(); c.Runs.StillOpen = (a, b) => true; Front(c, "explorer"); }

    static void Setups()
    {
        var c = New(); var scr = (PretendScreens)c.Screens.Sys; var snd = (PretendSound)c.Sound.Sys;
        var music = snd.Add("Spotify", 0.5); var game = snd.Add("RustClient", 1);
        c.Settings.Crosshair.On = false;
        var g = c.Runs.SetupFor("RustClient");
        g.Filter = "builtin.night"; g.Crosshair = SightCatalog.All[5].Id; g.Width = 1440; g.Height = 1080; g.Power = GameChoice.On; g.Stats = GameChoice.On; g.Quiet = true;

        Front(c, "chrome");
        Check(c.OnScreen.Id == "builtin.summer" && !c.Cross.OnScreen && scr.Now.W == 2560, "nothing changes before the game opens");
        Front(c, "RustClient");
        Check(c.Runs.Running == "RustClient", "the game counts as running once it's in front");
        Check(c.OnScreen.Id == "builtin.night" && c.FilterShowing, "the game gets its own filter");
        Check(c.Cross.OnScreen, "the game gets its own crosshair even with yours off");
        Check(c.Applied == "builtin.night" && c.Cross.Shown == SightCatalog.All[5].Sight.Pack(), "and both really reach the screen");
        Check(scr.Now.W == 1440 && scr.Now.H == 1080 && c.Settings.ScreenChanged == "1", "the resolution switches and that's written down");
        Check(c.Boost.PowerIsUp, "the game turns on full power by itself");
        Check(Math.Abs(music.Volume - 0.1) < 1e-6 && game.Volume == 1, "other apps go quiet, the game doesn't");

        Front(c, "Discord");
        Check(c.OnScreen.Id == "builtin.summer" && !c.Cross.OnScreen, "alt-tab: the desktop has your normal filter and no crosshair");
        Check(c.Applied == "builtin.summer" && c.Cross.Shown == "", "alt-tab: both really leave the screen");
        Check(scr.Now.W == 1440, "alt-tab: the resolution stays");
        int changes = scr.Changes;
        Front(c, "RustClient");
        Check(c.Applied == "builtin.night" && c.Cross.Shown != "" && c.OnScreen.Id == "builtin.night" && scr.Changes == changes, "back in the game: its filter again, without switching the resolution twice");

        c.Select(c.Find("builtin.winter"), fromHotkey: true);
        Check(c.OnScreen.Id == "builtin.winter", "a filter hotkey wins over the game's setup");
        Front(c, "Discord"); Front(c, "RustClient");
        Check(c.OnScreen.Id == "builtin.winter", "and keeps winning until the game closes");
        c.Cross.SetOn(false);
        Check(!c.Cross.OnScreen, "so does the crosshair key");

        Close(c);
        Check(c.Runs.Running == "" && scr.Now.W == 2560 && c.Settings.ScreenChanged == "", "closing the game puts the resolution back");
        Check(Math.Abs(music.Volume - 0.5) < 1e-6 && !c.QuietNow, "and the volumes");
        Check(!c.Boost.PowerIsUp || !c.Settings.BoostPower, "and lets go of full power");
        Front(c, "RustClient");
        Check(c.OnScreen.Id == "builtin.night", "next time the game's own filter is back");

        g.Filter = "off"; c.SetupEdited(g);
        Check(!c.FilterShowing && c.Settings.FiltersOn, "a game can have no filter");
        g.Filter = ""; g.Width = g.Height = 0; g.Quiet = false; c.SetupEdited(g);
        Check(c.FilterShowing && scr.Now.W == 2560 && !c.QuietNow, "editing the setup while playing works straight away");

        c.AddGame("cs2"); var g2 = c.Runs.SetupFor("cs2"); g2.Width = 1280; g2.Height = 960;
        Front(c, "cs2");
        Check(c.Runs.Running == "cs2" && scr.Now.W == 1280, "switching to another game uses that one's setup");
        Front(c, "RustClient");
        Check(scr.Now.W == 2560, "a game without a resolution gets the normal one");
        g2.Width = 1234; g2.Height = 777; Front(c, "cs2");
        Check(scr.Now.W == 2560 && c.Settings.ScreenChanged == "", "a size the monitor doesn't have changes nothing");
        c.RemoveGame("cs2");
        Check(!c.Settings.Setups.Any(x => x.Program == "cs2"), "removing a game removes its setup");

        var d = New(s => { s.UserProfiles.Add(new Profile { Id = "mine", Name = "Mine" }); }); d.Runs.SetupFor("RustClient").Filter = "mine";
        d.Delete(d.Find("mine"));
        Check(d.Runs.SetupFor("RustClient").Filter == "", "deleting a filter clears it from setups");

        // master switch off: the game's filter still shows, and the hotkey can hide it
        var e = New(s => s.FiltersOn = false); e.Runs.SetupFor("RustClient").Filter = "builtin.night";
        Front(e, "RustClient"); Check(e.FilterShowing && e.OnScreen.Id == "builtin.night", "a game's filter shows with your own filters off");
        e.SetFiltersOn(false, true); Check(!e.FilterShowing, "and the filter key hides it");

        var f = New(); f.Settings.OnlyInGame = true; Front(f, "chrome");
        Check(!f.FilterShowing && f.Waiting, "only-in-game still waits on the desktop");
        Front(f, "RustClient"); Check(f.FilterShowing, "and shows in the game");

        var n = New(s => { s.AutoNight = true; }); n.Runs.SetupFor("RustClient").Filter = "builtin.desert"; Front(n, "RustClient");
        for (int i = 0; i < 6; i++) n.Night.Feed(0.02, 50, i * 2000);
        Check(n.OnScreen.Id == "builtin.night", "auto night mode works on top of a game's own filter");
    }

    static void ScreenRecovery()
    {
        var s = new AppSettings(); s.Sanitize(); var p = new PretendScreens(); var saved = new List<string>();
        var w = new ScreenSwitcher(s, p, () => saved.Add(s.ScreenChanged + "@" + p.Now.W));
        w.SetYours(new ScreenMode(1280, 960, 0), null);
        Check(saved[0] == "1@2560", "the note to put the screen back is saved before it changes");
        // the app is cut off here; a new run starts with the same settings
        var w2 = new ScreenSwitcher(s, p, () => { });
        w2.Restore();
        Check(p.Now.W == 2560 && s.ScreenChanged == "", "the next start puts the screen back");
        int n = p.Changes; w2.Restore(); Check(p.Changes == n, "nothing to restore: the screen isn't touched");
        Check(new ScreenMode(1440, 1080, 0).Shape == "4:3" && new ScreenMode(1920, 1080, 0).Shape == "16:9" && new ScreenMode(1280, 1024, 0).Shape == "5:4" && new ScreenMode(3440, 1440, 0).Shape == "21:9" && new ScreenMode(1680, 1050, 0).Shape == "16:10", "screen shapes are named");
    }

    static void Launching()
    {
        Check(GameLauncher.CommandFor(new GameSetup { Program = "RustClient", Path = @"C:\x\RustClient.exe" }) == "steam://rungameid/252490", "Rust always starts through Steam, never its exe");
        string dir = Path.Combine(Path.GetTempPath(), "fv-steam-" + Guid.NewGuid().ToString("N")), exe = "";
        try
        {
            // Windows paths use \, so give the finder one that also works as a file path here
            Directory.CreateDirectory(Path.Combine(dir, "steamapps", "common", "Some Game"));
            File.WriteAllText(Path.Combine(dir, "steamapps", "appmanifest_4321.acf"), "\"AppState\"\n{\n\t\"appid\"\t\t\"4321\"\n\t\"installdir\"\t\t\"Some Game\"\n}");
            File.WriteAllText(Path.Combine(dir, "steamapps", "appmanifest_99.acf"), "\"AppState\"\n{\n\t\"installdir\"\t\t\"Other\"\n}");
            exe = Path.Combine(dir, "steamapps", "common", "Some Game", "game.exe"); File.WriteAllText(exe, "");
            Check(GameLauncher.CommandFor(new GameSetup { Program = "game", Path = exe }) == "steam://rungameid/4321", "a Steam game's number is found from its folder");
            string loose = Path.Combine(dir, "loose.exe"); File.WriteAllText(loose, "");
            Check(GameLauncher.CommandFor(new GameSetup { Program = "loose", Path = loose }) == loose, "other games start directly");
            Check(GameLauncher.CommandFor(new GameSetup { Program = "gone", Path = Path.Combine(dir, "gone.exe") }) == null, "a missing game can't be started");
        }
        finally { Directory.Delete(dir, true); }
        var c = New(); c.Runs.SetupFor("RustClient").Width = 1280; c.Runs.SetupFor("RustClient").Height = 960;
        Check(c.Runs.Play("RustClient") && ((PretendScreens)c.Screens.Sys).Now.W == 1280, "Play sets the resolution before the game opens");
        Front(c, "RustClient"); Check(c.Runs.Running == "RustClient" && !c.Runs.Play("RustClient"), "it won't start a second game");
        Close(c); Check(((PretendScreens)c.Screens.Sys).Now.W == 2560, "and it goes back after");
    }

    static void Sound()
    {
        var s = new AppSettings(); s.Sanitize(); var p = new PretendSound(); int saves = 0; var m = new Mixer(s, p, () => saves++);
        var rust = p.Add("RustClient", 0.9); var dis = p.Add("Discord", 0.8); var spo = p.Add("Spotify", 0.6); s.Sound.Keep.Add("discord");
        m.SetQuiet(true, "RustClient");
        Check(rust.Volume == 0.9 && dis.Volume == 0.8 && Math.Abs(spo.Volume - 0.12) < 1e-6 && saves > 0, "quiet spares the game and the apps you keep");
        m.LowerNew(); Check(Math.Abs(spo.Volume - 0.12) < 1e-6, "an app is only turned down once");
        var yt = p.Add("chrome", 1); m.LowerNew(); Check(Math.Abs(yt.Volume - 0.2) < 1e-6, "an app that starts later is turned down too");
        s.Sound.QuietLevel = 50; m.Relevel(); Check(Math.Abs(spo.Volume - 0.3) < 1e-6 && Math.Abs(yt.Volume - 0.5) < 1e-6, "changing the level works from the original volumes");
        m.SetVolume(yt, 0.4);
        p.List.Remove(spo); // Spotify closes while quiet
        m.SetQuiet(false, "");
        Check(yt.Volume == 0.4 && m.Owes, "your own change stays, and a closed app's volume isn't forgotten");
        spo.Volume = 0.3; p.List.Add(spo); m.PutBack();
        Check(Math.Abs(spo.Volume - 0.6) < 1e-6 && !m.Owes, "a closed app gets its volume back when it opens again");
        m.SetQuiet(true, ""); // cut off while quiet
        var m2 = new Mixer(s, p, () => { }); Check(m2.Owes, "after a crash it knows"); m2.PutBack(); Check(Math.Abs(spo.Volume - 0.6) < 1e-6 && rust.Volume == 0.9, "and puts volumes back");
        // automatic quiet doesn't undo your own
        var c = New(); c.SetQuiet(true); c.Runs.SetupFor("RustClient").Quiet = true; Front(c, "RustClient"); Close(c);
        Check(c.QuietNow, "quiet you turned on yourself stays on after the game");
    }

    static void Stats()
    {
        var v = new StatValues { Fps = 143.6, Ping = 33.7, Cpu = 0.424, GpuTemp = 90, Session = new TimeSpan(1, 5, 0) };
        Check(v.Text(StatKind.Fps) == "144" && v.Text(StatKind.Ping) == "34 ms" && v.Text(StatKind.Cpu) == "42%" && v.Text(StatKind.Gpu) == "–" && v.Text(StatKind.Session) == "1:05", "stats read well, unknown ones show a dash");
        Check(v.Level(StatKind.GpuTemp) == 2 && v.Level(StatKind.Fps) == 0 && new StatValues { Fps = 30 }.Level(StatKind.Fps) == 2 && new StatValues { Gpu = 1 }.Level(StatKind.Gpu) == 0, "only bad numbers get a warning color");
        var s = new StatsSettings();
        using (var list = StatsOverlay.Render(s, v)) { s.Style = 1; using (var line = StatsOverlay.Render(s, v)) Check(list.Height > list.Width / 2 && line.Width > line.Height * 6, "list and line shapes"); }
        s.Show.Clear(); using (var none = StatsOverlay.Render(s, v)) Check(none.Width > 0, "nothing to show doesn't break it");
        s.Show = new List<string> { "Fps", "nonsense", "Fps" }; s.Corner = 9; s.Size = 5000; s.Sanitize();
        Check(s.Show.Count == 1 && s.Corner == 3 && s.Size == 200, "bad stats settings are cleaned");
        var c = New(); c.SetStats(true); Check(c.Settings.Stats.On && c.Settings.Stats.Used, "switching stats on frees its key for use");
        Check(c.Settings.UsesKey(new Hotkey(Keys.M, Native.MOD_CONTROL | Native.MOD_ALT)), "the new keys count as taken");
        c.SetGlobalKey("quiet", new Hotkey(Keys.S, Native.MOD_CONTROL | Native.MOD_ALT));
        Check(c.Settings.Stats.ToggleKey.IsEmpty && !c.Settings.Sound.QuietKey.IsEmpty, "one key still does one thing");
    }

    static byte[] Info(string name, int players, int max, string tags, int gamePort)
    {
        var m = new MemoryStream(); void B(params byte[] b) => m.Write(b, 0, b.Length); void S(string t) { B(Encoding.UTF8.GetBytes(t)); B(0); }
        B(0xFF, 0xFF, 0xFF, 0xFF, 0x49, 17); S(name); S("Procedural Map"); S("rust"); S("Rust"); B(0, 0); B((byte)players, (byte)max, 0, (byte)'d', (byte)'l', 0, 1); S("2632");
        B(0x80 | 0x10 | 0x20 | 0x01); B(BitConverter.GetBytes((ushort)gamePort)); B(new byte[8]); S(tags); B(new byte[8]);
        return m.ToArray();
    }

    static void Servers()
    {
        // tag layout as real servers send it
        var r = RustQuery.Parse(Info("Big  Server\u0001 | Weekly", 255, 255, "mp500,cp412,ptrak,qp37,$r?,v2632,born1787160326,gmrust,cs162434,ts8", 28015));
        Check(r != null && r.Players == 412 && r.Max == 500 && r.Queue == 37 && r.GamePort == 28015, "player counts over 255 come from the tags");
        Check(r.Wiped == new DateTime(2026, 8, 19, 17, 25, 26, DateTimeKind.Utc) && r.Name == "Big Server | Weekly", "wipe time and a clean name");
        Check(RustQuery.Parse(Info("Plain", 12, 50, "", 1)).Players == 12, "without tags the basic numbers are used");
        var whole = Info("Cut", 1, 2, "mp10", 1); bool safe = true;
        for (int i = 0; i < whole.Length; i++) try { RustQuery.Parse(whole.Take(i).ToArray()); } catch { safe = false; }
        var rnd = new Random(3); for (int i = 0; i < 2000; i++) { var b = (byte[])whole.Clone(); for (int k = 0; k < 4; k++) b[5 + rnd.Next(b.Length - 5)] = (byte)rnd.Next(256); try { RustQuery.Parse(b); } catch { safe = false; } }
        Check(safe && RustQuery.Parse(null) == null, "cut-off or garbled answers never crash it");

        foreach (var (t, ok, host, port) in new[] { ("1.2.3.4:28016", true, "1.2.3.4", 28016), ("client.connect play.site.gg:28015", true, "play.site.gg", 28015), ("steam://connect/1.2.3.4:28015", true, "1.2.3.4", 28015), ("eu.example.com", true, "eu.example.com", 28015), ("hello", false, "", 0), ("1.2.3.4:99999", false, "", 0), ("a.b:1 & calc", false, "", 0), ("", false, "", 0) })
            Check(RustQuery.TryAddress(t, out string h, out int pt) == ok && (!ok || (h == host && pt == port)), "address: " + t);
        Check(RustQuery.JoinLink(new RustServer { Address = "1.2.3.4:28015" }) == "steam://connect/1.2.3.4:28015", "join link");

        // a real conversation over the network, with the "say this number back" step
        using (var u = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)))
        {
            int p = ((IPEndPoint)u.Client.LocalEndPoint).Port; bool asked = false;
            var th = new Thread(() =>
            {
                try
                {
                    IPEndPoint from = null; u.Client.ReceiveTimeout = 4000;
                    var a = u.Receive(ref from); u.Send(new byte[] { 0xFF, 0xFF, 0xFF, 0xFF, 0x41, 9, 8, 7, 6 }, 9, from);
                    var b = u.Receive(ref from); asked = b.Length == a.Length + 4 && b[b.Length - 4] == 9;
                    var i = Info("Loop", 3, 100, "mp100,cp3,qp0", 28015); u.Send(i, i.Length, from);
                }
                catch { }
            });
            th.Start(); var s = RustQuery.Ask("127.0.0.1:" + p, 3000); th.Join();
            Check(s != null && asked && s.Name == "Loop" && s.Players == 3 && s.Ms >= 0, "asks a server and gets an answer");
        }
        Check(RustQuery.Ask("127.0.0.1:9", 300) == null, "a server that isn't there is just no answer");

        var found = RustQuery.ParseSearch("{\"data\":[{\"type\":\"server\",\"id\":\"1\",\"attributes\":{\"name\":\"Harbor\",\"ip\":\"5.6.7.8\",\"port\":28015,\"portQuery\":28017,\"players\":88,\"maxPlayers\":150,\"details\":{\"map\":\"Procedural Map\",\"rust_last_wipe\":\"2026-12-17T19:00:00.000Z\"}}},{\"attributes\":{\"name\":\"No port\",\"ip\":null}},{\"attributes\":{\"name\":\"Bare\",\"ip\":\"9.9.9.9\",\"port\":28020,\"details\":null}}]}");
        Check(found.Count == 2 && found[0].Server.Query == "5.6.7.8:28017" && found[0].Status.Wiped == new DateTime(2026, 12, 17, 19, 0, 0, DateTimeKind.Utc) && found[1].Server.Query == "9.9.9.9:28020", "search results are read, odd ones skipped");
        Check(RustQuery.ParseSearch("[]").Count == 0 && RustQuery.ParseSearch("{\"errors\":[]}").Count == 0, "an unexpected answer is no results");
        Check(RustQuery.QueryPorts("{\"response\":{\"success\":true,\"servers\":[{\"addr\":\"1.2.3.4:28016\",\"gameport\":28015},{\"addr\":\"1.2.3.4:29016\",\"gameport\":29015}]}}", 29015).SequenceEqual(new[] { 29016 }), "Steam's list gives the right port when several servers share an address");
    }

    static void Wipes()
    {
        DateTime U(int y, int mo, int d, int h) => new DateTime(y, mo, d, h, 0, 0, DateTimeKind.Utc);
        Check(ForcedWipe.Next(U(2026, 12, 22, 12)) == U(2027, 1, 7, 19), "next wipe from today is Jan 7, 19:00 UTC");
        Check(ForcedWipe.ForMonth(2026, 7) == U(2026, 7, 2, 18), "summer wipes are an hour earlier in UTC");
        Check(ForcedWipe.ForMonth(2026, 10) == U(2026, 10, 1, 18) && ForcedWipe.ForMonth(2026, 11) == U(2026, 11, 5, 19) && ForcedWipe.ForMonth(2027, 4) == U(2027, 4, 1, 18), "around the UK clock changes");
        Check(ForcedWipe.Next(U(2027, 1, 7, 19)) == U(2027, 2, 4, 19), "at wipe time it moves on to the next month");
        for (int m = 1; m <= 24; m++) { var w = ForcedWipe.ForMonth(2026 + (m - 1) / 12, (m - 1) % 12 + 1); if (w.DayOfWeek != DayOfWeek.Thursday || w.Day > 7) Check(false, "first Thursday " + m); }
        Check(ForcedWipe.Until(new TimeSpan(16, 7, 0, 0)) == "16 days" && ForcedWipe.Until(new TimeSpan(5, 12, 0)) == "5 h 12 min" && ForcedWipe.Until(TimeSpan.FromMinutes(3.2)) == "4 min", "countdown text");
    }

    static void Sharing()
    {
        var a = New(s => s.UserProfiles.Add(new Profile { Id = "p1", Name = "Rust day", Values = FilterValues.Make(0.02, 1.12, 1.45, 0, 1.05) }));
        var cross = a.Cross.AddMade(SightCatalog.All[40].Sight, "Main dot");
        var g = a.Runs.SetupFor("RustClient"); g.Filter = "p1"; g.Crosshair = cross.Id; g.Width = 1440; g.Height = 1080; g.Quiet = true; g.Path = @"C:\Users\someone\secret\RustClient.exe";
        var pack = Pack.ForGame(a, g); pack.Look = new LookSettings { Accent = "rust", Backdrop = new BackdropSettings { Kind = "media", File = @"C:\Users\someone\pic.png" } }; pack.Stats = new StatsSettings { Corner = 2, PingTo = "1.2.3.4:28015" };
        string code = pack.Code();
        Check(code.StartsWith(Pack.Prefix) && code.Length < 1900, "a whole setup fits in one Discord message (" + code.Length + ")");
        var back = Pack.Read("here you go ```" + code + "``` enjoy");
        Check(back == null || back.Filters.Count == 1, "a code inside other text");
        Check(Pack.Read(code.Replace(Pack.Prefix, "FJORD1:")) != null, "codes shared before the new name still work");
        back = Pack.Read("```\n" + code + "\n```");
        Check(back != null && back.Filters.Count == 1 && back.Crosshairs.Count == 1 && back.Game.Width == 1440, "the code reads back");
        Check(back.Game.Path == "" && !Pack.ForGame(a, g).Json().Contains("secret"), "your folders are never in a code");
        Check(back.Look.Backdrop.File == "" && back.Stats.PingTo == "", "nor your picture or server");
        var b = New(); back.Use(b);
        var bg = b.Runs.SetupFor("RustClient");
        Check(b.Find(bg.Filter)?.Name == "Rust day" && b.Find(bg.Filter).Values.Saturation == 1.45 && b.Cross.Find(bg.Crosshair)?.Data == cross.Data && bg.Width == 1440, "on another PC the setup points at the new filter and crosshair");
        Check(b.Settings.Look.Accent == "rust" && b.Settings.Stats.Corner == 2, "theme and overlay come along");
        int n = b.Settings.Crosshair.Library.Count; Pack.Read(code).Use(b); Check(b.Settings.Crosshair.Library.Count == n, "using it twice doesn't double the crosshair");
        Check(Pack.Read("FJORD1:!!!") == null && Pack.Read("FJORD1:AAAA") == null && Pack.Read("") == null && Pack.Read(null) == null && Pack.Read("{\"Crosshairs\":5}") == null && Pack.Read("VIVID1:abc") == null, "broken codes are refused");
        var file = Pack.Read(pack.Json()); Check(file != null && file.Contents().Contains("Rust day"), "files read too");
        // hostile values
        var bad = Pack.Read("{\"Crosshairs\":[],\"Filters\":[{\"Name\":\"x\\u0000\\n" + new string('y', 300) + "\",\"Values\":{\"Brightness\":1e300}}],\"Game\":{\"Program\":\"C:\\\\a\\\\b.exe\",\"Path\":\"C:\\\\evil.exe\",\"Width\":-5,\"Filter\":\"#99\"},\"Look\":{\"Size\":9999,\"Accent\":\"zz\"}}");
        Check(bad != null && bad.Filters[0].Name.Length <= 40 && bad.Filters[0].Values.Brightness <= 10 && bad.Game.Path == "" && bad.Game.Program == "b" && bad.Game.Width == 0 && bad.Look.Size <= 130 && bad.Look.Accent == "white", "strange values are cleaned and a program path never comes in");
        var c = New(); bad.Use(c); Check(c.Runs.SetupFor("b").Filter == "", "a filter that isn't in the pack is left out");
        using (var m = new MemoryStream()) { using (var z = new System.IO.Compression.DeflateStream(m, System.IO.Compression.CompressionLevel.Optimal, true)) z.Write(new byte[30 << 20], 0, 30 << 20); Check(Pack.Read("FJORD1:" + Convert.ToBase64String(m.ToArray())) == null, "a code that unpacks to something huge is refused"); }
    }

    static void LooksTests()
    {
        double Lum(Color c) { double F(double v) => (v /= 255) <= 0.03928 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4); return 0.2126 * F(c.R) + 0.7152 * F(c.G) + 0.0722 * F(c.B); }
        double Contrast(Color a, Color b) { double x = Lum(a), y = Lum(b); return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05); }
        var accents = Looks.Accents.Select(a => new LookSettings { Accent = a.Id }).ToList();
        foreach (int rgb in new[] { 0x000000, 0x0000FF, 0x400000, 0xFFFFFF, 0x112233 }) accents.Add(new LookSettings { Accent = "custom", CustomAccent = rgb });
        foreach (var l in accents)
            foreach (var b in Looks.Backs)
            {
                l.Back = b.Id; Theme.Apply(l);
                string n = l.Accent + "/" + b.Id + (l.Accent == "custom" ? l.CustomAccent.ToString("X6") : "");
                if (Contrast(Theme.OnAccent, Theme.Accent) < 4.5) Check(false, "button text readable: " + n);
                if (Contrast(Theme.Accent, Theme.Bg) < 3) Check(false, "accent visible: " + n);
                if (Contrast(Theme.TextMuted, Theme.Solid) < 4.5) Check(false, "small text readable: " + n);
            }
        Theme.Apply(new LookSettings { Accent = "mint", Back = "navy" }); var acc = Theme.Accent;
        Check(acc == Theme.Hex("#65E4C4") && Theme.Bg == Theme.Hex("#070F17") && Theme.SliderEnd == Theme.Hex("#5CC8FF"), "mint on navy is exactly as before");
        var x = new LookSettings { Hidden = new List<string> { "Home", "Rust", "Settings", "zz" }, StartPage = "Rust", Corners = 7 }; x.Sanitize();
        Check(x.Hidden.SequenceEqual(new[] { "Rust" }) && x.StartPage == "Home" && x.Corners == 2, "Home and Settings can't be hidden, nor a hidden page be the first");
    }

    static void Saving()
    {
        // what Storage writes comes back the same, and a 2.2 file without any of this loads with defaults
        var js = new System.Web.Script.Serialization.JavaScriptSerializer();
        var c = New(); var g = c.Runs.SetupFor("RustClient"); g.Width = 1440; g.Height = 1080; g.Power = GameChoice.Off; c.Settings.Look.Accent = "pink"; c.Settings.Rust.Servers.Add(new RustServer { Name = "A", Address = "1.2.3.4:28015", Query = "1.2.3.4:28017", Now = new RustStatus() }); c.Settings.Sound.Saved["k"] = 0.5;
        string j = js.Serialize(c.Settings); var s = js.Deserialize<AppSettings>(j); s.Sanitize();
        Check(s.Setups[0].Width == 1440 && s.Setups[0].Power == GameChoice.Off && s.Look.Accent == "pink" && s.Rust.Servers[0].Query == "1.2.3.4:28017" && s.Sound.Saved["k"] == 0.5 && !j.Contains("\"Now\""), "new settings survive a save");
        var old = js.Deserialize<AppSettings>("{\"Version\":2,\"FiltersOn\":true,\"SelectedProfileId\":\"builtin.night\",\"Games\":[\"RustClient\"],\"Setups\":null,\"Look\":null}"); old.Sanitize();
        Check(old.Look.Accent == "white" && old.Setups.Count == 0 && !old.Stats.On && old.SelectedProfileId == "builtin.night", "settings from before 3.0 load with everything new switched off");
    }
}
