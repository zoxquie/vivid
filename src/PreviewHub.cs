using System;
using System.Linq;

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
                ConnectionPage.Demo(H("Your router", 3, 22, 2, 1), H("The internet", 14, 26, 2, 2), null, true, "Intel Wi-Fi 6 AX200"); Shot("connection", () => ((ConnectionPage)form.CurrentPage).Rebuild());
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
            RustServer Sv(string n, int p, int m, int q, double days, double ms) => new RustServer { Name = n, Address = "10.0.0." + (s.Rust.Servers.Count + 1) + ":28015", Query = "10.0.0.1:28017", Asked = true, Now = m == 0 ? null : new RustStatus { Name = n, Players = p, Max = m, Queue = q, Ms = ms, Wiped = HomePage.Now.AddDays(-days) } };
            s.Rust.Servers.Add(Sv("Northern Lights | US Main | Weekly", 312, 325, 41, 5, 38));
            s.Rust.Servers.Add(Sv("Quiet Bay Solo/Duo/Trio 2x", 148, 200, 0, 1.4, 52));
            s.Rust.Servers.Add(Sv("Harbor Vanilla Monthly", 0, 0, 0, 0, 0));
            s.Rust.Servers[0].Alerts = new ServerAlerts { Wipe = true, Queue = 10 };
            Shot("rust", () => form.ShowPage(PageId.Rust));
            Shot("alerts", () => form.OpenDialog(new AlertsDialog(s.Rust.Servers[0], null))); form.CloseDialog();
            Shot("rust-search", () => ((RustPage)form.CurrentPage).Demo(new[] { Sv("Harbor 3x | No BPs | Mondays", 201, 250, 0, 0.6, -1), Sv("Harbor Vanilla EU", 88, 150, 0, 12, -1) }.Select(x => new RustQuery.Found { Server = x, Status = x.Now }).ToList(), "harbor", "Results from BattleMetrics."));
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
            s.Games.Remove("cs2"); s.Setups.Clear(); s.Crosshair = new CrosshairSettings(); s.Rust.Servers.Clear();
        }
    }
}
