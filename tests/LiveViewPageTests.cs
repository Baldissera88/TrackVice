namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Security.Cryptography;
    using System.Text;
    using System.Text.RegularExpressions;

    // The page built into TrackVice.exe: the file it came from, and the rules of its head and script.
    public static class LiveViewPageTests
    {
        public static void Run()
        {
            byte[] page = LiveViewPage.Embedded();
            T.Check(page != null && page.Length > 0, "page: TrackVice.live.html is embedded");
            if (page == null) return;
            string source = Path.Combine("live", "TrackVice.live.html");
            if (!File.Exists(source)) source = Path.Combine("live", "index.html");
            if (!File.Exists(source)) source = Path.Combine("src", "LiveViewPlaceholder.html");
            T.Check(Same(File.ReadAllBytes(source), page), "page: the embedded page is " + source);
            string html = Encoding.UTF8.GetString(page);
            T.Eq(LiveViewContract.PageVersion, LiveViewPage.VersionOf(page), "page: tv-page is " + LiveViewContract.PageVersion);
            T.Eq(64, LiveViewPage.Sha256(page).Length, "page: SHA-256");
            T.Check(html.StartsWith("<!DOCTYPE html>"), "page: starts with the doctype");
            T.Check(Regex.IsMatch(html, "<meta name=\"referrer\" content=\"no-referrer\">"), "page: no referrer");
            T.Check(Regex.IsMatch(html, "<meta name=\"robots\" content=\"noindex, nofollow, noarchive\">"), "page: no index");
            T.Check(html.IndexOf("<title>TrackVice Live</title>", StringComparison.Ordinal) >= 0, "page: the generic title");
            if (LiveViewPage.IsPlaceholder(page))
            {
                Console.WriteLine("  live: the page is the placeholder; live/TrackVice.live.html is not there yet");
                T.Check(html.IndexOf("<script", StringComparison.OrdinalIgnoreCase) < 0, "page: the placeholder has no script");
                return;
            }
            // The head in its order: charset, then the CSP.
            Match head = Regex.Match(html, "<head>\\s*<meta charset=\"utf-8\">\\s*<meta http-equiv=\"Content-Security-Policy\" content=\"([^\"]+)\">");
            T.Check(head.Success, "page: the CSP is the first meta after the charset");
            string csp = head.Success ? head.Groups[1].Value : "";
            foreach (string part in new string[] { "default-src 'none'", "connect-src 'self'", "img-src data:", "base-uri 'none'", "form-action 'none'", "require-trusted-types-for 'script'", "trusted-types tvlive-xml" })
                T.Check(csp.Contains(part), "page: CSP has " + part);
            MatchCollection scripts = Regex.Matches(html, "<script>([\\s\\S]*?)</script>");
            MatchCollection styles = Regex.Matches(html, "<style>([\\s\\S]*?)</style>");
            T.Eq(1, scripts.Count, "page: one inline script");
            T.Eq(1, styles.Count, "page: one inline style");
            T.Check(Regex.Matches(html, "<script").Count == 1 && html.IndexOf("<script src", StringComparison.Ordinal) < 0, "page: no other script");
            if (scripts.Count == 1) T.Check(csp.Contains("script-src 'sha256-" + Hash(scripts[0].Groups[1].Value) + "'"), "page: the script hash is in the CSP");
            if (styles.Count == 1) T.Check(csp.Contains("style-src 'sha256-" + Hash(styles[0].Groups[1].Value) + "'"), "page: the style hash is in the CSP");
            T.Check(!Regex.IsMatch(html, "https?://", RegexOptions.IgnoreCase), "page: no http:// or https:// address");
            string js = scripts.Count == 1 ? scripts[0].Groups[1].Value : "";
            foreach (string bad in new string[] { "innerHTML", "outerHTML", "insertAdjacentHTML", "document.write", "eval(", "new Function", "localStorage", "sessionStorage", "indexedDB", "document.cookie", "window.name", "setAttribute('style'", "setAttribute(\"style\"", "serviceWorker" })
                T.Check(js.IndexOf(bad, StringComparison.Ordinal) < 0, "page: no " + bad);
            T.Check(!Regex.IsMatch(js, "setTimeout\\(\\s*['\"`]"), "page: no string setTimeout");
            T.Check(!Regex.IsMatch(html, "\\son[a-z]+\\s*=\\s*[\"']", RegexOptions.IgnoreCase), "page: no inline event handlers");
            T.Check(!Regex.IsMatch(html.Replace(js, ""), "\\sstyle\\s*=", RegexOptions.IgnoreCase), "page: no style attributes");
            T.Check(html.Contains("TrackVice Live 2.8") || js.Contains("TrackVice Live 2.8") || js.Contains("TrackVice Live"), "page: the footer name");
            T.Check(page.Length <= 220 * 1024, "page: at most 220 KB: " + page.Length);
            T.Check(LiveViewSummary.Gzip(page).Length <= 60 * 1024, "page: at most 60 KB gzip");
        }

        static string Hash(string s)
        {
            using (SHA256 h = SHA256.Create()) return Convert.ToBase64String(h.ComputeHash(Encoding.UTF8.GetBytes(s)));
        }

        static bool Same(byte[] a, byte[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }
    }
}
