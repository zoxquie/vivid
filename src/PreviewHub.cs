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
            foreach (var (acc, back, corner) in new[] { ("violet", "plum", 2), ("rust", "black", 0), ("gold", "graphite", 1) })
                Shot("look-" + acc, () => { s.Look = new LookSettings { Accent = acc, Back = back, Corners = corner }; form.LookChanged(); form.ShowPage(PageId.Home); });
            Shot("look-picture", () => { s.Look = new LookSettings { Accent = "sky", Picture = picture, SideNames = false, Size = 110 }; form.LookChanged(); form.ShowPage(PageId.Filters); });
            s.Look = new LookSettings(); form.LookChanged();
            s.Games.Remove("cs2"); s.Setups.Clear(); s.Crosshair = new CrosshairSettings(); s.Rust.Servers.Clear();
        }
    }
}
