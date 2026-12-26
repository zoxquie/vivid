using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace Vivid
{
    /// <summary>One setting that got another value. Old and New are JSON; Path is where it lives, like "Look.Corners".</summary>
    public sealed class UndoPart { public string Path { get; set; } = ""; public string Old { get; set; } = "null"; public string New { get; set; } = "null"; }

    /// <summary>Everything that changed at once: usually one setting, sometimes a whole look.</summary>
    public sealed class UndoStep
    {
        public long At { get; set; }
        public List<UndoPart> Parts { get; set; } = new List<UndoPart>();
        /// <summary>Put back: the old values count again.</summary>
        public bool Back { get; set; }
        /// <summary>When it was put back, so "do again" starts with the last one. 0 once something else changed.</summary>
        public long BackAt { get; set; }
        [ScriptIgnore] public DateTime When => new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(At).ToLocalTime();
    }

    /// <summary>
    /// Remembers every setting you change, with what it was before. It compares the settings each time they're saved, so
    /// nothing has to be told about it. Things the app notes by itself (scores, what it has to put back) aren't in it.
    /// </summary>
    public sealed class UndoLog
    {
        public const int Keep = 80; const long Most = 1500000;
        /// <summary>Path|page|name|how to show the value. "names:a,b" for numbers that stand for something, "%" and other units, "-" to show no value.</summary>
        const string Table = @"
SelectedProfileId|Filters|Filter|filter
Custom|Filters|Custom filter|-
UserProfiles|Filters|My profiles|list
ProfileKeys|Filters|Profile keys|-
FiltersOn|Filters|Filters
AutoApply|Filters|Apply instantly
NightProfileId|Day & night|Night profile|filter
AutoNight|Day & night|Auto night mode
NightSensitivity|Day & night|When it switches|%
OnlyInGame|Day & night|Filters only in game
SmoothChanges|Settings|Smooth changes
Engine|Settings|Filter engine|names:Screen matrix,Gamma ramp
UseNvVibrance|Settings|NVIDIA Digital Vibrance
ColorVision|Settings|Color vision|names:Off,Red,Green,Blue
ColorVisionStrength|Settings|Color vision strength|%
AutoUpdate|Settings|Automatic updates
StartWithWindows|Settings|Start with Windows
StartMinimized|Settings|Start minimized
CloseToTray|Settings|Close to the tray
ShowOsd|Settings|On-screen messages
ToggleFiltersKey|Keybinds|Filters on / off|key
NextProfileKey|Keybinds|Next filter|key
ShowWindowKey|Keybinds|Show / hide Batware|key
Binds|Keybinds|Your keybinds|-
Games|Games|Your games|list
NotGames|Games|Your games|-
Setups|Games|Game setups|list
AddGames|Games|Add new games by themselves
Layout|Overlays|Overlay layout|-
Record|History|Note my sessions
BoostPower|Boost|Full power
Crosshair.On|Crosshair|Crosshair
Crosshair.Name|Crosshair|Crosshair picked
Crosshair.Data|Crosshair|Crosshair design|-
Crosshair.Size|Crosshair|Crosshair size|×
Crosshair.X|Crosshair|Left / right|px
Crosshair.Y|Crosshair|Up / down|px
Crosshair.Library|Crosshair|Saved crosshairs|list
Crosshair.OnlyInGame|Crosshair|Crosshair only while you play
Crosshair.ToggleKey|Keybinds|Crosshair on / off|key
Crosshair.NextKey|Keybinds|Next crosshair|key
Crosshair.PrevKey|Keybinds|Previous crosshair|key
Look.Accent|Settings|Main color|word
Look.CustomAccent|Settings|Your own main color|color
Look.Accent2|Settings|Second color|color
Look.Back|Settings|Base color|word
Look.CustomBack|Settings|Your own base color|color
Look.Backdrop.Kind|Settings|Background|back
Look.Backdrop.File|Settings|Background file|-
Look.Backdrop.Speed|Settings|Background speed|%
Look.Backdrop.Detail|Settings|Background detail|%
Look.Backdrop.Strength|Settings|Background brightness|%
Look.Backdrop.Stars|Settings|Background stars|%
Look.MyBackdrops|Settings|Saved backgrounds|list
Look.Glass|Settings|How solid panels are|%
Look.Frost|Settings|Frosted glass|%
Look.UseGpu|Settings|Use the graphics card
Look.Use|Settings|System use|names:Light,Balanced,Full
Look.PageStyle|Settings|Changing pages|names:Cascade,Rise,Side,Zoom,Fade
Look.CardStyle|Settings|Panels|names:Glass,Flat,Outline,Raised
Look.MouseLight|Settings|Light under the mouse|%
Look.Clicks|Settings|Ripples where you click
Look.Shuffle|Settings|New background|names:Never,Every start,Every day
Look.Corners|Settings|Corners|names:Sharp,Normal,Extra round
Look.Size|Settings|Size|%
Look.Font|Settings|Font|word
Look.SideNames|Settings|Page names
Look.SideRight|Settings|Side bar on the right
Look.StartPage|Settings|Open on|page
Look.Hidden|Settings|Hidden pages|pages
Look.Stars|Settings|Pages at the top|pages
Look.Order|Settings|Order of the pages|-
Look.Grouped|Settings|Groups
Look.GroupsOpen|Settings|Open groups|names:As many as fit,One at a time,As I set them
Look.Motion|Settings|Animations
Look.Pace|Settings|Animation speed|%
Look.Outline|Settings|Panel lines|%
Look.Glows|Settings|Glows|%
Look.SmallText|Settings|Small text|%
Look.Tiles|Home|Switches on Home|-
Look.OsdPlace|Settings|Where messages show|names:Top left,Top,Top right,Bottom left,Bottom,Bottom right
Look.OsdSize|Settings|Message size|%
Look.OsdStyle|Settings|Message style|names:Pill,Card,Only text
Screen.W|Resolution|Picked resolution
Screen.H|Resolution|Picked resolution
Screen.Hz|Resolution|Refresh rate|Hz
Screen.Fill|Resolution|When the shape is different|names:Stretch to fill,Black bars,Leave it
Screen.DesktopNormal|Resolution|Normal while you alt-tab
Stats.On|Stats overlay|Stats overlay
Stats.Show|Stats overlay|What the overlay shows|words
Stats.Corner|Stats overlay|Corner|names:Top left,Top right,Bottom left,Bottom right
Stats.Style|Stats overlay|Style|names:Panel,Bar,Tiles,Plain
Stats.ToggleKey|Keybinds|Stats overlay|key
Quick.On|Quick menu|Quick menu
Quick.Key|Keybinds|Quick menu|key
Quick.Place|Quick menu|Side|names:Left,Middle,Right
Quick.Hide|Quick menu|What's in it|-
Clips.On|Clips|Clips
Clips.Key|Keybinds|Save a clip|key
Clips.Seconds|Clips|Clip length|s
Clips.Tall|Clips|Clip height
Clips.Fps|Clips|Clip FPS|FPS
Clips.Folder|Clips|Clip folder|-
Clips.Mic|Clips|Microphone in clips
Second.On|Second screen|Second screen
Second.Tiles|Second screen|What's on it|words
Stream.On|Streamer mode|Streamer mode
Sound.QuietKey|Keybinds|Only the game loud|key
Sound.QuietLevel|Sound|How quiet others get|%
Sound.Mixes|Sound|Saved mixes|list
Sound.Balance|Sound|Game and chat
Sound.Chat|Sound|Apps on the chat side|list
Sound.Keep|Sound|Apps that stay loud|list
Bass.On|Sound|Bass boost
Bass.Gain|Sound|How much bass|dB
Bass.Freq|Sound|Bass reaches up to|Hz
Bass.Eq|Sound|Equalizer|-
Bass.EqOn|Sound|Equalizer
Focus.On|Focus|Focus mode
Focus.Dim|Focus|Dim other screens|%
Focus.Break|Focus|Break reminder|min
Extras.Notes|Notes & timers|Notes over the game
Extras.Lines|Notes & timers|Your list|list
Extras.Timers|Notes & timers|Timers|list
Extras.Music|Notes & timers|Song that's playing
Pins.Spots|Pinned windows|Pinned windows|-
Shelf.Hidden|Library|Hidden games|-
Shelf.Marks|Library|Marked games|-
Shelf.Only|Library|Which games show|names:All,Want to play,Playing,Finished,Dropped
Discord.On|Discord status|Discord status
Discord.AppId|Discord status|Application ID|-
Discord.Hide|Discord status|Hidden games|list
Discord.Fps|Discord status|FPS in your status
Discord.Filter|Discord status|Filter in your status
Discord.Time|Discord status|Time in your status
Discord.Link|Discord status|Download button
Translate.To|Translator|Translate into|word
Translate.From|Translator|Written in|word
Translate.Seconds|Translator|How long it stays|s
Programs.Skip|Programs|Programs left alone|list
Drives.Tell|Drive health|Tell me when a drive wears out
Downloads.Guard|Downloads|Hold downloads while you play
Downloads.Keep|Downloads|Launchers left alone|list
Downloads.Tell|Downloads|Tell me what waits
Routines.List|Routines|Your routines|list
";
        /// <summary>What the app notes by itself, or has to know to put something back. Never yours to undo.</summary>
        static readonly HashSet<string> Not = new HashSet<string> { "Version", "Recovery", "ScreenChanged", "PowerBefore", "BoostSaved", "TrayHintShown", "Welcomed", "News", "Window", "Todo.Items", "Todo.At", "Todo.Skip", "Safety.Last", "Aim.Scores", "Aim.Used", "Gear.Rates", "Gear.Doubles", "Pins.Owed", "Focus.ToastsBefore", "Focus.QuietBefore", "Focus.SpeakerBefore", "Focus.SpeakerSet", "Focus.MicBefore", "Focus.MicSet", "Focus.HdrBefore",
            "Look.Shuffled", "Look.MessagesLow", "Look.Picture", "Look.PictureDim", "Look.Folded", "Crosshair.Picked", "Crosshair.Imported", "Crosshair.Draft", "Crosshair.DraftName", "Crosshair.DraftOf", "Crosshair.Monitor", "Sound.Saved", "Sound.Even", "Downloads.Owed", "Downloads.Then", "Drives.Told", "Drives.Looked", "Translate.Spot", "Translate.Used", "Sound.Used", "Stats.Used", "Clips.Used", "Extras.TimersUsed", "Second.Known", "Second.Window", "Screen.Good", "Clean.Flipped", "Clean.Freed", "Clean.Last",
            "Prove.Now", "Prove.Past", "Routines.Owed", "Crash.Seen", "Notes.Seen" };
        sealed class Entry { public string Page, Name, How; }
        static readonly Dictionary<string, Entry> known = Table.Split('\n').Select(l => l.Trim().Split('|')).Where(p => p.Length >= 3).ToDictionary(p => p[0], p => new Entry { Page = p[1], Name = p[2], How = p.Length > 3 ? p[3] : "" });
        public static IEnumerable<string> Paths => known.Keys;

        static JavaScriptSerializer Js() => new JavaScriptSerializer { MaxJsonLength = 16 << 20 };
        /// <summary>One value, also a bare number or word.</summary>
        static object Parse(string json, Type to) { var box = typeof(Box<>).MakeGenericType(to ?? typeof(object)); return box.GetProperty("V").GetValue(Js().Deserialize("{\"V\":" + json + "}", box), null); }
        public sealed class Box<T> { public T V { get; set; } }
        static bool Group(Type t) => t.IsClass && t.Name.EndsWith("Settings", StringComparison.Ordinal);
        static IEnumerable<PropertyInfo> Props(Type t) => t.GetProperties().Where(p => p.CanRead && p.CanWrite && p.GetIndexParameters().Length == 0 && !p.IsDefined(typeof(ScriptIgnoreAttribute), true));

        /// <summary>Every setting with its value as JSON.</summary>
        public static Dictionary<string, string> Flat(object o)
        {
            var d = new Dictionary<string, string>(); var js = Js(); void Go(object x, string at)
            {
                foreach (var p in Props(x.GetType()))
                {
                    string path = at + p.Name; if (Not.Contains(path)) continue; object v = p.GetValue(x, null);
                    if (Group(p.PropertyType)) { if (v != null) Go(v, path + "."); continue; }
                    // where a game is and what its store calls it is learned, not chosen
                    if (path == "Setups") v = ((List<GameSetup>)v).Where(g => !g.Empty || g.Bass != GameChoice.Keep).Select(g => { var c = g.Clone(); c.Path = c.Name = c.Launch = ""; return c; }).ToList();
                    d[path] = js.Serialize(v);
                }
            }
            Go(o, ""); return d;
        }

        /// <summary>Puts one value in. False when there's no such setting anymore.</summary>
        public static bool Put(AppSettings s, string path, string json)
        {
            object x = s; var parts = path.Split('.'); for (int i = 0; i < parts.Length - 1; i++) { x = x?.GetType().GetProperty(parts[i])?.GetValue(x, null); if (x == null) return false; }
            var p = x.GetType().GetProperty(parts[parts.Length - 1]); if (p == null || Not.Contains(path)) return false; object v = Parse(json, p.PropertyType);
            if (path == "Setups") foreach (var g in (List<GameSetup>)v ?? new List<GameSetup>()) { var now = s.Setups.FirstOrDefault(y => string.Equals(y.Program, g.Program, StringComparison.OrdinalIgnoreCase)); if (now != null) { g.Path = now.Path; g.Name = now.Name; g.Launch = now.Launch; } }
            if (path == "Setups") { var keep = (List<GameSetup>)v ?? new List<GameSetup>(); foreach (var o in s.Setups.Where(o => keep.All(g => !string.Equals(g.Program, o.Program, StringComparison.OrdinalIgnoreCase)))) keep.Add(new GameSetup { Program = o.Program, Path = o.Path, Name = o.Name, Launch = o.Launch }); v = keep; }
            p.SetValue(x, v, null); return true;
        }

        // ---------------- the list ----------------

        readonly AppController ctl; readonly string file; Dictionary<string, string> last; List<UndoStep> steps; bool busy;
        public UndoLog(AppController c, string path = null) { ctl = c; file = path ?? Path.Combine(Storage.Folder, "undo.json"); }
        public List<UndoStep> Steps
        {
            get
            {
                if (steps != null) return steps; try { if (File.Exists(file) && new FileInfo(file).Length < 8 << 20) steps = Js().Deserialize<List<UndoStep>>(File.ReadAllText(file, Encoding.UTF8)); } catch (Exception ex) { Program.Log(ex, quiet: true); }
                steps = (steps ?? new List<UndoStep>()).Where(x => x?.Parts != null && x.Parts.Count > 0 && x.Parts.All(p => p?.Path != null && p.Old != null && p.New != null)).ToList(); return steps;
            }
        }
        static long Now => (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;

        /// <summary>From here on changes count.</summary>
        public void Start() => last = Flat(ctl.Settings);

        /// <summary>The settings are about to be saved: note what's different from the last time.</summary>
        public void Look(long? at = null)
        {
            if (last == null || busy) return; var now = Flat(ctl.Settings); var parts = new List<UndoPart>(); foreach (var p in now) if (last.TryGetValue(p.Key, out var was) && was != p.Value) parts.Add(new UndoPart { Path = p.Key, Old = was, New = p.Value }); last = now; Add(parts, at);
        }

        /// <summary>A Windows setting on the Boost or Gear page. Those live in Windows, so they're told.</summary>
        public void Tweaked(string id, bool on) { if (last != null && !busy) Add(new List<UndoPart> { new UndoPart { Path = "boost:" + id, Old = on ? "false" : "true", New = on ? "true" : "false" } }, null); }

        void Add(List<UndoPart> parts, long? when)
        {
            if (parts.Count == 0) return; long at = when ?? Now; foreach (var o in Steps) o.BackAt = 0; var l = Steps.LastOrDefault(); bool tweaks = parts[0].Path.StartsWith("boost:");
            // a slider that's moved a few times in a row is one change; so is one click that sets many switches
            if (l != null && !l.Back && at - l.At < 15 && !tweaks && parts.Select(p => p.Path).OrderBy(x => x).SequenceEqual(l.Parts.Select(p => p.Path).OrderBy(x => x))) { foreach (var p in parts) l.Parts.First(x => x.Path == p.Path).New = p.New; l.At = at; l.Parts.RemoveAll(p => p.Old == p.New); if (l.Parts.Count == 0) Steps.Remove(l); }
            else if (l != null && !l.Back && at - l.At < 3 && tweaks && l.Parts.All(p => p.Path.StartsWith("boost:"))) { foreach (var p in parts) { var had = l.Parts.FirstOrDefault(x => x.Path == p.Path); if (had == null) l.Parts.Add(p); else { had.New = p.New; if (had.Old == had.New) l.Parts.Remove(had); } } if (l.Parts.Count == 0) Steps.Remove(l); }
            else Steps.Add(new UndoStep { At = at, Parts = parts });
            while (Steps.Count > Keep || Steps.Count > 1 && Steps.Sum(s => s.Parts.Sum(p => (long)p.Old.Length + p.New.Length)) > Most) Steps.RemoveAt(0); Save();
        }

        /// <summary>Changes the app makes itself, for a moment, on purpose.</summary>
        public void Without(Action a) { if (last != null && !busy) Look(); bool was = busy; busy = true; try { a(); } finally { busy = was; if (last != null && !was) last = Flat(ctl.Settings); } }

        void Save() { try { Directory.CreateDirectory(Path.GetDirectoryName(file)); File.WriteAllText(file + ".tmp", Js().Serialize(Steps), new UTF8Encoding(false)); if (File.Exists(file)) File.Delete(file); File.Move(file + ".tmp", file); } catch (Exception ex) { Program.Log(ex, quiet: true); } }
        public void Clear() { Steps.Clear(); Save(); }

        public UndoStep Next => Steps.LastOrDefault(s => !s.Back);
        public UndoStep Again => Steps.Where(s => s.Back && s.BackAt > 0).OrderByDescending(s => s.BackAt).FirstOrDefault();

        /// <summary>Puts a step back, or does it again. Any step, not only the last one.</summary>
        public bool Turn(UndoStep s)
        {
            bool back = !s.Back; ctl.SaveNow(); busy = true; var done = new List<string>(); bool ok = true;
            try
            {
                foreach (var p in s.Parts)
                {
                    string to = back ? p.Old : p.New; try { if (p.Path.StartsWith("boost:")) { var t = Booster.Tweaks.Concat(GearTweaks.All).FirstOrDefault(x => x.Id == p.Path.Substring(6)); if (t == null || !ctl.Boost.Set(t, to == "true")) ok = false; else done.Add(p.Path); continue; } if (p.Path == "Engine") ctl.Engine.ResetDisplay(); if (Put(ctl.Settings, p.Path, to)) done.Add(p.Path); else ok = false; }
                    catch (Exception ex) { Program.Log(ex, quiet: true); ok = false; }
                }
                if (done.Count > 0) { s.Back = back; s.BackAt = back ? DateTime.UtcNow.Ticks : 0; ctl.Restored(done); } last = Flat(ctl.Settings);
            }
            finally { busy = false; }
            Save(); ctl.SaveSoon(); return ok && done.Count > 0;
        }

        // ---------------- in words ----------------

        static string Split(string n) => System.Text.RegularExpressions.Regex.Replace(n, "(?<=[a-z])([A-Z])", m => " " + m.Value.ToLowerInvariant());
        static Entry Of(string path)
        {
            if (path.StartsWith("boost:")) { string id = path.Substring(6); var g = GearTweaks.All.FirstOrDefault(t => t.Id == id); return new Entry { Page = g != null ? "Gear" : "Boost", Name = (g ?? Booster.Tweaks.FirstOrDefault(t => t.Id == id))?.Title ?? id, How = "" }; }
            if (known.TryGetValue(path, out var e)) return e; var p = path.Split('.'); string s = p[0]; string page = s == "Look" ? "Settings" : s == "Stats" ? "Stats overlay" : s == "Quick" ? "Quick menu" : s == "Second" ? "Second screen" : s == "Stream" ? "Streamer mode" : s == "Pins" ? "Pinned windows" : s == "Pad" ? "Controller" : s == "Extras" ? "Notes & timers" : s == "Bass" ? "Sound" : s == "Shelf" ? "Library" : p.Length > 1 ? s : "Settings";
            return new Entry { Page = page, Name = Split(p[p.Length - 1]), How = "" };
        }
        public static string PageOf(UndoStep s) => Of(s.Parts[0].Path).Page;
        public string Title(UndoStep s)
        {
            var n = s.Parts.Select(p => Of(p.Path).Name).Distinct().ToList(); if (s.Parts.Any(p => p.Path == "Look.Backdrop.Kind") && s.Parts.Any(p => p.Path == "Look.Accent")) return "Complete look";
            return n.Count == 1 ? n[0] : n.Count == 2 ? n[0] + " and " + (n[1].Length > 1 && char.IsUpper(n[1][1]) ? n[1] : char.ToLowerInvariant(n[1][0]) + n[1].Substring(1)) : n[0] + " and " + (n.Count - 1) + " more";
        }

        /// <summary>"Sharp → Normal", "added Rust day". Empty when there's nothing short to say.</summary>
        public string Words(UndoStep s) { foreach (var p in s.Parts) { string w = Words(p); if (w.Length > 0) return w; } return ""; }
        string Words(UndoPart p)
        {
            var e = Of(p.Path); if (e.How == "-") return ""; object a, b; try { a = Parse(p.Old, null); b = Parse(p.New, null); } catch { return ""; }
            if (e.How == "list") return Lists(Many(a), Many(b));
            string x = One(e.How, a, p.Old), y = One(e.How, b, p.New); return x == null || y == null || x.Length + y.Length > 70 ? "" : x + " → " + y;
        }
        static object[] Many(object o) => o is string || o is IDictionary<string, object> ? null : (o as System.Collections.IEnumerable)?.Cast<object>().ToArray();
        static string NameIn(object o) { if (o is string s) return GameWatch.Pretty(s); if (o is Dictionary<string, object> d) foreach (var k in new[] { "Name", "Text", "Program" }) if (d.TryGetValue(k, out var v) && v is string t && t.Length > 0) return k == "Program" ? GameWatch.Pretty(t) : t; return ""; }
        static string Lists(object[] a, object[] b)
        {
            a = a ?? new object[0]; b = b ?? new object[0]; var x = a.Select(NameIn).ToList(); var y = b.Select(NameIn).ToList(); var plus = y.Except(x).Where(n => n.Length > 0).ToList(); var minus = x.Except(y).Where(n => n.Length > 0).ToList(); string L(List<string> l) => l.Count > 2 ? l[0] + " and " + (l.Count - 1) + " more" : string.Join(" and ", l);
            if (plus.Count > 0 && minus.Count > 0 && plus.Count == minus.Count && a.Length == b.Length) return L(minus) + " → " + L(plus); if (plus.Count > 0) return "added " + L(plus); if (minus.Count > 0) return "removed " + L(minus);
            var js = Js(); var edited = y.Where((n, i) => n.Length > 0 && !a.Any(o => js.Serialize(o) == js.Serialize(b[i]))).ToList(); return edited.Count > 0 ? "changed " + L(edited) : "";
        }
        string One(string how, object v, string json)
        {
            if (v is bool f) return f ? "On" : "Off"; if (how.StartsWith("names:")) { var l = how.Substring(6).Split(','); int i = Convert.ToInt32(v); return i >= 0 && i < l.Length ? l[i] : null; }
            string t = v is string s ? s : v is double || v is decimal ? Convert.ToDouble(v).ToString("0.##", CultureInfo.InvariantCulture) : v is int || v is long ? v.ToString() : null;
            switch (how)
            {
                case "filter": return ctl?.Find(t)?.Name ?? "a deleted one"; case "page": return Enum.TryParse(t, out PageId id) ? SideBar.NameOf(id) : null; case "back": return Backdrops.Find(t)?.Name; case "color": return Convert.ToInt32(v) < 0 ? "By itself" : "#" + Convert.ToInt32(v).ToString("X6"); case "word": return string.IsNullOrEmpty(t) ? "Normal" : char.ToUpperInvariant(t[0]) + t.Substring(1);
                case "key": { var k = Parse(json, typeof(Hotkey)) as Hotkey; return k == null || k.IsEmpty ? "None" : k.ToString(); }
                case "pages": case "words": { var l = (Many(v) ?? new object[0]).OfType<string>().Select(x => how == "pages" && Enum.TryParse(x, out PageId q) ? SideBar.NameOf(q) : Split(x)).ToList(); return l.Count == 0 ? "None" : l.Count > 3 ? l.Count + " things" : string.Join(", ", l); }
                case "": return t == null || t.Length > 30 ? null : t.Length == 0 ? "None" : t; default: return t == null ? null : how == "%" || how == "×" ? t + how : t + " " + how;
            }
        }
    }

    /// <summary>What you changed and when, each with a button to put it back.</summary>
    public sealed class ChangesDialog : Dialog
    {
        static AppController Ctl => Ui.Form.Ctl; ScrollPanel list; Button close, clear; readonly List<Line> lines = new List<Line>(); public ChangesDialog() { W = 680; Hh = 640; Loose = true; }
        sealed class Line : Widget
        {
            readonly UndoStep s; readonly string title, words, when; readonly Button b;
            public Line(UndoStep s, Action turned)
            {
                this.s = s; title = Ctl.Undo.Title(s); words = Ctl.Undo.Words(s); when = UndoLog.PageOf(s) + "  ·  " + HistoryPage.Day(s.When);
                b = Add(new Button { TextFn = () => s.Back ? "Do again" : "Put back", Style = BtnStyle.Secondary, OnClick = () => { bool ok = Ctl.Undo.Turn(s); if (!ok) Ui.Form.ShowToast("Some of it couldn't be put back"); turned(); } });
            }
            public void Layout(RectangleF r) { Bounds = r; b.Bounds = new RectangleF(r.Right - 104 * S, r.Y + 12 * S, 100 * S, 36 * S); }
            protected override void PaintSelf(Graphics g)
            {
                var r = Bounds; float w = r.Width - 124 * S; var c = s.Back ? Theme.TextDim : Theme.Text; Theme.Txt(g, title, Theme.F(14, semibold: true), c, new RectangleF(r.X + 4 * S, r.Y + 9 * S, w, 20 * S)); float tw = Math.Min(w * .6f, Theme.Measure(title, Theme.F(14, true)).Width + 10 * S);
                if (s.Back) Theme.Txt(g, "put back", Theme.F(12), Theme.Green, new RectangleF(r.X + 4 * S + tw, r.Y + 9 * S, 90 * S, 20 * S)); Theme.Txt(g, words.Length > 0 ? words + "  ·  " + when : when, Theme.F(12.5f), Theme.TextMuted, new RectangleF(r.X + 4 * S, r.Y + 31 * S, w, 18 * S)); Theme.Divider(g, r.X, r.Right, r.Bottom);
            }
        }
        public override void Build()
        {
            float o = list?.Offset ?? 0; Children.Clear(); lines.Clear(); list = Add(new ScrollPanel { Relayout = Place }); foreach (var s in Ctl.Undo.Steps.AsEnumerable().Reverse()) lines.Add(list.Add(new Line(s, () => { Build(); Layout(Bounds); Ui.Invalidate(); }))); list.Offset = o;
            close = Add(new Button { Text = "Done", Style = BtnStyle.Primary, OnClick = () => Ui.Form.CloseDialog() }); clear = Add(new Button { Text = "Forget the list", Style = BtnStyle.Ghost, EnabledWhen = () => Ctl.Undo.Steps.Count > 0, OnClick = () => { Ctl.Undo.Clear(); Build(); Layout(Bounds); Ui.Invalidate(); } });
        }
        public override void Opened() { if (Native.IsWindows) Ctl.SaveNow(); Build(); Layout(Bounds); }
        public override void Accept() => Ui.Form.CloseDialog();
        public override void Layout(RectangleF full)
        {
            Hh = Math.Min(660, full.Height / S - 40); base.Layout(full); float p = 26 * S; close.Bounds = new RectangleF(Card.Right - p - 110 * S, Card.Bottom - 62 * S, 110 * S, 40 * S); clear.Bounds = new RectangleF(Card.X + p - 8 * S, Card.Bottom - 62 * S, 130 * S, 40 * S);
            list.Bounds = new RectangleF(Card.X + p, Card.Y + 88 * S, Card.Width - 2 * p + 12 * S, Card.Height - 164 * S); Place();
        }
        void Place() { float y = list.Bounds.Y - list.Offset, w = list.Bounds.Width - 14 * S; foreach (var l in lines) { l.Layout(new RectangleF(list.Bounds.X, y, w, 60 * S)); l.Clip = list.Bounds; y += 60 * S; } list.ContentHeight = y + list.Offset - list.Bounds.Y; list.ClampOffset(); }
        protected override void PaintSelf(Graphics g)
        {
            base.PaintSelf(g); float x = Card.X + 26 * S, w = Card.Width - 52 * S; Theme.Txt(g, "What you changed", Theme.F(20, semibold: true), Theme.Text, new RectangleF(x, Card.Y + 20 * S, w, 30 * S)); Theme.Txt(g, "Put anything back, also from last week. Ctrl+Z takes back the last one, Ctrl+Y does it again.", Theme.F(13), Theme.TextMuted, new RectangleF(x, Card.Y + 51 * S, w, 22 * S));
            if (lines.Count == 0) Theme.Txt(g, "Nothing yet. Change something and it shows up here.", Theme.F(14), Theme.TextDim, list.Bounds, Theme.H.Center);
        }
    }
}
