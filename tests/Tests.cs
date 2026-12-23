using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using Vivid;

/// <summary>Logic tests that run anywhere (no display changes). Build with tests/run.sh.</summary>
public static class VividTests
{
    static int fails, passes;

    static void Check(bool ok, string what)
    {
        if (ok) passes++;
        else { fails++; Console.WriteLine("FAIL: " + what); }
    }

    static bool Near(double a, double b, double eps = 1e-4) => Math.Abs(a - b) <= eps;

    public static int Main()
    {
        Theme.Init(1f);
        MatrixTests();
        RampTests();
        FormatTests();
        StorageTests();
        LookTests();
        AutoTests();
        EditingStageTests();
        UpdateTests();
        BoostTests();
        CrosshairTests();
        BrandTests();
        HubTests.Run(Check);
        NewTests.Run(Check);
        Console.WriteLine($"{passes} passed, {fails} failed");
        return fails == 0 ? 0 : 1;
    }

    // Row-vector multiply exactly the way Windows applies MAGCOLOREFFECT.
    static double[] MagApply(float[] m, double r, double g, double b)
    {
        double[] v = { r, g, b, 1, 1 };
        var o = new double[5];
        for (int j = 0; j < 5; j++)
            for (int i = 0; i < 5; i++) o[j] += v[i] * m[i * 5 + j];
        return o;
    }

    static void MatrixTests()
    {
        var neutral = new FilterValues();
        var m = ColorMath.BuildMagMatrix(neutral);
        var id = ColorMath.Identity();
        bool same = true;
        for (int i = 0; i < 25; i++) if (Math.Abs(m[i] - id[i]) > 1e-6) same = false;
        Check(same, "neutral values give the identity matrix");

        var rnd = new Random(1);
        for (int t = 0; t < 300; t++)
        {
            var v = FilterValues.Make(rnd.NextDouble() - 0.5, 0.5 + rnd.NextDouble() * 1.5, rnd.NextDouble() * 3, rnd.NextDouble() * 360 - 180, 1);
            double r = rnd.NextDouble(), g = rnd.NextDouble(), b = rnd.NextDouble();
            var o = MagApply(ColorMath.BuildMagMatrix(v), r, g, b);
            ColorMath.ApplyToPixel(v, r, g, b, out double r2, out double g2, out double b2);
            bool ok = Near(ColorMath.Clamp01(o[0]), r2, 1e-4) && Near(ColorMath.Clamp01(o[1]), g2, 1e-4) && Near(ColorMath.Clamp01(o[2]), b2, 1e-4);
            if (!ok) { Check(false, $"matrix layout matches reference math (case {t})"); break; }
            if (t == 299) Check(true, "matrix layout matches reference math");
            Check(Near(o[3], 1, 1e-6), "alpha untouched");
        }

        // Saturation 0 -> grey, and grey stays grey for any saturation/hue.
        var grey = MagApply(ColorMath.BuildMagMatrix(FilterValues.Make(0, 1, 0, 0, 1)), 0.9, 0.2, 0.4);
        Check(Near(grey[0], grey[1]) && Near(grey[1], grey[2]), "saturation 0 makes grey");
        var g2v = MagApply(ColorMath.BuildMagMatrix(FilterValues.Make(0, 1, 2.5, 77, 1)), 0.5, 0.5, 0.5);
        Check(Near(g2v[0], 0.5) && Near(g2v[1], 0.5) && Near(g2v[2], 0.5), "neutral grey unaffected by saturation and hue");

        // Brightness is a pure offset, contrast pivots on mid grey.
        var br = MagApply(ColorMath.BuildMagMatrix(FilterValues.Make(0.1, 1, 1, 0, 1)), 0.3, 0.3, 0.3);
        Check(Near(br[0], 0.4), "brightness adds an offset");
        var ct = MagApply(ColorMath.BuildMagMatrix(FilterValues.Make(0, 2, 1, 0, 1)), 0.75, 0.5, 0.25);
        Check(Near(ct[0], 1.0) && Near(ct[1], 0.5) && Near(ct[2], 0.0), "contrast pivots around 0.5");

        // Hue 360 == identity, hue 120 rotates red toward green.
        var h360 = MagApply(ColorMath.BuildMagMatrix(FilterValues.Make(0, 1, 1, 180, 1)), 1, 0, 0);
        var h120 = MagApply(ColorMath.BuildMagMatrix(FilterValues.Make(0, 1, 1, 120, 1)), 1, 0, 0);
        Check(h120[1] > h120[0] && h120[1] > h120[2], "hue +120 turns red green-ish");
        Check(h360[0] < 0.5, "hue 180 moves red away from red");

        // Saturation raises chroma.
        var s1 = MagApply(ColorMath.BuildMagMatrix(FilterValues.Make(0, 1, 1.5, 0, 1)), 0.6, 0.4, 0.3);
        Check(s1[0] - s1[2] > 0.6 - 0.3, "saturation > 1 increases colour spread");
    }

    static void RampTests()
    {
        var neutral = new FilterValues();
        var ramp = ColorMath.BuildRamp(neutral, true, 1);
        var id = ColorMath.IdentityRamp();
        bool same = true;
        for (int i = 0; i < 768; i++) if (Math.Abs(ramp[i] - id[i]) > 1) same = false;
        Check(same, "neutral ramp is identity");
        Check(ColorMath.RampIsIdentity(neutral, true), "RampIsIdentity for neutral");
        Check(ColorMath.RampIsIdentity(FilterValues.Make(0.2, 1.5, 2, 30, 1), false), "matrix mode leaves ramp alone without night vision");
        Check(!ColorMath.RampIsIdentity(FilterValues.Make(0, 1, 1, 0, 1.5), false), "night vision needs the ramp");

        var nv = ColorMath.BuildRamp(FilterValues.Make(0, 1, 1, 0, 2.0), false, 1);
        Check(nv[0] == 0 && nv[255] == 65535, "night vision keeps black and white points");
        Check(nv[25] > id[25] * 2, "night vision lifts shadows");
        bool mono = true;
        var hard = ColorMath.BuildRamp(FilterValues.Make(0.5, 2, 1, 0, 3), true, 1);
        for (int c = 0; c < 3; c++) for (int i = 1; i < 256; i++) if (hard[c * 256 + i] < hard[c * 256 + i - 1]) mono = false;
        Check(mono, "ramps stay monotonic at extreme settings");
        var half = ColorMath.BuildRamp(FilterValues.Make(0, 1, 1, 0, 2.0), false, 0.5);
        Check(Math.Abs(half[25] - (id[25] + nv[25]) / 2) < 3, "strength blends toward identity");
    }

    static void FormatTests()
    {
        Check(ParamSpec.Brightness.Format(0.04) == "+0.04", "brightness format");
        Check(ParamSpec.Brightness.Format(-0.0001) == "0.00", "no negative zero");
        Check(ParamSpec.Brightness.Format(-0.1) == "-0.10", "negative brightness");
        Check(ParamSpec.Hue.Format(-6) == "-6°", "hue format");
        Check(ParamSpec.Contrast.Format(1.125) == "1.13", "rounding");
        Check(ParamSpec.TryParse("1,25", out double v) && Near(v, 1.25), "comma decimal");
        Check(ParamSpec.TryParse("+12°", out v) && Near(v, 12), "degree sign");
        Check(ParamSpec.TryParse("7 px", out v) && Near(v, 7), "px suffix");
        Check(ParamSpec.TryParse("80%", out v) && Near(v, 80), "percent");
        Check(!ParamSpec.TryParse("abc", out v), "garbage rejected");
        Check(new Hotkey(Keys.F8, Native.MOD_CONTROL | Native.MOD_SHIFT).ToString() == "Ctrl+Shift+F8", "hotkey text");
        Check(new Hotkey(Keys.D5).ToString() == "5", "digit key text");
        var fv = new FilterValues();
        fv.Set(FilterParam.Saturation, 99);
        Check(Near(fv.Saturation, 3), "values clamp to range");
    }

    static void StorageTests()
    {
        var s = new AppSettings();
        s.UserProfiles.Add(new Profile { Name = "Day \"quoted\"", Values = FilterValues.Make(0.05, 1.2, 1.4, -10, 1.3) });
        s.ProfileKeys.Add(new ProfileKey { ProfileId = s.UserProfiles[0].Id, Key = new Hotkey(Keys.F6, Native.MOD_ALT) });
        s.Engine = EngineMode.GammaRamp;
        s.NightSensitivity = 70;
        s.ColorVision = ColorVision.GreenWeak; s.Games.Add("cs2");
        s.Recovery.NvOriginalLevels = new List<int> { 3, 0 };
        s.NextProfileKey = new Hotkey();

        var json = Storage.Pretty(new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(s));
        var back = new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<AppSettings>(json);
        back.Sanitize();
        Check(back.UserProfiles.Count == 1 && back.UserProfiles[0].Name == "Day \"quoted\"", "profile name round trip (pretty JSON)");
        Check(Near(back.UserProfiles[0].Values.Hue, -10) && Near(back.UserProfiles[0].Values.NightVision, 1.3), "values round trip");
        Check(back.Engine == EngineMode.GammaRamp && back.NightSensitivity == 70 && back.ColorVision == ColorVision.GreenWeak && back.Games.Count == 2, "enums and auto settings round trip");
        Check(back.ProfileKeys.Count == 1 && back.ProfileKeys[0].Key.Mods == (int)Native.MOD_ALT, "profile keys round trip");
        Check(back.NextProfileKey.IsEmpty && !back.ToggleFiltersKey.IsEmpty, "cleared key stays cleared, others keep defaults");
        Check(back.Recovery.NvOriginalLevels != null && back.Recovery.NvOriginalLevels[0] == 3, "recovery state round trip");

        var partial = new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<AppSettings>("{\"FiltersOn\":false}");
        partial.Sanitize();
        Check(!partial.FiltersOn && !partial.AutoNight && partial.Games.Count == 1 && partial.ToggleFiltersKey.Key == (int)Keys.F8, "old/partial settings files get defaults");

        var old = new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<AppSettings>(
            "{\"FiltersOn\":true,\"Crosshair\":{\"Enabled\":true,\"Style\":4,\"AimOnly\":true},\"ToggleCrosshairKey\":{\"Key\":119,\"Mods\":2},\"SelectedProfileId\":\"builtin.winter\"}");
        old.Sanitize();
        Check(old.FiltersOn && old.SelectedProfileId == "builtin.winter" && !old.OnlyInGame, "1.3 settings with crosshair fields still load");

        var exported = Storage.ExportJson(s.UserProfiles);
        var imported = Storage.ImportJson(exported);
        Check(imported.Count == 1 && imported[0].Id != s.UserProfiles[0].Id && Near(imported[0].Values.Contrast, 1.2), "export/import file");
        var code = Storage.ToShareCode(s.UserProfiles[0]);
        var fromCode = Storage.FromShareCodeOrJson("  " + code + "\n");
        Check(code.StartsWith("VIVID1:") && fromCode.Count == 1 && Near(fromCode[0].Values.Saturation, 1.4), "share code round trip");
        var bare = Storage.ImportJson("{\"Brightness\":0.1,\"Saturation\":9}");
        Check(bare.Count == 1 && Near(bare[0].Values.Saturation, 3), "bare values import is clamped");
        var single = Storage.ImportJson("{\"Name\":\"X\",\"Values\":{\"Contrast\":1.5}}");
        Check(single.Count == 1 && single[0].Name == "X" && Near(single[0].Values.Contrast, 1.5) && Near(single[0].Values.Saturation, 1), "single profile import keeps defaults");
        Check(Storage.ImportJson("").Count == 0, "empty import");
    }

    /// <summary>Shadows, highlights, temperature, tint and colour vision.</summary>
    static void LookTests()
    {
        var all = (FilterParam[])Enum.GetValues(typeof(FilterParam));
        var rnd = new Random(7);

        // any slider position gives a curve Windows can take: rising, starting and ending inside the range
        bool rising = true, ends = true;
        foreach (int sh in new[] { -100, -50, 0, 60, 100 })
            foreach (int hi in new[] { -100, -40, 0, 70, 100 })
                foreach (double nv in new[] { 1.0, 1.85, 3.0 })
                {
                    var v = new FilterValues { Shadows = sh, Highlights = hi, NightVision = nv };
                    double last = -1;
                    for (int i = 0; i <= 255; i++) { double y = ColorMath.ToneCurve(i / 255.0, v); if (y < last - 1e-9) rising = false; last = y; }
                    if (!Near(ColorMath.ToneCurve(0, v), 0) || !Near(ColorMath.ToneCurve(1, v), 1)) ends = false;
                }
        Check(rising, "shadow and highlight curves never go down");
        Check(ends, "black stays black and white stays white");

        var lift = new FilterValues { Shadows = 100 };
        Check(ColorMath.ToneCurve(0.1, lift) > 0.2 && Math.Abs(ColorMath.ToneCurve(0.9, lift) - 0.9) < 0.01, "shadows lift the dark end only");
        var pull = new FilterValues { Highlights = -100 };
        Check(ColorMath.ToneCurve(0.85, pull) < 0.72 && Math.Abs(ColorMath.ToneCurve(0.1, pull) - 0.1) < 0.01, "highlights pull the bright end only");
        Check(!ColorMath.RampIsIdentity(lift, false) && ColorMath.RampIsIdentity(new FilterValues { Temperature = 40 }, false), "shadows need the curve, temperature doesn't in matrix mode");
        Check(!ColorMath.RampIsIdentity(new FilterValues { Temperature = 40 }, true), "temperature uses the curve in gamma mode");

        // temperature and tint keep greys equally bright
        foreach (var (t, n) in new[] { (100.0, 0.0), (-100.0, 0.0), (0.0, 100.0), (0.0, -100.0), (60.0, -30.0) })
        {
            var k = ColorMath.Balance(t, n);
            Check(Near(0.2126 * k[0] + 0.7152 * k[1] + 0.0722 * k[2], 1), $"temperature {t} tint {n} keeps brightness");
        }
        Check(ColorMath.Balance(80, 0)[0] > ColorMath.Balance(80, 0)[2] && ColorMath.Balance(-80, 0)[2] > ColorMath.Balance(-80, 0)[0], "warm is redder, cool is bluer");
        Check(ColorMath.Balance(0, 80)[1] < 1 && ColorMath.Balance(0, -80)[1] > 1, "tint goes from green to magenta");

        // gamma mode does the same to greys as matrix mode does
        var warm = new FilterValues { Temperature = 70, Tint = -20, Contrast = 1.1, Brightness = 0.02, Shadows = 30 };
        ColorMath.ApplyToPixel(warm, 0.4, 0.4, 0.4, out double wr, out double wg, out double wb);
        var ramp = ColorMath.BuildRamp(warm, true, 1);
        Check(Near(ramp[102] / 65535.0, wr, 0.002) && Near(ramp[256 + 102] / 65535.0, wg, 0.002) && Near(ramp[512 + 102] / 65535.0, wb, 0.002), "gamma mode matches matrix mode on greys");

        // the big preview is painted with the same maths as the screen
        using (var src = new Bitmap(64, 64))
        {
            var cols = new Color[64 * 64];
            for (int i = 0; i < cols.Length; i++) { cols[i] = Color.FromArgb(rnd.Next(256), rnd.Next(256), rnd.Next(256)); src.SetPixel(i % 64, i / 64, cols[i]); }
            var v = new FilterValues { Shadows = 40, Highlights = -35, Temperature = 25, Tint = 10, Contrast = 1.15, Saturation = 1.3, NightVision = 1.2 };
            var o = Scene.FilteredAt(src, v, 64, 64, 0);
            int worst = 0;
            for (int y = 8; y < 56; y++) for (int x = 8; x < 56; x++)
                {
                    var c = cols[y * 64 + x];
                    ColorMath.ApplyToPixel(v, c.R / 255.0, c.G / 255.0, c.B / 255.0, out double r, out double g, out double b);
                    var q = o.GetPixel(x, y);
                    worst = Math.Max(worst, Math.Max(Math.Abs(q.R - (int)Math.Round(r * 255)), Math.Max(Math.Abs(q.G - (int)Math.Round(g * 255)), Math.Abs(q.B - (int)Math.Round(b * 255)))));
                }
            Check(worst <= 3, $"preview matches the screen (worst difference {worst}/255)");
        }

        // colour vision: greys untouched, and red vs green become easier to tell apart for that person
        foreach (ColorVision mode in new[] { ColorVision.RedWeak, ColorVision.GreenWeak, ColorVision.BlueWeak })
        {
            var m = ColorMath.Daltonize(mode, 1);
            bool grey = true;
            for (int i = 0; i < 3; i++) if (!Near(m[i, 0] + m[i, 1] + m[i, 2], 1, 0.001)) grey = false;
            Check(grey, mode + " correction leaves greys alone");
            var pair = mode == ColorVision.BlueWeak ? (new[] { 0.35, 0.45, 0.80 }, new[] { 0.35, 0.62, 0.45 }) : (new[] { 0.62, 0.30, 0.20 }, new[] { 0.36, 0.44, 0.20 });
            double before = Seen(mode, null, pair.Item1, pair.Item2), after = Seen(mode, m, pair.Item1, pair.Item2);
            Check(after > before * 1.15, $"{mode} correction separates confusing colours ({before:F2} to {after:F2})");
        }
        ColorMath.SetAssist(ColorVision.GreenWeak, 1);
        var with = ColorMath.BuildMagMatrix(new FilterValues());
        ColorMath.SetAssist(ColorVision.Off, 1);
        var without = ColorMath.BuildMagMatrix(new FilterValues());
        Check(Math.Abs(with[1] - without[1]) > 0.05 && Near(without[0], 1) && Near(without[1], 0), "colour vision mode reaches the screen matrix and switches off again");

        // fades
        var a = new FilterValues(); var z = FilterValues.Make(0.2, 1.5, 2, 40, 2); z.Shadows = 80;
        var f = new Fade(); f.Start(a, z, 200, 1000, z, true);
        Check(f.At(1000, out bool d0).SameAs(a) && !d0, "a fade starts where it was");
        var midV = f.At(1100, out bool d1);
        Check(!d1 && Near(midV.Contrast, 1.25) && Near(midV.Shadows, 40), "halfway is halfway");
        Check(f.At(1200, out bool d2).SameAs(z) && d2, "and ends exactly on the new values");
        foreach (var p in all) Check(FilterValues.Lerp(a, z, 1).Get(p) == z.Get(p), "fade covers " + p);

        // settings and share codes carry the new sliders; files from before them still load
        var back = Storage.FromShareCodeOrJson(Storage.ToShareCode(new Profile { Name = "x", Values = warm }))[0].Values;
        Check(back.SameAs(warm), "share codes keep the new sliders");
        var old = Storage.ImportJson("{\"Name\":\"old\",\"Values\":{\"Brightness\":0.1,\"Contrast\":1.2,\"Saturation\":1,\"Hue\":0,\"NightVision\":1}}")[0].Values;
        Check(Near(old.Brightness, 0.1) && old.Shadows == 0 && old.Temperature == 0, "older profiles load with the new sliders neutral");
        Check(!new FilterValues { Tint = 5 }.IsNeutral && new FilterValues { Tint = 5 }.Key() != new FilterValues().Key(), "new sliders count as changes");
    }

    /// <summary>How different two colours look to someone with that colour vision (0 = the same).</summary>
    static double Seen(ColorVision mode, double[,] fix, double[] x, double[] y)
    {
        double[] Go(double[] c)
        {
            foreach (var m in new[] { fix, ColorMath.Simulate(mode) })
            {
                if (m == null) continue;
                var o = new double[3];
                for (int i = 0; i < 3; i++) o[i] = ColorMath.Clamp01(m[i, 0] * c[0] + m[i, 1] * c[1] + m[i, 2] * c[2]);
                c = o;
            }
            return c;
        }
        var p = Go(x); var q = Go(y);
        return Math.Sqrt((p[0] - q[0]) * (p[0] - q[0]) + (p[1] - q[1]) * (p[1] - q[1]) + (p[2] - q[2]) * (p[2] - q[2]));
    }

    /// <summary>Auto night mode and "only in game".</summary>
    static void AutoTests()
    {
        double t = 0;
        var n = new NightDetector();
        bool Run(double level, double seconds) { bool any = false; for (double e = t + seconds * 1000; t < e; t += 2000) any |= n.Feed(level, 50, t); return any; }

        Run(0.45, 20); Check(!n.IsNight, "daylight is day");
        Run(0.04, 2); Run(0.45, 4); Check(!n.IsNight, "a dark doorway doesn't switch it");
        Check(Run(0.04, 8) && n.IsNight, "real darkness does");
        Run(0.4, 2); Check(n.IsNight, "a flash of light doesn't switch it back");
        Run(0.12, 30); Check(n.IsNight, "between the two limits nothing changes");
        Run(double.NaN, 10); Check(n.IsNight, "loading screens are ignored");
        Check(Run(0.4, 8) && !n.IsNight, "morning switches back");
        Run(0.04, 8); n.Hold(); Run(0.04, 60); Check(!n.IsNight, "after you pick a profile yourself it stays out of the way");
        Run(0.4, 8); Run(0.04, 8); Check(n.IsNight, "until it has been light again");
        n.Resume(); Check(n.IsNight, "alt-tab keeps night");
        for (int s = 0; s <= 100; s += 10) Check(NightDetector.LightAbove(s) > NightDetector.DarkBelow(s) * 1.4, "gap between dark and light at " + s);
        Check(NightDetector.DarkBelow(80) > NightDetector.DarkBelow(20), "higher sensitivity switches earlier");

        byte[] Px(int count, Func<int, byte> f) { var b = new byte[count * 4]; for (int i = 0; i < count; i++) b[i * 4] = b[i * 4 + 1] = b[i * 4 + 2] = f(i); return b; }
        Check(Near(ScreenSampler.Brightness(Px(3000, i => (byte)(i % 10 < 8 ? 12 + i % 5 : 240)), 3000), 14 / 255.0, 0.02), "a torch in the dark still reads as dark");
        Check(ScreenSampler.Brightness(Px(3000, i => (byte)(120 + i % 40)), 3000) > 0.45, "daylight reads as light");
        Check(double.IsNaN(ScreenSampler.Brightness(Px(3000, i => 0), 3000)), "a black screen isn't night");

        Check(GameWatch.CleanName(@"""C:\Games\Rust\RustClient.exe""") == "RustClient" && GameWatch.CleanName("cs2") == "cs2", "program names are cleaned up");
        Check(GameWatch.Matches(new[] { "RustClient" }, "rustclient") && !GameWatch.Matches(new[] { "RustClient" }, "") && !GameWatch.Matches(new[] { "RustClient" }, "chrome"), "games match by name");

        // the controller: which profile is on screen
        var st = new AppSettings(); st.Sanitize(); st.SelectedProfileId = "builtin.summer";
        var c = new AppController(st);
        c.Engine.Init(st, null);
        void Front(string p) => typeof(GameWatch).GetProperty("Front").GetSetMethod(true).Invoke(c.Games, new object[] { p });
        void Dark() { for (int i = 0; i < 4; i++) c.Night.Feed(0.03, 50, i * 2000); }
        Front("chrome");
        Check(!c.Waiting && c.OnScreen.Id == "builtin.summer", "everything off: your profile, everywhere");
        c.SetOnlyInGame(true); Check(c.Waiting && c.StatusLine == "Waiting for Rust", "only in game waits on the desktop");
        Front("RustClient"); Check(!c.Waiting, "and starts in Rust");
        c.SetAutoNight(true); Dark();
        Check(c.NightOnScreen && c.OnScreen.Id == "builtin.night" && st.SelectedProfileId == "builtin.summer", "night shows the night profile and keeps your pick");
        Front("chrome"); Check(!c.NightOnScreen, "alt-tab goes back to normal");
        Front("RustClient"); Check(c.NightOnScreen, "and night is still on when you return");
        c.Select(c.Find("builtin.desert"), fromHotkey: true);
        Check(c.OnScreen.Id == "builtin.desert" && !c.NightOnScreen, "a hotkey beats auto night mode");
        c.SetAutoNight(false); Dark(); Check(!c.NightOnScreen, "off means off");
        c.AddGame(@"D:\x\cs2.exe"); c.AddGame("CS2"); Check(st.Games.Count == 2, "a game is only listed once");
        c.RemoveGame("rustclient"); Check(!c.GameInFront && st.Games.Count == 1, "removed games stop counting");
        var mine = c.SaveAsProfile("Dusk"); c.SetNightProfile(mine.Id); c.Delete(mine);
        Check(st.NightProfileId == "builtin.night", "deleting the night profile falls back to Night Vision");

        // settings from versions with the black holo still load
        var js = new System.Web.Script.Serialization.JavaScriptSerializer();
        var o17 = js.Deserialize<AppSettings>("{\"Version\":2,\"SelectedProfileId\":\"builtin.winter\",\"ToggleHoloKey\":{\"Key\":119,\"Mods\":2},\"Holo\":{\"Enabled\":true,\"Tolerance\":45}}");
        o17.Sanitize();
        Check(o17.SelectedProfileId == "builtin.winter" && o17.Games.Contains("RustClient") && !o17.OnlyInGame && !o17.AutoNight, "1.7 settings load, new automatic features start off");
        o17.Games = null; o17.NightProfileId = "gone"; o17.Sanitize();
        Check(o17.Games != null && o17.NightProfileId == "builtin.night", "broken auto settings are repaired");
    }

    static void EditingStageTests()
    {
        var s = new AppSettings();
        s.Sanitize();
        Check(!s.AutoApply, "new installs preview changes before applying");
        var old = new AppSettings { Version = 1, AutoApply = true };
        old.Sanitize();
        Check(!old.AutoApply && old.Version == 2, "older settings switch to the editing stage once");

        s.SelectedProfileId = "builtin.summer";
        s.FiltersOn = true;
        var ctl = new AppController(s);
        ctl.Engine.Init(s, null); // preview mode on non-Windows: no display changes
        var grass = ctl.Find("builtin.summer");
        var winter = ctl.Find("builtin.winter");
        var customBefore = s.Custom.Clone();

        ctl.Select(winter);
        Check(s.SelectedProfileId == "builtin.summer", "picking a preset doesn't change what's applied");
        Check(ctl.Editing && ctl.EditSelected == winter, "picked preset shows in the editor");
        Check(ctl.CurrentValues.SameAs(winter.Values) && ctl.AppliedValues.SameAs(grass.Values), "sliders show the pick, screen keeps Grass");

        ctl.SetValue(FilterParam.Saturation, 2.0);
        Check(ctl.EditSelected.Id == Presets.CustomId && ctl.EditName == "Winter · edited", "editing a preset becomes Custom: " + ctl.EditName);
        Check(Near(winter.Values.Saturation, 1.15), "the Winter preset itself is untouched");
        Check(s.Custom.SameAs(customBefore), "saved Custom values are untouched until Apply");
        Check(ctl.StatusLine == "Only in the preview", "status says preview only: " + ctl.StatusLine);

        ctl.Discard();
        Check(!ctl.Editing && ctl.CurrentValues.SameAs(grass.Values) && ctl.EditSelected == grass, "Discard goes back to what's on screen");

        ctl.Select(winter);
        ctl.SetValue(FilterParam.Hue, 12);
        s.FiltersOn = false;
        ctl.Commit();
        Check(!ctl.Editing && s.SelectedProfileId == Presets.CustomId && Near(s.Custom.Hue, 12) && Near(s.Custom.Contrast, 1.22), "Apply stores the edited preset as Custom");
        Check(s.FiltersOn, "Apply turns filters on");

        // selecting the applied profile again with no edits leaves nothing pending
        ctl.Select(ctl.Find(Presets.CustomId));
        Check(!ctl.Editing, "re-picking what's on screen isn't an edit");

        // nudging a value back to where it was clears the stage
        ctl.SetValue(FilterParam.Brightness, s.Custom.Brightness + 0.1);
        Check(ctl.Editing, "a slider move is pending");
        ctl.SetValue(FilterParam.Brightness, s.Custom.Brightness);
        Check(!ctl.Editing, "moving it back clears it");

        // user profiles: Apply writes into the profile, Discard leaves it
        var mine = new Profile { Name = "Mine", Values = FilterValues.Make(0, 1, 1.4, 0, 1) };
        s.UserProfiles.Add(mine);
        ctl.Select(mine);
        ctl.SetValue(FilterParam.Saturation, 1.9);
        Check(Near(mine.Values.Saturation, 1.4) && ctl.EditSelected == mine, "editing your profile waits for Apply");
        ctl.Commit();
        Check(Near(mine.Values.Saturation, 1.9) && s.SelectedProfileId == mine.Id, "Apply saves into your profile");

        // Save as profile saves the draft and applies it
        ctl.Select(grass);
        ctl.SetValue(FilterParam.NightVision, 1.5);
        var saved = ctl.SaveAsProfile("Grass night");
        Check(!ctl.Editing && s.SelectedProfileId == saved.Id && Near(saved.Values.NightVision, 1.5), "Save as profile applies the preview");

        // instant mode skips the stage
        ctl.SetAutoApply(true);
        ctl.Select(winter);
        Check(!ctl.Editing && s.SelectedProfileId == winter.Id, "Apply instantly puts picks straight on screen");
        ctl.SetValue(FilterParam.Contrast, 1.3);
        Check(!ctl.Editing && s.SelectedProfileId == Presets.CustomId && Near(s.Custom.Contrast, 1.3), "Apply instantly puts slider moves straight on screen");

        // turning instant on with edits waiting applies them
        ctl.SetAutoApply(false);
        ctl.Select(grass);
        ctl.SetAutoApply(true);
        Check(!ctl.Editing && s.SelectedProfileId == grass.Id, "switching on Apply instantly applies what's waiting");
        ctl.SetAutoApply(false);

        // hotkeys (tray menu) bypass the stage
        ctl.Select(winter);
        ctl.Select(ctl.Find("builtin.night"), fromHotkey: true);
        Check(!ctl.Editing && s.SelectedProfileId == "builtin.night", "hotkeys and the tray apply directly");

        // deleting the profile you're editing keeps the edits as Custom
        ctl.Select(mine);
        ctl.SetValue(FilterParam.Hue, -20);
        ctl.Delete(mine);
        Check(ctl.Editing && ctl.EditSelected.Id == Presets.CustomId && Near(ctl.CurrentValues.Hue, -20), "deleting the profile being edited keeps the edits");
        ctl.Discard();
    }

    static void UpdateTests()
    {
        Check(Updater.TryParseVersion("v1.4.0", out var a) && a == new Version(1, 4, 0), "v1.4.0 parses");
        Check(Updater.TryParseVersion("1.4", out var b) && b == new Version(1, 4, 0), "1.4 parses as 1.4.0");
        Check(Updater.TryParseVersion("v2.0.1-beta", out var c) && c == new Version(2, 0, 1), "pre-release suffix ignored");
        Check(!Updater.TryParseVersion("latest", out _), "non-version tags rejected");
        Check(Updater.TryParseVersion("v" + AppInfo.Version, out var cur) && cur == Updater.Current, "current version round-trips");
        Check(new Version(1, 3, 10) > new Version(1, 3, 9), "versions compare numerically");
        Check(System.Reflection.Assembly.GetAssembly(typeof(Updater)).GetName().Version.ToString(3) == AppInfo.Version, "exe version matches AppInfo");
        // Vibrant is gone and anyone who had it falls back to Custom
        var s = new AppSettings { SelectedProfileId = "builtin.vivid" };
        s.ProfileKeys.Add(new ProfileKey { ProfileId = "builtin.vivid", Key = new Hotkey(Keys.F6) });
        s.Sanitize();
        Check(s.SelectedProfileId == "custom" && s.ProfileKeys.Count == 0, "removed preset falls back to Custom");
        Check(!Presets.All.Exists(p => p.Name == "Vibrant"), "Vibrant preset removed");
    }

    static void BoostTests()
    {
        const string GB = @"Software\Microsoft\GameBar\AutoGameModeEnabled", DVR = @"System\GameConfigStore\GameDVR_Enabled",
            CAP = @"Software\Microsoft\Windows\CurrentVersion\GameDVR\AppCaptureEnabled", TR = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize\EnableTransparency";
        Tweak T(string id) => Array.Find(Booster.Tweaks, t => t.Id == id);

        // on a fresh PC: boost, then undo puts everything back exactly, including values that weren't there
        var s = new AppSettings(); s.Sanitize();
        var sys = new PretendSystem();
        sys.Values[DVR] = 1;
        var before = new Dictionary<string, int>(sys.Values);
        int saves = 0;
        var b = new Booster(s, sys, () => saves++);
        Check(b.Total == 8 && b.Done == 1, "Game Mode counts as on by default");
        Check(!b.CanUndo, "nothing to undo at first");
        Check(b.BoostAll() && b.Done == b.Total, "boost sets everything recommended");
        Check(sys.Values[DVR] == 0 && sys.Values[CAP] == 0 && sys.Values[TR] == 0, "boost writes the Windows settings");
        Check(!sys.Values.ContainsKey(GB), "a setting that's already right isn't touched");
        Check(sys.Mouse[2] == 1, "boost leaves mouse acceleration to you");
        Check(saves > 0 && b.CanUndo, "old values are saved");
        Check(b.UndoAll() && !b.CanUndo, "undo works");
        Check(sys.Values.Count == before.Count && sys.Values[DVR] == 1, "undo restores exactly what was there");

        // the saved values survive the settings file
        b.Set(T("mouse"), true);
        Check(sys.Mouse[0] == 0 && sys.Mouse[1] == 0 && sys.Mouse[2] == 0, "mouse acceleration off");
        var js = new System.Web.Script.Serialization.JavaScriptSerializer();
        var s2 = js.Deserialize<AppSettings>(js.Serialize(s)); s2.Sanitize();
        Check(new Booster(s2, sys, null).UndoAll() && sys.Mouse[0] == 6 && sys.Mouse[1] == 10 && sys.Mouse[2] == 1, "undo works after a restart");
        var old = js.Deserialize<AppSettings>("{\"Version\":2,\"BoostSaved\":null}"); old.Sanitize();
        Check(old.BoostSaved != null && !old.BoostPower, "older settings files load");

        // turning off something that was on before the app touched it
        b = new Booster(s = new AppSettings(), sys = new PretendSystem(), null);
        Check(b.Set(T("gamemode"), false) && sys.Values[GB] == 0, "Game Mode can be turned off");
        Check(b.Set(T("gamemode"), true) && sys.Values[GB] == 1, "and on again");
        sys.Values[TR] = 0;
        Check(b.IsOn(T("transparency")) && b.Set(T("transparency"), false) && sys.Values[TR] == 1, "off goes to the Windows default when it was already on");

        // blocked by a policy
        b = new Booster(s = new AppSettings(), sys = new PretendSystem { ReadOnly = true }, null);
        Check(!b.Set(T("recording"), true) && !b.IsOn(T("recording")), "a blocked change is reported");

        // power plan
        b = new Booster(s = new AppSettings(), sys = new PretendSystem(), null);
        b.RaisePower();
        Check(sys.PowerPlan == Booster.Balanced, "power stays put when it's off");
        s.BoostPower = true;
        b.RaisePower();
        Check(sys.PowerPlan == Booster.HighPerformance && b.PowerIsUp, "full power in game");
        var crashed = new Booster(s, sys, null);
        crashed.RestorePower();
        Check(sys.PowerPlan == Booster.Balanced && !b.PowerIsUp, "the next start puts the plan back after a crash");
        b.RaisePower(); sys.PowerPlan = Booster.PowerSaver; b.RestorePower();
        Check(sys.PowerPlan == Booster.PowerSaver, "a plan you pick yourself stays");
        var ultimate = Guid.NewGuid(); sys.PowerPlan = ultimate; b.RaisePower();
        Check(sys.PowerPlan == ultimate && !b.PowerIsUp, "your own plan isn't replaced");
        sys.PowerPlan = Booster.Balanced; sys.OnBattery = true; b.RaisePower();
        Check(sys.PowerPlan == Booster.Balanced, "not on battery");
        Check(Booster.TwoSpeedX3D("AMD Ryzen 9 7950X3D 16-Core Processor") && Booster.TwoSpeedX3D("AMD Ryzen 9 9900X3D 12-Core Processor"), "two-speed X3D chips are found");
        Check(!Booster.TwoSpeedX3D("AMD Ryzen 7 7800X3D 8-Core Processor") && !Booster.TwoSpeedX3D("AMD Ryzen 9 7950X 16-Core Processor") && !Booster.TwoSpeedX3D("Intel(R) Core(TM) i9-14900K"), "other chips aren't");
        b = new Booster(new AppSettings(), sys = new PretendSystem { Processor = "AMD Ryzen 9 7950X3D 16-Core Processor" }, null);
        Check(b.PowerBlocked != null && b.BoostAll() && b.Done == b.Total && b.Total == 7, "boost skips full power on those");
        sys = new PretendSystem(); sys.Plans.Remove(Booster.HighPerformance);
        Check(new Booster(new AppSettings(), sys, null).PowerBlocked != null, "no High performance plan is explained");

        // refresh rate
        b = new Booster(s = new AppSettings(), sys = new PretendSystem(), null);
        sys.Screens.Add(new DisplayRate { Device = "A", Hz = 60, MaxHz = 144 });
        Check(sys.Displays()[0].CanGoFaster && !new DisplayRate { Hz = 143, MaxHz = 144 }.CanGoFaster, "slower than it could be");
        Check(b.TryFastest(sys.Displays()[0]) && sys.Screens[0].Hz == 144, "tries the fastest rate");
        b.RevertHz();
        Check(sys.Screens[0].Hz == 60 && !b.CanUndo, "goes back without an answer");
        b.TryFastest(sys.Displays()[0]);
        Check(b.KeepHz() && sys.SavedHz["A"] == 144 && b.CanUndo, "keeps it when you say so");
        Check(b.UndoAll() && sys.Screens[0].Hz == 60, "undo covers the refresh rate");

        // open programs
        var apps = new List<OpenApp> { new OpenApp { Name = "RustClient", Bytes = 9 }, new OpenApp { Name = "explorer", Bytes = 8 }, new OpenApp { Name = "Vivid", Bytes = 7 },
            new OpenApp { Name = "chrome", Bytes = 2 }, new OpenApp { Name = "Discord", Bytes = 3 }, new OpenApp { Name = "EasyAntiCheat", Bytes = 5 } };
        var close = BoostPage.Closable(apps, new[] { "RustClient" }, "vivid");
        Check(close.Count == 2 && close[0].Name == "Discord" && close[1].Name == "chrome", "never offers the game, the anti-cheat, Windows or itself");

        // temp files
        string dir = Path.Combine(Path.GetTempPath(), "vivid-temp-test-" + Guid.NewGuid().ToString("N")), outside = dir + "-outside";
        Directory.CreateDirectory(Path.Combine(dir, "sub")); Directory.CreateDirectory(outside);
        void Put(string p) => File.WriteAllBytes(p, new byte[1000]);
        Put(Path.Combine(dir, "a.tmp")); Put(Path.Combine(dir, "sub", "b.tmp")); Put(Path.Combine(outside, "keep.txt"));
        bool linked = false;
        try { using (var p = System.Diagnostics.Process.Start("ln", "-s \"" + outside + "\" \"" + Path.Combine(dir, "link") + "\"")) { p.WaitForExit(); linked = p.ExitCode == 0; } } catch { }
        Check(TempFiles.Run(dir, true, DateTime.UtcNow) == 0 && File.Exists(Path.Combine(dir, "a.tmp")), "new temp files are kept");
        var later = DateTime.UtcNow.AddDays(8);
        Check(TempFiles.Run(dir, false, later) == 2000 && File.Exists(Path.Combine(dir, "a.tmp")), "looking doesn't delete");
        Check(TempFiles.Run(dir, true, later) == 2000 && !File.Exists(Path.Combine(dir, "a.tmp")) && !Directory.Exists(Path.Combine(dir, "sub")), "old temp files go");
        Check(linked && File.Exists(Path.Combine(outside, "keep.txt")), "links to other folders aren't followed");
        Check(Directory.Exists(dir), "the temp folder itself stays");
        if (linked) File.Delete(Path.Combine(dir, "link"));
        Directory.Delete(dir); Directory.Delete(outside, true);
        Check(TempFiles.Size(1536L << 20) == "1.5 GB" && TempFiles.Size(5L << 20) == "5 MB" && TempFiles.Size(0) == "0 KB", "sizes read well");
    }

    static void CrosshairTests()
    {
        // the catalog is Fjord Sight's, down to the ids and share codes
        var all = SightCatalog.All;
        Check(all.Count == 13463 && SightCatalog.Categories.Length == 18, "all of Fjord Sight's crosshairs are built in");
        Check(all[0].Id == "p001" && all[0].Name == "Standard Issue" && all[0].Sight.SameAs(new Sight()), "the first one is the default design");
        Check(SightCatalog.Find("p100").Sight.ToCode("Prismatic") == "XHS1-eyJuIjoiUHJpc21hdGljIiwiYyI6eyJjb2xvciI6IiNmZjMzNDciLCJkb3QiOnsib24iOnRydWUsImNvbG9yIjoiI2ZmZTYwMCJ9LCJyaW5nIjp7Im9uIjp0cnVlLCJyYWRpdXMiOjEzLCJzZWdtZW50cyI6NCwiZ2FwIjo0MCwiY29sb3IiOiIjMDBlNWZmIn0sImV4dHJhIjp7InR5cGUiOiJicmFja2V0cyIsInNpemUiOjMsImNvbG9yIjoiI2ZmM2RmMiJ9LCJhbmltIjp7InR5cGUiOiJyZ2IiLCJzcGVlZCI6MC4zNX19fQ", "share codes match Fjord Sight's");
        int bad = 0;
        foreach (var p in all) if (!Sight.TryCode(p.Sight.ToCode(p.Name), out var s, out var n) || !s.SameAs(p.Sight) || n != p.Name || p.Animated != (s.Anim != SightAnim.None) || p.Sight.IsEmpty) bad++;
        Check(bad == 0, "every crosshair survives a share code");
        Check(!Sight.TryCode("XHS1-!!", out _, out _) && !Sight.TryCode("hello", out _, out _) && !Sight.TryCode(null, out _, out _) && !Sight.TryCode("XHS1-AAAA", out _, out _), "bad codes are refused");
        Check(Sight.TryCode(new Sight().ToCode("Quote \" and \\ and é"), out _, out var q) && q == "Quote \" and \\ and é", "odd names survive a share code");
        var clamp = new Sight(); clamp[SF.LinesLen] = 999; clamp[SF.Opacity] = double.NaN; clamp[SF.RingSegments] = 3.6;
        Check(clamp[SF.LinesLen] == 60 && clamp[SF.Opacity] == 1 && clamp[SF.RingSegments] == 4, "values are kept in range");

        // drawing: exact pixels, symmetric, in the middle
        using (var b = SightDraw.Render(new Sight(), 1))
        {
            int w = b.Width, c = w / 2;
            Color g = Color.FromArgb(255, 0x3d, 0xff, 0x7a);
            Check(b.GetPixel(c, c - 5).ToArgb() == g.ToArgb() && b.GetPixel(c - 1, c - 5).ToArgb() == g.ToArgb() && b.GetPixel(c, c - 11).ToArgb() == g.ToArgb(), "lines are solid");
            Check(b.GetPixel(c - 2, c - 5).ToArgb() == Color.Black.ToArgb() && b.GetPixel(c, c - 12).ToArgb() == Color.Black.ToArgb() && b.GetPixel(c, c - 13).A == 0 && b.GetPixel(c, c).A == 0, "the outline is one pixel and the middle is clear");
            bool even = true;
            for (int y = 0; y < w; y++) for (int x = 0; x < w; x++) if (b.GetPixel(x, y) != b.GetPixel(w - 1 - x, y) || b.GetPixel(x, y) != b.GetPixel(y, x)) even = false;
            Check(even, "a cross is the same on every side");
        }
        using (var b = SightDraw.Render(new Sight().With(SF.LinesThick, 1), 1)) Check(b.Width % 2 == 1 && b.GetPixel(b.Width / 2, b.Width / 2 - 6).A == 255, "a 1 px line sits on the middle pixel");
        foreach (SightAnim a in Enum.GetValues(typeof(SightAnim)))
            using (var f = SightDraw.Prepare(new Sight().With(SF.AnimType, (int)a).With(SF.AnimSpeed, 2), 1))
                Check(f.Frames.Length == (a == SightAnim.None ? 1 : 15) && f.Frames[0].GetPixel(f.Size / 2, f.Size / 2 - 6).A > 200, a + " plays");
        using (var f = SightDraw.Prepare(new Sight().With(SF.AnimType, (int)SightAnim.Rgb), 1)) Check(f.Frames[f.Frames.Length / 2].GetPixel(f.Size / 2, f.Size / 2 - 6).G < 200, "RGB changes the color");
        Check(SightDraw.Prepare(new Sight().With(SF.AnimType, 1), 1, () => true) == null, "a cancelled animation stops");
        Check(SightOverlay.Place(new Rectangle(0, 0, 2560, 1440), 26, 0, 0) == new Point(1267, 707) && SightOverlay.Place(new Rectangle(-1920, 0, 1920, 1080), 26, 5, -3) == new Point(-968, 524), "it sits in the middle of its monitor");

        // picking, saving, next and previous
        var st = new AppSettings(); st.Sanitize();
        var ctl = new AppController(st); var x1 = ctl.Cross;
        Check(!x1.OnScreen && !st.Crosshair.On, "no crosshair until you pick one");
        x1.Use(all[4].Sight, all[4].Name, all[4].Id);
        Check(x1.OnScreen && x1.Current.SameAs(all[4].Sight), "picking one puts it on screen");
        x1.Step(1); Check(st.Crosshair.From == "p006", "next goes through the hand-made ones when you have none");
        x1.ToggleSaved(all[8]); x1.ToggleSaved(all[9]);
        var made = x1.AddMade(new Sight().With(SF.LinesLen, 20), "  Mine  ");
        Check(made.Name == "Mine" && x1.Lineup().Count == 3 && x1.Lineup()[0].id == made.Id, "yours come first");
        Check(x1.Step(1) == "Mine" && st.Crosshair.From == made.Id, "next goes through yours once you have some");
        x1.Update(made, new Sight().With(SF.LinesLen, 9), "Mine 2");
        Check(x1.Current[SF.LinesLen] == 9 && st.Crosshair.Name == "Mine 2", "editing the one on screen updates it");
        x1.ToggleSaved(all[8]); Check(!x1.IsSaved(all[8].Id) && x1.IsSaved(all[9].Id), "unsaving takes one out");
        x1.Set(c => c.OnlyInGame = true);
        Check(!x1.OnScreen, "only in game hides it on the desktop");
        typeof(GameWatch).GetProperty("Front").GetSetMethod(true).Invoke(ctl.Games, new object[] { "RustClient" });
        Check(x1.OnScreen, "and shows it in game");
        var js = new System.Web.Script.Serialization.JavaScriptSerializer();
        var back = js.Deserialize<AppSettings>(js.Serialize(st)); back.Sanitize();
        Check(back.Crosshair.Library.Count == st.Crosshair.Library.Count && back.Crosshair.Data == st.Crosshair.Data && back.Crosshair.ToggleKey.ToString() == "Ctrl+Alt+X", "crosshairs survive the settings file");
        ctl.SetGlobalKey("next", new Hotkey(Keys.X, Native.MOD_CONTROL | Native.MOD_ALT));
        Check(st.Crosshair.ToggleKey.IsEmpty, "one key does one thing");
        int before = st.Crosshair.Library.Count;
        Check(x1.Import(all[50].Sight.ToCode("A") + "\n" + all[51].Sight.ToCode("B")) == 2 && x1.Import(all[50].Sight.ToCode("A")) == 0 && st.Crosshair.Library.Count == before + 2, "importing codes, without doubles");

        // moving in from Fjord Sight
        string dir = Path.Combine(Path.GetTempPath(), "vivid-sight-" + Guid.NewGuid().ToString("N")), fs = Path.Combine(dir, "Fjord Sight");
        var s0 = new AppSettings(); s0.Sanitize();
        Check(OldFjordSight.Import(s0, dir, 1) == -1 && !s0.Crosshair.Picked, "nothing to bring over is fine");
        Directory.CreateDirectory(fs);
        File.WriteAllText(Path.Combine(fs, "library.json"), "[{\"id\":\"abc\",\"kind\":\"created\",\"name\":\"My AK\",\"cfg\":{\"color\":\"#FF0000\",\"lines\":{\"len\":9.5,\"top\":false}},\"presetId\":null,\"created\":1762900000000,\"updated\":1762900000001},{\"id\":\"def\",\"kind\":\"saved\",\"name\":\"Tight Cross\",\"cfg\":{\"color\":\"#00e5ff\"},\"presetId\":\"p002\",\"created\":5,\"updated\":5},{\"broken\":1}]");
        File.WriteAllText(Path.Combine(fs, "settings.json"), "{\"equipped\":{\"name\":\"My AK\",\"cfg\":{\"color\":\"#ff0000\"},\"ref\":{\"kind\":\"item\",\"id\":\"abc\"}},\"overlay\":{\"visible\":true,\"offsetX\":3,\"offsetY\":-7,\"scale\":1.5,\"match\":true},\"hotkeys\":{\"toggle\":\"F6\",\"next\":\"F9\",\"prev\":\"\"}}");
        Check(OldFjordSight.Import(s0, dir, 1) == 2, "library comes over");
        var cs = s0.Crosshair; var ak = cs.Library.Find(x => x.Id == "abc");
        Check(ak.Made && ak.Name == "My AK" && ak.Sight[SF.Color] == 0xff0000 && ak.Sight[SF.LinesLen] == 9.5 && !ak.Sight.Is(SF.LinesTop) && ak.Created == 1762900000000, "a crosshair you made keeps its design");
        Check(!cs.Library.Find(x => x.Id == "def").Made && cs.Library.Find(x => x.Id == "def").PresetId == "p002", "a saved one stays saved");
        Check(cs.On && cs.Picked && cs.From == "abc" && cs.X == 3 && cs.Y == -7 && cs.Size == 1.5, "the one in use, its size and place come over");
        Check(cs.ToggleKey.ToString() == "F6" && cs.NextKey.IsEmpty && cs.PrevKey.IsEmpty, "keys come over, unless the app uses them");
        Check(OldFjordSight.Import(s0, dir, 1) == 0 && cs.Library.Count == 2, "importing twice adds nothing");
        File.WriteAllText(Path.Combine(fs, "library.json"), "{oops");
        Check(OldFjordSight.Import(new AppSettings(), dir, 1) == 0, "a broken file doesn't stop it");
        Directory.Delete(dir, true);
        Check(OldFjordSight.ParseKey("Control+Alt+X").ToString() == "Ctrl+Alt+X" && OldFjordSight.ParseKey("Shift+1").ToString() == "Shift+1" && OldFjordSight.ParseKey("num5").Key == (int)Keys.NumPad5 && OldFjordSight.ParseKey("Alt+Bogus9x") == null, "Fjord Sight's key names are understood");
        for (int i = 0; i < 200; i++) if (CrosshairPage.RandomSight(new Random(i)).IsEmpty) { Check(false, "random crosshair " + i + " is empty"); break; }
        ctl.Dispose();
    }

    static void BrandTests()
    {
        Check(AppInfo.Name == "Batware", "app is called Batware");
        foreach (var f in Directory.GetFiles("src", "*.cs"))
            foreach (var line in File.ReadAllLines(f))
                if (line.IndexOf("fjord", StringComparison.OrdinalIgnoreCase) >= 0 && !System.Text.RegularExpressions.Regex.IsMatch(line, "Fjord ?Sight|FJORD1|\\.fjord|FjordVision\"", System.Text.RegularExpressions.RegexOptions.IgnoreCase)) Check(false, "old name left in " + f + ": " + line.Trim());
        var mark = Theme.Mark;
        Check(mark != null && mark.Width >= 128 && mark.Width == mark.Height, "logo is built in");
        if (mark != null)
        {
            Check(mark.GetPixel(0, 0).A == 0, "logo is see-through around the edges");
            var mid = mark.GetPixel(mark.Width / 2, mark.Height / 2);
            Check(mid.A == 255, "badge is solid in the middle");
        }
        var tray = Program.TrayIcon;
        Check(tray != null && tray.Width == SystemInformation.SmallIconSize.Width, "tray icon comes from the icon's own small art");
        Check(Program.AppIcon != null, "window icon loads");
        using (var bmp = new Bitmap(64, 64))
        {
            using (var g = Graphics.FromImage(bmp)) { g.Clear(Theme.Bg); Theme.DrawLogo(g, new RectangleF(16, 16, 32, 32)); }
            var c = bmp.GetPixel(32, 34);
            Check(c != Theme.Bg, "logo draws");
        }
        // the updater still looks for the pre-rebrand names, so 1.3/1.4 copies can update to this
        string updater = File.ReadAllText("src/Updater.cs");
        Check(updater.Contains("\"Vivid.exe\"") && updater.Contains("name.Name, \"Vivid\""), "updater keeps the Vivid.exe asset and assembly name");
        string build = File.ReadAllText("build.sh");
        Check(build.Contains("-out:bin/Vivid.exe"), "build still produces Vivid.exe");
        string ci = File.ReadAllText(".github/workflows/release.yml");
        Check(ci.Contains("bin/Vivid.exe") && ci.Contains("Batware.exe") && ci.Contains("Batware-Setup.exe"), "release ships Vivid.exe for updates, and Batware.exe and the installer for new downloads");
    }
}
