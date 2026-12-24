using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Media;
using System.Runtime.InteropServices;
using System.Threading;

namespace Vivid
{
    /// <summary>What a few seconds of microphone sound like, in decibels below the loudest possible.</summary>
    public sealed class MicFacts
    {
        public double Noise = -90, Voice = -90, Peak = -90; public int Clipped; public bool Silent, OneSide, Hum, Phone; public double Gap => Voice - Noise;
    }

    public static class MicEar
    {
        public const int Rate = 48000;
        static double Db(double v) => v <= 1e-5 ? -100 : 20 * Math.Log10(v);

        /// <summary>Loudness of every 30 ms, both sides together.</summary>
        static List<double> Frames(short[] d)
        {
            const int N = Rate * 30 / 1000 * 2; var l = new List<double>(); for (int at = 0; at + N <= d.Length; at += N) { double s = 0; for (int i = at; i < at + N; i++) s += d[i] * (double)d[i]; l.Add(Math.Sqrt(s / N) / 32768); } return l;
        }
        /// <summary>How strong one tone is, compared to everything.</summary>
        static double Tone(short[] d, double hz)
        {
            int n = Math.Min(d.Length / 2, Rate * 2); if (n < Rate / 4) return 0; double k = 2 * Math.Cos(2 * Math.PI * hz / Rate), a = 0, b = 0, sum = 0; for (int i = 0; i < n; i++) { double x = (d[i * 2] + d[i * 2 + 1]) / 65536.0; double c = x + k * a - b; b = a; a = c; sum += x * x; }
            return sum <= 0 ? 0 : (a * a + b * b - k * a * b) * 2 / n / sum;
        }

        /// <summary>First you're quiet, then you talk: that tells the room from your voice. Stereo, 48 kHz.</summary>
        public static MicFacts Listen(short[] quiet, short[] voice)
        {
            var f = new MicFacts(); var q = Frames(quiet).OrderBy(x => x).ToList(); var v = Frames(voice).OrderByDescending(x => x).ToList(); if (v.Count == 0) { f.Silent = true; return f; } int most = 0; double left = 0, right = 0;
            for (int i = 0; i < voice.Length; i++) { int x = Math.Abs((int)voice[i]); if (x > most) most = x; if (x >= 32700) f.Clipped++; if (i % 2 == 0) left += x * (double)x; else right += x * (double)x; }
            f.Peak = Db(most / 32768.0); f.Silent = most < 4; f.Noise = q.Count == 0 ? -100 : Db(q[q.Count / 2]); f.Voice = Db(v.Take(Math.Max(1, v.Count * 2 / 5)).Average()); f.OneSide = Math.Max(left, right) > 0 && Math.Min(left, right) < Math.Max(left, right) / 300; f.Hum = f.Noise > -65 && Math.Max(Tone(quiet, 50) + Tone(quiet, 100) + Tone(quiet, 150), Tone(quiet, 60) + Tone(quiet, 120) + Tone(quiet, 180)) > .4; return f;
        }

        /// <summary>In words, the worst first. "level" is Windows' microphone volume, 0–1.</summary>
        public static List<Finding> Say(MicFacts f, double level)
        {
            var l = new List<Finding>(); void Add(string id, int lv, string t, string w, string b = "") => l.Add(new Finding { Id = id, Level = lv, Title = t, Text = w, Button = b });
            if (f.Silent || f.Voice < -62) { Add("none", 2, "It hears nothing", "Check that it's the right microphone, that it isn't muted on the headset or cable, and that Windows lets apps use it.", "Windows"); return l; }
            if (f.Clipped > 40 || f.Peak > -.2) Add("loud", 2, "You're too loud", "Your voice gets cut off at the top and sounds broken. Turn the microphone down a bit, or move it away from your mouth.", level > .3 ? "Turn it down" : ""); else if (f.Voice < -42) Add("soft", 2, "Your friends can hardly hear you", "Turn the microphone up, or bring it closer.", level < .97 ? "Turn it up" : ""); else if (f.Voice < -33) Add("soft", 1, "You're a bit quiet", "A little more volume helps, or bring the microphone closer.", level < .97 ? "Turn it up" : ""); else Add("level", 0, "Your volume is good", "Loud enough, with room for when you get excited.");
            if (f.Gap < 12) Add("noise", 2, "The room is almost as loud as you", "Fans, a keyboard or an open window. Bring the microphone closer and switch on noise suppression in Discord."); else if (f.Gap < 22) Add("noise", 1, "Some noise around you", "Your friends hear the room when you don't talk. Noise suppression in Discord takes most of it out."); else Add("noise", 0, "The background is quiet", "Between your words there's hardly anything to hear.");
            if (f.Hum) Add("hum", 1, "There's a hum in it", "That's power getting into the cable. Try another USB port, or keep the cable away from chargers."); if (f.Phone) Add("phone", 1, "It sounds like a phone call", "Bluetooth headsets send your voice in phone quality. Any wired or USB microphone sounds better, and your game's sound improves too."); if (f.OneSide) Add("side", 1, "Only on one side", "Some programs send it to one ear. In the microphone's own software, look for Mono."); return l.OrderByDescending(x => x.Level).ToList();
        }

        /// <summary>A WAV file in memory, to play it back.</summary>
        public static byte[] Wav(short[] d)
        {
            var m = new MemoryStream(); using (var w = new BinaryWriter(m)) { int n = d.Length * 2; w.Write(new[] { 'R', 'I', 'F', 'F' }); w.Write(36 + n); w.Write(new[] { 'W', 'A', 'V', 'E', 'f', 'm', 't', ' ' }); w.Write(16); w.Write((short)1); w.Write((short)2); w.Write(Rate); w.Write(Rate * 4); w.Write((short)4); w.Write((short)16); w.Write(new[] { 'd', 'a', 't', 'a' }); w.Write(n); foreach (var x in d) w.Write(x); w.Flush(); return m.ToArray(); }
        }
    }

    /// <summary>Records the microphone Windows uses, into memory only.</summary>
    public sealed unsafe class MicTape : IDisposable
    {
        readonly Thread t; volatile bool stop; readonly List<short> got = new List<short>(); public volatile string Error = ""; public volatile bool Phone; public volatile float Level; public volatile bool Open;
        public MicTape() { t = new Thread(Run) { IsBackground = true, Name = "Batware mic check" }; t.SetApartmentState(ApartmentState.MTA); t.Start(); }
        /// <summary>What came in since the last time this was asked.</summary>
        public short[] Take() { lock (got) { var a = got.ToArray(); got.Clear(); return a; } }
        void Run()
        {
            ClipSound.IDevice d = null; ClipSound.IClient c = null; ClipSound.ICapture cap = null;
            try
            {
                d = ClipSound.Microphone(); if (d == null) { Error = "No microphone found"; return; } var id = typeof(ClipSound.IClient).GUID; int hr = d.Activate(ref id, 23, IntPtr.Zero, out object o); if (hr < 0) { Error = "Windows doesn't let apps use the microphone"; return; } c = (ClipSound.IClient)o;
                if (c.MixFormat(out IntPtr mf) >= 0 && mf != IntPtr.Zero) { Phone = *(int*)(mf + 4) <= 16000; Marshal.FreeCoTaskMem(mf); }
                var f = stackalloc byte[18]; *(ushort*)f = 1; *(ushort*)(f + 2) = 2; *(uint*)(f + 4) = MicEar.Rate; *(uint*)(f + 8) = MicEar.Rate * 4; *(ushort*)(f + 12) = 4; *(ushort*)(f + 14) = 16; *(ushort*)(f + 16) = 0;
                hr = c.Initialize(0, 0x88000000, 10000000, 0, f, IntPtr.Zero); if (hr >= 0) { id = typeof(ClipSound.ICapture).GUID; hr = c.Service(ref id, out o); if (hr >= 0) { cap = (ClipSound.ICapture)o; hr = c.Start(); } } if (hr < 0) { Error = hr == unchecked((int)0x80070005) ? "Windows doesn't let apps use the microphone" : "The microphone didn't start"; return; } Open = true;
                while (!stop)
                {
                    Thread.Sleep(15); while (!stop) { if (cap.Next(out uint n) < 0) { Error = "The microphone was unplugged"; return; } if (n == 0) break; if (cap.Get(out IntPtr p, out n, out uint flags, out _, out _) != 0) break; var a = new short[n * 2]; if ((flags & 2) == 0) Marshal.Copy(p, a, 0, a.Length); cap.Release(n); int most = 0; foreach (var x in a) { int y = Math.Abs((int)x); if (y > most) most = y; } Level = Math.Max(most / 32768f, Level * .82f); lock (got) if (got.Count < MicEar.Rate * 2 * 30) got.AddRange(a); }
                }
            }
            catch (Exception ex) { Program.Log(ex, quiet: true); Error = "The microphone didn't start"; }
            finally { try { c?.Stop(); } catch { } if (cap != null) Marshal.ReleaseComObject(cap); if (c != null) Marshal.ReleaseComObject(c); if (d != null) Marshal.ReleaseComObject(d); Open = false; }
        }
        public void Dispose() { stop = true; }
    }

    /// <summary>Two quiet seconds, five seconds of talking, then what your friends hear and what would make it better.</summary>
    public sealed class MicDialog : Dialog
    {
        static AppController Ctl => Ui.Form.Ctl; enum At { Start, Quiet, Talk, Done } At at = At.Start; MicTape tape; short[] quiet, voice; MicFacts facts; List<Finding> says = new List<Finding>(); string error = ""; DateTime since; SoundPlayer player; DateTime playing; readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 30 }; readonly List<float> wave = new List<float>(); Button go, play, close; SliderRow level; double mic = -1; readonly List<FindingRow> rows = new List<FindingRow>();
        const double QuietFor = 2, TalkFor = 5;
        public MicDialog() { W = 600; Hh = 380; Loose = true; timer.Tick += (s, e) => Tick(); }
        public void Demo(MicFacts f, double v) { facts = f; mic = v; at = At.Done; voice = new short[2]; var r = new Random(4); wave.Clear(); for (int i = 0; i < 150; i++) wave.Add((float)(Math.Abs(Math.Sin(i * .11) * Math.Sin(i * .023 + .4)) * .6 + r.NextDouble() * .1)); says = MicEar.Say(f, v); Build(); Layout(Bounds); }

        public override void Build()
        {
            Children.Clear(); rows.Clear(); go = Add(new Button { TextFn = () => at == At.Done ? "Again" : at == At.Start ? "Start" : "Listening…", Icon = Icons.Mic, IconSize = 16, Style = at == At.Done ? BtnStyle.Secondary : BtnStyle.Primary, EnabledWhen = () => at == At.Start || at == At.Done, OnClick = Go }); close = Add(new Button { Text = "Close", Style = BtnStyle.Ghost, OnClick = () => Ui.Form.CloseDialog() });
            play = Add(new Button { TextFn = () => Playing ? "Stop" : "Hear yourself", Icon = Icons.Play, IconSize = 14, Style = BtnStyle.Primary, OnClick = Play }); play.Visible = at == At.Done && voice != null && error.Length == 0;
            if (at == At.Done && error.Length == 0) foreach (var f in says) { var x = f; rows.Add(Add(new FindingRow(x, x.Button.Length == 0 ? (Action)null : () => Fix(x.Id)))); }
            level = mic >= 0 && at != At.Quiet && at != At.Talk ? Add(new SliderRow("Microphone volume", 0, 100, 80, 1, () => mic * 100, v => { mic = v / 100; Ctl.Sound.Sys.Mic = mic; Ui.Invalidate(); }, v => Math.Round(v) + "%", SliderLook.Accent)) : null;
        }
        public override void Opened() { try { mic = Ctl.Sound.Sys.Mic; } catch { } Build(); Layout(Bounds); }
        public override void Closed() { timer.Dispose(); tape?.Dispose(); tape = null; Hush(); }
        public override void Accept() { if (at == At.Start) Go(); else if (at == At.Done) Ui.Form.CloseDialog(); }

        void Go()
        {
            Hush(); tape?.Dispose(); quiet = voice = null; facts = null; says.Clear(); wave.Clear(); error = ""; try { if (Ctl.Sound.Sys.MicMute) { Ctl.Sound.Sys.MicMute = false; Ui.Form.ShowToast("Your microphone was muted. It's on now"); } } catch { }
            tape = new MicTape(); at = At.Quiet; since = DateTime.UtcNow; timer.Start(); Build(); Layout(Bounds); Ui.Invalidate();
        }
        void Tick()
        {
            if (at == At.Quiet || at == At.Talk)
            {
                if (tape.Error.Length > 0) { error = tape.Error; End(); return; } if (!tape.Open) { if ((DateTime.UtcNow - since).TotalSeconds > 6) { error = "The microphone didn't start"; End(); } else if (at == At.Quiet) { } Ui.Invalidate(); return; }
                if (wave.Count == 0) since = DateTime.UtcNow; wave.Add(tape.Level); double t = (DateTime.UtcNow - since).TotalSeconds; if (at == At.Quiet && t >= QuietFor) { quiet = tape.Take(); at = At.Talk; } else if (at == At.Talk && t >= QuietFor + TalkFor) { voice = tape.Take(); bool phone = tape.Phone; facts = MicEar.Listen(quiet, voice); facts.Phone = phone; says = MicEar.Say(facts, mic); End(); return; }
            }
            else if (!Playing) { timer.Stop(); } Ui.Invalidate();
        }
        void End() { tape?.Dispose(); tape = null; at = At.Done; timer.Stop(); Build(); Layout(Bounds); Ui.Invalidate(); }

        bool Playing => player != null && voice != null && (DateTime.UtcNow - playing).TotalSeconds < voice.Length / 2.0 / MicEar.Rate;
        void Play() { if (Playing) { Hush(); return; } Hush(); try { player = new SoundPlayer(new MemoryStream(MicEar.Wav(voice))); player.Play(); playing = DateTime.UtcNow; timer.Start(); } catch (Exception ex) { Program.Log(ex, quiet: true); Ui.Form.ShowToast("Couldn't play it"); } Ui.Invalidate(); }
        void Hush() { try { player?.Stop(); player?.Dispose(); } catch { } player = null; }
        void Fix(string id) { if (id == "none") { BoostPage.OpenSettings("ms-settings:privacy-microphone"); return; } mic = Math.Max(.05, Math.Min(1, mic + (id == "loud" ? -.2 : facts.Voice < -42 ? .3 : .15))); Ctl.Sound.Sys.Mic = mic; Ui.Form.ShowToast("Now at " + Math.Round(mic * 100) + "%. Check again to be sure"); Ui.Invalidate(); }

        public override void Layout(RectangleF full)
        {
            float w = (W - 56) * S, h = 0; foreach (var r in rows) h += r.Measure(w); Hh = Math.Min(full.Height / S - 24, 252 + (level != null ? 56 : 0) + h / S + (rows.Count > 0 ? 6 : 0)); base.Layout(full); float x = Card.X + 28 * S, y = Card.Y + 176 * S; foreach (var r in rows) { float rh = r.Measure(w); r.Layout(new RectangleF(x, y, w, rh)); y += rh; } if (rows.Count > 0) y += 6 * S; level?.Layout(new RectangleF(x, y, w, 52 * S));
            float by = Card.Bottom - 62 * S, r1 = Card.Right - 28 * S; if (at == At.Done) { play.Bounds = new RectangleF(r1 - 156 * S, by, 156 * S, 40 * S); go.Bounds = new RectangleF((play.Visible ? play.Bounds.X - 10 * S : r1) - 104 * S, by, 104 * S, 40 * S); } else go.Bounds = new RectangleF(r1 - 136 * S, by, 136 * S, 40 * S); close.Bounds = new RectangleF(Card.X + 20 * S, by, 84 * S, 40 * S);
        }
        protected override void PaintSelf(Graphics g)
        {
            base.PaintSelf(g); float x = Card.X + 28 * S, w = Card.Width - 56 * S; int bad = says.Count(s => s.Level > 0); double t = wave.Count == 0 ? 0 : (DateTime.UtcNow - since).TotalSeconds;
            string head = at == At.Start ? "How do you sound?" : at == At.Quiet ? "Stay quiet for a moment" : at == At.Talk ? "Now talk like you do in a game" : error.Length > 0 ? error : bad == 0 ? "You sound great" : bad == 1 ? "One thing to improve" : bad + " things to improve", sub = at == At.Start ? "Two seconds of silence, then five of you talking. Nothing is kept." : at == At.Quiet ? "This hears your room." : at == At.Talk ? "Anything will do: \"Two on the roof, I'm going left\"." : error.Length > 0 ? "Plug it in or pick it in Windows' sound settings, then try again." : "This is before Discord's own noise suppression.";
            Theme.Txt(g, head, Theme.F(20, semibold: true), Theme.Text, new RectangleF(x, Card.Y + 20 * S, w, 30 * S)); Theme.Txt(g, sub, Theme.F(13), Theme.TextMuted, new RectangleF(x, Card.Y + 51 * S, w, 22 * S));
            var b = new RectangleF(x, Card.Y + 84 * S, w, 80 * S); Theme.FillRound(g, b, 13 * S, Theme.Black(90)); Theme.StrokeRound(g, b, 13 * S, Theme.White(20), Math.Max(1, S)); int n = 100; float bw = (w - 28 * S) / n; int from = at == At.Done ? 0 : Math.Max(0, wave.Count - n), count = at == At.Done ? wave.Count : Math.Min(n, wave.Count);
            for (int i = 0; i < n; i++)
            {
                float v = 0; if (at == At.Done && count > 0) { int a0 = i * count / n, a1 = Math.Max(a0 + 1, (i + 1) * count / n); for (int k = a0; k < a1 && k < count; k++) v = Math.Max(v, wave[k]); } else if (i < count) v = wave[from + i];
                float hh = Math.Max(2 * S, Math.Min(1, (float)Math.Sqrt(v)) * (b.Height - 22 * S)); float p = at == At.Done && Playing ? (float)((DateTime.UtcNow - playing).TotalSeconds / TalkFor * TalkFor / (QuietFor + TalkFor) + QuietFor / (QuietFor + TalkFor)) : -1; var c = v > .98f ? Theme.Red : p >= 0 && i / (float)n <= p && i / (float)n >= QuietFor / (QuietFor + TalkFor) ? Theme.Green : at == At.Quiet ? Theme.Blue : Theme.Accent;
                Theme.FillRound(g, new RectangleF(b.X + 14 * S + i * bw, b.Y + (b.Height - hh) / 2, Math.Max(1, bw - 2 * S), hh), Math.Min(2 * S, bw / 3), Theme.WithAlpha(c, i < count || at == At.Done ? 220 : 50));
            }
            if (at == At.Quiet || at == At.Talk) { float k = (float)Math.Min(1, at == At.Quiet ? t / QuietFor : (t - QuietFor) / TalkFor); Theme.FillRound(g, new RectangleF(x, Card.Bottom - 84 * S, w, 4 * S), 2 * S, Theme.White(20)); if (k > .01f) Theme.FillRound(g, new RectangleF(x, Card.Bottom - 84 * S, w * k, 4 * S), 2 * S, at == At.Quiet ? Theme.Blue : Theme.Green); }
        }
    }
}
