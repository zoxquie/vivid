using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace Vivid
{
    /// <summary>Goes through every part of the app on this PC and says what works.</summary>
    public sealed class SelfTest
    {
        /// <summary>0 fine, 1 worth a look, 2 broken, 3 not there or switched off, -1 not done yet.</summary>
        public sealed class Item { public string Name = "", Text = "", Extra = ""; public int Level = -1; public bool Now; public PageId? Page; }
        public readonly List<Item> Items = new List<Item>(); public bool Running { get; private set; } public bool Done => !Running && Items.Count > 0 && Items.All(i => i.Level >= 0); readonly AppController c; public Action Changed; bool stop;
        public SelfTest(AppController ctl) { c = ctl; foreach (var (n, p) in new (string, PageId?)[] { ("Windows", null), ("Graphics card", null), ("Screens", PageId.Screen), ("Filters", PageId.Filters), ("Keys", PageId.Keys), ("FPS counter", PageId.Stats), ("Sound", PageId.Sound), ("Microphone", PageId.Sound), ("Clips", PageId.Clips), ("Bass boost", PageId.Sound), ("Controller", PageId.Pad), ("Your games", PageId.Library), ("Internet", PageId.Net), ("Crash doctor", PageId.Crash), ("Patch notes", PageId.News), ("Drives", PageId.Drives), ("Program updates", PageId.Programs), ("Translator", PageId.Translate), ("Errors", null) }) Items.Add(new Item { Name = n, Page = p }); }
        public Item Of(string n) => Items.First(i => i.Name == n);

        public void Start(bool clips)
        {
            if (Running || !Native.IsWindows) return; Running = true; stop = false; foreach (var i in Items) { i.Level = -1; i.Text = i.Extra = ""; i.Now = false; } var f = Ui.Form;
            // what only the window's own thread may ask
            var h = c.Engine.Health; string ht = c.Engine.StatusTitle, hd = c.Engine.StatusDetail; bool gpu = f.OnGpu, wantGpu = c.Settings.Look.UseGpu; var fails = c.Hotkeys?.Failures.ToList() ?? new List<string>(); string dev = ResolutionPage.Device(c), why = c.Clips.Trouble; var pads = new WindowsPads();
            void Put(string n, int level, string text, string extra = "") { c.Later(() => { var i = Of(n); i.Level = level; i.Text = text; i.Extra = extra; i.Now = false; Changed?.Invoke(); }); }
            void Try(string n, Action a) { if (stop) return; c.Later(() => { Of(n).Now = true; Changed?.Invoke(); }); try { a(); } catch (Exception ex) { Program.Log(ex, quiet: true); Put(n, 2, "Asking Windows didn't work: " + Clean(ex.Message)); } Thread.Sleep(90); }
            ThreadPool.QueueUserWorkItem(_ =>
            {
                int build = 0; Try("Windows", () => { using (var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion")) { int.TryParse(k?.GetValue("CurrentBuildNumber") as string, out build); string v = k?.GetValue("DisplayVersion") as string ?? ""; Put("Windows", build >= 19041 || build == 0 ? 0 : 1, (build >= 22000 ? "Windows 11 " : "Windows 10 ") + v + (build > 0 && build < 19041 ? ". Separate sound tracks and the built-in bass boost need version 2004 or newer." : ""), "build " + build); } });
                Try("Graphics card", () => { var p = PcCheck.Read(new WindowsBoostSystem(), "", ""); string card = p.Card.Length > 0 ? p.Card : "Graphics card"; string drv = p.Driver.HasValue ? "driver from " + p.Driver.Value.ToString("MMMM yyyy", System.Globalization.CultureInfo.InvariantCulture) : ""; Put("Graphics card", gpu || !wantGpu ? 0 : 1, card + (gpu ? " draws this window." : wantGpu ? ". This window can't use it, so backgrounds stand still and the aim trainer won't open." : ". Not used for this window, because you switched that off."), drv); });
                Try("Screens", () => { var sys = c.Screens.Sys; var m = sys.Monitors(); var now = sys.Current(dev); var modes = sys.Modes(dev); int mine = modes.Count(x => x.Custom); bool nv = NvCustom.Here; Put("Screens", now == null || modes.Count == 0 ? 2 : 0, now == null ? "Windows doesn't say what your screen shows." : (m.Count > 1 ? m.Count + " screens. The main one is " : "") + now.Name + " at " + now.Hz + " Hz, with " + modes.Count + " sizes to switch to" + (mine > 0 ? ", " + mine + " of them custom" : "") + ".", nv ? "NVIDIA driver answers" : "no NVIDIA driver"); });
                Try("Filters", () => Put("Filters", h == EngineHealth.Error ? 2 : h == EngineHealth.Warning ? 1 : 0, h == EngineHealth.Off ? "Ready. They're switched off right now." : ht + (hd.Length > 0 && h != EngineHealth.Ok ? ". " + hd : "."), c.Settings.Engine.ToString()));
                Try("Keys", () => Put("Keys", fails.Count > 0 ? 1 : 0, fails.Count > 0 ? "Another program already uses the key for " + string.Join(", ", fails.Take(4)) + ". Pick another one." : "All your keys work."));
                Try("FPS counter", () => { bool ok = FpsMeter.Allowed; Put("FPS counter", ok ? 0 : 1, ok ? "Windows lets it count. Numbers show once a game runs." : "Windows hasn't allowed it yet. Press Allow on the Stats overlay page, then sign out and in once."); });
                Try("Sound", () => { var s = c.Sound.Sys; double v = s.Master; int n = s.Apps()?.Count ?? -1; Put("Sound", v < 0 ? 2 : n < 0 ? 1 : 0, v < 0 ? "Windows has no sound device right now." : n < 0 ? "The main volume works, but Windows doesn't list the programs, so their own volumes can't be changed." : "Volume at " + Math.Round(v * 100) + "%, " + s.Devices(false).Count + " devices to choose from, " + n + (n == 1 ? " program" : " programs") + " with sound."); });
                Try("Microphone", () => { var s = c.Sound.Sys; double v = s.Mic; Put("Microphone", v < 0 ? 3 : s.MicMute ? 1 : 0, v < 0 ? "None connected." : s.MicMute ? "Connected, but muted." : "Connected, at " + Math.Round(v * 100) + "%."); });
                if (!stop) { var wait = new ManualResetEvent(false); if (!clips) Put("Clips", 3, "Skipped, because a game is running."); else { c.Later(() => { Of("Clips").Now = true; Changed?.Invoke(); c.Clips.Test(f.Handle, (ok, text) => { Put("Clips", ok ? 0 : 2, ok ? "Recorded and saved 5 seconds." : "Recording didn't work: " + Clean(text), ok ? Clean(text) : ""); wait.Set(); }); if (!c.Clips.Testing) wait.Set(); }); if (!wait.WaitOne(30000)) Put("Clips", 2, "It never finished."); } }
                Try("Bass boost", () => { bool can = build == 0 || build >= 19041; string e = c.Bass.Trouble; Put("Bass boost", !can ? 3 : e.Length > 0 ? 1 : 0, !can ? "The built-in one needs a newer Windows. Equalizer APO works." : e.Length > 0 ? Clean(e) : c.Settings.Bass.On ? "On and working." : "Ready. It's switched off right now.", c.Bass.HasApo ? "Equalizer APO is installed" : ""); });
                Try("Controller", () => { var p = pads.Find(); var pw = p == null ? PadPower.Unknown : pads.Power(p); Put("Controller", p == null ? 3 : 0, p == null ? "None connected." : p.Name + " connected" + (pw == PadPower.Unknown ? "." : ", " + (pw == PadPower.Wired ? "on a cable." : "battery " + pw.ToString().ToLowerInvariant() + "."))); });
                Try("Your games", () => { var l = Library.All(Library.Find()); int known = l.Count(x => x.Program.Length > 0); string steam = Library.SteamPlace(); int notes = steam.Length > 0 ? SteamNotes.Of(steam).Count : 0; Put("Your games", l.Count == 0 ? 1 : 0, l.Count == 0 ? "No installed games found. You can still add any program yourself." : l.Count + " found: " + string.Join(", ", l.GroupBy(x => x.Store).OrderByDescending(g => g.Count()).Select(g => g.Count() + " " + g.Key)) + ".", known + " with a known program, " + notes + " with Steam playtime"); });
                Try("Internet", () => { var t = Enumerable.Range(0, 6).Select(x => { double ms = NetCheck.Internet(900); Thread.Sleep(60); return ms; }).ToList(); int lost = t.Count(x => x < 0); Put("Internet", lost == 6 ? 2 : lost > 0 ? 1 : 0, lost == 6 ? "No answer." : "Answers in " + Math.Round(t.Where(x => x >= 0).Average()) + " ms" + (lost > 0 ? ", but " + lost + " of 6 got lost." : ".")); });
                Try("Crash doctor", () => { var l = CrashDoctor.Read(); Put("Crash doctor", l == null ? 1 : 0, l == null ? "Windows' log can't be read, so crashes can't be explained." : "Windows' log can be read."); });
                Try("Patch notes", () => { int n = GameNews.Try(); Put("Patch notes", n > 0 ? 0 : 1, n > 0 ? "Steam's news answers." : "Steam's news didn't answer. Try again later."); });
                Try("Drives", () => { var l = DriveHealth.Read(); int say = l.Count(x => x.Talks), bad = l.Count(x => DriveHealth.Judge(x).Level == 2); Put("Drives", l.Count == 0 ? 1 : bad > 0 ? 2 : 0, l.Count == 0 ? "Windows lists no drives." : bad > 0 ? "One of them is failing. Save your files." : say + " of " + l.Count + " report their health."); });
                Try("Program updates", () => { string v = Winget.Run("--version", out int code, 15000); Put("Program updates", v == null || code != 0 ? 1 : 0, v == null || code != 0 ? "Windows' installer isn't there or doesn't answer." : "Windows' installer answers, " + v.Trim() + "."); });
                Try("Translator", () => { var l = TextReader_.Languages(); string text = ""; if (l != null && l.Count > 0) using (var b = new Bitmap(420, 70)) { using (var g = Graphics.FromImage(b)) using (var f = new Font("Segoe UI", 22)) { g.Clear(Color.Black); g.DrawString("Hello 123 friend", f, Brushes.White, 12, 12); } text = string.Join(" ", TextReader_.Read(b, l.FirstOrDefault(t => t.StartsWith("en", StringComparison.OrdinalIgnoreCase)) ?? l[0])); } bool ok = text.Contains("123"); Put("Translator", ok ? 0 : 1, l == null || l.Count == 0 ? "Windows has no text reader yet. Add a language on its page." : ok ? "Reads text in " + string.Join(", ", l) + "." : "The reader is there but read \"" + text + "\" instead of the test line."); });
                Try("Errors", () => { var (n, list) = Errors(File.Exists(LogFile) ? ReadEnd(LogFile) : "", DateTime.Now); Put("Errors", n == 0 ? 0 : 1, n == 0 ? "Nothing went wrong in the last 7 days." : n == 1 ? "Something went wrong once in the last 7 days." : n + " things went wrong in the last 7 days.", string.Join("\n", list)); });
                c.Later(() => { Running = false; foreach (var i in Items) i.Now = false; Changed?.Invoke(); });
            });
        }
        public void Stop() { stop = true; Changed = null; }
        static string LogFile => Path.Combine(Storage.Folder, "error.log");
        static string ReadEnd(string f) { using (var s = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) { s.Seek(-Math.Min(s.Length, 400000), SeekOrigin.End); using (var r = new StreamReader(s, Encoding.UTF8)) return r.ReadToEnd(); } }

        /// <summary>Takes your name and folders out of a text, so a report can be shared.</summary>
        public static string Clean(string s)
        {
            s = Regex.Replace(s ?? "", @"[A-Za-z]:[\\/][^\s""'<>|]*", "(folder)"); s = Regex.Replace(s, @"\\\\[^\s""'<>|]+", "(folder)"); foreach (var w in new[] { Environment.UserName, Environment.MachineName }) if ((w ?? "").Length > 2) s = Regex.Replace(s, Regex.Escape(w), "(you)", RegexOptions.IgnoreCase); s = Regex.Replace(s, @"[^\s@]+@[^\s@]+\.[^\s@]+", "(mail)"); return Regex.Replace(s, @"\s+", " ").Trim();
        }

        /// <summary>How many errors there were in the last week, and the different ones with where they happened.</summary>
        public static (int n, List<string> list) Errors(string log, DateTime now)
        {
            int n = 0; var seen = new Dictionary<string, int>(); foreach (Match m in Regex.Matches(log ?? "", @"^(\d[^\r\n]{5,30}?)  ([^\r\n]+)((?:\r?\n[^\r\n]+)*)", RegexOptions.Multiline))
            {
                if (!DateTime.TryParse(m.Groups[1].Value, out var t) || (now - t).TotalDays > 7 || t > now.AddDays(1)) continue; n++; var at = Regex.Match(m.Groups[3].Value, @"\bVivid\.([A-Za-z0-9_.+<>]+)"); string k = Clean(m.Groups[2].Value); if (k.Length > 140) k = k.Substring(0, 140) + "…"; if (at.Success) k += " (" + at.Groups[1].Value + ")"; seen.TryGetValue(k, out int c); seen[k] = c + 1;
            }
            return (n, seen.OrderByDescending(x => x.Value).Take(6).Select(x => x.Value + " x " + x.Key).ToList());
        }

        public string Report()
        {
            string[] sign = { "OK  ", "LOOK", "BAD ", "-   " }; var b = new StringBuilder(AppInfo.Name + " " + AppInfo.Version + " self-test\n"); foreach (var i in Items) { b.Append(i.Level < 0 ? "?   " : sign[i.Level]).Append(' ').Append(i.Name).Append(": ").Append(Clean(i.Text)); if (i.Extra.Length > 0) b.Append(i.Name == "Errors" ? "\n       " + i.Extra.Replace("\n", "\n       ") : " [" + Clean(i.Extra) + "]"); b.Append('\n'); } return b.ToString();
        }
        public string Verdict { get { int bad = Items.Count(i => i.Level == 2), look = Items.Count(i => i.Level == 1); return bad > 0 ? (bad == 1 ? "One thing doesn't work" : bad + " things don't work") : look > 0 ? (look == 1 ? "Works, with one thing to look at" : "Works, with " + look + " things to look at") : "Everything works"; } }
    }

    public sealed class SelfTestDialog : Dialog
    {
        readonly SelfTest t; Label lt, lm; Button copy, again, close; ScrollPanel list; readonly List<Line> lines = new List<Line>();
        public SelfTestDialog(SelfTest test = null) { t = test ?? new SelfTest(Ui.Form.Ctl); W = 660; Hh = 660; Loose = true; }
        sealed class Line : Widget
        {
            readonly SelfTest.Item i; public Line(SelfTest.Item i) { this.i = i; } public override bool Interactive => i.Page != null && (i.Level == 1 || i.Level == 2); public override void Click() { Ui.Form.CloseDialog(); Ui.Form.ShowPage(i.Page.Value, stay: true); } public float Measure(float w) => Math.Max(46 * S, 27 * S + Theme.Measure(i.Text.Length == 0 ? " " : i.Text, Theme.F(12.5f), w - 58 * S).Height + 8 * S);
            protected override void PaintSelf(Graphics g)
            {
                var r = Bounds; if (HoverT > 0) Theme.FillRound(g, r, 10 * S, Theme.White((int)(12 * HoverT))); float d = 18 * S, x = r.X + 8 * S, y = r.Y + 9 * S; var o = new RectangleF(x, y, d, d); var c = i.Level == 0 ? Theme.Green : i.Level == 1 ? Theme.Amber : i.Level == 2 ? Theme.Red : Theme.TextDim;
                if (i.Now) { using (var p = new Pen(Theme.White(30), 2.4f * S)) g.DrawEllipse(p, RectangleF.Inflate(o, -2 * S, -2 * S)); using (var p = new Pen(Theme.Accent, 2.4f * S)) g.DrawArc(p, RectangleF.Inflate(o, -2 * S, -2 * S), (float)(Anim.Time * 320 % 360), 100); } else { using (var b = new SolidBrush(Theme.WithAlpha(c, i.Level < 0 ? 40 : 60))) g.FillEllipse(b, o); if (i.Level == 0) Icons.Check(g, RectangleF.Inflate(o, -3 * S, -3 * S), c); else if (i.Level > 0) Theme.Txt(g, i.Level == 3 ? "–" : "!", Theme.F(12, semibold: true), c, o, Theme.H.Center); }
                Theme.Txt(g, i.Name, Theme.F(14, semibold: true), i.Level < 0 && !i.Now ? Theme.TextDim : Theme.Text, new RectangleF(x + 32 * S, r.Y + 7 * S, r.Width - 60 * S, 20 * S)); Theme.Txt(g, i.Now ? "Checking…" : i.Text, Theme.F(12.5f), Theme.TextMuted, new RectangleF(x + 32 * S, r.Y + 27 * S, r.Width - 58 * S, r.Height - 27 * S), Theme.H.Left, false, true); if (Interactive) Theme.Txt(g, "Open", Theme.F(12), Theme.AccentLight, new RectangleF(r.Right - 60 * S, r.Y + 7 * S, 50 * S, 20 * S), Theme.H.Right);
            }
        }
        public override void Build()
        {
            Children.Clear(); lines.Clear(); lt = Add(new Label { TextFn = () => t.Running ? "Checking your PC" : t.Done ? t.Verdict : "Does everything work?", Font = Theme.F(20, semibold: true) }); lm = Add(new Label { TextFn = () => t.Running ? "Takes about 20 seconds. Leave the window open." : t.Done ? "Copy the report if you need help. Your name and folders aren't in it." : "Goes through every part and records 5 seconds as a test.", Font = Theme.F(13), Color = Theme.TextMuted });
            list = Add(new ScrollPanel { Relayout = Place }); foreach (var i in t.Items) lines.Add(list.Add(new Line(i))); close = Add(new Button { Text = "Close", Style = BtnStyle.Ghost, OnClick = () => Ui.Form.CloseDialog() }); again = Add(new Button { TextFn = () => t.Done ? "Check again" : "Start", Style = BtnStyle.Secondary, EnabledWhen = () => !t.Running, OnClick = Go }); copy = Add(new Button { Text = "Copy report", Style = BtnStyle.Primary, EnabledWhen = () => t.Done, OnClick = () => { try { System.Windows.Forms.Clipboard.SetText(t.Report()); Ui.Form.ShowToast("Copied. Paste it wherever you ask for help"); } catch { } } });
        }
        System.Windows.Forms.Timer spin;
        public override void Opened() { t.Changed = () => { Place(); Ui.Invalidate(); }; if (!t.Done) Go(); } public override void Closed() { t.Stop(); spin?.Dispose(); }
        void Go() { t.Start(Ui.Form.Ctl.Runs.Running.Length == 0); if (spin == null) { spin = new System.Windows.Forms.Timer { Interval = 40 }; spin.Tick += (s, e) => { if (t.Running) Ui.Invalidate(); else spin.Stop(); }; } spin.Start(); Ui.Invalidate(); }
        public override void Layout(RectangleF full)
        {
            Hh = Math.Min(700, full.Height / S - 40); base.Layout(full); float p = 26 * S; lt.Bounds = new RectangleF(Card.X + p, Card.Y + 20 * S, Card.Width - 2 * p, 30 * S); lm.Bounds = new RectangleF(Card.X + p, Card.Y + 51 * S, Card.Width - 2 * p, 20 * S); float bh = 40 * S, by = Card.Bottom - 22 * S - bh; copy.Bounds = new RectangleF(Card.Right - p - 126 * S, by, 126 * S, bh); again.Bounds = new RectangleF(copy.Bounds.X - 10 * S - 126 * S, by, 126 * S, bh); close.Bounds = new RectangleF(Card.X + p - 10 * S, by, 84 * S, bh); list.Bounds = new RectangleF(Card.X + p - 8 * S, Card.Y + 84 * S, Card.Width - 2 * p + 16 * S, by - 12 * S - Card.Y - 84 * S); Place();
        }
        void Place() { if (list == null || list.Bounds.Width < 1) return; float y = list.Bounds.Y - list.Offset, w = list.Bounds.Width - 12 * S; foreach (var l in lines) { float h = l.Measure(w); l.Bounds = new RectangleF(list.Bounds.X, y, w, h); l.Clip = list.Bounds; y += h; } list.ContentHeight = y + list.Offset - list.Bounds.Y; list.ClampOffset(); }
    }
}
