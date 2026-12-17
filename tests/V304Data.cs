namespace TrackVice.Tests
{
    using System;

    // Made-up sessions for the 3.0.4 tests. Names are Contoso; IDs are invented.
    public static class V304Data
    {
        public static readonly DateTime Now = new DateTime(2026, 12, 17, 9, 0, 0, DateTimeKind.Utc);
        public const string Sid = "S-1-5-21-1";
        public const string Portal = "Contoso Company Portal";

        static Session Empty(string computer)
        {
            Session s = new Session();
            s.Computer = computer;
            s.SinceUtc = Now.AddMinutes(-40);
            return s;
        }

        static void AddPhase(Session s, string key)
        {
            Phase p = new Phase();
            p.Key = key;
            p.Name = Phases.Name(key);
            p.Order = Phases.Order(key);
            s.Phases.Add(p);
        }

        // Adds an item to a phase. Minutes before Now: the start, and the end (null for an item that has not ended).
        public static Item Add(Session s, string key, string name, string kind, string phase, State state, int startMin, int? endMin)
        {
            Item i = new Item();
            i.Key = key;
            i.Name = name;
            i.Kind = kind;
            i.PhaseKey = phase;
            i.State = state;
            i.StartUtc = Now.AddMinutes(-startMin);
            i.FirstUtc = i.StartUtc.Value;
            if (endMin.HasValue) { i.EndUtc = Now.AddMinutes(-endMin.Value); i.LastUtc = i.EndUtc.Value; }
            else i.LastUtc = Now.AddSeconds(-20);
            i.StateUtc = i.LastUtc;
            i.Order = s.Items.Count + 1;
            s.Items.Add(i);
            s.Index(i);
            return i;
        }

        static void Many(Session s, string prefix, string phase, int count, State state)
        {
            for (int n = 0; n < count; n++)
                Add(s, prefix + n, "Contoso " + prefix + " " + (n + 1), Kinds.Win32App, phase, state, 30, 5);
        }

        // The case of the plan: Account setup still runs (16 of 18), the ESP step "Apps" and the Company Portal are open.
        public static Session UserCase()
        {
            Session s = Empty("PC-CASE-01");
            foreach (string k in new string[] { Phases.DevicePreparation, Phases.DeviceSetup, Phases.AccountSetup, Phases.IntuneApps, Phases.Scripts, Phases.Restarts, Phases.Policies }) AddPhase(s, k);
            Many(s, "prep", Phases.DevicePreparation, 2, State.Succeeded);
            Many(s, "dev", Phases.DeviceSetup, 10, State.Succeeded);
            Many(s, "acct", Phases.AccountSetup, 16, State.Succeeded);
            Add(s, "esp:step:user:" + Sid + ":apps", "Apps", Kinds.Esp, Phases.AccountSetup, State.Installing, 20, null);
            Add(s, "app:portal", Portal, Kinds.Win32App, Phases.AccountSetup, State.Installing, 10, null);
            Many(s, "apps", Phases.IntuneApps, 1, State.Succeeded);
            Many(s, "script", Phases.Scripts, 3, State.Succeeded);
            Many(s, "restart", Phases.Restarts, 3, State.Succeeded);
            Many(s, "policy", Phases.Policies, 27, State.Succeeded);
            s.Rebuild();
            return s;
        }

        // Everything finished.
        public static Session Done()
        {
            Session s = Empty("PC-DONE-01");
            foreach (string k in new string[] { Phases.DevicePreparation, Phases.DeviceSetup, Phases.AccountSetup, Phases.IntuneApps }) AddPhase(s, k);
            Many(s, "prep", Phases.DevicePreparation, 2, State.Succeeded);
            Many(s, "dev", Phases.DeviceSetup, 4, State.Succeeded);
            Many(s, "acct", Phases.AccountSetup, 5, State.Succeeded);
            Many(s, "apps", Phases.IntuneApps, 3, State.Succeeded);
            s.Rebuild();
            return s;
        }

        // One failed item and nothing else open.
        public static Session FailedOnly()
        {
            Session s = Empty("PC-FAIL-01");
            foreach (string k in new string[] { Phases.DeviceSetup, Phases.IntuneApps }) AddPhase(s, k);
            Many(s, "dev", Phases.DeviceSetup, 4, State.Succeeded);
            Many(s, "apps", Phases.IntuneApps, 2, State.Succeeded);
            Item f = Add(s, "app:vpn", "Fabrikam VPN Client", Kinds.Win32App, Phases.IntuneApps, State.Failed, 15, 3);
            f.ExitCode = 1603;
            s.Rebuild();
            return s;
        }
    }
}
