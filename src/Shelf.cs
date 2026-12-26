using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace Vivid
{
    public sealed class ShelfSettings
    {
        /// <summary>0: last played, 1: most played, 2: by name.</summary>
        public int Sort { get; set; }
        /// <summary>0 small, 1 normal, 2 big covers.</summary>
        public int Size { get; set; } = 1;
        /// <summary>Keys of games you don't want to see.</summary>
        public List<string> Hidden { get; set; } = new List<string>();
        /// <summary>What you said about a game, by key: 1 want to play, 2 playing, 3 finished, 4 dropped.</summary>
        public Dictionary<string, int> Marks { get; set; } = new Dictionary<string, int>();
        /// <summary>Only games with this mark; 0 for all.</summary>
        public int Only { get; set; }
        public static readonly string[] MarkNames = { "No mark", "Want to play", "Playing", "Finished", "Dropped" };
        public int MarkOf(string key) => Marks.TryGetValue(key, out int m) ? m : 0;
        public void Sanitize() { Only = Math.Max(0, Math.Min(4, Only)); Marks = (Marks ?? new Dictionary<string, int>()).Where(m => m.Key.Length > 0 && m.Key.Length < 400 && m.Value > 0 && m.Value < 5).Take(3000).ToDictionary(m => m.Key, m => m.Value); Sort = Math.Max(0, Math.Min(2, Sort)); Size = Math.Max(0, Math.Min(2, Size)); Hidden = (Hidden ?? new List<string>()).Where(h => !string.IsNullOrEmpty(h) && h.Length < 400).Distinct().Take(2000).ToList(); }
    }

    /// <summary>How long you played something and when last, from Steam's own notes on this PC.</summary>
    public struct PlayTime { public int Minutes; public DateTime Last; }

    public static class SteamNotes
    {
        /// <summary>Playtime by game number out of localconfig.vdf. Anything that isn't laid out as expected is skipped.</summary>
        public static Dictionary<string, PlayTime> Read(string text)
        {
            var all = new Dictionary<string, PlayTime>(); var path = new List<string>(); string key = null; int i = 0; text = text ?? "";
            while (i < text.Length)
            {
                char c = text[i];
                if (c == '{') { path.Add(key ?? ""); key = null; i++; }
                else if (c == '}') { if (path.Count > 0) path.RemoveAt(path.Count - 1); key = null; i++; }
                else if (c == '"')
                {
                    int e = ++i; while (e < text.Length && text[e] != '"') e += text[e] == '\\' ? 2 : 1; e = Math.Min(e, text.Length);
                    string s = text.Substring(i, e - i); i = e + 1; if (key == null) { key = s; continue; }
                    int n = path.Count; // …/Steam/apps/<number>/LastPlayed
                    if (n >= 3 && path[n - 2].Equals("apps", StringComparison.OrdinalIgnoreCase) && path[n - 3].Equals("steam", StringComparison.OrdinalIgnoreCase) && path[n - 1].Length > 0 && path[n - 1].All(char.IsDigit) && long.TryParse(s, out long v) && v > 0)
                    {
                        all.TryGetValue(path[n - 1], out var t);
                        if (key.Equals("LastPlayed", StringComparison.OrdinalIgnoreCase) && v > 1000000000 && v < 4000000000) t.Last = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(v);
                        else if (key.Equals("Playtime", StringComparison.OrdinalIgnoreCase)) t.Minutes = (int)Math.Min(v, 60 * 24 * 365 * 30);
                        if (t.Minutes > 0 || t.Last != default) all[path[n - 1]] = t;
                    }
                    key = null;
                }
                else i++;
            }
            return all;
        }

        /// <summary>The notes of whoever used Steam last on this PC.</summary>
        public static Dictionary<string, PlayTime> Of(string steam)
        {
            try
            {
                var f = new DirectoryInfo(Path.Combine(steam, "userdata")).GetDirectories().Select(d => new FileInfo(Path.Combine(d.FullName, "config", "localconfig.vdf"))).Where(x => x.Exists).OrderByDescending(x => x.LastWriteTimeUtc).FirstOrDefault();
                return f == null || f.Length > 64 << 20 ? new Dictionary<string, PlayTime>() : Read(File.ReadAllText(f.FullName, Encoding.UTF8));
            }
            catch { return new Dictionary<string, PlayTime>(); }
        }

        /// <summary>A picture Steam already keeps on this PC for a game, or null. It moved around over the years, so each place is tried.</summary>
        public static string Picture(string steam, string id, params string[] names)
        {
            try
            {
                string all = Path.Combine(steam, "appcache", "librarycache"), own = Path.Combine(all, id);
                foreach (var n in names)
                {
                    string a = Path.Combine(all, id + "_" + n), b = Path.Combine(own, n); if (File.Exists(b)) return b; if (File.Exists(a)) return a;
                    if (Directory.Exists(own)) foreach (var d in Directory.GetDirectories(own)) { string c = Path.Combine(d, n); if (File.Exists(c)) return c; }
                }
            }
            catch { }
            return null;
        }
        public static readonly string[] CoverNames = { "library_600x900.jpg", "library_600x900_2x.jpg", "library_capsule.jpg", "library_header.jpg", "header.jpg" }, WideNames = { "library_hero.jpg", "library_hero_2x.jpg" };
    }

    /// <summary>One game in the library, with everything that's known about it.</summary>
    public sealed class ShelfGame
    {
        public FoundGame Game; public string Key = "", Cover, Wide; public int Minutes; public DateTime Last;

        public static string KeyOf(FoundGame g) => (g.Launch.Length > 0 ? g.Launch : g.Program.Length > 0 ? "run:" + g.Program : "name:" + g.Name).ToLowerInvariant();
        static string SteamId(string launch) => launch.StartsWith("steam://rungameid/", StringComparison.Ordinal) ? launch.Substring(18) : null;

        /// <summary>Puts the installed games next to Steam's notes and the sessions noted here. The bigger playtime counts: Steam also knows the years before this app.</summary>
        public static List<ShelfGame> Make(IEnumerable<FoundGame> found, string steam, Dictionary<string, PlayTime> notes, IEnumerable<Session> sessions)
        {
            var mine = sessions.GroupBy(s => s.Game, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => (seconds: g.Sum(s => (long)s.Seconds), last: g.Max(s => s.Start + s.Seconds)), StringComparer.OrdinalIgnoreCase); var l = new List<ShelfGame>();
            foreach (var g in found)
            {
                var x = new ShelfGame { Game = g, Key = KeyOf(g) }; string id = SteamId(g.Launch);
                if (id != null) { if (notes.TryGetValue(id, out var t)) { x.Minutes = t.Minutes; x.Last = t.Last; } if (!string.IsNullOrEmpty(steam)) { x.Cover = SteamNotes.Picture(steam, id, SteamNotes.CoverNames); x.Wide = SteamNotes.Picture(steam, id, SteamNotes.WideNames); } }
                if (g.Program.Length > 0 && mine.TryGetValue(g.Program, out var m)) { x.Minutes = Math.Max(x.Minutes, (int)(m.seconds / 60)); var e = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(m.last); if (e > x.Last) x.Last = e; }
                string own = Covers.OwnFile(x.Key); if (File.Exists(own)) x.Cover = own;
                l.Add(x);
            }
            return l;
        }

        public static List<ShelfGame> Sorted(IEnumerable<ShelfGame> l, int by) => (by == 2 ? l.OrderBy(g => 0) : by == 1 ? l.OrderByDescending(g => (double)g.Minutes) : l.OrderByDescending(g => (double)g.Last.Ticks)).ThenBy(g => g.Game.Name, StringComparer.CurrentCultureIgnoreCase).ToList();

        /// <summary>"412 h", "35 min", "" when it was never noted.</summary>
        public static string Played(int minutes) => minutes <= 0 ? "" : minutes < 60 ? minutes + " min" : minutes < 600 ? (minutes / 60.0).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " h" : (minutes / 60).ToString("N0", System.Globalization.CultureInfo.InvariantCulture) + " h";
        /// <summary>"today", "3 days ago", "Mar 2025".</summary>
        public static string Since(DateTime utc, DateTime now)
        {
            if (utc == default) return ""; var a = Native.IsWindows ? utc.ToLocalTime() : utc; var b = Native.IsWindows ? now.ToLocalTime() : now; int d = (int)(b.Date - a.Date).TotalDays;
            return d <= 0 ? "today" : d == 1 ? "yesterday" : d < 14 ? d + " days ago" : d < 60 ? d / 7 + " weeks ago" : a.ToString("MMM yyyy", System.Globalization.CultureInfo.InvariantCulture);
        }
    }

    /// <summary>Cover pictures at the size they're shown. Read and scaled on another thread, and let go when the page closes.</summary>
    public static class Covers
    {
        static readonly Dictionary<string, Bitmap> ready = new Dictionary<string, Bitmap>(); static readonly HashSet<string> asked = new HashSet<string>(); static readonly Queue<(string id, Func<Bitmap> make, SynchronizationContext ui, int round)> line = new Queue<(string, Func<Bitmap>, SynchronizationContext, int)>(); static bool working; static int round;

        /// <summary>The app's font, noted by the page: drawing happens on another thread.</summary>
        public static string Family = "Segoe UI";
        public static string Folder => Path.Combine(Storage.Folder, "covers");
        public static string OwnFile(string key) { using (var h = SHA1.Create()) return Path.Combine(Folder, BitConverter.ToString(h.ComputeHash(Encoding.UTF8.GetBytes(key))).Replace("-", "").Substring(0, 20).ToLowerInvariant() + ".jpg"); }
        public static void SetOwn(string key, string picture)
        {
            Directory.CreateDirectory(Folder);
            using (var b = Open(picture)) { float k = Math.Min(1, Math.Min(1200f / b.Width, 1200f / b.Height)); using (var s = new Bitmap(Math.Max(1, (int)(b.Width * k)), Math.Max(1, (int)(b.Height * k)))) { using (var g = Graphics.FromImage(s)) { g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.DrawImage(b, 0, 0, s.Width, s.Height); } s.Save(OwnFile(key), System.Drawing.Imaging.ImageFormat.Jpeg); } }
        }

        /// <summary>A copy in memory, so the file isn't held.</summary>
        static Bitmap Open(string file) { var bytes = File.ReadAllBytes(file); using (var m = new MemoryStream(bytes)) using (var i = Image.FromStream(m)) return new Bitmap(i); }

        /// <summary>The finished picture, or null while it's being made.</summary>
        public static Bitmap Get(string id, Func<Bitmap> make)
        {
            if (ready.TryGetValue(id, out var b)) return b; if (!asked.Add(id)) return null;
            lock (line) { line.Enqueue((id, make, SynchronizationContext.Current, round)); if (working) return null; working = true; }
            ThreadPool.QueueUserWorkItem(_ =>
            {
                while (true)
                {
                    (string id, Func<Bitmap> make, SynchronizationContext ui, int round) job; lock (line) { if (line.Count == 0) { working = false; return; } job = line.Dequeue(); }
                    if (job.round != Volatile.Read(ref round)) continue; Bitmap made = null; try { made = job.make(); } catch (Exception ex) { Program.Log(ex, quiet: true); }
                    void Put() { if (job.round != round || made == null) { made?.Dispose(); return; } ready[job.id] = made; Ui.Invalidate(); }
                    if (job.ui != null) job.ui.Post(o => Put(), null); else Put();
                }
            });
            return null;
        }
        public static bool Idle { get { lock (line) return !working; } }
        public static void Unload() { round++; foreach (var b in ready.Values) b.Dispose(); ready.Clear(); asked.Clear(); lock (line) line.Clear(); }

        /// <summary>A cover with round corners. Wide pictures are fitted in front of a dark, blown-up copy of themselves.</summary>
        public static Bitmap Tile(ShelfGame x, int w, int h, float radius)
        {
            Bitmap src = null; try { if (x.Cover != null) src = Open(x.Cover); } catch { }
            using (src)
            {
                var face = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                using (var full = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppPArgb))
                {
                    using (var g = Graphics.FromImage(full))
                    {
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.Half; g.SmoothingMode = SmoothingMode.AntiAlias; var all = new RectangleF(0, 0, w, h);
                        if (src == null) Drawn(g, x, w, h);
                        else if (src.Width > src.Height * 1.05f) { using (var s = Small(src, w, h)) Scene.DrawCover(g, s, all); using (var b = new SolidBrush(Color.FromArgb(110, 0, 0, 0))) g.FillRectangle(b, all); float fh = w * src.Height / (float)src.Width; g.DrawImage(src, new RectangleF(0, (h - fh) / 2, w, fh)); }
                        else Scene.DrawCover(g, src, all);
                    }
                    using (var g = Graphics.FromImage(face)) { g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.Half; using (var t = new TextureBrush(full)) Theme.FillRound(g, new RectangleF(0, 0, w, h), radius, t); }
                }
                return face;
            }
        }

        /// <summary>The wide picture for the top of the page: Steam's banner, or a soft version of the cover.</summary>
        public static Bitmap Banner(ShelfGame x, int w, int h)
        {
            Bitmap src = null; bool soft = false; try { if (x.Wide != null) src = Open(x.Wide); } catch { } if (src == null) { soft = true; if (x.Cover != null) try { src = Open(x.Cover); } catch { } } if (src == null) { var plain = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppPArgb); double hue = HueOf(x.Key); using (var g = Graphics.FromImage(plain)) using (var icon = IconOf(x.Game.Path)) { if (icon != null && Hue(icon, out double from)) hue = from; using (var br = new LinearGradientBrush(new RectangleF(-1, -1, w + 2, h + 2), Theme.HueColor((hue + 28) % 360, .75, .20), Theme.HueColor(hue, .62, .55), 12f)) g.FillRectangle(br, 0, 0, w, h); g.SmoothingMode = SmoothingMode.AntiAlias; using (var p = new Pen(Color.FromArgb(18, 255, 255, 255), h * .02f)) for (int i = 0; i < 6; i++) { float d = h * (.8f + i * .7f); g.DrawEllipse(p, w * .92f - d / 2, h * .1f - d / 2, d, d); } } return plain; }
            using (src) { var b = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppPArgb); using (var g = Graphics.FromImage(b)) { g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.Half; if (soft) using (var s = Small(src, w, h)) Scene.DrawCover(g, s, new RectangleF(0, 0, w, h)); else Scene.DrawCover(g, src, new RectangleF(0, 0, w, h), .5f, .35f); } return b; }
        }
        /// <summary>So small that scaling it up again looks blurred.</summary>
        static Bitmap Small(Bitmap src, int w, int h) { var s = new Bitmap(Math.Max(4, 18 * w / Math.Max(w, h)), Math.Max(4, 18 * h / Math.Max(w, h))); using (var g = Graphics.FromImage(s)) { g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.Half; Scene.DrawCover(g, src, new RectangleF(0, 0, s.Width, s.Height)); } return s; }

        /// <summary>For games without a picture: their icon and name on colors taken from the icon.</summary>
        static void Drawn(Graphics g, ShelfGame x, int w, int h)
        {
            using (var icon = IconOf(x.Game.Path))
            {
                double hue = HueOf(x.Key); if (icon != null && Hue(icon, out double from)) hue = from;
                Color a = Theme.HueColor(hue, .62, .62), b = Theme.HueColor((hue + 28) % 360, .75, .20); using (var br = new LinearGradientBrush(new RectangleF(-1, -1, w + 2, h + 2), a, b, 65f)) g.FillRectangle(br, 0, 0, w, h);
                using (var p = new Pen(Color.FromArgb(22, 255, 255, 255), w * .012f)) for (int i = 0; i < 5; i++) { float d = w * (.55f + i * .38f); g.DrawEllipse(p, w * .92f - d / 2, h * .06f - d / 2, d, d); }
                float s = w * .46f; var at = new RectangleF((w - s) / 2, h * .24f, s, s);
                if (icon != null) g.DrawImage(icon, at); else using (var f = new Font(Family, s * .72f, FontStyle.Bold, GraphicsUnit.Pixel)) using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center }) using (var t = new SolidBrush(Color.FromArgb(235, 255, 255, 255))) g.DrawString(x.Game.Name.Substring(0, 1).ToUpperInvariant(), f, t, at, sf);
                using (var f = new Font(Family, Math.Max(10, w * .092f), FontStyle.Bold, GraphicsUnit.Pixel)) using (var sf = new StringFormat { Alignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisWord }) using (var t = new SolidBrush(Color.FromArgb(240, 255, 255, 255))) g.DrawString(x.Game.Name, f, t, new RectangleF(w * .08f, h * .64f, w * .84f, h * .30f), sf);
            }
        }

        /// <summary>A color for a name: always the same one, and far from the next name's.</summary>
        static double HueOf(string key) { uint h = 2166136261; foreach (char c in key) h = unchecked((h ^ c) * 16777619); return (h >> 7) % 3600 / 10.0; }

        /// <summary>The strongest color in a picture. False when it's grey.</summary>
        static bool Hue(Bitmap b, out double hue)
        {
            double x = 0, y = 0, sum = 0; hue = 0; int step = Math.Max(1, b.Width / 24);
            for (int j = 0; j < b.Height; j += step) for (int i = 0; i < b.Width; i += step) { var c = b.GetPixel(i, j); double s = c.GetSaturation() * (1 - Math.Abs(c.GetBrightness() * 2 - 1)) * c.A / 255.0, a = c.GetHue() * Math.PI / 180; x += Math.Cos(a) * s; y += Math.Sin(a) * s; sum += c.A / 255.0; }
            if (sum < 1 || Math.Sqrt(x * x + y * y) / sum < .05) return false; hue = (Math.Atan2(y, x) * 180 / Math.PI + 360) % 360; return true;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int PrivateExtractIconsW(string file, int index, int w, int h, out IntPtr icon, out int id, int count, int flags);
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
        static Bitmap IconOf(string exe)
        {
            if (!Native.IsWindows || string.IsNullOrEmpty(exe) || !File.Exists(exe)) return null; IntPtr h = IntPtr.Zero;
            try { if (PrivateExtractIconsW(exe, 0, 256, 256, out h, out _, 1, 0) < 1 || h == IntPtr.Zero) return null; using (var i = Icon.FromHandle(h)) return i.ToBitmap(); } catch { return null; } finally { if (h != IntPtr.Zero) DestroyIcon(h); }
        }
    }
}
