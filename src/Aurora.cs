// Moving colour behind the window. Every patch stands for one of the seven regions of the graph: it lives above its own
// frequencies, swells and rises when the music has energy there, and drifts calmly when it is quiet. Colours come from the
// picture, the warm ones on the bass side and the cool ones on the treble side.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace EqGon
{
    public class Aurora : Canvas
    {
        public const int N = 7;
        class Patch { public Ellipse Shape; public GradientStop[] Stops; public ScaleTransform Size = new ScaleTransform(); public RotateTransform Turn = new RotateTransform(); public TranslateTransform At = new TranslateTransform(); public double Phase, Energy, Target, Peak = -120; }
        // Many stops along a smooth curve: with a few, the eye sees a ring at every bend.
        static readonly double[] Offset = Enumerable.Range(0, 13).Select(i => i / 12.0).ToArray(), Alpha = Offset.Select(o => { double s = Math.Pow(o, 1.4); return 1 - s * s * (3 - 2 * s); }).ToArray();

        // Very fine grain, one or two of the 256 steps up or down, that hides the edges between neighbouring steps of a wide gradient.
        public static Brush Grain(double dpi)
        {
            const int n = 256; var p = new byte[n * n * 4]; var r = new Random(7);
            for (int i = 0; i < p.Length; i += 4) { double v = r.NextDouble() + r.NextDouble() - 1; byte a = (byte)Math.Round(Math.Abs(v) * (v > 0 ? 3.4 : 5.2)), c = (byte)(v > 0 ? a : 0); p[i] = p[i + 1] = p[i + 2] = c; p[i + 3] = a; }
            var s = BitmapSource.Create(n, n, 96, 96, PixelFormats.Pbgra32, null, p, n * 4); s.Freeze(); var b = new ImageBrush(s) { TileMode = TileMode.Tile, ViewportUnits = BrushMappingMode.Absolute, Viewport = new Rect(0, 0, n / dpi, n / dpi) }; RenderOptions.SetBitmapScalingMode(b, BitmapScalingMode.NearestNeighbor); b.Freeze(); return b;
        }
        readonly Patch[] all = new Patch[N]; readonly SolidColorBrush ground = new SolidColorBrush(Color.FromRgb(18, 19, 24)); bool running; TimeSpan last;

        public Aurora()
        {
            ClipToBounds = true; IsHitTestVisible = false; Background = ground;
            for (int i = 0; i < N; i++)
            {
                var p = all[i] = new Patch { Phase = i * 2.4 }; var b = new RadialGradientBrush(); p.Stops = Offset.Select(o => new GradientStop(Colors.Transparent, o)).ToArray(); foreach (var s in p.Stops) b.GradientStops.Add(s);
                var g = new TransformGroup(); g.Children.Add(p.Size); g.Children.Add(p.Turn); g.Children.Add(p.At);
                p.Shape = new Ellipse { Width = 200, Height = 200, Fill = b, RenderTransform = g, Margin = new Thickness(-100, -100, 0, 0), RenderTransformOrigin = new Point(0.5, 0.5) }; Children.Add(p.Shape);
            }
            SizeChanged += delegate { Step(0); };
        }

        public double EnergyOf(int i) { return all[i].Energy; }
        public Color ColourOf(int i) { return all[i].Stops[0].Color; }

        public void Paint(Color[] colours, bool fade)
        {
            double r = colours.Average(c => (double)c.R), g = colours.Average(c => (double)c.G), b = colours.Average(c => (double)c.B); To(ground, SolidColorBrush.ColorProperty, Color.FromRgb((byte)(12 + r * 0.1), (byte)(12 + g * 0.1), (byte)(15 + b * 0.1)), fade);
            for (int i = 0; i < N; i++) { var c = colours[i * colours.Length / N]; for (int k = 0; k < Alpha.Length; k++) To(all[i].Stops[k], GradientStop.ColorProperty, Color.FromArgb((byte)(255 * Alpha[k]), c.R, c.G, c.B), fade); }
        }
        static void To(Animatable t, DependencyProperty p, Color c, bool fade) { if (fade) t.BeginAnimation(p, new ColorAnimation(c, TimeSpan.FromSeconds(1.6))); else { t.BeginAnimation(p, null); t.SetValue(p, c); } }

        // db: how loud each region is now. Each one is compared with its own recent peak, so quiet treble moves as much as loud bass.
        public void Hear(double[] db)
        {
            for (int i = 0; i < N; i++)
            {
                var p = all[i]; double v = db[db.Length == 1 ? 0 : i]; p.Peak = Math.Max(v, p.Peak - 0.1); // called 20 times a second: 2 dB/s
                p.Target = v < -75 ? 0 : Math.Max(0, Math.Min(1, (v - p.Peak + 13) / 13));
            }
        }

        public void Run(bool on)
        {
            if (on == running) return; running = on; last = TimeSpan.Zero; if (on) { Step(0); CompositionTarget.Rendering += Frame; } else CompositionTarget.Rendering -= Frame;
        }

        void Frame(object o, EventArgs a)
        {
            var now = ((RenderingEventArgs)a).RenderingTime; double dt = (now - last).TotalSeconds; if (dt < 0.024) return; last = now; Step(Math.Min(dt, 0.1));
        }

        public void Step(double dt)
        {
            double w = ActualWidth, h = ActualHeight; if (w < 1 || h < 1) return; double unit = Math.Sqrt(w * h) * 0.36 / 100;
            for (int i = 0; i < N; i++)
            {
                // bass is heavy: larger, slower to let go; treble is light and quick
                var p = all[i]; double t = i / (N - 1.0); p.Energy += (p.Target - p.Energy) * (1 - Math.Exp(-dt / (p.Target > p.Energy ? 0.09 : 0.75 - 0.35 * t))); double e = p.Energy, f = p.Phase += dt * (0.22 + 0.2 * t + 0.55 * e);
                double size = unit * (1.2 - 0.42 * t) * (0.86 + 0.44 * e); p.Size.ScaleX = size * (1.18 + 0.16 * Math.Sin(f * 0.7)); p.Size.ScaleY = size * (0.86 + 0.14 * Math.Cos(f * 0.9)); p.Turn.Angle = 40 * Math.Sin(f * 0.43 + i);
                p.At.X = w * ((i + 0.5) / N + 0.15 * Math.Sin(f * 0.61 + i * 1.7)); p.At.Y = h * (0.66 - 0.24 * e + 0.36 * Math.Sin(f * 0.47 + i * 2.6)); p.Shape.Opacity = 0.5 + 0.45 * e;
            }
        }

        // Up to five clearly different colours of a picture, lively but never bright, from warm to cool.
        public static Color[] Palette(BitmapSource s)
        {
            double k = 96.0 / Math.Max(s.PixelWidth, s.PixelHeight); var f = new FormatConvertedBitmap(new TransformedBitmap(s, new ScaleTransform(k, k)), PixelFormats.Bgr32, null, 0);
            int w = f.PixelWidth, h = f.PixelHeight; var p = new byte[w * h * 4]; f.CopyPixels(p, w * 4, 0); var box = new Dictionary<int, double[]>();
            for (int i = 0; i < p.Length; i += 4) { int key = p[i + 2] >> 4 << 8 | p[i + 1] >> 4 << 4 | p[i] >> 4; double[] q; if (!box.TryGetValue(key, out q)) box[key] = q = new double[4]; q[0] += p[i + 2]; q[1] += p[i + 1]; q[2] += p[i]; q[3]++; }
            var pool = box.Values.Where(q => q[3] > 1).Select(q => { double r = q[0] / q[3], g = q[1] / q[3], b = q[2] / q[3], hi = Math.Max(r, Math.Max(g, b)), lo = Math.Min(r, Math.Min(g, b)); return new { C = Fit(r, g, b), Score = Math.Pow(q[3], 0.4) * (0.12 + (hi - lo) / Math.Max(40, hi)) * Math.Min(1, hi / 60) }; }).OrderByDescending(x => x.Score).ToList();
            var got = new List<Color>(); double best = pool.Count > 0 ? pool[0].Score : 0;
            foreach (double far in new[] { 75.0, 45.0 }) foreach (var x in pool) { if (got.Count >= 5) break; if (x.Score > best * 0.12 && got.All(c => Apart(c, x.C) > far)) got.Add(x.C); }
            if (got.Count == 0) got.Add(Color.FromRgb(70, 74, 84)); if (got.Count == 1) got.Add(Color.FromRgb((byte)(got[0].R * 0.55), (byte)(got[0].G * 0.6), (byte)(got[0].B * 0.75)));
            return got.OrderByDescending(c => c.R - c.B + 0.25 * (c.G - c.B)).ToArray();
        }
        // The liveliest colour of a picture as a light accent that stands out on the dark window. false: the picture has no real colour.
        public static bool Accent(BitmapSource s, out Color c)
        {
            c = Palette(s).OrderByDescending(x => Math.Max(x.R, Math.Max(x.G, x.B)) - Math.Min(x.R, Math.Min(x.G, x.B))).First(); double hi = Math.Max(c.R, Math.Max(c.G, c.B)), lo = Math.Min(c.R, Math.Min(c.G, c.B)); if (hi - lo < 0.22 * hi) return false;
            double h = hi == c.R ? (c.G - c.B) / (hi - lo) : hi == c.G ? 2 + (c.B - c.R) / (hi - lo) : 4 + (c.R - c.G) / (hi - lo); c = Light(h * 60); return true;
        }
        // How colourful a picture is on the whole: 0 black and white, about 0.15 a muted drawing, 0.5 and more a bright poster.
        public static double Vivid(BitmapSource s)
        {
            double k = 64.0 / Math.Max(s.PixelWidth, s.PixelHeight); var f = new FormatConvertedBitmap(new TransformedBitmap(s, new ScaleTransform(k, k)), PixelFormats.Bgr32, null, 0); int w = f.PixelWidth, h = f.PixelHeight; var p = new byte[w * h * 4]; f.CopyPixels(p, w * 4, 0);
            double sum = 0, all = 0; for (int i = 0; i < p.Length; i += 4) { double hi = Math.Max(p[i], Math.Max(p[i + 1], p[i + 2])), lo = Math.Min(p[i], Math.Min(p[i + 1], p[i + 2])), n = 0.2 + hi / 255; sum += n * (hi - lo) / Math.Max(40, hi); all += n; } return all > 0 ? sum / all : 0;
        }
        // Any hue, all of them about equally bright (the brightness of the original teal).
        public static Color Light(double hue)
        {
            hue = ((hue % 360) + 360) % 360 / 60; Func<double, double> part = n => { double k = Math.Abs(((hue + n) % 6) - 3) - 1; return Math.Max(0, Math.Min(1, k)); }; double r = part(0), g = part(4), b = part(2);
            for (double white = 0.25; ; white += 0.01) { double R = 245 * (white + (1 - white) * r), G = 245 * (white + (1 - white) * g), B = 245 * (white + (1 - white) * b), y = 0.3 * R + 0.59 * G + 0.11 * B; if (y >= 172 || white > 0.95) { double m = Math.Min(1, 190 / y); return Color.FromRgb((byte)(R * m), (byte)(G * m), (byte)(B * m)); } }
        }

        static double Apart(Color a, Color b) { int r = a.R - b.R, g = a.G - b.G, l = a.B - b.B; return Math.Sqrt(r * r + g * g + l * l); }
        // same hue, a little richer, brought to a middle brightness that white text still stands out on
        static Color Fit(double r, double g, double b)
        {
            double y = 0.3 * r + 0.59 * g + 0.11 * b; r = Math.Max(0, y + (r - y) * 1.35); g = Math.Max(0, y + (g - y) * 1.35); b = Math.Max(0, y + (b - y) * 1.35); y = Math.Max(1, 0.3 * r + 0.59 * g + 0.11 * b);
            double m = Math.Min(Math.Max(58, Math.Min(92, y)) / y, 225 / Math.Max(1, Math.Max(r, Math.Max(g, b)))); return Color.FromRgb((byte)(r * m), (byte)(g * m), (byte)(b * m));
        }
    }
}