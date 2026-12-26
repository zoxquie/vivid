using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace Vivid
{
    /// <summary>One part of the app with its switch, what it does right now and what it still needs.</summary>
    public sealed class Switchable
    {
        public string Id = "", Name = ""; public PageId Page; public Icons.Drawer Icon; public Func<bool> On; public Action<bool> Set;
        /// <summary>One sentence: what it does right now, or what's missing while it's off.</summary>
        public Func<string> Say;
        /// <summary>Why it can't do its job although it's on. Empty when nothing is in the way.</summary>
        public Func<string> Needs = () => "";
        public Func<bool> Can = () => true;
        /// <summary>You gave it a key or your own settings, so it's probably off by accident.</summary>
        public bool Ready; public string Short = "";
    }

    /// <summary>Everything that can be on or off, in one list. "Why doesn't this work?" is often "it's switched off".</summary>
    public static class Switches
    {
        public static List<Switchable> All(AppController c)
        {
            var s = c.Settings; var l = new List<Switchable>(); var inv = CultureInfo.InvariantCulture; string game = c.GameNames;
            void Add(string id, string name, PageId page, Icons.Drawer icon, Func<bool> on, Action<bool> set, Func<string> yes, Func<string> no, Func<string> needs = null, Func<bool> can = null, bool ready = false, string brief = "")
                => l.Add(new Switchable { Id = id, Name = name, Page = page, Icon = icon, On = on, Set = v => { set(v); c.SaveSoon(); c.RaiseChanged(); }, Say = () => on() ? yes() : no(), Needs = () => on() && needs != null ? needs() ?? "" : "", Can = can ?? (() => true), Ready = ready, Short = brief.Length > 0 ? brief : char.ToLowerInvariant(name[0]) + name.Substring(1) });
            string Key(Hotkey k, string then, string none) => k == null || k.IsEmpty ? none : k + " " + then;

            Add("filters", "Filters", PageId.Filters, Icons.Sliders, () => c.FilterSwitch, v => c.SetFiltersOn(v), () => c.Waiting ? "Waits until " + game + " is in front." : c.OnScreen.Name + " is on your screen.", () => "Your screen has its normal colors.", () => c.Waiting ? "" : c.Engine.Health == EngineHealth.Error || c.Engine.Health == EngineHealth.Warning ? c.Engine.StatusTitle + "." : "");
            Add("crosshair", "Crosshair", PageId.Crosshair, Icons.Crosshair, () => c.CrosshairSwitch, v => c.Cross.SetOn(v), () => c.Cross.OnScreen ? c.Cross.ShownName + " is in the middle of your screen." : "Waits until " + game + " is in front.", () => s.Crosshair.Picked ? s.Crosshair.Name + " is picked, but not shown." : "None picked yet. Switching it on starts with a simple one.");
            var q = s.Quick; Add("quick", "Quick menu", PageId.Quick, Icons.List, () => q.On, v => { q.On = v; c.RegisterHotkeys(); }, () => Key(q.Key, "opens it over your game.", ""), () => Key(q.Key, "does nothing while this is off.", "Filters, crosshair and volumes without leaving the game."), () => q.Key.IsEmpty ? "It has no key yet." : Taken(c, "Quick menu", q.Key), null, !q.Key.IsEmpty && !q.Key.SameAs(new QuickSettings().Key), "quick menu" + (q.Key.IsEmpty ? "" : " (" + q.Key + ")"));
            Add("stats", "Stats overlay", PageId.Stats, Icons.Pulse, () => c.StatsSwitch, v => c.SetStats(v), () => "FPS, ping and temperatures in a corner" + (s.Stats.OnlyInGame ? " while you play." : "."), () => "No numbers over your game.", () => s.Stats.Show.Count == 0 ? "Nothing is picked to show." : Native.IsWindows && s.Stats.Shows(StatKind.Fps) && !FpsMeter.Allowed ? "FPS needs your permission once. Its page has the button." : "");
            var k = s.Clips; var kd = new ClipSettings(); bool own = k.Fps != kd.Fps || k.Quality != kd.Quality || k.Tall != kd.Tall || k.Seconds != kd.Seconds; Add("clips", "Clips", PageId.Clips, Icons.Film, () => k.On, v => { k.On = v; if (v && !k.Used) { k.Used = true; c.RegisterHotkeys(); } c.Clips.Sync(); }, () => Key(k.Key, "saves the last " + k.Seconds + " seconds.", "Keeps the last " + k.Seconds + " seconds."), () => own ? k.Fps + " FPS is set, but nothing is kept while this is off." : "Nothing is kept or saved.", () => c.Clips.Trouble.Length > 0 ? c.Clips.Trouble : k.Key.IsEmpty ? "It has no key yet." : Taken(c, "Save a clip", k.Key), null, own, "clips (" + k.Fps + " FPS)");
            var b = s.Bass; var bd = new BassSettings(); bool tuned = Math.Abs(b.Gain - bd.Gain) > .1 || b.Freq != bd.Freq || b.EqOn; string db = "+" + b.Gain.ToString("0.#", inv) + " dB"; Add("bass", "Bass boost", PageId.Sound, Icons.Speaker, () => b.On, v => c.Bass.Toggle(v), () => "+" + b.Gain.ToString("0.#", inv) + " dB up to " + b.Freq + " Hz" + (b.Playing ? " while you play." : "."), () => tuned ? db + " is set, but you hear everything like always." : "Everything sounds like always.", () => c.Bass.Trouble, null, tuned, "bass boost (" + db + ")");
            Add("record", "Session notes", PageId.History, Icons.Clock, () => s.Record, v => c.SetRecord(v), () => "FPS and playtime of every session go to History.", () => "History, your weekly recap and Prove it stay empty.", () => Native.IsWindows && !FpsMeter.Allowed ? "Playtime works. FPS needs your permission once, on the Stats overlay page." : "", null, true, "notes of your sessions");
            Add("night", "Auto night mode", PageId.Auto, Icons.Moon, () => s.AutoNight, v => c.SetAutoNight(v), () => c.NightProfile.Name + " comes on when the game gets dark.", () => "The same filter by day and by night.", () => s.FiltersOn ? "" : "It only works while filters are on.");
            Add("power", "Full power", PageId.Boost, Icons.Gauge, () => s.BoostPower && c.Boost.PowerBlocked == null, v => c.SetBoostPower(v), () => "Windows' fastest power plan while you play.", () => c.Boost.PowerBlocked ?? "Windows' usual power plan, also while you play.", null, () => c.Boost.PowerBlocked == null);
            Add("focus", "Focus", PageId.Focus, Icons.Shield, () => s.Focus.On, v => { s.Focus.On = v; c.Focus.Sync(); }, () => "No Windows key, Sticky Keys or notifications while you play.", () => "The Windows key and notifications work as always.");
            Add("notes", "Notes over the game", PageId.Extras, Icons.Pencil, () => s.Extras.Notes, v => { s.Extras.Notes = v; c.Extras.Sync(); }, () => "Your list shows while you play.", () => s.Extras.Lines.Count > 0 ? "Your list isn't shown." : "The list is still empty.", () => s.Extras.Lines.Count == 0 ? "The list is still empty." : "", null, s.Extras.Lines.Count > 0, "your notes");
            Add("music", "Song over the game", PageId.Extras, Icons.Headset, () => s.Extras.Music, v => { s.Extras.Music = v; c.Extras.Sync(); }, () => "What's playing shows" + (s.Extras.MusicBrief ? " for a moment when the song changes." : " while you play."), () => "Songs change without a word.");
            Add("second", "Second screen", PageId.Second, Icons.Monitor, () => s.Second.On, v => { s.Second.On = v; c.Second.Sync(); }, () => s.Second.Always ? "The dashboard is always there." : "The dashboard shows while you play.", () => "Stats, volumes and clips on another monitor.", () => Native.IsWindows && s.Second.Screen != "window" && Screen.AllScreens.Length < 2 ? "Windows sees only one screen." : "");
            Add("stream", "Streamer mode", PageId.Stream, Icons.Live, () => s.Stream.On, v => { s.Stream.On = v; c.Stream.Sync(); }, () => "Viewers don't see your overlays.", () => s.Stream.Auto ? "Comes on by itself when you stream." : "Viewers see what you see.");
            Add("discord", "Discord status", PageId.Discord, Icons.People, () => s.Discord.On, v => { s.Discord.On = v; c.Discord.Sync(); }, () => c.Discord.State == 2 ? "Friends see what you play." : "Shows friends what you play.", () => "Your profile doesn't show your game's FPS.", () => s.Discord.Id.Length == 0 ? "It needs an Application ID. Its page says how to get one." : c.Discord.State == 1 ? "Discord isn't open." : c.Discord.State == 3 ? "Discord said no: " + c.Discord.Trouble : "", () => s.Discord.On || s.Discord.Id.Length > 0);
            Add("downloads", "Hold downloads", PageId.Downloads, Icons.Export, () => s.Downloads.Guard, v => { s.Downloads.Guard = v; if (!v) c.Downloads.Release(); c.Downloads.Sync(); }, () => "Launchers wait with big downloads while you play.", () => "Downloads run on while you play.");
            return l;
        }

        /// <summary>Another program has its key, so pressing it does nothing here.</summary>
        static string Taken(AppController c, string name, Hotkey k) => c.HotkeyFailures.Any(f => f.EndsWith("(" + name + ")", StringComparison.Ordinal)) ? "Another program already uses " + k + ". Pick another key." : "";

        /// <summary>Set up by you, but off.</summary>
        public static List<Switchable> Idle(AppController c) => All(c).Where(x => x.Ready && !x.On()).ToList();
        /// <summary>"Quick menu (F9), clips (240 FPS) and notes of your sessions."</summary>
        public static string Names(List<Switchable> l) { var n = l.Select(x => x.Short).ToList(); if (n.Count == 0) return ""; string t = n.Count == 1 ? n[0] : string.Join(", ", n.Take(n.Count - 1)) + " and " + n[n.Count - 1]; return char.ToUpperInvariant(t[0]) + t.Substring(1) + "."; }
    }

    /// <summary>All switches in one place. Pressing a line opens its page.</summary>
    public sealed class SwitchesDialog : Dialog
    {
        readonly List<Line> lines = new List<Line>(); ScrollPanel list; Button test, done; Label title, text;
        public SwitchesDialog() { W = 620; Hh = 640; Loose = true; }

        sealed class Line : Widget
        {
            public readonly Switchable X; readonly Toggle sw;
            public Line(Switchable x) { X = x; sw = Add(new Toggle { Get = x.On, Set = v => { x.Set(v); Ui.Invalidate(); }, EnabledWhen = x.Can }); }
            public override bool Interactive => true; public override string Tooltip => "Open its page";
            public override void Click() { Ui.Form.CloseDialog(); Ui.Form.ShowPage(X.Page); }
            string Text(out Color c) { string n = X.Needs(); c = n.Length > 0 ? Theme.Amber : Theme.TextMuted; return n.Length > 0 ? n : X.Say(); }
            public float Measure(float w) => Math.Max(52 * S, 30 * S + Theme.Measure(Text(out _), Theme.F(12.5f), w - 116 * S).Height + 9 * S);
            public void Layout(RectangleF r) { Bounds = r; sw.Bounds = new RectangleF(r.Right - 54 * S, r.Y + (r.Height - 24 * S) / 2, 44 * S, 24 * S); }
            protected override void PaintSelf(Graphics g)
            {
                var r = Bounds; if (HoverT > 0) Theme.FillRound(g, r, 10 * S, Theme.White((int)(12 * HoverT))); bool on = X.On(); string t = Text(out var c); float t1 = Anim.To(this, "on", on ? 1 : 0, 14f);
                X.Icon(g, new RectangleF(r.X + 12 * S, r.Y + (r.Height - 20 * S) / 2, 20 * S, 20 * S), Theme.Mix(Theme.TextDim, Theme.Accent, t1));
                Theme.Txt(g, X.Name, Theme.F(14, semibold: true), Theme.Mix(Theme.TextMuted, Theme.Text, t1), new RectangleF(r.X + 46 * S, r.Y + 8 * S, r.Width - 116 * S, 20 * S)); Theme.Txt(g, t, Theme.F(12.5f), c, new RectangleF(r.X + 46 * S, r.Y + 29 * S, r.Width - 116 * S, r.Height - 30 * S), Theme.H.Left, false, true);
            }
        }

        public override void Build()
        {
            Children.Clear(); lines.Clear(); title = Add(new Label { TextFn = () => { int n = lines.Count(l => l.X.On()); return n == 0 ? "Everything is off" : n == 1 ? "One thing is on" : n + " things are on"; }, Font = Theme.F(20, semibold: true) }); text = Add(new Label { Text = "What each part does right now. Press a line for its page.", Font = Theme.F(13), Color = Theme.TextMuted });
            list = Add(new ScrollPanel { Relayout = Place }); foreach (var x in Switches.All(Ui.Form.Ctl)) lines.Add(list.Add(new Line(x)));
            test = Add(new Button { Text = "On, but not working?", Icon = Icons.Pulse, IconSize = 15, Style = BtnStyle.Ghost, OnClick = () => { Ui.Form.CloseDialog(); Ui.Form.OpenDialog(new SelfTestDialog()); } }); done = Add(new Button { Text = "Done", Style = BtnStyle.Primary, OnClick = Accept });
        }
        public override void Accept() => Ui.Form.CloseDialog();
        public override void Layout(RectangleF full)
        {
            Hh = Math.Min(760, full.Height / S - 40); W = Math.Min(620, full.Width / S - 30); base.Layout(full); float p = 26 * S, by = Card.Bottom - 62 * S; title.Bounds = new RectangleF(Card.X + p, Card.Y + 20 * S, Card.Width - 2 * p, 30 * S); text.Bounds = new RectangleF(Card.X + p, Card.Y + 51 * S, Card.Width - 2 * p, 20 * S);
            done.Bounds = new RectangleF(Card.Right - p - 110 * S, by, 110 * S, 40 * S); test.Bounds = new RectangleF(Card.X + p - 12 * S, by, 212 * S, 40 * S); list.Bounds = new RectangleF(Card.X + 14 * S, Card.Y + 82 * S, Card.Width - 24 * S, by - 12 * S - Card.Y - 82 * S); Place();
        }
        void Place() { if (list == null || list.Bounds.Width < 1) return; float y = list.Bounds.Y - list.Offset, w = list.Bounds.Width - 12 * S; foreach (var l in lines) { float h = l.Measure(w); l.Layout(new RectangleF(list.Bounds.X, y, w, h)); l.Clip = list.Bounds; y += h; } list.ContentHeight = y + list.Offset - list.Bounds.Y; list.ClampOffset(); }
        protected override void PaintSelf(Graphics g) { Place(); base.PaintSelf(g); } // a line grows when it has more to say
    }
}
