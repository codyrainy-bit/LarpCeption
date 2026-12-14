using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace LarpLauncher
{
    public class IniEntry
    {
        public int Line;
        public string Section, Key, Value, Label, Desc;
        public List<string> Options; // null = free text
    }

    // Byte-preserving settings.ini editor: only the value part of a "key = value" line is ever rewritten.
    public class IniFile
    {
        public string Path;
        public List<string> Lines = new List<string>(); // each keeps its own line terminator
        public List<IniEntry> Entries = new List<IniEntry>();
        public static bool BackedUp; // per session
        public bool Bom; // UTF-8 byte order mark, kept on write

        static readonly Regex KeyRx = new Regex(@"^\s*([A-Za-z0-9_.\-]+)\s*=\s*(.*?)\s*$", RegexOptions.Compiled);
        static readonly Regex ValLineRx = new Regex(@"^(\s*[^=]*=\s*)(.*?)(\s*)$", RegexOptions.Compiled | RegexOptions.Singleline);
        static readonly Regex RangeRx = new Regex(@"^(-?\d+) to (-?\d+)$", RegexOptions.Compiled);

        // Latin1 maps bytes 1:1 to chars so the file round-trips exactly whatever its encoding.
        static string Display(string latin1) { return Encoding.UTF8.GetString(Encoding.Latin1.GetBytes(latin1)); }

        public static IniFile Load(string path)
        {
            var f = new IniFile { Path = path };
            string text = Encoding.Latin1.GetString(File.ReadAllBytes(path));
            if (text.StartsWith("\u00EF\u00BB\u00BF")) { f.Bom = true; text = text.Substring(3); }
            foreach (var l in Regex.Split(text, "(?<=\n)")) if (l.Length > 0) f.Lines.Add(l);
            f.Parse();
            return f;
        }

        void Parse()
        {
            string section = "";
            var block = new List<string>();
            for (int i = 0; i < Lines.Count; i++)
            {
                string t = Lines[i].TrimEnd('\r', '\n');
                string s = t.Trim();
                if (s.StartsWith(";")) { block.Add(Display(s.Substring(1).Trim())); continue; }
                if (s.Length == 0) { block.Clear(); continue; }
                if (s.StartsWith("[") && s.EndsWith("]")) { section = s.Substring(1, s.Length - 2); block.Clear(); continue; }
                var m = KeyRx.Match(t);
                if (m.Success)
                {
                    var e = new IniEntry { Line = i, Section = section, Key = m.Groups[1].Value, Value = m.Groups[2].Value };
                    string desc = string.Join(" ", block.Where(b => !b.StartsWith("Values:")));
                    int dot = desc.IndexOf(". ");
                    e.Label = dot > 0 ? desc.Substring(0, dot) : desc.TrimEnd('.');
                    if (e.Label.Length == 0) e.Label = e.Key;
                    e.Desc = dot > 0 ? desc.Substring(dot + 2) : desc;
                    var vl = block.FirstOrDefault(b => b.StartsWith("Values:"));
                    e.Options = vl == null ? null : ParseValues(vl.Substring(7));
                    if (e.Desc.Length == 0) e.Desc = e.Label;
                    Entries.Add(e);
                }
                block.Clear();
            }
        }

        static List<string> ParseValues(string v)
        {
            int cut = v.IndexOf(". Takes");
            if (cut < 0) cut = v.IndexOf(". ");
            if (cut >= 0) v = v.Substring(0, cut);
            v = v.Trim().TrimEnd('.');
            var res = new List<string>();
            foreach (var raw in v.Split(','))
            {
                string tok = Regex.Replace(raw, @"\s*\(.*?\)", "").Trim();
                if (tok.Length == 0 || tok.Length > 24 || tok.Split(' ').Length > 3) return null;
                if (tok.IndexOf("path", StringComparison.OrdinalIgnoreCase) >= 0 || tok.IndexOf("folder", StringComparison.OrdinalIgnoreCase) >= 0) return null;
                var r = RangeRx.Match(tok);
                if (r.Success)
                {
                    int a = int.Parse(r.Groups[1].Value), b = int.Parse(r.Groups[2].Value);
                    if (b < a || b - a > 200) return null;
                    for (int n = a; n <= b; n++) res.Add(n.ToString());
                }
                else res.Add(tok);
            }
            res = res.Distinct().ToList();
            return res.Count >= 2 ? res : null;
        }

        public IniEntry Get(string key, string section = null) { return Entries.FirstOrDefault(e => e.Key == key && (section == null || e.Section == section)); }

        // Returns true if the file text changed.
        public bool Set(string key, string value, string section = null)
        {
            var e = Get(key, section);
            value = Encoding.Latin1.GetString(Encoding.UTF8.GetBytes(value)); // non-ASCII text is written as UTF-8 bytes
            if (e == null || e.Value == value) return false;
            var m = ValLineRx.Match(Lines[e.Line]);
            if (!m.Success) return false;
            Lines[e.Line] = m.Groups[1].Value + value + m.Groups[3].Value;
            e.Value = value;
            return true;
        }

        public string Text() { return (Bom ? "\u00EF\u00BB\u00BF" : "") + string.Concat(Lines); }

        // Atomic save. backupDir receives auto-before-launcher-<ts>.ini once per session.
        public void Save(string backupDir)
        {
            if (!BackedUp)
            {
                Directory.CreateDirectory(backupDir);
                File.Copy(Path, System.IO.Path.Combine(backupDir, "auto-before-launcher-" + Ops.Stamp() + ".ini"), false);
                BackedUp = true;
            }
            string tmp = Path + ".launcher-tmp";
            File.WriteAllBytes(tmp, Encoding.Latin1.GetBytes(Text()));
            File.Replace(tmp, Path, null);
        }
    }
}
