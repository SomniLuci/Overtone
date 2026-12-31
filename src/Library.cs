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
            this.dir = dir; string s = SafeFile.Read(At("nhac-thu-muc.txt")); if (s != null) Roots.AddRange(Rows(s)); s = SafeFile.Read(At("nhac.txt")); if (s != null) Take(Rows(s).Select(Track.FromRow).Where(t => t != null).ToList());
            s = SafeFile.Read(At("nhac-thich.txt")); if (s != null) foreach (var l in Rows(s)) Likes.Add(l); s = SafeFile.Read(At("nhac-da-nghe.txt")); int n; if (s != null) foreach (var l in Rows(s)) { int i = l.IndexOf('\t'); if (i > 0 && int.TryParse(l.Substring(0, i), out n)) Plays[l.Substring(i + 1)] = n; }
        }
        static IEnumerable<string> Rows(string s) { return s.Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l != ""); }
        void Keep(string file, IEnumerable<string> rows) { SafeFile.Write(At(file), string.Join("\r\n", rows) + "\r\n"); }
        public void Take(List<Track> l) { var d = new Dictionary<string, Track>(StringComparer.OrdinalIgnoreCase); foreach (var t in l) d[t.Id] = t; byId = d; All = l; }
        public void KeepSongs() { Keep("nhac.txt", All.Select(t => t.Row())); }
        public void KeepRoots() { Keep("nhac-thu-muc.txt", Roots); }
        public void Like(Track t) { if (!Likes.Remove(t.Id)) Likes.Add(t.Id); Keep("nhac-thich.txt", Likes); }
        public void Played(Track t) { int n; Plays.TryGetValue(t.Id, out n); Plays[t.Id] = n + 1; Keep("nhac-da-nghe.txt", Plays.Select(p => p.Value + "\t" + p.Key)); }

        public Track Find(string id) { Track t; return byId.TryGetValue(id, out t) ? t : null; }
        // Also songs outside the chosen folders, as long as the file is there.
        public Track Get(string id) { var t = Find(id); if (t != null) return t; try { return id.IndexOf('|') < 0 && Tags.Kinds.Contains(Path.GetExtension(id).ToLowerInvariant()) && File.Exists(id) ? Tags.Read(id) : null; } catch (ArgumentException) { return null; } catch (IOException) { return null; } catch (UnauthorizedAccessException) { return null; } }

        // Runs on a background thread and touches nothing here; the result is handed to Take on the window's thread. Known files are not opened again.
        public static List<Track> Scan(List<string> roots, List<Track> known, Action<int> progress, Func<bool> stop)
        {
            var old = new Dictionary<string, Track>(StringComparer.OrdinalIgnoreCase); foreach (var t in known) if (t.End == 0 && t.Start == 0) old[t.Path] = t; var l = new List<Track>(); var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase); int n = 0;
            foreach (var root in roots)
            {
                if (!Directory.Exists(root)) { foreach (var t in known) if (Under(t.Path, root) && seen.Add(t.Id)) l.Add(t); continue; } // a drive that is not plugged in: keep what is known
                var todo = new Stack<string>(); todo.Push(root); while (todo.Count > 0)
                {
                    string d = todo.Pop(); FileInfo[] files; try { var i = new DirectoryInfo(d); files = i.GetFiles(); foreach (var s in i.GetDirectories()) if ((s.Attributes & (FileAttributes.ReparsePoint | FileAttributes.System)) == 0 && !s.Name.StartsWith("$")) todo.Push(s.FullName); } catch (UnauthorizedAccessException) { continue; } catch (IOException) { continue; }
                    var cut = new HashSet<string>(StringComparer.OrdinalIgnoreCase); foreach (var f in files.Where(x => x.Extension.Equals(".cue", StringComparison.OrdinalIgnoreCase))) { List<Track> c; try { c = Tags.Cue(f.FullName); } catch (IOException) { continue; } catch (UnauthorizedAccessException) { continue; } foreach (var t in c) { cut.Add(t.Path); if (seen.Add(t.Id)) { t.Added = f.CreationTimeUtc.Ticks; l.Add(t); } } }
                    foreach (var f in files)
                    {
                        if (stop()) return null; if (cut.Contains(f.FullName) || !Tags.Kinds.Contains(f.Extension.ToLowerInvariant()) || !seen.Add(f.FullName)) continue; Track t; try { if (!old.TryGetValue(f.FullName, out t) || t.Stamp != f.LastWriteTimeUtc.Ticks) { t = Tags.Read(f.FullName); t.Added = f.CreationTimeUtc.Ticks; } } catch (IOException) { continue; } catch (UnauthorizedAccessException) { continue; }
                        l.Add(t); if (++n % 50 == 0) progress(n);
                    }
                }
            }
            return l;
        }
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
        readonly string dir; readonly Action<Action> post; readonly Dictionary<string, BitmapSource> have = new Dictionary<string, BitmapSource>(); readonly Queue<string> age = new Queue<string>(); readonly List<KeyValuePair<Track, Action>> todo = new List<KeyValuePair<Track, Action>>(); int workers; const int Most = 260;
        public Thumbs(string dir, Action<Action> post) { this.dir = dir; this.post = post; }
        public static string Key(Track t) { return t.Album == "" ? t.Path : t.Folder + "|" + t.Album; }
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
                KeyValuePair<Track, Action> j; lock (todo) { if (todo.Count == 0) { workers--; return; } j = todo[todo.Count - 1]; todo.RemoveAt(todo.Count - 1); } var b = Make(j.Key); string k = Key(j.Key);
                post(delegate { if (!have.ContainsKey(k)) { have[k] = b; age.Enqueue(k); if (age.Count > Most) have.Remove(age.Dequeue()); } j.Value(); });
            }
        }
        public BitmapSource Make(Track t)
        {
            try
            {
                string f = FileOf(t); int now = wide; if (File.Exists(f)) return Small(File.ReadAllBytes(f), now); var raw = Tags.Cover(t); if (raw == null) return null; var b = Small(raw, 480); Directory.CreateDirectory(dir);
                var e = new JpegBitmapEncoder { QualityLevel = 90 }; e.Frames.Add(BitmapFrame.Create(b)); using (var m = new MemoryStream()) { e.Save(m); string tmp = f + "." + Thread.CurrentThread.ManagedThreadId; File.WriteAllBytes(tmp, m.ToArray()); if (File.Exists(f)) File.Delete(tmp); else File.Move(tmp, f); } string was = OldFile(t); if (File.Exists(was)) File.Delete(was); return now < 480 ? Small(File.ReadAllBytes(f), now) : b;
            }
            catch (Exception) { return null; } // a picture that cannot be read counts as none
        }
        static BitmapSource Small(byte[] raw, int width) { var i = new BitmapImage(); i.BeginInit(); i.CacheOption = BitmapCacheOption.OnLoad; i.CreateOptions = BitmapCreateOptions.IgnoreColorProfile; if (width > 0) i.DecodePixelWidth = width; i.StreamSource = new MemoryStream(raw); i.EndInit(); i.Freeze(); return i; }
    }
}
