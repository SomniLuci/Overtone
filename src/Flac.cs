// FLAC decoder. The one in Windows cannot jump inside most files; this one lands on the exact sample and knows the exact end.
using System;
using System.IO;

namespace EqGon
{
    public class FlacSource : Source
    {
        readonly FileStream f; readonly byte[] b = new byte[1 << 20]; int len, p; long basis; bool eof; // b: a window of the file starting at basis; p: where reading stands in it
        long first, total; int bits, maxBlock, minBlock; int[][] ch; int have, at; long atSample; // the decoded block, and the number of its first sample
        ulong acc; int accBits;

        public FlacSource(string path)
        {
            f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 4096);
            try
            {
                var h = new byte[42]; if (Fill(f, h, 10) < 10) throw new NotSupportedException(); long skip = h[0] == 'I' && h[1] == 'D' && h[2] == '3' ? 10 + ((h[6] & 127) << 21 | (h[7] & 127) << 14 | (h[8] & 127) << 7 | h[9] & 127) + ((h[5] & 16) != 0 ? 10 : 0) : 0;
                f.Position = skip; Fill(f, h, 4); if (h[0] != 'f' || h[1] != 'L' || h[2] != 'a' || h[3] != 'C') throw new NotSupportedException();
                while (true)
                {
                    if (Fill(f, h, 4) < 4) throw new NotSupportedException(); bool last = (h[0] & 128) != 0; int kind = h[0] & 127, n = h[1] << 16 | h[2] << 8 | h[3]; long here = f.Position;
                    if (kind == 0) { Fill(f, h, 34); minBlock = h[0] << 8 | h[1]; maxBlock = h[2] << 8 | h[3]; Rate = h[10] << 12 | h[11] << 4 | h[12] >> 4; Channels = (h[12] >> 1 & 7) + 1; bits = ((h[12] & 1) << 4 | h[13] >> 4) + 1; total = (long)(h[13] & 15) << 32 | (long)h[14] << 24 | (long)h[15] << 16 | (long)h[16] << 8 | h[17]; }
                    f.Position = here + n; if (last) break;
                }
                if (Rate < 1 || maxBlock < 16) throw new NotSupportedException(); first = f.Position; ch = new int[Channels][]; for (int i = 0; i < Channels; i++) ch[i] = new int[65536]; Length = total / (double)Rate; Move(first);
            }
            catch { f.Dispose(); throw; }
        }
        public override void Dispose() { f.Dispose(); }

        // ---- bits ----
        void Move(long to) { basis = to; f.Position = to; len = Fill(f, b, b.Length); eof = len < b.Length; p = 0; acc = 0; accBits = 0; }
        void More() { int keep = len - p; Buffer.BlockCopy(b, p, b, 0, keep); basis += p; p = 0; int n = Fill(f, b2, b.Length - keep); Buffer.BlockCopy(b2, 0, b, keep, n); len = keep + n; eof = n < b.Length - keep; }
        readonly byte[] b2 = new byte[1 << 20];
        uint Get(int n) { if (n == 0) return 0; while (accBits < n) { if (p >= len) throw new EndOfStreamException(); acc = acc << 8 | b[p++]; accBits += 8; } accBits -= n; return (uint)(acc >> accBits & ((1UL << n) - 1)); }
        int Signed(int n) { if (n == 0) return 0; uint v = Get(n); return n == 32 ? (int)v : (int)(v << 32 - n) >> 32 - n; }
        int Zeros() { int n = 0; while (true) { if (accBits == 0) { if (p >= len) throw new EndOfStreamException(); acc = b[p++]; accBits = 8; } ulong v = acc & ((1UL << accBits) - 1); if (v == 0) { n += accBits; accBits = 0; if (n > 1 << 26) throw new InvalidDataException(); continue; } int top = accBits - 1; while ((v >> top & 1) == 0) top--; n += accBits - 1 - top; accBits = top; return n; } }

        static readonly byte[] Crc8 = Table(); static byte[] Table() { var t = new byte[256]; for (int i = 0; i < 256; i++) { int c = i; for (int k = 0; k < 8; k++) c = (c & 128) != 0 ? c << 1 ^ 7 : c << 1; t[i] = (byte)c; } return t; }
        class Head { public int Size, Mode, Bits, Bytes; public long Sample; }

        // A frame header at this place of the window, or null.
        Head Header(int i)
        {
            if (i + 20 > len && !eof || i + 6 > len || b[i] != 0xFF || (b[i + 1] & 0xFE) != 0xF8) return null; int s = b[i + 2] >> 4, r = b[i + 2] & 15, m = b[i + 3] >> 4, w = b[i + 3] >> 1 & 7, q = i + 4; if (s == 0 || r == 15 || m > 10 || (b[i + 3] & 1) != 0) return null;
            int lead = b[q++], more = 0; long v; if (lead < 128) v = lead; else { while (more < 7 && (lead >> 6 - more & 1) != 0) more++; if (more == 0 || more > 6) return null; v = lead & (1 << 6 - more) - 1; for (int k = 0; k < more; k++) { if (q >= len || (b[q] & 0xC0) != 0x80) return null; v = v << 6 | (long)(b[q++] & 63); } }
            if (q + 5 > len && !eof || q + 1 > len) return null; int size = s == 1 ? 192 : s < 6 ? 576 << s - 2 : s == 6 ? b[q++] + 1 : s == 7 ? (b[q++] << 8 | b[q++]) + 1 : 256 << s - 8; if (r == 12) q++; else if (r == 13 || r == 14) q += 2; if (q >= len) return null; int c = 0; for (int k = i; k < q; k++) c = Crc8[c ^ b[k]]; if (c != b[q]) return null;
            var widths = new[] { bits, 8, 12, 0, 16, 20, 24, 32 }; if (w == 3 || (m < 8 ? m + 1 : 2) != Channels) return null; return new Head { Size = size, Mode = m, Bits = widths[w], Bytes = q + 1 - i, Sample = (b[i + 1] & 1) == 1 ? v : v * (minBlock == maxBlock ? maxBlock : size) };
        }

        bool Frame()
        {
            while (true)
            {
                acc = 0; accBits = 0; if (len - p < b.Length / 2 && !eof) More(); Head h = null; while (p + 6 <= len && (h = Header(p)) == null) p++; if (h == null) { if (eof) return false; More(); continue; } if (total > 0 && h.Sample >= total) { p++; continue; }
                int start = p; p += h.Bytes; try
                {
                    for (int c = 0; c < Channels; c++) Sub(ch[c], h.Size, h.Bits + ((h.Mode == 8 || h.Mode == 10) && c == 1 || h.Mode == 9 && c == 0 ? 1 : 0)); int[] x = ch[0], y = Channels > 1 ? ch[1] : null; int n = h.Size;
                    if (h.Mode == 8) for (int i = 0; i < n; i++) y[i] = x[i] - y[i]; else if (h.Mode == 9) for (int i = 0; i < n; i++) x[i] += y[i]; else if (h.Mode == 10) for (int i = 0; i < n; i++) { int s = y[i], m = x[i] << 1 | s & 1; x[i] = m + s >> 1; y[i] = m - s >> 1; }
                    p += 2; have = n; at = 0; atSample = h.Sample; if (total > 0 && atSample + have > total) have = (int)(total - atSample); return true; // behind the block stands a checksum
                }
                catch (InvalidDataException) { p = start + 1; } catch (EndOfStreamException) { if (eof) return false; p = start; More(); if (len - p < 100) return false; } // damaged spot: carry on with the next block
            }
        }

        readonly int[] coef = new int[32];
        void Sub(int[] o, int n, int w)
        {
            uint t = Get(8); if ((t & 128) != 0) throw new InvalidDataException(); int kind = (int)(t >> 1 & 63), waste = 0; if ((t & 1) != 0) { waste = Zeros() + 1; w -= waste; if (w < 1) throw new InvalidDataException(); }
            if (kind == 0) { int v = Signed(w); for (int i = 0; i < n; i++) o[i] = v; }
            else if (kind == 1) for (int i = 0; i < n; i++) o[i] = Signed(w);
            else if (kind >= 8 && kind <= 12)
            {
                int k = kind - 8; for (int i = 0; i < k; i++) o[i] = Signed(w); Rest(o, n, k);
                if (k == 1) for (int i = 1; i < n; i++) o[i] += o[i - 1]; else if (k == 2) for (int i = 2; i < n; i++) o[i] += 2 * o[i - 1] - o[i - 2]; else if (k == 3) for (int i = 3; i < n; i++) o[i] += 3 * (o[i - 1] - o[i - 2]) + o[i - 3]; else if (k == 4) for (int i = 4; i < n; i++) o[i] += 4 * (o[i - 1] + o[i - 3]) - 6 * o[i - 2] - o[i - 4];
            }
            else if (kind >= 32)
            {
                int k = kind - 31; for (int i = 0; i < k; i++) o[i] = Signed(w); int prec = (int)Get(4) + 1, shift = Signed(5); if (prec == 16 || shift < 0) throw new InvalidDataException(); for (int i = 0; i < k; i++) coef[i] = Signed(prec); Rest(o, n, k);
                for (int i = k; i < n; i++) { long s = 0; for (int j = 0; j < k; j++) s += (long)coef[j] * o[i - 1 - j]; o[i] += (int)(s >> shift); }
            }
            else throw new InvalidDataException();
            if (waste > 0) for (int i = 0; i < n; i++) o[i] <<= waste;
        }
        void Rest(int[] o, int n, int order)
        {
            uint kind = Get(2); if (kind > 1) throw new InvalidDataException(); int wide = kind == 0 ? 4 : 5, parts = 1 << (int)Get(4), i = order; if (n % parts != 0 || n / parts < order) throw new InvalidDataException();
            for (int q = 0; q < parts; q++)
            {
                int k = (int)Get(wide), end = (q + 1) * (n / parts); if (k == (1 << wide) - 1) { int raw = (int)Get(5); for (; i < end; i++) o[i] = Signed(raw); } else for (; i < end; i++) { uint v = (uint)Zeros() << k | Get(k); o[i] = (int)(v >> 1) ^ -(int)(v & 1); }
            }
        }

        public override int Read(float[] to, int frames)
        {
            int n = 0; float k = 1f / (1L << bits - 1); while (n < frames) { if (at >= have && !Frame()) break; int m = Math.Min(frames - n, have - at); for (int c = 0; c < Channels; c++) { var x = ch[c]; for (int i = 0, q = n * Channels + c; i < m; i++, q += Channels) to[q] = x[at + i] * k; } at += m; n += m; } return n;
        }

        // Halves the file until the block is near, then walks to it.
        public override void Seek(double t)
        {
            long want = Math.Max(0, (long)Math.Round(t * Rate)); if (total > 0) want = Math.Min(want, total); long lo = first, hi = f.Length; have = at = 0;
            while (hi - lo > 200000) { long mid = (lo + hi) / 2; Move(mid); Head h = null; int i = 0; for (; i + 20 < Math.Min(len, 600000); i++) if ((h = Header(i)) != null) break; if (h != null && h.Sample <= want) lo = basis + i; else hi = mid; }
            Move(lo); while (Frame()) if (want < atSample + have) { at = (int)Math.Max(0, want - atSample); return; } have = at = 0;
        }
    }
}
