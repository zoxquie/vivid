using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace Vivid
{
    public sealed class ClipSettings
    {
        public bool On { get; set; }
        /// <summary>It has been switched on at least once; until then its key is left free.</summary>
        public bool Used { get; set; }
        public Hotkey Key { get; set; } = new Hotkey(Keys.C, Native.MOD_CONTROL | Native.MOD_ALT);
        public int Seconds { get; set; } = 30;
        /// <summary>Picture height at most; 0 for the size of the screen.</summary>
        public int Tall { get; set; } = 1080;
        public int Fps { get; set; } = 60;
        /// <summary>0 small, 1 normal, 2 best.</summary>
        public int Quality { get; set; } = 1;
        public bool Sound { get; set; } = true;
        public bool Mic { get; set; }
        /// <summary>Loudness in the clip, percent.</summary>
        public int SoundLevel { get; set; } = 100;
        public int MicLevel { get; set; } = 100;
        public bool Gate { get; set; }
        /// <summary>A track of its own for each, next to the one with everything.</summary>
        public bool TrackGame { get; set; }
        public bool TrackVoice { get; set; }
        public bool TrackOthers { get; set; }
        public bool TrackMic { get; set; }
        /// <summary>A sound when a clip or picture was saved.</summary>
        public bool Chime { get; set; }
        /// <summary>The red dot with the time while recording. It's never in the video.</summary>
        public bool RecDot { get; set; } = true;
        /// <summary>Empty: "Batware" in your Videos folder.</summary>
        public string Folder { get; set; } = "";
        /// <summary>The stats, crosshair and messages stay out of recordings, screenshots and streams.</summary>
        public bool HideOverlays { get; set; }
        public MontageChoice Montage { get; set; } = new MontageChoice();

        public static readonly int[] Lengths = { 15, 30, 60, 120, 300 }, Sizes = { 720, 1080, 1440, 0 }, Rates = { 30, 60, 120, 144, 240 };
        public static readonly double[] Qualities = { .5, 1, 1.8, 3 };
        public void Sanitize()
        { Montage = Montage ?? new MontageChoice(); Montage.Sanitize();
            Key = Key ?? new Hotkey(); Folder = Folder ?? ""; Seconds = Math.Max(10, Math.Min(300, Seconds)); if (!Sizes.Contains(Tall)) Tall = 1080; Fps = Rates.OrderBy(r => Math.Abs(r - Fps)).First(); Quality = Math.Max(0, Math.Min(3, Quality)); SoundLevel = Math.Max(0, Math.Min(200, SoundLevel)); MicLevel = Math.Max(0, Math.Min(400, MicLevel));
        }
        public string Place => Folder.Length > 0 ? Folder : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), AppInfo.Name);
        public ClipJob Job(IntPtr window) => new ClipJob { Window = window, Tall = Tall, Fps = Fps, Seconds = Seconds, Quality = Qualities[Quality], Sound = Sound, Mic = Mic, SoundGain = SoundLevel / 100.0, MicGain = MicLevel / 100.0, Gate = Gate, OnlyGame = TrackGame, OnlyVoice = TrackVoice, OnlyOthers = TrackOthers, OnlyMic = TrackMic };
        public bool Splits => TrackGame || TrackVoice || TrackOthers || TrackMic;
        /// <summary>Roughly how big a clip gets, in bytes.</summary>
        public double SizeOf(int screenW, int screenH, int hz = 0)
        {
            int Fps = hz > 20 ? Math.Min(this.Fps, hz) : this.Fps;
            double h = Tall > 0 && screenH > Tall ? Tall : screenH, w = screenW * h / Math.Max(1, screenH);
            return (ClipJob.Rate((int)w, (int)h, Fps, Qualities[Quality]) + ClipSound.NamesFor(Job(IntPtr.Zero)).Count * 160000) / 8.0 * Seconds;
        }
    }

    /// <summary>A saved clip on disk.</summary>
    public sealed class ClipFile
    {
        public string Path, Name; public DateTime When; public long Bytes; public double Seconds; public Bitmap Picture;
        public static string PicturePath(string clip) => System.IO.Path.Combine(Storage.Folder, "clips", System.IO.Path.GetFileNameWithoutExtension(clip) + ".jpg");

        /// <summary>The little picture on the Clips page, from the video itself. Slow: background threads only.</summary>
        public static void MakePicture(string clip)
        {
            try { var m = Movie.Open(clip); string to = PicturePath(clip); Directory.CreateDirectory(System.IO.Path.GetDirectoryName(to)); using (var v = new VideoFile(clip, m.W, m.H)) if (v.Next(out _)) using (var b = v.Picture(480)) b.Save(to, ImageFormat.Jpeg); }
            catch (Exception ex) { Program.Log(ex, quiet: true); }
        }

        /// <summary>The newest clips in a folder. Touches the disk: call it from a background thread.</summary>
        public static List<ClipFile> In(string folder, int most, out int total, Func<DateTime, bool> when = null)
        {
            total = 0; var l = new List<ClipFile>(); if (!Directory.Exists(folder)) return l;
            var files = new DirectoryInfo(folder).GetFiles("*.mp4").Where(f => when == null || when(f.LastWriteTime)).OrderByDescending(f => f.LastWriteTimeUtc).ToList(); total = files.Count;
            foreach (var f in files.Take(most))
            {
                var c = new ClipFile { Path = f.FullName, Name = System.IO.Path.GetFileNameWithoutExtension(f.Name), When = f.LastWriteTime, Bytes = f.Length };
                try { c.Seconds = Mp4.LengthOf(f.FullName); } catch { }
                try { string p = PicturePath(f.FullName); if (File.Exists(p)) using (var s = new MemoryStream(File.ReadAllBytes(p))) using (var b = Image.FromStream(s)) c.Picture = new Bitmap(b); } catch { }
                l.Add(c);
            }
            return l;
        }
    }

    /// <summary>
    /// Runs the clip engine while a game runs, stops recording while you're on the desktop, and saves when you press
    /// the key. The last seconds stay available for two minutes after a game closes.
    /// </summary>
    public sealed class ClipKeeper : IDisposable
    {
        readonly AppController ctl; ClipEngine engine; string sig = "", trouble = ""; readonly System.Windows.Forms.Timer check = new System.Windows.Forms.Timer { Interval = 2000 }; DateTime over; bool testing; int saving;
        ClipSettings S => ctl.Settings.Clips;
        public ClipKeeper(AppController c) { ctl = c; check.Tick += (s, e) => Look(); }

        /// <summary>A clip was saved (or removed).</summary>
        public event Action LibraryChanged;
        public void RaiseLibrary() => LibraryChanged?.Invoke();
        public bool Recording => engine != null && engine.Running && !engine.Paused;
        public bool Testing => testing;
        public ClipEngine Engine => engine;
        /// <summary>Why it isn't working, or empty.</summary>
        public string Trouble => trouble.Length > 0 ? trouble : engine?.Error ?? "";

        string Sig => S.Seconds + "|" + S.Tall + "|" + S.Fps + "|" + S.Quality + "|" + S.Sound + "|" + S.Mic + "|" + S.SoundLevel + "|" + S.MicLevel + "|" + S.Gate + "|" + S.TrackGame + S.TrackVoice + S.TrackOthers + S.TrackMic;

        /// <summary>Another program came to the front, a game started or closed, or a setting changed.</summary>
        public void Sync()
        {
            if (!Native.IsWindows || testing) return;
            bool game = ctl.GameInFront, runs = ctl.Runs.Running.Length > 0;
            if (!runs && filing) StopFile();
            if (!S.On && !filing) { Stop(); return; }
            if (engine != null && sig != Sig && !filing) Stop(); // other settings: start over
            if (engine != null && engine.Error.Length > 0) { if (!game) { trouble = engine.Error; Stop(); } return; } // tried again next time
            if (game && engine == null) { sig = Sig; trouble = ""; engine = new ClipEngine(S.Job(ctl.Games.FrontWindow)); if (filing) Begin(); }
            if (engine != null) { engine.Paused = !game; if (runs) over = DateTime.MinValue; else if (over == DateTime.MinValue) over = DateTime.UtcNow; }
            check.Enabled = engine != null;
        }

        string told = "";
        void Look()
        {
            if (engine == null) { check.Stop(); return; }
            if (filing && engine.FileError.Length > 0) { string why = engine.FileError; StopFile(); ctl.ShowOsd("Recording stopped", why, Theme.Red, -1, 4000); }
            else if (filing && LowSpace()) { StopFile(); ctl.ShowOsd("Recording stopped", "the drive is nearly full", Theme.Red, -1, 4000); }
            string e = engine.Error; if (e.Length > 0 && e != told) { told = e; ctl.ShowOsd("Clips can't record", "see the Clips page", Theme.Red); ctl.RaiseChanged(); }
            if (over != DateTime.MinValue && (DateTime.UtcNow - over).TotalMinutes > 2) { Stop(); ctl.RaiseChanged(); }
        }

        // ---------------- recording until you stop ----------------

        bool filing;
        /// <summary>Everything is going into a file.</summary>
        public bool Filing => filing; public double FileSeconds => engine?.FileSeconds ?? 0; public long FileBytes => engine?.FileBytes ?? 0;
        bool LowSpace() { try { return new DriveInfo(Path.GetPathRoot(Path.GetFullPath(S.Place))).AvailableFreeSpace < 1500L << 20; } catch { return false; } }

        public void ToggleFile() { if (filing) StopFile(); else StartFile(); }
        void StartFile()
        {
            if (ctl.Runs.Running.Length == 0) { ctl.ShowOsd("Nothing to record", "recording works while a game runs", Theme.Amber); return; }
            if (LowSpace()) { ctl.ShowOsd("Can't record", "the drive is nearly full", Theme.Red); return; }
            filing = true; if (engine == null) Sync(); else Begin(); ctl.ShowOsd("Recording", "", Theme.Red); ctl.Extras.Sync(); ctl.RaiseChanged();
        }
        void Begin()
        {
            var e = engine; if (e == null) return; var ui = SynchronizationContext.Current; string dir = S.Place; try { Directory.CreateDirectory(dir); } catch { }
            e.PartDone = (path, ok) => { if (ok) ClipFile.MakePicture(path); ui?.Post(o => { ctl.ShowOsd(ok ? "Recording saved" : "Recording not saved", ok ? Size(new FileInfo(path).Length) : "", ok ? Theme.Green : Theme.Red); if (ok) { Chime(); LibraryChanged?.Invoke(); } }, null); };
            e.StartFile(Path.Combine(dir, FileName((ctl.Runs.Running.Length > 0 ? GameWatch.Pretty(ctl.Runs.Running) : "Game") + " recording")));
        }
        void StopFile() { if (!filing) return; filing = false; engine?.StopFile(); if (!S.On) Sync(); ctl.Extras.Sync(); ctl.RaiseChanged(); }
        static string Size(long b) => b < 1000000000 ? Math.Round(b / 1e6) + " MB" : (b / 1e9).ToString("0.0", CultureInfo.InvariantCulture) + " GB";
        void Chime() { if (S.Chime && Native.IsWindows) try { System.Media.SystemSounds.Asterisk.Play(); } catch { } }

        /// <summary>A picture of the game at full size, next to the clips.</summary>
        public void Shot()
        {
            if (!Native.IsWindows) return; var e = engine; bool live = e != null && e.Running && !e.Paused, game = ctl.GameInFront; var at = game ? GameWatch.Inside(ctl.Games.FrontWindow) : Rectangle.Empty; if (at.Width < 480 || at.Height < 360) at = (game ? System.Windows.Forms.Screen.FromHandle(ctl.Games.FrontWindow) : System.Windows.Forms.Screen.FromPoint(System.Windows.Forms.Cursor.Position)).Bounds;
            string dir = S.Place, path = Path.Combine(dir, FileName(game && ctl.Runs.Running.Length > 0 ? GameWatch.Pretty(ctl.Runs.Running) : "Screen")); path = path.Substring(0, path.Length - 4) + ".png"; var ui = SynchronizationContext.Current;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                bool ok = false; string why = ""; try { Directory.CreateDirectory(dir); ok = live && e.Shot(path); if (!ok) { why = Copy(at, path); ok = why.Length == 0; } } catch (Exception ex) { why = ex is UnauthorizedAccessException ? "that folder can't be written to" : ex.Message; Program.Log(ex, quiet: true); }
                ui?.Post(o => { ctl.ShowOsd(ok ? "Picture saved" : "Picture not saved", ok ? "" : why, ok ? Theme.Green : Theme.Red); if (ok) Chime(); }, null);
            });
        }
        /// <summary>Without clips: a copy of what Windows shows there. Games in exclusive fullscreen only give black.</summary>
        static string Copy(Rectangle r, string path)
        {
            using (var b = new Bitmap(r.Width, r.Height, PixelFormat.Format32bppRgb))
            {
                using (var g = Graphics.FromImage(b)) g.CopyFromScreen(r.Location, Point.Empty, r.Size);
                bool black = true; for (int y = 1; y < 24 && black; y++) for (int x = 1; x < 40 && black; x++) black = (b.GetPixel(x * r.Width / 40, y * r.Height / 24).ToArgb() & 0xFFFFFF) == 0;
                if (black) return "this game only allows it with clips switched on, or in borderless"; b.Save(path, ImageFormat.Png); return "";
            }
        }

        // ---------------- after a crash ----------------

        /// <summary>"Rust recording 2026-12-25 23.40.11 part 2.mp4.part": only files with our own way of naming are touched.</summary>
        public static bool LeftOver(string name) => System.Text.RegularExpressions.Regex.IsMatch(name, @"\S \d{4}-\d\d-\d\d \d\d\.\d\d\.\d\d( part \d+)?\.mp4\.part$");
        /// <summary>Completes recordings that were cut off and removes videos that were never finished. Returns how many could be saved. Background threads only.</summary>
        public static int TidyUp(string dir, DateTime nowUtc)
        {
            int saved = 0; if (!Directory.Exists(dir)) return 0;
            foreach (var f in new DirectoryInfo(dir).GetFiles("*.mp4.part"))
                try
                {
                    if (!LeftOver(f.Name) || (nowUtc - f.LastWriteTimeUtc).TotalMinutes < 1) continue; string to = f.FullName.Substring(0, f.FullName.Length - 5);
                    if (Mp4.Live.Rescue(f.FullName) && !File.Exists(to)) { File.Move(f.FullName, to); if (Native.IsWindows) ClipFile.MakePicture(to); saved++; } else f.Delete();
                }
                catch (Exception ex) { Program.Log(ex, quiet: true); } // still being written by another copy
            return saved;
        }
        public void TidyUp()
        {
            if (!Native.IsWindows) return; string dir = S.Place; var ui = SynchronizationContext.Current;
            ThreadPool.QueueUserWorkItem(_ => { int n = 0; try { n = TidyUp(dir, DateTime.UtcNow); } catch (Exception ex) { Program.Log(ex, quiet: true); } if (n > 0) ui?.Post(o => { ctl.ShowOsd("Your recording is saved", "it was cut off last time", Theme.Green, -1, 5000); LibraryChanged?.Invoke(); }, null); });
        }

        void Stop() { check.Stop(); over = DateTime.MinValue; var e = engine; engine = null; if (e != null) ThreadPool.QueueUserWorkItem(_ => { try { e.Dispose(); } catch { } }); }

        /// <summary>Saves the last seconds; 0 for the length you set.</summary>
        public void Save(double seconds = 0)
        {
            var e = engine;
            if (!S.On) { ctl.ShowOsd("Clips are off", "switch them on in " + AppInfo.Name, Theme.Amber); return; }
            if (e == null || e.Ready < 1) { ctl.ShowOsd(Trouble.Length > 0 ? "Clips can't record" : "Nothing to save yet", ctl.Runs.Running.Length == 0 ? "clips record while a game runs" : "", Theme.Amber); return; }
            if (Interlocked.CompareExchange(ref saving, 1, 0) != 0) return;
            string game = ctl.Runs.Running.Length > 0 ? GameWatch.Pretty(ctl.Runs.Running) : "Clip"; double len = seconds > 0 ? Math.Min(seconds, S.Seconds) : S.Seconds;
            ctl.ShowOsd("Saving clip", "", Theme.Accent); var ui = SynchronizationContext.Current;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                string text = "", path = ""; bool ok = Write(e, game, len, out double got, ref text, ref path); saving = 0;
                ui?.Post(o => { ctl.ShowOsd(ok ? "Clip saved" : "Clip not saved", ok ? Math.Round(got) + " seconds" : text, ok ? Theme.Green : Theme.Red); if (ok) { Chime(); LibraryChanged?.Invoke(); } }, null);
            });
        }

        static string FileName(string game)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) game = game.Replace(c, ' ');
            return game.Trim() + " " + DateTime.Now.ToString("yyyy-MM-dd HH.mm.ss", CultureInfo.InvariantCulture) + ".mp4";
        }

        bool Write(ClipEngine e, string game, double seconds, out double got, ref string text, ref string path)
        {
            got = 0; string part = null;
            try
            {
                string dir = S.Place; Directory.CreateDirectory(dir); path = Path.Combine(dir, FileName(game)); part = path + ".part";
                try { if (new DriveInfo(Path.GetPathRoot(Path.GetFullPath(dir))).AvailableFreeSpace < 500L << 20) { text = "the drive is nearly full"; return false; } } catch (ArgumentException) { }
                got = e.Save(part, seconds, out var pic); if (File.Exists(path)) File.Delete(path); File.Move(part, path);
                if (pic != null) using (pic) { string p = ClipFile.PicturePath(path); Directory.CreateDirectory(Path.GetDirectoryName(p)); pic.Save(p, ImageFormat.Jpeg); }
                return true;
            }
            catch (Exception ex) { Program.Log(ex, quiet: true); text = ex is UnauthorizedAccessException ? "that folder can't be written to" : ex.Message; try { if (part != null && File.Exists(part)) File.Delete(part); } catch { } return false; }
        }

        /// <summary>Records what's on this screen for a few seconds and saves it, to see whether it works on this PC.</summary>
        public void Test(IntPtr window, Action<bool, string> done)
        {
            if (testing || !Native.IsWindows) return; Stop(); testing = true; trouble = "";
            var job = S.Job(window); job.Seconds = 6; var ui = SynchronizationContext.Current;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                string text = "", path = ""; bool ok = false; double got = 0;
                using (var e = new ClipEngine(job))
                {
                    var t = Stopwatch.StartNew(); while (t.ElapsedMilliseconds < 15000 && e.Error.Length == 0 && e.Ready < 5.2) Thread.Sleep(100);
                    if (e.Error.Length > 0) text = e.Error; else ok = Write(e, "Test", 5, out got, ref text, ref path);
                    if (ok) text = e.Width + " × " + e.Height + " at " + e.Fps + " FPS, " + (e.Tracks.Count() > 1 ? e.Tracks.Count() + " sound tracks, " : "") + "compressed by the " + e.How + (e.Device.Length > 0 ? " (" + e.Device + ")" : "") + (e.Missed > e.Written / 20 ? ", " + e.Missed + " pictures missed" : "") + (job.Sound && e.SoundError.Length > 0 ? ", but without sound: " + e.SoundError : "");
                }
                ui?.Post(o => { testing = false; if (!ok) trouble = text; Sync(); if (ok) LibraryChanged?.Invoke(); done(ok, text); }, null);
            });
        }

        public void Dispose() { check.Dispose(); var e = engine; engine = null; var t = Stopwatch.StartNew(); while (saving != 0 && t.ElapsedMilliseconds < 6000) Thread.Sleep(20); e?.Dispose(); while (ClipEngine.Ending && t.ElapsedMilliseconds < 25000) Thread.Sleep(20); }
    }

    /// <summary>A few clips next to each other inside a card.</summary>
    public sealed class ClipStrip : Row
    {
        readonly List<ClipsPage.Tile> tiles; public ClipStrip(List<ClipFile> l) { tiles = l.Take(6).Select(f => Add(new ClipsPage.Tile(f, null))).ToList(); }
        static int Cols(float w) => w > 560 * S ? 3 : 2;
        public override float Measure(float w) { int c = Cols(w); float tw = (w - (c - 1) * 12 * S) / c; H = ((tiles.Count + c - 1) / c * (tw * 9 / 16 + 62 * S) + 6 * S) / S; return H * S; }
        public override void Layout(RectangleF r) { Bounds = r; int c = Cols(r.Width); float tw = (r.Width - (c - 1) * 12 * S) / c, th = tw * 9 / 16 + 50 * S; for (int i = 0; i < tiles.Count; i++) tiles[i].Bounds = new RectangleF(r.X + i % c * (tw + 12 * S), r.Y + 8 * S + i / c * (th + 12 * S), tw, th); }
    }

    // ================================================================== page

    public sealed class ClipsPage : FlowPage
    {
        static ClipSettings T => Ctl.Settings.Clips;
        static List<ClipFile> files = new List<ClipFile>(); static int total, job; static string result = ""; static bool worked; int show = 9;
        public ClipsPage() { Title = "Clips"; Subtitle = "Something good just happened? Press the key and the last seconds are saved as a video."; Split = 0.5f; Ctl.Clips.LibraryChanged += Read; }

        void Read()
        {
            int my = ++job; string dir = T.Place; int n = show; if (!Native.IsWindows) return;
            BoostPage.Work(() => { List<ClipFile> l; int t = 0; try { l = ClipFile.In(dir, n, out t); } catch { l = new List<ClipFile>(); } return () => { if (my != job) { foreach (var f in l) f.Picture?.Dispose(); return; } foreach (var f in files) f.Picture?.Dispose(); files = l; total = t; if (Ui.Form.Current == PageId.Clips) Rebuild(); }; });
        }
        public static void Demo(List<ClipFile> l) { files = l; total = l.Count; HomePage.DemoClips(l); }

        static string Size(double bytes) => bytes < 1e9 ? Math.Round(bytes / 1e6) + " MB" : (bytes / 1e9).ToString("0.0", CultureInfo.InvariantCulture) + " GB";
        static string Length(double s) => s <= 0 ? "" : (int)(s + .5) / 60 + ":" + ((int)(s + .5) % 60).ToString("00");

        sealed class Hero : Widget
        {
            readonly Toggle on; readonly Button test, save, rec;
            public Hero(ClipsPage p)
            {
                on = Add(new Toggle { Get = () => T.On, Set = v => { T.On = v; if (v && !T.Used) { T.Used = true; Ctl.RegisterHotkeys(); } Ctl.Clips.Sync(); Ctl.SaveSoon(); Ctl.RaiseChanged(); p.Rebuild(); } });
                save = Add(new Button { Text = "Save clip now", Icon = Icons.Film, IconSize = 16, Style = BtnStyle.Primary, OnClick = () => Ctl.Clips.Save() }); save.Visible = Ctl.Clips.Engine != null;
                rec = Add(new Button { TextFn = () => Ctl.Clips.Filing ? "Stop " + Extras.Clock(Ctl.Clips.FileSeconds) : "Record", Icon = Icons.Dot, IconSize = 14, Style = BtnStyle.Secondary, Hint = "Everything until you stop it", OnClick = () => Ctl.Clips.ToggleFile() }); rec.Visible = Ctl.Runs.Running.Length > 0;
                test = Add(new Button { TextFn = () => Ctl.Clips.Testing ? "Recording…" : "Try it here", Icon = Icons.Play, IconSize = 14, Style = BtnStyle.Secondary, Hint = "Records this screen for 5 seconds and saves it", EnabledWhen = () => !Ctl.Clips.Testing, OnClick = () => { result = ""; Ctl.Clips.Test(Ui.Form.Handle, (ok, t) => { worked = ok; result = (ok ? "It works: " : "It didn't work: ") + t; Ui.Invalidate(); }); Ui.Invalidate(); } });
            }
            public void Layout(RectangleF r)
            {
                Bounds = r; float y = r.Y + (r.Height - 42 * S) / 2, x = r.Right - 28 * S; on.Bounds = new RectangleF(x - 54 * S, r.Y + (r.Height - 29 * S) / 2, 54 * S, 29 * S); x -= 76 * S;
                test.Bounds = new RectangleF(x - 134 * S, y, 134 * S, 42 * S); x -= 144 * S; if (save.Visible) { save.Bounds = new RectangleF(x - 160 * S, y, 160 * S, 42 * S); x -= 170 * S; } if (rec.Visible) rec.Bounds = new RectangleF(x - 116 * S, y, 116 * S, 42 * S);
            }
            protected override void PaintSelf(Graphics g)
            {
                var r = Bounds; Theme.Card(g, r, 20); var c = Ctl.Clips; var e = c.Engine; string bad = c.Trouble; bool rec = c.Recording;
                float d = 66 * S; var ring = new RectangleF(r.X + 28 * S, r.Y + (r.Height - d) / 2, d, d); float t = Anim.To(this, "on", T.On ? 1 : 0, 9f), full = rec || e != null ? (float)Math.Min(1, e.Ready / T.Seconds) : 0;
                using (var p = new Pen(Theme.White(24), 5 * S)) g.DrawEllipse(p, RectangleF.Inflate(ring, -3 * S, -3 * S));
                if (full > .01f) using (var p = new Pen(Theme.Accent, 5 * S) { StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawArc(p, RectangleF.Inflate(ring, -3 * S, -3 * S), -90, 360 * full);
                Icons.Film(g, new RectangleF(ring.X + d / 2 - 13 * S, ring.Y + d / 2 - 13 * S, 26 * S, 26 * S), bad.Length > 0 ? Theme.Red : Theme.Mix(Theme.TextDim, Theme.Accent, t));
                float x = ring.Right + 24 * S, w = (this.rec.Visible ? this.rec.Bounds.X : save.Visible ? save.Bounds.X : test.Bounds.X) - x - 16 * S;
                string head = bad.Length > 0 && T.On ? "Clips can't record" : !T.On ? "Clips are off" : Ctl.Clips.Filing ? "Recording to a file" : rec ? "Recording" : e != null ? "Paused while you're out of the game" : "Ready for your next game";
                string sub = result.Length > 0 ? result : bad.Length > 0 && T.On ? bad + ". It tries again when you go back to the game." : !T.On ? "Switch them on and the last " + T.Seconds + " seconds of your game are always there to save." : rec || e != null ? Math.Round(e.Ready) + " of " + T.Seconds + " seconds ready. Compressed by the " + e.How + "." : "Press " + (T.Key.IsEmpty ? "your key" : T.Key.ToString()) + " while you play.";
                Theme.Txt(g, head, Theme.F(20, semibold: true), Theme.Text, new RectangleF(x, r.Y + 27 * S, w, 28 * S));
                Theme.Txt(g, sub, Theme.F(13), result.Length > 0 ? worked ? Theme.Green : Theme.Amber : Theme.TextMuted, new RectangleF(x, r.Y + 57 * S, w, 42 * S), Theme.H.Left, false, true);
            }
        }

        internal sealed class Tile : Widget
        {
            readonly ClipFile f; readonly Action<PointF> menu; readonly Button more;
            public Tile(ClipFile f, Action<PointF> menu) { this.f = f; this.menu = menu; if (menu != null) more = Add(new Button { Icon = Icons.More, Style = BtnStyle.Ghost, IconSize = 18, Radius = 9, Hint = "Trim, copy, rename…", OnClick = () => menu(new PointF(more.Bounds.X, more.Bounds.Bottom + 4 * S)) }); }
            public override void Paint(Graphics g) { Place(); base.Paint(g); } public override Widget HitTest(PointF p) { Place(); return base.HitTest(p); } void Place() { if (more != null) more.Bounds = new RectangleF(Bounds.Right - 42 * S, Bounds.Bottom - 41 * S, 32 * S, 32 * S); }
            public override bool Interactive => true; public override void Click() => Open(f); public override void RightClick(PointF p) => menu?.Invoke(p); public override string Tooltip => "Click to play";
            protected override string CacheKey() => RenderCache.Key("clip", f.Name, Scene.IdOf(f.Picture), f.Seconds, HistoryPage.Day(f.When), f.Bytes, Q(HoverT), Bounds.Width, Bounds.Height, more != null, Theme.Accent);
            protected override bool CacheSnap => true; protected override float CachePad => 2 * S;
            protected override void PaintSelf(Graphics g)
            {
                var r = Bounds; float h = HoverT; var pic = new RectangleF(r.X, r.Y, r.Width, r.Height - 50 * S); Theme.FillRound(g, r, 14 * S, Theme.Surface);
                var st = g.Save(); using (var clip = Theme.Round(r, 14 * S)) g.SetClip(clip, CombineMode.Intersect);
                if (f.Picture != null) Scene.Cover(g, f.Picture, pic, 0); else { using (var b = Theme.Gradient(pic, Theme.WithAlpha(Theme.Accent, 40), Theme.WithAlpha(Theme.Accent, 8), 60f)) g.FillRectangle(b, pic); float s = 30 * S; Icons.Film(g, new RectangleF(pic.X + (pic.Width - s) / 2, pic.Y + (pic.Height - s) / 2, s, s), Theme.TextDim); }
                if (h > 0) { using (var b = new SolidBrush(Theme.Black((int)(90 * h)))) g.FillRectangle(b, pic); float s = 40 * S; using (var b = new SolidBrush(Theme.White((int)(235 * h)))) { float cx = pic.X + pic.Width / 2, cy = pic.Y + pic.Height / 2; g.FillPolygon(b, new[] { new PointF(cx - s * .28f, cy - s * .38f), new PointF(cx + s * .42f, cy), new PointF(cx - s * .28f, cy + s * .38f) }); } }
                string len = Length(f.Seconds); if (len.Length > 0) { var sz = Theme.Measure(len, Theme.F(12, true)); var b = new RectangleF(pic.Right - sz.Width - 22 * S, pic.Bottom - 29 * S, sz.Width + 14 * S, 21 * S); Theme.FillRound(g, b, 6 * S, Theme.Black(170)); Theme.Txt(g, len, Theme.F(12, semibold: true), Color.White, b, Theme.H.Center); }
                g.Restore(st); Theme.StrokeRound(g, r, 14 * S, Theme.Mix(Theme.Border, Theme.Accent, h * .6f), Math.Max(1, S));
                // "Rust 2026-12-22 20.41.07": the date is under it in words
                string n = System.Text.RegularExpressions.Regex.Replace(f.Name, @"\s\d{4}-\d\d-\d\d \d\d\.\d\d\.\d\d$", "");
                Theme.Txt(g, n, Theme.F(13.5f, semibold: true), Theme.Text, new RectangleF(r.X + 13 * S, pic.Bottom + 6 * S, r.Width - (more != null ? 60 : 26) * S, 20 * S));
                Theme.Txt(g, HistoryPage.Day(f.When) + "  ·  " + Size(f.Bytes), Theme.F(12), Theme.TextMuted, new RectangleF(r.X + 13 * S, pic.Bottom + 25 * S, r.Width - 26 * S, 18 * S));
            }
        }

        sealed class TopPart : Widget
        {
            readonly Hero hero; readonly List<Tile> tiles; readonly Button more;
            public TopPart(Hero h, List<Tile> t, Button more) { hero = Add(h); tiles = t; foreach (var x in t) Add(x); if (more != null) this.more = Add(more); }
            const float HeroH = 122; static int Cols(float w) => Math.Max(2, (int)((w + 12 * S) / (330 * S)));
            static float TileH(float w) { float tw = (w - (Cols(w) - 1) * 12 * S) / Cols(w); return tw * 9 / 16 + 50 * S; }
            public float Measure(float w) => HeroH * S + (tiles.Count == 0 ? 0 : 14 * S + (tiles.Count + Cols(w) - 1) / Cols(w) * (TileH(w) + 12 * S) - 12 * S) + (more != null ? 50 * S : 0);
            public void Layout(RectangleF r)
            {
                Bounds = r; hero.Layout(new RectangleF(r.X, r.Y, r.Width, HeroH * S)); int n = Cols(r.Width); float tw = (r.Width - (n - 1) * 12 * S) / n, th = TileH(r.Width), y = r.Y + (HeroH + 14) * S;
                for (int i = 0; i < tiles.Count; i++) tiles[i].Bounds = new RectangleF(r.X + i % n * (tw + 12 * S), y + i / n * (th + 12 * S), tw, th);
                if (more != null) more.Bounds = new RectangleF(r.X + r.Width / 2 - 80 * S, r.Bottom - 38 * S, 160 * S, 38 * S);
            }
        }

        static void Open(ClipFile f) { try { Process.Start(new ProcessStartInfo(f.Path) { UseShellExecute = true }); } catch { Ui.Form.ShowToast("Windows has no player for it, or it was moved"); } }

        void Menu(ClipFile f, PointF at)
        {
            var m = Ui.Form.NewMenu(); m.Items.Add("Play", null, (s, e) => Open(f));
            m.Items.Add("Trim, slow down, make smaller…", null, (s, e) => Ui.Form.OpenDialog(new TrimDialog(f, Read)));
            m.Items.Add("Copy, to paste in Discord", null, (s, e) => { try { Clipboard.SetFileDropList(new System.Collections.Specialized.StringCollection { f.Path }); Ui.Form.ShowToast("Copied. Paste it in a chat"); } catch { } });
            m.Items.Add("Show in its folder", null, (s, e) => { try { Process.Start("explorer.exe", "/select,\"" + f.Path + "\""); } catch { } });
            m.Items.Add("Rename…", null, (s, e) => Ui.Form.OpenDialog(new PromptDialog("Rename clip", "The date stays in the file's properties.", f.Name, "Rename", n => Rename(f, n))));
            m.Items.Add(new ToolStripSeparator());
            var del = m.Items.Add("Move to the Recycle Bin", null, (s, e) => { if (Recycle(f.Path)) { try { File.Delete(ClipFile.PicturePath(f.Path)); } catch { } Ui.Form.ShowToast("Moved to the Recycle Bin"); } else Ui.Form.ShowToast("Windows couldn't move it. Is it still playing?"); Read(); }); del.ForeColor = Theme.Red;
            Ui.Form.ShowMenu(m, at);
        }

        void Rename(ClipFile f, string name)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, ' '); name = name.Trim().TrimEnd('.'); if (name.Length == 0) return; string to = Path.Combine(Path.GetDirectoryName(f.Path), name + ".mp4");
            try { if (File.Exists(to)) { Ui.Form.ShowToast("There's already one with that name"); return; } File.Move(f.Path, to); string a = ClipFile.PicturePath(f.Path), b = ClipFile.PicturePath(to); if (File.Exists(a)) { if (File.Exists(b)) File.Delete(b); File.Move(a, b); } } catch { Ui.Form.ShowToast("Couldn't rename it. Is it still playing?"); }
            Read();
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct FileOp { public IntPtr Window; public uint What; public string From, To; public ushort Flags; public int Stopped; public IntPtr Names; public string Title; }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHFileOperationW(ref FileOp op);
        /// <summary>Windows still asks when something is too big for the bin and would be gone for good.</summary>
        internal static bool Recycle(string path) { var o = new FileOp { What = 3, From = path + "\0", Flags = 0x40 | 0x10 | 0x400 | 0x4 | 0x4000 }; return SHFileOperationW(ref o) == 0 && !File.Exists(path); }

        static void Edited() { Ctl.Clips.Sync(); Ctl.SaveSoon(); Ui.Invalidate(); }

        protected override void BuildCards()
        {
            var tiles = files.Select(f => new Tile(f, at => Menu(f, at))).ToList();
            var top = new TopPart(new Hero(this), tiles, total > files.Count ? new Button { Text = "Show more", Style = BtnStyle.Secondary, OnClick = () => { show += 12; Read(); } } : null); SetTop(top, top.Measure, top.Layout);

            var how = Card(0, "Video", "What a clip is", Icons.Film, Theme.Accent);
            how.AddRow(new ChoiceRow("Length", 5, 34, 5, i => ClipSettings.Lengths[i] < 60 ? ClipSettings.Lengths[i] + " s" : ClipSettings.Lengths[i] / 60 + " min", i => T.Seconds == ClipSettings.Lengths[i], i => { T.Seconds = ClipSettings.Lengths[i]; Edited(); }));
            int hz = Native.IsWindows ? ScreenHz() : 240;
            how.AddRow(new ChoiceRow("Frames a second", 5, 34, 5, i => ClipSettings.Rates[i].ToString(), i => T.Fps == ClipSettings.Rates[i], i => { T.Fps = ClipSettings.Rates[i]; Edited(); }));
            how.AddRow(new ChoiceRow("Size", 4, 34, 4, i => new[] { "720p", "1080p", "1440p", "Like the screen" }[i], i => T.Tall == ClipSettings.Sizes[i], i => { T.Tall = ClipSettings.Sizes[i]; Edited(); }));
            how.AddRow(new ChoiceRow("Quality", 4, 34, 4, i => new[] { "Small files", "Normal", "High", "Best" }[i], i => T.Quality == i, i => { T.Quality = i; Edited(); }));
            var scr = Native.IsWindows ? Screen.PrimaryScreen.Bounds.Size : new Size(2560, 1440);
            how.FooterNote = () =>
            {
                double b = T.SizeOf(scr.Width, scr.Height, hz); string t = "About " + Size(b) + " per clip, and the same amount of memory while a game runs. Nothing is written to your drive until you press the key.";
                if (Ctl.Clips.Engine?.Slower == true) t += " Your graphics card can't compress that many, so you get " + Ctl.Clips.Engine.Fps + " a second."; else if (hz > 20 && T.Fps > hz) t += " Your screen shows " + hz + " pictures a second, so that's what you get."; else if (T.Fps > 60) t += " A clip can't have more frames than your game makes. More frames also give the graphics card more to do; if the game gets slower, pick 60 or 1080p."; return t;
            };

            var more = Card(0, "More than clips", "Record and pictures", Icons.Camera, Theme.Red);
            more.AddRow(new ControlRow("Record until I stop", () => "For a whole raid. Goes straight to the drive, about " + Size(T.SizeOf(scr.Width, scr.Height, hz) / T.Seconds * 60) + " a minute.", BindKey("clip.record"), 160, 38));
            more.AddRow(new ControlRow("Take a picture", () => "The game at full size, as a PNG next to your clips.", BindKey("clip.shot"), 160, 38));
            more.AddRow(new ControlRow("Save only 15 seconds", null, BindKey("clip.short"), 160, 38)); more.AddRow(new ControlRow("Save only the last minute", null, BindKey("clip.minute"), 160, 38));
            more.AddRow(new ControlRow("Make a montage", () => "Several clips in one video, with joins and your own music. Also tall, for TikTok and Shorts.", new Button { Text = "Start", Icon = Icons.Film, IconSize = 16, Style = BtnStyle.Primary, OnClick = () => Ui.Form.OpenDialog(new MontageDialog(Read)) }, 108, 38));
            more.AddRow(SwitchRow("Red dot while recording", () => "With the time, so you don't forget. It's never in the video.", () => T.RecDot, v => { T.RecDot = v; Ctl.Extras.Sync(); Ctl.SaveSoon(); }));

            var use = Card(1, "Keys", "Saving", Icons.Keyboard, Theme.Green);
            use.AddRow(new ControlRow("Save a clip", () => T.Used ? "Works while you play." : "Starts working once you've switched clips on.", new KeyBindButton { Get = () => T.Key, Set = k => Ctl.SetGlobalKey("clip", k) }, 170, 38));
            use.AddRow(new ControlRow("Folder", () => T.Place, new Button { Text = "Change", Style = BtnStyle.Secondary, OnClick = () => { using (var d = new FolderBrowserDialog { SelectedPath = Directory.Exists(T.Place) ? T.Place : "", Description = "Where clips are saved" }) if (d.ShowDialog(Ui.Form) == DialogResult.OK) { T.Folder = d.SelectedPath; Ctl.SaveSoon(); Read(); Rebuild(); } } }, 100, 36));
            use.AddRow(new ControlRow("Open the folder", null, new Button { Text = "Open", Style = BtnStyle.Secondary, Icon = Icons.Folder, IconSize = 16, OnClick = () => { try { Directory.CreateDirectory(T.Place); Process.Start(new ProcessStartInfo(T.Place) { UseShellExecute = true }); } catch { Ui.Form.ShowToast("Couldn't open it"); } } }, 100, 36));

            var snd = Card(1, "Sound", "What you hear", Icons.Speaker, Theme.Blue);
            snd.AddRow(SwitchRow("What the PC plays", () => "The game, and also voice chat and music.", () => T.Sound, v => { T.Sound = v; Edited(); }));
            snd.AddRow(new SliderRow("How loud", 0, 200, 100, 5, () => T.SoundLevel, v => { T.SoundLevel = (int)v; Later(); }, v => Math.Round(v) + "%", SliderLook.Accent));
            snd.AddRow(SwitchRow("Your microphone", () => "Your own voice, mixed in.", () => T.Mic, v => { T.Mic = v; Edited(); }));
            snd.AddRow(new SliderRow("How loud", 0, 400, 100, 10, () => T.MicLevel, v => { T.MicLevel = (int)v; Later(); }, v => Math.Round(v) + "%", SliderLook.Accent));
            snd.AddRow(SwitchRow("Quiet when you don't talk", () => "Keeps keyboard, fan and room noise out between sentences.", () => T.Gate, v => { T.Gate = v; Edited(); }));
            snd.AddRow(SwitchRow("Tell me it's saved", () => "A short sound after every clip or picture.", () => T.Chime, v => { T.Chime = v; Edited(); }));

            var sep = Card(1, "Separate tracks", "Each sound on its own", Icons.Sliders, Theme.Green);
            sep.AddRow(SwitchRow("Game", () => "Only the game.", () => T.TrackGame, v => { T.TrackGame = v; Edited(); }));
            sep.AddRow(SwitchRow("Voice chat", () => "Only Discord or TeamSpeak.", () => T.TrackVoice, v => { T.TrackVoice = v; Edited(); }));
            sep.AddRow(SwitchRow("Other apps", () => "Everything but the game: voice chat, music, browser.", () => T.TrackOthers, v => { T.TrackOthers = v; Edited(); }));
            sep.AddRow(SwitchRow("Microphone", () => "Only you, also when it isn't mixed in above.", () => T.TrackMic, v => { T.TrackMic = v; Edited(); }));
            sep.FooterNote = () => "For editing: Premiere and DaVinci Resolve show them under each other. Discord and most players use the first track, which has everything you switched on above. Trim can also keep just one. Game, voice and other apps need Windows 10 from 2020 or newer.";

            var hid = Card(0, "Privacy", "What stays out", Icons.Shield, Theme.Amber);
            hid.AddRow(SwitchRow("Hide my overlays", () => "Crosshair, stats and messages stay on your screen but out of clips, screenshots and streams. Needs Windows 10 from 2020 or newer.", () => T.HideOverlays, v => { T.HideOverlays = v; Ctl.Stream.Sync(); Ctl.SaveSoon(); }));
            hid.FooterNote = () => "Only recorded while a game from your list is in front, never your desktop, and it stays on your PC. If a game shows black, set it to borderless.";
        }

        static int ScreenHz() { try { return Ctl.Screens.Sys.Current(Ctl.Screens.Sys.DeviceOf(IntPtr.Zero))?.Hz ?? 0; } catch { return 0; } }
        /// <summary>Sliders send many values: the recorder starts over once you let go.</summary>
        System.Windows.Forms.Timer later; void Later() { Ctl.SaveSoon(); Ui.Invalidate(); if (later == null) { later = new System.Windows.Forms.Timer { Interval = 800 }; later.Tick += (s, e) => { later.Stop(); Ctl.Clips.Sync(); }; } later.Stop(); later.Start(); }
        static KeyBindButton BindKey(string action) => ExtrasPage.Key(action);

        public override void Paint(Graphics g) { if (!read) { read = true; Read(); } base.Paint(g); }
        bool read;
        public override void Left() { read = false; result = ""; }
        readonly System.Windows.Forms.Timer second = new System.Windows.Forms.Timer { Interval = 1000 };
        string state = "";
        public override void Refreshed() { string x = Ctl.Runs.Running + Ctl.Clips.Filing + (Ctl.Clips.Engine != null); if (x != state) { state = x; if (read) Rebuild(); } if (Ctl.Clips.Filing) { second.Tick -= Beat; second.Tick += Beat; second.Start(); } }
        void Beat(object s, EventArgs e) { if (!Ctl.Clips.Filing || !Showing(PageId.Clips)) second.Stop(); Ui.Invalidate(); }
        public override void Release() { job++; second.Dispose(); later?.Dispose(); Ctl.Clips.LibraryChanged -= Read; foreach (var f in files) f.Picture?.Dispose(); files = new List<ClipFile>(); }
    }
}
