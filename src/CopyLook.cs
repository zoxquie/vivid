using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Vivid
{
    /// <summary>
    /// Works out the filter that gives one picture the light and colors of another: how dark and bright its tones are, how
    /// strong its colors, and which way its shadows, middle tones and highlights lean.
    /// </summary>
    public static class LookMatch
    {
        /// <summary>A picture in short: some of its dots, red green blue from 0 to 1.</summary>
        public sealed class Sample { public double[] P; public int Count => P.Length / 3; }
        static readonly double[] At = { .02, .1, .25, .4, .5, .6, .75, .9, .98 }, Weigh = { .5, 1, 1.2, 1.2, 1.2, 1.2, 1.2, 1, .5 };
        sealed class Traits { public readonly double[] Tone = new double[9], Lean = new double[6]; public double Color; }

        public static Sample Take(Image img, int most = 1600)
        {
            double k = Math.Min(1, Math.Sqrt(most / Math.Max(1.0, (double)img.Width * img.Height))); int w = Math.Max(1, (int)(img.Width * k)), h = Math.Max(1, (int)(img.Height * k));
            using (var b = new Bitmap(w, h, PixelFormat.Format32bppRgb))
            {
                // halving first keeps every part of a big picture in it, not just the dots that happen to be hit
                using (var g = Graphics.FromImage(b)) { g.InterpolationMode = InterpolationMode.HighQualityBilinear; g.PixelOffsetMode = PixelOffsetMode.Half; Image from = img; var made = new List<Bitmap>(); while (from.Width > w * 4 && from.Height > h * 4 && made.Count < 6) { var m = new Bitmap(from.Width / 2, from.Height / 2, PixelFormat.Format32bppRgb); using (var mg = Graphics.FromImage(m)) { mg.InterpolationMode = InterpolationMode.Bilinear; mg.PixelOffsetMode = PixelOffsetMode.Half; mg.DrawImage(from, new Rectangle(0, 0, m.Width, m.Height)); } made.Add(m); from = m; } g.DrawImage(from, new Rectangle(0, 0, w, h)); foreach (var m in made) m.Dispose(); }
                var d = b.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb); var row = new int[w]; var p = new double[w * h * 3]; for (int y = 0, i = 0; y < h; y++) { Marshal.Copy(d.Scan0 + y * d.Stride, row, 0, w); for (int x = 0; x < w; x++) { int c = row[x]; p[i++] = (c >> 16 & 255) / 255.0; p[i++] = (c >> 8 & 255) / 255.0; p[i++] = (c & 255) / 255.0; } } b.UnlockBits(d); return new Sample { P = p };
            }
        }

        static double Luma(double r, double g, double b) => .2126 * r + .7152 * g + .0722 * b;
        /// <summary>What a picture is like after a filter. Color vision help isn't part of it: that comes on top for you.</summary>
        static Traits Of(Sample s, FilterValues v, double[] light)
        {
            int n = s.Count; var p = s.P; var t = new Traits(); double[,] m = null; double off = 0; if (v != null) { var a = ColorMath.Saturation(v.Saturation); var k = ColorMath.Balance(v.Temperature, v.Tint); m = new double[3, 3]; for (int i = 0; i < 3; i++) for (int j = 0; j < 3; j++) m[i, j] = v.Contrast * k[i] * a[i, j]; off = .5 * (1 - v.Contrast) + v.Brightness; }
            double[] cb = new double[3], cr = new double[3], w = new double[3]; double su = 0, sc = 0, sq = 0;
            for (int i = 0, q = 0; i < n; i++, q += 3)
            {
                double r = p[q], g = p[q + 1], b = p[q + 2]; if (m != null) { double r1 = m[0, 0] * r + m[0, 1] * g + m[0, 2] * b + off, g1 = m[1, 0] * r + m[1, 1] * g + m[1, 2] * b + off, b1 = m[2, 0] * r + m[2, 1] * g + m[2, 2] * b + off; r = ColorMath.ToneCurve(ColorMath.Clamp01(r1), v); g = ColorMath.ToneCurve(ColorMath.Clamp01(g1), v); b = ColorMath.ToneCurve(ColorMath.Clamp01(b1), v); }
                double y = Luma(r, g, b), u = (b - y) / 1.8556, c = (r - y) / 1.5748; light[i] = y; su += u; sc += c; sq += u * u + c * c; double lo = ColorMath.Clamp01((.5 - y) / .3), hi = ColorMath.Clamp01((y - .5) / .3), mid = 1 - lo - hi; cb[0] += u * lo; cr[0] += c * lo; w[0] += lo; cb[1] += u * mid; cr[1] += c * mid; w[1] += mid; cb[2] += u * hi; cr[2] += c * hi; w[2] += hi;
            }
            Array.Sort(light, 0, n); for (int i = 0; i < 9; i++) t.Tone[i] = light[Math.Min(n - 1, (int)(At[i] * n))]; for (int i = 0; i < 3; i++) { double x = Math.Max(w[i], n * .02); t.Lean[i * 2] = cb[i] / x; t.Lean[i * 2 + 1] = cr[i] / x; } t.Color = Math.Sqrt(Math.Max(0, sq / n - (su * su + sc * sc) / ((double)n * n))); return t; // how far colors are apart, whatever way the whole picture leans
        }
        static double Off(Traits a, Traits b) { double e = 0; for (int i = 0; i < 9; i++) { double d = a.Tone[i] - b.Tone[i]; e += Weigh[i] * d * d; } for (int i = 0; i < 6; i++) { double d = a.Lean[i] - b.Lean[i]; e += (i / 2 == 1 ? 9 : 6) * d * d; } double c = a.Color - b.Color; return e + 22 * c * c; }

        static readonly FilterParam[] Knobs = { FilterParam.Brightness, FilterParam.Contrast, FilterParam.Saturation, FilterParam.Temperature, FilterParam.Tint, FilterParam.Shadows, FilterParam.Highlights };
        // How far it may go: a filter has to stay playable, whatever the picture looks like.
        static readonly double[] Low = { -.14, .86, .1, -75, -60, -60, -90 }, High = { .10, 1.5, 2.1, 75, 60, 90, 70 }, Step = { .08, .15, .3, 30, 25, 40, 40 };

        /// <summary>The filter that brings "game" closest to "goal", and how much of the way it gets, from 0 to 1.</summary>
        public static FilterValues Match(Sample game, Sample goal, out double close)
        {
            var light = new double[Math.Max(game.Count, goal.Count)]; var want = Of(goal, null, light); var v = new FilterValues(); var is_ = Of(game, null, light);
            // A bright beach and a dark forest can have the same style: most of the difference in brightness is the scene, not the look.
            double shift = (want.Tone[4] - is_.Tone[4]) * .72; for (int i = 0; i < 9; i++) want.Tone[i] = ColorMath.Clamp01(want.Tone[i] - shift); double before = Off(is_, want);
            double Cost(FilterValues x) { double e = Off(Of(game, x, light), want); for (int i = 0; i < Knobs.Length; i++) { double d = (x.Get(Knobs[i]) - ParamSpec.Of(Knobs[i]).Default) / (High[i] - Low[i]); e += .0016 * d * d; } return e; } // of two ways to get there, the gentler one
            double best = Cost(v); var step = (double[])Step.Clone();
            for (int round = 0; round < 26; round++)
            {
                bool moved = false; for (int i = 0; i < Knobs.Length; i++)
                    foreach (int dir in new[] { 1, -1 })
                    {
                        double was = v.Get(Knobs[i]), to = Math.Max(Low[i], Math.Min(High[i], was + dir * step[i])); if (Math.Abs(to - was) < 1e-6) continue; v.Set(Knobs[i], to); double c = Cost(v); if (c < best - 1e-9) { best = c; moved = true; double more = Math.Max(Low[i], Math.Min(High[i], to + dir * step[i])); v.Set(Knobs[i], more); double c2 = Cost(v); if (c2 < best) best = c2; else v.Set(Knobs[i], to); break; } v.Set(Knobs[i], was);
                    }
                if (!moved) { for (int i = 0; i < step.Length; i++) step[i] *= .5; if (step[0] < .003) break; }
            }
            foreach (var k in Knobs) { var s = ParamSpec.Of(k); v.Set(k, s.Clamp(Math.Round(v.Get(k) / s.Step) * s.Step)); } double after = Off(Of(game, v, light), want); close = before < 4e-4 ? 1 : Math.Max(0, Math.Min(1, 1 - Math.Sqrt(after / before))); return v;
        }

        /// <summary>A weaker or stronger version of it. 1 is as worked out.</summary>
        public static FilterValues At_(FilterValues v, double strength) { var r = v.Clone(); foreach (var k in Knobs) { var s = ParamSpec.Of(k); r.Set(k, s.Clamp(Math.Round((s.Default + (v.Get(k) - s.Default) * strength) / s.Step) * s.Step)); } return r; }
    }

    /// <summary>Drop in a picture whose colors you like; your game gets the same look.</summary>
    public sealed class CopyLookDialog : Dialog
    {
        static AppController Ctl => Ui.Form.Ctl; Bitmap goal, game; string name = ""; FilterValues made; double close, strength = 1; int job; bool busy, off; string trouble = ""; Button pick, paste, own, save, use, cancel, compare; Slider how; RectangleF left, right, sliderText;
        public CopyLookDialog(string file = null) { W = 940; Hh = 560; first = file; } readonly string first;
        public override void Opened() { game = Copy(Scene.PreviewPicture(Ctl.EditSelected, Presets.All[0]), 960); if (first != null) Load(first); }
        static Bitmap Copy(Image i, int wide) { double k = Math.Min(1, wide / (double)i.Width); var b = new Bitmap(Math.Max(1, (int)(i.Width * k)), Math.Max(1, (int)(i.Height * k)), PixelFormat.Format32bppPArgb); using (var g = Graphics.FromImage(b)) { g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.Half; g.DrawImage(i, new Rectangle(0, 0, b.Width, b.Height)); } return b; }
        public void Demo(Image i, string n) { name = n; goal = Copy(i, 960); Work(); }
        /// <summary>After "Your game": the same picture from now on, also on the Filters page.</summary>
        void Own() { var f = Ui.Form.PickImage("Pick a screenshot of your game, without a filter"); if (f == null) return; try { var b = Read(f); game?.Dispose(); game = b; Work(); } catch { Ui.Form.ShowToast("That picture couldn't be opened"); } }

        static Bitmap Read(string file) { var data = File.ReadAllBytes(file); using (var m = new MemoryStream(data)) using (var i = Image.FromStream(m)) return Copy(i, 960); }
        void Load(string file) { try { var b = Read(file); goal?.Dispose(); goal = b; name = Path.GetFileNameWithoutExtension(file); trouble = ""; Work(); } catch { trouble = "That picture couldn't be opened."; Ui.Invalidate(); } }
        public override bool Drop(string[] files) { var f = files.FirstOrDefault(IsPicture); if (f == null) return false; Load(f); return true; }
        public static bool IsPicture(string f) => new[] { ".jpg", ".jpeg", ".png", ".bmp", ".gif", ".webp", ".jfif" }.Contains(Path.GetExtension(f).ToLowerInvariant());
        void Paste() { try { using (var i = Clipboard.GetImage()) if (i != null) { goal?.Dispose(); goal = Copy(i, 960); name = "Copied picture"; Work(); return; } var l = Clipboard.GetFileDropList(); if (l.Count > 0 && Drop(l.Cast<string>().ToArray())) return; } catch { } Ui.Form.ShowToast("There's no picture to paste. Copy one first"); }

        void Work()
        {
            if (goal == null || game == null) return; int my = ++job; busy = true; made = null; var a = LookMatch.Take(game); var b = LookMatch.Take(goal); Ui.Invalidate();
            BoostPage.Work(() => { var v = LookMatch.Match(a, b, out double c); return () => { if (my != job) return; busy = false; made = v; close = c; Ui.Invalidate(); }; });
        }
        FilterValues Now => made == null ? null : LookMatch.At_(made, strength);

        public override void Build()
        {
            Children.Clear(); pick = Add(new Button { Text = "Pick a picture", Icon = Icons.Folder, IconSize = 16, Style = BtnStyle.Secondary, OnClick = () => { var f = Ui.Form.PickImage("Pick a picture whose colors you like"); if (f != null) Load(f); } }); paste = Add(new Button { Text = "Paste", Style = BtnStyle.Ghost, OnClick = Paste });
            own = Add(new Button { Text = "Use my game", Icon = Icons.Camera, IconSize = 16, Style = BtnStyle.Secondary, Hint = "A screenshot of your game without a filter gives the best match", OnClick = Own }); compare = Add(new Button { TextFn = () => off ? "With filter" : "Without", Style = BtnStyle.Ghost, EnabledWhen = () => made != null, OnClick = () => { off = !off; Ui.Invalidate(); } });
            how = Add(new Slider { Min = 0, Max = 1.5, Default = 1, Step = .05, Get = () => strength, Set = v => { strength = v; Ui.Invalidate(); }, Look = SliderLook.Accent, EnabledWhen = () => made != null, Format = v => Math.Round(v * 100) + "%", FillFrom = 0 });
            cancel = Add(new Button { Text = "Close", Style = BtnStyle.Ghost, OnClick = () => Ui.Form.CloseDialog() }); use = Add(new Button { Text = "Try it out", Style = BtnStyle.Secondary, Hint = "Puts the values on the Filters page, to change them further", EnabledWhen = () => made != null, OnClick = () => { var v = Now; Ui.Form.CloseDialog(); Ctl.SetValues(v); Ui.Form.ShowPage(PageId.Filters); } }); save = Add(new Button { Text = "Save as filter", Icon = Icons.Plus, IconSize = 15, Style = BtnStyle.Primary, EnabledWhen = () => made != null, OnClick = Accept });
        }
        public override void Accept()
        {
            var v = Now; if (v == null) return; string n = name.Length == 0 ? "Copied look" : Words.Line(name); if (n.Length > 28) n = n.Substring(0, 28).Trim(); Ui.Form.CloseDialog(); Ui.Form.Prompt("Save this look", "It goes to My profiles and on your screen.", n, "Save", x => { Ctl.SetValues(v); Ctl.SaveAsProfile(x); Ui.Form.ShowPage(PageId.Filters); Ui.Form.ShowToast("Saved and applied"); });
        }

        public override void Layout(RectangleF full)
        {
            W = Math.Min(940, full.Width / S - 40); Hh = Math.Min(560, full.Height / S - 30); base.Layout(full); float p = 26 * S, gap = 20 * S, w = (Card.Width - 2 * p - gap) / 2, top = Card.Y + 88 * S, h = Math.Min(w * 9 / 16, Card.Height - 270 * S); left = new RectangleF(Card.X + p, top, w, h); right = new RectangleF(left.Right + gap, top, w, h); float y = top + h + 12 * S;
            pick.Bounds = new RectangleF(left.X, y, 152 * S, 36 * S); paste.Bounds = new RectangleF(pick.Bounds.Right + 6 * S, y, 76 * S, 36 * S); own.Bounds = new RectangleF(right.X, y, 144 * S, 36 * S); compare.Bounds = new RectangleF(own.Bounds.Right + 6 * S, y, 108 * S, 36 * S);
            float by = Card.Bottom - 60 * S; save.Bounds = new RectangleF(Card.Right - p - 146 * S, by, 146 * S, 40 * S); use.Bounds = new RectangleF(save.Bounds.X - 116 * S, by, 106 * S, 40 * S); cancel.Bounds = new RectangleF(Card.X + p - 8 * S, by, 80 * S, 40 * S); float sy = y + 52 * S; sliderText = new RectangleF(left.X, sy, 108 * S, 28 * S); how.Bounds = new RectangleF(left.X + 108 * S, sy, Math.Max(60 * S, w - 168 * S), 28 * S);
        }

        protected override void PaintSelf(Graphics g)
        {
            base.PaintSelf(g); float p = 26 * S; Theme.Txt(g, "Copy a look", Theme.F(20, semibold: true), Theme.Text, new RectangleF(Card.X + p, Card.Y + 18 * S, 400 * S, 30 * S)); Theme.Txt(g, "Any picture with colors you like: a screenshot, a movie, a photo. Your game gets the same light and colors.", Theme.F(13.5f), Theme.TextMuted, new RectangleF(Card.X + p, Card.Y + 48 * S, Card.Width - 2 * p, 24 * S));
            void Pic(RectangleF r, Image i, string label) { var st = g.Save(); using (var c = Theme.Round(r, 14 * S)) g.SetClip(c, CombineMode.Intersect); Scene.DrawCover(g, i, r); g.Restore(st); Theme.StrokeRound(g, r, 14 * S, Theme.White(36), Math.Max(1, S)); float w = Theme.Measure(label, Theme.F(12, semibold: true)).Width + 22 * S; var t = new RectangleF(r.X + 12 * S, r.Y + 12 * S, w, 26 * S); Theme.FillRound(g, t, 8 * S, Theme.Black(170)); Theme.Txt(g, label, Theme.F(12, semibold: true), Color.White, t, Theme.H.Center); }
            if (goal != null) Pic(left, goal, "The look you want");
            else
            {
                Theme.FillRound(g, left, 14 * S, Theme.White(6)); using (var pn = new Pen(Theme.WithAlpha(Theme.Accent, 130), Math.Max(1, 1.4f * S)) { DashPattern = new[] { 5f, 4f } }) using (var path = Theme.Round(RectangleF.Inflate(left, -1, -1), 14 * S)) g.DrawPath(pn, path); float d = 34 * S; Icons.Camera(g, new RectangleF(left.X + (left.Width - d) / 2, left.Y + left.Height / 2 - 50 * S, d, d), Theme.Accent);
                Theme.Txt(g, "Drop a picture here", Theme.F(16, semibold: true), Theme.Text, new RectangleF(left.X, left.Y + left.Height / 2 - 6 * S, left.Width, 26 * S), Theme.H.Center); Theme.Txt(g, trouble.Length > 0 ? trouble : "Or pick or paste one below.", Theme.F(13), trouble.Length > 0 ? Theme.Amber : Theme.TextMuted, new RectangleF(left.X, left.Y + left.Height / 2 + 20 * S, left.Width, 22 * S), Theme.H.Center);
            }
            if (game != null) { var v = off ? null : Now; if (v == null) Pic(right, game, busy ? "Working it out…" : "Your game"); else { var b = Scene.FilteredAt(game, v, (int)right.Width, (int)right.Height, 0); Pic(right, b, "Your game with it"); } }
            Theme.Txt(g, "How strong", Theme.F(14), made == null ? Theme.TextDim : Theme.Text, sliderText); Theme.Txt(g, Math.Round(strength * 100) + "%", Theme.F(13.5f, semibold: true), made == null ? Theme.TextDim : Theme.Text, new RectangleF(how.Bounds.Right + 4 * S, how.Bounds.Y, 56 * S, how.Bounds.Height), Theme.H.Right);
            if (made == null) return; string say = close > .7 ? "A close match." : close > .4 ? "Most of the way there. A filter changes the whole picture at once, so it can't do everything an artist did." : "Only part of it. The two pictures are very different; one with a similar scene works better."; Theme.Txt(g, say, Theme.F(13), close > .7 ? Theme.Green : Theme.TextMuted, new RectangleF(right.X, how.Bounds.Y - 2 * S, right.Width, 40 * S), Theme.H.Left, false, true);
        }
        public override void Closed() { job++; goal?.Dispose(); game?.Dispose(); goal = game = null; }
    }
}
