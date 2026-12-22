using System;

namespace Vivid
{
    /// <summary>
    /// Pure math: turns FilterValues into a 5x5 screen color matrix and 256-entry gamma curves.
    /// All work happens on display-encoded RGB in [0,1], the same space the old driver filters used.
    /// </summary>
    public static class ColorMath
    {
        // Rec.709 luma weights (also used by the SVG/CSS hue-rotate and saturate filters).
        const double LR = 0.2126, LG = 0.7152, LB = 0.0722;

        /// <summary>3x3 linear part (column-vector form: out = A * in) and per-channel offset.</summary>
        public static void BuildAffine(FilterValues v, double[,] a, double[] offset)
        {
            var s = Saturation(v.Saturation);
            var h = HueRotation(v.Hue);
            var hs = Mul(h, s);
            var k = Balance(v.Temperature, v.Tint);
            double c = v.Contrast;
            var m = new double[3, 3];
            for (int i = 0; i < 3; i++)
                for (int j = 0; j < 3; j++)
                    m[i, j] = c * k[i] * hs[i, j];
            // Colour vision correction goes last. It leaves greys alone, so the offset below stays the same.
            if (assist != null) m = Mul(assist, m);
            Array.Copy(m, a, 9);
            double o = 0.5 * (1 - c) + v.Brightness;
            offset[0] = offset[1] = offset[2] = o;
        }

        /// <summary>
        /// Matrix in the layout MagSetFullscreenColorEffect expects: a row vector [r g b a 1] is
        /// multiplied by the matrix, so row i holds how input channel i feeds each output and
        /// row 4 holds the offsets.
        /// </summary>
        public static float[] BuildMagMatrix(FilterValues v)
        {
            var a = new double[3, 3];
            var off = new double[3];
            BuildAffine(v, a, off);
            var m = new float[25];
            for (int i = 0; i < 3; i++)
                for (int j = 0; j < 3; j++)
                    m[i * 5 + j] = (float)a[j, i];
            m[3 * 5 + 3] = 1f;
            for (int j = 0; j < 3; j++) m[4 * 5 + j] = (float)off[j];
            m[4 * 5 + 4] = 1f;
            return m;
        }

        public static float[] Identity()
        {
            var m = new float[25];
            for (int i = 0; i < 5; i++) m[i * 5 + i] = 1f;
            return m;
        }

        /// <summary>Applies the full filter (matrix part, then the night-vision curve) to one pixel. Used for previews/tests.</summary>
        public static void ApplyToPixel(FilterValues v, double r, double g, double b, out double ro, out double go, out double bo)
        {
            var a = new double[3, 3];
            var off = new double[3];
            BuildAffine(v, a, off);
            double[] inp = { r, g, b };
            double[] outp = new double[3];
            for (int i = 0; i < 3; i++)
            {
                double x = off[i];
                for (int j = 0; j < 3; j++) x += a[i, j] * inp[j];
                outp[i] = ToneCurve(Clamp01(x), v);
            }
            ro = outp[0]; go = outp[1]; bo = outp[2];
        }

        /// <summary>Shadow lift used by "Night vision": a gamma curve x^(1/nv). nv = 1 is identity.</summary>
        public static double NightCurve(double x, double nv)
        {
            if (nv <= 1.0001) return x;
            return Math.Pow(Clamp01(x), 1.0 / nv);
        }

        /// <summary>Night vision, then shadows and highlights: everything that is a curve.</summary>
        public static double ToneCurve(double x, FilterValues v)
        {
            double y = NightCurve(x, v.NightVision);
            double add = 0;
            // Each bump only moves its own end of the range and is zero at black and white. The limits keep the
            // curve rising with both sliders at their extremes (Windows refuses ramps that go down).
            if (v.Shadows != 0) add += Lift(v.Shadows / 100) * y * (1 - y) * (1 - y) * (1 - y);
            if (v.Highlights != 0) add -= Lift(-v.Highlights / 100) * (1 - y) * y * y * y;
            return add == 0 ? y : Clamp01(y + add);
        }

        static double Lift(double s) => s >= 0 ? 1.8 * s : 0.9 * s;

        /// <summary>Red, green and blue strength for a temperature and tint, keeping greys equally bright.</summary>
        public static double[] Balance(double temperature, double tint)
        {
            double t = temperature / 100, n = tint / 100;
            double r = (1 + 0.20 * t) * (1 + 0.06 * n), g = (1 + 0.02 * t) * (1 - 0.12 * n), b = (1 - 0.26 * t) * (1 + 0.06 * n);
            double l = LR * r + LG * g + LB * b;
            return new[] { r / l, g / l, b / l };
        }

        // ---------------- colour vision ----------------

        static double[,] assist;
        /// <summary>Changes whenever the correction does (cache keys).</summary>
        public static string AssistKey { get; private set; } = "";

        /// <summary>Sets the colour vision correction used by every filter and preview.</summary>
        public static void SetAssist(ColorVision mode, double strength)
        {
            strength = Clamp01(strength);
            assist = mode == ColorVision.Off || strength <= 0 ? null : Daltonize(mode, strength);
            AssistKey = assist == null ? "" : (int)mode + ":" + strength.ToString("F2", System.Globalization.CultureInfo.InvariantCulture);
        }

        /// <summary>How a colour looks to someone who is fully colour-blind in one cone (Machado et al. 2009).</summary>
        public static double[,] Simulate(ColorVision mode)
        {
            switch (mode)
            {
                case ColorVision.RedWeak: return new[,] { { 0.152286, 1.052583, -0.204868 }, { 0.114503, 0.786281, 0.099216 }, { -0.003882, -0.048116, 1.051998 } };
                case ColorVision.GreenWeak: return new[,] { { 0.367322, 0.860646, -0.227968 }, { 0.280085, 0.672501, 0.047413 }, { -0.011820, 0.042940, 0.968881 } };
                case ColorVision.BlueWeak: return new[,] { { 1.255528, -0.076749, -0.178779 }, { -0.078411, 0.930809, 0.147602 }, { 0.004733, 0.691367, 0.303900 } };
                default: return new[,] { { 1.0, 0, 0 }, { 0, 1.0, 0 }, { 0, 0, 1.0 } };
            }
        }

        /// <summary>Takes the difference that person can't see and moves it into colours they can.</summary>
        public static double[,] Daltonize(ColorVision mode, double strength)
        {
            var sim = Simulate(mode);
            var lost = new double[3, 3];
            for (int i = 0; i < 3; i++) for (int j = 0; j < 3; j++) lost[i, j] = (i == j ? 1 : 0) - sim[i, j];
            var move = mode == ColorVision.BlueWeak
                ? new[,] { { 1.0, 0, 0.7 }, { 0, 1.0, 0.7 }, { 0, 0, 0 } }
                : new[,] { { 0.0, 0, 0 }, { 0.7, 1.0, 0 }, { 0.7, 0, 1.0 } };
            var add = Mul(move, lost);
            for (int i = 0; i < 3; i++) for (int j = 0; j < 3; j++) add[i, j] = (i == j ? 1 : 0) + strength * add[i, j];
            return add;
        }

        /// <summary>
        /// Gamma-ramp transfer function. In matrix mode only the curves live here; in gamma mode colour balance,
        /// brightness and contrast are folded in as well (same order as matrix mode).
        /// </summary>
        public static double RampValue(double x, FilterValues v, bool includeToneControls, double gain = 1)
        {
            double y = x;
            if (includeToneControls)
                y = Clamp01(v.Contrast * (gain * x - 0.5) + 0.5 + v.Brightness);
            return ToneCurve(y, v);
        }

        /// <summary>Builds a 3x256 ramp (R, G, B) blended between identity (t=0) and the full effect (t=1).</summary>
        public static ushort[] BuildRamp(FilterValues v, bool includeToneControls, double strength)
        {
            var ramp = new ushort[768];
            var gain = Balance(v.Temperature, v.Tint);
            for (int c = 0; c < 3; c++)
                for (int i = 0; i < 256; i++)
                {
                    double x = i / 255.0;
                    double y = RampValue(x, v, includeToneControls, gain[c]);
                    y = x + (y - x) * strength;
                    int val = (int)Math.Round(Clamp01(y) * 65535.0);
                    ramp[c * 256 + i] = (ushort)Math.Max(0, Math.Min(65535, val));
                }
            // Windows rejects ramps that are not monotonic.
            for (int c = 0; c < 3; c++)
                for (int i = 1; i < 256; i++)
                    if (ramp[c * 256 + i] < ramp[c * 256 + i - 1]) ramp[c * 256 + i] = ramp[c * 256 + i - 1];
            return ramp;
        }

        public static ushort[] IdentityRamp()
        {
            var ramp = new ushort[768];
            for (int i = 0; i < 256; i++)
            {
                ushort u = (ushort)(i * 257);
                ramp[i] = ramp[256 + i] = ramp[512 + i] = u;
            }
            return ramp;
        }

        public static bool RampIsIdentity(FilterValues v, bool includeToneControls)
        {
            if (v.NightVision > 1.0001 || Math.Abs(v.Shadows) > 1e-6 || Math.Abs(v.Highlights) > 1e-6) return false;
            if (!includeToneControls) return true;
            return Math.Abs(v.Temperature) < 1e-6 && Math.Abs(v.Tint) < 1e-6 && Math.Abs(v.Brightness) < 1e-6 && Math.Abs(v.Contrast - 1) < 1e-6;
        }

        public static double[,] Saturation(double s)
        {
            double r = (1 - s) * LR, g = (1 - s) * LG, b = (1 - s) * LB;
            return new double[,]
            {
                { r + s, g, b },
                { r, g + s, b },
                { r, g, b + s },
            };
        }

        /// <summary>Luminance-preserving hue rotation (same coefficients as the SVG hueRotate filter).</summary>
        public static double[,] HueRotation(double degrees)
        {
            double rad = degrees * Math.PI / 180.0;
            double cos = Math.Cos(rad), sin = Math.Sin(rad);
            return new double[,]
            {
                { 0.213 + cos * 0.787 - sin * 0.213, 0.715 - cos * 0.715 - sin * 0.715, 0.072 - cos * 0.072 + sin * 0.928 },
                { 0.213 - cos * 0.213 + sin * 0.143, 0.715 + cos * 0.285 + sin * 0.140, 0.072 - cos * 0.072 - sin * 0.283 },
                { 0.213 - cos * 0.213 - sin * 0.787, 0.715 - cos * 0.715 + sin * 0.715, 0.072 + cos * 0.928 + sin * 0.072 },
            };
        }

        static double[,] Mul(double[,] x, double[,] y)
        {
            var r = new double[3, 3];
            for (int i = 0; i < 3; i++)
                for (int j = 0; j < 3; j++)
                {
                    double s = 0;
                    for (int k = 0; k < 3; k++) s += x[i, k] * y[k, j];
                    r[i, j] = s;
                }
            return r;
        }

        public static double Clamp01(double x) => x < 0 ? 0 : (x > 1 ? 1 : x);
    }
}
