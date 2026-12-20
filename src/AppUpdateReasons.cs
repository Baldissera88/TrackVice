namespace TrackVice
{
    using System;
    using System.Globalization;
    using System.IO;
    using System.Net;
    using System.Text;
    using System.Text.RegularExpressions;

    // What TrackVice asks of GitHub and what comes back, so the check can be tested without a network.
    public sealed class UpdateRequest
    {
        public string Url;
        public string Accept;
        // The ETag and the Last-Modified of an earlier answer: GitHub answers 304 without counting it against the limit.
        public string IfNoneMatch;
        public string IfModifiedSince;
        // The redirect is not followed: the answer is the redirect itself.
        public bool NoRedirect;
        public bool Head;
    }

    public sealed class UpdateReply
    {
        public int Status;
        public string Reason;
        public string Body;
        public string ETag, LastModified, Location;
        public string RateRemaining, RateReset, RetryAfter;
    }

    // Why a check failed, in plain words, with the exact status for the details line.
    public sealed class UpdateFailure
    {
        public string Text;
        public string Detail;
        // GitHub asked TrackVice to wait: not an error, the check comes again after RetryUtc.
        public bool Wait;
        public DateTime RetryUtc;
    }

    // The answer of releases/latest kept on this PC with its ETag.
    public sealed class UpdateCache
    {
        public string ETag, LastModified, Body;
        public DateTime SavedUtc;

        public static UpdateCache Load(string path)
        {
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
                string all = File.ReadAllText(path, new UTF8Encoding(false));
                int split = all.IndexOf("\n\n", StringComparison.Ordinal);
                if (split < 0) return null;
                UpdateCache c = new UpdateCache();
                c.Body = all.Substring(split + 2);
                foreach (string raw in all.Substring(0, split).Split('\n'))
                {
                    string line = raw.Trim();
                    if (line.StartsWith("ETag: ", StringComparison.Ordinal)) c.ETag = line.Substring(6);
                    else if (line.StartsWith("Last-Modified: ", StringComparison.Ordinal)) c.LastModified = line.Substring(15);
                    else if (line.StartsWith("Saved: ", StringComparison.Ordinal))
                    {
                        long ticks;
                        if (long.TryParse(line.Substring(7), NumberStyles.Integer, CultureInfo.InvariantCulture, out ticks)) c.SavedUtc = new DateTime(ticks, DateTimeKind.Utc);
                    }
                }
                if (c.Body.Trim().Length == 0 || (string.IsNullOrEmpty(c.ETag) && string.IsNullOrEmpty(c.LastModified))) return null;
                return c;
            }
            catch (Exception) { return null; }
        }

        public static void Save(string path, string etag, string lastModified, string body, DateTime nowUtc)
        {
            if (string.IsNullOrEmpty(path) || string.IsNullOrEmpty(body)) return;
            etag = Clean(etag);
            lastModified = Clean(lastModified);
            if (etag.Length == 0 && lastModified.Length == 0) return;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                string text = "ETag: " + etag + "\nLast-Modified: " + lastModified + "\nSaved: " + nowUtc.Ticks.ToString(CultureInfo.InvariantCulture) + "\n\n" + body;
                File.WriteAllText(path, text, new UTF8Encoding(false));
            }
            catch (Exception) { }
        }

        static string Clean(string s)
        {
            return (s ?? "").Replace("\r", "").Replace("\n", "").Trim();
        }
    }

    public static class UpdateReasons
    {
        public const string NoRelease = "No release has been published yet.";
        public const string NotReached = "GitHub could not be reached.";
        public const string ProxySignIn = "The proxy asked for a sign-in, so GitHub could not be reached.";
        public const string NotTrusted = "The connection to GitHub was not trusted. A proxy that inspects HTTPS may be in the way.";
        public const string NotFound = "github.com could not be found. Is this PC online?";
        public const string TimedOut = "GitHub did not answer in time.";

        // When GitHub gives no time, TrackVice waits this long.
        public static readonly TimeSpan DefaultWait = TimeSpan.FromMinutes(15);
        // A longer time than this in a header is not believed.
        public static readonly TimeSpan LongestWait = TimeSpan.FromHours(24);

        // "10:42" in local time.
        public static string Clock(DateTime utc)
        {
            DateTime u = DateTime.SpecifyKind(utc, DateTimeKind.Utc);
            return u.ToLocalTime().ToString("HH:mm", CultureInfo.InvariantCulture);
        }

        public static string WaitText(DateTime retryUtc)
        {
            return "GitHub asked TrackVice to wait. It checks again after " + Clock(retryUtc) + ".";
        }

        // X-RateLimit-Reset: seconds since 1970 (UTC). Null when it is missing or makes no sense.
        public static DateTime? ParseReset(string header, DateTime nowUtc)
        {
            long secs;
            if (string.IsNullOrEmpty(header) || !long.TryParse(header.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out secs) || secs <= 0 || secs > 253402300799L) return null;
            DateTime t = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(secs);
            return t - nowUtc > LongestWait ? (DateTime?)null : t;
        }

        // Retry-After: a number of seconds, or a date.
        public static DateTime? ParseRetryAfter(string header, DateTime nowUtc)
        {
            if (string.IsNullOrEmpty(header)) return null;
            string h = header.Trim();
            long secs;
            DateTime t;
            if (long.TryParse(h, NumberStyles.Integer, CultureInfo.InvariantCulture, out secs))
            {
                if (secs < 0 || secs > 86400 * 2) return null;
                t = nowUtc.AddSeconds(secs);
            }
            else if (DateTime.TryParse(h, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out t)) t = DateTime.SpecifyKind(t, DateTimeKind.Utc);
            else return null;
            return t - nowUtc > LongestWait ? (DateTime?)null : t;
        }

        // True for a limit of GitHub: 429, or 403 with no calls left or a body that says so.
        public static bool IsRateLimit(int code, string remaining, string body)
        {
            if (code == 429) return true;
            if (code != 403) return false;
            if (remaining != null && remaining.Trim() == "0") return true;
            return (body ?? "").IndexOf("rate limit", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        // The time of the next try: the later of Retry-After and X-RateLimit-Reset, or a default when GitHub gives none.
        public static DateTime RetryAt(string reset, string retryAfter, DateTime nowUtc)
        {
            DateTime? a = ParseReset(reset, nowUtc), b = ParseRetryAfter(retryAfter, nowUtc);
            DateTime t = nowUtc + DefaultWait;
            bool any = false;
            if (a.HasValue) { t = a.Value; any = true; }
            if (b.HasValue && (!any || b.Value > t)) { t = b.Value; any = true; }
            return any && t > nowUtc ? t : nowUtc + DefaultWait;
        }

        // Automatic checks wait for the time GitHub gave; Check now may always try.
        public static bool ShouldSkip(DateTime? waitUntilUtc, DateTime nowUtc, bool manual)
        {
            return !manual && waitUntilUtc.HasValue && nowUtc < waitUntilUtc.Value;
        }

        public static UpdateFailure ForReply(UpdateReply a, DateTime nowUtc)
        {
            int code = a.Status;
            UpdateFailure f = new UpdateFailure();
            string head = "ProtocolError " + code.ToString(CultureInfo.InvariantCulture);
            if (code == 404) { f.Text = NoRelease; f.Detail = head; return f; }
            if (IsRateLimit(code, a.RateRemaining, a.Body))
            {
                f.Wait = true;
                f.RetryUtc = RetryAt(a.RateReset, a.RetryAfter, nowUtc);
                f.Text = WaitText(f.RetryUtc);
                f.Detail = head + " rate limit";
                return f;
            }
            if (code == 407) { f.Text = ProxySignIn; f.Detail = head; return f; }
            string reason = (a.Reason ?? "").Trim();
            if (reason.Length == 0) reason = Enum.IsDefined(typeof(HttpStatusCode), code) ? Regex.Replace(((HttpStatusCode)code).ToString(), "(?<=[a-z])(?=[A-Z])", " ") : "";
            f.Text = "GitHub answered with " + code.ToString(CultureInfo.InvariantCulture) + (reason.Length > 0 ? " " + reason : "") + ".";
            f.Detail = head;
            return f;
        }

        public static UpdateFailure ForStatus(WebExceptionStatus status)
        {
            UpdateFailure f = new UpdateFailure();
            f.Detail = status.ToString();
            switch (status)
            {
                case WebExceptionStatus.TrustFailure:
                case WebExceptionStatus.SecureChannelFailure: f.Text = NotTrusted; break;
                case WebExceptionStatus.NameResolutionFailure:
                case WebExceptionStatus.ProxyNameResolutionFailure: f.Text = NotFound; break;
                case WebExceptionStatus.Timeout: f.Text = TimedOut; break;
                default: f.Text = NotReached; break;
            }
            return f;
        }

        public static UpdateFailure ForException(Exception ex)
        {
            WebException we = ex as WebException;
            if (we != null) return ForStatus(we.Status);
            UpdateFailure f = new UpdateFailure();
            f.Text = NotReached;
            f.Detail = ex == null ? "Error" : ex.GetType().Name;
            return f;
        }

        static readonly Regex RxTagPart = new Regex("\\A[A-Za-z0-9][A-Za-z0-9._+-]{0,63}\\z", RegexOptions.CultureInvariant);

        public static bool IsTag(string tag)
        {
            return tag != null && RxTagPart.IsMatch(tag) && tag.IndexOf("..", StringComparison.Ordinal) < 0;
        }

        // github.com/<repo>/releases/latest answers with a redirect to .../releases/tag/vX.Y.Z. Returns the tag, or null for any other
        // address (no release: the redirect goes to .../releases).
        public static string TagFromLocation(string requestUrl, string location)
        {
            if (string.IsNullOrEmpty(location) || location.IndexOf('%') >= 0 || location.IndexOf("..", StringComparison.Ordinal) >= 0) return null;
            try
            {
                Uri u;
                if (!Uri.TryCreate(new Uri(requestUrl), location.Trim(), out u)) return null;
                if (!GitHubFiles.AllowedUrl(u.AbsoluteUri) || u.Host.ToLowerInvariant() != "github.com") return null;
                string prefix = "/" + AppUpdate.Repo + "/releases/tag/";
                string path = u.AbsolutePath;
                if (!path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return null;
                string tag = path.Substring(prefix.Length);
                return IsTag(tag) ? tag : null;
            }
            catch (Exception) { return null; }
        }

        // The address of a release file by its tag, or null for a tag or a name that is not one of TrackVice's.
        public static string AssetUrl(string tag, string name)
        {
            if (!IsTag(tag)) return null;
            if (name != AppUpdate.MsiName && name != AppUpdate.ExeName && name != AppUpdate.SumsName && name != ReleaseSignature.SigName) return null;
            return AppUpdate.ReleasesUrl + "/download/" + tag + "/" + name;
        }

        // The notes of one version from CHANGELOG.md, as the release page shows them: the date, then the items. Null when it has none.
        public static string NotesFromChangelog(string markdown, string version)
        {
            foreach (ChangelogSection sec in Changelog.Parse(markdown, null))
            {
                if (sec.Version != version) continue;
                StringBuilder b = new StringBuilder();
                if (!string.IsNullOrEmpty(sec.Date)) b.Append(sec.Date).Append("\n\n");
                foreach (string item in sec.Items) b.Append("\u2022 ").Append(item).Append('\n');
                string notes = b.ToString().Trim();
                return notes.Length == 0 ? null : notes;
            }
            return null;
        }

        public static string ChangelogUrl(string tag)
        {
            return IsTag(tag) ? "https://raw.githubusercontent.com/" + AppUpdate.Repo + "/" + tag + "/CHANGELOG.md" : null;
        }
    }
}
