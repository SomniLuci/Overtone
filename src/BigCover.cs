// The cover of the song playing, large at the foot of the left column, while the library beside it goes on working. It stays as it was left.
using System;
using System.IO;
using System.Threading;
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
        bool big; object bigOf; double bigSide, bigShape = 1; // bigShape: width over height of the cover, which is shown whole

        void WireBig()
        {
            var box = F<Grid>("BigBox"); var tools = F<Border>("BigTools"); Action<double> show = v => tools.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(v, TimeSpan.FromSeconds(0.15)));
            box.MouseEnter += delegate { show(1); }; box.MouseLeave += delegate { show(0); }; box.Cursor = Cursors.Hand; box.MouseLeftButtonUp += delegate { SetBig(false); };
            F<Button>("BigOff").Click += delegate { SetBig(false); }; F<Button>("BigGaze").Click += delegate { LookAtCover(); };
            F<Border>("MusicNav").SizeChanged += delegate { FitBig(); }; w.SizeChanged += delegate { FitBig(); };
        }

        void SetBig(bool on)
        {
            if (big == on) return; big = on; bigOf = null; TickBig(); SaveState(); var box = F<Grid>("BigBox"); if (!on || box.Visibility != Visibility.Visible || !SystemParameters.ClientAreaAnimation) return;
            var s = new ScaleTransform(1, 1); box.RenderTransform = s; var a = new DoubleAnimation(54 / Math.Max(54, bigSide), 1, TimeSpan.FromSeconds(0.28)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } }; s.BeginAnimation(ScaleTransform.ScaleXProperty, a); s.BeginAnimation(ScaleTransform.ScaleYProperty, a); // it grows out of the small one
        }

        // From edge to edge of the column, which gets a little wider in a large window, but never at the cost of the places above it.
        void FitBig()
        {
            bool on = F<Grid>("BigBox").Visibility == Visibility.Visible; double wide = on ? Math.Max(248, Math.Min(380, w.ActualWidth * 0.15)) : 248; var col = F<Grid>("Music").ColumnDefinitions[0]; if (Math.Abs(col.Width.Value - wide) > 0.5) col.Width = new GridLength(wide); if (!on) return;
            double room = F<Border>("MusicNav").ActualHeight - F<Border>("MusicNav").Padding.Top - 46 - F<ListBox>("NavMain").ActualHeight - 130; room = Math.Max(96, room); bigSide = Math.Floor(Math.Min(wide, room * bigShape)); double tall = Math.Round(bigSide / bigShape); var b = F<Grid>("BigBox"); if (b.Width != bigSide) b.Width = bigSide; if (b.Height != tall) b.Height = tall;
        }

        // Called often: does something only when another song or another cover is there.
        void TickBig()
        {
            object of = !big || !music ? null : (object)NowTrack ?? cover; var box = F<Grid>("BigBox"); if (of == null && big && !music) return;
            var v = of != null ? Visibility.Visible : Visibility.Collapsed; if (box.Visibility != v) { box.Visibility = v; F<Border>("NowBox").Visibility = of != null ? Visibility.Collapsed : Visibility.Visible; w.UpdateLayout(); FitBig(); }
            if (of == null) { if (bigOf != null) { bigOf = null; F<Border>("BigArt").Background = null; F<Border>("BigArt").Child = null; } return; }
            if (of == bigOf) return; bigOf = of; var t = of as Track; var shown = of as BitmapSource;
            ThreadPool.QueueUserWorkItem(delegate
            {
                BitmapSource s = null; try { if (t != null) { var raw = thumbs.Raw(t); if (raw != null) { var i = new BitmapImage(); i.BeginInit(); i.CacheOption = BitmapCacheOption.OnLoad; i.StreamSource = new MemoryStream(raw); i.DecodePixelWidth = 800; i.EndInit(); i.Freeze(); s = Backdrop.Trim(i); } } else s = Backdrop.Trim(Backdrop.Original(shown)); } catch (Exception) { } // a cover that cannot be read counts as none
                w.Dispatcher.BeginInvoke((Action)delegate { if (bigOf != of) return; var art = F<Border>("BigArt"); if (s == null) { art.Background = null; art.Child = null; } else { bigShape = (double)s.PixelWidth / s.PixelHeight; FitBig(); Swap(art, Backdrop.Fill(s), art.Background != null); } });
            });
        }
    }
}