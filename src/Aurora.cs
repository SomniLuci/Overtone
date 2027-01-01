// Moving colour behind the window. Every patch stands for one of the seven regions of the graph: it lives above its own
// frequencies, swells and rises when the music has energy there, and drifts calmly when it is quiet. Colours come from the
// picture, the warm ones on the bass side and the cool ones on the treble side.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;

namespace EqGon
{
    public class SmoothEffect : ShaderEffect
    {
        static DependencyProperty In(string name, int at, SamplingMode how) { return RegisterPixelShaderSamplerProperty(name, typeof(SmoothEffect), at, how); }
        public static readonly DependencyProperty InputProperty = In("Input", 0, SamplingMode.Auto), HighProperty = In("High", 1, SamplingMode.NearestNeighbor), LowProperty = In("Low", 2, SamplingMode.NearestNeighbor), NoiseProperty = In("Noise", 3, SamplingMode.NearestNeighbor);
        public static readonly DependencyProperty TilesProperty = DependencyProperty.Register("Tiles", typeof(Point), typeof(SmoothEffect), new UIPropertyMetadata(new Point(1, 1), PixelShaderConstantCallback(0))), ForceProperty = DependencyProperty.Register("Force", typeof(double), typeof(SmoothEffect), new UIPropertyMetadata(1.6 / 255, PixelShaderConstantCallback(1)));
        public Point Tiles { get { return (Point)GetValue(TilesProperty); } set { SetValue(TilesProperty, value); } } static PixelShader code; static ImageBrush noise;
        public SmoothEffect(ImageSource high, ImageSource low)
        {
            if (code == null) { var c = new PixelShader(); using (var s = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("smooth.ps")) c.SetStreamSource(s); c.Freeze(); code = c; noise = new ImageBrush(Noise()); noise.Freeze(); }
            PixelShader = code; SetValue(HighProperty, new ImageBrush(high)); SetValue(LowProperty, new ImageBrush(low)); SetValue(NoiseProperty, noise); foreach (var p in new[] { InputProperty, HighProperty, LowProperty, NoiseProperty, TilesProperty, ForceProperty }) UpdateShaderValue(p);
        }
        public const int Side = 256;
        static BitmapSource Noise() { var p = new byte[Side * Side * 4]; var r = new Random(7); for (int i = 0; i < p.Length; i++) p[i] = (byte)Math.Round((r.NextDouble() + r.NextDouble()) * 127.5); var s = BitmapSource.Create(Side, Side, 96, 96, PixelFormats.Bgr32, null, p, Side * 4); s.Freeze(); return s; }
    }

    // A wide soft picture, known to a small part of a level at 160 x 90 points and stretched over the element.
    public class Smooth : FrameworkElement
    {
        public const int W = 160, H = 90; public readonly float[] Px = new float[W * H * 3]; // red, green, blue, 0 to 255
        readonly WriteableBitmap high = New(), low = New(); readonly byte[] a = new byte[W * H * 4], b = new byte[W * H * 4]; readonly SmoothEffect fx;
        static WriteableBitmap New() { return new WriteableBitmap(W, H, 96, 96, PixelFormats.Bgr32, null); }
        public Smooth() { IsHitTestVisible = false; Effect = fx = new SmoothEffect(high, low); SizeChanged += delegate { Fit(); }; Loaded += delegate { Fit(); }; }
        void Fit() { var s = PresentationSource.FromVisual(this); double k = s == null ? 1 : s.CompositionTarget.TransformToDevice.M11; fx.Tiles = new Point(ActualWidth * k / SmoothEffect.Side, ActualHeight * k / SmoothEffect.Side); }
        protected override void OnRender(DrawingContext d) { d.DrawRectangle(Brushes.Black, null, new Rect(RenderSize)); }
        public BitmapSource Now() { var s = BitmapSource.Create(W, H, 96, 96, PixelFormats.Bgr32, null, a, W * 4); s.Freeze(); return s; }
        protected void Put()
        {
            for (int i = 0, o = 0; i < Px.Length; i += 3, o += 4) for (int c = 0; c < 3; c++) { float v = Px[i + 2 - c]; int f = v <= 0 ? 0 : v >= 254.99f ? 65279 : (int)(v * 256); a[o + c] = (byte)(f >> 8); b[o + c] = (byte)f; }
            var all = new Int32Rect(0, 0, W, H); high.WritePixels(all, a, W * 4, 0); low.WritePixels(all, b, W * 4, 0);
        }
    }

    // The colours of a picture where they are in it, standing still.
    public class StillColours : Smooth
    {
        float[] from, to; double at = 1; bool runs; TimeSpan last;
        // s: small and soft already, but in whole levels; spread a little more it gets back what lies between them.
        public void Show(BitmapSource s, Color under, double share, bool fade)
        {
            int w = s.PixelWidth, h = s.PixelHeight; var p = new byte[w * h * 4]; new FormatConvertedBitmap(s, PixelFormats.Bgr32, null, 0).CopyPixels(p, w * 4, 0); var q = new float[W * H * 3]; double[] un = { under.R, under.G, under.B };
            for (int y = 0; y < H; y++) for (int x = 0; x < W; x++)
            {
                double fx = (x + 0.5) * w / W - 0.5, fy = (y + 0.5) * h / H - 0.5; int cx = (int)Math.Round(fx), cy = (int)Math.Round(fy), R = Math.Max(4, Math.Max(w, h) / 25); double sum = 0, r = 0, g = 0, b = 0;
                for (int v = cy - R; v <= cy + R; v += 2) for (int u = cx - R; u <= cx + R; u += 2) { double du = (u - fx) / R, dv = (v - fy) / R, k = 1 - du * du - dv * dv; if (k <= 0) continue; k *= k; int i = (Math.Max(0, Math.Min(h - 1, v)) * w + Math.Max(0, Math.Min(w - 1, u))) * 4; sum += k; b += k * p[i]; g += k * p[i + 1]; r += k * p[i + 2]; }
                int o = (y * W + x) * 3; q[o] = (float)(r / sum * share + un[0] * (1 - share)); q[o + 1] = (float)(g / sum * share + un[1] * (1 - share)); q[o + 2] = (float)(b / sum * share + un[2] * (1 - share));
            }
            fade &= to != null && IsVisible; from = (float[])Px.Clone(); to = q; at = fade ? 0 : 1; Mix(); if (fade && !runs) { runs = true; last = TimeSpan.Zero; CompositionTarget.Rendering += Frame; }
        }
        void Mix() { float k = (float)(at * at * (3 - 2 * at)); for (int i = 0; i < Px.Length; i++) Px[i] = from[i] + (to[i] - from[i]) * k; Put(); }
        void Frame(object o, EventArgs e) { var now = ((RenderingEventArgs)e).RenderingTime; double dt = (now - last).TotalSeconds; if (dt < 0.024) return; at = Math.Min(1, at + (last == TimeSpan.Zero ? 0.02 : Math.Min(dt, 0.1)) / 1.2); last = now; Mix(); if (at >= 1) { runs = false; CompositionTarget.Rendering -= Frame; } }
    }

    public class Aurora : Smooth
    {
        public const int N = 7;
        class Patch { public double Phase, Energy, Mid, Drift, Target, Peak = -120; public double[] Now = new double[3], Was = new double[3], Goal = new double[3]; }
        // How strong a patch is from its middle (0) to its edge (1): one smooth curve without a bend anywhere.
        static readonly float[] Fall = Enumerable.Range(0, 514).Select(i => { double s = Math.Pow(Math.Min(1, i / 512.0), 1.4); return (float)(1 - s * s * (3 - 2 * s)); }).ToArray();
        readonly Patch[] all = new Patch[N]; readonly Patch ground = new Patch { Now = new double[] { 18, 19, 24 } }; double faded = 1; bool running; TimeSpan last;

        public Aurora() { for (int i = 0; i < N; i++) all[i] = new Patch { Phase = i * 2.4 }; SizeChanged += delegate { Step(0); }; }

        public double EnergyOf(int i) { return all[i].Energy; }
        public Color ColourOf(int i) { var c = all[i].Goal; return Color.FromRgb((byte)c[0], (byte)c[1], (byte)c[2]); }

        public bool Day; // pale patches on a pale ground
        public void Paint(Color[] colours, bool fade)
        {
            double r = colours.Average(c => (double)c.R), g = colours.Average(c => (double)c.G), b = colours.Average(c => (double)c.B); if (Day) To(ground, 212 + r * 0.14, 209 + g * 0.14, 201 + b * 0.14); else To(ground, 12 + r * 0.1, 12 + g * 0.1, 15 + b * 0.1);
            for (int i = 0; i < N; i++) { var c = colours[i * colours.Length / N]; To(all[i], c.R, c.G, c.B); } faded = fade && running ? 0 : 1; Step(0);
        }
        static void To(Patch p, double r, double g, double b) { p.Was = (double[])p.Now.Clone(); p.Goal = new[] { r, g, b }; }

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

        public Action<double> Ticked; // what moves along with the colours, in the same picture
        void Frame(object o, EventArgs a)
        {
            var now = ((RenderingEventArgs)a).RenderingTime; double dt = (now - last).TotalSeconds; if (Pace.Light ? !Pace.Due(a) : dt < 0.0145) return; last = now; dt = Math.Min(dt, 0.1); Step(dt); if (Ticked != null) Ticked(dt); // about 60 pictures a second
        }

        public void Step(double dt)
        {
            double w = ActualWidth, h = ActualHeight; if (w < 1 || h < 1) return; double unit = Math.Sqrt(w * h) * 0.36, pace = Day ? 1.9 : 1, roam = Day ? 0.24 : 0.15; // by day the patches are fainter, so they travel further and faster to be seen at all
            faded = Math.Min(1, faded + dt / 1.6);
            foreach (var p in all.Concat(new[] { ground })) if (p.Goal != null) for (int c = 0; c < 3; c++) p.Now[c] = p.Was[c] + (p.Goal[c] - p.Was[c]) * faded; for (int i = 0; i < Px.Length; i++) Px[i] = (float)ground.Now[i % 3];
            for (int i = 0; i < N; i++)
            {
                // bass is heavy: larger, slower to let go; treble is light and quick
                var p = all[i]; double t = i / (N - 1.0); p.Mid += (p.Target - p.Mid) * (1 - Math.Exp(-dt / (p.Target > p.Mid ? 0.16 : 0.6 - 0.2 * t))); p.Energy += (p.Mid - p.Energy) * (1 - Math.Exp(-dt / 0.2)); p.Drift += (p.Energy - p.Drift) * (1 - Math.Exp(-dt / 1.5)); // twice smoothed, so it starts and stops softly, like breath; the drifting does not hurry with every beat
                double e = p.Energy, f = p.Phase += dt * pace * (0.22 + 0.2 * t + 0.55 * p.Drift);
                double size = unit * (1.2 - 0.42 * t) * (0.86 + 0.44 * e); Lay(p.Now, 0.5 + 0.45 * e, w, h, w * ((i + 0.5) / N + roam * Math.Sin(f * 0.61 + i * 1.7)), h * (0.66 - 0.24 * e + 0.36 * Math.Sin(f * 0.47 + i * 2.6)), size * (1.18 + 0.16 * Math.Sin(f * 0.7)), size * (0.86 + 0.14 * Math.Cos(f * 0.9)), 40 * Math.Sin(f * 0.43 + i) * Math.PI / 180);
            }
            Put();
        }

        // One oval patch over what is there. x, y: its middle; rx, ry: its reach; turn: how far it is turned.
        void Lay(double[] colour, double strong, double w, double h, double x, double y, double rx, double ry, double turn)
        {
            double sx = w / W, sy = h / H, far = Math.Max(rx, ry), cos = Math.Cos(turn), sin = Math.Sin(turn); int x0 = Math.Max(0, (int)((x - far) / sx)), x1 = Math.Min(W - 1, (int)((x + far) / sx)), y0 = Math.Max(0, (int)((y - far) / sy)), y1 = Math.Min(H - 1, (int)((y + far) / sy)); float r = (float)colour[0], g = (float)colour[1], b = (float)colour[2], k = (float)strong, du = (float)(sx * cos / rx), dv = (float)(-sx * sin / ry);
            for (int j = y0; j <= y1; j++)
            {
                double px = (x0 + 0.5) * sx - x, py = (j + 0.5) * sy - y; float u = (float)((px * cos + py * sin) / rx), v = (float)((py * cos - px * sin) / ry); int o = (j * W + x0) * 3;
                for (int i = x0; i <= x1; i++, o += 3, u += du, v += dv) { float d = u * u + v * v; if (d >= 1) continue; float at = (float)Math.Sqrt(d) * 512; int n = (int)at; float q = (Fall[n] + (Fall[n + 1] - Fall[n]) * (at - n)) * k; Px[o] += (r - Px[o]) * q; Px[o + 1] += (g - Px[o + 1]) * q; Px[o + 2] += (b - Px[o + 2]) * q; }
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