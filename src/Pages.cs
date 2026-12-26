using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Linq;
using System.Windows.Forms;

namespace Vivid
{
    // ================================================================== profile card

    public sealed class ProfileCard : Widget
    {
        public readonly Profile P;
        readonly Button more;
        static AppController Ctl => Ui.Form.Ctl;

        // Sample colours used to preview what a user profile does.
        static readonly Color[] Samples = { Theme.Hex("#4F7A3A"), Theme.Hex("#6E8FB8"), Theme.Hex("#B9875C"), Theme.Hex("#8A8F96"), Theme.Hex("#B5443B") };

        public ProfileCard(Profile p)
        {
            P = p;
            if (!p.BuiltIn || p.Id != Presets.CustomId)
                more = Add(new Button { Icon = Icons.More, Style = BtnStyle.Ghost, Radius = 8, IconSize = 18, Hint = "More", OnClick = () => Ui.Form.ProfileMenu(P, new PointF(more.Bounds.X, more.Bounds.Bottom + 4 * S)) });
        }

        public override bool Interactive => true;
        public override void Click() => Ctl.Select(P);
        public override void RightClick(PointF p) => Ui.Form.ProfileMenu(P, p);

        public override Widget HitTest(PointF p)
        {
            if (!Visible || (Clip.HasValue && !Clip.Value.Contains(p)) || !Bounds.Contains(p)) return null;
            if (more != null && (Ui.Hover == this || Ui.Hover == more) && more.Bounds.Contains(p)) return more;
            return this;
        }

        public void Layout(RectangleF r)
        {
            Bounds = r;
            if (more != null) more.Bounds = new RectangleF(r.Right - 10 * S - 30 * S, r.Y + (r.Height - 30 * S) / 2, 30 * S, 30 * S);
        }

        static Color Filtered(FilterValues v, Color c)
        {
            ColorMath.ApplyToPixel(v, c.R / 255.0, c.G / 255.0, c.B / 255.0, out double ro, out double go, out double bo);
            return Color.FromArgb((int)(ColorMath.Clamp01(ro) * 255), (int)(ColorMath.Clamp01(go) * 255), (int)(ColorMath.Clamp01(bo) * 255));
        }

        // Where each preset's artwork is framed inside the scene: focusX, focusY, zoom.
        static (float fx, float fy, float zoom) Framing(string art)
        {
            switch (art)
            {
                case "summer": return (0.34f, 0.80f, 1.7f);
                case "winter": return (0.04f, 0.90f, 1.6f);
                case "desert": return (0.30f, 0.90f, 1.6f);
                case "night": return (0.97f, 0.88f, 1.9f);
                case "vivid": return (0.30f, 0.62f, 1.3f);
                default: return (0.5f, 0.6f, 1.4f);
            }
        }

        // Framing for the screenshots built into Vivid.exe: keep the interesting part clear of the name.
        static (float fx, float fy, float zoom) BundledFraming(string art)
        {
            switch (art)
            {
                case "winter": return (0.5f, 0.36f, 1f);    // trees, rock and skyline instead of plain snow
                case "night": return (0.22f, 0.56f, 1.35f); // moves the moon to the right of the name
                case "shooter": return (0.60f, 0.42f, 1.45f);
                case "dark": return (0.12f, 0.50f, 1.75f);    // the light at the end, right of the name
                case "racing": return (0.42f, 0.60f, 1.6f);
                case "fantasy": return (0.36f, 0.36f, 1.35f);
                case "neon": return (0.45f, 0.62f, 1.3f);
                default: return (0.5f, 0.55f, 1f);
            }
        }

        /// <summary>Colour matrix that greys out and darkens artwork on cards that aren't picked.</summary>
        static System.Drawing.Imaging.ImageAttributes ArtLook(float t)
        {
            float sat = 0.8f + 0.2f * t, bri = 0.8f + 0.2f * t;
            float lr = 0.2126f * (1 - sat), lg = 0.7152f * (1 - sat), lb = 0.0722f * (1 - sat);
            var m = new System.Drawing.Imaging.ColorMatrix(new[]
            {
                new[] { (lr + sat) * bri, lr * bri, lr * bri, 0f, 0f },
                new[] { lg * bri, (lg + sat) * bri, lg * bri, 0f, 0f },
                new[] { lb * bri, lb * bri, (lb + sat) * bri, 0f, 0f },
                new[] { 0f, 0f, 0f, 1f, 0f },
                new[] { 0f, 0f, 0f, 0f, 1f },
            });
            var ia = new System.Drawing.Imaging.ImageAttributes();
            ia.SetColorMatrix(m);
            ia.SetWrapMode(WrapMode.TileFlipXY);
            return ia;
        }


        public override void Paint(Graphics g)
        {
            Layout(Bounds);
            var r = Bounds;
            bool sel = Ctl.EditSelected.Id == P.Id;
            bool live = Ctl.FilterShowing && Ctl.OnScreen.Id == P.Id && !sel;
            bool hov = Ui.Hover == this || (more != null && Ui.Hover == more);
            float h = Q(Anim.To(this, "hover", hov ? 1 : 0, 16f));
            float selT = Q(Anim.To(this, "sel", sel ? 1 : 0, 12f));
            string keyText = Ctl.KeyFor(P)?.ToString() ?? "";
            Image shot = CardArt.For(P);
            Image art = shot ?? (!string.IsNullOrEmpty(P.Art) ? Scene.Biome(P.Art) : null);
            var v = P.Values;
            string ck = RenderCache.Key("pcard", P.Id, P.Name, r.Width, r.Height, h, selT, sel, live, hov && more != null, keyText,
                art == null ? 0 : System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(art),
                P.BuiltIn ? "" : v.Key() + ColorMath.AssistKey);
            float pad = 10 * S + 2;
            RenderCache.Draw(g, ck, RectangleF.Inflate(r, pad, pad), gg => PaintCard(gg, r, sel, live, hov, h, selT, keyText, art, shot));
            if (more != null && hov) more.Paint(g);
        }

        void PaintCard(Graphics g, RectangleF r, bool sel, bool live, bool hov, float h, float selT, string keyText, Image art, Image shot)
        {
            float t = Math.Max(selT, h * 0.75f); // how "lit" the card is
            float rad = 11 * S;

            if (selT > 0) Theme.Glow(g, r, rad, Theme.Accent, 9 * S, (int)(60 * selT));

            using (var path = Theme.Round(r, rad))
            {
                var state = g.Save();
                g.SetClip(path, CombineMode.Intersect);
                using (var b = new SolidBrush(Theme.Mix(Theme.Surface2, Theme.Surface3, h))) g.FillRectangle(b, r);

                if (art != null)
                {
                    var (fx, fy, zoom) = shot == null ? Framing(P.Art) : CardArt.IsBundled(P) ? BundledFraming(P.Art) : (0.5f, 0.55f, 1f);
                    float sa = r.Width / r.Height;
                    float w = art.Width / zoom, hh = w / sa;
                    if (hh > art.Height) { hh = art.Height; w = hh * sa; }
                    var src = new RectangleF((art.Width - w) * fx, (art.Height - hh) * fy, w, hh);
                    var im = g.InterpolationMode;
                    g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                    var dest = Rectangle.FromLTRB((int)Math.Floor(r.X), (int)Math.Floor(r.Y), (int)Math.Ceiling(r.Right), (int)Math.Ceiling(r.Bottom));
                    using (var ia = ArtLook(t))
                        g.DrawImage(art, dest, src.X, src.Y, src.Width, src.Height, GraphicsUnit.Pixel, ia);
                    g.InterpolationMode = im;
                }
                else if (!P.BuiltIn)
                {
                    // user profile: a gradient made from colours run through this profile
                    var artR = new RectangleF(r.X + r.Width * 0.3f, r.Y, r.Width * 0.7f, r.Height);
                    using (var b = Theme.Gradient(artR, Filtered(P.Values, Theme.Hex("#5E86B4")), Filtered(P.Values, Theme.Hex("#4C7A37")), 90f)) g.FillRectangle(b, artR);
                    Theme.RadialGlow(g, new PointF(artR.Right - 26 * S, artR.Y + 14 * S), 40 * S, 30 * S, Filtered(P.Values, Theme.Hex("#FFD27A")), 200);
                    using (var dim = new SolidBrush(Theme.WithAlpha(Theme.Bg, (int)(110 * (1 - t))))) g.FillRectangle(dim, artR);
                }
                else if (selT > 0)
                {
                    Theme.RadialGlow(g, new PointF(r.X + 30 * S, r.Y + r.Height / 2), 160 * S, 60 * S, Theme.Accent, (int)(40 * selT));
                }

                // darken the left side so the name always reads
                using (var fade = new LinearGradientBrush(new RectangleF(r.X - 1, r.Y, r.Width + 2, r.Height), Theme.WithAlpha(Theme.Bg, 230), Theme.WithAlpha(Theme.Bg, 0), 0f))
                {
                    fade.InterpolationColors = new ColorBlend(3)
                    {
                        Colors = new[] { Theme.WithAlpha(Theme.Bg, art != null || !P.BuiltIn ? 205 : 0), Theme.WithAlpha(Theme.Bg, art != null ? (int)(120 - 60 * t) : 0), Theme.WithAlpha(Theme.Bg, art != null ? (int)(40 - 30 * t) : 0) },
                        Positions = new[] { 0f, 0.55f, 1f },
                    };
                    g.FillRectangle(fade, r);
                }
                using (var sheen = Theme.Gradient(r, Theme.White((int)(10 + 12 * h)), Theme.White(0), 90f)) g.FillRectangle(sheen, r.X, r.Y, r.Width, r.Height * 0.5f);
                g.Restore(state);
            }

            if (selT > 0)
            {
                using (var p = new Pen(Theme.WithAlpha(Theme.AccentHover, (int)(255 * selT)), 2f * S))
                using (var path = Theme.Round(RectangleF.Inflate(r, -1f * S, -1f * S), rad - 1 * S))
                    g.DrawPath(p, path);
            }
            if (selT < 1)
                Theme.StrokeRound(g, r, rad, Theme.WithAlpha(Theme.Mix(Theme.Border, Theme.BorderStrong, h), (int)(255 * (1 - selT))), Math.Max(1, S));

            float x = r.X + 16 * S;
            float right = r.Right - 12 * S;
            if (more != null && hov) right = more.Bounds.X - 6 * S; // the ⋯ button is drawn on top afterwards

            if (live)
            {
                var lf = Theme.F(9.5f, semibold: true);
                const string lt = "LIVE";
                float lw = Theme.Measure(lt, lf).Width + 14 * S, lh = 20 * S;
                var lr = new RectangleF(right - lw, r.Y + (r.Height - lh) / 2, lw, lh);
                Theme.FillRound(g, lr, lh / 2, Theme.WithAlpha(Theme.Bg, 200));
                Theme.StrokeRound(g, lr, lh / 2, Theme.WithAlpha(Theme.Accent, 150), Math.Max(1, S));
                Theme.Txt(g, lt, lf, Theme.AccentHover, lr, Theme.H.Center);
                right = lr.X - 8 * S;
            }

            if (keyText != "")
            {
                var kf = Theme.F(11.5f, semibold: true);
                string ks = keyText;
                float kw = Math.Max(26 * S, Theme.Measure(ks, kf).Width + 14 * S), kh = 24 * S;
                var kr = new RectangleF(right - kw, r.Y + (r.Height - kh) / 2, kw, kh);
                Theme.KeyCap(g, kr, ks, kf, lit: sel);
                right = kr.X - 8 * S;
            }

            bool user = !P.BuiltIn;
            var nameR = new RectangleF(x, r.Y, Math.Max(10, right - x), user ? r.Height * 0.62f : r.Height);
            Color nameCol = Theme.Mix(Theme.Hex("#C6D3D9"), Theme.Text, t);
            Theme.TxtShadow(g, P.Name, Theme.F(15, semibold: true, bold: true), nameCol, nameR);
            if (user)
            {
                float d = 8 * S, gap = 5 * S, y = r.Y + r.Height * 0.61f;
                for (int i = 0; i < Samples.Length; i++)
                    using (var b = new SolidBrush(Filtered(P.Values, Samples[i]))) g.FillEllipse(b, x + i * (d + gap), y, d, d);
            }
        }
    }

    // ================================================================== filters page

    public sealed class FiltersPage : Page
    {
        // Layout: presets and profiles on the left, the big before/after preview in the middle,
        // the adjustments on the right and one action bar under the preview and adjustments.
        Panel leftCard, adjustCard, bar;
        ScrollPanel leftScroll, center;
        Caption lblBuiltIn, lblMore, lblMine;
        readonly List<ProfileCard> builtInCards = new List<ProfileCard>(), userCards = new List<ProfileCard>();
        Panel emptyBox;
        Section secTone, secColor, secNight;
        LivePreview preview;
        Toggle autoToggle;
        Label autoLabel;
        Button apply, discard, resetAll, save, importBtn, exportBtn, copy;
        int barLevel; // 0 = full labels; higher levels shorten things so the bar fits narrow windows

        static FilterValues V => Ctl.CurrentValues;

        public override void Build()
        {
            Children.Clear();
            builtInCards.Clear();
            userCards.Clear();

            // ---- left: presets and profiles
            leftCard = Add(new Panel { Painter = (g, r) => Theme.Card(g, r, 20) });
            leftScroll = Add(new ScrollPanel { Relayout = LayoutLeft });
            lblBuiltIn = leftScroll.Add(new Caption("Presets"));
            builtInCards.Add(leftScroll.Add(new ProfileCard(AppController.CustomProfile)));
            // the ones for what you play first
            bool rust = SideBar.Shown(PageId.Rust);
            foreach (var p in Ctl.BuiltIns.OrderBy(p => Presets.ForRust(p) == rust ? 0 : 1)) builtInCards.Add(leftScroll.Add(new ProfileCard(p)));
            lblBuiltIn.Text = rust ? "FOR RUST" : "FOR ANY GAME"; lblMore = leftScroll.Add(new Caption(rust ? "For other games" : "Made for Rust"));
            lblMine = leftScroll.Add(new Caption("My profiles"));
            lblMine.TextFn = () => Ctl.UserProfiles.Count == 0 ? "MY PROFILES" : $"MY PROFILES  ·  {Ctl.UserProfiles.Count}";
            foreach (var p in Ctl.UserProfiles) userCards.Add(leftScroll.Add(new ProfileCard(p)));
            emptyBox = leftScroll.Add(new Panel { Painter = PaintEmpty });
            importBtn = leftScroll.Add(new Button { Icon = Icons.Import, Style = BtnStyle.Ghost, IconSize = 15, Hint = "Import profiles from a file or a share code" });
            importBtn.OnClick = () => Ui.Form.ImportMenu(new PointF(importBtn.Bounds.X, importBtn.Bounds.Bottom + 4 * S));
            exportBtn = leftScroll.Add(new Button { Icon = Icons.Export, Style = BtnStyle.Ghost, IconSize = 15, Hint = "Export profiles to a file or copy a share code" });
            exportBtn.OnClick = () => Ui.Form.ExportMenu(new PointF(exportBtn.Bounds.X, exportBtn.Bounds.Bottom + 4 * S));

            // ---- middle: the preview
            preview = Add(new LivePreview { Hero = true });

            // ---- right: adjustments in one panel
            adjustCard = Add(new Panel { Painter = PaintAdjust });
            resetAll = Add(new Button
            {
                Text = "Reset all", Icon = Icons.Reset, IconSize = 13, Style = BtnStyle.Link, Hint = "Set every slider back to neutral",
                EnabledWhen = () => !V.IsNeutral,
                OnClick = () => Ctl.ResetValues((FilterParam[])Enum.GetValues(typeof(FilterParam)))
            });
            center = Add(new ScrollPanel { Relayout = LayoutCenter });

            secTone = center.Add(new Section("Light and tone", null, null, Theme.Amber) { Compact = true });
            secTone.AddRow(MakeRow(FilterParam.Brightness, SliderLook.Neutral, Theme.Amber));
            secTone.AddRow(MakeRow(FilterParam.Contrast, SliderLook.Neutral, Theme.Amber));
            secTone.AddRow(MakeRow(FilterParam.Shadows, SliderLook.Neutral, Theme.Amber));
            secTone.AddRow(MakeRow(FilterParam.Highlights, SliderLook.Neutral, Theme.Amber));

            secColor = center.Add(new Section("Color", null, null, Theme.Green) { Compact = true });
            secColor.AddRow(MakeRow(FilterParam.Saturation, SliderLook.Green, Theme.Green,
                note: () => Ctl.Settings.Engine == EngineMode.GammaRamp ? (Ctl.Settings.UseNvVibrance ? "via NVIDIA vibrance" : "needs Screen matrix") : null));
            secColor.AddRow(MakeRow(FilterParam.Temperature, SliderLook.Warmth, Theme.Green));
            secColor.AddRow(MakeRow(FilterParam.Tint, SliderLook.Tint, Theme.Green));
            secColor.AddRow(MakeRow(FilterParam.Hue, SliderLook.Rainbow, Theme.Green,
                enabled: () => Ctl.Settings.Engine == EngineMode.ScreenMatrix,
                note: () => Ctl.Settings.Engine == EngineMode.GammaRamp ? "Screen matrix only" : null));

            secNight = center.Add(new Section("Night", null, null, Theme.Blue) { Compact = true });
            secNight.AddRow(MakeRow(FilterParam.NightVision, SliderLook.Accent, Theme.Blue));

            // ---- bottom bar
            bar = Add(new Panel { Painter = PaintBar });
            autoToggle = Add(new Toggle { Get = () => Ctl.Settings.AutoApply, Set = v => Ctl.SetAutoApply(v) });
            autoLabel = Add(new Label { Text = "Apply instantly", Font = Theme.F(13.5f), Color = Theme.TextMuted });
            autoToggle.Hint = "Off: changes wait in the preview until you press Apply";
            apply = Add(new Button { Text = "Apply", Style = BtnStyle.Primary, EnabledWhen = () => Ctl.PendingChanges, Hint = "Put the preview on your screen", OnClick = () => Ctl.Commit() });
            discard = Add(new Button { Text = "Discard", Style = BtnStyle.Ghost, Hint = "Throw away changes that aren't applied", OnClick = () => Ctl.Discard() });
            copy = Add(new Button { Text = "Copy a look", Icon = Icons.Camera, IconSize = 16, Style = BtnStyle.Secondary, Hint = "Make a filter from any picture", OnClick = () => Ui.Form.OpenDialog(new CopyLookDialog()) });
            save = Add(new Button
            {
                TextFn = () => barLevel >= 2 ? "Save" : "Save as profile", Icon = Icons.Plus, Style = BtnStyle.Secondary, IconSize = 15, Hint = "Save these values as a profile",
                OnClick = () => Ui.Form.Prompt("Save as profile", "Saves the slider values to My profiles and applies them.", SuggestName(), "Save", n => { Ctl.SaveAsProfile(n); Ui.Form.ShowToast("Profile saved"); })
            });
        }

        static string SuggestName()
        {
            var p = Ctl.EditSelected;
            return p.Id == Presets.CustomId ? "My profile" : p.Name + " tweak";
        }

        static SliderRow MakeRow(FilterParam param, SliderLook look, Color tint, Func<bool> enabled = null, Func<string> note = null)
        {
            var spec = ParamSpec.Of(param);
            return new SliderRow(spec.Name, spec.Min, spec.Max, spec.Default, spec.Step,
                () => V.Get(param), v => Ctl.SetValue(param, v), spec.Format, look, tint, enabled, note) { Compact = true };
        }

        public override void Layout(RectangleF area)
        {
            Area = area;
            float gap = 16 * S;
            float top = area.Y + HeaderH * S;
            float bodyH = area.Bottom - top;
            float leftW = Math.Max(214 * S, Math.Min(258 * S, area.Width * 0.2f));
            float rightW = Math.Max(300 * S, Math.Min(372 * S, area.Width * 0.29f));
            float barH = 62 * S;

            leftCard.Bounds = new RectangleF(area.X, top, leftW, bodyH); float cw = Theme.Measure("Copy a look", Theme.F(13.5f, true)).Width + 58 * S; copy.Bounds = new RectangleF(area.Right - cw, area.Y + 6 * S, cw, 40 * S);
            leftScroll.Bounds = RectangleF.Inflate(leftCard.Bounds, -12 * S, -12 * S);
            LayoutLeft();

            float cx = leftCard.Bounds.Right + gap;
            float barY = area.Bottom - barH;
            bar.Bounds = new RectangleF(cx, barY, area.Right - cx, barH);
            float bodyBottom = barY - gap;

            float rx = area.Right - rightW;
            preview.Bounds = new RectangleF(cx, top, rx - gap - cx, bodyBottom - top);
            preview.Visible = preview.Bounds.Width > 160 * S && preview.Bounds.Height > 120 * S;

            adjustCard.Bounds = new RectangleF(rx, top, rightW, bodyBottom - top);
            float lw = Theme.Measure("Reset all", Theme.F(13, true)).Width + 34 * S;
            resetAll.Bounds = new RectangleF(adjustCard.Bounds.Right - 12 * S - lw, top + 13 * S, lw, 28 * S);
            center.Bounds = new RectangleF(rx + 20 * S, top + 54 * S, rightW - 40 * S, adjustCard.Bounds.Bottom - 6 * S - (top + 54 * S));
            LayoutCenter();
            LayoutBar();
        }

        void LayoutLeft()
        {
            var r = leftScroll.Bounds;
            float ch = 58 * S, cg = 8 * S;
            float content = 6 * S + 26 * S + 38 * S + builtInCards.Count * (ch + cg) + 16 * S + 30 * S
                + (userCards.Count == 0 ? 116 * S : userCards.Count * (ch + cg)) + 8 * S;
            float w = content > r.Height + 1 ? r.Width - 10 * S : r.Width;
            float y = r.Y + 6 * S - leftScroll.Offset;
            lblBuiltIn.Bounds = new RectangleF(r.X + 6 * S, y, w, 20 * S); y += 26 * S;
            int turn = builtInCards.FindIndex(c => Presets.All.Contains(c.P) && Presets.ForRust(c.P) != Presets.ForRust(builtInCards[1].P));
            for (int i = 0; i < builtInCards.Count; i++)
            {
                if (i == turn) { lblMore.Bounds = new RectangleF(r.X + 6 * S, y + 10 * S, w, 20 * S); y += 38 * S; }
                var c = builtInCards[i]; c.Bounds = new RectangleF(r.X, y, w, ch); c.Clip = r; c.Layout(c.Bounds); y += ch + cg;
            }
            y += 16 * S;
            lblMine.Bounds = new RectangleF(r.X + 6 * S, y + 2 * S, w - 64 * S, 22 * S);
            float ib = 26 * S;
            exportBtn.Bounds = new RectangleF(r.X + w - ib, y, ib, ib);
            importBtn.Bounds = new RectangleF(exportBtn.Bounds.X - 4 * S - ib, y, ib, ib);
            y += 30 * S;
            foreach (var c in userCards) { c.Bounds = new RectangleF(r.X, y, w, ch); c.Clip = r; c.Layout(c.Bounds); y += ch + cg; }
            emptyBox.Visible = userCards.Count == 0;
            if (emptyBox.Visible) { emptyBox.Bounds = new RectangleF(r.X, y, w, 116 * S); y += 116 * S; }
            leftScroll.ContentHeight = y + leftScroll.Offset - r.Y + 8 * S;
            if (leftScroll.Offset > leftScroll.MaxOffset) { leftScroll.ClampOffset(); LayoutLeft(); }
        }

        void LayoutCenter()
        {
            var r = center.Bounds;
            float y = r.Y - center.Offset;
            float gap = 8 * S;
            var secs = new[] { secTone, secColor, secNight };
            var rows = secs.SelectMany(x => x.Rows).OfType<SliderRow>().ToList();
            foreach (var row in rows) row.Spare = 0;
            float total = secs.Sum(x => x.MeasureHeight(r.Width)) + gap * (secs.Length - 1);
            if (total < r.Height - 2 * S)
            {
                // room to spare: give the rows a little air (up to 12 px each), then the gaps between groups
                float extra = r.Height - 2 * S - total;
                float perRow = Math.Min(14f, extra / S * 0.75f / Math.Max(1, rows.Count));
                foreach (var row in rows) row.Spare = perRow;
                gap += Math.Min(8 * S, Math.Max(0, extra - perRow * S * rows.Count) / (secs.Length - 1));
                total = secs.Sum(x => x.MeasureHeight(r.Width)) + gap * (secs.Length - 1);
            }
            float w = total > r.Height + 1 ? r.Width - 12 * S : r.Width; // leave room for the scrollbar
            foreach (var s in secs)
            {
                float h = s.MeasureHeight(w);
                s.Layout(new RectangleF(r.X, y, w, h));
                y += h + gap;
            }
            center.ContentHeight = y - gap + center.Offset - r.Y;
            if (center.Offset > center.MaxOffset) { center.ClampOffset(); LayoutCenter(); }
        }

        void LayoutBar()
        {
            // Try full labels first, then shorter ones until the status text has room.
            for (barLevel = 0; barLevel <= 3; barLevel++)
            {
                LayoutBarAt();
                if (autoToggle.Bounds.X - 16 * S - (bar.Bounds.X + 44 * S) >= 150 * S) break;
            }
            if (barLevel > 3) barLevel = 3;
        }

        void LayoutBarAt()
        {
            var r = bar.Bounds;
            float cy = r.Y + r.Height / 2;
            float bh = 40 * S, gap = 8 * S;
            var bf = Theme.F(13.5f, true);
            float x = r.Right - 11 * S;
            apply.Visible = !Ctl.Settings.AutoApply;
            if (apply.Visible)
            {
                float aw = Math.Max(barLevel >= 3 ? 76 * S : 100 * S, Theme.Measure("Apply", bf).Width + 40 * S);
                apply.Bounds = new RectangleF(x - aw, cy - bh / 2, aw, bh); x = apply.Bounds.X - gap;
            }
            float sw = Theme.Measure(barLevel >= 2 ? "Save" : "Save as profile", bf).Width + 54 * S;
            save.Bounds = new RectangleF(x - sw, cy - bh / 2, sw, bh); x = save.Bounds.X - gap;
            discard.Visible = Ctl.PendingChanges;
            if (discard.Visible)
            {
                float dw = Theme.Measure("Discard", bf).Width + (barLevel >= 3 ? 22 : 34) * S;
                discard.Bounds = new RectangleF(x - dw, cy - bh / 2, dw, bh); x = discard.Bounds.X - gap;
            }
            x -= 10 * S; // separator
            autoLabel.Visible = barLevel < 3; // the switch keeps its tooltip
            float lw = autoLabel.Visible ? Theme.Measure("Apply instantly", autoLabel.Font).Width + 4 * S : 0;
            autoLabel.Bounds = new RectangleF(x - 10 * S - lw, r.Y, lw, r.Height);
            autoToggle.Bounds = new RectangleF(autoLabel.Bounds.X - (lw > 0 ? 10 * S : 0) - 42 * S, cy - 12 * S, 42 * S, 24 * S);
        }

        public override void Paint(Graphics g)
        {
            // Re-run layout: button widths depend on live text (status, pending changes).
            Layout(Area);
            PaintHeader(g, "Screen filters", Ctl.Settings.AutoApply
                ? "Color and visibility for your whole screen. Changes go on screen as you make them."
                : "Color and visibility for your whole screen. Try changes in the preview, then Apply.");
            base.Paint(g);
        }

        void PaintAdjust(Graphics g, RectangleF r)
        {
            RenderCache.Draw(g, RenderCache.Key("adjust", r.Width, r.Height), RectangleF.Inflate(r, 1, 1), gg =>
            {
                Theme.Card(gg, r, 20);
                Theme.Txt(gg, "Adjust", Theme.F(16, semibold: true), Theme.Text, new RectangleF(r.X + 20 * S, r.Y + 13 * S, r.Width / 2, 28 * S));
                Theme.Divider(gg, r.X + 20 * S, r.Right - 20 * S, r.Y + 50 * S, 18);
            });
        }

        void PaintEmpty(Graphics g, RectangleF r)
        {
            Theme.FillRound(g, r, 14 * S, Theme.White(4));
            using (var p = new Pen(Theme.WithAlpha(Theme.Accent, 90), Math.Max(1, S)) { DashPattern = new[] { 4f, 3f } })
            using (var path = Theme.Round(RectangleF.Inflate(r, -0.5f, -0.5f), 14 * S))
                g.DrawPath(p, path);
            float d = 30 * S;
            var ic = new RectangleF(r.X + (r.Width - d) / 2, r.Y + 16 * S, d, d);
            Theme.RadialGlow(g, new PointF(ic.X + d / 2, ic.Y + d / 2), d, d, Theme.AccentMid, 70);
            using (var b = Theme.AccentBrush(ic, 60)) g.FillEllipse(b, ic);
            Icons.Plus(g, RectangleF.Inflate(ic, -7 * S, -7 * S), Color.White);
            Theme.Txt(g, "No saved profiles", Theme.F(13.5f, semibold: true), Theme.Text, new RectangleF(r.X, r.Y + 52 * S, r.Width, 20 * S), Theme.H.Center);
            Theme.Txt(g, "Tune the sliders, then press\nSave as profile.", Theme.F(12), Theme.TextMuted,
                new RectangleF(r.X + 12 * S, r.Y + 74 * S, r.Width - 24 * S, 36 * S), Theme.H.Center, false, true);
        }

        void PaintBar(Graphics g, RectangleF r)
        {
            Theme.Card(g, r, 18);
            float x = r.X + 20 * S;
            var c = Ctl.StatusColor;
            float cy = r.Y + r.Height / 2;
            Theme.PulseDot(g, new PointF(x + 4 * S, cy), 8 * S, c, false);
            float maxW = autoToggle.Bounds.X - 16 * S - (x + 20 * S);
            string line = Ctl.StatusLine;
            var eng = Ctl.Engine;
            bool engIssue = Ctl.Settings.FiltersOn && !Ctl.Waiting && !Ctl.PendingChanges && (eng.Health == EngineHealth.Error || eng.Health == EngineHealth.Warning);
            var lf = Theme.F(14, semibold: true);
            float tw = Math.Min(Math.Max(20, maxW), Theme.Measure(line, lf).Width + 2 * S);
            Theme.Txt(g, line, lf, Theme.Text, new RectangleF(x + 20 * S, r.Y, tw, r.Height));
            if (engIssue && maxW - tw > 60 * S)
                Theme.Txt(g, "·  " + eng.StatusTitle, Theme.F(13), c, new RectangleF(x + 20 * S + tw + 6 * S, r.Y, maxW - tw - 6 * S, r.Height));
            float sx = autoLabel.Visible ? autoLabel.Bounds.Right + 14 * S : autoToggle.Bounds.Right + 14 * S;
            using (var p = new Pen(Theme.White(20), Math.Max(1, S))) g.DrawLine(p, sx, r.Y + 17 * S, sx, r.Bottom - 17 * S);
        }
    }

    // ================================================================== auto page

    /// <summary>
    /// Day and night side by side, each with its own profile on its own picture, and under them how bright the game
    /// is with the point where day turns to night. Drag that point to switch earlier or later.
    /// </summary>
    public sealed class DayNight : Widget
    {
        static AppController Ctl => Ui.Form.Ctl;
        readonly Tile day, night;
        readonly Meter meter;

        public DayNight()
        {
            day = Add(new Tile { Night = false });
            night = Add(new Tile { Night = true });
            meter = Add(new Meter());
        }

        public void Layout(RectangleF r)
        {
            Bounds = r;
            float pad = 14 * S, gap = 12 * S, mh = 62 * S;
            float w = (r.Width - 2 * pad - gap) / 2, h = r.Height - pad - mh;
            day.Bounds = new RectangleF(r.X + pad, r.Y + pad, w, h);
            night.Bounds = new RectangleF(day.Bounds.Right + gap, r.Y + pad, w, h);
            meter.Bounds = new RectangleF(r.X + pad, r.Bottom - mh, r.Width - 2 * pad, mh);
        }

        protected override void PaintSelf(Graphics g) => Theme.Card(g, Bounds, 20);

        sealed class Tile : Widget
        {
            public bool Night;
            public override bool Interactive => true;
            public override string Tooltip => Night ? "Pick the profile for night" : "Your picked profile. Change it on the Filters page";
            public override void Click()
            {
                if (Night) Ui.Form.NightMenu(new PointF(Bounds.X + 14 * S, Bounds.Bottom - 6 * S));
                else Ui.Form.ShowPage(PageId.Filters);
            }

            protected override void PaintSelf(Graphics g)
            {
                var p = Night ? Ctl.NightProfile : Ctl.Selected;
                bool on = Ctl.FilterShowing && Ctl.NightOnScreen == Night;
                bool usable = !Night || Ctl.Settings.AutoNight;
                float t = Anim.To(this, "lit", usable ? (on ? 1f : 0.72f) : 0.25f, 9f);
                var img = new RectangleF((float)Math.Round(Bounds.X), (float)Math.Round(Bounds.Y), (float)Math.Round(Bounds.Width), (float)Math.Round(Bounds.Height));
                float rad = 13 * S;
                var pic = Scene.PreviewPicture(p, Ctl.Find("builtin.summer"));
                var bmp = Scene.FilteredAt(pic, Ctl.ValuesOf(p), (int)img.Width, (int)img.Height, rad, 0.5f);
                RenderCache.Blit(g, bmp, (int)img.X, (int)img.Y);
                Theme.FillRound(g, img, rad, Theme.WithAlpha(Theme.Bg, (int)(190 * (1 - t) + 20 - 20 * HoverT)));
                using (var shade = Theme.Gradient(new RectangleF(img.X, img.Bottom - 84 * S, img.Width, 85 * S), Theme.WithAlpha(Theme.Bg, 0), Theme.WithAlpha(Theme.Bg, 215), 90f))
                using (var clip = Theme.Round(img, rad))
                {
                    var st = g.Save();
                    g.SetClip(clip, CombineMode.Intersect);
                    g.FillRectangle(shade, img.X, img.Bottom - 83 * S, img.Width, 83 * S);
                    g.Restore(st);
                }
                Color tint = Night ? Theme.Blue : Theme.Amber;
                float ic = 22 * S, x = img.X + 16 * S, y = img.Bottom - 50 * S;
                (Night ? (Icons.Drawer)Icons.Moon : Icons.Sun)(g, new RectangleF(x, y + 7 * S, ic, ic), tint);
                Theme.Txt(g, Night ? "NIGHT" : "DAY", Theme.F(10.5f, semibold: true), Theme.Mix(tint, Color.White, 0.25f), new RectangleF(x + ic + 12 * S, y - 2 * S, 120 * S, 18 * S));
                string name = Night && !usable ? p.Name + " (off)" : p.Name;
                var nf = Theme.F(16, semibold: true);
                float nw = Math.Min(img.Width - 130 * S, Theme.Measure(name, nf).Width + 4 * S);
                Theme.TxtShadow(g, name, nf, Theme.Text, new RectangleF(x + ic + 12 * S, y + 13 * S, nw, 24 * S));
                if (Night) Icons.Chevron(g, new RectangleF(x + ic + 14 * S + nw, y + 18 * S, 15 * S, 15 * S), Theme.TextMuted);
                if (on)
                {
                    var f = Theme.F(10.5f, semibold: true);
                    float w = Theme.Measure("ON SCREEN", f).Width + 20 * S;
                    var pill = new RectangleF(img.Right - 14 * S - w, img.Y + 14 * S, w, 24 * S);
                    Theme.FillRound(g, pill, 12 * S, Theme.Black(160));
                    Theme.StrokeRound(g, pill, 12 * S, Theme.WithAlpha(Theme.Accent, 170), Math.Max(1, S));
                    Theme.Txt(g, "ON SCREEN", f, Theme.AccentLight, pill, Theme.H.Center);
                }
                Theme.StrokeRound(g, img, rad, on ? Theme.WithAlpha(Theme.Accent, 190) : Theme.White((int)(30 + 40 * HoverT)), (on ? 1.6f : 1f) * Math.Max(1, S));
            }
        }

        sealed class Meter : Widget
        {
            bool dragging;
            public override bool Interactive => Ctl.Settings.AutoNight;
            public override Cursor Cursor => Interactive ? Cursors.SizeWE : null;
            public override string Tooltip => dragging ? null : "Drag to set how dark it has to be. Further right switches earlier at dusk";

            // Dark values get more room: that's where day turns to night.
            static float Pos(double level) => (float)Math.Sqrt(ColorMath.Clamp01(level));
            RectangleF Track => new RectangleF(Bounds.X + 4 * S, Bounds.Y + 36 * S, Bounds.Width - 8 * S, 8 * S);

            void Drag(PointF p)
            {
                double f = ColorMath.Clamp01((p.X - Track.X) / Track.Width), level = f * f;
                double lo = NightDetector.DarkBelow(0), hi = NightDetector.DarkBelow(100);
                Ctl.SetNightSensitivity((int)Math.Round(100 * ColorMath.Clamp01((level - lo) / (hi - lo))));
            }
            public override void MouseDown(PointF p, MouseButtons b) { if (b == MouseButtons.Left) { dragging = true; Drag(p); } }
            public override void MouseDrag(PointF p) { if (dragging) Drag(p); }
            public override void MouseUp(PointF p, bool inside, MouseButtons b) { dragging = false; }

            protected override void PaintSelf(Graphics g)
            {
                bool on = Ctl.Settings.AutoNight;
                var t = Track;
                float cut = t.X + t.Width * Pos(NightDetector.DarkBelow(Ctl.Settings.NightSensitivity));
                double level = Ctl.Night.Level;
                string what = Ctl.GameNames;
                string text = !on ? "Turn on auto night mode to switch by itself"
                    : level < 0 ? "Brightness shows here once you've played " + what + " with this on"
                    : (Ctl.GameInFront ? "Now: " : "Last seen in " + what + ": ") + (level < NightDetector.DarkBelow(Ctl.Settings.NightSensitivity) ? "dark" : "light") + ", " + Math.Round(level * 100) + "% brightness";
                Theme.Txt(g, "Game brightness", Theme.F(13, semibold: true), on ? Theme.Text : Theme.TextDim, new RectangleF(t.X, Bounds.Y + 9 * S, 140 * S, 20 * S));
                Theme.Txt(g, text, Theme.F(12.5f), on ? Theme.TextMuted : Theme.TextDim, new RectangleF(t.X + 120 * S, Bounds.Y + 9 * S, t.Width - 120 * S, 20 * S), Theme.H.Right);

                Theme.FillRound(g, t, 4 * S, Theme.Black(120));
                var nr = new RectangleF(t.X, t.Y, cut - t.X, t.Height);
                var dr = new RectangleF(cut, t.Y, t.Right - cut, t.Height);
                using (var b = Theme.Gradient(nr, Theme.WithAlpha(Theme.Hex("#1D3F7A"), on ? 255 : 90), Theme.WithAlpha(Theme.Blue, on ? 230 : 70), 0f)) Theme.FillRound(g, nr, 4 * S, b);
                using (var b = Theme.Gradient(dr, Theme.WithAlpha(Theme.Hex("#7A5B22"), on ? 220 : 60), Theme.WithAlpha(Theme.Amber, on ? 235 : 70), 0f)) Theme.FillRound(g, dr, 4 * S, b);
                if (on && level >= 0)
                {
                    float x = t.X + t.Width * Anim.To(this, "level", Pos(level), 6f), d = 12 * S;
                    using (var b = new SolidBrush(Theme.Bg)) g.FillEllipse(b, x - d / 2 - 2 * S, t.Y + t.Height / 2 - d / 2 - 2 * S, d + 4 * S, d + 4 * S);
                    using (var b = new SolidBrush(Color.White)) g.FillEllipse(b, x - d / 2, t.Y + t.Height / 2 - d / 2, d, d);
                }
                // the handle: where day turns to night
                float hw = (4 + 1.5f * HoverT) * S;
                var hr = new RectangleF(cut - hw / 2, t.Y - 7 * S, hw, t.Height + 14 * S);
                Theme.FillRound(g, RectangleF.Inflate(hr, 2 * S, 2 * S), hw / 2 + 2 * S, Theme.Bg);
                Theme.FillRound(g, hr, hw / 2, on ? Theme.Accent : Theme.TextDim);
            }
        }
    }

    /// <summary>Things the app does by itself: switching at night, and only running while you play.</summary>
    public sealed class AutoPage : Page
    {
        ScrollPanel scroll;
        DayNight scene;
        Section secNight, secGame;

        public override void Build()
        {
            Children.Clear();
            var s = Ctl.Settings;
            scroll = Add(new ScrollPanel { Relayout = LayoutScroll });
            scene = scroll.Add(new DayNight());

            secNight = scroll.Add(new Section("Day and night", "Auto night mode", Icons.Moon, Theme.Blue));
            secNight.AddRow(new ControlRow("Switch when it gets dark", () => "Puts your night profile on when the game goes dark and takes it off when it's light again.",
                new Toggle { Get = () => s.AutoNight, Set = v => Ctl.SetAutoNight(v) }, 44, 24));
            Button pick = null;
            pick = new Button { TextFn = () => Ctl.NightProfile.Name, Icon = Icons.Chevron, IconSize = 14, Dropdown = true, Style = BtnStyle.Secondary, OnClick = () => Ui.Form.NightMenu(new PointF(pick.Bounds.X, pick.Bounds.Bottom + 4 * S)) };
            secNight.AddRow(new ControlRow("Night profile", () => "Used while it's dark. The rest of the time you get the profile you picked.", pick, 170, 38));
            secNight.FooterNote = () => "It checks three thin lines of the screen every 2 seconds, only while a game from the list is in front, and keeps nothing. Pick a profile yourself with a hotkey and it stays out of your way until morning.";

            secGame = scroll.Add(new Section("Games", "Only while you play", Icons.Bolt, Theme.Accent));
            secGame.AddRow(new ControlRow("Filters only in game", () => "Your desktop, browser and Discord keep their normal colors. Filters come on when a game below is in front.",
                new Toggle { Get = () => s.OnlyInGame, Set = v => Ctl.SetOnlyInGame(v) }, 44, 24));
            foreach (var game in s.Games)
            {
                var name = game;
                secGame.AddRow(new ControlRow(GameWatch.Pretty(name), () => name + ".exe",
                    new Button { Icon = Icons.Trash, Style = BtnStyle.Ghost, IconSize = 16, Hint = "Remove from the list", OnClick = () => { Ctl.RemoveGame(name); Rebuild(); } }, 36, 36));
            }
            Button add = null;
            add = new Button { Text = "Add", Icon = Icons.Plus, IconSize = 14, Style = BtnStyle.Secondary, OnClick = () => Ui.Form.GameMenu(new PointF(add.Bounds.X, add.Bounds.Bottom + 4 * S), Rebuild) };
            secGame.AddRow(new ControlRow(s.Games.Count == 0 ? "Add a game" : "Add another game", () => "Pick from the programs you have open.", add, 100, 38));
        }

        void Rebuild() { Build(); Ui.Form.DoLayout(); Ui.Invalidate(); }

        public override void Layout(RectangleF area)
        {
            Area = area;
            float top = area.Y + HeaderH * S;
            scroll.Bounds = new RectangleF(area.X, top, area.Width + 12 * S, area.Bottom + Under * S - top);
            LayoutScroll();
        }

        void LayoutScroll()
        {
            var r = scroll.Bounds;
            float gap = 16 * S, w = Area.Width, y = r.Y - scroll.Offset, cw = (w - gap) / 2;
            float below = Math.Max(secNight.MeasureHeight(cw), secGame.MeasureHeight(cw));
            float sceneH = Math.Max(230 * S, Math.Min(340 * S, r.Height - Under * S - gap - below));
            scene.Layout(new RectangleF(r.X, y, w, sceneH));
            y += sceneH + gap;
            secNight.Layout(new RectangleF(r.X, y, cw, below));
            secGame.Layout(new RectangleF(r.X + cw + gap, y, cw, below));
            scroll.ContentHeight = sceneH + gap + below + Under * S;
            if (scroll.Offset > scroll.MaxOffset) { scroll.ClampOffset(); LayoutScroll(); }
        }

        public override void Paint(Graphics g)
        {
            PaintHeader(g, "Day & night", "The right filter at the right time, without touching a key.");
            base.Paint(g);
        }
    }

    // ================================================================== settings page

    public sealed partial class SettingsPage : Page
    {
        ScrollPanel scroll;
        readonly List<Section> sections = new List<Section>();
        static bool gammaUnlocked;

        static int tab; public static void OpenOn(int t) { if (tab == t) return; tab = t; if (Ui.Form.Built(PageId.Settings) is SettingsPage p) { p.Build(); p.Relayout(); } }
        Segmented tabs;
        public void Demo(int t) { tab = t; Build(); Relayout(); }

        public override void Build()
        {
            Children.Clear();
            sections.Clear();
            gammaUnlocked = ColorEngine.GammaRangeUnlocked;
            scroll = Add(new ScrollPanel { Relayout = LayoutScroll });
            tabs = Add(new Segmented { Options = new[] { "Look", "Background", "General" }, Get = () => tab, Set = i => { if (tab == i) return; Ui.Form.BlendPage(i > tab ? 12 : -12); tab = i; scroll.ToTop(); Build(); Relayout(); Ui.Invalidate(); } });
            var s = Ctl.Settings;
            if (tab == 0) { BuildLook(); return; }
            if (tab == 1) { BuildBackground(); return; }

            var lk = s.Look; var use = new Section("System use", "How much it may use", Icons.Gauge, Theme.Green);
            use.AddRow(new ChoiceRow("Level", 3, 38, 3, i => new[] { "Light", "Balanced", "Full" }[i], i => lk.Use == i, i => { lk.Use = i; Ctl.SaveSoon(); Ui.Form.SyncBackdrop(); Ui.Form.DoLayout(); Ui.Invalidate(); }));
            use.AddRow(new ControlRow("Right now", Usage, new Label(), 1, 1));
            use.FooterNote = () => (Ui.Form.OnBattery ? "You're on battery, so it's Light until you plug in. " : "") + (lk.Use == 0 ? "The background stands still and pages read less often. Best for older PCs." : lk.Use == 1 ? "Slows down after 12 seconds without you, stops after 2 minutes, and rests while a game is in front." : "Always at full speed, also on a second screen while you play.");
            sections.Add(scroll.Add(use));

            var help = new Section("Help", "When something's off", Icons.Info, Theme.Accent);
            help.AddRow(new ControlRow("Check that everything works", () => "Tests clips, sound, FPS, keys, your screens and more, and gives you a report to share.", new Button { Text = "Check", Icon = Icons.Pulse, IconSize = 15, Style = BtnStyle.Primary, OnClick = () => Ui.Form.OpenDialog(new SelfTestDialog()) }, 124, 38));
            help.AddRow(new ControlRow("Every switch in one list", () => "What's on, what's off, and what something still needs to work.", new Button { Text = "Show", Style = BtnStyle.Secondary, OnClick = () => Ui.Form.OpenDialog(new SwitchesDialog()) }, 124, 38));
            help.AddRow(new ControlRow("Keys in this window", () => "Go back, scroll, press and search without the mouse.", new Button { Text = "Show", Style = BtnStyle.Secondary, OnClick = () => Ui.Form.OpenDialog(new ShortcutsDialog()) }, 124, 38));
            help.AddRow(new ControlRow("Set up " + AppInfo.Name, () => "Your games, how they run and how it looks, in a minute.", new Button { Text = "Open", Style = BtnStyle.Secondary, OnClick = () => Ui.Form.OpenDialog(new WelcomeDialog()) }, 124, 38));
            sections.Add(scroll.Add(help));

            var safe = new Section("Safety", "Backups", Icons.Folder, Theme.Blue); var b = s.Safety;
            safe.AddRow(new ControlRow("What you changed", () => "Put any setting back, also one from last week. Ctrl+Z takes back the last one.", new Button { Text = "Show", Style = BtnStyle.Secondary, OnClick = () => Ui.Form.OpenDialog(new ChangesDialog()) }, 124, 38));
            safe.AddRow(new ControlRow("Back up now", () => "Settings, filters, crosshairs, keys, game setups, history, scores and your pictures in one file. Clips and background videos aren't in it.", new Button { Text = "Save file…", Style = BtnStyle.Primary, OnClick = BackUp }, 124, 38));
            safe.AddRow(new ControlRow("Go back to a backup", () => "Shows what's in it first. How it is now is kept too.", new Button { Text = "Choose…", Style = BtnStyle.Secondary, OnClick = PickBackup }, 124, 38));
            safe.AddRow(new ControlRow("Every week by itself", () => { var mine = Backup.Mine(); return mine.Count == 0 ? "Keeps the last " + Backup.Keep + " on this PC." : "The newest is from " + System.IO.File.GetLastWriteTime(mine[0]).ToString("MMMM d", System.Globalization.CultureInfo.InvariantCulture) + ". The last " + Backup.Keep + " are kept."; }, new Toggle { Get = () => b.Weekly, Set = v => { b.Weekly = v; Ctl.SaveSoon(); if (v) Backup.IfDue(Ctl); Ui.Invalidate(); } }, 44, 24));
            sections.Add(scroll.Add(safe));

            var eng = new Section("Display", "Filter engine", Icons.Bolt, Theme.Accent);
            eng.AddRow(new ControlRow("Method",
                () => s.Engine == EngineMode.ScreenMatrix
                    ? "Screen matrix: full control over brightness, contrast, saturation and hue. Works in windowed and borderless fullscreen."
                    : "Gamma ramp: uses the monitor's lookup table, so it also works in exclusive fullscreen. No hue control; saturation uses NVIDIA Digital Vibrance.",
                new Segmented { Options = new[] { "Screen matrix", "Gamma ramp" }, Get = () => (int)s.Engine, Set = i => { Ctl.SetEngine((EngineMode)i); Ui.Form.DoLayout(); } }, 250));
            eng.AddRow(new ControlRow("NVIDIA Digital Vibrance",
                () => "In Gamma ramp mode, drive the Saturation slider with the driver's vibrance setting. Your own driver value is put back when you quit. Status: " + Ctl.Engine.NvStatus + ".",
                new Toggle { Get = () => s.UseNvVibrance, Set = v => { Ctl.SetUseNv(v); Ui.Form.DoLayout(); } }, 44, 24));
            eng.AddRow(new ControlRow("Full gamma range",
                () => "Windows limits how far gamma curves may move, which can cap strong night vision. Unlocking needs admin approval and a restart. Currently: " + (gammaUnlocked ? "unlocked." : "limited by Windows."),
                new Button { Text = "Unlock", Style = BtnStyle.Secondary, EnabledWhen = () => !gammaUnlocked, OnClick = () => { Ctl.UnlockGammaRange(); gammaUnlocked = ColorEngine.GammaRangeUnlocked; Ui.Form.DoLayout(); } }, 110, 38));
            sections.Add(scroll.Add(eng));

            var keys = new Section("Keyboard", "Hotkeys", Icons.Keyboard, Theme.Blue);
            keys.AddRow(new ControlRow("All your keys", () => "Volumes, resolution, filters, crosshair and more, on their own page.", new Button { Text = "Keybinds", Style = BtnStyle.Secondary, Icon = Icons.Keyboard, IconSize = 16, OnClick = () => Ui.Form.ShowPage(PageId.Keys) }, 124, 38));
            sections.Add(scroll.Add(keys));

            var eye = new Section("Accessibility", "Color vision", Icons.Drop, Theme.Blue);
            Button mode = null;
            mode = new Button { TextFn = () => ColorVisionName(s.ColorVision), Icon = Icons.Chevron, IconSize = 14, Dropdown = true, Style = BtnStyle.Secondary, OnClick = () => Ui.Form.ColorVisionMenu(new PointF(mode.Bounds.X, mode.Bounds.Bottom + 4 * S)) };
            eye.AddRow(new ControlRow("Color blind mode", () => s.Engine == EngineMode.GammaRamp ? "Needs the Screen matrix method above."
                : "Moves colors you have trouble telling apart into ones you can see. Works on top of every profile.", mode, 170, 38));
            eye.AddRow(new SliderRow("Strength", 0, 100, 100, 5, () => s.ColorVisionStrength, v => Ctl.SetColorVision(s.ColorVision, (int)v), v => Math.Round(v) + "%",
                SliderLook.Accent, Theme.Blue, () => s.ColorVision != ColorVision.Off && s.Engine == EngineMode.ScreenMatrix));
            sections.Add(scroll.Add(eye));

            var beh = new Section("App", "Behavior", Icons.Gear, Theme.Green);
            beh.AddRow(new ControlRow("Launch with Windows", () => "Start " + AppInfo.Name + " in the tray when you sign in, with your last profile applied.",
                new Toggle { Get = () => s.StartWithWindows, Set = v => Ctl.SetStartWithWindows(v) }, 44, 24));
            beh.AddRow(new ControlRow("Start minimized", () => "Open straight to the tray instead of showing this window.",
                new Toggle { Get = () => s.StartMinimized, Set = v => { s.StartMinimized = v; Ctl.SaveSoon(); } }, 44, 24));
            beh.AddRow(new ControlRow("Keep running in the tray", () => "The close button hides " + AppInfo.Name + " so your filters stay on. Quit from the tray menu.",
                new Toggle { Get = () => s.CloseToTray, Set = v => { s.CloseToTray = v; Ctl.SaveSoon(); Ui.Form.Invalidate(); } }, 44, 24));
            beh.AddRow(new ControlRow("Smooth changes", () => "Fade between profiles instead of snapping.",
                new Toggle { Get = () => s.SmoothChanges, Set = v => { s.SmoothChanges = v; Ctl.SaveSoon(); } }, 44, 24));
            sections.Add(scroll.Add(beh));

            var maint = new Section("Maintenance", "Restore and files", Icons.Shield, Theme.Amber);
            maint.AddRow(new ControlRow("Restore normal colors", () => "Turns filters off and puts the screen, gamma and vibrance back to how they were.",
                new Button { Text = "Restore", Style = BtnStyle.Secondary, OnClick = () => { Ctl.SetFiltersOn(false); Ctl.Engine.ResetDisplay(); Ui.Form.ShowToast("Normal colors restored"); } }, 110, 38));
            maint.AddRow(new ControlRow("Preview screenshot",
                () => "Use one of your own game screenshots for the before/after preview. " + (CardArt.HasCustomPreview ? "Currently: your screenshot." : "Currently: each preset's picture."),
                new Button { Text = "Choose…", Style = BtnStyle.Secondary, OnClick = () => Ui.Form.PickPreviewImage() }, 110, 38));
            maint.AddRow(new ControlRow("Settings folder", () => Storage.Folder,
                new Button { Text = "Open", Style = BtnStyle.Secondary, Icon = Icons.Folder, IconSize = 16, OnClick = OpenFolder }, 110, 38));
            maint.AddRow(new ControlRow("About", () => AppInfo.Name + " " + Program.Version + ". Filters change colors at the display level, and Boost only changes Windows settings. It never reads or modifies game files or game memory.",
                new Button { Text = "What's new", Style = BtnStyle.Secondary, Icon = Icons.Link, IconSize = 16, Hint = "Open " + AppInfo.Page, OnClick = Program.OpenSite }, 120, 38));
            sections.Add(scroll.Add(maint));

            var upd = new Section("Updates", "Stay up to date", Icons.Reset, Theme.Green);
            upd.AddRow(new ControlRow("Update automatically",
                () => AppInfo.Name + " checks GitHub (" + AppInfo.Repo + ") for new versions and swaps the new one in by itself. Nothing to reinstall.",
                new Toggle { Get = () => s.AutoUpdate, Set = v => { s.AutoUpdate = v; Ctl.SaveSoon(); if (v) Updater.CheckAsync(); Ui.Invalidate(); } }, 44, 24));
            upd.AddRow(new ControlRow("Version " + AppInfo.Version,
                () => string.IsNullOrEmpty(Updater.Detail) ? "Not checked yet this session." : Updater.Detail,
                new Button
                {
                    TextFn = () => Updater.Status == Updater.State.Ready ? "Restart" : Updater.Status == Updater.State.Checking || Updater.Status == Updater.State.Downloading ? "Checking…" : "Check now",
                    Style = BtnStyle.Secondary,
                    EnabledWhen = () => Updater.Status != Updater.State.Checking && Updater.Status != Updater.State.Downloading,
                    OnClick = () => { if (Updater.Status == Updater.State.Ready) Updater.RestartNow(); else Updater.CheckAsync(); }
                }, 120, 38));
            sections.Add(scroll.Add(upd));
        }

        void BackUp()
        {
            using (var d = new SaveFileDialog { Filter = AppInfo.Name + " backup (*.zip)|*.zip", FileName = AppInfo.Name + " " + DateTime.Now.ToString("yyyy-MM-dd") + ".zip", InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments) })
            { if (d.ShowDialog(Ui.Form) != DialogResult.OK) return; try { Ctl.SaveNow(); Backup.Make(d.FileName); Ui.Form.ShowToast("Saved " + System.IO.Path.GetFileName(d.FileName)); } catch (Exception ex) { Program.Log(ex, quiet: true); Ui.Form.ShowToast("Could not save it there"); } }
        }
        void PickBackup()
        {
            var own = Backup.Mine(); using (var d = new OpenFileDialog { Filter = AppInfo.Name + " backup (*.zip)|*.zip", Title = "Pick a backup", InitialDirectory = own.Count > 0 ? System.IO.Path.GetDirectoryName(own[0]) : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments) })
            {
                if (d.ShowDialog(Ui.Form) != DialogResult.OK) return; string f = d.FileName; var i = Backup.Look(f); if (i == null) { Ui.Form.ShowToast("That isn't a " + AppInfo.Name + " backup"); return; }
                Ui.Form.Confirm("Go back to " + i.Made.ToLocalTime().ToString("MMMM d, yyyy", System.Globalization.CultureInfo.InvariantCulture) + "?", (i.Words.Length > 0 ? "It has " + i.Words + ". " : "") + AppInfo.Name + " restarts, and a copy of how it is now is kept.", "Restore", () => { try { Ctl.SaveNow(); Backup.Prepare(f); Updater.RestartNow(); } catch (Exception ex) { Program.Log(ex, quiet: true); Ui.Form.ShowToast("Could not read that backup"); } });
            }
        }

        // ---------------- look ----------------

        void LookEdit(Action<LookSettings> change) { change(Ctl.Settings.Look); Ctl.Settings.Look.Sanitize(); Ui.Form.LookChanged(); }

        /// <summary>For sliders: the page isn't rebuilt under your mouse.</summary>
        void LookSlide(Action<LookSettings> change) { change(Ctl.Settings.Look); Ui.Form.BackgroundChanged(); Ctl.SaveSoon(); }

        void PickBase(int i)
        {
            if (i < Looks.Backs.Length) { LookEdit(x => x.Back = Looks.Backs[i].Id); return; }
            var l = Ctl.Settings.Look; using (var d = new ColorDialog { FullOpen = true, Color = Backdrops.Rgb(l.CustomBack) }) if (d.ShowDialog(Ui.Form) == DialogResult.OK) LookEdit(x => { x.Back = "custom"; x.CustomBack = d.Color.ToArgb() & 0xFFFFFF; });
        }

        /// <summary>For sliders: shows the change at once without building the page again under the mouse.</summary>
        void LiveLook(Action<LookSettings> change) { change(Ctl.Settings.Look); Ctl.Settings.Look.Sanitize(); Theme.Apply(Ctl.Settings.Look); RenderCache.Clear(); Ctl.SaveSoon(); Ui.Invalidate(); }

        void BuildLook()
        {
            var l = Ctl.Settings.Look;
            gallery = scroll.Add(new BackdropGallery());
            foreach (var w in Looks.Whole) { var whole = w; gallery.Card_(whole.Name, whole.Backdrop(new BackdropSettings()), () => whole.Is(l), () => LookEdit(x => whole.Use(x)), null, null, whole); }

            var col = new Section("Colors", "Theme", Icons.Brush, Theme.Accent);
            (string, int)[] Named() => Looks.Accents.Select(a => (a.Name, a.Color.ToArgb() & 0xFFFFFF)).ToArray();
            col.AddRow(new PaletteRow("Main color", Named(), () => l.Accent == "custom" ? l.CustomAccent : Looks.Accents.First(a => a.Id == l.Accent).Color.ToArgb() & 0xFFFFFF, v => LookEdit(x => { var a = Looks.Accents.FirstOrDefault(y => (y.Color.ToArgb() & 0xFFFFFF) == v); if (a != null) x.Accent = a.Id; else { x.Accent = "custom"; x.CustomAccent = v; } })));
            col.AddRow(new PaletteRow("Second color, for fades", new[] { ("Worked out from the main one", -1) }.Concat(Named()).ToArray(), () => l.Accent2, v => LookEdit(x => x.Accent2 = v)));
            col.AddRow(new ChoiceRow("Base", 5, 58, Looks.Backs.Length + 1, i => i == Looks.Backs.Length ? "Your own" : Looks.Backs[i].Name, i => l.Back == (i == Looks.Backs.Length ? "custom" : Looks.Backs[i].Id), PickBase, (i, g, r, c) =>
            {
                var b = i == Looks.Backs.Length ? Looks.FromColor(l.CustomBack) : Looks.Backs[i]; var box = new RectangleF(r.X + r.Width / 2 - 19 * S, r.Y + 5 * S, 38 * S, r.Height - 6 * S);
                Theme.FillRound(g, box, 5 * S, b.Bg); Theme.StrokeRound(g, box, 5 * S, b.EdgeStrong, Math.Max(1, S));
                Theme.FillRound(g, new RectangleF(box.X + 5 * S, box.Y + 5 * S, box.Width - 10 * S, box.Height - 10 * S), 3 * S, b.Raised);
            }));
            string Pc(double v) => Math.Round(v) + "%";
            col.AddRow(new SliderRow("Glow", 0, 200, 100, 10, () => l.Glows, v => LiveLook(x => x.Glows = (int)v), Pc, SliderLook.Accent));
            col.AddRow(new SliderRow("Lines around panels", 0, 300, 100, 10, () => l.Outline, v => LiveLook(x => x.Outline = (int)v), Pc, SliderLook.Accent));
            col.AddRow(new SliderRow("Small text brightness", 0, 100, 50, 5, () => l.SmallText, v => LiveLook(x => x.SmallText = (int)v), Pc, SliderLook.Accent));
            col.AddRow(new ControlRow("Logo in the main color", null, new Toggle { Get = () => l.LogoTint, Set = v => LookEdit(x => x.LogoTint = v) }, 44, 24));
            sections.Add(scroll.Add(col));

            var shape = new Section("Shape", "Size and style", Icons.Stretch, Theme.Blue);
            shape.AddRow(new ChoiceRow("Corners", 3, 34, 3, i => new[] { "Sharp", "Normal", "Extra round" }[i], i => l.Corners == i, i => LookEdit(x => x.Corners = i)));
            shape.AddRow(new ChoiceRow("Panels", 4, 34, 4, i => new[] { "Glass", "Flat", "Outline", "Raised" }[i], i => l.CardStyle == i, i => LookEdit(x => x.CardStyle = i)));
            var sizes = new[] { 85, 90, 100, 110, 125 };
            shape.AddRow(new ChoiceRow("Size of everything", 5, 34, sizes.Length, i => sizes[i] + "%", i => l.Size == sizes[i], i => LookEdit(x => x.Size = sizes[i])));
            var fonts = Looks.Fonts();
            if (fonts.Count > 1) shape.AddRow(new ChoiceRow("Font", 3, 34, fonts.Count, i => fonts[i], i => (l.Font.Length == 0 ? "Segoe UI" : l.Font) == fonts[i], i => LookEdit(x => x.Font = fonts[i])));
            sections.Add(scroll.Add(shape));

            shape = new Section("Animations", "How it moves", Icons.Pulse, Theme.Amber);
            shape.AddRow(new ControlRow("Animations", () => "Fades, sliding switches and moving pages in this window.", new Toggle { Get = () => l.Motion, Set = v => LookEdit(x => x.Motion = v) }, 44, 24));
            shape.AddRow(new ChoiceRow("Changing pages", 5, 34, 5, i => new[] { "Cascade", "Rise", "Side", "Zoom", "Fade" }[i], i => l.PageStyle == i, i => { l.PageStyle = i; Ctl.SaveSoon(); Ui.Form.SyncBackdrop(); Ui.Form.BlendPage(18); Ui.Invalidate(); }));
            shape.AddRow(ClickRow());
            shape.AddRow(new SliderRow("Light under the mouse", 0, 100, 60, 5, () => l.MouseLight, v => { l.MouseLight = (int)v; Ctl.SaveSoon(); Ui.Form.SyncBackdrop(); Ui.Invalidate(); }, v => v < 1 ? "Off" : Math.Round(v) + "%", SliderLook.Accent, null, () => Ui.Form.OnGpu));
            shape.AddRow(new ChoiceRow("Animation speed", 3, 34, 3, i => new[] { "Slow", "Normal", "Fast" }[i], i => l.Pace == new[] { 60, 100, 180 }[i], i => LookEdit(x => x.Pace = new[] { 60, 100, 180 }[i])));
            sections.Add(scroll.Add(shape));

            var bar = new Section("Layout", "Side bar and pages", Icons.Sliders, Theme.Green);
            bar.AddRow(new ControlRow("Page names", () => "Off shows only icons and leaves more room.", new Toggle { Get = () => l.SideNames, Set = v => LookEdit(x => x.SideNames = v) }, 44, 24));
            bar.AddRow(new ControlRow("Groups", () => "Pages that belong together, under a name you can click to close.", new Toggle { Get = () => l.Grouped, Set = v => LookEdit(x => x.Grouped = v) }, 44, 24));
            bar.AddRow(new ChoiceRow("Open groups", 2, 34, 3, i => SideBar.ModeNames[i], i => l.GroupsOpen == i, i => LookEdit(x => { x.GroupsOpen = i; x.Grouped = true; })));
            bar.AddRow(new ChoiceRow("Side", 2, 34, 2, i => i == 0 ? "Left" : "Right", i => l.SideRight == (i == 1), i => LookEdit(x => x.SideRight = i == 1)));
            Button start = null;
            start = new Button { TextFn = () => SideBar.All.First(i => i.Id.ToString() == l.StartPage).Name, Icon = Icons.Chevron, IconSize = 14, Dropdown = true, Style = BtnStyle.Secondary };
            start.OnClick = () =>
            {
                var m = Ui.Form.NewMenu(); m.ShowCheckMargin = true;
                foreach (var i in SideBar.All.Where(x => x.Id != PageId.Settings && SideBar.Shown(x.Id) && !l.Hidden.Contains(x.Id.ToString()))) { var id = i.Id.ToString(); m.Items.Add(new ToolStripMenuItem(i.Name, null, (a, b) => { l.StartPage = id; Ctl.SaveSoon(); Ui.Invalidate(); }) { Checked = l.StartPage == id }); }
                Ui.Form.ShowMenu(m, new PointF(start.Bounds.X, start.Bounds.Bottom + 4 * S));
            };
            bar.AddRow(new ControlRow("Open on", () => "The page you see first.", start, 160, 38));
            var pages = SideBar.All.Where(i => i.Id != PageId.Home && i.Id != PageId.Settings && SideBar.Shown(i.Id)).ToArray();
            bar.AddRow(new ChoiceRow("Pages in the side bar", 4, 34, pages.Length, i => pages[i].Name, i => !l.Hidden.Contains(pages[i].Id.ToString()), i => LookEdit(x => { string id = pages[i].Id.ToString(); if (!x.Hidden.Remove(id)) x.Hidden.Add(id); })));
            bar.FooterNote = () => "Right-click a page in the side bar to move it or keep it at the top. A hidden page only leaves the side bar, what you set there keeps working.";
            sections.Add(scroll.Add(bar));

            var home = new Section("Home", "Switches on the Home page", Icons.Home, Theme.Blue);
            home.AddRow(new ChoiceRow("Up to 7", 3, 34, HomeTop.TileIds.Length, i => HomeTop.TileName(HomeTop.TileIds[i]), i => (l.Tiles ?? HomeTop.Usual.ToList()).Contains(HomeTop.TileIds[i]), i =>
            {
                var t = (l.Tiles ?? HomeTop.Usual.ToList()).ToList(); string id = HomeTop.TileIds[i];
                if (t.Remove(id)) { if (t.Count == 0) return; } else if (t.Count < 7) t.Add(id); else { Ui.Form.ShowToast("Seven fit. Take one off first"); return; }
                LookEdit(x => x.Tiles = t);
            }));
            sections.Add(scroll.Add(home));

            var msg = new Section("Messages", "On your screen", Icons.Info, Theme.Amber);
            msg.AddRow(new ControlRow("On-screen messages", () => "A short note when a hotkey changes something.", new Toggle { Get = () => Ctl.Settings.ShowOsd, Set = v => { Ctl.Settings.ShowOsd = v; Ctl.SaveSoon(); } }, 44, 24));
            var places = new[] { "Top left", "Top", "Top right", "Bottom left", "Bottom", "Bottom right" };
            void Try() { Ctl.Osd.Look = Ctl.Settings.Look; Ctl.Osd.Show("Everything", "40%", Theme.Accent, .4); }
            msg.AddRow(new ChoiceRow("Where", 3, 34, 6, i => places[i], i => l.OsdPlace == i && Ctl.Settings.Layout?.ContainsKey("message") != true, i => { Ctl.Unplace("message"); LookEdit(x => x.OsdPlace = i); Try(); }));
            msg.AddRow(new ControlRow("Anywhere else", () => "Drag messages, stats and the quick menu on your real screen.", new Button { Text = "Arrange", Icon = Icons.Layout, IconSize = 16, Style = BtnStyle.Secondary, OnClick = () => OverlayEditor.Open(Ctl, "", () => Ui.Form.LookChanged()) }, 124, 38));
            msg.AddRow(new ChoiceRow("Style", 3, 34, 3, i => new[] { "Pill", "Card", "Only text" }[i], i => l.OsdStyle == i, i => { LookEdit(x => x.OsdStyle = i); Try(); }));
            msg.AddRow(new SliderRow("Size", 70, 180, 100, 5, () => l.OsdSize, v => { l.OsdSize = (int)v; Ctl.SaveSoon(); Try(); }, Pc, SliderLook.Accent));
            msg.AddRow(new SliderRow("Stays for", 0.4, 6, 1.2, 0.2, () => l.OsdTime / 1000.0, v => { l.OsdTime = (int)Math.Round(v * 1000); Ctl.SaveSoon(); Try(); }, v => v.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " s", SliderLook.Accent));
            msg.AddRow(new ControlRow("Back to the original look", () => "White on black, everything at its normal size.", new Button { Text = "Reset", Style = BtnStyle.Secondary, OnClick = () => { Ctl.Settings.Look = new LookSettings(); Ui.Form.LookChanged(); } }, 110, 38));
            sections.Add(scroll.Add(msg));
        }

        static DateTime usageAt; static TimeSpan usageCpu; static string usage = "Measuring…";
        static readonly System.Windows.Forms.Timer usageTimer = MakeUsageTimer();
        static System.Windows.Forms.Timer MakeUsageTimer()
        {
            var t = new System.Windows.Forms.Timer { Interval = 2000 };
            t.Tick += (s, e) => { if (Ui.Form.Current != PageId.Settings || tab != 2 || !Ui.Form.Visible) { t.Stop(); usageAt = default(DateTime); return; } Measure(); Ui.Form.DoLayout(); Ui.Invalidate(); };
            return t;
        }
        static void Measure()
        {
            try
            {
                using (var p = Process.GetCurrentProcess())
                {
                    var now = DateTime.UtcNow; var cpu = p.TotalProcessorTime;
                    if (usageAt != default(DateTime)) usage = (p.PrivateMemorySize64 / 1048576) + " MB of memory and " + ((cpu - usageCpu).TotalSeconds / (now - usageAt).TotalSeconds / Environment.ProcessorCount * 100).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "% of the processor with this window open. Closed to the tray it drops everything it doesn't need.";
                    usageAt = now; usageCpu = cpu;
                }
            }
            catch { }
        }
        static string Usage()
        {
            if (Native.IsWindows && !usageTimer.Enabled) { Measure(); usageTimer.Start(); }
            return usage;
        }

        public static string ColorVisionName(ColorVision c)
        {
            switch (c)
            {
                case ColorVision.RedWeak: return "Red-blind";
                case ColorVision.GreenWeak: return "Green-blind";
                case ColorVision.BlueWeak: return "Blue-blind";
                default: return "Off";
            }
        }

        static void OpenFolder()
        {
            try
            {
                System.IO.Directory.CreateDirectory(Storage.Folder);
                Ctl.SaveNow();
                Process.Start("explorer.exe", "\"" + Storage.Folder + "\"");
            }
            catch { Ui.Form.ShowToast("Could not open the folder"); }
        }

        static ControlRow KeyRow(string title, string desc, Func<Hotkey> get, string which) =>
            new ControlRow(title, () => desc, new KeyBindButton { Get = get, Set = k => Ctl.SetGlobalKey(which, k) }, 180, 38);

        public override void Layout(RectangleF area)
        {
            Area = area;
            float top = area.Y + HeaderH * S;
            tabs.Bounds = new RectangleF(area.Right - 330 * S, area.Y + 6 * S, 330 * S, 38 * S);
            scroll.Bounds = new RectangleF(area.X, top, area.Width + 12 * S, area.Bottom + Under * S - top);
            LayoutScroll();
        }

        void LayoutScroll()
        {
            var r = scroll.Bounds;
            float gap = 16 * S, w = Area.Width, top = r.Y - scroll.Offset;
            // Two columns when there's room; each section goes to the shorter one.
            int cols = w >= 860 * S ? 2 : 1;
            float cw = (w - gap * (cols - 1)) / cols;
            var y = new float[cols];
            if (groups != null && groups.Parent == scroll) { groups.Bounds = new RectangleF(r.X, top, Math.Min(w, 520 * S), 36 * S); top += 50 * S; }
            if (gallery != null && gallery.Parent == scroll) { float gh = gallery.Measure(w); gallery.Layout(new RectangleF(r.X, top, w, gh)); for (int i = 0; i < cols; i++) y[i] = gh + gap; }
            foreach (var s in sections)
            {
                int c = cols == 2 && y[1] < y[0] ? 1 : 0;
                float h = s.MeasureHeight(cw);
                s.Layout(new RectangleF(r.X + c * (cw + gap), top + y[c], cw, h));
                y[c] += h + gap;
            }
            scroll.ContentHeight = y.Max() - gap + (groups != null && groups.Parent == scroll ? 50 * S : 0) + Under * S;
            if (scroll.Offset > scroll.MaxOffset) { scroll.ClampOffset(); LayoutScroll(); }
        }

        public override void Paint(Graphics g)
        {
            PaintHeader(g, "Settings", tab == 0 ? "Make " + AppInfo.Name + " look the way you like." : tab == 1 ? "What moves behind your panels, and how." : "How filters are applied, your hotkeys and startup.");
            base.Paint(g);
        }
    }
}
