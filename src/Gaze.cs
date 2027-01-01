// Looking at the cover: full screen, the picture in the middle on its own moving colours, the song under it. The player buttons fade
// away while the mouse rests. The buttons are the ones from the main window, moved over here for the time being.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace EqGon
{
    public partial class App
    {
        bool gaze, gazeFull, gazeIdle; double gazeMoved; Point gazeAt; BitmapSource gazeOf; const double GazeWait = 3;

        void WireGaze()
        {
            WireGazeKeys(); F<Button>("GazeOn").Click += delegate { SetGaze(true); }; F<Button>("GazeOff").Click += delegate { SetGaze(false); };
            var g = F<Grid>("Gaze"); g.SizeChanged += delegate { FitGaze(); };
            g.PreviewMouseMove += (o, e) => { var p = e.GetPosition(g); if ((p - gazeAt).Length < 3) return; gazeAt = p; WakeGaze(); }; g.PreviewMouseDown += delegate { WakeGaze(); }; // WPF also reports moves when only the picture changed
            F<Button>("Look").Click += delegate { var pop = F<System.Windows.Controls.Primitives.Popup>("LookPop"); pop.PlacementTarget = LookAt; pop.IsOpen = true; };
        }

        void SetGaze(bool on)
        {
            if (on == gaze) return; if (on && (comparing || dialog.Visibility == Visibility.Visible)) return;
            if (on && picture == null) { note = Lang.S("Chưa có ảnh để ngắm. Bật Theo bài hát hoặc chọn Ảnh nền trong Giao diện."); UpdateStatus(); return; }
            if (on) { EndProbe(true); CloseSlider(); gazeFull = full; } gaze = on; if (!on) { gazeList = false; F<DockPanel>("GazeList").Visibility = Visibility.Collapsed; F<ListBox>("GazeSongs").ItemsSource = null; gazeLines = new List<Line>(); } PlaceMedia(); GazeModes();
            F<TextBlock>("MediaText").Visibility = on ? Visibility.Collapsed : Visibility.Visible; F<Grid>("Body").Visibility = on ? Visibility.Hidden : Visibility.Visible; F<Grid>("Gaze").Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            SetFull(on || gazeFull); FitEdge(); ShowVu(); gazeOf = null; ShowAmbient(false); if (on) ShowGaze(false); else { F<Border>("GazeCard").Background = null; F<Border>("GazeCard").Child = null; F<Grid>("Gaze").Cursor = null; graph.Focus(); }
            WakeGaze(); NeedWords(); ShowWords(); ShowMedia(mediaState); Animate(); if (!on && peek) { peek = false; if (!follow) { cover = small = null; Refresh(false); } } UpdateStatus();
        }

        // In the window the player is one row. Here the bar runs across the top, the times sit under its ends and larger buttons are centred below.
        void LayMedia(bool big)
        {
            var keys = F<StackPanel>("MediaKeys"); var bar = F<Slider>("MediaBar"); var at = F<TextBlock>("MediaAt"); var len = F<TextBlock>("MediaLen");
            DockPanel.SetDock(keys, big ? Dock.Bottom : Dock.Left); keys.HorizontalAlignment = big ? HorizontalAlignment.Center : HorizontalAlignment.Left; keys.LayoutTransform = big ? new ScaleTransform(1.7, 1.7) : Transform.Identity;
            var play = F<Button>("MediaPlay"); if (big) { mark.Ink = bar.Foreground = Brushes.White; } else { mark.SetResourceReference(PlayMark.InkProperty, "Accent"); bar.SetResourceReference(Control.ForegroundProperty, "Accent"); } // white only over the cover
            foreach (var n in new[] { "MediaPrev", "MediaNext" }) if (big) F<Button>(n).Foreground = new SolidColorBrush(Color.FromRgb(230, 235, 242)); else F<Button>(n).ClearValue(Control.ForegroundProperty); // in the window the style decides: soft, accent under the mouse
            play.Margin = big ? new Thickness(12, 0, 12, 0) : new Thickness(5, 0, 5, 0); F<StackPanel>("MediaInfo").Margin = big ? new Thickness(0) : new Thickness(12, 0, 0, 0); F<DockPanel>("Media").Margin = big ? new Thickness(0) : new Thickness(-6, -4, 0, 10);
            Grid.SetColumn(bar, big ? 0 : 1); Grid.SetColumnSpan(bar, big ? 3 : 1); bar.Margin = big ? new Thickness(-8, 0, -8, 0) : new Thickness(0);
            foreach (var t in new[] { at, len }) { Grid.SetRow(t, big ? 1 : 0); t.FontSize = big ? 13 : 12; if (big) t.Foreground = Skin.Night("InkSoft"); else t.SetResourceReference(TextBlock.ForegroundProperty, "Dim"); }
        }

        // The untouched picture, not the toned down one behind the graph.
        void ShowGaze(bool fade)
        {
            if (!gaze) return; if (picture == null) { SetGaze(false); return; } if (gazeOf == picture) return; gazeOf = picture;
            var b = Backdrop.Fill(Backdrop.Enlarge(Backdrop.Original(picture))); FitGaze(); Swap(F<Border>("GazeCard"), b, fade);
        }

        void FitGaze()
        {
            var g = F<Grid>("Gaze"); if (!gaze || gazeOf == null || g.ActualWidth < 1) return; double wide = g.ActualWidth * (F<ColumnDefinition>("GazeSide").Width.Value > 0 ? 0.5 : 1), k = Math.Min(wide * 0.8 / gazeOf.PixelWidth, Math.Max(120, g.ActualHeight * 0.64 - (vu ? SizeVu(wide, g.ActualHeight) : 0)) / gazeOf.PixelHeight); var c = F<Border>("GazeCard"); c.Width = gazeOf.PixelWidth * k; c.Height = gazeOf.PixelHeight * k; F<Border>("GazeMedia").Width = Math.Max(Math.Min(420, wide * 0.8), Math.Min(760, c.Width)); // as wide as the cover, within reason
        }

        void WakeGaze() { gazeMoved = clock.Elapsed.TotalSeconds; RestGaze(false); }
        void RestGaze(bool idle)
        {
            if (gazeIdle == idle) return; gazeIdle = idle; F<Grid>("Gaze").Cursor = idle ? Cursors.None : null;
            foreach (var n in new[] { "GazeMedia", "GazeKeys", "GazeOff", "GazeTools" }) ((UIElement)w.FindName(n)).BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(idle ? 0 : 1, TimeSpan.FromSeconds(idle ? 0.8 : 0.15)));
        }
        void TickGaze(double now) { if (gaze && F<TextBlock>("GazeNote").Text != note) F<TextBlock>("GazeNote").Text = note; if (gaze && dialog.Visibility != Visibility.Visible && !gazeIdle && !timeDrag && now > gazeMoved + GazeWait) RestGaze(true); }

        // ---------- the song itself and the list, without leaving the cover ----------
        readonly HeartMark gazeHeart = new HeartMark { Ink = Brushes.White }; bool gazeList; string gazeFrom = "queue"; List<Line> gazeLines = new List<Line>(); Track gazeSeen;

        void WireGazeKeys()
        {
            F<Button>("GazeLike").Content = gazeHeart; F<Button>("GazeLike").Click += delegate { LikeNow(); }; F<Button>("GazeAdd").Click += delegate { var t = NowTrack; if (t != null) PickList(new List<Track> { t }); };
            F<Button>("GazeShuffle").Click += delegate { SetShuffle(!shuffle); }; F<Button>("GazeRepeat").Click += delegate { NextRepeat(); }; F<Button>("GazeQueue").Click += delegate { ShowGazeList(!gazeList); }; F<Button>("GazeFrom").Click += delegate { GazeMenu(); };
            var list = F<ListBox>("GazeSongs"); list.MouseLeftButtonUp += (o, e) => { var l = Under<Line>(e.OriginalSource); if (l != null && !Pressed(e.OriginalSource)) GazePlay(l); };
            list.AddHandler(System.Windows.Controls.Primitives.ButtonBase.ClickEvent, new RoutedEventHandler((o, e) => { var b = e.OriginalSource as Button; var l = b == null ? null : b.DataContext as Line; if (l == null) return; e.Handled = true; if ((string)b.Tag == "like") Like(l.T); else PickList(new List<Track> { l.T }); }));
        }

        // The list takes the half where the words are; closing it brings them back.
        void ShowGazeList(bool on)
        {
            gazeList = on && gaze; if (gazeList) gazeFrom = "queue"; F<DockPanel>("GazeList").Visibility = gazeList ? Visibility.Visible : Visibility.Collapsed; ShowWords(); gazeSeen = null; GazeModes();
        }

        ContextMenu GazeMenu()
        {
            var m = MenuAt(F<Button>("GazeFrom"), System.Windows.Controls.Primitives.PlacementMode.Bottom); foreach (var k in new[] { "queue", "likes", "often", "fresh", "songs" }.Concat(lib.Lists().Take(20).Select(n => "list:" + n))) { string v = k; Add(m, GazeName(v), delegate { gazeFrom = v; gazeSeen = null; GazeModes(); }, v == gazeFrom); }
            if (!test) m.IsOpen = true; return m;
        }
        static string GazeName(string v) { var p = Places.FirstOrDefault(x => x[0] == v); return p != null ? p[1] : v.Substring(5); }

        void GazePlay(Line l) { if (gazeFrom == "queue") player.Play(l.T); else PlayFrom(gazeLines.Select(x => x.T).ToList(), gazeLines.IndexOf(l)); }

        // Called whenever the song, the queue or a like changes.
        void GazeModes()
        {
            if (!gaze) return; var t = NowTrack; F<StackPanel>("GazeKeys").Visibility = t == null ? Visibility.Collapsed : Visibility.Visible; if (t == null && gazeList) { ShowGazeList(false); return; }
            bool like = t != null && Liked(t); gazeHeart.Liked = like; Action<string, bool, string> set = (n, on, tip) => { var b = F<Button>(n); b.Opacity = on ? 1 : 0.55; b.ToolTip = tip; };
            set("GazeLike", like, like ? Lang.S("Bỏ yêu thích") : Lang.S("Yêu thích")); set("GazeShuffle", shuffle, MixTip()); set("GazeRepeat", repeat > 0, RepeatTip()); set("GazeQueue", gazeList, gazeList ? Lang.S("Ẩn danh sách bài") : Lang.S("Danh sách bài")); F<TextBlock>("GazeOne").Visibility = repeat == 2 ? Visibility.Visible : Visibility.Collapsed;
            if (!gazeList) return; var l = SongsOf(gazeFrom); if (!Plain(gazeFrom)) l = Merge(l); var list = F<ListBox>("GazeSongs");
            if (l.Count != gazeLines.Count || !l.SequenceEqual(gazeLines.Select(x => x.T)))
            {
                gazeLines = l.Select(x => new Line { T = x, From = thumbs, Name = x.Title, Sub = x.Artist == "" ? Lang.S("Không rõ ca sĩ") : x.Artist, Time = Clock(x.Length) }).ToList(); list.ItemsSource = gazeLines;
                F<TextBlock>("GazeCount").Text = l.Count == 0 ? "" : l.Count + Lang.S(" bài, ") + Library.Span(l.Sum(x => x.Length)); F<TextBlock>("GazeEmpty").Visibility = l.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            }
            F<Button>("GazeFrom").Content = GazeName(gazeFrom) + "  ▾"; Line now = null; foreach (var x in gazeLines) { x.On = t != null && (gazeFrom == "queue" ? x.T == t : x.T.Id == t.Id); x.Liked = Liked(x.T); if (x.On && now == null) now = x; }
            if (t == gazeSeen) return; gazeSeen = t; if (now == null) return; list.UpdateLayout(); list.ScrollIntoView(now); list.UpdateLayout(); var row = list.ItemContainerGenerator.ContainerFromItem(now) as FrameworkElement; var sc = Scroll(list); if (row != null && sc != null) sc.ScrollToVerticalOffset(Math.Max(0, sc.VerticalOffset + row.TranslatePoint(new Point(), sc).Y - sc.ViewportHeight * 0.35)); // the song playing a little above the middle
        }
    }
}