using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace Vivid
{
    public enum PageId { Home, Filters, Crosshair, Games, Focus, Auto, Boost, Clean, Net, Screen, Clips, Stats, Quick, Keys, Sound, Rust, Extras, History, Settings, Library, Pad, Aim, Second, Gear, Pin, Stream, Crash, Routine, News, Discord, Translate, Programs, Drives, Downloads }

    /// <summary>Borderless, fully custom-drawn main window.</summary>
    public sealed partial class MainForm : Form
    {
        public AppController Ctl { get; }
        public PageId Current { get; private set; } = PageId.Home;

        public const float TopBarH = 64;
        readonly TopBar topBar;
        readonly SideBar side = new SideBar();
        readonly Dictionary<PageId, Page> pages = new Dictionary<PageId, Page>();
        Dialog dialog;

        readonly TextBox edit;
        Action<string> editCommit, editChanged;
        RectangleF editRect;
        bool editPersistent;

        string toastText;
        DateTime toastAt;
        readonly Timer uiTimer;

        DateTime hoverSince;
        Point mouse;
        Bitmap bgCache;
        bool animRequested;
        DateTime lastPulse;

        // Frame clock: while something animates, one frame is painted per display refresh (DwmFlush),
        // so 60, 144 and 240 Hz screens all get even, tear-free motion. Idle, nothing runs.
        System.Threading.Thread frameThread;
        readonly System.Threading.ManualResetEvent framesOn = new System.Threading.ManualResetEvent(false);
        int frameQueued;
        volatile bool closingFrames;
        bool hiResTimer;
        Action frameTick;
        // pages fade in when you switch tabs
        DateTime pageFadeAt = DateTime.MinValue;
        const double PageFadeMs = 180;
        RectangleF lastToastRect;

        readonly NotifyIcon tray;
        bool exiting;
        bool allowShow;
        readonly uint showMsg, quitMsg;

        public MainForm(AppController ctl, bool startHidden)
        {
            Ctl = ctl;
            Ui.Form = this;
            allowShow = !startHidden;

            Text = AppInfo.Name;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Theme.Bg;
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            KeyPreview = true;
            try { Icon = Program.AppIcon; } catch { }

            var wa = Screen.PrimaryScreen.WorkingArea;
            float S = Theme.Scale;
            FitMinimum();
            Size = new Size((int)Math.Min(1340 * S, wa.Width * 0.92), (int)Math.Min(850 * S, wa.Height * 0.92));
            PlaceBack();
            if (Enum.TryParse(ctl.Settings.Look.StartPage, out PageId first)) Current = first;

            edit = new TextBox { Visible = false, BorderStyle = BorderStyle.None, BackColor = Theme.Surface3, ForeColor = Theme.Text };
            BackColor = Theme.Bg;
            edit.KeyDown += Edit_KeyDown;
            edit.TextChanged += (s, e) => editChanged?.Invoke(edit.Text);
            edit.Leave += (s, e) => { if (!editPersistent) EndTextEdit(true); };
            Controls.Add(edit);

            topBar = new TopBar();
            topBar.Build();
            side.Build();

            uiTimer = new Timer { Interval = 15 };
            uiTimer.Tick += UiTick;
            uiTimer.Start();
            StartFrameClock();

            bool rust = SideBar.Shown(PageId.Rust);
            Ctl.Changed += () => { if (!IsDisposed) { if (rust != SideBar.Shown(PageId.Rust)) { rust = !rust; side.Build(); if (pages.Count > 0) DoLayout(); } topBar.Sync(); if (pages.TryGetValue(Current, out var p)) p.Refreshed(); Invalidate(); } };
            Updater.Changed += () =>
            {
                if (IsDisposed || pages.Count == 0) return;
                DoLayout(); Invalidate();
                if (Updater.Status == Updater.State.Ready) ShowToast(AppInfo.Name + " " + Updater.ReadyVersion + " is ready. Restart to use it.");
            };
            Ctl.WasRestored += look => { if (IsDisposed) return; if (look) LookChanged(); else RebuildAll(); };
            Ctl.StructureChanged += () => { if (!IsDisposed) { foreach (var p in pages.Values) p.Build(); if (pages.Count > 0) DoLayout(); Invalidate(); } };
            Ctl.Toast += ShowToast;
            Ctl.Screens.Leaving += () => { if (WindowState == FormWindowState.Normal && before.IsEmpty) before = Bounds; };
            Ctl.Screens.Switched += FitScreen;
            Ctl.ShowWindowRequested = () => { if (Visible && WindowState != FormWindowState.Minimized && ContainsFocus) HideToTray(); else ShowFromTray(); };

            tray = new NotifyIcon { Text = AppInfo.Name, Icon = Program.TrayIcon ?? Icon ?? SystemIcons.Application, Visible = Native.IsWindows };
            tray.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) ShowFromTray(); };
            tray.ContextMenuStrip = BuildTrayMenu();
            try { showMsg = Native.IsWindows ? Native.RegisterWindowMessage("Vivid.ShowWindow") : 0; } catch { }
            try { quitMsg = Native.IsWindows ? Native.RegisterWindowMessage("Vivid.Quit") : 0; } catch { }
            if (!startHidden) DoLayout(); // started in the tray: no page is loaded until you open the window
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (wasMax) { wasMax = false; ToggleMaximize(); }
            placed = true; if (toastText != null) toastAt = DateTime.UtcNow; // said before the window was there
            DoLayout();
            Invalidate();
            Offer();
        }

        // ---------------- where the window was ----------------

        bool wasMax, placed;
        /// <summary>Its size and place from last time, if that's still on one of your screens.</summary>
        void PlaceBack()
        {
            if (!Native.IsWindows) return; var n = ReadPlace(Ctl.Settings.Window); if (n == null) return;
            var r = new Rectangle(n[0], n[1], n[2], n[3]); var scr = Screen.AllScreens.FirstOrDefault(s => { var v = Rectangle.Intersect(s.WorkingArea, new Rectangle(r.X, r.Y, r.Width, 60)); return v.Width >= 240 && v.Height >= 30; }); if (scr == null) return;
            var a = scr.WorkingArea; r.Width = Math.Max(MinimumSize.Width, Math.Min(r.Width, a.Width)); r.Height = Math.Max(MinimumSize.Height, Math.Min(r.Height, a.Height));
            StartPosition = FormStartPosition.Manual; Bounds = r; wasMax = n[4] == 1;
        }
        /// <summary>"x,y,width,height,maximized", or null when it isn't that.</summary>
        public static int[] ReadPlace(string s)
        {
            var p = (s ?? "").Split(','); if (p.Length != 5) return null; var n = new int[5];
            for (int i = 0; i < 5; i++) if (!int.TryParse(p[i], System.Globalization.NumberStyles.AllowLeadingSign, System.Globalization.CultureInfo.InvariantCulture, out n[i]) || Math.Abs((long)n[i]) > 100000) return null;
            return n[2] < 200 || n[3] < 200 ? null : n;
        }
        void NotePlace()
        {
            if (!Native.IsWindows || !placed || IsDisposed) return; bool normal = WindowState == FormWindowState.Normal;
            var r = !normal ? RestoreBounds : Ctl.Screens.Changed && !before.IsEmpty ? before : Bounds; if (r.Width < 200 || r.Height < 200) return;
            string s = string.Join(",", new[] { r.X, r.Y, r.Width, r.Height, WindowState == FormWindowState.Maximized ? 1 : 0 }.Select(x => x.ToString(System.Globalization.CultureInfo.InvariantCulture)));
            if (s != Ctl.Settings.Window) { Ctl.Settings.Window = s; Ctl.SaveSoon(); }
        }
        protected override void OnResizeEnd(EventArgs e) { base.OnResizeEnd(e); NotePlace(); }

        /// <summary>The setup popup, once, for someone who's new. A click next to it closes it.</summary>
        void Offer()
        {
            if (Ctl.Settings.Welcomed || !Native.IsWindows) return; Ctl.Settings.Welcomed = true; Ctl.SaveSoon(); Library.Look(() => { });
            var t = new Timer { Interval = 900 }; t.Tick += (s, e) => { t.Dispose(); if (!IsDisposed && Visible && dialog == null) OpenDialog(new WelcomeDialog()); }; t.Start();
        }
        /// <summary>That dialog is the one that's open.</summary>
        public bool Showing(Dialog d) => dialog == d;

        protected override void OnMove(EventArgs e)
        {
            base.OnMove(e);
            UpdateMaximizedBounds(); FitMaximized();
        }

        bool fitting;
        /// <summary>
        /// Windows works out a maximized window's size from the main screen, so on another one (a bigger one, or after
        /// Win+Shift+arrow) it can come out wrong: put it exactly on the screen it's on, next to the taskbar.
        /// </summary>
        void FitMaximized()
        {
            if (fitting || !Native.IsWindows || !IsHandleCreated || WindowState != FormWindowState.Maximized) return;
            var scr = Screen.FromHandle(Handle); var a = scr.WorkingArea; if (a == scr.Bounds) a.Height -= 1; // a taskbar that hides itself still has to come up
            if (Bounds == a) return; fitting = true; try { Native.SetWindowPos(Handle, IntPtr.Zero, a.X, a.Y, a.Width, a.Height, Native.SWP_NOZORDER | Native.SWP_NOACTIVATE); } finally { fitting = false; }
        }

        void UpdateMaximizedBounds()
        {
            if (!IsHandleCreated || WindowState == FormWindowState.Maximized) return;
            // Keep a maximized borderless window off the taskbar (also when maximized by double-clicking the title area).
            var scr = Screen.FromHandle(Handle);
            MaximizedBounds = new Rectangle(scr.WorkingArea.X - scr.Bounds.X, scr.WorkingArea.Y - scr.Bounds.Y, scr.WorkingArea.Width, scr.WorkingArea.Height);
        }

        // ---------------- window chrome ----------------

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.Style |= Native.WS_MINIMIZEBOX | Native.WS_MAXIMIZEBOX | Native.WS_SYSMENU;
                cp.ClassStyle |= Native.CS_DROPSHADOW;
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (!Native.IsWindows) return;
            OffCamera.Track(this, OffCamera.Kind.Window); try { if (!AllowDrop) AllowDrop = true; } catch { }
            try
            {
                int round = Native.DWMWCP_ROUND;
                Native.DwmSetWindowAttribute(Handle, Native.DWMWA_WINDOW_CORNER_PREFERENCE, ref round, 4);
                int dark = 1;
                Native.DwmSetWindowAttribute(Handle, Native.DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, 4);
            }
            catch { }
            if (allowShow) EnsureGpu();
        }

        // ---------------- files dropped on the window ----------------

        static string[] Dropped(DragEventArgs e) { try { return e.Data.GetDataPresent(DataFormats.FileDrop) ? e.Data.GetData(DataFormats.FileDrop) as string[] ?? new string[0] : new string[0]; } catch { return new string[0]; } }
        protected override void OnDragEnter(DragEventArgs e) { base.OnDragEnter(e); e.Effect = Dropped(e).Length > 0 && (dialog != null || Dropped(e).Any(CopyLookDialog.IsPicture)) ? DragDropEffects.Copy : DragDropEffects.None; }
        protected override void OnDragDrop(DragEventArgs e)
        {
            base.OnDragDrop(e); var f = Dropped(e); if (f.Length == 0) return; if (dialog != null) { if (!dialog.Drop(f)) ShowToast("That can't be used here"); return; }
            var pic = f.FirstOrDefault(CopyLookDialog.IsPicture); if (pic != null) OpenDialog(new CopyLookDialog(pic));
        }

        protected override void SetVisibleCore(bool value)
        {
            if (!allowShow)
            {
                value = false;
                if (!IsHandleCreated) CreateHandle();
            }
            base.SetVisibleCore(value);
        }

        public void ShowFromTray()
        {
            allowShow = true; unloadLater = false;
            Ctl.Quietly(false);
            EnsureGpu();
            comp?.Open();
            DoLayout();
            Show();
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate();
            if (Native.IsWindows) Native.SetForegroundWindow(Handle);
            Offer();
        }

        void HideToTray()
        {
            NotePlace(); Hide();
            // nobody is looking: give the memory back while you play. Something that's being saved goes on first
            if (dialog != null && dialog.Busy) unloadLater = true; else Unload();
            if (!Ctl.Settings.TrayHintShown && Native.IsWindows)
            {
                Ctl.Settings.TrayHintShown = true;
                Ctl.SaveSoon();
                tray.ShowBalloonTip(3000, AppInfo.Name + " is still running", "Filters and hotkeys stay active. Open " + AppInfo.Name + " from the tray icon.", ToolTipIcon.Info);
            }
        }

        bool unloadLater;
        /// <summary>Lets go of every page, picture and list. They come back when you open the window.</summary>
        void Unload()
        {
            unloadLater = false; CloseDialog();
            DropGpu();
            Ui.Hover = Ui.Pressed = null;
            foreach (var p in pages.Values) p.Release();
            pages.Clear();
            Anim.Clear();
            RenderCache.Clear();
            Scene.Unload(); CardArt.Unload(); SightCatalog.Unload();
            bgCache?.Dispose(); bgCache = null;
            picture?.Dispose(); picture = null; pictureOf = null;
            System.Runtime.GCSettings.LargeObjectHeapCompactionMode = System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce;
            GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
            Ctl.Quietly(true);
        }

        Rectangle before; // where the window was on the normal resolution
        /// <summary>A smaller desktop: come along so nothing is off screen. Back to normal: back to where it was.</summary>
        void FitScreen()
        {
            if (IsDisposed || !Native.IsWindows) return; FitMinimum(); ReadScreenHz();
            if (!Ctl.Screens.Changed) { if (!before.IsEmpty && WindowState == FormWindowState.Normal) Bounds = before; before = Rectangle.Empty; }
            else if (WindowState == FormWindowState.Normal)
            {
                var wa = Screen.FromHandle(Handle).WorkingArea; int w = Math.Min(Width, wa.Width), h = Math.Min(Height, wa.Height);
                Bounds = new Rectangle(Math.Max(wa.X, Math.Min(Left, wa.Right - w)), Math.Max(wa.Y, Math.Min(Top, wa.Bottom - h)), w, h);
            }
            if (pages.Count > 0) { DoLayout(); Invalidate(); }
        }

        void FitMinimum()
        {
            var wa = Screen.PrimaryScreen.WorkingArea; float S = Theme.Scale;
            MinimumSize = new Size((int)Math.Min(1100 * S, wa.Width), (int)Math.Min(620 * S, wa.Height));
        }

        /// <summary>Only what's behind the pages changed.</summary>
        public void BackgroundChanged() { bgCache?.Dispose(); bgCache = null; SyncBackdrop(); if (comp == null) Invalidate(); }

        // ---------------- setup codes ----------------

        public void CopyPack(Pack p)
        {
            try { Clipboard.SetText(p.Code()); ShowToast("Code copied. Paste it anywhere"); }
            catch { ShowToast("Could not use the clipboard"); }
        }

        public void SavePack(Pack p)
        {
            using (var dlg = new SaveFileDialog { Filter = AppInfo.Name + " setup (*.batware)|*.batware", FileName = MakeFileName(p.Name) + ".batware", Title = "Save setup" })
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                try { File.WriteAllText(dlg.FileName, p.Json()); ShowToast("Setup saved"); }
                catch { ShowToast("Could not write that file"); }
            }
        }

        public void PastePack()
        {
            string t = "";
            try { t = Clipboard.ContainsText() ? Clipboard.GetText() : ""; } catch { }
            if (!UsePack(t) && !UseOldCode(t)) ShowToast("There's no setup code on the clipboard");
        }

        /// <summary>Filter codes and crosshair codes from before setups existed.</summary>
        bool UseOldCode(string t)
        {
            int n = 0;
            try { if (t.TrimStart().StartsWith("VIVID1:", StringComparison.OrdinalIgnoreCase)) n = Ctl.Import(Storage.FromShareCodeOrJson(t)); } catch { }
            if (n > 0) { ShowToast("Filter added"); return true; }
            n = Ctl.Cross.Import(t);
            if (n > 0) ShowToast(n == 1 ? "Crosshair added" : n + " crosshairs added");
            return n > 0;
        }

        /// <summary>Says what's in a code and asks before using it. False when it isn't one.</summary>
        bool UsePack(string t)
        {
            var p = Pack.Read(t);
            if (p == null) return false;
            var changes = new List<string>();
            if (p.Game != null) changes.Add("your " + GameWatch.Pretty(p.Game.Program) + " setup");
            if (p.Stats != null) changes.Add("your stats overlay");
            if (p.Look != null) changes.Add("the app theme");
            Confirm("Use this setup?", "It has " + p.Contents() + "." + (changes.Count > 0 ? " This replaces " + string.Join(" and ", changes) + "." : " Yours stay as they are."), "Use it", () =>
            {
                p.Use(Ctl);
                if (p.Look != null) LookChanged(); else RebuildAll();
                ShowToast("Setup added");
            });
            return true;
        }

        /// <summary>Colors, corners, font or size changed: draw everything again in the new look.</summary>
        public void LookChanged()
        {
            float was = Theme.Scale;
            Blend();
            Theme.Apply(Ctl.Settings.Look);
            RenderCache.Clear();
            bgCache?.Dispose(); bgCache = null;
            edit.BackColor = Theme.Surface3; edit.ForeColor = Theme.Text; BackColor = Theme.Bg;
            if (Ctl.Osd != null) Ctl.Osd.Look = Ctl.Settings.Look;
            if (Theme.Scale != was) FitMinimum();
            SyncBackdrop();
            tray.ContextMenuStrip?.Dispose();
            tray.ContextMenuStrip = BuildTrayMenu();
            RebuildAll();
            Ctl.LookChanged();
        }

        DateTime asked;
        /// <summary>A video that's being saved would be lost: the second time within a few seconds it really quits.</summary>
        bool MayQuit()
        {
            if (dialog == null || !dialog.Busy || (DateTime.UtcNow - asked).TotalSeconds < 15) return true; asked = DateTime.UtcNow; ShowFromTray(); ShowToast("A video is still being saved. Quit once more to stop it"); return false;
        }

        public void ExitApp()
        {
            exiting = true;
            Close();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!exiting && e.CloseReason == CloseReason.UserClosing && Ctl.Settings.CloseToTray)
            {
                e.Cancel = true;
                HideToTray();
                return;
            }
            if (!exiting && e.CloseReason == CloseReason.UserClosing && !MayQuit()) { e.Cancel = true; return; }
            EndTextEdit(true); NotePlace();
            base.OnFormClosing(e);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            tray.Visible = false;
            tray.Dispose();
            base.OnFormClosed(e);
        }

        protected override void WndProc(ref Message m)
        {
            if (showMsg != 0 && m.Msg == showMsg) { ShowFromTray(); return; }
            // another copy of Vivid (usually a newer one you just opened) is taking over
            if (quitMsg != 0 && m.Msg == quitMsg) { BeginInvoke(new Action(ExitApp)); return; }
            if (m.Msg == Native.WM_NCHITTEST)
            {
                base.WndProc(ref m);
                long lp = m.LParam.ToInt64();
                var p = PointToClient(new Point((short)(lp & 0xFFFF), (short)((lp >> 16) & 0xFFFF)));
                int ht = ChromeHitTest(p);
                if (ht != Native.HTCLIENT) m.Result = new IntPtr(ht);
                return;
            }
            base.WndProc(ref m);
        }

        int ChromeHitTest(Point p)
        {
            float S = Theme.Scale;
            if (WindowState == FormWindowState.Normal)
            {
                int b = (int)(6 * S);
                bool l = p.X < b, r = p.X >= ClientSize.Width - b, t = p.Y < b, bo = p.Y >= ClientSize.Height - b;
                if (t && l) return Native.HTTOPLEFT;
                if (t && r) return Native.HTTOPRIGHT;
                if (bo && l) return Native.HTBOTTOMLEFT;
                if (bo && r) return Native.HTBOTTOMRIGHT;
                if (l) return Native.HTLEFT;
                if (r) return Native.HTRIGHT;
                if (t) return Native.HTTOP;
                if (bo) return Native.HTBOTTOM;
            }
            if (dialog == null && p.Y < TopBarH * S && HitTest(p) == null) return Native.HTCAPTION;
            return Native.HTCLIENT;
        }

        public void ToggleMaximize()
        {
            if (WindowState == FormWindowState.Maximized) WindowState = FormWindowState.Normal;
            else
            {
                UpdateMaximizedBounds();
                WindowState = FormWindowState.Maximized;
            }
        }

        // ---------------- pages & layout ----------------

        /// <summary>The page if it was opened before, otherwise null.</summary>
        public Page Built(PageId id) => pages.TryGetValue(id, out var p) ? p : null;

        /// <summary>Opening Settings a second time goes back to where you were, unless "stay".</summary>
        public void ShowPage(PageId id, bool stay = false)
        {
            EndTextEdit(true);
            CancelKeyCapture();
            foreach (var o in pages) if (o.Key != id) o.Value.Left();
            var before = Current; held = null;
            if (id == Current && id == PageId.Settings && !stay) id = cameFrom;
            if (Current != id) cameFrom = Current;
            if (id != before && (before == PageId.Boost || before == PageId.Gear || before == PageId.Clean)) Todo.Stale = true;
            Current = id; if (!walking && Visible) { trail.Note(before); trail.Note(id); }
            if (Current == PageId.Settings) Ctl.Engine.ProbeNv(); // fills in the vibrance status line
            if (Current != before) BlendPage(SideBar.IndexOf(Current) > SideBar.IndexOf(before) ? 18 : -18);
            DoLayout();
            Invalidate();
            KickFrames();
        }

        PageId cameFrom = PageId.Home;

        public Page CurrentPage => PageOf(Current);

        /// <summary>Pages are made the first time you open them.</summary>
        public Page PageOf(PageId id)
        {
            if (pages.TryGetValue(id, out var p)) return p;
            p = pages[id] = Make(id);
            p.Build();
            return p;
        }

        static Page Make(PageId id)
        {
            switch (id)
            {
                case PageId.Filters: return new FiltersPage();
                case PageId.Crosshair: return new CrosshairPage();
                case PageId.Games: return new GamesPage();
                case PageId.Library: return new LibraryPage();
                case PageId.Pad: return new ControllerPage();
                case PageId.Aim: return new AimPage();
                case PageId.Second: return new SecondPage();
                case PageId.Gear: return new GearPage();
                case PageId.Pin: return new PinPage();
                case PageId.Crash: return new CrashPage();
                case PageId.Routine: return new RoutinePage();
                case PageId.News: return new NewsPage();
                case PageId.Discord: return new DiscordPage();
                case PageId.Translate: return new TranslatePage();
                case PageId.Programs: return new ProgramsPage();
                case PageId.Drives: return new DrivesPage();
                case PageId.Downloads: return new DownloadsPage();
                case PageId.Stream: return new StreamPage();
                case PageId.Auto: return new AutoPage();
                case PageId.Boost: return new BoostPage();
                case PageId.Clean: return new CleanPage();
                case PageId.Extras: return new ExtrasPage();
                case PageId.Focus: return new FocusPage();
                case PageId.Net: return new ConnectionPage();
                case PageId.Stats: return new StatsPage();
                case PageId.Sound: return new SoundPage();
                case PageId.Rust: return new RustPage();
                case PageId.Quick: return new QuickPage();
                case PageId.Screen: return new ResolutionPage();
                case PageId.Keys: return new KeysPage();
                case PageId.Clips: return new ClipsPage();
                case PageId.History: return new HistoryPage();
                case PageId.Settings: return new SettingsPage();
                default: return new HomePage();
            }
        }

        public void RebuildAll()
        {
            foreach (var p in pages.Values.ToList()) p.Build();
            topBar.Build();
            side.Build();
            DoLayout();
            Invalidate();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            UpdateMaximizedBounds(); FitMaximized();
            if (pages.Count > 0) { topBar.Sync(); DoLayout(); }
        }

        public void DoLayout()
        {
            RenderCache.FitWindow(ClientSize);
            float S = Theme.Scale;
            var cs = ClientSize;
            topBar.Layout(new RectangleF(0, 0, cs.Width, TopBarH * S));
            float sw = SideBar.Width(cs.Width);
            bool right = Look.SideRight; float left = right ? 0 : sw;
            side.Layout(new RectangleF(right ? cs.Width - sw : 0, TopBarH * S, sw, cs.Height - TopBarH * S));
            var area = new RectangleF(left + 24 * S, TopBarH * S + 22 * S, cs.Width - sw - 48 * S, cs.Height - TopBarH * S - 44 * S);
            comp?.SetTitle(new RectangleF(left, TopBarH * S, (cs.Width - sw) * 0.62f, 130 * S));
            var cur = CurrentPage;
            foreach (var p in pages.Values) p.Visible = false;
            cur.Visible = true;
            cur.Layout(area);
            dialog?.Layout(new RectangleF(0, 0, cs.Width, cs.Height));
            if (edit.Visible && !editPersistent) EndTextEdit(true);
        }

        public Widget HitTest(PointF p)
        {
            if (dialog != null) return dialog.HitTest(p);
            if (topBar.Find.List is Widget l && l.Bounds.Contains(p)) return l;
            return topBar.HitTest(p) ?? side.HitTest(p) ?? CurrentPage.HitTest(p);
        }

        // ---------------- painting ----------------

        protected override void OnPaint(PaintEventArgs e)
        {
            if (!uiTimer.Enabled) uiTimer.Start();
            if (comp != null) { PaintGpu(e.ClipRectangle); return; }
            var g = e.Graphics;
            Anim.BeginFrame();
            Theme.Prepare(g);
            // Only the status pill is pulsing: repaint just the top bar for those frames.
            bool topOnly = e.ClipRectangle.Bottom <= TopBarH * Theme.Scale && dialog == null && toastText == null;
            PaintBackground(g, ClientSize);
            if (topOnly) { topBar.Paint(g); return; }
            PaintAll(g, ClientSize, background: false);
            if (WantsFrames()) KickFrames(); // start the next frame on the next refresh, not the next timer tick
        }

        public void RequestAnimationFrame() { animRequested = true; KickFrames(); }

        static System.Drawing.Imaging.ImageAttributes fadeAttr;
        static int fadeAlpha = -1;
        static System.Drawing.Imaging.ImageAttributes FadeAttributes(int alpha)
        {
            if (alpha == fadeAlpha && fadeAttr != null) return fadeAttr;
            fadeAttr?.Dispose();
            fadeAttr = new System.Drawing.Imaging.ImageAttributes();
            fadeAttr.SetColorMatrix(new System.Drawing.Imaging.ColorMatrix { Matrix33 = alpha / 255f });
            fadeAlpha = alpha;
            return fadeAttr;
        }

        bool PageFading => (DateTime.UtcNow - pageFadeAt).TotalMilliseconds < PageFadeMs;

        bool ToastMoving
        {
            get
            {
                if (toastText == null) return false;
                double ms = (DateTime.UtcNow - toastAt).TotalMilliseconds;
                return ms < 160 || ms > toastMs - 340; // fading in, fading out or about to clear
            }
        }

        bool WantsFrames() => animRequested || ToastMoving || PageFading || Anim.Busy;

        /// <summary>Marks what moves this frame for repainting. False when nothing is animating.</summary>
        bool AnimateNow()
        {
            if (!Visible || WindowState == FormWindowState.Minimized) return false;
            bool any = false;
            if (animRequested || PageFading) { animRequested = false; Invalidate(); return true; }
            if (ToastMoving)
            {
                any = true;
                var tr = lastToastRect.IsEmpty ? new RectangleF(0, ClientSize.Height - 120 * Theme.Scale, ClientSize.Width, 120 * Theme.Scale) : RectangleF.Inflate(lastToastRect, 24 * Theme.Scale, 24 * Theme.Scale);
                Invalidate(Rectangle.Ceiling(tr));
            }
            if (Anim.Busy)
            {
                any = true;
                // repaint just the widgets that are still animating
                if (Anim.DirtyArea(out var area)) Invalidate(area); else Invalidate();
            }
            return any;
        }

        void StartFrameClock()
        {
            if (!Native.IsWindows) return; // previews and tests use the timer
            frameTick = FrameTick;
            frameThread = new System.Threading.Thread(() =>
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                double last = 0;
                while (!closingFrames)
                {
                    framesOn.WaitOne();
                    if (closingFrames) break;
                    int hr;
                    try { hr = Native.DwmFlush(); } catch { hr = -1; }
                    double now = clock.Elapsed.TotalMilliseconds;
                    // DwmFlush returns straight away when the compositor has nothing to do: don't spin
                    if (hr != 0 || now - last < 2) { System.Threading.Thread.Sleep(hr != 0 ? 7 : 3); now = clock.Elapsed.TotalMilliseconds; }
                    last = now;
                    if (System.Threading.Interlocked.CompareExchange(ref frameQueued, 1, 0) != 0) continue; // last frame still painting
                    try { if (IsHandleCreated && !IsDisposed) BeginInvoke(frameTick); else frameQueued = 0; }
                    catch { frameQueued = 0; }
                }
            }) { IsBackground = true, Name = "Batware frames", Priority = System.Threading.ThreadPriority.AboveNormal };
            frameThread.Start();
        }

        void FrameTick()
        {
            frameQueued = 0;
            if (!AnimateNow()) { StopFrames(); return; }
            Update(); // paint now, right after the refresh, instead of whenever WM_PAINT comes round
        }

        void KickFrames()
        {
            if (frameThread == null || closingFrames) return;
            if (!hiResTimer) { try { Native.timeBeginPeriod(1); hiResTimer = true; } catch { } }
            framesOn.Set();
        }

        void StopFrames()
        {
            framesOn.Reset();
            if (hiResTimer) { try { Native.timeEndPeriod(1); } catch { } hiResTimer = false; }
        }

        Bitmap picture; string pictureOf;
        Bitmap Picture()
        {
            var b = Ctl.Settings.Look.Backdrop; string f = b.Kind == "media" && !Backdrops.IsVideo(b.File) ? b.File : "";
            if (f.Length == 0) return null;
            if (pictureOf == f && picture != null) return picture;
            picture?.Dispose(); picture = null; pictureOf = f;
            try { using (var img = Image.FromFile(f)) picture = new Bitmap(img); } catch { }
            return picture;
        }

        /// <summary>Deep background with soft coloured light and a faint dot grid. Cached per window size.</summary>
        void PaintBackground(Graphics g, Size size)
        {
            if (bgCache == null || bgCache.Size != size)
            {
                bgCache?.Dispose();
                bgCache = new Bitmap(Math.Max(1, size.Width), Math.Max(1, size.Height), System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                using (var bg = Graphics.FromImage(bgCache))
                {
                    Theme.Prepare(bg);
                    bg.Clear(Theme.Bg);
                    float w = size.Width, h = size.Height, S = Theme.Scale;
                    var look = Ctl.Settings.Look;
                    if (Picture() is Bitmap pic)
                    {
                        // fill the window with it, then darken it so text stays readable
                        float k = Math.Max(w / pic.Width, h / pic.Height), pw = pic.Width * k, ph = pic.Height * k;
                        bg.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        bg.DrawImage(pic, (w - pw) / 2, (h - ph) / 2, pw, ph);
                        using (var b = new SolidBrush(Theme.WithAlpha(Theme.Bg, (int)(255 * (1 - look.Backdrop.Strength * 0.6f / 100f))))) bg.FillRectangle(b, 0, 0, w, h);
                        picture.Dispose(); picture = null; pictureOf = null; // the finished background is all that's needed
                    }
                    bool ownPicture = look.Backdrop.Kind == "media" && !Backdrops.IsVideo(look.Backdrop.File);
                    float glow = Math.Min(1, look.Backdrop.Strength / 75f);
                    Theme.RadialGlow(bg, new PointF(w * 0.82f, h * 0.02f), w * 0.55f, h * 0.70f, Theme.Cyan, (int)(85 * glow));
                    Theme.RadialGlow(bg, new PointF(w * 0.06f, h * 0.28f), w * 0.40f, h * 0.55f, Theme.Accent, (int)(26 * glow));
                    Theme.RadialGlow(bg, new PointF(w * 0.95f, h * 1.05f), w * 0.40f, h * 0.45f, Theme.AccentEnd, (int)(30 * glow));
                    if (ownPicture) goto done;
                    float step = 34 * S;
                    using (var line = new Pen(Theme.WithAlpha(Theme.Border, 20), Math.Max(1, S)))
                    {
                        for (float y = step; y < h; y += step) bg.DrawLine(line, 0, y, w, y);
                        for (float x = step; x < w; x += step) bg.DrawLine(line, x, 0, x, h);
                    }
                    // fade the grid toward the bottom so it doesn't fight the content
                    using (var fade = Theme.Gradient(new RectangleF(0, 0, w, h), Theme.WithAlpha(Theme.Bg, 0), Theme.WithAlpha(Theme.Bg, 200), 90f)) bg.FillRectangle(fade, 0, 0, w, h);
                    done:;
                }
            }
            g.DrawImageUnscaled(bgCache, 0, 0);
        }

        public void PaintAll(Graphics g, Size size, bool background = true)
        {
            float S = Theme.Scale;
            if (background) PaintBackground(g, size);
            topBar.Paint(g);
            side.Paint(g);
            CurrentPage.Paint(g);
            if (PageFading)
            {
                // the new page fades in over the background
                float t = (float)((DateTime.UtcNow - pageFadeAt).TotalMilliseconds / PageFadeMs);
                int a = (int)(235 * (1 - Anim.EaseOut(Math.Max(0, Math.Min(1, t)))));
                if (a > 0)
                {
                    float top = TopBarH * S;
                    var st = g.Save();
                    g.SetClip(new RectangleF(0, top, size.Width, size.Height - top), CombineMode.Intersect);
                    g.DrawImage(bgCache ?? new Bitmap(1, 1), new Rectangle(0, 0, size.Width, size.Height), 0, 0, size.Width, size.Height, GraphicsUnit.Pixel,
                        FadeAttributes(a));
                    g.Restore(st);
                }
            }
            topBar.Find.List?.Paint(g);
            dialog?.Paint(g); PaintHeld(g);
            PaintToast(g, size);
            PaintTooltip(g, size);
            if (WindowState == FormWindowState.Normal)
            {
                var sm = g.SmoothingMode; g.SmoothingMode = SmoothingMode.None;
                using (var p = new Pen(Theme.White(30), 1)) g.DrawRectangle(p, 0, 0, size.Width - 1, size.Height - 1);
                g.SmoothingMode = sm;
            }
        }

        void PaintToast(Graphics g, Size size)
        {
            if (toastText == null) return;
            double ms = (DateTime.UtcNow - toastAt).TotalMilliseconds;
            if (ms > toastMs) { toastText = null; return; }
            float S = Theme.Scale;
            float alpha = (float)Math.Min(1, Math.Min(ms / 120, (toastMs - ms) / 300));
            var f = Theme.F(13, semibold: true);
            // long ones go on two lines instead of off the window
            float most = Math.Min(size.Width - 60 * S, 720 * S); var ts = Theme.Measure(toastText, f); bool wrap = ts.Width + 40 * S > most; if (wrap) ts = Theme.Measure(toastText, f, most - 44 * S);
            float w = Math.Min(most, ts.Width + 44 * S), h = Math.Max(40 * S, ts.Height + 22 * S);
            var r = new RectangleF((size.Width - w) / 2, size.Height - h - 30 * S, w, h);
            lastToastRect = r;
            alpha = Anim.EaseOut(Math.Max(0, alpha));
            r.Y += (1 - alpha) * 10 * S;
            float round = Math.Min(20 * S, h / 2);
            Theme.Glow(g, r, round, Theme.AccentMid, 12 * S, (int)(60 * alpha));
            Theme.FillRound(g, r, round, Theme.WithAlpha(Theme.Solid, (int)(250 * alpha)));
            using (var b = Theme.AccentBrush(r, (int)(220 * alpha))) Theme.StrokeRound(g, r, round, b, Math.Max(1, S));
            Theme.Txt(g, toastText, f, Theme.WithAlpha(Theme.Text, (int)(255 * alpha)), wrap ? RectangleF.Inflate(r, -20 * S, 0) : r, Theme.H.Center, true, wrap);
        }

        void PaintTooltip(Graphics g, Size size)
        {
            var h = Ui.Hover;
            if (h == null || Ui.Pressed != null || string.IsNullOrEmpty(h.Tooltip)) return;
            if ((DateTime.UtcNow - hoverSince).TotalMilliseconds < 550) return;
            float S = Theme.Scale;
            var f = Theme.F(12);
            var ts = Theme.Measure(h.Tooltip, f, 280 * S);
            var r = new RectangleF(mouse.X + 2 * S, mouse.Y + 22 * S, ts.Width + 20 * S, ts.Height + 12 * S);
            if (r.Right > size.Width - 8 * S) r.X = size.Width - 8 * S - r.Width;
            if (r.Bottom > size.Height - 8 * S) r.Y = mouse.Y - r.Height - 8 * S;
            Theme.Glow(g, r, 8 * S, Theme.Black(255), 8 * S, 60);
            Theme.FillRound(g, r, 8 * S, Theme.Surface2);
            Theme.StrokeRound(g, r, 8 * S, Theme.White(40), Math.Max(1, S));
            Theme.Txt(g, h.Tooltip, f, Theme.Text, RectangleF.Inflate(r, -10 * S, -6 * S), Theme.H.Left, false, true);
        }

        void UiTick(object s, EventArgs e)
        {
            if (!Visible || WindowState == FormWindowState.Minimized) { uiTimer.Stop(); return; } // the next paint starts it again
            bool active = ActiveForm == this;
            SyncMoving();
            bool idle = Idle > 12 && Use < 2, behind = !active && Use < 2 && Ctl.GameInFront; // nothing to react to: look less often
            int pace = frameThread == null ? 15 : behind ? 1000 : active && !idle ? 15 : 150;
            if (uiTimer.Interval != pace) uiTimer.Interval = pace;
            if (frameThread != null)
            {
                if (WantsFrames()) { KickFrames(); return; }
            }
            else if (AnimateNow()) return;
            if (toastText != null && (DateTime.UtcNow - toastAt).TotalMilliseconds > toastMs) { toastText = null; Invalidate(Rectangle.Ceiling(RectangleF.Inflate(lastToastRect, 24 * Theme.Scale, 24 * Theme.Scale))); }
            if (Ui.Hover != null && !string.IsNullOrEmpty(Ui.Hover.Tooltip))
            {
                double ms = (DateTime.UtcNow - hoverSince).TotalMilliseconds;
                if (ms > 550 && ms < 700) { Invalidate(); return; }
            }
            // gentle pulse on the status pill (~16 fps, top bar only)
            if (active && !idle && Anim.Enabled && Ctl.FilterShowing && (DateTime.UtcNow - lastPulse).TotalMilliseconds > 62)
            {
                lastPulse = DateTime.UtcNow;
                var pr = topBar.PillRect;
                if (!pr.IsEmpty) Invalidate(Rectangle.Round(new RectangleF(pr.X, pr.Y, 50 * Theme.Scale, pr.Height)));
            }
        }

        double toastMs = 2600;
        public void ShowToast(string text)
        {
            if (string.IsNullOrEmpty(text) || IsDisposed) return;
            if (Native.IsWindows && IsHandleCreated && InvokeRequired) { try { BeginInvoke(new Action(() => ShowToast(text))); } catch { } return; }
            // this window can't be seen right now: say it on the screen instead of to nobody
            if (Native.IsWindows && (placed || !allowShow) && (!Visible || WindowState == FormWindowState.Minimized || Ctl.GameInFront)) { Ctl.ShowOsd(text, "", Theme.Accent, -1, ToastTime(text)); return; }
            toastText = text; toastMs = ToastTime(text);
            toastAt = DateTime.UtcNow;
            Invalidate();
        }
        /// <summary>Long enough to read it.</summary>
        public static int ToastTime(string text) => Math.Max(2600, Math.Min(9000, 1100 + 55 * text.Length));

        // ---------------- mouse ----------------

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e); if (mouse != e.Location) Touched();
            mouse = e.Location;
            comp?.MouseAt(e.Location);
            if (Ui.Pressed != null) { Ui.Pressed.MouseDrag(e.Location); Invalidate(); return; }
            UpdateHover(e.Location);
        }

        void UpdateHover(Point p)
        {
            var h = HitTest(p);
            h?.MouseHover(p);
            if (h != Ui.Hover)
            {
                Ui.Hover = h;
                hoverSince = DateTime.UtcNow;
                Cursor = h?.Cursor ?? Cursors.Default;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e); comp?.MouseAway();
            if (Ui.Pressed == null && Ui.Hover != null) { Ui.Hover = null; Invalidate(); }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e); Touched();
            if (Look.Clicks) comp?.Click(e.Location);
            if (e.Button == MouseButtons.XButton1 || e.Button == MouseButtons.XButton2) { if (Ui.Capturing == null) Walk(e.Button == MouseButtons.XButton1 ? -1 : 1); return; }
            held = null; var h = HitTest(e.Location);
            if (Ui.Capturing != null && h != Ui.Capturing) CancelKeyCapture();
            if (edit.Visible && !editRect.Contains(e.Location) && !editPersistent) EndTextEdit(true);
            if (!edit.Visible || !editPersistent) Focus();
            if (e.Button == MouseButtons.Right) { h?.RightClick(e.Location); Invalidate(); return; }
            if (e.Button != MouseButtons.Left) return;
            Ui.Pressed = h;
            h?.MouseDown(e.Location, e.Button);
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            var pr = Ui.Pressed;
            Ui.Pressed = null;
            if (pr != null)
            {
                bool inside = HitTest(e.Location) == pr;
                pr.MouseUp(e.Location, inside, e.Button);
            }
            if (!IsDisposed) { UpdateHover(e.Location); Invalidate(); }
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (e.Button != MouseButtons.Left) return;
            HitTest(e.Location)?.DoubleClick(e.Location);
            Invalidate();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e); Touched();
            var h = HitTest(e.Location);
            // Scroll the nearest scrollable panel first, so the wheel never changes a slider by accident.
            for (var w = h; w != null; w = w.Parent)
                if (w is ScrollPanel sp && sp.ContentHeight > sp.Bounds.Height + 1) { sp.Wheel(e.Delta); UpdateHover(e.Location); return; }
            for (var w = h; w != null; w = w.Parent)
                if (w.Wheel(e.Delta)) { Invalidate(); return; }
        }

        // ---------------- keyboard capture ----------------

        public void BeginKeyCapture(KeyBindButton b)
        {
            EndTextEdit(true);
            Ui.Capturing = b;
            Ctl.SuspendHotkeys(true);
            Focus();
            Invalidate();
        }

        public void CancelKeyCapture()
        {
            if (Ui.Capturing == null) return;
            Ui.Capturing = null;
            Ctl.SuspendHotkeys(false);
            Invalidate();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            Touched();
            if (Ui.Capturing is KeyBindButton kb)
            {
                if (kb.HandleKey(keyData)) CancelKeyCapture();
                return true;
            }
            if (dialog != null && dialog.TakesKeys) return true;
            if (topBar.Find.Key(keyData)) return true;
            if ((keyData == (Keys.Control | Keys.K) || keyData == (Keys.Control | Keys.F)) && dialog == null && topBar.Find.Visible) { if (!topBar.Find.Showing) { EndTextEdit(true); topBar.Find.Begin(); } return true; }
            if (Steer(keyData)) return true;
            if (!edit.Visible && keyData == Keys.Escape && dialog != null) { if (dialog.Busy) ShowToast("Still saving. Press Stop to cancel it"); else CloseDialog(); return true; }
            if (!edit.Visible && keyData == Keys.Enter && dialog != null) { dialog.Accept(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            CancelKeyCapture();
            SyncMoving();
        }

        // ---------------- text editing ----------------

        public bool IsEditing(RectangleF r) => edit.Visible && editRect == r;

        public bool IsEditingAny => edit.Visible;
        public bool DialogOpen => dialog != null;

        public void MoveEditor(RectangleF r)
        {
            float S = Theme.Scale;
            editRect = r;
            int h = edit.PreferredHeight;
            edit.Bounds = new Rectangle((int)(r.X + 10 * S), (int)(r.Y + (r.Height - h) / 2), (int)(r.Width - 20 * S), h);
        }

        public string EditText => edit.Text;
        public void SetEditText(string t) { if (!edit.Visible) return; edit.Text = t; edit.SelectionStart = t.Length; }
        public void DemoFind(string t) => topBar.Find.Demo(t);

        public void BeginTextEdit(RectangleF r, string text, Action<string> commit, bool center = false, bool persistent = false, Action<string> changed = null)
        {
            EndTextEdit(true);
            editChanged = null;
            float S = Theme.Scale;
            editRect = r;
            editCommit = commit;
            editPersistent = persistent;
            edit.Font = Theme.F(center ? 13.5f : 14, semibold: center);
            edit.TextAlign = center ? HorizontalAlignment.Center : HorizontalAlignment.Left;
            edit.BackColor = center ? Theme.Surface3 : Theme.Surface2;
            int h = edit.PreferredHeight;
            edit.Bounds = new Rectangle((int)(r.X + 10 * S), (int)(r.Y + (r.Height - h) / 2), (int)(r.Width - 20 * S), h);
            edit.Text = text ?? "";
            editChanged = changed;
            edit.Visible = true;
            edit.Focus();
            edit.SelectAll();
            Invalidate();
        }

        public void EndTextEdit(bool commit)
        {
            if (!edit.Visible) return;
            var cb = editCommit;
            string t = edit.Text;
            editCommit = null;
            editChanged = null;
            edit.Visible = false;
            editPersistent = false;
            topBar.Find.End();
            if (commit) cb?.Invoke(t);
            if (!IsDisposed) { Focus(); Invalidate(); }
        }

        void Edit_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                if (editPersistent && dialog != null) dialog.Accept();
                else EndTextEdit(true);
            }
            else if (e.KeyCode == Keys.Escape)
            {
                e.SuppressKeyPress = true;
                if (editPersistent && dialog != null) CloseDialog();
                else EndTextEdit(false);
            }
        }

        // ---------------- dialogs ----------------

        public void OpenDialog(Dialog d)
        {
            if (dialog != null && dialog.Busy) { ShowToast("One moment. A video is still being saved"); return; }
            EndTextEdit(true);
            CancelKeyCapture();
            Blend();
            var was = dialog; held = null;
            dialog = d;
            was?.Closed();
            d.Build();
            d.Layout(new RectangleF(0, 0, ClientSize.Width, ClientSize.Height));
            d.Opened();
            Ui.Hover = null;
            Invalidate();
        }

        public void CloseDialog()
        {
            if (dialog == null) return;
            editPersistent = false;
            EndTextEdit(false);
            CancelKeyCapture();
            Blend();
            var d = dialog; held = null;
            dialog = null;
            d.Closed();
            Invalidate();
            if (unloadLater) BeginInvoke(new Action(() => { if (!Visible && dialog == null && unloadLater) Unload(); unloadLater = false; }));
        }

        public void Prompt(string title, string message, string initial, string okText, Action<string> ok) =>
            OpenDialog(new PromptDialog(title, message, initial, okText, ok));

        public void Confirm(string title, string message, string okText, Action ok, bool danger = false) =>
            OpenDialog(new ConfirmDialog(title, message, okText, ok, danger));

        public void BindKeyDialog(string title, Func<Hotkey> get, Action<Hotkey> set) =>
            OpenDialog(new KeyDialog(title, get, set));

        // ---------------- menus ----------------

        /// <summary>The last few, let go of once they can't be open anymore.</summary>
        readonly Queue<ContextMenuStrip> menus = new Queue<ContextMenuStrip>();
        public ContextMenuStrip NewMenu() { var m = MakeMenu(); menus.Enqueue(m); while (menus.Count > 4) menus.Dequeue().Dispose(); return m; }
        static ContextMenuStrip MakeMenu()
        {
            var m = new ContextMenuStrip
            {
                Renderer = new DarkMenuRenderer(),
                BackColor = Theme.Surface2,
                ForeColor = Theme.Text,
                ShowImageMargin = false,
                Font = new Font(Theme.RegularFamily, 9.5f),
            };
            return m;
        }

        public void ShowMenu(ContextMenuStrip m, PointF at)
        {
            m.Show(this, Point.Round(at));
        }

        public void ProfileMenu(Profile p, PointF at)
        {
            var m = NewMenu();
            if (!p.BuiltIn)
                m.Items.Add("Rename…", null, (s, e) => Prompt("Rename profile", "Give this profile a new name.", p.Name, "Rename", n => Ctl.Rename(p, n)));
            m.Items.Add(p.BuiltIn ? "Copy to my profiles" : "Duplicate", null, (s, e) => { Ctl.Duplicate(p); ShowToast("Copied to My profiles"); });
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add("Bind key…", null, (s, e) => BindKeyDialog("Key for " + p.Name, () => Ctl.KeyFor(p), k => Ctl.SetProfileKey(p, k)));
            if (Ctl.KeyFor(p) != null) m.Items.Add("Clear key", null, (s, e) => Ctl.SetProfileKey(p, null));
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add("Set card image…", null, (s, e) => PickCardImage(p));
            if (CardArt.HasCustom(p)) m.Items.Add("Remove card image", null, (s, e) => { CardArt.Clear(p); Invalidate(); ShowToast("Card image removed"); });
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add("Copy share code", null, (s, e) => CopyShareCode(p));
            m.Items.Add("Export to file…", null, (s, e) => ExportProfiles(new[] { p }, p.Name));
            if (!p.BuiltIn)
            {
                m.Items.Add(new ToolStripSeparator());
                var del = m.Items.Add("Delete", null, (s, e) => Confirm("Delete profile", $"Delete \"{p.Name}\"? Ctrl+Z brings it back.", "Delete", () => Ctl.Delete(p), danger: true));
                del.ForeColor = Theme.Red;
            }
            ShowMenu(m, at);
        }

        const string ImageFilter = "Images (*.jpg;*.jpeg;*.png;*.bmp)|*.jpg;*.jpeg;*.png;*.bmp|All files (*.*)|*.*";

        public string PickPicture(string title) => PickImage(title);
        public string PickBackdropFile()
        {
            using (var dlg = new OpenFileDialog { Filter = Backdrops.FileFilter, Title = "Pick a picture, GIF or video" }) return dlg.ShowDialog(this) == DialogResult.OK ? dlg.FileName : null;
        }

        internal string PickImage(string title)
        {
            using (var dlg = new OpenFileDialog { Filter = ImageFilter, Title = title })
            {
                try
                {
                    // Start in Pictures; Steam screenshots can also be found from Steam > View > Screenshots.
                    dlg.InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
                }
                catch { }
                return dlg.ShowDialog(this) == DialogResult.OK ? dlg.FileName : null;
            }
        }

        public void PickCardImage(Profile p)
        {
            string f = PickImage("Pick a screenshot for " + p.Name);
            if (f == null) return;
            try { CardArt.Set(p, f); ShowToast("Card image set for " + p.Name); }
            catch { ShowToast("That file isn't an image Windows can open"); }
            Invalidate();
        }

        public void PickPreviewImage()
        {
            string f = PickPicture("Pick a screenshot for the live preview");
            if (f == null) return;
            try { CardArt.SetPreview(f); ShowToast("Preview now uses your screenshot"); }
            catch { ShowToast("That file isn't an image Windows can open"); }
            DoLayout();
            Invalidate();
        }

        /// <summary>
        /// Takes a picture of this monitor for the preview: hides the window for a moment, switches filters off so
        /// "before" really is before, and comes back.
        /// </summary>
        public void CaptureScreenForPreview()
        {
            if (!Native.IsWindows) return;
            var area = Screen.FromHandle(Handle).Bounds;
            Ctl.CapturePause(true);
            Hide();
            var t = new Timer { Interval = 450 }; // time for the window to go and the screen to redraw
            t.Tick += (s, e) =>
            {
                t.Dispose();
                try
                {
                    using (var b = new Bitmap(area.Width, area.Height, System.Drawing.Imaging.PixelFormat.Format24bppRgb))
                    {
                        using (var g = Graphics.FromImage(b)) g.CopyFromScreen(area.Location, Point.Empty, area.Size);
                        CardArt.SetPreview(b);
                    }
                    ShowToast("Preview now shows your screen");
                }
                catch (Exception ex) { Program.Log(ex); ShowToast("Couldn't take a picture of the screen"); }
                Ctl.CapturePause(false);
                ShowFromTray();
                DoLayout();
                Invalidate();
            };
            t.Start();
        }

        public void NightMenu(PointF at)
        {
            var m = CheckMenu();
            foreach (var p in Ctl.AllProfiles().Where(p => p.Id != Presets.CustomId))
            {
                var pp = p;
                m.Items.Add(new ToolStripMenuItem(p.Name, null, (s, e) => Ctl.SetNightProfile(pp.Id)) { Checked = Ctl.NightProfile.Id == p.Id });
            }
            ShowMenu(m, at);
        }

        public void ColorVisionMenu(PointF at)
        {
            var m = CheckMenu();
            foreach (ColorVision c in Enum.GetValues(typeof(ColorVision)))
            {
                var cc = c;
                m.Items.Add(new ToolStripMenuItem(SettingsPage.ColorVisionName(c), null, (s, e) => Ctl.SetColorVision(cc, Ctl.Settings.ColorVisionStrength)) { Checked = Ctl.Settings.ColorVision == c });
            }
            ShowMenu(m, at);
        }

        public void GameMenu(PointF at, Action done)
        {
            var m = NewMenu();
            foreach (var n in GameWatch.OpenPrograms().Where(n => !GameWatch.Matches(Ctl.Settings.Games, n)).Take(25))
            {
                var name = n;
                m.Items.Add(GameWatch.Pretty(name), null, (s, e) => { Ctl.AddGame(name); done(); });
            }
            if (m.Items.Count > 0) m.Items.Add(new ToolStripSeparator());
            m.Items.Add("Choose a program…", null, (s, e) =>
            {
                using (var dlg = new OpenFileDialog { Filter = "Programs (*.exe)|*.exe", Title = "Pick a game" })
                    if (dlg.ShowDialog(this) == DialogResult.OK) { Ctl.AddGame(dlg.FileName); done(); }
            });
            ShowMenu(m, at);
        }

        ContextMenuStrip CheckMenu() { var m = NewMenu(); m.ShowCheckMargin = true; return m; }

        public void PreviewMenu(PointF at)
        {
            var m = NewMenu();
            m.Items.Add("Take a picture of my screen", null, (s, e) => CaptureScreenForPreview());
            m.Items.Add("Choose a screenshot…", null, (s, e) => PickPreviewImage());
            if (CardArt.HasCustomPreview)
                m.Items.Add("Use the preset pictures", null, (s, e) => { CardArt.ClearPreview(); DoLayout(); Invalidate(); ShowToast("Preview reset"); });
            ShowMenu(m, at);
        }

        public void ImportMenu(PointF at)
        {
            var m = NewMenu();
            m.Items.Add("Import from file…", null, (s, e) => ImportFromFile());
            m.Items.Add("Paste share code", null, (s, e) => ImportFromClipboard());
            ShowMenu(m, at);
        }

        public void ExportMenu(PointF at)
        {
            var m = NewMenu();
            var sel = Ctl.Selected;
            m.Items.Add("Export \"" + sel.Name + "\"…", null, (s, e) => ExportProfiles(new[] { sel }, sel.Name));
            var all = m.Items.Add("Export all my profiles…", null, (s, e) => ExportProfiles(Ctl.UserProfiles, AppInfo.Name + " profiles"));
            all.Enabled = Ctl.UserProfiles.Count > 0;
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add("Copy share code for \"" + sel.Name + "\"", null, (s, e) => CopyShareCode(sel));
            ShowMenu(m, at);
        }

        void CopyShareCode(Profile p)
        {
            var copy = new Profile { Name = p.Id == Presets.CustomId ? "Custom" : p.Name, Values = (p.Id == Presets.CustomId ? Ctl.Settings.Custom : p.Values).Clone() };
            try { Clipboard.SetText(Storage.ToShareCode(copy)); ShowToast("Share code copied"); }
            catch { ShowToast("Could not use the clipboard"); }
        }

        void ExportProfiles(IEnumerable<Profile> list, string suggested)
        {
            var items = list.Select(p => new Profile { Name = p.Name, Values = (p.Id == Presets.CustomId ? Ctl.Settings.Custom : p.Values).Clone() }).ToList();
            using (var dlg = new SaveFileDialog { Filter = AppInfo.Name + " profiles (*.json)|*.json", FileName = MakeFileName(suggested) + ".json", Title = "Export profiles" })
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                try { File.WriteAllText(dlg.FileName, Storage.ExportJson(items)); ShowToast(items.Count == 1 ? "Profile exported" : $"{items.Count} profiles exported"); }
                catch { ShowToast("Could not write that file"); }
            }
        }

        static string MakeFileName(string s)
        {
            foreach (var c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
            return s.Trim().Length == 0 ? "profile" : s.Trim();
        }

        void ImportFromFile()
        {
            using (var dlg = new OpenFileDialog { Filter = AppInfo.Name + " files (*.json;*.batware;*.fjord)|*.json;*.batware;*.fjord|All files (*.*)|*.*", Multiselect = true, Title = "Import profiles" })
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                int n = 0;
                foreach (var f in dlg.FileNames)
                {
                    try { string t = File.ReadAllText(f); if (UsePack(t)) return; n += Ctl.Import(Storage.ImportJson(t)); }
                    catch { }
                }
                ShowToast(n == 0 ? "No profiles found in that file" : n == 1 ? "1 profile imported" : $"{n} profiles imported");
            }
        }

        void ImportFromClipboard()
        {
            try
            {
                string t = Clipboard.ContainsText() ? Clipboard.GetText() : "";
                if (UsePack(t)) return;
                int n = Ctl.Import(Storage.FromShareCodeOrJson(t));
                ShowToast(n == 0 ? "No share code on the clipboard" : n == 1 ? "1 profile imported" : $"{n} profiles imported");
            }
            catch { ShowToast("That share code isn't valid"); }
        }

        ContextMenuStrip BuildTrayMenu()
        {
            var m = MakeMenu();
            m.Opening += (s, e) =>
            {
                m.Items.Clear();
                var open = m.Items.Add("Open " + AppInfo.Name, null, (a, b) => ShowFromTray());
                open.Font = new Font(m.Font, FontStyle.Bold);
                m.Items.Add(new ToolStripSeparator());
                var f = new ToolStripMenuItem("Filters on", null, (a, b) => Ctl.SetFiltersOn(!Ctl.FilterSwitch)) { Checked = Ctl.FilterSwitch };
                m.Items.Add(f);
                m.Items.Add(new ToolStripMenuItem("Crosshair", null, (a, b) => Ctl.Cross.SetOn(!Ctl.CrosshairSwitch)) { Checked = Ctl.CrosshairSwitch });
                m.Items.Add(new ToolStripMenuItem("Stats overlay", null, (a, b) => Ctl.SetStats(!Ctl.StatsSwitch)) { Checked = Ctl.StatsSwitch });
                if (Ctl.Settings.Screen.Picked || Ctl.Screens.Wanted != null) m.Items.Add(new ToolStripMenuItem(Ctl.Screens.Wanted != null ? "Normal resolution" : new ScreenMode(Ctl.Settings.Screen.W, Ctl.Settings.Screen.H, 0).Name, null, (a, b) => Ctl.ToggleStretch()) { Checked = Ctl.Screens.Wanted != null });
                m.Items.Add(new ToolStripMenuItem("Quiet other apps", null, (a, b) => Ctl.SetQuiet(!Ctl.QuietNow)) { Checked = Ctl.QuietNow });
                m.Items.Add(new ToolStripMenuItem("Auto night mode", null, (a, b) => Ctl.SetAutoNight(!Ctl.Settings.AutoNight)) { Checked = Ctl.Settings.AutoNight });
                m.Items.Add(new ToolStripMenuItem("Filters only in game", null, (a, b) => Ctl.SetOnlyInGame(!Ctl.Settings.OnlyInGame)) { Checked = Ctl.Settings.OnlyInGame });
                m.Items.Add(new ToolStripMenuItem("All switches…", null, (a, b) => { ShowFromTray(); if (!DialogOpen) OpenDialog(new SwitchesDialog()); }));
                var prof = new ToolStripMenuItem("Profile");
                foreach (var p in Ctl.AllProfiles())
                {
                    var pp = p;
                    prof.DropDownItems.Add(new ToolStripMenuItem(p.Name, null, (a, b) => { Ctl.Select(pp, fromHotkey: true); }) { Checked = Ctl.Settings.SelectedProfileId == p.Id });
                }
                prof.DropDown.BackColor = Theme.Surface2;
                prof.DropDown.ForeColor = Theme.Text;
                ((ToolStripDropDownMenu)prof.DropDown).ShowImageMargin = false;
                ((ToolStripDropDownMenu)prof.DropDown).ShowCheckMargin = true;
                m.Items.Add(prof);
                foreach (var r0 in Ctl.Settings.Routines.List.Where(x => x.Plays || x.Apps.Count > 0)) { var r = r0; m.Items.Add(new ToolStripMenuItem("Start " + r.Name, null, (a, b) => Ctl.Routines.Run(r)) { Enabled = !Ctl.Routines.Busy }); }
                m.Items.Add(new ToolStripSeparator());
                m.Items.Add("What's new", null, (a, b) => Program.OpenSite());
                m.Items.Add("Quit", null, (a, b) => { if (MayQuit()) ExitApp(); });
                e.Cancel = false;
            };
            m.Items.Add("…");
            return m;
        }

        sealed class DarkMenuRenderer : ToolStripProfessionalRenderer
        {
            public DarkMenuRenderer() : base(new DarkColors()) { RoundedEdges = false; }

            protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
            {
                if (e.Item.ForeColor != Theme.Red) e.TextColor = e.Item.Enabled ? Theme.Text : Theme.TextDim;
                base.OnRenderItemText(e);
            }

            protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
            {
                e.ArrowColor = Theme.TextMuted;
                base.OnRenderArrow(e);
            }

            protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
            {
                var r = e.ImageRectangle;
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                Icons.Check(e.Graphics, new RectangleF(r.X, r.Y, r.Width, r.Height), Theme.Green);
            }
        }

        sealed class DarkColors : ProfessionalColorTable
        {
            public override Color ToolStripDropDownBackground => Theme.Surface2;
            public override Color MenuBorder => Theme.BorderStrong;
            public override Color MenuItemBorder => Theme.Surface3;
            public override Color MenuItemSelected => Theme.Surface3;
            public override Color MenuItemSelectedGradientBegin => Theme.Surface3;
            public override Color MenuItemSelectedGradientEnd => Theme.Surface3;
            public override Color MenuItemPressedGradientBegin => Theme.Surface3;
            public override Color MenuItemPressedGradientEnd => Theme.Surface3;
            public override Color ImageMarginGradientBegin => Theme.Surface2;
            public override Color ImageMarginGradientMiddle => Theme.Surface2;
            public override Color ImageMarginGradientEnd => Theme.Surface2;
            public override Color SeparatorDark => Theme.Border;
            public override Color SeparatorLight => Theme.Surface2;
            public override Color CheckBackground => Theme.Surface2;
            public override Color CheckSelectedBackground => Theme.Surface3;
            public override Color CheckPressedBackground => Theme.Surface3;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                closingFrames = true;
                framesOn.Set();
                if (hiResTimer) { try { Native.timeEndPeriod(1); } catch { } hiResTimer = false; }
                DropGpu(); uiTimer.Dispose(); edit.Dispose(); bgCache?.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
