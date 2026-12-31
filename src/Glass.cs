// Panels of glass over the ambient colours. A map of the panels (where light bends, where it shines) is painted whenever one of
// them changes size; a tiny shader reads it. So the cost does not grow with the number of panels.
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace EqGon
{
    public class GlassEffect : ShaderEffect
    {
        public static readonly DependencyProperty InputProperty = RegisterPixelShaderSamplerProperty("Input", typeof(GlassEffect), 0);
        public static readonly DependencyProperty MapProperty = RegisterPixelShaderSamplerProperty("Map", typeof(GlassEffect), 1);
        public static readonly DependencyProperty ShineProperty = RegisterPixelShaderSamplerProperty("Shine", typeof(GlassEffect), 2);
        public Brush Shine { get { return (Brush)GetValue(ShineProperty); } set { SetValue(ShineProperty, value); } }
        public static readonly DependencyProperty BendProperty = DependencyProperty.Register("Bend", typeof(Point), typeof(GlassEffect), new UIPropertyMetadata(new Point(), PixelShaderConstantCallback(0)));
        public Brush Input { get { return (Brush)GetValue(InputProperty); } set { SetValue(InputProperty, value); } }
        public Brush Map { get { return (Brush)GetValue(MapProperty); } set { SetValue(MapProperty, value); } }
        public Point Bend { get { return (Point)GetValue(BendProperty); } set { SetValue(BendProperty, value); } }
        static PixelShader code;
        public GlassEffect()
        {
            if (code == null) { code = new PixelShader(); using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("glass.ps")) code.SetStreamSource(s); code.Freeze(); }
            PixelShader = code; UpdateShaderValue(InputProperty); UpdateShaderValue(MapProperty); UpdateShaderValue(ShineProperty); UpdateShaderValue(BendProperty);
        }
    }

    public struct Pane { public Rect At; public double Radius; }

    public static class GlassMap
    {
        public const double Reach = 90, Shade = 22; // furthest bend and width of the shadow, in units of the window
        const double Lx = -0.55, Ly = -0.835; // where the light comes from

        static byte B(double v) { return (byte)Math.Max(0, Math.Min(255, Math.Round(v))); }

        // Points as 0x00RRGGBB, w * h of them, k points to a unit of the window.
        public static int[] Paint(int w, int h, double k, IList<Pane> panes) { return Paint(w, h, k, panes, new byte[w * h]); }
        // rims: how bright the line along the edges is, one byte for each point.
        public static int[] Paint(int w, int h, double k, IList<Pane> panes, byte[] rims)
        {
            var m = new int[w * h]; for (int i = 0; i < m.Length; i++) m[i] = 0x808080;
            foreach (bool inside in new[] { false, true }) foreach (var p in panes)
            {
                double hw = p.At.Width / 2, hh = p.At.Height / 2; if (hw < 2 || hh < 2) continue; double cx = p.At.X + hw, cy = p.At.Y + hh, r = Math.Min(p.Radius, Math.Min(hw, hh)), rim = Math.Min(18, r), bend = Reach * rim / 18, pad = inside ? 1 : Shade;
                int x0 = Math.Max(0, (int)((p.At.X - pad) * k)), x1 = Math.Min(w - 1, (int)Math.Ceiling((p.At.Right + pad) * k)), y0 = Math.Max(0, (int)((p.At.Y - pad) * k)), y1 = Math.Min(h - 1, (int)Math.Ceiling((p.At.Bottom + pad) * k));
                for (int y = y0; y <= y1; y++)
                {
                    double py = (y + 0.5) / k - cy, qy = Math.Abs(py) - (hh - r), sy = py < 0 ? -1 : 1, body = -0.5 + 0.07 * (0.5 - py / (2 * hh)); int row = y * w, plain = 0x808000 | B(128 + body * 127);
                    for (int x = x0; x <= x1; x++)
                    {
                        double px = (x + 0.5) / k - cx, qx = Math.Abs(px) - (hw - r), sx = px < 0 ? -1 : 1, d, nx, ny; // d: distance to the outline, below 0 inside; n: straight out
                        if (qx > 0 && qy > 0) { double l = Math.Sqrt(qx * qx + qy * qy); d = l - r; nx = sx * qx / l; ny = sy * qy / l; } else if (qx > qy) { d = qx - r; nx = sx; ny = 0; } else { d = qy - r; nx = 0; ny = sy; }
                        if (!inside)
                        {
                            if (d <= -2 / k || d > Shade) continue; double s = 1 - Math.Max(0, d) / Shade; int now = m[row + x] & 255; m[row + x] = 0x808000 | Math.Min(now, B(128 - 0.3 * s * s * 127)); continue;
                        }
                        double cover = Math.Min(1, 0.5 - d * k); if (cover <= 0) continue; double t = 1 + d / rim;
                        if (t <= 0) { m[row + x] = plain; rims[row + x] = 0; continue; }
                        t = Math.Min(1, t); double go = -t * t * bend / Reach * 127, light = nx * Lx + ny * Ly, shine = light > 0 ? 0.1 + 0.5 * light * light : 0.1 + 0.24 * light * light, off = (-d - 0.9) / 0.78, line = Math.Exp(-off * off);
                        double v = body + 0.13 * t * t * t + - body * line * 0.9; rims[row + x] = B(shine * line * 0.9 * cover * 255); int was = m[row + x] & 255;
                        m[row + x] = B(128 + nx * go) << 16 | B(128 + ny * go) << 8 | B(was + (128 + v * 127 - was) * cover);
                    }
                }
            }
            return m;
        }
    }

    public partial class App
    {
        // 0 = plain: flat panels up to the edges. 2 = liquid glass: only panels with controls are glass, and the picture runs on below them. (1 was a glass in between.)
        int frame; bool glassDue; BitmapSource underOf; GlassEffect lens; string glassSeen = "";
        static readonly string[] Panes = { "ListPanel", "BandPanel", "LevelPanel", "TabPanel", "CompareBar", "GraphHost", "MusicNav", "MusicBar", "ViewGroup" };
        bool Glassy { get { return frame > 0 && ambient && picture != null; } }
        bool Liquid { get { return frame == 2 && Bends; } }
        bool Bends { get { return Glassy && (test || RenderCapability.Tier >> 16 >= 2); } } // without a graphics card: the shapes, but plain dark panels

        // Rows fade out where a list goes on below its edge.
        void FadeEnd(FrameworkElement e, ScrollChangedEventArgs s)
        {
            bool more = Liquid && e.ActualHeight > 80 && s.VerticalOffset + s.ViewportHeight < s.ExtentHeight - 0.5; if (!more) { if (e.OpacityMask != null) e.OpacityMask = null; return; }
            var old = e.OpacityMask as LinearGradientBrush; if (old != null && Math.Abs(old.EndPoint.Y - e.ActualHeight) < 0.5) return;
            var b = new LinearGradientBrush { MappingMode = BrushMappingMode.Absolute, StartPoint = new Point(0, e.ActualHeight - 34), EndPoint = new Point(0, e.ActualHeight) }; b.GradientStops.Add(new GradientStop(Colors.Black, 0)); b.GradientStops.Add(new GradientStop(Color.FromArgb(20, 0, 0, 0), 1)); b.Freeze(); e.OpacityMask = b;
        }

        void WireGlass()
        {
            foreach (var n in new[] { "List", "Songs", "BandScroll" }) { var e0 = (FrameworkElement)w.FindName(n); e0.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler((o, s) => FadeEnd(e0, s))); }
            F<Button>("Frame").Click += delegate { CloseLook(); FrameMenu().IsOpen = true; };
            foreach (var n in Panes) { var p = F<Border>(n); p.SizeChanged += delegate { GlassSoon(); }; p.IsVisibleChanged += delegate { GlassSoon(); }; } w.SizeChanged += delegate { GlassSoon(); };
        }
        static readonly string[] Frames = { Lang.S("Khung thường"), Lang.S("Kính lỏng") };
        ContextMenu FrameMenu() { var m = MenuAt(LookAt, System.Windows.Controls.Primitives.PlacementMode.Top); for (int i = 0; i < Frames.Length; i++) { int k = i * 2; Add(m, Frames[i], delegate { SetFrame(k); }, k == frame); } return m; }
        void SetFrame(int k) { frame = k; if (k > 0 && !ambient) SetAmbient(true); ShowAmbient(); SaveState(); UpdateStatus(); GlassNote(k > 0); }
        void GlassNote(bool on) { if (on && !Glassy) { note = Lang.S("Kính cần Ambient có màu phía sau. Bật Theo bài hát hoặc chọn Ảnh nền nhé."); UpdateStatus(); } }

        // Brushes the styles ask for; the plain look is the one from before there was glass.
        void GlassStyle(bool on)
        {
            Func<string, Color> c = s => (Color)ColorConverter.ConvertFromString(s); Brush edge = Brushes.Transparent, sheet = new SolidColorBrush(c("#1A2029")), menu = new SolidColorBrush(c("#1E252E")), rim = new SolidColorBrush(c("#36414E"));
            if (on)
            {
                edge = new LinearGradientBrush(new GradientStopCollection { new GradientStop(c("#42FFFFFF"), 0), new GradientStop(c("#0DFFFFFF"), 0.55), new GradientStop(c("#20FFFFFF"), 1) }, new Point(0.2, 0), new Point(0.8, 1));
                rim = new LinearGradientBrush(new GradientStopCollection { new GradientStop(c("#70FFFFFF"), 0), new GradientStop(c("#1CFFFFFF"), 0.5), new GradientStop(c("#38FFFFFF"), 1) }, new Point(0.2, 0), new Point(0.8, 1));
                sheet = menu = new LinearGradientBrush(c("#E62A313C"), c("#E6171C24"), 90);
            }
            foreach (var b in new[] { edge, sheet, menu, rim }) if (b.CanFreeze) b.Freeze();
            look["Edge"] = edge; look["Sheet"] = sheet; look["Menu"] = menu; look["SheetEdge"] = rim; bool liquid = on && Liquid; Action<string, double, double, double> round = (n, plain, glass, wet) => look[n] = new CornerRadius(liquid ? wet : on ? glass : plain);
            round("Round", 8, 12, 16); round("RoundBig", 10, 16, 20); round("RoundMenu", 8, 12, 15); round("RoundItem", 5, 5, 11); round("RoundField", 7, 7, 12); round("RoundRow", 8, 8, 12); round("RoundTab", 6, 6, 13);
            Transform press = liquid ? new ScaleTransform(0.96, 0.96) : Transform.Identity, held = liquid ? new ScaleTransform(1.45, 1.25) : Transform.Identity; press.Freeze(); held.Freeze(); look["Press"] = press; look["Held"] = held;
            if (liquid) { look["Grip"] = new SolidColorBrush(c("#59FFFFFF")); look["GripEdge"] = rim; } else { look["Grip"] = look["Accent"]; look["GripEdge"] = Brushes.Transparent; }
            if (w != null) foreach (var n in new[] { "ListPanel", "BandPanel", "LevelPanel", "MusicNav", "MusicBar" }) if (liquid) F<Border>(n).Resources["Edge"] = Brushes.Transparent; else F<Border>(n).Resources.Remove("Edge"); // no glass on glass
        }

        // Shapes: panels float a little apart when they are glass, otherwise they reach the edges of the window as before.
        void GlassLook()
        {
            bool on = Glassy; GlassStyle(on); Action<string, Thickness, double> put = (n, m, r) => { var b = F<Border>(n); b.Margin = m; b.CornerRadius = new CornerRadius(r); };
            put("ListPanel", on ? new Thickness(14, 14, 0, 16) : new Thickness(0), on ? 20 : 0); put("BandPanel", on ? new Thickness(0, 14, 14, 16) : new Thickness(0), on ? 20 : 0); put("LevelPanel", new Thickness(18, 0, 18, 16), on ? 20 : 12);
            put("MusicNav", on ? new Thickness(14, 14, 0, 0) : new Thickness(0), on ? 20 : 0); put("MusicBar", on ? new Thickness(14, 12, 14, 14) : new Thickness(0), on ? 20 : 0); F<Border>("TabPanel").CornerRadius = new CornerRadius(Liquid ? 16 : on ? 12 : 8); F<Border>("ModeSwitch").CornerRadius = new CornerRadius(Liquid ? 16 : 9); F<Border>("GraphHost").CornerRadius = new CornerRadius(Liquid ? 20 : 12); F<Border>("CompareBar").CornerRadius = new CornerRadius(on ? 16 : 10);
            F<Grid>("Music").ColumnDefinitions[0].Width = new GridLength(on ? 262 : 248); F<Border>("ModeSwitch").Margin = on ? new Thickness(26, 28, 0, 0) : new Thickness(12, 14, 0, 0);
            var c = F<Grid>("Body").ColumnDefinitions; double side = on ? 14 : 0; c[0].Width = new GridLength(listOn ? 326 + side : 0); c[2].Width = new GridLength(bandOn ? 338 + side : 0); if (!music) w.MinWidth = 590 + (listOn ? 326 + side : 0) + (bandOn ? 338 + side : 0);
            // buttons of one kind share a capsule
            F<Border>("ViewGroup").CornerRadius = new CornerRadius(Liquid ? 16 : 0); F<Border>("ViewGroup").Margin = Liquid ? new Thickness(8, 0, 0, 0) : new Thickness(6, 0, -6, 0); F<Border>("ViewGroup").Padding = Liquid ? new Thickness(4, 0, 4, 0) : new Thickness(0);
            foreach (var n in new[] { "List", "Songs", "BandScroll" }) ((FrameworkElement)w.FindName(n)).OpacityMask = null;
            F<Border>("GraphHost").BorderBrush = Liquid ? Hair : Bends ? Brushes.Transparent : (Brush)w.FindResource("Line"); glassSeen = ""; GlassSoon();
        }

        static readonly Brush Hair = new SolidColorBrush(Color.FromArgb(26, 255, 255, 255));

        // The picture behind the graph goes on, softened and mirrored, below everything around it, so the glass has something to bend.
        void RunUnder(FrameworkElement root)
        {
            var under = F<Border>("Under"); var host = F<Border>("GraphHost"); var inside = (FrameworkElement)host.Child; inside.Clip = Liquid ? new RectangleGeometry(new Rect(inside.RenderSize), 19, 19) : null;
            if (!Liquid || gaze || backdrop.Opacity <= 0 || root.ActualWidth < 10) { under.Visibility = Visibility.Collapsed; under.Background = null; underOf = null; return; }
            var at = host.IsVisible && host.ActualWidth > 10 ? host.TransformToAncestor(root).TransformBounds(new Rect(host.RenderSize)) : new Rect(root.RenderSize); double k = Math.Max(at.Width / picture.PixelWidth, at.Height / picture.PixelHeight), wide = picture.PixelWidth * k, high = picture.PixelHeight * k;
            var old = under.Background as ImageBrush; var img = underOf == picture && old != null ? old.ImageSource : Backdrop.Soften(picture, 0.5); underOf = picture;
            var b = new ImageBrush(img) { Stretch = Stretch.Fill, TileMode = TileMode.FlipXY, ViewportUnits = BrushMappingMode.Absolute, Viewport = new Rect(at.X + (at.Width - wide) / 2, at.Y + (at.Height - high) / 2, wide, high) }; b.Freeze(); under.Background = b; under.Opacity = 0.2 + 0.4 * backdrop.Opacity; under.Visibility = Visibility.Visible;
        }

        void GlassSoon() { if (glassDue) return; glassDue = true; w.Dispatcher.BeginInvoke((Action)delegate { glassDue = false; GlassFit(); }, DispatcherPriority.Loaded); }
        void GlassFit()
        {
            var layer = F<Grid>("AmbientBox"); var root = (FrameworkElement)w.Content; RunUnder(root); if (!Bends || gaze || root.ActualWidth < 10 || root.ActualHeight < 10) { if (layer.Effect != null) layer.Effect = null; glassSeen = ""; return; }
            var l = new List<Pane>(); foreach (var n in Panes) { if (Liquid ? n == "GraphHost" : n.EndsWith("Group")) continue; var p = F<Border>(n); if (p.IsVisible && p.ActualWidth > 0) l.Add(new Pane { At = p.TransformToAncestor(root).TransformBounds(new Rect(p.RenderSize)), Radius = p.CornerRadius.TopLeft }); }
            var src = PresentationSource.FromVisual(w); double k = src == null ? 1 : Math.Min(2, src.CompositionTarget.TransformToDevice.M11); string now = k + "|" + root.RenderSize; foreach (var p in l) now += "|" + p.At + "," + p.Radius;
            if (now == glassSeen && layer.Effect != null) return; glassSeen = now; int wide = (int)Math.Ceiling(root.ActualWidth * k), high = (int)Math.Ceiling(root.ActualHeight * k);
            var rims = new byte[wide * high]; var pic = BitmapSource.Create(wide, high, 96, 96, PixelFormats.Bgr32, null, GlassMap.Paint(wide, high, k, l, rims), wide * 4); pic.Freeze(); var pic2 = BitmapSource.Create(wide, high, 96, 96, PixelFormats.Gray8, null, rims, wide); pic2.Freeze(); var brush2 = new ImageBrush(pic2) { Stretch = Stretch.Fill }; brush2.Freeze(); var brush = new ImageBrush(pic) { Stretch = Stretch.Fill }; brush.Freeze();
            if (lens == null) lens = new GlassEffect(); lens.Map = brush; lens.Shine = brush2; lens.Bend = new Point(2 * GlassMap.Reach / root.ActualWidth, 2 * GlassMap.Reach / root.ActualHeight); if (layer.Effect != lens) layer.Effect = lens;
        }
    }
}
