using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace Vivid
{
    /// <summary>The pages, down the left side. Names show when there's room and you want them.</summary>
    public sealed class SideBar : Widget
    {
        public sealed class Item { public PageId Id; public string Name; public Icons.Drawer Icon; }

        public static readonly Item[] All =
        {
            new Item { Id = PageId.Home, Name = "Home", Icon = Icons.Home },
            new Item { Id = PageId.Filters, Name = "Filters", Icon = Icons.Sliders },
            new Item { Id = PageId.Crosshair, Name = "Crosshair", Icon = Icons.Crosshair },
            new Item { Id = PageId.Games, Name = "Games", Icon = Icons.Pad },
            new Item { Id = PageId.Focus, Name = "Focus", Icon = Icons.Shield },
            new Item { Id = PageId.Auto, Name = "Day & night", Icon = Icons.Moon },
            new Item { Id = PageId.Boost, Name = "Boost", Icon = Icons.Gauge },
            new Item { Id = PageId.Clean, Name = "Clean up", Icon = Icons.Trash },
            new Item { Id = PageId.Net, Name = "Connection", Icon = Icons.Link },
            new Item { Id = PageId.Screen, Name = "Resolution", Icon = Icons.Stretch },
            new Item { Id = PageId.Clips, Name = "Clips", Icon = Icons.Film },
            new Item { Id = PageId.Stats, Name = "Stats overlay", Icon = Icons.Pulse },
            new Item { Id = PageId.Quick, Name = "Quick menu", Icon = Icons.List },
            new Item { Id = PageId.Keys, Name = "Keybinds", Icon = Icons.Keyboard },
            new Item { Id = PageId.Sound, Name = "Sound", Icon = Icons.Speaker },
            new Item { Id = PageId.Rust, Name = "Rust", Icon = Icons.Server },
            new Item { Id = PageId.Extras, Name = "Notes & timers", Icon = Icons.Pencil },
            new Item { Id = PageId.History, Name = "History", Icon = Icons.Clock },
            new Item { Id = PageId.Settings, Name = "Settings", Icon = Icons.Gear },
        };
        /// <summary>In your order; pages you haven't moved keep their usual place at the end of it.</summary>
        public static List<Item> Ordered(LookSettings l) => All.OrderBy(i => i.Id == PageId.Settings ? 9999 : l.Order.Contains(i.Id.ToString()) ? l.Order.IndexOf(i.Id.ToString()) : 1000 + Array.IndexOf(All, i)).ToList();
        public static int IndexOf(PageId id) => Ordered(Ui.Form.Ctl.Settings.Look).FindIndex(i => i.Id == id);

        static void Move(PageId id, int by)
        {
            var l = Ui.Form.Ctl.Settings.Look; var o = Ordered(l).Where(i => i.Id != PageId.Settings).Select(i => i.Id.ToString()).ToList(); var seen = o.Where(x => !l.Hidden.Contains(x)).ToList();
            int at = seen.IndexOf(id.ToString()), to = Math.Max(0, Math.Min(seen.Count - 1, at + by)); if (at < 0 || at == to) return;
            string other = seen[to]; o.Remove(id.ToString()); o.Insert(o.IndexOf(other) + (by > 0 ? 1 : 0), id.ToString()); l.Order = o; Ui.Form.RebuildAll(); Ui.Form.Ctl.SaveSoon();
        }

        static void Menu(PageId id, PointF at)
        {
            if (id == PageId.Settings) return; var l = Ui.Form.Ctl.Settings.Look; var m = Ui.Form.NewMenu();
            m.Items.Add("Move up", null, (s, e) => Move(id, -1)); m.Items.Add("Move down", null, (s, e) => Move(id, 1)); m.Items.Add("Move to the top", null, (s, e) => Move(id, -99));
            m.Items.Add(new System.Windows.Forms.ToolStripSeparator());
            m.Items.Add("Open the app on this page", null, (s, e) => { l.StartPage = id.ToString(); Ui.Form.Ctl.SaveSoon(); Ui.Form.ShowToast(AppInfo.Name + " now opens on " + NameOf(id)); });
            if (id != PageId.Home) m.Items.Add("Hide from the side bar", null, (s, e) => { l.Hidden.Add(id.ToString()); if (l.StartPage == id.ToString()) l.StartPage = "Home"; if (Ui.Form.Current == id) Ui.Form.ShowPage(PageId.Home); Ui.Form.RebuildAll(); Ui.Form.Ctl.SaveSoon(); Ui.Form.ShowToast("Bring it back in Settings, Look"); });
            if (l.Order.Count > 0) m.Items.Add("Reset the order", null, (s, e) => { l.Order.Clear(); Ui.Form.RebuildAll(); Ui.Form.Ctl.SaveSoon(); });
            Ui.Form.ShowMenu(m, at);
        }

        public static string NameOf(PageId id) => All.First(i => i.Id == id).Name;

        sealed class Entry : Widget
        {
            public Item It; public bool Names;
            public override bool Interactive => true;
            public override string Tooltip => Names ? null : It.Name;
            public override void Click() => Ui.Form.ShowPage(It.Id);
            public override void RightClick(PointF p) => Menu(It.Id, p);
            protected override void PaintSelf(Graphics g)
            {
                float t = Anim.To(this, "sel", Ui.Form.Current == It.Id ? 1 : 0, 14f), h = HoverT;
                var r = Bounds;
                if (h > 0) Theme.FillRound(g, r, 11 * S, Theme.White((int)(13 * h * (1 - t))));
                var c = Theme.Mix(Theme.Mix(Theme.TextMuted, Theme.Text, h), Theme.AccentLight, t);
                float ic = 19 * S;
                It.Icon(g, new RectangleF(Names ? r.X + 14 * S : r.X + (r.Width - ic) / 2, r.Y + (r.Height - ic) / 2, ic, ic), c);
                if (Names) Theme.Txt(g, It.Name, Theme.F(13.5f, semibold: true), c, new RectangleF(r.X + 44 * S, r.Y, r.Width - 48 * S, r.Height));
            }
        }

        public void Build()
        {
            Children.Clear();
            var hidden = Ui.Form.Ctl.Settings.Look.Hidden;
            foreach (var i in Ordered(Ui.Form.Ctl.Settings.Look)) if (!hidden.Contains(i.Id.ToString())) Add(new Entry { It = i });
        }

        public static bool Names(float windowWidth) => Ui.Form.Ctl.Settings.Look.SideNames && windowWidth >= 1200 * S;
        public static float Width(float windowWidth) => (Names(windowWidth) ? 178 : 64) * S;

        public void Layout(RectangleF r)
        {
            Bounds = r;
            bool names = r.Width > 100 * S;
            float pad = 10 * S, y = r.Y + 12 * S, h = Math.Max(22 * S, Math.Min(41 * S, (r.Height - 26 * S) / Math.Max(1, Children.Count) - 2 * S)); // small windows get slimmer rows
            foreach (Entry e in Children)
            {
                e.Names = names;
                if (e.It.Id == PageId.Settings) { e.Bounds = new RectangleF(r.X + pad, r.Bottom - 12 * S - h, r.Width - 2 * pad, h); continue; }
                e.Bounds = new RectangleF(r.X + pad, y, r.Width - 2 * pad, h);
                y += h + 2 * S;
            }
        }

        protected override void PaintSelf(Graphics g)
        {
            using (var b = new SolidBrush(Theme.WithAlpha(Theme.Solid, Theme.Frosted ? Math.Max(60, Theme.Surface.A - 20) : 120))) g.FillRectangle(b, Bounds);
            // one highlight that glides to the page you picked
            var on = Children.OfType<Entry>().FirstOrDefault(e => e.It.Id == Ui.Form.Current);
            if (on != null)
            {
                var o = on.Bounds; float y = Bounds.Y + Anim.To(this, "at", (o.Y - Bounds.Y) / S, 15f) * S, gap = Math.Min(1, Math.Abs(y - o.Y) / (40 * S)); var r = new RectangleF(o.X, y, o.Width, o.Height);
                using (var b = Theme.Gradient(r, Theme.WithAlpha(Theme.Accent, 62), Theme.WithAlpha(Theme.Accent, 16), 0f)) Theme.FillRound(g, r, 11 * S, b);
                float bh = (r.Height - 18 * S) * (1 + gap * .35f); // the bar stretches a little on the way
                Theme.FillRound(g, new RectangleF(r.X, r.Y + (r.Height - bh) / 2, 3 * S, bh), 1.5f * S, Theme.Accent);
            }
            using (var p = new Pen(Theme.White(16), Math.Max(1, S))) { float lx = Ui.Form.Ctl.Settings.Look.SideRight ? Bounds.X + 0.5f : Bounds.Right - 0.5f; g.DrawLine(p, lx, Bounds.Y, lx, Bounds.Bottom); }
        }
    }

    /// <summary>
    /// A page made of cards in two columns under an optional full-width card. The cards say how tall they are;
    /// this puts them in place and scrolls.
    /// </summary>
    public abstract class FlowPage : Page
    {
        protected ScrollPanel Scroll;
        protected Widget Top; protected Func<float, float> TopHeight; protected Action<RectangleF> TopLayout;
        readonly List<(Section s, int col)> cards = new List<(Section, int)>();
        protected string Title, Subtitle;
        /// <summary>Share of the width the left column gets.</summary>
        protected float Split = 0.5f;

        public sealed override void Build()
        {
            Children.Clear(); cards.Clear(); Top = null;
            Scroll = Add(new ScrollPanel { Relayout = Flow });
            BuildCards();
        }
        protected abstract void BuildCards();

        protected T SetTop<T>(T w, Func<float, float> height, Action<RectangleF> layout) where T : Widget { Top = Scroll.Add(w); TopHeight = height; TopLayout = layout; return w; }
        protected Section Card(int col, string caption, string title, Icons.Drawer icon, Color tint) { var s = Scroll.Add(new Section(caption, title, icon, tint)); cards.Add((s, col)); return s; }

        public void Rebuild() { float o = Scroll.Offset; Build(); if (Ui.Form.Current != default(PageId) || !Area.IsEmpty) Relayout(); Scroll.Offset = o; Scroll.ClampOffset(); if (!Area.IsEmpty) Flow(); Ui.Invalidate(); }

        public override void Layout(RectangleF area)
        {
            Area = area;
            float top = area.Y + HeaderH * S;
            Scroll.Bounds = new RectangleF(area.X, top, area.Width + 12 * S, area.Bottom - top);
            Flow();
        }

        protected void Flow()
        {
            var r = Scroll.Bounds;
            float gap = 16 * S, w = Area.Width, y0 = r.Y - Scroll.Offset;
            if (Top != null) { float h = TopHeight(w); TopLayout(new RectangleF(r.X, y0, w, h)); y0 += h + gap; }
            var y = new[] { y0, y0 };
            float lw = (w - gap) * Split;
            foreach (var (s, col) in cards)
            {
                if (!s.Visible) continue;
                float cw = col == 0 ? lw : w - gap - lw, h = s.MeasureHeight(cw);
                s.Layout(new RectangleF(col == 0 ? r.X : r.X + lw + gap, y[col], cw, h));
                y[col] += h + gap;
            }
            Scroll.ContentHeight = y.Max() - gap + Scroll.Offset - r.Y;
            if (Scroll.Offset > Scroll.MaxOffset) { Scroll.ClampOffset(); Flow(); }
        }

        public override void Paint(Graphics g)
        {
            PaintHeader(g, Title, Subtitle);
            base.Paint(g);
        }

        /// <summary>This page is what's on the window, and the window can be seen.</summary>
        protected bool Showing(PageId id) => Ui.Form.Current == id && Ui.Form.Visible && Ui.Form.WindowState != System.Windows.Forms.FormWindowState.Minimized;

        protected static Toggle Switch(Func<bool> get, Action<bool> set, Func<bool> enabled = null) => new Toggle { Get = get, Set = set, EnabledWhen = enabled };
        protected static ControlRow SwitchRow(string t, Func<string> d, Func<bool> get, Action<bool> set, Func<bool> enabled = null) => new ControlRow(t, d, Switch(get, set, enabled), 44, 24);

        /// <summary>A button showing the current choice that opens a list of all of them.</summary>
        protected static Button Picker(Func<string> text, Func<IEnumerable<(string name, bool on, Action pick)>> choices)
        {
            Button b = null;
            b = new Button { TextFn = text, Icon = Icons.Chevron, IconSize = 14, Dropdown = true, Style = BtnStyle.Secondary };
            b.OnClick = () =>
            {
                var m = Ui.Form.NewMenu(); m.ShowCheckMargin = true;
                foreach (var (name, on, pick) in choices())
                    if (name == "-") m.Items.Add(new System.Windows.Forms.ToolStripSeparator());
                    else m.Items.Add(new System.Windows.Forms.ToolStripMenuItem(name, null, (s, e) => pick()) { Checked = on, Enabled = pick != null });
                Ui.Form.ShowMenu(m, new PointF(b.Bounds.X, b.Bounds.Bottom + 4 * S));
            };
            return b;
        }
    }
}
