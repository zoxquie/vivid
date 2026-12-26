using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace Vivid
{
    public sealed class ProveRun { public long At { get; set; } public bool On { get; set; } public double Fps { get; set; } public double Low { get; set; } public int Seconds { get; set; } public int W { get; set; } public int H { get; set; } public string Build { get; set; } = ""; public string Driver { get; set; } = ""; }

    /// <summary>One setting that's switched on and off across your sessions, to see whether it does anything.</summary>
    public sealed class ProveTest
    {
        public string What { get; set; } = ""; public string Game { get; set; } = "";
        /// <summary>How many sessions on each side.</summary>
        public int Each { get; set; } = 3;
        /// <summary>How the setting was before the test.</summary>
        public bool Was { get; set; }
        public List<ProveRun> Runs { get; set; } = new List<ProveRun>();
        /// <summary>Why the last session didn't count.</summary>
        public string Skipped { get; set; } = "";
        public bool Done { get; set; }
        public void Sanitize() { What = What ?? ""; Game = Game ?? ""; Each = Math.Max(2, Math.Min(8, Each)); Runs = (Runs ?? new List<ProveRun>()).Where(r => r != null && r.Fps > 0).Take(16).ToList(); Skipped = Skipped ?? ""; foreach (var r in Runs) { r.Build = r.Build ?? ""; r.Driver = r.Driver ?? ""; } }

        /// <summary>on, off, off, on, on, off… so getting better at the game, or a slowly filling server, hits both sides the same.</summary>
        public static bool Planned(int n) => (n / 2 + n) % 2 == 0;
        [System.Web.Script.Serialization.ScriptIgnore] public bool Next { get { int on = Runs.Count(r => r.On), off = Runs.Count - on; bool want = Planned(Runs.Count); return want ? on < Each : off >= Each; } }
        [System.Web.Script.Serialization.ScriptIgnore] public bool Full => Runs.Count(r => r.On) >= Each && Runs.Count(r => !r.On) >= Each;
    }

    public sealed class ProveSettings
    {
        public ProveTest Now { get; set; } public List<ProveTest> Past { get; set; } = new List<ProveTest>();
        public void Sanitize() { Now?.Sanitize(); if (Now != null && Prove.Find(Now.What) == null) Now = null; Past = (Past ?? new List<ProveTest>()).Where(p => p != null && Prove.Find(p.What) != null).Take(12).ToList(); foreach (var p in Past) p.Sanitize(); }
    }

    public enum Verdict { Helps, Hurts, Nothing, Unclear }
    public sealed class ProveResult { public Verdict Is; public double On, Off, LowOn, LowOff, Percent, Give; public string Words = "", Note = ""; }

    /// <summary>A setting that can be tested: how to read it and how to flip it.</summary>
    public sealed class ProveThing { public string Id, Name; public Func<AppController, bool> Get; public Action<AppController, bool> Set; public Func<AppController, bool> There = c => true; }

    public static class Prove
    {
        public const int MinSeconds = 600;
        static readonly string[] Tweaks = { "gamemode", "recording", "windowed", "gamebar", "transparency", "background", "g.vrr", "g.autohdr" };
        public static readonly List<ProveThing> Things = MakeThings();
        static List<ProveThing> MakeThings()
        {
            var l = new List<ProveThing>
            {
                new ProveThing { Id = "power", Name = "Full power", Get = c => c.Settings.BoostPower, Set = (c, v) => c.SetBoostPower(v), There = c => c.Boost.PowerBlocked == null },
                new ProveThing { Id = "clips", Name = "Clips recording", Get = c => c.Settings.Clips.On, Set = (c, v) => { c.Settings.Clips.On = v; c.Clips.Sync(); c.SaveSoon(); } },
                new ProveThing { Id = "stats", Name = "Stats overlay", Get = c => c.Settings.Stats.On, Set = (c, v) => c.SetStats(v) },
                new ProveThing { Id = "filters", Name = "Screen filters", Get = c => c.Settings.FiltersOn, Set = (c, v) => c.SetFiltersOn(v) },
            };
            foreach (var id in Tweaks) { var t = Booster.Tweaks.Concat(GearTweaks.All).FirstOrDefault(x => x.Id == id); if (t != null) l.Add(new ProveThing { Id = id, Name = t.Title, Get = c => c.Boost.IsOn(t), Set = (c, v) => c.Boost.Set(t, v), There = c => c.Boost.Usable.Contains(t) || c.Boost.UsableGear.Contains(t) }); }
            return l;
        }
        public static ProveThing Find(string id) => Things.FirstOrDefault(t => t.Id == id);

        /// <summary>This is being tested in the game that runs: then the test decides, not what that game's own setup says. Otherwise it would compare a setting with itself.</summary>
        public static bool Testing(AppController c, string what) { var t = c.Settings.Prove.Now; return t != null && t.What == what && c.Runs.Running.Length > 0 && string.Equals(t.Game, c.Runs.Running, StringComparison.OrdinalIgnoreCase); }

        /// <summary>The setting is flipped for the test, not by you: it doesn't belong in the list of your changes.</summary>
        static void Put(AppController c, ProveTest t, bool on) { var x = Find(t.What); if (x == null) return; c.Undo.Without(() => { try { if (x.Get(c) != on) x.Set(c, on); } catch (Exception ex) { Program.Log(ex, quiet: true); } }); }

        public static void Start(AppController c, string what, string game, int each)
        {
            var x = Find(what); if (x == null || c.Settings.Prove.Now != null) return; var t = new ProveTest { What = what, Game = game, Each = each, Was = x.Get(c) }; t.Sanitize(); c.Settings.Prove.Now = t; if (!c.Settings.Record) c.SetRecord(true); Put(c, t, t.Next); c.SaveNow();
        }

        /// <summary>A session ended: count it if it's fair, and flip the setting for the next one. Windows settings mostly count from a game's start, so it's done now and not later.</summary>
        public static void Played(AppController c, Session s)
        {
            var t = c.Settings.Prove.Now; if (t == null || s == null || !string.Equals(s.Game, t.Game, StringComparison.OrdinalIgnoreCase)) return; var x = Find(t.What); bool on; try { on = x.Get(c); } catch { return; }
            string no = !s.HasFps ? "FPS wasn't counted. Allow it on the Stats overlay page." : s.Seconds < MinSeconds ? "The last session was shorter than 10 minutes, so it doesn't count." : on != t.Next ? "You switched it yourself in between, so the last session doesn't count." : t.Runs.Count > 0 && t.Runs[0].W > 0 && s.W > 0 && (t.Runs[0].W != s.W || t.Runs[0].H != s.H) ? "The last session was at another resolution, so it doesn't count." : "";
            t.Skipped = no; if (no.Length == 0) t.Runs.Add(new ProveRun { At = s.Start, On = on, Fps = s.Fps, Low = s.Low, Seconds = s.Seconds, W = s.W, H = s.H, Build = s.Build, Driver = s.Driver });
            if (t.Full) Finish(c); else { Put(c, t, t.Next); c.SaveNow(); }
        }

        /// <summary>Puts the setting back how it was and keeps what was found out.</summary>
        public static void Finish(AppController c)
        {
            var p = c.Settings.Prove; var t = p.Now; if (t == null) return; Put(c, t, t.Was); t.Done = true; p.Now = null; if (t.Runs.Any(r => r.On) && t.Runs.Any(r => !r.On)) { p.Past.Insert(0, t); if (p.Past.Count > 12) p.Past.RemoveRange(12, p.Past.Count - 12); } c.SaveNow();
        }

        /// <summary>Another two sessions, when it was too close to call.</summary>
        public static void More(AppController c, ProveTest t) { var p = c.Settings.Prove; if (p.Now != null || t.Each >= 8) return; p.Past.Remove(t); t.Each++; t.Done = false; t.Was = Find(t.What).Get(c); p.Now = t; Put(c, t, t.Next); c.SaveNow(); }

        static readonly double[] T90 = { 0, 6.31, 2.92, 2.35, 2.13, 2.02, 1.94, 1.89, 1.86, 1.83, 1.81, 1.80, 1.78, 1.77, 1.76 };
        /// <summary>
        /// Whether the difference is bigger than what your evenings differ anyway. "Give" is how far off the number can be,
        /// in percent (nine times out of ten).
        /// </summary>
        public static ProveResult Judge(List<ProveRun> runs)
        {
            var a = runs.Where(r => r.On).ToList(); var b = runs.Where(r => !r.On).ToList(); var o = new ProveResult { Is = Verdict.Unclear }; if (a.Count == 0 || b.Count == 0) { o.Words = "Not enough sessions yet."; return o; }
            o.On = a.Average(r => r.Fps); o.Off = b.Average(r => r.Fps); o.LowOn = a.Average(r => r.Low); o.LowOff = b.Average(r => r.Low); o.Percent = (o.On / o.Off - 1) * 100;
            double Sq(List<ProveRun> l) { double m = l.Average(r => r.Fps); return l.Sum(r => (r.Fps - m) * (r.Fps - m)); } int df = a.Count + b.Count - 2; double mean = (o.On + o.Off) / 2, sd = df > 0 ? Math.Sqrt((Sq(a) + Sq(b)) / df) : mean; sd = Math.Max(sd, mean * .015); // two evenings are never exactly alike, whatever three of them say
            o.Give = df < 1 ? 100 : T90[Math.Min(df, T90.Length - 1)] * sd * Math.Sqrt(1.0 / a.Count + 1.0 / b.Count) / o.Off * 100; string nums = Math.Round(o.On) + " FPS with it, " + Math.Round(o.Off) + " without"; double p = Math.Abs(o.Percent);
            if (df >= 2 && p > o.Give && p >= 2) { o.Is = o.Percent > 0 ? Verdict.Helps : Verdict.Hurts; o.Words = nums + ". That's " + Math.Round(p) + "% " + (o.Percent > 0 ? "more" : "less") + ", and more than your evenings differ by themselves."; }
            else if (df >= 2 && p + o.Give <= 6) { o.Is = Verdict.Nothing; o.Words = nums + ". If it does anything, it's less than " + Math.Ceiling(p + o.Give) + "%. You won't notice that."; }
            else o.Words = nums + ". Your sessions differ too much from each other to say: it could be " + Math.Round(o.Give) + "% either way.";
            if (runs.Select(r => r.Build).Where(x => x.Length > 0).Distinct().Count() > 1) o.Note = "The game was updated in between, which can matter more than this setting."; else if (runs.Select(r => r.Driver).Where(x => x.Length > 0).Distinct().Count() > 1) o.Note = "The graphics driver changed in between, which can matter more than this setting."; return o;
        }
        public static string Headline(ProveTest t, ProveResult r) { string n = Find(t.What)?.Name ?? t.What; return r.Is == Verdict.Helps ? "\"" + n + "\" helps" : r.Is == Verdict.Hurts ? "\"" + n + "\" costs FPS" : r.Is == Verdict.Nothing ? "\"" + n + "\" does nothing here" : "Too close to call"; }

        // ---------------- on the History page ----------------

        static string what = "", game = ""; static int each = 3;
        /// <summary>One dot per session: filled when the setting was on, with its FPS under it.</summary>
        sealed class Dots : Row
        {
            readonly ProveTest t; public Dots(ProveTest t) { this.t = t; H = 74; } public override void Layout(RectangleF r) => Bounds = r;
            protected override void PaintSelf(Graphics g)
            {
                int n = t.Each * 2; float w = Math.Min(64 * S, Bounds.Width / n), d = 22 * S;
                for (int i = 0; i < n; i++)
                {
                    float cx = Bounds.X + w * i + w / 2; var o = new RectangleF(cx - d / 2, Bounds.Y + 12 * S, d, d); var r = i < t.Runs.Count ? t.Runs[i] : null; bool next = i == t.Runs.Count && !t.Done; if (i > 0) using (var p = new Pen(Theme.White(24), 1.5f * S)) g.DrawLine(p, cx - w + d / 2, o.Y + d / 2, cx - d / 2, o.Y + d / 2);
                    if (r != null) { if (r.On) using (var b = new SolidBrush(Theme.Accent)) g.FillEllipse(b, o); else using (var p = new Pen(Theme.Accent, 2 * S)) g.DrawEllipse(p, RectangleF.Inflate(o, -S, -S)); Theme.Txt(g, Math.Round(r.Fps).ToString(), Theme.F(12, semibold: true), Theme.Text, new RectangleF(cx - w / 2, o.Bottom + 5 * S, w, 16 * S), Theme.H.Center); Theme.Txt(g, r.On ? "on" : "off", Theme.F(11), Theme.TextDim, new RectangleF(cx - w / 2, o.Bottom + 20 * S, w, 15 * S), Theme.H.Center); }
                    else { using (var p = new Pen(next ? Theme.Green : Theme.White(34), (next ? 2 : 1.4f) * S)) g.DrawEllipse(p, RectangleF.Inflate(o, -S, -S)); if (next) Theme.Txt(g, t.Next ? "next: on" : "next: off", Theme.F(11), Theme.Green, new RectangleF(cx - w / 2 - 8 * S, o.Bottom + 5 * S, w + 16 * S, 16 * S), Theme.H.Center); }
                }
            }
        }

        public static void Fill(AppController c, Section s, Action again, Func<Func<string>, Func<IEnumerable<(string, bool, Action)>>, Button> pick)
        {
            var p = c.Settings.Prove; var t = p.Now; if (Native.IsWindows && !FpsMeter.Allowed) s.AddRow(new ControlRow("It needs the FPS counter", () => "Windows wants your permission for that once.", new Button { Text = "Allow", Style = BtnStyle.Primary, OnClick = () => Ui.Form.ShowPage(PageId.Stats) }, 90, 36));
            if (t != null)
            {
                string g = GameWatch.Pretty(t.Game); s.AddRow(new ControlRow(Find(t.What).Name + " in " + g, () => t.Skipped.Length > 0 ? t.Skipped : t.Runs.Count == 0 ? "Just play " + g + " for 10 minutes or more. It's switched for you after each session." : t.Runs.Count + " of " + t.Each * 2 + " sessions done. Play on.", new Button { Text = "Stop", Style = BtnStyle.Ghost, OnClick = () => Ui.Form.Confirm("Stop the test?", "The setting goes back to how it was." + (t.Runs.Any(r => r.On) && t.Runs.Any(r => !r.On) ? " What's known so far is kept." : ""), "Stop", () => { Finish(c); again(); }) }, 80, 34)); s.AddRow(new Dots(t));
            }
            else
            {
                var can = Things.Where(x => { try { return x.There(c); } catch { return false; } }).ToList(); if (can.Count == 0 || c.Settings.Games.Count == 0) { s.AddRow(new ControlRow("Add a game first", () => "It needs one of your games to test in.", new Button { Text = "Games", Style = BtnStyle.Secondary, OnClick = () => Ui.Form.ShowPage(PageId.Games) }, 90, 36)); return; }
                if (can.All(x => x.Id != what)) what = can[0].Id; if (!GameWatch.Matches(c.Settings.Games, game)) game = c.History.All.LastOrDefault(x => GameWatch.Matches(c.Settings.Games, x.Game))?.Game ?? c.Settings.Games[0];
                s.AddRow(new ControlRow("Does this help?", null, pick(() => Find(what).Name, () => can.Select(x => (x.Name, x.Id == what, (Action)(() => { what = x.Id; again(); })))), 230, 38)); s.AddRow(new ControlRow("In", null, pick(() => GameWatch.Pretty(game), () => c.Settings.Games.Select(x => (GameWatch.Pretty(x), x == game, (Action)(() => { game = x; again(); })))), 230, 38));
                s.AddRow(new ChoiceRow("Sessions", 3, 34, 3, i => new[] { "4, a quick look", "6, usual", "10, to be sure" }[i], i => each == new[] { 2, 3, 5 }[i], i => { each = new[] { 2, 3, 5 }[i]; again(); }));
                s.AddRow(new ControlRow("Ready", () => "Switched on for some sessions and off for others. You only play.", new Button { Text = "Start", Style = BtnStyle.Primary, OnClick = () => { Start(c, what, game, each); again(); Ui.Form.ShowToast("Now play " + GameWatch.Pretty(game) + " like you always do"); } }, 90, 36));
            }
            foreach (var o in p.Past.Take(3))
            {
                var x = o; var r = Judge(x.Runs); int level = r.Is == Verdict.Hurts ? 2 : r.Is == Verdict.Unclear ? 1 : 0; string name = Headline(x, r); bool now = false; try { now = Find(x.What).Get(c); } catch { } bool want = r.Is != Verdict.Hurts; string button = r.Is == Verdict.Unclear ? t == null && x.Each < 8 ? "2 more" : "" : r.Is == Verdict.Nothing || now == want ? "" : want ? "Switch on" : "Switch off";
                s.AddRow(new FindingRow(new Finding { Title = name, Level = level, Text = GameWatch.Pretty(x.Game) + ": " + r.Words + (r.Note.Length > 0 ? " " + r.Note : ""), Button = button }, button.Length == 0 ? (Action)null : () => { if (r.Is == Verdict.Unclear) More(c, x); else Find(x.What).Set(c, want); again(); }));
            }
        }
    }
}
