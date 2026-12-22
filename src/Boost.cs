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
        void AppearanceChanged();
        /// <summary>Threshold 1, threshold 2 and acceleration. All zero is no acceleration.</summary>
        int[] Mouse { get; set; }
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
        /// <summary>Part of the one-click Boost. The others are a matter of taste.</summary>
        public bool Recommended;
        public Func<IBoostSystem, bool> Get;
        /// <summary>The setting as it is now, as text, so it can be put back exactly.</summary>
        public Func<IBoostSystem, string> Save;
        public Action<IBoostSystem, string> Restore;
        public Action<IBoostSystem> On;
        /// <summary>Used when it was already on before the app touched it: Windows' own default.</summary>
        public Action<IBoostSystem> Off;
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
        }

        // ---------------- settings that stay on ----------------

        struct Reg { public string Key, Name; public int On, Default; }

        static Tweak FromRegistry(string id, string title, string desc, bool recommended, Action<IBoostSystem> after, params Reg[] values) => new Tweak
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

        public static readonly Tweak[] Tweaks =
        {
            FromRegistry("gamemode", "Windows Game Mode", "Windows favors the game, and holds back driver updates and restart pop-ups while you play.", true, null,
                new Reg { Key = @"Software\Microsoft\GameBar", Name = "AutoGameModeEnabled", On = 1, Default = 1 }),
            FromRegistry("recording", "Stop Game Bar recording", "Xbox Game Bar can record in the background, which can cost FPS. Its clips stop working; OBS, Discord and NVIDIA clips don't change.", true, null,
                new Reg { Key = @"System\GameConfigStore", Name = "GameDVR_Enabled", On = 0, Default = 1 },
                new Reg { Key = @"Software\Microsoft\Windows\CurrentVersion\GameDVR", Name = "AppCaptureEnabled", On = 0, Default = 1 }),
            FromRegistry("transparency", "No see-through windows", "Turns off the blur behind the taskbar and Start menu, so the graphics card has a little less to draw.", true, sys => sys.AppearanceChanged(),
                new Reg { Key = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", Name = "EnableTransparency", On = 0, Default = 1 }),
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
            return IsOn(t) == on;
        }

        /// <summary>The one-click button: everything recommended, plus full power while you play.</summary>
        public bool BoostAll()
        {
            bool ok = true;
            foreach (var t in Tweaks) if (t.Recommended) ok &= Set(t, true);
            if (PowerBlocked == null) settings.BoostPower = true;
            saveNow();
            return ok;
        }

        public int Total => Tweaks.Count(t => t.Recommended) + (PowerBlocked == null ? 1 : 0);
        public int Done => Tweaks.Count(t => t.Recommended && IsOn(t)) + (PowerBlocked == null && settings.BoostPower ? 1 : 0);

        public bool CanUndo => settings.BoostSaved.Count > 0 || settings.BoostPower;

        /// <summary>Puts back everything the app changed, and only that.</summary>
        public bool UndoAll()
        {
            settings.BoostPower = false;
            RestorePower();
            foreach (var kv in settings.BoostSaved.ToList())
            {
                try
                {
                    if (kv.Key.StartsWith("hz|", StringComparison.Ordinal))
                    {
                        // a monitor that isn't plugged in right now keeps its entry
                        if (int.TryParse(kv.Value, out int hz) && !Sys.SetHz(kv.Key.Substring(3), hz, true)) continue;
                    }
                    else Tweaks.FirstOrDefault(t => t.Id == kv.Key)?.Restore(Sys, kv.Value);
                    settings.BoostSaved.Remove(kv.Key);
                }
                catch (Exception ex) { Program.Log(ex, quiet: true); }
            }
            saveNow();
            return settings.BoostSaved.Count == 0;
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
        public static long Run(string folder, bool delete, DateTime nowUtc)
        {
            if (folder == null) return 0;
            long bytes = 0;
            var limit = nowUtc.AddDays(-Days);
            void Visit(string dir, bool top)
            {
                string[] files, dirs;
                try { files = Directory.GetFiles(dir); dirs = Directory.GetDirectories(dir); } catch { return; }
                foreach (var f in files)
                    try
                    {
                        var fi = new FileInfo(f);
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
        public void AppearanceChanged() { }
        public int[] Mouse { get; set; } = { 6, 10, 1 };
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
