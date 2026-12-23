using System;
using System.Collections.Generic;
using System.Linq;

namespace Vivid
{
    /// <summary>A game's sensitivity: how many degrees one mouse step turns you at sensitivity 1.</summary>
    public sealed class AimGame
    {
        public string Id, Name; public double Yaw; public int Digits = 3; public string[] Programs = new string[0]; public string Unit = "";
        static AimGame G(string id, string name, double yaw, int digits, string programs = "", string unit = "") => new AimGame { Id = id, Name = name, Yaw = yaw, Digits = digits, Unit = unit, Programs = programs.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries) };

        /// <summary>Hip fire, with each game's own sliders at their normal values. Games whose numbers sources disagree on are left out.</summary>
        public static readonly AimGame[] All =
        {
            G("apex", "Apex Legends", .022, 3, "r5apex r5apex_dx12"), G("bf", "Battlefield 2042 / V", .0055555, 2, "BF2042 bfv"), G("cod", "Call of Duty / Warzone", .0066, 2, "cod cod24-cod cod25-cod"), G("cs2", "Counter-Strike 2", .022, 3, "cs2 csgo"), G("destiny", "Destiny 2", .0066, 0, "destiny2"),
            G("doom", "Doom Eternal", .022, 3, "DOOMEternalx64vk"), G("tarkov", "Escape from Tarkov", .125, 3, "EscapeFromTarkov"), G("fortnite", "Fortnite", .005555, 1, "FortniteClient-Win64-Shipping", "%"), G("gmod", "Garry's Mod", .022, 3, "gmod hl2"), G("l4d2", "Left 4 Dead 2", .022, 3, "left4dead2"),
            G("rivals", "Marvel Rivals", .0175, 2, "Marvel-Win64-Shipping"), G("ow", "Overwatch 2", .0066, 2, "Overwatch"), G("r6", "Rainbow Six Siege", .00572957795, 0, "RainbowSix RainbowSix_Vulkan"), G("rust", "Rust", .1125, 3, "RustClient"), G("tf2", "Team Fortress 2", .022, 3, "tf_win64"), G("titanfall", "Titanfall 2", .022, 3, "Titanfall2"), G("valorant", "VALORANT", .07, 3, "VALORANT-Win64-Shipping"),
            new AimGame { Id = "cm", Name = "Any other game", Digits = 1, Unit = " cm" },
        };
        public static AimGame Of(string id) => All.FirstOrDefault(g => g.Id == id) ?? All.First(g => g.Id == "cs2");
        /// <summary>You type how far a full turn is instead of the game's own number.</summary>
        public bool ByHand => Id == "cm";

        /// <summary>How far the mouse goes for a full turn, in centimetres.</summary>
        public double Cm(double sens, double dpi) => ByHand ? sens : 360 / (Yaw * Math.Max(1e-6, sens) * Math.Max(1, dpi)) * 2.54;
        public double Sens(double cm, double dpi) => ByHand ? cm : 360 / (Yaw * Math.Max(.01, cm) / 2.54 * Math.Max(1, dpi));
        /// <summary>Degrees for one mouse step.</summary>
        public double Step(double sens, double dpi) => ByHand ? 360 / (Math.Max(.01, sens) / 2.54 * Math.Max(1, dpi)) : Yaw * sens;
        public string Text(double sens) { int d = sens < 1 && Digits > 0 ? Math.Max(3, Digits) : Digits; return Math.Round(sens, d).ToString("0." + new string('#', Math.Max(1, d)), System.Globalization.CultureInfo.InvariantCulture) + Unit; }
    }

    public sealed class AimScore
    {
        public int Mode { get; set; } public int Seconds { get; set; } public int Hits { get; set; } public int Shots { get; set; }
        /// <summary>Milliseconds from one hit to the next, or for following: the share of time on the target, 0–1.</summary>
        public double Pace { get; set; } public int Points { get; set; } public long When { get; set; } public int Size { get; set; } = 1;
        public double Accuracy => Shots == 0 ? 0 : Hits / (double)Shots;
    }

    public sealed class AimSettings
    {
        public string From { get; set; } = "rust"; public string To { get; set; } = "cs2"; public double Sens { get; set; } = .5; public int Dpi { get; set; } = 800; public int ToDpi { get; set; } = 800;
        public int Mode { get; set; } public int Seconds { get; set; } = 30; /// <summary>0 small, 1 normal, 2 big.</summary>
        public int Size { get; set; } = 1; /// <summary>Degrees from left to right on a 16:9 screen.</summary>
        public int Fov { get; set; } = 90; public bool Sound { get; set; } = true; public bool Used { get; set; }
        public List<AimScore> Scores { get; set; } = new List<AimScore>();

        public static readonly int[] Times = { 30, 60, 120 };
        public void Sanitize()
        {
            From = AimGame.Of(From).Id; To = AimGame.Of(To).Id; if (double.IsNaN(Sens) || Sens <= 0) Sens = .5; Sens = Math.Min(1000, Sens); Dpi = Math.Max(50, Math.Min(64000, Dpi)); ToDpi = Math.Max(50, Math.Min(64000, ToDpi)); Mode = Math.Max(0, Math.Min(2, Mode)); Size = Math.Max(0, Math.Min(2, Size)); Fov = Math.Max(60, Math.Min(120, Fov)); if (!Times.Contains(Seconds)) Seconds = 30;
            Scores = (Scores ?? new List<AimScore>()).Where(s => s != null && s.Mode >= 0 && s.Mode <= 2 && s.Points >= 0).ToList(); if (Scores.Count > 300) Scores.RemoveRange(0, Scores.Count - 300);
        }
        public double Cm => AimGame.Of(From).Cm(Sens, Dpi);
        public AimScore Best(int mode, int seconds, int size) => Scores.Where(s => s.Mode == mode && s.Seconds == seconds && s.Size == size).OrderByDescending(s => s.Points).FirstOrDefault();
    }

    /// <summary>One round of the trainer, without any drawing: where you look, where the targets are and what you hit.</summary>
    public sealed class AimRun
    {
        public sealed class Target { public double Yaw, Pitch, Radius, Born, Gone = -1; public bool Alive => Gone < 0; }
        public enum Phase { Ready, Going, Done }
        public readonly List<Target> Targets = new List<Target>(); public Phase State { get; private set; } public double Yaw, Pitch, Time, Left; public int Hits, Shots; public readonly int Mode, Seconds, Size; double onTime, lastHit, sum; readonly Random rnd;
        // following: it steers towards a speed that changes every now and then
        double vx, vy, wx, wy, turnAt;
        public static readonly string[] Names = { "Three targets", "Small steps", "Follow" };
        public static readonly string[] Notes = { "Three on the wall. Hit one and another one appears.", "One small target close to where you're aiming.", "Hold the left button and stay on the moving target." };
        static readonly double[][] Radii = { new[] { 1.25, 1.75, 2.5 }, new[] { .45, .7, 1.05 }, new[] { 1.1, 1.6, 2.3 } };

        public AimRun(int mode, int seconds, int size, int seed) { Mode = mode; Seconds = seconds; Size = size; Left = seconds; rnd = new Random(seed); if (mode == 0) for (int i = 0; i < 3; i++) Place(); else Targets.Add(new Target { Radius = Radii[mode][size] }); }
        double R => Radii[Mode][Size]; double Rnd(double a, double b) => a + rnd.NextDouble() * (b - a);
        static double Apart(double y0, double p0, double y1, double p1) { double k = Math.PI / 180, c = Math.Sin(p0 * k) * Math.Sin(p1 * k) + Math.Cos(p0 * k) * Math.Cos(p1 * k) * Math.Cos((y0 - y1) * k); return Math.Acos(Math.Max(-1, Math.Min(1, c))) / k; }

        void Place()
        {
            Target t = null;
            for (int tries = 0; tries < 60; tries++)
            {
                if (Mode == 0) t = new Target { Yaw = Rnd(-19, 19), Pitch = Rnd(-10, 10) };
                else { double a = Rnd(0, 2 * Math.PI), d = Rnd(2.2, 6.5), y = Yaw + Math.Cos(a) * d, p = Pitch + Math.Sin(a) * d * .7; t = new Target { Yaw = Math.Max(-24, Math.Min(24, y)), Pitch = Math.Max(-12, Math.Min(12, p)) }; }
                if (Targets.All(o => Apart(o.Yaw, o.Pitch, t.Yaw, t.Pitch) > R * 2.6) && Apart(Yaw, Pitch, t.Yaw, t.Pitch) > R * 1.6) break;
            }
            t.Radius = R; t.Born = Time; Targets.Add(t);
        }

        public void Turn(double yaw, double pitch) { Yaw += yaw; Pitch = Math.Max(-89, Math.Min(89, Pitch + pitch)); }
        public Target Under() => Targets.Where(t => t.Alive && Apart(Yaw, Pitch, t.Yaw, t.Pitch) <= t.Radius).OrderBy(t => Apart(Yaw, Pitch, t.Yaw, t.Pitch)).FirstOrDefault();

        /// <summary>A click. True when it hit.</summary>
        public bool Shoot()
        {
            if (State == Phase.Done) return false; var t = Under(); if (State == Phase.Ready) { if (t == null) return false; State = Phase.Going; lastHit = Time; } if (Mode == 2) return true;
            Shots++; if (t == null) return false; Hits++; if (Hits > 1) sum += Time - lastHit; lastHit = Time; t.Gone = Time; Place(); return true;
        }

        public void Step(double dt, bool held)
        {
            Time += dt; Targets.RemoveAll(t => !t.Alive && Time - t.Gone > .35); if (State != Phase.Going) return; dt = Math.Min(dt, Left); Left -= dt;
            if (Mode == 2)
            {
                var t = Targets[0]; if (Time >= turnAt) { turnAt = Time + Rnd(.55, 1.5); double a = Rnd(0, 2 * Math.PI), v = Rnd(12, 34); wx = Math.Cos(a) * v; wy = Math.Sin(a) * v * .45; }
                if (t.Yaw > 22) wx = -Math.Abs(wx) - 4; if (t.Yaw < -22) wx = Math.Abs(wx) + 4; if (t.Pitch > 9) wy = -Math.Abs(wy) - 2; if (t.Pitch < -9) wy = Math.Abs(wy) + 2;
                double k = 1 - Math.Exp(-dt * 5); vx += (wx - vx) * k; vy += (wy - vy) * k; t.Yaw += vx * dt; t.Pitch += vy * dt; if (held && Under() != null) onTime += dt;
            }
            if (Left <= 1e-6) { Left = 0; State = Phase.Done; }
        }

        public double OnTarget => Seconds - Left <= 0 ? 0 : onTime / (Seconds - Left);
        public AimScore Score(long when = 0)
        {
            var s = new AimScore { Mode = Mode, Seconds = Seconds, Size = Size, Hits = Hits, Shots = Shots, When = when, Pace = Mode == 2 ? OnTarget : Hits > 1 ? sum / (Hits - 1) * 1000 : 0 };
            // hits per minute, held back by misses, so spraying doesn't pay; or the share of time on it
            s.Points = Mode == 2 ? (int)Math.Round(OnTarget * 1000) : (int)Math.Round(Hits * 60.0 / Seconds * 10 * (Shots == 0 ? 0 : Hits / (double)Shots)); return s;
        }
    }
}
