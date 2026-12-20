namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.IO;
    using System.Net;

    // The update, as in LogVice 3.1.1 and 3.3.1: why a check failed, the wait GitHub asks for, the answer kept with its ETag,
    // the way around the API, and the wait for another installation with the retry on 1618.
    public static class V310UpdateTests
    {
        public static void Run()
        {
            IUpdatePrefs prefs = AppUpdate.Prefs;
            Func<string> gate = AppUpdate.Gate;
            Func<UpdateRequest, UpdateReply> send = AppUpdate.Send;
            Func<DateTime> clock = AppUpdate.UtcNow;
            string cachePath = AppUpdate.CachePath;
            try
            {
                Reasons();
                WaitTimes();
                TagsAndAssets();
                Checks();
                WaitLoop();
                Retry();
                Texts();
                Wired();
            }
            finally
            {
                AppUpdate.Prefs = prefs;
                AppUpdate.Gate = gate;
                AppUpdate.Send = send;
                AppUpdate.UtcNow = clock;
                AppUpdate.CachePath = cachePath;
            }
        }

        static readonly DateTime Noon = new DateTime(2026, 12, 17, 12, 0, 0, DateTimeKind.Utc);

        static long Epoch(DateTime utc)
        {
            return (long)(utc - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
        }

        static string LocalClock(DateTime utc)
        {
            return DateTime.SpecifyKind(utc, DateTimeKind.Utc).ToLocalTime().ToString("HH:mm", CultureInfo.InvariantCulture);
        }

        static UpdateReply Reply(int code, string reason, string body)
        {
            UpdateReply a = new UpdateReply();
            a.Status = code;
            a.Reason = reason;
            a.Body = body;
            return a;
        }

        static void Reasons()
        {
            DateTime reset = Noon.AddMinutes(42);
            UpdateReply limit = Reply(403, "rate limit exceeded", "{\"message\":\"API rate limit exceeded for 1.2.3.4.\"}");
            limit.RateRemaining = "0";
            limit.RateReset = Epoch(reset).ToString(CultureInfo.InvariantCulture);
            UpdateFailure f = UpdateReasons.ForReply(limit, Noon);
            T.Check(f.Wait && f.RetryUtc == reset && f.Text == "GitHub asked TrackVice to wait. It checks again after " + LocalClock(reset) + "." && f.Detail == "ProtocolError 403 rate limit", "403 with no calls left: a wait until the reset, in local time");
            T.Check(UpdateReasons.ForReply(Reply(403, "Forbidden", "{\"message\":\"You have exceeded a secondary rate limit.\"}"), Noon).Wait, "403 whose text mentions the rate limit is a wait");
            UpdateReply other403 = Reply(403, "Forbidden", "{\"message\":\"Blocked by the web filter\"}");
            other403.RateRemaining = "42";
            f = UpdateReasons.ForReply(other403, Noon);
            T.Check(!f.Wait && f.Text == "GitHub answered with 403 Forbidden." && f.Detail == "ProtocolError 403", "another 403 is an answer, not a wait");
            UpdateReply tooMany = Reply(429, "Too Many Requests", "");
            tooMany.RetryAfter = "120";
            f = UpdateReasons.ForReply(tooMany, Noon);
            T.Check(f.Wait && f.RetryUtc == Noon.AddSeconds(120) && f.Detail == "ProtocolError 429 rate limit", "429 with Retry-After waits that long");
            f = UpdateReasons.ForReply(Reply(429, "Too Many Requests", ""), Noon);
            T.Check(f.Wait && f.RetryUtc == Noon + UpdateReasons.DefaultWait, "429 with no time waits a default");
            f = UpdateReasons.ForReply(Reply(407, "Proxy Authentication Required", ""), Noon);
            T.Check(f.Text == "The proxy asked for a sign-in, so GitHub could not be reached." && f.Detail == "ProtocolError 407" && !f.Wait, "407: the proxy wants a sign-in");
            T.Eq("No release has been published yet.", UpdateReasons.ForReply(Reply(404, "Not Found", ""), Noon).Text, "404 stays as it was");
            T.Eq("GitHub answered with 502 Bad Gateway.", UpdateReasons.ForReply(Reply(502, "Bad Gateway", ""), Noon).Text, "another status is said with its code and reason");
            T.Eq("GitHub answered with 500 Internal Server Error.", UpdateReasons.ForReply(Reply(500, "", ""), Noon).Text, "a missing reason is filled in from the status");
            T.Eq(UpdateReasons.NotTrusted, UpdateReasons.ForStatus(WebExceptionStatus.TrustFailure).Text, "TrustFailure: not trusted");
            T.Eq(UpdateReasons.NotTrusted, UpdateReasons.ForStatus(WebExceptionStatus.SecureChannelFailure).Text, "SecureChannelFailure: not trusted");
            T.Eq("github.com could not be found. Is this PC online?", UpdateReasons.ForStatus(WebExceptionStatus.NameResolutionFailure).Text, "NameResolutionFailure: github.com not found");
            T.Eq("GitHub did not answer in time.", UpdateReasons.ForStatus(WebExceptionStatus.Timeout).Text, "Timeout: no answer in time");
            T.Check(UpdateReasons.ForStatus(WebExceptionStatus.ConnectFailure).Text == "GitHub could not be reached." && UpdateReasons.ForStatus(WebExceptionStatus.ConnectFailure).Detail == "ConnectFailure", "ConnectFailure: could not be reached, with the status as detail");
            T.Check(UpdateReasons.ForException(new IOException("x")).Detail == "IOException" && UpdateReasons.ForException(new WebException("x", WebExceptionStatus.Timeout)).Text == UpdateReasons.TimedOut, "any other failure is a plain could not be reached; a WebException is read by its status");
        }

        static void WaitTimes()
        {
            DateTime reset = Noon.AddMinutes(30);
            T.Check(UpdateReasons.ParseReset(Epoch(reset).ToString(CultureInfo.InvariantCulture), Noon) == reset, "X-RateLimit-Reset is seconds since 1970 in UTC");
            T.Check(UpdateReasons.ParseReset(null, Noon) == null && UpdateReasons.ParseReset("soon", Noon) == null && UpdateReasons.ParseReset("0", Noon) == null, "a reset that is missing or not a number is not used");
            T.Check(UpdateReasons.ParseReset(Epoch(Noon.AddDays(30)).ToString(CultureInfo.InvariantCulture), Noon) == null, "a reset a month away is not believed");
            T.Check(UpdateReasons.ParseRetryAfter("90", Noon) == Noon.AddSeconds(90) && UpdateReasons.ParseRetryAfter("abc", Noon) == null, "Retry-After in seconds");
            T.Check(UpdateReasons.ParseRetryAfter("Thu, 17 Dec 2026 12:10:00 GMT", Noon) == Noon.AddMinutes(10), "Retry-After as a date");
            T.Check(UpdateReasons.RetryAt(Epoch(reset).ToString(CultureInfo.InvariantCulture), "60", Noon) == reset, "the later of reset and Retry-After");
            T.Check(UpdateReasons.RetryAt(null, null, Noon) == Noon + UpdateReasons.DefaultWait, "no time at all gives the default wait");
            T.Check(UpdateReasons.IsRateLimit(429, null, "") && UpdateReasons.IsRateLimit(403, "0", "") && !UpdateReasons.IsRateLimit(403, "5", "denied"), "what is a rate limit");
            DateTime? until = reset;
            T.Check(UpdateReasons.ShouldSkip(until, Noon, false) && !UpdateReasons.ShouldSkip(until, Noon, true) && !UpdateReasons.ShouldSkip(until, reset.AddSeconds(1), false) && !UpdateReasons.ShouldSkip(null, Noon, false), "an automatic check waits for the reset; Check now may always try");
        }

        static void TagsAndAssets()
        {
            string url = AppUpdate.LatestPageUrl;
            T.Eq("https://github.com/Baldissera88/TrackVice/releases/latest", url, "the page of the latest release");
            T.Eq("v3.1.1", UpdateReasons.TagFromLocation(url, "https://github.com/Baldissera88/TrackVice/releases/tag/v3.1.1"), "the tag is read from the redirect");
            T.Eq("v3.2.0", UpdateReasons.TagFromLocation(url, "/Baldissera88/TrackVice/releases/tag/v3.2.0"), "a redirect with only a path is read too");
            T.Check(UpdateReasons.TagFromLocation(url, "https://github.com/Baldissera88/TrackVice/releases") == null, "no release: the redirect goes to the list");
            T.Check(UpdateReasons.TagFromLocation(url, "https://github.com/Other/TrackVice/releases/tag/v9.0.0") == null && UpdateReasons.TagFromLocation(url, "https://evil.example/Baldissera88/TrackVice/releases/tag/v9.0.0") == null && UpdateReasons.TagFromLocation(url, "http://github.com/Baldissera88/TrackVice/releases/tag/v9.0.0") == null, "another repository, host or http is not taken");
            T.Check(UpdateReasons.TagFromLocation(url, "https://github.com/Baldissera88/TrackVice/releases/tag/v1%2e0/../x") == null && UpdateReasons.TagFromLocation(url, null) == null, "a tag with a path in it, or none, is not taken");
            T.Eq("https://github.com/Baldissera88/TrackVice/releases/download/v3.1.1/TrackVice.msi", UpdateReasons.AssetUrl("v3.1.1", "TrackVice.msi"), "the address of the MSI");
            T.Eq("https://github.com/Baldissera88/TrackVice/releases/download/v3.1.1/SHA256SUMS.txt.sig", UpdateReasons.AssetUrl("v3.1.1", "SHA256SUMS.txt.sig"), "the address of the signature");
            T.Check(UpdateReasons.AssetUrl("v3.1.1", "Other.msi") == null && UpdateReasons.AssetUrl("../x", "TrackVice.msi") == null, "no address for another file or a tag with a path");
            T.Check(GitHubFiles.AllowedUrl(UpdateReasons.AssetUrl("v3.1.1", "TrackVice.msi")) && GitHubFiles.AllowedUrl(UpdateReasons.ChangelogUrl("v3.1.1")) && GitHubFiles.AllowedUrl(AppUpdate.LatestPageUrl), "the addresses of the fallback are allowed");
            T.Eq("https://raw.githubusercontent.com/Baldissera88/TrackVice/v3.1.1/CHANGELOG.md", UpdateReasons.ChangelogUrl("v3.1.1"), "the changelog at the tag");
            string notes = UpdateReasons.NotesFromChangelog("# Changelog\n\n## TrackVice 3.1.1\n\n20 December 2026.\n\n- Thing\n\n## TrackVice 3.0.0\n\n- Old\n", "3.1.1");
            T.Check(notes != null && notes.Contains("20 December 2026.") && notes.Contains("\u2022 Thing") && !notes.Contains("Old"), "the notes are the section of the changelog at the tag");
        }

        const string ApiJson = "{\"tag_name\":\"v99.0.0\",\"html_url\":\"https://github.com/Baldissera88/TrackVice/releases/tag/v99.0.0\",\"body\":\"Fixes.\",\"assets\":[{\"browser_download_url\":\"https://github.com/Baldissera88/TrackVice/releases/download/v99.0.0/TrackVice.msi\"},{\"browser_download_url\":\"https://github.com/Baldissera88/TrackVice/releases/download/v99.0.0/TrackVice.exe\"},{\"browser_download_url\":\"https://github.com/Baldissera88/TrackVice/releases/download/v99.0.0/SHA256SUMS.txt\"}]}";

        static void Checks()
        {
            string dir = Path.Combine(Path.GetTempPath(), "trackvice-updcache-" + Guid.NewGuid().ToString("N"));
            try
            {
                MemoryUpdatePrefs prefs = new MemoryUpdatePrefs();
                AppUpdate.Prefs = prefs;
                AppUpdate.Gate = delegate { return null; };
                AppUpdate.UtcNow = delegate { return Noon; };
                List<UpdateRequest> asked = new List<UpdateRequest>();

                // The answer is kept with its ETag; the next check sends it and a 304 reuses the body.
                AppUpdate.CachePath = Path.Combine(dir, "update-latest.txt");
                UpdateCache.Save(AppUpdate.CachePath, "W/\"abc\"", "Wed, 16 Dec 2026 08:00:00 GMT", ApiJson, Noon.AddHours(-3));
                UpdateCache kept = UpdateCache.Load(AppUpdate.CachePath);
                T.Check(kept != null && kept.ETag == "W/\"abc\"" && kept.Body == ApiJson && kept.SavedUtc == Noon.AddHours(-3), "the answer, its ETag and its Last-Modified are kept in a file");
                AppUpdate.Send = delegate (UpdateRequest q) { asked.Add(q); UpdateReply a = Reply(304, "Not Modified", null); a.RateRemaining = "55"; return a; };
                AppUpdateInfo r = AppUpdate.Check(false);
                T.Check(asked.Count == 1 && asked[0].Url == AppUpdate.ApiUrl && asked[0].IfNoneMatch == "W/\"abc\"" && asked[0].IfModifiedSince == "Wed, 16 Dec 2026 08:00:00 GMT", "the check sends If-None-Match and If-Modified-Since");
                T.Check(r.Error == null && r.Latest == "99.0.0" && r.Newer && r.MsiUrl != null && r.SumsUrl != null && r.CheckedUtc == Noon, "a 304 reuses the kept answer");
                T.Check(AppUpdate.LastChecked.HasValue && AppUpdate.LastFailedTry == null, "a good check is counted and clears the last failed try");

                // A 200 keeps its ETag and body; with nothing kept the check sends no ETag.
                AppUpdate.CachePath = Path.Combine(dir, "none.txt");
                asked.Clear();
                AppUpdate.Send = delegate (UpdateRequest q) { asked.Add(q); UpdateReply a = Reply(200, "OK", ApiJson); a.ETag = "\"e1\""; return a; };
                r = AppUpdate.Check(false);
                UpdateCache back = UpdateCache.Load(AppUpdate.CachePath);
                T.Check(asked.Count == 1 && asked[0].IfNoneMatch == null && r.Newer && back != null && back.ETag == "\"e1\"" && back.Body == ApiJson, "with nothing kept the check asks without an ETag, and a 200 keeps its ETag and body");
                File.Delete(AppUpdate.CachePath);
                AppUpdate.Send = delegate { return Reply(304, "Not Modified", null); };
                T.Eq("GitHub answered with 304 Not Modified.", AppUpdate.Check(true).Error, "a 304 with no kept answer is an error, not a guess");
                AppUpdate.CachePath = null;

                // Rate limit: the API says wait, the page of github.com has no answer either.
                DateTime reset = Noon.AddMinutes(42);
                AppUpdate.Send = delegate (UpdateRequest q)
                {
                    asked.Add(q);
                    if (q.Url == AppUpdate.ApiUrl)
                    {
                        UpdateReply a = Reply(403, "rate limit exceeded", "{\"message\":\"API rate limit exceeded\"}");
                        a.RateRemaining = "0";
                        a.RateReset = Epoch(reset).ToString(CultureInfo.InvariantCulture);
                        return a;
                    }
                    throw new WebException("no", WebExceptionStatus.ConnectFailure);
                };
                asked.Clear();
                r = AppUpdate.Check(false);
                T.Check(r.Wait && r.Error == UpdateReasons.WaitText(reset) && r.Detail == "ProtocolError 403 rate limit" && r.RetryUtc == reset && r.TriedUtc == Noon, "rate limited and no way around: the wait text with its time and detail");
                T.Check(AppUpdate.WaitUntil == reset && AppUpdate.LastFailedTry == Noon, "the wait and the try are remembered");
                asked.Clear();
                r = AppUpdate.Check(false);
                T.Check(asked.Count == 0 && r.Wait, "while the wait lasts an automatic check asks nobody");
                r = AppUpdate.Check(true);
                T.Check(asked.Count > 0 && asked[0].Url == AppUpdate.ApiUrl && r.Wait, "Check now tries again");
                AppUpdate.UtcNow = delegate { return reset.AddMinutes(1); };
                asked.Clear();
                AppUpdate.Send = delegate (UpdateRequest q) { asked.Add(q); return Reply(200, "OK", ApiJson); };
                r = AppUpdate.Check(false);
                T.Check(asked.Count == 1 && r.Error == null && !r.Wait && AppUpdate.WaitUntil == null, "after the reset an automatic check asks again and the wait is over");
                AppUpdate.UtcNow = delegate { return Noon; };

                // Without the API: the release page redirects to the tag.
                asked.Clear();
                AppUpdate.Send = delegate (UpdateRequest q)
                {
                    asked.Add(q);
                    if (q.Url == AppUpdate.ApiUrl)
                    {
                        UpdateReply a = Reply(403, "Forbidden", "{\"message\":\"API rate limit exceeded\"}");
                        a.RateRemaining = "0";
                        a.RateReset = Epoch(reset).ToString(CultureInfo.InvariantCulture);
                        return a;
                    }
                    if (q.Url == AppUpdate.LatestPageUrl)
                    {
                        UpdateReply a = Reply(302, "Found", null);
                        a.Location = "https://github.com/Baldissera88/TrackVice/releases/tag/v99.0.0";
                        return a;
                    }
                    if (q.Url == UpdateReasons.AssetUrl("v99.0.0", "SHA256SUMS.txt")) return Reply(302, "Found", null);
                    if (q.Url == UpdateReasons.ChangelogUrl("v99.0.0")) return Reply(200, "OK", "# Changelog\n\n## TrackVice 99.0.0\n\nA big one.\n\n- Thing\n\n## TrackVice 3.0.0\n\n- Old\n");
                    return Reply(404, "Not Found", "");
                };
                r = AppUpdate.Check(true);
                T.Check(r.Error == null && !r.Wait && r.Latest == "99.0.0" && r.Newer, "the fallback finds the tag from the redirect");
                T.Check(r.MsiUrl == "https://github.com/Baldissera88/TrackVice/releases/download/v99.0.0/TrackVice.msi" && r.SumsUrl == "https://github.com/Baldissera88/TrackVice/releases/download/v99.0.0/SHA256SUMS.txt" && r.SigUrl == null, "the fallback builds the file addresses, and has the signature only when the release has it");
                T.Check(r.Notes != null && r.Notes.Contains("A big one.") && !r.Notes.Contains("Old"), "the fallback reads the notes from the changelog at the tag");
                bool latestNoFollow = false, sumsHead = false;
                foreach (UpdateRequest q in asked)
                {
                    if (q.Url == AppUpdate.LatestPageUrl && q.NoRedirect) latestNoFollow = true;
                    if (q.Url.EndsWith("SHA256SUMS.txt") && q.Head && q.NoRedirect) sumsHead = true;
                }
                T.Check(latestNoFollow && sumsHead, "the release page is asked without following the redirect, and the checksums with HEAD");
                T.Check(AppUpdate.WaitUntil == reset, "the wait stays while only the API is limited");

                // Offline: the reason and the exact status.
                AppUpdate.Send = delegate { throw new WebException("x", WebExceptionStatus.TrustFailure); };
                r = AppUpdate.Check(true);
                T.Check(r.Error == UpdateReasons.NotTrusted && r.Detail == "TrustFailure" && !r.Wait && r.TriedUtc == Noon, "a proxy that is not trusted is said, with the status");
            }
            finally { try { Directory.Delete(dir, true); } catch (Exception) { } }
        }

        sealed class Clock
        {
            public DateTime Now0 = new DateTime(2026, 12, 20, 9, 0, 0, DateTimeKind.Utc);
            public DateTime At;
            public int Sleeps;
            public Clock() { At = Now0; }
            public DateTime Now() { return At; }
            public void Sleep(int ms) { Sleeps++; At = At.AddMilliseconds(ms); }
        }

        sealed class Held : IDisposable
        {
            public int Open, Closed;
            public IDisposable Take() { Open++; return this; }
            public void Dispose() { Closed++; }
        }

        sealed class Window : IUpdateProgress
        {
            public readonly List<string> Texts = new List<string>();
            public readonly List<string> Problems = new List<string>();
            public readonly List<string> Calls = new List<string>();
            public bool Stop, Finished;
            public void Status(string text) { Texts.Add(text); }
            public void Problem(string text) { Problems.Add(text); }
            public void Finish() { Finished = true; }
            public void AllowStop(bool on) { Calls.Add(on ? "stop-on" : "stop-off"); }
            public bool StopRequested { get { return Stop; } }
        }

        static void WaitLoop()
        {
            TimeSpan ten = TimeSpan.FromMinutes(10);
            Clock c = new Clock();
            int told = 0;
            WaitResult r = InstallerWait.Wait(delegate { return false; }, c.Now, c.Sleep, delegate { return false; }, ten, delegate { told++; });
            T.Check(r == WaitResult.Free && c.Sleeps == 0 && told == 0, "a free Windows Installer is not waited for and nothing is said");
            c = new Clock();
            int polls = 0;
            told = 0;
            r = InstallerWait.Wait(delegate { return ++polls <= 3; }, c.Now, c.Sleep, delegate { return false; }, ten, delegate { told++; });
            T.Check(r == WaitResult.Free && c.Sleeps == 3 && told == 1 && c.At == c.Now0.AddSeconds(6), "a busy one is polled every 2 seconds and the wait is announced once");
            c = new Clock();
            r = InstallerWait.Wait(delegate { return true; }, c.Now, c.Sleep, delegate { return false; }, ten, null);
            T.Check(r == WaitResult.TimedOut && c.At == c.Now0.AddMinutes(10) && c.Sleeps == 300, "a busy one for longer than 10 minutes ends the wait");
            c = new Clock();
            Clock c1 = c;
            r = InstallerWait.Wait(delegate { return true; }, c.Now, c.Sleep, delegate { return c1.Sleeps >= 5; }, ten, null);
            T.Check(r == WaitResult.Stopped && c.Sleeps == 5, "Close during the wait stops it");
            c = new Clock();
            Clock c2 = c;
            T.Check(!InstallerWait.Pause(TimeSpan.FromSeconds(30), c.Now, c.Sleep, delegate { return c2.Sleeps >= 2; }) && InstallerWait.Pause(TimeSpan.FromSeconds(30), c.Now, c.Sleep, delegate { return false; }), "a pause between tries can be stopped");
        }

        static UpdateJob Job(Clock c, Held h, Func<int> run)
        {
            string file = Path.Combine(Path.Combine(Path.GetTempPath(), "TrackVice-update-9.9.9"), "TrackVice.msi");
            UpdateJob j = new UpdateJob(new string[] { "--apply-update", "msi", file, Path.Combine(Path.GetTempPath(), "TrackVice-none", "TrackVice.exe"), "2147483000" });
            j.Now = c.Now;
            j.Sleep = c.Sleep;
            j.Hold = h.Take;
            j.RunMsi = run;
            j.StartAgain = delegate { return null; };
            return j;
        }

        static void Retry()
        {
            // Busy for a while, then free: waits, shows the wait, installs once, with the checked file held.
            Clock c = new Clock();
            Held h = new Held();
            int polls = 0, runs = 0;
            UpdateJob j = Job(c, h, delegate { runs++; return 0; });
            j.Busy = delegate { return ++polls <= 4; };
            Window ui = new Window();
            j.Run(ui);
            T.Check(runs == 1 && j.Result == 0 && h.Open == 1 && h.Closed == 1 && ui.Problems.Count == 0, "after the wait the MSI is installed once, and the checked file was held for it");
            T.Check(ui.Texts.Contains(InstallerWait.WaitText) && ui.Texts[ui.Texts.Count - 2].StartsWith("Installing TrackVice 9.9.9", StringComparison.Ordinal), "the window says it waits, then goes back to installing");
            T.Check(ui.Calls.Contains("stop-on") && ui.Calls[ui.Calls.Count - 1] == "stop-off", "Close stops the update only while it waits");

            // 1618 twice, then success: tried again at least 30 seconds apart with the same held file.
            c = new Clock();
            h = new Held();
            List<DateTime> at = new List<DateTime>();
            Clock cc = c;
            j = Job(c, h, delegate { at.Add(cc.At); return at.Count < 3 ? 1618 : 0; });
            j.Busy = delegate { return false; };
            ui = new Window();
            j.Run(ui);
            T.Check(at.Count == 3 && j.Result == 0 && (at[1] - at[0]).TotalSeconds >= 30 && (at[2] - at[1]).TotalSeconds >= 30 && h.Open == 1 && h.Closed == 1, "1618 is tried again 30 seconds later, with the same held file");

            // 1618 every time: 1 + 3 runs, then the failure.
            c = new Clock();
            h = new Held();
            runs = 0;
            j = Job(c, h, delegate { runs++; return 1618; });
            j.Busy = delegate { return false; };
            ui = new Window();
            j.Run(ui);
            T.Check(runs == 4 && j.Result == 1 && ui.Problems.Count == 1 && ui.Problems[0] == InstallerWait.BusyFailure && h.Closed == 1 && ui.Finished, "after 3 retries the failure is shown, and TrackVice starts again");

            // Busy past 10 minutes: no msiexec at all.
            c = new Clock();
            runs = 0;
            j = Job(c, new Held(), delegate { runs++; return 0; });
            j.Busy = delegate { return true; };
            ui = new Window();
            j.Run(ui);
            T.Check(runs == 0 && ui.Problems.Count == 1 && ui.Problems[0] == InstallerWait.BusyFailure && c.At == c.Now0.AddMinutes(10), "busy for 10 minutes: no install is started and the failure is shown");

            // Closed while waiting: no failure message, TrackVice starts again.
            c = new Clock();
            runs = 0;
            j = Job(c, new Held(), delegate { runs++; return 0; });
            j.Busy = delegate { return true; };
            ui = new Window();
            Clock c3 = c;
            Window w3 = ui;
            j.Sleep = delegate (int ms) { c3.Sleep(ms); if (c3.Sleeps == 3) w3.Stop = true; };
            bool started = false;
            j.StartAgain = delegate { started = true; return null; };
            j.Run(ui);
            T.Check(runs == 0 && ui.Problems.Count == 0 && j.Result == 1 && started && ui.Finished, "closing the window while waiting stops the update and starts TrackVice again");

            // Other exit codes are not tried again.
            runs = 0;
            j = Job(new Clock(), new Held(), delegate { runs++; return 1603; });
            j.Busy = delegate { return false; };
            ui = new Window();
            j.Run(ui);
            T.Check(runs == 1 && ui.Problems.Count == 1 && ui.Problems[0].Contains("1603"), "only 1618 is tried again");
        }

        static void Texts()
        {
            T.Eq("Waiting for another installation to finish\u2026", InstallerWait.WaitText, "the wait text");
            T.Check(InstallerWait.BusyFailure.StartsWith("Another installation kept Windows Installer busy for 10 minutes.", StringComparison.Ordinal), "the failure text after the retries");
            T.Check(InstallerWait.PollMs == 2000 && InstallerWait.Retries == 3 && InstallerWait.RetryGap.TotalSeconds == 30 && InstallerWait.Limit.TotalMinutes == 10, "poll every 2 s, 3 retries 30 s apart, 10 minutes");
            InstallerWait.MutexBusy();
        }

        static void Wired()
        {
            T.Check(File.ReadAllText(Path.Combine("src", "Ui.AppUpdate.cs")).Contains("}, true);"), "Check now in Settings is a manual check");
            T.Check(File.ReadAllText(Path.Combine("src", "Ui.VersionHost.cs")).Contains("Model.Manual"), "the chip's check says whether the person asked for it");
        }
    }
}
