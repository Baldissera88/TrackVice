namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Text;
    using System.Text.RegularExpressions;

    // What one read of one part of a phone (apps, profiles, compliance, settings, app names) did: the endpoint, the answer and
    // Graph's own words. Kept for the person to read under the lists and to copy. It holds no phone name, user name, id or token.
    public sealed class MobileDiagLine
    {
        // "Apps", "Configuration profiles", "Compliance", "Profiles report", "Settings", "App names".
        public string Part = "";
        public string Method = "GET";
        // The path only, every id replaced by {id}.
        public string Path = "";
        // 0 when nothing answered.
        public int Status;
        public string Code = "";
        public string Message = "";
        // Message before it was cut, so a name that the cut would split is still found and taken out.
        internal string Whole = "";
        public DateTime? WaitUntilUtc;
        // The permission this endpoint needs, as documented (or as far as known).
        public string Needs = "";
        // How long the request took, in milliseconds: for a call in a batch, the time of the whole batch. -1 when not measured
        // (nothing was sent, or the line is from a source that does not measure).
        public long Ms = -1;
        // How many calls the batch held that carried this one; 0 when it was sent alone.
        public int Batch;
        // Asked for again after Microsoft Graph's wait was over (the one automatic second read).
        public bool Again;
        // Nothing was sent: Microsoft Graph's wait was still running, or the connection was gone.
        public bool NotSent;
        // When the request was sent (UTC). MinValue when not known.
        public DateTime AtUtc;

        public bool Ok
        {
            get { return Status >= 200 && Status < 300; }
        }

        public bool Waited
        {
            get { return Status == 429 || Status == 503 || Status == 504 || WaitUntilUtc.HasValue; }
        }
    }

    // The reads of one phone.
    public sealed class MobileDiagLines : List<MobileDiagLine>
    {
        readonly MobileDetail of;

        public MobileDiagLines(MobileDetail of)
        {
            this.of = of;
        }

        internal MobileDevice Phone
        {
            get { return of == null ? null : of.Device; }
        }
    }

    public static class MobileDiag
    {
        const int MessageMax = 200;
        const string Roles = "an Intune role that can read it, such as Read Only Operator";

        static readonly Regex GuidRx = new Regex("[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}", RegexOptions.CultureInvariant);
        static readonly Regex LongRx = new Regex("\\b[0-9a-fA-F]{20,}\\b", RegexOptions.CultureInvariant);
        static readonly Regex Mail = new Regex("[^\\s@<>\"'()/=&?]+(?:@|%40)(?!odata\\b|microsoft\\.graph)[^\\s@<>\"'(),;/&?]*[^\\s@<>\"'(),;/&?.:]", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
        static readonly Regex Token = new Regex("eyJ[A-Za-z0-9_\\-]{10,}(\\.[A-Za-z0-9_\\-]+){0,2}", RegexOptions.CultureInvariant);
        static readonly Regex Name = new Regex("^[\\$A-Za-z][A-Za-z\\.]*$", RegexOptions.CultureInvariant);
        // A value that is named as a token, a code or a secret, in a form, a query or JSON: the name stays, the value goes.
        static readonly Regex Named = new Regex("((?:access_token|refresh_token|id_token|device_code|client_secret|client_assertion|code_verifier|password|skiptoken|sig)\\\\?\"?\\s*[=:]\\s*\\\\?\"?)[^\\s\"&,;}\\\\]{4,}", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

        // The text without anything that is or may be a token. IDs and names stay: for a text whose trace IDs are the point.
        public static string NoTokens(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return Named.Replace(Token.Replace(s, "{token}"), "$1{token}");
        }

        // The path of an address with every id replaced by {id}, and no query: "/users/{id}/mobileAppIntentAndStates".
        public static string SafePath(string url)
        {
            if (string.IsNullOrEmpty(url)) return "";
            string u = url.Trim();
            int q = u.IndexOf('?');
            if (q >= 0) u = u.Substring(0, q);
            int at = u.IndexOf("://", StringComparison.Ordinal);
            if (at >= 0)
            {
                int slash = u.IndexOf('/', at + 3);
                u = slash < 0 ? "" : u.Substring(slash);
                if (u.StartsWith("/beta/", StringComparison.OrdinalIgnoreCase)) u = u.Substring(5);
                else if (u.StartsWith("/v1.0/", StringComparison.OrdinalIgnoreCase)) u = u.Substring(5);
            }
            StringBuilder b = new StringBuilder();
            foreach (string seg in u.Split('/'))
            {
                if (seg.Length == 0) continue;
                b.Append('/');
                int paren = seg.IndexOf('(');
                if (paren > 0 && Name.IsMatch(seg.Substring(0, paren))) b.Append(seg.Substring(0, paren)).Append("({id})");
                else if (Name.IsMatch(seg)) b.Append(seg);
                else b.Append("{id}");
            }
            return b.Length == 0 ? "/" : b.ToString();
        }

        // Graph's words cleaned of ids, mail addresses and tokens, and cut to 200 characters.
        public static string SafeText(string s)
        {
            return Cut(Cleaned(s));
        }

        // The same with a length of its own, for the raw answer.
        public static string SafeLong(string s, int max)
        {
            string t = Cleaned(s);
            return t.Length > max ? t.Substring(0, max).TrimEnd() + "..." : t;
        }

        static string Cut(string t)
        {
            return t.Length > MessageMax ? t.Substring(0, MessageMax).TrimEnd() + "..." : t;
        }

        // The text without what TrackVice knows of this phone: its name, its serial number and its user's name and address.
        internal static string WithoutPhone(string s, MobileDevice d)
        {
            if (string.IsNullOrEmpty(s) || d == null) return s ?? "";
            string upn = (d.Upn ?? "").Trim();
            int at = upn.IndexOf('@');
            string t = Take(s, upn, "{user}");
            t = Take(t, d.Name, "{device}");
            t = Take(t, d.Serial, "{serial}");
            t = Take(t, d.UserName, "{user}");
            if (at > 0) t = Take(t, upn.Substring(0, at), "{user}");
            foreach (string word in (d.UserName ?? "").Split(new char[] { ' ', ',', '(', ')', '.' }, StringSplitOptions.RemoveEmptyEntries)) t = Take(t, word, "{user}");
            return t;
        }

        // Every place where the value stands by itself, as it is and as it is written in an address.
        static string Take(string t, string value, string mark)
        {
            string v = (value ?? "").Trim();
            if (v.Length < 3 || "user device serial token".IndexOf(v, StringComparison.OrdinalIgnoreCase) >= 0) return t;
            foreach (string x in new string[] { v, Uri.EscapeDataString(v) })
                t = Regex.Replace(t, "(?<![\\p{L}\\p{Nd}{])" + Regex.Escape(x) + "(?![\\p{L}\\p{Nd}}])", mark, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            return t;
        }

        // The line as it is shown and copied for the phone it is of.
        static MobileDiagLine For(MobileDiagLine l, IList<MobileDiagLine> lines)
        {
            MobileDiagLines own = lines as MobileDiagLines;
            MobileDevice d = own == null ? null : own.Phone;
            if (d == null) return l;
            MobileDiagLine x = new MobileDiagLine();
            x.Part = l.Part;
            x.Method = l.Method;
            x.Path = l.Path;
            x.Status = l.Status;
            x.Code = WithoutPhone(l.Code, d);
            x.Message = Cut(WithoutPhone(l.Whole.Length > 0 ? l.Whole : l.Message, d));
            x.WaitUntilUtc = l.WaitUntilUtc;
            x.Needs = l.Needs;
            x.Ms = l.Ms;
            x.Batch = l.Batch;
            x.Again = l.Again;
            x.NotSent = l.NotSent;
            x.AtUtc = l.AtUtc;
            return x;
        }

        static string Cleaned(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            string t = NoTokens(s);
            t = GuidRx.Replace(t, "{id}");
            t = Mail.Replace(t, "{user}");
            t = LongRx.Replace(t, "{id}");
            t = Txt.Clean(t, 4000, false) ?? "";
            return t.Replace("\r", " ").Replace("\n", " ").Trim();
        }

        public static MobileDiagLine Make(string part, string method, string url, int status, string code, string message, DateTime? wait, string needs)
        {
            MobileDiagLine l = new MobileDiagLine();
            l.Part = part ?? "";
            l.Method = string.IsNullOrEmpty(method) ? "GET" : method;
            l.Path = SafePath(url);
            l.Status = status;
            l.Code = SafeText(code);
            if (l.Code.Length > 60) l.Code = l.Code.Substring(0, 60);
            l.Whole = Cleaned(message);
            l.Message = Cut(l.Whole);
            l.WaitUntilUtc = wait;
            l.Needs = needs ?? "";
            return l;
        }

        static string At(DateTime utc)
        {
            return utc.ToLocalTime().ToString("HH:mm", CultureInfo.InvariantCulture);
        }

        static string Said(MobileDiagLine l)
        {
            if (l.Code.Length == 0 && l.Message.Length == 0) return "";
            string t = l.Code.Length > 0 && l.Message.Length > 0 ? l.Code + ": " + l.Message : l.Code.Length > 0 ? l.Code : l.Message;
            return " Graph said: " + (t.EndsWith(".", StringComparison.Ordinal) ? t : t + ".");
        }

        // One line in plain words for the person: what was asked, what came back and what to do about it.
        public static string Plain(MobileDiagLine l)
        {
            string what = l.Part + " (" + l.Method + " " + l.Path + "): ";
            string http = "HTTP " + l.Status.ToString(CultureInfo.InvariantCulture);
            if (l.Ok) return what + "read, " + http + ".";
            if (l.Waited)
                return what + GraphClientErrors.WaitWords(l.Status) + " (" + http + ")." + (l.WaitUntilUtc.HasValue ? " Reads again at " + At(l.WaitUntilUtc.Value) + "." : "");
            switch (l.Status)
            {
                case 0:
                    return what + "no answer came." + Said(l);
                case 401:
                    return what + "Microsoft Graph did not accept the sign-in (" + http + "). Sign in again." + Said(l);
                case 403:
                    return what + "refused (" + http + "). The sign-in needs " + (l.Needs.Length > 0 ? l.Needs : "a permission for this read") + ", and the account needs " + Roles + "." + Said(l);
                case 400:
                    return what + "Intune refused this request (" + http + "), so the endpoint or its parameters are not accepted for this phone." + Said(l);
                case 404:
                    return what + "Intune did not find this endpoint or item (" + http + ")." + Said(l);
                default:
                    return what + "failed (" + http + ")." + Said(l);
            }
        }

        // The lines of the parts that did not come back fine, in plain words.
        public static List<string> PlainFailed(IList<MobileDiagLine> lines)
        {
            List<string> r = new List<string>();
            if (lines == null) return r;
            foreach (MobileDiagLine l in lines) if (l != null && !l.Ok) r.Add(Plain(For(l, lines)));
            return r;
        }

        // How the request went out and how long it took: "412 ms, in a batch of 3", "1840 ms, alone", "not sent".
        public static string Sent(MobileDiagLine l)
        {
            if (l.NotSent) return "not sent";
            string how = l.Batch > 0 ? "in a batch of " + l.Batch.ToString(CultureInfo.InvariantCulture) : "alone";
            string t = l.Ms >= 0 ? l.Ms.ToString(CultureInfo.InvariantCulture) + " ms, " + how : how;
            return l.Again ? t + ", second read after the wait" : t;
        }

        // The text for the clipboard: one line per read, ids replaced, no phone, no user, no token. Each line says how long the
        // request took and whether it went in a batch, so it shows which call Microsoft Graph is slow with or asks to wait for.
        public static string Copy(IList<MobileDiagLine> lines)
        {
            StringBuilder b = new StringBuilder();
            b.Append("TrackVice Mobile diagnostics\r\n");
            if (lines == null || lines.Count == 0) { b.Append("Nothing was read yet."); return b.ToString(); }
            b.Append("Part | request | answer | time and how it was sent | sent at (UTC)\r\n");
            foreach (MobileDiagLine line in lines)
            {
                if (line == null) continue;
                MobileDiagLine l = For(line, lines);
                b.Append(l.Part).Append(" | ").Append(l.Method).Append(' ').Append(l.Path).Append(" | HTTP ").Append(l.Status.ToString(CultureInfo.InvariantCulture));
                if (l.Code.Length > 0) b.Append(" | ").Append(l.Code);
                if (l.Message.Length > 0) b.Append(" | ").Append(l.Message);
                if (l.WaitUntilUtc.HasValue) b.Append(" | asked to wait until ").Append(l.WaitUntilUtc.Value.ToString("HH:mm", CultureInfo.InvariantCulture)).Append(" UTC");
                if (!l.Ok && l.Status == 403 && l.Needs.Length > 0) b.Append(" | needs ").Append(l.Needs);
                if (l.Ms >= 0 || l.Batch > 0 || l.NotSent || l.Again)
                {
                    b.Append(" | ").Append(Sent(l));
                    if (l.AtUtc != DateTime.MinValue) b.Append(" | ").Append(l.AtUtc.ToString("HH:mm:ss", CultureInfo.InvariantCulture));
                }
                b.Append("\r\n");
            }
            return b.ToString().TrimEnd('\r', '\n');
        }
    }
}
