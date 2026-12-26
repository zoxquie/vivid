using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace Vivid
{
    /// <summary>Plays one crosshair in the window. Keeps the frames of the last one it was asked for.</summary>
    public sealed class SightPlayer
    {
        string key = "";
        Bitmap[] frames = { };
        double period = 1000;
        volatile int job;
        readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();

        public bool Moving => frames.Length > 1;

        public void Draw(Graphics g, Sight c, double zoom, PointF middle)
        {
            string k = c.Pack() + "|" + zoom;
            if (k != key)
            {
                key = k;
                int id = ++job;
                // something to look at straight away; the loop follows when it's ready
                Swap(new[] { SightDraw.Render(c, zoom) });
                if (c.Anim != SightAnim.None && Native.IsWindows && Anim.Enabled)
                {
                    var copy = c.Clone();
                    ThreadPool.QueueUserWorkItem(_ =>
                    {
                        SightFrames f = null;
                        try { f = SightDraw.Prepare(copy, zoom, () => job != id); } catch (Exception ex) { Program.Log(ex, quiet: true); }
                        var form = Ui.Form;
                        if (f == null || form == null || !form.IsHandleCreated || form.IsDisposed) return;
                        try { form.BeginInvoke(new Action(() => { if (job != id) { f.Dispose(); return; } period = f.Period; clock.Restart(); Swap(f.Frames); Ui.Invalidate(); })); } catch { }
                    });
                }
            }
            var b = frames[frames.Length == 1 ? 0 : (int)(clock.Elapsed.TotalMilliseconds % period / period * frames.Length) % frames.Length];
            RenderCache.Blit(g, b, (int)Math.Floor(middle.X - b.Width / 2f), (int)Math.Floor(middle.Y - b.Height / 2f));
        }

        void Swap(Bitmap[] next) { foreach (var b in frames) b.Dispose(); frames = next; }
        public void Clear() { job++; key = ""; Swap(new Bitmap[0]); }
    }

    /// <summary>A crosshair over a picture from the game. Click for another picture.</summary>
    public sealed class SightView : Widget
    {
        static AppController Ctl => Ui.Form.Ctl;
        public Func<Sight> Get;
        /// <summary>The designer's stage: as big as fits, with a pixel grid and the real size in the corner.</summary>
        public bool Stage;
        public readonly SightPlayer Player = new SightPlayer(), Small = new SightPlayer();
        static int backdrop;

        public override bool Interactive => true;
        public override string Tooltip => "Click to change the background";
        public override void Click() { backdrop = (backdrop + 1) % 5; Ui.Invalidate(); }
        public bool Moving => Player.Moving || (Stage && Small.Moving);

        protected override void PaintSelf(Graphics g)
        {
            var r = new RectangleF((float)Math.Round(Bounds.X), (float)Math.Round(Bounds.Y), (float)Math.Round(Bounds.Width), (float)Math.Round(Bounds.Height));
            if (r.Width < 20 || r.Height < 20) return;
            float rad = 14 * S;
            if (backdrop < 4)
            {
                var p = Presets.All[backdrop % Presets.All.Count];
                var pic = CardArt.For(p) ?? Scene.Biome(p.Art);
                var v = Ctl.Settings.FiltersOn ? Ctl.ValuesOf(Ctl.OnScreen) : new FilterValues();
                RenderCache.Blit(g, Scene.FilteredAt(pic, v, (int)r.Width, (int)r.Height, rad, 0.5f), (int)r.X, (int)r.Y);
            }
            else Theme.FillRound(g, r, rad, Theme.Mix(Theme.Bg, Theme.Surface2, 0.35f));
            Theme.StrokeRound(g, r, rad, Theme.White((int)(26 + 30 * HoverT)), Math.Max(1, S));

            var c = Get();
            if (c == null) return;
            var st = g.Save();
            using (var clip = Theme.Round(r, rad)) g.SetClip(clip, CombineMode.Intersect);
            var mid = new PointF(r.X + r.Width / 2, r.Y + r.Height / 2);
            double zoom = Stage ? SightDraw.FitZoom(c, Math.Min(r.Width, r.Height) - 36 * S, 14) : Math.Max(1, Math.Round(Ctl.Settings.Crosshair.Size * S * 2) / 2);
            if (Stage && zoom >= 4) Grid(g, c, zoom, mid);
            Player.Draw(g, c, zoom, mid);
            g.Restore(st);
            if (!Stage) return;

            int W = SightDraw.Width(c, out _);
            float box = Math.Max(64 * S, (float)Math.Min(W + 16 * S, 150 * S));
            if (r.Width < box * 3 || r.Height < box * 2) return;
            var tile = new RectangleF(r.Right - 12 * S - box, r.Bottom - 12 * S - box - 18 * S, box, box + 18 * S);
            Theme.FillRound(g, tile, 10 * S, Theme.WithAlpha(Theme.Bg, 200));
            Theme.StrokeRound(g, tile, 10 * S, Theme.White(28), Math.Max(1, S));
            Small.Draw(g, c, 1, new PointF(tile.X + box / 2, tile.Y + box / 2));
            Theme.Txt(g, "Real size", Theme.F(10.5f), Theme.TextMuted, new RectangleF(tile.X, tile.Bottom - 20 * S, box, 16 * S), Theme.H.Center);
            string z = zoom.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + "×";
            var f = Theme.F(12, semibold: true);
            var pill = new RectangleF(r.X + 12 * S, r.Y + 12 * S, Theme.Measure(z, f).Width + 18 * S, 24 * S);
            Theme.FillRound(g, pill, 12 * S, Theme.WithAlpha(Theme.Bg, 190));
            Theme.Txt(g, z, f, Theme.TextMuted, pill, Theme.H.Center);
        }

        static void Grid(Graphics g, Sight c, double zoom, PointF mid)
        {
            int n = SightDraw.Width(c, out _);
            float px = (float)Math.Round(n * zoom), x = (float)Math.Floor(mid.X - px / 2), y = (float)Math.Floor(mid.Y - px / 2);
            var sm = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.None;
            using (var faint = new Pen(Theme.White(20), 1))
                for (int i = 0; i <= n; i++)
                {
                    float o = (float)Math.Round(i * zoom);
                    g.DrawLine(faint, x + o, y, x + o, y + px);
                    g.DrawLine(faint, x, y + o, x + px, y + o);
                }
            g.SmoothingMode = sm;
        }
    }

    /// <summary>One crosshair in the grid.</summary>
    public sealed class SightItem
    {
        public string Id, Name;
        public bool Animated;
        public SightPreset Preset;
        public SavedSight Saved;
        Sight sight;
        public Sight Sight => Preset != null ? Preset.Sight : sight ?? (sight = Saved.Sight);
        public string Key => Preset != null ? Preset.Id : Saved.Id + Saved.Data;
    }

    /// <summary>The crosshair cards. There are thousands, so only the rows on screen are ever drawn.</summary>
    public sealed class SightGrid : Widget
    {
        public List<SightItem> Items = new List<SightItem>();
        public ScrollPanel Host;
        public Func<SightItem, bool> Selected, Hearted;
        public Action<SightItem> OnPick, OnCorner;
        public Action<SightItem, PointF> OnMenu;
        /// <summary>What the button in the corner is: a heart, or ⋯ for your own.</summary>
        public bool Heart;
        readonly SightPlayer player = new SightPlayer();
        int hover = -1; bool onCorner;

        const float Gap = 10, Foot = 28;
        public int Columns = 1;
        float Cell => (Bounds.Width - (Columns - 1) * Gap * S) / Columns;
        float RowH => Cell + Foot * S + Gap * S;

        public float Measure(float width)
        {
            Columns = Math.Max(2, (int)((width + Gap * S) / (118 * S)));
            float cell = (width - (Columns - 1) * Gap * S) / Columns;
            int rows = (Items.Count + Columns - 1) / Columns;
            return rows * (cell + (Foot + Gap) * S);
        }

        public override bool Interactive => true;
        public override Cursor Cursor => hover >= 0 ? Cursors.Hand : null;
        public override string Tooltip => hover < 0 || !onCorner ? null : Heart ? (Hearted(Items[hover]) ? "Remove from My crosshairs" : "Save to My crosshairs") : "More";
        public bool Moving => hover >= 0 && Ui.Hover == this && player.Moving;
        public RectangleF HoverRect => hover < 0 ? RectangleF.Empty : Rect(hover);

        RectangleF Rect(int i)
        {
            float w = Cell;
            return new RectangleF(Bounds.X + i % Columns * (w + Gap * S), Bounds.Y + i / Columns * RowH, w, w + Foot * S);
        }
        RectangleF Corner(RectangleF r) => new RectangleF(r.Right - 34 * S, r.Y + 4 * S, 30 * S, 30 * S);

        int At(PointF p)
        {
            int c = (int)((p.X - Bounds.X) / (Cell + Gap * S)), row = (int)((p.Y - Bounds.Y) / RowH), i = row * Columns + c;
            return c >= 0 && c < Columns && row >= 0 && i < Items.Count && Rect(i).Contains(p) ? i : -1;
        }

        public override Widget HitTest(PointF p) => Visible && Host.Bounds.Contains(p) && Bounds.Contains(p) ? this : null;

        public override void MouseHover(PointF p)
        {
            int i = At(p); bool c = i >= 0 && Corner(Rect(i)).Contains(p);
            if (i == hover && c == onCorner) return;
            hover = i; onCorner = c;
            Ui.Form.Cursor = Cursor ?? Cursors.Default;
            Ui.Invalidate();
        }

        public override void MouseUp(PointF p, bool inside, MouseButtons b)
        {
            int i = At(p);
            if (!inside || i < 0 || b != MouseButtons.Left) return;
            var it = Items[i];
            if (!Corner(Rect(i)).Contains(p)) OnPick(it);
            else if (Heart) OnCorner(it);
            else OnMenu(it, new PointF(Corner(Rect(i)).X, Corner(Rect(i)).Bottom));
        }
        public override void RightClick(PointF p) { int i = At(p); if (i >= 0) OnMenu(Items[i], p); }

        protected override void PaintSelf(Graphics g)
        {
            if (Items.Count == 0) return;
            if (hover >= Items.Count) hover = -1;
            var view = Host.Bounds;
            int first = Math.Max(0, (int)((view.Y - Bounds.Y) / RowH)), last = (int)((view.Bottom - Bounds.Y) / RowH);
            for (int i = first * Columns; i < Math.Min(Items.Count, (last + 1) * Columns); i++) PaintCell(g, i);
        }

        void PaintCell(Graphics g, int i)
        {
            var it = Items[i];
            var r = Rect(i);
            if (!g.VisibleClipBounds.IntersectsWith(r)) return;
            bool sel = Selected(it), hov = hover == i && Ui.Hover == this, saved = Hearted(it);
            string k = RenderCache.Key("sight", it.Key, it.Name, r.Width, sel, hov, saved && Heart);
            RenderCache.Draw(g, k, RectangleF.Inflate(r, 8 * S, 8 * S), gg =>
            {
                float rad = 12 * S;
                if (sel) Theme.Glow(gg, r, rad, Theme.Accent, 7 * S, 60);
                Theme.FillRound(gg, r, rad, hov ? Theme.Surface3 : Theme.Mix(Theme.Surface2, Theme.Bg, 0.35f));
                Theme.StrokeRound(gg, r, rad, sel ? Theme.Accent : Theme.White(hov ? 46 : 20), (sel ? 1.8f : 1f) * Math.Max(1, S));
                Theme.Txt(gg, it.Name, Theme.F(12, semibold: sel), sel ? Theme.AccentLight : hov ? Theme.Text : Theme.TextMuted, new RectangleF(r.X + 8 * S, r.Bottom - 29 * S, r.Width - 16 * S, 22 * S), Theme.H.Center);
                if (it.Animated) Icons.Play(gg, new RectangleF(r.X + 8 * S, r.Y + 8 * S, 14 * S, 14 * S), Theme.WithAlpha(Theme.Accent, 190));
                if (!(hov && it.Animated)) Draw(gg, it, r);
                if (!hov && saved && Heart) Icons.HeartFull(gg, RectangleF.Inflate(Corner(r), -7 * S, -7 * S), Theme.WithAlpha(Theme.Accent, 210));
            });
            if (!hov) return;
            if (it.Animated) player.Draw(g, it.Sight, Zoom(it, r), Middle(r));
            var c = Corner(r);
            if (onCorner) Theme.FillRound(g, c, 9 * S, Theme.White(26));
            var ic = RectangleF.Inflate(c, -7 * S, -7 * S);
            if (!Heart) Icons.More(g, ic, onCorner ? Theme.Text : Theme.TextMuted);
            else if (saved) Icons.HeartFull(g, ic, Theme.Accent);
            else Icons.Heart(g, ic, onCorner ? Theme.Text : Theme.TextMuted);
        }

        PointF Middle(RectangleF r) => new PointF(r.X + r.Width / 2, r.Y + (r.Height - 20 * S) / 2);
        static double Zoom(SightItem it, RectangleF r) => SightDraw.FitZoom(it.Sight, r.Width - 26 * S, Math.Max(3, 3 * S));
        void Draw(Graphics g, SightItem it, RectangleF r)
        {
            var m = Middle(r);
            using (var b = SightDraw.Render(it.Sight, Zoom(it, r))) RenderCache.Blit(g, b, (int)Math.Floor(m.X - b.Width / 2f), (int)Math.Floor(m.Y - b.Height / 2f));
        }
    }

    /// <summary>A name with a count, for the list on the left.</summary>
    public sealed class ListButton : Widget
    {
        public string Text;
        public Func<string> Count;
        public Func<bool> SelectedWhen;
        public Action OnClick;
        public override bool Interactive => true;
        public override void Click() => OnClick();

        protected override void PaintSelf(Graphics g)
        {
            float t = Anim.To(this, "sel", SelectedWhen() ? 1 : 0, 14f), h = HoverT;
            Theme.FillRound(g, Bounds, 9 * S, Theme.Mix(Theme.WithAlpha(Theme.White(255), (int)(14 * h)), Theme.WithAlpha(Theme.Accent, 38), t));
            if (t > 0) Theme.FillRound(g, new RectangleF(Bounds.X, Bounds.Y + 8 * S, 3 * S, Bounds.Height - 16 * S), 1.5f * S, Theme.WithAlpha(Theme.Accent, (int)(255 * t)));
            string n = Count?.Invoke() ?? "";
            float nw = n == "" ? 0 : Theme.Measure(n, Theme.F(11.5f)).Width + 4 * S;
            Theme.Txt(g, Text, Theme.F(13, semibold: SelectedWhen()), Theme.Mix(Theme.Mix(Theme.TextMuted, Theme.Text, h), Theme.AccentLight, t), new RectangleF(Bounds.X + 12 * S, Bounds.Y, Bounds.Width - 22 * S - nw, Bounds.Height));
            if (n != "") Theme.Txt(g, n, Theme.F(11.5f), Theme.TextDim, new RectangleF(Bounds.Right - 10 * S - nw, Bounds.Y, nw, Bounds.Height), Theme.H.Right);
        }
    }

    /// <summary>A part of the design: click to edit it, switch it on or off.</summary>
    public sealed class LayerButton : Widget
    {
        readonly Toggle toggle;
        public string Text;
        public Func<bool> SelectedWhen;
        public Action OnClick;
        public override bool Interactive => true;
        public override void Click() => OnClick();

        public LayerButton(Func<bool> get, Action<bool> set) { if (get != null) toggle = Add(new Toggle { Get = get, Set = set }); }
        public void Layout(RectangleF r) { Bounds = r; if (toggle != null) toggle.Bounds = new RectangleF(r.Right - 44 * S, r.Y + (r.Height - 20 * S) / 2, 35 * S, 20 * S); }

        protected override void PaintSelf(Graphics g)
        {
            float t = Anim.To(this, "sel", SelectedWhen() ? 1 : 0, 14f), h = HoverT;
            bool off = toggle != null && !toggle.Get();
            Theme.FillRound(g, Bounds, 10 * S, Theme.Mix(Theme.WithAlpha(Theme.White(255), (int)(14 * h)), Theme.WithAlpha(Theme.Accent, 38), t));
            if (t > 0) Theme.StrokeRound(g, Bounds, 10 * S, Theme.WithAlpha(Theme.Accent, (int)(150 * t)), Math.Max(1, S));
            Theme.Txt(g, Text, Theme.F(13.5f, semibold: SelectedWhen()), Theme.Mix(off ? Theme.TextDim : Theme.TextMuted, Theme.Text, Math.Max(h, t)), new RectangleF(Bounds.X + 13 * S, Bounds.Y, Bounds.Width - 60 * S, Bounds.Height));
        }
    }

    /// <summary>A few choices as buttons under a label. One or several can be on.</summary>
    public sealed class ChoiceRow : Row
    {
        sealed class Chip : Widget
        {
            public string Text; public Func<bool> On; public Action Pick; public Action<Graphics, RectangleF, Color> Art;
            public override bool Interactive => true;
            public override void Click() => Pick();
            protected override void PaintSelf(Graphics g)
            {
                bool on = On(); float h = HoverT;
                Theme.FillRound(g, Bounds, 9 * S, on ? Theme.WithAlpha(Theme.Accent, 44) : Theme.White((int)(8 + 12 * h)));
                Theme.StrokeRound(g, Bounds, 9 * S, on ? Theme.WithAlpha(Theme.Accent, 210) : Theme.White((int)(20 + 24 * h)), Math.Max(1, S));
                var col = on ? Theme.AccentLight : Theme.Mix(Theme.TextMuted, Theme.Text, h);
                var tr = Bounds;
                if (Art != null) { Art(g, new RectangleF(Bounds.X, Bounds.Y + 3 * S, Bounds.Width, Bounds.Height - 21 * S), col); tr = new RectangleF(Bounds.X, Bounds.Bottom - 20 * S, Bounds.Width, 16 * S); }
                Theme.Txt(g, Text, Theme.F(Art != null ? 11 : 12.5f, semibold: on), col, tr, Theme.H.Center);
            }
        }
        readonly string label; readonly int columns; readonly float chipH;

        public ChoiceRow(string label, int columns, float chipHeight, int count, Func<int, string> text, Func<int, bool> on, Action<int> pick, Action<int, Graphics, RectangleF, Color> art = null)
        { Name = label ?? "";
            this.label = label; this.columns = columns; chipH = chipHeight;
            for (int i = 0; i < count; i++)
            {
                int k = i;
                Add(new Chip { Text = text(k), On = () => on(k), Pick = () => pick(k), Art = art == null ? null : (Action<Graphics, RectangleF, Color>)((g, r, c) => art(k, g, r, c)) });
            }
            int rows = (count + columns - 1) / columns;
            H = (label == null ? 4 : 28) + rows * (chipHeight + 6) + 6;
        }

        public override void Layout(RectangleF r)
        {
            Bounds = r;
            float top = r.Y + (label == null ? 4 : 28) * S, gap = 6 * S, w = (r.Width - (columns - 1) * gap) / columns;
            for (int i = 0; i < Children.Count; i++) Children[i].Bounds = new RectangleF(r.X + i % columns * (w + gap), top + i / columns * (chipH * S + gap), w, chipH * S);
        }

        protected override void PaintSelf(Graphics g) { if (label != null) Theme.Txt(g, label, Theme.F(13.5f, semibold: true), Theme.Text, new RectangleF(Bounds.X, Bounds.Y + 3 * S, Bounds.Width, 22 * S)); }
    }

    /// <summary>Colors to pick from, any other color, and "same as main" for the parts that can follow it.</summary>
    public sealed class ColorRow : Row
    {
        static readonly int[] Colors = { 0x3dff7a, 0x00e5ff, 0xffe600, 0xb6ff1a, 0xff9a1f, 0xff3347, 0xff3df2, 0xff7ad9, 0xa87bff, 0x3aa0ff, 0xffffff, 0x000000 };
        readonly List<Swatch> dots = new List<Swatch>();
        readonly Button same;
        readonly string label;

        public ColorRow(string label, SF field, Func<Sight> get, Action<double> set)
        {
            this.label = label;
            foreach (int c in Colors)
            {
                int k = c;
                dots.Add(Add(new Swatch { Color = Color.FromArgb(255, (c >> 16) & 255, (c >> 8) & 255, c & 255), SelectedWhen = () => (int)get()[field] == k, OnClick = () => set(k) }));
            }
            var any = Add(new Swatch { IsCustom = true, SelectedWhen = () => (int)get()[field] >= 0 && !Colors.Contains((int)get()[field]) });
            any.OnClick = () =>
            {
                using (var d = new ColorDialog { FullOpen = true, Color = get().ColorOf(field) })
                    if (d.ShowDialog(Ui.Form) == DialogResult.OK) set((d.Color.R << 16) | (d.Color.G << 8) | d.Color.B);
            };
            custom = any; current = () => get().ColorOf(field);
            dots.Add(any);
            if (Sight.Fields[(int)field].Kind == 'C')
            {
                same = Add(new Button { Text = "Same as main", Style = BtnStyle.Link, Icon = Icons.Check, IconSize = 13, OnClick = () => set(get()[field] < 0 ? get()[SF.Color] : -1) });
                same.IconColorFn = () => get()[field] < 0 ? Theme.Accent : Theme.WithAlpha(Theme.TextDim, 90);
            }
            H = 100;
        }
        readonly Swatch custom; readonly Func<Color> current;

        public override void Layout(RectangleF r)
        {
            Bounds = r;
            float d = Math.Min(33 * S, r.Width / 7);
            for (int i = 0; i < dots.Count; i++) dots[i].Bounds = new RectangleF(r.X - 3 * S + i % 7 * d, r.Y + 28 * S + i / 7 * d, d, d);
            if (same != null) same.Bounds = new RectangleF(r.Right - 124 * S, r.Y + 1 * S, 128 * S, 26 * S);
        }
        protected override void PaintSelf(Graphics g)
        {
            custom.Color = current();
            Theme.Txt(g, label, Theme.F(13.5f, semibold: true), Theme.Text, new RectangleF(Bounds.X, Bounds.Y + 3 * S, Bounds.Width / 2, 22 * S));
        }
    }

    /// <summary>Type to filter.</summary>
    public sealed class SearchBox : Widget
    {
        public string Text = "", Placeholder = "Search";
        public Action Changed;
        readonly Button clear;
        public SearchBox() { clear = Add(new Button { Icon = Icons.WinClose, Style = BtnStyle.Ghost, Radius = 8, IconSize = 14, OnClick = () => { Text = ""; Changed(); } }); }
        RectangleF Field => new RectangleF(Bounds.X + 28 * S, Bounds.Y, Bounds.Width - 58 * S, Bounds.Height);
        public override bool Interactive => true;
        public override Cursor Cursor => Cursors.IBeam;
        public override void Click() => Ui.Form.BeginTextEdit(Field, Text, t => { }, changed: t => { if (t == Text) return; Text = t; Changed(); });
        protected override void PaintSelf(Graphics g)
        {
            bool editing = Ui.Form.IsEditing(Field);
            clear.Visible = Text.Length > 0;
            clear.Bounds = new RectangleF(Bounds.Right - 30 * S, Bounds.Y + (Bounds.Height - 26 * S) / 2, 26 * S, 26 * S);
            Theme.FillRound(g, Bounds, 11 * S, Theme.Surface2);
            if (editing) using (var b = Theme.AccentBrush(Bounds, 230)) Theme.StrokeRound(g, Bounds, 11 * S, b, Math.Max(1, 1.2f * S));
            else Theme.StrokeRound(g, Bounds, 11 * S, Theme.White((int)(24 + 26 * HoverT)), Math.Max(1, S));
            Icons.Search(g, new RectangleF(Bounds.X + 12 * S, Bounds.Y + (Bounds.Height - 16 * S) / 2, 16 * S, 16 * S), Theme.TextMuted);
            if (!editing) Theme.Txt(g, Text.Length > 0 ? Text : Placeholder, Theme.F(13.5f), Text.Length > 0 ? Theme.Text : Theme.TextDim, new RectangleF(Bounds.X + 38 * S, Bounds.Y, Bounds.Width - 70 * S, Bounds.Height));
        }
    }
}
