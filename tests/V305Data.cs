namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;

    // Made-up sessions for the 3.0.5 tests. Names are Contoso and Fabrikam; IDs are invented.
    public static class V305Data
    {
        public static readonly DateTime Now = new DateTime(2026, 12, 17, 13, 12, 0, DateTimeKind.Utc);
        public const string Sid = "S-1-12-1-1";
        public const string DeviceSid = "S-0-0-00-0000000000-0000000000-000000000";
        public const string Portal = "Contoso Company Portal";
        public const string AgentMsiCode = "5b0d1c2e-7a41-4c6f-9a0e-2f6d3c8b1a01";
        public const string LabelPrinterCode = "9c1e4a77-3d52-4b0a-8f16-6a2b7d9e0c02";
        public const string WhiteboardPfn = "contoso.whiteboard_8wekyb3d8bbwe";
        public const string NotesId = "a1000000-0000-4000-8000-000000000001";
        public const string ZipId = "a1000000-0000-4000-8000-000000000002";
        public const string FtpId = "a1000000-0000-4000-8000-000000000003";
        public const string ShotId = "a1000000-0000-4000-8000-000000000004";
        public const string IntranetId = "a1000000-0000-4000-8000-000000000005";
        public const string TrainingId = "a1000000-0000-4000-8000-000000000006";

        static Session Empty(string computer)
        {
            Session s = new Session();
            s.Computer = computer;
            s.SinceUtc = Now.AddMinutes(-80);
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

        static void Many(Session s, string prefix, string phase, int count, int startMin, int endMin)
        {
            for (int n = 0; n < count; n++)
                Add(s, prefix + n, "Contoso " + prefix + " " + (n + 1), Kinds.Policy, phase, State.Succeeded, startMin, endMin);
        }

        public static AssignedApp Ime(string id, string name, string target, string intent, int seenMinutesAgo)
        {
            return new AssignedApp
            {
                Id = id, Name = name, Kind = Kinds.Win32App, Target = target, Intent = intent,
                Source = AssignedSources.Ime, SeenUtc = Now.AddMinutes(-seenMinutesAgo)
            };
        }

        public static AssignedApp Mdm(string id, string name, string kind, string context, string status, int seenMinutesAgo)
        {
            return new AssignedApp
            {
                Id = id, Name = name, Kind = kind, Context = context, Status = status,
                Source = AssignedSources.Mdm, SeenUtc = Now.AddMinutes(-seenMinutesAgo)
            };
        }

        static Item Win32(Session s, string id, string name, string phase, string target, State state, int startMin, int? endMin)
        {
            Item i = Add(s, IntuneKeys.App(id), name, Kinds.Win32App, phase, state, startMin, endMin);
            i.Set("ID", id);
            i.Set(AppGroups.TargetKey, target);
            i.Set(AppGroups.AssignmentKey, AppGroups.Required);
            return i;
        }

        // The screenshot of the plan, finished: real apps tracked by the Account setup ESP, the IME agent MSI in Device setup.
        public static Session UserCase()
        {
            Session s = Empty("PC-CASE-01");
            foreach (string k in new string[] { Phases.DevicePreparation, Phases.DeviceSetup, Phases.AccountSetup, Phases.IntuneApps, Phases.Scripts, Phases.Restarts, Phases.Policies }) AddPhase(s, k);
            Many(s, "prep", Phases.DevicePreparation, 3, 75, 70);
            Many(s, "dev", Phases.DeviceSetup, 8, 68, 42);
            Item agent = Add(s, "msi:" + AgentMsiCode, "Microsoft Intune Management Extension", Kinds.MsiApp, Phases.DeviceSetup, State.Succeeded, 60, 45);
            agent.Set(AppGroups.TargetKey, AppGroups.Device);
            Add(s, "esp:step:device:" + DeviceSid + ":apps", "Apps", Kinds.Esp, Phases.DeviceSetup, State.Succeeded, 50, 42);
            Many(s, "acct", Phases.AccountSetup, 12, 40, 30);
            Add(s, "esp:step:user:" + Sid + ":apps", "Apps", Kinds.Esp, Phases.AccountSetup, State.Succeeded, 38, 30);
            Add(s, "app:portal", Portal, Kinds.Win32App, Phases.AccountSetup, State.Succeeded, 36, 31);
            Win32(s, NotesId, "Contoso Notes", Phases.AccountSetup, AppGroups.Device, State.Succeeded, 37, 32);
            Win32(s, ZipId, "Fabrikam Zip", Phases.AccountSetup, AppGroups.Device, State.Succeeded, 36, 32);
            Win32(s, FtpId, "Contoso FTP", Phases.AccountSetup, AppGroups.User, State.Succeeded, 35, 31);
            Win32(s, ShotId, "Fabrikam Screenshot", Phases.AccountSetup, AppGroups.User, State.Succeeded, 35, 31);
            Item training = Win32(s, TrainingId, "Contoso Training", Phases.IntuneApps, AppGroups.User, State.Unknown, 20, null);
            training.Set(AppGroups.AssignmentKey, AppGroups.Available);
            Item printer = Add(s, "msi:" + LabelPrinterCode, "Contoso Label Printer", Kinds.MsiApp, Phases.DeviceSetup, State.Succeeded, 55, 46);
            printer.Set(AppGroups.TargetKey, AppGroups.Device);
            printer.Set("Context", "Device");
            Item board = Add(s, "store:" + WhiteboardPfn, "Contoso Whiteboard", Kinds.StoreApp, Phases.IntuneApps, State.Succeeded, 10, 8);
            board.Set(AppGroups.TargetKey, AppGroups.User);
            board.Set("Context", "User");
            Many(s, "script", Phases.Scripts, 3, 50, 45);
            Many(s, "restart", Phases.Restarts, 1, 44, 43);
            Many(s, "policy", Phases.Policies, 27, 70, 30);
            s.Upsert(Ime(NotesId, "Contoso Notes", AppGroups.Device, AppGroups.Required, 72));
            s.Upsert(Ime(ZipId, "Fabrikam Zip", AppGroups.Device, AppGroups.Required, 72));
            s.Upsert(Ime(FtpId, "Contoso FTP", AppGroups.User, AppGroups.Required, 72));
            s.Upsert(Ime(ShotId, "Fabrikam Screenshot", AppGroups.User, AppGroups.Required, 72));
            s.Upsert(Ime(IntranetId, "Contoso Intranet Shortcut", AppGroups.Device, AppGroups.Required, 72));
            s.Upsert(Ime(TrainingId, "Contoso Training", AppGroups.User, AppGroups.Available, 72));
            s.Upsert(Mdm(LabelPrinterCode, "Contoso Label Printer", Kinds.MsiApp, "Device", "70", 46));
            s.Upsert(Mdm(WhiteboardPfn, "Contoso Whiteboard", Kinds.StoreApp, "User", "3", 8));
            s.Rebuild();
            return s;
        }

        // The same device while Account setup still runs: one user app installs, the Intranet shortcut has not shown.
        public static Session Running()
        {
            Session s = UserCase();
            foreach (Item i in s.Items)
            {
                if (i.Key == IntuneKeys.App(FtpId)) { i.State = State.Installing; i.EndUtc = null; i.LastUtc = Now.AddSeconds(-20); i.StateUtc = i.LastUtc; i.Percent = 40; }
                if (i.Key == "esp:step:user:" + Sid + ":apps") { i.State = State.Installing; i.EndUtc = null; i.LastUtc = Now.AddSeconds(-20); i.StateUtc = i.LastUtc; }
            }
            s.Rebuild();
            return s;
        }

        // 3.0.3 agent data: no Assigned list.
        public static Session OldAgent()
        {
            Session s = UserCase();
            s.Assigned.Clear();
            return s;
        }

        // An Intune-only device with no ESP: two apps.
        public static Session NoEsp()
        {
            Session s = Empty("PC-NOESP-01");
            AddPhase(s, Phases.IntuneApps);
            Win32(s, NotesId, "Contoso Notes", Phases.IntuneApps, AppGroups.Device, State.Succeeded, 30, 20);
            Win32(s, ZipId, "Fabrikam Zip", Phases.IntuneApps, AppGroups.User, State.Succeeded, 25, 15);
            s.Upsert(Ime(NotesId, "Contoso Notes", AppGroups.Device, AppGroups.Required, 35));
            s.Upsert(Ime(ZipId, "Fabrikam Zip", AppGroups.User, AppGroups.Required, 35));
            s.Rebuild();
            return s;
        }

        // Earlier deployments knew "Update OS" (seen in 4 of 5).
        public static ExpectedSet History()
        {
            ExpectedSet h = new ExpectedSet();
            h.Source = ExpectedSources.History;
            h.Runs = 5;
            h.ReadUtc = Now;
            ExpectedApp a = new ExpectedApp();
            a.Name = "Update OS";
            a.Kind = Kinds.Win32App;
            a.Seen = 4;
            a.Of = 5;
            h.Apps.Add(a);
            return h;
        }

        // Graph answered 429: there is no Graph set.
        public const bool GraphFailed = true;

        public static string Json(Session s) { return s.ToJson(); }

        // The JSON with one unknown member added at the top level, as a newer app version might write.
        public static string WithUnknownMember(string json)
        {
            int k = json.IndexOf('{');
            return json.Substring(0, k + 1) + "\"FutureMember\":{\"a\":[1,2,3]}," + json.Substring(k + 1);
        }
    }
}
