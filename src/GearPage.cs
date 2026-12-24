using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace Vivid
{
    /// <summary>What you play with: the devices, the programs that come with them, and Windows' settings for both.</summary>
    public sealed class GearPage : FlowPage
    {
        static GearFacts facts; static List<GearNote> notes = new List<GearNote>(); static int job; bool read, showFine; Hero hero; readonly Dictionary<string, bool> on = new Dictionary<string, bool>(); int done, total;
        public GearPage() { Title = "Gear"; Subtitle = "Your mouse, keyboard, controller, headset and screen, and the programs that run them."; Split = 0.55f; }
        public static void Demo(GearFacts f) { facts = f; notes = GearAdvice.Look(f, Ctl.Settings.Gear); }

        static Icons.Drawer IconOf(GearKind k) => k == GearKind.Mouse ? Icons.Mouse : k == GearKind.Keyboard ? Icons.Keyboard : k == GearKind.Pad ? Icons.Pad : k == GearKind.Sound ? Icons.Speaker : k == GearKind.Mic ? Icons.Mic : (Icons.Drawer)Icons.Monitor;
        static string About(GearThing t)
        {
            string l = t.Note.Length > 0 ? t.Note : t.Link == GearLink.Bluetooth ? "Bluetooth" : t.Link == GearLink.Receiver ? "Wireless" : t.Link == GearLink.Cable ? "USB" : t.Kind == GearKind.Sound ? "What you hear with" : t.Kind == GearKind.Mic ? "Microphone in use" : "Connected";
            if (t.Kind == GearKind.Mouse && Ctl.Settings.Gear.Rates.TryGetValue(t.Id, out int r) && r > 0) l += "  ·  " + r + " Hz"; return l;
        }

        void ReadSwitches() { on.Clear(); foreach (var t in Switches()) on[t.Id] = Ctl.Boost.IsOn(t); var l = Ctl.Boost.UsableGear.Where(t => t.Recommended).ToList(); total = l.Count; done = l.Count(t => on[t.Id]); }
        static IEnumerable<Tweak> Switches() => new[] { Booster.Tweaks.First(t => t.Id == "mouse") }.Concat(Ctl.Boost.UsableGear);

        public void Look()
        {
            if (!Native.IsWindows) return; int my = ++job; var pad = Ctl.Pads.Pad; bool clips = Ctl.Settings.Clips.On; var c = Ctl;
            BoostPage.Work(() => { var f = GearReader.Read(c, pad, clips); return () => { if (my != job) return; string was = State(); facts = f; notes = GearAdvice.Look(f, c.Settings.Gear); if (Ui.Form.Current == PageId.Gear && State() != was) Rebuild(); }; });
        }
        static string State() => facts == null ? "" : string.Join("|", facts.Things.Select(t => t.Kind + t.Name + t.Note + t.Link)) + "#" + string.Join("|", facts.Programs.Select(p => p.Soft.Name + p.Running + p.Starts?.On)) + "#" + string.Join("|", notes.Select(n => n.Id + n.Level + n.Text));

        sealed class Hero : Widget
        {
            readonly GearPage page; readonly Button set, undo;
            public Hero(GearPage p)
            {
                page = p; set = Add(new Button { TextFn = () => All ? "All set" : "Set up my gear", Icon = Icons.Bolt, IconSize = 16, Style = BtnStyle.Primary, EnabledWhen = () => !All, OnClick = () => { bool ok = Ctl.Boost.GearAll(); page.ReadSwitches(); Ui.Form.ShowToast(ok ? "Your gear is set up. Undo puts it all back" : "Windows blocked some of the changes"); Ui.Invalidate(); } });
                undo = Add(new Button { Text = "Undo", Icon = Icons.Reset, IconSize = 14, Style = BtnStyle.Ghost, EnabledWhen = () => Ctl.Boost.CanUndoGear, Hint = "Puts back every setting this page changed", OnClick = () => { Ui.Form.ShowToast(Ctl.Boost.UndoGear() ? "Everything is back how it was" : "Some settings couldn't be put back"); page.ReadSwitches(); Ui.Invalidate(); } });
            }
            bool All => page.done >= page.total; const float TextW = 330;
            public void Layout(RectangleF r) { Bounds = r; float x = r.X + 158 * S, y = r.Bottom - 62 * S; set.Bounds = new RectangleF(x, y, 162 * S, 40 * S); undo.Bounds = new RectangleF(set.Bounds.Right + 6 * S, y, 94 * S, 40 * S); }
            protected override void PaintSelf(Graphics g)
            {
                var r = Bounds; Theme.Card(g, r, 20); float d = 104 * S, t = Anim.To(this, "ring", page.total == 0 ? 0 : page.done / (float)page.total, 7f); var ring = new RectangleF(r.X + 28 * S, r.Y + (r.Height - d) / 2, d, d); using (var p = new Pen(Theme.White(22), 8 * S)) g.DrawEllipse(p, ring);
                if (t > .005f) using (var b = Theme.Gradient(RectangleF.Inflate(ring, 6 * S, 6 * S), Theme.AccentLight, Theme.AccentEnd, 90f)) using (var p = new Pen(b, 8 * S) { StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawArc(p, ring, -90, 359.9f * t);
                Theme.Txt(g, page.done + " of " + page.total, Theme.F(19, semibold: true), Theme.Text, new RectangleF(ring.X, ring.Y + 28 * S, d, 28 * S), Theme.H.Center); Theme.Txt(g, "set", Theme.F(12.5f), Theme.TextMuted, new RectangleF(ring.X, ring.Y + 54 * S, d, 20 * S), Theme.H.Center);
                int bad = notes.Count(n => n.Level > 0); float x = r.X + 158 * S, w = TextW * S; Theme.Txt(g, All ? "Windows is set up for your gear" : page.total - page.done == 1 ? "One setting left" : page.total - page.done + " settings left", Theme.F(19, semibold: true), Theme.Text, new RectangleF(x, r.Y + 24 * S, w, 28 * S));
                Theme.Txt(g, facts == null ? "Looking at what's connected…" : bad == 0 ? "Nothing else to improve right now." : bad == 1 ? "And one thing to look at below." : "And " + bad + " things to look at below.", Theme.F(13), Theme.TextMuted, new RectangleF(x, r.Y + 54 * S, w, 22 * S));
                // what's connected, as tiles
                var l = Shown(); float x0 = x + w + 24 * S, room = r.Right - 18 * S - x0; if (room < 200 * S || l.Count == 0) return; int cols = room > 520 * S ? 3 : 2, rows = 2; float gap = 9 * S, tw = (room - (cols - 1) * gap) / cols, th = (r.Height - 36 * S - gap) / rows;
                for (int i = 0; i < l.Count && i < cols * rows; i++)
                {
                    var q = new RectangleF(x0 + i % cols * (tw + gap), r.Y + 18 * S + i / cols * (th + gap), tw, th); Theme.FillRound(g, q, 13 * S, Theme.White(10)); Theme.StrokeRound(g, q, 13 * S, Theme.White(18), Math.Max(1, S)); float s = 22 * S; IconOf(l[i].Kind)(g, new RectangleF(q.X + 14 * S, q.Y + (q.Height - s) / 2, s, s), Theme.Accent);
                    float tx = q.X + 48 * S, tw2 = q.Right - tx - 8 * S; Theme.Txt(g, Fits(l[i].Brand.Length > 0 && l[i].Name.StartsWith(l[i].Brand + " ") && l[i].Name.Length > 18 ? l[i].Name.Substring(l[i].Brand.Length + 1) : l[i].Name, Theme.F(13.5f, semibold: true), tw2), Theme.F(13.5f, semibold: true), Theme.Text, new RectangleF(tx, q.Y + q.Height / 2 - 20 * S, tw2, 20 * S)); Theme.Txt(g, About(l[i]), Theme.F(12), l[i].Link == GearLink.Bluetooth ? Theme.Amber : Theme.TextMuted, new RectangleF(tx, q.Y + q.Height / 2 + S, tw2, 18 * S));
                }
            }
            internal static string Fits(string s, Font f, float w) { if (Theme.Measure(s, f).Width <= w) return s; for (int n = s.Length - 1; n > 3; n--) { string c = s.Substring(0, n).TrimEnd() + "…"; if (Theme.Measure(c, f).Width <= w) return c; } return s; }
            static List<GearThing> Shown() { if (facts == null) return new List<GearThing>(); var first = new List<GearThing>(); foreach (GearKind k in new[] { GearKind.Mouse, GearKind.Keyboard, GearKind.Screen, GearKind.Sound, GearKind.Pad, GearKind.Mic }) first.AddRange(facts.Things.Where(t => t.Kind == k).OrderByDescending(t => t.Main).Take(1)); return first.Concat(facts.Things.Except(first)).ToList(); }
        }

        void Fix(GearNote n)
        {
            if (n.Fix == GearFix.Boost) Ui.Form.ShowPage(PageId.Boost); else if (n.Fix == GearFix.Sound) Ui.Form.ShowPage(PageId.Sound); else if (n.Fix == GearFix.Controller) Ui.Form.ShowPage(PageId.Pad); else if (n.Fix == GearFix.Test) Test(n.Id.StartsWith("k") ? 1 : 0);
        }
        void Test(int tab) => Ui.Form.OpenDialog(new GearTestDialog(tab, () => { if (facts != null) notes = GearAdvice.Look(facts, Ctl.Settings.Gear); Rebuild(); }));

        ControlRow Row(string id) { var t = Switches().FirstOrDefault(x => x.Id == id); return t == null ? null : SwitchRow(t.Title, () => t.Desc, () => on.TryGetValue(t.Id, out bool v) && v, v => { if (!Ctl.Boost.Set(t, v)) Ui.Form.ShowToast("Windows didn't allow that change"); ReadSwitches(); Ui.Invalidate(); }); }
        void Rows(Section s, params string[] ids) { foreach (var id in ids) { var r = Row(id); if (r != null) s.AddRow(r); } }

        protected override void BuildCards()
        {
            ReadSwitches(); hero = SetTop(new Hero(this), w => 176 * S, r => hero.Layout(r));
            var bad = notes.Where(n => n.Level > 0).ToList(); var fine = notes.Where(n => n.Level == 0).ToList(); var look = Card(0, "Check", facts == null ? "Looking…" : bad.Count == 0 ? "Nothing to improve" : "What to improve", Icons.Search, bad.Any(n => n.Level == 2) ? Theme.Red : bad.Count > 0 ? Theme.Amber : Theme.Green);
            foreach (var n in bad.Concat(showFine ? fine : new List<GearNote>())) { var x = n; look.AddRow(new FindingRow(new Finding { Id = x.Id, Level = x.Level, Title = x.Title, Text = x.Text, Button = x.Button }, x.Fix == GearFix.None ? null : (Action)(() => Fix(x)))); }
            if (fine.Count > 0) look.AddRow(new ControlRow(fine.Count == 1 ? "1 thing is fine" : fine.Count + " things are fine", null, new Button { Text = showFine ? "Hide" : "Show", Style = BtnStyle.Ghost, OnClick = () => { showFine = !showFine; Rebuild(); } }, 90, 34)); if (bad.Count == 0 && fine.Count == 0) look.AddRow(new ControlRow(facts == null ? "One moment" : "All good", () => facts == null ? "Asking Windows what's connected." : "Test your mouse and keyboard to be sure.", new Label(), 1, 1));

            var hand = Card(0, "Mouse, keyboard and USB", "How they feel", Icons.Mouse, Theme.Accent); Rows(hand, "mouse", "g.pointer", "g.ask", "g.repeat", "g.usb"); hand.FooterNote = () => "Set up my gear leaves the first two and the key repeat to you, because they change how your hand has to move.";
            var see = Card(0, "Sound and screen", "Around the game", Icons.Speaker, Theme.Blue); Rows(see, "g.ducking", "g.vrr", "g.autohdr");

            var test = Card(1, "Test", "See for yourself", Icons.Pulse, Theme.Green);
            test.AddRow(new ControlRow("Mouse", () => "How often it reports, buttons that click twice, and a wheel that jumps back.", new Button { Text = "Test", Style = BtnStyle.Primary, OnClick = () => Test(0) }, 96, 36));
            test.AddRow(new ControlRow("Keyboard", () => "Every key, how many work at once, and keys that type twice.", new Button { Text = "Test", Style = BtnStyle.Secondary, OnClick = () => Test(1) }, 96, 36));
            test.AddRow(new ControlRow("Screen", () => "Dead dots, ghosting, sharpness, dark shades and color bands, full screen.", new Button { Text = "Test", Style = BtnStyle.Secondary, OnClick = () => OpenScreen(0) }, 96, 36));
            test.AddRow(new ControlRow("Controller", () => "Stick drift, buttons, triggers and battery.", new Button { Text = "Open", Style = BtnStyle.Secondary, OnClick = () => Ui.Form.ShowPage(PageId.Pad) }, 96, 36));

            var soft = facts?.Programs ?? new List<GearProgram>(); var list = Card(1, "Programs", soft.Count == 0 ? "That come with your gear" : soft.Count(p => p.Running) + " running, " + TempFiles.Size(soft.Sum(p => p.Bytes)), Icons.Gear, Theme.Amber);
            foreach (var p in soft) { var x = p; Button b = null; b = new Button { Icon = Icons.More, IconSize = 18, Radius = 9, Style = BtnStyle.Ghost, OnClick = () => Menu(x, new PointF(b.Bounds.X, b.Bounds.Bottom + 4 * S)) }; list.AddRow(new ControlRow(x.Soft.Name, () => Say(x), b, 34, 34)); }
            if (soft.Count == 0) list.AddRow(new ControlRow(facts == null ? "Looking…" : "None found", () => "Programs like Synapse, G HUB, iCUE or Armoury Crate show up here, with what to set in them.", new Label(), 1, 1));
            list.FooterNote = () => AppInfo.Name + " can't change settings inside these programs or on the devices themselves, so it tells you which ones to look for.";
        }
        static string Say(GearProgram p) => (p.Running ? TempFiles.Size(p.Bytes) + " of memory" : "Not running") + (p.Starts != null && p.Starts.On ? ", starts with Windows" : "") + "." + (p.Soft.Tip.Length > 0 ? " " + p.Soft.Tip : "");

        void Menu(GearProgram p, PointF at)
        {
            var m = Ui.Form.NewMenu(); m.ShowCheckMargin = true; m.Items.Add(new ToolStripMenuItem("Open it", null, (s, e) => { try { Process.Start(new ProcessStartInfo(p.Path) { UseShellExecute = true }); } catch { Ui.Form.ShowToast("It couldn't be opened. Try the Start menu"); } }) { Enabled = p.Path.Length > 0 });
            if (p.Starts != null) m.Items.Add(new ToolStripMenuItem("Starts with Windows", null, (s, e) => { if (p.Starts.Shared) { BoostPage.OpenSettings("ms-settings:startupapps"); return; } if (StartupApps.Set(p.Starts, !p.Starts.On)) { notes = GearAdvice.Look(facts, Ctl.Settings.Gear); Ui.Form.ShowToast(p.Starts.On ? p.Soft.Name + " starts with Windows again" : p.Soft.Name + " stays closed from the next start"); Rebuild(); } else Ui.Form.ShowToast("Windows didn't allow that change"); }) { Checked = p.Starts.On });
            m.Items.Add("Windows' startup settings", null, (s, e) => BoostPage.OpenSettings("ms-settings:startupapps")); Ui.Form.ShowMenu(m, at);
        }

        public static void OpenScreen(int test)
        {
            var f = Ui.Form; string bad = ""; if (!GearScreen.Open(new GearScreen.Start { Test = test, Screen = Screen.FromControl(f).Bounds, Dpi = Theme.Dpi, Accent = Theme.AccentLight, Ink = Theme.Text, Dim = Theme.TextMuted, Bold = Theme.SemiboldFamily, Plain = Theme.RegularFamily, Closed = t => { bad = t; try { f.BeginInvoke(new Action(() => { if (bad.Length > 0) f.ShowToast(bad); f.Activate(); })); } catch { } } }) && Native.IsWindows) f.ShowToast("It's already open");
        }

        public override void Paint(Graphics g) { if (!read) { read = true; Look(); } base.Paint(g); }
        public override void Left() { read = false; job++; }
        public override void Refreshed() { ReadSwitches(); }
    }

    // ================================================================== mouse and keyboard test

    public sealed class GearTestDialog : Dialog
    {
        public RawGear Raw; int tab; readonly Action done; Button close, clear; readonly Button[] tabs = new Button[2]; readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 40 }; static AppController Ctl => Ui.Form.Ctl;
        // what's shown, copied over from the test's own thread
        double rate; int now, bins, steps, jumps, most, lastKey = -1; HashSet<int> held = new HashSet<int>(), seen = new HashSet<int>(), keysHeld = new HashSet<int>(), keysSeen = new HashSet<int>(); Dictionary<int, int> twice = new Dictionary<int, int>(), keysTwice = new Dictionary<int, int>(); string mouse = "", keyboard = ""; readonly List<int> line = new List<int>();
        public GearTestDialog(int tab, Action done) { this.tab = tab; this.done = done; W = 980; Hh = 560; }
        public override bool TakesKeys => true;

        public override void Build()
        {
            Children.Clear(); for (int i = 0; i < 2; i++) { int n = i; tabs[i] = Add(new Button { Text = i == 0 ? "Mouse" : "Keyboard", Icon = i == 0 ? Icons.Mouse : (Icons.Drawer)Icons.Keyboard, IconSize = 16, Style = BtnStyle.Subtle, Radius = 17, SelectedWhen = () => tab == n, OnClick = () => { tab = n; Ui.Invalidate(); } }); }
            clear = Add(new Button { Text = "Start over", Icon = Icons.Reset, IconSize = 14, Style = BtnStyle.Ghost, OnClick = () => { Raw?.Clear(); line.Clear(); Take(); } }); close = Add(new Button { Text = "Done", Style = BtnStyle.Primary, OnClick = () => Ui.Form.CloseDialog() });
        }
        public override void Opened() { if (Native.IsWindows) Raw = new RawGear(); timer.Tick += (s, e) => Take(); timer.Start(); }
        public void Demo(double hz, int[] keys, int[] pressed) { rate = hz; now = (int)hz; bins = 30; mouse = "x"; seen = new HashSet<int> { 0, 1, 2 }; held = new HashSet<int> { 0 }; steps = 24; jumps = 0; keysSeen = new HashSet<int>(keys); keysHeld = new HashSet<int>(pressed); most = 6; lastKey = pressed.Length > 0 ? pressed[0] : -1; var r = new Random(3); for (int i = 0; i < 60; i++) line.Add((int)(hz * (.94 + r.NextDouble() * .07))); }

        void Take()
        {
            var x = Raw; if (x == null) return; bool changed;
            lock (x.Gate)
            {
                changed = x.Rate.Bins != bins || x.Wheel.Steps != steps || x.Buttons.Presses + x.Keys.Presses != presses || !held.SetEquals(x.Buttons.Held) || !keysHeld.SetEquals(x.Keys.Held); if (!changed) return; if (x.Rate.Bins != bins && x.Rate.Bins > 0) { line.Add(x.Rate.Now); if (line.Count > 90) line.RemoveAt(0); }
                rate = x.Rate.Rate; now = x.Rate.Now; bins = x.Rate.Bins; steps = x.Wheel.Steps; jumps = x.Wheel.Jumps; presses = x.Buttons.Presses + x.Keys.Presses; held = new HashSet<int>(x.Buttons.Held); seen = new HashSet<int>(x.Buttons.Seen); twice = new Dictionary<int, int>(x.Buttons.Doubles);
                keysHeld = new HashSet<int>(x.Keys.Held); keysSeen = new HashSet<int>(x.Keys.Seen); keysTwice = new Dictionary<int, int>(x.Keys.Doubles); most = x.Keys.Most; lastKey = x.LastKey; mouse = x.Mouse; keyboard = x.Keyboard;
            }
            var g = Ctl.Settings.Gear; int s = bins >= 6 ? GearList.Speed(rate) : 0; if (mouse.Length > 0) { if (s > 0) g.Rates[mouse] = s; if (seen.Count > 0 && presses > 3) g.Doubles["m" + mouse] = twice.Values.Sum(); } if (keyboard.Length > 0 && keysSeen.Count > 3) g.Doubles["k" + keyboard] = keysTwice.Values.Sum(); Ui.Invalidate();
        }
        int presses;
        public override void Closed() { timer.Dispose(); Raw?.Dispose(); Raw = null; Ctl.SaveSoon(); done?.Invoke(); }

        public override void Layout(RectangleF full)
        {
            W = Math.Min(980, full.Width / S - 40); Hh = Math.Min(560, full.Height / S - 30); base.Layout(full); float p = 26 * S; tabs[0].Bounds = new RectangleF(Card.X + p, Card.Y + 20 * S, 112 * S, 36 * S); tabs[1].Bounds = new RectangleF(tabs[0].Bounds.Right + 8 * S, Card.Y + 20 * S, 134 * S, 36 * S);
            close.Bounds = new RectangleF(Card.Right - p - 110 * S, Card.Bottom - 58 * S, 110 * S, 40 * S); clear.Bounds = new RectangleF(close.Bounds.X - 138 * S, Card.Bottom - 58 * S, 128 * S, 40 * S);
        }

        protected override void PaintSelf(Graphics g)
        {
            base.PaintSelf(g); var r = new RectangleF(Card.X + 26 * S, Card.Y + 76 * S, Card.Width - 52 * S, Card.Height - 152 * S); if (tab == 0) MousePart(g, r); else KeyPart(g, r);
        }

        static void Fact(Graphics g, RectangleF r, string name, string value, string text, Color c)
        {
            Theme.FillRound(g, r, 14 * S, Theme.White(9)); Theme.StrokeRound(g, r, 14 * S, Theme.White(18), Math.Max(1, S)); Theme.Txt(g, name, Theme.F(12.5f), Theme.TextMuted, new RectangleF(r.X + 16 * S, r.Y + 11 * S, r.Width - 32 * S, 18 * S)); Theme.Txt(g, value, Theme.F(20, semibold: true), c, new RectangleF(r.X + 16 * S, r.Y + 30 * S, r.Width - 32 * S, 28 * S)); Theme.Txt(g, text, Theme.F(12), Theme.TextMuted, new RectangleF(r.X + 16 * S, r.Y + 59 * S, r.Width - 32 * S, r.Height - 64 * S), Theme.H.Left, false, true);
        }

        void MousePart(Graphics g, RectangleF r)
        {
            float mw = 210 * S; Mouse(g, new RectangleF(r.X + 20 * S, r.Y + 6 * S, mw - 40 * S, r.Height - 12 * S)); float x = r.X + mw + 20 * S, w = r.Right - x, gap = 12 * S, fh = 112 * S; int s = bins >= 6 ? GearList.Speed(rate) : 0;
            var big = new RectangleF(x, r.Y, w, r.Height - fh - gap); Theme.FillRound(g, big, 16 * S, Theme.White(9)); Theme.StrokeRound(g, big, 16 * S, Theme.White(18), Math.Max(1, S)); Theme.Txt(g, "Reports a second", Theme.F(13), Theme.TextMuted, new RectangleF(big.X + 20 * S, big.Y + 14 * S, 260 * S, 20 * S));
            Theme.Txt(g, s > 0 ? s.ToString() : "–", Theme.F(46, semibold: true), s == 0 ? Theme.TextDim : s >= 1000 ? Theme.Green : s >= 500 ? Theme.Amber : Theme.Red, new RectangleF(big.X + 20 * S, big.Y + 34 * S, 220 * S, 58 * S));
            Theme.Txt(g, s == 0 ? "Move the mouse in quick circles until a number shows." : s >= 1000 ? "As it should be. You see each movement within a thousandth of a second." : "Set the polling rate to 1000 in the program from its maker. " + (s <= 125 ? "Over Bluetooth it can't go higher." : ""), Theme.F(13), Theme.TextMuted, new RectangleF(big.X + 20 * S, big.Y + 96 * S, 210 * S, big.Height - 104 * S), Theme.H.Left, false, true);
            var plot = new RectangleF(big.X + 250 * S, big.Y + 22 * S, big.Width - 274 * S, big.Height - 44 * S); if (plot.Width > 80 * S)
            {
                double top = Math.Max(1000, line.Count > 0 ? line.Max() * 1.12 : 0); using (var p = new Pen(Theme.White(18), 1)) for (int i = 0; i <= 4; i++) { float y = plot.Bottom - plot.Height * i / 4; g.DrawLine(p, plot.X, y, plot.Right, y); }
                if (line.Count > 1) { var pts = line.Select((v, i) => new PointF(plot.Right - (line.Count - 1 - i) * plot.Width / 89, plot.Bottom - (float)(v / top) * plot.Height)).ToList(); var poly = new List<PointF>(pts) { new PointF(pts.Last().X, plot.Bottom), new PointF(pts[0].X, plot.Bottom) }; using (var b = Theme.Gradient(plot, Theme.WithAlpha(Theme.Accent, 60), Theme.WithAlpha(Theme.Accent, 0), 90f)) g.FillPolygon(b, poly.ToArray()); using (var p = new Pen(Theme.Accent, 2 * S) { LineJoin = LineJoin.Round }) g.DrawLines(p, pts.ToArray()); }
            }
            float fw = (w - 2 * gap) / 3; int dbl = twice.Values.Sum(); float fy = r.Bottom - fh;
            Fact(g, new RectangleF(x, fy, fw, fh), "Clicks twice by itself", seen.Count == 0 ? "–" : dbl == 0 ? "No" : dbl + (dbl == 1 ? " time" : " times"), seen.Count == 0 ? "Press each button about ten times." : dbl == 0 ? "Keep clicking to be sure." : "The switch is worn.", seen.Count == 0 ? Theme.TextDim : dbl == 0 ? Theme.Green : dbl > 1 ? Theme.Red : Theme.Amber);
            Fact(g, new RectangleF(x + fw + gap, fy, fw, fh), "Wheel", steps == 0 ? "–" : jumps == 0 ? "Steady" : "Jumps back", steps == 0 ? "Scroll one way for a while." : steps + " steps" + (jumps > 0 ? ", " + jumps + " the wrong way. Cleaning it with air can help." : "."), steps == 0 ? Theme.TextDim : jumps == 0 ? Theme.Green : jumps > 2 ? Theme.Red : Theme.Amber);
            Fact(g, new RectangleF(x + 2 * (fw + gap), fy, fw, fh), "Buttons", seen.Count + " of 5", "The ones you've pressed light up. Not every mouse has five.", Theme.Text);
        }

        void Mouse(Graphics g, RectangleF r)
        {
            float w = Math.Min(r.Width, r.Height * .58f), h = w / .58f; var m = new RectangleF(r.X + (r.Width - w) / 2, r.Y + (r.Height - h) / 2, w, h); Color Of(int b, int off = 16) => held.Contains(b) ? Theme.Accent : seen.Contains(b) ? Theme.WithAlpha(Theme.Accent, 90) : Theme.White(off);
            using (var body = Theme.Round(m, w * .46f)) { using (var b = Theme.Gradient(m, Theme.Mix(Theme.Surface3, Color.White, .05f), Theme.Surface2, 90f)) g.FillPath(b, body); var st = g.Save(); g.SetClip(body, CombineMode.Intersect); float mid = m.X + w / 2, split = m.Y + h * .42f; using (var b = new SolidBrush(Of(0))) g.FillRectangle(b, m.X, m.Y, w / 2 - 1.5f * S, split - m.Y); using (var b = new SolidBrush(Of(1))) g.FillRectangle(b, mid + 1.5f * S, m.Y, w / 2, split - m.Y); g.Restore(st); using (var p = new Pen(Theme.White(46), 1.4f * S)) g.DrawPath(p, body); }
            var wh = new RectangleF(m.X + w * .43f, m.Y + h * .13f, w * .14f, h * .16f); Theme.FillRound(g, wh, wh.Width / 2, Theme.Solid); Theme.FillRound(g, RectangleF.Inflate(wh, -2 * S, -2 * S), wh.Width / 2, Of(2, 60)); for (int i = 0; i < 2; i++) Theme.FillRound(g, new RectangleF(m.X - 4 * S, m.Y + h * (i == 0 ? .5f : .36f), 9 * S, h * .11f), 4 * S, Of(3 + i, 40));
        }

        // ---------------- keyboard ----------------

        struct Key { public string T; public float X, Y, W, H; public int Code; }
        static List<Key> board; const float Wide = 22.6f, Tall = 6.35f;
        /// <summary>A full keyboard by the numbers keys report, so it works with every language's letters.</summary>
        static List<Key> Board
        {
            get
            {
                if (board != null) return board; board = new List<Key>(); float x = 0, y = 0; void K(string t, int code, float w = 1, float h = 1) { board.Add(new Key { T = t, X = x, Y = y, W = w, H = h, Code = code }); x += w; } void Skip(float w) => x += w; void Line(string t, int from) { foreach (var s in t.Split(' ')) K(s, from++); }
                K("Esc", 1); Skip(1); Line("F1 F2 F3 F4", 0x3B); Skip(.5f); Line("F5 F6 F7 F8", 0x3F); Skip(.5f); Line("F9 F10", 0x43); K("F11", 0x57); K("F12", 0x58); Skip(.25f); K("Print", 0x137); K("Scroll", 0x46); K("Pause", 0x145);
                x = 0; y = 1.35f; K("`", 0x29); Line("1 2 3 4 5 6 7 8 9 0 - =", 2); K("Back", 0x0E, 2); Skip(.25f); K("Ins", 0x152); K("Home", 0x147); K("PgUp", 0x149); Skip(.35f); K("Num", 0x45); K("/", 0x135); K("*", 0x37); K("-", 0x4A);
                x = 0; y++; K("Tab", 0x0F, 1.5f); Line("Q W E R T Y U I O P [ ]", 0x10); K("\\", 0x2B, 1.5f); Skip(.25f); K("Del", 0x153); K("End", 0x14F); K("PgDn", 0x151); Skip(.35f); Line("7 8 9", 0x47); K("+", 0x4E, 1, 2);
                x = 0; y++; K("Caps", 0x3A, 1.75f); Line("A S D F G H J K L ; '", 0x1E); K("Enter", 0x1C, 2.25f); Skip(3.6f); Line("4 5 6", 0x4B);
                x = 0; y++; K("Shift", 0x2A, 2.25f); Line("Z X C V B N M , . /", 0x2C); K("Shift", 0x36, 2.75f); Skip(1.25f); K("↑", 0x148); Skip(1.35f); Line("1 2 3", 0x4F); K("Enter", 0x11C, 1, 2);
                x = 0; y++; K("Ctrl", 0x1D, 1.25f); K("Win", 0x15B, 1.25f); K("Alt", 0x38, 1.25f); K("Space", 0x39, 6.25f); K("Alt", 0x138, 1.25f); K("Win", 0x15C, 1.25f); K("Menu", 0x15D, 1.25f); K("Ctrl", 0x11D, 1.25f); Skip(.25f); K("←", 0x14B); K("↓", 0x150); K("→", 0x14D); Skip(.35f); K("0", 0x52, 2); K(".", 0x53);
                return board;
            }
        }
        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern int GetKeyNameTextW(int code, System.Text.StringBuilder to, int n);
        static readonly Dictionary<int, string> names = new Dictionary<int, string>();
        static string NameOf(int code) { if (names.TryGetValue(code, out var s)) return s; s = ""; if (Native.IsWindows) { var b = new System.Text.StringBuilder(40); if (GetKeyNameTextW((code & 0xFF) << 16 | ((code & 0x100) != 0 ? 1 << 24 : 0), b, 40) > 0) s = b.ToString(); } return names[code] = s; }

        void KeyPart(Graphics g, RectangleF r)
        {
            float u = Math.Min(r.Width / Wide, (r.Height - 124 * S) / Tall), x0 = r.X + (r.Width - Wide * u) / 2, y0 = r.Y + 4 * S, gap = Math.Max(1.5f, 2 * S);
            foreach (var k in Board)
            {
                var o = new RectangleF(x0 + k.X * u + gap / 2, y0 + k.Y * u + gap / 2, k.W * u - gap, k.H * u - gap); bool h = keysHeld.Contains(k.Code), s = keysSeen.Contains(k.Code), bad = keysTwice.ContainsKey(k.Code); Theme.FillRound(g, o, 6 * S, h ? Theme.Accent : bad ? Theme.WithAlpha(Theme.Red, 90) : s ? Theme.WithAlpha(Theme.Green, 46) : Theme.White(12)); Theme.StrokeRound(g, o, 6 * S, bad ? Theme.Red : s ? Theme.WithAlpha(Theme.Green, 120) : Theme.White(20), Math.Max(1, S));
                string t = k.T; if (t.Length == 1 && char.IsLetterOrDigit(t[0]) == false || t.Length == 1 && char.IsLetter(t[0])) { string n = NameOf(k.Code); if (n.Length == 1) t = n; } Theme.Txt(g, t, Theme.F(t.Length > 4 ? 9.5f : t.Length > 1 ? 10.5f : 13, semibold: true), h ? Theme.OnAccent : s ? Theme.Text : Theme.TextMuted, o, Theme.H.Center);
            }
            float fy = r.Bottom - 104 * S, w = (r.Width - 24 * S) / 3; int dbl = keysTwice.Values.Sum(), all = Board.Count; int hit = Board.Count(k => keysSeen.Contains(k.Code)); string worst = keysTwice.Count == 0 ? "" : NameOf(keysTwice.OrderByDescending(x => x.Value).First().Key);
            Fact(g, new RectangleF(r.X, fy, w, 104 * S), "Keys that work", hit + " of " + all, hit == 0 ? "Press every key once. Nothing you press is kept." : "Smaller keyboards don't have them all.", hit == 0 ? Theme.TextDim : Theme.Text);
            Fact(g, new RectangleF(r.X + w + 12 * S, fy, w, 104 * S), "Most at once", most == 0 ? "–" : most.ToString(), most == 0 ? "Hold as many as you can, like W, A, Shift and Space." : most >= 6 ? "Plenty for any game." : "Hold more. Under six can lose presses in games.", most == 0 ? Theme.TextDim : most >= 6 ? Theme.Green : Theme.Text);
            Fact(g, new RectangleF(r.X + 2 * (w + 12 * S), fy, w, 104 * S), "Types twice by itself", keysSeen.Count == 0 ? "–" : dbl == 0 ? "No" : dbl + (dbl == 1 ? " time" : " times"), dbl == 0 ? "Tap your game keys about ten times each." : (worst.Length > 0 ? worst + " is the worst. " : "") + "Clean under it first.", keysSeen.Count == 0 ? Theme.TextDim : dbl == 0 ? Theme.Green : dbl > 1 ? Theme.Red : Theme.Amber);
        }
    }
}
