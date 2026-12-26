using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace Vivid
{
    public sealed class DiscordSettings
    {
        public bool On { get; set; }
        /// <summary>The number Discord gives an app. Only a name tag: it's no password and gives no access to anything.</summary>
        public string AppId { get; set; } = "";
        public bool Fps { get; set; } = true; public bool Filter { get; set; } = true; public bool Time { get; set; } = true;
        /// <summary>A button under the status that opens the download page.</summary>
        public bool Link { get; set; } = true;
        /// <summary>Games nobody has to know about.</summary>
        public List<string> Hide { get; set; } = new List<string>();
        public static bool IsId(string s) => Regex.IsMatch(s ?? "", @"^\d{17,20}$");
        public string Id => IsId(AppId) ? AppId : IsId(AppInfo.DiscordId) ? AppInfo.DiscordId : "";
        public void Sanitize() { AppId = IsId((AppId ?? "").Trim()) ? AppId.Trim() : ""; Hide = (Hide ?? new List<string>()).Select(GameWatch.CleanName).Where(h => h.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).Take(200).ToList(); }
    }

    /// <summary>What Discord is told. Every line is made here, so the page can show exactly the same.</summary>
    public sealed class DiscordLines
    {
        public string Game = "", State = ""; public DateTime Since; public bool Time, Link;
        public string Key => Game + "|" + State + "|" + Since.Ticks + Time + Link;
        /// <summary>Null when there's nothing to show.</summary>
        public static DiscordLines Make(DiscordSettings s, string program, string name, DateTime sinceUtc, double fps, string filter)
        {
            if (program.Length == 0 || s.Hide.Contains(program, StringComparer.OrdinalIgnoreCase)) return null; var l = new List<string>();
            if (s.Fps && fps >= 1) l.Add(Math.Round(fps) + " FPS"); if (s.Filter && filter.Length > 0) l.Add(filter + " filter"); return new DiscordLines { Game = Cut(name), State = Cut(string.Join("  ·  ", l)), Since = sinceUtc, Time = s.Time, Link = s.Link };
        }
        /// <summary>Discord takes 2 to 128 characters.</summary>
        static string Cut(string s) { s = Words.Line(s ?? ""); return s.Length == 1 ? s + " " : s.Length > 120 ? s.Substring(0, 120) : s; }
        public Dictionary<string, object> Activity()
        {
            var a = new Dictionary<string, object> { ["details"] = Game }; if (State.Length > 0) a["state"] = State; if (Time) a["timestamps"] = new Dictionary<string, object> { ["start"] = (long)(Since - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds };
            if (Link) a["buttons"] = new[] { new Dictionary<string, object> { ["label"] = "Get " + AppInfo.Name, ["url"] = AppInfo.Page } }; return a;
        }
    }

    /// <summary>The conversation with the Discord app on this PC: a number for the kind of message, its length, then text.</summary>
    public sealed class DiscordTalk : IDisposable
    {
        readonly Stream s; static readonly JavaScriptSerializer Js = new JavaScriptSerializer { MaxJsonLength = 1 << 22 }; public string User = "", Error = ""; int count;
        public DiscordTalk(Stream s) { this.s = s; }

        public static byte[] Frame(int kind, string text) { var t = Encoding.UTF8.GetBytes(text); var b = new byte[8 + t.Length]; BitConverter.GetBytes(kind).CopyTo(b, 0); BitConverter.GetBytes(t.Length).CopyTo(b, 4); t.CopyTo(b, 8); return b; }
        void Write(int kind, string text) { var b = Frame(kind, text); s.Write(b, 0, b.Length); s.Flush(); }
        byte[] Take(int n, int ms) { var b = new byte[n]; int at = 0; while (at < n) { var r = s.ReadAsync(b, at, n - at); if (!r.Wait(ms)) throw new TimeoutException(); if (r.Result <= 0) throw new EndOfStreamException(); at += r.Result; } return b; }

        /// <summary>Reads until the answer is there. Discord also asks now and then whether we're still alive.</summary>
        Dictionary<string, object> Answer(int ms)
        {
            for (int i = 0; i < 20; i++)
            {
                var h = Take(8, ms); int kind = BitConverter.ToInt32(h, 0), n = BitConverter.ToInt32(h, 4); if (n < 0 || n > 1 << 20) throw new InvalidDataException("message size"); string t = Encoding.UTF8.GetString(Take(n, ms));
                if (kind == 3) { Write(4, t); continue; } var d = Js.Deserialize<Dictionary<string, object>>(t) ?? new Dictionary<string, object>();
                if (kind == 2) { Error = d.TryGetValue("message", out var m) ? m as string ?? "" : ""; if (Error.Length == 0) Error = "Discord ended it"; return null; } return d;
            }
            throw new InvalidDataException("no answer");
        }
        static object In(object o, params string[] path) { foreach (var p in path) { if (!(o is Dictionary<string, object> d) || !d.TryGetValue(p, out o)) return null; } return o; }

        public bool Hello(string id, int ms = 5000)
        {
            Write(0, Js.Serialize(new Dictionary<string, object> { ["v"] = 1, ["client_id"] = id })); var a = Answer(ms); if (a == null) return false;
            User = In(a, "data", "user", "global_name") as string ?? In(a, "data", "user", "username") as string ?? ""; return true;
        }
        /// <summary>Null takes the status away.</summary>
        public bool Show(DiscordLines l, int pid, int ms = 5000)
        {
            var args = new Dictionary<string, object> { ["pid"] = pid }; if (l != null) args["activity"] = l.Activity();
            Write(1, Js.Serialize(new Dictionary<string, object> { ["cmd"] = "SET_ACTIVITY", ["args"] = args, ["nonce"] = "batware-" + ++count })); var a = Answer(ms); if (a == null) return false;
            if (a.TryGetValue("evt", out var e) && e as string == "ERROR") { Error = In(a, "data", "message") as string ?? "Discord refused it"; return false; } return true;
        }
        public void Dispose() { try { s.Dispose(); } catch { } }
    }

    /// <summary>Keeps the status up to date from its own thread, at most every 15 seconds: Discord doesn't take more.</summary>
    public sealed class DiscordStatus : IDisposable
    {
        readonly AppController ctl; Thread thread; readonly AutoResetEvent wake = new AutoResetEvent(false); volatile bool quit; volatile DiscordLines want; volatile string id = ""; readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 5000 };
        /// <summary>0 off, 1 Discord isn't open, 2 connected, 3 Discord refused it.</summary>
        public volatile int State; public volatile string User = "", Trouble = ""; public Func<Stream> Open = Pipe; public int Pace = 15000;
        public DiscordStatus(AppController c) { ctl = c; timer.Tick += (s, e) => Look(); }
        DiscordSettings S => ctl.Settings.Discord;
        public bool WantsFps => S.On && S.Fps && S.Id.Length > 0 && State == 2 && !S.Hide.Contains(ctl.Runs.Running, StringComparer.OrdinalIgnoreCase);

        static Stream Pipe()
        {
            for (int i = 0; i < 10; i++) { NamedPipeClientStream p = null; try { p = new NamedPipeClientStream(".", "discord-ipc-" + i, PipeDirection.InOut, PipeOptions.Asynchronous); p.Connect(150); return p; } catch (Exception) { p?.Dispose(); } }
            return null;
        }

        public DiscordLines Now()
        {
            string g = ctl.Runs.Running; var v = ctl.Stats.Last; return DiscordLines.Make(S, g, g.Length > 0 ? GameWatch.Pretty(g) : "", ctl.Runs.Since.ToUniversalTime(), v == null || !ctl.GameInFront ? -1 : v.Fps, ctl.FilterShowing ? ctl.OnScreen.Name : "");
        }
        double lastFps = -1;
        void Look()
        {
            var l = Now(); if (l != null && S.Fps && !l.State.Contains(" FPS") && lastFps > 0) { l = DiscordLines.Make(S, ctl.Runs.Running, l.Game, l.Since, lastFps, ctl.FilterShowing ? ctl.OnScreen.Name : ""); } // you alt-tabbed: the last count stays
            else if (ctl.Stats.Last != null && ctl.Stats.Last.Fps > 0) lastFps = ctl.Stats.Last.Fps; if (l == null) lastFps = -1; want = l;
        }

        public void Sync()
        {
            bool on = S.On && S.Id.Length > 0 && (Native.IsWindows || Open != Pipe); if (id != S.Id) { id = S.Id; Trouble = ""; } if (!on) { if (thread != null) { quit = true; wake.Set(); thread = null; } timer.Stop(); State = 0; return; }
            Look(); if (thread == null) { quit = false; timer.Start(); thread = new Thread(Work) { IsBackground = true, Name = "Discord status" }; thread.Start(); } wake.Set();
        }

        void Work()
        {
            var me = Thread.CurrentThread; DiscordTalk t = null; string shown = null, used = ""; int pid = System.Diagnostics.Process.GetCurrentProcess().Id;
            bool Mine() => !quit && thread == me; Thread.Sleep(50);
            while (Mine())
            {
                try
                {
                    if (t != null && used != id) { t.Dispose(); t = null; }
                    if (t == null)
                    {
                        shown = null; used = id; var p = Open(); if (p == null) { Set(1, "", ""); wake.WaitOne(20000); continue; }
                        t = new DiscordTalk(p); if (!t.Hello(used)) { string e = t.Error; t.Dispose(); t = null; Set(3, "", e); wake.WaitOne(60000); continue; } Set(2, t.User, "");
                    }
                    var l = want; string key = l?.Key ?? ""; if (key != shown) { if (!t.Show(l, pid)) { string e = t.Error; t.Dispose(); t = null; Set(3, "", e); wake.WaitOne(60000); continue; } shown = key; }
                    for (int i = 0; i < Pace / 250 && Mine() && used == id; i++) Thread.Sleep(250);
                }
                catch (Exception ex) when (ex is IOException || ex is TimeoutException || ex is ObjectDisposedException || ex is AggregateException || ex is InvalidDataException || ex is UnauthorizedAccessException) { t?.Dispose(); t = null; Set(1, "", ""); wake.WaitOne(8000); }
                catch (Exception ex) { Program.Log(ex, quiet: true); t?.Dispose(); t = null; Set(1, "", ""); wake.WaitOne(60000); }
            }
            if (t != null) { try { t.Show(null, pid, 800); } catch { } t.Dispose(); }
        }
        void Set(int state, string user, string trouble) { if (quit) return; bool turned = State != state; State = state; User = user; Trouble = trouble; ctl.Later(() => { if (turned && ctl.GameInFront) ctl.Stats.Sync(); if (Ui.Form?.Current == PageId.Discord) Ui.Invalidate(); }); }
        public void Dispose() { var t = thread; quit = true; thread = null; wake.Set(); timer.Dispose(); if (t != null) t.Join(1200); }
    }

    public sealed class DiscordPage : FlowPage
    {
        static DiscordSettings T => Ctl.Settings.Discord; readonly System.Windows.Forms.Timer clock = new System.Windows.Forms.Timer { Interval = 1000 };
        public DiscordPage() { Title = "Discord status"; Subtitle = "Your profile shows what you're playing, with your FPS, filter and time."; clock.Tick += (s, e) => { if (Showing(PageId.Discord)) Ui.Form.Invalidate(Rectangle.Ceiling(Top.Bounds)); else clock.Stop(); }; }
        static void Save() { Ctl.Discord.Sync(); Ctl.SaveSoon(); Ui.Invalidate(); }

        /// <summary>The status as friends see it, and how it's going.</summary>
        sealed class Look : Widget
        {
            readonly Toggle on; public Look() { on = Add(new Toggle { Get = () => T.On, Set = v => { T.On = v; Save(); }, EnabledWhen = () => T.Id.Length > 0 }); }
            public void Layout(RectangleF r) { Bounds = r; on.Bounds = new RectangleF(r.X + r.Width * .48f - 54 * S, r.Y + 26 * S, 54 * S, 29 * S); }
            static (string, Color) Say()
            {
                if (T.Id.Length == 0) return ("One thing to do first, see below. It takes a minute, once.", Theme.Amber); if (!T.On) return ("Off. Nobody sees anything.", Theme.TextMuted);
                switch (Ctl.Discord.State) { case 2: return ((Ctl.Discord.User.Length > 0 ? "Connected as " + Ctl.Discord.User + "." : "Connected.") + (Ctl.Runs.Running.Length == 0 ? " It shows once a game runs." : Ctl.Discord.Now() == null ? " This game stays hidden." : " Friends see it now."), Theme.Green); case 3: return ("Discord says: " + Ctl.Discord.Trouble.TrimEnd('.') + ".", Theme.Red); default: return ("Waits for the Discord app. It has to be open on this PC; the browser version can't do this.", Theme.Amber); }
            }
            protected override void PaintSelf(Graphics g)
            {
                var r = Bounds; Theme.Card(g, r, 20); float x = r.X + 24 * S, w = on.Bounds.X - x - 12 * S; Theme.Txt(g, "Show it on my profile", Theme.F(21, semibold: true), Theme.Text, new RectangleF(x, r.Y + 25 * S, w, 30 * S)); var (t, c) = Say(); Theme.Txt(g, t, Theme.F(13.5f), c, new RectangleF(x, r.Y + 64 * S, on.Bounds.Right - x, 66 * S), Theme.H.Left, false, true);
                var p = new RectangleF(r.X + r.Width * .48f + 30 * S, r.Y + 20 * S, r.Width * .52f - 50 * S, r.Height - 40 * S); Theme.FillRound(g, p, 14 * S, Theme.Surface2); Theme.StrokeRound(g, p, 14 * S, Theme.White(26), Math.Max(1, S));
                var live = Ctl.Discord.Now(); var l = live ?? DiscordLines.Make(new DiscordSettings { Fps = T.Fps, Filter = T.Filter, Time = T.Time, Link = T.Link }, "x", Ctl.Settings.Games.Count > 0 ? GameWatch.Pretty(Ctl.Settings.Games[0]) : "Your game", DateTime.UtcNow.AddMinutes(-42).AddSeconds(-7), 141, "Winter");
                Theme.Txt(g, live != null ? "PLAYING" : "FOR EXAMPLE", Theme.F(10.5f, semibold: true), Theme.TextMuted, new RectangleF(p.X + 16 * S, p.Y + 11 * S, p.Width, 16 * S)); var pic = new RectangleF(p.X + 16 * S, p.Y + 34 * S, 62 * S, 62 * S); Theme.FillRound(g, pic, 12 * S, Theme.Mix(Theme.Bg, Theme.Accent, .22f)); Theme.DrawLogo(g, RectangleF.Inflate(pic, -10 * S, -10 * S));
                float tx = pic.Right + 14 * S, tw = p.Right - tx - 12 * S, y = p.Y + 31 * S; void Line(string s, bool strong, Color col) { if (s.Length == 0) return; Theme.Txt(g, s, Theme.F(strong ? 14 : 12.5f, semibold: strong), col, new RectangleF(tx, y, tw, 19 * S)); y += 18 * S; }
                Line(AppInfo.Name, true, Theme.Text); Line(l.Game, false, Theme.Text); Line(l.State, false, Theme.TextMuted); if (l.Time) { var d = DateTime.UtcNow - l.Since; Line((d.TotalHours >= 1 ? (int)d.TotalHours + ":" : "") + d.Minutes.ToString(d.TotalHours >= 1 ? "00" : "0") + ":" + d.Seconds.ToString("00"), false, Theme.Green); }
                if (l.Link) { var b = new RectangleF(p.X + 16 * S, p.Bottom - 40 * S, p.Width - 32 * S, 28 * S); Theme.FillRound(g, b, 7 * S, Theme.White(20)); Theme.Txt(g, "Get " + AppInfo.Name, Theme.F(12.5f, semibold: true), Theme.Text, b, Theme.H.Center); }
            }
        }

        static void Enter() => Ui.Form.Prompt("Application ID", "The long number from Discord's page, 17 to 20 digits.", T.AppId, "Save", s => { s = Regex.Replace(s, @"\s", ""); if (!DiscordSettings.IsId(s)) { Ui.Form.ShowToast("That's not an application ID: it's only digits, 17 to 20 of them"); return; } T.AppId = s; T.On = true; Save(); (Ui.Form.PageOf(PageId.Discord) as DiscordPage)?.Rebuild(); });

        protected override void BuildCards()
        {
            var look = new Look(); SetTop(look, w => 190 * S, look.Layout); bool need = T.Id.Length == 0;
            void Setup(int col)
            {
                var a = Card(col, need ? "First, once" : "Connection", need ? "Give it a name on Discord" : "The app on Discord", Icons.Link, need ? Theme.Amber : Theme.Blue);
                if (need || T.AppId.Length > 0 || AppInfo.DiscordId.Length == 0)
                {
                    if (need) { a.AddRow(new ControlRow("1.  Open Discord's page for apps", () => "Sign in there with your own account.", new Button { Text = "Open", Icon = Icons.Link, IconSize = 15, Style = BtnStyle.Primary, OnClick = () => BoostPage.OpenSettings("https://discord.com/developers/applications") }, 100, 36)); a.AddRow(new ControlRow("2.  Press New Application", () => "Call it " + AppInfo.Name + ". That's the name friends see. You can give it a picture there too.", new Label(), 1, 1)); }
                    a.AddRow(new ControlRow(need ? "3.  Copy the Application ID" : "Application ID", () => need ? "It's under General Information. Paste it here." : T.Id, new Button { Text = need ? "Paste it" : "Change", Style = BtnStyle.Secondary, OnClick = Enter }, 100, 36));
                    if (T.AppId.Length > 0) a.AddRow(new ControlRow("Remove it", null, new Button { Text = "Remove", Style = BtnStyle.Ghost, OnClick = () => { T.AppId = ""; Save(); Rebuild(); } }, 100, 36));
                }
                else a.AddRow(new ControlRow("Ready to use", () => "Nothing to set up.", new Label(), 1, 1));
                a.FooterNote = () => "The ID is a name tag, not a password. " + AppInfo.Name + " only talks to the Discord app on this PC, never signs in, and can't read messages.";
            }
            if (need) Setup(0);
            var s = Card(need ? 1 : 0, "On your profile", "What it shows", Icons.Star, Theme.Accent); s.AddRow(SwitchRow("FPS", () => "Counted while you play, about every 15 seconds.", () => T.Fps, v => { T.Fps = v; Save(); })); s.AddRow(SwitchRow("The filter you use", null, () => T.Filter, v => { T.Filter = v; Save(); })); s.AddRow(SwitchRow("How long you've been playing", null, () => T.Time, v => { T.Time = v; Save(); }));
            s.AddRow(SwitchRow("A button to get " + AppInfo.Name, () => "Opens the download page. Discord shows it to others, not to you.", () => T.Link, v => { T.Link = v; Save(); }));
            if (!need) Setup(1);
            var h = Card(1, "Privacy", "Games that stay hidden", Icons.Shield, Theme.Green); foreach (var x in T.Hide.ToList()) { var y = x; h.AddRow(new ControlRow(GameWatch.Pretty(y), null, new Button { Icon = Icons.Trash, IconSize = 15, Radius = 9, Style = BtnStyle.Ghost, Hint = "Show it again", OnClick = () => { T.Hide.Remove(y); Save(); Rebuild(); } }, 36, 36)); }
            h.AddRow(new ControlRow(T.Hide.Count == 0 ? "None" : "Another one", () => "While one of these runs, nothing is shown.", Picker(() => "Add", () => { var l = Ctl.Settings.Games.Where(g => !T.Hide.Contains(g, StringComparer.OrdinalIgnoreCase)).ToList(); return l.Count == 0 ? new (string, bool, Action)[] { ("No other games", false, null) } : l.Select(g => (GameWatch.Pretty(g), false, (Action)(() => { T.Hide.Add(g); Save(); Rebuild(); }))); }), 120, 36));
        }
        public override void Paint(Graphics g) { if (!clock.Enabled && Native.IsWindows) clock.Start(); base.Paint(g); }
        public override void Release() => clock.Dispose();
    }
}
