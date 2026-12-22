using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Linq;

namespace Vivid
{
    /// <summary>Premultiplied 32-bit pixels.</summary>
    sealed class Pixels
    {
        public readonly int W, H;
        public readonly byte[] D; // B, G, R, A
        public Pixels(int w, int h) { W = w; H = h; D = new byte[w * h * 4]; }

        public Pixels(Bitmap b) : this(b.Width, b.Height)
        {
            var l = b.LockBits(new Rectangle(0, 0, W, H), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
            for (int y = 0; y < H; y++) System.Runtime.InteropServices.Marshal.Copy(l.Scan0 + y * l.Stride, D, y * W * 4, W * 4);
            b.UnlockBits(l);
        }

        public Bitmap ToBitmap()
        {
            var b = new Bitmap(W, H, PixelFormat.Format32bppPArgb);
            var l = b.LockBits(new Rectangle(0, 0, W, H), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
            for (int y = 0; y < H; y++) System.Runtime.InteropServices.Marshal.Copy(D, y * W * 4, l.Scan0 + y * l.Stride, W * 4);
            b.UnlockBits(l);
            return b;
        }

        /// <summary>Puts top over this one.</summary>
        public void Over(Pixels top, double opacity = 1)
        {
            int op = (int)Math.Round(opacity * 256);
            for (int i = 0; i < D.Length; i += 4)
            {
                int a = top.D[i + 3] * op >> 8;
                if (a == 0) continue;
                int k = 255 - a;
                for (int c = 0; c < 4; c++) D[i + c] = (byte)Math.Min(255, (top.D[i + c] * op >> 8) + (D[i + c] * k + 127) / 255);
            }
        }

        /// <summary>This picture's shape, blurred and filled with one color.</summary>
        public Pixels Halo(double sigma, Color color, double opacity)
        {
            var a = new float[W * H];
            for (int i = 0; i < a.Length; i++) a[i] = D[i * 4 + 3];
            a = Blur(a, W, H, sigma);
            var r = new Pixels(W, H);
            for (int i = 0; i < a.Length; i++)
            {
                double x = a[i] * opacity;
                r.D[i * 4] = (byte)(color.B * x / 255 + 0.5); r.D[i * 4 + 1] = (byte)(color.G * x / 255 + 0.5);
                r.D[i * 4 + 2] = (byte)(color.R * x / 255 + 0.5); r.D[i * 4 + 3] = (byte)(x + 0.5);
            }
            return r;
        }

        static float[] Blur(float[] s, int w, int h, double sigma)
        {
            if (sigma < 0.05) return s;
            if (sigma < 2)
            {
                int r = (int)Math.Ceiling(sigma * 3);
                var k = new float[2 * r + 1]; float sum = 0;
                for (int i = -r; i <= r; i++) sum += k[i + r] = (float)Math.Exp(-i * i / (2 * sigma * sigma));
                for (int i = 0; i < k.Length; i++) k[i] /= sum;
                return Pass(Pass(s, w, h, 1, w, k), h, w, w, 1, k, w);
            }
            // three box blurs are as good as a gaussian from here on
            int d = (int)Math.Floor(sigma * 3 * Math.Sqrt(2 * Math.PI) / 4 + 0.5);
            for (int n = 0; n < 3; n++)
            {
                int left = d % 2 == 1 ? d / 2 : n == 0 ? d / 2 : n == 1 ? d / 2 - 1 : d / 2, len = d % 2 == 0 && n == 2 ? d + 1 : d;
                s = Box(s, w, h, 1, w, len, left);
                s = Box(s, h, w, w, 1, len, left);
            }
            return s;
        }

        static float[] Pass(float[] s, int n, int lines, int step, int stride, float[] k, int unused = 0)
        {
            var o = new float[s.Length]; int r = k.Length / 2;
            for (int l = 0; l < lines; l++)
                for (int i = 0; i < n; i++)
                {
                    float t = 0;
                    for (int j = Math.Max(-r, -i); j <= r && i + j < n; j++) t += s[l * stride + (i + j) * step] * k[j + r];
                    o[l * stride + i * step] = t;
                }
            return o;
        }

        static float[] Box(float[] s, int n, int lines, int step, int stride, int len, int left)
        {
            var o = new float[s.Length]; int right = len - 1 - left;
            for (int l = 0; l < lines; l++)
            {
                double t = 0; int b = l * stride;
                for (int i = 0; i < right && i < n; i++) t += s[b + i * step];
                for (int i = 0; i < n; i++)
                {
                    if (i + right < n) t += s[b + (i + right) * step];
                    o[b + i * step] = (float)Math.Max(0, t / len);
                    if (i - left >= 0) t -= s[b + (i - left) * step];
                }
            }
            return o;
        }

        /// <summary>Applies a 3×3 color matrix (rows are R, G, B out).</summary>
        public void Recolor(double[] m)
        {
            for (int i = 0; i < D.Length; i += 4)
            {
                int a = D[i + 3];
                if (a == 0) continue;
                double b = D[i], g = D[i + 1], r = D[i + 2];
                D[i + 2] = Clip(m[0] * r + m[1] * g + m[2] * b, a);
                D[i + 1] = Clip(m[3] * r + m[4] * g + m[5] * b, a);
                D[i] = Clip(m[6] * r + m[7] * g + m[8] * b, a);
            }
        }
        static byte Clip(double x, int a) => (byte)(x <= 0 ? 0 : x >= a ? a : (int)(x + 0.5));
    }

    /// <summary>
    /// Fills shapes with exact edge coverage: a pixel half covered is half as strong. Done here rather than with GDI+
    /// so a crosshair comes out the same to the pixel everywhere, on any thread.
    /// </summary>
    sealed class Raster
    {
        readonly int w, h;
        readonly float[] acc; // change in coverage from the pixel to the left
        double a = 1, b, c, d = 1, e, f;

        public Raster(int w, int h) { this.w = w; this.h = h; acc = new float[(w + 2) * h + 2]; }

        public void Transform(double scale, double degrees, double x, double y)
        {
            double r = degrees * Math.PI / 180, cs = Math.Cos(r), sn = Math.Sin(r);
            a = scale * cs; b = scale * sn; c = -scale * sn; d = scale * cs; e = x; f = y;
        }
        public double Scale => Math.Sqrt(a * a + b * b);
        public PointD Map(double x, double y) => new PointD(a * x + c * y + e, b * x + d * y + f);

        /// <summary>Adds a closed shape; hole takes it away instead.</summary>
        public void Add(IList<PointD> pts, bool hole = false)
        {
            double area = 0; int n = pts.Count;
            for (int i = 0, j = n - 1; i < n; j = i++) area += pts[j].X * pts[i].Y - pts[i].X * pts[j].Y;
            bool flip = area < 0 != hole; // the transform never mirrors, so this can be decided before it
            var prev = Map(pts[n - 1].X, pts[n - 1].Y);
            for (int i = 0; i < n; i++)
            {
                var p = Map(pts[i].X, pts[i].Y);
                if (flip) Edge(p, prev); else Edge(prev, p);
                prev = p;
            }
        }

        void Edge(PointD p, PointD q)
        {
            if (Math.Abs(p.Y - q.Y) < 1e-12) return;
            float dir = 1;
            if (p.Y > q.Y) { var t = p; p = q; q = t; dir = -1; }
            double slope = (q.X - p.X) / (q.Y - p.Y), x = p.X;
            if (p.Y < 0) x -= p.Y * slope;
            for (int y = (int)Math.Max(0, Math.Floor(p.Y)); y < Math.Min(h, Math.Ceiling(q.Y)); y++)
            {
                double dy = Math.Min(y + 1, q.Y) - Math.Max(y, p.Y);
                if (dy <= 0) continue;
                double xn = x + slope * dy;
                double k = -dir * dy, x0 = Math.Max(0, Math.Min(w, Math.Min(x, xn))), x1 = Math.Max(0, Math.Min(w, Math.Max(x, xn)));
                x = xn;
                int row = y * (w + 2), i0 = (int)Math.Floor(x0), i1 = (int)Math.Ceiling(x1);
                if (i1 <= i0 + 1)
                {
                    double mid = (x0 + x1) / 2 - i0;
                    acc[row + i0] += (float)(k * (1 - mid)); acc[row + i0 + 1] += (float)(k * mid);
                    continue;
                }
                double s = 1 / (x1 - x0), first = 0.5 * s * (1 - (x0 - i0)) * (1 - (x0 - i0)), last = 0.5 * s * (x1 - i1 + 1) * (x1 - i1 + 1);
                acc[row + i0] += (float)(k * first);
                if (i1 == i0 + 2) acc[row + i0 + 1] += (float)(k * (1 - first - last));
                else
                {
                    double second = s * (1.5 - (x0 - i0));
                    acc[row + i0 + 1] += (float)(k * (second - first));
                    for (int i = i0 + 2; i < i1 - 1; i++) acc[row + i] += (float)(k * s);
                    double done = second + (i1 - i0 - 3) * s;
                    acc[row + i1 - 1] += (float)(k * (1 - done - last));
                }
                acc[row + i1] += (float)(k * last);
            }
        }

        /// <summary>Whole pixels only, for lines that sit exactly on them.</summary>
        public void Block(int x0, int y0, int x1, int y1)
        {
            for (int y = Math.Max(0, y0); y < Math.Min(h, y1); y++) { acc[y * (w + 2) + Math.Max(0, Math.Min(w, x0))] += 1; acc[y * (w + 2) + Math.Max(0, Math.Min(w, x1))] -= 1; }
        }

        public Pixels Fill(Color col)
        {
            var r = new Pixels(w, h);
            for (int y = 0; y < h; y++)
            {
                float t = 0;
                for (int x = 0; x < w; x++)
                {
                    t += acc[y * (w + 2) + x];
                    float v = t < 0.002f ? 0 : t > 0.998f ? 1 : t;
                    if (v == 0) continue;
                    int i = (y * w + x) * 4;
                    r.D[i] = (byte)(col.B * v + 0.5f); r.D[i + 1] = (byte)(col.G * v + 0.5f); r.D[i + 2] = (byte)(col.R * v + 0.5f); r.D[i + 3] = (byte)(255 * v + 0.5f);
                }
            }
            return r;
        }
    }

    struct PointD { public double X, Y; public PointD(double x, double y) { X = x; Y = y; } }

    /// <summary>A crosshair ready to put on screen: one picture, or a loop of them.</summary>
    public sealed class SightFrames : IDisposable
    {
        public Bitmap[] Frames;
        /// <summary>How long one trip round the loop takes, in milliseconds.</summary>
        public double Period;
        public int Size => Frames[0].Width;
        public int IndexAt(double ms) => Frames.Length < 2 ? 0 : (int)(ms % Period / Period * Frames.Length) % Frames.Length;
        public void Dispose() { foreach (var f in Frames) f.Dispose(); }
    }

    /// <summary>Draws crosshairs. Matches Fjord Sight's drawing, including which edges land exactly on pixels.</summary>
    public static class SightDraw
    {
        // ---------------- size ----------------

        static double Extent(Sight c)
        {
            double o = c.Is(SF.OutlineOn) ? c[SF.OutlineThick] : 0, R = 1;
            if (c.Is(SF.LinesOn) && c[SF.LinesLen] > 0 && (c.Is(SF.LinesTop) || c.Is(SF.LinesRight) || c.Is(SF.LinesBottom) || c.Is(SF.LinesLeft)))
                R = Math.Max(R, Hypot(c[SF.LinesThick] / 2 + o, Math.Max(0, c[SF.LinesGap] + c[SF.LinesLen]) + o + 0.5));
            if (c.Is(SF.DotOn)) R = Math.Max(R, (c[SF.DotSize] / 2 + o) * (c[SF.DotShape] == 0 ? 1 : Math.Sqrt(2)));
            if (c.Is(SF.RingOn)) R = Math.Max(R, c[SF.RingRadius] + c[SF.RingThick] / 2 + o);
            double size = c[SF.ExtraSize], t = c[SF.ExtraThick], d = c[SF.ExtraOffset], r = 0;
            switch (c.Shape)
            {
                case SightShape.Chevron: r = Hypot(size, Math.Abs(d) + size) + t * 1.5 + o; break;
                case SightShape.Brackets: case SightShape.Box: r = (d + t + o) * Math.Sqrt(2); break;
                case SightShape.Diamond: r = d + t * 1.5 + o * 1.5; break;
                case SightShape.Triangle: r = d + t * 2 + o * 2; break;
                case SightShape.Ticks: r = Hypot(size / 2 + t, Math.Abs(d) + (c[SF.ExtraCount] - 1) * c[SF.ExtraSpacing]) + t + o; break;
                case SightShape.Arcs: r = d + t / 2 + o; break;
                case SightShape.Dots: r = d + size / 2 + o; break;
                case SightShape.Heart: r = d + size * 0.68 + o * 1.6; break;
                case SightShape.Star: case SightShape.Sparkle: case SightShape.Petals: r = d + size + o * 1.6; break;
            }
            return Math.Max(R, r);
        }

        static double Hypot(double a, double b) => Math.Sqrt(a * a + b * b);

        /// <summary>Width of the picture in crosshair pixels, and whether its middle is a pixel rather than a line between two.</summary>
        public static int Width(Sight c, out bool odd)
        {
            double s = c[SF.Scale], amt = c[SF.AnimAmount] / 100;
            double glow = (c.Is(SF.GlowOn) ? c[SF.GlowSize] * 1.5 : 0) + (c.Anim == SightAnim.Flare ? (2 + amt * 8) * 2.2 : 0);
            double grow = c.Anim == SightAnim.Pulse || c.Anim == SightAnim.Heartbeat ? 1 + amt / 2 : 1;
            double jit = c.Anim == SightAnim.Glitch ? Math.Ceiling(0.5 + amt * 2.5) : 0;
            double mid = c.Is(SF.LinesOn) && c[SF.LinesLen] > 0 ? c[SF.LinesThick] : c.Is(SF.DotOn) ? c[SF.DotSize] : 2;
            odd = (long)Math.Floor(mid * s + 0.5) % 2 == 1;
            return 2 * (int)Math.Ceiling(Extent(c) * s * grow + glow + jit + 1) + (odd ? 1 : 0);
        }

        /// <summary>Biggest half-step zoom (1 to max) that fits a box.</summary>
        public static double FitZoom(Sight c, double box, double max = 4) => Math.Max(1, Math.Min(max, Math.Floor(box / Width(c, out _) * 2) / 2));

        // ---------------- still picture ----------------

        /// <summary>The crosshair on a transparent square.</summary>
        public static Bitmap Render(Sight c, double zoom)
        {
            int W = Width(c, out _);
            return Draw(c, Math.Max(1, (int)Math.Round(W * Math.Max(0.1, zoom)))).ToBitmap();
        }

        static Pixels Draw(Sight c, int px)
        {
            c = AnimBase(c);
            int W = Width(c, out bool odd);
            double zoom = px / (double)W, s = c[SF.Scale];
            var all = new Pixels(px, px);
            double o = c.Is(SF.OutlineOn) ? c[SF.OutlineThick] : 0;

            void Layer(double opacity, SF color, Action<Raster> paint)
            {
                if (opacity <= 0) return;
                var g = new Raster(px, px);
                g.Transform(zoom * s, c[SF.Rotation], px / 2.0, px / 2.0);
                paint(g);
                all.Over(g.Fill(c.ColorOf(color)), opacity);
            }

            if (o > 0) Layer(c[SF.OutlineOpacity], SF.OutlineColor, g => { Lines(g, c, o, odd, zoom, px); Dot(g, c, o); Ring(g, c, o); Extra(g, c, o); });
            if (c.Is(SF.LinesOn)) Layer(c[SF.LinesOpacity], SF.LinesColor, g => Lines(g, c, 0, odd, zoom, px));
            if (c.Is(SF.DotOn)) Layer(c[SF.DotOpacity], SF.DotColor, g => Dot(g, c, 0));
            if (c.Is(SF.RingOn)) Layer(c[SF.RingOpacity], SF.RingColor, g => Ring(g, c, 0));
            if (c.Shape != SightShape.None) Layer(c[SF.ExtraOpacity], SF.ExtraColor, g => Extra(g, c, 0));

            if (c[SF.Opacity] < 1) { var faded = new Pixels(px, px); faded.Over(all, c[SF.Opacity]); all = faded; }
            if (c.Is(SF.GlowOn))
            {
                var halo = all.Halo(c[SF.GlowSize] / 2 * zoom, c.ColorOf(SF.GlowColor), c[SF.GlowOpacity]);
                var lit = new Pixels(px, px);
                lit.Over(halo); lit.Over(halo); lit.Over(all);
                all = lit;
            }
            return all;
        }

        static void Lines(Raster g, Sight c, double o, bool odd, double zoom, int px)
        {
            if (!c.Is(SF.LinesOn) || c[SF.LinesLen] <= 0) return;
            double s = c[SF.Scale], gap = c[SF.LinesGap] + (odd ? 0.5 / s : 0), t = c[SF.LinesThick], len = c[SF.LinesLen], all = c[SF.LinesRotation] + c[SF.Rotation];
            bool round = c.Is(SF.LinesRound), crisp = (all % 90 + 90) % 90 == 0 && !round && s == Math.Round(s);
            double x0 = -t / 2 - o, x1 = t / 2 + o, y0 = -(gap + len) - o, y1 = -gap + o;
            for (int k = 0; k < 4; k++)
            {
                if (!c.Is(SF.LinesTop + k)) continue;
                g.Transform(zoom * s, k * 90 + all, px / 2.0, px / 2.0);
                if (crisp)
                {
                    // straight lines sit exactly on pixels, so they stay sharp
                    PointD p = g.Map(x0, y0), q = g.Map(x1, y1);
                    int l = Snap(Math.Min(p.X, q.X)), r = Snap(Math.Max(p.X, q.X)), u = Snap(Math.Min(p.Y, q.Y)), d = Snap(Math.Max(p.Y, q.Y));
                    g.Block(l, u, Math.Max(l + 1, r), Math.Max(u + 1, d));
                }
                else if (!round) g.Add(Box(x0, y0, x1, y1));
                else
                {
                    double rad = Math.Min(x1 - x0, y1 - y0) / 2, mx = Math.Min(rad, (x1 - x0) / 2);
                    var pts = new List<PointD>();
                    void Corner(double cx, double cy, double from) { for (int i = 0; i <= 16; i++) { double a = (from + i * 90.0 / 16) * Math.PI / 180; pts.Add(new PointD(cx + rad * Math.Sin(a), cy - rad * Math.Cos(a))); } }
                    Corner(x1 - mx, y0 + rad, 0); Corner(x1 - mx, y1 - rad, 90); Corner(x0 + mx, y1 - rad, 180); Corner(x0 + mx, y0 + rad, 270);
                    g.Add(pts);
                }
            }
            g.Transform(zoom * s, c[SF.Rotation], px / 2.0, px / 2.0);
        }

        static int Snap(double x) => (int)Math.Floor(x + 0.5 + 1e-6);

        static PointD[] Box(double x0, double y0, double x1, double y1) => new[] { new PointD(x0, y0), new PointD(x1, y0), new PointD(x1, y1), new PointD(x0, y1) };

        static void Dot(Raster g, Sight c, double o)
        {
            if (!c.Is(SF.DotOn)) return;
            double r = c[SF.DotSize] / 2;
            if (c[SF.DotShape] == 0) { Circle(g, 0, 0, r + o); return; }
            if (c[SF.DotShape] == 1) { g.Add(Box(-r - o, -r - o, r + o, r + o)); return; }
            double h = r + o * Math.Sqrt(2);
            g.Add(new[] { new PointD(0, -h), new PointD(h, 0), new PointD(0, h), new PointD(-h, 0) });
        }

        /// <summary>Enough straight steps that a curve of this size looks round.</summary>
        static int Steps(Raster g, double r, double degrees) => Math.Max(2, (int)Math.Ceiling(Math.Abs(degrees) / 360 * Math.Max(16, 10 * Math.Sqrt(Math.Max(0, r) * g.Scale))));

        static void Circle(Raster g, double x, double y, double r, bool hole = false)
        {
            if (r <= 0) return;
            int n = Steps(g, r, 360);
            g.Add(Enumerable.Range(0, n).Select(i => { var p = At(r, i * 360.0 / n); return new PointD(p.X + x, p.Y + y); }).ToArray(), hole);
        }

        // angles run clockwise from straight up
        static PointD At(double r, double a) => new PointD(r * Math.Sin(a * Math.PI / 180), -r * Math.Cos(a * Math.PI / 180));

        static void Arc(Raster g, double r, double a0, double a1, double thick)
        {
            if (a1 <= a0) return;
            double r0 = Math.Max(0, r - thick / 2), r1 = r + thick / 2;
            int n = Steps(g, r1, a1 - a0);
            var pts = new List<PointD>();
            for (int i = 0; i <= n; i++) pts.Add(At(r1, a0 + (a1 - a0) * i / n));
            for (int i = n; i >= 0; i--) pts.Add(At(r0, a0 + (a1 - a0) * i / n));
            g.Add(pts);
        }

        static void Ring(Raster g, Sight c, double o)
        {
            if (!c.Is(SF.RingOn)) return;
            double r = c[SF.RingRadius], n = c[SF.RingSegments], gap = c[SF.RingGap], t = c[SF.RingThick] + 2 * o;
            if (n > 0 && gap > 0)
            {
                double step = 360 / n, gp = Math.Min(gap, step - 2), ext = o / r * 180 / Math.PI;
                if (step - gp + 2 * ext < 359.5)
                {
                    for (int i = 0; i < n; i++) Arc(g, r, c[SF.RingRotation] + i * step + gp / 2 - ext, c[SF.RingRotation] + (i + 1) * step - gp / 2 + ext, t);
                    return;
                }
            }
            Circle(g, 0, 0, r + t / 2);
            Circle(g, 0, 0, r - t / 2, hole: true);
        }

        /// <summary>A line through the points with sharp corners and square ends.</summary>
        static void Stroke(Raster g, double thick, params double[] xy)
        {
            int n = xy.Length / 2; double h = thick / 2;
            var p = Enumerable.Range(0, n).Select(i => new PointD(xy[i * 2], xy[i * 2 + 1])).ToList();
            for (int i = p.Count - 1; i > 0; i--) if (Dist(p[i], p[i - 1]) < 1e-6) p.RemoveAt(i);
            n = p.Count;
            if (n < 2) { g.Add(Box(p[0].X - h, p[0].Y - h, p[0].X + h, p[0].Y + h)); return; }
            PointD Way(int i) { double l = Dist(p[i], p[i + 1]); return new PointD((p[i + 1].X - p[i].X) / l, (p[i + 1].Y - p[i].Y) / l); }
            var left = new List<PointD>(); var right = new List<PointD>();
            void Put(double x, double y, double nx, double ny) { left.Add(new PointD(x + nx, y + ny)); right.Add(new PointD(x - nx, y - ny)); }
            var d = Way(0);
            Put(p[0].X - d.X * h, p[0].Y - d.Y * h, -d.Y * h, d.X * h);
            for (int i = 1; i < n - 1; i++)
            {
                var e = Way(i);
                double nx = -d.Y - e.Y, ny = d.X + e.X, k = 2 * h / (nx * nx + ny * ny);
                Put(p[i].X, p[i].Y, nx * k, ny * k);
                d = e;
            }
            Put(p[n - 1].X + d.X * h, p[n - 1].Y + d.Y * h, -d.Y * h, d.X * h);
            right.Reverse();
            g.Add(left.Concat(right).ToArray());
        }

        static double Dist(PointD a, PointD b) => Hypot(a.X - b.X, a.Y - b.Y);

        /// <summary>The outline of a regular shape whose sides are d from the middle at the corners' angle.</summary>
        static void Frame(Raster g, int corners, double from, double d, double grow)
        {
            PointD[] Poly(double r) => Enumerable.Range(0, corners).Select(i => At(r, from + i * 360.0 / corners)).ToArray();
            g.Add(Poly(d + grow));
            if (d - grow > 0) g.Add(Poly(d - grow), hole: true);
        }

        static void Extra(Raster g, Sight c, double o)
        {
            double t = c[SF.ExtraThick] + 2 * o, d = c[SF.ExtraOffset], z = c[SF.ExtraSize];
            int n = (int)c[SF.ExtraCount];
            switch (c.Shape)
            {
                case SightShape.None: return;
                case SightShape.Chevron: Stroke(g, t, -z, d + z, 0, d, z, d + z); break;
                case SightShape.Brackets:
                {
                    double e = d - z;
                    Stroke(g, t, -d, -e, -d, -d, -e, -d); Stroke(g, t, e, -d, d, -d, d, -e); Stroke(g, t, d, e, d, d, e, d); Stroke(g, t, -e, d, -d, d, -d, e);
                    break;
                }
                case SightShape.Box: Frame(g, 4, 45, Math.Abs(d) * Math.Sqrt(2), t / 2 * Math.Sqrt(2)); break;
                case SightShape.Diamond: Frame(g, 4, 0, Math.Abs(d), t / 2 * Math.Sqrt(2)); break;
                case SightShape.Triangle: Frame(g, 3, d < 0 ? 180 : 0, Math.Abs(d), t); break;
                case SightShape.Ticks:
                    for (int i = 0; i < n; i++) { double y = d + i * c[SF.ExtraSpacing], h = z / 2 * (1 - i * 0.5 / n); g.Add(Box(-h - t / 2, y - t / 2, h + t / 2, y + t / 2)); }
                    break;
                case SightShape.Arcs:
                {
                    double r = Math.Max(d, 0.5), ext = o / r * 180 / Math.PI;
                    for (int i = 0; i < n; i++) { double mid = 90 + i * 360.0 / n, half = Math.Min(180, z / 2 + ext); Arc(g, r, mid - half, mid + half, t); }
                    break;
                }
                case SightShape.Dots:
                    for (int i = 0; i < n; i++) { var p = At(d, i * 360.0 / n); Circle(g, p.X, p.Y, z / 2 + o); }
                    break;
                default:
                {
                    if (d <= 0 && c.Shape != SightShape.Petals) n = 1;
                    var one = Filled(c.Shape, z, g);
                    for (int i = 0; i < n; i++)
                    {
                        double a = i * 2 * Math.PI / n, cs = Math.Cos(a), sn = Math.Sin(a);
                        var pts = one.Select(p => new PointD(p.X * cs - (p.Y - d) * sn, p.X * sn + (p.Y - d) * cs)).ToArray();
                        g.Add(pts);
                        if (o <= 0) continue;
                        // grown by o all round: a band along every side and a round cap on every corner
                        for (int k = 0; k < pts.Length; k++)
                        {
                            PointD p = pts[k], q = pts[(k + 1) % pts.Length];
                            double l = Dist(p, q);
                            if (l > 1e-9)
                            {
                                double nx = -(q.Y - p.Y) / l * o, ny = (q.X - p.X) / l * o;
                                g.Add(new[] { new PointD(p.X + nx, p.Y + ny), new PointD(q.X + nx, q.Y + ny), new PointD(q.X - nx, q.Y - ny), new PointD(p.X - nx, p.Y - ny) });
                            }
                            Circle(g, p.X, p.Y, o);
                        }
                    }
                    break;
                }
            }
        }

        /// <summary>Filled shapes, pointing up.</summary>
        static List<PointD> Filled(SightShape shape, double R, Raster g)
        {
            var p = new List<PointD>();
            int steps = Math.Max(6, (int)Math.Ceiling(3 * Math.Sqrt(R * g.Scale)));
            void Curve(params double[] a)
            {
                for (int i = 0; i < steps; i++)
                {
                    double t = i / (double)steps, u = 1 - t, b0 = u * u * u, b1 = 3 * u * u * t, b2 = 3 * u * t * t, b3 = t * t * t;
                    p.Add(new PointD(a[0] * b0 + a[2] * b1 + a[4] * b2 + a[6] * b3, a[1] * b0 + a[3] * b1 + a[5] * b2 + a[7] * b3));
                }
            }
            void Quad(double x0, double y0, double cx, double cy, double x1, double y1) =>
                Curve(x0, y0, x0 + (cx - x0) * 2 / 3, y0 + (cy - y0) * 2 / 3, x1 + (cx - x1) * 2 / 3, y1 + (cy - y1) * 2 / 3, x1, y1);
            switch (shape)
            {
                case SightShape.Star: for (int k = 0; k < 10; k++) p.Add(At(k % 2 == 1 ? R * 0.45 : R, k * 36)); break;
                case SightShape.Sparkle:
                {
                    double k = R * 0.13;
                    Quad(0, -R, k, -k, R, 0); Quad(R, 0, k, k, 0, R); Quad(0, R, -k, k, -R, 0); Quad(-R, 0, -k, -k, 0, -R);
                    break;
                }
                case SightShape.Heart:
                {
                    double s = R / 2;
                    void H(params double[] a) => Curve(a.Select(x => x * s).ToArray());
                    H(0, .95, -.35, .62, -1.25, .05, -1.02, -.55); H(-1.02, -.55, -.8, -1.12, -.12, -1.08, 0, -.5);
                    H(0, -.5, .12, -1.08, .8, -1.12, 1.02, -.55); H(1.02, -.55, 1.25, .05, .35, .62, 0, .95);
                    break;
                }
                case SightShape.Petals:
                {
                    double w = R * 0.42;
                    Curve(0, 0, w, -R * .3, w * .95, -R * .86, w * .3, -R);
                    p.Add(new PointD(w * .3, -R)); p.Add(new PointD(0, -R * .84));
                    Curve(-w * .3, -R, -w * .95, -R * .86, -w, -R * .3, 0, 0);
                    break;
                }
            }
            return p;
        }

        // ---------------- animation ----------------

        /// <summary>Cycling the hue of white or grey does nothing, so those start from red.</summary>
        static Sight AnimBase(Sight c)
        {
            if (c.Anim != SightAnim.Rgb && c.Anim != SightAnim.Vortex) return c;
            var k = c.MainColor;
            return Math.Max(k.R, Math.Max(k.G, k.B)) - Math.Min(k.R, Math.Min(k.G, k.B)) < 48 ? c.Clone().With(SF.Color, 0xff3347) : c;
        }

        static double Ease(double x) => x * x * (3 - 2 * x);

        /// <summary>Two beats, then a rest.</summary>
        static double Heart(double t, double amt)
        {
            double big = amt / 2, small = amt * 0.3;
            if (t < 0.14) return 1 + big * Ease(t / 0.14);
            if (t < 0.28) return 1 + big * (1 - Ease((t - 0.14) / 0.14));
            if (t < 0.42) return 1 + small * Ease((t - 0.28) / 0.14);
            if (t < 0.70) return 1 + small * (1 - Ease((t - 0.42) / 0.28));
            return 1;
        }

        static double[] HueTurn(double deg)
        {
            double c = Math.Cos(deg * Math.PI / 180), s = Math.Sin(deg * Math.PI / 180);
            return new[]
            {
                .213 + c * .787 - s * .213, .715 - c * .715 - s * .715, .072 - c * .072 + s * .928,
                .213 - c * .213 + s * .143, .715 + c * .285 + s * .140, .072 - c * .072 - s * .283,
                .213 - c * .213 - s * .787, .715 - c * .715 + s * .715, .072 + c * .928 + s * .072,
            };
        }

        static double[] Flash(double bright, double sat)
        {
            double r = .213 * (1 - sat), g = .715 * (1 - sat), b = .072 * (1 - sat);
            return new[] { r + sat, g, b, r, g + sat, b, r, g, b + sat }.Select(x => x * bright).ToArray();
        }

        const int MaxFrames = 180;
        const long MaxBytes = 48L << 20;

        /// <summary>
        /// Everything the overlay plays, drawn ahead of time so playing it costs next to nothing. Safe on any thread.
        /// Returns null when cancelled.
        /// </summary>
        public static SightFrames Prepare(Sight c, double zoom, Func<bool> cancelled = null)
        {
            int W = Width(c, out _), size = Math.Max(1, (int)Math.Round(W * Math.Max(0.1, zoom)));
            var kind = c.Anim;
            // turning corners need a little more room
            int pad = kind == SightAnim.Spin || kind == SightAnim.Vortex || kind == SightAnim.Wobble ? (int)Math.Ceiling(size * 0.06) + 2 : 0;
            int cw = size + 2 * pad;
            double period = 1000 / c[SF.AnimSpeed];
            int n = kind == SightAnim.None ? 1 : (int)Math.Min(Math.Min(MaxFrames, Math.Max(2, Math.Round(period / 33))), Math.Max(1, MaxBytes / (cw * (long)cw * 4)));
            if (n < 2) return new SightFrames { Frames = new[] { Render(c, zoom) }, Period = 1000 };

            double amt = c[SF.AnimAmount] / 100, z = size / (double)W;
            // moving frames are taken from a double-size picture so they stay smooth
            bool moves = pad > 0 || kind == SightAnim.Pulse || kind == SightAnim.Heartbeat;
            var frames = new List<Bitmap>(n);
            var still = Draw(c, moves ? size * 2 : size);
            using (var big = moves ? still.ToBitmap() : null)
                for (int i = 0; i < n; i++)
                {
                    if (cancelled != null && cancelled()) { frames.ForEach(f => f.Dispose()); return null; }
                    double t = i / (double)n, wave = (1 - Math.Cos(2 * Math.PI * t)) / 2;
                    double turn = 0, grow = 1, alpha = 1; int dx = 0, dy = 0;
                    double[] tone = null;
                    switch (kind)
                    {
                        case SightAnim.Rgb: tone = HueTurn(t * 360); break;
                        case SightAnim.Spin: turn = t * 360; break;
                        case SightAnim.Vortex: turn = t * 360; tone = HueTurn(t * 360); break;
                        case SightAnim.Pulse: grow = 1 + amt / 2 * wave; break;
                        case SightAnim.Heartbeat: grow = Heart(t, amt); break;
                        case SightAnim.Breathe: alpha = 1 - amt * 0.85 * wave; break;
                        case SightAnim.Blink: alpha = t < 0.5 ? 1 : 1 - amt * 0.9; break;
                        case SightAnim.Wobble: turn = Math.Sin(t * Math.PI * 2) * (4 + amt * 36); break;
                        case SightAnim.Strobe: { double f = t < 0.1 ? 1 : t < 0.16 ? 1 - (t - 0.1) / 0.06 : 0; if (f > 0) tone = Flash(1 + amt * 1.6 * f, 1 - 0.65 * f); break; }
                        case SightAnim.Glitch:
                        {
                            int j = Math.Max(1, (int)Math.Round((0.5 + amt * 2.5) * z));
                            if (t >= 0.62 && t < 0.66) { dx = j; tone = HueTurn(90); }
                            else if (t >= 0.66 && t < 0.70) { dx = -j; tone = HueTurn(200); }
                            else if (t >= 0.84 && t < 0.86) { dy = j; tone = HueTurn(300); }
                            break;
                        }
                    }
                    Pixels p;
                    if (moves || dx != 0 || dy != 0)
                        using (var b = new Bitmap(cw, cw, PixelFormat.Format32bppPArgb))
                        {
                            using (var g = Graphics.FromImage(b))
                            using (var src = moves ? null : still.ToBitmap())
                            {
                                g.PixelOffsetMode = PixelOffsetMode.Half;
                                g.InterpolationMode = moves ? InterpolationMode.HighQualityBilinear : InterpolationMode.NearestNeighbor;
                                g.TranslateTransform(cw / 2f + dx, cw / 2f + dy);
                                g.RotateTransform((float)turn);
                                g.ScaleTransform((float)grow, (float)grow);
                                g.DrawImage(src ?? big, new RectangleF(-size / 2f, -size / 2f, size, size), new RectangleF(0, 0, (src ?? big).Width, (src ?? big).Height), GraphicsUnit.Pixel);
                            }
                            p = new Pixels(b);
                        }
                    else { p = new Pixels(size, size); p.Over(still, alpha); }
                    if (tone != null) p.Recolor(tone);
                    if (kind == SightAnim.Flare && wave > 0.001)
                        for (int k = 0; k < 2; k++)
                        {
                            var lit = p.Halo((2 + amt * 8) * wave * z / 2, c.MainColor, wave);
                            lit.Over(p);
                            p = lit;
                        }
                    frames.Add(p.ToBitmap());
                }
            return new SightFrames { Frames = frames.ToArray(), Period = period };
        }
    }
}
