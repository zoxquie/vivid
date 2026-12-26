using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace Vivid
{
    /// <summary>Pick a few clips, choose the good part of each, and get one video.</summary>
    public sealed class MontageDialog : Dialog
    {
        sealed class Pick { public ClipFile F; public double From, Until; }
        const int Most = 10, PerPage = 12; readonly Action done; List<ClipFile> files = new List<ClipFile>(); int total, page; readonly List<Pick> picks = new List<Pick>(); int step, sel; double progress = -1; volatile bool stop, gone; string trouble = ""; static AppController Ctl => Ui.Form.Ctl; static MontageChoice C => Ctl.Settings.Clips.Montage;
        Button next, back, cancel, older, newer, music; readonly List<(int row, int n, Button b)> second = new List<(int, int, Button)>(); readonly List<Tile> tiles = new List<Tile>(); readonly List<Line> lines = new List<Line>(); Slider game, song; RectangleF left, right, screen; Bitmap picture; readonly object gate = new object(); Thread worker; readonly AutoResetEvent wake = new AutoResetEvent(false); (string path, double at)? want;
        public MontageDialog(Action done) { this.done = done; W = 980; Hh = 660; }

        public override void Opened()
        {
            if (!Native.IsWindows) return; Read(); worker = new Thread(Work) { IsBackground = true, Name = "Montage preview" }; worker.SetApartmentState(ApartmentState.MTA); worker.Start();
        }
        void Read() { string dir = Ctl.Settings.Clips.Place; int n = (page + 1) * PerPage, skip = page * PerPage; BoostPage.Work(() => { List<ClipFile> l; int t = 0; try { l = ClipFile.In(dir, n, out t).Where(f => f.Seconds > .5).ToList(); } catch { l = new List<ClipFile>(); } return () => { if (gone) { foreach (var f in l) f.Picture?.Dispose(); return; } var old = files; files = l.Skip(skip).ToList(); total = t; Build(); Layout(Bounds); foreach (var f in l.Take(skip).Concat(old.Where(f => picks.All(p => p.F != f)))) f.Picture?.Dispose(); Ui.Invalidate(); }; }); }
        public void Demo(List<ClipFile> l, int step, Bitmap pic) { files = l; total = l.Count; picture = pic; foreach (var f in l.Take(4)) Toggle(f); if (picks.Count > 1) { picks[1].From = 6; picks[1].Until = 17.5; } this.step = step; Build(); Layout(Bounds); }

        void Toggle(ClipFile f)
        {
            var p = picks.FirstOrDefault(x => x.F.Path == f.Path); if (p != null) picks.Remove(p); else if (picks.Count >= Most) { Ui.Form.ShowToast("Ten clips is the most"); return; } else picks.Add(new Pick { F = f, From = f.Seconds > 14 ? f.Seconds - 10 : 0, Until = f.Seconds }); Ui.Invalidate(); // the good moment is nearly always at the end
        }

        // ---------------- first: which ones ----------------

        sealed class Tile : Widget
        {
            readonly MontageDialog d; public readonly ClipFile F; public Tile(MontageDialog d, ClipFile f) { this.d = d; F = f; } public override bool Interactive => true; public override void Click() => d.Toggle(F);
            protected override void PaintSelf(Graphics g)
            {
                int n = d.picks.FindIndex(p => p.F.Path == F.Path); float t = Anim.To(this, "on", n >= 0 ? 1 : 0, 14f); var r = Bounds; var pic = new RectangleF(r.X, r.Y, r.Width, r.Height - 24 * S); var st = g.Save(); using (var c = Theme.Round(pic, 10 * S)) g.SetClip(c, CombineMode.Intersect); if (F.Picture != null) Scene.DrawCover(g, F.Picture, pic); else using (var b = new SolidBrush(Theme.Surface3)) g.FillRectangle(b, pic); if (t < 1) using (var b = new SolidBrush(Theme.Black((int)(70 * (1 - t) * (1 - HoverT))))) g.FillRectangle(b, pic); g.Restore(st);
                Theme.StrokeRound(g, pic, 10 * S, Theme.Mix(Theme.White(30 + (int)(60 * HoverT)), Theme.Accent, t), (1 + 1.2f * t) * S); if (n >= 0) { var o = new RectangleF(pic.Right - 32 * S, pic.Y + 8 * S, 24 * S, 24 * S); using (var b = new SolidBrush(Theme.Accent)) g.FillEllipse(b, o); Theme.Txt(g, (n + 1).ToString(), Theme.F(13, semibold: true), Theme.OnAccent, o, Theme.H.Center); }
                string len = Time(F.Seconds); float lw = Theme.Measure(len, Theme.F(11.5f, true)).Width + 12 * S; var lb = new RectangleF(pic.X + 7 * S, pic.Bottom - 26 * S, lw, 19 * S); Theme.FillRound(g, lb, 5 * S, Theme.Black(170)); Theme.Txt(g, len, Theme.F(11.5f, semibold: true), Color.White, lb, Theme.H.Center); Theme.Txt(g, Short(F), Theme.F(12), Theme.TextMuted, new RectangleF(r.X + 2 * S, pic.Bottom + 4 * S, r.Width - 4 * S, 18 * S));
            }
        }
        static string Short(ClipFile f) => System.Text.RegularExpressions.Regex.Replace(f.Name, @"\s\d{4}-\d\d-\d\d \d\d\.\d\d\.\d\d$", "") + "  ·  " + HistoryPage.Day(f.When);
        static string Time(double s) => (int)(s + .05) / 60 + ":" + ((s + .05) % 60 < 10 ? "0" : "") + ((int)((s + .05) % 60)).ToString();

        // ---------------- then: which part, in which order ----------------

        sealed class Line : Widget
        {
            readonly MontageDialog d; public readonly Pick P; int held; float grab; double was; readonly Button up, down, del;
            public Line(MontageDialog d, Pick p) { this.d = d; P = p; up = Add(new Button { Text = "↑", Style = BtnStyle.Ghost, Radius = 7, Hint = "Earlier", EnabledWhen = () => d.picks.IndexOf(p) > 0 && d.progress < 0, OnClick = () => d.Move(p, -1) }); down = Add(new Button { Text = "↓", Style = BtnStyle.Ghost, Radius = 7, Hint = "Later", EnabledWhen = () => d.picks.IndexOf(p) < d.picks.Count - 1 && d.progress < 0, OnClick = () => d.Move(p, 1) }); del = Add(new Button { Icon = Icons.Trash, IconSize = 14, Style = BtnStyle.Ghost, Radius = 7, Hint = "Leave it out", EnabledWhen = () => d.picks.Count > 1 && d.progress < 0, OnClick = () => { d.picks.Remove(p); d.sel = Math.Min(d.sel, d.picks.Count - 1); d.Build(); d.Layout(d.Bounds); d.Show(); } }); }
            RectangleF Bar => new RectangleF(Bounds.X + 78 * S, Bounds.Y + Bounds.Height * .56f, Bounds.Width - 180 * S, 12 * S); float X(double t) => Bar.X + (float)(t / P.F.Seconds) * Bar.Width; public override bool Interactive => true;
            public void Place(RectangleF r) { Bounds = r; float b = 28 * S, y = r.Y + (r.Height - b) / 2; del.Bounds = new RectangleF(r.Right - b - 4 * S, y, b, b); down.Bounds = new RectangleF(del.Bounds.X - b, y, b, b); up.Bounds = new RectangleF(down.Bounds.X - b, y, b, b); }
            public override void MouseDown(PointF p, MouseButtons b)
            {
                if (d.progress >= 0) return; d.sel = d.picks.IndexOf(P); float a = Math.Abs(p.X - X(P.From)), z = Math.Abs(p.X - X(P.Until)); bool on = p.Y > Bar.Y - 9 * S && p.X > Bar.X - 12 * S && p.X < Bar.Right + 12 * S; held = !on ? 0 : Math.Min(a, z) < 13 * S ? a < z ? 1 : 2 : p.X > X(P.From) && p.X < X(P.Until) ? 3 : 0; grab = p.X; was = P.From; d.Show(held == 2 ? P.Until - .05 : P.From); Ui.Invalidate();
            }
            public override void MouseDrag(PointF p)
            {
                if (held == 0) return; double t = Math.Max(0, Math.Min(1, (p.X - Bar.X) / Bar.Width)) * P.F.Seconds, len = P.Until - P.From; if (held == 1) P.From = Math.Max(0, Math.Min(t, P.Until - 1)); else if (held == 2) P.Until = Math.Min(P.F.Seconds, Math.Max(t, P.From + 1)); else { P.From = Math.Max(0, Math.Min(P.F.Seconds - len, was + (p.X - grab) / Bar.Width * P.F.Seconds)); P.Until = P.From + len; } d.Show(held == 2 ? P.Until - .05 : P.From); Ui.Invalidate();
            }
            public override void MouseUp(PointF p, bool inside, MouseButtons b) => held = 0;
            protected override void PaintSelf(Graphics g)
            {
                var r = Bounds; bool on = d.picks.IndexOf(P) == d.sel; float t = Anim.To(this, "sel", on ? 1 : 0, 14f); Theme.FillRound(g, r, 11 * S, Theme.Mix(Theme.White(7 + (int)(6 * HoverT)), Theme.WithAlpha(Theme.Accent, 34), t)); if (t > 0) Theme.StrokeRound(g, r, 11 * S, Theme.WithAlpha(Theme.Accent, (int)(130 * t)), Math.Max(1, S));
                var pic = new RectangleF(r.X + 8 * S, r.Y + (r.Height - 34 * S) / 2, 60 * S, 34 * S); var st = g.Save(); using (var c = Theme.Round(pic, 6 * S)) g.SetClip(c, CombineMode.Intersect); if (P.F.Picture != null) Scene.DrawCover(g, P.F.Picture, pic); else using (var b = new SolidBrush(Theme.Surface3)) g.FillRectangle(b, pic); g.Restore(st);
                var bar = Bar; Theme.Txt(g, d.picks.IndexOf(P) + 1 + ".  " + Short(P.F), Theme.F(12.5f), Theme.Text, new RectangleF(bar.X, r.Y + r.Height * .1f, bar.Width - 60 * S, 18 * S)); Theme.Txt(g, (P.Until - P.From).ToString("0.0", CultureInfo.InvariantCulture) + " s", Theme.F(12.5f, semibold: true), Theme.AccentLight, new RectangleF(bar.Right - 60 * S, r.Y + r.Height * .1f, 60 * S, 18 * S), Theme.H.Right);
                Theme.FillRound(g, bar, 5 * S, Theme.White(20)); float a = X(P.From), z = X(P.Until); Theme.FillRound(g, new RectangleF(a, bar.Y, Math.Max(4 * S, z - a), bar.Height), 5 * S, Theme.WithAlpha(Theme.Accent, 150)); foreach (float x in new[] { a, z }) Theme.FillRound(g, new RectangleF(x - 3 * S, bar.Y - 3 * S, 6 * S, bar.Height + 6 * S), 3 * S, Theme.AccentLight);
            }
        }
        void Move(Pick p, int by) { int i = picks.IndexOf(p), to = i + by; if (to < 0 || to >= picks.Count) return; picks.RemoveAt(i); picks.Insert(to, p); sel = to; Build(); Layout(Bounds); Ui.Invalidate(); }
        void All(double last) { foreach (var p in picks) { p.Until = p.F.Seconds; p.From = last <= 0 ? 0 : Math.Max(0, p.F.Seconds - last); } Show(); Ui.Invalidate(); }

        Montage Planned(MontageChoice c = null) => new Montage(picks.Select(p => new MontagePart { Path = p.F.Path, From = p.From, Until = p.Until }), c ?? C);

        public override void Build()
        {
            Children.Clear(); tiles.Clear(); lines.Clear(); second.Clear(); bool Idle() => progress < 0;
            cancel = Add(new Button { TextFn = () => progress >= 0 ? "Stop" : "Close", Style = BtnStyle.Ghost, OnClick = () => { if (progress >= 0) stop = true; else Ui.Form.CloseDialog(); } });
            if (step == 0)
            {
                foreach (var f in files.Take(PerPage)) tiles.Add(Add(new Tile(this, f))); newer = Add(new Button { Text = "Newer", Style = BtnStyle.Ghost, OnClick = () => { page--; Read(); } }); newer.Visible = page > 0; older = Add(new Button { Text = "Older", Style = BtnStyle.Ghost, OnClick = () => { page++; Read(); } }); older.Visible = total > (page + 1) * PerPage;
                next = Add(new Button { TextFn = () => picks.Count < 2 ? "Pick at least two" : "Next, " + picks.Count + " clips", Style = BtnStyle.Primary, EnabledWhen = () => picks.Count >= 2, OnClick = () => { step = 1; sel = 0; Build(); Layout(Bounds); Show(); Ui.Invalidate(); } }); return;
            }
            foreach (var p in picks) lines.Add(Add(new Line(this, p))); back = Add(new Button { Text = "Back", Style = BtnStyle.Secondary, EnabledWhen = Idle, OnClick = () => { step = 0; Build(); Layout(Bounds); Ui.Invalidate(); } }); next = Add(new Button { Text = "Make it", Icon = Icons.Film, IconSize = 16, Style = BtnStyle.Primary, EnabledWhen = Idle, OnClick = Make });
            void Choose(int row, string[] names, Func<int, bool> on, Action<int> set) { for (int i = 0; i < names.Length; i++) { int n = i; var b = Add(new Button { Text = names[i], Style = BtnStyle.Subtle, Radius = 9, SelectedWhen = () => on(n), EnabledWhen = Idle, OnClick = () => { set(n); Ctl.SaveSoon(); Ui.Invalidate(); } }); second.Add((row, names.Length, b)); } }
            Choose(0, new[] { "Last 5 s", "Last 10 s", "Last 15 s", "All" }, i => { double v = new[] { 5.0, 10, 15, 0 }[i]; return picks.All(p => Math.Abs(p.Until - p.F.Seconds) < .05 && Math.Abs(p.From - (v <= 0 ? 0 : Math.Max(0, p.F.Seconds - v))) < .05); }, i => All(new[] { 5.0, 10, 15, 0 }[i]));
            Choose(1, new[] { "Wide", "Tall", "Square" }, i => C.Shape == i, i => C.Shape = i); Choose(2, new[] { "Cut the sides", "Whole picture" }, i => C.Whole == (i == 1), i => C.Whole = i == 1); Choose(3, new[] { "Cut", "Blend", "Black", "Flash" }, i => C.Join == i, i => C.Join = i);
            music = Add(new Button { TextFn = () => C.Music.Length == 0 ? "Add music…" : Path.GetFileNameWithoutExtension(C.Music), Icon = C.Music.Length == 0 ? Icons.Plus : (Icons.Drawer)Icons.Speaker, IconSize = 15, Style = BtnStyle.Secondary, Hint = "MP3, M4A, WAV, WMA or FLAC", EnabledWhen = Idle, OnClick = PickMusic });
            game = Add(new Slider { Min = 0, Max = 200, Default = 100, Step = 5, Get = () => C.GameLevel, Set = v => { C.GameLevel = (int)v; Ctl.SaveSoon(); Ui.Invalidate(); }, Look = SliderLook.Accent, Format = v => Math.Round(v) + "%", FillFrom = 0, EnabledWhen = Idle }); song = Add(new Slider { Min = 0, Max = 200, Default = 60, Step = 5, Get = () => C.MusicLevel, Set = v => { C.MusicLevel = (int)v; Ctl.SaveSoon(); Ui.Invalidate(); }, Look = SliderLook.Accent, Format = v => Math.Round(v) + "%", FillFrom = 0, EnabledWhen = () => Idle() && C.Music.Length > 0 });
        }
        static bool IsMusic(string f) => new[] { ".mp3", ".m4a", ".aac", ".wav", ".wma", ".flac", ".ogg", ".opus" }.Contains(Path.GetExtension(f).ToLowerInvariant());
        void Use(string f) { C.Music = f; Ctl.SaveSoon(); Build(); Layout(Bounds); Ui.Invalidate(); }
        void PickMusic()
        {
            void Ask() { using (var d = new OpenFileDialog { Filter = "Music|*.mp3;*.m4a;*.aac;*.wav;*.wma;*.flac;*.ogg;*.opus|All files|*.*", Title = "Pick a song" }) { try { d.InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyMusic); } catch { } if (d.ShowDialog(Ui.Form) == DialogResult.OK) Use(d.FileName); } }
            if (C.Music.Length == 0) { Ask(); return; } var m = Ui.Form.NewMenu(); m.Items.Add("Another song…", null, (s, e) => Ask()); m.Items.Add("No music", null, (s, e) => Use("")); Ui.Form.ShowMenu(m, new PointF(music.Bounds.X, music.Bounds.Bottom + 4 * S));
        }
        public override bool Drop(string[] files) { var f = files.FirstOrDefault(IsMusic); if (f == null || step == 0 || progress >= 0) return false; Use(f); return true; }
        public override void Accept() { }

        public override void Layout(RectangleF full)
        {
            W = Math.Min(980, full.Width / S - 40); Hh = Math.Min(660, full.Height / S - 24); base.Layout(full); float p = 26 * S, by = Card.Bottom - 58 * S, bh = 40 * S, top = Card.Y + 84 * S; cancel.Bounds = new RectangleF(Card.X + p - 8 * S, by, 84 * S, bh);
            if (step == 0)
            {
                next.Bounds = new RectangleF(Card.Right - p - 172 * S, by, 172 * S, bh); older.Bounds = new RectangleF(next.Bounds.X - 88 * S, by, 80 * S, bh); newer.Bounds = new RectangleF(older.Bounds.X - 84 * S, by, 80 * S, bh); float w = Card.Width - 2 * p, gap = 14 * S, room = by - 14 * S - top, tw = (w - 3 * gap) / 4, th = Math.Min((room - 2 * gap) / 3, tw * 9 / 16 + 24 * S); for (int i = 0; i < tiles.Count; i++) tiles[i].Bounds = new RectangleF(Card.X + p + i % 4 * (tw + gap), top + i / 4 * (th + gap), tw, th); return;
            }
            next.Bounds = new RectangleF(Card.Right - p - 124 * S, by, 124 * S, bh); back.Bounds = new RectangleF(next.Bounds.X - 92 * S, by, 84 * S, bh); float rw = 372 * S; right = new RectangleF(Card.Right - p - rw, top, rw, by - 12 * S - top); left = new RectangleF(Card.X + p, top, right.X - 22 * S - Card.X - p, right.Height);
            float ly = left.Y + 44 * S, lh = Math.Min(56 * S, (left.Bottom - ly) / Math.Max(1, lines.Count) - 6 * S); foreach (var l in lines) { l.Place(new RectangleF(left.X, ly, left.Width, lh)); ly += lh + 6 * S; }
            screen = new RectangleF(right.X, right.Y, right.Width, right.Width * 9 / 16); float y = screen.Bottom + 12 * S, label = 74 * S;
            foreach (var g in second.GroupBy(b => b.row)) { int n = g.First().n, i = 0; bool first = g.Key == 0; float x0 = first ? left.X : right.X + label, w = first ? left.Width : right.Width - label, bw = (w - (n - 1) * 6 * S) / n, yy = first ? left.Y : y + (g.Key - 1) * 36 * S; foreach (var (_, _, b) in g) { b.Bounds = new RectangleF(x0 + i++ * (bw + 6 * S), yy, bw, (first ? 32 : 30) * S); } }
            y += 3 * 36 * S; music.Bounds = new RectangleF(right.X + label, y, right.Width - label, 32 * S); y += 38 * S; game.Bounds = new RectangleF(right.X + label - 8 * S, y, right.Width - label - 40 * S, 26 * S); song.Bounds = new RectangleF(right.X + label - 8 * S, y + 28 * S, right.Width - label - 40 * S, 26 * S); foreach (var b in second.Where(b => b.row == 2)) b.b.Visible = C.Shape != 0;
        }

        protected override void PaintSelf(Graphics g)
        {
            base.PaintSelf(g); float p = 26 * S; Theme.Txt(g, step == 0 ? "Make a montage" : "Choose the good parts", Theme.F(20, semibold: true), Theme.Text, new RectangleF(Card.X + p, Card.Y + 16 * S, 500 * S, 30 * S));
            Theme.Txt(g, step == 0 ? "Click your clips in the order you want them." : "Drag the ends of each bar. The clips themselves stay as they are.", Theme.F(13.5f), Theme.TextMuted, new RectangleF(Card.X + p, Card.Y + 46 * S, Card.Width - 2 * p, 24 * S));
            if (step == 0) { if (files.Count == 0) Theme.Txt(g, Native.IsWindows && total == 0 ? "No clips yet. Save a few while you play, then come back." : "Looking…", Theme.F(14), Theme.TextMuted, new RectangleF(Card.X, Card.Y, Card.Width, Card.Height), Theme.H.Center); return; }
            foreach (var b in second.Where(b => b.row == 2)) b.b.Visible = C.Shape != 0;
            Theme.FillRound(g, screen, 12 * S, Color.Black); lock (gate) if (picture != null) Preview(g); if (trouble.Length > 0) Theme.Txt(g, trouble, Theme.F(13), Theme.Amber, RectangleF.Inflate(screen, -20 * S, 0), Theme.H.Center, false, true); Theme.StrokeRound(g, screen, 12 * S, Theme.White(30), Math.Max(1, S));
            void Name(string t, float y, float h) => Theme.Txt(g, t, Theme.F(13), Theme.TextMuted, new RectangleF(right.X, y, 72 * S, h)); foreach (var k in new[] { (1, "Shape"), (2, "Fit"), (3, "Joins") }) if (k.Item1 != 2 || C.Shape != 0) Name(k.Item2, second.First(b => b.row == k.Item1).b.Bounds.Y, 30 * S); Name("Music", music.Bounds.Y, 32 * S); Name("Game", game.Bounds.Y, 26 * S); Name("Song", song.Bounds.Y, 26 * S);
            Theme.Txt(g, C.GameLevel + "%", Theme.F(12.5f), Theme.Text, new RectangleF(right.Right - 46 * S, game.Bounds.Y, 46 * S, 26 * S), Theme.H.Right); Theme.Txt(g, C.MusicLevel + "%", Theme.F(12.5f), C.Music.Length > 0 ? Theme.Text : Theme.TextDim, new RectangleF(right.Right - 46 * S, song.Bounds.Y, 46 * S, 26 * S), Theme.H.Right);
            var m = Planned(); float x = cancel.Bounds.Right + 14 * S, w = back.Bounds.X - x - 16 * S; if (progress < 0) Theme.Txt(g, Time(m.Seconds) + " long, " + m.W + " × " + m.H + ", about " + Math.Max(1, Math.Round(m.Bytes / 1e6)) + " MB", Theme.F(13.5f), Theme.TextMuted, new RectangleF(x, cancel.Bounds.Y, w, cancel.Bounds.Height), Theme.H.Right);
            else { var bar = new RectangleF(x, cancel.Bounds.Y + 17 * S, w - 54 * S, 6 * S); Theme.FillRound(g, bar, 3 * S, Theme.White(24)); Theme.FillRound(g, new RectangleF(bar.X, bar.Y, Math.Max(6 * S, (float)(bar.Width * progress)), bar.Height), 3 * S, Theme.Accent); Theme.Txt(g, Math.Round(progress * 100) + "%", Theme.F(13, semibold: true), Theme.Text, new RectangleF(bar.Right + 8 * S, bar.Y - 8 * S, 46 * S, 22 * S)); }
        }
        /// <summary>The frame the way it will be in the video.</summary>
        void Preview(Graphics g)
        {
            float want = C.Shape == 1 ? 9 / 16f : C.Shape == 2 ? 1 : 16 / 9f, h = screen.Height, w = h * want; if (w > screen.Width) { w = screen.Width; h = w / want; } var o = new RectangleF(screen.X + (screen.Width - w) / 2, screen.Y + (screen.Height - h) / 2, w, h); var st = g.Save(); using (var c = Theme.Round(screen, 12 * S)) g.SetClip(c, CombineMode.Intersect); g.IntersectClip(o); Scene.DrawCover(g, picture, o);
            if (C.Whole && C.Shape != 0) { using (var b = new SolidBrush(Theme.Black(150))) g.FillRectangle(b, o); float ph = w * picture.Height / picture.Width; g.DrawImage(picture, o.X, o.Y + (o.Height - ph) / 2, w, ph); } g.Restore(st);
        }

        // ---------------- the picture of the part you're looking at ----------------

        void Show(double at = -1) { if (sel < 0 || sel >= picks.Count) return; var p = picks[sel]; want = (p.F.Path, at < 0 ? p.From : at); wake.Set(); }
        void Post(Action a) { var f = Ui.Form; if (f == null || f.IsDisposed || !f.IsHandleCreated) return; try { f.BeginInvoke(new Action(() => { if (gone) return; a(); Ui.Invalidate(); })); } catch { } }
        void Work()
        {
            VideoFile v = null; Movie m = null; string path = "";
            try
            {
                while (!gone)
                {
                    wake.WaitOne(); var w = want; want = null; if (gone || w == null) continue;
                    try { if (w.Value.path != path) { v?.Dispose(); v = null; path = w.Value.path; m = Movie.Open(path); v = new VideoFile(path, m.W, m.H); } if (v == null) continue; long goal = (long)(w.Value.at * 1e7) - m.Step / 2; v.Seek(m.KeyBefore(w.Value.at)); bool any = false; while (!gone && want == null && v.Next(out long t)) { any = true; if (t >= goal) break; } if (!any) continue; var b = v.Picture(720); lock (gate) { picture?.Dispose(); picture = b; } Post(() => trouble = ""); }
                    catch (Exception ex) { Program.Log(ex, quiet: true); path = ""; Post(() => trouble = ex is InvalidDataException ? "This clip can't be used: " + ex.Message + "." : "Windows couldn't open this clip."); }
                }
            }
            finally { v?.Dispose(); }
        }

        void Make()
        {
            if (progress >= 0) return; if (C.Music.Length > 0 && !File.Exists(C.Music)) { Ui.Form.ShowToast("The song isn't there anymore"); Use(""); return; }
            progress = 0; stop = false; var c = new MontageChoice { Shape = C.Shape, Whole = C.Whole, Join = C.Join, GameLevel = C.GameLevel, MusicLevel = C.MusicLevel, Music = C.Music }; var m = Planned(c); string dir = Ctl.Settings.Clips.Place, path = Path.Combine(dir, "Montage " + DateTime.Now.ToString("yyyy-MM-dd HH.mm.ss", CultureInfo.InvariantCulture) + ".mp4"), part = path + ".part"; var ctl = Ctl;
            var t = new Thread(() =>
            {
                string error = ""; Native.KeepUp(true); try { if (new DriveInfo(Path.GetPathRoot(Path.GetFullPath(dir))).AvailableFreeSpace < m.Bytes + (200L << 20)) throw new IOException("the drive is nearly full"); m.Save(part, x => { Post(() => progress = x); return !stop && !gone; }); File.Move(part, path); ClipFile.MakePicture(path); }
                catch (OperationCanceledException) { error = "Stopped"; } catch (Exception ex) { Program.Log(ex, quiet: true); error = "It couldn't be made: " + ex.Message; } Native.KeepUp(false); if (error.Length > 0) try { File.Delete(part); } catch { }
                Post(() => { progress = -1; if (error.Length > 0) { Ui.Form.ShowToast(error); return; } ctl.Clips.RaiseLibrary(); Ui.Form.CloseDialog(); Ui.Form.ShowToast("Your montage is with your clips"); done?.Invoke(); });
            }) { IsBackground = true, Name = "Montage", Priority = ThreadPriority.BelowNormal }; t.SetApartmentState(ApartmentState.MTA); t.Start(); Ui.Invalidate();
        }
        public override bool Busy => progress >= 0;
        public override void Closed() { gone = true; stop = true; wake.Set(); lock (gate) { picture?.Dispose(); picture = null; } foreach (var f in files.Concat(picks.Select(p => p.F)).Distinct()) f.Picture?.Dispose(); }
    }
}
