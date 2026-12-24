using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Web.Script.Serialization;
using Vivid;

/// <summary>What 7.0 changed: the side bar that fits itself, what to improve on the Home page, going back, and letting go of old drawings.</summary>
static class Batware70
{
    static Action<bool, string> Check;
    public static void Run(Action<bool, string> check) { Check = check; Bar(); Back(); Keys_(); Improve(); Memory(); }

    static void Bar()
    {
        int Pages(string g) => SideBar.All.Count(i => i.Group == g); var all = SideBar.Groups; int every = SideBar.All.Length;
        Check(!SideBar.TakeTurns(new LookSettings(), every, 5, 1000) && SideBar.TakeTurns(new LookSettings(), every, 5, 760), "a tall window shows everything, a normal one takes turns");
        Check(SideBar.TakeTurns(new LookSettings { GroupsOpen = 1 }, every, 5, 5000) && !SideBar.TakeTurns(new LookSettings { GroupsOpen = 2 }, every, 5, 100) && !SideBar.TakeTurns(new LookSettings { Grouped = false }, every, 0, 100), "unless you chose otherwise");
        var o = SideBar.Fitting(all, Pages, 16, false); Check(o.Contains("Screen") && o.Contains("Game") && o.Sum(Pages) <= 16 && o.Count > 2, "as many groups as fit: " + string.Join(", ", o));
        Check(SideBar.Fitting(all.Reverse(), Pages, 14, false).First() == "PC", "the one used last comes first"); Check(SideBar.Fitting(all, Pages, 0, false).Count == 1 && SideBar.Fitting(all, Pages, 99, true).Count == 1 && SideBar.Fitting(new string[0], Pages, 9, false).Count == 0, "always one, and only one when you want that");
        var l = new LookSettings { Stars = { "Clips", "Boost" } }; l.Sanitize(); var r = SideBar.Ordered(l).Select(i => i.Id).ToList(); Check(r[0] == PageId.Home && r[1] == PageId.Clips && r[2] == PageId.Boost && r.Last() == PageId.Settings && r.Distinct().Count() == every, "pages kept at the top stand under Home");
        l.Grouped = false; r = SideBar.Ordered(l).Select(i => i.Id).ToList(); Check(r[0] == PageId.Home && r[1] == PageId.Clips && r.Last() == PageId.Settings, "without groups too");
        var c = l.Clone(); c.Stars.Clear(); Check(l.Stars.Count == 2, "a copy has its own list"); l.Stars.AddRange(new[] { "Home", "Settings", "Nothing", "Clips" }); l.GroupsOpen = 9; l.Sanitize(); Check(l.Stars.SequenceEqual(new[] { "Clips", "Boost" }) && l.GroupsOpen == 2, "only real pages");
        var old = new JavaScriptSerializer().Deserialize<AppSettings>("{\"Look\":{\"Stars\":null,\"Folded\":[\"PC\"]},\"Todo\":null}"); old.Sanitize(); Check(old.Look.Stars.Count == 0 && old.Look.Folded.Count == 1 && old.Todo != null, "settings from before load");
    }

    static void Back()
    {
        var t = new Trail(); Check(!t.Can(-1) && !t.Can(1), "nowhere to go at the start"); foreach (var p in new[] { PageId.Home, PageId.Clips, PageId.Clips, PageId.Boost }) t.Note(p);
        Check(t.Can(-1) && t.Peek(-1) == PageId.Clips && t.Go(-1) == PageId.Clips && t.Go(-1) == PageId.Home && !t.Can(-1), "back the way you came, a page once"); Check(t.Go(1) == PageId.Clips, "and forward again");
        t.Note(PageId.Sound); Check(!t.Can(1) && t.Go(-1) == PageId.Clips, "somewhere else starts a new way forward"); for (int i = 0; i < 200; i++) t.Note(i % 2 == 0 ? PageId.Home : PageId.Gear); int n = 0; while (t.Can(-1)) { t.Go(-1); n++; } Check(n < 60, "it doesn't grow forever");
    }

    static void Keys_()
    {
        var s = new AppSettings { ShowOsd = false }; s.Games.Add("RustClient"); s.Sanitize(); var c = new AppController(s); c.Engine.Init(s, () => { });
        using (var f = new MainForm(c, true))
        {
            f.ClientSize = new Size(1340, 850); foreach (PageId id in Enum.GetValues(typeof(PageId)))
            {
                f.ShowPage(id, stay: true); f.DoLayout(); Check(f.HeldNow == null, id + ": no ring until Tab"); f.MoveHeld(1); var first = f.HeldNow; Check(first != null && first.Enabled && first.Interactive, id + ": Tab finds something");
                int n = 1; bool seen = true; for (; n < 600; n++) { f.MoveHeld(1); if (f.HeldNow == first) break; for (var p = f.HeldNow.Parent; p != null; p = p.Parent) if (p is ScrollPanel sp && !sp.Bounds.IntersectsWith(f.HeldNow.Bounds)) seen = false; }
                Check(n > 5 && n < 600 && seen, id + ": all the way round and always in view (" + n + ")"); f.MoveHeld(-1); f.MoveHeld(1); Check(f.HeldNow == first, id + ": and back");
            }
            f.OpenDialog(new ShortcutsDialog()); f.MoveHeld(1); f.MoveHeld(1); Check(f.HeldNow is Button, "in a dialog it stays in the dialog"); f.CloseDialog(); Check(f.HeldNow == null, "and goes away with it");
        }
    }

    static void Improve()
    {
        Finding F(string id, int level, FixKind fix = FixKind.None) => new Finding { Id = id, Level = level, Title = id, Text = "why", Fix = fix }; GearNote G(string id, int level, string button = "") => new GearNote { Id = id, Level = level, Title = id, Text = "why", Button = button };
        var l = Todo.Make(new[] { F("fine", 0), F("disk", 1, FixKind.Clean), F("hz", 2) }, new[] { G("hz1", 2), G("lights", 1), G("rate", 1, "Test"), G("ok", 0) }, 3, 1);
        Check(l[0].Id == "pc.hz" && l.Select(i => i.Id).SequenceEqual(new[] { "pc.hz", "pc.disk", "gear.lights", "boost", "gear" }), "the worst first, each thing once, a test isn't a problem: " + string.Join(", ", l.Select(i => i.Id)));
        Check(l[1].Page == "Clean" && l.All(i => Enum.TryParse(i.Page, out PageId _)) && l[3].Title.StartsWith("3 ") && l[4].Title.StartsWith("One "), "each with its page"); Check(Todo.Make(new Finding[0], new GearNote[0], 0, 0).Count == 0, "nothing wrong, nothing to say");
        var t = new TodoSettings { Items = l }; t.Skip.Add("boost"); t.Sanitize(); Check(t.Left().Count == 4 && t.Items.Count == 5, "what you leave alone stays away"); t.Items = Todo.Make(new Finding[0], new GearNote[0], 5, 0); Check(t.Left().Count == 0, "also after the next look");
        t.Items.Add(new TodoItem { Id = "x", Title = "x", Page = "Nowhere" }); t.Items.Add(null); t.Skip = null; t.Sanitize(); Check(t.Items.Count == 1 && t.Skip.Count == 0, "odd entries are dropped");
        Todo.Stale = false; long now = 1800000000; Check(Todo.Due(new TodoSettings(), now) && !Todo.Due(new TodoSettings { At = now - 600 }, now) && Todo.Due(new TodoSettings { At = now - 7 * 3600 }, now) && Todo.Due(new TodoSettings { At = now + 9 }, now), "a look now and then"); Todo.Stale = true; Check(Todo.Due(new TodoSettings { At = now }, now), "and after you fixed something"); Todo.Stale = false;
    }

    static void Memory()
    {
        bool was = Anim.Enabled; Anim.Enabled = true; Anim.Clear(); var gone = new object(); var stays = new object(); Anim.To(gone, "on", 1); for (int i = 0; i < 1300; i++) { Anim.BeginFrame(); Anim.To(stays, "on", 1); } Check(Anim.Held == 1, "old parts of the window are let go of"); Check(Anim.To(gone, "hover", 1) < 1, "the mouse still fades them in"); Anim.Enabled = was; Anim.Clear();
        RenderCache.Clear(); using (var b = new Bitmap(60, 60)) using (var g = Graphics.FromImage(b)) using (var pic = new Bitmap(400, 300))
        {
            using (var pg = Graphics.FromImage(pic)) pg.Clear(Color.Red); Scene.Cover(g, pic, new RectangleF(5, 5, 50, 50), 10); int n = RenderCache.Count; Scene.Cover(g, pic, new RectangleF(5, 3, 50, 50), 10); Check(n == 1 && RenderCache.Count == 1, "a picture is scaled once, also while it scrolls");
            Check(b.GetPixel(30, 30).R > 240 && b.GetPixel(5, 54).A < 40, "with round corners"); using (var other = new Bitmap(400, 300)) Check(Scene.IdOf(other) != Scene.IdOf(pic) && Scene.IdOf(pic) == Scene.IdOf(pic) && Scene.IdOf(null) == 0, "each picture has its own number");
        }
        RenderCache.FitWindow(new Size(1340, 850)); Check(RenderCache.Budget == 40L << 20, "forty megabytes is plenty for a normal window"); RenderCache.Clear();
        Check(GamesPage.Summary(null, new GameSetup { Program = "x", Filter = "off", Stats = GameChoice.On, Quiet = true }) == "No filter, stats, others quiet.", "a sentence starts with a capital");
    }
}
