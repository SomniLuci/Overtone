// The play button: five EQ bars. They dance while music plays, gather into the two pause strokes under the mouse, and settle into the
// app's icon (bars that get shorter, read as a play button) while it is paused. The dance is made up here; no sound is listened to.
using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Media;

namespace EqGon
{
    public class PlayMark : FrameworkElement
    {
        public static readonly DependencyProperty InkProperty = DependencyProperty.Register("Ink", typeof(Brush), typeof(PlayMark), new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender));
        public Brush Ink { get { return (Brush)GetValue(InkProperty); } set { SetValue(InkProperty, value); } }

        const int N = 5; readonly double[] x = new double[N], h = new double[N], b = new double[N]; // middle, height and width of each bar
        bool playing, hover, hooked; double beat; readonly Stopwatch clock = Stopwatch.StartNew(); double last;
        public bool Playing { get { return playing; } set { if (playing == value) return; playing = value; Wake(); } }
        public bool Hover { get { return hover; } set { if (hover == value) return; hover = value; Wake(); } }

        public PlayMark() { Width = Height = 34; IsHitTestVisible = false; Settle(); IsVisibleChanged += delegate { if (IsVisible) Wake(); else Sleep(); }; Unloaded += delegate { Sleep(); }; Loaded += delegate { Wake(); }; }

        // Where a bar wants to be right now.
        void Want(int i, out double wx, out double wh, out double wb)
        {
            if (!playing) { int k = Math.Min(i, 3); wx = -9.2 + 6.6 * k; wh = k == 3 ? 0 : 23 - 8.5 * k; wb = 4; return; } // the last two share the dot
            if (hover) { wx = i < 3 ? -4.6 : 4.6; wh = 15; wb = 5; return; }
            wx = (i - 2) * 6; wb = 3.2; double t = SystemParameters.ClientAreaAnimation ? beat : 0; // still when Windows is set to show no animations
            double s = 0.5 + 0.28 * Math.Sin(t * (5.1 + i * 0.83) + i * 1.9) + 0.22 * Math.Sin(t * (8.7 - i * 0.61) + i * 2.7); wh = 4 + s * (i == 0 || i == N - 1 ? 13 : 21);
        }

        void Settle() { for (int i = 0; i < N; i++) Want(i, out x[i], out h[i], out b[i]); }

        // Moves on by so many seconds; true while something still moves.
        public bool Step(double dt)
        {
            dt = Math.Max(0, Math.Min(0.1, dt)); beat += dt; double k = 1 - Math.Exp(-dt * 13), left = 0;
            for (int i = 0; i < N; i++) { double wx, wh, wb; Want(i, out wx, out wh, out wb); x[i] += (wx - x[i]) * k; h[i] += (wh - h[i]) * k; b[i] += (wb - b[i]) * k; left = Math.Max(left, Math.Max(Math.Abs(wx - x[i]), Math.Abs(wh - h[i]))); }
            bool more = (playing && !hover && SystemParameters.ClientAreaAnimation) || left > 0.03; if (!more) Settle(); InvalidateVisual(); return more;
        }

        void Wake() { if (hooked || !IsVisible) return; hooked = true; last = clock.Elapsed.TotalSeconds; CompositionTarget.Rendering += Frame; }
        void Sleep() { if (!hooked) return; hooked = false; CompositionTarget.Rendering -= Frame; }
        void Frame(object o, EventArgs e) { double now = clock.Elapsed.TotalSeconds; if (now - last < 0.0155) return; double dt = now - last; last = now; if (!Step(dt)) Sleep(); } // at most about 60 pictures a second

        protected override void OnRender(DrawingContext d)
        {
            double cx = ActualWidth / 2, cy = ActualHeight / 2;
            for (int i = 0; i < N; i++) { double w = b[i], t = h[i] + w; d.DrawRoundedRectangle(Ink, null, new Rect(cx + x[i] - w / 2, cy - t / 2, w, t), w / 2, w / 2); }
        }
    }

    // The favourite button: a heart made of EQ bars. A wave runs through it for about two seconds when the song is liked; otherwise it stands still.
    public class HeartMark : FrameworkElement
    {
        public static readonly DependencyProperty InkProperty = DependencyProperty.Register("Ink", typeof(Brush), typeof(HeartMark), new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender));
        public Brush Ink { get { return (Brush)GetValue(InkProperty); } set { SetValue(InkProperty, value); } }
        static readonly double[] Top = { 6.6, 4, 4, 6.6, 4, 4, 6.6 }, End = { 9.6, 12.6, 15.2, 17.8, 15.2, 12.6, 9.6 };

        bool liked, hooked; double beat, burst, wide = 1.4; readonly Stopwatch clock = Stopwatch.StartNew(); double last;
        public bool Liked { get { return liked; } set { if (liked == value) return; liked = value; Wake(); } }
        public void Burst() { if (!SystemParameters.ClientAreaAnimation) return; burst = 1; beat = 0; Wake(); }
        public HeartMark() { Width = 21; Height = 21; IsHitTestVisible = false; IsVisibleChanged += delegate { if (IsVisible) Wake(); else Sleep(); }; Unloaded += delegate { Sleep(); }; Loaded += delegate { Wake(); }; }

        // Upper and lower end of a bar at this moment.
        public void Bar(int i, out double top, out double end) { double s = Math.Sin(beat * 6 - Math.Abs(i - 3) * 1.05) * burst * 2.4; top = Top[i] - s; end = End[i] + s * 0.8; if (end < top + 0.6) { double m = (top + end) / 2; top = m - 0.3; end = m + 0.3; } }

        public bool Step(double dt)
        {
            dt = Math.Max(0, Math.Min(0.1, dt)); beat += dt; burst *= Math.Exp(-dt * 1.7); double w = liked ? 2.2 : 1.4; wide += (w - wide) * (1 - Math.Exp(-dt * 12));
            bool more = burst > 0.01 || Math.Abs(w - wide) > 0.01; if (!more) { burst = 0; wide = w; } InvalidateVisual(); return more;
        }
        void Wake() { if (hooked || !IsVisible) return; hooked = true; last = clock.Elapsed.TotalSeconds; CompositionTarget.Rendering += Frame; }
        void Sleep() { if (!hooked) return; hooked = false; CompositionTarget.Rendering -= Frame; }
        void Frame(object o, EventArgs e) { double now = clock.Elapsed.TotalSeconds; if (now - last < 0.0155) return; double dt = now - last; last = now; if (!Step(dt)) Sleep(); }

        protected override void OnRender(DrawingContext d) { for (int i = 0; i < 7; i++) { double a, b; Bar(i, out a, out b); d.DrawRoundedRectangle(Ink, null, new Rect(1.5 + 3 * i - wide / 2, a - wide / 2, wide, b - a + wide), wide / 2, wide / 2); } }
    }
}