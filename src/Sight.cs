using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace Vivid
{
    /// <summary>Every setting of a crosshair. The order is the file format of assets/crosshairs.gz: only add at the end.</summary>
    public enum SF
    {
        Color, Opacity, Scale, Rotation,
        LinesOn, LinesLen, LinesThick, LinesGap, LinesTop, LinesRight, LinesBottom, LinesLeft, LinesRound, LinesRotation, LinesColor, LinesOpacity,
        DotOn, DotSize, DotShape, DotColor, DotOpacity,
        RingOn, RingRadius, RingThick, RingSegments, RingGap, RingRotation, RingColor, RingOpacity,
        ExtraType, ExtraSize, ExtraThick, ExtraOffset, ExtraCount, ExtraSpacing, ExtraColor, ExtraOpacity,
        OutlineOn, OutlineThick, OutlineColor, OutlineOpacity,
        GlowOn, GlowSize, GlowColor, GlowOpacity,
        AnimType, AnimSpeed, AnimAmount
    }

    public enum SightShape { None, Chevron, Brackets, Box, Diamond, Triangle, Ticks, Arcs, Dots, Star, Heart, Sparkle, Petals }
    public enum SightAnim { None, Rgb, Pulse, Breathe, Spin, Flare, Blink, Wobble, Heartbeat, Strobe, Glitch, Vortex }

    /// <summary>
    /// One crosshair design. Same model, limits and share codes (XHS1-…) as Fjord Sight, so designs move between them.
    /// Values are numbers: colors are 0xRRGGBB (-1 = same as the main color), switches 0 or 1, choices an index.
    /// </summary>
    public sealed class Sight
    {
        public sealed class Field
        {
            public string Path, Group, Name; public char Kind; public double Min, Max, Default; public string[] Options;
        }

        static readonly string[] Dots = { "circle", "square", "diamond" };
        static readonly string[] Shapes = Enum.GetNames(typeof(SightShape)).Select(x => x.ToLowerInvariant()).ToArray();
        static readonly string[] Anims = Enum.GetNames(typeof(SightAnim)).Select(x => x.ToLowerInvariant()).ToArray();

        static Field N(string p, double def, double min, double max) => Make(p, 'n', def, min, max);
        static Field I(string p, double def, double min, double max) => Make(p, 'i', def, min, max);
        static Field B(string p, bool def) => Make(p, 'b', def ? 1 : 0, 0, 1);
        static Field C(string p, int def) => Make(p, 'c', def, 0, 0xFFFFFF);
        static Field Same(string p) => Make(p, 'C', -1, -1, 0xFFFFFF);
        static Field E(string p, string[] options, int def) { var f = Make(p, 'e', def, 0, options.Length - 1); f.Options = options; return f; }
        static Field Make(string p, char kind, double def, double min, double max)
        {
            int dot = p.IndexOf('.');
            return new Field { Path = p, Group = dot < 0 ? null : p.Substring(0, dot), Name = p.Substring(dot + 1), Kind = kind, Default = def, Min = min, Max = max };
        }

        /// <summary>In the order of <see cref="SF"/>.</summary>
        public static readonly Field[] Fields =
        {
            C("color", 0x3dff7a), N("opacity", 1, 0.05, 1), N("scale", 1, 0.25, 6), N("rotation", 0, -360, 360),
            B("lines.on", true), N("lines.len", 7, 0, 60), N("lines.thick", 2, 0.5, 12), N("lines.gap", 4, -10, 40),
            B("lines.top", true), B("lines.right", true), B("lines.bottom", true), B("lines.left", true), B("lines.round", false),
            N("lines.rotation", 0, -360, 360), Same("lines.color"), N("lines.opacity", 1, 0, 1),
            B("dot.on", false), N("dot.size", 2, 0.5, 20), E("dot.shape", Dots, 0), Same("dot.color"), N("dot.opacity", 1, 0, 1),
            B("ring.on", false), N("ring.radius", 12, 1, 60), N("ring.thick", 1.5, 0.5, 10), I("ring.segments", 0, 0, 32), N("ring.gap", 0, 0, 120),
            N("ring.rotation", 0, -360, 360), Same("ring.color"), N("ring.opacity", 1, 0, 1),
            E("extra.type", Shapes, 0), N("extra.size", 6, 0.5, 170), N("extra.thick", 1.5, 0.5, 8), N("extra.offset", 8, -10, 60), I("extra.count", 3, 1, 16),
            N("extra.spacing", 4, 0.5, 20), Same("extra.color"), N("extra.opacity", 1, 0, 1),
            B("outline.on", true), N("outline.thick", 1, 0.5, 6), C("outline.color", 0), N("outline.opacity", 1, 0, 1),
            B("glow.on", false), N("glow.size", 4, 0.5, 20), Same("glow.color"), N("glow.opacity", 0.8, 0.05, 1),
            E("anim.type", Anims, 0), N("anim.speed", 0.5, 0.05, 4), N("anim.amount", 50, 0, 100),
        };

        readonly double[] v = new double[Fields.Length];

        public Sight() { for (int i = 0; i < v.Length; i++) v[i] = Fields[i].Default; }
        public Sight Clone() { var s = new Sight(); Array.Copy(v, s.v, v.Length); return s; }

        public double this[SF f]
        {
            get => v[(int)f];
            set => v[(int)f] = Clean(Fields[(int)f], value);
        }

        static double Clean(Field f, double x)
        {
            if (double.IsNaN(x) || double.IsInfinity(x)) return f.Default;
            x = Math.Max(f.Min, Math.Min(f.Max, x));
            return f.Kind == 'n' ? Math.Floor(x * 1000 + 0.5) / 1000 : Math.Floor(x + 0.5);
        }

        public bool Is(SF f) => v[(int)f] != 0;
        public Sight With(SF f, double x) { this[f] = x; return this; }
        public SightShape Shape => (SightShape)(int)this[SF.ExtraType];
        public SightAnim Anim => (SightAnim)(int)this[SF.AnimType];
        public Color MainColor => ColorOf(SF.Color);
        /// <summary>A part's color, or the main one when it follows that.</summary>
        public Color ColorOf(SF f)
        {
            int n = (int)this[f];
            if (n < 0) n = (int)this[SF.Color];
            return Color.FromArgb(255, (n >> 16) & 255, (n >> 8) & 255, n & 255);
        }

        public bool SameAs(Sight o) => o != null && v.SequenceEqual(o.v);

        /// <summary>Nothing would be drawn.</summary>
        public bool IsEmpty => !(Is(SF.LinesOn) && this[SF.LinesLen] > 0 && (Is(SF.LinesTop) || Is(SF.LinesRight) || Is(SF.LinesBottom) || Is(SF.LinesLeft)))
            && !Is(SF.DotOn) && !Is(SF.RingOn) && Shape == SightShape.None;

        // ---------------- compact form (catalog and settings file) ----------------

        /// <summary>Only what differs from the default: "0=16711680,5=9".</summary>
        public string Pack() => string.Join(",", Enumerable.Range(0, v.Length).Where(i => v[i] != Fields[i].Default).Select(i => i + "=" + v[i].ToString("R", CultureInfo.InvariantCulture)));

        public static Sight Unpack(string s)
        {
            var r = new Sight();
            foreach (var part in (s ?? "").Split(','))
            {
                int eq = part.IndexOf('=');
                if (eq > 0 && int.TryParse(part.Substring(0, eq), out int i) && i >= 0 && i < Fields.Length
                    && double.TryParse(part.Substring(eq + 1), NumberStyles.Float, CultureInfo.InvariantCulture, out double x)) r[(SF)i] = x;
            }
            return r;
        }

        // ---------------- Fjord Sight's JSON ----------------

        public string ToJson()
        {
            var sb = new StringBuilder("{");
            string group = null;
            for (int i = 0; i < v.Length; i++)
            {
                var f = Fields[i];
                if (v[i] == f.Default) continue;
                if (group != null && f.Group != group) { sb.Append('}'); group = null; }
                if (sb[sb.Length - 1] != '{') sb.Append(',');
                if (f.Group != group) { sb.Append('"').Append(f.Group).Append("\":{"); group = f.Group; }
                sb.Append('"').Append(f.Name).Append("\":");
                if (f.Kind == 'b') sb.Append(v[i] != 0 ? "true" : "false");
                else if (f.Kind == 'c' || f.Kind == 'C') sb.Append(v[i] < 0 ? "null" : "\"#" + ((int)v[i]).ToString("x6") + "\"");
                else if (f.Kind == 'e') sb.Append('"').Append(f.Options[(int)v[i]]).Append('"');
                else sb.Append(v[i].ToString("R", CultureInfo.InvariantCulture));
            }
            if (group != null) sb.Append('}');
            return sb.Append('}').ToString();
        }

        /// <summary>From a parsed JSON object. Anything missing or wrong keeps its default.</summary>
        public static Sight FromJson(object o)
        {
            var s = new Sight();
            if (!(o is IDictionary<string, object> root)) return s;
            for (int i = 0; i < Fields.Length; i++)
            {
                var f = Fields[i];
                var d = f.Group == null ? root : root.TryGetValue(f.Group, out var g) ? g as IDictionary<string, object> : null;
                if (d == null || !d.TryGetValue(f.Name, out var x)) continue;
                switch (f.Kind)
                {
                    case 'b': if (x is bool b) s.v[i] = b ? 1 : 0; break;
                    case 'e': { int k = Array.IndexOf(f.Options, x as string); if (k >= 0) s.v[i] = k; break; }
                    case 'c': case 'C':
                        if (x is string h && h.Length == 7 && h[0] == '#' && int.TryParse(h.Substring(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int rgb)) s.v[i] = rgb;
                        else if (x == null && f.Kind == 'C') s.v[i] = -1;
                        break;
                    default: if (x is int || x is long || x is double || x is decimal) s[(SF)i] = Convert.ToDouble(x, CultureInfo.InvariantCulture); break;
                }
            }
            return s;
        }

        // ---------------- share codes ----------------

        public static string CleanName(string s)
        {
            s = System.Text.RegularExpressions.Regex.Replace(s ?? "", @"[\u0000-\u001f\u007f]", "");
            s = System.Text.RegularExpressions.Regex.Replace(s, @"\s+", " ").Trim();
            return s.Length > 40 ? s.Substring(0, 40) : s;
        }

        public const string CodePrefix = "XHS1-";

        public string ToCode(string name)
        {
            string json = "{\"n\":" + Quote(CleanName(name)) + ",\"c\":" + ToJson() + "}";
            return CodePrefix + Convert.ToBase64String(Encoding.UTF8.GetBytes(json)).Replace('+', '-').Replace('/', '_').TrimEnd('=');
        }

        static string Quote(string s) => "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";

        public static bool TryCode(string text, out Sight sight, out string name)
        {
            sight = null; name = null;
            text = System.Text.RegularExpressions.Regex.Replace(text ?? "", @"\s+", "");
            if (!text.StartsWith(CodePrefix, StringComparison.Ordinal) || text.Length > 20000) return false;
            try
            {
                string b = text.Substring(CodePrefix.Length).Replace('-', '+').Replace('_', '/');
                var o = new JavaScriptSerializer().DeserializeObject(Encoding.UTF8.GetString(Convert.FromBase64String(b.PadRight((b.Length + 3) / 4 * 4, '=')))) as IDictionary<string, object>;
                if (o == null) return false;
                name = o.TryGetValue("n", out var n) ? CleanName(n as string) : "";
                if (name.Length == 0) name = "Imported crosshair";
                sight = FromJson(o.TryGetValue("c", out var c) ? c : null);
                return true;
            }
            catch { return false; }
        }
    }

    /// <summary>A crosshair in the catalog.</summary>
    public sealed class SightPreset
    {
        public string Id, Name, Data;
        public int Category;
        public bool Animated;
        Sight sight;
        public Sight Sight => sight ?? (sight = Vivid.Sight.Unpack(Data));
    }

    /// <summary>The built-in crosshairs. Read from the exe the first time something asks for them.</summary>
    public static class SightCatalog
    {
        static List<SightPreset> all;
        static string[] categories;
        static Dictionary<string, SightPreset> byId;

        public static List<SightPreset> All { get { Load(); return all; } }
        public static string[] Categories { get { Load(); return categories; } }
        public static SightPreset Find(string id) { if (string.IsNullOrEmpty(id)) return null; Load(); return byId.TryGetValue(id, out var p) ? p : null; }
        /// <summary>The hundred made by hand.</summary>
        public static IEnumerable<SightPreset> Handmade => All.Take(100);

        /// <summary>Lets go of the list; it reloads when something asks.</summary>
        public static void Unload() { all = null; byId = null; categories = null; }

        static void Load()
        {
            if (all != null) return;
            var list = new List<SightPreset>(14000);
            string[] cats = { };
            string anim = (int)SF.AnimType + "=";
            using (var s = typeof(SightCatalog).Assembly.GetManifestResourceStream("crosshairs.gz"))
                if (s != null)
                    using (var r = new StreamReader(new GZipStream(s, CompressionMode.Decompress), Encoding.UTF8))
                    {
                        cats = (r.ReadLine() ?? "").Split('\t');
                        for (string line; (line = r.ReadLine()) != null;)
                        {
                            var p = line.Split('\t');
                            if (p.Length == 4) list.Add(new SightPreset { Id = p[0], Name = p[1], Category = int.Parse(p[2], CultureInfo.InvariantCulture), Data = p[3], Animated = p[3].Contains("," + anim) || p[3].StartsWith(anim, StringComparison.Ordinal) });
                        }
                    }
            byId = list.ToDictionary(p => p.Id);
            categories = cats;
            all = list;
        }
    }
}
