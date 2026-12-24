using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Web.Script.Serialization;
using Vivid;

/// <summary>What 6.1 added: search, backups, the self-test, the second screen, the setup popup and the weekly recap.</summary>
static class Batware61
{
    static Action<bool, string> Check;
    public static void Run(Action<bool, string> check) { Check = check; Search(); Backups(); Report(); Second(); Setup(); Week(); }
    static AppController New(Action<AppSettings> set = null) { var s = new AppSettings(); set?.Invoke(s); s.Sanitize(); s.ShowOsd = false; var c = new AppController(s); c.Engine.Init(s, () => { }); return c; }
    static string Temp() { string d = Path.Combine(Path.GetTempPath(), "b61" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(d); return d; }

    static void Search()
    {
        var all = Finder.Fixed(); string First(string q) { var h = Finder.Search(all, q).FirstOrDefault(); return h == null ? "" : h.Page + "/" + h.Name; } bool Has(string q, string name) => Finder.Search(all, q).Take(4).Any(h => h.Name == name);
        Check(all.Count > 220 && all.Where(h => h.Kind == "Page").Select(h => h.Page).Distinct().Count() == SideBar.All.Length, "every page can be found (" + all.Count + " things)"); Check(all.All(h => h.Name.Length > 0 && !h.Name.Contains(">") && h.Icon != null) && all.GroupBy(h => h.Page + h.Name + h.Where).All(g => g.Count() == 1), "each once, with a name and an icon");
        Check(First("clips") == "Clips/Clips" && First("SOUND") == "Sound/Sound" && First("controller") == "Pad/Controller", "a page's name finds the page first"); Check(First("bass") == "Sound/Bass boost" && Has("stretched", "Resolution") && Has("black bars", "Stretch or black bars") && Has("deadzone", "Drift test") && Has("backup", "Back up now") && Has("eq", "Equalizer") && Has("screenshot", "Take a picture") && Has("startup", "Launch with Windows"), "words people use find the right thing");
        Check(Has("wi-fi", "Connection") && Has("wifi", "Connection") && Has("equaliser", "Equalizer") && Has("cotnroller", "Controller") && Has("resoluton", "Resolution") && Has("sensitivty", "Aim"), "other spellings and typos"); Check(Finder.Search(all, "qqqqzz").Count == 0 && Finder.Search(all, "   ").Count == 0 && Finder.Search(all, "bass qqqqzz").Count == 0, "nonsense finds nothing"); Check(Finder.Search(all, "s").Count == 9 && Finder.Search(all, "clip length")[0].Name == "Clip length" && Finder.Search(all, "length clip")[0].Name == "Clip length", "at most nine, and the order of words doesn't matter");
        Check(Finder.Near("crosshair", "crosshiar") && Finder.Near("crosshair", "croshair") && !Finder.Near("bass", "boost"), "one wrong letter"); var c = New(s => { s.UserProfiles.Add(new Profile { Name = "Wipe day" }); s.Games = new List<string> { "cs2" }; }); var mine = Finder.Yours(c); Check(Finder.Search(all.Concat(mine), "wipe day")[0].Kind == "Filter" && Finder.Search(all.Concat(mine), "counter")[0].Kind == "Game" && Finder.Search(all.Concat(mine), "mute mic").Any(h => h.Kind == "Action"), "your own filters, games and actions too");
        Finder.Search(mine, "wipe day")[0].Go(); Check(c.OnScreen.Name == "Wipe day", "a filter is put on right from the list");
    }

    static void Backups()
    {
        string a = Temp(), b = Temp(), zip = Path.Combine(Temp(), "x.zip"); var js = new JavaScriptSerializer();
        try
        {
            void Save(string root, AppSettings s) => File.WriteAllText(Path.Combine(root, "settings.json"), js.Serialize(s)); AppSettings Load(string root) { var s = js.Deserialize<AppSettings>(File.ReadAllText(Path.Combine(root, "settings.json"))); s.Sanitize(); return s; }
            var one = new AppSettings(); one.UserProfiles.Add(new Profile { Name = "Mine" }); one.Games = new List<string> { "cs2", "RustClient" }; one.BoostSaved["x"] = "from another PC"; one.PowerBefore = "plan-a"; one.Recovery.GammaDirty = true; one.Look.Accent = "pink"; Save(a, one); File.WriteAllText(Path.Combine(a, "history.json"), js.Serialize(new List<Session> { new Session { Game = "cs2", Seconds = 500 } }));
            foreach (var d in new[] { "images", "covers", "clips" }) { Directory.CreateDirectory(Path.Combine(a, d)); File.WriteAllBytes(Path.Combine(a, d, d == "covers" ? "ab12.jpg" : "builtinsummer.png"), new byte[] { 1, 2, 3 }); } File.WriteAllText(Path.Combine(a, "error.log"), "secret");
            Backup.Make(zip, a, new DateTime(2026, 12, 20, 0, 0, 0, DateTimeKind.Utc)); using (var z = ZipFile.OpenRead(zip)) Check(string.Join(",", z.Entries.Select(e => e.FullName).OrderBy(x => x, StringComparer.Ordinal)) == "backup.json,covers/ab12.jpg,history.json,images/builtinsummer.png,settings.json", "a backup holds your things and nothing else");
            var i = Backup.Look(zip); Check(i != null && i.Filters == 1 && i.Games == 2 && i.Sessions == 1 && i.Pictures == 2 && i.Made.Day == 20 && i.Words == "1 filter, 2 games, 1 session, 2 pictures", "it says what's in it: " + i?.Words);
            var two = new AppSettings(); two.UserProfiles.Add(new Profile { Name = "Newer" }); two.BoostSaved["y"] = "this PC"; two.PowerBefore = "plan-b"; Save(b, two); Check(!Backup.Finish(b), "nothing waiting, nothing done"); Backup.Prepare(zip, b); Check(Load(b).UserProfiles[0].Name == "Newer", "nothing changes before the restart"); Check(Backup.Finish(b) && !Directory.Exists(Path.Combine(b, "restore")), "then it's put in place");
            var r = Load(b); Check(r.UserProfiles[0].Name == "Mine" && r.Look.Accent == "pink" && r.Games.Count == 2 && File.Exists(Path.Combine(b, "covers", "ab12.jpg")) && File.ReadAllText(Path.Combine(b, "history.json")).Contains("cs2"), "everything is back"); Check(r.BoostSaved.Count == 1 && r.BoostSaved["y"] == "this PC" && r.PowerBefore == "plan-b" && !r.Recovery.GammaDirty, "but what has to be undone on this PC stays this PC's");
            var before = Backup.Look(Path.Combine(Backup.Folder(b), "Before restoring.zip")); Check(before != null && before.Filters == 1, "and how it was is kept"); Backup.Prepare(Path.Combine(Backup.Folder(b), "Before restoring.zip"), b); Backup.Finish(b); Check(Load(b).UserProfiles[0].Name == "Newer", "so it can be undone");
            string bad = Path.Combine(Path.GetDirectoryName(zip), "bad.zip"); using (var z = ZipFile.Open(bad, ZipArchiveMode.Create)) foreach (var (n, t) in new[] { ("backup.json", "{\"App\":\"Batware\",\"Format\":1}"), ("settings.json", js.Serialize(new AppSettings())), ("../evil.txt", "x"), ("images/../../evil.png", "x"), ("images/run.exe", "x"), ("C:/evil.png", "x") }) using (var w = new StreamWriter(z.CreateEntry(n).Open())) w.Write(t);
            Backup.Prepare(bad, b); Check(Directory.GetFiles(Path.Combine(b, "restore"), "*", SearchOption.AllDirectories).Length == 2 && !File.Exists(Path.Combine(Path.GetDirectoryName(b), "evil.txt")), "a strange file can't put anything anywhere else"); Directory.Delete(Path.Combine(b, "restore"), true);
            File.WriteAllText(bad, "not a zip"); bool threw = false; try { Backup.Prepare(bad, b); } catch { threw = true; } Check(Backup.Look(bad) == null && threw && !Backup.Finish(b) && Load(b).UserProfiles[0].Name == "Newer", "something else is refused and changes nothing"); using (var z = ZipFile.Open(zip + "2", ZipArchiveMode.Create)) using (var w = new StreamWriter(z.CreateEntry("settings.json").Open())) w.Write("{}"); Check(Backup.Look(zip + "2") == null, "nor any other zip");
            for (int d = 1; d <= 8; d++) Backup.Weekly(b, new DateTime(2026, 11, d)); var kept = Backup.Mine(b).Select(Path.GetFileName).Where(n => n.StartsWith("Batware ")).OrderBy(n => n).ToList(); Check(kept.Count == Backup.Keep && kept[0] == "Batware 2026-11-04.zip" && File.Exists(Path.Combine(Backup.Folder(b), "Before restoring.zip")), "the last five weekly ones are kept");
            var now = new DateTime(2026, 12, 23, 0, 0, 0, DateTimeKind.Utc); long U(DateTime t) => (long)(t - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds; Check(Backup.Due(new SafetySettings(), now) && !Backup.Due(new SafetySettings { Last = U(now.AddDays(-6)) }, now) && Backup.Due(new SafetySettings { Last = U(now.AddDays(-7)) }, now) && !Backup.Due(new SafetySettings { Weekly = false }, now) && Backup.Due(new SafetySettings { Last = U(now.AddYears(3)) }, now), "once a week, also after the clock was wrong");
        }
        finally { foreach (var d in new[] { a, b, Path.GetDirectoryName(zip) }) try { Directory.Delete(d, true); } catch { } }
    }

    static void Report()
    {
        string u = Environment.UserName; string t = SelfTest.Clean("Could not open C:\\Users\\Someone\\Videos\\a.mp4 or \\\\server\\share\\x for " + u + ", mail me@site.com"); Check(!t.Contains("Someone") && !t.Contains("server") && !t.Contains("me@site") && (u.Length < 3 || !t.Contains(u)), "a report never has your name, folders or mail: " + t);
        var now = new DateTime(2026, 12, 23, 12, 0, 0); string E(DateTime d, string m) => d + "  System.Exception: " + m + "\r\n  at Vivid.ClipEngine.Loop () [0x0] in C:\\x:0\r\n\r\n"; var (n, l) = SelfTest.Errors(E(now.AddDays(-9), "old") + E(now.AddDays(-1), "went wrong") + E(now.AddHours(-1), "went wrong") + E(now, "another"), now); Check(n == 3 && l.Count == 2 && l[0].StartsWith("2 x ") && l[0].Contains("ClipEngine.Loop") && !l[0].Contains("C:"), "errors from the last week, the same ones together: " + string.Join(" / ", l)); Check(SelfTest.Errors("", now).n == 0 && SelfTest.Errors("rubbish\n\n2026", now).n == 0, "an empty or odd log is no error");
        var s = new SelfTest(New()); Check(!s.Done && s.Items.Count == 16, "nothing checked yet"); foreach (var i in s.Items) { i.Level = 0; i.Text = "Fine."; } Check(s.Done && s.Verdict == "Everything works", "all fine"); s.Of("Clips").Level = 2; s.Of("Clips").Text = "No"; s.Of("Keys").Level = 1; Check(s.Verdict == "One thing doesn't work" && s.Report().Contains("BAD  Clips: No") && s.Report().Split('\n').Length == 18, "the report says what doesn't");
    }

    static void Second()
    {
        var ids = Dash.All.Select(t => t.id).ToList(); foreach (var (w, h) in new[] { (1920f, 1080f), (1080f, 1920f), (3440f, 1440f), (960f, 560f), (600f, 1600f), (1280f, 1024f) }) for (int n = 1; n <= ids.Count; n++)
        {
            var p = Dash.Arrange(ids.Take(n).ToList(), w, h); var r = p.Values.ToList(); bool ok = r.Count == n && r.All(x => x.X >= 0 && x.Y >= 0 && x.Right <= w + .5f && x.Bottom <= h + .5f && x.Width > 60 && x.Height > 40); for (int i = 0; i < r.Count; i++) for (int j = i + 1; j < r.Count; j++) if (RectangleF.Intersect(r[i], r[j]).Width > .5f && RectangleF.Intersect(r[i], r[j]).Height > .5f) ok = false; if (!ok) { Check(false, "tiles fit on " + w + "x" + h + " with " + n); return; }
        }
        Check(true, "tiles fill every shape of screen without touching"); Check(Dash.Arrange(new List<string>(), 100, 100).Count == 0, "none is fine"); Theme.Dpi = 1; Theme.Apply(new LookSettings()); var c = New(s => s.Extras.Lines.Add(new NoteLine { Text = "Bed" })); c.Settings.Extras.Sanitize(); var d = Dash.Sample(c); d.Master = .5; var z = new List<Dash.Zone>(); using (var b = new Bitmap(1920, 1080)) using (var g = Graphics.FromImage(b)) { d.Draw(g, ids, 1920, 1080, c, z); new Dash().Draw(g, ids, 700, 900, c, new List<Dash.Zone>()); }
        Check(ids.Except(new[] { "fps", "load", "clock" }).All(t => z.Any(x => x.Tile == t)) && z.All(x => x.R.Width > 10 && x.R.Height > 6), "what can be pressed has a place to press"); z.First(x => x.Tile == "notes").Do(0); Check(c.Settings.Extras.Lines[0].Done, "a note is ticked off"); z.First(x => x.Tile == "sound").Do(.3f); Check(Math.Abs(c.Sound.Sys.Master - .3) < .011 && z.First(x => x.Tile == "sound").Drag, "a volume can be dragged");
        string k = d.Key("load"); d.V = new StatValues { Cpu = .9 }; Check(d.Key("load") != k && d.Key("music") == d.Key("music"), "only what changed is drawn again"); var q = new SecondSettings { Tiles = new List<string> { "fps", "nonsense", "fps" }, Window = new[] { 1, 2 }, Screen = null }; q.Sanitize(); Check(q.Tiles.Count == 1 && q.Window.Length == 4 && q.Screen == "", "strange settings are cleaned, and what you left out stays out"); q.Known.Remove("clips"); q.Sanitize(); Check(q.Tiles.SequenceEqual(new[] { "fps", "clips" }), "a new part shows up by itself"); Check(!c.Second.Visible && !c.Second.Wants(StatKind.Fps), "off, it reads nothing");
    }

    static void Setup()
    {
        var c = New(s => s.Games.Clear()); var w = new WelcomeDialog.Choice { Style = 1, Filter = "builtin.shooter", Clips = true, Focus = true, Weekly = false, Look = 2 }; w.Games.Add("cs2"); w.Games.Add("valheim"); WelcomeDialog.Apply(c, w, new List<FoundGame> { new FoundGame { Name = "Counter-Strike 2", Program = "cs2", Path = "x", Launch = "steam://rungameid/730" } });
        var g = c.Runs.SetupFor("cs2"); Check(c.Settings.Games.Count == 2 && GameStyle.All[1].Is(g) && g.Filter == "builtin.shooter" && g.Launch == "steam://rungameid/730" && c.Runs.SetupFor("valheim").Filter == "builtin.shooter", "the popup sets up the games you ticked"); Check(c.Settings.Clips.On && c.Settings.Focus.On && !c.Settings.Safety.Weekly && !c.Settings.StartWithWindows && Looks.Whole.First(x => x.Name == "Midnight").Is(c.Settings.Look), "and only what you picked"); Check(WelcomeDialog.LookNames.All(n => Looks.Whole.Any(x => x.Name == n)), "every look in it exists");
        var none = New(); string was = new JavaScriptSerializer().Serialize(none.Settings); WelcomeDialog.Apply(none, new WelcomeDialog.Choice(), null); Check(new JavaScriptSerializer().Serialize(none.Settings) == was, "finishing without picking anything changes nothing"); var old = new JavaScriptSerializer().Deserialize<AppSettings>("{\"Version\":4}"); Check(old.Welcomed, "people who already use it aren't asked");
    }

    static void Week()
    {
        long U(DateTime local) => (long)(local.ToUniversalTime() - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds; var t = new DateTime(2026, 12, 23, 18, 0, 0); Session S(string g, int back, int min, double fps = 0) => new Session { Game = g, Start = U(t.AddDays(-back)), Seconds = min * 60, Fps = fps };
        var all = new[] { S("cs2", 0, 60, 280), S("RustClient", 1, 120, 140), S("rustclient", 6, 30, 200), S("cs2", 3, 5, 400), S("cs2", 7, 100, 999), S("cs2", 13, 40) }; AimScore A(int back, int p, int mode = 0) => new AimScore { Mode = mode, Seconds = 30, Points = p, When = U(t.AddDays(-back)) }; var r = Recap.Make(all, new[] { A(9, 500), A(2, 560), A(1, 620), A(1, 90, 2) }, t);
        Check(r.Total == 215 * 60 && r.Sessions == 4 && r.Before == 140 * 60 && r.Days[6] == 3600 && r.Days[5] == 7200 && r.Days[0] == 1800 && r.Days.Sum() == r.Total, "seven days, today last"); Check(r.Games.Count == 2 && r.Games[0].seconds == 150 * 60 && r.Longest.Seconds == 7200 && r.Best.Fps == 280, "games, longest session, and best FPS only from proper sessions"); Check(r.AimRounds == 3 && r.AimBest == 620 && r.AimBefore == 500, "aim against your best before that week"); var o = Recap.Make(all, new AimScore[0], t, 1); Check(o.Total == 140 * 60 && o.To == r.From && Recap.Make(new Session[0], new AimScore[0], t).Empty, "the week before, and an empty one");
        Check(Recap.Hours(59 * 60) == "59 min" && Recap.Hours(5400) == "1.5 h" && Recap.Hours(100 * 3600) == "100 h" && r.Dates == "Dec 17 – 23", "in words"); Theme.Dpi = 1; Theme.Apply(new LookSettings()); foreach (var x in new[] { r, o, Recap.Make(new Session[0], new AimScore[0], t) }) using (var b = x.Draw()) Check(b.Width == 1200 && b.GetPixel(600, 300).A == 255, "the card is drawn");
    }
}
