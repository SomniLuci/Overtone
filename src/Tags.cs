// Title, artist, cover and length out of music files, read here so that nothing else has to be installed. Files are never changed.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace EqGon
{
    public class Track
    {
        public string Path = "", Title = "", Artist = "", AlbumArtist = "", Album = "", Genre = "", Year = ""; public int No, Disc, Rate, Bits; public double Length, Start, End; public long Stamp, Added, Size = -1; public string Key, Pic, Art = ""; public int Net; // Start, End: part of a file, from a cue sheet
        // Pic: which picture the file carries, "" = none, null = not looked at yet. Art: a picture from the net used instead. Net: what came from the net, see Library.Dress.
        public const int NetArtist = 1, NetMaker = 2, NetAlbum = 4, NetGenre = 8, NetYear = 16, NetNo = 32;
        string Own(int what, string v) { return (Net & what) != 0 ? "" : v; }
        public string Id { get { return Start > 0 || End > 0 ? Path + "|" + Num.S(Start) : Path; } }
        public Track Copy() { return (Track)MemberwiseClone(); }
        public string By { get { return AlbumArtist != "" ? AlbumArtist : Artist; } }
        public string Folder { get { return System.IO.Path.GetDirectoryName(Path); } }
        public string Kind { get { return System.IO.Path.GetExtension(Path).TrimStart('.').ToUpperInvariant(); } }
        public string Song { get { return "Kensi\n" + Title + "\n" + Own(NetArtist, Artist) + "\n" + Own(NetAlbum, Album); } } // the form the rest of the app knows songs in; "Kensi" is the old name, kept because saved lyric shifts carry it
        public string Quality { get { return Kind + (Bits > 1 ? " " + Bits + "/" : " ") + Num.S(Math.Round(Rate / 1000.0, 1)); } }

        // Lossless: nothing thrown away. Hi-Res: lossless with 24 bits or more, above 48 kHz, or DSD.
        public bool Whole { get { string k = Kind; return Bits > 0 || k == "FLAC" || k == "WAV" || k == "AIF" || k == "AIFF"; } } // lossy files carry no bit depth
        public bool HiRes { get { return Whole && (Bits == 1 || Bits >= 24 || Rate > 48000); } }
        public string Grade { get { return HiRes ? "Hi-Res" : Whole ? "Lossless" : ""; } }

        // What the file itself says, never what came from the net.
        public string Row() { return string.Join("\t", new[] { Path, Title, Own(NetArtist, Artist), Own(NetMaker, AlbumArtist), Own(NetAlbum, Album), Own(NetGenre, Genre), Own(NetYear, Year), ((Net & NetNo) != 0 ? 0 : No) + "", ((Net & NetNo) != 0 ? 0 : Disc) + "", Rate + "", Bits + "", Num.S(Length), Num.S(Start), Num.S(End), Stamp + "", Added + "", Pic ?? "?" }.Select(s => s.Replace('\t', ' ').Replace('\n', ' ').Replace('\r', ' '))); }
        public static Track FromRow(string row)
        {
            var a = row.Split('\t'); if (a.Length != 16 && a.Length != 17) return null; var t = new Track { Pic = a.Length == 17 && a[16] != "?" ? a[16] : null, Path = a[0], Title = a[1], Artist = a[2], AlbumArtist = a[3], Album = a[4], Genre = a[5], Year = a[6] }; double l, s, e;
            return int.TryParse(a[7], out t.No) && int.TryParse(a[8], out t.Disc) && int.TryParse(a[9], out t.Rate) && int.TryParse(a[10], out t.Bits) && Num.Try(a[11], out l) && Num.Try(a[12], out s) && Num.Try(a[13], out e) && long.TryParse(a[14], out t.Stamp) && long.TryParse(a[15], out t.Added) ? With(t, l, s, e) : null;
        }
        static Track With(Track t, double l, double s, double e) { t.Length = l; t.Start = s; t.End = e; return t; }
    }

    public static class Tags
    {
        public static readonly string[] Kinds = { ".flac", ".mp3", ".m4a", ".wav", ".aif", ".aiff", ".dsf", ".dff", ".aac", ".wma", ".ogg", ".opus" };
        class Raw { public readonly Dictionary<string, string> D = new Dictionary<string, string>(); public byte[] Cover; public string Words, Mark; public bool Pic; public Raw Old; public void Put(string k, string v) { v = (v ?? "").Trim('\0', ' ', '\r', '\n'); if (v != "") { string o; D[k] = D.TryGetValue(k, out o) && (k == "artist") && o != v ? o + ", " + v : D.ContainsKey(k) ? D[k] : v; } } public string Of(string k) { string v; return D.TryGetValue(k, out v) ? v : ""; } }

        // Tells pictures apart by their size and their beginning, so that the whole picture need not be read.
        static string MarkOf(byte[] b, int at, long size) { ulong h = 14695981039346656037; int end = (int)Math.Min(b.Length, at + Math.Min(size, 8192)); for (int i = at; i < end; i++) h = (h ^ b[i]) * 1099511628211; return size.ToString("x") + "-" + h.ToString("x16"); }

        public static Track Read(string path)
        {
            var t = new Track { Path = path, Stamp = File.GetLastWriteTimeUtc(path).Ticks }; var r = new Raw(); try { Look(path, t, r); } catch (IOException) { } catch (ArgumentException) { } catch (IndexOutOfRangeException) { } catch (OverflowException) { } catch (UnauthorizedAccessException) { } // a broken tag still leaves the file name
            if (r.Old != null) foreach (var o in r.Old.D) if (Mend(r.Of(o.Key)) == "") r.D[o.Key] = o.Value; // the old kind of tag in a WAV file knows no foreign letters: it only fills gaps
            t.Title = Mend(r.Of("title")); t.Artist = Mend(r.Of("artist")); t.AlbumArtist = Mend(r.Of("albumartist")); t.Album = Mend(r.Of("album")); t.Genre = Mend(r.Of("genre")); t.Pic = r.Mark ?? ""; t.No = First(r.Of("no")); t.Disc = First(r.Of("disc")); var y = Regex.Match(r.Of("year"), @"\d{4}"); t.Year = y.Success ? y.Value : "";
            if (t.Title == "")
            {
                string n = Path.GetFileNameWithoutExtension(path).Replace('_', ' ').Trim(); var m = Regex.Match(n, @"^(\d{1,3})\s*[.\-)]?\s+(.+)$"); if (m.Success && n.Length > 4) { if (t.No == 0) t.No = First(m.Groups[1].Value); n = m.Groups[2].Value.TrimStart('-', ' '); }
                int d = n.IndexOf(" - "); if (d > 0 && t.Artist == "") { t.Artist = n.Substring(0, d).Trim(); n = n.Substring(d + 3).Trim(); } t.Title = n;
            }
            return t;
        }
        // Some programs write a question mark for every letter they do not know, so that a Japanese title becomes ??????. Such parts say nothing; question marks after words are left alone.
        static readonly Regex Lost = new Regex(@"(^|[,;/(\[（])\s*\?{2,}(?=[\s,;/)\]）]|$)"), Hollow = new Regex(@"[(\[（]\s*[)\]）]");
        public static string Mend(string s) { if (!s.Contains("??")) return s; string o = Lost.Replace(s, "$1"); if (o == s) return s; o = Hollow.Replace(o, "").Trim(' ', ',', ';', '/', '-'); var m = Regex.Match(o, @"^[(\[（]([^()\[\]（）]+)[)\]）]$"); return m.Success ? m.Groups[1].Value.Trim() : o; }
        static int First(string s) { var m = Regex.Match(s, @"\d+"); int v; return m.Success && int.TryParse(m.Value, out v) ? v : 0; }

        // The picture inside the file, or one lying next to it.
        public static byte[] Cover(Track t)
        {
            var r = new Raw { Pic = true }; try { Look(t.Path, new Track(), r); if (r.Cover != null && r.Cover.Length > 100) return r.Cover; } catch (Exception) { } // any broken file may fail in its own way
            try
            {
                var all = Directory.GetFiles(t.Folder).Where(f => Regex.IsMatch(f, @"\.(jpe?g|png|webp)$", RegexOptions.IgnoreCase)).ToList(); if (all.Count == 0) return null;
                string mine = Path.GetFileNameWithoutExtension(t.Path); var own = all.FirstOrDefault(x => Path.GetFileNameWithoutExtension(x).Equals(mine, StringComparison.OrdinalIgnoreCase)); if (own != null) return File.ReadAllBytes(own);
                foreach (var n in new[] { "cover", "folder", "front", "album" }) { var f = all.FirstOrDefault(x => Path.GetFileNameWithoutExtension(x).IndexOf(n, StringComparison.OrdinalIgnoreCase) >= 0); if (f != null) return File.ReadAllBytes(f); } return all.Count <= 2 && Directory.GetFiles(t.Folder).Count(x => Kinds.Contains(Path.GetExtension(x).ToLowerInvariant())) <= 40 ? File.ReadAllBytes(all[0]) : null; // in a folder with hundreds of songs a stray picture belongs to none of them
            }
            catch (IOException) { return null; } catch (UnauthorizedAccessException) { return null; }
        }

        // Words with times from an .lrc file next to the song or from its tag.
        public static List<LyricLine> Words(Track t)
        {
            try { string f = Path.ChangeExtension(t.Path, ".lrc"); if (t.End == 0 && File.Exists(f)) { var l = Lyrics.Read(Text(File.ReadAllBytes(f))); if (l.Count > 1) return l; } var r = new Raw(); Look(t.Path, new Track(), r); var k = Lyrics.Read(r.Words); return k.Count > 1 ? k : null; } catch (Exception) { return null; }
        }

        public static string Text(byte[] b)
        {
            if (b.Length > 2 && b[0] == 0xEF && b[1] == 0xBB) return Encoding.UTF8.GetString(b, 3, b.Length - 3); if (b.Length > 1 && b[0] == 0xFF && b[1] == 0xFE) return Encoding.Unicode.GetString(b, 2, b.Length - 2); if (b.Length > 1 && b[0] == 0xFE && b[1] == 0xFF) return Encoding.BigEndianUnicode.GetString(b, 2, b.Length - 2);
            try { return new UTF8Encoding(false, true).GetString(b); } catch (ArgumentException) { return Encoding.Default.GetString(b); }
        }

        static byte[] Take(Stream s, long n) { if (n < 0 || n > 60000000 || s.Position + n > s.Length) throw new IOException(); var b = new byte[n]; int g = 0, k; while (g < n && (k = s.Read(b, g, (int)n - g)) > 0) g += k; return b; }
        static long Big(byte[] b, int i, int n) { long v = 0; for (int k = 0; k < n; k++) v = v << 8 | b[i + k]; return v; }
        static string Id(byte[] b, int i) { return Encoding.GetEncoding(28591).GetString(b, i, 4); }

        static void Look(string path, Track t, Raw r)
        {
            using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 16384))
            {
                var h = Take(f, Math.Min(12, f.Length)); if (h.Length < 12) return; long skip = 0; if (h[0] == 'I' && h[1] == 'D' && h[2] == '3') { skip = 10 + Safe(h, 6) + ((h[5] & 16) != 0 ? 10 : 0); f.Position = 0; Id3(Take(f, skip), r); f.Position = skip; h = Take(f, Math.Min(12, f.Length - skip)); } string id = h.Length < 4 ? "" : Id(h, 0);
                if (id == "fLaC") { f.Position = skip + 4; Flac(f, t, r); }
                else if (h.Length == 12 && Id(h, 4) == "ftyp") { f.Position = 0; Mp4(f, f.Length, t, r, ""); }
                else if (id == "RIFF" || id == "FORM") Chunks(f, id == "FORM", t, r);
                else if (id == "DSD ") { f.Position = 0; var d = Take(f, 80); t.Bits = 1; t.Rate = BitConverter.ToInt32(d, 56); t.Length = BitConverter.ToInt64(d, 64) / (double)Math.Max(1, t.Rate); long at = BitConverter.ToInt64(d, 20); if (at > 0 && at < f.Length) { f.Position = at; Id3(Take(f, f.Length - at), r); } }
                else if (id == "FRM8") Dff(f, t, r);
                else if (path.EndsWith(".mp3", StringComparison.OrdinalIgnoreCase)) { f.Position = skip; Mp3(f, t); if (r.D.Count == 0 && f.Length > 128) { f.Position = f.Length - 128; var o = Take(f, 128); if (o[0] == 'T' && o[1] == 'A' && o[2] == 'G') { Func<int, int, string> s = (i, n) => Encoding.Default.GetString(o, i, n).Split('\0')[0]; r.Put("title", s(3, 30)); r.Put("artist", s(33, 30)); r.Put("album", s(63, 30)); r.Put("year", s(93, 4)); } } }
                if (t.Length <= 0 && !r.Pic && t.Path != "") try { using (var s = Source.Open(t)) { t.Length = s.Length; t.Rate = s.Rate; } } catch (Exception) { } // the decoder knows
            }
        }

        static void Vorbis(byte[] b, Raw r)
        {
            int p = 4 + BitConverter.ToInt32(b, 0), n = BitConverter.ToInt32(b, p); p += 4; for (int i = 0; i < n && p + 4 <= b.Length; i++)
            {
                int k = BitConverter.ToInt32(b, p); p += 4; if (k < 0 || p + k > b.Length) break; string s = Encoding.UTF8.GetString(b, p, Math.Min(k, 400000)); p += k; int e = s.IndexOf('='); if (e < 1) continue; string key = s.Substring(0, e).ToUpperInvariant().Replace(" ", ""), v = s.Substring(e + 1);
                if (key == "TITLE" || key == "ARTIST" || key == "ALBUM" || key == "ALBUMARTIST" || key == "GENRE") r.Put(key.ToLowerInvariant(), v); else if (key == "TRACKNUMBER") r.Put("no", v); else if (key == "DISCNUMBER") r.Put("disc", v); else if (key == "DATE" || key == "YEAR") r.Put("year", v); else if (key == "LYRICS" || key == "SYNCEDLYRICS" || key == "UNSYNCEDLYRICS") { if (r.Words == null || v.Contains("[0")) r.Words = v; }
            }
        }
        static void Flac(FileStream f, Track t, Raw r)
        {
            while (true)
            {
                var h = Take(f, 4); int kind = h[0] & 127; long n = Big(h, 1, 3), at = f.Position; if (kind == 0) { var b = Take(f, n); long v = Big(b, 10, 8); t.Rate = (int)(v >> 44 & 0xFFFFF); t.Bits = (int)(v >> 36 & 31) + 1; t.Length = (v & 0xFFFFFFFFFL) / (double)Math.Max(1, t.Rate); } else if (kind == 4) Vorbis(Take(f, n), r);
                else if (kind == 6 && !r.Pic) { var b = Take(f, Math.Min(n, 65536)); long type = Big(b, 0, 4); int p = 8 + (int)Big(b, 4, 4); p += 4 + (int)Big(b, p, 4) + 16; long k = Big(b, p, 4); if (k > 100 && (r.Mark == null || type == 3)) r.Mark = MarkOf(b, p + 4, k); }
                else if (kind == 6) { var b = Take(f, n); long type = Big(b, 0, 4); int p = 8 + (int)Big(b, 4, 4); p += 4 + (int)Big(b, p, 4) + 16; int k = (int)Big(b, p, 4); if (p + 4 + k <= b.Length && (r.Cover == null || type == 3)) r.Cover = b.Skip(p + 4).Take(k).ToArray(); }
                f.Position = at + n; if ((h[0] & 128) != 0) break;
            }
        }

        static int Safe(byte[] b, int i) { return (b[i] & 127) << 21 | (b[i + 1] & 127) << 14 | (b[i + 2] & 127) << 7 | b[i + 3] & 127; }
        static byte[] Undo(byte[] b, int from) { var o = new List<byte>(b.Length); for (int i = 0; i < b.Length; i++) { o.Add(b[i]); if (i >= from && b[i] == 255 && i + 1 < b.Length && b[i + 1] == 0) i++; } return o.ToArray(); }
        static string Str(byte[] b, int i, int n, int enc) { if (n <= 0) return ""; if (enc == 1) return n > 1 && b[i] == 0xFE && b[i + 1] == 0xFF ? Encoding.BigEndianUnicode.GetString(b, i + 2, n - 2) : n > 1 && b[i] == 0xFF && b[i + 1] == 0xFE ? Encoding.Unicode.GetString(b, i + 2, n - 2) : Encoding.Unicode.GetString(b, i, n); return enc == 2 ? Encoding.BigEndianUnicode.GetString(b, i, n) : enc == 3 ? Encoding.UTF8.GetString(b, i, n) : Encoding.Default.GetString(b, i, n); }
        static int Zero(byte[] b, int i, int end, int enc) { if (enc == 1 || enc == 2) { for (; i + 1 < end; i += 2) if (b[i] == 0 && b[i + 1] == 0) return i + 2; } else for (; i < end; i++) if (b[i] == 0) return i + 1; return end; } // just behind the end of a string
        static readonly Dictionary<string, string> Frames = new Dictionary<string, string> { { "TIT2", "title" }, { "TT2", "title" }, { "TPE1", "artist" }, { "TP1", "artist" }, { "TPE2", "albumartist" }, { "TP2", "albumartist" }, { "TALB", "album" }, { "TAL", "album" }, { "TCON", "genre" }, { "TCO", "genre" }, { "TRCK", "no" }, { "TRK", "no" }, { "TPOS", "disc" }, { "TPA", "disc" }, { "TDRC", "year" }, { "TYER", "year" }, { "TYE", "year" } };
        static void Id3(byte[] b, Raw r)
        {
            if (b.Length < 20 || b[0] != 'I' || b[1] != 'D') return; int v = b[3], end = Math.Min(b.Length, 10 + Safe(b, 6)), p = 10; if ((b[5] & 128) != 0 && v < 4) { b = Undo(b, 10); end = Math.Min(end, b.Length); } if ((b[5] & 64) != 0 && v > 2) p += v == 4 ? Safe(b, 10) : (int)Big(b, 10, 4) + 4; int head = v == 2 ? 6 : 10;
            while (p + head < end && b[p] != 0)
            {
                string id = Encoding.ASCII.GetString(b, p, v == 2 ? 3 : 4); int n = v == 2 ? (int)Big(b, p + 3, 3) : v == 4 ? Safe(b, p + 4) : (int)Big(b, p + 4, 4), flag = v == 2 ? 0 : b[p + 9], q = p + head; if (n <= 0 || q + n > end) break; p = q + n; var d = b; int stop = q + n;
                if (v == 4 && (flag & 3) != 0) { if ((flag & 1) != 0) q += 4; if ((flag & 2) != 0) { d = Undo(b.Skip(q).Take(stop - q).ToArray(), 0); q = 0; stop = d.Length; } } int enc = d[q]; string name;
                if (Frames.TryGetValue(id, out name)) { string s = Str(d, q + 1, stop - q - 1, enc).TrimEnd('\0').Replace("\0", ", "); if (name == "genre") s = Regex.Replace(s, @"^\(\d+\)(?=.)", ""); r.Put(name, s); }
                else if (id == "APIC" || id == "PIC") { int z = id == "PIC" ? q + 4 : Zero(d, q + 1, stop, 0), type = d[z]; z = Zero(d, z + 1, stop, enc); if (!r.Pic) { if (stop - z > 100 && (r.Mark == null || type == 3)) r.Mark = MarkOf(d, z, stop - z); } else if (r.Cover == null || type == 3) r.Cover = d.Skip(z).Take(stop - z).ToArray(); }
                else if (id == "USLT" || id == "ULT") { int z = Zero(d, q + 4, stop, enc); r.Words = Str(d, z, stop - z, enc); }
            }
        }

        static readonly int[] Kbps1 = { 0, 32, 40, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320 }, Kbps2 = { 0, 8, 16, 24, 32, 40, 48, 56, 64, 80, 96, 112, 128, 144, 160 }, Rates = { 44100, 48000, 32000 };
        static void Mp3(FileStream f, Track t)
        {
            long from = f.Position; var b = Take(f, Math.Min(65536, f.Length - from)); for (int i = 0; i + 200 < b.Length; i++)
            {
                if (b[i] != 255 || (b[i + 1] & 0xE6) != 0xE2) continue; int ver = b[i + 1] >> 3 & 3, br = b[i + 2] >> 4, sr = b[i + 2] >> 2 & 3; if (ver == 1 || br == 0 || br == 15 || sr == 3) continue; bool one = ver == 3; int kbps = (one ? Kbps1 : Kbps2)[br], rate = Rates[sr] / (one ? 1 : ver == 2 ? 2 : 4), per = one ? 1152 : 576, size = per / 8 * kbps * 1000 / rate + (b[i + 2] >> 1 & 1);
                if (i + size + 1 < b.Length && (b[i + size] != 255 || (b[i + size + 1] & 0xE0) != 0xE0)) continue; t.Rate = rate; bool mono = b[i + 3] >> 6 == 3; int x = i + 4 + (one ? (mono ? 17 : 32) : (mono ? 9 : 17)); string tag = Id(b, x); long frames = (tag == "Xing" || tag == "Info") && (b[x + 7] & 1) != 0 ? Big(b, x + 8, 4) : Id(b, i + 36) == "VBRI" ? Big(b, i + 50, 4) : 0;
                t.Length = frames > 0 ? frames * (double)per / rate : (f.Length - from - i) * 8.0 / (kbps * 1000); return;
            }
        }

        static void Mp4(FileStream f, long end, Track t, Raw r, string within)
        {
            while (f.Position + 8 <= end)
            {
                long at = f.Position; var h = Take(f, 8); long n = Big(h, 0, 4); string id = Id(h, 4); int head = 8; if (n == 1) { n = Big(Take(f, 8), 0, 8); head = 16; } else if (n == 0) n = end - at; if (n < head || at + n > end) return; long stop = at + n;
                if (id == "moov" || id == "udta" || id == "ilst" || id == "trak" || id == "mdia" || id == "minf" || id == "stbl") Mp4(f, stop, t, r, id); else if (id == "meta") { f.Position += 4; Mp4(f, stop, t, r, id); }
                else if (id == "mvhd") { var b = Take(f, Math.Min(n - head, 40)); int s = b[0] == 1 ? 20 : 12; t.Length = Big(b, s + 4, b[0] == 1 ? 8 : 4) / (double)Math.Max(1, Big(b, s, 4)); }
                else if (id == "stsd" && t.Rate == 0) { var b = Take(f, Math.Min(n - head, 80)); if (b.Length > 44) { string c = Id(b, 12); if (c == "mp4a" || c == "alac") { t.Rate = (int)Big(b, 40, 2); if (c == "alac") { t.Bits = (int)Big(b, 34, 2); int k = 44; if (k + 36 <= b.Length && Id(b, k + 4) == "alac") { t.Bits = b[k + 17]; t.Rate = (int)Big(b, k + 32, 4); } } } } }
                else if (within == "ilst" && id == "covr" && !r.Pic) { var b = Take(f, Math.Min(n - head, 16 + 8192)); if (b.Length > 16 && Id(b, 4) == "data" && Big(b, 0, 4) > 116) r.Mark = MarkOf(b, 16, Big(b, 0, 4) - 16); }
                else if (within == "ilst")
                {
                    string key = id == "\u00A9nam" ? "title" : id == "\u00A9ART" ? "artist" : id == "aART" ? "albumartist" : id == "\u00A9alb" ? "album" : id == "\u00A9gen" ? "genre" : id == "\u00A9day" ? "year" : id == "trkn" ? "no" : id == "disk" ? "disc" : id == "\u00A9lyr" ? "words" : id == "covr" && r.Pic ? "covr" : null;
                    if (key != null) { var b = Take(f, n - head); int k = (int)Big(b, 0, 4); if (k > 16 && k <= b.Length && Id(b, 4) == "data") { if (key == "covr") r.Cover = b.Skip(16).Take(k - 16).ToArray(); else if (key == "no" || key == "disc") r.Put(key, Big(b, 18, 2) + ""); else { string s = Encoding.UTF8.GetString(b, 16, k - 16); if (key == "words") r.Words = s; else r.Put(key, s); } } }
                }
                f.Position = stop;
            }
        }

        static void Chunks(FileStream f, bool big, Track t, Raw r)
        {
            f.Position = 12; long bytes = 0; int per = 0; while (f.Position + 8 <= f.Length)
            {
                var h = Take(f, 8); string id = Id(h, 0); long n = big ? Big(h, 4, 4) : BitConverter.ToUInt32(h, 4), at = f.Position; n = Math.Min(n, f.Length - at);
                if (id == "fmt ") { var b = Take(f, Math.Min(n, 40)); t.Rate = BitConverter.ToInt32(b, 4); per = BitConverter.ToInt32(b, 8); t.Bits = BitConverter.ToUInt16(b, 14); }
                else if (id == "COMM") { var b = Take(f, Math.Min(n, 18)); int ch = (int)Big(b, 0, 2); t.Bits = (int)Big(b, 6, 2); t.Rate = (int)Math.Round(Big(b, 10, 4) * Math.Pow(2, ((b[8] & 127) << 8 | b[9]) - 16414)); t.Length = Big(b, 2, 4) / (double)Math.Max(1, t.Rate); }
                else if (id == "data") bytes = n; else if (id == "id3 " || id == "ID3 ") Id3(Take(f, n), r);
                else if (id == "LIST" && n > 4) { var b = Take(f, n); var old = r.Old ?? (r.Old = new Raw()); if (Id(b, 0) == "INFO") for (int p = 4; p + 8 <= b.Length;) { string k = Id(b, p); int m = BitConverter.ToInt32(b, p + 4); if (m < 0 || p + 8 + m > b.Length) break; string v = Text(b.Skip(p + 8).Take(m).ToArray()).TrimEnd('\0'); if (k == "INAM") old.Put("title", v); else if (k == "IART") old.Put("artist", v); else if (k == "IPRD") old.Put("album", v); else if (k == "ICRD") old.Put("year", v); else if (k == "ITRK") old.Put("no", v); p += 8 + m + (m & 1); } }
                f.Position = at + n + (n & 1);
            }
            if (bytes > 0 && per > 0) t.Length = bytes / (double)per;
        }
        static void Dff(FileStream f, Track t, Raw r)
        {
            f.Position = 16; int ch = 2; t.Bits = 1; while (f.Position + 12 <= f.Length)
            {
                var h = Take(f, 12); string id = Id(h, 0); long n = Big(h, 4, 8), at = f.Position; if (n < 0 || at + n > f.Length) n = f.Length - at;
                if (id == "PROP") { var b = Take(f, n); for (int p = 4; p + 12 <= b.Length;) { string k = Id(b, p); long m = Big(b, p + 4, 8); if (k == "FS  ") t.Rate = (int)Big(b, p + 12, 4); else if (k == "CHNL") ch = (int)Big(b, p + 12, 2); if (m < 0 || m > b.Length) break; p += 12 + (int)(m + (m & 1)); } } else if (id == "DSD ") t.Length = n * 8.0 / Math.Max(1, ch) / Math.Max(1, t.Rate); else if (id == "ID3 ") Id3(Take(f, n), r);
                f.Position = at + n + (n & 1);
            }
        }

        // A cue sheet cuts one long file into tracks. Several files in one sheet are fine too. Empty when the sound file is missing.
        public static List<Track> Cue(string path)
        {
            var l = new List<Track>(); string album = "", by = "", year = "", file = null; Track t = null, whole = null; string dir = Path.GetDirectoryName(path); long stamp = File.GetLastWriteTimeUtc(path).Ticks;
            foreach (var raw in Text(File.ReadAllBytes(path)).Split('\n'))
            {
                var m = Regex.Match(raw.Trim(), "^(REM DATE|FILE|TRACK|TITLE|PERFORMER|INDEX 01)\\s+(?:\"([^\"]*)\"|(.+?))(?:\\s+(?:WAVE|MP3|AIFF|BINARY|AUDIO))?$", RegexOptions.IgnoreCase); if (!m.Success) continue; string k = m.Groups[1].Value.ToUpperInvariant(), v = m.Groups[2].Success ? m.Groups[2].Value : m.Groups[3].Value;
                if (k == "FILE") { t = null; file = null; whole = null; string p; try { p = Path.Combine(dir, v); } catch (ArgumentException) { continue; } file = File.Exists(p) ? p : new[] { ".flac", ".wav", ".m4a", ".mp3", ".aiff" }.Select(e => Path.ChangeExtension(p, e)).FirstOrDefault(File.Exists); if (file != null) whole = Read(file); }
                else if (k == "TRACK") { t = null; if (file != null) { int no; int.TryParse(Regex.Match(v, @"\d+").Value, out no); t = new Track { Path = file, No = no, Artist = by, AlbumArtist = by, Album = album, Year = year, Rate = whole.Rate, Bits = whole.Bits, Genre = whole.Genre, Pic = whole.Pic, Stamp = stamp, Title = "Track " + no }; l.Add(t); } }
                else if (k == "INDEX 01") { var q = Regex.Match(v, @"(\d+):(\d+):(\d+)"); if (t != null && q.Success) { t.Start = int.Parse(q.Groups[1].Value) * 60 + int.Parse(q.Groups[2].Value) + int.Parse(q.Groups[3].Value) / 75.0; int i = l.IndexOf(t); if (i > 0 && l[i - 1].Path == t.Path) { l[i - 1].End = t.Start; l[i - 1].Length = t.Start - l[i - 1].Start; } t.Length = Math.Max(0, whole.Length - t.Start); } }
                else if (k == "REM DATE") year = v; else if (k == "TITLE") { if (t != null) t.Title = v; else if (l.Count == 0) album = v; } else if (k == "PERFORMER") { if (t != null) t.Artist = v; else if (l.Count == 0) by = v; }
            }
            if (l.Count(x => x.Length < 1) > 1 || l.Count == 1) l.Clear(); l.RemoveAll(x => x.Length < 1); // the sheet belongs to another file: leave the files as they are
            return l;
        }
    }
}
