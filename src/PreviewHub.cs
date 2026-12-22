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
            void Fill(HomePage home) { home.Meter.Cpu = 0.23; home.Meter.MemoryTotal = 32UL << 30; home.Meter.MemoryUsed = 14UL << 30; home.Gpu.Load = 0.31; home.Gpu.Temp = 52; }
            Fill((HomePage)form.PageOf(PageId.Home));
            Shot("home", () => form.ShowPage(PageId.Home));
            var g = ctl.Runs.SetupFor("RustClient"); g.Filter = "builtin.summer"; g.Crosshair = SightCatalog.All[23].Id; g.Width = 1440; g.Height = 1080; g.Power = GameChoice.On; g.Quiet = true;
            s.Setups.Add(new GameSetup { Program = "cs2", Width = 1280, Height = 960, Crosshair = "off" });
            Shot("games", () => form.ShowPage(PageId.Games));
            Shot("games-cs2", () => GamesPage.Open("cs2"));
            Shot("stats", () => form.ShowPage(PageId.Stats));
            Shot("stats-line", () => { s.Stats.Line = true; s.Stats.Corner = 0; s.Stats.Show.Add("Session"); });
            s.Stats = new StatsSettings();
            var snd = (PretendSound)ctl.Sound.Sys; snd.Add("RustClient", 1); snd.Add("Discord", 0.8); snd.Add("Spotify", 0.45); snd.Add("chrome", 0.7, false);
            s.Sound.Keep.Add("Discord");
            Shot("quick", () => form.ShowPage(PageId.Quick));
            {
                var rnd = new Random(5); long now = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
                Session Se(double fps, double low, int mins, double daysAgo, int w, int h, params string[] boost) { double v = fps; var x = new Session { Game = "RustClient", Start = now - (long)(daysAgo * 86400), Seconds = mins * 60, Fps = fps, Low = low, Worst = 90 - low * .6, Cpu = .48, Gpu = .93, Temp = 71, W = w, H = h, Hz = 165, Filter = "Grass", Boost = boost.ToList(), LineStep = 20 }; for (int i = 0; i < mins * 3; i++) { v += (fps - v) * .12 + (rnd.NextDouble() - .5) * fps * .13; x.Line.Add(i > 70 && i < 78 ? 0 : (int)v); } return x; }
                var h = new[] { Se(96, 52, 74, 6.1, 2560, 1440), Se(101, 55, 41, 4.2, 2560, 1440), Se(99, 58, 118, 2.9, 2560, 1440, "gamemode"), Se(131, 78, 66, 1.1, 1920, 1440, "gamemode", "power"), Se(138, 84, 92, .12, 1440, 1080, "gamemode", "power") };
                ctl.History.All.Clear(); ctl.History.All.AddRange(h);
                Shot("history", () => form.ShowPage(PageId.History));
                Shot("history-compare", () => ((HistoryPage)form.CurrentPage).Demo(h[4], h[2]));
                ctl.History.All.Clear();
                Shot("history-empty", () => ((HistoryPage)form.CurrentPage).Demo(null, null));
            }
            Shot("sound", () => form.ShowPage(PageId.Sound));
            Shot("sound-quiet", () => { ctl.SetQuiet(true); form.CurrentPage.Refreshed(); });
            ctl.SetQuiet(false);
            RustServer Sv(string n, int p, int m, int q, double days, double ms) => new RustServer { Name = n, Address = "10.0.0." + (s.Rust.Servers.Count + 1) + ":28015", Query = "10.0.0.1:28017", Asked = true, Now = m == 0 ? null : new RustStatus { Name = n, Players = p, Max = m, Queue = q, Ms = ms, Wiped = HomePage.Now.AddDays(-days) } };
            s.Rust.Servers.Add(Sv("Northern Lights | US Main | Weekly", 312, 325, 41, 5, 38));
            s.Rust.Servers.Add(Sv("Quiet Bay Solo/Duo/Trio 2x", 148, 200, 0, 1.4, 52));
            s.Rust.Servers.Add(Sv("Fjord Vanilla Monthly", 0, 0, 0, 0, 0));
            Shot("rust", () => form.ShowPage(PageId.Rust));
            Shot("rust-search", () => ((RustPage)form.CurrentPage).Demo(new[] { Sv("Harbor 3x | No BPs | Mondays", 201, 250, 0, 0.6, -1), Sv("Harbor Vanilla EU", 88, 150, 0, 12, -1) }.Select(x => new RustQuery.Found { Server = x, Status = x.Now }).ToList(), "harbor", "Results from BattleMetrics."));
            Shot("share", () => { form.ShowPage(PageId.Home); form.OpenDialog(new ShareDialog()); });
            form.CloseDialog();
            Front("RustClient");
            Shot("home-playing", () => form.CurrentPage.Refreshed());
            ctl.Runs.StillOpen = (a, b) => false; ctl.Runs.Check(); Front("");
            Shot("look", () => form.ShowPage(PageId.Settings));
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
