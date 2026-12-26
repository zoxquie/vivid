using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace Vivid
{
    /// <summary>The Sound page's bass boost and equalizer.</summary>
    public sealed partial class SoundPage
    {
        static BassSettings B => Ctl.Settings.Bass;
        static string Db(double v) => (v > .04 ? "+" : "") + v.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " dB";
        static void BassEdited() { Ctl.Bass.Edited(); Ui.Invalidate(); }

        /// <summary>Bass boost at a glance: the switch, ready-made ones, and the curve with a point to drag.</summary>
        sealed class BassTop : Widget
        {
            readonly Toggle on; readonly List<Button> chips = new List<Button>(); readonly Curve curve;
            public BassTop()
            {
                on = Add(new Toggle { Get = () => B.On, Set = v => Ctl.Bass.Toggle(v) }); curve = Add(new Curve());
                foreach (var p in BassSettings.Presets) { var x = p; chips.Add(Add(new Button { Text = x.name, Style = BtnStyle.Subtle, Radius = 17, SelectedWhen = () => B.On && B.Is(x), OnClick = () => { B.Gain = x.gain; B.Freq = x.freq; if (!B.On) Ctl.Bass.Toggle(true); BassEdited(); } })); }
            }
            public void Layout(RectangleF r)
            {
                Bounds = r; float pad = 24 * S, left = Math.Min(430 * S, r.Width * .44f), x = r.X + pad, w = (left - pad - 24 * S) / 4; on.Bounds = new RectangleF(r.X + left - 54 * S, r.Y + 26 * S, 54 * S, 29 * S);
                foreach (var c in chips) { c.Bounds = new RectangleF(x, r.Bottom - 60 * S, w, 36 * S); x += w + 8 * S; } curve.Bounds = new RectangleF(r.X + left + 26 * S, r.Y + 16 * S, r.Width - left - 42 * S, r.Height - 32 * S);
            }
            static string State()
            {
                var b = Ctl.Bass; if (b.Wanted && b.Trouble.Length > 0) return "It isn't working: " + b.Trouble + "."; if (!b.Wanted) return B.On ? "Waits until you play." : "Explosions, engines and music with more punch. Pick one below, or drag the point.";
                string how = Db(B.Gain) + " up to " + B.Freq + " Hz"; if (Native.IsWindows && !b.ByApo && b.Layer == null) return B.For == BassFor.Game ? how + ". Waits for your game." : how + ". Waits for " + WindowsSound.TitleOf(B.App) + "."; return how + (b.ByApo ? ", through Equalizer APO." : b.Layer?.Playing == true ? ", playing now." : ", as soon as something plays.");
            }
            protected override void PaintSelf(Graphics g)
            {
                var r = Bounds; Theme.Card(g, r, 20); float x = r.X + 24 * S, t = Anim.To(this, "on", Ctl.Bass.Wanted ? 1 : 0, 9f), w = on.Bounds.X - x - 12 * S;
                Theme.Txt(g, "Bass boost", Theme.F(22, semibold: true), Theme.Text, new RectangleF(x, r.Y + 25 * S, w, 30 * S));
                Theme.Txt(g, State(), Theme.F(13), Ctl.Bass.Wanted && Ctl.Bass.Trouble.Length > 0 ? Theme.Amber : Theme.Mix(Theme.TextMuted, Theme.Text, t * .5f), new RectangleF(x, r.Y + 66 * S, on.Bounds.Right - x, 62 * S), Theme.H.Left, false, true);
            }
        }

        /// <summary>How much louder each part of the sound gets, from deep to high.</summary>
        sealed class Curve : Widget
        {
            bool drag; public override bool Interactive => true; public override string Tooltip => drag ? null : "Drag the point: sideways for how high it reaches, up for how much";
            bool Wide => Ctl.Bass.ByApo && B.EqOn; double Top => 16; double Bottom => Wide ? -14 : -2; double Last => Wide ? 20000 : 1000;
            RectangleF Plot => new RectangleF(Bounds.X + 34 * S, Bounds.Y + 6 * S, Bounds.Width - 40 * S, Bounds.Height - 28 * S);
            float X(double f) { var p = Plot; return p.X + (float)(Math.Log(f / 20) / Math.Log(Last / 20)) * p.Width; } float Y(double db) { var p = Plot; return p.Bottom - (float)((db - Bottom) / (Top - Bottom)) * p.Height; }
            static double Bass(double f, double gain, double freq) => Ctl.Bass.ByApo ? Biquad.LowShelf(freq, gain, Equalizer.Slope).Db(f) : 10 * Math.Log10(1 + Math.Pow(BassFilter.Share(gain), 2) * Math.Pow(10, Biquad.LowPass(freq * 1.15).Db(f) / 10));
            void To(PointF p)
            {
                var a = Plot; double f = 20 * Math.Pow(Last / 20, Math.Max(0, Math.Min(1, (p.X - a.X) / a.Width))), db = Bottom + (Top - Bottom) * (a.Bottom - p.Y) / a.Height; B.Freq = (int)Math.Round(Math.Max(BassSettings.Low, Math.Min(BassSettings.High, f)) / 5) * 5;
                double best = BassSettings.Least; for (double x = best; x <= BassSettings.Most; x += .5) if (Math.Abs(Bass(B.Freq, x, B.Freq) - db) < Math.Abs(Bass(B.Freq, best, B.Freq) - db)) best = x; B.Gain = best; BassEdited();
            }
            public override void MouseDown(PointF p, MouseButtons b) { if (b != MouseButtons.Left) return; drag = true; if (!B.On) Ctl.Bass.Toggle(true); To(p); }
            public override void MouseDrag(PointF p) { if (drag) To(p); }
            public override void MouseUp(PointF p, bool inside, MouseButtons b) => drag = false;
            public override bool Wheel(int delta) => false;
            protected override void PaintSelf(Graphics g)
            {
                var p = Plot; float on = Anim.To(this, "on", Ctl.Bass.Wanted ? 1 : 0, 9f), gain = Anim.To(this, "gain", (float)B.Gain, drag ? 60 : 14), freq = Anim.To(this, "freq", B.Freq, drag ? 60 : 14), eq = Anim.To(this, "eq", Wide ? 1 : 0, 9f); var eqs = Enumerable.Range(0, B.Eq.Length).Select(i => Anim.To(this, "e" + i, (float)B.Eq[i], 18)).ToArray();
                using (var line = new Pen(Theme.White(14), Math.Max(1, S)))
                {
                    foreach (int db in Wide ? new[] { -10, 0, 10 } : new[] { 0, 5, 10, 15 }) { float y = Y(db); g.DrawLine(line, p.X, y, p.Right, y); Theme.Txt(g, db > 0 ? "+" + db : db.ToString(), Theme.F(10.5f), Theme.TextDim, new RectangleF(Bounds.X, y - 8 * S, 28 * S, 16 * S), Theme.H.Right); }
                    foreach (int f in Wide ? new[] { 50, 100, 200, 500, 1000, 2000, 5000, 10000 } : new[] { 30, 50, 100, 200, 500 }) { float x = X(f); g.DrawLine(line, x, p.Y, x, p.Bottom); Theme.Txt(g, f < 1000 ? f + (f == 100 ? " Hz" : "") : f / 1000 + "k", Theme.F(10.5f), Theme.TextDim, new RectangleF(x - 30 * S, p.Bottom + 5 * S, 60 * S, 16 * S), Theme.H.Center); }
                }
                double At(double f, float k) { double v = Bass(f, gain, freq) * k; if (eq > .01f) for (int i = 0; i < eqs.Length; i++) if (Math.Abs(eqs[i]) > .05) v += Biquad.Peak(Equalizer.Bands[i], eqs[i], Equalizer.Width).Db(f) * eq; return Math.Max(Bottom, Math.Min(Top, v)); }
                PointF[] Line(float k) => Enumerable.Range(0, 97).Select(i => { double f = 20 * Math.Pow(Last / 20, i / 96.0); return new PointF(X(f), Y(At(f, k))); }).ToArray();
                if (on < .99f && !drag) using (var ghost = new Pen(Theme.White((int)(34 * (1 - on))), 1.5f * S) { DashStyle = DashStyle.Dash }) g.DrawLines(ghost, Line(1)); // what you'd get
                var pts = Line(on); var c = Theme.Accent; float zero = Y(0); if (on > .01f || eq > .01f) using (var area = new GraphicsPath()) { area.AddLines(pts); area.AddLine(pts.Last(), new PointF(p.Right, zero)); area.AddLine(new PointF(p.Right, zero), new PointF(p.X, zero)); area.CloseFigure(); using (var b = Theme.Gradient(new RectangleF(p.X, p.Y, p.Width, p.Height), Theme.WithAlpha(c, 90), Theme.WithAlpha(c, 8), 90f)) g.FillPath(b, area); }
                using (var pen = new Pen(Theme.Mix(Theme.TextDim, c, Math.Max(on, eq)), 2.5f * S) { LineJoin = LineJoin.Round }) g.DrawLines(pen, pts);
                float hx = X(freq), hy = Y(At(freq, 1)), h = Math.Max(HoverT, drag ? 1 : 0), d = (6 + 2 * h) * S; if (h > .01f) using (var b = new SolidBrush(Theme.WithAlpha(c, (int)(50 * h)))) g.FillEllipse(b, hx - 15 * S, hy - 15 * S, 30 * S, 30 * S); using (var b = new SolidBrush(Theme.Mix(Theme.TextMuted, Color.White, on))) g.FillEllipse(b, hx - d, hy - d, 2 * d, 2 * d);
            }
        }

        /// <summary>Ten sliders standing next to each other.</summary>
        sealed class EqRow : Row
        {
            sealed class Band : Widget
            {
                public int At; bool drag; public override bool Interactive => true; public override string Tooltip => drag ? null : "Double-click for 0";
                RectangleF Track => new RectangleF(Bounds.X + Bounds.Width / 2 - 3 * S, Bounds.Y + 24 * S, 6 * S, Bounds.Height - 50 * S);
                void To(float y) { var t = Track; double v = Math.Round((12 - 24.0 * Math.Max(0, Math.Min(1, (y - t.Y) / t.Height))) * 2) / 2; if (Math.Abs(v) < .8) v = 0; if (v == B.Eq[At]) return; B.Eq[At] = v; BassEdited(); }
                public override void MouseDown(PointF p, MouseButtons b) { if (b != MouseButtons.Left || !Enabled) return; drag = true; To(p.Y); }
                public override void MouseDrag(PointF p) { if (drag) To(p.Y); } public override void MouseUp(PointF p, bool inside, MouseButtons b) => drag = false;
                public override void DoubleClick(PointF p) { if (!Enabled) return; drag = false; B.Eq[At] = 0; BassEdited(); }
                protected override void PaintSelf(Graphics g)
                {
                    var t = Track; bool en = Enabled; float v = Anim.To(this, "v", (float)B.Eq[At], drag ? 60 : 16), y = t.Y + (12 - v) / 24 * t.Height, mid = t.Y + t.Height / 2, h = Math.Max(HoverT, drag ? 1 : 0); var c = en ? Theme.Accent : Theme.TextDim; int f = Equalizer.Bands[At];
                    Theme.FillRound(g, t, 3 * S, Theme.White(20)); if (Math.Abs(y - mid) > 1) Theme.FillRound(g, new RectangleF(t.X, Math.Min(y, mid), t.Width, Math.Abs(y - mid)), 3 * S, Theme.WithAlpha(c, en ? 220 : 90)); float d = (7 + 1.5f * h) * S; float cx = t.X + t.Width / 2;
                    if (h > .01f) using (var b = new SolidBrush(Theme.WithAlpha(c, (int)(46 * h)))) g.FillEllipse(b, cx - 14 * S, y - 14 * S, 28 * S, 28 * S); using (var b = new SolidBrush(en ? Color.White : Theme.TextDim)) g.FillEllipse(b, cx - d, y - d, 2 * d, 2 * d);
                    Theme.Txt(g, (B.Eq[At] > 0 ? "+" : "") + B.Eq[At].ToString("0.#", System.Globalization.CultureInfo.InvariantCulture), Theme.F(11.5f, semibold: true), Math.Abs(B.Eq[At]) > .04 && en ? Theme.Text : Theme.TextDim, new RectangleF(Bounds.X, Bounds.Y, Bounds.Width, 16 * S), Theme.H.Center);
                    Theme.Txt(g, f < 1000 ? f.ToString() : f / 1000 + "k", Theme.F(11.5f), Theme.TextMuted, new RectangleF(Bounds.X, Bounds.Bottom - 17 * S, Bounds.Width, 16 * S), Theme.H.Center);
                }
            }
            public EqRow() { H = 210; for (int i = 0; i < Equalizer.Bands.Length; i++) Add(new Band { At = i, EnabledWhen = () => B.EqOn }); }
            public override void Layout(RectangleF r) { Bounds = r; float w = r.Width / Children.Count; for (int i = 0; i < Children.Count; i++) Children[i].Bounds = new RectangleF(r.X + i * w, r.Y + 10 * S, w, r.Height - 20 * S); }
        }

        void BassCards()
        {
            var top = new BassTop(); SetTop(top, w => 212 * S, top.Layout); bool apo = Ctl.Bass.ByApo;
            var b = Card(1, "Bass boost", "How it sounds", Icons.Pulse, Theme.Accent);
            b.AddRow(new SliderRow("How much", BassSettings.Least, BassSettings.Most, 8, .5, () => B.Gain, v => { B.Gain = v; BassEdited(); }, Db, SliderLook.Accent));
            b.AddRow(new SliderRow("Reaches up to", BassSettings.Low, BassSettings.High, 100, 5, () => B.Freq, v => { B.Freq = (int)v; BassEdited(); }, v => Math.Round(v) + " Hz", SliderLook.Accent, noteFn: () => B.Freq < 80 ? "Small headsets can't play this" : B.Freq > 160 ? "Voices get fuller too" : ""));
            void For(BassFor f, string app = "") { B.For = f; B.App = app; Ctl.Bass.Sync(); Ctl.SaveSoon(); Ui.Invalidate(); }
            if (!apo) b.AddRow(new ControlRow("Bass for", null, Picker(() => B.For == BassFor.Everything ? "Everything" : B.For == BassFor.Game ? "Only my game" : "Only " + WindowsSound.TitleOf(B.App), () => new (string, bool, Action)[] { ("Everything", B.For == BassFor.Everything, () => For(BassFor.Everything)), ("Only my game", B.For == BassFor.Game, () => For(BassFor.Game)), ("-", false, null) }
                .Concat((apps ?? new List<SoundApp>()).Where(a => !a.System).Select(a => ("Only " + a.Title, B.For == BassFor.App && B.App == a.Program, (Action)(() => For(BassFor.App, a.Program)))))), 190, 38));
            b.AddRow(SwitchRow("Only while I play", () => "Normal sound when no game runs.", () => B.Playing, v => { B.Playing = v; Ctl.Bass.Sync(); Ctl.SaveSoon(); Ui.Invalidate(); }));
            b.AddRow(new ControlRow("On / off key", () => "Each game can also have its own choice on the Games page.", ExtrasPage.Key("bass.toggle"), 160, 38));
            if (Ctl.Bass.HasApo) b.AddRow(new ControlRow("Made by", () => apo ? "Changes the sound itself, for the whole PC." : "Plays extra bass on top of the sound.", new Segmented { Options = new[] { "Equalizer APO", "Built in" }, Get = () => B.BuiltIn ? 1 : 0, Set = i => { B.BuiltIn = i == 1; Ctl.Bass.Sync(); Ctl.SaveSoon(); Rebuild(); } }, 220));
            b.FooterNote = () => apo ? "Everything else gets a little quieter so loud moments don't crackle. Turn the volume up to make up for it. Lots of bass can cover footsteps." : "Works right away, on Windows 10 from 2020 or newer. The extra bass comes a tiny moment after the sound. Lots of it can cover footsteps, so start low and mind your ears.";

            var e = Card(0, "Equalizer", apo ? "Every part of the sound" : "Needs Equalizer APO", Icons.Sliders, Theme.Blue);
            if (apo)
            {
                e.AddRow(SwitchRow("Equalizer", () => "From deep on the left to high on the right.", () => B.EqOn, v => { B.EqOn = v; Ctl.Bass.Sync(); Ctl.SaveSoon(); Ui.Invalidate(); })); e.AddRow(new EqRow());
                var ps = Equalizer.Presets; e.AddRow(new ChoiceRow("Ready-made", 5, 34, ps.Length, i => ps[i].name, i => B.EqOn && B.Eq.SequenceEqual(ps[i].db), i => { B.Eq = (double[])ps[i].db.Clone(); B.EqOn = true; BassEdited(); }));
                string set = Ctl.Bass.Apo.Configurator; if (set.Length > 0) e.AddRow(new ControlRow("Hear no difference?", () => "Tick your headset in Equalizer APO's own window, then restart the PC.", new Button { Text = "Open it", Style = BtnStyle.Secondary, OnClick = () => { try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(set) { UseShellExecute = true }); } catch { } } }, 104, 36));
                e.FooterNote = () => "Footsteps turns the rumble down and the range where steps sit up. It doesn't add anything a game doesn't play.";
            }
            else if (Ctl.Bass.HasApo) e.AddRow(new ControlRow("Switch to Equalizer APO", () => "It's on this PC. The equalizer works through it.", new Button { Text = "Switch", Style = BtnStyle.Secondary, OnClick = () => { B.BuiltIn = false; Ctl.Bass.Sync(); Ctl.SaveSoon(); Rebuild(); } }, 104, 36));
            else
            {
                e.AddRow(new ControlRow("Equalizer APO", () => "A free program that changes the sound inside Windows. With it, the bass is cleaner and you get 10 sliders here.", new Button { Text = "Get it", Icon = Icons.Link, IconSize = 14, Style = BtnStyle.Secondary, OnClick = () => Program.OpenUrl(EqualizerApo.Site) }, 104, 36));
                e.FooterNote = () => "While installing, tick the headset you use, then restart the PC. " + AppInfo.Name + " finds it by itself.";
            }
        }
    }
}
