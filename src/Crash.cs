using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Vivid
{
    public sealed class CrashSettings
    {
        /// <summary>Say something when a game crashed.</summary>
        public bool Tell { get; set; } = true;
        /// <summary>The newest crash that was already told, seconds since 1970.</summary>
        public long Seen { get; set; }
    }

    /// <summary>One line of Windows' own log.</summary>
    public sealed class LogLine { public string Source = ""; public int Id; public DateTime When; public string[] Data = new string[0]; public string At(int i) => i >= 0 && i < Data.Length ? (Data[i] ?? "").Trim() : ""; }

    public enum CrashKind { Crash, Hang, Pc }
    public enum CrashFix { None, Driver, Verify, Update, Boost, Clean, MemoryTest, Runtime, Gear, Connection }
    public sealed class CrashStep { public string Text, Button = ""; public CrashFix Fix; }

    public sealed class Crash
    {
        public CrashKind Kind; public DateTime When; public string Program = "", Name = "", Path = "", Module = "", Code = "", Version = "", Cause = "", Title = "", Why = "", Note = ""; public bool Sure; public List<CrashStep> Steps = new List<CrashStep>();
        public string Key => Program.ToLowerInvariant() + "|" + When.Ticks;
        public string Report => Name + (Kind == CrashKind.Hang ? " stopped answering" : Kind == CrashKind.Pc ? "" : " crashed") + " on " + When.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + "\n" + (Module.Length > 0 ? "Part: " + Module + "\n" : "") + (Code.Length > 0 ? "Code: " + Code + "\n" : "") + (Version.Length > 0 ? "Version: " + Version + "\n" : "") + "Verdict: " + Title + ". " + Why + (Note.Length > 0 ? " " + Note : "");
    }

    /// <summary>
    /// Works out from Windows' own log why a game closed. Windows writes down which part of a program broke and with what
    /// code; the game itself is never opened, read or watched for this.
    /// </summary>
    public static class CrashDoctor
    {
        const RegexOptions I = RegexOptions.IgnoreCase;
        static readonly (string name, string who, string how)[] Overlays =
        {
            (@"^discordhook", "Discord's overlay", "Switch off Discord's overlay. In Discord: Settings, Game Overlay."), (@"^gameoverlay(renderer|ui)", "Steam's overlay", "Switch off the Steam overlay. In Steam: right-click the game, Properties."),
            (@"^rtss", "RivaTuner (part of MSI Afterburner)", "Close RivaTuner Statistics Server. Or set its detection level for this game to None."), (@"^ow(-|client|explorer|utils)|overwolf", "Overwolf's overlay", "Switch Overwolf's overlay off for this game. It's in Overwolf's settings."),
            (@"^graphics-hook|^obs-", "OBS's game capture", "Use Display Capture in OBS. Instead of Game Capture, for this game."), (@"^medal", "Medal's recorder", "Switch Medal's overlay or recording off for this game."), (@"^nv(camera|spcap|gsa)|nvidia overlay", "NVIDIA's overlay", "Switch off NVIDIA's overlay. It's in the NVIDIA app, under Settings."),
            (@"nahimic|ss[23]osd|ss2devprops|a-volute|sonicsuite", "Nahimic, a sound program from the PC's maker", "Uninstall Nahimic or Sonic Studio. The sound driver works without it."), (@"^reshade", "ReShade", "Remove ReShade from the game's folder. Or update it."), (@"^gamebar|gamingservices", "Xbox Game Bar", "Switch Game Bar off. In Windows Settings, Gaming."),
        };
        const string Card = @"^(nv(wgf2|d3d|oglv|lddmkm|gpucomp|cuda|api|dlumd|rtum|vk)|amd(xx|xn|xc|vlk|d3d|ihk|kmdag)|ati(dxx|umd|cfx|o6axx|kmdag)|ig(d|c|xe|vk)|d3d(9|10|11|12)|dxgi|dxcore|vulkan-1)", Shield = @"easyanticheat|^eac|^be(client|service|daisy)|battleye|^vgc|vanguard", Windows_ = @"^(ntdll|kernelbase|kernel32|ucrtbase|msvcp|vcruntime|combase|user32|win32u|rpcrt4|unknown)", Engine = @"^(unityplayer|gameassembly|mono|unrealengine|ue4|ue5|engine|client|server|tier0)";

        static readonly Dictionary<string, string> Codes = new Dictionary<string, string> { ["c0000005"] = "It reached for memory that wasn't there.", ["c0000409"] = "A safety check in the program stopped it.", ["c0000374"] = "Its memory got damaged.", ["c000001d"] = "The processor got an instruction it couldn't run.", ["c0000006"] = "A file couldn't be read from the drive.", ["c00000fd"] = "It got stuck in a loop and ran out of room.", ["c0000094"] = "It divided by zero.", ["80000003"] = "The game stopped itself because something was wrong.", ["e06d7363"] = "The game hit an error it didn't expect.", ["e0434352"] = "The game hit an error it didn't expect.", ["c0000135"] = "A file it needs is missing.", ["c000007b"] = "A file it needs is missing or the wrong kind.", ["c0000017"] = "Windows had no memory left.", ["c000012d"] = "Windows had no memory left.", ["887a0005"] = "The graphics card was gone for a moment.", ["887a0006"] = "The graphics card stopped answering.", ["887a0020"] = "The graphics driver failed." };
        static string Clean(string code) { code = (code ?? "").Trim().ToLowerInvariant(); if (code.StartsWith("0x")) code = code.Substring(2); return code.TrimStart('0').Length == 0 ? "" : code.PadLeft(8, '0'); }
        static string Exe(string s) { s = (s ?? "").Trim(); int i = s.LastIndexOfAny(new[] { '\\', '/' }); if (i >= 0) s = s.Substring(i + 1); return s.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? s.Substring(0, s.Length - 4) : s; }
        static bool Reset(LogLine e) => e.Id == 4101 && e.Source == "Display" || e.Source.StartsWith("nvlddmkm", StringComparison.OrdinalIgnoreCase) && (e.Id == 13 || e.Id == 14 || e.Id == 153) || e.Source.StartsWith("amd", StringComparison.OrdinalIgnoreCase) && e.Id == 4101 || e.Source == "Windows Error Reporting" && e.Id == 1001 && e.At(2) == "LiveKernelEvent";
        static bool Hardware(LogLine e) => e.Source.EndsWith("WHEA-Logger", StringComparison.OrdinalIgnoreCase) && e.Id != 1;
        static bool Full(LogLine e) => e.Source.EndsWith("Resource-Exhaustion-Detector", StringComparison.OrdinalIgnoreCase) && e.Id == 2004;

        /// <summary>Crashes of games, newest first, each with what most likely caused it. "game" says whether a program is one, and what it's called.</summary>
        public static List<Crash> Find(List<LogLine> log, Func<string, string, string> game, IEnumerable<Session> sessions)
        {
            var l = new List<Crash>();
            foreach (var e in log)
            {
                Crash c = null;
                if (e.Id == 1000 && e.Source == "Application Error") c = new Crash { Kind = CrashKind.Crash, Program = Exe(e.At(0)), Version = e.At(1), Module = e.At(3), Code = Clean(e.At(6)), Path = e.At(10) };
                else if (e.Id == 1002 && e.Source == "Application Hang") c = new Crash { Kind = CrashKind.Hang, Program = Exe(e.At(0)), Version = e.At(1), Path = e.At(5) };
                else if (e.Id == 41 && e.Source.EndsWith("Kernel-Power")) { bool blue = Clean(Number(e.At(0))).Length > 0; c = new Crash { Kind = CrashKind.Pc, Name = "The whole PC", Code = blue ? "stop " + Clean(Number(e.At(0))) : "" }; }
                if (c == null) continue; c.When = e.When; if (c.Kind != CrashKind.Pc) { c.Name = game(c.Program, c.Path); if (string.IsNullOrEmpty(c.Name)) continue; }
                // Windows sometimes writes the same one down twice
                if (l.Any(x => x.Kind != CrashKind.Pc && x.Program == c.Program && Math.Abs((x.When - c.When).TotalSeconds) < 20)) continue; l.Add(c);
            }
            l = l.OrderByDescending(c => c.When).ToList(); foreach (var c in l) Explain(c, log); var s = sessions?.ToList() ?? new List<Session>(); foreach (var g in l.Where(c => c.Kind != CrashKind.Pc).GroupBy(c => c.Program.ToLowerInvariant())) Again(g.ToList(), s); return l;
        }
        static string Number(string s) => ulong.TryParse(s, out ulong n) ? n.ToString("x") : s;

        static void Explain(Crash c, List<LogLine> log)
        {
            void Say(string cause, string title, string why, bool sure = false) { c.Cause = cause; c.Title = title; c.Why = why; c.Sure = sure; } void Do(string text, string button = "", CrashFix fix = CrashFix.None) => c.Steps.Add(new CrashStep { Text = text, Button = button, Fix = fix });
            bool Near(Func<LogLine, bool> f, double before, double after) => log.Any(e => f(e) && (c.When - e.When).TotalSeconds <= before && (e.When - c.When).TotalSeconds <= after); string code = c.Code.Length > 0 && Codes.TryGetValue(c.Code, out var t) ? t : ""; string m = c.Module; bool Is(string rx) => m.Length > 0 && Regex.IsMatch(m, rx, I);
            const string Tune = "Undo any overclock of the graphics card. That includes settings in tools like Afterburner.";

            if (c.Kind == CrashKind.Pc)
            {
                if (Near(Hardware, 600, 600)) { Say("hardware", "Your PC restarted because of its hardware", "Windows noted an error in the processor, memory or graphics card around that time.", true); Do("Undo any overclock. Switch XMP or EXPO off in the BIOS for a day too, to see if it stays away."); Do("Check temperatures while you play. The stats overlay shows them."); Do("Test the memory. It restarts the PC and takes about 20 minutes.", "Test it", CrashFix.MemoryTest); return; }
                if (c.Code.Length > 0) { bool gpu = Regex.IsMatch(c.Code, "116|117|119|ea$"), mem = Regex.IsMatch(c.Code, "1a$|50$|124|12b"); Say(gpu ? "gpu" : mem ? "hardware" : "blue", "Your PC had a blue screen", gpu ? "Its code points to the graphics card or its driver." : mem ? "Its code points to the memory or processor." : "Something deep in Windows stopped, often a driver."); if (gpu) { Do("Install the newest graphics driver.", "Driver", CrashFix.Driver); Do(Tune); } else if (mem) Do("Test the memory. It restarts the PC and takes about 20 minutes.", "Test it", CrashFix.MemoryTest); Do("Install Windows' updates. Drivers included.", "Updates", CrashFix.Update); return; }
                Say("power", "Your PC went off without shutting down", "Windows has no reason noted. That's a power cut, holding the power button, too much heat, or a power supply that can't keep up while you play."); Do("Watch the temperatures while you play. The stats overlay shows them."); Do("Plug the PC straight into the wall. Not into a full power strip."); Do("Have the power supply checked. That is next if it keeps happening in heavy games."); return;
            }

            var over = Overlays.FirstOrDefault(o => Is(o.name));
            if (over.name != null) { Say("overlay", over.who + " crashed the game", "The part that broke isn't the game's. It belongs to " + over.who + ", which draws or records inside the game." + (code.Length > 0 ? " " + code : ""), true); Do(over.how); Do("Update it if you want to keep using it."); return; }
            if (Near(Full, 600, 60) || c.Code == "c0000017" || c.Code == "c000012d") { Say("memory", "Your PC ran out of memory", "Windows had no memory left to give, and the game closed.", true); Do("Close your browser and launchers first. The Boost page shows what uses the most.", "Boost", CrashFix.Boost); Do("Keep some space free on C:. Windows uses it when memory is full.", "Clean up", CrashFix.Clean); Do("Leave the page file to Windows. If you once gave it a fixed size, put it back to automatic."); return; }
            if (Near(Reset, 120, 90) || Regex.IsMatch(c.Code, "^887a00")) { Say("gpu", "Your graphics card stopped for a moment", "Windows had to restart its driver at the same time, and the game doesn't survive that.", true); Do(Tune); Do("Install the newest graphics driver. If this started after an update, take the one before it.", "Driver", CrashFix.Driver); Do("Watch the card's temperature. Over 85°C is worth cleaning the fans for."); return; }
            if (Near(Hardware, 900, 300)) { Say("hardware", "Your PC's hardware made a mistake", "Windows noted an error in the processor or memory around the same time. Games are often the first to notice.", true); Do("Undo any overclock. Switch XMP or EXPO off for a day too, to see if it stays away."); Do("Test the memory. It restarts the PC and takes about 20 minutes.", "Test it", CrashFix.MemoryTest); return; }
            if (Is(Shield)) { Say("shield", "The anti-cheat stopped the game", "The part that broke belongs to the game's anti-cheat program."); Do("Restart the PC and try again first."); Do("Check the game's files in Steam. That repairs the anti-cheat too.", "Check", CrashFix.Verify); Do("Close programs that change other programs. Macro tools and old overlays, for example."); return; }
            if (c.Code == "c0000006") { Say("drive", "A file couldn't be read from the drive", "The drive the game is on didn't answer. It can be a loose cable, a USB drive that went to sleep, or a drive that's wearing out.", true); Do("Check the game's files.", "Check", CrashFix.Verify); Do("Copy what matters from that drive. Just in case."); Do("Plug the drive's cable in again. For USB and SATA drives."); return; }
            if (c.Code == "c0000135" || c.Code == "c000007b") { Say("missing", "A part the game needs is missing", code + " Usually Microsoft's Visual C++ files, which many games share.", true); Do("Install Microsoft's Visual C++ files. Both x64 and x86.", "Get them", CrashFix.Runtime); Do("Then check the game's files.", "Check", CrashFix.Verify); return; }
            if (Is(Card)) { Say("driver", "The graphics driver crashed", "The part that broke, " + m + ", is what the game draws with." + (code.Length > 0 ? " " + code : "")); Do("Install the newest graphics driver. Tick \"clean installation\". If this started after an update, take the one before it.", "Driver", CrashFix.Driver); Do(Tune); Do("Check the game's files. Turn its graphics settings down a step too.", "Check", CrashFix.Verify); return; }
            if (c.Kind == CrashKind.Hang) { Say("hang", "The game froze", "It stopped answering and was closed. Windows doesn't note why; often it's loading from a slow or full drive, or a driver."); Do("Check the game's files.", "Check", CrashFix.Verify); Do("Make sure the game's drive has room. An SSD helps too.", "Clean up", CrashFix.Clean); Do("Install the newest graphics driver.", "Driver", CrashFix.Driver); return; }
            if (c.Code == "c0000374" || c.Code == "c000001d") { Say("unstable", c.Code == "c0000374" ? "The game's memory got damaged" : "The processor tripped", (c.Code == "c0000374" ? "That's a bug in the game or a mod, or memory that runs faster than it can." : "Either the processor is too old for this game, or an overclock isn't stable.")); Do("Take out mods. Then check the game's files.", "Check", CrashFix.Verify); Do("Undo any overclock. If other games crash too, switch XMP or EXPO off for a day."); Do("Test the memory. It restarts the PC and takes about 20 minutes.", "Test it", CrashFix.MemoryTest); return; }
            if (Is(Engine) || string.Equals(Exe(m), c.Program, StringComparison.OrdinalIgnoreCase) || c.Code == "80000003" || c.Code.StartsWith("e0")) { Say("game", "The game itself crashed", (code.Length > 0 ? code + " " : "") + "It's most likely a bug, a mod or a damaged file, not your PC."); Do("Check the game's files. Steam replaces the ones that are broken.", "Check", CrashFix.Verify); Do("Take out mods, if you use any."); Do("Wait for the next patch. If it just had an update, others probably have this too."); return; }
            Say("other", Is(Windows_) ? "Something the game asked Windows went wrong" : "Another part broke: " + (m.Length > 0 ? m : "unknown"), (code.Length > 0 ? code + " " : "") + (Is(Windows_) ? "Windows only shows where it ended, not who started it, so this one can have several causes." : "It isn't one of the usual ones. Searching for its name often tells which program it belongs to.")); Do("Check the game's files.", "Check", CrashFix.Verify); Do("Switch overlays off one by one. Discord, Steam, NVIDIA."); Do("Install the newest graphics driver.", "Driver", CrashFix.Driver);
        }

        /// <summary>The same game more than once: how often, and whether it began with an update.</summary>
        static void Again(List<Crash> l, List<Session> all)
        {
            var newest = l[0]; var same = l.Where(c => c.Cause == newest.Cause).ToList(); if (same.Count > 1) newest.Note = "The same thing " + (same.Count == 2 ? "happened twice" : "happened " + same.Count + " times") + " in the last 30 days.";
            var first = l.Last().When; var s = all.Where(x => string.Equals(x.Game, newest.Program, StringComparison.OrdinalIgnoreCase)).OrderBy(x => x.Start).ToList(); var before = s.Where(x => x.When < first).ToList(); if (before.Count < 3) return;
            // versions in the sessions before the first crash: was there a new one just before it?
            string Began(Func<Session, string> v, string what) { var seen = s.Where(x => v(x).Length > 0 && x.When.AddSeconds(x.Seconds + 120) >= first.AddDays(-14) && x.When <= first.AddMinutes(5)).ToList(); for (int i = seen.Count - 1; i > 0; i--) if (v(seen[i]) != v(seen[i - 1])) return (first - seen[i].When).TotalDays <= 4 ? what.Replace("*", v(seen[i])) : null; return null; }
            string because = Began(x => x.Driver, "the driver changed to *") ?? Began(x => x.Build, "the game was updated") ?? Began(x => x.Windows, "Windows was updated"); if (because != null) newest.Note = (newest.Note + " It started right after " + because + ".").Trim();
        }

        public static List<LogLine> Read(int days = 30) => Native.IsWindows ? WindowsLog.Read(days) : new List<LogLine>();

        /// <summary>What a program is called if it's a game: one of yours, an installed one, or anything in a store's games folder.</summary>
        public static Func<string, string, string> Namer(AppController c)
        {
            var mine = c.Settings.Games.ToList(); var found = Library.Everything?.ToList() ?? new List<FoundGame>();
            return (program, path) => { if (GameWatch.Matches(mine, program)) return GameWatch.Pretty(program); var g = found.FirstOrDefault(x => string.Equals(x.Program, program, StringComparison.OrdinalIgnoreCase)); if (g != null) return g.Name; if (!Library.LooksInstalled(path) || Regex.IsMatch(program, "crash|unins|setup|install|launcher|helper|service", I)) return ""; var m = Regex.Match(path, @"\\(?:common|Epic Games|Games|GOG Games|XboxGames)\\([^\\]+)\\", I); return m.Success ? m.Groups[1].Value : GameWatch.Pretty(program); };
        }

        /// <summary>A game closed: a moment later, see whether Windows noted a crash, and say so.</summary>
        public static void After(AppController c, string game, DateTime since)
        {
            if (!Native.IsWindows || !c.Settings.Crash.Tell) return; int tries = 0; var t = new System.Windows.Forms.Timer { Interval = 7000 };
            t.Tick += (s, e) =>
            {
                t.Stop(); var name = Namer(c); var all = c.History.All.ToList(); long seen = c.Settings.Crash.Seen;
                BoostPage.Work(() =>
                {
                    Crash hit = null; try { var log = Read(30); if (log != null) hit = Find(log, name, all).FirstOrDefault(x => x.Kind != CrashKind.Pc && string.Equals(x.Program, game, StringComparison.OrdinalIgnoreCase) && x.When > since && (DateTime.Now - x.When).TotalMinutes < 4 && Unix(x.When) > seen); } catch (Exception ex) { Vivid.Program.Log(ex, quiet: true); }
                    return () => { if (hit == null) { if (++tries < 2) { t.Interval = 20000; t.Start(); } else t.Dispose(); return; } t.Dispose(); c.Settings.Crash.Seen = Unix(hit.When); c.SaveSoon(); CrashPage.Fresh(); c.ShowOsd(hit.Name + (hit.Kind == CrashKind.Hang ? " froze" : " crashed"), hit.Title, Theme.Red, -1, 9000); if (System.Windows.Forms.Form.ActiveForm is MainForm) c.RaiseToast(hit.Name + ": " + hit.Title + ". See Crash doctor"); };
                });
            };
            t.Start();
        }
        public static long Unix(DateTime local) => (long)(local.ToUniversalTime() - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
    }

    /// <summary>Windows' own log. On its own, because the reader only exists on Windows.</summary>
    static class WindowsLog
    {
        /// <summary>Windows' log of the last 30 days, only the lines that matter here. Null when it can't be read.</summary>
        public static List<LogLine> Read(int days = 30)
        {
            var l = new List<LogLine>(); string time = "TimeCreated[timediff(@SystemTime) <= " + days * 86400000L + "]"; string P(params string[] n) => "Provider[" + string.Join(" or ", n.Select(x => "@Name='" + x + "'")) + "]"; bool any = false;
            foreach (var (log, q) in new[] { ("Application", "*[System[" + P("Application Error", "Application Hang", "Windows Error Reporting") + " and (EventID=1000 or EventID=1001 or EventID=1002) and " + time + "]]"), ("System", "*[System[" + P("Display", "nvlddmkm", "amdkmdag", "Microsoft-Windows-WHEA-Logger", "Microsoft-Windows-Resource-Exhaustion-Detector", "Microsoft-Windows-Kernel-Power") + " and (EventID=4101 or EventID=13 or EventID=14 or EventID=153 or EventID=17 or EventID=18 or EventID=19 or EventID=47 or EventID=2004 or EventID=41) and " + time + "]]") })
                try
                {
                    using (var r = new EventLogReader(new EventLogQuery(log, PathType.LogName, q) { ReverseDirection = true })) for (int n = 0; n < 1500; n++)
                    {
                        using (var e = r.ReadEvent()) { if (e == null) break; if (e.ProviderName == "Windows Error Reporting" && (e.Properties.Count < 3 || e.Properties[2].Value as string != "LiveKernelEvent")) continue; l.Add(new LogLine { Source = e.ProviderName ?? "", Id = e.Id, When = e.TimeCreated ?? DateTime.MinValue, Data = e.Properties.Select(p => { var v = p.Value; return v is byte[] b ? "" : Convert.ToString(v, CultureInfo.InvariantCulture) ?? ""; }).ToArray() }); }
                    }
                    any = true;
                }
                catch (Exception ex) { Program.Log(ex, quiet: true); }
            return any ? l : null;
        }
    }

    /// <summary>Your games' crashes, what most likely caused each, and what to try.</summary>
    public sealed class CrashPage : FlowPage
    {
        static List<Crash> list; static bool failed, demo; static DateTime at; static int job; Crash sel; int show = 8; bool details;
        public CrashPage() { Title = "Crash doctor"; Subtitle = "Why a game closed on you, from Windows' own notes, and what to try."; Split = 0.6f; }
        public static void Fresh() { at = default; if (Ui.Form?.Built(PageId.Crash) is CrashPage p && Ui.Form.Current == PageId.Crash) p.Look(); }
        public static void Demo(List<Crash> l, bool bad = false) { list = l; failed = bad; demo = true; }

        void Look()
        {
            if (demo || !Native.IsWindows || (DateTime.UtcNow - at).TotalSeconds < 30) return; at = DateTime.UtcNow; int my = ++job; var c = Ctl; var all = c.History.All.ToList(); if (Library.Everything == null) Library.Look(() => Fresh()); var name = CrashDoctor.Namer(c);
            BoostPage.Work(() => { List<Crash> l = null; try { var log = CrashDoctor.Read(); if (log != null) l = CrashDoctor.Find(log, name, all); } catch (Exception ex) { Program.Log(ex, quiet: true); } return () => { if (my != job) return; bool same = list != null && l != null && l.Select(x => x.Key + x.Name).SequenceEqual(list.Select(x => x.Key + x.Name)); failed = l == null; list = l ?? new List<Crash>(); if (!same && Ui.Form.Current == PageId.Crash) Rebuild(); }; });
        }
        public override void Paint(Graphics g) { Look(); base.Paint(g); }

        void Do(CrashFix f, Crash c)
        {
            switch (f)
            {
                case CrashFix.Driver: BoostPage.OpenSettings(PcCheck.DriverPage(Cards())); break; case CrashFix.Update: BoostPage.OpenSettings("ms-settings:windowsupdate"); break; case CrashFix.Boost: Ui.Form.ShowPage(PageId.Boost); break; case CrashFix.Clean: Ui.Form.ShowPage(PageId.Clean); break; case CrashFix.Gear: Ui.Form.ShowPage(PageId.Gear); break; case CrashFix.Connection: Ui.Form.ShowPage(PageId.Net); break;
                case CrashFix.Runtime: BoostPage.OpenSettings("https://learn.microsoft.com/cpp/windows/latest-supported-vc-redist"); break;
                case CrashFix.MemoryTest: Ui.Form.Confirm("Test the memory", "Windows restarts the PC and tests the memory for about 20 minutes. Save your work first. The result shows up after you sign in again.", "Choose when", () => { try { Process.Start("mdsched.exe"); } catch { Ui.Form.ShowToast("Search for \"Windows Memory Diagnostic\" in Start"); } }); break;
                case CrashFix.Verify: { string id = SteamId(c); if (id != null) { BoostPage.OpenSettings("steam://validate/" + id); Ui.Form.ShowToast("Steam is checking the files"); } else Ui.Form.Confirm("Checking the game's files", "In the game's launcher, open its menu and look for Verify, Repair or Scan and repair. It only downloads what's broken.", "Got it", () => { }); break; }
            }
        }
        static string Cards() { try { return PcVersions.DriverNow(); } catch { return ""; } }
        static string SteamId(Crash c) { if (GameLauncher.IsRust(c.Program)) return GameLauncher.RustId; string l = Library.Everything?.FirstOrDefault(g => string.Equals(g.Program, c.Program, StringComparison.OrdinalIgnoreCase))?.Launch ?? Ctl.Runs.SetupFor(c.Program).Launch; var m = Regex.Match(l ?? "", @"^steam://rungameid/(\d{1,10})$"); return m.Success ? m.Groups[1].Value : null; }

        sealed class CrashRow : Row
        {
            public Crash X; public Func<bool> On; public Action Pick; public CrashRow() { H = 58; } public override bool Interactive => true; public override void Click() => Pick(); public override void Layout(RectangleF r) => Bounds = r;
            protected override void PaintSelf(Graphics g)
            {
                float t = Anim.To(this, "on", On() ? 1 : 0, 14f), h = HoverT; var r = RectangleF.Inflate(Bounds, 10 * S, -3 * S); if (t + h > 0) Theme.FillRound(g, r, 11 * S, Theme.WithAlpha(Theme.Accent, (int)(14 * h * (1 - t) + 44 * t))); var c = X.Kind == CrashKind.Pc ? Theme.Red : X.Kind == CrashKind.Hang ? Theme.Blue : Theme.Amber; float d = 8 * S; using (var b = new SolidBrush(c)) g.FillEllipse(b, Bounds.X + 2 * S, Bounds.Y + 19 * S, d, d);
                float x = Bounds.X + 20 * S, w = Bounds.Width - 24 * S; Theme.Txt(g, X.Name + (X.Kind == CrashKind.Pc ? " went down" : X.Kind == CrashKind.Hang ? " froze" : " crashed"), Theme.F(13.5f, semibold: true), Theme.Text, new RectangleF(x, Bounds.Y + 9 * S, w, 20 * S)); Theme.Txt(g, HistoryPage.Day(X.When) + "  ·  " + X.Title, Theme.F(12), Theme.TextMuted, new RectangleF(x, Bounds.Y + 30 * S, w, 18 * S));
            }
        }

        protected override void BuildCards()
        {
            var l = list; if (l == null || l.Count == 0)
            {
                var none = Card(0, "Last 30 days", l == null ? "Looking…" : failed ? "Windows' log can't be read" : "No crashes", failed ? Icons.Info : Icons.Check, failed ? Theme.Amber : Theme.Green); none.AddRow(new ControlRow(l == null ? "One moment" : failed ? "Nothing to go by" : "All your games closed the way they should", () => failed ? "The Windows Event Log service is off or blocked on this PC. Without it, nobody knows why a game closed." : "When one crashes, it shows up here with what caused it and what to try.", new Label(), 1, 1)); Options(Card(1, "Options", "When it happens", Icons.Gear, Theme.Blue)); return;
            }
            if (sel == null || !l.Contains(sel)) sel = l.FirstOrDefault(x => sel != null && x.Key == sel.Key) ?? l[0]; var c = sel;
            var main = Card(0, c.Name + ", " + HistoryPage.Day(c.When), c.Title, c.Kind == CrashKind.Pc ? (Icons.Drawer)Icons.Power : Icons.Search, c.Sure ? Theme.Red : Theme.Amber);
            main.AddRow(new ControlRow(c.Sure ? "What happened" : "What most likely happened", () => c.Why + (c.Note.Length > 0 ? " " + c.Note : ""), new Label(), 1, 1));
            if (details) main.AddRow(new ControlRow("Windows' own words", () => (c.Module.Length > 0 ? "Part: " + c.Module + ". " : "") + (c.Code.Length > 0 ? "Code: " + c.Code + ". " : "") + (c.Version.Length > 0 ? "Game version: " + c.Version + "." : "") + (c.Module.Length + c.Code.Length + c.Version.Length == 0 ? "Nothing more was noted." : ""), new Label(), 1, 1));
            main.AddRow(new ControlRow("For a forum or the game's support", null, new Button { Text = "Copy", Style = BtnStyle.Secondary, OnClick = () => { try { System.Windows.Forms.Clipboard.SetText(c.Report); Ui.Form.ShowToast("Copied"); } catch { } } }, 84, 34)); main.AddRow(new ControlRow("Technical details", null, new Button { Text = details ? "Hide" : "Show", Style = BtnStyle.Ghost, OnClick = () => { details = !details; Rebuild(); } }, 84, 34));
            var fix = Card(0, "Try this", c.Steps.Count == 1 ? "One thing to do" : "In this order", Icons.Bolt, Theme.Green); int n = 1; foreach (var s in c.Steps) { var x = s; fix.AddRow(new ControlRow(n++ + ".  " + First(x.Text), Rest(x.Text) == null ? (Func<string>)null : () => Rest(x.Text), x.Button.Length > 0 ? new Button { Text = x.Button, Style = n == 2 ? BtnStyle.Primary : BtnStyle.Secondary, OnClick = () => Do(x.Fix, c) } : (Widget)new Label(), x.Button.Length > 0 ? 100 : 1, x.Button.Length > 0 ? 36 : 1)); }
            fix.FooterNote = () => "One at a time, then play a while. That way you know which one did it.";
            int games = l.Count(x => x.Kind != CrashKind.Pc); var right = Card(1, "Last 30 days", games == 0 ? "No game crashes" : games == 1 ? "1 crash" : games + " crashes", Icons.Clock, Theme.Accent); foreach (var x in l.Take(show)) { var y = x; right.AddRow(new CrashRow { X = y, On = () => sel == y, Pick = () => { if (sel == y) return; Ui.Form.Blend(); sel = y; Rebuild(); } }); }
            if (l.Count > show) right.AddRow(new ControlRow(l.Count - show + " older", null, new Button { Text = "Show more", Style = BtnStyle.Ghost, OnClick = () => { show += 12; Rebuild(); } }, 110, 34)); Options(Card(1, "Options", "When it happens", Icons.Gear, Theme.Blue));
        }
        /// <summary>The first sentence is the step, the rest explains it.</summary>
        internal static string First(string t) { int i = t.IndexOf(". ", StringComparison.Ordinal); return i < 0 ? t.TrimEnd('.') : t.Substring(0, i); }
        internal static string Rest(string t) { string f = First(t); string r = t.Substring(f.Length).TrimStart('.', ',', ' '); return r.Length == 0 ? null : char.ToUpperInvariant(r[0]) + r.Substring(1); }
        void Options(Section s)
        {
            s.AddRow(SwitchRow("Tell me right away", () => "A message a few seconds after a game crashes, with the likely cause.", () => Ctl.Settings.Crash.Tell, v => { Ctl.Settings.Crash.Tell = v; Ctl.SaveSoon(); }));
            s.FooterNote = () => "This reads Windows' own log on this PC and nothing else. The game isn't opened or watched, and nothing is sent anywhere.";
        }
    }
}
