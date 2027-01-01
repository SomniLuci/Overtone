// The line of light around the graph: white on one side, through the colour of the cover, to nearly black on the other, slowly going round.
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace EqGon
{
    public class Rim : Border
    {
        public const double Round = 22; // seconds for one time round
        static readonly double[] at = { 0, 0.16, 0.36, 0.6, 0.8, 1 };
        readonly LinearGradientBrush brush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) }; readonly RotateTransform turn = new RotateTransform(90, 0.5, 0.5);

        public Rim()
        {
            IsHitTestVisible = false; CornerRadius = new CornerRadius(12); BorderThickness = new Thickness(2); foreach (double a in at) brush.GradientStops.Add(new GradientStop(Colors.White, a)); brush.RelativeTransform = turn; BorderBrush = brush;
        }

        public double Angle { get { return turn.Angle; } }
        public void Step(double dt) { if (Visibility == Visibility.Visible) turn.Angle = (turn.Angle + dt * 360 / Round) % 360; }

        public void Paint(Color c)
        {
            Func<double, double, Color> mix = (to, k) => Color.FromRgb((byte)(c.R + (to - c.R) * k), (byte)(c.G + (to - c.G) * k), (byte)(c.B + (to - c.B) * k));
            var all = new[] { mix(255, 0.92), mix(255, 0.55), c, mix(0, 0.3), mix(0, 0.88), mix(0, 0.5) }; for (int i = 0; i < all.Length; i++) brush.GradientStops[i].Color = all[i];
        }
    }
}