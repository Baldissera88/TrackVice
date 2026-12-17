namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;

    // 3.0.5 Package A: the groups of the Watch list, the strip and the head count the same items. The user's case, finished.
    public static class V305GroupTests
    {
        static readonly DateTime Now = V305Data.Now;

        public static void Run()
        {
            UserCaseFinished();
            Agreement();
            NotSeenGroup();
            AvailableGroup();
            UpdateOsNowhere();
            RunningCase();
            PhaseClick();
            OldAgentAndNoEsp();
        }

        static Session Finished()
        {
            Session s = V305Data.UserCase();
            ExpectedApps.Merge(s, DeviceApps.Set(s), Now, true);
            return s;
        }

        static WatchGroup Group(List<WatchGroup> l, string key)
        {
            foreach (WatchGroup g in l) if (g.Key == key) return g;
            return null;
        }

        static bool Has(WatchGroup g, string name)
        {
            if (g == null) return false;
            foreach (Item i in g.Items) if (ExpectedApps.TitleOf(i) == name) return true;
            return false;
        }

        static void UserCaseFinished()
        {
            Session s = V305Data.UserCase();
            ExpectedApps.Merge(s, DeviceApps.Set(s), Now, true);
            List<WatchGroup> l = WatchGroups.Build(s, Now);
            T.Check(Group(l, WatchGroups.RunningKey) == null, "case: no Still running group on a finished deployment");
            WatchGroup dev = Group(l, Phases.DeviceSetup), acct = Group(l, Phases.AccountSetup);
            T.Check(dev != null && acct != null, "case: Device setup and Account setup groups");
            T.Check(Has(dev, "Contoso Notes") && Has(dev, "Fabrikam Zip"), "case: the device apps are under Device setup");
            T.Check(Has(dev, "Microsoft Intune Management Extension"), "case: the IME agent MSI is under Device setup");
            T.Check(Has(dev, "Contoso Label Printer"), "case: the MSI LOB is under Device setup");
            T.Check(Has(acct, "Contoso FTP") && Has(acct, "Fabrikam Screenshot"), "case: the user apps are under Account setup");
            T.Check(Has(acct, "Contoso Whiteboard"), "case: the user's store app is under Account setup");
            T.Check(!Has(acct, "Contoso Notes") && !Has(dev, "Contoso FTP"), "case: no app is under the wrong target");
            T.Check(Has(acct, "Apps (ESP)"), "case: the ESP step is called Apps (ESP)");
            T.Check(Group(l, Phases.IntuneApps) == null, "case: no Apps group is left");
            T.Eq("\u2713 13 of 13 \u00b7 26 min \u00b7 1 not seen", dev.Line, "case: Device setup line");
            T.Check(dev.Finished && !dev.Bad, "case: Device setup is finished, not bad");
            T.Eq(13, dev.Total, "case: Device setup total");
            T.Check(acct.Finished && acct.Line.StartsWith("\u2713 17 of 17", StringComparison.Ordinal) && !acct.Line.Contains("not seen"), "case: Account setup line: " + acct.Line);
            T.Check(!WatchGroups.IsOpen(dev, null) && !WatchGroups.IsOpen(acct, null), "case: finished phases are folded");
        }

        // Head, strip and groups count the same items.
        static void Agreement()
        {
            Session s = Finished();
            List<WatchGroup> groups = WatchGroups.Build(s, Now);
            List<WatchSummary.StripCell> cells = WatchSummary.Strip(s, Now);
            int stripTotal = 0, groupTotal = 0;
            foreach (WatchSummary.StripCell c in cells)
            {
                string[] p = c.Count.Split('/');
                stripTotal += int.Parse(p[1]);
                WatchGroup g = Group(groups, c.Key);
                T.Check(g != null, "agree: a group for the strip cell " + c.Name);
                if (g == null) continue;
                T.Eq(p[0] + "/" + p[1], g.Done + "/" + g.Total, "agree: strip = group for " + c.Name);
                T.Check(g.Line.Contains(p[0] + " of " + p[1]), "agree: the group line has the strip's count for " + c.Name);
                groupTotal += g.Total;
                T.Eq(c.Tip.Contains("not seen"), g.Line.Contains("not seen"), "agree: 'not seen' in the tip and the line of " + c.Name);
                T.Eq(g.Line.Contains("not seen") ? 1 : 0, c.NotSeen, "agree: NotSeen of the cell " + c.Name);
            }
            T.Eq(stripTotal, groupTotal, "agree: the strip and the groups hold the same number of items");
            string line = WatchHead.Line(s, WatchHead.Overall(s, false));
            T.Check(line.StartsWith(stripTotal + " of " + stripTotal + " items done", StringComparison.Ordinal), "agree: the head line has the same number: " + line);
            T.Eq(State.Succeeded, WatchHead.Overall(s, false), "agree: the head says done");
            foreach (WatchSummary.StripCell c in cells) T.Eq(WatchHead.Good, c.Level, "agree: every cell is green: " + c.Name);
            T.Eq("Device setup, 13 of 13 \u00b7 26 min \u00b7 1 not seen", Cell(cells, Phases.DeviceSetup).Tip, "agree: the tip of Device setup");
            T.Eq("13/13", Cell(cells, Phases.DeviceSetup).Count, "agree: the count of the cell");
            T.Check(Phases.DeviceSetup == Cell(cells, Phases.DeviceSetup).Key, "agree: key");
            // The progress is 100 %: the not-seen app and the Available app have no weight.
            T.Eq(100.0, OverallProgress.Percent(s, Now, null), "agree: 100 %");
        }

        static WatchSummary.StripCell Cell(List<WatchSummary.StripCell> l, string key)
        {
            foreach (WatchSummary.StripCell c in l) if (c.Key == key) return c;
            return null;
        }

        static void NotSeenGroup()
        {
            Session s = Finished();
            List<WatchGroup> l = WatchGroups.Build(s, Now);
            WatchGroup g = Group(l, AppPlace.NotSeenKey);
            T.Check(g != null, "notseen: the group exists");
            T.Eq("Not on the device", g.Name, "notseen: name");
            T.Eq(1, g.Items.Count, "notseen: one app");
            T.Eq("Contoso Intranet Shortcut", g.Items[0].Name, "notseen: the Intranet shortcut");
            T.Eq("1 app \u00b7 required, not seen", g.Line, "notseen: header");
            T.Check(g.Quiet && !g.Bad && !g.Running, "notseen: quiet, never bad");
            T.Check(WatchGroups.IsOpen(g, null), "notseen: open by default");
            T.Check(!WatchGroups.IsOpen(g, new Dictionary<string, bool> { { AppPlace.NotSeenKey, false } }), "notseen: the user can fold it");
            T.Eq(AppPlace.NotSeenKey, WatchGroups.GroupOf(l, g.Items[0].Key), "notseen: GroupOf");
            T.Eq("Not seen", WatchHead.Chip(g.Items[0]), "notseen: chip");
            T.Eq(WatchHead.Quiet, WatchHead.ChipLevel(g.Items[0]), "notseen: quiet level");
            // The group comes after the phases.
            T.Eq(AppPlace.NotSeenKey, l[l.Count - 2].Key, "notseen: second last");
            T.Eq(AppPlace.AvailableKey, l[l.Count - 1].Key, "notseen: Available is last");
        }

        static void AvailableGroup()
        {
            Session s = Finished();
            List<WatchGroup> l = WatchGroups.Build(s, Now);
            WatchGroup g = Group(l, AppPlace.AvailableKey);
            T.Check(g != null, "available: the group exists");
            T.Eq("Available", g.Name, "available: name");
            T.Eq("1 app \u00b7 in Company Portal", g.Line, "available: header");
            T.Check(g.Quiet && !g.Bad, "available: quiet");
            T.Check(!WatchGroups.IsOpen(g, null), "available: folded by default");
            T.Check(WatchGroups.IsOpen(g, new Dictionary<string, bool> { { AppPlace.AvailableKey, true } }), "available: the user can open it");
            T.Eq("Contoso Training", g.Items[0].Name, "available: the app");
            T.Eq("Available", WatchHead.Chip(g.Items[0]), "available: chip");
            // Not counted anywhere.
            foreach (WatchGroup x in l) if (x.Key != AppPlace.AvailableKey) T.Check(!Has(x, "Contoso Training"), "available: not in " + x.Name);
            foreach (WatchSummary.StripCell c in WatchSummary.Strip(s, Now)) T.Check(c.Key != AppPlace.AvailableKey, "available: not in the strip");
            // Two available apps.
            Item more = V305Data.Add(s, IntuneKeys.App("a1000000-0000-4000-8000-0000000000f1"), "Fabrikam Visio", Kinds.Win32App, Phases.IntuneApps, State.Pending, 20, null);
            more.Set(AppGroups.AssignmentKey, AppGroups.Available);
            more.Set(AppGroups.TargetKey, AppGroups.User);
            s.Rebuild();
            WatchGroup two = Group(WatchGroups.Build(s, Now), AppPlace.AvailableKey);
            T.Eq("2 apps \u00b7 in Company Portal", two.Line, "available: two apps");
            T.Eq(State.Succeeded, WatchHead.Overall(s, false), "available: a pending available app does not hold the head");
            // An Available app the user starts is placed like a required one.
            more.State = State.Installing;
            AppLayout l2 = AppPlace.Of(s, Now);
            T.Check(!l2.Available.Contains(more), "available: one that installs is not idle");
            T.Eq(Phases.AccountSetup, l2.PhaseOf[more], "available: and goes to its target's phase");
        }

        static void UpdateOsNowhere()
        {
            Session s = Finished();
            T.Check(s.ExpectedText != null && !s.ExpectedText.Contains("Earlier deployments also had"), "update os: with the device's list the history says nothing");
            Session h = V305Data.UserCase();
            ExpectedApps.Merge(h, V305Data.History(), Now, true);
            foreach (WatchGroup g in WatchGroups.Build(h, Now))
                foreach (Item i in g.Items) T.Check(!ExpectedApps.TitleOf(i).Contains("Update OS"), "update os: not in group " + g.Name);
            AppLayout l = AppPlace.Of(h, Now);
            T.Eq(0, l.Waiting.Count + l.NotSeen.Count, "update os: not waiting, not missing");
            string line = WatchHead.Line(h, WatchHead.Overall(h, false));
            T.Check(!line.Contains("Update OS") && !line.Contains("expected app"), "update os: not in the head line: " + line);
            T.Eq(State.Succeeded, WatchHead.Overall(h, false), "update os: the head is done");
            // The screenshot case: Graph said 429, the device's list is there. Its placeholder from the old rule does not exist.
            foreach (Item i in s.Items) T.Check(i.Name != "Update OS", "update os: no item");
        }

        static void RunningCase()
        {
            Session s = V305Data.Running();
            ExpectedApps.Merge(s, DeviceApps.Set(s), Now, true);
            List<WatchGroup> l = WatchGroups.Build(s, Now);
            WatchGroup run = Group(l, WatchGroups.RunningKey);
            T.Check(run != null, "running: Still running exists");
            T.Eq(State.Installing, WatchHead.Overall(s, false), "running: the head runs");
            T.Check(Has(run, "Contoso FTP") && Has(run, "Apps (ESP)"), "running: the running app and the ESP step");
            T.Check(Has(run, "Contoso Intranet Shortcut"), "running: the app that has not shown is listed as waiting");
            T.Eq(run.Items[run.Items.Count - 1].Name, "Contoso Intranet Shortcut", "running: the waiting one is last");
            T.Eq("Not on the device yet", WatchHead.Chip(run.Items[run.Items.Count - 1]), "running: its chip");
            T.Eq(null, Group(l, AppPlace.NotSeenKey), "running: no Not on the device group yet");
            T.Check(Group(l, AppPlace.AvailableKey) != null, "running: Available is there");
            // The waiting app is not in any count.
            WatchGroup acct = Group(l, Phases.AccountSetup);
            T.Eq(17, acct.Total, "running: Account setup counts only items of the deployment");
            string title = WatchSummary.HeadTitle(s, State.Installing);
            T.Check(title.StartsWith("Account setup \u00b7 15 of 17", StringComparison.Ordinal), "running: head title: " + title);
            T.Eq("15/17", Cell(WatchSummary.Strip(s, Now), Phases.AccountSetup).Count, "running: strip");
            T.Eq(15, acct.Done, "running: group");
        }

        static void PhaseClick()
        {
            Session s = V305Data.Running();
            List<WatchGroup> l = WatchGroups.Build(s, Now);
            T.Eq(Phases.AccountSetup, WatchGroups.TargetOfPhase(l, Phases.AccountSetup), "click: a phase with finished items goes to its group");
            // A phase whose items are all open goes to Still running, by the view phase, not the session's phase.
            Session t = new Session();
            t.SinceUtc = Now.AddMinutes(-30);
            foreach (string k in new string[] { Phases.DeviceSetup, Phases.AccountSetup, Phases.IntuneApps })
                t.Phases.Add(new Phase { Key = k, Name = Phases.Name(k), Order = Phases.Order(k) });
            Item a = V305Data.Add(t, IntuneKeys.App(V305Data.NotesId), "Contoso Notes", Kinds.Win32App, Phases.AccountSetup, State.Installing, 5, null);
            a.Set(AppGroups.TargetKey, AppGroups.Device);
            V305Data.Add(t, "dev1", "Contoso dev 1", Kinds.Policy, Phases.DeviceSetup, State.Succeeded, 25, 20);
            t.Rebuild();
            List<WatchGroup> tl = WatchGroups.Build(t, Now);
            T.Eq(WatchGroups.RunningKey, WatchGroups.GroupOf(tl, a.Key), "click: the running app is in Still running");
            T.Eq(Phases.DeviceSetup, WatchGroups.Build(t, Now)[0].ItemPhase[a], "click: the group knows its view phase");
            T.Eq(Phases.DeviceSetup, WatchGroups.TargetOfPhase(tl, Phases.DeviceSetup), "click: Device setup goes to its own group");
            T.Eq(null, WatchGroups.TargetOfPhase(tl, Phases.IntuneApps), "click: a phase that is not there goes nowhere");
        }

        static void OldAgentAndNoEsp()
        {
            Session o = V305Data.OldAgent();
            List<WatchGroup> l = WatchGroups.Build(o, Now);
            WatchGroup dev = Group(l, Phases.DeviceSetup), acct = Group(l, Phases.AccountSetup);
            T.Check(Has(dev, "Contoso Notes") && Has(acct, "Contoso FTP"), "old agent: the item Target still places the apps");
            T.Check(Has(Group(l, AppPlace.AvailableKey), "Contoso Training"), "old agent: Available from the item's assignment");
            T.Eq(null, Group(l, AppPlace.NotSeenKey), "old agent: no list, no not-seen");
            Session n = V305Data.NoEsp();
            List<WatchGroup> nl = WatchGroups.Build(n, Now);
            T.Eq(1, nl.Count, "noesp: one group");
            T.Eq("Apps", nl[0].Name, "noesp: Apps");
            T.Check(nl[0].Line.StartsWith("\u2713 2 of 2", StringComparison.Ordinal), "noesp: line: " + nl[0].Line);
        }
    }
}
