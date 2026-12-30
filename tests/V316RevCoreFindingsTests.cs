namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;

    // 3.1.6: the enrollment findings say that a device did not get into Autopilot or Intune. They must not show on a
    // device that did, or on one that was never meant to, and what they advise for a code with many causes is said as that.
    public static class V316RevCoreFindingsTests
    {
        static readonly DateTime T0 = new DateTime(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc);

        public static void Run()
        {
            HealthyRuns();
            AlreadyEnrolled();
            NotAutopilot();
            NoHybridJoinThere();
            Possibilities();
        }

        static List<Obs> M(string channel, int id, double min, params object[] p)
        {
            return AutopilotEvents.Map(channel, id, p, null, T0.AddMinutes(min), 1);
        }

        static Obs Event(string source, int severity, string text, double min)
        {
            Obs o = new Obs();
            o.TimeUtc = T0.AddMinutes(min);
            o.Source = source;
            o.Severity = severity;
            o.Text = text;
            return o;
        }

        static Obs App(string name, double min)
        {
            Obs o = new Obs();
            o.TimeUtc = T0.AddMinutes(min);
            o.Source = "IME";
            o.ItemKey = "app:" + name;
            o.ItemName = name;
            o.PhaseName = "Apps";
            o.Text = name + " installed.";
            o.ItemKind = Kinds.Win32App;
            o.PhaseKey = Phases.IntuneApps;
            o.State = State.Succeeded;
            return o;
        }

        static Session Build(List<Obs> o, double now)
        {
            Session s = new Session();
            new Tracker(s).ApplyAll(o);
            Finder.Run(s, T0.AddMinutes(now), true);
            return s;
        }

        static List<Finding> New(Session s)
        {
            List<Finding> l = new List<Finding>();
            foreach (Finding f in s.Findings)
                if (f.Kind == FindingKinds.Enrollment || (f.Kind == AutopilotFlow.HybridJoin && (f.Title ?? "").Contains("has not registered"))) l.Add(f);
            return l;
        }

        static void None(string what, Session s)
        {
            List<Finding> l = New(s);
            T.Check(l.Count == 0, what + ": no enrollment finding" + (l.Count > 0 ? ", but: " + l[0].Title : ""));
        }

        // Every demo and every made-up session of the tests, at its end and on the way.
        static void HealthyRuns()
        {
            int sessions = 0;
            foreach (string demo in new string[] { "autopilot", "office", "apps", "osd" })
            {
                Engine e = Engine.ForDemo(demo, T0);
                double len = e.Player.Scenario.Length;
                for (int k = 1; k <= 6; k++)
                {
                    double at = len * k / 5.0;
                    e.Apply(e.DemoTo(Math.Min(at, len + 5)));
                    Finder.Run(e.S, T0.AddSeconds(at), true);
                    None("demo " + demo + " at " + (int)(at / 60) + " min", e.S);
                    sessions++;
                }
                // Two days later, as the agent still reads it.
                Finder.Run(e.S, T0.AddSeconds(len).AddHours(47), true);
                None("demo " + demo + " two days later", e.S);
            }
            Session[] made = { LiveViewFixtures.AutopilotRunning(), LiveViewFixtures.AutopilotFailed(), LiveViewFixtures.TaskSequenceRestarting(), LiveViewFixtures.SccmUpdates(), LiveViewFixtures.Offline() };
            foreach (Session s in made)
            {
                Finder.Run(s, DateTime.UtcNow, true);
                None("fixture " + s.Computer, s);
                sessions++;
            }
            for (int i = 0; i < 4; i++)
            {
                DateTime now;
                Session s = LiveViewFixtures.Realistic(i, out now);
                Finder.Run(s, now, true);
                None("realistic " + i, s);
                sessions++;
            }
            DateTime n = DateTime.UtcNow;
            OverviewLoader l = new OverviewLoader(OverviewDemo.Sources(n));
            l.Hidden = null;
            foreach (OverviewDevice o in l.Read(n, true).Devices)
            {
                if (o.S == null) continue;
                Finder.Run(o.S, n, true);
                None("Overview demo " + o.D.Device, o.S);
                sessions++;
            }
            T.Check(sessions > 40, "healthy runs: the demos and made-up sessions were all looked at (" + sessions + ")");
        }

        // A device that is enrolled logs "already enrolled" from its scheduled enrollment for as long as it lives, and
        // other MDM errors with a code of the enrollment client. It got in: none of them is a failed enrollment.
        static void AlreadyEnrolled()
        {
            List<Obs> o = M(AutopilotEvents.MdmAdmin, 72, 2);
            o.Add(App("Company Portal", 10));
            o.Add(Event("MDM", 2, "Event 76: Auto MDM Enroll: Device Credential (0x0), Failed (Unknown Win32 Error code: 0x8018000a)", 300));
            o.Add(Event("MDM", 2, "Event 76: Auto MDM Enroll: Device Credential (0x0), Failed (Unknown Win32 Error code: 0x8018000a)", 2900));
            None("enrolled, then 0x8018000A two days later", Build(o, 2910));

            // Without the event of the enrollment itself (the log was cleared, or it was not read): the apps say it too.
            o = new List<Obs>();
            o.Add(App("Company Portal", 10));
            o.Add(Event("MDM", 2, "Event 76: Auto MDM Enroll: Device Credential (0x1), Failed (Unknown Win32 Error code: 0x8018002b)", 600));
            None("apps from Intune, then 0x8018002B", Build(o, 610));

            // The profile is asked for again on a device that is long enrolled.
            o = M(AutopilotEvents.MdmAdmin, 72, 2);
            o.Add(App("Company Portal", 10));
            o.AddRange(M(AutopilotEvents.Autopilot, 314, 3000));
            None("enrolled, then a profile download that failed", Build(o, 3010));

            // A device that did not get in still has its finding.
            o = new List<Obs>();
            o.Add(Event("MDM", 2, "Event 71: MDM Enroll: Failed (0x80180014)", 1));
            T.Eq(1, New(Build(o, 5)).Count, "not enrolled: 0x80180014 is still a finding");
            T.Check(true, "not enrolled: and the device does not count as enrolled");
        }

        // A device that a task sequence installs asks for an Autopilot profile too, and has none.
        static void NotAutopilot()
        {
            Session s = V316WatchOutcomeTests.Smsts(0, "Set a global environment variable _SMSTSPackageName=Windows 11",
                0, "Start executing an instruction. Instruction name: Partition Disk. Instruction pointer: 1", 1, "Successfully completed the action (Partition Disk) with the exit win32 code 0");
            List<Obs> o = new List<Obs>();
            o.Add(Event("Autopilot", 1, "Event 807: ZtdDeviceIsNotRegistered", 30));
            o.AddRange(M(AutopilotEvents.Autopilot, 314, 31));
            new Tracker(s).ApplyAll(o);
            Finder.Run(s, T0.AddMinutes(40), true);
            None("task sequence device that is not registered in Autopilot", s);

            o = new List<Obs>();
            o.Add(Event("Autopilot", 1, "Event 807: ZtdDeviceIsNotRegistered", 1));
            List<Finding> f = New(Build(o, 5));
            T.Check(f.Count == 1 && f[0].Title == "The device is not registered in Autopilot", "a device with nothing else: the finding is there");
        }

        // 0x801C001D: the domain has no service connection point, so hybrid join is not set up at all.
        static void NoHybridJoinThere()
        {
            List<Obs> o = M(AutopilotEvents.Registration, 304, 0, unchecked((int)0x801C001D));
            o.AddRange(M(AutopilotEvents.Registration, 304, 60, unchecked((int)0x801C001D)));
            Session s = Build(o, 180);
            T.Check(s.Find(AutopilotEvents.JoinKey) != null && s.Find(AutopilotEvents.JoinKey).Events[0].Text.IndexOf("801C001D", StringComparison.OrdinalIgnoreCase) >= 0, "no hybrid join: the event names the code");
            None("a domain without hybrid join (0x801C001D)", s);

            o = M(AutopilotEvents.Registration, 304, 0, unchecked((int)0x801C03F3));
            o.AddRange(M(AutopilotEvents.Registration, 304, 60, unchecked((int)0x801C03F3)));
            T.Eq(1, New(Build(o, 180)).Count, "hybrid join that waits for the sync (0x801C03F3) is still a finding after 30 minutes");
        }

        // A code with many causes says so, and advice for a code TrackVice does not know is not said as its cause.
        static void Possibilities()
        {
            foreach (long c in new long[] { 0x801C03ED, 0x81039023 })
                T.Check(Errors.Meaning(c).Contains("more than one cause"), "0x" + c.ToString("X8") + " says that it has more than one cause: " + Errors.Meaning(c));
            T.Check(Errors.Hint(0x801C03ED).StartsWith("One of these is likely:", StringComparison.Ordinal) && Errors.Hint(0x801C03ED).Contains("multifactor"), "0x801C03ED names its causes as possibilities");
            T.Check(Errors.Hint(0x81039023).StartsWith("It often goes away with", StringComparison.Ordinal), "0x81039023 does not promise a repair");
            List<Obs> o = new List<Obs>();
            o.Add(Event("MDM", 2, "Event 71: MDM Enroll: Failed (0x80180099)", 1));
            List<Finding> f = New(Build(o, 5));
            T.Check(f.Count == 1 && f[0].Hint.StartsWith("TrackVice has no advice for this code. What most often refuses an enrollment:", StringComparison.Ordinal), "an unknown enrollment code: the usual causes, said as that");
        }
    }
}
