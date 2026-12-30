namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;

    // 3.1.6, Watch: how a deployment ended and how long it took. The result of the task sequence decides about the run, a
    // clock that was put back leaves no step running, and a deployment that is over stops its clock.
    public static class V316WatchOutcomeTests
    {
        static readonly DateTime T0 = new DateTime(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc);
        const string Installed = "smsts.log";

        public static void Run()
        {
            WentOn();
            WentOnWithApp();
            StillFails();
            MixedFailure();
            RunningFlag();
            PlanFlag();
            ClockPutBack();
            NewRunStays();
            Elapsed();
            LeftAlone();
            Ended();
            Records();
        }

        public static LogLine L(double min, string text)
        {
            LogLine l = new LogLine();
            l.Text = text;
            l.Utc = T0.AddMinutes(min);
            l.File = Installed;
            l.LineNo = 1;
            l.Thread = "7";
            return l;
        }

        public static Session Smsts(params object[] timeAndText)
        {
            List<Obs> o = new List<Obs>();
            SmstsParser p = new SmstsParser();
            for (int k = 0; k < timeAndText.Length; k += 2) p.Read(L(Convert.ToDouble(timeAndText[k]), (string)timeAndText[k + 1]), o);
            Session s = new Session();
            s.Computer = "CONTOSO-PC01";
            new Tracker(s).ApplyAll(o);
            return s;
        }

        const string Start = "Start executing an instruction. Instruction name: {0}. Instruction pointer: {1}";
        const string Ok = "Successfully completed the action ({0}) with the exit win32 code 0";
        const string Bad = "Failed to run the action: {0}. Error 0x80070643 (Error: 80070643; Source: Windows)";
        const string Go = "The execution engine ignored the failure of the action ({0}) and continues execution";
        const string DoneTs = "Task sequence completed 0x00000000";

        static string F(string f, params object[] a) { return string.Format(f, a); }

        static Session Drivers(string last)
        {
            return Smsts(0, "Set a global environment variable _SMSTSPackageName=Windows 11",
                0, F(Start, "Partition Disk", 1), 1, F(Ok, "Partition Disk"),
                1, F(Start, "Install Drivers", 2), 5, F(Bad, "Install Drivers"), 5, F(Go, "Install Drivers"),
                5, F(Start, "Setup Windows", 3), 20, F(Ok, "Setup Windows"), 20, last);
        }

        static Finding Kind(Session s, string kind)
        {
            foreach (Finding f in s.Findings) if (f.Kind == kind) return f;
            return null;
        }

        static void WentOn()
        {
            Session s = Drivers(DoneTs);
            DateTime now = T0.AddMinutes(21);
            Finder.Run(s, now, true);
            Item d = s.Find("ts:2:Install Drivers");
            T.Check(d != null && d.State == State.Failed && d.WentOn, "went on: the step stays a failed step");
            T.Eq(State.Succeeded, WatchHead.Overall(s, false), "went on: the run is what SCCM says, done");
            T.Eq(State.Succeeded, WatchHead.StripState(s), "went on: the compact strip too");
            T.Eq("Deployment finished, 1 step failed and the task sequence went on", WatchHead.Title(s, State.Succeeded), "went on: the title names it");
            T.Eq(WatchHead.Warn, WatchHead.OverallLevel(s, State.Succeeded, false), "went on: amber, not plain green");
            T.Eq(TsOutcome.Chip, WatchHead.Chip(d), "went on: the chip of the step");
            T.Eq(WatchHead.Warn, WatchHead.ChipLevel(d), "went on: in amber");
            T.Eq(1.0, OverallProgress.Fraction(s, now, null), "went on: 100 %, not 99");
            Finding f = Kind(s, FindingKinds.WentOn);
            T.Check(f != null && f.Severity == 1 && f.ItemKey == d.Key && f.Hint.Length > 0, "went on: a finding of its own, a warning");
            T.Check(Kind(s, FindingKinds.Failed) == null && Kind(s, FindingKinds.TaskSequence) == null, "went on: and no finding that calls it a failure of the run");
            string html = CustomerReport.Html(s, now, new CustomerReportOptions());
            T.Eq(ReportResult.DoneWithFailures, CustomerReport.ResultOf(s, now), "went on: the report says done with failures");
            T.Check(!html.Contains("did not complete") && html.Contains("The task sequence completed."), "went on: and never that it did not complete");
            T.Check(Report.Html(s, now).Contains("Result: done."), "went on: the technical report agrees");
            State st; string text;
            RecentStore.StateOf(s, out st, out text);
            T.Eq(State.Succeeded, st, "went on: the recent list");
            T.Eq("done", LiveViewSummary.StateOf(s, false), "went on: the live view");
            T.Eq(0, new AlertSender0().Errors(s), "went on: no alert");
            OverviewDevice o = new OverviewDevice();
            o.D = new RemoteDeployment();
            o.S = s;
            T.Check(!o.HasFailed && o.Finished(now), "went on: Overview and Devices call it finished");
            Dictionary<string, string> m = AgentData.Summary(s, now, true);
            T.Check(m["failed"] == "0" && m["done"] == m["items"], "went on: the upload says so to viewers of any version");
            T.Eq(0, FleetStats.RunOf(s, now).Failed, "went on: Statistics counts no failed run");
            T.Check(ShipCheck.Judge(s, null).Ready, "went on: ready to hand over");
        }

        // Only what the alerts send: findings worth sending.
        sealed class AlertSender0
        {
            public int Errors(Session s)
            {
                int n = 0;
                foreach (Finding f in s.Findings) if (f.Severity >= 2) n++;
                return n;
            }
        }

        // The application the step installed is an item of its own, from AppEnforce.log.
        static void WentOnWithApp()
        {
            Session s = Drivers(DoneTs);
            Obs o = new Obs();
            o.TimeUtc = T0.AddMinutes(2);
            o.ItemKey = "cm:app1"; o.ItemName = "Contoso Agent"; o.ItemKind = Kinds.Application; o.Origin = Origins.Sccm; o.PhaseKey = Phases.SccmApps;
            o.State = State.Installing;
            Obs e = new Obs();
            e.TimeUtc = T0.AddMinutes(4);
            e.ItemKey = "cm:app1"; e.State = State.Failed; e.ExitCode = 1603;
            Obs late = new Obs();
            late.TimeUtc = T0.AddMinutes(4);
            Tracker t = new Tracker(s);
            t.ApplyAll(new List<Obs> { o, e });
            Finder.Run(s, T0.AddMinutes(21), true);
            T.Eq(State.Succeeded, WatchHead.Overall(s, false), "app: an application that failed inside the run does not fail it");
            Obs a = new Obs();
            a.TimeUtc = T0.AddMinutes(60);
            a.ItemKey = "cm:app2"; a.ItemName = "Contoso CRM"; a.ItemKind = Kinds.Application; a.Origin = Origins.Sccm; a.PhaseKey = Phases.SccmApps; a.State = State.Failed; a.ExitCode = 1603;
            t.ApplyAll(new List<Obs> { a });
            Finder.Run(s, T0.AddMinutes(61), true);
            T.Eq(State.Failed, WatchHead.Overall(s, false), "app: one that failed after the run is a failure");
        }

        static void StillFails()
        {
            Session s = Drivers("Task sequence execution failed with error code 80004005");
            DateTime now = T0.AddMinutes(21);
            Finder.Run(s, now, true);
            T.Eq(State.Failed, WatchHead.Overall(s, false), "failed run: still failed");
            T.Eq(ReportResult.Failed, CustomerReport.ResultOf(s, now), "failed run: in the report");
            T.Check(CustomerReport.Html(s, now, null).Contains("did not complete"), "failed run: and it did not complete");
            T.Eq("The task sequence failed", WatchHead.Title(s, State.Failed), "failed run: the step that was passed is not named as what stopped it");
            T.Check(Kind(s, FindingKinds.TaskSequence) != null, "failed run: its finding");
            T.Eq("1", AgentData.Summary(s, now, true)["failed"], "failed run: the upload says failed");
        }

        static void MixedFailure()
        {
            Session s = Drivers(DoneTs);
            Obs a = new Obs();
            a.TimeUtc = T0.AddMinutes(40);
            a.ItemKey = "intune:x"; a.ItemName = "Contoso VPN"; a.ItemKind = Kinds.Win32App; a.Origin = Origins.Intune; a.PhaseKey = Phases.IntuneApps; a.State = State.Failed; a.ExitCode = 1603;
            new Tracker(s).ApplyAll(new List<Obs> { a });
            Finder.Run(s, T0.AddMinutes(41), true);
            T.Eq(State.Failed, WatchHead.Overall(s, false), "mixed: another failure counts");
            T.Eq("Contoso VPN failed", WatchHead.Title(s, State.Failed), "mixed: and is the one named, not the step that came first");
        }

        static void RunningFlag()
        {
            Session s = Smsts(0, F(Start, "Install Drivers", 2), 5, F(Bad, "Install Drivers"), 5, F(Go, "Install Drivers"), 5, F(Start, "Setup Windows", 3));
            T.Eq(0, TsOutcome.Failing(s), "running: a step the log says was ignored is no failure while the run goes on");
            s = Smsts(0, F(Start, "Install Drivers", 2), 5, F(Bad, "Install Drivers"), 5, F(Start, "Setup Windows", 3));
            T.Eq(1, TsOutcome.Failing(s), "running: without that word it is, until the run says how it ended");
        }

        static void PlanFlag()
        {
            string xml = "<sequence version=\"3.00\"><group name=\"Install\" continueOnError=\"true\"><step type=\"SMS_TaskSequence_RunCommandLineAction\" name=\"Copy files\"><action>cmd</action></step></group>"
                + "<step type=\"SMS_TaskSequence_RunCommandLineAction\" name=\"Other\"><action>cmd</action></step></sequence>";
            Batch b = new Batch();
            new TsPlan(TsSequence.Parse(xml)).Apply(new List<Dictionary<string, object>>(), T0, b);
            string copy = null, other = null;
            foreach (Obs o in b.Obs)
                if (o.Info != null) foreach (Pair p in o.Info) if (p.Key == TsOutcome.ContinueInfo) { if (o.ItemName == "Copy files") copy = p.Value; else other = p.Value; }
            T.Eq("Yes", copy, "plan: Continue on error of the group counts for its step");
            T.Check(other == null, "plan: and not for another");
        }

        // Windows PE runs seven hours ahead; the clock is corrected while the image is applied.
        static void ClockPutBack()
        {
            Session s = Smsts(420, F(Start, "Apply Operating System", 2), 12, F(Ok, "Apply Operating System"), 12, F(Start, "Setup Windows", 3), 30, F(Ok, "Setup Windows"), 31, DoneTs);
            Item i = s.Find("ts:2:Apply Operating System");
            T.Eq(State.Installing, i.State, "clock: the later start wins in the log as it is");
            Finder.Run(s, T0.AddMinutes(32), true);
            T.Eq(State.Succeeded, i.State, "clock: its own end decides once the run has a result");
            T.Eq(State.Succeeded, WatchHead.Overall(s, false), "clock: and the run is done");
            T.Check(!i.Duration(T0.AddMinutes(32)).HasValue && i.Get(TsOutcome.ClockInfo) != null, "clock: no time is made up for the step");
        }

        static void NewRunStays()
        {
            Session s = Smsts(0, F(Start, "Partition Disk", 1), 1, F(Ok, "Partition Disk"), 2, DoneTs, 60, F(Start, "Partition Disk", 1));
            Finder.Run(s, T0.AddMinutes(61), true);
            T.Eq(State.Installing, s.Find("ts:1:Partition Disk").State, "new run: a step that began after the result is left running");
        }

        static void Elapsed()
        {
            foreach (string end in new string[] { DoneTs, "Task sequence execution failed with error code 80004005" })
            {
                Session s = Drivers(end);
                Finder.Run(s, T0.AddHours(10), true);
                T.Eq("20 min", OffTime.Elapsed(s, T0.AddHours(10)), "elapsed: a run that ended stops at its end, ten hours later: " + end);
            }
            Session r = Smsts(0, F(Start, "Setup Windows", 3));
            T.Eq("30 min", OffTime.Elapsed(r, T0.AddMinutes(30)), "elapsed: one that runs counts on");
        }

        static Session Waiting()
        {
            Session s = new Session();
            Obs a = new Obs();
            a.TimeUtc = T0; a.ItemKey = "intune:a"; a.ItemName = "Contoso VPN"; a.ItemKind = Kinds.Win32App; a.PhaseKey = Phases.IntuneApps; a.State = State.Installing; a.Origin = Origins.Intune;
            Obs b = new Obs();
            b.TimeUtc = T0.AddMinutes(10); b.ItemKey = "intune:a"; b.State = State.Succeeded;
            Obs c = new Obs();
            c.TimeUtc = T0.AddMinutes(10); c.ItemKey = "intune:b"; c.ItemName = "Contoso CRM"; c.ItemKind = Kinds.Win32App; c.PhaseKey = Phases.IntuneApps; c.State = State.Pending; c.Origin = Origins.Intune;
            new Tracker(s).ApplyAll(new List<Obs> { a, b, c });
            return s;
        }

        static void LeftAlone()
        {
            Session s = Waiting();
            T.Eq(ReportResult.Running, CustomerReport.ResultOf(s, T0.AddHours(2)), "left: in progress while there was news today");
            T.Eq(ReportResult.NotFinished, CustomerReport.ResultOf(s, T0.AddDays(20)), "left: not in progress 20 days later");
            T.Eq(TimeSpan.FromMinutes(10), CustomerReport.Total(s, T0.AddDays(20)).Value, "left: and it did not take 20 days");
            T.Check(!CustomerReport.Html(s, T0.AddDays(20), null).Contains("still waiting or running"), "left: the words say not finished");
        }

        // The ESP gave up on the apps: the step ended, which is not the same as done.
        static void Ended()
        {
            Session s = new Session();
            Obs a = new Obs();
            a.TimeUtc = T0; a.ItemKey = "esp:step:device:apps"; a.ItemName = "Apps"; a.ItemKind = Kinds.Esp; a.PhaseKey = Phases.DeviceSetup; a.State = State.Installing;
            Obs b = new Obs();
            b.TimeUtc = T0.AddMinutes(11); b.ItemKey = a.ItemKey; b.State = State.Succeeded;
            Tracker t = new Tracker(s);
            t.ApplyAll(new List<Obs> { a, b });
            Finder.Run(s, T0.AddMinutes(12), true);
            Item i = s.Find(a.ItemKey);
            T.Eq("Done", WatchHead.Chip(i), "ESP: a step that ended by itself is done");
            Obs c = new Obs();
            c.TimeUtc = T0.AddMinutes(11); c.ItemKey = "esp:continued"; c.ItemName = "Continue anyway"; c.ItemKind = Kinds.Esp; c.PhaseKey = Phases.DeviceSetup; c.State = State.Skipped;
            t.ApplyAll(new List<Obs> { c });
            Finder.Run(s, T0.AddMinutes(12), true);
            T.Eq("Ended", WatchHead.Chip(i), "ESP: left with Continue anyway it has ended, and is not called done");
        }

        static void Records()
        {
            Session s = Drivers(DoneTs);
            DeploymentRecord r = DeploymentRecord.Of(s, "0123456789abcdef0123456789abcdef", T0.AddMinutes(30), true);
            T.Check(r != null && r.Failed == 0 && r.FailedItem == "Install Drivers", "record: the step is named, and counts as no failed item");
            if (r == null) return;
            BatchRow row = DeploymentRecords.RowOf(r);
            CustomerReportBatch.Numbers n = CustomerReportBatch.Count(new List<BatchRow> { row });
            T.Eq(100.0, n.Rate, "record: a success in the rate");
        }
    }
}
