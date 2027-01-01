// Large song covers from Apple's public music search, YouTube and YouTube Music. Used only while the user has ticked it: the title
// and artist of the song (for a video: its title and channel) are sent there, nothing else. Nothing is written to disk.
// Spotify's search needs an account, so it is not a source; songs played in Spotify are looked up like any other.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace EqGon
{
    public static class Covers
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern int LCMapStringEx(string locale, uint flags, string s, int n, StringBuilder to, int room, IntPtr a, IntPtr b, IntPtr c);
        static readonly Regex Kana = new Regex("[\u3041-\u3096\u30a1-\u30fa\u30fc\uff66-\uff9d]"), Hangul = new Regex("[\u1100-\u11ff\u3131-\u318e\uac00-\ud7a3]"), Han = new Regex("[\u3400-\u9fff\uf900-\ufaff]");

        // Traditional Chinese characters as simplified ones, because the same song is written either way.
        static string Simple(string s) { if (!Han.IsMatch(s)) return s; var b = new StringBuilder(s.Length + 1); return LCMapStringEx("zh-CN", 0x02000000, s, s.Length, b, s.Length, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero) == s.Length ? b.ToString(0, s.Length) : s; }

        // Full-width punctuation as titles in Chinese, Japanese and Korean use it.
        static string Marks(string s) { return (s ?? "").Replace('（', '(').Replace('）', ')').Replace('［', '[').Replace('］', ']').Replace("／", " / ").Replace("｜", " | ").Replace('\u3000', ' '); }

        // The languages to ask in, the likeliest first. A channel, artist or song can have another name in every language ("藤川千愛" is
        // "Chiai Fujikawa" in English) and the player shows the one of its own language, which is not known here.
        internal static string[] Tongues(string song)
        {
            var a = song.Split('\n'); string s = a[1] + a[2]; var l = new List<string> { Lang.En ? "en" : "vi" }; if (Kana.IsMatch(s)) l.Add("ja"); if (Hangul.IsMatch(s)) l.Add("ko"); if (Han.IsMatch(s) && l.Count == 1) l.AddRange(new[] { "zh-TW", "zh-CN", "ja" }); l.Add("en"); return l.Distinct().ToArray();
        }
        internal static string[] Shops(string song) { return Tongues(song).SelectMany(x => x == "ja" ? new[] { "JP" } : x == "ko" ? new[] { "KR" } : x == "zh-TW" ? new[] { "TW", "HK" } : x == "zh-CN" ? new[] { "CN" } : new string[0]).Concat(new[] { "VN", "US" }).ToArray(); }

        // Letters and digits only, no accents, so that small differences in spelling do not matter.
        public static string Plain(string s)
        {
            var b = new StringBuilder(); foreach (char c in Simple((s ?? "").ToLowerInvariant().Replace('đ', 'd')).Normalize(NormalizationForm.FormKD)) if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) b.Append(char.IsLetterOrDigit(c) ? c : ' ');
            return Regex.Replace(b.ToString(), " +", " ").Trim();
        }

        // Drops what video titles add: "(Official MV)", "| Lyrics", "ft. Someone".
        internal static string Bare(string s)
        {
            s = Regex.Replace(Marks(s), @"[「『《〈](.+?)[」』》〉]", " - $1 "); s = Regex.Replace(s, @"[\(\[【「『].*?[\)\]】」』]", " "); var bits = Regex.Split(s, @"\s[|｜/]{1,2}\s"); if (bits.Length > 1) s = bits[0] + " - " + bits[1];
            return Regex.Replace(s, @"\b(official|music video|lyrics?( video)?|audio|visuali[sz]er|m/?v|4k|hd|ft\.?.*|feat\.?.*)(?=\s|$)", " ", RegexOptions.IgnoreCase).Trim(' ', '-', '–', '—');
        }
        internal static string Channel(string s) { return Regex.Replace(s ?? "", @"(\s-\s(Topic|Chủ đề|トピック|주제|主題|主题)|VEVO|\sOfficial)$", "", RegexOptions.IgnoreCase).Trim(); }

        // What to search for. A song is "player\ntitle\nartist\nalbum". "" = nothing worth asking.
        public static string Term(string song)
        {
            var a = song.Split('\n'); if (a.Length < 4 || a[1].Trim() == "") return ""; string t = Bare(a[1]), by = Channel(a[2]); if (t == "") return "";
            string term = Plain(t).Contains(" ") && Regex.IsMatch(t, @"\s[-–—]\s") ? t : (t + " " + by).Trim(); return term.Length > 150 ? term.Substring(0, 150) : term;
        }

        // Both the title and the artist have to fit; a wrong cover is worse than a small one.
        internal class Match
        {
            readonly List<string> names = new List<string>(); readonly string all, by; public readonly string Album;
            public Match(string song)
            {
                var a = song.Split('\n'); a[1] = Marks(a[1]); names.Add(Plain(a[1])); names.Add(Plain(Bare(a[1]))); foreach (var part in Regex.Split(a[1], @"\s[-–—|/]\s")) names.Add(Plain(Bare(part))); foreach (System.Text.RegularExpressions.Match q in Quoted.Matches(a[1])) names.Add(Plain(q.Groups[1].Value));
                names.RemoveAll(n => n == ""); all = " " + Plain(a[1] + " " + Channel(a[2])) + " "; by = Plain(Channel(a[2])); Album = Plain(a[3]);
            }
            static readonly Regex Quoted = new Regex("[「『《〈“\"](.+?)[」』》〉”\"]");
            // 0 = another song, 2 = the title is the same to the letter
            public int Fits(string title, string artist)
            {
                string both = Kana.IsMatch(artist) || Hangul.IsMatch(artist) || Han.IsMatch(artist) ? Regex.Replace(Marks(artist), @"[()]", ",") : artist; // "아이유(IU)" is one artist under two names
                string name = Plain(title), bare = Plain(Bare(title)); if (name == "" || !(names.Contains(name) || (bare != "" && names.Contains(bare)))) return 0;
                bool ok = (by != "" && Plain(artist) == by) || Regex.Split(both, @"\s*(?:,|、|&|\bx\b|\bvà\b|\bfeat\.?)\s*", RegexOptions.IgnoreCase).Select(Plain).Any(p => p != "" && p != name && all.Contains(" " + p + " ")); return !ok ? 0 : names[0] == name ? 2 : 1;
            }
        }

        internal static object Parse(string json) { return new JavaScriptSerializer { MaxJsonLength = 8000000, RecursionLimit = 400 }.DeserializeObject(json); }
        internal static object At(object o, params object[] path)
        {
            foreach (var p in path) { var d = o as Dictionary<string, object>; var l = o as object[]; if (p is string) { if (d == null || !d.TryGetValue((string)p, out o)) return null; } else { int i = (int)p; if (l == null || l.Length == 0) return null; o = i < 0 ? l[l.Length - 1] : i < l.Length ? l[i] : null; } } return o;
        }
        internal static string Str(object o, params object[] path) { return At(o, path) as string ?? ""; }
        static string Runs(object o, params object[] path) { var l = At(o, path) as object[]; return l == null ? "" : string.Concat(l.Select(x => Str(x, "text"))); }
        // every object stored under a name, however deep, in the order of the page
        static IEnumerable<object> All(object o, string key)
        {
            var d = o as Dictionary<string, object>; var l = o as object[]; if (d != null) foreach (var x in d) { if (x.Key == key && x.Value is Dictionary<string, object>) yield return x.Value; else foreach (var y in All(x.Value, key)) yield return y; }
            if (l != null) foreach (var x in l) foreach (var y in All(x, key)) yield return y;
        }
        static bool From(string url, string host) { Uri u; return Uri.TryCreate(url, UriKind.Absolute, out u) && u.Scheme == "https" && u.Host.EndsWith(host); }

        // Apple: address of the cover, or null.
        public static string Pick(string json, string song)
        {
            var m = new Match(song); string best = null; int top = 0; var list = At(Parse(json), "results") as object[]; if (list == null) return null;
            foreach (var x in list)
            {
                int score = m.Fits(Str(x, "trackName"), Str(x, "artistName")); string url = Str(x, "artworkUrl100"); if (score == 0 || !From(url, ".mzstatic.com")) continue; if (m.Album != "" && Plain(Str(x, "collectionName")) == m.Album) score += 2;
                if (score > top) { top = score; best = Regex.Replace(url, @"/\d+x\d+bb(\.\w+)$", "/1400x1400bb$1"); }
            }
            return best;
        }

        // YouTube: the very video that is playing (same title, same channel), or null.
        public static string PickVideo(string json, string song) { return PickVideo(json, song, new Dictionary<string, int>()); }

        // seen: what already fitted for each video in another language, 1 = the title, 2 = the channel.
        static string PickVideo(string json, string song, Dictionary<string, int> seen)
        {
            var a = song.Split('\n'); string title = Plain(a[1]), by = Plain(Channel(a[2])); if (title == "" || by == "") return null;
            foreach (var x in All(Parse(json), "videoRenderer"))
            {
                string id = Str(x, "videoId"); if (!Regex.IsMatch(id, @"^[\w-]{11}$")) continue; int fits; seen.TryGetValue(id, out fits);
                if (Plain(Runs(x, "title", "runs")) == title) fits |= 1; if (Plain(Channel(Runs(x, "ownerText", "runs"))) == by) fits |= 2; if (fits == 3) return id; seen[id] = fits;
            }
            return null;
        }

        // YouTube Music: address of the cover, or null.
        public static string PickMusic(string json, string song)
        {
            var m = new Match(song); string best = null; int top = 0;
            foreach (var x in All(Parse(json), "musicResponsiveListItemRenderer"))
            {
                Func<int, string> col = i => Runs(x, "flexColumns", i, "musicResponsiveListItemFlexColumnRenderer", "text", "runs"); var more = col(1).Split('•').Select(q => q.Trim()).ToArray();
                int score = m.Fits(col(0), more[0]); string url = Str(x, "thumbnail", "musicThumbnailRenderer", "thumbnail", "thumbnails", -1, "url"); if (score == 0 || !From(url, ".googleusercontent.com") || !Regex.IsMatch(url, @"=w\d+-h\d+")) continue; if (m.Album != "" && more.Skip(1).Any(q => Plain(q) == m.Album)) score += 2;
                if (score > top) { top = score; best = Regex.Replace(url, @"=w\d+-h\d+.*$", "=w1400-h1400-l90-rj"); }
            }
            return best;
        }

        // Runs on a background thread. null: not found, or no connection. No album usually means a video, so YouTube is asked first.
        public static byte[] Find(string song)
        {
            string term = Term(song); if (term == "") return null; ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var ways = new List<Func<byte[]>> { () => Apple(term, song), () => Music(term, song) }; if (song.Split('\n')[3].Trim() == "") ways.Insert(0, () => Video(song));
            foreach (var way in ways) try { var b = way(); if (b != null) return b; } catch (WebException) { } catch (IOException) { } catch (ArgumentException) { } catch (InvalidOperationException) { }
            return null;
        }

        static byte[] Apple(string term, string song)
        {
            foreach (var shop in Shops(song)) { string url = Pick(Encoding.UTF8.GetString(Get("https://itunes.apple.com/search?media=music&entity=song&limit=15&country=" + shop + "&term=" + Uri.EscapeDataString(term), 4000000)), song); if (url != null) return Get(url, 15000000); } return null;
        }

        // The search the YouTube pages themselves use. It is not an official interface, so it may stop working one day; then the other sources remain.
        static string Ask(string site, string client, string version, string tongue, string query, string extra)
        {
            query = Regex.Replace(query, "(?<=^|\\s)[-–—]+(?=\\S)|[\"“”]", " "); // "-Ballad Version-" would leave out everything with that word
            var js = new JavaScriptSerializer(); return Encoding.UTF8.GetString(Get("https://" + site + "/youtubei/v1/search?prettyPrint=false", 8000000, "{\"context\":{\"client\":{\"clientName\":\"" + client + "\",\"clientVersion\":\"" + version + "\",\"hl\":\"" + tongue + "\"}},\"query\":" + js.Serialize(query) + extra + "}"));
        }
        internal static string VideoId(string song)
        {
            var a = song.Split('\n'); string q = a[1] + " " + a[2]; if (q.Length > 200) q = q.Substring(0, 200); var seen = new Dictionary<string, int>();
            foreach (var tongue in Tongues(song)) { string id = PickVideo(Ask("www.youtube.com", "WEB", "2.20241201.00.00", tongue, q, ""), song, seen); if (id != null) return id; } return null;
        }
        static byte[] Video(string song)
        {
            string id = VideoId(song); if (id == null) return null;
            foreach (var size in new[] { "maxresdefault", "hq720", "sddefault", "hqdefault", "mqdefault" }) try { return Middle(Get("https://i.ytimg.com/vi/" + id + "/" + size + ".jpg", 15000000)); } catch (WebException) { } return null; // not every video has the large ones
        }

        // The 4:3 sizes carry black bars above and below a wide picture: only the picture is kept.
        internal static byte[] Middle(byte[] raw)
        {
            using (var m = new MemoryStream(raw)) using (var b = new System.Drawing.Bitmap(m))
            {
                int w = b.Width, h = b.Height, bar = h / 8; if (w * 3 != h * 4) return raw;
                for (int y = 2; y < bar - 3; y += 6) for (int x = 0; x < w; x += 6) foreach (int at in new[] { y, h - 1 - y }) { var c = b.GetPixel(x, at); if (Math.Max(c.R, Math.Max(c.G, c.B)) > 28) return raw; }
                using (var cut = b.Clone(new System.Drawing.Rectangle(0, bar, w, h - 2 * bar), System.Drawing.Imaging.PixelFormat.Format24bppRgb)) using (var o = new MemoryStream()) { cut.Save(o, System.Drawing.Imaging.ImageFormat.Png); return o.ToArray(); }
            }
        }
        static byte[] Music(string term, string song) { foreach (var tongue in Tongues(song)) { string url = PickMusic(Ask("music.youtube.com", "WEB_REMIX", "1.20241201.01.00", tongue, term, ",\"params\":\"EgWKAQIIAWoKEAkQBRAKEAMQBA==\""), song); if (url != null) return Get(url, 15000000); } return null; }

        internal static byte[] Get(string url, int most, string post = null, string kind = "application/json")
        {
            var q = (HttpWebRequest)WebRequest.Create(url); q.Timeout = q.ReadWriteTimeout = 8000; q.AutomaticDecompression = DecompressionMethods.GZip;
            if (post != null) { var p = Encoding.UTF8.GetBytes(post); q.Method = "POST"; q.ContentType = kind; q.ContentLength = p.Length; using (var o = q.GetRequestStream()) o.Write(p, 0, p.Length); }
            using (var a = q.GetResponse()) using (var s = a.GetResponseStream()) using (var m = new MemoryStream())
            {
                var b = new byte[32768]; int n; while ((n = s.Read(b, 0, b.Length)) > 0) { m.Write(b, 0, n); if (m.Length > most) throw new IOException(); } return m.ToArray();
            }
        }
    }
    public partial class App
    {
        bool sharp; System.Windows.Media.Imaging.BitmapSource small; string sharpFor; bool sharpDue; // sharp: the user allowed asking online. sharpFor: the song whose large cover is on screen

        void SetSharp(bool on)
        {
            sharp = on; if (!on && sharpFor != null) { sharpFor = null; if (follow) { cover = small; Refresh(true); } } sharpDue = on && songNow != null; SaveState(); UpdateStatus();
        }

        // Asks once per song, only while following songs with the window open, and once the title has settled.
        void TickSharp(double now)
        {
            if (!sharpDue || !sharp || !follow || songNow == null || now < songAt + 1 || !w.IsVisible || w.WindowState == System.Windows.WindowState.Minimized) return; sharpDue = false; if (test) return; string song = songNow;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                var raw = Covers.Find(song); if (raw == null) return; System.Windows.Media.Imaging.BitmapSource b; try { b = Backdrop.Make(raw); if (soft == 0) Backdrop.Enlarge(b); } catch (Exception) { return; } // a picture that cannot be read counts as none
                w.Dispatcher.BeginInvoke((Action)delegate { SharpCover(song, b); });
            });
        }

        void SharpCover(string song, System.Windows.Media.Imaging.BitmapSource b) { if (!sharp || !follow || song != songNow) return; sharpFor = song; cover = b; Refresh(true); UpdateStatus(); }
    }
}
