namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Text;
    using System.Text.RegularExpressions;

    // Every text of a live summary goes through here before it leaves the device: secrets masked, control, bidi and
    // invisible characters removed, e-mail addresses and links replaced, values of the session that must never be shared
    // removed, and the text cut to its cap. The page cleans and cuts the same way again.
    public static class LiveViewText
    {
        public const string Cut = "…";
        public const string Mail = "…@…";
        static readonly TimeSpan Limit = TimeSpan.FromSeconds(1);
        static readonly Regex RxMail = new Regex(@"[^\s@<>()\[\]""',;:]{1,256}@[^\s@<>()\[\]""',;:]{1,256}", RegexOptions.Compiled, Limit);
        static readonly Regex RxUrl = new Regex(@"\b[a-z][a-z0-9+.\-]{1,15}://[^\s""'<>]{1,4096}", RegexOptions.Compiled | RegexOptions.IgnoreCase, Limit);
        // Paths, also with spaces: every folder up to the last backslash, then the last name without spaces. A UNC path,
        // and a path that starts with an environment variable, the same.
        static readonly Regex RxPath = new Regex(@"(?:(?<![\w])[A-Za-z]:\\|\\\\|%[A-Za-z_]{2,40}%\\|~/|/(?:home|Users)/)(?:[^\\/""'<>|\r\n]{0,260}[\\/])*[^\s\\/""'<>|]{0,260}", RegexOptions.Compiled, Limit);
        // Phone numbers: a + and digits, or three or four groups of digits split by spaces.
        static readonly Regex RxPhone = new Regex(@"(?<![\w.+])(?:\+\d[\d \-()]{6,18}\d|\d{2,4}(?: \d{2,4}){2,3})(?![\w.])", RegexOptions.Compiled, Limit);
        static readonly Regex RxGuid = new Regex(@"\{?\b[0-9A-Fa-f]{8}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{12}\b\}?", RegexOptions.Compiled, Limit);
        static readonly Regex RxIp = new Regex(@"(?<![\d.])(?:\d{1,3}\.){3}\d{1,3}(?![\d.])|\b(?:[0-9A-Fa-f]{1,4}:){4,7}[0-9A-Fa-f]{1,4}\b", RegexOptions.Compiled, Limit);
        static readonly Regex RxMac = new Regex(@"\b(?:[0-9A-Fa-f]{2}[:-]){5}[0-9A-Fa-f]{2}\b", RegexOptions.Compiled, Limit);
        static readonly Regex RxSpace = new Regex(@"\s{2,}", RegexOptions.Compiled, Limit);

        // The characters the list and the page never show: C0 and C1 control, line and paragraph separators,
        // zero-width, bidi embedding and isolate, and the byte order mark.
        public static bool Odd(char c)
        {
            return c < ' ' || (c >= '\u007F' && c < '\u00A0') || c == '\u2028' || c == '\u2029' || (c >= '\u200B' && c <= '\u200F')
                || (c >= '\u202A' && c <= '\u202E') || (c >= '\u2066' && c <= '\u2069') || c == '\uFEFF';
        }

        // The text for a summary field: null stays null, an empty result is null when nullable.
        public static string Clean(string s, int cap)
        {
            return Clean(s, cap, null, false);
        }

        // redact: values of this session that never leave the device (the user's UPN, the serial number, the tenant).
        // free: a sentence such as a finding, where paths, GUIDs and network addresses are removed too.
        public static string Clean(string s, int cap, IList<string> redact, bool free)
        {
            if (s == null) return null;
            string t = s.Length > 16384 ? s.Substring(0, 16384) : s;
            try { t = Secrets.Mask(t) ?? ""; }
            catch (Exception) { t = ""; }
            t = Chars(t);
            t = Safe(RxUrl, t, Cut);
            t = Safe(RxMail, t, Mail);
            t = Safe(RxPath, t, Cut);
            t = Safe(RxPhone, t, Cut);
            if (redact != null)
                foreach (string r in redact)
                {
                    if (string.IsNullOrEmpty(r) || r.Length < 2) continue;
                    // A short value only as a word of its own, so "Al" does not take letters out of "Apple".
                    t = r.Length < 6 ? Word(t, r, Cut) : Replace(t, r, Cut);
                }
            if (free)
            {
                t = Safe(RxGuid, t, Cut);
                t = Safe(RxMac, t, Cut);
                t = Safe(RxIp, t, Cut);
            }
            t = Safe(RxSpace, t, " ").Trim();
            return Cap(t, cap);
        }

        static string Safe(Regex rx, string s, string with)
        {
            try { return rx.Replace(s, with); }
            // A text shaped to be slow is not shared at all.
            catch (RegexMatchTimeoutException) { return ""; }
        }

        static string Replace(string s, string what, string with)
        {
            StringBuilder b = new StringBuilder(s.Length);
            int from = 0;
            while (true)
            {
                int i = s.IndexOf(what, from, StringComparison.OrdinalIgnoreCase);
                if (i < 0) break;
                b.Append(s, from, i - from).Append(with);
                from = i + what.Length;
            }
            return b.Append(s, from, s.Length - from).ToString();
        }

        static string Word(string s, string what, string with)
        {
            try { return Regex.Replace(s, @"(?<![\p{L}\p{N}])" + Regex.Escape(what) + @"(?![\p{L}\p{N}])", with.Replace("$", "$$"), RegexOptions.IgnoreCase, Limit); }
            catch (RegexMatchTimeoutException) { return ""; }
        }

        // Odd characters become a space; a half of a surrogate pair is left out, so the JSON is always valid UTF-8.
        public static string Chars(string s)
        {
            StringBuilder b = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (char.IsHighSurrogate(c))
                {
                    if (i + 1 < s.Length && char.IsLowSurrogate(s[i + 1])) { b.Append(c).Append(s[i + 1]); i++; }
                    continue;
                }
                if (char.IsLowSurrogate(c)) continue;
                b.Append(Odd(c) ? ' ' : c);
            }
            return b.ToString();
        }

        // At most cap code units; a cut text ends with … which counts in the cap. A surrogate pair is never split.
        public static string Cap(string s, int cap)
        {
            if (s == null) return null;
            if (cap <= 0) return "";
            if (s.Length <= cap) return s;
            int n = cap - 1;
            if (n > 0 && char.IsHighSurrogate(s[n - 1])) n--;
            return s.Substring(0, n).TrimEnd() + Cut;
        }

        // ---- metadata ----

        // A metadata value as Azure keeps it: URL-escaped UTF-8.
        public static string Escape(string v)
        {
            return Uri.EscapeDataString(v ?? "");
        }

        // The escaped size of all metadata, names included, as the request headers carry it.
        public static int MetaSize(IDictionary<string, string> m)
        {
            int n = 0;
            foreach (KeyValuePair<string, string> kv in m) n += kv.Key.Length + Escape(kv.Value).Length;
            return n;
        }
    }

    // A small JSON writer for the summary: keys in a fixed order, every string escaped so it is plain text in any reader.
    // <, > and & are written as \u escapes, so the JSON can never be read as markup.
    public sealed class LiveJson
    {
        readonly StringBuilder b = new StringBuilder(4096);
        readonly Stack<bool> first = new Stack<bool>();
        bool pendingKey;
        // Plain: only what JSON needs escaped, for the fragment of a link, whose bytes the page and the tests compare.
        readonly bool plain;

        public LiveJson() { }

        public LiveJson(bool plain)
        {
            this.plain = plain;
        }

        public static string Str(string s)
        {
            StringBuilder b = new StringBuilder(s.Length + 2);
            AppendStr(b, s, false);
            return b.ToString();
        }

        void AppendStr(StringBuilder sb, string s)
        {
            AppendStr(sb, s, plain);
        }

        static void AppendStr(StringBuilder b, string s, bool plain)
        {
            b.Append('"');
            foreach (char c in s)
            {
                switch (c)
                {
                    case '"': b.Append("\\\""); break;
                    case '\\': b.Append("\\\\"); break;
                    case '\n': b.Append("\\n"); break;
                    case '\r': b.Append("\\r"); break;
                    case '\t': b.Append("\\t"); break;
                    default:
                        if (c < ' ' || (!plain && (c == '<' || c == '>' || c == '&')) || c == '\u2028' || c == '\u2029' || (c >= '\u007F' && c < '\u00A0'))
                            b.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        else b.Append(c);
                        break;
                }
            }
            b.Append('"');
        }

        void Sep()
        {
            if (pendingKey) { pendingKey = false; return; }
            if (first.Count == 0) return;
            if (first.Peek()) { first.Pop(); first.Push(false); }
            else b.Append(',');
        }

        public LiveJson Open() { Sep(); b.Append('{'); first.Push(true); return this; }
        public LiveJson Close() { first.Pop(); b.Append('}'); return this; }
        public LiveJson OpenList() { Sep(); b.Append('['); first.Push(true); return this; }
        public LiveJson CloseList() { first.Pop(); b.Append(']'); return this; }

        public LiveJson Key(string k)
        {
            Sep();
            AppendStr(b, k);
            b.Append(':');
            pendingKey = true;
            return this;
        }

        public LiveJson Value(string s)
        {
            Sep();
            if (s == null) b.Append("null");
            else AppendStr(b, s);
            return this;
        }

        public LiveJson Value(long n) { Sep(); b.Append(n.ToString(CultureInfo.InvariantCulture)); return this; }
        public LiveJson Value(long? n) { Sep(); b.Append(n.HasValue ? n.Value.ToString(CultureInfo.InvariantCulture) : "null"); return this; }
        public LiveJson Value(bool v) { Sep(); b.Append(v ? "true" : "false"); return this; }
        public LiveJson Null() { Sep(); b.Append("null"); return this; }
        public LiveJson Raw(string json) { Sep(); b.Append(json); return this; }

        public LiveJson Prop(string k, string v) { return Key(k).Value(v); }
        public LiveJson Prop(string k, long v) { return Key(k).Value(v); }
        public LiveJson Prop(string k, long? v) { return Key(k).Value(v); }
        public LiveJson Prop(string k, bool v) { return Key(k).Value(v); }

        public override string ToString() { return b.ToString(); }
    }
}
