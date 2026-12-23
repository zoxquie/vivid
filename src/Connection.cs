using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Threading;

namespace Vivid
{
    /// <summary>One place on the way to the server, and how it answered.</summary>
    public sealed class Hop
    {
        public string Name = "", Address = ""; public readonly List<double> Ms = new List<double>(); // -1: no answer
        public int Sent => Ms.Count; public int Lost => Ms.Count(m => m < 0); IEnumerable<double> Good => Ms.Where(m => m >= 0);
        public bool Answers => Ms.Any(m => m >= 0);
        public double Usual { get { var l = Good.OrderBy(x => x).ToList(); return l.Count == 0 ? -1 : l[l.Count / 2]; } }
        public double Worst => Answers ? Good.Max() : -1;
        /// <summary>How much it jumps from one answer to the next.</summary>
        public double Jitter { get { var l = Good.ToList(); if (l.Count < 2) return 0; double s = 0; for (int i = 1; i < l.Count; i++) s += Math.Abs(l[i] - l[i - 1]); return s / (l.Count - 1); } }
        public double Loss => Sent == 0 ? 0 : Lost / (double)Sent;
    }

    /// <summary>Asks your router, the internet and a server over and over, to see where it goes wrong.</summary>
    public static class NetCheck
    {
        /// <summary>The router and the network card the internet goes through.</summary>
        public static bool Home(out string router, out bool wifi, out string card)
        {
            router = ""; wifi = false; card = "";
            try
            {
                foreach (var n in NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback && n.NetworkInterfaceType != NetworkInterfaceType.Tunnel).OrderByDescending(n => n.Speed))
                {
                    var g = n.GetIPProperties().GatewayAddresses.Select(a => a.Address).FirstOrDefault(a => a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork && !a.Equals(IPAddress.Any)); if (g == null) continue;
                    router = g.ToString(); wifi = n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211; card = n.Description; return true;
                }
            }
            catch (Exception ex) { Program.Log(ex, quiet: true); }
            return false;
        }

        public static double Ping(string address, int wait = 900) { try { using (var p = new Ping()) { var r = p.Send(address, wait); return r.Status == IPStatus.Success ? Math.Max(1, r.RoundtripTime) : -1; } } catch { return -1; } }

        /// <summary>The internet: a ping, or where those are blocked, how long a normal connection takes to open.</summary>
        public static double Internet(int wait = 900)
        {
            double ms = noPings ? -1 : Ping("1.1.1.1", wait); if (ms >= 0) { pinged = true; return ms; } if (pinged) return -1; // it answers normally, so this one really got lost
            try { using (var s = new System.Net.Sockets.Socket(System.Net.Sockets.AddressFamily.InterNetwork, System.Net.Sockets.SocketType.Stream, System.Net.Sockets.ProtocolType.Tcp)) { var c = System.Diagnostics.Stopwatch.StartNew(); var r = s.BeginConnect(IPAddress.Parse("1.1.1.1"), 443, null, null); if (!r.AsyncWaitHandle.WaitOne(wait)) return -1; s.EndConnect(r); noPings = true; return Math.Max(1, c.Elapsed.TotalMilliseconds); } } catch { return -1; }
        }
        static volatile bool pinged, noPings;

        /// <summary>What the numbers mean and what to do. "server" may be null.</summary>
        public static (string title, string text, int level) Explain(Hop router, Hop net, Hop server, bool wifi)
        {
            bool Bad(Hop h, double jitter) => h != null && h.Answers && (h.Loss > .03 || h.Jitter > jitter);
            string Of(Hop h) => h.Loss > .03 ? Math.Round(h.Loss * 100) + "% got lost" : "it jumps by " + Math.Round(h.Jitter) + " ms";
            if (net == null || net.Sent == 0) return ("", "", 0);
            if (!net.Answers) return router != null && router.Answers ? ("No internet", "Your router answers, but nothing behind it does. Restart the router; if that doesn't help it's your provider.", 2) : ("No connection", "Neither your router nor the internet answers. Check the cable or Wi-Fi.", 2);
            if (Bad(router, 8)) return (wifi ? "It's your Wi-Fi" : "It's your home network", "It already goes wrong between your PC and your router: " + Of(router) + ". " + (wifi ? "A cable fixes this for good. Otherwise use 5 GHz, sit closer, and keep the router out of a cupboard." : "Try another cable or port on the router, and restart it."), 2);
            if (Bad(net, 15)) return ("It's your internet line", "Your home network is fine, but after it " + Of(net) + ". Check whether something is downloading, uploading or streaming. If it's like this all day, call your provider.", 2);
            if (server != null && server.Sent > 0)
            {
                if (!server.Answers) return ("The server doesn't answer", "Your own connection is fine. The server is down, or doesn't answer questions.", 1);
                if (Bad(server, 25)) return ("It's the server, or the way to it", "Your own connection is fine, but on the way to the server " + Of(server) + ". Nothing you can do at home; try again later or pick another server.", 1);
                if (server.Usual > 110) return ("The server is far away", "Everything is steady, but answers take " + Math.Round(server.Usual) + " ms. A server closer to you feels quicker.", 1);
            }
            if (net.Usual > 80) return ("Steady, but slow to answer", "Nothing gets lost, but every answer takes " + Math.Round(net.Usual) + " ms. That's normal for mobile or satellite internet.", 1);
            return ("Your connection is good", "Steady all the way" + (server != null && server.Answers ? " to the server" : "") + ". If it still lags, it's the PC or the server, not your internet.", 0);
        }
    }

    public sealed class ConnectionPage : FlowPage
    {
        static Hop router, net, server; static bool wifi, running; static string card = "", pick = ""; static int job; public const int Rounds = 40;
        public ConnectionPage() { Title = "Connection"; Subtitle = "Rubber-banding or hits that don't count? See if it's your Wi-Fi, your internet or the server."; Split = 0.5f; move.Tick += (s, e) => { if (running && Showing(PageId.Net)) Ui.Form.Invalidate(Rectangle.Ceiling(Top.Bounds)); else move.Stop(); }; }
        public static void Demo(Hop r, Hop n, Hop s, bool w, string name) { router = r; net = n; server = s; wifi = w; card = name; }

        static RustServer Server => Ctl.Settings.Rust.Servers.FirstOrDefault(s => s.Address == pick) ?? (pick == "none" ? null : Ctl.Settings.Rust.Servers.FirstOrDefault());

        void Go()
        {
            if (running || !Native.IsWindows) return; running = true; int my = ++job; var sv = Server; Rebuild();
            var a = new Hop { Name = "Your router" }; var b = new Hop { Name = "The internet", Address = "1.1.1.1" }; var c = sv == null ? null : new Hop { Name = sv.Name, Address = sv.Address }; router = a; net = b; server = c; string query = sv?.Query;
            var t = new Thread(() =>
            {
                try
                {
                    NetCheck.Home(out string gw, out bool w, out string name); a.Address = gw; wifi = w; card = name;
                    for (int i = 0; i < Rounds && my == job; i++)
                    {
                        var clock = System.Diagnostics.Stopwatch.StartNew(); double x = -1, y = -1, z = -1; int left = 3; var done = new ManualResetEvent(false);
                        void Ask(Func<double> f, Action<double> put) => ThreadPool.QueueUserWorkItem(_ => { try { put(f()); } catch { } if (Interlocked.Decrement(ref left) == 0) done.Set(); });
                        Ask(() => gw.Length > 0 ? NetCheck.Ping(gw) : -1, v => x = v); Ask(() => NetCheck.Internet(), v => y = v); Ask(() => query == null ? -1 : RustQuery.Ask(query, 900)?.Ms ?? -1, v => z = v);
                        done.WaitOne(2500); double p = x, q = y, s = z; var f = Ui.Form; if (f == null || f.IsDisposed) return;
                        f.BeginInvoke(new Action(() => { if (my != job) return; if (gw.Length > 0) a.Ms.Add(p); b.Ms.Add(q); c?.Ms.Add(s); Ui.Invalidate(); }));
                        Thread.Sleep((int)Math.Max(20, 300 - clock.ElapsedMilliseconds));
                    }
                }
                catch (Exception ex) { Program.Log(ex, quiet: true); }
                finally { running = false; try { Ui.Form?.BeginInvoke(new Action(() => { if (Ui.Form.Current == PageId.Net) Rebuild(); })); } catch { } }
            }) { IsBackground = true, Name = "Connection check" };
            t.Start();
        }

        /// <summary>The way from your PC to the server: a dot for every stop, with the line between them colored by how it's doing.</summary>
        sealed class Road : Widget
        {
            readonly Button go; public Road(ConnectionPage p) { go = Add(new Button { TextFn = () => running ? "Checking…" : net == null ? "Check it" : "Check again", Icon = Icons.Pulse, IconSize = 16, Style = BtnStyle.Primary, EnabledWhen = () => !running, OnClick = p.Go }); }
            public void Layout(RectangleF r) { Bounds = r; go.Bounds = new RectangleF(r.Right - 28 * S - 140 * S, r.Y + 24 * S, 140 * S, 42 * S); }
            static Color ColorOf(Hop h, double jitter) => h == null || h.Sent == 0 ? Theme.White(60) : !h.Answers || h.Loss > .03 ? Theme.Red : h.Jitter > jitter ? Theme.Amber : Theme.Green;
            protected override void PaintSelf(Graphics g)
            {
                var r = Bounds; Theme.Card(g, r, 20); var v = running || net == null ? (title: running ? "Asking your router, the internet" + (server != null ? " and the server" : "") + "…" : "Where does it go wrong?", text: running ? "Takes about 12 seconds. Leave downloads and games as they usually are, so it sees what you see." : "It asks each stop on the way 40 times and compares the answers.", level: 0) : NetCheck.Explain(router, net, server, wifi);
                float x = r.X + 28 * S, w = go.Bounds.X - x - 20 * S; var c = running || net == null ? Theme.Text : v.level == 0 ? Theme.Green : v.level == 1 ? Theme.Amber : Theme.Red;
                Theme.Txt(g, v.title, Theme.F(21, semibold: true), c, new RectangleF(x, r.Y + 20 * S, w, 30 * S)); Theme.Txt(g, v.text, Theme.F(13.5f), Theme.TextMuted, new RectangleF(x, r.Y + 53 * S, w, 60 * S), Theme.H.Left, false, true);

                var stops = new List<(string name, string sub, Hop hop, Icons.Drawer icon, double jitter)> { ("This PC", wifi ? "On Wi-Fi" : net == null ? "" : "On a cable", null, Icons.Monitor, 0), ("Your router", "", router, Icons.Home, 8), ("The internet", "", net, Icons.Link, 15) };
                if (server != null || net == null && Server != null) stops.Add((Server?.Name ?? "Server", "", server, Icons.Server, 25));
                float y = r.Y + 162 * S, gap = (r.Width - 2 * 90 * S) / (stops.Count - 1), d = 52 * S; float X(int i) => r.X + 90 * S + i * gap;
                for (int i = 1; i < stops.Count; i++)
                {
                    var h = stops[i].hop; var lc = ColorOf(h, stops[i].jitter); float a = X(i - 1) + d / 2 + 8 * S, b = X(i) - d / 2 - 8 * S;
                    using (var p = new Pen(Theme.WithAlpha(lc, h == null || h.Sent == 0 ? 60 : 190), 2.4f * S) { StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawLine(p, a, y, b, y);
                    if (running && Ctl.Settings.Look.Motion) { float t = (float)(Anim.Time * .9 % 1); using (var br = new SolidBrush(Theme.AccentLight)) { float px = a + (b - a) * t; g.FillEllipse(br, px - 3.5f * S, y - 3.5f * S, 7 * S, 7 * S); } }
                    if (h != null && h.Answers) Theme.Txt(g, Math.Round(h.Usual) + " ms", Theme.F(14, semibold: true), Theme.Text, new RectangleF((a + b) / 2 - 60 * S, y - 28 * S, 120 * S, 20 * S), Theme.H.Center);
                }
                for (int i = 0; i < stops.Count; i++)
                {
                    var s = stops[i]; var col = i == 0 ? Theme.Accent : ColorOf(s.hop, s.jitter); var o = new RectangleF(X(i) - d / 2, y - d / 2, d, d); using (var b = new SolidBrush(Theme.Mix(Theme.Surface3, col, .12f))) g.FillEllipse(b, o); using (var p = new Pen(Theme.WithAlpha(col, 200), 1.6f * S)) g.DrawEllipse(p, o);
                    s.icon(g, RectangleF.Inflate(o, -15 * S, -15 * S), Theme.Mix(col, Color.White, .2f)); var tr = new RectangleF(X(i) - Math.Min(gap / 2, 120 * S), y + d / 2 + 8 * S, Math.Min(gap, 240 * S), 20 * S);
                    Theme.Txt(g, s.name, Theme.F(13.5f, semibold: true), Theme.Text, tr, Theme.H.Center); var hp = s.hop;
                    string sub = i == 0 ? s.sub : hp == null || hp.Sent == 0 ? "" : !hp.Answers ? "No answer" : hp.Lost > 0 ? hp.Lost + " of " + hp.Sent + " lost" : "Nothing lost"; tr.Y += 20 * S; Theme.Txt(g, sub, Theme.F(12), hp != null && hp.Sent > 0 && (hp.Loss > .03 || !hp.Answers) ? Theme.Red : Theme.TextMuted, tr, Theme.H.Center);
                }
            }
        }

        /// <summary>Every answer as a bar: tall is slow, red is lost.</summary>
        sealed class Bars : Row
        {
            readonly Hop h; public Bars(Hop h) { this.h = h; H = 96; } public override void Layout(RectangleF r) => Bounds = r;
            protected override void PaintSelf(Graphics g)
            {
                var r = Bounds; Theme.Txt(g, h.Name, Theme.F(14), Theme.Text, new RectangleF(r.X, r.Y + 10 * S, r.Width * .6f, 20 * S));
                Theme.Txt(g, !h.Answers ? "No answer" : "Usually " + Math.Round(h.Usual) + " ms, at worst " + Math.Round(h.Worst), Theme.F(12.5f), Theme.TextMuted, new RectangleF(r.X + r.Width * .4f, r.Y + 10 * S, r.Width * .6f, 20 * S), Theme.H.Right);
                float top = r.Y + 38 * S, hh = 46 * S, w = r.Width / Rounds; double max = Math.Max(30, h.Answers ? h.Worst * 1.05 : 30);
                for (int i = 0; i < Rounds; i++)
                {
                    bool have = i < h.Ms.Count; double m = have ? h.Ms[i] : 0; float bh = !have ? 3 * S : m < 0 ? hh : Math.Max(3 * S, (float)(m / max) * hh); var c = !have ? Theme.White(18) : m < 0 ? Theme.Red : m > h.Usual * 2 + 20 ? Theme.Amber : Theme.Accent;
                    Theme.FillRound(g, new RectangleF(r.X + i * w, top + hh - bh, Math.Max(2, w - 3 * S), bh), 1.5f * S, Theme.WithAlpha(c, have ? 210 : c.A));
                }
            }
        }

        protected override void BuildCards()
        {
            var road = new Road(this); SetTop(road, w => 258 * S, road.Layout);
            var how = Card(0, "Answers", "How steady it is", Icons.Pulse, Theme.Accent);
            if (net == null) how.AddRow(new ControlRow("Nothing measured yet", () => "Press Check it. A game may stay open.", new Label(), 1, 1)); else foreach (var h in new[] { router, net, server }) if (h != null && h.Sent > 0 || h == net) how.AddRow(new Bars(h));
            how.FooterNote = () => net != null && router != null && router.Sent > 0 && !router.Answers && net.Answers ? "Your router doesn't answer this kind of question. Many don't, and it's no problem." : "";

            var sv = Ctl.Settings.Rust.Servers; if (SideBar.Shown(PageId.Rust)) { var to = Card(1, "Server", "Check the way to", Icons.Server, Theme.Hex("#FF8A4C"));
            if (sv.Count == 0) to.AddRow(new ControlRow("No server yet", () => "Add one on the Rust page and it's checked too.", new Button { Text = "Rust page", Style = BtnStyle.Secondary, OnClick = () => Ui.Form.ShowPage(PageId.Rust) }, 110, 38));
            else to.AddRow(new ControlRow("Your server", () => "One of the servers on your Rust page.", Picker(() => Server?.Name ?? "None", () => sv.Select(s => (s.Name, Server == s, (Action)(() => { pick = s.Address; server = null; net = router = null; Rebuild(); }))).Concat(new[] { ("None", Server == null, (Action)(() => { pick = "none"; server = null; Rebuild(); })) })), 220, 38)); }

            var tips = Card(1, "Good to know", "What helps", Icons.Info, Theme.Blue);
            tips.AddRow(new ControlRow("A cable beats everything", () => "Wi-Fi shares the air with your neighbors. A cable to the router is steady.", new Label(), 1, 1));
            tips.AddRow(new ControlRow("Downloads cause lag spikes", () => "One big download or upload in the house can fill the line. Steam and Windows updates count too.", new Button { Text = "Pause updates", Style = BtnStyle.Secondary, OnClick = () => { try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ms-settings:windowsupdate") { UseShellExecute = true }); } catch { } } }, 134, 38));
            if (card.Length > 0) tips.FooterNote = () => "Connected through " + card + ".";
        }
        readonly System.Windows.Forms.Timer move = new System.Windows.Forms.Timer { Interval = 33 };
        public override void Paint(Graphics g) { if (running && !move.Enabled && Ctl.Settings.Look.Motion) move.Start(); base.Paint(g); }
        public override void Release() { job++; move.Dispose(); }
    }
}
