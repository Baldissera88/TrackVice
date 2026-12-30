namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;

    // How the devices are installed: Intune, a task sequence, both or later, as sub-steps of the Devices step; adding
    // the other way later from Customers; and the words on each step.
    public static partial class SetupWizardTests
    {
        const string WaysShare = "\\\\NV-SCCM\\TrackViceStorage$";
        const string WaysSource = "\\\\cm01.contoso.com\\Sources\\TrackVice";

        static void Ways()
        {
            WaysChoose();
            WaysBothResume();
            WaysOldState();
            WaysLater();
            WaysShareWarning();
            WaysTsCode();
            WaysTsShare();
            WaysAddLater();
            WaysRecord();
            WaysWords();
            WaysSuggestSource();
            WaysButtons();
            WaysBlockedSaysWhy();
            WaysMore();
        }

        // The sentence of the task sequence sub-step, Undo in the record, the live check of Intune, and kept server names.
        static void WaysMore()
        {
            SetupWizardState s = State("azure", true, true, false);
            s.Way = SetupWays.TaskSequence;
            T.Check(SetupWords.TsNext(s, false, false, false, null).StartsWith("Connect reads"), "more: not connected, Connect");
            T.Check(SetupWords.TsNext(s, true, false, false, null).StartsWith("Make the package"), "more: then the package");
            T.Check(SetupWords.TsNext(s, true, true, false, null).StartsWith("Update the package"), "more: an older package is updated");
            T.Check(SetupWords.TsNext(s, true, true, true, "Deploy W11").Contains("Deploy W11 and asks first"), "more: the steps name the task sequence");
            s.Way = SetupWays.Later;
            s.Customer = "Fabrikam";
            T.Check(SetupWords.Next(s, SetupWizard.Devices, false).StartsWith("Next saves Fabrikam"), "more: Later says what Next does, also when done: " + SetupWords.Next(s, SetupWizard.Devices, false));
            CustomerWays w = new CustomerWays();
            w.RecordTs("A", "W11", "P0100231", "cm01", "P0100412", false);
            w.ForgetTs("A", "P0100245");
            T.Check(CustomerWays.HasTs(w.Find("A")), "more: Undo of another task sequence keeps the record");
            w.ForgetTs("A", "P0100231");
            T.Check(!CustomerWays.HasTs(w.Find("A")), "more: Undo of the recorded task sequence forgets it");
            T.Eq(CustomerWays.NotSetUp, CustomerWays.Lines(w.Find("A"), null, null)[0], "more: then Not set up yet");
            w.RecordIntune("B", AddCustomerRun.GroupName, false, DemoAddCustomerWeb.ScriptId, DemoWizardWeb.TenantId);
            CustomerWay b = w.Find("B");
            T.Eq(null, CustomerWays.IntuneThere(b, "11111111-1111-1111-1111-111111111111", DemoAddCustomerWeb.ScriptId), "more: another tenant says nothing");
            T.Eq(true, CustomerWays.IntuneThere(b, DemoWizardWeb.TenantId, DemoAddCustomerWeb.ScriptId), "more: the script is there");
            T.Eq(false, CustomerWays.IntuneThere(b, DemoWizardWeb.TenantId, null), "more: the script is gone");
            w.RecordIntune("C", "", true, "", "");
            T.Check(!CustomerWays.CanCheckIntune(w.Find("C"), DemoWizardWeb.TenantId), "more: a script added by hand is not checked");
            T.Eq("", SetupWays.CleanServer(""), "more: no server stays empty");
            T.Eq("", SetupWays.CleanServer("cm01 & calc"), "more: a name that is no server is dropped");
            T.Eq("cm01.contoso.com", SetupWays.CleanServer("\\\\cm01.contoso.com"), "more: a server name is kept");
            // Both, resumed after Intune: the task sequence sentence is the one at the bottom, and it ends with the test.
            SetupWizardState both = State("azure", true, true, false);
            both.Way = SetupWays.Both;
            both.IntuneDone = true;
            T.Check(SetupWords.TsNext(both, true, true, true, "W11").EndsWith("you test with one device."), "more: Both after Intune ends with the test");
        }

        static void WaysChoose()
        {
            Kit a = new Kit("azure");
            T.Eq(SetupWays.Intune, a.Run.State.Way, "ways: Azure starts with Intune");
            Kit s = new Kit("share");
            T.Eq(SetupWays.TaskSequence, s.Run.State.Way, "ways: a share starts with a task sequence");
            T.Eq(SetupWizard.TargetAutopilot, s.Run.State.Target, "ways: the Intune choice under it is All Autopilot devices");
            T.Eq("intune,ts", string.Join(",", SetupWays.SubSteps(SetupWays.Both).ToArray()), "ways: Both is Intune, then the task sequence");
            T.Eq(0, SetupWays.SubSteps(SetupWays.Later).Count, "ways: Later has no sub-step");
            SetupWizardState st = State("azure", true, true, false);
            SetupWays.Choose(st, SetupWays.Both);
            T.Eq(SetupWays.Intune, SetupWays.Current(st), "ways: Both opens Intune first");
            st.IntuneDone = true;
            T.Eq(SetupWays.TaskSequence, SetupWays.Current(st), "ways: then the task sequence");
            SetupWays.Sync(st);
            T.Check(!st.DevicesDone, "ways: Devices is not done with one of two");
            st.TsDone = true;
            SetupWays.Sync(st);
            T.Check(st.DevicesDone, "ways: both done marks: Devices done");
            SetupWays.Choose(st, SetupWays.Intune);
            T.Check(st.DevicesDone && st.TsDone, "ways: choosing again keeps what was done");
            T.Check(Throws(delegate { SetupWays.Choose(st, "pigeon"); }), "ways: an unknown way is refused");
            SetupWizardState early = State("azure", true, false, false);
            SetupWays.Choose(early, SetupWays.Later);
            T.Check(!early.DevicesDone, "ways: nothing is done before the customer");
        }

        // Closed in the middle of Both, after Intune: it opens again on the task sequence, needs no Intune sign-in, and
        // the button says what it does.
        static void WaysBothResume()
        {
            SetupWizardState s = State("azure", true, true, false);
            s.Customer = "Northwind Traders";
            SetupWays.Choose(s, SetupWays.Both);
            s.IntuneDone = true;
            SetupWizardState kept = SetupWizardState.Parse(s.Text());
            T.Eq(SetupWays.Both, kept.Way, "both: the way is kept");
            T.Check(kept.IntuneDone && !kept.TsDone, "both: the done marks are kept");
            T.Eq("devices", SetupWizard.Resume(kept, Facts(true, true, true, false, false)), "both: opens Devices, no Intune sign-in needed");
            T.Eq(SetupWays.TaskSequence, SetupWays.Current(kept), "both: on the task sequence");
            T.Eq("Add the steps", SetupWizard.NextButton(kept, "devices", true), "both: the button adds the steps");
            kept.IntuneDone = false;
            T.Eq("signin", SetupWizard.Resume(kept, Facts(true, true, true, false, false)), "both: Intune not done needs the sign-in");
            kept.Target = SetupWizard.TargetNone;
            T.Eq("devices", SetupWizard.Resume(kept, Facts(true, true, true, false, false)), "both: I add the script myself needs no sign-in");
        }

        // A state kept by 2.2.0: the target alone, a task sequence there meant the command to copy.
        static void WaysOldState()
        {
            SetupWizardState old = SetupWizardState.Parse("{\"Destination\":\"azure\",\"Step\":\"done\",\"Customer\":\"Contoso\",\"Target\":\"ts\",\"StorageDone\":true,\"CustomerDone\":true,\"DevicesDone\":true}");
            T.Eq(SetupWays.TaskSequence, old.Way, "old: ts becomes the task sequence way");
            T.Check(old.TsDone && old.DevicesDone, "old: done by hand stays done");
            T.Eq(SetupWizard.TargetAutopilot, old.Target, "old: the Intune choice is the default");
            SetupWizardState old2 = SetupWizardState.Parse("{\"Destination\":\"azure\",\"Step\":\"devices\",\"Customer\":\"Contoso\",\"Target\":\"group\",\"StorageDone\":true,\"CustomerDone\":true}");
            T.Check(old2.Way == SetupWays.Intune && old2.Target == SetupWizard.TargetGroup && !old2.IntuneDone, "old: a group is the Intune way");
            SetupWizardState bad = SetupWizardState.Parse("{\"Destination\":\"azure\",\"Way\":\"rm -rf\",\"TsSequenceId\":\"P01'; drop\",\"TsServer\":\"cm01 & calc\",\"Target\":\"autopilot\"}");
            T.Check(bad.Way == SetupWays.Intune && bad.TsSequenceId == "" && bad.TsServer == "", "old: hostile values in the kept state are dropped");
        }

        static void WaysLater()
        {
            Kit k = new Kit("azure");
            k.Run.State.Customer = "Fabrikam";
            k.Run.State.CustomerDone = k.Run.State.StorageDone = true;
            k.Run.ChooseWay(SetupWays.Later);
            T.Check(k.Run.State.DevicesDone, "later: the Devices step is done");
            T.Check(SetupWizard.Finished(k.Run.State), "later: nothing to wait for");
            T.Check(k.Run.State.Made.Exists(delegate (SetupMade m) { return m.Step == SetupWizardRun.NotesLater; }), "later: the checklist says so");
            T.Check(string.Join(" ", SetupWizard.TestSteps(k.Run.State).ToArray()).Contains("Add Intune"), "later: the test says where to add a way");
            T.Eq("Next", SetupWizard.NextButton(k.Run.State, "devices", true), "later: Next");
            k.Run.ChooseWay(SetupWays.Intune);
            T.Check(!k.Run.State.DevicesDone && !k.Run.State.Made.Exists(delegate (SetupMade m) { return m.Step == SetupWizardRun.NotesLater; }), "later: changing the mind opens Intune again");
            List<CheckLine> lines = SetupCheck.WayLines(null);
            T.Eq(2, lines.Count, "later: Check my setup has a line per way");
            T.Check(lines[0].Level == CheckLevel.Warn && lines[0].ActionId == SetupCheck.DoAddIntune && lines[0].Action == "Add Intune", "later: Intune is missing, with Add Intune");
            T.Check(lines[1].Level == CheckLevel.Warn && lines[1].ActionId == SetupCheck.DoAddTs && lines[1].Action == "Add a task sequence", "later: the task sequence is missing, with Add a task sequence");
            CustomerWays w = new CustomerWays();
            w.RecordTs("Fabrikam", "Deploy Windows 11 x64 Enterprise", "P0100231", "cm01", "P0100412", false);
            lines = SetupCheck.WayLines(w.Find("Fabrikam"));
            T.Check(lines[1].Level == CheckLevel.Good && lines[1].Title == "Task sequence: Deploy Windows 11 x64 Enterprise", "later: a way that is there is good: " + lines[1].Title);
            T.Check(lines[0].Level == CheckLevel.Unknown && lines[0].ActionId == SetupCheck.DoAddIntune, "later: the other way is not a problem, and has its button");
            // A customer without a customer code on this PC: Add Intune cannot work, so it is not offered.
            lines = SetupCheck.WayLines(null, false, "Adatum");
            T.Check(lines[0].ActionId == SetupCheck.DoWizard && lines[0].Action == "Set up a customer" && lines[0].Detail.Contains("Adatum has no customer code on this PC"), "no code: Intune sends to Set up a customer: " + lines[0].Detail);
            T.Check(lines[1].ActionId == "" && lines[1].Action == "", "no code: the task sequence line has no button that cannot work");
            foreach (CheckLine cl in SetupCheck.WayLines(null, true, "Adatum"))
                T.Check(cl.Title.EndsWith("not set up from this PC") && !cl.Detail.Contains("No device gets the agent"), "the record is this PC's: the line does not say that no device gets the agent");
        }

        static void WaysShareWarning()
        {
            T.Eq(SetupWays.InternetWarning, SetupWays.Warning(SetupDestinations.Share, SetupWays.Intune), "warning: share with Intune");
            T.Eq(SetupWays.InternetWarning, SetupWays.Warning(SetupDestinations.Share, SetupWays.Both), "warning: share with both");
            T.Eq(null, SetupWays.Warning(SetupDestinations.Share, SetupWays.TaskSequence), "warning: none for a share with a task sequence");
            T.Eq(null, SetupWays.Warning(SetupDestinations.Azure, SetupWays.Intune), "warning: none for Azure");
            T.Check(SetupWays.InternetWarning.Contains("only reached from your network") && SetupWays.InternetWarning.Contains("choose Azure") && SetupWays.InternetWarningServer.Contains("Azure or your own web server"), "warning: says it plainly");
            SetupWizardState s = State("share", true, true, false);
            SetupWays.Choose(s, SetupWays.Intune);
            T.Check(SetupWays.NeedsShareOk(s), "warning: asks to confirm");
            WizardGate g = new WizardGate();
            g.Step = "devices";
            g.UsesWays = true;
            g.Way = s.Way;
            g.Sub = SetupWays.Current(s);
            g.NeedsShareOk = SetupWays.NeedsShareOk(s);
            T.Check(SetupWizard.Blocked(g) != null && SetupWizard.Blocked(g).Contains("file share"), "warning: the button waits for the confirm and says why");
            s.ShareIntuneOk = true;
            T.Check(!SetupWays.NeedsShareOk(s), "warning: confirmed, it does not block");
            T.Check(SetupWays.Needs(SetupWays.Intune, SetupDestinations.Share).Contains("network"), "warning: the needs line for a share says the network");
        }

        static TsAgentSetup WaysSite(out MemorySmsSite site, out MemoryFiles files)
        {
            site = MemorySmsSite.Demo(false, null);
            files = new MemoryFiles();
            files.Folders[WaysSource] = new List<string>();
            return new TsAgentSetup(site, files, new MemoryCopies(), "1.5.1", delegate { return true; });
        }

        static int Edits(MemorySmsSite site)
        {
            return site.Writes.FindAll(delegate (string w) { return w.StartsWith("insert step", StringComparison.Ordinal) || w.StartsWith("update step", StringComparison.Ordinal); }).Count;
        }

        static SmsTaskSequence Seq(MemorySmsSite site)
        {
            return site.Sequences.Find(delegate (SmsTaskSequence q) { return q.PackageId == "P0100231"; });
        }

        // A customer with a code: the package holds the code file, the steps name it, and a second run makes nothing.
        static void WaysTsCode()
        {
            Kit k = new Kit("azure");
            k.Run.RunStorage(k.Arm(), k.Plan(), Exe, "2.2.0");
            k.Run.RunCustomer("Northwind Traders", DemoWizardWeb.TenantId, null, false);
            k.Run.ChooseWay(SetupWays.TaskSequence);
            MemorySmsSite site;
            MemoryFiles files;
            TsAgentSetup setup = WaysSite(out site, out files);
            TsAgentTarget target = k.Run.TsTarget();
            T.Check(!target.IsShare && target.Code == k.Run.Code, "ts code: the target is the customer code");
            TsAgentState st = setup.Read(null);
            T.Check(!SetupWays.PackageCurrent(st, setup, target), "ts code: no package yet");
            TsResult p = k.Run.RunTsPackage(setup, st, WaysSource, new List<SmsDpGroup>());
            T.Check(p.Done && k.Run.State.TsPackageId == p.PackageId, "ts code: the package is made");
            st = setup.Read(WaysSource);
            T.Check(SetupWays.PackageCurrent(st, setup, target), "ts code: the package is current, with the code file");
            T.Check(files.Folders[WaysSource].Contains(TsAgentPackage.CodeFileName(k.Run.Code)), "ts code: the code is in a file in the package");
            TsResult r = k.Run.RunTsSteps(setup, p.PackageId, Seq(site), "cm01.contoso.com");
            T.Check(r.Done && k.Run.State.TsDone && k.Run.State.DevicesDone, "ts code: the steps are added and the sub-step is done");
            T.Eq("Windows 11 24H2 Standard", k.Run.State.TsSequence, "ts code: the task sequence is kept by name");
            T.Eq(2, Edits(site), "ts code: two steps are put in the task sequence");
            T.Check(site.Xml["P0100231"].Contains("/customer-file"), "ts code: the steps read the file, not the code");
            T.Check(!k.Run.State.Text().Contains("tv1:"), "ts code: no code in the kept state");
            int writes = site.Writes.Count;
            TsResult again = k.Run.RunTsSteps(setup, p.PackageId, Seq(site), "cm01.contoso.com");
            T.Check(again.Done && again.CopyPath == null, "ts code: again finds the steps");
            T.Eq(writes, site.Writes.Count, "ts code: again changes nothing on the site");
            T.Check(k.Run.State.Made.Exists(delegate (SetupMade m) { return m.Step == SetupWizardRun.NotesTs && m.WasThere; }), "ts code: the checklist says they were there");
            k.Run.TsUndone();
            T.Check(!k.Run.State.TsDone && !k.Run.State.DevicesDone, "ts code: after Undo the sub-step is open again");
            // A new customer code (another customer) opens both sub-steps again.
            k.Run.State.TsDone = k.Run.State.IntuneDone = true;
            k.Run.RunCustomer("Contoso Two", DemoWizardWeb.TenantId, null, false);
            T.Check(!k.Run.State.TsDone && !k.Run.State.IntuneDone, "ts code: another customer starts its sub-steps again");
        }

        // A share customer: the steps name the share, nothing says customer code, and Windows PE is explained.
        static void WaysTsShare()
        {
            Kit k = new Kit("share");
            k.Run.State.Customer = "N\u00f8rdvindTrackVice";
            k.Run.State.Share = WaysShare;
            k.Run.State.StorageDone = k.Run.State.CustomerDone = true;
            MemorySmsSite site;
            MemoryFiles files;
            TsAgentSetup setup = WaysSite(out site, out files);
            TsAgentTarget target = k.Run.TsTarget();
            T.Check(target.IsShare && target.Problem == null, "ts share: the target is the share");
            TsAgentState st = setup.Read(null);
            string pkgText = setup.PackageText(st, WaysSource, new List<SmsDpGroup>(), target);
            T.Check(pkgText.IndexOf("customer code", StringComparison.OrdinalIgnoreCase) < 0, "ts share: the package text never says customer code: " + pkgText);
            TsResult p = k.Run.RunTsPackage(setup, st, WaysSource, new List<SmsDpGroup>());
            T.Check(p.Done, "ts share: the package is made");
            st = setup.Read(WaysSource);
            T.Check(SetupWays.PackageCurrent(st, setup, target), "ts share: the package is current without a code file");
            Kit inShare = new Kit("share");
            inShare.Run.State.Customer = "X";
            inShare.Run.State.Share = WaysShare;
            MemorySmsSite site2;
            MemoryFiles files2;
            TsAgentSetup setup2 = WaysSite(out site2, out files2);
            int before = site2.Writes.Count;
            T.Check(Throws(delegate { inShare.Run.RunTsPackage(setup2, setup2.Read(null), WaysShare + "\\pkg", new List<SmsDpGroup>()); }), "ts share: a package source in the upload share is refused");
            T.Eq(before, site2.Writes.Count, "ts share: and nothing is made on the site");
            WizardGate sg = new WizardGate();
            sg.Step = "devices"; sg.UsesWays = true; sg.Way = SetupWays.TaskSequence; sg.Sub = SetupWays.TaskSequence; sg.TsConnected = true;
            sg.TsSource = WaysShare; sg.TsUploadShare = WaysShare;
            T.Eq("Choose a source folder outside the upload share.", SetupWizard.Blocked(sg), "ts share: the button says why");
            TsAgentPlan plan = setup.PlanSteps("P0100231", p.PackageId, target);
            T.Check(plan.Text().IndexOf("customer code", StringComparison.OrdinalIgnoreCase) < 0, "ts share: the plan never says customer code: " + plan.Text());
            TsResult r = k.Run.RunTsSteps(setup, p.PackageId, Seq(site), "cm01.contoso.com");
            T.Check(r.Done && k.Run.State.TsDone, "ts share: the steps are added");
            T.Check(site.Xml["P0100231"].Contains("/upload \"" + WaysShare + "\""), "ts share: the steps upload to the share");
            foreach (SetupMade m in k.Run.State.Made) T.Check((m.Title + m.Detail).IndexOf("customer code", StringComparison.OrdinalIgnoreCase) < 0, "ts share: the checklist never says customer code: " + m.Title);
            T.Check(ShareStorage.NetworkAccessLines(WaysShare, null)[0].StartsWith("icacls \"" + WaysShare + "\""), "ts share: the network access account line names the share");
            // By hand: the command on the page, done.
            Kit h = new Kit("share");
            h.Run.State.Customer = "X";
            h.Run.State.Share = WaysShare;
            h.Run.State.CustomerDone = true;
            h.Run.TsByHand();
            T.Check(h.Run.State.TsDone && h.Run.State.DevicesDone, "ts share: by hand is done");
            Kit bad = new Kit("share");
            bad.Run.State.Customer = "X";
            bad.Run.State.Share = "C:\\local";
            T.Check(Throws(delegate { bad.Run.TsByHand(); }), "ts share: a local folder is no share for the steps");
        }

        // Customers > Add Intune / Add a task sequence: the guide opens at that sub-step for that customer; what is
        // there stays done, and nothing is made twice.
        static void WaysAddLater()
        {
            Customer share = new Customer();
            share.Name = "N\u00f8rdvindTrackVice";
            share.AgentLocation = WaysShare;
            share.SccmServer = "NV-SCCM";
            CustomerWays w = new CustomerWays();
            w.RecordIntune(share.Name, "TrackVice - Autopilot devices", false, DemoAddCustomerWeb.ScriptId, DemoWizardWeb.TenantId);
            SetupWizardState s = SetupWizardRun.ForAdd(share, SetupWays.TaskSequence, w.Find(share.Name), false);
            T.Check(s.AddOnly && s.Destination == SetupDestinations.Share && s.Share == WaysShare, "add: a share customer opens as a share");
            T.Eq("devices,done", string.Join(",", SetupWizard.Steps(s).ToArray()), "add: only Devices and Done");
            T.Eq(SetupWays.Both, s.Way, "add: Intune is there, so the way is both");
            T.Check(s.IntuneDone && !s.TsDone, "add: Intune stays done, the task sequence is open");
            T.Eq(SetupWays.TaskSequence, SetupWays.Current(s), "add: opens at the task sequence sub-step");
            T.Eq("NV-SCCM", s.TsServer, "add: the SMS Provider of the customer");
            T.Eq(null, SetupWizard.Back(s, "devices"), "add: no Back to steps that are not part of it");
            SetupWizard.Facts f = Facts(false, false, true, false, false);
            f.ShareThere = true;
            T.Eq("devices", SetupWizard.Resume(SetupWizardState.Parse(s.Text()), f), "add: opened again, still Devices");
            T.Eq("where", SetupWizard.Resume(SetupWizardState.Parse(s.Text()), Facts(false, false, false, false, false)), "add: a customer that is gone starts a new setup");

            Customer code = new Customer();
            code.Name = "Contoso";
            code.AgentLocation = "https://northwindtrackvice.blob.core.windows.net/tv-contoso?sv=x&sig=y";
            T.Check(Throws(delegate { SetupWizardRun.ForAdd(code, SetupWays.Intune, null, false); }), "add: a code customer without its code on this PC cannot");
            SetupWizardState i = SetupWizardRun.ForAdd(code, SetupWays.Intune, w.Find("Contoso"), true);
            T.Check(i.Destination == SetupDestinations.Azure && i.Way == SetupWays.Intune && !i.IntuneDone, "add: Intune for a code customer");
            T.Check(SetupWizard.NeedsSignIn(i, "devices", Facts(true, true, true, false, false)), "add: Intune needs the sign-in on the Devices step");
            T.Check(Throws(delegate { SetupWizardRun.ForAdd(code, SetupWays.Later, null, true); }), "add: only Intune or a task sequence can be added");

            // The script this PC added before is known, so it is updated without a question, not added twice.
            SetupWizardState again = SetupWizardRun.ForAdd(share, SetupWays.Intune, w.Find(share.Name), false);
            T.Eq(DemoAddCustomerWeb.ScriptId, again.ScriptId, "add: the script added before is known");
            T.Eq(DemoWizardWeb.TenantId, again.ScriptTenant, "add: in its tenant");

            // A task sequence that has the steps: adding again changes nothing.
            Kit k = new Kit("share");
            k.Run.State.Customer = share.Name;
            k.Run.State.Share = WaysShare;
            k.Run.State.CustomerDone = true;
            MemorySmsSite site;
            MemoryFiles files;
            TsAgentSetup setup = WaysSite(out site, out files);
            TsResult p = k.Run.RunTsPackage(setup, setup.Read(null), WaysSource, new List<SmsDpGroup>());
            k.Run.RunTsSteps(setup, p.PackageId, Seq(site), "NV-SCCM");
            int writes = site.Writes.Count;
            SetupWizardRun later = new SetupWizardRun(SetupWizardRun.ForAdd(share, SetupWays.TaskSequence, w.Find(share.Name), false), k.Web, k.Secrets, k.Keys, k.Book);
            TsAgentState st = setup.Read(WaysSource);
            T.Check(SetupWays.PackageCurrent(st, setup, later.TsTarget()), "add: the package is current: not made again");
            later.RunTsSteps(setup, st.Package.PackageId, Seq(site), "NV-SCCM");
            T.Eq(writes, site.Writes.Count, "add: the steps are there, nothing is changed");
            T.Check(later.State.TsDone && later.State.DevicesDone, "add: and the sub-step is done");

            // The Intune part, twice for the same customer: one script, one group.
            Kit a = new Kit("azure");
            a.Run.RunStorage(a.Arm(), a.Plan(), Exe, "2.2.0");
            a.Run.RunCustomer("Northwind Traders", DemoWizardWeb.TenantId, null, false);
            a.Run.RunDevices(SetupWizard.TargetAutopilot, null, a.Intune(), delegate { return false; }, null);
            CustomerWays aw = new CustomerWays();
            aw.Record(a.Run.State);
            SetupWizardState add = SetupWizardRun.ForAdd(a.Book.Find("Northwind Traders"), SetupWays.Intune, aw.Find("Northwind Traders"), true);
            SetupWizardRun ar = new SetupWizardRun(add, a.Web, a.Secrets, a.Keys, a.Book);
            ar.RunDevices(SetupWizard.TargetAutopilot, null, a.Intune(), delegate { T.Check(false, "add: the script of this PC is not asked about"); return false; }, null);
            T.Eq(1, a.Web.Calls.FindAll(delegate (WebCall c) { return c.Method == "POST" && c.Url == IntuneScripts.ScriptsUrl; }).Count, "add: Intune again adds no second script");
            T.Eq(1, a.Web.Calls.FindAll(delegate (WebCall c) { return c.Method == "POST" && c.Url == IntuneSetup.GroupsUrl; }).Count, "add: and no second group");
            T.Check(ar.State.IntuneDone && ar.State.DevicesDone, "add: Intune is done");
        }

        static void WaysRecord()
        {
            CustomerWays w = new CustomerWays();
            T.Eq(CustomerWays.NotSetUp, CustomerWays.Lines(w.Find("X"), null, null)[0], "record: nothing recorded: Not set up yet");
            w.RecordIntune("Contoso", AddCustomerRun.GroupName, false, DemoAddCustomerWeb.ScriptId, DemoWizardWeb.TenantId);
            T.Eq("Intune: script assigned to TrackVice - Autopilot devices", CustomerWays.Lines(w.Find("contoso"), null, null)[0], "record: Intune in words");
            w.RecordTs("Contoso", "Deploy Windows 11 x64 Enterprise", "P0100231", "cm01.contoso.com", "P0100412", false);
            List<string> l = CustomerWays.Lines(w.Find("Contoso"), null, null);
            T.Eq(2, l.Count, "record: both ways");
            T.Eq("Task sequence: Deploy Windows 11 x64 Enterprise", l[1], "record: the task sequence in words");
            T.Check(CustomerWays.Lines(w.Find("Contoso"), false, null)[0].Contains("not in Intune any more"), "record: the live check says when the script is gone");
            T.Check(CustomerWays.Lines(w.Find("Contoso"), true, true)[1].EndsWith("(checked just now)"), "record: and when it was checked");
            CustomerWays back = CustomerWays.Parse(w.Text());
            T.Eq(2, CustomerWays.Lines(back.Find("Contoso"), null, null).Count, "record: kept and read back");
            T.Check(!w.Text().Contains("tv1:") && !w.Text().Contains("sig="), "record: nothing secret");
            w.Rename("Contoso", "Contoso Ltd");
            T.Check(w.Find("Contoso") == null && w.Find("Contoso Ltd") != null, "record: follows a rename");
            w.Remove("Contoso Ltd");
            T.Eq(0, w.All.Count, "record: goes with the customer");
            CustomerWays hostile = CustomerWays.Parse("[{\"Customer\":\"A\\u0007B\",\"Intune\":true,\"IntuneGroup\":\"G\\u001b[31m\",\"ScriptId\":\"not-a-guid\",\"TsId\":\"P01; drop\",\"TsServer\":\"cm01 & calc\",\"Ts\":true,\"TsName\":\"" + new string('x', 5000) + "\"},{\"Customer\":\"A\\u0007B\"},null]");
            CustomerWay h = hostile.All.Count > 0 ? hostile.All[0] : null;
            T.Check(h != null && h.Customer.IndexOf('\u0007') < 0 && h.IntuneGroup.IndexOf('\u001b') < 0, "record: control characters are cleaned");
            T.Check(h != null && h.ScriptId == "" && h.TsId == "" && h.TsServer == "" && h.TsName.Length <= CustomerWays.MaxField, "record: IDs that are not IDs are dropped, long names cut");
            T.Eq(1, hostile.All.Count, "record: the same name twice is kept once");
            T.Eq(0, CustomerWays.Parse(new string('[', CustomerWays.MaxText + 1)).All.Count, "record: a text too large is not read");
            T.Eq(0, CustomerWays.Parse("{not json").All.Count, "record: damaged text is empty");
            SetupWizardState s = State("azure", true, true, true);
            s.Customer = "Fabrikam";
            s.Way = SetupWays.Both;
            s.IntuneDone = s.TsDone = true;
            s.GroupName = "Pilot devices";
            s.Target = SetupWizard.TargetGroup;
            s.TsSequence = "Deploy Windows 11";
            s.TsSequenceId = "P0100231";
            CustomerWays r = new CustomerWays();
            r.Record(s);
            T.Eq("Intune: script assigned to Pilot devices,Task sequence: Deploy Windows 11", string.Join(",", CustomerWays.Lines(r.Find("Fabrikam"), null, null).ToArray()), "record: a run records both ways");
        }

        // The top line names the customer and where its data goes; a share customer never reads "customer code", an
        // Azure customer never needs a share command; every step ends with one sentence on what happens next.
        static void WaysWords()
        {
            SetupWizardState s = State("share", true, true, false);
            s.Customer = "N\u00f8rdvindTrackVice";
            s.Share = "\\\\NV-SCCM\\TrackViceStorage$";
            T.Eq("N\u00f8rdvindTrackVice \u00b7 file share \\\\NV-SCCM\\TrackViceStorage$", SetupWords.Context(s, "", "", null), "words: the top line of a share customer");
            SetupWizardState az = State("azure", true, true, false);
            T.Eq("Northwind \u00b7 Hosted storage northwindtrackvice", SetupWords.Context(az, "Northwind", "northwindtrackvice", null), "words: the top line before the customer is added");
            Customer web = new Customer();
            web.Name = "Tailspin";
            web.AgentLocation = "https://tv.tailspin.example/upload?token=x";
            SetupWizardState ws = State("azure", true, true, false);
            ws.Customer = "Tailspin";
            string wline = SetupWords.Context(ws, "", "northwindtrackvice", web);
            T.Check(ReceiverStore.IsReceiver(web.AgentLocation) ? wline.Contains("own web server tv.tailspin.example") : true, "words: a web server customer: " + wline);
            T.Check(!wline.Contains("token"), "words: no token in the top line");
            string[] steps = { SetupWizard.Where, SetupWizard.Storage, SetupWizard.Customer, SetupWizard.Devices, SetupWizard.Done };
            foreach (string way in SetupWays.All)
                foreach (string step in steps)
                    foreach (bool done in new bool[] { false, true })
                    {
                        SetupWizardState x = State("share", done, done, false);
                        x.Customer = "N\u00f8rdvind";
                        x.Share = "\\\\NV-SCCM\\TrackViceStorage$";
                        x.Way = way;
                        string next = SetupWords.Next(x, step, false);
                        T.Check(next.Length > 10 && next.IndexOf("customer code", StringComparison.OrdinalIgnoreCase) < 0, "words: share, " + way + ", " + step + ": " + next);
                        T.Check(SetupWays.Needs(way, SetupDestinations.Share).IndexOf("customer code", StringComparison.OrdinalIgnoreCase) < 0
                            && SetupWays.Happens(way, "N\u00f8rdvind").IndexOf("customer code", StringComparison.OrdinalIgnoreCase) < 0, "words: share needs and happens: " + way);
                        SetupWizardState y = State("azure", done, done, false);
                        y.Way = way;
                        string an = SetupWords.Next(y, step, false) + SetupWays.Needs(way, SetupDestinations.Azure) + SetupWays.Happens(way, "Contoso");
                        T.Check(an.IndexOf("icacls", StringComparison.OrdinalIgnoreCase) < 0 && an.IndexOf("\\\\", StringComparison.Ordinal) < 0, "words: Azure needs no share command: " + an);
                    }
            SetupWizardState t = State("azure", true, true, false);
            t.Way = SetupWays.TaskSequence;
            t.Customer = "Contoso";
            t.TsSequence = "Windows 11 24H2 Standard";
            string test = string.Join(" ", SetupWizard.TestSteps(t).ToArray());
            T.Check(test.Contains("Start the task sequence Windows 11 24H2 Standard on one device; it shows here within a minute of Partition Disk"), "words: the test of a task sequence: " + test);
            t.Way = SetupWays.Both;
            test = string.Join(" ", SetupWizard.TestSteps(t).ToArray());
            T.Check(test.Contains("Partition Disk") && test.Contains("Autopilot"), "words: both ways are tested");
            T.Check(SetupWays.Needs(SetupWays.TaskSequence, SetupDestinations.Azure).StartsWith("This PC can reach the SMS Provider of the site"), "words: the task sequence needs the SMS Provider");
        }

        static void WaysSuggestSource()
        {
            T.Eq("\\\\cm01\\Pkg\\TV", SetupWays.SuggestSource("\\\\cm01\\Pkg\\TV", "\\\\x\\y", "cm01", WaysShare), "source: the package's own folder first");
            T.Eq("\\\\fs\\Sources\\TrackVice", SetupWays.SuggestSource(null, "\\\\fs\\Sources\\TrackVice", "cm01", WaysShare), "source: the folder used last");
            T.Eq("\\\\cm01.contoso.com\\Sources\\TrackVice", SetupWays.SuggestSource(null, WaysShare, "cm01.contoso.com", WaysShare), "source: never the upload share");
            T.Eq("\\\\cm01.contoso.com\\Sources\\TrackVice", SetupWays.SuggestSource(null, WaysShare + "\\pkg", "cm01.contoso.com", WaysShare), "source: never a folder in it");
            T.Eq("", SetupWays.SuggestSource(null, null, "localhost", WaysShare), "source: no guess for this PC");
            T.Eq(null, TsAgentSetup.UploadsInSource(SetupWays.SuggestSource(null, null, "NV-SCCM", WaysShare), null, WaysShare), "source: the suggestion is apart from the upload share");
        }

        static void WaysButtons()
        {
            T.Eq("Connect", SetupWays.TsButton(false, false, false), "buttons: first connect");
            T.Eq("Make the package", SetupWays.TsButton(true, false, false), "buttons: then the package");
            T.Eq("Update the package", SetupWays.TsButton(true, true, false), "buttons: an older package is updated");
            T.Eq("Add the steps", SetupWays.TsButton(true, true, true), "buttons: then the steps");
            WizardGate g = new WizardGate();
            g.Step = "devices";
            g.UsesWays = true;
            g.Way = SetupWays.TaskSequence;
            g.Sub = SetupWays.TaskSequence;
            T.Eq("Type the name of the SMS Provider server.", SetupWizard.Blocked(g), "buttons: no server");
            g.TsServer = "cm01";
            T.Eq(null, SetupWizard.Blocked(g), "buttons: Connect can be pressed");
            g.TsConnected = true;
            T.Eq("Type a source folder for the package.", SetupWizard.Blocked(g), "buttons: no source folder");
            g.TsSource = WaysSource;
            T.Eq(null, SetupWizard.Blocked(g), "buttons: Make the package can be pressed");
            g.TsHasPackage = g.TsPackageCurrent = true;
            T.Eq("Pick the task sequence.", SetupWizard.Blocked(g), "buttons: no task sequence");
            g.TsChosen = true;
            T.Eq(null, SetupWizard.Blocked(g), "buttons: Add the steps can be pressed");
            g.Way = "";
            T.Eq("Choose how the devices are installed.", SetupWizard.Blocked(g), "buttons: no way");
            g.Way = SetupWays.Later;
            g.Sub = null;
            T.Eq(null, SetupWizard.Blocked(g), "buttons: later can go on");
        }

        // Every combination on the Devices step with ways: a disabled button always has one short sentence.
        static void WaysBlockedSaysWhy()
        {
            int n = 0;
            string[] subs = { null, SetupWays.Intune, SetupWays.TaskSequence };
            foreach (string way in new string[] { "", SetupWays.Intune, SetupWays.TaskSequence, SetupWays.Both, SetupWays.Later })
                foreach (string sub in subs)
                    for (int bits = 0; bits < 1 << 9; bits++)
                    {
                        WizardGate g = new WizardGate();
                        g.Step = "devices";
                        g.UsesWays = true;
                        g.Way = way;
                        g.Sub = sub;
                        g.Question = (bits & 1) != 0;
                        g.NeedsShareOk = (bits & 2) != 0;
                        g.NeedsIntune = (bits & 4) != 0;
                        g.NeedsGroup = (bits & 8) != 0;
                        g.TsConnected = (bits & 16) != 0;
                        g.TsHasPackage = (bits & 32) != 0;
                        g.TsPackageCurrent = (bits & 64) != 0;
                        g.TsChosen = (bits & 128) != 0;
                        g.TsProblem = (bits & 256) != 0 ? "Add customer makes the customer code the steps need. More." : null;
                        string why = SetupWizard.Blocked(g);
                        if (why == null) continue;
                        n++;
                        if (why.Trim().Length == 0 || !why.EndsWith(".") || why.IndexOf(". ", StringComparison.Ordinal) >= 0 || why.Length > 90)
                        { T.Check(false, "ways: a blocked button has one short sentence: '" + why + "'"); return; }
                    }
            T.Check(n > 1000, "ways: many blocked cases were checked: " + n);
        }
    }
}
