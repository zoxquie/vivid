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
            I(PageId.Library, "Library", Icons.Shelf, 1), I(PageId.Games, "Games", Icons.Pad, 1), I(PageId.Routine, "Routines", Icons.Play, 1), I(PageId.Aim, "Aim", Icons.Target, 1), I(PageId.Rust, "Rust", Icons.Bolt, 1), I(PageId.Clips, "Clips", Icons.Film, 1), I(PageId.History, "History", Icons.Clock, 1), I(PageId.News, "Patch notes", Icons.Bell, 1),
            I(PageId.Stats, "Stats overlay", Icons.Pulse, 2), I(PageId.Quick, "Quick menu", Icons.List, 2), I(PageId.Extras, "Notes & timers", Icons.Pencil, 2), I(PageId.Second, "Second screen", Icons.Monitor, 2), I(PageId.Pin, "Pinned windows", Icons.Pin, 2), I(PageId.Stream, "Streamer mode", Icons.Live, 2), I(PageId.Translate, "Translator", Icons.Search, 2), I(PageId.Discord, "Discord status", Icons.People, 2),
            I(PageId.Sound, "Sound", Icons.Speaker, 3), I(PageId.Gear, "Gear", Icons.Mouse, 3), I(PageId.Pad, "Controller", Icons.Stick, 3), I(PageId.Keys, "Keybinds", Icons.Keyboard, 3),
            I(PageId.Boost, "Boost", Icons.Gauge, 4), I(PageId.Clean, "Clean up", Icons.Trash, 4), I(PageId.Programs, "Programs", Icons.Layers, 4), I(PageId.Downloads, "Downloads", Icons.Export, 4), I(PageId.Drives, "Drive health", Icons.Chip, 4), I(PageId.Crash, "Crash doctor", Icons.Kit, 4), I(PageId.Net, "Connection", Icons.Link, 4), I(PageId.Focus, "Focus", Icons.Shield, 4),
            I(PageId.Settings, "Settings", Icons.Gear),
        };
        static readonly Icons.Drawer[] GroupIcons = { Icons.Sun, Icons.Pad, Icons.Layers, Icons.Headset, Icons.Chip };
        /// <summary>Which group a page stands in. Pages you keep at the top have none.</summary>
        static string GroupOf(LookSettings l, Item i) => l.Stars.Contains(i.Id.ToString()) ? "" : i.Group;
        /// <summary>In your order; pages you haven't moved keep their usual place at the end of it. With groups, the order counts inside each one.</summary>
        public static List<Item> Ordered(LookSettings l)
        {
            int Star(Item i) => l.Stars.IndexOf(i.Id.ToString());
            return All.OrderBy(i => i.Id == PageId.Settings ? 99 : Star(i) >= 0 ? -1 : l.Stars.Count > 0 && i.Id == PageId.Home ? -2 : l.Grouped ? Array.IndexOf(Groups, i.Group) : 0).ThenBy(i => Star(i) >= 0 ? Star(i) : l.Order.Contains(i.Id.ToString()) ? l.Order.IndexOf(i.Id.ToString()) : 1000 + Array.IndexOf(All, i)).ToList();
        }
        /// <summary>The Rust page is only there for people who play it.</summary>
        public static bool Shown(PageId id) { var s = Ui.Form.Ctl.Settings; return id != PageId.Rust || s.Games.Any(GameLauncher.IsRust); }
        public static int IndexOf(PageId id) => Ordered(Ui.Form.Ctl.Settings.Look).FindIndex(i => i.Id == id);

        static void Move(PageId id, int by)
        {
            var l = Ui.Form.Ctl.Settings.Look; int st = l.Stars.IndexOf(id.ToString());
            if (st >= 0) { int n = Math.Max(0, Math.Min(l.Stars.Count - 1, st + by)); l.Stars.RemoveAt(st); l.Stars.Insert(n, id.ToString()); Ui.Form.RebuildAll(); Ui.Form.Ctl.SaveSoon(); return; }
            var o = Ordered(l).Where(i => i.Id != PageId.Settings).Select(i => i.Id.ToString()).ToList(); string of = All.First(i => i.Id == id).Group; var seen = o.Where(x => !l.Hidden.Contains(x) && !l.Stars.Contains(x) && (!l.Grouped || All.First(i => i.Id.ToString() == x).Group == of)).ToList();
            int at = seen.IndexOf(id.ToString()), to = Math.Max(0, Math.Min(seen.Count - 1, at + by)); if (at < 0 || at == to) return;
            string other = seen[to]; o.Remove(id.ToString()); o.Insert(o.IndexOf(other) + (by > 0 ? 1 : 0), id.ToString()); l.Order = o; Ui.Form.RebuildAll(); Ui.Form.Ctl.SaveSoon();
        }

        static void Menu(PageId id, PointF at)
        {
            if (id == PageId.Settings) return; var l = Ui.Form.Ctl.Settings.Look; var m = Ui.Form.NewMenu(); if (!l.Grouped && id == PageId.Home || id != PageId.Home) {
            m.Items.Add("Move up", null, (s, e) => Move(id, -1)); m.Items.Add("Move down", null, (s, e) => Move(id, 1)); m.Items.Add("First in its group", null, (s, e) => Move(id, -99));
            m.Items.Add(new System.Windows.Forms.ToolStripSeparator()); }
            bool star = l.Stars.Contains(id.ToString());
            if (id != PageId.Home) m.Items.Add(star ? "Back into its group" : "Keep at the top", null, (s, e) => { if (star) l.Stars.Remove(id.ToString()); else if (l.Stars.Count >= 8) { Ui.Form.ShowToast("Eight fit at the top"); return; } else l.Stars.Add(id.ToString()); Ui.Form.RebuildAll(); Ui.Form.Ctl.SaveSoon(); });
            m.Items.Add("Open the app on this page", null, (s, e) => { l.StartPage = id.ToString(); Ui.Form.Ctl.SaveSoon(); Ui.Form.ShowToast(AppInfo.Name + " now opens on " + NameOf(id)); });
            if (id != PageId.Home) m.Items.Add("Hide from the side bar", null, (s, e) => { l.Hidden.Add(id.ToString()); if (l.StartPage == id.ToString()) l.StartPage = "Home"; if (Ui.Form.Current == id) Ui.Form.ShowPage(PageId.Home); Ui.Form.RebuildAll(); Ui.Form.Ctl.SaveSoon(); Ui.Form.ShowToast("Bring it back in Settings, Look"); });
            if (l.Order.Count + l.Stars.Count > 0) m.Items.Add("Reset the order", null, (s, e) => { l.Order.Clear(); l.Stars.Clear(); Ui.Form.RebuildAll(); Ui.Form.Ctl.SaveSoon(); });
            m.Items.Add(new System.Windows.Forms.ToolStripMenuItem("Groups", null, (s, e) => { l.Grouped = !l.Grouped; Ui.Form.RebuildAll(); Ui.Form.Ctl.SaveSoon(); }) { Checked = l.Grouped }); m.ShowCheckMargin = true;
            Ui.Form.ShowMenu(m, at);
        }
        static void Done() { Ui.Form.Ctl.SaveSoon(); Ui.Form.RequestAnimationFrame(); Ui.Invalidate(); }
        void Fold(string group)
        {
            if (single) { if (opened.Contains(group)) { recent.Remove(group); shut.Add(group); } else Bring(group); Ui.Form.RequestAnimationFrame(); Ui.Invalidate(); return; }
            var l = Ui.Form.Ctl.Settings.Look; if (!l.Folded.Remove(group)) l.Folded.Add(group); Done();
        }
        void FoldMenu(string group, PointF at)
        {
            var l = Ui.Form.Ctl.Settings.Look; var m = Ui.Form.NewMenu(); m.ShowCheckMargin = true; void Mode(string name, int n) => m.Items.Add(new System.Windows.Forms.ToolStripMenuItem(name, null, (s, e) => { l.GroupsOpen = n; Done(); }) { Checked = l.GroupsOpen == n });
            Mode(ModeNames[0], 0); Mode(ModeNames[1], 1); Mode(ModeNames[2], 2);
            if (!single) { m.Items.Add(new System.Windows.Forms.ToolStripSeparator()); m.Items.Add("Close the others", null, (s, e) => { l.Folded = Groups.Where(x => x != group).ToList(); Done(); }); m.Items.Add("Open all", null, (s, e) => { l.Folded.Clear(); Done(); }); m.Items.Add("Close all", null, (s, e) => { l.Folded = Groups.ToList(); Done(); }); }
            Ui.Form.ShowMenu(m, at);
        }
        public static readonly string[] ModeNames = { "As many as fit", "One at a time", "Leave them as I set them" };

        /// <summary>Whether what a page is for is on right now, for the small dot next to it.</summary>
        public static bool Live(PageId id)
        {
            var c = Ui.Form.Ctl; var s = c.Settings;
            switch (id)
            {
                case PageId.Filters: return c.FilterShowing; case PageId.Crosshair: return s.Crosshair.On && s.Crosshair.Picked; case PageId.Auto: return s.AutoNight; case PageId.Screen: return c.Screens.Wanted != null;
                case PageId.Clips: return s.Clips.On; case PageId.Stats: return s.Stats.On; case PageId.Extras: return s.Extras.Notes || s.Extras.Music; case PageId.Second: return s.Second.On; case PageId.Pin: return c.Pins.All.Count > 0; case PageId.Stream: return c.Stream.Live; case PageId.Discord: return s.Discord.On && c.Discord.State == 2; case PageId.Downloads: return s.Downloads.Then > 0 || s.Downloads.Owed.Count > 0;
                case PageId.Sound: return c.QuietNow || c.Bass.Wanted || s.Sound.Balance != 0; case PageId.Focus: return s.Focus.On; default: return false;
            }
        }

        public static string NameOf(PageId id) => All.First(i => i.Id == id).Name;

        sealed class Entry : Widget
        {
            public Item It; public string Group = ""; public bool Names; /// <summary>0–1: moved in under its group's row.</summary>
            public float In; /// <summary>0–1 while its group opens or closes.</summary>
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
                float ic = (19 - 2 * In) * S, dx = Names ? 9 * S * In : 0;
                It.Icon(g, new RectangleF(Names ? r.X + 14 * S + dx : r.X + (r.Width - ic) / 2, r.Y + (r.Height - ic) / 2, ic, ic), c);
                if (Names) Theme.Txt(g, It.Name, Theme.F(13.5f, semibold: true), c, new RectangleF(r.X + 44 * S + dx, r.Y, r.Width - 48 * S - dx, r.Height));
                float on = Anim.To(this, "live", Live(It.Id) ? 1 : 0, 10f) * Show; if (on > .02f) { float d = 5 * S; var at = Names ? new PointF(r.Right - 11 * S, r.Y + r.Height / 2) : new PointF(r.Right - 9 * S, r.Y + r.Height / 2 - 8 * S); using (var b = new SolidBrush(Theme.WithAlpha(Theme.Green, (int)(230 * on)))) g.FillEllipse(b, at.X - d / 2, at.Y - d / 2, d, d); }
            }
        }

        /// <summary>A group's name. A click opens or closes it; the page you're on always stays in sight.</summary>
        sealed class Head : Widget
        {
            public SideBar Bar; public string Name; public bool Names, Row, Shut; public Icons.Drawer Icon;
            public override bool Interactive => Names || Row;
            public override string Tooltip => Names ? null : Name;
            public override void Click() => Bar.Fold(Name);
            public override void RightClick(PointF p) => Bar.FoldMenu(Name, p);
            protected override void PaintSelf(Graphics g)
            {
                var r = Bounds; float h = Interactive ? HoverT : 0;
                if (Row)
                {
                    // one group at a time: the names are as big as the pages
                    bool here = Shut && Ui.Form.Current != PageId.Home && All.First(i => i.Id == Ui.Form.Current).Group == Name && !Ui.Form.Ctl.Settings.Look.Stars.Contains(Ui.Form.Current.ToString()); if (h > 0) Theme.FillRound(g, r, 11 * S, Theme.White((int)(13 * h)));
                    var k = Theme.Mix(here || !Shut ? Theme.Mix(Theme.TextMuted, Theme.Text, .7f) : Theme.TextMuted, Theme.Text, h); float ic = 19 * S; Icon(g, new RectangleF(Names ? r.X + 14 * S : r.X + (r.Width - ic) / 2, r.Y + (r.Height - ic) / 2, ic, ic), k);
                    if (Names) { Theme.Txt(g, Name, Theme.F(13.5f, semibold: true), k, new RectangleF(r.X + 44 * S, r.Y, r.Width - 66 * S, r.Height)); Arrow(g, r.Right - 15 * S, r.Y + r.Height / 2, Shut, Theme.WithAlpha(k, 130 + (int)(125 * h))); }
                    if (here) Theme.FillRound(g, new RectangleF(r.X, r.Y + r.Height * .3f, 3 * S, r.Height * .4f), 1.5f * S, Theme.WithAlpha(Theme.Accent, 150)); return;
                }
                if (!Names) { using (var p = new Pen(Theme.White(20), Math.Max(1, S))) g.DrawLine(p, r.X + 12 * S, r.Y + r.Height / 2, r.Right - 12 * S, r.Y + r.Height / 2); return; }
                float y = r.Bottom - 19 * S; var c = Theme.Mix(Theme.TextDim, Theme.Text, h * .8f);
                Theme.Txt(g, Name.ToUpperInvariant(), Theme.F(10.5f, semibold: true), c, new RectangleF(r.X + 14 * S, y, r.Width - 40 * S, 16 * S));
                float a = Math.Max(h, Shut ? 1 : 0); if (a > .02f) Arrow(g, r.Right - 15 * S, y + 8 * S, Shut, Theme.WithAlpha(c, (int)(255 * a))); // the arrow shows when it's closed or under the pointer
            }
            void Arrow(Graphics g, float cx, float cy, bool shut, Color c)
            {
                double turn = -Math.PI / 2 * Anim.To(this, "turn", shut ? 1 : 0, 14f); PointF P(float dx, float dy) => new PointF(cx + (float)(dx * Math.Cos(turn) - dy * Math.Sin(turn)) * S, cy + (float)(dx * Math.Sin(turn) + dy * Math.Cos(turn)) * S);
                using (var p = new Pen(c, 1.6f * S) { StartCap = System.Drawing.Drawing2D.LineCap.Round, EndCap = System.Drawing.Drawing2D.LineCap.Round, LineJoin = System.Drawing.Drawing2D.LineJoin.Round }) g.DrawLines(p, new[] { P(-3.5f, -1.8f), P(0, 1.8f), P(3.5f, -1.8f) });
            }
        }

        public void Build()
        {
            Children.Clear(); var l = Ui.Form.Ctl.Settings.Look; string last = "";
            foreach (var i in Ordered(l))
            {
                if (l.Hidden.Contains(i.Id.ToString()) || !Shown(i.Id)) continue;
                string of = GroupOf(l, i); if (l.Grouped && of != last && of.Length > 0) Add(new Head { Bar = this, Name = of, Icon = GroupIcons[Array.IndexOf(Groups, of)] }); last = of; Add(new Entry { It = i, Group = of });
            }
        }

        public static bool Names(float windowWidth) => Ui.Form.Ctl.Settings.Look.SideNames && windowWidth >= 1200 * S;
        public static float Width(float windowWidth) => (Names(windowWidth) ? 188 : 64) * S;

        public void Layout(RectangleF r)
        {
            Bounds = r; Place();
        }

        /// <summary>Groups take turns: the ones used last stay open as long as there's room.</summary>
        bool single; readonly List<string> recent = Groups.ToList(); readonly HashSet<string> shut = new HashSet<string>(); HashSet<string> opened = new HashSet<string>(); PageId? was;
        void Bring(string g) { shut.Remove(g); recent.Remove(g); recent.Insert(0, g); }
        /// <summary>Which groups are open: in this order, as many as fit in "left" rows, and always the first one.</summary>
        public static HashSet<string> Fitting(IEnumerable<string> order, Func<string, int> pages, int left, bool one)
        {
            var o = new HashSet<string>(); foreach (var g in order) { int n = pages(g); if (n == 0) continue; if (o.Count > 0 && (one || n > left)) continue; o.Add(g); left -= n; } return o;
        }
        /// <summary>Whether the groups take turns: when you want that, or when all pages wouldn't fit at a comfortable size.</summary>
        public static bool TakeTurns(LookSettings l, int rows, int heads, float room) => l.Grouped && heads > 0 && (l.GroupsOpen == 1 || l.GroupsOpen == 0 && rows * 29 + heads * 26 > room);

        /// <summary>Puts everything where it belongs right now. Runs with every picture while a group opens or closes.</summary>
        void Place()
        {
            var r = Bounds; if (r.IsEmpty) return; var l = Ui.Form.Ctl.Settings.Look; bool names = r.Width > 100 * S; float pad = 10 * S, rows = 0, room = r.Height - 26 * S; int heads = Children.Count(w => w is Head);
            single = TakeTurns(l, Children.Count - heads, heads, room / S);
            if (was != Ui.Form.Current) { was = Ui.Form.Current; string g = Children.OfType<Entry>().FirstOrDefault(e => e.It.Id == was)?.Group ?? ""; if (g.Length > 0 && !opened.Contains(g)) Bring(g); }
            if (single) { int fix = heads + Children.OfType<Entry>().Count(e => e.Group.Length == 0); opened = Fitting(recent.Where(g => !shut.Contains(g)), g => Children.OfType<Entry>().Count(e => e.Group == g), (int)(room / S / 34) - fix, l.GroupsOpen == 1); }
            foreach (var w in Children)
                if (w is Head h1) { h1.Names = names; h1.Row = single; h1.Shut = single ? !opened.Contains(h1.Name) : l.Folded.Contains(h1.Name); }
                else if (w is Entry e) { e.Names = names; bool away = e.Group.Length > 0 && l.Grouped && (single ? !opened.Contains(e.Group) : names && l.Folded.Contains(e.Group) && Ui.Form.Current != e.It.Id); e.Show = Anim.To(this, "show" + e.It.Id, away ? 0 : 1, 14f); e.In = Anim.To(this, "in" + e.It.Id, single && e.Group.Length > 0 ? 1 : 0, 14f); e.Visible = e.Show > .03f; rows += e.Show; }
            float gap = 2 * S, hh, h;
            if (single) { h = Math.Max(20 * S, Math.Min(37 * S, room / Math.Max(1, rows + heads) - gap)); hh = h + gap; }
            else
            {
                hh = !names ? 11 * S : room < rows * 28 * S + heads * 28 * S ? 20 * S : 28 * S; // small windows get slimmer rows
                h = Math.Max(20 * S, Math.Min(names && heads > 0 ? 37 * S : 41 * S, (room - heads * hh) / Math.Max(1, rows) - gap));
            }
            float y = r.Y + 12 * S;
            foreach (var w in Children)
            {
                if (w is Head) { w.Bounds = new RectangleF(r.X + pad, y, r.Width - 2 * pad, single ? h : hh); y += hh; continue; }
                var e = (Entry)w; if (e.It.Id == PageId.Settings) { e.Bounds = new RectangleF(r.X + pad, r.Bottom - 12 * S - h, r.Width - 2 * pad, h); continue; }
                e.Bounds = new RectangleF(r.X + pad, y - h * (1 - e.Show) / 2, r.Width - 2 * pad, h); y += (h + gap) * e.Show;
            }
        }

        protected override void PaintSelf(Graphics g)
        {
            Place();
            using (var b = new SolidBrush(Theme.WithAlpha(Theme.Solid, Theme.Frosted ? Math.Max(60, Theme.Surface.A - 20) : 120))) g.FillRectangle(b, Bounds);
            // one highlight that glides to the page you picked
            var on = Children.OfType<Entry>().FirstOrDefault(e => e.It.Id == Ui.Form.Current && e.Show > .5f);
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
            Scroll.Bounds = new RectangleF(area.X, top, area.Width + 12 * S, area.Bottom + Under * S - top);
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
            Scroll.ContentHeight = y.Max() - gap + Scroll.Offset - r.Y + Under * S;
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
