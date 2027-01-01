// Happy, sad, energetic, chill: worked out on this computer from the sound of each song (loudness, beat, brightness, major or minor) with a little
// help from its genre and title. Nothing is sent anywhere and the files are only read. It is a guess, so the user can put any song where it belongs.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace EqGon
{
    public static class Mood
    {
        public static readonly string[] Keys = { "happy", "sad", "energy", "chill" };

        // What is heard in a song. Loud: average level, dB. Swing: how far quiet and loud parts lie apart. Beat: how hard and how often new notes set in.
        // Pulse: how regular they come. Speed: beats a minute. Light: where the middle of the spectrum is, octaves above 1 kHz. Major: above 0 major, below minor. Bass: share of the lowest notes.
        public class Heard { public double Loud, Swing, Beat, Pulse, Speed, Light, Major, Bass; public double[] All { get { return new[] { Loud, Swing, Beat, Pulse, Speed, Light, Major, Bass }; } } public static Heard From(double[] v) { return new Heard { Loud = v[0], Swing = v[1], Beat = v[2], Pulse = v[3], Speed = v[4], Light = v[5], Major = v[6], Bass = v[7] }; } }

        const int N = 2048, Hop = 512; static readonly double[] MajorKey = { 6.35, 2.23, 3.48, 2.33, 4.38, 4.09, 2.52, 5.19, 2.39, 3.66, 2.29, 2.88 }, MinorKey = { 6.33, 2.68, 3.52, 5.38, 2.60, 3.53, 2.54, 4.75, 3.98, 2.69, 3.34, 3.17 };

        // Three pieces of twelve seconds from different places. null: the file cannot be played.
        public static Heard Listen(Track t)
        {
            try
            {
                using (var s = Source.Open(t))
                {
                    double len = t.Length > 1 ? t.Length : s.Length; int step = Math.Max(1, (int)Math.Round(s.Rate / 22050.0)); double rate = (double)s.Rate / step; var all = new List<Heard>(); double[] parts = len < 45 ? new[] { 0.1 } : new[] { 0.2, 0.45, 0.72 }, chroma = new double[12];
                    foreach (double p in parts) { double at = len * p, want = Math.Min(len < 45 ? 30 : 12, len * 0.85); s.Seek(at); var x = Mono(s, step, (int)(want * rate)); if (x.Length > N * 8) { var h = Piece(x, rate, chroma); if (h != null) all.Add(h); } }
                    if (all.Count == 0) return null; var o = new double[8]; foreach (var h in all) { var v = h.All; for (int i = 0; i < 8; i++) o[i] += v[i] / all.Count; } o[6] = Key(chroma); o[0] = 10 * Math.Log10(all.Average(h => Math.Pow(10, h.Loud / 10))); return Heard.From(o);
                }
            }
            catch (Exception) { return null; } // any broken file may fail in its own way
        }

        static float[] Mono(Source s, int step, int want)
        {
            var x = new float[want]; int ch = s.Channels, n = 0, k = 0; double sum = 0; var b = new float[8192 * ch]; while (n < want) { int got = s.Read(b, 8192); if (got == 0) break; for (int i = 0; i < got && n < want; i++) { double v = 0; for (int c = 0; c < ch; c++) v += b[i * ch + c]; sum += v / ch; if (++k == step) { x[n++] = (float)(sum / step); k = 0; sum = 0; } } } if (n < want) Array.Resize(ref x, n); return x;
        }

        static Heard Piece(float[] x, double rate, double[] chroma)
        {
            int frames = (x.Length - N) / Hop + 1; var level = new double[frames]; var flux = new double[frames]; double[] re = new double[N], im = new double[N], was = new double[N / 2]; double hz = rate / N, mid = 0, total = 0, low = 0; for (int f = 0; f < frames; f++)
            {
                double e = 0; for (int i = 0; i < N; i++) { double v = x[f * Hop + i]; e += v * v; re[i] = v * Hann[i]; im[i] = 0; } level[f] = 10 * Math.Log10(e / N + 1e-10); Spectrum.Fft(re, im); double up = 0, a = 0, b = 0;
                for (int i = 2; i < N / 2; i++)
                {
                    double m = Math.Sqrt(re[i] * re[i] + im[i] * im[i]), g = Math.Log(1 + 30 * m), freq = i * hz; if (f > 0 && g > was[i]) up += g - was[i]; was[i] = g; a += m; b += m * Math.Log(freq / 1000, 2); if (freq < 150) low += m; total += m;
                    if (freq > 130 && freq < 2100) { double note = 12 * Math.Log(freq / 440, 2) + 69; int pc = ((int)Math.Round(note) % 12 + 12) % 12; double off = Math.Abs(note - Math.Round(note)); if (off < 0.35) chroma[pc] += m * m / (1 + e); }
                }
                flux[f] = up / (N / 2); if (a > 1e-6) mid += b / a / frames;
            }
            var sorted = level.OrderBy(v => v).ToArray(); double loud = 10 * Math.Log10(level.Average(v => Math.Pow(10, v / 10))); if (loud < -70) return null; double swing = sorted[(int)(frames * 0.95)] - sorted[(int)(frames * 0.1)], speed, pulse; double mean = flux.Average(); Tempo(flux, rate / Hop, out speed, out pulse);
            double hard = flux.Select(v => Math.Max(0, v - mean)).Average(); return new Heard { Loud = loud, Swing = swing, Beat = mean * 4 + hard * 6, Pulse = pulse, Speed = speed, Light = mid, Bass = total > 0 ? low / total : 0 };
        }
        static readonly double[] Hann = Enumerable.Range(0, N).Select(i => 0.5 - 0.5 * Math.Cos(2 * Math.PI * i / N)).ToArray();

        // The steadiest repetition of the onsets between 55 and 200 beats a minute, with a slight leaning towards 115.
        static void Tempo(double[] flux, double fps, out double speed, out double pulse)
        {
            int n = flux.Length; double mean = flux.Average(), zero = 0; var y = flux.Select(v => v - mean).ToArray(); foreach (double v in y) zero += v * v; speed = 100; pulse = 0; if (zero < 1e-12) return; double best = -1; for (int lag = (int)(fps * 60 / 200); lag <= fps * 60 / 55 && lag < n / 2; lag++)
            {
                double c = 0; for (int i = 0; i + lag < n; i++) c += y[i] * y[i + lag]; c = c / zero * n / (n - lag); double bpm = fps * 60 / lag, lean = Math.Log(bpm / 115, 2), w = c * Math.Exp(-lean * lean / 1.3); if (w > best) { best = w; speed = bpm; pulse = Math.Max(0, c); }
            }
        }

        // How much better the notes fit a major key than a minor one.
        static double Key(double[] chroma)
        {
            Func<double[], double> fit = k => { double top = -1, mk = k.Average(), mc = chroma.Average(); for (int r = 0; r < 12; r++) { double ab = 0, aa = 0, bb = 0; for (int i = 0; i < 12; i++) { double a = k[i] - mk, b = chroma[(i + r) % 12] - mc; ab += a * b; aa += a * a; bb += b * b; } if (bb > 0) top = Math.Max(top, ab / Math.Sqrt(aa * bb)); } return top; }; return fit(MajorKey) - fit(MinorKey);
        }

        // ---------- from what is heard to a mood ----------
        static readonly Regex Calm = new Regex(@"ballad|acoustic|lo-?fi|chill|ambient|new age|piano|sleep|slowed|lullaby|không lời|khong loi|instrumental|bossa|classical", RegexOptions.IgnoreCase), Wild = new Regex(@"metal|dubstep|trance|techno|hardcore|hardstyle|edm|electro house|drum ?(and|&|n) ?bass|drumstep|hi-?nrg|nonstop|punk|nightcore|breakbeat|glitch hop", RegexOptions.IgnoreCase);
        static readonly Regex Down = new Regex(@"\b(sad|lonely|alone|tears?|cry(ing)?|goodbye|broken|sorrow|farewell|requiem|buồn|khóc|nước mắt|chia tay|cô đơn|xa em|xa anh|một mình)\b|涙|悲|泣|さよなら|サヨナラ|孤独|눈물|이별", RegexOptions.IgnoreCase), Glad = new Regex(@"\b(happy|party|sunshine|summer|holiday|smile|vui|hạnh phúc|mùa hè|tết)\b|笑|幸せ|夏|행복", RegexOptions.IgnoreCase);

        // Both about -3 to 3, 0 in the middle. Glow: happy above, sad below.
        public static double Drive(Heard h, Track t) { double v = 0.11 * (h.Loud + 15) + 0.85 * (h.Beat - Typical[0]) / Typical[1] + 0.35 * (h.Light - Typical[2]) / Typical[3] - 0.05 * (h.Swing - 9) + 0.004 * (h.Speed - 112); string s = t.Genre + " " + t.Title + " " + t.Album; if (Calm.IsMatch(s)) v -= 0.5; if (Wild.IsMatch(s)) v += 0.5; return v; }
        public static double Glow(Heard h, Track t) { double v = 4.5 * (h.Major - 0.1) + 0.25 * (h.Light - Typical[2]) / Typical[3] + 0.3 * (h.Beat - Typical[0]) / Typical[1] + 0.008 * (h.Speed - 112) + 1.2 * (h.Pulse - 0.45); string s = t.Genre + " " + t.Title; if (Down.IsMatch(s)) v -= 0.8; if (Glad.IsMatch(s)) v += 0.6; return v; }
        static readonly double[] Typical = { 1.25, 0.3, -0.4, 0.55 }; // Beat and Light of ordinary music: the middle and how far it spreads

        // Where a song stands in this library, 0 to 1 for drive and glow: moods are always meant among the songs one has. A song may be in two moods, or in none.
        public static bool[] Of(double drive, double glow, double major)
        {
            return new[] { glow > 0.5 && drive > 0.3 && major > 0.02, glow < 0.45 && drive < 0.62 && major < 0.14, drive > 0.68, drive < 0.36 && glow > 0.2 }; // a clearly minor song is not a happy one, however fast, nor a clearly major one sad
        }

        // A song not listened to yet: what its genre, title and album say, in the order of Keys. All false when they say nothing.
        static readonly string[] Lively = { "Metal", "Rock", "Trance", "House", "Dance", "Dubstep, Bass", "Electronic" }, Quiet = { "Lo-Fi", "Ballad", "Classical", "Không lời", "Acoustic", "Jazz, Blues", "R&B, Soul" }, Bright = { "Dance", "House", "K-Pop" };
        public static bool[] Guess(Track t)
        {
            string s = t.Genre + " " + t.Title + " " + t.Album; var g = Genres(t); Func<string[], bool> any = k => k.Any(x => g.Contains(Lang.S(x))); bool calm = Calm.IsMatch(s) || any(Quiet), wild = Wild.IsMatch(s) || (any(Lively) && !calm), down = Down.IsMatch(s), glad = Glad.IsMatch(s);
            return new[] { glad && !down || !down && !calm && any(Bright), down || any(new[] { "Ballad" }) && !glad, wild, calm && !wild };
        }

        // ---------- genres: files spell them in a hundred ways, here they become a handful ----------
        static readonly KeyValuePair<string, Regex>[] Kinds = new[] {
            "V-Pop|v-?pop|nhac (tre|viet|xuan)|tru tinh|viet ?nam", "J-Pop|j-?pop|japanese|nhat\\b", "K-Pop|k-?pop|korean", "C-Pop|c-?pop|mandopop|cantopop", "Anime|anime|animation|アニメ|ghibli", "Soundtrack|soundtrack|film|movie|score|game|\\btv\\b|ゲーム|映画|\\bost\\b", "Metal|metal", "Rock|rock|ロック|punk|grunge", "Trance|trance|トランス|trouse", "House|house",
            "Dance|dance|nonstop|hi-?nrg|disco", "Dubstep, Bass|dubstep|drumstep|glitch|bass\\b|trap|breakbeat|chillstep|drum ?(and|&|n) ?bass", "Electronic|electro|\\bedm\\b|techno|garage|vaporwave", "Lo-Fi|lo-?fi", "R&B, Soul|r&b|\\brnb\\b|soul", "Hip-Hop, Rap|hip.?hop|\\brap\\b", "Ballad|ballad", "Classical|classic|co dien", "Không lời|khong loi|instrumental|new age|ambient|piano", "Acoustic|acoustic|folk|country", "Jazz, Blues|jazz|blues|bossa", "Pop|(^|[^a-z-])pops?\\b|top 40" }
            .Select(s => { int i = s.IndexOf('|'); return new KeyValuePair<string, Regex>(Lang.S(s.Substring(0, i)), new Regex(s.Substring(i + 1))); }).ToArray();
        static readonly Dictionary<string, string[]> seen = new Dictionary<string, string[]>();
        public static string[] Genres(Track t) // on the window's thread only
        {
            string g = t.Genre ?? ""; string[] o; if (seen.TryGetValue(g, out o)) return o; string s = g.ToLowerInvariant() + " " + Library.Fold(g); return seen[g] = g == "" ? new string[0] : Kinds.Where(k => k.Value.IsMatch(s)).Select(k => k.Key).ToArray();
        }
    }

    public partial class App
    {
        static readonly string[] MoodNames = { Lang.S("Vui"), Lang.S("Buồn"), Lang.S("Sung"), "Chill" }, MoodIcons = {
            "M8,1.5 A6.5,6.5 0 1 1 7.99,1.5 M4.8,9.3 C5.6,12.3 10.4,12.3 11.2,9.3 M5.7,5.8 L5.7,6.6 M10.3,5.8 L10.3,6.6", "M8,1.5 A6.5,6.5 0 1 1 7.99,1.5 M4.9,11.6 C5.8,9 10.2,9 11.1,11.6 M5.7,5.8 L5.7,6.6 M10.3,5.8 L10.3,6.6", "M9,1.5 L3.5,9 L7.5,9 L6.8,14.5 L12.5,6.8 L8.5,6.8 Z", "M13.8,9.9 A6.3,6.3 0 1 1 6.3,2.1 A5,5 0 0 0 13.8,9.9 Z" };
        // heard: what was measured in each song, null when it cannot be played. handMood: where the user put a song, as bits in the order of Mood.Keys.
        readonly Dictionary<string, Mood.Heard> heard = new Dictionary<string, Mood.Heard>(StringComparer.OrdinalIgnoreCase); readonly Dictionary<string, int> handMood = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, int> moodOf = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase); List<Track> moodFor; bool moodStale = true; volatile bool hearing; int hearAt, hearAll; string pool = ""; // pool: the mood or genre that shuffle stays in

        string HeardFile { get { return Path.Combine(data, "nhac-tam-trang.txt"); } } string HandFile { get { return Path.Combine(data, "nhac-tam-trang-sua.txt"); } }
        void ReadMoods()
        {
            string s = SafeFile.Read(HeardFile); if (s != null) foreach (var l in s.Split('\n')) { int i = l.LastIndexOf('\t'); if (i < 1) continue; double v; var n = l.Substring(i + 1).Trim('\r').Split(',').Select(x => Num.Try(x, out v) ? v : double.NaN).ToArray(); heard[l.Substring(0, i)] = n.Length == 8 && !n.Any(double.IsNaN) ? Mood.Heard.From(n) : null; }
            int m; s = SafeFile.Read(HandFile); if (s != null) foreach (var l in s.Split('\n')) { int i = l.LastIndexOf('\t'); if (i > 0 && int.TryParse(l.Substring(i + 1).Trim('\r'), out m)) handMood[l.Substring(0, i)] = m & 15; }
        }
        void KeepHeard() { string s; lock (heard) s = string.Join("\r\n", heard.Select(h => h.Key + "\t" + (h.Value == null ? "-" : string.Join(",", h.Value.All.Select(v => Num.S(Math.Round(v, 4))))))); lock (HeardLock) try { SafeFile.Write(HeardFile, s + "\r\n"); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        static readonly object HeardLock = new object();

        // Every song gets its place among the others: a mood is meant within one's own music.
        void SortMoods()
        {
            if (!moodStale && moodFor == lib.All) return; moodStale = false; moodFor = lib.All; var l = new List<KeyValuePair<Track, double[]>>(); lock (heard) { Mood.Heard h; foreach (var t in lib.All) if (heard.TryGetValue(t.Id, out h) && h != null) l.Add(new KeyValuePair<Track, double[]>(t, new[] { Mood.Drive(h, t), Mood.Glow(h, t), h.Major })); }
            var of = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase); double[] a = l.Select(x => x.Value[0]).OrderBy(x => x).ToArray(), b = l.Select(x => x.Value[1]).OrderBy(x => x).ToArray(); double n = Math.Max(1, l.Count - 1); foreach (var x in l) { var m = Mood.Of(Array.BinarySearch(a, x.Value[0]) / n, Array.BinarySearch(b, x.Value[1]) / n, x.Value[2]); int bits = 0; for (int i = 0; i < 4; i++) if (m[i]) bits |= 1 << i; of[x.Key.Id] = bits; }
            Unheard(of, l, a, b); foreach (var x in handMood) of[x.Key] = x.Value; moodOf = of;
        }
        // Songs not listened to yet are not left out: they go where the rest of their album or artist went, and before anything is known of those, where their tags point.
        void Unheard(Dictionary<string, int> of, List<KeyValuePair<Track, double[]>> l, double[] a, double[] b)
        {
            Func<Func<Track, string>, Dictionary<string, double[]>> means = k => l.Where(x => !string.IsNullOrEmpty(k(x.Key))).GroupBy(x => k(x.Key), StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 2).ToDictionary(g => g.Key, g => Enumerable.Range(0, 3).Select(i => g.Average(x => x.Value[i])).ToArray(), StringComparer.OrdinalIgnoreCase);
            var album = means(t => t.Album); var artist = means(ArtistOf); double n = Math.Max(1, a.Length - 1); Func<double[], double, double> rank = (s, v) => { int i = Array.BinarySearch(s, v); return (i < 0 ? ~i : i) / n; };
            foreach (var t in lib.All)
            {
                if (of.ContainsKey(t.Id)) continue; double[] m; lock (heard) if (heard.ContainsKey(t.Id)) continue; string by = ArtistOf(t); var g = Mood.Guess(t); if (!g.Any(x => x) && l.Count >= 100 && (!string.IsNullOrEmpty(t.Album) && album.TryGetValue(t.Album, out m) || t.Artist + t.AlbumArtist != "" && artist.TryGetValue(by, out m))) g = Mood.Of(rank(a, m[0]), rank(b, m[1]), m[2]);
                int bits = 0; for (int i = 0; i < 4; i++) if (g[i]) bits |= 1 << i; if (bits != 0) of[t.Id] = bits;
            }
        }
        int MoodBits(Track t) { SortMoods(); int m; return moodOf.TryGetValue(t.Id, out m) ? m : 0; }
        string MoodText(Track t) { int m = MoodBits(t); return m == 0 ? Lang.S("chưa xếp") : string.Join(", ", MoodNames.Where((n, i) => (m >> i & 1) == 1)); }
        List<Track> InMood(string v) { int i = Array.IndexOf(Mood.Keys, v.Substring(v.IndexOf(':') + 1)); if (v.StartsWith("genre:")) { string g = v.Substring(6); return lib.All.Where(t => Mood.Genres(t).Contains(g)).ToList(); } return i < 0 ? new List<Track>() : lib.All.Where(t => (MoodBits(t) >> i & 1) == 1).ToList(); }
        static bool IsPool(string v) { return v.StartsWith("mood:") || v.StartsWith("genre:"); }
        static string PoolName(string v) { int i = Array.IndexOf(Mood.Keys, v.Substring(v.IndexOf(':') + 1)); return v.StartsWith("genre:") || i < 0 ? v.Substring(v.IndexOf(':') + 1) : MoodNames[i]; }

        // ---------- listening: starts when moods are first asked for, and gives way to everything else the computer does ----------
        [DllImport("kernel32.dll")] static extern IntPtr GetCurrentThread(); [DllImport("kernel32.dll")] static extern bool SetThreadPriority(IntPtr t, int p);
        void HearMoods()
        {
            if (hearing || lib.All.Count == 0) return; var from = lib.All; List<Track> l; lock (heard) l = from.Where(t => !heard.ContainsKey(t.Id)).ToList(); if (l.Count == 0) return; var q = new Queue<Track>(l.OrderBy(t => dice.Next())); hearing = true; hearAt = 0; hearAll = l.Count; int left = Math.Max(1, Math.Min(3, Environment.ProcessorCount / 4)); // mixed, so the first hundred already stand for the whole
            for (int k = left; k > 0; k--) new Thread(delegate ()
            {
                SetThreadPriority(GetCurrentThread(), 0x10000); // background: processor and disk only when nobody else wants them
                while (true)
                {
                    Track t; lock (q) { if (q.Count == 0) break; t = q.Dequeue(); } var h = Mood.Listen(t); if (h != null || File.Exists(t.Path)) lock (heard) heard[t.Id] = h;
                    int n = Interlocked.Increment(ref hearAt); if (n % 400 == 0) KeepHeard(); if (n % 50 == 0) w.Dispatcher.BeginInvoke((Action)HearTold);
                }
                if (Interlocked.Decrement(ref left) > 0) return; KeepHeard(); w.Dispatcher.BeginInvoke((Action)delegate { hearing = false; HearTold(); if (lib.All != from) HearMoods(); });
            }) { IsBackground = true, Priority = ThreadPriority.Lowest }.Start();
        }
        void HearTold() { moodStale = true; if (view == "moods" && songList.SelectedItems.Count == 0) Fill(Offset()); else if (music && view.StartsWith("mood:") && !hearing) Fill(Offset()); }
        string HearText { get { return hearing ? Lang.S("Đang nghe thử kho nhạc để chia tâm trạng: ") + hearAt + "/" + hearAll + Lang.S(" bài. Bài chưa nghe tới tạm xếp theo thể loại, tên bài và ca sĩ.") : Lang.S("App tự đoán từ tiếng nhạc. Bài nào xếp sai thì nhấp phải vào bài để sửa."); } }

        List<Line> MoodLines(Func<string, bool> has)
        {
            var o = new List<Line>(); SortMoods(); for (int i = 0; i < 4; i++) { if (!has(MoodNames[i])) continue; string v = "mood:" + Mood.Keys[i]; var l = Merge(SongsOf(v)); var x = PlaceOf(v, MoodNames[i], l, l.Count + Lang.S(" bài")); x.Icon = Geometry.Parse(MoodIcons[i]); o.Add(x); }
            foreach (var g in lib.All.SelectMany(t => Mood.Genres(t).Select(n => new KeyValuePair<string, Track>(n, t))).GroupBy(x => x.Key).Where(g => g.Count() > 2 && has(g.Key)).Select(g => new KeyValuePair<string, List<Track>>(g.Key, Merge(g.Select(x => x.Value).ToList()))).OrderByDescending(g => g.Value.Count)) o.Add(PlaceOf("genre:" + g.Key, g.Key, g.Value, Lang.S("Thể loại, ") + g.Value.Count + Lang.S(" bài")));
            return o;
        }

        void PlayHere(List<Track> l, int at, string from) { PlayFrom(l, at); pool = IsPool(from) ? from : ""; KeepMusic(); }
        void MixFrom(string v)
        {
            if (v.StartsWith("mood:")) HearMoods(); var l = Merge(SongsOf(v)); if (l.Count == 0) { note = hearing ? Lang.S("App đang nghe thử kho nhạc, đợi chút rồi chọn lại nhé.") : Lang.S("Chưa có bài nào thuộc loại này."); UpdateStatus(); return; }
            SetShuffle(true); PlayHere(l, dice.Next(l.Count), v); note = Lang.S("Đang trộn: ") + (IsPool(v) ? PoolName(v) : Lang.S("cả kho nhạc")) + ", " + l.Count + Lang.S(" bài."); UpdateStatus(); ShowModes();
        }
        ContextMenu MixMenu(Button at)
        {
            var m = MenuAt(at, PlacementMode.Top); Add(m, Lang.S("Trộn cả kho nhạc"), delegate { MixFrom("songs"); }, shuffle && pool == ""); for (int i = 0; i < 4; i++) { string v = "mood:" + Mood.Keys[i]; Add(m, Lang.S("Trộn nhạc ") + MoodNames[i], delegate { MixFrom(v); }, shuffle && pool == v); }
            foreach (var g in lib.All.SelectMany(Mood.Genres).GroupBy(x => x).Where(g => g.Count() > 9).OrderByDescending(g => g.Count()).Take(8)) { string v = "genre:" + g.Key; Add(m, Lang.S("Trộn nhạc ") + g.Key, delegate { MixFrom(v); }, shuffle && pool == v); } if (!test) m.IsOpen = true; return m;
        }

        // Where the app guessed wrong, the user says what it is.
        ContextMenu MoodMenu(List<Track> t)
        {
            var m = MenuAt(songList, PlacementMode.MousePoint); int now = MoodBits(t[0]); for (int i = 0; i < 4; i++) { int b = 1 << i; bool on = (now & b) != 0; Add(m, (on ? Lang.S("Bỏ khỏi ") : Lang.S("Xếp vào ")) + MoodNames[i], delegate { foreach (var x in t) handMood[x.Id] = on ? MoodBits(x) & ~b : MoodBits(x) | b; KeepHand(t); }, on); }
            if (t.Any(x => handMood.ContainsKey(x.Id))) Add(m, Lang.S("Để app tự đoán lại"), delegate { foreach (var x in t) handMood.Remove(x.Id); KeepHand(t); }); if (!test) m.IsOpen = true; return m;
        }
        void KeepHand(List<Track> t) { moodStale = true; try { SafeFile.Write(HandFile, string.Join("", handMood.Select(x => x.Key + "\t" + x.Value + "\r\n"))); } catch (IOException) { } catch (UnauthorizedAccessException) { } note = (t.Count == 1 ? t[0].Title : t.Count + Lang.S(" bài")) + ": " + MoodText(t[0]) + "."; UpdateStatus(); if (view.StartsWith("mood")) Fill(Offset()); }
    }
}