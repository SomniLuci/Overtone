// Preference Bounds (2026) and the Moondrop Cosmo's response (stock pads, B&K 5128, 10 seatings), read off the public
// GraphWorks graph (graph.headphones.com, normalised at 630 Hz +-2 oct). 121 log-spaced points, 20 Hz - 20 kHz.
using System;
using System.Linq;

namespace EqGon
{
    public static class Zone
    {
        public static readonly double[] Hi = P("6.69,6.69,6.69,6.68,6.68,6.67,6.66,6.65,6.65,6.63,6.62,6.61,6.59,6.57,6.55,6.53,6.5,6.47,6.44,6.39,6.34,6.28,6.21,6.12,6.02,5.91,5.78,5.64,5.48,5.32,5.14,4.96,4.76,4.57,4.36,4.16,3.95,3.75,3.54,3.34,3.15,2.96,2.77,2.59,2.42,2.26,2.12,1.98,1.85,1.74,1.63,1.54,1.44,1.35,1.28,1.21,1.16,1.12,1.08,1.06,1.04,1.02,1,0.99,0.97,0.96,0.95,0.93,0.92,0.91,0.89,0.88,0.87,0.85,0.84,0.82,0.8,0.78,0.76,0.74,0.72,0.69,0.67,0.64,0.6,0.57,0.52,0.48,0.44,0.4,0.38,0.39,0.44,0.54,0.69,0.88,1.1,1.36,1.68,2.08,2.59,3.26,4.13,5.19,6.22,6.69,6.25,5.28,4.32,3.6,3.13,2.84,2.69,2.61,2.58,2.58,2.58,2.58,2.58,2.56,2.55");
        public static readonly double[] Lo = P("0.47,0.51,0.58,0.64,0.71,0.77,0.83,0.89,0.95,1,1.06,1.11,1.16,1.21,1.25,1.3,1.35,1.4,1.45,1.49,1.54,1.59,1.63,1.67,1.71,1.73,1.75,1.75,1.74,1.71,1.66,1.58,1.49,1.38,1.25,1.11,0.96,0.79,0.62,0.45,0.28,0.12,-0.04,-0.19,-0.34,-0.47,-0.59,-0.7,-0.81,-0.9,-0.99,-1.07,-1.14,-1.21,-1.27,-1.32,-1.37,-1.42,-1.46,-1.49,-1.51,-1.53,-1.54,-1.55,-1.56,-1.56,-1.56,-1.57,-1.59,-1.61,-1.65,-1.71,-1.78,-1.88,-1.99,-2.13,-2.28,-2.45,-2.64,-2.84,-3.07,-3.31,-3.58,-3.89,-4.25,-4.67,-5.14,-5.66,-6.22,-6.8,-7.37,-7.87,-8.26,-8.48,-8.52,-8.33,-7.94,-7.36,-6.63,-5.81,-4.94,-4.04,-3.12,-2.15,-1.07,-0.21,-0.99,-4.04,-6.8,-8.04,-8.41,-8.52,-8.65,-8.95,-9.46,-10.16,-10.97,-11.83,-12.67,-13.44,-14.07");
        // Middle-50% envelope over the seatings; the average of the two edges stands for the headphone.
        static readonly double[] A = P("-0.33,-0.21,0.05,0.21,0.38,0.56,0.65,0.61,0.48,0.51,0.66,0.78,0.92,1.12,1.23,1.18,1.11,1.14,1.16,1.16,1.15,1.13,1.17,1.21,1.2,1.19,1.16,1.15,1.14,1.14,1.13,1.12,1.1,1.07,1.05,1.03,1,0.98,0.93,0.89,0.85,0.82,0.84,0.91,1,1.06,1.06,1.05,1.04,1.02,0.99,0.98,0.93,0.84,0.75,0.69,0.61,0.56,0.44,0.3,0.22,0.47,0.71,0.83,0.95,1.07,1.32,1.66,1.89,1.85,2.02,2.08,1.59,1.44,1.15,0.48,-0.68,-1.96,-2.94,-3.7,-4.04,-4.51,-5.11,-5.66,-6.36,-6.18,-5.71,-5.13,-4.88,-4.55,-4.16,-3.68,-4.73,-4.83,-5.11,-4.77,-5.48,-6.16,-6.89,-7.37,-7.4,-6.04,-5.52,-4.61,-4.26,-3.9,-2.89,-4.36,-7.67,-8.12,-4.41,-1.92,-0.43,-1.03,-1.95,-3.19,-3.24,-2.11,-3.42,0.1,0.64");
        static readonly double[] B = P("-1.83,-1.64,-1.44,-1.33,-1.28,-1.17,-0.88,-0.51,-0.17,-0.03,0.06,0.21,0.46,0.67,0.74,0.78,0.79,0.8,0.83,0.88,0.92,0.93,0.94,0.99,0.96,0.95,0.96,0.93,0.92,0.91,0.89,0.87,0.87,0.86,0.85,0.82,0.8,0.78,0.76,0.75,0.7,0.69,0.72,0.81,0.93,1,0.99,0.98,0.96,0.93,0.9,0.84,0.78,0.68,0.55,0.48,0.44,0.4,0.3,0.13,0.12,0.36,0.57,0.68,0.8,0.94,1.2,1.54,1.74,1.69,1.87,1.85,1.31,1.19,0.9,0.23,-1,-2.28,-3.26,-3.84,-4.37,-4.87,-5.57,-6.23,-6.82,-6.69,-6.24,-5.64,-5.19,-4.81,-4.7,-4.02,-4.97,-5.17,-5.8,-5.48,-6.4,-7.6,-8.38,-9.16,-9.3,-7.86,-6.06,-5.49,-5.39,-5.1,-4.14,-5.17,-9.95,-11.01,-5.31,-4.72,-5.35,-4.36,-4.94,-6.36,-8.76,-6.38,-5.7,-2.42,-1.15");
        public static int Pad; // which headphone and pads (see Pads) the numbers below stand for
        public static Ear Own; // a headphone from the collection, in place of those
        public static bool Bounds { get { return Own == null || Own.Family == "bk"; } } // the bounds were found on this rig and mean nothing on another
        public static string Title { get { return Own != null ? Own.Name : Pads.Phone[Pad]; } } public static string Label { get { return Own != null ? Own.Name : Pads.Label[Pad]; } }
        internal static double Phone(int i) { return Own != null ? Own.Over[i] : (A[i] + B[i]) / 2 - Pads.Delta[Pad][i]; }
        public static readonly double[] F = Enumerable.Range(0, 121).Select(i => 20 * Math.Pow(1000, i / 120.0)).ToArray();
        public const double Top = 10000; // above this the measurement changes too much with seating
        public static readonly int Count = F.Count(f => f <= Top);
        static double[] P(string s) { return s.Split(',').Select(x => double.Parse(x, Num.Inv)).ToArray(); }

        internal static double Level(Preset p)
        {
            double s = 0; int n = 0;
            for (int i = 0; i < 121; i++) if (F[i] >= 157.5 && F[i] <= 2520) { s += p.Db(F[i]); n++; }
            return s / n;
        }

        // Headphone + EQ, normalised the way the bounds are.
        public static double[] Total(Preset p) { double m = Level(p); return F.Select((f, i) => Phone(i) + p.Db(f) - m).ToArray(); }

        // Value of a 121-point curve at any frequency.
        public static double At(double[] t, double f)
        {
            double x = Math.Max(0, Math.Min(120, 40 * Math.Log10(f / 20))); int i = Math.Min(119, (int)x);
            return t[i] + (t[i + 1] - t[i]) * (x - i);
        }

        // The bounds with the headphone taken out: where the EQ curve itself has to be.
        public static void ForEq(Preset p, out double[] lo, out double[] hi)
        {
            double m = Level(p); lo = new double[Count]; hi = new double[Count];
            for (int i = 0; i < Count; i++) { double c = m - Phone(i); lo[i] = Lo[i] + c; hi[i] = Hi[i] + c; }
        }

        // Changes an EQ as little as possible so that it fits the bounds: moves the gains it has and adds at most four wide bands.
        public static Preset PullIn(Preset src)
        {
            var p = src.Clone(); int own = p.Bands.Count, n = F.Length; var t0 = Total(src);
            for (int k = 0; k < 4; k++)
            {
                // a new band where the EQ is furthest outside, away from the ones just added
                double worst = 0.05, sign = 0; int at = -1;
                for (int i = 0; i < Count; i++)
                {
                    double o = Math.Max(Lo[i] - t0[i], t0[i] - Hi[i]); if (o <= worst || p.Bands.Skip(own).Any(b => Math.Abs(Math.Log(b.F / F[i], 2)) < 0.8)) continue;
                    worst = o; at = i; sign = Lo[i] > t0[i] ? 1 : -1;
                }
                if (at < 0) break; p.Bands.Add(new Band { F = F[at], G = sign * worst / 2, Q = 1.2 });
            }
            var use = Enumerable.Range(0, p.Bands.Count).Where(i => i >= own || (p.Bands[i].On && p.Bands[i].HasGain)).ToArray(); if (use.Length == 0) return p;
            var cur = p.Bands.Select(b => F.Select(f => b.Db(f, 48000)).ToArray()).ToList(); var sum = new double[n]; foreach (var c in cur) for (int i = 0; i < n; i++) sum[i] += c[i];
            Func<double[], double> cost = s =>
            {
                double m = 0, c = 0; int q = 0; for (int i = 0; i < n; i++) if (F[i] >= 157.5 && F[i] <= 2520) { m += s[i]; q++; } m /= q;
                for (int i = 0; i < n; i++)
                {
                    double t = Phone(i) + s[i] - m, e = t - t0[i]; c += 0.12 * e * e;
                    if (i < Count) { double o = Math.Max(0, Math.Max(Lo[i] + 0.15 - t, t - Hi[i] + 0.15)); c += 25 * o * o + 4 * o; }
                }
                foreach (int i in use) { double d = p.Bands[i].G - (i < own ? src.Bands[i].G : 0); c += 0.03 * d * d; }
                return c;
            };
            var r = new Random(1); double best = cost(sum), size = 1; var next = new double[n];
            for (int k = 0; k < 9000; k++)
            {
                if (k % 700 == 699) size *= 0.75; int j = use[r.Next(use.Length)]; var b = p.Bands[j]; var old = b.Clone(); double d = (r.NextDouble() + r.NextDouble() - 1) * size; int w = j < own ? 0 : r.Next(3);
                if (w == 0) b.G = Math.Max(-15, Math.Min(15, b.G + d * 2.5)); else if (w == 1) b.F = Math.Max(25, Math.Min(9800, b.F * Math.Pow(2, d * 0.5))); else b.Q = Math.Max(0.5, Math.Min(2.5, b.Q * Math.Pow(2, d * 0.7)));
                var c = F.Select(f => b.Db(f, 48000)).ToArray(); for (int i = 0; i < n; i++) next[i] = sum[i] - cur[j][i] + c[i];
                double v = cost(next); if (v < best) { best = v; cur[j] = c; var x = sum; sum = next; next = x; } else p.Bands[j] = old;
            }
            foreach (int i in use) { var b = p.Bands[i]; b.G = Math.Round(b.G, 1); if (i >= own) { b.F = b.F < 1000 ? Math.Round(b.F) : Math.Round(b.F / 10) * 10; b.Q = Math.Round(b.Q, 2); } }
            for (int i = p.Bands.Count - 1; i >= own; i--) if (Math.Abs(p.Bands[i].G) < 0.15) p.Bands.RemoveAt(i);
            p.Pre = p.SafePre(); return p;
        }

        public static int PercentInside(Preset p)
        {
            var t = Total(p); int n = 0; for (int i = 0; i < Count; i++) if (t[i] >= Lo[i] && t[i] <= Hi[i]) n++;
            return 100 * n / Count;
        }
    }
}