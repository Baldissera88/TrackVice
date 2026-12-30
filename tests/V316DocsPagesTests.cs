namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text.RegularExpressions;

    // 3.1.6: the pages a customer needs for an approval, the Danish pages, and the anchors that the program opens.
    public static class V316DocsPagesTests
    {
        public static void Run()
        {
            Approval();
            Danish();
            Anchors();
            Lengths();
            Licence();
        }

        static string Doc(string path)
        {
            return File.ReadAllText(path).Replace("\r\n", "\n");
        }

        static int Words(string text)
        {
            return text.Split(new char[] { ' ', '\n', '\t' }, StringSplitOptions.RemoveEmptyEntries).Length;
        }

        static void Approval()
        {
            string readme = Doc("README.md"), start = Doc("docs/README.md");
            int at = readme.IndexOf("\n## Documentation\n", StringComparison.Ordinal);
            string list = readme.Substring(at, readme.IndexOf("\n## ", at + 5, StringComparison.Ordinal) - at);
            foreach (string f in new string[] { "DATA-PROTECTION.md", "SECURITY-SUMMARY.md", "REQUIREMENTS.md", "SUPPORT.md", "REMOVE.md" })
            {
                T.Check(File.Exists("docs/" + f), "pages: docs/" + f + " is there");
                T.Check(list.Contains("](docs/" + f + ")"), "pages: the Documentation list of the README links " + f);
                T.Check(start.Contains("](" + f + ")"), "pages: docs/README.md links " + f);
                if (File.Exists("docs/" + f)) T.Check(Words(Doc("docs/" + f)) < 1300, "pages: " + f + " is short (" + Words(Doc("docs/" + f)) + ")");
            }

            string data = Doc("docs/DATA-PROTECTION.md");
            T.Check(data.Contains("| The customer (the organization whose devices are set up) | Controller |") && data.Contains("Acts for the customer") && data.Contains("The author processes nothing and receives nothing of it"), "data sheet: the three roles");
            T.Check(data.Contains("Name and sign-in name (UPN)") && data.Contains("serial number") && data.Contains("uploaded unmasked"), "data sheet: the sign-in name, the serial number and the pack without masking");
            T.Check(data.Contains("30 days, or 90, 180 or 365 when chosen") && string.Join(",", Array.ConvertAll(Retention.SessionChoices, delegate (int d) { return d.ToString(); })) == "30,90,180,365", "data sheet: how long uploads are kept is the code's");
            T.Check(data.Contains("Downloaded logs 30 days, recent devices 90 days") && DeviceLogs.KeepDays == 30 && RecentStore.MaxAgeDays == 90, "data sheet: how long the PC keeps things is the code's");
            T.Check(data.Contains("48 hours after the setup, at most 30 days") && AgentLifetime.DefaultKeepHours == 48 && AgentLifetime.DefaultMaxDays == 30, "data sheet: the lifetime of the agent is the code's");
            T.Check(data.Contains("## Answer a request from a person") && data.Contains("](PRIVACY.md#one-device)") && data.Contains("**pseudonymous**"), "data sheet: requests, deletion and usage data");

            string sum = Doc("docs/SECURITY-SUMMARY.md");
            foreach (string h in new string[] { "## What it is", "## What runs where, and as whom", "## What it can change", "## Addresses", "## What leaves a device", "## Secrets, and where they are", "## Updates, and how they are checked", "## Known limits", "## What to allow, and recommended settings", "## Roll back" })
                T.Check(sum.Contains("\n" + h + "\n"), "summary: has " + h);
            T.Check(sum.Contains("valid 2 years") && AddCustomerRun.LinkDays == 730, "summary: how long the links work is the code's");

            string req = Doc("docs/REQUIREMENTS.md");
            T.Check(req.Contains("Versions of Configuration Manager: not stated") && req.Contains("\"Not stated\" means"), "requirements: what nobody promised says not stated");
            T.Check(req.Contains("Windows Enterprise E3 or E5, Microsoft 365 F3, E3 or E5, Education A3 or A5, or VDA") && Doc("src/SetupWizardStatus.cs").Contains("Windows Enterprise E3 or E5, Microsoft 365 F3, E3 or E5, Education A3 or A5, or VDA"), "requirements: the licences are the ones the app names");
            T.Check(req.Contains("storage account key access") && req.Contains("public network access"), "requirements: what an Azure Policy must allow");

            string sup = Doc("docs/SUPPORT.md");
            T.Check(sup.Contains("**best effort**") && sup.Contains("no promised answer time"), "support: best effort by one author");
            T.Check(!Regex.IsMatch(sup, @"within \d+ (working )?(day|hour)", RegexOptions.IgnoreCase), "support: no answer time is promised");
            T.Check(sup.Contains("security/advisories/new"), "support: how to report a vulnerability");

            string rem = Doc("docs/REMOVE.md");
            T.Check(rem.Contains("/agent-remove") && rem.Contains(@"HKCU\Software\TrackVice") && rem.Contains(@"%LOCALAPPDATA%\TrackVice") && rem.Contains("Microsoft Graph Command Line Tools") && rem.Contains("location service"), "remove: the devices, the PC, the approval in Entra ID and what stays on a device");
            T.Check(rem.Contains("**" + Agent.TaskName + "**") || rem.Contains("'" + Agent.TaskName + "'"), "remove: the name of the task is the code's");
        }

        static void Danish()
        {
            string readme = Doc("README.md"), start = Doc("docs/README.md");
            foreach (string f in new string[] { "README.md", "SIKKERHED.md", "DATABESKYTTELSE.md" })
            {
                string p = "docs/da/" + f;
                T.Check(File.Exists(p), "danish: " + p + " is there");
                if (!File.Exists(p)) continue;
                string t = Doc(p);
                T.Check(readme.Contains("](docs/da/" + f + ")") && start.Contains("](da/" + f + ")"), "danish: the README and the documentation start page link " + f);
                T.Check(t.Contains("](../../README.md)"), "danish: " + f + " links back to the front page");
                T.Check(t.Contains("De engelske sider gælder"), "danish: " + f + " says that the English pages decide");
                // Every link reaches a file and a heading that are there.
                foreach (Match m in Regex.Matches(t, @"\]\(([^)\s]+)\)"))
                {
                    string target = m.Groups[1].Value;
                    if (target.StartsWith("http", StringComparison.Ordinal)) continue;
                    int h = target.IndexOf('#');
                    string file = h == 0 ? p : Path.Combine("docs/da", h < 0 ? target : target.Substring(0, h));
                    T.Check(File.Exists(file), "danish: " + f + " links a file that is there: " + target);
                    if (h >= 0 && File.Exists(file)) T.Check(Headings(file).Contains(target.Substring(h + 1)), "danish: " + f + " links a heading that is there: " + target);
                }
            }
            T.Check(readme.Contains("På dansk: "), "danish: the README says På dansk");
            string first = Doc("docs/da/README.md"), sec = Doc("docs/da/SIKKERHED.md"), data = Doc("docs/da/DATABESKYTTELSE.md");
            // The names of buttons and menus stay as they are in the app.
            T.Check(first.Contains("**Set up a customer**") || first.Contains("**Vælg Set up a customer.**"), "danish: Set up a customer keeps its name");
            T.Check(first.Contains("**Devices > Intune / cloud > Autopilot in Intune**") && first.Contains("**Copy message to admin**") && first.Contains("**" + FirstRun.DemoTitle + "**"), "danish: the first look, with the names of the app");
            T.Check(sec.Contains("Agenten spørger ikke GitHub om noget") && sec.Contains("**ikke** maskeret"), "danish: GitHub, and what is not masked");
            T.Check(data.Contains("Dataansvarlig") && data.Contains("databehandler") && data.Contains("loginnavn (UPN)") && data.Contains("serienummer") && data.Contains("**pseudonymt**"), "danish: roles, personal data and usage data");
        }

        static HashSet<string> Headings(string file)
        {
            HashSet<string> l = new HashSet<string>();
            bool code = false;
            foreach (string line in Doc(file).Split('\n'))
            {
                if (line.TrimStart().StartsWith("```", StringComparison.Ordinal)) code = !code;
                if (code) continue;
                Match m = Regex.Match(line, "^#{1,6} (.+)$");
                if (m.Success) l.Add(DocsTests.Slug(m.Groups[1].Value));
                foreach (Match a in Regex.Matches(line, "<a id=\"([^\"]+)\"></a>")) l.Add(a.Groups[1].Value);
            }
            return l;
        }

        // Every page and part of a page that the program or its scripts name is there.
        static void Anchors()
        {
            int n = 0;
            List<string> files = new List<string>(Directory.GetFiles("src", "*.cs"));
            files.AddRange(Directory.GetFiles("agent", "*.ps1"));
            files.AddRange(Directory.GetFiles(Path.Combine(".github", "ISSUE_TEMPLATE"), "*.yml"));
            files.Add(Path.Combine(".github", "RELEASE_TEMPLATE.md"));
            foreach (string f in files)
                foreach (Match m in Regex.Matches(Doc(f), @"TrackVice/blob/main/((?:docs/(?:da/)?)?[A-Z-]+\.md)(?:#([a-z0-9_-]+))?|\bdocs/([A-Z-]+\.md)(?:#([a-z0-9_-]+))?"))
                {
                    string page = m.Groups[1].Success ? m.Groups[1].Value : "docs/" + m.Groups[3].Value;
                    string anchor = m.Groups[2].Success ? m.Groups[2].Value : m.Groups[4].Value;
                    n++;
                    T.Check(File.Exists(page), "anchors: " + Path.GetFileName(f) + " names " + page + ", which is there");
                    if (anchor.Length > 0 && File.Exists(page)) T.Check(Headings(page).Contains(anchor), "anchors: " + Path.GetFileName(f) + " opens a part that is there: " + page + "#" + anchor);
                }
            T.Check(n >= 8, "anchors: the pages the program names are read (" + n + ")");
            T.Check(Headings("docs/PRIVACY.md").Contains("anonymous-usage-data") && Headings("docs/PRIVACY.md").Contains("usage-data-optional"), "anchors: the old anchor of usage data still works");
        }

        static void Lengths()
        {
            int words = Words(Doc("README.md"));
            T.Check(words < 1200, "length: the README is under 1,200 words (" + words + ")");
            T.Check(Words(Doc("docs/AGENT.md")) < 23500 && Words(Doc("docs/REFERENCE.md")) < 19500, "length: AGENT.md and REFERENCE.md did not grow back (" + Words(Doc("docs/AGENT.md")) + ", " + Words(Doc("docs/REFERENCE.md")) + ")");
        }

        static void Licence()
        {
            string flat = Regex.Replace(Doc("LICENSE"), @"\s+", " ");
            T.Check(flat.Contains("You may adapt the scripts in the folder agent/ for your own use.") && flat.Contains("except for adapting the scripts in the folder agent/ as section 1 allows"), "license: the scripts in agent/ may be adapted for own use");
            T.Check(flat.Contains("PolicyVice is not covered by this license: it has its own license"), "license: PolicyVice has its own license");
            string r = Doc("README.md");
            string plain = r.Substring(r.IndexOf("\n## License\n", StringComparison.Ordinal));
            T.Check(plain.Contains("**In plain words:**") && plain.Contains("A consultant may bill for the time spent using it") && plain.Contains("No warranty") && plain.Contains("The license decides, not this summary"), "license: in plain words in the README");
        }
    }
}
