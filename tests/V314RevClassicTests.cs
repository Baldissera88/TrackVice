namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;

    // 3.1.4: the classic layout beside a task sequence tells one story. A phase that has not started has no time, the
    // step that probably runs is in progress in the details and the tiles, and tiles, tab and group headers count the
    // steps the status bar counts. An Autopilot deployment is as it was.
    public static class V314RevClassicTests
    {
        public static void Run()
        {
            PhaseTimes();
            PhaseCounts();
            ProbablyNow();
            Tiles();
            EndedRun();
            Words();
            AutopilotAsBefore();
            OsdAgent();
        }

        static Session Long(DateTime now)
        {
            DemoSccm site = new DemoSccm(now, true);
            DateTime start = DateTime.MinValue;
            foreach (Dictionary<string, object> r in site.Query("SELECT * FROM SMS_TaskSequenceExecutionStatus WHERE ResourceID = " + DemoSccm.LongResource))
                if ((long)r["LastStatusMsgID"] == 11140) start = DateTime.SpecifyKind((DateTime)r["ExecutionTime"], DateTimeKind.Utc);
            TsReader.ClearCache();
            RemoteDeployment d = new RemoteDeployment();
            d.Key = DemoSccm.LongResource + "|" + DemoSccm.LongDeployment + "|" + start.Ticks;
            d.Device = DemoSccm.LongDevice;
            d.Profile = "Task sequence";
            d.StartUtc = start;
            SccmCatalog c = new SccmCatalog(site, "CM01.contoso.com");
            Engine e = Engine.ForRemote(c.Open(d), d);
            e.Apply(e.Poll());
            return e.S;
        }

        static Phase Named(AppLayout l, string name)
        {
            foreach (Phase p in l.Phases) if (p.Name == name) return p;
            return null;
        }

        static bool Waits(Item i)
        {
            return i.State == State.Pending || i.State == State.Unknown;
        }

        // A phase with nothing started shows no time, a finished one the time of its steps, the running one its time so far.
        static void PhaseTimes()
        {
            DateTime now = DateTime.UtcNow;
            Session s = Long(now);
            TsView v = TsWatch.Of(s, now);
            AppLayout layout = AppPlace.Of(s, now);
            T.Check(v.Current != null && !v.Known, "times: the long run has a step that probably runs");
            int notStarted = 0, finished = 0, running = 0;
            TimeSpan elapsed = now - (v.Run.StartUtc ?? v.Run.FirstUtc);
            TimeSpan all = TimeSpan.Zero;
            foreach (Phase p in layout.Phases)
            {
                TsPhase c = TsClassic.Of(v, p, now);
                T.Check(c != null, "times: " + p.Name + " is a phase of the task sequence");
                if (c == null) continue;
                if (c.Time.HasValue) all += c.Time.Value;
                if (!c.Started)
                {
                    notStarted++;
                    T.Check(!c.Time.HasValue, "times: " + p.Name + " has not started and has no time");
                    T.Check(p.Duration(now).HasValue, "times: where the phase itself would say the time of the run");
                    T.Eq(0, c.Done + c.Failed, "times: and nothing of it is done");
                    continue;
                }
                TimeSpan sum = TimeSpan.Zero;
                foreach (Item i in p.Items) { TimeSpan t; if (v.Took.TryGetValue(i, out t)) sum += t; }
                if (c.HasCurrent)
                {
                    running++;
                    TimeSpan soFar = now - v.LastReportUtc.Value;
                    T.Check(c.Time.HasValue && c.Time.Value == sum + soFar, "times: the running phase has its steps and the time of the one that runs so far");
                    T.Check(c.Time.Value < elapsed, "times: not the time of the whole run");
                }
                else
                {
                    finished++;
                    T.Check(c.Time.HasValue && c.Time.Value == sum && sum > TimeSpan.Zero, "times: " + p.Name + " has the time of its own steps");
                }
            }
            T.Check(notStarted >= 3 && finished >= 3, "times: the run has phases before and after the step that runs: " + finished + "/" + notStarted);
            T.Eq(1, running, "times: one phase runs");
            T.Check(all <= elapsed + TimeSpan.FromSeconds(1) && all > TimeSpan.Zero, "times: the phases together are not longer than the run");
            Phase cur = layout.ViewOf(v.Current);
            T.Eq(State.Pending, cur.State, "times: the phase of the step that probably runs would say Waiting");
            T.Eq(State.Installing, TsClassic.StateOf(TsClassic.Of(v, cur, now), cur), "times: it is in progress");
            foreach (Phase p in layout.Phases)
            {
                if (p == cur) continue;
                T.Check(TsClassic.StateOf(TsClassic.Of(v, p, now), p) == p.State, "times: " + p.Name + " keeps its state");
            }
        }

        // The group headers and the strip count the steps the head counts: a skipped step is not done.
        static void PhaseCounts()
        {
            DateTime now = DateTime.UtcNow;
            Session s = Long(now);
            TsView v = TsWatch.Of(s, now);
            AppLayout layout = AppPlace.Of(s, now);
            int done = 0, total = 0, skipped = 0, unreported = 0, old = 0;
            foreach (Phase p in layout.Phases)
            {
                TsPhase c = TsClassic.Of(v, p, now);
                done += c.Done;
                total += c.Total;
                skipped += c.Skipped;
                unreported += c.Unreported;
                old += p.Done;
                T.Check(c.Progress >= 0 && c.Progress <= 1, "counts: the bar of " + p.Name + " is a share");
                if (!c.Started) T.Check(c.Progress == 0 || c.Total == 0, "counts: a phase that has not started has an empty bar");
            }
            T.Check(done == v.DoneSteps && total == v.Total && skipped == v.SkippedSteps && unreported == v.UnreportedSteps, "counts: the phases add up to the head: " + done + " of " + total + ", " + skipped + " skipped");
            T.Check(old == v.DoneSteps + v.SkippedSteps && v.SkippedSteps > 0, "counts: the phases themselves count skipped steps as done");
            T.Check(TsWatch.CountsShort(v, false).StartsWith(done + " of " + total + " steps done", StringComparison.Ordinal), "counts: as the status bar says");

            Phase cw = Named(layout, "Configure Windows");
            TsPhase cc = TsClassic.Of(v, cw, now);
            T.Eq("1 of 6 done, 1 skipped", TsClassic.DoneText(cc), "counts: the header of Configure Windows");
            T.Eq("1 of 6", TsClassic.CountText(cc), "counts: and its cell of the strip");
            T.Eq(2, cw.Done, "counts: where the phase would say 2");
            T.Eq(7, cw.Items.Count, "counts: of 7");
            TsGroup g = v.GroupOf[v.Current];
            T.Eq(TsWatch.GroupLine(g), TsClassic.DoneText(cc), "counts: the new layout's header of the same group says the same");
            T.Check(cc.Progress > 1.0 / 6 && cc.Progress < 2.0 / 6, "counts: its bar is one step and a part of the next");
        }

        // The step the list calls Probably now is that in the details and the tiles too.
        static void ProbablyNow()
        {
            DateTime now = DateTime.UtcNow;
            Session s = Long(now);
            TsView v = TsWatch.Of(s, now);
            Item cur = v.Current;
            T.Eq(DemoSccm.LongNow, cur.Name, "now: the step of the demo");
            T.Eq(State.Pending, cur.State, "now: its own state is still waiting");
            T.Eq(TsWatch.ProbablyChip, TsWatch.NowText(v, cur), "now: the pill of the list and of the details");
            T.Eq(1, TsClassic.RunsUnseen(v), "now: one step runs unseen");
            T.Check(TsClassic.IsInProgress(v, cur) && !TsClassic.IsWaiting(v, cur), "now: In progress shows it, Waiting does not");
            int waiting = 0, active = 0;
            foreach (Item i in v.Steps)
            {
                if (TsClassic.IsWaiting(v, i)) waiting++;
                if (TsClassic.IsInProgress(v, i)) active++;
                if (i != cur) T.Check(TsWatch.NowText(v, i) == null, "now: no other step says it: " + i.Name);
                if (i != cur) T.Check(TsClassic.IsWaiting(v, i) == Waits(i) && TsClassic.IsInProgress(v, i) == States.IsActive(i.State), "now: any other step is where its state puts it");
            }
            T.Eq(1, active, "now: the filter of In progress has one row");
            T.Eq(s.Count(State.Pending) + s.Count(State.Unknown) - 1, waiting, "now: the filter of Waiting has one fewer");
            T.Check(!TsClassic.IsInProgress(v, null) && !TsClassic.IsWaiting(v, null) && !TsClassic.IsRunsUnseen(null, cur), "now: nothing for nothing");
            T.Check(TsClassic.IsWaiting(null, cur) && !TsClassic.IsInProgress(null, cur), "now: without a task sequence the state decides");
        }

        // Steps 38: the first tile, the tab and the tiles beside it add up to the number of the status bar.
        static void Tiles()
        {
            DateTime now = DateTime.UtcNow;
            Session s = Long(now);
            TsView v = TsWatch.Of(s, now);
            AppLayout layout = AppPlace.Of(s, now);
            T.Eq("Steps", TsClassic.TileLabel(s, v, layout), "tiles: a session that is only a task sequence counts steps");
            int n = TsClassic.TileCount(s, v, layout);
            T.Eq(v.Total, n, "tiles: the number the headline counts to");
            T.Eq("Steps " + n, WatchSummary.ListTab(s, now), "tiles: the tab of the new layout says the same");
            T.Check(WatchSummary.StatusCounts(s, now, false).Contains(" of " + n + " steps done"), "tiles: and the status bar: " + WatchSummary.StatusCounts(s, now, false));
            T.Check(AppPlace.VisibleItems(s) == n + v.SkippedSteps, "tiles: the rows are those and the skipped ones");
            int unseen = TsClassic.RunsUnseen(v);
            int active = AppPlace.VisibleActive(s) + unseen;
            int waiting = s.Count(State.Pending) + s.Count(State.Unknown) - unseen;
            T.Eq(1, active, "tiles: In progress counts the step that probably runs");
            T.Eq(n, v.DoneSteps + v.FailedSteps + active + waiting, "tiles: done, in progress, waiting and failed add up to Steps");

            // A session with more than a task sequence counts its items.
            Engine e = Engine.ForDemo("osd");
            e.Apply(e.DemoTo(40 * 60));
            TsView ov = TsWatch.Of(e.S, e.Now);
            AppLayout ol = AppPlace.Of(e.S, e.Now);
            T.Check(ov.Is && !WatchSummary.OnlyTs(e.S, ov, ol), "tiles: the demo with software after the task sequence is not only a task sequence");
            T.Eq("Items", TsClassic.TileLabel(e.S, ov, ol), "tiles: it counts items");
            T.Eq(AppPlace.VisibleItems(e.S), TsClassic.TileCount(e.S, ov, ol), "tiles: all the list shows");
        }

        // A run that failed has no step that runs: nothing is in progress, and what did not run has no time.
        static void EndedRun()
        {
            DateTime now = DateTime.UtcNow;
            DemoSccm site = new DemoSccm(now, true);
            SccmCatalog c = new SccmCatalog(site, "CM01.contoso.com");
            Session s = null;
            foreach (RemoteDeployment d in c.List(now.AddDays(-30)))
            {
                if (d.Device != "CONTOSO-PC117" || s != null) continue;
                TsReader.ClearCache();
                Engine e = Engine.ForRemote(c.Open(d), d);
                e.Apply(e.Poll());
                s = e.S;
            }
            T.Check(s != null, "ended: the failed run of the demo");
            if (s == null) return;
            TsView v = TsWatch.Of(s, now);
            AppLayout layout = AppPlace.Of(s, now);
            T.Check(v.Ended && v.Current == null, "ended: no step runs");
            T.Eq(0, TsClassic.RunsUnseen(v), "ended: nothing runs unseen");
            int done = 0, total = 0, failed = 0;
            foreach (Phase p in layout.Phases)
            {
                TsPhase x = TsClassic.Of(v, p, now);
                if (x == null) continue;
                done += x.Done;
                total += x.Total;
                failed += x.Failed;
                T.Check(!x.HasCurrent && TsClassic.StateOf(x, p) == p.State, "ended: " + p.Name + " keeps its state");
                if (!x.Started) T.Check(!x.Time.HasValue, "ended: " + p.Name + " did not run and has no time");
            }
            T.Check(done == v.DoneSteps && total == v.Total && failed == v.FailedSteps && failed > 0, "ended: the phases add up to the head: " + done + " of " + total + ", " + failed + " failed");
            T.Check(TsWatch.HidesRun(s) && s.Count(State.Failed) == v.FailedSteps + 1, "ended: the item of the whole run failed too, and is no row");
            T.Eq(v.FailedSteps, TsClassic.FailedCount(s), "ended: the Failed tile counts the failed steps, as the status bar does");
            int waiting = s.Count(State.Pending) + s.Count(State.Unknown);
            T.Eq(TsClassic.TileCount(s, v, layout), v.DoneSteps + TsClassic.FailedCount(s) + waiting, "ended: done, waiting and failed add up to Steps");
            T.Eq(0, TsClassic.FailedCount(null), "ended: nothing for nothing");
        }

        static void Words()
        {
            TsPhase c = new TsPhase();
            c.Done = 3;
            c.Total = 3;
            T.Eq("3 of 3 done", TsClassic.DoneText(c), "words: nothing skipped, nothing said of it");
            c.Skipped = 2;
            c.Unreported = 1;
            T.Eq("3 of 3 done, 1 skipped, 1 not reported", TsClassic.DoneText(c), "words: skipped and not reported apart, as the new layout says");
            T.Eq("3 of 3", TsClassic.CountText(c), "words: the strip has the count alone");
            c.Done = 0;
            c.Total = 0;
            c.Unreported = 0;
            T.Eq("2 skipped", TsClassic.DoneText(c), "words: a group that was skipped whole is not 0 of 0");
            T.Eq("2 skipped", TsClassic.CountText(c), "words: nor in the strip");
            T.Check(TsClassic.Of(null, new Phase(), DateTime.UtcNow) == null && TsClassic.Of(new TsView(), null, DateTime.UtcNow) == null, "words: nothing for nothing");
            Phase p = new Phase();
            T.Eq(p.State, TsClassic.StateOf(null, p), "words: a phase that is no task sequence keeps its state");
        }

        // Autopilot: no phase is a phase of a task sequence, so every count, time and state is the phase's own.
        static void AutopilotAsBefore()
        {
            foreach (double at in new double[] { 60, 10 * 60, 40 * 60, 90 * 60 })
            {
                Engine e = Engine.ForDemo("autopilot");
                e.Apply(e.DemoTo(at));
                Session s = e.S;
                TsView v = TsWatch.Of(s, e.Now);
                AppLayout layout = AppPlace.Of(s, e.Now);
                T.Check(!v.Is, "autopilot: no task sequence at " + at);
                foreach (Phase p in layout.Phases)
                {
                    T.Check(TsClassic.Of(v, p, e.Now) == null && TsClassic.Of(null, p, e.Now) == null, "autopilot: " + p.Name + " is counted as before");
                    T.Check(TsClassic.StateOf(null, p) == p.State, "autopilot: " + p.Name + " keeps its state");
                }
                T.Eq(0, TsClassic.RunsUnseen(v), "autopilot: nothing runs unseen");
                T.Eq(s.Count(State.Failed), TsClassic.FailedCount(s), "autopilot: Failed counts every failed item");
                T.Eq("Items", TsClassic.TileLabel(s, v, layout), "autopilot: the tile says Items");
                T.Eq(ItemCounts.Of(s, layout).Total, TsClassic.TileCount(s, v, layout), "autopilot: and counts the items the head counts");
                foreach (Item i in s.Items)
                {
                    T.Check(TsWatch.NowText(null, i) == null && TsWatch.NowText(v, i) == null, "autopilot: no pill is changed");
                    T.Check(TsClassic.IsInProgress(null, i) == States.IsActive(i.State) && TsClassic.IsWaiting(null, i) == Waits(i), "autopilot: the filters go by the state");
                }
            }
        }

        // Read by the agent, a step says when it started: the step that runs is known, and its phase has its own time.
        static void OsdAgent()
        {
            Engine e = Engine.ForDemo("osd");
            e.Apply(e.DemoTo(40 * 60));
            Session s = e.S;
            DateTime now = e.Now;
            TsView v = TsWatch.Of(s, now);
            AppLayout layout = AppPlace.Of(s, now);
            T.Check(v.Is && v.Current != null && v.Known && States.IsActive(v.Current.State), "osd: the step that runs is known");
            T.Eq(0, TsClassic.RunsUnseen(v), "osd: it is in progress by its own state, and not counted twice");
            // 3.1.5: the pill says Now, as the row of the new layout does (it said Installing in the classic layout only).
            T.Check((TsWatch.NowText(v, v.Current) ?? "").StartsWith(TsWatch.NowChip, StringComparison.Ordinal), "osd: its pill says Now");
            Phase p = layout.ViewOf(v.Current);
            TsPhase c = TsClassic.Of(v, p, now);
            T.Check(c != null && c.HasCurrent && c.Started, "osd: its phase runs");
            TimeSpan sum = TimeSpan.Zero;
            foreach (Item i in p.Items) { TimeSpan t; if (v.Took.TryGetValue(i, out t)) sum += t; }
            TimeSpan? own = ItemClock.RunningTime(v.Current, now);
            T.Check(own.HasValue && c.Time.HasValue && c.Time.Value == sum + own.Value, "osd: the time is its ended steps and the running step's own time");
            T.Check(c.Skipped > 0 && c.Done + c.Skipped == p.Done, "osd: a skipped step is not done: " + TsClassic.DoneText(c));
            T.Eq(p.State, TsClassic.StateOf(c, p), "osd: the phase keeps its state");
            int other = 0;
            foreach (Phase q in layout.Phases)
            {
                if (TsClassic.Of(v, q, now) != null) continue;
                other++;
            }
            T.Check(other > 0, "osd: the phases after the task sequence are counted as before");
        }
    }
}
