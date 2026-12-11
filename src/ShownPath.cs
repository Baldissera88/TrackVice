namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text;

    // The local paths TrackVice shows on screen: its own exe, %LOCALAPPDATA%\TrackVice, logs, downloads, temp folders.
    // In the demos and for screenshots (--demo, --shot), they become Windows paths of a made-up user, so that pictures for the
    // documentation never show the real folder they were taken in (a Linux path under Mono, or a real user name on
    // Windows). Every other run shows the real path unchanged. Only for text on screen: files are always read from the real path.
    public static class ShownPath
    {
        public static bool Pretend;
        // The exe this run is, set at start. Program.cs is not part of the tests, so it is given here.
        public static string Self;

        public const string User = @"C:\Users\ada";
        public const string Exe = @"C:\Program Files\TrackVice\TrackVice.exe";
        public const string ExeFolder = @"C:\Program Files\TrackVice";

        // A path as it is shown: the real one, or in the demos its made-up Windows form.
        public static string Of(string path)
        {
            return Pretend ? Map(path, Roots()) : path;
        }

        // A text with paths in it, such as "Kept in <path>.", with each path as Of shows it.
        public static string InText(string text)
        {
            return Pretend ? MapText(text, Roots()) : text;
        }

        // The real folders and what is shown for them, longest first so the most exact one wins.
        public static List<KeyValuePair<string, string>> Roots()
        {
            List<KeyValuePair<string, string>> l = new List<KeyValuePair<string, string>>();
            string self = Self;
            if (!string.IsNullOrEmpty(self))
            {
                Add(l, self, Exe);
                string dir = null;
                try { dir = Path.GetDirectoryName(self); } catch (Exception) { }
                Add(l, dir, ExeFolder);
            }
            Add(l, Folder(Environment.SpecialFolder.LocalApplicationData), User + @"\AppData\Local");
            Add(l, Folder(Environment.SpecialFolder.ApplicationData), User + @"\AppData\Roaming");
            Add(l, Folder(Environment.SpecialFolder.MyDocuments), User + @"\Documents");
            Add(l, Folder(Environment.SpecialFolder.Desktop), User + @"\Desktop");
            Add(l, Folder(Environment.SpecialFolder.CommonApplicationData), @"C:\ProgramData");
            Add(l, Folder(Environment.SpecialFolder.System), @"C:\Windows\System32");
            Add(l, Folder(Environment.SpecialFolder.Windows), @"C:\Windows");
            Add(l, Folder(Environment.SpecialFolder.ProgramFiles), @"C:\Program Files");
            string temp = null;
            try { temp = Path.GetTempPath(); } catch (Exception) { }
            Add(l, temp, User + @"\AppData\Local\Temp");
            Add(l, Folder(Environment.SpecialFolder.UserProfile), User);
            l.Sort(delegate (KeyValuePair<string, string> a, KeyValuePair<string, string> b) { return b.Key.Length.CompareTo(a.Key.Length); });
            return l;
        }

        static string Folder(Environment.SpecialFolder f)
        {
            try { return Environment.GetFolderPath(f); } catch (Exception) { return null; }
        }

        static void Add(List<KeyValuePair<string, string>> l, string real, string shown)
        {
            if (string.IsNullOrEmpty(real)) return;
            real = real.TrimEnd('/', '\\');
            // "/" or "C:" alone would match everything.
            if (real.Length < 3) return;
            foreach (KeyValuePair<string, string> p in l) if (string.Equals(p.Key, real, StringComparison.OrdinalIgnoreCase)) return;
            l.Add(new KeyValuePair<string, string>(real, shown));
        }

        // One path: the longest real folder it starts with is replaced, and the rest gets backslashes. A Linux path under
        // none of them keeps only its file name, in Documents. Anything else, such as a UNC path or a link, is kept.
        public static string Map(string path, List<KeyValuePair<string, string>> roots)
        {
            if (string.IsNullOrEmpty(path)) return path;
            foreach (KeyValuePair<string, string> r in roots)
            {
                if (!path.StartsWith(r.Key, StringComparison.OrdinalIgnoreCase)) continue;
                if (path.Length == r.Key.Length) return r.Value;
                char c = path[r.Key.Length];
                if (c != '/' && c != '\\') continue;
                return r.Value + path.Substring(r.Key.Length).Replace('/', '\\');
            }
            if (path.StartsWith("/") && !path.StartsWith("//"))
            {
                string name = path.TrimEnd('/');
                name = name.Substring(name.LastIndexOf('/') + 1);
                return User + @"\Documents" + (name.Length > 0 ? @"\" + name : "");
            }
            return path;
        }

        // Every path in a text that starts with one of the real folders, up to the next space, quote or end; a full stop,
        // comma or bracket at its end stays text.
        public static string MapText(string text, List<KeyValuePair<string, string>> roots)
        {
            if (string.IsNullOrEmpty(text)) return text;
            StringBuilder b = new StringBuilder();
            int i = 0;
            while (i < text.Length)
            {
                int end = -1;
                if (i == 0 || IsGap(text[i - 1]))
                {
                    foreach (KeyValuePair<string, string> r in roots)
                    {
                        if (string.Compare(text, i, r.Key, 0, r.Key.Length, StringComparison.OrdinalIgnoreCase) != 0) continue;
                        int after = i + r.Key.Length;
                        if (after < text.Length && text[after] != '/' && text[after] != '\\' && !IsGap(text[after]) && !IsTrail(text[after])) continue;
                        end = after;
                        while (end < text.Length && !IsGap(text[end])) end++;
                        while (end > after && IsTrail(text[end - 1])) end--;
                        break;
                    }
                }
                if (end < 0) { b.Append(text[i]); i++; continue; }
                b.Append(Map(text.Substring(i, end - i), roots));
                i = end;
            }
            return b.ToString();
        }

        static bool IsGap(char c)
        {
            return char.IsWhiteSpace(c) || c == '"' || c == '\'' || c == '(' || c == '<';
        }

        static bool IsTrail(char c)
        {
            return c == '.' || c == ',' || c == ')' || c == ';' || c == ':' || c == '>';
        }
    }
}
