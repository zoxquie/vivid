using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;

namespace Vivid
{
    /// <summary>How busy each program keeps the processor, from Windows' own list. No program is opened for it, the game least of all.</summary>
    public sealed class BusyPrograms
    {
        [DllImport("ntdll.dll")] static extern int NtQuerySystemInformation(int what, IntPtr buffer, int size, out int need);
        readonly Dictionary<int, long> last = new Dictionary<int, long>(); long at; int room = 1 << 19;

        /// <summary>Share of the whole processor (0–1) per program since the last call. Empty the first time.</summary>
        public unsafe Dictionary<string, double> Read()
        {
            var r = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase); if (!Native.IsWindows || IntPtr.Size != 8) return r;
            IntPtr b = IntPtr.Zero;
            try
            {
                for (int i = 0; ; i++)
                {
                    b = Marshal.AllocHGlobal(room); int hr = NtQuerySystemInformation(5, b, room, out int need); if (hr == 0) break;
                    Marshal.FreeHGlobal(b); b = IntPtr.Zero; if (hr != unchecked((int)0xC0000004) || i > 4) return r; room = Math.Max(need, room) + (1 << 16);
                }
                long now = Stopwatch.GetTimestamp(); double span = at == 0 ? 0 : (now - at) * 1e7 / Stopwatch.Frequency * Environment.ProcessorCount; at = now; var seen = new HashSet<int>();
                for (byte* p = (byte*)b; ; p += *(uint*)p)
                {
                    int pid = (int)*(long*)(p + 80); long used = *(long*)(p + 40) + *(long*)(p + 48);
                    if (pid != 0)
                    {
                        seen.Add(pid);
                        if (last.TryGetValue(pid, out long was) && span > 0 && used > was)
                        {
                            int n = *(ushort*)(p + 56) / 2; char* s = *(char**)(p + 64); string name = s == null || n == 0 ? "System" : new string(s, 0, n); if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) name = name.Substring(0, name.Length - 4);
                            r.TryGetValue(name, out double have); r[name] = have + (used - was) / span;
                        }
                        last[pid] = used;
                    }
                    if (*(uint*)p == 0) break;
                }
                foreach (var gone in last.Keys.Where(k => !seen.Contains(k)).ToList()) last.Remove(gone);
            }
            finally { if (b != IntPtr.Zero) Marshal.FreeHGlobal(b); }
            return r;
        }

        static readonly HashSet<string> Never = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Idle", "Secure System", "Registry", "Vivid", AppInfo.Exe, "EasyAntiCheat", "EasyAntiCheat_EOS" };
        /// <summary>The busiest one that isn't a game, its anti-cheat or this app.</summary>
        public static KeyValuePair<string, double> Top(Dictionary<string, double> l, IEnumerable<string> games) => l.Where(p => !Never.Contains(p.Key) && !GameWatch.Matches(games, p.Key)).OrderByDescending(p => p.Value).FirstOrDefault();
    }

    /// <summary>What a session's drops had in common. Kept with the session, so it can be read again later.</summary>
    public sealed class LagReport
    {
        /// <summary>Seconds with the game in front, and how many of those were much slower than usual.</summary>
        public int Played { get; set; }
        public int Drops { get; set; }
        /// <summary>Of the slow seconds: how many had this going on. The "All" ones count the whole session.</summary>
        public int Memory { get; set; }
        public int Hot { get; set; }
        public int Card { get; set; }
        public int Cpu { get; set; }
        public int Other { get; set; }
        public int CardAll { get; set; }
        public int CpuAll { get; set; }
        public double MemoryMost { get; set; }
        /// <summary>The program that kept the processor busy, and how much of it (0–1).</summary>
        public string Busy { get; set; } = "";
        public double BusyShare { get; set; }
        public double PingUsual { get; set; }
        public double PingWorst { get; set; }
        /// <summary>Times the internet got slow or dropped out, and how many of those already started at the router.</summary>
        public int Spikes { get; set; }
        public int AtHome { get; set; }
        public bool Wifi { get; set; }
        /// <summary>Frames were counted.</summary>
        public bool Counted { get; set; }
        public void Sanitize() { Busy = Busy ?? ""; }
    }

    /// <summary>What it comes down to, in words, with one thing to do about it.</summary>
    public sealed class LagVerdict
    {
        public string Id, Title, Why, Fix; public bool Good;
        /// <summary>Where in the app to do it, if there is a place.</summary>
        public PageId? Page; public string Button;
    }

    /// <summary>Notes once a second how the PC is doing while a game is in front.</summary>
    public sealed class LagLog
    {
        struct Second { public float Fps, Cpu, Gpu, Temp, Memory, Busy; public string Who; }
        readonly List<Second> all = new List<Second>(); readonly List<(double net, double home)> pings = new List<(double, double)>(); public bool Wifi;
        const int Most = 12 * 3600;

        public void Add(StatValues v, string busy = "", double share = 0)
        {
            if (all.Count >= Most) return;
            all.Add(new Second { Fps = (float)v.Fps, Cpu = (float)v.Cpu, Gpu = (float)v.Gpu, Temp = (float)v.GpuTemp, Memory = (float)v.Memory, Who = busy ?? "", Busy = (float)share });
        }
        /// <summary>One round of asking, in ms. -1: no answer. "home" is the router; NaN when it never answers.</summary>
        public void Ping(double net, double home) { if (pings.Count < Most) pings.Add((net, home)); }

        static double Middle(IEnumerable<double> l) { var a = l.OrderBy(x => x).ToList(); return a.Count == 0 ? 0 : a[a.Count / 2]; }

        public LagReport End()
        {
            var r = new LagReport { Played = all.Count, Wifi = Wifi }; if (all.Count == 0) return r;
            var counted = all.Where(s => s.Fps > 0).ToList(); r.Counted = counted.Count >= 30; r.MemoryMost = Math.Round(all.Max(s => s.Memory), 3);
            if (r.Counted)
            {
                double usual = Middle(counted.Select(s => (double)s.Fps)); var slow = new List<Second>(); var who = new Dictionary<string, (int n, double sum)>();
                for (int i = 0; i < all.Count; i++)
                {
                    // the first seconds back in the game are always slow
                    var s = all[i]; bool full = s.Memory >= .93, hot = s.Temp >= 84, card = s.Gpu >= .96, cpu = s.Cpu >= .92; if (card) r.CardAll++; if (cpu) r.CpuAll++;
                    if (s.Fps <= 0 || s.Fps >= usual * .65) continue;
                    slow.Add(s); if (full) r.Memory++; if (hot) r.Hot++; if (card) r.Card++; if (cpu) r.Cpu++;
                    if (s.Who.Length > 0 && s.Busy >= .12) { r.Other++; who.TryGetValue(s.Who, out var w); who[s.Who] = (w.n + 1, w.sum + s.Busy); }
                }
                r.Drops = slow.Count; if (who.Count > 0) { var w = who.OrderByDescending(p => p.Value.n).First(); r.Busy = w.Key; r.BusyShare = Math.Round(w.Value.sum / w.Value.n, 2); }
            }
            var ok = pings.Where(p => p.net >= 0).Select(p => p.net).ToList();
            if (ok.Count >= 5)
            {
                double usual = Middle(ok), limit = Math.Max(usual + 60, usual * 2.2); r.PingUsual = Math.Round(usual); r.PingWorst = Math.Round(ok.Max());
                double home = Middle(pings.Where(p => p.home >= 0).Select(p => p.home));
                foreach (var p in pings) if (p.net < 0 || p.net > limit) { r.Spikes++; if (!double.IsNaN(p.home) && (p.home < 0 || p.home > Math.Max(30, home + 25))) r.AtHome++; }
            }
            return r;
        }
    }

    public static class LagFinder
    {
        /// <summary>The most likely reason first. Always at least one: a session that ran well says so.</summary>
        public static List<LagVerdict> Explain(Session s)
        {
            var l = new List<LagVerdict>(); var r = s.Lag; if (r == null || r.Played < 60) return l; double drops = r.Played > 0 ? r.Drops / (double)r.Played : 0; bool many = r.Counted && r.Drops >= 5 && drops >= .01;
            string secs = History.Seconds(r.Drops);
            void Add(string id, string title, string why, string fix, PageId? page = null, string button = null, bool good = false) => l.Add(new LagVerdict { Id = id, Title = title, Why = why, Fix = fix, Page = page, Button = button, Good = good });
            if (many)
            {
                double Of(int n) => n / (double)r.Drops; string part(int n) => Of(n) > .85 ? "nearly all of them" : Of(n) > .6 ? "most of them" : "about half of them"; string slow = "FPS dropped for " + secs + " in total. ";
                if (Of(r.Memory) >= .5) Add("memory", "Your memory was full", slow + "In " + part(r.Memory) + " the PC had no memory left and had to use the drive instead.", "Close your browser and launchers before you play. The Boost page shows what uses the most.", PageId.Boost, "Show me");
                else if (Of(r.Hot) >= .5 && s.Temp >= 84) Add("hot", "Your graphics card got too hot", slow + "It was at " + Math.Round(s.Temp) + "°C, and at that point it slows itself down.", "Clean the dust out of the PC, and limit FPS in the game to what your screen can show.");
                else if (Of(r.Other) >= .4 && r.Busy.Length > 0) Add("other", BoostPage.Pretty(r.Busy) + " got in the way", slow + "In " + part(r.Other) + " it used about " + Math.Round(r.BusyShare * 100) + "% of your processor.", r.Busy.Equals("MsMpEng", StringComparison.OrdinalIgnoreCase) ? "That's Windows' virus scanner doing a check. Leave the PC on for a while when you're not playing, so it's done by then." : "Close it before you play, or stop it from starting with Windows on the Boost page.", PageId.Boost, "Boost page");
                else if (Of(r.Cpu) >= .5) Add("cpu", "Your processor was the limit", slow + "In " + part(r.Cpu) + " it was completely busy.", "Turn on Full power on the Boost page. In the game, lower shadows, draw distance and the number of objects; a lower resolution won't help here.", PageId.Boost, "Boost page");
                else if (Of(r.Card) >= .5) Add("card", "Your graphics card was the limit", slow + "In " + part(r.Card) + " it was working as hard as it can.", "Lower the graphics settings, or play at a lower resolution. You can set one for just this game.", PageId.Games, "Set it");
                else Add("game", "The game itself slowed down", slow + "Your PC had room to spare: memory, processor and graphics card were all fine.", "Usually that's a new area loading or a busy base, or the server. On a hard disk it's much worse: check the Boost page.", PageId.Boost, "Check my PC");
            }
            int rounds = Math.Max(1, r.Played / 5);
            if (r.Spikes >= 3 && r.Spikes >= rounds * .01)
            {
                bool home = r.AtHome >= r.Spikes * .5;
                Add("net", home ? r.Wifi ? "Your Wi-Fi dropped out" : "Your home network hiccuped" : "Your internet hiccuped", "It got slow or stopped " + r.Spikes + " times" + (r.PingWorst > 0 ? ", up to " + r.PingWorst + " ms instead of " + r.PingUsual : "") + ". " + (home ? "It started at your own router, before the internet." : "Your router was fine, so it's after that: the line or your provider.") + " This feels like teleporting or hits that don't count, not like low FPS.",
                    home ? r.Wifi ? "Use a cable if you can. Otherwise 5 GHz Wi-Fi, and closer to the router." : "Restart the router, and try another cable or port." : "Check whether someone is downloading or streaming, then run the connection check.", PageId.Net, "Check it");
            }
            if (l.Count > 0) return l;
            if (!r.Counted) { if (r.MemoryMost >= .93) Add("memory", "Your memory filled up", "It reached " + Math.Round(r.MemoryMost * 100) + "%. That causes hitches.", "Close your browser and launchers before you play.", PageId.Boost, "Show me"); else Add("nofps", "Nothing stood out", "Memory, heat and internet looked fine. FPS isn't counted yet, so drops can't be seen.", "Allow the FPS counter once and next time it knows more.", PageId.Stats, "Allow", true); return l; }
            Add("good", "It ran well", drops > 0 ? "Only " + secs + " of slow moments, and nothing your PC did wrong." : "No real drops, and nothing your PC did wrong.", r.CardAll > r.Played * .7 ? "Your graphics card was the limit most of the time, which is how it should be." : r.CpuAll > r.Played * .5 ? "Your processor worked hard most of the time. That's what holds more FPS back." : "", null, null, true);
            return l;
        }
    }
}
