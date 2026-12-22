namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;

    // 3.1.5: what was left of the task sequence in Watch. The Compact window tells the story of the main window, the
    // classic list hides the skipped steps behind one line, a step that is seen running says Now everywhere, and a group
    // with nothing to count never says 0/0.
    public static class V315FixTsTests
    {
        public static void Run()
        {
            CompactProbably();
            CompactKnown();
            CompactEnded();
            CompactOther();
            ClassicHidden();
            NowPill();
            EmptyCell();
            UnreportedWords();
            AppsUnderStep();
        }

        static Session Long(DateTime now, double ahead)
        {
            DemoSccm site = new DemoSccm(now, true);
            site.Ahead = ahead;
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

        static Session Device(DateTime now, string device)
        {
            DemoSccm site = new DemoSccm(now, true);
            SccmCatalog c = new SccmCatalog(site, "CM01.contoso.com");
            foreach (RemoteDeployment d in c.List(now.AddDays(-30)))
            {
                if (d.Device != device) continue;
                TsReader.ClearCache();
                Engine e = Engine.ForRemote(c.Open(d), d);
                e.Apply(e.Poll());
                return e.S;
            }
            return null;
        }

        static Item Named(Session s, string name)
        {
            foreach (Item i in s.Items) if (i.Name == name || (i.Name != null && i.Name.StartsWith(name + " (", StringComparison.Ordinal))) return i;
            return null;
        }

        // The run of the demo, read from status messages: the step is worked out, and the small window says so.
        static void CompactProbably()
        {
            DateTime now = DateTime.UtcNow;
            Session s = Long(now, 0);
            TsView v = TsWatch.Of(s, now);
            TsCompactLine c = TsCompact.Of(s, v, now);
            T.Check(c != null && c.Item == v.Current && c.Running, "compact: the step that probably runs is the one it shows");
            if (c == null) return;
            T.Eq(DemoSccm.LongNow, c.Item.Name, "compact: the step of the main window");
            T.Eq((TsWatch.StepOf(v) + "  \u00b7  Configure Windows").ToUpperInvariant(), c.Phase, "compact: step N of M and the group, not a count of a phase");
            T.Check(c.Phase.StartsWith("STEP 15 OF 38", StringComparison.Ordinal), "compact: counted without the skipped steps: " + c.Phase);
            T.Check(c.StateText.StartsWith(TsWatch.ProbablyChip, StringComparison.Ordinal), "compact: it says Probably now: " + c.StateText);
            string time = TsWatch.ListTime(v, v.Current, now);
            T.Check(time.Length > 0 && c.StateText.EndsWith(time, StringComparison.Ordinal), "compact: with the time of the list: " + c.StateText);
            T.Check(!string.IsNullOrEmpty(c.Last), "compact: and why it is only probable");
            T.Check(c.Item != v.Run, "compact: never the item that stands for the whole run");
            AppLayout layout = AppPlace.Of(s, now);
            T.Eq(TsWatch.CountsShort(v, false), TsCompact.Counts(s, v, layout, false), "compact: the last line is the status bar's");
            T.Eq("14 of 38 steps done, 7 skipped.", TsCompact.Counts(s, v, layout, false), "compact: 14 of 38, not 21 done");
            // The phase line of any other item of the session counts as the strip of the main window.
            Phase ph = layout.ViewOf(v.Current);
            TsPhase tp = TsClassic.Of(v, ph, now);
            T.Eq(ph.Name.ToUpperInvariant() + "  \u00b7  " + TsClassic.CountText(tp), TsCompact.PhaseLine(v, ph, now), "compact: a phase counts without its skipped steps");
            T.Check(Math.Abs(TsCompact.Fraction(v, ph, now) - tp.Progress) < 0.0001, "compact: its segment is the bar of the main window");
        }

        // Read by the agent from smsts.log: the step is seen running.
        static void CompactKnown()
        {
            Engine e = Engine.ForDemo("osd");
            e.Apply(e.DemoTo(12 * 60));
            DateTime now = e.Now;
            TsView v = TsWatch.Of(e.S, now);
            T.Check(v.Is && v.Current != null && v.Known, "compact, agent: a step is seen running");
            TsCompactLine c = TsCompact.Of(e.S, v, now);
            T.Check(c != null && c.Item == v.Current && c.Running, "compact, agent: it is the one shown");
            if (c == null) return;
            T.Check(c.StateText.StartsWith(TsWatch.NowChip, StringComparison.Ordinal) && !c.StateText.StartsWith(TsWatch.ProbablyChip, StringComparison.Ordinal), "compact, agent: it says Now: " + c.StateText);
            T.Check(c.Phase.StartsWith(TsWatch.StepOf(v).ToUpperInvariant(), StringComparison.Ordinal), "compact, agent: with its number: " + c.Phase);
            T.Check(c.Last == null, "compact, agent: the last line of the step itself stays");
        }

        // A run that failed, and one that finished.
        static void CompactEnded()
        {
            DateTime now = DateTime.UtcNow;
            Session s = Device(now, "CONTOSO-PC117");
            T.Check(s != null, "compact, failed: the failed run of the demo");
            if (s == null) return;
            TsView v = TsWatch.Of(s, now);
            TsCompactLine c = TsCompact.Of(s, v, now);
            T.Check(c != null && c.Item != null && c.Item.State == State.Failed && !c.Running, "compact, failed: the step that failed");
            if (c != null)
            {
                T.Check(c.Item != v.Run, "compact, failed: not the whole task sequence");
                T.Eq("STEP " + TsCompact.Ordinal(v, c.Item) + " OF " + v.Total + "  \u00b7  APPLICATIONS", c.Phase, "compact, failed: where it stopped");
                T.Check(c.StateText == null, "compact, failed: the state and the error are the item's own");
            }
            T.Eq(TsWatch.CountsShort(v, true), TsCompact.Counts(s, v, AppPlace.Of(s, now), true), "compact, failed: the counts of the status bar");

            Session done = Device(now, "CONTOSO-PC109");
            T.Check(done != null, "compact, done: the finished run of the demo");
            if (done == null) return;
            TsView dv = TsWatch.Of(done, now);
            TsCompactLine dc = TsCompact.Of(done, dv, now);
            T.Check(dc != null && dc.Item == dv.Last && !dc.Running, "compact, done: the last step that ran");
            if (dc != null) T.Check(dc.Phase.IndexOf("0 OF", StringComparison.Ordinal) < 0 && dc.Phase.StartsWith("10 STEPS DONE", StringComparison.Ordinal), "compact, done: no count of a phase: " + dc.Phase);
        }

        // Nothing changes for a session without a task sequence.
        static void CompactOther()
        {
            Engine e = Engine.ForDemo("autopilot");
            e.Apply(e.DemoTo(20 * 60));
            DateTime now = e.Now;
            TsView v = TsWatch.Of(e.S, now);
            T.Check(TsCompact.Of(e.S, v, now) == null, "compact, autopilot: the usual pick");
            T.Check(TsCompact.Counts(e.S, v, AppPlace.Of(e.S, now), false) == null, "compact, autopilot: the usual counts");
            foreach (Phase p in e.S.OrderedPhases)
            {
                T.Eq(p.Name.ToUpperInvariant() + "  \u00b7  " + p.Done + " of " + p.Items.Count, TsCompact.PhaseLine(v, p, now), "compact, autopilot: the phase line as before: " + p.Name);
                float f = p.Items.Count == 0 ? 0f : (float)p.Done / p.Items.Count;
                T.Check(Math.Abs(TsCompact.Fraction(v, p, now) - f) < 0.0001, "compact, autopilot: the segment as before: " + p.Name);
            }
            T.Check(TsCompact.Of(null, v, now) == null && TsCompact.Of(e.S, null, now) == null, "compact: nothing to show is no error");
        }

        // The classic list: the rows are the steps the tile counts, and one line per phase says how many are hidden.
        static void ClassicHidden()
        {
            DateTime now = DateTime.UtcNow;
            Session s = Long(now, 60);
            TsView v = TsWatch.Of(s, now);
            AppLayout layout = AppPlace.Of(s, now);
            int rows = 0, hiddenAll = 0, all = 0, unreported = 0, stepRows = 0;
            foreach (Phase p in layout.Phases)
            {
                int hidden;
                List<Item> shown = TsClassic.Shown(v, p.Items, false, out hidden);
                rows += shown.Count;
                hiddenAll += hidden;
                all += p.Items.Count;
                foreach (Item i in shown)
                {
                    if (i.Kind == Kinds.Step && v.Has(i)) stepRows++;
                    T.Check(!TsWatch.KnownSkipped(i), "classic list: no row for a step that is known skipped: " + i.Name);
                    if (TsWatch.Unreported(i)) unreported++;
                }
                foreach (Item i in p.Items)
                    if (i.State == State.Failed || TsWatch.Unreported(i)) T.Check(shown.Contains(i), "classic list: failed and Not reported steps stay rows: " + i.Name);
                int none;
                List<Item> asked = TsClassic.Shown(v, p.Items, true, out none);
                T.Check(asked.Count == p.Items.Count && none == 0, "classic list: Show skipped shows every step of " + p.Name);
                TsPhase tp = TsClassic.Of(v, p, now);
                if (tp != null) T.Eq(tp.Skipped - tp.Unreported, hidden, "classic list: the line counts the skipped steps of the header: " + p.Name);
            }
            T.Eq(9, hiddenAll, "classic list: nine skipped steps are behind the lines");
            T.Eq(2, unreported, "classic list: the two the run went past are rows");
            T.Eq(all - hiddenAll, rows, "classic list: nothing else is left out");
            T.Eq(v.Total + v.UnreportedSteps, stepRows, "classic list: the step rows are the steps the tile counts, and the Not reported ones");
            T.Check(rows > stepRows, "classic list: the applications a step installed stay rows");
            T.Eq(hiddenAll, TsClassic.HiddenSteps(v), "classic list: Hide skipped is offered for the same steps");
            T.Eq("2 skipped steps hidden", TsWatch.HiddenText(2), "classic list: the words of the new layout");

            // A session without a task sequence loses no row.
            Engine e = Engine.ForDemo("autopilot");
            e.Apply(e.DemoTo(20 * 60));
            TsView av = TsWatch.Of(e.S, e.Now);
            foreach (Phase p in e.S.OrderedPhases)
            {
                int hidden;
                T.Check(TsClassic.Shown(av, p.Items, false, out hidden).Count == p.Items.Count && hidden == 0, "classic list, autopilot: every row stays: " + p.Name);
                T.Check(TsClassic.Shown(null, p.Items, false, out hidden).Count == p.Items.Count, "classic list: no task sequence, no change");
            }
            T.Eq(0, TsClassic.HiddenSteps(av), "classic list, autopilot: no line");
            int h0;
            T.Eq(0, TsClassic.Shown(v, null, false, out h0).Count, "classic list: no items is no error");
        }

        // The pill of the classic list and its details.
        static void NowPill()
        {
            Engine e = Engine.ForDemo("osd");
            e.Apply(e.DemoTo(12 * 60));
            TsView v = TsWatch.Of(e.S, e.Now);
            T.Check(v.Current != null && v.Known && States.IsActive(v.Current.State), "pill: the agent sees the step run");
            string pill = TsWatch.NowText(v, v.Current);
            T.Check(pill != null && pill.StartsWith(TsWatch.NowChip, StringComparison.Ordinal) && pill != TsWatch.ProbablyChip, "pill: it says Now: " + pill);
            WatchHead.ItemRow row = TsWatch.Row(v, v.Current, e.Now, AppPlace.Of(e.S, e.Now));
            T.Eq(row.Chip, pill, "pill: the same words as its row in the new layout");
            foreach (Item i in v.Steps) if (i != v.Current) T.Check(TsWatch.NowText(v, i) == null, "pill: no other step says it: " + i.Name);

            DateTime now = DateTime.UtcNow;
            Session s = Long(now, 0);
            TsView lv = TsWatch.Of(s, now);
            T.Eq(TsWatch.ProbablyChip, TsWatch.NowText(lv, lv.Current), "pill: a step that is only worked out still says Probably now");
        }

        // A group whose steps all went by without a word: the cell of the strip says so.
        static void EmptyCell()
        {
            DateTime now = DateTime.UtcNow;
            Session s = Device(now, "CONTOSO-PC109");
            if (s == null) { T.Check(false, "cell: the finished run of the demo"); return; }
            List<WatchSummary.StripCell> cells = WatchSummary.Strip(s, now);
            WatchSummary.StripCell finish = null;
            foreach (WatchSummary.StripCell c in cells)
            {
                T.Check(c.Count != "0/0", "cell: no cell says 0/0: " + c.Name);
                if (c.Name == "Finish") finish = c;
            }
            T.Check(finish != null, "cell: the Finish group");
            if (finish == null) return;
            T.Eq("2 not reported", finish.Count, "cell: it says what its header in the list says");
            T.Eq("Finish, 2 not reported", finish.Tip, "cell: and so does its tip");
            foreach (WatchGroup g in WatchGroups.Build(s, now, false))
                if (g.Name == "Finish") T.Eq(finish.Count, g.Line, "cell: the same words as the group header");
            // A group with steps to count keeps its numbers.
            foreach (WatchSummary.StripCell c in cells) if (c.Name == "Updates") T.Eq("2/2", c.Count, "cell: a counted group is as before");
            // A failed run: the group that never started still counts what it had.
            Session f = Device(now, "CONTOSO-PC117");
            if (f != null) foreach (WatchSummary.StripCell c in WatchSummary.Strip(f, now)) if (c.Name == "Finish") T.Eq("0/2", c.Count, "cell: steps that did not run are counted");
        }

        // The details of a step the run went past never say only "Skipped.": nothing says that it was skipped.
        static void UnreportedWords()
        {
            DateTime now = DateTime.UtcNow;
            Session s = Device(now, "CONTOSO-PC109");
            if (s == null) return;
            TsView v = TsWatch.Of(s, now);
            Item quiet = null, skipped = null;
            foreach (Item i in v.Steps)
            {
                if (TsWatch.Unreported(i) && quiet == null) quiet = i;
                if (TsWatch.KnownSkipped(i) && skipped == null) skipped = i;
            }
            T.Check(quiet != null, "words: a step that was not reported");
            if (quiet == null) return;
            WatchHead.Explain e = WatchHead.Of(s, quiet, now);
            T.Eq("Skipped.", e.What, "words: the usual words know only the state");
            T.Eq(TsWatch.UnreportedText, TsWatch.Explain(v, quiet, now, e.What), "words: the details say what is known");
            if (skipped != null) T.Check(TsWatch.Explain(v, skipped, now, WatchHead.Of(s, skipped, now).What) == null, "words: a step that reported that it was skipped keeps its words");
            T.Check(TsWatch.Explain(v, quiet, now, "It failed with 0x80070005.") == null, "words: the words of a finding stay");
        }

        // The classic layout: an application a step installed from its list stands right under that step, in the phase of
        // the step, and makes no phase of its own.
        static void AppsUnderStep()
        {
            DateTime now = DateTime.UtcNow;
            Session s = Long(now, 22);
            TsView v = TsWatch.Of(s, now);
            AppLayout layout = AppPlace.Of(s, now);
            Item step = Named(s, "Install Applications");
            T.Check(step != null && v.Apps.ContainsKey(step) && v.Apps[step] >= 2, "apps: the step has installed applications from its list");
            if (step == null) return;
            int apps = 0;
            foreach (Item i in s.Items)
            {
                if (i.Kind != Kinds.Application || !TsWatch.IsTsItem(i)) continue;
                apps++;
                Phase shown = layout.ViewOf(i);
                T.Check(shown != null && shown.Key == step.PhaseKey, "apps: " + i.Name + " is shown in the phase of its step");
                if (i.PhaseKey != step.PhaseKey) T.Check(TsWatch.StepOfApp(s, i) == step, "apps: " + i.Name + " belongs to the step that installed it");
            }
            T.Check(apps >= 2, "apps: the demo has them");
            Phase ph = layout.ViewOf(step);
            int at = ph.Items.IndexOf(step);
            for (int k = 1; k <= apps; k++)
                T.Check(at + k < ph.Items.Count && ph.Items[at + k].Kind == Kinds.Application, "apps: row " + k + " under the step is one of its applications");
            DateTime last = DateTime.MinValue;
            for (int k = 1; k <= apps && at + k < ph.Items.Count; k++)
            {
                DateTime t = ph.Items[at + k].LastUtc;
                T.Check(t >= last, "apps: in the order they were installed");
                last = t;
            }
            foreach (Phase p in layout.Phases)
            {
                bool onlyApps = p.Items.Count > 0;
                foreach (Item i in p.Items) if (i.Kind != Kinds.Application) onlyApps = false;
                T.Check(!onlyApps, "apps: no phase holds only applications of a step: " + p.Name);
            }
            // The counts of the phase are of its steps, as before.
            TsPhase tp = TsClassic.Of(v, ph, now);
            int steps = 0;
            foreach (Item i in ph.Items) if (i.Kind == Kinds.Step) steps++;
            T.Eq(steps - tp.Skipped, tp.Total, "apps: the phase still counts its steps only");
            // Nothing moves in a session without a task sequence, and nothing for a step.
            Engine e = Engine.ForDemo("autopilot");
            e.Apply(e.DemoTo(20 * 60));
            foreach (Item i in e.S.Items) T.Check(TsWatch.StepOfApp(e.S, i) == null, "apps, autopilot: no item moves: " + i.Name);
            T.Check(TsWatch.StepOfApp(s, step) == null && TsWatch.StepOfApp(null, step) == null && TsWatch.StepOfApp(s, null) == null, "apps: a step stays where it is");
        }
    }
}
