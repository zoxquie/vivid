using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using Vivid;

/// <summary>The library, the controller and the aim tools.</summary>
static class PlayTests
{
    static Action<bool, string> Check;
    public static void Run(Action<bool, string> check) { Check = check; Filters(); Notes(); Shelf(); Pads(); PadMenu(); Convert(); Rounds(); Custom(); }

    static void Filters()
    {
        Check(Presets.All.Count == 9 && Presets.All.Select(p => p.Id).Distinct().Count() == 9 && Presets.All.Count(Presets.ForRust) == 4, "nine ready-made filters, four of them for Rust");
        foreach (var p in Presets.All) { var v = p.Values.Clone(); v.Sanitize(); Check(v.SameAs(p.Values) && !v.IsNeutral && CardArt.NamesFor(p).First().Length > 0, p.Name + " stays inside the sliders"); }
        double Lum(string id, double x) { ColorMath.ApplyToPixel(Presets.All.First(p => p.Id == id).Values, x, x, x, out double r, out double g, out double b); return .2126 * r + .7152 * g + .0722 * b; }
        Check(Lum("builtin.dark", .06) > .06 * 1.6 && Lum("builtin.shooter", .1) > .1 && Lum("builtin.racing", .8) < .8, "the dark one opens shadows and the bright ones keep their highlights " + Lum("builtin.dark", .06) + " " + Lum("builtin.shooter", .1) + " " + Lum("builtin.racing", .95));
    }

    static void Notes()
    {
        string t = "\"UserLocalConfigStore\"\n{\n\t\"Software\"\n\t{\n\t\t\"Valve\"\n\t\t{\n\t\t\t\"Steam\"\n\t\t\t{\n\t\t\t\t\"apps\"\n\t\t\t\t{\n\t\t\t\t\t\"252490\"\n\t\t\t\t\t{\n\t\t\t\t\t\t\"LastPlayed\"\t\t\"1766400000\"\n\t\t\t\t\t\t\"Playtime\"\t\t\"72030\"\n\t\t\t\t\t\t\"cloud\"\n\t\t\t\t\t\t{\n\t\t\t\t\t\t\t\"Playtime\"\t\t\"5\"\n\t\t\t\t\t\t}\n\t\t\t\t\t}\n\t\t\t\t\t\"730\"\n\t\t\t\t\t{\n\t\t\t\t\t\t\"LaunchOptions\"\t\t\"-novid \\\"x\\\" {\"\n\t\t\t\t\t\t\"Playtime\"\t\t\"90\"\n\t\t\t\t\t}\n\t\t\t\t\t\"10\"\n\t\t\t\t\t{\n\t\t\t\t\t}\n\t\t\t\t}\n\t\t\t}\n\t\t}\n\t}\n\t\"apps\" { \"99\" { \"Playtime\" \"7\" } }\n}";
        var d = SteamNotes.Read(t); Check(d.Count == 2 && d["252490"].Minutes == 72030 && d["252490"].Last == new DateTime(2025, 12, 22, 10, 40, 0, DateTimeKind.Utc) && d["730"].Minutes == 90 && d["730"].Last == default, "playtime out of Steam's notes, and nothing from other places");
        bool safe = true; for (int i = 0; i < t.Length; i += 3) try { SteamNotes.Read(t.Substring(0, i)); SteamNotes.Read(t.Substring(i)); } catch { safe = false; } Check(safe && SteamNotes.Read(null).Count == 0 && SteamNotes.Read("\"a\\").Count == 0, "cut-off notes never crash it");
    }

    static void Shelf()
    {
        string root = Path.Combine(Path.GetTempPath(), "shelf" + Guid.NewGuid().ToString("N")); string S(params string[] p) => Path.Combine(new[] { root }.Concat(p).ToArray());
        try
        {
            void Put(string f) { Directory.CreateDirectory(Path.GetDirectoryName(f)); using (var b = new Bitmap(60, 90)) b.Save(f, System.Drawing.Imaging.ImageFormat.Jpeg); }
            Put(S("appcache", "librarycache", "730_library_600x900.jpg")); Put(S("appcache", "librarycache", "252490", "abc", "library_600x900.jpg")); Put(S("appcache", "librarycache", "252490", "library_hero.jpg")); Put(S("appcache", "librarycache", "570", "header.jpg"));
            Directory.CreateDirectory(S("userdata", "1", "config")); File.WriteAllText(S("userdata", "1", "config", "localconfig.vdf"), "\"x\"{\"steam\"{\"apps\"{\"730\"{\"Playtime\" \"30\"}}}}"); File.SetLastWriteTimeUtc(S("userdata", "1", "config", "localconfig.vdf"), new DateTime(2020, 1, 1)); Directory.CreateDirectory(S("userdata", "2", "config")); File.WriteAllText(S("userdata", "2", "config", "localconfig.vdf"), "\"x\"{\"Steam\"{\"Apps\"{\"730\"{\"Playtime\" \"600\" \"LastPlayed\" \"1766000000\"}}}}"); Directory.CreateDirectory(S("userdata", "0"));
            var notes = SteamNotes.Of(root); Check(notes["730"].Minutes == 600, "the account used last counts"); Check(SteamNotes.Of(S("nope")).Count == 0, "no Steam, no notes");
            FoundGame G(string n, string p, string l) => new FoundGame { Name = n, Program = p, Launch = l, Store = "Steam" }; var found = new[] { G("Rust", "RustClient", "steam://rungameid/252490"), G("Counter-Strike 2", "cs2", "steam://rungameid/730"), G("Dota 2", "dota2", "steam://rungameid/570"), G("Odd one", "", "steam://rungameid/999"), new FoundGame { Name = "Fortnite", Program = "Fort", Path = "x" } };
            var ses = new[] { new Session { Game = "rustclient", Start = 1766500000, Seconds = 7200 }, new Session { Game = "RustClient", Start = 1766300000, Seconds = 3600 }, new Session { Game = "cs2", Start = 1765000000, Seconds = 60 } }; var l2 = ShelfGame.Make(found, root, notes, ses);
            Check(l2[0].Minutes == 180 && l2[0].Last == new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(1766507200) && l2[1].Minutes == 600, "sessions noted here and Steam's playtime come together, the bigger one counts"); Check(l2[0].Cover.EndsWith("library_600x900.jpg") && l2[0].Wide.EndsWith("library_hero.jpg") && l2[1].Cover.EndsWith("730_library_600x900.jpg") && l2[2].Cover.EndsWith("header.jpg") && l2[3].Cover == null, "covers from each place Steam has kept them");
            Check(string.Join(",", ShelfGame.Sorted(l2, 0).Select(x => x.Game.Name)) == "Rust,Counter-Strike 2,Dota 2,Fortnite,Odd one" && ShelfGame.Sorted(l2, 1)[0].Game.Name == "Counter-Strike 2" && ShelfGame.Sorted(l2, 2)[0].Game.Name == "Counter-Strike 2" && l2.Select(x => x.Key).Distinct().Count() == 5, "the three orders");
            foreach (var x in new[] { l2[0], l2[2], l2[3] }) using (var b = Covers.Tile(x, 120, 180, 10)) Check(b.Width == 120 && b.GetPixel(0, 0).A < 40 && b.GetPixel(60, 90).A == 255, "a cover with round corners: " + x.Game.Name); using (var b = Covers.Banner(l2[1], 300, 80)) Check(b.GetPixel(150, 40).A == 255, "and the wide one");
            var all = Library.All(found.Concat(new[] { G("Rust again", "RustClient", "steam://rungameid/1") })); Check(all.Count == 5 && Library.Tidy(all).Count == 4, "a game whose program isn't known can still be started, but gets no setup");
        }
        finally { try { Directory.Delete(root, true); } catch { } }
        var now = new DateTime(2026, 12, 23, 12, 0, 0, DateTimeKind.Utc); Check(ShelfGame.Since(now.AddHours(-2), now) == "today" && ShelfGame.Since(now.AddHours(-20), now) == "yesterday" && ShelfGame.Since(now.AddDays(-20), now) == "2 weeks ago" && ShelfGame.Since(now.AddDays(-300), now) == "February 2026" && ShelfGame.Since(default, now) == "", "when, in words"); Check(ShelfGame.Played(0) == "" && ShelfGame.Played(35) == "35 min" && ShelfGame.Played(90) == "1.5 h" && ShelfGame.Played(72030) == "1,200 h", "how long, in words");
        var s = new ShelfSettings { Sort = 9, Size = -4, Hidden = null }; s.Sanitize(); Check(s.Sort == 2 && s.Size == 0 && s.Hidden.Count == 0, "strange library settings are cleaned"); Check(Covers.OwnFile("a") != Covers.OwnFile("b") && !Path.GetFileName(Covers.OwnFile("steam://rungameid/1")).Contains(":"), "your own covers get safe file names");
    }

    static void Pads()
    {
        var s = WindowsPads.FromXbox(0x1000 | 0x0001 | 0x0400, 255, 0, 32767, -32768, 0, 16384); Check(s.Keys == (PadKeys.A | PadKeys.Up) && s.LT == 1 && s.LX == 1 && s.LY == -1 && Math.Abs(s.RY - .5f) < .01f, "an Xbox controller's numbers");
        var ps = new PadInfo { Xbox = false, Sony = true, Lo = new int[6], Hi = Enumerable.Repeat(65535, 6).ToArray() }; var j = WindowsPads.FromJoystick(ps, new[] { 65535, 0, 32768, 65535, 0, 65535 }, 2 | 512, 4500); Check(j.LX == 1 && j.LY == 1 && Math.Abs(j.RX) < .01f && j.RY == -1 && j.LT == 0 && j.RT == 1 && j.Keys == (PadKeys.A | PadKeys.Menu | PadKeys.Up | PadKeys.Right), "a PlayStation controller's numbers");
        Check(WindowsPads.FromJoystick(ps, new int[6], 0, 65535).Keys == 0 && WindowsPads.FromJoystick(ps, new int[6], 0, 27000).Keys == PadKeys.Left && WindowsPads.FromJoystick(ps, new int[6], 0, 0).Keys == PadKeys.Up, "its arrows"); Check(WindowsPads.PowerOf(1, 3) == PadPower.Wired && WindowsPads.PowerOf(3, 1) == PadPower.Low && WindowsPads.PowerOf(2, 0) == PadPower.Empty && WindowsPads.PowerOf(255, 1) == PadPower.Unknown, "the battery");
        var t = new StickTest(); for (int i = 0; i < 300; i++) t.Rest(.03f, -.02f); Check(t.Level == 0 && Math.Abs(t.Offset - .036f) < .002f && t.Words.StartsWith("No drift"), "a good stick"); t = new StickTest(); for (int i = 0; i < 300; i++) t.Rest(.10f + i % 2 * .02f, 0); Check(t.Level == 1 && t.DeadZone == 14, "a little drift, and the dead zone that hides it"); t = new StickTest(); t.Rest(-.3f, .1f); Check(t.Level == 2 && t.Words.StartsWith("It drifts"), "a worn one");
        for (int a = 0; a < 360; a += 3) t.Reach((float)Math.Cos(a * Math.PI / 180) * (a < 40 ? .9f : 1), (float)Math.Sin(a * Math.PI / 180) * (a < 40 ? .9f : 1)); Check(t.Around && Math.Abs(t.Weakest - .9f) < .01f, "how far out it gets");
        var r = new PadRepeat(); PadState Hold(PadKeys k, float ly = 0) => new PadState { Keys = k, LY = ly }; Check(r.Step(Hold(PadKeys.Down), 0) == PadKeys.Down && r.Step(Hold(PadKeys.Down), .2) == 0 && r.Step(Hold(PadKeys.Down), .4) == PadKeys.Down && r.Step(Hold(PadKeys.Down), .45) == 0 && r.Step(Hold(PadKeys.Down), .52) == PadKeys.Down && r.Step(Hold(0), .53) == 0 && r.Step(Hold(0, .9f), .54) == PadKeys.Up, "a held arrow repeats like a keyboard");
    }

    sealed class Pretend : IPadSource { public PadInfo Pad = new PadInfo { Name = "Test" }; public PadState S; public PadPower P = PadPower.Full; public PadInfo Find() => Pad; public bool Read(PadInfo p, out PadState s) { s = S; return Pad != null; } public PadPower Power(PadInfo p) => P; public void Buzz(PadInfo p, float a, float b) { } }

    static void PadMenu()
    {
        var s = new AppSettings(); s.Sanitize(); s.ShowOsd = false; var c = new AppController(s); c.Engine.Init(s, () => { }); var src = new Pretend(); c.Pads.Source = src; double t = 0; var open = new List<bool>(); void Go(PadKeys k, double sec) { src.S.Keys = k; for (double e = t + sec; t < e; t += .05) c.Pads.Tick(t); }
        Go(0, .3); Check(c.Pads.Pad == null, "without a game in front it sleeps"); typeof(GameWatch).GetProperty("Front").GetSetMethod(true).Invoke(c.Games, new object[] { "RustClient" }); System.Threading.SynchronizationContext was = System.Threading.SynchronizationContext.Current; System.Threading.SynchronizationContext.SetSynchronizationContext(null); Go(0, .3); Check(c.Pads.Pad != null && c.Pads.Power == PadPower.Full, "with one it finds the controller");
        Go(PadKeys.View, 1); Check(!c.Quick.Open, "one button alone opens nothing"); src.Pad = null; Go(0, .2); Check(c.Pads.Pad == null, "unplugged"); System.Threading.SynchronizationContext.SetSynchronizationContext(was); var p = new PadSettings { Combo = 7 }; p.Sanitize(); Check(p.Combo == 2, "strange controller settings are cleaned"); c.Pads.Dispose();
    }

    static void Custom()
    {
        byte[] E(int w, int h, int rr, int milli = 0, int vw = 0, int vh = 0, int inter = 0) { var b = new byte[NvCustom.Size]; void P(int at, byte[] v) => v.CopyTo(b, at); P(4, BitConverter.GetBytes(w)); P(8, BitConverter.GetBytes(h)); P(44, BitConverter.GetBytes((ushort)vw)); P(56, BitConverter.GetBytes((ushort)vh)); P(68, BitConverter.GetBytes((ushort)inter)); P(80, BitConverter.GetBytes((ushort)rr)); P(84, BitConverter.GetBytes(milli)); return b; }
        var m = NvCustom.Read(E(1440, 1080, 240)); Check(m.W == 1440 && m.H == 1080 && m.Hz == 240 && m.Custom, "a custom resolution out of the NVIDIA driver's list"); m = NvCustom.Read(E(0, 0, 0, 164958, 1568, 1080)); Check(m.W == 1568 && m.H == 1080 && m.Hz == 165, "one that only has its timing"); Check(NvCustom.Read(E(1920, 1080, 60, inter: 1)) == null && NvCustom.Read(E(0, 0, 0)) == null && NvCustom.Read(E(99999, 5, 60)) == null && NvCustom.Read(null) == null && NvCustom.Read(new byte[10]) == null, "nonsense is skipped");
        ScreenMode S(int w, int h, int hz) => new ScreenMode(w, h, hz); var l = NvCustom.Merge(new List<ScreenMode> { S(2560, 1440, 165), S(1440, 1080, 240), S(1920, 1080, 165) }, new List<ScreenMode> { S(1440, 1080, 165), S(1440, 1080, 240), S(1280, 880, 144), S(1280, 880, 240) });
        Check(string.Join(" ", l.Select(x => x.W + "x" + x.H + "@" + x.Hz + (x.Custom ? "c" : "") + (x.Hidden ? "h" : ""))) == "1440x1080@240c 1280x880@240ch 2560x1440@165 1920x1080@165", "yours first, each once, and marked when Windows doesn't offer it"); Check(NvCustom.List("x").Count == 0, "no NVIDIA card, no list");
        var s = new AppSettings(); s.Sanitize(); var c = new AppController(s); ((PretendScreens)c.Screens.Sys).All = l; ResolutionPage.Forget(); Check(ResolutionPage.Refused(c, S(1280, 880, 0)).Contains("NVIDIA panel") && ResolutionPage.Refused(c, S(1920, 1080, 0)).StartsWith("Your monitor"), "and it says what to do about that"); ResolutionPage.Forget();
    }

    static void Convert()
    {
        bool Near(double a, double b, double by = .005) => Math.Abs(a - b) <= by * Math.Abs(b); var cs = AimGame.Of("cs2"); var val = AimGame.Of("valorant");
        Check(Near(cs.Cm(1, 800), 51.95) && Near(cs.Cm(2, 400), 51.95), "Counter-Strike 1 at 800 DPI is 52 cm for a full turn"); Check(Near(val.Sens(cs.Cm(1, 800), 800), 1 / 3.18, .002), "to VALORANT it's divided by 3.18"); Check(Near(AimGame.Of("ow").Sens(cs.Cm(1, 800), 800), 3.333) && Near(AimGame.Of("apex").Sens(cs.Cm(1.7, 800), 800), 1.7), "Overwatch and Apex"); Check(Near(cs.Sens(cs.Cm(1, 800), 1600), .5), "double the DPI, half the number");
        foreach (var g in AimGame.All) { double cm = g.Cm(g.ByHand ? 30 : 2, 800); Check(Near(g.Sens(cm, 800), g.ByHand ? 30 : 2, 1e-9) && Near(360 / g.Step(g.ByHand ? 30 : 2, 800) / 800 * 2.54, cm, 1e-9), g.Name + " there and back, and the trainer turns as far"); }
        Check(AimGame.Of("nonsense").Id == "cs2" && AimGame.All.Select(g => g.Id).Distinct().Count() == AimGame.All.Length && AimGame.Of("fortnite").Text(7.52) == "7.5%" && val.Text(.31428) == "0.314" && AimGame.Of("r6").Text(12.4) == "12" && AimGame.Of("destiny").Text(6.6) == "7", "numbers the way each game wants them");
        var s = new AimSettings { Sens = double.NaN, Dpi = 0, Fov = 500, Seconds = 7, Mode = 9, Scores = null, From = null }; s.Sanitize(); Check(s.Sens > 0 && s.Dpi == 50 && s.Fov == 120 && s.Seconds == 30 && s.Mode == 2 && s.Scores.Count == 0 && s.Cm > 0, "strange aim settings are cleaned");
    }

    static void Rounds()
    {
        void At(AimRun r, AimRun.Target t) { r.Turn(t.Yaw - r.Yaw, t.Pitch - r.Pitch); }
        var a = new AimRun(0, 30, 1, 5); Check(a.State == AimRun.Phase.Ready && a.Targets.Count == 3, "three targets wait"); a.Turn(80, 0); Check(!a.Shoot() && a.State == AimRun.Phase.Ready && a.Shots == 0, "a miss doesn't start it"); a.Step(5, false); Check(a.Left == 30, "nor does time"); At(a, a.Targets[0]); Check(a.Shoot() && a.State == AimRun.Phase.Going && a.Hits == 1 && a.Targets.Count(t => t.Alive) == 3, "the first hit does, and a new target appears");
        for (int i = 0; i < 40; i++) { a.Step(.5, false); if (a.State != AimRun.Phase.Going) break; At(a, a.Targets.First(t => t.Alive)); Check(a.Shoot() || true, ""); if (i % 4 == 0) { a.Turn(70, 0); a.Shoot(); } } a.Step(60, false); Check(a.State == AimRun.Phase.Done && a.Left == 0 && !a.Shoot(), "it ends on time"); var sc = a.Score(5); Check(sc.Hits == 41 && sc.Shots == 51 && Math.Abs(sc.Pace - 500) < 1 && sc.Points == (int)Math.Round(41 * 2 * 10 * 41 / 51.0) && sc.When == 5, "hits, accuracy, pace and points");
        bool far = true, inside = true; var b = new AimRun(1, 60, 0, 9); At(b, b.Targets[0]); b.Shoot(); for (int i = 0; i < 300; i++) { var t = b.Targets.First(x => x.Alive); double d = Math.Sqrt(Math.Pow(t.Yaw - b.Yaw, 2) + Math.Pow(t.Pitch - b.Pitch, 2)); if (d > 7.5 || d < .45) far = false; if (Math.Abs(t.Yaw) > 24.01 || Math.Abs(t.Pitch) > 12.01) inside = false; At(b, t); b.Shoot(); b.Step(.05, false); } Check(far && inside, "small steps stay small and never leave the wall");
        var f = new AimRun(2, 30, 1, 3); At(f, f.Targets[0]); f.Shoot(); bool stays = true; for (int i = 0; i < 30 * 60 + 5; i++) { f.Step(1 / 60.0, i % 2 == 0); At(f, f.Targets[0]); if (Math.Abs(f.Targets[0].Yaw) > 32 || Math.Abs(f.Targets[0].Pitch) > 16) stays = false; } Check(stays && f.State == AimRun.Phase.Done && f.OnTarget > .4 && f.OnTarget < .6 && f.Score().Points == (int)Math.Round(f.OnTarget * 1000), "following: the share of time you're on it with the button held");
        var set = new AimSettings(); set.Scores.Add(new AimScore { Points = 10, Seconds = 30 }); set.Scores.Add(new AimScore { Points = 30, Seconds = 30 }); set.Scores.Add(new AimScore { Points = 90, Seconds = 60 }); Check(set.Best(0, 30, 1).Points == 30 && set.Best(1, 30, 1) == null, "the best of the same kind"); var wav = AimRoom.Tone(1000, 500, .05, .5); Check(wav.Length == 44 + 2205 * 2 && System.Text.Encoding.ASCII.GetString(wav, 8, 4) == "WAVE" && BitConverter.ToInt32(wav, 40) == 2205 * 2, "the hit sound is a proper sound file");
        var js = new System.Web.Script.Serialization.JavaScriptSerializer(); var app = new AppSettings(); app.Aim.Scores.Add(new AimScore { Points = 7, Hits = 2, Shots = 4, Pace = 300 }); app.Shelf.Hidden.Add("x"); app.Pad.Combo = 1; string old = js.Serialize(app).Replace("\"Pad\"", "\"Rust\":{\"Servers\":[{\"Name\":\"A\",\"Address\":\"1.2.3.4:28015\"}]},\"Pad\""); var back = js.Deserialize<AppSettings>(old); back.Sanitize(); Check(back.Aim.Scores[0].Points == 7 && back.Aim.Scores[0].Accuracy == .5 && back.Shelf.Hidden[0] == "x" && back.Pad.Combo == 1, "it all survives a save, and settings with old server lists still open");
    }
}
