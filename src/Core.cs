// EQ core: preset model, response maths, safe writing of the Equalizer APO config.
// C# 5 only (built with the csc.exe that ships with Windows).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace EqGon
{
    public static class Num
    {
        public static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        public static string S(double v) { return Math.Round(v, 3).ToString("0.###", Inv); }
        public static bool Try(string s, out double v)
        {
            v = 0;
            return s != null && double.TryParse(s.Trim().Replace(',', '.'), NumberStyles.Float, Inv, out v)
                && !double.IsNaN(v) && !double.IsInfinity(v);
        }
    }

    public class Band
    {
        // PK, LSC, HSC, LPQ, HPQ, NO are editable. LS and HS (corner frequency, no Q) only come from imports.
        public static readonly string[] Types = { "PK", "LSC", "HSC", "LPQ", "HPQ", "NO" };
        public bool On = true;
        public string Type = "PK";
        public double F = 1000, G = 0, Q = 1;

        public Band Clone() { return (Band)MemberwiseClone(); }
        public bool HasGain { get { return Type != "LPQ" && Type != "HPQ" && Type != "NO"; } }
        public bool HasQ { get { return Type != "LS" && Type != "HS"; } }
        public bool Active { get { return On && (!HasGain || Math.Abs(G) > 0.0001); } }

        public void Clamp()
        {
            F = Math.Max(10, Math.Min(22000, F));
            G = Math.Max(-30, Math.Min(30, G));
            Q = Math.Max(0.1, Math.Min(30, Q));
        }

        public string ToApo()
        {
            string s = (On ? "ON " : "OFF ") + Type + " Fc " + Num.S(F) + " Hz";
            if (HasGain) s += " Gain " + Num.S(G) + " dB";
            if (HasQ) s += " Q " + Num.S(Q);
            return s;
        }

        // The filter itself at sample rate fs. Same formulas (RBJ cookbook) as Equalizer APO.
        public void Coef(double fs, out double b0, out double b1, out double b2, out double a0, out double a1, out double a2)
        {
            double a = Math.Pow(10, G / 40), fc = F, alpha;
            if (!HasQ)
            {
                const double slope = 0.9;
                double k = Math.Pow(10, Math.Abs(G) / 80 / slope);
                fc = Type == "LS" ? fc * k : fc / k;
                fc = Math.Min(fc, fs * 0.49);
                double w = 2 * Math.PI * fc / fs;
                alpha = Math.Sin(w) / 2 * Math.Sqrt((a + 1 / a) * (1 / slope - 1) + 2);
            }
            else
            {
                fc = Math.Min(fc, fs * 0.49);
                alpha = Math.Sin(2 * Math.PI * fc / fs) / (2 * Q);
            }
            double c = Math.Cos(2 * Math.PI * fc / fs);
            double sq = 2 * Math.Sqrt(a) * alpha;
            switch (Type)
            {
                case "LSC":
                case "LS":
                    b0 = a * ((a + 1) - (a - 1) * c + sq); b1 = 2 * a * ((a - 1) - (a + 1) * c); b2 = a * ((a + 1) - (a - 1) * c - sq);
                    a0 = (a + 1) + (a - 1) * c + sq; a1 = -2 * ((a - 1) + (a + 1) * c); a2 = (a + 1) + (a - 1) * c - sq; break;
                case "HSC":
                case "HS":
                    b0 = a * ((a + 1) + (a - 1) * c + sq); b1 = -2 * a * ((a - 1) + (a + 1) * c); b2 = a * ((a + 1) + (a - 1) * c - sq);
                    a0 = (a + 1) - (a - 1) * c + sq; a1 = 2 * ((a - 1) - (a + 1) * c); a2 = (a + 1) - (a - 1) * c - sq; break;
                case "LPQ":
                    b0 = (1 - c) / 2; b1 = 1 - c; b2 = b0; a0 = 1 + alpha; a1 = -2 * c; a2 = 1 - alpha; break;
                case "HPQ":
                    b0 = (1 + c) / 2; b1 = -(1 + c); b2 = b0; a0 = 1 + alpha; a1 = -2 * c; a2 = 1 - alpha; break;
                case "NO":
                    b0 = 1; b1 = -2 * c; b2 = 1; a0 = 1 + alpha; a1 = -2 * c; a2 = 1 - alpha; break;
                default:
                    b0 = 1 + alpha * a; b1 = -2 * c; b2 = 1 - alpha * a; a0 = 1 + alpha / a; a1 = -2 * c; a2 = 1 - alpha / a; break;
            }
        }

        // Response in dB at frequency f.
        public double Db(double f, double fs)
        {
            if (!Active) return 0; double b0, b1, b2, a0, a1, a2; Coef(fs, out b0, out b1, out b2, out a0, out a1, out a2);
            double x = 2 * Math.PI * Math.Min(f, fs * 0.4999) / fs;
            double num = Mag(b0, b1, b2, x), den = Mag(a0, a1, a2, x);
            return Math.Max(-120, 10 * Math.Log10(Math.Max(num, 1e-30) / Math.Max(den, 1e-30))); // both are tiny for narrow bands low down
        }

        static double Mag(double p, double q, double r, double w)
        {
            double re = p + q * Math.Cos(w) + r * Math.Cos(2 * w), im = q * Math.Sin(w) + r * Math.Sin(2 * w);
            return re * re + im * im;
        }
    }

    public class Preset
    {
        public string Name = "";
        public double Pre = 0;
        public DateTime Time; // when the preset file was last saved; newest is listed first
        public List<Band> Bands = new List<Band>();

        public Preset Clone()
        {
            return new Preset { Name = Name, Pre = Pre, Bands = Bands.Select(b => b.Clone()).ToList() };
        }

        public double Db(double f) { double s = 0; foreach (var b in Bands) s += b.Db(f, 48000); return s; }

        // Highest boost of the curve, never below 0.
        public double Peak()
        {
            double m = 0;
            for (int i = 0; i <= 480; i++) m = Math.Max(m, Db(20 * Math.Pow(1000, i / 480.0)));
            return m;
        }

        // The preamp that is really used: the preset's own, lowered only if the curve would go over 0 dB.
        public double SafePre() { return Math.Min(Pre, -Math.Round(Peak() + 0.049, 1)); }

        // Estimated loudness of this EQ on music: pink spectrum with the K weighting of ITU BS.1770. Only differences between two EQs matter.
        static readonly Band[] Ear = { new Band { Type = "HSC", F = 1700, G = 4, Q = 0.71 }, new Band { Type = "HPQ", F = 38, Q = 0.5 } };
        public double Loudness()
        {
            double s = 0; const int n = 200;
            for (int i = 0; i < n; i++) { double f = 20 * Math.Pow(1000, (i + 0.5) / n); s += Math.Pow(10, (Db(f) + Ear[0].Db(f, 48000) + Ear[1].Db(f, 48000)) / 10); }
            return 10 * Math.Log10(s / n) + Pre;
        }

        public string ToText()
        {
            var sb = new StringBuilder("Preamp: " + Num.S(Pre) + " dB\r\n");
            for (int i = 0; i < Bands.Count; i++) sb.Append("Filter " + (i + 1) + ": " + Bands[i].ToApo() + "\r\n");
            return sb.ToString();
        }

        public bool SameSound(Preset o) { return o != null && ToText() == o.ToText(); }

        static readonly Regex RxPre = new Regex(@"^\s*Preamp:\s*([-+\d.,]+)", RegexOptions.IgnoreCase);
        static readonly Regex RxFilter = new Regex(@"^\s*Filter\s*\d*:\s*(ON|OFF)\s+(\w+)\s*(.*)$", RegexOptions.IgnoreCase);

        // Reads Equalizer APO / REW / AutoEq text. Throws on filter types it cannot reproduce exactly.
        public static Preset FromText(string name, string text)
        {
            var p = new Preset { Name = name };
            bool any = false;
            foreach (var line in text.Split('\n'))
            {
                var m = RxPre.Match(line); double v;
                if (m.Success && Num.Try(m.Groups[1].Value, out v)) { p.Pre = v; any = true; continue; }
                m = RxFilter.Match(line);
                if (!m.Success) continue;
                string t = m.Groups[2].Value.ToUpperInvariant(), rest = m.Groups[3].Value;
                if (t == "NONE") continue;
                if (t == "PEQ") t = "PK";
                double f, g, q;
                bool hasF = Get(rest, @"Fc\s+([\d.,]+)", out f), hasG = Get(rest, @"Gain\s+([-+\d.,]+)", out g), hasQ = Get(rest, @"\bQ\s+([\d.,]+)", out q);
                if (hasQ && t == "LS") t = "LSC";
                if (hasQ && t == "HS") t = "HSC";
                var b = new Band { On = m.Groups[1].Value.ToUpperInvariant() == "ON", Type = t, F = f, G = hasG ? g : 0, Q = hasQ ? q : 0.707 };
                if (!hasF || (Array.IndexOf(Band.Types, t) < 0 && t != "LS" && t != "HS"))
                    throw new FormatException(Lang.S("Không hỗ trợ dòng: ") + line.Trim());
                b.Clamp(); p.Bands.Add(b); any = true;
            }
            if (!any) throw new FormatException(Lang.S("File không chứa EQ."));
            return p;
        }

        static bool Get(string s, string rx, out double v)
        {
            v = 0; var m = Regex.Match(s, rx, RegexOptions.IgnoreCase);
            return m.Success && Num.Try(m.Groups[1].Value, out v);
        }

        static readonly Dictionary<int, string> PeaceTypes = new Dictionary<int, string>
            { { 0, "PK" }, { 4, "LS" }, { 5, "HS" }, { 6, "NO" }, { 14, "LSC" }, { 15, "HSC" } };

        public static Preset FromPeace(string name, string text)
        {
            var v = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); string sec = "";
            foreach (var raw in text.Split('\n'))
            {
                string l = raw.Trim();
                if (l.StartsWith("[") && l.EndsWith("]")) { sec = l.Substring(1, l.Length - 2); continue; }
                int i = l.IndexOf('=');
                if (i > 0) v[sec + "/" + l.Substring(0, i)] = l.Substring(i + 1);
            }
            foreach (var k in v.Keys)
                if (Regex.IsMatch(k, @"^Gains\d+/", RegexOptions.IgnoreCase))
                    throw new FormatException(Lang.S("Chưa hỗ trợ preset chỉnh riêng từng loa."));
            var p = new Preset { Name = name }; double d; string s;
            if (v.TryGetValue("General/PreAmp", out s) && Num.Try(s, out d)) p.Pre = d;
            for (int i = 1; i <= 200; i++)
            {
                if (!v.TryGetValue("Frequencies/Frequency" + i, out s) || !Num.Try(s, out d)) continue;
                var b = new Band { F = d, G = 0, Q = 1.41 };
                if (v.TryGetValue("Gains/Gain" + i, out s) && Num.Try(s, out d)) b.G = d;
                if (v.TryGetValue("Qualities/Quality" + i, out s) && Num.Try(s, out d)) b.Q = d;
                int code = 0;
                if (v.TryGetValue("Filters/Filter" + i, out s) && !int.TryParse(s, out code)) throw new FormatException(Lang.S("Kiểu filter không rõ: ") + s);
                if (!PeaceTypes.TryGetValue(code, out b.Type)) throw new FormatException(Lang.S("Chưa hỗ trợ kiểu filter số ") + code + Lang.S(" của Peace."));
                b.Clamp(); p.Bands.Add(b);
            }
            return p;
        }
    }

    public static class SafeFile
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool MoveFileEx(string from, string to, int flags);

        // The whole new file is written aside, then swapped in with one rename: readers see the old or the new EQ, never a mix.
        public static void Write(string path, string text)
        {
            string tmp = path + ".new";
            byte[] data = new UTF8Encoding(false).GetBytes(text);
            using (var f = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
                f.Write(data, 0, data.Length);
            for (int i = 0; ; i++)
            {
                if (MoveFileEx(tmp, path, 1 | 8)) return;
                int e = Marshal.GetLastWin32Error();
                if (i >= 60) throw new IOException(Lang.S("Không ghi được ") + path + Lang.S(" (lỗi ") + e + ")");
                Thread.Sleep(5);
            }
        }

        public static string Read(string path)
        {
            for (int i = 0; ; i++)
            {
                try
                {
                    using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    using (var r = new StreamReader(f, Encoding.UTF8)) return r.ReadToEnd();
                }
                catch (FileNotFoundException) { return null; }
                catch (DirectoryNotFoundException) { return null; }
                catch (IOException) { if (i >= 20) throw; Thread.Sleep(5); }
            }
        }
    }

    // Lowers the level when the output really clips; gives it back slowly, only when there is proven headroom.
    public class AntiClip
    {
        public const double Max = 12, Step = 0.5, HoldSeconds = 30;
        public double Reduction;
        double lastCut = -1000, windowStart = -1, windowPeak;

        public bool Update(double peak, double now)
        {
            if (windowStart < 0) windowStart = now;
            windowPeak = Math.Max(windowPeak, peak);
            if (peak >= 0.98)
            {
                windowStart = now; windowPeak = 0;
                if (now - lastCut < 0.4 || Reduction >= Max) return false;
                lastCut = now; Reduction = Math.Min(Max, Reduction + Step); return true;
            }
            if (now - windowStart < HoldSeconds) return false;
            bool room = windowPeak > 0.02 && windowPeak * Math.Pow(10, (Step + 1) / 20) < 0.98;
            windowStart = now; windowPeak = 0;
            if (Reduction <= 0 || !room) return false;
            Reduction = Math.Max(0, Reduction - Step); return true;
        }
    }

    // Owns config.txt (one Include line) and eqgon.txt (one complete EQ).
    public class ApoConfig
    {
        public const string EqFile = "eqgon.txt", ConfigText = "Include: eqgon.txt\r\n";
        public readonly string Dir;
        readonly string backup;
        public ApoConfig(string dir, string backupPath) { Dir = dir; backup = backupPath; }
        string ConfigPath { get { return Path.Combine(Dir, "config.txt"); } }
        string EqPath { get { return Path.Combine(Dir, EqFile); } }

        // antiClip off = the preset's own preamp, untouched. keepLevel off = switching the EQ off also drops the preamp.
        public static double RealPre(Preset p, bool on, double reduction, bool antiClip, bool keepLevel)
        {
            if (!on && !keepLevel) return 0;
            return antiClip ? p.SafePre() - reduction : p.Pre;
        }

        public static string Render(Preset p, bool on, double reduction, bool antiClip = true, bool keepLevel = true)
        {
            var sb = new StringBuilder("Device: all\r\nChannel: all\r\nPreamp: " + Num.S(RealPre(p, on, reduction, antiClip, keepLevel)) + " dB\r\n");
            int n = 0;
            if (on) foreach (var b in p.Bands) if (b.Active) sb.Append("Filter " + (++n) + ": " + b.ToApo() + "\r\n");
            return sb.ToString();
        }

        public bool Owned { get { return SafeFile.Read(ConfigPath) == ConfigText; } }
        public string LiveText { get { return SafeFile.Read(EqPath); } }

        // Returns true if something was written. Same content = file untouched, so nothing audible happens.
        public bool Apply(string text)
        {
            bool wrote = false;
            if (LiveText != text)
            {
                SafeFile.Write(EqPath, text); wrote = true;
                if (LiveText != text) throw new IOException(Lang.S("EQ đã ghi không khớp khi đọc lại."));
            }
            string cfg = SafeFile.Read(ConfigPath);
            if (cfg != ConfigText)
            {
                if (cfg != null && !File.Exists(backup)) SafeFile.Write(backup, cfg);
                SafeFile.Write(ConfigPath, ConfigText); wrote = true;
            }
            return wrote;
        }

        public void Restore()
        {
            string old = SafeFile.Read(backup);
            SafeFile.Write(ConfigPath, old ?? "Include: peace.txt\r\n");
            if (old != null) File.Delete(backup);
        }

        // The EQ that is live right now (ours or Peace's), so that starting without saved state does not change the sound.
        public Preset CurrentForeign()
        {
            string t = Owned ? LiveText : SafeFile.Read(Path.Combine(Dir, "peace.txt"));
            if (t == null) return null;
            try { return Preset.FromText("", t); } catch (FormatException) { return null; }
        }
    }

    public class Store
    {
        public readonly string Dir;
        public Store(string dir) { Dir = dir; Directory.CreateDirectory(dir); }
        // Windows does not allow * in file names, so the file uses the full-width star instead.
        const char FileStar = (char)0xFF0A;
        public string PathOf(string name) { return Path.Combine(Dir, name.Replace('*', FileStar) + ".txt"); }
        static string NameOf(string file) { return Path.GetFileNameWithoutExtension(file).Replace(FileStar, '*'); }
        public bool Exists(string name) { return File.Exists(PathOf(name)); }

        public static string CleanName(string s)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) if (c != '*') s = s.Replace(c, ' ');
            return s.Trim().TrimEnd('.');
        }

        public List<Preset> Load(List<string> errors)
        {
            var list = new List<Preset>();
            foreach (var f in Directory.GetFiles(Dir, "*.txt"))
                try { var p = Preset.FromText(NameOf(f), SafeFile.Read(f)); p.Time = File.GetLastWriteTime(f); list.Add(p); }
                catch (Exception e) { errors.Add(Path.GetFileName(f) + ": " + e.Message); }
            return Sort(list);
        }

        public static List<Preset> Sort(IEnumerable<Preset> l) { return l.OrderByDescending(p => p.Time).ThenBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase).ToList(); }

        // Changes whenever a preset file is added, removed or saved.
        public string Stamp() { return string.Join("|", Directory.GetFiles(Dir, "*.txt").OrderBy(f => f).Select(f => f + File.GetLastWriteTimeUtc(f).Ticks)); }

        public void Save(Preset p) { SafeFile.Write(PathOf(p.Name), p.ToText()); p.Time = File.GetLastWriteTime(PathOf(p.Name)); }

        // Deleted and overwritten presets are kept in a subfolder.
        string Bin(string name)
        {
            string bin = Path.Combine(Dir, "Da xoa"); Directory.CreateDirectory(bin);
            return Path.Combine(bin, name.Replace('*', FileStar) + " " + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + ".txt");
        }

        public string Delete(string name) { string to = Bin(name); File.Move(PathOf(name), to); return to; }
        public void KeepOld(string name) { if (Exists(name)) File.Copy(PathOf(name), Bin(name)); }

        // "X" -> "X*", then "X* 2", "X* 3"... skipping names in use.
        public string FreeName(string name)
        {
            string s = Regex.Replace(name, @"\*( \d+)?$", "") + "*"; if (!Exists(s)) return s;
            int n = 2; while (Exists(s + " " + n)) n++;
            return s + " " + n;
        }

        public static Preset ReadAny(string file)
        {
            string name = CleanName(NameOf(file));
            if (file.EndsWith(".peace", StringComparison.OrdinalIgnoreCase))
                return Preset.FromPeace(name, File.ReadAllText(file, Encoding.Default));
            return Preset.FromText(name, SafeFile.Read(file));
        }

        // Copies presets in; never overwrites one that is already here.
        public int Import(IEnumerable<string> files, List<string> errors, bool keepTime = false)
        {
            int n = 0;
            foreach (var f in files)
                try { var p = ReadAny(f); if (!Exists(p.Name)) { Save(p); if (keepTime) File.SetLastWriteTime(PathOf(p.Name), File.GetLastWriteTime(f)); n++; } }
                catch (Exception e) { errors.Add(Path.GetFileName(f) + ": " + e.Message); }
            return n;
        }
    }

    // Edits that were dropped without saving, newest first. Only the last 30 are kept.
    public class Drafts
    {
        readonly string dir;
        public Drafts(string d) { dir = d; }
        string[] Files() { return Directory.Exists(dir) ? Directory.GetFiles(dir, "*~*.txt").OrderByDescending(f => Path.GetFileName(f), StringComparer.Ordinal).ToArray() : new string[0]; }

        public void Add(Preset p)
        {
            Directory.CreateDirectory(dir); var old = List();
            if (old.Any(o => o.Name == p.Name && o.SameSound(p))) return;
            SafeFile.Write(Path.Combine(dir, DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + "~" + p.Name.Replace('*', (char)0xFF0A) + ".txt"), p.ToText());
            foreach (var f in Files().Skip(30)) File.Delete(f);
        }

        public List<Preset> List()
        {
            var l = new List<Preset>();
            foreach (var f in Files())
                try
                {
                    string s = Path.GetFileNameWithoutExtension(f); int i = s.IndexOf('~'); var p = Preset.FromText(s.Substring(i + 1).Replace((char)0xFF0A, '*'), SafeFile.Read(f));
                    p.Time = DateTime.ParseExact(s.Substring(0, i), "yyyyMMdd-HHmmss-fff", Num.Inv); l.Add(p);
                }
                catch (FormatException) { }
            return l;
        }
    }

    // Which preset to switch to when Windows changes to a playback device. By device name, so another USB port still counts.
    public class Devices
    {
        readonly string path; public string Last = ""; public readonly Dictionary<string, string> Map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public Devices(string file)
        {
            path = file; string s = SafeFile.Read(path); if (s == null) return;
            foreach (var raw in s.Split('\n')) { string l = raw.TrimEnd('\r'); int t = l.IndexOf('\t'); if (l.StartsWith("last=")) Last = l.Substring(5); else if (l.StartsWith("dev=") && t > 4) Map[l.Substring(4, t - 4)] = l.Substring(t + 1); }
        }
        public void Save() { SafeFile.Write(path, "last=" + Last + "\r\n" + string.Concat(Map.Select(m => "dev=" + m.Key + "\t" + m.Value + "\r\n"))); }
        // "Speakers (2- USB DAC)" is the same unit as "Speakers (USB DAC)".
        public static string Clean(string name) { return Regex.Replace(name, @"\(\d+- ", "("); }
        public void Renamed(string old, string now) { foreach (var k in Map.Where(m => m.Value == old).Select(m => m.Key).ToList()) if (now == null) Map.Remove(k); else Map[k] = now; Save(); }
    }

    // Which headphone each preset is for. Taken from the preset name unless the user picked one.
    public class Phones
    {
        public const string Any = "*", None = "";
        public readonly List<string> Names = new List<string> { "Cosmo", "Para" };
        public string View = "all"; // "all", None (= not assigned) or a headphone
        readonly Dictionary<string, string> tags = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); readonly string path;

        public Phones(string file)
        {
            path = file; string s = SafeFile.Read(path); if (s == null) return; Names.Clear();
            foreach (var raw in s.Split('\n'))
            {
                string l = raw.TrimEnd('\r'); int i = l.IndexOf('='); if (i < 0) continue; string k = l.Substring(0, i), v = l.Substring(i + 1);
                if (k == "phone") Names.Add(v); else if (k == "view") View = v;
                else if (k == "tag") { int t = v.IndexOf('\t'); if (t > 0) tags[v.Substring(0, t)] = v.Substring(t + 1); }
            }
            if (View != "all" && View != None && !Names.Contains(View)) View = "all";
        }

        public void Save()
        {
            SafeFile.Write(path, "view=" + View + "\r\n" + string.Concat(Names.Select(n => "phone=" + n + "\r\n")) + string.Concat(tags.Select(t => "tag=" + t.Key + "\t" + t.Value + "\r\n")));
        }

        // The headphone named first in the preset name.
        public string Guess(string preset)
        {
            if (string.Equals(preset, "FLAT", StringComparison.OrdinalIgnoreCase)) return Any;
            string best = None; int at = int.MaxValue;
            foreach (var n in Names)
                foreach (var key in new[] { n })
                {
                    int i = preset.IndexOf(key, StringComparison.OrdinalIgnoreCase); if (i >= 0 && (i < at || (i == at && n.Length > best.Length))) { at = i; best = n; } // "HD 600 SE" rather than "HD 600"
                }
            return best;
        }

        public string Of(string preset) { string v; return tags.TryGetValue(preset, out v) ? v : Guess(preset); }
        public void Set(string preset, string phone) { if (phone == Guess(preset)) tags.Remove(preset); else tags[preset] = phone; }
        public void Forget(string preset) { tags.Remove(preset); }
        public bool Shows(string preset) { return View == "all" || Of(preset) == View || (View != None && Of(preset) == Any); }

        public void Remove(string phone)
        {
            Names.Remove(phone); foreach (var k in tags.Where(t => t.Value == phone).Select(t => t.Key).ToList()) tags.Remove(k);
            if (View == phone) View = "all";
        }
    }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class MMDeviceEnumerator { }
    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator { int NotUsed(); [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice d); }
    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice { [PreserveSig] int Activate(ref Guid iid, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o); [PreserveSig] int OpenPropertyStore(int access, out IPropertyStore s); [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id); }
    [StructLayout(LayoutKind.Sequential)] struct PropKey { public Guid Id; public int Pid; }
    [StructLayout(LayoutKind.Sequential)] struct PropVar { public ushort Type, R1, R2, R3; public IntPtr A, B; }
    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPropertyStore { int NotUsed1(); int NotUsed2(); [PreserveSig] int GetValue(ref PropKey k, out PropVar v); }

    // Read only: the format Windows sends to the default playback device (the "Format" in Sound settings).
    public class OutputFormat
    {
        public string Device = ""; public int Rate, Bits;
        [DllImport("ole32.dll")] static extern int PropVariantClear(ref PropVar v);

        public static OutputFormat Read()
        {
            try
            {
                IMMDevice d; IPropertyStore s; PropVar v; var r = new OutputFormat();
                if (((IMMDeviceEnumerator)(object)new MMDeviceEnumerator()).GetDefaultAudioEndpoint(0, 1, out d) != 0 || d.OpenPropertyStore(0, out s) != 0) return null;
                var k = new PropKey { Id = new Guid("f19f064d-082c-4e27-bc73-6882a1bb8e4c"), Pid = 0 };
                if (s.GetValue(ref k, out v) != 0) return null;
                if (v.Type == 65 && (long)v.A >= 16 && v.B != IntPtr.Zero) // VT_BLOB holding a WAVEFORMATEX
                {
                    r.Rate = Marshal.ReadInt32(v.B, 4); r.Bits = Marshal.ReadInt16(v.B, 14);
                    if ((ushort)Marshal.ReadInt16(v.B, 0) == 0xFFFE && (long)v.A >= 20 && Marshal.ReadInt16(v.B, 18) > 0) r.Bits = Marshal.ReadInt16(v.B, 18);
                }
                PropVariantClear(ref v);
                k = new PropKey { Id = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), Pid = 14 };
                if (s.GetValue(ref k, out v) == 0) { if (v.Type == 31) r.Device = Marshal.PtrToStringUni(v.A); PropVariantClear(ref v); }
                return r.Rate > 0 ? r : null;
            }
            catch (COMException) { return null; }
        }

        public override string ToString() { return (Rate / 1000.0).ToString("0.###", Num.Inv) + " kHz, " + Bits + "-bit"; }
    }
    [ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioMeterInformation { [PreserveSig] int GetPeakValue(out float peak); [PreserveSig] int GetMeteringChannelCount(out int n); [PreserveSig] int GetChannelsPeakValues(int n, [Out, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 0)] float[] peaks); }

    // The default playback device, and whether Equalizer APO is attached to it (without that no EQ can reach it).
    public static class Output
    {
        public static string DefaultId()
        {
            try { IMMDevice d; string id; return ((IMMDeviceEnumerator)(object)new MMDeviceEnumerator()).GetDefaultAudioEndpoint(0, 1, out d) == 0 && d.GetId(out id) == 0 ? id : ""; }
            catch (COMException) { return ""; }
        }

        // Reads the registry only. When it cannot tell, it says yes, so nothing changes for a normal setup.
        public static bool HasApo(string id)
        {
            int i = id.LastIndexOf('{'); if (i < 0) return true;
            try
            {
                using (var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Render\" + id.Substring(i)))
                {
                    if (k == null) return true;
                    using (var fx = k.OpenSubKey("FxProperties"))
                    {
                        if (fx == null) return false;
                        foreach (var n in fx.GetValueNames())
                        {
                            object v = fx.GetValue(n); var many = v as string[]; string s = many != null ? string.Join(" ", many) : v as string; if (s == null) continue;
                            if (s.IndexOf("EACD2258-FCAC-4FF4-B36D-419E924A6D79", StringComparison.OrdinalIgnoreCase) >= 0 || s.IndexOf("EC1CC9CE-FAED-4822-828A-82A81A6F018F", StringComparison.OrdinalIgnoreCase) >= 0) return true;
                        }
                        return false;
                    }
                }
            }
            catch (System.Security.SecurityException) { return true; } catch (UnauthorizedAccessException) { return true; }
        }
    }

    // Output level of the default playback device, 0..1.
    public class PeakMeter
    {
        IAudioMeterInformation meter; DateTime next; public string Id = ""; public bool HasApo = true; // of the device being measured
        public double Read()
        {
            try
            {
                if (DateTime.UtcNow >= next)
                {
                    next = DateTime.UtcNow.AddSeconds(1); meter = null; string id;
                    IMMDevice d; object o; Guid iid = typeof(IAudioMeterInformation).GUID;
                    if (((IMMDeviceEnumerator)(object)new MMDeviceEnumerator()).GetDefaultAudioEndpoint(0, 1, out d) == 0
                        && d.GetId(out id) == 0 && d.Activate(ref iid, 23, IntPtr.Zero, out o) == 0) { meter = (IAudioMeterInformation)o; Id = id; HasApo = Output.HasApo(id); }
                }
                return Level();
            }
            catch (COMException) { meter = null; return 0; }
        }
        public bool Sides(out double a, out double b) { a = b = 0; int n; if (meter == null || meter.GetMeteringChannelCount(out n) != 0 || n < 1) return false; var p = new float[n]; if (meter.GetChannelsPeakValues(n, p) != 0) return false; a = p[0]; b = p[n > 1 ? 1 : 0]; return true; }
        public double Level() { float p; return meter != null && meter.GetPeakValue(out p) == 0 ? p : 0; } // of the device found last; quick enough for every frame
    }
}
