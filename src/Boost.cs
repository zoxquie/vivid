using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Vivid
{
    /// <summary>A monitor, how fast it runs and how fast it could run at the same resolution.</summary>
    public sealed class DisplayRate
    {
        public string Device;
        public bool Primary;
        public int Width, Height, Hz, MaxHz;
        /// <summary>59 and 60 (or 143 and 144) are the same mode with different rounding.</summary>
        public bool CanGoFaster => MaxHz - Hz >= 2;
    }

    /// <summary>A program with a window open, with every process of that name added up.</summary>
    public sealed class OpenApp
    {
        public string Name, Title;
        public long Bytes;
        public List<IntPtr> Windows = new List<IntPtr>();
    }

    /// <summary>What the Boost page needs from Windows. The tests and the preview renders use a stand-in.</summary>
    public interface IBoostSystem
    {
        /// <summary>A number under HKEY_CURRENT_USER, or null when it isn't there.</summary>
        int? Read(string key, string name);
        /// <summary>Writes the number; null removes it.</summary>
        void Write(string key, string name, int? value);
        /// <summary>The same for a text.</summary>
        string ReadText(string key, string name);
        void WriteText(string key, string name, string value);
        void AppearanceChanged();
        /// <summary>Windows' own sliding and fading.</summary>
        bool Animations { get; set; }
        /// <summary>Windows' build number, 22000 and up for Windows 11.</summary>
        int Build { get; }
        /// <summary>Threshold 1, threshold 2 and acceleration. All zero is no acceleration.</summary>
        int[] Mouse { get; set; }
        /// <summary>1 to 20. 10 is the middle, where one step of the mouse is one dot.</summary>
        int PointerSpeed { get; set; }
        /// <summary>How long until a held key repeats (0–3) and how fast it does (0–31).</summary>
        int[] KeyRepeat { get; set; }
        /// <summary>The Shift, Num Lock and right Shift shortcuts that ask about accessibility: 1 for each that's on.</summary>
        int[] AskKeys { get; set; }
        /// <summary>1 when Windows may put USB devices to sleep on this power plan, 0 when not, -1 when it doesn't say.</summary>
        int UsbSleep { get; set; }
        Guid PowerPlan { get; set; }
        bool HasPlan(Guid plan);
        bool OnBattery { get; }
        string Processor { get; }
        List<DisplayRate> Displays();
        /// <summary>Switches the rate. Unless keep is set it only lasts until <see cref="ForgetHz"/> or a restart.</summary>
        bool SetHz(string device, int hz, bool keep);
        /// <summary>Back to the saved mode.</summary>
        void ForgetHz(string device);
        List<OpenApp> OpenApps();
        void AskToClose(OpenApp app);
        bool IsRunning(string name);
    }

    /// <summary>One Windows setting: on means set the way games like it.</summary>
    public sealed class Tweak
    {
        public string Id, Title, Desc;
        /// <summary>0 for games, 1 for what runs in the background, 2 for how Windows looks and feels.</summary>
        public int Group;
        /// <summary>The first Windows build that knows this setting.</summary>
        public int From;
        /// <summary>Part of the one-click Boost. The others are a matter of taste.</summary>
        public bool Recommended;
        public Func<IBoostSystem, bool> Get;
        /// <summary>The setting as it is now, as text, so it can be put back exactly.</summary>
        public Func<IBoostSystem, string> Save;
        public Action<IBoostSystem, string> Restore;
        public Action<IBoostSystem> On;
        /// <summary>Used when it was already on before the app touched it: Windows' own default.</summary>
        public Action<IBoostSystem> Off;
        /// <summary>Null: it's there on every PC.</summary>
        public Func<IBoostSystem, bool> There;
    }

    /// <summary>
    /// The Boost page's settings. Every change is a normal Windows setting for this user, no admin needed, and the old
    /// value is written to the settings file first, so it can always be put back. Nothing here touches a game.
    /// </summary>
    public sealed class Booster
    {
        public static readonly Guid Balanced = new Guid("381b4222-f694-41f0-9685-ff5bb260df2e"),
            PowerSaver = new Guid("a1841308-3541-4fab-bc81-f71556f20b4a"),
            HighPerformance = new Guid("8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c");

        readonly AppSettings settings;
        readonly Action saveNow;
        public IBoostSystem Sys { get; }

        public Booster(AppSettings s, IBoostSystem sys, Action saveNow)
        {
            settings = s; Sys = sys; this.saveNow = saveNow ?? (() => { });
            try { build = sys.Build; } catch { }
        }

        // ---------------- settings that stay on ----------------

        internal struct Reg { public string Key, Name; public int On, Default; }

        internal static Tweak FromRegistry(string id, string title, string desc, bool recommended, Action<IBoostSystem> after, params Reg[] values) => new Tweak
        {
            Id = id, Title = title, Desc = desc, Recommended = recommended,
            Get = sys => values.All(v => (sys.Read(v.Key, v.Name) ?? v.Default) == v.On),
            Save = sys => string.Join(",", values.Select(v => sys.Read(v.Key, v.Name)?.ToString() ?? "-")),
            Restore = (sys, text) =>
            {
                var old = text.Split(',');
                for (int i = 0; i < values.Length && i < old.Length; i++)
                    sys.Write(values[i].Key, values[i].Name, int.TryParse(old[i], out int n) ? n : (int?)null);
                after?.Invoke(sys);
            },
            On = sys => { foreach (var v in values) sys.Write(v.Key, v.Name, v.On); after?.Invoke(sys); },
            Off = sys => { foreach (var v in values) sys.Write(v.Key, v.Name, v.Default == v.On ? 1 - v.On : v.Default); after?.Invoke(sys); },
        };

        internal static Tweak Grouped(int group, Tweak t) { t.Group = group; return t; }
        /// <summary>The ones this Windows knows.</summary>
        public IEnumerable<Tweak> Usable => Tweaks.Where(t => t.From <= build);
        readonly int build;

        internal const string Offers = @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", Cards = @"Software\Microsoft\DirectX\UserGpuPreferences", AllGames = "DirectXUserGlobalSettings";
        static Reg Offer(string name) => new Reg { Key = Offers, Name = name, On = 0, Default = 1 };

        /// <summary>"A=1;B=0;" with one of them set; the others stay as they are.</summary>
        public static string WithOption(string list, string name, string value)
        {
            var l = (list ?? "").Split(';').Where(x => x.Trim().Length > 0 && !x.TrimStart().StartsWith(name + "=", StringComparison.OrdinalIgnoreCase)).ToList();
            if (value != null) l.Add(name + "=" + value); return l.Count == 0 ? "" : string.Join(";", l) + ";";
        }
        public static string Option(string list, string name) => (list ?? "").Split(';').Select(x => x.Trim()).Where(x => x.StartsWith(name + "=", StringComparison.OrdinalIgnoreCase)).Select(x => x.Substring(name.Length + 1)).FirstOrDefault();

        /// <summary>Everything in the order it's shown.</summary>
        public static readonly Tweak[] Tweaks =
        {
            FromRegistry("gamemode", "Windows Game Mode", "Windows favors the game, and holds back driver updates and restart pop-ups while you play.", true, null,
                new Reg { Key = @"Software\Microsoft\GameBar", Name = "AutoGameModeEnabled", On = 1, Default = 1 }),
            FromRegistry("recording", "Stop Game Bar recording", "Xbox Game Bar can record in the background, which can cost FPS. Its clips stop working; OBS, Discord and NVIDIA clips don't change.", true, null,
                new Reg { Key = @"System\GameConfigStore", Name = "GameDVR_Enabled", On = 0, Default = 1 },
                new Reg { Key = @"Software\Microsoft\Windows\CurrentVersion\GameDVR", Name = "AppCaptureEnabled", On = 0, Default = 1 }),
            Grouped(2, FromRegistry("transparency", "No see-through windows", "Turns off the blur behind the taskbar and Start menu, so the graphics card has a little less to draw.", true, sys => sys.AppearanceChanged(),
                new Reg { Key = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", Name = "EnableTransparency", On = 0, Default = 1 })),
            new Tweak
            {
                Id = "windowed", Title = "Faster borderless games", Recommended = true, From = 22000,
                Desc = "Games in a window or borderless get the short way to the screen that fullscreen has: less delay, and G-Sync or FreeSync works. Windows 11 only.",
                Get = sys => Option(sys.ReadText(Cards, AllGames), "SwapEffectUpgradeEnable") == "1",
                Save = sys => Option(sys.ReadText(Cards, AllGames), "SwapEffectUpgradeEnable") ?? "-",
                Restore = (sys, text) => sys.WriteText(Cards, AllGames, WithOption(sys.ReadText(Cards, AllGames), "SwapEffectUpgradeEnable", text == "-" ? null : text)),
                On = sys => sys.WriteText(Cards, AllGames, WithOption(sys.ReadText(Cards, AllGames), "SwapEffectUpgradeEnable", "1")),
                Off = sys => sys.WriteText(Cards, AllGames, WithOption(sys.ReadText(Cards, AllGames), "SwapEffectUpgradeEnable", "0")),
            },
            FromRegistry("gamebar", "No Game Bar pop-ups", "The controller's middle button stops opening Game Bar over your game, and its tips stay away.", true, null,
                new Reg { Key = @"Software\Microsoft\GameBar", Name = "UseNexusForGameBarEnabled", On = 0, Default = 1 },
                new Reg { Key = @"Software\Microsoft\GameBar", Name = "ShowStartupPanel", On = 0, Default = 1 }),
            Grouped(1, FromRegistry("offers", "No suggested apps and ads", "Windows stops installing apps it thinks you'd like, and stops showing offers in Start, Settings and on the lock screen.", true, null,
                Offer("SilentInstalledAppsEnabled"), Offer("PreInstalledAppsEnabled"), Offer("OemPreInstalledAppsEnabled"), Offer("SystemPaneSuggestionsEnabled"), Offer("SoftLandingEnabled"),
                Offer("SubscribedContent-310093Enabled"), Offer("SubscribedContent-338388Enabled"), Offer("SubscribedContent-338389Enabled"), Offer("SubscribedContent-338393Enabled"), Offer("SubscribedContent-353694Enabled"), Offer("SubscribedContent-353696Enabled"))),
            Grouped(1, FromRegistry("adid", "No advertising ID", "Apps can't use one number to follow you around for ads.", true, null,
                new Reg { Key = @"Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo", Name = "Enabled", On = 0, Default = 1 })),
            Grouped(1, FromRegistry("websearch", "No web results in Start", "Typing in Start only looks on your PC, so it answers faster and does less. Newer Windows 11 versions may ignore this one.", false, null,
                new Reg { Key = @"Software\Microsoft\Windows\CurrentVersion\Search", Name = "BingSearchEnabled", On = 0, Default = 1 })),
            Grouped(1, FromRegistry("background", "Store apps sleep when closed", "Mail, Weather and other Store apps stop updating while they're closed. Their notifications stop too, so Boost leaves this one to you.", false, null,
                new Reg { Key = @"Software\Microsoft\Windows\CurrentVersion\BackgroundAccessApplications", Name = "GlobalUserDisabled", On = 1, Default = 0 },
                new Reg { Key = @"Software\Microsoft\Windows\CurrentVersion\Search", Name = "BackgroundAppGlobalToggle", On = 0, Default = 1 })),
            new Tweak
            {
                Id = "animations", Title = "No window animations", Group = 2,
                Desc = "Windows and menus snap open instead of sliding and fading. Feels quicker, looks plainer.",
                Get = sys => !sys.Animations, Save = sys => sys.Animations ? "1" : "0", Restore = (sys, text) => sys.Animations = text != "0", On = sys => sys.Animations = false, Off = sys => sys.Animations = true,
            },
            new Tweak
            {
                Id = "mouse", Title = "No mouse acceleration",
                Desc = "The same hand movement always turns you the same amount. Your aim will feel different at first, so Boost leaves this one to you.",
                Get = sys => sys.Mouse[2] == 0,
                Save = sys => string.Join(",", sys.Mouse),
                Restore = (sys, text) =>
                {
                    var p = text.Split(',').Select(x => int.TryParse(x, out int n) ? n : 0).ToArray();
                    sys.Mouse = p.Length == 3 ? p : new[] { 6, 10, 1 };
                },
                On = sys => sys.Mouse = new[] { 0, 0, 0 },
                Off = sys => sys.Mouse = new[] { 6, 10, 1 },
            },
        };

        public bool IsOn(Tweak t) { try { return t.Get(Sys); } catch { return false; } }

        /// <summary>False when Windows didn't take the change (a work PC's rules, for example).</summary>
        /// <summary>A switch was really flipped.</summary>
        public Action<Tweak, bool> Turned;
        public bool Set(Tweak t, bool on)
        {
            try
            {
                if (IsOn(t) == on) return true;
                if (on)
                {
                    // remember how it was before changing anything
                    settings.BoostSaved[t.Id] = t.Save(Sys);
                    saveNow();
                    t.On(Sys);
                }
                else
                {
                    if (settings.BoostSaved.TryGetValue(t.Id, out var old)) t.Restore(Sys, old); else t.Off(Sys);
                    settings.BoostSaved.Remove(t.Id);
                    saveNow();
                }
            }
            catch (Exception ex) { Program.Log(ex, quiet: true); }
            bool ok = IsOn(t) == on; if (ok) Turned?.Invoke(t, on); return ok;
        }

        /// <summary>The one-click button: everything recommended, plus full power while you play.</summary>
        public bool BoostAll()
        {
            bool ok = true;
            foreach (var t in Usable) if (t.Recommended) ok &= Set(t, true);
            if (PowerBlocked == null) settings.BoostPower = true;
            saveNow();
            return ok;
        }

        /// <summary>The settings for mouse, keyboard, headset and screen. They have their own page and their own undo.</summary>
        public IEnumerable<Tweak> UsableGear => GearTweaks.All.Where(t => { try { return t.From <= build && (t.There == null || t.There(Sys)); } catch { return false; } });
        public bool GearAll() { bool ok = true; foreach (var t in UsableGear.ToList()) if (t.Recommended) ok &= Set(t, true); saveNow(); return ok; }
        static bool IsGear(string id) => GearTweaks.All.Any(t => t.Id == id);
        public bool CanUndoGear => settings.BoostSaved.Keys.Any(IsGear);
        public bool UndoGear() => PutBack(IsGear);

        public int Total => Usable.Count(t => t.Recommended) + (PowerBlocked == null ? 1 : 0);
        public int Done => Usable.Count(t => t.Recommended && IsOn(t)) + (PowerBlocked == null && settings.BoostPower ? 1 : 0);

        public bool CanUndo => settings.BoostSaved.Keys.Any(k => !IsGear(k)) || settings.BoostPower;

        /// <summary>Puts back everything the app changed, and only that.</summary>
        public bool UndoAll()
        {
            settings.BoostPower = false;
            RestorePower();
            return PutBack(k => !IsGear(k));
        }

        bool PutBack(Func<string, bool> which)
        {
            foreach (var kv in settings.BoostSaved.Where(x => which(x.Key)).ToList())
            {
                try
                {
                    if (kv.Key.StartsWith("hz|", StringComparison.Ordinal))
                    {
                        // a monitor that isn't plugged in right now keeps its entry
                        if (int.TryParse(kv.Value, out int hz) && !Sys.SetHz(kv.Key.Substring(3), hz, true)) continue;
                    }
                    else { var t = Tweaks.Concat(GearTweaks.All).FirstOrDefault(x => x.Id == kv.Key); if (t != null) { bool on = IsOn(t); t.Restore(Sys, kv.Value); if (on) Turned?.Invoke(t, false); } }
                    settings.BoostSaved.Remove(kv.Key);
                }
                catch (Exception ex) { Program.Log(ex, quiet: true); }
            }
            saveNow();
            return !settings.BoostSaved.Keys.Any(which);
        }

        // ---------------- full power while a game is in front ----------------

        /// <summary>Why full power isn't offered on this PC, or null when it is.</summary>
        public string PowerBlocked
        {
            get
            {
                if (powerChecked) return powerBlocked;
                powerChecked = true;
                try
                {
                    if (TwoSpeedX3D(Sys.Processor)) powerBlocked = "Not for your processor: AMD's 12 and 16-core X3D chips need the Balanced plan to put games on the right cores.";
                    else if (!Sys.HasPlan(HighPerformance)) powerBlocked = "Your PC doesn't have the High performance plan, so there's nothing to switch to.";
                }
                catch { powerBlocked = "Windows didn't answer about power plans."; }
                return powerBlocked;
            }
        }
        bool powerChecked; string powerBlocked;

        /// <summary>Ryzen 9 X3D chips have big-cache cores on one half only and rely on the other half being parked.</summary>
        public static bool TwoSpeedX3D(string cpu) =>
            !string.IsNullOrEmpty(cpu) && System.Text.RegularExpressions.Regex.IsMatch(cpu, @"\b\d9[05]0X3D", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        public bool PowerIsUp => !string.IsNullOrEmpty(settings.PowerBefore);

        /// <summary>Goes to the High performance plan. Leaves a plan you picked yourself alone.</summary>
        public void RaisePower(bool anyway = false)
        {
            if ((!settings.BoostPower && !anyway) || PowerIsUp || PowerBlocked != null) return;
            try
            {
                if (Sys.OnBattery) return;
                var now = Sys.PowerPlan;
                if (now != Balanced && now != PowerSaver) return;
                settings.PowerBefore = now.ToString();
                saveNow(); // so a crash can't leave the PC on the wrong plan
                Sys.PowerPlan = HighPerformance;
            }
            catch (Exception ex) { Program.Log(ex, quiet: true); }
        }

        public void RestorePower()
        {
            if (!PowerIsUp) return;
            try
            {
                // if you changed the plan yourself in the meantime, yours stays
                if (Guid.TryParse(settings.PowerBefore, out var before) && Sys.PowerPlan == HighPerformance) Sys.PowerPlan = before;
            }
            catch (Exception ex) { Program.Log(ex, quiet: true); }
            settings.PowerBefore = "";
            saveNow();
        }

        // ---------------- refresh rate ----------------

        DisplayRate trying;

        /// <summary>Switches to the fastest rate for now. Follow with KeepHz or RevertHz.</summary>
        public bool TryFastest(DisplayRate d)
        {
            RevertHz();
            if (!Sys.SetHz(d.Device, d.MaxHz, false)) return false;
            trying = d;
            return true;
        }

        public bool KeepHz()
        {
            var d = trying;
            trying = null;
            if (d == null) return false;
            string id = "hz|" + d.Device;
            if (!settings.BoostSaved.ContainsKey(id)) settings.BoostSaved[id] = d.Hz.ToString();
            saveNow();
            if (Sys.SetHz(d.Device, d.MaxHz, true)) return true;
            Sys.ForgetHz(d.Device);
            settings.BoostSaved.Remove(id);
            saveNow();
            return false;
        }

        public void RevertHz()
        {
            var d = trying;
            trying = null;
            if (d != null) try { Sys.ForgetHz(d.Device); } catch (Exception ex) { Program.Log(ex, quiet: true); }
        }
    }

    /// <summary>
    /// Old temporary files. Same rule as Windows' own Disk Cleanup: only files nobody has touched for a week, in this
    /// user's temp folder. Files in use are skipped, and links to other folders are never followed.
    /// </summary>
    public static class TempFiles
    {
        public const int Days = 7;

        /// <summary>The temp folder, or null when it's somewhere unexpected and shouldn't be touched.</summary>
        public static string Folder
        {
            get
            {
                try
                {
                    string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                    if (string.IsNullOrEmpty(local)) return null;
                    string t = Path.Combine(local, "Temp");
                    return Directory.Exists(t) && !IsLink(t) ? t : null;
                }
                catch { return null; }
            }
        }

        static bool IsLink(string path) => (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;

        /// <summary>Adds up the old files, or deletes them. Returns the bytes found or freed.</summary>
        public static long Run(string folder, bool delete, DateTime nowUtc, int days = Days)
        {
            if (folder == null) return 0;
            long bytes = 0;
            var limit = nowUtc.AddDays(-days);
            void Visit(string dir, bool top)
            {
                string[] files, dirs;
                try { files = Directory.GetFiles(dir); dirs = Directory.GetDirectories(dir); } catch { return; }
                foreach (var f in files)
                    try
                    {
                        var fi = new FileInfo(f);
                        if ((fi.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                        // an unzipped file keeps an old "written" date, so when it was put here counts too
                        if (fi.LastWriteTimeUtc > limit || fi.CreationTimeUtc > limit) continue;
                        long n = fi.Length;
                        if (delete) { if (fi.IsReadOnly) continue; fi.Delete(); }
                        bytes += n;
                    }
                    catch { /* in use: leave it */ }
                foreach (var d in dirs)
                    try { if (!IsLink(d)) Visit(d, false); } catch { }
                // empty folders go too, once they're old
                if (delete && !top)
                    try { if (Directory.GetCreationTimeUtc(dir) <= limit && !Directory.EnumerateFileSystemEntries(dir).Any()) Directory.Delete(dir, false); } catch { }
            }
            Visit(folder, true);
            return bytes;
        }

        public static string Size(long bytes)
        {
            var c = System.Globalization.CultureInfo.InvariantCulture;
            if (bytes >= 1L << 30) return (bytes / (double)(1L << 30)).ToString("0.0", c) + " GB";
            if (bytes >= 1L << 20) return (bytes / (double)(1L << 20)).ToString("0", c) + " MB";
            return Math.Max(0, (bytes + 1023) / 1024) + " KB";
        }
    }

    /// <summary>Stand-in used by the tests and the preview renders. Changes nothing.</summary>
    public sealed class PretendSystem : IBoostSystem
    {
        public readonly Dictionary<string, int> Values = new Dictionary<string, int>();
        public readonly List<Guid> Plans = new List<Guid> { Booster.Balanced, Booster.HighPerformance };
        public List<DisplayRate> Screens = new List<DisplayRate>();
        public Dictionary<string, int> SavedHz = new Dictionary<string, int>();
        public List<OpenApp> Apps = new List<OpenApp>();
        public bool ReadOnly;

        public int? Read(string key, string name) => Values.TryGetValue(key + "\\" + name, out int v) ? v : (int?)null;
        public void Write(string key, string name, int? value)
        {
            if (ReadOnly) throw new UnauthorizedAccessException();
            if (value.HasValue) Values[key + "\\" + name] = value.Value; else Values.Remove(key + "\\" + name);
        }
        public readonly Dictionary<string, string> Texts = new Dictionary<string, string>();
        public string ReadText(string key, string name) => Texts.TryGetValue(key + "\\" + name, out var v) ? v : null;
        public void WriteText(string key, string name, string value) { if (ReadOnly) throw new UnauthorizedAccessException(); if (string.IsNullOrEmpty(value)) Texts.Remove(key + "\\" + name); else Texts[key + "\\" + name] = value; }
        public bool Animations { get; set; } = true;
        public int Build { get; set; } = 22631;
        public void AppearanceChanged() { }
        public int[] Mouse { get; set; } = { 6, 10, 1 };
        public int PointerSpeed { get; set; } = 10; public int[] KeyRepeat { get; set; } = { 1, 31 }; public int[] AskKeys { get; set; } = { 1, 1, 1 }; public int UsbSleep { get; set; } = 1;
        public Guid PowerPlan { get; set; } = Booster.Balanced;
        public bool HasPlan(Guid plan) => Plans.Contains(plan);
        public bool OnBattery { get; set; }
        public string Processor { get; set; } = "";
        public List<DisplayRate> Displays() => Screens.Select(d => new DisplayRate { Device = d.Device, Primary = d.Primary, Width = d.Width, Height = d.Height, Hz = d.Hz, MaxHz = d.MaxHz }).ToList();
        public bool SetHz(string device, int hz, bool keep)
        {
            var d = Screens.FirstOrDefault(x => x.Device == device);
            if (d == null || hz > d.MaxHz) return false;
            if (!SavedHz.ContainsKey(device)) SavedHz[device] = d.Hz;
            d.Hz = hz;
            if (keep) SavedHz[device] = hz;
            return true;
        }
        public void ForgetHz(string device) { var d = Screens.FirstOrDefault(x => x.Device == device); if (d != null && SavedHz.TryGetValue(device, out int hz)) d.Hz = hz; }
        public List<OpenApp> OpenApps() => Apps;
        public void AskToClose(OpenApp app) => Apps.Remove(app);
        public bool IsRunning(string name) => Apps.Any(a => a.Name == name);
    }
}
