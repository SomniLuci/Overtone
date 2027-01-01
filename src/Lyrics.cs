// Lyrics that follow the song, beside the cover. They come from LRCLIB, a free public collection. Used only while the user has ticked it
// and is looking at the cover: the title and artist are sent there, nothing else. The words
// are never written to disk; only how much earlier or later the user wants them for a song.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace EqGon
{
    public class LyricLine { public double At; public string Text; }

    public static class Lyrics
    {
        static readonly Regex Stamp = new Regex(@"\[(\d+):(\d+(?:\.\d+)?)\]");

        // "[01:02.50] text", also several times in front of one line.
        public static List<LyricLine> Read(string lrc)
        {
            var l = new List<LyricLine>();
            foreach (var row in (lrc ?? "").Split('\n'))
            {
                var all = Stamp.Matches(row); if (all.Count == 0) continue; string text = Stamp.Replace(row, "").Trim();
                foreach (Match m in all) l.Add(new LyricLine { At = int.Parse(m.Groups[1].Value) * 60 + double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture), Text = text == "" ? "♪" : text });
            }
            return l.OrderBy(x => x.At).ToList(); // keeps the order of lines with the same time
        }

        // The line being sung, -1 before the first.
        public static int Index(List<LyricLine> l, double at) { int i = -1; while (i + 1 < l.Count && l[i + 1].At <= at) i++; return i; }

        // Apple Music puts the album behind the artist: "Artist — Album".
        static string Tidy(string song) { var a = song.Split('\n'); if (a.Length > 2) a[2] = Regex.Split(a[2], @"\s—\s")[0]; return string.Join("\n", a); }

        // Title, artist and length have to fit; the times of another version would run beside the music. null = none.
        public static List<LyricLine> Pick(string json, string song, double length)
        {
            var m = new Covers.Match(Tidy(song)); List<LyricLine> best = null; double top = double.MaxValue; var list = Covers.Parse(json) as object[]; if (list == null) return null;
            foreach (var x in list)
            {
                string lrc = Covers.Str(x, "syncedLyrics"); object d = Covers.At(x, "duration"); if (lrc == "" || d == null) continue; int fits = m.Fits(Covers.Str(x, "trackName"), Covers.Str(x, "artistName")); if (fits == 0) continue;
                double off = Math.Abs(Convert.ToDouble(d, CultureInfo.InvariantCulture) - length); if (off > 3) continue; off -= fits; if (off >= top) continue; var l = Read(lrc); if (l.Count > 1) { top = off; best = l; }
            }
            return best;
        }

        // Runs on a background thread. Throws WebException when there is no connection.
        public static List<LyricLine> Find(string song, double length)
        {
            song = Tidy(song); var a = song.Split('\n'); string term = Covers.Term(song); if (term == "") return null; ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; const string site = "https://lrclib.net/api/search?";
            string by = Covers.Channel(a[2]); var asks = new List<string>(); if (by != "") asks.Add("track_name=" + Uri.EscapeDataString(Covers.Bare(a[1])) + "&artist_name=" + Uri.EscapeDataString(by)); asks.Add("q=" + Uri.EscapeDataString(term));
            foreach (var q in asks) { var l = Pick(Encoding.UTF8.GetString(Covers.Get(site + q, 8000000)), song, length); if (l != null) return l; } return null;
        }
    }

    // Seconds the words run later (+) or earlier (-) than their times say, per player and song.
    public class LyricShift
    {
        public const double Most = 15; readonly string path; readonly Dictionary<string, double> map = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        public LyricShift(string file) { path = file; foreach (var row in (SafeFile.Read(path) ?? "").Split(new[] { (char)10 })) { var a = row.TrimEnd((char)13).Split((char)9); double v; if (a.Length == 2 && Num.Try(a[1], out v)) map[a[0]] = v; } }
        static string Key(string song) { string k = Songs.Key("song", song); return k == null ? null : song.Split((char)10)[0] + ": " + k; }
        public double Of(string song) { string k = Key(song); double v; return k != null && map.TryGetValue(k, out v) ? v : 0; }
        public void Move(string song, double by) { string k = Key(song); if (k == null) return; double v = Math.Round(Math.Max(-Most, Math.Min(Most, Of(song) + by)), 1); if (v == 0) map.Remove(k); else map[k] = v; SafeFile.Write(path, string.Concat(map.Select(x => x.Key + "\t" + Num.S(x.Value) + "\r\n"))); }
    }

    public partial class App
    {
        bool lyric, wordsDue; List<LyricLine> words; string wordsFor; int wordAt = -2; double wordsTall, wordShift; LyricShift shifts; // lyric: the user allowed asking online. wordsFor: the song the answer in words is for

        void WireLyrics()
        {
            var b = F<CheckBox>("Lyric"); b.Checked += delegate { if (!syncing) SetLyric(true); }; b.Unchecked += delegate { if (!syncing) SetLyric(false); };
            shifts = new LyricShift(Path.Combine(data, "loi-lech.txt")); F<Button>("WordSooner").Click += delegate { MoveWords(-0.5); }; F<Button>("WordLater").Click += delegate { MoveWords(0.5); };
            F<Button>("GazeWord").Click += delegate { if (gazeList) { ShowGazeList(false); if (!lyric) SetLyric(true); } else SetLyric(!lyric); }; F<Canvas>("GazeWords").SizeChanged += delegate { LayWords(); }; F<Button>("GazeTrans").Click += delegate { if (trans && transBad == songNow) { transBad = null; NeedTrans(); } else SetTrans(!trans); };
        }

        void SetLyric(bool on) { lyric = on; if (!on) { words = null; wordsFor = null; } NeedWords(); SaveState(); UpdateStatus(); ShowWords(); }
        void MoveWords(double by) { if (words == null || songNow == null) return; shifts.Move(songNow, by); wordShift = shifts.Of(songNow); NameWords(); FollowWords(TimeNow(clock.Elapsed.TotalSeconds), true); }
        void NameWords()
        {
            bool on = words != null && lyric && wordsFor == songNow && !gazeList; foreach (var n in new[] { "WordSooner", "WordLater" }) F<Button>(n).Visibility = on ? Visibility.Visible : Visibility.Collapsed; NameTrans(on);
            F<Button>("GazeWord").Content = !lyric ? Lang.S("Lời: tắt") : songNow == null ? Lang.S("Lời: chờ bài") : wordsFor != songNow ? Lang.S("Lời: đang tìm") : words == null ? Lang.S("Lời: chưa có") : wordShift == 0 ? Lang.S("Lời: bật") : Lang.S("Lời: ") + (wordShift > 0 ? Lang.S("trễ ") : Lang.S("sớm ")) + Num.S(Math.Abs(wordShift)).Replace('.', Lang.En ? '.' : ',') + Lang.S(" giây");
        }
        void NeedWords() { wordsDue = lyric && gaze && songNow != null && wordsFor != songNow; }

        // Asks once per song, only while the cover is being looked at, and once title and length have settled.
        void TickLyric(double now)
        {
            if (wordsDue && lyric && gaze && songNow != null && now > songAt + 1.5 && timeLen > 1 && w.IsVisible)
            {
                wordsDue = false; if (!test)
                {
                    string song = songNow; double len = timeLen; var mine = NowTrack;
                    ThreadPool.QueueUserWorkItem(delegate
                    {
                        List<LyricLine> l = null; if (mine != null) l = Tags.Words(mine); if (l == null) try { l = Lyrics.Find(song, len); } catch (WebException) { } catch (IOException) { } catch (ArgumentException) { } catch (InvalidOperationException) { }
                        w.Dispatcher.BeginInvoke((Action)delegate { WordsAre(song, l); });
                    });
                }
            }
            if (gaze && words != null) FollowWords(TimeNow(now), true);
        }

        void WordsAre(string song, List<LyricLine> l) { if (!lyric || song != songNow) return; words = l; wordsFor = song; ShowWords(); }

        // With words the cover moves to the left half; without them it stays in the middle.
        void ShowWords()
        {
            bool on = gaze && lyric && words != null && wordsFor == songNow && !gazeList; var list = F<StackPanel>("WordList"); list.Children.Clear(); wordAt = -2; F<ColumnDefinition>("GazeSide").Width = new GridLength(on || gazeList ? 1 : 0, GridUnitType.Star);
            wordShift = on ? shifts.Of(songNow) : 0; NameWords(); FitGaze(); if (!on) return;
            foreach (var x in words)
            {
                var line = x; var t = new TextBlock { Text = line.Text, FontSize = 30, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Padding = new Thickness(0, 9, 0, 9), Opacity = 0.35, Cursor = Cursors.Hand };
                t.MouseLeftButtonUp += delegate { if (timeLen > 1) SeekTo((line.At + wordShift) / timeLen); }; list.Children.Add(t);
            }
            LayWords(); NeedTrans();
        }

        void LayWords() { var c = F<Canvas>("GazeWords"); if (words == null || c.ActualWidth < 1) return; F<StackPanel>("WordList").Width = c.ActualWidth; wordsTall = c.ActualHeight; wordAt = -2; F<StackPanel>("WordList").UpdateLayout(); FollowWords(TimeNow(clock.Elapsed.TotalSeconds), false); }

        // The line being sung is bright and stays a little above the middle.
        void FollowWords(double at, bool glide)
        {
            var list = F<StackPanel>("WordList"); if (list.Children.Count == 0 || wordsTall < 1) return; int i = Lyrics.Index(words, at + 0.2 - wordShift); if (i == wordAt) return;
            for (int k = 0; k < list.Children.Count; k++) if (wordAt == -2 || k == i || k == wordAt) list.Children[k].BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(k == i ? 1 : 0.35, TimeSpan.FromSeconds(glide ? 0.3 : 0)));
            wordAt = i; var now = (FrameworkElement)list.Children[Math.Max(0, i)]; double y = wordsTall * 0.42 - now.TranslatePoint(new Point(0, now.ActualHeight / 2), list).Y;
            ((TranslateTransform)w.FindName("WordMove")).BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(y, TimeSpan.FromSeconds(glide ? 0.5 : 0)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        }
    }
}
