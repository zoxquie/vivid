using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;

namespace Vivid
{
    /// <summary>What your controller says, live: sticks, buttons, triggers and battery, with a test for stick drift.</summary>
    public sealed class ControllerPage : FlowPage
    {
        static PadWatch P => Ctl.Pads; static PadSettings T => Ctl.Settings.Pad; Hero hero; PadInfo built;
        static StickTest left = new StickTest(), right = new StickTest(); static double restFrom = -1; const double RestTime = 5; static readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew(); static bool rested;
        readonly List<(PointF l, PointF r)> trail = new List<(PointF, PointF)>();

        public ControllerPage() { Title = "Controller"; Subtitle = "Test your sticks and buttons, see the battery, and open the quick menu without a keyboard."; Split = 0.5f; Ctl.Pads.Moved += Moved; }
        static bool Resting => restFrom >= 0;

        void Moved()
        {
            if (Ui.Form == null || Ui.Form.Current != PageId.Pad) return; if (P.Pad != built) { left = new StickTest(); right = new StickTest(); rested = false; restFrom = -1; trail.Clear(); Rebuild(); return; }
            if (P.Pad == null) return; if (!Showing(PageId.Pad)) { P.Shown = false; return; } var s = P.Now;
            if (Resting) { double t = clock.Elapsed.TotalSeconds - restFrom; if (t > .4) { left.Rest(s.LX, s.LY); right.Rest(s.RX, s.RY); } if (t >= RestTime) { restFrom = -1; rested = true; Ui.Invalidate(); } }
            else { left.Reach(s.LX, s.LY); right.Reach(s.RX, s.RY); }
            trail.Add((new PointF(s.LX, s.LY), new PointF(s.RX, s.RY))); if (trail.Count > 26) trail.RemoveAt(0); Ui.Form.Invalidate(Rectangle.Ceiling(RectangleF.Inflate(hero.Bounds, 2, 2)));
        }
        public static void Demo(StickTest l, StickTest r) { left = l; right = r; rested = true; }
        void Rest() { left = new StickTest(); right = new StickTest(); rested = false; restFrom = clock.Elapsed.TotalSeconds; Ui.Invalidate(); }

        static string PowerText(PadPower p) => p == PadPower.Wired ? "On a cable" : p == PadPower.Full ? "Battery full" : p == PadPower.Medium ? "Battery half full" : p == PadPower.Low ? "Battery low" : p == PadPower.Empty ? "Battery almost empty" : "";

        /// <summary>The two sticks as big round scopes, and the controller itself between them.</summary>
        sealed class Hero : Widget
        {
            readonly ControllerPage page; public Hero(ControllerPage p) { page = p; }
            protected override void PaintSelf(Graphics g)
            {
                var r = Bounds; Theme.Card(g, r, 20); var pad = P.Pad;
                if (pad == null) { float d = 62 * S; Icons.Stick(g, new RectangleF(r.X + (r.Width - d) / 2, r.Y + 66 * S, d, d), Theme.TextDim); Theme.Txt(g, "No controller", Theme.F(20, semibold: true), Theme.Text, new RectangleF(r.X, r.Y + 146 * S, r.Width, 28 * S), Theme.H.Center); Theme.Txt(g, "Plug one in or switch it on. Xbox, PlayStation and most others work.", Theme.F(13.5f), Theme.TextMuted, new RectangleF(r.X, r.Y + 176 * S, r.Width, 22 * S), Theme.H.Center); return; }
                var s = P.Now; float k = 190 * S, y = r.Y + 34 * S; Scope(g, new RectangleF(r.X + 34 * S, y, k, k), "Left stick", s.LX, s.LY, left, page.trail.Select(t => t.l)); Scope(g, new RectangleF(r.Right - 34 * S - k, y, k, k), "Right stick", s.RX, s.RY, right, page.trail.Select(t => t.r));
                float x0 = r.X + 34 * S + k + 16 * S, w = r.Right - 34 * S - k - 16 * S - x0; Theme.Txt(g, pad.Name, Theme.F(17, semibold: true), Theme.Text, new RectangleF(x0, r.Y + 22 * S, w, 24 * S), Theme.H.Center); string pw = PowerText(P.Power); var pc = P.Power == PadPower.Low || P.Power == PadPower.Empty ? Theme.Amber : P.Power == PadPower.Unknown ? Theme.TextMuted : Theme.Green;
                Theme.Txt(g, pw.Length > 0 ? pw : "Connected", Theme.F(12.5f), pc, new RectangleF(x0, r.Y + 47 * S, w, 18 * S), Theme.H.Center); Body(g, new RectangleF(x0 + w / 2 - 170 * S, r.Y + 76 * S, 340 * S, 200 * S), s, pad.Sony);
            }

            static void Scope(Graphics g, RectangleF o, string name, float x, float y, StickTest t, IEnumerable<PointF> trail)
            {
                float cx = o.X + o.Width / 2, cy = o.Y + o.Height / 2, rad = o.Width / 2; using (var b = new SolidBrush(Theme.Black(80))) g.FillEllipse(b, o); using (var p = new Pen(Theme.White(34), Math.Max(1, 1.2f * S))) g.DrawEllipse(p, o);
                using (var p = new Pen(Theme.White(16), Math.Max(1, S))) { g.DrawLine(p, cx - rad, cy, cx + rad, cy); g.DrawLine(p, cx, cy - rad, cx, cy + rad); float h = rad * .5f; g.DrawEllipse(p, cx - h, cy - h, 2 * h, 2 * h); }
                // how far it got in each direction
                using (var b = new SolidBrush(Theme.WithAlpha(Theme.Accent, 26))) using (var p = new Pen(Theme.WithAlpha(Theme.Accent, 130), 1.6f * S)) for (int i = 0; i < 36; i++) if (t.Edge[i] > 0) { double a0 = i / 36.0 * 2 * Math.PI, a1 = (i + 1) / 36.0 * 2 * Math.PI; float e = Math.Min(1.05f, t.Edge[i]) * rad; var q0 = new PointF(cx + (float)Math.Cos(a0) * e, cy - (float)Math.Sin(a0) * e); var q1 = new PointF(cx + (float)Math.Cos(a1) * e, cy - (float)Math.Sin(a1) * e); g.FillPolygon(b, new[] { new PointF(cx, cy), q0, q1 }); g.DrawLine(p, q0, q1); }
                if (rested && t.Count > 0) { float z = Math.Max(3 * S, t.Most * rad); var c = t.Level == 0 ? Theme.Green : t.Level == 1 ? Theme.Amber : Theme.Red; using (var b = new SolidBrush(Theme.WithAlpha(c, 60))) g.FillEllipse(b, cx - z, cy - z, 2 * z, 2 * z); }
                var l = trail.ToList(); for (int i = 1; i < l.Count; i++) using (var p = new Pen(Theme.WithAlpha(Theme.AccentLight, 110 * i / l.Count), 3 * S) { StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawLine(p, cx + l[i - 1].X * rad, cy - l[i - 1].Y * rad, cx + l[i].X * rad, cy - l[i].Y * rad);
                float d = 15 * S; var at = new PointF(cx + x * rad, cy - y * rad); using (var b = new SolidBrush(Theme.WithAlpha(Theme.Accent, 60))) g.FillEllipse(b, at.X - d, at.Y - d, 2 * d, 2 * d); using (var b = new SolidBrush(Theme.AccentLight)) g.FillEllipse(b, at.X - d / 2, at.Y - d / 2, d, d);
                Theme.Txt(g, name, Theme.F(13, semibold: true), Theme.Text, new RectangleF(o.X, o.Bottom + 9 * S, o.Width, 18 * S), Theme.H.Center); Theme.Txt(g, (x * 100).ToString("0") + "%  ·  " + (y * 100).ToString("0") + "%", Theme.F(12), Theme.TextMuted, new RectangleF(o.X, o.Bottom + 27 * S, o.Width, 18 * S), Theme.H.Center);
            }

            /// <summary>A controller of our own design; whatever you press lights up.</summary>
            static void Body(Graphics g, RectangleF r, PadState s, bool sony)
            {
                float u = r.Width / 340; PointF At(float x, float y) => new PointF(r.X + x * u, r.Y + y * u); bool On(PadKeys k) => (s.Keys & k) != 0; Color Lit(bool on, int off = 30) => on ? Theme.Accent : Theme.White(off);
                void Circle(float x, float y, float d, bool on, string t, Color? ink = null) { var o = new RectangleF(r.X + (x - d / 2) * u, r.Y + (y - d / 2) * u, d * u, d * u); using (var b = new SolidBrush(Lit(on, 22))) g.FillEllipse(b, o); using (var p = new Pen(Theme.White(on ? 90 : 40), Math.Max(1, u))) g.DrawEllipse(p, o); if (t != null) Theme.Txt(g, t, Theme.F(d * .46f * u / S, semibold: true), on ? Theme.OnAccent : ink ?? Theme.TextMuted, o, Theme.H.Center); }
                for (int i = 0; i < 2; i++)
                {
                    float x = i == 0 ? 52 : 216, v = i == 0 ? s.LT : s.RT; var t = new RectangleF(r.X + x * u, r.Y + 2 * u, 72 * u, 13 * u); Theme.FillRound(g, t, 6 * u, Theme.White(24)); if (v > .03f) Theme.FillRound(g, new RectangleF(t.X, t.Y, Math.Max(10 * u, t.Width * v), t.Height), 6 * u, Theme.Accent);
                    Theme.FillRound(g, new RectangleF(r.X + (x - 6) * u, r.Y + 20 * u, 84 * u, 13 * u), 6 * u, Lit(On(i == 0 ? PadKeys.LB : PadKeys.RB)));
                }
                using (var p = new GraphicsPath())
                {
                    p.AddBeziers(new[] { At(70, 40), At(120, 30), At(220, 30), At(270, 40), At(312, 48), At(328, 118), At(332, 160), At(335, 196), At(300, 204), At(282, 176), At(266, 152), At(250, 142), At(228, 142), At(190, 142), At(150, 142), At(112, 142), At(90, 142), At(74, 152), At(58, 176), At(40, 204), At(5, 196), At(8, 160), At(12, 118), At(28, 48), At(70, 40) }); p.CloseFigure();
                    using (var b = Theme.Gradient(r, Theme.Mix(Theme.Surface3, Color.White, .05f), Theme.Surface2, 90)) g.FillPath(b, p); using (var q = new Pen(Theme.White(46), 1.4f * u)) g.DrawPath(q, p);
                }
                void Stick(float x, float y, float dx, float dy, bool on) { Circle(x, y, 50, false, null); Circle(x + dx * 9, y - dy * 9, 34, on, null); }
                if (sony) { Stick(120, 118, s.LX, s.LY, On(PadKeys.L3)); Pad4(78, 78); } else { Stick(78, 78, s.LX, s.LY, On(PadKeys.L3)); Pad4(120, 118); } Stick(220, 118, s.RX, s.RY, On(PadKeys.R3));
                void Pad4(float x, float y)
                {
                    foreach (var (dx, dy, k) in new[] { (0, -1, PadKeys.Up), (0, 1, PadKeys.Down), (-1, 0, PadKeys.Left), (1, 0, PadKeys.Right) }) { float w = 15; var o = new RectangleF(r.X + (x + dx * 15 - w / 2) * u, r.Y + (y + dy * 15 - w / 2) * u, w * u, w * u); Theme.FillRound(g, o, 3.5f * u, Lit(On(k), 40)); }
                    Theme.FillRound(g, new RectangleF(r.X + (x - 7.5f) * u, r.Y + (y - 7.5f) * u, 15 * u, 15 * u), 2 * u, Theme.White(40));
                }
                Circle(262, 98, 22, On(PadKeys.A), sony ? "×" : "A", Theme.Hex("#7ED67A")); Circle(284, 78, 22, On(PadKeys.B), sony ? "○" : "B", Theme.Hex("#FF7E7E")); Circle(240, 78, 22, On(PadKeys.X), sony ? "□" : "X", Theme.Hex("#6FB6FF")); Circle(262, 58, 22, On(PadKeys.Y), sony ? "△" : "Y", Theme.Hex("#FFD166"));
                Circle(148, 76, 14, On(PadKeys.View), null); Circle(192, 76, 14, On(PadKeys.Menu), null);
            }
        }

        static string[] Combos => new[] { "View + Menu", "Both sticks in", "Hold View" };

        protected override void BuildCards()
        {
            built = P.Pad; hero = SetTop(new Hero(this), w => 296 * S, r => hero.Bounds = r); bool has = built != null;
            var sticks = Card(0, "Sticks", "Do they drift?", Icons.Stick, Theme.Accent); Ui.Form.Ctl.Pads.Sync();
            string Result(StickTest t) => Resting ? "Don't touch it…" : rested ? t.Words : t == left ? "Let go of both sticks and press Test." : "Takes five seconds.";
            sticks.AddRow(new ControlRow("Drift test", () => Resting ? "Hands off the sticks for a moment." : "Shows where the sticks rest when nobody touches them.", new Button { TextFn = () => Resting ? "Testing… " + Math.Ceiling(Math.Max(0, RestTime - (clock.Elapsed.TotalSeconds - restFrom))) : rested ? "Test again" : "Test", Icon = Icons.Pulse, IconSize = 16, Style = BtnStyle.Primary, EnabledWhen = () => P.Pad != null && !Resting, OnClick = Rest }, 126, 38));
            sticks.AddRow(new TextRow("Left stick", () => Result(left), () => rested ? left.Level : -1)); sticks.AddRow(new TextRow("Right stick", () => Result(right), () => rested ? right.Level : -1));
            string Round(StickTest t) => !t.Around ? "not all the way round yet" : t.Weakest >= .97f ? "reaches the edge everywhere" : "reaches " + Math.Round(t.Weakest * 100) + "% at the weakest side";
            sticks.AddRow(new ControlRow("All the way out", () => "Turn both sticks in full circles. Left " + Round(left) + ", right " + Round(right) + ".", new Button { Text = "Clear", Style = BtnStyle.Secondary, OnClick = () => { Array.Clear(left.Edge, 0, 36); Array.Clear(right.Edge, 0, 36); Ui.Invalidate(); } }, 84, 38));
            sticks.FooterNote = () => "Drift comes from worn parts. A dead zone in the game hides it; new stick modules fix it. Some controllers hide a small part of it themselves.";

            var menu = Card(1, "Quick menu", "From the controller", Icons.List, Theme.Blue);
            menu.AddRow(SwitchRow("Open it with the controller", () => "While a game is in front.", () => T.Menu, v => { T.Menu = v; P.Sync(); Ctl.SaveSoon(); Rebuild(); }));
            if (T.Menu) menu.AddRow(new ChoiceRow("Press", 3, 34, 3, i => Combos[i], i => T.Combo == i, i => { T.Combo = i; Ctl.SaveSoon(); Ui.Invalidate(); }));
            menu.AddRow(new ControlRow("What's in it", () => "D-pad or left stick to move and change, B closes.", new Button { Text = "Quick menu", Style = BtnStyle.Secondary, OnClick = () => Ui.Form.ShowPage(PageId.Quick) }, 118, 38));
            menu.FooterNote = () => (Ctl.Pads.Pad?.Sony == true ? "On PlayStation controllers View is Share or Create, and Menu is Options. " : "") + "The game still gets these presses too, because " + AppInfo.Name + " only reads the controller. Open it in a quiet moment.";

            var more = Card(1, "Battery and buzz", "The rest", Icons.Power, Theme.Amber);
            more.AddRow(SwitchRow("Tell me when the battery is low", () => "One message over the game.", () => T.Battery, v => { T.Battery = v; P.Sync(); Ctl.SaveSoon(); Ui.Invalidate(); }));
            if (!has || built.Xbox) more.AddRow(new ControlRow("Vibration", () => "The left side is the strong one, the right side the light one.", new Two(new Button { Text = "Left", Style = BtnStyle.Secondary, EnabledWhen = () => P.Pad != null, OnClick = () => P.Buzz(.9f, 0, 500) }, new Button { Text = "Right", Style = BtnStyle.Secondary, EnabledWhen = () => P.Pad != null, OnClick = () => P.Buzz(0, .9f, 500) }), 156, 38));
            more.FooterNote = () => has && !built.Xbox ? "Windows only passes on the battery and vibration of Xbox-style controllers. Through Steam or DS4Windows this one counts as one." : "Windows gives the battery in four steps, not in percent.";
        }

        /// <summary>Two buttons next to each other.</summary>
        sealed class Two : Widget
        {
            readonly Button a, b; public Two(Button a, Button b) { this.a = Add(a); this.b = Add(b); } void Place() { float w = (Bounds.Width - 8 * S) / 2; a.Bounds = new RectangleF(Bounds.X, Bounds.Y, w, Bounds.Height); b.Bounds = new RectangleF(Bounds.Right - w, Bounds.Y, w, Bounds.Height); }
            public override void Paint(Graphics g) { Place(); base.Paint(g); } public override Widget HitTest(PointF p) { Place(); return base.HitTest(p); }
        }

        /// <summary>A name with a line or two of text, and a dot for good or bad.</summary>
        sealed class TextRow : Row
        {
            readonly string name; readonly Func<string> text; readonly Func<int> level; public TextRow(string n, Func<string> t, Func<int> l) { name = n; text = t; level = l; H = 66; } public override void Layout(RectangleF r) => Bounds = r;
            protected override void PaintSelf(Graphics g)
            {
                var r = Bounds; int l = level(); var c = l < 0 ? Theme.White(50) : l == 0 ? Theme.Green : l == 1 ? Theme.Amber : Theme.Red; using (var b = new SolidBrush(c)) g.FillEllipse(b, r.X + 2 * S, r.Y + 16 * S, 9 * S, 9 * S);
                Theme.Txt(g, name, Theme.F(14), Theme.Text, new RectangleF(r.X + 22 * S, r.Y + 10 * S, r.Width - 22 * S, 20 * S)); Theme.Txt(g, text(), Theme.F(12.5f), Theme.TextMuted, new RectangleF(r.X + 22 * S, r.Y + 29 * S, r.Width - 22 * S, 34 * S), Theme.H.Left, false, true);
            }
        }

        public override void Paint(Graphics g) { Ctl.Pads.Shown = true; base.Paint(g); }
        public override void Left() { Ctl.Pads.Shown = false; restFrom = -1; }
        public override void Release() { Left(); Ctl.Pads.Moved -= Moved; }
    }
}
