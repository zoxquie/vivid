using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace Vivid
{
    public sealed class ProgramSettings { /// <summary>Ids that are left alone.</summary>
        public List<string> Skip { get; set; } = new List<string>(); public void Sanitize() => Skip = (Skip ?? new List<string>()).Where(Winget.IsId).Distinct(StringComparer.OrdinalIgnoreCase).Take(300).ToList(); }

    /// <summary>A program on this PC, as Windows' own installer lists it.</summary>
    public sealed class WingetApp { public string Name = "", Id = "", Now = "", New = "", Source = ""; /// <summary>The id was too long for the table and got cut off.</summary>
        public bool Cut; }

    /// <summary>Windows' own app installer, "winget". It downloads from each maker's own address and checks what arrives.</summary>
    public static class Winget
    {
        public static bool IsId(string s) => Regex.IsMatch(s ?? "", @"^[\w.+\-]{2,120}$");
        public static string Exe { get { if (!Native.IsWindows) return null; string f = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\WindowsApps\winget.exe"); try { return File.Exists(f) || (File.GetAttributes(f) & FileAttributes.ReparsePoint) != 0 ? f : null; } catch { return null; } } }

        static int Wide(char c) => c >= 0x1100 && (c <= 0x115F || c >= 0x2E80 && c <= 0xA4CF || c >= 0xAC00 && c <= 0xD7A3 || c >= 0xF900 && c <= 0xFAFF || c >= 0xFE30 && c <= 0xFE6F || c >= 0xFF00 && c <= 0xFF60 || c >= 0xFFE0 && c <= 0xFFE6) ? 2 : 1;
        /// <summary>The part of a line between two columns on the screen. Some letters are two columns wide.</summary>
        static string Slice(string s, int from, int to) { var b = new StringBuilder(); int at = 0; foreach (char c in s) { if (at >= to) break; if (at >= from) b.Append(c); at += Wide(c); } return b.ToString().Trim(); }

        /// <summary>
        /// Reads its tables. The column names are in the language of Windows, so only their places count: name, id, version,
        /// (new version,) source. There can be more than one table.
        /// </summary>
        public static List<WingetApp> Table(string output, bool updates)
        {
            var r = new List<WingetApp>(); var lines = (output ?? "").Split('\n').Select(l => { l = l.TrimEnd('\r', ' '); int i = l.LastIndexOf('\r'); return i >= 0 ? l.Substring(i + 1) : l; }).ToList(); // before a \r is a progress bar that was drawn over
            for (int i = 1; i < lines.Count; i++)
            {
                if (!Regex.IsMatch(lines[i], @"^-{20,}$")) continue; var head = lines[i - 1]; var at = new List<int>(); int x = 0; bool gap = true; foreach (char c in head) { if (c == ' ') gap = true; else { if (gap) at.Add(x); gap = false; } x += Wide(c); } if (at.Count < 3) continue;
                for (i++; i < lines.Count && lines[i].Length > 0; i++)
                {
                    string l = lines[i]; if (Regex.IsMatch(l, "^-{20,}$")) { i -= 2; break; } string C(int k) => k >= at.Count ? "" : Slice(l, at[k], k + 1 < at.Count ? at[k + 1] : int.MaxValue); var a = new WingetApp { Name = C(0), Id = C(1), Now = C(2) }; if (at.Count >= 5) { a.New = C(3); a.Source = C(4); } else if (updates && at.Count == 4) a.New = C(3); else a.Source = C(3);
                    a.Cut = a.Id.EndsWith("…", StringComparison.Ordinal); if (a.Cut) a.Id = a.Id.TrimEnd('…'); if (!IsId(a.Id) || a.Id.IndexOf(' ') >= 0 || updates && (a.New.Length == 0 || !Regex.IsMatch(a.New, @"\d"))) continue; if (r.All(y => y.Id != a.Id)) r.Add(a);
                }
            }
            return r;
        }

        /// <summary>Runs it without a window. Null when it can't be started.</summary>
        public static string Run(string args, out int code, int ms = 90000)
        {
            code = -1; string exe = Exe; if (exe == null) return null; var psi = new ProcessStartInfo(exe, args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8 };
            using (var p = new Process { StartInfo = psi }) { var b = new StringBuilder(); p.OutputDataReceived += (s, e) => { if (e.Data != null) lock (b) b.Append(e.Data).Append('\n'); }; p.ErrorDataReceived += (s, e) => { }; p.Start(); p.BeginOutputReadLine(); p.BeginErrorReadLine(); if (!p.WaitForExit(ms)) { try { p.Kill(); } catch { } return null; } p.WaitForExit(); code = p.ExitCode; lock (b) return b.ToString(); }
        }
        const string Quiet = " --accept-source-agreements --disable-interactivity";
        public static List<WingetApp> Updates(out bool ok) { string t = Run("upgrade" + Quiet, out int code); ok = t != null; return Table(t, true); }
        public static List<WingetApp> All() => Table(Run("list" + Quiet, out _), false);
        /// <summary>Exactly this one. A cut-off id is looked up by its beginning, and winget refuses when that isn't enough.</summary>
        public static string Command(WingetApp a, bool install) => (install ? "install" : "upgrade") + " --id " + a.Id + (a.Cut ? "" : " --exact") + " --silent --accept-package-agreements" + (a.Source == "msstore" ? " --source msstore" : " --source winget") + Quiet;

        /// <summary>What its number means, in words. Empty when it worked.</summary>
        public static string Say(int code)
        {
            switch (unchecked((uint)code))
            {
                case 0: return ""; case 0x8A15002B: return "Already up to date"; case 0x8A150101: case 0x8A150111: return "It's open. Close it, then try again"; case 0x8A150102: return "Another installer is running. Try again in a moment"; case 0x8A150103: return "A file is in use. Close the program first";
                case 0x8A150105: return "The drive is full"; case 0x8A150107: case 0x8A150008: return "The download didn't work"; case 0x8A150109: case 3010: case 1641: return "Restart Windows to finish"; case 0x8A15010A: return "Restart Windows, then try again"; case 0x8A15010D: case 0x8A15010E: return "It's already there"; case 0x8A15010F: return "This PC's rules don't allow it"; case 0x8A150114: return "It has to be updated from inside the program"; case 0x8A15010C: case 1602: case 1223: case 0x800704C7: return "You stopped it"; case 0x8A150014: return "It isn't in the list anymore"; case 0x8A150011: return "The download was damaged, so it wasn't used"; case 0x8A150056: return "This one can't be installed as administrator"; case 0x8A15004F: return "A newer version is already there";
                default: return "It didn't work (0x" + code.ToString("X8") + ")";
            }
        }
        /// <summary>It's in, whatever else the number says.</summary>
        public static bool Fine(int code) { uint c = unchecked((uint)code); return c == 0 || c == 0x8A15002B || c == 0x8A150109 || c == 0x8A15010D || c == 0x8A15010E || c == 3010 || c == 1641 || c == 0x8A15004F; }
    }

    public sealed class ProgramsPage : FlowPage
    {
        public static readonly (string group, string name, string id)[] Fresh =
        {
            ("Games", "Steam", "Valve.Steam"), ("Games", "Epic Games", "EpicGames.EpicGamesLauncher"), ("Games", "EA app", "ElectronicArts.EADesktop"), ("Games", "Ubisoft Connect", "Ubisoft.Connect"), ("Games", "GOG Galaxy", "GOG.Galaxy"),
            ("Friends and music", "Discord", "Discord.Discord"), ("Friends and music", "TeamSpeak", "TeamSpeakSystems.TeamSpeakClient"), ("Friends and music", "Spotify", "Spotify.Spotify"),
            ("Streaming", "OBS Studio", "OBSProject.OBSStudio"), ("Streaming", "ShareX", "ShareX.ShareX"), ("Streaming", "VLC", "VideoLAN.VLC"),
            ("Tools", "MSI Afterburner", "Guru3D.Afterburner"), ("Tools", "7-Zip", "7zip.7zip"), ("Tools", "Logitech G HUB", "Logitech.GHUB"), ("Tools", "Notepad++", "Notepad++.Notepad++"),
            ("Browsers", "Chrome", "Google.Chrome"), ("Browsers", "Firefox", "Mozilla.Firefox"), ("Browsers", "Brave", "Brave.Brave"),
            ("Games need these", "Visual C++, 64-bit", "Microsoft.VCRedist.2015+.x64"), ("Games need these", "Visual C++, 32-bit", "Microsoft.VCRedist.2015+.x86"), ("Games need these", "DirectX", "Microsoft.DirectX"),
        };
        sealed class Job { public WingetApp App; public bool Install; /// <summary>0 waiting, 1 busy, 2 done, 3 didn't work.</summary>
            public int State; public string Say = ""; }

        static ProgramSettings T => Ctl.Settings.Programs; static List<WingetApp> updates, all; static bool looking, failed, demo; static DateTime at; static readonly List<Job> jobs = new List<Job>(); static bool working; static readonly HashSet<string> ticked = new HashSet<string>(); readonly System.Windows.Forms.Timer spin = new System.Windows.Forms.Timer { Interval = 50 };
        public ProgramsPage() { Title = "Programs"; Subtitle = "Updates for everything you have, and one list to set up a fresh PC."; Split = .56f; spin.Tick += (s, e) => { if (!Showing(PageId.Programs) || !working && !looking) spin.Stop(); Ui.Invalidate(); }; }
        public static void Demo(List<WingetApp> u, List<WingetApp> a, bool busy = false) { demo = true; updates = u; all = a; at = DateTime.UtcNow; jobs.Clear(); working = busy; if (busy && u.Count > 2) { jobs.Add(new Job { App = u[0], State = 2 }); jobs.Add(new Job { App = u[1], State = 1 }); jobs.Add(new Job { App = u[2] }); } }
        static void Again() { if (Ui.Form.Current == PageId.Programs) ((ProgramsPage)Ui.Form.CurrentPage).Rebuild(); }

        void Look(bool now = false)
        {
            if (demo || looking || working || !Native.IsWindows || Winget.Exe == null || !now && updates != null && (DateTime.UtcNow - at).TotalMinutes < 30) return; looking = true; spin.Start();
            BoostPage.Work(() => { bool ok = false; List<WingetApp> u = null, a = null; try { u = Winget.Updates(out ok); a = Winget.All(); } catch (Exception ex) { Program.Log(ex, quiet: true); } return () => { looking = false; failed = !ok; if (u != null) updates = u; if (a != null && a.Count > 0) all = a; at = DateTime.UtcNow; jobs.RemoveAll(j => j.State == 2); Again(); }; });
        }

        static Job JobOf(string id) => jobs.LastOrDefault(j => j.App.Id == id);
        static bool Have(string id) => (all ?? new List<WingetApp>()).Any(a => a.Id.Equals(id, StringComparison.OrdinalIgnoreCase) || a.Cut && id.StartsWith(a.Id, StringComparison.OrdinalIgnoreCase)) || jobs.Any(j => j.Install && j.State == 2 && j.App.Id == id);
        void Add_(IEnumerable<WingetApp> l, bool install)
        {
            if (demo) return; if (Ctl.Runs.Running.Length > 0) { Ui.Form.ShowToast("Close " + GameWatch.Pretty(Ctl.Runs.Running) + " first"); return; }
            foreach (var a in l) { var j = JobOf(a.Id); if (j != null && j.State < 2) continue; jobs.RemoveAll(x => x.App.Id == a.Id); jobs.Add(new Job { App = a, Install = install }); } Rebuild(); Next();
        }
        void Next()
        {
            if (working) return; var j = jobs.FirstOrDefault(x => x.State == 0); if (j == null) { int bad = jobs.Count(x => x.State == 3); if (jobs.Count > 0) Ctl.ShowOsd(bad == 0 ? "Programs are up to date" : "Programs", bad == 0 ? jobs.Count + " done" : bad + " didn't work, see the list", bad == 0 ? Theme.Green : Theme.Amber, -1, 5000); at = default; return; }
            working = true; j.State = 1; spin.Start(); BoostPage.Work(() => { int code = -1; try { if (Winget.Run(Winget.Command(j.App, j.Install), out code, 30 * 60000) == null) code = unchecked((int)0x80004005); } catch (Exception ex) { Program.Log(ex, quiet: true); } return () => { working = false; j.State = Winget.Fine(code) ? 2 : 3; j.Say = Winget.Say(code); if (Ui.Form.Current == PageId.Programs) { ((ProgramsPage)Ui.Form.CurrentPage).Rebuild(); } Next(); }; });
        }

        /// <summary>The headline and the big button.</summary>
        sealed class Head : Widget
        {
            readonly Button go, look; readonly ProgramsPage p; public Head(ProgramsPage p) { this.p = p; go = Add(new Button { TextFn = () => working ? "Updating…" : "Update all", Icon = Icons.Export, IconSize = 16, Style = BtnStyle.Primary, EnabledWhen = () => !working && !looking && Open().Count > 0, OnClick = All }); look = Add(new Button { TextFn = () => looking ? "Looking…" : "Look again", Style = BtnStyle.Secondary, EnabledWhen = () => !looking && !working && Winget.Exe != null, OnClick = () => p.Look(true) }); }
            void All() { var l = Open(); Ui.Form.Confirm("Update " + (l.Count == 1 ? l[0].Name : l.Count + " programs"), "They come straight from their makers, one after another, and installing them accepts their terms. Windows may ask for permission. Programs that are open can close, so save your work first.", "Update", () => p.Add_(l, false)); }
            public void Layout(RectangleF r) { Bounds = r; go.Bounds = new RectangleF(r.Right - 24 * S - 140 * S, r.Y + 34 * S, 140 * S, 42 * S); look.Bounds = new RectangleF(go.Bounds.X - 124 * S, r.Y + 34 * S, 116 * S, 42 * S); }
            protected override void PaintSelf(Graphics g)
            {
                var r = Bounds; Theme.Card(g, r, 20); int n = Open().Count; string t, d; Color c = Theme.Text; if (Native.IsWindows && Winget.Exe == null) { t = "Windows' installer isn't there"; d = "It's called App Installer and free in the Microsoft Store."; c = Theme.Amber; } else if (working) { int done = jobs.Count(j => j.State > 1); t = "Updating " + (jobs.FirstOrDefault(j => j.State == 1)?.App.Name ?? "…"); d = (done + 1) + " of " + jobs.Count + ". You can keep using the PC."; }
                else if (looking || updates == null) { t = "Looking for updates…"; d = "Windows asks for every program you have. That takes a few seconds."; } else if (failed) { t = "Windows' installer didn't answer"; d = "Check your internet and look again."; c = Theme.Amber; } else { t = n == 0 ? "Everything is up to date" : n == 1 ? "1 program has an update" : n + " programs have an update"; d = n == 0 ? "Looked at " + (all?.Count ?? 0) + " programs." : "New versions close security holes and fix crashes."; c = n == 0 ? Theme.Green : Theme.Text; }
                float w = look.Bounds.X - r.X - 40 * S; Theme.Txt(g, t, Theme.F(21, semibold: true), c, new RectangleF(r.X + 26 * S, r.Y + 24 * S, w, 30 * S)); Theme.Txt(g, d, Theme.F(13.5f), Theme.TextMuted, new RectangleF(r.X + 26 * S, r.Y + 57 * S, w, 22 * S));
            }
        }
        static List<WingetApp> Open() => (updates ?? new List<WingetApp>()).Where(a => !T.Skip.Contains(a.Id, StringComparer.OrdinalIgnoreCase) && JobOf(a.Id)?.State != 2).ToList();

        sealed class AppRow : Row
        {
            readonly WingetApp a; readonly Button go, more; public AppRow(ProgramsPage p, WingetApp a)
            {
                this.a = a; Name = a.Name; H = 58; go = Add(new Button { Text = "Update", Style = BtnStyle.Secondary, OnClick = () => p.Add_(new[] { a }, false) }); more = Add(new Button { Icon = Icons.More, IconSize = 17, Style = BtnStyle.Ghost, OnClick = () => { var m = Ui.Form.NewMenu(); m.Items.Add("Leave this one alone", null, (s, e) => { T.Skip.Add(a.Id); Ctl.SaveSoon(); p.Rebuild(); }); Ui.Form.ShowMenu(m, new PointF(more.Bounds.X, more.Bounds.Bottom + 4 * S)); } });
            }
            public override void Layout(RectangleF r) { Bounds = r; var j = JobOf(a.Id); go.Visible = j == null || j.State == 3; more.Visible = go.Visible; more.Bounds = new RectangleF(r.Right - 34 * S, r.Y + 12 * S, 34 * S, 34 * S); go.Bounds = new RectangleF(more.Bounds.X - 92 * S, r.Y + 12 * S, 88 * S, 34 * S); }
            protected override void PaintSelf(Graphics g)
            {
                var r = Bounds; var j = JobOf(a.Id); float w = r.Width - 140 * S; Theme.Txt(g, a.Name, Theme.F(14), Theme.Text, new RectangleF(r.X, r.Y + 9 * S, w, 20 * S)); string sub = j != null && j.Say.Length > 0 ? j.Say : (a.Now.Length > 0 && !a.Now.StartsWith("Unknown", StringComparison.Ordinal) ? a.Now + "  →  " : "") + a.New; Theme.Txt(g, sub, Theme.F(12.5f), j?.State == 3 ? Theme.Amber : Theme.TextMuted, new RectangleF(r.X, r.Y + 30 * S, r.Width - (go.Visible ? 140 : 90) * S, 19 * S));
                if (j == null || j.State == 3) return; var at = new RectangleF(r.Right - 28 * S, r.Y + 17 * S, 24 * S, 24 * S); if (j.State == 2) Icons.Check(g, at, Theme.Green); else if (j.State == 0) Theme.Txt(g, "Next", Theme.F(12.5f), Theme.TextDim, new RectangleF(r.Right - 80 * S, r.Y, 80 * S, r.Height), Theme.H.Right);
                else using (var p = new Pen(Theme.Accent, 2.6f * S) { StartCap = System.Drawing.Drawing2D.LineCap.Round, EndCap = System.Drawing.Drawing2D.LineCap.Round }) { var o = RectangleF.Inflate(at, -3 * S, -3 * S); g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias; g.DrawArc(p, o.X, o.Y, o.Width, o.Height, Environment.TickCount / 3 % 360, 240); }
            }
        }

        /// <summary>One line of chips: what's there already is green and can't be ticked.</summary>
        sealed class Chips : Row
        {
            sealed class Chip : Widget
            {
                public string Text, Id; public override bool Interactive => !Have(Id) && JobOf(Id)?.State != 1; public override void Click() { if (!ticked.Remove(Id)) ticked.Add(Id); Ui.Invalidate(); } public override string Tooltip => Have(Id) ? "Already on this PC" : JobOf(Id)?.State == 3 ? JobOf(Id).Say : null;
                protected override void PaintSelf(Graphics g)
                {
                    bool have = Have(Id), on = ticked.Contains(Id); var j = JobOf(Id); var c = have ? Theme.Green : j?.State == 3 ? Theme.Amber : Theme.Accent; bool lit = have || on || j != null; Theme.FillRound(g, Bounds, 9 * S, lit ? Theme.WithAlpha(c, have ? 26 : 44) : Theme.White((int)(8 + 12 * HoverT))); Theme.StrokeRound(g, Bounds, 9 * S, lit ? Theme.WithAlpha(c, have ? 90 : 210) : Theme.White((int)(20 + 24 * HoverT)), Math.Max(1, S));
                    float i = 14 * S; if (have) Icons.Check(g, new RectangleF(Bounds.X + 10 * S, Bounds.Y + (Bounds.Height - i) / 2, i, i), Theme.Green); Theme.Txt(g, j?.State == 1 ? Text + "…" : Text, Theme.F(12.5f, semibold: on), have ? Theme.TextMuted : on ? Theme.AccentLight : Theme.Mix(Theme.TextMuted, Theme.Text, HoverT), new RectangleF(Bounds.X + (have ? 28 : 12) * S, Bounds.Y, Bounds.Width - (have ? 34 : 24) * S, Bounds.Height), have ? Theme.H.Left : Theme.H.Center);
                }
            }
            readonly string label; public Chips(string label, IEnumerable<(string name, string id)> l) { this.label = Name = label; foreach (var (n, i) in l) Add(new Chip { Text = n, Id = i }); }
            float Place(float x0, float y0, float w) { float x = x0, y = y0 + 26 * S; foreach (Chip c in Children) { float cw = Theme.Measure(c.Text, Theme.F(12.5f, semibold: true)).Width + 42 * S; if (x > x0 && x + cw > x0 + w) { x = x0; y += 40 * S; } c.Bounds = new RectangleF(x, y, cw, 34 * S); x += cw + 7 * S; } return y + 46 * S - y0; }
            public override float Measure(float w) { H = Place(0, 0, w) / S; return H * S; } public override void Layout(RectangleF r) { Bounds = r; Place(r.X, r.Y, r.Width); }
            protected override void PaintSelf(Graphics g) => Theme.Txt(g, label, Theme.F(12.5f), Theme.TextMuted, new RectangleF(Bounds.X, Bounds.Y + 4 * S, Bounds.Width, 18 * S));
        }

        protected override void BuildCards()
        {
            Look(); var head = new Head(this); SetTop(head, w => 110 * S, head.Layout);
            if (Native.IsWindows && Winget.Exe == null) { var no = Card(0, "First", "Get App Installer", Icons.Export, Theme.Amber); no.AddRow(new ControlRow("Open its Store page", () => "Install it, then come back here.", new Button { Text = "Open", Style = BtnStyle.Primary, OnClick = () => BoostPage.OpenSettings("ms-windows-store://pdp/?ProductId=9NBLGGH4NNS1") }, 100, 36)); return; }
            var show = (updates ?? new List<WingetApp>()).Where(a => !T.Skip.Contains(a.Id, StringComparer.OrdinalIgnoreCase)).ToList(); var up = Card(0, "Updates", updates == null ? "One moment" : show.Count == 0 ? "Nothing to do" : show.Count == 1 ? "1 program" : show.Count + " programs", Icons.Export, Theme.Accent); foreach (var a in show) up.AddRow(new AppRow(this, a)); if (show.Count == 0) up.AddRow(new ControlRow(updates == null ? "Looking…" : "All up to date", () => "Store apps and Windows itself update on their own.", new Label(), 1, 1));
            up.FooterNote = () => "Through winget, Windows' own installer: the same files as from each maker's site, checked before they run.";
            if (T.Skip.Count > 0) { var skip = Card(0, "Left alone", T.Skip.Count == 1 ? "1 program" : T.Skip.Count + " programs", Icons.Shield, Theme.Blue); foreach (var x in T.Skip.ToList()) { var id = x; string n = (updates ?? new List<WingetApp>()).Concat(all ?? new List<WingetApp>()).FirstOrDefault(a => a.Id == id)?.Name ?? id; skip.AddRow(new ControlRow(n, null, new Button { Text = "Update it again", Style = BtnStyle.Ghost, OnClick = () => { T.Skip.Remove(id); Ctl.SaveSoon(); Rebuild(); } }, 140, 36)); } }
            var set = Card(1, "Fresh PC", "Set it up in one go", Icons.Star, Theme.Green); foreach (var gr in Fresh.GroupBy(f => f.group)) set.AddRow(new Chips(gr.Key, gr.Select(f => (f.name, f.id))));
            set.AddRow(new ControlRow("Install what's ticked", () => { int n = ticked.Count(i => !Have(i)); return n == 0 ? "Tick what you want. Green ones are already here." : n == 1 ? "1 program" : n + " programs, one after another"; }, new Button { Text = "Install", Icon = Icons.Export, IconSize = 15, Style = BtnStyle.Primary, EnabledWhen = () => !working && ticked.Any(i => !Have(i)), OnClick = () =>
            {
                var l = Fresh.Where(f => ticked.Contains(f.id) && !Have(f.id)).Select(f => new WingetApp { Name = f.name, Id = f.id, Source = "winget" }).ToList(); Ui.Form.Confirm("Install " + (l.Count == 1 ? l[0].Name : l.Count + " programs"), string.Join(", ", l.Select(a => a.Name)) + ". Installing them accepts their terms, and Windows may ask for permission.", "Install", () => { Add_(l, true); ticked.Clear(); });
            } }, 120, 38));
        }
        public override void Release() => spin.Dispose();
    }
}
