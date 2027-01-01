// Makes a new EQ that goes part or all of the way from the current one to a target curve.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace EqGon
{
    public static class Matching
    {
        public const int Most = 12;

        // How far the target counts at a frequency: fully up to 4 kHz, half at 10 kHz, not at all from 12.5 kHz, where measurements cannot be trusted.
        public static double Trust(double f) { return f <= 4000 ? 1 : f <= 10000 ? 1 - 0.5 * Math.Log(f / 4000) / Math.Log(2.5) : f >= 12500 ? 0 : 0.5 * Math.Log(12500 / f) / Math.Log(1.25); }

        // The curve to end up with: part 0 = the EQ as it is, 1 = the target.
        public static double[] Goal(Preset p, Target t, double part) { var e = t.ForEq(p); return Zone.F.Select((f, i) => { double own = p.Db(f); return own + part * Trust(f) * (e[i] - own); }).ToArray(); }

        // Open and very small earphones have next to no bass. Asking them for 40 dB more only costs loudness and overloads them, so there is an end to it.
        public const double Ceiling = 12;
        public static bool Short(Preset p, Target t, double part) { return Zone.Own != null && Goal(p, t, part).Where((v, i) => Zone.F[i] >= 30 && Zone.F[i] <= 10000).Max() > Ceiling + 1.5; }

        static double Weight(double f) { return f < 25 ? 0.5 : f <= 10000 ? 1 : 0.4; }
        static double[] Curve(List<Band> b) { return Zone.F.Select(f => b.Sum(x => x.Db(f, 48000))).ToArray(); }
        static double Cost(double[] c, double[] goal) { double s = 0; for (int i = 0; i < goal.Length; i++) { double e = c[i] - goal[i]; s += Weight(Zone.F[i]) * e * e; } return s; }

        // Adds a band where the fit is worst, then tunes all of them together, until the curve is met or there are enough bands.
        public static List<Band> Fit(double[] goal)
        {
            var b = new List<Band> { new Band { Type = "LSC", F = 105, G = Clamp(goal[8], -12, 12), Q = 0.7 } }; Tune(b, goal);
            while (b.Count < Most)
            {
                var c = Curve(b); if (Math.Sqrt(Cost(c, goal) / goal.Length) < 0.2) break; int at = 0; double worst = 0;
                for (int i = 2; i < goal.Length - 2; i++) { double e = Math.Abs(Enumerable.Range(i - 2, 5).Average(k => goal[k] - c[k])) * Weight(Zone.F[i]); if (e > worst) { worst = e; at = i; } }
                if (worst < 0.15) break; b.Add(new Band { F = Zone.F[at], G = Clamp(goal[at] - c[at], -12, 12), Q = 1.4 }); Tune(b, goal);
            }
            foreach (var x in b) { x.G = Math.Round(x.G, 1); x.F = x.F < 1000 ? Math.Round(x.F) : Math.Round(x.F / 10) * 10; x.Q = Math.Round(x.Q, 2); }
            b.RemoveAll(x => Math.Abs(x.G) < 0.15); return b.OrderBy(x => x.Type == "PK" ? x.F : 0).ToList();
        }

        static double Clamp(double v, double lo, double hi) { return Math.Max(lo, Math.Min(hi, v)); }
        static double Get(Band b, int k) { return k == 0 ? Math.Log(b.F) : k == 1 ? b.G : Math.Log(b.Q); }
        static void Set(Band b, int k, double v)
        {
            bool shelf = b.Type != "PK"; if (k == 0) b.F = Clamp(Math.Exp(v), shelf ? 60 : 25, shelf ? 250 : 17000); else if (k == 1) b.G = Clamp(v, -12, 12); else b.Q = Clamp(Math.Exp(v), shelf ? 0.5 : 0.4, shelf ? 0.9 : 3.5);
        }

        // Levenberg-Marquardt over pitch, gain and width of every band.
        static void Tune(List<Band> b, double[] goal)
        {
            int n = b.Count * 3, m = goal.Length; double damp = 0.01; var c = Curve(b); double best = Cost(c, goal);
            for (int round = 0; round < 25; round++)
            {
                var j = new double[n][]; for (int p = 0; p < n; p++) { var x = b[p / 3].Clone(); double h = p % 3 == 1 ? 0.01 : 0.002; Set(x, p % 3, Get(x, p % 3) + h); j[p] = Zone.F.Select(f => (x.Db(f, 48000) - b[p / 3].Db(f, 48000)) / h).ToArray(); }
                bool better = false; double was = best;
                for (int tries = 0; tries < 6 && !better; tries++)
                {
                    var a = new double[n, n + 1];
                    for (int p = 0; p < n; p++)
                    {
                        for (int q = 0; q < n; q++) { double s = 0; for (int i = 0; i < m; i++) s += Weight(Zone.F[i]) * j[p][i] * j[q][i]; a[p, q] = s; }
                        a[p, p] = a[p, p] * (1 + damp) + 0.02; double r = 0; for (int i = 0; i < m; i++) r += Weight(Zone.F[i]) * j[p][i] * (goal[i] - c[i]); a[p, n] = r; // the constant keeps weak bands from running off
                    }
                    var d = Solve(a, n); var next = b.Select(x => x.Clone()).ToList(); for (int p = 0; p < n; p++) Set(next[p / 3], p % 3, Get(next[p / 3], p % 3) + Clamp(d[p], p % 3 == 1 ? -3 : -0.5, p % 3 == 1 ? 3 : 0.5));
                    var nc = Curve(next); double v = Cost(nc, goal); if (v < best) { best = v; c = nc; for (int k = 0; k < b.Count; k++) b[k] = next[k]; damp = Math.Max(1e-5, damp / 4); better = true; } else damp *= 6;
                }
                if (!better || was - best < was * 0.001) break;
            }
        }

        static double[] Solve(double[,] a, int n)
        {
            for (int k = 0; k < n; k++)
            {
                int top = k; for (int i = k + 1; i < n; i++) if (Math.Abs(a[i, k]) > Math.Abs(a[top, k])) top = i; if (top != k) for (int j = k; j <= n; j++) { double t = a[k, j]; a[k, j] = a[top, j]; a[top, j] = t; }
                if (Math.Abs(a[k, k]) < 1e-12) continue; for (int i = k + 1; i < n; i++) { double f = a[i, k] / a[k, k]; for (int j = k; j <= n; j++) a[i, j] -= f * a[k, j]; }
            }
            var x = new double[n]; for (int i = n - 1; i >= 0; i--) { double s = a[i, n]; for (int j = i + 1; j < n; j++) s -= a[i, j] * x[j]; x[i] = Math.Abs(a[i, i]) < 1e-12 ? 0 : s / a[i, i]; } return x;
        }

        public static Preset Make(Preset p, Target t, double part, int pad)
        {
            string aim = System.Text.RegularExpressions.Regex.Replace(t.Name, @"\s*\(.*?\)", ""); if (Zone.Own == null && aim.StartsWith("Diffuse")) aim += " " + t.Rig.Split(' ').Last();
            // The part that tells such presets apart comes first, because the list cuts long names off.
            string pre = Zone.Own != null ? Zone.Own.Name : Pads.Prefix[pad], own = p.Name.TrimEnd('*', ' '), rest = own == "" ? "" : Zone.Own == null ? Pads.NameFor(own, pad).Substring(pre.Length) : own.StartsWith(pre, StringComparison.OrdinalIgnoreCase) ? own.Substring(pre.Length) : " " + own, name = pre + " " + aim + (part >= 0.995 ? "" : " " + Math.Round(part * 100) + "%" + rest);
            var q = new Preset { Name = Store.CleanName(name), Bands = Fit(Zone.Own == null ? Goal(p, t, part) : Goal(p, t, part).Select(v => Math.Min(v, Ceiling)).ToArray()) }; q.Pre = 0; q.Pre = q.SafePre(); return q;
        }
    }

    public partial class App
    {
        // The button works like the one for the bounds: once = hear the target, again = exactly the EQ from before. Nothing is saved.
        // Another target or another percentage while it is on is worked out from the EQ from before, never on top of a match.
        Preset beforeMatch, afterMatch; bool matchNext;
        bool Matched { get { return afterMatch != null && cur.Name == afterMatch.Name && cur.SameSound(afterMatch); } }
        void ToggleMatch()
        {
            if (comparing || !Known(phone)) return; if (Matched) { EndMatch(); return; }
            if (target == null) { var m = TargetMenu(); matchNext = true; m.PlacementTarget = F<Button>("MatchNow"); m.Placement = PlacementMode.Bottom; m.Closed += delegate { w.Dispatcher.BeginInvoke((Action)delegate { matchNext = false; }, System.Windows.Threading.DispatcherPriority.Background); }; note = Lang.S("Chọn một target để nghe thử."); UpdateStatus(); m.IsOpen = !test; return; }
            beforeMatch = cur.Clone(); MatchTo(target);
        }
        void MatchTo(Target t)
        {
            double was = t.Off(beforeMatch); var q = Matching.Make(beforeMatch, t, matchPart, Zone.Pad); Edit(delegate { cur.Bands = q.Bands; cur.Pre = q.Pre; graph.Selected = -1; }, true); afterMatch = cur.Clone(); Push();
            note = Lang.S("Đang nghe theo ") + t.Name + (matchPart < 0.995 ? " " + Math.Round(matchPart * 100) + "%" : "") + Lang.S(", lệch từ ") + Num.S(Math.Round(was, 1)) + Lang.S(" còn ") + Num.S(Math.Round(t.Off(cur), 1)) + Lang.S(" dB. Bấm lại để về EQ gốc."); UpdateStatus();
        }
        void EndMatch() { var o = beforeMatch.Clone(); Edit(delegate { cur.Bands = o.Bands; cur.Pre = o.Pre; graph.Selected = -1; }, true); Push(); note = Lang.S("Đã về EQ trước khi khớp."); UpdateStatus(); }
        void TargetPicked(Target was) { bool go = matchNext; matchNext = false; if (target == null) { if (Matched) EndMatch(); } else if (Matched) { if (was != target) MatchTo(target); } else if (go) ToggleMatch(); }

        Popup matchPop; double matchPart = 1;

        void MatchMenu()
        {
            if (target == null || comparing || !Known(phone)) return; var t = target;
            var say = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 12, Margin = new Thickness(0, 8, 0, 10) }; say.SetResourceReference(TextBlock.ForegroundProperty, "Dim");
            var bar = new Slider { Minimum = 10, Maximum = 100, SmallChange = 10, LargeChange = 10, TickFrequency = 10, IsSnapToTickEnabled = true, Value = Math.Round(matchPart * 10) * 10 }; System.Windows.Automation.AutomationProperties.SetName(bar, Lang.S("Khớp bao nhiêu phần trăm"));
            var head = new TextBlock { FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 8), TextWrapping = TextWrapping.Wrap }; if (Matched) { var note2 = new TextBlock { Text = Lang.S("Kéo là nghe liền."), FontSize = 12 }; note2.SetResourceReference(TextBlock.ForegroundProperty, "Accent"); say.Tag = note2; } string own = cur.Name == "" ? Lang.S("EQ đang chỉnh") : cur.Name;
            Action show = () => { int v = (int)Math.Round(bar.Value); matchPart = v / 100.0; head.Text = Lang.S("Khớp ") + v + Lang.S("% theo ") + t.Name; say.Text = (v == 100 ? Lang.S("Theo hẳn target.") : Lang.S("Giữ ") + (100 - v) + Lang.S("% chất của ") + own + ".") + Lang.S(" Từ 4 kHz trở lên khớp nhẹ dần, trên 12,5 kHz giữ như EQ đang chỉnh."); };
            bar.ValueChanged += delegate { show(); if (Matched) MatchTo(t); }; show(); var go = new Button { Content = Lang.S("Tạo preset mới"), Style = (Style)w.FindResource("Primary") }; go.Click += delegate { matchPop.IsOpen = false; MakeMatch(t, matchPart); };
            var p = new StackPanel { Width = 270 }; p.Children.Add(head); p.Children.Add(bar); if (say.Tag != null) p.Children.Add((UIElement)say.Tag); p.Children.Add(say); p.Children.Add(go);
            var box = new Border { Background = Skin.Brush("Sheet"), BorderBrush = Skin.Brush("SheetEdge"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Padding = new Thickness(16, 14, 16, 16), Child = p }; TextBlock.SetForeground(box, w.Foreground); box.Resources.MergedDictionaries.Add(w.Resources);
            matchPop = new Popup { PlacementTarget = F<Button>("Match"), Placement = PlacementMode.Top, VerticalOffset = -6, StaysOpen = false, AllowsTransparency = true, Child = box }; matchPop.IsOpen = true;
        }

        // A new preset next to the others; what is playing stays as it is.
        void MakeMatch(Target t, double part)
        {
            var from = Matched ? beforeMatch : cur; var q = Matching.Make(from, t, part, Zone.Pad); double was = t.Off(from), now = t.Off(q);
            if (AddPreset(q, Zone.Own != null ? Zone.Own.Name : phone == "Cosmo" || phone == "Para" ? phone : null)) { note = Lang.S("Đã tạo \"") + q.Name + Lang.S("\", lệch target từ ") + Num.S(Math.Round(was, 1)) + Lang.S(" còn ") + Num.S(Math.Round(now, 1)) + " dB."; UpdateStatus(); }
        }
    }
}
