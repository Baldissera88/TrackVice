namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.IO;
    using System.Net;
    using System.Text;
    using System.Text.RegularExpressions;
    using System.Threading;
    using Microsoft.Win32;

    // What GitHub says about the latest release of TrackVice.
    public sealed class AppUpdateInfo
    {
        public string Latest;
        public string Url;
        public bool Newer;
        public bool Prerelease;
        public string Error;
        public string MsiUrl;
        public string ExeUrl;
        public string SumsUrl;
        // SHA256SUMS.txt.sig, the signature of SHA256SUMS.txt with the release key, when the release has one.
        public string SigUrl;
        public string Notes;
        public DateTime CheckedUtc;
        // For a failed check: the exact reason for Settings (such as "ProtocolError 403 rate limit"), when TrackVice tried,
        // and whether GitHub only asked it to wait (Wait, with the time of the next try in RetryUtc), which is not an error.
        public string Detail;
        public DateTime TriedUtc;
        public bool Wait;
        public DateTime RetryUtc;

        // An MSI install takes the MSI, a copy run from a folder the exe. Both need SHA256SUMS.txt, and its signature
        // when this TrackVice has a release key.
        public bool CanInstallWith(bool installed)
        {
            return Newer && SumsUrl != null && (SigUrl != null || !ReleaseSignature.Configured) && (installed ? MsiUrl != null : ExeUrl != null);
        }

        public bool CanInstall
        {
            get { return CanInstallWith(AppUpdate.IsInstalled); }
        }
    }

    // What Install does for a release: install it, or open its page. Note is shown beside the answer.
    public sealed class InstallChoice
    {
        public AppUpdateInfo Info;
        public bool Install;
        public string Note = "";
    }

    // Where the update settings are kept: the user's TrackVice settings in the app, a dictionary in the tests.
    public interface IUpdatePrefs
    {
        string Get(string name);
        // Null removes it.
        void Set(string name, string value);
    }

    public sealed class MemoryUpdatePrefs : IUpdatePrefs
    {
        public readonly Dictionary<string, string> Values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public string Get(string name)
        {
            string v;
            return Values.TryGetValue(name, out v) ? v : null;
        }

        public void Set(string name, string value)
        {
            if (value == null) Values.Remove(name);
            else Values[name] = value;
        }
    }

    // What decides whether TrackVice may ask GitHub for updates. Each one, when true, stops every check and download.
    public sealed class UpdateContext
    {
        // False for the command line, the agent and the task sequence agent.
        public bool Window;
        public bool Screenshot;
        public bool WinPE;
        public bool System;
        // Windows setup or the Enrollment Status Page runs on this device, or the user is defaultuser0.
        public bool Oobe;
        public bool TaskSequence;
        // Not used by the update gate: following a deployment never blocks a check or an install. Other gates read it.
        public bool Deploying;
        public bool Policy;
    }

    public static class UpdateGate
    {
        public const string PolicyKey = @"HKLM\SOFTWARE\Policies\TrackVice";
        public const string PolicyValue = "DisableUpdateCheck";
        public const string NoWindow = "TrackVice checks for updates only when it runs with its window, not on the command line or as the agent.";

        // Null when TrackVice may check, otherwise why not.
        public static string Reason(UpdateContext c)
        {
            if (c == null || !c.Window) return NoWindow;
            if (c.Screenshot) return "No update check while TrackVice takes a screenshot.";
            if (c.WinPE) return "No update check in Windows PE.";
            if (c.System) return "No update check while TrackVice runs as SYSTEM.";
            if (c.TaskSequence) return "No update check while a task sequence runs on this device.";
            if (c.Oobe) return "No update check while Windows setup or the Enrollment Status Page runs on this device.";
            if (c.Policy) return "Your organization has turned this off with the policy value " + PolicyValue + ".";
            return null;
        }

        // Null when TrackVice may install an update now, otherwise why not. Only a real deployment on this device stops it.
        public static string InstallReason(UpdateContext c)
        {
            if (c == null || !c.Window) return NoWindow;
            if (c.WinPE) return "It is not installed in Windows PE.";
            if (c.System) return "It is not installed while TrackVice runs as SYSTEM.";
            if (c.TaskSequence) return "It is not installed while a task sequence runs on this device.";
            if (c.Oobe) return "It is not installed while Windows setup or the Enrollment Status Page runs on this device.";
            if (c.Policy) return "Your organization has turned updates off with the policy value " + PolicyValue + ".";
            return null;
        }

        // Reads the parts of the context that come from the device itself.
        public static void ReadDevice(UpdateContext c, IRegSource reg, string user, bool system, bool tsRunning)
        {
            c.System = system;
            c.TaskSequence = tsRunning;
            c.WinPE = Has(reg.SubKeys(@"HKLM\SYSTEM\CurrentControlSet\Control"), "MiniNT");
            c.Oobe = On(reg, @"HKLM\SYSTEM\Setup", "OOBEInProgress") || On(reg, @"HKLM\SYSTEM\Setup", "SystemSetupInProgress")
                || (user ?? "").StartsWith("defaultuser", StringComparison.OrdinalIgnoreCase);
            c.Policy = On(reg, PolicyKey, PolicyValue);
        }

        public static bool BlockedByPolicy(IRegSource reg)
        {
            return On(reg, PolicyKey, PolicyValue);
        }

        // An ESP or task sequence item that is not finished and was heard from in the last 12 hours.
        public static bool Deploying(Session s, DateTime nowUtc)
        {
            if (s == null) return false;
            foreach (Item i in s.Items)
            {
                string p = i.PhaseKey ?? "";
                if (!p.StartsWith("esp:") && !p.StartsWith("ts:") && p != "intune:autopilot" && !p.StartsWith("intune:esp")) continue;
                if (States.IsFinal(i.State)) continue;
                DateTime last = i.LastUtc > i.StateUtc ? i.LastUtc : i.StateUtc;
                if (nowUtc - last < TimeSpan.FromHours(12)) return true;
            }
            return false;
        }

        static bool On(IRegSource reg, string path, string name)
        {
            RegValue v = reg.Get(path, name);
            long n;
            return v != null && long.TryParse((v.Data ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out n) && n != 0;
        }

        static bool Has(string[] names, string name)
        {
            foreach (string n in names) if (string.Equals(n, name, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }
    }

    // Updates TrackVice itself from its GitHub releases, as LogVice does.
    public static class AppUpdate
    {
        public const string Repo = "Baldissera88/TrackVice";
        public const string ReleasesUrl = "https://github.com/" + Repo + "/releases";
        public const string ApiUrl = "https://api.github.com/repos/" + Repo + "/releases/latest";
        public const string MsiName = "TrackVice.msi";
        public const string ExeName = "TrackVice.exe";
        public const string SumsName = "SHA256SUMS.txt";
        // The files SHA256SUMS.txt lists in every release.
        public static readonly string[] Released = { MsiName, ExeName, "Install-TrackViceAgent.ps1", "Install-TrackViceAgent-Links.ps1", "New-TrackViceCustomer.ps1" };

        public static IUpdatePrefs Prefs = new MemoryUpdatePrefs();

        // Says why no check or download may happen now, or null. Unless the window sets it, nothing may happen.
        public static Func<string> Gate = delegate { return UpdateGate.NoWindow; };

        // Reads a URL as text, for the download counts. Replaced in the tests.
        public static Func<string, string> Fetch = FetchText;

        // Asks GitHub for the update check. Throws a WebException when there is no answer at all. Replaced in the tests.
        public static Func<UpdateRequest, UpdateReply> Send = SendRequest;

        // The clock. Replaced in the tests.
        public static Func<DateTime> UtcNow = delegate { return DateTime.UtcNow; };

        // The page that redirects to the latest release; it does not use the API, so it is not counted against its limit.
        public const string LatestPageUrl = ReleasesUrl + "/latest";

        public static bool HandedOff;

        public static string Blocked
        {
            get
            {
                try
                {
                    Func<string> g = Gate;
                    return g == null ? UpdateGate.NoWindow : g();
                }
                catch (Exception) { return UpdateGate.NoWindow; }
            }
        }

        public static bool Enabled
        {
            get { return Prefs.Get("UpdateCheck") != "0"; }
            set { Prefs.Set("UpdateCheck", value ? null : "0"); }
        }

        public static DateTime? LastChecked
        {
            get
            {
                long ticks;
                string s = Prefs.Get("UpdateChecked");
                if (string.IsNullOrEmpty(s) || !long.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out ticks)) return null;
                try { return new DateTime(ticks, DateTimeKind.Utc); }
                catch (ArgumentException) { return null; }
            }
        }

        // The first check comes this long after the window is shown (at once, also when a check of an earlier start was
        // recent), then one every CheckEvery while TrackVice stays open. The version card runs them (VersionCardModel).
        public static readonly TimeSpan FirstCheckAfter = TimeSpan.Zero;
        public static readonly TimeSpan CheckEvery = TimeSpan.FromHours(6);

        // Given to the new TrackVice after an update, so it follows this device again and turns Watch on.
        public const string ResumeWatchArg = "--resume-watch";

        public static bool IsResumeWatch(string arg)
        {
            return string.Equals(arg, ResumeWatchArg, StringComparison.OrdinalIgnoreCase);
        }

        // What the new TrackVice opens: the saved session or folder of a file or folder session, or the watch switch for a live one.
        // The path is made full, since the new TrackVice starts in another folder and reads a leading "-" as a switch.
        public static string[] ReopenArgs(string mode, string sourcePath, bool watching)
        {
            if ((mode == Modes.File || mode == Modes.Folder) && !string.IsNullOrEmpty(sourcePath))
            {
                string full = sourcePath;
                bool drive = full.Length >= 2 && full[1] == ':';
                bool absolute = (drive && full.Length >= 3 && (full[2] == '\\' || full[2] == '/')) || full.StartsWith("\\\\", StringComparison.Ordinal);
                if (!absolute && (drive || !Path.IsPathRooted(full)))
                {
                    try { full = Path.GetFullPath(full); }
                    catch (Exception) { return null; }
                }
                return new string[] { full };
            }
            if (mode == Modes.Live && watching) return new string[] { ResumeWatchArg };
            return null;
        }

        // What Install does with a release that was found. A release whose files were not attached yet when it was checked is
        // looked at again, once, with check (no cache). The new answer replaces the old one only when it is a newer release
        // without an error. Still without its files: the release page, with a note. A failed look keeps the old answer.
        public static InstallChoice ResolveForInstall(AppUpdateInfo found, bool msi, Func<AppUpdateInfo> check)
        {
            InstallChoice c = new InstallChoice();
            c.Info = found;
            if (found == null) return c;
            if (found.CanInstallWith(msi)) { c.Install = true; return c; }
            AppUpdateInfo again = null;
            try { again = check == null ? null : check(); }
            catch (Exception) { again = null; }
            if (again == null || again.Error != null)
            {
                c.Note = Txt.Sentences("The release could not be looked at again" + (again != null && again.Error != null ? ": " + again.Error.TrimEnd('.') : ""), "Download from the release page");
                return c;
            }
            if (again.Newer) c.Info = again;
            if (c.Info.CanInstallWith(msi)) { c.Install = true; return c; }
            c.Note = "The files of " + c.Info.Latest + " are not attached yet. Try again in a few minutes, or download from the release page.";
            return c;
        }

        // manual: Check now, or a look before Update. An automatic check keeps still while GitHub has asked TrackVice to wait.
        public static void CheckAsync(Action<AppUpdateInfo> done, bool manual)
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                AppUpdateInfo r = Check(manual);
                if (done != null) done(r);
            });
        }

        // Where the answer of releases/latest is kept with its ETag. Null: nowhere. Replaced in the tests.
        public static string CachePath = DefaultCachePath();

        static string DefaultCachePath()
        {
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            return string.IsNullOrEmpty(local) ? null : Path.Combine(Path.Combine(local, "TrackVice"), "update-latest.txt");
        }

        static DateTime? ReadTicks(string name)
        {
            long ticks;
            string s = Prefs.Get(name);
            if (string.IsNullOrEmpty(s) || !long.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out ticks)) return null;
            try { return new DateTime(ticks, DateTimeKind.Utc); }
            catch (ArgumentException) { return null; }
        }

        static void WriteTicks(string name, DateTime? value)
        {
            Prefs.Set(name, value.HasValue ? value.Value.Ticks.ToString(CultureInfo.InvariantCulture) : null);
        }

        // Until when GitHub has asked TrackVice to wait, or null.
        public static DateTime? WaitUntil
        {
            get { return ReadTicks("UpdateWaitUntil"); }
            set { WriteTicks("UpdateWaitUntil", value); }
        }

        // When the last check failed, the time of that try; null when the last try worked.
        public static DateTime? LastFailedTry
        {
            get { return ReadTicks("UpdateTried"); }
            set { WriteTicks("UpdateTried", value); }
        }

        public static AppUpdateInfo Check()
        {
            return Check(true);
        }

        public static AppUpdateInfo Check(bool manual)
        {
            AppUpdateInfo r = new AppUpdateInfo();
            string blocked = Blocked;
            if (blocked != null) { r.Error = blocked; return r; }
            DateTime now = UtcNow();
            DateTime? until = WaitUntil;
            if (UpdateReasons.ShouldSkip(until, now, manual))
            {
                // No call to GitHub: the answer kept from the last one when there is one, otherwise the wait.
                UpdateCache kept = UpdateCache.Load(CachePath);
                if (kept != null)
                {
                    Parse(kept.Body, Program.Version, r);
                    r.CheckedUtc = kept.SavedUtc;
                    if (r.Error == null) return r;
                    r = new AppUpdateInfo();
                }
                r.Wait = true;
                r.RetryUtc = until.Value;
                r.Error = UpdateReasons.WaitText(until.Value);
                r.Detail = "Waiting until " + UpdateReasons.Clock(until.Value);
                return r;
            }
            UpdateFailure f;
            int code = 0;
            try
            {
                UpdateCache cache = UpdateCache.Load(CachePath);
                UpdateRequest q = new UpdateRequest();
                q.Url = ApiUrl;
                q.Accept = "application/vnd.github+json";
                if (cache != null) { q.IfNoneMatch = cache.ETag; q.IfModifiedSince = cache.LastModified; }
                UpdateReply a = Send(q);
                if (a.Status == 200 || (a.Status == 304 && cache != null))
                {
                    string json = a.Status == 200 ? a.Body : cache.Body;
                    if (a.Status == 200) UpdateCache.Save(CachePath, a.ETag, a.LastModified, json, now);
                    else UpdateCache.Save(CachePath, cache.ETag, cache.LastModified, json, now);
                    // With no call left, the next try waits for the reset; otherwise an old wait is over.
                    if (a.RateRemaining != null && a.RateRemaining.Trim() == "0") WaitUntil = UpdateReasons.RetryAt(a.RateReset, a.RetryAfter, now);
                    else if (WaitUntil.HasValue) WaitUntil = null;
                    Parse(json, Program.Version, r);
                    r.CheckedUtc = now;
                    if (r.Error != null) { RecordTry(r, now); return r; }
                    RecordChecked(r);
                    return r;
                }
                code = a.Status;
                f = UpdateReasons.ForReply(a, now);
            }
            catch (WebException ex) { f = UpdateReasons.ForException(ex); }
            catch (Exception ex) { f = UpdateReasons.ForException(ex); }
            if (f.Wait) WaitUntil = f.RetryUtc;
            if (code == 403 || code == 429)
            {
                // The API is limited or blocked: the release page of github.com says the same without it.
                AppUpdateInfo alt = CheckPages(now);
                if (alt != null && (alt.Error == null || alt.Latest != null)) return alt;
            }
            r.Error = f.Text;
            r.Detail = f.Detail;
            r.Wait = f.Wait;
            r.RetryUtc = f.RetryUtc;
            RecordTry(r, now);
            return r;
        }

        static void RecordChecked(AppUpdateInfo r)
        {
            Prefs.Set("UpdateChecked", r.CheckedUtc.Ticks.ToString(CultureInfo.InvariantCulture));
            LastFailedTry = null;
        }

        static void RecordTry(AppUpdateInfo r, DateTime now)
        {
            r.TriedUtc = now;
            LastFailedTry = now;
        }

        // The latest release without the API: github.com/<repo>/releases/latest redirects to the tag, and the files of a
        // release have fixed addresses. Pre-releases do not come through it. Null when it does not work either.
        static AppUpdateInfo CheckPages(DateTime now)
        {
            try
            {
                UpdateRequest q = new UpdateRequest();
                q.Url = LatestPageUrl;
                q.Accept = "text/html";
                q.NoRedirect = true;
                UpdateReply a = Send(q);
                if (a.Status < 300 || a.Status > 399) return null;
                string tag = UpdateReasons.TagFromLocation(LatestPageUrl, a.Location);
                if (tag == null) return null;
                AppUpdateInfo r = new AppUpdateInfo();
                r.Latest = tag.TrimStart('v', 'V');
                r.Url = ReleasesUrl + "/tag/" + tag;
                r.Prerelease = r.Latest.IndexOf('-') >= 0;
                r.Newer = !r.Prerelease && IsNewer(r.Latest, Program.Version);
                r.MsiUrl = UpdateReasons.AssetUrl(tag, MsiName);
                r.ExeUrl = UpdateReasons.AssetUrl(tag, ExeName);
                if (r.Newer)
                {
                    // SHA256SUMS.txt (and its signature) are added last: a release without them is still being published.
                    r.SumsUrl = Exists(UpdateReasons.AssetUrl(tag, SumsName));
                    r.SigUrl = Exists(UpdateReasons.AssetUrl(tag, ReleaseSignature.SigName));
                    r.Notes = NotesFromChangelog(tag, r.Latest);
                }
                r.CheckedUtc = now;
                r.Detail = "github.com";
                RecordChecked(r);
                return r;
            }
            catch (Exception) { return null; }
        }

        // The address when the file is there (a HEAD that is not an error), otherwise null.
        static string Exists(string url)
        {
            if (url == null) return null;
            UpdateRequest h = new UpdateRequest();
            h.Url = url;
            h.Head = true;
            h.NoRedirect = true;
            UpdateReply s = Send(h);
            return s.Status >= 200 && s.Status < 400 ? url : null;
        }

        // The section of this version in CHANGELOG.md at its tag, or null: the release page has the notes then.
        static string NotesFromChangelog(string tag, string version)
        {
            try
            {
                UpdateRequest n = new UpdateRequest();
                n.Url = UpdateReasons.ChangelogUrl(tag);
                UpdateReply a = Send(n);
                if (a.Status != 200 || string.IsNullOrEmpty(a.Body)) return null;
                string notes = UpdateReasons.NotesFromChangelog(a.Body, version);
                if (string.IsNullOrEmpty(notes)) return null;
                return notes.Length > MaxNotes ? notes.Substring(0, MaxNotes) : notes;
            }
            catch (Exception) { return null; }
        }

        static readonly Regex RxTag = new Regex("\"tag_name\"\\s*:\\s*\"([^\"]+)\"");
        static readonly Regex RxUrl = new Regex("\"html_url\"\\s*:\\s*\"(https://github\\.com/" + Regex.Escape(Repo) + "/releases/tag/[^\"]+)\"", RegexOptions.IgnoreCase);
        static readonly Regex RxPre = new Regex("\"prerelease\"\\s*:\\s*true");
        static readonly Regex RxDraft = new Regex("\"draft\"\\s*:\\s*true");
        static readonly Regex RxBody = new Regex("\"body\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");

        // Reads a reply of releases/latest. Only assets of this repository's own releases are taken.
        public static void Parse(string json, string current, AppUpdateInfo r)
        {
            json = json ?? "";
            Match tag = RxTag.Match(json);
            if (!tag.Success) { r.Error = "GitHub returned no version."; return; }
            r.Latest = tag.Groups[1].Value.Trim().TrimStart('v', 'V');
            Match url = RxUrl.Match(json);
            r.Url = url.Success ? LaunchGuard.WebLinkOr(url.Groups[1].Value, ReleasesUrl) : ReleasesUrl;
            // releases/latest skips pre-releases and drafts; a tag like 1.3.0-beta is not offered either.
            r.Prerelease = RxPre.IsMatch(json) || RxDraft.IsMatch(json) || r.Latest.IndexOf('-') >= 0;
            r.Newer = !r.Prerelease && IsNewer(r.Latest, current);
            Dictionary<string, GitHubAsset> assets = GitHubFiles.Assets(json, Repo, new string[] { MsiName, ExeName, SumsName, ReleaseSignature.SigName });
            GitHubAsset a;
            if (assets.TryGetValue(MsiName, out a)) r.MsiUrl = a.Url;
            if (assets.TryGetValue(ExeName, out a)) r.ExeUrl = a.Url;
            if (assets.TryGetValue(SumsName, out a)) r.SumsUrl = a.Url;
            if (assets.TryGetValue(ReleaseSignature.SigName, out a)) r.SigUrl = a.Url;
            Match body = RxBody.Match(json);
            if (body.Success)
            {
                string notes = Txt.Clean(NotesText(JsonString(body.Groups[1].Value)), MaxNotes + 1, true);
                r.Notes = notes;
            }
        }

        // The most of the release notes the question before an install shows.
        public const int MaxNotes = 6000;

        // The version an install was started for, kept until TrackVice opens again.
        public const string ExpectedPref = "UpdateExpected";

        // After an install, at the next start: what to say when TrackVice is still older than the version that was
        // installed. Null when it is that version or newer, or when no install was started. The usual cause is a
        // release that holds the files of an older version: the checksums match, so nothing else notices.
        public static string NotInstalled(string expected, string running)
        {
            if (string.IsNullOrEmpty(expected) || string.IsNullOrEmpty(running)) return null;
            if (!IsNewer(expected, running)) return null;
            return "TrackVice " + expected + " was installed, but this is still TrackVice " + running + ".\r\n\r\n"
                + "Most likely the release " + expected + " on GitHub holds the files of an older version: TrackVice.msi, TrackVice.exe and SHA256SUMS.txt belong together, so the check of the download finds nothing wrong. "
                + "It can also be that the installer was stopped, or that this TrackVice is not the installed one.";
        }

        public static bool IsNewer(string latest, string current)
        {
            if (!SemVer.IsValid(latest) || !SemVer.IsValid(current)) return false;
            return SemVer.Compare(latest, current) > 0;
        }

        public static string JsonString(string s)
        {
            StringBuilder sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c != '\\' || i + 1 >= s.Length) { sb.Append(c); continue; }
                char n = s[++i];
                int code;
                switch (n)
                {
                    case 'n': sb.Append('\n'); break;
                    case 'r': sb.Append('\r'); break;
                    case 't': sb.Append('\t'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'u':
                        if (i + 4 < s.Length && int.TryParse(s.Substring(i + 1, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out code))
                        {
                            sb.Append((char)code);
                            i += 4;
                        }
                        else sb.Append(n);
                        break;
                    default: sb.Append(n); break;
                }
            }
            return sb.ToString();
        }

        // The release notes as plain lines: the changelog part, without the table of files that release.ps1 adds.
        public static string NotesText(string md)
        {
            StringBuilder sb = new StringBuilder();
            foreach (string raw in (md ?? "").Replace("\r\n", "\n").Split('\n'))
            {
                string line = raw.TrimEnd();
                if (line.StartsWith("### Files")) break;
                if (line.StartsWith("|")) continue;
                line = line.Replace("**", "").Replace("`", "");
                if (line.StartsWith("#")) line = line.TrimStart('#').Trim();
                if (line.StartsWith("- ") || line.StartsWith("* ")) line = "• " + line.Substring(2);
                if (line.Length == 0 && (sb.Length == 0 || sb.ToString().EndsWith("\n\n"))) continue;
                sb.Append(line).Append('\n');
            }
            return sb.ToString().Trim();
        }

        static string FetchText(string url)
        {
            return GitHubFiles.FetchText(url);
        }

        static UpdateReply SendRequest(UpdateRequest q)
        {
            string url = q.Url;
            for (int hop = 0; hop <= GitHubFiles.MaxRedirects; hop++)
            {
                HttpWebRequest req = GitHubFiles.Request(url, 10000);
                if (q.Accept != null) req.Accept = q.Accept;
                if (q.Head) req.Method = "HEAD";
                if (!string.IsNullOrEmpty(q.IfNoneMatch)) req.Headers[HttpRequestHeader.IfNoneMatch] = q.IfNoneMatch;
                DateTime since;
                if (!string.IsNullOrEmpty(q.IfModifiedSince) && DateTime.TryParse(q.IfModifiedSince, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out since)) req.IfModifiedSince = since;
                HttpWebResponse resp;
                try { resp = (HttpWebResponse)req.GetResponse(); }
                catch (WebException ex)
                {
                    resp = ex.Response as HttpWebResponse;
                    if (resp == null) throw;
                }
                using (resp)
                {
                    UpdateReply a = new UpdateReply();
                    a.Status = (int)resp.StatusCode;
                    a.Reason = resp.StatusDescription;
                    a.ETag = resp.Headers["ETag"];
                    a.LastModified = resp.Headers["Last-Modified"];
                    a.Location = resp.Headers["Location"];
                    a.RateRemaining = resp.Headers["X-RateLimit-Remaining"];
                    a.RateReset = resp.Headers["X-RateLimit-Reset"];
                    a.RetryAfter = resp.Headers["Retry-After"];
                    if (a.Status >= 300 && a.Status <= 399 && a.Status != 304)
                    {
                        if (q.NoRedirect) return a;
                        url = GitHubFiles.NextUrl(url, a.Location);
                        continue;
                    }
                    if (!q.Head && a.Status != 304)
                    {
                        try
                        {
                            using (Stream s = resp.GetResponseStream()) a.Body = GitHubFiles.ReadText(s, a.Status == 200 ? GitHubFiles.MaxText : 65536);
                        }
                        catch (Exception) { if (a.Status == 200) throw; }
                    }
                    return a;
                }
            }
            throw new WebException("GitHub sent too many redirects.");
        }

        static void Download(string url, string path, Action<int> progress)
        {
            int last = -1;
            GitHubFiles.Download(url, path, delegate (long done, long length)
            {
                if (progress == null || length <= 0) return;
                int pct = (int)Math.Min(100, done * 100 / length);
                if (pct != last) { last = pct; progress(pct); }
            }, null);
        }

        // The hash SHA256SUMS.txt gives for file, in lower case, or null. Lines are "<hash>  <file>" as sha256sum writes them.
        public static string ExpectedHash(string sums, string file)
        {
            foreach (string raw in (sums ?? "").Split('\n'))
            {
                string line = raw.Trim();
                int sp = line.IndexOf(' ');
                if (sp != 64 || !IsHex(line.Substring(0, 64))) continue;
                string name = line.Substring(sp).Trim().TrimStart('*');
                if (string.Equals(name, file, StringComparison.OrdinalIgnoreCase)) return line.Substring(0, 64).ToLowerInvariant();
            }
            return null;
        }

        // SHA256SUMS.txt lists a few files in a few hundred bytes. A larger one is not read.
        public const long MaxSums = 64 * 1024;

        public static string ReadSums(string path)
        {
            if (new FileInfo(path).Length > MaxSums) throw new InvalidOperationException(SumsName + " in the release is larger than expected, so nothing was installed.");
            return File.ReadAllText(path);
        }

        static bool IsHex(string s)
        {
            foreach (char c in s)
                if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F'))) return false;
            return true;
        }

        // Writes the lines of SHA256SUMS.txt for the files, in the order given.
        public static string Sums(IEnumerable<string> paths)
        {
            StringBuilder sb = new StringBuilder();
            foreach (string p in paths) sb.Append(FileHash(p)).Append("  ").Append(Path.GetFileName(p)).Append('\n');
            return sb.ToString();
        }

        public static string FileHash(string path)
        {
            return AgentUpdate.Sha256OfFile(path).ToLowerInvariant();
        }

        // True when the file has the hash SHA256SUMS.txt gives for name.
        public static bool Matches(string sums, string name, string file)
        {
            string want = ExpectedHash(sums, name);
            return want != null && File.Exists(file) && FileHash(file) == want;
        }

        // A folder only this user can write: under %LOCALAPPDATA%, made new for each download.
        public static string UpdatesRoot
        {
            get
            {
                string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                if (string.IsNullOrEmpty(local)) local = Path.GetTempPath();
                return Path.Combine(Path.Combine(local, "TrackVice"), "Updates");
            }
        }

        public const string FolderPrefix = "TrackVice-update-";

        public static string NewWorkFolder(string root, string version)
        {
            string safe = Regex.Replace(version ?? "", "[^0-9A-Za-z.\\-]", "");
            string dir = Path.Combine(root, FolderPrefix + safe);
            if (Directory.Exists(dir))
            {
                try { Directory.Delete(dir, true); }
                catch (Exception) { dir = Path.Combine(root, FolderPrefix + safe + "-" + DateTime.UtcNow.Ticks.ToString(CultureInfo.InvariantCulture)); }
            }
            Directory.CreateDirectory(dir);
            return dir;
        }

        // The version in a work folder's name, or null.
        public static string FolderVersion(string file)
        {
            string folder = Path.GetFileName(Path.GetDirectoryName(file ?? "") ?? "") ?? "";
            if (!folder.StartsWith(FolderPrefix, StringComparison.OrdinalIgnoreCase)) return null;
            string v = folder.Substring(FolderPrefix.Length);
            int dash = v.IndexOf('-');
            return dash > 0 && v.Length - dash > 12 ? v.Substring(0, dash) : v;
        }

        public static bool IsInstalled
        {
            get
            {
                try
                {
                    string dir;
                    using (RegistryKey b = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                    using (RegistryKey k = b.OpenSubKey(@"SOFTWARE\TrackVice"))
                        dir = k != null ? k.GetValue("InstallDir") as string : null;
                    return SameFolder(dir, Path.GetDirectoryName(Program.Location));
                }
                catch (Exception) { return false; }
            }
        }

        public static bool SameFolder(string a, string b)
        {
            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return false;
            try { return string.Equals(Path.GetFullPath(a).TrimEnd('\\', '/'), Path.GetFullPath(b).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase); }
            catch (Exception) { return false; }
        }

        // Downloads SHA256SUMS.txt and the MSI or exe to a new folder and checks the hash. Returns the checked file.
        public static string Prepare(AppUpdateInfo r, Action<int> progress)
        {
            string hash;
            return Prepare(r, progress, out hash);
        }

        // The same, and gives the hash the file was checked against, for the helper to check it again before it installs.
        public static string Prepare(AppUpdateInfo r, Action<int> progress, out string hash)
        {
            hash = null;
            string blocked = Blocked;
            if (blocked != null) throw new InvalidOperationException(blocked);
            bool msi = IsInstalled;
            string url = msi ? r.MsiUrl : r.ExeUrl;
            string name = msi ? MsiName : ExeName;
            if (url == null || r.SumsUrl == null) throw new InvalidOperationException("This release has no " + (url == null ? name : SumsName) + " to install automatically. Download it from the release page.");
            string dir = UpdateFolder.New(r.Latest);
            string sumsPath = Path.Combine(dir, SumsName);
            string file = Path.Combine(dir, name);
            Download(r.SumsUrl, sumsPath, null);
            string sums = SignedSums(ReadCapped(sumsPath, MaxSums, SumsName), SignatureOf(r, dir), r.Latest);
            if (ExpectedHash(sums, name) == null) throw new InvalidOperationException(SumsName + " in the release does not list " + name + ".");
            Download(url, file, progress);
            if (!Matches(sums, name, file))
            {
                try { File.Delete(file); } catch (Exception) { }
                throw new InvalidOperationException("The downloaded " + name + " does not match its checksum, so it was not installed. Try again later, or download it from the release page.");
            }
            hash = ExpectedHash(sums, name);
            return file;
        }

        // The signature of the release, downloaded to dir, or null when this TrackVice has no release key or the release
        // has no signature.
        static byte[] SignatureOf(AppUpdateInfo r, string dir)
        {
            if (!ReleaseSignature.Configured || r.SigUrl == null) return null;
            string sigPath = Path.Combine(dir, ReleaseSignature.SigName);
            Download(r.SigUrl, sigPath, null);
            return ReadCapped(sigPath, ReleaseSignature.MaxSigBytes, ReleaseSignature.SigName);
        }

        static byte[] ReadCapped(string path, long max, string name)
        {
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                if (fs.Length > max) throw new InvalidOperationException(name + " in the release is larger than expected, so nothing was installed.");
                byte[] b = new byte[fs.Length];
                int at = 0, n;
                while (at < b.Length && (n = fs.Read(b, at, b.Length - at)) > 0) at += n;
                if (at != b.Length) throw new InvalidOperationException(name + " in the release could not be read, so nothing was installed.");
                return b;
            }
        }

        // The text of SHA256SUMS.txt, read once: the bytes that are checked against the signature are the bytes the
        // hashes are taken from. With a release key in this TrackVice the list must carry its signature and name the
        // version that is installed, since the hashes are only as good as the list, and the list only as good as the
        // GitHub account that uploaded it. Without a key nothing is asked, as before. Throws with the reason for the user.
        public static string SignedSums(byte[] sums, byte[] sig, string version)
        {
            if (sums == null) throw new InvalidOperationException(SumsName + " in the release could not be read, so nothing was installed.");
            string problem = ReleaseSignature.Problem(sums, sig, version);
            if (problem != null) throw new InvalidOperationException(problem);
            // Without a key the list is read as before; with one, as the check read it.
            if (!ReleaseSignature.Configured) using (StreamReader r = new StreamReader(new MemoryStream(sums), new UTF8Encoding(false), true)) return r.ReadToEnd();
            string text = ReleaseSignature.Text(sums);
            if (text == null) throw new InvalidOperationException(SumsName + " in the release is not UTF-8 text, so nothing was installed.");
            return text;
        }

        // The arguments for the helper: --apply-update msi|exe[:<sha256>] "<file>" "<target>" <pid> ["<path to open>"].
        // The helper is a copy of this same exe, so both ends always agree on this form. Each value is quoted so that it
        // comes back as the one argument it was.
        public static string HelperArgs(string file, string target, int pid, string[] reopen)
        {
            return HelperArgs(file, null, target, pid, reopen);
        }

        public static string HelperArgs(string file, string hash, string target, int pid, string[] reopen)
        {
            bool msi = file.EndsWith(".msi", StringComparison.OrdinalIgnoreCase);
            StringBuilder a = new StringBuilder();
            a.Append("--apply-update ").Append(msi ? "msi" : "exe");
            if (hash != null && hash.Length == 64 && IsHex(hash)) a.Append(':').Append(hash.ToLowerInvariant());
            a.Append(' ').Append(LogViceLink.Quote(file));
            a.Append(' ').Append(LogViceLink.Quote(target));
            a.Append(' ').Append(pid.ToString(CultureInfo.InvariantCulture));
            if (reopen != null)
                foreach (string p in reopen)
                    if (!string.IsNullOrEmpty(p)) a.Append(' ').Append(LogViceLink.Quote(TrimFolder(p)));
            return a.ToString();
        }

        // A folder without its last backslash, but a drive root stays "C:\", which "C:" would not mean.
        static string TrimFolder(string p)
        {
            string t = p.TrimEnd('\\');
            return t.Length == 0 || t.EndsWith(":", StringComparison.Ordinal) ? p : t;
        }

        // Opens the file so that it cannot be changed while it is used, after checking it still has the hash it was
        // checked against when it was downloaded. The folder is often the user's, so anything running as the user could
        // otherwise swap it before Windows asks for administrator rights to install it.
        public static FileStream OpenChecked(string file, string hash)
        {
            if (hash == null || hash.Length != 64 || !IsHex(hash)) throw new InvalidOperationException("The update has no checksum to check it against, so it was not installed.");
            FileStream fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
            try
            {
                string got;
                using (System.Security.Cryptography.SHA256 h = System.Security.Cryptography.SHA256.Create())
                    got = BitConverter.ToString(h.ComputeHash(fs)).Replace("-", "");
                if (!string.Equals(got, hash, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("The downloaded " + Path.GetFileName(file) + " was changed after it was checked, so it was not installed.");
                fs.Position = 0;
                return fs;
            }
            catch
            {
                fs.Dispose();
                throw;
            }
        }

        // Starts a copy of this exe from the work folder as the helper. It closes TrackVice, installs and starts it again.
        // hash is the one Prepare checked the file against; the helper checks it again before it installs.
        public static void Launch(string file, string hash, string[] reopen)
        {
            bool msi = file.EndsWith(".msi", StringComparison.OrdinalIgnoreCase);
            string dir = Path.GetDirectoryName(file);
            UpdateFolder.Require(dir);
            string helper = Path.Combine(dir, "TrackVice-updater.exe");
            File.Copy(Program.Location, helper, true);
            System.Diagnostics.ProcessStartInfo psi = new System.Diagnostics.ProcessStartInfo(helper, HelperArgs(file, hash, Program.Location, System.Diagnostics.Process.GetCurrentProcess().Id, reopen));
            psi.UseShellExecute = false;
            psi.WorkingDirectory = dir;
            try
            {
                System.Diagnostics.Process.Start(psi);
            }
            catch (Exception)
            {
                if (!msi) throw;
                // Without the helper nothing holds the file while msiexec runs, so it is at least checked again first.
                using (FileStream held = OpenChecked(file, hash)) { }
                System.Diagnostics.ProcessStartInfo inst = new System.Diagnostics.ProcessStartInfo(
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "msiexec.exe"),
                    "/i " + LogViceLink.Quote(file) + " /qn /norestart QUIETCLOSE=1");
                inst.UseShellExecute = true;
                inst.Verb = "runas";
                System.Diagnostics.Process.Start(inst);
            }
        }

        // Removes work folders of earlier updates, but not the one this copy runs from, nor one just made.
        public static void CleanUp()
        {
            try
            {
                if (UpdateFolder.Elevated())
                {
                    UpdateFolder.CleanUpAdmin(Path.GetDirectoryName(Program.Location), DateTime.UtcNow);
                    return;
                }
                string root = UpdatesRoot;
                if (!Directory.Exists(root)) return;
                string mine = Path.GetDirectoryName(Program.Location) ?? "";
                foreach (string d in Directory.GetDirectories(root, FolderPrefix + "*"))
                {
                    if (mine.StartsWith(d, StringComparison.OrdinalIgnoreCase)) continue;
                    if (DateTime.UtcNow - Directory.GetLastWriteTimeUtc(d) < TimeSpan.FromMinutes(10)) continue;
                    try { Directory.Delete(d, true); } catch (Exception) { }
                }
            }
            catch (Exception) { }
        }
    }

    // What the helper window shows while it works.
    public interface IUpdateProgress
    {
        void Status(string text);
        void Problem(string text);
        void Finish();
        // While TrackVice waits for another installation, Close in the window stops the update instead of being ignored.
        void AllowStop(bool on);
        bool StopRequested { get; }
    }

    // The helper started with --apply-update: waits for TrackVice to close, installs the MSI or replaces the exe, and starts TrackVice again.
    public sealed class UpdateJob
    {
        readonly bool msi;
        readonly string file, target, hash;
        readonly int pid;
        readonly string[] reopen;
        public readonly string Version;
        public int Result = 1;
        // The wait for Windows Installer and the run of msiexec, replaced in the tests. Hold keeps the checked MSI open.
        public Func<bool> Busy = InstallerWait.MutexBusy;
        public Func<DateTime> Now = delegate { return DateTime.UtcNow; };
        public Action<int> Sleep = delegate (int ms) { Thread.Sleep(ms); };
        public TimeSpan WaitLimit = InstallerWait.Limit, RetryGap = InstallerWait.RetryGap;
        public Func<IDisposable> Hold;
        public Func<int> RunMsi;
        // Starts TrackVice again: null when it started, else what to say. Replaced in the tests.
        public Func<string> StartAgain;
        IUpdateProgress progress;

        public UpdateJob(string[] args)
        {
            // "msi" or "exe", then ":" and the hash the file was checked against.
            string kind = args[1] ?? "";
            int colon = kind.IndexOf(':');
            if (colon >= 0) { hash = kind.Substring(colon + 1); kind = kind.Substring(0, colon); }
            msi = kind == "msi";
            file = args[2];
            target = args[3];
            int.TryParse(args[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out pid);
            reopen = new string[Math.Max(0, args.Length - 5)];
            Array.Copy(args, 5, reopen, 0, reopen.Length);
            Version = AppUpdate.FolderVersion(file);
            Hold = delegate { return AppUpdate.OpenChecked(file, hash); };
            RunMsi = StartMsiexec;
            StartAgain = StartTrackVice;
        }

        string StartTrackVice()
        {
            try
            {
                StringBuilder a = new StringBuilder();
                foreach (string p in reopen) if (!string.IsNullOrEmpty(p)) a.Append(' ').Append(LogViceLink.Quote(p));
                System.Diagnostics.ProcessStartInfo start = new System.Diagnostics.ProcessStartInfo(target, a.ToString().Trim());
                start.UseShellExecute = false;
                start.WorkingDirectory = Path.GetDirectoryName(target);
                System.Diagnostics.Process.Start(start);
                return null;
            }
            catch (Exception ex) { return "TrackVice could not start again: " + ex.Message; }
        }

        public void Run(IUpdateProgress ui)
        {
            progress = ui;
            string problem = null;
            try
            {
                ui.Status("Waiting for TrackVice to close…");
                System.Diagnostics.Process parent = null;
                try { parent = System.Diagnostics.Process.GetProcessById(pid); } catch (Exception) { }
                if (parent != null)
                    using (parent)
                    {
                        bool gone = false;
                        try { gone = parent.WaitForExit(15000); } catch (Exception) { gone = true; }
                        if (!gone)
                        {
                            ui.Status("TrackVice is still open. Closing it…");
                            CloseOrKill(parent);
                        }
                    }
                CloseOthers();
                if (msi)
                {
                    ui.Status(InstallingText());
                    problem = InstallMsi();
                }
                else
                {
                    ui.Status("Replacing TrackVice.exe…");
                    problem = ReplaceExe();
                }
            }
            catch (Exception ex) { problem = "The update stopped: " + ex.Message; }
            // A stop in the window is the person's choice: no message, TrackVice just starts again.
            bool stopped = ui.StopRequested;
            if (problem != null && !stopped) ui.Problem(problem);
            ui.Status("Starting TrackVice…");
            string again = StartAgain();
            if (again != null) ui.Problem(again);
            Result = problem == null && !stopped ? 0 : 1;
            ui.Finish();
        }

        // Other windows of the same TrackVice.exe, which would keep the file in use. The agent runs a copy elsewhere and is left alone.
        void CloseOthers()
        {
            string name = Path.GetFileNameWithoutExtension(target);
            string full = Path.GetFullPath(target);
            System.Diagnostics.Process[] all;
            try { all = System.Diagnostics.Process.GetProcessesByName(name); }
            catch (Exception) { return; }
            int self = System.Diagnostics.Process.GetCurrentProcess().Id;
            foreach (System.Diagnostics.Process p in all)
                using (p)
                {
                    if (p.Id == self) continue;
                    string path = null;
                    try { path = p.MainModule.FileName; } catch (Exception) { }
                    if (path == null || !string.Equals(Path.GetFullPath(path), full, StringComparison.OrdinalIgnoreCase)) continue;
                    CloseOrKill(p);
                }
        }

        static void CloseOrKill(System.Diagnostics.Process p)
        {
            try { if (p.HasExited) return; } catch (Exception) { return; }
            try { p.CloseMainWindow(); } catch (Exception) { }
            try { if (p.WaitForExit(8000)) return; } catch (Exception) { return; }
            try
            {
                p.Kill();
                p.WaitForExit(5000);
            }
            catch (Exception) { }
        }

        string InstallingText()
        {
            return "Installing TrackVice" + (Version != null ? " " + Version : "") + ". Windows asks for administrator rights.";
        }

        // The text of a Windows Installer exit code, or null when it went well (0, restart needed, restart started).
        public static string ExitProblem(int code, string log)
        {
            if (code == 1618) return "Another installation is running. Try again when it has finished.";
            if (code != 0 && code != 3010 && code != 1641)
                return "The installation ended with code " + code + ". The installer log is " + log + ".";
            return null;
        }

        bool Stop()
        {
            return progress != null && progress.StopRequested;
        }

        void Show(string text)
        {
            if (progress != null) progress.Status(text);
        }

        // Waits while another installation runs. Shows the wait while it lasts.
        WaitResult WaitForInstaller(out bool shown)
        {
            bool told = false;
            WaitResult w = InstallerWait.Wait(Busy, Now, Sleep, Stop, WaitLimit, delegate
            {
                told = true;
                if (progress != null) progress.AllowStop(true);
                Show(InstallerWait.WaitText);
            });
            shown = told;
            return w;
        }

        string Ended(string text)
        {
            if (progress != null) progress.AllowStop(false);
            return text;
        }

        // Waits while another installation runs, then runs msiexec. On 1618 it waits again and tries again, up to Retries times,
        // RetryGap apart. The MSI stays open and checked through all of it, so the one that was checked is the one installed.
        string InstallMsi()
        {
            string log = Path.Combine(Path.GetDirectoryName(file), "install.log");
            try
            {
                using (IDisposable held = Hold())
                {
                    for (int attempt = 0; ; attempt++)
                    {
                        bool shown;
                        WaitResult w = WaitForInstaller(out shown);
                        if (w == WaitResult.Stopped) return Ended(InstallerWait.StoppedText);
                        if (w == WaitResult.TimedOut) return Ended(InstallerWait.BusyFailure);
                        if (shown)
                        {
                            if (progress != null) progress.AllowStop(false);
                            Show(InstallingText());
                        }
                        int code = RunMsi();
                        if (code != 1618) return ExitProblem(code, log);
                        if (attempt >= InstallerWait.Retries) return Ended(InstallerWait.BusyFailure);
                        if (progress != null) progress.AllowStop(true);
                        Show(InstallerWait.WaitText);
                        if (!InstallerWait.Pause(RetryGap, Now, Sleep, Stop)) return Ended(InstallerWait.StoppedText);
                    }
                }
            }
            catch (System.ComponentModel.Win32Exception ex)
            {
                return ex.NativeErrorCode == 1223 ? "The update was not installed, because administrator rights were not given." : "The installer could not start: " + ex.Message;
            }
        }

        // /qn: Windows Installer shows no window of its own, so the only window is this helper. QUIETCLOSE=1: TrackVice is
        // closed by the helper already, and the MSI then skips its own step for that, which opens a console window.
        int StartMsiexec()
        {
            string log = Path.Combine(Path.GetDirectoryName(file), "install.log");
            System.Diagnostics.ProcessStartInfo psi = new System.Diagnostics.ProcessStartInfo(
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "msiexec.exe"),
                "/i " + LogViceLink.Quote(file) + " /qn /norestart QUIETCLOSE=1 /l*v " + LogViceLink.Quote(log));
            psi.UseShellExecute = true;
            psi.Verb = "runas";
            using (System.Diagnostics.Process p = System.Diagnostics.Process.Start(psi))
            {
                p.WaitForExit();
                return p.ExitCode;
            }
        }

        string ReplaceExe()
        {
            Exception last = null;
            using (FileStream held = AppUpdate.OpenChecked(file, hash))
            for (int i = 0; i < 20; i++)
            {
                try
                {
                    File.Copy(file, target, true);
                    return null;
                }
                catch (Exception ex)
                {
                    last = ex;
                    Thread.Sleep(500);
                }
            }
            return "TrackVice could not replace " + target + ": " + last.Message + "\r\n\r\nThe new version is in " + file + ". Copy it there yourself.";
        }
    }
}
