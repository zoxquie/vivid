using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using Vivid;

/// <summary>What 4.0 added: volumes, keybinds, the resolution switcher, the new stats overlay and more ways to change the look.</summary>
static class Batware4
{
    static Action<bool, string> Check;
    public static void Run(Action<bool, string> check) { Check = check; Volumes(); Keybinds(); Resolution(); Overlay(); Look(); Upgrading(); }

    static AppController New(Action<AppSettings> set = null)
    {
        var s = new AppSettings(); s.Sanitize(); s.SelectedProfileId = "builtin.summer"; set?.Invoke(s);
        var c = new AppController(s); c.Engine.Init(s, () => { }); c.Runs.StillOpen = (a, b) => true; return c;
    }
    static void Front(AppController c, string n) { typeof(GameWatch).GetProperty("Front").GetSetMethod(true).Invoke(c.Games, new object[] { n }); typeof(AppController).GetMethod("OnFrontChanged", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(c, null); }
    static IEnumerable<T> All<T>(Widget w) where T : Widget { foreach (var c in w.Children) { if (c is T t) yield return t; foreach (var x in All<T>(c)) yield return x; } }

    static void Volumes()
    {
        var c = New(); var p = (PretendSound)c.Sound.Sys; var rust = p.Add("RustClient", 1); var dis = p.Add("Discord", .8); var spo = p.Add("Spotify", .4);
        using (var f = new MainForm(c, true))
        {
            f.ClientSize = new Size(1340, 850); f.ShowPage(PageId.Sound); f.DoLayout();
            var row = All<SoundRow>(f.CurrentPage).First();
            row.Slider.Set(30); Check(Math.Abs(p.Master - .3) < 1e-9, "the Everything slider sets the main volume");
            for (int i = 0; i < 3; i++) f.CurrentPage.Refreshed(); // this is what broke it before: the page reading the volumes again
            All<SoundRow>(f.CurrentPage).First().Slider.Set(72); Check(Math.Abs(p.Master - .72) < 1e-9, "and still does after the page refreshed itself");
            p.MasterMute = true; f.CurrentPage.Refreshed(); All<SoundRow>(f.CurrentPage).First().Slider.Set(50); Check(!p.MasterMute && Math.Abs(p.Master - .5) < 1e-9, "moving it unmutes");
            All<SoundRow>(f.CurrentPage).ElementAt(1).Slider.Set(40); Check(Math.Abs(p.Mic - .4) < 1e-9, "the microphone has its own");
            All<SoundRow>(f.CurrentPage).First(r => r.Slider.Get() == 80).Slider.Set(65); Check(Math.Abs(dis.Volume - .65) < 1e-9 && rust.Volume == 1, "an app's slider only moves that app");
        }
        dis.Volume = .8; var m = new Mixer(c.Settings, p, () => { });
        m.Step(a => true, -.5); Check(Math.Abs(rust.Volume - .5) < .011 && Math.Abs(dis.Volume - .4) < .011 && Math.Abs(spo.Volume - .2) < .011, "all apps down keeps their balance");
        for (int i = 0; i < 200; i++) m.Step(a => a.Program == "Spotify", -.05); Check(spo.Volume < .005, "small steps get all the way down (" + spo.Volume + ")");
        for (int i = 0; i < 200; i++) m.Step(a => a.Program == "Spotify", .05); Check(spo.Volume == 1, "and all the way up");
        p.Master = .66; var mix = m.Capture("One"); p.Master = .1; rust.Volume = .1; dis.Volume = 1; m.Load(mix);
        Check(p.Master == .66 && Math.Abs(rust.Volume - .5) < .011 && Math.Abs(dis.Volume - .4) < .011, "a saved mix brings every volume back");
        c.Dispose();
    }

    static void Keybinds()
    {
        var c = New(s => { s.Screen.W = 1440; s.Screen.H = 1080; }); var p = (PretendSound)c.Sound.Sys; var rust = p.Add("RustClient", 1); var dis = p.Add("Discord", .8); p.Master = .5;
        c.Settings.Sound.Mixes.Add(new SoundMix { Id = "m1", Name = "Focus", Main = .2, Apps = { ["Discord"] = .1 } });
        void Do(string id, string target = "", int amount = 10) => KeyActions.Run(c, new KeyBind { Action = id, Target = target, Amount = amount });
        Do("main.down"); Check(Math.Abs(p.Master - .4) < 1e-9, "a key lowers everything"); Do("main.up", "", 25); Check(Math.Abs(p.Master - .65) < 1e-9, "or raises it by what you set");
        for (int i = 0; i < 20; i++) Do("main.down"); Check(p.Master == 0, "it stops at zero");
        Do("others.down", "", 50); Check(rust.Volume == 1 && Math.Abs(dis.Volume - .4) < .011, "everything but the game goes down");
        Do("game.down", "", 50); Check(Math.Abs(rust.Volume - .5) < .011 && Math.Abs(dis.Volume - .4) < .011, "only the game goes down");
        Do("app.mute", "Discord"); Check(dis.Muted && !rust.Muted, "one app mutes"); Do("app.mute", "discord"); Check(!dis.Muted, "and comes back");
        Do("mic.mute"); Check(p.MicMute, "the microphone mutes"); Do("mix", "m1"); Check(p.Master == .2 && Math.Abs(dis.Volume - .1) < 1e-9, "a key loads a mix");
        var scr = (PretendScreens)c.Screens.Sys; Do("size.toggle"); Check(scr.Now.W == 1440, "a key switches to the stretched size"); Do("size.toggle"); Check(scr.Now.W == 2560 && c.Settings.ScreenChanged == "", "and back");
        Do("size", "1280x960"); Check(scr.Now.W == 1280, "a key for one size"); Do("size", "1280x960"); Check(scr.Now.W == 2560, "pressed again it goes back");
        double b = c.AppliedValues.Get(FilterParam.Brightness); Do("bright.up"); Check(c.AppliedValues.Get(FilterParam.Brightness) > b, "brighter");
        Do("filter", "builtin.night"); Check(c.OnScreen.Id == "builtin.night", "a filter by key");
        foreach (var a in KeyActions.All) { bool ok = true; try { a.Do(c, new KeyBind { Action = a.Id, Target = "gone" }); } catch { ok = false; } Check(ok, a.Id + " copes when what it's for is gone"); }
        Check(KeyActions.All.Select(a => a.Id).Distinct().Count() == KeyActions.All.Length, "every action has its own id");
        var f8 = c.Settings.ToggleFiltersKey; var mine = new KeyBind { Action = "main.down" }; c.Settings.Binds.Add(mine); c.SetBindKey(mine, f8.Clone());
        Check(c.Settings.ToggleFiltersKey.IsEmpty && !mine.Key.IsEmpty, "a key moves to its new job instead of doing two"); c.SetGlobalKey("filters", mine.Key.Clone()); Check(mine.Key.IsEmpty, "and back again");
        c.Screens.Restore(); c.Dispose();
    }

    static void Resolution()
    {
        var c = New(); var scr = (PretendScreens)c.Screens.Sys; bool? said = null;
        c.UseSize(new ScreenMode(1600, 1024, 0), null, ok => said = ok); Check(said == false && scr.Now.W == 2560 && c.Settings.ScreenChanged == "" && c.Screens.Yours == null, "a size the monitor refuses leaves everything as it was");
        c.UseSize(new ScreenMode(1280, 960, 0)); c.UseSize(new ScreenMode(1440, 1080, 60)); Check(scr.Now.W == 1440 && scr.Now.Hz == 60, "from one size straight to another, at the rate you picked");
        c.UseSize(null); Check(scr.Now.W == 2560, "back to normal");
        var g = c.Runs.SetupFor("RustClient"); g.Width = 1280; g.Height = 960; Front(c, "RustClient"); Check(scr.Now.W == 1280, "a game brings its own");
        c.ToggleStretch(); Check(scr.Now.W == 2560, "your key wins while you play"); Front(c, "explorer"); Front(c, "RustClient"); Check(scr.Now.W == 2560, "and keeps winning after alt-tab");
        c.Runs.StillOpen = (a, b) => false; c.Runs.Check(); Front(c, "explorer"); c.Runs.StillOpen = (a, b) => true; Front(c, "RustClient"); Check(scr.Now.W == 1280, "until the game is opened again");
        c.Runs.StillOpen = (a, b) => false; c.Runs.Check(); Check(scr.Now.W == 2560 && !c.Screens.Changed, "closing the game puts the screen back");
        c.UseSize(new ScreenMode(1440, 1080, 0)); c.Runs.StillOpen = (a, b) => true; Front(c, "RustClient"); c.Runs.StillOpen = (a, b) => false; c.Runs.Check(); Check(scr.Now.W == 1440, "yours comes back after the game"); c.Dispose(); Check(scr.Now.W == 2560, "closing the app puts it back");
    }

    static void Overlay()
    {
        var v = new StatValues { Fps = 143, Low = 101, Cpu = .4, Gpu = .97, GpuTemp = 90, Memory = .6, Ping = 30, Down = 2.5e6, Line = new float[] { 120, 140, 143 } };
        for (int st = 0; st < 4; st++) foreach (bool names in new[] { true, false }) foreach (bool all in new[] { true, false })
        {
            var s = new StatsSettings { Style = st, Names = names, Graph = all, Show = all ? Enum.GetNames(typeof(StatKind)).ToList() : new List<string> { "Ping" } };
            using (var b = StatsOverlay.Render(s, v)) Check(b.Width > 20 && b.Height > 15 && b.Width < 1200 && b.Height < 500, StatsSettings.Styles[st] + " draws (" + b.Width + "×" + b.Height + ")");
        }
        using (var b = StatsOverlay.Render(new StatsSettings { Show = new List<string>() }, v)) Check(b.Width == 1, "nothing picked, nothing drawn");
        using (var b = StatsOverlay.Render(new StatsSettings(), new StatValues())) Check(b.Width > 50, "it draws before there are numbers");
        Check(v.Text(StatKind.FrameTime) == "7.0 ms" && v.Text(StatKind.Net) == "2.5 MB/s" && v.Text(StatKind.Low) == "101" && new StatValues().Text(StatKind.Low) == "–", "the new numbers read well");
        foreach (int st in new[] { 0, 1, 2 }) foreach (double lev in new[] { -1, 0, .5, 1 }) using (var b = OsdToast.Render(new LookSettings { OsdStyle = st }, "Everything", "50%", Color.White, lev)) Check(b.Width > 60 && b.Height > 20, "message style " + st + " draws");
    }

    static double Lum(Color c) { double F(double x) => (x /= 255) <= 0.03928 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4); return 0.2126 * F(c.R) + 0.7152 * F(c.G) + 0.0722 * F(c.B); }
    static double Contrast(Color a, Color b) { double x = Lum(a), y = Lum(b); return (Math.Max(x, y) + .05) / (Math.Min(x, y) + .05); }

    static void Look()
    {
        foreach (int rgb in new[] { 0xFFFFFF, 0x000000, 0xFF0000, 0x00FF00, 0x0000FF, 0xFFFF00, 0x15101C, 0x808080 })
        {
            var l = new LookSettings { Back = "custom", CustomBack = rgb }; l.Sanitize(); Theme.Apply(l);
            Check(Contrast(Theme.Text, Theme.Surface) > 7 && Contrast(Theme.TextMuted, Theme.Surface) > 4.5, "text reads on your own base color " + rgb.ToString("X6") + " (" + Contrast(Theme.TextMuted, Theme.Surface).ToString("0.0") + ")");
        }
        foreach (var a in Looks.Accents) foreach (var b in Looks.Accents)
        {
            var l = new LookSettings { Accent = a.Id, Accent2 = b.Color.ToArgb() & 0xFFFFFF }; l.Sanitize(); Theme.Apply(l);
            if (Contrast(Theme.OnAccent, Theme.Accent) < 3 || Contrast(Theme.OnAccent, Theme.AccentEnd) < 3) Check(false, "button text on " + a.Id + " to " + b.Id);
        }
        Check(true, "button text reads on every pair of colors");
        var o = new LookSettings { Order = new List<string> { "Sound", "Nope", "Home", "Sound" }, Tiles = new List<string> { "Mic", "zz" }, OsdPlace = 9, OsdSize = 1, Glows = 999, Accent2 = -5 }; o.Sanitize();
        Check(o.Grouped && SideBar.Ordered(o)[0].Id == PageId.Home && SideBar.Ordered(o).Last().Id == PageId.Settings, "with groups Home is on top and Settings at the bottom");
        { var gs = SideBar.Ordered(o).Select(i => i.Group).ToList(); Check(gs.Where((g, i) => i == 0 || gs[i - 1] != g).SequenceEqual(new[] { "" }.Concat(SideBar.Groups).Concat(new[] { "" })) && SideBar.All.Select(i => i.Id).Distinct().Count() == Enum.GetValues(typeof(PageId)).Length, "every page is in one group, and groups stay together"); o.Folded = new List<string> { "PC", "zz", "PC" }; o.Order.Add("Focus"); o.Sanitize(); Check(o.Folded.SequenceEqual(new[] { "PC" }) && SideBar.Ordered(o).First(i => i.Group == "PC").Id == PageId.Focus && !ReferenceEquals(o.Clone().Folded, o.Folded), "your order counts inside a group"); o.Order.Remove("Focus"); }
        o.Grouped = false; var order = SideBar.Ordered(o).Select(i => i.Id).ToList();
        Check(order[0] == PageId.Sound && order[1] == PageId.Home && order.Last() == PageId.Settings && order.Count == SideBar.All.Length, "your page order comes first, the rest follows, Settings stays last");
        Check(o.Tiles.SequenceEqual(new[] { "Mic" }) && o.OsdPlace == 5 && o.OsdSize == 70 && o.Glows == 200 && o.Accent2 == -1, "strange values are cleaned");
        var c = New(s => { s.Look.SideRight = true; s.Look.Tiles = HomeTop.TileIds.Take(7).ToList(); });
        Theme.Apply(c.Settings.Look);
        using (var f = new MainForm(c, true)) { f.ClientSize = new Size(1340, 850); foreach (PageId id in Enum.GetValues(typeof(PageId))) { f.ShowPage(id); f.DoLayout(); Check(f.CurrentPage.Bounds.X >= 0, id + " opens with the side bar on the right"); } }
        c.Dispose(); Theme.Apply(new LookSettings());
    }

    static void Upgrading()
    {
        AppSettings Old(string json) { var s = new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<AppSettings>(json); s.Sanitize(); s.Upgrade(); return s; }
        var a = Old("{\"Version\":1,\"Look\":{\"Accent\":\"mint\",\"Back\":\"navy\",\"MessagesLow\":true},\"Stats\":{\"Show\":[],\"Line\":true}}");
        Check(a.Look.Accent == "white" && a.Look.Back == "black" && a.Look.OsdPlace == 4, "a look nobody touched becomes the new one, messages stay at the bottom");
        Check(a.Stats.Style == 1 && a.Stats.Show.SequenceEqual(StatsSettings.Usual), "one line stays one line, and an empty overlay gets its numbers back");
        var b = Old("{\"Version\":1,\"Look\":{\"Accent\":\"white\",\"Back\":\"black\",\"Corners\":0,\"Font\":\"Calibri\"},\"Stats\":{\"Show\":[\"Fps\",\"Ping\"]}}");
        Check(b.Look.Corners == 0 && b.Look.Font == "Calibri" && b.Stats.Show.SequenceEqual(new[] { "Fps", "Low", "Ping" }), "a look you made stays");
        b.Stats.Show.Clear(); b.Upgrade(); Check(b.Stats.Show.Count == 0, "that happens once");
        var m = new AppSettings(); m.Look.Accent = "mint"; m.Look.Back = "navy"; m.Sanitize(); m.Upgrade(); Check(m.Look.Accent == "mint", "mint picked in 4.0 stays mint");
    }
}
