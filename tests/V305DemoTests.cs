namespace TrackVice.Tests
{
    using System;

    // The demo scenarios show the apps by target (3.0.5). The checks that need the viewer model (Package A) or the IME parser
    // (Package C) run only once those are in; before that they say so.
    public static class V305DemoTests
    {
        static Engine Play(string name, double minutes)
        {
            Engine e = Engine.ForDemo(name);
            e.Apply(e.DemoTo(minutes * 60));
            e.SetExpected(ExpectedChoice.Pick(DeviceApps.Set(e.S), e.Player.Scenario.Expected, null, true, false));
            return e;
        }

        static Item Find(Session s, string name)
        {
            foreach (Item i in s.Items) if (i.DisplayName == name) return i;
            return null;
        }

        public static void Run()
        {
            Autopilot();
            OfficeUnchanged();
            AppsDemo();
        }

        static void Autopilot()
        {
            Engine e = Play("autopilot", 120);
            Session s = e.S;
            Item printer = Find(s, "Contoso Label Printer");
            T.Check(printer != null && printer.PhaseKey == Phases.DeviceSetup && printer.Kind == Kinds.MsiApp, "demo: the MSI label printer is a device app in Device setup");
            T.Eq(AppGroups.Device, printer == null ? null : AppGroups.Target(printer), "demo: the label printer is assigned to the device");
            T.Eq(State.Succeeded, printer == null ? State.Unknown : printer.State, "demo: the label printer installed");
            Item board = Find(s, "Contoso Whiteboard");
            T.Check(board != null && board.Kind == Kinds.StoreApp, "demo: the Store app is there");
            T.Eq(AppGroups.User, board == null ? null : AppGroups.Target(board), "demo: the whiteboard is assigned to the user");
            T.Eq(State.Succeeded, board == null ? State.Unknown : board.State, "demo: the whiteboard installed");

            bool pr = false, wb = false;
            foreach (AssignedApp a in s.Assigned)
            {
                if (a.Source != AssignedSources.Mdm) continue;
                if (a.Kind == Kinds.MsiApp && a.Context == "Device" && a.Name == "Contoso Label Printer") pr = true;
                if (a.Kind == Kinds.StoreApp && a.Context == "User" && a.Name == "Contoso Whiteboard") wb = true;
            }
            T.Check(pr && wb, "demo: the MDM apps are assigned records (device and user context)");
            T.Check(Find(s, "Contoso Intranet Shortcut") == null || Find(s, "Contoso Intranet Shortcut").Expected, "demo: the Intranet shortcut never arrives");
            T.Check(Find(s, "Contoso Remote Support") != null && AppGroups.Target(Find(s, "Contoso Remote Support")) == AppGroups.Device, "demo: Remote Support is a device app");
            ExpectedSet ex = e.Player.Scenario.Expected;
            bool intranet = false;
            foreach (ExpectedApp a in ex.Apps) if (a.Name == "Contoso Intranet Shortcut") intranet = true;
            T.Check(intranet, "demo: the Graph set names the Intranet shortcut (before the device has its list)");
        }

        // The plain office demo stays clean: nothing extra, nothing missing.
        static void OfficeUnchanged()
        {
            Engine e = Play("office", 40);
            T.Check(Find(e.S, "Contoso Intranet Shortcut") == null && Find(e.S, "Contoso Remote Support") == null && Find(e.S, "Contoso Label Printer") == null, "demo office: unchanged, none of the 3.0.5 apps");
        }

        static void AppsDemo()
        {
            Engine e = Play("apps", 40);
            Session s = e.S;
            T.Check(Find(s, "Contoso Label Printer") != null && Find(s, "Contoso Label Printer").PhaseKey == Phases.DeviceSetup, "demo apps: the label printer sits in Device setup");
            Item support = Find(s, "Contoso Remote Support");
            T.Check(support != null && support.State == State.Succeeded, "demo apps: Remote Support installs after the ESP");
            Item teams = Find(s, "Microsoft Teams");
            T.Check(teams != null && AppGroups.Target(teams) == AppGroups.User, "demo apps: Teams is a user app");
            T.Check(Find(s, "Contoso Intranet Shortcut") == null || Find(s, "Contoso Intranet Shortcut").Expected, "demo apps: the Intranet shortcut never arrives");

            if (!DeviceApps.Known(s))
            {
                Console.WriteLine("V305Demo: layout checks skipped (need Package A and the IME parser of Package C)");
                return;
            }
            DateTime now = e.Now;
            AppLayout l = AppPlace.Of(s, now);
            T.Eq(1, l.NotSeen.Count, "demo apps: one required app is not on the device");
            T.Check(l.NotSeen.Count == 1 && l.NotSeen[0].DisplayName == "Contoso Intranet Shortcut", "demo apps: it is the Intranet shortcut");
            T.Eq(1, l.Available.Count, "demo apps: one app is Available");
            T.Check(l.AfterSetup.Contains(support), "demo apps: Remote Support is tagged after setup");
            T.Check(l.PhaseOf.ContainsKey(support) && l.PhaseOf[support] == Phases.DeviceSetup, "demo apps: Remote Support stays in Device setup");
            T.Check(l.PhaseOf.ContainsKey(teams) && l.PhaseOf[teams] == Phases.AccountSetup, "demo apps: Teams is in Account setup");
            T.Eq(State.Succeeded, WatchHead.Overall(s, false), "demo apps: the deployment is finished");
        }
    }
}
