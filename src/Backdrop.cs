// The picture behind the graph. Works on its own copy; the user's own file is only read.
using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace EqGon
{
    public static class Backdrop
    {
        public static readonly string[] Types = { ".jpg", ".jpeg", ".png", ".bmp", ".webp", ".gif", ".tif", ".tiff", ".heic", ".jfif" };
        public static bool IsPicture(string file) { return Array.IndexOf(Types, Path.GetExtension(file).ToLowerInvariant()) >= 0; }

        public static BitmapSource Load(string file)
        {
            var b = new BitmapImage(); b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.StreamSource = new MemoryStream(File.ReadAllBytes(file)); b.EndInit(); b.Freeze(); return b;
        }

        // Sharp, at most 2560 wide, with bright pictures toned down so that the curve and the text stay readable.
        public static BitmapSource Make(string file) { return Make(File.ReadAllBytes(file)); }
        public static BitmapSource Make(byte[] raw)
        {
            int wide, turn = 1;
            var f = BitmapFrame.Create(new MemoryStream(raw), BitmapCreateOptions.DelayCreation, BitmapCacheOption.None); wide = f.PixelWidth;
            try { var m = f.Metadata as BitmapMetadata; object o = m == null ? null : m.GetQuery("System.Photo.Orientation"); if (o != null) turn = Convert.ToInt32(o); } catch (Exception) { } // not every format carries it
            var b = new BitmapImage(); b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.DecodePixelWidth = Math.Min(2560, wide); b.StreamSource = new MemoryStream(raw); b.EndInit();
            BitmapSource s = new FormatConvertedBitmap(b, PixelFormats.Pbgra32, null, 0);
            if (turn == 3 || turn == 6 || turn == 8) s = new TransformedBitmap(s, new RotateTransform(turn == 3 ? 180 : turn == 6 ? 90 : 270));
            int w = s.PixelWidth, h = s.PixelHeight; var p = new byte[w * h * 4]; s.CopyPixels(p, w * 4, 0); var full = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, p, w * 4); full.Freeze();
            var count = new int[256]; for (int i = 0; i < p.Length; i += 4) count[(p[i] * 11 + p[i + 1] * 59 + p[i + 2] * 30) / 100]++;
            int top = 255; for (long left = w * h / 20; top > 0 && (left -= count[top]) > 0; top--) { }
            double scale = Math.Min(1, 130.0 / Math.Max(1, top)); for (int i = 0; i < p.Length; i++) p[i] = i % 4 == 3 ? (byte)255 : (byte)(p[i] * scale);
            var r = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, p, w * 4); r.Freeze(); originals.Add(r, full); return r;
        }

        // What a toned down picture looked like before. One loaded from the app's own copy has only the toned version, so it is brightened back.
        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<BitmapSource, BitmapSource> originals = new System.Runtime.CompilerServices.ConditionalWeakTable<BitmapSource, BitmapSource>();
        public static BitmapSource Original(BitmapSource s) { lock (originals) return Untoned(s); } // asked for from two threads
        // How bright its light parts are (19 of 20 dots are darker), 0 to 255.
        public static double Top(BitmapSource s) { double k = 200.0 / Math.Max(s.PixelWidth, s.PixelHeight); var f = new FormatConvertedBitmap(new TransformedBitmap(s, new ScaleTransform(k, k)), PixelFormats.Bgr32, null, 0); int w = f.PixelWidth, h = f.PixelHeight; var p = new byte[w * h * 4]; f.CopyPixels(p, w * 4, 0); var count = new int[256]; for (int i = 0; i < p.Length; i += 4) count[(p[i] * 11 + p[i + 1] * 59 + p[i + 2] * 30) / 100]++; int top = 255; for (long left = w * h / 20; top > 0 && (left -= count[top]) > 0; top--) { } return top; }
        static BitmapSource Untoned(BitmapSource s)
        {
            BitmapSource o; if (originals.TryGetValue(s, out o)) return o; var f = new FormatConvertedBitmap(s, PixelFormats.Bgr32, null, 0); int w = f.PixelWidth, h = f.PixelHeight; var p = new byte[w * h * 4]; f.CopyPixels(p, w * 4, 0);
            var count = new int[256]; for (int i = 0; i < p.Length; i += 4) count[(p[i] * 11 + p[i + 1] * 59 + p[i + 2] * 30) / 100]++; int top = 255; for (long left = w * h / 20; top > 0 && (left -= count[top]) > 0; top--) { }
            if (top < 120 || top > 140) o = s; else { double k = 1.7; for (int i = 0; i < p.Length; i++) p[i] = (byte)Math.Min(255, p[i] * k); o = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, p, w * 4); o.Freeze(); } originals.Add(s, o); return o; // only a picture that sits right at the toning limit was toned
        }

        // Quite a few covers come with a dark line of a few pixels along an edge. Enlarged it became a thick bar on the sides that are not cut off
        // (left and right for a square cover in a wide panel), so it is cut away here. Scanned prints have a white one. Wide frames are meant to be there and stay.
        public static BitmapSource Trim(BitmapSource s)
        {
            int w = s.PixelWidth, h = s.PixelHeight, max = Math.Max(3, Math.Min(w, h) / 60), deep = max + 4; if (Math.Min(w, h) < 60) return s; var f = new FormatConvertedBitmap(s, PixelFormats.Bgr32, null, 0); var cut = new int[4];
            for (int side = 0; side < 4; side++) // left, right, top, bottom
            {
                bool tall = side < 2; int W = tall ? deep : w, H = tall ? h : deep; var p = new byte[W * H * 4]; f.CopyPixels(new Int32Rect(side == 1 ? w - deep : 0, side == 3 ? h - deep : 0, W, H), p, W * 4, 0); var line = new double[deep]; int pale = 255, lit = 0; // the darkest and the lightest dot of the outermost line
                for (int y = 0; y < H; y++) for (int x = 0; x < W; x++) { int i = (y * W + x) * 4, k = tall ? x : y; int at = side % 2 == 1 ? deep - 1 - k : k, sum = p[i] + p[i + 1] + p[i + 2]; line[at] += sum; if (at == 0) { pale = Math.Min(pale, sum / 3); lit = Math.Max(lit, sum / 3); } }
                double inner = (line[max] + line[max + 1] + line[max + 2] + line[max + 3]) / 4;
                if (pale > 90 && lit - pale <= 14 && inner < 0.8 * line[0]) // the white rim of a scanned print: one even light tone that ends within a few dots
                {
                    double end = inner + 0.15 * (line[0] - inner); int m = 0; while (m < max && line[m] > end) m++; if (m < max) cut[side] = m; continue;
                }
                if (inner < 75.0 * (tall ? h : w) || line[0] > 0.6 * inner) continue; int n = 0; while (n < max && line[n] < 0.85 * inner) n++; if (n < max) cut[side] = n;
            }
            if (cut[0] + cut[1] + cut[2] + cut[3] == 0) return s; var b = new CroppedBitmap(s, new Int32Rect(cut[0], cut[2], w - cut[0] - cut[1], h - cut[2] - cut[3])); b.Freeze(); return b;
        }

        // Fills a panel with the picture, reaching a hair past its edges.
        public static ImageBrush Fill(ImageSource s) { var b = new ImageBrush(s) { Stretch = System.Windows.Media.Stretch.UniformToFill, RelativeTransform = new ScaleTransform(1.008, 1.008, 0.5, 0.5) }; b.Freeze(); return b; }

        // 0 = as it is, 1 = very soft. Done once on a 900 wide copy, so it costs nothing while drawing.
        public static BitmapSource Soften(BitmapSource s, double amount)
        {
            int r = (int)Math.Round(amount * 24); if (r < 1) return Enlarge(s); s = Trim(s); double k = 900.0 / s.PixelWidth;
            var f = new FormatConvertedBitmap(new TransformedBitmap(s, new ScaleTransform(k, k)), PixelFormats.Bgr32, null, 0); int w = f.PixelWidth, h = f.PixelHeight; var p = new byte[w * h * 4]; f.CopyPixels(p, w * 4, 0);
            for (int i = 0; i < 2; i++) { Blur(p, h, w, w * 4, 4, r); Blur(p, w, h, 4, w * 4, r); }
            var b = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, p, w * 4); b.Freeze(); return b;
        }

        // Song covers are often only 300 pixels wide. Stretched by the window they turn to mush, so small pictures are enlarged here
        // once with a Lanczos filter and a little sharpening. It cannot add detail that is not in the picture.
        const int Large = 1400; static readonly System.Collections.Generic.List<BitmapSource[]> enlarged = new System.Collections.Generic.List<BitmapSource[]>(); static readonly object gate = new object();
        public static BitmapSource Enlarge(BitmapSource s)
        {
            lock (gate) foreach (var q in enlarged) if (q[0] == s) return q[1]; var whole = s; s = Trim(s); if (s.PixelWidth >= Large * 0.8) return s;
            var f = new FormatConvertedBitmap(s, PixelFormats.Bgr32, null, 0); int w = f.PixelWidth, h = f.PixelHeight, W = Large, H = Math.Max(1, (int)Math.Round((double)h * W / w)); if (H > 3 * W) return s; var p = new byte[w * h * 4]; f.CopyPixels(p, w * 4, 0);
            var wide = new byte[W * h * 4]; Stretch(p, wide, h, w * 4, W * 4, w, W, 4, 4); var big = new byte[W * H * 4]; Stretch(wide, big, W, 4, 4, h, H, W * 4, W * 4);
            var soft = (byte[])big.Clone(); int R = Math.Max(1, (int)Math.Round(0.45 * W / w)); Blur(soft, H, W, W * 4, 4, R); Blur(soft, W, H, 4, W * 4, R);
            for (int i = 0; i < big.Length; i++) { double v = big[i] + 0.55 * (big[i] - soft[i]); big[i] = (byte)(v < 0 ? 0 : v > 255 ? 255 : v); }
            var b = BitmapSource.Create(W, H, 96, 96, PixelFormats.Bgr32, null, big, W * 4); b.Freeze(); lock (gate) { enlarged.Add(new[] { whole, b }); if (enlarged.Count > 3) enlarged.RemoveAt(0); } return b;
        }

        // Lanczos-3 along each line: `from` pixels become `to`.
        static void Stretch(byte[] a, byte[] b, int lines, int lineA, int lineB, int from, int to, int stepA, int stepB)
        {
            for (int i = 0; i < to; i++)
            {
                double c = (i + 0.5) * from / to - 0.5; int first = (int)Math.Floor(c) - 2; var k = new double[6]; double sum = 0;
                for (int j = 0; j < 6; j++) { double x = Math.PI * (c - first - j); k[j] = Math.Abs(x) < 1e-9 ? 1 : Math.Abs(x) >= 3 * Math.PI ? 0 : 3 * Math.Sin(x) * Math.Sin(x / 3) / (x * x); sum += k[j]; }
                var at = new int[6]; for (int j = 0; j < 6; j++) { k[j] /= sum; at[j] = Math.Max(0, Math.Min(from - 1, first + j)) * stepA; }
                for (int l = 0; l < lines; l++) for (int q = 0; q < 3; q++) { double v = 0; int o = l * lineA + q; for (int j = 0; j < 6; j++) v += k[j] * a[o + at[j]]; b[l * lineB + i * stepB + q] = (byte)(v < 0 ? 0 : v > 255 ? 255 : v + 0.5); }
            }
        }

        // Only soft patches of the colours in the picture, richer than in the picture itself and never bright.
        public static BitmapSource Ambient(BitmapSource s)
        {
            double k = 200.0 / Math.Max(s.PixelWidth, s.PixelHeight); var f = new FormatConvertedBitmap(new TransformedBitmap(s, new ScaleTransform(k, k)), PixelFormats.Bgr32, null, 0);
            int w = f.PixelWidth, h = f.PixelHeight; var p = new byte[w * h * 4]; f.CopyPixels(p, w * 4, 0); int R = Math.Max(2, Math.Min(w, h) / 9);
            for (int i = 0; i < 3; i++) { Blur(p, h, w, w * 4, 4, R); Blur(p, w, h, 4, w * 4, R); }
            double top = 1; for (int i = 0; i < p.Length; i += 4) top = Math.Max(top, p[i] * 0.11 + p[i + 1] * 0.59 + p[i + 2] * 0.3); double scale = Math.Min(2, 95 / top);
            for (int i = 0; i < p.Length; i += 4)
            {
                double y = p[i] * 0.11 + p[i + 1] * 0.59 + p[i + 2] * 0.3; for (int c = 0; c < 3; c++) p[i + c] = (byte)Math.Max(0, Math.Min(255, (y + (p[i + c] - y) * 1.7) * scale));
            }
            var b = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, p, w * 4); b.Freeze(); return b;
        }

        // How light a picture is, patch by patch: 64 across, as many down as its shape asks for. 0 to 255.
        public static double[,] Lights(BitmapSource s)
        {
            var f = new FormatConvertedBitmap(s, PixelFormats.Bgr32, null, 0); int w = f.PixelWidth, h = f.PixelHeight, nx = Math.Min(64, w), ny = Math.Max(1, Math.Min(h, (int)Math.Round(nx * (double)h / w))); var p = new byte[w * h * 4]; f.CopyPixels(p, w * 4, 0); var sum = new double[nx, ny]; var n = new int[nx, ny];
            for (int y = 0; y < h; y++) { int j = (int)((long)y * ny / h); for (int x = 0; x < w; x++) { int i = (int)((long)x * nx / w), q = (y * w + x) * 4; sum[i, j] += p[q] * 0.11 + p[q + 1] * 0.59 + p[q + 2] * 0.3; n[i, j]++; } }
            for (int i = 0; i < nx; i++) for (int j = 0; j < ny; j++) sum[i, j] /= Math.Max(1, n[i, j]); return sum;
        }
        public static Color Mean(BitmapSource s) { var f = new FormatConvertedBitmap(s, PixelFormats.Bgr32, null, 0); int w = f.PixelWidth, h = f.PixelHeight; var p = new byte[w * h * 4]; f.CopyPixels(p, w * 4, 0); double r = 0, g = 0, b = 0; for (int i = 0; i < p.Length; i += 4) { b += p[i]; g += p[i + 1]; r += p[i + 2]; } double n = p.Length / 4; return Color.FromRgb((byte)(r / n), (byte)(g / n), (byte)(b / n)); }

        // Running average of 2R+1 pixels along each of `lines` lines.
        static void Blur(byte[] p, int lines, int len, int lineStep, int step, int R)
        {
            var t = new byte[len];
            for (int l = 0; l < lines; l++) for (int c = 0; c < 3; c++)
            {
                int at = l * lineStep + c, sum = 0; for (int i = 0; i < len; i++) t[i] = p[at + i * step];
                for (int i = -R; i <= R; i++) sum += t[Math.Max(0, Math.Min(len - 1, i))];
                for (int i = 0; i < len; i++) { p[at + i * step] = (byte)(sum / (2 * R + 1)); sum += t[Math.Min(len - 1, i + R + 1)] - t[Math.Max(0, i - R)]; }
            }
        }

        public static void Save(BitmapSource b, string file)
        {
            var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(b)); string tmp = file + ".tmp";
            using (var s = File.Create(tmp)) e.Save(s); File.Copy(tmp, file, true); File.Delete(tmp);
        }
    }
}