using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace Vivid
{
    public sealed class NoteLine { public string Text { get; set; } = ""; public bool Done { get; set; } }
    public sealed class GameTimer { public string Id { get; set; } = Guid.NewGuid().ToString("N").Substring(0, 8); public string Name { get; set; } = ""; public int Seconds { get; set; } = 300; }

    public sealed class ExtraSettings
    {
        public bool Notes { get; set; }
        public List<NoteLine> Lines { get; set; } = new List<NoteLine>();
        /// <summary>Leave out what's ticked off.</summary>
        public bool HideDone { get; set; }
        /// <summary>Null: the ones it starts with.</summary>
        public List<GameTimer> Timers { get; set; }
        public bool TimersUsed { get; set; }
        public bool TimerSound { get; set; } = true;
        public bool Music { get; set; }
        /// <summary>Only for a few seconds when another song starts.</summary>
        public bool MusicBrief { get; set; } = true;
        public int NotesSize { get; set; } = 100;
        public int TimersSize { get; set; } = 100;
        public int MusicSize { get; set; } = 100;
        /// <summary>How solid the panels are, percent.</summary>
        public int Back { get; set; } = 72;

        public static string Clean(string s, int most) { s = new string((s ?? "").Where(c => !char.IsControl(c)).ToArray()).Trim(); return s.Length > most ? s.Substring(0, most).Trim() : s; }
        public void Sanitize()
        {
            Lines = (Lines ?? new List<NoteLine>()).Where(l => l != null && !string.IsNullOrWhiteSpace(l.Text)).Take(20).ToList(); foreach (var l in Lines) l.Text = Clean(l.Text, 80);
            if (Timers == null) Timers = new List<GameTimer> { new GameTimer { Name = "Locked crate", Seconds = 900 }, new GameTimer { Name = "5 minutes", Seconds = 300 }, new GameTimer { Name = "10 minutes", Seconds = 600 } };
            Timers = Timers.Where(t => t != null).Take(12).ToList(); foreach (var t in Timers) { t.Name = Clean(t.Name, 30); if (t.Name.Length == 0) t.Name = "Timer"; t.Seconds = Math.Max(5, Math.Min(6 * 3600, t.Seconds)); if (string.IsNullOrEmpty(t.Id)) t.Id = Guid.NewGuid().ToString("N").Substring(0, 8); }
            int Z(int v) => Math.Max(70, Math.Min(180, v)); NotesSize = Z(NotesSize); TimersSize = Z(TimersSize); MusicSize = Z(MusicSize); Back = Math.Max(0, Math.Min(100, Back));
        }
    }

    // ================================================================== what's playing

    public sealed class Song { public string Title = "", Artist = ""; public bool Playing; public string Key => Title + "\n" + Artist; }

    /// <summary>
    /// The song Windows shows in its volume panel, from Spotify, a browser or anything else, and its buttons. Asked in
    /// the background, and only while something wants to know.
    /// </summary>
    public sealed unsafe class MusicWatch
    {
        /// <summary>Null: nothing is playing, or this Windows can't tell (older than 2018).</summary>
        public Song Now { get; private set; } int busy; internal static Func<Song> Pretend;
        static readonly Guid Statics = new Guid("2050c4ee-11a0-57de-aed7-c97c70338245");

        static void With(Action<IntPtr> use)
        {
            IntPtr f = IntPtr.Zero, op = IntPtr.Zero, m = IntPtr.Zero, s = IntPtr.Zero;
            try
            {
                WinRt.Start(); f = WinRt.Factory("Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager", Statics); op = WinRt.Get(f, 6); if (WinRt.Wait(op, 2000) != 0) return;
                m = WinRt.Get(op, 8); if (m == IntPtr.Zero) return; s = WinRt.Get(m, 6); if (s != IntPtr.Zero) use(s);
            }
            finally { WinRt.Free(ref s); WinRt.Free(ref m); WinRt.Free(ref op); WinRt.Free(ref f); }
        }

        static Song Read()
        {
            if (Pretend != null) return Pretend(); Song r = null;
            With(s =>
            {
                IntPtr op = IntPtr.Zero, p = IntPtr.Zero, i = IntPtr.Zero;
                try
                {
                    op = WinRt.Get(s, 7); if (WinRt.Wait(op, 1500) != 0) return; p = WinRt.Get(op, 8); if (p == IntPtr.Zero) return; r = new Song { Title = ExtraSettings.Clean(WinRt.GetText(p, 6), 120), Artist = ExtraSettings.Clean(WinRt.GetText(p, 9), 80) };
                    i = WinRt.Get(s, 9); if (i != IntPtr.Zero) r.Playing = WinRt.GetInt(i, 7) == 4;
                }
                finally { WinRt.Free(ref i); WinRt.Free(ref p); WinRt.Free(ref op); }
            });
            return r != null && r.Title.Length == 0 ? null : r;
        }

        int failed; bool broken => failed >= 5;
        /// <summary>Asks now, on this thread. For threads in the background. After a few tries in a row that went wrong it's left alone: an older Windows doesn't have it.</summary>
        public void Ask() { if (broken || !Native.IsWindows && Pretend == null) return; try { Now = Read(); failed = 0; } catch (Exception ex) { failed++; Now = null; Program.Log(ex, quiet: true); } }
        public void Refresh(Action then = null)
        {
            if (Interlocked.CompareExchange(ref busy, 1, 0) != 0) return; var ui = SynchronizationContext.Current;
            ThreadPool.QueueUserWorkItem(_ => { try { Ask(); } finally { busy = 0; } if (then != null) ui?.Post(o => then(), null); });
        }

        /// <summary>1 next, -1 previous, 0 play or pause. The player does it itself; no key is pressed.</summary>
        public void Press(int what, Action then = null)
        {
            var ui = SynchronizationContext.Current;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try { if (Native.IsWindows && !broken) With(s => { IntPtr op = WinRt.Get(s, what > 0 ? 16 : what < 0 ? 17 : 20); try { WinRt.Wait(op, 1500); } finally { WinRt.Free(ref op); } }); Thread.Sleep(350); Ask(); } catch (Exception ex) { Program.Log(ex, quiet: true); }
                if (then != null) ui?.Post(o => then(), null);
            });
        }
    }

    // ================================================================== small panels over the game

    /// <summary>Notes, timers and the current song, each its own little panel you can drag anywhere.</summary>
    public sealed class Extras : IDisposable
    {
        public sealed class Running { public GameTimer Timer; public DateTime End; }

        readonly AppController ctl; readonly Dictionary<string, LayeredWindow> wins = new Dictionary<string, LayeredWindow>(); readonly Dictionary<string, string> shown = new Dictionary<string, string>(); readonly System.Windows.Forms.Timer tick = new System.Windows.Forms.Timer { Interval = 250 };
        public readonly MusicWatch Music = new MusicWatch(); public readonly List<Running> Clocks = new List<Running>(); string song = ""; DateTime songAt, asked; public bool Hidden;
        ExtraSettings S => ctl.Settings.Extras;
        public Extras(AppController c) { ctl = c; tick.Tick += (s, e) => Tick(DateTime.UtcNow); }

        bool Wants(string id, DateTime now)
        {
            if (Hidden) return false; bool game = ctl.GameInFront;
            switch (id)
            {
                case "notes": return S.Notes && game && S.Lines.Any(l => !S.HideDone || !l.Done);
                case "timers": return Clocks.Count > 0;
                case "rec": return game && ctl.Clips != null && ctl.Clips.Filing && ctl.Settings.Clips.RecDot;
                default: return S.Music && game && Music.Now != null && (!S.MusicBrief || (now - songAt).TotalSeconds < 7);
            }
        }

        public void Sync()
        {
            bool rec = ctl.Clips != null && ctl.Clips.Filing, run = Clocks.Count > 0 || rec || S.Music && ctl.GameInFront && !Hidden; if (run != tick.Enabled) tick.Enabled = run; if (!(S.Music && ctl.GameInFront)) { song = ""; } Draw(DateTime.UtcNow);
        }

        void Tick(DateTime now)
        {
            foreach (var c in Clocks.Where(c => c.End <= now).ToList())
            {
                Clocks.Remove(c); ctl.ShowOsd(c.Timer.Name, "time's up", Theme.Green, -1, 6000); if (S.TimerSound && Native.IsWindows) try { System.Media.SystemSounds.Exclamation.Play(); } catch { }
                ctl.RaiseChanged();
            }
            if (S.Music && ctl.GameInFront && (now - asked).TotalSeconds >= 2) { asked = now; Music.Refresh(Heard); }
            Draw(now); if (Clocks.Count == 0 && !ctl.Clips.Filing && !(S.Music && ctl.GameInFront)) tick.Stop();
        }
        void Heard() { string k = Music.Now?.Key ?? ""; if (k == song) return; song = k; if (k.Length > 0 && Music.Now.Playing) songAt = DateTime.UtcNow; Draw(DateTime.UtcNow); }

        // ---------------- timers ----------------

        /// <summary>Starts a timer, or stops it when it's already running.</summary>
        public void Toggle(GameTimer t)
        {
            var r = Clocks.FirstOrDefault(c => c.Timer.Id == t.Id); if (r != null) Clocks.Remove(r); else { Clocks.Add(new Running { Timer = t, End = DateTime.UtcNow.AddSeconds(t.Seconds) }); if (!S.TimersUsed) { S.TimersUsed = true; ctl.SaveSoon(); } }
            Sync(); ctl.RaiseChanged();
        }
        public bool IsRunning(GameTimer t) => Clocks.Any(c => c.Timer.Id == t.Id);
        public static string Clock(double s) { int n = (int)Math.Ceiling(Math.Max(0, s)); return n >= 3600 ? n / 3600 + ":" + (n % 3600 / 60).ToString("00") + ":" + (n % 60).ToString("00") : n / 60 + ":" + (n % 60).ToString("00"); }
        /// <summary>"15", "1:30" (minutes and seconds) or "1:10:00". 0 when it's no time.</summary>
        public static int Parse(string t)
        {
            var p = (t ?? "").Trim().Split(':'); if (p.Length > 3) return 0; var n = new int[p.Length]; for (int i = 0; i < p.Length; i++) if (!int.TryParse(p[i].Trim(), out n[i]) || n[i] < 0) return 0;
            long s = p.Length == 1 ? n[0] * 60L : p.Length == 2 ? n[0] * 60L + n[1] : n[0] * 3600L + n[1] * 60L + n[2]; return s < 5 || s > 6 * 3600 ? 0 : (int)s;
        }

        // ---------------- notes ----------------

        /// <summary>Ticks off the first line that isn't done yet.</summary>
        public string TickNext() { var l = S.Lines.FirstOrDefault(x => !x.Done); if (l == null) return null; l.Done = true; ctl.SaveSoon(); Sync(); return l.Text; }

        // ---------------- drawing ----------------

        public bool Visible => wins.Values.Any(w => !w.IsDisposed && w.Visible);
        public void KeepOnTop() { foreach (var w in wins.Values) if (!w.IsDisposed) w.KeepOnTop(); }

        void Draw(DateTime now)
        {
            if (!Native.IsWindows) return;
            foreach (var id in new[] { "notes", "timers", "music", "rec" })
            {
                wins.TryGetValue(id, out var win); if (!Wants(id, now)) { if (win != null && win.Visible) win.Hide(); shown.Remove(id); continue; }
                var spot = ctl.SpotOf(id); int size = spot != null && spot.Size > 0 ? spot.Size : SizeOf(S, id); IntPtr w = ctl.GameInFront ? ctl.Games.FrontWindow : IntPtr.Zero; var scr = (w != IntPtr.Zero ? Screen.FromHandle(w) : Screen.PrimaryScreen).Bounds;
                string key = id + size + S.Back + Theme.Accent.ToArgb() + scr + spot?.X + "," + spot?.Y + (id == "notes" ? S.HideDone + string.Join("|", S.Lines.Select(l => l.Text + l.Done)) : id == "rec" ? Clock(Math.Floor(ctl.Clips.FileSeconds)) : id == "music" ? Music.Now.Key + Music.Now.Playing : string.Join("|", Clocks.Select(c => c.Timer.Name + Clock((c.End - now).TotalSeconds))));
                if (win != null && win.Visible && shown.TryGetValue(id, out var was) && was == key) { win.KeepOnTop(); continue; } shown[id] = key;
                try
                {
                    using (var b = id == "rec" ? Dot(size, Clock(Math.Floor(ctl.Clips.FileSeconds))) : Render(id, S, size, id == "music" ? Music.Now : null, Clocks, now))
                    {
                        var at = OverlayEditor.Place(ctl, id, scr, b.Size); if (win == null || win.IsDisposed) wins[id] = win = new LayeredWindow { Text = AppInfo.Name + " " + id, Camera = id == "rec" ? OffCamera.Kind.Private : OffCamera.Kind.Overlay };
                        if (!win.Visible) { win.Bounds = at; win.Show(); } if (win.WindowState != FormWindowState.Normal || Native.IsIconic(win.Handle)) Native.ShowWindow(win.Handle, Native.SW_SHOWNOACTIVATE);
                        win.SetBitmap(b, at.X, at.Y); win.KeepOnTop();
                    }
                }
                catch (Exception ex) { Program.Log(ex, quiet: true); }
            }
        }
        public static int SizeOf(ExtraSettings s, string id) => id == "notes" ? s.NotesSize : id == "timers" ? s.TimersSize : id == "rec" ? 100 : s.MusicSize;
        /// <summary>The red dot and how long it's been.</summary>
        public static Bitmap Dot(int size, string time)
        {
            float u = Theme.Dpi * size / 100f; var b = new Bitmap((int)(92 * u), (int)(30 * u), PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(b)) using (var f = new Font(Theme.SemiboldFamily, 13 * u, FontStyle.Regular, GraphicsUnit.Pixel)) using (var br = new SolidBrush(Theme.Text)) using (var red = new SolidBrush(Theme.Red))
            { Theme.Prepare(g); Theme.FillRound(g, new RectangleF(.5f, .5f, b.Width - 1, b.Height - 1), 15 * u, Theme.WithAlpha(Theme.Solid, 190)); g.FillEllipse(red, 12 * u, 10 * u, 10 * u, 10 * u); g.DrawString(time, f, br, 30 * u, 7 * u, StringFormat.GenericTypographic); }
            return b;
        }

        public static readonly Song Example = new Song { Title = "Midnight Drive", Artist = "The Night Shift", Playing = true };
        /// <summary>One of the panels with something in it, for the editor and the page.</summary>
        public static Bitmap Sample(ExtraSettings s, string id, int size)
        {
            var now = DateTime.UtcNow; var x = s;
            if (id == "notes" && s.Lines.Count == 0) x = new ExtraSettings { Back = s.Back, Lines = Ideas };
            var t = s.Timers?.FirstOrDefault() ?? new GameTimer { Name = "Locked crate", Seconds = 900 }; return Render(id, x, size, Example, new List<Running> { new Running { Timer = t, End = now.AddSeconds(t.Seconds * .62) } }, now);
        }
        public static List<NoteLine> Ideas => new List<NoteLine> { new NoteLine { Text = "Tool cupboard and codelock", Done = true }, new NoteLine { Text = "Bed at a second spot" }, new NoteLine { Text = "Furnaces before upgrading walls" } };

        public static Bitmap Render(string id, ExtraSettings s, int size, Song song, List<Running> clocks, DateTime now)
        {
            float u = Theme.Dpi * size / 100f; var fm = new StringFormat(StringFormat.GenericTypographic) { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap, LineAlignment = StringAlignment.Center };
            using (fm) using (var bold = new Font(Theme.SemiboldFamily, 13.5f * u, FontStyle.Regular, GraphicsUnit.Pixel)) using (var text = new Font(Theme.RegularFamily, 13.5f * u, FontStyle.Regular, GraphicsUnit.Pixel)) using (var small = new Font(Theme.RegularFamily, 12 * u, FontStyle.Regular, GraphicsUnit.Pixel)) using (var gone = new Font(Theme.RegularFamily, 13.5f * u, FontStyle.Strikeout, GraphicsUnit.Pixel))
            using (var one = new Bitmap(1, 1)) using (var mg = Graphics.FromImage(one))
            {
                float W(string t, Font f) => mg.MeasureString(t, f, 3000, StringFormat.GenericTypographic).Width / u; var lines = id == "notes" ? s.Lines.Where(l => !s.HideDone || !l.Done).ToList() : null; var run = id == "timers" ? clocks.OrderBy(c => c.End).ToList() : null;
                float w = id == "notes" ? Math.Min(340, lines.Max(l => W(l.Text, text)) + 58) : id == "timers" ? Math.Max(190, Math.Min(300, run.Max(c => W(c.Timer.Name, text)) + 106)) : Math.Min(360, Math.Max(W(song.Title, bold), W(song.Artist, small)) + 68);
                float h = id == "notes" ? 20 + lines.Count * 25 : id == "timers" ? 16 + run.Count * 38 : 56; var b = new Bitmap((int)Math.Ceiling(w * u), (int)Math.Ceiling(h * u), PixelFormat.Format32bppPArgb);
                using (var g = Graphics.FromImage(b))
                {
                    Theme.Prepare(g); var r = new RectangleF(.5f, .5f, b.Width - 1, b.Height - 1); int back = (int)(255 * s.Back / 100f);
                    if (back > 0) { Theme.FillRound(g, r, 13 * u, Theme.WithAlpha(Theme.Solid, back)); Theme.StrokeRound(g, r, 13 * u, Theme.White(26), Math.Max(1, u)); }
                    void T(string t, Font f, Color c, float x, float y, float tw, float th, StringAlignment al = StringAlignment.Near) { fm.Alignment = al; if (s.Back < 45) using (var sh = new SolidBrush(Color.FromArgb(190, 0, 0, 0))) g.DrawString(t, f, sh, new RectangleF((x + 1) * u, (y + 1) * u, tw * u, th * u), fm); using (var br = new SolidBrush(c)) g.DrawString(t, f, br, new RectangleF(x * u, y * u, tw * u, th * u), fm); }
                    if (id == "notes")
                        for (int i = 0; i < lines.Count; i++)
                        {
                            float y = 10 + i * 25; var box = new RectangleF(15 * u, (y + 5.5f) * u, 14 * u, 14 * u); bool done = lines[i].Done; Theme.StrokeRound(g, box, 4.5f * u, done ? Theme.Green : Theme.White(120), Math.Max(1, 1.4f * u)); if (done) Icons.Check(g, RectangleF.Inflate(box, -1.5f * u, -1.5f * u), Theme.Green);
                            T(lines[i].Text, done ? gone : text, done ? Theme.TextDim : Theme.Text, 39, y, w - 52, 25);
                        }
                    else if (id == "timers")
                        for (int i = 0; i < run.Count; i++)
                        {
                            float y = 8 + i * 38; double left = (run[i].End - now).TotalSeconds; var c = left <= 10 ? Theme.Amber : Theme.Accent; T(run[i].Timer.Name, text, Theme.Text, 16, y, w - 96, 26); T(Clock(left), bold, left <= 10 ? Theme.Amber : Theme.Text, w - 88, y, 72, 26, StringAlignment.Far);
                            var bar = new RectangleF(16 * u, (y + 28) * u, (w - 32) * u, 3.5f * u); Theme.FillRound(g, bar, 1.7f * u, Theme.White(34)); float t = (float)Math.Max(0, Math.Min(1, left / run[i].Timer.Seconds)); if (t > .01f) Theme.FillRound(g, new RectangleF(bar.X, bar.Y, Math.Max(3.5f * u, bar.Width * t), bar.Height), 1.7f * u, c);
                        }
                    else
                    {
                        var tile = new RectangleF(11 * u, 11 * u, 34 * u, 34 * u); Theme.FillRound(g, tile, 9 * u, Theme.WithAlpha(Theme.Accent, 46)); // three bars, or two for pause
                        var hs = song.Playing ? new[] { 11f, 18f, 8f } : new[] { 14f, 0f, 14f }; for (int i = 0; i < 3; i++) if (hs[i] > 0) Theme.FillRound(g, new RectangleF(tile.X + (9 + i * 6.4f) * u, tile.Y + (17 - hs[i] / 2) * u, 3.4f * u, hs[i] * u), 1.7f * u, Theme.AccentLight);
                        bool two = song.Artist.Length > 0; T(song.Title, bold, Theme.Text, 56, two ? 9 : 17, w - 68, 22); if (two) T(song.Artist, small, Theme.TextMuted, 56, 28, w - 68, 18);
                    }
                }
                return b;
            }
        }

        public void Dispose() { tick.Dispose(); foreach (var w in wins.Values) if (!w.IsDisposed) w.Close(); }
    }

    // ================================================================== page

    public sealed class ExtrasPage : FlowPage
    {
        static ExtraSettings T => Ctl.Settings.Extras;
        public ExtrasPage() { Title = "Notes & timers"; Subtitle = "Small panels over your game: a to-do list, timers, and the song that's playing."; }
        static void Edited() { Ctl.Extras.Sync(); Ctl.SaveSoon(); Ui.Invalidate(); }

        /// <summary>The three panels on a picture of the game.</summary>
        sealed class Stage : Widget
        {
            public void Layout(RectangleF r) => Bounds = r;
            protected override string CacheKey() => RenderCache.Key("extrastage", Scene.IdOf(Scene.PreviewPicture(Ctl.OnScreen, Presets.All[0])), Bounds.Width, Bounds.Height, T.Notes, T.Music, T.HideDone, T.Back, Extras.SizeOf(T, "notes"), Extras.SizeOf(T, "timers"), Extras.SizeOf(T, "music"), string.Join("/", T.Lines.Select(l => l.Text + l.Done)), T.Timers?.Count > 0 ? T.Timers[0].Name + T.Timers[0].Seconds : "", Theme.Accent);
            protected override bool CacheSnap => true; protected override float CachePad => 2 * S;
            protected override void PaintSelf(Graphics g)
            {
                var r = Bounds; Scene.Cover(g, Scene.PreviewPicture(Ctl.OnScreen, Presets.All[0]), r, 20 * S, 60); var st = g.Save(); using (var clip = Theme.Round(r, 20 * S)) g.SetClip(clip, CombineMode.Intersect);
                float x = r.X + 26 * S; var ids = new[] { "notes", "timers", "music" }; var pics = ids.Select(i => Extras.Sample(T, i, Extras.SizeOf(T, i))).ToList(); float total = pics.Sum(p => p.Width) + 26 * S * 4, k = Math.Min(1, r.Width / total), gap = (r.Width - pics.Sum(p => p.Width) * k) / 4; x = r.X + gap;
                for (int i = 0; i < 3; i++) using (var p = pics[i]) { bool on = i == 0 ? T.Notes : i == 1 || T.Music; var o = new RectangleF(x, r.Y + (r.Height - p.Height * k) / 2, p.Width * k, p.Height * k); if (on) g.DrawImage(p, o); else using (var a = new ImageAttributes()) { a.SetColorMatrix(new ColorMatrix { Matrix33 = .35f }); g.DrawImage(p, Rectangle.Round(o), 0, 0, p.Width, p.Height, GraphicsUnit.Pixel, a); } x += p.Width * k + gap; }
                g.Restore(st); Theme.StrokeRound(g, r, 20 * S, Theme.Border, Math.Max(1, S));
            }
        }

        internal static KeyBindButton Key(string action, string target = "") => new KeyBindButton
        {
            Get = () => Ctl.Settings.Binds.FirstOrDefault(b => b.Action == action && b.Target == target)?.Key ?? new Hotkey(),
            Set = k => { var b = Ctl.Settings.Binds.FirstOrDefault(x => x.Action == action && x.Target == target); if (b == null) { if (k.IsEmpty) return; Ctl.Settings.Binds.Add(b = new KeyBind { Action = action, Target = target }); } if (k.IsEmpty) { Ctl.Settings.Binds.Remove(b); Ctl.RegisterHotkeys(); Ctl.SaveSoon(); } else Ctl.SetBindKey(b, k); }
        };

        sealed class NoteRow : Row
        {
            readonly NoteLine n; readonly Button del, up; readonly Action edit;
            public NoteRow(NoteLine n, Action rebuild)
            {
                this.n = n; H = 48; edit = () => Ui.Form.OpenDialog(new PromptDialog("Edit the line", "Short lines read best in the game.", n.Text, "Save", t => { n.Text = ExtraSettings.Clean(t, 80); Edited(); rebuild(); }));
                up = Add(new Button { Icon = Icons.Pencil, Style = BtnStyle.Ghost, IconSize = 15, Radius = 9, Hint = "Edit", OnClick = edit }); del = Add(new Button { Icon = Icons.Trash, Style = BtnStyle.Ghost, IconSize = 15, Radius = 9, Hint = "Remove", OnClick = () => { T.Lines.Remove(n); Edited(); rebuild(); } });
            }
            public override bool Interactive => true; public override void Click() { n.Done = !n.Done; Edited(); }
            public override void Layout(RectangleF r) { Bounds = r; float b = 32 * S, y = r.Y + (r.Height - b) / 2; del.Bounds = new RectangleF(r.Right - b, y, b, b); up.Bounds = new RectangleF(del.Bounds.X - b - 2 * S, y, b, b); }
            protected override void PaintSelf(Graphics g)
            {
                var r = Bounds; float t = Anim.To(this, "on", n.Done ? 1 : 0, 16f); var box = new RectangleF(r.X + 2 * S, r.Y + (r.Height - 20 * S) / 2, 20 * S, 20 * S); Theme.FillRound(g, box, 6 * S, Theme.Mix(Theme.White(14), Theme.Green, t)); Theme.StrokeRound(g, box, 6 * S, Theme.Mix(Theme.White(70), Theme.Green, t), Math.Max(1, 1.3f * S)); if (t > .05f) Icons.Check(g, RectangleF.Inflate(box, -3 * S, -3 * S), Theme.WithAlpha(Theme.Solid, (int)(255 * t)));
                Theme.Txt(g, n.Text, Theme.F(14), Theme.Mix(Theme.Text, Theme.TextDim, t), new RectangleF(r.X + 34 * S, r.Y, up.Bounds.X - r.X - 42 * S, r.Height));
            }
        }

        sealed class TimerRow : Row
        {
            readonly GameTimer t; readonly Button go, more; readonly KeyBindButton key;
            public TimerRow(GameTimer x, Action rebuild)
            {
                t = x; H = 60; key = Add(Key("timer", x.Id)); go = Add(new Button { TextFn = () => Ctl.Extras.IsRunning(t) ? "Stop" : "Start", Style = BtnStyle.Secondary, OnClick = () => Ctl.Extras.Toggle(t) });
                more = Add(new Button { Icon = Icons.More, Style = BtnStyle.Ghost, IconSize = 18, Radius = 9, OnClick = () =>
                {
                    var m = Ui.Form.NewMenu(); m.Items.Add("Rename…", null, (s, e) => Ui.Form.OpenDialog(new PromptDialog("Rename the timer", "This is what the panel shows.", t.Name, "Save", n => { t.Name = ExtraSettings.Clean(n, 30); Edited(); rebuild(); })));
                    m.Items.Add("Change the time…", null, (s, e) => AskTime("Change the time", Extras.Clock(t.Seconds), v => { t.Seconds = v; Edited(); rebuild(); })); m.Items.Add(new ToolStripSeparator());
                    m.Items.Add("Remove", null, (s, e) => { if (Ctl.Extras.IsRunning(t)) Ctl.Extras.Toggle(t); T.Timers.Remove(t); Ctl.Settings.Binds.RemoveAll(b => b.Action == "timer" && b.Target == t.Id); Ctl.RegisterHotkeys(); Edited(); rebuild(); }).ForeColor = Theme.Red; Ui.Form.ShowMenu(m, new PointF(more.Bounds.X, more.Bounds.Bottom + 4 * S));
                } });
            }
            public override void Layout(RectangleF r) { Bounds = r; float y = r.Y + (r.Height - 36 * S) / 2, x = r.Right; more.Bounds = new RectangleF(x - 32 * S, y + 2 * S, 32 * S, 32 * S); x -= 38 * S; go.Bounds = new RectangleF(x - 72 * S, y, 72 * S, 36 * S); x -= 80 * S; key.Bounds = new RectangleF(x - 140 * S, y, 140 * S, 36 * S); }
            protected override void PaintSelf(Graphics g) { var r = Bounds; float w = key.Bounds.X - r.X - 8 * S; bool on = Ctl.Extras.IsRunning(t); Theme.Txt(g, t.Name, Theme.F(14), on ? Theme.AccentLight : Theme.Text, new RectangleF(r.X, r.Y + 10 * S, w, 20 * S)); Theme.Txt(g, on ? "Running" : Extras.Clock(t.Seconds), Theme.F(12.5f), on ? Theme.Green : Theme.TextMuted, new RectangleF(r.X, r.Y + 31 * S, w, 18 * S)); }
        }

        static void AskTime(string title, string now, Action<int> ok) => Ui.Form.OpenDialog(new PromptDialog(title, "In minutes, or minutes and seconds like 7:30.", now, "Save", t => { int s = Extras.Parse(t); if (s == 0) { Ui.Form.ShowToast("Type a time like 15 or 7:30"); return; } ok(s); }));

        protected override void BuildCards()
        {
            var stage = new Stage(); SetTop(stage, w => 190 * S, stage.Layout);
            var notes = Card(0, "Notes", "Your list", Icons.Pencil, Theme.Accent);
            notes.AddRow(SwitchRow("Show it over the game", () => T.Lines.Count == 0 ? "Add a line first." : "Only while a game from your list is in front.", () => T.Notes, v => { T.Notes = v; Edited(); }));
            foreach (var x in T.Lines) notes.AddRow(new NoteRow(x, Rebuild));
            notes.AddRow(new ControlRow(T.Lines.Count == 0 ? "Nothing on it yet" : "Another line", null, new Button { Text = "Add a line", Icon = Icons.Plus, IconSize = 14, Style = BtnStyle.Primary, EnabledWhen = () => T.Lines.Count < 20, OnClick = () => Ui.Form.OpenDialog(new PromptDialog("Add a line", "For example: bed at a second spot.", "", "Add", t => { T.Lines.Add(new NoteLine { Text = ExtraSettings.Clean(t, 80) }); if (T.Lines.Count == 1) T.Notes = true; Edited(); Rebuild(); })) }, 128, 38));
            if (T.Lines.Count == 0) notes.AddRow(new ControlRow("Start with a wipe list", () => "Three lines to change as you like.", new Button { Text = "Use it", Style = BtnStyle.Secondary, OnClick = () => { T.Lines = Extras.Ideas; foreach (var l in T.Lines) l.Done = false; T.Notes = true; Edited(); Rebuild(); } }, 90, 38));
            else { notes.AddRow(SwitchRow("Leave out what's done", null, () => T.HideDone, v => { T.HideDone = v; Edited(); })); if (T.Lines.Any(l => l.Done)) notes.AddRow(new ControlRow("Start over", () => "Unticks every line, for the next wipe.", new Button { Text = "Untick all", Style = BtnStyle.Ghost, OnClick = () => { foreach (var l in T.Lines) l.Done = false; Edited(); Rebuild(); } }, 110, 34)); }
            notes.AddRow(new ControlRow("Show or hide", null, Key("notes.toggle"), 160, 38)); notes.AddRow(new ControlRow("Tick off the next line", null, Key("notes.next"), 160, 38));

            var tm = Card(1, "Timers", "Count down", Icons.Clock, Theme.Hex("#FF8A4C"));
            foreach (var x in T.Timers) tm.AddRow(new TimerRow(x, Rebuild));
            tm.AddRow(new ControlRow("New timer", () => "Give it a key and start it without leaving the game.", new Button { Text = "Add", Icon = Icons.Plus, IconSize = 14, Style = BtnStyle.Primary, EnabledWhen = () => T.Timers.Count < 12, OnClick = () => AskTime("How long?", "15", s => { var t = new GameTimer { Name = "Timer " + (T.Timers.Count + 1), Seconds = s }; T.Timers.Add(t); Edited(); Rebuild(); Ui.Form.OpenDialog(new PromptDialog("What's it for?", "This is what the panel shows.", t.Name, "Save", n => { t.Name = ExtraSettings.Clean(n, 30); Edited(); Rebuild(); })); }) }, 90, 38));
            tm.AddRow(SwitchRow("Sound at the end", null, () => T.TimerSound, v => { T.TimerSound = v; Edited(); }));
            tm.FooterNote = () => "A timer starts when you press its key. It doesn't know what happens in the game. Pressing again stops it.";

            var mus = Card(1, "Music", "Now playing", Icons.Speaker, Theme.Blue);
            mus.AddRow(SwitchRow("Show the song over the game", () => "From Spotify, YouTube, or anything that shows up in Windows' volume panel.", () => T.Music, v => { T.Music = v; Edited(); }));
            mus.AddRow(SwitchRow("Only when it changes", () => "For a few seconds, then it's gone.", () => T.MusicBrief, v => { T.MusicBrief = v; Edited(); }));
            mus.AddRow(new ControlRow("Play or pause", null, Key("music.toggle"), 160, 38)); mus.AddRow(new ControlRow("Next song", null, Key("music.next"), 160, 38)); mus.AddRow(new ControlRow("Previous song", null, Key("music.back"), 160, 38));
            mus.FooterNote = () => "The quick menu can switch songs too.";

            var look = Card(0, "Look", "Where and how big", Icons.Layout, Theme.Green);
            look.AddRow(new ControlRow("Position", () => "Drag them on your real screen, also per game.", new Button { Text = "Arrange", Icon = Icons.Layout, IconSize = 16, Style = BtnStyle.Secondary, OnClick = () => OverlayEditor.Open(Ctl, "", Rebuild) }, 124, 38));
            look.AddRow(new SliderRow("Notes", 70, 180, 100, 5, () => T.NotesSize, v => { T.NotesSize = (int)v; Edited(); }, v => Math.Round(v) + "%", SliderLook.Accent)); look.AddRow(new SliderRow("Timers", 70, 180, 100, 5, () => T.TimersSize, v => { T.TimersSize = (int)v; Edited(); }, v => Math.Round(v) + "%", SliderLook.Accent));
            look.AddRow(new SliderRow("Music", 70, 180, 100, 5, () => T.MusicSize, v => { T.MusicSize = (int)v; Edited(); }, v => Math.Round(v) + "%", SliderLook.Accent)); look.AddRow(new SliderRow("How solid", 0, 100, 72, 4, () => T.Back, v => { T.Back = (int)v; Edited(); }, v => Math.Round(v) + "%", SliderLook.Accent));
        }
        public override void Refreshed() => Ui.Invalidate();
    }
}
