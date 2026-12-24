using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace Vivid
{
    /// <summary>All backgrounds as little pictures in your own colors.</summary>
    public sealed class BackdropGallery : Widget
    {
        static readonly Dictionary<string, Bitmap> pics = new Dictionary<string, Bitmap>(); static readonly HashSet<string> asked = new HashSet<string>();
        public static void Forget() { foreach (var b in pics.Values) b.Dispose(); pics.Clear(); asked.Clear(); }

        sealed class Card : Widget
        {
            public BackdropSettings Look; public string Name; public WholeLook Whole; public Func<bool> On; public Action Pick; public Action<PointF> More; public Icons.Drawer Icon;
            public override bool Interactive => true;
            public override void Click() => Pick();
            public override void RightClick(PointF p) => More?.Invoke(p);
            public override string Tooltip => More == null ? null : "Right-click for more";

            // a complete look shows its own colors, not the ones in use
            Color Dark => Whole == null ? Theme.Bg : Looks.BackOf(new LookSettings { Back = Whole.Back, CustomBack = Whole.BackColor }).Bg; Color Lead => Whole == null ? Theme.Accent : Looks.AccentOf(new LookSettings { Accent = Whole.Accent });
            Color[] Cols() => Whole != null && !Whole.Own ? new[] { Lead, Looks.Turn(Lead, 52, 0.95), Looks.Turn(Lead, 118, 1.0) } : Backdrops.ColorsOf(Look);

            string Key()
            {
                var c = Cols();
                return Look.Kind + "|" + Look.Detail + "|" + string.Join(",", c.Select(x => x.ToArgb())) + "|" + Dark.ToArgb() + "|" + (int)Bounds.Width + "x" + (int)Bounds.Height;
            }

            // once its picture is there it's drawn once and copied, there can be thirty of these on a page
            protected override string CacheKey() { pics.TryGetValue(Key(), out var pic); return pic == null && Icon == null && Ui.Form.Comp != null ? null : RenderCache.Key("look", Key(), Scene.IdOf(pic), Name, Icon == null ? "" : Icon.Method.Name, Q(Anim.To(this, "on", On() ? 1 : 0, 14f)), Q(HoverT), Q(Anim.To(this, "pic", pic != null ? 1 : 0, 8f)), Theme.Accent); }
            protected override void PaintSelf(Graphics g)
            {
                var r = Bounds; float t = Anim.To(this, "on", On() ? 1 : 0, 14f), h = HoverT, rad = 13 * S;
                string k = Key(); pics.TryGetValue(k, out var pic); float seen = Anim.To(this, "pic", pic != null ? 1 : 0, 8f);
                using (var path = Theme.Round(r, rad))
                {
                    var c = Cols();
                    using (var b = Theme.Gradient(r, Theme.Mix(Dark, c[0], .35f), Theme.Mix(Dark, c[1], .25f), 35f)) g.FillPath(b, path);
                    if (pic != null)
                    {
                        // a brush with the picture on it, so the corners stay smooth
                        using (var a = new System.Drawing.Imaging.ImageAttributes())
                        {
                            a.SetColorMatrix(new System.Drawing.Imaging.ColorMatrix { Matrix33 = seen });
                            using (var b = new TextureBrush(pic, new Rectangle(0, 0, pic.Width, pic.Height), a)) { b.TranslateTransform((int)r.X, (int)r.Y); g.FillPath(b, path); }
                        }
                    }
                    else if (Ui.Form.Comp != null && Icon == null && asked.Add(k))
                    {
                        int w = Math.Max(8, (int)Math.Ceiling(r.Width)), hh = Math.Max(8, (int)Math.Ceiling(r.Height)); var form = Ui.Form;
                        Ui.Form.Comp.Thumb(Look, c, Dark, w, hh, px =>
                        {
                            try
                            {
                                form.BeginInvoke(new Action(() =>
                                {
                                    var b = new Bitmap(w, hh, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
                                    var d = b.LockBits(new Rectangle(0, 0, w, hh), System.Drawing.Imaging.ImageLockMode.WriteOnly, b.PixelFormat);
                                    System.Runtime.InteropServices.Marshal.Copy(px, 0, d.Scan0, px.Length); b.UnlockBits(d);
                                    if (pics.Count > 90) Forget();
                                    if (pics.TryGetValue(k, out var old)) old.Dispose();
                                    pics[k] = b; Ui.Invalidate();
                                }));
                            }
                            catch { }
                        });
                    }
                    if (Icon != null) Icon(g, new RectangleF(r.X + (r.Width - 24 * S) / 2, r.Y + r.Height * .26f, 24 * S, 24 * S), Theme.Mix(Theme.TextMuted, Theme.Text, h));
                    var low = new RectangleF(r.X, r.Bottom - r.Height * .55f, r.Width, r.Height * .55f + 1); var st = g.Save(); g.SetClip(low, CombineMode.Intersect);
                    using (var b = Theme.Gradient(low, Theme.Black(0), Theme.Black(175), 90f)) g.FillPath(b, path); g.Restore(st);
                    if (h > 0) using (var b = new SolidBrush(Theme.White((int)(16 * h)))) g.FillPath(b, path);
                }
                if (Whole != null) using (var dot = new SolidBrush(Lead)) g.FillEllipse(dot, r.X + 11 * S, r.Y + 11 * S, 10 * S, 10 * S);
                Theme.Txt(g, Name, Theme.F(12.5f, semibold: true), Color.White, new RectangleF(r.X + 11 * S, r.Bottom - 27 * S, r.Width - 20 * S, 20 * S));
                Theme.StrokeRound(g, r, rad, Theme.Mix(Theme.White(34 + (int)(40 * h)), Theme.Accent, t), Math.Max(1, S) * (1 + t));
                if (t > 0) { float d = 18 * S; var b = new RectangleF(r.Right - d - 8 * S, r.Y + 8 * S, d, d); using (var br = new SolidBrush(Theme.WithAlpha(Theme.Accent, (int)(255 * t)))) g.FillEllipse(br, b); Icons.Check(g, RectangleF.Inflate(b, -4 * S, -4 * S), Theme.OnAccent); }
            }
        }

        public void Card_(string name, BackdropSettings look, Func<bool> on, Action pick, Action<PointF> more = null, Icons.Drawer icon = null, WholeLook whole = null) => Add(new Card { Whole = whole, Name = name, Look = look, On = on, Pick = pick, More = more, Icon = icon });

        int Cols(float w) => Math.Max(3, (int)((w + 12 * S) / (190 * S)));
        float CardH(float w) { int c = Cols(w); return (w - (c - 1) * 12 * S) / c * 9 / 16; }
        public float Measure(float w) { int rows = (Children.Count + Cols(w) - 1) / Cols(w); return rows * (CardH(w) + 12 * S) - 12 * S; }
        public void Layout(RectangleF r)
        {
            Bounds = r; int c = Cols(r.Width); float w = (r.Width - (c - 1) * 12 * S) / c, h = CardH(r.Width);
            for (int i = 0; i < Children.Count; i++) Children[i].Bounds = new RectangleF(r.X + i % c * (w + 12 * S), r.Y + i / c * (h + 12 * S), w, h);
        }
    }

    public sealed partial class SettingsPage
    {
        BackdropGallery gallery; Segmented groups; static int group;

        void BuildBackground()
        {
            var l = Ctl.Settings.Look; var b = l.Backdrop;
            void Edit(Action<BackdropSettings> change, bool rebuild = false)
            {
                change(b); b.Sanitize(); Ui.Form.BackgroundChanged(); Ctl.SaveSoon();
                if (rebuild) { float o = scroll.Offset; Build(); Relayout(); scroll.Offset = o; scroll.ClampOffset(); LayoutScroll(); }
                Ui.Invalidate();
            }
            void Use(BackdropSettings n) { l.Backdrop = b = n; Edit(x => { }, true); }
            void PickFile() { string f = Ui.Form.PickBackdropFile(); if (f != null) Edit(x => { x.Kind = "media"; x.File = f; }, true); }

            groups = scroll.Add(new Segmented { Options = new[] { "All" }.Concat(Backdrops.Groups).ToArray(), Get = () => group, Set = i => { group = i; Ui.Form.Blend(); Build(); Relayout(); Ui.Invalidate(); } });
            gallery = scroll.Add(new BackdropGallery());
            foreach (var d in Backdrops.All)
            {
                if (group > 0 && d.Group != Backdrops.Groups[group - 1]) continue;
                var id = d.Id; var look = b.Clone(); look.Kind = id; if (!b.ThemeColors && b.Kind != id) look.Detail = 100;
                gallery.Card_(d.Name, look, () => l.Backdrop.Kind == id, () => Edit(x => x.Kind = id, true));
            }
            gallery.Card_(b.File.Length > 0 ? System.IO.Path.GetFileName(b.File) : "Your own file", new BackdropSettings { Kind = "media" }, () => l.Backdrop.Kind == "media", () => { if (b.File.Length > 0 && b.Kind != "media") Edit(x => x.Kind = "media", true); else PickFile(); }, null, Icons.Plus);
            if (group == 0) foreach (var m in l.MyBackdrops)
            {
                var s = m;
                gallery.Card_(s.Name, s.Look, () => l.Backdrop.SameAs(s.Look), () => Use(s.Look.Clone()), at =>
                {
                    var menu = Ui.Form.NewMenu();
                    menu.Items.Add("Rename…", null, (o, e) => Ui.Form.Prompt("Rename background", "Give it a new name.", s.Name, "Rename", n => { s.Name = Sight.CleanName(n); Edit(x => { }, true); }));
                    menu.Items.Add("Delete", null, (o, e) => { l.MyBackdrops.Remove(s); Edit(x => { }, true); }).ForeColor = Theme.Red;
                    Ui.Form.ShowMenu(menu, at);
                }, s.Look.Kind == "media" ? Icons.Play : null);
            }

            if (!Ui.Form.OnGpu && Native.IsWindows)
            {
                var no = new Section("Graphics card", l.UseGpu ? "Not available" : "Switched off", Icons.Info, Theme.Amber);
                no.AddRow(new ControlRow("Moving backgrounds", () => l.UseGpu ? "They need a graphics card with DirectX 10 or newer, and this PC didn't offer one. The window shows a still background instead." : "Switched off, so the window shows a still background.",
                    new Button { Text = l.UseGpu ? "Try again" : "Turn on", Style = BtnStyle.Primary, OnClick = () => { l.UseGpu = true; Ctl.SaveSoon(); Ui.Form.GpuSettingChanged(); } }, 110, 38));
                sections.Add(scroll.Add(no));
            }

            var how = new Section("Motion", "How it moves", Icons.Pulse, Theme.Accent);
            how.AddRow(new SliderRow("Speed", 0, 300, 100, 10, () => b.Speed, v => Edit(x => x.Speed = (int)v), v => v < 1 ? "Still" : Math.Round(v) + "%", SliderLook.Accent));
            how.AddRow(new SliderRow("Brightness", 10, 100, 75, 5, () => b.Strength, v => Edit(x => x.Strength = (int)v), v => Math.Round(v) + "%", SliderLook.Accent));
            how.AddRow(new SliderRow("Detail", 50, 250, 100, 10, () => b.Detail, v => Edit(x => x.Detail = (int)v), v => Math.Round(v) + "%", SliderLook.Accent));
            if (Backdrops.Find(b.Kind).Sky) how.AddRow(new SliderRow("Stars", 0, 100, 60, 5, () => b.Stars, v => Edit(x => x.Stars = (int)v), v => v < 1 ? "None" : Math.Round(v) + "%", SliderLook.Accent));
            how.AddRow(new ControlRow("Reacts to you", () => "The background moves with your mouse.", new Toggle { Get = () => b.React, Set = v => Edit(x => x.React = v) }, 44, 24));
            how.AddRow(ClickRow());
            if (b.Kind == "media")
            {
                how.AddRow(new ControlRow("Slow drift", () => "Zooms and pans very slightly, so a still picture feels alive.", new Toggle { Get = () => b.Drift, Set = v => Edit(x => x.Drift = v) }, 44, 24));
                how.AddRow(new ControlRow("Your file", () => System.IO.Path.GetFileName(b.File) + ". Videos play without sound.", new Button { Text = "Change…", Style = BtnStyle.Secondary, OnClick = PickFile }, 110, 38));
            }
            sections.Add(scroll.Add(how));

            var col = new Section("Colors", "Its colors", Icons.Drop, Theme.Blue);
            if (b.Kind != "media")
            {
                col.AddRow(new ControlRow("Match the app's theme", () => "Follows the main color on the Look tab.", new Toggle { Get = () => b.ThemeColors, Set = v => Edit(x => { if (!v) { var c = Backdrops.ColorsOf(x); x.ColorA = c[0].ToArgb() & 0xFFFFFF; x.ColorB = c[1].ToArgb() & 0xFFFFFF; x.ColorC = c[2].ToArgb() & 0xFFFFFF; } x.ThemeColors = v; }, true) }, 44, 24));
                if (!b.ThemeColors) col.AddRow(new ThreeColors(b, () => Edit(x => { }, true)));
                var d = Backdrops.Find(b.Kind);
                col.AddRow(new ControlRow("Suggested colors", () => "The ones " + d.Name + " was made with.", new Button { Text = "Use", Style = BtnStyle.Secondary, OnClick = () => Edit(x => { x.ThemeColors = false; x.ColorA = d.A; x.ColorB = d.B; x.ColorC = d.C; }, true) }, 110, 38));
            }
            col.AddRow(new ControlRow("Surprise me", () => "A random background in colors that go together.", new Button { Text = "Shuffle", Icon = Icons.Dice, IconSize = 16, Style = BtnStyle.Primary, OnClick = () => Use(Backdrops.Surprise(rnd, b.Kind)) }, 116, 38));
            col.AddRow(new ChoiceRow("A new one by itself", 3, 34, 3, i => new[] { "Never", "Every start", "Every day" }[i], i => l.Shuffle == i, i => { l.Shuffle = i; l.Shuffled = i == 0 ? "" : DateTime.Now.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture); Ctl.SaveSoon(); Ui.Invalidate(); }));
            col.AddRow(new ControlRow("Save this one", () => "Keeps it above with your own name. It also goes along in setup codes.", new Button { Text = "Save…", Style = BtnStyle.Secondary, EnabledWhen = () => !l.MyBackdrops.Any(m => m.Look.SameAs(l.Backdrop)) && l.MyBackdrops.Count < 40, OnClick = () => Ui.Form.Prompt("Save background", "What should it be called?", Backdrops.Find(b.Kind).Name, "Save", n => { l.MyBackdrops.Add(new SavedBackdrop { Name = Sight.CleanName(n), Look = l.Backdrop.Clone() }); l.Sanitize(); b = l.Backdrop; Edit(x => { }, true); }) }, 110, 38));
            sections.Add(scroll.Add(col));

            var glass = new Section("Panels", "Glass", Icons.Stretch, Theme.Green);
            glass.AddRow(new SliderRow("How solid", 30, 100, 72, 2, () => l.Glass, v => { l.Glass = (int)v; Theme.SetGlass(l); RenderCache.Clear(); Ctl.SaveSoon(); Ui.Invalidate(); }, v => Math.Round(v) + "%", SliderLook.Accent, null, () => Ui.Form.OnGpu));
            glass.AddRow(new SliderRow("Frost", 0, 100, 100, 5, () => l.Frost, v => { l.Frost = (int)v; Ui.Form.SyncBackdrop(); Ctl.SaveSoon(); Ui.Invalidate(); }, v => v < 1 ? "Clear" : Math.Round(v) + "%", SliderLook.Accent, null, () => Ui.Form.OnGpu));
            sections.Add(scroll.Add(glass));

            var use = new Section("Performance", "Light on your PC", Icons.Gauge, Theme.Amber);
            use.AddRow(new ChoiceRow("Frames a second", 3, 34, 3, i => i == 0 ? "30" : i == 1 ? "60" : "Your screen's", i => l.BackFps == new[] { 30, 60, 0 }[i], i => { l.BackFps = new[] { 30, 60, 0 }[i]; Ui.Form.SyncBackdrop(); Ctl.SaveSoon(); Ui.Invalidate(); }));
            use.AddRow(new ControlRow("Keep moving in the background", () => "Off: it freezes as soon as another window is in front. It always freezes while a game runs.", new Toggle { Get = () => l.BackAway, Set = v => { l.BackAway = v; Ctl.SaveSoon(); } }, 44, 24));
            use.AddRow(new ControlRow("Use the graphics card", () => "Off uses less power, but the background stands still and panels aren't frosted.", new Toggle { Get = () => l.UseGpu, Set = v => { l.UseGpu = v; Ctl.SaveSoon(); Ui.Form.GpuSettingChanged(); } }, 44, 24));
            sections.Add(scroll.Add(use));
        }
        static ControlRow ClickRow() => new ControlRow("Click animation", () => "Ripples spread over the background where you click.", new Toggle { Get = () => Ctl.Settings.Look.Clicks, Set = v => { Ctl.Settings.Look.Clicks = v; Ctl.SaveSoon(); Ui.Invalidate(); } }, 44, 24);
        static readonly Random rnd = new Random();

        sealed class ThreeColors : Row
        {
            readonly Swatch[] s = new Swatch[3]; static readonly string[] Names = { "Main", "Second", "Highlight" };
            public ThreeColors(BackdropSettings b, Action done)
            {
                H = 92;
                for (int i = 0; i < 3; i++)
                {
                    int k = i; int Get() => k == 0 ? b.ColorA : k == 1 ? b.ColorB : b.ColorC;
                    s[i] = Add(new Swatch { Color = Backdrops.Rgb(Get()), Hint = "Change", SelectedWhen = () => false });
                    s[i].OnClick = () =>
                    {
                        using (var d = new ColorDialog { FullOpen = true, Color = Backdrops.Rgb(Get()) })
                            if (d.ShowDialog(Ui.Form) == DialogResult.OK) { int v = d.Color.ToArgb() & 0xFFFFFF; if (k == 0) b.ColorA = v; else if (k == 1) b.ColorB = v; else b.ColorC = v; done(); }
                    };
                }
            }
            public override void Layout(RectangleF r) { Bounds = r; float w = r.Width / 3; for (int i = 0; i < 3; i++) s[i].Bounds = new RectangleF(r.X + w * i + (w - 46 * S) / 2, r.Y + 10 * S, 46 * S, 46 * S); }
            protected override void PaintSelf(Graphics g) { float w = Bounds.Width / 3; for (int i = 0; i < 3; i++) Theme.Txt(g, Names[i], Theme.F(12.5f), Theme.TextMuted, new RectangleF(Bounds.X + w * i, Bounds.Y + 60 * S, w, 20 * S), Theme.H.Center); }
        }
    }
}
