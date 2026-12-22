using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading;

namespace Vivid
{
    /// <summary>
    /// Decides day or night from brightness readings. It has to stay dark (or light) for a few seconds before it
    /// switches, and there's a gap between the two limits, so walking past a dark doorway or lighting a torch
    /// doesn't make the picture jump. Pure logic, so it's tested on its own.
    /// </summary>
    public sealed class NightDetector
    {
        public const double DarkMs = 3500, LightMs = 2500;
        double darkSince = -1, lightSince = -1;
        bool held;

        public bool IsNight { get; private set; }
        /// <summary>Last brightness, 0–1. Negative when there hasn't been a reading.</summary>
        public double Level { get; private set; } = -1;

        /// <summary>Below this it's night. Sensitivity 0–100; higher switches earlier at dusk.</summary>
        public static double DarkBelow(int sensitivity) => 0.03 + 0.14 * Math.Max(0, Math.Min(100, sensitivity)) / 100.0;
        public static double LightAbove(int sensitivity) => DarkBelow(sensitivity) * 1.5 + 0.02;

        /// <summary>You picked a profile yourself: leave it alone until it has been light again.</summary>
        public void Hold() { held = true; IsNight = false; darkSince = lightSince = -1; }

        /// <summary>Back from a break (alt-tab): start counting dark or light seconds from scratch.</summary>
        public void Resume() { darkSince = lightSince = -1; }

        public void Reset() { held = false; IsNight = false; darkSince = lightSince = -1; Level = -1; }

        /// <summary>One brightness reading at time t (ms). Returns true when day or night changed.</summary>
        public bool Feed(double level, int sensitivity, double t)
        {
            if (double.IsNaN(level)) return false; // nothing useful on screen (loading, blank)
            Level = level;
            bool dark = level < DarkBelow(sensitivity), light = level > LightAbove(sensitivity);
            if (!dark) darkSince = -1; else if (darkSince < 0) darkSince = t;
            if (!light) lightSince = -1; else if (lightSince < 0) lightSince = t;

            if (light && t - lightSince >= LightMs)
            {
                held = false;
                if (IsNight) { IsNight = false; return true; }
            }
            if (!IsNight && !held && dark && t - darkSince >= DarkMs) { IsNight = true; return true; }
            return false;
        }
    }

    /// <summary>
    /// Reads how bright the game looks: three thin lines across the screen, every couple of seconds, on a
    /// background thread. It never sits between you and the game, and nothing is kept.
    /// </summary>
    public sealed class ScreenSampler : IDisposable
    {
        // Heights on screen: sky, horizon and ground. Rust's own bars at the bottom are left out.
        static readonly double[] Lines = { 0.14, 0.38, 0.60 };
        const int Thick = 2;
        int busy;
        Bitmap bmp;

        /// <summary>Reads the monitor and hands the brightness (0–1, NaN = nothing to see) to done, off the UI thread.</summary>
        public void Read(Rectangle screen, Action<double> done)
        {
            if (Interlocked.CompareExchange(ref busy, 1, 0) != 0) return; // the last one is still going
            ThreadPool.QueueUserWorkItem(_ =>
            {
                double v = double.NaN;
                try { v = Measure(screen); } catch { } // e.g. the lock screen
                finally { Interlocked.Exchange(ref busy, 0); }
                done(v);
            });
        }

        double Measure(Rectangle screen)
        {
            int w = screen.Width, h = Lines.Length * Thick;
            if (w < 16 || screen.Height < 16) return double.NaN;
            if (bmp == null || bmp.Width != w) { bmp?.Dispose(); bmp = new Bitmap(w, h, PixelFormat.Format32bppRgb); }
            using (var g = Graphics.FromImage(bmp))
                for (int i = 0; i < Lines.Length; i++)
                    g.CopyFromScreen(screen.X, screen.Y + (int)(screen.Height * Lines[i]), 0, i * Thick, new Size(w, Thick), CopyPixelOperation.SourceCopy);
            var d = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
            var px = new byte[d.Stride * h];
            Marshal.Copy(d.Scan0, px, 0, px.Length);
            bmp.UnlockBits(d);
            return Brightness(px, w * h);
        }

        /// <summary>
        /// Brightness of BGRx pixels: the level 60% of them are below, so a torch, the moon or a lit window
        /// doesn't count as daylight. NaN for a flat picture (a loading screen, or a game that hides itself).
        /// </summary>
        public static double Brightness(byte[] px, int count)
        {
            var hist = new int[256];
            int min = 255, max = 0, n = 0;
            for (int i = 0; i < count; i += 3)
            {
                int o = i * 4;
                int y = (px[o] * 18 + px[o + 1] * 183 + px[o + 2] * 55) >> 8;
                hist[y]++; n++;
                if (y < min) min = y; if (y > max) max = y;
            }
            if (n == 0 || max - min <= 2) return double.NaN;
            int want = (int)(n * 0.6), seen = 0;
            for (int y = 0; y < 256; y++) { seen += hist[y]; if (seen > want) return y / 255.0; }
            return 1;
        }

        public void Dispose() { if (busy == 0) bmp?.Dispose(); }
    }
}
