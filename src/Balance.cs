using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace Vivid
{
    /// <summary>
    /// One slider between your game and your friends, like the dial on a gaming headset. In the middle both are as you set
    /// them; to one side the other gets quieter. The middle volumes are kept on disk, so nothing stays turned down by accident.
    /// </summary>
    public sealed partial class Mixer
    {
        /// <summary>The game that's running, or "".</summary>
        public Func<string> Playing = () => "";
        public bool IsChat(SoundApp a) => !a.System && GameWatch.Matches(S.Chat, a.Program);
        bool GameSide(SoundApp a) => !a.System && !IsChat(a) && (IsGame(a) || Playing().Length > 0 && string.Equals(a.Program, Playing(), StringComparison.OrdinalIgnoreCase));
        /// <summary>What's left of a side's volume. All the way over, the other side is silent.</summary>
        public static double Share(int balance, bool chat) => chat ? balance > 0 ? 1 - balance / 100.0 : 1 : balance < 0 ? 1 + balance / 100.0 : 1;

        List<SoundApp> near; int nearAt;
        public void SetBalance(int b, bool fresh = false, bool onlyNew = false)
        {
            S.Balance = b = Math.Max(-100, Math.Min(100, b)); int now = Environment.TickCount; if (fresh || near == null || unchecked((uint)(now - nearAt)) > 1500) { near = Sys.Apps() ?? new List<SoundApp>(); nearAt = now; } // a slider asks many times a second
            var todo = new List<(SoundApp a, string k, double to)>(); bool first = false;
            foreach (var a in near)
            {
                bool chat = IsChat(a), game = GameSide(a); double share = chat || game ? Share(b, chat) : 1;
                foreach (var k in a.Keys)
                {
                    bool had = S.Even.TryGetValue(k, out double even); if (!had) { if (share >= 1) continue; even = S.Saved.TryGetValue(k, out double was) ? was : Sys.VolumeOf(k); if (even < 0) continue; S.Even[k] = even; first = true; }
                    else if (onlyNew) continue;
                    todo.Add((a, k, even * share)); if (share >= 1) S.Even.Remove(k);
                }
            }
            if (todo.Count == 0) return; if (first) saveNow(); // the middle volumes are safe on disk before anything changes
            foreach (var (a, k, to) in todo) { a.Volume = to; if (Quiet && S.Saved.ContainsKey(k)) { S.Saved[k] = to; Sys.SetVolume(k, to * S.QuietLevel / 100); } else Sys.SetVolume(k, to); }
            if (b == 0 && S.Even.Count > 40) S.Even.Clear(); // apps long gone
        }
        /// <summary>Catches apps that opened since.</summary>
        public void KeepBalance() { if (S.Balance != 0) SetBalance(S.Balance, true, true); }
        /// <summary>The app closes: volumes go to the middle, the slider keeps its place for next time.</summary>
        public void RestBalance() { int b = S.Balance; if (b == 0) return; SetBalance(0, true); S.Balance = b; }
        /// <summary>You moved one app yourself: the middle moves with it.</summary>
        void Moved(SoundApp a, string k, double v) { if (!S.Even.ContainsKey(k)) return; double share = Share(S.Balance, IsChat(a)); S.Even[k] = share < .05 ? v : Math.Min(1, v / share); }

        public static string BalanceText(int b) => b == 0 ? "Even" : b == 100 ? "Only game" : b == -100 ? "Only chat" : b > 0 ? "Chat " + (100 - b) + "%" : "Game " + (100 + b) + "%";
    }

    public sealed partial class SoundPage
    {
        /// <summary>The slider with a pad at one end and people at the other.</summary>
        sealed class BalanceRow : Row
        {
            readonly Slider s; public bool Dragging => Ui.Pressed == s;
            public BalanceRow() { H = 74; Name = "Game and chat"; s = Add(new Slider { Min = -100, Max = 100, Default = 0, Step = 5, Get = () => Ctl.Settings.Sound.Balance, Set = v => { Ctl.Sound.SetBalance((int)Math.Round(v / 5) * 5); Ctl.SaveSoon(); Ui.Invalidate(); }, Look = SliderLook.Accent, FillFrom = 0, Format = v => Mixer.BalanceText((int)v) }); }
            public override void Layout(RectangleF r) { Bounds = r; s.Bounds = new RectangleF(r.X + 40 * S, r.Y + 10 * S, r.Width - 80 * S, 30 * S); }
            protected override void PaintSelf(Graphics g)
            {
                int b = Ctl.Settings.Sound.Balance; var r = Bounds; float y = r.Y + 14 * S, i = 22 * S; Icons.People(g, new RectangleF(r.X + 4 * S, y, i, i), Theme.Mix(Theme.TextDim, Theme.Text, (float)Mixer.Share(b, true))); Icons.Pad(g, new RectangleF(r.Right - i - 4 * S, y, i, i), Theme.Mix(Theme.TextDim, Theme.Text, (float)Mixer.Share(b, false)));
                float ty = r.Y + 44 * S; Theme.Txt(g, "Chat", Theme.F(12.5f), Theme.TextMuted, new RectangleF(r.X, ty, 80 * S, 18 * S)); Theme.Txt(g, "Game", Theme.F(12.5f), Theme.TextMuted, new RectangleF(r.Right - 80 * S, ty, 80 * S, 18 * S), Theme.H.Right);
                Theme.Txt(g, Mixer.BalanceText(b), Theme.F(13, semibold: true), b == 0 ? Theme.TextMuted : Theme.AccentLight, new RectangleF(r.X + 80 * S, ty, r.Width - 160 * S, 18 * S), Theme.H.Center);
            }
        }
        BalanceRow bal;
        void BalanceCard()
        {
            var c = Card(1, "Balance", "Game and chat", Icons.People, Theme.Green); bal = c.AddRow(new BalanceRow());
            c.AddRow(new ControlRow("On the chat side", () => { var l = (apps ?? new List<SoundApp>()).Where(Ctl.Sound.IsChat).Select(a => a.Title).Distinct().ToList(); return l.Count > 0 ? string.Join(", ", l) + "." : "Discord and TeamSpeak, once they're open. Friends in another app? Tick it here."; }, Picker(() => "Choose", () =>
            {
                var l = (apps ?? new List<SoundApp>()).Where(a => !a.System && !Ctl.Sound.IsGame(a)).ToList(); if (l.Count == 0) return new (string, bool, Action)[] { ("No apps are making sound", false, null) };
                return l.Select(a => (a.Title, Ctl.Sound.IsChat(a), (Action)(() => { int b = T.Balance; Ctl.Sound.SetBalance(0, true); if (T.Chat.RemoveAll(k => string.Equals(k, a.Program, StringComparison.OrdinalIgnoreCase)) == 0) T.Chat.Add(a.Program); Ctl.Sound.SetBalance(b, true); Ctl.SaveSoon(); Read(); Ui.Invalidate(); })));
            }), 120, 36));
            c.AddRow(new ControlRow("Keys", () => "Turn it while you play, like the dial on a headset.", new Button { Text = "Set keys", Style = BtnStyle.Secondary, OnClick = () => { foreach (var id in new[] { "balance.chat", "balance.game", "balance.even" }) if (Ctl.Settings.Binds.All(b => b.Action != id)) Ctl.Settings.Binds.Add(new KeyBind { Action = id, Amount = 10 }); Ctl.SaveSoon(); Ui.Form.ShowPage(PageId.Keys); (Ui.Form.CurrentPage as FlowPage)?.Rebuild(); } }, 110, 36));
            c.FooterNote = () => "In the middle both are as you set them. Moving it only turns the other side down, and quitting " + AppInfo.Name + " puts the volumes back.";
        }
    }
}
