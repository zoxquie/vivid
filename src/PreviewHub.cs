using System;
using System.Linq;
using Bitmap_ = System.Drawing.Bitmap;

namespace Vivid
{
    /// <summary>Developer tool: the pages added in 3.0, filled with made-up data for --preview.</summary>
    static class PreviewHub
    {
        public static void Run(AppController ctl, MainForm form, AppSettings s, Action<string, Action> Shot, string picture)
        {
            void Front(string n) { typeof(GameWatch).GetProperty("Front").GetSetMethod(true).Invoke(ctl.Games, new object[] { n }); ctl.Runs.FrontChanged(); }
            s.Games.Add("cs2");
            ctl.Cross.Use(SightCatalog.All[23].Sight, SightCatalog.All[23].Name, SightCatalog.All[23].Id);
            void Fill(HomePage home) { home.Meter.Cpu = 0.23; home.Meter.MemoryTotal = 32UL << 30; home.Meter.MemoryUsed = 14UL << 30; home.Gpu.Load = 0.31; home.Gpu.Temp = 52; var r = new Random(3); double a = .2, b = .3, c = .42; for (int i = 0; i < HomePage.Past; i++) { a += (.23 - a) * .3 + (r.NextDouble() - .5) * .16; b += (.31 - b) * .25 + (r.NextDouble() - .5) * .14; c += (r.NextDouble() - .48) * .012; home.Cpus.Add((float)Math.Max(.02, a)); home.Gpus.Add((float)Math.Max(.02, b)); home.Mems.Add((float)c); } }
            Fill((HomePage)form.PageOf(PageId.Home));
            Shot("home", () => form.ShowPage(PageId.Home));
            var g = ctl.Runs.SetupFor("RustClient"); g.Filter = "builtin.summer"; g.Crosshair = SightCatalog.All[23].Id; g.Width = 1440; g.Height = 1080; g.Power = GameChoice.On; g.Quiet = true;
            s.Setups.Add(new GameSetup { Program = "cs2", Width = 1280, Height = 960, Crosshair = "off" });
            {
                foreach (var id in new[] { "shooter", "dark", "racing", "fantasy", "neon" }) Shot("filter-" + id, () => { ctl.Select(Presets.All.First(p => p.Art == id)); form.ShowPage(PageId.Filters); });
                ctl.Select(Presets.All[0]);
                ShelfGame G(string n, string p, int h, double days, string store = "Steam", string cover = null, string wide = null) => new ShelfGame { Game = new FoundGame { Name = n, Program = p, Store = store, Launch = p.Length > 0 ? "" : "steam://rungameid/1", Path = p }, Key = n, Minutes = h * 60, Last = days < 0 ? default : HomePage.Now.AddDays(-days), Cover = cover, Wide = wide };
                string dir = Environment.GetEnvironmentVariable("BATWARE_COVERS") ?? ""; string C(string n) => System.IO.File.Exists(System.IO.Path.Combine(dir, n)) ? System.IO.Path.Combine(dir, n) : null;
                LibraryPage.Demo(new[] { G("Northern Road", "north", 212, 0, cover: C("c0.jpg"), wide: C("w0.jpg")), G("Ghost Ward", "ghost", 18, 1, cover: C("c1.jpg")), G("Castle Mere", "mere", 64, 3, "GOG", C("c2.jpg")), G("Neon Avenue", "neon", 97, 6, "Epic", C("c3.jpg")), G("Yard Nine", "yard", 340, 12, cover: C("c4.jpg")), G("Tiny Farm", "farm", 6, 30), G("Deep Drill", "drill", 25, 90, "Epic"), G("Paper Planes", "", 0, -1), G("Blockfall", "block", 2, 400, "Ubisoft"), G("Kart Rush", "kart", 11, 40) }.ToList());
                Shot("library", () => { form.ShowPage(PageId.Library); for (int i = 0; i < 2; i++) { using (var b = new System.Drawing.Bitmap(form.ClientSize.Width, form.ClientSize.Height)) using (var g = System.Drawing.Graphics.FromImage(b)) form.CurrentPage.Paint(g); for (int k = 0; k < 200 && !Covers.Idle; k++) System.Threading.Thread.Sleep(20); System.Windows.Forms.Application.DoEvents(); } });
                Shot("controller-none", () => form.ShowPage(PageId.Pad)); var l = new StickTest(); var r = new StickTest(); for (int i = 0; i < 300; i++) { l.Rest(.02f, -.01f); r.Rest(.09f + i % 3 * .02f, .06f); } for (int i = 0; i < 360; i += 2) { l.Reach((float)Math.Cos(i * Math.PI / 180), (float)Math.Sin(i * Math.PI / 180)); if (i < 250) r.Reach((float)Math.Cos(i * Math.PI / 180) * .96f, (float)Math.Sin(i * Math.PI / 180) * .96f); }
                ctl.Pads.Demo(new PadInfo { Name = "Xbox controller" }, new PadState { LX = .52f, LY = .38f, RX = .11f, RY = .07f, RT = .7f, Keys = PadKeys.A | PadKeys.LB | PadKeys.Right }, PadPower.Medium); Shot("controller", () => { ControllerPage.Demo(l, r); ((ControllerPage)form.CurrentPage).Rebuild(); }); ctl.Pads.Demo(null, default, PadPower.Unknown);
                var rn = new Random(4); for (int i = 0; i < 18; i++) s.Aim.Scores.Add(new AimScore { Seconds = 30, Hits = 40 + i, Shots = 52 + i / 2, Pace = 720 - i * 9, Points = 520 + i * 14 + rn.Next(-60, 60) }); Shot("aim", () => form.ShowPage(PageId.Aim));
            }
            Shot("games", () => form.ShowPage(PageId.Games));
            Shot("games-cs2", () => GamesPage.Open("cs2"));
            Shot("stats", () => form.ShowPage(PageId.Stats));
            for (int i = 1; i < 4; i++) { int n = i; Shot("stats-" + StatsSettings.Styles[n].ToLowerInvariant(), () => { s.Stats.Style = n; s.Stats.Corner = n == 3 ? 1 : 0; form.CurrentPage.Relayout(); }); }
            s.Stats = new StatsSettings();
            var snd = (PretendSound)ctl.Sound.Sys; snd.Add("RustClient", 1); snd.Add("Discord", 0.8); snd.Add("Spotify", 0.45); snd.Add("chrome", 0.7, false);
            s.Sound.Keep.Add("Discord");
            Shot("quick", () => form.ShowPage(PageId.Quick));
            {
                var rnd = new Random(5); long now = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
                Session Se(double fps, double low, int mins, double daysAgo, int w, int h, params string[] boost) { double v = fps; var x = new Session { Game = "RustClient", Start = now - (long)(daysAgo * 86400), Seconds = mins * 60, Fps = fps, Low = low, Worst = 90 - low * .6, Cpu = .48, Gpu = .93, Temp = 71, W = w, H = h, Hz = 165, Filter = "Grass", Boost = boost.ToList(), LineStep = 20 }; for (int i = 0; i < mins * 3; i++) { v += (fps - v) * .12 + (rnd.NextDouble() - .5) * fps * .13; x.Line.Add(i > 70 && i < 78 ? 0 : (int)v); } return x; }
                var h = new[] { Se(96, 52, 74, 6.1, 2560, 1440), Se(101, 55, 41, 4.2, 2560, 1440), Se(99, 58, 118, 2.9, 2560, 1440, "gamemode"), Se(131, 78, 66, 1.1, 1920, 1440, "gamemode", "power"), Se(138, 84, 92, .12, 1440, 1080, "gamemode", "power") };
                h[4].Lag = new LagReport { Played = 92 * 60, Drops = 214, Memory = 151, MemoryMost = .97, Counted = true, Spikes = 14, AtHome = 11, Wifi = true, PingUsual = 31, PingWorst = 412 };
                h[3].Lag = new LagReport { Played = 66 * 60, Drops = 9, Counted = true, CardAll = 3300 };
                ctl.History.All.Clear(); ctl.History.All.AddRange(h);
                Shot("home-last", () => { form.ShowPage(PageId.Home); form.CurrentPage.Refreshed(); });
                Shot("history", () => form.ShowPage(PageId.History));
                Shot("history-compare", () => ((HistoryPage)form.CurrentPage).Demo(h[4], h[2]));
                ctl.History.All.Clear();
                Shot("history-empty", () => ((HistoryPage)form.CurrentPage).Demo(null, null));
            }
            s.Sound.Mixes.Add(new SoundMix { Name = "Gaming", Main = .7, Apps = { ["Discord"] = .8, ["Spotify"] = .2 } }); s.Sound.Mixes.Add(new SoundMix { Name = "Music", Main = .5, Apps = { ["Spotify"] = 1 } });
            Shot("keys-empty", () => form.ShowPage(PageId.Keys));
            s.Binds.Add(new KeyBind { Action = "main.down", Key = new Hotkey(System.Windows.Forms.Keys.D1, Native.MOD_ALT) }); s.Binds.Add(new KeyBind { Action = "main.up", Key = new Hotkey(System.Windows.Forms.Keys.D2, Native.MOD_ALT) });
            s.Binds.Add(new KeyBind { Action = "app.down", Target = "Discord", Amount = 5, Key = new Hotkey(System.Windows.Forms.Keys.D3, Native.MOD_ALT) }); s.Binds.Add(new KeyBind { Action = "mix", Target = s.Sound.Mixes[0].Id, Key = new Hotkey(System.Windows.Forms.Keys.G, Native.MOD_CONTROL | Native.MOD_ALT) });
            s.Binds.Add(new KeyBind { Action = "size.toggle", Key = new Hotkey(System.Windows.Forms.Keys.F7) }); s.Binds.Add(new KeyBind { Action = "mic.mute" });
            Shot("keys", () => ((KeysPage)form.CurrentPage).Rebuild());
            ((PretendMonitors)ctl.Monitors).All.AddRange(new[] { new MonitorInfo { Device = "1", Name = "LG 27GP850", Bright = 72, Contrast = 65, HasHdr = true }, new MonitorInfo { Device = "2", Name = "Dell P2419H" } });
            { var ps = (PretendScreens)ctl.Screens.Sys; var was = ps.All; ps.All = NvCustom.Merge(was, new System.Collections.Generic.List<ScreenMode> { new ScreenMode(1440, 1080, 165), new ScreenMode(1280, 960, 165), new ScreenMode(1568, 1080, 165) }); Shot("resolution-custom", () => { ResolutionPage.Forget(); form.ShowPage(PageId.Screen); }); ps.All = was; ResolutionPage.Forget(); ((ResolutionPage)form.PageOf(PageId.Screen)).Rebuild(); }
            Shot("resolution", () => form.ShowPage(PageId.Screen));
            Shot("resolution-on", () => ResolutionPage.SwitchTo(new ScreenMode(1440, 1080, 0), ""));
            form.CloseDialog(); ctl.UseSize(null);
            Shot("resolution-43", () => { s.Screen.W = 1440; s.Screen.H = 1080; ctl.UseSize(new ScreenMode(1440, 1080, 0)); ((ResolutionPage)form.CurrentPage).Rebuild(); });
            ctl.UseSize(null);
            s.Clips.On = s.Clips.Used = true;
            ClipsPage.Demo(new[] { ("Rust", 30.6, 58, "summer"), ("Oil rig 1v3", 30.2, 61, "desert"), ("Rust", 15.1, 29, "night"), ("cs2", 30.9, 57, "winter") }.Select((x, i) => new ClipFile { Path = x.Item1 + ".mp4", Name = x.Item1 + (i == 1 ? "" : " 2026-12-22 20.41.07"), Seconds = x.Item2, Bytes = x.Item3 * 1000000L, When = DateTime.Now.AddHours(-3 - i * 17), Picture = new System.Drawing.Bitmap(Scene.PreviewPicture(Presets.All.First(p => p.Art == x.Item4), Presets.All[0]), 480, 270) }).ToList());
            Shot("clips", () => form.ShowPage(PageId.Clips)); Shot("clips-tall", () => { form.CurrentPage.Wheel(-2400); });
            using (var b = OverlayEditor.Picture(ctl, new System.Drawing.Rectangle(0, 0, 1920, 1080), "RustClient", Scene.PreviewPicture(ctl.OnScreen, Presets.All[0]))) b.Save(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "layout.png"));
            {
                var now = new DateTime(2026, 12, 22, 12, 0, 0, DateTimeKind.Utc); BigFile F(string p, double gb, int days, string same = null) => new BigFile { Path = System.IO.Path.Combine("Me", p.Split('/')[0], p.Split('/')[1]), Bytes = (long)(gb * (1 << 30)), When = now.AddDays(-days), SameAs = same == null ? null : System.IO.Path.Combine("Me", "Downloads", same) };
                CleanPage.Demo(new System.Collections.Generic.Dictionary<string, long> { ["temp"] = 1840L << 20, ["browsers"] = 2210L << 20, ["apps"] = 764L << 20, ["crash"] = 118L << 20, ["drivers"] = 1420L << 20, ["shaders"] = 903L << 20, ["bin"] = 3277L << 20 },
                    Cleaner.PickApps(new[] { "Microsoft.BingNews_4.55.1.0_x64__8wekyb3d8bbwe", "Microsoft.MicrosoftSolitaireCollection_4.1.1.0_x64__8wekyb3d8bbwe", "king.com.CandyCrushSaga_1.2.0.0_x86__kgqvnymyfvs32", "Clipchamp.Clipchamp_3.1.0.0_neutral__yxz26nhyzhsrt", "Microsoft.Copilot_1.2.0.0_x64__8wekyb3d8bbwe" }),
                    new System.Collections.Generic.List<BigFile> { F("Downloads/windows11.iso", 6.2, 214), F("Downloads/windows11 (1).iso", 6.2, 190, "windows11.iso"), F("Videos/raid night.mkv", 3.4, 44), F("Downloads/OBS-Studio-Installer.exe", .15, 402), F("Downloads/map pack.zip", .09, 131) }, 312L << 30, 1000L << 30);
                Shot("clean", () => form.ShowPage(PageId.Clean));
            }
            Shot("focus", () => { s.Focus.On = true; s.Focus.Dim = 70; s.Focus.Break = 120; form.ShowPage(PageId.Focus); });
            s.Extras.Sanitize(); s.Extras.Lines = Extras.Ideas; s.Extras.Notes = s.Extras.Music = true; s.Binds.Add(new KeyBind { Action = "timer", Target = s.Extras.Timers[0].Id, Key = new Hotkey(System.Windows.Forms.Keys.F6) });
            Shot("extras", () => form.ShowPage(PageId.Extras));
            {
                Hop H(string n, double ms, double wob, int lost, int seed) { var r = new Random(seed); var h = new Hop { Name = n }; for (int i = 0; i < ConnectionPage.Rounds; i++) h.Ms.Add(i % 13 == 7 && lost-- > 0 ? -1 : ms + r.NextDouble() * wob + (r.Next(9) == 0 ? wob * 3 : 0)); return h; }
                Shot("connection-empty", () => form.ShowPage(PageId.Net));
                ConnectionPage.Demo(H("Your router", 3, 22, 2, 1), H("The internet", 14, 26, 2, 2), true, "Intel Wi-Fi 6 AX200"); Shot("connection", () => ((ConnectionPage)form.CurrentPage).Rebuild());
            }
            {
                var rd = new ReadyDialog("RustClient"); Shot("ready", () => { form.ShowPage(PageId.Home); form.OpenDialog(rd); rd.Show(ReadyCheck.Look(new ReadyFacts { Down = 6.4e6, Ping = 38, Memory = .84, BusyApp = "Chrome", BusyBytes = 5200L << 20, Free = 312L << 30, Speaker = "Speakers", Wanted = "HyperX Cloud II", HasMic = true, MicMuted = true })); }); form.CloseDialog();
                Shot("ready-wait", () => form.OpenDialog(new ReadyDialog("RustClient"))); form.CloseDialog();
            }
            { var td = new TrimDialog(new ClipFile { Path = "x", Name = "Rust 2026-12-22 20.41.07" }, null); Shot("trim", () => { form.ShowPage(PageId.Clips); form.OpenDialog(td); td.Demo(new System.Drawing.Bitmap(Scene.PreviewPicture(ctl.OnScreen, Presets.All[1])), 30.6); }); form.CloseDialog(); }
            Shot("sound", () => form.ShowPage(PageId.Sound));
            { string d = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "apo-preview"); System.IO.Directory.CreateDirectory(d); System.IO.File.WriteAllText(System.IO.Path.Combine(d, "config.txt"), ""); s.Bass.On = true; ctl.Bass.Apo.Demo(d); s.Bass.EqOn = true; s.Bass.Eq = (double[])Equalizer.Presets[1].db.Clone(); ctl.Bass.Look(); Shot("sound-eq", () => ((SoundPage)form.CurrentPage).Rebuild()); ctl.Bass.Apo.Demo(""); s.Bass.On = s.Bass.EqOn = false; ctl.Bass.Look(); Shot("groups", () => { s.Look.Folded.Add("Overlays"); s.Look.Folded.Add("PC"); form.ShowPage(PageId.Home); }); s.Look.Folded.Clear(); form.ShowPage(PageId.Sound); }
            Shot("sound-quiet", () => { ctl.SetQuiet(true); form.CurrentPage.Refreshed(); });
            ctl.SetQuiet(false);
            Shot("rust", () => form.ShowPage(PageId.Rust));
            {
                Shot("second", () => { s.Second.On = true; form.ShowPage(PageId.Second); }); foreach (var q in new[] { "bass", "stretch", "discrod", "mic", "zzz" }) Shot("find-" + q, () => { form.ShowPage(PageId.Home); form.DemoFind(q); }); form.DemoFind("");
                if (Environment.GetEnvironmentVariable("VERIFY") != null) foreach (var h in Finder.Fixed().Where(h => h.Kind == "Setting")) { form.ShowPage(PageId.Home); Finder.Open(h); form.DoLayout(); if (!Finder.There) Console.WriteLine("not there: " + h.Page + " / " + h.Row); }
                Shot("found", () => { form.ShowPage(PageId.Sound); form.DoLayout(); Finder.Open(Finder.Search(Finder.Fixed(), "equalizer").First(h => h.Kind == "Setting")); System.Threading.Thread.Sleep(300); });
                foreach (int st in new[] { 0, 1, 2, 3, 4 }) { Library.Last = new[] { ("Counter-Strike 2", "cs2", "Steam"), ("Elden Ring", "eldenring", "Steam"), ("Fortnite", "fn", "Epic"), ("Rust", "RustClient", "Steam"), ("VALORANT", "val", "Riot"), ("Valheim", "valheim", "Steam") }.Select(x => new FoundGame { Name = x.Item1, Program = x.Item2, Store = x.Item3 }).ToList(); var ch = new WelcomeDialog.Choice { Step = st, Look = 1, Filter = "builtin.shooter", Clips = true, Guessed = true }; ch.Games.Add("cs2"); ch.Games.Add("RustClient"); Shot("welcome-" + st, () => { form.ShowPage(PageId.Home); form.OpenDialog(new WelcomeDialog(ch)); }); } form.CloseDialog(); Library.Last = null;
                var t = new SelfTest(ctl); (string, int, string)[] r = { ("Windows", 0, "Windows 11 24H2"), ("Graphics card", 0, "NVIDIA GeForce RTX 4070 draws this window."), ("Screens", 0, "2 screens. The main one is 2560 × 1440 at 165 Hz, with 24 sizes to switch to, 3 of them custom."), ("Filters", 0, "Filters are on."), ("Keys", 1, "Another program already uses the key for F10 (Quick menu). Pick another one."), ("FPS counter", 1, "Windows hasn't allowed it yet. Press Allow on the Stats overlay page, then sign out and in once."), ("Sound", 0, "Volume at 64%, 3 devices to choose from, 5 programs with sound."), ("Microphone", 0, "Connected, at 80%."), ("Clips", 0, "Recorded and saved 5 seconds."), ("Bass boost", 0, "Ready. It's switched off right now."), ("Controller", 3, "None connected."), ("Your games", 0, "14 found: 11 Steam, 2 Epic, 1 Riot."), ("Internet", 0, "Answers in 14 ms."), ("Errors", 0, "Nothing went wrong in the last 7 days.") }; foreach (var (n, l, x) in r) { var i = t.Of(n); i.Level = l; i.Text = x; }
                Shot("selftest", () => { form.ShowPage(PageId.Home); form.OpenDialog(new SelfTestDialog(t)); }); form.CloseDialog(); Shot("settings-general", () => { SettingsPage.OpenOn(2); form.ShowPage(PageId.Settings, stay: true); }); SettingsPage.OpenOn(0);
                var was = ctl.History.All.ToList(); var rn = new Random(7); var from = new DateTime(2026, 12, 16, 19, 0, 0); void Add(string gm, int day, double hours, double fps) => ctl.History.All.Add(new Session { Game = gm, Start = (long)(from.AddDays(day).ToUniversalTime() - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds, Seconds = (int)(hours * 3600), Fps = fps, Low = fps * .7 }); ctl.History.All.Clear(); Add("RustClient", -4, 9, 120); Add("RustClient", 0, 2.4, 131); Add("cs2", 1, 1.1, 287); Add("RustClient", 2, 3.6, 138); Add("RustClient", 3, 1.2, 128); Add("eldenring", 4, 2.2, 60); Add("RustClient", 5, 4.7, 142); Add("cs2", 6, 1.4, 301); s.Aim.Scores.Clear(); foreach (var (d, p) in new[] { (-3, 610), (1, 655), (4, 702), (6, 748) }) s.Aim.Scores.Add(new AimScore { Seconds = 30, Points = p, Hits = 40, Shots = 44, When = (long)(from.AddDays(d).ToUniversalTime() - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds });
                Shot("recap", () => { form.ShowPage(PageId.History); var d = new RecapDialog(); form.OpenDialog(d); d.Demo(new System.Collections.Generic.Dictionary<string, System.Drawing.Bitmap>(), 9); }); form.CloseDialog(); ctl.History.All.Clear(); ctl.History.All.AddRange(was);
            }
            {
                Shot("gear-empty", () => form.ShowPage(PageId.Gear)); GearSoft Sf(string n) => GearList.Programs.First(p => p.Name == n); var gf = new GearFacts { ClipsOn = true };
                gf.Things.AddRange(new[] { new GearThing { Id = "046D:C547", Kind = GearKind.Mouse, Name = "Logitech G Pro X Superlight 2", Brand = "Logitech", Link = GearLink.Receiver }, new GearThing { Id = "31E3:1230", Kind = GearKind.Keyboard, Name = "Wooting 60HE", Brand = "Wooting", Link = GearLink.Cable }, new GearThing { Id = "1", Kind = GearKind.Screen, Name = "LG 27GP850", Note = "2560 × 1440 at 60 Hz", Main = true }, new GearThing { Id = "h", Kind = GearKind.Sound, Name = "HyperX Cloud II", Main = true }, new GearThing { Id = "pad", Kind = GearKind.Pad, Name = "Xbox controller" }, new GearThing { Id = "m", Kind = GearKind.Mic, Name = "HyperX Cloud II mic", Main = true } });
                gf.Screens.Add(new DisplayRate { Device = "1", Primary = true, Width = 2560, Height = 1440, Hz = 60, MaxHz = 165 }); s.Gear.Rates["046D:C547"] = 500; gf.Programs.AddRange(new[] { new GearProgram { Soft = Sf("Logitech G HUB"), Running = true, Bytes = 412L << 20, Starts = new StartupApp { On = true } }, new GearProgram { Soft = Sf("ASUS Armoury Crate"), Running = true, Bytes = 388L << 20, Starts = new StartupApp { On = true, Shared = true } }, new GearProgram { Soft = Sf("NVIDIA overlay"), Running = true, Bytes = 96L << 20 }, new GearProgram { Soft = Sf("Wootility"), Starts = new StartupApp { On = false } } });
                GearPage.Demo(gf); Shot("gear", () => ((GearPage)form.CurrentPage).Rebuild()); var gt = new GearTestDialog(0, null); var bk = new[] { 1, 2, 3, 0x10, 0x11, 0x12, 0x13, 0x1E, 0x1F, 0x20, 0x21, 0x2A, 0x39, 0x3B, 0x1D }; Shot("gear-mouse", () => { form.OpenDialog(gt); gt.Demo(1000, bk, new[] { 0x11, 0x2A, 0x39 }); }); form.CloseDialog(); var gk = new GearTestDialog(1, null); Shot("gear-keys", () => { form.OpenDialog(gk); gk.Demo(1000, bk, new[] { 0x11, 0x2A, 0x39 }); }); form.CloseDialog();
                for (int i = 0; i < GearScreen.Names.Length; i++) using (var b = GearScreen.Label(new GearScreen.Start { Bold = Theme.SemiboldFamily, Plain = Theme.RegularFamily, Accent = Theme.AccentLight, Ink = Theme.Text, Dim = Theme.TextMuted }, 760, 128, i, 0, 164.9)) b.Save(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "screenlabel" + i + ".png"));
                var pp = (PretendPins)ctl.Pins.Sys; PinWindow W_(int n, string p, string t) => new PinWindow { Handle = n, Pid = n, Program = p, Title = t }; pp.All.AddRange(new[] { W_(1, "chrome", "Ragnarok map with monuments - Google Chrome"), W_(2, "Discord", "#raid-plans | Clad Studios - Discord"), W_(3, "Notepad", "base code.txt - Notepad") }); PinPage.Demo(pp.All.ToList()); Shot("pin-empty", () => form.ShowPage(PageId.Pin)); ctl.Pins.Add(pp.All[0]); ctl.Pins.Add(pp.All[1]); ctl.Pins.All[1].Spot.Solid = 70; ctl.Pins.All[1].Spot.Through = true; PinPage.Demo(pp.All.Skip(2).ToList()); Shot("pin", () => ((PinPage)form.CurrentPage).Rebuild()); ctl.Pins.Clear();
                Shot("stream", () => { s.Stream.On = true; ctl.Stream.Sync(); form.ShowPage(PageId.Stream); }); s.Stream.On = false; ctl.Stream.Sync();
                Shot("filters-copy", () => form.ShowPage(PageId.Filters)); Shot("copy-empty", () => form.OpenDialog(new CopyLookDialog())); form.CloseDialog(); foreach (var (id, nm) in new[] { ("neon", "Blade night"), ("dark", "Fog"), ("desert", "Dune") }) { var cl = new CopyLookDialog(); Shot("copy-" + id, () => { form.OpenDialog(cl); cl.Demo(Scene.PreviewPicture(Presets.All.First(p => p.Art == id)), nm); }); form.CloseDialog(); }
                Bitmap_ P_(string id) => new Bitmap_(Scene.PreviewPicture(Presets.All.First(p => p.Art == id))); System.Collections.Generic.List<ClipFile> Cl() => new[] { ("Rust", 30.6, "summer"), ("Oil rig 1v3", 30.2, "desert"), ("Rust", 15.1, "night"), ("cs2", 30.9, "winter"), ("Racing", 22.0, "racing"), ("Ghost Ward", 30.0, "dark") }.Select((x, i) => new ClipFile { Path = i + x.Item1, Name = x.Item1, Seconds = x.Item2, When = DateTime.Now.AddHours(-3 - i * 17), Picture = P_(x.Item3) }).ToList();
                var mo = new MontageDialog(null); Shot("montage-pick", () => { form.ShowPage(PageId.Clips); form.OpenDialog(mo); mo.Demo(Cl(), 0, null); }); form.CloseDialog(); s.Clips.Montage.Shape = 1; s.Clips.Montage.Whole = true; s.Clips.Montage.Music = "Night drive.mp3"; mo = new MontageDialog(null); Shot("montage", () => { form.OpenDialog(mo); mo.Demo(Cl(), 1, P_("desert")); }); form.CloseDialog(); s.Clips.Montage = new MontageChoice();
                var keep = ctl.History.All.ToList(); ctl.History.All.Clear(); long t0 = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds; for (int i = 0; i < 9; i++) ctl.History.All.Add(new Session { Game = "RustClient", Start = t0 - (9 - i) * 86400, Seconds = 4000, Fps = i < 3 ? 141 - i : i < 6 ? 139 + i : 121 + i % 2, Low = 80, W = 2560, H = 1440, Build = i < 3 ? "1" : "2", Driver = i < 6 ? "NVIDIA 566.14" : "NVIDIA 566.36", Windows = i < 8 ? "26100.2605" : "26100.2894", Line = Enumerable.Range(0, 60).Select(k => 120 + k % 7 * 3).ToList() }); Shot("changes", () => { form.ShowPage(PageId.History); ((HistoryPage)form.CurrentPage).Newest(); }); ctl.History.All.Clear(); ctl.History.All.AddRange(keep);
            }
            {
                void Home_() { form.ShowPage(PageId.Home); var h = (HomePage)form.CurrentPage; h.Rebuild(); for (int i = 0; i < 2; i++) { using (var b = new Bitmap_(form.ClientSize.Width, form.ClientSize.Height)) using (var g0 = System.Drawing.Graphics.FromImage(b)) h.Paint(g0); for (int k = 0; k < 200 && !Covers.Idle; k++) System.Threading.Thread.Sleep(25); System.Windows.Forms.Application.DoEvents(); } }
                s.Todo.At = 1; Shot("home-clean", Home_); s.Todo.Items = Todo.Make(((BoostPage)form.PageOf(PageId.Boost)).Findings ?? PcCheck.Look(new PcFacts { Sticks = { new MemoryStick { Bytes = 16L << 30, Slot = "DIMM_A2", Now = 2133, Rated = 2133, Part = "CMK32GX4M2E3200C16" } }, Memory = 16L << 30, UpHours = 270, Game = "Rust", GameDrive = "D:", GameFree = 18L << 30 }, new DateTime(2026, 12, 22)), new GearNote[0], 7, 4);
                Shot("home-full", Home_);
            }
            Shot("share", () => { form.ShowPage(PageId.Home); form.OpenDialog(new ShareDialog()); });
            form.CloseDialog();
            Front("RustClient");
            Shot("home-playing", () => form.CurrentPage.Refreshed());
            ctl.Runs.StillOpen = (a, b) => false; ctl.Runs.Check(); Front("");
            Shot("look", () => form.ShowPage(PageId.Settings));
            { int n = 0; foreach (var (st, lev) in new[] { (0, .4), (1, .4), (2, .4), (0, -1.0), (1, -1.0) }) using (var b = OsdToast.Render(new LookSettings { OsdStyle = st }, lev < 0 ? "Night vision" : "Everything", lev < 0 ? "filter" : "40%", lev < 0 ? Theme.Green : Theme.Accent, lev)) b.Save(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "osd" + n++ + ".png")); }
            Shot("background", () => ((SettingsPage)form.CurrentPage).Demo(1));
            ((SettingsPage)form.CurrentPage).Demo(0);
            foreach (var (acc, back, corner) in new[] { ("violet", "plum", 2), ("rust", "black", 0), ("gold", "graphite", 1) })
                Shot("look-" + acc, () => { s.Look = new LookSettings { Accent = acc, Back = back, Corners = corner }; form.LookChanged(); form.ShowPage(PageId.Home); });
            Shot("look-picture", () => { s.Look = new LookSettings { Accent = "sky", Backdrop = new BackdropSettings { Kind = "media", File = picture }, SideNames = false, Size = 110 }; form.LookChanged(); form.ShowPage(PageId.Filters); });
            s.Look = new LookSettings(); form.LookChanged();
            s.Games.Remove("cs2"); s.Setups.Clear(); s.Crosshair = new CrosshairSettings();
        }
    }
}
