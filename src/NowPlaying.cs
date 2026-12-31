// The cover of the song that is playing, as the player itself hands it to Windows (the same one the volume flyout shows).
// Works for any app that reports there: Apple Music, Spotify, browsers. Nothing is stored or sent anywhere.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows.Automation;
using Windows.Foundation;
using Windows.Media.Control;
using Windows.Storage.Streams;

namespace EqGon
{
    public class NowPlaying
    {
        readonly Action<byte[]> changed; readonly Action<string> named; readonly Action<int> state; readonly AutoResetEvent wake = new AutoResetEvent(false); static volatile string lastApp; volatile Thread worker; public volatile bool Active = true;
        // changed: called on a background thread with the new cover, or null when the song has none.
        public NowPlaying(Action<byte[]> changed, Action<string> named = null, Action<int> state = null) { this.changed = changed; this.named = named; this.state = state; } // named: the song itself, see Songs. state: 0 no player, 1 paused, 2 playing

        public void Start() { if (worker != null) return; var t = new Thread(Run) { IsBackground = true, Priority = ThreadPriority.BelowNormal }; worker = t; t.Start(); }
        public void Stop() { worker = null; }

        void Run()
        {
            string song = null; byte[] cover = null; int looks = 0, was = -1; bool told = false;
            while (worker == Thread.CurrentThread)
            {
                if (Active)
                {
                    try
                    {
                        // Players often give the title first and the cover a moment later, or the old cover for a second, so look again a few times.
                        if (state != null) { int st = State(); if (st != was && worker == Thread.CurrentThread) { was = st; state(st); } if (Time != null) { double at, len; bool can; if (Timeline(out at, out len, out can) && worker == Thread.CurrentThread) Time(at, len, can); } }
                        byte[] c; string s = Look(looks > 0 ? null : song, out c) ?? song;
                        if (s != song) { song = s; looks = 5; if (named != null && worker == Thread.CurrentThread) named(s); }
                        if (looks > 0 && s != null)
                        {
                            looks--;
                            if (c != null && (cover == null || !c.SequenceEqual(cover))) { cover = c; told = true; if (worker == Thread.CurrentThread) changed(c); }
                            else if (c == null && looks == 0 && (cover != null || !told)) { cover = null; told = true; if (worker == Thread.CurrentThread) changed(null); }
                        }
                    }
                    catch (TypeLoadException) { return; } // Windows older than 1809
                    catch (Exception) { } // a player closing in the middle of a question; ask again next time
                }
                wake.WaitOne(looks > 0 ? 700 : 1500);
            }
        }

        // The song playing now, and its cover unless the song is the one already known. Nothing playing: null, so the last cover stays.
        public static string Look(string known, out byte[] cover)
        {
            cover = null; var m = Wait(GlobalSystemMediaTransportControlsSessionManager.RequestAsync()); var all = new List<GlobalSystemMediaTransportControlsSession>(); var now = Other(m.GetCurrentSession());
            if (now != null) all.Add(now); all.AddRange(m.GetSessions().Where(x => Other(x) != null));
            var s = all.FirstOrDefault(x => x.GetPlaybackInfo().PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing); if (s == null && known == null) s = now; if (s == null) return known; // at the start a paused song will do
            var p = Wait(s.TryGetMediaPropertiesAsync()); if (string.IsNullOrEmpty(p.Title) && p.Thumbnail == null) return known; string song = s.SourceAppUserModelId + "\n" + p.Title + "\n" + p.Artist + "\n" + p.AlbumTitle; if (song == known || p.Thumbnail == null) return song;
            using (var r = Wait(p.Thumbnail.OpenReadAsync()))
            {
                if (r.Size == 0 || r.Size > 20000000) return song;
                using (var d = new DataReader(r.GetInputStreamAt(0)))
                {
                    var l = d.LoadAsync((uint)r.Size); for (int i = 0; i < 300 && l.Status == AsyncStatus.Started; i++) Thread.Sleep(10);
                    if (l.Status != AsyncStatus.Completed) return song; var b = new byte[l.GetResults()]; d.ReadBytes(b); cover = b;
                }
            }
            return song;
        }

        // The app's own player reports to Windows too; that one is known already.
        static GlobalSystemMediaTransportControlsSession Other(GlobalSystemMediaTransportControlsSession s) { return s == null || new[] { "overtone", "kensi" }.Any(n => s.SourceAppUserModelId.IndexOf(n, StringComparison.OrdinalIgnoreCase) >= 0) ? null : s; }
        static bool Plays(GlobalSystemMediaTransportControlsSession s) { return s.GetPlaybackInfo().PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing; }
        // The player the buttons work on: the one playing, else the one that played last, else the one Windows prefers.
        static GlobalSystemMediaTransportControlsSession Player()
        {
            var m = Wait(GlobalSystemMediaTransportControlsSessionManager.RequestAsync()); var now = Other(m.GetCurrentSession()); var all = m.GetSessions().Where(x => Other(x) != null).ToList(); if (now != null) all.Insert(0, now);
            var s = all.FirstOrDefault(Plays); if (s != null) lastApp = s.SourceAppUserModelId; return s ?? all.FirstOrDefault(x => x.SourceAppUserModelId == lastApp) ?? now;
        }
        public static int State() { var s = Player(); return s == null ? 0 : Plays(s) ? 2 : 1; }

        // Position and length of the song in seconds, and whether the player lets others move it. Called on the background thread.
        public Action<double, double, bool> Time;
        public static bool Timeline(out double at, out double len, out bool can)
        {
            at = len = 0; can = false; var s = Player(); if (s == null) return false; var t = s.GetTimelineProperties(); var i = s.GetPlaybackInfo(); if (t == null) return false;
            len = (t.EndTime - t.StartTime).TotalSeconds; double rate = i.PlaybackRate ?? 1; at = Now((t.Position - t.StartTime).TotalSeconds, (DateTimeOffset.UtcNow - t.LastUpdatedTime).TotalSeconds, rate, Plays(s), len); can = len > 1 && i.Controls.IsPlaybackPositionEnabled; return true;
        }
        // Players report the position only now and then; from there on it is counted.
        public static double Now(double at, double age, double rate, bool plays, double len) { if (plays && age > 0 && age < 86400) at += age * (rate > 0 ? rate : 1); return Math.Max(0, Math.Min(Math.Max(0, len), at)); }

        // Apple Music refuses to be moved through Windows, but the bar in its own window can be set by accessibility tools. It counts in seconds.
        public static bool IsApple(string app) { return app != null && app.StartsWith("AppleInc.AppleMusic", StringComparison.OrdinalIgnoreCase); }
        public static System.Windows.Automation.RangeValuePattern AppleBar()
        {
            var all = System.Diagnostics.Process.GetProcessesByName("AppleMusic");
            for (int i = 0; i < 8 && all.Length > 0; i++) // the first question often comes back empty while the app builds its answer
            {
                foreach (var p in all)
                    foreach (AutomationElement w in AutomationElement.RootElement.FindAll(TreeScope.Children, new PropertyCondition(AutomationElement.ProcessIdProperty, p.Id)))
                    {
                        var e = w.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, "LCDScrubber")); object o; if (e != null && e.TryGetCurrentPattern(RangeValuePattern.Pattern, out o)) return (RangeValuePattern)o;
                    }
                Thread.Sleep(200);
            }
            return null;
        }
        static bool AppleSeek(double to) { var b = AppleBar(); if (b == null || b.Current.IsReadOnly || b.Current.Maximum <= 1) return false; b.SetValue(Math.Max(b.Current.Minimum, Math.Min(b.Current.Maximum - 1, to))); return true; }

        public void Seek(double to, Action failed)
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                bool ok = false; try { var s = Player(); ok = s != null && IsApple(s.SourceAppUserModelId) ? AppleSeek(to) : s != null && Wait(s.TryChangePlaybackPositionAsync((s.GetTimelineProperties().StartTime + TimeSpan.FromSeconds(to)).Ticks)); } catch (Exception) { } // the player may close at any moment
                if (!ok) failed(); Thread.Sleep(400); wake.Set();
            });
        }

        // what: -1 previous, 0 play or pause, 1 next. failed is called on a background thread when the player does not take it.
        public void Press(int what, Action failed)
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                bool ok = false; try { var s = Player(); ok = s != null && Wait(what < 0 ? s.TrySkipPreviousAsync() : what > 0 ? s.TrySkipNextAsync() : Plays(s) ? s.TryPauseAsync() : s.TryPlayAsync()); } catch (Exception) { } // the player may close at any moment
                if (!ok) failed(); Thread.Sleep(150); wake.Set();
            });
        }

        static T Wait<T>(IAsyncOperation<T> o)
        {
            for (int i = 0; i < 300 && o.Status == AsyncStatus.Started; i++) Thread.Sleep(10);
            if (o.Status != AsyncStatus.Completed) throw new TimeoutException(); return o.GetResults();
        }
    }
}