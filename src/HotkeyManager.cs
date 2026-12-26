using System;
using System.Collections.Generic;
using System.Windows.Forms;

namespace Vivid
{
    /// <summary>System-wide hotkeys via RegisterHotKey (no keyboard hooks, nothing injected into games).</summary>
    public sealed class HotkeyManager : NativeWindow, IDisposable
    {
        readonly Dictionary<int, Action> actions = new Dictionary<int, Action>();
        /// <summary>The ones you set, to add the same key with Shift, Ctrl or Alt held.</summary>
        readonly List<(Hotkey key, Action act, uint flags)> main = new List<(Hotkey, Action, uint)>();
        int nextId = 1;
        bool suspended;

        public List<string> Failures { get; } = new List<string>();

        public HotkeyManager()
        {
            if (Native.IsWindows) CreateHandle(new CreateParams { Caption = "VividHotkeys" });
        }

        public void Clear()
        {
            if (Handle != IntPtr.Zero)
                foreach (var id in actions.Keys) Native.UnregisterHotKey(Handle, id);
            actions.Clear(); main.Clear(); held.Clear(); extra.Clear();
            Failures.Clear();
        }

        int NewId() { int id = nextId++; if (nextId > 0xBFFF) nextId = 1; return id; }

        /// <summary>Registers a hotkey. Returns false if another app already owns it.</summary>
        public bool Add(Hotkey key, string name, Action action, bool repeat = false)
        {
            if (key == null || key.IsEmpty || Handle == IntPtr.Zero || suspended) return false;
            int id = NewId(); uint flags = repeat ? 0 : Native.MOD_NOREPEAT;
            if (!Native.RegisterHotKey(Handle, id, (uint)key.Mods | flags, (uint)key.Key)) { Failures.Add($"{key} ({name})"); return false; }
            actions[id] = action; main.Add((key.Clone(), action, flags));
            return true;
        }

        // ---- while you play: the same keys with Shift, Ctrl or Alt down as well

        readonly List<int> held = new List<int>(); bool playing;

        /// <summary>
        /// Windows only counts a key as pressed when nothing else is held, so a key would do nothing while you sprint
        /// or crouch. While a game is in front its keys also work with Shift, Ctrl and Alt down.
        /// </summary>
        public bool Playing { get => playing; set { if (playing == value) return; playing = value; Loosen(); } }

        /// <summary>Call this after the keys were registered again.</summary>
        public void Loosen()
        {
            foreach (var id in held) if (actions.Remove(id)) Native.UnregisterHotKey(Handle, id);
            held.Clear(); if (!playing || suspended || Handle == IntPtr.Zero) return;
            var taken = new HashSet<(int, int)>(); foreach (var m in main) taken.Add((m.key.Key, m.key.Mods));
            foreach (var m in main)
                foreach (var k in WithHeld(m.key))
                {
                    if (!taken.Add((k.Key, k.Mods))) continue; // that one does something else of yours
                    int id = NewId(); if (Native.RegisterHotKey(Handle, id, (uint)k.Mods | m.flags, (uint)k.Key)) { actions[id] = m.act; held.Add(id); }
                }
        }

        /// <summary>The key with everything you might be holding for the game, except what belongs to Windows (Alt+Tab, Alt+F4…).</summary>
        public static IEnumerable<Hotkey> WithHeld(Hotkey k)
        {
            if (k == null || k.IsEmpty || (k.Mods & Native.MOD_WIN) != 0) yield break;
            uint free = (Native.MOD_ALT | Native.MOD_CONTROL | Native.MOD_SHIFT) & ~(uint)k.Mods;
            for (uint add = free; add > 0; add = (add - 1) & free) { var h = new Hotkey((Keys)k.Key, (uint)k.Mods | add); if (!OfWindows(h)) yield return h; }
        }
        static bool OfWindows(Hotkey h)
        {
            bool alt = (h.Mods & Native.MOD_ALT) != 0, ctrl = (h.Mods & Native.MOD_CONTROL) != 0;
            switch ((Keys)h.Key)
            {
                case Keys.Tab: case Keys.Escape: return alt || ctrl;
                case Keys.F4: case Keys.Space: case Keys.Enter: case Keys.PrintScreen: return alt;
                case Keys.Delete: return alt && ctrl;
                default: return false;
            }
        }

        // ---- keys that are only ours for a moment (the quick menu's arrows)
        readonly List<int> extra = new List<int>();
        public void AddExtra(Keys key, Action action)
        {
            if (Handle == IntPtr.Zero || suspended) return;
            void Take(uint mods) { int id = NewId(); if (Native.RegisterHotKey(Handle, id, mods, (uint)key)) { actions[id] = action; extra.Add(id); } } // held down, it repeats
            Take(0); foreach (var k in WithHeld(new Hotkey(key))) Take((uint)k.Mods);
        }
        public void ClearExtra() { foreach (var id in extra) if (actions.Remove(id)) Native.UnregisterHotKey(Handle, id); extra.Clear(); }

        /// <summary>While the user is choosing a new key we must not swallow it.</summary>
        public bool Suspended
        {
            get => suspended;
            set { suspended = value; }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_HOTKEY && !suspended)
            {
                if (actions.TryGetValue(m.WParam.ToInt32(), out var a)) try { a(); } catch (Exception ex) { Program.Log(ex, quiet: true); }
                return;
            }
            base.WndProc(ref m);
        }

        public void Dispose()
        {
            Clear();
            if (Handle != IntPtr.Zero) DestroyHandle();
        }
    }
}
