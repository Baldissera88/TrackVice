namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Security.Cryptography;
    using System.Text;

    // The part of a live view link after #: tvl1. and base64url of a small JSON object with the scope, the link ID, the
    // blob of a device link, the data SAS and the view it opens in. The browser never sends it anywhere. The page checks it
    // with the same rules as Validate before it makes any request.
    public sealed class LiveViewFragment
    {
        public string Scope = "d";
        public string Id = "";
        public string Blob;
        public string Query = "";
        public string View;
        public bool Old;
        // The link's signature for names.json in trackvice-web (2.9.1), or null. Not in the token: a viewer parameter.
        public string NamesSig;

        public bool IsDevice
        {
            get { return Scope == "d"; }
        }

        // The values of the SAS, unescaped. Null when the query is not one.
        public Dictionary<string, string> Sas
        {
            get { return LiveViewLink.ParseQuery(Query); }
        }

        public DateTime? ExpiresUtc
        {
            get
            {
                Dictionary<string, string> q = Sas;
                DateTime t;
                return q != null && q.ContainsKey("se") && LiveViewLink.TryTime(q["se"], out t) ? (DateTime?)t : null;
            }
        }

        public string Policy
        {
            get { Dictionary<string, string> q = Sas; return q != null && q.ContainsKey("si") ? q["si"] : null; }
        }
    }

    public static class LiveViewLink
    {
        const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

        // ---- base64url ----

        public static string ToBase64Url(byte[] b)
        {
            return Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }

        // Null when the text is not base64url without padding.
        public static byte[] FromBase64Url(string s)
        {
            if (string.IsNullOrEmpty(s) || s.Length % 4 == 1) return null;
            foreach (char c in s)
                if (!((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '-' || c == '_')) return null;
            string t = s.Replace('-', '+').Replace('_', '/');
            t += new string('=', (4 - t.Length % 4) % 4);
            byte[] b;
            try { b = Convert.FromBase64String(t); }
            catch (FormatException) { return null; }
            // Only the one canonical spelling: no stray bits in the last character.
            return ToBase64Url(b) == s ? b : null;
        }

        // ---- the SAS query ----

        // name=value pairs, unescaped. Null when a name comes twice or a pair is not one.
        public static Dictionary<string, string> ParseQuery(string q)
        {
            Dictionary<string, string> d = new Dictionary<string, string>(StringComparer.Ordinal);
            if (q == null) return null;
            if (q.Length == 0) return d;
            foreach (string p in q.Split('&'))
            {
                int e = p.IndexOf('=');
                if (e <= 0) return null;
                string k, v;
                try { k = Uri.UnescapeDataString(p.Substring(0, e)); v = Uri.UnescapeDataString(p.Substring(e + 1).Replace('+', ' ')); }
                catch (Exception) { return null; }
                if (d.ContainsKey(k)) return null;
                d[k] = v;
            }
            return d;
        }

        public static bool TryTime(string s, out DateTime t)
        {
            t = DateTime.MinValue;
            if (s == null || !LiveViewContract.Iso.IsMatch(s)) return false;
            if (!DateTime.TryParseExact(s, "yyyy'-'MM'-'dd'T'HH':'mm':'ss'Z'", CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out t)) return false;
            t = DateTime.SpecifyKind(t, DateTimeKind.Utc);
            return t.Year >= 2000 && t.Year <= 2100;
        }

        // ---- the fragment ----

        public static string Encode(LiveViewFragment f)
        {
            LiveJson j = new LiveJson(true);
            j.Open().Prop("s", f.Scope).Prop("i", f.Id);
            if (f.IsDevice) j.Prop("b", f.Blob);
            j.Prop("q", f.Query);
            if (f.View != null) j.Prop("w", f.View);
            if (f.IsDevice && f.Old) j.Prop("o", 1L);
            j.Close();
            return LiveViewContract.FragmentPrefix + ToBase64Url(new UTF8Encoding(false).GetBytes(j.ToString()));
        }

        // The token and, when the link has one, its names signature as the n parameter after it.
        public static string Fragment(LiveViewFragment f)
        {
            string t = Encode(f);
            return string.IsNullOrEmpty(f.NamesSig) ? t : t + "&" + LiveViewContract.NamesParam + "=" + Uri.EscapeDataString(f.NamesSig);
        }

        // The n parameter of a link or fragment, or null. As the page reads it: one that is not a signature is left
        // out, like any viewer parameter it does not know, and the last one counts.
        public static string NamesOf(string fragmentOrLink)
        {
            string sig = null;
            string s = fragmentOrLink ?? "";
            int h = s.IndexOf('#');
            if (h >= 0) s = s.Substring(h + 1);
            int a = s.IndexOf('&');
            if (a < 0) return null;
            string[] parts = s.Substring(a + 1).Split('&');
            for (int i = 0; i < parts.Length && i < 20; i++)
            {
                if (!parts[i].StartsWith(LiveViewContract.NamesParam + "=", StringComparison.Ordinal)) continue;
                string v;
                try { v = Uri.UnescapeDataString(parts[i].Substring(LiveViewContract.NamesParam.Length + 1)); }
                catch (Exception) { v = null; }
                if (IsSig(v)) sig = v;
            }
            return sig;
        }

        // The fragment of a link, without # and without the viewer's parameters after the token.
        public static string TokenOf(string fragmentOrLink)
        {
            string s = fragmentOrLink ?? "";
            int h = s.IndexOf('#');
            if (h >= 0) s = s.Substring(h + 1);
            int a = s.IndexOf('&');
            return a >= 0 ? s.Substring(0, a) : s;
        }

        // The fragment when it follows every rule, else null with the reason.
        public static LiveViewFragment Decode(string fragment, out string reason)
        {
            reason = null;
            string tok = TokenOf(fragment);
            if (!tok.StartsWith(LiveViewContract.FragmentPrefix, StringComparison.Ordinal)) { reason = "prefix"; return null; }
            byte[] raw = FromBase64Url(tok.Substring(LiveViewContract.FragmentPrefix.Length));
            if (raw == null) { reason = "base64url"; return null; }
            if (raw.Length > LiveViewContract.MaxFragment) { reason = "size"; return null; }
            string json;
            try { json = new UTF8Encoding(false, true).GetString(raw); }
            catch (Exception) { reason = "utf8"; return null; }
            bool complete;
            Dictionary<string, object> d = null;
            try { d = ImeJson.Parse(json, out complete) as Dictionary<string, object>; }
            catch (Exception) { complete = false; }
            if (d == null || !complete || json.TrimStart().Length == 0 || json.TrimStart()[0] != '{') { reason = "json"; return null; }
            foreach (string k in d.Keys) if (!LiveViewContract.In(LiveViewContract.FragmentKeys, k)) { reason = "key " + k; return null; }
            LiveViewFragment f = new LiveViewFragment();
            f.Scope = d.ContainsKey("s") ? d["s"] as string : null;
            if (f.Scope != "d" && f.Scope != "c") { reason = "s"; return null; }
            f.Id = d.ContainsKey("i") ? d["i"] as string : null;
            if (f.Id == null || !LiveViewContract.LinkId.IsMatch(f.Id)) { reason = "i"; return null; }
            if (f.IsDevice)
            {
                f.Blob = d.ContainsKey("b") ? d["b"] as string : null;
                if (f.Blob == null || !LiveViewContract.BlobName.IsMatch(f.Blob)) { reason = "b"; return null; }
            }
            else if (d.ContainsKey("b")) { reason = "b"; return null; }
            f.Query = d.ContainsKey("q") ? d["q"] as string : null;
            string q = QueryProblem(f.Query, f.IsDevice);
            if (q != null) { reason = "q " + q; return null; }
            if (d.ContainsKey("w"))
            {
                f.View = d["w"] as string;
                if (f.IsDevice ? (f.View != "s" && f.View != "t") : f.View != "t") { reason = "w"; return null; }
            }
            if (d.ContainsKey("o"))
            {
                object o = d["o"];
                if (!f.IsDevice || !(o is long) || (long)o != 1) { reason = "o"; return null; }
                f.Old = true;
            }
            f.NamesSig = NamesOf(fragment);
            return f;
        }

        // Null when the SAS query of a fragment is one TrackVice makes for this scope.
        public static string QueryProblem(string query, bool device)
        {
            if (query == null) return "missing";
            Dictionary<string, string> q = ParseQuery(query);
            if (q == null) return "shape";
            // Every read link carries rscd and rsct (checked on Azure for Get Blob and for List Blobs).
            if (q.Count != LiveViewContract.QueryKeys.Length) return "fields";
            foreach (string k in LiveViewContract.QueryKeys) if (!q.ContainsKey(k)) return "fields";
            if (!LiveViewContract.Version.IsMatch(q["sv"])) return "sv";
            DateTime st, se;
            if (!TryTime(q["st"], out st)) return "st";
            if (!TryTime(q["se"], out se) || se <= st) return "se";
            if (q["sr"] != (device ? "b" : "c")) return "sr";
            if (!LiveViewContract.LinkPolicy.IsMatch(q["si"])) return "si";
            bool dev = q["si"].StartsWith(LiveViewContract.Dev + "-", StringComparison.Ordinal);
            if (dev != device) return "si";
            if (q["spr"] != "https") return "spr";
            if (q["rscd"] != LiveViewContract.ReadDisposition) return "rscd";
            if (q["rsct"] != LiveViewContract.ReadType) return "rsct";
            if (!IsSig(q["sig"])) return "sig";
            return null;
        }

        // A SAS signature: base64 of 32 bytes.
        public static bool IsSig(string s)
        {
            if (s == null || s.Length != 44) return false;
            byte[] sig;
            try { sig = Convert.FromBase64String(s); }
            catch (FormatException) { sig = null; }
            return sig != null && sig.Length == 32;
        }

        // Six base32 characters from the random number generator: the link ID people say in a call. Not a secret.
        public static string NewId()
        {
            byte[] b = new byte[6];
            using (RandomNumberGenerator r = RandomNumberGenerator.Create()) r.GetBytes(b);
            StringBuilder s = new StringBuilder(6);
            foreach (byte x in b) s.Append(Alphabet[x & 31]);
            return s.ToString();
        }

        public static string Compose(string pageUrl, string fragment)
        {
            int h = (pageUrl ?? "").IndexOf('#');
            return (h >= 0 ? pageUrl.Substring(0, h) : pageUrl) + "#" + fragment;
        }

        // The link as the window shows it: the page address with its signature hidden, and the data part hidden.
        public static string Masked(string link)
        {
            if (string.IsNullOrEmpty(link)) return "";
            int h = link.IndexOf('#');
            string page = h >= 0 ? link.Substring(0, h) : link;
            int q = page.IndexOf('?');
            if (q >= 0) page = page.Substring(0, q) + "?" + Secrets.Hidden;
            return page + (h >= 0 ? "#" + LiveViewContract.FragmentPrefix + Secrets.Hidden : "");
        }
    }
}
