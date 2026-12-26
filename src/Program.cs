using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyDescription("Filters, crosshairs, sound and game setups in one app")]
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8", FrameworkDisplayName = ".NET Framework 4.8")]

namespace Vivid
{
    internal static class Program
    {
        public const string Version = AppInfo.Version;
        static AppController ctl;
        static Icon appIcon;

        static Icon trayIcon;

        /// <summary>The icon built into the exe, at a given size (null = the icon's default size).</summary>
        static Icon BrandIcon(Size? size)
        {
            try
            {
                using (var s = typeof(Program).Assembly.GetManifestResourceStream("brand.icon.ico"))
                {
                    if (s == null) return null;
                    var ms = new MemoryStream();
                    s.CopyTo(ms);
                    ms.Position = 0;
                    return size.HasValue ? new Icon(ms, size.Value) : new Icon(ms);
                }
            }
            catch { return null; }
        }

        /// <summary>Small icon for the tray, taken from the icon's own 16/20/24 px art instead of a scaled-down 32.</summary>
        public static Icon TrayIcon => trayIcon ?? (trayIcon = BrandIcon(SystemInformation.SmallIconSize));

        public static void OpenSite() => OpenUrl(AppInfo.Page + "/releases");
        public static void OpenUrl(string url)
        {
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true }); }
            catch (Exception ex) { Log(ex); Ui.Form?.ShowToast("Couldn't open the browser"); }
        }

        public static Icon AppIcon
        {
            get
            {
                if (appIcon != null) return appIcon;
                appIcon = BrandIcon(null);
                if (appIcon == null) try { if (Native.IsWindows) appIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
                if (appIcon == null)
                {
                    using (var bmp = new Bitmap(64, 64))
                    {
                        using (var g = Graphics.FromImage(bmp)) { g.Clear(Color.Transparent); Theme.DrawLogo(g, new RectangleF(2, 2, 60, 60)); }
                        appIcon = Icon.FromHandle(bmp.GetHicon());
                    }
                }
                return appIcon;
            }
        }

        [STAThread]
        static int Main(string[] args)
        {
            if (args.Length > 0 && args[0] == "--preview") return Preview(args);
            if (args.Length > 0 && args[0] == "--bench") return Bench(args);
            if (args.Length > 1 && args[0] == "--export-art") return ExportArt(args[1]);

            if (args.Length > 0 && args[0] == "--undo-boost")
            {
                // the uninstaller: put back the Windows settings the Boost page changed
                try { var set = Storage.Load(); new Booster(set, new WindowsBoostSystem(), () => Storage.Save(set)).UndoAll(); new ScreenSwitcher(set, new WindowsScreens(), () => Storage.Save(set)).Restore(); } catch (Exception ex) { Log(ex, quiet: true); }
                return 0;
            }

            using (var mutex = new Mutex(true, @"Local\Vivid.ScreenFilters.SingleInstance", out bool first))
            {
                // "--updated": the previous version is closing; wait for it instead of handing off
                if (!first && (args.Contains("--updated") || args.Contains("--moved")))
                {
                    try { first = mutex.WaitOne(15000); } catch (AbandonedMutexException) { first = true; }
                }
                if (!first && !TakeOver(mutex))
                {
                    // Already running: ask the other copy to show its window.
                    try { Native.AllowSetForegroundWindow(-1); Native.PostMessage(Native.HWND_BROADCAST, Native.RegisterWindowMessage("Vivid.ShowWindow"), IntPtr.Zero, IntPtr.Zero); } catch { }
                    return 0;
                }
                try { Directory.CreateDirectory(Storage.Folder); File.WriteAllText(InstanceFile, Application.ExecutablePath); } catch { }

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                Application.ThreadException += (s, e) => Log(e.Exception);
                AppDomain.CurrentDomain.UnhandledException += (s, e) =>
                {
                    Log(e.ExceptionObject as Exception);
                    try { ctl?.Engine.Shutdown(); ctl?.Boost.RestorePower(); ctl?.Screens.Restore(); } catch { }
                };
                Microsoft.Win32.SystemEvents.SessionEnding += (s, e) => { try { ctl?.SaveNow(); } catch { } }; // may still be called off
                Microsoft.Win32.SystemEvents.SessionEnded += (s, e) => { try { ctl?.Dispose(); } catch { } };

                float scale = 1f;
                try { using (var g = Graphics.FromHwnd(IntPtr.Zero)) scale = g.DpiX / 96f; } catch { }
                Theme.Dpi = Math.Max(1f, scale);
                bool restored = Backup.Finish(); var settings = Storage.Load();
                Theme.Apply(settings.Look);
                ctl = new AppController(settings);

                // Create the window first so a WinForms SynchronizationContext exists before
                // anything subscribes to system events, then start the engine, hotkeys and overlay.
                bool hidden = args.Contains("--tray") || settings.StartMinimized;
                var form = new MainForm(ctl, hidden);
                ctl.Start();
                if (hidden) ctl.Quietly(true);
                Updater.Start(settings);
                ctl.SyncStartupEntry();
                Mover.SyncVersion();
                Mover.Start(ctl);
                if (args.Contains("--moved")) form.Shown += (o, e) => form.ShowToast("Welcome to " + AppInfo.Name + ". Your settings came along");
                if (restored) form.Shown += (o, e) => form.ShowToast("Your backup is back in place");
                else if (Storage.Rescued.Length > 0) { string from = Storage.Rescued; form.Shown += (o, e) => form.ShowToast("Your settings file was damaged, so this is " + from); }
                try { Application.Run(form); }
                finally
                {
                    ctl.Dispose();
                }
            }
            return 0;
        }

        static string InstanceFile => Path.Combine(Storage.Folder, "running.txt");

        /// <summary>
        /// If the copy that's already running is a different Vivid.exe (for example an update you just opened),
        /// ask it to close and start in its place. Opening the same exe twice just shows the running window.
        /// </summary>
        static bool TakeOver(Mutex mutex)
        {
            try
            {
                string other = File.Exists(InstanceFile) ? File.ReadAllText(InstanceFile).Trim() : null;
                if (string.IsNullOrEmpty(other)) return false;
                if (string.Equals(Path.GetFullPath(other), Path.GetFullPath(Application.ExecutablePath), StringComparison.OrdinalIgnoreCase)) return false;
                Native.PostMessage(Native.HWND_BROADCAST, Native.RegisterWindowMessage("Vivid.Quit"), IntPtr.Zero, IntPtr.Zero);
                try { return mutex.WaitOne(5000); }
                catch (AbandonedMutexException) { return true; }
            }
            catch { return false; }
        }

        /// <summary>Developer tool: times window repaints (whole frame and per widget).</summary>
        static int Bench(string[] args)
        {
            float scale = args.Length > 1 ? float.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture) : 1.5f;
            Theme.Dpi = scale;
            var s = new AppSettings();
            s.Sanitize();
            Theme.Apply(s.Look);
            s.SelectedProfileId = "builtin.summer";
            s.UserProfiles.Add(new Profile { Name = "Rust day", Values = FilterValues.Make(0.02, 1.12, 1.45, 0, 1.05) });
            s.UserProfiles.Add(new Profile { Name = "Monument night", Values = FilterValues.Make(0.04, 1.05, 1.25, -6, 2.10) });
            ctl = new AppController(s);
            ctl.Engine.Init(s, null);
            var form = new MainForm(ctl, true);
            var size = new Size((int)(1340 * scale), (int)(850 * scale));
            form.MinimumSize = new Size(10, 10);
            form.ClientSize = size;
            form.ShowPage(PageId.Filters);
            form.DoLayout();
            var bmp = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppPArgb);
            var sw = new System.Diagnostics.Stopwatch();
            double Frame(Action before = null, Rectangle? clip = null)
            {
                before?.Invoke();
                using (var g = Graphics.FromImage(bmp))
                {
                    if (clip.HasValue) g.SetClip(clip.Value);
                    sw.Restart();
                    Theme.Prepare(g);
                    Anim.BeginFrame();
                    form.PaintAll(g, size);
                    sw.Stop();
                }
                return sw.Elapsed.TotalMilliseconds;
            }
            double Avg(string name, int n, Func<int, double> f)
            {
                f(0); f(1);
                double t = 0; for (int i = 0; i < n; i++) t += f(i);
                Console.WriteLine($"{name,-34} {t / n,8:F2} ms");
                return t / n;
            }
            Widget Card(string id) { Widget F(Widget w) { if (w is ProfileCard pc && pc.P.Id == id) return w; foreach (var c in w.Children) { var x = F(c); if (x != null) return x; } return null; } return F(form.CurrentPage); }
            Avg("full frame, idle", 20, i => Frame());
            Avg("full frame, hovering a card", 20, i => Frame(() => Ui.Hover = Card(i % 2 == 0 ? "builtin.winter" : "builtin.desert")));
            Ui.Hover = null;
            Avg("full frame, dragging a slider", 20, i => Frame(() => ctl.SetValue(FilterParam.Saturation, 1 + (i % 10) * 0.07)));
            ctl.Discard();
            // hover animation frames only repaint the card's area
            var card = Card("builtin.desert");
            var cardClip = Rectangle.Ceiling(RectangleF.Inflate(card.Bounds, 32 * scale, 32 * scale));
            Avg("hover animation frame (card area)", 20, i => Frame(null, cardClip));
            using (var g = Graphics.FromImage(bmp))
            {
                g.SetClip(cardClip);
                Theme.Prepare(g);
                var bg = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppPArgb);
                sw.Restart(); for (int i = 0; i < 10; i++) g.DrawImageUnscaled(bg, 0, 0); sw.Stop();
                Console.WriteLine($"  clipped: background blit {sw.Elapsed.TotalMilliseconds / 10,8:F2} ms");
                sw.Restart(); for (int i = 0; i < 10; i++) RenderCache.Blit(g, bg, 0, 0); sw.Stop();
                Console.WriteLine($"  clipped: background Blit() {sw.Elapsed.TotalMilliseconds / 10,8:F2} ms");
                var tb = form.GetType().GetField("topBar", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(form) as Widget;
                sw.Restart(); for (int i = 0; i < 10; i++) tb.Paint(g); sw.Stop();
                Console.WriteLine($"  clipped: top bar {sw.Elapsed.TotalMilliseconds / 10,8:F2} ms");
                sw.Restart(); for (int i = 0; i < 10; i++) form.CurrentPage.Paint(g); sw.Stop();
                Console.WriteLine($"  clipped: page {sw.Elapsed.TotalMilliseconds / 10,8:F2} ms");
                var page = form.CurrentPage;
                sw.Restart(); for (int i = 0; i < 10; i++) page.Relayout(); sw.Stop();
                Console.WriteLine($"  page layout {sw.Elapsed.TotalMilliseconds / 10,8:F2} ms");
                foreach (var c in page.Children)
                {
                    if (!c.Visible) continue;
                    sw.Restart(); for (int i = 0; i < 10; i++) c.Paint(g); sw.Stop();
                    double ms = sw.Elapsed.TotalMilliseconds / 10;
                    if (ms > 0.05) Console.WriteLine($"  clipped child {c.GetType().Name} {ms,8:F2} ms");
                    if (ms > 1) foreach (var cc in c.Children)
                    {
                        if (!cc.Visible) continue;
                        sw.Restart(); for (int i = 0; i < 10; i++) cc.Paint(g); sw.Stop();
                        Console.WriteLine($"     {cc.GetType().Name} {sw.Elapsed.TotalMilliseconds / 10,8:F3} ms  bounds {cc.Bounds}  clip {g.VisibleClipBounds}");
                    }
                }
                bg.Dispose();
            }
            // per widget
            using (var g = Graphics.FromImage(bmp))
            {
                Theme.Prepare(g);
                void Time(Widget w, string path, int depth)
                {
                    sw.Restart();
                    for (int i = 0; i < 10; i++) w.Paint(g);
                    sw.Stop();
                    double ms = sw.Elapsed.TotalMilliseconds / 10;
                    if (ms > 0.4) Console.WriteLine($"{new string(' ', depth * 2)}{path,-40} {ms,8:F2} ms");
                    if (depth < 3 && ms > 1.5) foreach (var c in w.Children) if (c.Visible) Time(c, c.GetType().Name, depth + 1);
                }
                Time(form.CurrentPage, "FiltersPage", 0);
            }
            sw.Restart(); for (int i = 0; i < 10; i++) Scene.FilteredAt(Scene.Procedural, FilterValues.Make(0, 1, 1 + i * 0.01, 0, 1), (int)(330 * scale), (int)(180 * scale), 12 * scale); sw.Stop();
            Console.WriteLine($"{"Preview filter (new values)",-34} {sw.Elapsed.TotalMilliseconds / 10,8:F2} ms");
            Console.WriteLine($"cache: {RenderCache.Count} bitmaps, {RenderCache.Bytes / 1048576.0:F1} MB");
            RenderCache.Clear(); Frame(); Frame();
            Console.WriteLine($"one idle frame needs: {RenderCache.Count} bitmaps, {RenderCache.Bytes / 1048576.0:F1} MB (window {size.Width * size.Height * 4 / 1048576.0:F1} MB)");
            return 0;
        }

        /// <summary>Developer tool: writes the generated preview scene and preset artwork as image files.</summary>
        static int ExportArt(string dir)
        {
            Directory.CreateDirectory(dir);
            Scene.Procedural.Save(Path.Combine(dir, "scene.png"), ImageFormat.Png);
            var jpg = ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Jpeg.Guid);
            var ep = new EncoderParameters(1) { Param = { [0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 90L) } };
            foreach (var (art, name) in new[] { ("summer", "grass"), ("winter", "winter"), ("desert", "desert"), ("night", "night-vision"), ("vivid", "vibrant") })
                Scene.Biome(art).Save(Path.Combine(dir, name + ".jpg"), jpg, ep);
            return 0;
        }

        static readonly object logging = new object(); static int lastLogged; static string lastText = ""; static DateTime lastTime; static int again;

        internal static void Log(Exception ex, bool quiet = false)
        {
            if (ex == null) return;
            try
            {
                // the same thing over and over (something that's drawn every frame, say) is written once a minute, not a thousand times
                string text = ex.ToString(); lock (logging) { if (text == lastText && (DateTime.UtcNow - lastTime).TotalSeconds < 60) { again++; goto told; } }
                Directory.CreateDirectory(Storage.Folder); string log = Path.Combine(Storage.Folder, "error.log");
                if (File.Exists(log) && new FileInfo(log).Length > 1 << 20) { File.Delete(log + ".old"); File.Move(log, log + ".old"); }
                File.AppendAllText(log, DateTime.Now + "  " + AppInfo.Version + "  " + (again > 0 ? "(the one before " + again + " more times) " : "") + text + Environment.NewLine + Environment.NewLine);
                lock (logging) { lastText = text; lastTime = DateTime.UtcNow; again = 0; }
                told:;
            }
            catch { }
            if (quiet) return; // the caller tells the user itself
            // Tell the user once per session, not on every repaint.
            if (Interlocked.Exchange(ref lastLogged, 1) == 0 && Ui.Form != null && !Ui.Form.IsDisposed)
                try { Ui.Form.ShowToast("Something went wrong. Details are in error.log in the settings folder."); } catch { }
        }

        /// <summary>
        /// Developer tool: renders every page to PNG without touching the display.
        /// vivid.exe --preview &lt;folder&gt; [scale]
        /// </summary>
        static int Preview(string[] args)
        {
            string dir = args.Length > 1 ? args[1] : ".";
            float scale = args.Length > 2 ? float.Parse(args[2], System.Globalization.CultureInfo.InvariantCulture) : 1f;
            Directory.CreateDirectory(dir);
            Anim.Enabled = false; Anim.Off = true; // snapshots show the settled state
            Theme.Dpi = scale;
            // BATWARE_SETTINGS=file starts from somebody's own settings, to see the app the way they do
            var s = new AppSettings(); string mine = Environment.GetEnvironmentVariable("BATWARE_SETTINGS"); if (!string.IsNullOrEmpty(mine)) s = new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<AppSettings>(File.ReadAllText(mine));
            s.Sanitize();
            Theme.Apply(s.Look);
            s.SelectedProfileId = "builtin.summer";
            s.UserProfiles.Add(new Profile { Name = "Rust day", Values = FilterValues.Make(0.02, 1.12, 1.45, 0, 1.05) });
            s.UserProfiles.Add(new Profile { Name = "Monument night", Values = FilterValues.Make(0.04, 1.05, 1.25, -6, 2.10) });
            s.ProfileKeys.Add(new ProfileKey { ProfileId = "builtin.night", Key = new Hotkey(Keys.F5) });
            ctl = new AppController(s);
            ctl.Engine.Init(s, null);

            var form = new MainForm(ctl, true);
            var size = new Size((int)(1340 * scale), (int)(850 * scale));
            form.MinimumSize = new Size(10, 10);
            form.ClientSize = size;
            form.DoLayout();

            // SHOTS=home,clips renders only those; TALL=1800 and WIDE=1100 set the window's size for them
            var only = Environment.GetEnvironmentVariable("SHOTS")?.Split(','); int.TryParse(Environment.GetEnvironmentVariable("TALL"), out int tall); int.TryParse(Environment.GetEnvironmentVariable("WIDE"), out int wide);
            void Shot(string name, Action setup = null)
            {
                setup?.Invoke();
                if (only != null && !only.Contains(name)) return;
                var normally = size; if (tall > 0 || wide > 0) { size = new Size(wide > 0 ? (int)(wide * scale) : size.Width, tall > 0 ? (int)(tall * scale) : size.Height); form.ClientSize = size; }
                form.DoLayout();
                using (var bmp = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppArgb))
                {
                    using (var g = Graphics.FromImage(bmp))
                    {
                        Theme.Prepare(g);
                        g.Clear(Theme.Bg);
                        Anim.BeginFrame();
                        form.PaintAll(g, size);
                    }
                    if (Environment.GetEnvironmentVariable("BENCH") != null)
                    {
                        // how long this page takes the first time, once it's cached, to lay out and one scroll step
                        double Ms(int n, Action a) { var sw = System.Diagnostics.Stopwatch.StartNew(); for (int i = 0; i < n; i++) a(); return sw.Elapsed.TotalMilliseconds / n; }
                        void Draw() { using (var g = Graphics.FromImage(bmp)) { Theme.Prepare(g); Anim.BeginFrame(); form.PaintAll(g, size, background: false); } }
                        RenderCache.Clear(); double cold = Ms(1, Draw), warm = Ms(8, Draw), lay = Ms(8, form.DoLayout); long kept = RenderCache.Bytes; double scroll = Ms(8, () => { form.CurrentPage.Wheel(-37); Draw(); });
                        Console.WriteLine($"{name,-20} first {cold,7:F0}  again {warm,6:F1}  layout {lay,5:F1}  scroll {scroll,6:F1} ms  {kept / 1048576.0,5:F0} MB");
                    }
                    bmp.Save(Path.Combine(dir, name + ".png"), ImageFormat.Png);
                }
                if (tall > 0 || wide > 0) { size = normally; form.ClientSize = size; form.DoLayout(); }
            }

            PreviewHub.Run(ctl, form, s, (n, a) => Shot(n, a), args.Length > 3 ? args[3] : "");
            Shot("filters", () => form.ShowPage(PageId.Filters));
            Shot("editing", () => { ctl.Select(ctl.Find("builtin.winter")); ctl.SetValue(FilterParam.Hue, 18); ctl.SetValue(FilterParam.Saturation, 1.6); });
            ctl.Discard();
            Shot("hover-winter", () =>
            {
                Widget Find(Widget w) { if (w is ProfileCard pc && pc.P.Id == "builtin.winter") return w; foreach (var c in w.Children) { var f = Find(c); if (f != null) return f; } return null; }
                Ui.Hover = Find(form.CurrentPage);
            });
            Shot("select-night", () => { Ui.Hover = null; s.SelectedProfileId = "builtin.night"; });
            Shot("select-winter", () => { s.SelectedProfileId = "builtin.winter"; });
            Shot("select-desert", () => { s.SelectedProfileId = "builtin.desert"; });
            s.SelectedProfileId = "builtin.summer";
            Ui.Hover = null;
            Shot("filters-custom", () => { s.SelectedProfileId = s.UserProfiles[1].Id; });
            {
                var page = (CrosshairPage)form.PageOf(PageId.Crosshair);
                Shot("cross-first", () => form.ShowPage(PageId.Crosshair));
                foreach (int i in new[] { 1, 6, 9, 33 }) ctl.Cross.ToggleSaved(SightCatalog.All[i]);
                ctl.Cross.AddMade(CrosshairPage.RandomSight(new Random(4)), "Rust main");
                ctl.Cross.Use(SightCatalog.All[23].Sight, SightCatalog.All[23].Name, SightCatalog.All[23].Id);
                Shot("cross-browse");
                Shot("cross-search", () => page.DemoSearch("sakura"));
                Shot("cross-mine", () => { page.DemoSearch(""); page.Demo(1); page.DemoOld(); });
                Shot("cross-design", () => page.Demo(2, 1));
                Shot("cross-shape", () => page.Demo(2, 4));
                Shot("cross-anim", () => page.Demo(2, 7));
                page.Demo(0);
            }
            Shot("auto-off", () => form.ShowPage(PageId.Auto));
            Shot("auto-on", () =>
            {
                s.AutoNight = s.OnlyInGame = true; s.Games.Add("cs2");
                typeof(GameWatch).GetProperty("Front").GetSetMethod(true).Invoke(ctl.Games, new object[] { "RustClient" });
                for (int i = 0; i < 4; i++) ctl.Night.Feed(0.045, s.NightSensitivity, i * 2000);
                form.RebuildAll();
            });
            {
                var sys = (PretendSystem)ctl.Boost.Sys;
                var page = (BoostPage)form.PageOf(PageId.Boost);
                sys.Screens.Add(new DisplayRate { Device = "1", Primary = true, Width = 2560, Height = 1440, Hz = 60, MaxHz = 165 });
                sys.Screens.Add(new DisplayRate { Device = "2", Width = 1920, Height = 1080, Hz = 60, MaxHz = 60 });
                foreach (var (n, mb) in new[] { ("chrome", 2380), ("Discord", 640), ("steamwebhelper", 512), ("Spotify", 388), ("notepad", 24) })
                    sys.Apps.Add(new OpenApp { Name = n, Title = n, Bytes = mb * 1048576L, Windows = { IntPtr.Zero } });
                page.Meter.Cpu = 0.23; page.Meter.MemoryTotal = 32UL << 30; page.Meter.MemoryUsed = 14UL << 30;
                page.Meter.DiskTotal = 1000L << 30; page.Meter.DiskFree = 312L << 30; page.TempBytes = 1840L << 20;
                {
                    var f = new PcFacts { Sticks = { new MemoryStick { Bytes = 16L << 30, Slot = "DIMM_A2", Now = 2133, Rated = 2133, Part = "CMK32GX4M2E3200C16" }, new MemoryStick { Bytes = 16L << 30, Slot = "DIMM_B2", Now = 2133, Rated = 2133, Part = "CMK32GX4M2E3200C16" } }, Memory = 32L << 30, UpHours = 24 * 11, Free = 312L << 30, Size = 1000L << 30,
                        Game = "Rust", GameDrive = "D:", GameHdd = false, GameFree = 18L << 30, Card = "NVIDIA GeForce RTX 3070", Driver = new DateTime(2026, 11, 4), Scheduling = true };
                    page.Findings = PcCheck.Look(f, new DateTime(2026, 12, 22));
                    page.Startup = new[] { ("Discord", true, false), ("Steam", true, false), ("Spotify", true, false), ("EpicGamesLauncher", true, false), ("SecurityHealth", true, true), ("OneDrive", false, false), ("com.squirrel.Teams.Teams", false, false) }.Select(x => new StartupApp { Name = x.Item1, On = x.Item2, Shared = x.Item3 }).ToList();
                    page.Build();
                }
                Shot("boost", () => { form.ShowPage(PageId.Boost); page.Refresh(); });
                Shot("boost-keep", () => form.OpenDialog(new KeepDialog("Keep 165 Hz?", "If the picture looks right, keep it.", 12, k => { })));
                form.CloseDialog();
                Shot("boost-on", () => { ctl.BoostAll(); page.Refresh(); });
                var was = size;
                Shot("boost-tall", () => { size = new Size(was.Width, (int)(1400 * scale)); form.ClientSize = size; });
                size = was; form.ClientSize = size;
            }
            Shot("filters-night", () => form.ShowPage(PageId.Filters));
            Shot("waiting", () => typeof(GameWatch).GetProperty("Front").GetSetMethod(true).Invoke(ctl.Games, new object[] { "chrome" }));
            s.AutoNight = s.OnlyInGame = false; s.Games.Remove("cs2"); form.RebuildAll();
            var normal = size;
            Shot("settings-tall", () => { size = new Size(normal.Width, (int)(2000 * scale)); form.ClientSize = size; form.ShowPage(PageId.Settings); ((SettingsPage)form.CurrentPage).Demo(2); });
            size = normal; form.ClientSize = size;
            typeof(Updater).GetProperty("Status").GetSetMethod(true).Invoke(null, new object[] { Updater.State.Ready });
            typeof(Updater).GetProperty("ReadyVersion").GetSetMethod(true).Invoke(null, new object[] { "1.3.1" });
            Shot("update-ready", () => form.ShowPage(PageId.Filters));
            typeof(Updater).GetProperty("Status").GetSetMethod(true).Invoke(null, new object[] { Updater.State.Idle });
            Shot("settings", () => form.ShowPage(PageId.Settings));
            Shot("dialog", () => { form.ShowPage(PageId.Filters); form.Confirm("Delete profile", "Delete \"Rust day\"? Ctrl+Z brings it back.", "Delete", () => { }, true); });
            form.CloseDialog();
            Shot("small", () =>
            {
                size = new Size((int)(1100 * scale), (int)(620 * scale));
                form.ClientSize = size;
                s.UserProfiles.Clear();
                s.SelectedProfileId = "custom";
                s.Custom = FilterValues.Make(-0.1, 1.3, 0.7, 40, 1.4);
                s.Engine = EngineMode.GammaRamp;
                form.RebuildAll();
                form.ShowPage(PageId.Filters);
            });
            Shot("small-auto", () => form.ShowPage(PageId.Auto));
            Shot("small-cross", () => { form.ShowPage(PageId.Crosshair); });
            Shot("small-cross-design", () => ((CrosshairPage)form.PageOf(PageId.Crosshair)).Demo(2, 0));
            Shot("small-boost", () => form.ShowPage(PageId.Boost));
            Shot("small-editing", () => { form.ShowPage(PageId.Filters); ctl.Select(ctl.Find("builtin.night")); ctl.SetValue(FilterParam.NightVision, 2.2); });
            ctl.Discard();
            return 0;
        }
    }
}
