using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace Vivid
{
    public sealed class SearchRow : Row
    {
        public readonly SearchBox Box;
        public SearchRow(SearchBox b) { Box = Add(b); H = 58; }
        public override void Layout(RectangleF r) { Bounds = r; Box.Bounds = new RectangleF(r.X, r.Y + 8 * S, r.Width, 42 * S); }
    }

    // ================================================================== sharing

    /// <summary>Tick what goes into the code.</summary>
    public sealed class ShareDialog : Dialog
    {
        static AppController Ctl => Ui.Form.Ctl;
        readonly List<(string name, Func<string> desc, Action<Pack> add, bool on)> parts = new List<(string, Func<string>, Action<Pack>, bool)>();
        readonly List<bool> on = new List<bool>(); readonly List<ControlRow> rows = new List<ControlRow>();
        Label lt, lm; Button copy, save, cancel;

        public ShareDialog()
        {
            var s = Ctl.Settings;
            void P(string n, Func<string> d, Action<Pack> a, bool def) { parts.Add((n, d, a, def)); on.Add(def); }
            var game = s.Setups.FirstOrDefault(g => !g.Empty && g.Program == Ctl.Runs.Running) ?? s.Setups.FirstOrDefault(g => !g.Empty && GameLauncher.IsRust(g.Program)) ?? s.Setups.FirstOrDefault(g => !g.Empty);
            // first, so its filter and crosshair are number 0
            if (game != null) P(GameWatch.Pretty(game.Program) + " setup", () => GamesPage.Summary(Ctl, game), p => { var q = Pack.ForGame(Ctl, game); p.Game = q.Game; p.Filters.AddRange(q.Filters); p.Crosshairs.AddRange(q.Crosshairs); }, true);
            P("Filter on screen", () => Ctl.Selected.Name, p => { if (!p.Filters.Any(x => x.Name == Pack.Copy(Ctl, Ctl.Selected).Name)) p.Filters.Add(Pack.Copy(Ctl, Ctl.Selected)); }, true);
            if (s.UserProfiles.Count > 0) P("All my filters", () => s.UserProfiles.Count == 1 ? "1 filter" : s.UserProfiles.Count + " filters", p => { foreach (var f in s.UserProfiles) if (!p.Filters.Any(x => x.Name == f.Name)) p.Filters.Add(Pack.Copy(Ctl, f)); }, false);
            if (s.Crosshair.Picked) P("Crosshair in use", () => s.Crosshair.Name, p => { if (!p.Crosshairs.Any(x => x.Data == s.Crosshair.Data)) p.Crosshairs.Add(new Pack.Cross { Name = s.Crosshair.Name, Data = s.Crosshair.Data }); }, true);
            if (Ctl.Cross.Made.Any()) P("Crosshairs I made", () => Ctl.Cross.Made.Count() + " in total", p => { foreach (var c in Ctl.Cross.Made) if (!p.Crosshairs.Any(x => x.Data == c.Data)) p.Crosshairs.Add(new Pack.Cross { Name = c.Name, Data = c.Data }); }, false);
            P("Stats overlay", () => "Its look and what it shows", p => p.Stats = s.Stats, false);
            P("App theme", () => "Colors, corners and font", p => p.Look = s.Look.Clone(), false);
            Hh = 172 + parts.Count * 56;
        }

        Pack Make()
        {
            var p = new Pack { Name = "Setup" };
            for (int i = 0; i < parts.Count; i++) if (on[i]) parts[i].add(p);
            return p;
        }

        public override void Build()
        {
            Children.Clear(); rows.Clear();
            lt = Add(new Label { Text = "Share your setup", Font = Theme.F(18, semibold: true) });
            lm = Add(new Label { Text = "Pick what goes in the code.", Font = Theme.F(13), Color = Theme.TextMuted });
            for (int i = 0; i < parts.Count; i++) { int k = i; rows.Add(Add(new ControlRow(parts[i].name, parts[i].desc, new Toggle { Get = () => on[k], Set = v => { on[k] = v; Ui.Invalidate(); } }, 44, 24))); }
            cancel = Add(new Button { Text = "Cancel", Style = BtnStyle.Ghost, OnClick = () => Ui.Form.CloseDialog() });
            save = Add(new Button { Text = "Save file…", Style = BtnStyle.Secondary, EnabledWhen = () => on.Any(x => x), OnClick = () => { var p = Make(); Ui.Form.CloseDialog(); Ui.Form.SavePack(p); } });
            copy = Add(new Button { Text = "Copy code", Style = BtnStyle.Primary, EnabledWhen = () => on.Any(x => x), OnClick = Accept });
        }
        public override void Accept() { if (!on.Any(x => x)) return; var p = Make(); Ui.Form.CloseDialog(); Ui.Form.CopyPack(p); }

        public override void Layout(RectangleF full)
        {
            base.Layout(full);
            float p = 26 * S, y = Card.Y + 22 * S;
            lt.Bounds = new RectangleF(Card.X + p, y, Card.Width - 2 * p, 28 * S);
            lm.Bounds = new RectangleF(Card.X + p, y + 30 * S, Card.Width - 2 * p, 22 * S);
            y += 58 * S;
            foreach (var r in rows) { r.Layout(new RectangleF(Card.X + p, y, Card.Width - 2 * p, 54 * S)); y += 56 * S; }
            float bh = 40 * S, by = Card.Bottom - p + 4 * S - bh;
            copy.Bounds = new RectangleF(Card.Right - p - 116 * S, by, 116 * S, bh);
            save.Bounds = new RectangleF(copy.Bounds.X - 10 * S - 110 * S, by, 110 * S, bh);
            cancel.Bounds = new RectangleF(save.Bounds.X - 6 * S - 84 * S, by, 84 * S, bh);
        }
    }
}
