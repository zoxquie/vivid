using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace Vivid
{
    public sealed class TranslateSettings
    {
        public string To { get; set; } = "en";
        /// <summary>The language it's written in, or "" to work it out.</summary>
        public string From { get; set; } = "";
        /// <summary>How long the answer stays when you repeat the last spot.</summary>
        public int Seconds { get; set; } = 8;
        /// <summary>The spot you picked last, on the whole desktop: x, y, width, height.</summary>
        public int[] Spot { get; set; } = new int[0];
        /// <summary>You've read that the text goes to a website.</summary>
        public bool Used { get; set; }
        public void Sanitize() { if (Tongue.Of(To) == null) To = "en"; if (From == null || From.Length > 0 && Tongue.Of(From) == null) From = ""; Seconds = Math.Max(3, Math.Min(30, Seconds)); if (Spot == null || Spot.Length != 4 || Spot[2] < 8 || Spot[3] < 8 || Spot[2] > 20000 || Spot[3] > 20000) Spot = new int[0]; }
    }

    /// <summary>A language: its code, its name, and the code Windows' text reader goes by.</summary>
    public sealed class Tongue
    {
        public string Code, Name, Reader; Tongue(string c, string n, string r) { Code = c; Name = n; Reader = r; }
        public static readonly Tongue[] All =
        {
            new Tongue("ar", "Arabic", "ar-SA"), new Tongue("bg", "Bulgarian", "bg-BG"), new Tongue("zh-CN", "Chinese, simplified", "zh-CN"), new Tongue("zh-TW", "Chinese, traditional", "zh-TW"), new Tongue("hr", "Croatian", "hr-HR"), new Tongue("cs", "Czech", "cs-CZ"), new Tongue("da", "Danish", "da-DK"), new Tongue("nl", "Dutch", "nl-NL"),
            new Tongue("en", "English", "en-US"), new Tongue("fi", "Finnish", "fi-FI"), new Tongue("fr", "French", "fr-FR"), new Tongue("de", "German", "de-DE"), new Tongue("el", "Greek", "el-GR"), new Tongue("hu", "Hungarian", "hu-HU"), new Tongue("it", "Italian", "it-IT"), new Tongue("ja", "Japanese", "ja-JP"), new Tongue("ko", "Korean", "ko-KR"),
            new Tongue("no", "Norwegian", "nb-NO"), new Tongue("pl", "Polish", "pl-PL"), new Tongue("pt", "Portuguese", "pt-BR"), new Tongue("ro", "Romanian", "ro-RO"), new Tongue("ru", "Russian", "ru-RU"), new Tongue("sk", "Slovak", "sk-SK"), new Tongue("sl", "Slovenian", "sl-SI"), new Tongue("es", "Spanish", "es-ES"), new Tongue("sv", "Swedish", "sv-SE"), new Tongue("tr", "Turkish", "tr-TR"),
            new Tongue("uk", "Ukrainian", null), new Tongue("vi", "Vietnamese", null), new Tongue("id", "Indonesian", null), new Tongue("th", "Thai", null), new Tongue("hi", "Hindi", null),
        };
        public static Tongue Of(string code) => All.FirstOrDefault(t => t.Code == code);
        public static string NameOf(string code) => Of(code)?.Name ?? "Unknown";
        /// <summary>"ru-RU" and "ru" are the same reader.</summary>
        public static bool Reads(string tag, Tongue t) => t.Reader != null && (t.Code.StartsWith("zh", StringComparison.Ordinal) ? tag.StartsWith("zh", StringComparison.OrdinalIgnoreCase) && (Regex.IsMatch(tag, "TW|HK|Hant", RegexOptions.IgnoreCase) == (t.Code == "zh-TW")) : tag.Split('-')[0].Equals(t.Reader.Split('-')[0], StringComparison.OrdinalIgnoreCase));

        // ---------------- which language is this? ----------------

        // words that hardly turn up in the others
        static readonly Dictionary<string, HashSet<string>> Common = new Dictionary<string, string>
        {
            { "en", "the and you is are to of what this that have not with for your my we they it where who how can will need go don't im i'm" }, { "es", "el los las que de una por para con está esta pero como más hay tienes donde quien gracias hola voy yo tú vamos aquí muy eres soy ahora" }, { "fr", "le les des est une que pas pour dans vous nous avec je tu il sur mais où qui merci bonjour suis c'est j'ai ça très tout" }, { "de", "der die das und ist nicht ich du wir ein eine mit für auf wo wer wie hast habe kein sind auch jetzt hier danke bitte noch" },
            { "pt", "os um uma não que para com você está mas como onde quem obrigado eu ele aqui tem muito isso vamos agora são também" }, { "it", "il gli che di una per con non sono sei dove chi grazie ciao io come più anche questo della qui hai ho andiamo adesso" }, { "nl", "het een en niet ik je jij wij van voor met waar wie hoe bedankt hier ook maar heb hebben zijn deze dat nu gaan" }, { "pl", "nie jest się na że do to jak gdzie kto dziękuję ja ty tak co jestem mam tutaj idę dla ale czy" },
            { "tr", "bir ve bu için ne var yok ben sen evet hayır nerede kim çok teşekkürler değil mi burada gel şimdi ama" }, { "sv", "och är inte jag du vi en ett att det som för med var vem tack här på har nu men" }, { "da", "og er ikke jeg du vi en et at det som for med hvor hvem tak her på har nu men hvad" }, { "no", "og er ikke jeg du vi en et å det som for med hvor hvem takk her på har nå men hva" }, { "fi", "ja on ei minä sinä me se että mutta missä kuka kiitos täällä olen nyt tämä hän mitä" },
            { "cs", "je se na že to jak kde kdo děkuji já ty ano co jsem mám tady ale není už prosím" }, { "ro", "și este nu eu tu noi un o pe cu unde cine mulțumesc aici sunt dar ce acum am foarte" }, { "hu", "és nem a az egy hogy van én te mi hol ki köszönöm itt vagyok igen most de meg" }, { "id", "yang dan di ini itu tidak saya kamu kita dengan untuk ada dimana siapa terima kasih aku apa sudah bisa" }, { "vi", "là và không tôi bạn có của một cho với ở đâu ai cảm ơn này được đang anh em" },
        }.ToDictionary(p => p.Key, p => new HashSet<string>(p.Value.Split(' '), StringComparer.OrdinalIgnoreCase));

        static readonly (string code, string letters)[] Marks = { ("de", "ß"), ("es", "ñ¿¡"), ("pt", "ãõ"), ("pl", "łąęśżźćń"), ("cs", "řěůšžč"), ("tr", "ğış"), ("ro", "țșă"), ("hu", "őű"), ("vi", "ơưđạảấầẩậắằặẹẻếềểệịọỏốồổộớờởợụủứừửựỳ"), ("sv", "åäö"), ("fi", "äö"), ("da", "æøå"), ("no", "æøå"), ("fr", "çèêœù"), ("it", "òìù"), ("de", "äöü") };
        static int Count(string t, int a, int b) => t.Count(c => c >= a && c <= b);

        /// <summary>The language of a text, or "" when it can't be told.</summary>
        public static string Guess(string text)
        {
            text = text ?? ""; int letters = Math.Max(1, text.Count(char.IsLetter)); bool Lots(int n) => n * 3 >= letters && n > 0;
            if (Count(text, 0x3040, 0x30FF) * 12 >= letters && Count(text, 0x3040, 0x30FF) > 0) return "ja"; if (Lots(Count(text, 0xAC00, 0xD7AF))) return "ko"; if (Lots(Count(text, 0x4E00, 0x9FFF))) return "這們個來國說時會對沒過還裡開關門見問無"
                .Count(c => text.IndexOf(c) >= 0) > "这们个来国说时会对没过还里开关门见问无".Count(c => text.IndexOf(c) >= 0) ? "zh-TW" : "zh-CN";
            if (Lots(Count(text, 0x400, 0x4FF))) return text.Any(c => "іїєґІЇЄҐ".IndexOf(c) >= 0) ? "uk" : text.Any(c => "ыэёЫЭЁ".IndexOf(c) >= 0) || !Regex.IsMatch(text, @"\b(съм|това|не е|къде|ще|той)\b", RegexOptions.IgnoreCase) ? "ru" : "bg";
            if (Lots(Count(text, 0x600, 0x6FF))) return "ar"; if (Lots(Count(text, 0x370, 0x3FF))) return "el"; if (Lots(Count(text, 0xE00, 0xE7F))) return "th"; if (Lots(Count(text, 0x900, 0x97F))) return "hi";
            var words = Regex.Matches(text.ToLowerInvariant(), @"[\p{L}'’]+").Cast<Match>().Select(m => m.Value.Replace('’', '\'')).ToList(); if (words.Count == 0) return "";
            string best = ""; double top = 0, second = 0; foreach (var p in Common) { double s = words.Count(p.Value.Contains) + Marks.Where(m => m.code == p.Key).Sum(m => Math.Min(2, text.ToLowerInvariant().Count(c => m.letters.IndexOf(c) >= 0)) * .8); if (s > top) { second = top; top = s; best = p.Key; } else if (s > second) second = s; }
            return top >= 1 && top > second ? best : "";
        }

        /// <summary>How much a reader's result looks like its own language. The highest one read it right.</summary>
        public static double Fits(string text, string tag)
        {
            text = text ?? ""; int letters = text.Count(char.IsLetter); if (letters == 0) return 0; string l = tag.Split('-')[0].ToLowerInvariant(); int own; switch (l) { case "ja": case "zh": own = Count(text, 0x4E00, 0x9FFF) + Count(text, 0x3040, 0x30FF); break; case "ko": own = Count(text, 0xAC00, 0xD7AF); break; case "ru": case "bg": case "uk": own = Count(text, 0x400, 0x4FF); break; case "ar": own = Count(text, 0x600, 0x6FF); break; case "el": own = Count(text, 0x370, 0x3FF); break; default: own = -1; break; }
            var words = Regex.Matches(text.ToLowerInvariant(), @"[\p{L}']+").Cast<Match>().Select(m => m.Value).ToList(); double hits = words.Count == 0 ? 0 : words.Count(w => Common.Values.Any(c => c.Contains(w))) / (double)words.Count;
            if (own < 0) { string g = Guess(text); return .35 + hits + (g.Length > 0 && g == l ? .1 : 0); } // Latin letters: only words can tell
            double share = own / (double)letters; if (l == "ja" && Count(text, 0x3040, 0x30FF) > 0) share += .15; if ((l == "ru" || l == "bg") && share > .5) share = share * .6 + Math.Min(.4, words.Count(w => w.Length > 2 && w.Any(c => "аеиоуыэюя".IndexOf(c) >= 0)) / (double)Math.Max(1, words.Count) * .4); return share < .3 ? 0 : share;
        }
    }

    /// <summary>Reads text in a picture with the reader that's part of Windows. It happens on this PC. Call from a background thread.</summary>
    public static unsafe class TextReader_
    {
        static readonly Guid Engines = new Guid("5bffa85a-3384-3540-9940-699120d428a8"), Bitmaps = new Guid("df0385db-672f-4a9d-806e-c2442f343e86"), Buffers = new Guid("320b7e22-3cb0-4cdf-8663-1d28910065eb"), Langs = new Guid("9b0252ac-0c27-44f8-b792-9793fb66c63e");
        static IntPtr At(IntPtr list, int i) { IntPtr r = IntPtr.Zero; WinRt.Check(((delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr*, int>)WinRt.Fn(list, 6))(list, (uint)i, &r), "item"); return r; }

        /// <summary>"en-US", "ru": the languages Windows can read on this PC. Null when it has no reader at all.</summary>
        public static List<string> Languages()
        {
            IntPtr f = IntPtr.Zero, l = IntPtr.Zero; try { WinRt.Start(); f = WinRt.Factory("Windows.Media.Ocr.OcrEngine", Engines); l = WinRt.Get(f, 7); var r = new List<string>(); int n = WinRt.GetInt(l, 7); for (int i = 0; i < n; i++) { var x = At(l, i); try { r.Add(WinRt.GetText(x, 6)); } finally { WinRt.Free(ref x); } } return r; }
            catch (Exception ex) { Program.Log(ex, quiet: true); return null; } finally { WinRt.Free(ref l); WinRt.Free(ref f); }
        }

        /// <summary>The lines of text in the picture, top to bottom.</summary>
        public static List<string> Read(Bitmap picture, string tag)
        {
            IntPtr f = IntPtr.Zero, lf = IntPtr.Zero, lang = IntPtr.Zero, eng = IntPtr.Zero, bf = IntPtr.Zero, buf = IntPtr.Zero, sf = IntPtr.Zero, bmp = IntPtr.Zero, op = IntPtr.Zero, res = IntPtr.Zero, lines = IntPtr.Zero; var r = new List<string>();
            try
            {
                WinRt.Start(); f = WinRt.Factory("Windows.Media.Ocr.OcrEngine", Engines); lf = WinRt.Factory("Windows.Globalization.Language", Langs); lang = WinRt.CallText(lf, 6, tag); IntPtr e = IntPtr.Zero; WinRt.Check(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr*, int>)WinRt.Fn(f, 9))(f, lang, &e), "reader"); eng = e; if (eng == IntPtr.Zero) return r;
                int most = Math.Max(1000, WinRt.GetInt(f, 6)); using (var b = Ready(picture, most))
                {
                    var d = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb); var raw = new byte[b.Width * 4 * b.Height]; for (int y = 0; y < b.Height; y++) Marshal.Copy(d.Scan0 + y * d.Stride, raw, y * b.Width * 4, b.Width * 4); b.UnlockBits(d);
                    bf = WinRt.Factory("Windows.Security.Cryptography.CryptographicBuffer", Buffers); IntPtr o = IntPtr.Zero; fixed (byte* p = raw) WinRt.Check(((delegate* unmanaged[Stdcall]<IntPtr, uint, byte*, IntPtr*, int>)WinRt.Fn(bf, 9))(bf, (uint)raw.Length, p, &o), "buffer"); buf = o;
                    sf = WinRt.Factory("Windows.Graphics.Imaging.SoftwareBitmap", Bitmaps); IntPtr s = IntPtr.Zero; WinRt.Check(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int, int, int, IntPtr*, int>)WinRt.Fn(sf, 9))(sf, buf, 87 /* Bgra8 */, b.Width, b.Height, &s), "picture"); bmp = s;
                }
                IntPtr job = IntPtr.Zero; WinRt.Check(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr*, int>)WinRt.Fn(eng, 6))(eng, bmp, &job), "reading"); op = job; int w = WinRt.Wait(op, 8000); if (w != 0) throw new COMException("reading", w);
                res = WinRt.Get(op, 8); lines = WinRt.Get(res, 6); int n = WinRt.GetInt(lines, 7); for (int i = 0; i < n; i++) { var x = At(lines, i); try { r.Add(WinRt.GetText(x, 7)); } finally { WinRt.Free(ref x); } } return r;
            }
            finally { WinRt.Free(ref lines); WinRt.Free(ref res); WinRt.Free(ref op); WinRt.Free(ref bmp); WinRt.Free(ref sf); WinRt.Free(ref buf); WinRt.Free(ref bf); WinRt.Free(ref eng); WinRt.Free(ref lang); WinRt.Free(ref lf); WinRt.Free(ref f); }
        }

        /// <summary>Small game text is read much better at twice its size, with a bit of room around it.</summary>
        public static Bitmap Ready(Bitmap p, int most)
        {
            double k = Math.Max(1, Math.Min(3, 1400.0 / Math.Max(p.Width, p.Height))); if (k < 1.3) k = p.Height < 900 ? 1.5 : 1; int pad = 16; k = Math.Min(k, (most - 2.0 * pad) / Math.Max(p.Width, p.Height)); int w = Math.Max(40, (int)(p.Width * k)), h = Math.Max(40, (int)(p.Height * k)); var b = new Bitmap(w + 2 * pad, h + 2 * pad, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(b)) { g.Clear(p.GetPixel(0, 0)); g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.Half; g.DrawImage(p, new Rectangle(pad, pad, w, h)); } return b;
        }

        /// <summary>Reads it with every reader that could fit and keeps the one that makes sense.</summary>
        public static (List<string> lines, string tag) Best(Bitmap b, IList<string> tags, string from)
        {
            var want = from.Length > 0 ? tags.Where(t => Tongue.Reads(t, Tongue.Of(from))).ToList() : tags.ToList(); if (want.Count == 0) want = tags.ToList(); (List<string>, string) best = (new List<string>(), ""); double top = -1;
            // one Latin reader is enough to begin with: they mostly read each other's letters
            foreach (var t in want.GroupBy(t => t.Split('-')[0].ToLowerInvariant()).Select(g => g.First()).Take(8)) { List<string> l; try { l = Read(b, t); } catch (Exception ex) { Program.Log(ex, quiet: true); continue; } double v = Tongue.Fits(string.Join(" ", l), t); if (v > top) { top = v; best = (l, t); } }
            return best;
        }
    }

    public sealed class Translated { public string Text = "", Result = "", From = "", To = "", Trouble = ""; public bool Ok => Result.Length > 0; public DateTime When = DateTime.Now; }

    /// <summary>Has text translated by MyMemory, a free service. Only the text you picked is sent, never a picture.</summary>
    public static class Translator
    {
        public const string Service = "MyMemory"; const int Piece = 480, Most = 1800;

        /// <summary>Puts lines that belong together back into sentences. Chat lines stay apart.</summary>
        public static string Join(IEnumerable<string> lines)
        {
            var r = new List<string>(); foreach (var raw in lines)
            {
                string l = Regex.Replace(raw ?? "", @"\s+", " ").Trim(); if (l.Length == 0) continue; l = Regex.Replace(l, @"(?<=[\u3040-\u30FF\u4E00-\u9FFF]) (?=[\u3040-\u30FF\u4E00-\u9FFF\u3000-\u303F\uFF00-\uFF0F])", ""); // the reader puts spaces between Japanese and Chinese letters
                if (r.Count > 0 && char.IsLower(l[0]) && !Regex.IsMatch(r[r.Count - 1], @"[.!?…:。！？]$")) r[r.Count - 1] = r[r.Count - 1].EndsWith("-", StringComparison.Ordinal) ? r[r.Count - 1].TrimEnd('-') + l : r[r.Count - 1] + " " + l; else r.Add(l);
            }
            return string.Join("\n", r);
        }

        /// <summary>The service takes 500 bytes at a time: cuts between lines, sentences or words.</summary>
        public static List<string> Pieces(string text)
        {
            var r = new List<string>(); foreach (var line in text.Split('\n'))
            {
                string rest = line; while (rest.Length > 0)
                {
                    int n = rest.Length; while (Encoding.UTF8.GetByteCount(rest.Substring(0, n)) > Piece) n = Math.Min(n - 1, (int)(n * .9)); if (n < rest.Length) { int cut = rest.LastIndexOfAny(new[] { '.', '!', '?', '。', '！', '？' }, n - 1); if (cut < n / 3) cut = rest.LastIndexOf(' ', n - 1); if (cut > n / 3) n = cut + 1; if (n < rest.Length && char.IsLowSurrogate(rest[n])) n--; }
                    string part = rest.Substring(0, n).Trim(); rest = rest.Substring(n); if (part.Length > 0) r.Add(part);
                }
            }
            return r;
        }

        public static string Url(string part, string from, string to) => "https://api.mymemory.translated.net/get?q=" + Uri.EscapeDataString(part) + "&langpair=" + Uri.EscapeDataString((from.Length > 0 ? from : "Autodetect") + "|" + to);
        /// <summary>The same text on a website that translates well, for when the free service has had enough.</summary>
        public static string Page(Translated t) => "https://translate.google.com/?sl=" + (t.From.Length > 0 ? Uri.EscapeDataString(t.From) : "auto") + "&tl=" + Uri.EscapeDataString(t.To) + "&text=" + Uri.EscapeDataString(t.Text.Length > 1500 ? t.Text.Substring(0, 1500) : t.Text) + "&op=translate";

        /// <summary>The answer in the reply, or why there is none.</summary>
        public static bool Answer(string json, out string text, out string trouble)
        {
            text = trouble = ""; Dictionary<string, object> d = null; try { d = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(json); } catch { } if (d == null) { trouble = "The translation service sent something odd."; return false; }
            string status = d.TryGetValue("responseStatus", out var s) ? Convert.ToString(s) : "", say = d.TryGetValue("responseDetails", out var e) ? e as string ?? "" : ""; string got = d.TryGetValue("responseData", out var r) && r is Dictionary<string, object> x && x.TryGetValue("translatedText", out var t) ? t as string ?? "" : "";
            if (status == "429" || Regex.IsMatch(got + say, "MYMEMORY WARNING|ALL AVAILABLE FREE", RegexOptions.IgnoreCase)) { trouble = "Today's free translations are used up. Open it in the browser instead."; return false; }
            if (status == "403" || Regex.IsMatch(got, "INVALID (SOURCE|TARGET) LANGUAGE|DISTINCT LANGUAGES", RegexOptions.IgnoreCase)) { trouble = "It isn't clear which language this is. Pick it under Written in."; return false; } if (status != "200" && status.Length > 0 || got.Trim().Length == 0) { trouble = "The translation service couldn't do this one."; return false; }
            text = WebUtility.HtmlDecode(got).Trim(); return true;
        }

        public static Func<string, string> Get = url =>
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; var q = (HttpWebRequest)WebRequest.Create(url); q.UserAgent = AppInfo.Name + "/" + AppInfo.Version; q.Timeout = q.ReadWriteTimeout = 9000;
            try { using (var a = q.GetResponse()) using (var r = new StreamReader(a.GetResponseStream(), Encoding.UTF8)) return r.ReadToEnd(); }
            catch (WebException ex) when (ex.Response is HttpWebResponse h && (int)h.StatusCode == 429) { return "{\"responseStatus\":429}"; }
            catch (WebException ex) when (ex.Response is HttpWebResponse h2) { using (var r = new StreamReader(h2.GetResponseStream(), Encoding.UTF8)) { string t = r.ReadToEnd(); return t.StartsWith("{", StringComparison.Ordinal) ? t : "{\"responseStatus\":500}"; } }
        };

        public static Translated Do(string text, string from, string to)
        {
            text = (text ?? "").Trim(); if (text.Length > Most) text = text.Substring(0, Most); string g = from.Length > 0 ? from : Tongue.Guess(text); var t = new Translated { Text = text, From = g, To = to }; if (text.Length == 0) { t.Trouble = "No text found there."; return t; }
            if (g == to) { t.Result = text; t.Trouble = "It's already in " + Tongue.NameOf(to) + "."; return t; }
            try { var all = new List<string>(); foreach (var p in Pieces(text)) { if (!Regex.IsMatch(p, @"\p{L}")) { all.Add(p); continue; } if (!Answer(Get(Url(p, g, to)), out string a, out string no)) { t.Trouble = no; return t; } all.Add(a); } t.Result = string.Join("\n", all); }
            catch (WebException) { t.Trouble = "No internet connection, or the translation service didn't answer."; } catch (IOException) { t.Trouble = "The connection broke off. Try again."; } return t;
        }
    }

    /// <summary>The panel with the answer: drawn once, shown by the picking screen, over the game or on the page.</summary>
    static class TranslateCard
    {
        public static Bitmap Draw(Translated t, float s, int wide, string foot)
        {
            float pad = 18 * s; string fam = Covers.Family; using (var big = new Font(fam, 17 * s, FontStyle.Regular, GraphicsUnit.Pixel)) using (var small = new Font(fam, 12.5f * s, FontStyle.Regular, GraphicsUnit.Pixel)) using (var tag = new Font(fam, 11 * s, FontStyle.Bold, GraphicsUnit.Pixel)) using (var sf = new StringFormat(StringFormat.GenericTypographic) { Trimming = StringTrimming.EllipsisWord })
            {
                string main = t.Ok ? t.Result : t.Trouble, under = t.Ok && t.Result != t.Text ? Short(t.Text, 260) : ""; SizeF a, b; using (var x = new Bitmap(1, 1)) using (var g = Graphics.FromImage(x)) { a = g.MeasureString(main, big, (int)(wide - 2 * pad), sf); b = under.Length > 0 ? g.MeasureString(under, small, (int)(wide - 2 * pad), sf) : SizeF.Empty; }
                float mainH = Math.Min(a.Height + 4, 520 * s), h = pad + 20 * s + mainH + (under.Length > 0 ? b.Height + 14 * s : 0) + (foot.Length > 0 ? 24 * s : 0) + pad * .8f; var r = new Bitmap(wide, (int)Math.Ceiling(h), PixelFormat.Format32bppPArgb);
                using (var g = Graphics.FromImage(r))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit; var box = new RectangleF(.5f, .5f, wide - 1, r.Height - 1); using (var p = Theme.Round(box, 16 * s)) { using (var br = new SolidBrush(Color.FromArgb(242, Theme.Mix(Theme.Bg, Color.Black, .15f)))) g.FillPath(br, p); using (var pn = new Pen(Theme.WithAlpha(Theme.Accent, 150), Math.Max(1, 1.2f * s))) g.DrawPath(pn, p); }
                    float y = pad * .8f; void T(string v, Font f, Color c, float hh) { using (var br = new SolidBrush(c)) g.DrawString(v, f, br, new RectangleF(pad, y, wide - 2 * pad, hh + 4), sf); }
                    T(t.From.Length > 0 ? (Tongue.NameOf(t.From) + "  →  " + Tongue.NameOf(t.To)).ToUpperInvariant() : t.Ok ? ("INTO " + Tongue.NameOf(t.To)).ToUpperInvariant() : "TRANSLATOR", tag, Theme.AccentLight, 16 * s); y += 22 * s; T(main, big, t.Ok ? Color.White : Theme.Amber, mainH); y += mainH; if (under.Length > 0) { y += 8 * s; T(under, small, Color.FromArgb(150, 255, 255, 255), b.Height); y += b.Height; } if (foot.Length > 0) { y += 10 * s; T(foot, small, Color.FromArgb(110, 255, 255, 255), 16 * s); }
                }
                return r;
            }
        }
        static string Short(string s, int n) => s.Length > n ? s.Substring(0, n).TrimEnd() + "…" : s;
    }

    /// <summary>Freezes the screen, lets you drag around text, and shows what it says.</summary>
    sealed class TranslateScreen : Form
    {
        readonly AppController ctl; readonly Bitmap shot, dim; readonly IntPtr before; readonly float s; Point from; Rectangle pick; bool drag, busy; Translated done; Bitmap card; Rectangle cardAt, copyAt, webAt; readonly System.Windows.Forms.Timer spin = new System.Windows.Forms.Timer { Interval = 60 };
        public static TranslateScreen Now;
        public TranslateScreen(AppController c, Screen on)
        {
            ctl = c; before = Native.IsWindows ? GetForegroundWindow() : IntPtr.Zero; var b = on.Bounds; s = Math.Max(1, b.Height / 1080f); FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.Manual; Bounds = b; ShowInTaskbar = false; TopMost = true; DoubleBuffered = true; KeyPreview = true; Cursor = Cursors.Cross; Text = AppInfo.Name + " translator";
            shot = new Bitmap(b.Width, b.Height, PixelFormat.Format32bppRgb); using (var g = Graphics.FromImage(shot)) g.CopyFromScreen(b.Location, Point.Empty, b.Size); dim = new Bitmap(shot); using (var g = Graphics.FromImage(dim)) using (var br = new SolidBrush(Color.FromArgb(130, 5, 8, 16))) g.FillRectangle(br, 0, 0, b.Width, b.Height); spin.Tick += (o, e) => Invalidate(Near());
        }
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow(); [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
        protected override CreateParams CreateParams { get { var p = base.CreateParams; p.ExStyle |= Native.WS_EX_TOOLWINDOW; return p; } }
        protected override void OnShown(EventArgs e) { base.OnShown(e); Activate(); OffCamera.Track(this, OffCamera.Kind.Overlay); }
        Rectangle Near() => Rectangle.Inflate(pick, 60, 60);
        protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Escape) Close(); else if (e.KeyCode == Keys.C && e.Control && done != null) Copy(); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) { Close(); return; } if (done != null) { if (copyAt.Contains(e.Location)) { Copy(); return; } if (webAt.Contains(e.Location)) { string u = Translator.Page(done); Close(); BoostPage.OpenSettings(u); return; } if (!cardAt.Contains(e.Location)) Close(); return; }
            if (busy) return; drag = true; from = e.Location; pick = new Rectangle(from, Size.Empty);
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (done != null) { Cursor = copyAt.Contains(e.Location) || webAt.Contains(e.Location) ? Cursors.Hand : Cursors.Default; return; } if (!drag) return; var was = pick; pick = Rectangle.FromLTRB(Math.Min(from.X, e.X), Math.Min(from.Y, e.Y), Math.Max(from.X, e.X), Math.Max(from.Y, e.Y)); Invalidate(Rectangle.Inflate(Rectangle.Union(was, pick), 6, 6));
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (!drag) return; drag = false; pick.Intersect(new Rectangle(Point.Empty, ClientSize)); if (pick.Width < 12 || pick.Height < 10) { pick = Rectangle.Empty; Invalidate(); return; }
            ctl.Settings.Translate.Spot = new[] { Left + pick.X, Top + pick.Y, pick.Width, pick.Height }; ctl.SaveSoon(); busy = true; Cursor = Cursors.WaitCursor; spin.Start(); Invalidate(); var part = shot.Clone(pick, PixelFormat.Format32bppArgb); ctl.Reading.Run(part, t => { if (IsDisposed) return; spin.Stop(); busy = false; done = t; Cursor = Cursors.Default; Place(); Invalidate(); });
        }
        void Copy() { try { Clipboard.SetText(done.Ok ? done.Result : done.Text); } catch { } Close(); ctl.ShowOsd("Copied", "", Theme.Green); }
        void Place()
        {
            int w = (int)Math.Max(360 * s, Math.Min(620 * s, pick.Width)); card?.Dispose(); card = TranslateCard.Draw(done, s, w, " "); int x = Math.Max(12, Math.Min(ClientSize.Width - w - 12, pick.X)), y = pick.Bottom + (int)(12 * s); if (y + card.Height > ClientSize.Height - 12) y = pick.Y - card.Height - (int)(12 * s); if (y < 12) y = Math.Max(12, ClientSize.Height - card.Height - 12);
            cardAt = new Rectangle(x, y, w, card.Height); int bh = (int)(26 * s), by = cardAt.Bottom - bh - (int)(10 * s); copyAt = done.Text.Length > 0 ? new Rectangle(x + (int)(14 * s), by, (int)(70 * s), bh) : Rectangle.Empty; webAt = done.Text.Length > 0 ? new Rectangle(copyAt.Right + (int)(6 * s), by, (int)(150 * s), bh) : Rectangle.Empty;
        }
        protected override void OnPaintBackground(PaintEventArgs e) { }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; var clip = Rectangle.Intersect(e.ClipRectangle, new Rectangle(Point.Empty, shot.Size)); g.DrawImage(dim, clip, clip, GraphicsUnit.Pixel); using (var f = new Font(Covers.Family, 15 * s, FontStyle.Regular, GraphicsUnit.Pixel)) using (var fs = new Font(Covers.Family, 12.5f * s, FontStyle.Bold, GraphicsUnit.Pixel))
            {
                if (pick.Width > 0) { var lit = Rectangle.Intersect(pick, clip); if (lit.Width > 0 && lit.Height > 0) g.DrawImage(shot, lit, lit, GraphicsUnit.Pixel); using (var p = new Pen(Theme.Accent, Math.Max(1.5f, 1.6f * s))) g.DrawRectangle(p, pick); }
                else { string t = "Drag around the text.  Esc to go back."; var m = g.MeasureString(t, f); var r = new RectangleF((ClientSize.Width - m.Width) / 2 - 20 * s, 34 * s, m.Width + 40 * s, 44 * s); g.SmoothingMode = SmoothingMode.AntiAlias; using (var p = Theme.Round(r, 22 * s)) using (var b = new SolidBrush(Color.FromArgb(235, Theme.Bg))) g.FillPath(b, p); using (var b = new SolidBrush(Color.White)) g.DrawString(t, f, b, r.X + 20 * s, r.Y + (r.Height - m.Height) / 2); }
                g.SmoothingMode = SmoothingMode.AntiAlias; if (busy) { float d = 34 * s, cx = pick.X + pick.Width / 2f, cy = pick.Y + pick.Height / 2f; using (var b = new SolidBrush(Color.FromArgb(200, Theme.Bg))) g.FillEllipse(b, cx - d * .8f, cy - d * .8f, d * 1.6f, d * 1.6f); using (var p = new Pen(Theme.Accent, 3.4f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawArc(p, cx - d / 2, cy - d / 2, d, d, Environment.TickCount / 2 % 360, 250); }
                if (card != null) { g.DrawImageUnscaled(card, cardAt.Location); void B(Rectangle r, string t) { if (r.Width == 0) return; using (var p = Theme.Round(r, 8 * s)) using (var b = new SolidBrush(Color.FromArgb(38, 255, 255, 255))) g.FillPath(b, p); using (var b = new SolidBrush(Color.White)) using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center }) g.DrawString(t, fs, b, r, sf); } B(copyAt, "Copy"); B(webAt, "Open in browser"); }
            }
        }
        protected override void OnFormClosed(FormClosedEventArgs e) { base.OnFormClosed(e); Now = null; spin.Dispose(); shot.Dispose(); dim.Dispose(); card?.Dispose(); if (Native.IsWindows && before != IntPtr.Zero) SetForegroundWindow(before); }
        protected override void OnDeactivate(EventArgs e) { base.OnDeactivate(e); if (Visible) BeginInvoke(new Action(Close)); }
    }

    /// <summary>Picking a spot, reading it and having it translated, one at a time.</summary>
    public sealed class ScreenTranslator : IDisposable
    {
        readonly AppController ctl; LayeredWindow win; readonly System.Windows.Forms.Timer hide = new System.Windows.Forms.Timer(); bool busy; public readonly List<Translated> Past = new List<Translated>(); public static volatile List<string> Readers; public static volatile bool Asked;
        public ScreenTranslator(AppController c) { ctl = c; hide.Tick += (s, e) => { hide.Stop(); win?.Hide(); }; }
        TranslateSettings S => ctl.Settings.Translate;

        internal void Run(Bitmap b, Action<Translated> then)
        {
            string from = S.From, to = S.To; busy = true; ThreadPool.QueueUserWorkItem(_ =>
            {
                Translated t; try { using (b) { var tags = Readers = TextReader_.Languages() ?? new List<string>(); Asked = true; if (tags.Count == 0) t = new Translated { To = to, Trouble = "Windows has no text reader yet. Add a language on the Translator page." }; else { var (lines, tag) = TextReader_.Best(b, tags, from); string text = Translator.Join(lines); t = Translator.Do(text, from, to); } } }
                catch (Exception ex) { Program.Log(ex, quiet: true); t = new Translated { To = to, Trouble = "Reading it didn't work." }; }
                ctl.Later(() => { busy = false; Note(t); then(t); });
            });
        }
        public void Note(Translated t) { if (t.Text.Length > 0) { Past.Insert(0, t); if (Past.Count > 12) Past.RemoveAt(12); } if (Ui.Form?.Current == PageId.Translate) (Ui.Form.CurrentPage as TranslatePage)?.Rebuild(); }

        /// <summary>The key was set somewhere else and nobody has read yet where the text goes.</summary>
        bool Told() { if (S.Used) return true; ctl.ShowOsd("Translator", "open its page once first: it says where your text goes", Theme.Amber, -1, 5000); return false; }
        public void Pick()
        {
            if (!Native.IsWindows || !Told()) return; if (TranslateScreen.Now != null) { TranslateScreen.Now.Close(); return; } if (busy) return; win?.Hide(); var f = new TranslateScreen(ctl, Screen.FromPoint(Cursor.Position)); TranslateScreen.Now = f; f.Show();
        }
        /// <summary>The spot from last time, without leaving the game.</summary>
        public void Again()
        {
            if (!Native.IsWindows || busy || !Told()) return; if (S.Spot.Length != 4) { Pick(); return; } var r = new Rectangle(S.Spot[0], S.Spot[1], S.Spot[2], S.Spot[3]); r.Intersect(SystemInformation.VirtualScreen); if (r.Width < 12 || r.Height < 10) { Pick(); return; }
            win?.Hide(); var b = new Bitmap(r.Width, r.Height, PixelFormat.Format32bppArgb); using (var g = Graphics.FromImage(b)) g.CopyFromScreen(r.Location, Point.Empty, r.Size); Run(b, t => Show(t, r));
        }
        void Show(Translated t, Rectangle near)
        {
            var on = Screen.FromRectangle(near).Bounds; float s = Math.Max(1, on.Height / 1080f); int w = (int)Math.Max(360 * s, Math.Min(560 * s, near.Width)); if (win == null) { win = new LayeredWindow(); var h = win.Handle; }
            using (var b = TranslateCard.Draw(t, s, w, "")) { int x = Math.Max(on.X + 10, Math.Min(on.Right - w - 10, near.X)), y = near.Y - b.Height - 10; if (y < on.Y + 10) y = Math.Min(on.Bottom - b.Height - 10, near.Bottom + 10); win.Show(); win.SetBitmap(b, x, y); win.KeepOnTop(); } hide.Stop(); hide.Interval = S.Seconds * 1000 + Math.Min(12000, t.Result.Length * 35); hide.Start();
        }
        public void Dispose() { hide.Dispose(); TranslateScreen.Now?.Close(); win?.Dispose(); }
    }

    public sealed class TranslatePage : FlowPage
    {
        static TranslateSettings T => Ctl.Settings.Translate; static bool looking, adding; public static void Demo(List<string> readers) { ScreenTranslator.Readers = readers; ScreenTranslator.Asked = true; }
        public TranslatePage() { Title = "Translator"; Subtitle = "Press a key, drag around text in your game, and read it in your language."; Split = .54f; }
        void Save() { Ctl.SaveSoon(); Ui.Invalidate(); }
        void Look(bool again = false) { if (ScreenTranslator.Asked && !again || looking || !Native.IsWindows) return; looking = true; BoostPage.Work(() => { var l = TextReader_.Languages(); return () => { looking = false; ScreenTranslator.Readers = l ?? new List<string>(); ScreenTranslator.Asked = true; if (Ui.Form.Current == PageId.Translate) Rebuild(); }; }); }

        /// <summary>A key made for an action, or one waiting to be set.</summary>
        internal static KeyBindButton KeyOf(string action) { KeyBind B() => Ctl.Settings.Binds.FirstOrDefault(b => b.Action == action); return new KeyBindButton { Get = () => B()?.Key ?? new Hotkey(), Set = k => { var b = B(); if (b == null) { b = new KeyBind { Action = action }; Ctl.Settings.Binds.Add(b); } Ctl.SetBindKey(b, k); } }; }
        static void Told(Action then) { void Go() { T.Used = true; Ctl.SaveSoon(); then(); } if (T.Used) Go(); else Ui.Form.Confirm("Before the first one", "Windows reads the text on this PC. The words you picked then go to " + Translator.Service + ", a free translation website, and nothing else does. Don't pick anything private.", "Got it", Go); }
        static void Start() => Told(() => Ctl.Reading.Pick());
        static KeyBindButton Key_(string action) { var k = KeyOf(action); var set = k.Set; k.Set = x => { set(x); if (x != null && !x.IsEmpty) Told(() => { }); }; return k; }

        /// <summary>Windows' own download of the letters for a language. It needs an administrator.</summary>
        void Add_(Tongue t)
        {
            Ui.Form.Confirm("Read " + t.Name, "Windows downloads its reader for " + t.Name + ", a few megabytes. It asks for permission first and can take a minute or two.", "Download", () =>
            {
                adding = true; Rebuild(); BoostPage.Work(() =>
                {
                    int code = -1; try { var p = new ProcessStartInfo("powershell.exe", "-NoProfile -NonInteractive -WindowStyle Hidden -Command \"try { $r = Add-WindowsCapability -Online -Name 'Language.OCR~~~" + t.Reader + "~0.0.1.0' -ErrorAction Stop; exit 0 } catch { exit 5 }\"") { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden }; using (var x = Process.Start(p)) { if (x != null && x.WaitForExit(600000)) code = x.ExitCode; } }
                    catch (System.ComponentModel.Win32Exception) { code = 1223; } catch (Exception ex) { Program.Log(ex, quiet: true); }
                    return () => { adding = false; Ui.Form.ShowToast(code == 0 ? t.Name + " can be read now" : code == 1223 ? "Nothing was changed" : "Windows couldn't add it. Try Settings, Time and language, Language"); Look(true); Rebuild(); };
                });
            });
        }

        sealed class Past : Row
        {
            readonly Translated t; public Past(Translated t) { this.t = t; Name = ""; } public override bool Interactive => true; public override string Tooltip => "Copy"; public override void Click() { try { Clipboard.SetText(t.Ok ? t.Result : t.Text); Ui.Form.ShowToast("Copied"); } catch { } }
            string Main => t.Ok ? t.Result : t.Trouble; public override float Measure(float w) { H = (26 + Math.Min(66, Theme.Measure(Main, Theme.F(14), w).Height / S) + 24 + 8); return H * S; } public override void Layout(RectangleF r) => Bounds = r;
            protected override void PaintSelf(Graphics g) { var r = Bounds; if (HoverT > 0) Theme.FillRound(g, RectangleF.Inflate(r, 10 * S, -2 * S), 10 * S, Theme.White((int)(10 * HoverT))); float h = r.Height - 50 * S; Theme.Txt(g, Main, Theme.F(14), t.Ok ? Theme.Text : Theme.Amber, new RectangleF(r.X, r.Y + 12 * S, r.Width, h + 6 * S), Theme.H.Left, false, true); Theme.Txt(g, (t.From.Length > 0 ? Tongue.NameOf(t.From) + ":  " : "") + t.Text.Replace('\n', ' '), Theme.F(12), Theme.TextMuted, new RectangleF(r.X, r.Bottom - 28 * S, r.Width, 18 * S)); }
        }

        protected override void BuildCards()
        {
            Look(); var readers = ScreenTranslator.Readers; var go = Card(0, "Start", "Translate something", Icons.Search, Theme.Accent);
            go.AddRow(new ControlRow("Try it", () => "The screen freezes for a moment. Drag around the text.", new Button { Text = "Pick text", Icon = Icons.Search, IconSize = 15, Style = BtnStyle.Primary, OnClick = Start }, 130, 38)); go.AddRow(new ControlRow("Key", () => "Works while you play.", Key_("translate"), 170, 38));
            go.AddRow(new ControlRow("Same spot again", () => "For a chat box: reads the last spot once more and shows the answer over the game. You don't leave it.", Key_("translate.again"), 170, 38));
            go.FooterNote = () => "In a game that's set to exclusive fullscreen, picking text can minimize it. Use borderless there.";

            var how = Card(0, "Languages", "From what, into what", Icons.List, Theme.Blue); how.AddRow(new ControlRow("Translate into", null, Picker(() => Tongue.NameOf(T.To), () => Tongue.All.Select(t => (t.Name, T.To == t.Code, (Action)(() => { T.To = t.Code; Save(); })))), 210, 38));
            how.AddRow(new ControlRow("Written in", () => T.From.Length == 0 ? "Works it out from the words and letters." : null, Picker(() => T.From.Length == 0 ? "Find out by itself" : Tongue.NameOf(T.From), () => new[] { ("Find out by itself", T.From.Length == 0, (Action)(() => { T.From = ""; Save(); Rebuild(); })), ("-", false, null) }.Concat(Tongue.All.Select(t => (t.Name, T.From == t.Code, (Action)(() => { T.From = t.Code; Save(); Rebuild(); }))))), 210, 38));
            how.AddRow(new SliderRow("Answer stays", 3, 30, 8, 1, () => T.Seconds, v => { T.Seconds = (int)v; Save(); }, v => Math.Round(v) + " s", SliderLook.Accent));

            var can = Card(1, "Reading", readers == null ? "Looking…" : readers.Count == 0 ? "No reader yet" : "Letters it can read", Icons.Check, readers != null && readers.Count == 0 ? Theme.Amber : Theme.Green); var have = Tongue.All.Where(t => readers != null && readers.Any(r => Tongue.Reads(r, t))).ToList(); bool latin = have.Any(t => !new[] { "ru", "bg", "ja", "ko", "ar", "el" }.Contains(t.Code) && !t.Code.StartsWith("zh"));
            can.AddRow(new ControlRow(readers == null ? "One moment" : have.Count == 0 ? "Nothing yet" : string.Join(", ", have.Select(t => t.Name)), () => latin ? "Also fine for Spanish, German, Portuguese and others with the same letters." : "Windows reads the text itself. It needs a small download per alphabet.", new Label(), 1, 1));
            can.AddRow(new ControlRow("Another alphabet", () => adding ? "Windows is downloading it…" : "For Russian, Chinese, Japanese or Korean in chat, add it here.", Picker(() => adding ? "Adding…" : "Add", () => Tongue.All.Where(t => t.Reader != null && !have.Contains(t)).OrderBy(t => Array.IndexOf(new[] { "ru", "zh-CN", "ja", "ko" }, t.Code) is int i && i >= 0 ? i : 9).Select(t => (t.Name, false, adding ? null : (Action)(() => Add_(t))))), 120, 38));
            can.FooterNote = () => "The picture never leaves this PC. Only the words you picked go to " + Translator.Service + ", a free website with a daily limit.";

            var past = Card(1, "Just now", Ctl.Reading.Past.Count == 0 ? "Nothing translated yet" : "Click one to copy it", Icons.Clock, Theme.Amber); foreach (var t in Ctl.Reading.Past.Take(6)) past.AddRow(new Past(t)); if (Ctl.Reading.Past.Count == 0) past.AddRow(new ControlRow("They show up here", () => "Until you close " + AppInfo.Name + ". Nothing is kept on disk.", new Label(), 1, 1));
        }
    }
}
