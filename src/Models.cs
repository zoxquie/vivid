using System;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Windows.Forms;

namespace Vivid
{
    public enum FilterParam { Brightness, Contrast, Saturation, Hue, NightVision, Shadows, Highlights, Temperature, Tint }

    /// <summary>The filter values. Defaults are neutral (no change to the screen).</summary>
    public class FilterValues
    {
        public double Brightness { get; set; } = 0;   // -0.50 .. +0.50  (offset)
        public double Contrast { get; set; } = 1;     //  0.50 .. 2.00   (around mid-grey)
        public double Saturation { get; set; } = 1;   //  0.00 .. 3.00
        public double Hue { get; set; } = 0;          // -180 .. +180 degrees
        public double NightVision { get; set; } = 1;  //  1.00 .. 3.00   (shadow lift / gamma)
        public double Shadows { get; set; } = 0;      // -100 .. +100    (dark areas only)
        public double Highlights { get; set; } = 0;   // -100 .. +100    (bright areas only)
        public double Temperature { get; set; } = 0;  // -100 cool .. +100 warm
        public double Tint { get; set; } = 0;         // -100 green .. +100 magenta

        public FilterValues Clone() => (FilterValues)MemberwiseClone();

        public double Get(FilterParam p)
        {
            switch (p)
            {
                case FilterParam.Brightness: return Brightness;
                case FilterParam.Contrast: return Contrast;
                case FilterParam.Saturation: return Saturation;
                case FilterParam.Hue: return Hue;
                case FilterParam.Shadows: return Shadows;
                case FilterParam.Highlights: return Highlights;
                case FilterParam.Temperature: return Temperature;
                case FilterParam.Tint: return Tint;
                default: return NightVision;
            }
        }

        public void Set(FilterParam p, double v)
        {
            var spec = ParamSpec.Of(p);
            v = spec.Clamp(v);
            switch (p)
            {
                case FilterParam.Brightness: Brightness = v; break;
                case FilterParam.Contrast: Contrast = v; break;
                case FilterParam.Saturation: Saturation = v; break;
                case FilterParam.Hue: Hue = v; break;
                case FilterParam.Shadows: Shadows = v; break;
                case FilterParam.Highlights: Highlights = v; break;
                case FilterParam.Temperature: Temperature = v; break;
                case FilterParam.Tint: Tint = v; break;
                default: NightVision = v; break;
            }
        }

        public void Sanitize()
        {
            foreach (FilterParam p in Enum.GetValues(typeof(FilterParam)))
            {
                double v = Get(p);
                if (double.IsNaN(v) || double.IsInfinity(v)) v = ParamSpec.Of(p).Default;
                Set(p, v);
            }
        }

        public bool IsNeutral
        {
            get
            {
                foreach (FilterParam p in Enum.GetValues(typeof(FilterParam)))
                    if (Math.Abs(Get(p) - ParamSpec.Of(p).Default) > 1e-6) return false;
                return true;
            }
        }

        public bool SameAs(FilterValues o)
        {
            if (o == null) return false;
            foreach (FilterParam p in Enum.GetValues(typeof(FilterParam)))
                if (Math.Abs(Get(p) - o.Get(p)) > 1e-6) return false;
            return true;
        }

        /// <summary>Halfway points between two sets of values, for fades. t = 0 is a, t = 1 is b.</summary>
        public static FilterValues Lerp(FilterValues a, FilterValues b, double t)
        {
            var r = new FilterValues();
            foreach (FilterParam p in Enum.GetValues(typeof(FilterParam))) r.Set(p, a.Get(p) + (b.Get(p) - a.Get(p)) * t);
            return r;
        }

        /// <summary>Text that changes whenever any value does (cache keys).</summary>
        public string Key() => string.Format(CultureInfo.InvariantCulture, "{0:F3}|{1:F3}|{2:F3}|{3:F1}|{4:F3}|{5:F1}|{6:F1}|{7:F1}|{8:F1}",
            Brightness, Contrast, Saturation, Hue, NightVision, Shadows, Highlights, Temperature, Tint);

        public static FilterValues Make(double b, double c, double s, double h, double nv) =>
            new FilterValues { Brightness = b, Contrast = c, Saturation = s, Hue = h, NightVision = nv };
    }

    /// <summary>Range, default and display format of a filter parameter.</summary>
    public sealed class ParamSpec
    {
        public string Name;
        public double Min, Max, Default, Step;
        public bool Signed;
        public string Suffix = "";
        public int Decimals = 2;

        public double Clamp(double v) => Math.Max(Min, Math.Min(Max, v));

        public string Format(double v)
        {
            string fmt = Decimals == 0 ? "0" : "0." + new string('0', Decimals);
            double r = Math.Round(v, Decimals, MidpointRounding.AwayFromZero);
            if (r == 0) r = 0; // drop negative zero
            string s = r.ToString(fmt, CultureInfo.InvariantCulture);
            if (Signed && r > 0) s = "+" + s;
            return s + Suffix;
        }

        public static readonly ParamSpec Brightness = new ParamSpec { Name = "Brightness", Min = -0.5, Max = 0.5, Default = 0, Step = 0.01, Signed = true };
        public static readonly ParamSpec Contrast = new ParamSpec { Name = "Contrast", Min = 0.5, Max = 2.0, Default = 1, Step = 0.01 };
        public static readonly ParamSpec Saturation = new ParamSpec { Name = "Saturation", Min = 0, Max = 3.0, Default = 1, Step = 0.01 };
        public static readonly ParamSpec Hue = new ParamSpec { Name = "Hue rotation", Min = -180, Max = 180, Default = 0, Step = 1, Signed = true, Decimals = 0, Suffix = "°" };
        public static readonly ParamSpec NightVision = new ParamSpec { Name = "Night vision", Min = 1, Max = 3.0, Default = 1, Step = 0.01 };

        static ParamSpec Hundred(string name) => new ParamSpec { Name = name, Min = -100, Max = 100, Default = 0, Step = 1, Signed = true, Decimals = 0 };
        public static readonly ParamSpec Shadows = Hundred("Shadows"), Highlights = Hundred("Highlights"),
            Temperature = Hundred("Temperature"), Tint = Hundred("Tint");

        public static ParamSpec Of(FilterParam p)
        {
            switch (p)
            {
                case FilterParam.Shadows: return Shadows;
                case FilterParam.Highlights: return Highlights;
                case FilterParam.Temperature: return Temperature;
                case FilterParam.Tint: return Tint;
                case FilterParam.Brightness: return Brightness;
                case FilterParam.Contrast: return Contrast;
                case FilterParam.Saturation: return Saturation;
                case FilterParam.Hue: return Hue;
                default: return NightVision;
            }
        }

        /// <summary>Parses user typed numbers, accepting both "1.25" and "1,25".</summary>
        public static bool TryParse(string text, out double v)
        {
            text = (text ?? "").Trim().ToLowerInvariant().Replace("°", "").Replace("px", "").Replace("%", "").Replace(",", ".").Replace("+", "").Trim();
            return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out v);
        }
    }

    /// <summary>A keyboard shortcut. Key is a System.Windows.Forms.Keys key code (no modifiers).</summary>
    public class Hotkey
    {
        public int Key { get; set; }
        public int Mods { get; set; } // Native.MOD_* flags

        public Hotkey() { }
        public Hotkey(Keys key, uint mods = 0) { Key = (int)key; Mods = (int)mods; }

        public bool IsEmpty => Key == 0;
        public Hotkey Clone() => new Hotkey { Key = Key, Mods = Mods };
        public bool SameAs(Hotkey o) => o != null && o.Key == Key && o.Mods == Mods && !IsEmpty;
        /// <summary>A key you type or move with. As a hotkey it stops doing that in every program.</summary>
        public bool TypesWith()
        {
            if (IsEmpty || (Mods & ~(int)Native.MOD_SHIFT) != 0) return false; var k = (Keys)Key;
            return k >= Keys.A && k <= Keys.Z || k >= Keys.D0 && k <= Keys.D9 || k >= Keys.Left && k <= Keys.Down || k == Keys.Space || k == Keys.Enter || k == Keys.Tab || k >= Keys.OemSemicolon && k <= Keys.OemQuestion || k >= Keys.OemOpenBrackets && k <= Keys.OemQuotes;
        }

        public override string ToString()
        {
            if (IsEmpty) return "";
            var sb = new StringBuilder();
            if ((Mods & Native.MOD_CONTROL) != 0) sb.Append("Ctrl+");
            if ((Mods & Native.MOD_ALT) != 0) sb.Append("Alt+");
            if ((Mods & Native.MOD_SHIFT) != 0) sb.Append("Shift+");
            if ((Mods & Native.MOD_WIN) != 0) sb.Append("Win+");
            sb.Append(KeyName((Keys)Key));
            return sb.ToString();
        }

        public static string KeyName(Keys k)
        {
            if (k >= Keys.D0 && k <= Keys.D9) return ((int)(k - Keys.D0)).ToString();
            if (k >= Keys.NumPad0 && k <= Keys.NumPad9) return "Num " + (int)(k - Keys.NumPad0);
            switch (k)
            {
                case Keys.Oemtilde: return "`";
                case Keys.OemMinus: return "-";
                case Keys.Oemplus: return "=";
                case Keys.OemOpenBrackets: return "[";
                case Keys.OemCloseBrackets: return "]";
                case Keys.OemPipe: return "\\";
                case Keys.OemSemicolon: return ";";
                case Keys.OemQuotes: return "'";
                case Keys.Oemcomma: return ",";
                case Keys.OemPeriod: return ".";
                case Keys.OemQuestion: return "/";
                case Keys.Multiply: return "Num *";
                case Keys.Add: return "Num +";
                case Keys.Subtract: return "Num -";
                case Keys.Divide: return "Num /";
                case Keys.Decimal: return "Num .";
                case Keys.Prior: return "PgUp";
                case Keys.Next: return "PgDn";
                case Keys.Capital: return "Caps";
                case Keys.Scroll: return "ScrLk";
                case Keys.Pause: return "Pause";
                case Keys.Insert: return "Ins";
                case Keys.Delete: return "Del";
                case Keys.XButton1: return "Mouse 4";
                case Keys.XButton2: return "Mouse 5";
            }
            return k.ToString();
        }
    }

    public class Profile
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N");
        public string Name { get; set; } = "Profile";
        public FilterValues Values { get; set; } = new FilterValues();

        [System.Web.Script.Serialization.ScriptIgnore]
        public bool BuiltIn { get; set; }

        /// <summary>Which procedural thumbnail to draw for built-in presets.</summary>
        [System.Web.Script.Serialization.ScriptIgnore]
        public string Art { get; set; } = "";
    }

    public class ProfileKey
    {
        public string ProfileId { get; set; }
        public Hotkey Key { get; set; }
    }

    /// <summary>Colour vision correction, applied on top of every profile.</summary>
    public enum ColorVision { Off = 0, RedWeak = 1, GreenWeak = 2, BlueWeak = 3 }

    public enum EngineMode { ScreenMatrix = 0, GammaRamp = 1 }

    /// <summary>State written before touching the display, so a crash can be undone at next launch.</summary>
    public class RecoveryState
    {
        public bool GammaDirty { get; set; }
        public List<int> NvOriginalLevels { get; set; }
    }

    public class AppSettings
    {
        /// <summary>Which version of the app these are for: 1 is anything before 4.0, 4 before 7.3.</summary>
        public int Version { get; set; } = 5;
        public EngineMode Engine { get; set; } = EngineMode.ScreenMatrix;
        public bool UseNvVibrance { get; set; } = true;
        public bool FiltersOn { get; set; } = true;
        /// <summary>Off: changes wait in the preview until you press Apply.</summary>
        public bool AutoApply { get; set; } = false;
        /// <summary>Download new versions from GitHub and swap them in automatically.</summary>
        public bool AutoUpdate { get; set; } = true;
        public string SelectedProfileId { get; set; } = "custom";
        public FilterValues Custom { get; set; } = new FilterValues();
        public List<Profile> UserProfiles { get; set; } = new List<Profile>();
        public List<ProfileKey> ProfileKeys { get; set; } = new List<ProfileKey>();

        public Hotkey ToggleFiltersKey { get; set; } = new Hotkey(Keys.F8);
        public Hotkey NextProfileKey { get; set; } = new Hotkey(Keys.F9);
        public Hotkey ShowWindowKey { get; set; } = new Hotkey();

        public bool StartWithWindows { get; set; } = false;
        public bool StartMinimized { get; set; } = false;
        public bool CloseToTray { get; set; } = true;
        public bool ShowOsd { get; set; } = true;
        public bool TrayHintShown { get; set; } = false;
        /// <summary>The setup popup was offered. Only a first start sets this to false.</summary>
        public bool Welcomed { get; set; } = true;

        // ---- Auto page
        /// <summary>Filters are only on screen while one of <see cref="Games"/> is the window in front.</summary>
        public bool OnlyInGame { get; set; } = false;
        /// <summary>Program names without ".exe".</summary>
        public List<string> Games { get; set; } = new List<string> { "RustClient" };
        /// <summary>A game you open for the first time joins the list by itself.</summary>
        public bool AddGames { get; set; } = true;
        /// <summary>Programs you took off the list. They don't come back by themselves.</summary>
        public List<string> NotGames { get; set; } = new List<string>();
        /// <summary>Switch to the night profile when the game gets dark, and back when it's light again.</summary>
        public bool AutoNight { get; set; } = false;
        public string NightProfileId { get; set; } = "builtin.night";
        /// <summary>0–100: higher switches earlier at dusk.</summary>
        public int NightSensitivity { get; set; } = 50;

        /// <summary>Fade between profiles instead of snapping.</summary>
        public bool SmoothChanges { get; set; } = true;
        public ColorVision ColorVision { get; set; } = ColorVision.Off;
        public int ColorVisionStrength { get; set; } = 100;

        // ---- Crosshair page
        public CrosshairSettings Crosshair { get; set; } = new CrosshairSettings();

        /// <summary>How the app looks.</summary>
        public LookSettings Look { get; set; } = new LookSettings();

        // ---- game setups, stats, sound
        public List<GameSetup> Setups { get; set; } = new List<GameSetup>();
        /// <summary>The monitor whose resolution is changed right now, so it's put back even after a crash.</summary>
        public string ScreenChanged { get; set; } = "";
        public ScreenSettings Screen { get; set; } = new ScreenSettings();
        /// <summary>Keys you set yourself on the Keybinds page.</summary>
        public List<KeyBind> Binds { get; set; } = new List<KeyBind>();
        public StatsSettings Stats { get; set; } = new StatsSettings();
        public QuickSettings Quick { get; set; } = new QuickSettings();
        public ClipSettings Clips { get; set; } = new ClipSettings();
        public ShelfSettings Shelf { get; set; } = new ShelfSettings();
        public SecondSettings Second { get; set; } = new SecondSettings();
        /// <summary>Where the window was: "x,y,width,height,maximized".</summary>
        public string Window { get; set; } = "";
        /// <summary>The version whose news you've read, "7.3". Empty after an update from before there was any.</summary>
        public string News { get; set; } = "";
        public TodoSettings Todo { get; set; } = new TodoSettings();
        public CrashSettings Crash { get; set; } = new CrashSettings();
        public ProveSettings Prove { get; set; } = new ProveSettings();
        public RoutineSettings Routines { get; set; } = new RoutineSettings();
        public DiscordSettings Discord { get; set; } = new DiscordSettings();
        public TranslateSettings Translate { get; set; } = new TranslateSettings();
        public ProgramSettings Programs { get; set; } = new ProgramSettings();
        public DriveSettings Drives { get; set; } = new DriveSettings();
        public DownloadSettings Downloads { get; set; } = new DownloadSettings();
        /// <summary>How the Patch notes page shows things.</summary>
        public NewsSettings Notes { get; set; } = new NewsSettings();
        public SafetySettings Safety { get; set; } = new SafetySettings();
        public GearSettings Gear { get; set; } = new GearSettings();
        public PinSettings Pins { get; set; } = new PinSettings();
        public StreamSettings Stream { get; set; } = new StreamSettings();
        public PadSettings Pad { get; set; } = new PadSettings();
        public AimSettings Aim { get; set; } = new AimSettings();
        /// <summary>Where you put the overlays, by name. Null: where their own pages say.</summary>
        public Dictionary<string, Spot> Layout { get; set; }
        /// <summary>Note how games ran, for the History page.</summary>
        public bool Record { get; set; } = true;
        public SoundSettings Sound { get; set; } = new SoundSettings();
        public BassSettings Bass { get; set; } = new BassSettings();

        // ---- Boost page
        /// <summary>High performance power plan while a game is in front.</summary>
        public bool BoostPower { get; set; } = false;
        /// <summary>The plan to go back to. Empty when the app hasn't changed it.</summary>
        public string PowerBefore { get; set; } = "";
        /// <summary>How each Windows setting was before the Boost page changed it.</summary>
        public Dictionary<string, string> BoostSaved { get; set; } = new Dictionary<string, string>();

        public FocusSettings Focus { get; set; } = new FocusSettings();
        public ExtraSettings Extras { get; set; } = new ExtraSettings();
        public CleanSettings Clean { get; set; } = new CleanSettings();

        public RecoveryState Recovery { get; set; } = new RecoveryState();

        /// <summary>Settings from before 4.0: anything never touched moves to the new look, everything chosen stays.</summary>
        public void Upgrade()
        {
            int was = Version; Version = 5; if (was < 5) AddGames = true; // 7.3: everything that works "while you play" works in every game, without adding each one first
            if (was >= 4) return;
            if (Look.Accent == "mint" && Look.Back == "navy") { Look.Accent = "white"; Look.Back = "black"; }
            if (Stats.Show.Count == 0) Stats.Show = new List<string>(StatsSettings.Usual);
            else if (Stats.Shows(StatKind.Fps) && !Stats.Shows(StatKind.Low)) Stats.Show.Insert(Stats.Show.IndexOf("Fps") + 1, "Low");
        }

        /// <summary>Something in the app already uses this key.</summary>
        public bool UsesKey(Hotkey k) => ToggleFiltersKey.SameAs(k) || NextProfileKey.SameAs(k) || ShowWindowKey.SameAs(k) || ProfileKeys.Any(p => p.Key.SameAs(k)) || Stats.ToggleKey.SameAs(k) || Sound.QuietKey.SameAs(k) || Quick.Key.SameAs(k) || (Clips.Used && Clips.Key.SameAs(k)) || Binds.Any(b => b.Key.SameAs(k));

        public void Sanitize()
        {
            if (Custom == null) Custom = new FilterValues();
            Custom.Sanitize();
            if (UserProfiles == null) UserProfiles = new List<Profile>();
            UserProfiles.RemoveAll(p => p == null);
            foreach (var p in UserProfiles)
            {
                if (string.IsNullOrEmpty(p.Id)) p.Id = Guid.NewGuid().ToString("N");
                if (string.IsNullOrWhiteSpace(p.Name)) p.Name = "Profile";
                if (p.Values == null) p.Values = new FilterValues();
                p.Values.Sanitize();
            }
            if (ProfileKeys == null) ProfileKeys = new List<ProfileKey>();
            ProfileKeys.RemoveAll(k => k == null || k.Key == null || k.Key.IsEmpty || string.IsNullOrEmpty(k.ProfileId));
            if (ToggleFiltersKey == null) ToggleFiltersKey = new Hotkey();
            if (NextProfileKey == null) NextProfileKey = new Hotkey();
            if (ShowWindowKey == null) ShowWindowKey = new Hotkey();
            if (Recovery == null) Recovery = new RecoveryState();
            if (Look == null) Look = new LookSettings();
            Look.Sanitize();
            if (Crosshair == null) Crosshair = new CrosshairSettings();
            Crosshair.Sanitize();
            if (BoostSaved == null) BoostSaved = new Dictionary<string, string>();
            Setups = (Setups ?? new List<GameSetup>()).Where(g => g != null).ToList();
            foreach (var g in Setups) g.Sanitize();
            Setups = Setups.Where(g => g.Program.Length > 0).GroupBy(g => g.Program, StringComparer.OrdinalIgnoreCase).Select(g => g.First()).ToList();
            ScreenChanged = ScreenChanged ?? "";
            Screen = Screen ?? new ScreenSettings(); Screen.Sanitize();
            Binds = (Binds ?? new List<KeyBind>()).Where(b => b != null && KeyActions.Find(b.Action) != null).Take(60).ToList();
            foreach (var b in Binds) b.Sanitize();
            Stats = Stats ?? new StatsSettings(); Stats.Sanitize();
            Sound = Sound ?? new SoundSettings(); Sound.Sanitize(); Bass = Bass ?? new BassSettings(); Bass.Sanitize();
            if (Quick == null) Quick = new QuickSettings();
            Quick.Sanitize();
            var qk = Quick.Key; Quick.Key = new Hotkey(); // new in 3.1: never takes over a key you already use
            if (!UsesKey(qk) && !new[] { Crosshair?.ToggleKey, Crosshair?.NextKey, Crosshair?.PrevKey }.Any(k => k != null && k.SameAs(qk))) Quick.Key = qk;
            Layout = Spot.Clean(Layout);
            Clips = Clips ?? new ClipSettings(); Clips.Sanitize();
            Crash = Crash ?? new CrashSettings(); Prove = Prove ?? new ProveSettings(); Prove.Sanitize(); Routines = Routines ?? new RoutineSettings(); Routines.Sanitize(); Discord = Discord ?? new DiscordSettings(); Discord.Sanitize(); Translate = Translate ?? new TranslateSettings(); Translate.Sanitize(); Programs = Programs ?? new ProgramSettings(); Programs.Sanitize(); Drives = Drives ?? new DriveSettings(); Drives.Sanitize(); Downloads = Downloads ?? new DownloadSettings(); Downloads.Sanitize(); Notes = Notes ?? new NewsSettings(); News = News ?? ""; Window = Window ?? ""; Todo = Todo ?? new TodoSettings(); Todo.Sanitize(); Shelf = Shelf ?? new ShelfSettings(); Shelf.Sanitize(); Second = Second ?? new SecondSettings(); Second.Sanitize(); Safety = Safety ?? new SafetySettings(); Pad = Pad ?? new PadSettings(); Pad.Sanitize(); Aim = Aim ?? new AimSettings(); Aim.Sanitize();
            Clean = Clean ?? new CleanSettings(); Clean.Sanitize(); Gear = Gear ?? new GearSettings(); Gear.Sanitize(); Pins = Pins ?? new PinSettings(); Pins.Sanitize(); Stream = Stream ?? new StreamSettings();
            Extras = Extras ?? new ExtraSettings(); Extras.Sanitize();
            Focus = Focus ?? new FocusSettings(); Focus.Sanitize();
            if (!Clips.Used && (UsesKey(Clips.Key) || new[] { Crosshair?.ToggleKey, Crosshair?.NextKey, Crosshair?.PrevKey }.Any(k => k != null && k.SameAs(Clips.Key)))) Clips.Key = new Hotkey(); // same for clips
            Games = (Games ?? new List<string>()).Select(GameWatch.CleanName).Where(g => g.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            NotGames = (NotGames ?? new List<string>()).Select(GameWatch.CleanName).Where(g => g.Length > 0 && !GameWatch.Matches(Games, g)).Distinct(StringComparer.OrdinalIgnoreCase).Take(300).ToList();
            NightSensitivity = Math.Max(0, Math.Min(100, NightSensitivity));
            ColorVisionStrength = Math.Max(0, Math.Min(100, ColorVisionStrength));
            if (!Enum.IsDefined(typeof(ColorVision), ColorVision)) ColorVision = ColorVision.Off;
            if (string.IsNullOrEmpty(NightProfileId) || !(Presets.All.Any(p => p.Id == NightProfileId) || UserProfiles.Any(p => p.Id == NightProfileId))) NightProfileId = "builtin.night";
            if (!Enum.IsDefined(typeof(EngineMode), Engine)) Engine = EngineMode.ScreenMatrix;
            if (string.IsNullOrEmpty(SelectedProfileId)) SelectedProfileId = "custom";
            // presets that were removed (e.g. Vibrant) fall back to Custom
            if (SelectedProfileId.StartsWith("builtin.", StringComparison.Ordinal) && !Presets.All.Any(p => p.Id == SelectedProfileId)) SelectedProfileId = "custom";
            ProfileKeys?.RemoveAll(k => k.ProfileId != null && k.ProfileId.StartsWith("builtin.", StringComparison.Ordinal) && !Presets.All.Any(p => p.Id == k.ProfileId));
            if (Version < 2) { AutoApply = false; Version = 2; } // v2: the editing stage is on by default
        }
    }

    /// <summary>Built-in presets. Values are tuned for outdoor survival-game lighting.</summary>
    public static class Presets
    {
        public const string CustomId = "custom";

        /// <summary>The ones made for Rust. The rest is for any game.</summary>
        public static bool ForRust(Profile p) => p.Id == "builtin.summer" || p.Id == "builtin.winter" || p.Id == "builtin.desert" || p.Id == "builtin.night";

        static FilterValues Tuned(double brightness, double contrast, double saturation, double night = 1, double shadows = 0, double highlights = 0, double temperature = 0) =>
            new FilterValues { Brightness = brightness, Contrast = contrast, Saturation = saturation, NightVision = night, Shadows = shadows, Highlights = highlights, Temperature = temperature };

        public static readonly List<Profile> All = new List<Profile>
        {
            new Profile { Id = "builtin.summer", Name = "Grass", BuiltIn = true, Art = "summer",
                Values = Tuned(0.03, 1.10, 1.35, shadows: 45, temperature: 6) },
            new Profile { Id = "builtin.winter", Name = "Winter", BuiltIn = true, Art = "winter",
                Values = Tuned(-0.12, 1.22, 1.15, shadows: 20, highlights: -45) },
            new Profile { Id = "builtin.desert", Name = "Desert", BuiltIn = true, Art = "desert",
                Values = Tuned(-0.07, 1.18, 1.18, shadows: 15, highlights: -35, temperature: -8) },
            new Profile { Id = "builtin.night", Name = "Night Vision", BuiltIn = true, Art = "night",
                Values = Tuned(0.02, 1.06, 1.00, night: 1.85, shadows: 20, temperature: 10) },
            // for every other game
            new Profile { Id = "builtin.shooter", Name = "Shooter", BuiltIn = true, Art = "shooter",
                Values = Tuned(0.06, 1.12, 1.32, shadows: 60, highlights: -45) },
            new Profile { Id = "builtin.dark", Name = "Dark places", BuiltIn = true, Art = "dark",
                Values = Tuned(0.01, 1.03, 1.10, night: 1.50, shadows: 40) },
            new Profile { Id = "builtin.racing", Name = "Racing", BuiltIn = true, Art = "racing",
                Values = Tuned(0.02, 1.13, 1.24, shadows: 45, highlights: -55, temperature: -10) },
            new Profile { Id = "builtin.fantasy", Name = "Fantasy", BuiltIn = true, Art = "fantasy",
                Values = Tuned(0.00, 1.16, 1.34, shadows: 35, highlights: -30, temperature: 5) },
            new Profile { Id = "builtin.neon", Name = "Neon city", BuiltIn = true, Art = "neon",
                Values = Tuned(0.03, 1.14, 1.38, shadows: 45, highlights: -20, temperature: -8) },
        };
    }
}
