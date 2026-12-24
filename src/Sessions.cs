using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace Vivid
{
    /// <summary>One time you played: how it ran and what was switched on.</summary>
    public sealed class Session
    {
        public string Game { get; set; } = "";
        /// <summary>Seconds since 1970, UTC.</summary>
        public long Start { get; set; }
        public int Seconds { get; set; }
        /// <summary>0 when frames weren't counted.</summary>
        public double Fps { get; set; }
        /// <summary>The slowest 1% of frames, as FPS.</summary>
        public double Low { get; set; }
        /// <summary>Longest single frame, in milliseconds.</summary>
        public double Worst { get; set; }
        public double Cpu { get; set; }
        public double Gpu { get; set; }
        public double Temp { get; set; }
        public double Ping { get; set; }
        /// <summary>Average FPS over time, evenly spaced; 0 where the game wasn't in front.</summary>
        public List<int> Line { get; set; } = new List<int>();
        public int LineStep { get; set; } = 10;
        public int W { get; set; }
        public int H { get; set; }
        public int Hz { get; set; }
        public string Filter { get; set; } = "";
        /// <summary>The game's version, the graphics driver and Windows at that time. Empty for sessions from before 6.2.</summary>
        public string Build { get; set; } = "";
        public string Driver { get; set; } = "";
        public string Windows { get; set; } = "";
        /// <summary>Boost settings that were on, by id.</summary>
        public List<string> Boost { get; set; } = new List<string>();
        public string Note { get; set; } = "";
        /// <summary>What went on when it slowed down. Null for sessions from before 5.0.</summary>
        public LagReport Lag { get; set; }

        [ScriptIgnore] public DateTime When => new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(Start).ToLocalTime();
        [ScriptIgnore] public bool HasFps => Fps > 0;

        public void Sanitize()
        {
            Game = GameWatch.CleanName(Game); Seconds = Math.Max(0, Math.Min(7 * 86400, Seconds)); Line = Line ?? new List<int>(); Boost = Boost ?? new List<string>(); Filter = Filter ?? ""; Build = Build ?? ""; Driver = Driver ?? ""; Windows = Windows ?? ""; LineStep = Math.Max(1, LineStep);
            Note = Words.Line(Note); Lag?.Sanitize();
        }

        /// <summary>What was set differently between two sessions, in words.</summary>
        public static List<string> Differences(Session a, Session b, Func<string, string> boostName)
        {
            var l = new List<string>();
            if (a.W != b.W || a.H != b.H) l.Add("Resolution: " + a.W + " × " + a.H + " → " + b.W + " × " + b.H);
            if (a.Hz != b.Hz && a.Hz > 0 && b.Hz > 0) l.Add("Refresh rate: " + a.Hz + " Hz → " + b.Hz + " Hz");
            foreach (var x in b.Boost.Except(a.Boost)) l.Add(boostName(x) + ": off → on");
            foreach (var x in a.Boost.Except(b.Boost)) l.Add(boostName(x) + ": on → off");
            bool New(string x, string y) => x.Length > 0 && y.Length > 0 && x != y;
            if (New(a.Build, b.Build)) l.Add("Game: updated in between"); if (New(a.Driver, b.Driver)) l.Add("Graphics driver: " + a.Driver + " → " + b.Driver); if (New(a.Windows, b.Windows)) l.Add("Windows: " + a.Windows + " → " + b.Windows);
            if (a.Filter != b.Filter) l.Add("Filter: " + (a.Filter.Length > 0 ? a.Filter : "none") + " → " + (b.Filter.Length > 0 ? b.Filter : "none"));
            return l;
        }
    }

    /// <summary>Counts how long frames took, in fine steps, so the slowest 1% can be worked out without keeping them all.</summary>
    public sealed class FrameCounter
    {
        const int N = 2000; const double Step = 0.125; // up to 250 ms
        readonly int[] h = new int[N]; long last;
        public long Frames; public double TotalMs, WorstMs;

        /// <summary>A frame was shown at this time (100 ns units).</summary>
        public void Add(long at)
        {
            if (last != 0 && at > last)
            {
                double ms = (at - last) / 1e4;
                if (ms < 1000) { h[Math.Min(N - 1, (int)(ms / Step))]++; Frames++; TotalMs += ms; if (ms > WorstMs) WorstMs = ms; } // longer: a loading screen or alt-tab, not a slow frame
            }
            last = at;
        }
        public void Break() => last = 0;
        public double Average => TotalMs > 0 ? Frames * 1000.0 / TotalMs : 0;
        /// <summary>Average FPS of the slowest 1% of frames.</summary>
        public double Low1
        {
            get
            {
                if (Frames < 100) return 0;
                long want = Math.Max(1, Frames / 100), n = 0; double ms = 0;
                for (int i = N - 1; i >= 0 && n < want; i--) { long k = Math.Min(h[i], want - n); n += k; ms += k * (i + 0.5) * Step; }
                return n * 1000.0 / ms;
            }
        }
    }

    /// <summary>Notes how your games ran. Kept in history.json next to the settings, only on this PC.</summary>
    public sealed class History
    {
        public const int Keep = 400, MinSeconds = 120, MaxPoints = 360;
        List<Session> list; readonly string path;
        public History(string path = null) { this.path = path ?? Path.Combine(Storage.Folder, "history.json"); }

        public List<Session> All
        {
            get
            {
                if (list != null) return list;
                try { if (File.Exists(path)) list = new JavaScriptSerializer { MaxJsonLength = 32 << 20 }.Deserialize<List<Session>>(File.ReadAllText(path, Encoding.UTF8)); } catch (Exception ex) { Program.Log(ex, quiet: true); try { File.Copy(path, path + ".broken", true); } catch { } }
                list = (list ?? new List<Session>()).Where(s => s != null).ToList(); foreach (var s in list) s.Sanitize();
                return list;
            }
        }
        /// <summary>Lets go of the list; it's read again when needed.</summary>
        public void Unload() => list = null;

        public void Add(Session s) { All.Add(s); if (list.Count > Keep) list.RemoveRange(0, list.Count - Keep); Save(); }
        public void Remove(Session s) { All.Remove(s); Save(); }
        public void Clear() { list = new List<Session>(); Save(); }
        public void Save()
        {
            try { Directory.CreateDirectory(Path.GetDirectoryName(path)); string t = path + ".tmp"; File.WriteAllText(t, new JavaScriptSerializer { MaxJsonLength = 32 << 20 }.Serialize(All), new UTF8Encoding(false)); if (File.Exists(path)) File.Replace(t, path, null); else File.Move(t, path); }
            catch (Exception ex) { Program.Log(ex, quiet: true); }
        }

        public static string Seconds(int s) => s < 90 ? s + (s == 1 ? " second" : " seconds") : Math.Round(s / 60.0) + " minutes";
        public static string Time(int seconds) => seconds < 3600 ? Math.Max(1, seconds / 60) + " min" : seconds / 3600 + " h " + seconds % 3600 / 60 + " min";
    }

    /// <summary>Builds a <see cref="Session"/> while a game runs, from the same readings the stats overlay shows.</summary>
    public sealed class Recorder
    {
        public Session Now { get; private set; }
        readonly List<double> bucket = new List<double>(); int ticks; double cpu, gpu, ping; int nCpu, nGpu, nPing;
        public FrameCounter Frames { get; private set; } = new FrameCounter();
        public LagLog Lag { get; private set; } = new LagLog();

        public void Begin(Session s) { Now = s; Frames = new FrameCounter(); Lag = new LagLog(); bucket.Clear(); ticks = 0; cpu = gpu = ping = 0; nCpu = nGpu = nPing = 0; }

        /// <summary>Once a second while the session lasts. "v" is null while the game isn't in front.</summary>
        public void Tick(StatValues v, string busy = "", double share = 0)
        {
            if (Now == null) return;
            if (v != null)
            {
                if (v.Fps > 0) bucket.Add(v.Fps);
                if (v.Cpu >= 0) { cpu += v.Cpu; nCpu++; }
                if (v.Gpu >= 0) { gpu += v.Gpu; nGpu++; }
                if (v.Ping >= 0) { ping += v.Ping; nPing++; }
                if (v.GpuTemp > Now.Temp) Now.Temp = v.GpuTemp;
                Lag.Add(v, busy, share);
            }
            else Frames.Break();
            if (++ticks % Now.LineStep != 0) return;
            Now.Line.Add(bucket.Count > 0 ? (int)Math.Round(bucket.Average()) : 0); bucket.Clear();
            if (Now.Line.Count < History.MaxPoints) return;
            // a long session: half as many points, each covering twice the time
            var l = Now.Line; var half = new List<int>(); for (int i = 0; i + 1 < l.Count; i += 2) half.Add(l[i] > 0 && l[i + 1] > 0 ? (l[i] + l[i + 1]) / 2 : Math.Max(l[i], l[i + 1]));
            Now.Line = half; Now.LineStep *= 2;
        }

        public Session End(int seconds)
        {
            var s = Now; Now = null; if (s == null) return null;
            s.Seconds = seconds; double R(double x, int d = 1) => Math.Round(x, d);
            s.Fps = R(Frames.Average); s.Low = R(Frames.Low1); s.Worst = R(Frames.WorstMs); s.Cpu = nCpu > 0 ? R(cpu / nCpu, 3) : 0; s.Gpu = nGpu > 0 ? R(gpu / nGpu, 3) : 0; s.Ping = nPing > 0 ? R(ping / nPing) : 0;
            s.Lag = Lag.End(); Lag = new LagLog(); return seconds >= History.MinSeconds ? s : null;
        }
    }
}
