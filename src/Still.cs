// The window as it looks at one moment, kept as what was drawn and not as points: taken in a blink at any size, and the graphics card
// paints it. Lies over the real window while its look changes beneath, and a growing circle opens the way to the new one.
using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace EqGon
{
    public class Still : FrameworkElement
    {
        readonly Drawing what;
        public Still(Drawing d, double scale) { what = d; IsHitTestVisible = false; CacheMode = new BitmapCache { RenderAtScale = scale, SnapsToDevicePixels = true }; }
        protected override void OnRender(DrawingContext d) { d.DrawDrawing(what); }

        public static Drawing Of(UIElement root, UIElement except)
        {
            var all = new DrawingGroup(); int n = VisualTreeHelper.GetChildrenCount(root); for (int i = 0; i < n; i++) { var v = VisualTreeHelper.GetChild(root, i) as Visual; if (v != except) Take(all, v); } if (all.CanFreeze) all.Freeze(); return all;
        }
        static void Take(DrawingGroup into, Visual v)
        {
            var u = v as UIElement; if (v == null || u != null && !u.IsVisible) return; double o = VisualTreeHelper.GetOpacity(v); if (o <= 0.002) return;
            var g = new DrawingGroup(); var at = VisualTreeHelper.GetOffset(v); var turn = VisualTreeHelper.GetTransform(v);
            if (turn != null && !turn.Value.IsIdentity) { var m = turn.Value; m.Translate(at.X, at.Y); g.Transform = new MatrixTransform(m); } else if (at.X != 0 || at.Y != 0) g.Transform = new TranslateTransform(at.X, at.Y);
            if (o < 0.999) g.Opacity = o; var clip = VisualTreeHelper.GetClip(v); if (clip != null) g.ClipGeometry = (Geometry)clip.GetCurrentValueAsFrozen(); var mask = VisualTreeHelper.GetOpacityMask(v); if (mask != null) g.OpacityMask = (Brush)mask.GetCurrentValueAsFrozen();
            var soft = v as Smooth; if (soft != null) g.Children.Add(new ImageDrawing(soft.Now(), new Rect(soft.RenderSize))); // the moving colours are made by a shader, which is not part of a drawing
            else { var own = VisualTreeHelper.GetDrawing(v); if (own != null && own.Children.Count > 0) g.Children.Add((Drawing)own.GetCurrentValueAsFrozen()); }
            int n = VisualTreeHelper.GetChildrenCount(v); for (int i = 0; i < n; i++) Take(g, VisualTreeHelper.GetChild(v, i) as Visual); if (g.Children.Count > 0) into.Children.Add(g);
        }
    }
}