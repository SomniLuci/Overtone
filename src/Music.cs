// The "Nhạc" side of the window: library, playlists, queue, and the app's own player joined to the player row, cover view, lyrics and per-song EQ.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace EqGon
{
    // One row of the list, or one card in a row of cards.
    public class Line : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged; void Tell(string n) { var h = PropertyChanged; if (h != null) h(this, new PropertyChangedEventArgs(n)); }
        public Track T; public string Go; public Thumbs From; public Line[] Cards { get; set; } public List<Track> Songs; // Go: the view it opens
        public string Lead { get; set; } public string Name { get; set; } public string Sub { get; set; } public string Album { get; set; } public string Info { get; set; } public string Time { get; set; } public double Size { get; set; } public double Wide { get { return Size + 18; } } public Geometry Icon { get; set; } public bool Linked; public TextBlock Who { get { return Links.Who(this); } } public TextBlock Where { get { return Links.Where(this); } } public Track Face; public string Grade { get { return T == null ? "" : T.Grade; } } // Face: whose cover stands for the whole album
        bool on, liked; public string Tip { get; set; } public string Act { get; set; } public bool On { get { return on; } set { if (on != value) { on = value; Tell("On"); } } } public bool Liked { get { return liked; } set { if (liked != value) { liked = value; Tell("Liked"); Tell("Heart"); } } } public string Heart { get { return liked ? "♥" : "♡"; } }
        public BitmapSource Art { get { return T == null || From == null || Lead != null ? null : From.Get(Face ?? T, delegate { Tell("Art"); }); } } // asked for only when the row comes into view
    }
    public class NavItem { public string Key { get; set; } public string Name { get; set; } public Geometry Icon { get; set; } }
    class LineLook : DataTemplateSelector { public DataTemplate Song, Card, Place; public override DataTemplate SelectTemplate(object o, DependencyObject c) { var l = (Line)o; return l.Cards != null ? Card : l.Go != null ? Place : Song; } }
    class LineStyle : StyleSelector { public Style Plain, Bare; public override Style SelectStyle(object o, DependencyObject c) { return ((Line)o).Cards != null ? Bare : Plain; } }

    // Tells Windows what is playing, so that media keys, headphone buttons and the volume flyout work.
    class MediaKeys
    {
        readonly Windows.Media.Playback.MediaPlayer p; readonly Windows.Media.SystemMediaTransportControls s; double told = -10;
        public MediaKeys(Action<int> press, Action<double> seek) // press: -1, 0, 1 as in PressMedia, 2 play, 3 pause
        {
            p = new Windows.Media.Playback.MediaPlayer(); p.CommandManager.IsEnabled = false; s = p.SystemMediaTransportControls; s.IsPlayEnabled = s.IsPauseEnabled = s.IsNextEnabled = s.IsPreviousEnabled = s.IsStopEnabled = true;
            s.ButtonPressed += (o, e) => { var b = e.Button; press(b == Windows.Media.SystemMediaTransportControlsButton.Next ? 1 : b == Windows.Media.SystemMediaTransportControlsButton.Previous ? -1 : b == Windows.Media.SystemMediaTransportControlsButton.Play ? 2 : 3); }; s.PlaybackPositionChangeRequested += (o, e) => seek(e.RequestedPlaybackPosition.TotalSeconds);
        }
        public void Song(Track t, byte[] cover)
        {
            s.IsEnabled = true; var d = s.DisplayUpdater; d.ClearAll(); d.Type = Windows.Media.MediaPlaybackType.Music; d.MusicProperties.Title = t.Title; d.MusicProperties.Artist = t.Artist; d.MusicProperties.AlbumTitle = t.Album; told = -10;
            if (cover != null) { var m = new Windows.Storage.Streams.InMemoryRandomAccessStream(); var w = new Windows.Storage.Streams.DataWriter(m.GetOutputStreamAt(0)); w.WriteBytes(cover); var o = w.StoreAsync(); for (int i = 0; i < 100 && o.Status == Windows.Foundation.AsyncStatus.Started; i++) Thread.Sleep(5); d.Thumbnail = Windows.Storage.Streams.RandomAccessStreamReference.CreateFromStream(m); } d.Update();
        }
        public void State(bool plays, double at, double len) { s.PlaybackStatus = plays ? Windows.Media.MediaPlaybackStatus.Playing : Windows.Media.MediaPlaybackStatus.Paused; Time(at, len, true); }
        public void Time(double at, double len, bool now) { if (!now && Math.Abs(at - told) < 5) return; told = at; s.UpdateTimelineProperties(new Windows.Media.SystemMediaTransportControlsTimelineProperties { StartTime = TimeSpan.Zero, MinSeekTime = TimeSpan.Zero, EndTime = TimeSpan.FromSeconds(len), MaxSeekTime = TimeSpan.FromSeconds(len), Position = TimeSpan.FromSeconds(at) }); }
        public void Off() { s.IsEnabled = false; }
    }

    static class PickFolder
    {
        // Made by its id: WPF has its own class for it, and .NET allows only one per program.
        [ComImport, Guid("42f85136-db7e-439c-85f1-e4075d135fc8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDlg { [PreserveSig] int Show(IntPtr w); void a1(); void a2(); void a3(); void a4(); void a5(); void SetOptions(uint o); void GetOptions(out uint o); void a8(); void a9(); void b0(); void b1(); void b2(); void b3(); void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string t); void b5(); void b6(); void GetResult(out IItem i); }
        [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IItem { void a0(); void a1(); void GetDisplayName(uint kind, [MarshalAs(UnmanagedType.LPWStr)] out string s); }
        public static string Ask(Window w) { var d = (IDlg)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("DC1C5A9C-E88A-4dde-A5A1-60F82A20AEF7"))); uint o; d.GetOptions(out o); d.SetOptions(o | 0x20 | 0x40); d.SetTitle(Lang.S("Chọn thư mục nhạc")); if (d.Show(new System.Windows.Interop.WindowInteropHelper(w).Handle) != 0) return null; IItem i; d.GetResult(out i); string s; i.GetDisplayName(0x80058000, out s); return s; }
    }

    partial class App
    {
        Library lib; Thumbs thumbs; Player player; MediaKeys keys; bool music; volatile bool ours; int otherState; // ours: the player row shows this app's own player. otherState: what the other players last reported
        readonly List<Track> queue = new List<Track>(); List<Track> plain = new List<Track>(); int queueAt = -1, repeat, fails; bool shuffle; double resumeAt, volumeAt = 1; // queue is locked: the player's thread asks it for the next song. repeat: 0 no, 1 all, 2 one
        string view = "songs", sortBy = ""; bool sortDown, scanning, fillDue; double scanned = -1e9, musicKept, sleepAt = -1, fillAt; bool sleepSong; Track counted; readonly Stack<KeyValuePair<string, double>> back = new Stack<KeyValuePair<string, double>>(); List<Line> lines = new List<Line>(); ListBox songList; int perRow; Point dragAt; bool dragCan;
        string MusicState { get { return Path.Combine(data, "nhac-dang-phat.txt"); } }

        static readonly string[][] Places = {
            new[] { "songs", Lang.S("Bài hát"), "M5.5,12.5 L5.5,3 L13.5,1.5 L13.5,11 M5.5,12.5 A2,2 0 1 1 5.49,12.4 M13.5,11 A2,2 0 1 1 13.49,10.9" }, new[] { "albums", "Album", "M8,1.5 A6.5,6.5 0 1 1 7.99,1.5 M8,6 A2,2 0 1 1 7.99,6" }, new[] { "artists", Lang.S("Ca sĩ"), "M8,1.5 A3,3 0 1 1 7.99,1.5 M2,14.5 C2,8.5 14,8.5 14,14.5" }, new[] { "folders", Lang.S("Thư mục"), "M1.5,3 L6,3 L7.5,5 L14.5,5 L14.5,13 L1.5,13 Z" },
            new[] { "likes", Lang.S("Yêu thích"), "M9.9,12.1 C12.5,10 14.3,8 14.3,5.6 C14.3,3.6 12.9,2.2 11.1,2.2 C9.6,2.2 8.4,3.2 8,4.8 C7.6,3.2 6.4,2.2 4.9,2.2 C3.1,2.2 1.7,3.6 1.7,5.6 C1.7,8.7 4.6,11.3 8,13.8" }, new[] { "often", Lang.S("Nghe nhiều"), "M2.5,14 L2.5,9 M8,14 L8,2 M13.5,14 L13.5,6" }, new[] { "fresh", Lang.S("Mới thêm"), "M8,1.5 A6.5,6.5 0 1 1 7.99,1.5 M8,4.5 L8,8.3 L10.8,10" }, new[] { "hires", "Hi-Res", "M1.5,7.5 L1.5,8.5 M4.1,5.5 L4.1,10.5 M6.7,2 L6.7,14 M9.3,4.5 L9.3,11.5 M11.9,6.5 L11.9,9.5 M14.5,7.5 L14.5,8.5" }, new[] { "moods", Lang.S("Tâm trạng"), "M8,1.5 A6.5,6.5 0 1 1 7.99,1.5 M4.8,9.3 C5.6,12.3 10.4,12.3 11.2,9.3 M5.7,5.8 L5.7,6.6 M10.3,5.8 L10.3,6.6" }, new[] { "dupes", Lang.S("Bài trùng"), "M1.5,5 L10.5,5 L10.5,14 L1.5,14 Z M5,5 L5,1.5 L14.5,1.5 L14.5,10.5 L10.5,10.5" }, new[] { "queue", Lang.S("Hàng chờ"), "M1.5,3 L14.5,3 M1.5,7.5 L14.5,7.5 M1.5,12 L8,12 M11,10 L14.5,12 L11,14 Z" } };

        void WireMusic()
        {
            lib = new Library(data); thumbs = new Thumbs(Path.Combine(data, "Bia"), a => w.Dispatcher.BeginInvoke(a)); songList = F<ListBox>("Songs"); player = new Player(test); if (test) Loopback.Barred = true; TellPlan(); spectrum.Own = b => ours && player.Playing ? player.Tap(b) : 0; // -1: mine, but nothing is sounding yet
            F<Button>("MusicStraight").Click += delegate { SetStraight(!player.Direct); };
            player.Next = NextOf; player.Started = t => w.Dispatcher.BeginInvoke((Action)delegate { SongStarted(t); }); player.Ended = () => w.Dispatcher.BeginInvoke((Action)QueueEnded); player.Failed = (t, why, file) => w.Dispatcher.BeginInvoke((Action)delegate { PlayFailed(t, why, file); });
            songList.ItemTemplateSelector = new LineLook { Song = (DataTemplate)w.FindResource("SongRow"), Card = (DataTemplate)w.FindResource("CardRow"), Place = (DataTemplate)w.FindResource("PlaceRow") }; songList.ItemContainerStyleSelector = new LineStyle { Plain = (Style)w.FindResource(typeof(ListBoxItem)), Bare = (Style)w.FindResource("BareRow") };
            F<ListBox>("NavMain").ItemsSource = Places.Select(p => new NavItem { Key = p[0], Name = p[1], Icon = Geometry.Parse(p[2]) }).ToList(); foreach (var n in new[] { "NavMain", "NavLists" }) { var nav = F<ListBox>(n); nav.SelectionChanged += delegate { var i = nav.SelectedItem as NavItem; if (i != null && !syncing) { back.Clear(); F<TextBox>("SongSearch").Text = ""; Show(i.Key, 0); } }; nav.AllowDrop = true; nav.Drop += (o, e) => { var i = Under<NavItem>(e.OriginalSource); var l = e.Data.GetData("KensiSongs") as List<Track>; if (l != null && i != null) { AddTo(i.Key, l); e.Handled = true; } }; }
            F<ListBox>("NavLists").MouseRightButtonUp += (o, e) => { var i = Under<NavItem>(e.OriginalSource); if (i != null) ListMenu(i.Key.Substring(5)); };
            F<RadioButton>("ToEq").Checked += delegate { if (!syncing) SetMusic(false); }; F<RadioButton>("ToMusic").Checked += delegate { if (!syncing) SetMusic(true); }; F<Button>("MusicIcon").Click += delegate { SetMusic(true); };
            var find = F<TextBox>("SongSearch"); find.TextChanged += delegate { F<TextBlock>("SongSearchHint").Visibility = find.Text == "" ? Visibility.Visible : Visibility.Collapsed; fillDue = true; fillAt = clock.Elapsed.TotalSeconds + 0.15; };
            F<Button>("SongBack").Click += delegate { GoBack(); }; F<Button>("SongPlay").Click += delegate { var l = Shown0(); if (l.Count > 0) PlayHere(l, shuffle ? dice.Next(l.Count) : 0, view); }; F<Button>("SongMix").Click += delegate { var l = Shown0(); if (l.Count > 0) { SetShuffle(true); PlayHere(l, dice.Next(l.Count), view); } }; F<Button>("SongClean").Click += delegate { AskClean(); }; F<Button>("SongMore").Click += delegate { MoreMenu(); };
            F<Button>("NewList").Click += delegate { AskList(null); }; F<Button>("FirstList").Click += delegate { AskList(null); }; F<Button>("FirstList").Drop += (o, e) => { var l = e.Data.GetData("KensiSongs") as List<Track>; if (l != null) { AskList(l); e.Handled = true; } }; F<Button>("Roots").Click += delegate { RootMenu(); }; F<Button>("FirstFolder").Click += delegate { AddRoot(null); }; F<Button>("FirstFound").Click += delegate { foreach (var d in Likely()) AddRoot(d); }; F<Button>("MusicLook").Click += delegate { var pop = F<Popup>("LookPop"); pop.PlacementTarget = LookAt; pop.IsOpen = true; };
            foreach (var h in new[] { "name", "artist", "album", "kind", "time" }) { string by = h; F<Button>("By_" + h).Click += delegate { if (sortBy == by && sortDown) { sortBy = ""; sortDown = false; } else if (sortBy == by) sortDown = true; else { sortBy = by; sortDown = false; } KeepSort(); Fill(0); }; }
            F<Button>("Shuffle").Click += delegate { SetShuffle(!shuffle); }; foreach (var n in new[] { "Shuffle", "GazeShuffle" }) { var mix = F<Button>(n); mix.MouseRightButtonUp += (o, e) => { e.Handled = true; MixMenu(mix); }; } F<Button>("Repeat").Click += delegate { NextRepeat(); }; F<Button>("LikeNow").Click += delegate { LikeNow(); }; F<Button>("LikeNow").Content = heart; F<Button>("AddNow").Click += delegate { var t = NowTrack; if (t != null) PickList(new List<Track> { t }); }; F<Button>("MusicGaze").Click += delegate { LookAtCover(); }; F<Border>("NowBox").MouseLeftButtonUp += delegate { SetBig(true); }; WireBig(); F<Button>("MusicEq").Click += delegate { EqMenu(); };
            var vol = F<Slider>("Volume"); vol.ValueChanged += delegate { if (!syncing) SetVolume(vol.Value); }; vol.PreviewMouseWheel += (o, e) => { SetVolume(volumeAt + (e.Delta > 0 ? 0.04 : -0.04)); e.Handled = true; }; vol.LostMouseCapture += delegate { KeepMusic(); };
            var size = F<Slider>("CardSize"); size.ValueChanged += delegate { if (!syncing) SetCards(size.Value); }; size.LostMouseCapture += delegate { KeepMusic(); }; songList.PreviewMouseWheel += (o, e) => { if (Keyboard.Modifiers != ModifierKeys.Control || !Cards(view)) return; e.Handled = true; StepCards(e.Delta > 0 ? -1 : 1); };
            songList.MouseDoubleClick += (o, e) => { var l = Under<Line>(e.OriginalSource); if (e.ChangedButton == MouseButton.Left && l != null && !Pressed(e.OriginalSource)) Open(l); }; songList.MouseRightButtonUp += (o, e) => { var l = Under<Line>(e.OriginalSource); if (l != null) SongRowMenu(l); }; songList.AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler(RowButton)); songList.AddHandler(System.Windows.Documents.Hyperlink.ClickEvent, new RoutedEventHandler(RowLink)); F<Button>("SongSort").Click += delegate { SortMenu(); }; songList.SizeChanged += delegate { if (Cards(view) && PerRow() != perRow) Fill(Offset()); };
            songList.PreviewMouseLeftButtonDown += (o, e) => { dragAt = e.GetPosition(songList); dragCan = Under<Line>(e.OriginalSource) != null && !Pressed(e.OriginalSource); }; songList.PreviewMouseMove += (o, e) => { if (dragCan && e.LeftButton == MouseButtonState.Pressed && (e.GetPosition(songList) - dragAt).Length > 8) { dragCan = false; var l = Chosen(); if (l.Count > 0) DragDrop.DoDragDrop(songList, new DataObject("KensiSongs", l), DragDropEffects.Copy | DragDropEffects.Move); } }; songList.AllowDrop = true; songList.Drop += DropRows;
            ReadMoods(); LoadMusic(); ShowModes(); ShowLists(); PlaceMedia();
        }

        static T Under<T>(object o) where T : class { var d = o as DependencyObject; while (d != null) { var f = d as FrameworkElement; if (f != null && f.DataContext is T) return (T)(object)f.DataContext; d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d); } return null; }
        static bool Pressed(object o) { var d = o as DependencyObject; while (d != null && !(d is ListBoxItem)) { if (d is ButtonBase || d is System.Windows.Documents.Hyperlink) return true; d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d); } return false; }

        // ---------- which side of the window ----------
        Button LookAt { get { return F<Button>(music ? "MusicLook" : "Look"); } }
        void SetMusic(bool on)
        {
            Leave(); if (on && (comparing || dialog.Visibility == Visibility.Visible)) on = music; if (on != music) { if (on) EndProbe(true); CloseSlider(); music = on; KeepMusic(); }
            syncing = true; F<RadioButton>("ToMusic").IsChecked = music; F<RadioButton>("ToEq").IsChecked = !music; syncing = false; SetPanels(listOn, bandOn, levelOn); PlaceMedia(); Animate();
            if (music) { Show(view, 0); if (lib.Roots.Count > 0 && clock.Elapsed.TotalSeconds > scanned + 600) ScanAgain(); } else graph.Focus(); Arrive();
        }
        void ShowSide() // after SetPanels, which knows only the EQ side
        {
            F<Grid>("Music").Visibility = music ? Visibility.Visible : Visibility.Collapsed; F<DockPanel>("Centre").Visibility = music ? Visibility.Collapsed : Visibility.Visible; F<Border>("ModeSwitch").Visibility = music || listOn ? Visibility.Visible : Visibility.Collapsed; F<Button>("MusicIcon").Visibility = listOn ? Visibility.Collapsed : Visibility.Visible;
            if (music) { foreach (var n in new[] { "ListPanel", "BandPanel", "LevelPanel" }) F<Border>(n).Visibility = Visibility.Collapsed; w.MinWidth = 980; }
        }
        // The player row is one and the same everywhere; it moves to where it is seen.
        void PlaceMedia()
        {
            var m = F<DockPanel>("Media"); var home = F<StackPanel>("MediaHome"); var bar = F<Border>("MusicMedia"); var there = F<Border>("GazeMedia"); home.Children.Remove(m); if (bar.Child == m) bar.Child = null; if (there.Child == m) there.Child = null;
            if (gaze) there.Child = m; else if (music) bar.Child = m; else home.Children.Insert(0, m); LayMedia(gaze); if (!gaze && music) m.Margin = new Thickness(0);
        }

        // ---------- views ----------
        static bool Cards(string v) { return v == "albums" || v.StartsWith("artist:"); }
        double Offset() { var s = Scroll(songList); return s == null ? 0 : s.VerticalOffset; }
        static ScrollViewer Scroll(DependencyObject d) { for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++) { var c = VisualTreeHelper.GetChild(d, i); var s = c as ScrollViewer ?? Scroll(c); if (s != null) return s; } return null; }
        void Go(string v) { back.Push(new KeyValuePair<string, double>(view, Offset())); F<TextBox>("SongSearch").Text = ""; Show(v, 0); }
        // The side buttons of the mouse go through the places seen, as in Explorer: both halves of the window, every page, at the spot it was scrolled to.
        class Stop { public bool Music; public string View; public double At; public KeyValuePair<string, double>[] Up; }
        readonly List<Stop> trail = new List<Stop>(); int trailAt = -1; bool travelling;
        Stop Here() { return new Stop { Music = music, View = view, At = Offset(), Up = back.Reverse().ToArray() }; }
        void Leave() { if (travelling || !w.IsLoaded) return; if (trailAt < 0) { trail.Add(Here()); trailAt = 0; } else if (trail[trailAt].Music == music && (!music || trail[trailAt].View == view)) trail[trailAt].At = Offset(); }
        void Arrive()
        {
            if (travelling || trailAt < 0) return; var h = trail[trailAt]; if (h.Music == music && (!music || h.View == view)) return;
            trail.RemoveRange(trailAt + 1, trail.Count - trailAt - 1); trail.Add(Here()); if (trail.Count > 100) trail.RemoveAt(0); trailAt = trail.Count - 1;
        }
        void Travel(int by)
        {
            if (dialog.Visibility == Visibility.Visible || comparing || probing) return; if (by < 0 && gaze) { SetGaze(false); return; } if (gaze) return; if (F<Grid>("Bank").Visibility == Visibility.Visible) { if (by < 0) CloseBank(); return; }
            Leave(); int to = trailAt + by; while (to >= 0 && to < trail.Count && trail[to].View.StartsWith("list:") && trail[to].Music && !lib.HasList(trail[to].View.Substring(5))) to += by; if (to < 0 || to >= trail.Count) return;
            var s = trail[to]; travelling = true;
            try
            {
                trailAt = to; if (s.Music) { back.Clear(); foreach (var u in s.Up) back.Push(u); F<TextBox>("SongSearch").Text = ""; view = s.View; }
                if (s.Music != music) SetMusic(s.Music); if (s.Music) Show(s.View, s.At);
            }
            finally { travelling = false; }
        }
        bool TravelKey(KeyEventArgs e)
        {
            var k = e.Key == Key.System ? e.SystemKey : e.Key; bool alt = e.Key == Key.System; if (k == Key.BrowserBack || (alt && k == Key.Left)) Travel(-1); else if (k == Key.BrowserForward || (alt && k == Key.Right)) Travel(1); else return false; return true;
        }
        void GoBack() { if (back.Count == 0) return; if (trailAt > 0 && trail[trailAt - 1].Music && trail[trailAt - 1].View == back.Peek().Key) { Travel(-1); return; } var b = back.Pop(); F<TextBox>("SongSearch").Text = ""; Show(b.Key, b.Value); }

        void Show(string v, double offset)
        {
            Leave(); if (v != view) TakeSort(v); view = v; bool s = syncing; syncing = true; foreach (var n in new[] { "NavMain", "NavLists" }) { var nav = F<ListBox>(n); string top = v.StartsWith("same:") ? "dupes" : v.StartsWith("genre:") ? "moods" : v; int i = v.IndexOf(':'); if (i > 0 && !v.StartsWith("list:") && top == v) top = v.Substring(0, i) + "s"; nav.SelectedItem = nav.Items.Cast<NavItem>().FirstOrDefault(x => x.Key == top); } syncing = s; if (v.StartsWith("mood")) HearMoods(); Fill(offset); if (music) Arrive();
        }

        static string ArtistOf(Track t) { string a = Library.Fold(t.AlbumArtist).StartsWith("various") || t.AlbumArtist == "" ? t.Artist : t.AlbumArtist; return a == "" ? Lang.S("Không rõ ca sĩ") : a; }
        static string RawAlbum(Track t) { return Library.Fold(t.Album) + "|" + Library.Fold(t.AlbumArtist != "" ? t.AlbumArtist : t.Folder); }
        static IEnumerable<Track> InOrder(IEnumerable<Track> l) { return l.OrderBy(t => t.Disc).ThenBy(t => t.No == 0 ? 9999 : t.No).ThenBy(t => t.Path, StringComparer.OrdinalIgnoreCase); }
        static int Same(string a, string b) { return string.Compare(a, b, StringComparison.CurrentCultureIgnoreCase); }

        // The songs of a view, before searching and sorting by a column.
        List<Track> SongsOf(string v)
        {
            if (v == "queue") lock (queue) return queue.ToList(); if (v == "dupes") return Doubles(); if (v == "gone") return lib.Gone.ToList(); if (v.StartsWith("same:")) { var one = lib.Find(v.Substring(5)); return one == null ? new List<Track>() : CopiesOf(one).ToList(); } if (v == "likes") return lib.All.Where(t => lib.Likes.Contains(t.Id)).ToList(); if (v == "fresh") return lib.All.OrderByDescending(t => t.Added).ThenBy(t => t.Path).Take(300).ToList(); int n; if (v == "often") return lib.All.Where(t => lib.Plays.TryGetValue(t.Id, out n) && n > 0).OrderByDescending(t => lib.Plays[t.Id]).Take(200).ToList();
            if (v.StartsWith("list:")) return lib.ListIds(v.Substring(5)).Select(lib.Get).Where(t => t != null).ToList(); if (v.StartsWith("album:")) return InOrder(lib.All.Where(t => "album:" + AlbumKey(t) == v)).ToList(); if (v.StartsWith("artist:")) return lib.All.Where(t => IsBy(t, v.Substring(7))).OrderBy(t => t.Year).ThenBy(t => t.Album).ThenBy(t => t.Disc).ThenBy(t => t.No).ToList();
            if (v.StartsWith("folder:")) { string f = v.Substring(7); return lib.All.Where(t => Library.Under(t.Path, f)).OrderBy(t => t.Folder, StringComparer.CurrentCultureIgnoreCase).ThenBy(t => t.Disc).ThenBy(t => t.No == 0 ? 9999 : t.No).ThenBy(t => t.Path, StringComparer.CurrentCultureIgnoreCase).ThenBy(t => t.Start).ToList(); }
            return (IsPool(v) ? InMood(v) : lib.All).Where(t => v != "hires" || t.HiRes).OrderBy(ArtistOf, StringComparer.CurrentCultureIgnoreCase).ThenBy(t => t.Album, StringComparer.CurrentCultureIgnoreCase).ThenBy(t => t.Disc).ThenBy(t => t.No).ThenBy(t => t.Title, StringComparer.CurrentCultureIgnoreCase).ToList();
        }
        List<Track> Shown0() { return lines.SelectMany(l => l.Cards != null ? l.Cards.SelectMany(c => c.Songs) : l.Songs != null ? (IEnumerable<Track>)l.Songs : new[] { l.T }).ToList(); } // everything on screen, in that order

        double cardWide = 220; // the least a cover takes, picture and gap
        int PerRow() { return Math.Max(2, (int)((songList.ActualWidth - 12) / cardWide)); }
        void SetCards(double wide)
        {
            cardWide = Math.Max(130, Math.Min(400, wide)); if (!Cards(view) || PerRow() == perRow) return; var sc = Scroll(songList); double part = sc == null || sc.ExtentHeight < 1 ? 0 : sc.VerticalOffset / sc.ExtentHeight; Fill(0); sc = Scroll(songList); if (sc != null) { songList.UpdateLayout(); sc.ScrollToVerticalOffset(part * sc.ExtentHeight); }
        }
        // One cover more or fewer in a row.
        void StepCards(int by) { int n = Math.Max(2, Math.Min((int)((songList.ActualWidth - 12) / 130), PerRow() + by)); SetCards(Math.Floor((songList.ActualWidth - 12) / n)); bool s = syncing; syncing = true; F<Slider>("CardSize").Value = cardWide; syncing = s; KeepMusic(); }
        Line LineOf(Track t, string lead) { int n = !Plain(view) && (merging || view == "dupes") && !view.StartsWith("folder") ? CopiesOf(t).Count : 1; return new Line { T = t, Linked = view != "gone", From = thumbs, Lead = lead, Name = t.Title, Sub = (t.Artist == "" ? Lang.S("Không rõ ca sĩ") : t.Artist) + (n > 1 ? " (" + n + Lang.S(" bản)") : ""), Act = view == "dupes" ? Lang.S("Xem bản") : view == "gone" ? Lang.S("Khôi phục") : null, Album = t.Album, Info = t.Quality, Time = Clock(t.Length), Liked = Liked(t) }; }
        Line PlaceOf(string go, string name, List<Track> l, string sub) { var face = l.Where(t => t.Pic != "" || t.Art != "").GroupBy(Thumbs.Key).OrderByDescending(g => g.Count()).FirstOrDefault(); return new Line { Go = go, T = l.FirstOrDefault(), Face = face == null ? null : face.First(), From = thumbs, Songs = l, Name = name, Sub = sub }; }

        void Fill(double offset)
        {
            fillDue = false; if (!music) return; string q = Library.Fold(F<TextBox>("SongSearch").Text.Trim()); var words = q.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries); Func<string, bool> has = s => { if (words.Length == 0) return true; string f = Library.Fold(s); return words.All(x => f.Contains(x)); };
            string head = "", sub = ""; bool cards = Cards(view), columns = !cards && view != "artists" && view != "folders" && view != "moods"; var made = new List<Line>(); BitmapSource art = null; Track artOf = null;
            if (view == "artists")
            {
                var g = lib.All.GroupBy(ArtistOf, StringComparer.CurrentCultureIgnoreCase).Where(x => has(x.Key)).ToList(); head = Lang.S("Ca sĩ"); sub = g.Count + Lang.S(" ca sĩ");
                foreach (var x in g) { var l = Merge(x.ToList()); int al = l.Where(t => t.Album != "").Select(AlbumKey).Distinct().Count(); made.Add(PlaceOf("artist:" + ArtistOf(l[0]), x.Key, l, l.Count + Lang.S(" bài") + (al > 0 ? ", " + al + " album" : ""))); } made = SortPlaces(made, "name");
            }
            else if (view == "moods") { made = MoodLines(has); head = Lang.S("Tâm trạng"); sub = HearText; }
            else if (cards)
            {
                var from = view == "albums" ? lib.All : SongsOf(view); var g = from.Where(t => t.Album != "").GroupBy(AlbumKey).Select(x => InOrder(Merge(x.ToList())).ToList()).ToList(); bool one = view != "albums"; var cs = new List<Line>();
                foreach (var l in g) { var by = l.Select(ArtistOf).Distinct().ToList(); string who = l[0].AlbumArtist != "" ? l[0].AlbumArtist : by.Count == 1 ? by[0] : Many; if (!has(l[0].Album + " " + who + " " + l[0].Year)) continue; cs.Add(PlaceOf("album:" + AlbumKey(l[0]), l[0].Album, l, one ? (l[0].Year == "" ? l.Count + Lang.S(" bài") : l[0].Year + ", " + l.Count + Lang.S(" bài")) : who)); }
                cs = SortPlaces(cs, one ? "year" : "name"); perRow = PerRow(); double size = Math.Floor((songList.ActualWidth - 21) / perRow) - 18; if (size < 60) size = 160; var ps = PresentationSource.FromVisual(w); thumbs.Need(size * (ps == null ? 1 : ps.CompositionTarget.TransformToDevice.M11)); foreach (var c in cs) c.Size = size;
                for (int i = 0; i < cs.Count; i += perRow) made.Add(new Line { Cards = cs.Skip(i).Take(perRow).ToArray() }); head = one ? view.Substring(7) : "Album"; sub = cs.Count + " album";
                if (one) { from = Merge(from); var loose = from.Where(t => t.Album == "" && has(t.Title)).ToList(); foreach (var t in loose) made.Add(LineOf(t, null)); sub = from.Count + Lang.S(" bài, ") + Library.Span(from.Sum(t => t.Length)); artOf = from.FirstOrDefault(); }
            }
            else if (view == "folders" || view.StartsWith("folder:"))
            {
                string at = view == "folders" ? null : view.Substring(7); List<Track> here = at == null ? new List<Track>() : SongsOf(view); var subs = at == null ? lib.Roots.Select(r => new KeyValuePair<string, List<Track>>(r, lib.All.Where(t => Library.Under(t.Path, r)).ToList())).ToList() : here.Where(t => !t.Folder.Equals(at.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)).GroupBy(t => { string rest = t.Path.Substring(at.TrimEnd('\\').Length + 1); return rest.Substring(0, rest.IndexOf('\\')); }, StringComparer.OrdinalIgnoreCase).Select(g => new KeyValuePair<string, List<Track>>(g.Key, g.ToList())).ToList();
                foreach (var f in subs.Where(x => has(x.Key))) { var l = PlaceOf("folder:" + (at == null ? f.Key : at.TrimEnd('\\') + "\\" + f.Key), f.Key, f.Value, f.Value.Count + Lang.S(" bài")); l.Icon = Geometry.Parse(Places[3][2]); made.Add(l); } head = at == null ? Lang.S("Thư mục") : Path.GetFileName(at.TrimEnd('\\')); if (head == "") head = at;
                var own = here.Where(t => t.Folder.Equals(at.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase) && has(t.Title + " " + t.Artist + " " + t.Album)).ToList(); foreach (var t in Sorted(own)) made.Add(LineOf(t, null)); sub = at == null ? lib.All.Count + Lang.S(" bài") : at + ", " + here.Count + Lang.S(" bài"); columns = own.Count > 0;
            }
            else
            {
                var l = SongsOf(view); int all = l.Count; if (!Plain(view)) l = Merge(l); int hid = all - l.Count; if (view.StartsWith("album:")) l = InOrder(l).ToList(); if (words.Length > 0) l = l.Where(t => has(t.Title + " " + t.Artist + " " + t.AlbumArtist + " " + t.Album)).ToList(); l = Sorted(l); bool album = view.StartsWith("album:"); int k = 0; foreach (var t in l) { k++; made.Add(view.StartsWith("same:") ? CopyLine(t, l.Contains(CopiesOf(t)[0]) ? CopiesOf(t)[0] : t) : LineOf(t, album ? (t.No > 0 ? t.No : k) + "" : null)); }
                var p = Places.FirstOrDefault(x => x[0] == view); head = p != null ? p[1] : IsPool(view) ? PoolName(view) : view == "gone" ? Lang.S("Đã bỏ khỏi thư viện") : view.StartsWith("list:") ? view.Substring(5) : l.Count > 0 ? l[0].Album : ""; sub = l.Count == 0 ? "" : l.Count + Lang.S(" bài, ") + Library.Span(l.Sum(t => t.Length)) + (hid > 0 && words.Length == 0 && view == "songs" ? Lang.S(", đã gộp ") + hid + Lang.S(" bản trùng") : ""); if (view == "dupes") { sub = l.Count + Lang.S(" bài có bản trùng"); TellSpare(l); } else if (view.StartsWith("same:") && l.Count > 0) { head = l[0].Title; sub = l[0].Artist + ", " + l.Count + Lang.S(" bản giống nhau"); artOf = l[0]; } if (album && l.Count > 0) { artOf = l[0]; var q0 = l.Select(t => t.Quality).Distinct().ToList(); sub = (l[0].AlbumArtist != "" ? l[0].AlbumArtist : ArtistOf(l[0])) + (l[0].Year != "" ? ", " + l[0].Year : "") + ", " + sub + (q0.Count == 1 ? ", " + q0[0] : ""); } if (view.StartsWith("list:") && l.Count > 0) artOf = l[0];
            }
            lines = made; F<StackPanel>("CardTools").Visibility = cards ? Visibility.Visible : Visibility.Collapsed; if (cards) { bool s0 = syncing; syncing = true; F<Slider>("CardSize").Value = cardWide; syncing = s0; } MarkNow(); songList.ItemsSource = made; F<TextBlock>("SongHead").Text = head; F<TextBlock>("SongSub").Text = scanning && lib.All.Count == 0 ? Lang.S("Đang quét nhạc") : sub; F<Button>("SongBack").Visibility = back.Count > 0 ? Visibility.Visible : Visibility.Collapsed; F<Grid>("Columns").Visibility = columns && made.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            foreach (var h in new[] { Lang.S("name:Tên bài"), Lang.S("artist:Ca sĩ"), "album:Album", Lang.S("kind:Định dạng"), Lang.S("time:Dài") }) { var a = h.Split(':'); F<Button>("By_" + a[0]).Content = a[1] + (sortBy == a[0] ? sortDown ? " ↓" : " ↑" : ""); }
            var card = F<Border>("SongArt"); card.Visibility = artOf == null ? Visibility.Collapsed : Visibility.Visible; card.Background = null; if (artOf != null) { string was = view; Action put = null; put = delegate { if (view != was) return; var b = thumbs.Get(artOf, delegate { }); if (b != null) card.Background = Backdrop.Fill(b); else card.Visibility = Visibility.Collapsed; }; art = thumbs.Get(artOf, put); if (art != null) put(); }
            bool none = lib.Roots.Count == 0 && lib.All.Count == 0, bare = made.Count == 0; F<StackPanel>("NoFolder").Visibility = none && view != "queue" && !view.StartsWith("list:") ? Visibility.Visible : Visibility.Collapsed; if (none) { var d = Likely(); F<Button>("FirstFound").Visibility = d.Count > 0 ? Visibility.Visible : Visibility.Collapsed; F<Button>("FirstFound").Content = Lang.S("Thêm ") + string.Join(", ", d); }
            var say = F<TextBlock>("NoSongs"); say.Visibility = bare && F<StackPanel>("NoFolder").Visibility != Visibility.Visible ? Visibility.Visible : Visibility.Collapsed; say.Text = words.Length > 0 ? Lang.S("Không có gì khớp với \"") + F<TextBox>("SongSearch").Text.Trim() + "\"" : view == "queue" ? Lang.S("Hàng chờ trống. Nhấp đúp một bài để phát cả danh sách.") : view == "likes" ? Lang.S("Bấm trái tim để thêm bài vào đây.") : view == "dupes" ? Lang.S("Không có bài trùng.") : view == "often" ? Lang.S("Chưa có dữ liệu nghe.") : view.StartsWith("list:") ? Lang.S("Playlist trống. Kéo bài vào tên playlist, hoặc nhấp phải vào bài.") : scanning ? Lang.S("Đang quét nhạc") : view.StartsWith("mood:") && hearing ? HearText : Lang.S("Không có bài nào.");
            F<Button>("SongClean").Visibility = !bare && (view == "dupes" || view.StartsWith("same:")) ? Visibility.Visible : Visibility.Collapsed; foreach (var n in new[] { "SongPlay", "SongMix" }) F<Button>(n).Visibility = bare || view == "moods" ? Visibility.Collapsed : Visibility.Visible; ShowSort(!bare); var sc = Scroll(songList); if (sc != null) { songList.UpdateLayout(); sc.ScrollToVerticalOffset(offset); }
        }

        List<Track> Sorted(List<Track> l)
        {
            if (sortBy == "") return l; if (sortBy == "added" || sortBy == "year" || sortBy == "plays") return ByWorth(l); Func<Track, string> by = t => sortBy == "name" ? t.Title : sortBy == "artist" ? t.Artist : sortBy == "album" ? t.Album : t.Quality; var c = StringComparer.CurrentCultureIgnoreCase; if (sortBy == "time") return (sortDown ? l.OrderByDescending(t => t.Length) : l.OrderBy(t => t.Length)).ToList(); return (sortDown ? l.OrderByDescending(by, c) : l.OrderBy(by, c)).ToList();
        }

        void MarkNow() { var t = NowTrack; string id = t == null ? null : t.Id; bool q = view == "queue"; foreach (var l in lines) if (l.Cards != null) foreach (var c in l.Cards) c.On = id != null && c.Songs.Any(x => x.Id == id); else if (l.Go == null) l.On = q ? l.T == t : l.T.Id == id || (id != null && !Plain(view) && merging && Copies.Key(l.T) == Copies.Key(t) && CopiesOf(l.T).Any(x => x.Id == id)); else l.On = false; }

        void RowButton(object o, RoutedEventArgs e)
        {
            var b = e.OriginalSource as Button; var l = b == null ? null : b.DataContext as Line; if (l == null) return; e.Handled = true; string tag = b.Tag as string;
            if (tag == "act") { if (view == "gone") Restore(new List<Track> { l.T }); else if (view == "dupes") Go("same:" + l.T.Id); else AskDrop(l.T); } else if (tag == "like") Like(l.T); else if (tag == "list") PickList(songList.SelectedItems.Count > 1 && songList.SelectedItems.Contains(l) ? Chosen() : new List<Track> { l.T }); else if (tag == "play") { if (l.Songs != null) PlayHere(l.Songs, shuffle ? dice.Next(Math.Max(1, l.Songs.Count)) : 0, l.Go ?? ""); } else if (tag == "open") Go(l.Go);
        }
        void Open(Line l) { if (l.Go != null) { Go(l.Go); return; } if (l.T == null) return; if (view == "queue") { player.Play(l.T); return; } var all = lines.Where(x => x.T != null && x.Go == null && x.Cards == null).ToList(); PlayHere(all.Select(x => x.T).ToList(), all.IndexOf(l), view); }
        List<Track> Chosen() { return songList.SelectedItems.Cast<Line>().OrderBy(l => lines.IndexOf(l)).SelectMany(l => l.Cards != null ? new List<Track>() : l.Songs ?? new List<Track> { l.T }).ToList(); }
        void Like(Track t) { var liked = merging ? CopiesOf(t).Where(x => lib.Likes.Contains(x.Id)).ToList() : new List<Track>(); if (liked.Count > 0) foreach (var x in liked) lib.Like(x); else lib.Like(t); foreach (var l in lines) if (l.Cards == null && l.Go == null && Copies.Key(l.T) == Copies.Key(t)) l.Liked = Liked(l.T); ShowModes(); if (view == "likes") Fill(Offset()); }

        // ---------- menus ----------
        ContextMenu MenuAt(UIElement at, PlacementMode how) { return new ContextMenu { PlacementTarget = at, Placement = how, Style = (Style)w.FindResource(typeof(ContextMenu)) }; }
        void Add(ContextMenu m, string head, Action a, bool accent = false) { var i = new MenuItem { Header = head, Style = (Style)w.FindResource(typeof(MenuItem)) }; if (accent) i.SetResourceReference(Control.ForegroundProperty, "Accent"); i.Click += delegate { w.Dispatcher.BeginInvoke(a); }; m.Items.Add(i); } // after the menu is gone, so the next one can open

        ContextMenu SongRowMenu(Line l)
        {
            List<Track> t; if (l.Songs != null) t = l.Songs; else { if (!songList.SelectedItems.Contains(l)) songList.SelectedItem = l; t = Chosen(); } if (t.Count == 0) return null; var m = MenuAt(songList, PlacementMode.MousePoint); string many = t.Count > 1 ? " " + t.Count + Lang.S(" bài") : "";
            Add(m, Lang.S("Phát") + many, delegate { if (l.Go == null && t.Count == 1) Open(l); else PlayFrom(t, 0); }); Add(m, Lang.S("Phát kế tiếp"), delegate { Enqueue(t, true); }); Add(m, Lang.S("Thêm vào hàng chờ"), delegate { Enqueue(t, false); }); Add(m, Lang.S("Thêm vào playlist"), delegate { PickList(t); });
            if (l.Go == null && t.Count == 1) { var x = t[0]; int n = CopiesOf(x).Count; if (n > 1 && !view.StartsWith("same:")) Add(m, Lang.S("Xem ") + n + Lang.S(" bản giống nhau"), delegate { Go("same:" + x.Id); }); if (view.StartsWith("same:")) Add(m, Lang.S("Bỏ bản này vào Thùng rác"), delegate { AskDrop(x); }); Add(m, Liked(x) ? Lang.S("Bỏ yêu thích") : Lang.S("Yêu thích"), delegate { Like(x); }); if (x.Album != "" && !view.StartsWith("album:")) Add(m, Lang.S("Mở album"), delegate { Go("album:" + AlbumKey(x)); }); if (!view.StartsWith("artist:")) Add(m, Lang.S("Mở ca sĩ"), delegate { Go("artist:" + ArtistOf(x)); }); Add(m, Lang.S("Mở thư mục chứa file"), delegate { System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + x.Path + "\""); }); }
            if (l.Go == null && (heard.Count > 0 || handMood.Count > 0)) Add(m, Lang.S("Tâm trạng: ") + MoodText(t[0]), delegate { MoodMenu(t); }); if (view == "queue" || view.StartsWith("list:")) Add(m, view == "queue" ? Lang.S("Bỏ khỏi hàng chờ") : Lang.S("Bỏ khỏi playlist"), RemoveChosen); NetMenu(m, t, l.Go != null && l.Go.StartsWith("folder:"), l.Go == null ? null : l.Go.Substring(l.Go.IndexOf(':') + 1)); if (!test) m.IsOpen = true; return m;
        }
        void PickList(List<Track> t) { var m = MenuAt(gaze ? (UIElement)F<Grid>("Gaze") : songList, PlacementMode.MousePoint); Add(m, Lang.S("Playlist mới"), delegate { AskList(t); }, true); foreach (var n in lib.Lists().Take(20)) { string name = n; Add(m, n, delegate { AddTo("list:" + name, t); }); } if (!test) m.IsOpen = true; }
        void ListMenu(string name)
        {
            var m = MenuAt(F<ListBox>("NavLists"), PlacementMode.MousePoint); Add(m, Lang.S("Phát"), delegate { var l = SongsOf("list:" + name); if (l.Count > 0) PlayFrom(l, 0); }); Add(m, Lang.S("Đổi tên"), delegate { AskText(Lang.S("Đổi tên playlist"), name, n => { if (n == name) return; if (lib.HasList(n) && !n.Equals(name, StringComparison.OrdinalIgnoreCase)) { note = Lang.S("Tên playlist đã tồn tại."); UpdateStatus(); return; } lib.RenameList(name, n); if (view == "list:" + name) view = "list:" + n; ShowLists(); Show(view, 0); }); });
            Add(m, Lang.S("Xóa playlist"), delegate { Ask(Lang.S("Xóa playlist \"") + name + "\"?", Lang.S("Chỉ xóa danh sách, file nhạc giữ nguyên."), null, new[] { Lang.S("Hủy"), Lang.S("Xóa") }, i => { if (i != 1) return; lib.DropList(name); ShowLists(); if (view == "list:" + name) Show("songs", 0); }); }); m.IsOpen = true;
        }
        void AskText(string head, string start, Action<string> ok) { Ask(head, "", start, new[] { Lang.S("Hủy"), Lang.S("Xong") }, i => { string n = Library.Clean(dlgBox.Text); if (i == 1 && n != "") ok(n); }); }
        void AskList(List<Track> t) { askHere = gaze; AskText(Lang.S("Tên playlist mới"), "", n => { if (!lib.HasList(n)) lib.KeepList(n, new string[0]); ShowLists(); if (t != null) AddTo("list:" + n, t); else { back.Clear(); Show("list:" + n, 0); } }); askHere = false; }

        ContextMenu MoreMenu()
        {
            var m = MenuAt(F<Button>("SongMore"), PlacementMode.Bottom); Add(m, merging ? Lang.S("Hiện mọi bản trùng") : Lang.S("Gộp bài trùng"), delegate { SetMerging(!merging); }); Add(m, Lang.S("Nhập playlist (m3u, foobar2000)"), ImportLists); if (view != "songs" && view != "albums" && view != "artists" && view != "folders" && view != "moods" && view != "dupes" && !view.StartsWith("same:") && lines.Count > 0) Add(m, Lang.S("Thêm danh sách này vào playlist"), delegate { PickList(Shown0()); }); if (view == "queue") { Add(m, Lang.S("Xóa hàng chờ"), ClearQueue); }
            if (seeking) Add(m, Lang.S("Dừng tìm bìa và tag"), delegate { seekStop = true; }, true); else if (view != "queue" && view != "gone") { var lack = Lacking(Shown0()); if (lack.Count > 0) Add(m, Lang.S("Tìm bìa và tag còn thiếu (") + lack.Count + Lang.S(" bài)"), delegate { AskNet(lack, false); }); }
            foreach (int min in new[] { 15, 30, 60, 90 }) { int k = min; Add(m, Lang.S("Hẹn tắt nhạc sau ") + k + Lang.S(" phút"), delegate { sleepSong = false; sleepAt = clock.Elapsed.TotalSeconds + k * 60; note = Lang.S("Nhạc nhỏ dần và tắt sau ") + k + Lang.S(" phút."); UpdateStatus(); }); } Add(m, Lang.S("Dừng sau bài này"), delegate { sleepAt = -1; sleepSong = true; note = Lang.S("Nhạc dừng sau bài này."); player.Requeue(); UpdateStatus(); });
            if (sleepAt >= 0 || sleepSong) Add(m, Lang.S("Hủy hẹn giờ"), delegate { StopSleep(); note = Lang.S("Đã hủy hẹn giờ."); UpdateStatus(); }, true); if (!test) m.IsOpen = true; return m;
        }
        void StopSleep() { sleepAt = -1; sleepSong = false; player.Volume = volumeAt; player.Requeue(); }

        // The EQ can be changed without leaving the music.
        void EqMenu()
        {
            var m = MenuAt(F<Button>("MusicEq"), PlacementMode.Top); Add(m, eqOn ? Lang.S("Tắt EQ") : Lang.S("Bật EQ"), delegate { power.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); }); foreach (var n in new[] { cur.Name }.Concat(pins).Where(x => x != "").Distinct().Take(14)) { var p = presets.FirstOrDefault(x => x.Name == n); if (p != null) Add(m, p.Name, delegate { if (Modified) { note = Lang.S("EQ có chỉnh sửa chưa lưu. Hãy lưu trước khi đổi."); UpdateStatus(); return; } Use(p); }, p.Name == cur.Name); } Add(m, Lang.S("Mở phần EQ"), delegate { SetMusic(false); }); m.IsOpen = true;
        }

        void ImportLists()
        {
            string fb = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "foobar2000-v2", "playlists-v2.0"); var d = new Microsoft.Win32.OpenFileDialog { Multiselect = true, Filter = "Playlist (*.m3u8;*.m3u;*.fplite)|*.m3u8;*.m3u;*.fplite" }; if (Directory.Exists(fb)) d.InitialDirectory = fb; if (d.ShowDialog(w) == true) TakeLists(d.FileNames);
        }
        void TakeLists(string[] files)
        {
            int n = 0; foreach (var f in files) { try { var ids = Library.Ids(Tags.Text(File.ReadAllBytes(f)), Path.GetDirectoryName(f)); if (ids.Count == 0) continue; string name = Path.GetFileNameWithoutExtension(f); if (f.EndsWith(".fplite", StringComparison.OrdinalIgnoreCase)) name = "foobar2000"; string free = name; for (int k = 2; lib.HasList(free); k++) free = name + " " + k; lib.KeepList(free, ids); n += ids.Count; } catch (IOException) { } catch (UnauthorizedAccessException) { } } ShowLists(); note = n == 0 ? Lang.S("Playlist trống hoặc không đọc được.") : Lang.S("Đã nhập ") + n + Lang.S(" bài."); UpdateStatus();
        }

        void ShowLists() { bool s = syncing; syncing = true; F<ListBox>("NavLists").ItemsSource = lib.Lists().Select(n => new NavItem { Key = "list:" + n, Name = n, Icon = Geometry.Parse("M1.5,3 L14.5,3 M1.5,8 L10,8 M1.5,13 L10,13") }).ToList(); F<ListBox>("NavLists").SelectedItem = F<ListBox>("NavLists").Items.Cast<NavItem>().FirstOrDefault(x => x.Key == view); syncing = s; bool none = F<ListBox>("NavLists").Items.Count == 0; F<Button>("FirstList").Visibility = none ? Visibility.Visible : Visibility.Collapsed; F<DockPanel>("ListHead").Visibility = none ? Visibility.Collapsed : Visibility.Visible; }
        void AddTo(string key, List<Track> t) { if (key == "queue") { Enqueue(t, false); return; } if (key == "likes") { foreach (var x in t) if (!Liked(x)) Like(x); return; } if (!key.StartsWith("list:")) return; string n = key.Substring(5); lib.KeepList(n, lib.ListIds(n).Concat(t.Select(x => x.Id))); note = Lang.S("Đã thêm ") + t.Count + Lang.S(" bài vào ") + n + "."; UpdateStatus(); if (view == key) Fill(Offset()); }

        void RemoveChosen()
        {
            var at = songList.SelectedItems.Cast<Line>().Select(l => lines.IndexOf(l)).Where(i => i >= 0).OrderByDescending(i => i).ToList(); if (at.Count == 0) return; if (view == "queue") { lock (queue) foreach (int i in at) { var t = lines[i].T; int k = queue.IndexOf(t); if (k < 0 || k == queueAt) continue; queue.RemoveAt(k); plain.Remove(t); if (k < queueAt) queueAt--; } player.Requeue(); Refill(); KeepMusic(); }
            else if (view.StartsWith("list:")) { string n = view.Substring(5); var ids = lib.ListIds(n); foreach (int i in at) { int k = ids.FindIndex(x => x.Equals(lines[i].T.Id, StringComparison.OrdinalIgnoreCase)); if (k >= 0) ids.RemoveAt(k); } lib.KeepList(n, ids); } else if (view.StartsWith("same:") && at.Count == 1) { AskDrop(lines[at[0]].T); return; } else return; Fill(Offset());
        }

        // Songs pulled to another place inside the queue or a playlist.
        void DropRows(object o, DragEventArgs e)
        {
            var t = e.Data.GetData("KensiSongs") as List<Track>; if (t == null) return; e.Handled = true; var over = Under<Line>(e.OriginalSource); int to = over == null ? lines.Count : lines.IndexOf(over); MoveRows(t, to);
        }
        void MoveRows(List<Track> t, int to)
        {
            if (sortBy != "" || F<TextBox>("SongSearch").Text != "" || to < 0) return; if (view == "queue") { lock (queue) { var now = queueAt >= 0 && queueAt < queue.Count ? queue[queueAt] : null; var before = to < queue.Count ? queue[to] : null; bool down = before != null && t.Count > 0 && queue.IndexOf(t[0]) < to; if (before != null && t.Contains(before)) return; foreach (var x in t) queue.Remove(x); int i = before == null ? queue.Count : queue.IndexOf(before) + (down ? 1 : 0); queue.InsertRange(i, t); queueAt = queue.IndexOf(now); if (!shuffle) plain = queue.ToList(); } player.Requeue(); KeepMusic(); }
            else if (view.StartsWith("list:")) { string n = view.Substring(5); var l = lines.Select(x => x.T).ToList(); var before = to < l.Count ? l[to] : null; if (before != null && t.Contains(before)) return; bool down = before != null && l.IndexOf(t[0]) < to; foreach (var x in t) l.Remove(x); l.InsertRange(before == null ? l.Count : l.IndexOf(before) + (down ? 1 : 0), t); lib.KeepList(n, l.Select(x => x.Id)); } else return; Fill(Offset());
        }

        // ---------- folders ----------
        static List<string> Likely() { var l = new List<string>(); foreach (var d in DriveInfo.GetDrives()) try { if (d.DriveType == DriveType.Fixed && d.IsReady && Directory.Exists(d.Name + "Music")) l.Add(d.Name + "Music"); } catch (IOException) { } return l; }
        void AddRoot(string d) { if (d == null) d = PickFolder.Ask(w); if (d == null || lib.Roots.Any(r => r.Equals(d, StringComparison.OrdinalIgnoreCase) || Library.Under(d, r))) return; lib.Roots.RemoveAll(r => Library.Under(r, d)); lib.Roots.Add(d); lib.KeepRoots(); ScanAgain(); }
        ContextMenu RootMenu() { var m = MenuAt(F<Button>("Roots"), PlacementMode.Top); Add(m, Lang.S("Thêm thư mục"), delegate { AddRoot(null); }, true); if (lib.Roots.Count > 0) Add(m, Lang.S("Quét lại"), ScanNow); foreach (var r in lib.Roots) { string d = r; Add(m, Lang.S("Bỏ ") + r + Lang.S(" khỏi thư viện"), delegate { DropRoot(d); }); }
            if (lib.Gone.Count > 0) Add(m, Lang.S("Bài đã bỏ khỏi thư viện (") + lib.Gone.Count + ")", delegate { Go("gone"); }); foreach (var r in lib.GoneDirs) { string d = r; Add(m, Lang.S("Khôi phục thư mục ") + r, delegate { lib.RestoreDir(d); ScanNow(); }); } if (!test) m.IsOpen = true; return m; }
        void ScanNow() { scanned = -1e9; ScanAgain(); }

        int scanId;
        void ScanMusic()
        {
            int id = ++scanId; scanning = true; scanned = clock.Elapsed.TotalSeconds; ShowCount(); var roots = lib.Roots.ToList(); var known = lib.All; var skip = lib.Skips();
            var th = new Thread(delegate ()
            {
                List<Track> l = null; string bad = null; try { l = Library.Scan(roots, known, n => w.Dispatcher.BeginInvoke((Action)delegate { if (id == scanId) F<TextBlock>("SongCount").Text = Lang.S("Đang quét, ") + n + Lang.S(" bài"); }), () => id != scanId, skip); } catch (Exception e) { bad = e.Message; }
                w.Dispatcher.BeginInvoke((Action)delegate
                {
                    if (id != scanId) return; scanning = false; if (bad != null) { note = Lang.S("Lỗi quét nhạc: ") + bad; UpdateStatus(); } if (l != null && !(l.Count == known.Count && l.SequenceEqual(known))) { lib.Take(l); lib.KeepSongs(); var all = lib.All; ThreadPool.QueueUserWorkItem(delegate { thumbs.Sweep(all); }); if (view != "queue") Fill(Offset()); } else if (l != null && lines.Count == 0) Fill(0); ShowCount(); if (heard.Count > 0) HearMoods(); // new songs, but only for those who use moods
                });
            }) { IsBackground = true, Priority = ThreadPriority.BelowNormal }; th.Start();
        }
        void ShowCount() { F<TextBlock>("SongCount").Text = scanning ? Lang.S("Đang quét nhạc") : lib.All.Count == 0 ? "" : lib.All.Count + Lang.S(" bài"); }
        void ScanAgain() { if (lib.Roots.Count > 0) ScanMusic(); else { scanId++; scanning = false; ShowCount(); Fill(0); } }

        // ---------- playing ----------
        Track NowTrack { get { if (!ours) return null; lock (queue) return queueAt >= 0 && queueAt < queue.Count ? queue[queueAt] : null; } }

        // The list becomes the queue. Copies, so that the same song may stand in it twice.
        void PlayFrom(List<Track> l, int at)
        {
            if (l.Count == 0) return; pool = ""; at = Math.Max(0, Math.Min(l.Count - 1, at)); Track t; lock (queue) { plain = l.Select(x => x.Copy()).ToList(); t = plain[at]; queue.Clear(); queue.AddRange(plain); queueAt = at; if (shuffle) Mix(); } extra.Clear(); fails = 0; ours = true; player.Volume = volumeAt; player.Play(t); if (view == "queue") Fill(0);
        }
        void Mix() { var now = queueAt >= 0 && queueAt < queue.Count ? queue[queueAt] : null; var rest = queue.Where(t => t != now).OrderBy(t => dice.Next()).ToList(); queue.Clear(); if (now != null) queue.Add(now); queue.AddRange(rest); queueAt = now == null ? -1 : 0; }

        // ---------- shuffle never runs dry: after the last song of the queue come others, picked from everywhere or from the same mood ----------
        readonly HashSet<Track> extra = new HashSet<Track>(); // the songs added that way
        bool Last { get { lock (queue) return queueAt >= queue.Count - 1; } }
        bool Extend()
        {
            var have = new HashSet<string>(); lock (queue) { if (queue.Count == 0) return false; foreach (var t in queue) have.Add(Copies.Key(t)); }
            var all = Merge(pool == "" ? lib.All : SongsOf(pool)); var fresh = all.Where(t => !have.Contains(Copies.Key(t))).ToList(); if (fresh.Count == 0 && pool != "") { lock (queue) have = new HashSet<string>(queue.Skip(queue.Count - all.Count / 2).Select(t => Copies.Key(t))); fresh = all.Where(t => !have.Contains(Copies.Key(t))).ToList(); } // a mood that is through starts over, the latest songs last
            var l = fresh.OrderBy(t => dice.Next()).Take(10).Select(t => t.Copy()).ToList(); if (l.Count == 0) return false;
            lock (queue) { queue.AddRange(l); plain.AddRange(l); } extra.UnionWith(l); if (view == "queue") Fill(Offset()); return true;
        }
        void Refill() { if (shuffle && repeat == 0 && Last && Extend()) player.Requeue(); }
        // They go again as soon as they are not wanted any more; the ones already heard stay.
        void DropExtra() { lock (queue) for (int i = queue.Count - 1; i > queueAt; i--) if (extra.Contains(queue[i])) { plain.Remove(queue[i]); queue.RemoveAt(i); } }

        // Straight to the DAC: Windows neither resamples nor mixes, and the EQ is worked out in here.
        void SetStraight(bool on)
        {
            TellPlan(); player.Direct = on; refusedSaid = null; note = on ? Lang.S("Exclusive bật: phát thẳng tới DAC, Overtone xử lý EQ. App khác không có tiếng khi đang phát.") : Lang.S("Exclusive tắt: phát qua Windows."); KeepMusic(); UpdateStatus();
        }
        string refusedSaid;
        void ShowStraight()
        {
            var b = F<Button>("MusicStraight"); bool on = player.Direct, live = Inner && player.Playing && player.Going != null; string no = player.Refused;
            string s = "Exclusive: " + (!on ? Lang.S("tắt") : no != null ? Lang.S("không được") : live ? player.Going + (player.Pure ? ", bit-perfect" : "") : Lang.S("bật")); if ((string)b.Content != s)
            {
                b.Content = s; b.ToolTip = Lang.S("Phát thẳng tới DAC ở sample rate gốc, không qua bộ trộn của Windows. EQ vẫn hoạt động, không cần Equalizer APO.\nKhi đang phát, app khác không có tiếng trên thiết bị này.\nBit-perfect: tắt EQ, tắt Giữ âm lượng, âm lượng Overtone 100%.");
                if (on) b.SetResourceReference(Control.ForegroundProperty, "Accent"); else b.SetResourceReference(Control.ForegroundProperty, "Quiet");
            }
            if (no == null || no == refusedSaid) return; refusedSaid = no; note = Lang.S("Không phát được ở Exclusive: ") + no + Lang.S(". Bài này phát qua Windows."); UpdateStatus();
        }

        void NextRepeat() { repeat = (repeat + 1) % 3; if (repeat > 0) DropExtra(); player.Requeue(); Refill(); ShowModes(); KeepMusic(); if (view == "queue") Fill(Offset()); }
        string MixTip() { return (shuffle ? Lang.S("Trộn bài: bật") + (pool != "" ? ", " + PoolName(pool) : "") : Lang.S("Trộn bài: tắt")) + Lang.S(". Nhấp phải để trộn theo tâm trạng hoặc thể loại."); }
        string RepeatTip() { return repeat == 0 ? Lang.S("Lặp lại: tắt") : repeat == 1 ? Lang.S("Lặp cả hàng chờ") : Lang.S("Lặp một bài"); }
        void LikeNow() { var t = NowTrack; if (t == null) return; Like(t); if (Liked(t)) { heart.Burst(); gazeHeart.Burst(); } }
        void SetShuffle(bool on) { if (on == shuffle) return; shuffle = on; if (!on) DropExtra(); lock (queue) { var now = queueAt >= 0 && queueAt < queue.Count ? queue[queueAt] : null; if (on) Mix(); else { queue.Clear(); queue.AddRange(plain); queueAt = queue.IndexOf(now); } } player.Requeue(); Refill(); ShowModes(); KeepMusic(); if (view == "queue") Fill(0); }
        void Enqueue(List<Track> t, bool next)
        {
            DropExtra(); var c = t.Select(x => x.Copy()).ToList(); bool empty; lock (queue) { empty = queue.Count == 0; int i = next && queueAt >= 0 ? queueAt + 1 : queue.Count; queue.InsertRange(i, c); var now = queueAt >= 0 && queueAt < queue.Count ? queue[queueAt] : null; int p = next && now != null ? plain.IndexOf(now) + 1 : plain.Count; plain.InsertRange(p, c); } if (empty) { lock (queue) queueAt = 0; ours = true; player.Play(c[0]); } else player.Requeue();
            note = (next ? Lang.S("Phát kế tiếp: ") : Lang.S("Đã thêm vào hàng chờ: ")) + (c.Count == 1 ? c[0].Title : c.Count + Lang.S(" bài")); UpdateStatus(); KeepMusic(); if (view == "queue") Fill(Offset());
        }
        void ClearQueue() { extra.Clear(); lock (queue) { queue.Clear(); plain.Clear(); queueAt = -1; } player.Stop(); resumeAt = 0; if (keys != null) keys.Off(); ours = false; songNow = null; ShowMedia(0); SyncReader(); ShowModes(); KeepMusic(); Fill(0); }

        Track NextOf(Track last) // on the player's thread
        {
            lock (queue) { if (sleepSong || queue.Count == 0) return null; if (repeat == 2) return last; int i = queue.IndexOf(last); i = i < 0 ? queueAt + 1 : i + 1; return i < queue.Count ? queue[i] : repeat == 1 ? queue[0] : null; }
        }

        void SongStarted(Track t)
        {
            lock (queue) { int i = queue.IndexOf(t); if (i < 0) return; queueAt = i; } Refill(); ours = true; fails = 0; resumeAt = 0; counted = null; mediaGone = -1; mediaState = player.Playing ? 2 : 1; Loaded(t); if (keys == null && !test) try { keys = new MediaKeys(k => w.Dispatcher.BeginInvoke((Action)delegate { KeyPressed(k); }), at => w.Dispatcher.BeginInvoke((Action)delegate { if (ours) player.Seek(at); })); } catch (Exception) { } // without media keys the player still works
            TellKeys(t); KeepMusic();
        }
        // Everything around the player learns about the song: title, cover, colours, EQ, lyrics.
        void Loaded(Track t) { timeLen = t.Length; timeAt = player.Current == null ? resumeAt : player.Position; timeWhen = clock.Elapsed.TotalSeconds; timeCan = true; timeAsked = -1; timeHold = 0; SongIs(t.Song); ShowMedia(mediaState); ShowTime(timeWhen); MarkNow(); ShowModes(); TellCover(); }

        // The cover of the song playing, large, also when the app is not set to follow songs. peek: only for this one look.
        bool peek;
        void LookAtCover() { if (gaze) return; if (!ours || follow) { SetGaze(true); return; } peek = true; if (picture != null) SetGaze(true); TellCover(); }

        void TellCover()
        {
            bigOf = null; TickBig(); var t = NowTrack; if (t == null) return; var th = F<Border>("NowArt"); ThreadPool.QueueUserWorkItem(delegate { var s = thumbs.Make(t); w.Dispatcher.BeginInvoke((Action)delegate { if (NowTrack == t) th.Background = s == null ? null : Backdrop.Fill(s); }); if (!follow && !peek) return; var raw = thumbs.Raw(t); if (NowTrack != t) return; NewCover(raw); if (s == null || raw == null) return; int wide = 0; try { wide = BitmapFrame.Create(new MemoryStream(raw), BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).PixelWidth; } catch (Exception) { } if (wide >= 900) w.Dispatcher.BeginInvoke((Action)delegate { if (NowTrack == t) sharpDue = false; }); }); // the file's own cover is large already: nothing to ask the net for
        }
        void TellKeys(Track t) { if (keys == null) return; ThreadPool.QueueUserWorkItem(delegate { byte[] b = null; try { thumbs.Make(t); string f = thumbs.FileOf(t); if (File.Exists(f)) b = File.ReadAllBytes(f); } catch (IOException) { } w.Dispatcher.BeginInvoke((Action)delegate { if (NowTrack != t) return; try { keys.Song(t, b); keys.State(player.Playing, player.Position, t.Length); } catch (Exception) { } }); }); }

        void PlayFailed(Track t, string why, bool file)
        {
            note = (t == null ? Lang.S("Không phát được. ") : Lang.S("Không phát được \"") + t.Title + "\". ") + why + "."; UpdateStatus(); if (!file) { resumeAt = timeAt; ShowMedia(1); return; } if (player.Current != null) return; int next; lock (queue) { int i = queue.IndexOf(t); next = i < 0 ? -1 : i + 1; if (next >= queue.Count) next = -1; } if (++fails <= 20 && next >= 0) { Track n; lock (queue) { queueAt = next; n = queue[next]; } player.Play(n); } else ShowMedia(1);
        }
        void QueueEnded() { if (player.Current != null) return; if (sleepSong) { sleepSong = false; note = Lang.S("Đã dừng nhạc theo hẹn giờ."); UpdateStatus(); int i; lock (queue) { i = queueAt + 1 < queue.Count ? queueAt + 1 : 0; queueAt = i; } } else lock (queue) queueAt = queue.Count > 0 ? 0 : -1; resumeAt = 0; mediaState = 1; var t = NowTrack; if (t != null) Loaded(t); try { if (keys != null) keys.State(false, 0, timeLen); } catch (Exception) { } KeepMusic(); }

        void KeyPressed(int k) { if (!ours) { if (k != 2 || queueAt < 0) return; ours = true; PressOwn(0); var t = NowTrack; if (t != null) { Loaded(t); TellKeys(t); } return; } 
            // above: play pressed on this app in the volume flyout, while another player was shown
            if (k == 2) { if (!player.Playing) PressOwn(0); } else if (k == 3) { if (player.Playing) PressOwn(0); } else PressOwn(k); }
        void PressOwn(int what)
        {
            Track t = null; bool idle = player.Current == null; if (what == 0) { if (!idle) player.Pause(player.Playing); else { t = NowTrack; if (t != null) { player.Volume = volumeAt; player.Play(t, resumeAt); } } ShowMedia(player.Playing ? 2 : 1); try { if (keys != null) keys.State(player.Playing, player.Position, timeLen); } catch (Exception) { } KeepMusic(); return; }
            if (what < 0 && player.Position > 3) { player.Seek(0); return; } if (what > 0 && shuffle && Last && (repeat != 1 || queue.Count == 1)) Extend(); lock (queue) { if (queue.Count == 0) return; int i = queueAt + what; if (i < 0) i = repeat == 1 ? queue.Count - 1 : 0; if (i >= queue.Count) i = 0; queueAt = i; t = queue[i]; } player.Volume = volumeAt; player.Play(t);
        }
        void SeekOwn(double at) { if (player.Current == null) resumeAt = at; else player.Seek(at); timeAt = at; timeWhen = clock.Elapsed.TotalSeconds; ShowTime(timeWhen); try { if (keys != null) keys.State(player.Playing, at, timeLen); } catch (Exception) { } }
        void SetVolume(double v) { volumeAt = Math.Round(Math.Max(0, Math.Min(1, v)), 2); if (sleepAt < 0) player.Volume = volumeAt; bool s = syncing; syncing = true; F<Slider>("Volume").Value = volumeAt; syncing = s; F<Slider>("Volume").ToolTip = Lang.S("Âm lượng Overtone: ") + (int)Math.Round(volumeAt * 100) + "%"; }

        readonly HeartMark heart = new HeartMark();
        void ShowModes()
        {
            Action<string, bool> lit = (n, on) => { var b = F<Button>(n); if (on) b.SetResourceReference(Control.ForegroundProperty, "Accent"); else b.SetResourceReference(Control.ForegroundProperty, "Quiet"); }; lit("Shuffle", shuffle); lit("Repeat", repeat > 0); F<TextBlock>("RepeatOne").Visibility = repeat == 2 ? Visibility.Visible : Visibility.Collapsed; F<Button>("Shuffle").ToolTip = MixTip(); F<Button>("Repeat").ToolTip = RepeatTip();
            var t = NowTrack; bool like = t != null && Liked(t); heart.Liked = like; if (like) heart.SetResourceReference(HeartMark.InkProperty, "Accent"); else heart.SetResourceReference(HeartMark.InkProperty, "Quiet"); F<Button>("LikeNow").ToolTip = like ? Lang.S("Bỏ yêu thích") : Lang.S("Yêu thích"); F<Button>("LikeNow").IsEnabled = F<Button>("AddNow").IsEnabled = t != null; F<Button>("AddNow").SetResourceReference(Control.ForegroundProperty, "Quiet"); lit("LikeNow", like); F<TextBlock>("NowInfo").Text = t == null ? "" : t.Quality; F<ContentControl>("NowGrade").Tag = t == null ? "" : t.Grade; if (t == null) F<Border>("NowArt").Background = null; GazeModes();
        }

        void TickMusic(double now)
        {
            if (fillDue && now > fillAt) Fill(0); if (music && F<TextBlock>("MusicNote").Text != note) F<TextBlock>("MusicNote").Text = note; if (music) { string e = (eqOn ? "EQ: " : Lang.S("EQ tắt: ")) + (cur.Name == "" ? Lang.S("chưa đặt tên") : cur.Name); if ((string)F<Button>("MusicEq").Content != e) F<Button>("MusicEq").Content = e; ShowStraight(); } if (!ours) return;
            if (!player.Playing && otherState == 2) { ours = false; songNow = null; ShowModes(); MarkNow(); SyncReader(); return; } // paused here and another player is running: show that one
            if (player.Current == null) return; int st = player.Playing ? 2 : 1; if (st != mediaState) ShowMedia(st); timeAt = player.Position; timeWhen = now; if (st != 2) return; var t = NowTrack; if (t != null && counted != t && timeAt > Math.Min(30, t.Length / 2)) { counted = t; lib.Played(t); } try { if (keys != null) keys.Time(timeAt, timeLen, false); } catch (Exception) { }
            if (now > musicKept + 15) KeepMusic(); if (sleepAt >= 0) { double left = sleepAt - now; if (left <= 0) { player.Pause(true); sleepAt = -1; note = Lang.S("Đã tắt nhạc theo hẹn giờ."); UpdateStatus(); w.Dispatcher.BeginInvoke((Action)delegate { Later(0.5, delegate { player.Volume = volumeAt; }); }); } else if (left < 20) player.Volume = volumeAt * left / 20; }
        }
        static void Later(double sec, Action a) { var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(sec) }; t.Tick += delegate { t.Stop(); a(); }; t.Start(); }

        // ---------- files from outside: dropped on the window, or opened with Overtone ----------
        static bool IsSong(string f) { try { return Directory.Exists(f) || Tags.Kinds.Contains(Path.GetExtension(f).ToLowerInvariant()); } catch (ArgumentException) { return false; } }
        void OpenFiles(string[] files)
        {
            var known = lib.All; ThreadPool.QueueUserWorkItem(delegate
            {
                var l = new List<Track>(); foreach (var f in files) try { if (Directory.Exists(f)) { var d = Library.Scan(new List<string> { f }, known, n => { }, () => false); if (d != null) l.AddRange(d.OrderBy(t => t.Folder, StringComparer.CurrentCultureIgnoreCase).ThenBy(t => t.Disc).ThenBy(t => t.No).ThenBy(t => t.Path).ThenBy(t => t.Start)); } else { var t = lib.Get(Path.GetFullPath(f)); if (t != null) l.Add(t); } } catch (IOException) { } catch (UnauthorizedAccessException) { }
                w.Dispatcher.BeginInvoke((Action)delegate { if (l.Count == 0) { note = Lang.S("Không có bài nào đọc được."); UpdateStatus(); return; } PlayFrom(l, 0); SetMusic(true); if (music) { back.Clear(); Show("queue", 0); } });
            });
        }
        static string AskedPath(string data) { return Path.Combine(data, "mo-file.txt"); }
        static void LeaveFiles(string data, string[] files) { for (int i = 0; i < 20; i++) try { File.AppendAllText(AskedPath(data), string.Join("\r\n", files) + "\r\n"); return; } catch (IOException) { Thread.Sleep(30); } } // for the copy that is already running
        void TakeFiles() { string f = AskedPath(data); if (!File.Exists(f)) return; try { var l = File.ReadAllLines(f).Where(x => x != "").ToArray(); File.Delete(f); if (l.Length > 0) OpenFiles(l); } catch (IOException) { } }

        bool MusicKey(KeyEventArgs e) // keys on the music side; true = nothing else may use it
        {
            bool typing = Keyboard.FocusedElement is TextBox, ctrl = Keyboard.Modifiers == ModifierKeys.Control; if (ctrl && e.Key == Key.F) { F<TextBox>("SongSearch").Focus(); F<TextBox>("SongSearch").SelectAll(); return true; } if (typing) { if (e.Key == Key.Escape) { F<TextBox>("SongSearch").Text = ""; songList.Focus(); return true; } return false; }
            if (e.Key == Key.Space) { if (!e.IsRepeat) PressMedia(0); return true; } if (ctrl && e.Key == Key.Right) { PressMedia(1); return true; } if (ctrl && e.Key == Key.Left) { PressMedia(-1); return true; } if (e.Key == Key.Enter) { var l = songList.SelectedItem as Line; if (l != null) Open(l); return true; } if (e.Key == Key.Delete) { RemoveChosen(); return true; } if (e.Key == Key.Back || (e.Key == Key.Escape && back.Count > 0)) { GoBack(); return true; } return false;
        }

        // ---------- remembered ----------
        void KeepMusic()
        {
            if (lib == null || loadingMusic) return; musicKept = clock.Elapsed.TotalSeconds; double at = player.Current == null ? resumeAt : player.Position; string s; lock (queue) s = "music=" + (music ? "1" : "0") + "\r\nview=" + (view.StartsWith("album:") || view.StartsWith("artist:") || view.StartsWith("folder:") ? "songs" : view.StartsWith("same:") ? "dupes" : view == "gone" ? "songs" : IsPool(view) ? "moods" : view) + "\r\npool=" + pool + string.Join("", sorts.Select(x => "\r\nsort=" + x.Key + ":" + x.Value)) + "\r\nmerge=" + (merging ? "1" : "0") + "\r\nnet=" + (netTold ? "1" : "0") + "\r\ncard=" + Num.S(cardWide) + "\r\nstraight=" + (player.Direct ? "1" : "0") + "\r\nvolume=" + Num.S(volumeAt) + "\r\nshuffle=" + (shuffle ? "1" : "0") + "\r\nrepeat=" + repeat + "\r\nindex=" + queueAt + "\r\nat=" + Num.S(at) + string.Join("", queue.Select(t => "\r\nq=" + plain.IndexOf(t) + "\t" + t.Id)) + "\r\n"; try { SafeFile.Write(MusicState, s); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
        bool loadingMusic;
        void LoadMusic()
        {
            ShowCount(); string s = SafeFile.Read(MusicState); if (s == null) { SetVolume(1); return; } loadingMusic = true; bool on = false; int at = -1; double v; var order = new List<KeyValuePair<int, Track>>();
            foreach (var l in s.Split('\n')) { int i = l.IndexOf('='); if (i < 0) continue; string k = l.Substring(0, i), x = l.Substring(i + 1).Trim('\r'); if (k == "music") on = x == "1"; else if (k == "view") view = x; else if (k == "pool") pool = x; else if (k == "sort") { int c = x.IndexOf(':'); if (c > 0) sorts[x.Substring(0, c)] = x.Substring(c + 1); } else if (k == "volume" && Num.Try(x, out v)) volumeAt = v; else if (k == "card" && Num.Try(x, out v)) cardWide = Math.Max(130, Math.Min(400, v)); else if (k == "straight") player.Direct = x == "1"; else if (k == "merge") merging = x != "0"; else if (k == "net") netTold = x == "1"; else if (k == "shuffle") shuffle = x == "1"; else if (k == "repeat") int.TryParse(x, out repeat); else if (k == "index") int.TryParse(x, out at); else if (k == "at" && Num.Try(x, out v)) resumeAt = v; else if (k == "q") { int c = x.IndexOf('\t'), p; if (c < 0 || !int.TryParse(x.Substring(0, c), out p)) continue; var t = lib.Find(x.Substring(c + 1)) ?? (order.Count < 200 ? lib.Get(x.Substring(c + 1)) : null); if (t == null) { if (queue.Count < at) at--; continue; } t = t.Copy(); queue.Add(t); order.Add(new KeyValuePair<int, Track>(p, t)); } }
            repeat = Math.Max(0, Math.Min(2, repeat)); plain = order.OrderBy(x => x.Key).Select(x => x.Value).ToList(); queueAt = queue.Count == 0 ? -1 : Math.Max(0, Math.Min(queue.Count - 1, at)); SetVolume(volumeAt); if (view.StartsWith("list:") && !lib.HasList(view.Substring(5))) view = "songs"; if (queue.Count > 0) { ours = true; mediaState = 1; Loaded(queue[queueAt]); } TakeSort(view); if (on) SetMusic(true); loadingMusic = false;
        }
    }
}
