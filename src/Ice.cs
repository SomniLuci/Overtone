// Milky glass for what floats over the window: menus, small panels, dialogs. What lies below shows through softly blurred under a cloud white
// veil with one fine light rim. No gloss and no bending. The panels of the window itself stay flat.
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace EqGon
{
    public class Ice : Grid
    {
        public static FrameworkElement[] Under = new FrameworkElement[0]; // what can be seen through it, from the bottom up
        const double Pad = 36; // the blur reaches this far past the edge, so the edge itself does not fade
        readonly Grid deep = new Grid(), cut = new Grid(); readonly List<VisualBrush> looks = new List<VisualBrush>(); readonly Border veil = new Border { BorderThickness = new Thickness(1) }; Rect was; bool runs;
        public static readonly DependencyProperty RoundProperty = DependencyProperty.Register("Round", typeof(double), typeof(Ice), new PropertyMetadata(11.0, (o, e) => ((Ice)o).Shape())); public double Round { get { return (double)GetValue(RoundProperty); } set { SetValue(RoundProperty, value); } }

        public Ice()
        {
            IsHitTestVisible = false; deep.Margin = new Thickness(-Pad); deep.Effect = new BlurEffect { Radius = 12, RenderingBias = RenderingBias.Performance }; cut.Children.Add(deep); var shade = new Border(); shade.SetResourceReference(Border.BackgroundProperty, "IceShade"); cut.Children.Add(shade); Children.Add(cut); Children.Add(veil);
            veil.SetResourceReference(Border.BackgroundProperty, "IceVeil"); veil.SetResourceReference(Border.BorderBrushProperty, "IceRim"); SizeChanged += delegate { Shape(); }; IsVisibleChanged += delegate { Run(IsVisible); }; Shape();
        }
        void Shape() { veil.CornerRadius = new CornerRadius(Round); if (ActualWidth > 0) cut.Clip = new RectangleGeometry(new Rect(0, 0, ActualWidth, ActualHeight), Round, Round); }

        // Live only while it is open; closed, it holds on to nothing.
        void Run(bool on)
        {
            if (on == runs) return; runs = on; deep.Children.Clear(); looks.Clear(); was = Rect.Empty; if (!on) { CompositionTarget.Rendering -= Frame; return; }
            var ground = new Border(); ground.SetResourceReference(Border.BackgroundProperty, "Back"); deep.Children.Add(ground); // where a menu hangs out over the edge of the window
            foreach (var u in Under) { if (u.IsAncestorOf(this)) break; /* a sheet sees only what is below it, never itself or what lies on top */ var v = new VisualBrush(u) { ViewboxUnits = BrushMappingMode.Absolute, Stretch = Stretch.Fill }; looks.Add(v); deep.Children.Add(new Border { Background = v }); }
            CompositionTarget.Rendering += Frame;
        }
        void Frame(object o, EventArgs e)
        {
            if (ActualWidth < 1 || Under.Length == 0 || PresentationSource.FromVisual(this) == null || PresentationSource.FromVisual(Under[0]) == null) return;
            var a = Under[0].PointFromScreen(PointToScreen(new Point(0, 0))); var b = Under[0].PointFromScreen(PointToScreen(new Point(ActualWidth, ActualHeight))); var at = new Rect(a, b); at.Inflate(Pad, Pad); if (at == was) return; was = at; foreach (var v in looks) v.Viewbox = at;
        }

        // Puts glass under what a panel holds. The panel keeps its size and its padding.
        public static void Lay(Border p, double round)
        {
            var child = p.Child; p.Child = null; var g = new Grid(); var d = p.Padding; g.Children.Add(new Ice { Round = round - 1, Margin = new Thickness(-d.Left, -d.Top, -d.Right, -d.Bottom) }); g.Children.Add(child); p.Child = g;
            p.CornerRadius = new CornerRadius(round); p.BorderThickness = new Thickness(1); p.Background = Brushes.Transparent; p.SetResourceReference(Border.BorderBrushProperty, "IceLine"); Faint(p);
        }
        // Small text and empty tick boxes have more behind them here than on a plain sheet, so they are a little stronger.
        static readonly List<WeakReference> panels = new List<WeakReference>();
        static void Faint(FrameworkElement p) { panels.RemoveAll(w => !w.IsAlive); panels.Add(new WeakReference(p)); Ink(p); }
        static void Ink(FrameworkElement p) { p.Resources["Dim"] = Skin.Brush("IceDim"); p.Resources["Faint"] = Skin.Brush("IceTick"); }
        public static void Dress() { foreach (var w in panels) { var p = w.Target as FrameworkElement; if (p != null) Ink(p); } }

        public static Style MenuStyle(Style from)
        {
            var b = new FrameworkElementFactory(typeof(Border)); b.SetValue(Border.CornerRadiusProperty, new CornerRadius(12)); b.SetValue(Border.BorderThicknessProperty, new Thickness(1)); b.SetResourceReference(Border.BorderBrushProperty, "IceLine");
            var g = new FrameworkElementFactory(typeof(Grid)); g.AppendChild(new FrameworkElementFactory(typeof(Ice))); var i = new FrameworkElementFactory(typeof(ItemsPresenter)); i.SetValue(FrameworkElement.MarginProperty, new Thickness(5)); g.AppendChild(i); b.AppendChild(g);
            var s = new Style(typeof(ContextMenu), from); s.Setters.Add(new Setter(Control.TemplateProperty, new ControlTemplate(typeof(ContextMenu)) { VisualTree = b })); return s;
        }
    }

    public partial class App
    {
        void WireIce()
        {
            Ice.Under = new FrameworkElement[] { F<Grid>("AmbientBox"), F<Grid>("Body"), F<Grid>("Gaze"), F<Grid>("Bank"), F<Grid>("Dialog") }; w.Resources[typeof(ContextMenu)] = Ice.MenuStyle((Style)w.Resources[typeof(ContextMenu)]);
            Ice.Lay((Border)F<System.Windows.Controls.Primitives.Popup>("LookPop").Child, 16); Ice.Lay((Border)F<Grid>("Bank").Children[0], 20); Ice.Lay((Border)F<Grid>("Dialog").Children[0], 20);
        }
    }
}