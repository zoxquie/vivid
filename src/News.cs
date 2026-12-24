using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace Vivid
{
    public sealed class NewsSettings { public bool OnHome { get; set; } = true; public bool OnlyPatches { get; set; } }

    /// <summary>One post by a game's makers.</summary>
    public sealed class NewsItem
    {
        public string App { get; set; } = ""; public string Game { get; set; } = ""; public string Id { get; set; } = ""; public string Title { get; set; } = ""; public string Url { get; set; } = ""; public string Text { get; set; } = "";
        /// <summary>Seconds since 1970, UTC.</summary>
        public long At { get; set; } public bool Patch { get; set; }
        [ScriptIgnore] public DateTime When => new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(At).ToLocalTime();
    }

    /// <summary>What the makers of your Steam games wrote lately, from Steam's public news list. It's asked per game; nothing about you goes along.</summary>
    public static class GameNews
    {
        public const int PerGame = 6, Games = 15;
        public static string Address(string app) => "https://api.steampowered.com/ISteamNews/GetNewsForApp/v2/?appid=" + app + "&count=" + PerGame + "&feeds=steam_community_announcements";
        public static string AppOf(FoundGame g) { var m = Regex.Match(g?.Launch ?? "", @"^steam://rungameid/(\d{1,9})$"); return m.Success ? m.Groups[1].Value : ""; }

        public static List<NewsItem> Read(string json, string app, string game)
        {
            var l = new List<NewsItem>(); var root = new JavaScriptSerializer { MaxJsonLength = 8 << 20 }.DeserializeObject(json) as Dictionary<string, object>; if (root == null || !root.TryGetValue("appnews", out var a) || !(a is Dictionary<string, object> n) || !n.TryGetValue("newsitems", out var i) || !(i is object[] items)) return l;
            foreach (var x in items.OfType<Dictionary<string, object>>())
            {
                string S(string k) => x.TryGetValue(k, out var v) && v != null ? Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture) : ""; long.TryParse(S("date"), out long at); string title = Plain(S("title")), text = Words_(S("contents")), url = S("url"); if (title.Length == 0 || at <= 0) continue; var tags = x.TryGetValue("tags", out var t) && t is object[] ts ? ts.OfType<string>().ToList() : new List<string>();
                bool patch = tags.Contains("patchnotes") || Regex.IsMatch(title, @"\b(patch|hotfix|update|changelog|release notes|bug ?fix(es)?|v?\d+\.\d+(\.\d+)?)\b", RegexOptions.IgnoreCase); l.Add(new NewsItem { App = app, Game = game, Id = S("gid"), Title = title.Length > 140 ? title.Substring(0, 140) + "…" : title, Url = Regex.IsMatch(url, @"^https?://([a-z0-9-]+\.)*(steampowered|steamcommunity)\.com/", RegexOptions.IgnoreCase) ? Regex.Replace(url, "^http:", "https:") : "https://store.steampowered.com/news/app/" + app, Text = text.Length > 20000 ? text.Substring(0, 20000) + "…" : text, At = at, Patch = patch });
            }
            return l;
        }
        static string Plain(string s) => Regex.Replace(WebUtility.HtmlDecode(s ?? ""), @"[\p{C}\s]+", " ").Trim();

        /// <summary>Steam's marks and web page code made into plain lines: "# " starts a heading, "• " a point.</summary>
        public static string Words_(string s)
        {
            const RegexOptions I = RegexOptions.IgnoreCase; s = (s ?? "").Replace("\r", "").Replace(@"\[", "\u0001").Replace(@"\]", "\u0002"); s = Regex.Replace(s, @"\{STEAM_CLAN_[A-Z_]*IMAGE\}\S*|\[(img|video|previewyoutube|youtube|carousel|quote_header)[^\]]*\].*?\[/\1\]|\[(img|video|previewyoutube)[^\]]*/?\]|<(script|style)[^>]*>.*?</\3>|<img[^>]*>", "", I | RegexOptions.Singleline);
            s = Regex.Replace(s, @"\[h[1-6][^\]]*\]|<h[1-6][^>]*>", "\n# ", I); s = Regex.Replace(s, @"\[/h[1-6]\]|</h[1-6]>", "\n", I); s = Regex.Replace(s, @"\[\*\]\s*|<li[^>]*>\s*", "\n• ", I); s = Regex.Replace(s, @"\[/?(list|olist|p|hr|quote|table|tr|code)[^\]]*\]|</?(p|div|ul|ol|br|hr|tr|table|blockquote)[^>]*/?>", "\n", I); s = Regex.Replace(s, @"\[/?[a-z*]+(=[^\]]*|\s[^\]]*)?\]|</?[a-z][^>]*>", "", I);
            s = WebUtility.HtmlDecode(s).Replace('\u0001', '[').Replace('\u0002', ']'); var l = s.Split('\n').Select(x => Regex.Replace(x, @"[\p{C}\s]+", " ").Trim()).Select(x => Regex.Replace(x, @"^•\s*[-•*]\s*", "• ")).Where(x => x.Length > 0 && x != "#" && x != "•").Select(x => Regex.IsMatch(x, @"^[-*–]\s+\S") ? "• " + x.Substring(1).Trim() : x).ToList(); return string.Join("\n", l);
        }

        // ---------------- fetching ----------------

        static List<NewsItem> all; static DateTime at; static volatile bool looking; static bool demo; public static bool Failed; static string Place => Path.Combine(Storage.Folder, "news.json");
        public static List<NewsItem> All => all; public static bool Looking => looking;
        public static void Demo(List<NewsItem> l) { all = l; demo = true; }
        static readonly Dictionary<string, long> played = new Dictionary<string, long>();
        /// <summary>It came out after you last played.</summary>
        public static bool New(NewsItem n) => played.TryGetValue(n.App, out long t) && t > 0 && n.At > t; public static void DemoPlayed(string app, long t) => played[app] = t;

        /// <summary>The installed Steam games you played last. Asked again after three hours, or when you press the button.</summary>
        public static void Look(List<ShelfGame> shelf, Action done, bool now = false)
        {
            if (demo || looking || shelf == null || !Native.IsWindows) return; if (!now && all != null && (DateTime.UtcNow - at).TotalHours < 3) return;
            var games = shelf.Select(g => (app: AppOf(g.Game), name: g.Game.Name, last: g.Last)).Where(g => g.app.Length > 0).OrderByDescending(g => g.last).Take(Games).ToList(); foreach (var g in games) played[g.app] = g.last == default ? 0 : (long)(DateTime.SpecifyKind(g.last, DateTimeKind.Utc) - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds; looking = true; bool first = all == null;
            BoostPage.Work(() =>
            {
                List<NewsItem> kept = null; long made = 0; try { if (first && File.Exists(Place)) { var k = new JavaScriptSerializer { MaxJsonLength = 16 << 20 }.Deserialize<Kept>(File.ReadAllText(Place, Encoding.UTF8)); kept = k?.Items?.Where(x => x != null && x.Title != null && x.App != null).ToList(); made = k?.At ?? 0; } } catch { }
                long clock = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds; if (kept != null && !now && clock - made < 3 * 3600 && clock >= made && games.All(g => kept.Any(k => k.App == g.app) || clock - made < 3600)) return () => { looking = false; all = Order(kept, games.Select(g => g.app)); at = DateTime.UtcNow.AddSeconds(made - clock); done(); };
                var l = new List<NewsItem>(); int bad = 0; foreach (var g in games) { try { l.AddRange(Read(Get(Address(g.app)), g.app, g.name)); } catch (Exception ex) { bad++; if (bad == 1) Program.Log(ex, quiet: true); if (bad >= 3 && l.Count == 0) break; } System.Threading.Thread.Sleep(120); }
                bool failed = games.Count > 0 && l.Count == 0 && bad > 0; if (!failed) try { File.WriteAllText(Place, new JavaScriptSerializer { MaxJsonLength = 16 << 20 }.Serialize(new Kept { At = clock, Items = l }), new UTF8Encoding(false)); } catch { }
                return () => { looking = false; Failed = failed; at = DateTime.UtcNow; all = failed && (kept ?? all) != null ? kept ?? all : Order(l, null); done(); };
            });
        }
        /// <summary>For the self-test: how many posts Steam has for one game.</summary>
        public static int Try() { try { return Read(Get(Address(GameLauncher.RustId)), GameLauncher.RustId, "Rust").Count; } catch (Exception ex) { Program.Log(ex, quiet: true); return 0; } }
        public sealed class Kept { public long At { get; set; } public List<NewsItem> Items { get; set; } }
        static List<NewsItem> Order(IEnumerable<NewsItem> l, IEnumerable<string> only) { var o = only?.ToList(); return l.Where(x => o == null || o.Contains(x.App)).OrderByDescending(x => x.At).ToList(); }
        static string Get(string url) { var q = (HttpWebRequest)WebRequest.Create(url); q.UserAgent = "Batware/" + AppInfo.Version; q.Timeout = q.ReadWriteTimeout = 12000; q.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate; using (var r = q.GetResponse()) using (var s = new StreamReader(r.GetResponseStream(), Encoding.UTF8)) { var b = new char[4 << 20]; int n = 0, k; while (n < b.Length && (k = s.Read(b, n, b.Length - n)) > 0) n += k; return new string(b, 0, n); } }
    }

    /// <summary>News of your games, readable right here.</summary>
    public sealed class NewsPage : FlowPage
    {
        static string app = ""; NewsItem sel; int show = 12; static NewsSettings T => Ctl.Settings.Notes;
        public NewsPage() { Title = "Patch notes"; Subtitle = "What the makers of your Steam games changed lately, and what's new since you last played."; Split = 0.42f; }
        void Again() { if (Ui.Form != null && !Ui.Form.IsDisposed && Ui.Form.Current == PageId.News) Rebuild(); }
        public static void Open(NewsItem n) { app = ""; Ui.Form.ShowPage(PageId.News); if (Ui.Form.CurrentPage is NewsPage p) { p.sel = n; p.Rebuild(); } }
        bool away = true; public override void Paint(Graphics g) { if (away) { away = false; Ask(false); } base.Paint(g); } public override void Left() => away = true;
        void Ask(bool now) { if (LibraryPage.Games == null) LibraryPage.Read(() => { GameNews.Look(LibraryPage.Games, Again, now); Again(); }); else GameNews.Look(LibraryPage.Games, Again, now); }

        sealed class NewsRow : Row
        {
            public NewsItem N; public Func<bool> On; public Action Pick; readonly bool fresh; public NewsRow(NewsItem n) { N = n; fresh = GameNews.New(n); H = 62; } public override bool Interactive => true; public override void Click() => Pick(); public override void Layout(RectangleF r) => Bounds = r;
            protected override void PaintSelf(Graphics g)
            {
                float t = Anim.To(this, "on", On() ? 1 : 0, 14f), h = HoverT; var r = RectangleF.Inflate(Bounds, 10 * S, -3 * S); if (t + h > 0) Theme.FillRound(g, r, 11 * S, Theme.WithAlpha(Theme.Accent, (int)(14 * h * (1 - t) + 44 * t))); float w = Bounds.Width - 8 * S; if (fresh) { using (var b = new SolidBrush(Theme.Green)) g.FillEllipse(b, Bounds.Right - 12 * S, Bounds.Y + 17 * S, 8 * S, 8 * S); w -= 18 * S; }
                Theme.Txt(g, N.Title, Theme.F(13.5f, semibold: true), Theme.Text, new RectangleF(Bounds.X + 4 * S, Bounds.Y + 11 * S, w, 20 * S)); Theme.Txt(g, N.Game + "  ·  " + HistoryPage.Day(N.When).Split(',')[0] + (N.Patch ? "" : "  ·  news"), Theme.F(12), Theme.TextMuted, new RectangleF(Bounds.X + 4 * S, Bounds.Y + 32 * S, w, 18 * S));
            }
        }
        /// <summary>The whole post as headings, points and paragraphs.</summary>
        sealed class Article : Row
        {
            readonly string[] lines; public Article(string text) { lines = text.Split('\n').Take(400).ToArray(); }
            static (Font f, float x, float above) Style(string l) => l.StartsWith("# ") ? (Theme.F(15.5f, semibold: true), 0, 14 * S) : l.StartsWith("• ") ? (Theme.F(13.5f), 16 * S, 4 * S) : (Theme.F(13.5f), 0, 8 * S); static string Of(string l) => l.StartsWith("# ") || l.StartsWith("• ") ? l.Substring(2) : l;
            public override float Measure(float w) { float h = 6 * S; foreach (var l in lines) { var (f, x, a) = Style(l); h += a + Theme.Measure(Of(l), f, w - x).Height; } H = (h + 12 * S) / S; return H * S; }
            public override void Layout(RectangleF r) => Bounds = r;
            protected override void PaintSelf(Graphics g)
            {
                float y = Bounds.Y + 6 * S; var see = g.VisibleClipBounds; foreach (var l in lines) { var (f, x, a) = Style(l); y += a; float h = Theme.Measure(Of(l), f, Bounds.Width - x).Height; if (y + h > see.Top && y < see.Bottom) { if (x > 0) using (var b = new SolidBrush(Theme.Accent)) g.FillEllipse(b, Bounds.X + 3 * S, y + 7 * S, 4 * S, 4 * S); Theme.Txt(g, Of(l), f, x > 0 || a < 10 * S ? Theme.Mix(Theme.TextMuted, Theme.Text, .55f) : Theme.Text, new RectangleF(Bounds.X + x, y, Bounds.Width - x, h + 2 * S), Theme.H.Left, false, true); } y += h; }
            }
        }

        protected override void BuildCards()
        {
            var all = GameNews.All; if (all == null || all.Count == 0)
            {
                bool wait = all == null && !GameNews.Failed; var none = Card(0, "Your games", wait ? "Looking…" : GameNews.Failed ? "Steam didn't answer" : "Nothing yet", Icons.List, Theme.Accent); none.AddRow(new ControlRow(wait ? "One moment" : GameNews.Failed ? "Check your internet" : "For games from Steam", () => wait ? "Asking Steam about the games you played last." : GameNews.Failed ? "Then try again." : "Only Steam has a list of news that apps may read. Games from other stores aren't in here.", wait ? (Widget)new Label() : new Button { Text = "Try again", Style = BtnStyle.Secondary, OnClick = () => Ask(true) }, wait ? 1 : 100, wait ? 1 : 36)); return;
            }
            var games = all.GroupBy(n => n.App).Select(g => (app: g.Key, name: g.First().Game)).ToList(); if (games.All(g => g.app != app)) app = ""; var l = all.Where(n => (app.Length == 0 || n.App == app) && (!T.OnlyPatches || n.Patch)).ToList(); if (sel == null || !l.Any(n => n.Id == sel.Id)) sel = l.FirstOrDefault(); int fresh = all.Count(GameNews.New);
            var left = Card(0, "Your games", fresh == 0 ? "The latest" : fresh == 1 ? "1 since you last played" : fresh + " since you last played", Icons.List, Theme.Green); left.AddRow(new ControlRow("From", null, Picker(() => app.Length == 0 ? "All your games" : games.First(g => g.app == app).name, () => new (string, bool, Action)[] { ("All your games", app.Length == 0, () => { app = ""; Rebuild(); }) }.Concat(games.Select(g => (g.name, g.app == app, (Action)(() => { app = g.app; sel = null; Rebuild(); }))))), 210, 38));
            left.AddRow(SwitchRow("Only updates", () => "Leaves out sales and events.", () => T.OnlyPatches, v => { T.OnlyPatches = v; Ctl.SaveSoon(); Rebuild(); }));
            foreach (var n in l.Take(show)) { var x = n; left.AddRow(new NewsRow(x) { On = () => sel?.Id == x.Id, Pick = () => { if (sel?.Id == x.Id) return; Ui.Form.Blend(); sel = x; Rebuild(); } }); } if (l.Count > show) left.AddRow(new ControlRow(l.Count - show + " older", null, new Button { Text = "Show more", Style = BtnStyle.Ghost, OnClick = () => { show += 15; Rebuild(); } }, 110, 34));
            left.AddRow(SwitchRow("Newest ones on Home", null, () => T.OnHome, v => { T.OnHome = v; Ctl.SaveSoon(); })); left.FooterNote = () => "From Steam's public news, for the " + GameNews.Games + " games you played last. Steam is asked per game; nothing about you goes along.";
            if (sel == null) { var e = Card(1, "Updates", "Nothing in this list", Icons.Info, Theme.Accent); e.AddRow(new ControlRow("Switch \"Only updates\" off", () => "Then the other news shows too.", new Label(), 1, 1)); return; }
            var s = sel; var read = Card(1, s.Game + ", " + s.When.ToString("MMMM d", System.Globalization.CultureInfo.InvariantCulture), Short(s.Title, 62), Icons.Pencil, s.Patch ? Theme.Green : Theme.Blue); read.AddRow(new ControlRow(GameNews.New(s) ? "Came out after you last played" : s.Patch ? "An update" : "News", null, new Button { Text = "Open on Steam", Icon = Icons.Link, IconSize = 14, Style = BtnStyle.Secondary, OnClick = () => BoostPage.OpenSettings(s.Url) }, 150, 36)); read.AddRow(new Article(s.Text.Length > 0 ? s.Text : "This one only has pictures or a video. Open it on Steam to see them."));
        }
        static string Short(string s, int n) => s.Length <= n ? s : s.Substring(0, n - 1).TrimEnd() + "…";
    }
}
