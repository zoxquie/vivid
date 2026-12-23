using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;

namespace Vivid
{
    /// <summary>The same aim in every game: turns one game's sensitivity into another's, and a small trainer to get used to it.</summary>
    public sealed class AimPage : FlowPage
    {
        static AimSettings T => Ctl.Settings.Aim; static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        static AimGame From => AimGame.Of(T.From); static AimGame To => AimGame.Of(T.To);
        public AimPage() { Title = "Aim"; Subtitle = "Take your sensitivity from one game to another, and warm up before you play."; Split = 0.5f; }
        void Edited() { Ctl.SaveSoon(); Rebuild(); }

        /// <summary>The game you play most of the ones it knows, the first time you open the page.</summary>
        static void Guess()
        {
            if (T.Used) return; T.Used = true; var l = AimGame.All.Where(g => g.Programs.Any(p => GameWatch.Matches(Ctl.Settings.Games, p))).ToList(); if (l.Count == 0) return;
            T.From = (l.FirstOrDefault(g => g.Id == "rust") ?? l[0]).Id; var other = l.FirstOrDefault(g => g.Id != T.From); if (other != null) T.To = other.Id; else if (T.To == T.From) T.To = T.From == "cs2" ? "valorant" : "cs2"; Ctl.SaveSoon();
        }

        /// <summary>A number you can click and type.</summary>
        sealed class NumBox : Widget
        {
            public string Name; public Func<string> Text; public Action<double> Set; public Func<bool> Locked = () => false; public override bool Interactive => !Locked(); public override System.Windows.Forms.Cursor Cursor => Locked() ? null : System.Windows.Forms.Cursors.IBeam;
            RectangleF Field => new RectangleF(Bounds.X, Bounds.Y + 20 * S, Bounds.Width, Bounds.Height - 20 * S);
            public override void Click() { var f = Field; Ui.Form.BeginTextEdit(RectangleF.Inflate(f, -12 * S, 0), Text().Trim('%').Replace(" cm", ""), t => { if (double.TryParse(t.Trim().Replace(',', '.').TrimEnd('%'), NumberStyles.Float, Inv, out double v) && v > 0 && v < 1e6) Set(v); }); }
            protected override void PaintSelf(Graphics g)
            {
                var f = Field; Theme.Txt(g, Name, Theme.F(12), Theme.TextMuted, new RectangleF(Bounds.X + 2 * S, Bounds.Y, Bounds.Width, 17 * S)); Theme.FillRound(g, f, 11 * S, Theme.Black(70)); Theme.StrokeRound(g, f, 11 * S, Theme.White((int)(24 + 40 * HoverT)), Math.Max(1, S)); if (!Ui.Form.IsEditing(RectangleF.Inflate(f, -12 * S, 0))) Theme.Txt(g, Text(), Theme.F(17, semibold: true), Theme.Text, new RectangleF(f.X + 14 * S, f.Y, f.Width - 20 * S, f.Height));
            }
        }

        /// <summary>From here to there, with what it comes to in the hand.</summary>
        sealed class Convert_ : Widget
        {
            readonly Button from, to, swap, copy; readonly NumBox sens, dpi, dpi2;
            public Convert_(AimPage p)
            {
                Button Pick(Func<AimGame> now, Action<AimGame> set) => Picker(() => now().Name, () => AimGame.All.Select(g => (g.Name, g == now(), (Action)(() => { set(g); p.Edited(); }))));
                from = Add(Pick(() => From, g => { double cm = T.Cm; T.From = g.Id; T.Sens = g.ByHand ? Math.Round(cm, 1) : double.Parse(g.Text(g.Sens(cm, T.Dpi)).Trim('%'), Inv); if (T.Sens <= 0) T.Sens = 1; })); to = Add(Pick(() => To, g => T.To = g.Id));
                sens = Add(new NumBox { Name = From.ByHand ? "Mouse for a full turn" : "Sensitivity", Text = () => From.Text(T.Sens), Set = v => { T.Sens = v; p.Edited(); } }); dpi = Add(new NumBox { Name = "Mouse DPI", Text = () => T.Dpi.ToString(Inv), Set = v => { bool same = T.Dpi == T.ToDpi; T.Dpi = Math.Max(50, Math.Min(64000, (int)v)); if (same) T.ToDpi = T.Dpi; p.Edited(); } }); dpi2 = Add(new NumBox { Name = "Mouse DPI", Text = () => T.ToDpi.ToString(Inv), Set = v => { T.ToDpi = Math.Max(50, Math.Min(64000, (int)v)); p.Edited(); } });
                swap = Add(new Button { Icon = Icons.Redo, Style = BtnStyle.Secondary, IconSize = 17, Radius = 21, Hint = "Swap the two", OnClick = () => { double s = To.Sens(T.Cm, T.ToDpi); string a = T.From; int d = T.Dpi; T.From = T.To; T.To = a; T.Sens = Math.Max(1e-4, Math.Round(s, 5)); T.Dpi = T.ToDpi; T.ToDpi = d; p.Edited(); } });
                copy = Add(new Button { Text = "Copy", Style = BtnStyle.Primary, OnClick = () => { try { System.Windows.Forms.Clipboard.SetText(To.Text(To.Sens(T.Cm, T.ToDpi)).Trim('%').Replace(" cm", "")); Ui.Form.ShowToast("Copied. Type it into " + To.Name + "'s settings"); } catch { } } });
            }
            public void Layout(RectangleF r)
            {
                Bounds = r; float p = 28 * S, mid = r.X + r.Width / 2, w = r.Width / 2 - p - 40 * S, y = r.Y + 26 * S; from.Bounds = new RectangleF(r.X + p, y, w, 42 * S); to.Bounds = new RectangleF(mid + 40 * S, y, w, 42 * S); swap.Bounds = new RectangleF(mid - 21 * S, y, 42 * S, 42 * S);
                float hw = (w - 12 * S) / 2, y2 = y + 58 * S, h = 66 * S; sens.Bounds = new RectangleF(r.X + p, y2, hw, h); dpi.Bounds = new RectangleF(r.X + p + hw + 12 * S, y2, hw, h); dpi2.Bounds = new RectangleF(to.Bounds.Right - hw, y2, hw, h); copy.Bounds = new RectangleF(to.Bounds.Right - 96 * S, r.Bottom - 26 * S - 42 * S, 96 * S, 42 * S);
            }
            protected override void PaintSelf(Graphics g)
            {
                var r = Bounds; Theme.Card(g, r, 20); double cm = T.Cm; float x = to.Bounds.X; Theme.Txt(g, "Type this", Theme.F(12), Theme.TextMuted, new RectangleF(x + 2 * S, sens.Bounds.Y, 150 * S, 17 * S)); string big = To.Text(To.Sens(cm, T.ToDpi)); float px = 40; while (px > 22 && Theme.Measure(big, Theme.F(px, true)).Width > dpi2.Bounds.X - x - 8 * S) px -= 2; Theme.Txt(g, big, Theme.F(px, semibold: true), Theme.Accent, new RectangleF(x, sens.Bounds.Y + 17 * S, dpi2.Bounds.X - x, 52 * S));
                float y = r.Bottom - 62 * S; Theme.Divider(g, r.X + 28 * S, r.X + r.Width / 2 - 40 * S, y - 12 * S); Theme.Txt(g, cm.ToString("0.0", Inv) + " cm  ·  " + (cm / 2.54).ToString("0.0", Inv) + " in", Theme.F(17, semibold: true), Theme.Text, new RectangleF(r.X + 28 * S, y - 3 * S, 300 * S, 24 * S)); Theme.Txt(g, "of mouse for a full turn" + (cm < 15 ? ". That's very fast." : cm > 75 ? ". That's very slow." : ", in both games."), Theme.F(12.5f), Theme.TextMuted, new RectangleF(r.X + 28 * S, y + 21 * S, r.Width / 2 - 60 * S, 18 * S));
                Theme.Txt(g, To.ByHand ? "For a full turn. Try it out against a wall." : "In " + To.Name + ", from the hip.", Theme.F(12.5f), Theme.TextMuted, new RectangleF(x, y + 8 * S, copy.Bounds.X - x - 8 * S, 20 * S));
            }
        }

        /// <summary>Every round of this kind as a line, with the best one marked.</summary>
        sealed class Progress : Row
        {
            public Progress() { H = 150; } public override void Layout(RectangleF r) => Bounds = r;
            protected override void PaintSelf(Graphics g)
            {
                var r = Bounds; var l = T.Scores.Where(s => s.Mode == T.Mode && s.Seconds == T.Seconds && s.Size == T.Size).ToList(); if (l.Count > 40) l = l.Skip(l.Count - 40).ToList(); var b = new RectangleF(r.X, r.Y + 12 * S, r.Width, r.Height - 24 * S);
                if (l.Count < 2) { Theme.Txt(g, l.Count == 0 ? "Play a round and it shows up here." : "One more round and you can compare.", Theme.F(13.5f), Theme.TextMuted, b, Theme.H.Center); return; }
                int hi = l.Max(s => s.Points), lo = l.Min(s => s.Points); if (hi == lo) lo = Math.Max(0, hi - 1); float Y(int p) => b.Bottom - 8 * S - (p - lo) / (float)(hi - lo) * (b.Height - 34 * S); float X(int i) => b.X + 8 * S + i * (b.Width - 16 * S) / (l.Count - 1); var pts = l.Select((s, i) => new PointF(X(i), Y(s.Points))).ToArray();
                using (var path = new GraphicsPath()) { path.AddLines(pts); path.AddLine(pts.Last(), new PointF(pts.Last().X, b.Bottom)); path.AddLine(new PointF(pts.Last().X, b.Bottom), new PointF(pts[0].X, b.Bottom)); path.CloseFigure(); using (var br = Theme.Gradient(b, Theme.WithAlpha(Theme.Accent, 70), Theme.WithAlpha(Theme.Accent, 0), 90)) g.FillPath(br, path); } using (var p = new Pen(Theme.Accent, 2.2f * S) { LineJoin = LineJoin.Round }) g.DrawLines(p, pts);
                int top = l.FindLastIndex(s => s.Points == hi); foreach (int i in new[] { top, l.Count - 1 }.Distinct()) { float d = 9 * S; using (var br = new SolidBrush(Theme.Surface2)) g.FillEllipse(br, pts[i].X - d / 2 - 2 * S, pts[i].Y - d / 2 - 2 * S, d + 4 * S, d + 4 * S); using (var br = new SolidBrush(i == top ? Theme.Green : Theme.AccentLight)) g.FillEllipse(br, pts[i].X - d / 2, pts[i].Y - d / 2, d, d); }
                float tx = Math.Max(b.X, Math.Min(b.Right - 90 * S, pts[top].X - 45 * S)); Theme.Txt(g, "best " + hi, Theme.F(12, semibold: true), Theme.Green, new RectangleF(tx, pts[top].Y - 26 * S, 90 * S, 17 * S), Theme.H.Center);
            }
        }

        protected override void BuildCards()
        {
            Guess(); var c = new Convert_(this); SetTop(c, w => 236 * S, c.Layout);
            var train = Card(0, "Trainer", "Warm up", Icons.Target, Theme.Accent);
            train.AddRow(new ControlRow(AimRun.Names[T.Mode], () => AimRun.Notes[T.Mode], new Button { TextFn = () => AimRoom.Running ? "Open" : "Start", Icon = Icons.Play, IconSize = 15, Style = BtnStyle.Primary, EnabledWhen = () => !AimRoom.Running && Ctl.Runs.Running.Length == 0, OnClick = Go }, 120, 42));
            train.AddRow(new ChoiceRow("Exercise", 3, 34, 3, i => AimRun.Names[i], i => T.Mode == i, i => { T.Mode = i; Edited(); })); train.AddRow(new ChoiceRow("Seconds", 3, 34, 3, i => AimSettings.Times[i].ToString(), i => T.Seconds == AimSettings.Times[i], i => { T.Seconds = AimSettings.Times[i]; Edited(); })); train.AddRow(new ChoiceRow("Targets", 3, 34, 3, i => new[] { "Small", "Normal", "Big" }[i], i => T.Size == i, i => { T.Size = i; Edited(); }));
            train.AddRow(new SliderRow("Field of view", 60, 120, 90, 1, () => T.Fov, v => { T.Fov = (int)v; Ctl.SaveSoon(); Ui.Invalidate(); }, v => Math.Round(v) + "°", SliderLook.Accent)); train.AddRow(SwitchRow("Hit sounds", null, () => T.Sound, v => { T.Sound = v; Ctl.SaveSoon(); Ui.Invalidate(); }));
            train.FooterNote = () => "Turns like " + (From.ByHand ? "the " + T.Sens.ToString("0.#", Inv) + " cm above" : From.Name + " at " + From.Text(T.Sens)) + ", with " + (Ctl.Settings.Crosshair.Picked ? "your crosshair" : "a dot as crosshair") + ". Set the field of view to your game's.";

            var how = Card(1, "Progress", AimRun.Names[T.Mode] + ", " + T.Seconds + " seconds", Icons.Pulse, Theme.Green); how.AddRow(new Progress()); var last = T.Scores.LastOrDefault(s => s.Mode == T.Mode && s.Seconds == T.Seconds && s.Size == T.Size); if (last != null) how.AddRow(new ControlRow("Last round: " + last.Points, () => AimRoom.Words(last).Replace("   ·   ", ", ") + ".", new Button { Text = "Clear", Style = BtnStyle.Ghost, OnClick = () => Ui.Form.Confirm("Clear these rounds?", "Only this exercise, at this length and target size.", "Clear", () => { T.Scores.RemoveAll(s => s.Mode == T.Mode && s.Seconds == T.Seconds && s.Size == T.Size); Edited(); }, true) }, 80, 36));
            var all = Card(1, "Everywhere", "The same turn in your games", Icons.Pad, Theme.Blue); double cm = T.Cm; var mine = AimGame.All.Where(g => !g.ByHand && g.Id != T.From).OrderBy(g => g.Programs.Any(p => GameWatch.Matches(Ctl.Settings.Games, p) || Library.Last?.Any(x => string.Equals(x.Program, p, StringComparison.OrdinalIgnoreCase)) == true) ? 0 : 1).ToList();
            foreach (var g in mine.Take(more ? 99 : 5)) { var x = g; all.AddRow(new Line(x.Name, x.Text(x.Sens(cm, T.Dpi)))); } if (!more) all.AddRow(new ControlRow(mine.Count - 5 + " more", null, new Button { Text = "Show all", Style = BtnStyle.Secondary, OnClick = () => { more = true; Rebuild(); } }, 100, 34));
            all.FooterNote = () => "At " + T.Dpi + " DPI, from the hip. Scopes have their own settings in every game. For a game that isn't here, pick Any other game and measure a full turn with a ruler. Marvel Rivals and Rust: sources differ, so check a full turn once.";
        }
        static bool more;
        sealed class Line : Row { readonly string a, b; public Line(string a, string b) { this.a = a; this.b = b; H = 40; } public override void Layout(RectangleF r) => Bounds = r; protected override void PaintSelf(Graphics g) { Theme.Txt(g, a, Theme.F(14), Theme.Text, Bounds); Theme.Txt(g, b, Theme.F(14.5f, semibold: true), Theme.AccentLight, Bounds, Theme.H.Right); } }

        void Go()
        {
            var f = Ui.Form; var s = new AimRoom.Start { S = T, Screen = System.Windows.Forms.Screen.FromHandle(f.Handle).Bounds, Cross = Ctl.Cross.Current, Accent = Theme.Accent, Hot = Theme.Amber, Ink = Theme.Text, Dim = Theme.TextMuted, Bold = Theme.SemiboldFamily, Plain = Theme.RegularFamily, Dpi = Theme.Dpi };
            void Later(Action a) { try { if (!f.IsDisposed) f.BeginInvoke(a); } catch { } }
            s.Ended = r => Later(() => { T.Scores.Add(r); Ctl.SaveSoon(); }); s.Closed = (played, bad) => Later(() => { if (bad.Length > 0) f.ShowToast(bad); f.Activate(); if (f.Current == PageId.Aim) Rebuild(); }); if (!AimRoom.Open(s)) f.ShowToast("It's already open"); Ui.Invalidate();
        }
    }
}
