using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Vivid
{
    /// <summary>App state and behaviour, independent of how the UI looks.</summary>
    public sealed class AppController : IDisposable
    {
        public AppSettings Settings { get; }
        public ColorEngine Engine { get; } = new ColorEngine();
        public HotkeyManager Hotkeys { get; private set; }
        public GameWatch Games { get; } = new GameWatch();
        public NightDetector Night { get; } = new NightDetector();
        public OsdToast Osd { get; private set; }
        public Booster Boost { get; }
        public Crosshairs Cross { get; }
        public ScreenSwitcher Screens { get; }
        public GameRuns Runs { get; }
        public StatsOverlay Stats { get; }
        public Mixer Sound { get; }
        public QuickMenu Quick { get; }
        public PadWatch Pads { get; }
        public SecondScreen Second { get; }
        public Pins Pins { get; }
        public Streamer Stream { get; }
        public Recorder Recorder { get; } = new Recorder();
        public History History { get; } = new History();
        public UndoLog Undo { get; }
        public Routines Routines { get; }
        public DiscordStatus Discord { get; }
        public ScreenTranslator Reading { get; }
        public Downloads Downloads { get; }

        public ClipKeeper Clips { get; }
        public BassBoost Bass { get; }
        public Cleaner Cleaner { get; } = new Cleaner(Native.IsWindows ? new WindowsClean() : (ICleanSystem)new PretendClean());
        public FocusMode Focus { get; }
        public Extras Extras { get; }
        public IMonitors Monitors { get; } = Native.IsWindows ? new WindowsMonitors() : (IMonitors)new PretendMonitors();

        public event Action Changed;          // values / status changed -> repaint
        public event Action StructureChanged; // profile list changed -> rebuild widgets
        public event Action<string> Toast;    // short in-app message

        readonly Timer applyTimer, saveTimer, watchdogTimer, nightTimer, powerTimer;
        readonly ScreenSampler sampler = new ScreenSampler();
        readonly Stopwatch clock = Stopwatch.StartNew();
        bool applyPending;

        /// <summary>
        /// The editing stage: slider and preset changes land here first and only reach the screen
        /// (and your saved settings) when you press Apply. Null when nothing is waiting.
        /// </summary>
        sealed class Draft { public string Id; public FilterValues V; public string From, FromId; }
        Draft draft;

        /// <summary>True while there are edits that aren't on screen yet.</summary>
        public bool PendingChanges => draft != null && (draft.Id != Settings.SelectedProfileId || !draft.V.SameAs(AppliedValues));
        public bool Editing => PendingChanges;

        public static readonly Profile CustomProfile = new Profile { Id = Presets.CustomId, Name = "Custom", BuiltIn = true, Art = "" };

        public AppController(AppSettings s)
        {
            Settings = s; Library.Name(s.Setups); Undo = new UndoLog(this);
            applyTimer = new Timer { Interval = 16 };
            applyTimer.Tick += (o, e) => { applyTimer.Stop(); if (applyPending) ApplyNow(); };
            saveTimer = new Timer { Interval = 600 };
            saveTimer.Tick += (o, e) => { saveTimer.Stop(); Undo.Look(); Storage.Save(Settings); };
            watchdogTimer = new Timer { Interval = 2000 };
            watchdogTimer.Tick += (o, e) => { if (Engine.NeedsWatchdog) Engine.Watchdog(); Cross.KeepOnTop(); Stats.KeepOnTop(); Extras.KeepOnTop(); if (!WatchdogNeeded) watchdogTimer.Stop(); };
            nightTimer = new Timer { Interval = 2000 };
            nightTimer.Tick += (o, e) => ReadScreen();
            Boost = new Booster(s, Native.IsWindows ? new WindowsBoostSystem() : (IBoostSystem)new PretendSystem(), SaveNow);
            Boost.Turned = (t, on) => Undo.Tweaked(t.Id, on);
            Cross = new Crosshairs(this);
            Screens = new ScreenSwitcher(s, Native.IsWindows ? new WindowsScreens() : (IScreens)new PretendScreens(), SaveNow);
            Runs = new GameRuns(this);
            Stats = new StatsOverlay(this);
            Quick = new QuickMenu(this);
            Pads = new PadWatch(this);
            Clips = new ClipKeeper(this);
            Bass = new BassBoost(this, new EqualizerApo(Native.IsWindows ? null : ""));
            Sound = new Mixer(s, Native.IsWindows ? new WindowsSound() : (ISoundSystem)new PretendSound(), SaveNow);
            Sound.Playing = () => Runs.Running; Extras = new Extras(this); Discord = new DiscordStatus(this); Reading = new ScreenTranslator(this); Downloads = new Downloads(this, Native.IsWindows ? new WindowsDownloads() : (IDownloadSystem)new PretendDownloads());
            Second = new SecondScreen(this);
            Routines = new Routines(this, Native.IsWindows ? new WindowsRoutine() : (IRoutineSystem)new PretendRoutine()); Pins = new Pins(this); Stream = new Streamer(this);
            Focus = new FocusMode(this, Native.IsWindows ? new WindowsFocus() : (IFocusSystem)new PretendFocus());
            Changed += () => { if (started && !watchdogTimer.Enabled && WatchdogNeeded) watchdogTimer.Start(); };
            powerTimer = new Timer { Interval = 20000 };
            powerTimer.Tick += (o, e) => { powerTimer.Stop(); if (!GameInFront) { Boost.RestorePower(); Changed?.Invoke(); } };
            ColorMath.SetAssist(s.ColorVision, s.ColorVisionStrength / 100.0);
        }

        System.Threading.SynchronizationContext ui;
        bool started;

        /// <summary>Something is on screen that a game could cover or undo. Otherwise there's nothing to look after.</summary>
        bool WatchdogNeeded => Engine.NeedsWatchdog || Cross.OnScreen || Stats.Visible || Extras.Visible;

        // ---------------- auto ----------------

        /// <summary>One of your games is the window in front.</summary>
        public bool GameInFront => GameWatch.Matches(Settings.Games, Games.Front);

        /// <summary>Filters are switched on but waiting for a game to come to the front.</summary>
        public bool Waiting => Settings.FiltersOn && Settings.OnlyInGame && !GameInFront;

        /// <summary>The game in front has its own filter set on the Games page.</summary>
        public Profile GameFilter => Runs.Filter.Length > 0 && Runs.Filter != "off" ? Find(Runs.Filter) : null;
        /// <summary>A filter is on the screen right now.</summary>
        public bool FilterShowing => Runs.Filter == "off" ? false : GameFilter != null || (Settings.FiltersOn && !Waiting);

        /// <summary>What the switches in the window, the tray and the keys say: about the game in front when it brings its own, otherwise about yours.</summary>
        public bool FilterSwitch => Runs.OwnFilter ? FilterShowing : Settings.FiltersOn;
        public bool CrosshairSwitch => Runs.OwnCrosshair ? Cross.OnScreen : Settings.Crosshair.On && Settings.Crosshair.Picked;
        public bool StatsSwitch => Runs.OwnStats ? Runs.Stats == GameChoice.On : Settings.Stats.On;

        /// <summary>Auto night mode has the night profile on screen right now.</summary>
        public bool NightOnScreen => Settings.AutoNight && Night.IsNight && GameInFront && FilterShowing && NightProfile.Id != Daytime.Id;
        Profile Daytime => GameFilter ?? Selected;

        public Profile NightProfile => Find(Settings.NightProfileId) ?? Presets.All.First(p => p.Id == "builtin.night");

        /// <summary>The profile that's really on screen: yours, or the night one while auto night mode has switched.</summary>
        public Profile OnScreen => NightOnScreen ? NightProfile : Daytime;
        /// <summary>Its values, with what you changed by key in this game.</summary>
        public FilterValues ShownValues => Runs.OwnFilter && Runs.Tuned != null && !NightOnScreen ? Runs.Tuned : ValuesOf(OnScreen);

        /// <summary>Starts or stops the brightness check. It only ever runs while a game is in front.</summary>
        void SyncNight()
        {
            bool run = Settings.AutoNight && FilterShowing && GameInFront;
            if (!Settings.AutoNight) Night.Reset();
            if (run == nightTimer.Enabled) return;
            nightTimer.Enabled = run;
            if (run) Night.Resume();
        }

        void ReadScreen()
        {
            if (ui == null || !GameInFront) return;
            Rectangle scr;
            try { scr = Screen.FromHandle(Games.FrontWindow).Bounds; } catch { return; }
            sampler.Read(scr, v => ui.Post(_ => OnBrightness(v), null));
        }

        void OnBrightness(double level)
        {
            if (!Settings.AutoNight || !GameInFront) return;
            if (Night.Feed(level, Settings.NightSensitivity, clock.ElapsedMilliseconds))
            {
                ApplyNow(NightFadeMs);
                if (NightProfile.Id != Daytime.Id)
                    ShowOsd(OnScreen.Name, Night.IsNight ? "it got dark" : "it's light again", Night.IsNight ? Theme.Blue : Theme.Amber);
            }
            else Changed?.Invoke(); // the meter on the Auto page
        }

        /// <summary>
        /// Full power while a game is in front. Leaving the game waits 20 seconds first, so a quick alt-tab doesn't
        /// switch the plan back and forth.
        /// </summary>
        void SyncPower()
        {
            powerTimer.Stop();
            if (GameInFront && (Runs.Power == GameChoice.Keep ? Settings.BoostPower : Runs.Power == GameChoice.On)) Boost.RaisePower(true);
            else if (!Boost.PowerIsUp) return;
            else if (GameInFront || (!Settings.BoostPower && Runs.Power != GameChoice.On)) Boost.RestorePower();
            else powerTimer.Start();
        }

        public void SetBoostPower(bool on) { Settings.BoostPower = on; SyncPower(); SaveSoon(); Changed?.Invoke(); }

        public void BoostAll()
        {
            bool ok = Boost.BoostAll();
            SyncPower();
            Toast?.Invoke(ok ? "Boosted. Restart your game if it's open" : "Windows blocked some of the changes");
            Changed?.Invoke();
        }

        public void UndoBoost()
        {
            powerTimer.Stop();
            Toast?.Invoke(Boost.UndoAll() ? "Everything is back how it was" : "Some settings couldn't be put back");
            Changed?.Invoke();
        }

        static readonly string OwnName = GameWatch.CleanName(Application.ExecutablePath);
        bool gameLook;
        /// <summary>The filter last sent to the screen, or empty for none.</summary>
        public string Applied { get; private set; } = "";

        void OnFrontChanged()
        {
            bool wasGame = gameLook; // by now the front program has already changed, so this has to be remembered
            Runs.FrontChanged();
            if (!string.Equals(Games.Front, OwnName, StringComparison.OrdinalIgnoreCase)) Quick.Close(); // you went somewhere else
            bool nowGame = gameLook = Runs.Filter.Length + Runs.Crosshair.Length > 0;
            if (Hotkeys != null) Hotkeys.Playing = GameInFront;
            if (Sound.Owes) Sound.PutBack();
            Stats.Sync();
            Pads.Sync();
            Clips.Sync();
            Second.Sync();
            Focus.Sync(); Extras.Sync(); if (Settings.Bass.For == BassFor.Game) Bass.Sync();
            SyncNight();
            SyncPower();
            if (Settings.Crosshair.OnlyInGame || wasGame || nowGame) Cross.Sync(); else Cross.KeepOnTop();
            if (Settings.OnlyInGame || Settings.AutoNight || wasGame || nowGame) ApplyNow(FadeMs);
            else Changed?.Invoke();
            Meet();
        }

        /// <summary>A game started or closed.</summary>
        void OnRunChanged()
        {
            string was = ran; var since = ranSince; if (Runs.Running != was) { ran = Runs.Running; ranSince = DateTime.Now; }
            gameLook = Runs.Filter.Length + Runs.Crosshair.Length > 0;
            SyncRecorder();
            SyncNight(); SyncPower(); Cross.Sync(); Stats.Sync(); Clips.Sync(); Second.Sync(); Focus.Sync(); Extras.Sync(); Bass.Sync();
            ApplyNow(FadeMs);
            if (was.Length > 0 && was != ran) { Routines.Ended(was); Downloads.Release(); CrashDoctor.After(this, was, since); }
            if (was != ran) { Discord.Sync(); Downloads.Sync(); Sound.KeepBalance(); }
        }
        string ran = ""; DateTime ranSince;

        /// <summary>A game's setup was edited on the Games page.</summary>
        public void SetupEdited(GameSetup g) { Runs.SetupEdited(g); gameLook = true; AutoChanged(); Stats.Sync(); Focus.Sync(); Bass.Sync(); }

        public void UseSetup(GameSetup g)
        {
            if (!GameWatch.Matches(Settings.Games, g.Program)) Settings.Games.Add(g.Program);
            var mine = Runs.SetupFor(g.Program);
            mine.Filter = g.Filter; mine.Crosshair = g.Crosshair; mine.Width = g.Width; mine.Height = g.Height; mine.Hz = g.Hz; mine.Layout = g.Layout; mine.Power = g.Power; mine.Stats = g.Stats; mine.Quiet = g.Quiet;
            SetupEdited(mine);
        }

        // ---------------- history ----------------

        DateTime recordedFrom; bool noted;
        /// <summary>Starts a session's notes when a game opens and finishes them when it closes.</summary>
        void SyncRecorder()
        {
            string g = Settings.Record ? Runs.Running : "";
            if (Recorder.Now != null && !string.Equals(Recorder.Now.Game, g, StringComparison.OrdinalIgnoreCase))
            {
                var done = Recorder.End((int)(DateTime.Now - recordedFrom).TotalSeconds);
                if (done != null) { History.Add(done); Prove.Played(this, done); HistoryChanged?.Invoke(); Recap(done); }
            }
            if (g.Length == 0 || Recorder.Now != null) return;
            recordedFrom = DateTime.Now; noted = false;
            Recorder.Begin(new Session { Game = g, Start = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds });
        }
        public event Action HistoryChanged;
        /// <summary>A few seconds after a game closes: how it went, in one line.</summary>
        void Recap(Session s)
        {
            if (!Settings.Focus.Recap) return; var v = LagFinder.Explain(s).FirstOrDefault(); var up = Change.JustSeen(History.All, s); if (up != null) v = new LagVerdict { Title = up.Short };
            if (Form.ActiveForm is MainForm) { Toast?.Invoke(GameWatch.Pretty(s.Game) + ", " + History.Time(s.Seconds) + (v == null ? "" : ": " + v.Title)); return; }
            ShowOsd(GameWatch.Pretty(s.Game) + ", " + History.Time(s.Seconds) + (s.HasFps ? ", " + Math.Round(s.Fps) + " FPS" : ""), v?.Title ?? "", v == null || v.Good ? Theme.Green : Theme.Amber, -1, 7000);
        }

        /// <summary>Back on the window's thread, if the app is still there.</summary>
        internal void Later(Action a) => ui?.Post(_ => { try { a(); } catch (Exception ex) { Program.Log(ex, quiet: true); } }, null);

        public void RecordTick(StatValues v, string busy = "", double share = 0)
        {
            Recorder.Tick(v, busy, share);
            if (v == null || noted || (DateTime.Now - recordedFrom).TotalSeconds < 15) return;
            noted = true; // a little into it, when the setup has settled
            try
            {
                var s = Recorder.Now; var m = Screens.Sys.Current(Screens.Sys.DeviceOf(Games.FrontWindow));
                if (m != null) { s.W = m.W; s.H = m.H; s.Hz = m.Hz; }
                string exe = Games.FrontPath.Length > 0 && GameInFront ? Games.FrontPath : Runs.Setup?.Path ?? ""; if (Native.IsWindows) System.Threading.ThreadPool.QueueUserWorkItem(_ => { string b = "", d = "", w = ""; try { b = PcVersions.GameNow(exe); d = PcVersions.DriverNow(); w = PcVersions.WindowsNow(); } catch (Exception ex) { Program.Log(ex, quiet: true); } Later(() => { s.Build = b; s.Driver = d; s.Windows = w; }); });
                s.Filter = FilterShowing ? OnScreen.Name : "";
                s.Boost = Booster.Tweaks.Where(t => Boost.IsOn(t)).Select(t => t.Id).ToList(); if (Boost.PowerIsUp) s.Boost.Add("power");
            }
            catch (Exception ex) { Program.Log(ex, quiet: true); }
        }
        public void SetRecord(bool on) { Settings.Record = on; SyncRecorder(); Stats.Sync(); SaveSoon(); Changed?.Invoke(); }
        public static string BoostName(string id) => id == "power" ? "Full power" : Booster.Tweaks.FirstOrDefault(t => t.Id == id)?.Title ?? id;

        // ---------------- stats and sound ----------------

        /// <summary>Where you put an overlay, for the game in front if it has its own layout. Null: nowhere special.</summary>
        public Spot SpotOf(string id)
        {
            Spot s = null; var g = GameInFront ? Runs.Setup?.Layout : null;
            return g != null && g.TryGetValue(id, out s) || Settings.Layout != null && Settings.Layout.TryGetValue(id, out s) ? s : null;
        }
        /// <summary>A corner or side was picked on a page: that counts again.</summary>
        public void Unplace(string id) { if (Settings.Layout == null || !Settings.Layout.Remove(id)) return; if (Settings.Layout.Count == 0) Settings.Layout = null; SaveSoon(); }

        public void SetStats(bool on)
        {
            if (Runs.OwnStats) Runs.StatsNow = on ? GameChoice.On : GameChoice.Off; // only for the game in front, until it closes
            else { Settings.Stats.On = on; Runs.StatsHeld = Runs.Running.Length > 0; }
            if (on && !Settings.Stats.Used) { Settings.Stats.Used = true; RegisterHotkeys(); }
            StatsEdited();
        }
        public void StatsEdited() { Stats.Sync(); SaveSoon(); Changed?.Invoke(); }

        public bool QuietNow => Sound.Quiet;
        bool autoQuiet;

        /// <summary>Turns everything but the game down, or back up.</summary>
        public void SetQuiet(bool on, bool auto = false)
        {
            if (on == Sound.Quiet) return;
            autoQuiet = on && auto;
            Sound.SetQuiet(on, Runs.Running.Length > 0 ? Runs.Running : Games.Front);
            if (on && !auto && !Settings.Sound.Used) { Settings.Sound.Used = true; RegisterHotkeys(); }
            SaveSoon();
            Changed?.Invoke();
        }
        public void EndAutoQuiet() { if (autoQuiet) SetQuiet(false); }
        int quietTicks; readonly Timer daily = new Timer { Interval = 90 * 1000 };
        /// <summary>Every few seconds while a game runs: catch apps that started playing something since.</summary>
        public void QuietNewApps() { if ((Sound.Quiet || Settings.Sound.Balance != 0) && ++quietTicks % 4 == 0) { Sound.LowerNew(); Sound.KeepBalance(); } }

        /// <summary>The window is hidden (or back): let Windows run us on its low-power cores.</summary>
        public void Quietly(bool on) => Native.SetEco(on);

        /// <summary>Everything on for playing: filters, crosshair and boost.</summary>
        public void GameReady()
        {
            if (!Settings.FiltersOn) SetFiltersOn(true);
            if (!Settings.Crosshair.On && Settings.Crosshair.Picked) Cross.SetOn(true);
            Boost.BoostAll();
            SyncPower();
            SaveSoon();
            Changed?.Invoke();
        }

        public void LookChanged() { Stats.Sync(); SaveSoon(); Changed?.Invoke(); }

        public void SetOnlyInGame(bool on) { Settings.OnlyInGame = on; AutoChanged(); }
        public void SetAutoNight(bool on) { Settings.AutoNight = on; Night.Reset(); AutoChanged(); }
        public void SetNightProfile(string id) { Settings.NightProfileId = id; AutoChanged(); }
        public void SetNightSensitivity(int v) { Settings.NightSensitivity = v; SaveSoon(); Changed?.Invoke(); }

        public void AddGame(string program)
        {
            string place = program ?? ""; program = GameWatch.CleanName(program);
            if (program.Length == 0 || GameWatch.Matches(Settings.Games, program)) return;
            if (RoutineApp.IsFile(place)) { var s = Runs.SetupFor(program); if (s.Path.Length == 0) { s.Path = place; s.Sanitize(); } } // picked from the drive: Play works right away
            Settings.Games.Add(program); Settings.NotGames.RemoveAll(g => string.Equals(g, program, StringComparison.OrdinalIgnoreCase));
            AutoChanged();
        }
        /// <summary>One that was found on this PC: its name, place and way to start come along.</summary>
        public void AddGame(FoundGame g)
        {
            var s = Runs.SetupFor(g.Program); s.Name = g.Name; s.Path = g.Path; s.Launch = g.Launch; s.Sanitize(); Library.Name(Settings.Setups);
            if (GameWatch.Matches(Settings.Games, g.Program)) SaveSoon(); else AddGame(g.Program);
        }
        /// <summary>Something new is in front: if it's an installed game and you want that, it joins your games.</summary>
        void Meet(bool again = false)
        {
            meetTimer.Stop(); if (!Settings.AddGames || !Native.IsWindows || GameInFront || Games.FrontPath.Length == 0) return; string path = Games.FrontPath;
            void Add(FoundGame g) { if (g == null || !Settings.AddGames || GameWatch.Matches(Settings.Games, g.Program) || GameWatch.Matches(Settings.NotGames, g.Program)) return; AddGame(g); if (string.Equals(Games.Front, g.Program, StringComparison.OrdinalIgnoreCase)) { OnFrontChanged(); ShowOsd(g.Name + " is one of your games now", "", Theme.Green, -1, 3000); } }
            if (Library.IsTool(path)) return; if (Library.LooksInstalled(path)) { if (Library.At(path) != null) Add(Library.At(path)); else Library.Look(() => Add(Library.At(path) ?? Library.Unlisted(path)), now: true); return; }
            var other = Library.Unlisted(path); if (other != null) Add(other); else if (!again) meetTimer.Start(); // Windows notes a new game a little after it opens
        }
        readonly Timer meetTimer = new Timer { Interval = 20000 };

        public void RemoveGame(string program)
        {
            Settings.Games.RemoveAll(g => string.Equals(g, program, StringComparison.OrdinalIgnoreCase)); if (!GameWatch.Matches(Settings.NotGames, program)) Settings.NotGames.Add(program);
            Settings.Setups.RemoveAll(g => string.Equals(g.Program, program, StringComparison.OrdinalIgnoreCase));
            AutoChanged();
        }

        void AutoChanged() { if (Hotkeys != null) Hotkeys.Playing = GameInFront; SyncNight(); SyncPower(); Cross.Sync(); ApplyNow(FadeMs); SaveSoon(); }

        public void SetColorVision(ColorVision mode, int strength)
        {
            Settings.ColorVision = mode;
            Settings.ColorVisionStrength = strength;
            ColorMath.SetAssist(mode, strength / 100.0);
            ApplyNow();
            SaveSoon();
        }

        bool capturing;
        /// <summary>Filters off for a moment while the app takes a picture for the preview.</summary>
        public void CapturePause(bool on) { capturing = on; ApplyNow(); }

        const int FadeLength = 240, NightFadeMs = 1500;
        int FadeMs => Settings.SmoothChanges ? FadeLength : 0;

        readonly System.Windows.Forms.Timer weekly = new System.Windows.Forms.Timer { Interval = 90000 };
        public void Start()
        {
            meetTimer.Tick += (o, e) => Meet(again: true);
            weekly.Tick += (o, e) => { weekly.Interval = 6 * 3600 * 1000; Backup.IfDue(this); }; weekly.Start(); // a while after the start, then every few hours
            ui = System.Threading.SynchronizationContext.Current;
            ImportFjordSight();
            Engine.Init(Settings, SaveNow); // recovery flags must hit the disk before the display changes
            Hotkeys = new HotkeyManager();
            Osd = new OsdToast { Look = Settings.Look, Ctl = this };
            RegisterHotkeys();
            Boost.RestorePower(); // left over if the last run ended without cleaning up
            Screens.Restore();
            if (Sound.Owes) Sound.PutBack();
            started = true;
            Games.Start();
            Games.Changed += OnFrontChanged;
            Runs.Changed += OnRunChanged;
            Runs.FrontChanged();
            Pins.Start(); Stream.Start(); if (Settings.Routines.Owed != null && Runs.Running.Length == 0) Routines.PutBack(close: false); // left over from last time
            Stats.Sync();
            Clips.Sync(); Clips.TidyUp();
            Focus.Sync(); // also puts back what a crash left behind
            Bass.Sync();
            SyncNight();
            SyncPower();
            ui?.Post(_ => Cross.Sync(), null); // once the app is up and running
            ApplyNow();
            Undo.Start();
            Sound.KeepBalance(); Discord.Sync(); if (Runs.Running.Length == 0) Downloads.Release(); else Downloads.Sync(); daily.Tick += (o, e) => { daily.Interval = 3600 * 1000; DriveHealth.Daily(this); }; daily.Start();
            SystemEvents.DisplaySettingsChanged += OnDisplaysChanged;
            SystemEvents.SessionSwitch += OnSessionSwitch; SystemEvents.PowerModeChanged += OnPower; wakeTimer.Tick += (o, e) => { wakeTimer.Stop(); OnDisplaysChanged(null, null); };
        }

        readonly Timer wakeTimer = new Timer { Interval = 3000 };
        /// <summary>Back from sleep: screens and sound come up a moment later, and drivers forget colors.</summary>
        void OnPower(object sender, PowerModeChangedEventArgs e) { if (e.Mode != PowerModes.Resume || !OnUiThread(() => OnPower(sender, e))) return; wakeTimer.Stop(); wakeTimer.Start(); }

        bool OnUiThread(Action a)
        {
            if (ui == null || System.Threading.SynchronizationContext.Current == ui) return true;
            ui.Post(_ => a(), null);
            return false;
        }

        void OnDisplaysChanged(object sender, EventArgs e)
        {
            if (!OnUiThread(() => OnDisplaysChanged(sender, e))) return;
            Engine.OnDisplaysChanged(ShownValues, FilterShowing);
            Stats.Sync(); Extras.Sync(); Second.Sync(); Focus.Sync(); Pins.Again(); // everything that has its place on a screen
            Cross.Sync(); // the middle of the screen may have moved
            Changed?.Invoke();
        }

        /// <summary>The first run after the two apps became one: brings your Fjord Sight crosshairs over.</summary>
        void ImportFjordSight()
        {
            var c = Settings.Crosshair;
            if (c.Imported) return;
            c.Imported = true;
            try
            {
                int n = OldFjordSight.Import(Settings, Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), Theme.Scale);
                if (n < 0) return;
                if (OldFjordSight.Running) c.On = false; // it's still drawing its own; two would sit on top of each other
                if (n > 0) Toast?.Invoke(n == 1 ? "Your Fjord Sight crosshair is here now" : "Your " + n + " Fjord Sight crosshairs are here now");
            }
            catch (Exception ex) { Program.Log(ex, quiet: true); }
            SaveSoon();
        }

        void OnSessionSwitch(object sender, SessionSwitchEventArgs e)
        {
            if (!OnUiThread(() => OnSessionSwitch(sender, e))) return;
            if (e.Reason == SessionSwitchReason.SessionUnlock || e.Reason == SessionSwitchReason.ConsoleConnect || e.Reason == SessionSwitchReason.RemoteConnect)
                Engine.OnDisplaysChanged(ShownValues, FilterShowing);
        }

        // ---------------- profiles ----------------

        public IEnumerable<Profile> BuiltIns => Presets.All;
        public List<Profile> UserProfiles => Settings.UserProfiles;

        public IEnumerable<Profile> AllProfiles()
        {
            yield return CustomProfile;
            foreach (var p in Presets.All) yield return p;
            foreach (var p in Settings.UserProfiles) yield return p;
        }

        public Profile Find(string id) => AllProfiles().FirstOrDefault(p => p.Id == id);

        /// <summary>The profile you picked.</summary>
        public Profile Selected => Find(Settings.SelectedProfileId) ?? CustomProfile;

        /// <summary>The picked profile's values.</summary>
        public FilterValues AppliedValues => ValuesOf(Selected);

        /// <summary>The profile the editor is showing: the one you're editing, otherwise the one on screen.</summary>
        public Profile EditSelected => draft != null ? (Find(draft.Id) ?? CustomProfile) : Selected;

        /// <summary>The preset an edited draft started from (e.g. Winter for "Winter · edited"), if any.</summary>
        public Profile EditOrigin => draft?.FromId != null ? Find(draft.FromId) : null;

        /// <summary>The values the sliders show and edit.</summary>
        public FilterValues CurrentValues => draft != null ? draft.V : AppliedValues;

        /// <summary>Short name for what's being edited, e.g. "Winter · edited".</summary>
        public string EditName
        {
            get
            {
                if (draft == null) return Selected.Name;
                if (draft.From != null) return draft.From + " · edited";
                var p = EditSelected;
                return p.Name + (draft.V.SameAs(ValuesOf(p)) ? "" : " · edited");
            }
        }

        Draft EnsureDraft() => draft ?? (draft = new Draft { Id = Settings.SelectedProfileId, V = AppliedValues.Clone() });

        /// <summary>Picks a profile. From the window it goes to the preview first; hotkeys and the tray put it straight on screen.</summary>
        public void Select(Profile p, bool fromHotkey = false)
        {
            if (p == null) return;
            if (fromHotkey) { Put(p.Id, true); return; }
            draft = new Draft { Id = p.Id, V = ValuesOf(p).Clone() };
            OnValuesEdited(immediate: true);
        }

        /// <summary>Editing a built-in preset turns it into Custom, so presets stay intact.</summary>
        public void SetValue(FilterParam param, double v)
        {
            var d = EnsureDraft();
            d.V.Set(param, v);
            var p = Find(d.Id) ?? CustomProfile;
            if (p.BuiltIn && p.Id != Presets.CustomId && !d.V.SameAs(p.Values)) { d.From = p.Name; d.FromId = p.Id; d.Id = Presets.CustomId; }
            OnValuesEdited();
        }

        /// <summary>A whole set of values at once, into the preview.</summary>
        public void SetValues(FilterValues v) { draft = new Draft { Id = Presets.CustomId, V = v.Clone() }; draft.V.Sanitize(); OnValuesEdited(immediate: true); }

        public void ResetValues(params FilterParam[] ps)
        {
            var d = EnsureDraft();
            foreach (var x in ps) d.V.Set(x, ParamSpec.Of(x).Default);
            var p = Find(d.Id) ?? CustomProfile;
            if (p.BuiltIn && p.Id != Presets.CustomId && !d.V.SameAs(p.Values)) { d.From = p.Name; d.FromId = p.Id; d.Id = Presets.CustomId; }
            OnValuesEdited();
        }

        void OnValuesEdited(bool immediate = false)
        {
            if (draft != null && !PendingChanges) draft = null; // back to exactly what's on screen
            if (Settings.AutoApply) { Commit(quiet: true, immediate: immediate); return; }
            Changed?.Invoke();
        }

        /// <summary>Apply: puts the edits on screen and into your settings.</summary>
        public void Commit(bool quiet = false, bool immediate = true)
        {
            if (draft == null) { if (!quiet) ApplyNow(); return; }
            var d = draft;
            draft = null;
            var p = Find(d.Id) ?? CustomProfile;
            if (p.Id == Presets.CustomId) { Settings.Custom = d.V.Clone(); Settings.SelectedProfileId = Presets.CustomId; }
            else if (!p.BuiltIn) { p.Values = d.V.Clone(); Settings.SelectedProfileId = p.Id; }
            else if (d.V.SameAs(p.Values)) Settings.SelectedProfileId = p.Id;
            else { Settings.Custom = d.V.Clone(); Settings.SelectedProfileId = Presets.CustomId; }
            if (!quiet) Settings.FiltersOn = true; // pressing Apply means "show me this"
            Night.Hold(); Runs.FilterHeld = Runs.Running.Length > 0;
            SyncNight();
            if (immediate) ApplyNow(FadeMs); else RequestApply();
            SaveSoon();
            if (!quiet) Toast?.Invoke("Applied " + Selected.Name);
            Changed?.Invoke();
        }

        /// <summary>Drops the edits; the editor goes back to what's on screen.</summary>
        public void Discard()
        {
            if (draft == null) return;
            draft = null;
            Changed?.Invoke();
        }

        public Profile SaveAsProfile(string name)
        {
            var p = new Profile { Name = UniqueName(string.IsNullOrWhiteSpace(name) ? "My profile" : name.Trim()), Values = CurrentValues.Clone() };
            Settings.UserProfiles.Add(p);
            draft = null;
            Settings.SelectedProfileId = p.Id; // saving also applies it
            RequestApply(immediate: true);
            SaveSoon();
            StructureChanged?.Invoke();
            Changed?.Invoke();
            return p;
        }

        public void Rename(Profile p, string name)
        {
            if (p == null || p.BuiltIn || string.IsNullOrWhiteSpace(name)) return;
            name = name.Trim();
            if (name.Length > 40) name = name.Substring(0, 40);
            p.Name = name == p.Name ? name : UniqueName(name);
            SaveSoon();
            StructureChanged?.Invoke();
        }

        public FilterValues ValuesOf(Profile p) => p.Id == Presets.CustomId ? Settings.Custom : p.Values;

        public void Duplicate(Profile p)
        {
            var copy = new Profile { Name = UniqueName(p.Id == Presets.CustomId ? "My profile" : p.Name + " copy"), Values = ValuesOf(p).Clone() };
            Settings.UserProfiles.Add(copy);
            SaveSoon();
            StructureChanged?.Invoke();
        }

        public void Delete(Profile p)
        {
            if (p == null || p.BuiltIn) return;
            Settings.UserProfiles.Remove(p);
            Settings.ProfileKeys.RemoveAll(k => k.ProfileId == p.Id);
            if (draft != null && draft.Id == p.Id) { draft.Id = Presets.CustomId; draft.From = p.Name; }
            if (Settings.SelectedProfileId == p.Id)
            {
                Settings.Custom = p.Values.Clone();
                Settings.SelectedProfileId = Presets.CustomId;
            }
            if (Settings.NightProfileId == p.Id) Settings.NightProfileId = "builtin.night";
            foreach (var g in Settings.Setups) if (g.Filter == p.Id) g.Filter = "";
            RegisterHotkeys();
            SaveSoon();
            StructureChanged?.Invoke();
            Changed?.Invoke();
        }

        public int Import(List<Profile> list)
        {
            foreach (var p in list)
            {
                p.Name = UniqueName(p.Name);
                Settings.UserProfiles.Add(p);
            }
            if (list.Count > 0)
            {
                SaveSoon();
                StructureChanged?.Invoke();
            }
            return list.Count;
        }

        string UniqueName(string name)
        {
            var names = new HashSet<string>(AllProfiles().Select(p => p.Name), StringComparer.OrdinalIgnoreCase);
            if (!names.Contains(name)) return name;
            for (int i = 2; ; i++) if (!names.Contains($"{name} {i}")) return $"{name} {i}";
        }

        // ---------------- applying ----------------

        public void RequestApply(bool immediate = false)
        {
            applyPending = true;
            if (immediate) { applyTimer.Stop(); ApplyNow(); }
            else if (!applyTimer.Enabled) applyTimer.Start();
        }

        /// <summary>
        /// Sends what's applied to the screen, fading over fadeMs. Draft edits are never sent here; Commit them first.
        /// </summary>
        public void ApplyNow(int fadeMs = 0)
        {
            applyPending = false;
            Applied = FilterShowing && !capturing ? OnScreen.Id : "";
            Engine.ApplySmooth(ShownValues.Clone(), FilterShowing && !capturing, capturing || !Settings.SmoothChanges ? 0 : fadeMs);
            Changed?.Invoke();
        }

        public void SetFiltersOn(bool on, bool fromHotkey = false)
        {
            // a game with its own filter: on and off are about that one, and your desktop stays how it is
            if (Runs.OwnFilter && !Prove.Testing(this, "filters")) { Runs.FilterOff = !on; if (on && Runs.Filter == "off") Runs.FilterPick = Settings.SelectedProfileId; }
            else { Settings.FiltersOn = on; Runs.FilterOff = !on && Runs.Running.Length > 0; SaveSoon(); }
            SyncNight();
            ApplyNow(FadeMs);
            if (fromHotkey) ShowOsd(on ? "Filters on" : "Filters off", !on ? "" : Waiting && Runs.Filter.Length == 0 ? "once " + GameNames + " is in front" : OnScreen.Name, on ? Theme.Green : Theme.TextMuted);
            Changed?.Invoke();
        }

        public void SetAutoApply(bool on)
        {
            Settings.AutoApply = on;
            if (on && PendingChanges) Commit(quiet: true);
            SaveSoon();
            Changed?.Invoke();
        }

        public void SetEngine(EngineMode m)
        {
            if (Settings.Engine == m) return;
            Engine.ResetDisplay();
            Settings.Engine = m;
            ApplyNow();
            SaveSoon();
        }

        public void SetUseNv(bool on)
        {
            Settings.UseNvVibrance = on;
            ApplyNow();
            SaveSoon();
        }

        /// <summary>The status line under the sliders.</summary>
        public string StatusLine
        {
            get
            {
                if (PendingChanges) return "Only in the preview";
                if (Runs.Filter == "off") return "Off for " + GameWatch.Pretty(Runs.Running);
                if (GameFilter != null && !NightOnScreen) return GameFilter.Name + " for " + GameWatch.Pretty(Runs.Running);
                if (!Settings.FiltersOn) return "Filters are off";
                if (Waiting) return "Waiting for " + GameNames;
                if (NightOnScreen) return "Night: " + NightProfile.Name + " applied";
                var p = Selected;
                if (p.Id == Presets.CustomId) return AppliedValues.IsNeutral ? "Neutral, no change to the screen" : "Custom values applied";
                return (p.BuiltIn ? "Preset " : "Profile ") + p.Name + " applied";
            }
        }

        /// <summary>"Rust", "Rust or cs2", "one of your games".</summary>
        public string GameNames => Settings.Games.Count == 0 ? "a game" : Settings.Games.Count > 2 ? "one of your games" :
            string.Join(" or ", Settings.Games.Select(GameWatch.Pretty));

        public Color StatusColor =>
            PendingChanges ? Theme.Amber :
            Runs.Filter == "off" || (!Settings.FiltersOn && GameFilter == null) ? Theme.TextDim :
            Waiting ? Theme.Blue :
            Engine.Health == EngineHealth.Error ? Theme.Red :
            Engine.Health == EngineHealth.Warning ? Theme.Amber : Theme.Green;

        // ---------------- hotkeys ----------------

        public Hotkey KeyFor(Profile p) => Settings.ProfileKeys.FirstOrDefault(k => k.ProfileId == p.Id)?.Key;

        public void SetProfileKey(Profile p, Hotkey key)
        {
            Settings.ProfileKeys.RemoveAll(k => k.ProfileId == p.Id);
            if (key != null && !key.IsEmpty)
            {
                RemoveKeyEverywhere(key);
                Settings.ProfileKeys.Add(new ProfileKey { ProfileId = p.Id, Key = key });
            }
            RegisterHotkeys();
            SaveSoon();
            Changed?.Invoke();
        }

        public void SetBindKey(KeyBind b, Hotkey key)
        {
            if (key != null && !key.IsEmpty) RemoveKeyEverywhere(key);
            b.Key = key ?? new Hotkey();
            RegisterHotkeys(); SaveSoon(); Changed?.Invoke();
        }

        public void SetGlobalKey(string which, Hotkey key)
        {
            if (key != null && !key.IsEmpty) RemoveKeyEverywhere(key);
            key = key ?? new Hotkey();
            switch (which)
            {
                case "filters": Settings.ToggleFiltersKey = key; break;
                case "next": Settings.NextProfileKey = key; break;
                case "window": Settings.ShowWindowKey = key; break;
                case "menu": Settings.Quick.Key = key; if (!key.IsEmpty) Settings.Quick.On = true; break; // a key that does nothing would only look broken
                case "stats": Settings.Stats.ToggleKey = key; Settings.Stats.Used = true; break;
                case "clip": Settings.Clips.Key = key; Settings.Clips.Used = true; break;
                case "quiet": Settings.Sound.QuietKey = key; Settings.Sound.Used = true; break;
                case "crosshair": Settings.Crosshair.ToggleKey = key; break;
                case "crosshair-next": Settings.Crosshair.NextKey = key; break;
                case "crosshair-prev": Settings.Crosshair.PrevKey = key; break;
            }
            RegisterHotkeys();
            SaveSoon();
            Changed?.Invoke();
        }

        /// <summary>One key can only do one thing.</summary>
        void RemoveKeyEverywhere(Hotkey key)
        {
            Settings.ProfileKeys.RemoveAll(k => k.Key.SameAs(key));
            if (Settings.ToggleFiltersKey.SameAs(key)) Settings.ToggleFiltersKey = new Hotkey();
            if (Settings.NextProfileKey.SameAs(key)) Settings.NextProfileKey = new Hotkey();
            if (Settings.ShowWindowKey.SameAs(key)) Settings.ShowWindowKey = new Hotkey();
            if (Settings.Clips.Key.SameAs(key)) Settings.Clips.Key = new Hotkey();
            foreach (var b in Settings.Binds) if (b.Key.SameAs(key)) b.Key = new Hotkey();
            if (Settings.Quick.Key.SameAs(key)) Settings.Quick.Key = new Hotkey();
            if (Settings.Stats.ToggleKey.SameAs(key)) Settings.Stats.ToggleKey = new Hotkey();
            if (Settings.Sound.QuietKey.SameAs(key)) Settings.Sound.QuietKey = new Hotkey();
            var c = Settings.Crosshair;
            if (c.ToggleKey.SameAs(key)) c.ToggleKey = new Hotkey();
            if (c.NextKey.SameAs(key)) c.NextKey = new Hotkey();
            if (c.PrevKey.SameAs(key)) c.PrevKey = new Hotkey();
        }

        public Action ShowWindowRequested;

        public void RegisterHotkeys()
        {
            if (Hotkeys == null) return;
            Hotkeys.Clear();
            if (Hotkeys.Suspended) return;
            Hotkeys.Add(Settings.ToggleFiltersKey, "Toggle filters", () => SetFiltersOn(!FilterSwitch, true));
            Hotkeys.Add(Settings.NextProfileKey, "Next profile", NextProfile);
            Hotkeys.Add(Settings.ShowWindowKey, "Show window", () => ShowWindowRequested?.Invoke());
            foreach (var b in Settings.Binds)
            {
                var bind = b; var a = KeyActions.Find(b.Action);
                if (a != null) Hotkeys.Add(b.Key, a.Name, () => KeyActions.Run(this, bind), a.Repeat);
            }
            if (Settings.Quick.On) Hotkeys.Add(Settings.Quick.Key, "Quick menu", () => Quick.Toggle());
            if (Settings.Stats.Used) Hotkeys.Add(Settings.Stats.ToggleKey, "Stats overlay", () => SetStats(!StatsSwitch));
            if (Settings.Clips.Used) Hotkeys.Add(Settings.Clips.Key, "Save a clip", () => Clips.Save());
            if (Settings.Sound.Used) Hotkeys.Add(Settings.Sound.QuietKey, "Quiet other apps", () => { SetQuiet(!QuietNow); ShowOsd(QuietNow ? "Other apps are quiet" : "Other apps are back", "", QuietNow ? Theme.Green : Theme.TextMuted); });
            if (Settings.Crosshair.Picked)
            {
                var c = Settings.Crosshair;
                Hotkeys.Add(c.ToggleKey, "Crosshair", () => { bool on = !CrosshairSwitch; Cross.SetOn(on); ShowOsd(on ? "Crosshair on" : "Crosshair off", on ? Cross.ShownName : "", on ? Theme.Green : Theme.TextMuted); });
                Hotkeys.Add(c.NextKey, "Next crosshair", () => ShowOsd(Cross.Step(1), "crosshair", Theme.Green));
                Hotkeys.Add(c.PrevKey, "Previous crosshair", () => ShowOsd(Cross.Step(-1), "crosshair", Theme.Green));
            }
            foreach (var pk in Settings.ProfileKeys)
            {
                var id = pk.ProfileId;
                var p = Find(id);
                if (p == null) continue;
                Hotkeys.Add(pk.Key, p.Name, () => ProfileHotkey(id));
            }
            Hotkeys.Playing = GameInFront; Hotkeys.Loosen();
            Quick.TakeKeys();
            Changed?.Invoke();
        }

        public List<string> HotkeyFailures => Hotkeys?.Failures ?? new List<string>();

        public void SuspendHotkeys(bool suspend)
        {
            if (Hotkeys == null) return;
            Hotkeys.Suspended = suspend;
            if (suspend) Hotkeys.Clear(); else RegisterHotkeys();
        }

        internal void ProfileHotkey(string id)
        {
            var p = Find(id);
            if (p == null) return;
            if (OnScreen.Id == id && FilterShowing)
            {
                SetFiltersOn(false, true); // pressing the same profile key again turns filters off
                return;
            }
            Put(id, true);
            ShowOsd(p.Name, "applied", Theme.Green);
        }

        /// <summary>A profile straight on screen, from a key or the tray. In a game with its own filter it's for that game, until it closes.</summary>
        void Put(string id, bool on)
        {
            draft = null; Night.Hold(); Runs.Tuned = null;
            if (Runs.OwnFilter) { Runs.FilterPick = id; Runs.FilterOff = !on; }
            else { Settings.SelectedProfileId = id; Settings.FiltersOn = on; Runs.FilterHeld = Runs.Running.Length > 0; SaveSoon(); }
            SyncNight();
            ApplyNow(FadeMs);
        }

        /// <summary>One value up or down by key, starting from what's on screen.</summary>
        public void Tune(FilterParam p, double value)
        {
            if (Runs.OwnFilter && FilterShowing) { var v = ShownValues.Clone(); v.Set(p, value); Night.Hold(); Runs.Tuned = v; RequestApply(); return; }
            var from = FilterShowing ? OnScreen : Selected; draft = null;
            if (from.Id != Settings.SelectedProfileId) { Settings.SelectedProfileId = from.Id; }
            SetValue(p, value); Commit(quiet: true, immediate: false); if (!Settings.FiltersOn) SetFiltersOn(true);
        }

        void NextProfile()
        {
            var list = AllProfiles().Where(p => p.Id != Presets.CustomId || !Settings.Custom.IsNeutral).ToList(); // a Custom that does nothing would look like the key broke
            string at = Runs.OwnFilter && FilterShowing ? Daytime.Id : Settings.SelectedProfileId; int i = list.FindIndex(p => p.Id == at);
            var next = list[(i + 1 + list.Count) % list.Count];
            Put(next.Id, true);
            ShowOsd(next.Name, "applied", Theme.Green);
        }

        internal void ShowOsd(string title, string detail, Color dot, double level = -1, int hold = 0)
        {
            if (Osd == null) return;
            if (Form.ActiveForm is MainForm) { if (level >= 0) Toast?.Invoke(title + ": " + detail); return; } // the app itself is in front, the UI already shows it
            if (Settings.ShowOsd || hold > 0) Osd.Show(title, detail, dot, level, hold);
        }

        // ---------------- resolution ----------------

        /// <summary>The size picked on the Resolution page, on or off.</summary>
        public void ToggleStretch()
        {
            var s = Settings.Screen;
            if (Screens.Wanted != null) { UseSize(null); return; }
            if (!s.Picked) { ShowOsd("No resolution picked", "Pick one on the Resolution page", Theme.Amber); return; }
            UseSize(new ScreenMode(s.W, s.H, s.Hz));
        }

        /// <summary>Switches the desktop to a size, or back to normal with null.</summary>
        public void UseSize(ScreenMode m, string device = null, Action<bool> done = null)
        {
            Screens.SetYours(m, device, ok =>
            {
                ShowOsd(ok ? m == null ? "Normal resolution" : m.Name : ResolutionPage.Refused(this, m), ok && m != null ? m.Shape : "", ok ? Theme.Green : Theme.Red);
                Changed?.Invoke(); done?.Invoke(ok);
            });
        }

        // ---------------- system ----------------

        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

        public void SetStartWithWindows(bool on)
        {
            Settings.StartWithWindows = on;
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(RunKey, true) ?? Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (on) k.SetValue("Vivid", "\"" + Application.ExecutablePath + "\" --tray");
                    else if (k.GetValue("Vivid") != null) k.DeleteValue("Vivid", false);
                }
            }
            catch { Toast?.Invoke("Could not change the startup setting"); }
            SaveSoon();
            Changed?.Invoke();
        }

        /// <summary>
        /// Keeps the Run entry pointing at this exe if the user moved it. A Run entry the installer
        /// added ("Start with Windows" in setup) also turns the setting on, so the toggle matches.
        /// </summary>
        public void SyncStartupEntry()
        {
            bool entry = false;
            try { using (var k = Registry.CurrentUser.OpenSubKey(RunKey)) entry = k?.GetValue("Vivid") != null; } catch { }
            if (Settings.StartWithWindows || entry) SetStartWithWindows(true);
        }

        public void UnlockGammaRange()
        {
            try
            {
                var psi = new ProcessStartInfo("reg.exe",
                    "add \"HKLM\\SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\ICM\" /v GdiIcmGammaRange /t REG_DWORD /d 256 /f")
                { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden };
                using (var p = Process.Start(psi)) p?.WaitForExit(15000);
                Toast?.Invoke(ColorEngine.GammaRangeUnlocked ? "Gamma range unlocked. Restart Windows to finish." : "Gamma range was not changed");
            }
            catch { Toast?.Invoke("Unlock cancelled"); }
            Changed?.Invoke();
        }

        /// <summary>Settings were put back to what they were: everything that follows them looks again.</summary>
        internal void Restored(ICollection<string> what)
        {
            var s = Settings; s.Sanitize(); draft = null; bool Any(string start) => what.Any(w => w.StartsWith(start, StringComparison.Ordinal)); void Try(Action a) { try { a(); } catch (Exception ex) { Program.Log(ex, quiet: true); } }
            if (what.Contains("StartWithWindows")) Try(() => SetStartWithWindows(s.StartWithWindows)); if (Any("ColorVision")) ColorMath.SetAssist(s.ColorVision, s.ColorVisionStrength / 100.0); if (Any("Setups") || Any("Games")) Library.Name(s.Setups);
            Try(RegisterHotkeys); Try(Runs.FrontChanged); Try(SyncNight); Try(SyncPower); Try(Cross.Sync); Try(Stats.Sync); Try(Pads.Sync); Try(Clips.Sync); Try(Second.Sync); Try(Focus.Sync); Try(Extras.Sync); Try(Bass.Edited); Try(Stream.Sync); Try(Discord.Sync); Try(Downloads.Sync); if (Any("Sound.Balance") || Any("Sound.Chat")) Try(() => Sound.SetBalance(s.Sound.Balance, true)); if (Sound.Quiet) Try(Sound.Relevel);
            Try(() => ApplyNow(FadeMs)); StructureChanged?.Invoke(); WasRestored?.Invoke(Any("Look.")); Changed?.Invoke();
        }
        /// <summary>For the window. True: colors, sizes or the background are among it.</summary>
        public event Action<bool> WasRestored;

        public void RaiseToast(string s) => Toast?.Invoke(s);
        public void RaiseChanged() => Changed?.Invoke();

        public void SaveSoon() { saveTimer.Stop(); saveTimer.Start(); }

        public void SaveNow() { saveTimer.Stop(); if (started) Undo.Look(); Storage.Save(Settings); }

        bool gone;
        public void Dispose()
        {
            if (gone) return; gone = true;
            SystemEvents.DisplaySettingsChanged -= OnDisplaysChanged;
            SystemEvents.SessionSwitch -= OnSessionSwitch; SystemEvents.PowerModeChanged -= OnPower; wakeTimer.Dispose(); meetTimer.Dispose(); weekly.Dispose();
            applyTimer.Stop(); watchdogTimer.Stop(); nightTimer.Stop(); powerTimer.Stop();
            daily.Dispose(); Sound.RestBalance(); Discord.Dispose(); Reading.Dispose(); Downloads.Dispose(); Routines.Dispose(); Pins.Dispose(); Stream.Dispose(); Second.Dispose(); Pads.Dispose(); Quick.Dispose(); Clips.Dispose(); Bass.Dispose(); Focus.Dispose(); Extras.Dispose();
            var unfinished = Recorder.End((int)(DateTime.Now - recordedFrom).TotalSeconds); if (unfinished != null) History.Add(unfinished);
            Runs.Dispose();
            Screens.Restore();
            if (Sound.Quiet) Sound.SetQuiet(false, "");
            Sound.Sys.Flush();
            Stats.Dispose();
            Boost.RevertHz();
            Boost.RestorePower();
            Games.Dispose();
            sampler.Dispose();
            Cross.Dispose();
            Hotkeys?.Dispose();
            Osd?.Dispose();
            Engine.Shutdown();
            SaveNow();
        }
    }
}
