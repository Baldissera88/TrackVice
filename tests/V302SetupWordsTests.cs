namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text.RegularExpressions;

    // 3.0.2: the setup path says one thing, with the same words, and a PC that never set up Hosted storage does not
    // see it. Made-up data.
    public static class V302SetupWordsTests
    {
        public static void Run()
        {
            Needs();
            GetStartedList();
            Checklist();
            Menu();
            Wizard();
            Sources();
            Docs();
        }

        static bool Has(List<SetupNeed> l, string id)
        {
            foreach (SetupNeed n in l) if (n.Id == id) return true;
            return false;
        }

        static void Needs()
        {
            List<SetupNeed> empty = OverviewModel.SetupNeeds(false, false, false, DeviceSides.Both, false);
            T.Check(Has(empty, OverviewModel.Customer) && Has(empty, OverviewModel.Sccm), "needs: an empty PC lists the customer and the SCCM way");
            foreach (SetupNeed n in empty)
            {
                T.Check((n.Title + n.Text + n.ActionText).IndexOf("Add customer", StringComparison.Ordinal) < 0, "needs: no Add customer in " + n.Id);
                T.Check((n.Title + n.Text + n.ActionText).IndexOf("Hosted", StringComparison.Ordinal) < 0, "needs: no Hosted storage in " + n.Id);
            }
            T.Eq("Set up a customer", empty.Find(delegate (SetupNeed n) { return n.Id == OverviewModel.Customer; }).ActionText, "needs: the customer button");
            T.Eq(1, OverviewModel.Missing(empty), "needs: SCCM is not counted as missing when Intune is the other side");
            T.Check(empty.Find(delegate (SetupNeed n) { return n.Id == OverviewModel.Sccm; }).Optional, "needs: the SCCM way is optional");
            List<SetupNeed> sccm = OverviewModel.SetupNeeds(false, false, false, DeviceSides.Sccm, false);
            T.Check(Has(sccm, OverviewModel.Sccm) && OverviewModel.Missing(sccm) == 1, "needs: on the SCCM side it is asked for");
            List<SetupNeed> done = OverviewModel.SetupNeeds(false, true, false, DeviceSides.Both, false);
            T.Eq(0, OverviewModel.Missing(done), "needs: a customer is set up and nothing is missing");
        }

        static void GetStartedList()
        {
            List<GetStartedStep> l = GetStarted.Steps(new GetStartedState());
            T.Eq(3, l.Count, "get started: three rows on a PC without Hosted storage");
            T.Eq(GetStarted.Customer, l[0].Id, "get started: Set up a customer first");
            T.Eq("Set up a customer", l[0].Title, "get started: the row is called what the button says");
            T.Eq("Set up a customer", l[0].Button, "get started: one button");
            T.Eq("Test with one device", l[1].Title, "get started: Test with one device");
            T.Check(l[2].Optional && l[2].Title.StartsWith("SCCM task sequence"), "get started: the SCCM row is optional");
            T.Eq("0 of 2 done \u00b7 SCCM is optional", GetStarted.Progress(l), "get started: the optional row is not counted");
            T.Eq(GetStarted.Customer, GetStarted.Next(l).Id, "get started: the customer is next");
            foreach (GetStartedStep s in l)
            {
                string all = s.Title + " " + s.Text + " " + s.Button + " " + string.Join(" ", s.Needs.ToArray());
                T.Check(all.IndexOf("Hosted", StringComparison.Ordinal) < 0 && all.IndexOf("Coming later", StringComparison.Ordinal) < 0 && all.IndexOf("Add customer", StringComparison.Ordinal) < 0, "get started: old words in " + s.Id);
            }
            GetStartedState one = new GetStartedState();
            one.Customers = one.CustomersWithLocation = one.CustomerStorages = 1;
            one.UploadSeen = true;
            List<GetStartedStep> done = GetStarted.Steps(one);
            T.Eq("2 of 2 done \u00b7 SCCM is optional", GetStarted.Progress(done), "get started: both done");
            T.Check(GetStarted.Next(done) == null, "get started: no next step, though the optional one is open");
            // A PC that has Hosted storage keeps its steps.
            GetStartedState hosted = new GetStartedState();
            hosted.StorageSet = true;
            List<GetStartedStep> h = GetStarted.Steps(hosted);
            T.Eq(5, h.Count, "get started: Hosted storage keeps its five steps");
            T.Eq("Update the agents", h[1].Title, "get started: the publish step uses the button name");
            T.Eq("Set up a customer", h[2].Title, "get started: the customer step uses the entry name");
        }

        static void Checklist()
        {
            List<SetupStep> s = GettingStarted.Steps(GettingStarted.Customers, new FixedSetupFacts(false, false, false, false), false);
            T.Eq(3, s.Count, "checklist: three steps without Hosted storage");
            T.Eq(GettingStarted.Customer, s[0].Id, "checklist: the first step is Set up a customer");
            T.Eq("Set up a customer", s[0].Title, "checklist: the title");
            T.Eq("Test with one device", s[1].Title, "checklist: test");
            T.Eq("Open the device list", s[2].Action, "checklist: the last button");
            foreach (SetupStep x in s)
                T.Check(x.Text.IndexOf("Hosted", StringComparison.Ordinal) < 0 && x.Text.IndexOf("Coming later", StringComparison.Ordinal) < 0 && x.Text.IndexOf("coming later", StringComparison.Ordinal) < 0, "checklist: no Hosted storage in " + x.Id);
            List<SetupStep> own = GettingStarted.Steps(GettingStarted.Own, new FixedSetupFacts(false, false, false, false), false);
            T.Eq("Set up your organization", own[0].Title, "checklist: your own organization");
            List<SetupStep> h = GettingStarted.Steps(GettingStarted.Customers, new FixedSetupFacts(true, false, false, false), true);
            T.Eq(4, h.Count, "checklist: Hosted storage keeps its storage step");
            T.Check(h[0].Text.Contains("Hosted storage"), "checklist: and names it");
            T.Check(GettingStarted.BarText(s).StartsWith("Get started: 0 of 3 done."), "checklist: the bar says Get started: " + GettingStarted.BarText(s));
        }

        static void Menu()
        {
            foreach (DeviceMenuEntry e in DeviceMenu.ForCustomers("Contoso", false))
            {
                T.Check(!e.Later, "menu: nothing is greyed out as coming later: " + e.Text);
                T.Check(e.Id != DeviceMenu.YourStorage && e.Id != DeviceMenu.AddCustomer, "menu: no Hosted storage entry without Hosted storage: " + e.Text);
                T.Check(e.Text == null || e.Text.IndexOf("Add customer", StringComparison.Ordinal) < 0, "menu: no Add customer: " + e.Text);
            }
            bool hosted = false, set = false;
            foreach (DeviceMenuEntry e in DeviceMenu.ForCustomers("Contoso", true))
            {
                if (e.Id == DeviceMenu.YourStorage) hosted = true;
                if (e.Id == DeviceMenu.AddCustomer && e.Text.StartsWith("Add customer")) set = true;
            }
            T.Check(hosted && set, "menu: a PC with Hosted storage keeps both entries as they were");
        }

        static void Wizard()
        {
            SetupWizardState s = new SetupWizardState();
            s.Destination = SetupDestinations.Azure;
            T.Eq("Save the customer", SetupWizard.NextButton(s, SetupWizard.Customer, false), "wizard: the Customer button");
            s.Place = SetupWizard.PlaceCustomer;
            string t = SetupWords.Next(s, SetupWizard.Customer, false);
            // 3.1.5: the sentence no longer names the customer code, which the person never handles on this path.
            T.Check(t.StartsWith("TrackVice saves the customer") && t.IndexOf("customer code", StringComparison.Ordinal) < 0 && t.Contains("Next you choose which devices get the agent."), "wizard: what happens next on the Customer step: " + t);
            T.Check(t.IndexOf("Add the customer", StringComparison.Ordinal) < 0, "wizard: no Add the customer");
            string later = SetupWays.Happens(SetupWays.Later, "Contoso");
            T.Check(later.IndexOf("Add Intune", StringComparison.Ordinal) < 0, "wizard: Later names no old buttons");
            T.Check(SetupWays.Happens(SetupWays.Intune, "Contoso").Contains("TrackVice agent · Contoso"), "wizard: the real script name");
        }

        // No sentence of the setup path uses a name that is not a button any more.
        static void Sources()
        {
            string[] files = { "Ui.Receiver", "SetupWays", "Ui.SetupWays", "SetupWizard", "Ui.SetupWizard", "GetStarted", "Ui.GetStarted", "Welcome", "Ui.Welcome", "DeviceSides", "TsAgentSetup", "Ui.FirstRun", "IntuneScriptCheck" };
            Regex lit = new Regex("\"(?:[^\"\\\\]|\\\\.)*\"");
            string[] bad = { "Add customer", "Getting started", "Add the customer", "New customer with links" };
            foreach (string f in files)
            {
                foreach (string line in File.ReadAllLines(Path.Combine("src", f + ".cs")))
                {
                    if (line.TrimStart().StartsWith("//", StringComparison.Ordinal)) continue;
                    // The Hosted storage windows of a PC that has it keep their names.
                    if (line.Contains("\"Add customer\u2026\"")) continue;
                    foreach (Match m in lit.Matches(line))
                        foreach (string b in bad)
                            if (m.Value.IndexOf(b, StringComparison.Ordinal) >= 0 && b != "New customer with links")
                                T.Check(false, "words: " + f + ".cs has \"" + b + "\" in a string: " + m.Value);
                }
            }
            T.Check(true, "words: the setup files are scanned");
        }

        static string Doc(string path)
        {
            return File.ReadAllText(path).Replace("\r\n", "\n");
        }

        static void Docs()
        {
            // 3.1.5: the README is a front page. The start is two short parts, the features are in docs/FEATURES.md and the
            // What's new of earlier versions is in docs/HISTORY.md.
            string r = Doc("README.md");
            int start = r.IndexOf("\n## Start in 3 minutes\n", StringComparison.Ordinal);
            int then = r.IndexOf("\n## Then follow every step\n", StringComparison.Ordinal);
            int need = r.IndexOf("\n## What you need\n", StringComparison.Ordinal);
            int news = r.IndexOf("\n## What's new in ", StringComparison.Ordinal);
            T.Check(start > 0 && start < then && then < need && need < news, "docs: README order: start in 3 minutes, then follow every step, what you need, what's new");
            string first = need > 0 ? r.Substring(0, need) : r;
            T.Check(first.Contains("images/trackvice-autopilot.png") && first.Contains("docs/QUICKSTART.md") && first.Contains("Set up a customer"), "docs: the first screen has a picture, the quick start and Set up a customer");
            T.Check(first.Split('\n').Length < 70, "docs: the first screen is short (" + first.Split('\n').Length + " lines)");
            int steps = 0;
            foreach (string line in r.Split('\n')) if (Regex.IsMatch(line, "^[123]\\. ")) steps++;
            T.Eq(3, steps, "docs: three steps");
            string history = Doc("docs/HISTORY.md");
            int news30 = history.IndexOf("\n## What's new in 3.0\n", StringComparison.Ordinal);
            int earlier = history.IndexOf("\n## Earlier versions\n", StringComparison.Ordinal);
            T.Check(news30 > 0 && news30 < earlier && history.IndexOf("What's new in 2.9", StringComparison.Ordinal) > earlier, "docs: older What's new is under Earlier versions, in docs/HISTORY.md");
            T.Check(r.IndexOf("What's new in 2.", StringComparison.Ordinal) < 0 && r.IndexOf("What's new in 3.0", StringComparison.Ordinal) < 0, "docs: the README has no What's new of an earlier version");
            T.Check(r.IndexOf("no install", StringComparison.Ordinal) < 0 || r.IndexOf("without an install", StringComparison.Ordinal) >= 0, "docs: the MSI and the portable exe are described as they are");
            foreach (string f in new string[] { "README.md", "docs/FEATURES.md", "docs/QUICKSTART.md", "docs/TROUBLESHOOTING.md" })
            {
                string t = Doc(f);
                foreach (string bad in new string[] { "Add customer", "New agent links", "Coming later", "Get started page" })
                    T.Check(t.IndexOf(bad, StringComparison.Ordinal) < 0, "docs: " + f + " has no \"" + bad + "\"");
            }
            string q = Doc("docs/QUICKSTART.md");
            T.Check(q.IndexOf("Hosted storage", StringComparison.Ordinal) < 0 || q.IndexOf("a PC that has", StringComparison.Ordinal) >= 0, "docs: QUICKSTART names Hosted storage only for a PC that has it");
            T.Check(Doc("docs/REFERENCE.md").Contains("## Hosted storage and the separate windows"), "docs: the Hosted storage windows moved to the reference");
        }
    }
}
