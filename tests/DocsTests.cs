namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text;
    using System.Text.RegularExpressions;

    // The user docs say what the code does: menu paths name real menus and Settings pages, links between the docs
    // reach a file and a heading that are there, and the examples are what the code makes. tests/run.sh docs runs these.
    public static class DocsTests
    {
        public static void Run()
        {
            List<string> files = Files();
            T.Check(files.Count >= 9, "docs: the user docs are read (" + files.Count + ")");
            SettingsPaths(files);
            CustomersPaths(files);
            DevicesPaths(files);
            Links(files);
            QuickStart();
            Troubleshooting();
            Naming();
        }

        // The docs for users. CHANGELOG.md is history, and RELEASE.md and TESTING.md are for the author.
        static List<string> Files()
        {
            List<string> l = new List<string>();
            foreach (string f in new string[] { "README.md", "SECURITY.md", "ROADMAP.md" }) if (File.Exists(f)) l.Add(f);
            if (Directory.Exists("docs"))
                foreach (string f in Directory.GetFiles("docs", "*.md"))
                {
                    string n = Path.GetFileName(f);
                    if (n == "RELEASE.md" || n == "TESTING.md") continue;
                    l.Add(f);
                }
            return l;
        }

        static string Text(string f)
        {
            return File.ReadAllText(f).Replace("\r\n", "\n");
        }

        // The text after each "<head> > " in the file, up to the end of its line, with bold marks taken out.
        static List<string> After(string text, string head)
        {
            List<string> l = new List<string>();
            string plain = text.Replace("**", "");
            int i = 0;
            while ((i = plain.IndexOf(head + " > ", i, StringComparison.Ordinal)) >= 0)
            {
                // "Settings > Customers > Key Vault" is a Settings path, not the Customers menu.
                bool inner = i >= 11 && plain.Substring(i - 11, 11) == "Settings > ";
                int start = i + head.Length + 3;
                int end = plain.IndexOf('\n', start);
                if (end < 0) end = plain.Length;
                if (!inner) l.Add(plain.Substring(start, end - start));
                i = start;
            }
            return l;
        }

        static bool StartsWithName(string rest, IEnumerable<string> names)
        {
            foreach (string n in names)
            {
                if (!rest.StartsWith(n, StringComparison.Ordinal)) continue;
                if (rest.Length == n.Length || !char.IsLetterOrDigit(rest[n.Length])) return true;
            }
            return false;
        }

        static string Clip(string s)
        {
            return s.Length > 60 ? s.Substring(0, 60) : s;
        }

        // "Settings > X": X is a page of the Settings window.
        static void SettingsPaths(List<string> files)
        {
            List<string> pages = new List<string>();
            foreach (SettingPage p in SettingsCatalog.Pages) pages.Add(p.Title);
            int n = 0;
            foreach (string f in files)
                foreach (string rest in After(Text(f), "Settings"))
                {
                    n++;
                    T.Check(StartsWithName(rest, pages), "docs: " + f + " names a Settings page that is there: Settings > " + Clip(rest));
                }
            T.Check(n > 30, "docs: Settings paths are checked (" + n + ")");
            T.Check(SettingsCatalog.Find("signin").Page == SettingsCatalog.Intune && SettingsCatalog.Find("signin").Title == "Intune sign-in", "docs: Intune sign-in is on Intune / cloud");
            T.Check(SettingsCatalog.Find("securitycheck").Page == SettingsCatalog.Data && SettingsCatalog.Page(SettingsCatalog.Data).Title == "Data and privacy", "docs: Security check of this PC is on Data and privacy");
            T.Check(SettingsCatalog.Find("agentupdate").Page == SettingsCatalog.Storage, "docs: Update the agents is on Agents and updates");
        }

        static string Bare(string menuText)
        {
            return menuText == null ? null : menuText.Replace("…", "").Trim();
        }

        // "Customers > X": X is in the Customers menu.
        static void CustomersPaths(List<string> files)
        {
            List<string> names = new List<string>();
            foreach (DeviceMenuEntry e in DeviceMenu.ForCustomers("Contoso", true, false))
            {
                string b = Bare(e.Text);
                if (string.IsNullOrEmpty(b)) continue;
                // "Check my setup: Contoso" is written as Check my setup.
                if (b.StartsWith("Check my setup", StringComparison.Ordinal)) b = "Check my setup";
                names.Add(b);
            }
            // History keeps the names of its time: the What's new of earlier versions in docs/HISTORY.md names the entry as it was
            // before 3.1.5 (V315NamesTests checks that nothing outside history does).
            names.Add("Publish agent update");
            int n = 0;
            foreach (string f in files)
                foreach (string rest in After(Text(f), "Customers"))
                {
                    n++;
                    T.Check(StartsWithName(rest, names), "docs: " + f + " names an entry of the Customers menu: Customers > " + Clip(rest));
                }
            T.Check(n > 20, "docs: Customers paths are checked (" + n + ")");
        }

        // "Devices > X": X is in the Devices menu, on either side, or is the switch, a fixed entry or the demos.
        static void DevicesPaths(List<string> files)
        {
            List<string> names = new List<string>
            {
                DeviceSides.Name(DeviceSides.Intune), DeviceSides.Name(DeviceSides.Sccm),
                "Demos", "Get started", "Overview", "Recent devices", "Use this enrollment as the reference", "Clear the reference",
                // Not TrackVice's menu: the Intune admin center has a Devices page too.
                "Scripts and remediations",
                // The classic Devices menu entry of the Mobile page (3.1), added by the main window.
                "Phones and tablets in Intune"
            };
            foreach (string side in new string[] { DeviceSides.Intune, DeviceSides.Sccm })
                foreach (DeviceMenuEntry e in DeviceMenu.For(side))
                {
                    string b = Bare(e.Text);
                    if (!string.IsNullOrEmpty(b) && !b.StartsWith("Demo: ", StringComparison.Ordinal)) names.Add(b);
                }
            int n = 0;
            foreach (string f in files)
                foreach (string rest in After(Text(f), "Devices"))
                {
                    n++;
                    T.Check(StartsWithName(rest, names), "docs: " + f + " names an entry of the Devices menu: Devices > " + Clip(rest));
                    // The side switch is followed by an entry of that side.
                    foreach (string side in new string[] { DeviceSides.Intune, DeviceSides.Sccm })
                    {
                        string head = DeviceSides.Name(side) + " > ";
                        if (!rest.StartsWith(head, StringComparison.Ordinal)) continue;
                        List<string> of = new List<string>();
                        foreach (DeviceMenuEntry e in DeviceMenu.For(side)) if (!string.IsNullOrEmpty(e.Text)) of.Add(Bare(e.Text));
                        T.Check(StartsWithName(rest.Substring(head.Length), of), "docs: " + f + " names an entry of the " + head + "side: " + Clip(rest));
                    }
                    if (rest.StartsWith("Demos > ", StringComparison.Ordinal))
                    {
                        List<string> demos = new List<string>();
                        foreach (string side in new string[] { DeviceSides.Intune, DeviceSides.Sccm })
                            foreach (DeviceMenuEntry e in DeviceMenu.For(side))
                                if (e.Text != null && e.Text.StartsWith("Demo: ", StringComparison.Ordinal))
                                {
                                    string d = e.Text.Substring(6);
                                    demos.Add(char.ToUpperInvariant(d[0]) + d.Substring(1));
                                }
                        T.Check(StartsWithName(rest.Substring(8), demos), "docs: " + f + " names a demo that is there: " + Clip(rest));
                    }
                }
            T.Check(n > 30, "docs: Devices paths are checked (" + n + ")");
        }

        // The anchor GitHub gives a heading: lower case, letters, digits, spaces as hyphens, the rest left out.
        public static string Slug(string heading)
        {
            StringBuilder b = new StringBuilder();
            foreach (char c in heading.Trim().ToLowerInvariant())
            {
                if (char.IsLetterOrDigit(c) || c == '-' || c == '_') b.Append(c);
                else if (c == ' ') b.Append('-');
            }
            return b.ToString();
        }

        static HashSet<string> Anchors(string file)
        {
            HashSet<string> l = new HashSet<string>();
            bool code = false;
            foreach (string line in Text(file).Split('\n'))
            {
                if (line.StartsWith("```", StringComparison.Ordinal)) code = !code;
                if (code) continue;
                Match m = Regex.Match(line, "^#{1,6} (.+)$");
                if (m.Success) l.Add(Slug(m.Groups[1].Value));
            }
            return l;
        }

        // Every link from one doc to another, or to a part of one, reaches a file and a heading that are there.
        static void Links(List<string> files)
        {
            int n = 0;
            Regex link = new Regex(@"\]\(([^)\s]+)\)|<img src=""([^""]+)""");
            foreach (string f in files)
            {
                string dir = Path.GetDirectoryName(f);
                foreach (Match m in link.Matches(Text(f)))
                {
                    string target = m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value;
                    if (target.StartsWith("http", StringComparison.Ordinal) || target.StartsWith("mailto:", StringComparison.Ordinal) || target.StartsWith("../../", StringComparison.Ordinal)) continue;
                    n++;
                    string path = target, anchor = null;
                    int h = target.IndexOf('#');
                    if (h >= 0) { path = target.Substring(0, h); anchor = target.Substring(h + 1); }
                    string full = path.Length == 0 ? f : Path.Combine(dir, path);
                    bool there = File.Exists(full) || Directory.Exists(full);
                    T.Check(there, "docs: " + f + " links to a file that is there: " + target);
                    if (there && anchor != null && full.EndsWith(".md", StringComparison.Ordinal))
                        T.Check(Anchors(full).Contains(anchor), "docs: " + f + " links to a heading that is there: " + target);
                }
            }
            T.Check(n > 100, "docs: links between the docs are checked (" + n + ")");
        }

        // The quick start starts with the shortest way to a first device, and points at the troubleshooting index.
        static void QuickStart()
        {
            string q = Text(Path.Combine("docs", "QUICKSTART.md"));
            int shortWay = q.IndexOf("\n## The short way\n", StringComparison.Ordinal);
            T.Check(shortWay > 0 && shortWay < q.IndexOf("\n## 1. Download and start\n", StringComparison.Ordinal), "docs: QUICKSTART starts with the short way");
            T.Check(q.Contains("TROUBLESHOOTING.md"), "docs: QUICKSTART links the troubleshooting index");
            // The buttons the short way names are the ones Set up a customer shows.
            SetupWizardState s = new SetupWizardState();
            s.Destination = SetupDestinations.Azure;
            T.Check(q.Contains("**" + SetupWizard.NextButton(s, SetupWizard.Storage, false) + "**"), "docs: the short way names the Storage button");
            T.Check(q.Contains("**" + SetupWizard.NextButton(s, SetupWizard.Customer, false) + "**"), "docs: the short way names the Customer button");
            string readme = Text("README.md");
            T.Check(readme.Contains("docs/TROUBLESHOOTING.md"), "docs: README links the troubleshooting index");
        }

        // The troubleshooting index covers the common cases, with the words the code uses.
        static void Troubleshooting()
        {
            string path = Path.Combine("docs", "TROUBLESHOOTING.md");
            T.Check(File.Exists(path), "docs: TROUBLESHOOTING.md is there");
            if (!File.Exists(path)) return;
            string t = Text(path);
            T.Check(t.Contains("| What you see | Usual cause | Fix |"), "docs: the index has symptom, cause and fix");
            T.Check(t.Contains("No deployments in this period.") && t.Contains("**30 d**"), "docs: an empty list and the period");
            T.Check(t.Contains(AgentVersions.Cell("2.8.0", "2.9.0").Substring("2.8.0".Length).Trim()), "docs: the Agent column's mark for an older agent");
            T.Check(t.Contains("403") && t.Contains("AuthenticationFailed") && t.Contains("AuthorizationFailure"), "docs: 403 on links");
            T.Check(t.Contains("**Hosted storage**") && t.Contains("not in the menus"), "docs: Hosted storage is not shown on a PC that never set it up");
            T.Check(t.Contains("every 30 minutes during a deployment and every 6 hours after it")
                && AgentUpdate.DeployingEvery == TimeSpan.FromMinutes(30) && AgentUpdate.Every == TimeSpan.FromHours(6), "docs: the agents' update interval is the code's");
        }

        // The example names in the docs are the ones the naming styles make.
        static void Naming()
        {
            NamingContext c = new NamingContext();
            c.Customer = "Northwind";
            c.Region = "westeurope";
            NamingPattern caf = NamingPattern.Of(NamingPattern.Caf), classic = NamingPattern.Of(NamingPattern.Classic);
            string cafAccount = TrackVice.Naming.Suggest(NameKind.StorageAccount, c, caf), cafGroup = TrackVice.Naming.Suggest(NameKind.ResourceGroup, c, caf);
            string oldAccount = TrackVice.Naming.Suggest(NameKind.StorageAccount, c, classic), oldGroup = TrackVice.Naming.Suggest(NameKind.ResourceGroup, c, classic);
            foreach (string f in new string[] { Path.Combine("docs", "QUICKSTART.md"), Path.Combine("docs", "AGENT.md"), Path.Combine("docs", "REFERENCE.md") })
            {
                string t = Text(f);
                // The quick start shows the names of a new PC; the classic names are in the guide and the reference.
                T.Check(t.Contains("`" + cafAccount + "` in `" + cafGroup + "`"), "docs: " + f + " shows the CAF names " + cafAccount + " and " + cafGroup);
                if (!f.EndsWith("QUICKSTART.md", StringComparison.Ordinal))
                    T.Check(t.Contains("`" + oldAccount + "` in `" + oldGroup + "`"), "docs: " + f + " shows the classic names " + oldAccount + " and " + oldGroup);
            }
        }
    }
}
