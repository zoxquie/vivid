using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Vivid
{
    public sealed class MemoryStick
    {
        public string Slot = "", Bank = "", Part = ""; public long Bytes;
        /// <summary>What it runs at now and what it says it can do, in MT/s. 0: unknown.</summary>
        public int Now, Rated;
    }

    /// <summary>What the PC check looks at. All of it is only read.</summary>
    public sealed class PcFacts
    {
        public List<MemoryStick> Sticks = new List<MemoryStick>();
        public long Memory;
        public double UpHours = -1; public bool RestartWaiting;
        public string Drive = "C:"; public long Free = -1, Size;
        /// <summary>The drive the game is on. Hdd: null when Windows doesn't say.</summary>
        public string Game = "", GameDrive = ""; public bool? GameHdd; public long GameFree = -1;
        public string Card = ""; public DateTime? Driver;
        /// <summary>Hardware GPU scheduling. Null: this Windows or card doesn't offer it.</summary>
        public bool? Scheduling;
        public DisplayRate Screen; public bool PowerSaver;
    }

    public enum FixKind { None, Graphics, Update, Restart, Clean, Driver, Rate, Power, Guide }
    public sealed class Finding
    {
        public string Id, Title, Text, Button = "";
        /// <summary>0 fine, 1 could be better, 2 holds games back.</summary>
        public int Level; public FixKind Fix;
    }

    /// <summary>Things on the PC that hold games back and that no switch can fix by itself: it says what and how.</summary>
    public static class PcCheck
    {
        const long GB = 1L << 30;
        static readonly int[] Speeds = { 2133, 2400, 2666, 2800, 2933, 3000, 3200, 3333, 3400, 3466, 3600, 3733, 3800, 4000, 4133, 4266, 4400, 4600, 4800, 5200, 5600, 6000, 6200, 6400, 6600, 6800, 7000, 7200, 7600, 7800, 8000, 8200, 8400 };

        /// <summary>The speed a memory stick was sold with, out of its part number ("CMK16GX4M2B3200C16", "F5-6000J3038F16G", "KF432C16BB"). 0 when it isn't in there.</summary>
        public static int SpeedIn(string part)
        {
            part = (part ?? "").Trim().ToUpperInvariant();
            foreach (Match m in Regex.Matches(part, @"\d{4}(?=C\d|J\d|CL|\b|-|$)")) { int v = int.Parse(m.Value); if (Speeds.Contains(v)) return v; }
            foreach (Match m in Regex.Matches(part, @"^KF[45](\d\d)C\d|^(?:BL|CT)\d*G(\d\d)C\d|^CT\d*G[45].*?(?:A8|S8)?(\d\d)A?$"))
                foreach (Group g in m.Groups.Cast<Group>().Skip(1)) if (g.Success) { int v = int.Parse(g.Value) * 100; int near = Speeds.OrderBy(x => Math.Abs(x - v)).First(); if (Math.Abs(near - v) <= 70) return near; }
            return 0;
        }

        /// <summary>The channel a stick sits on ("A", "B"), or "" when the board doesn't say.</summary>
        public static string Channel(MemoryStick s)
        {
            var m = Regex.Match(s.Bank + " " + s.Slot, @"CHANNEL\s*[_-]?\s*([A-H0-7])", RegexOptions.IgnoreCase); if (m.Success) return m.Groups[1].Value.ToUpperInvariant();
            m = Regex.Match(s.Slot, @"DIMM[_ -]?([A-H])\d", RegexOptions.IgnoreCase); return m.Success ? m.Groups[1].Value.ToUpperInvariant() : "";
        }

        static string G(long b) => Math.Round(b / (double)GB) + " GB";

        public static List<Finding> Look(PcFacts f, DateTime now)
        {
            var l = new List<Finding>(); void Add(string id, int level, string title, string text, string button = "", FixKind fix = FixKind.None) => l.Add(new Finding { Id = id, Level = level, Title = title, Text = text, Button = button, Fix = fix });

            var s = f.Sticks.Where(x => x.Bytes > 0).ToList();
            if (s.Count > 0)
            {
                int runs = s.Where(x => x.Now > 0).Select(x => x.Now).DefaultIfEmpty(0).Min(), can = s.Select(x => Math.Max(x.Rated, SpeedIn(x.Part))).Min();
                if (runs > 0 && can >= runs + 200) Add("memspeed", 2, "Memory runs slower than it can", "It's at " + runs + " MT/s, and the sticks are sold as " + can + ". Turn on XMP (or EXPO / DOCP) in your PC's BIOS. It's one switch, and often the biggest free win for steady FPS.", "How", FixKind.Guide);
                else if (runs > 0) Add("memspeed", 0, "Memory speed", "Runs at " + runs + " MT/s" + (can > 0 ? ", as fast as it was sold." : "."));
                var ch = s.Select(Channel).ToList();
                if (s.Count == 1) Add("memchannel", 1, "Only one memory stick", "Two matching sticks work side by side, which many games feel right away. Adding the same one again is a cheap upgrade.");
                else if (ch.All(c => c.Length > 0) && ch.Distinct().Count() == 1) Add("memchannel", 2, "Memory sticks in the wrong slots", "Both sit on the same channel, so they can't work side by side. Your motherboard's manual shows the right pair, usually the second and fourth slot.");
                else if (ch.All(c => c.Length > 0)) Add("memchannel", 0, "Memory slots", s.Count + " sticks working side by side.");
            }
            if (f.Memory > 0) { bool little = f.Memory < 15 * GB; Add("memsize", little ? 2 : 0, little ? "Not much memory for today's games" : "Memory size", little ? G(f.Memory) + ". Rust and other big games want 16 GB or more. Close the browser while you play, or add memory." : G(f.Memory) + "."); }

            if (f.Screen != null) Add("hz", f.Screen.CanGoFaster ? 2 : 0, f.Screen.CanGoFaster ? "Screen isn't at its fastest" : "Screen", f.Screen.CanGoFaster ? "It runs at " + f.Screen.Hz + " Hz and can do " + f.Screen.MaxHz + "." : "Runs at " + f.Screen.Hz + " Hz, its fastest.", f.Screen.CanGoFaster ? "Use " + f.Screen.MaxHz + " Hz" : "", f.Screen.CanGoFaster ? FixKind.Rate : FixKind.None);

            if (f.GameHdd == true) Add("gamedrive", 2, f.Game + " is on a hard disk", "Drive " + f.GameDrive + " has spinning parts, so loading is slow and you get hitches when new areas load. Move the game to an SSD: in Steam, Properties, Installed Files, Move install folder.");
            else if (f.GameHdd == false) Add("gamedrive", 0, "Game drive", f.Game + " is on an SSD.");
            void Room(string id, string drive, long free, bool main)
            {
                if (free < 0) return; int lv = free < 10 * GB ? 2 : free < 25 * GB ? 1 : 0;
                Add(id, lv, lv == 0 ? "Room on " + drive : "Drive " + drive + (lv == 2 ? " is nearly full" : " is getting full"), TempFiles.Size(free) + " free." + (lv == 0 ? "" : main ? " Windows and games need room to work with." : " Game updates need space for a second copy. Uninstall a game you don't play anymore."), lv > 0 && main ? "Clean up" : "", lv > 0 && main ? FixKind.Clean : FixKind.None);
            }
            Room("space", f.Drive, f.Free, true); if (f.GameDrive.Length > 0 && !f.GameDrive.Equals(f.Drive, StringComparison.OrdinalIgnoreCase)) Room("gamespace", f.GameDrive, f.GameFree, false);

            if (f.Driver.HasValue)
            {
                double months = (now - f.Driver.Value).TotalDays / 30.4; bool old = months > 8;
                Add("driver", old ? 1 : 0, old ? "Old graphics driver" : "Graphics driver", "From " + f.Driver.Value.ToString("MMMM yyyy", CultureInfo.InvariantCulture) + (f.Card.Length > 0 ? ", for your " + f.Card : "") + "." + (old ? " Newer ones often fix stutters and add speed in new games." : ""), old ? "Get it" : "", old ? FixKind.Driver : FixKind.None);
            }
            if (f.Scheduling == false) Add("hags", 1, "GPU scheduling is off", "The graphics card can plan its own work, which some games run smoother with, and NVIDIA's frame generation needs it. It's a switch in Windows, and takes a restart.", "Open", FixKind.Graphics);
            else if (f.Scheduling == true) Add("hags", 0, "GPU scheduling", "On.");

            if (f.RestartWaiting) Add("restart", 1, "Windows wants to restart", "An update is half done. Until the restart it can keep working in the background.", "Open", FixKind.Update);
            else if (f.UpHours >= 24 * 7) Add("restart", 1, "Windows has been on for " + (int)(f.UpHours / 24) + " days", "Restart, don't shut down: shutting down keeps parts of Windows running. A fresh start clears out what piled up.");
            else if (f.UpHours >= 0) Add("restart", 0, "Last restart", f.UpHours < 48 ? "Not long ago." : (int)(f.UpHours / 24) + " days ago.");
            if (f.PowerSaver) Add("power", 2, "Windows is saving power", "The Power saver plan keeps the processor slow.", "Fix", FixKind.Power);
            return l.OrderByDescending(x => x.Level).ToList();
        }

        // ---------------- memory sticks, from the PC's own description ----------------

        /// <summary>Reads the sticks out of an SMBIOS table: a chain of numbered pieces, each followed by its texts.</summary>
        public static List<MemoryStick> Sticks(byte[] d, int at = 0)
        {
            var l = new List<MemoryStick>();
            while (at + 4 <= d.Length)
            {
                int type = d[at], len = d[at + 1]; if (len < 4 || at + len > d.Length) break; int text = at + len, end = text;
                while (end + 1 < d.Length && (d[end] != 0 || d[end + 1] != 0)) end++; end += 2; int start = at;
                string Text(int off)
                {
                    if (off >= len) return ""; int n = d[start + off]; if (n == 0) return ""; int p = text;
                    for (int i = 1; p < end - 1; i++) { int e = p; while (e < end && e < d.Length && d[e] != 0) e++; if (i == n) return Encoding.ASCII.GetString(d, p, e - p).Trim(); p = e + 1; }
                    return "";
                }
                int W(int off) => off + 1 < len ? d[start + off] | d[start + off + 1] << 8 : 0;
                if (type == 17 && len >= 0x15)
                {
                    long size = W(0x0C); long bytes = size == 0 || size == 0xFFFF ? 0 : size == 0x7FFF && len >= 0x20 ? (long)(BitConverter.ToUInt32(d, at + 0x1C) & 0x7FFFFFFF) << 20 : (size & 0x8000) != 0 ? (size & 0x7FFF) << 10 : size << 20;
                    int rated = W(0x15), now = W(0x20); if (rated == 0xFFFF) rated = 0; if (now == 0xFFFF) now = 0;
                    if (bytes > 0) l.Add(new MemoryStick { Bytes = bytes, Slot = Text(0x10), Bank = Text(0x11), Part = Text(0x1A), Rated = rated, Now = now > 0 ? now : rated });
                }
                if (type == 127) break; at = end;
            }
            return l;
        }

        [DllImport("kernel32.dll")] static extern uint GetSystemFirmwareTable(uint provider, uint id, byte[] buffer, uint size);
        [DllImport("kernel32.dll")] static extern ulong GetTickCount64();
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateFileW(string name, uint access, uint share, IntPtr security, uint how, uint flags, IntPtr template);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll")] static extern bool DeviceIoControl(IntPtr h, uint code, byte[] input, int inSize, byte[] output, int outSize, out int got, IntPtr overlapped);

        /// <summary>True: a hard disk. False: an SSD. Null: it doesn't say (USB, network, a virtual one).</summary>
        static bool? Spins(string drive)
        {
            var h = CreateFileW(@"\\.\" + drive.TrimEnd('\\'), 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero); if (h == new IntPtr(-1)) return null;
            try { var q = new byte[12]; q[0] = 7; var o = new byte[12]; return DeviceIoControl(h, 0x2D1400, q, 12, o, 12, out int got, IntPtr.Zero) && got >= 9 ? o[8] != 0 : (bool?)null; } finally { CloseHandle(h); }
        }

        /// <summary>Asks Windows. Takes a moment: call it from a background thread.</summary>
        public static PcFacts Read(IBoostSystem sys, string gamePath, string gameName)
        {
            var f = new PcFacts(); void Try(Action a) { try { a(); } catch (Exception ex) { Program.Log(ex, quiet: true); } }
            Try(() => { uint n = GetSystemFirmwareTable(0x52534D42, 0, null, 0); if (n > 8) { var b = new byte[n]; GetSystemFirmwareTable(0x52534D42, 0, b, n); f.Sticks = Sticks(b, 8); } });
            var m = new SystemMeter(); m.Read(); f.Memory = f.Sticks.Count > 0 ? f.Sticks.Sum(x => x.Bytes) : (long)m.MemoryTotal;
            Try(() => { m.ReadDisk(); f.Drive = m.Drive; f.Free = m.DiskTotal > 0 ? m.DiskFree : -1; f.Size = m.DiskTotal; });
            Try(() => f.UpHours = GetTickCount64() / 3600000.0);
            Try(() => { using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired")) f.RestartWaiting = k != null; });
            Try(() => { using (var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\GraphicsDrivers")) if (k?.GetValue("HwSchMode") is int v) f.Scheduling = v == 2; });
            Try(() => ReadCard(f));
            Try(() => f.Screen = sys.Displays().FirstOrDefault());
            Try(() => f.PowerSaver = !sys.OnBattery && sys.PowerPlan == Booster.PowerSaver);
            if (!string.IsNullOrEmpty(gamePath)) Try(() =>
            {
                string root = Path.GetPathRoot(gamePath); if (root.Length != 3) return; f.Game = gameName; f.GameDrive = root.TrimEnd('\\'); f.GameHdd = Spins(f.GameDrive); f.GameFree = new DriveInfo(root).AvailableFreeSpace;
            });
            return f;
        }

        static void ReadCard(PcFacts f)
        {
            using (var c = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}"))
                foreach (var n in c?.GetSubKeyNames().Where(x => x.Length == 4) ?? new string[0])
                    try
                    {
                        using (var k = c.OpenSubKey(n))
                        {
                            string id = k?.GetValue("MatchingDeviceId") as string ?? "", name = k?.GetValue("DriverDesc") as string ?? "", date = k?.GetValue("DriverDate") as string ?? ""; if (!id.StartsWith("PCI\\", StringComparison.OrdinalIgnoreCase)) continue;
                            bool big = Regex.IsMatch(id, "VEN_(10DE|1002)", RegexOptions.IgnoreCase); if (f.Card.Length > 0 && !big) continue; // the real card before the one inside the processor
                            f.Card = name; f.Driver = DateTime.TryParseExact(date, "M-d-yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : (DateTime?)null; if (big) return;
                        }
                    }
                    catch (System.Security.SecurityException) { }
        }

        /// <summary>Where the maker of this card keeps its drivers.</summary>
        public static string DriverPage(string card) => card.IndexOf("NVIDIA", StringComparison.OrdinalIgnoreCase) >= 0 ? "https://www.nvidia.com/en-us/drivers/" : card.IndexOf("Intel", StringComparison.OrdinalIgnoreCase) >= 0 ? "https://www.intel.com/content/www/us/en/support/detect.html" : "https://www.amd.com/en/support/download/drivers.html";
    }
}
