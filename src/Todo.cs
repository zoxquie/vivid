using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace Vivid
{
    /// <summary>One thing that would make this PC better for games, and the page it's on.</summary>
    public sealed class TodoItem { public string Id { get; set; } = ""; public int Level { get; set; } = 1; public string Title { get; set; } = ""; public string Text { get; set; } = ""; public string Page { get; set; } = "Boost"; }

    public sealed class TodoSettings
    {
        /// <summary>What the last look found, so it's there as soon as the app opens.</summary>
        public List<TodoItem> Items { get; set; } = new List<TodoItem>();
        /// <summary>Things you said to leave alone.</summary>
        public List<string> Skip { get; set; } = new List<string>();
        /// <summary>When it last looked, seconds since 1970. 0: never.</summary>
        public long At { get; set; }
        public void Sanitize()
        {
            Items = (Items ?? new List<TodoItem>()).Where(i => i != null && !string.IsNullOrEmpty(i.Id) && !string.IsNullOrEmpty(i.Title) && Enum.TryParse(i.Page, out PageId _)).Take(30).ToList(); foreach (var i in Items) { i.Text = i.Text ?? ""; i.Level = Math.Max(1, Math.Min(2, i.Level)); }
            Skip = (Skip ?? new List<string>()).Where(x => !string.IsNullOrEmpty(x) && x.Length < 200).Distinct().Take(200).ToList();
        }
        public List<TodoItem> Left() => Items.Where(i => !Skip.Contains(i.Id)).ToList();
    }

    /// <summary>Puts what the Boost and Gear pages found on the Home page, the most important first.</summary>
    public static class Todo
    {
        public static List<TodoItem> Make(IEnumerable<Finding> pc, IEnumerable<GearNote> gear, int boostLeft, int gearLeft)
        {
            var l = new List<TodoItem>(); var p = pc.Where(f => f.Level > 0).ToList();
            foreach (var f in p) l.Add(new TodoItem { Id = "pc." + f.Id, Level = f.Level, Title = f.Title, Text = f.Text, Page = f.Fix == FixKind.Clean ? "Clean" : "Boost" });
            // the screen's speed is in both; a test you never did isn't a problem
            foreach (var n in gear.Where(n => n.Level > 0)) { if (n.Id.StartsWith("hz") && p.Any(f => f.Id == "hz")) continue; if (n.Button == "Test") continue; l.Add(new TodoItem { Id = "gear." + n.Id, Level = n.Level, Title = n.Title, Text = n.Text, Page = n.Fix == GearFix.Sound ? "Sound" : "Gear" }); }
            if (boostLeft > 0) l.Add(new TodoItem { Id = "boost", Level = 1, Title = boostLeft == 1 ? "One Windows setting can still help" : boostLeft + " Windows settings can still help", Text = "One click sets them, one click puts them back.", Page = "Boost" });
            if (gearLeft > 0) l.Add(new TodoItem { Id = "gear", Level = 1, Title = gearLeft == 1 ? "One setting left for your gear" : gearLeft + " settings left for your gear", Text = "For your mouse, keyboard, headset and screen.", Page = "Gear" });
            return l.OrderByDescending(i => i.Level).ToList(); // keeps the order inside a level
        }

        static bool looking; public static bool Stale;
        public static bool Looking => looking;
        /// <summary>Time for another look: never looked, it's been a while, or you were on a page where these get fixed.</summary>
        public static bool Due(TodoSettings t, long now) => t.At <= 0 || Stale || now - t.At > 6 * 3600 || now < t.At;
        static long Now => (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;

        /// <summary>Looks at the PC on another thread. Not while a game is in front.</summary>
        public static void Look(AppController c, Action done)
        {
            var t = c.Settings.Todo; if (looking || !Native.IsWindows || !Due(t, Now) || c.GameInFront) return; looking = true; Stale = false;
            var sys = c.Boost.Sys; string game = c.Settings.Games.FirstOrDefault() ?? "", path = game.Length == 0 ? "" : c.Runs.SetupFor(game).Path; var pad = c.Pads.Pad; bool clips = c.Settings.Clips.On; var gs = c.Settings.Gear;
            BoostPage.Work(() =>
            {
                var pc = new List<Finding>(); GearFacts facts = null; try { pc = PcCheck.Look(PcCheck.Read(sys, path, GameWatch.Pretty(game)), DateTime.Now); } catch (Exception ex) { Program.Log(ex, quiet: true); } try { facts = GearReader.Read(c, pad, clips); } catch (Exception ex) { Program.Log(ex, quiet: true); }
                return () =>
                {
                    looking = false; try { t.Items = Make(pc, facts == null ? new List<GearNote>() : GearAdvice.Look(facts, gs), Math.Max(0, c.Boost.Total - c.Boost.Done), c.Boost.UsableGear.Count(x => x.Recommended && !c.Boost.IsOn(x))); if ((c.Settings.Record || (c.Settings.Stats.On || c.Settings.Stats.Used) && c.Settings.Stats.Shows(StatKind.Fps)) && !FpsMeter.Allowed) t.Items.Add(new TodoItem { Id = "fps", Title = "FPS isn't counted yet", Text = "Windows wants your permission for that once. Until then the overlay shows a dash and History can't tell how smooth a game ran.", Page = "Stats" }); t.At = Now; t.Sanitize(); c.SaveSoon(); } catch (Exception ex) { Program.Log(ex, quiet: true); }
                    done();
                };
            });
        }
    }

    /// <summary>A colored dot, what it is, why, a button to its page and a cross to leave it alone.</summary>
    public sealed class TodoRow : Row
    {
        readonly TodoItem i; readonly Button go, no; const float Right = 142;
        public TodoRow(TodoItem i, Action skip)
        {
            this.i = i; Name = i.Title; go = Add(new Button { Text = "Show", Style = BtnStyle.Secondary, OnClick = () => { if (Enum.TryParse(i.Page, out PageId p)) Ui.Form.ShowPage(p); } });
            no = Add(new Button { Icon = Icons.WinClose, IconSize = 14, Radius = 9, Style = BtnStyle.Ghost, Hint = "Leave this alone", OnClick = skip });
        }
        public override float Measure(float w) { float h = 34 * S + Theme.Measure(i.Text, Theme.F(12.5f), w - (24 + Right) * S).Height + 12 * S; H = Math.Max(58, h / S); return H * S; }
        public override void Layout(RectangleF r) { Bounds = r; no.Bounds = new RectangleF(r.Right - 32 * S, r.Y + 12 * S, 32 * S, 34 * S); go.Bounds = new RectangleF(no.Bounds.X - 88 * S, r.Y + 11 * S, 82 * S, 36 * S); }
        protected override void PaintSelf(Graphics g)
        {
            var c = i.Level == 2 ? Theme.Red : Theme.Amber; float d = 8 * S; var at = new PointF(Bounds.X + 7 * S, Bounds.Y + 23 * S); Theme.RadialGlow(g, at, 11 * S, 11 * S, c, 70); using (var b = new SolidBrush(c)) g.FillEllipse(b, at.X - d / 2, at.Y - d / 2, d, d);
            float w = Bounds.Width - (24 + Right) * S; Theme.Txt(g, i.Title, Theme.F(14, semibold: true), Theme.Text, new RectangleF(Bounds.X + 24 * S, Bounds.Y + 12 * S, w, 21 * S)); Theme.Txt(g, i.Text, Theme.F(12.5f), Theme.TextMuted, new RectangleF(Bounds.X + 24 * S, Bounds.Y + 34 * S, w, Bounds.Height - 40 * S), Theme.H.Left, false, true);
        }
    }
}
