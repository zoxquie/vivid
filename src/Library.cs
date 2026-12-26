using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace Vivid
{
    /// <summary>A game that's installed on this PC.</summary>
    public sealed class FoundGame
    {
        /// <summary>"Counter-Strike 2", "cs2", where the program is, and how its store starts it (may be empty). Program and Path are empty when none of its programs looks like the game itself.</summary>
        public string Name = "", Program = "", Path = "", Launch = "", Store = "", Folder = "";
    }

    /// <summary>
    /// Finds your games from the notes that Steam, Epic, GOG, Ubisoft and Riot keep about what they installed, and from
    /// folder and program names. The games' own files aren't opened.
    /// </summary>
    public sealed class Library
    {
        // names that are certain; everything else is worked out from the folder
        static readonly Dictionary<string, string> SteamPrograms = new Dictionary<string, string>
        {
            { "730", "cs2" }, { "252490", "RustClient" }, { "578080", "TslGame" }, { "1172470", "r5apex_dx12" }, { "570", "dota2" }, { "440", "tf_win64" }, { "4000", "gmod" }, { "221100", "DayZ_x64" }, { "1245620", "eldenring" }, { "359550", "RainbowSix" },
            { "271590", "GTA5" }, { "230410", "Warframe.x64" }, { "105600", "Terraria" }, { "892970", "valheim" }, { "550", "left4dead2" }, { "1085660", "destiny2" },
        };
        static readonly Dictionary<string, string> Known = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "RustClient", "Rust" }, { "cs2", "Counter-Strike 2" }, { "TslGame", "PUBG" }, { "r5apex", "Apex Legends" }, { "r5apex_dx12", "Apex Legends" }, { "dota2", "Dota 2" }, { "tf_win64", "Team Fortress 2" }, { "gmod", "Garry's Mod" }, { "DayZ_x64", "DayZ" }, { "eldenring", "Elden Ring" },
            { "RainbowSix", "Rainbow Six Siege" }, { "GTA5", "GTA V" }, { "GTA5_Enhanced", "GTA V" }, { "Warframe.x64", "Warframe" }, { "valheim", "Valheim" }, { "left4dead2", "Left 4 Dead 2" }, { "destiny2", "Destiny 2" }, { "VALORANT-Win64-Shipping", "VALORANT" }, { "League of Legends", "League of Legends" },
            { "FortniteClient-Win64-Shipping", "Fortnite" }, { "RocketLeague", "Rocket League" }, { "RobloxPlayerBeta", "Roblox" }, { "Minecraft.Windows", "Minecraft" }, { "Overwatch", "Overwatch" }, { "EscapeFromTarkov", "Escape from Tarkov" }, { "bf6", "Battlefield 6" }, { "Marvel-Win64-Shipping", "Marvel Rivals" }, { "helldivers2", "Helldivers 2" },
        };
        /// <summary>The names stores gave us, by program.</summary>
        static volatile Dictionary<string, string> given = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public static void Name(IEnumerable<GameSetup> setups) { var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); foreach (var s in setups) if (s.Name.Length > 0) d[s.Program] = s.Name; given = d; }
        /// <summary>What to call a program: the store's name, a well-known one, or the program's own without the endings nobody says.</summary>
        public static string NameOf(string program)
        {
            if (string.IsNullOrEmpty(program)) return program; if (Known.TryGetValue(program, out var n) || given.TryGetValue(program, out n)) return n; if (IsJava(program)) return "Minecraft";
            string s = Regex.Replace(program, @"-?(Win64|WinGDK|Win32)-Shipping$", "", RegexOptions.IgnoreCase); return s.Length == 0 ? program : s;
        }

        /// <summary>Minecraft's Java edition has no program of its own, it runs as plain Java. Where that lies says whose it is.</summary>
        public static bool IsJava(string program) => Regex.IsMatch(GameWatch.CleanName(program), "^javaw?$", RegexOptions.IgnoreCase);
        static readonly Regex Craft = new Regex(@"minecraft|lunarclient|badlion|feather|modrinth|prismlauncher|multimc|curseforge|labymod|(t|sk|at|gd)launcher|\\java-runtime-|\\jre-legacy\\", RegexOptions.IgnoreCase);
        public static bool IsCraft(string path) => IsJava(path) && Craft.IsMatch(path);

        // ---------------- which program is the game ----------------

        static readonly Regex Not = new Regex(@"crash|unins|setup|redist|dxweb|launcher|helper|report|anti.?cheat|\beac|battleye|^be_?service|_be$|start_protected|dotnet|prereq|cef|subprocess|server|editor|benchmark|touchup|cleanup|^7z|ffmpeg|python|webview|overlay|bootstrap|install|update|patch|activation|dumper|handler", RegexOptions.IgnoreCase);
        static string Plain(string s) => Regex.Replace(s ?? "", @"[^\p{L}\p{N}]", "").ToLowerInvariant();

        /// <summary>The most likely game among the programs in a folder ("" when none looks like one).</summary>
        public static string Pick(string folder, string name, IEnumerable<(string path, long size)> programs, Func<string, bool> folderThere)
        {
            string want = Plain(name), first = string.Concat(Regex.Matches(name ?? "", @"[\p{L}\p{N}]+").Cast<Match>().Select(m => m.Value.Substring(0, 1))).ToLowerInvariant(), best = ""; double top = double.MinValue;
            foreach (var (path, size) in programs)
            {
                string file = path.Replace('\\', '/'); file = file.Substring(file.LastIndexOf('/') + 1); if (!file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) continue; string n = file.Substring(0, file.Length - 4), p = Plain(n); if (Not.IsMatch(n)) continue;
                int depth = path.Substring(Math.Min(path.Length, folder.Length)).Count(c => c == '\\' || c == '/'); double v = -4 * depth + Math.Min(30, size / 1048576.0 / 4);
                if (n.EndsWith("-Shipping", StringComparison.OrdinalIgnoreCase)) v += 100; if (folderThere(path.Substring(0, path.Length - 4) + "_Data")) v += 90; // Unreal and Unity games look like this
                if (p == want) v += 60; else if (p.Length > 2 && (want.StartsWith(p, StringComparison.Ordinal) || p.StartsWith(want, StringComparison.Ordinal) && want.Length > 2)) v += 35; else if (p == first && p.Length > 1) v += 30;
                if (v > top) { top = v; best = path; }
            }
            return best;
        }

        /// <summary>Looks through a game's folder, not deeper than Unreal games need and never for long.</summary>
        static string ProgramIn(string folder, string name, string known)
        {
            var found = new List<(string, long)>(); var line = new Queue<(string dir, int depth)>(); line.Enqueue((folder, 0)); int looked = 0;
            while (line.Count > 0 && looked < 900)
            {
                var (dir, depth) = line.Dequeue(); looked++;
                try
                {
                    foreach (var f in new DirectoryInfo(dir).GetFiles("*.exe")) { if (known != null && string.Equals(System.IO.Path.GetFileNameWithoutExtension(f.Name), known, StringComparison.OrdinalIgnoreCase)) return f.FullName; found.Add((f.FullName, f.Length)); }
                    if (depth < 4) foreach (var d in Directory.GetDirectories(dir)) if (!Regex.IsMatch(System.IO.Path.GetFileName(d), @"^(_?CommonRedist|Redist|Content|Paks|.*_Data|EasyAntiCheat|BattlEye|Engine|Saved|Mono.*)$", RegexOptions.IgnoreCase)) line.Enqueue((d, depth + 1));
                }
                catch { }
            }
            return known != null && found.Count == 0 ? "" : Pick(folder, name, found, Directory.Exists);
        }

        // ---------------- the stores ----------------

        static readonly Regex NotGames = new Regex(@"steamworks|^proton|steam linux|soundtrack|dedicated server|\bsdk\b|wallpaper engine|redistributable|steamvr|\bobs\b|blender|benchmark|3dmark|modding tools", RegexOptions.IgnoreCase);
        static string Val(string text, string key) { var m = Regex.Match(text, "\"" + key + "\"\\s*\"([^\"]*)\"", RegexOptions.IgnoreCase); return m.Success ? m.Groups[1].Value.Replace("\\\\", "\\") : ""; }
        static FoundGame Make(string store, string name, string folder, string launch, string known = null)
        {
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return null; string exe = ProgramIn(folder, name, known); if (exe.Length == 0 && !GameLauncher.SafeLaunch(launch)) return null;
            return new FoundGame { Store = store, Name = Clean(name), Path = exe, Folder = folder, Program = exe.Length == 0 ? "" : GameWatch.CleanName(exe), Launch = GameLauncher.SafeLaunch(launch) ? launch : "" };
        }
        public static string Clean(string name) { string s = Regex.Replace(name ?? "", @"[™®©\p{C}]", "").Trim(); return s.Length > 48 ? s.Substring(0, 48).Trim() : s; }

        public static IEnumerable<FoundGame> Steam(string steam)
        {
            if (string.IsNullOrEmpty(steam)) yield break; var libs = new List<string> { steam }; string text = ""; try { string list = System.IO.Path.Combine(steam, "steamapps", "libraryfolders.vdf"); if (File.Exists(list)) text = File.ReadAllText(list); } catch { }
            foreach (Match m in Regex.Matches(text, "\"path\"\\s*\"([^\"]*)\"")) libs.Add(m.Groups[1].Value.Replace("\\\\", "\\"));
            foreach (var lib in libs.Select(l => l.TrimEnd('\\', '/')).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                string apps = System.IO.Path.Combine(lib, "steamapps"); string[] files; try { files = Directory.GetFiles(apps, "appmanifest_*.acf"); } catch { continue; }
                foreach (var f in files)
                {
                    string t; try { t = File.ReadAllText(f); } catch { continue; } string id = Regex.Match(System.IO.Path.GetFileName(f), "\\d+").Value, name = Val(t, "name"), dir = Val(t, "installdir"); if (name.Length == 0 || dir.Length == 0 || NotGames.IsMatch(name)) continue;
                    SteamPrograms.TryGetValue(id, out var known); var g = Make("Steam", name, System.IO.Path.Combine(apps, "common", dir), "steam://rungameid/" + id, known); if (g != null) yield return g;
                }
            }
        }

        public static IEnumerable<FoundGame> Epic(string manifests)
        {
            string[] files; try { files = Directory.GetFiles(manifests, "*.item"); } catch { yield break; }
            foreach (var f in files)
            {
                Dictionary<string, object> d; try { d = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(File.ReadAllText(f)); } catch { continue; } if (d == null) continue; string S(string k) => d.TryGetValue(k, out var v) && v is string s ? s : "";
                string app = S("AppName"), main = S("MainGameAppName"), name = S("DisplayName"), dir = S("InstallLocation"); if (name.Length == 0 || main.Length > 0 && main != app || app.StartsWith("UE_", StringComparison.Ordinal) || NotGames.IsMatch(name)) continue; // add-ons and the engine
                string launch = S("CatalogNamespace").Length > 0 ? "com.epicgames.launcher://apps/" + Uri.EscapeDataString(S("CatalogNamespace") + ":" + S("CatalogItemId") + ":" + app) + "?action=launch&silent=true" : "";
                var g = Make("Epic", name, dir, launch); string own = S("LaunchExecutable"); if ((g == null || g.Program.Length == 0) && own.Length > 0 && File.Exists(System.IO.Path.Combine(dir, own))) g = new FoundGame { Store = "Epic", Name = Clean(name), Path = System.IO.Path.Combine(dir, own), Program = GameWatch.CleanName(own), Launch = GameLauncher.SafeLaunch(launch) ? launch : "" }; if (g != null) yield return g;
            }
        }

        static IEnumerable<FoundGame> Registry()
        {
            var l = new List<FoundGame>();
            void Each(string path, Action<Microsoft.Win32.RegistryKey> what) { try { using (var b = Microsoft.Win32.RegistryKey.OpenBaseKey(Microsoft.Win32.RegistryHive.LocalMachine, Microsoft.Win32.RegistryView.Registry32)) using (var k = b.OpenSubKey(path)) if (k != null) foreach (var n in k.GetSubKeyNames()) using (var s = k.OpenSubKey(n)) if (s != null) what(s); } catch { } }
            Each(@"SOFTWARE\GOG.com\Games", k => { string exe = k.GetValue("exe") as string ?? "", name = k.GetValue("gameName") as string ?? ""; if (exe.Length > 0 && name.Length > 0 && string.IsNullOrEmpty(k.GetValue("dependsOn") as string) && File.Exists(exe)) l.Add(new FoundGame { Store = "GOG", Name = Clean(name), Path = exe, Program = GameWatch.CleanName(exe) }); });
            Each(@"SOFTWARE\Ubisoft\Launcher\Installs", k => { string dir = (k.GetValue("InstallDir") as string ?? "").Replace('/', '\\').TrimEnd('\\'); if (dir.Length == 0) return; var g = Make("Ubisoft", System.IO.Path.GetFileName(dir), dir, ""); if (g != null) l.Add(g); });
            return l;
        }

        static IEnumerable<FoundGame> Others()
        {
            var l = new List<FoundGame>(); void Add(string store, string name, string path) { if (File.Exists(path)) l.Add(new FoundGame { Store = store, Name = name, Path = path, Program = GameWatch.CleanName(path) }); }
            foreach (var d in DriveInfo.GetDrives()) { try { if (d.DriveType != DriveType.Fixed || !d.IsReady) continue; } catch { continue; } string r = System.IO.Path.Combine(d.Name, "Riot Games"); Add("Riot", "VALORANT", System.IO.Path.Combine(r, @"VALORANT\live\ShooterGame\Binaries\Win64\VALORANT-Win64-Shipping.exe")); Add("Riot", "League of Legends", System.IO.Path.Combine(r, @"League of Legends\Game\League of Legends.exe")); }
            try { foreach (var v in Directory.GetDirectories(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Roblox\Versions"))) Add("Roblox", "Roblox", System.IO.Path.Combine(v, "RobloxPlayerBeta.exe")); } catch { }
            return l;
        }

        /// <summary>Everything that's installed, as the stores list it. Takes a moment: not for the window's own thread.</summary>
        public static List<FoundGame> Find()
        {
            var l = new List<FoundGame>(); if (!Native.IsWindows) return l; void Try(Func<IEnumerable<FoundGame>> f) { try { l.AddRange(f()); } catch (Exception ex) { Vivid.Program.Log(ex, quiet: true); } }
            Try(() => Steam(SteamPlace()));
            Try(() => Epic(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), @"Epic\EpicGamesLauncher\Data\Manifests"))); Try(Registry); Try(Others);
            return l;
        }
        /// <summary>Where Steam itself is, or "".</summary>
        public static string SteamPlace() { if (!Native.IsWindows) return ""; try { using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam")) return (k?.GetValue("SteamPath") as string ?? "").Replace('/', '\\'); } catch { return ""; } }
        /// <summary>Everything that can be started, once.</summary>
        public static List<FoundGame> All(IEnumerable<FoundGame> l) => l.Where(g => g.Name.Length > 0 && (g.Launch.Length > 0 || g.Path.Length > 0)).GroupBy(g => g.Program.Length > 0 ? g.Program : g.Launch, StringComparer.OrdinalIgnoreCase).Select(g => g.First()).ToList();
        public const string Yours = "Added by you";
        /// <summary>The stores' games plus yours that no store lists: Minecraft, one from Battle.net or EA, one in a folder. A game you've opened counts with the program it really runs, not the one we guessed.</summary>
        public static List<FoundGame> WithYours(IEnumerable<FoundGame> stores, AppSettings s)
        {
            bool Same(string a, string b) => a.Length > 0 && string.Equals(a, b, StringComparison.OrdinalIgnoreCase); var mine = s.Games.Select(p => s.Setups.FirstOrDefault(x => Same(x.Program, p))).Where(x => x != null).ToList(); var l = new List<FoundGame>();
            foreach (var g in stores)
            {
                var m = mine.FirstOrDefault(x => Same(x.Program, g.Program)) ?? mine.FirstOrDefault(x => Same(x.Launch, g.Launch)); mine.RemoveAll(x => x == m || Same(x.Launch, g.Launch));
                l.Add(m == null || Same(m.Program, g.Program) ? g : new FoundGame { Name = g.Name, Program = m.Program, Path = m.Path.Length > 0 ? m.Path : g.Path, Launch = g.Launch, Store = g.Store, Folder = g.Folder });
            }
            foreach (var m in mine) if (m.Path.Length > 0 && !GameLauncher.IsRust(m.Program)) l.Add(new FoundGame { Name = NameOf(m.Program), Program = m.Program, Path = m.Path, Launch = m.Launch, Store = Yours });
            return l;
        }
        /// <summary>The ones whose program is known, each once, by name.</summary>
        public static List<FoundGame> Tidy(IEnumerable<FoundGame> l) => l.Where(g => g.Program.Length > 0 && g.Name.Length > 0).GroupBy(g => g.Program, StringComparer.OrdinalIgnoreCase).Select(g => g.First()).OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase).ToList();

        // ---------------- kept for the pages ----------------

        /// <summary>The last look, or null before the first. "Everything" also has the games whose program isn't known.</summary>
        public static volatile List<FoundGame> Last, Everything; static int looking; static DateTime at;
        public static bool Looking => looking != 0;
        /// <summary>Looks again on another thread, at most every two minutes unless "now". "done" runs on this one.</summary>
        public static void Look(Action done, bool now = false)
        {
            if (!now && Last != null && (DateTime.UtcNow - at).TotalMinutes < 2 || System.Threading.Interlocked.CompareExchange(ref looking, 1, 0) != 0) return; var ui = System.Threading.SynchronizationContext.Current;
            System.Threading.ThreadPool.QueueUserWorkItem(_ => { List<FoundGame> l = null; try { var a = Find(); Everything = All(a); l = Tidy(a); } catch (Exception ex) { Vivid.Program.Log(ex, quiet: true); } Last = l ?? Last ?? new List<FoundGame>(); Everything = Everything ?? new List<FoundGame>(); at = DateTime.UtcNow; looking = 0; ui?.Post(o => done(), null); });
        }
        /// <summary>That program is one of the installed games, or it runs from one's folder: then it's the one that counts, whatever we took for the game before.</summary>
        public static FoundGame At(string path)
        {
            var l = Last; if (l == null || string.IsNullOrEmpty(path)) return null; var g = l.FirstOrDefault(x => string.Equals(x.Path, path, StringComparison.OrdinalIgnoreCase)); if (g != null) return g;
            string p = path.Replace('/', '\\'); g = l.Concat(Everything ?? new List<FoundGame>()).FirstOrDefault(x => x.Folder.Length > 3 && p.StartsWith(x.Folder.Replace('/', '\\').TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase));
            return g == null || Not.IsMatch(GameWatch.CleanName(path)) ? null : new FoundGame { Name = g.Name, Program = GameWatch.CleanName(path), Path = path, Launch = g.Launch, Store = g.Store, Folder = g.Folder };
        }

        // ---------------- games no store knows about ----------------

        static readonly Regex Tools = new Regex(@"^(chrome|firefox|msedge|brave|opera(_gx)?|vivaldi|arc|zen|iexplore|discord|slack|teams|ms-teams|spotify|obs(64|32)?|streamlabs.*|vlc|mpc-.*|mpv|wmplayer|steam|steamwebhelper|epicgameslauncher|galaxyclient|battle\.net|riotclient.*|ubisoftconnect|upc|eadesktop|explorer|searchhost|startmenuexperiencehost|shellexperiencehost|lockapp|applicationframehost|textinputhost|taskmgr|code|devenv|rider64|idea64|blender|photoshop|afterfx|premiere.*|resolve|unity|unrealeditor.*|wallpaper(32|64)|minecraft|lunar client|badlion client|modrinth.*|curseforge.*|overwolf.*|medal.*|outplayed.*|rustedit.*|robloxstudio.*|wondershare.*|filmora.*|capcut|aseprite|krita|gimp.*|figma.*|audacity|soundpad|vr(monitor|server|compositor|dashboard)|powerpnt|winword|excel|acrobat|notepad.*|windowsterminal|cmd|powershell|mstsc|parsec.*|moonlight|vmware.*|virtualbox.*|photos|video\.ui|gamebar.*|xboxpcapp.*|winstore.*|nvidia.*|msi.?afterburner|vivid|batware)$", RegexOptions.IgnoreCase);
        /// <summary>Never a game, whatever Windows thinks: browsers, players, launchers, work programs.</summary>
        public static bool IsTool(string path) { string n = GameWatch.CleanName(path); return n.Length == 0 || Tools.IsMatch(n) || Not.IsMatch(n) || (path ?? "").IndexOf(@":\Windows\", StringComparison.OrdinalIgnoreCase) > 0 && (path ?? "").IndexOf(@"\WindowsApps\", StringComparison.OrdinalIgnoreCase) < 0; }
        [System.Runtime.InteropServices.DllImport("shell32.dll")] static extern int SHQueryUserNotificationState(out int state);

        /// <summary>
        /// The program in front is a game although no store lists it (Battle.net, EA, Minecraft, one you unpacked yourself):
        /// it's a well-known one, Windows' own Game Bar has noted it as a game, or it has the whole screen the way only games do.
        /// </summary>
        public static FoundGame Unlisted(string path)
        {
            if (!Native.IsWindows || string.IsNullOrEmpty(path) || IsTool(path)) return null; string n = GameWatch.CleanName(path);
            if (IsJava(n)) return IsCraft(path) || SeenByWindows(path) ? new FoundGame { Name = "Minecraft", Program = n } : null;
            bool yes = Known.ContainsKey(n); if (!yes) yes = SeenByWindows(path); if (!yes) try { yes = SHQueryUserNotificationState(out int s) == 0 && s == 3; } catch { }
            return yes ? new FoundGame { Name = Known.TryGetValue(n, out var known) ? known : Titled(path, n), Program = n, Path = path } : null;
        }
        static bool SeenByWindows(string path)
        {
            try { using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"System\GameConfigStore\Children")) if (k != null) foreach (var n in k.GetSubKeyNames()) using (var s = k.OpenSubKey(n)) if (string.Equals(s?.GetValue("MatchedExeFullPath") as string, path, StringComparison.OrdinalIgnoreCase)) return true; } catch { }
            return false;
        }
        /// <summary>What the program calls itself, unless that's the engine's name.</summary>
        static string Titled(string path, string program)
        {
            try { var v = System.Diagnostics.FileVersionInfo.GetVersionInfo(path); foreach (var t in new[] { v.ProductName, v.FileDescription }) { string c = Clean(t); if (c.Length > 1 && !Regex.IsMatch(c, @"bootstrap|unreal|unity|engine|\.exe$|^game$|microsoft", RegexOptions.IgnoreCase)) return c; } } catch { }
            return NameOf(program);
        }
        /// <summary>It's somewhere games live, so a look is worth it.</summary>
        public static bool LooksInstalled(string path) => Regex.IsMatch(path ?? "", @"\\steamapps\\common\\|\\Epic Games\\|\\Riot Games\\|\\GOG Galaxy\\Games\\|\\GOG Games\\|\\Ubisoft Game Launcher\\games\\|\\XboxGames\\|\\Roblox\\Versions\\", RegexOptions.IgnoreCase) && !Not.IsMatch(GameWatch.CleanName(path));
    }
}
