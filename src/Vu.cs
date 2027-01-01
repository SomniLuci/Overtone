// Two needles, left and right, under the cover. They move like those of a real VU meter: on the mean of the sound and not its peaks, 0.3 seconds to get
// there and a hair beyond. The scale is the real one too: the needle follows the voltage, so the marks stand closer towards the left.
using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace EqGon
{
    public class Dial : Grid
    {
        public const double W = 230, H = 126, Px = W / 2, Py = 152, R = 110, Turn = 46; // Px, Py: where the needle is fixed, below the window; Turn: degrees to each side
        readonly Face face; readonly Hand hand; readonly RotateTransform at = new RotateTransform(-Turn - 2, Px, Py); double speed, lit; public double Lean; // Lean: 0 at rest, 1 at +3 VU
        public Dial(string name, bool small = false) // small: for the row below the graph, with fewer and larger figures
        {
            Width = W; Height = H; Clip = new RectangleGeometry(new Rect(0, 0, W, H), 12, 12); face = new Face { Name = name, Small = small, CacheMode = new BitmapCache(2) }; hand = new Hand { RenderTransform = at }; Children.Add(face); Children.Add(hand); hood = new Hood { Name = name, Small = small }; Children.Add(hood); Show(false, Colors.White);
        }
        readonly Hood hood;
        public void Show(bool warm, Color accent) { face.Warm = hood.Warm = warm; hand.Ink = warm ? Color.FromRgb(28, 20, 14) : accent; face.InvalidateVisual(); hood.InvalidateVisual(); hand.InvalidateVisual(); }
        public void Sharp(double k) { ((BitmapCache)face.CacheMode).RenderAtScale = k; } // as fine as the screen shows it
        public static double Place(double vu) { return Math.Pow(10, (vu - 3) / 20); } // 0 to 1 along the scale
        public double Angle { get { return at.Angle; } } public bool Lit { get { return lit > 0; } }

        // to: where the sound would hold the needle. A weight on a spring, damped so that it goes about one percent too far.
        public bool Step(double dt, double to, bool peak)
        {
            to = Math.Max(0, Math.Min(1.12, to)); const double w0 = 14.2, damp = 0.81; for (double left = Math.Min(dt, 0.1); left > 1e-6; left -= 0.002) { double h = Math.Min(0.002, left); speed += (w0 * w0 * (to - Lean) - 2 * damp * w0 * speed) * h; Lean += speed * h; }
            if (Lean > 1.05) { Lean = 1.05; speed = 0; } if (Lean < 0) { Lean = 0; speed = 0; } at.Angle = -Turn + 2 * Turn * Lean - 2 * Math.Max(0, 1 - Lean * 20); bool was = lit > 0; lit = peak ? 0.18 : lit - dt; if (lit > 0 != was) hood.On = lit > 0;
            return Lean > 0.0005 || Math.Abs(speed) > 0.001 || lit > 0;
        }

        static Brush Flat(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
        static Point On(double lean, double r) { double a = (-Turn + 2 * Turn * lean) * Math.PI / 180; return new Point(Px + r * Math.Sin(a), Py - r * Math.Cos(a)); }

        class Face : FrameworkElement
        {
            public new string Name; public bool Warm, Small;
            protected override void OnRender(DrawingContext d)
            {
                var back = Warm ? new RadialGradientBrush(Color.FromRgb(255, 240, 200), Color.FromRgb(226, 181, 104)) { Center = new Point(0.5, 0.75), GradientOrigin = new Point(0.5, 0.85), RadiusX = 0.75, RadiusY = 1 } : new RadialGradientBrush(Color.FromRgb(34, 38, 46), Color.FromRgb(13, 15, 19)) { Center = new Point(0.5, 0.75), GradientOrigin = new Point(0.5, 0.85), RadiusX = 0.8, RadiusY = 1.1 };
                back.Freeze(); d.DrawRectangle(back, null, new Rect(0, 0, W, H)); Brush ink = Flat(Warm ? Color.FromRgb(50, 36, 24) : Color.FromRgb(205, 214, 226)), red = Flat(Warm ? Color.FromRgb(182, 36, 26) : Color.FromRgb(240, 92, 82));
                Action<double, double, Brush, double> arc = (a, b, c, thick) => { var g = new StreamGeometry(); using (var q = g.Open()) { q.BeginFigure(On(a, R), false, false); q.ArcTo(On(b, R), new Size(R, R), 0, false, SweepDirection.Clockwise, true, false); } g.Freeze(); d.DrawGeometry(null, new Pen(c, thick), g); };
                arc(0, Place(0), ink, 1.3); arc(Place(0), 1, red, 4);
                foreach (int v in new[] { -20, -10, -7, -5, -3, -2, -1, 0, 1, 2, 3 })
                {
                    double l = Place(v); var c = v > 0 ? red : ink; if (Small && v != -20 && v != -10 && v != -5 && v != 0 && v != 3) { d.DrawLine(new Pen(c, 1.4), On(l, R), On(l, R + 6)); continue; } d.DrawLine(new Pen(c, v == 0 || v == -20 || v == 3 ? 1.8 : 1.2), On(l, R), On(l, R + 7)); var t = Text(Math.Abs(v) + "", Small ? 16.5 : v == 0 ? 11.5 : 10, c, true); var p = On(l, R + (Small ? 18.5 : 15.5)); d.DrawText(t, new Point(p.X - t.Width / 2, p.Y - t.Height / 2));
                }
                var vu = Text("VU", 19, ink, true); d.DrawText(vu, new Point(Px - vu.Width / 2, 66)); 
            }
        }
        class Hand : FrameworkElement
        {
            public Color Ink; protected override void OnRender(DrawingContext d) { var p = new Pen(Flat(Ink), 1.7) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }; d.DrawLine(new Pen(Flat(Color.FromArgb(50, 0, 0, 0)), 2.4), new Point(Px + 2, Py), new Point(Px + 2, Py - R - 3)); d.DrawLine(p, new Point(Px, Py), new Point(Px, Py - R - 4)); }
        }
        // the cover over the joint of the needle, with the name of the side and the lamp for peaks
        class Hood : FrameworkElement
        {
            public new string Name; public bool Warm, Small; bool on; public bool On { set { on = value; InvalidateVisual(); } }
            protected override void OnRender(DrawingContext d)
            {
                var g = new StreamGeometry(); using (var q = g.Open()) { q.BeginFigure(new Point(0, H), true, true); q.LineTo(new Point(0, 108), false, false); q.BezierTo(new Point(70, 106), new Point(74, 97), new Point(Px, 97), false, false); q.BezierTo(new Point(W - 74, 97), new Point(W - 70, 106), new Point(W, 108), false, false); q.LineTo(new Point(W, H), false, false); } g.Freeze();
                d.DrawGeometry(Flat(Warm ? Color.FromRgb(38, 27, 19) : Color.FromRgb(8, 9, 12)), null, g); var soft = Flat(Warm ? Color.FromRgb(236, 206, 150) : Color.FromRgb(160, 170, 184)); var t = Text(Name, Small ? 15.5 : 11, soft, true); d.DrawText(t, new Point(Px - t.Width / 2, Small ? 102 : 105));
                var lamp = new Point(W - 19, 20); if (on) { var glow = new RadialGradientBrush(Color.FromArgb(150, 255, 60, 48), Color.FromArgb(0, 255, 60, 48)); glow.Freeze(); d.DrawEllipse(glow, null, lamp, 11, 11); } d.DrawEllipse(Flat(on ? Color.FromRgb(255, 72, 58) : Warm ? Color.FromRgb(140, 84, 58) : Color.FromRgb(66, 30, 32)), null, lamp, 3.6, 3.6);
                d.DrawRoundedRectangle(null, new Pen(Flat(Color.FromArgb(44, 255, 255, 255)), 1), new Rect(0.5, 0.5, W - 1, H - 1), 11.5, 11.5);
            }
        }
        static FormattedText Text(string s, double size, Brush c, bool bold) { return new FormattedText(s, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, bold ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal), size, c); }
    }

    public partial class App
    {
        bool vu, vuWarm, vuBar; /* vuBar: needles in place of the bar that shows the output level */ double vuZero = -18; /* dBFS of a steady tone that stands at 0 VU */ Dial vuL, vuR, barL, barR; bool vuRuns; TimeSpan vuLast; readonly double[] vuNow = new double[4]; Func<double[], bool> vuFrom = null; static readonly int[] Zeros = { -20, -18, -15, -12, -9, -6 };
        void MakeVu()
        {
            vuL = new Dial("L"); vuR = new Dial("R") { Margin = new Thickness(16, 0, 0, 0) }; barL = new Dial("L", true); barR = new Dial("R", true) { Margin = new Thickness(16, 0, 0, 0) }; Action<StackPanel, Dial, Dial> put = (box, l, r) => { box.Children.Add(l); box.Children.Add(r); box.MouseLeftButtonUp += (o, e) => { e.Handled = true; VuMenu(box); }; box.MouseRightButtonUp += (o, e) => { e.Handled = true; VuMenu(box); }; };
            put(F<StackPanel>("GazeVu"), vuL, vuR); put(F<StackPanel>("LevelVuRow"), barL, barR); F<Viewbox>("LevelVu").SizeChanged += (o, e) => { double k = Dots * e.NewSize.Height / Dial.H; if (k > 0) { barL.Sharp(k); barR.Sharp(k); } };
        }
        double Dots { get { var s = PresentationSource.FromVisual(w); return s == null ? 1 : s.CompositionTarget.TransformToDevice.M11; } }
        void SetVu(bool on) { vu = on; ShowVu(); SaveState(); UpdateStatus(); }
        void SetVuBar(bool on) { vuBar = on; ShowVu(); SaveState(); UpdateStatus(); }
        bool VuSeen { get { return w.WindowState != WindowState.Minimized && (vu && gaze || vuBar && F<Viewbox>("LevelVu").IsVisible && !gaze); } }
        void PaintVu() { if (vuL == null) return; foreach (var d in new[] { vuL, vuR, barL, barR }) d.Show(vuWarm, accentNow); }
        void ShowVu() { F<StackPanel>("GazeVu").Visibility = vu && gaze ? Visibility.Visible : Visibility.Collapsed; F<Viewbox>("LevelVu").Visibility = vuBar ? Visibility.Visible : Visibility.Collapsed; meterHost.Visibility = vuBar ? Visibility.Collapsed : Visibility.Visible; PaintVu(); FitGaze(); RunVu(VuSeen); }
        ContextMenu VuMenu(StackPanel at) { var m = MenuAt(at, PlacementMode.MousePoint); FillVu(m); if (!test) m.IsOpen = true; return m; }
        void FillVu(ContextMenu m)
        {
            m.Items.Clear(); Action<string, Action, bool> add = (head, act, on) => { Add(m, head, delegate { act(); ShowVu(); SaveState(); FillVu(m); }, on); ((MenuItem)m.Items[m.Items.Count - 1]).StaysOpenOnClick = true; };
            add(Lang.S("Mặt tối"), delegate { vuWarm = false; }, !vuWarm); add(Lang.S("Mặt cổ điển"), delegate { vuWarm = true; }, vuWarm); m.Items.Add(new MenuItem { Header = Lang.S("Mức 0 VU"), IsEnabled = false, Style = (Style)w.FindResource(typeof(MenuItem)) }); foreach (int z in Zeros) { int v = z; add("−" + -v + " dBFS", delegate { vuZero = v; }, Math.Abs(vuZero - v) < 0.5); }
        }
        // Larger on a larger screen. Returns the room it takes.
        double SizeVu(double wide, double tall) { double k = Math.Max(0.7, Math.Min(1.5, Math.Min(tall / 1000, wide * 0.85 / (2 * Dial.W + 16)))); F<StackPanel>("GazeVu").LayoutTransform = new ScaleTransform(k, k); vuL.Sharp(Dots * k); vuR.Sharp(Dots * k); return Dial.H * k + 20; }
        void RunVu(bool on) { if (on == vuRuns) return; vuRuns = on; vuLast = TimeSpan.Zero; if (on) CompositionTarget.Rendering += VuFrame; else CompositionTarget.Rendering -= VuFrame; }
        void VuFrame(object o, EventArgs e) { if (!Pace.Due(e)) return; var now = ((RenderingEventArgs)e).RenderingTime; double dt = (now - vuLast).TotalSeconds; if (dt <= 0) return; bool first = vuLast == TimeSpan.Zero; vuLast = now; if (!VuSeen || !StepVu(first ? 0.016 : Math.Min(dt, 0.1))) RunVu(false); } // at rest or out of sight: Tick starts it again

        // The songs of this app are measured as they are. Of other apps Windows tells only the peaks; the mean of music lies about 9 dB below them.
        bool StepVu(double dt)
        {
            bool any; try { any = vuFrom != null ? vuFrom(vuNow) : ours ? player.Playing && player.Both(vuNow) : Theirs(); } catch (COMException) { any = false; } if (!any) Array.Clear(vuNow, 0, 4);
            double unit = Math.PI / 2 / Math.Pow(10, vuZero / 20) * Dial.Place(0); bool more = false; foreach (var d in new[] { vuL, barL }) more |= d.Step(dt, vuNow[0] * unit, vuNow[2] > 0.89); foreach (var d in new[] { vuR, barR }) more |= d.Step(dt, vuNow[1] * unit, vuNow[3] > 0.89); return more || vuNow[0] + vuNow[1] > 0.0005; // lamp: within 1 dB of the top
        }
        bool Theirs() { double a, b; if (!meter.Sides(out a, out b)) return false; vuNow[2] = a; vuNow[3] = b; vuNow[0] = a * 0.355 * 2 / Math.PI; vuNow[1] = b * 0.355 * 2 / Math.PI; return true; }
    }
}