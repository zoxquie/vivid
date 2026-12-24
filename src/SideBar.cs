using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace Vivid
{
    /// <summary>The pages, down the left side. Names show when there's room and you want them.</summary>
    public sealed class SideBar : Widget
    {
        public sealed class Item { public PageId Id; public string Name, Group = ""; public Icons.Drawer Icon; }

        /// <summary>The groups, in order. Home stands above them and Settings at the bottom.</summary>
        public static readonly string[] Groups = { "Screen", "Game", "Overlays", "Sound & input", "PC" };
        static Item I(PageId id, string name, Icons.Drawer icon, int group = -1) => new Item { Id = id, Name = name, Icon = icon, Group = group < 0 ? "" : Groups[group] };
        public static readonly Item[] All =
        {
            I(PageId.Home, "Home", Icons.Home),
            I(PageId.Filters, "Filters", Icons.Sliders, 0), I(PageId.Crosshair, "Crosshair", Icons.Crosshair, 0), I(PageId.Auto, "Day & night", Icons.Moon, 0), I(PageId.Screen, "Resolution", Icons.Stretch, 0),
            I(PageId.Library, "Library", Icons.Shelf, 1), I(PageId.Games, "Games", Icons.Pad, 1), I(PageId.Aim, "Aim", Icons.Target, 1), I(PageId.Rust, "Rust", Icons.Bolt, 1), I(PageId.Clips, "Clips", Icons.Film, 1), I(PageId.History, "History", Icons.Clock, 1),
            I(PageId.Stats, "Stats overlay", Icons.Pulse, 2), I(PageId.Quick, "Quick menu", Icons.List, 2), I(PageId.Extras, "Notes & timers", Icons.Pencil, 2), I(PageId.Second, "Second screen", Icons.Monitor, 2), I(PageId.Pin, "Pinned windows", Icons.Pin, 2), I(PageId.Stream, "Streamer mode", Icons.Live, 2),
            I(PageId.Sound, "Sound", Icons.Speaker, 3), I(PageId.Gear, "Gear", Icons.Mouse, 3), I(PageId.Pad, "Controller", Icons.Stick, 3), I(PageId.Keys, "Keybinds", Icons.Keyboard, 3),
            I(PageId.Boost, "Boost", Icons.Gauge, 4), I(PageId.Clean, "Clean up", Icons.Trash, 4), I(PageId.Net, "Connection", Icons.Link, 4), I(PageId.Focus, "Focus", Icons.Shield, 4),
            I(PageId.Settings, "Settings", Icons.Gear),
        };
        /// <summary>In your order; pages you haven't moved keep their usual place at the end of it. With groups, the order counts inside each one.</summary>
        public static List<Item> Ordered(LookSettings l) => All.OrderBy(i => i.Id == PageId.Settings ? 99 : l.Grouped ? Array.IndexOf(Groups, i.Group) : 0).ThenBy(i => l.Order.Contains(i.Id.ToString()) ? l.Order.IndexOf(i.Id.ToString()) : 1000 + Array.IndexOf(All, i)).ToList();
        /// <summary>The Rust page is only there for people who play it.</summary>
        public static bool Shown(PageId id) { var s = Ui.Form.Ctl.Settings; return id != PageId.Rust || s.Games.Any(GameLauncher.IsRust); }
        public static int IndexOf(PageId id) => Ordered(Ui.Form.Ctl.Settings.Look).FindIndex(i => i.Id == id);

        static void Move(PageId id, int by)
        {
            var l = Ui.Form.Ctl.Settings.Look; var o = Ordered(l).Where(i => i.Id != PageId.Settings).Select(i => i.Id.ToString()).ToList(); string of = All.First(i => i.Id == id).Group; var seen = o.Where(x => !l.Hidden.Contains(x) && (!l.Grouped || All.First(i => i.Id.ToString() == x).Group == of)).ToList();
            int at = seen.IndexOf(id.ToString()), to = Math.Max(0, Math.Min(seen.Count - 1, at + by)); if (at < 0 || at == to) return;
            string other = seen[to]; o.Remove(id.ToString()); o.Insert(o.IndexOf(other) + (by > 0 ? 1 : 0), id.ToString()); l.Order = o; Ui.Form.RebuildAll(); Ui.Form.Ctl.SaveSoon();
        }

        static void Menu(PageId id, PointF at)
        {
            if (id == PageId.Settings) return; var l = Ui.Form.Ctl.Settings.Look; var m = Ui.Form.NewMenu(); if (!l.Grouped || id != PageId.Home) {
            m.Items.Add("Move up", null, (s, e) => Move(id, -1)); m.Items.Add("Move down", null, (s, e) => Move(id, 1)); m.Items.Add("Move to the top", null, (s, e) => Move(id, -99));
            m.Items.Add(new System.Windows.Forms.ToolStripSeparator()); }
            m.Items.Add("Open the app on this page", null, (s, e) => { l.StartPage = id.ToString(); Ui.Form.Ctl.SaveSoon(); Ui.Form.ShowToast(AppInfo.Name + " now opens on " + NameOf(id)); });
            if (id != PageId.Home) m.Items.Add("Hide from the side bar", null, (s, e) => { l.Hidden.Add(id.ToString()); if (l.StartPage == id.ToString()) l.StartPage = "Home"; if (Ui.Form.Current == id) Ui.Form.ShowPage(PageId.Home); Ui.Form.RebuildAll(); Ui.Form.Ctl.SaveSoon(); Ui.Form.ShowToast("Bring it back in Settings, Look"); });
            if (l.Order.Count > 0) m.Items.Add("Reset the order", null, (s, e) => { l.Order.Clear(); Ui.Form.RebuildAll(); Ui.Form.Ctl.SaveSoon(); });
            m.Items.Add(new System.Windows.Forms.ToolStripMenuItem("Groups", null, (s, e) => { l.Grouped = !l.Grouped; Ui.Form.RebuildAll(); Ui.Form.Ctl.SaveSoon(); }) { Checked = l.Grouped }); m.ShowCheckMargin = true;
            Ui.Form.ShowMenu(m, at);
        }
        static void Fold(string group, PointF? menu = null)
        {
            var l = Ui.Form.Ctl.Settings.Look; void Done() { Ui.Form.Ctl.SaveSoon(); Ui.Form.RequestAnimationFrame(); Ui.Invalidate(); }
            if (menu == null) { if (!l.Folded.Remove(group)) l.Folded.Add(group); Done(); return; }
            var m = Ui.Form.NewMenu(); m.Items.Add("Close the others", null, (s, e) => { l.Folded = Groups.Where(x => x != group).ToList(); Done(); }); m.Items.Add("Open all", null, (s, e) => { l.Folded.Clear(); Done(); }); m.Items.Add("Close all", null, (s, e) => { l.Folded = Groups.ToList(); Done(); }); Ui.Form.ShowMenu(m, menu.Value);
        }

        public static string NameOf(PageId id) => All.First(i => i.Id == id).Name;

        sealed class Entry : Widget
        {
            public Item It; public bool Names; /// <summary>0–1 while its group opens or closes.</summary>
            public float Show = 1;
            public override bool Interactive => true;
            public override string Tooltip => Names ? null : It.Name;
            public override void Click() => Ui.Form.ShowPage(It.Id);
            public override void RightClick(PointF p) => Menu(It.Id, p);
            protected override void PaintSelf(Graphics g)
            {
                float t = Anim.To(this, "sel", Ui.Form.Current == It.Id ? 1 : 0, 14f), h = HoverT;
                var r = Bounds;
                if (h > 0) Theme.FillRound(g, r, 11 * S, Theme.White((int)(13 * h * (1 - t))));
                var c = Theme.Mix(Theme.Mix(Theme.TextMuted, Theme.Text, h), Theme.AccentLight, t); if (Show < 1) c = Theme.WithAlpha(c, (int)(255 * Show * Show));
                float ic = 19 * S;
                It.Icon(g, new RectangleF(Names ? r.X + 14 * S : r.X + (r.Width - ic) / 2, r.Y + (r.Height - ic) / 2, ic, ic), c);
                if (Names) Theme.Txt(g, It.Name, Theme.F(13.5f, semibold: true), c, new RectangleF(r.X + 44 * S, r.Y, r.Width - 48 * S, r.Height));
            }
        }

        /// <summary>A group's name. A click opens or closes it; the page you're on always stays in sight.</summary>
        sealed class Head : Widget
        {
            public string Name; public bool Names; public int Rows;
            public override bool Interactive => Names;
            public override void Click() => Fold(Name);
            public override void RightClick(PointF p) => Fold(Name, p);
            protected override void PaintSelf(Graphics g)
            {
                var r = Bounds; if (!Names) { using (var p = new Pen(Theme.White(20), Math.Max(1, S))) g.DrawLine(p, r.X + 12 * S, r.Y + r.Height / 2, r.Right - 12 * S, r.Y + r.Height / 2); return; }
                bool shut = Ui.Form.Ctl.Settings.Look.Folded.Contains(Name); float h = HoverT, t = Anim.To(this, "turn", shut ? 1 : 0, 14f), y = r.Bottom - 19 * S; var c = Theme.Mix(Theme.TextDim, Theme.Text, h * .8f);
                Theme.Txt(g, Name.ToUpperInvariant(), Theme.F(10.5f, semibold: true), c, new RectangleF(r.X + 14 * S, y, r.Width - 40 * S, 16 * S));
                float a = Math.Max(h, t); if (a < .02f) return; // the arrow shows when it's closed or under the pointer
                float cx = r.Right - 18 * S, cy = y + 8 * S; double turn = -Math.PI / 2 * t; PointF P(float dx, float dy) => new PointF(cx + (float)(dx * Math.Cos(turn) - dy * Math.Sin(turn)) * S, cy + (float)(dx * Math.Sin(turn) + dy * Math.Cos(turn)) * S);
                using (var p = new Pen(Theme.WithAlpha(c, (int)(255 * a)), 1.6f * S) { StartCap = System.Drawing.Drawing2D.LineCap.Round, EndCap = System.Drawing.Drawing2D.LineCap.Round, LineJoin = System.Drawing.Drawing2D.LineJoin.Round }) g.DrawLines(p, new[] { P(-3.5f, -1.8f), P(0, 1.8f), P(3.5f, -1.8f) });
            }
        }

        public void Build()
        {
            Children.Clear(); var l = Ui.Form.Ctl.Settings.Look; string last = "";
            foreach (var i in Ordered(l))
            {
                if (l.Hidden.Contains(i.Id.ToString()) || !Shown(i.Id)) continue;
                if (l.Grouped && i.Group != last && i.Group.Length > 0) Add(new Head { Name = i.Group }); last = i.Group; Add(new Entry { It = i });
            }
        }

        public static bool Names(float windowWidth) => Ui.Form.Ctl.Settings.Look.SideNames && windowWidth >= 1200 * S;
        public static float Width(float windowWidth) => (Names(windowWidth) ? 178 : 64) * S;

        public void Layout(RectangleF r)
        {
            Bounds = r; Place();
        }

        /// <summary>Puts everything where it belongs right now. Runs with every picture while a group opens or closes.</summary>
        void Place()
        {
            var r = Bounds; if (r.IsEmpty) return; var l = Ui.Form.Ctl.Settings.Look; bool names = r.Width > 100 * S; float pad = 10 * S, rows = 0; int heads = 0;
            foreach (var w in Children)
                if (w is Head h1) { h1.Names = names; heads++; }
                else if (w is Entry e) { e.Names = names; bool shut = names && l.Grouped && l.Folded.Contains(e.It.Group) && Ui.Form.Current != e.It.Id; e.Show = Anim.To(this, "show" + e.It.Id, shut ? 0 : 1, 14f); e.Visible = e.Show > .03f; rows += e.Show; }
            float room = r.Height - 26 * S, hh = !names ? 11 * S : room < rows * 28 * S + heads * 28 * S ? 20 * S : 28 * S; // small windows get slimmer rows
            float h = Math.Max(20 * S, Math.Min(names && heads > 0 ? 37 * S : 41 * S, (room - heads * hh) / Math.Max(1, rows) - 2 * S)), y = r.Y + 12 * S;
            foreach (var w in Children)
            {
                if (w is Head) { w.Bounds = new RectangleF(r.X + pad, y, r.Width - 2 * pad, hh); y += hh; continue; }
                var e = (Entry)w; if (e.It.Id == PageId.Settings) { e.Bounds = new RectangleF(r.X + pad, r.Bottom - 12 * S - h, r.Width - 2 * pad, h); continue; }
                e.Bounds = new RectangleF(r.X + pad, y - h * (1 - e.Show) / 2, r.Width - 2 * pad, h); y += (h + 2 * S) * e.Show;
            }
        }

        protected override void PaintSelf(Graphics g)
        {
            Place();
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
