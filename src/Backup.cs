using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace Vivid
{
    public sealed class SafetySettings { /// <summary>Makes a copy by itself once a week.</summary>
        public bool Weekly { get; set; } = true; /// <summary>When the last one was made, in seconds since 1970.</summary>
        public long Last { get; set; } }

    /// <summary>
    /// Everything you set, in one ordinary .zip: settings, history, your own pictures and covers. Restoring checks the file,
    /// keeps a copy of how it was, and swaps the files the next time the app starts, before anything reads them.
    /// </summary>
    public static class Backup
    {
        public sealed class Info { public DateTime Made; public string Version = ""; public int Filters, Crosshairs, Games, Sessions, Pictures; public string Words => string.Join(", ", new[] { N(Filters, "filter"), N(Crosshairs, "crosshair"), N(Games, "game"), N(Sessions, "session"), N(Pictures, "picture") }.Where(x => x != null)); static string N(int n, string w) => n == 0 ? null : n + " " + w + (n == 1 ? "" : "s"); }
        sealed class Note { public string App { get; set; } = "Batware"; public int Format { get; set; } = 1; public string Version { get; set; } public long Made { get; set; } }

        public const int Keep = 5; const long Most = 64L << 20, All = 600L << 20;
        public static string Folder(string root = null) => Path.Combine(root ?? Storage.Folder, "backups");
        static string Waiting(string root) => Path.Combine(root ?? Storage.Folder, "restore");
        static long Unix(DateTime utc) => (long)(utc - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
        /// <summary>The only files a backup may hold, so opening a strange one can't put anything anywhere else.</summary>
        static bool Fits(string n) => n == "settings.json" || n == "history.json" || Regex.IsMatch(n, @"^(images|covers)/[A-Za-z0-9 _\-]{1,80}\.(png|jpg)$");

        public static void Make(string file, string root = null, DateTime? when = null)
        {
            root = root ?? Storage.Folder; string tmp = file + ".part"; Directory.CreateDirectory(Path.GetDirectoryName(file));
            try
            {
                using (var s = File.Create(tmp)) using (var z = new ZipArchive(s, ZipArchiveMode.Create))
                {
                    void Put(string name, byte[] b) { var e = z.CreateEntry(name, CompressionLevel.Optimal); using (var o = e.Open()) o.Write(b, 0, b.Length); }
                    Put("backup.json", Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(new Note { Version = AppInfo.Version, Made = Unix(when ?? DateTime.UtcNow) }))); foreach (var n in new[] { "settings.json", "history.json" }) if (File.Exists(Path.Combine(root, n))) Put(n, File.ReadAllBytes(Path.Combine(root, n)));
                    foreach (var d in new[] { "images", "covers" }) if (Directory.Exists(Path.Combine(root, d))) foreach (var f in new DirectoryInfo(Path.Combine(root, d)).GetFiles()) if (f.Length < Most && Fits(d + "/" + f.Name)) Put(d + "/" + f.Name, File.ReadAllBytes(f.FullName));
                }
                if (File.Exists(file)) File.Delete(file); File.Move(tmp, file);
            }
            finally { try { if (File.Exists(tmp)) File.Delete(tmp); } catch { } }
        }

        static byte[] Bytes(ZipArchiveEntry e) { using (var i = e.Open()) using (var m = new MemoryStream()) { var b = new byte[65536]; int n; while ((n = i.Read(b, 0, b.Length)) > 0) { if (m.Length + n > Most) throw new InvalidDataException("too big"); m.Write(b, 0, n); } return m.ToArray(); } }
        static AppSettings Settings(byte[] b) { var s = new JavaScriptSerializer { MaxJsonLength = 16 << 20 }.Deserialize<AppSettings>(Encoding.UTF8.GetString(b).TrimStart('\uFEFF')); if (s == null) throw new InvalidDataException("no settings"); s.Sanitize(); return s; }

        /// <summary>Only the settings from a backup, or null when it can't be read.</summary>
        public static AppSettings SettingsIn(string file) { try { using (var z = ZipFile.OpenRead(file)) { var e = z.GetEntry("settings.json"); return e == null ? null : Settings(Bytes(e)); } } catch { return null; } }

        /// <summary>What's in a file, or null when it isn't a backup of this app.</summary>
        public static Info Look(string file)
        {
            try
            {
                using (var z = ZipFile.OpenRead(file))
                {
                    var n = z.GetEntry("backup.json"); var e = z.GetEntry("settings.json"); if (n == null || e == null) return null; var note = new JavaScriptSerializer().Deserialize<Note>(Encoding.UTF8.GetString(Bytes(n))); if (note == null || note.App != "Batware" || note.Format > 1) return null; var s = Settings(Bytes(e));
                    var i = new Info { Version = note.Version ?? "", Made = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(Math.Max(0, Math.Min(32503680000, note.Made))), Filters = s.UserProfiles.Count, Crosshairs = s.Crosshair.Library.Count, Games = s.Games.Count, Pictures = z.Entries.Count(x => Fits(x.FullName) && x.FullName.Contains("/")) };
                    var h = z.GetEntry("history.json"); if (h != null) i.Sessions = (new JavaScriptSerializer { MaxJsonLength = 64 << 20 }.Deserialize<List<Session>>(Encoding.UTF8.GetString(Bytes(h)).TrimStart('\uFEFF')) ?? new List<Session>()).Count; return i;
                }
            }
            catch { return null; }
        }

        /// <summary>Unpacks it next to the settings. <see cref="Finish"/> puts it in place at the next start.</summary>
        public static void Prepare(string file, string root = null)
        {
            string to = Waiting(root); if (Directory.Exists(to)) Directory.Delete(to, true); Directory.CreateDirectory(to); long sum = 0;
            using (var z = ZipFile.OpenRead(file)) foreach (var e in z.Entries) { if (!Fits(e.FullName)) continue; var b = Bytes(e); if ((sum += b.Length) > All) throw new InvalidDataException("too big"); if (e.FullName == "settings.json") Settings(b); string p = Path.Combine(to, e.FullName.Replace('/', Path.DirectorySeparatorChar)); Directory.CreateDirectory(Path.GetDirectoryName(p)); File.WriteAllBytes(p, b); }
            if (!File.Exists(Path.Combine(to, "settings.json"))) { Directory.Delete(to, true); throw new InvalidDataException("no settings"); } File.WriteAllText(Path.Combine(to, "ready"), "");
        }

        /// <summary>At the start, before the settings are read. True when a backup was put back.</summary>
        public static bool Finish(string root = null)
        {
            root = root ?? Storage.Folder; string from = Waiting(root); if (!Directory.Exists(from)) return false;
            try
            {
                if (!File.Exists(Path.Combine(from, "ready"))) { Directory.Delete(from, true); return false; }
                Make(Path.Combine(Folder(root), "Before restoring.zip"), root); string now = Path.Combine(root, "settings.json"); var s = Settings(File.ReadAllBytes(Path.Combine(from, "settings.json"))); AppSettings was = null; try { if (File.Exists(now)) was = Settings(File.ReadAllBytes(now)); } catch { }
                KeepThisPc(s, was ?? new AppSettings()); File.WriteAllText(now + ".tmp", Storage.Pretty(new JavaScriptSerializer { MaxJsonLength = 16 << 20 }.Serialize(s)), new UTF8Encoding(false)); if (File.Exists(now)) File.Delete(now); File.Move(now + ".tmp", now);
                string h = Path.Combine(from, "history.json"); if (File.Exists(h)) File.Copy(h, Path.Combine(root, "history.json"), true);
                foreach (var d in new[] { "images", "covers" }) if (Directory.Exists(Path.Combine(from, d))) { Directory.CreateDirectory(Path.Combine(root, d)); foreach (var f in Directory.GetFiles(Path.Combine(from, d))) File.Copy(f, Path.Combine(root, d, Path.GetFileName(f)), true); }
                Directory.Delete(from, true); return true;
            }
            catch (Exception ex) { Program.Log(ex, quiet: true); try { Directory.Delete(from, true); } catch { } return false; }
        }

        /// <summary>
        /// What has to be put back on this PC (its power plan, gamma, Windows settings, volumes) belongs to how it is now,
        /// not to how it was, or on another PC, when the backup was made.
        /// </summary>
        public static void KeepThisPc(AppSettings s, AppSettings now)
        {
            s.Recovery = now.Recovery; s.ScreenChanged = now.ScreenChanged; s.PowerBefore = now.PowerBefore; s.BoostSaved = now.BoostSaved; s.Pins.Owed = now.Pins.Owed; var f = s.Focus; var g = now.Focus; f.ToastsBefore = g.ToastsBefore; f.QuietBefore = g.QuietBefore; f.SpeakerBefore = g.SpeakerBefore; f.SpeakerSet = g.SpeakerSet; f.MicBefore = g.MicBefore; f.MicSet = g.MicSet; f.HdrBefore = g.HdrBefore; s.Sound.Saved = now.Sound.Saved; s.Screen.Good = now.Screen.Good; s.Safety.Last = now.Safety.Last; s.Window = now.Window; s.Welcomed = true;
        }

        /// <summary>The copies made by themselves, newest first.</summary>
        public static List<string> Mine(string root = null) { try { return Directory.GetFiles(Folder(root), "*.zip").OrderByDescending(File.GetLastWriteTimeUtc).ToList(); } catch { return new List<string>(); } }
        public static bool Due(SafetySettings s, DateTime utc) => s.Weekly && (s.Last <= 0 || Unix(utc) - s.Last >= 7 * 86400 || s.Last > Unix(utc) + 86400);

        /// <summary>The weekly one, on another thread.</summary>
        public static void IfDue(AppController c)
        {
            if (!Native.IsWindows || !Due(c.Settings.Safety, DateTime.UtcNow)) return; c.SaveNow(); ThreadPool.QueueUserWorkItem(_ => { try { Weekly(); c.Later(() => { c.Settings.Safety.Last = Unix(DateTime.UtcNow); c.SaveSoon(); }); } catch (Exception ex) { Program.Log(ex, quiet: true); } });
        }
        public static void Weekly(string root = null, DateTime? now = null) { Make(Path.Combine(Folder(root), "Batware " + (now ?? DateTime.Now).ToString("yyyy-MM-dd") + ".zip"), root); foreach (var f in Mine(root).Where(f => Path.GetFileName(f).StartsWith("Batware ", StringComparison.Ordinal)).OrderByDescending(f => Path.GetFileName(f), StringComparer.Ordinal).Skip(Keep)) File.Delete(f); }
    }
}
