// Plays music files. Windows decodes MP3, AAC, ALAC and WMA (Media Foundation); FLAC, WAV, AIFF and DSD are read here. The sound goes out in
// shared mode, where Equalizer APO works on it, or straight to the DAC in exclusive mode with the EQ of Exact.cs. Files are only ever opened for reading.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace EqGon
{
    public abstract class Source : IDisposable
    {
        public int Rate, Channels; public double Length;
        public abstract int Read(float[] to, int frames); // interleaved; 0 = the end
        public abstract void Seek(double at);
        public virtual void Dispose() { }

        public static Source Open(Track t)
        {
            string e = Path.GetExtension(t.Path).ToLowerInvariant(); Source s = null;
            if (e == ".wav" || e == ".aif" || e == ".aiff") { try { s = new RawSource(t.Path); } catch (NotSupportedException) { } } else if (e == ".dsf" || e == ".dff") s = new DsdSource(t.Path); else if (e == ".flac") { try { s = new FlacSource(t.Path); } catch (NotSupportedException) { } }
            if (s == null) s = new MfSource(t.Path); return t.Start > 0 || t.End > 0 ? new PartSource(s, t.Start, t.End) : s;
        }
        protected static int Fill(Stream s, byte[] b, int n) { int got = 0, k; while (got < n && (k = s.Read(b, got, n - got)) > 0) got += k; return got; }
    }

    // One track of a cue sheet.
    class PartSource : Source
    {
        readonly Source s; readonly double from; long left; readonly long all;
        public PartSource(Source s, double from, double to) { this.s = s; this.from = from; Rate = s.Rate; Channels = s.Channels; Length = Math.Max(0, (to > 0 ? Math.Min(to, s.Length) : s.Length) - from); all = to > 0 ? (long)Math.Round(Length * Rate) : long.MaxValue; Seek(0); }
        public override int Read(float[] to, int frames) { int n = s.Read(to, (int)Math.Min(frames, left)); left -= n; return n; }
        public override void Seek(double at) { s.Seek(from + at); left = all == long.MaxValue ? all : Math.Max(0, all - (long)(at * Rate)); }
        public override void Dispose() { s.Dispose(); }
    }

    // WAV and AIFF without compression.
    class RawSource : Source
    {
        readonly FileStream f; long start, size, pos; int bits, block; bool big, real; byte[] b = new byte[0];
        static uint U4(byte[] h, int i, bool big) { return big ? (uint)(h[i] << 24 | h[i + 1] << 16 | h[i + 2] << 8 | h[i + 3]) : BitConverter.ToUInt32(h, i); }
        public RawSource(string path)
        {
            f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 65536);
            try
            {
                var h = new byte[64]; if (Fill(f, h, 12) < 12) throw new NotSupportedException(); string id = Encoding.ASCII.GetString(h, 0, 4), kind = Encoding.ASCII.GetString(h, 8, 4); big = id == "FORM"; if (!(id == "RIFF" && kind == "WAVE") && !(big && (kind == "AIFF" || kind == "AIFC"))) throw new NotSupportedException();
                while (Fill(f, h, 8) == 8)
                {
                    id = Encoding.ASCII.GetString(h, 0, 4); long n = U4(h, 4, big), at = f.Position;
                    if (id == "fmt ") { int k = Fill(f, h, (int)Math.Min(40, n)); int tag = BitConverter.ToUInt16(h, 0); if (tag == 0xFFFE && k >= 26) tag = BitConverter.ToUInt16(h, 24); Channels = BitConverter.ToUInt16(h, 2); Rate = BitConverter.ToInt32(h, 4); bits = BitConverter.ToUInt16(h, 14); real = tag == 3; if (tag != 1 && tag != 3) throw new NotSupportedException(); }
                    else if (id == "COMM")
                    {
                        Fill(f, h, (int)Math.Min(26, n)); Channels = h[0] << 8 | h[1]; bits = h[6] << 8 | h[7]; int ex = (h[8] & 127) << 8 | h[9]; Rate = (int)Math.Round(U4(h, 10, true) * Math.Pow(2, ex - 16383 - 31));
                        if (kind == "AIFC" && n >= 22) { string c = Encoding.ASCII.GetString(h, 18, 4); if (c == "sowt") big = false; else if (c == "fl32" || c == "FL32") real = true; else if (c != "NONE") throw new NotSupportedException(); }
                    }
                    else if (id == "data" || id == "SSND") { start = at; size = Math.Min(n, f.Length - at); if (id == "SSND") { start += 8; size -= 8; } if (Rate > 0) break; }
                    f.Position = at + n + (n & 1);
                }
                block = Channels * bits / 8; if (Rate < 1000 || Channels < 1 || Channels > 8 || size <= 0 || !(bits == 16 || bits == 24 || bits == 32 || (bits == 8 && !big))) throw new NotSupportedException(); size -= size % block; Length = size / (double)block / Rate; Seek(0);
            }
            catch { f.Dispose(); throw; }
        }
        public override int Read(float[] to, int frames)
        {
            int n = (int)Math.Min((long)frames * block, size - pos); if (n <= 0) return 0; if (b.Length < n) b = new byte[n]; n = Fill(f, b, n); n -= n % block; pos += n; int w = bits / 8, m = n / w;
            for (int i = 0, p = 0; i < m; i++, p += w)
            {
                if (big && w > 1) Array.Reverse(b, p, w); to[i] = w == 2 ? BitConverter.ToInt16(b, p) / 32768f : w == 3 ? ((b[p] << 8 | b[p + 1] << 16 | b[p + 2] << 24) >> 8) / 8388608f : w == 1 ? (b[p] - 128) / 128f : real ? BitConverter.ToSingle(b, p) : BitConverter.ToInt32(b, p) / 2147483648f;
            }
            return n / block;
        }
        public override void Seek(double at) { pos = Math.Max(0, Math.Min(size, (long)(at * Rate) * block)); f.Position = start + pos; }
        public override void Dispose() { f.Dispose(); }
    }

    // DSD (DSF and DFF) turned into 88.2 kHz by a long low-pass filter; everything above the audible range is only noise in DSD.
    class DsdSource : Source
    {
        readonly FileStream f; long start, bytes, pos; readonly int block, step, taps; readonly bool lsb, dsf; readonly float[] table; readonly byte[][] line; int have, at; byte[] raw = new byte[0]; // line: bytes of each channel waiting for the filter
        static long Big(byte[] h, int i, int n) { long v = 0; for (int k = 0; k < n; k++) v = v << 8 | h[i + k]; return v; }
        public DsdSource(string path)
        {
            f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 65536); int rate = 0;
            try
            {
                var h = new byte[96]; Fill(f, h, 92); string id = Encoding.ASCII.GetString(h, 0, 4);
                if (id == "DSD ") { dsf = true; Channels = BitConverter.ToInt32(h, 52); rate = BitConverter.ToInt32(h, 56); lsb = BitConverter.ToInt32(h, 60) == 1; long samples = BitConverter.ToInt64(h, 64); block = BitConverter.ToInt32(h, 72); start = 92; bytes = samples / 8; }
                else if (id == "FRM8")
                {
                    f.Position = 16; while (Fill(f, h, 12) == 12)
                    {
                        id = Encoding.ASCII.GetString(h, 0, 4); long n = Big(h, 4, 8), p = f.Position;
                        if (id == "PROP") { f.Position = p + 4; while (f.Position < p + n && Fill(f, h, 12) == 12) { string q = Encoding.ASCII.GetString(h, 0, 4); long m = Big(h, 4, 8), z = f.Position; Fill(f, h, (int)Math.Min(4, m)); if (q == "FS  ") rate = (int)Big(h, 0, 4); else if (q == "CHNL") Channels = (int)Big(h, 0, 2); else if (q == "CMPR" && Encoding.ASCII.GetString(h, 0, 4) != "DSD ") throw new NotSupportedException(Lang.S("Chưa hỗ trợ DSD nén (DST)")); f.Position = z + m + (m & 1); } }
                        else if (id == "DSD ") { start = p; bytes = n / Math.Max(1, Channels); break; }
                        f.Position = p + n + (n & 1);
                    }
                }
                int ratio = rate / 88200; if (Channels < 1 || Channels > 6 || ratio < 32 || rate % 88200 != 0 || start == 0 || (dsf && block < 1)) throw new NotSupportedException(); Rate = 88200; step = ratio / 8; taps = ratio * 4; Length = bytes * 8.0 / rate;
                // windowed sinc, 28 kHz, as one table per byte of the filter
                int len = taps * 8; var c = new double[len]; double sum = 0; for (int i = 0; i < len; i++) { double x = i - (len - 1) / 2.0, a = 2 * Math.PI * 28000 / rate, u = 2 * x / len; c[i] = (Math.Abs(x) < 1e-9 ? a : Math.Sin(a * x) / x) * (0.35875 + 0.48829 * Math.Cos(Math.PI * u) + 0.14128 * Math.Cos(2 * Math.PI * u) + 0.01168 * Math.Cos(3 * Math.PI * u)); sum += c[i]; }
                table = new float[taps * 256]; for (int t = 0; t < taps; t++) for (int v = 0; v < 256; v++) { double s = 0; for (int k = 0; k < 8; k++) s += ((lsb ? v >> k : v >> 7 - k) & 1) == 1 ? c[t * 8 + k] : -c[t * 8 + k]; table[t << 8 | v] = (float)(2 * s / sum); } // DSD's full level is half modulation
                line = Enumerable.Range(0, Channels).Select(i => new byte[taps + 65536]).ToArray(); Seek(0);
            }
            catch { f.Dispose(); throw; }
        }
        bool More()
        {
            int keep = have - at; foreach (var l in line) Buffer.BlockCopy(l, at, l, 0, keep); have = keep; at = 0; if (pos >= bytes) return false;
            int n; if (dsf) // whole blocks, one channel after the other
            {
                long k = pos / block; int skip = (int)(pos % block); n = (int)Math.Min(block - skip, bytes - pos); if (raw.Length < block) raw = new byte[block]; for (int c = 0; c < Channels; c++) { f.Position = start + (k * Channels + c) * block; if (Fill(f, raw, block) < skip + n) return false; Buffer.BlockCopy(raw, skip, line[c], have, n); }
            }
            else { n = (int)Math.Min(8192, bytes - pos); if (raw.Length < n * Channels) raw = new byte[n * Channels]; f.Position = start + pos * Channels; n = Fill(f, raw, n * Channels) / Channels; if (n == 0) return false; for (int i = 0, p = 0; i < n; i++) for (int c = 0; c < Channels; c++) line[c][have + i] = raw[p++]; }
            have += n; pos += n; return true;
        }
        public override int Read(float[] to, int frames)
        {
            int n = 0; while (n < frames) { if (have - at < taps && !More()) break; if (have - at < taps) continue; for (int c = 0; c < Channels; c++) { float s = 0; var l = line[c]; for (int t = 0, k = 0; t < taps; t++, k += 256) s += table[k | l[at + t]]; to[n * Channels + c] = Math.Max(-1, Math.Min(1, s)); } at += step; n++; } return n;
        }
        public override void Seek(double t) { pos = Math.Max(0, Math.Min(bytes, (long)(t * Rate) * step)); have = at = 0; }
        public override void Dispose() { f.Dispose(); }
    }

    // Everything Windows itself can decode.
    class MfSource : Source
    {
        [ComImport, Guid("44ae0fa8-ea31-4109-8d2e-4cae4997c555"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IType { void a0(); void a1(); void a2(); void a3(); [PreserveSig] int GetUINT32(ref Guid k, out int v); void a5(); void a6(); [PreserveSig] int GetGUID(ref Guid k, out Guid v); void a8(); void a9(); void b0(); void b1(); void b2(); void b3(); void b4(); void b5(); void b6(); void b7(); void b8(); void b9(); void c0(); void SetGUID(ref Guid k, ref Guid v); }
        [ComImport, Guid("c40a00f2-b93a-4d80-ae8c-5a1c634f58e4"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ISample { void a0(); void a1(); void a2(); void a3(); void a4(); void a5(); void a6(); void a7(); void a8(); void a9(); void b0(); void b1(); void b2(); void b3(); void b4(); void b5(); void b6(); void b7(); void b8(); void b9(); void c0(); void c1(); void c2(); void c3(); void c4(); void c5(); void c6(); void c7(); void c8(); void c9(); void d0(); void d1(); void d2(); void d3(); void d4(); void d5(); void d6(); void d7(); void ConvertToContiguousBuffer(out IBuffer b); }
        [ComImport, Guid("045FA593-8799-42b8-BC8D-8968C6453507"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IBuffer { void Lock(out IntPtr p, out int max, out int now); void Unlock(); }
        [StructLayout(LayoutKind.Sequential)] struct Prop { public ushort vt, r1, r2, r3; public long v, w; }
        [ComImport, Guid("70ae66f2-c809-4e4f-8915-bdcb406b7993"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IReader { void a0(); void SetStreamSelection(int i, [MarshalAs(UnmanagedType.Bool)] bool on); void a2(); void GetCurrentMediaType(int i, out IType t); [PreserveSig] int SetCurrentMediaType(int i, IntPtr r, IType t); void SetCurrentPosition(ref Guid g, ref Prop p); [PreserveSig] int ReadSample(int i, int flags, out int stream, out int got, out long time, out ISample s); void Flush(int i); void a8(); [PreserveSig] int GetPresentationAttribute(int i, ref Guid k, out Prop p); }
        [DllImport("mfplat.dll")] static extern int MFStartup(int v, int f);
        [DllImport("mfplat.dll", PreserveSig = false)] static extern void MFCreateMediaType(out IType t);
        [DllImport("mfreadwrite.dll", CharSet = CharSet.Unicode, PreserveSig = false)] static extern void MFCreateSourceReaderFromURL(string u, IntPtr a, out IReader r);
        static Guid Major = new Guid("48eba18e-f8c9-4687-bf11-0a74c9f96a8f"), Sub = new Guid("f7e34c9a-42e8-4714-b74b-cb29d72c35e5"), Sound = new Guid("73647561-0000-0010-8000-00AA00389B71"), Float = new Guid("00000003-0000-0010-8000-00AA00389B71"), Pcm = new Guid("00000001-0000-0010-8000-00AA00389B71"),
            KRate = new Guid("5faeeae7-0290-4c31-9e8a-c534f68d9dba"), KCh = new Guid("37e48bf5-645e-4c5b-89de-ada9e29b696a"), KBits = new Guid("f2deb57f-40fa-4764-aa33-ed4f2d1ff669"), KLen = new Guid("6c990d33-bb8e-477a-8598-0d5d96fcd88a");
        const int First = unchecked((int)0xFFFFFFFD), All = unchecked((int)0xFFFFFFFE), Whole = unchecked((int)0xFFFFFFFF); static int started;

        IReader r; int bits; bool real; float[] left = new float[0]; int have, at; byte[] raw = new byte[0]; double skipTo = -1;
        public MfSource(string path)
        {
            if (Interlocked.Exchange(ref started, 1) == 0) MFStartup(0x20070, 1); MFCreateSourceReaderFromURL(path, IntPtr.Zero, out r); r.SetStreamSelection(All, false); r.SetStreamSelection(First, true);
            if (!Ask(Float) && !Ask(Pcm)) { Dispose(); throw new NotSupportedException(); } IType t; r.GetCurrentMediaType(First, out t); Guid g; t.GetGUID(ref Sub, out g); real = g == Float; t.GetUINT32(ref KRate, out Rate); t.GetUINT32(ref KCh, out Channels); t.GetUINT32(ref KBits, out bits); Marshal.ReleaseComObject(t);
            Prop p; if (r.GetPresentationAttribute(Whole, ref KLen, out p) == 0) Length = p.v / 1e7; if (Rate < 1 || Channels < 1 || !(bits == 16 || bits == 24 || bits == 32)) { Dispose(); throw new NotSupportedException(); }
        }
        bool Ask(Guid kind) { IType t; MFCreateMediaType(out t); t.SetGUID(ref Major, ref Sound); t.SetGUID(ref Sub, ref kind); int e = r.SetCurrentMediaType(First, IntPtr.Zero, t); Marshal.ReleaseComObject(t); return e == 0; }

        bool More()
        {
            for (int k = 0; k < 200; k++)
            {
                int s, flags; long time; ISample x; int e = r.ReadSample(First, 0, out s, out flags, out time, out x); if (e < 0) throw new IOException(Lang.S("File bị lỗi giữa chừng")); if (x == null) { if ((flags & 2) != 0) return false; continue; }
                IBuffer b; x.ConvertToContiguousBuffer(out b); IntPtr p; int max, n; b.Lock(out p, out max, out n); int w = bits / 8, m = n / w; if (left.Length < m) left = new float[m];
                if (real) Marshal.Copy(p, left, 0, m); else { if (raw.Length < n) raw = new byte[n]; Marshal.Copy(p, raw, 0, n); for (int i = 0, q = 0; i < m; i++, q += w) left[i] = w == 2 ? BitConverter.ToInt16(raw, q) / 32768f : w == 3 ? ((raw[q] << 8 | raw[q + 1] << 16 | raw[q + 2] << 24) >> 8) / 8388608f : BitConverter.ToInt32(raw, q) / 2147483648f; }
                b.Unlock(); Marshal.ReleaseComObject(b); Marshal.ReleaseComObject(x); have = m; at = 0;
                if (skipTo >= 0) { long drop = (long)Math.Round((skipTo - time / 1e7) * Rate) * Channels; if (drop >= have) continue; if (drop > 0) at = (int)drop; skipTo = -1; } // Windows lands on the start of a packet, the rest is cut here
                if (have > at) return true;
            }
            return false;
        }
        public override int Read(float[] to, int frames)
        {
            int want = frames * Channels, n = 0; while (n < want) { if (at >= have && !More()) break; int k = Math.Min(want - n, have - at); Array.Copy(left, at, to, n, k); at += k; n += k; } return n / Channels;
        }
        public override void Seek(double t) { var g = Guid.Empty; var p = new Prop { vt = 20, v = (long)(Math.Max(0, t) * 1e7) }; r.SetCurrentPosition(ref g, ref p); have = at = 0; skipTo = t; }
        public override void Dispose() { if (r != null) Marshal.ReleaseComObject(r); r = null; }
    }

    // One thread reads ahead about a second and hands it to Windows. The next file is opened early and joined without a gap when it has the same format.
    public class Player : IDisposable
    {
        // The class behind this is declared once in Core.cs: .NET allows only one per program, a second one breaks both.
        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IDevices { void a0(); [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IDevice d); }
        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IDevice { void Activate(ref Guid id, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o); void a1(); void GetId([MarshalAs(UnmanagedType.LPWStr)] out string id); }
        [ComImport, Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IClient { [PreserveSig] int Initialize(int mode, uint flags, long buffer, long period, IntPtr format, IntPtr session); void GetBufferSize(out int n); void a2(); [PreserveSig] int GetCurrentPadding(out int n); [PreserveSig] int IsFormatSupported(int mode, IntPtr f, IntPtr close); void a5(); [PreserveSig] int GetDevicePeriod(out long usual, out long least); [PreserveSig] int Start(); [PreserveSig] int Stop(); [PreserveSig] int Reset(); void a10(); void GetService(ref Guid id, [MarshalAs(UnmanagedType.IUnknown)] out object o); }
        [ComImport, Guid("F294ACFC-3146-4483-A7BF-ADDCA7C260E2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IRender { [PreserveSig] int GetBuffer(int n, out IntPtr p); [PreserveSig] int ReleaseBuffer(int n, int flags); }
        [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IVolume { [PreserveSig] int SetMasterVolume(float v, IntPtr e); }

        readonly bool silent; readonly object gate = new object(); readonly AutoResetEvent wake = new AutoResetEvent(false); Thread worker; volatile bool quit;
        public Player(bool silent) { this.silent = silent; } // silent: tests, a pretend device that takes sound at the normal speed

        // Called from the player's own thread.
        public Func<Track, Track> Next; public Action<Track> Started; public Action Ended; public Action<Track, string, bool> Failed; // Next: what follows this one. Failed: true = the file, false = the device

        Track order; double orderAt; bool orderPlay, hasOrder; double seekTo = -1; bool paused = true, dropNext; double volume = 1; // what the window asks for
        Track track; Source now, after; Track afterTrack; bool asked; double pos; int rate, ch; // what the thread is doing
        public Track Current { get { lock (gate) return hasOrder ? order : track; } }
        public bool Playing { get { lock (gate) return !paused && (hasOrder || track != null); } }
        public double Position { get { lock (gate) return hasOrder ? orderAt : seekTo >= 0 ? seekTo : pos; } }
        public double Volume { get { lock (gate) return volume; } set { lock (gate) volume = Math.Max(0, Math.Min(1, value)); wake.Set(); } }

        public void Play(Track t, double at = 0, bool play = true) { lock (gate) { order = t; orderAt = at; orderPlay = play; hasOrder = true; seekTo = -1; paused = !play; } Go(); }
        public void Pause(bool on) { lock (gate) paused = on; Go(); }
        public void Seek(double at) { lock (gate) { if (hasOrder) orderAt = at; else seekTo = Math.Max(0, at); } Go(); }
        public void Stop() { lock (gate) { order = null; hasOrder = true; paused = true; seekTo = -1; } Go(); }
        public void Requeue() { lock (gate) dropNext = true; wake.Set(); } // the queue changed: ask for the next one again
        void Go() { if (worker == null) { worker = new Thread(Work) { IsBackground = true, Name = "Overtone player", Priority = ThreadPriority.AboveNormal }; worker.SetApartmentState(ApartmentState.MTA); worker.Start(); } wake.Set(); }
        public void Dispose() { quit = true; wake.Set(); if (worker != null) worker.Join(1500); }

        // ---- the device ----
        bool open, tried; Exact line; float[] buf = new float[0]; byte[] bytes = new byte[0]; long endAt; // line: only while going straight to the DAC
        volatile bool direct; volatile EqPlan eq = EqPlan.None; volatile string refused, going;
        public bool Direct { get { return direct; } set { if (direct == value) return; direct = value; if (!value) refused = null; wake.Set(); } } // asked for
        public EqPlan Eq { set { eq = value; } }
        public string Refused { get { return refused; } } // why the DAC did not take this song that way
        public bool Straight { get { return direct && refused == null; } }
        public string Going { get { return going; } } // what the DAC gets
        public bool Pure { get { var l = line; return l != null && l.Pure; } }
        public double TakePeak() { var l = line; if (l == null) return 0; double p = l.Peak; l.Peak = 0; return p; }
        public double TakeLevel() { var l = line; if (l == null) return 0; double p = l.Level; l.Level = 0; return p; }
        public Action<byte[], int> Tee; public Func<int, string> Refuse; public int[] Shape = { 32, 4 }; // tests: what would go out, which rates the pretend DAC does not take, bits and bytes

        // What was sent lately, one channel at about 48 kHz, so the spectrum can show what is heard now.
        readonly float[] tap = new float[65536], left = new float[65536], right = new float[65536]; double tapSum, leftSum, rightSum; long bothAt; int tapStep = 1; long heardAt; double heardWhen; readonly System.Diagnostics.Stopwatch tapClock = System.Diagnostics.Stopwatch.StartNew();
        public double Tap(double[] to)
        {
            if (!running) return -1; long end; lock (tap) end = Math.Min(written, heardAt + (long)((tapClock.Elapsed.TotalSeconds - heardWhen) * rate)) / tapStep; for (int i = 0; i < to.Length; i++) { long k = end - to.Length + i; to[i] = k < 0 ? 0 : tap[k & 65535]; } return (double)rate / tapStep;
        }
        // Both sides since the last time: the mean of the sound left and right, then the peaks. Nothing new yet: what was there stays.
        public bool Both(double[] to)
        {
            if (!running) return false; lock (tap)
            {
                long end = Math.Min(written, heardAt + (long)((tapClock.Elapsed.TotalSeconds - heardWhen) * rate)) / tapStep, from = bothAt; if (end == from) return true; if (end < from || end - from > 9600) from = Math.Max(0, end - 800); bothAt = end; double a = 0, b = 0, p = 0, q = 0; for (long k = from; k < end; k++) { double l = Math.Abs(left[k & 65535]), r = Math.Abs(right[k & 65535]); a += l; b += r; if (l > p) p = l; if (r > q) q = r; }
                double n = Math.Max(1, end - from); to[0] = a / n; to[1] = b / n; to[2] = p; to[3] = q; return true;
            }
        }
        IClient client; IRender render; IVolume vol; string device; int size; bool running; long written; float heardVol = -1; readonly System.Diagnostics.Stopwatch fake = new System.Diagnostics.Stopwatch(); long fakeFrom;
        readonly List<KeyValuePair<long, KeyValuePair<Track, double>>> marks = new List<KeyValuePair<long, KeyValuePair<Track, double>>>(); // from this frame on, this track from this second on is heard
        static string DefaultId() { IDevice d; if (((IDevices)(object)new MMDeviceEnumerator()).GetDefaultAudioEndpoint(0, 1, out d) != 0) return null; string id; d.GetId(out id); return id; }

        void OpenDevice(int r, int c)
        {
            CloseDevice(); rate = r; ch = c; written = 0; marks.Clear(); tried = direct; refused = null; tapStep = Math.Max(1, (int)Math.Round(r / 48000.0)); tapSum = 0;
            if (silent) { if (tried) { string no = Refuse == null ? null : Refuse(r); if (no != null) refused = no; else { line = new Exact(r, c, c, Shape[0], Shape[1], false); going = Kind(line); } } size = line != null ? r / 4 : r; fakeFrom = 0; fake.Reset(); open = true; return; }
            IDevice d; if (((IDevices)(object)new MMDeviceEnumerator()).GetDefaultAudioEndpoint(0, 1, out d) != 0) throw new IOException(Lang.S("Không có thiết bị phát")); d.GetId(out device); if (tried) { string why; if (GoStraight(d, r, c, out why)) { open = true; return; } refused = why; } object o; var g = typeof(IClient).GUID; d.Activate(ref g, 23, IntPtr.Zero, out o); client = (IClient)o;
            var f = new byte[40]; Action<int, int, int> put = (at, v, n) => Buffer.BlockCopy(BitConverter.GetBytes(v), 0, f, at, n); put(0, 0xFFFE, 2); put(2, c, 2); put(4, r, 4); put(8, r * c * 4, 4); put(12, c * 4, 2); put(14, 32, 2); put(16, 22, 2); put(18, 32, 2); put(20, c == 1 ? 4 : c == 2 ? 3 : c == 4 ? 0x33 : c == 6 ? 0x3F : c == 8 ? 0x63F : (1 << c) - 1, 4); new Guid("00000003-0000-0010-8000-00AA00389B71").ToByteArray().CopyTo(f, 24);
            var p = Marshal.AllocHGlobal(40); try { Marshal.Copy(f, 0, p, 40); int e = client.Initialize(0, 0x88000000, 10000000, 0, p, IntPtr.Zero); if (e < 0) throw new IOException(Lang.S("Thiết bị không nhận (") + e.ToString("X8") + Lang.S("). App khác có thể đang giữ riêng thiết bị.")); } finally { Marshal.FreeHGlobal(p); } // Windows converts to the rate of the device
            client.GetBufferSize(out size); g = typeof(IRender).GUID; client.GetService(ref g, out o); render = (IRender)o; g = typeof(IVolume).GUID; client.GetService(ref g, out o); vol = (IVolume)o; heardVol = -1; open = true;
        }

        static byte[] Wave(int r, int c, int bits, int bytes, bool real)
        {
            var f = new byte[40]; Action<int, int, int> put = (at, v, n) => Buffer.BlockCopy(BitConverter.GetBytes(v), 0, f, at, n); put(0, 0xFFFE, 2); put(2, c, 2); put(4, r, 4); put(8, r * c * bytes, 4); put(12, c * bytes, 2); put(14, bytes * 8, 2); put(16, 22, 2); put(18, bits, 2); put(20, c == 1 ? 4 : c == 2 ? 3 : c == 4 ? 0x33 : c == 6 ? 0x3F : c == 8 ? 0x63F : (1 << c) - 1, 4); new Guid((real ? "00000003" : "00000001") + "-0000-0010-8000-00AA00389B71").ToByteArray().CopyTo(f, 24); return f;
        }
        static string Kind(Exact l) { return (l.Rate / 1000.0).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " kHz, " + l.Bits + "-bit"; }
        static readonly int[][] Ways = { new[] { 32, 4, 0 }, new[] { 24, 4, 0 }, new[] { 24, 3, 0 }, new[] { 32, 4, 1 }, new[] { 16, 2, 0 } }; // bits, bytes, floating; the best first

        static IClient Fresh(IDevice d) { object o; var g = typeof(IClient).GUID; d.Activate(ref g, 23, IntPtr.Zero, out o); return (IClient)o; }
        // Takes the device for this app alone, at the rate of the song. False: it does not want to, and the song goes through Windows.
        bool GoStraight(IDevice d, int r, int c, out string why)
        {
            const int Aligned = unchecked((int)0x88890019), Busy = unchecked((int)0x8889000A), Forbidden = unchecked((int)0x8889000E); int e = 0; why = null; bool fits = false; var k = Fresh(d); var p = Marshal.AllocHGlobal(40);
            try
            {
                foreach (int many in c == 1 ? new[] { 2, 1 } : new[] { c }) foreach (var way in Ways)
                {
                    Marshal.Copy(Wave(r, many, way[0], way[1], way[2] == 1), 0, p, 40); e = k.IsFormatSupported(1, p, IntPtr.Zero); if (e == Forbidden) { why = Lang.S("Windows chặn quyền Exclusive của thiết bị này"); return false; } if (e != 0) continue;
                    fits = true; long usual, least; if (k.GetDevicePeriod(out usual, out least) < 0) usual = 100000;
                    foreach (long len in new long[] { 2500000, 1000000, usual * 2 })
                    {
                        for (int again = 0; again < 4; again++)
                        {
                            e = k.Initialize(1, 0, len, usual, p, IntPtr.Zero); if (e == Aligned) { int n; k.GetBufferSize(out n); Marshal.ReleaseComObject(k); k = Fresh(d); e = k.Initialize(1, 0, (long)(1e7 * n / r + 0.5), usual, p, IntPtr.Zero); }
                            if (e >= 0) break; Marshal.ReleaseComObject(k); k = Fresh(d); if (e != Busy) break; Thread.Sleep(60); // just let go of: a moment more
                        }
                        if (e < 0) { if (e == Busy) break; continue; }
                        object o; var g = typeof(IRender).GUID; k.GetBufferSize(out size); k.GetService(ref g, out o); render = (IRender)o; client = k; k = null; line = new Exact(r, c, many, way[0], way[1], way[2] == 1); going = Kind(line); return true;
                    }
                    if (e == Busy) { why = Lang.S("app khác đang giữ thiết bị"); return false; }
                }
                why = fits ? Lang.S("thiết bị báo lỗi ") + e.ToString("X8") : Lang.S("DAC không hỗ trợ ") + (r / 1000.0).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " kHz"; return false;
            }
            finally { Marshal.FreeHGlobal(p); if (k != null) Marshal.ReleaseComObject(k); }
        }

        // One piece of sound to the device.
        void Send(int n, double v)
        {
            if (line == null) { if (!silent) { IntPtr p; if (render.GetBuffer(n, out p) < 0) throw new InvalidOperationException(); Marshal.Copy(buf, 0, p, n * ch); render.ReleaseBuffer(n, 0); } lock (tap) for (int f = 0; f < n; f++) { double s = 0; for (int c = 0; c < ch; c++) s += buf[f * ch + c]; Drip(f, s / ch, buf[f * ch], buf[f * ch + (ch > 1 ? 1 : 0)]); } written += n; return; }
            int size = n * line.Frame; if (bytes.Length < size) bytes = new byte[size]; line.Run(buf, n, eq, v, bytes); var x = line.Last; lock (tap) for (int f = 0; f < n; f++) { double s = 0; for (int c = 0; c < ch; c++) s += x[f * ch + c]; Drip(f, s / ch, x[f * ch], x[f * ch + (ch > 1 ? 1 : 0)]); } Out(n);
        }
        void Drip(int f, double v, double l, double r) { tapSum += v; leftSum += l; rightSum += r; if ((written + f) % tapStep != tapStep - 1) return; long i = ((written + f) / tapStep) & 65535; tap[i] = (float)(tapSum / tapStep); left[i] = (float)(leftSum / tapStep); right[i] = (float)(rightSum / tapStep); tapSum = leftSum = rightSum = 0; }
        void Out(int n) { if (Tee != null) Tee(bytes, n * line.Frame); if (!silent) { IntPtr p; if (render.GetBuffer(n, out p) < 0) throw new InvalidOperationException(); Marshal.Copy(bytes, 0, p, n * line.Frame); render.ReleaseBuffer(n, 0); } written += n; }
        void Hush(int n) { if (n <= 0) return; int size = n * line.Frame; if (bytes.Length < size) bytes = new byte[size]; Array.Clear(bytes, 0, size); Out(n); }
        // Windows gives no volume to turn down here: the sound itself is led to nothing, and the device stops once that was heard.
        void LeadOut()
        {
            if (now == null) return; int n = rate / 50; for (int i = 0; i < 20 && size - Waiting() < n; i++) Thread.Sleep(5); if (size - Waiting() < n) return;
            if (buf.Length < n * ch) buf = new float[n * ch]; n = now.Read(buf, n); if (n > 0) Send(n, 0); long end = written; Hush(Math.Min(rate / 20, size - Waiting())); for (int i = 0; i < 80 && written - Waiting() < end; i++) Thread.Sleep(5);
        }
        // Gives the device back. The song goes on later from where it was heard, also when the next one was being read already.
        void LetGo() { lock (gate) if (track != null && !hasOrder && (marks.Count > 1 || now == null)) { order = track; orderAt = pos; hasOrder = true; } CloseDevice(); }
        Track Hear(int wait) // what is heard at this moment; returns a track that has just begun
        {
            long heard = written - wait; lock (tap) { heardAt = heard; heardWhen = tapClock.Elapsed.TotalSeconds; } Track changed = null; while (marks.Count > 1 && marks[1].Key <= heard) { marks.RemoveAt(0); changed = marks[0].Value.Key; }
            if (marks.Count > 0) lock (gate) { if (!hasOrder) { track = marks[0].Value.Key; if (seekTo < 0) pos = marks[0].Value.Value + Math.Max(0, heard - marks[0].Key) / (double)rate; } else changed = null; } return changed;
        }

        void CloseDevice() { open = running = false; line = null; going = null; fake.Stop(); if (client != null) { client.Stop(); foreach (object o in new object[] { vol, render, client }) if (o != null) Marshal.ReleaseComObject(o); } client = null; render = null; vol = null; }
        int Waiting() { if (silent) return (int)Math.Max(0, written - fakeFrom - (long)(fake.Elapsed.TotalSeconds * rate)); int n; if (client.GetCurrentPadding(out n) < 0) throw new InvalidOperationException(); return n; } // the device went away
        void Loud(double v) { if ((float)v == heardVol) return; heardVol = (float)v; if (vol != null) vol.SetMasterVolume(heardVol, IntPtr.Zero); }
        void Fade(bool up) { double v; lock (gate) v = volume; v = v * v; if (silent) { Loud(v); return; } for (int i = 1; i <= 6; i++) { Loud(v * (up ? i : 6 - i) / 6.0); Thread.Sleep(5); } } // squared: feels even along the slider
        void Run(bool on)
        {
            if (on == running) return; if (line != null) { if (on) { if (silent) fake.Start(); else if (client.Start() < 0) throw new InvalidOperationException(); running = true; } else { LeadOut(); if (silent) fake.Stop(); else client.Stop(); running = false; } return; }
            if (on) { if (silent) fake.Start(); else { Loud(0); if (client.Start() < 0) throw new InvalidOperationException(); } running = true; Fade(true); } else { Fade(false); if (silent) fake.Stop(); else client.Stop(); running = false; double v; lock (gate) v = volume; Loud(v * v); } // the volume belongs to the whole app in Windows: left at zero, everything else here would be mute as well
        }
        void Empty() { marks.Clear(); if (!open) return; Run(false); if (silent) { fakeFrom = written; fake.Reset(); } else client.Reset(); if (!silent) written = 0; }

        void Drop(ref Source s) { if (s != null) try { s.Dispose(); } catch (Exception) { } s = null; }
        void Fail(Track t, Exception e, bool file = true) { if (Failed != null) Failed(t, e is FileNotFoundException || e is DirectoryNotFoundException ? Lang.S("File không còn ở vị trí cũ") : file && (e is NotSupportedException || e is COMException) ? Lang.S("Windows không hỗ trợ định dạng này") : e.Message.TrimEnd('.'), file); }

        // Opens what comes after the file read last. Files that cannot be read are passed over.
        void Fetch() { asked = true; if (Next == null || marks.Count == 0) return; var last = marks[marks.Count - 1].Value.Key; for (int k = 0; k < 20 && after == null; k++) { afterTrack = Next(last); if (afterTrack == null) return; try { after = Source.Open(afterTrack); } catch (Exception e) { Fail(afterTrack, e); last = afterTrack; } } }

        [DllImport("avrt.dll", CharSet = CharSet.Unicode)] static extern IntPtr AvSetMmThreadCharacteristicsW(string task, ref int index);
        void Work()
        {
            if (!silent) try { int i = 0; AvSetMmThreadCharacteristicsW("Pro Audio", ref i); } catch (Exception) { } // sound before everything else
            bool ending = false; double lastCheck = 0; Track trying = null; var watch = System.Diagnostics.Stopwatch.StartNew();
            while (!quit)
            {
                try
                {
                    Track want = null; bool got = false, stop; double at = 0, seek; lock (gate) { if (hasOrder) { got = true; trying = want = order; at = orderAt; } seek = seekTo; stop = paused; }
                    if (got)
                    {
                        Empty(); Drop(ref now); Drop(ref after); afterTrack = null; asked = ending = false; lock (gate) { track = null; }
                        if (want != null) { try { now = Source.Open(want); if (at > 0) now.Seek(at); } catch (Exception e) { Drop(ref now); lock (gate) { if (order == want) hasOrder = false; pos = 0; } Fail(want, e); continue; } if (stop && direct) CloseDevice(); else if (!open || rate != now.Rate || ch != now.Channels || tried != direct || refused != null) OpenDevice(now.Rate, now.Channels); if (line != null) line.Begin(at > 0); if (open) marks.Add(new KeyValuePair<long, KeyValuePair<Track, double>>(written, new KeyValuePair<Track, double>(want, at))); }
                        bool still; lock (gate) { still = order == want; track = want; pos = at; if (still) hasOrder = false; } if (want != null && still && Started != null) Started(want); if (!still) continue;
                    }
                    else if (seek >= 0)
                    {
                        if (track != null) { if (marks.Count > 1 || now == null) { lock (gate) { order = track; orderAt = seek; hasOrder = true; seekTo = -1; } continue; } Empty(); now.Seek(seek); ending = false; if (line != null) line.Begin(true); if (open) marks.Add(new KeyValuePair<long, KeyValuePair<Track, double>>(written, new KeyValuePair<Track, double>(track, seek))); } // joined already: start that file afresh
                        lock (gate) { pos = seek; if (seekTo == seek) seekTo = -1; }
                    }
                    if (track == null) { if (running) Run(false); if (line != null) CloseDevice(); wake.WaitOne(500); continue; }
                    if (open && tried != direct) { if (running) { Run(false); Hear(Waiting()); } LetGo(); ending = false; continue; } // switched over in the middle of a song
                    if (!open && stop && direct) { wake.WaitOne(500); continue; } // paused: the device belongs to everyone

                    if (!silent && client != null && watch.Elapsed.TotalSeconds > lastCheck + 1) { lastCheck = watch.Elapsed.TotalSeconds; if (DefaultId() != device) throw new InvalidOperationException(); } // another device was chosen in Windows
                    if (!open) { OpenDevice(now != null ? now.Rate : rate, now != null ? now.Channels : ch); if (now != null) now.Seek(pos); if (line != null) line.Begin(pos > 0); marks.Add(new KeyValuePair<long, KeyValuePair<Track, double>>(written, new KeyValuePair<Track, double>(track, pos))); }
                    int wait = Waiting(), room = size - wait; bool redo; lock (gate) { redo = dropNext; dropNext = false; } if (redo && after != null) { Drop(ref after); afterTrack = null; } if (redo) asked = false;
                    if (now != null && now.Length > 0 && !asked && marks.Count > 0) { double read = marks[marks.Count - 1].Value.Value + (written - marks[marks.Count - 1].Key) / (double)rate; if (read > now.Length - 6) Fetch(); }
                    double loud; lock (gate) loud = volume; loud *= loud;
                    while (now != null && room >= 1024)
                    {
                        int n = Math.Min(4096, room); if (buf.Length < n * ch) buf = new float[n * ch]; n = now.Read(buf, n);
                        if (n == 0) { Drop(ref now); if (!asked) Fetch(); if (after != null && after.Rate == rate && after.Channels == ch) { now = after; after = null; asked = false; marks.Add(new KeyValuePair<long, KeyValuePair<Track, double>>(written, new KeyValuePair<Track, double>(afterTrack, 0))); afterTrack = null; continue; } ending = true; endAt = written; break; }
                        Send(n, loud); room -= n;
                    }
                    if (ending && line != null) Hush(Math.Min(room, rate / 10)); // silence behind the last note, so that nothing old is played again
                    if (stop == running) Run(!stop); if (running) Loud(loud);

                    // what is heard at this moment
                    wait = Waiting(); var changed = Hear(wait); if (changed != null && Started != null) Started(changed); if (stop && line != null) { LetGo(); continue; }
                    if (ending && (line != null ? written - wait >= endAt : wait == 0))
                    {
                        ending = false; if (after != null) { var s = after; var t = afterTrack; after = null; afterTrack = null; asked = false; OpenDevice(s.Rate, s.Channels); now = s; marks.Add(new KeyValuePair<long, KeyValuePair<Track, double>>(written, new KeyValuePair<Track, double>(t, 0))); lock (gate) { if (hasOrder) continue; track = t; pos = 0; } if (Started != null) Started(t); continue; }
                        Run(false); lock (gate) { if (!hasOrder) { paused = true; track = null; pos = 0; } } if (Ended != null) Ended();
                    }
                    wake.WaitOne(running ? 40 : 500);
                }
                catch (InvalidOperationException) { LetGo(); ending = false; Thread.Sleep(300); } // opened again at the same place in the next round
                catch (Exception e) { var t = track ?? trying; CloseDevice(); Drop(ref now); Drop(ref after); lock (gate) { if (!hasOrder || order == trying) { hasOrder = false; track = null; paused = true; } } Fail(t, e, false); }
            }
            CloseDevice(); Drop(ref now); Drop(ref after);
        }
    }
}
