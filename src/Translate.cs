// A small English line under each line of Japanese, Korean or Chinese lyrics. It comes from Google Translate, which gets those lines and
// nothing else, and only while the user has the button on. The translation is kept in memory until the app closes, never on disk.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;

namespace EqGon
{
    public static class Translate
    {
        static readonly Regex Signs = new Regex(@"[\u3040-\u30FF\u3400-\u9FFF\uF900-\uFAFF\uAC00-\uD7AF\u1100-\u11FF]");
        public static bool Foreign(string s) { return Signs.IsMatch(s ?? ""); }

        // The lines worth sending, each once, in groups of a size the service takes.
        public static List<List<string>> Groups(IEnumerable<string> lines, int most = 1800)
        {
            var all = new List<List<string>>(); int n = 0;
            foreach (var s in lines.Where(Foreign).Select(x => x.Trim()).Distinct()) { if (all.Count == 0 || n + s.Length > most) { all.Add(new List<string>()); n = 0; } all[all.Count - 1].Add(s); n += s.Length + 1; }
            return all;
        }

        // The answer comes in pieces; put together it has as many lines as the question. If not, lines could land under the wrong words, so it is not used.
        public static bool Read(string json, List<string> asked, Dictionary<string, string> into)
        {
            var parts = Covers.At(Covers.Parse(json), 0) as object[]; if (parts == null) return false; var got = string.Concat(parts.Select(x => Covers.Str(x, 0))).TrimEnd('\n').Split('\n'); if (got.Length != asked.Count) return false;
            for (int i = 0; i < got.Length; i++) { string s = got[i].Trim(); if (s != "" && !Foreign(s) && !string.Equals(s, asked[i], StringComparison.OrdinalIgnoreCase)) into[asked[i]] = s; }
            return true;
        }

        // Runs on a background thread. null = nothing came back.
        public static Dictionary<string, string> Find(IEnumerable<string> lines)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; var d = new Dictionary<string, string>();
            foreach (var g in Groups(lines)) Read(Encoding.UTF8.GetString(Covers.Get("https://translate.googleapis.com/translate_a/single?client=gtx&sl=auto&tl=en&dt=t", 4000000, "q=" + string.Concat(g.Select((s, i) => (i > 0 ? "%0A" : "") + Uri.EscapeDataString(s))), "application/x-www-form-urlencoded;charset=UTF-8")), g, d);
            return d.Count > 0 ? d : null;
        }
    }

    public partial class App
    {
        bool trans; string transBad, transAsked; readonly Dictionary<string, Dictionary<string, string>> transOf = new Dictionary<string, Dictionary<string, string>>(); // trans: the user turned it on. transBad: the song it did not work for

        void SetTrans(bool on) { trans = on; transBad = null; SaveState(); ShowWords(); }

        void NameTrans(bool words)
        {
            var b = F<Button>("GazeTrans"); bool on = words && this.words.Any(x => Translate.Foreign(x.Text)); b.Visibility = on ? Visibility.Visible : Visibility.Collapsed; if (!on) return;
            b.Content = !trans ? Lang.S("Dịch: tắt") : transOf.ContainsKey(songNow) ? Lang.S("Dịch: bật") : transBad == songNow ? Lang.S("Dịch: lỗi, thử lại") : Lang.S("Dịch: đang dịch");
        }

        void NeedTrans()
        {
            if (!trans || !lyric || !gaze || gazeList || words == null || songNow == null || wordsFor != songNow || !words.Any(x => Translate.Foreign(x.Text))) return; Dictionary<string, string> have; if (transOf.TryGetValue(songNow, out have)) { PutTrans(have); return; }
            NameWords(); if (test || transBad == songNow || transAsked == songNow) return; string song = transAsked = songNow; var lines = words.Select(x => x.Text).ToList();
            ThreadPool.QueueUserWorkItem(delegate
            {
                Dictionary<string, string> d = null; try { d = Translate.Find(lines); } catch (WebException) { } catch (IOException) { } catch (ArgumentException) { } catch (InvalidOperationException) { }
                w.Dispatcher.BeginInvoke((Action)delegate { TransAre(song, d); });
            });
        }

        void TransAre(string song, Dictionary<string, string> d)
        {
            if (transAsked == song) transAsked = null; if (d != null) { if (transOf.Count >= 50) transOf.Clear(); transOf[song] = d; if (transBad == song) transBad = null; } else if (song == songNow) transBad = song;
            if (song == songNow && trans) { if (d != null) NeedTrans(); NameWords(); }
        }

        // Each line stays one block, so the glow and the click on it cover both languages.
        void PutTrans(Dictionary<string, string> d)
        {
            var list = F<StackPanel>("WordList"); if (list.Children.Count != words.Count) return; bool any = false;
            for (int i = 0; i < words.Count; i++)
            {
                string s; var t = (TextBlock)list.Children[i]; if (t.Tag != null || !d.TryGetValue(words[i].Text.Trim(), out s)) continue;
                t.Tag = s; t.Inlines.Add(new LineBreak()); t.Inlines.Add(new Run(s) { FontSize = 18, FontWeight = FontWeights.Normal }); any = true;
            }
            if (any) LayWords();
        }
    }
}