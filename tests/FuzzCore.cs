namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.Reflection;
    using System.Runtime.Serialization;
    using System.Text;
    using System.Threading;

    // A small random number source that gives the same numbers on every system and runtime, so a failure names a seed
    // and an iteration that can be run again.
    public sealed class FuzzRng
    {
        ulong s;

        public FuzzRng(ulong seed)
        {
            s = seed * 0x9E3779B97F4A7C15UL + 0xD1B54A32D192ED03UL;
            if (s == 0) s = 1;
            Next(); Next();
        }

        public uint Next()
        {
            s ^= s << 13;
            s ^= s >> 7;
            s ^= s << 17;
            return (uint)(s >> 32);
        }

        // 0 to n - 1.
        public int Int(int n)
        {
            return n <= 1 ? 0 : (int)(Next() % (uint)n);
        }

        public int Range(int from, int to)
        {
            return from + Int(to - from + 1);
        }

        public bool Chance(int percent)
        {
            return Int(100) < percent;
        }

        public TV Pick<TV>(TV[] of)
        {
            return of[Int(of.Length)];
        }

        public static ulong Hash(string name)
        {
            ulong h = 1469598103934665603UL;
            foreach (char c in name) { h ^= c; h *= 1099511628211UL; }
            return h;
        }
    }

    // The machinery of the hostile-input tests: text and bytes that are made to break a reader, a runner that times
    // every call and catches what it throws, and the checks on what is written (HTML, CSV, command lines).
    public static class Fuzz
    {
        // The same inputs on every run. "fuzz <seed> <scale>" on the command line of the tests runs others, and more.
        public static ulong Seed = 20261128;
        public static int Scale = 1;
        // One call may take this long. A reader that needs longer for a few kilobytes can be stalled by an upload.
        public const int SlowMs = 2000;
        // The whole of one target, before it counts as hung.
        public const int HangMs = 60000;

        // What marks text that came from the input, so it can be found again in what was written.
        public const string Mark = "tvfz";

        public static readonly string[] Nasty = {
            "", " ", "\t", "\r\n", "\n", "\0", "a\0b", "\u0001\u0002\u001b[31m", "\u007f\u0080\u009f",
            "<" + Mark + ">", "<script>" + Mark + "()</script>", "\"><img src=x onerror=" + Mark + ">", "'" + Mark + "='", "\"" + Mark + "=\"",
            "</style><" + Mark + ">", "</title><" + Mark + ">", "-->" + "<" + Mark + ">", "]]><" + Mark + ">", "&lt;" + Mark + "&gt;", "&#60;" + Mark, "&" + Mark + ";",
            "javascript:" + Mark + "()", "data:text/html,<" + Mark + ">", "file:///c:/" + Mark, "\\\\" + Mark + ".example\\share\\x.log", "//" + Mark + ".example/x",
            "=" + Mark + "()", "+" + Mark, "-" + Mark, "@" + Mark, "\t=" + Mark, "\r=" + Mark, " =" + Mark, "=cmd|' /C calc'!A0", "=HYPERLINK(\"http://" + Mark + "\")", "\uFF1D" + Mark,
            "a,b", "a;b", "a\"b", "a\"\"b", "\"", "\"\"", "a\r\nb", "a\nb", "a\rb",
            "\u202E" + Mark + "\u202C", "\u2066" + Mark + "\u2069", "\u200B\u200C\u200D\u2060\uFEFF", "\u00AD", "\u061C", "\u180E", "\uFFF9a\uFFFAb\uFFFB", "\u2028\u2029",
            "\uD800", "\uDC00", "a\uD83Db", "\uDC00\uD800", "\uD83D\uDE00", "\uDB40\uDC01\uDB40\uDC7F", "\uFFFE\uFFFF", "\uFFFD",
            "e\u0301\u0301\u0301\u0301\u0301\u0301\u0301\u0301", "\u0130\u0131\u017F\u212A", "\uFB03", "\u00DF", "\u3164\u115F\u1160\uFFA0",
            "..", "../", "..\\", "..\\..\\..\\Windows\\System32\\" + Mark + ".exe", "C:\\Windows\\System32\\cmd.exe", "C:\\a\\..\\b", "CON", "NUL", "COM1", "aux.txt", "a:b", "a.", "a ", ".",
            "\\\\?\\C:\\" + Mark, "\\\\.\\pipe\\" + Mark, "C:", "C:/", "/", "\\", "%TEMP%\\" + Mark, "%00", "%0d%0a", "%2e%2e%2f", "%", "%zz", "%u0041",
            "\" & calc & \"", "\" /select,\"" + Mark, "' ; calc ; '", "`calc`", "$(calc)", "| calc", "&& calc", "^& calc", "--" + Mark, "/" + Mark, "-" + Mark + " x", "a\" b", "a\\\" b", "a\\", "a\\\\",
            "0", "-1", "1", "2147483647", "2147483648", "-2147483649", "9223372036854775807", "9223372036854775808", "1e308", "1e309", "-1e309", "NaN", "Infinity", "0x7fffffff", "00000000000000000001", "1.7976931348623157E+309",
            "true", "false", "null", "undefined", "{}", "[]", "{", "[", "}", "]", "{\"a\":", "[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[", "\\u0000", "\\ud800", "\\", "\\x",
            "0001-01-01T00:00:00Z", "9999-12-31T23:59:59.9999999Z", "9999-12-31T23:59:59+14:00", "0001-01-01T00:00:00-14:00", "/Date(253402300800000)/", "/Date(-62135596800001)/", "/Date(9223372036854775807)/", "2026-02-30T25:61:61Z", "2026-11-28",
            "tv1:", "tv1:AAAA", "tv1:e30", "sig=" + Mark + "SECRETSIGNATURE0123456789%3D", "https://x.blob.core.windows.net/c?sv=2022-11-02&sp=r&sig=" + Mark + "SECRETSIGNATURE0123456789%3D",
            "password=" + Mark + "SECRETPASSWORD", "Bearer eyJ" + Mark + "SECRETTOKEN.eyJhbGciOiJub25lIn0.sig", "AccountKey=" + Mark + "SECRETACCOUNTKEY0123456789==",
            "https://graph.microsoft.com@" + Mark + ".example/", "https://graph.microsoft.com." + Mark + ".example/", "https://graph.microsoft.com:444/", "https://graph.microsoft.com./", "https://GRAPH.microsoft.com/v1.0/x",
            "http://graph.microsoft.com/", "https://graph.microsoft.com\\@" + Mark + ".example/", "https://" + Mark + ".example/#@graph.microsoft.com/", "https://[::1]/", "https://127.0.0.1/", "https://xn--" + Mark + "-9na.example/",
            "00000000-0000-0000-0000-000000000000", "{00000000-0000-0000-0000-000000000000}", "ffffffff-ffff-ffff-ffff-ffffffffffff", "not-a-guid",
            "<![LOG[", "]LOG]!>", "<![LOG[a]LOG]!><time=\"", "<time=\"25:61:61.999+9999\" date=\"13-32-9999\"", "$$<", "><", "<!DOCTYPE x [<!ENTITY a \"aaaa\">]>", "<?xml version=\"1.0\"?>", "<![CDATA[", "&a;",
        };

        public static string NastyText(FuzzRng r)
        {
            int k = r.Int(100);
            if (k < 55) return r.Pick(Nasty);
            if (k < 70) return r.Pick(Nasty) + r.Pick(Nasty);
            if (k < 80) return "Contoso " + r.Pick(Nasty) + " client";
            if (k < 86) return new string(r.Pick(new char[] { 'A', '<', '"', '\u202E', '\uD800', ' ', '=', '\\', '%', '\u0301', '[', '(' }), r.Pick(new int[] { 1, 63, 64, 65, 255, 256, 511, 512, 513, 2048, 2049, 32768, 32769, 70000 }));
            if (k < 93) return Random(r, r.Int(40));
            return null;
        }

        // Any characters at all: half of them from the first 128, the rest from everywhere, halves of pairs included.
        public static string Random(FuzzRng r, int length)
        {
            StringBuilder b = new StringBuilder(length);
            for (int i = 0; i < length; i++) b.Append(r.Chance(50) ? (char)r.Int(128) : (char)r.Int(65536));
            return b.ToString();
        }

        static readonly string[] Tokens = { "\"", "\\", "{", "}", "[", "]", ":", ",", "null", "true", "-", "1e999", "\\u0000", "\\ud800", "<", ">", "&", "'", "=", "%", "/", "\r\n", "\0", "\uD800", "\u202E", "9999999999999999999999", "\"\":", "[[", "{{", "]]>", "<!--", "&#x0;", "=\"", "\"=" };

        // The text with a few changes of the kinds that break readers: characters changed, parts taken out, doubled or
        // moved, and pieces of syntax or hostile text put in.
        public static string Mutate(FuzzRng r, string s)
        {
            if (s == null) s = "";
            StringBuilder b = new StringBuilder(s);
            int n = 1 + r.Int(4);
            for (int k = 0; k < n; k++)
            {
                int at = b.Length == 0 ? 0 : r.Int(b.Length);
                switch (r.Int(11))
                {
                    case 0: if (b.Length > 0) b[at] = (char)r.Int(r.Chance(70) ? 128 : 65536); break;
                    case 1: if (b.Length > 0) b.Remove(at, Math.Min(b.Length - at, 1 + r.Int(r.Chance(80) ? 8 : 400))); break;
                    case 2: b.Insert(at, r.Pick(Tokens)); break;
                    case 3: b.Insert(at, r.Pick(Nasty)); break;
                    case 4: if (b.Length > 0) { int len = Math.Min(b.Length - at, 1 + r.Int(200)); string part = b.ToString(at, len); b.Insert(r.Int(b.Length), part); } break;
                    case 5: if (b.Length > 0) b.Length = at; break;
                    case 6: if (b.Length > 0) { int len = Math.Min(b.Length - at, 1 + r.Int(60)); string part = b.ToString(at, len); int times = r.Pick(new int[] { 2, 8, 70, 300 }); if ((long)part.Length * times < 200000) for (int t = 0; t < times; t++) b.Insert(at, part); } break;
                    case 7: { int d = NumberAt(b, at); if (d >= 0) { int e = d; while (e < b.Length && char.IsDigit(b[e])) e++; b.Remove(d, e - d); b.Insert(d, r.Pick(Numbers)); } break; }
                    case 8: if (b.Length > 1) { int o = r.Int(b.Length); char c = b[at]; b[at] = b[o]; b[o] = c; } break;
                    case 9: { int q = QuoteAt(b, at); if (q >= 0) b.Insert(q + 1, JsonEscape(r.Pick(Nasty))); break; }
                    default: b.Insert(at, (char)r.Int(32)); break;
                }
                if (b.Length > 400000) b.Length = 400000;
            }
            return b.ToString();
        }

        static readonly string[] Numbers = { "0", "-1", "2147483647", "2147483648", "-2147483649", "9223372036854775807", "9223372036854775808", "99999999999999999999999999", "1e308", "1e400", "-0", "0.0000000000001", "253402300800", "-62135596801", "1.5", "NaN" };

        static int NumberAt(StringBuilder b, int from)
        {
            for (int i = from; i < b.Length && i < from + 4000; i++) if (char.IsDigit(b[i])) return i;
            return -1;
        }

        static int QuoteAt(StringBuilder b, int from)
        {
            for (int i = from; i < b.Length && i < from + 4000; i++) if (b[i] == '"') return i;
            return -1;
        }

        public static string JsonEscape(string s)
        {
            StringBuilder b = new StringBuilder();
            foreach (char c in s ?? "")
            {
                if (c == '"' || c == '\\') b.Append('\\').Append(c);
                else if (c < ' ' || char.IsSurrogate(c)) b.Append("\\u").Append(((int)c).ToString("x4"));
                else b.Append(c);
            }
            return b.ToString();
        }

        public static byte[] Mutate(FuzzRng r, byte[] data)
        {
            List<byte> b = new List<byte>(data ?? new byte[0]);
            int n = 1 + r.Int(4);
            for (int k = 0; k < n; k++)
            {
                int at = b.Count == 0 ? 0 : r.Int(b.Count);
                switch (r.Int(8))
                {
                    case 0: if (b.Count > 0) b[at] = (byte)r.Int(256); break;
                    case 1: if (b.Count > 0) b[at] = (byte)(b[at] ^ (1 << r.Int(8))); break;
                    case 2: if (b.Count > 0) b.RemoveRange(at, Math.Min(b.Count - at, 1 + r.Int(16))); break;
                    case 3: b.Insert(at, (byte)r.Int(256)); break;
                    case 4: if (b.Count > 0) b.RemoveRange(at, b.Count - at); break;
                    case 5: if (b.Count > 0) b[at] = r.Pick(new byte[] { 0, 1, 0x7f, 0x80, 0xff }); break;
                    case 6: if (b.Count > 4) { int v = r.Pick(new int[] { 0, -1, int.MaxValue, int.MinValue, 0x7fff, 0xffff, 0x10000 }); int p = r.Int(b.Count - 3); b[p] = (byte)v; b[p + 1] = (byte)(v >> 8); b[p + 2] = (byte)(v >> 16); b[p + 3] = (byte)(v >> 24); } break;
                    default: if (b.Count > 0) { int len = Math.Min(b.Count - at, 1 + r.Int(64)); b.InsertRange(r.Int(b.Count), b.GetRange(at, len)); } break;
                }
            }
            return b.ToArray();
        }

        // ---------- the runner ----------

        public static bool Is(Exception ex, Type[] expected)
        {
            if (expected == null) return false;
            // Mono wraps what a reader of a data contract throws.
            while (ex is System.Reflection.TargetInvocationException && ex.InnerException != null) ex = ex.InnerException;
            foreach (Type t in expected) if (t.IsInstanceOfType(ex)) return true;
            return false;
        }

        public static string Show(string s)
        {
            if (s == null) return "(null)";
            StringBuilder b = new StringBuilder();
            foreach (char c in s.Length > 160 ? s.Substring(0, 160) : s)
            {
                if (c >= ' ' && c < '\u007f') b.Append(c);
                else b.Append("\\u").Append(((int)c).ToString("x4"));
            }
            return b.ToString() + (s.Length > 160 ? "... (" + s.Length + " chars)" : "");
        }

        // Runs body for every iteration with a random source of its own. body returns null, or what is wrong. An
        // exception that is not one of expected, a call slower than SlowMs and a target that never ends are failures.
        public static void Run(string name, int iterations, Type[] expected, Func<FuzzRng, int, string> body)
        {
            List<string> bad = new List<string>();
            int[] done = new int[1];
            long[] slowest = new long[1];
            int total = iterations * Scale;
            Stopwatch all = Stopwatch.StartNew();
            Thread th = new Thread(delegate ()
            {
                for (int i = 0; i < total; i++)
                {
                    FuzzRng r = new FuzzRng(Seed ^ FuzzRng.Hash(name) ^ ((ulong)i * 0x100000001B3UL));
                    Stopwatch w = Stopwatch.StartNew();
                    string why = null;
                    try { why = body(r, i); }
                    catch (Exception ex)
                    {
                        if (!Is(ex, expected))
                        {
                            why = ex.GetType().Name + ": " + Show(ex.Message) + " at " + Where(ex);
                            if (Trace) Console.WriteLine("fuzz " + name + " #" + i + "\n" + ex);
                            for (Exception inner = ex.InnerException; inner != null; inner = inner.InnerException) why += " <- " + inner.GetType().Name + ": " + Show(inner.Message) + " at " + Where(inner);
                        }
                    }
                    w.Stop();
                    if (w.ElapsedMilliseconds > slowest[0]) slowest[0] = w.ElapsedMilliseconds;
                    if (why == null && w.ElapsedMilliseconds > SlowMs) why = "took " + w.ElapsedMilliseconds + " ms";
                    if (why != null) lock (bad) { if (bad.Count < 3) bad.Add("#" + i + " " + why); }
                    done[0] = i + 1;
                }
            }, 16 * 1024 * 1024);
            th.IsBackground = true;
            th.Start();
            bool ended = th.Join(HangMs * Math.Max(1, Scale));
            lock (bad)
            {
                if (!ended) bad.Add("#" + done[0] + " never ended");
                T.Check(bad.Count == 0, "fuzz " + name + " (seed " + Seed + "): " + string.Join(" | ", bad.ToArray()));
            }
            if (Verbose) Console.WriteLine("  fuzz " + name + ": " + done[0] + " runs in " + all.ElapsedMilliseconds + " ms, slowest " + slowest[0] + " ms");
        }

        public static bool Verbose, Trace = Environment.GetEnvironmentVariable("TV_FUZZ_TRACE") == "1";

        static string Where(Exception ex)
        {
            string st = ex.StackTrace ?? "";
            foreach (string line in st.Split('\n'))
            {
                string l = line.Trim();
                if (l.IndexOf("TrackVice.", StringComparison.Ordinal) >= 0 && l.IndexOf("TrackVice.Tests", StringComparison.Ordinal) < 0)
                {
                    int p = l.IndexOf(" (", StringComparison.Ordinal);
                    return p > 0 ? l.Substring(0, p) : l;
                }
            }
            return "?";
        }

        // ---------- filling objects with hostile values ----------

        static readonly DateTime[] Times = {
            DateTime.MinValue, DateTime.MaxValue, new DateTime(1, 1, 1, 0, 0, 0, DateTimeKind.Utc), new DateTime(9999, 12, 31, 23, 59, 59, DateTimeKind.Utc),
            new DateTime(1601, 1, 1, 0, 0, 0, DateTimeKind.Utc), new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc), new DateTime(8999, 12, 31, 23, 59, 59, DateTimeKind.Utc),
            new DateTime(2026, 11, 28, 12, 0, 0, DateTimeKind.Utc), new DateTime(2026, 11, 28, 11, 0, 0, DateTimeKind.Local), new DateTime(2026, 11, 28, 13, 0, 0, DateTimeKind.Unspecified),
            new DateTime(2026, 3, 29, 2, 30, 0, DateTimeKind.Unspecified), new DateTime(2038, 1, 19, 3, 14, 8, DateTimeKind.Utc) };

        public static DateTime Time(FuzzRng r)
        {
            if (r.Chance(60)) return new DateTime(2026, 11, 28, 8, 0, 0, DateTimeKind.Utc).AddSeconds(r.Int(40000) - 2000);
            return r.Pick(Times);
        }

        static object Number(FuzzRng r, Type t)
        {
            if (t == typeof(int)) return r.Pick(new int[] { 0, 1, -1, 2, 100, 101, int.MaxValue, int.MinValue, 1603, 99, 50 });
            if (t == typeof(long)) return r.Pick(new long[] { 0, 1, -1, 1603, long.MaxValue, long.MinValue, 0x80070005L, 2147483648L, -2147467259L });
            if (t == typeof(double)) return r.Pick(new double[] { 0, 1, -1, 0.5, 1e300, -1e300, double.Epsilon, 1e-300, 86400, 3600.5 });
            if (t == typeof(bool)) return r.Chance(50);
            return null;
        }

        // An object of a data contract type with every saved field set to something a hostile writer could put there:
        // null, text that breaks out, the first and last times, the largest numbers, and lists of any length.
        public static object Fill(FuzzRng r, Type t, int depth)
        {
            if (t == typeof(string)) return NastyText(r);
            if (t == typeof(DateTime)) return Time(r);
            if (t == typeof(int) || t == typeof(long) || t == typeof(double) || t == typeof(bool)) return Number(r, t);
            if (t.IsEnum) { Array v = Enum.GetValues(t); return r.Chance(90) ? v.GetValue(r.Int(v.Length)) : Enum.ToObject(t, r.Pick(new int[] { -1, 99, int.MaxValue })); }
            Type under = Nullable.GetUnderlyingType(t);
            if (under != null) return r.Chance(40) ? null : Fill(r, under, depth);
            if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(List<>))
            {
                if (r.Chance(8)) return null;
                System.Collections.IList l = (System.Collections.IList)Activator.CreateInstance(t);
                Type e = t.GetGenericArguments()[0];
                int n = depth > 3 ? r.Int(2) : r.Pick(new int[] { 0, 1, 1, 2, 3, 5, 9, 30 });
                for (int i = 0; i < n; i++) l.Add(r.Chance(4) && !e.IsValueType ? null : Fill(r, e, depth + 1));
                return l;
            }
            if (t.IsClass && t.GetCustomAttributes(typeof(DataContractAttribute), false).Length > 0)
            {
                object o = Activator.CreateInstance(t, true);
                foreach (FieldInfo f in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                {
                    if (f.GetCustomAttributes(typeof(DataMemberAttribute), false).Length == 0) continue;
                    f.SetValue(o, Fill(r, f.FieldType, depth + 1));
                }
                foreach (PropertyInfo p in t.GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                {
                    if (p.GetCustomAttributes(typeof(DataMemberAttribute), false).Length == 0 || !p.CanWrite) continue;
                    p.SetValue(o, Fill(r, p.PropertyType, depth + 1), null);
                }
                return o;
            }
            return null;
        }

        // ---------- checks on what was written ----------

        // HTML that TrackVice wrote from hostile text: the marked text is never a tag or an attribute, nothing runs and
        // nothing is fetched. Null when it is fine.
        public static string HtmlProblem(string html, int maxChars)
        {
            if (html == null) return "no HTML";
            if (html.Length > maxChars) return "HTML of " + html.Length + " characters";
            // The policy that stops scripts and fetches, whatever got through, before any of the content.
            int csp = html.IndexOf(Report.CspMeta, StringComparison.Ordinal), body = html.IndexOf("<body", StringComparison.OrdinalIgnoreCase);
            if (csp < 0 || (body >= 0 && csp > body)) return "no Content-Security-Policy in the head";
            string low = html.ToLowerInvariant();
            if (low.IndexOf("<" + Mark, StringComparison.Ordinal) >= 0) return "a tag from the input: " + Around(html, low.IndexOf("<" + Mark, StringComparison.Ordinal));
            if (low.IndexOf("\"" + Mark + "=", StringComparison.Ordinal) >= 0) return "a double quote from the input: " + Around(html, low.IndexOf("\"" + Mark + "=", StringComparison.Ordinal));
            if (low.IndexOf("'" + Mark + "=", StringComparison.Ordinal) >= 0) return "a single quote from the input: " + Around(html, low.IndexOf("'" + Mark + "=", StringComparison.Ordinal));
            if (low.IndexOf("<script", StringComparison.Ordinal) >= 0) return "a script: " + Around(html, low.IndexOf("<script", StringComparison.Ordinal));
            if (low.IndexOf("onerror=" + Mark, StringComparison.Ordinal) >= 0 && low.IndexOf("<img src=x", StringComparison.Ordinal) >= 0) return "an image tag from the input";
            foreach (string attr in new string[] { "href=\"", "src=\"", "action=\"", "href='", "src='" })
            {
                int p = 0;
                while ((p = low.IndexOf(attr, p, StringComparison.Ordinal)) >= 0)
                {
                    p += attr.Length;
                    // Only attributes inside a tag count: text is encoded, so it holds no quote.
                    int open = low.LastIndexOf('<', p), close = low.LastIndexOf('>', p);
                    if (open < close) continue;
                    string v = low.Substring(p, Math.Min(24, low.Length - p)).TrimStart();
                    bool fetch = attr.StartsWith("src", StringComparison.Ordinal);
                    // A link may go to an https page when it is clicked; nothing may be fetched when the report is opened.
                    if (!((!fetch && (v.StartsWith("#", StringComparison.Ordinal) || v.StartsWith("https://", StringComparison.Ordinal))) || v.StartsWith("data:image/png;base64,", StringComparison.Ordinal)))
                        return "a link to " + Around(html, p);
                }
            }
            return null;
        }

        static string Around(string s, int at)
        {
            int from = Math.Max(0, at - 40);
            return Show(s.Substring(from, Math.Min(s.Length - from, 100)));
        }

        // CSV as a spreadsheet reads it: every row has as many cells as the first, and no cell starts a formula.
        public static string CsvProblem(string csv, int maxChars)
        {
            return CsvProblem(csv, maxChars, true);
        }

        // wide: the wide forms of = + - @ count too.
        public static string CsvProblem(string csv, int maxChars, bool wide)
        {
            if (csv == null) return "no CSV";
            if (csv.Length > maxChars) return "CSV of " + csv.Length + " characters";
            List<List<string>> rows = CsvRows(csv);
            if (rows == null) return "a quote that is not closed";
            int cols = rows.Count > 0 ? rows[0].Count : 0;
            for (int i = 0; i < rows.Count; i++)
            {
                if (rows[i].Count != cols && !(rows[i].Count == 1 && rows[i][0].Length == 0)) return "row " + i + " has " + rows[i].Count + " cells, the first has " + cols;
                if (i == 0) continue;
                foreach (string cell in rows[i])
                {
                    if (cell.Length == 0) continue;
                    char c = cell[0];
                    if (c == '=' || c == '+' || c == '@' || c == '\t' || c == '\r' || c == '\n' || (wide && (c == '\uFF1D' || c == '\uFF0B' || c == '\uFF20' || c == '\uFF0D'))) return "a cell that starts a formula: " + Show(cell);
                    if (c == '-' && !Numeric(cell)) return "a cell that starts with a minus: " + Show(cell);
                }
            }
            return null;
        }

        static bool Numeric(string s)
        {
            double d;
            return double.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out d);
        }

        public static List<List<string>> CsvRows(string csv)
        {
            List<List<string>> rows = new List<List<string>>();
            List<string> row = new List<string>();
            StringBuilder cell = new StringBuilder();
            bool quoted = false;
            int i = 0;
            if (csv.Length > 0 && csv[0] == '\uFEFF') i = 1;
            for (; i < csv.Length; i++)
            {
                char c = csv[i];
                if (quoted)
                {
                    if (c == '"')
                    {
                        if (i + 1 < csv.Length && csv[i + 1] == '"') { cell.Append('"'); i++; }
                        else quoted = false;
                    }
                    else cell.Append(c);
                }
                else if (c == '"' && cell.Length == 0) quoted = true;
                else if (c == ',' || c == ';' && false) { row.Add(cell.ToString()); cell.Length = 0; }
                else if (c == '\r' || c == '\n')
                {
                    if (c == '\r' && i + 1 < csv.Length && csv[i + 1] == '\n') i++;
                    row.Add(cell.ToString()); cell.Length = 0;
                    rows.Add(row); row = new List<string>();
                }
                else cell.Append(c);
            }
            if (quoted) return null;
            if (cell.Length > 0 || row.Count > 0) { row.Add(cell.ToString()); rows.Add(row); }
            return rows;
        }

        // A command line as Windows splits it for a program (CommandLineToArgvW and the C runtime agree on these rules
        // for everything after the program name).
        public static List<string> SplitArgs(string line)
        {
            List<string> args = new List<string>();
            if (line == null) return args;
            StringBuilder cur = new StringBuilder();
            bool inQuotes = false, has = false;
            int i = 0;
            while (i < line.Length)
            {
                char c = line[i];
                if (c == '\\')
                {
                    int n = 0;
                    while (i < line.Length && line[i] == '\\') { n++; i++; }
                    if (i < line.Length && line[i] == '"')
                    {
                        cur.Append('\\', n / 2);
                        if (n % 2 == 1) { cur.Append('"'); i++; }
                    }
                    else cur.Append('\\', n);
                    has = true;
                    continue;
                }
                if (c == '"')
                {
                    if (inQuotes && i + 1 < line.Length && line[i + 1] == '"') { cur.Append('"'); i += 2; continue; }
                    inQuotes = !inQuotes; has = true; i++; continue;
                }
                if ((c == ' ' || c == '\t') && !inQuotes)
                {
                    if (has) { args.Add(cur.ToString()); cur.Length = 0; has = false; }
                    i++; continue;
                }
                cur.Append(c); has = true; i++;
            }
            if (has) args.Add(cur.ToString());
            return args;
        }
    }
}
