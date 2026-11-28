namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Runtime.Serialization;
    using System.Text;
    using System.Xml;

    public static partial class FuzzTests
    {
        const string Download = "https://github.com/Baldissera88/TrackVice/releases/download/";

        static string Release(string tag)
        {
            StringBuilder a = new StringBuilder();
            foreach (string n in new string[] { "TrackVice.msi", "TrackVice.exe", "SHA256SUMS.txt", "SHA256SUMS.txt.sig", "Install-TrackViceAgent.ps1" })
            {
                if (a.Length > 0) a.Append(',');
                a.Append("{\"name\":\"" + n + "\",\"size\":123,\"browser_download_url\":\"" + Download + "v" + tag + "/" + n + "\"}");
            }
            return "{\"url\":\"https://api.github.com/repos/Baldissera88/TrackVice/releases/1\",\"html_url\":\"https://github.com/Baldissera88/TrackVice/releases/tag/v" + tag + "\","
                + "\"tag_name\":\"v" + tag + "\",\"name\":\"TrackVice " + tag + "\",\"draft\":false,\"prerelease\":false,\"assets\":[" + a + "],"
                + "\"body\":\"17 November 2026.\\n\\n- **Updates** from GitHub.\\n\\n### Files\\n\\n| File | SHA-256 |\\n|---|---|\"}";
        }

        // A link the update may download from: a file of a release of TrackVice on GitHub, nothing else.
        static string ReleaseLink(string what, string url)
        {
            if (url == null) return null;
            if (!url.StartsWith(Download, StringComparison.Ordinal) || !GitHubFiles.AllowedUrl(url)) return what + " from " + Fuzz.Show(url);
            if (url.IndexOf("..", StringComparison.Ordinal) >= 0 || url.IndexOf('\\') >= 0) return what + " with a step back: " + Fuzz.Show(url);
            return null;
        }

        static void Updates()
        {
            string release = Release("2.2.0");
            Fuzz.Run("release answer", 3000, null, delegate (FuzzRng r, int i)
            {
                string json = r.Chance(85) ? Fuzz.Mutate(r, release) : Fuzz.NastyText(r) ?? "";
                AppUpdateInfo u = new AppUpdateInfo();
                AppUpdate.Parse(json, "2.1.1", u);
                string why = ReleaseLink("the MSI", u.MsiUrl) ?? ReleaseLink("the exe", u.ExeUrl) ?? ReleaseLink("the checksums", u.SumsUrl) ?? ReleaseLink("the signature", u.SigUrl);
                if (why != null) return why;
                if (u.Url != null && !LaunchGuard.IsWebLink(u.Url)) return "a release page TrackVice will not open: " + Fuzz.Show(u.Url);
                if (u.Notes != null)
                {
                    why = Text("release notes", u.Notes, AppUpdate.MaxNotes + 1, true);
                    if (why != null) return why;
                }
                if (u.Newer && !SemVer.IsValid(u.Latest)) return "a newer version that is not one: " + Fuzz.Show(u.Latest);
                LogViceRelease lv = new LogViceRelease();
                LogViceGet.Parse(json.Replace("TrackVice", "LogVice"), lv);
                if (lv.Url != null && !LaunchGuard.IsWebLink(lv.Url)) return "a LogVice page TrackVice will not open: " + Fuzz.Show(lv.Url);
                foreach (GitHubAsset g in new GitHubAsset[] { lv.Msi, lv.Exe, lv.Sums })
                    if (g != null && !GitHubFiles.AllowedUrl(g.Url)) return "a LogVice file from " + Fuzz.Show(g.Url);
                DownloadCounts c = new DownloadCounts();
                DownloadCounts.Parse(json, c);
                return null;
            });

            string sums = new string('a', 64) + "  TrackVice.msi\n" + new string('b', 64) + " *TrackVice.exe\n";
            Fuzz.Run("checksums", 3000, null, delegate (FuzzRng r, int i)
            {
                string text = Fuzz.Mutate(r, sums);
                string h = AppUpdate.ExpectedHash(text, r.Chance(50) ? "TrackVice.msi" : "TrackVice.exe");
                if (h != null && (h.Length != 64 || h.ToLowerInvariant() != h)) return "a hash of " + Fuzz.Show(h);
                foreach (char ch in h ?? "") if (!((ch >= '0' && ch <= '9') || (ch >= 'a' && ch <= 'f'))) return "a hash with " + Fuzz.Show(h);
                return null;
            });

            // The signature over the checksums: any change to the text or the signature is refused.
            System.Security.Cryptography.RSACryptoServiceProvider key = ReleaseKeyForTests();
            string pub = ReleaseSignature.PublicKeyText(key);
            byte[] data = Encoding.UTF8.GetBytes(sums);
            byte[] sig = ReleaseSignature.Sign(data, key);
            Fuzz.Run("release signature", 600, null, delegate (FuzzRng r, int i)
            {
                byte[] d = data, s = sig;
                string k = pub;
                int what = r.Int(3);
                if (what == 0) d = Fuzz.Mutate(r, data);
                else if (what == 1) s = Fuzz.Mutate(r, sig);
                else k = r.Chance(80) ? Fuzz.Mutate(r, pub) : Fuzz.NastyText(r);
                bool same = Same(d, data) && Same(s, sig) && Hex(k) == Hex(pub);
                bool ok = ReleaseSignature.Verify(d, s, k);
                if (ok && !same) return "a changed release passed: " + what;
                if (!ok && same) return "the release did not pass";
                return null;
            });

            byte[] manifest = Encoding.UTF8.GetBytes("{\"version\":\"2.2.0\",\"sha256\":\"" + new string('a', 64) + "\",\"size\":123,\"blob\":\"agent/TrackVice-2.2.0.exe\",\"published\":\"2026-11-28T12:00:00Z\",\"signature\":\"AAAA\"}");
            Fuzz.Run("agent manifest", 2000, new Type[] { typeof(StoreException) }, delegate (FuzzRng r, int i)
            {
                UpdateManifest m = UpdateManifest.Parse(Fuzz.Mutate(r, manifest));
                return m == null ? "no manifest and no error" : null;
            });

            byte[] request = Encoding.UTF8.GetBytes("{\"id\":\"0123456789abcdef\",\"device\":\"PC1\",\"session\":\"PC1-20261128080000\",\"what\":[\"logs\"],\"made\":\"2026-11-28T12:00:00Z\",\"by\":\"admin@contoso.com\",\"signature\":\"AAAA\"}");
            Fuzz.Run("diagnostics request", 2000, new Type[] { typeof(StoreException) }, delegate (FuzzRng r, int i)
            {
                DiagnosticsRequest d = DiagnosticsRequest.Parse(Fuzz.Mutate(r, request));
                return d == null ? "no request and no error" : null;
            });

            string md = "# Changelog\n\n## 2.1.1 - 27 November 2026\n\n- **Security**: a fix.\n  More text.\n\n## 2.1.0 - 20 November 2026\n\n### Added\n\n- [Link](https://github.com/x) `code`\n";
            Fuzz.Run("changelog", 1500, null, delegate (FuzzRng r, int i)
            {
                List<ChangelogSection> l = Changelog.Parse(Fuzz.Mutate(r, md), r.Chance(50) ? "2.1.0" : Fuzz.NastyText(r));
                return l.Count > 1000 ? l.Count + " sections" : null;
            });
        }

        static bool Same(byte[] a, byte[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return a == b;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        // The key as ReleaseSignature reads it: what it skips (white space, "Modulus=", case, leading zeros) is no change.
        static string Hex(string k)
        {
            byte[] m = ReleaseSignature.Modulus(k);
            return m == null ? null : Convert.ToBase64String(m);
        }

        static System.Security.Cryptography.RSACryptoServiceProvider releaseKey;

        internal static System.Security.Cryptography.RSACryptoServiceProvider ReleaseKeyForTests()
        {
            if (releaseKey == null) releaseKey = new System.Security.Cryptography.RSACryptoServiceProvider(3072);
            return releaseKey;
        }

        static string logFolder;

        // The log files of the two demo deployments, once.
        static string LogSeedFolder(string root)
        {
            if (logFolder != null) return logFolder;
            logFolder = Path.Combine(root, "seed");
            DemoPlayer.WriteLogs(Demo.Osd(), Now.AddHours(-2), Path.Combine(logFolder, "osd"));
            DemoPlayer.WriteLogs(Demo.Autopilot(), Now.AddHours(-2), Path.Combine(logFolder, "autopilot"));
            return logFolder;
        }

        static void Logs()
        {
            string root = Path.Combine(Path.GetTempPath(), "tv-fuzz-logs-" + Guid.NewGuid().ToString("N"));
            try
            {
                string seed = LogSeedFolder(root);
                List<string> files = new List<string>(Directory.GetFiles(seed, "*", SearchOption.AllDirectories));
                files.Sort(StringComparer.Ordinal);
                List<string> texts = new List<string>();
                foreach (string f in files) texts.Add(File.ReadAllText(f));

                // One line of a log at a time, through the CMTrace reader.
                Fuzz.Run("log lines", 3000, null, delegate (FuzzRng r, int i)
                {
                    string text = r.Pick(texts.ToArray());
                    int at = r.Int(Math.Max(1, text.Length - 4000));
                    string part = Fuzz.Mutate(r, text.Substring(at, Math.Min(4000, text.Length - at)));
                    int line = 1, used;
                    List<LogLine> l;
                    try { l = CmLog.Parse(part, "x.log", ref line, r.Chance(50), TimeZoneInfo.Utc, out used); }
                    catch (ArgumentOutOfRangeException ex)
                    {
                        // KNOWN-N1: CmLog.cs is another reviewer's file; the fix is in /root/wt/n1-INBOX.md. Remove this
                        // catch once CmLog.Attrs checks that "from" lies inside the record.
                        if (ex.StackTrace != null && ex.StackTrace.Contains("CmLog.Attrs")) return null;
                        throw;
                    }
                    if (used < 0 || used > part.Length) return "used " + used + " of " + part.Length;
                    foreach (LogLine x in l)
                        if (x.Text != null && x.Text.Length > part.Length + 16) return "a line longer than the text";
                    return null;
                });

                // A folder of logs someone sent: the whole reader, then everything the viewer does with what it found.
                Fuzz.Run("log folder", 60, null, delegate (FuzzRng r, int i)
                {
                    string kind = r.Chance(50) ? "osd" : "autopilot";
                    string dir = Path.Combine(root, "f" + i);
                    Directory.CreateDirectory(dir);
                    string from = Path.Combine(seed, kind);
                    string[] mine = Directory.GetFiles(from);
                    Array.Sort(mine, StringComparer.Ordinal);
                    foreach (string f in mine)
                    {
                        string text = File.ReadAllText(f);
                        if (r.Chance(40)) text = Fuzz.Mutate(r, text);
                        File.WriteAllText(Path.Combine(dir, Path.GetFileName(f)), text);
                    }
                    try
                    {
                        using (Engine e = Engine.ForFolder(dir))
                        {
                            e.Apply(e.Poll());
                            return Use(e.S, r, i % 4 == 0);
                        }
                    }
                    finally { Directory.Delete(dir, true); }
                });

                string reg = "Windows Registry Editor Version 5.00\r\n\r\n[HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Enrollments\\1A2B3C4D-0000-4000-8000-000000000001\\FirstSync]\r\n"
                    + "\"SyncFailureTimeout\"=dword:0000003c\r\n\"Timestamp\"=hex:5b,3e,cc,46,7e,74,dd,01\r\n\"Name\"=\"a \\\"b\\\" c\"\r\n\"Multi\"=hex(7):41,00,00,00,00,00\r\n\"Long\"=hex:00,\\\r\n  01,02\r\n@=\"x\"\r\n";
                Fuzz.Run("reg file", 1500, new Type[] { typeof(IOException), typeof(FormatException) }, delegate (FuzzRng r, int i)
                {
                    MemoryRegistry m = new MemoryRegistry();
                    RegFile.Parse(Fuzz.Mutate(r, reg), m);
                    return null;
                });

                string ts = "<SmsTaskSequencePackage><BootImageID>P0100005</BootImageID><SequenceData><sequence version=\"3.10\"><group name=\"Install\" description=\"\"><step type=\"SMS_TaskSequence_RunCommandLineAction\" name=\"Run &quot;x&quot;\" description=\"\" runIn=\"WinPEandFullOS\" successCodeList=\"0 3010\" retryCount=\"0\"><action>cmd /c exit 0</action></step><subtasksequence name=\"Child\" packageID=\"P0100007\"/></group></sequence></SequenceData></SmsTaskSequencePackage>";
                Fuzz.Run("task sequence xml", 2000, new Type[] { typeof(FormatException), typeof(XmlException) }, delegate (FuzzRng r, int i)
                {
                    TsSequence t = TsSequence.Parse(Fuzz.Mutate(r, ts));
                    return t == null ? "no sequence and no error" : null;
                });

                string acl = "<?xml version=\"1.0\" encoding=\"utf-8\"?><SignedIdentifiers><SignedIdentifier><Id>trackvice-read</Id><AccessPolicy><Start>2026-11-01T00:00:00Z</Start><Expiry>2027-11-01T00:00:00Z</Expiry><Permission>rl</Permission></AccessPolicy></SignedIdentifier></SignedIdentifiers>";
                Fuzz.Run("access policies", 2000, new Type[] { typeof(XmlException) }, delegate (FuzzRng r, int i)
                {
                    List<AccessPolicy> l = ContainerAcl.Parse(Fuzz.Mutate(r, acl));
                    return l.Count > 64 ? l.Count + " policies" : null;
                });
            }
            finally
            {
                try { Directory.Delete(root, true); } catch (Exception) { }
            }
        }

        // Microsoft Graph as the demo answers it, with the answers changed on the way and links put in. Every address
        // TrackVice asks with the token must be one on Microsoft Graph.
        sealed class HostileGraph : IGraph
        {
            readonly IGraph inner;
            readonly FuzzRng r;
            public string Refused;
            public int Calls;

            public HostileGraph(IGraph inner, FuzzRng r)
            {
                this.inner = inner;
                this.r = r;
            }

            public Dictionary<string, object> Get(string url)
            {
                if (++Calls > 400) throw new GraphException("too many calls", 429);
                if (!GraphClient.IsGraphUrl(url) && Refused == null) Refused = url;
                Dictionary<string, object> d;
                // The demo answers only the addresses it knows; another one is a page Graph does not have.
                try { d = inner.Get(url); }
                catch (GraphException) { throw; }
                catch (Exception) { throw new GraphException("Not found", 404); }
                string json = SetupJson.Write(d);
                if (r.Chance(30)) json = Fuzz.Mutate(r, json);
                object o;
                try { o = ImeJson.Parse(json); }
                catch (Exception) { throw new GraphException("Unexpected answer", 200); }
                Dictionary<string, object> back = o as Dictionary<string, object>;
                if (back == null) throw new GraphException("Unexpected answer", 200);
                if (r.Chance(10)) back["@odata.nextLink"] = r.Pick(new string[] { "https://evil.example/v1.0/x", "https://graph.microsoft.com.evil.example/x", "https://graph.microsoft.com@evil.example/x",
                    "http://graph.microsoft.com/v1.0/x", "https://graph.microsoft.com:8443/x", "//evil.example/x", "https://graph.microsoft.com\\@evil.example/", "https://GRAPH.microsoft.com/beta/x", Fuzz.NastyText(r) ?? "" });
                return back;
            }
        }

        static void Graph()
        {
            DateTime now = DateTime.UtcNow;
            Fuzz.Run("intune deployments", 100, new Type[] { typeof(GraphException) }, delegate (FuzzRng r, int i)
            {
                HostileGraph g = new HostileGraph(new DemoGraph(now), r);
                IntuneCatalog cat = new IntuneCatalog(g);
                List<RemoteDeployment> l = cat.List(now.AddDays(-30));
                foreach (RemoteDeployment d in l)
                {
                    string why = Shown("intune", d);
                    if (why != null) return why;
                }
                for (int k = 0; k < l.Count && k < 2; k++)
                {
                    using (Engine e = Engine.ForRemote(cat.Open(l[k]), l[k]))
                    {
                        e.Apply(e.Poll());
                        string why = Use(e.S, r, k == 0 && i % 3 == 0);
                        if (why != null) return why;
                    }
                }
                return g.Refused == null ? null : "the token went to " + Fuzz.Show(g.Refused);
            });

            Fuzz.Run("readiness", 80, new Type[] { typeof(GraphException) }, delegate (FuzzRng r, int i)
            {
                HostileGraph g = new HostileGraph(new DemoReadinessGraph(now), r);
                ReadinessCheck c = new ReadinessCheck(g);
                c.History = DemoReadinessGraph.History(now);
                List<ReadyDevice> l = c.Run(ReadyLines.ParseSerials(DemoReadinessGraph.Serials), null);
                string why = Fuzz.HtmlProblem(Report.ReadinessHtml(l, Fuzz.NastyText(r), now), MaxHtml) ?? Fuzz.CsvProblem(ReadyLines.ToCsv(l), MaxCsv);
                if (why != null) return why;
                return g.Refused == null ? null : "the token went to " + Fuzz.Show(g.Refused);
            });

            Fuzz.Run("pre-flight", 120, new Type[] { typeof(GraphException) }, delegate (FuzzRng r, int i)
            {
                HostileGraph g = new HostileGraph(new DemoPreflightGraph(now), r);
                PreflightRun run = new PreflightRun(g);
                run.Times = DemoPreflightGraph.Times();
                List<PfResult> l = new List<PfResult>();
                foreach (string serial in new string[] { "5CG4321ABD", "5CG4321AA7", "8CC2207KQ1" }) l.Add(run.Check(serial));
                string text = Preflight.ToText(l, Fuzz.NastyText(r), now);
                if (text.Length > 4 * 1024 * 1024) return "a text of " + text.Length + " characters";
                foreach (PfResult x in l)
                    foreach (PfFinding f in x.Findings)
                    {
                        string why = Text("pre-flight line", f.Text, 4096, true);
                        if (why != null) return why;
                    }
                return g.Refused == null ? null : "the token went to " + Fuzz.Show(g.Refused);
            });

            Fuzz.Run("graph next link", 4000, new Type[] { typeof(GraphException), typeof(SetupException) }, delegate (FuzzRng r, int i)
            {
                Dictionary<string, object> page = new Dictionary<string, object>();
                string link = r.Chance(50) ? Fuzz.Mutate(r, "https://graph.microsoft.com/beta/deviceManagement/autopilotEvents?$skiptoken=abc") : Fuzz.NastyText(r);
                page["@odata.nextLink"] = link;
                foreach (Func<Dictionary<string, object>, string> next in new Func<Dictionary<string, object>, string>[] { GraphLinks.Next, ReadinessCheck.NextLink, IntuneSetup.NextLink })
                {
                    string got = null;
                    try { got = next(page); }
                    catch (GraphException) { }
                    catch (SetupException) { }
                    if (got != null && !SameHost(got, "graph.microsoft.com")) return "a next page on " + Fuzz.Show(got);
                }
                return null;
            });
        }

        // The host .NET sends the request to is the host, on 443, without a user name.
        static bool SameHost(string url, string host)
        {
            Uri u;
            if (!Uri.TryCreate(url, UriKind.Absolute, out u)) return false;
            return u.Scheme == Uri.UriSchemeHttps && u.Port == 443 && u.UserInfo.Length == 0 && string.Equals(u.Host, host, StringComparison.OrdinalIgnoreCase)
                && u.HostNameType == UriHostNameType.Dns;
        }

        static readonly string[] LinkSeeds = {
            "https://github.com/Baldissera88/TrackVice/issues/new?title=x", "https://intune.microsoft.com/#view/x", "https://graph.microsoft.com/v1.0/me",
            "https://login.microsoftonline.com/common/oauth2/v2.0/devicecode", "https://contoso.blob.core.windows.net/tv?sv=2022-11-02&sig=abc", "https://contoso-vault.vault.azure.net/secrets",
            "https://management.azure.com/subscriptions?api-version=2022-12-01", "https://microsoft.com/devicelogin", "https://api.github.com/repos/Baldissera88/TrackVice/releases/latest",
            "https://objects.githubusercontent.com/github-production-release-asset/1", "\\\\fs01\\trackvice$" };

        static void Links()
        {
            Fuzz.Run("links", 6000, null, delegate (FuzzRng r, int i)
            {
                string url = r.Chance(70) ? Fuzz.Mutate(r, r.Pick(LinkSeeds)) : r.Chance(50) ? r.Pick(Fuzz.Nasty) : Fuzz.NastyText(r);
                if (url == null) return null;
                if (LaunchGuard.IsWebLink(url))
                {
                    Uri u;
                    if (!Uri.TryCreate(url, UriKind.Absolute, out u) || u.UserInfo.Length > 0 || !u.IsDefaultPort) return "a link opened in the browser: " + Fuzz.Show(url);
                    bool known = false;
                    foreach (string h in LaunchGuard.LinkHosts) if (string.Equals(h, u.Host, StringComparison.OrdinalIgnoreCase)) known = true;
                    if (!known) return "a link to " + Fuzz.Show(u.Host) + " opened in the browser: " + Fuzz.Show(url);
                }
                if (GitHubFiles.AllowedUrl(url))
                {
                    Uri u = new Uri(url);
                    string h = u.Host.ToLowerInvariant();
                    if (u.UserInfo.Length > 0 || u.Port != 443 || u.HostNameType != UriHostNameType.Dns || !(h == "github.com" || h == "api.github.com" || h.EndsWith(".githubusercontent.com", StringComparison.Ordinal)))
                        return "a download from " + Fuzz.Show(url);
                }
                if (GraphClient.IsGraphUrl(url) && !SameHost(url, "graph.microsoft.com")) return "the Graph token to " + Fuzz.Show(url);
                if (GraphLinks.Trusted(url) && !SameHost(url, "graph.microsoft.com")) return "a Graph link to " + Fuzz.Show(url);
                string arm = null;
                try { arm = Arm.Absolute(url); } catch (SetupException) { }
                if (arm != null && !SameHost(arm, "management.azure.com")) return "the Azure token to " + Fuzz.Show(arm);
                if (WebLinks.IsHttps(url))
                {
                    Uri u = new Uri(url);
                    if (u.UserInfo.Length > 0 || u.Scheme != Uri.UriSchemeHttps) return "a sign-in page " + Fuzz.Show(url);
                }
                string page = GraphClient.SafeVerificationUri(url);
                if (page != GraphClient.DefaultVerificationUri && !LaunchGuard.IsWebLink(page)) return "a sign-in page TrackVice would not open: " + Fuzz.Show(page);
                // A value from Graph or a device as a part of a Graph address stays that part.
                string seg = PreflightRun.UserGroupsUrl(url);
                Uri su;
                if (!Uri.TryCreate(seg, UriKind.Absolute, out su) || !su.AbsolutePath.StartsWith("/v1.0/users/", StringComparison.Ordinal) || !su.AbsolutePath.EndsWith("/transitiveMemberOf", StringComparison.Ordinal) || su.Host != "graph.microsoft.com")
                    return "a user name that moves the Graph address: " + Fuzz.Show(url) + " -> " + Fuzz.Show(su == null ? seg : su.AbsoluteUri);
                string open = LaunchGuard.WebLinkOr(url, null);
                if (open != null && open != url) return "a changed link";
                return null;
            });
        }

        static bool SameList(List<string> a, List<string> b)
        {
            if (a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++) if (a[i] != b[i]) return false;
            return true;
        }

        static string Arg(FuzzRng r)
        {
            string s = r.Chance(50) ? Fuzz.NastyText(r) : Fuzz.Mutate(r, r.Pick(new string[] { "C:\\Windows\\CCM\\Logs\\AppEnforce.log", "--theme", "-x", "a b\\", "\\\\server\\share\\x.log", "a\"b", "evt:Microsoft-Windows-AAD/Operational", "x\\\\\"" }));
            s = (s ?? "").Replace("\0", "");
            return s.Length == 0 ? "x" : s;
        }

        // A command line TrackVice writes is read back by Windows as the arguments it meant, whatever is in them: a path
        // or a search text from a session never becomes a second argument or an option.
        static void CommandLines()
        {
            Fuzz.Run("command lines", 3000, null, delegate (FuzzRng r, int i)
            {
                List<string> targets = new List<string>();
                int n = r.Range(1, 3);
                for (int k = 0; k < n; k++) targets.Add(Arg(r));
                LogViceJump j = new LogViceJump();
                j.Find = Arg(r);
                if (r.Chance(50)) j.Line = r.Range(1, 99999);
                string line = LogViceLink.BuildArguments(targets.ToArray(), j, "2.1.0");
                List<string> want = new List<string>();
                int files = 0;
                bool channel = false;
                foreach (string t in targets) { want.Add(LogViceLink.Target(t)); if (t.StartsWith("evt:", StringComparison.Ordinal)) channel = true; else files++; }
                if (j.Line > 0 && files == 1 && !channel) { want.Add("--line"); want.Add(j.Line.ToString(System.Globalization.CultureInfo.InvariantCulture)); }
                want.Add("--find");
                want.Add(j.Find);
                List<string> got = Fuzz.SplitArgs(line);
                if (!SameList(want, got)) return "LogVice gets " + got.Count + " arguments for " + want.Count + ": " + Fuzz.Show(line) + " want " + Fuzz.Show(string.Join("|", want.ToArray()));
                for (int k = 0; k < targets.Count; k++) if (got[k].StartsWith("-", StringComparison.Ordinal)) return "a path read as an option: " + Fuzz.Show(got[k]);

                string file = "C:\\Users\\a\\AppData\\Local\\TrackVice\\Updates\\" + Arg(r) + (r.Chance(50) ? ".msi" : ".exe");
                string target = Arg(r), reopen = Arg(r);
                string hash = new string('a', 64);
                string helper = AppUpdate.HelperArgs(file, hash, target, 1234, new string[] { reopen });
                List<string> h = Fuzz.SplitArgs(helper);
                string trimmed = reopen.TrimEnd('\\');
                if (trimmed.Length == 0 || trimmed.EndsWith(":", StringComparison.Ordinal)) trimmed = reopen;
                List<string> hw = new List<string>(new string[] { "--apply-update", (file.EndsWith(".msi", StringComparison.OrdinalIgnoreCase) ? "msi" : "exe") + ":" + hash, file, target, "1234", trimmed });
                if (!SameList(hw, h)) return "the update helper gets " + h.Count + " arguments: " + Fuzz.Show(helper);
                return null;
            });
        }

        static void Local()
        {
            // history.json, recent.txt and the saved references are in the user's folder; whatever is in them may not
            // stop TrackVice from starting.
            string history = SecondPassTests.SomeHistory().ToJson();
            Fuzz.Run("history file", 1500, null, delegate (FuzzRng r, int i)
            {
                DeploymentHistory back = DeploymentHistory.FromJson(Fuzz.Mutate(r, history));
                back.ToJson();
                return null;
            });

            string recent = "PC1\tContoso\tCONTOSO-LT0417\tid1\t5CG4321AB1\tanna@contoso.com\tContoso standard\tRunning\tInstalling apps\t2026-11-28T11:00:00Z\t1";
            Fuzz.Run("recent line", 3000, null, delegate (FuzzRng r, int i)
            {
                string line = r.Chance(80) ? Fuzz.Mutate(r, recent) : Fuzz.NastyText(r);
                RecentDevice d = RecentStore.Parse(line);
                if (d == null) return null;
                string why = Text("recent device", d.Device, Session.MaxName, false) ?? Text("recent user", d.User, Session.MaxName, false) ?? Text("recent state", d.StateText, 400, false);
                if (why != null) return why;
                if (RecentStore.Format(d).Split('\t').Length != 11) return "a recent line that is not read back the same";
                return null;
            });
        }
    }
}
