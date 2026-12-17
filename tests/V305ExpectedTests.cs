namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;

    // 3.0.5 Package A: the device's own list as the expected set, the history hint, Graph only before the device knows, one done rule.
    public static class V305ExpectedTests
    {
        static readonly DateTime Now = V305Data.Now;

        public static void Run()
        {
            KnownAndStale();
            SetRules();
            FillNames();
            DeviceSetMerge();
            HistoryIsAHint();
            GraphOnlyBeforeKnown();
            FinishedRule();
            OneDoneRule();
            WaitingNotSeen();
            Findings();
        }

        static ExpectedApp Of(ExpectedSet s, string id)
        {
            foreach (ExpectedApp a in s.Apps) if (a.Id == id) return a;
            return null;
        }

        static void KnownAndStale()
        {
            T.Check(DeviceApps.Known(V305Data.UserCase()), "known: a session with an IME list");
            T.Check(!DeviceApps.Known(V305Data.OldAgent()), "known: a 3.0.3 agent has no list");
            T.Check(DeviceApps.Set(V305Data.OldAgent()) == null, "known: and so no device set");
            // The MDM records alone do not make the list known.
            Session m = new Session();
            m.Upsert(V305Data.Mdm("cc000000-0000-4000-8000-000000000001", "Contoso Msi", Kinds.MsiApp, "Device", "70", 5));
            T.Check(!DeviceApps.Known(m), "known: MDM records alone are not the app list");
            T.Eq(1, DeviceApps.Current(m).Count, "known: but they are current records");

            // The IME lists every hour: an app that was not listed for more than two hours is not expected.
            Session s = new Session();
            s.Upsert(V305Data.Ime("a1000000-0000-4000-8000-000000000001", "Contoso Old", AppGroups.Device, AppGroups.Required, 300));
            s.Upsert(V305Data.Ime("a1000000-0000-4000-8000-000000000002", "Contoso Now", AppGroups.Device, AppGroups.Required, 10));
            s.Upsert(V305Data.Ime("a1000000-0000-4000-8000-000000000003", "Contoso Hour Ago", AppGroups.Device, AppGroups.Required, 70));
            ExpectedSet set = DeviceApps.Set(s);
            T.Eq(2, set.Apps.Count, "stale: the app not listed for 4 h 50 min is dropped, the one 1 h older stays");
            T.Check(Of(set, "a1000000-0000-4000-8000-000000000001") == null, "stale: Contoso Old is not expected");
            // Each target has its own newest time: user apps last listed long ago stay while the user list is the newest of its kind.
            s.Upsert(V305Data.Ime("a1000000-0000-4000-8000-000000000004", "Contoso User App", AppGroups.User, AppGroups.Required, 600));
            T.Check(Of(DeviceApps.Set(s), "a1000000-0000-4000-8000-000000000004") != null, "stale: the user list is judged against the user's own newest time");
            s.Upsert(V305Data.Ime("a1000000-0000-4000-8000-000000000005", "Contoso User New", AppGroups.User, AppGroups.Required, 400));
            T.Check(Of(DeviceApps.Set(s), "a1000000-0000-4000-8000-000000000004") == null, "stale: a newer user list drops the older user app");
        }

        static void SetRules()
        {
            Session s = V305Data.UserCase();
            ExpectedSet set = DeviceApps.Set(s);
            T.Eq(ExpectedSources.Device, set.Source, "set: source Device");
            T.Eq("this device", set.SourceText, "set: source text");
            T.Eq("Expected: 5 apps (this device)", set.Header, "set: header");
            T.Eq(5, set.Apps.Count, "set: the five required Win32 apps, not the Available one");
            T.Check(Of(set, V305Data.TrainingId) == null, "set: an Available app is never expected");
            T.Check(Of(set, V305Data.IntranetId) != null, "set: the Intranet shortcut is expected");
            T.Eq(AppGroups.Device, Of(set, V305Data.IntranetId).Target, "set: with its target");
            T.Eq(AssignedSources.Ime, Of(set, V305Data.IntranetId).Source, "set: and its source");
            foreach (ExpectedApp a in set.Apps) T.Eq(AppGroups.Required, a.Assignment, "set: required only: " + a.Name);
            T.Check(Of(set, V305Data.LabelPrinterCode) == null && Of(set, V305Data.WhiteboardPfn) == null, "set: MDM records are never expected apps");

            // Uninstall, Dependency, Available never; one per ID, the device target wins.
            Session t = new Session();
            t.Upsert(V305Data.Ime("a1000000-0000-4000-8000-000000000011", "Contoso Uninstall", AppGroups.Device, AppGroups.Uninstall, 5));
            t.Upsert(V305Data.Ime("a1000000-0000-4000-8000-000000000012", "Contoso Dependency", AppGroups.Device, AppGroups.Dependency, 5));
            t.Upsert(V305Data.Ime("a1000000-0000-4000-8000-000000000013", "Contoso Both", AppGroups.User, AppGroups.Required, 5));
            t.Upsert(V305Data.Ime("a1000000-0000-4000-8000-000000000013", "Contoso Both", AppGroups.Device, AppGroups.Required, 6));
            t.Upsert(V305Data.Ime("a1000000-0000-4000-8000-000000000014", null, AppGroups.User, AppGroups.Required, 5));
            ExpectedSet u = DeviceApps.Set(t);
            T.Eq(2, u.Apps.Count, "set: Uninstall and Dependency are not expected; both targets of one app are one app");
            T.Eq(AppGroups.Device, Of(u, "a1000000-0000-4000-8000-000000000013").Target, "set: Device wins");
            T.Check(Of(u, "a1000000-0000-4000-8000-000000000014").Name == null, "set: a name may be empty");
            T.Check(DeviceApps.Known(t), "set: Known with a list that has no required app");
            Session e = new Session();
            e.Upsert(V305Data.Ime("a1000000-0000-4000-8000-000000000011", "Contoso Uninstall", AppGroups.Device, AppGroups.Uninstall, 5));
            T.Eq(0, DeviceApps.Set(e).Apps.Count, "set: a known list without required apps is an empty set, not null");
            T.Eq(0, ExpectedApps.Merge(e, DeviceApps.Set(e), Now, true), "set: and Merge does nothing with it");
        }

        static void FillNames()
        {
            Session t = new Session();
            t.Upsert(V305Data.Ime("a1000000-0000-4000-8000-000000000014", null, AppGroups.User, AppGroups.Required, 5));
            t.Upsert(V305Data.Ime("a1000000-0000-4000-8000-000000000015", "Contoso Named", AppGroups.User, AppGroups.Required, 5));
            ExpectedSet device = DeviceApps.Set(t);
            ExpectedSet graph = new ExpectedSet { Source = ExpectedSources.Intune };
            graph.Apps.Add(new ExpectedApp { Id = "A1000000-0000-4000-8000-000000000014", Name = "Contoso From Graph" });
            graph.Apps.Add(new ExpectedApp { Id = "a1000000-0000-4000-8000-000000000015", Name = "Contoso Graph Name" });
            DeviceApps.FillNames(device, graph);
            T.Eq("Contoso From Graph", Of(device, "a1000000-0000-4000-8000-000000000014").Name, "names: an empty name is filled by ID from Graph");
            T.Eq("Contoso Named", Of(device, "a1000000-0000-4000-8000-000000000015").Name, "names: the device's own name is kept");
            DeviceApps.FillNames(null, graph);
            DeviceApps.FillNames(device, null);
            T.Check(true, "names: nulls are fine");
        }

        static void DeviceSetMerge()
        {
            Session s = V305Data.UserCase();
            int n = ExpectedApps.Merge(s, DeviceApps.Set(s), Now, true);
            T.Eq(1, n, "merge: one placeholder: the Intranet shortcut");
            Item ph = null;
            foreach (Item i in s.Items) if (i.Expected) ph = i;
            T.Eq("Contoso Intranet Shortcut", ph.Name, "merge: its name");
            T.Check(ExpectedApps.NotSeen(ph), "merge: not seen, the deployment is finished");
            T.Eq(State.Pending, ph.State, "merge: still Pending");
            T.Eq(ExpectedSources.Device, ph.ExpectedSource, "merge: from the device");
            T.Eq(AppGroups.Device, AppGroups.Target(ph), "merge: with its target");
            T.Check(s.ExpectedText.Contains("1 not seen on the device"), "merge: the session text says so: " + s.ExpectedText);
            // The apps the ESP tracked were found, and not made placeholders.
            int placeholders = 0;
            foreach (Item i in s.Items) if (i.Expected) placeholders++;
            T.Eq(1, placeholders, "merge: no other placeholder");
            // Detach takes it out again.
            ExpectedApps.Strip(s);
            T.Eq(0, s.Items.FindAll(delegate (Item i) { return i.Expected; }).Count, "merge: Strip takes it out");
            T.Check(s.ExpectedText == null, "merge: and the text");
            // Not on a device where it was seen after all.
            Session r = V305Data.UserCase();
            V305Data.Add(r, IntuneKeys.App(V305Data.IntranetId), "Contoso Intranet Shortcut", Kinds.Win32App, Phases.AccountSetup, State.Succeeded, 5, 3).Set("ID", V305Data.IntranetId);
            r.Rebuild();
            T.Eq(0, ExpectedApps.Merge(r, DeviceApps.Set(r), Now, true), "merge: an app the device shows is no placeholder");
        }

        static void HistoryIsAHint()
        {
            Session s = V305Data.UserCase();
            ExpectedSet h = V305Data.History();
            T.Eq(0, ExpectedApps.Merge(s, h, Now, true), "history: no placeholder");
            T.Eq("Earlier deployments also had: Update OS", s.ExpectedText, "history: the hint");
            T.Eq(0, s.Findings.FindAll(delegate (Finding f) { return f.Kind == FindingKinds.ExpectedMissing; }).Count, "history: no finding, never missing");
            T.Eq(0, s.Items.FindAll(delegate (Item i) { return i.Expected; }).Count, "history: nothing expected");
            T.Eq(0, s.Items.FindAll(delegate (Item i) { return i.Name != null && i.Name.Contains("Update OS"); }).Count, "history: Update OS is no item");
            T.Eq(0, ExpectedApps.Merge(s, h, Now.AddHours(3), true), "history: not even much later");
            T.Eq(0, s.Findings.FindAll(delegate (Finding f) { return f.Kind == FindingKinds.ExpectedMissing; }).Count, "history: still no finding");
            // A running deployment: still no placeholder, nothing holds a phase open.
            Session r = V305Data.Running();
            ExpectedApps.Merge(r, h, Now, true);
            T.Check(!ExpectedApps.HoldsOpen(r), "history: nothing holds a phase open");
            T.Eq(0, AppPlace.Of(r, Now).Waiting.Count, "history: nothing waits");
            // More than three names: "and N more".
            ExpectedSet many = new ExpectedSet { Source = ExpectedSources.History, Runs = 5 };
            foreach (string n in new string[] { "A1", "B2", "C3", "D4", "E5" }) many.Apps.Add(new ExpectedApp { Name = "Contoso " + n, Kind = Kinds.Win32App, Seen = 5, Of = 5 });
            Session m = V305Data.UserCase();
            ExpectedApps.Merge(m, many, Now, true);
            T.Eq("Earlier deployments also had: Contoso A1, Contoso B2, Contoso C3 and 2 more", m.ExpectedText, "history: three names, then the number");
            // Nothing missing: no hint.
            ExpectedSet seen = new ExpectedSet { Source = ExpectedSources.History, Runs = 5 };
            seen.Apps.Add(new ExpectedApp { Name = "Contoso Notes", Kind = Kinds.Win32App, Seen = 5, Of = 5 });
            Session q = V305Data.UserCase();
            ExpectedApps.Merge(q, seen, Now, true);
            T.Check(q.ExpectedText == null, "history: nothing missing: no hint");
        }

        static void GraphOnlyBeforeKnown()
        {
            // Before the device has its list (an old agent) Graph still makes placeholders, as before.
            Session s = V305Data.OldAgent();
            T.Check(!DeviceApps.Known(s), "graph: the device does not know yet");
            ExpectedSet g = new ExpectedSet { Source = ExpectedSources.Intune };
            g.Apps.Add(new ExpectedApp { Id = V305Data.IntranetId, Name = "Contoso Intranet Shortcut", Kind = Kinds.Win32App, Assignment = AppGroups.Required });
            g.Apps.Add(new ExpectedApp { Id = "a1000000-0000-4000-8000-0000000000e1", Name = "Contoso Removal", Kind = Kinds.Win32App, Assignment = AppGroups.Uninstall });
            T.Eq(1, ExpectedApps.Merge(s, g, Now, true), "graph: a finished deployment: only the required app is told");
            Item ph = null;
            foreach (Item i in s.Items) if (i.Expected) ph = i;
            T.Check(ExpectedApps.NotSeen(ph), "graph: not seen");
            T.Eq(ExpectedSources.Intune, ph.ExpectedSource, "graph: from Intune");
            T.Eq("Required in Intune, not seen on the device", ph.Get(ExpectedApps.WhyKey), "graph: why");
            T.Eq("Intune (Graph)", AppPlace.SourceText(AppPlace.SourceOf(s, ph)), "graph: the source says Graph");
            // Running: both wait.
            Session r = V305Data.OldAgent();
            r.Find(IntuneKeys.App(V305Data.FtpId)).State = State.Installing;
            T.Eq(2, ExpectedApps.Merge(r, g, Now, true), "graph: while it runs the uninstall waits too");
        }

        static void FinishedRule()
        {
            Session s = V305Data.UserCase();
            T.Check(ExpectedApps.Finished(s, Now, true), "finished: all counted items done, no 15 quiet minutes (the newest news is 8 min old)");
            T.Check(ExpectedApps.Finished(s, Now, false), "finished: a saved session");
            T.Check(!ExpectedApps.Finished(null, Now, true), "finished: no session");
            T.Check(!ExpectedApps.Finished(new Session(), Now, true), "finished: nothing seen");
            // An Available app that waits (Pending) does not hold the deployment open.
            Item train = s.Find(IntuneKeys.App(V305Data.TrainingId));
            train.State = State.Pending;
            T.Check(ExpectedApps.Finished(s, Now, true), "finished: an app only in Company Portal is not counted");
            // A real item that waits does.
            Item ftp = s.Find(IntuneKeys.App(V305Data.FtpId));
            ftp.State = State.Pending;
            T.Check(!ExpectedApps.Finished(s, Now, true), "finished: a pending item holds it");
            ftp.State = State.Installing;
            T.Check(!ExpectedApps.Finished(s, Now, true), "finished: a running item holds it");
            ftp.State = State.Failed;
            T.Check(ExpectedApps.Finished(s, Now, true), "finished: a failed item is settled");
            // An Autopilot device that waits for its user: not finished until the user came or an hour passed.
            Session d = new Session();
            foreach (string k in new string[] { Phases.DeviceSetup, Phases.IntuneApps })
                d.Phases.Add(new Phase { Key = k, Name = Phases.Name(k), Order = Phases.Order(k) });
            V305Data.Add(d, "dev1", "Contoso dev 1", Kinds.Policy, Phases.DeviceSetup, State.Succeeded, 30, 5);
            d.Rebuild();
            T.Check(!ExpectedApps.Finished(d, Now, true), "finished: the device waits for its user");
            T.Check(ExpectedApps.Finished(d, Now, false), "finished: a saved session does not wait");
            T.Check(ExpectedApps.Finished(d, Now.AddMinutes(61), true), "finished: given up after an hour");
        }

        static string[] Sessions = { "UserCase", "Running", "OldAgent", "NoEsp" };

        static Session Build(string name)
        {
            switch (name)
            {
                case "Running": return V305Data.Running();
                case "OldAgent": return V305Data.OldAgent();
                case "NoEsp": return V305Data.NoEsp();
                default: return V305Data.UserCase();
            }
        }

        // ExpectedApps.Finished and WatchHead.Overall are one rule: finished is Succeeded or Failed, nothing else.
        static void OneDoneRule()
        {
            foreach (string name in Sessions)
            {
                foreach (bool useDevice in new bool[] { true, false })
                {
                    Session s = Build(name);
                    ExpectedSet set = useDevice ? DeviceApps.Set(s) : null;
                    if (set != null) ExpectedApps.Merge(s, set, Now, true);
                    State o = WatchHead.Overall(s, false);
                    bool done = o == State.Succeeded || o == State.Failed;
                    T.Eq(done, ExpectedApps.Finished(s, Now, true), "one rule: " + name + (useDevice ? " with the device set" : " plain") + " (" + o + ")");
                }
            }
            // The same with a failed item, and with a running one.
            Session f = V305Data.UserCase();
            f.Find(IntuneKeys.App(V305Data.ZipId)).State = State.Failed;
            ExpectedApps.Merge(f, DeviceApps.Set(f), Now, true);
            T.Eq(State.Failed, WatchHead.Overall(f, false), "one rule: a failure fails the head");
            T.Check(ExpectedApps.Finished(f, Now, true), "one rule: and finishes the deployment");
        }

        static void WaitingNotSeen()
        {
            // Running: the Intranet shortcut is waiting, not "not seen".
            Session s = V305Data.Running();
            T.Eq(1, ExpectedApps.Merge(s, DeviceApps.Set(s), Now, true), "waiting: one placeholder");
            Item ph = null;
            foreach (Item i in s.Items) if (i.Expected) ph = i;
            T.Check(!ExpectedApps.NotSeen(ph), "waiting: not 'not seen' while the deployment runs");
            T.Check(!ExpectedApps.HoldsOpen(s), "waiting: and it holds nothing open (the user has signed in)");
            AppLayout l = AppPlace.Of(s, Now);
            T.Check(l.Waiting.Contains(ph), "waiting: it is Waiting in the layout");
            T.Eq(0, l.NotSeen.Count, "waiting: nothing is not seen yet");
            T.Check(s.ExpectedText.Contains("1 not on the device yet"), "waiting: the session text: " + s.ExpectedText);
            T.Eq("Not on the device yet", WatchHead.Chip(ph), "waiting: the chip");
            // A device that waits for its user: the placeholder holds the deployment open.
            Session d = new Session();
            foreach (string k in new string[] { Phases.DeviceSetup, Phases.IntuneApps })
                d.Phases.Add(new Phase { Key = k, Name = Phases.Name(k), Order = Phases.Order(k) });
            V305Data.Add(d, "dev1", "Contoso dev 1", Kinds.Policy, Phases.DeviceSetup, State.Succeeded, 30, 5);
            d.Rebuild();
            d.Upsert(V305Data.Ime(V305Data.FtpId, "Contoso FTP", AppGroups.User, AppGroups.Required, 3));
            ExpectedApps.Merge(d, DeviceApps.Set(d), Now, true);
            T.Check(ExpectedApps.HoldsOpen(d), "waiting: while the user has not signed in the app holds the deployment open");
            AppLayout dl = AppPlace.Of(d, Now);
            T.Eq(0, dl.Waiting.Count, "waiting: it is then a counted item");
            T.Eq(State.Pending, WatchHead.Overall(d, false), "waiting: the head waits");
            // An hour later it is given up: not seen, nothing held.
            ExpectedApps.Merge(d, DeviceApps.Set(d), Now.AddHours(2), true);
            T.Check(!ExpectedApps.HoldsOpen(d), "waiting: given up");
            T.Eq(1, AppPlace.Of(d, Now).NotSeen.Count, "waiting: not seen");
            T.Eq(State.Succeeded, WatchHead.Overall(d, false), "waiting: the head is done");
        }

        static void Findings()
        {
            Session s = V305Data.UserCase();
            ExpectedApps.Merge(s, DeviceApps.Set(s), Now, true);
            T.Eq(0, s.Findings.FindAll(delegate (Finding f) { return f.Kind == FindingKinds.ExpectedMissing; }).Count, "finding: not before the deployment has been quiet for 15 min");
            ExpectedApps.Merge(s, DeviceApps.Set(s), Now.AddMinutes(30), true);
            List<Finding> l = s.Findings.FindAll(delegate (Finding f) { return f.Kind == FindingKinds.ExpectedMissing; });
            T.Eq(1, l.Count, "finding: after the quiet time one finding");
            T.Eq("Not seen on the device: Contoso Intranet Shortcut", l[0].Title, "finding: title");
            // Review fix: calm (Info), like its group "Not on the device".
            T.Eq(0, l[0].Severity, "finding: severity 0 (info)");
            T.Check(l[0].Message.Contains("app list of the device"), "finding: words for the device's own list: " + l[0].Message);
            // A failed deployment: no finding.
            Session f2 = V305Data.UserCase();
            f2.Find(IntuneKeys.App(V305Data.ZipId)).State = State.Failed;
            ExpectedApps.Merge(f2, DeviceApps.Set(f2), Now.AddMinutes(30), true);
            T.Eq(0, f2.Findings.FindAll(delegate (Finding f) { return f.Kind == FindingKinds.ExpectedMissing; }).Count, "finding: none when something failed");
            // Detach takes it out; Attach puts it back.
            ExpectedHold h = ExpectedApps.Detach(s);
            T.Eq(0, s.Findings.FindAll(delegate (Finding f) { return f.Kind == FindingKinds.ExpectedMissing; }).Count, "finding: Detach takes it out");
            ExpectedApps.Attach(s, h);
            T.Eq(1, s.Findings.FindAll(delegate (Finding f) { return f.Kind == FindingKinds.ExpectedMissing; }).Count, "finding: Attach puts it back");
        }
    }
}
