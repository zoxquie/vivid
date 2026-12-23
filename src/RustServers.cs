using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace Vivid
{
    public sealed class RustServer
    {
        public string Name { get; set; } = "";
        /// <summary>What you connect to, "1.2.3.4:28015".</summary>
        public string Address { get; set; } = "";
        /// <summary>Where it answers questions. Often another port.</summary>
        public string Query { get; set; } = "";

        /// <summary>Null: none.</summary>
        public ServerAlerts Alerts { get; set; }

        [ScriptIgnore] public RustStatus Now;
        [ScriptIgnore] public bool Asked;
    }

    public sealed class RustSettings
    {
        public List<RustServer> Servers { get; set; } = new List<RustServer>();
        public void Sanitize()
        {
            Servers = (Servers ?? new List<RustServer>()).Where(s => s != null && RustQuery.TryAddress(s.Address, out _, out _)).GroupBy(s => s.Address).Select(g => g.First()).Take(30).ToList();
            foreach (var s in Servers) { s.Name = RustQuery.CleanName(s.Name); if (s.Name.Length == 0) s.Name = s.Address; if (!RustQuery.TryAddress(s.Query, out _, out _)) s.Query = s.Address; s.Alerts?.Sanitize(); if (s.Alerts != null && !s.Alerts.Any) s.Alerts = null; }
        }
    }

    /// <summary>What a server says about itself.</summary>
    public sealed class RustStatus
    {
        public string Name = "", Map = "";
        public int Players, Max, Queue;
        public DateTime? Wiped;
        public double Ms = -1;
        public int GamePort;
    }

    /// <summary>
    /// Asks Rust servers how busy they are, using the same public question Steam's server list asks. Nothing here
    /// needs an account, and nothing touches the game.
    /// </summary>
    public static class RustQuery
    {
        static readonly byte[] Ask_ = new byte[] { 0xFF, 0xFF, 0xFF, 0xFF, 0x54 }.Concat(Encoding.ASCII.GetBytes("Source Engine Query\0")).ToArray();

        public static bool TryAddress(string s, out string host, out int port)
        {
            host = ""; port = 28015;
            s = (s ?? "").Trim();
            // people paste "client.connect 1.2.3.4:28015", "connect …" or a steam link
            s = Regex.Replace(s, @"^(steam://connect/|(client\.)?connect\s+)", "", RegexOptions.IgnoreCase).Trim().TrimEnd('/');
            var m = Regex.Match(s, @"^([A-Za-z0-9](?:[A-Za-z0-9.-]{0,251}[A-Za-z0-9])?)(?::(\d{1,5}))?$");
            if (!m.Success || !m.Groups[1].Value.Contains(".")) return false;
            host = m.Groups[1].Value;
            if (m.Groups[2].Success && (!int.TryParse(m.Groups[2].Value, out port) || port < 1 || port > 65535)) return false;
            return true;
        }

        public static string CleanName(string s) { s = Regex.Replace(s ?? "", @"[\p{C}\s]+", " ").Trim(); return s.Length > 80 ? s.Substring(0, 80) : s; }

        /// <summary>One server, or null when it doesn't answer. Blocks: call it from a background thread.</summary>
        public static RustStatus Ask(string address, int timeoutMs = 2000)
        {
            if (!TryAddress(address, out string host, out int port)) return null;
            try
            {
                using (var u = new UdpClient())
                {
                    u.Client.ReceiveTimeout = timeoutMs;
                    u.Connect(host, port);
                    IPEndPoint from = null;
                    var clock = Stopwatch.StartNew();
                    u.Send(Ask_, Ask_.Length);
                    var r = u.Receive(ref from);
                    double ms = clock.Elapsed.TotalMilliseconds;
                    for (int tries = 0; tries < 2 && r.Length >= 9 && r[4] == 0x41; tries++) // "say this number back first"
                    {
                        var again = Ask_.Concat(r.Skip(5).Take(4)).ToArray();
                        clock.Restart();
                        u.Send(again, again.Length);
                        r = u.Receive(ref from);
                        ms = clock.Elapsed.TotalMilliseconds;
                    }
                    var s = Parse(r);
                    if (s != null) s.Ms = ms;
                    return s;
                }
            }
            catch { return null; }
        }

        /// <summary>Reads the answer. Rust puts the real numbers in the tags: "mp200,cp153,qp4,born1787160326,…".</summary>
        public static RustStatus Parse(byte[] b)
        {
            try
            {
                if (b == null || b.Length < 12 || BitConverter.ToInt32(b, 0) != -1 || b[4] != 0x49) return null;
                int i = 6;
                string Str() { int e = Array.IndexOf(b, (byte)0, i); if (e < 0) throw new FormatException(); string t = Encoding.UTF8.GetString(b, i, e - i); i = e + 1; return t; }
                var s = new RustStatus { Name = CleanName(Str()), Map = CleanName(Str()) };
                Str(); Str(); // folder, game
                i += 2;       // app id
                s.Players = b[i++]; s.Max = b[i++];
                i += 5;       // bots, kind, system, password, secure
                Str();        // version
                if (i >= b.Length) return s;
                int extra = b[i++];
                if ((extra & 0x80) != 0) { s.GamePort = BitConverter.ToUInt16(b, i); i += 2; }
                if ((extra & 0x10) != 0) i += 8;
                if ((extra & 0x40) != 0) { i += 2; Str(); }
                if ((extra & 0x20) != 0) Tags(s, Str());
                return s;
            }
            catch { return null; }
        }

        static void Tags(RustStatus s, string tags)
        {
            foreach (var t in tags.Split(','))
            {
                var m = Regex.Match(t.Trim(), @"^(mp|cp|qp|born)(\d{1,12})$");
                if (!m.Success) continue;
                long n = long.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
                switch (m.Groups[1].Value)
                {
                    case "mp": s.Max = (int)Math.Min(n, 100000); break;
                    case "cp": s.Players = (int)Math.Min(n, 100000); break;
                    case "qp": s.Queue = (int)Math.Min(n, 100000); break;
                    case "born": if (n > 1300000000 && n < 4000000000) s.Wiped = Unix(n); break;
                }
            }
        }
        static DateTime Unix(long n) => new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(n);

        static string Get(string url)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var r = (HttpWebRequest)WebRequest.Create(url);
            r.UserAgent = "Batware/" + AppInfo.Version; r.Timeout = r.ReadWriteTimeout = 9000; r.AutomaticDecompression = DecompressionMethods.GZip;
            using (var a = r.GetResponse()) using (var t = new StreamReader(a.GetResponseStream(), Encoding.UTF8)) return t.ReadToEnd();
        }

        /// <summary>
        /// A server you typed in by address. Finds the port it answers on: Steam's list knows, otherwise the usual ones are tried.
        /// </summary>
        public static RustServer Find(string address)
        {
            if (!TryAddress(address, out string host, out int port)) return null;
            string ip = host;
            try { ip = Dns.GetHostAddresses(host).First(a => a.AddressFamily == AddressFamily.InterNetwork).ToString(); } catch { return null; }
            var ports = new List<int>();
            try { ports.AddRange(QueryPorts(Get("https://api.steampowered.com/ISteamApps/GetServersAtAddress/v1/?format=json&addr=" + ip), port)); } catch { }
            ports.AddRange(new[] { port, port + 1, port + 2, 28017, 28016 });
            foreach (int p in ports.Distinct().Where(p => p <= 65535))
            {
                var s = Ask(ip + ":" + p, 1200);
                if (s == null || (s.GamePort != 0 && s.GamePort != port)) continue; // another server at the same address
                return new RustServer { Name = s.Name.Length > 0 ? s.Name : host + ":" + port, Address = host + ":" + port, Query = ip + ":" + p, Now = s, Asked = true };
            }
            return null;
        }

        /// <summary>From Steam's answer: the question port of the server players join on "port".</summary>
        public static List<int> QueryPorts(string json, int port)
        {
            var list = new List<int>();
            var o = new JavaScriptSerializer().DeserializeObject(json) as IDictionary<string, object>;
            if (o == null || !o.TryGetValue("response", out var r) || !(r is IDictionary<string, object> d) || !d.TryGetValue("servers", out var l) || !(l is object[] all)) return list;
            foreach (var x in all.OfType<IDictionary<string, object>>())
                if (x.TryGetValue("gameport", out var gp) && Convert.ToInt32(gp) == port && x.TryGetValue("addr", out var a) && TryAddress(a as string, out _, out int q)) list.Add(q);
            return list;
        }

        public sealed class Found { public RustServer Server; public RustStatus Status; }

        /// <summary>Search by name on BattleMetrics' public server list. Throws when it can't be reached.</summary>
        public static List<Found> Search(string text) =>
            ParseSearch(Get("https://api.battlemetrics.com/servers?filter[game]=rust&filter[status]=online&page[size]=20&filter[search]=" + Uri.EscapeDataString(text)));

        public static List<Found> ParseSearch(string json)
        {
            var list = new List<Found>();
            if (!(new JavaScriptSerializer { MaxJsonLength = 8 << 20 }.DeserializeObject(json) is IDictionary<string, object> o) || !o.TryGetValue("data", out var data) || !(data is object[] rows)) return list;
            foreach (var row in rows.OfType<IDictionary<string, object>>())
            {
                if (!row.TryGetValue("attributes", out var at) || !(at is IDictionary<string, object> a)) continue;
                string Str(IDictionary<string, object> d, string k) => d != null && d.TryGetValue(k, out var v) ? v as string ?? "" : "";
                int Num(string k) { try { return a.TryGetValue(k, out var v) && v != null ? Convert.ToInt32(v, CultureInfo.InvariantCulture) : 0; } catch { return 0; } }
                string ip = Str(a, "ip"); int port = Num("port"), q = Num("portQuery");
                if (!TryAddress(ip + ":" + port, out _, out _)) continue;
                var more = a.TryGetValue("details", out var dt) ? dt as IDictionary<string, object> : null;
                var st = new RustStatus { Name = CleanName(Str(a, "name")), Players = Num("players"), Max = Num("maxPlayers"), Map = CleanName(Str(more, "map")) };
                if (DateTime.TryParse(Str(more, "rust_last_wipe"), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var w)) st.Wiped = w;
                list.Add(new Found { Status = st, Server = new RustServer { Name = st.Name.Length > 0 ? st.Name : ip + ":" + port, Address = ip + ":" + port, Query = ip + ":" + (q > 0 ? q : port) } });
            }
            return list;
        }

        public static string JoinLink(RustServer s) => TryAddress(s.Address, out string h, out int p) ? "steam://connect/" + h + ":" + p : null;
    }

    /// <summary>Rust's monthly forced wipe: the first Thursday of the month, at 7 PM in the UK, where Facepunch is.</summary>
    public static class ForcedWipe
    {
        public static DateTime ForMonth(int year, int month)
        {
            var d = new DateTime(year, month, 1);
            while (d.DayOfWeek != DayOfWeek.Thursday) d = d.AddDays(1);
            return DateTime.SpecifyKind(d.AddHours(UkSummer(d) ? 18 : 19), DateTimeKind.Utc);
        }

        /// <summary>UK clocks: forward on the last Sunday of March, back on the last Sunday of October.</summary>
        static bool UkSummer(DateTime day)
        {
            DateTime LastSunday(int m) { var d = new DateTime(day.Year, m, 31); while (d.DayOfWeek != DayOfWeek.Sunday) d = d.AddDays(-1); return d; }
            return day >= LastSunday(3) && day < LastSunday(10);
        }

        public static DateTime Next(DateTime utc)
        {
            var w = ForMonth(utc.Year, utc.Month);
            if (utc < w) return w;
            var n = utc.AddMonths(1);
            return ForMonth(n.Year, n.Month);
        }

        /// <summary>"16 days", "5 h 12 min".</summary>
        public static string Until(TimeSpan t) => t.TotalDays >= 2 ? (int)t.TotalDays + " days" : t.TotalHours >= 1 ? (int)t.TotalHours + " h " + t.Minutes + " min" : Math.Max(0, (int)Math.Ceiling(t.TotalMinutes)) + " min";
        public static string Ago(TimeSpan t) => t.TotalDays >= 2 ? (int)t.TotalDays + " days ago" : t.TotalHours >= 2 ? (int)t.TotalHours + " hours ago" : t.TotalMinutes >= 2 ? (int)t.TotalMinutes + " min ago" : "just now";
    }
}
