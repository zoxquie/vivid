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
        public string Accent { get; set; } = "mint";
        public int CustomAccent { get; set; } = 0x65E4C4;
        /// <summary>One of <see cref="Looks.Backs"/>.</summary>
        public string Back { get; set; } = "navy";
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
        /// <summary>On-screen messages at the bottom instead of the top.</summary>
        public bool MessagesLow { get; set; }

        public LookSettings Clone() { var c = (LookSettings)MemberwiseClone(); c.Hidden = new List<string>(Hidden); c.Backdrop = Backdrop.Clone(); c.MyBackdrops = MyBackdrops.Select(m => new SavedBackdrop { Name = m.Name, Look = m.Look.Clone() }).ToList(); return c; }

        public void Sanitize()
        {
            if (Accent != "custom" && !Looks.Accents.Any(a => a.Id == Accent)) Accent = "mint";
            if (!Looks.Backs.Any(b => b.Id == Back)) Back = "navy";
            CustomAccent &= 0xFFFFFF;
            Picture = Picture ?? ""; Font = Font ?? "";
            Backdrop = Backdrop ?? new BackdropSettings();
            if (Picture.Length > 0) { if (Backdrop.Kind == "") { Backdrop.Kind = "media"; Backdrop.File = Picture; Backdrop.Strength = Math.Max(10, 100 - PictureDim); } Picture = ""; }
            Backdrop.Sanitize();
            MyBackdrops = (MyBackdrops ?? new List<SavedBackdrop>()).Where(m => m != null && m.Look != null).Take(40).ToList();
            foreach (var m in MyBackdrops) { m.Look.Sanitize(); m.Name = Sight.CleanName(m.Name); if (m.Name.Length == 0) m.Name = Backdrops.Find(m.Look.Kind).Name; }
            Glass = Math.Max(30, Math.Min(100, Glass)); Frost = Math.Max(0, Math.Min(100, Frost));
            if (BackFps != 0 && BackFps != 30) BackFps = 60;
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

    /// <summary>The built-in colors, and working out a full palette from one accent.</summary>
    public static class Looks
    {
        static Color H(string s) => Theme.Hex(s);

        public static readonly AccentLook[] Accents =
        {
            new AccentLook { Id = "mint", Name = "Mint", Color = H("#65E4C4") },
            new AccentLook { Id = "sky", Name = "Sky", Color = H("#5CC8FF") },
            new AccentLook { Id = "blue", Name = "Blue", Color = H("#6D9BFF") },
            new AccentLook { Id = "violet", Name = "Violet", Color = H("#A78BFF") },
            new AccentLook { Id = "pink", Name = "Pink", Color = H("#FF7AC6") },
            new AccentLook { Id = "red", Name = "Red", Color = H("#FF6B6B") },
            new AccentLook { Id = "rust", Name = "Rust", Color = H("#FF8A4C") },
            new AccentLook { Id = "gold", Name = "Gold", Color = H("#FFC94D") },
            new AccentLook { Id = "lime", Name = "Lime", Color = H("#A6E84F") },
            new AccentLook { Id = "white", Name = "White", Color = H("#E6EDF0") },
        };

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

        static readonly string[] FontPicks = { "Segoe UI", "Bahnschrift", "Trebuchet MS", "Verdana", "Calibri", "Consolas" };
        public static List<string> Fonts() => FontPicks.Where(Theme.FontExists).ToList();
    }
}
