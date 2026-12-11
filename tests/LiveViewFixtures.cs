namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.IO.Compression;
    using System.Text;

    // Made-up sessions for the live view tests. Every one carries values that must never reach a live summary: a UPN,
    // a serial number, a tenant, IDs, a MAC and IP address, command lines, script output, event text and paths.
    public static class LiveViewFixtures
    {
        public static readonly DateTime Now = new DateTime(2026, 12, 10, 9, 14, 48, DateTimeKind.Utc);
        public const string Sid = "9b1f6a2c3d4e5f60718293a4b5c6d7e8";
        public const string Did = "3b34c9fa3546c0fb44a45f68139a516a";
        public const string Salt = "q83vEjRWeJCrze8SNFZ4kA";

        // Values that are never in a summary, for any setting.
        public static readonly string[] Secret =
        {
            "anna.hansen@contoso.com", "anna.hansen", "5CG1234XYZ", "7d1e2f3a-4b5c-4d6e-8f70-1a2b3c4d5e6f", "contoso.onmicrosoft.com",
            "e3b0c442-98fc-4c14-9afb-f4c8996fb924", "a1b2c3d4-0000-4000-8000-1234567890ab", "00-1A-2B-3C-4D-5E", "10.20.30.40", "CorpWiFi-5G",
            "msiexec.exe /i", "setup.exe /quiet", "SECRET-TOKEN-VALUE", "C:\\ProgramData\\Contoso", "C:\\Windows\\IMECache", "\\\\fs01\\share",
            "Script output line", "Event text from the log", "HKEY_LOCAL_MACHINE", "note on this PC", "https://contoso.example/hook"
        };

        public static Item Add(Session s, string key, string name, string kind, string phase, State st, DateTime start, DateTime? end)
        {
            Item i = new Item();
            i.Key = key;
            i.Name = name;
            i.Kind = kind;
            i.PhaseKey = phase;
            i.State = st;
            i.StartUtc = st == State.Pending ? (DateTime?)null : start;
            i.FirstUtc = start;
            i.EndUtc = end;
            i.LastUtc = end ?? start;
            i.StateUtc = end ?? start;
            i.Order = s.Items.Count;
            s.Items.Add(i);
            return i;
        }

        static void Phases(Session s, params string[] keys)
        {
            foreach (string k in keys)
            {
                Phase p = new Phase();
                p.Key = k;
                p.Name = TrackVice.Phases.Name(k);
                p.Order = TrackVice.Phases.Order(k);
                s.Phases.Add(p);
            }
        }

        // The sensitive values in every place a session can hold them.
        static void Dirty(Session s, Item any)
        {
            s.User = "CONTOSO\\anna.hansen";
            s.SetInfo(DeviceFacts.User, "anna.hansen@contoso.com");
            s.SetInfo(DeviceFacts.UserName, "Anna Hansen");
            s.SetInfo(DeviceFacts.Serial, "5CG1234XYZ");
            s.SetInfo("Tenant", "contoso.onmicrosoft.com");
            s.SetInfo("Tenant ID", "7d1e2f3a-4b5c-4d6e-8f70-1a2b3c4d5e6f");
            s.SetInfo(DeviceFacts.EntraId, "e3b0c442-98fc-4c14-9afb-f4c8996fb924");
            s.SetInfo(DeviceFacts.IntuneId, "a1b2c3d4-0000-4000-8000-1234567890ab");
            s.SetInfo(DeviceFacts.Network, "Wi-Fi CorpWiFi-5G, 10.20.30.40, 00-1A-2B-3C-4D-5E");
            s.Notes.Add("note on this PC");
            TEvent e = new TEvent();
            e.TimeUtc = Now.AddMinutes(-3);
            e.Text = "Event text from the log for anna.hansen@contoso.com";
            e.ItemKey = any.Key;
            e.Evidence = new Evidence(EvidenceKinds.LogLine, "C:\\ProgramData\\Contoso\\x.log", 3, "Script output line");
            s.Events.Add(e);
            Attempt a = new Attempt();
            a.Index = 1;
            a.StartUtc = Now.AddMinutes(-5);
            a.Command = "msiexec.exe /i \"C:\\Windows\\IMECache\\app.msi\" /qn TOKEN=SECRET-TOKEN-VALUE";
            any.Attempts.Add(a);
            any.Set("Install command", "setup.exe /quiet /log C:\\ProgramData\\Contoso\\setup.log");
            any.Set("Detection", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Contoso");
            any.Set("Script output", "Script output line");
        }

        // Autopilot, user-driven, running: 27 items, an app installing at 64 %.
        public static Session AutopilotRunning()
        {
            Session s = new Session();
            s.Computer = "CONTOSO-LT0417";
            s.OsVersion = "Windows 11 Enterprise 24H2 (26100.7171)";
            s.SinceUtc = Now.AddMinutes(-30);
            Phases(s, TrackVice.Phases.DevicePreparation, TrackVice.Phases.DeviceSetup, TrackVice.Phases.AccountSetup);
            s.SetInfo("Autopilot profile", "Contoso standard user-driven");
            DateTime t = Now.AddMinutes(-25);
            for (int i = 0; i < 4; i++) Add(s, "prep" + i, "Preparation step " + i, Kinds.Esp, TrackVice.Phases.DevicePreparation, State.Succeeded, t.AddMinutes(i), t.AddMinutes(i + 1));
            for (int i = 0; i < 12; i++) Add(s, "pol" + i, "Policy " + i, Kinds.Policy, TrackVice.Phases.DeviceSetup, State.Succeeded, t.AddMinutes(5), t.AddMinutes(6));
            Item teams = Add(s, "app-teams", "Microsoft Teams", Kinds.Win32App, TrackVice.Phases.DeviceSetup, State.Succeeded, t.AddMinutes(7), t.AddMinutes(14));
            teams.Set(AppGroups.TargetKey, AppGroups.Device);
            teams.Set(AppGroups.AssignmentKey, "Required");
            Item cur = Add(s, "{0f0e0d0c-aaaa-bbbb-cccc-0123456789ab}_1", "Contoso Timesheet", Kinds.Win32App, TrackVice.Phases.AccountSetup, State.Installing, Now.AddMinutes(-2), null);
            cur.Percent = 64;
            cur.Set(AppGroups.TargetKey, AppGroups.User);
            cur.Set(AppGroups.AssignmentKey, "Required");
            Item running2 = Add(s, "app-vpn", "Contoso VPN", Kinds.Win32App, TrackVice.Phases.AccountSetup, State.Downloading, Now.AddMinutes(-1), null);
            running2.LastUtc = Now.AddSeconds(-30);
            for (int i = 0; i < 7; i++) Add(s, "wait" + i, "Waiting app " + i, Kinds.Win32App, TrackVice.Phases.AccountSetup, State.Pending, Now.AddMinutes(-1), null);
            Dirty(s, cur);
            s.Rebuild();
            return s;
        }

        // Autopilot that failed with 1603, with a finding whose texts hold a path, a UPN and an IP address.
        public static Session AutopilotFailed()
        {
            Session s = AutopilotRunning();
            foreach (Item i in s.Items)
            {
                if (i.State == State.Installing || i.State == State.Downloading || i.State == State.Pending) { i.State = State.Skipped; i.EndUtc = Now.AddMinutes(-1); }
            }
            Item bad = s.Find("{0f0e0d0c-aaaa-bbbb-cccc-0123456789ab}_1");
            bad.State = State.Failed;
            bad.ExitCode = 1603;
            bad.EndUtc = Now.AddMinutes(-1);
            bad.LastUtc = Now.AddMinutes(-1);
            Finding f = new Finding();
            f.Kind = FindingKinds.Failed;
            f.Severity = 2;
            f.ItemKey = bad.Key;
            f.Title = "Contoso Timesheet failed with 1603 for anna.hansen@contoso.com";
            f.Message = "The installer wrote C:\\Windows\\IMECache\\app.log on 5CG1234XYZ from 10.20.30.40 with Event text from the log.";
            f.Hint = "Check the app's install command <script>alert(1)</script> & the detection rule.";
            f.TimeUtc = Now.AddMinutes(-1);
            s.Findings.Add(f);
            s.Rebuild();
            return s;
        }

        // A task sequence with two restarts, one of them now.
        public static Session TaskSequenceRestarting()
        {
            Session s = new Session();
            s.Computer = "MININT-4F2K9QA";
            s.SetInfo("Earlier names", "MININT-4F2K9QA");
            Phases(s, TrackVice.Phases.WinPE, TrackVice.Phases.TaskSequence, TrackVice.Phases.Restarts);
            s.SetInfo("Task sequence", "Windows 11 24H2 - Contoso Standard");
            DateTime t = Now.AddMinutes(-50);
            for (int i = 0; i < 6; i++) Add(s, "pe" + i, "WinPE step " + i, Kinds.Step, TrackVice.Phases.WinPE, State.Succeeded, t.AddMinutes(i * 2), t.AddMinutes(i * 2 + 2));
            Add(s, "r1", "Restart", Kinds.Restart, TrackVice.Phases.Restarts, State.Succeeded, t.AddMinutes(13), t.AddMinutes(15));
            for (int i = 0; i < 10; i++) Add(s, "ts" + i, "Install Application " + i, Kinds.Step, TrackVice.Phases.TaskSequence, i < 6 ? State.Succeeded : State.Pending, t.AddMinutes(16 + i * 2), i < 6 ? (DateTime?)t.AddMinutes(18 + i * 2) : null);
            Item r2 = Add(s, "r2", "Restart", Kinds.Restart, TrackVice.Phases.Restarts, State.Unknown, Now.AddMinutes(-1), null);
            r2.StartUtc = null;
            r2.Set("Requested by", "Task sequence");
            Dirty(s, s.Items[3]);
            s.Rebuild();
            return s;
        }

        // SCCM software updates: 120 of them, most done.
        public static Session SccmUpdates()
        {
            Session s = new Session();
            s.Computer = "CONTOSO-WS0112";
            Phases(s, TrackVice.Phases.SccmUpdates);
            DateTime t = Now.AddHours(-2);
            for (int i = 0; i < 120; i++)
                Add(s, "upd" + i, "2026-11 Cumulative Update KB50" + (1000 + i), Kinds.Update, TrackVice.Phases.SccmUpdates, i < 100 ? State.Succeeded : i < 102 ? State.Installing : State.Pending, t.AddMinutes(i), i < 100 ? (DateTime?)t.AddMinutes(i + 1) : null);
            Dirty(s, s.Items[0]);
            s.Rebuild();
            return s;
        }

        // 10,000 items over four phases: the caps must hold.
        public static Session Huge()
        {
            Session s = new Session();
            s.Computer = "CONTOSO-HUGE";
            Phases(s, TrackVice.Phases.DeviceSetup, TrackVice.Phases.AccountSetup, TrackVice.Phases.IntuneApps, TrackVice.Phases.Policies);
            string[] ph = { TrackVice.Phases.DeviceSetup, TrackVice.Phases.AccountSetup, TrackVice.Phases.IntuneApps, TrackVice.Phases.Policies };
            DateTime t = Now.AddHours(-3);
            for (int i = 0; i < 10000; i++)
            {
                State st = i % 97 == 0 ? State.Failed : i < 9000 ? State.Succeeded : i < 9005 ? State.Installing : State.Pending;
                string longName = "Item " + i + " " + new string('x', 200) + " <b>&amp;</b>";
                Add(s, "k" + i, longName, i % 2 == 0 ? Kinds.Policy : "Strange kind", ph[i % 4], st, t.AddSeconds(i), st == State.Succeeded || st == State.Failed ? (DateTime?)t.AddSeconds(i + 1) : null);
            }
            for (int i = 0; i < 80; i++)
            {
                Finding f = new Finding();
                f.Kind = FindingKinds.Failed;
                f.Severity = i % 3;
                f.Title = "Finding " + i + " " + new string('y', 400);
                f.Hint = new string('z', 500);
                f.TimeUtc = Now.AddMinutes(-i);
                s.Findings.Add(f);
            }
            s.Rebuild();
            return s;
        }

        // An Autopilot device that was off the network twice.
        public static Session Offline()
        {
            Session s = AutopilotRunning();
            NetOutage a = new NetOutage();
            a.FromUtc = Now.AddMinutes(-20);
            a.ToUtc = Now.AddMinutes(-18);
            NetOutage b = new NetOutage();
            b.FromUtc = Now.AddMinutes(-4);
            s.Outages = new List<NetOutage> { a, b };
            return s;
        }

        // The demo deployments of TrackVice, at fixed times, as a device would see them: 0 Autopilot running, 1 Autopilot
        // after an app failed, 2 a task sequence running, 3 a task sequence during a restart. All times are moved so
        // the session starts at a fixed time, so the summaries are the same on every run.
        public static Session Realistic(int which, out DateTime now)
        {
            // 0: Autopilot running, 1: Autopilot that failed, 2: task sequence running, 3: Autopilot while the PC restarts.
            string name = which == 2 ? "osd" : "autopilot";
            DemoScenario sc = Demo.Get(name);
            double at = which == 0 ? sc.Length * 0.35 : which == 1 ? sc.Length : which == 2 ? sc.Length * 0.3 : RestartAt(name, sc);
            DateTime anchor = new DateTime(2026, 12, 10, 8, 0, 0, DateTimeKind.Utc);
            // Played at fixed times, so that the first event is at 08:00 UTC and every time, and the restart names, stay the same.
            Engine probe = Engine.ForDemo(name, anchor);
            probe.Apply(probe.DemoTo(at));
            TimeSpan lead = (probe.S.FirstUtc ?? anchor) - anchor;
            Engine e = Engine.ForDemo(name, Whole(anchor - lead));
            e.Apply(e.DemoTo(at));
            Session s = e.S;
            now = Whole(e.Now);
            // The ESP time limit ran out: Windows stops the page and marks what still ran as failed.
            if (which == 1)
                foreach (Item i in s.Items)
                    if (States.IsActive(i.State))
                    {
                        i.StateName = State.Failed.ToString();
                        i.EndUtc = now;
                        i.StateUtc = now;
                        i.LastUtc = now;
                    }
            // Restart names carry the local time of the PC that runs the tests: in UTC here, like the times.
            foreach (Item i in s.Items)
                if (i.Name != null && System.Text.RegularExpressions.Regex.IsMatch(i.Name, "^Restart at [0-9]{2}:[0-9]{2}$") && i.StartUtc.HasValue)
                    i.Name = "Restart at " + i.StartUtc.Value.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture);
            s.Mode = Modes.Agent;
            return s;
        }

        static DateTime Whole(DateTime t)
        {
            return new DateTime(t.Ticks - t.Ticks % TimeSpan.TicksPerSecond, DateTimeKind.Utc);
        }

        static double RestartAt(string name, DemoScenario sc)
        {
            for (double x = 60; x < sc.Length; x += 5)
            {
                Engine e = Engine.ForDemo(name, new DateTime(2026, 12, 10, 8, 0, 0, DateTimeKind.Utc));
                e.Apply(e.DemoTo(x));
                if (OffTime.OffSince(e.S).HasValue) return x;
            }
            return sc.Length * 0.5;
        }

        public static LiveViewOptions Options(string user, string device, bool details)
        {
            LiveViewOptions o = new LiveViewOptions();
            o.Salt = LiveViewId.Salt(Salt);
            o.User = user;
            o.Device = device;
            o.Details = details;
            o.Org = "Contoso";
            o.SharedBy = "Contoso IT Service Desk";
            o.AgentVersion = "2.8.0";
            o.LiveEverySec = 15;
            o.UploadEverySec = 3;
            o.Uploads = new List<DateTime> { Now.AddSeconds(-40), Now.AddSeconds(-8) };
            return o;
        }

        public static string Gunzip(byte[] gz)
        {
            using (MemoryStream ms = new MemoryStream(gz))
            using (GZipStream z = new GZipStream(ms, CompressionMode.Decompress))
            using (StreamReader r = new StreamReader(z, Encoding.UTF8)) return r.ReadToEnd();
        }
    }
}
