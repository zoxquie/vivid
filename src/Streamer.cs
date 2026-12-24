using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace Vivid
{
    /// <summary>Which of this app's own windows recordings, screenshots and streams can't see. Windows leaves them out of the picture; you still see them.</summary>
    public static class OffCamera
    {
        public enum Kind { Overlay, Cross, Window, Dash, /// <summary>Never in a recording, whatever the setting.</summary>
            Private }
        static readonly List<(WeakReference<Form> form, Kind kind)> all = new List<(WeakReference<Form>, Kind)>(); static readonly HashSet<Kind> hidden = new HashSet<Kind> { Kind.Private };
        public static bool Hides(Kind k) => hidden.Contains(k);
        static void Tell(Form f, bool hide) { if (Native.IsWindows && f.IsHandleCreated && !f.IsDisposed) Native.SetWindowDisplayAffinity(f.Handle, hide ? 0x11u : 0); }
        /// <summary>Call this once the window has a handle; again when it gets a new one.</summary>
        public static void Track(Form f, Kind k) { all.RemoveAll(x => !x.form.TryGetTarget(out var t) || t == f || t.IsDisposed); all.Add((new WeakReference<Form>(f), k)); if (Hides(k)) Tell(f, true); }
        public static void Set(IEnumerable<Kind> kinds)
        {
            var want = new HashSet<Kind>(kinds) { Kind.Private }; if (want.SetEquals(hidden)) return; hidden.Clear(); hidden.UnionWith(want);
            all.RemoveAll(x => !x.form.TryGetTarget(out _)); foreach (var (w, k) in all) if (w.TryGetTarget(out var f)) Tell(f, Hides(k));
        }
    }

    public sealed class StreamSettings
    {
        public bool On { get; set; }
        /// <summary>By itself while a streaming program is open.</summary>
        public bool Auto { get; set; }
        public bool Cross { get; set; } = true;
        public bool Overlays { get; set; } = true;
        public bool Dash { get; set; } = true;
        public bool Window { get; set; } = true;
        /// <summary>No Windows notifications meanwhile.</summary>
        public bool Quiet { get; set; } = true;
    }

    /// <summary>Streamer mode: on by hand, with a key, or by itself while OBS or another streaming program is open.</summary>
    public sealed class Streamer : IDisposable
    {
        /// <summary>Discord isn't here: it's always open, and nothing outside it can tell whether you're sharing.</summary>
        public static readonly (string program, string name)[] Known = { ("obs64", "OBS"), ("obs32", "OBS"), ("Streamlabs OBS", "Streamlabs"), ("Streamlabs Desktop", "Streamlabs"), ("XSplit.Core", "XSplit"), ("XSplit.Broadcaster", "XSplit"), ("TikTok LIVE Studio", "TikTok LIVE Studio"), ("Twitch Studio", "Twitch Studio"), ("Meld Studio", "Meld Studio"), ("PRISMLiveStudio", "PRISM Live Studio") };
        readonly AppController ctl; readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 8000 }; int asking; bool was;
        StreamSettings S => ctl.Settings.Stream;
        /// <summary>The streaming program that's open, or "".</summary>
        public string Found { get; private set; } = "";
        public bool Live => S.On || S.Auto && Found.Length > 0;
        public Streamer(AppController c) { ctl = c; timer.Tick += (s, e) => Look(); }

        public static string Find(IEnumerable<string> programs) { var p = new HashSet<string>(programs, StringComparer.OrdinalIgnoreCase); return Known.FirstOrDefault(k => p.Contains(k.program)).name ?? ""; }
        void Look()
        {
            if (!S.Auto || !Native.IsWindows || Interlocked.CompareExchange(ref asking, 1, 0) != 0) return;
            ThreadPool.QueueUserWorkItem(_ => { string f = ""; try { f = Find(Process.GetProcesses().Select(p => { using (p) return p.ProcessName; }).ToList()); } catch (Exception ex) { Program.Log(ex, quiet: true); } asking = 0; ctl.Later(() => Saw(f)); });
        }
        public void Saw(string found) { if (found == Found) return; Found = found; Sync(); }

        /// <summary>The kinds of windows to leave out right now.</summary>
        public IEnumerable<OffCamera.Kind> Hidden()
        {
            bool always = ctl.Settings.Clips.HideOverlays, live = Live; if (always || live && S.Overlays) yield return OffCamera.Kind.Overlay; if (always || live && S.Cross) yield return OffCamera.Kind.Cross; if (live && S.Dash) yield return OffCamera.Kind.Dash; if (live && S.Window) yield return OffCamera.Kind.Window;
        }
        public void Sync()
        {
            timer.Enabled = S.Auto && Native.IsWindows; if (!S.Auto) Found = ""; else if (Found.Length == 0) Look(); OffCamera.Set(Hidden()); ctl.Focus.Sync(); bool now = Live; if (now == was) return; was = now;
            if (Native.IsWindows) ctl.ShowOsd(now ? "Streamer mode" : "Streamer mode off", now ? "your overlays stay off the stream" : "", now ? Theme.Green : Theme.TextMuted); ctl.RaiseChanged();
        }
        public void Start() { was = Live; Sync(); }
        public void Toggle() { S.On = !S.On; if (!S.On && Live) { S.Auto = false; } Sync(); ctl.SaveSoon(); }
        public void Dispose() => timer.Dispose();
    }

    public sealed class StreamPage : FlowPage
    {
        static StreamSettings T => Ctl.Settings.Stream; public StreamPage() { Title = "Streamer mode"; Subtitle = "What you see and what your viewers see don't have to be the same."; Split = 0.5f; }

        /// <summary>Your screen next to the stream, with the same game in both.</summary>
        sealed class Stage : Widget
        {
            protected override void PaintSelf(Graphics g)
            {
                float gap = 18 * S, w = (Bounds.Width - gap) / 2; for (int i = 0; i < 2; i++) Half(g, new RectangleF(Bounds.X + i * (w + gap), Bounds.Y, w, Bounds.Height), i == 1);
            }
            static void Half(Graphics g, RectangleF r, bool stream)
            {
                Theme.Card(g, r, 18); var pic = new RectangleF(r.X + 14 * S, r.Y + 46 * S, r.Width - 28 * S, r.Height - 60 * S); bool live = Ctl.Stream.Live; float d = 8 * S; if (stream) Theme.PulseDot(g, new PointF(r.X + 25 * S, r.Y + 24 * S), d, live ? Theme.Red : Theme.TextDim, live); Theme.Txt(g, stream ? "On your stream" : "On your screen", Theme.F(14, semibold: true), Theme.Text, new RectangleF(r.X + (stream ? 40 : 18) * S, r.Y + 12 * S, r.Width - 60 * S, 24 * S)); if (stream) Theme.Txt(g, live ? "Streamer mode is on" : "Off: viewers see everything", Theme.F(12.5f), live ? Theme.Green : Theme.TextMuted, new RectangleF(r.X, r.Y + 12 * S, r.Width - 18 * S, 24 * S), Theme.H.Right);
                var st = g.Save(); using (var c = Theme.Round(pic, 10 * S)) g.SetClip(c, CombineIntersect); Scene.DrawCover(g, Scene.PreviewPicture(Ctl.OnScreen, Presets.All[0]), pic); bool Out(OffCamera.Kind k) => stream && Ctl.Stream.Hidden().Contains(k);
                void Box(float x, float y, float bw, float bh) { var b = new RectangleF(pic.X + x * pic.Width, pic.Y + y * pic.Height, bw * pic.Width, bh * pic.Height); Theme.FillRound(g, b, 6 * S, Theme.WithAlpha(Theme.Solid, 225)); Theme.StrokeRound(g, b, 6 * S, Theme.WithAlpha(Theme.Accent, 90), Math.Max(1, S)); }
                if (!Out(OffCamera.Kind.Overlay)) { Box(.78f, .05f, .19f, .24f); Theme.Txt(g, "143", Theme.F(16, semibold: true), Theme.Accent, new RectangleF(pic.X + .795f * pic.Width, pic.Y + .065f * pic.Height, .16f * pic.Width, 24 * S)); Theme.Txt(g, "FPS", Theme.F(10.5f), Theme.TextMuted, new RectangleF(pic.X + .795f * pic.Width, pic.Y + .065f * pic.Height + 24 * S, .16f * pic.Width, 16 * S)); Box(.03f, .05f, .22f, .2f); for (int i = 0; i < 3; i++) Theme.FillRound(g, new RectangleF(pic.X + .05f * pic.Width, pic.Y + (.09f + i * .05f) * pic.Height, (.16f - i * .03f) * pic.Width, 4 * S), 2 * S, Theme.White(120)); }
                if (!Out(OffCamera.Kind.Cross)) { float cx = pic.X + pic.Width / 2, cy = pic.Y + pic.Height / 2, l = 7 * S, o = 4 * S; foreach (var (c, wd) in new[] { (Color.FromArgb(200, 0, 0, 0), 4 * S), (Theme.AccentLight, 2 * S) }) using (var p = new Pen(c, wd)) { g.DrawLine(p, cx - o - l, cy, cx - o, cy); g.DrawLine(p, cx + o, cy, cx + o + l, cy); g.DrawLine(p, cx, cy - o - l, cx, cy - o); g.DrawLine(p, cx, cy + o, cx, cy + o + l); } }
                g.Restore(st); Theme.StrokeRound(g, pic, 10 * S, Theme.White(30), Math.Max(1, S));
            }
            const System.Drawing.Drawing2D.CombineMode CombineIntersect = System.Drawing.Drawing2D.CombineMode.Intersect;
        }
        Stage stage;
        static void Edited() { Ctl.Stream.Sync(); Ctl.SaveSoon(); Ui.Invalidate(); }

        protected override void BuildCards()
        {
            stage = SetTop(new Stage(), w => (w - 18 * S) / 2 * 9 / 16 + 40 * S, r => stage.Bounds = r);
            var use = Card(0, "Streamer mode", "When", Icons.Shield, Theme.Accent);
            use.AddRow(SwitchRow("Streamer mode", () => "Stays on until you switch it off.", () => T.On, v => { T.On = v; Edited(); }));
            use.AddRow(SwitchRow("On by itself", () => Ctl.Stream.Found.Length > 0 ? Ctl.Stream.Found + " is open, so it's on." : "While OBS, Streamlabs, XSplit, TikTok LIVE Studio or a few others are open.", () => T.Auto, v => { T.Auto = v; Edited(); }));
            use.AddRow(new ControlRow("Key", () => "Also works in a game. Handy for Discord, which can't be noticed by itself.", ExtrasPage.Key("stream"), 170, 38));
            var what = Card(1, "Hidden from viewers", "What stays yours", Icons.Mute, Theme.Blue);
            what.AddRow(SwitchRow("Crosshair", null, () => T.Cross, v => { T.Cross = v; Edited(); })); what.AddRow(SwitchRow("Stats, notes, timers, messages and quick menu", null, () => T.Overlays, v => { T.Overlays = v; Edited(); }));
            what.AddRow(SwitchRow("Second screen dashboard", null, () => T.Dash, v => { T.Dash = v; Edited(); })); what.AddRow(SwitchRow("This window", () => "With your folders, games and settings in it.", () => T.Window, v => { T.Window = v; Edited(); })); what.AddRow(SwitchRow("No notifications", () => "Windows' own pop-ups stay away meanwhile.", () => T.Quiet, v => { T.Quiet = v; Edited(); }));
            what.FooterNote = () => "Works with OBS, Discord, clips and screenshots on Windows 10 from 2020 or newer. OBS' Game Capture never shows overlays anyway. Windows only allows this for an app's own windows, so pinned windows and filters can't be hidden this way: filters aren't recorded by most programs.";
        }
    }
}
