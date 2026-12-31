// The same song lying in several folders: shown once, the best copy is played, and copies the user does not want go to the recycle bin.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;

namespace EqGon
{
    public static class Copies
    {
        public const double Near = 1; // seconds: copies of one recording differ by less, other versions by more
        static string Letters(string s) { string f = Library.Fold(s); var b = new StringBuilder(); foreach (char c in f) if (char.IsLetterOrDigit(c)) b.Append(c); return b.Length > 0 ? b.ToString() : f; }
        public static string Key(Track t) { return t.Key ?? (t.Key = Letters(t.Title) + "|" + Letters(t.Artist)); }
        public static string AlbumName(string album, string who) { return Letters(album) + "|" + Letters(who); }

        // Same title, same artist, same length. Songs without an artist or a length are never put together.
        public static Dictionary<string, List<Track>> Of(List<Track> all)
        {
            var d = new Dictionary<string, List<Track>>(StringComparer.OrdinalIgnoreCase); foreach (var g in all.GroupBy(Key))
            {
                List<Track> now = null; foreach (var t in g.OrderBy(x => x.Length)) { if (now == null || t.Artist == "" || t.Length < 1 || t.Length - now[0].Length > Near) now = new List<Track>(); now.Add(t); d[t.Id] = now; }
            }
            foreach (var l in d.Values.Distinct().Where(x => x.Count > 1).ToList()) { var s = Ranked(l); l.Clear(); l.AddRange(s); } return d;
        }

        public static long Bytes(Track t) { if (t.Size < 0) try { t.Size = new FileInfo(t.Path).Length; } catch (IOException) { t.Size = 0; } return t.Size; }
        static bool Whole(Track t) { return t.Bits > 0 || t.Kind == "FLAC" || t.Kind == "WAV" || t.Kind == "AIF" || t.Kind == "AIFF"; } // nothing thrown away: lossy files carry no bit depth
        // Lossless above lossy; then bits, then rate. DSD counts like 24/96. Lossy files by how many bits per second they use.
        public static double Score(Track t) { return Whole(t) ? 1e6 + (t.Bits == 1 ? 24096 : Math.Min(24, Math.Max(16, t.Bits)) * 1000 + t.Rate / 1000.0) : t.Length > 1 ? Math.Round(Bytes(t) * 8 / t.Length / 1000 / 16) * 16 : 0; }
        public static List<Track> Ranked(IEnumerable<Track> l) { return l.OrderByDescending(Score).ThenBy(t => t.Album == "" ? 1 : 0).ThenBy(t => t.Kind == "WAV" ? 1 : 0).ThenBy(t => t.Path.Length).ThenBy(t => t.Path, StringComparer.OrdinalIgnoreCase).ToList(); }
        public static string Mb(double bytes) { return bytes >= 1e9 ? Num.S(Math.Round(bytes / 1073741824, 1)).Replace('.', ',') + " GB" : Math.Max(1, Math.Round(bytes / 1048576)) + " MB"; }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct Op { public IntPtr w; public uint what; public string from, to; public ushort flags; [MarshalAs(UnmanagedType.Bool)] public bool stopped; public IntPtr names; public string title; }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHFileOperation(ref Op o);
        // Windows itself asks before really deleting where there is no recycle bin.
        public static void Bin(IntPtr window, IEnumerable<string> files) { var o = new Op { w = window, what = 3, from = string.Join("\0", files) + "\0\0", flags = 0x40 | 0x10 | 0x4 | 0x400 | 0x4000 }; SHFileOperation(ref o); }
    }

    partial class App
    {
        bool merging = true; List<Track> known; Dictionary<string, List<Track>> copies = new Dictionary<string, List<Track>>(); readonly Dictionary<string, string> albumAs = new Dictionary<string, string>();

        void Sort() // once per change of the library
        {
            if (known == lib.All) return; known = lib.All; copies = Copies.Of(known); albumAs.Clear(); var first = new Dictionary<string, List<KeyValuePair<string, List<Track>>>>();
            foreach (var g in known.Where(t => t.Album != "").GroupBy(RawAlbum)) // one album scattered over several folders
            {
                var l = g.ToList(); string who = AlbumBy(l), name = Copies.AlbumName(l[0].Album, who); List<KeyValuePair<string, List<Track>>> like; if (!first.TryGetValue(name, out like)) first[name] = like = new List<KeyValuePair<string, List<Track>>>();
                string to = null; foreach (var o in like) if (who != Many || Shared(o.Value, l) * 2 >= Math.Min(o.Value.Count, l.Count)) { to = o.Key; o.Value.AddRange(l); break; } // mixed albums only when they really hold the same songs
                if (to == null) like.Add(new KeyValuePair<string, List<Track>>(g.Key, l)); else albumAs[g.Key] = to;
            }
        }
        static readonly string Many = Lang.S("Nhiều ca sĩ");
        static string AlbumBy(List<Track> l) { if (l[0].AlbumArtist != "") return l[0].AlbumArtist; var by = l.Select(ArtistOf).Distinct().Take(2).ToList(); return by.Count == 1 ? by[0] : Many; }
        static int Shared(List<Track> a, List<Track> b) { var k = new HashSet<string>(a.Select(Copies.Key)); return b.Select(Copies.Key).Distinct().Count(k.Contains); }
        string AlbumKey(Track t) { string raw = RawAlbum(t), to; if (!merging) return raw; Sort(); return albumAs.TryGetValue(raw, out to) ? to : raw; }

        List<Track> CopiesOf(Track t) { Sort(); List<Track> l; return copies.TryGetValue(t.Id, out l) ? l : new List<Track> { t }; }
        bool Liked(Track t) { return merging ? CopiesOf(t).Any(x => lib.Likes.Contains(x.Id)) : lib.Likes.Contains(t.Id); }
        // One song for each group of copies, at the place of the first; the best of those that are in the list.
        List<Track> Merge(List<Track> l)
        {
            if (!merging) return l; var place = new Dictionary<List<Track>, int>(); var o = new List<Track>(); foreach (var t in l)
            {
                var c = CopiesOf(t); if (c.Count < 2) { o.Add(t); continue; } int i; if (!place.TryGetValue(c, out i)) { place[c] = o.Count; o.Add(t); } else if (c.IndexOf(t) < c.IndexOf(o[i])) o[i] = t;
            }
            return o;
        }
        static bool Plain(string v) { return v == "queue" || v.StartsWith("list:") || v.StartsWith("same:"); } // shown exactly as they are
        void SetMerging(bool on) { merging = on; KeepMusic(); back.Clear(); ShowModes(); Show(view.StartsWith("album:") ? "albums" : view, 0); }

        List<Track> Doubles() { Sort(); return copies.Values.Where(c => c.Count > 1).Distinct().Select(c => c[0]).OrderBy(t => t.Artist, StringComparer.CurrentCultureIgnoreCase).ThenBy(t => t.Title, StringComparer.CurrentCultureIgnoreCase).ToList(); }
        // Sizes are asked from the disk aside, a sleeping disk may take its time.
        void TellSpare(List<Track> best)
        {
            string at = view; var l = best.SelectMany(t => CopiesOf(t).Skip(1)).Where(t => t.End == 0 && t.Start == 0).ToList(); ThreadPool.QueueUserWorkItem(delegate { double sum = 0; foreach (var t in l) sum += Copies.Bytes(t); w.Dispatcher.BeginInvoke((Action)delegate { if (view == at && l.Count > 0) F<TextBlock>("SongSub").Text = best.Count + Lang.S(" bài có bản trùng, dư ") + l.Count + Lang.S(" bản, ") + Copies.Mb(sum); }); });
        }
        Line CopyLine(Track t, Track best) { double s = Copies.Score(t), b = Copies.Score(best); return new Line { T = t, From = thumbs, Name = t.Title, Sub = (t == best ? Lang.S("Bản tốt nhất") : s < b ? Lang.S("Kém hơn") : Lang.S("Ngang bản tốt nhất")) + ", " + Copies.Mb(Copies.Bytes(t)), Album = Inside(t), Tip = t.Path, Info = t.Quality, Time = Clock(t.Length), Act = t.End > 0 || t.Start > 0 ? null : Lang.S("Xóa") }; }

        string Inside(Track t) { var root = lib.Roots.FirstOrDefault(x => Library.Under(t.Path, x)); if (root == null) return t.Folder; string s = t.Folder.Length > root.TrimEnd('\\').Length ? t.Folder.Substring(root.TrimEnd('\\').Length + 1) : root; return s; } // the part of the path that tells the copies apart

        // ---------- throwing copies away ----------
        void AskDrop(Track t) { if (CopiesOf(t).Count > 1) { Drop(new List<Track> { t }); return; } Ask(Lang.S("Xóa \"") + t.Title + "\"?", Lang.S("Đây là bản duy nhất của bài này. File sẽ vào Thùng rác."), null, new[] { Lang.S("Thôi"), Lang.S("Xóa") }, i => { if (i == 1) Drop(new List<Track> { t }); }); }

        void AskClean()
        {
            var worse = new List<Track>(); var same = new List<Track>(); foreach (var l in lines.Where(x => x.T != null)) { var c = CopiesOf(l.T); double b = Copies.Score(c[0]); foreach (var t in c.Skip(1).Where(x => x.End == 0 && x.Start == 0)) (Copies.Score(t) < b ? worse : same).Add(t); if (view.StartsWith("same:")) break; }
            if (worse.Count + same.Count == 0) { note = Lang.S("Không có bản thừa nào."); UpdateStatus(); return; } string text = Lang.S("Mỗi bài giữ lại một bản tốt nhất. ") + worse.Count + Lang.S(" bản kém hơn (") + Copies.Mb(worse.Sum(t => (double)Copies.Bytes(t))) + "), " + same.Count + Lang.S(" bản ngang chất lượng (") + Copies.Mb(same.Sum(t => (double)Copies.Bytes(t))) + Lang.S("). File vào Thùng rác, lấy lại được. App nhận bài trùng theo tên, ca sĩ và độ dài, nên thư mục album nào có bài bị dọn sẽ thiếu bài đó.");
            var b2 = new List<string> { Lang.S("Thôi") }; var what = new List<List<Track>> { null }; if (same.Count > 0) { b2.Add(worse.Count > 0 ? Lang.S("Xóa cả hai loại") : Lang.S("Xóa bản dư")); what.Add(worse.Concat(same).ToList()); } if (worse.Count > 0) { b2.Add(Lang.S("Chỉ xóa bản kém hơn")); what.Add(worse); }
            Ask(Lang.S("Dọn bản thừa?"), text, null, b2.ToArray(), i => { if (i > 0) Drop(what[i]); });
        }

        void Drop(List<Track> l)
        {
            var now = NowTrack; bool busy = now != null && l.RemoveAll(t => t.Path.Equals(now.Path, StringComparison.OrdinalIgnoreCase)) > 0; l.RemoveAll(t => t.End > 0 || t.Start > 0 || lib.All.Any(x => x != t && (x.Start > 0 || x.End > 0) && x.Path == t.Path)); if (l.Count == 0) { note = busy ? Lang.S("Bản này đang phát, đổi bài rồi xóa nhé.") : Lang.S("File này chứa nhiều bài, app không xóa."); UpdateStatus(); return; }
            // The copy that takes over in playlists, queue and liked songs.
            var gone = new HashSet<string>(l.Select(t => t.Id), StringComparer.OrdinalIgnoreCase); var heir = new Dictionary<string, Track>(StringComparer.OrdinalIgnoreCase); foreach (var t in l) heir[t.Id] = CopiesOf(t).FirstOrDefault(x => !gone.Contains(x.Id)); note = Lang.S("Đang bỏ ") + l.Count + Lang.S(" file vào Thùng rác"); UpdateStatus(); IntPtr h = new System.Windows.Interop.WindowInteropHelper(w).Handle; var files = l.Select(t => t.Path).ToList();
            var th = new Thread(delegate () { if (test) { string d = Path.Combine(data, "Thung rac"); Directory.CreateDirectory(d); foreach (var f in files) File.Move(f, Path.Combine(d, Guid.NewGuid() + Path.GetFileName(f))); } else for (int i = 0; i < files.Count; i += 100) Copies.Bin(h, files.Skip(i).Take(100)); w.Dispatcher.BeginInvoke((Action)delegate { Dropped(l, heir, busy); }); }); th.SetApartmentState(ApartmentState.STA); th.IsBackground = true; th.Start();
        }
        void Dropped(List<Track> l, Dictionary<string, Track> heir, bool busy)
        {
            int asked = l.Count; l = l.Where(t => !File.Exists(t.Path)).ToList(); var gone = new HashSet<string>(l.Select(t => t.Id), StringComparer.OrdinalIgnoreCase); Track to;
            foreach (var n in lib.Lists()) { var ids = lib.ListIds(n); if (!ids.Any(gone.Contains)) continue; lib.KeepList(n, ids.Select(i => gone.Contains(i) ? heir[i] == null ? null : heir[i].Id : i).Where(i => i != null).ToList()); }
            foreach (var t in l) { to = heir[t.Id]; if (lib.Likes.Contains(t.Id)) { lib.Like(t); if (to != null && !lib.Likes.Contains(to.Id)) lib.Like(to); } }
            lock (queue) { var now = queueAt >= 0 && queueAt < queue.Count ? queue[queueAt] : null; foreach (var q in queue.Where(x => gone.Contains(x.Id)).ToList()) { to = heir[q.Id]; int a = queue.IndexOf(q), b = plain.IndexOf(q); if (to != null) { var c = to.Copy(); queue[a] = c; if (b >= 0) plain[b] = c; if (q == now) now = c; } else { queue.RemoveAt(a); if (b >= 0) plain.RemoveAt(b); } } queueAt = queue.IndexOf(now); if (queueAt < 0 && queue.Count > 0) queueAt = 0; }
            player.Requeue(); lib.Take(lib.All.Where(t => !gone.Contains(t.Id)).ToList()); lib.KeepSongs(); if (scanning) ScanAgain(); ShowCount(); KeepMusic(); note = Lang.S("Đã bỏ ") + l.Count + Lang.S(" file vào Thùng rác") + (asked > l.Count ? ", " + (asked - l.Count) + Lang.S(" file không xóa được") : "") + (busy ? Lang.S(". Bản đang phát được giữ lại") : "") + "."; UpdateStatus();
            if (view.StartsWith("same:")) { var left = SongsOf(view); if (left.Count < 2) { if (back.Count > 0) GoBack(); else Show("dupes", 0); return; } } Fill(Offset());
        }
    }
}
