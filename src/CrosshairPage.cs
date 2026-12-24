using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace Vivid
{
    /// <summary>Fjord Sight, built in: pick a crosshair, keep your own, design new ones and place it on screen.</summary>
    public sealed class CrosshairPage : Page
    {
        enum View { Browse, Mine, Design }
        enum Part { Main, Lines, Dot, Circle, Shape, Outline, Glow, Animation }

        static Crosshairs Cross => Ctl.Cross;
        static CrosshairSettings Set => Ctl.Settings.Crosshair;

        View view = View.Browse;
        readonly System.Windows.Forms.Timer timer;
        int slow;

        // left card
        Panel leftCard, rightCard;
        Segmented tabs;
        SearchBox search;
        Button import;
        ScrollPanel cats, gridScroll;
        SightGrid grid;
        readonly List<ListButton> catButtons = new List<ListButton>();
        int category = -1; // -1 all, -2 animated, otherwise a category; for Mine: -1 all, 0 made, 1 saved

        // right card, browsing
        ScrollPanel right;
        SightView preview;
        Toggle showToggle;
        Label nameLabel, stateLabel;
        Button editBtn;
        Section secPlace, secWhen, secKeys;
        OldAppCard oldApp;

        // designer
        Sight d; string dName = ""; string dOf = ""; bool dirty;
        readonly List<Sight> history = new List<Sight>(); int at;
        Part part = Part.Main;
        bool liveOn;
        ScrollPanel inspector;
        Section secPart;
        SightView stage;
        readonly List<LayerButton> layers = new List<LayerButton>();
        Button bNew, bUndo, bRedo, bRandom, bSave, bUse, bName;
        Toggle liveToggle; Label liveLabel;
        readonly System.Windows.Forms.Timer settle;

        public CrosshairPage()
        {
            timer = new System.Windows.Forms.Timer { Interval = 33 };
            timer.Tick += (s, e) => Tick();
            settle = new System.Windows.Forms.Timer { Interval = 350 };
            settle.Tick += (s, e) => Commit();
            Cross.LibraryChanged += Library;
            var draft = Set.Draft;
            Load(draft.Length > 0 ? Sight.Unpack(draft) : new Sight(), Set.DraftName, Set.DraftOf);
        }

        void Library() { if (view == View.Mine) Fill(); }
        public override void Release() { if (settle.Enabled) Commit(); Cross.ShowLive(null); Cross.LibraryChanged -= Library; timer.Dispose(); settle.Dispose(); }

        static bool Showing => Ui.Form.Current == PageId.Crosshair && Ui.Form.Visible && Ui.Form.WindowState != FormWindowState.Minimized;

        void Tick()
        {
            if (!Showing) { timer.Stop(); Cross.ShowLive(null); return; } // the next paint starts it again
            if (Form.ActiveForm != Ui.Form && Ctl.Settings.Look.Use < 2 && ++slow % 30 != 0) return; // behind another window: once a second is enough
            if (++slow % 90 == 0) oldApp?.Check();
            if (view == View.Design ? stage.Moving : preview.Moving) Ui.Form.Invalidate(Rectangle.Ceiling((view == View.Design ? stage : preview).Bounds));
            if (view != View.Design && grid.Moving) Ui.Form.Invalidate(Rectangle.Ceiling(grid.HoverRect));
        }

        // ---------------- build ----------------

        public override void Build()
        {
            Children.Clear();
            catButtons.Clear(); layers.Clear();
            leftCard = Add(new Panel { Painter = (g, r) => Theme.Card(g, r, 20) });
            rightCard = Add(new Panel { Painter = (g, r) => Theme.Card(g, r, 20) });
            tabs = Add(new Segmented { Options = new[] { "Browse", "My crosshairs", "Design" }, Get = () => (int)view, Set = i => Show((View)i) });
            BuildBrowse();
            BuildRight();
            BuildDesigner();
            Fill();
            Show(view);
        }

        void Show(View v)
        {
            bool changed = v != view;
            view = v;
            if (changed) { category = -1; search.Text = ""; Fill(); }
            PushLive();
            bool design = v == View.Design;
            foreach (var w in new Widget[] { search, cats, gridScroll, right }) w.Visible = !design;
            import.Visible = v == View.Mine;
            foreach (var w in new Widget[] { stage, inspector, bNew, bUndo, bRedo, bRandom, bSave, bUse, bName, liveToggle, liveLabel }) w.Visible = design;
            foreach (var l in layers) l.Visible = design;
            if (!Area.IsEmpty) Relayout();
            Ui.Invalidate();
        }

        void BuildBrowse()
        {
            search = Add(new SearchBox { Placeholder = "Search crosshairs", Changed = () => Fill() });
            import = Add(new Button { Text = "Import", Icon = Icons.Import, IconSize = 15, Style = BtnStyle.Secondary });
            import.OnClick = () => ImportMenu(new PointF(import.Bounds.X, import.Bounds.Bottom + 4 * S));
            cats = Add(new ScrollPanel { Relayout = LayoutCats });
            gridScroll = Add(new ScrollPanel { Relayout = LayoutGrid });
            grid = gridScroll.Add(new SightGrid
            {
                Host = gridScroll,
                Selected = i => Set.Picked && (Set.From == i.Id || (i.Preset != null && Cross.Find(Set.From)?.PresetId == i.Id)),
                Hearted = i => i.Preset != null && Cross.IsSaved(i.Id),
                OnPick = i => Cross.Use(i.Sight, i.Name, i.Id),
                OnCorner = i => { if (i.Preset != null) Cross.ToggleSaved(i.Preset); },
                OnMenu = ItemMenu,
            });
        }

        /// <summary>Rebuilds the list for the tab, category and search.</summary>
        void Fill()
        {
            cats.Children.Clear(); catButtons.Clear();
            void Cat(string name, int id, Func<string> count) => catButtons.Add(cats.Add(new ListButton { Text = name, Count = count, SelectedWhen = () => category == id, OnClick = () => { category = id; Fill(); } }));
            var words = search.Text.ToLowerInvariant().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (view == View.Mine)
            {
                Cat("All", -1, () => Set.Library.Count.ToString());
                Cat("Made by you", 0, () => Set.Library.Count(x => x.Made).ToString());
                Cat("Saved", 1, () => Set.Library.Count(x => !x.Made).ToString());
                grid.Items = Cross.Made.Concat(Cross.Saved).Where(x => (category < 0 || x.Made == (category == 0)) && words.All(w => x.Name.ToLowerInvariant().Contains(w)))
                    .Select(x => new SightItem { Id = x.Id, Name = x.Name, Saved = x, Animated = x.Sight.Anim != SightAnim.None }).ToList();
                grid.Heart = false;
            }
            else
            {
                var all = SightCatalog.All; var names = SightCatalog.Categories;
                if (counts == null) counts = all.GroupBy(p => p.Category).ToDictionary(g => g.Key, g => g.Count());
                Cat("All", -1, () => all.Count.ToString("N0"));
                Cat("Animated", -2, () => (animated ?? (animated = all.Count(p => p.Animated))).Value.ToString("N0"));
                for (int i = 0; i < names.Length; i++) { int k = i; Cat(names[i], i, () => counts.TryGetValue(k, out int n) ? n.ToString() : ""); }
                grid.Items = all.Where(p => (category == -1 || (category == -2 ? p.Animated : p.Category == category))
                        && (words.Length == 0 || words.All(w => p.Name.ToLowerInvariant().Contains(w) || names[p.Category].ToLowerInvariant().Contains(w))))
                    .Select(p => new SightItem { Id = p.Id, Name = p.Name, Preset = p, Animated = p.Animated }).ToList();
                grid.Heart = true;
            }
            string now = view + "|" + category + "|" + search.Text;
            if (now != filled) gridScroll.ToTop();
            filled = now;
            if (!Area.IsEmpty) { LayoutCats(); LayoutGrid(); }
            Ui.Invalidate();
        }
        string filled = "";
        static Dictionary<int, int> counts; static int? animated;

        void BuildRight()
        {
            right = Add(new ScrollPanel { Relayout = LayoutRight });
            oldApp = right.Add(new OldAppCard { Changed = () => { if (!Area.IsEmpty) LayoutRight(); Ui.Invalidate(); } });
            preview = right.Add(new SightView { Get = () => Cross.Current });
            nameLabel = right.Add(new Label { TextFn = () => Set.Picked ? Set.Name : "No crosshair yet", Font = Theme.F(16, semibold: true) });
            stateLabel = right.Add(new Label { TextFn = State, Font = Theme.F(12.5f), ColorFn = () => Cross.OnScreen ? Theme.Accent : Theme.TextMuted });
            showToggle = right.Add(new Toggle { Get = () => Set.On && Set.Picked, Set = v => Cross.SetOn(v), Hint = "Show the crosshair on your screen" });
            editBtn = right.Add(new Button { Text = "Edit in designer", Icon = Icons.Pencil, IconSize = 14, Style = BtnStyle.Secondary, EnabledWhen = () => Set.Picked, OnClick = () => { var mine = Cross.Find(Set.From); Edit(Cross.Current, mine != null && mine.Made ? mine.Name : Set.Name, mine != null && mine.Made ? mine.Id : ""); } });

            secPlace = right.Add(new Section("Size and place", null, null, Theme.Accent) { Compact = true });
            string Px(double v) => (v > 0 ? "+" : "") + Math.Round(v) + " px";
            secPlace.AddRow(new SliderRow("Size", 0.5, 4, 1, 0.05, () => Set.Size, v => Cross.Set(s => s.Size = v), v => v.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + "×", SliderLook.Accent, Theme.Accent) { Compact = true });
            secPlace.AddRow(new SliderRow("Left / right", -300, 300, 0, 1, () => Set.X, v => Cross.Set(s => s.X = (int)v), Px, SliderLook.Neutral, Theme.Accent) { Compact = true });
            secPlace.AddRow(new SliderRow("Up / down", -300, 300, 0, 1, () => -Set.Y, v => Cross.Set(s => s.Y = -(int)v), Px, SliderLook.Neutral, Theme.Accent) { Compact = true });

            secWhen = right.Add(new Section("When and where", null, null, Theme.Blue) { Compact = true });
            secWhen.AddRow(new ControlRow("Only while you play", () => "Shows when " + Ctl.GameNames + " is in front. The list is on the Day & night page.", new Toggle { Get = () => Set.OnlyInGame, Set = v => Cross.Set(s => s.OnlyInGame = v) }, 44, 24));
            var screens = Screen.AllScreens;
            if (screens.Length > 1)
            {
                Button pick = null;
                string Name(string dev) { int i = Array.FindIndex(screens, x => x.DeviceName == dev); return i < 0 || screens[i].Primary ? "Main screen" : "Screen " + (i + 1); }
                pick = new Button { TextFn = () => Name(Set.Monitor), Icon = Icons.Chevron, IconSize = 14, Dropdown = true, Style = BtnStyle.Secondary };
                pick.OnClick = () =>
                {
                    var m = Ui.Form.NewMenu();
                    foreach (var x in screens) { var dev = x.Primary ? "" : x.DeviceName; m.Items.Add(Name(dev), null, (a, b) => Cross.Set(s => s.Monitor = dev)); }
                    Ui.Form.ShowMenu(m, new PointF(pick.Bounds.X, pick.Bounds.Bottom + 4 * S));
                };
                secWhen.AddRow(new ControlRow("Monitor", null, pick, 140, 36));
            }

            secKeys = right.Add(new Section("Hotkeys", null, null, Theme.Amber) { Compact = true });
            ControlRow Key(string name, Func<Hotkey> get, string id) => new ControlRow(name, null, new KeyBindButton { Get = get, Set = k => Ctl.SetGlobalKey(id, k) }, 142, 36);
            secKeys.AddRow(Key("Show / hide", () => Set.ToggleKey, "crosshair"));
            secKeys.AddRow(Key("Next", () => Set.NextKey, "crosshair-next"));
            secKeys.AddRow(Key("Previous", () => Set.PrevKey, "crosshair-prev"));
            secKeys.FooterNote = () =>
            {
                var bad = Ctl.HotkeyFailures.Where(f => f.Contains("rosshair")).ToList();
                return bad.Count > 0 ? "Another program already uses: " + string.Join(", ", bad) + "."
                    : "Next and previous go through My crosshairs. If a game hides the crosshair, set that game to borderless or windowed.";
            };
        }

        static string State() => !Set.Picked ? "Click one to put it on screen" : !Set.On ? "Off" : Cross.OnScreen ? "On screen" : "Waiting for " + Ctl.GameNames;

        // ---------------- menus ----------------

        void ItemMenu(SightItem it, PointF p)
        {
            var m = Ui.Form.NewMenu();
            void Item(string t, Action a) => m.Items.Add(t, null, (s, e) => a());
            Item("Use this one", () => Cross.Use(it.Sight, it.Name, it.Id));
            if (it.Preset != null) Item(Cross.IsSaved(it.Id) ? "Remove from My crosshairs" : "Save to My crosshairs", () => Cross.ToggleSaved(it.Preset));
            bool made = it.Saved != null && it.Saved.Made;
            Item(made ? "Edit" : "Edit a copy", () => Edit(it.Sight, it.Name, made ? it.Id : ""));
            if (made)
            {
                Item("Rename…", () => Ui.Form.Prompt("Rename crosshair", "Give it a new name.", it.Name, "Rename", n => Cross.Update(it.Saved, it.Saved.Sight, n)));
                Item("Duplicate", () => Cross.AddMade(it.Sight, it.Name + " copy"));
            }
            m.Items.Add(new ToolStripSeparator());
            Share(m, it.Sight, it.Name);
            if (it.Saved != null)
            {
                m.Items.Add(new ToolStripSeparator());
                var del = m.Items.Add(made ? "Delete" : "Remove", null, (s, e) =>
                {
                    if (!made) { Cross.Delete(it.Saved); return; }
                    Ui.Form.Confirm("Delete crosshair", "Delete \"" + it.Name + "\"? Ctrl+Z brings it back.", "Delete", () => Cross.Delete(it.Saved), danger: true);
                });
                del.ForeColor = Theme.Red;
            }
            Ui.Form.ShowMenu(m, p);
        }

        static void Share(ContextMenuStrip m, Sight s, string name)
        {
            m.Items.Add("Copy share code", null, (a, b) =>
            {
                try { Clipboard.SetText(s.ToCode(name)); Ui.Form.ShowToast("Share code copied"); } catch { Ui.Form.ShowToast("Could not use the clipboard"); }
            });
            m.Items.Add("Save as picture…", null, (a, b) =>
            {
                string file = string.Concat((name.Length == 0 ? "crosshair" : name).Split(Path.GetInvalidFileNameChars()));
                using (var dlg = new SaveFileDialog { Filter = "PNG picture (*.png)|*.png", FileName = file + ".png", Title = "Save crosshair" })
                {
                    if (dlg.ShowDialog(Ui.Form) != DialogResult.OK) return;
                    try { using (var px = SightDraw.Render(s, 8)) using (var bmp = px.Clone(new Rectangle(0, 0, px.Width, px.Height), PixelFormat.Format32bppArgb)) bmp.Save(dlg.FileName, ImageFormat.Png); Ui.Form.ShowToast("Picture saved"); }
                    catch { Ui.Form.ShowToast("Could not write that file"); }
                }
            });
        }

        void ImportMenu(PointF p)
        {
            var m = Ui.Form.NewMenu();
            m.Items.Add("Paste share code", null, (s, e) => { string t = ""; try { t = Clipboard.ContainsText() ? Clipboard.GetText() : ""; } catch { } Imported(Cross.Import(t), "No new crosshair code on the clipboard"); });
            m.Items.Add("From a file…", null, (s, e) =>
            {
                using (var dlg = new OpenFileDialog { Filter = "Crosshair backups (*.json;*.txt)|*.json;*.txt|All files (*.*)|*.*", Title = "Import crosshairs" })
                {
                    if (dlg.ShowDialog(Ui.Form) != DialogResult.OK) return;
                    try { Imported(Cross.Import(File.ReadAllText(dlg.FileName)), "No new crosshairs in that file"); } catch { Ui.Form.ShowToast("Could not read that file"); }
                }
            });
            string dir = OldFjordSight.DataFolder(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData)), lib = dir == null ? null : Path.Combine(dir, "library.json");
            if (lib != null && File.Exists(lib)) m.Items.Add("From Fjord Sight", null, (s, e) => { try { Imported(Cross.Import(File.ReadAllText(lib)), "Everything from Fjord Sight is already here"); } catch { Ui.Form.ShowToast("Could not read Fjord Sight's crosshairs"); } });
            if (Set.Library.Count > 0)
            {
                m.Items.Add(new ToolStripSeparator());
                m.Items.Add("Copy share codes for all of mine", null, (s, e) =>
                {
                    try { Clipboard.SetText(string.Join(Environment.NewLine, Cross.Made.Concat(Cross.Saved).Select(x => x.Sight.ToCode(x.Name)))); Ui.Form.ShowToast(Set.Library.Count + " share codes copied"); } catch { Ui.Form.ShowToast("Could not use the clipboard"); }
                });
            }
            Ui.Form.ShowMenu(m, p);
        }

        static void Imported(int n, string none) => Ui.Form.ShowToast(n == 0 ? none : n == 1 ? "1 crosshair added" : n + " crosshairs added");

        // ---------------- designer ----------------

        void Load(Sight s, string name, string of)
        {
            d = s.Clone(); dName = Sight.CleanName(name); dOf = Cross.Find(of) != null ? of : ""; dirty = false;
            Commit(keepDirty: true);
        }

        void Edit(Sight s, string name, string of) { Load(s, name, of); part = Part.Main; Show(View.Design); BuildInspector(); }

        /// <summary>A change from a control: shows at once and becomes one undo step when it settles.</summary>
        void Change(Action<Sight> f)
        {
            f(d); dirty = true;
            settle.Stop(); settle.Start();
            PushLive();
            Ui.Invalidate();
        }

        void Commit(bool keepDirty = false)
        {
            settle.Stop();
            if (history.Count > 0 && history[at].SameAs(d) && !keepDirty) return;
            if (history.Count > 0) history.RemoveRange(at + 1, history.Count - at - 1);
            history.Add(d.Clone());
            if (history.Count > 100) history.RemoveAt(0);
            at = history.Count - 1;
            KeepDraft();
        }

        void KeepDraft() { Set.Draft = d.Pack(); Set.DraftName = dName; Set.DraftOf = dOf; if (Ui.Form != null) Ctl.SaveSoon(); }

        /// <summary>Ctrl+Z while the designer is open belongs to the drawing. False when it isn't open.</summary>
        public bool UndoHere(int by) { if (view != View.Design) return false; Undo(by); return true; }
        void Undo(int by)
        {
            Commit();
            int n = at + by;
            if (n < 0 || n >= history.Count) return;
            at = n; d = history[at].Clone(); dirty = true;
            KeepDraft(); PushLive(); Ui.Invalidate();
        }

        void PushLive() => Cross.ShowLive(liveOn && view == View.Design && Showing ? d : null);

        void Save()
        {
            Commit();
            var it = Cross.Find(dOf);
            if (it != null) { Cross.Update(it, d, dName); dirty = false; Ui.Form.ShowToast("Saved"); return; }
            SaveNew();
        }

        void SaveNew() => Ui.Form.Prompt("Save crosshair", "It goes into My crosshairs.", dName.Length > 0 ? dName : "My crosshair", "Save", n =>
        {
            var it = Cross.AddMade(d, n);
            dName = it.Name; dOf = it.Id; dirty = false;
            KeepDraft();
            Ui.Form.ShowToast("Saved to My crosshairs");
        });

        bool PartOn(Part p)
        {
            switch (p)
            {
                case Part.Lines: return d.Is(SF.LinesOn);
                case Part.Dot: return d.Is(SF.DotOn);
                case Part.Circle: return d.Is(SF.RingOn);
                case Part.Shape: return d.Shape != SightShape.None;
                case Part.Outline: return d.Is(SF.OutlineOn);
                case Part.Glow: return d.Is(SF.GlowOn);
                case Part.Animation: return d.Anim != SightAnim.None;
                default: return true;
            }
        }

        void SwitchPart(Part p, bool on)
        {
            Change(s =>
            {
                double v = on ? 1 : 0;
                switch (p)
                {
                    case Part.Lines: s[SF.LinesOn] = v; if (on && s[SF.LinesLen] == 0) s[SF.LinesLen] = 7; break;
                    case Part.Dot: s[SF.DotOn] = v; break;
                    case Part.Circle: s[SF.RingOn] = v; break;
                    case Part.Shape: if (on) SetShape(s, SightShape.Chevron); else s[SF.ExtraType] = 0; break;
                    case Part.Outline: s[SF.OutlineOn] = v; break;
                    case Part.Glow: s[SF.GlowOn] = v; break;
                    case Part.Animation: s[SF.AnimType] = on ? (int)SightAnim.Rgb : 0; break;
                }
            });
            part = p;
            BuildInspector();
        }

        // starting values that look right for each shape: size, distance, thickness, count, spacing
        static readonly Dictionary<SightShape, double[]> ShapeStart = new Dictionary<SightShape, double[]>
        {
            [SightShape.Chevron] = new[] { 6, 2, 2, 3, 4d }, [SightShape.Brackets] = new[] { 4, 9, 1.5, 3, 4 }, [SightShape.Box] = new[] { 6, 7, 1.5, 3, 4 },
            [SightShape.Diamond] = new[] { 6, 8, 1.5, 3, 4 }, [SightShape.Triangle] = new[] { 6, 8, 1.5, 3, 4 }, [SightShape.Ticks] = new[] { 6, 8, 1.5, 3, 4d },
            [SightShape.Arcs] = new[] { 60, 12, 2, 2, 4d }, [SightShape.Dots] = new[] { 2, 6, 1.5, 4, 4 }, [SightShape.Star] = new[] { 5, 0, 1.5, 1, 4 },
            [SightShape.Heart] = new[] { 7, 0, 1.5, 1, 4 }, [SightShape.Sparkle] = new[] { 6, 0, 1.5, 1, 4 }, [SightShape.Petals] = new[] { 5, 1, 1.5, 5, 4 },
        };
        static readonly string[] ShapeNames = { "None", "Chevron", "Brackets", "Box", "Diamond", "Triangle", "Drop ticks", "Arcs", "Dot ring", "Star", "Heart", "Sparkle", "Petals" };
        static readonly string[] AnimNames = { "None", "RGB cycle", "Pulse", "Breathe", "Spin", "Flare", "Blink", "Wobble", "Heartbeat", "Strobe", "Glitch", "Vortex" };

        static void SetShape(Sight s, SightShape k)
        {
            if (s.Shape == k) return;
            var v = ShapeStart[k];
            s[SF.ExtraType] = (int)k; s[SF.ExtraSize] = v[0]; s[SF.ExtraOffset] = v[1]; s[SF.ExtraThick] = v[2]; s[SF.ExtraCount] = v[3]; s[SF.ExtraSpacing] = v[4];
        }

        void BuildDesigner()
        {
            stage = Add(new SightView { Stage = true, Get = () => d });
            inspector = Add(new ScrollPanel { Relayout = LayoutInspector });
            string[] names = { "Color and size", "Lines", "Dot", "Circle", "Shape", "Outline", "Glow", "Animation" };
            foreach (Part p in Enum.GetValues(typeof(Part)))
            {
                var k = p;
                layers.Add(Add(new LayerButton(k == Part.Main ? null : (Func<bool>)(() => PartOn(k)), v => SwitchPart(k, v)) { Text = names[(int)k], SelectedWhen = () => part == k, OnClick = () => { part = k; BuildInspector(); } }));
            }
            bNew = Add(new Button { Text = "New", Icon = Icons.Chevron, IconSize = 12, Style = BtnStyle.Ghost });
            bNew.OnClick = () =>
            {
                var m = Ui.Form.NewMenu();
                m.Items.Add("Blank crosshair", null, (s, e) => Edit(new Sight(), "", ""));
                if (Set.Picked) m.Items.Add("Copy of the one on screen", null, (s, e) => Edit(Cross.Current, Set.Name, ""));
                m.Items.Add("From a share code", null, (s, e) =>
                {
                    string t = ""; try { t = Clipboard.ContainsText() ? Clipboard.GetText() : ""; } catch { }
                    if (Sight.TryCode(t, out var x, out var n)) Edit(x, n, ""); else Ui.Form.ShowToast("No crosshair code on the clipboard");
                });
                m.Items.Add(new ToolStripSeparator());
                if (dOf.Length > 0) m.Items.Add("Save as a new one…", null, (s, e) => SaveNew());
                Share(m, d, dName);
                Ui.Form.ShowMenu(m, new PointF(bNew.Bounds.X, bNew.Bounds.Bottom + 4 * S));
            };
            bUndo = Add(new Button { Icon = Icons.Reset, IconSize = 15, Style = BtnStyle.Ghost, Hint = "Undo", EnabledWhen = () => at > 0 || settle.Enabled, OnClick = () => Undo(-1) });
            bRedo = Add(new Button { Icon = Icons.Redo, IconSize = 15, Style = BtnStyle.Ghost, Hint = "Redo", EnabledWhen = () => at < history.Count - 1, OnClick = () => Undo(1) });
            bRandom = Add(new Button { Icon = Icons.Dice, IconSize = 17, Style = BtnStyle.Ghost, Hint = "Surprise me", OnClick = () => { Commit(); d = RandomSight(new Random()); dirty = true; Commit(); PushLive(); BuildInspector(); } });
            bName = Add(new Button { TextFn = () => dName.Length > 0 ? dName : "Untitled", Icon = Icons.Pencil, IconSize = 13, Style = BtnStyle.Ghost, Hint = "Rename", OnClick = () => Ui.Form.Prompt("Name", "Give this crosshair a name.", dName, "OK", n => { dName = Sight.CleanName(n); dirty = true; KeepDraft(); }) });
            liveToggle = Add(new Toggle { Get = () => liveOn, Set = v => { liveOn = v; PushLive(); }, Hint = "See your edits in the middle of your screen as you make them" });
            liveLabel = Add(new Label { Text = "Live on screen", Font = Theme.F(13), Color = Theme.TextMuted });
            bSave = Add(new Button { Text = "Save", Style = BtnStyle.Secondary, EnabledWhen = () => !d.IsEmpty && (dirty || dOf.Length == 0), OnClick = Save });
            bUse = Add(new Button { Text = "Use it", Style = BtnStyle.Primary, EnabledWhen = () => !d.IsEmpty, OnClick = () => { Commit(); Cross.Use(d, dName.Length > 0 ? dName : "My crosshair", !dirty ? dOf : ""); Ui.Form.ShowToast("On your screen"); } });
            BuildInspector();
        }

        public static Sight RandomSight(Random r)
        {
            bool Ch(double p) => r.NextDouble() < p;
            double Pick(params double[] a) => a[r.Next(a.Length)];
            double Rnd(double a, double b, double st = 0.5) => Math.Round((a + r.NextDouble() * (b - a)) / st) * st;
            var s = new Sight();
            s[SF.Color] = Pick(0x3dff7a, 0x00e5ff, 0xffe600, 0xb6ff1a, 0xff9a1f, 0xff3347, 0xff3df2, 0xff7ad9, 0xa87bff, 0x3aa0ff, 0xffffff);
            s[SF.LinesOn] = Ch(0.75) ? 1 : 0; s[SF.LinesLen] = Rnd(3, 12); s[SF.LinesThick] = Pick(1, 1.5, 2, 2, 3); s[SF.LinesGap] = Rnd(0, 8);
            if (Ch(0.2)) s[SF.LinesTop] = 0;
            if (Ch(0.15)) s[SF.LinesRotation] = 45;
            s[SF.LinesRound] = Ch(0.25) ? 1 : 0;
            s[SF.DotOn] = !s.Is(SF.LinesOn) || Ch(0.4) ? 1 : 0; s[SF.DotSize] = Pick(1.5, 2, 2, 3, 4); s[SF.DotShape] = Pick(0, 0, 1, 2);
            s[SF.RingOn] = Ch(0.35) ? 1 : 0; s[SF.RingRadius] = Rnd(Math.Max(6, s[SF.LinesGap] + 2), 16); s[SF.RingThick] = Pick(1, 1.5, 2);
            s[SF.RingSegments] = Pick(0, 0, 2, 3, 4, 6, 8, 12); s[SF.RingGap] = s[SF.RingSegments] > 0 ? Rnd(10, 40, 5) : 0; s[SF.RingRotation] = Pick(0, 45);
            if (Ch(0.35)) SetShape(s, (SightShape)r.Next(1, ShapeNames.Length));
            s[SF.OutlineOn] = Ch(0.8) ? 1 : 0; s[SF.GlowOn] = Ch(0.2) ? 1 : 0;
            if (Ch(0.3)) { s[SF.AnimType] = r.Next(1, AnimNames.Length); s[SF.AnimSpeed] = s.Anim == SightAnim.Spin ? Pick(0.15, 0.25, 0.5) : Pick(0.4, 0.6, 1); s[SF.AnimAmount] = Pick(35, 50, 70); }
            return s;
        }

        void BuildInspector()
        {
            inspector.Children.Clear();
            string[] titles = { "Color and size", "Lines", "Dot", "Circle", "Shape", "Outline", "Glow", "Animation" };
            secPart = inspector.Add(new Section(titles[(int)part], null, null, Theme.Accent) { Compact = true });
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            void Slide(string label, SF f, double min, double max, double step, string unit = "px")
            {
                bool pct = unit == "%";
                secPart.AddRow(new SliderRow(label, min, max, Sight.Fields[(int)f].Default, step, () => d[f], v => Change(s => s[f] = v),
                    v => pct ? Math.Round(v * 100) + "%" : v.ToString("0.##", inv) + (unit == "" || unit == "°" || unit == "×" ? unit : " " + unit),
                    SliderLook.Accent, Theme.Accent) { Compact = true });
            }
            void Tint(string label, SF f) => secPart.AddRow(new ColorRow(label, f, () => d, v => Change(s => s[f] = v)));

            switch (part)
            {
                case Part.Main:
                    Tint("Main color", SF.Color);
                    Slide("Scale", SF.Scale, 0.5, 4, 0.05, "×"); Slide("Rotation", SF.Rotation, 0, 360, 1, "°"); PctRow("Opacity", SF.Opacity, 0.05);
                    break;
                case Part.Lines:
                    Slide("Length", SF.LinesLen, 0, 40, 0.5); Slide("Thickness", SF.LinesThick, 0.5, 10, 0.5); Slide("Gap", SF.LinesGap, -8, 30, 0.5);
                    secPart.AddRow(new ChoiceRow("Which lines", 4, 32, 4, i => new[] { "Top", "Right", "Bottom", "Left" }[i], i => d.Is(SF.LinesTop + i), i => Change(s => s[SF.LinesTop + i] = s.Is(SF.LinesTop + i) ? 0 : 1)));
                    secPart.AddRow(new ChoiceRow("Ends", 2, 32, 2, i => i == 0 ? "Square" : "Rounded", i => d.Is(SF.LinesRound) == (i == 1), i => Change(s => s[SF.LinesRound] = i)));
                    Slide("Rotation", SF.LinesRotation, 0, 360, 1, "°");
                    Tint("Color", SF.LinesColor); PctRow("Opacity", SF.LinesOpacity, 0);
                    break;
                case Part.Dot:
                    Slide("Size", SF.DotSize, 0.5, 16, 0.5);
                    secPart.AddRow(new ChoiceRow("Shape", 3, 32, 3, i => new[] { "Circle", "Square", "Diamond" }[i], i => (int)d[SF.DotShape] == i, i => Change(s => { s[SF.DotShape] = i; s[SF.DotOn] = 1; })));
                    Tint("Color", SF.DotColor); PctRow("Opacity", SF.DotOpacity, 0);
                    break;
                case Part.Circle:
                    Slide("Radius", SF.RingRadius, 1, 40, 0.5); Slide("Thickness", SF.RingThick, 0.5, 8, 0.5);
                    Slide("Pieces", SF.RingSegments, 0, 24, 1, ""); Slide("Gap between pieces", SF.RingGap, 0, 90, 1, "°"); Slide("Rotation", SF.RingRotation, 0, 360, 1, "°");
                    Tint("Color", SF.RingColor); PctRow("Opacity", SF.RingOpacity, 0);
                    break;
                case Part.Shape:
                {
                    secPart.AddRow(new ChoiceRow(null, 4, 58, 12, i => ShapeNames[i + 1], i => (int)d.Shape == i + 1, i => { Change(s => SetShape(s, (SightShape)(i + 1))); BuildInspector(); }, ShapeArt));
                    var k = d.Shape;
                    bool round = k == SightShape.Star || k == SightShape.Heart || k == SightShape.Sparkle || k == SightShape.Dots || k == SightShape.Petals;
                    if (k == SightShape.None) break;
                    if (k == SightShape.Ticks || k == SightShape.Arcs || round) Slide("How many", SF.ExtraCount, 1, k == SightShape.Dots ? 16 : 12, 1, "");
                    if (k != SightShape.Box && k != SightShape.Diamond && k != SightShape.Triangle)
                        Slide(k == SightShape.Arcs ? "Arc length" : k == SightShape.Ticks ? "Width" : k == SightShape.Brackets || k == SightShape.Chevron ? "Arm length" : "Size", SF.ExtraSize, k == SightShape.Arcs ? 5 : 0.5, k == SightShape.Arcs ? 170 : 24, k == SightShape.Arcs ? 1 : 0.5, k == SightShape.Arcs ? "°" : "px");
                    Slide("Distance", SF.ExtraOffset, k == SightShape.Chevron ? -10 : 0, 40, 0.5);
                    if (k == SightShape.Ticks) Slide("Spacing", SF.ExtraSpacing, 1, 12, 0.5);
                    if (!round) Slide("Thickness", SF.ExtraThick, 0.5, 6, 0.5);
                    Tint("Color", SF.ExtraColor); PctRow("Opacity", SF.ExtraOpacity, 0);
                    break;
                }
                case Part.Outline:
                    Slide("Thickness", SF.OutlineThick, 0.5, 4, 0.5); Tint("Color", SF.OutlineColor); PctRow("Opacity", SF.OutlineOpacity, 0);
                    break;
                case Part.Glow:
                    Slide("Size", SF.GlowSize, 1, 16, 0.5); PctRow("Strength", SF.GlowOpacity, 0.05); Tint("Color", SF.GlowColor);
                    break;
                case Part.Animation:
                    secPart.AddRow(new ChoiceRow(null, 3, 34, 11, i => AnimNames[i + 1], i => (int)d.Anim == i + 1, i => { Change(s => s[SF.AnimType] = i + 1); BuildInspector(); }));
                    if (d.Anim == SightAnim.None) break;
                    Slide("Speed", SF.AnimSpeed, 0.05, 4, 0.05, "/s");
                    if (d.Anim != SightAnim.Rgb && d.Anim != SightAnim.Spin && d.Anim != SightAnim.Vortex)
                        secPart.AddRow(new SliderRow("Amount", 0, 100, 50, 1, () => d[SF.AnimAmount], v => Change(s => s[SF.AnimAmount] = v), v => Math.Round(v) + "%", SliderLook.Accent, Theme.Accent) { Compact = true });
                    break;
            }
            if (part != Part.Main && part != Part.Shape && part != Part.Animation) secPart.FooterNote = () => PartOn(part) ? "" : "This part is off. Turn it on in the list on the left.";
            inspector.ToTop();
            if (!Area.IsEmpty) LayoutInspector();
            Ui.Invalidate();

            void PctRow(string label, SF f, double min) =>
                secPart.AddRow(new SliderRow(label, min * 100, 100, Sight.Fields[(int)f].Default * 100, 5, () => d[f] * 100, v => Change(s => s[f] = v / 100), v => Math.Round(v) + "%", SliderLook.Accent, Theme.Accent) { Compact = true });
        }

        static void ShapeArt(int i, Graphics g, RectangleF r, Color c)
        {
            var s = new Sight().With(SF.LinesOn, 0).With(SF.OutlineOn, 0).With(SF.Color, (c.R << 16) | (c.G << 8) | c.B);
            var k = (SightShape)(i + 1);
            SetShape(s, k);
            if (k == SightShape.Chevron) s[SF.ExtraOffset] = -3;
            if (k == SightShape.Ticks) { s[SF.ExtraOffset] = -3; s[SF.ExtraSpacing] = 3; s[SF.ExtraSize] = 10; }
            RenderCache.Draw(g, RenderCache.Key("shape", i, c, r.Width, r.Height), r, gg =>
            {
                using (var b = SightDraw.Render(s, SightDraw.FitZoom(s, Math.Min(r.Width, r.Height), 4)))
                    RenderCache.Blit(gg, b, (int)(r.X + (r.Width - b.Width) / 2), (int)(r.Y + (r.Height - b.Height) / 2));
            });
        }

        // ---------------- layout ----------------

        public override void Layout(RectangleF area)
        {
            Area = area;
            float gap = 16 * S, top = area.Y + HeaderH * S, h = area.Bottom - top;
            float rw = Math.Max(300 * S, Math.Min(350 * S, area.Width * 0.28f));
            leftCard.Bounds = new RectangleF(area.X, top, area.Width - rw - gap, h);
            rightCard.Bounds = new RectangleF(area.Right - rw, top, rw, h);
            var l = leftCard.Bounds;
            float pad = 14 * S;
            tabs.Bounds = new RectangleF(l.X + pad, l.Y + pad, Math.Min(348 * S, l.Width * 0.52f), 38 * S);
            float bodyY = tabs.Bounds.Bottom + 12 * S;
            float x = l.Right - pad;
            if (import.Visible) { import.Bounds = new RectangleF(x - 104 * S, tabs.Bounds.Y, 104 * S, 38 * S); x -= 112 * S; }
            float sw = Math.Min(260 * S, x - tabs.Bounds.Right - 14 * S);
            search.Bounds = new RectangleF(x - sw, tabs.Bounds.Y, sw, 38 * S);

            cats.Bounds = new RectangleF(l.X + pad, bodyY, 148 * S, l.Bottom - 12 * S - bodyY);
            gridScroll.Bounds = new RectangleF(cats.Bounds.Right + 14 * S, bodyY - 4 * S, l.Right - 8 * S - cats.Bounds.Right - 14 * S, l.Bottom - 10 * S - bodyY + 4 * S);
            LayoutCats(); LayoutGrid();
            right.Bounds = RectangleF.Inflate(rightCard.Bounds, -6 * S, -12 * S);
            LayoutRight();

            // designer
            float ly = bodyY;
            foreach (var b in layers) { b.Layout(new RectangleF(l.X + pad, ly, 168 * S, 38 * S)); ly += 42 * S; }
            float bx = l.X + pad + 168 * S + 14 * S, by = l.Bottom - pad - 38 * S, bh = 38 * S;
            stage.Bounds = new RectangleF(bx, bodyY, l.Right - pad - bx, by - 10 * S - bodyY);
            bUse.Bounds = new RectangleF(l.Right - pad - 84 * S, by, 84 * S, bh);
            bSave.Bounds = new RectangleF(bUse.Bounds.X - 8 * S - 76 * S, by, 76 * S, bh);
            float tx = bx;
            bNew.Bounds = new RectangleF(tx, by, 78 * S, bh); tx += 82 * S;
            foreach (var b in new[] { bUndo, bRedo, bRandom }) { b.Bounds = new RectangleF(tx, by, 36 * S, bh); tx += 38 * S; }
            liveLabel.Visible = view == View.Design && bSave.Bounds.X - tx > 164 * S;
            float lw = liveLabel.Visible ? 96 * S : 0;
            liveLabel.Bounds = new RectangleF(bSave.Bounds.X - 14 * S - lw, by, lw, bh);
            liveToggle.Bounds = new RectangleF(liveLabel.Bounds.X - (lw > 0 ? 9 * S : 0) - 42 * S, by + 7 * S, 42 * S, 24 * S);
            float nw = Math.Min(l.Right - pad - tabs.Bounds.Right - 10 * S, Theme.Measure(dName.Length > 0 ? dName : "Untitled", Theme.F(13.5f, semibold: true)).Width + 48 * S);
            bName.Bounds = new RectangleF(l.Right - pad - nw, tabs.Bounds.Y, nw, 38 * S);
            inspector.Bounds = RectangleF.Inflate(rightCard.Bounds, -6 * S, -14 * S);
            LayoutInspector();
        }

        void LayoutCats()
        {
            var r = cats.Bounds;
            float y = r.Y - cats.Offset, h = 31 * S, w = catButtons.Count * (h + 2 * S) > r.Height + 1 ? r.Width - 8 * S : r.Width;
            foreach (var b in catButtons) { b.Bounds = new RectangleF(r.X, y, w, h); b.Clip = r; y += h + 2 * S; }
            cats.ContentHeight = catButtons.Count * (h + 2 * S);
            if (cats.Offset > cats.MaxOffset) { cats.ClampOffset(); LayoutCats(); }
        }

        void LayoutGrid()
        {
            var r = gridScroll.Bounds;
            float w = r.Width - 12 * S;
            gridScroll.ContentHeight = grid.Measure(w) + 8 * S;
            if (gridScroll.Offset > gridScroll.MaxOffset) gridScroll.ClampOffset();
            grid.Bounds = new RectangleF(r.X, r.Y + 4 * S - gridScroll.Offset, w, gridScroll.ContentHeight);
        }

        void LayoutRight()
        {
            var r = right.Bounds;
            float x = r.X + 12 * S, w = r.Width - 24 * S, y0 = r.Y + 4 * S - right.Offset, y = y0;
            if (oldApp.Visible) { float oh = oldApp.Measure(w); oldApp.Layout(new RectangleF(x, y, w, oh)); y += oh + 12 * S; }
            preview.Bounds = new RectangleF(x, y, w, 168 * S); y += 178 * S;
            nameLabel.Bounds = new RectangleF(x, y, w - 60 * S, 24 * S);
            stateLabel.Bounds = new RectangleF(x, y + 23 * S, w - 60 * S, 20 * S);
            showToggle.Bounds = new RectangleF(x + w - 48 * S, y + 9 * S, 48 * S, 26 * S); y += 52 * S;
            editBtn.Bounds = new RectangleF(x, y, w, 36 * S); y += 50 * S;
            foreach (var s in new[] { secPlace, secWhen, secKeys }) { float h = s.MeasureHeight(w); s.Layout(new RectangleF(x, y, w, h)); y += h + 8 * S; }
            foreach (var c in right.Children) c.Clip = r;
            right.ContentHeight = y - y0 + 4 * S;
            if (right.Offset > right.MaxOffset) { right.ClampOffset(); LayoutRight(); }
        }

        void LayoutInspector()
        {
            var r = inspector.Bounds;
            float x = r.X + 14 * S, w = r.Width - 28 * S, h = secPart.MeasureHeight(w);
            secPart.Layout(new RectangleF(x, r.Y - inspector.Offset, w, h));
            inspector.ContentHeight = h + 8 * S;
            if (inspector.Offset > inspector.MaxOffset) { inspector.ClampOffset(); LayoutInspector(); }
        }

        public override void Paint(Graphics g)
        {
            if (Native.IsWindows && !timer.Enabled && Showing) { timer.Start(); oldApp.Check(); PushLive(); }
            if (view == View.Design) Layout(Area); // the name button follows the name
            PaintHeader(g, "Crosshair", "A crosshair in the middle of your screen while you play. Pick one, or make your own.");
            base.Paint(g);
            if (view != View.Design && grid.Items.Count == 0) PaintNothing(g);
        }

        void PaintNothing(Graphics g)
        {
            var r = gridScroll.Bounds;
            bool empty = view == View.Mine && search.Text.Length == 0 && category < 0;
            Theme.Txt(g, empty ? "Nothing here yet" : "No crosshairs found", Theme.F(16, semibold: true), Theme.Text, new RectangleF(r.X, r.Y + r.Height * 0.36f, r.Width, 26 * S), Theme.H.Center);
            Theme.Txt(g, empty ? "Press the heart on one you like, or make your own in Design." : "Try another word or category.", Theme.F(13), Theme.TextMuted, new RectangleF(r.X, r.Y + r.Height * 0.36f + 28 * S, r.Width, 22 * S), Theme.H.Center);
        }

        // for the preview renders
        internal void Demo(int v, int p = 0) { part = (Part)p; Show((View)v); if (v == 2) BuildInspector(); }
        internal void DemoOld() { oldApp.Visible = true; LayoutRight(); }
        internal void DemoSearch(string t) { search.Text = t; Fill(); }
    }

    /// <summary>Shown while the separate Fjord Sight app is still on this PC.</summary>
    public sealed class OldAppCard : Widget
    {
        static AppController Ctl => Ui.Form.Ctl;
        public Action Changed;
        readonly Button remove;
        string uninstaller; bool running, removing; int checking;

        public OldAppCard()
        {
            Visible = false;
            remove = Add(new Button { TextFn = () => removing ? "Removing…" : "Remove it", Style = BtnStyle.Secondary, EnabledWhen = () => !removing, OnClick = Remove });
        }

        string Text => uninstaller == null && Visible && running
            ? "Fjord Sight is still open, so you may see two crosshairs. Everything it had is in here now. Quit it from its tray icon."
            : "Everything from Fjord Sight is in here now, so you can remove the old app.";

        public float Measure(float w) { remove.Visible = uninstaller != null || !Native.IsWindows; return Theme.Measure(Text, Theme.F(12.5f), w - 28 * S).Height + (remove.Visible ? 74 : 26) * S; }
        public void Layout(RectangleF r) { Bounds = r; remove.Bounds = new RectangleF(r.X + 14 * S, r.Bottom - 48 * S, 112 * S, 34 * S); }

        protected override void PaintSelf(Graphics g)
        {
            Theme.FillRound(g, Bounds, 13 * S, Theme.WithAlpha(Theme.Amber, 22));
            Theme.StrokeRound(g, Bounds, 13 * S, Theme.WithAlpha(Theme.Amber, 110), Math.Max(1, S));
            Theme.Txt(g, Text, Theme.F(12.5f), Theme.Text, new RectangleF(Bounds.X + 14 * S, Bounds.Y + 12 * S, Bounds.Width - 28 * S, Bounds.Height - 20 * S), Theme.H.Left, false, true);
        }

        public void Check()
        {
            if (!Native.IsWindows || Interlocked.Exchange(ref checking, 1) != 0) return;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                string u = null; bool r = false;
                try { u = OldFjordSight.Uninstaller; r = OldFjordSight.Running; } catch { }
                checking = 0;
                var f = Ui.Form;
                try { if (f != null && f.IsHandleCreated && !f.IsDisposed) f.BeginInvoke(new Action(() => Now(u, r))); } catch { }
            });
        }

        void Now(string u, bool r)
        {
            if (removing && u == null && !r)
            {
                removing = false;
                if (Ctl.Settings.Crosshair.Picked) Ctl.Cross.SetOn(true);
                Ctl.RegisterHotkeys(); // it had some of the same keys
                Ui.Form.ShowToast("Fjord Sight removed");
            }
            if (u == uninstaller && r == running && Visible == (u != null || r)) return;
            uninstaller = u; running = r; Visible = u != null || r;
            Changed();
        }

        void Remove()
        {
            Ui.Form.Confirm("Remove Fjord Sight", "Opens Fjord Sight's own uninstaller. Your crosshairs are already in here and stay.", "Continue", () =>
            {
                try
                {
                    Process.Start(new ProcessStartInfo(uninstaller) { UseShellExecute = true });
                    removing = true;
                    // if it's cancelled the button comes back
                    var t = new System.Windows.Forms.Timer { Interval = 60000 };
                    t.Tick += (s, e) => { t.Dispose(); removing = false; Ui.Invalidate(); };
                    t.Start();
                }
                catch { Ui.Form.ShowToast("Couldn't open the uninstaller"); }
            });
        }
    }
}
