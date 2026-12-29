namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;

    // 3.1.6: Get started counts a customer as done whichever way it was set up, the first page has the two quick looks,
    // and the places it names exist in the layout in use.
    public static class V316SetupGetStartedTests
    {
        static Customer C(string location, string tenant, string sccm)
        {
            Customer c = new Customer();
            c.Name = "Tailspin Toys";
            c.AgentLocation = location;
            c.Tenant = tenant;
            c.SccmServer = sccm;
            return c;
        }

        static Customer Unread()
        {
            Customer c = C("", "", "");
            c.UnreadLink = "locked";
            return c;
        }

        static GetStartedState Of(params Customer[] all)
        {
            GetStartedState s = new GetStartedState();
            foreach (Customer c in all) s.Take(c);
            return s;
        }

        static GetStartedStep Step(List<GetStartedStep> l, string id)
        {
            return l.Find(delegate (GetStartedStep x) { return x.Id == id; });
        }

        public static void Run()
        {
            Kinds();
            Window();
            Checklist();
            FirstPage();
            Paths();
        }

        static void Kinds()
        {
            T.Eq(ReadyKind.Storage, CustomerReady.Of(C("https://sttailspintv01.blob.core.windows.net/trackvice?sig=x", "", "")), "kind: customer storage");
            T.Eq(ReadyKind.Storage, CustomerReady.Of(C(@"\\FS01\TrackVice$\Tailspin", "", "CM01")), "kind: a file share");
            T.Eq(ReadyKind.Intune, CustomerReady.Of(C("", "tailspintoys.onmicrosoft.com", "")), "kind: Intune only, or Status through Intune");
            T.Eq(ReadyKind.Intune, CustomerReady.Of(C("", "tailspintoys.onmicrosoft.com", "CM01")), "kind: a site server beside a tenant does not undo it");
            T.Eq(ReadyKind.Sccm, CustomerReady.Of(C("", "", "CM01")), "kind: only a site server");
            T.Eq(ReadyKind.Unread, CustomerReady.Of(Unread()), "kind: a link that cannot be read now");
            T.Eq(ReadyKind.None, CustomerReady.Of(null), "kind: nobody");
            T.Check(CustomerReady.OnlyIntune(new Customer[] { C("", "a.example", ""), C("", "", "CM01") }) && !CustomerReady.OnlyIntune(new Customer[] { C("", "a.example", ""), C(@"\\FS01\a", "", "") }) && !CustomerReady.OnlyIntune(new Customer[0]), "kind: only Intune, when no customer has an agent");
        }

        static void Window()
        {
            foreach (Customer c in new Customer[] { C(@"\\FS01\TrackVice$\Tailspin", "", ""), C("", "tailspintoys.onmicrosoft.com", ""), C("https://sttailspintv01.blob.core.windows.net/trackvice?sig=x", "", "") })
            {
                GetStartedStep st = Step(GetStarted.Steps(Of(c)), GetStarted.Customer);
                T.Check(st.IsDone && string.IsNullOrEmpty(st.Reason), "window: set up is done for " + CustomerReady.Of(c));
            }
            List<GetStartedStep> l = GetStarted.Steps(Of(C("", "tailspintoys.onmicrosoft.com", "")));
            T.Check(Step(l, GetStarted.Test) == null, "window: no agent, no test of the agent");
            GetStartedStep list = Step(l, GetStarted.List);
            T.Check(list != null && list.Button == "Open Autopilot in Intune" && GetStarted.Next(l) == list, "window: the list in Intune is next instead");
            GetStartedState seen = Of(C("", "tailspintoys.onmicrosoft.com", ""));
            seen.IntuneListOpened = true;
            T.Check(GetStarted.Next(GetStarted.Steps(seen)) == null && GetStarted.Progress(GetStarted.Steps(seen)).StartsWith("2 of 2 done", StringComparison.Ordinal), "window: and then it is finished");
            GetStartedState both = Of(C("", "a.example", ""), C(@"\\FS01\a", "", ""));
            T.Check(Step(GetStarted.Steps(both), GetStarted.Test) != null, "window: a customer with an agent keeps the test");

            GetStartedStep bad = Step(GetStarted.Steps(Of(Unread())), GetStarted.Customer);
            T.Check(bad.Status == StepStatus.Attention && bad.Reason.Contains("could not decrypt"), "window: red only for a link that cannot be read");
            GetStartedStep sccm = Step(GetStarted.Steps(Of(C("", "", "CM01"))), GetStarted.Customer);
            T.Check(sccm.Status == StepStatus.ToDo && sccm.Reason.Contains("SCCM server"), "window: a site server alone is to do, not wrong");
            foreach (GetStartedStep s in GetStarted.Steps(Of(C("", "", "CM01")))) T.Check((s.Reason ?? "").IndexOf("agent location", StringComparison.Ordinal) < 0, "window: no agent location in " + s.Id);
            T.Check(!GetStarted.AutoShow(Of(C("", "a.example", ""))), "window: it does not open by itself for a customer that is read from Intune");

            // A PC with Hosted storage: no publish or script is asked for a customer that is only read.
            GetStartedState h = Of(C("", "a.example", ""));
            h.StorageSet = h.PublishedKnown = true;
            List<GetStartedStep> hl = GetStarted.Steps(h);
            T.Check(Step(hl, GetStarted.Script) == null && Step(hl, GetStarted.Customer).IsDone && GetStarted.Next(hl).Id == GetStarted.List, "window: with Hosted storage too");
        }

        static void Checklist()
        {
            FixedSetupFacts f = new FixedSetupFacts(false, true, false, false);
            f.Intune = true;
            List<SetupStep> l = GettingStarted.Steps(GettingStarted.Customers, f, false);
            T.Eq(2, l.Count, "checklist: set up, and see the devices");
            T.Check(l[0].Done && GettingStarted.Next(l).Action == "Open Autopilot in Intune", "checklist: the list in Intune is next");
            T.Check(GettingStarted.ShowBar(GettingStarted.Customers, false, l), "checklist: the bar shows until the list was opened");
            f.IntuneList = true;
            T.Check(GettingStarted.AllDone(GettingStarted.Steps(GettingStarted.Customers, f, false)), "checklist: and then it goes");
            T.Eq(3, GettingStarted.Steps(GettingStarted.Customers, new FixedSetupFacts(false, true, false, false), false).Count, "checklist: with an agent the steps are as before");
            foreach (SetupStep s in GettingStarted.Steps(GettingStarted.Own, f, false)) T.Check(s.Text.IndexOf("customer", StringComparison.OrdinalIgnoreCase) < 0, "checklist: no customer in the words for your own organization: " + s.Id);
            string w = File.ReadAllText("src/Ui.Welcome.cs");
            T.Check(w.Contains("if (CustomerReady.Done(c)) return true;"), "checklist: the live facts count every way");
        }

        static void FirstPage()
        {
            string w = File.ReadAllText("src/Ui.Welcome.cs");
            int at = w.IndexOf("public void ShowFirst()", StringComparison.Ordinal);
            string first = w.Substring(at, w.IndexOf("public void ShowAudience()", StringComparison.Ordinal) - at);
            T.Check(first.Contains("FirstRun.LookTitle, FirstRun.LookText, \"autopilot\"") && first.Contains("FirstRun.DemoTitle, FirstRun.DemoText, \"demo\""), "first page: the look in Intune and the demo are on it");
            T.Check(first.Contains("\"Set up a customer\"") && first.Contains("I just want to follow this PC") && first.Contains("More choices"), "first page: nothing was taken away");
            T.Check(w.Contains("case \"autopilot\":") && w.Contains("OpenRemote(RemoteDialog.Intune);"), "first page: the look opens the list in Intune");
            T.Check(FirstRun.LookText.Contains("Nothing is installed") && FirstRun.DemoText.Contains("made-up"), "first page: the words say what each does");
            T.Check(w.Contains("if (fromFirst) foot.Controls.Add(Small(\"Back\""), "first page: More choices has a way back");
            T.Check(!w.Contains("policies. It only reads."), "first page: not \"it only reads\" above a choice that makes things");
        }

        static void Paths()
        {
            T.Eq("Devices > Intune / cloud > Autopilot in Intune\u2026", SetupPaths.AutopilotListIn(false), "paths: the list in the classic layout");
            T.Check(SetupPaths.AutopilotListIn(true).Contains("Intune list") && File.ReadAllText("src/Ui.V3Devices.cs").Contains("\"Intune list\u2026\""), "paths: the button in the new layout");
            T.Eq("Mobile in the sidebar", SetupPaths.PhonesIn(true), "paths: phones in the new layout");
            T.Check(SetupPaths.PhonesIn(false).StartsWith("Devices > Phones and tablets", StringComparison.Ordinal), "paths: phones in the classic layout, which has no sidebar");
            bool was = SetupPaths.NewLayout;
            try
            {
                foreach (string d in new string[] { SetupDestinations.Intune, SetupDestinations.Status })
                    foreach (bool n in new bool[] { false, true })
                    {
                        SetupPaths.NewLayout = n;
                        SetupWizardState s = new SetupWizardState();
                        s.Destination = d;
                        s.Customer = "Contoso";
                        s.Target = SetupWizard.TargetAutopilot;
                        string all = string.Join("\n", SetupWizard.TestSteps(s).ToArray());
                        T.Check(all.Contains(SetupPaths.AutopilotListIn(n)) && !all.Contains(SetupPaths.AutopilotListIn(!n)), "paths: the last page names the list of this layout: " + d + " " + n);
                        T.Check(all.IndexOf("docs/", StringComparison.Ordinal) < 0 && all.IndexOf("every tenant", StringComparison.Ordinal) < 0, "paths: no file path of the source: " + d);
                    }
            }
            finally { SetupPaths.NewLayout = was; }
            T.Check(LaunchGuard.IsWebLink(StatusDestination.GuideLink) && File.ReadAllText("docs/WITHOUT-AZURE.md").Contains("The test on one device"), "paths: the guide has the part the button opens");
        }
    }
}
