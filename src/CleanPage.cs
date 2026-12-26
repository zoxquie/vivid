using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;

namespace Vivid
{
    /// <summary>A line with a box to tick, a size on the right and a line of explanation.</summary>
    public sealed class TickRow : Row
    {
        public string Title; public Func<string> Desc, Value; public Func<bool> On; public Action<bool> Set; public Func<bool> Can; public Action<PointF> More; public Color? Warn;
        public override bool Interactive => true;
        public override void Click() { if (Can == null || Can()) { Set(!On()); Ui.Invalidate(); } }
        public override void RightClick(PointF p) => More?.Invoke(p);
        const float Left = 36, Right = 92;
        float TextW(float w) => w - (Left + Right) * S;
        public override float Measure(float w) { string d = Desc?.Invoke() ?? ""; float h = 20 * S + (d.Length > 0 ? Theme.Measure(d, Theme.F(12.5f), TextW(w)).Height + 2 * S : 0); H = Math.Max(48, (h + 24 * S) / S); return H * S; }
        public override void Layout(RectangleF r) => Bounds = r;
        protected override void PaintSelf(Graphics g)
        {
            var r = Bounds; bool can = Can == null || Can(); float t = Anim.To(this, "on", On() && can ? 1 : 0, 16f);
            if (HoverT > 0 && can) Theme.FillRound(g, new RectangleF(r.X - 10 * S, r.Y + 3 * S, r.Width + 20 * S, r.Height - 6 * S), 10 * S, Theme.White((int)(9 * HoverT)));
            string d = Desc?.Invoke() ?? ""; float dh = d.Length > 0 ? Theme.Measure(d, Theme.F(12.5f), TextW(r.Width)).Height + 4 * S : 0, y = r.Y + (r.Height - 20 * S - dh) / 2, x = r.X + Left * S;
            var box = new RectangleF(r.X + 2 * S, r.Y + (r.Height - 20 * S) / 2, 20 * S, 20 * S);
            Theme.FillRound(g, box, 6 * S, Theme.Mix(Theme.White(14), Theme.Accent, t)); Theme.StrokeRound(g, box, 6 * S, Theme.Mix(Theme.White(can ? 70 : 30), Theme.Accent, t), Math.Max(1, 1.3f * S));
            if (t > .05f) Icons.Check(g, RectangleF.Inflate(box, -3 * S, -3 * S), Theme.WithAlpha(Theme.Solid, (int)(255 * t)));
            Theme.Txt(g, Title, Theme.F(14), can ? Theme.Text : Theme.TextMuted, new RectangleF(x, y, TextW(r.Width), 20 * S));
            if (d.Length > 0) Theme.Txt(g, d, Theme.F(12.5f), Warn ?? Theme.TextMuted, new RectangleF(x, y + 21 * S, TextW(r.Width), dh), Theme.H.Left, false, true);
            Theme.Txt(g, Value?.Invoke() ?? "", Theme.F(13.5f, semibold: true), can ? Theme.Mix(Theme.TextMuted, Theme.Text, t) : Theme.TextDim, new RectangleF(r.Right - (Right - 8) * S, r.Y, (Right - 8) * S, r.Height), Theme.H.Right);
        }
    }

    /// <summary>Frees space: leftovers, apps that came with the PC and your own big or forgotten files. Shows first, deletes after.</summary>
    public sealed class CleanPage : FlowPage
    {
        static CleanSettings T => Ctl.Settings.Clean;
        static Cleaner C => Ctl.Cleaner;

        // kept while the app is open, so coming back doesn't start over
        static Dictionary<string, long> sizes = new Dictionary<string, long>(); static List<string> busy = new List<string>(); static List<BigFile> files; static List<StoreApp> apps; static DateTime scanned; static bool looking, filing, cleaning; static string result = "";
        static readonly HashSet<string> pickFiles = new HashSet<string>(), pickApps = new HashSet<string>(); static bool allFiles; static readonly SystemMeter disk = new SystemMeter();

        public CleanPage() { Title = "Clean up"; Subtitle = "Get rid of leftovers, apps you never asked for and files you forgot about."; Split = 0.5f; }

        public static void Demo(Dictionary<string, long> s, List<StoreApp> a, List<BigFile> f, long free, long size) { sizes = s; apps = a; files = f; disk.DiskFree = free; disk.DiskTotal = size; scanned = DateTime.UtcNow; if (f != null && f.Count > 1) pickFiles.Add(f[1].Path); }

        static long Junk => Cleaner.Kinds.Where(k => T.Wants(k)).Sum(k => sizes.TryGetValue(k.Id, out long n) ? n : 0);

        void Look()
        {
            if (looking || cleaning || !Native.IsWindows) return; looking = true; scanned = DateTime.UtcNow; Ui.Invalidate();
            BoostPage.Work(() =>
            {
                var s = new Dictionary<string, long>(); var b = new List<string>(); List<StoreApp> a = null; var now = DateTime.UtcNow;
                try
                {
                    disk.ReadDisk(); foreach (var k in Cleaner.Kinds) try { s[k.Id] = C.Run(k, false, now, b); } catch (Exception ex) { Program.Log(ex, quiet: true); }
                    try { a = C.StoreApps(); } catch (Exception ex) { Program.Log(ex, quiet: true); }
                }
                finally { looking = false; }
                return () => { sizes = s; busy = b; apps = a; pickApps.RemoveWhere(p => apps == null || apps.All(x => x.FullName != p)); if (Ui.Form.Current == PageId.Clean) Rebuild(); LookFiles(); };
            });
        }
        /// <summary>Your own files take the longest, so the rest doesn't wait for them.</summary>
        void LookFiles()
        {
            if (filing) return; filing = true; Ui.Invalidate();
            BoostPage.Work(() => { List<BigFile> f = null; try { f = C.MyFiles(DateTime.UtcNow); } catch (Exception ex) { Program.Log(ex, quiet: true); } finally { filing = false; } return () => { files = f ?? files ?? new List<BigFile>(); pickFiles.RemoveWhere(p => files.All(x => x.Path != p)); if (Ui.Form.Current == PageId.Clean) Rebuild(); }; });
        }

        static string Pretty(IEnumerable<string> l) { var n = l.Select(BoostPage.Pretty).Distinct().ToList(); return n.Count < 2 ? string.Join("", n) : string.Join(", ", n.Take(n.Count - 1)) + " and " + n[n.Count - 1]; }

        void Clean()
        {
            var kinds = Cleaner.Kinds.Where(k => T.Wants(k) && sizes.TryGetValue(k.Id, out long n) && n > 0).ToList(); if (kinds.Count == 0) return; var open = busy.ToList();
            string what = string.Join(", ", kinds.Select(k => k.Title.ToLowerInvariant())); bool bin = kinds.Any(k => k.Id == Cleaner.Bin);
            Ui.Form.Confirm("Free " + TempFiles.Size(Junk) + "?", "Deletes: " + what + "." + (bin ? " What's in the Recycle Bin can't be brought back after this." : " Files in use are skipped.") + (open.Count > 0 ? " " + Pretty(open) + (open.Count > 1 ? " are" : " is") + " open, so that part stays." : ""), "Clean", () =>
            {
                cleaning = true; result = ""; Ui.Invalidate();
                BoostPage.Work(() =>
                {
                    long n = 0; var now = DateTime.UtcNow; var skipped = new List<string>();
                    try { foreach (var k in kinds) try { n += C.Run(k, true, now, skipped); } catch (Exception ex) { Program.Log(ex, quiet: true); } } finally { cleaning = false; }
                    return () => { T.Freed += n; T.Last = (long)(now - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds; Ctl.SaveSoon(); result = "Freed " + TempFiles.Size(n) + (skipped.Count > 0 ? ". Close " + Pretty(skipped) + " and look again for the rest" : ""); Look(); };
                });
            });
        }

        void Bin()
        {
            var l = files.Where(f => pickFiles.Contains(f.Path)).ToList(); if (l.Count == 0) return;
            Ui.Form.Confirm(l.Count == 1 ? "Move " + l[0].Name + " to the Recycle Bin?" : "Move " + l.Count + " files to the Recycle Bin?", TempFiles.Size(l.Sum(f => f.Bytes)) + ". You can still bring " + (l.Count == 1 ? "it" : "them") + " back from there. The space is free once the bin is emptied.", "Move", () =>
            {
                cleaning = true; Ui.Invalidate();
                BoostPage.Work(() => { int ok = 0; try { foreach (var f in l) if (ClipsPage.Recycle(f.Path)) ok++; } finally { cleaning = false; } return () => { Ui.Form.ShowToast(ok == l.Count ? "Moved to the Recycle Bin" : ok + " of " + l.Count + " moved. The others are in use"); pickFiles.Clear(); Look(); }; });
            });
        }

        void Uninstall()
        {
            var l = apps.Where(a => pickApps.Contains(a.FullName)).ToList(); if (l.Count == 0) return;
            Ui.Form.Confirm(l.Count == 1 ? "Uninstall " + l[0].Title + "?" : "Uninstall " + l.Count + " apps?", string.Join(", ", l.Select(a => a.Title)) + ". What they saved on this PC goes too. You can get them again from the Microsoft Store.", "Uninstall", () =>
            {
                cleaning = true; Ui.Invalidate();
                BoostPage.Work(() =>
                {
                    var left = new List<string>(); try { foreach (var a in l) if (!C.Sys.RemovePackage(a.FullName)) left.Add(a.Title); } finally { cleaning = false; }
                    return () => { pickApps.Clear(); Ui.Form.ShowToast(left.Count == 0 ? l.Count == 1 ? l[0].Title + " is gone" : l.Count + " apps are gone" : "Windows kept " + string.Join(", ", left)); Look(); };
                });
            }, true);
        }

        sealed class Hero : Widget
        {
            readonly Button clean, again;
            public Hero(CleanPage p)
            {
                clean = Add(new Button { TextFn = () => cleaning ? "Working…" : "Clean now", Icon = Icons.Trash, IconSize = 16, Style = BtnStyle.Primary, EnabledWhen = () => !cleaning && !looking && Junk > 0, OnClick = p.Clean });
                again = Add(new Button { TextFn = () => looking || filing ? "Looking…" : "Look again", Icon = Icons.Redo, IconSize = 15, Style = BtnStyle.Secondary, EnabledWhen = () => !looking && !filing && !cleaning, OnClick = p.Look });
            }
            public void Layout(RectangleF r) { Bounds = r; float y = r.Y + (r.Height - 42 * S) / 2, x = r.Right - 28 * S; clean.Bounds = new RectangleF(x - 140 * S, y, 140 * S, 42 * S); again.Bounds = new RectangleF(clean.Bounds.X - 140 * S, y, 130 * S, 42 * S); }
            protected override void PaintSelf(Graphics g)
            {
                var r = Bounds; RenderCache.Draw(g, RenderCache.Key("cleanhero", r.Width, r.Height), RectangleF.Inflate(r, 1, 1), gg =>
                {
                    Theme.Card(gg, r, 20); var st = gg.Save(); using (var clip = Theme.Round(r, 20 * S)) gg.SetClip(clip, CombineMode.Intersect); Theme.RadialGlow(gg, new PointF(r.X + 90 * S, r.Y + r.Height / 2), 320 * S, 150 * S, Theme.Accent, 32); gg.Restore(st);
                });
                float d = 92 * S; var ring = new RectangleF(r.X + 28 * S, r.Y + (r.Height - d) / 2, d, d); double used = disk.DiskTotal > 0 ? 1 - disk.DiskFree / (double)disk.DiskTotal : 0, junk = disk.DiskTotal > 0 ? Math.Min(used, Junk / (double)disk.DiskTotal) : 0;
                float t = Anim.To(this, "used", (float)used, 6f), j = Anim.To(this, "junk", (float)(junk > 0 ? Math.Max(.02, junk) : 0), 6f);
                using (var p = new Pen(Theme.White(22), 8 * S)) g.DrawEllipse(p, ring);
                if (t > .005f) using (var p = new Pen(used > .9 ? Theme.Amber : Theme.WithAlpha(Theme.Accent, 210), 8 * S) { StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawArc(p, ring, -90, 359.9f * t);
                if (j > .005f && t > j) using (var p = new Pen(Theme.Green, 8 * S)) g.DrawArc(p, ring, -90 + 360 * (t - j), 360 * j); // what can go, at the end of what's used
                Theme.Txt(g, disk.DiskTotal > 0 ? TempFiles.Size(disk.DiskFree) : "…", Theme.F(15, semibold: true), Theme.Text, new RectangleF(ring.X, ring.Y + 26 * S, d, 22 * S), Theme.H.Center); Theme.Txt(g, "free", Theme.F(12), Theme.TextMuted, new RectangleF(ring.X, ring.Y + 47 * S, d, 18 * S), Theme.H.Center);
                float x = ring.Right + 26 * S, w = again.Bounds.X - x - 16 * S; bool none = !looking && sizes.Count > 0 && Junk < 1 << 20;
                Theme.Txt(g, cleaning ? "Cleaning…" : sizes.Count == 0 ? "Looking around…" : none ? "Nothing left to clean" : TempFiles.Size(Junk) + " can go", Theme.F(22, semibold: true), Theme.Text, new RectangleF(x, r.Y + 32 * S, w, 32 * S));
                string sub = result.Length > 0 ? result + "." : T.Freed > 0 ? TempFiles.Size(T.Freed) + " freed with " + AppInfo.Name + " so far." : "This frees space. It won't raise FPS unless the drive was nearly full.";
                Theme.Txt(g, sub, Theme.F(13.5f), result.Length > 0 ? Theme.Green : Theme.TextMuted, new RectangleF(x, r.Y + 67 * S, w, 40 * S), Theme.H.Left, false, true);
            }
        }

        protected override void BuildCards()
        {
            var hero = new Hero(this); SetTop(hero, w => 136 * S, hero.Layout);
            var junk = Card(0, "Leftovers", "Safe to delete", Icons.Trash, Theme.Accent);
            foreach (var kind in Cleaner.Kinds)
            {
                var k = kind; long n = sizes.TryGetValue(k.Id, out long v) ? v : -1; var mine = k.Places.Select(p => p.Program).Where(p => p != null && busy.Contains(p)).Distinct().ToList();
                junk.AddRow(new TickRow { Title = k.Title, Desc = () => k.Desc + (mine.Count > 0 ? " Close " + Pretty(mine) + " first to clean all of it." : ""), Value = () => n < 0 ? "…" : n < 1024 ? "–" : TempFiles.Size(n), On = () => T.Wants(k), Set = x => { T.Want(k, x); Ctl.SaveSoon(); } });
            }
            junk.FooterNote = () => "Only these places are ever cleaned. Games, documents, pictures and sign-ins aren't in any of them.";

            var bloat = Card(1, "Came with the PC", apps == null ? "Apps you may not want" : apps.Count == 0 ? "No extra apps found" : apps.Count + (apps.Count == 1 ? " app" : " apps") + " you may not want", Icons.Layout, Theme.Amber);
            foreach (var x in apps ?? new List<StoreApp>()) { var a = x; bloat.AddRow(new TickRow { Title = a.Title, Desc = () => a.Desc.Length > 0 ? a.Desc + "." : "", On = () => pickApps.Contains(a.FullName), Set = v => { if (v) pickApps.Add(a.FullName); else pickApps.Remove(a.FullName); } }); }
            if (apps != null && apps.Count > 0)
                bloat.AddRow(new ControlRow("Uninstall the ticked ones", () => "Only for you, not for other people on this PC.", new Button { TextFn = () => pickApps.Count == 0 ? "Tick some" : "Uninstall " + pickApps.Count, Style = BtnStyle.Primary, EnabledWhen = () => pickApps.Count > 0 && !cleaning, OnClick = Uninstall }, 124, 38));
            bloat.AddRow(new ControlRow("Normal programs", () => "Sorted by size in Windows' own list. Look for toolbars, trials and things you don't know.", new Button { Text = "Open", Style = BtnStyle.Secondary, OnClick = () => Settings("ms-settings:appsfeatures") }, 90, 38));

            var big = Card(1, "Your files", "Big or forgotten", Icons.Folder, Theme.Blue);
            if (files == null) big.AddRow(new ControlRow("Looking…", () => "Downloads, Desktop, Documents, Videos, Pictures and Music.", new Label(), 1, 1));
            else if (files.Count == 0) big.AddRow(new ControlRow("Nothing big lying around", () => "No files over 200 MB, and nothing old in Downloads.", new Label(), 1, 1));
            else
            {
                var now = Native.IsWindows ? DateTime.UtcNow : new DateTime(2026, 12, 22, 12, 0, 0, DateTimeKind.Utc);
                foreach (var x in files.Take(allFiles ? 99 : 7))
                {
                    var f = x;
                    big.AddRow(new TickRow { Title = f.Name, Desc = () => Cleaner.Describe(f, now), Value = () => TempFiles.Size(f.Bytes), Warn = f.SameAs != null ? Theme.Amber : (Color?)null, On = () => pickFiles.Contains(f.Path), Set = v => { if (v) pickFiles.Add(f.Path); else pickFiles.Remove(f.Path); }, More = at => FileMenu(f, at) });
                }
                if (files.Count > 7) big.AddRow(new ControlRow(allFiles ? "That's all of them" : files.Count - 7 + " more", null, new Button { Text = allFiles ? "Show less" : "Show all", Style = BtnStyle.Ghost, OnClick = () => { allFiles = !allFiles; Rebuild(); } }, 100, 34));
                big.AddRow(new ControlRow("Move the ticked ones", () => "To the Recycle Bin, so you can change your mind.", new Button { TextFn = () => pickFiles.Count == 0 ? "Tick some" : "Move " + pickFiles.Count, Style = BtnStyle.Primary, EnabledWhen = () => pickFiles.Count > 0 && !cleaning, OnClick = Bin }, 124, 38));
                big.FooterNote = () => "Nothing here is ticked for you. Right-click one to open its folder.";
            }

            var win = Card(0, "Windows", "What Windows cleans itself", Icons.Shield, Theme.Green);
            win.AddRow(new ControlRow("Old updates and Windows versions", () => "Can be many GB after a big update. Windows removes these itself: open the page, then Temporary files.", new Button { Text = "Open", Style = BtnStyle.Secondary, OnClick = () => Settings("ms-settings:storagesense") }, 90, 38));
        }

        static void Settings(string page) { try { Process.Start(new ProcessStartInfo(page) { UseShellExecute = true }); } catch { Ui.Form.ShowToast("Couldn't open Windows settings"); } }

        void FileMenu(BigFile f, PointF at)
        {
            var m = Ui.Form.NewMenu(); m.Items.Add("Open", null, (s, e) => { if (Cleaner.Describe(f, DateTime.UtcNow).StartsWith("Installer", StringComparison.Ordinal)) Show(f); else Settings(f.Path); });
            m.Items.Add("Show in its folder", null, (s, e) => Show(f)); Ui.Form.ShowMenu(m, at);
        }
        static void Show(BigFile f) { try { Process.Start("explorer.exe", "/select,\"" + f.Path + "\""); } catch { } }

        public override void Paint(Graphics g) { if ((DateTime.UtcNow - scanned).TotalMinutes > 10) Look(); base.Paint(g); }
        public override void Left() => result = "";
    }
}
