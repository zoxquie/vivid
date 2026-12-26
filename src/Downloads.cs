using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace Vivid
{
    /// <summary>A launcher that was closed for the game and is opened again afterwards.</summary>
    public sealed class HeldLauncher { public string Id { get; set; } = ""; public string Path { get; set; } = ""; }
    public sealed class DownloadSettings
    {
        public bool Guard { get; set; } public bool Tell { get; set; } = true;
        /// <summary>Launchers it never touches.</summary>
        public List<string> Keep { get; set; } = new List<string>();
        /// <summary>When everything is finished: 0 nothing, 1 sleep, 2 shut down. Once, then it's 0 again.</summary>
        public int Then { get; set; }
        public List<HeldLauncher> Owed { get; set; } = new List<HeldLauncher>();
        public void Sanitize() { Then = Math.Max(0, Math.Min(2, Then)); Keep = (Keep ?? new List<string>()).Where(k => Launcher.Of(k) != null).Distinct().ToList(); Owed = (Owed ?? new List<HeldLauncher>()).Where(o => o != null && Launcher.Of(o.Id) != null && Regex.IsMatch(o.Path ?? "", @"^[A-Za-z]:\\[^""<>|?*\r\n]+\.exe$", RegexOptions.IgnoreCase)).Take(8).ToList(); }
    }

    public sealed class Launcher
    {
        public string Id, Name, Main; public string[] Programs; /// <summary>Starts it without its window.</summary>
        public string Quiet = "";
        public static readonly Launcher[] All =
        {
            new Launcher { Id = "Steam", Name = "Steam", Main = "steam", Programs = new[] { "steam" }, Quiet = "-silent" }, new Launcher { Id = "Epic", Name = "Epic Games", Main = "EpicGamesLauncher", Programs = new[] { "EpicGamesLauncher" }, Quiet = "-silent" }, new Launcher { Id = "Battle.net", Name = "Battle.net", Main = "Battle.net", Programs = new[] { "Battle.net", "Agent" } },
            new Launcher { Id = "EA", Name = "EA app", Main = "EADesktop", Programs = new[] { "EADesktop" } }, new Launcher { Id = "Ubisoft", Name = "Ubisoft Connect", Main = "UbisoftConnect", Programs = new[] { "UbisoftConnect", "upc" } }, new Launcher { Id = "GOG", Name = "GOG Galaxy", Main = "GalaxyClient", Programs = new[] { "GalaxyClient" } },
        };
        public static Launcher Of(string id) => All.FirstOrDefault(l => l.Id == id);
        /// <summary>The launcher a game belongs to, from its store or where it's installed. Null when that isn't certain.</summary>
        public static string OwnerOf(string store, string path)
        {
            if (All.Any(l => l.Id == store)) return store; if (store == "Riot" || store == "Roblox") return store; path = path ?? ""; foreach (var (sign, id) in new[] { (@"\steamapps\", "Steam"), (@"\epic games\", "Epic"), (@"\ubisoft game launcher\", "Ubisoft"), (@"\gog galaxy\", "GOG"), (@"\gog games\", "GOG"), (@"\ea games\", "EA"), (@"\electronic arts\", "EA"), (@"\origin games\", "EA"), (@"\riot games\", "Riot"), (@"\roblox\", "Roblox") }) if (path.IndexOf(sign, StringComparison.OrdinalIgnoreCase) >= 0) return id; return null;
        }
    }

    /// <summary>Something that's being downloaded.</summary>
    public sealed class DownloadItem { public string From = "", Name = ""; /// <summary>0 to 1, or -1 when it isn't known.</summary>
        public double Done = -1; public long Total, Got; public bool Paused; }

    /// <summary>The part that looks at programs and files, so tests can use a pretend one.</summary>
    public interface IDownloadSystem
    {
        /// <summary>How much each open launcher has written to disk so far. Those that aren't open are missing.</summary>
        Dictionary<string, long> Written(); List<DownloadItem> Items(); /// <summary>Where its program is, or null when it isn't open.</summary>
        string PathOf(string launcher); void Close(string launcher, string path); void Open(string launcher, string path); void PowerOff(bool sleep);
    }
    public sealed class PretendDownloads : IDownloadSystem
    {
        public readonly Dictionary<string, long> Disk = new Dictionary<string, long>(); public List<DownloadItem> List = new List<DownloadItem>(); public readonly List<string> Did = new List<string>();
        public Dictionary<string, long> Written() => new Dictionary<string, long>(Disk); public List<DownloadItem> Items() => List.ToList(); public string PathOf(string l) => Disk.ContainsKey(l) ? @"C:\x\" + l + ".exe" : null; public void Close(string l, string p) { Did.Add("close " + l); Disk.Remove(l); } public void Open(string l, string p) { Did.Add("open " + l); Disk[l] = 0; } public void PowerOff(bool s) => Did.Add(s ? "sleep" : "off");
    }

    public sealed class WindowsDownloads : IDownloadSystem
    {
        [StructLayout(LayoutKind.Sequential)] struct Io { public ulong R, W, O, Rb, Wb, Ob; }
        [DllImport("kernel32.dll")] static extern bool GetProcessIoCounters(IntPtr h, out Io c); [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access, bool inherit, int pid); [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageNameW(IntPtr h, uint flags, System.Text.StringBuilder name, ref int size);

        public Dictionary<string, long> Written()
        {
            var r = new Dictionary<string, long>(); foreach (var l in Launcher.All) foreach (var n in l.Programs) foreach (var p in Process.GetProcessesByName(n)) using (p) { var h = OpenProcess(0x1000, false, p.Id); if (h == IntPtr.Zero) continue; try { if (!GetProcessIoCounters(h, out var c)) continue; r.TryGetValue(l.Id, out long was); r[l.Id] = was + (long)c.Wb; } finally { CloseHandle(h); } } return r;
        }
        public string PathOf(string id) { var l = Launcher.Of(id); foreach (var n in l.Programs) foreach (var p in Process.GetProcessesByName(n)) using (p) { if (n != l.Main && id != "Ubisoft") continue; var h = OpenProcess(0x1000, false, p.Id); if (h == IntPtr.Zero) continue; try { var b = new System.Text.StringBuilder(600); int k = 600; if (QueryFullProcessImageNameW(h, 0, b, ref k)) return b.ToString(); } finally { CloseHandle(h); } } return null; }

        /// <summary>Steam has its own way out. The others are asked first, and closed when they only hide in the corner. Downloads go on where they were.</summary>
        public void Close(string id, string path)
        {
            if (id == "Steam") { using (Process.Start(new ProcessStartInfo(path, "-shutdown") { UseShellExecute = false })) { } return; } var l = Launcher.Of(id);
            foreach (var n in l.Programs) foreach (var p in Process.GetProcessesByName(n)) using (p) try { p.CloseMainWindow(); } catch { } Thread.Sleep(2500); foreach (var n in l.Programs) foreach (var p in Process.GetProcessesByName(n)) using (p) try { p.Kill(); } catch { }
        }
        public void Open(string id, string path) { if (!File.Exists(path)) return; var l = Launcher.Of(id); using (Process.Start(new ProcessStartInfo(path, l.Quiet) { UseShellExecute = true, WindowStyle = ProcessWindowStyle.Minimized, WorkingDirectory = Path.GetDirectoryName(path) })) { } }
        public void PowerOff(bool sleep) { if (sleep) Application.SetSuspendState(PowerState.Suspend, false, false); else using (Process.Start(new ProcessStartInfo("shutdown.exe", "/s /t 3") { UseShellExecute = false, CreateNoWindow = true })) { } }

        static List<string> libs; static DateTime libsAt; static string folder; /// <summary>Steam's notes, read again only when they changed.</summary>
        static readonly Dictionary<string, (long mark, DownloadItem item)> notes = new Dictionary<string, (long, DownloadItem)>();
        public List<DownloadItem> Items()
        {
            var r = new List<DownloadItem>(); if (libs == null || (DateTime.UtcNow - libsAt).TotalMinutes > 5) { libsAt = DateTime.UtcNow; libs = new List<string>(); string steam = Library.SteamPlace(); if (steam.Length > 0) { libs.Add(steam); try { foreach (Match m in Regex.Matches(File.ReadAllText(Path.Combine(steam, "steamapps", "libraryfolders.vdf")), "\"path\"\\s*\"([^\"]*)\"")) libs.Add(m.Groups[1].Value.Replace("\\\\", "\\")); } catch { } } libs = libs.Select(l => l.TrimEnd('\\')).Distinct(StringComparer.OrdinalIgnoreCase).ToList(); }
            foreach (var l in libs) { FileInfo[] files; try { files = new DirectoryInfo(Path.Combine(l, "steamapps")).GetFiles("appmanifest_*.acf"); } catch { continue; } foreach (var f in files) { try { if (f.Length > 200000) continue; long mark = f.LastWriteTimeUtc.Ticks ^ f.Length; if (!notes.TryGetValue(f.FullName, out var was) || was.mark != mark) notes[f.FullName] = was = (mark, Downloads.Steam(File.ReadAllText(f.FullName))); if (was.item != null) r.Add(was.item); } catch { } } }
            if (folder == null) { folder = ""; try { using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders")) folder = Environment.ExpandEnvironmentVariables(k?.GetValue("{374DE290-123F-4565-9164-39C4925E467B}") as string ?? @"%USERPROFILE%\Downloads"); } catch { } }
            try { if (folder.Length > 0) foreach (var f in new DirectoryInfo(folder).GetFiles()) if (Regex.IsMatch(f.Extension, @"^\.(crdownload|part|opdownload|partial)$", RegexOptions.IgnoreCase)) { f.Refresh(); long n = f.Length; try { using (var s = new FileStream(f.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) n = s.Length; } catch { } string name = Path.GetFileNameWithoutExtension(f.Name); r.Add(new DownloadItem { From = "Browser", Name = name.StartsWith("Unconfirmed", StringComparison.Ordinal) ? "A file" : name, Got = n }); } } catch { }
            return r;
        }
    }

    /// <summary>
    /// Keeps big downloads out of a game and can turn the PC off once they're done. A launcher that's downloading while you
    /// play something from another store is closed and opened again after the game. The game's own launcher is never touched.
    /// </summary>
    public sealed class Downloads : IDisposable
    {
        public const long Busy = 1 << 20; const int Every = 4;
        readonly AppController ctl; public readonly IDownloadSystem Sys; readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = Every * 1000 }; int looking; Dictionary<string, long> before; DateTime at; readonly Dictionary<string, int> hot = new Dictionary<string, int>();
        public List<DownloadItem> Now = new List<DownloadItem>(); /// <summary>Bytes a second each launcher writes.</summary>
        public Dictionary<string, double> Speed = new Dictionary<string, double>(); public bool Looked; Dictionary<string, long> had = new Dictionary<string, long>(); LayeredWindow box; int left; readonly System.Windows.Forms.Timer count = new System.Windows.Forms.Timer { Interval = 1000 };
        public Downloads(AppController c, IDownloadSystem sys) { ctl = c; Sys = sys; timer.Tick += (s, e) => Look(); count.Tick += (s, e) => Count(); }
        DownloadSettings S => ctl.Settings.Downloads; bool Watched => Ui.Form?.Current == PageId.Downloads && Ui.Form.Visible && Ui.Form.WindowState != FormWindowState.Minimized;
        public bool Needed => S.Then > 0 || S.Guard && ctl.Runs.Running.Length > 0 || Watched;

        /// <summary>A download out of Steam's note about a game. Null when it's complete.</summary>
        public static DownloadItem Steam(string text)
        {
            long N(string k) { var m = Regex.Match(text, "\"" + k + "\"\\s*\"(\\d+)\"", RegexOptions.IgnoreCase); return m.Success && long.TryParse(m.Groups[1].Value, out long v) ? v : 0; } long flags = N("StateFlags"), all = N("BytesToDownload"), got = N("BytesDownloaded"); if ((flags & 2) == 0 || all <= 0) return null; string name = Regex.Match(text, "\"name\"\\s*\"([^\"]*)\"", RegexOptions.IgnoreCase).Groups[1].Value;
            // 256: running, 512: paused. Everything downloaded can still mean it's being put in place.
            long put = N("BytesToStage"), did = N("BytesStaged"); if (got >= all && did >= put) return null; return new DownloadItem { From = "Steam", Name = Library.Clean(name), Total = all, Got = got, Done = put > 0 && got >= all ? did / (double)put : got / (double)all, Paused = (flags & 512) != 0 || (flags & (256 | 1024 | 1048576 | 2097152)) == 0 };
        }

        public void Sync() { if (Needed) { if (!timer.Enabled && Native.IsWindows) { timer.Start(); Look(); } } else { timer.Stop(); before = null; hot.Clear(); } }
        void Look()
        {
            if (!Needed) { Sync(); return; } if (Interlocked.Exchange(ref looking, 1) == 1) return; bool names = Watched || S.Then > 0; // while you play, only who's busy counts: nothing is read from the drive
            ThreadPool.QueueUserWorkItem(_ => { Dictionary<string, long> w = null; List<DownloadItem> l = null; try { w = Sys.Written(); l = names ? Sys.Items() : new List<DownloadItem>(); } catch (Exception ex) { Program.Log(ex, quiet: true); } looking = 0; if (w != null && l != null) ctl.Later(() => Took(w, l, DateTime.UtcNow)); });
        }

        internal void Took(Dictionary<string, long> w, List<DownloadItem> items, DateTime now)
        {
            double sec = before == null ? 0 : Math.Max(.5, (now - at).TotalSeconds); var sp = new Dictionary<string, double>(); if (before != null) foreach (var p in w) sp[p.Key] = before.TryGetValue(p.Key, out long b) && p.Value >= b ? (p.Value - b) / sec : 0; if (sec > 0) sp["Browser"] = items.Where(i => i.From == "Browser").Sum(i => had.TryGetValue(i.Name, out long g) && i.Got > g ? (i.Got - g) / sec : 0);
            had = items.Where(i => i.From == "Browser").GroupBy(i => i.Name).ToDictionary(g => g.Key, g => g.First().Got); before = w; at = now; Now = items; Speed = sp; Looked = true; if (S.Guard && ctl.Runs.Running.Length > 0) Hold(); Finish(now); if (Watched) (Ui.Form.CurrentPage as DownloadsPage)?.Fresh();
        }

        // ---------------- while you play ----------------

        string Owner() { string g = ctl.Runs.Running; var f = Library.Everything?.FirstOrDefault(x => string.Equals(x.Program, g, StringComparison.OrdinalIgnoreCase)); return Launcher.OwnerOf(f?.Store ?? "", f?.Path ?? ctl.Runs.SetupFor(g).Path); }
        void Hold()
        {
            string own = Owner(); foreach (var l in Launcher.All)
            {
                if (!Speed.TryGetValue(l.Id, out double v) || v < Busy) { hot[l.Id] = 0; continue; } hot.TryGetValue(l.Id, out int n); hot[l.Id] = ++n; if (n < 3 || own == null || own == l.Id || S.Keep.Contains(l.Id) || S.Owed.Any(o => o.Id == l.Id)) continue; // three looks in a row: not just a small update
                string path = Sys.PathOf(l.Id); if (path == null) continue; S.Owed.Add(new HeldLauncher { Id = l.Id, Path = path }); ctl.SaveNow(); hot[l.Id] = 0; string id = l.Id; if (Native.IsWindows) ThreadPool.QueueUserWorkItem(_ => { try { Sys.Close(id, path); } catch (Exception ex) { Program.Log(ex, quiet: true); } }); else Sys.Close(id, path);
                if (S.Tell) ctl.ShowOsd(l.Name + " waits", "it was downloading, and opens again after the game", Theme.Blue, -1, 4500);
            }
        }
        /// <summary>The game closed, or this app starts and finds something left over.</summary>
        public void Release()
        {
            var l = S.Owed.ToList(); if (l.Count > 0) { S.Owed.Clear(); ctl.SaveNow(); void Go() { foreach (var o in l) try { if (Sys.PathOf(o.Id) == null) Sys.Open(o.Id, o.Path); } catch (Exception ex) { Program.Log(ex, quiet: true); } } if (Native.IsWindows) ThreadPool.QueueUserWorkItem(_ => { Thread.Sleep(3000); Go(); }); else Go(); if (S.Tell) ctl.ShowOsd("Downloads go on", string.Join(", ", l.Select(o => Launcher.Of(o.Id).Name)), Theme.Green, -1, 3500); } Sync();
        }

        // ---------------- when they're finished ----------------

        bool seen; DateTime quiet; public bool Seen => seen; public int Countdown => left;
        public void Arm(int then) { S.Then = then; seen = false; quiet = default; Stop(); ctl.SaveSoon(); Sync(); }
        void Finish(DateTime now)
        {
            if (S.Then == 0 || left > 0) return; bool busy = Speed.Values.Any(v => v > 150 * 1024) && (Now.Any(i => !i.Paused) || Speed.Any(p => p.Key != "Browser" && p.Value > Busy)), open = Now.Any(i => i.From == "Steam" && !i.Paused);
            if (busy || ctl.Runs.Running.Length > 0) { if (busy) seen = true; quiet = default; return; } if (!seen) return; if (quiet == default) { quiet = now; return; } double min = (now - quiet).TotalMinutes; if (min < 3 || open && min < 20) return; // a short break or a slow server isn't the end
            left = 60; count.Start(); Draw();
        }
        void Stop() { left = 0; count.Stop(); box?.Hide(); }
        void Cancel() { bool sleep = S.Then == 1; Arm(0); ctl.ShowOsd("The PC stays on", "", Theme.Green); ctl.RaiseChanged(); }
        internal void Count()
        {
            if (left <= 0) return; if (ctl.Runs.Running.Length > 0) { Cancel(); return; } if (--left > 0) { Draw(); return; } bool sleep = S.Then == 1; Arm(0); ctl.SaveNow(); try { Sys.PowerOff(sleep); } catch (Exception ex) { Program.Log(ex, quiet: true); }
        }
        sealed class Box : LayeredWindow { public Action Hit; public Box() { ClickThrough = false; Text = AppInfo.Name + " countdown"; Cursor = Cursors.Hand; } protected override void OnMouseDown(MouseEventArgs e) => Hit?.Invoke(); }
        void Draw()
        {
            if (!Native.IsWindows) return; if (box == null) { box = new Box { Hit = Cancel }; var h = box.Handle; } var on = Screen.PrimaryScreen.Bounds; float s = Math.Max(1, on.Height / 1080f); int w = (int)(470 * s), hh = (int)(150 * s);
            using (var b = Picture(w, hh, s, left, S.Then == 1)) { if (!box.Visible) box.Show(); box.SetBitmap(b, on.X + (on.Width - w) / 2, on.Y + (int)(on.Height * .12)); box.KeepOnTop(); }
        }
        public static Bitmap Picture(int w, int h, float s, int left, bool sleep)
        {
            var b = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppPArgb); using (var g = Graphics.FromImage(b)) using (var big = new Font(Covers.Family, 21 * s, FontStyle.Bold, GraphicsUnit.Pixel)) using (var small = new Font(Covers.Family, 14 * s, FontStyle.Regular, GraphicsUnit.Pixel)) using (var btn = new Font(Covers.Family, 14 * s, FontStyle.Bold, GraphicsUnit.Pixel))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias; g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit; using (var p = Theme.Round(new RectangleF(1, 1, w - 2, h - 2), 18 * s)) { using (var br = new SolidBrush(Color.FromArgb(246, Theme.Bg))) g.FillPath(br, p); using (var pn = new Pen(Theme.WithAlpha(Theme.Accent, 170), 1.4f * s)) g.DrawPath(pn, p); }
                using (var t = new SolidBrush(Color.White)) g.DrawString((sleep ? "Going to sleep in " : "Turning off in ") + left + " s", big, t, 22 * s, 20 * s); using (var t = new SolidBrush(Color.FromArgb(170, 255, 255, 255))) g.DrawString("Your downloads are finished.", small, t, 23 * s, 52 * s);
                var r = new RectangleF(22 * s, h - 58 * s, w - 44 * s, 38 * s); using (var p = Theme.Round(r, 10 * s)) using (var br = new SolidBrush(Theme.Accent)) g.FillPath(br, p); using (var t = new SolidBrush(Theme.OnAccent)) using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center }) g.DrawString("Keep it on", btn, t, r, sf);
            }
            return b;
        }
        public void Dispose() { timer.Dispose(); count.Dispose(); box?.Dispose(); }
    }

    public sealed class DownloadsPage : FlowPage
    {
        static DownloadSettings T => Ctl.Settings.Downloads; string shape = ""; public DownloadsPage() { Title = "Downloads"; Subtitle = "Big downloads wait while you play, and the PC can turn off when they're done."; }
        static string Rate(double b) => b < 1024 ? "" : b < 1 << 20 ? Math.Round(b / 1024) + " KB/s" : (b / (1 << 20)).ToString(b < 10 << 20 ? "0.0" : "0", CultureInfo.InvariantCulture) + " MB/s";
        static string Big(long b) => b < 1 << 30 ? Math.Round(b / 1048576.0) + " MB" : (b / 1073741824.0).ToString("0.0", CultureInfo.InvariantCulture) + " GB";
        /// <summary>One line each: what Steam and the browser tell by name, and launchers that are clearly busy.</summary>
        static List<(string name, string sub, double done, double speed, bool paused)> Lines()
        {
            var d = Ctl.Downloads; double V(string k) => d.Speed.TryGetValue(k, out double v) ? v : 0; var l = d.Now.OrderBy(i => i.Paused).ThenByDescending(i => i.Total).Select(i => (i.Name, i.Total > 0 ? Big(Math.Min(i.Got, i.Total)) + " of " + Big(i.Total) + "  ·  " + i.From : Big(i.Got) + " so far  ·  " + i.From, i.Done, i.Paused ? 0 : V(i.From), i.Paused)).ToList();
            foreach (var x in Launcher.All) if (V(x.Id) > Downloads.Busy && l.All(i => !i.Item2.EndsWith(x.Id, StringComparison.Ordinal) || i.Paused)) l.Insert(0, (x.Name, "Downloading or installing something", -1, V(x.Id), false)); return l;
        }
        public void Fresh() { string s = string.Join("|", Lines().Select(l => l.name + l.paused)) + T.Owed.Count + Ctl.Downloads.Looked + T.Then; if (s != shape) { shape = s; Rebuild(); } else Ui.Invalidate(); }

        sealed class Bar : Row
        {
            readonly int i; public Bar(int i) { this.i = i; H = 68; } public override void Layout(RectangleF r) => Bounds = r;
            protected override void PaintSelf(Graphics g)
            {
                var all = Lines(); if (i >= all.Count) return; var l = all[i]; var r = Bounds; Theme.Txt(g, l.name, Theme.F(14), Theme.Text, new RectangleF(r.X, r.Y + 8 * S, r.Width - 110 * S, 20 * S)); Theme.Txt(g, l.paused ? "Paused" : l.speed > 0 ? Rate(l.speed) : "Waiting", Theme.F(13, semibold: true), l.paused || l.speed <= 0 ? Theme.TextMuted : Theme.AccentLight, new RectangleF(r.Right - 110 * S, r.Y + 8 * S, 110 * S, 20 * S), Theme.H.Right);
                Theme.Txt(g, l.sub, Theme.F(12.5f), Theme.TextMuted, new RectangleF(r.X, r.Y + 28 * S, r.Width - 60 * S, 18 * S)); if (l.done >= 0) Theme.Txt(g, Math.Floor(l.done * 100) + "%", Theme.F(12.5f), Theme.TextMuted, new RectangleF(r.Right - 60 * S, r.Y + 28 * S, 60 * S, 18 * S), Theme.H.Right); var b = new RectangleF(r.X, r.Y + 52 * S, r.Width, 6 * S); Theme.FillRound(g, b, 3 * S, Theme.White(20)); var c = l.paused ? Theme.TextDim : Theme.Accent;
                if (l.done >= 0) { float w = Anim.To(this, "w", (float)Math.Min(1, l.done), 6f) * b.Width; if (w > 1) Theme.FillRound(g, new RectangleF(b.X, b.Y, Math.Max(b.Height, w), b.Height), 3 * S, c); } else if (!l.paused && l.speed > 0) Theme.FillRound(g, b, 3 * S, Theme.WithAlpha(c, 120));
            }
        }

        protected override void BuildCards()
        {
            var lines = Lines(); shape = string.Join("|", lines.Select(l => l.name + l.paused)) + T.Owed.Count + Ctl.Downloads.Looked + T.Then; if (Native.IsWindows) Ctl.Downloads.Sync();
            var now = Card(0, "Right now", lines.Count(l => !l.paused && l.speed > 0) is int n && n == 0 ? Ctl.Downloads.Looked ? "Nothing is downloading" : "Looking…" : n == 1 ? "1 download" : n + " downloads", Icons.Export, Theme.Accent); for (int i = 0; i < Math.Min(8, lines.Count); i++) now.AddRow(new Bar(i));
            if (lines.Count == 0) now.AddRow(new ControlRow(Ctl.Downloads.Looked ? "All quiet" : "One moment", () => "Steam, Epic, Battle.net, EA, Ubisoft, GOG and files from your browser show up here.", new Label(), 1, 1)); now.FooterNote = () => lines.Count == 0 ? "" : "The speed is what's written to your drive, so it can differ a little from what the launcher says.";
            var end = Card(0, "Afterwards", "When everything is finished", Icons.Power, Theme.Amber); end.AddRow(new ChoiceRow(null, 3, 38, 3, i => new[] { "Nothing", "Go to sleep", "Turn off" }[i], i => T.Then == i, i => { Ctl.Downloads.Arm(i); Rebuild(); }) { Name = "When everything is finished" });
            end.AddRow(new ControlRow(T.Then == 0 ? "Off" : Ctl.Downloads.Seen ? "Waiting for the last one" : "Ready", () => T.Then == 0 ? "Good for a big one overnight." : Ctl.Downloads.Seen ? "Three quiet minutes after the last download, it counts down from 60. One click keeps the PC on." : "It starts counting once something downloads. This works once, then it's off again.", new Label(), 1, 1)); end.FooterNote = () => "Never while a game runs. Programs with unsaved work can still stop Windows from turning off.";

            var play = Card(1, "While you play", "Hold them back", Icons.Pad, Theme.Green); play.AddRow(SwitchRow("Hold downloads during a game", () => T.Owed.Count > 0 ? "Waiting: " + string.Join(", ", T.Owed.Select(o => Launcher.Of(o.Id).Name)) + "." : "A launcher that's downloading is closed, and opened again after the game. The download goes on where it was.", () => T.Guard, v => { T.Guard = v; Ctl.SaveSoon(); if (!v) Ctl.Downloads.Release(); Ctl.Downloads.Sync(); Rebuild(); }));
            play.AddRow(SwitchRow("Tell me when one waits", null, () => T.Tell, v => { T.Tell = v; Ctl.SaveSoon(); }, () => T.Guard)); play.FooterNote = () => "The launcher your game came from is never closed: a Steam game keeps Steam, and Steam already pauses its own downloads. Discord, browsers and Windows aren't touched either.";
            var who = Card(1, "Launchers", "Which ones may wait", Icons.Shelf, Theme.Blue); foreach (var x in Launcher.All) { var l = x; who.AddRow(SwitchRow(l.Name, null, () => !T.Keep.Contains(l.Id), v => { if (v) T.Keep.Remove(l.Id); else T.Keep.Add(l.Id); Ctl.SaveSoon(); }, () => T.Guard)); }
            who.AddRow(new ControlRow("Windows' own updates", () => "Pause them for a week in Windows' settings.", new Button { Text = "Open", Style = BtnStyle.Secondary, OnClick = () => BoostPage.OpenSettings("ms-settings:windowsupdate") }, 90, 36));
        }
        public override void Paint(Graphics g) { if (Native.IsWindows) Ctl.Downloads.Sync(); base.Paint(g); }
    }
}
