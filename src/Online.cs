// Covers and tags that a song lacks, looked up on the net when the user asks for it: Apple first, then Deezer. The title and the artist are sent,
// nothing else. What is found is kept in the Data folder (see Library.Found); the music files stay as they are.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Controls;
using System.Windows.Media.Imaging;

namespace EqGon
{
    public static class Online
    {
        public class Hit { public string Artist = "", Maker = "", Album = "", Genre = "", Year = "", Art = "", Id = "", Shop = ""; public int No, Disc, Score; public bool SameAlbum; }

        public static Func<string, byte[]> Fetch = u => Covers.Get(u, 15000000); // tests put their own answers here
        static string Text(string url) { ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; return Encoding.UTF8.GetString(Fetch(url)); }

        // Apple answers about 20 questions a minute: a few at once, then one every three seconds.
        static double left = 12; static DateTime filled = DateTime.UtcNow, shut = DateTime.MinValue; public static double Pace = 3.1;
        static bool Wait(Func<bool> stop)
        {
            while (!stop()) { var n = DateTime.UtcNow; left = Math.Min(12, left + (n - filled).TotalSeconds / Math.Max(0.001, Pace)); filled = n; if (left >= 1) { left--; return true; } Thread.Sleep(100); } return false;
        }

        // Another version of a song is not the song.
        static readonly Regex Version = new Regex(@"\b(live|remix|remixes|karaoke|instrumental|acoustic|cover|sped up|slowed|nightcore|tribute|inst|off vocal|tv size|tv ver|piano)\b", RegexOptions.IgnoreCase);
        static bool SameVersion(string a, string b) { Func<string, string> of = s => string.Join(",", Version.Matches(s).Cast<Match>().Select(m => m.Value.ToLowerInvariant()).Distinct().OrderBy(x => x, StringComparer.Ordinal)); return of(a) == of(b); }

        // 0 = not this song.
        internal static int Score(Covers.Match m, Track t, string title, string artist, string album, string maker, double length, out bool sameAlbum)
        {
            sameAlbum = m.Album != "" && (Covers.Plain(album) == m.Album || Covers.Plain(Regex.Replace(album, @"\s-\s(Single|EP)$", "")) == m.Album); int s = m.Fits(title, artist) * 2; if (s == 0) return 0; if (sameAlbum) s += 6;
            if (t.Length > 1 && length > 1) { double d = Math.Abs(t.Length - length); if (d > 45) return 0; s += d <= 2 ? 4 : d <= 6 ? 2 : d > 20 ? -1 : 0; } if (!SameVersion(title, t.Title)) s -= 5; if (!sameAlbum && !SameVersion(album, t.Title)) s -= 2; if (Library.Fold(maker).StartsWith("various")) s--; return Math.Max(0, s);
        }

        static double Number(object o) { try { return o == null ? 0 : Convert.ToDouble(o, Num.Inv); } catch (InvalidCastException) { return 0; } catch (FormatException) { return 0; } }
        static string YearOf(string s) { var y = Regex.Match(s, @"^\d{4}"); return y.Success ? y.Value : ""; }
        static bool Safe(string url, string host) { Uri u; return Uri.TryCreate(url, UriKind.Absolute, out u) && u.Scheme == "https" && u.Host.EndsWith(host); }

        public static Hit PickApple(string json, Track t, string shop)
        {
            var m = new Covers.Match(t.Song); var list = Covers.At(Covers.Parse(json), "results") as object[]; Hit best = null; if (list == null) return null; foreach (var x in list)
            {
                string album = Covers.Str(x, "collectionName"), by = Covers.Str(x, "artistName"), maker = Covers.Str(x, "collectionArtistName"), url = Covers.Str(x, "artworkUrl100"); bool same; int s = Score(m, t, Covers.Str(x, "trackName"), by, album, maker, Number(Covers.At(x, "trackTimeMillis")) / 1000, out same); if (s == 0 || (best != null && s <= best.Score)) continue;
                best = new Hit { Score = s, SameAlbum = same, Artist = by, Maker = maker != "" ? maker : by, Album = album, Genre = Covers.Str(x, "primaryGenreName"), Year = YearOf(Covers.Str(x, "releaseDate")), No = (int)Number(Covers.At(x, "trackNumber")), Disc = (int)Number(Covers.At(x, "discNumber")), Shop = shop, Id = Number(Covers.At(x, "collectionId")).ToString("0", Num.Inv) + " " + Number(Covers.At(x, "trackId")).ToString("0", Num.Inv), Art = Safe(url, ".mzstatic.com") ? Regex.Replace(url, @"/\d+x\d+bb(\.\w+)$", "/{0}x{0}bb$1") : "" };
            }
            return best;
        }

        public static Hit PickDeezer(string json, Track t)
        {
            var m = new Covers.Match(t.Song); var list = Covers.At(Covers.Parse(json), "data") as object[]; Hit best = null; if (list == null) return null; foreach (var x in list)
            {
                string album = Covers.Str(x, "album", "title"), by = Covers.Str(x, "artist", "name"), url = Covers.Str(x, "album", "cover_xl"); bool same; int s = Score(m, t, Covers.Str(x, "title"), by, album, "", Number(Covers.At(x, "duration")), out same); if (s == 0 || (best != null && s <= best.Score)) continue;
                best = new Hit { Score = s, SameAlbum = same, Artist = by, Maker = by, Album = album, Id = Number(Covers.At(x, "album", "id")).ToString("0", Num.Inv) + " " + Number(Covers.At(x, "id")).ToString("0", Num.Inv), Art = Safe(url, ".dzcdn.net") ? Regex.Replace(url, @"/\d+x\d+-", "/{0}x{0}-") : "" };
            }
            return best;
        }

        static bool Local(string s) { return s.Any(c => c > 0x2FF); } // a genre in the writing of another country
        static Hit Apple(Track t, Dictionary<string, string> albums, bool whole, Func<bool> stop)
        {
            if (DateTime.UtcNow < shut) return null; string key = t.Folder + "|" + t.Album, had; if (t.Album != "" && albums.TryGetValue(key, out had)) { var h = PickApple(had.Substring(2), t, had.Substring(0, 2)); if (h != null) return h; }
            string term = Covers.Term(t.Song); if (term == "") return null; var shops = Covers.Shops(t.Song).Distinct().ToList(); if (shops.Count > 3) shops = new List<string> { shops[0], shops[1], "US" }; Hit best = null;
            try
            {
                foreach (var shop in shops) { if (!Wait(stop)) return null; best = PickApple(Text("https://itunes.apple.com/search?media=music&entity=song&limit=25&country=" + shop + "&term=" + Uri.EscapeDataString(term)), t, shop); if (best != null) break; } if (best == null) return null;
                // The other songs of the album come with one more question, so that they need none of their own.
                if (whole && best.SameAlbum && !albums.ContainsKey(key) && Wait(stop)) albums[key] = best.Shop + Text("https://itunes.apple.com/lookup?entity=song&limit=200&country=" + best.Shop + "&id=" + best.Id.Split(' ')[0]);
                if (Local(best.Genre) && Wait(stop)) { var x = Covers.At(Covers.Parse(Text("https://itunes.apple.com/lookup?lang=en_us&country=" + best.Shop + "&id=" + best.Id.Split(' ')[1])), "results", 0); string g = Covers.Str(x, "primaryGenreName"); if (g != "") best.Genre = g; } return best;
            }
            catch (WebException e) { if (e.Response == null) throw; shut = DateTime.UtcNow.AddSeconds(60); return best; } // asked too often: the other source for a while
        }
        static Hit Deezer(Track t, Func<bool> stop)
        {
            string term = Covers.Term(t.Song); if (term == "" || stop()) return null; var h = PickDeezer(Text("https://api.deezer.com/search?limit=25&q=" + Uri.EscapeDataString(term)), t); if (h == null) return null; var id = h.Id.Split(' ');
            try
            {
                var a = Covers.Parse(Text("https://api.deezer.com/album/" + id[0])); var g = Covers.At(a, "genres", "data") as object[]; if (g != null) h.Genre = string.Join(", ", g.Select(x => Covers.Str(x, "name")).Where(x => x != "")); h.Year = YearOf(Covers.Str(a, "release_date")); string by = Covers.Str(a, "artist", "name"); if (by != "") h.Maker = by;
                var s = Covers.Parse(Text("https://api.deezer.com/track/" + id[1])); h.No = (int)Number(Covers.At(s, "track_position")); h.Disc = (int)Number(Covers.At(s, "disk_number"));
            }
            catch (WebException) { } return h;
        }

        // Runs on a background thread. null: no such song found. Throws WebException without a connection.
        public static Hit Find(Track t, Dictionary<string, string> albums, bool whole, Func<bool> stop)
        {
            try { return Apple(t, albums, whole, stop) ?? Deezer(t, stop); } catch (ArgumentException) { return null; } catch (InvalidOperationException e) { if (e is WebException && ((WebException)e).Response == null) throw; return null; }
        }

        // What goes into the library for one file. Track numbers only make sense inside the album they were counted in.
        public static Library.Found For(Track t, Hit h, string art)
        {
            var f = new Library.Found { Asked = DateTime.Now.ToString("yyyyMMdd"), Art = art ?? "" }; if (h == null) return f; f.Artist = h.Artist; f.Genre = h.Genre; f.Year = h.Year; bool none = t.Album == "" || (t.Net & Track.NetAlbum) != 0; if (none) { f.Album = h.Album; f.Maker = h.Maker; } if (none || h.SameAlbum) { f.No = h.No; f.Disc = h.Disc; } return f;
        }

        public static string NameOf(string s) { using (var m = MD5.Create()) return BitConverter.ToString(m.ComputeHash(Encoding.UTF8.GetBytes(s))).Replace("-", "").ToLowerInvariant() + ".jpg"; }
        public static int WideOf(byte[] raw) { if (raw == null) return 0; try { var f = BitmapFrame.Create(new MemoryStream(raw), BitmapCreateOptions.DelayCreation, BitmapCacheOption.None); return Math.Min(f.PixelWidth, f.PixelHeight); } catch (Exception) { return 0; } } // a picture that cannot be read counts as none
    }

    partial class App
    {
        class Job { public Track T; public List<Track> Same; public bool Deep; } // Deep: asked for this very song, so a larger cover is fetched although it has one
        readonly LinkedList<Job> jobs = new LinkedList<Job>(); bool seeking, netTold; volatile bool seekStop; int seekDone, seekGot, seekAll; double seekShown;

        static bool Lacks(Track t) { return (t.Pic == "" && t.Art == "") || t.Genre == "" || t.Year == "" || t.Album == "" || t.Artist == ""; }
        List<Track> Lacking(List<Track> l) { return l.Where(t => Lacks(t) && lib.NetOf(t) == null && lib.Find(t.Id) != null).ToList(); }

        // The first time, and for many songs, it is said what leaves the computer.
        void AskNet(List<Track> l, bool deep)
        {
            l = l.Select(t => lib.Find(t.Id)).Where(t => t != null).Distinct().ToList(); if (l.Count == 0) return; if (netTold && l.Count <= 20) { SeekNet(l, deep); return; } int min = (int)Math.Ceiling(l.Count * 3.5 / 60);
            Ask(Lang.S("Tìm bìa và tag trên mạng cho ") + l.Count + Lang.S(" bài?"), Lang.S("App gửi tên bài và ca sĩ của các bài này lên Apple và Deezer để tìm, không thấy bìa thì hỏi thêm YouTube. Bìa và thông tin tìm được chỉ lưu trong app, file nhạc không bị sửa.") + (min > 1 ? Lang.S(" Mất khoảng ") + min + Lang.S(" phút, cứ để chạy nền.") : ""), null, new[] { Lang.S("Thôi"), Lang.S("Tìm") }, i => { if (i != 1) return; netTold = true; KeepMusic(); SeekNet(l, deep); });
        }

        void SeekNet(List<Track> l, bool deep)
        {
            if (!seeking) { seekDone = seekGot = seekAll = 0; } var done = new HashSet<Track>(); lock (jobs) { var add = new List<Job>(); foreach (var t in l) { if (done.Contains(t)) continue; var same = CopiesOf(t).ToList(); if (!same.Contains(t)) same.Add(t); done.UnionWith(same); add.Add(new Job { T = t, Same = same, Deep = deep }); } seekAll += add.Count; if (deep) { add.Reverse(); foreach (var j in add) jobs.AddFirst(j); } else foreach (var j in add) jobs.AddLast(j); }
            if (seeking) return; seeking = true; seekStop = false; SayNet(); var th = new Thread(SeekWork) { IsBackground = true, Priority = ThreadPriority.BelowNormal }; th.SetApartmentState(ApartmentState.STA); th.Start();
        }
        void SayNet() { note = Lang.S("Đang tìm bìa và tag: ") + seekDone + "/" + seekAll + Lang.S(", được ") + seekGot + Lang.S(" bài"); UpdateStatus(); }

        void SeekWork()
        {
            var albums = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); int deaf = 0; string why = null; while (!seekStop)
            {
                Job j; bool whole; lock (jobs) { if (jobs.Count == 0) break; j = jobs.First.Value; jobs.RemoveFirst(); whole = jobs.Count(x => x.T.Folder == j.T.Folder && x.T.Album == j.T.Album) >= 2; } Online.Hit h = null; string art = null; bool off = false;
                try
                {
                    int have = Online.WideOf(thumbs.Raw(j.T)); bool want = have < (j.Deep ? 1400 : 500); h = Online.Find(j.T, albums, whole, () => seekStop); if (want && h != null && h.Art != "") art = Save(Online.NameOf(h.Art), have, () => Online.Fetch(h.Art.Replace("{0}", j.Deep ? "2000" : "1400")), () => Online.Fetch(h.Art.Replace("{0}", "1000")));
                    if (want && art == null && !test && (j.Deep || have == 0)) { var raw = Covers.Find(j.T.Song); if (raw != null) art = Save(Online.NameOf("yt " + j.T.Song), have, () => raw, null); } deaf = 0;
                }
                catch (WebException) { off = true; if (++deaf >= 3) why = Lang.S("Không vào được mạng, dừng tìm bìa và tag."); }
                catch (Exception e) { why = Lang.S("Tìm bìa và tag bị lỗi: ") + e.Message; }
                if (seekStop) break; bool got = h != null || art != null; var hit = h; string file = art; w.Dispatcher.BeginInvoke((Action)delegate { if (!off) NetFound(j, hit, file); seekDone++; if (got) seekGot++; SayNet(); }); if (why != null) break;
            }
            w.Dispatcher.BeginInvoke((Action)delegate { bool cut = seekStop; lock (jobs) jobs.Clear(); seeking = false; lib.KeepNet(); ShowNet(true); note = why ?? (cut ? Lang.S("Đã dừng. ") : "") + Lang.S("Tìm được bìa hoặc tag cho ") + seekGot + "/" + seekDone + Lang.S(" bài. File nhạc giữ nguyên."); UpdateStatus(); });
        }

        // The name of the saved picture, or null when it is no better than the one there is.
        string Save(string name, int have, Func<byte[]> large, Func<byte[]> small)
        {
            string f = Path.Combine(thumbs.ArtDir, name); if (File.Exists(f)) return Online.WideOf(File.ReadAllBytes(f)) > have * 1.05 ? name : null; byte[] raw = null; try { raw = large(); } catch (WebException e) { if (e.Response == null) throw; } if (Online.WideOf(raw) == 0 && small != null) try { raw = small(); } catch (WebException e) { if (e.Response == null) throw; }
            if (Online.WideOf(raw) <= have * 1.05) return null; Directory.CreateDirectory(thumbs.ArtDir); string tmp = f + ".new"; File.WriteAllBytes(tmp, raw); if (File.Exists(f)) File.Delete(tmp); else File.Move(tmp, f); return name;
        }

        void NetFound(Job j, Online.Hit h, string art) { foreach (var t in j.Same) { var was = lib.NetOf(t); SetNet(t, Online.For(t, h, art ?? (was == null ? "" : was.Art))); } ShowNet(false); }
        void SetNet(Track t, Library.Found f)
        {
            lib.SetNet(t, f); var now = NowTrack; lock (queue) foreach (var q in queue.Union(plain)) if (q.Id == t.Id && q != t) lib.Redress(q); if (now != null && now.Id == t.Id) { TellCover(); TellKeys(now); ShowModes(); }
        }
        void ShowNet(bool all) { double n = clock.Elapsed.TotalSeconds; if (!all && seekAll > 3 && n < seekShown + 10) return; seekShown = n; if (!all) lib.KeepNet(); lib.Changed(); if (view != "queue" || all) Fill(Offset()); }
        void DropNet(List<Track> l) { foreach (var t in l.Select(x => lib.Find(x.Id)).Where(x => x != null).Distinct()) foreach (var c in CopiesOf(t).ToList()) SetNet(c, null); lib.KeepNet(); ShowNet(true); note = Lang.S("Đã bỏ bìa và tag lấy trên mạng, về như trong file."); UpdateStatus(); }

        // ---------- songs that do not belong here: out of the library, the files stay where they are ----------
        void Discard(List<Track> l)
        {
            var all = l.Select(t => lib.Find(t.Id)).Where(t => t != null).ToList(); if (merging && !Plain(view)) all = all.SelectMany(CopiesOf).ToList(); all = all.Distinct().ToList(); if (all.Count == 0) return; lib.Discard(all); AfterDiscard(Lang.S("Đã bỏ khỏi thư viện: ") + all.Count + Lang.S(" bài. File vẫn còn nguyên, muốn lấy lại thì bấm Thư mục nhạc."));
        }
        void DiscardDir(string d) { if (lib.Roots.Any(r => r.TrimEnd('\\').Equals(d.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))) DropRoot(lib.Roots.First(r => r.TrimEnd('\\').Equals(d.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))); else { lib.DiscardDir(d); AfterDiscard(Lang.S("Đã bỏ thư mục này khỏi thư viện, file vẫn còn nguyên. Muốn lấy lại thì bấm Thư mục nhạc.")); } }
        void AfterDiscard(string said) { lib.KeepSongs(); if (scanning) ScanAgain(); ShowCount(); Fill(Offset()); note = said; UpdateStatus(); }
        void Restore(List<Track> l) { lib.Restore(l); lib.KeepSongs(); ShowCount(); if (lib.Gone.Count == 0 && view == "gone") Show("songs", 0); else Fill(Offset()); note = Lang.S("Đã đưa ") + l.Count + Lang.S(" bài trở lại thư viện."); UpdateStatus(); }
        void DropRoot(string d) { lib.Roots.Remove(d); lib.KeepRoots(); lib.Take(lib.All.Where(t => !Library.Under(t.Path, d)).ToList()); lib.KeepSongs(); ShowCount(); Show(view.StartsWith("folder") ? "folders" : view, 0); }

        void NetMenu(ContextMenu m, List<Track> t, bool folder, string dir)
        {
            if (view == "gone") { Add(m, Lang.S("Đưa lại vào thư viện"), delegate { Restore(t); }, true); return; } if (!t.Any(x => lib.Find(x.Id) != null)) return;
            Add(m, Lang.S("Lấy bìa và tag trên mạng"), delegate { AskNet(t, true); }); if (t.Any(x => x.Net != 0 || x.Art != "")) Add(m, Lang.S("Bỏ bìa và tag lấy trên mạng"), delegate { DropNet(t); });
            if (folder) Add(m, Lang.S("Bỏ thư mục này khỏi thư viện"), delegate { DiscardDir(dir); }); else Add(m, Lang.S("Bỏ khỏi thư viện"), delegate { Discard(t); });
        }
    }
}
