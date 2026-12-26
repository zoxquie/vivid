using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace Vivid
{
    public sealed class DriveSettings { public bool Tell { get; set; } = true; /// <summary>What you were told about, so it's said once.</summary>
        public List<string> Told { get; set; } = new List<string>(); public long Looked { get; set; } public void Sanitize() => Told = (Told ?? new List<string>()).Where(t => !string.IsNullOrEmpty(t)).Take(40).ToList(); }

    /// <summary>What a drive says about itself. -1 or null: it doesn't say.</summary>
    public sealed class DriveFacts
    {
        public int Number; public string Model = "", Kind = "", Letters = ""; public long Bytes; public bool Nvme, Removable;
        /// <summary>Percent of its rated life that's used. Can go over 100.</summary>
        public int Used = -1; public int Temp = -1, Spare = -1, SpareLeast = -1; public long Hours = -1, Written = -1, Errors = -1, Cuts = -1;
        /// <summary>Hard disks and SATA SSDs: sectors moved elsewhere, waiting to be, or lost.</summary>
        public long Moved = -1, Waiting = -1, Lost = -1; public bool? Predicts; public int Warning;
        public bool Talks => Nvme && Used >= 0 || Predicts != null || Hours >= 0;

        /// <summary>The health page of an NVMe drive: 512 bytes, laid out by the standard.</summary>
        public void ReadNvme(byte[] b, int at)
        {
            long Big(int o) { ulong v = BitConverter.ToUInt64(b, at + o); return v > long.MaxValue ? long.MaxValue : (long)v; } Nvme = true; Warning = b[at]; int k = BitConverter.ToUInt16(b, at + 1); Temp = k > 200 && k < 420 ? k - 273 : -1; Spare = b[at + 3]; SpareLeast = b[at + 4]; Used = b[at + 5];
            long units = Big(48); Written = units > long.MaxValue / 512000 ? -1 : units * 512000; Hours = Big(128); Cuts = Big(144); Errors = Big(160);
        }
        /// <summary>The older table hard disks and SATA SSDs keep: 30 lines of 12 bytes. Makers differ, so only numbers that mean the same everywhere are used.</summary>
        public void ReadTable(byte[] b, int at)
        {
            int life = -1, rank = 99; for (int i = 0; i < 30 && at + 2 + i * 12 + 12 <= b.Length; i++)
            {
                int o = at + 2 + i * 12, id = b[o], now = b[o + 3]; if (id == 0) continue; long raw = BitConverter.ToUInt32(b, o + 5) | (long)BitConverter.ToUInt16(b, o + 9) << 32, low = raw & 0xFFFFFFFF;
                switch (id) { case 5: Moved = low; break; case 9: Hours = low < 200000 ? low : low & 0xFFFF; break; case 194: Temp = (int)(raw & 0xFF) is int t && t > 0 && t < 100 ? t : Temp; break; case 190: if (Temp < 0 && (raw & 0xFF) > 0 && (raw & 0xFF) < 100) Temp = (int)(raw & 0xFF); break; case 197: Waiting = low; break; case 198: Lost = low; break; }
                int r = Array.IndexOf(new[] { 231, 202, 233, 177, 173 }, id); if (r >= 0 && r < rank && now > 0 && now <= 100) { rank = r; life = now; }
            }
            if (life > 0 && Kind != "Hard disk") Used = 100 - life;
        }
    }

    public sealed class DriveWord { /// <summary>0 fine, 1 keep an eye on it, 2 save your files, 3 it doesn't say.</summary>
        public int Level; public string Title = "", Text = ""; }

    /// <summary>Asks Windows how the drives are doing. Nothing on them is read or changed.</summary>
    public static class DriveHealth
    {
        public static DriveWord Judge(DriveFacts d)
        {
            DriveWord W(int l, string t, string x) => new DriveWord { Level = l, Title = t, Text = x }; string save = "Copy what you can't lose to another drive or the cloud today, then replace it.";
            if (d.Predicts == true) return W(2, "It says it's about to fail", save); if (d.Nvme && (d.Warning & 0x08) != 0) return W(2, "It stopped taking new files", "The drive has switched itself to read-only. " + save); if (d.Nvme && (d.Warning & 0x04) != 0) return W(2, "It isn't reliable anymore", "The drive reports too many errors. " + save); if (d.Nvme && ((d.Warning & 0x01) != 0 || d.Spare >= 0 && d.SpareLeast > 0 && d.Spare < d.SpareLeast)) return W(2, "Its reserve is used up", "It has almost no spare parts left to replace worn ones. " + save);
            if (d.Lost >= 10 || d.Waiting >= 10 || d.Moved >= 100) return W(2, "Parts of it can't be read", N(Math.Max(d.Lost, Math.Max(d.Waiting, d.Moved))) + " spots went bad. That usually gets worse. " + save); if (d.Used >= 100) return W(1, "Past its rated life", "It can go on for a long time, but don't keep the only copy of anything on it.");
            if (d.Lost > 0 || d.Waiting > 0 || d.Moved > 0) return W(1, "A few bad spots", N(Math.Max(d.Lost, Math.Max(d.Waiting, d.Moved))) + " so far. Fine if it stays there. Keep a copy of what matters and look again in a week."); if (d.Nvme && d.Errors > 0) return W(1, "It had read errors", N(d.Errors) + (d.Errors == 1 ? " time" : " times") + " data couldn't be read back. Keep a copy of what matters.");
            if (d.Used >= 90) return W(1, "Nearing the end of its rated life", "Not urgent. Plan for a new one, and keep a copy of what matters."); if (d.Temp >= (d.Kind == "Hard disk" ? 58 : 78)) return W(1, "It runs hot", d.Temp + "°C right now. It slows itself down when it's too hot. Give it some air, or a heatsink."); if (!d.Talks) return W(3, "It doesn't say", d.Removable ? "USB drives usually don't pass this on." : "Windows gets no health report from this one.");
            return W(0, "Healthy", d.Used >= 0 ? d.Used <= 1 ? "Practically like new." : d.Used + "% of its rated life used." : "No bad spots, no warnings.");
        }
        static string N(long v) => v.ToString("N0", CultureInfo.InvariantCulture);

        /// <summary>"1 TB", "465 GB": the way it's written on the box.</summary>
        public static string Size(long b) => b >= 950e9 ? (b / 1e12).ToString(b % 1e12 < 5e10 ? "0" : "0.#", CultureInfo.InvariantCulture) + " TB" : Math.Round(b / 1e9) + " GB";
        public static string Age(long hours) => hours < 48 ? hours + " hours" : hours < 24 * 60 ? hours / 24 + " days" : hours < 24 * 365 * 2 ? Math.Round(hours / 730.0) + " months" : (hours / 8766.0).ToString("0.#", CultureInfo.InvariantCulture) + " years";

        // ---------------- asking Windows ----------------

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateFileW(string name, uint access, uint share, IntPtr security, uint how, uint flags, IntPtr template); [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll")] static extern bool DeviceIoControl(IntPtr h, uint code, byte[] input, int inSize, byte[] output, int outSize, out int got, IntPtr overlapped);
        /// <summary>Opened without any right to read or write: enough to ask questions, and no administrator needed.</summary>
        static IntPtr Open(string name) => CreateFileW(name, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
        static string Text(byte[] b, int at) { if (at <= 0 || at >= b.Length) return ""; int e = at; while (e < b.Length && b[e] != 0) e++; return System.Text.RegularExpressions.Regex.Replace(Encoding.ASCII.GetString(b, at, e - at), @"\s+", " ").Trim(); }

        public static List<DriveFacts> Read()
        {
            var l = new List<DriveFacts>(); if (!Native.IsWindows) return l; var letters = new Dictionary<int, List<string>>();
            foreach (var d in DriveInfo.GetDrives()) { try { if (d.DriveType != DriveType.Fixed && d.DriveType != DriveType.Removable) continue; } catch { continue; } var h = Open(@"\\.\" + d.Name.TrimEnd('\\')); if (h == new IntPtr(-1)) continue; try { var o = new byte[12]; if (DeviceIoControl(h, 0x2D1080, null, 0, o, 12, out int got, IntPtr.Zero) && got >= 8) { int n = BitConverter.ToInt32(o, 4); if (!letters.TryGetValue(n, out var x)) letters[n] = x = new List<string>(); x.Add(d.Name.TrimEnd('\\')); } } finally { CloseHandle(h); } }
            for (int i = 0; i < 24; i++) { var h = Open(@"\\.\PhysicalDrive" + i); if (h == new IntPtr(-1)) continue; try { var f = One(h, i); if (f == null) continue; if (letters.TryGetValue(i, out var x)) f.Letters = string.Join(" ", x); l.Add(f); } catch (Exception ex) { Program.Log(ex, quiet: true); } finally { CloseHandle(h); } }
            return l;
        }

        static DriveFacts One(IntPtr h, int n)
        {
            var q = new byte[12]; var o = new byte[1024]; if (!DeviceIoControl(h, 0x2D1400, q, 12, o, o.Length, out int got, IntPtr.Zero) || got < 36) return null; int bus = BitConverter.ToInt32(o, 28); string maker = Text(o, BitConverter.ToInt32(o, 12)), model = Text(o, BitConverter.ToInt32(o, 16));
            var f = new DriveFacts { Number = n, Removable = o[10] != 0 || bus == 7, Model = maker.Length > 0 && !maker.Equals("NVMe", StringComparison.OrdinalIgnoreCase) && !model.StartsWith(maker, StringComparison.OrdinalIgnoreCase) ? maker + " " + model : model }; if (f.Model.Length == 0) f.Model = "Drive " + n;
            var geo = new byte[64]; if (DeviceIoControl(h, 0x700A0, null, 0, geo, geo.Length, out got, IntPtr.Zero) && got >= 32) f.Bytes = BitConverter.ToInt64(geo, 24); if (f.Bytes <= 0) return null; // an empty card reader
            q[0] = 7; var sp = new byte[12]; bool? spins = DeviceIoControl(h, 0x2D1400, q, 12, sp, 12, out got, IntPtr.Zero) && got >= 9 ? sp[8] != 0 : (bool?)null; f.Kind = bus == 17 ? "NVMe SSD" : f.Removable ? "USB drive" : spins == true ? "Hard disk" : spins == false ? "SSD" : "Drive";
            if (bus == 17) foreach (int prop in new[] { 50, 49 }) if (Nvme(h, f, prop)) break;
            if (!f.Nvme) { var p = new byte[516]; if (DeviceIoControl(h, 0x2D1100, null, 0, p, p.Length, out got, IntPtr.Zero) && got >= 4) { f.Predicts = BitConverter.ToInt32(p, 0) != 0; if (got >= 370 && p.Skip(6).Take(48).Any(x => x != 0)) f.ReadTable(p, 4); } }
            return f;
        }
        static bool Nvme(IntPtr h, DriveFacts f, int property)
        {
            var b = new byte[8 + 40 + 512]; void P(int at, int v) => BitConverter.GetBytes(v).CopyTo(b, at); P(0, property); P(4, 0); P(8, 3 /* NVMe */); P(12, 2 /* a log page */); P(16, 2 /* health */); P(20, 0); P(24, 40); P(28, 512); var o = new byte[b.Length];
            if (!DeviceIoControl(h, 0x2D1400, b, b.Length, o, o.Length, out int got, IntPtr.Zero) || got < 48) return false; int at = 8 + BitConverter.ToInt32(o, 24); if (BitConverter.ToInt32(o, 28) < 512 || at < 48 || at + 512 > o.Length || o.Skip(at).Take(200).All(x => x == 0)) return false; f.ReadNvme(o, at); return true;
        }

        // ---------------- once a day ----------------

        /// <summary>Looks at the drives now and then and says something when one gets worse. Never during a game.</summary>
        public static void Daily(AppController c)
        {
            var s = c.Settings.Drives; long now = CrashDoctor.Unix(DateTime.Now); if (!Native.IsWindows || !s.Tell || c.Runs.Running.Length > 0 || now - s.Looked < 20 * 3600 && now >= s.Looked) return; s.Looked = now;
            ThreadPool.QueueUserWorkItem(_ => { List<DriveFacts> l; try { l = Read(); } catch (Exception ex) { Program.Log(ex, quiet: true); return; } c.Later(() => { var bad = News(s, l); c.SaveSoon(); if (bad == null) return; var w = Judge(bad); string where = bad.Letters.Length > 0 ? bad.Letters : bad.Model; c.ShowOsd("Drive " + where + ": " + w.Title.ToLowerInvariant(), "see Drive health in " + AppInfo.Name, w.Level == 2 ? Theme.Red : Theme.Amber, -1, 12000); if (System.Windows.Forms.Form.ActiveForm is MainForm) c.RaiseToast("Drive " + where + ": " + w.Title); }); });
        }
        /// <summary>The worst drive you haven't been told about yet, at this level.</summary>
        public static DriveFacts News(DriveSettings s, List<DriveFacts> l)
        {
            DriveFacts r = null; int top = 0; foreach (var d in l) { int v = Judge(d).Level; string key = d.Model + "|" + d.Bytes + "|"; if (v == 0) { s.Told.RemoveAll(t => t.StartsWith(key, StringComparison.Ordinal)); continue; } if (v == 3 || d.Temp >= 58 && Judge(d).Title == "It runs hot" || s.Told.Contains(key + v) || s.Told.Contains(key + 2)) continue; s.Told.Add(key + v); if (v > top) { top = v; r = d; } } return r;
        }
    }

    public sealed class DrivesPage : FlowPage
    {
        static List<DriveFacts> list; static DateTime at; static bool looking, demo; public DrivesPage() { Title = "Drive health"; Subtitle = "Drives wear out. This tells you before one does, while your files are still fine."; }
        public static void Demo(List<DriveFacts> l) { list = l; demo = true; }
        void Look(bool now = false) { if (demo || looking || !Native.IsWindows || !now && list != null && (DateTime.UtcNow - at).TotalSeconds < 60) return; looking = true; BoostPage.Work(() => { List<DriveFacts> l = null; try { l = DriveHealth.Read(); } catch (Exception ex) { Program.Log(ex, quiet: true); } return () => { looking = false; at = DateTime.UtcNow; list = l ?? list ?? new List<DriveFacts>(); if (Ui.Form.Current == PageId.Drives) Rebuild(); }; }); }
        static Color ColorOf(int level) => level == 0 ? Theme.Green : level == 1 ? Theme.Amber : level == 2 ? Theme.Red : Theme.TextMuted;

        sealed class Head : Widget
        {
            readonly Button go; public Head(DrivesPage p) { go = Add(new Button { TextFn = () => looking ? "Looking…" : "Look again", Style = BtnStyle.Secondary, EnabledWhen = () => !looking, OnClick = () => p.Look(true) }); } public void Layout(RectangleF r) { Bounds = r; go.Bounds = new RectangleF(r.Right - 24 * S - 120 * S, r.Y + 34 * S, 120 * S, 42 * S); }
            protected override void PaintSelf(Graphics g)
            {
                var r = Bounds; Theme.Card(g, r, 20); var w = (list ?? new List<DriveFacts>()).Select(DriveHealth.Judge).Where(x => x.Level < 3).ToList(); int top = w.Count == 0 ? 3 : w.Max(x => x.Level); string t = list == null ? "Asking your drives…" : top == 0 ? w.Count == 1 ? "Your drive is healthy" : "All drives are healthy" : top == 1 ? "One to keep an eye on" : top == 2 ? "Save your files now" : "Your drives don't say", d = list == null ? "" : top == 0 ? "Nothing to do. " + AppInfo.Name + " looks again every day." : top == 1 ? "Not urgent. It's marked below." : top == 2 ? "One of them is failing. It's marked in red below." : "Windows gets no health report from them.";
                float s = 46 * S; var o = new RectangleF(r.X + 26 * S, r.Y + (r.Height - s) / 2, s, s); var c = ColorOf(top); using (var b = new SolidBrush(Theme.WithAlpha(c, 40))) g.FillEllipse(b, o); (top == 0 ? (Icons.Drawer)Icons.Check : top == 3 ? Icons.Info : Icons.Shield)(g, RectangleF.Inflate(o, -13 * S, -13 * S), c); float x = o.Right + 18 * S, tw = go.Bounds.X - x - 16 * S; Theme.Txt(g, t, Theme.F(21, semibold: true), top == 3 ? Theme.Text : c, new RectangleF(x, r.Y + 24 * S, tw, 30 * S)); Theme.Txt(g, d, Theme.F(13.5f), Theme.TextMuted, new RectangleF(x, r.Y + 57 * S, tw, 22 * S));
            }
        }

        /// <summary>How much of the life is left, as a bar, and the numbers under it.</summary>
        sealed class Life : Row
        {
            readonly DriveFacts d; readonly List<(string n, string v)> facts = new List<(string, string)>(); public Life(DriveFacts d)
            {
                this.d = d; Name = "Life left"; void F(string n, bool ok, Func<string> v) { if (ok) facts.Add((n, v())); } F("Temperature", d.Temp > 0, () => d.Temp + "°C"); F("Switched on for", d.Hours >= 0, () => DriveHealth.Age(d.Hours)); F("Written so far", d.Written > 0, () => DriveHealth.Size(d.Written)); F("Bad spots", d.Moved >= 0 || d.Waiting >= 0, () => Math.Max(d.Moved, Math.Max(d.Waiting, d.Lost)).ToString("N0", CultureInfo.InvariantCulture)); F("Reserve", d.Nvme && d.Spare >= 0, () => d.Spare + "%"); F("Lost power suddenly", d.Cuts >= 0, () => d.Cuts.ToString("N0", CultureInfo.InvariantCulture) + (d.Cuts == 1 ? " time" : " times")); H = (d.Used >= 0 ? 54 : 6) + (facts.Count + 1) / 2 * 48 + 8;
            }
            public override void Layout(RectangleF r) => Bounds = r;
            protected override void PaintSelf(Graphics g)
            {
                var r = Bounds; float y = r.Y + 6 * S; if (d.Used >= 0) { int left = Math.Max(0, 100 - d.Used); Theme.Txt(g, "Life left", Theme.F(13), Theme.TextMuted, new RectangleF(r.X, y, r.Width, 20 * S)); Theme.Txt(g, left + "%", Theme.F(14, semibold: true), Theme.Text, new RectangleF(r.X, y, r.Width, 20 * S), Theme.H.Right); var b = new RectangleF(r.X, y + 27 * S, r.Width, 8 * S); Theme.FillRound(g, b, 4 * S, Theme.White(20)); if (left > 0) Theme.FillRound(g, new RectangleF(b.X, b.Y, Math.Max(b.Height, b.Width * left / 100f), b.Height), 4 * S, left <= 10 ? Theme.Amber : Theme.Green); y += 48 * S; }
                for (int i = 0; i < facts.Count; i++) { float x = r.X + (i % 2) * r.Width / 2, fy = y + i / 2 * 48 * S; Theme.Txt(g, facts[i].v, Theme.F(15, semibold: true), Theme.Text, new RectangleF(x, fy + 3 * S, r.Width / 2 - 8 * S, 21 * S)); Theme.Txt(g, facts[i].n, Theme.F(12), Theme.TextMuted, new RectangleF(x, fy + 24 * S, r.Width / 2 - 8 * S, 18 * S)); }
            }
        }

        protected override void BuildCards()
        {
            Look(); var head = new Head(this); SetTop(head, w => 110 * S, head.Layout); int i = 0;
            foreach (var d in (list ?? new List<DriveFacts>()).OrderByDescending(d => DriveHealth.Judge(d).Level % 3)) { var w = DriveHealth.Judge(d); var c = Card(i++ % 2, (d.Letters.Length > 0 ? d.Letters + "  ·  " : "") + d.Kind + "  ·  " + DriveHealth.Size(d.Bytes), d.Model, Icons.Chip, ColorOf(w.Level)); c.AddRow(new ControlRow(w.Title, () => w.Text, new Label(), 1, 1)); if (d.Used >= 0 || d.Hours >= 0 || d.Temp > 0) c.AddRow(new Life(d)); if (w.Level == 2) c.AddRow(new ControlRow("Windows' backup", () => "Copies your files to another drive or OneDrive.", new Button { Text = "Open", Style = BtnStyle.Primary, OnClick = () => BoostPage.OpenSettings("ms-settings:backup") }, 90, 36)); }
            var o = Card(i % 2, "Options", "Keeping watch", Icons.Bell, Theme.Blue); o.AddRow(SwitchRow("Tell me when one gets worse", () => "A message, once, when a drive starts to fail. It looks once a day.", () => Ctl.Settings.Drives.Tell, v => { Ctl.Settings.Drives.Tell = v; Ctl.SaveSoon(); })); o.FooterNote = () => "The drives report this themselves. Nothing on them is read or changed. A drive can also die without a warning, so keep a second copy of what matters.";
        }
    }
}
