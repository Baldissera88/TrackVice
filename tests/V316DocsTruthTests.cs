namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text.RegularExpressions;

    // 3.1.6: sentences that a security officer can check against the code are true, on every page that says them.
    public static class V316DocsTruthTests
    {
        public static void Run()
        {
            WhatTheAgentSends();
            WhatStays();
            LinksAndKeys();
            Updates();
            NoBlanketPhrases();
            PolicyViceDownload();
            Release();
        }

        static string Doc(string path)
        {
            return File.ReadAllText(path).Replace("\r\n", "\n");
        }

        static string Part(string text, string from, string to)
        {
            int a = text.IndexOf(from, StringComparison.Ordinal);
            if (a < 0) return "";
            int b = text.IndexOf(to, a + from.Length, StringComparison.Ordinal);
            return b < 0 ? text.Substring(a) : text.Substring(a, b - a);
        }

        static List<string> Pages()
        {
            List<string> l = new List<string> { "README.md", "SECURITY.md" };
            foreach (string f in Directory.GetFiles("docs", "*.md"))
            {
                string n = Path.GetFileName(f);
                if (n != "HISTORY.md" && n != "RELEASE.md" && n != "TESTING.md") l.Add(f);
            }
            return l;
        }

        // Wherever "what the agent sends" is answered: the sign-in name, the serial number, and the MDM logs without masking.
        static void WhatTheAgentSends()
        {
            string code = Doc("src/Agent.cs");
            T.Check(code.Contains("m[\"user\"] = Who.Upn(s);"), "sends: the code puts the sign-in name in the list metadata");
            string[][] parts =
            {
                new string[] { "README.md", Part(Doc("README.md"), "\n## Is it safe?", "\n## ") },
                new string[] { "docs/AGENT-START.md", Part(Doc("docs/AGENT-START.md"), "**What does it send?**", "\n\n") },
                new string[] { "docs/AGENT.md", Part(Doc("docs/AGENT.md"), "\n## What is uploaded, and security", "| The customer code |") },
                new string[] { "docs/SECURITY-SUMMARY.md", Part(Doc("docs/SECURITY-SUMMARY.md"), "\n## What leaves a device", "\n## ") },
                new string[] { "SECURITY.md", Part(Doc("SECURITY.md"), "\n## What the agent does on a device", "\n## ") },
                new string[] { "docs/DATA-PROTECTION.md", Doc("docs/DATA-PROTECTION.md") },
            };
            foreach (string[] p in parts)
            {
                T.Check(p[1].Contains("sign-in name") && p[1].Contains("serial number"), "sends: " + p[0] + " names the sign-in name and the serial number");
                T.Check(p[1].Contains("MDM") && Regex.IsMatch(p[1], "unmasked|not masked|without masking|neither is the MDM pack"), "sends: " + p[0] + " says the MDM logs are not masked");
            }
        }

        // The files and the folder go; the time zone and location settings stay.
        static void WhatStays()
        {
            string privacy = Doc("docs/PRIVACY.md"), sec = Doc("SECURITY.md"), agent = Doc("docs/AGENT.md");
            T.Check(!privacy.Contains("**Stays** after the agent ends"), "stays: PRIVACY.md does not say that the folder stays");
            T.Check(privacy.Contains("Removed when the agent ends. TrackVice.exe itself, and then the folder, go at the next restart"), "stays: PRIVACY.md says when the folder goes");
            T.Check(privacy.Contains(@"`HKLM\" + LiveViewWriter.OwnerKey + "`"), "stays: PRIVACY.md lists the live view key");
            foreach (string t in new string[] { privacy, sec, agent, Doc("docs/REMOVE.md"), Doc("docs/SECURITY-SUMMARY.md") })
                T.Check(t.Contains("automatic time zone") && t.IndexOf("location", StringComparison.OrdinalIgnoreCase) > 0, "stays: the exception, time zone and location, is told");
            T.Check(AutoTimeZone.On == 3 && AutoTimeZone.LocationKey.EndsWith("location", StringComparison.Ordinal), "stays: the code allows location");
        }

        static void LinksAndKeys()
        {
            string agent = Doc("docs/AGENT.md"), sec = Doc("SECURITY.md");
            string got = Part(agent, "| A link or customer code got out |", "\n");
            T.Check(got.Contains("**Customer code… > Make new links**") && got.Contains("30 seconds") && !got.Contains("Rotate"), "links: a leaked code is answered with Make new links");
            string key = Part(agent, "| The storage account key got out,", "\n");
            T.Check(key.Contains("Only then rotate") && key.Contains("**A rotation stops every link signed with that key**"), "links: when a key rotation is needed, and what it stops");
            T.Check(sec.Contains("The upload link and the viewer link: 2 years") && AddCustomerRun.LinkDays == 730 && OwnStorage.AgentLinkDays == 1826 && sec.Contains("5 years in Hosted storage"), "links: how long they work is the code's");
            T.Check(!sec.Contains("with a link that can only add files") && sec.Contains("add and overwrite files, but not read, list or delete them"), "links: the upload link can overwrite");
            foreach (string f in Pages())
                T.Check(!Regex.IsMatch(Doc(f), @"\*\*New (agent )?links\*\*"), "links: " + f + " names the button Make new links");
            string win32 = Part(agent, "\n## Alternative: a Win32 app", "\n## ");
            T.Check(win32.Contains("**Not recommended as a required app.**") && win32.Contains("remove the assignment"), "links: the Win32 app brings the agent back, and the page says so");
            T.Check(sec.Contains("for every permission the tenant ever approved for that app") && sec.Contains("`trackvice-setup-updatekey`"), "links: what the approval covers, and who reads the Key Vault");
        }

        // The update waits only for what UpdateGate.InstallReason names.
        static void Updates()
        {
            string t = Doc("docs/TROUBLESHOOTING.md"), r = Doc("docs/REFERENCE.md");
            T.Check(!t.Contains("while TrackVice follows a deployment on this device, because the update restarts") && !t.Contains("does not update while it follows"), "updates: TROUBLESHOOTING.md has no refusal that is gone");
            T.Check(t.Contains("Following a deployment on this or another device does not stop it"), "updates: TROUBLESHOOTING.md says what does not stop it");
            UpdateContext c = new UpdateContext();
            c.Window = true;
            c.Deploying = true;
            T.Check(UpdateGate.InstallReason(c) == null && UpdateGate.Reason(c) == null, "updates: following a deployment stops neither the check nor the install");
            T.Check(r.Contains("Following a deployment does not stop it."), "updates: REFERENCE.md says so for the check");
            T.Check(r.Contains("There is no such read in Windows PE, as SYSTEM") && FeedbackGate.Reason(c) != null, "updates: REFERENCE.md says when the agent versions are not read");
        }

        // Absolute phrases that the code does not keep.
        static void NoBlanketPhrases()
        {
            string[] bad =
            {
                "The agent only reads. It adds", "it does not change the device", "and nothing else.** ", "writes nothing to the device except", "The account is private, HTTPS",
                "Nothing you do is ever", "100 % secure", "completely secure", "fully anonymous", "cannot be hacked", "GDPR compliant", "never leaves", "nothing leaves", "no personal data",
            };
            foreach (string f in Pages())
            {
                string t = Doc(f);
                foreach (string b in bad) T.Check(t.IndexOf(b, StringComparison.OrdinalIgnoreCase) < 0, "phrases: " + f + " does not say \"" + b.Trim() + "\"");
                T.Check(!Regex.IsMatch(t, "anonymous usage data", RegexOptions.IgnoreCase), "phrases: " + f + " calls usage data by one name");
            }
            string p = Doc("docs/PRIVACY.md");
            T.Check(p.Contains("Under the GDPR it is **pseudonymous**") && p.Contains("The app calls it anonymous"), "phrases: PRIVACY.md says what usage data is");
        }

        // The agent asks GitHub for nothing unless it is turned on: the same on every page that names it.
        static void PolicyViceDownload()
        {
            T.Check(Doc("README.md").Contains("The agent asks GitHub for nothing unless you turn that on"), "policyvice: README.md");
            T.Check(Doc("docs/YOUR-ENVIRONMENT.md").Contains("**Nothing, unless you turn it on.**"), "policyvice: YOUR-ENVIRONMENT.md");
            T.Check(Doc("SECURITY.md").Contains("It asks GitHub for a PolicyVice only when that is turned on; it is off by default."), "policyvice: SECURITY.md");
            T.Check(Doc("docs/PRIVACY.md").Contains("**Nothing by default.** When the download of PolicyVice is turned on"), "policyvice: PRIVACY.md");
            T.Check(Part(Doc("docs/AGENT.md"), "\n## The MDM pack", "\n## ").Contains("unless the download of PolicyVice is turned on; it is off by default"), "policyvice: AGENT.md");
            T.Check(Doc("SECURITY.md").Contains("Agents of 3.1.5 and older download it unless that is turned off"), "policyvice: what older agents do");
        }

        // A release publishes the files that were tested, and the placeholder for the release key is handled.
        static void Release()
        {
            string ps = Doc("release.ps1");
            int publish = ps.IndexOf("# Publish the files that were built and tested.", StringComparison.Ordinal), prepare = ps.IndexOf("# Prepare: build and sign.", StringComparison.Ordinal);
            T.Check(publish > 0 && publish < prepare, "release: publishing comes before, and apart from, the build");
            string pub = publish > 0 && prepare > publish ? ps.Substring(publish, prepare - publish) : "";
            T.Check(!pub.Contains("build.ps1") && !pub.Contains("candle") && !pub.Contains("Invoke-Sign") && pub.TrimEnd().EndsWith("return\n}", StringComparison.Ordinal), "release: -Publish builds and signs nothing, and ends there");
            int hashes = pub.IndexOf("Assert-Hashes -List $list", StringComparison.Ordinal), create = pub.IndexOf("'release', 'create'", StringComparison.Ordinal),
                down = pub.IndexOf("release download", StringComparison.Ordinal), open = pub.IndexOf("--draft=false", StringComparison.Ordinal);
            T.Check(hashes > 0 && hashes < create && create < down && down < open && pub.Contains("'--draft'"), "release: the hashes first, then a draft, then its files again, then public");
            T.Check(ps.Substring(prepare).IndexOf("'release', 'create'", StringComparison.Ordinal) < 0, "release: preparing publishes nothing");
            T.Check(Doc("sums.sh").Contains("printf '# TrackVice %s\\n'"), "release: sums.sh writes the version line");

            string rc = Doc("release-check.sh");
            T.Check(rc.Contains("RELEASE-KEY-FINGERPRINT") && rc.Contains("It was built or changed after ./package.sh") && rc.Contains("is not TrackVice.exe. Run ./package.sh"), "release: release-check.sh looks at the placeholder, the hashes and the exe in the MSI");
            string sec = Doc("SECURITY.md");
            int marks = Regex.Matches(sec, "RELEASE-KEY-FINGERPRINT").Count;
            if (ReleaseSignature.Configured) T.Check(marks == 0 && sec.Contains("-----BEGIN PUBLIC KEY-----"), "release: with a release key, SECURITY.md has its fingerprint and the key");
            else T.Eq(1, marks, "release: without a release key, SECURITY.md has the placeholder on one line");
            T.Check(sec.Contains("**In PowerShell, step by step**") && sec.Contains("Get-FileHash") && sec.Contains("Select-String -Path .\\SHA256SUMS.txt"), "release: how to check a download in PowerShell");

            string doc = Doc("docs/RELEASE.md");
            T.Check(doc.Contains("**The official build is the one `package.sh` makes**") && !doc.Contains("It builds and signs again"), "release: RELEASE.md says which build is the official one");
            T.Check(doc.Contains("`Released` in `src/LiveViewPage.cs`") && doc.Contains("- [ ] What's new in `README.md` names this version") && doc.Contains("immutable releases"), "release: the checklist");

            string ci = Doc(".github/workflows/build.yml");
            T.Check(ci.Contains("sha256sum TrackVice.exe") && ci.Contains("./release-check.sh --no-tests") && !ci.Contains("gh release"), "release: the build shows the hash, runs the checks and publishes nothing");
            T.Check(Doc(".gitattributes").Contains("* text=auto eol=lf"), "release: the scripts have the same bytes in every checkout");
        }
    }
}
