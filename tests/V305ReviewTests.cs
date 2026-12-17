namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;

    // 3.0.5 review fixes: a calm finding, no time left on a finished deployment, the target in the not-seen words, hidden
    // duplicates out of the counts and the done rule, and the upload signature of the device's app list.
    public static class V305ReviewTests
    {
        static readonly DateTime Now = V305Data.Now;

        public static void Run()
        {
            CalmFinding();
            FinishedHasNoTimeLeft();
            NotSeenTarget();
            HiddenDuplicate();
            UploadSignature();
        }

        static Session Finished()
        {
            Session s = V305Data.UserCase();
            ExpectedApps.Merge(s, DeviceApps.Set(s), Now, true);
            return s;
        }

        static void CalmFinding()
        {
            Session s = V305Data.UserCase();
            ExpectedApps.Merge(s, DeviceApps.Set(s), Now.AddMinutes(30), true);
            List<Finding> l = s.Findings.FindAll(delegate (Finding f) { return f.Kind == FindingKinds.ExpectedMissing; });
            T.Eq(1, l.Count, "calm: one finding");
            T.Eq("Info", l[0].SeverityName, "calm: Info, not Warning");
        }

        static void FinishedHasNoTimeLeft()
        {
            Session s = Finished();
            T.Eq(1, AppPlace.Of(s, Now).NotSeen.Count, "time left: one app not seen");
            T.Eq(1, AppPlace.Of(s, Now).Available.Count, "time left: one app only available");
            T.Check(s.CountComplete < s.Items.Count, "time left: the session has items that are not complete");
            T.Check(!TimeLeft.StillRuns(s), "time left: a finished deployment does not still run");
            T.Eq(null, DeploymentEstimate.Make(s, Now, TimeSpan.Zero, null, null), "time left: no estimate, so no 'Taking longer than usual'");
            Session r = V305Data.Running();
            ExpectedApps.Merge(r, DeviceApps.Set(r), Now, true);
            T.Check(TimeLeft.StillRuns(r), "time left: a running deployment still runs");
            // An Available app alone does not keep a deployment running.
            Session a = V305Data.UserCase();
            a.Assigned.RemoveAll(delegate (AssignedApp x) { return x.Id == V305Data.IntranetId; });
            T.Check(!TimeLeft.StillRuns(a), "time left: an Available app alone does not hold it");
        }

        static void NotSeenTarget()
        {
            Session s = Finished();
            Item intranet = s.Find(ExpectedApps.Key(new ExpectedApp { Id = V305Data.IntranetId }));
            T.Check(intranet != null && ExpectedApps.NotSeen(intranet), "words: the device app is not seen");
            string lead = WatchHead.NotSeenLead(s, intranet);
            T.Check(lead.StartsWith("Required for this device in the app list", StringComparison.Ordinal), "words: device target: " + lead);
            T.Check(!lead.Contains("(or its user)"), "words: no 'or its user' for a known target");

            Session u = V305Data.UserCase();
            u.User = "adele.vance@contoso.com";
            u.Upsert(V305Data.Ime("a1000000-0000-4000-8000-0000000000a7", "Fabrikam Archive", AppGroups.User, AppGroups.Required, 72));
            ExpectedApps.Merge(u, DeviceApps.Set(u), Now, true);
            Item archive = u.Find(ExpectedApps.Key(new ExpectedApp { Id = "a1000000-0000-4000-8000-0000000000a7" }));
            T.Check(archive != null && ExpectedApps.NotSeen(archive), "words: the user app is not seen");
            string ul = WatchHead.NotSeenLead(u, archive);
            T.Check(ul.StartsWith("Required for adele.vance@contoso.com in the app list", StringComparison.Ordinal), "words: user target names the user: " + ul);
            T.Check(WatchHead.NotSeenWords(u, archive).StartsWith(ul, StringComparison.Ordinal), "words: the panel text starts with the lead");
            T.Eq(4, WatchHead.NotSeenReasons(u, archive).Length, "words: four reasons");

            // No user known: plain words.
            Session n = V305Data.UserCase();
            n.User = null;
            n.Upsert(V305Data.Ime("a1000000-0000-4000-8000-0000000000a7", "Fabrikam Archive", AppGroups.User, AppGroups.Required, 72));
            ExpectedApps.Merge(n, DeviceApps.Set(n), Now, true);
            Item na = n.Find(ExpectedApps.Key(new ExpectedApp { Id = "a1000000-0000-4000-8000-0000000000a7" }));
            T.Check(WatchHead.NotSeenLead(n, na).StartsWith("Required for the user of this device in", StringComparison.Ordinal), "words: no user name: " + WatchHead.NotSeenLead(n, na));

            // Intune (Graph) set without a device list, target unknown: the old words.
            Session g = V305Data.OldAgent();
            ExpectedSet set = new ExpectedSet();
            set.Source = ExpectedSources.Intune;
            set.ReadUtc = Now;
            set.Apps.Add(new ExpectedApp { Id = V305Data.IntranetId, Name = "Contoso Intranet Shortcut" });
            ExpectedApps.Merge(g, set, Now, false);
            Item gi = g.Find(ExpectedApps.Key(set.Apps[0]));
            T.Check(gi != null && ExpectedApps.NotSeen(gi), "words: graph app not seen");
            T.Check(WatchHead.NotSeenLead(g, gi).StartsWith("Intune lists it as required for this device (or its user)", StringComparison.Ordinal), "words: unknown target: " + WatchHead.NotSeenLead(g, gi));
        }

        static Session WithDuplicate(State regState)
        {
            Session s = V305Data.UserCase();
            Item byId = V305Data.Add(s, "esp:modern:a1000000-0000-4000-8000-0000000000bb", "Contoso Whiteboard", Kinds.StoreApp, Phases.AccountSetup, State.Succeeded, 30, 20);
            byId.Set("ID", "a1000000-0000-4000-8000-0000000000bb");
            byId.Set(AppGroups.TargetKey, AppGroups.User);
            Item reg = s.Find("store:" + V305Data.WhiteboardPfn);
            reg.Name = V305Data.WhiteboardPfn;
            reg.State = regState;
            s.Rebuild();
            return s;
        }

        static void HiddenDuplicate()
        {
            Session s = WithDuplicate(State.Succeeded);
            T.Eq(1, AppPlace.Of(s, Now).Duplicates.Count, "duplicate: hidden");
            T.Eq(s.Items.Count - 1, AppPlace.VisibleItems(s), "duplicate: not in the visible count");
            T.Eq(V305Data.UserCase().Items.Count, AppPlace.VisibleItems(V305Data.UserCase()), "duplicate: nothing hidden, every item counts");
            T.Eq(0, AppPlace.VisibleItems(null), "duplicate: no session");

            // A hidden duplicate that still says pending does not keep the deployment unfinished while the head says done.
            Session p = WithDuplicate(State.Pending);
            ExpectedApps.Merge(p, DeviceApps.Set(p), Now, false);
            T.Eq(State.Succeeded, WatchHead.Overall(p, false), "duplicate: the head is done");
            T.Check(ExpectedApps.Finished(p, Now, false), "duplicate: Finished agrees with the head");
            T.Eq(0, AppPlace.Of(p, Now).Waiting.Count, "duplicate: nothing waits");
            T.Eq(1, AppPlace.Of(p, Now).NotSeen.Count, "duplicate: the not-seen app is in its group");
            foreach (WatchGroup g in WatchGroups.Build(p, Now)) T.Check(!g.Running, "duplicate: no Still running group");
            // An installing duplicate still counts as activity, for both rules.
            Session a = WithDuplicate(State.Installing);
            T.Eq(State.Installing, WatchHead.Overall(a, false), "duplicate installing: head installing");
            T.Check(!ExpectedApps.Finished(a, Now, false), "duplicate installing: not finished");
        }

        static void UploadSignature()
        {
            Session s = V305Data.UserCase();
            string c0 = AgentCadence.ContentSignature(s);
            // The hourly check-in only makes the times newer: no upload of its own.
            foreach (AssignedApp a in s.Assigned) a.SeenUtc = a.SeenUtc.AddHours(1);
            T.Eq(c0, AgentCadence.ContentSignature(s), "upload: a newer time alone does not change the content signature");
            string sig = AgentData.Signature(s);
            s.Upsert(V305Data.Ime("a1000000-0000-4000-8000-0000000000a8", "Fabrikam Maps", AppGroups.Device, AppGroups.Required, 1));
            T.Check(c0 != AgentCadence.ContentSignature(s), "upload: a new app goes up soon");
            T.Check(sig != AgentData.Signature(s), "upload: a new app is a change");
            string c1 = AgentCadence.ContentSignature(s);
            s.Upsert(V305Data.Ime("a1000000-0000-4000-8000-0000000000a8", "Fabrikam Maps", AppGroups.Device, AppGroups.Available, 1));
            T.Check(c1 != AgentCadence.ContentSignature(s), "upload: a new intent goes up soon");
            s.Assigned = null;
            T.Check(AgentCadence.ContentSignature(s).Length > 0, "upload: a null list does not throw");
        }
    }
}
