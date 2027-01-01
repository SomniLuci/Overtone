// Finding one's way in the library: artists and albums in a row lead to their pages, and one button puts a page in another order.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

namespace EqGon
{
    // Made anew whenever a row comes into view.
    static class Links
    {
        static readonly Regex Between = new Regex(@"(\s*[,;]\s*|\s+(?:feat|ft)\.?\s+)", RegexOptions.IgnoreCase);
        public static IEnumerable<string> Names(string artist) { return Between.Split(artist).Where((s, i) => i % 2 == 0 && s.Trim() != "").Select(s => s.Trim()); }
        public static TextBlock Who(Line l)
        {
            var b = new TextBlock { FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis }; b.SetResourceReference(TextBlock.ForegroundProperty, "Soft"); if (!l.Linked || l.T.Artist == "") { b.Text = l.Sub; return b; }
            var p = Between.Split(l.T.Artist); for (int i = 0; i < p.Length; i++) if (i % 2 == 1 || p[i].Trim() == "") b.Inlines.Add(p[i]); else b.Inlines.Add(To(p[i], "artist:" + p[i].Trim()));
            if (l.Sub.Length > l.T.Artist.Length) b.Inlines.Add(l.Sub.Substring(l.T.Artist.Length)); return b; // (2 copies)
        }
        public static TextBlock Where(Line l) { var b = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis }; b.SetResourceReference(TextBlock.ForegroundProperty, "Soft"); if (l.Linked && !string.IsNullOrEmpty(l.Album)) b.Inlines.Add(To(l.Album, "album")); else b.Text = l.Album; return b; }
        static Hyperlink To(string text, string go)
        {
            var h = new Hyperlink(new Run(text)) { Tag = go, TextDecorations = null, Focusable = false, Cursor = Cursors.Hand };
            h.SetResourceReference(TextElement.ForegroundProperty, "Soft"); h.MouseEnter += delegate { h.SetResourceReference(TextElement.ForegroundProperty, "Ink"); h.TextDecorations = TextDecorations.Underline; }; h.MouseLeave += delegate { h.SetResourceReference(TextElement.ForegroundProperty, "Soft"); h.TextDecorations = null; }; return h;
        }
    }

    partial class App
    {
        void RowLink(object o, RoutedEventArgs e)
        {
            var h = e.OriginalSource as Hyperlink; var l = h == null ? null : Under<Line>(h); if (l == null || l.T == null) return; e.Handled = true; string go = (string)h.Tag == "album" ? "album:" + AlbumKey(l.T) : (string)h.Tag; if (go != view) Go(go);
        }
        // An artist's page also holds the songs sung together with others.
        static bool IsBy(Track t, string who) { var same = StringComparer.CurrentCultureIgnoreCase; return same.Equals(ArtistOf(t), who) || (t.Artist.IndexOf(who, StringComparison.CurrentCultureIgnoreCase) >= 0 && Links.Names(t.Artist).Contains(who, same)); }

        // ---------- orders: one button for all pages, each page remembers its own ----------
        readonly Dictionary<string, string> sorts = new Dictionary<string, string>();
        static string SortKind(string v) { int i = v.IndexOf(':'); string k = i < 0 ? v : v.Substring(0, i); return new[] { "queue", "folders", "folder", "moods", "same", "album", "gone", "dupes" }.Contains(k) ? null : k; }
        static string[] Orders(string kind) // "-": from the top down. "": the order the page has by itself. The first one is where a page starts.
        {
            return kind == "albums" ? new[] { "name", "-name", "artist", "-artist", "-year", "year", "-added", "-count" } : kind == "artists" ? new[] { "name", "-name", "-count", "-added" } : kind == "artist" ? new[] { "year", "-year", "name", "-name", "-added" } : new[] { "", "name", "-name", "artist", "-artist", "-added", "-year", "year", "-plays" };
        }
        static string OrderName(string o, string kind)
        {
            switch (o)
            {
                case "name": return Lang.S("Tên A → Z"); case "-name": return Lang.S("Tên Z → A"); case "artist": return Lang.S("Ca sĩ A → Z"); case "-artist": return Lang.S("Ca sĩ Z → A"); case "-year": return Lang.S("Năm, mới trước"); case "year": return Lang.S("Năm, cũ trước");
                case "-added": return Lang.S("Mới thêm trước"); case "-count": return Lang.S("Nhiều bài trước"); case "-plays": return Lang.S("Nghe nhiều trước"); case "album": case "-album": return "Album"; case "kind": case "-kind": return Lang.S("Định dạng"); case "time": case "-time": return Lang.S("Dài");
                default: return kind == "fresh" ? Lang.S("Mới thêm trước") : kind == "often" ? Lang.S("Nghe nhiều trước") : kind == "list" ? Lang.S("Thứ tự playlist") : Lang.S("Theo ca sĩ, album");
            }
        }
        string OrderNow { get { string k = SortKind(view); return sortBy == "" && k != null ? Orders(k)[0] : (sortDown ? "-" : "") + sortBy; } }
        void SetSort(string o) { sortDown = o.StartsWith("-"); sortBy = o.TrimStart('-'); }
        void TakeSort(string v) { string s, k = SortKind(v); SetSort(k != null && sorts.TryGetValue(k, out s) ? s : ""); }
        void KeepSort() { string k = SortKind(view); if (k == null || k == "list") return; if (sortBy == "") sorts.Remove(k); else sorts[k] = (sortDown ? "-" : "") + sortBy; KeepMusic(); } // a playlist goes back to its own order, which can be changed by hand
        ContextMenu SortMenu()
        {
            string k = SortKind(view); var m = MenuAt(F<Button>("SongSort"), PlacementMode.Bottom); if (k == null) return m; var all = Orders(k); var names = all.Select(o => OrderName(o, k)).ToList();
            for (int i = 0; i < all.Length; i++) { string o = all[i]; if (names.IndexOf(names[i]) < i) continue; Add(m, names[i], delegate { SetSort(o == all[0] ? "" : o); KeepSort(); Fill(0); }, o == OrderNow); } if (!test) m.IsOpen = true; return m;
        }
        // An arrow beside lines that get shorter or longer; in the accent colour when the page is not in its usual order.
        void ShowSort(bool any)
        {
            string k = SortKind(view); var b = F<Button>("SongSort"); b.Visibility = any && k != null ? Visibility.Visible : Visibility.Collapsed; if (k == null) return; b.ToolTip = Lang.S("Sắp xếp: ") + OrderName(OrderNow, k);
            F<System.Windows.Shapes.Path>("SortMark").Data = Geometry.Parse(OrderNow.StartsWith("-") ? "M4,13 L4,1 M1,4 L4,1 L7,4 M10.5,1.5 L13,1.5 M10.5,7 L15,7 M10.5,12.5 L17,12.5" : "M4,1 L4,13 M1,10 L4,13 L7,10 M10.5,1.5 L17,1.5 M10.5,7 L15,7 M10.5,12.5 L13,12.5"); if (sortBy != "") b.SetResourceReference(Control.ForegroundProperty, "Accent"); else b.ClearValue(Control.ForegroundProperty);
        }

        double Worth(Track t) { int n; if (sortBy == "added") return t.Added; if (sortBy == "year") return int.TryParse(t.Year, out n) ? n : 0; return lib.Plays.TryGetValue(t.Id, out n) ? n : 0; }
        List<Track> ByWorth(List<Track> l) { Func<Track, double> n = Worth; return (sortDown ? l.OrderByDescending(n) : l.OrderBy(t => { double v = n(t); return v == 0 ? double.MaxValue : v; })).ToList(); } // what has no year comes last either way
        List<Line> SortPlaces(List<Line> l, string first) // albums and artists
        {
            string by = sortBy == "" ? first : sortBy; var c = StringComparer.CurrentCultureIgnoreCase; if (by == "name" || by == "artist") { Func<Line, string> s = x => by == "name" ? x.Name : x.T == null ? "" : ArtistOf(x.T); return (sortDown ? l.OrderByDescending(s, c) : l.OrderBy(s, c)).ThenBy(x => x.Name, c).ToList(); }
            int y; Func<Line, double> n = x => by == "count" ? x.Songs.Count : by == "added" ? x.Songs.Max(t => t.Added) : x.Songs.Max(t => int.TryParse(t.Year, out y) ? y : 0); return (sortDown ? l.OrderByDescending(n) : l.OrderBy(x => { double v = n(x); return v == 0 ? double.MaxValue : v; })).ThenBy(x => x.Name, c).ToList();
        }
    }
}
