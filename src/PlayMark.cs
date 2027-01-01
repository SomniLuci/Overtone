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
        void Frame(object o, EventArgs e) { double now = clock.Elapsed.TotalSeconds; if (Pace.Light ? !Pace.Due(e) : now - last < 0.0155) return; double dt = now - last; last = now; if (!Step(dt)) Sleep(); } // at most about 60 pictures a second

        protected override void OnRender(DrawingContext d)
        {
            double cx = ActualWidth / 2, cy = ActualHeight / 2;
            for (int i = 0; i < N; i++) { double w = b[i], t = h[i] + w; d.DrawRoundedRectangle(Ink, null, new Rect(cx + x[i] - w / 2, cy - t / 2, w, t), w / 2, w / 2); }
        }
    }

    // The favourite button: a heart drawn in one stroke, a little open at its foot. When a song is liked the closed heart fills it from the middle and beats
    // twice or so; then it stands still.
    public class HeartMark : FrameworkElement
    {
        public static readonly DependencyProperty InkProperty = DependencyProperty.Register("Ink", typeof(Brush), typeof(HeartMark), new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender));
        public Brush Ink { get { return (Brush)GetValue(InkProperty); } set { SetValue(InkProperty, value); } }
        static readonly Geometry Line = Geometry.Parse("M9.9,12.1 C12.5,10 14.3,8 14.3,5.6 C14.3,3.6 12.9,2.2 11.1,2.2 C9.6,2.2 8.4,3.2 8,4.8 C7.6,3.2 6.4,2.2 4.9,2.2 C3.1,2.2 1.7,3.6 1.7,5.6 C1.7,8.7 4.6,11.3 8,13.8"), Whole = Geometry.Parse("M8,13.8 C11.4,11.3 14.3,8.7 14.3,5.6 C14.3,3.6 12.9,2.2 11.1,2.2 C9.6,2.2 8.4,3.2 8,4.8 C7.6,3.2 6.4,2.2 4.9,2.2 C3.1,2.2 1.7,3.6 1.7,5.6 C1.7,8.7 4.6,11.3 8,13.8 Z");

        bool liked, hooked; double beat, burst, full; readonly Stopwatch clock = Stopwatch.StartNew(); double last;
        public bool Liked { get { return liked; } set { if (liked == value) return; liked = value; Wake(); } }
        public void Burst() { if (!SystemParameters.ClientAreaAnimation) return; burst = 1; beat = 0; Wake(); }
        public HeartMark() { Width = 21; Height = 21; IsHitTestVisible = false; IsVisibleChanged += delegate { if (IsVisible) Wake(); else Sleep(); }; Unloaded += delegate { Sleep(); }; Loaded += delegate { Wake(); }; }

        public double Full { get { return full; } } // 0 = only the line, 1 = filled to the edge
        public double Size { get { return 1 + 0.2 * burst * Math.Sin(beat * 11); } }

        public bool Step(double dt)
        {
            dt = Math.Max(0, Math.Min(0.1, dt)); beat += dt; burst *= Math.Exp(-dt * 2.6); double to = liked ? 1 : 0; full += (to - full) * (1 - Math.Exp(-dt * 14));
            if (Math.Abs(to - full) < 0.02) full = to; if (burst < 0.01) burst = 0; InvalidateVisual(); return burst > 0 || full != to;
        }
        void Wake() { if (hooked || !IsVisible) return; hooked = true; last = clock.Elapsed.TotalSeconds; CompositionTarget.Rendering += Frame; }
        void Sleep() { if (!hooked) return; hooked = false; CompositionTarget.Rendering -= Frame; }
        void Frame(object o, EventArgs e) { double now = clock.Elapsed.TotalSeconds; if (Pace.Light ? !Pace.Due(e) : now - last < 0.0155) return; double dt = now - last; last = now; if (!Step(dt)) Sleep(); }

        protected override void OnRender(DrawingContext d)
        {
            double k = ActualWidth / 17; var pen = new Pen(Ink, 1.3) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
            d.PushTransform(new TranslateTransform(ActualWidth / 2, ActualHeight / 2)); d.PushTransform(new ScaleTransform(k * Size, k * Size)); d.PushTransform(new TranslateTransform(-8, -8));
            if (full < 1) d.DrawGeometry(null, pen, liked ? Whole : Line); if (full > 0) { d.PushTransform(new ScaleTransform(full, full, 8, 7.4)); d.DrawGeometry(Ink, pen, Whole); d.Pop(); }
            d.Pop(); d.Pop(); d.Pop();
        }
    }
}