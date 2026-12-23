using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace Vivid
{
    /// <summary>Seven days of playing in a few numbers.</summary>
    public sealed class Recap
    {
        public DateTime From, To; public int[] Days = new int[7]; public List<(string game, int seconds)> Games = new List<(string, int)>(); public int Total, Before, Sessions, Clips = -1, AimRounds, AimBest, AimBefore, AimMode; public Session Best, Longest;
        public bool Empty => Total == 0 && AimRounds == 0;

        /// <summary>The seven days that end today, or "back" times seven days earlier.</summary>
        public static Recap Make(IEnumerable<Session> sessions, IEnumerable<AimScore> aim, DateTime today, int back = 0)
        {
            var r = new Recap { To = today.Date.AddDays(1 - 7 * back) }; r.From = r.To.AddDays(-7); var all = sessions.ToList(); var l = all.Where(s => s.When >= r.From && s.When < r.To).ToList();
            foreach (var s in l) r.Days[Math.Max(0, Math.Min(6, (int)(s.When.Date - r.From).TotalDays))] += s.Seconds; r.Total = l.Sum(s => s.Seconds); r.Sessions = l.Count; r.Before = all.Where(s => s.When >= r.From.AddDays(-7) && s.When < r.From).Sum(s => s.Seconds);
            r.Games = l.GroupBy(s => s.Game, StringComparer.OrdinalIgnoreCase).Select(g => (g.Key, g.Sum(s => s.Seconds))).OrderByDescending(g => g.Item2).ToList(); r.Longest = l.OrderByDescending(s => s.Seconds).FirstOrDefault(); r.Best = l.Where(s => s.HasFps && s.Seconds >= 600).OrderByDescending(s => s.Fps).FirstOrDefault();
            DateTime At(AimScore s) => new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(s.When).ToLocalTime(); var w = aim.Where(s => At(s) >= r.From && At(s) < r.To).ToList(); r.AimRounds = w.Count;
            var kind = w.GroupBy(s => (s.Mode, s.Seconds, s.Size)).OrderByDescending(g => g.Count()).FirstOrDefault(); if (kind != null) { r.AimMode = kind.Key.Mode; r.AimBest = kind.Max(s => s.Points); r.AimBefore = aim.Where(s => At(s) < r.From && s.Mode == kind.Key.Mode && s.Seconds == kind.Key.Seconds && s.Size == kind.Key.Size).Select(s => s.Points).DefaultIfEmpty(0).Max(); }
            return r;
        }
        public static string Hours(int s) => s < 3600 ? Math.Max(0, s / 60) + " min" : (s / 3600.0).ToString(s < 36000 ? "0.#" : "0", CultureInfo.InvariantCulture) + " h";
        public string Dates => From.ToString("MMM d", CultureInfo.InvariantCulture) + " – " + To.AddDays(-1).ToString(To.AddDays(-1).Month == From.Month ? "%d" : "MMM d", CultureInfo.InvariantCulture);

        /// <summary>The card, 1200 × 675, in the app's own colors.</summary>
        public Bitmap Draw(Func<string, Bitmap> cover = null)
        {
            const int W = 1200, H = 675; var b = new Bitmap(W, H, PixelFormat.Format32bppPArgb); var fonts = new List<Font>(); using (var g = Graphics.FromImage(b))
            {
                Theme.Prepare(g); Font F(float px, bool bold = false) { var f = new Font(bold ? Theme.SemiboldFamily : Theme.RegularFamily, px, FontStyle.Regular, GraphicsUnit.Pixel); fonts.Add(f); return f; } void T(string s, Font f, Color c, float x, float y, float w, float h, Theme.H a = Theme.H.Left) => Theme.Txt(g, s, f, c, new RectangleF(x, y, w, h), a);
                using (var br = new SolidBrush(Theme.Bg)) g.FillRectangle(br, 0, 0, W, H); Theme.RadialGlow(g, new PointF(150, 40), 640, 420, Theme.AccentMid, 58); Theme.RadialGlow(g, new PointF(W, H), 620, 460, Theme.AccentEnd, 44);
                void Box(float x, float y, float w, float h) { var r = new RectangleF(x, y, w, h); Theme.FillRound(g, r, 22, Theme.WithAlpha(Theme.Mix(Theme.Bg, Theme.Surface3, .8f), 200)); Theme.StrokeRound(g, r, 22, Theme.White(26), 1.4f); }
                Theme.DrawLogo(g, new RectangleF(46, 40, 44, 44)); T(AppInfo.Name, F(24, true), Theme.Text, 100, 40, 300, 44); T("My week", F(24, true), Theme.Text, 600, 34, 554, 32, Theme.H.Right); T(Dates, F(17), Theme.TextMuted, 600, 64, 554, 24, Theme.H.Right);

                T(Hours(Total), F(96, true), Theme.Accent, 42, 104, 520, 112); string than = Before > 0 && Total > 0 ? (Math.Abs(Total - Before) < 600 ? "About the same as the week before" : Hours(Math.Abs(Total - Before)) + (Total > Before ? " more" : " less") + " than the week before") : Sessions + (Sessions == 1 ? " session" : " sessions"); T("played", F(20), Theme.TextMuted, 50, 212, 300, 28); T(than, F(17), Theme.TextDim, 50, 240, 520, 24);
                // the days
                Box(46, 288, 520, 338); T("Every day", F(17, true), Theme.TextMuted, 72, 306, 300, 24); int hi = Math.Max(3600, Days.Max()); for (int i = 0; i < 7; i++) { float x = 76 + i * 67, h = Math.Max(5, 190f * Days[i] / hi), y = 566 - h; Theme.FillRound(g, new RectangleF(x, 376, 42, 190), 9, Theme.White(12)); if (Days[i] > 0) using (var br = Theme.Gradient(new RectangleF(x, y - 1, 42, h + 2), Theme.AccentLight, Theme.AccentEnd, 90)) Theme.FillRound(g, new RectangleF(x, y, 42, h), Math.Min(9, h / 2), br); T(From.AddDays(i).ToString("ddd", CultureInfo.InvariantCulture), F(15), Theme.TextMuted, x - 12, 574, 66, 24, Theme.H.Center); if (Days[i] >= 60) T(Hours(Days[i]), F(13.5f, true), Days[i] == Days.Max() ? Theme.Text : Theme.TextDim, x - 14, 348, 70, 22, Theme.H.Center); }
                // the games
                Box(588, 112, 566, 270); T("Most played", F(17, true), Theme.TextMuted, 614, 128, 300, 24); if (Games.Count == 0) T("No games this week", F(18), Theme.TextDim, 614, 210, 510, 40, Theme.H.Center); for (int i = 0; i < Math.Min(3, Games.Count); i++) { var (n, s) = Games[i]; float y = 164 + i * 70; var c = new RectangleF(614, y, 40, 58); var pic = cover?.Invoke(n); if (pic != null) { var st = g.Save(); using (var clip = Theme.Round(c, 7)) g.SetClip(clip, CombineMode.Intersect); Scene.DrawCover(g, pic, c); g.Restore(st); } else { Theme.FillRound(g, c, 7, Theme.WithAlpha(Theme.Accent, 60)); T(GameWatch.Pretty(n).Substring(0, 1), F(22, true), Theme.AccentLight, c.X, c.Y, c.Width, c.Height, Theme.H.Center); } T(GameWatch.Pretty(n), F(20, true), Theme.Text, 670, y + 2, 330, 30); T(Hours(s), F(20, true), Theme.AccentLight, 960, y + 2, 168, 30, Theme.H.Right); var q = new RectangleF(670, y + 40, 458, 7); Theme.FillRound(g, q, 3.5f, Theme.White(20)); Theme.FillRound(g, new RectangleF(q.X, q.Y, Math.Max(7, q.Width * s / Math.Max(1, Games[0].seconds)), q.Height), 3.5f, Theme.Accent); }
                // four facts
                var facts = new List<(string t, string v, string d)> { ("Longest session", Longest == null ? "–" : Hours(Longest.Seconds), Longest == null ? "" : GameWatch.Pretty(Longest.Game)), ("Best average FPS", Best == null ? "–" : Math.Round(Best.Fps).ToString(), Best == null ? "needs 10 minutes" : GameWatch.Pretty(Best.Game)), ("Aim trainer", AimRounds == 0 ? "–" : AimBest.ToString(), AimRounds == 0 ? "no rounds" : AimBefore > 0 && AimBest > AimBefore ? "+" + (AimBest - AimBefore) + " on your best" : AimRun.Names[AimMode] + ", " + AimRounds + (AimRounds == 1 ? " round" : " rounds")), ("Clips saved", Clips < 0 ? "–" : Clips.ToString(), "") };
                for (int i = 0; i < 4; i++) { float x = 588 + i % 2 * 291, y = 404 + i / 2 * 116; Box(x, y, 275, 106); var f = facts[i]; T(f.t, F(15), Theme.TextMuted, x + 20, y + 10, 240, 22); T(f.v, F(34, true), Theme.Text, x + 20, y + 32, 240, 42); T(f.d, F(14.5f), i == 2 && AimBefore > 0 && AimBest > AimBefore ? Theme.Green : Theme.TextDim, x + 20, y + 74, 240, 22); }
            }
            foreach (var f in fonts) f.Dispose(); return b;
        }
    }

    public sealed class RecapDialog : Dialog
    {
        static AppController Ctl => Ui.Form.Ctl; int back; Recap r; Bitmap pic; Label lt, lm; Button older, newer, copy, save, close; RectangleF at; readonly Dictionary<string, Bitmap> covers = new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase); int job;
        public RecapDialog() { W = 860; Hh = 620; Loose = true; }
        void Read()
        {
            r = Recap.Make(Ctl.History.All, Ctl.Settings.Aim.Scores, Now, back); Draw(); if (!Native.IsWindows) return; int my = ++job; var x = r; string dir = Ctl.Settings.Clips.Place; var games = r.Games.Take(3).Select(g => g.game).Where(g => !covers.ContainsKey(g)).ToList(); var found = Library.Everything ?? new List<FoundGame>();
            BoostPage.Work(() => { int n = -1; var l = new Dictionary<string, Bitmap>(); try { ClipFile.In(dir, 0, out n, d => d >= x.From && d < x.To); if (found.Count == 0 && games.Count > 0) found = Library.All(Library.Find()); string steam = Library.SteamPlace(); foreach (var s in ShelfGame.Make(found.Where(f => games.Contains(f.Program, StringComparer.OrdinalIgnoreCase)), steam, new Dictionary<string, PlayTime>(), new Session[0])) l[s.Game.Program] = Covers.Tile(s, 80, 116, 0); } catch (Exception ex) { Program.Log(ex, quiet: true); } return () => { if (my != job) { foreach (var b in l.Values) b.Dispose(); return; } foreach (var c in l) covers[c.Key] = c.Value; x.Clips = n; Draw(); Ui.Invalidate(); }; });
        }
        static DateTime Now => Native.IsWindows ? DateTime.Now : new DateTime(2026, 12, 22, 21, 0, 0);
        void Draw() { pic?.Dispose(); pic = r.Draw(n => covers.TryGetValue(n, out var b) ? b : null); }
        public void Demo(Dictionary<string, Bitmap> c, int clips) { foreach (var x in c) covers[x.Key] = x.Value; r.Clips = clips; Draw(); }
        public override void Build()
        {
            Children.Clear(); if (r == null) Read(); lt = Add(new Label { Text = "Your week", Font = Theme.F(20, semibold: true) }); lm = Add(new Label { TextFn = () => r.Dates + (r.Empty ? ". Nothing noted in these days." : ""), Font = Theme.F(13), Color = Theme.TextMuted }); void Go(int d) { back = Math.Max(0, back + d); Read(); Ui.Invalidate(); }
            older = Add(new Button { Text = "Week before", Style = BtnStyle.Secondary, OnClick = () => Go(1) }); newer = Add(new Button { Text = "Week after", Style = BtnStyle.Secondary, EnabledWhen = () => back > 0, OnClick = () => Go(-1) }); close = Add(new Button { Text = "Close", Style = BtnStyle.Ghost, OnClick = () => Ui.Form.CloseDialog() });
            save = Add(new Button { Text = "Save picture…", Style = BtnStyle.Secondary, OnClick = () => { using (var d = new SaveFileDialog { Filter = "Picture (*.png)|*.png", FileName = AppInfo.Name + " week " + r.From.ToString("yyyy-MM-dd") + ".png", InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures) }) if (d.ShowDialog(Ui.Form) == DialogResult.OK) try { pic.Save(d.FileName, ImageFormat.Png); Ui.Form.ShowToast("Saved"); } catch { Ui.Form.ShowToast("Could not save it there"); } } });
            copy = Add(new Button { Text = "Copy picture", Style = BtnStyle.Primary, OnClick = () => { try { using (var b = new Bitmap(pic.Width, pic.Height, PixelFormat.Format24bppRgb)) { using (var g = Graphics.FromImage(b)) g.DrawImage(pic, 0, 0, pic.Width, pic.Height); Clipboard.SetImage(b); } Ui.Form.ShowToast("Copied. Paste it in Discord or anywhere else"); } catch { Ui.Form.ShowToast("Windows didn't let me copy it"); } } });
        }
        public override void Layout(RectangleF full)
        {
            float k = Math.Min(1, Math.Min((full.Width / S - 40) / 860, (full.Height / S - 40) / 620)); W = 860 * k; Hh = (808 * 675 / 1200f) * k + 166; base.Layout(full); float p = 26 * S, w = Card.Width - 2 * p; lt.Bounds = new RectangleF(Card.X + p, Card.Y + 16 * S, 300 * S, 28 * S); lm.Bounds = new RectangleF(Card.X + p, Card.Y + 44 * S, 420 * S, 20 * S); newer.Bounds = new RectangleF(Card.Right - p - 112 * S, Card.Y + 22 * S, 112 * S, 36 * S); older.Bounds = new RectangleF(newer.Bounds.X - 120 * S, Card.Y + 22 * S, 112 * S, 36 * S); at = new RectangleF(Card.X + p, Card.Y + 76 * S, w, w * 675 / 1200); float by = Card.Bottom - 20 * S - 40 * S; copy.Bounds = new RectangleF(Card.Right - p - 128 * S, by, 128 * S, 40 * S); save.Bounds = new RectangleF(copy.Bounds.X - 142 * S, by, 132 * S, 40 * S); close.Bounds = new RectangleF(Card.X + p - 10 * S, by, 84 * S, 40 * S);
        }
        protected override void PaintSelf(Graphics g) { base.PaintSelf(g); if (pic == null) return; var im = g.InterpolationMode; g.InterpolationMode = InterpolationMode.HighQualityBicubic; var st = g.Save(); using (var c = Theme.Round(at, 14 * S)) g.SetClip(c, CombineMode.Intersect); g.DrawImage(pic, at); g.Restore(st); g.InterpolationMode = im; Theme.StrokeRound(g, at, 14 * S, Theme.White(40), Math.Max(1, S)); }
        public override void Closed() { job++; pic?.Dispose(); pic = null; foreach (var b in covers.Values) b.Dispose(); covers.Clear(); }
    }
}
