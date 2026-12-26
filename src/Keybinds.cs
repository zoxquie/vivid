using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace Vivid
{
    /// <summary>One key you set up yourself: what it does, to what, and by how much.</summary>
    public sealed class KeyBind
    {
        public string Action { get; set; } = "";
        /// <summary>A program, a saved mix, a resolution or a filter, depending on the action.</summary>
        public string Target { get; set; } = "";
        /// <summary>Percent, for the ones that go up or down.</summary>
        public int Amount { get; set; } = 10;
        public Hotkey Key { get; set; } = new Hotkey();
        public void Sanitize() { Target = Target ?? ""; Amount = Math.Max(1, Math.Min(50, Amount)); Key = Key ?? new Hotkey(); }
    }

    public enum BindTarget { None, App, Mix, Size, Filter, Timer, Routine }

    public sealed class KeyAction
    {
        public string Id, Name, Group, Hint; public Icons.Drawer Icon; public BindTarget Target; public bool Amount, Repeat; public Action<AppController, KeyBind> Do;
    }

    /// <summary>Everything a key can be made to do. All of it is this app's own settings and Windows' volumes; nothing is ever typed or clicked for you.</summary>
    public static class KeyActions
    {
        static KeyAction A(string group, string id, string name, Icons.Drawer icon, Action<AppController, KeyBind> act, bool amount = false, BindTarget target = BindTarget.None, string hint = null) =>
            new KeyAction { Group = group, Id = id, Name = name, Icon = icon, Do = act, Amount = amount, Repeat = amount, Target = target, Hint = hint };
        static double By(KeyBind b) => b.Amount / 100.0;
        static string Pct(double v) => Math.Round(v * 100) + "%";

        static void Main(AppController c, double by)
        {
            var s = c.Sound.Sys; double v = s.Master; if (v < 0) { c.ShowOsd("No sound device", "", Theme.Red); return; }
            v = Math.Round(Math.Max(0, Math.Min(1, v + by)), 2); s.Master = v; if (by > 0 && s.MasterMute) s.MasterMute = false;
            c.ShowOsd("Everything", Pct(v), Theme.Accent, v);
        }
        static void Many(AppController c, string name, Func<SoundApp, bool> which, double by)
        {
            var hit = new List<SoundApp>(); int n = c.Sound.Step(a => { bool y = which(a); if (y) hit.Add(a); return y; }, by); c.SaveSoon();
            if (n == 0) { c.ShowOsd(name, "nothing is playing", Theme.Amber); return; }
            double v = hit.Average(a => a.Volume); c.ShowOsd(name, n == 1 ? Pct(v) : Pct(v) + " on average", Theme.Accent, v);
        }
        static void Balance(AppController c, int by) { int b = by == 0 ? 0 : c.Settings.Sound.Balance + by; c.Sound.SetBalance(b); b = c.Settings.Sound.Balance; c.SaveSoon(); c.RaiseChanged(); c.ShowOsd(b == 0 ? "Game and chat" : b > 0 ? "More game" : "More chat", Mixer.BalanceText(b).ToLowerInvariant(), Theme.Accent, (b + 100) / 200.0); }
        static bool Is(SoundApp a, string program) => string.Equals(a.Program, program, StringComparison.OrdinalIgnoreCase);
        static void Tune(AppController c, FilterParam p, double by, string name)
        {
            var spec = ParamSpec.Of(p); double v = Math.Max(spec.Min, Math.Min(spec.Max, c.AppliedValues.Get(p) + by * (spec.Max - spec.Min)));
            c.Discard(); c.SetValue(p, v); c.Commit(quiet: true, immediate: false); if (!c.Settings.FiltersOn) c.SetFiltersOn(true);
            c.ShowOsd(name, spec.Format(v), Theme.Accent, (v - spec.Min) / (spec.Max - spec.Min));
        }

        static string BassDb(BassSettings s) => "+" + s.Gain.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " dB";
        static void Bass(AppController c, double by)
        {
            var s = c.Settings.Bass; double span = BassSettings.Most - BassSettings.Least; if (!s.On) { if (by < 0) { c.ShowOsd("Bass boost is off", "", Theme.TextMuted); return; } c.Bass.Toggle(true); }
            else s.Gain = Math.Max(BassSettings.Least, Math.Min(BassSettings.Most, Math.Round((s.Gain + by * span) * 2) / 2)); c.Bass.Edited(); c.ShowOsd("Bass", BassDb(s), Theme.Accent, (s.Gain - BassSettings.Least) / span);
        }

        public static readonly KeyAction[] All =
        {
            A("Volume", "main.down", "Everything down", Icons.Speaker, (c, b) => Main(c, -By(b)), true, hint: "The main volume."),
            A("Volume", "main.up", "Everything up", Icons.Speaker, (c, b) => Main(c, By(b)), true, hint: "The main volume."),
            A("Volume", "main.mute", "Mute everything", Icons.Mute, (c, b) => { bool m = !c.Sound.Sys.MasterMute; c.Sound.Sys.MasterMute = m; c.ShowOsd(m ? "Everything is muted" : "Sound is back", "", m ? Theme.Red : Theme.Green); }),
            A("Volume", "apps.down", "All apps down", Icons.Speaker, (c, b) => Many(c, "All apps", a => true, -By(b)), true, hint: "Every app by the same share, so their balance stays."),
            A("Volume", "apps.up", "All apps up", Icons.Speaker, (c, b) => Many(c, "All apps", a => true, By(b)), true, hint: "Every app by the same share, so their balance stays."),
            A("Volume", "others.down", "Everything but the game down", Icons.Speaker, (c, b) => Many(c, "Other apps", a => !c.Sound.IsGame(a), -By(b)), true),
            A("Volume", "others.up", "Everything but the game up", Icons.Speaker, (c, b) => Many(c, "Other apps", a => !c.Sound.IsGame(a), By(b)), true),
            A("Volume", "game.down", "Game down", Icons.Pad, (c, b) => Many(c, "Game", c.Sound.IsGame, -By(b)), true),
            A("Volume", "game.up", "Game up", Icons.Pad, (c, b) => Many(c, "Game", c.Sound.IsGame, By(b)), true),
            A("Volume", "balance.game", "More game, less chat", Icons.Pad, (c, b) => Balance(c, b.Amount), true, hint: "One balance between your game and Discord."),
            A("Volume", "balance.chat", "More chat, less game", Icons.People, (c, b) => Balance(c, -b.Amount), true, hint: "One balance between your game and Discord."),
            A("Volume", "balance.even", "Game and chat even", Icons.Speaker, (c, b) => Balance(c, 0), hint: "Both back to the volume you set."),
            A("One app", "app.down", "Down", Icons.Speaker, (c, b) => Many(c, WindowsSound.TitleOf(b.Target), a => Is(a, b.Target), -By(b)), true, BindTarget.App),
            A("One app", "app.up", "Up", Icons.Speaker, (c, b) => Many(c, WindowsSound.TitleOf(b.Target), a => Is(a, b.Target), By(b)), true, BindTarget.App),
            A("One app", "app.mute", "Mute", Icons.Mute, (c, b) =>
            {
                var a = c.Sound.Sys.Apps()?.FirstOrDefault(x => Is(x, b.Target)); string t = WindowsSound.TitleOf(b.Target);
                if (a == null) { c.ShowOsd(t, "isn't playing anything", Theme.Amber); return; }
                c.Sound.SetMute(a, !a.Muted); c.ShowOsd(t, a.Muted ? "muted" : "is back", a.Muted ? Theme.Red : Theme.Green);
            }, false, BindTarget.App),
            A("Bass", "bass.toggle", "Bass boost on / off", Icons.Pulse, (c, b) => { var s = c.Settings.Bass; c.Bass.Toggle(!s.On); c.ShowOsd(s.On ? "Bass boost" : "Bass boost off", s.On ? BassDb(s) : "", s.On ? Theme.Green : Theme.TextMuted); }, hint: "What you set on the Sound page."),
            A("Bass", "bass.up", "More bass", Icons.Pulse, (c, b) => Bass(c, By(b)), true),
            A("Bass", "bass.down", "Less bass", Icons.Pulse, (c, b) => Bass(c, -By(b)), true),
            A("Microphone", "mic.mute", "Mute the microphone", Icons.Mic, (c, b) => { if (c.Sound.Sys.Mic < 0) { c.ShowOsd("No microphone", "", Theme.Amber); return; } bool m = !c.Sound.Sys.MicMute; c.Sound.Sys.MicMute = m; c.ShowOsd(m ? "Microphone off" : "Microphone on", "", m ? Theme.Red : Theme.Green); }, hint: "For every app at once."),
            A("Saved mix", "mix", "Load a mix", Icons.Sliders, (c, b) => { var m = c.Settings.Sound.Mixes.FirstOrDefault(x => x.Id == b.Target); if (m == null) { c.ShowOsd("That mix is gone", "", Theme.Amber); return; } c.Sound.Load(m); c.SaveSoon(); c.ShowOsd(m.Name, "volumes loaded", Theme.Green); }, false, BindTarget.Mix),
            A("Screen", "size.toggle", "Stretched on / off", Icons.Stretch, (c, b) => c.ToggleStretch(), hint: "The size picked on the Resolution page."),
            A("Screen", "size", "Switch to a resolution", Icons.Monitor, (c, b) => { var p = b.Target.Split('x'); if (p.Length == 2 && int.TryParse(p[0], out int w) && int.TryParse(p[1], out int h)) { if (c.Screens.Yours != null && c.Screens.Yours.W == w && c.Screens.Yours.H == h) c.UseSize(null); else c.UseSize(new ScreenMode(w, h, 0)); } }, false, BindTarget.Size, "Press again to go back."),
            A("Screen", "bright.down", "Darker", Icons.Sun, (c, b) => Tune(c, FilterParam.Brightness, -By(b) / 2, "Brightness"), true),
            A("Screen", "bright.up", "Brighter", Icons.Sun, (c, b) => Tune(c, FilterParam.Brightness, By(b) / 2, "Brightness"), true),
            A("Screen", "night.down", "Less night vision", Icons.Moon, (c, b) => Tune(c, FilterParam.NightVision, -By(b), "Night vision"), true),
            A("Screen", "night.up", "More night vision", Icons.Moon, (c, b) => Tune(c, FilterParam.NightVision, By(b), "Night vision"), true),
            A("Screen", "filter", "Put on a filter", Icons.Sliders, (c, b) => { var p = c.Find(b.Target); if (p == null) return; c.Select(p, fromHotkey: true); if (!c.Settings.FiltersOn) c.SetFiltersOn(true); c.ShowOsd(p.Name, "filter", Theme.Green); }, false, BindTarget.Filter),
            A("Overlays", "stats.style", "Next stats style", Icons.Pulse, (c, b) => { var s = c.Settings.Stats; s.Style = (s.Style + 1) % StatsSettings.Styles.Length; c.StatsEdited(); c.ShowOsd(StatsSettings.Styles[s.Style], "stats style", Theme.Accent); }),
            A("Overlays", "cross.bigger", "Crosshair bigger", Icons.Crosshair, (c, b) => { c.Cross.Set(x => x.Size = Math.Min(4, x.Size * (1 + By(b)))); c.ShowOsd("Crosshair", c.Settings.Crosshair.Size.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "×", Theme.Accent); }, true),
            A("Overlays", "cross.smaller", "Crosshair smaller", Icons.Crosshair, (c, b) => { c.Cross.Set(x => x.Size = Math.Max(.5, x.Size / (1 + By(b)))); c.ShowOsd("Crosshair", c.Settings.Crosshair.Size.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "×", Theme.Accent); }, true),
            A("Overlays", "layout.edit", "Arrange the overlays", Icons.Layout, (c, b) => OverlayEditor.Open(c), hint: "Drag them where you want them."),
            A("Overlays", "notes.toggle", "Notes on / off", Icons.Pencil, (c, b) => { var s = c.Settings.Extras; if (s.Lines.Count == 0) { c.ShowOsd("No notes yet", "write some in " + AppInfo.Name, Theme.Amber); return; } s.Notes = !s.Notes; c.Extras.Sync(); c.SaveSoon(); }),
            A("Overlays", "notes.next", "Tick off the next note", Icons.Check, (c, b) => { string t = c.Extras.TickNext(); c.ShowOsd(t ?? "Everything is ticked off", t != null ? "done" : "", Theme.Green); }),
            A("Overlays", "timer", "Start or stop a timer", Icons.Clock, (c, b) => { var t = c.Settings.Extras.Timers.FirstOrDefault(x => x.Id == b.Target); if (t != null) c.Extras.Toggle(t); }, false, BindTarget.Timer),
            A("Overlays", "pin.front", "Pin the window in front", Icons.Pin, (c, b) => c.Pins.ToggleFront(), hint: "Press it while you're in the window you want over your game."),
            A("Overlays", "pin.hide", "Hide or show pinned windows", Icons.Pin, (c, b) => c.Pins.ToggleHidden()),
            A("Overlays", "pin.through", "Click through pinned windows", Icons.Pin, (c, b) => c.Pins.ToggleThrough()),
            A("Overlays", "pin.less", "Pinned windows more see-through", Icons.Pin, (c, b) => c.Pins.Fade(-By(b)), true),
            A("Overlays", "pin.more", "Pinned windows more solid", Icons.Pin, (c, b) => c.Pins.Fade(By(b)), true),
            A("Overlays", "stream", "Streamer mode on / off", Icons.Live, (c, b) => c.Stream.Toggle(), hint: "Keeps your overlays off a stream."),
            A("Music", "music.toggle", "Play or pause", Icons.Play, (c, b) => c.Extras.Music.Press(0)),
            A("Music", "music.next", "Next song", Icons.Play, (c, b) => c.Extras.Music.Press(1, () => { var s = c.Extras.Music.Now; if (s != null) c.ShowOsd(s.Title, s.Artist, Theme.Accent); })),
            A("Music", "music.back", "Previous song", Icons.Play, (c, b) => c.Extras.Music.Press(-1, () => { var s = c.Extras.Music.Now; if (s != null) c.ShowOsd(s.Title, s.Artist, Theme.Accent); })),
            A("Clips", "clip.save", "Save a clip", Icons.Film, (c, b) => c.Clips.Save(), hint: "The last seconds of your game."),
            A("Clips", "clip.record", "Start or stop recording", Icons.Film, (c, b) => c.Clips.ToggleFile(), hint: "Everything until you press it again."),
            A("Clips", "clip.shot", "Take a picture", Icons.Camera, (c, b) => c.Clips.Shot(), hint: "The game at full size, as a PNG."),
            A("Clips", "clip.minute", "Save the last minute", Icons.Film, (c, b) => c.Clips.Save(60)),
            A("Clips", "clip.short", "Save the last 15 seconds", Icons.Film, (c, b) => c.Clips.Save(15)),
            A("PC", "routine", "Start a routine", Icons.Play, (c, b) => { var r = c.Settings.Routines.List.FirstOrDefault(x => x.Id == b.Target); if (r != null) c.Routines.Run(r); }, false, BindTarget.Routine),
            A("PC", "translate", "Translate text on the screen", Icons.Search, (c, b) => c.Reading.Pick(), hint: "Drag around it."),
            A("PC", "translate.again", "Translate the same spot again", Icons.Search, (c, b) => c.Reading.Again(), hint: "Shows the answer over the game."),
            A("PC", "ready", "Game ready", Icons.Bolt, (c, b) => { c.GameReady(); c.ShowOsd("Ready to play", "", Theme.Green); }, hint: "Filter, crosshair and boost."),
            A("PC", "focus", "Focus mode on / off", Icons.Shield, (c, b) => { var f = c.Settings.Focus; f.On = !f.On; c.Focus.Sync(); c.SaveSoon(); c.ShowOsd(f.On ? "Focus mode on" : "Focus mode off", "", f.On ? Theme.Green : Theme.TextMuted); }, hint: "Windows key, pop-ups and notifications."),
            A("PC", "dim", "Dim the other screens", Icons.Monitor, (c, b) => { var f = c.Settings.Focus; f.Dim = f.Dim > 0 ? 0 : 80; c.Focus.Sync(); c.SaveSoon(); c.ShowOsd(f.Dim > 0 ? "Other screens dimmed" : "Other screens back", "", f.Dim > 0 ? Theme.Green : Theme.TextMuted); }, hint: "Only while a game is in front."),
            A("PC", "vision", "Color vision on / off", Icons.Drop, (c, b) => { var s = c.Settings; if (s.ColorVision != ColorVision.Off) { lastVision = s.ColorVision; c.SetColorVision(ColorVision.Off, s.ColorVisionStrength); } else c.SetColorVision(lastVision, s.ColorVisionStrength); c.ShowOsd(s.ColorVision == ColorVision.Off ? "Color vision off" : SettingsPage.ColorVisionName(s.ColorVision), "", Theme.Accent); }, hint: "The color-blind filter from Settings."),
            A("PC", "power", "Full power on / off", Icons.Gauge, (c, b) => { c.SetBoostPower(!c.Settings.BoostPower); c.ShowOsd(c.Settings.BoostPower ? "Full power while you play" : "Full power off", "", c.Settings.BoostPower ? Theme.Green : Theme.TextMuted); }),
        };
        static ColorVision lastVision = ColorVision.GreenWeak;
        public static KeyAction Find(string id) => All.FirstOrDefault(a => a.Id == id);

        static int last;
        public static void Run(AppController c, KeyBind b)
        {
            var a = Find(b.Action); if (a == null) return;
            if (a.Repeat && unchecked(Environment.TickCount - last) < 25 && Native.IsWindows) return; // held down: don't fall behind
            try { a.Do(c, b); } catch (Exception ex) { Program.Log(ex, quiet: true); }
            last = Environment.TickCount; c.RaiseChanged();
        }

        /// <summary>"Discord down", "Load Focus", "Stretched on / off".</summary>
        public static string Title(AppController c, KeyBind b)
        {
            var a = Find(b.Action); if (a == null) return "";
            switch (a.Target)
            {
                case BindTarget.App: return a.Id == "app.mute" ? "Mute " + WindowsSound.TitleOf(b.Target) : WindowsSound.TitleOf(b.Target) + " " + a.Name.ToLowerInvariant();
                case BindTarget.Mix: return "Mix: " + (c.Settings.Sound.Mixes.FirstOrDefault(m => m.Id == b.Target)?.Name ?? "deleted");
                case BindTarget.Size: return "Resolution " + b.Target.Replace("x", " × ");
                case BindTarget.Routine: return "Start " + (c.Settings.Routines.List.FirstOrDefault(r => r.Id == b.Target)?.Name ?? "a deleted routine");
                case BindTarget.Timer: return "Timer: " + (c.Settings.Extras.Timers.FirstOrDefault(t => t.Id == b.Target)?.Name ?? "deleted");
                case BindTarget.Filter: return "Filter: " + (c.Find(b.Target)?.Name ?? "deleted");
                default: return a.Name;
            }
        }
    }

    // ================================================================== page

    public sealed class BindRow : Row
    {
        readonly KeyBind b; readonly KeyAction a; readonly Button less, more, del; readonly KeyBindButton key;
        public BindRow(KeyBind bind, Action removed)
        {
            b = bind; a = KeyActions.Find(b.Action); H = 60; var c = Ui.Form.Ctl;
            void Step(int d) { b.Amount = Math.Max(1, Math.Min(50, b.Amount < 5 || b.Amount == 5 && d < 0 ? b.Amount + d : b.Amount + d * 5)); c.SaveSoon(); Ui.Invalidate(); }
            if (a.Amount) { less = Add(new Button { Text = "−", Style = BtnStyle.Ghost, Radius = 8, OnClick = () => Step(-1) }); more = Add(new Button { Text = "+", Style = BtnStyle.Ghost, Radius = 8, OnClick = () => Step(1) }); }
            key = Add(new KeyBindButton { Get = () => b.Key, Set = k => c.SetBindKey(b, k) });
            del = Add(new Button { Icon = Icons.Trash, Style = BtnStyle.Ghost, IconSize = 16, Radius = 9, Hint = "Remove", OnClick = () => { c.Settings.Binds.Remove(b); c.RegisterHotkeys(); c.SaveSoon(); removed(); } });
        }
        public KeyBindButton Key => key;
        public override void Layout(RectangleF r)
        {
            Bounds = r; float y = r.Y + (r.Height - 36 * S) / 2, x = r.Right;
            del.Bounds = new RectangleF(x - 34 * S, y + S, 34 * S, 34 * S); x -= 40 * S;
            key.Bounds = new RectangleF(x - 164 * S, y, 164 * S, 36 * S); x -= 174 * S;
            if (less == null) return;
            more.Bounds = new RectangleF(x - 26 * S, y + 4 * S, 26 * S, 28 * S); less.Bounds = new RectangleF(x - 96 * S, y + 4 * S, 26 * S, 28 * S);
        }
        protected override void PaintSelf(Graphics g)
        {
            var r = Bounds; float s = 19 * S; a.Icon(g, new RectangleF(r.X, r.Y + (r.Height - s) / 2, s, s), b.Key.IsEmpty ? Theme.TextDim : Theme.Accent);
            float x = r.X + 32 * S, w = (less != null ? less.Bounds.X : key.Bounds.X) - x - 8 * S; string d = b.Key.IsEmpty ? "No key yet" : a.Hint; bool two = !string.IsNullOrEmpty(d);
            Theme.Txt(g, KeyActions.Title(Ui.Form.Ctl, b), Theme.F(14), Theme.Text, new RectangleF(x, r.Y + (two ? 10 : 0) * S, w, two ? 21 * S : r.Height));
            if (two) Theme.Txt(g, d, Theme.F(12), b.Key.IsEmpty ? Theme.Amber : Theme.TextMuted, new RectangleF(x, r.Y + 31 * S, w, 18 * S));
            if (less != null) Theme.Txt(g, b.Amount + "%", Theme.F(12.5f, semibold: true), Theme.Text, new RectangleF(less.Bounds.Right, r.Y, more.Bounds.X - less.Bounds.Right, r.Height), Theme.H.Center);
        }
    }

    public sealed class KeysPage : FlowPage
    {
        public KeysPage() { Title = "Keybinds"; Subtitle = "A key for almost anything in here, working while you play."; Split = 0.58f; }
        static List<KeyBind> Binds => Ctl.Settings.Binds;

        void AddBind(string action, string target = "")
        {
            var b = new KeyBind { Action = action, Target = target }; Binds.Add(b); Ctl.SaveSoon(); Rebuild();
            var row = FindRow(this, b); if (row != null) Ui.Form.BeginKeyCapture(row); // straight on to pressing the key
        }
        static KeyBindButton FindRow(Widget w, KeyBind b) { foreach (var c in w.Children) { if (c is BindRow r && r.Key.Get() == b.Key) return r.Key; var f = FindRow(c, b); if (f != null) return f; } return null; }

        public static void AddMenu(Button at, Action<string, string> pick)
        {
            var m = Ui.Form.NewMenu(); var c = Ctl;
            ToolStripMenuItem Sub(string n) { var i = new ToolStripMenuItem(n); i.DropDown.Renderer = m.Renderer; i.DropDown.BackColor = m.BackColor; i.DropDown.ForeColor = m.ForeColor; i.DropDown.Font = m.Font; ((ToolStripDropDownMenu)i.DropDown).ShowImageMargin = false; return i; }
            ToolStripMenuItem Leaf(string n, string id, string target) { var i = new ToolStripMenuItem(n) { ForeColor = m.ForeColor }; i.Click += (s, e) => pick(id, target); return i; }
            foreach (var group in KeyActions.All.GroupBy(a => a.Group))
            {
                var top = Sub(group.Key); top.ForeColor = m.ForeColor;
                if (group.Key == "One app")
                {
                    var names = (c.Sound.Sys.Apps() ?? new List<SoundApp>()).Where(a => !a.System).Select(a => a.Program).Concat(c.Settings.Sound.Keep).Concat(new[] { "Discord", "Spotify" }).Distinct(StringComparer.OrdinalIgnoreCase).Take(16);
                    foreach (var n in names) { var app = Sub(WindowsSound.TitleOf(n)); app.ForeColor = m.ForeColor; foreach (var a in group) app.DropDownItems.Add(Leaf(a.Name, a.Id, n)); top.DropDownItems.Add(app); }
                }
                else foreach (var a in group)
                {
                    if (a.Target == BindTarget.None) { top.DropDownItems.Add(Leaf(a.Name, a.Id, "")); continue; }
                    var list = a.Target == BindTarget.Mix ? c.Settings.Sound.Mixes.Select(x => (x.Name, x.Id)) : a.Target == BindTarget.Filter ? c.AllProfiles().Select(p => (p.Name, p.Id)) : a.Target == BindTarget.Routine ? c.Settings.Routines.List.Select(x => (x.Name, x.Id)) : a.Target == BindTarget.Timer ? c.Settings.Extras.Timers.Select(t => (t.Name, t.Id)) : ResolutionPage.ModesOf(c).Take(70).Select(x => (x.Name + "   " + x.Shape + (x.Custom ? "   custom" : ""), x.W + "x" + x.H));
                    if (a.Target == BindTarget.Mix) { foreach (var (n, id) in list) top.DropDownItems.Add(Leaf(n, a.Id, id)); if (top.DropDownItems.Count == 0) top.DropDownItems.Add(new ToolStripMenuItem("Save a mix on the Sound page first") { Enabled = false }); continue; }
                    var sub = Sub(a.Name); sub.ForeColor = m.ForeColor; foreach (var (n, id) in list) sub.DropDownItems.Add(Leaf(n, a.Id, id)); if (sub.DropDownItems.Count > 0) top.DropDownItems.Add(sub);
                }
                m.Items.Add(top);
            }
            Ui.Form.ShowMenu(m, new PointF(at.Bounds.X, at.Bounds.Bottom + 4 * S));
        }

        protected override void BuildCards()
        {
            var mine = Card(0, "Yours", "Your keybinds", Icons.Keyboard, Theme.Accent); Button add = null;
            add = new Button { Text = "Add", Icon = Icons.Plus, IconSize = 14, Style = BtnStyle.Primary, OnClick = () => AddMenu(add, (id, t) => AddBind(id, t)) };
            mine.AddRow(new ControlRow("New keybind", () => "Pick what it does, then press the key.", add, 104, 38));
            foreach (var b in Binds) mine.AddRow(new BindRow(b, Rebuild));
            if (Binds.Count == 0)
                foreach (var (id, t, d) in new[] { ("main.down", "Everything down", "Lowers all sound at once."), ("main.up", "Everything up", "And back up."), ("others.down", "Everything but the game down", "Music and chat, not footsteps."), ("mic.mute", "Mute the microphone", "In every app at once.") })
                { var x = id; mine.AddRow(new ControlRow(t, () => d, new Button { Text = "Set a key", Style = BtnStyle.Secondary, OnClick = () => AddBind(x) }, 110, 36)); }
            mine.FooterNote = () => "Hold a volume key and it keeps going. A key set here belongs to " + AppInfo.Name + " while it runs, so pick ones your game doesn't use, like Ctrl or Alt with a number. " + (Ctl.HotkeyFailures.Count > 0 ? "Already used by another app: " + string.Join(", ", Ctl.HotkeyFailures) + "." : "");

            var s = Ctl.Settings; ControlRow K(string t, string d, Func<Hotkey> get, string which) => new ControlRow(t, d == null ? null : (Func<string>)(() => d), new KeyBindButton { Get = get, Set = k => Ctl.SetGlobalKey(which, k) }, 164, 36);
            var basic = Card(1, "Built in", "Basics", Icons.Pad, Theme.Blue);
            basic.AddRow(K("Quick menu", "The panel over your game.", () => s.Quick.Key, "menu"));
            basic.AddRow(K("Filters on / off", null, () => s.ToggleFiltersKey, "filters"));
            basic.AddRow(K("Next filter", null, () => s.NextProfileKey, "next"));
            basic.AddRow(K("Stats overlay", s.Stats.Used ? null : "Works once you've switched it on.", () => s.Stats.ToggleKey, "stats"));
            basic.AddRow(K("Save a clip", s.Clips.Used ? null : "Works once you've switched clips on.", () => s.Clips.Key, "clip"));
            basic.AddRow(K("Only the game loud", s.Sound.Used ? null : "Works once you've used it on the Sound page.", () => s.Sound.QuietKey, "quiet"));
            basic.AddRow(K("Show / hide " + AppInfo.Name, null, () => s.ShowWindowKey, "window"));
            var cr = Card(1, "Built in", "Crosshair", Icons.Crosshair, Theme.Green);
            cr.AddRow(K("Crosshair on / off", s.Crosshair.Picked ? null : "Works once you've picked a crosshair.", () => s.Crosshair.ToggleKey, "crosshair"));
            cr.AddRow(K("Next crosshair", null, () => s.Crosshair.NextKey, "crosshair-next"));
            cr.AddRow(K("Previous crosshair", null, () => s.Crosshair.PrevKey, "crosshair-prev"));
        }
    }

    // ================================================================== resolution

    public sealed class ResolutionPage : FlowPage
    {
        public ResolutionPage() { Title = "Resolution"; Subtitle = "Stretched or lower for playing, back to normal with one click or key."; Ctl.Screens.Switched += Done; Ui.Form.Activated += Back; }
        void Done() { if (Ui.Form.Current == PageId.Screen) { Ui.Form.Blend(); Rebuild(); } }
        static ScreenSettings T => Ctl.Settings.Screen;
        static string device = "", shape = ""; static List<ScreenMode> modes; static string modesOf;

        public static string Device(AppController c) { var l = c.Screens.Sys.Monitors(); if (!l.Any(m => m.device == device)) device = l.Count > 0 ? l[0].device : ""; return device; }
        public static List<ScreenMode> ModesOf(AppController c)
        {
            string d = Device(c); if (modes != null && modesOf == d) return modes;
            try { modes = c.Screens.Sys.Modes(d); } catch (Exception ex) { Program.Log(ex, quiet: true); modes = new List<ScreenMode>(); }
            modesOf = d; return modes;
        }
        public static void Forget() => modes = null;
        /// <summary>Why a size didn't work, with what to do about it when it's one of your own.</summary>
        public static string Refused(AppController c, ScreenMode m) => ModesOf(c).Any(x => x.Hidden && x.W == m.W && x.H == m.H) ? "Windows doesn't offer " + m.Name + " yet. Tick it in the NVIDIA panel, under Customize" : "Your monitor didn't accept " + m.Name;

        /// <summary>You may just have added one in the NVIDIA panel and come back.</summary>
        void Back(object o, EventArgs e) { if (Ui.Form.Current == PageId.Screen) { Forget(); Check(); } }
        void Check() { if (Ui.Form.Current == PageId.Screen && !Ctl.Screens.Busy && Of(ModesOf(Ctl)) != built) Rebuild(); }
        static string Of(List<ScreenMode> l) => string.Join(",", l.Select(m => m.W + "x" + m.H + "@" + m.Hz + m.Custom + m.Hidden)); string built = ""; bool away;
        bool every;

        /// <summary>Switches, and the first time asks whether it looks right, going back by itself when nobody answers.</summary>
        public static void SwitchTo(ScreenMode m, string dev, Action<bool> kept = null)
        {
            var c = Ui.Form.Ctl; if (c.Screens.Busy) return;
            if (m == null) { c.UseSize(null, dev); return; }
            string key = dev + "|" + m.W + "x" + m.H + "@" + m.Hz + "/" + c.Settings.Screen.Fill;
            c.UseSize(m, dev, ok =>
            {
                if (!ok) { Ui.Form.ShowToast(Refused(c, m)); kept?.Invoke(false); return; }
                if (c.Settings.Screen.Good.Contains(key)) { kept?.Invoke(true); return; }
                Ui.Form.OpenDialog(new KeepDialog("Does " + m.Name + " look right?", "If you can't see this well, just wait.", 12, k => { if (k) { c.Settings.Screen.Good.Add(key); c.SaveSoon(); } else c.UseSize(null, dev); kept?.Invoke(k); }) { OkText = "Looks good" });
            });
        }

        void Pick(ScreenMode m) { var normal = Ctl.Screens.Sys.Normal(Device(Ctl)); if (normal != null && normal.W == m.W && normal.H == m.H) { SwitchTo(null, Device(Ctl)); return; } T.W = m.W; T.H = m.H; if (T.Hz > 0 && !Ctl.Screens.Sys.Rates(Device(Ctl), m.W, m.H).Contains(T.Hz)) T.Hz = 0; Ctl.SaveSoon(); SwitchTo(new ScreenMode(m.W, m.H, T.Hz), Device(Ctl)); Rebuild(); }

        sealed class Hero : Widget
        {
            readonly Button go, back; readonly ScreenMode now, normal;
            public Hero()
            {
                try { now = Ctl.Screens.Sys.Current(Device(Ctl)); normal = Ctl.Screens.Sys.Normal(Device(Ctl)); } catch { }
                back = Add(new Button { Text = "Back to normal", Icon = Icons.Reset, IconSize = 15, Style = BtnStyle.Primary, OnClick = () => SwitchTo(null, Device(Ctl)) });
                go = Add(new Button { TextFn = () => T.Picked ? "Switch to " + new ScreenMode(T.W, T.H, 0).Name : "Pick a size below", Icon = Icons.Stretch, IconSize = 16, Style = BtnStyle.Primary, EnabledWhen = () => T.Picked && !Ctl.Screens.Busy, OnClick = () => SwitchTo(new ScreenMode(T.W, T.H, T.Hz), Device(Ctl)) });
                back.Visible = Ctl.Screens.Wanted != null; go.Visible = !back.Visible;
            }
            public void Layout(RectangleF r) { Bounds = r; var b = new RectangleF(r.Right - 28 * S - 214 * S, r.Y + (r.Height - 42 * S) / 2, 214 * S, 42 * S); go.Bounds = back.Bounds = b; }
            protected override void PaintSelf(Graphics g)
            {
                var r = Bounds; Theme.Card(g, r, 20); if (now == null || normal == null) return;
                // the monitor, with what's shown on it
                float mh = r.Height - 56 * S, mw = Math.Min(210 * S, mh * normal.W / normal.H), my = r.Y + 20 * S, mx = r.X + 30 * S; var m = new RectangleF(mx, my, mw, mh);
                Theme.FillRound(g, m, 9 * S, Theme.Black(120)); float ratio = Anim.To(this, "w", now.W / (float)now.H, 7f), full = normal.W / (float)normal.H, iw = T.Fill == Fill.KeepShape && ratio < full ? (mw - 10 * S) * ratio / full : mw - 10 * S;
                var pic = new RectangleF(m.X + (mw - iw) / 2, m.Y + 5 * S, iw, mh - 10 * S); using (var b = Theme.Gradient(pic, Theme.WithAlpha(Theme.Accent, 120), Theme.WithAlpha(Theme.AccentEnd, 50), 35f)) Theme.FillRound(g, pic, 5 * S, b);
                float cell = Math.Max(6 * S, pic.Height / 5), sx = full / Math.Max(.1f, ratio); if (T.Fill == Fill.KeepShape) sx = 1; // squares show how much it's stretched
                using (var p = new Pen(Theme.WithAlpha(Theme.OnAccent, 70), 1)) { for (float x = pic.X + cell * sx; x < pic.Right - 2; x += cell * sx) g.DrawLine(p, x, pic.Y, x, pic.Bottom); for (float y = pic.Y + cell; y < pic.Bottom - 2; y += cell) g.DrawLine(p, pic.X, y, pic.Right, y); }
                Theme.StrokeRound(g, m, 9 * S, Theme.WithAlpha(Theme.Accent, 150), Math.Max(1, 1.5f * S)); Theme.FillRound(g, new RectangleF(m.X + mw / 2 - 26 * S, m.Bottom + 6 * S, 52 * S, 4 * S), 2 * S, Theme.WithAlpha(Theme.Accent, 110));
                bool off = now.W != normal.W || now.H != normal.H; float tx = m.Right + 28 * S, tw = go.Bounds.X - tx - 16 * S;
                Theme.Txt(g, Ctl.Screens.Busy ? "SWITCHING" : Ctl.Screens.Games != null ? "SET BY " + GameWatch.Pretty(Ctl.Runs.Running).ToUpperInvariant() : off ? "CHANGED" : "NORMAL", Theme.F(11, semibold: true), off ? Theme.Accent : Theme.TextMuted, new RectangleF(tx, r.Y + 28 * S, tw, 16 * S));
                Theme.Txt(g, now.Name, Theme.F(27, semibold: true), Theme.Text, new RectangleF(tx, r.Y + 45 * S, tw, 36 * S));
                Theme.Txt(g, string.Join("  ·  ", new[] { now.Shape, now.Hz > 1 ? now.Hz + " Hz" : "", off ? "normally " + normal.Name : "" }.Where(t => t.Length > 0)), Theme.F(13.5f), Theme.TextMuted, new RectangleF(tx, r.Y + 82 * S, tw, 22 * S));
            }
        }

        sealed class SizeTile : Widget
        {
            public ScreenMode M; public bool Now, Picked, Normal; public Action Go; public Action<PointF> More;
            public override bool Interactive => true; public override void Click() => Go(); public override void RightClick(PointF p) => More(p);
            public override string Tooltip => M.Hidden ? "Tick it in the NVIDIA panel: Change resolution, Customize" : Normal ? "Your normal resolution" : "Click to switch. Right-click for more";
            protected override void PaintSelf(Graphics g)
            {
                var r = Bounds; float h = HoverT, t = Anim.To(this, "on", Now ? 1 : 0, 12f);
                Theme.FillRound(g, r, 13 * S, Theme.Surface); if (t > 0) Theme.FillRound(g, r, 13 * S, Theme.WithAlpha(Theme.Accent, (int)(52 * t))); if (h > 0) Theme.FillRound(g, r, 13 * S, Theme.White((int)(10 * h)));
                Theme.StrokeRound(g, r, 13 * S, Theme.Mix(Picked ? Theme.WithAlpha(Theme.Accent, 130) : Theme.Border, Theme.Accent, Math.Max(t, h * .3f)), Math.Max(1, S));
                float bh = 25 * S, bw = bh * M.W / M.H, bx = r.X + 16 * S; var box = new RectangleF(bx, r.Y + (r.Height - bh) / 2, bw, bh); Theme.StrokeRound(g, box, 3 * S, Theme.Mix(Theme.TextMuted, Theme.Accent, Math.Max(t, Picked ? .8f : 0)), Math.Max(1, 1.5f * S));
                float tx = r.X + 16 * S + 50 * S + 14 * S; Theme.Txt(g, M.Name, Theme.F(14, semibold: true), M.Hidden ? Theme.TextMuted : Theme.Text, new RectangleF(tx, r.Y + 12 * S, r.Right - tx - 8 * S, 20 * S));
                if (M.Custom) { float d = 7 * S; using (var b = new SolidBrush(Theme.WithAlpha(Theme.Green, M.Hidden ? 90 : 255))) g.FillEllipse(b, r.Right - 14 * S - d / 2, r.Y + 14 * S - d / 2, d, d); }
                Theme.Txt(g, (M.Shape.Length > 0 ? M.Shape + "  ·  " : "") + (Normal ? "your normal" : M.Hidden ? "off in NVIDIA" : M.Hz > 1 ? "up to " + M.Hz + " Hz" : ""), Theme.F(12), Theme.TextMuted, new RectangleF(tx, r.Y + 32 * S, r.Right - tx - 8 * S, 18 * S));
            }
        }

        sealed class TopPart : Widget
        {
            readonly Hero hero; readonly List<SizeTile> tiles; readonly List<(string t, Button b)> chips;
            public TopPart(Hero h, List<(string t, Button b)> c, List<SizeTile> t) { hero = Add(h); chips = c; tiles = t; foreach (var x in c) Add(x.b); foreach (var x in t) Add(x); }
            const float HeroH = 148, Bar = 50, TileH = 62;
            int Cols(float w) => Math.Max(3, (int)((w + 10 * S) / (208 * S)));
            public float Measure(float w) => (HeroH + 14 + Bar) * S + ((tiles.Count + Cols(w) - 1) / Cols(w)) * (TileH + 10) * S;
            public void Layout(RectangleF r)
            {
                Bounds = r; hero.Layout(new RectangleF(r.X, r.Y, r.Width, HeroH * S)); float x = r.X, y = r.Y + (HeroH + 14) * S;
                foreach (var (t, c) in chips) { float w = Theme.Measure(t, Theme.F(13.5f, true)).Width + 30 * S; c.Bounds = new RectangleF(x, y, w, 34 * S); x += w + 8 * S; }
                y += Bar * S; int n = Cols(r.Width); float tw = (r.Width - (n - 1) * 10 * S) / n; for (int i = 0; i < tiles.Count; i++) tiles[i].Bounds = new RectangleF(r.X + i % n * (tw + 10 * S), y + i / n * (TileH + 10) * S, tw, TileH * S);
            }
        }

        protected override void BuildCards()
        {
            var c = Ctl; string dev = Device(c); var all = ModesOf(c); built = Of(all); ScreenMode now = null, normal = null; try { now = c.Screens.Sys.Current(dev); normal = c.Screens.Sys.Normal(dev); } catch { }
            var shapes = all.Select(m => m.Shape).Where(s => s.Length > 0).GroupBy(s => s).OrderByDescending(g => g.Count()).Select(g => g.Key).Take(6).ToList(); if (shape.Length > 0 && !(shape == "yours" ? all.Any(m => m.Custom) : shapes.Contains(shape))) shape = "";
            var chips = new List<(string, Button)>(); void Chip(string t, bool on, Action a) => chips.Add((t, new Button { Text = t, Style = BtnStyle.Subtle, Radius = 17, SelectedWhen = () => on, OnClick = a }));
            var mons = c.Screens.Sys.Monitors(); if (mons.Count > 1) foreach (var (d, n) in mons) Chip(n, d == dev, () => { device = d; Rebuild(); });
            Chip("All sizes", shape == "", () => { shape = ""; Rebuild(); }); if (all.Any(m => m.Custom)) Chip("Your custom ones", shape == "yours", () => { shape = "yours"; Rebuild(); }); foreach (var s in shapes) { var x = s; Chip(x, shape == x, () => { shape = x; Rebuild(); }); }
            var seen = all.Where(m => shape.Length == 0 || (shape == "yours" ? m.Custom : m.Shape == shape)).ToList(); if (seen.Count > 30) Chip(every ? "Show fewer" : "Show all " + seen.Count, every, () => { every = !every; Rebuild(); });
            var tiles = seen.Take(every ? 400 : 30).Select(m => new SizeTile { M = m, Now = now != null && now.W == m.W && now.H == m.H, Normal = normal != null && normal.W == m.W && normal.H == m.H, Picked = T.W == m.W && T.H == m.H, Go = () => Pick(m), More = at => Menu(m, at) }).ToList();
            var top = new TopPart(new Hero(), chips, tiles); SetTop(top, top.Measure, top.Layout);

            var opt = Card(0, "How", "Picture", Icons.Monitor, Theme.Accent);
            opt.AddRow(new ChoiceRow("When the shape is different", 3, 34, 3, i => new[] { "Stretch to fill", "Black bars", "Leave it" }[i], i => (int)T.Fill == i, i => { T.Fill = (Fill)i; Ctl.SaveSoon(); if (Ctl.Screens.Yours != null) { var y = Ctl.Screens.Yours; Ctl.UseSize(null, null, ok => SwitchTo(y, Device(Ctl))); } Rebuild(); }));
            opt.AddRow(new ControlRow("Refresh rate", () => T.Picked ? "For " + new ScreenMode(T.W, T.H, 0).Name + "." : "For the size you pick.", Picker(() => T.Hz > 0 ? T.Hz + " Hz" : "Same as now", () => new (string, bool, Action)[] { ("Same as now, or the closest", T.Hz == 0, () => Rate(0)) }.Concat((T.Picked ? Ctl.Screens.Sys.Rates(Device(Ctl), T.W, T.H) : new List<int>()).Select(h => (h + " Hz", T.Hz == h, (Action)(() => Rate(h)))))), 170, 38));
            opt.AddRow(SwitchRow("Normal while you alt-tab", () => "When a game changed the resolution, your desktop goes back to normal after a moment outside it.", () => T.DesktopNormal, v => { T.DesktopNormal = v; Ctl.SaveSoon(); }));
            var kb = Ctl.Settings.Binds.FirstOrDefault(b => b.Action == "size.toggle");
            opt.AddRow(new ControlRow("Key", () => "Switches between normal and " + (T.Picked ? new ScreenMode(T.W, T.H, 0).Name : "the size you pick") + ".", new KeyBindButton { Get = () => Ctl.Settings.Binds.FirstOrDefault(b => b.Action == "size.toggle")?.Key ?? new Hotkey(), Set = k => { var b = Ctl.Settings.Binds.FirstOrDefault(x => x.Action == "size.toggle"); if (b == null) Ctl.Settings.Binds.Add(b = new KeyBind { Action = "size.toggle" }); Ctl.SetBindKey(b, k); } }, 164, 36));
            opt.FooterNote = () => "Nothing is saved in Windows: a restart always brings your normal resolution back, and so does closing " + AppInfo.Name + ".";

            var mon = Card(1, "The monitor itself", "Brightness and HDR", Icons.Sun, Theme.Amber);
            if (screens == null) mon.AddRow(new ControlRow("Asking your monitor…", null, new Label(), 1, 1));
            else foreach (var x in screens)
                {
                    var m = x; if (screens.Count > 1 && m.Bright >= 0) mon.AddRow(new ControlRow(m.Name, null, new Label(), 1, 1));
                    if (m.Bright >= 0) mon.AddRow(new SliderRow("Brightness", 0, 100, 50, 1, () => m.Bright, v => { m.Bright = (int)v; Ctl.Monitors.SetBright(m.Device, m.Bright); Ui.Invalidate(); }, v => Math.Round(v) + "%", SliderLook.Accent));
                    if (m.Contrast >= 0) mon.AddRow(new SliderRow("Contrast", 0, 100, 50, 1, () => m.Contrast, v => { m.Contrast = (int)v; Ctl.Monitors.SetContrast(m.Device, m.Contrast); Ui.Invalidate(); }, v => Math.Round(v) + "%", SliderLook.Accent));
                    if (m.Bright < 0) mon.AddRow(new ControlRow(m.Name, () => "Doesn't let programs change its brightness. Some monitors have a DDC/CI switch in their own menu for that.", new Label(), 1, 1));
                    if (m.HasHdr) mon.AddRow(SwitchRow("HDR", () => "The same as Windows' own switch. Each game can have its own on the Games page.", () => m.Hdr, v => { if (Ctl.Monitors.SetHdr(m.Device, v)) m.Hdr = v; else Ui.Form.ShowToast("Windows didn't allow that change"); }));
                }
            mon.FooterNote = () => "These are the monitor's own settings, like its buttons. They stay until you change them, and add to your filter. Dimming the other screens while you play is on the Focus page.";

            var gm = Card(1, "Games", "Only while you play", Icons.Pad, Theme.Blue);
            foreach (var g in Ctl.Settings.Games.Take(6)) { var n = g; gm.AddRow(new ControlRow(GameWatch.Pretty(n), () => "Switches when it opens, back when it closes.", GamesPage.SizePicker(n, Rebuild), 170, 38)); }
            if (Ctl.Settings.Games.Count == 0) gm.AddRow(new ControlRow("No games yet", () => "Add one on the Games page.", new Button { Text = "Games", Style = BtnStyle.Secondary, OnClick = () => Ui.Form.ShowPage(PageId.Games) }, 96, 36));
            gm.FooterNote = () => "A game in exclusive fullscreen picks its own resolution, so choose the same one in its settings. Borderless and windowed follow this one.";
            if (all.Any(m => m.Custom)) { var own = Card(1, "NVIDIA", "Your custom resolutions", Icons.Info, Theme.Green); int off = all.Count(m => m.Hidden), on = all.Count(m => m.Custom) - off; own.AddRow(new ControlRow(on + off == 1 ? "1 found" : on + off + " found", () => "They have a green dot and come first here, on the Games page and in Keybinds." + (off > 0 ? " " + (off == 1 ? "One is" : off + " are") + " switched off: tick " + (off == 1 ? "it" : "them") + " in the NVIDIA panel under Change resolution, Customize." : ""), new Button { Text = "Look again", Style = BtnStyle.Secondary, OnClick = () => { Forget(); Rebuild(); } }, 118, 38)); }
            else if (!all.Any(m => m.W == 1440 && m.H == 1080) || !all.Any(m => m.W == 1280 && m.H == 960))
            {
                var miss = Card(1, "Missing one?", "Sizes your monitor doesn't list", Icons.Info, Theme.Amber);
                miss.AddRow(new ControlRow("Add it in the NVIDIA panel", () => "Change resolution, Customize, Create custom resolution, then type for example 1440 × 1080. It shows up here afterwards.", new Button { Text = "Look again", Style = BtnStyle.Secondary, OnClick = () => { Forget(); Rebuild(); } }, 110, 36));
            }
        }
        static List<MonitorInfo> screens; bool asked;
        void AskMonitors() { asked = true; if (!Native.IsWindows) { if (screens == null) { screens = Ctl.Monitors.List(); Rebuild(); } return; } var sys = Ctl.Monitors; BoostPage.Work(() => { var l = sys.List(); return () => { screens = l; if (Ui.Form.Current == PageId.Screen) Rebuild(); }; }); }
        public override void Paint(Graphics g) { if (!asked) AskMonitors(); if (away) { away = false; if (Native.IsWindows) Ui.Form.BeginInvoke(new Action(Check)); } base.Paint(g); }
        public static void DemoMonitors() => screens = null;
        void Rate(int hz) { T.Hz = hz; Ctl.SaveSoon(); if (Ctl.Screens.Yours != null && T.Picked) SwitchTo(new ScreenMode(T.W, T.H, hz), Device(Ctl)); Rebuild(); }

        void Menu(ScreenMode m, PointF at)
        {
            var menu = Ui.Form.NewMenu();
            menu.Items.Add("Switch to it", null, (a, b) => Pick(m));
            menu.Items.Add("Pick it for the key, without switching", null, (a, b) => { T.W = m.W; T.H = m.H; T.Hz = 0; Ctl.SaveSoon(); Rebuild(); });
            foreach (var g in Ctl.Settings.Games.Take(5)) { var n = g; menu.Items.Add("Use it for " + GameWatch.Pretty(n), null, (a, b) => { var s = Ctl.Runs.SetupFor(n); s.Width = m.W; s.Height = m.H; s.Hz = 0; Ctl.SetupEdited(s); Ui.Form.ShowToast(GameWatch.Pretty(n) + " now uses " + m.Name); Rebuild(); }); }
            Ui.Form.ShowMenu(menu, at);
        }
        public override void Release() { Ctl.Screens.Switched -= Done; Ui.Form.Activated -= Back; Forget(); }
        public override void Left() { away = true; Forget(); }
    }
}
