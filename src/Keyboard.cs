using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace Vivid
{
    /// <summary>Where you've been, like in a browser: back, forward, and a new way forward when you go somewhere else.</summary>
    public sealed class Trail
    {
        readonly List<PageId> l = new List<PageId>(); int at = -1;
        public void Note(PageId id) { if (at >= 0 && l[at] == id) return; l.RemoveRange(at + 1, l.Count - at - 1); l.Add(id); if (l.Count > 60) l.RemoveAt(0); at = l.Count - 1; }
        public bool Can(int by) => at + by >= 0 && at + by < l.Count;
        public PageId Go(int by) { at += by; return l[at]; }
        public PageId Peek(int by) => l[at + by];
    }

    /// <summary>The window without a mouse: Tab from one thing to the next, keys to scroll and to go back, and typing to search.</summary>
    public sealed partial class MainForm
    {
        readonly Trail trail = new Trail(); bool walking;
        public bool CanWalk(int by) => trail.Can(by);
        public string BackTo => trail.Can(-1) ? SideBar.NameOf(trail.Peek(-1)) : "";
        public void Walk(int by)
        {
            if (dialog != null || !trail.Can(by)) return; walking = true; try { ShowPage(trail.Go(by), stay: true); } finally { walking = false; }
        }

        // ---------------- the ring around what Enter would press ----------------

        Widget held; int heldAt; public Widget HeldNow => held;

        /// <summary>Everything that can be used, in reading order: the page first, then the top bar and the side bar.</summary>
        List<Widget> Reachable()
        {
            var l = new List<Widget>(); void Go(Widget w)
            {
                if (w == null || !w.Visible) return; if (w.Interactive && w.Enabled && !(w is ScrollPanel) && !(w is Dialog) && !(w is Page) && w.Bounds.Width > 1 && w.Bounds.Height > 1) l.Add(w);
                foreach (var c in w.Children) Go(c);
            }
            if (dialog != null) { Go(dialog); return l; }
            Go(CurrentPage); Go(topBar); Go(side); return l;
        }

        public void MoveHeld(int by)
        {
            var l = Reachable(); if (l.Count == 0) { held = null; return; }
            int i = held == null ? -1 : l.IndexOf(held); if (i < 0) i = held == null ? by > 0 ? -1 : 0 : Math.Min(heldAt, l.Count - 1) - (by > 0 ? 1 : 0);
            heldAt = ((i + by) % l.Count + l.Count) % l.Count; held = l[heldAt];
            for (var p = held.Parent; p != null; p = p.Parent) if (p is ScrollPanel sp && (held.Bounds.Y < sp.Bounds.Y + 4 * Theme.Scale || held.Bounds.Bottom > sp.Bounds.Bottom - 4 * Theme.Scale)) { sp.Reveal(held.Bounds); break; }
            Invalidate();
        }

        /// <summary>A press can rebuild the page: the ring goes on where it was.</summary>
        Widget Held()
        {
            if (held == null) return null; var l = Reachable(); if (l.Contains(held)) return held;
            return held = l.Count == 0 ? null : l[Math.Min(heldAt, l.Count - 1)];
        }
        public void DropHeld() { if (held == null) return; held = null; Invalidate(); }

        void PressHeld()
        {
            var w = Held(); if (w == null) return; if (w is Segmented s) { s.Set((s.Get() + 1) % s.Options.Length); Invalidate(); return; }
            if (w is Slider) return; var c = new PointF(w.Bounds.X + w.Bounds.Width / 2, w.Bounds.Y + w.Bounds.Height / 2); w.MouseDown(c, MouseButtons.Left); w.MouseUp(c, true, MouseButtons.Left); Invalidate();
        }

        /// <summary>The biggest thing on the page (or in the dialog) that scrolls.</summary>
        ScrollPanel Scroller()
        {
            ScrollPanel best = null; void Go(Widget w) { if (!w.Visible) return; if (w is ScrollPanel p && p.MaxOffset > 1 && (best == null || p.Bounds.Width * p.Bounds.Height > best.Bounds.Width * best.Bounds.Height)) best = p; foreach (var c in w.Children) Go(c); }
            Go((Widget)dialog ?? CurrentPage); return best;
        }

        void NextPage(int by)
        {
            var l = SideBar.Ordered(Look).Where(i => i.Id == Current || !Look.Hidden.Contains(i.Id.ToString()) && SideBar.Shown(i.Id)).ToList(); int at = l.FindIndex(i => i.Id == Current); ShowPage(l[((at + by) % l.Count + l.Count) % l.Count].Id, stay: true);
        }

        /// <summary>True when the key did something here. Not while you type.</summary>
        bool Steer(Keys k)
        {
            if (edit.Visible) return false; float page = 0; var hold = held == null ? null : Held();
            switch (k)
            {
                case Keys.Tab: MoveHeld(1); return true;
                case Keys.Tab | Keys.Shift: MoveHeld(-1); return true;
                case Keys.Enter: case Keys.Space: if (hold == null) return false; PressHeld(); return true;
                case Keys.Left: case Keys.Right:
                    if (hold is Slider sl) { sl.Wheel(k == Keys.Right ? 120 : -120); Invalidate(); return true; }
                    if (hold is Segmented sg) { int n = sg.Get() + (k == Keys.Right ? 1 : -1); if (n >= 0 && n < sg.Options.Length) sg.Set(n); Invalidate(); return true; }
                    if (hold == null) return false; MoveHeld(k == Keys.Right ? 1 : -1); return true;
                case Keys.Escape: if (hold == null || dialog != null) return false; DropHeld(); return true;
                case Keys.Down: page = .16f; break; case Keys.Up: page = -.16f; break;
                case Keys.PageDown: page = .88f; break; case Keys.PageUp: page = -.88f; break;
                case Keys.End: page = 9999; break; case Keys.Home: page = -9999; break;
                case Keys.Alt | Keys.Left: case Keys.BrowserBack: Walk(-1); return true;
                case Keys.Alt | Keys.Right: case Keys.BrowserForward: Walk(1); return true;
            }
            if (page != 0) { var s = Scroller(); if (s == null) return false; s.Glide(page * s.Bounds.Height); return true; }
            if (dialog != null) return false;
            switch (k)
            {
                case Keys.Control | Keys.Tab: NextPage(1); return true;
                case Keys.Control | Keys.Shift | Keys.Tab: NextPage(-1); return true;
                case Keys.Control | Keys.Oemcomma: ShowPage(PageId.Settings, stay: true); return true;
                case Keys.Control | Keys.Z: UndoOne(-1); return true;
                case Keys.Control | Keys.Y: case Keys.Control | Keys.Shift | Keys.Z: UndoOne(1); return true;
                case Keys.F1: OpenDialog(new ShortcutsDialog()); return true;
            }
            return false;
        }

        /// <summary>Takes back the last thing you changed, or does it again. Edits that are only in the preview go first.</summary>
        public void UndoOne(int by)
        {
            if (CurrentPage is CrosshairPage c && c.UndoHere(by)) return; if (by < 0 && Ctl.PendingChanges) { Ctl.Discard(); ShowToast("Edits dropped"); return; }
            Ctl.SaveNow(); var s = by < 0 ? Ctl.Undo.Next : Ctl.Undo.Again; if (s == null) { ShowToast(by < 0 ? "Nothing to put back" : "Nothing to do again"); return; }
            bool ok = Ctl.Undo.Turn(s); ShowToast(!ok ? "Couldn't put all of it back" : (by < 0 ? "Put back: " : "Done again: ") + Ctl.Undo.Title(s));
        }

        /// <summary>Just start typing and it's a search.</summary>
        protected override void OnKeyPress(KeyPressEventArgs e)
        {
            base.OnKeyPress(e); if (dialog != null || edit.Visible || Ui.Capturing != null || !topBar.Find.Visible || topBar.Find.Showing || !char.IsLetterOrDigit(e.KeyChar)) return;
            topBar.Find.Begin(); SetEditText(e.KeyChar.ToString()); e.Handled = true;
        }

        void PaintHeld(Graphics g)
        {
            var w = held == null ? null : Held(); if (w == null) return; float S = Theme.Scale; var r = RectangleF.Inflate(w.Bounds, 3 * S, 3 * S); var st = g.Save();
            for (var p = w.Parent; p != null; p = p.Parent) if (p is ScrollPanel sp) g.SetClip(RectangleF.Inflate(sp.Bounds, 6 * S, 0), System.Drawing.Drawing2D.CombineMode.Intersect);
            float rad = Math.Min(r.Height / 2, 13 * S); Theme.StrokeRound(g, RectangleF.Inflate(r, S, S), rad + S, Theme.Black(150), 3.5f * S); Theme.StrokeRound(g, r, rad, Theme.AccentLight, 2 * S); g.Restore(st);
        }
    }

    /// <summary>What the keyboard can do in this window. F1.</summary>
    public sealed class ShortcutsDialog : Dialog
    {
        static readonly (string keys, string what)[] All =
        {
            ("Any letter|Ctrl K", "Search everything"), ("Alt ←|Alt →", "Back and forward, or your mouse's side buttons"), ("Ctrl Z|Ctrl Y", "Put back the last change, and do it again"), ("Ctrl Tab", "The next page"), ("Ctrl ,", "Settings"),
            ("Tab", "The next thing you can press"), ("Enter|Space", "Press it"), ("←|→", "Change a slider or a choice"), ("PgUp|PgDn", "Scroll"), ("Esc", "Close what's open"), ("F1", "This list"),
        };
        readonly Button ok; public ShortcutsDialog() { W = 560; Hh = 150 + All.Length * 36; Loose = true; ok = new Button { Text = "Done", Style = BtnStyle.Primary, OnClick = () => Ui.Form.CloseDialog() }; }
        public override void Build() { Children.Clear(); Add(ok); }
        public override void Accept() => Ui.Form.CloseDialog();
        public override void Layout(RectangleF full) { base.Layout(full); ok.Bounds = new RectangleF(Card.Right - 24 * S - 110 * S, Card.Bottom - 60 * S, 110 * S, 40 * S); }
        protected override void PaintSelf(Graphics g)
        {
            base.PaintSelf(g); float x = Card.X + 26 * S, y = Card.Y + 66 * S; Theme.Txt(g, "Keys in this window", Theme.F(19, semibold: true), Theme.Text, new RectangleF(x, Card.Y + 22 * S, Card.Width - 52 * S, 28 * S));
            foreach (var (keys, what) in All)
            {
                float kx = x; foreach (var k in keys.Split('|')) { float w = Math.Max(30 * S, Theme.Measure(k, Theme.F(12, true)).Width + 16 * S); var b = new RectangleF(kx, y + 4 * S, w, 26 * S); Theme.FillRound(g, b, 7 * S, Theme.White(14)); Theme.StrokeRound(g, b, 7 * S, Theme.White(38), Math.Max(1, S)); Theme.Txt(g, k, Theme.F(12, semibold: true), Theme.Text, b, Theme.H.Center); kx += w + 6 * S; }
                Theme.Txt(g, what, Theme.F(13.5f), Theme.TextMuted, new RectangleF(x + 178 * S, y, Card.Right - 26 * S - x - 178 * S, 34 * S)); y += 36 * S;
            }
            Theme.Txt(g, "Keys that work in a game are on the Keybinds page.", Theme.F(12.5f), Theme.TextDim, new RectangleF(x, Card.Bottom - 60 * S, Card.Width - 180 * S, 40 * S));
        }
    }
}
