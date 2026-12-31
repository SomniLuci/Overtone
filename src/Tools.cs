// Tools around an EQ that need no window: other headphones and pads, EQ per song, quiet listening, EQ as text, and the test tone.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;

namespace EqGon
{
    // Headphone and pad combinations that were measured next to a stock Cosmo by the same people (public squig.link data:
    // Super* Review, VSG, boizoff, Unheard Lab). Delta = Cosmo minus this one, 121 points as in Zone.F. Fix = bands that make it sound like the Cosmo.
    public static class Pads
    {
        public static readonly string[] Label = { Lang.S("Cosmo đệm gốc"), Lang.S("Para pad da đục lỗ"), Lang.S("Para pad hybrid"), Lang.S("Cosmo gắn pad hybrid của Para"), Lang.S("Cosmo gắn pad EP100A") };
        public static readonly string[] Prefix = { "COSMO", "PARA", "PARA HYBRID", "COSMO PAD HYBRID", "COSMO EP100A" };
        public static readonly string[] Phone = { "Cosmo", "Para", "Para", "Cosmo", "Cosmo" };
        static readonly string[] delta = { "", "7.17,6.85,6.47,6.06,5.64,5.22,4.83,4.49,4.18,3.85,3.49,3.09,2.69,2.27,1.87,1.49,1.14,0.82,0.53,0.26,-0.01,-0.28,-0.54,-0.78,-1.01,-1.2,-1.35,-1.46,-1.54,-1.59,-1.63,-1.66,-1.67,-1.66,-1.62,-1.56,-1.49,-1.42,-1.33,-1.23,-1.12,-1,-0.87,-0.72,-0.56,-0.39,-0.22,-0.06,0.1,0.25,0.39,0.53,0.67,0.8,0.9,0.96,1,1.02,1.04,1.04,1,0.93,0.86,0.82,0.79,0.76,0.72,0.68,0.64,0.59,0.52,0.47,0.45,0.41,0.29,0.08,-0.15,-0.33,-0.47,-0.59,-0.78,-1.03,-1.32,-1.63,-2.03,-2.58,-3.23,-3.8,-4.15,-4.32,-4.4,-4.47,-4.59,-4.78,-5.07,-5.51,-6.11,-6.64,-6.8,-6.43,-5.69,-4.96,-4.53,-4.37,-4.38,-4.51,-4.91,-5.68,-6.41,-6.29,-5.19,-3.76,-2.6,-1.87,-1.22,-0.11,1.36,2.19,1.8,0.86,0.24", "1.29,1.14,0.97,0.78,0.57,0.37,0.18,0.02,-0.1,-0.17,-0.22,-0.25,-0.29,-0.37,-0.51,-0.67,-0.8,-0.92,-1.06,-1.23,-1.39,-1.48,-1.52,-1.55,-1.58,-1.61,-1.62,-1.62,-1.61,-1.6,-1.59,-1.59,-1.6,-1.61,-1.63,-1.64,-1.65,-1.65,-1.65,-1.64,-1.63,-1.61,-1.58,-1.54,-1.49,-1.43,-1.37,-1.3,-1.23,-1.14,-1.04,-0.91,-0.76,-0.58,-0.39,-0.17,0.05,0.29,0.53,0.74,0.91,1.02,1.1,1.19,1.27,1.32,1.37,1.47,1.64,1.87,2.13,2.39,2.63,2.78,2.73,2.47,2.01,1.4,0.73,0.03,-0.67,-1.34,-1.93,-2.43,-2.94,-3.52,-4.16,-4.74,-5.19,-5.56,-5.85,-5.99,-5.91,-5.66,-5.33,-5.09,-5.07,-5.21,-5.27,-5.05,-4.58,-4.11,-3.87,-3.93,-4.31,-4.89,-5.51,-5.91,-5.74,-4.89,-3.82,-3.25,-3.33,-3.39,-2.63,-0.98,0.81,1.74,1.49,0.68,0.12", "-0.5,-0.54,-0.59,-0.63,-0.67,-0.7,-0.72,-0.72,-0.68,-0.63,-0.55,-0.48,-0.43,-0.45,-0.55,-0.66,-0.72,-0.72,-0.7,-0.67,-0.66,-0.65,-0.63,-0.62,-0.64,-0.67,-0.69,-0.7,-0.71,-0.72,-0.72,-0.71,-0.71,-0.71,-0.71,-0.7,-0.69,-0.68,-0.67,-0.65,-0.63,-0.6,-0.56,-0.53,-0.51,-0.49,-0.49,-0.47,-0.45,-0.39,-0.32,-0.24,-0.16,-0.06,0.07,0.22,0.4,0.58,0.79,0.99,1.14,1.23,1.25,1.25,1.26,1.28,1.3,1.33,1.41,1.52,1.63,1.7,1.73,1.68,1.48,1.08,0.51,-0.16,-0.82,-1.47,-2.13,-2.75,-3.17,-3.34,-3.41,-3.51,-3.68,-3.82,-3.9,-3.93,-3.89,-3.69,-3.31,-2.88,-2.59,-2.54,-2.65,-2.74,-2.67,-2.36,-1.83,-1.3,-1.06,-1.23,-1.67,-2.12,-2.65,-3.32,-3.6,-3.01,-1.94,-1.33,-1.68,-2.47,-2.7,-2.05,-1.16,-0.55,-0.25,-0.34,-0.9", "-0.07,-0.11,-0.14,-0.16,-0.17,-0.2,-0.22,-0.23,-0.23,-0.22,-0.21,-0.21,-0.21,-0.21,-0.2,-0.19,-0.16,-0.14,-0.12,-0.12,-0.13,-0.15,-0.17,-0.19,-0.2,-0.21,-0.22,-0.22,-0.22,-0.22,-0.21,-0.21,-0.21,-0.21,-0.21,-0.21,-0.2,-0.19,-0.17,-0.15,-0.13,-0.11,-0.11,-0.1,-0.1,-0.09,-0.09,-0.08,-0.07,-0.06,-0.05,-0.03,0,0.05,0.11,0.18,0.27,0.38,0.48,0.57,0.63,0.72,0.85,1.02,1.21,1.35,1.39,1.31,1.12,0.89,0.7,0.6,0.58,0.57,0.5,0.3,-0.05,-0.52,-1.02,-1.49,-1.88,-2.18,-2.32,-2.31,-2.28,-2.36,-2.55,-2.75,-2.94,-3.12,-3.28,-3.29,-3.1,-2.79,-2.54,-2.56,-2.99,-3.7,-4.33,-4.42,-3.81,-2.83,-2.03,-1.65,-1.54,-1.61,-2.05,-2.89,-3.49,-3.05,-1.57,-0.14,0.19,-0.49,-1.08,-0.7,0.43,1.29,1.44,1.27,1.15" };
        static readonly string[] fix = { "", "LSC Fc 58 Hz Gain 2.7 dB Q 0.8|PK Fc 123 Hz Gain -2 dB Q 0.57|PK Fc 498 Hz Gain 1.1 dB Q 0.91|PK Fc 1360 Hz Gain 0.6 dB Q 0.82|PK Fc 3230 Hz Gain -1.9 dB Q 2.11|PK Fc 5370 Hz Gain -3.8 dB Q 0.64|PK Fc 5580 Hz Gain -3.1 dB Q 2.63", "LSC Fc 26 Hz Gain 1.4 dB Q 0.8|PK Fc 148 Hz Gain -2 dB Q 0.4|PK Fc 713 Hz Gain 1.2 dB Q 1.54|PK Fc 1400 Hz Gain 3.7 dB Q 1.56|PK Fc 3320 Hz Gain -2.3 dB Q 1.49|PK Fc 4660 Hz Gain -2.1 dB Q 0.6|PK Fc 4980 Hz Gain -2.6 dB Q 0.65", "LSC Fc 224 Hz Gain -0.8 dB Q 0.8|PK Fc 341 Hz Gain -0.9 dB Q 0.92|PK Fc 907 Hz Gain 1.8 dB Q 0.71|PK Fc 1410 Hz Gain 2.1 dB Q 2.18|PK Fc 2610 Hz Gain -2.7 dB Q 0.93|PK Fc 4490 Hz Gain -2.2 dB Q 0.43|PK Fc 7160 Hz Gain 0.9 dB Q 3", "PK Fc 904 Hz Gain 1.9 dB Q 1.29|PK Fc 1470 Hz Gain 1.3 dB Q 3|PK Fc 2530 Hz Gain -2.3 dB Q 0.68|PK Fc 3670 Hz Gain -1.2 dB Q 3|PK Fc 5880 Hz Gain -3.4 dB Q 3" };
        public static readonly double[][] Delta = delta.Select(s => s == "" ? new double[121] : s.Split(',').Select(x => double.Parse(x, Num.Inv)).ToArray()).ToArray();
        public static List<Band> Fix(int i) { return fix[i] == "" ? new List<Band>() : Preset.FromText("", string.Concat(fix[i].Split('|').Select(b => "Filter: ON " + b + "\n"))).Bands; }

        // Which combination a preset is for: the headphone it belongs to, and the pads named in it.
        public static int Of(string name, string phone)
        {
            Func<string, bool> has = s => name.IndexOf(s, StringComparison.OrdinalIgnoreCase) >= 0;
            return phone == "Para" ? (has("HYBRID") ? 2 : 1) : has("EP100A") || has("EP-100A") ? 4 : has("PAD HYBRID") ? 3 : 0;
        }

        // The same sound on another headphone. A correction that is already in the EQ is taken out again; otherwise its mirror image is added.
        public static Preset Convert(Preset p, int from, int to)
        {
            var q = p.Clone(); var old = Fix(from); var rest = q.Bands.ToList(); bool there = true;
            foreach (var f in old) { int i = rest.FindLastIndex(b => b.ToApo() == f.ToApo()); if (i < 0) { there = false; break; } rest.RemoveAt(i); }
            if (there) q.Bands = rest; else foreach (var f in old) { f.G = -f.G; q.Bands.Add(f); }
            q.Bands.AddRange(Fix(to)); q.Name = NameFor(p.Name, to); q.Pre = 0; q.Pre = q.SafePre(); return q;
        }

        public static string NameFor(string name, int to)
        {
            foreach (var x in Prefix.OrderByDescending(s => s.Length))
                if (name.StartsWith(x + " ", StringComparison.OrdinalIgnoreCase)) { name = name.Substring(x.Length + 1); break; }
            return (Prefix[to] + " " + name).Trim();
        }
    }

    // Low listening levels lose bass, and a little treble, to the ear (equal-loudness contours, ISO 226). db: how much quieter than usual.
    public static class LowLevel
    {
        public const double Max = 20;
        public static Preset Add(Preset p, double db)
        {
            if (db <= 0) return p; var q = p.Clone();
            q.Bands.Add(new Band { Type = "LSC", F = 90, G = Math.Round(db * 0.4, 1), Q = 0.5 }); q.Bands.Add(new Band { Type = "HSC", F = 9000, G = Math.Round(db * 0.1, 1), Q = 0.6 }); return q;
        }
    }

    // An EQ as text for a chat message.
    public static class Share
    {
        public static string Text(Preset p) { return "EQ: " + (p.Name == "" ? Lang.S("Chưa đặt tên") : p.Name) + "\r\n" + p.ToText(); }
        // Chat apps may join the lines or add words around them. Throws FormatException when there is no EQ in it.
        public static Preset Read(string s)
        {
            if (s == null || s.Length > 20000) throw new FormatException(Lang.S("Không thấy EQ nào trong chữ vừa chép."));
            s = Regex.Replace(s, @"\s*(?=(Preamp:|Filter\s*\d*:))", "\n", RegexOptions.IgnoreCase); var m = Regex.Match(s, @"^\s*EQ:[ \t]*([^\r\n]+)", RegexOptions.Multiline | RegexOptions.IgnoreCase);
            string n = m.Success ? Store.CleanName(m.Groups[1].Value) : ""; if (n.Length > 80) n = n.Substring(0, 80).Trim();
            return Preset.FromText(n == "" ? Lang.S("EQ dán vào") : n, s);
        }
    }

    // Which preset belongs to a song, an album or an artist. The closest one counts. A song is "player\ntitle\nartist\nalbum".
    public class Songs
    {
        public static readonly string[] Kinds = { "song", "album", "artist" }, Names = { Lang.S("bài"), "album", Lang.S("ca sĩ") };
        readonly string path; public bool On; public readonly List<string[]> Rules = new List<string[]>(); // kind, key, preset
        public Songs(string file)
        {
            path = file; string s = SafeFile.Read(path); if (s == null) return;
            foreach (var raw in s.Split('\n')) { string l = raw.TrimEnd('\r'); if (l == "on=1") On = true; var a = l.Split('\t'); if (a.Length == 3 && Array.IndexOf(Kinds, a[0]) >= 0) Rules.Add(a); }
        }
        public void Save() { SafeFile.Write(path, "on=" + (On ? "1" : "0") + "\r\n" + string.Concat(Rules.Select(a => string.Join("\t", a) + "\r\n"))); }

        // null: the player did not say
        public static string Key(string kind, string song)
        {
            if (song == null) return null; var a = song.Split('\n').Select(x => Regex.Replace(x, @"\s+", " ").Trim()).ToArray(); if (a.Length < 4) return null;
            string by = a[2] == "" ? "" : " - " + a[2]; return kind == "song" ? (a[1] == "" ? null : a[1] + by) : kind == "album" ? (a[3] == "" ? null : a[3] + by) : a[2] == "" ? null : a[2];
        }
        string[] Rule(string kind, string song) { string k = Key(kind, song); return k == null ? null : Rules.FirstOrDefault(a => a[0] == kind && string.Equals(a[1], k, StringComparison.OrdinalIgnoreCase)); }
        public string Of(string kind, string song) { var a = Rule(kind, song); return a == null ? null : a[2]; }
        public string Find(string song) { return Kinds.Select(k => Of(k, song)).FirstOrDefault(x => x != null); }
        public void Set(string kind, string song, string preset) { var a = Rule(kind, song); if (a != null) Rules.Remove(a); string k = Key(kind, song); if (preset != null && k != null) Rules.Add(new[] { kind, k, preset }); }
        public void Renamed(string old, string now) { if (!Rules.Any(a => a[2] == old)) return; if (now == null) Rules.RemoveAll(a => a[2] == old); else foreach (var a in Rules) if (a[2] == old) a[2] = now; Save(); }
    }

    // A pure tone on the default device, through the EQ like any other sound. Glides, so changing the pitch or the level never clicks.
    public class Tone
    {
        public const double Lo = 3000, Hi = 12000, SweepSeconds = 20, Rate = 48000; const int Frames = 1200, Count = 4;
        readonly object gate = new object(); volatile Thread worker; readonly bool silent; double f = Lo, goal = Lo, db = -36, amp, phase; bool sweep; public volatile string Failed;
        public Tone(bool silent) { this.silent = silent; } // silent: tests, nothing is played

        public bool Playing { get { return worker != null; } }
        public bool Sweeping { get { lock (gate) return sweep && worker != null; } }
        public double Freq { get { lock (gate) return f; } }
        public double Level { get { lock (gate) return db; } set { lock (gate) db = Math.Max(-54, Math.Min(-24, value)); } }

        // What the ear needs more of to hear every pitch equally loud (ISO 226, 60 phon), taken at 60% to stay on the safe side.
        static readonly double[] Cf = { 2500, 3150, 4000, 5000, 6300, 8000, 10000, 12500 }, Cd = { 0.8, 0, 1.2, 4.5, 9.9, 15.2, 16.7, 12.2 };
        public static double Contour(double x)
        {
            if (x <= Cf[0]) return Cd[0] * 0.6; for (int i = 1; i < Cf.Length; i++) if (x <= Cf[i]) return 0.6 * (Cd[i - 1] + (Cd[i] - Cd[i - 1]) * Math.Log(x / Cf[i - 1]) / Math.Log(Cf[i] / Cf[i - 1])); return Cd[Cd.Length - 1] * 0.6;
        }

        public void Sweep() { lock (gate) { sweep = true; f = goal = Lo; if (worker == null) amp = 0; } Start(); }
        public void Hold(double x) { lock (gate) { sweep = false; goal = Math.Max(Lo, Math.Min(Hi, x)); if (worker == null) { f = goal; amp = 0; } } Start(); }
        public void Stop() { worker = null; lock (gate) sweep = false; }
        void Start() { if (worker != null) return; Failed = null; var t = new Thread(Run) { IsBackground = true, Priority = ThreadPriority.AboveNormal }; worker = t; t.Start(); }

        // Next piece of sound, stereo. Returns false once a sweep has reached its end.
        public bool Fill(short[] b, bool fade)
        {
            lock (gate)
            {
                double up = Math.Pow(Hi / Lo, 1 / (SweepSeconds * Rate)), want = 0; bool end = false;
                for (int i = 0; i < b.Length / 2; i++)
                {
                    if (sweep) { f *= up; if (f >= Hi) { f = Hi; end = true; } } else f += (goal - f) * 0.0008;
                    if (i % 48 == 0) want = fade || end ? 0 : Math.Pow(10, (db + Contour(f)) / 20);
                    amp += (want - amp) * 0.002; phase += 2 * Math.PI * f / Rate; if (phase > 2 * Math.PI) phase -= 2 * Math.PI;
                    b[2 * i] = b[2 * i + 1] = (short)Math.Round(Math.Sin(phase) * amp * 32767);
                }
                return !end;
            }
        }

        [StructLayout(LayoutKind.Sequential, Pack = 2)] struct Format { public short Tag, Channels; public int Rate, Bytes; public short Align, Bits, Extra; }
        [StructLayout(LayoutKind.Sequential)] struct Header { public IntPtr Data; public int Length, Recorded; public IntPtr User; public int Flags, Loops; public IntPtr Next, Reserved; }
        [DllImport("winmm.dll")] static extern int waveOutOpen(out IntPtr h, int dev, ref Format f, IntPtr cb, IntPtr inst, int flags);
        [DllImport("winmm.dll")] static extern int waveOutPrepareHeader(IntPtr h, IntPtr hdr, int size);
        [DllImport("winmm.dll")] static extern int waveOutUnprepareHeader(IntPtr h, IntPtr hdr, int size);
        [DllImport("winmm.dll")] static extern int waveOutWrite(IntPtr h, IntPtr hdr, int size);
        [DllImport("winmm.dll")] static extern int waveOutReset(IntPtr h);
        [DllImport("winmm.dll")] static extern int waveOutClose(IntPtr h);

        void Run()
        {
            var me = Thread.CurrentThread; var buf = new short[Frames * 2]; int size = Marshal.SizeOf(typeof(Header)), flags = (int)Marshal.OffsetOf(typeof(Header), "Flags"), bytes = buf.Length * 2;
            if (silent) { while (worker == me) { if (!Fill(buf, false)) break; Thread.Sleep(25); } if (worker == me) worker = null; return; }
            var fmt = new Format { Tag = 1, Channels = 2, Rate = (int)Rate, Bytes = (int)Rate * 4, Align = 4, Bits = 16 }; IntPtr h;
            if (waveOutOpen(out h, -1, ref fmt, IntPtr.Zero, IntPtr.Zero, 0) != 0) { Failed = Lang.S("Không phát được tiếng, chắc app nhạc đang giữ riêng thiết bị (Exclusive/ASIO). Tắt nhạc rồi thử lại."); if (worker == me) worker = null; return; }
            var head = new IntPtr[Count]; var data = new IntPtr[Count];
            try
            {
                for (int i = 0; i < Count; i++)
                {
                    data[i] = Marshal.AllocHGlobal(bytes); head[i] = Marshal.AllocHGlobal(size); Marshal.StructureToPtr(new Header { Data = data[i], Length = bytes }, head[i], false);
                    waveOutPrepareHeader(h, head[i], size); Marshal.WriteInt32(head[i], flags, Marshal.ReadInt32(head[i], flags) | 1); // 1 = done, so free to fill
                }
                int k = 0, tail = -1; // tail: silent pieces still to send after stopping, so the end fades out
                while (tail != 0)
                {
                    int waited = 0; while ((Marshal.ReadInt32(head[k], flags) & 1) == 0 && waited++ < 400) Thread.Sleep(3); if (waited >= 400) { Failed = Lang.S("Thiết bị âm thanh không nhận tiếng nữa."); break; }
                    if (tail < 0 && worker != me) tail = 3; bool more = Fill(buf, tail > 0); if (tail > 0) tail--; else if (!more) tail = 3;
                    Marshal.Copy(buf, 0, data[k], buf.Length); Marshal.WriteInt32(head[k], flags, Marshal.ReadInt32(head[k], flags) & ~1);
                    if (waveOutWrite(h, head[k], size) != 0) { Failed = Lang.S("Thiết bị âm thanh vừa bị ngắt."); break; } k = (k + 1) % Count;
                }
                if (Failed == null) Thread.Sleep(110); // let the fade play
            }
            finally
            {
                waveOutReset(h); for (int i = 0; i < Count; i++) if (head[i] != IntPtr.Zero) { waveOutUnprepareHeader(h, head[i], size); Marshal.FreeHGlobal(head[i]); Marshal.FreeHGlobal(data[i]); }
                waveOutClose(h); if (worker == me) worker = null;
            }
        }
    }
}