using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Vivid;

/// <summary>What the big check for 7.3 put right, so it stays right.</summary>
static class Batware73
{
    static Action<bool, string> Check;
    public static void Run(Action<bool, string> check)
    {
        Check = check; Sessions(); Keys_(); Safe(); Lists(); Finding(); CutOff(); Leftovers(); Fair(); Overview(); Small();
        foreach (var (q, page) in new[] { ("tray", PageId.Settings), ("fps permission", PageId.Stats), ("startup", PageId.Boost), ("not working", PageId.Settings), ("fps not working", PageId.Stats), ("why is my bass broken", PageId.Sound), ("clips doesn't work", PageId.Clips) }) { var h = Finder.Search(Finder.Fixed(), q).FirstOrDefault(); Check(h != null && h.Page == page, "searching \"" + q + "\" finds " + page + (h == null ? ": nothing" : ": " + h.Page + "/" + h.Row)); }
        var hits = Finder.Search(Finder.Fixed(), "crosshair not working"); Check(hits[0].Page == PageId.Crosshair && hits.Any(h => h.Row == "Check that everything works") && hits.Any(h => h.Name == "What's on and what's off") && hits.Count <= 9, "and where to look when something doesn't work: " + string.Join(", ", hits.Select(h => h.Name)));
    }
    static AppController New(Action<AppSettings> set = null)
    {
        var s = new AppSettings(); s.Sanitize(); s.SelectedProfileId = "builtin.summer"; s.ShowOsd = false; set?.Invoke(s); var c = new AppController(s); c.Engine.Init(s, () => { }); c.Runs.StillOpen = (a, b) => true; return c;
    }
    static void Front(AppController c, string n) { typeof(GameWatch).GetProperty("Front").GetSetMethod(true).Invoke(c.Games, new object[] { n }); typeof(AppController).GetMethod("OnFrontChanged", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(c, null); }
    static void Close(AppController c) { c.Runs.StillOpen = (a, b) => false; c.Runs.Check(); c.Runs.StillOpen = (a, b) => true; Front(c, "explorer"); }
    static string Temp(string name) { string d = Path.Combine(Path.GetTempPath(), "batware-73-" + name); if (Directory.Exists(d)) Directory.Delete(d, true); Directory.CreateDirectory(d); return d; }

    /// <summary>A key pressed in a game with its own setup is about that game, until it closes.</summary>
    static void Sessions()
    {
        var c = New(s => { s.Crosshair.On = false; s.Stats.On = false; }); var S = c.Settings; var g = c.Runs.SetupFor("RustClient"); g.Filter = "builtin.night"; g.Crosshair = SightCatalog.All[5].Id; g.Stats = GameChoice.On; Front(c, "RustClient");
        Check(c.OnScreen.Id == "builtin.night" && c.FilterShowing && c.Runs.OwnFilter && c.Runs.OwnCrosshair && c.Runs.OwnStats, "the game brings its own");
        c.SetFiltersOn(false, true); Check(!c.FilterShowing && c.Applied == "", "the key switches the game's filter off"); Check(S.FiltersOn && S.SelectedProfileId == "builtin.summer", "and yours isn't touched"); c.SetFiltersOn(true, true); Check(c.FilterShowing && c.OnScreen.Id == "builtin.night", "pressed again it's the game's own one, not yours");
        c.Select(c.Find("builtin.winter"), fromHotkey: true); Check(c.OnScreen.Id == "builtin.winter" && S.SelectedProfileId == "builtin.summer", "another filter by key is for this game"); c.SetFiltersOn(false, true); c.SetFiltersOn(true, true); Check(c.OnScreen.Id == "builtin.winter", "off and on keeps that pick");
        double was = c.ShownValues.Get(FilterParam.Brightness); c.Tune(FilterParam.Brightness, was + .1); Check(Math.Abs(c.ShownValues.Get(FilterParam.Brightness) - was - .1) < 1e-6 && S.Custom.IsNeutral, "brighter by key: on screen, not in your Custom filter");
        Front(c, "Discord"); Check(c.OnScreen.Id == "builtin.summer" && c.Applied == "builtin.summer" && c.ShownValues.SameAs(c.Find("builtin.summer").Values), "alt-tab: your own filter as you left it"); Front(c, "RustClient"); Check(c.OnScreen.Id == "builtin.winter" && Math.Abs(c.ShownValues.Get(FilterParam.Brightness) - was - .1) < 1e-6, "back in the game: as you had it");
        c.Cross.SetOn(false); Check(!c.Cross.OnScreen && !S.Crosshair.On, "the crosshair key too"); c.Cross.SetOn(true); Check(c.Cross.OnScreen && c.Cross.Shown == SightCatalog.All[5].Sight.Pack() && !S.Crosshair.On, "back on is the game's crosshair, and yours stays off");
        g.Crosshair = "off"; c.SetupEdited(g); Check(!c.Cross.OnScreen, "this game has none"); c.Cross.SetOn(true); Check(c.Cross.OnScreen && c.Runs.Crosshair == SightCatalog.All[0].Id && !S.Crosshair.On && !S.Crosshair.Picked, "the key still gets you one, for this game"); g.Crosshair = SightCatalog.All[5].Id; c.SetupEdited(g); c.Select(c.Find("builtin.winter"), fromHotkey: true);
        c.SetStats(false); Check(c.Runs.Stats == GameChoice.Off && !S.Stats.On, "the stats key"); c.SetStats(true); Check(c.Runs.Stats == GameChoice.On && !S.Stats.On, "and back, without switching yours on");
        Close(c); Check(c.OnScreen.Id == "builtin.summer" && c.FilterShowing && !c.Cross.OnScreen && c.Runs.Tuned == null && c.Runs.FilterPick == "", "closed: everything is yours again"); Front(c, "RustClient"); Check(c.OnScreen.Id == "builtin.night" && c.Cross.OnScreen && c.Runs.Stats == GameChoice.On, "and the next time starts fresh"); Close(c);
        // a game without its own: keys change yours, and that stays
        Front(c, "RustClient"); g.Filter = ""; c.SetupEdited(g); c.Select(c.Find("builtin.winter"), fromHotkey: true); Check(S.SelectedProfileId == "builtin.winter", "without its own filter a key picks yours"); Close(c); Check(c.OnScreen.Id == "builtin.winter", "and that one stays");
        // filters switched off, then a filter's key
        c.SetFiltersOn(false); c.Select(c.Find("builtin.summer"), fromHotkey: true); Check(S.FiltersOn && c.FilterShowing && c.OnScreen.Id == "builtin.summer", "a filter's key also switches filters on"); c.Dispose();
    }

    static void Keys_()
    {
        var f8 = HotkeyManager.WithHeld(new Hotkey(Keys.F8)).ToList(); Check(f8.Count == 7 && f8.All(k => k.Key == (int)Keys.F8) && f8.Select(k => k.Mods).Distinct().Count() == 7 && f8.All(k => k.Mods != 0), "a key also counts while Shift, Ctrl and Alt are held");
        Check(HotkeyManager.WithHeld(new Hotkey(Keys.F4)).All(k => (k.Mods & Native.MOD_ALT) == 0), "Alt+F4 stays Windows' own"); Check(HotkeyManager.WithHeld(new Hotkey(Keys.Tab)).All(k => (k.Mods & (Native.MOD_ALT | Native.MOD_CONTROL)) == 0), "so does Alt+Tab");
        var ctrl = HotkeyManager.WithHeld(new Hotkey(Keys.F8, Native.MOD_CONTROL)).ToList(); Check(ctrl.Count == 3 && ctrl.All(k => (k.Mods & Native.MOD_CONTROL) != 0), "a combination keeps its own part"); Check(!HotkeyManager.WithHeld(new Hotkey(Keys.F8, Native.MOD_WIN)).Any() && !HotkeyManager.WithHeld(new Hotkey()).Any() && !HotkeyManager.WithHeld(null).Any(), "nothing for the Windows key or no key");
        foreach (var k in new[] { new Hotkey(Keys.W), new Hotkey(Keys.D1), new Hotkey(Keys.Space), new Hotkey(Keys.Up), new Hotkey(Keys.A, Native.MOD_SHIFT), new Hotkey(Keys.Oemcomma) }) Check(k.TypesWith(), k + " is a key you type or move with");
        foreach (var k in new[] { new Hotkey(Keys.F8), new Hotkey(Keys.Insert), new Hotkey(Keys.W, Native.MOD_CONTROL), new Hotkey(Keys.NumPad5), new Hotkey(Keys.Home), new Hotkey(Keys.MediaPlayPause), new Hotkey() }) Check(!k.TypesWith(), (k.IsEmpty ? "no key" : k.ToString()) + " is fine as a hotkey");
        // the quick menu: "off" remembers what you had
        var c = New(s => s.Quick.On = false); Check(!c.Settings.Quick.Key.IsEmpty, "the quick menu has a key from the start"); c.Settings.Custom = new FilterValues(); c.Select(c.Find("builtin.desert"), fromHotkey: true); c.SetFiltersOn(false); QuickMenu.Fresh(); QuickMenu.StepFilter(c, 1); Check(c.FilterShowing && c.OnScreen.Id == "builtin.desert", "from off, right brings back the filter you had"); QuickMenu.StepFilter(c, -1); QuickMenu.StepFilter(c, -1); QuickMenu.StepFilter(c, -1); Check(!c.FilterShowing, "left to off"); QuickMenu.StepFilter(c, 1); Check(c.OnScreen.Id == "builtin.summer", "and on through the row from there");
        var own = SightCatalog.All[777]; c.Cross.Use(own.Sight, own.Name, own.Id); c.Cross.SetOn(false); QuickMenu.Fresh(); QuickMenu.StepCrosshair(c, 1); Check(c.Cross.OnScreen && c.Settings.Crosshair.From == own.Id, "the crosshair you picked comes back, not the first in the list"); QuickMenu.StepCrosshair(c, 1); string first = c.Settings.Crosshair.From; Check(first != own.Id && c.Cross.OnScreen, "then the others"); QuickMenu.StepCrosshair(c, -1); Check(c.Settings.Crosshair.From == own.Id, "and back to yours, although you never saved it"); QuickMenu.StepCrosshair(c, -1); Check(!c.Cross.OnScreen, "then off"); QuickMenu.Fresh(); c.Dispose();
    }

    /// <summary>A crash or a power cut in the middle of saving must never cost you your settings.</summary>
    static void Safe()
    {
        string d = Temp("save"), f = Path.Combine(d, "settings.json"); var js = new Func<int, AppSettings>(n => { var s = new AppSettings(); s.Sanitize(); s.Upgrade(); s.NightSensitivity = n; return s; });
        var none = Storage.Load(d); Check(!none.Welcomed && Storage.Rescued == "", "the first start is a first start"); Storage.Save(js(11), d); Check(Storage.Load(d).NightSensitivity == 11 && !File.Exists(f + ".tmp"), "saved and read"); Storage.Save(js(22), d); Storage.Save(js(33), d); Check(Storage.Load(d).NightSensitivity == 33 && Storage.Rescued == "" && File.Exists(f + ".bak"), "the save before is kept");
        Backup.Make(Path.Combine(Backup.Folder(d), "Batware 2026-12-20.zip"), d); foreach (var bad in new[] { "", "{\"Version\":5,\"NightSens", new string('\0', 4000) })
        { Storage.Save(js(44), d); Storage.Save(js(55), d); File.WriteAllText(f, bad); var s = Storage.Load(d); Check(s.NightSensitivity == 44 && Storage.Rescued == "the save before", "a damaged file (" + (bad.Length == 0 ? "empty" : bad[0] == '\0' ? "zeros" : "cut off") + "): the save before it"); Check(File.Exists(f + ".broken"), "the damaged one is set aside"); }
        File.WriteAllText(f, "{"); File.WriteAllText(f + ".bak", "{"); Check(Storage.Load(d).NightSensitivity == 33 && Storage.Rescued.StartsWith("your backup from "), "both damaged: the newest backup"); File.Delete(Directory.GetFiles(Backup.Folder(d))[0]); var fresh = Storage.Load(d); Check(!fresh.Welcomed && Storage.Rescued == "", "nothing left to go by: a first start");
        Check(Backup.SettingsIn(f) == null && Backup.SettingsIn(Path.Combine(d, "nope.zip")) == null, "something that isn't a backup is just that");
        // from 7.2: games add themselves from now on, once
        File.WriteAllText(f, "{\"Version\":4,\"AddGames\":false,\"Games\":[\"RustClient\"],\"Look\":{\"Accent\":\"pink\"}}"); var up = Storage.Load(d); Check(up.Version == 5 && up.AddGames && up.Look.Accent == "pink" && up.Games.Single() == "RustClient", "coming from 7.2 new games add themselves"); up.AddGames = false; Storage.Save(up, d); Check(!Storage.Load(d).AddGames, "switched off it stays off"); Directory.Delete(d, true);
    }

    /// <summary>A game you take off the list stays off it.</summary>
    static void Lists()
    {
        var c = New(); var S = c.Settings; S.Games.Clear(); c.AddGame("cs2"); Check(S.Games.Contains("cs2") && S.NotGames.Count == 0, "added"); c.RemoveGame("CS2"); Check(S.Games.Count == 0 && S.NotGames.Count == 1 && GameWatch.Matches(S.NotGames, "cs2"), "removed, and remembered"); c.RemoveGame("cs2"); Check(S.NotGames.Count == 1, "once"); c.AddGame("cs2"); Check(S.Games.Count == 1 && S.NotGames.Count == 0, "added by you it counts again");
        S.NotGames = new List<string> { "cs2", "Notepad.exe", null, "", "notepad" }; S.Sanitize(); Check(S.NotGames.Count == 1 && GameWatch.Matches(S.NotGames, "notepad"), "cleaned: " + string.Join(",", S.NotGames));
        string f = Path.Combine(Path.GetTempPath(), "undo-73.json"); File.Delete(f); S.NotGames.Clear(); var u = new UndoLog(c, f); u.Start(); u.Look(0); c.RemoveGame("cs2"); u.Look(5000); Check(u.Steps.Count > 0 && u.Turn(u.Next) && S.Games.Contains("cs2") && !GameWatch.Matches(S.NotGames, "cs2"), "Ctrl+Z brings the game back"); File.Delete(f); c.Dispose();
    }

    static void Finding()
    {
        var was = Library.Last; var all = Library.Everything;
        try
        {
            Library.Last = new List<FoundGame> { new FoundGame { Name = "Rust", Program = "RustClient", Path = @"C:\Steam\steamapps\common\Rust\RustClient.exe", Folder = @"C:\Steam\steamapps\common\Rust", Launch = "steam://rungameid/252490" }, new FoundGame { Name = "Ark", Program = "ArkAscended", Path = @"D:\Games\Ark\Launcher.exe", Folder = @"D:\Games\Ark" } }; Library.Everything = Library.Last;
            Check(Library.At(@"c:\steam\steamapps\common\rust\rustclient.exe")?.Name == "Rust", "the installed game itself"); var a = Library.At(@"D:\Games\Ark\Binaries\Win64\ArkShooter.exe"); Check(a != null && a.Name == "Ark" && a.Program == "ArkShooter", "another program in its folder is the one that counts"); Check(Library.At(@"D:\Games\ArkTools\x.exe") == null, "a folder that only starts the same isn't it"); Check(Library.At(@"C:\Steam\steamapps\common\Rust\UnityCrashHandler64.exe") == null, "its crash helper isn't the game"); Check(Library.At("") == null && Library.At(null) == null, "nothing in front");
        }
        finally { Library.Last = was; Library.Everything = all; }
        foreach (var p in new[] { @"C:\Program Files\Google\Chrome\Application\chrome.exe", @"C:\Users\a\AppData\Local\Discord\app-1\Discord.exe", @"C:\Windows\System32\mstsc.exe", @"C:\Program Files\obs-studio\bin\64bit\obs64.exe", "" }) Check(Library.IsTool(p), (p.Length == 0 ? "nothing" : Path.GetFileName(p.Replace('\\', '/'))) + " is never a game");
        foreach (var p in new[] { @"D:\Games\Minecraft\javaw.exe", @"C:\Program Files\WindowsApps\Microsoft.Halo_1\HaloInfinite.exe", @"C:\Games\Valorant\VALORANT-Win64-Shipping.exe" }) Check(!Library.IsTool(p), Path.GetFileName(p.Replace('\\', '/')) + " can be one");
        foreach (var p in new[] { @"C:\Users\a\AppData\Local\Programs\lunarclient\Lunar Client.exe", @"C:\XboxGames\Minecraft Launcher\Content\Minecraft.exe", @"C:\Program Files (x86)\Steam\steamapps\common\wallpaper_engine\wallpaper64.exe", @"C:\Users\a\AppData\Local\Roblox\Versions\version-1\RobloxStudioBeta.exe", @"D:\RustEdit\RustEdit.exe", @"C:\Program Files\Wondershare\Wondershare Filmora\Wondershare Filmora.exe" }) Check(Library.IsTool(p), Path.GetFileName(p.Replace('\\', '/')) + " isn't taken for a game");
        Check(!Library.IsTool(@"C:\Program Files\WindowsApps\Microsoft.MinecraftUWP_1\Minecraft.Windows.exe") && GameWatch.Pretty("Minecraft.Windows") == "Minecraft", "Minecraft from the Store is one");
        foreach (var p in new[] { @"C:\Users\a\.lunarclient\jre\7f\zulu21-jre-win_x64\bin\javaw.exe", @"C:\Users\a\curseforge\minecraft\Install\runtime\java-runtime-delta\windows-x64\java-runtime-delta\bin\javaw.exe", @"C:\Users\a\AppData\Local\Packages\Microsoft.4297127D64EC6_8wekyb3d8bbwe\LocalCache\Local\runtime\java-runtime-gamma\windows-x64\java-runtime-gamma\bin\javaw.exe", @"C:\Users\a\AppData\Roaming\ModrinthApp\meta\java_versions\zulu21\bin\javaw.exe" }) Check(Library.IsCraft(p) && !Library.IsTool(p), "Minecraft with Java: " + p.Split('\\')[3]);
        Check(!Library.IsCraft(@"C:\Program Files\Java\jre1.8.0_401\bin\javaw.exe") && !Library.IsCraft(@"C:\Users\a\.lunarclient\x.exe"), "any other Java program isn't, and nothing but Java counts"); Check(GameWatch.Pretty("javaw") == "Minecraft", "and it's called Minecraft, not javaw");
        var craft = new GameSetup { Program = "javaw", Path = @"C:\Users\a\.lunarclient\jre\bin\javaw.exe" }; Check(GameLauncher.CommandFor(craft) == null, "Play never opens Java by itself"); craft.Sanitize(); Check(craft.Path.Length == 0, "so its launcher can take that place"); craft.Path = Path.Combine(Temp("lunar"), "Lunar Client.exe"); File.WriteAllText(craft.Path, "x"); craft.Sanitize(); Check(GameLauncher.CommandFor(craft) == craft.Path, "and Play opens that");
        {
            var stores = new List<FoundGame> { new FoundGame { Name = "Ark", Program = "Starter", Path = @"D:\Ark\Starter.exe", Launch = "steam://rungameid/77", Store = "Steam", Folder = @"D:\Ark" }, new FoundGame { Name = "Rust", Program = "RustClient", Path = @"C:\r\RustClient.exe", Launch = "steam://rungameid/252490", Store = "Steam" } };
            var s = new AppSettings(); s.Games.Clear(); s.Games.AddRange(new[] { "RustClient", "ArkShooter", "javaw", "Overwatch", "nopath" }); s.Setups.Add(new GameSetup { Program = "ArkShooter", Path = @"D:\Ark\Win64\ArkShooter.exe", Launch = "steam://rungameid/77" }); s.Setups.Add(new GameSetup { Program = "javaw", Path = @"C:\l\Lunar Client.exe" }); s.Setups.Add(new GameSetup { Program = "Overwatch", Path = @"C:\o\Overwatch.exe" }); s.Setups.Add(new GameSetup { Program = "nopath" }); s.Setups.Add(new GameSetup { Program = "forgotten", Path = @"C:\f\f.exe" });
            var all2 = Library.WithYours(stores, s); Check(string.Join(",", all2.Select(g => g.Name)) == "Ark,Rust,Minecraft,Overwatch", "the library has your own games too: " + string.Join(",", all2.Select(g => g.Name)));
            Check(all2[0].Program == "ArkShooter" && all2[0].Launch == "steam://rungameid/77" && all2[0].Store == "Steam" && stores[0].Program == "Starter", "a store's game counts with the program it really runs"); Check(all2[2].Path == @"C:\l\Lunar Client.exe" && all2[2].Store == Library.Yours, "Minecraft starts with its launcher"); Check(Library.WithYours(stores, new AppSettings()).Count == 2, "and without any of yours it's just the stores'");
            var shelf = ShelfGame.Make(all2, "", new Dictionary<string, PlayTime>(), new[] { new Session { Game = "ArkShooter", Seconds = 7200, Start = 1000 }, new Session { Game = "javaw", Seconds = 3600, Start = 1000 } }); Check(shelf[0].Minutes == 120 && shelf[2].Minutes == 60, "with the hours noted for them");
            var c = New(null); c.Settings.Games.Clear(); c.Settings.Games.AddRange(new[] { "javaw", "Overwatch" }); c.Settings.Setups.Clear(); c.Settings.Setups.Add(new GameSetup { Program = "javaw", Path = craft.Path }); c.Settings.Setups.Add(new GameSetup { Program = "Overwatch", Path = @"C:\not\there\Overwatch.exe" }); var hits = Finder.Yours(c);
            Check(hits.Any(h => h.Name == "Play Minecraft") && hits.Any(h => h.Name == "Overwatch") && !hits.Any(h => h.Name == "Play Overwatch"), "the search can start it, and doesn't offer what isn't there any more");
        }
        { var c = New(null); c.Settings.Games.Clear(); c.AddGame(@"D:\Games\Deep\Deep.exe"); c.AddGame("other"); Check(c.Settings.Games.SequenceEqual(new[] { "Deep", "other" }) && c.Runs.SetupFor("Deep").Path == @"D:\Games\Deep\Deep.exe" && c.Runs.SetupFor("other").Path.Length == 0, "a game picked from the drive can be started from here right away"); }
    }

    /// <summary>The PC goes down while recording: what's on the drive still becomes a video.</summary>
    static void CutOff()
    {
        byte[] U(int type, int n) => new byte[] { 0, 0, 0, 1, (byte)type }.Concat(Enumerable.Range(0, n).Select(i => (byte)(i % 200 + 3))).ToArray();
        string d = Temp("record"), name = "Rust recording 2026-12-25 23.40.11 part 2.mp4", live = Path.Combine(d, "going", name + ".part"); Directory.CreateDirectory(Path.GetDirectoryName(live)); var key = U(0x67, 12).Concat(U(0x68, 4)).Concat(U(0x65, 300)).ToArray(); var pic = U(0x41, 90); var snd = new byte[60];
        using (var r = new Mp4.Live(live, 1280, 720, new[] { "Game", "Voice" }, null))
        {
            for (int i = 0; i < 60 * 31; i++) { bool k = i % 60 == 0; long t = i * 10000000L / 60; r.Video(k ? key : pic, k ? key.Length : pic.Length, t, k); if (i % 2 == 0) { r.Sound(0, snd, snd.Length, t); r.Sound(1, snd, snd.Length, t); } if (i % 120 == 0) Thread.Sleep(3); }
            for (int i = 0; i < 300 && !File.Exists(live + ".index"); i++) Thread.Sleep(10); Check(File.Exists(live + ".index"), "a note of the index every now and then");
            // as if the PC went down right now
            foreach (var x in new[] { live, live + ".index" }) File.Copy(x, Path.Combine(d, Path.GetFileName(x))); Check(r.Finish() && !File.Exists(live + ".index") && Math.Abs(Mp4.LengthOf(live) - 31) < .1, "the normal end: all of it, and the note is gone");
        }
        string cut = Path.Combine(d, name + ".part"); File.WriteAllText(Path.Combine(d, "holiday.mp4.part"), "not ours"); File.WriteAllText(Path.Combine(d, "Rust 2026-12-24 20.00.00.mp4.part"), "never got far"); long before = new FileInfo(cut).Length;
        Check(ClipKeeper.TidyUp(d, DateTime.UtcNow) == 0 && File.Exists(cut), "one that's just being written is left alone"); Check(ClipKeeper.TidyUp(d, DateTime.UtcNow.AddMinutes(5)) == 1, "one could be saved"); string done = Path.Combine(d, name); double len = File.Exists(done) ? Mp4.LengthOf(done) : 0; Check(len > 8 && len < 31.1, "and it plays up to its last note: " + len.ToString("0.0") + " s");
        var b = File.ReadAllBytes(done); long at = 0; var order = new List<string>(); while (at + 8 <= b.Length) { long n = (uint)(b[at] << 24 | b[at + 1] << 16 | b[at + 2] << 8 | b[at + 3]); order.Add(Encoding.ASCII.GetString(b, (int)at + 4, 4)); if (n == 1) { n = 0; for (int i = 8; i < 16; i++) n = n << 8 | b[at + i]; } if (n < 8) break; at += n; } Check(at == b.Length && string.Join(",", order) == "ftyp,mdat,moov", "every part of the file ends where the next begins: " + string.Join(",", order));
        Check(!File.Exists(cut) && !File.Exists(cut + ".index") && !File.Exists(Path.Combine(d, "Rust 2026-12-24 20.00.00.mp4.part")) && File.Exists(Path.Combine(d, "holiday.mp4.part")), "the leftovers are gone, someone else's file isn't"); Directory.Delete(d, true);
        Check(ClipKeeper.LeftOver("Rust 2026-12-25 23.40.11.mp4.part") && ClipKeeper.LeftOver(name + ".part") && !ClipKeeper.LeftOver("2026-12-25 23.40.11.mp4.part") && !ClipKeeper.LeftOver("Rust 2026-12-25 23.40.11.mp4") && !ClipKeeper.LeftOver("movie.mp4.part"), "only names we make ourselves"); Check(ClipKeeper.TidyUp(Path.Combine(d, "gone"), DateTime.UtcNow) == 0, "no folder, nothing to do");
    }

    static void Leftovers()
    {
        // the app restarts while a routine is still on: the devices go back, but what's open is yours now
        var c = New(); var sys = (PretendRoutine)c.Routines.Sys; var r = new Routine { Name = "Rust night", Game = "RustClient", GameName = "Rust", Tidy = true, Apps = { new RoutineApp { Name = "Discord", Id = "discord", Program = "Discord" } } }; c.Settings.Routines.List.Add(r); c.Settings.Routines.Sanitize(); c.Routines.StartGame = x => true; c.Routines.Run(c.Settings.Routines.List[0]); c.Routines.Step(); Check(c.Settings.Routines.Owed != null && c.Settings.Routines.Owed.Close.Contains("Discord"), "a routine remembers what it opened");
        c.Routines.PutBack(close: false); Check(c.Settings.Routines.Owed == null && sys.Did.Contains("open discord") && !sys.Did.Contains("close Discord"), "after a restart your apps stay open"); c.Routines.Run(c.Settings.Routines.List[0]); c.Routines.Step(); c.Routines.PutBack(); Check(sys.Did.Contains("close Discord"), "after the game they're asked to close"); c.Dispose();
        // Discord shows your FPS even without the stats overlay
        c = New(x => { x.Discord.AppId = "123456789012345678"; x.Discord.On = true; x.Discord.Fps = true; x.Stats.On = false; }); Check(!c.Discord.WantsFps, "not while Discord isn't there"); c.Discord.State = 2; Front(c, "RustClient"); Check(c.Discord.WantsFps, "connected and playing: the count is needed"); c.Settings.Discord.Hide.Add("rustclient"); Check(!c.Discord.WantsFps, "not for a game you hide"); c.Settings.Discord.Hide.Clear(); c.Settings.Discord.Fps = false; Check(!c.Discord.WantsFps, "not when you don't show it"); c.Discord.State = 0; Close(c); c.Dispose();
    }

    /// <summary>Testing a setting in a game that has its own: the test must really switch it, or it compares a thing with itself.</summary>
    static void Fair()
    {
        var c = New(s => { s.Stats.On = false; s.FiltersOn = true; if (!s.Games.Contains("cs2")) s.Games.Add("cs2"); }); var g = c.Runs.SetupFor("RustClient"); g.Filter = "builtin.night"; g.Stats = GameChoice.On; g.Power = GameChoice.On; var p = c.Settings.Prove;
        void Test(string what, bool on) { p.Now = new ProveTest { What = what, Game = "rustclient", Each = 3, Was = false }; if (!on) p.Now.Runs.Add(new ProveRun { On = true, Fps = 100 }); Prove.Find(what).Set(c, on); }
        Test("power", false); Front(c, "RustClient"); Check(c.Runs.Power == GameChoice.Keep && !c.Boost.PowerIsUp, "power off for the test, although the game's setup says on"); Prove.Find("power").Set(c, true); Check(c.Boost.PowerIsUp, "and on"); p.Now = null; c.SetBoostPower(false); Check(c.Runs.Power == GameChoice.On, "without a test the setup counts again"); Close(c);
        Test("filters", false); Front(c, "RustClient"); Check(!c.FilterShowing && c.Applied == "", "the game's filter is off for the test"); c.SetFiltersOn(!c.FilterSwitch, true); Check(c.FilterShowing && c.OnScreen.Id == "builtin.night" && c.Settings.FiltersOn, "switched by you: it's the game's own, and the test can tell"); Close(c);
        g.Filter = "off"; Test("filters", true); Front(c, "RustClient"); Check(c.FilterShowing && c.OnScreen.Id == "builtin.summer", "a game that has none gets yours, or there'd be nothing to test"); p.Now = null; c.SetupEdited(g); Check(!c.FilterShowing, "and none again afterwards"); Close(c);
        Test("stats", false); Front(c, "RustClient"); Check(!c.StatsSwitch, "the overlay too"); p.Now = null; Check(c.StatsSwitch, "back to the setup"); Test("stats", false); Front(c, "cs2"); Check(!Prove.Testing(c, "stats"), "another game isn't part of it"); c.Dispose();
    }

    /// <summary>The list of every switch: what's on, what's off, what's missing.</summary>
    static void Overview()
    {
        var c = New(s => { s.Record = false; s.Quick.On = false; s.Quick.Key = new Hotkey(Keys.F9); s.Clips.Fps = 240; s.Bass.Gain = 15; s.Bass.Freq = 60; }); var l = Switches.All(c); Check(l.Count >= 15 && l.Select(x => x.Id).Distinct().Count() == l.Count && l.Select(x => x.Name).Distinct().Count() == l.Count, "each once");
        foreach (var x in l) { bool on = x.On(); string say = x.Say(); Check(say.Length > 4 && say.EndsWith("."), x.Name + " says something: " + say); if (!x.Can()) continue; x.Set(!on); Check(x.On() != on, x.Name + " switches"); Check(x.Say().EndsWith(".") && x.Say() != say, x.Name + " says something else then: " + x.Say()); x.Set(on); Check(x.On() == on, x.Name + " and back"); }
        var idle = Switches.Idle(c); Check(string.Join(",", idle.Select(x => x.Id)) == "quick,clips,bass,record", "set up but off: " + string.Join(",", idle.Select(x => x.Id))); Check(Switches.Names(idle) == "Quick menu (F9), clips (240 FPS), bass boost (+15 dB) and notes of your sessions.", Switches.Names(idle)); idle[0].Set(true); Check(c.Settings.Quick.On && Switches.Idle(c).Count == 3 && Switches.All(c).First(x => x.Id == "quick").Say() == "F9 opens it over your game.", "switched on it's gone from there");
        c.Dispose(); c = New(); Check(Switches.Idle(c).Count == 0, "nothing on a fresh one: " + Switches.Names(Switches.Idle(c))); c.Settings.Quick.Key = new Hotkey(); Check(Switches.All(c).First(x => x.Id == "quick").Needs().Contains("no key"), "a missing key is told"); c.Settings.AutoNight = true; c.Settings.FiltersOn = false; Check(Switches.All(c).First(x => x.Id == "night").Needs().Length > 0, "night mode needs filters");
        var g = c.Runs.SetupFor("RustClient"); g.Filter = "builtin.night"; Front(c, "RustClient"); Check(c.FilterSwitch && !c.Settings.FiltersOn && Switches.All(c)[0].On(), "in a game with its own filter the switch is about that one"); Close(c); Check(!c.FilterSwitch, "and about yours again after"); c.Dispose();
    }

    static void Small()
    {
        var b = new BassSettings { Freq = 40, Gain = 15 }; b.Sanitize(); Check(b.Freq == BassSettings.Low && BassSettings.Low == 60, "bass below what headsets can play moves up to where you hear it"); b.Freq = 900; b.Sanitize(); Check(b.Freq == BassSettings.High, "and it ends before voices");
        Check(MainForm.ToastTime("Saved") == 2600 && MainForm.ToastTime(new string('x', 90)) > 5000 && MainForm.ToastTime(new string('x', 900)) == 9000, "longer messages stay longer");
        var g = new GameSetup { Program = "cs2", Bass = GameChoice.On }; Check(!g.Empty, "a game's own bass counts as a setup"); g.Bass = (GameChoice)9; g.Sanitize(); Check(g.Bass == GameChoice.Keep && g.Empty, "a strange one is cleaned");
        var t = new HubTile(null) { On = () => false, Flip = () => { }, Open = () => { }, State = () => "", Name = "x" }; t.Layout(new RectangleF(0, 0, 150, 100)); var sw = t.HitTest(new PointF(125, 28)); Check(sw is Toggle && t.HitTest(new PointF(30, 80)) == t, "a tile's switch is its own target, the rest opens the page");
        Check(new[] { AppInfo.Exe }.All(x => x.Length > 0 && !x.EndsWith(".exe")), "its own program name");
    }
}
