namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;

    // 3.0.4, package B: the groups of the Watch list.
    public static class V304GroupTests
    {
        public static void Run()
        {
            StillRunningFirst();
            FailedFirst();
            NoDuplicates();
            Defaults();
            Chosen();
            OnlyFailed();
            Targets();
            HeaderLines();
            FailedPhaseLine();
            DoneSession();
            Empty();
            GroupOfItem();
        }

        static WatchGroup Find(List<WatchGroup> l, string key)
        {
            foreach (WatchGroup g in l) if (g.Key == key) return g;
            return null;
        }

        static void StillRunningFirst()
        {
            List<WatchGroup> l = WatchGroups.Build(V304Data.UserCase(), V304Data.Now);
            T.Eq(WatchGroups.RunningKey, l[0].Key, "Still running is the first group");
            T.Eq("Still running", l[0].Name, "Still running name");
            T.Eq(2, l[0].Items.Count, "two open items");
            T.Eq("Apps", l[0].Items[0].Name, "the ESP step keeps its place before the Company Portal");
            T.Eq(V304Data.Portal, l[0].Items[1].Name, "the Company Portal is second");
            T.Check(l[0].Running && !l[0].Bad, "running, not bad");
            T.Eq(8, l.Count, "running group and seven phases");
            T.Eq(Phases.DevicePreparation, l[1].PhaseKey, "phases in order after it");
        }

        static void FailedFirst()
        {
            Session s = V304Data.UserCase();
            V304Data.Add(s, "app:bad", "Fabrikam Agent", Kinds.Win32App, Phases.Policies, State.Failed, 12, 6);
            V304Data.Add(s, "app:bad2", "Fabrikam Older", Kinds.Win32App, Phases.DeviceSetup, State.Failed, 25, 20);
            V304Data.Add(s, "app:wait", "Contoso Waiting", Kinds.Win32App, Phases.DeviceSetup, State.Pending, 5, null);
            Item e = V304Data.Add(s, "app:exp", "Contoso Expected", Kinds.Win32App, Phases.DeviceSetup, State.Pending, 5, null);
            e.Expected = true;
            s.Rebuild();
            WatchGroup g = WatchGroups.Build(s, V304Data.Now)[0];
            T.Eq(6, g.Items.Count, "six open items");
            T.Eq("Fabrikam Older", g.Items[0].Name, "failed first, the oldest failure first");
            T.Eq("Fabrikam Agent", g.Items[1].Name, "the newer failure second");
            T.Eq("Apps", g.Items[2].Name, "then the active ones");
            T.Eq(V304Data.Portal, g.Items[3].Name, "active, in order");
            T.Eq("Contoso Waiting", g.Items[4].Name, "then pending");
            T.Eq("Contoso Expected", g.Items[5].Name, "expected, not seen, last");
            T.Check(g.Bad, "bad when something failed");
            T.Eq("Failed and still running", g.Name, "failed and running: the name says both");
            T.Eq("6 items \u00b7 2 failed", g.Line, "header line with failures");
        }

        static void NoDuplicates()
        {
            foreach (Session s in new Session[] { V304Data.UserCase(), V304Data.FailedOnly(), V304Data.Done() })
            {
                Dictionary<string, int> seen = new Dictionary<string, int>();
                foreach (WatchGroup g in WatchGroups.Build(s, V304Data.Now))
                    foreach (Item i in g.Items) seen[i.Key] = (seen.ContainsKey(i.Key) ? seen[i.Key] : 0) + 1;
                bool dup = false;
                foreach (KeyValuePair<string, int> k in seen) if (k.Value > 1) dup = true;
                T.Check(!dup, "no item is listed twice in " + s.Computer);
                T.Eq(s.Items.Count, seen.Count, "every item is listed once in " + s.Computer);
            }
        }

        static void Defaults()
        {
            List<WatchGroup> l = WatchGroups.Build(V304Data.UserCase(), V304Data.Now);
            T.Check(WatchGroups.OpenByDefault(l[0]), "Still running is open");
            T.Check(WatchGroups.OpenByDefault(Find(l, Phases.AccountSetup)), "an unfinished phase is open");
            T.Check(!WatchGroups.OpenByDefault(Find(l, Phases.DevicePreparation)), "a finished phase is folded");
            T.Check(Find(l, Phases.Policies).Finished, "Policies finished");
            T.Check(!Find(l, Phases.AccountSetup).Finished, "Account setup not finished");
        }

        static void Chosen()
        {
            List<WatchGroup> l = WatchGroups.Build(V304Data.UserCase(), V304Data.Now);
            WatchGroup fin = Find(l, Phases.DevicePreparation), run = Find(l, Phases.AccountSetup);
            Dictionary<string, bool> c = new Dictionary<string, bool>();
            c[fin.Key] = true;
            c[run.Key] = false;
            T.Check(WatchGroups.IsOpen(fin, c), "the chosen open wins over folded by default");
            T.Check(!WatchGroups.IsOpen(run, c), "the chosen fold wins over open by default");
            T.Check(!WatchGroups.IsOpen(fin, null), "no choice: the default");
            T.Check(WatchGroups.IsOpen(l[0], new Dictionary<string, bool>()), "an empty choice: the default");
        }

        static void OnlyFailed()
        {
            List<WatchGroup> l = WatchGroups.Build(V304Data.FailedOnly(), V304Data.Now);
            T.Eq(WatchGroups.RunningKey, l[0].Key, "the failed item is in the first group");
            T.Eq("Failed", l[0].Name, "called Failed when only failed items are left");
            T.Eq("1 item \u00b7 1 failed", l[0].Line, "its line");
            T.Check(l[0].Bad, "bad");
        }

        static void Targets()
        {
            List<WatchGroup> l = WatchGroups.Build(V304Data.UserCase(), V304Data.Now);
            T.Eq(Phases.AccountSetup, WatchGroups.TargetOfPhase(l, Phases.AccountSetup), "a phase goes to its own group");
            T.Eq(null, WatchGroups.TargetOfPhase(l, "no:such"), "an unknown phase has none");
            Session s = V304Data.UserCase();
            Item w = V304Data.Add(s, "app:only", "Contoso Only Open", Kinds.Win32App, Phases.Restarts, State.Installing, 4, null);
            foreach (Item i in new List<Item>(s.Items)) if (i.PhaseKey == Phases.Restarts && i != w) { s.Items.Remove(i); }
            s.Rebuild();
            l = WatchGroups.Build(s, V304Data.Now);
            T.Eq(null, Find(l, Phases.Restarts), "a phase with only open items has no group of its own");
            T.Eq(WatchGroups.RunningKey, WatchGroups.TargetOfPhase(l, Phases.Restarts), "it goes to Still running");
        }

        static void HeaderLines()
        {
            List<WatchGroup> l = WatchGroups.Build(V304Data.UserCase(), V304Data.Now);
            T.Eq("2 items", l[0].Line, "Still running line");
            T.Eq("16 of 18 done \u00b7 2 still running", Find(l, Phases.AccountSetup).Line, "unfinished phase line");
            T.Check(Find(l, Phases.DevicePreparation).Line.StartsWith("\u2713 2 of 2 \u00b7 ", StringComparison.Ordinal), "finished phase line: " + Find(l, Phases.DevicePreparation).Line);
            T.Eq(16, Find(l, Phases.AccountSetup).Items.Count, "the phase group lists only its finished items");
            T.Eq(16, Find(l, Phases.AccountSetup).Done, "done");
            T.Eq(18, Find(l, Phases.AccountSetup).Total, "total");
            T.Eq("Account setup", Find(l, Phases.AccountSetup).Name, "name");
        }

        static void FailedPhaseLine()
        {
            Session s = V304Data.FailedOnly();
            V304Data.Add(s, "app:x", "Contoso Extra", Kinds.Win32App, Phases.IntuneApps, State.Succeeded, 10, 5);
            s.Rebuild();
            List<WatchGroup> l = WatchGroups.Build(s, V304Data.Now);
            WatchGroup g = Find(l, Phases.IntuneApps);
            T.Eq("3 of 4 done \u00b7 1 failed", g.Line, "a phase with a failure");
            T.Check(g.Bad && !g.Finished, "bad, not finished");
            T.Check(WatchGroups.OpenByDefault(g), "open by default");
        }

        static void DoneSession()
        {
            List<WatchGroup> l = WatchGroups.Build(V304Data.Done(), V304Data.Now);
            T.Eq(4, l.Count, "nothing running: only the phases");
            foreach (WatchGroup g in l) T.Check(g.Finished && !WatchGroups.OpenByDefault(g), g.Name + " is folded");
        }

        static void Empty()
        {
            T.Eq(0, WatchGroups.Build(null, V304Data.Now).Count, "no session, no groups");
            T.Eq(0, WatchGroups.Build(new Session(), V304Data.Now).Count, "no items, no groups");
        }

        static void GroupOfItem()
        {
            List<WatchGroup> l = WatchGroups.Build(V304Data.UserCase(), V304Data.Now);
            T.Eq(WatchGroups.RunningKey, WatchGroups.GroupOf(l, "app:portal"), "an open item is in Still running");
            T.Eq(Phases.DevicePreparation, WatchGroups.GroupOf(l, "prep0"), "a finished item is in its phase");
            T.Eq(null, WatchGroups.GroupOf(l, "nothing"), "unknown");
            T.Eq(null, WatchGroups.GroupOf(null, "prep0"), "no groups");
        }
    }
}
