using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Microsoft.Win32;

namespace Vivid
{
    /// <summary>A folder whose contents can go. "*" stands for any one folder.</summary>
    public sealed class JunkPlace
    {
        public string Path;
        /// <summary>The program it belongs to. While that's open its files are left alone.</summary>
        public string Program;
        public JunkPlace(string path, string program = null) { Path = path; Program = program; }
    }

    /// <summary>One kind of leftovers the cleaner knows. Nothing outside these places is ever deleted without you ticking it.</summary>
    public sealed class JunkKind
    {
        public string Id, Title, Desc;
        /// <summary>Ticked unless you say otherwise.</summary>
        public bool Usual;
        /// <summary>Only files nobody touched for this many days.</summary>
        public int Days;
        public JunkPlace[] Places = new JunkPlace[0];
    }

    /// <summary>A Store app that came with Windows or the PC.</summary>
    public sealed class StoreApp { public string FullName, Name, Title, Desc; }

    /// <summary>A file of yours that's big or has been lying around.</summary>
    public sealed class BigFile
    {
        public string Path; public long Bytes; public DateTime When;
        /// <summary>Another file with exactly the same contents.</summary>
        public string SameAs;
        public string Name => System.IO.Path.GetFileName(Path);
    }

    public sealed class CleanSettings
    {
        /// <summary>Kinds you switched away from how they usually are.</summary>
        public List<string> Flipped { get; set; } = new List<string>();
        /// <summary>Everything freed so far.</summary>
        public long Freed { get; set; }
        /// <summary>Seconds since 1970, UTC. 0: never.</summary>
        public long Last { get; set; }
        public void Sanitize() { Flipped = (Flipped ?? new List<string>()).Where(x => Cleaner.Kinds.Any(k => k.Id == x)).Distinct().ToList(); Freed = Math.Max(0, Freed); Last = Math.Max(0, Last); }
        public bool Wants(JunkKind k) => k.Usual != Flipped.Contains(k.Id);
        public void Want(JunkKind k, bool on) { Flipped.Remove(k.Id); if (on != k.Usual) Flipped.Add(k.Id); }
    }

    /// <summary>What the cleaner needs from the PC. Tests point it at a made-up one.</summary>
    public interface ICleanSystem
    {
        /// <summary>"LOCALAPPDATA", "APPDATA", "USERPROFILE" or "SystemDrive"; null when unknown.</summary>
        string Folder(string name);
        bool IsRunning(string program);
        long BinBytes();
        bool EmptyBin();
        /// <summary>Your own folders: Downloads first, then Desktop, Documents, Videos, Pictures and Music.</summary>
        List<string> Mine();
        List<string> Packages();
        bool RemovePackage(string fullName);
    }

    /// <summary>
    /// Finds leftovers and removes the ones you leave ticked. Looks first, shows sizes, and only then deletes. Links are
    /// never followed, files in use are skipped, and your own files only ever go to the Recycle Bin.
    /// </summary>
    public sealed class Cleaner
    {
        static IEnumerable<JunkPlace> Browser(string data, string program) => new[] { "Cache", "Code Cache", "GPUCache" }.Select(c => new JunkPlace(data + "\\*\\" + c, program))
            .Concat(new[] { "ShaderCache", "GrShaderCache" }.Select(c => new JunkPlace(data + "\\" + c, program)));
        static IEnumerable<JunkPlace> Shell(string folder, string program) => new[] { "Cache", "Code Cache", "GPUCache" }.Select(c => new JunkPlace(folder + "\\" + c, program));

        public const string Bin = "bin";
        public static readonly JunkKind[] Kinds =
        {
            new JunkKind { Id = "temp", Title = "Temporary files", Usual = true, Days = TempFiles.Days, Desc = "Left behind by installers and programs. Only files nothing has touched for a week.",
                Places = new[] { new JunkPlace("%LOCALAPPDATA%\\Temp") } },
            new JunkKind { Id = "browsers", Title = "Browser caches", Usual = true, Desc = "Pictures and pages kept to open sites faster. You stay signed in; history, passwords and bookmarks aren't touched.",
                Places = Browser("%LOCALAPPDATA%\\Google\\Chrome\\User Data", "chrome").Concat(Browser("%LOCALAPPDATA%\\Microsoft\\Edge\\User Data", "msedge")).Concat(Browser("%LOCALAPPDATA%\\BraveSoftware\\Brave-Browser\\User Data", "brave"))
                    .Concat(Browser("%LOCALAPPDATA%\\Vivaldi\\User Data", "vivaldi")).Concat(Browser("%LOCALAPPDATA%\\Opera Software\\Opera Stable", "opera")).Concat(Browser("%LOCALAPPDATA%\\Opera Software\\Opera GX Stable", "opera"))
                    .Concat(new[] { new JunkPlace("%LOCALAPPDATA%\\Mozilla\\Firefox\\Profiles\\*\\cache2", "firefox") }).ToArray() },
            new JunkKind { Id = "apps", Title = "App caches", Usual = true, Desc = "The same for Discord, Steam's store pages, Epic and Teams. They fill up again as you use them.",
                Places = Shell("%APPDATA%\\discord", "Discord").Concat(Shell("%LOCALAPPDATA%\\Steam\\htmlcache", "steam")).Concat(Shell("%LOCALAPPDATA%\\Steam\\htmlcache\\*", "steam"))
                    .Concat(Shell("%LOCALAPPDATA%\\EpicGamesLauncher\\Saved\\*", "EpicGamesLauncher")).Concat(Shell("%APPDATA%\\Microsoft\\Teams", "Teams")).ToArray() },
            new JunkKind { Id = "crash", Title = "Crash reports", Usual = true, Desc = "What programs wrote down when they crashed. Only useful to whoever made them.",
                Places = new[] { new JunkPlace("%LOCALAPPDATA%\\CrashDumps"), new JunkPlace("%LOCALAPPDATA%\\Microsoft\\Windows\\WER\\ReportArchive"), new JunkPlace("%LOCALAPPDATA%\\Microsoft\\Windows\\WER\\ReportQueue") } },
            new JunkKind { Id = "drivers", Title = "Old driver installers", Usual = true, Days = 14, Desc = "Graphics drivers unpack themselves before installing and leave that behind. The driver itself stays.",
                Places = new[] { new JunkPlace("%SystemDrive%\\NVIDIA\\DisplayDriver"), new JunkPlace("%SystemDrive%\\AMD\\AMD-Software-Installer"), new JunkPlace("%SystemDrive%\\AMD\\WinSource") } },
            new JunkKind { Id = "shaders", Title = "Shader caches", Desc = "Worth it after a graphics driver update, or when a game flickers. Games stutter a little the first time after, while they build it again.",
                Places = new[] { "%LOCALAPPDATA%\\D3DSCache", "%LOCALAPPDATA%\\NVIDIA\\DXCache", "%LOCALAPPDATA%\\NVIDIA\\GLCache", "%USERPROFILE%\\AppData\\LocalLow\\NVIDIA\\PerDriverVersion\\DXCache", "%LOCALAPPDATA%\\AMD\\DxCache", "%LOCALAPPDATA%\\AMD\\DxcCache",
                    "%LOCALAPPDATA%\\AMD\\GLCache", "%LOCALAPPDATA%\\AMD\\VkCache", "%USERPROFILE%\\AppData\\LocalLow\\Intel\\ShaderCache" }.Select(p => new JunkPlace(p)).ToArray() },
            new JunkKind { Id = Bin, Title = "Recycle Bin", Desc = "Empties it. After that, what was in it is gone for good." },
        };

        public readonly ICleanSystem Sys;
        public Cleaner(ICleanSystem sys) { Sys = sys; }

        // ---------------- leftovers ----------------

        static bool IsLink(string path) => (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;

        /// <summary>The real folders a place stands for. Stops at links, so nothing outside is ever reached.</summary>
        public List<string> Expand(string path)
        {
            var parts = path.Split('\\'); string first = parts[0].Trim('%'), root = Sys.Folder(first); var now = new List<string>();
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) return now; now.Add(first == "SystemDrive" ? root.TrimEnd('\\', '/') + Path.DirectorySeparatorChar : root);
            foreach (var p in parts.Skip(1))
            {
                var next = new List<string>();
                foreach (var d in now)
                    try
                    {
                        if (p == "*") next.AddRange(Directory.GetDirectories(d).Where(x => !IsLink(x)));
                        else { string x = Path.Combine(d, p); if (Directory.Exists(x) && !IsLink(x)) next.Add(x); }
                    }
                    catch { }
                now = next;
            }
            return now;
        }

        /// <summary>Adds up one kind, or deletes it. "busy" gets the programs that have to be closed first.</summary>
        public long Run(JunkKind k, bool delete, DateTime nowUtc, List<string> busy = null)
        {
            if (k.Id == Bin) { long n = Sys.BinBytes(); return !delete ? n : n > 0 && Sys.EmptyBin() ? n : 0; }
            long total = 0; var open = new Dictionary<string, bool>();
            foreach (var p in k.Places)
            {
                if (p.Program != null)
                {
                    if (!open.TryGetValue(p.Program, out bool o)) open[p.Program] = o = Sys.IsRunning(p.Program);
                    if (o && Expand(p.Path).Count > 0) { if (busy != null && !busy.Contains(p.Program)) busy.Add(p.Program); if (delete) continue; }
                }
                foreach (var d in Expand(p.Path)) total += TempFiles.Run(d, delete, nowUtc, k.Days);
            }
            return total;
        }

        // ---------------- your own files ----------------

        public const long Big = 200L << 20, Lying = 10L << 20; public const int OldDays = 60;
        static readonly HashSet<string> SkipFolders = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "steamapps", "SteamLibrary", "My Games", "Saved Games", "node_modules", ".git", "Outlook Files", "WindowsPowerShell", "AppData" };
        static readonly HashSet<string> SkipFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".pst", ".ost", ".vhd", ".vhdx", ".vmdk", ".vdi", ".kdbx", ".lnk", ".url", ".ini" };

        /// <summary>Files from 200 MB, and anything from 10 MB that has been in Downloads for two months. Only looks.</summary>
        public List<BigFile> MyFiles(DateTime nowUtc, int most = 40, Func<bool> stop = null)
        {
            var l = new List<BigFile>(); var clock = Stopwatch.StartNew(); var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase); bool first = true;
            foreach (var root in Sys.Mine())
            {
                bool downloads = first; first = false; if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) continue;
                void Visit(string dir, int deep)
                {
                    if (deep > 12 || clock.ElapsedMilliseconds > 25000 || stop?.Invoke() == true || !seen.Add(dir)) return;
                    FileInfo[] files; DirectoryInfo[] dirs; try { var di = new DirectoryInfo(dir); files = di.GetFiles(); dirs = di.GetDirectories(); } catch { return; }
                    foreach (var f in files)
                        try
                        {
                            // online-only files take no space here, and touching them would download them
                            if ((f.Attributes & (FileAttributes.ReparsePoint | FileAttributes.Offline | FileAttributes.System | (FileAttributes)0x440000)) != 0 || SkipFiles.Contains(f.Extension)) continue;
                            var when = f.LastWriteTimeUtc > f.CreationTimeUtc ? f.LastWriteTimeUtc : f.CreationTimeUtc;
                            if (f.Length >= Big || downloads && f.Length >= Lying && (nowUtc - when).TotalDays >= OldDays) l.Add(new BigFile { Path = f.FullName, Bytes = f.Length, When = when });
                        }
                        catch { }
                    foreach (var d in dirs) try { if ((d.Attributes & (FileAttributes.ReparsePoint | FileAttributes.System)) == 0 && !SkipFolders.Contains(d.Name)) Visit(d.FullName, deep + 1); } catch { }
                }
                Visit(root, 0);
            }
            l = l.OrderByDescending(f => f.Bytes).Take(most).ToList(); MarkCopies(l, stop); return l;
        }

        /// <summary>Two files of the same size are read to be sure. The older one counts as the original.</summary>
        static void MarkCopies(List<BigFile> l, Func<bool> stop)
        {
            long budget = 6L << 30;
            foreach (var g in l.GroupBy(f => f.Bytes).Where(g => g.Count() > 1))
            {
                var byHash = new Dictionary<string, BigFile>();
                foreach (var f in g.OrderBy(x => x.When))
                {
                    if ((budget -= f.Bytes) < 0 || stop?.Invoke() == true) return;
                    string h; try { using (var s = new FileStream(f.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 20)) using (var a = SHA256.Create()) h = Convert.ToBase64String(a.ComputeHash(s)); } catch { continue; }
                    if (byHash.TryGetValue(h, out var o)) f.SameAs = o.Path; else byHash[h] = f;
                }
            }
        }

        public static string Describe(BigFile f, DateTime nowUtc)
        {
            string e = System.IO.Path.GetExtension(f.Path).ToLowerInvariant(), kind;
            switch (e)
            {
                case ".exe": case ".msi": case ".msix": case ".appx": kind = "Installer or program"; break;
                case ".zip": case ".rar": case ".7z": case ".gz": case ".tar": kind = "Packed files"; break;
                case ".iso": case ".img": kind = "Disc image"; break;
                case ".mp4": case ".mkv": case ".mov": case ".avi": case ".webm": kind = "Video"; break;
                default: kind = e.Length > 1 ? e.Substring(1).ToUpperInvariant() + " file" : "File"; break;
            }
            int days = (int)Math.Max(0, (nowUtc - f.When).TotalDays); string age = days < 1 ? "from today" : days < 60 ? days + (days == 1 ? " day old" : " days old") : days < 730 ? days / 30 + " months old" : days / 365 + " years old";
            return kind + ", " + age + ". In " + System.IO.Path.GetFileName(System.IO.Path.GetDirectoryName(f.Path)) + "." + (f.SameAs != null ? " The same as " + System.IO.Path.GetFileName(f.SameAs) + " in " + System.IO.Path.GetFileName(System.IO.Path.GetDirectoryName(f.SameAs)) + "." : "");
        }

        // ---------------- apps that came along ----------------

        static readonly (string name, string title, string desc)[] Extra =
        {
            ("Microsoft.BingNews", "News", "Headlines from Microsoft"), ("Microsoft.BingWeather", "Weather", "The forecast app"), ("Microsoft.BingSearch", "Bing Search", "Web results for Start"), ("Microsoft.BingFinance", "Money", "Stock prices"), ("Microsoft.BingSports", "Sports", "Scores"),
            ("Microsoft.MicrosoftSolitaireCollection", "Solitaire", "Card games with ads"), ("Microsoft.GetHelp", "Get Help", "Microsoft's help chat"), ("Microsoft.Getstarted", "Tips", "Tips about Windows"),
            ("Microsoft.MicrosoftOfficeHub", "Office hub", "Links to Microsoft 365, not Word or Excel themselves"), ("Microsoft.Microsoft3DViewer", "3D Viewer", ""), ("Microsoft.3DBuilder", "3D Builder", ""), ("Microsoft.Print3D", "Print 3D", ""), ("Microsoft.MixedReality.Portal", "Mixed Reality Portal", "For Windows' old VR headsets"),
            ("Microsoft.People", "People", "Address book"), ("Microsoft.SkypeApp", "Skype", "Closed down in 2025"), ("Microsoft.ZuneVideo", "Movies & TV", "Microsoft's video player"), ("Microsoft.WindowsFeedbackHub", "Feedback Hub", "Sends feedback to Microsoft"),
            ("Microsoft.WindowsMaps", "Maps", ""), ("Microsoft.Wallet", "Wallet", ""), ("Microsoft.Messaging", "Messaging", ""), ("Microsoft.OneConnect", "Mobile Plans", ""), ("Microsoft.549981C3F5F10", "Cortana", "Closed down by Microsoft"), ("Microsoft.Copilot", "Copilot", "Microsoft's assistant"),
            ("Microsoft.PowerAutomateDesktop", "Power Automate", "Automates office work"), ("Microsoft.Todos", "To Do", "Task lists"), ("Microsoft.Windows.DevHome", "Dev Home", "For programmers"), ("MicrosoftTeams", "Teams (personal)", "Video calls"), ("MSTeams", "Teams", "Video calls"), ("MicrosoftCorporationII.MicrosoftFamily", "Family", "Parental controls"),
            ("Clipchamp.Clipchamp", "Clipchamp", "Microsoft's video editor"), ("Microsoft.OutlookForWindows", "Outlook (new)", "Mail. Keep it if you read your mail there"), ("microsoft.windowscommunicationsapps", "Mail and Calendar", "Replaced by the new Outlook"),
            ("7EE7776C.LinkedInforWindows", "LinkedIn", ""), ("AmazonVideo.PrimeVideo", "Prime Video", ""), ("Amazon.com.Amazon", "Amazon", ""), ("Disney.37853FC22B2CE", "Disney+", ""), ("4DF9E0F8.Netflix", "Netflix", ""), ("Facebook.Facebook", "Facebook", ""), ("Facebook.InstagramBeta", "Instagram", ""), ("BytedancePte.Ltd.TikTok", "TikTok", ""),
            ("5A894077.McAfeeSecurity", "McAfee", "The Store part of McAfee"), ("AdobeSystemsIncorporated.AdobePhotoshopExpress", "Photoshop Express", ""), ("PandoraMediaInc", "Pandora", ""), ("Flipboard.Flipboard", "Flipboard", ""), ("Duolingo", "Duolingo", ""), ("king.com", "King games", "Candy Crush and friends"), ("A278AB0D", "Gameloft games", "Phone games with ads"),
        };

        /// <summary>The ones on this PC that people often don't want. Windows' own parts, the Store, Xbox and drivers are never in it.</summary>
        public List<StoreApp> StoreApps() => PickApps(Sys.Packages());
        public static List<StoreApp> PickApps(IEnumerable<string> packages)
        {
            var l = new List<StoreApp>();
            foreach (var full in packages)
            {
                var p = full.Split('_'); if (p.Length < 5 || full.IndexOf("split.", StringComparison.OrdinalIgnoreCase) >= 0) continue; string n = p[0];
                foreach (var (name, title, desc) in Extra)
                {
                    bool family = name.IndexOf('.') < 0 || name == "king.com" || name == "BytedancePte.Ltd.TikTok"; // these come under many names
                    if (!(family && name != "MicrosoftTeams" && name != "MSTeams" ? n.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0 : string.Equals(n, name, StringComparison.OrdinalIgnoreCase))) continue;
                    string t = name == "king.com" || name == "A278AB0D" ? Words(n.Substring(n.LastIndexOf('.') + 1)) : title;
                    if (l.All(x => x.FullName != full)) l.Add(new StoreApp { FullName = full, Name = n, Title = t, Desc = desc }); break;
                }
            }
            return l.OrderBy(x => x.Title, StringComparer.OrdinalIgnoreCase).ToList();
        }
        /// <summary>"CandyCrushSaga" as words.</summary>
        static string Words(string s) => System.Text.RegularExpressions.Regex.Replace(s, "(?<=[a-z])(?=[A-Z0-9])", " ");
    }

    /// <summary>The real PC.</summary>
    public sealed unsafe class WindowsClean : ICleanSystem
    {
        public string Folder(string name)
        {
            switch (name)
            {
                case "LOCALAPPDATA": return Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                case "APPDATA": return Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                case "USERPROFILE": return Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                case "SystemDrive": return Path.GetPathRoot(Environment.SystemDirectory);
                default: return null;
            }
        }
        public bool IsRunning(string program) { var l = Process.GetProcessesByName(program); foreach (var p in l) p.Dispose(); return l.Length > 0; }

        [StructLayout(LayoutKind.Sequential)] struct BinInfo { public int Size; public long Bytes, Items; }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHQueryRecycleBinW(string root, ref BinInfo info);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHEmptyRecycleBinW(IntPtr window, string root, uint flags);
        [DllImport("shell32.dll")] static extern int SHGetKnownFolderPath(ref Guid id, uint flags, IntPtr token, out IntPtr path);
        public long BinBytes() { var i = new BinInfo { Size = Marshal.SizeOf(typeof(BinInfo)) }; return SHQueryRecycleBinW(null, ref i) == 0 ? i.Bytes : 0; }
        public bool EmptyBin() => SHEmptyRecycleBinW(IntPtr.Zero, null, 7 /* no question, window or sound: we asked already */) == 0;

        public List<string> Mine()
        {
            var l = new List<string>(); var id = new Guid("374DE290-123F-4565-9164-39C4925E467B"); if (SHGetKnownFolderPath(ref id, 0, IntPtr.Zero, out IntPtr p) == 0) l.Add(Marshal.PtrToStringUni(p)); else l.Add(null); Marshal.FreeCoTaskMem(p);
            foreach (var f in new[] { Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.MyDocuments, Environment.SpecialFolder.MyVideos, Environment.SpecialFolder.MyPictures, Environment.SpecialFolder.MyMusic }) l.Add(Environment.GetFolderPath(f));
            return l;
        }

        public List<string> Packages()
        {
            using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages")) return k?.GetSubKeyNames().ToList() ?? new List<string>();
        }

        /// <summary>For this user only, the same as Uninstall in Start. Call it from a background thread.</summary>
        public bool RemovePackage(string fullName)
        {
            IntPtr o = IntPtr.Zero, m = IntPtr.Zero, op = IntPtr.Zero;
            try
            {
                WinRt.Start(); o = WinRt.Create("Windows.Management.Deployment.PackageManager"); var id = new Guid("9a7d4b65-5e8f-4fc7-a2e5-7f6925cb8b53");
                WinRt.Check(((delegate* unmanaged[Stdcall]<IntPtr, Guid*, IntPtr*, int>)WinRt.Fn(o, 0))(o, &id, &m), "packages");
                op = WinRt.CallText(m, 8, fullName); int e = WinRt.Wait(op, 90000);
                if (e != 0) Program.Log(new InvalidOperationException("removing " + fullName + " 0x" + e.ToString("X8")), quiet: true);
                return !Packages().Contains(fullName);
            }
            catch (Exception ex) { Program.Log(ex, quiet: true); return false; }
            finally { WinRt.Free(ref op); WinRt.Free(ref m); WinRt.Free(ref o); }
        }
    }

    public sealed class PretendClean : ICleanSystem
    {
        public readonly Dictionary<string, string> Folders = new Dictionary<string, string>(); public readonly HashSet<string> Open = new HashSet<string>(); public long InBin; public List<string> Own = new List<string>(), Apps = new List<string>();
        public string Folder(string name) => Folders.TryGetValue(name, out var f) ? f : null;
        public bool IsRunning(string program) => Open.Contains(program);
        public long BinBytes() => InBin;
        public bool EmptyBin() { InBin = 0; return true; }
        public List<string> Mine() => Own;
        public List<string> Packages() => Apps;
        public bool RemovePackage(string fullName) => Apps.Remove(fullName);
    }

    // ================================================================== startup programs

    /// <summary>A program that starts with Windows.</summary>
    public sealed class StartupApp
    {
        public string Name, Command, Program;
        /// <summary>In the Startup folder rather than in the registry.</summary>
        public bool Folder;
        /// <summary>For every user of the PC: only an administrator can switch it, in Task Manager.</summary>
        public bool Shared;
        public bool On;
    }

    /// <summary>The same switches as Task Manager's Startup page.</summary>
    public static class StartupApps
    {
        const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run", Run32 = @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run", Approved = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\";

        /// <summary>Windows keeps 12 bytes per program: an odd first byte means switched off. Nothing there means on.</summary>
        public static bool IsOn(byte[] b) => b == null || b.Length == 0 || (b[0] & 1) == 0;
        public static byte[] Bytes(bool on, DateTime nowUtc) { var b = new byte[12]; b[0] = (byte)(on ? 2 : 3); if (!on) BitConverter.GetBytes(nowUtc.ToFileTimeUtc()).CopyTo(b, 4); return b; }

        /// <summary>The program in a command line: "C:\a b\c.exe" --x, or C:\a\c.exe /x.</summary>
        public static string ProgramOf(string command)
        {
            string c = Environment.ExpandEnvironmentVariables(command ?? "").Trim(); if (c.Length == 0) return "";
            if (c[0] == '"') { int e = c.IndexOf('"', 1); return e > 0 ? c.Substring(1, e - 1) : c.Trim('"'); }
            int x = c.IndexOf(".exe", StringComparison.OrdinalIgnoreCase); return x > 0 ? c.Substring(0, x + 4) : c.Split(' ')[0];
        }

        public static List<StartupApp> Read()
        {
            var l = new List<StartupApp>(); if (!Native.IsWindows) return l;
            void From(RegistryKey root, bool shared, string key = Run, string marks = "Run")
            {
                try
                {
                    using (var k = root.OpenSubKey(key)) using (var a = root.OpenSubKey(Approved + marks))
                        foreach (var n in k?.GetValueNames() ?? new string[0])
                        {
                            string c = k.GetValue(n) as string; if (string.IsNullOrWhiteSpace(c) || n == "Vivid" || n.Length == 0) continue; // not this app itself: that's in Settings
                            l.Add(new StartupApp { Name = n, Command = c, Program = ProgramOf(c), Shared = shared, On = IsOn(a?.GetValue(n) as byte[]) });
                        }
                }
                catch (Exception ex) { Vivid.Program.Log(ex, quiet: true); }
            }
            From(Registry.CurrentUser, false); From(Registry.LocalMachine, true); From(Registry.LocalMachine, true, Run32, "Run32"); // older programs have a list of their own
            void Folder(RegistryKey root, Environment.SpecialFolder where, bool shared)
            {
                try
                {
                    string dir = Environment.GetFolderPath(where); if (dir.Length == 0 || !Directory.Exists(dir)) return;
                    using (var a = root.OpenSubKey(Approved + "StartupFolder"))
                        foreach (var f in Directory.GetFiles(dir))
                        { string n = Path.GetFileName(f); if (n.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue; l.Add(new StartupApp { Name = n, Command = f, Program = f, Folder = true, Shared = shared, On = IsOn(a?.GetValue(n) as byte[]) }); }
                }
                catch (Exception ex) { Vivid.Program.Log(ex, quiet: true); }
            }
            Folder(Registry.CurrentUser, Environment.SpecialFolder.Startup, false); Folder(Registry.LocalMachine, Environment.SpecialFolder.CommonStartup, true);
            return l.OrderByDescending(x => x.On).ThenBy(x => TitleOf(x), StringComparer.OrdinalIgnoreCase).ToList();
        }

        public static bool Set(StartupApp a, bool on)
        {
            if (a.Shared) return false;
            try { using (var k = Registry.CurrentUser.CreateSubKey(Approved + (a.Folder ? "StartupFolder" : "Run"))) k.SetValue(a.Name, Bytes(on, DateTime.UtcNow), RegistryValueKind.Binary); a.On = on; return true; }
            catch (Exception ex) { Vivid.Program.Log(ex, quiet: true); return false; }
        }

        /// <summary>What the program calls itself, or its name in the list.</summary>
        public static string TitleOf(StartupApp a)
        {
            string n = a.Folder ? Path.GetFileNameWithoutExtension(a.Name) : a.Name;
            if (n.StartsWith("MicrosoftEdgeAutoLaunch", StringComparison.OrdinalIgnoreCase)) return "Microsoft Edge";
            if (n.StartsWith("GoogleChromeAutoLaunch", StringComparison.OrdinalIgnoreCase)) return "Google Chrome";
            if (n.StartsWith("electron.app.", StringComparison.OrdinalIgnoreCase)) return n.Substring(13);
            if (n.StartsWith("com.squirrel.", StringComparison.OrdinalIgnoreCase)) return n.Substring(13).Split('.')[0];
            switch (n) { case "SecurityHealth": return "Windows Security"; case "RtkAudUService": return "Realtek sound"; }
            return BoostPage.Pretty(n);
        }
    }
}
