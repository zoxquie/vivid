using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Vivid
{
    /// <summary>A crosshair in "My crosshairs": one you made, or a built-in you saved.</summary>
    public sealed class SavedSight
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        /// <summary>The design, in <see cref="Sight.Pack"/> form.</summary>
        public string Data { get; set; } = "";
        /// <summary>The built-in it was saved from, or empty for one you made.</summary>
        public string PresetId { get; set; } = "";
        public bool Made { get; set; }
        public long Created { get; set; }
        public long Updated { get; set; }

        [ScriptIgnore] public Sight Sight => Sight.Unpack(Data);
    }

    public sealed class CrosshairSettings
    {
        public bool On { get; set; }
        public bool OnlyInGame { get; set; }
        /// <summary>What's picked: its design, name and where it came from (a built-in's or saved one's id). Empty until you pick one.</summary>
        public string Data { get; set; } = "";
        public string Name { get; set; } = "";
        public string From { get; set; } = "";
        public bool Picked { get; set; }

        public double Size { get; set; } = 1;
        public int X { get; set; }
        public int Y { get; set; }
        /// <summary>Monitor name, or empty for the main one.</summary>
        public string Monitor { get; set; } = "";

        public Hotkey ToggleKey { get; set; } = new Hotkey(Keys.X, Native.MOD_CONTROL | Native.MOD_ALT);
        public Hotkey NextKey { get; set; } = new Hotkey(Keys.N, Native.MOD_CONTROL | Native.MOD_ALT);
        public Hotkey PrevKey { get; set; } = new Hotkey(Keys.B, Native.MOD_CONTROL | Native.MOD_ALT);

        public List<SavedSight> Library { get; set; } = new List<SavedSight>();
        /// <summary>The designer's unfinished work.</summary>
        public string Draft { get; set; } = "";
        public string DraftName { get; set; } = "";
        public string DraftOf { get; set; } = "";
        /// <summary>Fjord Sight's crosshairs have been brought over.</summary>
        public bool Imported { get; set; }

        public void Sanitize()
        {
            Data = Data ?? ""; Name = Sight.CleanName(Name); From = From ?? ""; Monitor = Monitor ?? "";
            Draft = Draft ?? ""; DraftName = Sight.CleanName(DraftName); DraftOf = DraftOf ?? "";
            Size = double.IsNaN(Size) ? 1 : Math.Max(0.5, Math.Min(4, Size));
            X = Math.Max(-2000, Math.Min(2000, X)); Y = Math.Max(-2000, Math.Min(2000, Y));
            ToggleKey = ToggleKey ?? new Hotkey(); NextKey = NextKey ?? new Hotkey(); PrevKey = PrevKey ?? new Hotkey();
            Library = (Library ?? new List<SavedSight>()).Where(s => s != null && !string.IsNullOrEmpty(s.Id)).GroupBy(s => s.Id).Select(g => g.First()).ToList();
            foreach (var s in Library) { s.Name = Sight.CleanName(s.Name); if (s.Name.Length == 0) s.Name = "Untitled"; s.Data = s.Data ?? ""; s.PresetId = s.PresetId ?? ""; }
        }
    }

    /// <summary>
    /// The crosshair itself: a small click-through window over the middle of the screen. It's a window of ours on top,
    /// like any other; it doesn't touch the game. Animations are drawn once ahead of time and then just played.
    /// </summary>
    public sealed class SightOverlay : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)]
        struct BITMAPINFO { public int Size, Width, Height; public short Planes, BitCount; public int Compression, SizeImage, XPpm, YPpm, ClrUsed, ClrImportant, Colors; }
        [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc, ref BITMAPINFO bi, uint usage, out IntPtr bits, IntPtr section, uint offset);

        LayeredWindow win;
        IntPtr[] pictures = { };
        double period;
        int size, shown = -1, x, y;
        string key = "";
        volatile int job;
        readonly System.Windows.Forms.Timer timer;
        readonly Stopwatch clock = new Stopwatch();
        Rectangle screen; int offX, offY;

        public SightOverlay()
        {
            timer = new System.Windows.Forms.Timer { Interval = 15 };
            timer.Tick += (s, e) => Draw();
        }

        public bool Visible => win != null && !win.IsDisposed && win.Visible;

        /// <summary>Top-left corner that puts a picture this size in the middle of the screen.</summary>
        public static Point Place(Rectangle screen, int size, int dx, int dy) =>
            new Point(screen.X + (int)Math.Floor((screen.Width - size) / 2.0) + dx, screen.Y + (int)Math.Floor((screen.Height - size) / 2.0) + dy);

        public void Show(Sight sight, double zoom, Rectangle screen, int dx, int dy)
        {
            if (!Native.IsWindows) return;
            this.screen = screen; offX = dx; offY = dy;
            string k = sight.Pack() + "|" + zoom.ToString("R", CultureInfo.InvariantCulture);
            if (k == key) { if (pictures.Length > 0) { Move(); Present(); } return; } // the same one: just move it
            key = k;
            int id = ++job;
            var c = sight.Clone();
            if (c.Anim == SightAnim.None) { Use(SightDraw.Prepare(c, zoom)); return; }
            var ui = SynchronizationContext.Current;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                SightFrames f = null;
                try { f = SightDraw.Prepare(c, zoom, () => job != id); } catch (Exception ex) { Program.Log(ex, quiet: true); }
                if (f == null) return;
                ui.Post(o => { if (job == id) Use(f); else f.Dispose(); }, null);
            });
        }

        void Use(SightFrames f)
        {
            using (f)
            {
                var old = pictures;
                pictures = f.Frames.Select(ToHandle).ToArray();
                size = f.Size; period = f.Period; shown = -1;
                foreach (var h in old) Native.DeleteObject(h);
            }
            clock.Restart();
            Move();
            Present();
        }

        void Move() { var p = Place(screen, size, offX, offY); if (p.X != x || p.Y != y) shown = -1; x = p.X; y = p.Y; }

        void Present()
        {
            if (win == null || win.IsDisposed) win = new LayeredWindow { Text = AppInfo.Name + " crosshair", Camera = OffCamera.Kind.Cross };
            if (!win.Visible) { win.Bounds = new Rectangle(x, y, size, size); win.Show(); shown = -1; }
            // the first window a program shows can come up minimized, depending on how it was started
            if (win.WindowState != FormWindowState.Normal || Native.IsIconic(win.Handle)) { Native.ShowWindow(win.Handle, Native.SW_SHOWNOACTIVATE); shown = -1; }
            Draw();
            win.KeepOnTop();
            timer.Enabled = pictures.Length > 1;
        }

        void Draw()
        {
            if (pictures.Length == 0 || !Visible) return;
            int i = pictures.Length == 1 ? 0 : (int)(clock.Elapsed.TotalMilliseconds % period / period * pictures.Length) % pictures.Length;
            if (i == shown) return;
            shown = i;
            win.SetHandle(pictures[i], size, size, x, y);
        }

        static IntPtr ToHandle(Bitmap b)
        {
            var px = new Pixels(b);
            var bi = new BITMAPINFO { Size = 40, Width = px.W, Height = -px.H, Planes = 1, BitCount = 32 };
            var h = CreateDIBSection(IntPtr.Zero, ref bi, 0, out IntPtr bits, IntPtr.Zero, 0);
            if (h != IntPtr.Zero) Marshal.Copy(px.D, 0, bits, px.D.Length);
            return h;
        }

        public void Hide()
        {
            job++;
            timer.Stop();
            if (Visible) win.Hide();
            // nothing on screen: give the pictures back too
            foreach (var h in pictures) Native.DeleteObject(h);
            pictures = new IntPtr[0];
            key = "";
        }

        /// <summary>Games like to put themselves on top too.</summary>
        public void KeepOnTop() { if (Visible) win.KeepOnTop(); }

        public void Dispose()
        {
            Hide();
            timer.Dispose();
            if (win != null && !win.IsDisposed) win.Close();
        }
    }

    /// <summary>Your crosshairs and the one on screen.</summary>
    public sealed class Crosshairs : IDisposable
    {
        readonly AppController ctl;
        readonly SightOverlay overlay = new SightOverlay();
        Sight live; // the designer's edits while they're shown on screen

        public Crosshairs(AppController c) { ctl = c; }

        public CrosshairSettings S => ctl.Settings.Crosshair;
        /// <summary>Raised when "My crosshairs" changes.</summary>
        public event Action LibraryChanged;

        public Sight Current => S.Picked ? Sight.Unpack(S.Data) : null;

        /// <summary>The design behind a built-in's or a saved crosshair's id.</summary>
        public Sight ById(string id) => string.IsNullOrEmpty(id) ? null : Find(id)?.Sight ?? SightCatalog.Find(id)?.Sight;
        public string NameById(string id) => Find(id)?.Name ?? SightCatalog.Find(id)?.Name ?? "Removed crosshair";
        /// <summary>What belongs on screen: the game's own crosshair if it has one, otherwise yours.</summary>
        Sight Showing => live ?? (ctl.Runs?.Crosshair is string g && g.Length > 0 ? (g == "off" ? null : g == "mine" ? Current : ById(g) ?? Mine) : Mine);
        /// <summary>The name of the one on screen.</summary>
        public string ShownName => ctl.Runs?.Crosshair is string g && g.Length > 0 && g != "off" && g != "mine" ? NameById(g) : S.Name;
        Sight Mine => S.On && S.Picked && (!S.OnlyInGame || ctl.GameInFront) ? Current : null;
        /// <summary>The design last put on screen, or empty for none.</summary>
        public string Shown { get; private set; } = "";
        public bool OnScreen => live != null || (ctl.Runs?.Crosshair is string g && g.Length > 0 ? g != "off" : S.On && S.Picked && (!S.OnlyInGame || ctl.GameInFront));

        static long Now => (long)(DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalMilliseconds;
        static string NewId() => "c" + Guid.NewGuid().ToString("N").Substring(0, 12);

        /// <summary>Puts what should be on screen on screen.</summary>
        public void Sync()
        {
            var s = OnScreen ? Showing : null;
            Shown = s?.Pack() ?? "";
            if (s == null) { overlay.Hide(); return; }
            try { overlay.Show(s, S.Size, area = Area, S.X, S.Y); }
            catch (Exception ex) { Program.Log(ex, quiet: true); }
        }

        /// <summary>Every now and then: back on top, and along with the game's window if it moved.</summary>
        public void KeepOnTop() { if (overlay.Visible && live == null && Area != area) Sync(); overlay.KeepOnTop(); }

        Rectangle area;
        /// <summary>The screen you picked. Otherwise the game's own picture, also in a window or on another screen, and the main screen without a game.</summary>
        Rectangle Area
        {
            get
            {
                var pick = S.Monitor.Length > 0 ? Screen.AllScreens.FirstOrDefault(s => s.DeviceName == S.Monitor) : null; if (pick != null) return pick.Bounds; if (!ctl.GameInFront || !Native.IsWindows) return Screen.PrimaryScreen.Bounds;
                var w = GameWatch.Inside(ctl.Games.FrontWindow); return w.Width >= 480 && w.Height >= 360 ? w : Screen.FromHandle(ctl.Games.FrontWindow).Bounds;
            }
        }

        void Changed() { Sync(); ctl.SaveSoon(); ctl.RaiseChanged(); }

        /// <summary>Picks a crosshair and turns it on.</summary>
        public void Use(Sight s, string name, string from, bool turnOn = true)
        {
            if (ctl.Runs.OwnCrosshair && turnOn && ById(from) != null) { ctl.Runs.CrosshairPick = from; ctl.Runs.CrosshairOff = false; Changed(); return; } // the game in front has its own: this one is for it, until it closes
            bool first = !S.Picked;
            S.Data = s.Pack(); S.Name = Sight.CleanName(name); S.From = from ?? ""; S.Picked = true;
            if (turnOn) S.On = true;
            if (ctl.Runs.Running.Length > 0) ctl.Runs.CrosshairHeld = true; // your pick wins until the game closes
            if (first) ctl.RegisterHotkeys(); // its keys are only taken once there's a crosshair to use them on
            Changed();
        }

        public void SetOn(bool on)
        {
            if (ctl.Runs.OwnCrosshair)
            {
                ctl.Runs.CrosshairOff = !on; bool none = on && ctl.Runs.Crosshair == "off"; // this game is set to have none: then it's yours
                if (!none || S.Picked) { if (none) ctl.Runs.CrosshairPick = "mine"; Changed(); return; }
            }
            if (on && !S.Picked) { var p = SightCatalog.All.FirstOrDefault(); if (p != null) { Use(p.Sight, p.Name, p.Id); return; } }
            S.On = on; ctl.Runs.CrosshairOff = !on && ctl.Runs.Running.Length > 0;
            Changed();
        }

        public void Set(Action<CrosshairSettings> change) { change(S); Changed(); }

        public void ShowLive(Sight s) { live = s; Sync(); }

        // ---------------- my crosshairs ----------------

        public IEnumerable<SavedSight> Made => S.Library.Where(x => x.Made).OrderByDescending(x => x.Updated);
        public IEnumerable<SavedSight> Saved => S.Library.Where(x => !x.Made).OrderByDescending(x => x.Created);
        public SavedSight Find(string id) => string.IsNullOrEmpty(id) ? null : S.Library.FirstOrDefault(x => x.Id == id);
        public bool IsSaved(string presetId) => S.Library.Any(x => !x.Made && x.PresetId == presetId);

        void LibraryEdited() { ctl.SaveSoon(); LibraryChanged?.Invoke(); ctl.RaiseChanged(); }

        public void ToggleSaved(SightPreset p)
        {
            if (S.Library.RemoveAll(x => !x.Made && x.PresetId == p.Id) == 0)
                S.Library.Add(new SavedSight { Id = NewId(), Name = p.Name, Data = p.Data, PresetId = p.Id, Created = Now, Updated = Now });
            LibraryEdited();
        }

        public SavedSight AddMade(Sight s, string name)
        {
            name = Sight.CleanName(name);
            var it = new SavedSight { Id = NewId(), Name = name.Length == 0 ? "My crosshair" : name, Data = s.Pack(), Made = true, Created = Now, Updated = Now };
            S.Library.Add(it);
            LibraryEdited();
            return it;
        }

        public void Update(SavedSight it, Sight s, string name)
        {
            it.Data = s.Pack(); it.Updated = Now;
            name = Sight.CleanName(name);
            if (name.Length > 0) it.Name = name;
            if (S.From == it.Id) { S.Data = it.Data; S.Name = it.Name; Sync(); } // it's the one on screen: keep up with it
            LibraryEdited();
        }

        public void Delete(SavedSight it) { S.Library.Remove(it); LibraryEdited(); }

        /// <summary>What next and previous go through: yours if you have any, otherwise the hand-made built-ins.</summary>
        public List<(string id, string name, Sight sight)> Lineup()
        {
            var mine = Made.Concat(Saved).Select(x => (x.Id, x.Name, x.Sight)).ToList();
            return mine.Count > 0 ? mine : SightCatalog.Handmade.Select(p => (p.Id, p.Name, p.Sight)).ToList();
        }

        public string Step(int by)
        {
            var l = Lineup();
            if (l.Count == 0) return "";
            string at = ctl.Runs.OwnCrosshair && ById(ctl.Runs.Crosshair) != null ? ctl.Runs.Crosshair : S.From; int i = l.FindIndex(x => x.id == at);
            if (i < 0 && at.Length > 0) i = l.FindIndex(x => Find(x.id)?.PresetId == at);
            var n = l[i < 0 ? 0 : ((i + by) % l.Count + l.Count) % l.Count];
            Use(n.sight, n.name, n.id);
            return n.name;
        }

        /// <summary>Adds crosshairs from share codes, a Fjord Sight backup or its library file. Returns how many.</summary>
        public int Import(string text)
        {
            var found = Parse(text);
            foreach (var f in found) { if (S.Library.Any(x => x.Id == f.Id)) f.Id = NewId(); }
            var add = found.Where(f => !S.Library.Any(x => x.Made == f.Made && x.Data == f.Data && x.Name == f.Name)).ToList();
            S.Library.AddRange(add);
            if (add.Count > 0) LibraryEdited();
            return add.Count;
        }

        public static List<SavedSight> Parse(string text)
        {
            var list = new List<SavedSight>();
            text = (text ?? "").Trim();
            if (text.StartsWith("[", StringComparison.Ordinal) || text.StartsWith("{", StringComparison.Ordinal))
            {
                object o;
                try { o = new JavaScriptSerializer { MaxJsonLength = 64 << 20 }.DeserializeObject(text); } catch { return list; }
                if (o is IDictionary<string, object> file) o = file.TryGetValue("items", out var items) ? items : null;
                foreach (var e in (o as object[]) ?? new object[0])
                {
                    if (!(e is IDictionary<string, object> d) || !d.TryGetValue("cfg", out var cfg)) continue;
                    string Str(string k) => d.TryGetValue(k, out var v) ? v as string ?? "" : "";
                    long Num(string k) { try { return d.TryGetValue(k, out var v) && v != null ? Convert.ToInt64(v, CultureInfo.InvariantCulture) : 0; } catch { return 0; } }
                    string name = Sight.CleanName(Str("name")), id = Str("id");
                    long made = Num("created");
                    list.Add(new SavedSight
                    {
                        Id = System.Text.RegularExpressions.Regex.IsMatch(id, "^[A-Za-z0-9_-]{1,64}$") ? id : NewId(),
                        Name = name.Length == 0 ? "Untitled" : name, Data = Sight.FromJson(cfg).Pack(), PresetId = Str("presetId"),
                        Made = Str("kind") != "saved", Created = made, Updated = Math.Max(made, Num("updated")),
                    });
                }
                return list;
            }
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(text, @"XHS1-[A-Za-z0-9_-]+"))
                if (Sight.TryCode(m.Value, out var s, out var name))
                    list.Add(new SavedSight { Id = NewId(), Name = name, Data = s.Pack(), Made = true, Created = Now, Updated = Now });
            return list;
        }

        public void Dispose() => overlay.Dispose();
    }

    /// <summary>The separate Fjord Sight app (Crosshair Studio before that), which this page replaces.</summary>
    public static class OldFjordSight
    {
        static readonly string[] Names = { "Fjord Sight", "Crosshair Studio" };
        static readonly string[] Programs = { "Fjord Sight", "FjordSight", "Crosshair Studio", "CrosshairStudio" };

        public static string DataFolder(string appData) => Names.Select(n => Path.Combine(appData, n)).FirstOrDefault(d => File.Exists(Path.Combine(d, "library.json")) || File.Exists(Path.Combine(d, "settings.json")));

        public static bool Running
        {
            get
            {
                if (!Native.IsWindows) return false;
                foreach (var n in Programs) { var l = Process.GetProcessesByName(n); foreach (var p in l) p.Dispose(); if (l.Length > 0) return true; }
                return false;
            }
        }

        /// <summary>The command Windows has for uninstalling it, or null when it isn't installed.</summary>
        public static string Uninstaller
        {
            get
            {
                if (!Native.IsWindows) return null;
                foreach (var id in new[] { "FjordSight", "CrosshairStudio" })
                    try
                    {
                        using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\" + id))
                        {
                            string exe = (k?.GetValue("UninstallString") as string ?? "").Trim();
                            exe = exe.StartsWith("\"", StringComparison.Ordinal) ? exe.Split('"')[1] : exe;
                            if (exe.Length > 0 && File.Exists(exe)) return exe;
                        }
                    }
                    catch { }
                return null;
            }
        }

        /// <summary>
        /// Copies its crosshairs, the one in use, position and keys into the settings. Only reads its files.
        /// Returns how many crosshairs came over, or -1 when there was nothing to bring.
        /// </summary>
        public static int Import(AppSettings settings, string appData, double dpiScale)
        {
            var c = settings.Crosshair;
            string dir = DataFolder(appData);
            if (dir == null) return -1;
            int n = 0;
            string lib = Path.Combine(dir, "library.json"), set = Path.Combine(dir, "settings.json");
            if (File.Exists(lib))
                foreach (var s in Crosshairs.Parse(File.ReadAllText(lib)))
                    if (!c.Library.Any(x => x.Id == s.Id)) { c.Library.Add(s); n++; }
            if (!File.Exists(set) || !(new JavaScriptSerializer().DeserializeObject(File.ReadAllText(set)) is IDictionary<string, object> o)) return n;

            IDictionary<string, object> Sub(IDictionary<string, object> d, string k) => d != null && d.TryGetValue(k, out var v) ? v as IDictionary<string, object> : null;
            double Num(IDictionary<string, object> d, string k, double def) { try { return d != null && d.TryGetValue(k, out var v) && v != null ? Convert.ToDouble(v, CultureInfo.InvariantCulture) : def; } catch { return def; } }
            bool Yes(IDictionary<string, object> d, string k, bool def) => d != null && d.TryGetValue(k, out var v) && v is bool b ? b : def;

            var eq = Sub(o, "equipped");
            if (eq != null && !c.Picked && eq.TryGetValue("cfg", out var cfg))
            {
                c.Data = Sight.FromJson(cfg).Pack(); c.Picked = true;
                c.Name = eq.TryGetValue("name", out var nm) ? Sight.CleanName(nm as string) : "Crosshair";
                var rf = Sub(eq, "ref");
                c.From = rf != null && rf.TryGetValue("id", out var id) ? id as string ?? "" : "";
            }
            var ov = Sub(o, "overlay");
            if (ov != null)
            {
                c.On = c.Picked && Yes(ov, "visible", true);
                c.X = (int)Num(ov, "offsetX", 0); c.Y = (int)Num(ov, "offsetY", 0);
                // it could follow Windows' display scaling; here one crosshair pixel is always one screen pixel
                c.Size = Num(ov, "scale", 1) * (Yes(ov, "match", true) ? 1 : dpiScale);
            }
            var keys = Sub(o, "hotkeys");
            if (keys != null)
            {
                Hotkey Key(string k, Hotkey def)
                {
                    if (!keys.TryGetValue(k, out var v)) return def;
                    var h = ParseKey(v as string);
                    return h == null ? def : settings.UsesKey(h) ? new Hotkey() : h;
                }
                c.ToggleKey = Key("toggle", c.ToggleKey); c.NextKey = Key("next", c.NextKey); c.PrevKey = Key("prev", c.PrevKey);
            }
            c.Sanitize();
            return n;
        }

        /// <summary>"Control+Alt+X". Empty means no key; null means it can't be read.</summary>
        public static Hotkey ParseKey(string s)
        {
            if (s == null) return null;
            if (s.Trim().Length == 0) return new Hotkey();
            uint mods = 0; Keys key = Keys.None;
            foreach (var p in s.Split('+').Select(x => x.Trim()))
                switch (p.ToLowerInvariant())
                {
                    case "control": case "ctrl": case "commandorcontrol": mods |= Native.MOD_CONTROL; break;
                    case "alt": mods |= Native.MOD_ALT; break;
                    case "shift": mods |= Native.MOD_SHIFT; break;
                    case "super": case "meta": case "win": mods |= Native.MOD_WIN; break;
                    default:
                        if (p.Length == 1 && p[0] >= '0' && p[0] <= '9') key = Keys.D0 + (p[0] - '0');
                        else if (p.Length == 4 && p.StartsWith("num", StringComparison.OrdinalIgnoreCase) && char.IsDigit(p[3])) key = Keys.NumPad0 + (p[3] - '0');
                        else if (p.Length > 0 && !char.IsDigit(p[0]) && Enum.TryParse(p, true, out Keys k)) key = k;
                        else return null;
                        break;
                }
            return key == Keys.None ? null : new Hotkey(key, mods);
        }
    }
}
