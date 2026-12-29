namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text;
    using System.Text.RegularExpressions;

    // The README is the front page: short, with the download, the fastest first look, "Is it safe?", one version in
    // What's new and the way into the documentation. docs/README.md is the start page of the documentation and links
    // every page in docs/. tests/run.sh v315front runs these.
    public static class V315FrontTests
    {
        public static void Run()
        {
            FrontPage();
            OwnEnvironment();
            Addresses();
            WhatsNew();
            StartPage();
            ShortAgentGuide();
            Moved();
            Templates();
        }

        static string Doc(string path)
        {
            return File.ReadAllText(path).Replace("\r\n", "\n");
        }

        static string Section(string text, string heading)
        {
            int a = text.IndexOf("\n" + heading, StringComparison.Ordinal);
            if (a < 0) return "";
            int b = text.IndexOf("\n## ", a + heading.Length, StringComparison.Ordinal);
            return b < 0 ? text.Substring(a) : text.Substring(a, b - a);
        }

        // Words as wc -w counts them: everything between white space, markup and addresses included.
        static int Words(string text)
        {
            return text.Split(new char[] { ' ', '\n', '\t' }, StringSplitOptions.RemoveEmptyEntries).Length;
        }

        static void FrontPage()
        {
            string r = Doc("README.md");
            int words = Words(r);
            T.Check(words > 600 && words < 1200, "front: the README is under 1,200 words (" + words + ")");
            T.Check(r.Contains("**[Download the latest release](https://github.com/Baldissera88/TrackVice/releases/latest)**"), "front: the download link");
            T.Check(r.Contains("`TrackVice.msi` installs it, `TrackVice.exe` runs without an install"), "front: what the two files are");
            T.Check(r.Contains("images/logo.png") && r.Contains("images/trackvice-autopilot.png") && r.Contains("badge/version-"), "front: the logo, the Autopilot picture and the badges");
            T.Check(r.IndexOf("trackvice-autopilot.png", StringComparison.Ordinal) < r.IndexOf("\n## ", StringComparison.Ordinal), "front: the Autopilot picture is above the first heading");
            T.Check(r.Contains("**The fastest first look takes about 3 minutes and installs nothing:**")
                && r.Contains("**Devices > Intune / cloud > Autopilot in Intune**"), "front: the fastest first look");
            foreach (string h in new string[] { "## What it is", "## Runs inside your own environment", "## Start in 3 minutes", "## Then follow every step", "## What it looks like", "## What you need", "## Is it safe?", "## Documentation", "## Using TrackVice? Tell me", "## License" })
                T.Check(r.Contains("\n" + h + "\n"), "front: the README has " + h);
            int n = 0;
            foreach (string line in Section(r, "## What it is").Split('\n')) if (line.StartsWith("- ", StringComparison.Ordinal)) n++;
            T.Check(n >= 4 && n <= 6, "front: What it is has 4 to 6 bullets (" + n + ")");
            string what = Section(r, "## What it is");
            T.Check(what.Contains("Autopilot") && what.Contains("SCCM task sequences") && what.Contains("Phones and tablets") && what.Contains("**Open in LogVice**")
                && what.Contains("Several customers"), "front: What it is names the five things");
            // That there is no server is said once, in the section after it.
            T.Check(!what.Contains("No server of its own") && !Section(r, "## Is it safe?").Contains("stays with you or your customer"), "front: where the data is, is said in one place");
            foreach (string pic in new string[] { "trackvice-new-watch-ts.png", "trackvice-new-customers.png", "trackvice-new-mobile.png" })
                T.Check(File.Exists(Path.Combine("docs", "images", pic)) && Section(r, "## What it looks like").Contains("docs/images/" + pic), "front: the picture " + pic);

            // Is it safe: it reads only, the agent is optional and removes itself, where the data is, not code signed, and the two pages.
            string safe = Section(r, "## Is it safe?");
            T.Check(safe.Contains("It only reads") && safe.Contains("never starts, retries or cancels a deployment"), "safe: it only reads");
            T.Check(safe.Contains("The agent is optional") && safe.Contains("removes itself 48 hours after the deployment is done") && AgentLifetime.DefaultKeepHours == 48, "safe: the agent is optional and removes itself, with the code's hours");
            T.Check(safe.Contains("sends what it sees to the place you chose"), "safe: the agent sends to the place you chose");
            T.Check(safe.Contains("not code signed yet") && safe.Contains("SmartScreen warns") && safe.Contains("`SHA256SUMS.txt`"), "safe: not code signed, SmartScreen and the hashes");
            T.Check(safe.Contains("](SECURITY.md)") && safe.Contains("](docs/PRIVACY.md)"), "safe: links SECURITY.md and docs/PRIVACY.md");
            n = 0;
            foreach (string line in safe.Split('\n')) if (line.StartsWith("- ", StringComparison.Ordinal)) n++;
            T.Check(n >= 4 && n <= 5, "safe: 4 or 5 lines (" + n + ")");

            foreach (string link in new string[] { "docs/YOUR-ENVIRONMENT.md", "docs/README.md", "docs/FEATURES.md", "docs/QUICKSTART.md", "docs/AGENT-START.md", "docs/TROUBLESHOOTING.md", "docs/PRIVACY.md", "docs/REFERENCE.md#permissions", "docs/HISTORY.md", "CHANGELOG.md", "LICENSE" })
                T.Check(r.Contains("](" + link + ")"), "front: the README links " + link);
            T.Check(r.Contains("https://github.com/Baldissera88/TrackVice/issues/new/choose") && r.Contains("https://github.com/Baldissera88/TrackVice/discussions"), "front: issues and discussions");
            // What moved out is not on the front page any more.
            foreach (string gone in new string[] { "\n## Features\n", "\n## Permissions\n", "\n## Same setup on every PC\n", "\n## Build from source\n", "\n## Earlier versions\n", "\n## Troubleshooting\n" })
                T.Check(!r.Contains(gone), "front: the README no longer has" + gone.Replace("\n", " ").TrimEnd());
        }

        // The front page says, right after What it is, that TrackVice has no service and where the data goes, and the page
        // docs/YOUR-ENVIRONMENT.md has the whole of it. Nothing is promised that the code does not keep.
        static void OwnEnvironment()
        {
            string r = Doc("README.md");
            T.Check(r.IndexOf("\n## What it is\n", StringComparison.Ordinal) < r.IndexOf("\n## Runs inside your own environment\n", StringComparison.Ordinal)
                && r.IndexOf("\n## Runs inside your own environment\n", StringComparison.Ordinal) < r.IndexOf("\n## Start in 3 minutes\n", StringComparison.Ordinal), "own: the section is right after What it is");
            string own = Section(r, "## Runs inside your own environment");
            int n = 0;
            foreach (string line in own.Split('\n')) if (line.StartsWith("- ", StringComparison.Ordinal)) n++;
            T.Check(n >= 4 && n <= 5, "own: 4 or 5 lines (" + n + ")");
            T.Check(own.Contains("No service, no account") && own.Contains("no app of the author in your tenant"), "own: no service, no account, no app of the author");
            T.Check(own.Contains("a storage account in the customer's own Azure") && own.Contains("a file share in your network") && own.Contains("Nothing goes to the author"), "own: where devices send");
            T.Check(own.Contains("Microsoft's") && own.Contains("GitHub's") && own.Contains("for the version check on your PC, which can be turned off") && own.Contains("your alert link, if you set one")
                && own.Contains("The agent asks GitHub for nothing unless you turn that on"), "own: the other addresses, what can be turned off, and that the agent asks GitHub for nothing by default");
            T.Check(own.Contains("Usage data, to the author, is off until you turn it on"), "own: usage data is off until turned on");
            T.Check(own.Contains("A closed network works") && own.Contains("the version check turned off"), "own: a closed network, with what has to be off");
            T.Check(own.Contains("](docs/YOUR-ENVIRONMENT.md)"), "own: links the page");
            int head = r.IndexOf("\n## ", StringComparison.Ordinal);
            T.Check(r.Substring(0, head).Contains("No TrackVice service and no account:"), "own: the tagline says it");
            // No promise wider than the truth: TrackVice does talk to Microsoft and GitHub.
            foreach (string page in new string[] { "README.md", Path.Combine("docs", "YOUR-ENVIRONMENT.md"), Path.Combine("docs", "README.md") })
                foreach (string blanket in new string[] { "never leaves", "no external", "nothing leaves", "no outbound", "no internet" })
                    T.Check(Doc(page).IndexOf(blanket, StringComparison.OrdinalIgnoreCase) < 0, "own: " + page + " does not say \"" + blanket + "\"");

            string path = Path.Combine("docs", "YOUR-ENVIRONMENT.md");
            T.Check(File.Exists(path), "own: docs/YOUR-ENVIRONMENT.md is there");
            if (!File.Exists(path)) return;
            string p = Doc(path);
            T.Check(p.StartsWith("# Runs inside your own environment\n", StringComparison.Ordinal), "own: the title");
            foreach (string h in new string[] { "## What there is not", "## Where the data is", "## Every address TrackVice talks to", "### TrackVice on your PC", "### The agent on a device", "## Fully inside your network", "## For the firewall", "## Check it yourself" })
                T.Check(p.Contains("\n" + h + "\n"), "own: the page has " + h);
            T.Check(Words(p) > 600 && Words(p) < 1300, "own: the page is short (" + Words(p) + ")");
            T.Check(Doc(Path.Combine("docs", "README.md")).Contains("](YOUR-ENVIRONMENT.md)") && Doc(Path.Combine("docs", "PRIVACY.md")).Contains("](YOUR-ENVIRONMENT.md)")
                && Doc("SECURITY.md").Contains("](docs/YOUR-ENVIRONMENT.md)"), "own: the start page, PRIVACY.md and SECURITY.md link it");
            string privacy = Doc(Path.Combine("docs", "PRIVACY.md")), security = Doc("SECURITY.md");
            T.Check(privacy.IndexOf("](YOUR-ENVIRONMENT.md)", StringComparison.Ordinal) < privacy.IndexOf("\n## ", StringComparison.Ordinal)
                && security.IndexOf("](docs/YOUR-ENVIRONMENT.md)", StringComparison.Ordinal) < security.IndexOf("\n## ", StringComparison.Ordinal), "own: both link it before their first heading");
            // What the page says is what the code does.
            T.Check(p.Contains("`DisableUpdateCheck`") && UpdateGate.PolicyValue == "DisableUpdateCheck" && p.Contains("`" + UpdateGate.PolicyKey + "`"), "own: the update policy is the code's");
            T.Check(p.Contains("`DisableUsageData`") && Doc(Path.Combine("policy", "TrackVice.admx")).Contains("valueName=\"DisableUsageData\""), "own: the usage data policy is the template's");
            T.Check(p.Contains("(`" + MdmPack.Switch + "`)") && p.Contains("$MdmPack = $false") && Doc(Path.Combine("src", "AgentScriptTemplate.cs")).Contains("$MdmPack  = $true"), "own: the switch of the MDM pack");
            T.Check(p.Contains("at every start and every 6 hours") && AppUpdate.CheckEvery == TimeSpan.FromHours(6) && AppUpdate.FirstCheckAfter == TimeSpan.Zero, "own: when the version is asked for");
            T.Check(p.Contains("no PolicyVice " + AgentPolicyVice.MinVersion + " or later"), "own: the PolicyVice version");
            T.Check(p.Contains("Microsoft Graph Command Line Tools (Intune, Key Vault)") && p.Contains("Microsoft Azure PowerShell (Azure)")
                && GraphClient.DefaultClientId == "14d82eec-204b-4c2f-b7e8-296a70dab67e" && Arm.ClientId == "1950a258-227b-4e31-a9cf-717495945fc2", "own: the two sign-in apps are Microsoft's");
            T.Check(Doc(Path.Combine("src", "Ui.Usage.cs")).Contains("public const string ConnectionString = \"InstrumentationKey=79bde6ec-049e-459f-9f16-d927278deb8e;IngestionEndpoint=https://northeurope-2.in.applicationinsights.azure.com/;") && p.Contains("`northeurope-2.in.applicationinsights.azure.com`")
                && p.Contains("**only after you turn it on**"), "own: where usage data goes, and only when on");
            // The live page asks nothing but its own storage account, and holds no address.
            string live = Doc(Path.Combine("live", "TrackVice.live.html"));
            T.Check(live.Contains("default-src 'none'") && live.Contains("connect-src 'self'") && !Regex.IsMatch(live, "https?://[A-Za-z0-9]"), "own: the live page loads nothing from another host");
            T.Check(p.Contains("It loads nothing from another host, and reads only from that account"), "own: the page says so");
            // The agent of a task sequence has no MDM pack, so it asks GitHub for nothing.
            string ts = Doc(Path.Combine("src", "AgentTs.cs"));
            T.Check(!ts.Contains("MdmPack") && !ts.Contains("PolicyVice") && p.Contains("The agent in a task sequence asks GitHub for nothing"), "own: the task sequence agent and GitHub");
            // Web requests are made in three places only, as Check it yourself says.
            int made = 0;
            foreach (string f in SourceFiles())
            {
                if (!Regex.IsMatch(Doc(f), @"WebRequest\.Create|new WebClient|new HttpClient")) continue;
                made++;
                string name = Path.GetFileName(f);
                T.Check(name == "GitHub.cs" || name == "Ui.Usage.cs" || name == "Remote.cs", "own: a web request is made in " + name);
            }
            T.Eq(3, made, "own: three files make web requests");
            T.Check(p.Contains("`src/GitHub.cs`") && p.Contains("`src/Ui.Usage.cs`") && p.Contains("`Http.Request` in `src/Remote.cs`"), "own: the page names them");
        }

        static List<string> SourceFiles()
        {
            List<string> l = new List<string>();
            l.AddRange(Directory.GetFiles("src", "*.cs"));
            l.AddRange(Directory.GetFiles("agent", "*.ps1"));
            l.Sort(StringComparer.Ordinal);
            return l;
        }

        // The hosts the source names with http or https that TrackVice itself never asks, each with the reason.
        static readonly string[][] NotAsked =
        {
            new string[] { "schemas.microsoft.com", "the XML namespace of a scheduled task" },
            new string[] { "adaptivecards.io", "the schema name inside an alert card" },
            new string[] { "officecdn.microsoft.com", "a comment on the Office channel read from the registry" },
            new string[] { "learn.microsoft.com", "comments that name Microsoft's documentation" },
            new string[] { "microsoft.com", "the device code page, opened in the browser" },
            new string[] { "login.microsoft.com", "a made-up sign-in page for screenshots" },
            new string[] { "intune.microsoft.com", "portal links, opened in the browser" },
            new string[] { "portal.azure.com", "portal links, opened in the browser" },
            new string[] { "dc.services.visualstudio.com", "the default of a connection string without an endpoint; this build's string names its own" },
            new string[] { "northeurope.livediagnostics.monitor.azure.com", "in the connection string, but only IngestionEndpoint is read" },
            new string[] { "vault.azure.cn", "Key Vault in Azure China: the page says national clouds have their own names" },
            new string[] { "vault.usgovcloudapi.net", "Key Vault in Azure US Government: the same" },
        };

        // The hosts in the tables of docs/YOUR-ENVIRONMENT.md: `host`, `<account>.suffix` or `*.suffix`. A placeholder
        // or a star gives the suffix with its dot.
        static List<string> PageHosts(string page)
        {
            List<string> l = new List<string>();
            foreach (Match m in Regex.Matches(page, @"`((?:<[a-z]+>|\*)?[a-z0-9.-]+\.(?:com|net))`"))
            {
                string h = Regex.Replace(m.Groups[1].Value, @"^(<[a-z]+>|\*)", "");
                if (!l.Contains(h)) l.Add(h);
            }
            return l;
        }

        static bool Covered(string host, List<string> pageHosts)
        {
            foreach (string h in pageHosts)
            {
                if (h.StartsWith(".", StringComparison.Ordinal) ? host.EndsWith(h, StringComparison.Ordinal) || host == h.Substring(1) : host == h) return true;
            }
            return false;
        }

        // The page and the source agree on the addresses: every host of the page is in the source, and every host the
        // source names with http or https is on the page, is made up, is this PC, or is in NotAsked with its reason.
        static void Addresses()
        {
            string path = Path.Combine("docs", "YOUR-ENVIRONMENT.md");
            if (!File.Exists(path)) return;
            List<string> pageHosts = PageHosts(Doc(path));
            T.Check(pageHosts.Count >= 9, "addresses: the hosts of the page are read (" + pageHosts.Count + ")");
            StringBuilder all = new StringBuilder();
            List<string> files = SourceFiles();
            T.Check(files.Count > 300, "addresses: the source is read (" + files.Count + ")");
            foreach (string f in files) all.Append(Doc(f)).Append('\n');
            string source = all.ToString();
            foreach (string h in pageHosts)
                T.Check(source.Contains("\"" + h + "\"") || source.Contains("//" + h + "/") || source.Contains("\"" + h) || source.Contains("https://" + h), "addresses: the source names " + h);
            Dictionary<string, int> seen = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (Match m in Regex.Matches(source, @"https?://([A-Za-z0-9.\-]+)"))
            {
                string host = m.Groups[1].Value.TrimEnd('.', '-').ToLowerInvariant();
                // A word without a dot is a placeholder in a comment or a piece of a pattern, such as https://server.
                if (host.IndexOf('.') < 0) continue;
                int c;
                seen[host] = seen.TryGetValue(host, out c) ? c + 1 : 1;
            }
            T.Check(seen.Count > 15, "addresses: the hosts of the source are read (" + seen.Count + ")");
            List<string> used = new List<string>();
            foreach (string host in seen.Keys)
            {
                if (host == "127.0.0.1") continue;
                // Made-up names: the reserved endings, and the customers of the demo and the examples.
                if (host.EndsWith(".example", StringComparison.Ordinal) || host.EndsWith(".invalid", StringComparison.Ordinal)) continue;
                if (Covered(host, pageHosts)) continue;
                string why = null;
                foreach (string[] n in NotAsked) if (n[0] == host) why = n[1];
                if (why != null) used.Add(host);
                T.Check(why != null, "addresses: " + host + " is on the page or has a reason not to be");
            }
            foreach (string[] n in NotAsked)
                T.Check(used.Contains(n[0]) && n[1].Length > 10, "addresses: the reason for " + n[0] + " is still needed");
        }

        // What's new on the front page: one version, the one at the top of the changelog, in five lines or fewer.
        static void WhatsNew()
        {
            string r = Doc("README.md");
            int heads = Regex.Matches(r, "(?m)^## What's new").Count;
            T.Eq(1, heads, "news: one What's new on the front page");
            string news = Section(r, "## What's new in ");
            HashSet<string> versions = new HashSet<string>();
            foreach (Match m in Regex.Matches(news, @"\b\d+\.\d+(\.\d+)?\b")) versions.Add(m.Value);
            Match top = Regex.Match(Doc("CHANGELOG.md"), @"(?m)^## TrackVice (\S+)$");
            T.Check(versions.Count == 1 && top.Success && versions.Contains(top.Groups[1].Value), "news: exactly one version, the top of the changelog (" + string.Join(", ", new List<string>(versions).ToArray()) + ")");
            T.Check(news.StartsWith("\n## What's new in " + top.Groups[1].Value + "\n", StringComparison.Ordinal), "news: the heading names the version");
            int lines = 0;
            foreach (string line in news.Split('\n')) if (line.StartsWith("- ", StringComparison.Ordinal)) lines++;
            T.Check(lines >= 1 && lines <= 5, "news: five lines or fewer (" + lines + ")");
            T.Check(news.Contains("](CHANGELOG.md)"), "news: links the changelog");
        }

        static List<string> DocFiles()
        {
            List<string> l = new List<string>();
            foreach (string f in Directory.GetFiles("docs", "*.md")) l.Add(Path.GetFileName(f));
            l.Sort(StringComparer.Ordinal);
            return l;
        }

        // The documentation start page: the "I want to…" table, and a link to every page in docs/.
        static void StartPage()
        {
            string path = Path.Combine("docs", "README.md");
            T.Check(File.Exists(path), "start: docs/README.md is there");
            if (!File.Exists(path)) return;
            string s = Doc(path);
            List<string> files = DocFiles();
            T.Check(files.Count >= 13, "start: the pages in docs/ are read (" + files.Count + ")");
            foreach (string f in files)
            {
                if (f == "README.md") continue;
                T.Check(s.Contains("](" + f + ")") || s.Contains("](" + f + "#"), "start: docs/README.md links " + f);
            }
            foreach (string f in new string[] { "../README.md", "../CHANGELOG.md", "../SECURITY.md", "../ROADMAP.md", "../LICENSE" })
                T.Check(s.Contains("](" + f + ")") && File.Exists(Path.Combine("docs", f)), "start: docs/README.md links " + f);
            // Every link of the start page that stays in docs/ reaches a page that is there.
            foreach (Match m in Regex.Matches(s, @"\]\(([A-Z-]+\.md)"))
                T.Check(File.Exists(Path.Combine("docs", m.Groups[1].Value)), "start: " + m.Groups[1].Value + " is there");
            string want = Section(s, "## I want to");
            string[][] rows =
            {
                new string[] { "Know what leaves our network", "YOUR-ENVIRONMENT.md" },
                new string[] { "See it work without installing anything", "QUICKSTART.md" },
                new string[] { "Follow Autopilot at a customer", "QUICKSTART.md#the-short-way" },
                new string[] { "Follow SCCM task sequences", "FEATURES.md#b-follow-sccm-task-sequences" },
                new string[] { "See phones", "REFERENCE.md#phones-and-tablets-mobile" },
                new string[] { "Share a live view", "LIVE.md" },
                new string[] { "Work without Azure", "WITHOUT-AZURE.md" },
                new string[] { "Fix a problem", "TROUBLESHOOTING.md" },
                new string[] { "Know what is collected", "PRIVACY.md" },
            };
            foreach (string[] row in rows)
            {
                bool found = false;
                foreach (string line in want.Split('\n'))
                    if (line.StartsWith("| " + row[0] + " |", StringComparison.Ordinal) && line.Contains("](" + row[1] + ")")) found = true;
                T.Check(found, "start: I want to " + row[0] + " goes to " + row[1]);
            }
            // Autopilot comes before SCCM, as in the rest of the documentation.
            T.Check(want.IndexOf("Follow Autopilot", StringComparison.Ordinal) < want.IndexOf("Follow SCCM", StringComparison.Ordinal), "start: Autopilot is before SCCM");
        }

        // The short agent guide in front of AGENT.md.
        static void ShortAgentGuide()
        {
            string s = Doc(Path.Combine("docs", "AGENT-START.md")), agent = Doc(Path.Combine("docs", "AGENT.md"));
            int words = Words(s);
            T.Check(words > 300 && words < 950, "agent start: under about 900 words (" + words + ")");
            T.Check(agent.IndexOf("](AGENT-START.md)", StringComparison.Ordinal) > 0 && agent.IndexOf("](AGENT-START.md)", StringComparison.Ordinal) < agent.IndexOf("\n## ", StringComparison.Ordinal), "agent start: AGENT.md points to it in its opening");
            T.Check(agent.Contains("\n## What the agent is, the three ways to add it, which to pick\n") && agent.Contains("\n## Contents\n"), "agent start: AGENT.md keeps its own material");
            int script = s.IndexOf("**A script in Intune.**", StringComparison.Ordinal), share = s.IndexOf("**A file share instead of Azure.**", StringComparison.Ordinal),
                status = s.IndexOf("**Status through Intune.**", StringComparison.Ordinal), ts = s.IndexOf("**A task sequence.**", StringComparison.Ordinal);
            T.Check(script > 0 && script < share && share < status && status < ts, "agent start: the script in Intune first, then the share, Status through Intune, the task sequence last");
            T.Check(s.Contains("\n## Pick this when\n") && s.Contains("| Pick | When |"), "agent start: the pick this when table");
            foreach (string q in new string[] { "**Does it stay on the device?**", "**What does it send?**", "**How is it updated?**", "**How do I remove it?**", "**What if the device has no internet path?**" })
            {
                int at = s.IndexOf(q, StringComparison.Ordinal);
                T.Check(at > 0, "agent start: " + q);
                if (at < 0) continue;
                int end = s.IndexOf("\n\n", at, StringComparison.Ordinal);
                string answer = end < 0 ? s.Substring(at) : s.Substring(at, end - at);
                T.Check(answer.Contains("](AGENT.md#"), "agent start: the answer links into AGENT.md: " + q);
            }
            // The numbers are the code's.
            T.Check(s.Contains("48 hours after the deployment is done") && AgentLifetime.DefaultKeepHours == 48 && s.Contains("30 days after it was installed") && AgentLifetime.DefaultMaxDays == 30, "agent start: the agent's lifetime is the code's");
            T.Check(s.Contains("every 30 minutes during a deployment and every 6 hours after it")
                && AgentUpdate.DeployingEvery == TimeSpan.FromMinutes(30) && AgentUpdate.Every == TimeSpan.FromHours(6), "agent start: the update interval is the code's");
            T.Check(s.Contains("/agent-remove") && agent.Contains("/agent-remove"), "agent start: the removal command is the guide's");
        }

        // What left the README is in the page that now holds it, under the heading it had.
        static void Moved()
        {
            string features = Doc(Path.Combine("docs", "FEATURES.md")), reference = Doc(Path.Combine("docs", "REFERENCE.md")),
                trouble = Doc(Path.Combine("docs", "TROUBLESHOOTING.md")), history = Doc(Path.Combine("docs", "HISTORY.md"));
            foreach (string h in new string[] { "### A. Follow Intune Autopilot devices at customers", "### B. Follow SCCM task sequences", "### C. Follow this PC now (no setup)", "## Features", "### Overview and progress",
                "### Timeline, Gantt and Findings", "### Other devices", "### Pre-flight check", "### TrackVice Live", "### Collect diagnostics", "### MDM errors on a device with the agent", "### Customer report",
                "### Compare, Statistics and Reference", "### Phones and tablets (Mobile)", "### Names from Intune", "### Downloads of scripts and app details", "### Compact view and themes", "### LogVice", "### Signing in", "### More" })
                T.Check(features.Contains("\n" + h + "\n"), "moved: FEATURES.md has " + h);
            T.Check(features.IndexOf("### A. Follow Intune Autopilot", StringComparison.Ordinal) < features.IndexOf("### B. Follow SCCM", StringComparison.Ordinal), "moved: FEATURES.md has Autopilot first");
            T.Check(features.Contains("**Help > Report a problem**") && features.Contains("**Help > Downloads**"), "moved: the Help menu is in FEATURES.md");
            foreach (string h in new string[] { "## Same setup on every PC", "## Permissions", "### Privacy and data", "## Build from source" })
                T.Check(reference.Contains("\n" + h + "\n"), "moved: REFERENCE.md has " + h);
            T.Check(reference.Contains("| Feature | Azure role | Microsoft Graph permission | Other |") && reference.Contains("- **The Reader row.**"), "moved: the permissions table and its notes");
            T.Check(reference.Contains("**Save my setup to the vault**") && reference.Contains(".\\build.ps1 -Msi"), "moved: the vault steps and the build commands");
            T.Check(trouble.Contains("\n## Longer answers\n") && trouble.Contains("**The Existing account list in Hosted storage is empty.**") && trouble.Contains("**The browser sign-in never finishes, or Microsoft shows `AADSTS50011` in the browser.**"), "moved: the longer answers are in TROUBLESHOOTING.md");
            foreach (string h in new string[] { "## What's new in 3.1", "## What's new in 3.0", "## Earlier versions", "### What's new in 2.9", "### What's new in 2.8", "### What's new in 2.7", "### What's new in 2.6", "### What's new in 2.5", "### What's new in 2.1", "### What's new in 2.0" })
                T.Check(history.Contains("\n" + h + "\n"), "moved: HISTORY.md has " + h);
            // No picture lost its page: every picture in docs/images is shown by a page.
            List<string> pages = new List<string> { "README.md", "CHANGELOG.md", "SECURITY.md", "ROADMAP.md" };
            foreach (string f in DocFiles()) pages.Add(Path.Combine("docs", f));
            string all = "";
            foreach (string f in pages) if (File.Exists(f)) all += Doc(f);
            int pics = 0;
            foreach (string f in Directory.GetFiles(Path.Combine("docs", "images"), "*.png"))
            {
                pics++;
                T.Check(all.Contains("images/" + Path.GetFileName(f)), "moved: a page shows " + Path.GetFileName(f));
            }
            T.Check(pics > 90, "moved: the pictures are read (" + pics + ")");
        }

        // The issue forms, the chooser and the release text.
        static void Templates()
        {
            string dir = Path.Combine(".github", "ISSUE_TEMPLATE");
            string bug = Doc(Path.Combine(dir, "bug_report.yml")), feature = Doc(Path.Combine(dir, "feature_request.yml")), config = Doc(Path.Combine(dir, "config.yml"));
            T.Check(bug.Contains("bottom right corner") && bug.Contains("Help > About TrackVice"), "forms: where the version is");
            T.Check(bug.Contains("Autopilot, a task sequence or Mobile"), "forms: what was open");
            T.Check(bug.Contains("Copy for ticket") && bug.Contains("Copy diagnostics"), "forms: the texts TrackVice can copy");
            T.Check(bug.Contains("take out customer names, tenant names, device names and user names") && feature.Contains("Leave out customer names"), "forms: no customer data");
            T.Check(Words(bug) < 330 && Words(feature) < 120, "forms: short (" + Words(bug) + ", " + Words(feature) + ")");
            int trouble = config.IndexOf("docs/TROUBLESHOOTING.md", StringComparison.Ordinal), start = config.IndexOf("docs/README.md", StringComparison.Ordinal);
            T.Check(trouble > 0 && start > trouble && start < config.IndexOf("/discussions", StringComparison.Ordinal), "forms: the chooser has Troubleshooting and the start page first");
            string release = Doc(Path.Combine(".github", "RELEASE_TEMPLATE.md"));
            int a = release.IndexOf("\n## New\n", StringComparison.Ordinal), b = release.IndexOf("\n## Fixed\n", StringComparison.Ordinal), c = release.IndexOf("\n## How to update\n", StringComparison.Ordinal), d = release.IndexOf("\n## Files\n", StringComparison.Ordinal);
            T.Check(a > 0 && a < b && b < c && c < d, "release text: New, Fixed, How to update, Files");
            T.Check(release.Contains("**More > Update the agents…**") && release.Contains("**More > Agent in a task sequence… > Update the package**"), "release text: the menu paths");
            foreach (string f in new string[] { "`TrackVice.msi`", "`TrackVice.exe`", "`SHA256SUMS.txt`", "`Install-TrackViceAgent.ps1`", "`Install-TrackViceAgent-Share.ps1`", "`Install-TrackViceAgent-Links.ps1`", "`New-TrackViceCustomer.ps1`" })
                T.Check(release.Contains("| " + f + " |"), "release text: says what " + f + " is");
            T.Check(Doc(Path.Combine("docs", "RELEASE.md")).Contains(".github/RELEASE_TEMPLATE.md"), "release text: the checklist names the template");
        }
    }
}
