using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

[assembly: AssemblyTitle("Overtone")]
[assembly: AssemblyProduct("Overtone")]
// The number of the next release; raise it here, the Look panel and the file's properties follow.
[assembly: AssemblyVersion("1.6.0.0")]

namespace EqGon
{
    public class Item
    {
        public Preset P; public bool Pinned; public int Order;
        public string Name { get { return P.Name; } }
        public string Tip { get { return P.Name + Lang.S("\n(kéo để sắp xếp, nhấp đúp để bỏ chỉnh sửa chưa lưu, chuột phải để đổi tên hoặc xóa)"); } }
        public string Star { get { return Pinned ? "★" : "☆"; } }
        public static readonly SolidColorBrush StarOn = new SolidColorBrush(App.Teal); public static readonly SolidColorBrush StarOut = new SolidColorBrush(Colors.Gray); public Brush StarBrush { get { return Pinned ? StarOn : StarOut; } } // StarOn changes with the accent colour, StarOut with dark and light
        public string Group { get { return Pinned ? Lang.S("Hay dùng") : Lang.S("Tất cả"); } }
        public Geometry Thumb
        {
            get
            {
                var g = new StreamGeometry();
                using (var c = g.Open())
                    for (int i = 0; i <= 28; i++)
                    {
                        var pt = new Point(i * 1.5, 11 - Math.Max(-10, Math.Min(10, P.Db(20 * Math.Pow(1000, i / 28.0)) * 1.1)));
                        if (i == 0) c.BeginFigure(pt, false, false); else c.LineTo(pt, true, true);
                    }
                g.Freeze(); return g;
            }
        }
    }

    public partial class App
    {
        // Pinned on first run, in this order.
        static readonly string[] FirstPins = { "FLAT" };
        const string RunKey = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Run";

        readonly string data; readonly ApoConfig apo; readonly Store store; readonly bool test;
        readonly Window w; readonly Graph graph = new Graph();
        readonly AntiClip clip = new AntiClip(); readonly PeakMeter meter = new PeakMeter(); readonly Stopwatch clock = Stopwatch.StartNew();
        readonly List<Preset> undo = new List<Preset>();
        List<Preset> presets = new List<Preset>(); List<string> pins = new List<string>();
        Preset cur = new Preset(), saved; bool eqOn = true, owned, syncing, quitting, dirtyLive, antiClip = true, keepLevel = true, showZone = true, after;
        int repairs; double repairWindow, nextCheck; string note = "", stamp = "";
        Forms.NotifyIcon tray; Forms.ToolStripMenuItem autoRun;

        readonly TextBox search, preBox, dlgBox; readonly ListBox list; readonly Slider pre; readonly StackPanel bands, dlgButtons;
        readonly TextBlock title, status, bandTitle, clipText, dlgTitle, dlgText, bannerText, searchHint;
        readonly Button power, save, undoBtn; readonly Border banner, meterBar; readonly CheckBox antiBox, keepBox, zoneBox; readonly RadioButton tabEq, tabAfter; readonly Grid dialog, meterHost;
        Action dialogDefault;
        readonly Spectrum spectrum = new Spectrum(); readonly CheckBox specBox; bool showSpec; /* off unless asked: capturing the output looks like microphone use to security software */ readonly Devices devices; string device = "";
        bool blind, flip, heard1, heard2; int round, votesB; const int Rounds = 8; readonly Random dice = new Random();
        List<string> order = new List<string>(); // hand-made order of the unpinned presets; presets not in it are new and come first
        readonly Grid listHost; readonly Border dropLine; Item held; Point heldAt; bool sorting; DispatcherTimer edgeScroll;
        readonly Phones phones; readonly Drafts drafts; string phone = Phones.None; // phone: headphone of the EQ being edited
        bool comparing, playB; Preset rival; int solo;                        // A/B: A is cur, B is rival. solo: regions listened to alone, one bit each
        readonly Button phoneBtn; readonly Border compareBar; readonly RadioButton playABtn, playBBtn; readonly TextBlock nameA, nameB, compareText; readonly WrapPanel dlgPhones;

        T F<T>(string n) where T : class { return (T)w.FindName(n); }

        App(string apoDir, string dataDir, bool testMode)
        {
            data = dataDir; test = testMode; Directory.CreateDirectory(data);
            apo = new ApoConfig(apoDir, Path.Combine(data, "config-goc.txt"));
            store = new Store(Path.Combine(data, "Presets"));
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("Main.xaml")) w = (Window)XamlReader.Parse(Lang.Window(new StreamReader(s, System.Text.Encoding.UTF8).ReadToEnd())); FillSkin(); PaintAccent(Teal); w.Resources.MergedDictionaries.Add(look); if (Application.Current != null) Application.Current.Resources.MergedDictionaries.Add(look); // menus look there
            search = F<TextBox>("Search"); preBox = F<TextBox>("PreBox"); dlgBox = F<TextBox>("DlgBox"); list = F<ListBox>("List"); pre = F<Slider>("Pre");
            bands = F<StackPanel>("Bands"); dlgButtons = F<StackPanel>("DlgButtons"); title = F<TextBlock>("Title"); status = F<TextBlock>("Status");
            bandTitle = F<TextBlock>("BandTitle"); clipText = F<TextBlock>("ClipText"); dlgTitle = F<TextBlock>("DlgTitle"); dlgText = F<TextBlock>("DlgText");
            bannerText = F<TextBlock>("BannerText"); searchHint = F<TextBlock>("SearchHint"); power = F<Button>("Power"); save = F<Button>("Save"); undoBtn = F<Button>("Undo");
            banner = F<Border>("Banner"); meterBar = F<Border>("Meter"); dialog = F<Grid>("Dialog"); meterHost = F<Grid>("MeterHost"); antiBox = F<CheckBox>("AntiClip"); keepBox = F<CheckBox>("KeepLevel"); zoneBox = F<CheckBox>("ShowZone"); tabEq = F<RadioButton>("TabEq"); tabAfter = F<RadioButton>("TabAfter");
            var layers = new Grid(); layers.Children.Add(backdrop); layers.Children.Add(pane); layers.Children.Add(lift); layers.Children.Add(spectrum); pane.SetBinding(UIElement.OpacityProperty, new System.Windows.Data.Binding("Opacity") { Source = backdrop }); graph.ZoneShape = pane.Shape; spectrum.Rope = () => graph.Rope; spectrum.Trouble = s => { try { File.AppendAllText(Path.Combine(this.data, "loi.txt"), DateTime.Now + " " + s + "\r\n"); } catch (IOException) { } }; layers.Children.Add(graph); F<Border>("GraphHost").Child = layers; F<Grid>("GraphRoom").Children.Add(rim); aurora.Ticked = rim.Step; specBox = F<CheckBox>("ShowSpec"); devices = new Devices(Path.Combine(data, "thiet-bi.txt")); phoneBtn = F<Button>("Phone"); compareBar = F<Border>("CompareBar"); playABtn = F<RadioButton>("PlayA"); playBBtn = F<RadioButton>("PlayB");
            nameA = F<TextBlock>("NameA"); nameB = F<TextBlock>("NameB"); compareText = F<TextBlock>("CompareText"); dlgPhones = F<WrapPanel>("DlgPhones"); listHost = F<Grid>("ListHost"); dropLine = F<Border>("DropLine");
            phones = new Phones(Path.Combine(data, "tai-nghe.txt")); drafts = new Drafts(Path.Combine(data, "Ban nhap"));

            Skin.Light = Skin.Day = false; ReadEars(); LoadState(); Wire(); WireBank(); WireSkin(); RefreshList(true); ShowPreset(); if (Skin.Light) { Dress(); sky.Turn(true, false); SkyTip(); }
            if (owned) Push(); // the file already says this unless the app died while comparing or soloing
            var timer = new DispatcherTimer(DispatcherPriority.Normal) { Interval = TimeSpan.FromMilliseconds(50) };
            timer.Tick += delegate { try { Tick(); } catch (Exception e) { TickBroke(e); } }; timer.Start(); // an exception that gets out of here stops a WPF timer for good, and with it the EQ, the search and the spectrum
        }

        // ---------- state ----------
        string StatePath { get { return Path.Combine(data, "state.txt"); } }
        string LivePath { get { return Path.Combine(data, "live.txt"); } }

        void LoadState()
        {
            var errors = new List<string>(); string st = SafeFile.Read(StatePath); string name = "";
            if (st == null)
            {
                store.Import(Directory.GetFiles(apo.Dir, "*.peace"), errors, true);
                pins = FirstPins.Where(store.Exists).ToList();
            }
            else foreach (var l in st.Split('\n'))
            {
                int i = l.IndexOf('='); if (i < 0) continue; string k = l.Substring(0, i), v = l.Substring(i + 1).Trim(); double d;
                if (k == "pin") pins.Add(v); else if (k == "order") order.Add(v); else if (k == "preset") name = v; else if (k == "on") eqOn = v != "0"; else if (k == "anticlip") antiClip = v != "0"; else if (k == "keeplevel") keepLevel = v != "0"; else if (k == "zone") showZone = v != "0"; else if (k == "after") after = v == "1"; else if (k == "clipdevice") clipDevice = v; else if (k == "sharp") sharp = v == "1"; else if (k == "lyric") lyric = v == "1"; else if (k == "grid") graph.ShowGrid = v != "0"; else if (k == "curve") graph.ShowCurve = v != "0"; else if (k == "speclook") spectrum.Look = v == "0" ? 4 : v == "2" ? 3 : 0; else if (k == "specstyle") { int n; if (int.TryParse(v, out n)) spectrum.Look = n; } else if (k == "specalso") { int n; if (int.TryParse(v, out n)) spectrum.Also = n; } else if (k == "specblue") spectrum.Tinted = v != "1"; else if (k == "light") Skin.Light = v == "1"; else if (k == "bigcover") big = v == "1"; else if (k == "trans") trans = v == "1"; else if (k == "eco") eco = v == "1"; else if (k == "vu") vu = v == "1"; else if (k == "vubar") vuBar = v == "1"; else if (k == "vuface") vuWarm = v == "1"; else if (k == "vuzero") { double z; if (Num.Try(v, out z)) vuZero = Math.Max(-20, Math.Min(-6, z)); } else if (k == "zonelook") { double z; if (Num.Try(v, out z)) SetZoneLook(z); } else if (k == "target") target = Target.Find(v); else if (k == "targethome") { targetHome = Target.Find(v); homeRead = true; } else if (k == "accentauto") accentAuto = v != "0"; else if (k == "accent") { try { accent = (Color)ColorConverter.ConvertFromString(v); accent.A = 255; } catch (FormatException) { } } else if (k == "quiet") { double qv; if (Num.Try(v, out qv)) quiet = Math.Max(0, Math.Min(LowLevel.Max, qv)); } else if (k == "ambient") ambient = v == "1"; else if (k == "follow") follow = v == "1"; else if (k == "motion") motion = v != "0"; else if (k == "rim") rimOn = v == "1"; else if (k == "list") listOn = v != "0"; else if (k == "band") bandOn = v != "0"; else if (k == "level") levelOn = v != "0"; else if (k == "spec") showSpec = v == "1"; else if (k == "picture") { double pv; if (Num.Try(v, out pv)) backdrop.Opacity = Math.Max(0, Math.Min(0.8, pv)); } else if (k == "blur") { double bv; if (Num.Try(v, out bv)) soft = Math.Max(0, Math.Min(1, bv)); }
                else if (k == "reduction" && Num.Try(v, out d)) clip.Reduction = Math.Max(0, Math.Min(AntiClip.Max, d));
            }
            presets = store.Load(errors); stamp = store.Stamp(); owned = apo.Owned;
            string live = SafeFile.Read(LivePath);
            if (live != null && owned) { try { cur = Preset.FromText(name, live); } catch (FormatException) { } }
            else
            {
                if (live != null) try { var d = Preset.FromText(name, live); var o = presets.FirstOrDefault(p => p.Name == name); if (d.Bands.Count > 0 && !d.SameSound(o)) drafts.Add(d); } catch (FormatException) { }
                // Start from what is playing now, so switching over does not change the sound.
                cur = apo.CurrentForeign() ?? new Preset(); eqOn = true; clip.Reduction = 0;
                var same = presets.FirstOrDefault(p => ApoConfig.Render(p, true, 0) == ApoConfig.Render(cur, true, 0));
                if (same != null) cur = same.Clone();
            }
            saved = presets.FirstOrDefault(p => p.Name == cur.Name); phone = phones.Of(cur.Name);
            if (errors.Count > 0) note = Lang.S("Không đọc được ") + errors.Count + " preset: " + errors[0];
            SaveState();
        }

        void SaveState()
        {
            var s = "preset=" + cur.Name + "\r\non=" + (eqOn ? "1" : "0") + "\r\nanticlip=" + (antiClip ? "1" : "0") + "\r\nkeeplevel=" + (keepLevel ? "1" : "0") + "\r\nzone=" + (showZone ? "1" : "0") + "\r\nafter=" + (after ? "1" : "0") + "\r\nreduction=" + Num.S(clip.Reduction) + "\r\nambient=" + (ambient ? "1" : "0") + "\r\nfollow=" + (follow ? "1" : "0") + "\r\nmotion=" + (motion ? "1" : "0") + "\r\nrim=" + (rimOn ? "1" : "0") + "\r\nlist=" + (listOn ? "1" : "0") + "\r\nband=" + (bandOn ? "1" : "0") + "\r\nlevel=" + (levelOn ? "1" : "0") + "\r\ngrid=" + (graph.ShowGrid ? "1" : "0") + "\r\ncurve=" + (graph.ShowCurve ? "1" : "0") + "\r\nlang=" + langNext + "\r\nspecstyle=" + spectrum.Look + "\r\nspecalso=" + spectrum.Also + "\r\nspecblue=" + (spectrum.Tinted ? "0" : "1") + "\r\nlight=" + (Skin.Light ? "1" : "0") + "\r\nbigcover=" + (big ? "1" : "0") + "\r\ntrans=" + (trans ? "1" : "0") + (eco == null ? "" : "\r\neco=" + (eco.Value ? "1" : "0")) + "\r\nvu=" + (vu ? "1" : "0") + "\r\nvubar=" + (vuBar ? "1" : "0") + "\r\nvuface=" + (vuWarm ? "1" : "0") + "\r\nvuzero=" + Num.S(vuZero) + "\r\nzonelook=" + Num.S(Math.Round(Graph.ZoneLook, 2)) + "\r\ntarget=" + (target == null ? "" : target.Key) + (Zone.Own == null ? "" : "\r\ntargethome=" + (targetHome == null ? "" : targetHome.Key)) + "\r\nlyric=" + (lyric ? "1" : "0") + "\r\nsharp=" + (sharp ? "1" : "0") + "\r\naccent=" + accent + "\r\naccentauto=" + (accentAuto ? "1" : "0") + "\r\nquiet=" + Num.S(quiet) + "\r\nclipdevice=" + clipDevice + "\r\nspec=" + (showSpec ? "1" : "0") + "\r\npicture=" + Num.S(Math.Round(backdrop.Opacity, 2)) + "\r\nblur=" + Num.S(soft) + "\r\n" + string.Concat(pins.Select(p => "pin=" + p + "\r\n")) + string.Concat(order.Select(p => "order=" + p + "\r\n"));
            SafeFile.Write(LivePath, cur.ToText()); SafeFile.Write(StatePath, s);
        }

        double sent = 99, settle; bool lowering;
        void Push()
        {
            dirtyLive = false; TellPlan(); if (!owned) return;
            bool on; var heard = Audible(out on);
            // The meter still shows the louder sound from before for a moment; that must not count as clipping of the new level.
            double real = ApoConfig.RealPre(heard, on, clip.Reduction, antiClip, keepLevel); if (real < sent - 0.01 && !lowering) settle = clock.Elapsed.TotalSeconds + 1; sent = real;
            try { apo.Apply(ApoConfig.Render(heard, on, clip.Reduction, antiClip, keepLevel) + Graph.SoloBranches(solo)); SaveState(); note = ""; }
            catch (Exception e) { note = Lang.S("LỖI ghi EQ: ") + e.Message; }
            UpdateStatus();
        }

        // The same EQ for the player, which uses it only while it plays straight to the DAC.
        void TellPlan()
        {
            if (player == null) return; bool on; var p = Audible(out on); var runs = Graph.Runs(solo); player.Eq = new EqPlan(ApoConfig.RealPre(p, on, clip.Reduction, antiClip, keepLevel), on ? p.Bands : new List<Band>(), runs.Count > 1 ? runs.Select(x => Graph.SoloBands(x[0], x[1])) : null);
            double[] tilt = null; if (!Inner && owned && reaches) { double pre = ApoConfig.RealPre(p, on, clip.Reduction, antiClip, keepLevel); tilt = new double[121]; for (int i = 0; i < 121; i++) tilt[i] = pre + (on ? p.Db(Zone.F[i]) : 0); } spectrum.Tilt = tilt;
        }
        bool Inner { get { return ours && player != null && player.Straight; } } // own songs, straight to the DAC: the EQ works on every device

        bool Modified { get { return saved == null ? cur.Bands.Count > 0 || cur.Name != "" : !cur.SameSound(saved); } }

        // ---------- what is played ----------
        Preset Shown { get { return comparing && playB && rival != null ? rival : cur; } }

        // How much each side is turned down so that both are equally loud. Never turns anything up.
        double Trim(bool b)
        {
            if (rival == null) return 0;
            double la = Level(cur), lb = Level(rival); return Math.Round(Math.Min(la, lb) - (b ? lb : la), 1);
        }
        double Level(Preset p) { p = Loud(p); return p.Loudness() - p.Pre + ApoConfig.RealPre(p, true, 0, antiClip, keepLevel); }

        // The EQ that is sent out: the current one, or side A/B at equal loudness, with everything outside the solo region cut.
        Preset Audible(out bool on)
        {
            on = eqOn; var p = on ? Loud(Shown) : Shown;
            if (!comparing && solo == 0) return p;
            var q = on ? p.Clone() : new Preset(); q.Pre = ApoConfig.RealPre(p, on, 0, antiClip, keepLevel) + (comparing ? Trim(playB) : 0);
            if (solo != 0) { var runs = Graph.Runs(solo); if (runs.Count == 1) q.Bands.AddRange(Graph.SoloBands(runs[0][0], runs[0][1])); on = true; } // more than one: see SoloBranches
            return q;
        }

        void ToggleSolo(int region, bool add) { int bit = 1 << region; solo = add ? solo ^ bit : solo == bit ? 0 : bit; if (solo == Graph.AllRegions) solo = 0; ShowPlayed(); }

        void ShowPlayed()
        {
            graph.Preset = Shown; graph.Other = comparing && rival != null ? (playB ? cur : rival) : null; graph.ShowsB = comparing && playB && rival != null; graph.Locked = comparing; graph.Solo = solo; graph.EqOn = eqOn;
            if (comparing) graph.Selected = -1; graph.InvalidateVisual(); SyncCompare(); UpdateStatus(); Push();
        }

        void SyncCompare()
        {
            compareBar.Visibility = comparing ? Visibility.Visible : Visibility.Collapsed; F<Button>("Compare").Visibility = comparing ? Visibility.Collapsed : Visibility.Visible;
            foreach (var n in new[] { "HeadButtons", "BandPanel", "NewEq", "Import", "Pre", "PreBox", "Power", "Reset", "Macros", "PullIn", "MatchNow", "Rate" }) { var u = (FrameworkElement)w.FindName(n); u.IsEnabled = !comparing; u.Opacity = comparing ? 0.4 : 1; }
            antiBox.IsEnabled = keepBox.IsEnabled = !comparing; listHost.IsEnabled = phoneBtn.IsEnabled = !blind; listHost.Opacity = blind ? 0.4 : 1;
            graph.Hidden = blind; if (!comparing) return;
            var use = F<Button>("CompareUse"); use.Content = blind ? Lang.S("Chọn bản này") : Lang.S("Dùng bản này"); use.IsEnabled = !blind || (heard1 && heard2); use.Opacity = use.IsEnabled ? 1 : 0.4; use.ToolTip = blind ? Lang.S("Cần nghe cả hai bản trước khi chọn") : Lang.S("Kết thúc, giữ bản đang nghe");
            F<Button>("Blind").Visibility = rival != null && !blind ? Visibility.Visible : Visibility.Collapsed; compareText.Text = "";
            if (blind) { nameA.Text = Lang.S("Bản 1"); nameB.Text = Lang.S("Bản 2"); playABtn.ToolTip = playBBtn.ToolTip = null; syncing = true; playABtn.IsChecked = playB == flip; playBBtn.IsChecked = playB != flip; syncing = false; return; }
            nameA.Text = "A   " + (cur.Name == "" ? Lang.S("Chưa đặt tên") : cur.Name) + (Modified ? Lang.S(" (đang sửa)") : ""); nameB.Text = rival == null ? Lang.S("B   (chọn trong danh sách)") : "B   " + rival.Name;
            syncing = true; playBBtn.IsEnabled = rival != null; playABtn.IsChecked = !playB; playBBtn.IsChecked = playB; syncing = false;
            double ta = Trim(false), tb = Trim(true);
            compareText.Text = rival == null ? Lang.S("Chọn một EQ trong danh sách làm bản B.") : "";
            playABtn.ToolTip = ta < -0.04 ? Lang.S("Đã hạ ") + Num.S(-ta) + Lang.S(" dB cho bằng B") : null; playBBtn.ToolTip = tb < -0.04 ? Lang.S("Đã hạ ") + Num.S(-tb) + Lang.S(" dB cho bằng A") : null;
        }

        void StartCompare()
        {
            EndProbe(true); if (dirtyLive) Push(); comparing = true; playB = false; eqOn = true;
            rival = Modified && saved != null ? saved : null; // an edited EQ is compared with its saved version first
            ShowPlayed(); RefreshList();
        }

        // keep: go on with the side that is playing. Otherwise back to A.
        void EndCompare(bool keep)
        {
            var b = keep && playB ? rival : null; comparing = playB = blind = flip = false; rival = null; ShowPlayed(); ShowPreset(); RefreshList();
            if (b != null) Load(presets.FirstOrDefault(p => p.Name == b.Name) ?? b);
        }

        // ---------- timer ----------
        readonly HashSet<string> broke = new HashSet<string>();
        // The output level glides on every frame of the screen, like the spectrum: up at once, down slowly. Only moved, never laid out anew, and at rest when nothing sounds or nobody can see it.
        readonly TranslateTransform barAt = new TranslateTransform(); Func<double> barFrom = null; double barNow = -48, barTop = -48, barWait; TimeSpan barLast; bool barRuns;
        bool BarSeen { get { return meterHost.IsVisible && w.WindowState != WindowState.Minimized; } }
        void RunBar(bool on) { if (on == barRuns || on && !BarSeen) return; barRuns = on; barLast = TimeSpan.Zero; if (on) { meterBar.RenderTransform = barAt; CompositionTarget.Rendering += BarFrame; } else { CompositionTarget.Rendering -= BarFrame; barNow = barTop = -48; ShowBar(); } }
        void BarFrame(object o, EventArgs a) { if (!Pace.Due(a)) return; var now = ((RenderingEventArgs)a).RenderingTime; double dt = (now - barLast).TotalSeconds; if (dt <= 0) return; bool first = barLast == TimeSpan.Zero; barLast = now; StepBar(first ? 0.016 : Math.Min(dt, 0.1)); if (!BarSeen || barNow < -47.8 && barTop <= -48) RunBar(false); }
        void StepBar(double dt)
        {
            barWait += dt; if (barWait >= 0.0155) { double p = 0; try { p = barFrom != null ? barFrom() : Inner && player.Playing ? player.TakeLevel() : meter.Level(); } catch (COMException) { } barTop = Math.Max(-48, Math.Max(p > 0.001 ? 20 * Math.Log10(Math.Min(1, p)) : -60, barTop - 24 * barWait)); barWait = 0; } // the peaks sink by 24 dB a second
            barNow += (barTop - barNow) * (1 - Math.Exp(-dt / (barTop > barNow ? 0.04 : 0.09))); ShowBar();
        }
        void ShowBar() { double wide = meterHost.ActualWidth; barAt.X = -wide * Math.Min(1, -barNow / 48); var v = barNow > -47.8 ? Visibility.Visible : Visibility.Hidden; if (meterBar.Visibility != v) meterBar.Visibility = v; var c = meterHost.Clip as RectangleGeometry; if (c == null || c.Rect.Width != wide) { c = new RectangleGeometry(new Rect(0, 0, wide, meterHost.ActualHeight), 3, 3); c.Freeze(); meterHost.Clip = c; } }

        void TickBroke(Exception e) { note = Lang.S("LỖI: ") + e.Message; UpdateStatus(); if (broke.Add(e.GetType() + e.Message)) try { File.AppendAllText(Path.Combine(data, "loi.txt"), DateTime.Now + " " + e + "\r\n"); } catch (IOException) { } } // each kind is written down once, not 20 times a second
        void Tick()
        {
            if (dirtyLive) Push(); LiftPicture();
            double now = clock.Elapsed.TotalSeconds, p = meter.Read(); if (Inner && player.Playing) p = Math.Min(1, player.TakePeak());
            if ((barFrom != null ? barFrom() : p) > 0.0045) RunBar(true); if ((p > 0.0045 || vuFrom != null || ours && player.Playing) && VuSeen) RunVu(true); // above the lower end of the bar, or it would start and stop all the time
            graph.Melt = showSpec; spectrum.Low = !graph.ShowGrid; bool mine = ours && player.Playing; if ((showSpec || mine && moving) && !blind && w.IsVisible && w.WindowState != WindowState.Minimized) { spectrum.Draws = showSpec; spectrum.Update(p); } else spectrum.Stop();
            Animate(); FeedAurora(p); if (playing != null) playing.Active = songs.On || (w.IsVisible && w.WindowState != WindowState.Minimized); NewOutput(meter.Id, meter.HasApo || Inner);
            if ((owned || Inner) && antiClip && reaches && !test && (eqOn || keepLevel) && now >= settle && clip.Update(p, now)) { lowering = true; Push(); lowering = false; } // where the EQ does not reach, turning it down changes nothing
            TickProbe(now); TickSong(now); TickAccent(); TickSharp(now); TickMusic(now); TickBig(); TickMedia(now); TickNote(now); TickGaze(now); TickLyric(now); if (now >= nextCheck) { nextCheck = now + 1; CheckOwner(now); ShowRate(); }
        }

        // Turning the preamp down by hand does the job of the automatic lowering, so that gives way by the same amount instead of being added on top.
        void SetPre(double v) { double before = cur.SafePre(); cur.Pre = v; clip.Reduction = Math.Max(0, Math.Round(clip.Reduction - Math.Max(0, before - cur.SafePre()), 2)); }

        string clipDevice = ""; bool reaches = true; // the device the lowering was learned on, and whether the EQ gets to the current one

        void NewOutput(string id, bool apoThere)
        {
            if (id == "" || (id == clipDevice && apoThere == reaches)) return; reaches = apoThere;
            if (id != clipDevice) { clipDevice = id; clip.Reduction = 0; if (owned) Push(); }
            TellPlan(); UpdateStatus();
        }

        void ShowRate()
        {
            var f = OutputFormat.Read(); var t = F<Button>("Rate"); t.Visibility = f == null ? Visibility.Collapsed : Visibility.Visible; if (f == null) return;
            device = Devices.Clean(f.Device); string p, straight = Inner && player.Playing ? player.Going : null; bool tied = devices.Map.TryGetValue(device, out p);
            t.Content = (straight != null ? "Exclusive " + straight : (graph.ActualWidth < 660 ? "" : Lang.S("Đang xuất ")) + f) + "   ▾"; t.SetResourceReference(Control.ForegroundProperty, reaches ? "Quiet" : "Warn");
            t.ToolTip = Lang.S("Windows đang xuất ra ") + f.Device + Lang.S(".\nTrùng sample rate của bài thì không bị resample.\nKhông áp dụng cho app phát ở chế độ Exclusive/ASIO.") + (tied ? Lang.S("\n\nEQ tự bật: ") + p : Lang.S("\n\nBấm để đặt EQ tự bật cho thiết bị này."));
            FollowDevice();
        }

        // Runs only when the default device has really changed, so a preset picked by hand is left alone.
        void FollowDevice()
        {
            if (device == "" || device == devices.Last) return; string name; Preset p = null;
            if (devices.Map.TryGetValue(device, out name)) p = presets.FirstOrDefault(x => x.Name == name);
            if (p != null && owned)
            {
                if (dialog.Visibility == Visibility.Visible || comparing || probing) return; // later
                if (Modified && undo.Count > 0) drafts.Add(cur);
                if (cur.Name != p.Name || Modified) { Use(p); note = Lang.S("Đã chuyển sang ") + device + Lang.S(", đã bật EQ "); UpdateStatus(); }
            }
            devices.Last = device; devices.Save();
        }

        void RateMenu()
        {
            var m = NewMenu(F<Button>("Rate")); string tied; devices.Map.TryGetValue(device, out tied); string name = cur.Name, dev = device;
            if (dev != "" && saved != null && tied != name) AddItem(m, Lang.S("Khi chuyển sang ") + dev + Lang.S(", bật \"") + name + "\"", delegate { devices.Map[dev] = name; devices.Last = dev; devices.Save(); ShowRate(); });
            if (tied != null) AddItem(m, Lang.S("Bỏ tự bật \"") + tied + "\"", delegate { devices.Map.Remove(dev); devices.Save(); ShowRate(); });
            string sel = Path.Combine(Path.GetDirectoryName(apo.Dir) ?? "", "DeviceSelector.exe"); if (!reaches && File.Exists(sel)) AddItem(m, Lang.S("Gắn EQ vào ") + dev, delegate { try { Process.Start(new ProcessStartInfo(sel) { WorkingDirectory = Path.GetDirectoryName(sel), UseShellExecute = true }); /* it looks for its own Qt files in the current folder */ } catch (System.ComponentModel.Win32Exception) { } }); // cancelled at the Windows prompt
            AddItem(m, Lang.S("Mở cài đặt âm thanh của Windows"), delegate { Process.Start("ms-settings:sound"); });
            m.IsOpen = true;
        }

        // ---------- blind test ----------
        void StartBlind() { if (rival == null) return; blind = true; round = 0; votesB = 0; NextRound(); }

        void NextRound() { round++; flip = dice.Next(2) == 1; playB = flip; heard1 = true; heard2 = false; ShowPlayed(); RefreshList(); }

        void Vote()
        {
            if (!heard1 || !heard2) return; if (playB) votesB++; if (round < Rounds) { NextRound(); return; }
            int b = votesB, a = Rounds - b, top = Math.Max(a, b); string na = cur.Name == "" ? Lang.S("EQ chưa đặt tên") : cur.Name + (Modified ? Lang.S(" (đang sửa)") : ""), nb = rival.Name, win = a > b ? na : nb;
            blind = flip = false; playB = b > a; ShowPlayed(); RefreshList();
            Ask(top == a && top == b ? Lang.S("Hòa, không thiên về bản nào") : top >= 7 ? Lang.S("Ưu tiên rõ: \"") + win + Lang.S("\"") : Lang.S("Nghiêng về \"") + win + "\"",
                "A  " + na + ": " + a + Lang.S(" lượt\nB  ") + nb + ": " + b + Lang.S(" lượt") + (top < 7 ? Lang.S("\n\nChênh lệch chưa đủ để kết luận.") : ""), null, new[] { Lang.S("Đóng") }, k => { });
        }

        // ---------- fit into the bounds ----------
        // Pressed again on the pulled EQ, the button brings back the one from before. Any other edit in between makes it pull anew.
        Preset beforePull, afterPull;
        bool Pulled { get { return afterPull != null && cur.Name == afterPull.Name && cur.SameSound(afterPull); } }

        void PullIn()
        {
            if (Pulled) { var o = beforePull.Clone(); Edit(delegate { cur.Bands = o.Bands; cur.Pre = o.Pre; graph.Selected = -1; }, true); Push(); note = Lang.S("Đã khôi phục EQ trước đó."); UpdateStatus(); return; }
            int was = Zone.PercentInside(cur); var n = Zone.PullIn(cur); int now = Zone.PercentInside(n);
            if (now <= was) { note = Lang.S("Đã ") + was + Lang.S("% trong vùng, không cần chỉnh."); UpdateStatus(); return; }
            beforePull = cur.Clone(); Edit(delegate { cur.Bands = n.Bands; cur.Pre = n.Pre; graph.Selected = -1; }, true); afterPull = cur.Clone(); Push(); note = Lang.S("Trong vùng: ") + was + Lang.S("% lên ") + now + Lang.S("%, chưa lưu."); UpdateStatus();
        }

        // ---------- Bass / Vocal / Treble ----------
        // Each knob is one ordinary wide band with its own fixed frequency and Q, so it is saved and drawn like any other.
        static readonly string[] KnobName = { "Bass", "Vocal", "Treble" }; static readonly Band[] KnobBand = { new Band { Type = "LSC", F = 104, Q = 0.7 }, new Band { Type = "PK", F = 2010, Q = 0.6 }, new Band { Type = "HSC", F = 6600, Q = 0.7 } };
        readonly Slider[] knobs = new Slider[3]; readonly TextBlock[] knobText = new TextBlock[3];
        Band Knob(int i) { var k = KnobBand[i]; return cur.Bands.FirstOrDefault(b => b.Type == k.Type && b.F == k.F && b.Q == k.Q); }

        void SetKnob(int i, double v, bool begin)
        {
            v = Math.Round(v, 1); var b = Knob(i); if (Math.Abs((b == null ? 0 : b.G) - v) < 0.05) return; if (begin) BeginEdit();
            bool rows = b == null || v == 0;
            if (v == 0) { graph.Selected = -1; cur.Bands.Remove(b); } else { if (b == null) { b = KnobBand[i].Clone(); cur.Bands.Add(b); } b.G = v; b.On = true; }
            Changed(rows);
        }

        void SyncKnobs()
        {
            for (int i = 0; i < 3; i++) { if (knobs[i] == null) return; var b = Knob(i); double v = b == null || !b.On ? 0 : b.G; knobs[i].Value = v; knobText[i].Text = (v > 0 ? "+" : "") + Num.S(v) + " dB"; }
        }

        void MakeKnobs()
        {
            var host = F<System.Windows.Controls.Primitives.UniformGrid>("Macros");
            for (int n = 0; n < 3; n++)
            {
                int i = n; var s = new Slider { Minimum = -8, Maximum = 8, SmallChange = 0.1, LargeChange = 0.5, ToolTip = Lang.S("Kéo để chỉnh cả vùng, nhấp đúp để về 0") }; var t = Skin.Dimmed(new TextBlock { FontSize = 12 });
                System.Windows.Automation.AutomationProperties.SetName(s, KnobName[i]);
                var head = new DockPanel(); DockPanel.SetDock(t, Dock.Right); head.Children.Add(t); head.Children.Add(new TextBlock { Text = KnobName[i] });
                var p = new StackPanel { Margin = new Thickness(8, 0, 8, 0) }; p.Children.Add(head); p.Children.Add(s); host.Children.Add(p); knobs[i] = s; knobText[i] = t;
                bool pulling = false; s.PreviewMouseLeftButtonDown += delegate { pulling = false; };
                s.ValueChanged += delegate { if (syncing) return; bool held = Mouse.LeftButton == MouseButtonState.Pressed; SetKnob(i, s.Value, !(pulling && held)); pulling = held; };
                s.MouseDoubleClick += delegate { SetKnob(i, 0, true); };
            }
        }
        // If anything else edits config.txt, put it back to a single EQ. Gives up (and says so) if the other program keeps fighting.
        void CheckOwner(double now)
        {
            bool ok; try { ok = apo.Owned; } catch (IOException) { return; }
            if (!owned) { ShowBanner(); return; }
            if (ok) return;
            if (now - repairWindow > 60) { repairWindow = now; repairs = 0; }
            if (++repairs > 3) { owned = false; note = Lang.S("Phần mềm khác liên tục sửa config.txt. Tắt Peace rồi bấm Dùng Overtone."); }
            else { Push(); if (note == "") note = Lang.S("Đã gỡ phần do phần mềm khác chèn vào config.txt."); }
            ShowBanner(); UpdateStatus();
        }

        void ShowBanner()
        {
            banner.Visibility = owned ? Visibility.Collapsed : Visibility.Visible;
            bannerText.Text = Lang.S("Equalizer APO đang dùng EQ của phần mềm khác (Peace). Chỉnh ở đây chưa có tác dụng.");
        }

        // ---------- editing ----------
        void BeginEdit() { undo.Add(cur.Clone()); if (undo.Count > 100) undo.RemoveAt(0); }

        void Changed(bool rows)
        {
            graph.InvalidateVisual(); if (rows) BuildRows(); else SyncRows();
            SyncPre(); UpdateStatus(); dirtyLive = true;
        }

        void Edit(Action a, bool rows = false) { BeginEdit(); a(); Changed(rows); }

        void ShowPreset()
        {
            graph.Preset = cur; graph.EqOn = eqOn; graph.Solo = solo; if (graph.Selected >= cur.Bands.Count) graph.Selected = -1;
            graph.InvalidateVisual(); BuildRows(); SyncPre(); UpdateStatus(); ShowBanner();
        }

        void UpdateStatus()
        {
            var sh = Shown; bool on; title.Text = (sh.Name == "" ? Lang.S("Chưa đặt tên") : sh.Name) + (sh == cur && Modified ? Lang.S(" (chưa lưu)") : "");
            double own = ApoConfig.RealPre(cur, eqOn, clip.Reduction, antiClip, keepLevel), real = eqOn ? ApoConfig.RealPre(Loud(cur), true, clip.Reduction, antiClip, keepLevel) : own, heardPre = comparing ? ApoConfig.RealPre(Audible(out on), true, clip.Reduction, antiClip, keepLevel) : real;
            string ph = sh == cur ? phone : phones.Of(sh.Name); var ear = EarOf(ph); UseEar(ear); bool cosmo = ear != null || Measured(ph); int pad = ear == null && cosmo ? PadOf(sh.Name, ph) : 0; // measured with every pad: only the Cosmo and the Para. Others come from the collection.
            if (Zone.Pad != pad) { Zone.Pad = pad; graph.InvalidateVisual(); }
            bool tabOn = after && cosmo, zoneOn = showZone && cosmo && Zone.Bounds;
            status.Text = note != "" ? note : !owned ? Lang.S("Xem trước") : !reaches ? Lang.S("Thiết bị chưa gắn Equalizer APO, EQ không có tác dụng") : (solo != 0 ? Lang.S("Chỉ nghe ") + Graph.RegionLabel(solo) : comparing ? Lang.S("So sánh: bản ") + (playB ? "B" : "A") : eqOn ? "" : Lang.S("EQ tắt")); title.ToolTip = owned && reaches && !blind ? Lang.S("Preamp thực: ") + Num.S(heardPre) + " dB" : null;
            double low = antiClip && reaches && (eqOn || keepLevel) ? cur.Pre - own : 0;
            status.ToolTip = note == "" ? null : note; clipText.Text = !antiClip ? Lang.S("Chống clip tắt") : low > 0.01 ? Lang.S("Hạ ") + Num.S(low) + Lang.S(" dB chống clip") : "";
            syncing = true; antiBox.IsChecked = antiClip; keepBox.IsChecked = keepLevel; zoneBox.IsChecked = showZone; specBox.IsChecked = showSpec; F<CheckBox>("UseAmbient").IsChecked = ambient && (picture != null || follow); var rb = F<CheckBox>("UseRim"); rb.IsChecked = rimOn; rb.IsEnabled = ambient && (picture != null || follow); rb.Opacity = rb.IsEnabled ? 1 : 0.45; F<CheckBox>("Follow").IsChecked = follow; F<CheckBox>("Sharp").IsChecked = sharp; F<CheckBox>("Lyric").IsChecked = lyric; F<CheckBox>("UseVu").IsChecked = vu; F<CheckBox>("UseVuBar").IsChecked = vuBar; F<CheckBox>("UseEco").IsChecked = Pace.Light; F<CheckBox>("ShowGrid").IsChecked = graph.ShowGrid; F<CheckBox>("ShowCurve").IsChecked = graph.ShowCurve; F<CheckBox>("Sharp").IsEnabled = follow; F<CheckBox>("Sharp").Opacity = follow ? 1 : 0.45; tabAfter.IsEnabled = cosmo; zoneBox.IsEnabled = cosmo && Zone.Bounds; var zl = F<DockPanel>("ZoneLookRow"); zl.IsEnabled = zoneOn; zl.Opacity = zoneOn ? 1 : 0.45; tabAfter.IsChecked = tabOn; tabEq.IsChecked = !tabOn; syncing = false;
            if (graph.After != tabOn) { graph.After = tabOn; graph.InvalidateVisual(); }
            ShowTarget(cosmo);
            if (graph.ShowZone != zoneOn) { graph.ShowZone = zoneOn; graph.InvalidateVisual(); }
            clipText.SetResourceReference(TextBlock.ForegroundProperty, low > 0.01 ? "Warn" : "Dim");
            power.Content = eqOn ? Lang.S("EQ bật") : Lang.S("EQ tắt");
            power.SetResourceReference(Control.ForegroundProperty, eqOn ? "Accent" : "Dim");
            var pull = F<Button>("PullIn"); pull.IsEnabled = cosmo && Zone.Bounds && !comparing; pull.ToolTip = Pulled ? Lang.S("Khôi phục EQ trước đó") : Lang.S("Đưa EQ vào vùng chuẩn với thay đổi ít nhất. Bấm lại để khôi phục."); Lit(pull, Pulled);
            var hit = F<Button>("MatchNow"); hit.IsEnabled = cosmo && !comparing; hit.ToolTip = Matched ? Lang.S("Khôi phục EQ gốc") : target == null ? Lang.S("Khớp EQ theo target. Bấm lại để khôi phục.") : Lang.S("Khớp theo ") + target.Name + " (" + target.Rig + Lang.S("). Bấm lại để khôi phục."); Lit(hit, Matched);
            F<Button>("SongEq").SetResourceReference(Control.ForegroundProperty, songs != null && songs.On ? "Accent" : "Dim"); F<Button>("Probe").IsEnabled = !comparing && !probing; if (blind) { title.Text = Lang.S("So mù, lượt ") + round + "/" + Rounds; status.Text = Lang.S("Nghe cả Bản 1 và Bản 2. Khi đang phát bản hay hơn, bấm Chọn bản này."); clipText.Text = ""; } status.Visibility = status.Text == "" ? Visibility.Collapsed : Visibility.Visible;
            save.IsEnabled = Modified; undoBtn.IsEnabled = undo.Count > 0;
            if (tray != null) { string t = "Overtone: " + title.Text; tray.Text = t.Length > 60 ? t.Substring(0, 60) : t; }
        }

        // An icon button that is on: in the colour of the app.
        void Lit(Button b, bool on) { if (on) { b.SetResourceReference(Control.ForegroundProperty, "Accent"); b.SetResourceReference(Control.BackgroundProperty, "AccentSoft"); } else { b.Foreground = w.Foreground; b.ClearValue(Control.BackgroundProperty); } }

        void SyncPre()
        {
            syncing = true; SyncKnobs(); pre.Value = cur.Pre; if (!preBox.IsKeyboardFocused) preBox.Text = Num.S(cur.Pre); syncing = false;
        }

        TextBox Field(int col, int index, Func<Band, double> get, Action<Band, double> set, double step, bool ratio)
        {
            var t = new TextBox { TextAlignment = TextAlignment.Center, Margin = new Thickness(2, 0, 2, 0), Padding = new Thickness(2, 5, 2, 5), Tag = get };
            t.Text = Num.S(get(cur.Bands[index]));
            Action commit = delegate
            {
                double v; var b = cur.Bands[index];
                if (Num.Try(t.Text, out v) && Math.Abs(v - get(b)) > 0.0001) Edit(delegate { set(b, v); b.Clamp(); });
                t.Text = Num.S(get(cur.Bands[index]));
            };
            t.LostKeyboardFocus += delegate { if (index < cur.Bands.Count && t.IsLoaded) commit(); };
            t.GotKeyboardFocus += delegate { graph.Select(index); t.SelectAll(); };
            t.PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.Enter) { commit(); t.SelectAll(); e.Handled = true; }
                if (e.Key == Key.Up || e.Key == Key.Down)
                {
                    commit(); var b = cur.Bands[index]; double k = e.Key == Key.Up ? 1 : -1, v = get(b);
                    Edit(delegate { set(b, Math.Round(ratio ? v * Math.Pow(step, k) : v + step * k, 2)); b.Clamp(); });
                    t.Text = Num.S(get(b)); t.SelectAll(); e.Handled = true;
                }
            };
            t.PreviewMouseLeftButtonUp += delegate { if (t.IsEnabled) OpenSlider(t, index, col, get, set); };
            t.LostKeyboardFocus += delegate { if (slideFor == t) CloseSlider(); };
            Grid.SetColumn(t, col); return t;
        }

        // ---------- picture behind the graph ----------
        readonly ZonePane pane = new ZonePane(); readonly Border backdrop = new Border { CornerRadius = new CornerRadius(11), Opacity = 0.4, IsHitTestVisible = false }; Popup picturePop;
        string PicturePath { get { return Path.Combine(data, "anh-nen.png"); } }
        BitmapSource picture; double soft; // soft: 0 sharp to 1 very blurred
        void SetSoft(double v) { v = Math.Round(Math.Max(0, Math.Min(1, v)), 2); if (v == soft) return; soft = v; Refresh(false); }
        // own: the user's picture. cover: from the song playing, shown instead while following songs. picture: the one on screen.
        BitmapSource own, cover; bool follow; NowPlaying playing;
        void ShowPicture(BitmapSource b) { own = b; Refresh(false); }

        void Refresh(bool fade)
        {
            var b = (follow || peek) && cover != null ? cover : own; picture = b; var br = b == null ? null : Backdrop.Fill(Backdrop.Soften(b, soft));
            Swap(backdrop, br, fade); graph.OnPicture = br != null; pane.Show(b, soft); CoverGraph(); graph.InvalidateVisual(); ShowAmbient(fade); ShowGaze(fade);
        }

        // Puts a new picture on a layer, melting from the old one when asked.
        static void Swap(Border layer, Brush now, bool fade)
        {
            var top = layer.Child as Border; if (top != null) { layer.Background = top.Background; layer.Child = null; }
            if (!fade || now == null || layer.Background == null) { layer.Background = now; return; }
            var t = new Border { Background = now, CornerRadius = layer.CornerRadius, Opacity = 0, IsHitTestVisible = false }; RenderOptions.SetBitmapScalingMode(t, BitmapScalingMode.HighQuality); layer.Child = t;
            var an = new System.Windows.Media.Animation.DoubleAnimation(0, 1, TimeSpan.FromSeconds(1.2)); an.Completed += delegate { if (layer.Child == t) { layer.Background = now; layer.Child = null; } }; t.BeginAnimation(UIElement.OpacityProperty, an);
        }

        void SetFollow(bool on)
        {
            follow = on; if (on) ambient = true; else { cover = small = null; sharpFor = null; }
            if (songs != null) SyncReader(); sharpDue = on && sharp && songNow != null;
            if (!on && own == null) ambient = false; Refresh(true); SaveState(); UpdateStatus();
        }

        // Called on the background thread, so the picture work does not hold up the window.
        void NewCover(byte[] raw)
        {
            BitmapSource b = null; if (raw != null) try { b = Backdrop.Make(raw); if (soft == 0) Backdrop.Enlarge(b); } catch (Exception) { } // a cover that cannot be read counts as none
            w.Dispatcher.BeginInvoke((Action)delegate { if (!follow && !peek) return; small = b; if (sharpFor != null && sharpFor == songNow) return; cover = b; bool open = peek && !gaze; Refresh(true); if (open) { if (b != null) SetGaze(true); else note = Lang.S("Bài này không có bìa."); if (!gaze) peek = false; } UpdateStatus(); });
        }

        // ---------- ambient colour, and hiding everything around the graph ----------
        bool ambient, ambientDay; BitmapSource ambientOf, ambientSoft; Color[] ambientTones; Color ambientMean;

        // Runs only while it can be seen. Parts that rarely change are kept as ready pictures meanwhile, so each frame is cheap.
        readonly Rim rim = new Rim { Visibility = Visibility.Collapsed }; readonly Aurora aurora = new Aurora(); readonly StillColours still = new StillColours(); bool motion = true, moving; double loud = -120;
        void Animate()
        {
            bool go = motion && (ambient || gaze) && picture != null && w.IsVisible && w.WindowState != WindowState.Minimized; if (go == moving) return;
            moving = go; aurora.Run(go); var src = PresentationSource.FromVisual(w); double dpi = src == null ? 1 : src.CompositionTarget.TransformToDevice.M11;
            foreach (var u in new UIElement[] { F<Border>("ListPanel"), F<Border>("BandPanel"), graph }) u.CacheMode = go ? new BitmapCache(dpi) { SnapsToDevicePixels = true } : null;
        }

        // What the colours move to: every region on its own for songs played here, just the output level for other apps. The spectrum may be shown or not, that changes nothing.
        void FeedAurora(double peak)
        {
            if (!moving) return; if (ours && player.Playing && spectrum.Hears && !blind) { aurora.Hear(spectrum.Regions()); return; }
            loud = Math.Max(peak > 0.0001 ? 20 * Math.Log10(peak) : -120, loud - 2.5); aurora.Hear(new[] { loud });
        }
        bool rimOn; void SetRim(bool on) { rimOn = on; ShowAmbient(); SaveState(); UpdateStatus(); }
        void SetMotion(bool on) { motion = on; ShowAmbient(); Animate(); SaveState(); }

        // ---------- full screen ----------
        bool full; WindowState before;
        static bool FullKey(Key k, Key withAlt) { return k == Key.F11 || k == Key.System && withAlt == Key.Enter; } // Alt+Enter as in games; held down it counts once
        void SetFull(bool on)
        {
            if (on == full) return; full = on; CloseSlider(); if (picturePop != null) picturePop.IsOpen = false;
            if (on) { before = w.WindowState; w.WindowState = WindowState.Normal; w.WindowStyle = WindowStyle.None; w.ResizeMode = ResizeMode.NoResize; w.WindowState = WindowState.Maximized; } // from normal, or the taskbar stays on top
            else { w.WindowStyle = WindowStyle.SingleBorderWindow; w.ResizeMode = ResizeMode.CanResize; w.WindowState = before == WindowState.Minimized ? WindowState.Normal : before; }
            FitEdge();
            F<Button>("Full").ToolTip = on ? Lang.S("Thoát toàn màn hình (Esc)") : Lang.S("Toàn màn hình (Alt+Enter hoặc F11)");
        }

        // The language is read when the app starts, so changing it opens the app again.
        string langNext = Lang.En ? "en" : "vi"; Action leave;
        void AskLang()
        {
            CloseLook(); Ask(Lang.S("Đổi sang tiếng Anh?"), Lang.S("App sẽ khởi động lại. Nhạc đang phát sẽ dừng."), null, new[] { Lang.S("Hủy"), Lang.S("Đổi") }, k =>
            {
                if (k == 0) return; langNext = Lang.En ? "vi" : "en"; SaveState(); if (leave == null) return;
                Process.Start(Assembly.GetExecutingAssembly().Location, "--again " + Process.GetCurrentProcess().Id); leave();
            });
        }

        void ShowAmbient() { ShowAmbient(false); }
        void ShowAmbient(bool fade)
        {
            bool on = (ambient || gaze) && picture != null; var layer = F<Border>("Ambient"); layer.Visibility = on ? Visibility.Visible : Visibility.Collapsed; F<Border>("Ambient2").Visibility = on && motion ? Visibility.Visible : Visibility.Collapsed;
            rim.Visibility = on && rimOn && !gaze ? Visibility.Visible : Visibility.Collapsed; bool day = Skin.Light && !gaze; var under = F<Grid>("AmbientBox"); if (gaze) under.Resources["Back"] = Skin.Night("Back"); else under.Resources.Remove("Back"); // the cover is looked at in the dark
            if (on && (ambientOf != picture || ambientDay != day)) { if (ambientOf != picture) { ambientSoft = Backdrop.Ambient(picture); ambientTones = Aurora.Palette(picture).ToArray(); ambientMean = Backdrop.Mean(ambientSoft); } var soft = ambientSoft; var some = ambientTones; if (day) { soft = Skin.Pastel(soft); some = some.Select(c => Skin.Pastel(c)).ToArray(); } still.Show(soft, day ? Color.FromRgb(247, 245, 240) : Color.FromRgb(13, 16, 21), 0.8, fade); aurora.Day = day; aurora.Paint(some, fade); ambientOf = picture; ambientDay = day; }
            OverColours(on && day); Put("Quiet", Skin.Brush(ambient && picture != null ? "InkSoft" : "Dim")); // small text that sits straight on the window
            Func<byte, byte, byte> mix = (c, back) => (byte)(c * 0.53 + back * 0.47); var sheet = Skin.Day ? Color.FromArgb((byte)(on ? 120 : 255), 255, 255, 255) : on && day ? Color.FromRgb(mix(ambientMean.R, 10), mix(ambientMean.G, 13), mix(ambientMean.B, 17)) : Color.FromArgb((byte)(on ? 120 : 255), 10, 13, 17);
            F<Border>("GraphHost").Background = new SolidColorBrush(sheet); // the colour shows through behind the graph too; by day a picture gets the same dark ground as at night
            status.SetResourceReference(TextBlock.ForegroundProperty, "Quiet"); if (reaches) F<Button>("Rate").SetResourceReference(Control.ForegroundProperty, "Quiet");
            Brush dark = new SolidColorBrush(on && day ? PanelTint() : Color.FromArgb(135, 14, 17, 23)); dark.Freeze();
            foreach (var n in new[] { "ListPanel", "BandPanel", "LevelPanel", "TabPanel", "CompareBar", "MusicNav", "MusicBar" }) F<Border>(n).Background = on ? dark : (Brush)w.FindResource("Panel");
        }

        void SetAmbient(bool on)
        {
            ambient = on; if (on && picture == null && !follow) { PickPicture(); if (picture == null) ambient = false; }
            ShowAmbient(); Animate(); SaveState(); UpdateStatus();
        }

        // Each part around the graph has its own button; one more hides or shows them all.
        bool listOn = true, bandOn = true, levelOn = true;
        void SetPanels(bool list, bool band, bool level)
        {
            listOn = list; bandOn = band; levelOn = level; CloseSlider(); if (picturePop != null) picturePop.IsOpen = false; var c = F<Grid>("Body").ColumnDefinitions; c[0].Width = new GridLength(list ? 326 : 0); c[2].Width = new GridLength(band ? 338 : 0); w.MinWidth = 590 + (list ? 326 : 0) + (band ? 338 : 0); // the middle keeps room for its buttons
            Action<string, string, bool, string> part = (panel, button, on, what) =>
            {
                F<Border>(panel).Visibility = on ? Visibility.Visible : Visibility.Collapsed; var b = F<Button>(button); b.ToolTip = (on ? Lang.S("Ẩn ") : Lang.S("Hiện ")) + what; ((UIElement)b.Content).Opacity = on ? 0.75 : 0.18;
            };
            part("ListPanel", "ToggleList", list, Lang.S("danh sách EQ")); part("BandPanel", "ToggleBand", band, Lang.S("bảng band")); part("LevelPanel", "ToggleLevel", level, Lang.S("thanh dưới"));
            F<Button>("Panels").ToolTip = list || band || level ? Lang.S("Chỉ hiện đồ thị") : Lang.S("Hiện tất cả"); ShowSide();
        }

        void LoadPicture() { try { if (File.Exists(PicturePath)) ShowPicture(Backdrop.Load(PicturePath)); } catch (Exception) { note = Lang.S("Ảnh nền bị hỏng. Hãy chọn ảnh khác."); } }

        bool SetPicture(string file)
        {
            try { var b = Backdrop.Make(file); Backdrop.Save(b, PicturePath); ShowPicture(b); note = follow && cover != null ? Lang.S("Đang theo bài hát. Ảnh này hiện khi bài không có bìa.") : ""; UpdateStatus(); return true; }
            catch (Exception) { note = Lang.S("Không mở được ảnh. Hãy dùng JPG hoặc PNG."); UpdateStatus(); return false; } // any decoder may fail in its own way
        }

        void PickPicture()
        {
            var d = new Microsoft.Win32.OpenFileDialog { Filter = Lang.S("Ảnh|*") + string.Join(";*", Backdrop.Types) }; if (d.ShowDialog(w) == true && SetPicture(d.FileName)) PictureMenu();
        }

        void RemovePicture() { if (picturePop != null) picturePop.IsOpen = false; own = null; if (follow) SetFollow(false); ShowPicture(null); try { File.Delete(PicturePath); } catch (IOException) { note = Lang.S("Chưa xóa được ảnh nền. Hãy thử lại."); } UpdateStatus(); }

        void SetZoneLook(double v) { v = Math.Max(0, Math.Min(1, v)); var s = F<Slider>("ZoneLook"); if (s.Value != v) { s.Value = v; if (Graph.ZoneLook == v) return; } Graph.ZoneLook = v; Graph.Dress(); graph.InvalidateVisual(); }

        void PictureMenu()
        {
            if (backdrop.Background == null) { PickPicture(); return; }
            var p = new StackPanel(); Action<string, double, double, double, Action<double>> bar = (h, lo, hi, v, act) =>
            {
                var s = new Slider { Minimum = lo, Maximum = hi, Value = v, IsMoveToPointEnabled = true, Width = 210, Margin = new Thickness(0, 0, 0, 8), Style = (Style)w.FindResource(typeof(Slider)) }; System.Windows.Automation.AutomationProperties.SetName(s, h); s.ValueChanged += delegate { act(s.Value); };
                p.Children.Add(Skin.Dimmed(new TextBlock { Text = h, Margin = new Thickness(0, 0, 0, 4) })); p.Children.Add(s);
            };
            bar(Lang.S("Độ đậm ảnh"), 0, 0.8, backdrop.Opacity, v => { backdrop.Opacity = v; CoverGraph(); ShowAmbient(); }); bar(Lang.S("Độ mờ"), 0, 1, soft, SetSoft);
            Func<string, Action, Button> btn = (h, act) => { var b = new Button { Content = h, Foreground = w.Foreground, Style = (Style)w.FindResource(typeof(Button)) }; b.Click += delegate { act(); }; return b; };
            var row = new UniformGrid { Columns = 2, Margin = new Thickness(-3, 2, -3, 0) }; var change = btn(Lang.S("Đổi ảnh"), delegate { picturePop.IsOpen = false; PickPicture(); }); var remove = btn(Lang.S("Xóa ảnh"), RemovePicture);
            change.Margin = remove.Margin = new Thickness(3, 0, 3, 0); row.Children.Add(change); row.Children.Add(remove);
            var mv = new CheckBox { Content = Lang.S("Ambient động"), IsChecked = motion, Style = (Style)w.FindResource(typeof(CheckBox)), Margin = new Thickness(0, 2, 0, 10) }; mv.Checked += delegate { SetMotion(true); }; mv.Unchecked += delegate { SetMotion(false); }; p.Children.Add(mv);
            p.Children.Add(row);
            var box = new Border { Child = p, Background = Skin.Brush("Sheet"), BorderBrush = Skin.Brush("SheetEdge"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Padding = new Thickness(14, 10, 14, 12) };
            TextElement.SetFontFamily(box, w.FontFamily); TextElement.SetFontSize(box, 13); box.Resources.MergedDictionaries.Add(look);
            Ice.Lay(box, 16); picturePop = new Popup { Child = box, PlacementTarget = LookAt, Placement = PlacementMode.Top, VerticalOffset = -6, AllowsTransparency = true, StaysOpen = false }; picturePop.Closed += delegate { SaveState(); }; picturePop.IsOpen = true;
        }

        // ---------- slider under a number box ----------
        Popup slidePop; TextBox slideFor; Action slideSync; Action<double> slideTo; bool sliding; int slideIdle; DispatcherTimer slideTimer;

        void CloseSlider() { if (slidePop != null) slidePop.IsOpen = false; if (slideTimer != null) slideTimer.Stop(); slidePop = null; slideFor = null; slideSync = null; slideTo = null; sliding = false; }

        // The box keeps the keyboard, so typing still works while the slider is open. Hz and Q move on a log scale.
        void OpenSlider(TextBox t, int index, int col, Func<Band, double> get, Action<Band, double> set)
        {
            if (slideFor == t) return; CloseSlider(); if (index >= cur.Bands.Count) return;
            double top = Math.Max(12, Math.Ceiling(Math.Abs(cur.Bands[index].G))), lo = col == 2 ? 20 : col == 3 ? -top : 0.1, hi = col == 2 ? 20000 : col == 3 ? top : 10; bool log = col != 3;
            var row = (Border)bands.Children[index]; var s = new Slider { Minimum = 0, Maximum = 1, Focusable = false, Cursor = Cursors.Hand };
            Func<string, int, TextBlock> tag = (x, c) => { var b = Skin.Dimmed(new TextBlock { Text = x, FontSize = 11, VerticalAlignment = VerticalAlignment.Center }); DockPanel.SetDock(b, c == 0 ? Dock.Left : Dock.Right); b.Margin = c == 0 ? new Thickness(0, 0, 8, 0) : new Thickness(8, 0, 0, 0); return b; };
            var p = new DockPanel(); p.Children.Add(tag(col == 2 ? "20 Hz" : Num.S(lo) + (col == 3 ? " dB" : ""), 0)); p.Children.Add(tag(col == 2 ? "20 kHz" : (col == 3 ? "+" : "") + Num.S(hi) + (col == 3 ? " dB" : ""), 1)); p.Children.Add(s);
            var box = new Border { Child = p, Background = Skin.Brush("Deep"), BorderBrush = Graph.BandBrush(index), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(9), Padding = new Thickness(12, 5, 12, 5), Width = row.ActualWidth };
            box.Resources.MergedDictionaries.Add(look); slidePop = new Popup { Child = box, PlacementTarget = row, Placement = PlacementMode.Bottom, VerticalOffset = 1, AllowsTransparency = true, StaysOpen = true }; slideFor = t;
            slideSync = delegate { if (index < cur.Bands.Count) { double v = Math.Max(lo, Math.Min(hi, get(cur.Bands[index]))); s.Value = log ? Math.Log(v / lo) / Math.Log(hi / lo) : (v - lo) / (hi - lo); } };
            slideTo = x =>
            {
                if (index >= cur.Bands.Count) return; x = Math.Max(0, Math.Min(1, x)); double v = log ? lo * Math.Pow(hi / lo, x) : lo + (hi - lo) * x;
                v = col == 2 ? (v < 100 ? Math.Round(v, 1) : v < 1000 ? Math.Round(v) : Math.Round(v / 10) * 10) : Math.Round(v, col == 3 ? 1 : 2);
                var b = cur.Bands[index]; if (Math.Abs(v - get(b)) < 0.0001) return;
                if (!sliding) { BeginEdit(); sliding = true; } // one pull = one undo step
                set(b, v); b.Clamp(); t.Text = Num.S(get(b)); Changed(false);
            };
            Action<MouseEventArgs> at = e => slideTo((e.GetPosition(s).X - 8) / Math.Max(1, s.ActualWidth - 16));
            s.PreviewMouseLeftButtonDown += (o, e) => { e.Handled = true; sliding = false; s.CaptureMouse(); at(e); };
            s.PreviewMouseMove += (o, e) => { if (s.IsMouseCaptured && e.LeftButton == MouseButtonState.Pressed) at(e); };
            s.PreviewMouseLeftButtonUp += (o, e) => { e.Handled = true; s.ReleaseMouseCapture(); sliding = false; t.SelectAll(); };
            // Goes away once the mouse has left the row and the slider for a moment.
            slideIdle = 0; if (slideTimer != null) slideTimer.Stop(); slideTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
            slideTimer.Tick += delegate { if (row.IsMouseOver || box.IsMouseOver || s.IsMouseCaptured) slideIdle = 0; else if (++slideIdle >= 5) CloseSlider(); };
            slideSync(); slidePop.IsOpen = true; slideTimer.Start();
        }

        // Small picture of what a filter type does; boosts bend up, cuts bend down.
        static Geometry Shape(string type, bool cut)
        {
            string s;
            switch (type)
            {
                case "LSC": case "LS": s = "M0,3 L7,3 C13,3 12,11 18,11 L26,11"; break;
                case "HSC": case "HS": s = "M0,11 L8,11 C14,11 13,3 19,3 L26,3"; break;
                case "LPQ": s = "M0,4 L13,4 C19,4 21,8 23,14"; break;
                case "HPQ": s = "M26,4 L13,4 C7,4 5,8 3,14"; break;
                case "NO": s = "M0,3 L8,3 C12,3 12,13 13,13 C14,13 14,3 18,3 L26,3"; break;
                default: s = "M0,11 C8,11 9,2 13,2 C17,2 18,11 26,11"; break;
            }
            var g = Geometry.Parse(s).Clone(); if (cut) g.Transform = new ScaleTransform(1, -1, 0, 7);
            g.Freeze(); return g;
        }

        static System.Windows.Shapes.Path Icon(string type, bool cut, Brush b)
        {
            return new System.Windows.Shapes.Path { Data = Shape(type, cut), Stroke = b, StrokeThickness = 1.8, Width = 26, Height = 15, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, VerticalAlignment = VerticalAlignment.Center };
        }

        static readonly string[] TypeNames = { "Peak", "Low shelf", "High shelf", "Low pass", "High pass", "Notch" };
        static string TypeName(string t) { int i = Array.IndexOf(Band.Types, t); return i >= 0 ? TypeNames[i] : t == "LS" ? "Low shelf" : "High shelf"; }

        void BuildRows()
        {
            CloseSlider(); bands.Children.Clear(); bandTitle.Text = cur.Bands.Count + " band";
            for (int n = 0; n < cur.Bands.Count; n++)
            {
                int i = n; var b = cur.Bands[i];
                var g = new Grid { Margin = new Thickness(4, 4, 4, 4) };
                foreach (double cw in new double[] { 30, 46, 0, 0, 0, 26 }) g.ColumnDefinitions.Add(new ColumnDefinition { Width = cw > 0 ? new GridLength(cw) : new GridLength(1, GridUnitType.Star) });
                var flat = (Style)w.FindResource("Flat");
                var num = new Button { Style = flat, Content = (i + 1).ToString(), FontWeight = FontWeights.SemiBold, Foreground = Graph.BandBrush(i), ToolTip = Lang.S("Bật/tắt band này") };
                num.Click += delegate { Edit(delegate { b.On = !b.On; }); };
                var type = new Button { Content = Icon(b.Type, b.HasGain && b.G < 0, Graph.BandBrush(i)), Padding = new Thickness(2, 7, 2, 7), Margin = new Thickness(0, 0, 2, 0), ToolTip = TypeName(b.Type) + Lang.S(" (bấm để đổi kiểu)") };
                System.Windows.Automation.AutomationProperties.SetName(type, b.Type);
                type.Click += delegate { graph.Select(i); TypeMenu(type, b); };
                Grid.SetColumn(type, 1);
                var f = Field(2, i, x => x.F, (x, v) => x.F = v, 1.02, true);
                var ga = Field(3, i, x => x.G, (x, v) => x.G = v, 0.1, false); ga.IsEnabled = b.HasGain;
                var q = Field(4, i, x => x.Q, (x, v) => x.Q = v, 0.05, false); q.IsEnabled = b.HasQ;
                var del = new Button { Style = flat, Foreground = (Brush)w.FindResource("Dim"), ToolTip = Lang.S("Xóa band") }; var cross = new System.Windows.Shapes.Path { Data = Geometry.Parse("M1,1 L10,10 M10,1 L1,10"), Width = 11, Height = 11, StrokeThickness = 1.2, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round }; cross.SetBinding(System.Windows.Shapes.Shape.StrokeProperty, new System.Windows.Data.Binding("Foreground") { Source = del }); del.Content = cross; del.Padding = new Thickness(6); Grid.SetColumn(del, 5);
                del.Click += delegate { RemoveBand(i); };
                foreach (UIElement u in new UIElement[] { num, type, f, ga, q, del }) g.Children.Add(u);
                bands.Children.Add(new Border { Child = g, CornerRadius = new CornerRadius(9), BorderThickness = new Thickness(1), Margin = new Thickness(0, 1, 0, 1) });
            }
            SyncRows();
        }

        void SyncRows()
        {
            if (slideSync != null) slideSync();
            for (int i = 0; i < bands.Children.Count && i < cur.Bands.Count; i++)
            {
                var r = (Border)bands.Children[i]; bool s = i == graph.Selected;
                r.Background = s ? Skin.Brush("RowOn") : Brushes.Transparent;
                r.BorderBrush = s ? Graph.BandBrush(i) : Brushes.Transparent; r.Opacity = cur.Bands[i].On ? 1 : 0.45;
                var b = cur.Bands[i]; ((System.Windows.Shapes.Path)((Button)((Grid)r.Child).Children[1]).Content).Data = Shape(b.Type, b.HasGain && b.G < 0);
                foreach (var t in ((Grid)r.Child).Children.OfType<TextBox>())
                    if (!t.IsKeyboardFocused) t.Text = Num.S(((Func<Band, double>)t.Tag)(cur.Bands[i]));
            }
        }

        void TypeMenu(Button at, Band b)
        {
            var m = new ContextMenu { PlacementTarget = at, Placement = PlacementMode.Bottom, Style = (Style)w.FindResource(typeof(ContextMenu)) };
            for (int k = 0; k < TypeNames.Length; k++)
            {
                string t = Band.Types[k]; bool on = t == b.Type; var head = new StackPanel { Orientation = Orientation.Horizontal };
                head.Children.Add(Icon(t, false, (Brush)w.FindResource(on ? "Accent" : "Dim")));
                head.Children.Add(new TextBlock { Text = TypeNames[k], Margin = new Thickness(12, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center, FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal });
                var it = new MenuItem { Header = head, Style = (Style)w.FindResource(typeof(MenuItem)) }; System.Windows.Automation.AutomationProperties.SetName(it, TypeNames[k]);
                it.Click += delegate { Edit(delegate { b.Type = t; }, true); }; m.Items.Add(it);
            }
            m.IsOpen = true;
        }

        void Flatten() { Edit(delegate { foreach (var b in cur.Bands) if (b.HasGain) b.G = 0; else b.On = false; }, true); }

        // Starts flat with a few bands ready to drag. Keeps the current preamp so the level does not jump.
        void NewEq()
        {
            Guard(delegate
            {
                var n = new Preset { Pre = Math.Min(0, cur.Pre) }; n.Bands.Add(new Band { Type = "LSC", F = 90, Q = 0.71 });
                foreach (double f in new double[] { 200, 500, 1200, 2500, 4500, 7500 }) n.Bands.Add(new Band { F = f });
                n.Bands.Add(new Band { Type = "HSC", F = 11000, Q = 0.71 });
                EndProbe(true); saved = null; cur = n; phone = phones.View == "all" ? Phones.None : phones.View; undo.Clear(); graph.Selected = -1; ShowPreset(); Push(); RefreshList();
            });
        }

        void AddBand(double f, double g)
        {
            Edit(delegate { cur.Bands.Add(new Band { F = Math.Round(f), G = Math.Round(g, 1), Q = 1 }); graph.Selected = cur.Bands.Count - 1; }, true);
        }

        void RemoveBand(int i) { Edit(delegate { cur.Bands.RemoveAt(i); graph.Selected = -1; }, true); }

        // ---------- presets ----------
        List<string> Unpinned() { return presets.Select(p => p.Name).Where(n => !pins.Contains(n)).OrderBy(n => order.IndexOf(n)).ToList(); } // -1 = new = first; stable, so new ones stay newest first

        // reveal: scroll to the preset in use. Otherwise the list stays where it was.
        void RefreshList(bool reveal = false)
        {
            var sv = FindScroll(list); double at = sv == null ? 0 : sv.VerticalOffset; var free = Unpinned();
            string q = search.Text.Trim(); searchHint.Visibility = search.Text == "" ? Visibility.Visible : Visibility.Collapsed;
            F<TextBlock>("PhoneName").Text = PhoneLabel(phones.View); System.Windows.Automation.AutomationProperties.SetName(phoneBtn, Lang.S("Tai nghe: ") + PhoneLabel(phones.View));
            var items = presets.Where(p => phones.Shows(p.Name)).Where(p => p.Name.IndexOf(q, StringComparison.CurrentCultureIgnoreCase) >= 0)
                .Select(p => new Item { P = p, Pinned = pins.Contains(p.Name), Order = pins.Contains(p.Name) ? pins.IndexOf(p.Name) : 100000 + free.IndexOf(p.Name) })
                .OrderBy(x => x.Order).ToList();
            var view = new ListCollectionView(items); view.GroupDescriptions.Add(new PropertyGroupDescription("Group"));
            syncing = true; list.ItemsSource = view; list.SelectedItem = blind || (comparing && rival == null) ? null : items.FirstOrDefault(x => x.Name == (comparing ? rival : cur).Name); syncing = false;
            list.UpdateLayout(); if (sv != null) sv.ScrollToVerticalOffset(at);
            if (reveal && list.SelectedItem != null) { list.UpdateLayout(); list.ScrollIntoView(list.SelectedItem); }
        }

        static ScrollViewer FindScroll(DependencyObject d)
        {
            var s = d as ScrollViewer; if (s != null) return s;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++) { s = FindScroll(VisualTreeHelper.GetChild(d, i)); if (s != null) return s; }
            return null;
        }

        // ---------- sorting by hand ----------
        // Next to a pinned preset = pinned; next to an unpinned one = unpinned.
        void MovePreset(string name, string target, bool below)
        {
            if (name == target) return; bool pin = pins.Contains(target); var seq = pin ? pins : Unpinned();
            pins.Remove(name); seq.Remove(name); seq.Insert(seq.IndexOf(target) + (below ? 1 : 0), name);
            if (pin) order.Remove(name); else order = seq;
            SaveState(); RefreshList();
        }

        // The row nearest to a height in the list, and whether the drop goes below it.
        Item RowAt(double y, out bool below, out double line)
        {
            Item best = null; double bd = 1e9; below = false; line = 0;
            foreach (Item it in list.Items)
            {
                var c = list.ItemContainerGenerator.ContainerFromItem(it) as FrameworkElement; if (c == null || c.ActualHeight == 0) continue;
                double top = c.TranslatePoint(new Point(0, 0), listHost).Y, mid = top + c.ActualHeight / 2, d = Math.Abs(y - mid);
                if (d < bd) { bd = d; best = it; below = y > mid; line = below ? top + c.ActualHeight : top; }
            }
            return best;
        }

        void ShowDrop()
        {
            bool below; double line, y = Mouse.GetPosition(listHost).Y; RowAt(y, out below, out line);
            dropLine.Margin = new Thickness(4, Math.Max(0, Math.Min(listHost.ActualHeight - 3, line - 1.5)), 14, 0); dropLine.Visibility = Visibility.Visible;
        }

        void StopSort()
        {
            if (held != null) { var c = list.ItemContainerGenerator.ContainerFromItem(held) as UIElement; if (c != null) c.Opacity = 1; }
            held = null; sorting = false; dropLine.Visibility = Visibility.Collapsed; edgeScroll.Stop();
        }

        // Press and release = play that preset. Press and pull = move it, without playing it.
        void WireSort()
        {
            edgeScroll = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(30) };
            edgeScroll.Tick += delegate
            {
                double y = Mouse.GetPosition(listHost).Y; var sv = FindScroll(list); if (sv == null) return;
                double d = y < 28 ? -10 : y > listHost.ActualHeight - 28 ? 10 : 0; if (d != 0) { sv.ScrollToVerticalOffset(sv.VerticalOffset + d); ShowDrop(); }
            };
            listHost.PreviewMouseLeftButtonDown += (s, e) =>
            {
                var el = e.OriginalSource as FrameworkElement; var it = el == null ? null : el.DataContext as Item; if (it == null) return;
                for (DependencyObject v = el; v != null && v != list; v = VisualTreeHelper.GetParent(v)) if (v is Button) return; // the star
                if (!listHost.CaptureMouse()) return; e.Handled = true; held = it; heldAt = e.GetPosition(listHost); sorting = false;
            };
            listHost.MouseMove += (s, e) =>
            {
                if (held == null) return;
                if (!sorting)
                {
                    if (comparing || Math.Abs(e.GetPosition(listHost).Y - heldAt.Y) < 7) return;
                    sorting = true; edgeScroll.Start(); var c = list.ItemContainerGenerator.ContainerFromItem(held) as UIElement; if (c != null) c.Opacity = 0.4;
                }
                ShowDrop();
            };
            listHost.MouseLeftButtonUp += (s, e) =>
            {
                if (held == null) return; var it = held; bool moved = sorting, below; double line; var to = RowAt(e.GetPosition(listHost).Y, out below, out line);
                StopSort(); listHost.ReleaseMouseCapture(); e.Handled = true;
                if (moved) { if (to != null) MovePreset(it.Name, to.Name, below); }
                else { var c = list.ItemContainerGenerator.ContainerFromItem(it) as ListBoxItem; if (c != null) c.Focus(); list.SelectedItem = it; }
            };
            listHost.LostMouseCapture += delegate { if (held != null) StopSort(); };
        }

        // ---------- headphones ----------
        static string PhoneLabel(string p) { return p == "all" ? Lang.S("Tất cả") : p == Phones.None ? Lang.S("Chưa gán tai nghe") : p == Phones.Any ? Lang.S("Mọi tai nghe") : p; }

        ContextMenu NewMenu(UIElement at) { return new ContextMenu { PlacementTarget = at, Placement = PlacementMode.Bottom, Style = (Style)w.FindResource(typeof(ContextMenu)) }; }
        void AddItem(ContextMenu m, string head, Action a) { var it = new MenuItem { Header = new TextBlock { Text = head }, Style = (Style)w.FindResource(typeof(MenuItem)) }; it.Click += delegate { a(); }; m.Items.Add(it); }

        void SetView(string v) { phones.View = v; phones.Save(); RefreshList(); UpdateStatus(); }

        void PhoneMenu()
        {
            var m = NewMenu(phoneBtn); AddItem(m, Lang.S("Tất cả  (") + presets.Count + ")", delegate { SetView("all"); });
            foreach (var n in phones.Names.Concat(new[] { Phones.None })) { string v = n; AddItem(m, PhoneLabel(v) + "  (" + presets.Count(p => phones.Of(p.Name) == v) + ")", delegate { SetView(v); }); }
            AddItem(m, Lang.S("Chọn từ kho tai nghe..."), OpenBank); AddItem(m, Lang.S("Thêm tai nghe..."), delegate { AddPhone(Lang.S("Thêm tai nghe"), ""); });
            string cv = phones.View;
            if (cv != "all" && cv != Phones.None && cv != "Cosmo") AddItem(m, Lang.S("Bỏ tai nghe ") + cv, delegate
            {
                Ask(Lang.S("Bỏ tai nghe \"") + cv + "\"?", Lang.S("Các EQ vẫn giữ nguyên, chỉ bỏ gán với tai nghe này."), null, new[] { Lang.S("Hủy"), Lang.S("Bỏ") }, k => { if (k == 1) { phones.Remove(cv); DropEar(cv); phones.Save(); phone = phones.Of(cur.Name); RefreshList(); UpdateStatus(); } });
            });
            m.IsOpen = true;
        }

        void AddPhone(string head, string start)
        {
            Ask(head, Lang.S("EQ có tên tai nghe sẽ tự vào nhóm. EQ khác: nhấp phải để gán."), start, new[] { Lang.S("Hủy"), Lang.S("Thêm") }, k =>
            {
                if (k == 0) return; string n = Regex.Replace(dlgBox.Text, @"\s+", " ").Trim();
                if (n == "" || n == "all" || n == Phones.Any || phones.Names.Any(x => string.Equals(x, n, StringComparison.OrdinalIgnoreCase))) { AddPhone(n == "" ? Lang.S("Cần nhập tên") : Lang.S("Tên tai nghe đã tồn tại"), n); return; }
                phones.Names.Add(n); SetView(n);
            });
        }

        void ShowPhones(string pick)
        {
            foreach (var n in phones.Names.Concat(new[] { Phones.Any, Phones.None }))
                dlgPhones.Children.Add(new RadioButton { Content = PhoneLabel(n), Tag = n, IsChecked = n == pick, Padding = new Thickness(0) });
            dlgPhones.Visibility = Visibility.Visible;
        }
        string PickedPhone() { var b = dlgPhones.Children.OfType<RadioButton>().FirstOrDefault(x => x.IsChecked == true); return b == null ? Phones.None : (string)b.Tag; }

        void DraftMenu()
        {
            var m = NewMenu(F<Button>("More")); var l = drafts.List();
            foreach (var x in l.Take(15)) { var d = x; AddItem(m, d.Time.ToString("HH:mm dd/MM") + "   " + (d.Name == "" ? Lang.S("Chưa đặt tên") : d.Name), delegate { OpenDraft(d); }); }
            m.IsOpen = true;
        }

        // Opens as an unsaved edit of the preset it came from.
        void OpenDraft(Preset d)
        {
            Guard(delegate { EndProbe(true); cur = d.Clone(); saved = presets.FirstOrDefault(p => p.Name == cur.Name); phone = phones.Of(cur.Name); undo.Clear(); graph.Selected = -1; ShowPreset(); Push(); RefreshList(); });
        }

        // Picks up preset files that were added or changed outside the app, when its window comes to the front.
        void Rescan()
        {
            if (dialog.Visibility == Visibility.Visible || comparing || probing) return;
            string s; try { s = store.Stamp(); } catch (IOException) { return; }
            if (s == stamp) return;
            bool clean = !Modified; stamp = s; presets = store.Load(new List<string>());
            var mine = presets.FirstOrDefault(p => p.Name == cur.Name); saved = mine;
            if (mine != null && clean && !cur.SameSound(mine)) { cur = mine.Clone(); undo.Clear(); ShowPreset(); Push(); }
            RefreshList(); UpdateStatus();
        }

        void Load(Preset p)
        {
            Guard(delegate { Use(p); });
        }

        void Use(Preset p) { EndProbe(true); songAuto = null; saved = p; cur = p.Clone(); phone = phones.Of(cur.Name); undo.Clear(); graph.Selected = -1; ShowPreset(); Push(); RefreshList(true); }

        // Unsaved edits are never thrown away silently.
        void Guard(Action go)
        {
            if (!Modified || (saved == null && cur.Name == "" && undo.Count == 0)) { go(); return; }
            Ask(Lang.S("Lưu chỉnh sửa của \"") + (cur.Name == "" ? Lang.S("EQ chưa đặt tên") : cur.Name) + "\"?", Lang.S("Nếu bỏ, bản nháp vẫn nằm trong ••• > Bản nháp."), null,
                new[] { Lang.S("Hủy"), Lang.S("Bỏ chỉnh sửa"), Lang.S("Lưu") }, k =>
                {
                    if (k == 0) RefreshList();
                    else if (k == 1) { try { drafts.Add(cur); } catch (Exception e) { note = Lang.S("LỖI cất bản nháp, chưa bỏ gì: ") + e.Message; UpdateStatus(); RefreshList(); return; } go(); }
                    else SaveFlow(go);
                });
        }

        // Saving over an existing preset has to be chosen; the default is a new copy.
        void SaveFlow(Action then, string head = null, string name = null)
        {
            if (cur.Name == "") { SaveAs(then); return; }
            if (saved == null) { SaveCurrent(); if (then != null) then(); return; }
            Ask(head ?? Lang.S("Lưu thành bản mới?"), Lang.S("Bản gốc \"") + cur.Name + Lang.S("\" giữ nguyên. Chọn Ghi đè để thay bản gốc."), name ?? store.FreeName(cur.Name),
                new[] { Lang.S("Hủy"), Lang.S("Ghi đè"), Lang.S("Lưu bản mới") }, k =>
                {
                    if (k == 0) { RefreshList(); return; }
                    if (k == 1)
                    {
                        try { store.KeepOld(cur.Name); } catch (Exception e) { note = Lang.S("LỖI cất bản cũ, chưa ghi đè: ") + e.Message; UpdateStatus(); return; }
                    }
                    else
                    {
                        string n = Store.CleanName(dlgBox.Text);
                        if (n == "" || store.Exists(n)) { SaveFlow(then, n == "" ? Lang.S("Cần nhập tên") : Lang.S("Tên preset đã tồn tại"), n); return; }
                        NextTo(n, cur.Name); cur.Name = n; saved = null;
                    }
                    SaveCurrent(); if (then != null) then();
                });
        }

        // A copy of a pinned preset is pinned right under it; any other copy is new and lands first under "Tất cả".
        void NextTo(string copy, string original) { int i = pins.IndexOf(original); if (i >= 0 && !pins.Contains(copy)) pins.Insert(i + 1, copy); }

        void SaveCurrent()
        {
            if (cur.Name == "") { SaveAs(null); return; }
            try { store.Save(cur); } catch (Exception e) { note = Lang.S("LỖI lưu preset: ") + e.Message; UpdateStatus(); return; }
            if (phones.Of(cur.Name) == Phones.None && phone != Phones.None) { phones.Set(cur.Name, phone); phones.Save(); } phone = phones.Of(cur.Name);
            saved = cur.Clone(); presets.RemoveAll(p => p.Name == cur.Name); presets.Add(saved);
            presets = Store.Sort(presets); stamp = store.Stamp();
            SaveState(); RefreshList(true); UpdateStatus();
        }

        void AskName(string head, string start, Action<string> ok, string own = null)
        {
            Ask(head, "", start, new[] { Lang.S("Hủy"), "OK" }, k =>
            {
                if (k == 0) return; string n = Store.CleanName(dlgBox.Text);
                bool same = own != null && string.Equals(n, own, StringComparison.OrdinalIgnoreCase);
                if (n == "" || (store.Exists(n) && !same)) { AskName(n == "" ? Lang.S("Cần nhập tên") : Lang.S("Tên preset đã tồn tại"), n, ok, own); return; }
                ok(n);
            });
        }

        void SaveAs(Action then) { AskName(Lang.S("Lưu thành preset mới"), cur.Name != "" && store.Exists(cur.Name) ? store.FreeName(cur.Name) : cur.Name, n => { NextTo(n, cur.Name); cur.Name = n; saved = null; SaveCurrent(); if (then != null) then(); }); }

        void Rename()
        {
            if (saved == null) SaveAs(null); else Rename(cur.Name);
        }

        // Works on any preset in the list; the EQ that is playing is not touched.
        void Rename(string old, string head = null, string start = null, string pick = null)
        {
            Ask(head ?? Lang.S("Sửa \"") + old + "\"", Lang.S("Tên và tai nghe của EQ này."), start ?? old, head == null ? new[] { Lang.S("Hủy"), Lang.S("Xóa"), "OK" } : new[] { Lang.S("Hủy"), "OK" }, k =>
            {
                if (k == 0) return; if (k == 1 && head == null) { Remove(old); return; } string n = Store.CleanName(dlgBox.Text), ph = PickedPhone();
                if (n == "" || (store.Exists(n) && !string.Equals(n, old, StringComparison.OrdinalIgnoreCase))) { Rename(old, n == "" ? Lang.S("Cần nhập tên") : Lang.S("Tên preset đã tồn tại"), n, ph); return; }
                if (n != old)
                {
                    try { File.Move(store.PathOf(old), store.PathOf(n)); }
                    catch (Exception e) { note = Lang.S("LỖI đổi tên: ") + e.Message; UpdateStatus(); return; }
                    foreach (var p in presets) if (p.Name == old) p.Name = n;
                    if (saved != null && saved.Name == old) saved.Name = n;
                    if (cur.Name == old) cur.Name = n;
                    int i = pins.IndexOf(old); if (i >= 0) pins[i] = n; i = order.IndexOf(old); if (i >= 0) order[i] = n;
                    phones.Forget(old); devices.Renamed(old, n); songs.Renamed(old, n); if (songAuto == old) songAuto = n; if (songBase == old) songBase = n;
                }
                phones.Set(n, ph); phones.Save(); if (cur.Name == n) phone = ph;
                stamp = store.Stamp(); SaveState(); RefreshList(); UpdateStatus();
            });
            ShowPhones(pick ?? phones.Of(old));
        }
        // The file goes to "Da xoa". The EQ that is playing goes on, without a name when it was this one.
        string goneName, goneFile, gonePhone; bool gonePin; int gonePlace; List<string> goneDevices; List<string[]> goneSongs; readonly DispatcherTimer goneTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(12) };
        void ShowGone(bool on) { goneTimer.Stop(); F<Border>("GoneBar").Visibility = on ? Visibility.Visible : Visibility.Collapsed; if (on) { F<TextBlock>("GoneText").Text = Lang.S("Đã xóa ") + goneName; goneTimer.Start(); } }
        void Remove(string name)
        {
            try { goneFile = store.Delete(name); } catch (Exception e) { note = Lang.S("LỖI xóa preset: ") + e.Message; UpdateStatus(); return; }
            goneName = name; gonePhone = phones.Of(name); gonePin = pins.Contains(name); gonePlace = (gonePin ? pins : order).IndexOf(name); goneDevices = devices.Map.Where(x => x.Value == name).Select(x => x.Key).ToList(); goneSongs = songs.Rules.Where(x => x[2] == name).Select(x => (string[])x.Clone()).ToList(); phones.Forget(name); phones.Save(); devices.Renamed(name, null); songs.Renamed(name, null); pins.Remove(name); order.Remove(name); presets.RemoveAll(p => p.Name == name);
            if (cur.Name == name) { saved = null; cur.Name = ""; } stamp = store.Stamp(); SaveState(); RefreshList(); note = ""; UpdateStatus(); ShowGone(true);
        }
        void BringBack()
        {
            if (goneFile == null || !File.Exists(goneFile)) return; string n = store.Exists(goneName) ? store.FreeName(goneName) : goneName; try { File.Move(goneFile, store.PathOf(n)); } catch (Exception e) { note = Lang.S("LỖI khôi phục: ") + e.Message; UpdateStatus(); return; }
            goneFile = null; if (gonePhone != Phones.None) { phones.Set(n, gonePhone); phones.Save(); } if (gonePlace >= 0) { var seat = gonePin ? pins : order; seat.Insert(Math.Min(gonePlace, seat.Count), n); } foreach (var k in goneDevices) devices.Map[k] = n; devices.Renamed(n, n); foreach (var a in goneSongs) { a[2] = n; songs.Rules.Add(a); } songs.Renamed(n, n); ShowGone(false); presets = store.Load(new List<string>()); stamp = store.Stamp(); var p = presets.FirstOrDefault(x => x.Name == n);
            if (p != null && cur.Name == "" && cur.SameSound(p)) { cur.Name = n; saved = p; } else if (saved != null) saved = presets.FirstOrDefault(x => x.Name == saved.Name) ?? saved; SaveState(); RefreshList(); note = Lang.S("Đã khôi phục \"") + n + "\"."; UpdateStatus();
        }

        void ImportFiles(string[] files)
        {
            var errors = new List<string>(); int n = store.Import(files, errors);
            presets = store.Load(new List<string>()); RefreshList();
            note = Lang.S("Đã nhập ") + n + "/" + files.Length + " preset" + (errors.Count > 0 ? Lang.S(". Lỗi: ") + errors[0] : n < files.Length ? Lang.S(" (bỏ qua tên trùng)") : ""); UpdateStatus();
        }

        static Brush Red { get { return Skin.Brush("Red"); } } static readonly string[] Harm = { Lang.S("Xóa"), Lang.S("Xóa bản dư"), Lang.S("Xóa cả hai loại"), Lang.S("Chỉ xóa bản kém hơn") };
        bool askHere; // a question that may be asked over the cover
        void Ask(string head, string text, string input, string[] buttons, Action<int> done)
        {
            if (tone != null) tone.Stop(); if (!askHere) SetGaze(false); dlgTitle.Text = head; dlgText.Text = text; dlgText.Visibility = text == "" ? Visibility.Collapsed : Visibility.Visible;
            dlgBox.Visibility = input == null ? Visibility.Collapsed : Visibility.Visible; dlgBox.Text = input ?? ""; dlgButtons.Children.Clear(); dlgPhones.Children.Clear(); dlgPhones.Visibility = Visibility.Collapsed;
            for (int i = 0; i < buttons.Length; i++)
            {
                int k = i; bool last = i == buttons.Length - 1; var b = new Button { Content = buttons[i], Margin = new Thickness(8, 0, 0, 0) };
                bool harm = Array.IndexOf(Harm, buttons[i]) >= 0; if (last) { b.Style = (Style)w.FindResource("Primary"); if (harm) b.Resources["Accent"] = Red; } else if (harm) b.Foreground = Red;
                System.Windows.Automation.AutomationProperties.SetAutomationId(b, "DlgBtn" + i);
                Action a = delegate { dialog.Visibility = Visibility.Collapsed; done(k); };
                b.Click += delegate { a(); }; dlgButtons.Children.Add(b); if (last) { dialogDefault = a; b.Loaded += delegate { if (input == null) b.Focus(); }; }
            }
            dialog.Visibility = Visibility.Visible;
            if (input != null) w.Dispatcher.BeginInvoke(new Action(delegate { dlgBox.Focus(); dlgBox.SelectAll(); }), DispatcherPriority.Input);
        }

        // ---------- wiring ----------
        void Wire()
        {
            graph.EditStart += BeginEdit; graph.Edited += delegate { Changed(false); }; graph.SelectionChanged += SyncRows;
            graph.AddAt += AddBand; graph.RemoveAt += RemoveBand;
            F<Button>("AddBand").Click += delegate { AddBand(1000, 0); };
            F<Button>("Flatten").Click += delegate { Flatten(); }; F<Button>("NewEq").Click += delegate { NewEq(); };
            MakeKnobs(); WireExtras(); F<Button>("Rate").Click += delegate { RateMenu(); }; F<Button>("PullIn").Click += delegate { PullIn(); }; F<Button>("Blind").Click += delegate { StartBlind(); };
            WireSort(); graph.SoloClick += ToggleSolo; phoneBtn.Click += delegate { PhoneMenu(); };
            F<Button>("Compare").Click += delegate { StartCompare(); }; F<Button>("CompareUse").Click += delegate { if (blind) Vote(); else EndCompare(true); }; F<Button>("CompareStop").Click += delegate { if (blind) { blind = flip = playB = false; ShowPlayed(); RefreshList(); } else EndCompare(false); };
            RoutedEventHandler side = delegate { if (syncing) return; bool second = playBBtn.IsChecked == true; playB = second ^ (blind && flip); if (second) heard2 = true; else heard1 = true; ShowPlayed(); }; playABtn.Checked += side; playBBtn.Checked += side;
            search.TextChanged += delegate { RefreshList(); };
            list.SelectionChanged += delegate { var it = list.SelectedItem as Item; if (syncing || it == null) return; if (comparing) { rival = it.P; playB = true; ShowPlayed(); } else Load(it.P); };
            list.AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler((s, e) =>
            {
                var b = e.OriginalSource as Button; var it = b == null ? null : b.DataContext as Item; if (it == null) return; if ((string)b.Tag == "drop") { if (!comparing) Remove(it.Name); return; }
                if (!pins.Remove(it.Name)) { pins.Add(it.Name); order.Remove(it.Name); } SaveState(); RefreshList();
            }));
            list.MouseDoubleClick += (s, e) => { if (e.ChangedButton == MouseButton.Left) TwiceOn(e.OriginalSource); };
            list.PreviewKeyDown += (s, e) => { var it = list.SelectedItem as Item; if (e.Key == Key.Delete && it != null && !comparing) { e.Handled = true; Remove(it.Name); } };
            F<Button>("GoneUndo").Click += delegate { BringBack(); }; goneTimer.Tick += delegate { ShowGone(false); };
            // Right click = rename. Handled here so that it does not also select (and play) the preset.
            list.PreviewMouseRightButtonDown += (s, e) =>
            {
                var el = e.OriginalSource as FrameworkElement; var it = el == null ? null : el.DataContext as Item; if (it == null) return;
                e.Handled = true; if (!comparing) Rename(it.Name);
            };
            bool sliding = false;
            pre.PreviewMouseLeftButtonDown += delegate { sliding = false; };
            pre.ValueChanged += delegate
            {
                if (syncing) return; if (!sliding || Mouse.LeftButton != MouseButtonState.Pressed) { BeginEdit(); sliding = true; }
                SetPre(Math.Round(pre.Value, 1)); Changed(false);
            };
            Action commitPre = delegate { double v; if (Num.Try(preBox.Text, out v) && Math.Abs(v - cur.Pre) > 0.0001) Edit(delegate { SetPre(Math.Max(-20, Math.Min(6, v))); }); preBox.Text = Num.S(cur.Pre); };
            preBox.LostKeyboardFocus += delegate { commitPre(); }; preBox.PreviewKeyDown += (s, e) => { if (e.Key == Key.Enter) { commitPre(); preBox.SelectAll(); e.Handled = true; } };
            power.Click += delegate { eqOn = !eqOn; graph.EqOn = eqOn; graph.InvalidateVisual(); UpdateStatus(); Push(); };
            RoutedEventHandler opt = delegate
            {
                if (syncing) return; antiClip = antiBox.IsChecked == true; keepLevel = keepBox.IsChecked == true; showZone = zoneBox.IsChecked == true; showSpec = specBox.IsChecked == true;
                if (!antiClip) clip.Reduction = 0; SaveState(); UpdateStatus(); Push();
            };
            foreach (var c in new[] { antiBox, keepBox, zoneBox, specBox }) { c.Checked += opt; c.Unchecked += opt; }
            RoutedEventHandler tab = delegate { if (syncing) return; after = tabAfter.IsChecked == true; SaveState(); UpdateStatus(); };
            tabEq.Checked += tab; tabAfter.Checked += tab;
            F<Button>("Reset").Click += delegate
            {
                Ask(Lang.S("Khôi phục cài đặt mặc định?"), Lang.S("Bật: EQ, Chống clip, Giữ âm lượng, Vùng chuẩn.\nTắt: Nghe nhỏ, Bìa nét, Lời bài hát, Đồng hồ VU, Chạy cùng Windows.\nMàu nhấn về mặc định. Preset và mục ghim giữ nguyên."), null, new[] { Lang.S("Hủy"), "Reset" }, k =>
                {
                    if (k == 0) return; antiClip = keepLevel = showZone = eqOn = true; after = showSpec = false; spectrum.Look = Spectrum.First; spectrum.Also = -1; spectrum.Tinted = true; quiet = 0; SyncQuiet(); accent = Teal; accentAuto = true; SetZoneLook(0.5); SetSharp(false); SetLyric(false); vu = vuBar = vuWarm = false; vuZero = -18; eco = null; ShowVu(); ShowEco(); SetGrid(true); SetCurve(true); target = null; graph.EqOn = true; graph.InvalidateVisual();
                    if (autoRun != null && autoRun.Checked) autoRun.PerformClick(); SaveState(); UpdateStatus(); Push();
                });
            };
            undoBtn.Click += delegate { Undo(); }; save.Click += delegate { SaveFlow(null); }; F<Button>("SaveAs").Click += delegate { SaveAs(null); };
            F<Button>("TakeOver").Click += delegate { owned = true; repairs = 0; Push(); if (note != "") owned = false; ShowBanner(); UpdateStatus(); };
            F<Button>("Import").Click += delegate
            {
                var d = new Microsoft.Win32.OpenFileDialog { Multiselect = true, Filter = "EQ (*.peace;*.txt)|*.peace;*.txt" }; if (d.ShowDialog(w) == true) ImportFiles(d.FileNames);
            };
            w.Drop += (s, e) => { var f = e.Data.GetData(DataFormats.FileDrop) as string[]; if (f == null) return; var lists = f.Where(q => System.Text.RegularExpressions.Regex.IsMatch(q, @"\.(m3u8?|fplite)$", System.Text.RegularExpressions.RegexOptions.IgnoreCase)).ToArray(); if (lists.Length > 0) { TakeLists(lists); return; } var tunes = f.Where(IsSong).ToArray(); if (tunes.Length > 0) { OpenFiles(tunes); return; } string pic = f.FirstOrDefault(Backdrop.IsPicture); if (pic != null) SetPicture(pic); f = f.Where(q => !Backdrop.IsPicture(q)).ToArray(); if (f.Length > 0 && !comparing) ImportFiles(f); };
            RenderOptions.SetBitmapScalingMode(backdrop, BitmapScalingMode.HighQuality); LoadPicture(); F<Border>("Ambient").Child = still; F<Border>("Ambient2").Child = aurora; var fullBtn = F<Button>("Full"); fullBtn.ToolTip = Lang.S("Toàn màn hình (Alt+Enter hoặc F11)"); fullBtn.Click += delegate { SetFull(!full); graph.Focus(); }; SetPanels(listOn, bandOn, levelOn); F<Button>("ToggleList").Click += delegate { SetPanels(!listOn, bandOn, levelOn); SaveState(); }; F<Button>("ToggleBand").Click += delegate { SetPanels(listOn, !bandOn, levelOn); SaveState(); }; F<Button>("ToggleLevel").Click += delegate { SetPanels(listOn, bandOn, !levelOn); SaveState(); };
            F<Button>("Panels").Click += delegate { bool on = !(listOn || bandOn || levelOn); SetPanels(on, on, on); SaveState(); }; F<Button>("Compare").Click += delegate { if (!listOn) { SetPanels(true, bandOn, levelOn); SaveState(); } }; // the other EQ is picked from the list
            var ver = typeof(Spectrum).Assembly.GetName().Version; F<TextBlock>("Version").Text = "Overtone " + ver.Major + "." + ver.Minor; var ambBox = F<CheckBox>("UseAmbient"); RoutedEventHandler amb = delegate { if (!syncing) SetAmbient(ambBox.IsChecked == true); }; ambBox.Checked += amb; ambBox.Unchecked += amb; var rimBox = F<CheckBox>("UseRim"); RoutedEventHandler rimmed = delegate { if (!syncing) SetRim(rimBox.IsChecked == true); }; rimBox.Checked += rimmed; rimBox.Unchecked += rimmed; MakeVu(); var vuBox = F<CheckBox>("UseVu"); RoutedEventHandler vued = delegate { if (!syncing) SetVu(vuBox.IsChecked == true); }; vuBox.Checked += vued; vuBox.Unchecked += vued; var vuRow = F<CheckBox>("UseVuBar"); RoutedEventHandler rowed = delegate { if (!syncing) SetVuBar(vuRow.IsChecked == true); }; vuRow.Checked += rowed; vuRow.Unchecked += rowed; ShowVu(); var ecoBox = F<CheckBox>("UseEco"); RoutedEventHandler ecoed = delegate { if (!syncing) SetEco(ecoBox.IsChecked == true); }; ecoBox.Checked += ecoed; ecoBox.Unchecked += ecoed; ShowEco();
            var folBox = F<CheckBox>("Follow"); RoutedEventHandler fol = delegate { if (!syncing) SetFollow(folBox.IsChecked == true); }; folBox.Checked += fol; folBox.Unchecked += fol; if (follow) { bool amb0 = ambient; SetFollow(true); ambient = amb0; ShowAmbient(); }
            F<Button>("Language").Content = Lang.En ? "Tiếng Việt" : "English"; F<Button>("Language").Click += delegate { AskLang(); }; F<Slider>("ZoneLook").ValueChanged += delegate { SetZoneLook(F<Slider>("ZoneLook").Value); }; F<Slider>("ZoneLook").LostMouseCapture += delegate { SaveState(); }; F<Slider>("ZoneLook").LostKeyboardFocus += delegate { SaveState(); }; F<Button>("SpecLook").Click += delegate { CloseLook(); SpecMenu().IsOpen = true; }; F<Button>("Picture").Click += delegate { CloseLook(); PictureMenu(); };
            var more = F<Button>("More");
            more.Click += delegate
            {
                var m = new ContextMenu { PlacementTarget = more, Placement = PlacementMode.Bottom, Style = (Style)w.FindResource(typeof(ContextMenu)) };
                Action<string, Action> add = (h, a) => { var it = new MenuItem { Header = h, Style = (Style)w.FindResource(typeof(MenuItem)) }; it.Click += delegate { a(); }; m.Items.Add(it); };
                Action<string> group = h => { var x = new TextBlock { Text = h, FontSize = 11, Margin = new Thickness(0, 4, 0, 0) }; x.SetResourceReference(TextBlock.ForegroundProperty, "Dim"); m.Items.Add(new MenuItem { Header = x, IsEnabled = false, Style = (Style)w.FindResource(typeof(MenuItem)) }); };
                group(Lang.S("EQ hiện tại")); int nd = drafts.List().Count; if (nd > 0) add(Lang.S("Bản nháp (") + nd + ")", DraftMenu);
                add(Lang.S("Sao chép EQ"), CopyEq); add(Lang.S("Dán EQ (Ctrl+V)"), PasteEq); add(Lang.S("Chuyển sang tai nghe khác"), PadMenu); group(Lang.S("Ứng dụng"));
                add(Lang.S("Mở thư mục preset"), delegate { Process.Start("explorer.exe", "\"" + store.Dir + "\""); });
                if (owned) add(Lang.S("Trả quyền cho Peace"), delegate { apo.Restore(); owned = false; note = ""; ShowBanner(); UpdateStatus(); });
                m.IsOpen = true;
            };
            w.PreviewMouseDown += (s, e) => { if (e.ChangedButton != MouseButton.XButton1 && e.ChangedButton != MouseButton.XButton2) return; e.Handled = true; Travel(e.ChangedButton == MouseButton.XButton1 ? -1 : 1); };
            w.PreviewKeyDown += (s, e) => { if (TravelKey(e)) e.Handled = true; };
            w.PreviewKeyDown += (s, e) =>
            {
                if (dialog.Visibility == Visibility.Visible)
                {
                    if (e.Key == Key.Escape) { ((Button)dlgButtons.Children[0]).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); e.Handled = true; }
                    else if (e.Key == Key.Enter && dlgBox.IsKeyboardFocused) { dialogDefault(); e.Handled = true; }
                    return;
                }
                if (gaze) { if (e.Key == Key.Escape && gazeList) ShowGazeList(false); else if (e.Key == Key.Escape || FullKey(e.Key, e.SystemKey)) { if (!e.IsRepeat) SetGaze(false); } else if (e.Key == Key.Space) PressMedia(0); e.Handled = true; return; }
                if (FullKey(e.Key, e.SystemKey) || (e.Key == Key.Escape && full && !(Keyboard.FocusedElement is TextBox))) { if (!e.IsRepeat) SetFull(!full); e.Handled = true; return; }
                if (music) { if (MusicKey(e)) e.Handled = true; return; }
                if (comparing) return;
                if (probing && e.Key == Key.Space && !(Keyboard.FocusedElement is TextBox)) { if (!e.IsRepeat) MarkHarsh(); e.Handled = true; return; }
                bool ctrl = Keyboard.Modifiers == ModifierKeys.Control;
                if (ctrl && e.Key == Key.S) { graph.Focus(); if (Modified) SaveFlow(null); e.Handled = true; }
                if (ctrl && e.Key == Key.V && !(Keyboard.FocusedElement is TextBox)) { PasteEq(); e.Handled = true; }
                if (ctrl && e.Key == Key.Z && !(Keyboard.FocusedElement is TextBox)) { Undo(); e.Handled = true; }
                if (e.Key == Key.Delete && graph.IsKeyboardFocused && graph.Selected >= 0) { RemoveBand(graph.Selected); e.Handled = true; }
            };
            w.Activated += delegate { Rescan(); };
            w.Closing += (s, e) =>
            {
                SetGaze(false); KeepMusic(); if (quitting || test) player.Dispose(); EndProbe(true); if (dirtyLive) Push(); if (comparing) EndCompare(false); if (solo != 0) { solo = 0; ShowPlayed(); } // hidden or closed: always the full EQ
                if (!owned && Modified && undo.Count > 0) drafts.Add(cur); if (!quitting && !test) { e.Cancel = true; w.Hide(); } spectrum.Stop();
            };
            WireMusic();
            MakeEdge(); w.SourceInitialized += delegate { TitleBar(); ShowEco(); };
        }

        void Undo()
        {
            if (undo.Count == 0) return; cur = undo[undo.Count - 1]; undo.RemoveAt(undo.Count - 1); ShowPreset(); ShowProbe(); dirtyLive = true;
        }

        // Twice on the preset being edited: back to how it was saved. Counts as one edit, so one Undo brings the changes back.
        void TwiceOn(object o)
        {
            if (Pressed(o)) return; var d = o as DependencyObject; while (d != null && !(d is ListBoxItem)) d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
            var it = d == null ? null : ((ListBoxItem)d).Content as Item; if (it != null && saved != null && it.Name == saved.Name) BackToSaved();
        }
        void BackToSaved()
        {
            if (saved == null || !Modified || comparing || probing || dialog.Visibility == Visibility.Visible) return;
            BeginEdit(); cur = saved.Clone(); graph.Selected = -1; note = Lang.S("Đã khôi phục bản đã lưu. Ctrl+Z để lấy lại chỉnh sửa."); ShowPreset(); dirtyLive = true;
        }

        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int size);

        void ShowWindow() { w.Show(); if (w.WindowState == WindowState.Minimized) w.WindowState = WindowState.Normal; w.Activate(); }

        static string StartCommand { get { return "\"" + Assembly.GetExecutingAssembly().Location + "\" --tray"; } }
        // The app used to be called EQ Gon, then Kensi: starting with Windows moves over to the new name.
        static void MoveOldStart()
        {
            var was = new[] { "EqGon", "Kensi" }.Where(n => Microsoft.Win32.Registry.GetValue(RunKey, n, null) != null).ToList(); if (was.Count == 0) return;
            using (var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(RunKey.Substring(18))) { k.SetValue("Overtone", StartCommand); foreach (var n in was) k.DeleteValue(n, false); }
        }

        void MakeTray(Application app)
        {
            MoveOldStart(); var icon = System.Drawing.Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location);
            tray = new Forms.NotifyIcon { Icon = icon, Visible = true };
            tray.MouseClick += (s, e) => { if (e.Button == Forms.MouseButtons.Left) ShowWindow(); };
            var m = new Forms.ContextMenuStrip(); m.Items.Add(Lang.S("Mở Overtone"), null, delegate { ShowWindow(); }); m.Items.Add(Lang.S("Phát / tạm dừng nhạc"), null, delegate { PressMedia(0); }); m.Items.Add(Lang.S("Bài kế"), null, delegate { PressMedia(1); });
            autoRun = new Forms.ToolStripMenuItem(Lang.S("Chạy cùng Windows")) { Checked = Microsoft.Win32.Registry.GetValue(RunKey, "Overtone", null) != null };
            autoRun.Click += delegate
            {
                using (var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(RunKey.Substring(18)))
                    if (autoRun.Checked) k.DeleteValue("Overtone", false); else k.SetValue("Overtone", StartCommand);
                autoRun.Checked = !autoRun.Checked;
            };
            leave = delegate { quitting = true; tray.Visible = false; w.Close(); app.Shutdown(); }; m.Items.Add(autoRun); m.Items.Add(Lang.S("Thoát (EQ vẫn chạy)"), null, delegate { leave(); });
            tray.ContextMenuStrip = m; UpdateStatus();
        }

        [STAThread]
        static void Main(string[] args)
        {
            // --test <apoDir> <dataDir>: runs against a copy, never the real config.
            bool test = args.Length == 3 && args[0] == "--test"; bool first;
            int again = Array.IndexOf(args, "--again"), old; if (again >= 0 && again + 1 < args.Length && int.TryParse(args[again + 1], out old)) try { using (var p = Process.GetProcessById(old)) p.WaitForExit(15000); } catch (ArgumentException) { } // reopening after a change of language
            // Still the old name on purpose: an old copy and this one must not run at the same time.
            var show = new EventWaitHandle(false, EventResetMode.AutoReset, test ? "EqGonShowTest" : "EqGonShow", out first);
            string here = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location); var tunes = test ? new string[0] : args.Where(x => !x.StartsWith("--") && IsSong(x)).Select(Path.GetFullPath).ToArray(); // "Open with Overtone"
            if (!first) { if (tunes.Length > 0) LeaveFiles(Path.Combine(here, "Data"), tunes); show.Set(); return; }
            string dir = test ? args[1] : Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\EqualizerAPO", "ConfigPath", null) as string;
            if (dir == null || !Directory.Exists(dir)) { MessageBox.Show(Lang.S("Chưa cài Equalizer APO."), "Overtone"); return; }
            var app = new Application { ShutdownMode = test ? ShutdownMode.OnMainWindowClose : ShutdownMode.OnExplicitShutdown };
            var a = new App(dir, test ? args[2] : Path.Combine(here, "Data"), test);
            app.DispatcherUnhandledException += (s, e) => { a.note = Lang.S("LỖI: ") + e.Exception.Message; a.UpdateStatus(); File.AppendAllText(Path.Combine(a.data, "loi.txt"), DateTime.Now + " " + e.Exception + "\r\n"); e.Handled = true; };
            app.MainWindow = a.w; if (!test) a.MakeTray(app);
            ThreadPool.RegisterWaitForSingleObject(show, delegate { a.w.Dispatcher.BeginInvoke((Action)delegate { a.ShowWindow(); a.TakeFiles(); }); }, null, -1, false);
            if (!args.Contains("--tray")) a.w.Show(); if (tunes.Length > 0) a.OpenFiles(tunes);
            app.Run(); GC.KeepAlive(show);
        }
    }
}
