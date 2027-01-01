// The window side of Tools.cs: finding harsh treble by ear, EQ per song, moving an EQ to another headphone, quiet listening, EQ as text.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace EqGon
{
    public partial class App
    {
        void WireExtras()
        {
            MakeQuiet(); songs = new Songs(Path.Combine(data, "bai-hat.txt")); tone = new Tone(test);
            F<Button>("Probe").Click += delegate { StartProbe(); }; F<Button>("SongEq").Click += delegate { SongMenu(); }; F<Button>("Colour").Click += delegate { CloseLook(); ColourMenu(); }; WireGaze(); WireLyrics(); F<Button>("Aim").Click += delegate { TargetMenu().IsOpen = true; }; F<Button>("Match").Click += delegate { MatchMenu(); }; F<Button>("MatchNow").Click += delegate { ToggleMatch(); }; F<Button>("MediaPrev").Click += delegate { PressMedia(-1); }; var pb = F<Button>("MediaPlay"); pb.Content = mark; mark.SetResourceReference(PlayMark.InkProperty, "Accent"); pb.MouseEnter += delegate { mark.Hover = true; }; pb.MouseLeave += delegate { mark.Hover = false; }; pb.Click += delegate { PressMedia(0); }; F<Button>("MediaNext").Click += delegate { PressMedia(1); }; var gb = F<CheckBox>("ShowGrid"); gb.Checked += delegate { if (!syncing) SetGrid(true); }; gb.Unchecked += delegate { if (!syncing) SetGrid(false); }; var cb = F<CheckBox>("ShowCurve"); cb.Checked += delegate { if (!syncing) SetCurve(true); }; cb.Unchecked += delegate { if (!syncing) SetCurve(false); }; var sb = F<CheckBox>("Sharp"); sb.Checked += delegate { if (!syncing) SetSharp(true); }; sb.Unchecked += delegate { if (!syncing) SetSharp(false); };
            F<Button>("ProbeSweep").Click += delegate { if (tone.Playing) tone.Stop(); else tone.Sweep(); ShowProbe(); };
            F<Button>("ProbeMark").Click += delegate { MarkHarsh(); }; F<Button>("ProbeDone").Click += delegate { EndProbe(true); }; F<Button>("ProbeDrop").Click += delegate { EndProbe(false); };
            var at = F<Slider>("ProbeFreq"); at.ValueChanged += delegate { if (syncing || !probing) return; probeStill = clock.Elapsed.TotalSeconds; tone.Hold(Tone.Lo * Math.Pow(Tone.Hi / Tone.Lo, at.Value)); };
            var vol = F<Slider>("ProbeLevel"); vol.Value = tone.Level; vol.ValueChanged += delegate { tone.Level = vol.Value; };
            WireTime(); SyncReader();
        }

        // ---------- harsh treble, found by ear ----------
        // Each mark is a narrow cut in the EQ itself and is heard at once, so a second sweep shows whether it was enough.
        const double CutQ = 4, CutFirst = 3, CutMore = 1.5, CutMost = 9, Reaction = 0.35; // Reaction: seconds from hearing to pressing, sound buffers included
        Tone tone; bool probing; Preset probeFrom; readonly List<double> cuts = new List<double>(); double probeStill;

        void StartProbe()
        {
            if (comparing || probing) return; if (dirtyLive) Push(); probing = true; probeFrom = cur.Clone(); cuts.Clear(); eqOn = true; solo = 0; graph.Selected = -1;
            syncing = true; F<Slider>("ProbeFreq").Value = 0; syncing = false; F<TextBlock>("ProbeHz").Text = KHz(Tone.Lo); F<Border>("ProbeBar").Visibility = Visibility.Visible; F<Border>("LevelPanel").Visibility = Visibility.Collapsed; ShowPlayed(); ShowProbe();
        }

        Band CutNear(double f) { return cur.Bands.FirstOrDefault(b => b.Type == "PK" && b.Q == CutQ && b.G < 0 && cuts.Contains(b.F) && Math.Abs(Math.Log(b.F / f, 2)) < 1 / 6.0); }

        void MarkHarsh()
        {
            if (!probing || !tone.Playing) return; double f = tone.Freq; if (tone.Sweeping) f = Math.Max(Tone.Lo, f * Math.Pow(Tone.Hi / Tone.Lo, -Reaction / Tone.SweepSeconds));
            var near = CutNear(f); if (near != null && near.G <= -CutMost) return;
            Edit(delegate { if (near != null) near.G = Math.Max(-CutMost, near.G - CutMore); else { f = Math.Round(f / 10) * 10; cuts.Add(f); cur.Bands.Add(new Band { F = f, G = -CutFirst, Q = CutQ }); } }, true);
            Push(); ShowProbe();
        }

        void EndProbe(bool keep)
        {
            if (!probing) return; probing = false; tone.Stop(); graph.Probe = 0; F<Border>("ProbeBar").Visibility = Visibility.Collapsed; F<Border>("LevelPanel").Visibility = levelOn ? Visibility.Visible : Visibility.Collapsed; int n = cur.Bands.Count(b => b.Q == CutQ && cuts.Contains(b.F));
            if (!keep && !cur.SameSound(probeFrom)) { var o = probeFrom; Edit(delegate { cur.Bands = o.Bands; cur.Pre = o.Pre; graph.Selected = -1; }, true); Push(); }
            else if (n > 0) note = Lang.S("Đã hạ ") + n + Lang.S(" chỗ chói, chưa lưu.");
            graph.InvalidateVisual(); UpdateStatus();
        }

        static string KHz(double f) { return (f / 1000).ToString("0.0", Num.Inv) + " kHz"; }

        void ShowProbe()
        {
            if (!probing) return; bool on = tone.Playing; F<Button>("ProbeSweep").Content = on ? Lang.S("Dừng") : Lang.S("Quét"); var mark = F<Button>("ProbeMark"); mark.IsEnabled = on; mark.Opacity = on ? 1 : 0.4;
            var made = cur.Bands.Where(b => b.Q == CutQ && cuts.Contains(b.F)).ToList();
            F<TextBlock>("ProbeText").Text = tone.Failed ?? (made.Count == 0 ? Lang.S("Tạm dừng nhạc rồi bấm Quét. Chỗ nào chói hơn hẳn thì bấm nút này hoặc phím cách. Kéo thanh trên để dò kỹ.") : Lang.S("Quét lại để kiểm tra. Còn chói thì bấm tiếp tại đó, mỗi lần hạ thêm 1.5 dB."));
            var host = F<WrapPanel>("ProbeMarks"); host.Children.Clear();
            foreach (var x in made)
            {
                var b = x; var chip = new Button { Content = KHz(b.F) + "  " + Num.S(b.G) + " dB   ✕", ToolTip = Lang.S("Bỏ điểm hạ này"), FontSize = 12, Padding = new Thickness(9, 4, 9, 4), Margin = new Thickness(0, 8, 6, 0) };
                chip.Click += delegate { int i = cur.Bands.IndexOf(b); if (i >= 0) { RemoveBand(i); Push(); } ShowProbe(); }; host.Children.Add(chip);
            }
        }

        bool probeWas;
        void TickProbe(double now)
        {
            if (!probing) return; bool on = tone.Playing; if (on && (!w.IsVisible || w.WindowState == WindowState.Minimized || (!tone.Sweeping && now - probeStill > 30))) tone.Stop(); // never left sounding by itself
            double f = tone.Freq; if (on) { syncing = true; if (tone.Sweeping) F<Slider>("ProbeFreq").Value = Math.Log(f / Tone.Lo) / Math.Log(Tone.Hi / Tone.Lo); syncing = false; F<TextBlock>("ProbeHz").Text = KHz(f); }
            if (graph.Probe != (on ? f : 0)) { graph.Probe = on ? f : 0; graph.InvalidateVisual(); } if (on != probeWas || (tone.Failed != null && F<TextBlock>("ProbeText").Text != tone.Failed)) { probeWas = on; ShowProbe(); }
        }

        // Without the grid the region buttons are gone too, so listening to one region ends.
        void SetCurve(bool on) { graph.ShowCurve = on; graph.InvalidateVisual(); SaveState(); UpdateStatus(); }
        void SetGrid(bool on) { graph.ShowGrid = on; if (!on && solo != 0) { solo = 0; ShowPlayed(); } graph.InvalidateVisual(); SaveState(); UpdateStatus(); }

        // ---------- target curve ----------
        Target target;
        void ShowTarget(bool measured)
        {
            var t = measured ? target : null; var b = F<Button>("Aim"); b.IsEnabled = measured; b.SetResourceReference(Control.ForegroundProperty, t != null ? "Accent" : "Dim"); F<Button>("Match").Visibility = t != null && !comparing ? Visibility.Visible : Visibility.Collapsed;
            if (graph.Target != t) { graph.Target = t; graph.InvalidateVisual(); }
        }
        void SetTarget(Target t) { var was = target; target = t; SaveState(); UpdateStatus(); TargetPicked(was); }
        ContextMenu TargetMenu()
        {
            var m = NewMenu(F<Button>("Aim")); m.Placement = PlacementMode.Top; string rig = "";
            AddItem(m, (target == null ? "✓  " : "     ") + Lang.S("Không dùng target"), () => SetTarget(null));
            foreach (var x in Target.List)
            {
                var t = x; if (t.Rig != rig) { rig = t.Rig; var h = new TextBlock { Text = Lang.S("Đo trên ") + rig, FontSize = 11, Margin = new Thickness(0, 4, 0, 0) }; h.SetResourceReference(TextBlock.ForegroundProperty, "Dim"); m.Items.Add(new MenuItem { Header = h, IsEnabled = false, Style = (Style)w.FindResource(typeof(MenuItem)) }); }
                AddItem(m, (target == t ? "✓  " : "     ") + t.Name, () => SetTarget(t));
            }
            return m;
        }

        void CloseLook() { F<Popup>("LookPop").IsOpen = false; }

        // ---------- accent colour ----------
        // Kept in one dictionary shared by the window and its popups. Moves to a new colour in about a second.
        public static readonly Color Teal = Color.FromRgb(94, 234, 212); static readonly string[] Swatches = { "#5EEAD4", "#7DD3FC", "#A5B4FC", "#D8B4FE", "#F9A8D4", "#FCA5A5", "#FDBA74", "#FDE047", "#BEF264", "#E5E7EB" };
        readonly ResourceDictionary look = new ResourceDictionary(); Color accent = Teal, accentNow, accentCover; bool accentAuto = true, accentHas; ImageSource accentOf; Popup colourPop;

        // Stays open after a pick, so styles can be tried one after the other; a click anywhere else closes it.
        ContextMenu SpecMenu() { var m = MenuAt(LookAt, PlacementMode.Top); FillSpec(m); return m; }
        void FillSpec(ContextMenu m)
        {
            m.Items.Clear(); Action<string, Action, bool> add = (head, act, on) => { Add(m, head, delegate { act(); SpecPicked(); FillSpec(m); }, on); ((MenuItem)m.Items[m.Items.Count - 1]).StaysOpenOnClick = true; };
            for (int i = 0; i < Spectrum.Looks.Length; i++) { int k = i; add(Spectrum.Looks[i], delegate { spectrum.Look = k; }, i == spectrum.Look); } add(spectrum.Tinted ? Lang.S("Màu xanh dịu") : Lang.S("Theo màu nhấn"), delegate { spectrum.Tinted = !spectrum.Tinted; }, false);
            m.Items.Add(new MenuItem { Header = Lang.S("Kết hợp thêm"), IsEnabled = false, Style = (Style)w.FindResource(typeof(MenuItem)) }); for (int i = 0; i < Spectrum.Looks.Length; i++) { int k = i; if (k != spectrum.Look) add("+ " + Spectrum.Looks[i], delegate { spectrum.Also = spectrum.Also == k ? -1 : k; }, k == spectrum.Also); }
        }
        void SpecPicked() { SaveState(); if (!showSpec) { note = Lang.S("Đã chọn. Bật Phổ nhạc trong Giao diện để hiển thị."); UpdateStatus(); } }

        // Only the graph speaks in the full colour. In the dark the sliders, stars and ticks around it are a soft cloud white with a hint of it. A colour the user picked is used as it is.
        bool calmNow; Color Calm(Color c) { if (!accentAuto) return c; Func<double, double, byte> mix = (a, b) => (byte)Math.Round((a + (b - a) * 0.18) * 0.92); return Color.FromRgb(mix(240, c.R), mix(238, c.G), mix(233, c.B)); }

        void PaintAccent(Color c)
        {
            accentNow = c; calmNow = accentAuto; var q = Calm(c); var n = new SolidColorBrush(q); n.Freeze(); var n2 = new SolidColorBrush(Color.FromArgb(40, q.R, q.G, q.B)); n2.Freeze(); night["Accent"] = n; night["AccentSoft"] = n2; spectrum.Accent = Veiled(Lit(c)); var g = Worn(c); c = Skin.Light ? g : q; var b = new SolidColorBrush(c); b.Freeze(); var s = new SolidColorBrush(Color.FromArgb(40, c.R, c.G, c.B)); s.Freeze(); look["Accent"] = b; look["AccentSoft"] = s; var raw = accentNow; Func<byte, byte, byte> half = (x, y) => (byte)((x + y) / 2); var map = new SolidColorBrush(Skin.Light ? g : Color.FromRgb(half(q.R, raw.R), half(q.G, raw.G), half(q.B, raw.B))); map.Freeze(); look["MapInk"] = map; /* the small map of the window: between the calm frame and the full colour of the curve */ Item.StarOn.Color = c; Graph.SetAccent(Skin.Day ? g : accentNow); rim.Paint(accentNow); PaintVu(); graph.InvalidateVisual();
        }

        // The spectrum covers a large part of the picture, so over a muted one it turns pale instead of shouting in the full accent colour.
        double veil; System.Windows.Media.Imaging.BitmapSource veilOf; double veilGoal;
        Color Veiled(Color c) { Func<byte, byte, byte> mix = (a, b) => (byte)Math.Round(a + (b - a) * veil); return Skin.Day ? Color.FromRgb(mix(c.R, 104), mix(c.G, 103), mix(c.B, 97)) : Color.FromRgb(mix(c.R, 226), mix(c.G, 229), mix(c.B, 233)); }
        void TickVeil()
        {
            if (veilOf != picture) { veilOf = picture; veilGoal = picture == null ? 0 : Math.Max(0, Math.Min(0.8, 1 - 2.2 * Aurora.Vivid(picture))); }
            if (veil == veilGoal) return; veil = Math.Abs(veilGoal - veil) < 0.03 || !w.IsVisible ? veilGoal : veil + (veilGoal - veil) * 0.16; spectrum.Accent = Veiled(Lit(accentNow));
        }

        Color AccentGoal()
        {
            if (!accentAuto || !ambient || picture == null) return accent; if (accentOf != picture) { accentOf = picture; accentHas = Aurora.Accent(picture, out accentCover); } return accentHas ? accentCover : accent;
        }

        void TickAccent()
        {
            TickVeil(); var g = AccentGoal(); if (g == accentNow && calmNow == accentAuto) return; Func<byte, byte, byte> go = (a, b) => (byte)(Math.Abs(b - a) < 8 || !w.IsVisible ? b : a + (b - a) * 0.16);
            PaintAccent(Color.FromRgb(go(accentNow.R, g.R), go(accentNow.G, g.G), go(accentNow.B, g.B)));
        }

        void SetAccent(Color c, bool auto) { accent = c; accentAuto = auto; SaveState(); }

        void ColourMenu()
        {
            var p = new StackPanel { Width = 230 }; var dim = Skin.Brush("IceDim"); var auto = new CheckBox { Content = Lang.S("Theo Ambient"), IsChecked = accentAuto, Style = (Style)w.FindResource(typeof(CheckBox)), Margin = new Thickness(0, 2, 0, 10), ToolTip = Lang.S("Lấy màu nổi nhất của ảnh nền hoặc bìa. Cần bật Ambient.") };
            auto.Checked += delegate { SetAccent(accent, true); }; auto.Unchecked += delegate { SetAccent(accent, false); }; p.Children.Add(auto);
            p.Children.Add(new TextBlock { Text = Lang.S("Màu tùy chọn"), Foreground = dim, Margin = new Thickness(0, 0, 0, 6) }); var grid = new UniformGrid { Columns = 5 };
            foreach (var x in Swatches)
            {
                var c = (Color)ColorConverter.ConvertFromString(x); var b = new Border { Width = 28, Height = 28, CornerRadius = new CornerRadius(14), Background = new SolidColorBrush(c), Margin = new Thickness(0, 3, 0, 3), Cursor = Cursors.Hand };
                b.MouseLeftButtonDown += (o, e) => { auto.IsChecked = false; SetAccent(c, false); e.Handled = true; }; grid.Children.Add(b);
            }
            p.Children.Add(grid); p.Children.Add(new TextBlock { Text = Lang.S("Kéo để chọn màu"), Foreground = dim, Margin = new Thickness(0, 8, 0, 4) });
            var hue = new Slider { Minimum = 0, Maximum = 360, Value = 170, IsMoveToPointEnabled = true, Style = (Style)w.FindResource(typeof(Slider)) }; System.Windows.Automation.AutomationProperties.SetName(hue, Lang.S("Màu nhấn")); hue.ValueChanged += delegate { auto.IsChecked = false; accent = Aurora.Light(hue.Value); accentAuto = false; }; p.Children.Add(hue);
            var box = new Border { Child = p, Background = Skin.Brush("Sheet"), BorderBrush = Skin.Brush("SheetEdge"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Padding = new Thickness(14, 10, 14, 12) };
            System.Windows.Documents.TextElement.SetFontFamily(box, w.FontFamily); System.Windows.Documents.TextElement.SetFontSize(box, 13); System.Windows.Documents.TextElement.SetForeground(box, w.Foreground); box.Resources.MergedDictionaries.Add(look);
            Ice.Lay(box, 16); colourPop = new Popup { Child = box, PlacementTarget = LookAt, Placement = PlacementMode.Top, VerticalOffset = -6, AllowsTransparency = true, StaysOpen = false }; colourPop.Closed += delegate { SaveState(); }; colourPop.IsOpen = true;
        }

        // ---------- quiet listening ----------
        // Not part of any preset: added to whatever is playing.
        double quiet; Slider quietBar; TextBlock quietText;
        Preset Loud(Preset p) { return LowLevel.Add(p, quiet); }

        void MakeQuiet()
        {
            var host = F<UniformGrid>("Macros"); host.Columns = 4; quietBar = new Slider { Minimum = 0, Maximum = LowLevel.Max, SmallChange = 1, LargeChange = 2, ToolTip = Lang.S("Bù bass và một ít treble khi nghe nhỏ, áp dụng cho mọi EQ, không sửa preset. Nhấp đúp để tắt.") };
            System.Windows.Automation.AutomationProperties.SetName(quietBar, Lang.S("Nghe nhỏ")); quietText = new TextBlock { FontSize = 12 }; quietText.SetResourceReference(TextBlock.ForegroundProperty, "Dim");
            var head = new DockPanel(); DockPanel.SetDock(quietText, Dock.Right); head.Children.Add(quietText); head.Children.Add(new TextBlock { Text = Lang.S("Nghe nhỏ"), TextTrimming = TextTrimming.CharacterEllipsis });
            var p = new StackPanel { Margin = new Thickness(8, 0, 8, 0) }; p.Children.Add(head); p.Children.Add(quietBar); host.Children.Add(p);
            quietBar.ValueChanged += delegate { if (!syncing) SetQuiet(quietBar.Value); }; quietBar.MouseDoubleClick += delegate { SetQuiet(0); }; SyncQuiet();
        }

        void SetQuiet(double v) { v = Math.Round(Math.Max(0, Math.Min(LowLevel.Max, v))); if (v != quiet) { quiet = v; dirtyLive = true; UpdateStatus(); } SyncQuiet(); }
        void SyncQuiet() { bool s = syncing; syncing = true; quietBar.Value = quiet; syncing = s; quietText.Text = quiet == 0 ? Lang.S("tắt") : "-" + Num.S(quiet) + " dB"; }

        // ---------- player buttons ----------
        int mediaState; readonly PlayMark mark = new PlayMark();
        void ShowMedia(int s)
        {
            mediaState = s; F<DockPanel>("Media").Visibility = s == 0 ? Visibility.Collapsed : Visibility.Visible; mark.Playing = s == 2; F<Button>("MediaPlay").ToolTip = s == 2 ? Lang.S("Tạm dừng") : Lang.S("Phát");
            string name = Songs.Key("song", songNow) ?? Lang.S("Không rõ tên bài"); F<TextBlock>("MediaText").Text = name; F<TextBlock>("MediaText").ToolTip = name; var a = (songNow ?? "").Split('\n'); F<TextBlock>("GazeTitle").Text = s == 0 || a.Length < 4 ? "" : a[1].Trim(); F<TextBlock>("GazeBy").Text = s == 0 || a.Length < 4 ? "" : a[2].Trim(); F<Border>("GazeMedia").Visibility = s == 0 ? Visibility.Collapsed : Visibility.Visible;
        }
        // Browsers drop their player for a moment between two songs, so the row stays as it is and goes away only when no player comes back.
        const double MediaWait = 15; double mediaGone = -1; // when the player went away, -1 = it is there
        void MediaIs(int s) { if (s == 0) { if (mediaState != 0 && mediaGone < 0) mediaGone = clock.Elapsed.TotalSeconds; return; } mediaGone = -1; ShowMedia(s); }
        // Messages under the title go away by themselves. Errors stay, and so does the one about another program holding the EQ.
        string noteSeen = ""; double noteAt;
        void TickNote(double now) { if (note != noteSeen) { noteSeen = note; noteAt = now; } else if (note != "" && now > noteAt + 8 && owned && !note.StartsWith(Lang.S("LỖI"))) { note = noteSeen = ""; UpdateStatus(); } }

        // ---------- moving inside the song ----------
        double timeAt, timeLen, timeWhen, timeHold; bool timeCan, timeDrag; double timeAsked = -1; string timeNo; // timeAt was true at timeWhen; after a jump the reader is not believed until timeHold
        static string Clock(double s) { int n = (int)s; return n >= 3600 ? n / 3600 + ":" + (n / 60 % 60).ToString("00") + ":" + (n % 60).ToString("00") : n / 60 + ":" + (n % 60).ToString("00"); }
        double TimeNow(double now) { return NowPlaying.Now(timeAt, now - timeWhen, 1, mediaState == 2 && mediaGone < 0, timeLen); }

        void TimeIs(double at, double len, bool can)
        {
            double now = clock.Elapsed.TotalSeconds; if (now < timeHold && Math.Abs(len - timeLen) < 1) return; string app = songNow == null ? "" : songNow.Split('\n')[0];
            // Some players say they cannot be moved although they can, and others the other way round. So it is tried, and the position afterwards tells.
            if (timeAsked >= 0 && !NowPlaying.IsApple(app)) { bool moved = Math.Abs(at - TimeNow(now)) < 5; if (!moved && Math.Abs(len - timeLen) < 1) { timeNo = app; note = Lang.S("Trình phát này không hỗ trợ tua từ bên ngoài."); UpdateStatus(); } timeAsked = -1; }
            can = len > 1 && (can || timeNo != app); timeAt = at; timeLen = len; timeCan = can; timeWhen = now; ShowTime(now);
        }

        void ShowTime(double now)
        {
            var bar = F<Slider>("MediaBar"); F<Grid>("MediaTime").Visibility = timeLen > 1 ? Visibility.Visible : Visibility.Hidden; if (timeLen <= 1) return; // live streams have no length
            bar.IsEnabled = timeCan; bar.Opacity = timeCan ? 1 : 0.5; bar.ToolTip = timeCan ? null : Lang.S("Trình phát này không hỗ trợ tua từ bên ngoài"); double at = timeDrag ? bar.Value * timeLen : TimeNow(now); if (!timeDrag) bar.Value = at / timeLen; string s = Clock(at); if (F<TextBlock>("MediaAt").Text != s) F<TextBlock>("MediaAt").Text = s; s = Clock(timeLen); if (F<TextBlock>("MediaLen").Text != s) F<TextBlock>("MediaLen").Text = s;
        }

        void SeekTo(double part)
        {
            if (ours) { SeekOwn(Math.Max(0, Math.Min(1, part)) * timeLen); return; } if (!timeCan || mediaGone >= 0) return; double now = clock.Elapsed.TotalSeconds; timeAt = Math.Max(0, Math.Min(1, part)) * timeLen; timeWhen = now; bool apple = songNow != null && NowPlaying.IsApple(songNow.Split('\n')[0]); timeHold = now + (apple ? 3 : 2); timeAsked = apple ? -1 : timeAt; ShowTime(now); if (playing == null) return;
            playing.Seek(timeAt, delegate { w.Dispatcher.BeginInvoke((Action)delegate { timeHold = 0; if (apple) { note = Lang.S("Không thấy thanh tua của Apple Music. Hãy mở cửa sổ của nó rồi thử lại."); UpdateStatus(); } }); });
        }

        // The song moves when the mouse is let go, so pulling along the bar does not stutter.
        void WireTime()
        {
            var bar = F<Slider>("MediaBar"); Action<MouseEventArgs> to = e => { bar.Value = Math.Max(0, Math.Min(1, (e.GetPosition(bar).X - 8) / Math.Max(1, bar.ActualWidth - 16))); ShowTime(clock.Elapsed.TotalSeconds); };
            bar.PreviewMouseLeftButtonDown += (o, e) => { e.Handled = true; if (!timeCan) return; timeDrag = bar.CaptureMouse(); if (timeDrag) to(e); };
            bar.PreviewMouseMove += (o, e) => { if (timeDrag) to(e); };
            bar.PreviewMouseLeftButtonUp += (o, e) => { if (!timeDrag) return; e.Handled = true; timeDrag = false; double v = bar.Value; bar.ReleaseMouseCapture(); SeekTo(v); };
            bar.LostMouseCapture += delegate { timeDrag = false; };
        }

        void TickMedia(double now) { if (mediaState != 0 && w.IsVisible) ShowTime(now); if (mediaGone >= 0 && now > mediaGone + MediaWait) { mediaGone = -1; ShowMedia(0); } }

        void PressMedia(int what)
        {
            if (ours) { PressOwn(what); return; } if (playing == null || mediaGone >= 0) return; if (what == 0) { timeAt = TimeNow(clock.Elapsed.TotalSeconds); timeWhen = clock.Elapsed.TotalSeconds; ShowMedia(mediaState == 2 ? 1 : 2); } // at once; the reader corrects it if the player did not follow
            playing.Press(what, delegate { w.Dispatcher.BeginInvoke((Action)delegate { if (mediaGone >= 0) return; note = Lang.S("Trình phát này không hỗ trợ điều khiển từ bên ngoài."); SyncReader(); UpdateStatus(); }); });
        }

        // ---------- EQ per song ----------
        Songs songs; string songNow, songAuto, songBase; double songAt; bool songDue, songAsk;

        // The reader only asks Windows on this computer. Restarted when following songs changes, so that it tells the cover and the song again.
        void SyncReader()
        {
            if (playing != null) { playing.Stop(); playing = null; }
            if (!test) { playing = new NowPlaying(c => { if (!ours) NewCover(c); }, s => { if (!ours) NewSong(s); }, s => w.Dispatcher.BeginInvoke((Action)delegate { otherState = s; if (!ours) MediaIs(s); })); playing.Time = (a, l, c) => w.Dispatcher.BeginInvoke((Action)delegate { if (!ours) TimeIs(a, l, c); }); playing.Start(); } if (ours) TellCover();
        }

        void NewSong(string s) { w.Dispatcher.BeginInvoke((Action)delegate { SongIs(s); }); } // from the background thread
        void SongIs(string s) { if (s == songNow) return; songNow = s; sharpFor = null; sharpDue = sharp; ShowMedia(mediaState); songAt = clock.Elapsed.TotalSeconds; songDue = true; words = null; wordsFor = null; NeedWords(); if (gaze) ShowWords(); }

        void TickSong(double now)
        {
            if (!songDue || now < songAt + 1 || dialog.Visibility == Visibility.Visible || comparing || probing) return; // players often fill in the artist a moment later
            songDue = false; if (songs.On && owned) SongSwitch();
        }

        void SongSwitch()
        {
            string name = songs.Find(songNow); var p = name == null ? null : presets.FirstOrDefault(x => x.Name == name); bool mine = songAuto != null && cur.Name == songAuto;
            if (p == null)
            {
                if (!mine || Modified) return; var b = presets.FirstOrDefault(x => x.Name == songBase); if (b == null) return; Use(b); note = Lang.S("Đã về EQ trước đó"); UpdateStatus(); return;
            }
            if (cur.Name == p.Name) return;
            if (Modified && (undo.Count > 0 || saved != null)) { note = Lang.S("Bài này dùng EQ \"") + p.Name + Lang.S("\". Chưa đổi vì có chỉnh sửa chưa lưu."); UpdateStatus(); return; }
            string was = mine ? songBase : cur.Name; Use(p); songAuto = p.Name; songBase = was; note = Lang.S("EQ theo bài đang phát"); UpdateStatus();
        }

        void SongMenu()
        {
            if (songNow == null && !test && playing == null) // ask the player first; the menu comes when it has answered
            {
                songAsk = true; SyncReader(); var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) }; int n = 0;
                t.Tick += delegate { if (songNow == null && ++n < 12) return; t.Stop(); OpenSongMenu(); }; t.Start(); return;
            }
            OpenSongMenu();
        }

        void OpenSongMenu() { var m = MakeSongMenu(); m.Closed += delegate { if (songAsk) { songAsk = false; if (!songs.On && !follow) { SyncReader(); songNow = null; } } }; m.IsOpen = true; }

        static string Short(string s, int n) { return s.Length > n ? s.Substring(0, n - 1).TrimEnd() + "…" : s; }

        ContextMenu MakeSongMenu()
        {
            var m = NewMenu(F<Button>("SongEq")); string title = Songs.Key("song", songNow), song = songNow, name = cur.Name; bool can = saved != null && name != "";
            Action<string> say = h => { AddItem(m, h, delegate { }); ((MenuItem)m.Items[m.Items.Count - 1]).IsEnabled = false; };
            say(title == null ? Lang.S("Không có bài đang phát") : Lang.S("Đang phát: ") + Short(title, 60)); if (title != null && !can) say(Lang.S("Cần lưu EQ trước khi gán"));
            for (int i = 0; i < 3; i++)
            {
                string kind = Songs.Kinds[i], key = Songs.Key(kind, song), has = songs.Of(kind, song); if (key == null) continue; string what = Songs.Names[i] + (i == 0 ? Lang.S(" hiện tại") : " " + Short(key, 40));
                if (can && has != name) AddItem(m, Lang.S("Luôn dùng \"") + name + Lang.S("\" cho ") + what, delegate { songs.Set(kind, song, name); songs.On = true; SongsChanged(); note = Lang.S("Đã gán EQ này cho ") + what; UpdateStatus(); });
                if (has != null) AddItem(m, Lang.S("Bỏ \"") + has + Lang.S("\" khỏi ") + what, delegate { songs.Set(kind, song, null); SongsChanged(); });
            }
            if (songs.Rules.Count > 0)
            {
                AddItem(m, songs.On ? Lang.S("Tạm tắt EQ theo bài") : Lang.S("Bật lại EQ theo bài"), delegate { songs.On = !songs.On; SongsChanged(); songDue = songs.On; });
                AddItem(m, Lang.S("Các mục đã gán (") + songs.Rules.Count + ")", RuleMenu);
            }
            return m;
        }

        void RuleMenu()
        {
            var m = NewMenu(F<Button>("SongEq"));
            foreach (var x in Enumerable.Reverse(songs.Rules).Take(20)) { var a = x; AddItem(m, Lang.S("Bỏ  ") + Songs.Names[Array.IndexOf(Songs.Kinds, a[0])] + " " + Short(a[1], 45) + "  →  " + a[2], delegate { songs.Rules.Remove(a); SongsChanged(); }); }
            m.IsOpen = true;
        }

        void SongsChanged() { if (songs.Rules.Count == 0) songs.On = false; songs.Save(); UpdateStatus(); }

        // ---------- another headphone ----------
        int PadOf(string name, string ph) { return Pads.Of(name, ph == "Para" || (ph != "Cosmo" && phones.Names.Contains("Para") && (phones.View == "Para" || !phones.Names.Contains("Cosmo"))) ? "Para" : "Cosmo"); }
        bool Measured(string ph) { return ph == "Cosmo" || ph == "Para" || ph == Phones.None || ph == Phones.Any; }

        void PadMenu()
        {
            if (!Measured(phone)) { note = Lang.S("Chưa có số đo của ") + phone + Lang.S(", không thể chuyển. Hiện chỉ có Cosmo và Para."); UpdateStatus(); return; }
            int from = PadOf(cur.Name, phone); var m = NewMenu(F<Button>("More")); AddItem(m, Lang.S("Hiện tại: ") + Pads.Label[from], delegate { }); ((MenuItem)m.Items[0]).IsEnabled = false;
            for (int i = 0; i < Pads.Label.Length; i++) { int to = i; if (to != from) AddItem(m, Lang.S("Tạo bản cho ") + Pads.Label[to], delegate { ConvertTo(to); }); }
            m.IsOpen = true;
        }

        // Makes a new preset and leaves what is playing alone: the other headphone is not on the head yet.
        void ConvertTo(int to)
        {
            var q = Pads.Convert(cur, PadOf(cur.Name, phone), to); if (cur.Name == "") q.Name = Pads.Prefix[to] + Lang.S(" EQ moi"); string ph = Pads.Phone[to]; if (!phones.Names.Contains(ph)) phones.Names.Add(ph);
            if (AddPreset(q, ph)) { note = Lang.S("Đã tạo \"") + q.Name + "\"" + (phones.Shows(q.Name) ? "" : Lang.S(", chọn Tai nghe: ") + ph + Lang.S(" để xem")); UpdateStatus(); }
        }

        // Saves next to the others under a free name, without playing it.
        bool AddPreset(Preset q, string ph)
        {
            if (store.Exists(q.Name)) q.Name = store.FreeName(q.Name);
            try { store.Save(q); } catch (Exception e) { note = Lang.S("LỖI lưu preset: ") + e.Message; UpdateStatus(); return false; }
            if (ph != null) phones.Set(q.Name, ph); phones.Save(); presets = store.Load(new List<string>()); stamp = store.Stamp(); RefreshList(); return true;
        }

        // ---------- EQ as text ----------
        void CopyEq()
        {
            try { Clipboard.SetText(Share.Text(cur)); note = Lang.S("Đã sao chép EQ."); } catch (COMException) { note = Lang.S("Chưa sao chép được, clipboard đang bận. Hãy thử lại."); }
            UpdateStatus();
        }

        void PasteEq() { string s = null; try { if (Clipboard.ContainsText()) s = Clipboard.GetText(); } catch (COMException) { } PasteEq(s); }
        void PasteEq(string s)
        {
            Preset q; try { q = Share.Read(s); } catch (FormatException e) { note = e.Message.StartsWith(Lang.S("Không hỗ trợ")) ? e.Message : Lang.S("Nội dung sao chép không có EQ."); UpdateStatus(); return; }
            var same = presets.FirstOrDefault(p => p.SameSound(q)); if (same != null) { note = Lang.S("EQ đã có sẵn: \"") + same.Name + "\""; UpdateStatus(); return; }
            if (AddPreset(q, null)) { note = Lang.S("Đã dán thành \"") + q.Name + "\"" + (phones.Shows(q.Name) ? "" : Lang.S(", chọn Tai nghe: Tất cả để xem")); UpdateStatus(); }
        }
    }
}
