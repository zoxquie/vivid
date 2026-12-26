using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;

namespace Vivid
{
    /// <summary>Everything that's installed, with its cover, how long you played it and a Play button.</summary>
    public sealed class LibraryPage : FlowPage
    {
        static ShelfSettings T => Ctl.Settings.Shelf;
        static List<ShelfGame> games; static int job; static bool demo;
        readonly SearchBox box = new SearchBox { Placeholder = "Find a game" }; bool hidden; string running = "";

        public LibraryPage() { Title = "Library"; Subtitle = "Everything that's installed, from every store, and the games you added. Right-click one for more."; Covers.Family = Theme.F(14).Name; box.Changed = () => { Rebuild(); }; }

        /// <summary>Looks at the stores, then puts Steam's notes and your sessions next to them, away from the window's thread.</summary>
        void Read() => Read(Again_);
        bool building; void Again_() { if (!building && Ui.Form.Current == PageId.Library) Rebuild(); }
        void Gather() => Gather(Again_);
        /// <summary>The games, last played first. Null while nobody looked yet.</summary>
        public static List<ShelfGame> Games => games == null ? null : ShelfGame.Sorted(games.Where(x => !T.Hidden.Contains(x.Key)), 0);
        /// <summary>The one to go on with: what's running, otherwise what you played last.</summary>
        public static ShelfGame Latest => games?.FirstOrDefault(Running) ?? games?.Where(x => x.Last != default && !T.Hidden.Contains(x.Key)).OrderByDescending(x => x.Last).FirstOrDefault();
        public static void Read(Action done)
        {
            if (demo) return; Library.Look(() => { if (Ui.Form != null && !Ui.Form.IsDisposed) Gather(done); });
            if (Library.Everything != null && (games == null || gathered != Mine())) Gather(done);
        }
        /// <summary>Your list as it was when the library was put together: a new game shows up right away.</summary>
        static string gathered = ""; static string Mine() => string.Join("|", Ctl.Settings.Games) + "|" + Ctl.Settings.Setups.Count(x => x.Path.Length > 0);
        static void Gather(Action done)
        {
            if (Library.Everything == null || demo) return; var found = Library.WithYours(Library.Everything, Ctl.Settings); gathered = Mine(); int my = ++job; var sessions = Ctl.History.All.ToList();
            BoostPage.Work(() => { List<ShelfGame> l = null; try { string steam = Library.SteamPlace(); l = ShelfGame.Make(found.Where(g => g.Store != Library.Yours || File.Exists(g.Path)), steam, steam.Length > 0 ? SteamNotes.Of(steam) : new Dictionary<string, PlayTime>(), sessions); } catch (Exception ex) { Program.Log(ex, quiet: true); } return () => { if (my != job || l == null) return; games = l; done(); }; });
        }
        public static void Demo(List<ShelfGame> l) { demo = l != null; games = l; }

        public static bool Running(ShelfGame x) => x.Game.Program.Length > 0 && string.Equals(Ctl.Runs.Running, x.Game.Program, StringComparison.OrdinalIgnoreCase);
        public static string About(ShelfGame x)
        {
            if (Running(x)) return "Playing now"; string p = ShelfGame.Played(x.Minutes), s = ShelfGame.Since(x.Last, HomePage.Now);
            int m = T.MarkOf(x.Key); string mark = m > 0 ? ShelfSettings.MarkNames[m] + (p.Length > 0 ? "  ·  " : "") : "";
            return m > 0 ? mark + p : p.Length > 0 && s.Length > 0 ? p + "  ·  " + s : p.Length > 0 ? p : s.Length > 0 ? "Played " + s : x.Game.Store;
        }

        static void Play(ShelfGame x) { if (Start(x.Game)) { x.Last = DateTime.UtcNow; Ui.Invalidate(); } }
        /// <summary>Starts any installed game, with its own setup if it has one.</summary>
        public static bool Start(FoundGame g)
        {
            if (Ctl.Runs.Running.Length > 0) { Ui.Form.ShowToast("Close " + GameWatch.Pretty(Ctl.Runs.Running) + " first"); return false; }
            // with its own setup, so the resolution is right from the start
            if (g.Program.Length > 0 && (GameWatch.Matches(Ctl.Settings.Games, g.Program) || Ctl.Settings.AddGames && !GameWatch.Matches(Ctl.Settings.NotGames, g.Program))) { Ctl.AddGame(g); GamesPage.Play(g.Program); return true; }
            bool ok = GameLauncher.Start(g.Launch.Length > 0 ? g.Launch : g.Path); Ui.Form.ShowToast(ok ? "Starting " + g.Name : "Couldn't start " + g.Name); return ok;
        }

        /// <summary>From anywhere: the games may still have to be looked up.</summary>
        public static void Suggest() { Ui.Form.ShowPage(PageId.Library); void Go() => Ui.Form.OpenDialog(new PickGameDialog()); if (Games != null) Go(); else Read(() => { if (Ui.Form.Current == PageId.Library && Games != null) { (Ui.Form.CurrentPage as LibraryPage)?.Rebuild(); if (!Ui.Form.DialogOpen) Go(); } }); }
        public static void Mark(ShelfGame x, int m) { if (m == 0) T.Marks.Remove(x.Key); else T.Marks[x.Key] = m; Ctl.SaveSoon(); }

        void Menu(ShelfGame x, PointF at) => Menu(x, at, () => { Gather(); if (T.Hidden.Count == 0) hidden = false; Rebuild(); });
        public static void Menu(ShelfGame x, PointF at, Action again)
        {
            var m = Ui.Form.NewMenu(); m.Items.Add("Play", null, (a, b) => Play(x));
            if (x.Game.Program.Length > 0) m.Items.Add("Filter, crosshair and more…", null, (a, b) => { Ctl.AddGame(x.Game); GamesPage.Open(x.Game.Program); Ui.Form.ShowPage(PageId.Games); });
            m.Items.Add(new System.Windows.Forms.ToolStripSeparator());
            { var sub = new System.Windows.Forms.ToolStripMenuItem("Mark as") { ForeColor = m.ForeColor }; for (int i = 1; i < 5; i++) { int n = i; sub.DropDownItems.Add(new System.Windows.Forms.ToolStripMenuItem(ShelfSettings.MarkNames[n], null, (a, b) => { Mark(x, T.MarkOf(x.Key) == n ? 0 : n); again(); }) { Checked = T.MarkOf(x.Key) == n, ForeColor = m.ForeColor }); } m.Items.Add(sub); }
            m.Items.Add("Choose a cover…", null, (a, b) => { string f = Ui.Form.PickPicture("Pick a cover for " + x.Game.Name); if (f == null) return; try { Covers.SetOwn(x.Key, f); x.Cover = Covers.OwnFile(x.Key); Covers.Unload(); again(); } catch { Ui.Form.ShowToast("Could not read that picture"); } });
            if (File.Exists(Covers.OwnFile(x.Key))) m.Items.Add("Back to the usual cover", null, (a, b) => { try { File.Delete(Covers.OwnFile(x.Key)); } catch { } x.Cover = null; Covers.Unload(); again(); });
            string dir = x.Game.Path.Length > 0 ? Path.GetDirectoryName(x.Game.Path) : x.Game.Folder; if (dir.Length > 0) m.Items.Add("Open its folder", null, (a, b) => { try { Process.Start("explorer.exe", "\"" + dir + "\""); } catch { } });
            m.Items.Add(new System.Windows.Forms.ToolStripSeparator()); bool gone = T.Hidden.Contains(x.Key);
            m.Items.Add(gone ? "Show it again" : "Hide from the library", null, (a, b) => { if (gone) T.Hidden.Remove(x.Key); else T.Hidden.Add(x.Key); Ctl.SaveSoon(); again(); });
            Ui.Form.ShowMenu(m, at);
        }

        /// <summary>The game you played last, big, with Steam's banner behind it.</summary>
        sealed class Again : Widget
        {
            readonly ShelfGame x; readonly Button play, more; public Again(LibraryPage p, ShelfGame x)
            {
                this.x = x; play = Add(new Button { TextFn = () => Running(x) ? "Playing" : "Play", Icon = Icons.Play, IconSize = 15, Style = BtnStyle.Primary, EnabledWhen = () => Ctl.Runs.Running.Length == 0, OnClick = () => Play(x) });
                more = Add(new Button { Icon = Icons.More, Style = BtnStyle.Secondary, IconSize = 18, OnClick = () => p.Menu(x, new PointF(more.Bounds.X, more.Bounds.Bottom + 4 * S)) });
            }
            public void Layout(RectangleF r) { Bounds = r; float y = r.Bottom - 64 * S, lx = r.X + 28 * S + 112 * S + 24 * S; play.Bounds = new RectangleF(lx, y, 130 * S, 42 * S); more.Bounds = new RectangleF(play.Bounds.Right + 8 * S, y, 42 * S, 42 * S); }
            protected override void PaintSelf(Graphics g)
            {
                var r = Bounds; int w = Math.Max(1, (int)r.Width), h = Math.Max(1, (int)r.Height); Theme.FillRound(g, r, 20 * S, Theme.Surface); var st = g.Save(); using (var clip = Theme.Round(r, 20 * S)) g.SetClip(clip, CombineMode.Intersect);
                var wide = Covers.Get("wide|" + x.Key + "|" + w + "x" + h, () => Covers.Banner(x, w, h)); if (wide != null) g.DrawImage(wide, r.X, r.Y, w, h);
                using (var b = Theme.Gradient(r, Theme.WithAlpha(Theme.Bg, 235), Theme.WithAlpha(Theme.Bg, 40), 0)) g.FillRectangle(b, r); g.Restore(st); Theme.StrokeRound(g, r, 20 * S, Theme.White(26), Math.Max(1, S));
                var c = new RectangleF(r.X + 28 * S, r.Y + (r.Height - 168 * S) / 2, 112 * S, 168 * S); Picture(g, x, c, 10 * S); float tx = c.Right + 24 * S, tw = r.Width * .62f;
                Theme.Txt(g, Running(x) ? "PLAYING NOW" : "JUMP BACK IN", Theme.F(11, semibold: true), Running(x) ? Theme.Green : Theme.AccentLight, new RectangleF(tx, r.Y + 30 * S, tw, 16 * S)); Theme.Txt(g, x.Game.Name, Theme.F(28, semibold: true), Theme.Text, new RectangleF(tx, r.Y + 47 * S, tw, 38 * S));
                string p = ShelfGame.Played(x.Minutes), s = ShelfGame.Since(x.Last, HomePage.Now); Theme.Txt(g, p.Length > 0 && s.Length > 0 ? p + "  ·  last played " + s : p.Length > 0 ? p + " played" : s.Length > 0 ? "Last played " + s : "Not played yet", Theme.F(13.5f), Theme.TextMuted, new RectangleF(tx, r.Y + 86 * S, tw, 20 * S));
            }
        }

        internal static void Picture(Graphics g, ShelfGame x, RectangleF r, float radius)
        {
            int w = Math.Max(1, (int)Math.Round(r.Width)), h = Math.Max(1, (int)Math.Round(r.Height)); var b = Covers.Get(x.Key + "|" + w + "x" + h, () => Covers.Tile(x, w, h, radius));
            if (b != null) g.DrawImage(b, (int)Math.Round(r.X), (int)Math.Round(r.Y), w, h); else Theme.FillRound(g, r, radius, Theme.Surface2);
        }

        internal sealed class Tile : Widget
        {
            readonly Action<PointF> menu; readonly ShelfGame x; public Tile(ShelfGame x, Action<PointF> menu) { this.menu = menu; this.x = x; }
            public override bool Interactive => true; public override void Click() => Play(x); public override void RightClick(PointF p) => menu(p); public override string Tooltip => "Play " + x.Game.Name;
            protected override void PaintSelf(Graphics g)
            {
                float t = HoverT, lift = 4 * S * t; var r = Bounds; var pic = new RectangleF(r.X, r.Y - lift, r.Width, r.Height - 46 * S); bool on = Running(x);
                if (t > 0) Theme.Glow(g, pic, 12 * S, Theme.Accent, 12 * S, (int)(70 * t)); Picture(g, x, pic, 12 * S); if (t > 0) Theme.FillRound(g, pic, 12 * S, Theme.Black((int)(105 * t)));
                Theme.StrokeRound(g, pic, 12 * S, on ? Theme.Green : Theme.Mix(Theme.White(30), Theme.Accent, t), Math.Max(1, (on ? 2 : 1) * S));
                if (t > 0) { float d = 54 * S * (.8f + .2f * t), cx = pic.X + pic.Width / 2, cy = pic.Y + pic.Height / 2; using (var b = new SolidBrush(Theme.WithAlpha(Theme.Accent, (int)(245 * t)))) g.FillEllipse(b, cx - d / 2, cy - d / 2, d, d); float s = d * .46f; using (var b = new SolidBrush(Theme.WithAlpha(Theme.OnAccent, (int)(255 * t)))) g.FillPolygon(b, new[] { new PointF(cx - s * .34f, cy - s * .5f), new PointF(cx + s * .56f, cy), new PointF(cx - s * .34f, cy + s * .5f) }); }
                Theme.Txt(g, x.Game.Name, Theme.F(13.5f, semibold: true), Theme.Text, new RectangleF(r.X + 2 * S, r.Bottom - 40 * S, r.Width - 4 * S, 20 * S)); Theme.Txt(g, About(x), Theme.F(12), on ? Theme.Green : Theme.TextMuted, new RectangleF(r.X + 2 * S, r.Bottom - 21 * S, r.Width - 4 * S, 18 * S));
            }
        }

        /// <summary>The whole page: the last game, the search and sort line, and the covers.</summary>
        sealed class All : Widget
        {
            readonly Again again; readonly List<Tile> tiles = new List<Tile>(); readonly SearchBox box; readonly Segmented sort; readonly Button size, hide, pick, only; readonly string note; readonly bool empty;
            public All(LibraryPage p, List<ShelfGame> l, ShelfGame last, int gone, string note, bool empty)
            {
                this.note = note; this.empty = empty; if (last != null) again = Add(new Again(p, last)); box = Add(p.box); sort = Add(new Segmented { Options = new[] { "Last played", "Most played", "Name" }, Get = () => T.Sort, Set = i => { T.Sort = i; Ctl.SaveSoon(); p.Rebuild(); } });
                size = Add(new Button { Icon = Icons.Layout, IconSize = 16, Style = BtnStyle.Secondary, Radius = 10, Hint = "Cover size", OnClick = () => { T.Size = (T.Size + 1) % 3; Covers.Unload(); Ctl.SaveSoon(); p.Rebuild(); } });
                hide = Add(new Button { Text = p.hidden ? "Done" : gone + " hidden", Style = BtnStyle.Link, OnClick = () => { p.hidden = !p.hidden; p.Rebuild(); } }); hide.Visible = gone > 0;
                pick = Add(new Button { Text = "What should I play?", Icon = Icons.Dice, IconSize = 16, Style = BtnStyle.Secondary, Radius = 10, EnabledWhen = () => LibraryPage.Games?.Count > 0, OnClick = () => Ui.Form.OpenDialog(new PickGameDialog()) });
                only = Add(Picker(() => T.Only == 0 ? "All games" : ShelfSettings.MarkNames[T.Only], () => new[] { ("All games", T.Only == 0, (Action)(() => { T.Only = 0; Ctl.SaveSoon(); p.Rebuild(); })), ("-", false, null) }.Concat(Enumerable.Range(1, 4).Select(i => (ShelfSettings.MarkNames[i], T.Only == i, (Action)(() => { T.Only = i; Ctl.SaveSoon(); p.Rebuild(); })))))); only.Style = BtnStyle.Link; foreach (var x in l) { var y = x; tiles.Add(Add(new Tile(y, at => p.Menu(y, at)))); };
            }
            float Top => again == null ? 0 : 236 * S; static float Want => new[] { 126, 158, 204 }[T.Size] * S; const float Gap = 18;
            static int Cols(float w) => Math.Max(2, (int)Math.Round((w + Gap * S) / (Want + Gap * S))); static float Wide(float w) => (w - Gap * S * (Cols(w) - 1)) / Cols(w); static float Tall(float w) => Wide(w) * 1.5f + 46 * S;
            public float Measure(float w) => Top + 78 * S + (empty ? 150 * S : (tiles.Count + Cols(w) - 1) / Cols(w) * (Tall(w) + Gap * S));
            public void Layout(RectangleF r)
            {
                Bounds = r; again?.Layout(new RectangleF(r.X, r.Y, r.Width, 218 * S)); float y = r.Y + Top, x = r.Right; size.Bounds = new RectangleF(x - 40 * S, y, 40 * S, 40 * S); x -= 50 * S; sort.Bounds = new RectangleF(x - 300 * S, y + 1 * S, 300 * S, 38 * S); x -= 310 * S;
                float left = x - r.X, pw = left > 420 * S ? 196 * S : 44 * S; pick.Text = pw > 60 * S ? "What should I play?" : ""; pick.Hint = pw > 60 * S ? null : "What should I play?"; pick.Bounds = new RectangleF(r.X + Math.Min(300 * S, left - pw - 10 * S) + 10 * S, y, pw, 40 * S);
                box.Bounds = new RectangleF(r.X, y, Math.Min(300 * S, left - pw - 10 * S), 40 * S); only.Bounds = new RectangleF(r.Right - 140 * S, y + 44 * S, 140 * S, 26 * S); hide.Bounds = new RectangleF(only.Bounds.X - 96 * S, y + 46 * S, 92 * S, 22 * S); float w = Wide(r.Width), h = Tall(r.Width); int c = Cols(r.Width); y += 78 * S; for (int i = 0; i < tiles.Count; i++) tiles[i].Bounds = new RectangleF(r.X + i % c * (w + Gap * S), y + i / c * (h + Gap * S), w, h);
            }
            protected override void PaintSelf(Graphics g)
            {
                float y = Bounds.Y + Top; Theme.Txt(g, note, Theme.F(12.5f), Theme.TextMuted, new RectangleF(Bounds.X + 2 * S, y + 48 * S, Bounds.Width - 250 * S, 20 * S)); if (!empty) return;
                var r = new RectangleF(Bounds.X, y + 78 * S, Bounds.Width, 140 * S); Theme.Card(g, r, 18); bool looking = games == null; Theme.Txt(g, looking ? "Looking for your games…" : box.Text.Length > 0 ? "Nothing called \"" + box.Text + "\"" : T.Only > 0 ? "No games marked \"" + ShelfSettings.MarkNames[T.Only] + "\"" : "No games found", Theme.F(17, semibold: true), Theme.Text, new RectangleF(r.X, r.Y + 42 * S, r.Width, 26 * S), Theme.H.Center);
                Theme.Txt(g, looking ? "Steam, Epic, GOG, Ubisoft, Riot and Roblox." : box.Text.Length > 0 ? "Only installed games are here." : T.Only > 0 ? "Right-click a game to mark it." : "Install one from Steam, Epic, GOG, Ubisoft, Riot or Roblox and it shows up.", Theme.F(13), Theme.TextMuted, new RectangleF(r.X, r.Y + 70 * S, r.Width, 22 * S), Theme.H.Center);
            }
        }

        protected override void BuildCards()
        {
            building = true; Read(); building = false; running = Ctl.Runs.Running; var all = games ?? new List<ShelfGame>(); int gone = all.Count(x => T.Hidden.Contains(x.Key)); if (gone == 0) hidden = false; string find = box.Text.Trim();
            var seen = all.Where(x => T.Hidden.Contains(x.Key) == hidden && (hidden || T.Only == 0 || T.MarkOf(x.Key) == T.Only) && x.Game.Name.IndexOf(find, StringComparison.CurrentCultureIgnoreCase) >= 0).ToList(); var l = ShelfGame.Sorted(seen, T.Sort);
            var last = find.Length > 0 || hidden ? null : all.FirstOrDefault(Running) ?? all.Where(x => x.Last != default && !T.Hidden.Contains(x.Key)).OrderByDescending(x => x.Last).FirstOrDefault(); int hours = all.Sum(x => x.Minutes) / 60;
            string note = all.Count == 0 ? "" : hidden ? "Games you hid. Right-click one to bring it back." : (l.Count == 1 ? "1 game" : l.Count + " games") + (find.Length == 0 && hours > 0 ? "  ·  " + hours.ToString("N0", System.Globalization.CultureInfo.InvariantCulture) + " hours played" : "");
            var w = SetTop(new All(this, l, last, gone, note, l.Count == 0), x => 0, null); TopHeight = w.Measure; TopLayout = w.Layout;
        }

        public override void Refreshed() { if (running != Ctl.Runs.Running) { if (Ctl.Runs.Running.Length == 0) Gather(); Rebuild(); } }
        bool away; public override void Left() { if (away) return; away = true; Covers.Unload(); }
        public override void Paint(Graphics g) { if (away) { away = false; Read(); Gather(); } base.Paint(g); }
        public override void Release() { job++; Covers.Unload(); }
    }
}
