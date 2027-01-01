// Dark and light. Every colour of the window has a name here and a value for each of the two; styles ask for the name, so changing
// over means handing out the other values. Looking at a cover stays dark in both, because white text sits on the picture there.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace EqGon
{
    public static class Skin
    {
        public static bool Light; // the window
        public static bool Cover; // by day, with a bright picture behind the graph
        public static bool Day; // the graph: a picture behind it is the same in both looks, and so is all that is drawn on it
        static readonly string[] table =
        {
            // the window, its panels, what is drawn on
            "Back #0D1015 #F5F4ED", "Panel #151A21 #FAF9F5", "Deep #0A0D11 #FFFFFF", "Sheet #1A2029 #FFFFFF", "SheetEdge #36414E #DAD8CC", "Menu #1E252E #FFFFFF", "Raised #28313C #EBE9DF", "Pick #323D4A #E8E6DC", "RowOn #1F2832 #E8E6DC", "Line #252D37 #E0DED3", "Scrim #B0000000 #731F1E1B",
            // text, from strong to faint
            "Ink #E8EBF0 #141413", "InkSoft #CDD6E2 #3A3935", "Nav #C4CDD8 #403F3A", "Soft #B4BFCC #55534D", "Plate #A9B5C3 #5C5B54", "Dim #93A0AF #66645D", "Faint #4A5766 #8E8C83", "StarOff #5A6674 #8E8C83",
            // thin veils over whatever is below
            "Veil0A #0AEAF4FF #0A1F1E1A", "Thumb #0D1015 #0C1F1E1A", "Field #0DEAF4FF #0E1F1E1A", "Veil0E #0EEAF4FF #0E1F1E1A", "Veil12 #12EAF4FF #121F1E1A", "Hover #1AEAF4FF #181F1E1A", "Veil1E #1EEAF4FF #1E1F1E1A", "Veil28 #28EAF4FF #2E1F1E1A", "Rail #38FFFFFF #2C1F1E1A", "Focus #B0FFFFFF #A01F1E1A", "TabOn #1AEAF4FF #F4FFFFFF", "PlateEdge #3CCDD6E2 #4C55534D",
            // on the accent colour, which is light in the dark and dark in the light
            "OnAccent #06231F #FFFFFF", "OnAccent2 #0A0D11 #FFFFFF",
            // milky glass: its veil, its light rim, the hairline around it, small text on it, the line under the mouse
            "IceVeil #4D34373E #A3F7F5F1", "IceRim v#66FFFFFF,#2EFFFFFF,#40FFFFFF #BFFFFFFF", "IceLine #40000000 #241F1E1A", "IceDim #E2E6EC #2B2925", "IceShade #470B0D12 #00FFFFFF", "IceTick #8CFFFFFF #A6302D28", "IcePick #26FFFFFF #8CFFFFFF",
            // the scroll handle: a small piece of the same glass
            "BarGlass v#2EFFFFFF,#12FFFFFF,#1FFFFFFF v#14302D28,#26302D28,#1A302D28", "BarRim v#73FFFFFF,#2EFFFFFF,#47FFFFFF v#33302D28,#4D302D28,#40302D28", "BarOn #47FFFFFF #47302D28",
            // warnings, red
            "BannerBack #3A2F16 #FFF0CC", "BannerInk #FFDF9C #6A4B00", "Warn #FDBA74 #A8500A", "Red #FF6961 #D23A30",
            // the plates for Hi-Res and lossless: gold and deep blue, the same in both looks
            "HiPlate d#F4E3B5,#D9B76C,#B98F42 d#F4E3B5,#D9B76C,#B98F42", "HiEdge #8F6A28 #8F6A28", "HiInk #1C1508 #1C1508", "LoPlate v#1B2C44,#0C1626 v#1B2C44,#0C1626", "LoEdge #4E80B8 #4E80B8", "LoInk #CFE4FA #CFE4FA",
        };
        static readonly Dictionary<string, Brush[]> all = table.Select(s => s.Split(' ')).ToDictionary(a => a[0], a => new[] { Fill(a[1]), Fill(a[2]) });
        public static IEnumerable<string> Keys { get { return all.Keys; } }
        // One colour, or several running down (v) or across (d).
        static Brush Fill(string s)
        {
            if (s[0] == '#') return Solid(s); var c = s.Substring(1).Split(','); var b = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = s[0] == 'v' ? new Point(0, 1) : new Point(1, 1) };
            for (int i = 0; i < c.Length; i++) b.GradientStops.Add(new GradientStop(Colour(c[i]), i / (c.Length - 1.0))); b.Freeze(); return b;
        }
        public static Brush Solid(string s) { var b = new SolidColorBrush(Colour(s)); b.Freeze(); return b; }
        public static Color Colour(string s) { return (Color)ColorConverter.ConvertFromString(s); }
        public static Brush Brush(string key) { return all[key][Light ? 1 : 0]; }
        public static Brush Night(string key) { return all[key][0]; }
        public static Brush Of(string key, int day) { return all[key][day]; }

        public static TextBlock Dimmed(TextBlock t) { t.SetResourceReference(TextBlock.ForegroundProperty, "Dim"); return t; } // keeps up when the look changes

        static double Lin(byte v) { double s = v / 255.0; return s <= 0.04045 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4); }
        static double Lum(Color c) { return 0.2126 * Lin(c.R) + 0.7152 * Lin(c.G) + 0.0722 * Lin(c.B); }
        public static double Contrast(Color a, Color b) { double x = Lum(a), y = Lum(b); return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05); }

        // An accent made for a dark window, deep enough to be read on a white one: the same hue, darker and a little richer.
        public static Color Deep(Color c, double need = 4.6)
        {
            double r = c.R, g = c.G, b = c.B, y = 0.3 * r + 0.59 * g + 0.11 * b; r = y + (r - y) * 1.35; g = y + (g - y) * 1.35; b = y + (b - y) * 1.35; Func<double, byte> f = v => (byte)Math.Max(0, Math.Min(255, v));
            for (double k = 1; ; k *= 0.97) { var o = Color.FromRgb(f(r * k), f(g * k), f(b * k)); if (k < 0.1 || Contrast(o, Colors.White) >= need) return o; }
        }
        // The colours behind the window by day: the hue of the picture, pale.
        public static Color Pastel(Color c) { double r, g, b; Pastel(c.R, c.G, c.B, out r, out g, out b); return Color.FromRgb((byte)r, (byte)g, (byte)b); }
        const double Mild = 42; // the frame stays near ivory, whatever the cover: no colour of it gets stronger than this
        static void Pastel(double r0, double g0, double b0, out double r, out double g, out double b) { double k = Math.Min(3, 238 / Math.Max(1, Math.Max(r0, Math.Max(g0, b0)))); r = 246 - (246 - r0 * k) * 0.48; g = 244 - (244 - g0 * k) * 0.48; b = 240 - (240 - b0 * k) * 0.48; double wide = Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b)), y = 0.3 * r + 0.59 * g + 0.11 * b, hold = wide > Mild ? Mild / wide : 1; y += (1 - hold) * 0.5 * (240 - y); r = Math.Min(252, y + (r - y) * hold); g = Math.Min(252, y + (g - y) * hold); b = Math.Min(252, y + (b - y) * hold); }
        static BitmapSource Each(BitmapSource s, Action<byte[], int> dot) { var f = new FormatConvertedBitmap(s, PixelFormats.Bgr32, null, 0); int w = f.PixelWidth, h = f.PixelHeight; var p = new byte[w * h * 4]; f.CopyPixels(p, w * 4, 0); for (int i = 0; i < p.Length; i += 4) dot(p, i); var o = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, p, w * 4); o.Freeze(); return o; }
        public static BitmapSource Pastel(BitmapSource s) { return Each(s, (p, i) => { double r, g, b; Pastel(p[i + 2], p[i + 1], p[i], out r, out g, out b); p[i] = (byte)b; p[i + 1] = (byte)g; p[i + 2] = (byte)r; }); }
    }

    // One mark for both: a moon whose shadow slides away while it shrinks into a sun and its rays come out.
    public class SkyMark : FrameworkElement
    {
        public static readonly DependencyProperty InkProperty = DependencyProperty.Register("Ink", typeof(Brush), typeof(SkyMark), new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender));
        public Brush Ink { get { return (Brush)GetValue(InkProperty); } set { SetValue(InkProperty, value); } }
        public static readonly DependencyProperty SunProperty = DependencyProperty.Register("Sun", typeof(double), typeof(SkyMark), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender)); // 0 = moon, 1 = sun
        public double Sun { get { return (double)GetValue(SunProperty); } set { SetValue(SunProperty, value); } }
        public SkyMark() { Width = Height = 20; IsHitTestVisible = false; SetResourceReference(InkProperty, "Soft"); }

        public void Turn(bool sun, bool glide)
        {
            double to = sun ? 1 : 0; if (!glide || !SystemParameters.ClientAreaAnimation) { BeginAnimation(SunProperty, null); Sun = to; return; }
            var a = new DoubleAnimation(to, TimeSpan.FromSeconds(0.7)) { EasingFunction = new BackEase { Amplitude = 0.35, EasingMode = EasingMode.EaseOut } }; BeginAnimation(SunProperty, a);
        }

        protected override void OnRender(DrawingContext d)
        {
            double t = Sun, k = Math.Max(0, Math.Min(1, t)), cx = ActualWidth / 2, cy = ActualHeight / 2, r = Math.Max(1, 6.6 - 3 * t); var pen = new Pen(Ink, 1.6) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
            d.PushTransform(new RotateTransform(90 * t, cx, cy)); Geometry disc = new EllipseGeometry(new Point(cx, cy), r, r); double away = 3.4 + 9 * k; if (k < 0.98) disc = new CombinedGeometry(GeometryCombineMode.Exclude, disc, new EllipseGeometry(new Point(cx + away, cy - away * 0.85), 5.6, 5.6)); d.DrawGeometry(null, pen, disc);
            double ray = Math.Max(0, (t - 0.4) / 0.6); if (ray > 0.02) for (int i = 0; i < 8; i++) { double a = i * Math.PI / 4, x = Math.Cos(a), y = Math.Sin(a), from = r + 2.5, to = from + 2 * ray; d.DrawLine(pen, new Point(cx + x * from, cy + y * from), new Point(cx + x * to, cy + y * to)); } d.Pop();
        }
    }

    public partial class App
    {
        readonly ResourceDictionary night = new ResourceDictionary(); readonly SkyMark sky = new SkyMark(); // night: what the cover view keeps

        static readonly ResourceDictionary[] sheets = { Sheet(0), Sheet(1) }; static ResourceDictionary Sheet(int i) { var d = new ResourceDictionary(); foreach (var k in Skin.Keys) d[k] = Skin.Of(k, i); return d; }
        // All colours change hands in one go. One by one each of them would send WPF through the whole window.
        void FillSkin() { var now = sheets[Skin.Light ? 1 : 0]; if (look.MergedDictionaries.Count == 0) look.MergedDictionaries.Add(now); else if (look.MergedDictionaries[0] != now) look.MergedDictionaries[0] = now; if (!night.Contains("Ink")) { foreach (var k in Skin.Keys) night[k] = Skin.Night(k); night["Quiet"] = Skin.Night("InkSoft"); } Put("Quiet", Skin.Brush("Dim")); Item.StarOut.Color = ((SolidColorBrush)Skin.Brush("StarOff")).Color; Graph.Dress(); }
        void Put(string key, Brush b) { if (!look.Contains(key) || look[key] != b) look[key] = b; }

        // By day the colours of a picture leave less room for faint text than a white panel does.
        static readonly Brush dimOver = Skin.Solid("#4A4842"), softOver = Skin.Solid("#403E39"); bool over;
        void OverColours(bool on) { bool was = over; over = Skin.Light && on; Put("Dim", over ? dimOver : Skin.Brush("Dim")); Put("Soft", over ? softOver : Skin.Brush("Soft")); if (was != over) PaintAccent(accentNow); }
        static Color Lit(Color c) { return Skin.Day ? Skin.Deep(c, Skin.Cover ? 2.3 : 3.6) : c; } // large soft shapes may stay livelier than text
        Color Worn(Color c) { return Skin.Light ? Skin.Deep(c, over ? 7.5 : 4.6) : c; }

        void WireSkin()
        {
            WireIce();
            var g = F<Grid>("Gaze"); g.Resources.MergedDictionaries.Add(night); System.Windows.Documents.TextElement.SetForeground(g, Skin.Night("Ink"));
            var b = F<Button>("Sky"); b.Content = sky; b.Click += delegate { Flip(); }; var s = F<Border>("ModeSwitch"); s.SizeChanged += delegate { PlaceSky(); }; s.IsVisibleChanged += delegate { PlaceSky(); }; PlaceSky(); SkyTip();
            for (DependencyObject d = bands; d != null; d = LogicalTreeHelper.GetParent(d)) if (d is ScrollViewer) ((ScrollViewer)d).FocusVisualStyle = null; // the black dotted frame of Windows, which only shows by day
        }
        void PlaceSky() { var s = F<Border>("ModeSwitch"); var b = F<Button>("Sky"); b.Visibility = s.Visibility; b.Margin = new Thickness(s.Margin.Left + s.ActualWidth + 6, s.Margin.Top + Math.Max(0, (s.ActualHeight - 34) / 2), 0, 0); }
        void SkyTip() { string t = Skin.Light ? Lang.S("Chuyển sang nền tối") : Lang.S("Chuyển sang nền sáng"); F<Button>("Sky").ToolTip = t; System.Windows.Automation.AutomationProperties.SetName(F<Button>("Sky"), t); }

        // The new look opens in a circle from the button. What was there lies on top as a still with a hole in it, and only the hole grows.
        // Laying the window out anew holds this thread up for a moment, but that is before anything moves.
        Grid dusk; bool spreading;
        void Flip()
        {
            if (spreading) return; if (!w.IsVisible || w.WindowState == WindowState.Minimized || !SystemParameters.ClientAreaAnimation) { SetLight(!Skin.Light, true); return; }
            var root = (Grid)w.Content; if (dusk == null) { dusk = new Grid { IsHitTestVisible = false }; root.Children.Add(dusk); } var src = PresentationSource.FromVisual(w); double dpi = src == null ? 1 : src.CompositionTarget.TransformToDevice.M11;
            var b = F<Button>("Sky"); var c = b.TranslatePoint(new Point(b.ActualWidth / 2, b.ActualHeight / 2), root); double x = Math.Max(c.X, root.ActualWidth - c.X), y = Math.Max(c.Y, root.ActualHeight - c.Y), far = Math.Sqrt(x * x + y * y) + 2;
            var hole = new EllipseGeometry(c, 0, 0); var rest = new GeometryGroup { FillRule = FillRule.EvenOdd }; rest.Children.Add(new RectangleGeometry(new Rect(-far, -far, 4 * far, 4 * far))); rest.Children.Add(hole);
            dusk.Children.Clear(); dusk.Children.Add(new Still(Still.Of(root, dusk), dpi)); dusk.Clip = rest; dusk.Visibility = Visibility.Visible; spreading = true;
            // One after the other: the still has to be on the screen before anything changes beneath it, or the new look flashes through for one picture.
            bool on = !Skin.Light; Pictures(3, delegate { SetLight(on, true); Pictures(2, delegate
            {
                var grow = new DoubleAnimation(0, far, TimeSpan.FromSeconds(0.55)) { EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } }; hole.BeginAnimation(EllipseGeometry.RadiusXProperty, grow.Clone());
                grow.Completed += delegate { spreading = false; dusk.Visibility = Visibility.Collapsed; dusk.Children.Clear(); dusk.Clip = null; }; hole.BeginAnimation(EllipseGeometry.RadiusYProperty, grow);
            }); });
        }
        // Goes on once the window has been painted that many more times.
        static void Pictures(int n, Action then)
        {
            var last = TimeSpan.MinValue; EventHandler tick = null; tick = (o, e) => { var at = ((RenderingEventArgs)e).RenderingTime; if (at == last) return; last = at; if (n-- > 0) return; CompositionTarget.Rendering -= tick; then(); }; CompositionTarget.Rendering += tick;
        }
        void SetLight(bool on, bool show)
        {
            if (Skin.Light == on) return; CloseSlider(); Skin.Light = on; Dress(); sky.Turn(on, show && w.IsVisible); SkyTip(); SaveState(); // at once: a picture of the whole window for an effect held a 4K screen up for seconds
        }

        // Hands the colours of the day or the night to everything that is on show.
        void Dress()
        {
            Skin.Day = GraphDay; Skin.Cover = Skin.Day && picture != null && backdrop.Opacity >= 0.05; FillSkin(); PaintAccent(accentNow); spectrum.Fresh(); ShowAmbient(false); LiftPicture(); ShowPreset(); ShowModes(); UpdateStatus(); graph.InvalidateVisual(); TitleBar(); PlaceSky(); Ice.Dress();
        }
        void TitleBar() { var h = new WindowInteropHelper(w).Handle; if (h == IntPtr.Zero) return; int dark = Skin.Light ? 0 : 1; DwmSetWindowAttribute(h, 20, ref dark, 4); var c = ((SolidColorBrush)Skin.Brush("Back")).Color; int bar = Skin.Light ? c.R | c.G << 8 | c.B << 16 : -1; DwmSetWindowAttribute(h, 35, ref bar, 4); } // 35: the colour of the bar itself, -1 = as Windows has it

        // By day the toned down picture looks like mud between the light panels. The picture as it came lies over it then: in full while nothing
        // is drawn on it, otherwise only as bright as the curve and the numbers can stand. Made on another thread; at night it is not there at all.
        readonly Border lift = new Border { CornerRadius = new CornerRadius(11), Opacity = 0, IsHitTestVisible = false }; BitmapSource liftOf, liftNow; double liftSoft = -1, liftTop, liftGoal; double[,] liftMap; double liftW = 1, liftH = 1;
        bool Clear { get { return !graph.ShowGrid && !graph.ShowCurve && !graph.ShowZone && !showSpec && graph.Other == null && graph.Target == null && graph.Probe == 0 && graph.Solo == 0 && !graph.Hidden; } }
        void LiftPicture()
        {
            if (picture == null) bright = false; bool on = Skin.Light && (!Skin.Day || bright) && picture != null && !gaze; double goal = 0;
            if (on && (liftOf != picture || liftSoft != soft))
            {
                var b = picture; double s = soft; liftOf = b; liftSoft = s;
                System.Threading.ThreadPool.QueueUserWorkItem(delegate { ImageBrush br = null; double[,] map = null; double top = 0, mid = 0, wide = 1, high = 1; try { var o = Backdrop.Original(b); top = Backdrop.Top(o); var m = Backdrop.Mean(o); mid = m.R * 0.3 + m.G * 0.59 + m.B * 0.11; var z = Backdrop.Soften(o, s); map = Backdrop.Lights(z); wide = z.PixelWidth; high = z.PixelHeight; br = Backdrop.Fill(z); } catch (Exception) { } w.Dispatcher.BeginInvoke((Action)delegate { if (liftOf != b || liftSoft != s || br == null) return; Swap(lift, br, lift.Opacity > 0 && liftNow != b); liftNow = b; liftTop = top; liftMap = map; liftW = wide; liftH = high; if (bright != mid > 128) { bright = !bright; CoverGraph(); graph.InvalidateVisual(); ShowAmbient(false); } }); });
            }
            if (on && liftNow == picture) { double o = backdrop.Opacity, below = o * Math.Min(130, liftTop); goal = Math.Min(1, o / 0.8) * (Clear || Skin.Day ? 1 : liftTop <= Readable ? 1 : Math.Max(0, (Readable - below) / (liftTop - below))); }
            if (on && liftNow != picture) return; // the old one stays until the new one is ready
            graph.See(on ? liftMap : null, liftW, liftH, goal);
            if (Math.Abs(goal - liftGoal) < 0.002) return; liftGoal = goal; if (!on || !w.IsVisible) { lift.BeginAnimation(UIElement.OpacityProperty, null); lift.Opacity = goal; if (!on) { lift.Background = null; lift.Child = null; liftOf = liftNow = null; } return; }
            lift.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(goal, TimeSpan.FromSeconds(0.25)));
        }
        const double Readable = 138; bool bright; // bright: a light picture. It is not toned down at all; the curve and the numbers turn dark instead

        // The panels share one tint of the cover. Seen through only, the side where the cover has no colour stayed bare white beside a coloured one.
        Color PanelTint() { double r = 0, g = 0, b = 0; foreach (var c in ambientTones) { var p = Skin.Pastel(c); r += p.R; g += p.G; b += p.B; } int n = ambientTones.Length; Func<double, int, byte> mix = (v, white) => (byte)(white * 0.5 + v / n * 0.5); return Color.FromArgb((byte)(motion ? 118 : 158), mix(r, 253), mix(g, 252), mix(b, 249)); }

        // Only the frame changes over a picture. Without one, or with one that can hardly be seen, the graph is a white sheet by day.
        bool GraphDay { get { return Skin.Light && (picture == null || backdrop.Opacity < 0.05 || bright && backdrop.Opacity >= 0.3); } }
        void CoverGraph() { bool over = GraphDay && picture != null && backdrop.Opacity >= 0.05; if (Skin.Day == GraphDay && Skin.Cover == over) return; Skin.Day = GraphDay; Skin.Cover = over; Graph.Dress(); PaintAccent(accentNow); spectrum.Fresh(); }
    }
}
