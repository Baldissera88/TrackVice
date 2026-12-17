namespace TrackVice.Tests
{
    using System;

    // 3.0.4: the head names the running phase, not the first running item.
    public static class V304HeadTests
    {
        public static void Run()
        {
            Case();
            StepOnly();
            More();
            Longname();
            Unchanged();
            Current();
            Failing();
        }

        static void Case()
        {
            Session s = V304Data.UserCase();
            State o = WatchHead.Overall(s, false);
            T.Eq(State.Installing, o, "head: the case is running");
            string t = WatchHead.Title(s, o);
            T.Eq("Account setup \u00b7 16 of 18 \u00b7 waiting for: Contoso Company Portal", t, "head: title names the phase");
            T.Check(!t.StartsWith("Apps", StringComparison.Ordinal), "head: never 'Apps'");
            T.Eq(t, WatchSummary.HeadTitle(s, o), "head: Title and HeadTitle agree");
        }

        static void StepOnly()
        {
            Session s = V304Data.UserCase();
            s.Index(s.Items[0]);
            foreach (Item i in s.Items) if (i.Key == "app:portal") i.State = State.Succeeded;
            s.Rebuild();
            string t = WatchHead.Title(s, State.Installing);
            // 3.0.5: the ESP step is called "Apps (ESP)", so it is not mixed up with the Apps phase and the apps themselves.
            T.Eq("Account setup \u00b7 17 of 18 \u00b7 waiting for: Apps (ESP)", t, "head: the ESP step is named when nothing else is open");
        }

        static void More()
        {
            Session s = V304Data.UserCase();
            V304Data.Add(s, "app:b", "Contoso B", Kinds.Win32App, Phases.AccountSetup, State.Installing, 5, null);
            V304Data.Add(s, "app:c", "Contoso C", Kinds.Win32App, Phases.AccountSetup, State.Pending, 5, null);
            V304Data.Add(s, "app:d", "Contoso D", Kinds.Win32App, Phases.AccountSetup, State.Pending, 5, null);
            s.Rebuild();
            string t = WatchHead.Title(s, State.Installing);
            T.Check(t.EndsWith("waiting for: Contoso Company Portal, Contoso B and 2 more", StringComparison.Ordinal), "head: two names and 'and N more' (" + t + ")");
        }

        static void Longname()
        {
            Session s = V304Data.UserCase();
            foreach (Item i in s.Items) if (i.Key == "app:portal") i.Name = "Contoso " + new string('x', 80);
            s.Rebuild();
            string w = WatchSummary.WaitingFor(s, WatchSummary.CurrentPhase(s), 2);
            T.Check(w.Length <= 40, "head: a name is cut to 40 characters (" + w.Length + ")");
            T.Check(w.EndsWith("\u2026", StringComparison.Ordinal), "head: a cut name ends with an ellipsis");
        }

        static void Unchanged()
        {
            Session f = V304Data.FailedOnly();
            T.Eq("Fabrikam VPN Client failed", WatchHead.Title(f, State.Failed), "head: failed title unchanged");
            Session d = V304Data.Done();
            T.Eq("Deployment finished", WatchHead.Title(d, State.Succeeded), "head: done title unchanged");
            T.Eq("Waiting for the next item", WatchHead.Title(V304Data.Done(), State.Pending), "head: pending title unchanged");
        }

        static void Failing()
        {
            Session s = V304Data.UserCase();
            foreach (Item i in s.Items) if (i.Key == "app:portal") { i.Name = "Contoso Timesheet"; i.State = State.Failed; }
            V304Data.Add(s, "app:acro", "Adobe Acrobat Reader", Kinds.Win32App, Phases.AccountSetup, State.Installing, 5, null);
            s.Rebuild();
            string t = WatchHead.Title(s, State.Installing);
            T.Check(t.EndsWith("1 failed: Contoso Timesheet \u00b7 waiting for: Adobe Acrobat Reader", StringComparison.Ordinal), "head: failed named, not in waiting (" + t + ")");
            V304Data.Add(s, "app:f2", "Contoso F2", Kinds.Win32App, Phases.AccountSetup, State.Failed, 5, null);
            V304Data.Add(s, "app:f3", "Contoso F3", Kinds.Win32App, Phases.AccountSetup, State.Failed, 5, null);
            s.Rebuild();
            t = WatchHead.Title(s, State.Installing);
            T.Check(t.Contains("3 failed: ") && t.Contains(" and 1 more \u00b7 waiting for: Adobe Acrobat Reader"), "head: failed capped at two (" + t + ")");
        }

        static void Current()
        {
            Session s = V304Data.UserCase();
            Phase p = WatchSummary.CurrentPhase(s);
            T.Check(p != null && p.Key == Phases.AccountSetup, "head: the current phase is Account setup");
            T.Eq(2, WatchSummary.OpenItems(s, p).Count, "head: two open items");
            T.Check(WatchSummary.CurrentPhase(V304Data.Done()) == null, "head: no current phase when all done");
            T.Check(WatchSummary.CurrentPhase(null) == null, "head: no current phase without a session");
        }
    }
}
