// The user's music: which folders, what is in them, playlists, liked songs, how often each was played, and small covers.
// Everything it writes is in the Data folder of the app. The music itself is only read.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows.Media.Imaging;

namespace EqGon
{
    public class Library
    {
        readonly string dir; public readonly List<string> Roots = new List<string>(); public List<Track> All = new List<Track>(); Dictionary<string, Track> byId = new Dictionary<string, Track>(StringComparer.OrdinalIgnoreCase);
        public readonly HashSet<string> Likes = new HashSet<string>(StringComparer.OrdinalIgnoreCase); public readonly Dictionary<string, int> Plays = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        string At(string n) { return Path.Combine(dir, n); } string ListDir { get { return At("Playlist"); } }

        public Library(string dir)
        {
            this.dir = dir; string s = SafeFile.Read(At("nhac-thu-muc.txt")); if (s != null) Roots.AddRange(Rows(s)); ReadNet(); ReadGone(); s = SafeFile.Read(At("nhac.txt")); if (s != null) Take(Rows(s).Select(Track.FromRow).Where(t => t != null).ToList());
            s = SafeFile.Read(At("nhac-thich.txt")); if (s != null) foreach (var l in Rows(s)) Likes.Add(l); s = SafeFile.Read(At("nhac-da-nghe.txt")); int n; if (s != null) foreach (var l in Rows(s)) { int i = l.IndexOf('\t'); if (i > 0 && int.TryParse(l.Substring(0, i), out n)) Plays[l.Substring(i + 1)] = n; }
        }
        static IEnumerable<string> Rows(string s) { return s.Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l != ""); }
        void Keep(string file, IEnumerable<string> rows) { SafeFile.Write(At(file), string.Join("\r\n", rows) + "\r\n"); }
        // ---- what was found on the net, kept apart: the music files and their own tags stay as they are ----
        public class Found { public string Artist = "", Maker = "", Album = "", Genre = "", Year = "", Art = "", Asked = ""; public int No, Disc; public bool Any { get { return Artist + Maker + Album + Genre + Year + Art != "" || No > 0; } } }
        readonly Dictionary<string, Found> net = new Dictionary<string, Found>(StringComparer.OrdinalIgnoreCase); const string NetFile = "nhac-tren-mang.txt";
        void ReadNet() { string s = SafeFile.Read(At(NetFile)); int a, b; if (s != null) foreach (var r in Rows(s)) { var c = r.Split('\t'); if (c.Length == 10 && int.TryParse(c[6], out a) && int.TryParse(c[7], out b)) net[c[0]] = new Found { Artist = c[1], Maker = c[2], Album = c[3], Genre = c[4], Year = c[5], No = a, Disc = b, Art = c[8], Asked = c[9] }; } }
        public void KeepNet() { Keep(NetFile, net.Select(p => string.Join("\t", new[] { p.Key, p.Value.Artist, p.Value.Maker, p.Value.Album, p.Value.Genre, p.Value.Year, p.Value.No + "", p.Value.Disc + "", p.Value.Art, p.Value.Asked }.Select(x => x.Replace('\t', ' ').Replace('\n', ' ').Replace('\r', ' '))))); }
        public Found NetOf(Track t) { Found f; return net.TryGetValue(t.Id, out f) ? f : null; }
        public void SetNet(Track t, Found f) { Undress(t); if (f == null) net.Remove(t.Id); else net[t.Id] = f; Dress(t); }
        // Only what the file does not say itself is filled in.
        public Track Dress(Track t)
        {
            Found f; if (t == null || t.Net != 0 || !net.TryGetValue(t.Id, out f)) return t; t.Art = f.Art; if (t.Artist == "" && f.Artist != "") { t.Artist = f.Artist; t.Net |= Track.NetArtist; t.Key = null; } if (t.Genre == "" && f.Genre != "") { t.Genre = f.Genre; t.Net |= Track.NetGenre; } if (t.Year == "" && f.Year != "") { t.Year = f.Year; t.Net |= Track.NetYear; }
            if (t.Album == "" && f.Album != "") { t.Album = f.Album; t.Net |= Track.NetAlbum; if (t.AlbumArtist == "" && f.Maker != "") { t.AlbumArtist = f.Maker; t.Net |= Track.NetMaker; } } if (t.No == 0 && f.No > 0 && t.Disc == 0) { t.No = f.No; t.Disc = f.Disc; t.Net |= Track.NetNo; } return t;
        }
        void Undress(Track t) { int n = t.Net; if ((n & Track.NetArtist) != 0) { t.Artist = ""; t.Key = null; } if ((n & Track.NetMaker) != 0) t.AlbumArtist = ""; if ((n & Track.NetAlbum) != 0) t.Album = ""; if ((n & Track.NetGenre) != 0) t.Genre = ""; if ((n & Track.NetYear) != 0) t.Year = ""; if ((n & Track.NetNo) != 0) t.No = t.Disc = 0; t.Net = 0; t.Art = ""; }
        public void Redress(Track t) { Undress(t); Dress(t); }
        public void Changed() { All = All.ToList(); } // another list object: what is worked out from it is worked out again

        // ---- put out of the library by the user: never scanned in again, until taken back ----
        public readonly List<Track> Gone = new List<Track>(); public readonly List<string> GoneDirs = new List<string>(); HashSet<string> goneIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase); const string GoneFile = "nhac-bo.txt";
        void ReadGone() { string s = SafeFile.Read(At(GoneFile)); if (s != null) foreach (var r in Rows(s)) { if (r.StartsWith("dir\t")) { GoneDirs.Add(r.Substring(4)); continue; } var t = Track.FromRow(r); if (t != null) Gone.Add(Dress(t)); } Recount(); }
        void KeepGone() { Recount(); Keep(GoneFile, GoneDirs.Select(d => "dir\t" + d).Concat(Gone.Select(t => t.Row()))); }
        void Recount() { goneIds = new HashSet<string>(Gone.Select(t => t.Id), StringComparer.OrdinalIgnoreCase); }
        public Func<string, bool> Skips() { var ids = goneIds; var dirs = GoneDirs.ToList(); return p => ids.Contains(p) || dirs.Any(d => Under(p, d)); }
        public void Discard(List<Track> l) { foreach (var t in l) if (!goneIds.Contains(t.Id)) Gone.Add(t); KeepGone(); Take(All); }
        public void DiscardDir(string d) { GoneDirs.RemoveAll(x => Under(x, d) || x.Equals(d, StringComparison.OrdinalIgnoreCase)); GoneDirs.Add(d); KeepGone(); Take(All); }
        public void Restore(List<Track> l) { var ids = new HashSet<string>(l.Select(t => t.Id), StringComparer.OrdinalIgnoreCase); var back = Gone.Where(t => ids.Contains(t.Id)).ToList(); Gone.RemoveAll(t => ids.Contains(t.Id)); KeepGone(); Take(All.Concat(back).ToList()); }
        public void RestoreDir(string d) { GoneDirs.Remove(d); KeepGone(); }

        public void Take(List<Track> l) { if (goneIds.Count + GoneDirs.Count > 0) { var skip = Skips(); l = l.Where(t => !goneIds.Contains(t.Id) && !(GoneDirs.Count > 0 && skip(t.Path))).ToList(); } foreach (var t in l) Dress(t); var d = new Dictionary<string, Track>(StringComparer.OrdinalIgnoreCase); foreach (var t in l) d[t.Id] = t; byId = d; All = l; }
        public void KeepSongs() { Keep("nhac.txt", All.Select(t => t.Row())); }
        public void KeepRoots() { Keep("nhac-thu-muc.txt", Roots); }
        public void Like(Track t) { if (!Likes.Remove(t.Id)) Likes.Add(t.Id); Keep("nhac-thich.txt", Likes); }
        public void Played(Track t) { int n; Plays.TryGetValue(t.Id, out n); Plays[t.Id] = n + 1; Keep("nhac-da-nghe.txt", Plays.Select(p => p.Value + "\t" + p.Key)); }

        public Track Find(string id) { Track t; return byId.TryGetValue(id, out t) ? t : null; }
        // Also songs outside the chosen folders, as long as the file is there.
        public Track Get(string id) { var t = Find(id); if (t != null) return t; try { return id.IndexOf('|') < 0 && Tags.Kinds.Contains(Path.GetExtension(id).ToLowerInvariant()) && File.Exists(id) ? Dress(Tags.Read(id)) : null; } catch (ArgumentException) { return null; } catch (IOException) { return null; } catch (UnauthorizedAccessException) { return null; } }

        // Runs on a background thread and touches nothing here; the result is handed to Take on the window's thread. Known files are not opened again.
        public static List<Track> Scan(List<string> roots, List<Track> known, Action<int> progress, Func<bool> stop, Func<string, bool> skip = null)
        {
            var old = new Dictionary<string, Track>(StringComparer.OrdinalIgnoreCase); foreach (var t in known) if (t.End == 0 && t.Start == 0) old[t.Path] = t; var l = new List<Track>(); var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase); int n = 0;
            foreach (var root in roots)
            {
                if (!Directory.Exists(root)) { foreach (var t in known) if (Under(t.Path, root) && seen.Add(t.Id)) l.Add(t); continue; } // a drive that is not plugged in: keep what is known
                bool whole = Path.GetPathRoot(root).TrimEnd('\\').Length == root.TrimEnd('\\').Length; var todo = new Stack<string>(); todo.Push(root); while (todo.Count > 0)
                {
                    string d = todo.Pop(); FileInfo[] files; try { var i = new DirectoryInfo(d); files = i.GetFiles(); foreach (var s in i.GetDirectories()) if (!Foreign(s.FullName, s.Attributes)) todo.Push(s.FullName); } catch (UnauthorizedAccessException) { continue; } catch (IOException) { continue; }
                    var cut = new HashSet<string>(StringComparer.OrdinalIgnoreCase); foreach (var f in files.Where(x => x.Extension.Equals(".cue", StringComparison.OrdinalIgnoreCase))) { List<Track> c; try { c = Tags.Cue(f.FullName); } catch (IOException) { continue; } catch (UnauthorizedAccessException) { continue; } foreach (var t in c) { cut.Add(t.Path); if (seen.Add(t.Id)) { t.Added = f.CreationTimeUtc.Ticks; l.Add(t); } } }
                    foreach (var f in files)
                    {
                        if (stop()) return null; if (cut.Contains(f.FullName) || !Tags.Kinds.Contains(f.Extension.ToLowerInvariant()) || (skip != null && skip(f.FullName)) || !seen.Add(f.FullName)) continue; Track t; try { if (!old.TryGetValue(f.FullName, out t) || t.Pic == null || t.Stamp != f.LastWriteTimeUtc.Ticks) { t = Tags.Read(f.FullName); t.Added = f.CreationTimeUtc.Ticks; } } catch (IOException) { continue; } catch (UnauthorizedAccessException) { continue; }
                        if (whole && Effect(t)) continue; l.Add(t); if (++n % 50 == 0) progress(n);
                    }
                }
            }
            return l;
        }
        // Folders of Windows and of programs hold alert sounds, not songs. They are passed over on the way down; a folder the user chose is read whatever it is called.
        static readonly string[] Theirs = { "Windows", "Windows.old", "Program Files", "Program Files (x86)", "Program Files (Arm)", "ProgramData", "WindowsApps", "XboxGames", "PerfLogs", "Recovery", "MSOCache", "inetpub" }, Parts = { "node_modules", "site-packages", "__pycache__" };
        public static bool Foreign(string path, FileAttributes a)
        {
            if ((a & (FileAttributes.ReparsePoint | FileAttributes.System | FileAttributes.Hidden)) != 0) return true; string name = Path.GetFileName(path), up = Path.GetDirectoryName(path) ?? ""; Func<string, string, bool> same = (x, y) => x.TrimEnd('\\').Equals(y.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
            if (name.StartsWith("$") || Parts.Any(x => same(x, name)) || (same(name, "common") && same(Path.GetFileName(up), "steamapps"))) return true; if (same(up, Path.GetPathRoot(path)) && Theirs.Any(x => same(x, name))) return true;
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile); return same(up, home) && (name.StartsWith(".") || same(name, "AppData"));
        }
        // With a whole drive chosen: a few seconds of sound without artist or album is an effect or a ringtone.
        public static bool Effect(Track t) { return t.Length > 0 && t.Length < 30 && t.Artist == "" && t.Album == ""; }
        public static bool Under(string path, string root) { return path.StartsWith(root.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase); }

        // ---- playlists: ordinary .m3u8 files, so any other player can open them ----
        public List<string> Lists() { return Directory.Exists(ListDir) ? Directory.GetFiles(ListDir, "*.m3u8").Select(Path.GetFileNameWithoutExtension).OrderBy(x => x, StringComparer.CurrentCultureIgnoreCase).ToList() : new List<string>(); }
        string ListFile(string name) { return Path.Combine(ListDir, name + ".m3u8"); }
        public bool HasList(string name) { return File.Exists(ListFile(name)); }
        public static string Clean(string name) { foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, ' '); return name.Trim(' ', '.'); }
        public List<string> ListIds(string name) { string s = SafeFile.Read(ListFile(name)); return s == null ? new List<string>() : Ids(s, ListDir); }
        public void KeepList(string name, IEnumerable<string> ids) { Directory.CreateDirectory(ListDir); SafeFile.Write(ListFile(name), "#EXTM3U\r\n" + string.Join("", ids.Select(i => i.IndexOf('|') > 0 ? "#KENSI:" + i + "\r\n" + i.Substring(0, i.IndexOf('|')) + "\r\n" : i + "\r\n"))); }
        public void DropList(string name) { File.Delete(ListFile(name)); }
        public void RenameList(string a, string b) { File.Move(ListFile(a), ListFile(b)); }
        // Also reads .m3u and foobar2000's .fplite.
        public static List<string> Ids(string text, string from)
        {
            var l = new List<string>(); string cue = null; foreach (var raw in Rows(text.TrimStart('\uFEFF')))
            {
                string r = raw.Trim(); if (r.StartsWith("#KENSI:")) { cue = r.Substring(7); continue; } if (r.StartsWith("#") || r == "") continue; if (cue != null) { l.Add(cue); cue = null; continue; }
                if (r.StartsWith("file:///", StringComparison.OrdinalIgnoreCase)) try { r = new Uri(r).LocalPath; } catch (UriFormatException) { continue; } else if (r.StartsWith("file://", StringComparison.OrdinalIgnoreCase)) r = r.Substring(7); try { l.Add(Path.GetFullPath(Path.Combine(from, r))); } catch (ArgumentException) { } catch (NotSupportedException) { } catch (PathTooLongException) { }
            }
            return l;
        }

        // "Ca Sĩ Đen" is found by "ca si den".
        public static string Fold(string s) { var b = new StringBuilder(); foreach (char c in s.Normalize(NormalizationForm.FormD)) if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) b.Append(c == 'đ' || c == 'Đ' ? 'd' : char.ToLowerInvariant(c)); return b.ToString(); }
        public static string Span(double sec) { int m = (int)Math.Round(sec / 60); return m < 60 ? Math.Max(1, m) + Lang.S(" phút") : m / 60 + Lang.S(" giờ") + (m % 60 > 0 ? " " + m % 60 + Lang.S(" phút") : ""); }
    }

    // Small covers, made once and kept as files. The newest request is served first, so scrolling fast does not wait for what is already gone.
    public class Thumbs
    {
        readonly string dir; readonly Action<Action> post; readonly Dictionary<string, BitmapSource> have = new Dictionary<string, BitmapSource>(); readonly Queue<string> age = new Queue<string>(); readonly List<KeyValuePair<Track, Action>> todo = new List<KeyValuePair<Track, Action>>(); readonly Dictionary<string, List<Action>> busy = new Dictionary<string, List<Action>>(); int workers; const int Most = 260; // busy: pictures being made, with everyone who waits for them; under the lock of todo
        public Thumbs(string dir, Action<Action> post) { this.dir = dir; this.post = post; }
        // By the picture itself, so that songs with one picture share it and songs with different ones never do, whatever their tags say.
        public static string Key(Track t) { return t.Art != "" ? "net|" + t.Art : !string.IsNullOrEmpty(t.Pic) ? "pic|" + t.Pic : t.Album == "" ? t.Path : t.Folder + "|" + t.Album; }
        public string ArtDir { get { return Path.Combine(dir, "mang"); } }
        // The picture in full size: the one from the net when there is one, else the file's own.
        public byte[] Raw(Track t) { if (t.Art != "") try { return File.ReadAllBytes(Path.Combine(ArtDir, t.Art)); } catch (IOException) { } catch (UnauthorizedAccessException) { } return Tags.Cover(t); }
        // Small covers no song needs any more.
        public void Sweep(List<Track> all)
        {
            if (!Directory.Exists(dir) || all.Count == 0 || all.Any(t => t.Pic == null && t.End == 0)) return; try { var keep = new HashSet<string>(StringComparer.OrdinalIgnoreCase); foreach (var t in all.GroupBy(Key).Select(g => g.First())) { string o = OldFile(t); keep.Add(o); keep.Add(o.Substring(0, o.Length - 4) + "-480.jpg"); } foreach (var f in Directory.GetFiles(dir, "*.jpg")) if (!keep.Contains(f)) File.Delete(f); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
        // Kept 480 wide, but only as large in memory as they are shown. Those from before (320) do until larger ones are needed.
        volatile int wide = 320;
        public void Need(double pixels) { int n = Math.Min(480, (int)Math.Ceiling(pixels / 80) * 80); if (n <= wide) return; wide = n; have.Clear(); age.Clear(); }
        string OldFile(Track t) { using (var m = MD5.Create()) return Path.Combine(dir, BitConverter.ToString(m.ComputeHash(Encoding.UTF8.GetBytes(Key(t).ToLowerInvariant()))).Replace("-", "") + ".jpg"); }
        public string FileOf(Track t) { string old = OldFile(t), f = old.Substring(0, old.Length - 4) + "-480.jpg"; return wide <= 320 && !File.Exists(f) && File.Exists(old) ? old : f; }

        // On the window's thread. Null while it is still being fetched (ready is called then) and when there is none.
        public BitmapSource Get(Track t, Action ready)
        {
            BitmapSource b; if (have.TryGetValue(Key(t), out b)) return b; lock (todo) { todo.Add(new KeyValuePair<Track, Action>(t, ready)); if (todo.Count > 120) todo.RemoveAt(0); if (workers < 2) { workers++; ThreadPool.QueueUserWorkItem(delegate { Work(); }); } } return null;
        }
        void Work()
        {
            while (true)
            {
                KeyValuePair<Track, Action> j; string k; List<Action> wait; lock (todo)
                {
                    if (todo.Count == 0) { workers--; return; } j = todo[todo.Count - 1]; todo.RemoveAt(todo.Count - 1); k = Key(j.Key); if (busy.TryGetValue(k, out wait)) { wait.Add(j.Value); continue; } busy[k] = wait = new List<Action> { j.Value }; // songs of one album ask together; the picture is made once for all of them
                }
                var b = Make(j.Key); lock (todo) busy.Remove(k);
                post(delegate { BitmapSource was; if (!have.TryGetValue(k, out was)) { have[k] = b; age.Enqueue(k); if (age.Count > Most) have.Remove(age.Dequeue()); } else if (was == null) have[k] = b; foreach (var a in wait) a(); });
            }
        }
        // The song that starts to play asks for its picture on a thread of its own, so a file can be taken for a moment: then once more.
        public BitmapSource Make(Track t) { for (int i = 0; ; i++) try { return MakeOnce(t); } catch (IOException) { if (i == 3) return null; Thread.Sleep(15 << i); } catch (UnauthorizedAccessException) { if (i == 3) return null; Thread.Sleep(15 << i); } }
        BitmapSource MakeOnce(Track t)
        {
            try
            {
                string f = FileOf(t); int now = wide; if (File.Exists(f)) return Small(File.ReadAllBytes(f), now); var raw = Raw(t); if (raw == null) return null; var b = Small(raw, 480); Directory.CreateDirectory(dir);
                var e = new JpegBitmapEncoder { QualityLevel = 90 }; e.Frames.Add(BitmapFrame.Create(b)); using (var m = new MemoryStream()) { e.Save(m); string tmp = f + "." + Thread.CurrentThread.ManagedThreadId; File.WriteAllBytes(tmp, m.ToArray()); if (File.Exists(f)) File.Delete(tmp); else File.Move(tmp, f); } string was = OldFile(t); if (File.Exists(was)) File.Delete(was); return now < 480 ? Small(File.ReadAllBytes(f), now) : b;
            }
            catch (IOException) { throw; } catch (UnauthorizedAccessException) { throw; }
            catch (Exception) { return null; } // a picture that cannot be read counts as none
        }
        static BitmapSource Small(byte[] raw, int width) { var i = new BitmapImage(); i.BeginInit(); i.CacheOption = BitmapCacheOption.OnLoad; i.CreateOptions = BitmapCreateOptions.IgnoreColorProfile; if (width > 0) i.DecodePixelWidth = width; i.StreamSource = new MemoryStream(raw); i.EndInit(); i.Freeze(); return i; }
    }
}
