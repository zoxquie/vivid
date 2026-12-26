using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;

namespace Vivid
{
    // ================================================================== quick menu

    public sealed class QuickPage : FlowPage
    {
        public QuickPage() { Title = "Quick menu"; Subtitle = "Change filter, crosshair and volumes without leaving the game."; Split = 0.5f; }
        static QuickSettings T => Ctl.Settings.Quick;

        sealed class Stage : Widget
        {
            Bitmap menu; string key = "";
            public void Drop() { menu?.Dispose(); menu = null; key = ""; }
            protected override void PaintSelf(Graphics g)
            {
                var r = Bounds; Scene.Cover(g, Scene.PreviewPicture(Ctl.OnScreen, Presets.All[0]), r, 18 * S);
                var apps = new List<SoundApp> { new SoundApp { Program = "RustClient", Title = "Rust", Volume = 1, Active = true }, new SoundApp { Program = "Discord", Title = "Discord", Volume = .8, Active = true }, new SoundApp { Program = "Spotify", Title = "Spotify", Volume = .35 } };
                var items = QuickMenu.ItemsFor(Ctl, apps, new SoundApp { Volume = .6 }); if (items.Count == 0) return;
                string k0 = string.Join("|", items.Select(i => i.Name + i.Value() + i.On?.Invoke())) + "|" + T.Size + "," + T.Back + "," + DateTime.Now.ToShortTimeString() + Theme.Accent.ToArgb() + Theme.Surface.ToArgb() + Theme.RegularFamily + Theme.Scale;
                if (menu == null || k0 != key) { menu?.Dispose(); menu = QuickMenu.Render(Ctl, T, items, Math.Min(1, items.Count - 1), new float[0], new StatValues { Fps = 143 }); key = k0; }
                float k = Math.Min(1, (r.Height - 36 * S) / menu.Height), pw = menu.Width * k, ph = menu.Height * k, m = 26 * S, x = T.Place == 0 ? r.X + m : T.Place == 1 ? r.X + (r.Width - pw) / 2 : r.Right - m - pw; var at = new RectangleF(x, r.Y + (r.Height - ph) / 2, pw, ph); var pic = menu;
                RenderCache.Draw(g, RenderCache.Key("quickstage", Scene.IdOf(pic), k), at, gg => { gg.InterpolationMode = InterpolationMode.HighQualityBicubic; gg.DrawImage(pic, at); }, snap: true);
                Theme.StrokeRound(g, r, 18 * S, Theme.White(30), Math.Max(1, S));
            }
        }
        Stage stage;
        void Edited() { Ctl.SaveSoon(); Ui.Invalidate(); }

        protected override void BuildCards()
        {
            stage?.Drop(); stage = SetTop(new Stage(), w => 400 * S, r => stage.Bounds = r);
            var use = Card(0, "Open it", "Keys", Icons.Keyboard, Theme.Accent);
            use.AddRow(SwitchRow("Quick menu", () => "Opens over the game. The game stays in front and keeps running.", () => T.On, v => { T.On = v; Ctl.RegisterHotkeys(); Edited(); }));
            use.AddRow(new ControlRow("Key", () => "Opens and closes it.", new KeyBindButton { Get = () => T.Key, Set = k => Ctl.SetGlobalKey("menu", k) }, 170, 38));
            use.AddRow(new SliderRow("Closes after", 0, 30, 8, 1, () => T.Wait, v => { T.Wait = (int)v; Edited(); }, v => v < 1 ? "Never" : Math.Round(v) + " s", SliderLook.Accent));
            use.FooterNote = () => "Up and down choose, left and right change. Those four keys belong to the menu only while it's open. The mouse works too when the game shows its cursor. In exclusive fullscreen it can't be seen, so use borderless.";
            var look = Card(1, "Look", "Where and how big", Icons.Brush, Theme.Blue);
            look.AddRow(new ChoiceRow("Side", 3, 34, 3, i => new[] { "Left", "Middle", "Right" }[i], i => T.Place == i && Ctl.Settings.Layout?.ContainsKey("menu") != true, i => { T.Place = i; Ctl.Unplace("menu"); Edited(); }));
            look.AddRow(new ControlRow("Anywhere else", () => "Drag it on your real screen.", new Button { Text = "Arrange", Icon = Icons.Layout, IconSize = 16, Style = BtnStyle.Secondary, OnClick = () => OverlayEditor.Open(Ctl, "", Rebuild) }, 124, 38));
            look.AddRow(new SliderRow("Size", 80, 160, 100, 5, () => T.Size, v => { T.Size = (int)v; Edited(); }, v => Math.Round(v) + "%", SliderLook.Accent));
            look.AddRow(new SliderRow("How solid", 40, 100, 88, 2, () => T.Back, v => { T.Back = (int)v; Edited(); }, v => Math.Round(v) + "%", SliderLook.Accent));
            look.AddRow(new ChoiceRow("What's in it", 3, 34, QuickSettings.Parts.Length, i => QuickSettings.PartNames[i], i => T.Shows(QuickSettings.Parts[i]), i => { string p = QuickSettings.Parts[i]; if (!T.Hide.Remove(p)) T.Hide.Add(p); Edited(); }));
        }
        public override void Release() => stage?.Drop();
    }

    // ================================================================== history

    /// <summary>FPS over one session, with another one behind it to compare. Hover to read a moment.</summary>
    public sealed class FpsChart : Row
    {
        readonly Func<Session> one, other; PointF at = new PointF(-1, -1);
        public FpsChart(Func<Session> one, Func<Session> other) { this.one = one; this.other = other; H = 268; }
        public override void Layout(RectangleF r) => Bounds = r;
        public override bool Interactive => true;
        public override System.Windows.Forms.Cursor Cursor => null;
        public override void MouseHover(PointF p) { at = p; Ui.Invalidate(); }

        static float Mins(Session s) => s.Line.Count * s.LineStep / 60f;
        static int ValueAt(Session s, float min) { int i = (int)(min * 60 / s.LineStep); return i >= 0 && i < s.Line.Count ? s.Line[i] : 0; }

        protected override void PaintSelf(Graphics g)
        {
            var a = one(); if (a == null) return; var b = other();
            var r = Bounds; float top = r.Y + (b != null ? 36 : 14) * S;
            if (a.Line.All(v => v == 0)) { Theme.Txt(g, FpsMeter.Allowed || !Native.IsWindows ? "No frames were counted in this session." : "Allow the FPS counter on the Stats overlay page to see FPS here.", Theme.F(13.5f), Theme.TextMuted, r, Theme.H.Center); return; }
            var plot = new RectangleF(r.X + 38 * S, top, r.Width - 44 * S, r.Bottom - 30 * S - top);
            float max = Math.Max(a.Line.Max(), b != null && b.Line.Count > 0 ? b.Line.Max() : 0), step = max > 320 ? 100 : max > 160 ? 60 : max > 80 ? 30 : 20; max = (float)Math.Ceiling(max * 1.06f / step) * step;
            float mins = Math.Max(.1f, Math.Max(Mins(a), b == null ? 0 : Mins(b)));
            float X(float m) => plot.X + m / mins * plot.Width; float Y(float v) => plot.Bottom - v / max * plot.Height;
            for (float v = 0; v <= max; v += step)
            {
                using (var p = new Pen(Theme.White(v == 0 ? 40 : 16), 1)) g.DrawLine(p, plot.X, Y(v), plot.Right, Y(v));
                Theme.Txt(g, ((int)v).ToString(), Theme.F(11), Theme.TextDim, new RectangleF(r.X, Y(v) - 9 * S, 30 * S, 18 * S), Theme.H.Right);
            }
            float every = mins <= 6 ? 1 : mins <= 30 ? 5 : mins <= 75 ? 15 : mins <= 200 ? 30 : 60;
            for (float m = 0; m <= mins; m += every) Theme.Txt(g, m == 0 ? "0" : every >= 60 ? m / 60 + " h" : m + " min", Theme.F(11), Theme.TextDim, new RectangleF(X(m) - 30 * S, plot.Bottom + 6 * S, 60 * S, 18 * S), Theme.H.Center);

            void Line(Session s, Color c, float w, bool fill)
            {
                var run = new List<PointF>();
                void Flush()
                {
                    if (run.Count > 1)
                    {
                        if (fill)
                        {
                            var poly = new List<PointF>(run) { new PointF(run.Last().X, plot.Bottom), new PointF(run[0].X, plot.Bottom) };
                            using (var br = Theme.Gradient(plot, Theme.WithAlpha(c, 46), Theme.WithAlpha(c, 0), 90f)) g.FillPolygon(br, poly.ToArray());
                        }
                        using (var p = new Pen(c, w) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawLines(p, run.ToArray());
                    }
                    run.Clear();
                }
                for (int i = 0; i < s.Line.Count; i++) if (s.Line[i] <= 0) Flush(); else run.Add(new PointF(X((i + .5f) * s.LineStep / 60f), Y(s.Line[i]))); // gaps: the game wasn't in front
                Flush();
            }
            if (b != null) Line(b, Theme.WithAlpha(Theme.TextMuted, 150), 1.6f * S, false);
            Line(a, Theme.Accent, 2 * S, true);
            if (b != null)
            {
                float lx = plot.X; void Key(string t, Color c) { using (var p = new Pen(c, 2.4f * S) { StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawLine(p, lx, r.Y + 18 * S, lx + 16 * S, r.Y + 18 * S); float tw = Theme.Measure(t, Theme.F(12)).Width + 6 * S; Theme.Txt(g, t, Theme.F(12), Theme.TextMuted, new RectangleF(lx + 23 * S, r.Y + 8 * S, tw, 20 * S)); lx += 23 * S + tw + 20 * S; }
                Key("This session", Theme.Accent); Key("Compared with " + HistoryPage.Day(b), Theme.WithAlpha(Theme.TextMuted, 200));
            }
            if (!IsHover || at.X < plot.X || at.X > plot.Right) return;
            float hm = (at.X - plot.X) / plot.Width * mins; int va = ValueAt(a, hm), vb = b == null ? 0 : ValueAt(b, hm);
            using (var p = new Pen(Theme.White(60), 1)) g.DrawLine(p, at.X, plot.Y, at.X, plot.Bottom);
            void Dot(int v, Color c) { if (v <= 0) return; float y = Y(v), d = 5 * S; using (var o = new SolidBrush(Theme.Solid)) g.FillEllipse(o, at.X - d - 2 * S, y - d - 2 * S, 2 * d + 4 * S, 2 * d + 4 * S); using (var i = new SolidBrush(c)) g.FillEllipse(i, at.X - d, y - d, 2 * d, 2 * d); }
            Dot(vb, Theme.TextMuted); Dot(va, Theme.Accent);
            string text = (int)hm + " min: " + (va > 0 ? va + " FPS" : "not in front") + (vb > 0 ? "  ·  then " + vb : ""); float bw = Theme.Measure(text, Theme.F(12.5f, semibold: true)).Width + 26 * S, bx = Math.Min(plot.Right - bw, Math.Max(plot.X, at.X - bw / 2));
            var tip = new RectangleF(bx, plot.Y + 4 * S, bw, 28 * S); Theme.FillRound(g, tip, 8 * S, Theme.Surface3); Theme.StrokeRound(g, tip, 8 * S, Theme.White(36), Math.Max(1, S)); Theme.Txt(g, text, Theme.F(12.5f, semibold: true), Theme.Text, tip, Theme.H.Center);
        }
    }

    /// <summary>One number with the change since the session it's compared with.</summary>
    public sealed class NumbersRow : Row
    {
        public sealed class N { public string Name, Value, Change; /// <summary>1 better, -1 worse, 0 no verdict.</summary>
            public int Good; }
        readonly Func<List<N>> get;
        public NumbersRow(Func<List<N>> get, bool compare) { this.get = get; H = compare ? 84 : 66; }
        public override void Layout(RectangleF r) => Bounds = r;
        protected override void PaintSelf(Graphics g)
        {
            var l = get(); if (l.Count == 0) return; float w = Bounds.Width / l.Count;
            for (int i = 0; i < l.Count; i++)
            {
                float x = Bounds.X + i * w; var n = l[i];
                Theme.Txt(g, n.Name, Theme.F(12), Theme.TextMuted, new RectangleF(x, Bounds.Y + 11 * S, w - 8 * S, 18 * S));
                Theme.Txt(g, n.Value, Theme.F(20, semibold: true), Theme.Text, new RectangleF(x, Bounds.Y + 28 * S, w - 6 * S, 28 * S));
                if (n.Change != null) Theme.Txt(g, n.Change, Theme.F(12, semibold: true), n.Good > 0 ? Theme.Green : n.Good < 0 ? Theme.Amber : Theme.TextMuted, new RectangleF(x, Bounds.Y + 56 * S, w - 4 * S, 18 * S));
            }
        }
    }

    public sealed class SessionRow : Row
    {
        public Session X; public Func<bool> On, Base; public Action Pick; public Action<PointF> More; readonly Button more;
        public SessionRow() { H = 58; more = Add(new Button { Icon = Icons.More, Style = BtnStyle.Ghost, IconSize = 18, Radius = 9, OnClick = () => More(new PointF(more.Bounds.X, more.Bounds.Bottom + 4 * S)) }); }
        public override bool Interactive => true;
        public override void Click() => Pick();
        public override void RightClick(PointF p) => More(p);
        public override void Layout(RectangleF r) { Bounds = r; float b = 32 * S; more.Bounds = new RectangleF(r.Right - b, r.Y + (r.Height - b) / 2, b, b); }
        protected override void PaintSelf(Graphics g)
        {
            float t = Anim.To(this, "on", On() ? 1 : 0, 14f); var r = Bounds; var hi = new RectangleF(r.X - 10 * S, r.Y + 4 * S, r.Width + 20 * S, r.Height - 8 * S);
            if (t > 0 || HoverT > 0) Theme.FillRound(g, hi, 10 * S, Theme.Mix(Theme.WithAlpha(Theme.White(255), 10), Theme.WithAlpha(Theme.Accent, 46), t));
            float right = more.Bounds.X - 8 * S, w = right - r.X;
            Theme.Txt(g, HistoryPage.Day(X) + (Base() ? "  ·  comparing" : ""), Theme.F(13.5f, semibold: true), Theme.Mix(Theme.Text, Theme.AccentLight, t), new RectangleF(r.X, r.Y + 10 * S, w - 90 * S, 20 * S));
            Theme.Txt(g, (X.Note.Length > 0 ? X.Note + "  ·  " : GameWatch.Pretty(X.Game) + "  ·  ") + History.Time(X.Seconds), Theme.F(12), Theme.TextMuted, new RectangleF(r.X, r.Y + 30 * S, w - 90 * S, 18 * S));
            if (X.HasFps) { Theme.Txt(g, Math.Round(X.Fps) + " FPS", Theme.F(13.5f, semibold: true), Theme.Text, new RectangleF(right - 90 * S, r.Y + 10 * S, 90 * S, 20 * S), Theme.H.Right); Theme.Txt(g, "1% low " + Math.Round(X.Low), Theme.F(12), Theme.TextMuted, new RectangleF(right - 90 * S, r.Y + 30 * S, 90 * S, 18 * S), Theme.H.Right); }
        }
    }

    public sealed class HistoryPage : FlowPage
    {
        static string game = ""; Session sel, cmp; int show = 8;
        public HistoryPage() { Title = "History"; Subtitle = "How your games ran, and whether a change really helped."; Split = 0.62f; Ctl.HistoryChanged += New; }
        void New() { if (Ui.Form.Current == PageId.History) { sel = null; Rebuild(); } }

        public static string Day(Session s) => Day(s.When);
        public static string Day(DateTime d)
        {
            int ago = (int)(DateTime.Now.Date - d.Date).TotalDays;
            return (ago == 0 ? "Today" : ago == 1 ? "Yesterday" : ago > 1 && ago < 7 ? d.ToString("dddd", CultureInfo.InvariantCulture) : d.ToString("MMM d", CultureInfo.InvariantCulture)) + ", " + d.ToShortTimeString();
        }

        /// <summary>"+12 (9%)" with whether that's good. Tiny differences are just noise and get no verdict.</summary>
        public static NumbersRow.N Num(string name, double v, double before, string unit, bool higher, bool compare, bool verdict = true)
        {
            var n = new NumbersRow.N { Name = name, Value = v > 0 ? Math.Round(v) + unit : "–" };
            if (!compare || v <= 0 || before <= 0) return n;
            double d = v - before, p = d / before * 100; n.Change = Math.Abs(p) < 3 ? "about the same" : (d > 0 ? "▲ +" : "▼ −") + Math.Abs(Math.Round(d)) + unit + " (" + Math.Abs(Math.Round(p)) + "%)";
            if (verdict && Math.Abs(p) >= 3) { n.Good = d > 0 == higher ? 1 : -1; if (!higher) n.Change += n.Good > 0 ? " better" : " worse"; }
            return n;
        }

        protected override void BuildCards()
        {
            var all = Ctl.History.All; var games = all.Select(s => s.Game).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (game.Length > 0 && !games.Contains(game, StringComparer.OrdinalIgnoreCase)) game = "";
            var list = all.Where(s => game.Length == 0 || string.Equals(s.Game, game, StringComparison.OrdinalIgnoreCase)).OrderByDescending(s => s.Start).ToList();
            if (sel == null || !list.Contains(sel)) sel = list.FirstOrDefault(); if (cmp == sel || !all.Contains(cmp)) cmp = null;
            if (list.Count == 0)
            {
                var none = Card(0, "Sessions", Ctl.Settings.Record ? "Nothing here yet" : "Switched off", Icons.Clock, Ctl.Settings.Record ? Theme.Accent : Theme.Amber);
                if (!Ctl.Settings.Record) none.AddRow(Off("Note my games", "Every game you close is noted with its FPS, playtime and what held it back. Only on this PC."));
                else none.AddRow(new ControlRow("Play something", () => "Any game on your Games page that runs for 2 minutes or more shows up here when you close it.", new Button { Text = "Games", Style = BtnStyle.Secondary, OnClick = () => Ui.Form.ShowPage(PageId.Games) }, 96, 36));
                Prove.Fill(Ctl, Card(1, "Prove it", "Does a setting really help?", Icons.Pulse, Theme.Green), Rebuild, Picker); Options(Card(1, "Options", "Recording", Icons.Gear, Theme.Blue)); return;
            }

            var main = Card(0, GameWatch.Pretty(sel.Game) + ", " + History.Time(sel.Seconds), Day(sel), Icons.Pulse, Theme.Accent);
            main.AddRow(new FpsChart(() => sel, () => cmp));
            main.AddRow(new NumbersRow(() => { var c = cmp != null; var o = cmp ?? sel; return new List<NumbersRow.N> { Num("Average FPS", sel.Fps, o.Fps, "", true, c), Num("1% low", sel.Low, o.Low, "", true, c), Num("Longest hitch", sel.Worst, o.Worst, " ms", false, c) }; }, cmp != null));
            main.AddRow(new NumbersRow(() => { var c = cmp != null; var o = cmp ?? sel; return new List<NumbersRow.N> { Num("Processor", sel.Cpu * 100, o.Cpu * 100, "%", false, c, false), Num("Graphics card", sel.Gpu * 100, o.Gpu * 100, "%", true, c, false), Num("Hottest", sel.Temp, o.Temp, "°C", false, c) }; }, cmp != null));
            main.FooterNote = () => cmp == null ? "1% low is the average of your slowest frames: the higher, the smoother it feels. Pick another session's ⋯ menu to compare." : "";

            var found = LagFinder.Explain(sel);
            if (found.Count > 0)
            {
                var lag = Card(0, "Lag finder", found[0].Good ? "How it went" : "Why it lagged", Icons.Search, found[0].Good ? Theme.Green : Theme.Amber);
                foreach (var x in found) { var v = x; lag.AddRow(new ControlRow(v.Title, () => v.Why + (v.Fix.Length > 0 ? " " + v.Fix : ""), v.Page != null ? new Button { Text = v.Button, Style = BtnStyle.Secondary, OnClick = () => Ui.Form.ShowPage(v.Page.Value) } : (Widget)new Label(), v.Page != null ? 116 : 1, v.Page != null ? 36 : 1)); }
                if (sel.Lag.Counted && sel.Lag.Drops > 0) lag.FooterNote = () => "A drop is a second with less than two thirds of your usual FPS.";
            }
            var up = Change.Find(all, sel.Game);
            if (up.Count > 0)
            {
                var ch = Card(0, "What changed", up[0].Worse ? "An update cost you FPS" : "Updates and your FPS", Icons.Reset, up.Any(x => x.Worse) ? Theme.Red : Theme.Green);
                foreach (var x in up.Take(4)) { var c = x; bool drv = c.Worse && c.Has(ChangeKind.Driver), win = c.Worse && !drv && c.Has(ChangeKind.Windows); ch.AddRow(new FindingRow(new Finding { Title = c.Title, Text = c.Words, Level = c.Worse ? 2 : c.Sure ? 0 : 1, Button = drv ? "Go back" : win ? "See it" : "" }, drv ? (Action)(() => OldDriver(c)) : win ? (Action)(() => BoostPage.OpenSettings("ms-settings:windowsupdate-history")) : null)); }
                ch.FooterNote = () => "Compares up to six sessions before and after each update. Under " + Change.Noise + "% is normal from one evening to the next. A new map or server can matter too.";
            }
            if (clips.Count > 0 && clipsOf == sel) { var c = Card(0, "Clips", clips.Count == 1 ? "One from this session" : clips.Count + " from this session", Icons.Film, Theme.Blue); c.AddRow(new ClipStrip(clips)); } else if (clipsOf != sel) FindClips(sel);

            if (cmp != null)
            {
                var diff = Card(0, "Compared with " + Day(cmp), "What was different", Icons.Sliders, Theme.Blue); var d = Session.Differences(cmp, sel, AppController.BoostName);
                diff.AddRow(new ControlRow(d.Count == 0 ? "No settings changed" : d[0], d.Count == 0 ? (Func<string>)(() => "So a difference comes from the server, the area you were in, or something else on the PC.") : null, new Button { Text = "Stop comparing", Style = BtnStyle.Ghost, OnClick = () => { cmp = null; Rebuild(); } }, 130, 34));
                foreach (var x in d.Skip(1)) diff.AddRow(new ControlRow(x, null, new Label(), 1, 1));
                if (d.Count > 1) diff.FooterNote = () => "More than one thing changed, so you can't tell which one did it. Change one at a time to be sure.";
            }

            var week = list.Where(s => (DateTime.Now - s.When).TotalDays < 7).ToList();
            var right = Card(1, "Sessions", History.Time(Math.Max(60, week.Sum(s => s.Seconds))) + " this week", Icons.Clock, Theme.Green);
            if (!Ctl.Settings.Record) right.AddRow(Off("Switched off", "New games you play aren't noted right now."));
            if (games.Count > 1) right.AddRow(new ChoiceRow(null, Math.Min(4, games.Count + 1), 32, Math.Min(8, games.Count + 1), i => i == 0 ? "All" : GameWatch.Pretty(games[i - 1]), i => i == 0 ? game == "" : game == games[i - 1], i => { game = i == 0 ? "" : games[i - 1]; sel = null; Rebuild(); }));
            foreach (var s in list.Take(show))
            {
                var x = s;
                right.AddRow(new SessionRow { X = x, On = () => sel == x, Base = () => cmp == x, Pick = () => { if (sel == x) return; Ui.Form.Blend(); sel = x; Rebuild(); }, More = at => Menu(x, at) });
            }
            if (list.Count > show) right.AddRow(new ControlRow((list.Count - show) + " older", null, new Button { Text = "Show more", Style = BtnStyle.Ghost, OnClick = () => { show += 12; Rebuild(); } }, 110, 34));
            var tp = Ctl.Settings.Prove; Prove.Fill(Ctl, Card(1, "Prove it", tp.Now != null ? "Test running" : tp.Past.Count > 0 ? "What really helps" : "Does a setting really help?", Icons.Pulse, Theme.Green), Rebuild, Picker);
            Options(Card(1, "Options", "Recording", Icons.Gear, Theme.Blue));
        }

        List<ClipFile> clips = new List<ClipFile>(); Session clipsOf; int job;
        /// <summary>The videos saved while it ran.</summary>
        void FindClips(Session s)
        {
            clipsOf = s; int my = ++job; Drop(); if (!Native.IsWindows) return; string dir = Ctl.Settings.Clips.Place; var from = s.When; var to = from.AddSeconds(s.Seconds + 150);
            BoostPage.Work(() => { var l = new List<ClipFile>(); try { l = ClipFile.In(dir, 12, out _, f => f >= from && f <= to); } catch { } return () => { if (my != job) { foreach (var f in l) f.Picture?.Dispose(); return; } clips = l; if (l.Count > 0) Rebuild(); }; });
        }
        void Drop() { foreach (var f in clips) f.Picture?.Dispose(); clips = new List<ClipFile>(); }
        public void DemoClips(List<ClipFile> l) { clips = l; clipsOf = sel; Rebuild(); }
        /// <summary>Opens the page on the newest session.</summary>
        public void Newest() { sel = cmp = null; game = ""; Rebuild(); }

        void SetRecord(bool on) { Ctl.SetRecord(on); Ui.Form.Blend(); Rebuild(); }
        ControlRow Off(string title, string text) => new ControlRow(title, () => text, new Button { Text = "Turn on", Style = BtnStyle.Primary, OnClick = () => SetRecord(true) }, 100, 36);

        void Options(Section s)
        {
            s.AddRow(new ControlRow("Your week", () => "Hours, best FPS, aim and clips on one card to share.", new Button { Text = "Show it", Style = BtnStyle.Primary, OnClick = () => Ui.Form.OpenDialog(new RecapDialog()) }, 96, 36));
            s.AddRow(SwitchRow("Tell me how it went", () => "A short message when a game closes: time, FPS and what held it back.", () => Ctl.Settings.Focus.Recap, v => { Ctl.Settings.Focus.Recap = v; Ctl.SaveSoon(); }));
            s.AddRow(SwitchRow("Note my sessions", () => "Only on this PC, never sent anywhere.", () => Ctl.Settings.Record, SetRecord));
            if (Native.IsWindows && !FpsMeter.Allowed) s.AddRow(new ControlRow("FPS isn't counted yet", () => "Windows needs your permission once.", new Button { Text = "Allow", Style = BtnStyle.Primary, OnClick = () => Ui.Form.ShowPage(PageId.Stats) }, 90, 36));
            if (Ctl.History.All.Count > 0) s.AddRow(new ControlRow("Delete everything", () => Ctl.History.All.Count == 1 ? "1 session." : Ctl.History.All.Count + " sessions.", new Button { Text = "Delete", Style = BtnStyle.Ghost, OnClick = () => Ui.Form.Confirm("Delete all sessions?", "This can't be undone.", "Delete", () => { Ctl.History.Clear(); sel = cmp = null; Rebuild(); }, true) }, 90, 36));
        }

        void Menu(Session x, PointF at)
        {
            var m = Ui.Form.NewMenu();
            if (x != sel) m.Items.Add(cmp == x ? "Stop comparing" : "Compare the open one with this", null, (a, b) => { Ui.Form.Blend(); cmp = cmp == x ? null : x; Rebuild(); });
            m.Items.Add("Add a note…", null, (a, b) => Ui.Form.Prompt("Note", "What was special about it? For example: 1440 × 1080, new driver.", x.Note, "Save", n => { x.Note = Words.Line(n); Ctl.History.Save(); Rebuild(); }));
            m.Items.Add(new System.Windows.Forms.ToolStripSeparator());
            m.Items.Add("Delete", null, (a, b) => { Ctl.History.Remove(x); if (sel == x) sel = null; if (cmp == x) cmp = null; Rebuild(); }).ForeColor = Theme.Red;
            Ui.Form.ShowMenu(m, at);
        }

        static void OldDriver(Change c) => Ui.Form.Confirm("Going back to the older driver", "Open Device Manager, then Display adapters. Right-click your card, Properties, Driver, Roll Back Driver. If that's gray, install " + (c.What.First(w => w.kind == ChangeKind.Driver).from) + " from the maker's site.", "Open it", () => { try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("devmgmt.msc") { UseShellExecute = true }); } catch { Ui.Form.ShowToast("Couldn't open it"); } }, false);
        public void Demo(Session a, Session b) { sel = a; cmp = b; Rebuild(); }
        public override void Release() { job++; Drop(); Ctl.HistoryChanged -= New; Ctl.History.Unload(); }
    }
}
