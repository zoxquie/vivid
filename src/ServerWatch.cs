using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace Vivid
{
    /// <summary>What you want to hear about one of your servers.</summary>
    public sealed class ServerAlerts
    {
        public bool Wipe { get; set; }
        /// <summary>Tell me when the queue gets shorter than this. 0: off.</summary>
        public int Queue { get; set; }
        /// <summary>Tell me when at least this many are playing. 0: off.</summary>
        public int Players { get; set; }
        /// <summary>Tell me when it's up again after being down.</summary>
        public bool Back { get; set; }
        /// <summary>The last wipe that's known, in seconds since 1970, so one that happens while the app is closed is noticed too.</summary>
        public long Wiped { get; set; }
        public bool Any => Wipe || Queue > 0 || Players > 0 || Back;
        public void Sanitize() { Queue = Math.Max(0, Math.Min(5000, Queue)); Players = Math.Max(0, Math.Min(5000, Players)); Wiped = Math.Max(0, Wiped); }
    }

    /// <summary>
    /// Asks the servers you want alerts for once a minute, also while the window is in the tray, and tells you when
    /// something you picked happens. The same small public question Steam's server list asks; nothing touches the game.
    /// </summary>
    public sealed class ServerWatch : IDisposable
    {
        public enum Kind { Wipe, Queue, Players, Back }
        public sealed class Memory { public bool Seen, QueueArmed, PlayersArmed; public int Down; public readonly Dictionary<Kind, DateTime> Told = new Dictionary<Kind, DateTime>(); }

        readonly AppController ctl; readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 60000 }; readonly Dictionary<string, Memory> mem = new Dictionary<string, Memory>(); int busy;
        public ServerWatch(AppController c) { ctl = c; timer.Tick += (s, e) => AskAll(); spread.Tick += (s, e) => Next(); }
        List<RustServer> Watched => ctl.Settings.Rust.Servers.Where(s => s.Alerts != null && s.Alerts.Any).ToList();
        /// <summary>For the tray: server, what happened, in words.</summary>
        public event Action<RustServer, string, string> Alert;

        /// <summary>Alerts were changed, or a server removed.</summary>
        public void Sync()
        {
            var l = Watched; foreach (var k in mem.Keys.Where(k => l.All(s => s.Address != k)).ToList()) mem.Remove(k);
            if (l.Count == 0) { timer.Stop(); return; }
            if (!timer.Enabled) { timer.Start(); AskAll(); }
        }
        /// <summary>Start over for one server, after its alerts were changed.</summary>
        public void Forget(RustServer s) { mem.Remove(s.Address); Sync(); }

        void AskAll()
        {
            if (!Native.IsWindows || Interlocked.CompareExchange(ref busy, 1, 0) != 0) return;
            var list = Watched.Select(s => (s, q: s.Query)).ToList(); var ui = SynchronizationContext.Current;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    foreach (var (s, q) in list)
                    {
                        RustStatus r = null; for (int i = 0; i < 2 && r == null; i++) r = RustQuery.Ask(q, 2500); // a lost packet isn't a server that's down
                        var sv = s; ui?.Post(o => Heard(sv, r), null);
                    }
                }
                finally { busy = 0; }
            });
        }

        // two servers at once: one after the other, so both can be read
        readonly Queue<(RustServer s, string title, string text)> line = new Queue<(RustServer, string, string)>(); readonly System.Windows.Forms.Timer spread = new System.Windows.Forms.Timer { Interval = 6000 };
        void Next() { spread.Stop(); if (line.Count == 0) return; var (s, t, x) = line.Dequeue(); Alert?.Invoke(s, t, x); spread.Start(); }

        void Heard(RustServer s, RustStatus r)
        {
            if (!ctl.Settings.Rust.Servers.Contains(s) || s.Alerts == null) return;
            s.Asked = true; s.Now = r; if (!mem.TryGetValue(s.Address, out var m)) mem[s.Address] = m = new Memory();
            long was = s.Alerts.Wiped; var news = Check(s, m, r, DateTime.UtcNow); if (news.Count > 0) { line.Enqueue((s, news[0].title, news[0].text)); if (!spread.Enabled) Next(); } // the rest is in its numbers
            if (s.Alerts.Wiped != was) ctl.SaveSoon();
        }

        static readonly DateTime Epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        /// <summary>What there is to tell after an answer (null: none came). Something is told once, when it happens, not every minute it's true.</summary>
        public static List<(Kind kind, string title, string text)> Check(RustServer s, Memory m, RustStatus r, DateTime now)
        {
            var l = new List<(Kind, string, string)>(); var a = s.Alerts;
            bool Say(Kind k, string title, string text) { if (m.Told.TryGetValue(k, out var t) && (now - t).TotalMinutes < 10) return false; m.Told[k] = now; l.Add((k, title, text)); return true; }
            if (r == null) { m.Down++; return l; }
            string count = r.Players + " of " + r.Max + (r.Queue > 0 ? ", " + r.Queue + " waiting" : "");
            bool fresh = false;
            if (r.Wiped.HasValue)
            {
                long w = (long)(r.Wiped.Value - Epoch).TotalSeconds;
                if (a.Wiped > 0 && w > a.Wiped + 600 && a.Wipe && (now - r.Wiped.Value).TotalHours < 24) { fresh = true; Say(Kind.Wipe, s.Name + " wiped", "New map " + ForcedWipe.Ago(now - r.Wiped.Value) + ". " + count + "."); }
                if (w > a.Wiped) a.Wiped = w;
            }
            if (a.Back && m.Down >= 3 && !fresh) Say(Kind.Back, s.Name + " is back", count + ".");
            m.Down = 0;
            // the first answer only says how things are; after that a change counts. It has to move away a bit before it can count again
            if (a.Queue > 0)
            {
                if (m.QueueArmed && r.Queue < a.Queue) { Say(Kind.Queue, r.Queue == 0 ? "No queue on " + s.Name : "Short queue on " + s.Name, count + "."); m.QueueArmed = false; }
                else if (r.Queue >= a.Queue + (m.Seen ? Math.Max(2, a.Queue / 4) : 0)) m.QueueArmed = true;
            }
            if (a.Players > 0)
            {
                if (m.PlayersArmed && r.Players >= a.Players) { Say(Kind.Players, s.Name + " is filling up", count + "."); m.PlayersArmed = false; }
                else if (r.Players < a.Players * (m.Seen ? .85 : 1)) m.PlayersArmed = true;
            }
            m.Seen = true; return l;
        }

        public void Dispose() { timer.Dispose(); spread.Dispose(); }
    }

    /// <summary>Pick what you hear about a server.</summary>
    public sealed class AlertsDialog : Dialog
    {
        static AppController Ctl => Ui.Form.Ctl;
        readonly RustServer sv; readonly ServerAlerts a; readonly List<ControlRow> rows = new List<ControlRow>(); Label lt, lm; Button ok, cancel; readonly Action done;

        public AlertsDialog(RustServer s, Action done) { sv = s; this.done = done; var o = s.Alerts ?? new ServerAlerts(); a = new ServerAlerts { Wipe = o.Wipe, Queue = o.Queue, Players = o.Players, Back = o.Back, Wiped = o.Wiped }; Hh = 412; }

        /// <summary>A switch with a number next to it.</summary>
        sealed class Amount : Widget
        {
            readonly Toggle on; readonly Button less, more; readonly Func<int> get; int kept; readonly int step;
            public Amount(Func<int> get, Action<int> set, int usual, int step)
            {
                this.get = get; this.step = step; kept = get() > 0 ? get() : usual; void Put(int v) { kept = Math.Max(step, Math.Min(5000, v)); set(kept); Ui.Invalidate(); }
                less = Add(new Button { Text = "−", Style = BtnStyle.Ghost, Radius = 8, OnClick = () => Put(kept - step) }); more = Add(new Button { Text = "+", Style = BtnStyle.Ghost, Radius = 8, OnClick = () => Put(kept + step) });
                on = Add(new Toggle { Get = () => get() > 0, Set = v => { set(v ? kept : 0); Ui.Invalidate(); } });
            }
            void Place() { var r = Bounds; float b = 28 * S, y = r.Y + (r.Height - b) / 2; less.Bounds = new RectangleF(r.X, y, b, b); more.Bounds = new RectangleF(r.X + b + 44 * S, y, b, b); on.Bounds = new RectangleF(r.Right - 44 * S, r.Y + (r.Height - 24 * S) / 2, 44 * S, 24 * S); }
            public override void Paint(Graphics g) { Place(); less.Visible = more.Visible = get() > 0; base.Paint(g); }
            protected override void PaintSelf(Graphics g) { if (get() > 0) Theme.Txt(g, get().ToString(), Theme.F(14, semibold: true), Theme.Text, new RectangleF(less.Bounds.Right, Bounds.Y, more.Bounds.X - less.Bounds.Right, Bounds.Height), Theme.H.Center); }
            public override Widget HitTest(PointF p) { Place(); return base.HitTest(p); }
        }

        public override void Build()
        {
            Children.Clear(); rows.Clear(); lt = Add(new Label { Text = "Alerts", Font = Theme.F(18, semibold: true) }); lm = Add(new Label { Text = sv.Name, Font = Theme.F(13), Color = Theme.TextMuted });
            ControlRow Sw(string t, string d, Func<bool> get, Action<bool> set) => new ControlRow(t, () => d, new Toggle { Get = get, Set = v => { set(v); Ui.Invalidate(); } }, 44, 24);
            rows.Add(Add(Sw("It wiped", "Also if it happened while " + AppInfo.Name + " was closed, up to a day later.", () => a.Wipe, v => a.Wipe = v)));
            rows.Add(Add(new ControlRow("Queue shorter than", () => "When it drops below this.", new Amount(() => a.Queue, v => a.Queue = v, 10, 5), 160, 30)));
            rows.Add(Add(new ControlRow("Players at least", () => "When it fills up to this.", new Amount(() => a.Players, v => a.Players = v, 100, 10), 160, 30)));
            rows.Add(Add(Sw("It's back online", "After it was down for a few minutes.", () => a.Back, v => a.Back = v)));
            cancel = Add(new Button { Text = "Cancel", Style = BtnStyle.Secondary, OnClick = () => Ui.Form.CloseDialog() }); ok = Add(new Button { Text = "Save", Style = BtnStyle.Primary, OnClick = Accept });
        }

        public override void Accept()
        {
            if (sv.Now?.Wiped != null && a.Wiped == 0) a.Wiped = (long)(sv.Now.Wiped.Value - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
            sv.Alerts = a.Any ? a : null; Ctl.SaveSoon(); Ctl.Servers.Forget(sv); Ui.Form.CloseDialog(); Ui.Form.ShowToast(a.Any ? "Alerts are on for " + sv.Name : "No alerts for " + sv.Name); done?.Invoke();
        }

        public override void Layout(RectangleF full)
        {
            base.Layout(full); float p = 26 * S, y = Card.Y + 20 * S, w = Card.Width - 2 * p; lt.Bounds = new RectangleF(Card.X + p, y, w, 28 * S); lm.Bounds = new RectangleF(Card.X + p, y + 28 * S, w, 22 * S); y += 58 * S;
            foreach (var r in rows) { r.Layout(new RectangleF(Card.X + p, y, w, 64 * S)); y += 66 * S; }
            float bh = 40 * S, by = Card.Bottom - 22 * S - bh; ok.Bounds = new RectangleF(Card.Right - p - 100 * S, by, 100 * S, bh); cancel.Bounds = new RectangleF(ok.Bounds.X - 110 * S, by, 100 * S, bh);
        }
    }
}
