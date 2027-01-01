// Live spectrum of what the default output is playing. The sound is only looked at in memory, never stored.
using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;

namespace EqGon
{
    [ComImport, Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioClient
    {
        [PreserveSig] int Initialize(int mode, int flags, long buffer, long period, IntPtr format, IntPtr session);
        int N1(); int N2(); int N3(); int N4();
        [PreserveSig] int GetMixFormat(out IntPtr format);
        int N5();
        [PreserveSig] int Start(); [PreserveSig] int Stop();
        int N6(); int N7();
        [PreserveSig] int GetService(ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object o);
    }
    [ComImport, Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioCaptureClient
    {
        [PreserveSig] int GetBuffer(out IntPtr data, out int frames, out int flags, out long pos, out long time);
        [PreserveSig] int ReleaseBuffer(int frames);
        [PreserveSig] int GetNextPacketSize(out int frames);
    }

    // The last N samples (mono, about 48 kHz) of the default playback device.
    public class Loopback
    {
        public const int N = 8192;
        readonly float[] ring = new float[N]; int at, channels, step, have; double sum;
        IAudioClient client; IAudioCaptureClient cap; float[] tmp = new float[0]; DateTime retry, check; string id = "";
        public double Rate = 48000;

        // A session of its own in Windows, hidden from the volume list: in the one shared with the player, a paused or quiet song would turn this down too, and it would hear nothing of other apps.
        static Guid session = Guid.NewGuid(); const int Flags = 0x20000 | 0x80000 | 0x20000000; // loopback, volume not remembered, not listed
        public static bool Barred; // tests: never listens to the device, whatever happens
        bool Open()
        {
            if (Barred || DateTime.UtcNow < retry) return false; retry = DateTime.UtcNow.AddSeconds(2);
            IMMDevice d; object o; Guid iid = typeof(IAudioClient).GUID; IntPtr f;
            if (((IMMDeviceEnumerator)(object)new MMDeviceEnumerator()).GetDefaultAudioEndpoint(0, 1, out d) != 0 || d.Activate(ref iid, 23, IntPtr.Zero, out o) != 0) return false;
            if (d.GetId(out id) != 0) id = ""; var c = (IAudioClient)o; if (c.GetMixFormat(out f) != 0) return false;
            int rate = Marshal.ReadInt32(f, 4), bits = Marshal.ReadInt16(f, 14); channels = Marshal.ReadInt16(f, 2);
            int hr = -1; if (bits == 32) { var s = Marshal.AllocHGlobal(16); try { Marshal.StructureToPtr(session, s, false); hr = c.Initialize(0, Flags, 5000000, 0, f, s); } finally { Marshal.FreeHGlobal(s); } } Marshal.FreeCoTaskMem(f); if (hr != 0) { Marshal.ReleaseComObject(c); return false; }
            iid = typeof(IAudioCaptureClient).GUID; if (c.GetService(ref iid, out o) != 0 || c.Start() != 0) return false;
            client = c; cap = (IAudioCaptureClient)o; step = Math.Max(1, (int)Math.Round(rate / 48000.0)); Rate = (double)rate / step; have = 0; sum = 0; return true;
        }

        public void Close() { if (client != null) { try { client.Stop(); } catch (COMException) { } Marshal.ReleaseComObject(cap); Marshal.ReleaseComObject(client); } client = null; cap = null; retry = DateTime.MinValue; }

        // Takes in what arrived since last time. False = nothing new (silence sends no data at all).
        public bool Read()
        {
            try
            {
                // An open capture stays on its device, so follow Windows when it switches to another one.
                if (client != null && DateTime.UtcNow >= check) { check = DateTime.UtcNow.AddSeconds(0.5); if (Output.DefaultId() != id) Close(); }
                if (client == null && !Open()) return false;
                bool any = false; int n;
                while (true)
                {
                    int hr = cap.GetNextPacketSize(out n); if (hr != 0) { Close(); retry = DateTime.UtcNow.AddSeconds(1); return false; }
                    if (n == 0) return any;
                    IntPtr p; int flags; long a, b; if (cap.GetBuffer(out p, out n, out flags, out a, out b) != 0) return any;
                    int len = n * channels; bool silent = (flags & 2) != 0; if (tmp.Length < len) tmp = new float[len]; if (!silent) Marshal.Copy(p, tmp, 0, len);
                    cap.ReleaseBuffer(n); any = true;
                    for (int i = 0; i < n; i++)
                    {
                        if (!silent) { double v = 0; for (int k = 0; k < channels; k++) v += tmp[i * channels + k]; if (v > -64 && v < 64) sum += v / Math.Min(2, channels); } // anything else is no sound, and one such value would spoil all that follows
                        if (++have >= step) { ring[at] = (float)(sum / step); at = (at + 1) % N; have = 0; sum = 0; }
                    }
                }
            }
            catch (COMException) { client = null; cap = null; return false; }
        }

        public void Copy(double[] to) { for (int i = 0; i < N; i++) to[i] = ring[(at + i) % N]; }
    }

    // Drawn behind the graph with the same frame, so a hump sits exactly above its frequency.
    public class Spectrum : FrameworkElement
    {
        readonly Loopback src = new Loopback(); readonly double[] x = new double[Loopback.N], y = new double[Loopback.N], level = new double[121], shown = new double[121]; double top = -50; bool blank = true, moving; TimeSpan last;
        static readonly Pen Line = MakePen(); Brush fill; Rect fillFor;
        static Pen MakePen() { var p = new Pen(new SolidColorBrush(Color.FromArgb(120, 150, 180, 230)), 1.3) { LineJoin = PenLineJoin.Round }; p.Freeze(); return p; }
        public double[] Levels { get { return level; } }

        public Spectrum() { IsHitTestVisible = false; ClipToBounds = true; RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.Linear); Stop(); }

        public Action<string> Trouble; int again; bool wasOwn; // Trouble: told once when listening stays mute although there is sound
        public void Stop() { src.Close(); again = 0; top = -50; Move(false); for (int i = 0; i < level.Length; i++) level[i] = shown[i] = -120; if (!blank) { blank = true; InvalidateVisual(); } }

        // While it is on show the sound is measured 60 times a second and the curve glides on every frame of the screen, whatever its rate.
        void Move(bool on) { if (on == moving) return; moving = on; last = TimeSpan.Zero; if (on) CompositionTarget.Rendering += Glide; else CompositionTarget.Rendering -= Glide; }

        void Glide(object o, EventArgs a)
        {
            if (!Pace.Due(a)) return; var now = ((RenderingEventArgs)a).RenderingTime; double dt = (now - last).TotalSeconds; if (dt <= 0) return; last = now; dt = Math.Min(dt, 0.1); Frames++;
            wait += dt; if (goal == null || wait >= (Pace.Light ? 0.012 : 0.0155)) { Measure(Math.Min(wait, 0.1), heard); wait = 0; glided = clock.Elapsed.TotalSeconds; goal = Smooth(level); } Step(dt, goal);
        }
        readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew(); double wait, glided = -1, heard; double[] goal; public int Frames;

        // Quick to rise, slow to fall.
        public void Step(double dt) { Step(dt, Smooth(level)); }
        void Step(double dt, double[] t)
        {
            double up = 1 - Math.Exp(-dt / 0.045), down = 1 - Math.Exp(-dt / 0.18);
            for (int i = 0; i < t.Length; i++) shown[i] += (t[i] - shown[i]) * (t[i] > shown[i] ? up : down);
            if (look == 0 || also == 0) Calm(dt); InvalidateVisual();
        }

        public Func<double[], double> Own; public double[] Tilt; // Own: the sound of the player and its rate, no capturing needed; 0 = another app plays, listen to Windows. Tilt: what the EQ still does to it afterwards, dB
        bool draws = true; double deaf; // deaf: how long nothing came although there is sound, seconds
        public bool Draws { get { return draws; } set { if (draws == value) return; draws = value; Visibility = value ? Visibility.Visible : Visibility.Hidden; if (!value) { src.Close(); Move(false); } } } // off: only measured, for the ambient colours
        public bool Hears { get { return !blank; } }
        public void Update(double loud = 0) { heard = loud; if (!moving || clock.Elapsed.TotalSeconds - glided > 0.1) { Measure(0.05, loud); goal = null; } } // 20 times a second from the app; while the curve moves, its frames do the measuring
        void Measure(double dt, double loud)
        {
            double[] now = null; double own = Own == null ? 0 : Own(x); if (own != 0 != wasOwn) { wasOwn = own != 0; top = Math.Min(top, -35); } if (own < 0) { src.Close(); deaf = 0; } else if (own > 0) { src.Close(); deaf = 0; now = Analyse(x, y, own); if (Tilt != null) for (int i = 0; i < now.Length; i++) now[i] += Tilt[i]; } else if (!draws) { } else if (src.Read()) { src.Copy(x); now = Analyse(x, y, src.Rate); }
            double max = -120; if (now != null) max = Loudest(now); if (own == 0 && draws && loud > 0.02 && max < -100) { deaf += dt; if (deaf > 3) { deaf = 0; src.Close(); if (++again == 3 && Trouble != null) Trouble("pho: mo lai 3 lan van im, muc ra " + Num.S(loud)); } } else { deaf = 0; if (max > -100) again = 0; } max = -120; // three seconds of nothing while the output is loud: that capture is stuck, open it again
            for (int i = 0; i < level.Length; i++) { double v = now == null || double.IsNaN(now[i]) ? -120 : Math.Min(40, now[i]); level[i] = Math.Max(v, level[i] - 36 * dt); max = Math.Max(max, level[i]); }
            top = Math.Max(-55, Math.Max(max, top - 2 * dt)); bool dead = max < -100; if (dead && blank) return; if (dead != blank) InvalidateVisual(); blank = dead; Move(!dead && draws);
        }

        static double Loudest(double[] v) { double m = -120; foreach (double a in v) m = Math.Max(m, a); return m; }
        // The loudest point in each region of the graph, dB.
        public double[] Regions()
        {
            var r = new double[Graph.RegionName.Length]; for (int i = 0; i < r.Length; i++) r[i] = -120;
            for (int k = 0, g = 0; k < level.Length; k++) { while (g < r.Length - 1 && Zone.F[k] >= Graph.RegionEdge[g + 1]) g++; r[g] = Math.Max(r[g], level[k]); } return r;
        }

        // Rounds off single spikes and the thin gaps between notes, for the eye only: first the energy, then the curve itself.
        public static double[] Smooth(double[] db)
        {
            var p = new double[db.Length]; for (int i = 0; i < p.Length; i++) p[i] = Math.Pow(10, db[i] / 10); p = Blur(p, 1.0);
            for (int i = 0; i < p.Length; i++) p[i] = 10 * Math.Log10(p[i] + 1e-12); return Blur(p, 1.5);
        }
        internal static double[] Blur(double[] v, double sigma)
        {
            var r = new double[v.Length]; int n = (int)Math.Ceiling(sigma * 3);
            for (int i = 0; i < r.Length; i++) { double a = 0, w = 0; for (int k = -n; k <= n; k++) if (i + k >= 0 && i + k < v.Length) { double g = Math.Exp(-k * k / (2 * sigma * sigma)); a += g * v[i + k]; w += g; } r[i] = a / w; }
            return r;
        }
        // Energy around each of the 121 graph points (a sixth of an octave wide), so ordinary music looks level instead of falling off.
        public static double[] Analyse(double[] x, double[] y, double rate)
        {
            // Two neighbouring values go in as one complex number, and the result is taken apart again. x: afterwards the energy of each step of the scale.
            int n = x.Length, m = n / 2; var w = Angles.Of(n); if (half.Length != m) { half = new double[m]; halfIm = new double[m]; } for (int i = 0; i < m; i++) { half[i] = x[2 * i] * w.Hann[2 * i]; halfIm[i] = x[2 * i + 1] * w.Hann[2 * i + 1]; }
            Fft(half, halfIm); for (int k = 0; k < m; k++) { int j = (m - k) & (m - 1); double er = (half[k] + half[j]) / 2, ei = (halfIm[k] - halfIm[j]) / 2, or = (halfIm[k] + halfIm[j]) / 2, oi = (half[j] - half[k]) / 2, re = er + w.Cos[k] * or - w.Sin[k] * oi, im = ei + w.Cos[k] * oi + w.Sin[k] * or; x[k] = re * re + im * im; }
            var r = new double[121]; double hz = rate / n, norm = 16.0 / n / n;
            for (int i = 0; i < 121; i++)
            {
                double f = Zone.F[i], a = f / 1.0595 / hz, b = f * 1.0595 / hz, p = 0;
                if (b - a < 2) { int k = (int)(f / hz); double t = f / hz - k; p = (Pow(x, k) * (1 - t) + Pow(x, k + 1) * t) * (b - a); }
                else for (int k = (int)Math.Ceiling(a); k <= b && k < n / 2; k++) p += Pow(x, k);
                r[i] = 10 * Math.Log10(p * norm + 1e-12);
            }
            return r;
        }
        static double Pow(double[] x, int k) { return k < x.Length / 2 ? x[k] : 0; }
        [ThreadStatic] static double[] halfA, halfB; static double[] half { get { return halfA ?? (halfA = new double[0]); } set { halfA = value; } } static double[] halfIm { get { return halfB; } set { halfB = value; } }
        class Angles // for a length of n: e^(-2 pi i k / n) for the first half, and the window
        {
            public double[] Cos, Sin, Hann; static readonly Angles[] all = new Angles[32];
            public static Angles Of(int n) { int l = 0; while (1 << l < n) l++; var a = all[l]; if (a != null) return a; a = new Angles { Cos = new double[n / 2], Sin = new double[n / 2], Hann = new double[n] }; for (int i = 0; i < n; i++) { double v = 2 * Math.PI * i / n; a.Hann[i] = 0.5 - 0.5 * Math.Cos(v); if (i < n / 2) { a.Cos[i] = Math.Cos(v); a.Sin[i] = -Math.Sin(v); } } return all[l] = a; }
        }

        internal static void Fft(double[] re, double[] im)
        {
            int n = re.Length;
            for (int i = 1, j = 0; i < n; i++) { int b = n >> 1; for (; (j & b) != 0; b >>= 1) j ^= b; j ^= b; if (i < j) { double t = re[i]; re[i] = re[j]; re[j] = t; t = im[i]; im[i] = im[j]; im[j] = t; } }
            if (n < 2) return; var w = Angles.Of(n); double[] cs = w.Cos, sn = w.Sin;
            for (int i = 0; i < n; i += 2) { double a = re[i + 1], b = im[i + 1]; re[i + 1] = re[i] - a; im[i + 1] = im[i] - b; re[i] += a; im[i] += b; }
            for (int len = 4; len <= n; len <<= 1)
            {
                int h = len / 2, hop = n / len;
                for (int i = 0; i < n; i += len) for (int k = i, j = 0; k < i + h; k++, j += hop) { int m = k + h; double c = cs[j], s = sn[j], a = re[m] * c - im[m] * s, b = re[m] * s + im[m] * c; re[m] = re[k] - a; im[m] = im[k] - b; re[k] += a; im[k] += b; }
            }
        }
        // ---------- how it looks ----------
        public const int First = 2; // Haze, until another style is picked
        public static readonly string[] Looks = { Lang.S("Dải lụa"), Lang.S("Sáng theo EQ"), Lang.S("Quầng sáng"), "Neon", Lang.S("Sóng") };
        int look = First, also = -1, layer; bool tinted = true, low; Color accent = App.Teal; double flow; // flow: how far the silk has drifted, faster in loud music
        public Func<double[]> Rope; // where the EQ curve runs
        public int Look { get { return look; } set { look = Math.Max(0, Math.Min(Looks.Length - 1, value)); if (also == look) also = -1; fill = null; InvalidateVisual(); } }
        public int Also { get { return also; } set { also = value >= 0 && value < Looks.Length && value != look ? value : -1; fill = null; InvalidateVisual(); } } // a second look together with the first, -1 = none
        public bool Low { get { return low; } set { if (low == value) return; low = value; fill = null; InvalidateVisual(); } } // no numbers below the graph: everything stands on the lower edge of the panel
        public bool Tinted { get { return tinted; } set { tinted = value; fill = null; InvalidateVisual(); } } // in the colour of the app instead of blue
        public void Fresh() { fill = null; InvalidateVisual(); } // the window went from dark to light or back
        public Color Accent { set { if (accent == value) return; accent = value; if (tinted) { fill = null; InvalidateVisual(); } } }
        Color Tone(byte a, double light = 0) { bool day = Skin.Day; var c = tinted ? accent : day ? Color.FromRgb(58, 104, 200) : Color.FromRgb(124, 160, 236); Func<byte, byte> up = v => (byte)(day ? v * (1 - 0.3 * light) : v + (255 - v) * light); /* on white a highlight is a deeper colour, not a paler one */ return Color.FromArgb(a, up(c.R), up(c.G), up(c.B)); }
        static Brush Flat(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
        static Pen Stroke(Color c, double w) { var p = new Pen(Flat(c), w) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }; p.Freeze(); return p; }

        // The music ends at 20 Hz and 20 kHz, the light does not: it runs on to the edges of the panel and dies away there, so nothing looks cut off.
        Rect all; // the plot, but as wide as the panel
        double[] Spread(double[] v) { int n = v.Length; var o = new double[n]; for (int i = 0; i < n; i++) { double x = Math.Max(0, Math.Min(n - 1.0, (all.Left + all.Width * i / (n - 1) - fillFor.Left) / fillFor.Width * (n - 1))); int a = Math.Min(n - 2, (int)x); o[i] = v[a] + (v[a + 1] - v[a]) * (x - a); } return o; } // values of the plot, laid out over the whole width
        static double Ease(double s) { s = Math.Max(0, Math.Min(1, s)); return s * s * (3 - 2 * s); }
        const double Inside = 0.05; // how far into the plot the fading reaches: only a little, the rest of it happens outside
        double Near(double t) { double a = (fillFor.Left - all.Left) / all.Width, b = (all.Right - fillFor.Right) / all.Width; return Math.Min(t / (a + Inside), (1 - t) / (b + Inside)); } // t: 0 to 1 across the panel. 0 at its edges, 1 where nothing fades any more
        double Side(double t) { return Ease(Near(t)); } // light
        double Crisp(double t) { return Ease((Near(t) - 0.25) / 0.75); } // lines and clear shapes: gone earlier, a blur takes their place
        Point[] Reach(Point[] p) // a line goes on the way it was heading and levels out
        {
            int n = p.Length; double dx = p[1].X - p[0].X; var o = new System.Collections.Generic.List<Point>(p); Func<double, double> held = v => Math.Max(-8, Math.Min(8, v)); double a = held((p[0].Y - p[2].Y) / 2), b = held((p[n - 1].Y - p[n - 3].Y) / 2); Point q = p[0];
            while (q.X > all.Left) { q = new Point(q.X - dx, q.Y + a); a *= 0.65; o.Insert(0, q); } q = p[n - 1]; while (q.X < all.Right) { q = new Point(q.X + dx, q.Y + b); b *= 0.65; o.Add(q); } return o.ToArray();
        }
        Pen Ends(Color c, double w) { var p = new Pen(Across(all, c, c), w) { LineJoin = PenLineJoin.Round }; p.Freeze(); return p; }
        Brush Fade(byte high, byte low) { return Picture(Paint(1, 48, (x, y) => (high + (low - high) * Math.Max(0, Math.Min(1, (y - 0.15) / 0.85))) / 255.0, Tone(255), Tone(255))); }
        Brush Picture(ImageSource img) { double cw = all.Width / 120; var b = new ImageBrush(img) { Stretch = Stretch.Fill, ViewportUnits = BrushMappingMode.Absolute, Viewport = new Rect(all.Left - cw / 2, all.Top, all.Width + cw, all.Height) }; RenderOptions.SetBitmapScalingMode(b, BitmapScalingMode.Linear); return b; }

        const double Span = 45;
        double Part(double db) { return Math.Max(0, Math.Min(1, (db - top + Span) / Span)); }
        static StreamGeometry Curve(Point[] p, Rect r, bool closed)
        {
            var g = new StreamGeometry(); int n = p.Length; using (var c = g.Open())
            {
                if (closed) { c.BeginFigure(new Point(p[0].X, r.Bottom), true, true); c.LineTo(p[0], false, true); } else c.BeginFigure(p[0], false, false);
                for (int i = 0; i < n - 1; i++) { Point a = p[Math.Max(0, i - 1)], z = p[Math.Min(n - 1, i + 2)], c1 = p[i] + (p[i + 1] - a) / 6, c2 = p[i + 1] - (z - p[i]) / 6; c1.Y = Math.Min(c1.Y, r.Bottom); c2.Y = Math.Min(c2.Y, r.Bottom); c.BezierTo(c1, c2, p[i + 1], !closed, true); } // rounded, through every point
                if (closed) c.LineTo(new Point(p[n - 1].X, r.Bottom), false, false);
            }
            g.Freeze(); return g;
        }
        Point[] Points(double[] v, Rect r) { int n = v.Length; var p = new Point[n]; for (int i = 0; i < n; i++) p[i] = new Point(r.Left + r.Width * i / (n - 1), r.Bottom - r.Height * 0.85 * Part(v[i])); return p; }

        protected override void OnRender(DrawingContext d)
        {
            if (blank) return; var r = Graph.Frame(RenderSize); if (r.Width < 20 || r.Height < 20) return; if (low) r.Height = Math.Max(20, RenderSize.Height - r.Top);
            if (fill == null || fillFor != r || all.Width != RenderSize.Width)
            {
                fillFor = r; all = new Rect(0, r.Top, RenderSize.Width, r.Height); Weave(); fill = Brushes.Transparent; for (layer = 0; layer < 2; layer++)
                {
                    int k = layer == 0 ? look : also; fills[layer] = k == 3 ? Fade(46, 0) : k == 4 ? Fade((byte)(tinted ? 105 : 125), (byte)(tinted ? 6 : 10)) : Brushes.Transparent;
                    tubes[layer] = k == 3 ? new[] { Ends(Tone(18), 15), Ends(Tone(30), 9), Ends(Tone(70), 5), Ends(Tone(235, 0.55), 1.7) } : new[] { Ends(tinted ? Tone(150, 0.25) : (Skin.Day ? Color.FromArgb(150, 58, 104, 200) : ((SolidColorBrush)Line.Brush).Color), tinted ? 1.3 : Line.Thickness) };
                }
            }
            // Two together: mist at the back, then cloth and waves, thin lines in front.
            bool swap = also >= 0 && Depth[also] < Depth[look]; layer = swap ? 1 : 0; One(d, r, swap ? also : look); if (also >= 0) { layer = 1 - layer; One(d, r, swap ? look : also); } layer = 0;
        }
        static readonly int[] Depth = { 1, 3, 0, 4, 2 }; readonly Brush[] fills = new Brush[2]; readonly Pen[][] tubes = new Pen[2][];
        void One(DrawingContext d, Rect r, int what)
        {
            if (what == 0) { Silk(d, r); return; } if (what == 1) { Along(d, r); return; } if (what == 2) { Haze(d, r); return; } bool neon = what == 3; var tube = tubes[layer];
            var p = Points(shown, r); var at = Spread(p.Select(q => q.Y).ToArray()); double much = neon ? 0.5 : 0.28; p = Reach(p); var line = Curve(p, r, false); d.DrawGeometry(fills[layer], null, Curve(p, r, true));
            Glow(d, 100, (x, v) => { double q = 1 - Crisp(x / 120.0); if (q <= 0) return 0; double off = (all.Top + v * all.Height - at[x]) / (9 + 16 * q); return off * off > 6 ? 0 : much * q * Math.Exp(-off * off); }, 0); foreach (var s in tube) d.DrawGeometry(null, s, line); // neon is a light tube: wide and faint below, thin and nearly white on top
        }

        // ---------- silk: three translucent ribbons that turn over as they drift. No lines inside: the cloth gets denser towards one edge, and that edge catches the light ----------
        const int Ribbons = 3; readonly Pen[] hem = new Pen[Ribbons]; readonly double[] calm = new double[121];
        static Color Turn(Color c, double degrees) // the same colour further round the colour wheel
        {
            double a = degrees * Math.PI / 180, x = Math.Cos(a), s = Math.Sin(a) / Math.Sqrt(3), k = (1 - x) / 3; Func<double, double, double, byte> mix = (p, q, w) => (byte)Math.Max(0, Math.Min(255, p * (x + k) + q * (k - s) + w * (k + s))); return Color.FromArgb(c.A, mix(c.R, c.G, c.B), mix(c.G, c.B, c.R), mix(c.B, c.R, c.G));
        }
        Brush Across(Rect r, Color a, Color b) // fades out towards both ends
        {
            var g = new LinearGradientBrush { MappingMode = BrushMappingMode.Absolute, StartPoint = new Point(r.Left, 0), EndPoint = new Point(r.Right, 0) }; Func<Color, double, Color> thin = (c, k) => Color.FromArgb((byte)(c.A * k), c.R, c.G, c.B);
            double one = 1 / Near(1e-6) * 1e-6, two = 1 / Near(1 - 1e-6) * 1e-6; foreach (double s in new[] { 0.25, 0.4, 0.55, 0.7, 0.85, 1 }) { g.GradientStops.Add(new GradientStop(thin(a, Crisp(s * one)), s * one)); g.GradientStops.Add(new GradientStop(thin(b, Crisp(1 - s * two)), 1 - s * two)); } g.Freeze(); return g;
        }
        void Weave()
        {
            for (int k = 0; k < Ribbons; k++) { double h = (k - 1) * 17; hem[k] = new Pen(Across(all, Turn(Tone(120, 0.55), h - 10), Turn(Tone(120, 0.55), h + 15)), 1) { LineJoin = PenLineJoin.Round }; hem[k].Freeze(); }
        }
        // Only the large swells, and unhurried: single notes would make the cloth bumpy.
        void Calm(double dt)
        {
            // Real music often sits in one place with next to nothing around it. Shown as it is that made a mountain, so quiet parts are lifted and the loudest one is held back.
            var h = new double[shown.Length]; for (int i = 0; i < h.Length; i++) h[i] = 0.85 * Math.Pow(Math.Max(0, Math.Min(1, (shown[i] - top + 70) / 70)), 1.2); h = Blur(h, 7); double up = 1 - Math.Exp(-dt / 0.1), down = 1 - Math.Exp(-dt / 0.38), all = 0; for (int i = 0; i < h.Length; i++) { calm[i] += (h[i] - calm[i]) * (h[i] > calm[i] ? up : down); all += calm[i]; } flow += dt * (0.4 + 1.8 * all / h.Length);
        }
        double[] Heights(double sigma) { var v = new double[shown.Length]; for (int i = 0; i < v.Length; i++) v[i] = Part(shown[i]); return Blur(v, sigma); }
        void Silk(DrawingContext d, Rect r)
        {
            r = all; var h = Spread(calm); int n = 41; int rows = 36; Glow(d, rows, (x, y) => { double p = h[x], q = 1 - Crisp(x / 120.0), off = (1 - y) - (0.15 + p * 0.33), wide = (0.05 + 0.11 * p) * (1 + 0.8 * q); off /= wide; return off * off > 6 ? 0 : (0.3 + 0.25 * q) * p * Math.Exp(-off * off); }, 30); d.PushClip(new RectangleGeometry(r)); // a soft light behind the cloth
            for (int k = Ribbons - 1; k >= 0; k--)
            {
                var mid = new double[n]; var half = new double[n]; for (int i = 0; i < n; i++)
                {
                    double x = i / (n - 1.0), p = h[i * 3]; mid[i] = r.Bottom - r.Height * (0.13 + 0.03 * k + p * (0.4 - 0.08 * k)) + r.Height * (0.014 + 0.024 * p) * Math.Sin(x * (5.5 + k) + flow * (0.9 + 0.17 * k) + k * 2.1);
                    half[i] = r.Height * (0.016 + 0.085 * p) * Math.Cos(x * (4.6 + 1.3 * k) - flow * (0.55 + 0.12 * k) + k * 1.9); // through zero = the ribbon turns over
                }
                Func<double, Point[]> at = u => { var q = new Point[n]; for (int i = 0; i < n; i++) q[i] = new Point(r.Left + r.Width * i / (n - 1), mid[i] + half[i] * u); return q; };
                var body = new StreamGeometry { FillRule = FillRule.Nonzero }; using (var c = body.Open()) { Point[] a = at(-1), b = at(1); c.BeginFigure(a[0], true, true); Run(c, a, false); Array.Reverse(b); c.LineTo(b[0], false, false); Run(c, b, false); } body.Freeze();
                double[] mm = new double[121], ww = new double[121], gain = new double[121], lo = new double[121], hi = new double[121]; for (int x = 0; x < 121; x++)
                {
                    double g = x * (n - 1) / 120.0; int i = Math.Min(n - 2, (int)g); g -= i; double m = mid[i] + (mid[i + 1] - mid[i]) * g, w = half[i] + (half[i + 1] - half[i]) * g, fold = w / (r.Height * 0.025); if (Math.Abs(w) < 1.5) w = w < 0 ? -1.5 : 1.5;
                    mm[x] = (m - r.Top) / r.Height; ww[x] = w / r.Height; gain[x] = 1 + 0.2 * Math.Exp(-fold * fold);
                }
                for (int x = 0; x < 121; x++) { double a = 9, z = -9; for (int q = Math.Max(0, x - 1); q <= Math.Min(120, x + 1); q++) { a = Math.Min(a, mm[q] - Math.Abs(ww[q])); z = Math.Max(z, mm[q] + Math.Abs(ww[q])); } lo[x] = a - 0.035; hi[x] = z + 0.035; } // nothing to work out further away
                // the shadow this ribbon throws on what lies behind it: a thin one close by and a wide faint one, both without edges and in a dark shade of the cloth
                Func<int, double, double, double, double> veil = (x, y, soft, drop) => { double v = y - drop, w = Math.Abs(ww[x]), a = (v - mm[x] + w) / soft + 0.5, z = (mm[x] + w - v) / soft + 0.5; if (a <= 0 || z <= 0) return 0; a = a > 1 ? 1 : a * a * (3 - 2 * a); z = z > 1 ? 1 : z * z * (3 - 2 * z); double s = ((v - mm[x]) / ww[x] + 1) / 2; s = s < 0 ? 0 : s > 1 ? 1 : s * s * (3 - 2 * s); return a * z * s; };
                Color dusk = Turn(Tone(255), (k - 1) * 17); double low = Skin.Day ? 0.5 : 0.1; dusk = Color.FromRgb((byte)(dusk.R * low), (byte)(dusk.G * low), (byte)(dusk.B * low * 1.3));
                var shade = Paint(Ribbons + 1 + k, 48, (x, y) => (0.13 * veil(x, y, 0.045, 0.008) + 0.2 * veil(x, y, 0.12, 0.02)) * Math.Min(1, Math.Abs(ww[x]) / 0.02 + 0.2), dusk, dusk);
                double sw = r.Width / 120; d.DrawImage(shade, new Rect(r.Left - sw / 2, r.Top, r.Width + sw, r.Height));
                d.DrawImage(Paint(2 * Ribbons + 1 + k, 48, (x, y) => { double q = 1 - Crisp(x / 120.0); return q <= 0 ? 0 : 0.36 * q * veil(x, y, 0.05 + 0.13 * q, 0); }, Turn(Tone(255, 0.2), (k - 1) * 17 - 10), Turn(Tone(255, 0.2), (k - 1) * 17 + 15)), new Rect(r.Left - sw / 2, r.Top, r.Width + sw, r.Height)); // towards the sides the cloth blurs into light
                var img = Paint(k + 1, 90, (x, y) => // how dense the cloth is: nothing at one edge, most at the lit one, and brighter where it turns over
                {
                    if (y < lo[x] || y > hi[x]) return 0; double s = ((y - mm[x]) / ww[x] + 1) / 2; s = s < 0 ? 0 : s > 1 ? 1 : s; return 0.43 * s * s * (2.2 - 1.2 * s) * gain[x] * Crisp(x / 120.0);
                }, Turn(Tone(255, 0.2), (k - 1) * 17 - 10), Turn(Tone(255, 0.2), (k - 1) * 17 + 15));
                d.DrawGeometry(Picture(img), null, body);
                var edge = new StreamGeometry(); using (var c = edge.Open()) { var q = at(1); c.BeginFigure(q[0], false, false); Run(c, q, true); } edge.Freeze(); d.DrawGeometry(null, hem[k], edge);
            }
            d.Pop();
        }
        internal static void Run(StreamGeometryContext c, Point[] p, bool stroke) { int n = p.Length; for (int i = 0; i < n - 1; i++) { Point a = p[Math.Max(0, i - 1)], z = p[Math.Min(n - 1, i + 2)]; c.BezierTo(p[i] + (p[i + 1] - a) / 6, p[i + 1] - (z - p[i]) / 6, p[i + 1], stroke, true); } }

        // ---------- soft light: painted into a small picture that the graphics card stretches, so there are no edges and it costs next to nothing ----------
        readonly System.Windows.Media.Imaging.WriteableBitmap[] light = new System.Windows.Media.Imaging.WriteableBitmap[2 * (3 * Ribbons + 1)]; byte[] dots = new byte[0];
        void Glow(DrawingContext d, int rows, Func<int, double, double> strength, double turn)
        {
            var r = all;
            var img = Paint(0, rows, strength, Turn(Tone(255, 0.1), -turn), Turn(Tone(255, 0.1), turn)); double cw = r.Width / (shown.Length - 1); d.PushClip(new RectangleGeometry(r)); d.DrawImage(img, new Rect(r.Left - cw / 2, r.Top, r.Width + cw, r.Height)); d.Pop();
        }
        ImageSource Paint(int slot, int rows, Func<int, double, double> strength, Color a, Color b) // each of two looks paints into pictures of its own
        {
            slot += layer * (3 * Ribbons + 1); int w = shown.Length; var pic = light[slot]; if (pic == null || pic.PixelHeight != rows) pic = light[slot] = new System.Windows.Media.Imaging.WriteableBitmap(w, rows, 96, 96, PixelFormats.Pbgra32, null); if (dots.Length < w * rows * 4) dots = new byte[w * rows * 4];
            for (int x = 0; x < w; x++) // thinner towards the sides, so the light is not cut off there
            {
                double t = x / (w - 1.0), thin = Side(t), R = a.R + (b.R - a.R) * t, G = a.G + (b.G - a.G) * t, B = a.B + (b.B - a.B) * t;
                for (int y = 0; y < rows; y++)
                {
                    int i = (y * w + x) * 4; double s = strength(x, (y + 0.5) / rows) * thin; if (s <= 0) { dots[i] = dots[i + 1] = dots[i + 2] = dots[i + 3] = 0; continue; } if (s > 1) s = 1;
                    double e = ((x * 7 + y * 11) & 15) / 16.0; int top = (int)(s * 254 + e), v; dots[i + 3] = (byte)top; v = (int)(B * s + e); dots[i] = (byte)(v < top ? v : top); v = (int)(G * s + e); dots[i + 1] = (byte)(v < top ? v : top); v = (int)(R * s + e); dots[i + 2] = (byte)(v < top ? v : top); // e: hides the steps between dark shades
                }
            }
            pic.WritePixels(new Int32Rect(0, 0, w, rows), dots, w * 4, 0); return pic;
        }

        // Mist rising from below, higher and brighter where the music is. Under the graph it does not end at a line: it sinks on to the edge of the panel and thins out there.
        void Haze(DrawingContext d, Rect r)
        {
            var h = Spread(Heights(2.6)); var was = all; all = new Rect(was.Left, was.Top, was.Width, Math.Max(was.Height, RenderSize.Height - was.Top)); double foot = was.Height / all.Height; int rows = (int)Math.Round(72 / foot); double much = Skin.Cover ? 1.45 : 1;
            Glow(d, rows, (x, y) => { double p = h[x], u = (foot - y) / foot; if (u < 0) { double s = 1 + u * foot / (1 - foot); return Math.Min(0.9, much * p * 0.82) * s * s * (0.35 + 0.65 * s); } double top = 0.12 + p * 0.95, t = u / top; if (t >= 1) return 0; t = 1 - t; return much == 1 ? p * (0.72 * t * t + 0.1 * t) : Math.Min(0.9, much * p * (0.25 * t * t + 0.5 * t * (2 - t) * 0.85)); }, 30);
            if (Skin.Cover) // colour alone gets lost among the light and dark patches of a picture: the top of the mist catches the light there
            {
                var pale = Color.FromRgb(255, 254, 250); double cw = all.Width / (shown.Length - 1); d.PushClip(new RectangleGeometry(all));
                d.DrawImage(Paint(1, rows * 2, (x, y) => { double p = h[x], lean = (h[Math.Min(120, x + 1)] - h[Math.Max(0, x - 1)]) * 0.5 * 0.8 * 120 * r.Height / all.Width, off = ((foot - y) / foot - (0.12 + p * 0.95) * 0.84) / (0.055 * Math.Sqrt(1 + lean * lean)), glow = off < 0 ? off / 2.2 : off; return glow * glow > 6 ? 0 : Math.Min(1, p * 1.6) * 0.5 * Math.Exp(-glow * glow); /* as thick on a slope as on a level */ }, pale, pale), new Rect(all.Left - cw / 2, all.Top, all.Width + cw, all.Height)); d.Pop();
            }
            all = was;
        }

        // The EQ curve itself lights up and swells where there is sound.
        void Along(DrawingContext d, Rect r)
        {
            var rope = Rope == null ? null : Rope(); var h = Heights(1.2); int n = h.Length; var y = new double[n]; for (int i = 0; i < n; i++) y[i] = rope == null || rope.Length != n ? r.Top + r.Height / 2 : Math.Max(r.Top - 40, Math.Min(r.Bottom + 40, rope[i]));
            int rows = Math.Max(40, Math.Min(150, (int)(r.Height / 5))); double[] hh = Spread(h), yy = Spread(y); Glow(d, rows, (x, v) => { double p = hh[x] + 0.25 * (1 - Crisp(x / 120.0)) * (1 - hh[x]), off = r.Top + v * r.Height - yy[x], wide = 9 + p * r.Height * 0.13, near = off / wide, far = off / (wide * 2.4); double rim = Math.Min(1, Math.Min(v, 1 - v) / 0.16); return far * far > 6 ? 0 : rim * p * (0.5 * Math.Exp(-near * near) + 0.2 * Math.Exp(-far * far)); }, 22);
            Point[] up = new Point[n], down = new Point[n]; for (int i = 0; i < n; i++) // at least as thick as the EQ curve at both ends, so that the curve runs into the light
            {
                double dx = r.Width / (n - 1), slope = (y[Math.Min(n - 1, i + 1)] - y[Math.Max(0, i - 1)]) / (2 * dx), t = Math.Max(0.6 + 4.6 * h[i], 1.5 - 0.3 * Math.Min(i, n - 1 - i)) * Math.Min(3, Math.Sqrt(1 + slope * slope)), x = r.Left + i * dx; up[i] = new Point(x, y[i] - t); down[n - 1 - i] = new Point(x, y[i] + t);
            }
            up = Reach(up); Array.Reverse(down); down = Reach(down); Array.Reverse(down);
            var core = new StreamGeometry { FillRule = FillRule.Nonzero }; using (var c = core.Open()) { c.BeginFigure(up[0], true, true); Run(c, up, false); c.LineTo(down[0], false, false); Run(c, down, false); } core.Freeze(); d.PushClip(new RectangleGeometry(all)); d.DrawGeometry(Across(all, Tone(215, 0.6), Tone(215, 0.6)), null, core); d.Pop();
        }
    }
}