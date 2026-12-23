using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;

namespace Vivid
{
    /// <summary>What's behind the window's panels.</summary>
    public sealed class BackdropSettings
    {
        /// <summary>One of <see cref="Backdrops.All"/>, or "media" for a file of yours.</summary>
        public string Kind { get; set; } = "";
        /// <summary>Colors come from the app's theme.</summary>
        public bool ThemeColors { get; set; } = true;
        public int ColorA { get; set; } = 0x65E4C4;
        public int ColorB { get; set; } = 0x4A7DFF;
        public int ColorC { get; set; } = 0xB07CFF;
        /// <summary>All in percent.</summary>
        public int Speed { get; set; } = 100;
        public int Detail { get; set; } = 100;
        public int Strength { get; set; } = 75;
        public int Stars { get; set; } = 60;
        /// <summary>Moves with the mouse, and clicks make ripples.</summary>
        public bool React { get; set; } = true;
        /// <summary>A picture, GIF or video.</summary>
        public string File { get; set; } = "";
        public bool Drift { get; set; } = true;

        public BackdropSettings Clone() => (BackdropSettings)MemberwiseClone();
        public bool SameAs(BackdropSettings o) => Kind == o.Kind && ThemeColors == o.ThemeColors && (ThemeColors || (ColorA == o.ColorA && ColorB == o.ColorB && ColorC == o.ColorC))
            && Speed == o.Speed && Detail == o.Detail && Strength == o.Strength && Stars == o.Stars && React == o.React && File == o.File && Drift == o.Drift;

        public void Sanitize()
        {
            File = File ?? "";
            if (Kind != "media" && !Backdrops.All.Any(b => b.Id == Kind)) Kind = "nebula";
            if (Kind == "media" && File.Length == 0) Kind = "nebula";
            ColorA &= 0xFFFFFF; ColorB &= 0xFFFFFF; ColorC &= 0xFFFFFF;
            Speed = Math.Max(0, Math.Min(300, Speed)); Detail = Math.Max(50, Math.Min(250, Detail)); Strength = Math.Max(10, Math.Min(100, Strength)); Stars = Math.Max(0, Math.Min(100, Stars));
        }
    }

    public sealed class SavedBackdrop { public string Name { get; set; } = ""; public BackdropSettings Look { get; set; } = new BackdropSettings(); }

    public sealed class Backdrop
    {
        public string Id, Name, Shader;
        /// <summary>One of <see cref="Backdrops.Groups"/>.</summary>
        public string Group => Backdrops.GroupOf(Id);
        /// <summary>Share of the window's pixels it's drawn at. Soft ones don't need all of them.</summary>
        public float Scale = 0.5f;
        /// <summary>Has room for the extra layer of stars.</summary>
        public bool Sky;
        /// <summary>Colors that suit it, when it doesn't follow the theme.</summary>
        public int A, B, C;
    }

    public static class Backdrops
    {
        static Backdrop N(string id, string name, string shader, float scale, bool sky, int a, int b, int c) => new Backdrop { Id = id, Name = name, Shader = "PS_" + shader, Scale = scale, Sky = sky, A = a, B = b, C = c };

        public static readonly Backdrop[] All =
        {
            N("mesh", "Soft colors", "Mesh", 0.35f, false, 0x7C8CFF, 0xFF8FB8, 0xFFC890),
            N("glass", "Ribbed glass", "Glass", 0.9f, false, 0x4F7BFF, 0xB26BFF, 0xFF8A6B),
            N("dunes", "Dunes", "Dunes", 1, false, 0xFFAE7A, 0xB85C8E, 0xFFE0B0),
            N("horizon", "Horizon", "Horizon", 1, false, 0x6FB8FF, 0x4A5CFF, 0xFFB27A),
            N("halo", "Halo", "Halo", 0.9f, false, 0x8FA8FF, 0xE27BFF, 0x7BF0FF),
            N("bokeh", "Bokeh", "Bokeh", 0.6f, false, 0xFFB56B, 0xFF6FA0, 0x7FC4FF),
            N("waves", "Paper waves", "Waves", 1, false, 0x7FD8E8, 0x3C6FD0, 0xF4E6D0),
            N("dots", "Dot wave", "Dots", 1, false, 0x9FB4FF, 0x4E5BB8, 0xFFFFFF),
            N("blossom", "Cherry blossom", "Blossom", 1, false, 0xFF9CC0, 0x9A7BFF, 0xFFD6E4),
            N("city", "Night city", "City", 1, false, 0x7C9CFF, 0x5B4FC8, 0xFFD08A),
            N("orbits", "Orbits", "Orbits", 1, true, 0x9CC4FF, 0x8F7BFF, 0xFFD29A),
            N("beams", "Light beams", "Beams", 0.6f, false, 0xA8D8FF, 0x4F6FE0, 0xFFF0D0),
            N("hole", "Black hole", "Hole", 1, false, 0xFF9A4D, 0xB2452E, 0xFFE2B8),
            N("meteors", "Meteor shower", "Meteors", 1, false, 0x9CC8FF, 0x5A63D8, 0xFFFFFF),
            N("clouds", "Above the clouds", "Clouds", 0.7f, false, 0xFFA58C, 0x7A6BD8, 0xFFE0B8),
            N("fireflies", "Fireflies", "Fireflies", 1, false, 0x5FB8A0, 0x3A7A78, 0xE8F27A),
            N("bubbles", "Bubbles", "Bubbles", 1, false, 0x6FE0FF, 0x2F6FD8, 0xFFFFFF),
            N("lava", "Lava lamp", "Lava", 0.8f, false, 0xFF6A3D, 0xE0348A, 0xFFC04D),
            N("hex", "Honeycomb", "Hex", 1, false, 0x5FD0FF, 0x3458C8, 0xFFFFFF),
            N("links", "Constellation", "Links", 1, false, 0x8FC8FF, 0xA88BFF, 0xFFFFFF),
            N("poly", "Low poly", "Poly", 1, false, 0x5FA8FF, 0xA45CFF, 0x5FF0D8),
            N("marble", "Marble", "Marble", 0.8f, false, 0x8E9AA8, 0x55606E, 0xF0C46A),
            N("code", "Digital rain", "Code", 1, false, 0x5CF0A0, 0x1E8F6A, 0xE8FFF4),
            N("tunnel", "Tunnel", "Tunnel", 1, false, 0x6FC4FF, 0x8A5CFF, 0xFF8AD0),
            N("nebula", "Nebula", "Nebula", 0.5f, true, 0xE05CFF, 0x3A5BFF, 0xFF7A6B),
            N("galaxy", "Galaxy", "Galaxy", 0.75f, true, 0x7FA8FF, 0xB05CFF, 0xFF6FA8),
            N("aurora", "Northern lights", "Aurora", 0.7f, true, 0x4DFFB0, 0x37C6FF, 0xB66BFF),
            N("stars", "Star flight", "Stars", 1, false, 0x8FC4FF, 0xB78BFF, 0xFFFFFF),
            N("metal", "Liquid metal", "Metal", 0.6f, false, 0xAEB9C6, 0x5B6B86, 0xDDE8FF),
            N("ink", "Ink", "Ink", 0.6f, false, 0x3E6BFF, 0xE0408F, 0xFFD0A0),
            N("water", "Water", "Water", 0.7f, false, 0x38D6E8, 0x1C6FD8, 0xE4FBFF),
            N("flow", "Flow", "Flow", 1, false, 0x65E4C4, 0x4A7DFF, 0xB07CFF),
            N("silk", "Silk", "Silk", 0.6f, false, 0xC04BFF, 0xFF5C8A, 0xFFC27A),
            N("embers", "Embers", "Embers", 0.85f, false, 0xFF7A2E, 0xD2281E, 0xFFD27A),
            N("snow", "Snowfall", "Snow", 1, false, 0xA9D4FF, 0x6C93C8, 0xFFFFFF),
            N("rain", "Rain on glass", "Rain", 0.85f, false, 0xFFB45C, 0x4DA3FF, 0xFF5C7A),
            N("grid", "Neon grid", "Grid", 1, true, 0xFF4FA8, 0x6B3BFF, 0xFFC24D),
            N("contours", "Contour map", "Contours", 1, false, 0x65E4C4, 0x2E6F8E, 0xE8FFF8),
            N("still", "Still", "Still", 0.5f, false, 0x65E4C4, 0x207C87, 0x38BDBB),
        };
        public static readonly string[] Groups = { "Clean", "Space", "Scenes", "Abstract" };
        internal static string GroupOf(string id)
        {
            switch (id)
            {
                case "mesh": case "glass": case "halo": case "waves": case "dots": case "bokeh": case "beams": case "still": case "lava": case "marble": return "Clean";
                case "nebula": case "galaxy": case "stars": case "horizon": case "orbits": case "hole": case "meteors": case "links": return "Space";
                case "dunes": case "blossom": case "city": case "aurora": case "snow": case "rain": case "water": case "embers": case "clouds": case "fireflies": case "bubbles": return "Scenes";
                default: return "Abstract";
            }
        }
        /// <summary>For "a new one every day" or every start. Returns whether it changed.</summary>
        public static bool Next(LookSettings l, DateTime now, Random r)
        {
            string day = now.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture); if (l.Shuffle == 0 || l.Shuffle == 2 && l.Shuffled == day) return false; bool first = l.Shuffled.Length == 0; l.Shuffled = day; if (first) return false; // starts tomorrow, or with the next start
            var pool = All.Where(b => b.Id != "still" && b.Id != l.Backdrop.Kind).ToArray(); var d = pool[r.Next(pool.Length)]; l.Backdrop.Kind = d.Id; if (!l.Backdrop.ThemeColors) { l.Backdrop.ColorA = d.A; l.Backdrop.ColorB = d.B; l.Backdrop.ColorC = d.C; } return true;
        }

        public static readonly Backdrop Media = N("media", "Your own", "Media", 1, false, 0, 0, 0);
        public static Backdrop Find(string id) => id == "media" ? Media : All.FirstOrDefault(b => b.Id == id) ?? All[0];
        public static bool Moves(BackdropSettings b) => b.Kind != "still" && (b.Speed > 0 || b.Kind == "media");

        public static Color Rgb(int c) => Color.FromArgb(255, (c >> 16) & 255, (c >> 8) & 255, c & 255);

        /// <summary>The three colors it's drawn in.</summary>
        public static Color[] ColorsOf(BackdropSettings b)
        {
            if (!b.ThemeColors) return new[] { Rgb(b.ColorA), Rgb(b.ColorB), Rgb(b.ColorC) };
            if (b.Kind == "still") return new[] { Theme.Accent, Theme.Cyan, Theme.AccentEnd };
            // the accent, its neighbor on the color wheel, and a contrasting glow
            return new[] { Theme.Accent, Looks.Turn(Theme.Accent, 52, 0.95), Looks.Turn(Theme.Accent, 118, 1.0) };
        }

        static readonly string[] Pictures = { ".jpg", ".jpeg", ".png", ".bmp" }, Videos = { ".mp4", ".mov", ".m4v", ".wmv", ".avi", ".mkv", ".webm" };
        public static bool IsVideo(string f) => Videos.Contains(Path.GetExtension(f).ToLowerInvariant());
        public static bool IsGif(string f) => Path.GetExtension(f).Equals(".gif", StringComparison.OrdinalIgnoreCase);
        public const string FileFilter = "Pictures, GIFs and videos|*.jpg;*.jpeg;*.png;*.bmp;*.gif;*.mp4;*.mov;*.m4v;*.wmv;*.avi;*.mkv;*.webm|All files (*.*)|*.*";

        /// <summary>A new look nobody has picked: random background, colors that go together, sensible settings.</summary>
        public static BackdropSettings Surprise(Random r, string not)
        {
            var pool = All.Where(b => b.Id != "still" && b.Id != not).ToArray(); var k = pool[r.Next(pool.Length)];
            double h = r.NextDouble() * 360, step = new[] { 28, 52, 120, 180, 210 }[r.Next(5)];
            int C(double hue, double s, double v) => Theme.HueColor(hue, s, v).ToArgb() & 0xFFFFFF;
            return new BackdropSettings { Kind = k.Id, ThemeColors = false, ColorA = C(h, .45 + r.NextDouble() * .4, 1), ColorB = C(h + step, .5 + r.NextDouble() * .4, .9), ColorC = C(h + step * 2, .3 + r.NextDouble() * .4, 1), Speed = 70 + r.Next(9) * 10, Detail = 80 + r.Next(8) * 10, Strength = 75, Stars = 40 + r.Next(5) * 10 };
        }
    }
}
