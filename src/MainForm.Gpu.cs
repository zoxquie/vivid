using System;
using System.Drawing;
using System.Windows.Forms;

namespace Vivid
{
    // The window drawn on the graphics card. Without a usable one everything still works, with a background that stands still.
    public sealed partial class MainForm
    {
        Compositor comp; bool noGpu; int gpuLosses; BackdropMedia media;
        /// <summary>Animated backgrounds and frosted panels are available.</summary>
        public bool OnGpu => comp != null;
        public Compositor Comp => comp;

        LookSettings Look => Ctl.Settings.Look;

        static bool shuffled;
        void EnsureGpu()
        {
            if (Look.Shuffle == 2 || !shuffled) { shuffled = true; if (Backdrops.Next(Look, DateTime.Now, new Random())) { Ctl.SaveSoon(); if (comp != null) SyncBackdrop(); } }
            if (comp != null || noGpu || !Native.IsWindows || !IsHandleCreated || !Look.UseGpu || IntPtr.Size != 8) return;
            try
            {
                ReadScreenHz();
                comp = new Compositor(Handle, ClientSize) { Lost = why => { try { BeginInvoke(new Action(GpuLost)); } catch { } } };
                SetStyle(ControlStyles.OptimizedDoubleBuffer, false); SetStyle(ControlStyles.Opaque, true); DoubleBuffered = false;
                bgCache?.Dispose(); bgCache = null;
                Theme.Frosted = true; Theme.SetGlass(Look); RenderCache.Clear();
                SyncBackdrop();
                comp.Start();
            }
            catch (Exception ex) { Program.Log(ex, quiet: true); noGpu = true; DropGpu(); }
        }

        void DropGpu()
        {
            media?.Dispose(); media = null;
            var c = comp; comp = null;
            if (c == null) return;
            c.Dispose();
            BackdropGallery.Forget();
            Theme.Frosted = false; Theme.SetGlass(Look); RenderCache.Clear();
            SetStyle(ControlStyles.Opaque, false); SetStyle(ControlStyles.OptimizedDoubleBuffer, true); DoubleBuffered = true;
        }

        /// <summary>The driver restarted or the card went away: try again, then make do without.</summary>
        void GpuLost()
        {
            if (IsDisposed) return;
            DropGpu();
            if (++gpuLosses > 2) noGpu = true; else if (Visible) EnsureGpu();
            Invalidate();
        }

        /// <summary>The switch in Settings.</summary>
        public void GpuSettingChanged() { noGpu = false; gpuLosses = 0; if (Look.UseGpu) EnsureGpu(); else DropGpu(); RebuildAll(); }

        protected override void OnHandleDestroyed(EventArgs e) { DropGpu(); base.OnHandleDestroyed(e); }

        void ReadScreenHz()
        {
            try { var m = Ctl.Screens.Sys.Current(Screen.FromHandle(Handle).DeviceName); Compositor.ScreenHz = m != null && m.Hz > 20 ? m.Hz : 60; } catch { }
        }

        /// <summary>Hands the background's settings over and starts or stops a file of yours.</summary>
        public void SyncBackdrop()
        {
            if (comp == null) return;
            var b = Look.Backdrop;
            comp.SetLook(b, Backdrops.ColorsOf(b), Theme.Bg, Look.Frost / 100f, Look.BackFps); comp.SetFeel(Look.PageStyle, Look.Motion && Use > 0 ? Look.MouseLight / 100f : 0);
            string file = b.Kind == "media" ? b.File : "";
            if (media != null && media.File != file) { media.Dispose(); media = null; comp.ForgetMedia(); }
            if (media == null && file.Length > 0)
            {
                media = new BackdropMedia(comp, file) { Failed = n => { try { BeginInvoke(new Action(() => ShowToast("Couldn't play " + n))); } catch { } } };
                media.Start();
            }
            SyncMoving();
        }

        DateTime touched = DateTime.UtcNow, powerAt; bool battery; readonly System.Collections.Generic.Dictionary<string, DateTime> reads = new System.Collections.Generic.Dictionary<string, DateTime>();
        /// <summary>Seconds since you last did something in this window.</summary>
        double Idle => (DateTime.UtcNow - touched).TotalSeconds;
        void Touched() { touched = DateTime.UtcNow; if (uiTimer.Interval != 15 && uiTimer.Enabled) uiTimer.Interval = 15; }
        /// <summary>How much this window may use right now. A laptop on battery always goes light.</summary>
        int Use
        {
            get
            {
                if (Native.IsWindows && (DateTime.UtcNow - powerAt).TotalSeconds > 30) { powerAt = DateTime.UtcNow; bool b = false; try { b = SystemInformation.PowerStatus.PowerLineStatus == PowerLineStatus.Offline; } catch { } if (b != battery) { battery = b; if (comp != null) BeginInvoke(new Action(SyncBackdrop)); } }
                return battery ? 0 : Look.Use;
            }
        }
        public bool OnBattery => battery;
        /// <summary>A page that reads something every second asks here first: behind a game or another window it doesn't need to that often.</summary>
        public bool Rest([System.Runtime.CompilerServices.CallerFilePath] string who = "", [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
        {
            double every = Use == 2 ? 0 : Ctl.GameInFront ? 6 : ActiveForm != this ? 3 : Use == 0 ? 2.9 : 0; if (every == 0) return false;
            string key = who + line; if (reads.TryGetValue(key, out var at) && (DateTime.UtcNow - at).TotalSeconds < every) return true; reads[key] = DateTime.UtcNow; return false; // each reader has its own turn
        }

        /// <summary>The background only moves while you're looking at this window.</summary>
        void SyncMoving()
        {
            if (comp == null) return;
            bool seen = Visible && WindowState != FormWindowState.Minimized, front = ActiveForm == this || (Look.BackAway && Ctl.Runs.Running.Length == 0);
            bool on = seen && front && Look.Motion && Use > 0 && !edit.Visible; // typing: the text box is Windows' own, keep still under it
            comp.Moving = on; double idle = Idle; comp.Rest(Use == 1 && idle > 120, Use == 1 && idle > 12 ? 30 : 0);
            if (media != null) media.Playing = on;
        }

        /// <summary>Blend from what's in the window to what's drawn next.</summary>
        public void Blend() { if (comp != null && Anim.Enabled) comp.ChangePage(new RectangleF(0, 0, ClientSize.Width, ClientSize.Height), 0); }

        /// <summary>The same for the page area, sliding a little. Up is negative.</summary>
        public void BlendPage(float slide)
        {
            if (!Anim.Enabled) return;
            float S = Theme.Scale, w = SideBar.Width(ClientSize.Width), x = Look.SideRight ? 0 : w, y = TopBarH * S;
            if (comp != null) comp.ChangePage(new RectangleF(x, y, ClientSize.Width - w, ClientSize.Height - y), (int)(slide * S));
            else pageFadeAt = DateTime.UtcNow;
        }

        /// <summary>The top of something that scrolls, once it has scrolled.</summary>
        public void FadeEdge(RectangleF r, float strength, Graphics g) { if (comp == null || g != comp.Layer) return; var v = g.VisibleClipBounds; comp.FadeTop(Rectangle.Round(r), Rectangle.Ceiling(v), strength); }

        void PaintGpu(Rectangle clip)
        {
            var size = ClientSize; if (size.Width < 1 || size.Height < 1) return;
            var was = comp.Layer; comp.Resize(size); var g = comp.Layer;
            if (g != was) clip = new Rectangle(Point.Empty, size);
            g.ResetTransform(); g.ResetClip(); g.SetClip(clip); g.Clear(Color.Transparent);
            Anim.BeginFrame();
            Theme.Prepare(g);
            if (clip.Bottom <= TopBarH * Theme.Scale && dialog == null && toastText == null) topBar.Paint(g);
            else { PaintAll(g, size, background: false); if (WantsFrames()) KickFrames(); }
            comp.Commit(clip);
            if (edit.Visible) edit.Invalidate();
        }

        protected override void OnActivated(EventArgs e) { base.OnActivated(e); Touched(); SyncMoving(); }
    }
}
