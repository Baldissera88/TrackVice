namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;

    // 3.1.6: a task sequence read from smsts.log is not finished between two steps. It is finished when the log says
    // that it ended; in the gap it waits for the next step, in every place that says how far a device is.
    public static class V316LastTsGapTests
    {
        static readonly DateTime T0 = new DateTime(2026, 12, 28, 9, 0, 0, DateTimeKind.Utc);

        public static void Run()
        {
            Cuts();
            Demo();
            AgentSide();
            LongQuiet();
            Others();
        }

        static LogLine L(string text, double minutes, int n)
        {
            LogLine l = new LogLine();
            l.Text = text;
            l.Utc = T0.AddMinutes(minutes);
            l.File = "smsts.log";
            l.LineNo = n;
            l.Thread = "7";
            l.Component = "TSManager";
            return l;
        }

        // Three steps, a restart after the second, and the end. Each entry is a line and its minute.
        static readonly string[] Log =
        {
            "0|Set a global environment variable _SMSTSPackageName=Windows 11 24H2 Standard",
            "1|Start executing an instruction. Instruction name: Partition Disk 0 - UEFI. Instruction pointer: 1",
            "2|Successfully completed the action (Partition Disk 0 - UEFI) with the exit win32 code 0",
            "3|Start executing an instruction. Instruction name: Apply Operating System. Instruction pointer: 2",
            "9|Successfully completed the action (Apply Operating System) with the exit win32 code 0",
            "9.1|Rebooting system to apply Windows setup",
            "15|Start executing an instruction. Instruction name: Install Applications. Instruction pointer: 3",
            "21|Successfully completed the action (Install Applications) with the exit win32 code 0",
            "21.5|Task sequence completed 0x00000000",
        };

        // The session as it is when the log has its first lines only.
        static Session Read(int lines, string[] log)
        {
            SmstsParser p = new SmstsParser();
            List<Obs> o = new List<Obs>();
            for (int i = 0; i < lines; i++)
            {
                int bar = log[i].IndexOf('|');
                p.Read(L(log[i].Substring(bar + 1), double.Parse(log[i].Substring(0, bar), System.Globalization.CultureInfo.InvariantCulture), i + 1), o);
            }
            Session s = new Session();
            new Tracker(s).ApplyAll(o);
            return s;
        }

        static double At(int lines, string[] log)
        {
            return double.Parse(log[lines - 1].Substring(0, log[lines - 1].IndexOf('|')), System.Globalization.CultureInfo.InvariantCulture);
        }

        // The log cut after each line: only the cut after the end line is a finished task sequence.
        static void Cuts()
        {
            int gaps = 0;
            for (int n = 2; n <= Log.Length; n++)
            {
                Session s = Read(n, Log);
                DateTime now = T0.AddMinutes(At(n, Log) + 0.5);
                bool ended = n == Log.Length;
                bool gap = !ended && s.CountActive == 0;
                string at = "cut after line " + n + ": ";
                T.Eq(gap, TsOutcome.Between(s, now), at + "between two steps");
                T.Eq(!ended, TsOutcome.Running(s, now), at + "running until the log says it ended");
                Dictionary<string, string> m = AgentData.Summary(s, now, false);
                if (ended)
                {
                    T.Check(TsOutcome.Succeeded(s) && !TsOutcome.Between(s, now), at + "the end line is the end");
                    T.Eq("0", m["active"], at + "nothing in progress after the end");
                    T.Check(m.ContainsKey("ended"), at + "the upload has its end");
                    T.Check(RunEnd.Over(s), at + "the run is over");
                    continue;
                }
                T.Check(int.Parse(m["active"]) > 0, at + "the upload counts something in progress: " + m["active"]);
                T.Check(!m.ContainsKey("ended"), at + "the upload has no end");
                if (!gap) continue;
                gaps++;
                T.Eq(TsOutcome.BetweenText, m["current"], at + "the upload says what it waits for");
                // A list row made from the upload alone, as Devices and Overview make it.
                StoreEntry e = new StoreEntry();
                e.Name = "sessions/" + n.ToString("x32") + ".json.gz";
                foreach (KeyValuePair<string, string> kv in m) if (kv.Value != null) e.Meta[kv.Key] = kv.Value;
                e.ModifiedUtc = now;
                RemoteDeployment d = AgentData.ToDeployment(e, now);
                T.Check(d.State == State.Installing && d.StateText.EndsWith(TsOutcome.BetweenText) && !d.StateText.StartsWith("Done"), at + "the row deploys: " + d.StateText);
                WallTile tile = WallModel.Tile(e, now);
                T.Check(tile.State != WallState.Finished && DevicePercent.OfTile(tile, now) != 100, at + "the wall tile is not finished: " + tile.State);
                T.Check(WallModel.Ended(s).HasValue, at + "every step seen has ended, which is what read as the end before");
                T.Check(DeploymentHistory.Measure(s, "Contoso", now) == null, at + "no history record of a finished deployment");
                Item last = TsOutcome.LastStep(s);
                T.Check(last != null && last.State == State.Succeeded, at + "the last step shows as done: " + (last == null ? "none" : last.DisplayName));
                T.Eq(n < 5 ? "Partition Disk 0 - UEFI" : n < 8 ? "Apply Operating System" : "Install Applications", last.DisplayName, at + "and it is the step that ended last");
            }
            T.Eq(4, gaps, "cuts: after step 1, after step 2, in the restart and before the end line");

            // The head card works with the clock of the PC: the same log, with times around now.
            DateTime real = DateTime.UtcNow;
            for (int n = 2; n < Log.Length; n++)
            {
                Session s = Read(n, Log);
                TimeSpan move = real.AddMinutes(-1) - T0.AddMinutes(At(n, Log));
                foreach (Item i in s.Items)
                {
                    i.FirstUtc += move; i.LastUtc += move; i.StateUtc += move;
                    if (i.StartUtc.HasValue) i.StartUtc = i.StartUtc.Value + move;
                    if (i.EndUtc.HasValue) i.EndUtc = i.EndUtc.Value + move;
                }
                State o = WatchHead.Overall(s, false);
                string at = "head, cut after line " + n + ": ";
                T.Check(o != State.Succeeded, at + "not finished: " + o);
                T.Check(WatchHead.StripState(s) != State.Succeeded, at + "nor in Compact");
                if (s.CountActive > 0) { T.Eq(State.Installing, o, at + "a step runs"); continue; }
                T.Eq(State.Pending, o, at + "it waits");
                string title = WatchHead.Title(s, o);
                T.Check(title.StartsWith(TsOutcome.BetweenText + " \u00b7 last: ") && !title.Contains("finished"), at + "the title: " + title);
                T.Check(WatchHead.Kicker(o, "13 min").StartsWith("WAITING"), at + "the word above it");
                State rs; string rt;
                RecentStore.StateOf(s, out rs, out rt);
                T.Check(rs == State.Pending, at + "the recent list");
                T.Check(TimeLeft.StillRuns(s), at + "it still runs for the time left");
                T.Check(!RunEnd.Over(s), at + "the run is not over");
                T.Check(LiveViewSummary.StateOf(s, false) == "running" && LiveViewSummary.StateOf(s, true) == "running", at + "the live page says running: " + LiveViewSummary.StateOf(s, true));
                T.Check(DevicePercent.StepText(s, real).EndsWith(" done") && !DevicePercent.StepText(s, real).StartsWith("Step "), at + "no step number while none runs: " + DevicePercent.StepText(s, real));
            }
            Session done = Read(Log.Length, Log);
            T.Eq(State.Succeeded, WatchHead.Overall(done, false), "head: finished after the end line");
            T.Check(WatchHead.Title(done, State.Succeeded).StartsWith("Deployment finished"), "head: and it says so");

            // A step that failed without Continue on error is a failure at once, not a wait.
            string[] failed =
            {
                "1|Start executing an instruction. Instruction name: Apply Operating System. Instruction pointer: 2",
                "2|Failed to run the action: Apply Operating System. Unspecified error (Error: 80004005; Source: Windows)",
            };
            Session f = Read(2, failed);
            T.Check(!TsOutcome.Between(f, T0.AddMinutes(3)) && WatchHead.Overall(f, false) == State.Failed, "a failed step is a failure, not a gap");
        }

        // The demo of the picture: 20 minutes in, between Windows PE and Windows, and every second of the gaps before it.
        static void Demo()
        {
            // The clock of the demo is the clock of the PC at the moment looked at, as it is when the demo plays.
            int gaps = 0;
            for (int sec = 30; sec <= 33 * 60; sec += 30)
            {
                Engine e = Engine.ForDemo("osd", DateTime.UtcNow.AddSeconds(-sec));
                e.Apply(e.DemoTo(sec));
                if (TsOutcome.Failed(e.S) || TsOutcome.Succeeded(e.S)) break;
                State o = WatchHead.Overall(e.S, false);
                T.Check(o != State.Succeeded, "demo: not finished at " + sec + " s: " + WatchHead.Title(e.S, o));
                if (e.S.CountActive == 0 && e.S.Items.Count > 0) gaps++;
            }
            T.Check(gaps >= 10, "demo: the restart between Windows PE and Windows is a gap that was looked at: " + gaps);
            Engine at20 = Engine.ForDemo("osd", DateTime.UtcNow.AddMinutes(-20));
            at20.Apply(at20.DemoTo(20 * 60));
            State s20 = WatchHead.Overall(at20.S, false);
            T.Check(at20.S.CountActive == 0 && s20 == State.Pending, "demo: at 20 minutes nothing runs and it waits: " + s20);
            T.Eq(TsOutcome.BetweenText + " \u00b7 last: Setup Windows and Configuration Manager", WatchHead.Title(at20.S, s20), "demo: the title of the picture");
        }

        // The agent: no idle, no "deployment done", no count to its removal and no message in the gap.
        static void AgentSide()
        {
            string dir = Path.Combine(Path.GetTempPath(), "tv316-last-gap-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                // After step 2, in the restart: nothing runs, and the agent has a short idle time.
                Session s = Read(6, Log);
                DateTime now = T0.AddMinutes(9.2);
                Agent a = new Agent(new FolderStore(dir), "gap1", now);
                AgentOptions o = new AgentOptions();
                a.Cycle(s, now, o, false);
                AgentLifetime life = new AgentLifetime(T0.AddDays(-1), 48, 30);
                List<string> said = new List<string>();
                life.Log = delegate (string t) { said.Add(t); };
                AlertWatch alerts = new AlertWatch(null);
                Session running = Read(4, Log);
                alerts.Check(running, false, T0.AddMinutes(4));
                List<Alert> sent = new List<Alert>();
                for (int min = 1; min <= 5; min++)
                {
                    DateTime t = now.AddMinutes(min);
                    bool idle = a.Idle(s, t, 1);
                    T.Check(!idle, "agent: not idle " + min + " minutes into the gap, with an idle time of 1 minute");
                    LifetimeDecision d = life.Check(s, idle, t);
                    T.Check(!d.Remove && !life.DoneUtc.HasValue, "agent: the count to its removal has not started");
                    sent.AddRange(alerts.Check(s, idle, t));
                }
                T.Eq(0, sent.Count, "agent: no message in the gap");
                foreach (string t in said) T.Check(!t.StartsWith("Deployment done"), "agent: its log does not say done: " + t);
                // What the rule was before: nothing runs and nothing changed for the idle time. That alone started the count.
                AgentLifetime old = new AgentLifetime(T0.AddDays(-1), 48, 30);
                old.Check(s, true, now.AddMinutes(5));
                T.Check(old.DoneUtc.HasValue, "agent: an idle that is true in the gap would start the count, so Idle must not be");
                // The task sequence agent ends on the end line, or when no step has run for its quiet time: not in the gap.
                T.Check(TsEnd.Check(s, TimeSpan.FromMinutes(5), TsAgent.QuietMinutes) == null, "agent: the task sequence agent goes on in the gap");

                // After the end line the device is idle after its idle time, the count starts and one message is sent.
                Session done = Read(Log.Length, Log);
                DateTime end = T0.AddMinutes(22);
                Agent b = new Agent(new FolderStore(dir), "gap2", end);
                b.Cycle(done, end, o, false);
                T.Check(!b.Idle(done, end.AddSeconds(30), 1) && b.Idle(done, end.AddMinutes(2), 1), "agent: idle after the end line and the idle time");
                life.Check(done, true, end.AddMinutes(2));
                T.Check(life.DoneUtc.HasValue, "agent: the count to its removal starts after the end");
                alerts.Check(Read(7, Log), false, T0.AddMinutes(16));
                T.Eq(1, alerts.Check(done, true, end.AddMinutes(2)).Count, "agent: the message that it finished is sent after the end");
                T.Check(TsEnd.Check(done, TimeSpan.Zero, TsAgent.QuietMinutes) != null, "agent: the task sequence agent ends on the end line");
            }
            finally { try { Directory.Delete(dir, true); } catch (Exception) { } }
        }

        // A log that never gets its end line: after the agent's own quiet time it is read as before.
        static void LongQuiet()
        {
            T.Eq(TsAgent.QuietMinutes, (int)TsOutcome.BetweenFor.TotalMinutes, "quiet: the gap lasts as long as the agent waits for a next step");
            Session s = Read(8, Log);
            DateTime last = T0.AddMinutes(21);
            T.Check(TsOutcome.Between(s, last.AddMinutes(29)), "quiet: still between steps after 29 minutes");
            T.Check(!TsOutcome.Between(s, last.AddMinutes(31)), "quiet: not after 31 minutes without a step");
            T.Eq("0", AgentData.Summary(s, last.AddMinutes(31), true)["active"], "quiet: then nothing is counted as in progress");
            T.Check(TsEnd.Check(s, TimeSpan.FromMinutes(31), TsAgent.QuietMinutes) != null, "quiet: and the task sequence agent ends, as before");
        }

        // What is not a task sequence from smsts.log is not asked: a deployment without steps, and a run read from status messages.
        static void Others()
        {
            Session none = new Session();
            T.Check(!TsOutcome.Between(none, T0) && !TsOutcome.Between(null, T0), "others: no items, no gap");
            Engine auto = Engine.ForDemo("autopilot");
            auto.Apply(auto.DemoTo(100000));
            T.Check(!TsOutcome.Between(auto.S, auto.Now), "others: an Autopilot deployment has no steps of a task sequence");
            Session s = Read(6, Log);
            Obs run = new Obs();
            run.TimeUtc = T0.AddMinutes(9);
            run.Source = "Status message";
            run.ItemKey = SccmFeed.RunKey;
            run.ItemName = "Whole task sequence";
            run.ItemKind = Kinds.Step;
            run.Origin = Origins.Sccm;
            run.PhaseKey = Phases.TaskSequence;
            run.State = State.Succeeded;
            new Tracker(s).ApplyAll(new List<Obs> { run });
            T.Check(!TsOutcome.Between(s, T0.AddMinutes(10)), "others: a run read from status messages has its own item for the whole run");
            string head = File.ReadAllText(Path.Combine("src", "WatchHead.cs"));
            T.Check(head.IndexOf("if (TsOutcome.Between(s)) return State.Pending;", StringComparison.Ordinal) < head.IndexOf("if (total > 0 && complete == total) return State.Succeeded;", StringComparison.Ordinal), "others: the head asks for the gap before it says finished");
        }
    }
}
