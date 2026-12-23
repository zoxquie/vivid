using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using Vivid;

/// <summary>What 4.1 added: clips, server alerts and the overlay editor.</summary>
static class Batware41
{
    static Action<bool, string> Check;
    public static void Run(Action<bool, string> check) { Check = check; Ring(); Movie(); ClipRules(); Alerts(); Layouts(); }

    static void Ring()
    {
        var r = new ClipRing(1000); var d = new byte[400]; long t = 0;
        for (int i = 0; i < 100; i++) { int n = 60 + i * 37 % 90; for (int k = 0; k < n; k++) d[k] = (byte)i; r.Add(d, 0, n, t = i * 10, i % 5 == 0); }
        var l = r.Since(0, true, out var data);
        Check(l.Count > 3 && l.Last().Time == t && l[0].Key, "the buffer keeps the newest and starts at a key picture");
        Check(l.All(p => Enumerable.Range((int)p.Offset, p.Length).All(k => data[k] == (byte)(p.Time / 10))), "nothing in it is overwritten");
        Check(l.Zip(l.Skip(1), (a, b) => b.Time - a.Time).All(x => x == 10), "and nothing is missing in between");
        var s = r.Since(t - 25, true, out _); Check(s[0].Key && s[0].Time <= t - 25, "a shorter clip starts at the key picture before it");
        r.Add(new byte[2000], 0, 2000, 5000, true); Check(r.Since(0, true, out _).Last().Time == t, "something too big is left out");
        r.Clear(); Check(r.Count == 0 && r.Since(0, true, out _).Count == 0, "empty again");
    }

    static void Movie()
    {
        byte[] U(int type, int n) => new byte[] { 0, 0, 0, 1, (byte)type }.Concat(Enumerable.Range(0, n).Select(i => (byte)(i % 200 + 3))).ToArray();
        var data = new List<byte>(); var v = new List<Packet>();
        for (int i = 0; i < 120; i++) { bool k = i % 60 == 0; var b = (k ? new byte[0].Concat(U(9, 1)).Concat(U(0x67, 12)).Concat(U(0x68, 4)).Concat(U(0x65, 300)) : U(0x41, 90)).ToArray(); v.Add(new Packet { Time = 777 + i * 10000000L / 60, Offset = data.Count, Length = b.Length, Key = Mp4.HasKey(b, 0, b.Length) }); data.AddRange(b); }
        Check(v[0].Key && !v[1].Key && v.Count(p => p.Key) == 2, "key pictures are found");
        var ad = new byte[95 * 50]; var a = Enumerable.Range(0, 95).Select(i => new Packet { Time = 777 + 90000 + i * 1024L * 10000000 / 48000, Offset = i * 50, Length = 50, Key = true }).ToList();
        string f = Path.GetTempFileName();
        try
        {
            Mp4.Write(f, 1280, 720, data.ToArray(), v, ad, a); Check(Math.Abs(Mp4.LengthOf(f) - 2.03) < .05, "a clip says how long it is (" + Mp4.LengthOf(f).ToString("0.00") + ")");
            var all = File.ReadAllBytes(f); string text = System.Text.Encoding.ASCII.GetString(all); int m = text.IndexOf("mdat"), o = text.IndexOf("moov"); long size = (uint)(all[m - 4] << 24 | all[m - 3] << 16 | all[m - 2] << 8 | all[m - 1]);
            Check(o > 0 && o < m && m - 4 + size == all.Length, "the index is in front and the sizes add up");
            // the first picture is where the index says it is
            int c = text.IndexOf("stco") + 8; int Be(int i) => all[i] << 24 | all[i + 1] << 16 | all[i + 2] << 8 | all[i + 3]; int first = Be(c + 4); Check(first == m + 4 && Be(first) == 301 && all[first + 4] == 0x65, "the index points at the pictures, without the parts players don't want");
            bool threw = false; try { Mp4.Write(f, 1280, 720, data.ToArray(), v.Skip(1).ToList(), ad, a); } catch (InvalidDataException) { threw = true; } Check(threw, "a clip can't start in the middle of a picture");
            var bare = U(0x65, 50); threw = false; try { Mp4.Write(f, 64, 64, bare, new List<Packet> { new Packet { Length = bare.Length, Key = true } }, null, null); } catch (InvalidDataException) { threw = true; } Check(threw, "without a description there's no video");
            Mp4.Write(f, 64, 64, bare, new List<Packet> { new Packet { Length = bare.Length, Key = true } }, null, null, U(0x67, 9).Concat(U(0x68, 3)).ToArray()); Check(Mp4.LengthOf(f) > 0, "a card that hands it over separately works too, and so does a clip without sound");
        }
        finally { File.Delete(f); }
    }

    static void ClipRules()
    {
        Check(ClipJob.Rate(1920, 1080, 60, 1) > 12e6 && ClipJob.Rate(1920, 1080, 60, 1) < 20e6 && ClipJob.Rate(1920, 1080, 30, 1) < ClipJob.Rate(1920, 1080, 60, 1) && ClipJob.Rate(7680, 4320, 60, 3) <= 80e6, "sensible data rates");
        var s = new AppSettings(); s.Clips = new ClipSettings { Seconds = 9999, Tall = 5, Fps = 1000, Quality = 9 }; s.Sanitize(); Check(s.Clips.Seconds <= 300 && s.Clips.Tall == 1080 && s.Clips.Fps == 240 && s.Clips.Quality == 3 && !s.Clips.On, "strange clip settings are cleaned, and clips start switched off");
        var t = new AppSettings(); t.Binds.Add(new KeyBind { Action = "main.down", Key = t.Clips.Key.Clone() }); t.Sanitize(); Check(t.Clips.Key.IsEmpty, "the clip key never takes over a key you use");
        Check(s.Clips.SizeOf(2560, 1440) > 0 && new ClipSettings { Tall = 720 }.SizeOf(2560, 1440) < new ClipSettings { Tall = 0 }.SizeOf(2560, 1440), "smaller pictures make smaller files");
    }

    static void Alerts()
    {
        var now = new DateTime(2026, 12, 22, 20, 0, 0, DateTimeKind.Utc); var sv = new RustServer { Name = "Bay", Alerts = new ServerAlerts { Wipe = true, Queue = 10, Players = 100, Back = true } }; var m = new ServerWatch.Memory(); var wiped = now.AddDays(-3);
        List<ServerWatch.Kind> Ask(int players, int queue, double minutes = 1) { now = now.AddMinutes(minutes); return ServerWatch.Check(sv, m, players < 0 ? null : new RustStatus { Players = players, Max = 200, Queue = queue, Wiped = wiped }, now).Select(x => x.kind).ToList(); }
        Check(Ask(50, 0).Count == 0, "the first answer only shows how things are"); Check(Ask(60, 0).Count == 0, "nothing special, nothing said");
        Check(Ask(120, 0).SequenceEqual(new[] { ServerWatch.Kind.Players }), "it fills up: told once"); Check(Ask(130, 0).Count == 0 && Ask(98, 0).Count == 0 && Ask(101, 0, 20).Count == 0, "hovering around the number isn't told again");
        Check(Ask(200, 40).Count == 0 && Ask(200, 12).Count == 0, "a long queue is no news"); Check(Ask(200, 7).SequenceEqual(new[] { ServerWatch.Kind.Queue }), "a queue that got short is"); Check(Ask(200, 11).Count == 0 && Ask(200, 9).Count == 0, "wobbling around it isn't");
        Check(Ask(-1, 0).Count == 0 && Ask(150, 0).Count == 0, "one missed answer is nothing"); for (int i = 0; i < 4; i++) Ask(-1, 0); Check(Ask(20, 0).SequenceEqual(new[] { ServerWatch.Kind.Back }), "back after being down");
        for (int i = 0; i < 6; i++) Ask(-1, 0); wiped = now; Check(Ask(5, 0).SequenceEqual(new[] { ServerWatch.Kind.Wipe }), "a wipe is told as a wipe, not also as being back"); Check(Ask(9, 0).Count == 0 && sv.Alerts.Wiped > 0, "once");
        // closed overnight
        m = new ServerWatch.Memory(); wiped = now.AddHours(5); Check(Ask(150, 0, 600).Contains(ServerWatch.Kind.Wipe), "a wipe while the app was closed is told at the next start"); m = new ServerWatch.Memory(); wiped = now.AddDays(1); Check(!Ask(150, 0, 60 * 24 * 4).Contains(ServerWatch.Kind.Wipe), "but not days later");
        var none = new RustServer { Name = "New", Alerts = new ServerAlerts { Wipe = true } }; Check(ServerWatch.Check(none, new ServerWatch.Memory(), new RustStatus { Wiped = now.AddHours(-1) }, now).Count == 0, "a server you just added doesn't count as wiped");
        var js = new System.Web.Script.Serialization.JavaScriptSerializer(); var s = new AppSettings(); s.Rust.Servers.Add(new RustServer { Name = "A", Address = "1.2.3.4:28015", Alerts = new ServerAlerts { Queue = 15, Wiped = 5 } }); var b = js.Deserialize<AppSettings>(js.Serialize(s)); b.Sanitize(); Check(b.Rust.Servers[0].Alerts.Queue == 15 && b.Rust.Servers[0].Alerts.Wiped == 5, "alerts survive a save");
    }

    static void Layouts()
    {
        Theme.Dpi = 1; var scr = new Rectangle(1920, 0, 2560, 1440); var sz = new Size(300, 200);
        foreach (var r in new[] { new Rectangle(1920, 0, 300, 200), new Rectangle(4180, 1240, 300, 200), new Rectangle(2777, 333, 300, 200) }) { var p = Spot.Of(scr, r, 0); var q = p.In(scr, sz); Check(Math.Abs(q.X - r.X) <= 1 && Math.Abs(q.Y - r.Y) <= 1, "a spot comes back where it was put"); }
        var low = Spot.Of(scr, new Rectangle(4180, 1240, 300, 200), 0).In(new Rectangle(0, 0, 1280, 960), sz); Check(low.Right == 1280 && low.Bottom == 960, "on a smaller resolution it stays in its corner");
        int m = 14; Rectangle Pull(int x, int y, params Rectangle[] o) => OverlayEditor.Snap(new Rectangle(scr.X + x, y, 300, 200), o, scr, 9, out _, out _);
        Check(Pull(17, 500).X == scr.X + m && Pull(3, 500).X == scr.X && Pull(1133, 622) == new Rectangle(scr.X + 1130, 620, 300, 200) && Pull(400, 400).Location == new Point(scr.X + 400, 400), "it snaps to edges, margins and the middle, and only when it's close");
        Check(Pull(505, 900, new Rectangle(scr.X + 500, 100, 80, 80)).X == scr.X + 500, "and lines up with the others");
        var s = new AppSettings { Layout = new Dictionary<string, Spot> { ["stats"] = new Spot { X = .5, Y = 2 }, ["menu"] = new Spot { X = 1, Y = .5, Size = 900 }, ["zz"] = new Spot() } }; s.Sanitize(); Check(s.Layout.Count == 1 && s.Layout["menu"].Size == 200, "strange layouts are cleaned");
        var a = new AppSettings(); a.Sanitize(); var c = new AppController(a); c.Engine.Init(a, () => { }); c.Runs.StillOpen = (x, y) => true;
        void Front(string n) { typeof(GameWatch).GetProperty("Front").GetSetMethod(true).Invoke(c.Games, new object[] { n }); typeof(AppController).GetMethod("OnFrontChanged", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(c, null); }
        a.Stats.Corner = 3; Check(OverlayEditor.Place(c, "stats", scr, sz) == new Rectangle(scr.Right - m - 300, scr.Bottom - m - 200, 300, 200), "without a layout it's in the corner you picked");
        a.Layout = new Dictionary<string, Spot> { ["stats"] = new Spot { X = 0, Y = 0 } }; c.Runs.SetupFor("RustClient").Layout = new Dictionary<string, Spot> { ["stats"] = new Spot { X = 1, Y = 0 } };
        Front("chrome"); Check(c.SpotOf("stats").X == 0, "your own layout"); Front("RustClient"); Check(c.SpotOf("stats").X == 1 && c.SpotOf("menu") == null, "a game brings its own"); Front("cs2"); Check(c.SpotOf("stats").X == 0, "another game doesn't");
        c.Unplace("stats"); Check(a.Layout == null, "picking a corner takes it back"); using (var b = OverlayEditor.Picture(c, new Rectangle(0, 0, 1280, 720), "RustClient", null)) Check(b.Width == 1280, "the editor draws");
        c.Dispose();
    }
}
