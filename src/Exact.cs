// The EQ inside Overtone, for sound that goes straight to the DAC (exclusive mode), where Equalizer APO cannot reach.
// Same formulas as Equalizer APO, worked out in 64 bit at the rate of the song.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace EqGon
{
    // What to do to the sound. Never changed once made, so the window can hand it to the player's thread.
    public class EqPlan
    {
        public readonly double Pre; public readonly Band[] Bands; public readonly Band[][] Branches; public readonly string Key; // Branches: two or more separate regions, added up again
        public EqPlan(double pre, IEnumerable<Band> bands, IEnumerable<IEnumerable<Band>> branches = null)
        {
            Pre = pre; Bands = bands.Where(b => b.Active).Select(b => b.Clone()).ToArray();
            Branches = (branches ?? new Band[0][]).Select(x => x.Where(b => b.Active).Select(b => b.Clone()).ToArray()).ToArray(); if (Branches.Length < 2) Branches = new Band[0][];
            var s = new StringBuilder(Num.S(pre)); foreach (var b in Bands) s.Append('|').Append(b.ToApo()); foreach (var x in Branches) { s.Append('/'); foreach (var b in x) s.Append('|').Append(b.ToApo()); } Key = s.ToString();
        }
        public bool Plain { get { return Pre == 0 && Bands.Length == 0 && Branches.Length == 0; } }
        public static readonly EqPlan None = new EqPlan(0, new Band[0]);
    }

    // The filters of one plan at one rate, with their memory.
    public class EqChain
    {
        class Filter
        {
            readonly double b0, b1, b2, a1, a2; readonly double[] s, z;
            public Filter(Band b, int rate, int ch) { double p, q, r, a, m, n; b.Coef(rate, out p, out q, out r, out a, out m, out n); b0 = p / a; b1 = q / a; b2 = r / a; a1 = m / a; a2 = n / a; s = new double[ch]; z = new double[ch]; }
            public void Take(Filter o) { Array.Copy(o.s, s, s.Length); Array.Copy(o.z, z, z.Length); }
            public void Run(double[] x, int frames, int ch)
            {
                for (int c = 0; c < ch; c++)
                {
                    double u = s[c], v = z[c]; for (int i = c, end = frames * ch; i < end; i += ch) { double t = x[i], y = b0 * t + u; u = b1 * t - a1 * y + v; v = b2 * t - a2 * y; x[i] = y; }
                    if (Math.Abs(u) < 1e-25) u = 0; if (Math.Abs(v) < 1e-25) v = 0; s[c] = u; z[c] = v; // numbers next to nothing would slow the processor down
                }
            }
        }
        public readonly EqPlan Plan; readonly int ch; readonly double gain; readonly Filter[] main; readonly Filter[][] parts; double[] part = new double[0], sum = new double[0];
        public EqChain(EqPlan p, int rate, int ch) { Plan = p; this.ch = ch; gain = Math.Pow(10, p.Pre / 20); Func<Band[], Filter[]> make = l => l.Select(b => new Filter(b, rate, ch)).ToArray(); main = make(p.Bands); parts = p.Branches.Select(make).ToArray(); }
        // Goes on from where the one before was, so a small change of a band makes no thump.
        public void Take(EqChain o) { if (o == null || o.ch != ch || o.main.Length != main.Length) return; for (int i = 0; i < main.Length; i++) main[i].Take(o.main[i]); }

        public void Run(double[] x, int frames)
        {
            int n = frames * ch; if (gain != 1) for (int i = 0; i < n; i++) x[i] *= gain; foreach (var f in main) f.Run(x, frames, ch); if (parts.Length == 0) return;
            if (part.Length < n) { part = new double[n]; sum = new double[n]; } Array.Clear(sum, 0, n);
            foreach (var p in parts) { Array.Copy(x, part, n); foreach (var f in p) f.Run(part, frames, ch); for (int i = 0; i < n; i++) sum[i] += part[i]; } Array.Copy(sum, x, n);
        }
    }

    // From the decoded sound to the bytes the DAC gets.
    public class Exact
    {
        public readonly int Rate, In, Out, Bits, Size; public readonly bool Real; // Bits: that carry sound; Size: bytes for each number. In, Out: channels
        EqChain now, old; int mix; readonly int mixAll; double level = -1; double[] x = new double[0], y = new double[0]; uint dice = 2463534242;
        public double Peak, Level; public bool Pure { get; private set; } // Pure: the last piece went out bit for bit
        public Exact(int rate, int chIn, int chOut, int bits, int size, bool real) { Rate = rate; In = chIn; Out = chOut; Bits = bits; Size = size; Real = real; mixAll = Math.Max(1, rate / 50); }
        public int Frame { get { return Out * Size; } }
        public double[] Last { get { return x; } } // the last piece as numbers, In channels
        // A new start. soft: in the middle of a song, so the sound rises from nothing instead of beginning inside a wave.
        public void Begin(bool soft) { now = old = null; level = soft ? 0 : -1; }

        double Dice() { dice ^= dice << 13; dice ^= dice >> 17; dice ^= dice << 5; return dice / 4294967296.0; }

        // volume: where the level should be, reached within a fiftieth of a second. A new plan is blended in over the same time.
        public void Run(float[] from, int frames, EqPlan plan, double volume, byte[] to)
        {
            int n = frames * In; if (x.Length < n) { x = new double[n]; y = new double[n]; } for (int i = 0; i < n; i++) x[i] = from[i];
            if (now == null) now = new EqChain(plan, Rate, In); else if (now.Plan.Key != plan.Key && old == null) { old = now; now = new EqChain(plan, Rate, In); now.Take(old); mix = 0; }
            if (level < 0) level = volume; Pure = old == null && now.Plan.Plain && level == 1 && volume == 1;
            if (!Pure)
            {
                if (old != null) { Array.Copy(x, y, n); old.Run(y, frames); } now.Run(x, frames);
                if (old != null) { for (int f = 0, i = 0; f < frames; f++) { double k = Math.Min(1, (double)++mix / mixAll); for (int c = 0; c < In; c++, i++) x[i] = y[i] + (x[i] - y[i]) * k; } if (mix >= mixAll) old = null; }
                double step = 1.0 / mixAll; if (level == volume) { if (level != 1) for (int i = 0; i < n; i++) x[i] *= level; }
                else for (int f = 0, i = 0; f < frames; f++) { level = level < volume ? Math.Min(volume, level + step) : Math.Max(volume, level - step); for (int c = 0; c < In; c++) x[i++] *= level; }
            }
            double top = 0; for (int i = 0; i < n; i++) { double a = Math.Abs(x[i]); if (a > top) top = a; } if (top > Peak) Peak = top; if (top > Level) Level = top; Pack(frames, to); // the same peak twice, each for a reader of its own: what may clip, and the bar on screen
        }

        void Pack(int frames, byte[] to)
        {
            double full = Math.Pow(2, Bits - 1), most = full - 1; int shift = Size * 8 - Bits, p = 0; bool dither = !Pure && Bits <= 16; var one = new float[1];
            for (int f = 0; f < frames; f++) for (int o = 0; o < Out; o++)
            {
                double v = x[f * In + Math.Min(o, In - 1)]; if (Real) { one[0] = (float)Math.Max(-1, Math.Min(1, v)); Buffer.BlockCopy(one, 0, to, p, 4); p += 4; continue; }
                v *= full; if (dither) v += Dice() - Dice(); long q = (long)Math.Round(Math.Max(-full, Math.Min(most, v))) << shift; for (int b = 0; b < Size; b++) { to[p++] = (byte)q; q >>= 8; }
            }
        }
    }
}
