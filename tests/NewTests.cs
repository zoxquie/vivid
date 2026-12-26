using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using Vivid;

/// <summary>Tests for 3.1: backgrounds, quick menu, session history.</summary>
public static class NewTests
{
    static Action<bool, string> Check;
    public static void Run(Action<bool, string> check) { Check = check; Backgrounds(); Frames(); Recording(); HistoryFile(); Quick(); }
    static bool Near(double a, double b, double e) => Math.Abs(a - b) <= e;

    static AppController New(Action<AppSettings> set = null)
    {
        var s = new AppSettings(); s.Sanitize(); s.SelectedProfileId = "builtin.summer"; set?.Invoke(s);
        var c = new AppController(s); c.Engine.Init(s, () => { }); c.Runs.StillOpen = (a, b) => true; return c;
    }
    static void Front(AppController c, string n) { typeof(GameWatch).GetProperty("Front").GetSetMethod(true).Invoke(c.Games, new object[] { n }); typeof(AppController).GetMethod("OnFrontChanged", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(c, null); }

    static void Backgrounds()
    {
        foreach (var b in Backdrops.All.Concat(new[] { Backdrops.Media })) Check(Gpu.Code.ContainsKey(b.Shader), "compiled background: " + b.Id);
        Check(Gpu.Code.ContainsKey("VS_Full") && Gpu.Code.ContainsKey("PS_Compose") && Gpu.Code.Values.All(c => c.Length > 100 && c[0] == 'D' && c[1] == 'X' && c[2] == 'B' && c[3] == 'C'), "all of them are real compiled shaders");
        string src = File.ReadAllText("assets/shaders/backdrops.hlsl");
        foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(src, @"float4 (PS_\w+)\(V i\)")) Check(Gpu.Code.ContainsKey(m.Groups[1].Value), "shaders.bin is up to date: " + m.Groups[1].Value);

        var l = new LookSettings(); l.Sanitize(); Check(l.Backdrop.Kind == "nebula", "a moving background by default");
        l = new LookSettings { Picture = @"C:\p\wall.png", PictureDim = 60 }; l.Sanitize(); Check(l.Backdrop.Kind == "media" && l.Backdrop.File == @"C:\p\wall.png" && l.Backdrop.Strength == 40 && l.Picture == "", "a picture picked in 3.0 comes along");
        l.Backdrop.Kind = "galaxy"; l.Sanitize(); Check(l.Backdrop.Kind == "galaxy", "and doesn't come back after picking something else");
        var bad = new BackdropSettings { Kind = "xx", Speed = 9999, Detail = 0, Strength = -5, File = null }; bad.Sanitize(); Check(bad.Kind == "nebula" && bad.Speed == 300 && bad.Detail == 50 && bad.Strength == 10 && bad.File == "", "bad background settings are cleaned");
        var none = new BackdropSettings { Kind = "media" }; none.Sanitize(); Check(none.Kind != "media", "your own file without a file falls back");
        var a = new LookSettings(); a.Sanitize(); var b2 = a.Clone(); b2.Backdrop.Speed = 10; b2.MyBackdrops.Add(new SavedBackdrop()); Check(a.Backdrop.Speed == 100 && a.MyBackdrops.Count == 0, "copies are separate");

        var c1 = New(s => { s.Look.Backdrop = new BackdropSettings { Kind = "media", File = @"C:\Users\someone\clip.mp4" }; s.Look.MyBackdrops.Add(new SavedBackdrop { Name = "Mine", Look = new BackdropSettings { Kind = "ink", ThemeColors = false, ColorA = 0x112233 } }); s.Look.MyBackdrops.Add(new SavedBackdrop { Name = "Clip", Look = new BackdropSettings { Kind = "media", File = @"C:\Users\someone\b.mp4" } }); });
        var p = new Pack { Look = c1.Settings.Look }; string json = p.Json(); var back = Pack.Read(p.Code());
        Check(!json.Contains("someone") && back.Look.Backdrop.Kind != "media" && back.Look.MyBackdrops.Count == 1 && back.Look.MyBackdrops[0].Look.ColorA == 0x112233, "saved backgrounds go along in codes, your files don't");
        Check(c1.Settings.Look.Backdrop.File.Length > 0 && c1.Settings.Look.MyBackdrops.Count == 2, "and making a code leaves yours alone");
        var c2 = New(s => s.Look.MyBackdrops.Add(new SavedBackdrop { Name = "Own", Look = new BackdropSettings { Kind = "rain" } })); back.Use(c2);
        Check(c2.Settings.Look.MyBackdrops.Count == 2, "using a code keeps your own saved backgrounds");
        var r = new Random(1); for (int i = 0; i < 200; i++) { var x = Backdrops.Surprise(r, "ink"); var y = x.Clone(); y.Sanitize(); if (!x.SameAs(y) || x.Kind == "ink" || x.Kind == "still") Check(false, "shuffle " + i); }
        Check(BackdropMedia.Fit(3840, 2160) == new System.Drawing.Size(1920, 1080) && BackdropMedia.Fit(640, 360) == new System.Drawing.Size(640, 360) && BackdropMedia.Fit(1081, 1921).Width % 2 == 0, "big files are shrunk, small ones aren't");
        Check(Backdrops.IsVideo("a.MP4") && !Backdrops.IsVideo("a.png") && Backdrops.IsGif("x.GIF"), "file kinds");
    }

    static void Frames()
    {
        var f = new FrameCounter(); long t = 1000; f.Add(t);
        for (int i = 0; i < 9900; i++) f.Add(t += 100000);  // 10 ms
        for (int i = 0; i < 100; i++) f.Add(t += 400000);   // the slowest 1%: 40 ms
        Check(f.Frames == 10000 && Near(f.Average, 10000 / 103.0, .1) && Near(f.Low1, 25, .2) && Near(f.WorstMs, 40, .01), "average, 1% low and longest frame");
        f.Break(); f.Add(t += 50000000); Check(Near(f.WorstMs, 40, .01), "alt-tab isn't a slow frame");
        f.Add(t += 30000000); Check(Near(f.WorstMs, 40, .01), "nor is a loading screen");
        Check(new FrameCounter().Average == 0 && new FrameCounter().Low1 == 0, "no frames");
    }

    static void Recording()
    {
        var r = new Recorder(); r.Begin(new Session { Game = "RustClient" });
        for (int i = 0; i < 100; i++) r.Tick(i >= 40 && i < 60 ? null : new StatValues { Fps = i < 40 ? 100 : 60, Cpu = .5, GpuTemp = 60 + i / 10 });
        Check(r.Now.Line.SequenceEqual(new[] { 100, 100, 100, 100, 0, 0, 60, 60, 60, 60 }) && r.Now.Temp == 69, "FPS over time, with a gap for alt-tab");
        Check(r.End(60) == null && r.Now == null, "very short sessions aren't kept");
        r.Begin(new Session()); for (int i = 0; i < 6 * 3600; i++) r.Tick(new StatValues { Fps = 90 }); var s = r.End(6 * 3600);
        Check(s.Line.Count <= History.MaxPoints && s.Line.All(v => v == 90) && Near(s.Line.Count * s.LineStep, 6 * 3600, s.LineStep * 2), "a long session stays small and still covers all of it");

        var c = New(); c.Runs.Changed += () => typeof(AppController).GetMethod("SyncRecorder", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(c, null);
        Front(c, "RustClient"); Check(c.Recorder.Now?.Game == "RustClient", "opening a game starts its notes");
        c.Settings.Record = false; c.SetRecord(false); Check(c.Recorder.Now == null, "and switching it off stops them");
        var x = new Session { W = 2560, H = 1440, Filter = "Grass", Boost = { "gamemode" } }; var y = new Session { W = 1440, H = 1080, Filter = "Grass", Boost = { "gamemode", "power" } };
        var d = Session.Differences(x, y, AppController.BoostName); Check(d.Count == 2 && d[0] == "Resolution: 2560 × 1440 → 1440 × 1080" && d[1] == "Full power: off → on", "what was different");
        var up = HistoryPage.Num("FPS", 110, 100, "", true, true); var hitch = HistoryPage.Num("Hitch", 30, 60, " ms", false, true); var same = HistoryPage.Num("FPS", 101, 100, "", true, true);
        Check(up.Good == 1 && up.Change == "▲ +10 (10%)" && hitch.Good == 1 && hitch.Change.EndsWith("better") && same.Good == 0 && same.Change == "about the same", "better, worse and just noise");
    }

    static void HistoryFile()
    {
        string f = Path.Combine(Path.GetTempPath(), "fv-" + Guid.NewGuid().ToString("N"), "history.json");
        try
        {
            var h = new History(f); for (int i = 0; i < History.Keep + 5; i++) h.All.Add(new Session { Game = "a", Start = i, Seconds = 300 });
            h.Add(new Session { Game = "RustClient", Start = 9999, Seconds = 600, Fps = 120.5, Line = { 1, 2 } });
            var g = new History(f); Check(g.All.Count == History.Keep && g.All.Last().Fps == 120.5 && g.All.Last().Line.Count == 2, "history is kept, newest last, with a limit");
            File.WriteAllText(f, "{broken"); Check(new History(f).All.Count == 0 && File.Exists(f + ".broken"), "a damaged file is set aside, not lost");
        }
        finally { try { Directory.Delete(Path.GetDirectoryName(f), true); } catch { } }
        Check(History.Time(90) == "1 min" && History.Time(3660) == "1 h 1 min", "times read well");
    }

    static void Quick()
    {
        var c = New(); c.Settings.Custom = new FilterValues();
        QuickMenu.StepFilter(c, 1); Check(c.OnScreen.Id == "builtin.winter" && c.FilterShowing, "right goes to the next filter");
        QuickMenu.StepFilter(c, -1); QuickMenu.StepFilter(c, -1); Check(!c.FilterShowing, "left past the first is off");
        QuickMenu.StepFilter(c, -1); Check(c.FilterShowing && c.OnScreen.Id == Presets.All.Last().Id, "and further left is the last one");
        var c2 = New(); c2.Runs.SetupFor("RustClient").Filter = "builtin.desert"; Front(c2, "RustClient"); QuickMenu.StepFilter(c2, 1);
        Check(c2.OnScreen.Id == "builtin.night" && c2.Runs.FilterPick == "builtin.night" && c2.Runs.Setup.Filter == "builtin.desert", "in a game with its own filter it steps from that one, and your pick wins until it closes");
        QuickMenu.StepCrosshair(c, 1); Check(c.Cross.OnScreen && c.Settings.Crosshair.From == c.Cross.Lineup()[0].id, "crosshair: first one"); QuickMenu.StepCrosshair(c, -1); Check(!c.Cross.OnScreen, "crosshair: off");
        Check(Near(QuickMenu.Snap(.62, 1), .65, 1e-9) && Near(QuickMenu.Snap(.62, -1), .6, 1e-9) && Near(QuickMenu.Snap(.65, 1), .7, 1e-9) && QuickMenu.Snap(1, 1) == 1 && QuickMenu.Snap(0, -1) == 0, "volume steps land on round numbers");
        var apps = new List<SoundApp> { new SoundApp { Program = "Spotify", Title = "Spotify", Volume = .5 }, new SoundApp { Program = "RustClient", Title = "Rust", Volume = 1 }, new SoundApp { System = true, Title = "Windows" } };
        var items = QuickMenu.ItemsFor(c, apps, new SoundApp { Volume = .4 }); Check(items.Count == 7 && items[5].Name == "Rust" && items[4].Level() == .4, "your game's volume comes first");
        c.Settings.Quick.Hide.Add("Apps"); c.Settings.Quick.Hide.Add("Crosshair"); Check(QuickMenu.ItemsFor(c, apps, null).Select(i => i.Name).SequenceEqual(new[] { "Filter", "Stats overlay", "Quiet others" }), "parts can be left out");
        using (var b = QuickMenu.Render(c, c.Settings.Quick, items, 2.4f, new float[3], new StatValues { Fps = 90 })) Check(b.Width > 300 && b.Height > 400, "it draws");
        Check(c.Settings.Quick.Key.SameAs(new Hotkey(Keys.F10)) && c.Settings.UsesKey(new Hotkey(Keys.F10)), "F10 by default, and it counts as taken");
        var s = new AppSettings(); s.ProfileKeys.Add(new ProfileKey { ProfileId = "builtin.night", Key = new Hotkey(Keys.F10) }); s.Sanitize(); Check(s.Quick.Key.IsEmpty, "unless you already use F10 for something");
    }
}
