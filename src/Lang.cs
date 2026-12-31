// Vietnamese is written in the source; English is looked up in en.txt. The language is settled once, when the app starts.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;

namespace EqGon
{
    public static class Lang
    {
        public static readonly bool En; static readonly Dictionary<string, string> words = new Dictionary<string, string>();

        static Lang()
        {
            string pick = Environment.GetEnvironmentVariable("OVERTONE_LANG"); // for the tests
            if (string.IsNullOrEmpty(pick)) try
            {
                string f = Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location), "Data", "state.txt");
                if (File.Exists(f)) { var m = Regex.Match(File.ReadAllText(f), @"^lang=(\w+)", RegexOptions.Multiline); pick = m.Success ? m.Groups[1].Value : "vi"; } // used before there was a choice
                else pick = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
            }
            catch (IOException) { } catch (UnauthorizedAccessException) { }
            En = !string.IsNullOrEmpty(pick) && pick != "vi"; if (!En) return;
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("en.txt"))
            {
                if (s == null) return; string l; var r = new StreamReader(s, Encoding.UTF8);
                while ((l = r.ReadLine()) != null)
                {
                    int i = l.IndexOf('\t'); if (i <= 0 || l[0] == '#') continue; string k = Plain(l.Substring(0, i)), v = Plain(l.Substring(i + 1)).TrimEnd(' ');
                    words[k] = v + k.Substring(k.TrimEnd(' ').Length); // a space at the end follows the Vietnamese one
                }
            }
        }
        static string Plain(string s) { return s.Replace("\\n", "\n").Replace("\\\"", "\""); }

        public static string S(string vi) { string v; return En && words.TryGetValue(vi, out v) ? v : vi; }

        // The window file, before it is read.
        public static string Window(string xaml)
        {
            if (!En) return xaml; return Regex.Replace(xaml, @"\b(Content|Text|ToolTip|AutomationProperties\.Name)=""([^""{]+)""", m =>
            {
                string k = System.Net.WebUtility.HtmlDecode(m.Groups[2].Value), v; if (!words.TryGetValue("xaml|" + k, out v) && !words.TryGetValue(k, out v)) return m.Value;
                return m.Groups[1].Value + "=\"" + v.Replace("&", "&amp;").Replace("<", "&lt;").Replace("\"", "&quot;").Replace("\n", "&#10;") + "\"";
            });
        }
    }
}
