using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;

namespace Vivid
{
    /// <summary>How the app itself looks. Nothing here changes what's on your screen in game.</summary>
    public sealed class LookSettings
    {
        /// <summary>One of <see cref="Looks.Accents"/>, or "custom".</summary>
        public string Accent { get; set; } = "white";
        public int CustomAccent { get; set; } = 0x65E4C4;
        /// <summary>Second color for buttons, titles and lines that fade from one to the other. -1: worked out from the first.</summary>
        public int Accent2 { get; set; } = -1;
        /// <summary>One of <see cref="Looks.Backs"/>.</summary>
        public string Back { get; set; } = "black";
        /// <summary>Your own base color, for Back = "custom".</summary>
        public int CustomBack { get; set; } = 0x15101C;
        /// <summary>From 3.0, where a picture was the only choice. Moved into <see cref="Backdrop"/>.</summary>
        public string Picture { get; set; } = "";
        public int PictureDim { get; set; } = 70;
        public BackdropSettings Backdrop { get; set; } = new BackdropSettings();
        public List<SavedBackdrop> MyBackdrops { get; set; } = new List<SavedBackdrop>();
        /// <summary>How solid panels are, percent, and how blurred the background is behind them.</summary>
        public int Glass { get; set; } = 72;
        public int Frost { get; set; } = 100;
        /// <summary>Frames a second for the background: 30, 60 or 0 for every refresh.</summary>
        public int BackFps { get; set; } = 60;
        /// <summary>Keep moving while another window is in front (never while a game runs).</summary>
        public bool BackAway { get; set; }
        public bool UseGpu { get; set; } = true;
        /// <summary>How much of the PC the window may use: 0 light, 1 balanced, 2 full.</summary>
        public int Use { get; set; } = 1;
        /// <summary>How a page follows another: 0 one after the other from the top, 1 rise, 2 from the side, 3 zoom, 4 fade.</summary>
        public int PageStyle { get; set; }
        /// <summary>Panels: 0 glass, 1 flat, 2 outline, 3 raised.</summary>
        public int CardStyle { get; set; }
        /// <summary>Percent: panels light up under the mouse.</summary>
        public int MouseLight { get; set; } = 60;
        /// <summary>Ripples in the background where you click.</summary>
        public bool Clicks { get; set; } = true;
        /// <summary>A different background: 0 never, 1 every start, 2 every day.</summary>
        public int Shuffle { get; set; } public string Shuffled { get; set; } = "";
        /// <summary>0 sharp, 1 normal, 2 extra round.</summary>
        public int Corners { get; set; } = 1;
        /// <summary>Percent.</summary>
        public int Size { get; set; } = 100;
        public string Font { get; set; } = "";
        /// <summary>Names next to the icons in the side bar.</summary>
        public bool SideNames { get; set; } = true;
        public string StartPage { get; set; } = "Home";
        /// <summary>Pages left out of the side bar.</summary>
        public List<string> Hidden { get; set; } = new List<string>();
        /// <summary>Fades, pulses and sliding switches inside the window.</summary>
        public bool Motion { get; set; } = true;
        /// <summary>From before 4.0: messages at the bottom.</summary>
        public bool MessagesLow { get; set; }
        /// <summary>On-screen messages: 0–2 along the top, 3–5 along the bottom.</summary>
        public int OsdPlace { get; set; } = 1;
        public int OsdSize { get; set; } = 100;
        /// <summary>Milliseconds.</summary>
        public int OsdTime { get; set; } = 1200;
        /// <summary>0 pill, 1 card, 2 only text.</summary>
        public int OsdStyle { get; set; }
        /// <summary>Percent: lines around panels, glows, how quick things move, how bright small text is.</summary>
        public int Outline { get; set; } = 100;
        public int Glows { get; set; } = 100;
        public int Pace { get; set; } = 100;
        public int SmallText { get; set; } = 50;
        public bool SideRight { get; set; }
        /// <summary>The side bar's order, by page.</summary>
        public List<string> Order { get; set; } = new List<string>();
        /// <summary>Pages under group names in the side bar, and which groups are closed.</summary>
        public bool Grouped { get; set; } = true;
        public List<string> Folded { get; set; } = new List<string>();
        /// <summary>0: as many as fit, the ones used last first. 1: always one at a time. 2: you open and close them.</summary>
        public int GroupsOpen { get; set; }
        /// <summary>Pages kept at the top, under Home.</summary>
        public List<string> Stars { get; set; } = new List<string>();
        /// <summary>The logo in the theme's color instead of white.</summary>
        public bool LogoTint { get; set; }
        /// <summary>Which switches are on the Home page, in order. Null: the usual ones.</summary>
        public List<string> Tiles { get; set; }

        public LookSettings Clone() { var c = (LookSettings)MemberwiseClone(); c.Hidden = new List<string>(Hidden); c.Order = new List<string>(Order); c.Folded = new List<string>(Folded); c.Stars = new List<string>(Stars); c.Tiles = Tiles == null ? null : new List<string>(Tiles); c.Backdrop = Backdrop.Clone(); c.MyBackdrops = MyBackdrops.Select(m => new SavedBackdrop { Name = m.Name, Look = m.Look.Clone() }).ToList(); return c; }

        /// <summary>The same with on-screen messages in another size.</summary>
        public LookSettings With(int osdSize) { var l = (LookSettings)MemberwiseClone(); l.OsdSize = osdSize; return l; }

        public void Sanitize()
        {
            if (Accent != "custom" && !Looks.Accents.Any(a => a.Id == Accent)) Accent = "white";
            if (Back != "custom" && !Looks.Backs.Any(b => b.Id == Back)) Back = "black";
            CustomAccent &= 0xFFFFFF; CustomBack &= 0xFFFFFF; if (Accent2 >= 0) Accent2 &= 0xFFFFFF; else Accent2 = -1;
            if (MessagesLow) { OsdPlace = 4; MessagesLow = false; }
            OsdPlace = Math.Max(0, Math.Min(5, OsdPlace)); OsdSize = Math.Max(70, Math.Min(180, OsdSize)); OsdTime = Math.Max(400, Math.Min(6000, OsdTime)); OsdStyle = Math.Max(0, Math.Min(2, OsdStyle));
            Outline = Math.Max(0, Math.Min(300, Outline)); Glows = Math.Max(0, Math.Min(200, Glows)); Pace = Math.Max(50, Math.Min(250, Pace)); SmallText = Math.Max(0, Math.Min(100, SmallText));
            Order = (Order ?? new List<string>()).Where(o => Enum.TryParse(o, out PageId _)).Distinct().ToList();
            Folded = (Folded ?? new List<string>()).Select(f => f == "Sound & keys" ? "Sound & input" : f).Where(SideBar.Groups.Contains).Distinct().ToList();
            GroupsOpen = Math.Max(0, Math.Min(2, GroupsOpen)); Stars = (Stars ?? new List<string>()).Where(h => Enum.TryParse(h, out PageId p) && p != PageId.Home && p != PageId.Settings).Distinct().Take(8).ToList();
            if (Tiles != null) { Tiles = Tiles.Where(HomeTop.TileIds.Contains).Distinct().Take(7).ToList(); if (Tiles.Count == 0) Tiles = null; }
            Picture = Picture ?? ""; Font = Font ?? "";
            Backdrop = Backdrop ?? new BackdropSettings();
            if (Picture.Length > 0) { if (Backdrop.Kind == "") { Backdrop.Kind = "media"; Backdrop.File = Picture; Backdrop.Strength = Math.Max(10, 100 - PictureDim); } Picture = ""; }
            Backdrop.Sanitize();
            MyBackdrops = (MyBackdrops ?? new List<SavedBackdrop>()).Where(m => m != null && m.Look != null).Take(40).ToList();
            foreach (var m in MyBackdrops) { m.Look.Sanitize(); m.Name = Sight.CleanName(m.Name); if (m.Name.Length == 0) m.Name = Backdrops.Find(m.Look.Kind).Name; }
            Glass = Math.Max(30, Math.Min(100, Glass)); Frost = Math.Max(0, Math.Min(100, Frost));
            if (BackFps != 0 && BackFps != 30) BackFps = 60;
            Use = Math.Max(0, Math.Min(2, Use)); PageStyle = Math.Max(0, Math.Min(4, PageStyle)); CardStyle = Math.Max(0, Math.Min(3, CardStyle)); MouseLight = Math.Max(0, Math.Min(100, MouseLight)); Shuffle = Math.Max(0, Math.Min(2, Shuffle)); Shuffled = Shuffled ?? "";
            Corners = Math.Max(0, Math.Min(2, Corners));
            Size = Math.Max(85, Math.Min(130, Size));
            Hidden = (Hidden ?? new List<string>()).Where(h => Enum.TryParse(h, out PageId p) && p != PageId.Home && p != PageId.Settings).Distinct().ToList();
            if (!Enum.TryParse(StartPage, out PageId s) || s == PageId.Settings || Hidden.Contains(StartPage)) StartPage = "Home";
        }
    }

    public sealed class AccentLook { public string Id, Name; public Color Color; }

    public sealed class BackLook
    {
        public string Id, Name;
        public Color Bg, Card, Inner, Raised, Edge, EdgeStrong, Muted, Dim, Key;
    }

    /// <summary>A complete look: colors, background and panels that belong together.</summary>
    public sealed class WholeLook
    {
        public string Name, Accent, Back, Kind; public int BackColor, Corners = 1, Cards, Pages; public bool Own;
        public BackdropSettings Backdrop(BackdropSettings was) { var b = was.Clone(); var d = Backdrops.Find(Kind); b.Kind = Kind; b.ThemeColors = !Own; b.ColorA = d.A; b.ColorB = d.B; b.ColorC = d.C; b.Detail = 100; b.Speed = b.Speed < 10 ? 100 : b.Speed; return b; }
        public void Use(LookSettings l) { l.Accent = Accent; l.Accent2 = -1; l.Back = Back; if (Back == "custom") l.CustomBack = BackColor; l.Backdrop = Backdrop(l.Backdrop); l.Corners = Corners; l.CardStyle = Cards; l.PageStyle = Pages; }
        public bool Is(LookSettings l) => l.Accent == Accent && l.Back == Back && l.Backdrop.Kind == Kind && l.Backdrop.ThemeColors == !Own && l.CardStyle == Cards && l.Corners == Corners;
    }

    /// <summary>The built-in colors, and working out a full palette from one accent.</summary>
    public static class Looks
    {
        static Color H(string s) => Theme.Hex(s);

        public static readonly AccentLook[] Accents =
        {
            new AccentLook { Id = "white", Name = "White", Color = H("#E6EDF0") },
            new AccentLook { Id = "mint", Name = "Mint", Color = H("#65E4C4") },
            new AccentLook { Id = "sky", Name = "Sky", Color = H("#5CC8FF") },
            new AccentLook { Id = "blue", Name = "Blue", Color = H("#6D9BFF") },
            new AccentLook { Id = "violet", Name = "Violet", Color = H("#A78BFF") },
            new AccentLook { Id = "pink", Name = "Pink", Color = H("#FF7AC6") },
            new AccentLook { Id = "red", Name = "Red", Color = H("#FF6B6B") },
            new AccentLook { Id = "rust", Name = "Rust", Color = H("#FF8A4C") },
            new AccentLook { Id = "gold", Name = "Gold", Color = H("#FFC94D") },
            new AccentLook { Id = "lime", Name = "Lime", Color = H("#A6E84F") },
        };

        static WholeLook W(string name, string accent, string back, string kind, bool own, int corners = 1, int cards = 0, int pages = 0, int color = 0) => new WholeLook { Name = name, Accent = accent, Back = back, Kind = kind, Own = own, Corners = corners, Cards = cards, Pages = pages, BackColor = color };
        public static readonly WholeLook[] Whole =
        {
            W("Original", "white", "black", "nebula", false), W("Eclipse", "white", "black", "halo", false, 2), W("Midnight", "sky", "navy", "horizon", true, 1, 0, 1), W("Sakura", "pink", "plum", "blossom", true, 2, 3),
            W("Desert", "rust", "custom", "dunes", true, 1, 0, 0, 0x140B09), W("Night city", "gold", "custom", "city", true, 0, 1, 2, 0x090A14), W("Reeded", "blue", "black", "glass", true, 1, 0, 3), W("Paper", "sky", "navy", "waves", true, 2, 1),
            W("Forest", "mint", "moss", "beams", false), W("Dot matrix", "white", "black", "dots", false, 0, 2, 2), W("Violet", "violet", "plum", "mesh", true, 2, 3, 3), W("Orbit", "gold", "black", "orbits", true, 1, 2),
            W("Northern", "mint", "navy", "aurora", true, 1, 0, 1), W("Campfire", "rust", "black", "embers", true, 1, 3), W("Arcade", "pink", "plum", "grid", true, 0, 2, 2),
            W("Singularity", "rust", "black", "hole", true, 1, 2, 3), W("Night woods", "lime", "moss", "fireflies", true, 1, 3), W("Hive", "sky", "black", "hex", true, 0, 1, 2), W("Marble", "gold", "graphite", "marble", true, 1, 2, 1), W("Dusk", "violet", "plum", "clouds", true, 2, 0, 1),
        };

        public static BackLook BackOf(LookSettings l) => l.Back == "custom" ? FromColor(l.CustomBack) : Backs.FirstOrDefault(b => b.Id == l.Back) ?? Backs[0];

        /// <summary>A whole set of dark surfaces from one color. Light picks are darkened, since all text here is light.</summary>
        public static BackLook FromColor(int rgb)
        {
            var c = Backdrops.Rgb(rgb); for (int i = 0; i < 40 && Light(c) > 0.10; i++) c = Theme.Mix(c, Color.Black, 0.12f);
            Color W(float t) => Theme.Mix(c, Color.White, t); var tone = Theme.Mix(c, Color.White, 0.82f);
            var muted = Theme.Mix(tone, c, .22f); for (int i = 0; i < 20 && (Light(muted) + .05) / (Light(W(.13f)) + .05) < 5; i++) muted = Theme.Mix(muted, Color.White, .15f); // strong colors need lighter small text
            return new BackLook { Id = "custom", Name = "Your own", Bg = c, Card = W(.045f), Inner = W(.08f), Raised = W(.13f), Edge = W(.18f), EdgeStrong = W(.27f), Muted = muted, Dim = Theme.Mix(muted, c, .38f), Key = Theme.Mix(c, Color.Black, .55f) };
        }

        public static readonly BackLook[] Backs =
        {
            new BackLook { Id = "navy", Name = "Navy", Bg = H("#070F17"), Card = H("#0D1B27"), Inner = H("#122230"), Raised = H("#1A2D3B"), Edge = H("#263E4B"), EdgeStrong = H("#335363"), Muted = H("#A8BCC6"), Dim = H("#5F7885"), Key = H("#03080C") },
            new BackLook { Id = "black", Name = "Black", Bg = H("#000000"), Card = H("#0E0F11"), Inner = H("#16181B"), Raised = H("#222529"), Edge = H("#2D3136"), EdgeStrong = H("#40464D"), Muted = H("#ABB3BA"), Dim = H("#6A727A"), Key = H("#000000") },
            new BackLook { Id = "graphite", Name = "Graphite", Bg = H("#121417"), Card = H("#1B1E23"), Inner = H("#23272D"), Raised = H("#2E343B"), Edge = H("#3A414A"), EdgeStrong = H("#4C5560"), Muted = H("#B1B9C2"), Dim = H("#737D88"), Key = H("#0A0B0D") },
            new BackLook { Id = "plum", Name = "Plum", Bg = H("#0D0A17"), Card = H("#191429"), Inner = H("#201A34"), Raised = H("#2D2547"), Edge = H("#3B315B"), EdgeStrong = H("#50437A"), Muted = H("#B7AFCB"), Dim = H("#776D92"), Key = H("#07050D") },
            new BackLook { Id = "moss", Name = "Moss", Bg = H("#0A110C"), Card = H("#141F17"), Inner = H("#1A281E"), Raised = H("#25362A"), Edge = H("#324738"), EdgeStrong = H("#456150"), Muted = H("#AFC2B4"), Dim = H("#6C8272"), Key = H("#050906") },
        };

        public static Color AccentOf(LookSettings l) => l.Accent == "custom"
            ? Readable(Color.FromArgb(255, (l.CustomAccent >> 16) & 255, (l.CustomAccent >> 8) & 255, l.CustomAccent & 255))
            : (Accents.FirstOrDefault(a => a.Id == l.Accent) ?? Accents[0]).Color;

        public static double Light(Color c) => (0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B) / 255;

        /// <summary>Lifts very dark picks until they show up on a dark window.</summary>
        static Color Readable(Color c) { for (int i = 0; i < 20 && Light(c) < 0.52; i++) c = Theme.Mix(c, Color.White, 0.12f); return c; }

        /// <summary>The same color turned a little around the color wheel and scaled.</summary>
        public static Color Turn(Color c, double deg, double bright)
        {
            double h = c.GetHue() + deg, max = Math.Max(c.R, Math.Max(c.G, c.B)) / 255.0, min = Math.Min(c.R, Math.Min(c.G, c.B)) / 255.0;
            return Theme.HueColor(h, max <= 0 ? 0 : (max - min) / max, Math.Min(1, max * bright));
        }

        static readonly string[] FontPicks = { "Segoe UI", "Bahnschrift", "Calibri", "Century Gothic", "Trebuchet MS", "Verdana", "Candara", "Cascadia Mono", "Consolas" };
        public static List<string> Fonts() => FontPicks.Where(Theme.FontExists).ToList();
    }
}
