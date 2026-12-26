using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading;

namespace Vivid
{
    /// <summary>An app a routine opens. Id is its name in Windows' own app list, or the path of a program you picked.</summary>
    public sealed class RoutineApp
    {
        public string Name { get; set; } = ""; public string Id { get; set; } = ""; public string Program { get; set; } = "";
        /// <summary>Only things Windows lists as an app, or a program file on this PC. Never with extra commands.</summary>
        public static bool Safe(string id) => !string.IsNullOrEmpty(id) && id.Length < 400 && !Regex.IsMatch(id, "[\"\\r\\n\\t<>|?*]") && (IsFile(id) ? Regex.IsMatch(id, @"\.(exe|lnk)$", RegexOptions.IgnoreCase) : !id.Contains("..") && !id.Contains("://"));
        public static bool IsFile(string id) => Regex.IsMatch(id ?? "", @"^[A-Za-z]:\\");
    }

    public sealed class Routine
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N").Substring(0, 8); public string Name { get; set; } = "";
        public List<RoutineApp> Apps { get; set; } = new List<RoutineApp>();
        /// <summary>The game's program, or empty. Launch: the store's link when it isn't one of your games.</summary>
        public string Game { get; set; } = ""; public string GameName { get; set; } = ""; public string Launch { get; set; } = "";
        public string Speaker { get; set; } = ""; public string SpeakerName { get; set; } = ""; public string Mic { get; set; } = ""; public string MicName { get; set; } = "";
        public string Mix { get; set; } = "";
        /// <summary>Filter, crosshair and boost, like the button on Home.</summary>
        public bool Ready { get; set; } = true;
        /// <summary>When the game closes: ask the apps it opened to close, and put the headset back.</summary>
        public bool Tidy { get; set; }
        public void Sanitize()
        {
            string L(string s, int n = 300) => (s ?? "").Length > n ? "" : s ?? ""; Id = Regex.IsMatch(Id ?? "", "^[0-9a-f]{8}$") ? Id : Guid.NewGuid().ToString("N").Substring(0, 8); Name = Words.Line(Name); if (Name.Length > 30) Name = Name.Substring(0, 30); if (Name.Length == 0) Name = "Routine"; Apps = (Apps ?? new List<RoutineApp>()).Where(a => a != null && RoutineApp.Safe(a.Id)).Take(10).ToList(); foreach (var a in Apps) { a.Name = Words.Line(a.Name); a.Program = GameWatch.CleanName(a.Program); }
            Game = GameWatch.CleanName(Game); GameName = Library.Clean(GameName); Launch = GameLauncher.SafeLaunch(Launch) ? Launch : ""; Speaker = L(Speaker); SpeakerName = L(SpeakerName); Mic = L(Mic); MicName = L(MicName); Mix = L(Mix, 20);
        }
        public bool Plays => Game.Length > 0 || Launch.Length > 0;
        /// <summary>"Discord, Spotify, then Rust".</summary>
        public string Sum() { string a = Apps.Count > 3 ? string.Join(", ", Apps.Take(2).Select(x => x.Name)) + " and " + (Apps.Count - 2) + " more" : string.Join(", ", Apps.Select(x => x.Name)); return !Plays ? a.Length > 0 ? a : "Nothing in it yet" : a.Length > 0 ? a + ", then " + GameName : GameName; }
    }

    /// <summary>What a routine changed and has to put back.</summary>
    public sealed class RoutineOwed { public string Routine { get; set; } = ""; public string Speaker { get; set; } = ""; public string SpeakerSet { get; set; } = ""; public string Mic { get; set; } = ""; public string MicSet { get; set; } = ""; public List<string> Close { get; set; } = new List<string>(); }
    public sealed class RoutineSettings { public List<Routine> List { get; set; } = new List<Routine>(); public RoutineOwed Owed { get; set; } public void Sanitize() { List = (List ?? new List<Routine>()).Where(r => r != null).Take(12).ToList(); foreach (var r in List) r.Sanitize(); if (Owed != null) { Owed.Close = Owed.Close ?? new List<string>(); Owed.Speaker = Owed.Speaker ?? ""; Owed.Mic = Owed.Mic ?? ""; Owed.SpeakerSet = Owed.SpeakerSet ?? ""; Owed.MicSet = Owed.MicSet ?? ""; } } }

    /// <summary>The part that opens and closes programs, so tests can use a pretend one.</summary>
    public interface IRoutineSystem { bool IsOpen(string program); bool Open(string id); void AskToClose(string program); }
    public sealed class PretendRoutine : IRoutineSystem { public readonly List<string> Running = new List<string>(), Did = new List<string>(); public bool IsOpen(string p) => Running.Contains(p); public bool Open(string id) { Did.Add("open " + id); return !id.Contains("broken"); } public void AskToClose(string p) => Did.Add("close " + p); }
    public sealed class WindowsRoutine : IRoutineSystem
    {
        public bool IsOpen(string program) { if (program.Length == 0) return false; var l = Process.GetProcessesByName(program); foreach (var p in l) p.Dispose(); return l.Length > 0; }
        public bool Open(string id)
        {
            if (!RoutineApp.Safe(id)) return false; try { var psi = RoutineApp.IsFile(id) ? new ProcessStartInfo(id) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(id) } : new ProcessStartInfo("explorer.exe", "\"shell:AppsFolder\\" + id + "\"") { UseShellExecute = false }; using (Process.Start(psi)) { } return true; } catch (Exception ex) { Vivid.Program.Log(ex, quiet: true); return false; }
        }
        public void AskToClose(string program) { foreach (var p in Process.GetProcessesByName(program)) using (p) try { p.CloseMainWindow(); } catch { } }
    }

    public sealed class Routines
    {
        readonly AppController ctl; public readonly IRoutineSystem Sys; readonly System.Windows.Forms.Timer wait = new System.Windows.Forms.Timer { Interval = 4000 }; Routine now; int step;
        /// <summary>Starts the game at the end. Tests replace it.</summary>
        public Func<Routine, bool> StartGame;
        RoutineSettings S => ctl.Settings.Routines; public bool Busy => now != null; public string Doing => now?.Id ?? "";
        public Routines(AppController c, IRoutineSystem sys) { ctl = c; Sys = sys; StartGame = Launch; wait.Tick += (s, e) => Step(); }

        /// <summary>Devices and apps first, a few seconds later the volumes and the game.</summary>
        public void Run(Routine r)
        {
            if (r == null || now != null) return; if (r.Plays && ctl.Runs.Running.Length > 0) { Say(r.Name, "close " + GameWatch.Pretty(ctl.Runs.Running) + " first", Theme.Amber); return; }
            if (S.Owed != null) PutBack(); now = r; step = 0; var owed = new RoutineOwed { Routine = r.Id }; var snd = ctl.Sound.Sys; var no = new List<string>();
            void Device(bool mic, string id, string name) { if (id.Length == 0) return; try { string was = snd.DefaultDevice(mic); if (was == id) return; if (snd.Devices(mic).All(d => d.Id != id) || !snd.UseDevice(id)) { no.Add(name + " isn't connected"); return; } if (mic) { owed.Mic = was; owed.MicSet = id; } else { owed.Speaker = was; owed.SpeakerSet = id; } } catch (Exception ex) { Program.Log(ex, quiet: true); } }
            Device(false, r.Speaker, r.SpeakerName); Device(true, r.Mic, r.MicName); int opened = 0;
            foreach (var a in r.Apps) { bool there = false; try { there = Sys.IsOpen(a.Program); } catch { } if (there) continue; if (Sys.Open(a.Id)) { opened++; if (a.Program.Length > 0 && !owed.Close.Contains(a.Program)) owed.Close.Add(a.Program); } else no.Add(a.Name + " didn't open"); }
            if (r.Tidy && r.Plays) S.Owed = owed; ctl.SaveNow(); Say(r.Name, no.Count > 0 ? string.Join(", ", no) : r.Plays ? r.GameName + " starts in a moment" : "started", no.Count > 0 ? Theme.Amber : Theme.Green); wait.Interval = opened > 0 ? 5000 : 700; wait.Start(); ctl.RaiseChanged();
        }
        void Say(string a, string b, Color c) { if (System.Windows.Forms.Form.ActiveForm is MainForm) ctl.RaiseToast(a + ": " + b); else ctl.ShowOsd(a, b, c, -1, 4000); }

        internal void Step()
        {
            wait.Stop(); var r = now; if (r == null) return; if (step++ == 0) { var m = ctl.Settings.Sound.Mixes.FirstOrDefault(x => x.Id == r.Mix); if (m != null) try { ctl.Sound.Load(m); } catch (Exception ex) { Program.Log(ex, quiet: true); } if (r.Ready && r.Plays) ctl.GameReady(); }
            now = null; if (r.Plays && !StartGame(r)) { Say(r.Name, r.GameName + " couldn't be started", Theme.Red); PutBack(); } ctl.SaveSoon(); ctl.RaiseChanged();
        }
        bool Launch(Routine r)
        {
            if (r.Game.Length > 0) { var g = ctl.Runs.SetupFor(r.Game); if (g.Launch.Length == 0 && r.Launch.Length > 0) g.Launch = r.Launch; return ctl.Runs.Play(r.Game); }
            return GameLauncher.Start(r.Launch);
        }

        /// <summary>A game closed, or the app starts and finds something left over.</summary>
        public void Ended(string game)
        {
            var o = S.Owed; if (o == null || now != null) return; var r = S.List.FirstOrDefault(x => x.Id == o.Routine); if (r != null && game.Length > 0 && r.Game.Length > 0 && !string.Equals(r.Game, game, StringComparison.OrdinalIgnoreCase)) return; PutBack();
        }
        /// <param name="close">Not after a restart: what's open then, you opened yourself.</param>
        public void PutBack(bool close = true)
        {
            var o = S.Owed; if (o == null) return; S.Owed = null; var snd = ctl.Sound.Sys;
            // only if it's still what the routine set: you may have picked another headset since
            void Device(bool mic, string was, string set) { if (was.Length == 0) return; try { if (snd.DefaultDevice(mic) == set && snd.Devices(mic).Any(d => d.Id == was)) snd.UseDevice(was); } catch (Exception ex) { Program.Log(ex, quiet: true); } }
            Device(false, o.Speaker, o.SpeakerSet); Device(true, o.Mic, o.MicSet); if (close) foreach (var p in o.Close) Sys.AskToClose(p); ctl.SaveNow();
        }
        public void Dispose() => wait.Dispose();
    }

    /// <summary>Every app in Windows' Start menu, Store apps too, from the same list Start uses.</summary>
    public static class StartApps
    {
        public static List<RoutineApp> All; static int looking;
        public static void Look(Action done)
        {
            if (All != null || !Native.IsWindows || Interlocked.Exchange(ref looking, 1) == 1) return; var c = Ui.Form.Ctl;
            var t = new Thread(() => { List<RoutineApp> l = null; try { l = Read(); } catch (Exception ex) { Program.Log(ex, quiet: true); } c.Later(() => { looking = 0; All = l ?? new List<RoutineApp>(); done(); }); }) { IsBackground = true, Name = "Batware app list" }; t.SetApartmentState(ApartmentState.STA); t.Start();
        }
        static object Call(object o, string name, BindingFlags how, params object[] a) => o.GetType().InvokeMember(name, how, null, o, a);
        static List<RoutineApp> Read()
        {
            var l = new List<RoutineApp>(); var shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")); var folder = Call(shell, "NameSpace", BindingFlags.InvokeMethod, "shell:AppsFolder"); if (folder == null) return l; var items = Call(folder, "Items", BindingFlags.InvokeMethod); int n = Convert.ToInt32(Call(items, "Count", BindingFlags.GetProperty));
            for (int i = 0; i < n && i < 1200; i++)
            {
                try { var x = Call(items, "Item", BindingFlags.InvokeMethod, i); string name = Call(x, "Name", BindingFlags.GetProperty) as string ?? "", id = Call(x, "Path", BindingFlags.GetProperty) as string ?? "", to = "", args = ""; try { to = Call(x, "ExtendedProperty", BindingFlags.InvokeMethod, "System.Link.TargetParsingPath") as string ?? ""; args = Call(x, "ExtendedProperty", BindingFlags.InvokeMethod, "System.Link.Arguments") as string ?? ""; } catch { } var a = Make(name, id, to, args); if (a != null) l.Add(a); } catch { }
            }
            return l.GroupBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).Select(g => g.First()).OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }
        /// <summary>Works out the program's own name, to know whether it's open. Discord and others start through a helper that says which program it is.</summary>
        public static RoutineApp Make(string name, string id, string target, string args)
        {
            name = Words.Line(name); if (name.Length == 0 || !RoutineApp.Safe(id) || Regex.IsMatch(name, @"\b(uninstall|readme|release notes|documentation|help|website|manual)\b", RegexOptions.IgnoreCase) || Regex.IsMatch(target ?? "", @"\.(url|html?|txt|pdf|chm|ico)$", RegexOptions.IgnoreCase)) return null;
            var m = Regex.Match(args ?? "", "--processStart[ =]\"?([^\"\\s]+?)\\.exe", RegexOptions.IgnoreCase); string p = m.Success ? m.Groups[1].Value : Regex.IsMatch(target ?? "", @"\.exe$", RegexOptions.IgnoreCase) ? target.Substring(target.LastIndexOf('\\') + 1) : name.Replace(" ", ""); return new RoutineApp { Name = name, Id = id, Program = GameWatch.CleanName(p) };
        }
    }

    /// <summary>One click for a whole evening: your apps, the right headset and volumes, then the game.</summary>
    public sealed class RoutinePage : FlowPage
    {
        static RoutineSettings T => Ctl.Settings.Routines; static string open = "";
        public RoutinePage() { Title = "Routines"; Subtitle = "One click opens your apps, sets the headset and volumes, and starts the game."; }
        static void Save() { Ctl.SaveSoon(); Ui.Invalidate(); }

        sealed class Tile : Widget
        {
            readonly Routine r; readonly Button go; readonly Action pick; public Tile(Routine r, Action pick) { this.r = r; this.pick = pick; go = Add(new Button { TextFn = () => Ctl.Routines.Doing == r.Id ? "Starting…" : "Start", Icon = Icons.Play, IconSize = 14, Style = BtnStyle.Primary, EnabledWhen = () => !Ctl.Routines.Busy && (r.Plays || r.Apps.Count > 0), OnClick = () => Ctl.Routines.Run(r) }); }
            public override bool Interactive => true; public override void Click() => pick(); public void Layout(RectangleF b) { Bounds = b; go.Bounds = new RectangleF(b.X + 18 * S, b.Bottom - 54 * S, 116 * S, 38 * S); }
            protected override void PaintSelf(Graphics g)
            {
                var b = Bounds; float t = Anim.To(this, "on", open == r.Id ? 1 : 0, 14f), h = HoverT; Theme.FillRound(g, b, 16 * S, Theme.Surface); Theme.FillRound(g, b, 16 * S, Theme.WithAlpha(Theme.Accent, (int)(34 * t))); if (h > 0) Theme.FillRound(g, b, 16 * S, Theme.White((int)(8 * h))); Theme.StrokeRound(g, b, 16 * S, Theme.Mix(Theme.Border, Theme.Accent, t * .8f), Math.Max(1, S));
                Theme.Txt(g, r.Name, Theme.F(16, semibold: true), Theme.Text, new RectangleF(b.X + 18 * S, b.Y + 15 * S, b.Width - 36 * S, 24 * S)); Theme.Txt(g, r.Sum(), Theme.F(12.5f), Theme.TextMuted, new RectangleF(b.X + 18 * S, b.Y + 41 * S, b.Width - 36 * S, 36 * S), Theme.H.Left, false, true); string k = ExtrasPage.Key("routine", r.Id).Get()?.ToString() ?? ""; if (k.Length > 0) Theme.Txt(g, k, Theme.F(12), Theme.TextDim, new RectangleF(b.X + 140 * S, go.Bounds.Y, b.Width - 158 * S, go.Bounds.Height), Theme.H.Right);
            }
        }
        sealed class NewTile : Widget
        {
            readonly Action a; public NewTile(Action a) { this.a = a; } public override bool Interactive => true; public override void Click() => a();
            protected override void PaintSelf(Graphics g) { var b = Bounds; if (HoverT > 0) Theme.FillRound(g, b, 16 * S, Theme.White((int)(10 * HoverT))); Theme.StrokeRound(g, b, 16 * S, Theme.White(26 + (int)(30 * HoverT)), Math.Max(1, S)); float s = 22 * S; Icons.Plus(g, new RectangleF(b.X + (b.Width - s) / 2, b.Y + b.Height / 2 - 24 * S, s, s), Theme.TextMuted); Theme.Txt(g, "New routine", Theme.F(13.5f, semibold: true), Theme.TextMuted, new RectangleF(b.X, b.Y + b.Height / 2 + 4 * S, b.Width, 22 * S), Theme.H.Center); }
        }
        sealed class Shelf : Widget
        {
            static int Cols(float w) => Math.Max(1, (int)((w + 14 * S) / (270 * S))); public float Measure(float w) { int c = Cols(w); return (Children.Count + c - 1) / c * 150 * S - 14 * S; }
            public void Layout(RectangleF r) { Bounds = r; int c = Cols(r.Width); float gap = 14 * S, w = Math.Min(360 * S, (r.Width - gap * (c - 1)) / c); for (int i = 0; i < Children.Count; i++) { var b = new RectangleF(r.X + i % c * (w + gap), r.Y + i / c * 150 * S, w, 136 * S); if (Children[i] is Tile t) t.Layout(b); else Children[i].Bounds = b; } }
        }

        void Make()
        {
            if (T.List.Count >= 12) { Ui.Form.ShowToast("Twelve fit. Remove one first"); return; } var r = new Routine { Name = T.List.Count == 0 ? "Game night" : "Routine " + (T.List.Count + 1) };
            string g = Ctl.History.All.AsEnumerable().Reverse().Select(x => x.Game).FirstOrDefault(x => GameWatch.Matches(Ctl.Settings.Games, x)) ?? Ctl.Settings.Games.FirstOrDefault(); if (g != null && GameLauncher.CommandFor(Ctl.Runs.SetupFor(g)) != null) { r.Game = g; r.GameName = GameWatch.Pretty(g); }
            T.List.Add(r); open = r.Id; Save(); Rebuild();
        }

        protected override void BuildCards()
        {
            StartApps.Look(() => { if (Ui.Form.Current == PageId.Routine) Rebuild(); }); var shelf = new Shelf(); foreach (var x in T.List) { var y = x; shelf.Add(new Tile(y, () => { open = y.Id; Rebuild(); })); } shelf.Add(new NewTile(Make)); SetTop(shelf, shelf.Measure, shelf.Layout);
            var r = T.List.FirstOrDefault(x => x.Id == open) ?? T.List.FirstOrDefault(); if (r == null) { var how = Card(0, "How it works", "An evening in one click", Icons.Bolt, Theme.Accent); how.AddRow(new ControlRow("Pick what opens", () => "Discord, Spotify, a map in your browser: anything from your Start menu. What's already open stays as it is.", new Label(), 1, 1)); how.AddRow(new ControlRow("Then the game", () => "With the headset, volumes, filter and crosshair already right.", new Label(), 1, 1)); how.AddRow(new ControlRow("And afterwards", () => "If you like, everything it opened closes again with the game.", new Label(), 1, 1)); return; } open = r.Id;
            void Edit(Action a) { a(); r.Sanitize(); Save(); Rebuild(); }

            var apps = Card(0, r.Name, "Opens these", Icons.Layers, Theme.Accent); foreach (var a in r.Apps) { var x = a; apps.AddRow(new ControlRow(x.Name, null, new Button { Icon = Icons.Trash, IconSize = 15, Radius = 9, Style = BtnStyle.Ghost, Hint = "Take it out", OnClick = () => Edit(() => r.Apps.Remove(x)) }, 36, 34)); }
            apps.AddRow(new ControlRow(r.Apps.Count == 0 ? "No apps yet" : "Another one", () => "From your Start menu, or any program file.", new Button { Text = "Add", Icon = Icons.Plus, IconSize = 14, Style = r.Apps.Count == 0 ? BtnStyle.Primary : BtnStyle.Secondary, EnabledWhen = () => r.Apps.Count < 10, OnClick = () => Ui.Form.OpenDialog(new PickAppDialog(a => Edit(() => { if (r.Apps.All(x => x.Id != a.Id)) r.Apps.Add(a); }))) }, 96, 36));

            var game = Card(0, r.Name, "Then the game", Icons.Pad, Theme.Green); game.AddRow(new ControlRow("Start", null, Picker(() => r.Plays ? r.GameName : "No game", () => Games(r, Edit)), 230, 38)); game.AddRow(SwitchRow("Game ready", () => "Filter, crosshair and boost on before it starts.", () => r.Ready, v => { r.Ready = v; Save(); }, () => r.Plays));
            var sound = Card(1, r.Name, "Headset and volumes", Icons.Headset, Theme.Blue);
            Button Dev(bool mic) => Picker(() => mic ? r.Mic.Length == 0 ? "Leave it" : r.MicName : r.Speaker.Length == 0 ? "Leave it" : r.SpeakerName, () => { string id = mic ? r.Mic : r.Speaker; void Put(SoundDevice d) => Edit(() => { if (mic) { r.Mic = d?.Id ?? ""; r.MicName = d?.Name ?? ""; } else { r.Speaker = d?.Id ?? ""; r.SpeakerName = d?.Name ?? ""; } }); var l = new List<(string, bool, Action)> { ("Leave it", id.Length == 0, () => Put(null)), ("-", false, null) }; foreach (var d in Ctl.Sound.Sys.Devices(mic)) { var x = d; l.Add((x.Name, x.Id == id, () => Put(x))); } return l; });
            sound.AddRow(new ControlRow("Sound comes from", null, Dev(false), 230, 38)); sound.AddRow(new ControlRow("Microphone", null, Dev(true), 230, 38)); sound.AddRow(new ControlRow("Volumes", () => Ctl.Settings.Sound.Mixes.Count == 0 ? "Save a mix on the Sound page first." : "One of your saved mixes.", Picker(() => Ctl.Settings.Sound.Mixes.FirstOrDefault(m => m.Id == r.Mix)?.Name ?? "Leave them", () => new (string, bool, Action)[] { ("Leave them", r.Mix.Length == 0, () => Edit(() => r.Mix = "")) }.Concat(Ctl.Settings.Sound.Mixes.Select(m => (m.Name, m.Id == r.Mix, (Action)(() => Edit(() => r.Mix = m.Id)))))), 180, 38));
            var end = Card(1, r.Name, "Afterwards, and the rest", Icons.Gear, Theme.Amber); end.AddRow(SwitchRow("Tidy up when the game closes", () => "Asks the apps it opened to close, and puts headset and microphone back.", () => r.Tidy, v => { r.Tidy = v; Save(); }, () => r.Plays)); end.AddRow(new ControlRow("Key", () => "Starts it from anywhere.", ExtrasPage.Key("routine", r.Id), 170, 38));
            end.AddRow(new ControlRow("Name", null, new Button { Text = "Rename", Style = BtnStyle.Secondary, OnClick = () => Ui.Form.Prompt("Rename", "What do you call it?", r.Name, "Save", n => Edit(() => r.Name = n)) }, 100, 36)); end.AddRow(new ControlRow("Remove it", () => "The apps and the game stay.", new Button { Text = "Remove", Style = BtnStyle.Ghost, OnClick = () => { T.List.Remove(r); Ctl.Settings.Binds.RemoveAll(b => b.Action == "routine" && b.Target == r.Id); Ctl.RegisterHotkeys(); open = ""; Save(); Rebuild(); Ui.Form.ShowToast("Removed. Ctrl+Z brings it back"); } }, 100, 36));
        }
        static IEnumerable<(string, bool, Action)> Games(Routine r, Action<Action> edit)
        {
            yield return ("No game", !r.Plays, () => edit(() => { r.Game = r.GameName = r.Launch = ""; })); yield return ("-", false, null); var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var g in Ctl.Settings.Games) { var s = Ctl.Runs.SetupFor(g); if (GameLauncher.CommandFor(s) == null) continue; seen.Add(g); var n = g; yield return (GameWatch.Pretty(n), r.Game.Equals(n, StringComparison.OrdinalIgnoreCase), () => edit(() => { r.Game = n; r.GameName = GameWatch.Pretty(n); r.Launch = ""; })); }
            var more = (Library.Everything ?? new List<FoundGame>()).Where(g => !seen.Contains(g.Program) && (g.Launch.Length > 0 || g.Program.Length > 0 && g.Path.Length > 0)).OrderBy(g => g.Name).Take(60).ToList(); if (more.Count > 0) yield return ("-", false, null);
            foreach (var g in more) { var x = g; yield return (x.Name, r.GameName == x.Name, () => edit(() => { if (x.Program.Length > 0) { Ctl.AddGame(x); r.Game = x.Program; } else r.Game = ""; r.GameName = x.Name; r.Launch = x.Launch; })); }
        }
    }

    /// <summary>Everything in the Start menu, with a search field.</summary>
    public sealed class PickAppDialog : Dialog
    {
        readonly Action<RoutineApp> pick; readonly SearchBox box = new SearchBox { Placeholder = "Find an app" }; ScrollPanel list; Button file, close; readonly List<Line> lines = new List<Line>();
        public PickAppDialog(Action<RoutineApp> pick) { this.pick = pick; W = 520; Hh = 600; Loose = true; box.Changed = () => { Fill(); Place(); Ui.Invalidate(); }; }
        sealed class Line : Widget
        {
            public RoutineApp A; public Action Pick; public override bool Interactive => true; public override void Click() => Pick();
            protected override void PaintSelf(Graphics g) { var r = Bounds; if (HoverT > 0) Theme.FillRound(g, r, 9 * S, Theme.White((int)(16 * HoverT))); Theme.Txt(g, A.Name, Theme.F(14), Theme.Text, new RectangleF(r.X + 12 * S, r.Y, r.Width - 24 * S, r.Height)); }
        }
        void Take(RoutineApp a) { Ui.Form.CloseDialog(); pick(a); }
        public override void Build()
        {
            Children.Clear(); Add(box); list = Add(new ScrollPanel { Relayout = Place }); close = Add(new Button { Text = "Cancel", Style = BtnStyle.Ghost, OnClick = () => Ui.Form.CloseDialog() });
            file = Add(new Button { Text = "Choose a file…", Style = BtnStyle.Secondary, OnClick = () => { using (var d = new System.Windows.Forms.OpenFileDialog { Filter = "Programs|*.exe;*.lnk", Title = "Pick a program" }) if (d.ShowDialog(Ui.Form) == System.Windows.Forms.DialogResult.OK && RoutineApp.Safe(d.FileName)) { string n = Path.GetFileNameWithoutExtension(d.FileName); Take(new RoutineApp { Name = BoostPage.Pretty(n), Id = d.FileName, Program = GameWatch.CleanName(n) }); } } }); Fill();
        }
        void Fill() { list.Children.Clear(); lines.Clear(); foreach (var a in (StartApps.All ?? new List<RoutineApp>()).Where(a => a.Name.IndexOf(box.Text.Trim(), StringComparison.CurrentCultureIgnoreCase) >= 0).Take(400)) { var x = a; lines.Add(list.Add(new Line { A = x, Pick = () => Take(x) })); } list.ToTop(); }
        public override void Opened() { if (StartApps.All == null) StartApps.Look(() => { if (list != null) { Fill(); Place(); Ui.Invalidate(); } }); }
        public override void Layout(RectangleF full) { Hh = Math.Min(640, full.Height / S - 40); base.Layout(full); float p = 24 * S, w = Card.Width - 2 * p; box.Bounds = new RectangleF(Card.X + p, Card.Y + 62 * S, w, 40 * S); list.Bounds = new RectangleF(Card.X + p, Card.Y + 114 * S, w + 10 * S, Card.Height - 190 * S); file.Bounds = new RectangleF(Card.X + p, Card.Bottom - 60 * S, 136 * S, 40 * S); close.Bounds = new RectangleF(Card.Right - p - 96 * S, Card.Bottom - 60 * S, 96 * S, 40 * S); Place(); }
        void Place() { if (list == null || list.Bounds.Width < 1) return; float y = list.Bounds.Y - list.Offset, w = list.Bounds.Width - 14 * S; foreach (var l in lines) { l.Bounds = new RectangleF(list.Bounds.X, y, w, 38 * S); l.Clip = list.Bounds; y += 38 * S; } list.ContentHeight = y + list.Offset - list.Bounds.Y; list.ClampOffset(); }
        protected override void PaintSelf(Graphics g) { base.PaintSelf(g); Theme.Txt(g, "Which app?", Theme.F(19, semibold: true), Theme.Text, new RectangleF(Card.X + 24 * S, Card.Y + 20 * S, 300 * S, 30 * S)); if (lines.Count == 0) Theme.Txt(g, StartApps.All == null ? "Looking through your Start menu…" : "Nothing called that. Choose its file instead.", Theme.F(13.5f), Theme.TextDim, list.Bounds, Theme.H.Center); }
    }
}
