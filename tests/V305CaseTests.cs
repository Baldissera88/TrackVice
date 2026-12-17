namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;

    // The real case of 3.0.4 (MANSOFT-62132), end to end through the real IME parser: the device lists its apps, Graph answers
    // 429, the earlier deployments knew "Update OS". Names are made up.
    public static class V305CaseTests
    {
        static readonly DateTime Now = V305Data.Now;
        const string Notes = "d1000000-0000-4000-8000-000000000001", Zip = "d1000000-0000-4000-8000-000000000002", Ftp = "d1000000-0000-4000-8000-000000000003";

        static string Pol(string id, string name, int intent, int target)
        {
            return "{\"Id\":\"" + id + "\",\"Name\":\"" + name + "\",\"Version\":1,\"Intent\":" + intent + ",\"TargetType\":" + target + ",\"DetectionRule\":null}";
        }

        static Session Build(bool finished)
        {
            ImeLogParser p = new ImeLogParser("AppWorkload");
            List<Obs> obs = new List<Obs>();
            LogLine l = new LogLine();
            l.Text = l.Raw = "[Win32App] Get policies = [" + Pol(Notes, "Contoso Notes", 3, 2) + "," + Pol(Zip, "Fabrikam Zip", 3, 2) + "," + Pol(Ftp, "Contoso FTP", 3, 1) + "]";
            l.Utc = Now.AddMinutes(-30);
            l.File = "AppWorkload.log";
            l.LineNo = 1;
            l.Thread = "7";
            p.Read(l, obs);
            Session s = new Session();
            s.Computer = "PC-CASE-02";
            s.SinceUtc = Now.AddMinutes(-150);
            foreach (string k in new string[] { Phases.DeviceSetup, Phases.AccountSetup, Phases.IntuneApps }) s.Phases.Add(new Phase { Key = k, Name = Phases.Name(k), Order = Phases.Order(k) });
            new Tracker(s).ApplyAll(obs);
            V305Data.Add(s, "dev", "Contoso device policy", Kinds.Policy, Phases.DeviceSetup, State.Succeeded, 140, 100);
            V305Data.Add(s, "acct", "Contoso user policy", Kinds.Policy, Phases.AccountSetup, State.Succeeded, 90, 60);
            V305Data.Add(s, "msi:5b0d1c2e-7a41-4c6f-9a0e-2f6d3c8b1a01", "Microsoft Intune Management Extension", Kinds.MsiApp, Phases.IntuneApps, State.Succeeded, 120, 110);
            // The real apps installed under Account setup, as the 3.0.4 screenshot had them.
            foreach (string[] a in new string[][] { new string[] { Notes, "Contoso Notes" }, new string[] { Zip, "Fabrikam Zip" }, new string[] { Ftp, "Contoso FTP" } })
            {
                Item i = V305Data.Add(s, IntuneKeys.App(a[0]), a[1], Kinds.Win32App, Phases.AccountSetup, finished ? State.Succeeded : State.Installing, 80, finished ? 70 : (int?)null);
                i.Set("ID", a[0]);
            }
            s.Rebuild();
            return s;
        }

        public static void Run()
        {
            Session s = Build(true);
            T.Check(DeviceApps.Known(s), "case: the IME list makes the device's list known");
            T.Eq(3, DeviceApps.Current(s).Count, "case: three listed apps");
            // Graph answered 429: no Graph set. The earlier deployments knew Update OS.
            ExpectedSet chosen = ExpectedChoice.Pick(DeviceApps.Set(s), null, V305Data.History(), true, true);
            T.Eq(ExpectedSources.Device, chosen.Source, "case: the device's list is the expected set, not the earlier deployments");
            T.Check(!ExpectedChoice.GraphNeeded(s, chosen), "case: Graph is not asked");
            ExpectedApps.Merge(s, chosen, Now, true);
            ExpectedApps.Merge(s, V305Data.History(), Now, true);
            foreach (Item i in s.Items) T.Check(!i.Expected, "case: nothing is expected or missing: " + i.DisplayName);
            T.Check(s.Items.FindAll(delegate (Item i) { return i.DisplayName == "Update OS"; }).Count == 0, "case: Update OS is not an item");
            T.Check(s.Findings.FindAll(delegate (Finding f) { return f.Kind == FindingKinds.ExpectedMissing; }).Count == 0, "case: Update OS is never missing");
            T.Check(s.ExpectedText != null && s.ExpectedText.Contains("Update OS"), "case: Update OS is only a hint in the text");
            AppLayout l = AppPlace.Of(s, Now);
            T.Eq(0, l.NotSeen.Count, "case: nothing not on the device");
            T.Eq(0, l.Waiting.Count, "case: nothing waits");
            T.Eq(State.Succeeded, WatchHead.Overall(s, false), "case: the deployment is finished");
            T.Eq(AppGroups.Device, AppPlace.TargetOf(s, s.Find(IntuneKeys.App(Notes))), "case: the device app is a device app");
            T.Eq(AppGroups.User, AppPlace.TargetOf(s, s.Find(IntuneKeys.App(Ftp))), "case: the user app is a user app");
            T.Eq(Phases.DeviceSetup, l.PhaseOf[s.Find(IntuneKeys.App(Notes))], "case: device apps are listed under Device setup");
            T.Eq(Phases.DeviceSetup, l.PhaseOf[s.Find(IntuneKeys.App(Zip))], "case: the second device app too");
            T.Eq(Phases.AccountSetup, l.PhaseOf[s.Find(IntuneKeys.App(Ftp))], "case: user apps are listed under Account setup");
            foreach (WatchGroup g in WatchGroups.Build(s, Now))
                T.Check(g.Key != "watch:running" && !(g.Name == "Still running"), "case: no Still running group after the deployment finished");

            // An app the device lists as required that never shows: calm, in its own group, not Still running.
            Session m = Build(true);
            m.Upsert(V305Data.Ime("d1000000-0000-4000-8000-000000000009", "Contoso Intranet Shortcut", AppGroups.Device, AppGroups.Required, 30));
            ExpectedApps.Merge(m, DeviceApps.Set(m), Now.AddMinutes(20), true);
            AppLayout ml = AppPlace.Of(m, Now.AddMinutes(20));
            T.Eq(1, ml.NotSeen.Count, "case: the required app that never shows is not on the device");
            bool still = false;
            foreach (WatchGroup g in WatchGroups.Build(m, Now.AddMinutes(20))) if (g.Name == "Still running") still = true;
            T.Check(!still, "case: and it does not make Still running");
            T.Eq(State.Succeeded, WatchHead.Overall(m, false), "case: the head stays Succeeded");

            // A Store item named from the PFN next to the Intune-named item is listed once, in the groups and in the classic layout.
            Session d = Build(true);
            Item byId = V305Data.Add(d, IntuneKeys.App("d1000000-0000-4000-8000-0000000000aa"), "Contoso Whiteboard", Kinds.StoreApp, Phases.AccountSetup, State.Succeeded, 60, 50);
            byId.Set("ID", "d1000000-0000-4000-8000-0000000000aa");
            Item reg = V305Data.Add(d, "store:contoso.whiteboard_8wekyb3d8bbwe", "Contoso.Whiteboard", Kinds.StoreApp, Phases.IntuneApps, State.Succeeded, 60, 50);
            d.Rebuild();
            int listed = 0;
            foreach (WatchGroup g in WatchGroups.Build(d, Now)) foreach (Item i in g.Items) if (i == byId || i == reg) listed++;
            T.Eq(1, listed, "case: the Whiteboard is listed once");
            int inPhases = 0;
            foreach (Phase ph in AppPlace.Of(d, Now).Phases) foreach (Item i in ph.Items) if (i == byId || i == reg) inPhases++;
            T.Eq(1, inPhases, "case: and once in the layout phases (classic)");

            // While the deployment runs, the same list is expected and nothing comes from the earlier deployments.
            Session r = Build(false);
            ExpectedApps.Merge(r, ExpectedChoice.Pick(DeviceApps.Set(r), null, V305Data.History(), true, true), Now, true);
            T.Check(r.Items.FindAll(delegate (Item i) { return i.Expected; }).Count == 0, "case running: all three apps have items, no placeholder, no Update OS");
        }
    }
}
