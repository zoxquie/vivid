using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace Vivid
{
    public sealed class SecondSettings
    {
        public bool On { get; set; }
        /// <summary>A screen's name in Windows. Empty: the first one that isn't your main screen. "window": in a window of its own.</summary>
        public string Screen { get; set; } = "";
        /// <summary>False: only while a game runs.</summary>
        public bool Always { get; set; }
        public bool Front { get; set; } = true;
        /// <summary>What's on it, in order.</summary>
        public List<string> Tiles { get; set; } = Dash.All.Select(t => t.id).ToList();
        /// <summary>Tiles that existed when this was saved, so new ones show up by themselves.</summary>
        public List<string> Known { get; set; }
        public int[] Window { get; set; } = { 120, 120, 960, 560 };
        public void Sanitize()
        {
            Screen = Screen ?? ""; var ids = Dash.All.Select(t => t.id).ToList(); Tiles = (Tiles ?? ids).Where(ids.Contains).Distinct().ToList(); if (Known != null) foreach (var id in ids.Except(Known)) if (!Tiles.Contains(id)) Tiles.Add(id); Known = ids;
            if (Window == null || Window.Length != 4 || Window[2] < 320 || Window[3] < 220 || Window[2] > 16000 || Window[3] > 16000) Window = new[] { 120, 120, 960, 560 };
        }
    }

    /// <summary>What the dashboard shows at one moment, and how it's drawn. The page's preview and the real one use the same code.</summary>
    public sealed class Dash
    {
        public static readonly (string id, string name, string note, float tall, Icons.Drawer icon)[] All =
        {
            ("fps", "FPS", "Big, with the last minute as a line.", 1.25f, Icons.Gauge), ("load", "Your PC", "Processor, graphics card, memory and temperature.", 1.15f, Icons.Monitor), ("clock", "Clock and time played", "", .8f, Icons.Clock), ("music", "Music", "The song, with buttons.", .95f, Icons.Play),
            ("sound", "Volumes", "Everything and your loudest apps, to drag.", 1.45f, Icons.Speaker), ("timers", "Timers", "Click one to start or stop it.", 1.05f, Icons.Clock), ("notes", "Notes", "Click a line to tick it off.", 1.2f, Icons.Pencil), ("clips", "Clips", "Save one and see the newest.", 1.3f, Icons.Film),
        };
        public StatValues V = new StatValues(); public string Game = ""; public DateTime Since; public Song Song; public double Master = -1; public List<SoundApp> Apps = new List<SoundApp>(); public List<(GameTimer t, double left)> Timers = new List<(GameTimer, double)>(); public List<NoteLine> Notes = new List<NoteLine>(); public List<ClipFile> Clips = new List<ClipFile>(); public bool ClipsOn, Filing; public DateTime Now = DateTime.Now;

        /// <summary>A part you can click or drag. The number is how far along it you are, 0 to 1.</summary>
        public sealed class Zone { public RectangleF R; public Action<float> Do; public bool Drag; public string Tile = ""; }

        static readonly Dictionary<string, Font> fonts = new Dictionary<string, Font>();
        static Font F(float px, bool bold = false) { px = (float)Math.Round(Math.Max(6, px) * 2) / 2; string k = px + (bold ? "b" : "") + Theme.RegularFamily; if (!fonts.TryGetValue(k, out var f)) { if (fonts.Count > 80) { foreach (var o in fonts.Values) o.Dispose(); fonts.Clear(); } fonts[k] = f = new Font(bold ? Theme.SemiboldFamily : Theme.RegularFamily, px, FontStyle.Regular, GraphicsUnit.Pixel); } return f; }

        /// <summary>Puts the tiles into columns: each goes where there's most room, and every column is filled to the bottom.</summary>
        public static Dictionary<string, RectangleF> Arrange(List<string> tiles, float w, float h)
        {
            var r = new Dictionary<string, RectangleF>(); if (tiles.Count == 0) return r; float u = Unit(w, h), pad = 18 * u, gap = 14 * u; int cols = Math.Max(1, Math.Min(tiles.Count, w > h * 2.4f ? 4 : w > h * 1.15f ? 3 : w > h * .62f ? 2 : 1)); var c = Enumerable.Range(0, cols).Select(i => new List<string>()).ToList(); float Tall(string id) => All.First(t => t.id == id).tall;
            foreach (var t in tiles) c.OrderBy(x => x.Sum(Tall)).First().Add(t); float cw = (w - 2 * pad - (cols - 1) * gap) / cols;
            for (int i = 0; i < cols; i++) { float room = h - 2 * pad - (c[i].Count - 1) * gap, sum = c[i].Sum(Tall), y = pad; foreach (var t in c[i]) { float th = room * Tall(t) / sum; r[t] = new RectangleF(pad + i * (cw + gap), y, cw, th); y += th + gap; } } return r;
        }
        public static float Unit(float w, float h) => Math.Max(.35f, Math.Min(w / (w > h * 1.15f ? 1280f : w > h * .62f ? 860f : 480f), h / (w > h * 1.15f ? 720f : w > h * .62f ? 900f : 1500f)));

        /// <summary>Changes when a tile would look different, so only those are drawn again.</summary>
        public string Key(string id)
        {
            switch (id)
            {
                case "fps": return Math.Round(V.Fps) + "|" + Math.Round(V.Low) + "|" + Math.Round(V.Ping) + "|" + string.Join(",", V.Line.Select(x => (int)x)); case "load": return Math.Round(V.Cpu * 100) + "|" + Math.Round(V.Gpu * 100) + "|" + Math.Round(V.Memory * 100) + "|" + Math.Round(V.GpuTemp);
                case "clock": return Now.ToShortTimeString() + "|" + Game + "|" + (Game.Length > 0 ? (int)(Now - Since).TotalMinutes : 0); case "music": return Song == null ? "" : Song.Key + Song.Playing; case "sound": return Math.Round(Master * 100) + "|" + string.Join("|", Apps.Select(a => a.Title + Math.Round(a.Volume * 100) + a.Muted));
                case "timers": return string.Join("|", Timers.Select(t => t.t.Id + t.t.Name + Math.Ceiling(t.left))); case "notes": return string.Join("|", Notes.Select(n => n.Text + n.Done)); default: return ClipsOn + "|" + Filing + "|" + string.Join("|", Clips.Select(c => c.Path));
            }
        }

        // ---------------- drawing ----------------

        public static void Back(Graphics g, float w, float h) { using (var b = new SolidBrush(Theme.Bg)) g.FillRectangle(b, 0, 0, w, h); Theme.RadialGlow(g, new PointF(w * .12f, 0), w * .55f, h * .7f, Theme.AccentMid, 34); Theme.RadialGlow(g, new PointF(w, h), w * .5f, h * .7f, Theme.AccentEnd, 24); }

        public void Tile(Graphics g, string id, RectangleF r, float u, AppController ctl, List<Zone> zones)
        {
            Theme.FillRound(g, r, 18 * u, Theme.Mix(Theme.Bg, Theme.Surface2, .72f)); Theme.StrokeRound(g, r, 18 * u, Theme.White(24), Math.Max(1, u)); var info = All.First(t => t.id == id); float p = 18 * u; var c = new RectangleF(r.X + p, r.Y + p * .8f, r.Width - 2 * p, r.Height - p * 1.6f); void T(string s, Font f, Color col, float x, float y, float w, float h, Theme.H a = Theme.H.Left) => Theme.Txt(g, s, f, col, new RectangleF(x, y, w, h), a);
            void Z(RectangleF z, Action<float> a, bool drag = false) { if (ctl != null) zones?.Add(new Zone { R = z, Do = a, Drag = drag, Tile = id }); } string name = id == "clock" ? (Game.Length > 0 ? GameWatch.Pretty(Game) : "Now") : info.name; info.icon(g, new RectangleF(c.X, c.Y + 1 * u, 16 * u, 16 * u), Theme.TextMuted); T(name, F(13.5f * u, true), Theme.TextMuted, c.X + 24 * u, c.Y - 1 * u, c.Width - 24 * u, 20 * u); var b = new RectangleF(c.X, c.Y + 26 * u, c.Width, c.Height - 26 * u); if (b.Height < 20 * u) return;
            void Empty(string s) => T(s, F(14 * u), Theme.TextDim, b.X, b.Y, b.Width, b.Height, Theme.H.Center);
            void Bar(RectangleF q, double v, Color col) { Theme.FillRound(g, q, q.Height / 2, Theme.White(24)); if (v > .004) Theme.FillRound(g, new RectangleF(q.X, q.Y, Math.Max(q.Height, q.Width * (float)Math.Min(1, v)), q.Height), q.Height / 2, col); }
            void Chip(RectangleF q, string s, Color fill, Color ink) { Theme.FillRound(g, q, Math.Min(q.Height / 2, 12 * u), fill); T(s, F(Math.Min(14 * u, q.Height * .45f), true), ink, q.X, q.Y, q.Width, q.Height, Theme.H.Center); }
            switch (id)
            {
                case "fps":
                {
                    float big = Math.Min(b.Height * .52f, b.Width * .24f); string n = V.Fps > 0 ? Math.Round(V.Fps).ToString() : "–"; T(n, F(big, true), Theme.Accent, b.X, b.Y, b.Width * .55f, big * 1.15f); float x = b.X + b.Width * .58f, h = big * 1.15f / 2; T("1% low", F(13 * u), Theme.TextMuted, x, b.Y, b.Width * .24f, h); T(V.Low > 0 ? Math.Round(V.Low).ToString() : "–", F(19 * u, true), Theme.Text, b.X, b.Y, b.Width, h, Theme.H.Right); T("Ping", F(13 * u), Theme.TextMuted, x, b.Y + h, b.Width * .24f, h); T(V.Ping >= 0 ? Math.Round(V.Ping) + " ms" : "–", F(19 * u, true), Theme.Text, b.X, b.Y + h, b.Width, h, Theme.H.Right);
                    var q = new RectangleF(b.X, b.Y + big * 1.2f + 6 * u, b.Width, b.Height - big * 1.2f - 6 * u); if (q.Height < 16 * u) break; if (V.Line.Length < 2) { using (var pen = new Pen(Theme.White(22), Math.Max(1, u))) g.DrawLine(pen, q.X, q.Bottom - 2 * u, q.Right, q.Bottom - 2 * u); break; } float hi = Math.Max(30, V.Line.Max() * 1.08f), lo = V.Line.Min() * .75f; var pts = V.Line.Select((v, i) => new PointF(q.X + i * q.Width / (V.Line.Length - 1), q.Bottom - 2 * u - (v - lo) / Math.Max(1, hi - lo) * (q.Height - 4 * u))).ToArray();
                    using (var path = new GraphicsPath()) { path.AddLines(pts); path.AddLine(pts.Last(), new PointF(q.Right, q.Bottom)); path.AddLine(new PointF(q.Right, q.Bottom), new PointF(q.X, q.Bottom)); path.CloseFigure(); using (var br = Theme.Gradient(RectangleF.Inflate(q, 1, 1), Theme.WithAlpha(Theme.Accent, 80), Theme.WithAlpha(Theme.Accent, 0), 90)) g.FillPath(br, path); } using (var pen = new Pen(Theme.Accent, 2.4f * u) { LineJoin = LineJoin.Round }) g.DrawLines(pen, pts); break;
                }
                case "load":
                {
                    var l = new[] { ("Processor", V.Cpu, V.Cpu >= 0 ? Math.Round(V.Cpu * 100) + "%" : "–", V.Cpu > .92), ("Graphics card", V.Gpu, V.Gpu >= 0 ? Math.Round(V.Gpu * 100) + "%" : "–", false), ("Memory", V.Memory, V.Memory >= 0 ? Math.Round(V.Memory * 100) + "%" : "–", V.Memory > .9), ("Temperature", V.GpuTemp > 0 ? V.GpuTemp / 100 : -1, V.GpuTemp > 0 ? Math.Round(V.GpuTemp) + "°" : "–", V.GpuTemp > 83) }; float h = b.Height / l.Length;
                    for (int i = 0; i < l.Length; i++) { var (t, v, s, hot) = l[i]; float y = b.Y + i * h, fs = Math.Min(15 * u, h * .42f); T(t, F(fs), Theme.TextMuted, b.X, y, b.Width * .7f, h * .62f); T(s, F(fs * 1.15f, true), hot ? Theme.Amber : Theme.Text, b.X, y, b.Width, h * .62f, Theme.H.Right); Bar(new RectangleF(b.X, y + h * .66f, b.Width, Math.Max(3 * u, h * .11f)), v, hot ? Theme.Amber : Theme.Accent); } break;
                }
                case "clock": { float big = Math.Min(b.Height * .62f, b.Width * .22f); T(Now.ToShortTimeString(), F(big, true), Theme.Text, b.X, b.Y, b.Width, big * 1.2f); T(Game.Length > 0 ? "Playing for " + History.Time((int)(Now - Since).TotalSeconds) : Now.ToString("dddd, MMMM d", System.Globalization.CultureInfo.InvariantCulture), F(Math.Min(15 * u, b.Height * .2f)), Game.Length > 0 ? Theme.Green : Theme.TextMuted, b.X, b.Y + big * 1.2f, b.Width, b.Height - big * 1.2f); break; }
                case "music":
                {
                    if (Song == null) { Empty("Nothing is playing"); break; } float d = Math.Min(46 * u, b.Height * .42f), top = b.Height - d - 8 * u; T(Song.Title, F(Math.Min(21 * u, top * .5f), true), Theme.Text, b.X, b.Y, b.Width, top * .56f); T(Song.Artist, F(Math.Min(14.5f * u, top * .34f)), Theme.TextMuted, b.X, b.Y + top * .56f, b.Width, top * .4f); float x = b.X, y = b.Bottom - d;
                    foreach (int k in new[] { -1, 0, 1 })
                    {
                        var o = new RectangleF(x, y, d, d); using (var br = new SolidBrush(k == 0 ? Theme.Accent : Theme.White(24))) g.FillEllipse(br, o); var ink = k == 0 ? Theme.OnAccent : Theme.Text; float cx = x + d / 2, cy = y + d / 2, s = d * .2f; using (var br = new SolidBrush(ink))
                        { if (k == 0 && Song.Playing) { g.FillRectangle(br, cx - s, cy - s * 1.1f, s * .7f, s * 2.2f); g.FillRectangle(br, cx + s * .3f, cy - s * 1.1f, s * .7f, s * 2.2f); } else if (k == 0) g.FillPolygon(br, new[] { new PointF(cx - s * .7f, cy - s * 1.2f), new PointF(cx + s * 1.2f, cy), new PointF(cx - s * .7f, cy + s * 1.2f) }); else { g.FillPolygon(br, new[] { new PointF(cx - s * .9f * k, cy - s), new PointF(cx + s * .6f * k, cy), new PointF(cx - s * .9f * k, cy + s) }); g.FillRectangle(br, k > 0 ? cx + s * .6f : cx - s, cy - s, s * .4f, s * 2); } }
                        int what = k; Z(o, _ => ctl.Extras.Music.Press(what)); x += d + 10 * u;
                    }
                    break;
                }
                case "sound":
                {
                    var l = new List<(string n, double v, bool mute, Action<double> set)>(); if (Master >= 0) l.Add(("Everything", Master, false, v => { Master = v; ctl.Sound.Sys.Master = v; })); foreach (var a in Apps) { var x = a; l.Add((a.Title, a.Volume, a.Muted, v => { x.Volume = v; if (x.Muted) ctl.Sound.SetMute(x, false); ctl.Sound.SetVolume(x, v); })); } if (l.Count == 0) { Empty("No sound to change"); break; } int most = Math.Max(1, (int)(b.Height / (40 * u))); if (l.Count > most) l = l.Take(most).ToList(); float h = Math.Min(56 * u, b.Height / l.Count);
                    for (int i = 0; i < l.Count; i++) { var (n, v, mute, set) = l[i]; float y = b.Y + i * h, fs = Math.Min(14.5f * u, h * .36f); T(n, F(fs), Theme.Text, b.X, y, b.Width * .75f, h * .5f); T(mute ? "muted" : Math.Round(v * 100) + "%", F(fs, true), mute ? Theme.Red : Theme.TextMuted, b.X, y, b.Width, h * .5f, Theme.H.Right); var q = new RectangleF(b.X, y + h * .62f, b.Width, Math.Max(5 * u, h * .13f)); Bar(q, mute ? 0 : v, i == 0 && Master >= 0 ? Theme.Accent : Theme.Mix(Theme.Accent, Theme.TextMuted, .35f)); if (!mute) { float d = q.Height * 2.3f; using (var br = new SolidBrush(Theme.Text)) g.FillEllipse(br, q.X + (q.Width - d) * (float)v, q.Y + q.Height / 2 - d / 2, d, d); } Z(new RectangleF(q.X, y + h * .4f, q.Width, h * .56f), f => set(Math.Round(f * 50) / 50), true); } break;
                }
                case "timers":
                {
                    if (Timers.Count == 0) { Empty("Add timers on the Notes & timers page"); break; } int n = Math.Min(Timers.Count, Math.Max(1, (int)(b.Height / (34 * u)))); float gap = 7 * u, h = Math.Min(52 * u, (b.Height - (n - 1) * gap) / n); for (int i = 0; i < n; i++) { var (t, left) = Timers[i]; var q = new RectangleF(b.X, b.Y + i * (h + gap), b.Width, h); bool on = left > 0; Theme.FillRound(g, q, 11 * u, on ? Theme.WithAlpha(Theme.Accent, 46) : Theme.White(12)); if (on) { var st = g.Save(); using (var clip = Theme.Round(q, 11 * u)) g.SetClip(clip, CombineMode.Intersect); using (var br = new SolidBrush(Theme.WithAlpha(Theme.Accent, 60))) g.FillRectangle(br, q.X, q.Y, q.Width * (float)Math.Min(1, left / Math.Max(1, t.Seconds)), q.Height); g.Restore(st); } T(t.Name, F(14.5f * u, on), Theme.Text, q.X + 13 * u, q.Y, q.Width * .62f, q.Height); T(Extras.Clock(on ? left : t.Seconds), F(17 * u, true), on ? Theme.AccentLight : Theme.TextMuted, q.X, q.Y, q.Width - 13 * u, q.Height, Theme.H.Right); var x = t; Z(q, _ => ctl.Extras.Toggle(x)); } break;
                }
                case "notes":
                {
                    if (Notes.Count == 0) { Empty("Write notes on the Notes & timers page"); break; } int n = Math.Min(Notes.Count, Math.Max(1, (int)(b.Height / (27 * u)))); float h = Math.Min(34 * u, b.Height / n); for (int i = 0; i < n; i++) { var x = Notes[i]; float y = b.Y + i * h, d = 16 * u; var q = new RectangleF(b.X, y + (h - d) / 2, d, d); Theme.StrokeRound(g, q, 4.5f * u, x.Done ? Theme.Green : Theme.White(80), Math.Max(1, 1.4f * u)); if (x.Done) Icons.Check(g, RectangleF.Inflate(q, -1 * u, -1 * u), Theme.Green); T(x.Text, F(14.5f * u), x.Done ? Theme.TextDim : Theme.Text, q.Right + 10 * u, y, b.Right - q.Right - 10 * u, h); Z(new RectangleF(b.X, y, b.Width, h), _ => { x.Done = !x.Done; ctl.SaveSoon(); ctl.Extras.Sync(); }); } break;
                }
                default:
                {
                    float bh = Math.Min(38 * u, b.Height * .24f), w = (b.Width - 8 * u) / 2; var s = new RectangleF(b.X, b.Bottom - bh, w, bh); if (ClipsOn) { Chip(s, "Save clip", Theme.Accent, Theme.OnAccent); Z(s, _ => ctl.Clips.Save()); var q = new RectangleF(s.Right + 8 * u, s.Y, w, bh); Chip(q, Filing ? "Stop" : "Record", Filing ? Theme.Red : Theme.White(26), Theme.Text); Z(q, _ => ctl.Clips.ToggleFile()); } else T("Clips are off. Switch them on in the app.", F(13 * u), Theme.TextDim, b.X, s.Y, b.Width, bh);
                    float ph = b.Height - bh - 10 * u; if (Clips.Count == 0) { T("Your newest clips show up here", F(14 * u), Theme.TextDim, b.X, b.Y, b.Width, ph, Theme.H.Center); break; } int n = Math.Max(1, Math.Min(Clips.Count, b.Width / Math.Max(1, ph) > 3.2f ? 3 : 2)); float cw = (b.Width - (n - 1) * 8 * u) / n, chh = Math.Min(ph, cw * 9 / 16); for (int i = 0; i < n; i++) { var x = Clips[i]; var q = new RectangleF(b.X + i * (cw + 8 * u), b.Y + (ph - chh) / 2, cw, chh); var st = g.Save(); using (var clip = Theme.Round(q, 10 * u)) g.SetClip(clip, CombineMode.Intersect); if (x.Picture != null) Scene.DrawCover(g, x.Picture, q); else using (var br = new SolidBrush(Theme.White(18))) g.FillRectangle(br, q); using (var br = Theme.Gradient(q, Theme.Black(0), Theme.Black(190), 90)) g.FillRectangle(br, q); g.Restore(st); T(x.When.ToShortTimeString(), F(Math.Min(12.5f * u, chh * .2f), true), Color.White, q.X + 9 * u, q.Bottom - 24 * u, q.Width - 12 * u, 20 * u); Z(q, _ => { try { Process.Start(new ProcessStartInfo(x.Path) { UseShellExecute = true }); } catch { } }); } break;
                }
            }
        }

        public void Draw(Graphics g, List<string> tiles, float w, float h, AppController ctl = null, List<Zone> zones = null)
        {
            Back(g, w, h); float u = Unit(w, h); if (tiles.Count == 0) { Theme.Txt(g, "Pick something to show", F(20 * u), Theme.TextMuted, new RectangleF(0, 0, w, h), Theme.H.Center); return; } foreach (var t in Arrange(tiles, w, h)) Tile(g, t.Key, t.Value, u, ctl, zones);
        }

        /// <summary>Made-up numbers for the preview, with your own timers and notes when you have them.</summary>
        public static Dash Sample(AppController c) => new Dash { V = StatsPage.Sample, Game = c.Settings.Games.FirstOrDefault() ?? "RustClient", Since = DateTime.Now.AddMinutes(-84), Song = Extras.Example, Master = .7, Apps = new List<SoundApp> { new SoundApp { Title = "Game", Volume = 1 }, new SoundApp { Title = "Discord", Volume = .8 }, new SoundApp { Title = "Spotify", Volume = .35 } }, Timers = (c.Settings.Extras.Timers ?? new List<GameTimer>()).Take(4).Select((t, i) => (t, i == 0 ? t.Seconds * .62 : 0)).ToList(), Notes = (c.Settings.Extras.Lines.Count > 0 ? c.Settings.Extras.Lines : Extras.Ideas).Take(6).ToList(), ClipsOn = true, Clips = new[] { 0, 1 }.Select(i => new ClipFile { Path = "x" + i, When = DateTime.Today.AddHours(20 + i).AddMinutes(12), Picture = CardArt.For(Presets.All[i]) }).ToList() };
    }

    /// <summary>The window on the other screen. It never takes the focus away from the game.</summary>
    public sealed class SecondScreen : IDisposable
    {
        sealed class Panel : Form
        {
            public Bitmap Pic; public Action<PointF, bool> Down, Move_; public Action Up, Sized; public Action<Point> Menu; readonly bool own;
            public Panel(bool window)
            {
                own = window; Text = AppInfo.Name; ShowInTaskbar = window; StartPosition = FormStartPosition.Manual; FormBorderStyle = window ? FormBorderStyle.Sizable : FormBorderStyle.None; BackColor = Theme.Bg; MinimumSize = window ? new Size(360, 260) : Size.Empty; try { Icon = Program.AppIcon; } catch { }
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.Opaque, true);
            }
            protected override bool ShowWithoutActivation => true; protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); OffCamera.Track(this, OffCamera.Kind.Dash); }
            protected override CreateParams CreateParams { get { var p = base.CreateParams; if (!own) p.ExStyle |= Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE; return p; } }
            protected override void WndProc(ref Message m) { if (m.Msg == 0x21 && !own) { m.Result = new IntPtr(3); return; } base.WndProc(ref m); }
            protected override void OnPaint(PaintEventArgs e) { if (Pic != null) { e.Graphics.CompositingMode = CompositingMode.SourceCopy; e.Graphics.DrawImage(Pic, e.ClipRectangle, e.ClipRectangle, GraphicsUnit.Pixel); } else e.Graphics.Clear(Theme.Bg); }
            protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Right) Menu?.Invoke(PointToScreen(e.Location)); else if (e.Button == MouseButtons.Left) Down?.Invoke(e.Location, true); }
            protected override void OnMouseMove(MouseEventArgs e) => Move_?.Invoke(e.Location, e.Button == MouseButtons.Left); protected override void OnMouseUp(MouseEventArgs e) => Up?.Invoke();
            protected override void OnResize(EventArgs e) { base.OnResize(e); Sized?.Invoke(); }
        }

        readonly AppController ctl; Panel win; readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 1000 }; readonly Dash d = new Dash(); Dictionary<string, RectangleF> places = new Dictionary<string, RectangleF>(); readonly Dictionary<string, string> drawn = new Dictionary<string, string>(); readonly List<Dash.Zone> zones = new List<Dash.Zone>(); Dash.Zone held; string made = ""; int ticks, busy; bool away; string awayGame = "";
        public SecondScreen(AppController c) { ctl = c; timer.Tick += (s, e) => Tick(); ctl.Clips.LibraryChanged += () => { if (Visible) ReadClips(); }; }
        SecondSettings S => ctl.Settings.Second; public bool Visible => win != null && !win.IsDisposed && win.Visible;
        /// <summary>The screen it's on, so dimming leaves it alone.</summary>
        public static Rectangle Taken = Rectangle.Empty;
        public bool Wants(StatKind k) => Visible && (S.Tiles.Contains("fps") && (k == StatKind.Fps || k == StatKind.Ping) || S.Tiles.Contains("load") && (k == StatKind.Cpu || k == StatKind.Memory || k == StatKind.Gpu || k == StatKind.GpuTemp));

        /// <summary>The screen it goes on, or null when there's no second one.</summary>
        public static Screen Where(string want) { var all = Screen.AllScreens; return all.FirstOrDefault(s => s.DeviceName == want && !(s.Primary && all.Length == 1)) ?? all.FirstOrDefault(s => !s.Primary); }

        bool Wanted { get { if (!S.On || !Native.IsWindows) return false; string g = ctl.Runs.Running; if (away) { if (g == awayGame) return false; away = false; } return (S.Always || g.Length > 0) && (S.Screen == "window" || Where(S.Screen) != null); } }

        public void Sync()
        {
            if (!Wanted) { Close(); return; } var scr = S.Screen == "window" ? null : Where(S.Screen); string want = scr == null ? "window" : scr.DeviceName + scr.Bounds;
            if (win == null || win.IsDisposed || made != want) { Close(); made = want; Open(scr); } Remake(); Tick();
        }
        void Open(Screen scr)
        {
            win = new Panel(scr == null) { Down = Down, Move_ = Move, Up = () => held = null, Menu = Menu }; if (scr != null) win.Bounds = Taken = scr.Bounds; else { var w = S.Window; var r = new Rectangle(w[0], w[1], w[2], w[3]); if (!Screen.AllScreens.Any(x => x.WorkingArea.IntersectsWith(r))) r.Location = new Point(80, 80); win.Bounds = r; }
            win.FormClosing += (s, e) => { if (e.CloseReason == CloseReason.UserClosing) HideNow(); }; win.Show(); if (scr != null) Native.SetWindowPos(win.Handle, S.Front ? Native.HWND_TOPMOST : IntPtr.Zero, scr.Bounds.X, scr.Bounds.Y, scr.Bounds.Width, scr.Bounds.Height, Native.SWP_NOACTIVATE);
            win.Sized = () => { if (win.WindowState == FormWindowState.Minimized) return; Keep(); Remake(); }; win.Move += (s, e) => Keep(); ticks = 0; timer.Start(); ReadClips();
        }
        void Keep() { if (made != "window" || win == null || win.WindowState != FormWindowState.Normal) return; S.Window = new[] { win.Left, win.Top, win.Width, win.Height }; ctl.SaveSoon(); }
        void Close() { timer.Stop(); made = ""; Taken = Rectangle.Empty; held = null; if (win == null) return; var w = win; win = null; w.Sized = null; if (!w.IsDisposed) { w.Hide(); w.Dispose(); } w.Pic?.Dispose(); foreach (var c in d.Clips) c.Picture?.Dispose(); d.Clips.Clear(); ctl.Stats.Sync(); }
        /// <summary>Until the next game, or until it's switched on again.</summary>
        public void HideNow() { away = true; awayGame = ctl.Runs.Running; ctl.Later(Close); }
        public void Bring() { away = false; Sync(); }
        /// <summary>For a change that only counts when the window is made.</summary>
        public void Again() { Close(); Bring(); }

        void Menu(Point p)
        {
            var m = new ContextMenuStrip(); m.Items.Add("Choose what's on it", null, (a, b) => { ctl.ShowWindowRequested?.Invoke(); Ui.Form?.ShowFromTray(); Ui.Form?.ShowPage(PageId.Second, stay: true); }); m.Items.Add("Hide it", null, (a, b) => HideNow()); m.Items.Add("Switch it off", null, (a, b) => { S.On = false; ctl.SaveSoon(); ctl.Later(Close); }); m.Show(p);
        }

        void Remake()
        {
            if (win == null || win.ClientSize.Width < 10 || win.ClientSize.Height < 10) return; var z = win.ClientSize; if (win.Pic == null || win.Pic.Size != z) { win.Pic?.Dispose(); win.Pic = new Bitmap(z.Width, z.Height, PixelFormat.Format32bppPArgb); }
            using (var g = Graphics.FromImage(win.Pic)) { Theme.Prepare(g); Dash.Back(g, z.Width, z.Height); if (S.Tiles.Count == 0) d.Draw(g, S.Tiles, z.Width, z.Height); } places = Dash.Arrange(S.Tiles, z.Width, z.Height); drawn.Clear(); zones.Clear(); Paint(); win.Invalidate();
        }

        void Tick()
        {
            if (win == null) return; if (!Wanted) { Close(); return; } d.V = ctl.Stats.Last; d.Now = DateTime.Now; d.Game = ctl.Runs.Running; d.Since = ctl.Runs.Since; d.Notes = ctl.Settings.Extras.Lines; d.ClipsOn = ctl.Settings.Clips.On; d.Filing = ctl.Clips.Filing; d.Song = ctl.Extras.Music.Now;
            var now = DateTime.UtcNow; d.Timers = (ctl.Settings.Extras.Timers ?? new List<GameTimer>()).Select(t => (t, ctl.Extras.Clocks.FirstOrDefault(c => c.Timer.Id == t.Id) is Extras.Running r ? (r.End - now).TotalSeconds : 0)).ToList();
            if (S.Tiles.Contains("music") && ticks % 2 == 0) ctl.Extras.Music.Refresh(Paint); if (S.Tiles.Contains("sound") && ticks % 3 == 0 && held == null) ReadSound(); if (ticks == 0) ctl.Stats.Sync(); if (ticks++ % 5 == 0 && S.Front && made != "window" && win.Visible) Native.SetWindowPos(win.Handle, Native.HWND_TOPMOST, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE); Paint();
        }
        void ReadSound()
        {
            if (Interlocked.CompareExchange(ref busy, 1, 0) != 0) return; ThreadPool.QueueUserWorkItem(_ => { double m = -1; List<SoundApp> a = null; try { m = ctl.Sound.Sys.Master; a = ctl.Sound.Sys.Apps(); } catch { } busy = 0; ctl.Later(() => { if (held != null) return; d.Master = m; d.Apps = (a ?? new List<SoundApp>()).Where(x => !x.System).OrderByDescending(x => GameWatch.Matches(ctl.Settings.Games, x.Program)).ThenByDescending(x => x.Active).Take(5).ToList(); Paint(); }); });
        }
        void ReadClips() { if (!S.Tiles.Contains("clips")) return; string dir = ctl.Settings.Clips.Place; ThreadPool.QueueUserWorkItem(_ => { List<ClipFile> l = null; try { l = ClipFile.In(dir, 3, out int _n); } catch { } ctl.Later(() => { if (win == null || l == null) { l?.ForEach(c => c.Picture?.Dispose()); return; } foreach (var c in d.Clips) c.Picture?.Dispose(); d.Clips = l; Paint(); }); }); }

        /// <summary>Draws the tiles that changed.</summary>
        void Paint()
        {
            if (win?.Pic == null) return; float u = Dash.Unit(win.Pic.Width, win.Pic.Height); foreach (var t in places)
            {
                string k = d.Key(t.Key); if (drawn.TryGetValue(t.Key, out var was) && was == k) continue; drawn[t.Key] = k; zones.RemoveAll(z => z.Tile == t.Key); using (var g = Graphics.FromImage(win.Pic)) { Theme.Prepare(g); g.SetClip(t.Value); d.Tile(g, t.Key, t.Value, u, ctl, zones); } win.Invalidate(Rectangle.Ceiling(t.Value));
            }
        }
        void Down(PointF p, bool on) { held = zones.LastOrDefault(z => z.R.Contains(p)); if (held == null) return; Do(p); if (!held.Drag) held = null; }
        void Move(PointF p, bool button) { if (win != null) win.Cursor = zones.Any(z => z.R.Contains(p)) ? Cursors.Hand : Cursors.Default; if (held != null && button) Do(p); }
        void Do(PointF p) { try { held.Do(Math.Max(0, Math.Min(1, (p.X - held.R.X) / held.R.Width))); } catch (Exception ex) { Program.Log(ex, quiet: true); } var z = held; Tick(); if (z.Drag) held = zones.FirstOrDefault(x => x.Tile == z.Tile && Math.Abs(x.R.Y - z.R.Y) < 1) ?? z; }
        public void Dispose() { S.ToString(); timer.Dispose(); Close(); }
    }

    public sealed class SecondPage : FlowPage
    {
        static SecondSettings T => Ctl.Settings.Second; public SecondPage() { Title = "Second screen"; Subtitle = "Your stats, music, volumes, timers and clips on the other monitor while you play."; Split = 0.5f; }
        void Edited(bool again = true) { Ctl.SaveSoon(); Ctl.Second.Bring(); if (again) Rebuild(); }

        sealed class Stage : Widget
        {
            readonly Dash d = Dash.Sample(Ctl); Bitmap pic; string key = ""; public void Drop() { pic?.Dispose(); pic = null; }
            protected override void PaintSelf(Graphics g)
            {
                var r = Bounds; var scr = Native.IsWindows ? SecondScreen.Where(T.Screen)?.Bounds ?? new Rectangle(0, 0, 1920, 1080) : new Rectangle(0, 0, 1920, 1080); float k = Math.Min((r.Width - 40 * S) / scr.Width, (r.Height - 46 * S) / scr.Height), w = scr.Width * k, h = scr.Height * k; var m = new RectangleF(r.X + (r.Width - w) / 2, r.Y + (r.Height - 26 * S - h) / 2, w, h); string now = string.Join(",", T.Tiles) + (int)w + "x" + (int)h;
                Theme.Card(g, r, 20); if (pic == null || key != now) { Drop(); key = now; pic = new Bitmap(Math.Max(1, (int)w), Math.Max(1, (int)h), PixelFormat.Format32bppPArgb); using (var bg = Graphics.FromImage(pic)) { Theme.Prepare(bg); d.Draw(bg, T.Tiles, pic.Width, pic.Height); } }
                Theme.Glow(g, m, 10 * S, Theme.Accent, 16 * S, T.On ? 60 : 20); Theme.FillRound(g, RectangleF.Inflate(m, 6 * S, 6 * S), 12 * S, Theme.Black(200)); g.DrawImage(pic, (int)m.X, (int)m.Y, pic.Width, pic.Height); Theme.StrokeRound(g, RectangleF.Inflate(m, 6 * S, 6 * S), 12 * S, Theme.White(50), Math.Max(1, 1.4f * S)); Theme.FillRound(g, new RectangleF(m.X + m.Width / 2 - 46 * S, m.Bottom + 13 * S, 92 * S, 5 * S), 2.5f * S, Theme.White(50));
            }
        }
        Stage stage;

        protected override void BuildCards()
        {
            stage?.Drop(); stage = SetTop(new Stage(), w => 400 * S, r => stage.Bounds = r); var scr = Screen.AllScreens; bool none = Native.IsWindows && scr.Length < 2;
            var use = Card(0, "Dashboard", "When and where", Icons.Monitor, Theme.Accent); use.AddRow(SwitchRow("Second screen", () => none && T.Screen != "window" ? "Windows sees only one screen. Connect another one, or show it in a window below." : "Covers the other screen. The game keeps the keyboard and mouse.", () => T.On, v => { T.On = v; Edited(); }));
            use.AddRow(new ControlRow("Show it on", () => T.Screen == "window" ? "A window you can move and size, for one monitor or while you work." : "Clicks on it don't take you out of the game.", Picker(() => T.Screen == "window" ? "A window" : none ? "No second screen" : Name(SecondScreen.Where(T.Screen), scr), () => scr.Where(s => !s.Primary || scr.Length > 1).Select(s => (Name(s, scr), T.Screen == s.DeviceName || T.Screen == "" && s == SecondScreen.Where(""), (Action)(() => { T.Screen = s.DeviceName; Edited(); }))).Concat(new[] { ("A window", T.Screen == "window", (Action)(() => { T.Screen = "window"; Edited(); })) })), 190, 38));
            use.AddRow(new ControlRow("When", null, new Segmented { Options = new[] { "While I play", "Always" }, Get = () => T.Always ? 1 : 0, Set = i => { T.Always = i == 1; Edited(false); } }, 220)); if (T.Screen != "window") use.AddRow(SwitchRow("In front of other windows", () => "Off: you can put Discord or a browser over it.", () => T.Front, v => { T.Front = v; Ctl.SaveSoon(); Ctl.Second.Again(); }));
            use.FooterNote = () => "Right-click it to hide it until the next game. In exclusive fullscreen some games minimize when you click another screen; borderless doesn't have that.";
            var on = Card(1, "Parts", "What's on it", Icons.Layout, Theme.Blue); foreach (var t in Dash.All) { var x = t; on.AddRow(SwitchRow(x.name, x.note.Length > 0 ? () => x.note : (Func<string>)null, () => T.Tiles.Contains(x.id), v => { if (v) T.Tiles = Dash.All.Select(a => a.id).Where(i => i == x.id || T.Tiles.Contains(i)).ToList(); else T.Tiles.Remove(x.id); Edited(false); Ui.Invalidate(); })); }
            on.FooterNote = () => "Everything resizes to fill the screen, also when it's turned upright. FPS needs the permission from the Stats overlay page.";
        }
        static string Name(Screen s, Screen[] all) => s == null ? "No second screen" : (s.Primary ? "Main screen" : "Screen " + (Array.FindIndex(all, x => x.DeviceName == s.DeviceName) + 1)) + ", " + s.Bounds.Width + " × " + s.Bounds.Height;
        public override void Release() { stage?.Drop(); }
    }
}
