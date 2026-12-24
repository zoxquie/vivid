using System;
using System.Collections.Generic;
using System.Linq;

namespace Vivid
{
    public enum GearKind { Mouse, Keyboard, Pad, Sound, Mic, Screen, Other }
    public enum GearLink { Unknown, Cable, Receiver, Bluetooth }

    /// <summary>Something you play with that's plugged in or connected.</summary>
    public sealed class GearThing
    {
        public GearKind Kind; public GearLink Link; public string Id = "", Name = "", Brand = "", Note = "";
        /// <summary>The one Windows (or the game) uses.</summary>
        public bool Main;
    }

    /// <summary>A program that comes with gaming gear, as this app knows it.</summary>
    public sealed class GearSoft
    {
        public string Name, Tip = ""; public string[] Programs; public string Brand = "";
        /// <summary>It drives lights, records in the background, or changes Windows for games. Two of a kind get in each other's way.</summary>
        public bool Lights, Records, Boosts;
        /// <summary>Changes buttons into other buttons, which some games don't allow.</summary>
        public bool Remaps;
        /// <summary>The gear can keep its settings itself, so this doesn't have to run.</summary>
        public bool Memory;
    }

    /// <summary>One of those, as it is on this PC.</summary>
    public sealed class GearProgram { public GearSoft Soft; public bool Running; public long Bytes; public StartupApp Starts; public string Path = ""; }

    public sealed class GearSettings
    {
        /// <summary>Reports a second, measured per device.</summary>
        public Dictionary<string, int> Rates { get; set; } = new Dictionary<string, int>();
        /// <summary>Devices whose switches pressed twice by themselves in the test.</summary>
        public Dictionary<string, int> Doubles { get; set; } = new Dictionary<string, int>();
        public void Sanitize() { Rates = Rates ?? new Dictionary<string, int>(); Doubles = Doubles ?? new Dictionary<string, int>(); if (Rates.Count > 40) Rates.Clear(); if (Doubles.Count > 40) Doubles.Clear(); }
    }

    /// <summary>Windows' own settings for the things you play with. Saved and put back the same way as on the Boost page.</summary>
    public static class GearTweaks
    {
        const string Cards = @"Software\Microsoft\DirectX\UserGpuPreferences", All_ = "DirectXUserGlobalSettings"; public const int Mouse = 10, Keys = 11, Sound = 12, Screen = 13, Usb = 14;
        static Tweak Card(string id, string title, string desc, bool recommended, int from, string option) => new Tweak
        {
            Id = id, Title = title, Desc = desc, Recommended = recommended, From = from, Group = Screen,
            Get = s => Booster.Option(s.ReadText(Cards, All_), option) == "1", Save = s => Booster.Option(s.ReadText(Cards, All_), option) ?? "-",
            Restore = (s, t) => s.WriteText(Cards, All_, Booster.WithOption(s.ReadText(Cards, All_), option, t == "-" ? null : t)),
            On = s => s.WriteText(Cards, All_, Booster.WithOption(s.ReadText(Cards, All_), option, "1")), Off = s => s.WriteText(Cards, All_, Booster.WithOption(s.ReadText(Cards, All_), option, "0")),
        };
        static int[] Numbers(string t, int n) { var v = t.Split(',').Select(x => int.TryParse(x, out int k) ? k : 0).ToArray(); return v.Length == n ? v : null; }

        public static readonly Tweak[] All =
        {
            new Tweak
            {
                Id = "g.pointer", Group = Mouse, Title = "Pointer speed in the middle", Desc = "At any other speed Windows skips or doubles steps of the mouse. It changes how the desktop feels, and games that don't read the mouse directly.",
                Get = s => s.PointerSpeed == 10, Save = s => s.PointerSpeed.ToString(), Restore = (s, t) => { if (int.TryParse(t, out int v) && v >= 1 && v <= 20) s.PointerSpeed = v; }, On = s => s.PointerSpeed = 10, Off = s => { },
            },
            new Tweak
            {
                Id = "g.ask", Group = Keys, Recommended = true, Title = "No questions about Sticky Keys", Desc = "Pressing Shift five times or holding it no longer opens a window over your game. Sticky Keys itself still works from Windows' settings.",
                Get = s => s.AskKeys.All(v => v == 0), Save = s => string.Join(",", s.AskKeys), Restore = (s, t) => { var v = Numbers(t, 3); if (v != null) s.AskKeys = v; }, On = s => s.AskKeys = new[] { 0, 0, 0 }, Off = s => s.AskKeys = new[] { 1, 1, 1 },
            },
            new Tweak
            {
                Id = "g.repeat", Group = Keys, Title = "Held keys repeat sooner", Desc = "The shortest wait and the fastest repeat. You notice it in chats and menus, not in how a game plays.",
                Get = s => { var k = s.KeyRepeat; return k[0] == 0 && k[1] == 31; }, Save = s => string.Join(",", s.KeyRepeat), Restore = (s, t) => { var v = Numbers(t, 2); if (v != null) s.KeyRepeat = v; }, On = s => s.KeyRepeat = new[] { 0, 31 }, Off = s => s.KeyRepeat = new[] { 1, 31 },
            },
            Booster.Grouped(Sound, Booster.FromRegistry("g.ducking", "The game stays loud in a call", "Windows turns everything else down by 80% when it thinks you're on a call. This stops that.", true, null,
                new Booster.Reg { Key = @"Software\Microsoft\Multimedia\Audio", Name = "UserDuckingPreference", On = 3, Default = 1 })),
            Card("g.vrr", "G-Sync and FreeSync in more games", "Windows switches variable refresh rate on for games that don't ask for it themselves. Only does something on a screen that has it.", true, 18362, "VRROptimizeEnable"),
            Card("g.autohdr", "Auto HDR", "Brighter highlights in games made without HDR. Needs an HDR screen with HDR switched on, and it's a matter of taste.", false, 22000, "AutoHDREnable"),
            new Tweak
            {
                Id = "g.usb", Group = Usb, Recommended = true, Title = "USB gear never sleeps", Desc = "Windows can switch off USB devices to save power, and they need a moment to wake up. This keeps them awake while the PC is plugged in.",
                There = s => s.UsbSleep >= 0, Get = s => s.UsbSleep == 0, Save = s => s.UsbSleep.ToString(), Restore = (s, t) => { if (int.TryParse(t, out int v)) s.UsbSleep = v == 0 ? 0 : 1; }, On = s => s.UsbSleep = 0, Off = s => s.UsbSleep = 1,
            },
        };
    }

    /// <summary>What's known about brands, programs and names. Nothing here touches a device or another program's settings.</summary>
    public static class GearList
    {
        static GearSoft P(string name, string brand, string tip, string programs) => new GearSoft { Name = name, Brand = brand, Tip = tip, Programs = programs.Split('|') };
        static GearSoft With(GearSoft p, bool lights = false, bool records = false, bool boosts = false, bool remaps = false, bool memory = false) { p.Lights = lights; p.Records = records; p.Boosts = boosts; p.Remaps = remaps; p.Memory = memory; return p; }

        public static readonly GearSoft[] Programs =
        {
            With(P("Razer Synapse", "Razer", "Mouse, Performance: set the polling rate to 1000 or more. If your mouse has on-board memory, save the profile there.", "RazerAppEngine|Razer Synapse|Razer Synapse 3|Razer Synapse Service|Razer Synapse Service Process|Razer Central"), lights: true, memory: true),
            With(P("Razer Cortex", "Razer", "It changes Windows for games too. Let either Cortex or " + AppInfo.Name + " do that, not both.", "RazerCortex|CortexLauncherService|Razer Cortex"), boosts: true),
            With(P("Logitech G HUB", "Logitech", "Mouse, Sensitivity: set the report rate to 1000 or more. On-board memory mode keeps it in the mouse.", "lghub|lghub_agent|lghub_updater|lghub_system_tray"), lights: true, memory: true),
            P("Logitech Options+", "Logitech", "For office mice and keyboards. It has no report rate to set.", "logioptionsplus_agent|logioptionsplus|LogiOptions"),
            With(P("SteelSeries GG", "SteelSeries", "Engine, your mouse: set the polling rate to 1000 or more. Switch Moments off if you save clips here.", "SteelSeriesGG|SteelSeriesGGClient|SteelSeriesEngine|SteelSeriesSonar|SteelSeriesPrism|SteelSeriesMoments"), lights: true, records: true),
            With(P("Corsair iCUE", "Corsair", "Mouse, Device settings: set the polling rate to 1000 or more. Most Corsair gear can keep a profile in the device.", "iCUE|Corsair.Service|CorsairGamingAudioCfgService|iCUEDevicePluginHost|QmlRenderer"), lights: true, memory: true),
            With(P("HyperX NGENUITY", "HyperX", "Mouse, Performance: set the polling rate to 1000 or more, then save it to the mouse.", "NGenuity2|NGENUITY|HyperXNgenuity"), lights: true, memory: true),
            With(P("ASUS Armoury Crate", "ASUS", "Runs several helpers in the background. Its lights part can be left out when you install it.", "ArmouryCrate|ArmouryCrate.Service|ArmouryCrate.UserSessionHelper|ArmourySocketServer|ArmouryHtmlDebugServer|LightingService|AuraWallpaperService"), lights: true),
            With(P("MSI Center", "MSI", "Switch off the parts you don't use under Features.", "MSI Center|MSI.CentralServer|MSI.TerminalServer|MSI_Central_Service|DCv2"), lights: true),
            With(P("NZXT CAM", "NZXT", "Its overlay and " + AppInfo.Name + "'s stats show the same thing. One is enough.", "NZXT CAM|cam_helper"), lights: true),
            With(P("Glorious Core", "Glorious", "Set the polling rate to 1000 or more. It's kept in the mouse.", "Glorious Core|GloriousCore"), lights: true, memory: true),
            With(P("Wootility", "Wooting", "Settings are kept in the keyboard, so this only has to be open while you change something.", "Wootility|wootility-lekker"), memory: true),
            With(P("ROCCAT Swarm", "ROCCAT", "Set the polling rate to 1000. It's kept in the mouse.", "ROCCAT_Swarm|ROCCAT_Swarm_Monitor|Swarm|Turtle Beach Swarm II"), lights: true, memory: true),
            With(P("SignalRGB", "", "Can run every brand's lights, so the others don't have to.", "SignalRgb|SignalRgbLauncher"), lights: true),
            With(P("OpenRGB", "", "Can run many brands' lights, so the others don't have to.", "OpenRGB"), lights: true),
            With(P("DS4Windows", "Sony", "Turn on Hide DS4 Controller, or games see two controllers. In Steam, leave one of the two in charge: this or Steam Input.", "DS4Windows"), remaps: true),
            With(P("reWASD", "", "Turns buttons into other buttons.", "reWASD|reWASDEngine|reWASDService|reWASDTray"), remaps: true),
            With(P("NVIDIA overlay", "NVIDIA", "Switch Instant Replay off if you save clips here, so the game isn't recorded twice.", "NVIDIA Overlay|NVIDIA Share|nvsphelper64"), records: true),
            With(P("AMD Software", "AMD", "Switch Instant Replay off if you save clips here, so the game isn't recorded twice.", "RadeonSoftware|AMDRSServ|AMDRSSrcExt"), records: true),
            With(P("Overwolf", "", "Its apps draw over games and some record. Close the ones you don't use.", "Overwolf|OverwolfHelper|OverwolfHelper64|OverwolfBrowser|Outplayed"), records: true),
            With(P("Medal", "", "Records in the background. One clip program at a time is enough.", "Medal|MedalEncoder"), records: true),
            P("MSI Afterburner", "MSI", "If its on-screen numbers are on too, switch one of the two off.", "MSIAfterburner|RTSS"),
            P("Nahimic", "", "Changes the sound inside games. If a game or overlay crashes, try it without this.", "NahimicService|Nahimic3|nahimicNotifSys|NahimicSvc32|NahimicSvc64"),
            P("Voicemeeter", "", "Adds a little delay to everything it carries. Keep its buffer small, and pick the real headset as output A1.", "voicemeeter|voicemeeterpro|voicemeeter8|voicemeeter8x64|voicemeeterpro_x64|voicemeeter_x64"),
            P("Elgato Stream Deck", "Elgato", "", "StreamDeck"),
        };
        public static GearSoft Of(string program) { program = GameWatch.CleanName(program ?? ""); return program.Length == 0 ? null : Programs.FirstOrDefault(p => p.Programs.Any(x => string.Equals(x, program, StringComparison.OrdinalIgnoreCase))); }

        static readonly Dictionary<int, string> Brands = new Dictionary<int, string>
        {
            { 0x046D, "Logitech" }, { 0x1532, "Razer" }, { 0x1038, "SteelSeries" }, { 0x1B1C, "Corsair" }, { 0x0951, "HyperX" }, { 0x03F0, "HyperX" }, { 0x0B05, "ASUS" }, { 0x31E3, "Wooting" }, { 0x258A, "Glorious" }, { 0x1E7D, "ROCCAT" }, { 0x10F5, "Turtle Beach" }, { 0x045E, "Microsoft" }, { 0x054C, "Sony" }, { 0x057E, "Nintendo" }, { 0x2DC8, "8BitDo" }, { 0x3434, "Keychron" }, { 0x04D9, "Holtek" }, { 0x05AC, "Apple" },
            { 0x1462, "MSI" }, { 0x0DB0, "MSI" }, { 0x1044, "Gigabyte" }, { 0x2516, "Cooler Master" }, { 0x361D, "Finalmouse" }, { 0x3710, "Pulsar" }, { 0x373E, "Lamzu" }, { 0x3367, "Endgame Gear" }, { 0x0E6F, "PDP" }, { 0x24C6, "PowerA" }, { 0x20D6, "PowerA" }, { 0x3285, "Nacon" }, { 0x2E95, "SCUF" }, { 0x17EF, "Lenovo" }, { 0x413C, "Dell" }, { 0x056E, "Elecom" }, { 0x044F, "Thrustmaster" },
        };
        public static string BrandOf(int maker) => Brands.TryGetValue(maker, out var b) ? b : "";

        /// <summary>The maker's and product's number in a Windows device name. False for devices without one.</summary>
        public static bool Numbers(string device, out int maker, out int product)
        {
            maker = product = 0; var m = System.Text.RegularExpressions.Regex.Match(device ?? "", @"VID[_&]([0-9A-F]{4,8})[&_]PID[_&]([0-9A-F]{4})", System.Text.RegularExpressions.RegexOptions.IgnoreCase); if (!m.Success) return false;
            string v = m.Groups[1].Value; maker = Convert.ToInt32(v.Substring(v.Length - 4), 16); product = Convert.ToInt32(m.Groups[2].Value, 16); return true;
        }
        static readonly string[] Air = { "receiver", "wireless", "lightspeed", "hyperspeed", "slipstream", "dongle", "2.4g", "unifying", "bolt" };
        public static GearLink LinkOf(string device, string product)
        {
            string d = (device ?? "").ToUpperInvariant(), p = (product ?? "").ToLowerInvariant(); if (d.Contains("BTHENUM") || d.Contains("BTHLE") || d.Contains("{00001812-") || d.Contains("{00001124-") || d.Contains("_DEV_VID&")) return GearLink.Bluetooth;
            return Air.Any(p.Contains) ? GearLink.Receiver : d.Contains("VID_") ? GearLink.Cable : GearLink.Unknown;
        }

        public sealed class Raw { public string Device = "", Product = "", Maker = ""; public bool Mouse; /// <summary>How many keys it says it has.</summary>
            public int Keys; }

        /// <summary>
        /// Windows lists every mouse and keyboard several times, and gaming mice also say they're keyboards. This makes one
        /// entry of each, and decides what it is.
        /// </summary>
        public static List<GearThing> Sort(IEnumerable<Raw> raw)
        {
            var l = new List<GearThing>();
            foreach (var g in raw.Where(r => Numbers(r.Device, out _, out _)).GroupBy(r => { Numbers(r.Device, out int v, out int p); return v.ToString("X4") + ":" + p.ToString("X4"); }))
            {
                Numbers(g.First().Device, out int maker, out _); string product = g.Select(r => (r.Product ?? "").Trim()).OrderByDescending(x => x.Length).First(), brand = BrandOf(maker), low = product.ToLowerInvariant(); if (brand.Length == 0) brand = g.Select(r => (r.Maker ?? "").Trim()).FirstOrDefault(x => x.Length > 1 && x.Length < 24) ?? "";
                if (low.Contains("controller") || low.Contains("gamepad")) continue; bool mouse = g.Any(r => r.Mouse), keys = g.Any(r => r.Keys >= 60), saysMouse = low.Contains("mouse") || low.Contains("mice"), saysKeys = low.Contains("keyboard") || low.Contains("kbd"); var link = g.Select(r => LinkOf(r.Device, product)).Max();
                if (mouse && keys && !saysMouse && !saysKeys && link != GearLink.Receiver) keys = false; if (saysMouse && !saysKeys) keys = false; if (saysKeys && !saysMouse) mouse = false; if (!mouse && !keys && !saysKeys) continue; // a headset's volume buttons, for example
                string name = product.Length > 0 ? product : brand.Length > 0 ? brand + (mouse ? " mouse" : " keyboard") : mouse ? "Mouse" : "Keyboard"; if (brand.Length > 0 && name.IndexOf(brand, StringComparison.OrdinalIgnoreCase) < 0) name = brand + " " + name;
                if (mouse) l.Add(new GearThing { Id = g.Key, Kind = GearKind.Mouse, Name = name, Brand = brand, Link = link }); if (keys || saysKeys) l.Add(new GearThing { Id = g.Key, Kind = GearKind.Keyboard, Name = name, Brand = brand, Link = link });
            }
            return l;
        }

        /// <summary>The usual speed closest to a measured one, or 0 when it was moved too little to tell.</summary>
        public static int Speed(double measured) { if (measured < 90) return 0; int best = 0; double off = double.MaxValue; foreach (int s in new[] { 125, 250, 500, 1000, 2000, 4000, 8000 }) { double d = Math.Abs(Math.Log(measured / s)); if (d < off) { off = d; best = s; } } return best; }
    }

    /// <summary>Everything the Gear page looked at.</summary>
    public sealed class GearFacts
    {
        public List<GearThing> Things = new List<GearThing>(); public List<GearProgram> Programs = new List<GearProgram>(); public List<DisplayRate> Screens = new List<DisplayRate>();
        /// <summary>The game's sound goes through the headset's phone mode.</summary>
        public bool PhoneSound; public bool ClipsOn;
    }

    public enum GearFix { None, Boost, Sound, Test, Controller, Program }
    public sealed class GearNote { public string Id, Title, Text, Button = ""; public int Level; public GearFix Fix; public GearProgram Program; }

    /// <summary>Turns what was found into advice, worst first.</summary>
    public static class GearAdvice
    {
        public static List<GearNote> Look(GearFacts f, GearSettings s)
        {
            var l = new List<GearNote>(); void Add(string id, int level, string title, string text, string button = "", GearFix fix = GearFix.None, GearProgram p = null) => l.Add(new GearNote { Id = id, Level = level, Title = title, Text = text, Button = button, Fix = fix, Program = p });
            string By(GearThing t) { var p = f.Programs.FirstOrDefault(x => x.Soft.Brand.Length > 0 && x.Soft.Brand == t.Brand && !x.Soft.Boosts && !x.Soft.Records || x.Soft.Brand == t.Brand && x.Soft.Memory); return p != null ? p.Soft.Name : t.Brand.Length > 0 ? t.Brand + "'s own program" : "the program from its maker"; }

            foreach (var d in f.Screens.Where(x => x.CanGoFaster)) Add("hz" + d.Device, 2, "Your screen can go faster", "It shows " + d.Hz + " pictures a second and can do " + d.MaxHz + ".", "Fix it", GearFix.Boost);
            if (f.PhoneSound) Add("phone", 2, "Your headset is in phone mode", "Bluetooth headsets drop to phone quality while their microphone is on. Use another microphone, and pick the headset's Stereo entry for sound.", "Sound", GearFix.Sound);
            foreach (var m in f.Things.Where(t => t.Kind == GearKind.Mouse))
            {
                if (s.Doubles.TryGetValue("m" + m.Id, out int dbl) && dbl > 1) Add("double" + m.Id, 2, m.Name + " clicks twice", "In the test one press counted as two, " + dbl + " times. That's a worn switch. Many makers replace it within the warranty.", "Test again", GearFix.Test);
                if (m.Link == GearLink.Bluetooth) Add("bt" + m.Id, 1, m.Name + " is on Bluetooth", "That reports about 125 times a second or less. Its USB receiver or a cable is much quicker, if it came with one.");
                else if (s.Rates.TryGetValue(m.Id, out int r) && r > 0) { if (r < 1000) Add("rate" + m.Id, 1, m.Name + " reports " + r + " times a second", "Set the polling rate to 1000 in " + By(m) + ". Your aim then follows your hand with less delay.", "Test again", GearFix.Test); else Add("rate" + m.Id, 0, m.Name, "Reports " + r + " times a second."); }
                else Add("rate" + m.Id, 1, "How fast is your " + (m.Name == "Mouse" ? "mouse" : m.Name) + "?", "Move it in circles for a few seconds to see how often it reports.", "Test", GearFix.Test);
            }
            foreach (var k in f.Things.Where(t => t.Kind == GearKind.Keyboard))
            {
                if (s.Doubles.TryGetValue("k" + k.Id, out int dbl) && dbl > 1) Add("kdouble" + k.Id, 2, k.Name + " types twice", "In the test keys counted double, " + dbl + " times. Clean under the key first; after that it's the switch.", "Test again", GearFix.Test);
                if (k.Link == GearLink.Bluetooth) Add("kbt" + k.Id, 1, k.Name + " is on Bluetooth", "Fine for typing. For games a cable or its USB receiver is quicker.");
            }
            foreach (var p in f.Things.Where(t => t.Kind == GearKind.Pad && t.Link == GearLink.Bluetooth)) Add("pad" + p.Id, 1, p.Name + " is on Bluetooth", "It works, but a cable reacts a little faster and never runs out.", "Controller", GearFix.Controller);

            var on = f.Programs.Where(p => p.Running).ToList(); string Names(IEnumerable<GearProgram> x) => string.Join(", ", x.Select(p => p.Soft.Name));
            var lights = on.Where(p => p.Soft.Lights).ToList(); if (lights.Count > 1) Add("lights", 1, lights.Count + " programs run your lights", Names(lights) + ". Each asks the hardware over and over, and they can fight. Keep the ones you need, or let SignalRGB or Windows' Dynamic Lighting do all of them.");
            var rec = on.Where(p => p.Soft.Records).ToList(); if (rec.Count + (f.ClipsOn ? 1 : 0) > 1) Add("rec", 1, "Your game may be recorded twice", Names(rec) + (f.ClipsOn ? " and " + AppInfo.Name + "'s clips" : "") + " can all record in the background. Pick one and switch it off in the others.");
            foreach (var b in on.Where(p => p.Soft.Boosts)) Add("boost", 1, "Two programs change Windows for games", b.Soft.Name + " and " + AppInfo.Name + " can undo each other's work. Use one of them for that.");
            foreach (var r in on.Where(p => p.Soft.Remaps)) Add("remap" + r.Soft.Name, 1, r.Soft.Name + " is running", (r.Soft.Name == "DS4Windows" ? "" : "It turns buttons into other buttons. ") + "Some games with anti-cheat don't allow programs like this, so check the rules of yours. " + r.Soft.Tip);
            long all = on.Sum(p => p.Bytes); if (all > 700L << 20) Add("memory", 1, "Your gear's programs use " + TempFiles.Size(all), "Close the ones you only need to change a setting. Gear with its own memory keeps working the same.");
            var st = f.Programs.Where(p => p.Starts != null && p.Starts.On && p.Soft.Memory).ToList(); if (st.Count > 1) Add("start", 1, st.Count + " of them start with Windows", Names(st) + ". If your settings are saved on the device, they don't have to.");
            return l.OrderByDescending(x => x.Level).ToList();
        }
    }

    // ================================================================== measuring

    /// <summary>Works out how often a mouse reports from the moments its reports came in.</summary>
    public sealed class RateMeter
    {
        const double Bin = .1; double from = -1; int n; long at = -1; readonly List<int> full = new List<int>(); int before; public int Now { get; private set; }
        public int Bins => full.Count;
        /// <summary>One report with movement in it, at this time in seconds.</summary>
        public void Add(double t)
        {
            if (from < 0) { from = t; at = 0; n = 1; return; } long bin = (long)((t - from) / Bin); if (bin == at) { n++; return; }
            if (bin == at + 1) { if (before >= 5 && n >= 5) { full.Add(n); Now = (int)Math.Round(n / Bin); if (full.Count > 100) full.RemoveAt(0); } before = n; } else before = 0; // a pause: the bins around it aren't full
            at = bin; n = 1;
        }
        /// <summary>Reports a second while it kept moving fast enough. A late batch now and then doesn't count.</summary>
        public double Rate { get { if (full.Count < 4) return 0; var s = full.OrderBy(x => x).ToList(); return s[(int)(s.Count * .8)] / Bin; } }
        public void Clear() { from = -1; n = before = 0; full.Clear(); Now = 0; }
    }

    /// <summary>Finds switches that press twice by themselves: nobody lets go and presses again this quickly.</summary>
    public sealed class SwitchMeter
    {
        public const double Quick = .03; readonly Dictionary<int, double> up = new Dictionary<int, double>(); public readonly HashSet<int> Held = new HashSet<int>(), Seen = new HashSet<int>(); public readonly Dictionary<int, int> Doubles = new Dictionary<int, int>(); public int Most, Presses;
        public void Down(int key, double t) { if (!Held.Add(key)) return; Presses++; Seen.Add(key); Most = Math.Max(Most, Held.Count); if (up.TryGetValue(key, out double u) && t - u < Quick) { Doubles.TryGetValue(key, out int n); Doubles[key] = n + 1; } }
        public void Up(int key, double t) { Held.Remove(key); up[key] = t; }
        public int Total => Doubles.Values.Sum();
        public void Clear() { up.Clear(); Held.Clear(); Seen.Clear(); Doubles.Clear(); Most = Presses = 0; }
    }

    /// <summary>A worn scroll wheel jumps back a step while you turn it one way.</summary>
    public sealed class WheelMeter
    {
        int dir, same; double last = -9; public int Steps, Jumps;
        public void Turn(int d, double t) { d = Math.Sign(d); if (d == 0) return; Steps++; if (t - last > .25) { dir = d; same = 1; } else if (d == dir) { same++; if (pending) { pending = false; Jumps++; } } else if (same >= 3 && !pending) pending = true; else { dir = d; same = 1; pending = false; } last = t; }
        bool pending; public void Clear() { dir = same = Steps = Jumps = 0; last = -9; pending = false; }
    }
}
