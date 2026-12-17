namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;

    // 3.0.2, package A: the placeholders of expected apps say what is true and never hold a deployment open.
    public static class V302ExpectedTests
    {
        static readonly DateTime Now = new DateTime(2026, 12, 16, 9, 0, 0, DateTimeKind.Utc);
        const string A1 = "11111111-aaaa-4aaa-8aaa-000000000001", A2 = "11111111-aaaa-4aaa-8aaa-000000000002";

        public static void Run()
        {
            KnownKindIsNamed();
            UnknownKindIsNotWin32();
            StillRunningIsNotDone();
            ExplainWords();
            WeightZero();
            HistoryOffice();
            PlaceholderFinding();
            PlaceholderOnly();
            WaitsForUser();
        }

        static Session Device(int items)
        {
            Session s = new Session();
            s.Computer = "PC1";
            foreach (string k in new string[] { Phases.DeviceSetup, Phases.IntuneApps })
            {
                Phase p = new Phase();
                p.Key = k;
                p.Name = Phases.Name(k);
                p.Order = Phases.Order(k);
                s.Phases.Add(p);
            }
            for (int n = 0; n < items; n++)
            {
                Item i = new Item();
                i.Key = "app" + n;
                i.Name = "App " + n;
                i.Kind = Kinds.Win32App;
                i.PhaseKey = n == 0 ? Phases.DeviceSetup : n == 1 ? Phases.AccountSetup : Phases.IntuneApps;
                i.State = State.Succeeded;
                i.StartUtc = Now.AddMinutes(-30);
                i.FirstUtc = Now.AddMinutes(-30);
                i.EndUtc = Now.AddMinutes(-2);
                i.LastUtc = Now.AddMinutes(-2);
                i.Order = n + 1;
                s.Items.Add(i);
                s.Index(i);
                            }
            s.Rebuild();
            return s;
        }

        static ExpectedSet Set(string kind)
        {
            ExpectedSet set = new ExpectedSet();
            set.Source = ExpectedSources.Intune;
            set.Apps.Add(new ExpectedApp { Id = A1, Name = "Contoso Portal", Kind = kind });
            return set;
        }

        static Item Placeholder(Session s)
        {
            foreach (Item i in s.Items) if (i.Expected) return i;
            return null;
        }

        static void KnownKindIsNamed()
        {
            Session s = Device(3);
            ExpectedApps.Merge(s, Set(Kinds.MsiApp), Now, true);
            Item p = Placeholder(s);
            T.Eq(Kinds.MsiApp, p.Kind, "Known: the kind from Intune");
            T.Eq("MSI app", ExpectedApps.KindText(p), "Known: the type is named");
            T.Check(WatchHead.Row(p, Now).Sub.StartsWith("MSI app", StringComparison.Ordinal), "Known: row sub: " + WatchHead.Row(p, Now).Sub);
            T.Check(p.Get(ExpectedApps.KindUnknownKey) == null, "Known: no unknown mark");
        }

        static void UnknownKindIsNotWin32()
        {
            Session s = Device(3);
            ExpectedApps.Merge(s, Set(null), Now, true);
            Item p = Placeholder(s);
            T.Eq("App from Intune", ExpectedApps.KindText(p), "Unknown: App from Intune");
            T.Eq("App from Intune", WatchHead.Row(p, Now).Sub.Split(new string[] { " · " }, StringSplitOptions.None)[0], "Unknown: row sub");
            T.Check(WatchHead.Of(s, p, Now).Where.StartsWith("App from Intune", StringComparison.Ordinal), "Unknown: side card: " + WatchHead.Of(s, p, Now).Where);
            T.Check(!WatchHead.Of(s, p, Now).Where.Contains("Win32"), "Unknown: side card does not say Win32");
            T.Eq(Kinds.Win32App, ExpectedApps.KindText(s.Find("app0")), "A real Win32 item still says Win32 app");
        }

        static void StillRunningIsNotDone()
        {
            Session s = Device(3);
            ExpectedApps.Merge(s, Set(null), Now, true);
            s.Find("app1").State = State.Installing;
            T.Eq(State.Installing, WatchHead.Overall(s, false), "Running: a running item keeps the head running");
            T.Check(OverallProgress.Percent(s, Now, null) < 100, "Running: not 100 %");
            string line = WatchHead.Line(s, WatchHead.Overall(s, false));
            T.Check(!line.Contains("expected app"), "Running: no note while it runs: " + line);
        }

        static void ExplainWords()
        {
            Session s = Device(3);
            // 3.0.5: a deployment whose items are all done is finished at once, and the placeholder is then "Not seen". These words are
            // the ones of an app that is not on the device yet while the deployment still runs: one item runs.
            s.Find("app2").State = State.Installing;
            ExpectedApps.Merge(s, Set(null), Now, true);
            WatchHead.Explain e = WatchHead.Of(s, Placeholder(s), Now);
            T.Check(e.What.Contains("not shown it yet") && !e.What.Contains("Waiting"), "Explain: " + e.What);
            T.Eq("Not on the device yet", WatchHead.Chip(Placeholder(s)), "Explain: chip");
        }

        static void WeightZero()
        {
            Session s = Device(3);
            double without = OverallProgress.Fraction(s, Now, null);
            ExpectedSet set = Set(Kinds.Office);
            set.Apps[0].Name = "Microsoft 365 Apps for Windows 10";
            ExpectedApps.Merge(s, set, Now, true);
            T.Eq(without, OverallProgress.Fraction(s, Now, null), "Weight: an Office placeholder has no weight");
            T.Eq(1.0, OverallProgress.Fraction(s, Now, null), "Weight: everything real is done");
            T.Eq(0.0, OverallProgress.Fraction(new Session(), Now, null), "Weight: an empty session is 0");
        }

        static void HistoryOffice()
        {
            Session s = Device(3);
            Item o = new Item();
            o.Key = "office:" + A2;
            o.Name = "Microsoft 365 Apps for enterprise";
            o.Kind = Kinds.Office;
            o.PhaseKey = Phases.DeviceSetup;
            o.State = State.Succeeded;
            o.LastUtc = Now.AddMinutes(-2);
            o.EndUtc = Now.AddMinutes(-2);
            o.StartUtc = Now.AddMinutes(-40);
            o.FirstUtc = o.StartUtc.Value;
            s.Items.Add(o);
            s.Index(o);
            Phase dp = s.FindPhase(Phases.DeviceSetup);
            if (dp != null) dp.Items.Add(o);
            ExpectedSet hist = new ExpectedSet();
            hist.Source = ExpectedSources.History;
            hist.Runs = 5;
            hist.Apps.Add(new ExpectedApp { Name = "Microsoft 365 Apps for Windows 10", Kind = Kinds.Office, Seen = 5, Of = 5 });
            T.Eq(0, ExpectedApps.Merge(s, hist, Now, true), "History: the Office placeholder is not added next to the Office item");
            T.Eq("Microsoft 365 Apps for Windows 10", ExpectedApps.TitleOf(o), "History: titled by the history name");
        }

        static void PlaceholderFinding()
        {
            Session s = Device(3);
            ExpectedSet set = Set(Kinds.Win32App);
            T.Eq(1, ExpectedApps.Merge(s, set, Now, true), "Finding: waiting before it is done");
            // 3.0.5: the placeholder is not given up: it stays as "Not seen" (own group), and the finding is the note as before.
            T.Eq(1, ExpectedApps.Merge(s, set, Now.AddHours(1), true), "Finding: after it is done the placeholder stays as not seen");
            T.Check(s.ExpectedText.Contains("1 not seen on the device"), "Finding: the session text says so: " + s.ExpectedText);
            T.Eq(1, s.Findings.Count, "Finding: one finding");
            T.Eq("Not seen on the device: Contoso Portal", s.Findings[0].Title, "Finding: title");
            T.Check(!s.Findings[0].Message.Contains("Not installed"), "Finding: message has no old wording");
        }

        // The device is done and the user has not signed in: the apps of the user are still to come, so the head waits.
        static void WaitsForUser()
        {
            Session s = Device(4);
            s.Find("app1").PhaseKey = Phases.IntuneApps;
            s.Rebuild();
            ExpectedApps.Merge(s, Set(null), Now, true);
            T.Check(ExpectedApps.HoldsOpen(s), "WaitsForUser: the placeholder holds while the user has not signed in");
            T.Eq(State.Pending, WatchHead.Overall(s, false), "WaitsForUser: the head waits");
            T.Check(OverallProgress.Percent(s, Now, null) < 100, "WaitsForUser: the figure does not jump to 100");
            // An hour of nothing: Merge gives the apps up and the finding is the note.
            // 3.0.5: given up means "not seen": the placeholder stays, but nothing holds the deployment any more.
            T.Eq(1, ExpectedApps.Merge(s, Set(null), Now.AddHours(2), true), "WaitsForUser: given up after an hour");
            T.Check(!ExpectedApps.HoldsOpen(s), "WaitsForUser: nothing holds it any more");
        }

        static void PlaceholderOnly()
        {
            // A saved session of a finished deployment: nothing watches, only the placeholder is open.
            Session s = Device(4);
            ExpectedApps.Merge(s, Set(null), Now, false);
            T.Eq(1, ExpectedApps.Merge(s, Set(null), Now, false), "Only: a saved session is done at once (3.0.5: the placeholder is not seen)");
            T.Eq(State.Succeeded, WatchHead.Overall(s, false), "Only: the head is done");
            T.Eq(State.Unknown, WatchHead.Overall(new Session(), false), "Only: nothing seen is still unknown");
        }
    }
}