using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace EqGon
{
    // The picture as seen through the bounds: clear glass, so it only turns a touch softer. Drawn only when the shape or the picture changes.
    public class ZonePane : FrameworkElement
    {
        Geometry shape; System.Windows.Media.Imaging.BitmapSource of; ImageSource soft; double softness;
        public ZonePane() { IsHitTestVisible = false; ClipToBounds = true; }
        public void Shape(Geometry g) { if (g == shape) return; shape = g; InvalidateVisual(); }
        public void Show(System.Windows.Media.Imaging.BitmapSource b, double amount) // amount: as soft as the picture around it, at the least a little
        {
            amount = Math.Max(0.05, amount); if (b == of && amount == softness) return; of = b; softness = amount; if (b == null) { soft = null; InvalidateVisual(); return; }
            System.Threading.ThreadPool.QueueUserWorkItem(delegate { ImageSource s = null; try { s = Backdrop.Soften(b, amount); } catch (Exception) { } Dispatcher.BeginInvoke((Action)delegate { if (of == b && softness == amount) { soft = s; InvalidateVisual(); } }); });
        }
        Brush Seen()
        {
            double w = ActualWidth, h = ActualHeight, k = Math.Max(w / soft.Width, h / soft.Height) * 1.008, W = soft.Width * k, H = soft.Height * k; var b = new ImageBrush(soft) { Stretch = Stretch.Fill, TileMode = TileMode.FlipXY, ViewportUnits = BrushMappingMode.Absolute, Viewport = new Rect((w - W) / 2, (h - H) / 2, W, H) }; b.Freeze(); return b;
        }
        protected override void OnRender(DrawingContext d)
        {
            if (shape == null || soft == null || ActualWidth < 10 || ActualHeight < 10) return; var f = Graph.Frame(RenderSize); d.PushClip(new RectangleGeometry(new Rect(0, f.Y - 10, ActualWidth, f.Height + 20)));
            d.PushOpacity(0.35); d.DrawGeometry(Seen(), null, shape); d.Pop(); d.Pop(); // the picture a second time makes the bounds lighter than what is around them: only a hint of that
        }
    }

    public class Graph : FrameworkElement
    {
        public Preset Preset = new Preset();
        public bool EqOn = true, ShowZone = true, After = false;
        public int Selected = -1, Solo; // Solo: the regions being listened to, one bit each; 0 = everything
        public Preset Other; public bool Locked, ShowsB; // comparing: the other curve, and no editing
        public event Action<int, bool> SoloClick; // region, Ctrl held
        public event Action EditStart, Edited, SelectionChanged;
        public event Action<double, double> AddAt;
        public event Action<int> RemoveAt;

        const double L = 46, R = 16, T = 46, B = 56;
        int drag = -1; bool moved; DateTime lastWheel;
        static readonly Color[] PaletteDark = { C("#6EE7B7"), C("#FDBA74"), C("#C4B5FD"), C("#67E8F9"), C("#FCA5A5"), C("#93C5FD"), C("#F9A8D4"), C("#FDE68A") }, PaletteDay = { C("#0A7A54"), C("#A95708"), C("#6B46CE"), C("#087289"), C("#BF3535"), C("#255FB2"), C("#AC2F77"), C("#7C5E00") }; static Color[] Palette;
        static Color C(string s) { return (Color)ColorConverter.ConvertFromString(s); }
        public static Brush BandBrush(int i) { var p = Skin.Light ? PaletteDay : PaletteDark; return Fr(new SolidColorBrush(p[i % p.Length])); } // for the rows beside the graph
        static Brush Fr(Brush b) { b.Freeze(); return b; }
        static Brush DimPlain, DimLight, Dark, Ink, Strip, StripClear, Notch, Shade, ZoneFill; static Pen GridPlain, GridLight, ZeroPlain, ZeroLight, TargetPen, ProbePen, MainA, MainB, ThinA, ThinB, Plain, ZoneEdge; static Pen[] ZoneGlow, ZoneDrop; static Color ColA, ColB; static Graph() { Dress(); }
        public static double ZoneLook = 0.5; // how clearly the bounds are drawn, 0 to 1
        // Everything with a colour of its own, for the dark window or the light one.
        public static void Dress()
        {
            bool day = Skin.Day; Func<string, string, string> c = (dark, light) => day ? light : dark; Func<string, string, Brush> b = (x, y) => Fr(new SolidColorBrush(C(c(x, y)))); Func<string, string, double, Pen> p = (x, y, w) => P(c(x, y), w); Palette = day ? PaletteDay : PaletteDark;
            DimPlain = b("#7D8A99", "#66645D"); DimLight = b(Skin.Light ? "#F4F6F9" : "#C3CCD8", "#3D3B36"); Dark = b("#0A0D11", "#FFFFFF"); Ink = b("#FFFFFF", "#141413"); Strip = b("#141A21", "#F0EEE6"); StripClear = b("#22EAF4FF", "#B4F8F7F2"); Notch = b("#26EAF4FF", "#2A1F1E1A"); Shade = b("#960A0D11", "#A8F8F7F2");
            GridPlain = p("#171D25", "#EDEBE3", 1); GridLight = p(Skin.Light ? "#2AFFFFFF" : "#1CFFFFFF", "#1A1F1E1A", 1); ZeroPlain = p("#36414E", "#B9B6AA", 1); ZeroLight = p("#60FFFFFF", "#661F1E1A", 1); TargetPen = Dashes(c("#F0ABFC", "#A92FB8")); ProbePen = p("#FB923C", "#D9660B", 1.8);
            string one = c("#5EEAD4", "#0B8C7C"), two = c("#FB923C", "#D9660B"); ColA = C(one); ColB = C(two); MainA = MakeMain(one); MainB = MakeMain(two); ThinA = P(one, 1.6); ThinB = P(two, 1.6); Plain = p("#8792A0", "#8E8C83", 1.4);
            byte tone = (byte)(day ? 20 : 255); double v = ZoneLook, k = v <= 0.5 ? 0.15 + 1.7 * v : 1 + 4.8 * (v - 0.5); Func<int, byte> a = x => (byte)Math.Min(255, Math.Round(x * k));
            ZoneFill = day ? Sheen(tone, a(13), a(8), a(11)) : Sheen(tone, a(15), a(7), a(10)); ZoneEdge = Rim(day ? Sheen(tone, a(60), a(34), a(46)) : Sheen(tone, a(74), a(38), a(54)), v > 0.5 ? 1 + 1.2 * (v - 0.5) : 1); ZoneGlow = Fading(255, a(1), 14); ZoneDrop = Fading(0, a(day ? 1 : 3), 12); ZoneLight = P("#" + a(48).ToString("X2") + "FFFFFF", 2.4); // quiet on purpose: a guide behind the curve, not a thing to look at
        }
        static Pen P(string c, double w) { var p = new Pen(new SolidColorBrush(C(c)), w); p.Freeze(); return p; }
        public bool ShowCurve = true; bool Bare { get { return !ShowCurve && Other == null; } } // off: no curves and no band dots, to look at the spectrum and the picture; nothing can be dragged then. Comparing needs them, so there they stay
        public bool OnPicture; // lighter text and lines over a picture
        Brush Dim { get { return OnPicture ? DimLight : DimPlain; } }
        Pen Grid { get { return OnPicture ? GridLight : GridPlain; } }
        Pen Zero { get { return OnPicture ? ZeroLight : ZeroPlain; } }

        public Graph() { ClipToBounds = true; Focusable = true; FocusVisualStyle = null; Cursor = Cursors.Cross; } // the dotted frame of Windows is black: never seen in the dark, ugly by day

        public static Rect Frame(Size s) { return new Rect(L, T, Math.Max(10, s.Width - L - R), Math.Max(10, s.Height - T - B)); }
        public bool ShowGrid = true; // off: no lines, numbers or region names, just the curve on the picture
        public Target Target; // the curve to aim for, null = none
        static Pen Dashes(string c) { var p = new Pen(new SolidColorBrush(C(c)), 1.8) { DashStyle = new DashStyle(new double[] { 4, 2.5 }, 0), DashCap = PenLineCap.Flat }; p.Freeze(); return p; }
        void DrawTarget(DrawingContext d, double[] t)
        {
            d.PushClip(new RectangleGeometry(new Rect(L, 0, X(Zone.Top) - L, ActualHeight))); d.DrawGeometry(null, TargetPen, Curve(f => Zone.At(t, f), false)); d.Pop(); // rigs do not agree above that
        }
        public double Probe; // pitch of the test tone, 0 = none
        public bool Hidden; // blind test: nothing that tells the two EQs apart
        double W { get { return Math.Max(10, ActualWidth - L - R); } }
        double H { get { return Math.Max(10, ActualHeight - T - B); } }
        double Range
        {
            get
            {
                double m = 0; foreach (var b in Preset.Bands) if (b.HasGain) m = Math.Max(m, Math.Abs(b.G));
                m = Math.Max(m, Preset.Peak()); return m <= 11 ? 12 : m <= 19 ? 20 : 32;
            }
        }
        double range = 12, dragGain, dragDb; double[] total;

        // Common names for the parts of the range; the borders are a convention, not a standard.
        public static readonly string[] RegionName = { "Sub bass", "Mid bass", "Low mid", "Mid", "High mid", "Treble", "Air" };
        public static readonly double[] RegionEdge = { 20, 60, 200, 500, 2000, 5000, 10000, 20000 };
        public static int RegionOf(double f) { int i = 0; while (i < RegionName.Length - 1 && f >= RegionEdge[i + 1]) i++; return i; }
        public static string RegionAt(double f) { return RegionName[RegionOf(f)]; }
        public const int AllRegions = 127;
        // Neighbouring regions of a selection joined together: { first, last } pairs.
        public static List<int[]> Runs(int mask)
        {
            var l = new List<int[]>();
            for (int i = 0; i < RegionName.Length; i++) if ((mask >> i & 1) != 0) { if (l.Count > 0 && l[l.Count - 1][1] == i - 1) l[l.Count - 1][1] = i; else l.Add(new[] { i, i }); }
            return l;
        }

        // Separate regions cannot be cut out by filters in a row: each run gets its own copy of the sound, then they are added up again.
        public static string SoloBranches(int mask)
        {
            var runs = Runs(mask); if (runs.Count < 2) return ""; var s = new System.Text.StringBuilder("Copy:");
            for (int k = 0; k < runs.Count; k++) s.Append(" V" + k + "L=L V" + k + "R=R"); s.Append("\r\n");
            for (int k = 0; k < runs.Count; k++)
            {
                s.Append("Channel: V" + k + "L V" + k + "R\r\n"); int n = 0;
                foreach (var b in SoloBands(runs[k][0], runs[k][1])) s.Append("Filter " + (++n) + ": " + b.ToApo() + "\r\n");
            }
            s.Append("Channel: all\r\nCopy:"); foreach (var c in "LR") { s.Append(" " + c + "="); for (int k = 0; k < runs.Count; k++) s.Append((k > 0 ? "+V" : "V") + k + c); }
            return s.Append("\r\n").ToString();
        }

        // Filters that leave only regions i to j (24 dB/oct on both sides); the open ends need none.
        public static List<Band> SoloBands(int i, int j)
        {
            var l = new List<Band>();
            foreach (double q in new double[] { 0.54, 1.31 })
            {
                if (i > 0) l.Add(new Band { Type = "HPQ", F = RegionEdge[i], Q = q });
                if (j < RegionName.Length - 1) l.Add(new Band { Type = "LPQ", F = RegionEdge[j + 1], Q = q });
            }
            return l;
        }
        public static string RegionLabel(int mask) { var l = new List<string>(); for (int i = 0; i < RegionName.Length; i++) if ((mask >> i & 1) != 0) l.Add(RegionName[i]); return string.Join(" + ", l); }
        public int RegionHit(Point m) { return ShowGrid && m.Y >= T + H + 26 && m.Y <= T + H + 50 && m.X >= L && m.X <= L + W ? RegionOf(FreqAt(m.X)) : -1; }
        public Point RegionPoint(int i) { return new Point((X(RegionEdge[i]) + X(RegionEdge[i + 1])) / 2, T + H + 38); }


        void DrawRegions(DrawingContext d)
        {
            // One strip in the manner of the switches above the graph; the region in use is a lit piece of it.
            int on = Selected >= 0 && Selected < Preset.Bands.Count ? RegionOf(Preset.Bands[Selected].F) : -1; double y = T + H + 27, tall = 22; d.DrawRoundedRectangle(OnPicture ? StripClear : Strip, null, new Rect(L, y, W, tall), 8, 8);
            for (int i = 0; i < RegionName.Length; i++)
            {
                double x = X(RegionEdge[i]), w = X(RegionEdge[i + 1]) - x; bool solo = (Solo >> i & 1) != 0; if (i > 0 && !solo && i != on && i - 1 != on && (Solo >> i - 1 & 1) == 0) d.DrawRectangle(Notch, null, new Rect(Math.Round(x) - 0.5, y + 6, 1, tall - 12));
                Brush ink = solo ? Dark : i == on ? Ink : Dim; if (solo || i == on) d.DrawRoundedRectangle(solo ? Main.Brush : new SolidColorBrush(Palette[Selected % Palette.Length]) { Opacity = 0.3 }, null, new Rect(x + 2, y + 2, Math.Max(1, w - 4), tall - 4), 6, 6);
                var t = Txt(RegionName[i], 11, ink, i == on || solo); if (t.Width > w - 6) t = Txt(RegionName[i], 9, ink); if (t.Width <= w) d.DrawText(t, new Point(x + (w - t.Width) / 2, y + tall / 2 - t.Height / 2));
            }
        }
        // The region being listened to: two lines up from its button, a light tint between them, the rest dimmed.
        // Everything in the accent colour. While two EQs are compared, A stays teal, so it never looks like the orange B.
        static Color accent; static Brush Tint; static Pen Edge, Main;
        public static void SetAccent(Color c) { accent = c; Tint = Fr(new SolidColorBrush(Color.FromArgb(20, c.R, c.G, c.B))); string s = c.ToString(); Edge = P(s, 1.5); Main = MakeMain(s); }
        void DrawSolo(DrawingContext d)
        {
            if (Solo == 0) return; double end = T + H + 30, from = L;
            foreach (var run in Runs(Solo))
            {
                double a = X(RegionEdge[run[0]]) + 1, b = X(RegionEdge[run[1] + 1]) - 1;
                d.DrawRectangle(Shade, null, new Rect(from, T, Math.Max(0, a - from), H)); from = b;
                d.DrawRectangle(Tint, null, new Rect(a, T, b - a, H));
                d.DrawLine(Edge, new Point(a, end), new Point(a, T)); d.DrawLine(Edge, new Point(b, end), new Point(b, T));
            }
            d.DrawRectangle(Shade, null, new Rect(from, T, Math.Max(0, L + W - from), H));
        }

        // What is heard: the Cosmo with the EQ (or without it while the EQ is off).
        double[] Heard() { return Zone.Total(EqOn ? Preset : new Preset()); }
        double X(double f) { return L + W * Math.Log10(f / 20) / 3; }
        double Y(double db) { return T + H * (0.5 - db / range / 2); }
        double FreqAt(double x) { return 20 * Math.Pow(1000, (x - L) / W); }
        double DbAt(double y) { return (0.5 - (y - T) / H) * 2 * range; }
        public Point Node(Band b)
        {
            double f = Math.Max(20, Math.Min(20000, b.F));
            if (After) return new Point(X(f), Y(Zone.At(total ?? (total = Heard()), f)));
            return new Point(X(f), Y(b.HasGain ? b.G : 0));
        }

        // On a bright picture the text is dark, and a picture that is bright as a whole may still be dark right there: a soft light edge keeps it readable.
        static Pen ZoneLight; static readonly Pen Halo = P("#96FAF9F5", 3.4), HaloDark = P("#96101418", 3.4); static readonly Brush Pale = Fr(new SolidColorBrush(C("#F7F8FA")));
        void Say(DrawingContext d, FormattedText t, Point at) { if (Skin.Day && OnPicture) { bool dark = Seen(new Rect(at, new Size(t.Width, t.Height))) < 134; if (dark) t.SetForegroundBrush(Pale); d.DrawGeometry(null, dark ? HaloDark : Halo, t.BuildGeometry(at)); } d.DrawText(t, at); }
        // How light the picture is behind a piece of text, 0 to 255. It fills the graph the way Backdrop.Fill lays it. Below 134 pale text reads better than dark.
        double[,] lights; double lightW, lightH, shown; public void See(double[,] map, double w, double h, double part) { if (lights == map && Math.Abs(shown - part) < 0.01) return; lights = map; lightW = w; lightH = h; shown = part; InvalidateVisual(); }
        public double Seen(Rect r)
        {
            if (lights == null || ActualWidth < 1 || ActualHeight < 1) return 255; int nx = lights.GetLength(0), ny = lights.GetLength(1); double k = Math.Max(ActualWidth / lightW, ActualHeight / lightH) * 1.008, sum = 0; int n = 0;
            Func<double, double, double, int, int> cell = (v, size, full, count) => Math.Max(0, Math.Min(count - 1, (int)Math.Floor(((v - size / 2) / k / full + 0.5) * count)));
            for (int i = cell(r.Left, ActualWidth, lightW, nx); i <= cell(r.Right, ActualWidth, lightW, nx); i++) for (int j = cell(r.Top, ActualHeight, lightH, ny); j <= cell(r.Bottom, ActualHeight, lightH, ny); j++) { sum += lights[i, j]; n++; }
            return sum / n * shown + 255 * (1 - shown);
        }
        static FormattedText Txt(string s, double size, Brush b, bool bold = false)
        {
            return new FormattedText(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, bold ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal), size, b);
        }

        Geometry Curve(Func<double, double> db, bool fill)
        {
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                int n = (int)Math.Max(60, W / 2);
                if (fill) c.BeginFigure(new Point(L, Y(0)), true, true);
                for (int i = 0; i <= n; i++)
                {
                    double x = L + W * i / n; var p = new Point(x, Y(db(FreqAt(x))));
                    if (i == 0 && !fill) c.BeginFigure(p, false, false); else c.LineTo(p, true, true);
                }
                if (fill) c.LineTo(new Point(L + W, Y(0)), true, false);
            }
            g.Freeze(); return g;
        }

        protected override void OnRender(DrawingContext d)
        {
            total = Heard(); if (After) range = 15; else if (drag < 0) range = Range;
            d.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
            Rope = null; if (!Hidden) { var y = new double[Zone.F.Length]; for (int i = 0; i < y.Length; i++) y[i] = Y(After ? total[i] : Preset.Db(Zone.F[i])); Rope = y; }
            zone = null; if (Hidden) { if (ZoneShape != null) ZoneShape(null); var h = Txt(Lang.S("Đường EQ được ẩn khi so mù"), 14, Dim); d.DrawText(h, new Point((ActualWidth - h.Width) / 2, (ActualHeight - h.Height) / 2)); return; }
            if (ShowGrid) DrawGrid(d);
            d.PushClip(new RectangleGeometry(new Rect(0, T - 10, ActualWidth, H + 20)));
            if (After) DrawAfter(d); else DrawEq(d);
            d.Pop(); if (ZoneShape != null) ZoneShape(zone); DrawSolo(d); DrawLegend(d);
            for (int i = 0; i < Preset.Bands.Count; i++) if (i != Selected && !Bare) DrawNode(d, i);
            if (!Bare) DrawReadout(d); if (Probe > 0) d.DrawLine(ProbePen, new Point(X(Probe), T), new Point(X(Probe), T + H));
        }

        void DrawGrid(DrawingContext d)
        {
            foreach (double f in new double[] { 20, 30, 50, 100, 200, 300, 500, 1000, 2000, 3000, 5000, 10000, 20000 })
            {
                d.DrawLine(Grid, new Point(X(f), T), new Point(X(f), T + H));
                var t = Txt(f >= 1000 ? f / 1000 + "k" : f.ToString(), 11, Dim);
                Say(d, t, new Point(X(f) - t.Width / 2, T + H + 8));
            }
            double step = range <= 12 ? 3 : range <= 20 ? 5 : 8;
            for (double v = -range; v <= range + 0.01; v += step)
            {
                double y = Y(v); d.DrawLine(Math.Abs(v) < 0.01 ? Zero : Grid, new Point(L, y), new Point(L + W, y));
                var t = Txt((v > 0 ? "+" : "") + v, 11, Dim); Say(d, t, new Point(L - 10 - t.Width, y - t.Height / 2));
            }
            DrawRegions(d);
        }

        void DrawEq(DrawingContext d)
        {
            if (ShowZone) DrawZone(d); if (Target != null) DrawTarget(d, Target.ForEq(Preset)); if (Bare) return;
            if (!EqOn) d.PushOpacity(Skin.Light ? 0.55 : 0.3);
            for (int i = 0; i < Preset.Bands.Count; i++)
            {
                var b = Preset.Bands[i]; if (!b.Active) continue;
                var col = Palette[i % Palette.Length]; bool s = i == Selected;
                var fill = new SolidColorBrush(col) { Opacity = s ? 0.22 : 0.06 };
                d.DrawGeometry(fill, new Pen(new SolidColorBrush(col) { Opacity = s ? 0.8 : 0.25 }, 1), Curve(f => b.Db(f, 48000), true));
            }
            if (Other != null) { d.DrawGeometry(null, Rival, Curve(Other.Db, false)); Tails(d, Rival, Other.Db); }
            var grad = Under(ShowsB ? ColB : Locked ? ColA : accent);
            d.DrawGeometry(grad, null, Curve(Preset.Db, true));
            var main = Curve(Preset.Db, false); Shadow(d, main); d.DrawGeometry(null, Curr, main); Tails(d, Curr, Preset.Db);
            if (!EqOn) d.Pop();
        }

        // A is always teal and B always orange; the one being played is the thick curve.
        Pen Curr { get { return ShowsB ? MainB : Locked ? MainA : Main; } }
        Pen Rival { get { return ShowsB ? ThinA : ThinB; } }

        // Between 20 Hz and 20 kHz a curve is always drawn in full, it is there to work with. With the spectrum on it goes on a little
        // outside, where it dies away like the light around it instead of stopping short.
        bool melt; public bool Melt { get { return melt; } set { if (melt == value) return; melt = value; InvalidateVisual(); } }
        void Tails(DrawingContext d, Pen pen, Func<double, double> db, double right = 1)
        {
            if (!melt || pen == null) return; var c = ((SolidColorBrush)pen.Brush).Color;
            foreach (int way in new[] { -1, 1 })
            {
                double x = way < 0 ? L : L + W, end = way < 0 ? 0 : ActualWidth, y = Y(db(FreqAt(x))), step = Math.Max(-4, Math.Min(4, (y - Y(db(FreqAt(x - way * 8)))) / 2));
                var g = new StreamGeometry(); using (var k = g.Open()) { k.BeginFigure(new Point(x, y), false, false); while ((end - x) * way > 0) { x += way * 4; y += step; step *= 0.8; k.LineTo(new Point(x, y), true, true); } } g.Freeze();
                var b = new LinearGradientBrush { MappingMode = BrushMappingMode.Absolute, StartPoint = new Point(way < 0 ? L : L + W, 0), EndPoint = new Point(end, 0) };
                foreach (double s in new[] { 0, 0.25, 0.5, 0.75, 1 }) b.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(c.A * (way > 0 ? right : 1) * (1 - s) * (1 - s)), c.R, c.G, c.B), s)); var o = new Pen(b, pen.Thickness) { LineJoin = PenLineJoin.Round }; o.Freeze(); d.DrawGeometry(null, o, g);
            }
        }
        // By day the picture is brighter than at night, so the curve gets a thin dark edge there.
        static readonly Pen Edge1 = P("#38000000", 7), Edge2 = P("#50000000", 4.6), Halo1 = P("#48FFFFFF", 7), Halo2 = P("#70FFFFFF", 4.6); // a light edge where the curve is dark, on a bright picture
        void Shadow(DrawingContext d, Geometry g) { if (!Skin.Light || Skin.Day && !OnPicture) return; d.DrawGeometry(null, Skin.Day ? Halo1 : Edge1, g); d.DrawGeometry(null, Skin.Day ? Halo2 : Edge2, g); }
        static Brush Under(Color c) { return new LinearGradientBrush(Color.FromArgb(60, c.R, c.G, c.B), Color.FromArgb(0, c.R, c.G, c.B), 90); }
        static Pen MakeMain(string c) { var p = new Pen(new SolidColorBrush(C(c)), 2.8) { LineJoin = PenLineJoin.Round }; p.Freeze(); return p; }

        void DrawAfter(DrawingContext d)
        {
            if (ShowZone) Area(d, Zone.Hi, Zone.Lo); if (Target != null) DrawTarget(d, Target.ForSound()); if (Bare) return;
            var raw = Zone.Total(new Preset()); var now = total;
            d.DrawGeometry(null, Plain, Curve(f => Zone.At(raw, f), false)); Tails(d, Plain, f => Zone.At(raw, f));
            if (Other != null) { var o = Zone.Total(Other); d.DrawGeometry(null, Rival, Curve(f => Zone.At(o, f), false)); Tails(d, Rival, f => Zone.At(o, f)); }
            // Above 10 kHz the measurement depends on seating, so that part is drawn faint.
            double x = X(Zone.Top); var g = Curve(f => Zone.At(now, f), false); Shadow(d, g);
            d.PushClip(new RectangleGeometry(new Rect(L, 0, x - L, ActualHeight))); d.DrawGeometry(null, Curr, g); d.Pop();
            d.PushClip(new RectangleGeometry(new Rect(x, 0, Math.Max(0, L + W - x), ActualHeight))); d.PushOpacity(0.35); d.DrawGeometry(null, Curr, g); d.Pop(); d.Pop(); Tails(d, Curr, f => Zone.At(now, f), 0.35);
        }

        // Names what is drawn and the rig it was measured on. With a target there are two lines.
        void DrawLegend(DrawingContext d)
        {
            double x = L, y = Target != null ? 15 : 21, end = L + W - (Selected >= 0 && Selected < Preset.Bands.Count ? 235 : 0); Action<string> say = s => { var t = Txt(s, 12, Dim); Say(d, t, new Point(x, y - t.Height / 2)); x += t.Width + 18; };
            var p = After && !EqOn ? new Preset() : Preset;
            if (After && !Bare)
            {
                var dash = new LineGeometry(new Point(x, y), new Point(x + 16, y)); Shadow(d, dash); d.DrawGeometry(null, Curr, dash); x += 23; say(Zone.Title + Lang.S(" sau EQ"));
                dash = new LineGeometry(new Point(x, y), new Point(x + 16, y)); Shadow(d, dash); d.DrawGeometry(null, Plain, dash); x += 23; say(Zone.Title + Lang.S(" gốc"));
            }
            if (ShowZone)
            {
                d.DrawRoundedRectangle(ZoneFill, ZoneEdge, new Rect(x, y - 6, 16, 12), 3, 3); x += 23; int n = Zone.PercentInside(p);
                var s = Lang.S("Vùng chuẩn (B&K 5128)") + (After ? "" : Lang.S(" cho ") + Zone.Label) + ": " + n + Lang.S("% nằm trong"); if (x + Txt(s, 12, Dim).Width > end) s = Lang.S("Vùng chuẩn (B&K 5128): ") + n + "%"; say(s);
            }
            if (Target == null) return; x = L; y = 34; d.DrawLine(TargetPen, new Point(x, y), new Point(x + 16, y)); x += 23;
            say(Target.Name + Lang.S(", đo trên ") + Target.Rig + (Zone.Own != null ? " (" + Zone.Own.By + ")" : "") + Lang.S(", lệch trung bình ") + Num.S(Math.Round(Target.Off(p), 1)) + " dB");
        }
        void DrawReadout(DrawingContext d)
        {
            if (Selected >= 0 && Selected < Preset.Bands.Count)
            {
                DrawNode(d, Selected);
                var b = Preset.Bands[Selected];
                var t = Txt("Band " + (Selected + 1) + "   " + Num.S(Math.Round(b.F)) + " Hz" + (b.HasGain ? "   " + (b.G > 0 ? "+" : "") + Num.S(b.G) + " dB" : "") + (b.HasQ ? "   Q " + Num.S(b.Q) : ""), 12, Brushes.White, true);
                double w = t.Width + 18, x = L + W - w, y = Target != null ? 1 : 9; // fixed strip above the plot, never over the curve
                d.DrawRoundedRectangle(new SolidColorBrush(C("#28313C")), null, new Rect(x, y, w, 26), 7, 7);
                d.DrawText(t, new Point(x + 9, y + 13 - t.Height / 2));
            }
        }

        // The bounds are a pane of clear glass: a faint sheen from above, one fine bright rim, light fading inwards from it and a soft shadow that stays outside.
        public double[] Rope; // height of the thick curve at each point of Zone.F, for the spectrum that lights it up; null = not shown
        public Action<Geometry> ZoneShape; Geometry zone;
        static Brush Sheen(byte t, byte a, byte b, byte c) { return Fr(new LinearGradientBrush(new GradientStopCollection { new GradientStop(Color.FromArgb(a, t, t, t), 0), new GradientStop(Color.FromArgb(b, t, t, t), 0.5), new GradientStop(Color.FromArgb(c, t, t, t), 1) }, new Point(0.1, 0), new Point(0.5, 1))); }
        static Pen Rim(Brush b, double w) { var p = new Pen(b, w) { LineJoin = PenLineJoin.Round }; p.Freeze(); return p; }
        static Pen[] Fading(byte tone, byte alpha, double wide) { var p = new Pen[7]; for (int i = 0; i < p.Length; i++) p[i] = Rim(Fr(new SolidColorBrush(Color.FromArgb(alpha, tone, tone, tone))), wide * (p.Length - i) / p.Length); return p; } // laid over each other: strongest at the line, nothing at its reach

        void DrawZone(DrawingContext d)
        {
            double[] lo, hi; Zone.ForEq(Preset, out lo, out hi); Area(d, hi, lo);
        }

        void Area(DrawingContext d, double[] hi, double[] lo)
        {
            Func<double[], Point[]> line = v => { v = Spectrum.Blur(v, 0.7); int m = v.Length; var q = new Point[m + 2]; for (int i = 0; i < m; i++) q[i + 1] = new Point(X(Zone.F[i]), Y(v[i])); double dx = q[2].X - q[1].X; q[0] = new Point(-2, q[1].Y + (q[2].Y - q[5].Y) / 3 * (L + 2) / dx); q[m + 1] = new Point(L + W + R + 2, q[m].Y + (q[m - 1].Y - q[m - 4].Y) / 3 * (R + 2) / dx); return q; }; // runs on to the edges of the panel, so the pane is not cut off beside the plot; // rounded for the eye; what counts as inside is still worked out from the exact values
            Point[] top = line(hi), low = line(lo); Array.Reverse(low); var g = new StreamGeometry(); using (var c = g.Open()) { c.BeginFigure(top[0], true, true); Spectrum.Run(c, top, true); c.LineTo(low[0], false, true); Spectrum.Run(c, low, true); }
            g.Freeze(); zone = g; var outside = new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(new Rect(0, 0, ActualWidth, ActualHeight)), g); outside.Freeze();
            d.PushClip(outside); foreach (var p in ZoneDrop) d.DrawGeometry(null, p, g); d.Pop(); d.PushClip(g); d.DrawGeometry(ZoneFill, null, g); foreach (var p in ZoneGlow) d.DrawGeometry(null, p, g); d.Pop(); if (Skin.Day && OnPicture) d.DrawGeometry(null, ZoneLight, g); d.DrawGeometry(null, ZoneEdge, g);
        }

        void DrawNode(DrawingContext d, int i)
        {
            var b = Preset.Bands[i]; var p = Node(b); bool s = i == Selected; var br = Fr(new SolidColorBrush(Palette[i % Palette.Length]));
            if (!b.On || !EqOn) d.PushOpacity(Skin.Light ? 0.65 : 0.4);
            d.DrawEllipse(s ? br : Dark, new Pen(br, 2), p, s ? 13 : 10.5, s ? 13 : 10.5);
            var t = Txt((i + 1).ToString(), s ? 12 : 11, s ? Dark : br, true);
            d.DrawText(t, new Point(p.X - t.Width / 2, p.Y - t.Height / 2));
            if (!b.On || !EqOn) d.Pop();
        }

        int Hit(Point m)
        {
            int best = -1; double bd = 18; if (Bare) return best;
            for (int i = 0; i < Preset.Bands.Count; i++)
            {
                double q = (Node(Preset.Bands[i]) - m).Length - (i == Selected ? 3 : 0);
                if (q < bd) { bd = q; best = i; }
            }
            return best;
        }

        public void Select(int i) { if (Selected != i) { Selected = i; InvalidateVisual(); if (SelectionChanged != null) SelectionChanged(); } }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            Focus(); var m = e.GetPosition(this); if (ClickRegion(m, (Keyboard.Modifiers & ModifierKeys.Control) != 0) || Locked || Bare) return; int h = Hit(m);
            if (h < 0 && e.ClickCount == 2)
            {
                if (AddAt != null) AddAt(Math.Max(20, Math.Min(20000, FreqAt(m.X))), Math.Max(-12, Math.Min(12, DbAt(m.Y) - (After ? Zone.At(Heard(), Math.Max(20, Math.Min(20000, FreqAt(m.X)))) : 0))));
                return;
            }
            if (Press(m)) CaptureMouse();
        }

        public bool ClickRegion(Point m) { return ClickRegion(m, false); }
        public bool ClickRegion(Point m, bool add) { int r = Hidden ? -1 : RegionHit(m); if (r >= 0 && SoloClick != null) SoloClick(r, add); return r >= 0; }

        public bool Press(Point m) { int h = Hit(m); Select(h); drag = h; moved = false; if (h >= 0) { dragGain = Preset.Bands[h].G; dragDb = DbAt(m.Y); } return h >= 0; }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            var m = e.GetPosition(this);
            if (drag < 0 && RegionHit(m) >= 0) { Cursor = Cursors.Hand; ToolTip = Lang.S("Bấm để nghe riêng vùng này, bấm lại để nghe đủ.\nCtrl + bấm để thêm hoặc bớt vùng."); return; }
            if (ToolTip != null) ToolTip = null; if (Locked || Bare) { Cursor = Cursors.Arrow; return; }
            if (drag < 0) { Cursor = Hit(m) >= 0 ? Cursors.Hand : Cursors.Cross; return; }
            DragTo(m);
        }

        public void DragTo(Point m)
        {
            if (!moved) { moved = true; if (EditStart != null) EditStart(); }
            var b = Preset.Bands[drag];
            double f = Math.Max(20, Math.Min(20000, FreqAt(m.X)));
            b.F = f < 100 ? Math.Round(f, 1) : f < 1000 ? Math.Round(f) : Math.Round(f / 10) * 10;
            if (b.HasGain) b.G = After ? Math.Round(Math.Max(-20, Math.Min(20, dragGain + DbAt(m.Y) - dragDb)), 1) : Math.Round(Math.Max(-range, Math.Min(range, DbAt(m.Y))), 1);
            total = null;
            InvalidateVisual(); if (Edited != null) Edited();
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { if (drag >= 0) { ReleaseMouseCapture(); } }
        protected override void OnLostMouseCapture(MouseEventArgs e) { drag = -1; InvalidateVisual(); }

        protected override void OnMouseRightButtonUp(MouseButtonEventArgs e)
        {
            if (Locked) return; int h = Hit(e.GetPosition(this)); if (h >= 0 && RemoveAt != null) RemoveAt(h);
        }

        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            if (Locked || Bare) return; int h = Hit(e.GetPosition(this)); if (h < 0) h = Selected;
            if (h < 0 || h >= Preset.Bands.Count || !Preset.Bands[h].HasQ) return;
            if ((DateTime.UtcNow - lastWheel).TotalSeconds > 1 && EditStart != null) EditStart();
            lastWheel = DateTime.UtcNow; Select(h);
            var b = Preset.Bands[h]; b.Q = Math.Round(Math.Max(0.1, Math.Min(30, b.Q * Math.Pow(1.08, e.Delta / 120.0))), 2);
            InvalidateVisual(); if (Edited != null) Edited();
        }
    }
}
