// Thousands of headphones and earphones to choose from: pick one, pick a target, and the EQ that takes it there is made on the spot.
// The app holds only the names and what they were measured on. The curve itself is fetched once, when somebody asks for it, from
// the public AutoEq collection (github.com/jaakkopasanen/AutoEq, MIT licence); whoever measured it is always named. A file of one's own works too.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace EqGon
{
    // One headphone as one person measured it.
    public class Ear
    {
        public string Name = "", By = "", Form = "over-ear", Family = "gras", Rig = "", Path = ""; // Family: rigs that hear alike, so that a target fits: gras, coupler (711 and its relatives), bk (5128), hms
        public double[] Raw, Over; // 121 points as in Zone.F, level with the middle. Over: with the diffuse field of its rig taken out
        public void Take(double[] raw) { Raw = Bank.Level(raw); var df = Bank.Field(Family); Over = Bank.Level(Raw.Select((v, i) => v - df[i]).ToArray()); }
        public bool In { get { return Form != "over-ear"; } }
        public string RigName { get { return Family == "bk" ? "B&K 5128" : Family == "hms" ? "HMS II.3" : Family == "coupler" ? "711" : "GRAS"; } }
        public string Kind { get { return Form == "in-ear" ? "IEM" : Form == "earbud" ? "Earbud" : "Headphone"; } }

        public string Text() { return "name=" + Name + "\r\nby=" + By + "\r\nform=" + Form + "\r\nfamily=" + Family + "\r\nrig=" + Rig + "\r\npath=" + Path + "\r\nraw=" + string.Join(",", Raw.Select(v => Num.S(Math.Round(v, 2)))) + "\r\n"; }
        public static Ear From(string s)
        {
            var e = new Ear(); double[] raw = null; foreach (var l in s.Split('\n')) { int i = l.IndexOf('='); if (i < 0) continue; string k = l.Substring(0, i), v = l.Substring(i + 1).Trim('\r'); if (k == "name") e.Name = v; else if (k == "by") e.By = v; else if (k == "form") e.Form = v; else if (k == "family") e.Family = v; else if (k == "rig") e.Rig = v; else if (k == "path") e.Path = v; else if (k == "raw") { double d; raw = v.Split(',').Select(x => Num.Try(x, out d) ? d : double.NaN).ToArray(); } }
            if (e.Name == "" || raw == null || raw.Length != Zone.F.Length || raw.Any(double.IsNaN) || !Bank.Knows(e.Family)) return null; e.Take(raw); return e;
        }
    }

    public static class Bank
    {
        public const string Home = "https://raw.githubusercontent.com/jaakkopasanen/AutoEq/7ae0f56d53074872b028649617a22bbb4232feb7/measurements/"; // one fixed state of the collection, the one the names come from
        public static Func<string, byte[]> Fetch = url => { ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; var q = (HttpWebRequest)WebRequest.Create(url); q.UserAgent = "Overtone"; q.Timeout = q.ReadWriteTimeout = 15000; using (var a = q.GetResponse()) using (var s = a.GetResponseStream()) using (var m = new MemoryStream()) { s.CopyTo(m); return m.ToArray(); } };

        static string Resource(string name) { using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name)) using (var g = new GZipStream(s, CompressionMode.Decompress)) using (var r = new StreamReader(g, Encoding.UTF8)) return r.ReadToEnd(); }

        // ---------- the names ----------
        static readonly string[] Order = { "oratory1990", "HypetheSonics", "Kuulokenurkka", "Super Review", "Filk", "kr0mka", "Jaytiss", "Harpo", "Regan Cipher", "RikudouGoku", "Auriculares Argentina", "Rtings" }; // whose curve is offered first
        static List<KeyValuePair<string, List<Ear>>> all;
        public static List<KeyValuePair<string, List<Ear>>> All // by name, each with everyone who measured it
        {
            get
            {
                if (all != null) return all; var l = new List<Ear>(); string[] h = null; foreach (var x in Resource("phones.gz").Split('\n')) { string s = x.Trim('\r'); if (s.StartsWith("# ")) h = s.Substring(2).Split('\t'); else if (s != "" && h != null) l.Add(new Ear { Name = s, By = h[1], Form = h[2], Family = h[3], Rig = h[4], Path = h[0] + "/" + s + ".csv" }); }
                Func<Ear, int> rank = e => { int i = Array.IndexOf(Order, e.By); return (i < 0 ? 50 : i) + (e.Family == "hms" ? 100 : 0); };
                return all = l.GroupBy(e => e.Name, StringComparer.OrdinalIgnoreCase).Select(g => new KeyValuePair<string, List<Ear>>(g.Key, g.OrderBy(rank).ToList())).OrderBy(g => g.Key, StringComparer.CurrentCultureIgnoreCase).ToList();
            }
        }
        static string Fold(string s) { return Regex.Replace(Library.Fold(s), @"[^\p{L}\p{N}]+", " ").Trim(); }
        public static List<KeyValuePair<string, List<Ear>>> Search(string q)
        {
            string f = Fold(q), tight = f.Replace(" ", ""); if (f == "") return All.OrderByDescending(x => x.Value.Count).ToList(); /* what many people measured is what many people own */ var w = f.Split(' '); return All.Select(x => new { X = x, F = " " + Fold(x.Key) }).Where(x => w.All(k => x.F.Contains(k)) || x.F.Replace(" ", "").Contains(tight))
                .OrderBy(x => x.F.EndsWith(" " + f) ? 0 : w.All(k => x.F.Contains(" " + k)) ? 1 : 2).ThenByDescending(x => x.X.Value.Count).ThenBy(x => x.X.Key.Length).Select(x => x.X).ToList(); // "hd 600" before "hd 600 se"
        }

        // ---------- curves ----------
        static Dictionary<string, double[]> fields; static List<string[]> rows;
        static void Rigs() { if (fields != null) return; var f = new Dictionary<string, double[]>(); rows = Resource("rigs.gz").Split('\n').Select(x => x.Trim('\r').Split('\t')).Where(x => x.Length == 5).ToList(); foreach (var x in rows) if (x[0] == "df") f[x[1]] = Parse(x[4]); fields = f; }
        static double[] Parse(string s) { return s.Split(',').Select(x => double.Parse(x, Num.Inv)).ToArray(); }
        public static bool Knows(string family) { Rigs(); return fields.ContainsKey(family); }
        public static double[] Field(string family) { Rigs(); return fields[family]; }
        public static double[] Level(double[] v) { double m = Enumerable.Range(0, v.Length).Where(i => Zone.F[i] >= 157.5 && Zone.F[i] <= 2520).Average(i => v[i]); return v.Select(x => x - m).ToArray(); }

        // Any table of frequencies and levels: AutoEq, squig.link, REW. null: not one.
        public static double[] Curve(string text)
        {
            var f = new List<double>(); var v = new List<double>(); int col = 1; foreach (var l in text.Split('\n'))
            {
                string s = l.Trim(); if (s == "" || s[0] == '*' || s[0] == '#') continue; var a = Regex.Split(s, @"\s*[,;\t]\s*|\s+"); double x, y; if (a.Length < 2) continue; if (!double.TryParse(a[0].Trim('"'), NumberStyles.Float, Num.Inv, out x)) { int r = Array.FindIndex(a, k => k.Trim('"').Equals("raw", StringComparison.OrdinalIgnoreCase)); if (r > 0) col = r; continue; }
                if (a.Length > col && double.TryParse(a[col].Trim('"'), NumberStyles.Float, Num.Inv, out y) && x > 0 && Math.Abs(y) < 250 && (f.Count == 0 || x > f[f.Count - 1])) { f.Add(x); v.Add(y); }
            }
            if (f.Count < 20 || f[0] > 60 || f[f.Count - 1] < 9000) return null; double half = Math.Pow(1000, 1 / 240.0); int from = 0; return Level(Zone.F.Select(q =>
            {
                double sum = 0; int n = 0; while (from < f.Count && f[from] < q / half) from++; for (int i = from; i < f.Count && f[i] < q * half; i++) { sum += v[i]; n++; } if (n > 0) return sum / n;
                int k = f.FindIndex(z => z >= q); if (k < 0) return v[v.Count - 1]; if (k == 0) return v[0]; double t = Math.Log(q / f[k - 1]) / Math.Log(f[k] / f[k - 1]); return v[k - 1] + (v[k] - v[k - 1]) * t;
            }).ToArray());
        }
        public static void Load(Ear e) { if (e.Raw != null) return; var c = Curve(Encoding.UTF8.GetString(Fetch(Home + string.Join("/", e.Path.Split('/').Select(Uri.EscapeDataString))))); if (c == null) throw new IOException(Lang.S("file số đo không đọc được")); e.Take(c); }

        // ---------- targets ----------
        static readonly Dictionary<string, Target[]> targets = new Dictionary<string, Target[]>();
        public static Target[] Targets(Ear e) { return Targets(e.Family, e.In); }
        static Target[] Targets(string family, bool inside)
        {
            string key = family + (inside ? "-in" : "-over"); Target[] o; if (targets.TryGetValue(key, out o)) return o; Rigs(); var l = new List<Target>(); string rig = new Ear { Family = family }.RigName; var df = fields[family];
            foreach (var x in rows) if (x[0] != "df" && x[1] == family && (x[2] == "in") == inside) { var c = Parse(x[4]); var m = Regex.Match(x[3], @"^(.*) \+([\d.]+)$"); string name = x[3]; if (m.Success) { name = m.Groups[1].Value; var b = new Band { Type = "LSC", F = 105, Q = 0.7, G = double.Parse(m.Groups[2].Value, Num.Inv) }; c = c.Select((v, i) => v + b.Db(Zone.F[i], 48000)).ToArray(); } l.Add(Target.Of("tai-" + x[0], name, rig, Level(c))); }
            foreach (double db in new[] { 10.0, 8 }) { double d = db; l.Add(Target.Of("tai-" + key + "-df" + d, Lang.S("Diffuse Field nghiêng ") + d + " dB", rig, Level(df.Select((v, i) => v - d * Math.Log10(Zone.F[i] / 1000) / 3).ToArray()))); }
            l.Add(Target.Of("tai-" + key + "-df", "Diffuse Field", rig, df)); if (family == "bk") l.Add(Target.Of("tai-" + key + "-giua", Lang.S("Giữa vùng chuẩn"), rig, Level(df.Select((v, i) => v + (Zone.Hi[i] + Zone.Lo[i]) / 2).ToArray()))); return targets[key] = l.ToArray();
        }
        public static Target Find(string key) { foreach (var f in new[] { "gras", "coupler", "bk", "hms" }) foreach (bool i in new[] { false, true }) { var t = Targets(f, i).FirstOrDefault(x => x.Key == key); if (t != null) return t; } return null; }
    }

    public partial class App
    {
        // ---------- headphones with a curve of their own ----------
        readonly Dictionary<string, Ear> ears = new Dictionary<string, Ear>(StringComparer.OrdinalIgnoreCase); Target targetHome; bool homeRead; // targetHome: what was chosen for the Cosmo and the Para, while another headphone is on
        string EarDir { get { return Path.Combine(data, "TaiNghe"); } }
        void ReadEars() { if (Directory.Exists(EarDir)) foreach (var f in Directory.GetFiles(EarDir, "*.txt")) { string s = SafeFile.Read(f); var e = s == null ? null : Ear.From(s); if (e != null) ears[e.Name] = e; } }
        void KeepEar(Ear e) { Directory.CreateDirectory(EarDir); SafeFile.Write(Path.Combine(EarDir, Library.Clean(e.Name) + ".txt"), e.Text()); ears[e.Name] = e; }
        void DropEar(string name) { ears.Remove(name); try { File.Delete(Path.Combine(EarDir, Library.Clean(name) + ".txt")); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        // A preset for no headphone in particular is looked at on the one chosen in the list.
        Ear EarOf(string ph) { Ear e; return ears.TryGetValue(ph == Phones.None || ph == Phones.Any ? phones.View : ph, out e) ? e : null; }
        bool Known(string ph) { return EarOf(ph) != null || Measured(ph); }
        void UseEar(Ear e)
        {
            if (Zone.Own == e && (target == null || Target.List.Contains(target))) return; if (Zone.Own == null && e != null && !homeRead) targetHome = target; homeRead = false; Zone.Own = e; graph.InvalidateVisual();
            if (e == null) target = Target.All.Contains(targetHome) ? targetHome : null; else if (target != null && !Target.List.Contains(target)) target = Target.List[0];
        }

        // ---------- the window to choose in ----------
        List<Ear> bankPick; Ear bankEar; Target bankTarget; bool bankBusy; int bankAsk;
        class BankRow { public string Name { get; set; } public string Sub { get; set; } public List<Ear> Ears; }
        void WireBank()
        {
            var find = F<TextBox>("BankFind"); var l = F<ListBox>("BankList"); find.TextChanged += delegate { F<TextBlock>("BankHint").Visibility = find.Text == "" ? Visibility.Visible : Visibility.Collapsed; FillBank(); };
            find.PreviewKeyDown += (o, e) => { if (e.Key == Key.Down || e.Key == Key.Up) { e.Handled = true; int i = l.SelectedIndex + (e.Key == Key.Down ? 1 : -1); if (i >= 0 && i < l.Items.Count) { l.SelectedIndex = i; l.ScrollIntoView(l.SelectedItem); } } else if (e.Key == Key.Enter) { e.Handled = true; GoBank(); } };
            l.SelectionChanged += delegate { var r = l.SelectedItem as BankRow; if (r != null) PickBank(r.Ears, null); }; l.MouseDoubleClick += delegate { GoBank(); }; F<Button>("BankBy").Click += delegate { BankByMenu(); }; F<Button>("BankTarget").Click += delegate { BankTargetMenu(); }; F<Button>("BankGo").Click += delegate { GoBank(); }; F<Button>("BankFile").Click += delegate { BankFile(); }; F<Button>("BankClose").Click += delegate { CloseBank(); };
            F<Grid>("Bank").PreviewKeyDown += (o, e) => { if (e.Key == Key.Escape) { e.Handled = true; CloseBank(); } };
        }
        void OpenBank()
        {
            if (comparing || probing) return; SetGaze(false); CloseSlider(); bankPick = null; bankEar = null; BankSay(Lang.S("Số đo được tải từ kho AutoEq trên GitHub khi bạn bấm Khớp ngay. Tải một lần, sau đó không cần mạng.")); F<Grid>("Bank").Visibility = Visibility.Visible; F<TextBox>("BankFind").Text = ""; FillBank(); ShowBank(); F<TextBox>("BankFind").Focus();
        }
        void CloseBank() { bankAsk++; bankBusy = false; F<Grid>("Bank").Visibility = Visibility.Collapsed; graph.Focus(); }
        void BankSay(string s) { F<TextBlock>("BankNote").Text = s; }
        void FillBank()
        {
            var g = Bank.Search(F<TextBox>("BankFind").Text); var l = F<ListBox>("BankList"); l.ItemsSource = g.Select(x => new BankRow { Name = x.Key, Ears = x.Value, Sub = x.Value[0].Kind + ", " + (x.Value.Count == 1 ? x.Value[0].By : x.Value.Count + Lang.S(" bản đo")) }).ToList(); F<TextBlock>("BankCount").Text = g.Count + Lang.S(" mẫu"); if (F<TextBox>("BankFind").Text != "" && g.Count > 0) l.SelectedIndex = 0;
        }
        void PickBank(List<Ear> l, Ear one) { bankPick = l; bankEar = one ?? l[0]; var t = Bank.Targets(bankEar); if (!t.Contains(bankTarget)) bankTarget = t[0]; ShowBank(); }
        void ShowBank()
        {
            bool any = bankEar != null; F<Button>("BankGo").IsEnabled = any && !bankBusy; F<StackPanel>("BankChoice").Visibility = any ? Visibility.Visible : Visibility.Hidden; if (!any) return; F<Button>("BankBy").Content = bankEar.By + ", " + bankEar.RigName + (bankPick.Count > 1 ? "  ▾" : ""); F<Button>("BankBy").IsEnabled = bankPick.Count > 1; F<Button>("BankTarget").Content = bankTarget.Name + "  ▾"; F<Button>("BankGo").Content = bankBusy ? Lang.S("Đang tải") : Lang.S("Khớp ngay");
        }
        ContextMenu BankByMenu() { var m = MenuAt(F<Button>("BankBy"), PlacementMode.Top); foreach (var x in bankPick) { var e = x; Add(m, e.By + ", " + e.RigName, delegate { PickBank(bankPick, e); }, e == bankEar); } if (!test) m.IsOpen = true; return m; }
        ContextMenu BankTargetMenu() { var m = MenuAt(F<Button>("BankTarget"), PlacementMode.Top); foreach (var x in Bank.Targets(bankEar)) { var t = x; Add(m, t.Name, delegate { bankTarget = t; ShowBank(); }, t == bankTarget); } if (!test) m.IsOpen = true; return m; }

        void GoBank()
        {
            if (bankEar == null || bankBusy) return; var e = bankEar; var t = bankTarget; Ear have; if (ears.TryGetValue(e.Name, out have) && have.Path == e.Path && have.By == e.By && e.Raw == null) e = have; if (e.Raw != null) { Snap(e, t); return; }
            bankBusy = true; int ask = ++bankAsk; ShowBank(); BankSay(Lang.S("Đang tải số đo của ") + e.By + "..."); new Thread(delegate ()
            {
                string bad = null; try { Bank.Load(e); } catch (Exception x) { bad = x is WebException ? Lang.S("không vào được mạng") : x.Message; } // whatever the net or the file does wrong
                w.Dispatcher.BeginInvoke((Action)delegate { if (ask != bankAsk) return; bankBusy = false; if (bad != null) { ShowBank(); BankSay(Lang.S("Chưa tải được: ") + bad + Lang.S(". Thử lại, chọn bản đo khác, hoặc nhập file số đo.")); return; } Snap(e, t); });
            }) { IsBackground = true }.Start();
        }
        // The headphone joins the list and a new EQ for it starts to play.
        void Snap(Ear e, Target t)
        {
            CloseBank(); Guard(delegate
            {
                try { KeepEar(e); } catch (IOException x) { note = Lang.S("LỖI lưu số đo: ") + x.Message; UpdateStatus(); return; } catch (UnauthorizedAccessException x) { note = Lang.S("LỖI lưu số đo: ") + x.Message; UpdateStatus(); return; }
                if (!phones.Names.Contains(e.Name, StringComparer.OrdinalIgnoreCase)) phones.Names.Add(e.Name); phones.View = e.Name; phones.Save(); UseEar(null); UseEar(e); var flat = new Preset(); double was = t.Off(flat); var q = Matching.Make(flat, t, 1, 0); if (!AddPreset(q, e.Name)) return; target = t; var p = presets.FirstOrDefault(x => x.Name == q.Name); if (p != null) Use(p); SaveState();
                note = e.Name + Lang.S(" đã theo ") + t.Name + Lang.S(", lệch từ ") + Num.S(Math.Round(was, 1)) + Lang.S(" còn ") + Num.S(Math.Round(t.Off(q), 1)) + Lang.S(" dB. Số đo: ") + e.By + "." + (Matching.Short(flat, t, 1) ? Lang.S(" Tai này hụt tiếng quá nhiều nên chỉ nâng tối đa 12 dB.") : ""); UpdateStatus();
            });
        }

        // A curve of one's own. Two files of one headphone, left and right, become their mean.
        void BankFile() { var d = new Microsoft.Win32.OpenFileDialog { Multiselect = true, Filter = Lang.S("Số đo") + " (*.txt;*.csv;*.frd)|*.txt;*.csv;*.frd" }; if (d.ShowDialog(w) == true) TakeCurves(d.FileNames); }
        void TakeCurves(string[] files)
        {
            var c = new List<double[]>(); foreach (var f in files.Take(8)) { double[] v = null; try { v = new FileInfo(f).Length > 20000000 ? null : Bank.Curve(Tags.Text(File.ReadAllBytes(f))); } catch (IOException) { } catch (UnauthorizedAccessException) { } if (v != null) c.Add(v); }
            if (c.Count == 0) { BankSay(Lang.S("File này không phải bảng tần số và dB từ 20 Hz tới trên 9 kHz.")); return; } string name = Regex.Replace(Path.GetFileNameWithoutExtension(files[0]), @"\s*[\(\[]?\b(L|R|left|right|avg|average)\d*\b[\)\]]?\s*$", "", RegexOptions.IgnoreCase).Trim(); if (name == "") name = Lang.S("Tai của tôi");
            Ask(Lang.S("Số đo này đo trên máy nào?"), Lang.S("Chọn đúng thì target mới khớp. Trang squig.link thường ghi ở phần giới thiệu: IEM hầu hết là 711, headphone hầu hết là GRAS hoặc KB."), name, new[] { Lang.S("Hủy"), "B&K 5128", "IEM, 711", "Headphone, GRAS" }, k =>
            {
                if (k == 0) return; string n = Regex.Replace(dlgBox.Text, @"\s+", " ").Trim(); if (n == "") n = name; var e = new Ear { Name = n, By = Lang.S("file của bạn"), Form = k == 2 ? "in-ear" : "over-ear", Family = k == 1 ? "bk" : k == 2 ? "coupler" : "gras", Rig = "?", Path = Path.GetFileName(files[0]) }; e.Take(Enumerable.Range(0, Zone.F.Length).Select(i => c.Average(x => x[i])).ToArray()); PickBank(new List<Ear> { e }, e); F<ListBox>("BankList").SelectedItem = null; BankSay(Lang.S("Đã đọc ") + n + Lang.S(". Chọn target rồi bấm Khớp ngay."));
            });
        }
    }
}
