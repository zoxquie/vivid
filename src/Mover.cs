using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Vivid
{
    /// <summary>
    /// The app had another name before 4.0. Updating swaps the exe inside the old folder, so the first start after
    /// that fetches this version's own installer and lets it move everything: folder, shortcuts, the entry in
    /// Settings > Apps. Settings aren't touched. If anything goes wrong the app simply runs on from the old folder
    /// and tries again next time.
    /// </summary>
    public static class Mover
    {
        const string Root = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\";
        public const string OldKey = Root + "FjordVision", NewKey = Root + "Batware", SetupName = "Batware-Setup.exe";
        static string SetupPath => Path.Combine(Path.GetTempPath(), SetupName);
        static System.Windows.Forms.Timer timer; static int busy;

        static string Here => Path.GetDirectoryName(Path.GetFullPath(Application.ExecutablePath)).TrimEnd('\\');
        /// <summary>This exe was put here by the installer that wrote this key.</summary>
        static bool From(string key)
        {
            try { using (var k = Registry.CurrentUser.OpenSubKey(key)) return k?.GetValue("InstallLocation") is string d && d.Length > 0 && string.Equals(Path.GetFullPath(d).TrimEnd('\\'), Here, StringComparison.OrdinalIgnoreCase); }
            catch { return false; }
        }

        /// <summary>Keeps the version in Settings > Apps current after the updater swapped in a new exe.</summary>
        public static void SyncVersion()
        {
            foreach (var key in new[] { NewKey, OldKey })
                try { if (From(key)) using (var k = Registry.CurrentUser.OpenSubKey(key, true)) if (k.GetValue("DisplayVersion") as string != AppInfo.Version) k.SetValue("DisplayVersion", AppInfo.Version); }
                catch { }
        }

        public static void Start(AppController ctl)
        {
            if (!Native.IsWindows) return;
            if (!From(OldKey)) { try { if (From(NewKey) && File.Exists(SetupPath)) File.Delete(SetupPath); } catch { } return; }
            var ui = SynchronizationContext.Current;
            timer = new System.Windows.Forms.Timer { Interval = 4000 };
            timer.Tick += (s, e) =>
            {
                timer.Interval = 60000;
                if (ctl.Runs.Running.Length > 0 || Ui.Form == null || Ui.Form.DialogOpen) return; // never in the middle of a game
                if (Interlocked.Exchange(ref busy, 1) == 1) return;
                timer.Stop();
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    try { Fetch(); ui.Post(x => Go(ctl), null); }
                    catch (Exception ex) { Program.Log(ex, quiet: true); }
                    finally { busy = 0; }
                });
            };
            timer.Start();
        }

        static void Go(AppController ctl)
        {
            if (ctl.Runs.Running.Length > 0) { timer.Start(); return; }
            ctl.SaveNow(); bool open = Ui.Form != null && Ui.Form.Visible;
            try { Process.Start(new ProcessStartInfo(SetupPath, "/S /MOVED=" + (open ? "open" : "tray")) { UseShellExecute = false }); }
            catch (Exception ex) { Program.Log(ex, quiet: true); }
        }

        static void Fetch()
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var rel = Updater.Fetch("https://api.github.com/repos/" + AppInfo.Repo + "/releases/tags/v" + AppInfo.Version);
            var a = ((ArrayList)rel["assets"]).Cast<Dictionary<string, object>>().FirstOrDefault(x => (string)x["name"] == SetupName) ?? throw new InvalidDataException("no installer in this release");
            using (var wc = new WebClient()) { wc.Headers[HttpRequestHeader.UserAgent] = "Batware/" + AppInfo.Version; wc.DownloadFile((string)a["browser_download_url"], SetupPath); }
            if (new FileInfo(SetupPath).Length != Convert.ToInt64(a["size"])) throw new InvalidDataException("the installer didn't arrive complete");
            if (a.TryGetValue("digest", out var d) && d is string want && want.StartsWith("sha256:", StringComparison.Ordinal))
                using (var sha = SHA256.Create()) using (var f = File.OpenRead(SetupPath))
                    if (!string.Equals(BitConverter.ToString(sha.ComputeHash(f)).Replace("-", ""), want.Substring(7), StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("the installer isn't the one from the release");
        }
    }
}
