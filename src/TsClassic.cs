namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;

    // What the classic layout says of one of its phases when the phase holds steps of a task sequence.
    public sealed class TsPhase
    {
        // Counted as the head counts: Total is without skipped steps, Done without skipped and failed ones.
        public int Done, Total, Failed, Skipped, Unreported;
        // The step that runs now is in this phase.
        public bool HasCurrent;
        // A step of the phase has ended, or runs.
        public bool Started;
        // It runs, and how many steps it has is not known: "4 done", and an empty bar.
        public bool NoTotal;
        // The time of the steps that ended, and of the one that runs so far. Null when nothing has started.
        public TimeSpan? Time;
        // The share of the counted steps that ended, with the running one counted in: the bar. Skipped steps are no part of it.
        public double Progress;
    }

    // The classic layout beside a task sequence: its phase strip, group headers, tiles and details count and time the
    // steps as TsWatch does for the new layout. A session without a task sequence gets null and zero here, and the
    // classic layout says what it always said.
    public static class TsClassic
    {
        // The counts and the time of a phase, or null when the phase has no step of the task sequence.
        public static TsPhase Of(TsView v, Phase p, DateTime nowUtc)
        {
            if (v == null || !v.Is || p == null) return null;
            TsPhase c = null;
            TimeSpan sum = TimeSpan.Zero;
            bool timed = false;
            double part = 0;
            foreach (Item i in p.Items)
            {
                if (i.Kind != Kinds.Step || !v.Has(i)) continue;
                if (c == null) c = new TsPhase();
                bool ended = States.IsFinal(i.State) || i.State == State.WaitingReboot;
                if (States.IsActive(i.State)) { part += i.Percent.HasValue ? Math.Min(99, Math.Max(0, i.Percent.Value)) / 100.0 * 0.9 : 0.35; c.Started = true; }
                else if (i == v.Current && !ended) part += 0.35;
                if (i.State == State.Failed) { c.Failed++; c.Started = true; }
                else if (i.State == State.Skipped || i.State == State.NotApplicable)
                {
                    c.Skipped++;
                    if (TsWatch.Unreported(i)) c.Unreported++;
                }
                else if (ended) { c.Done++; c.Started = true; }
                TimeSpan t;
                if (v.Took.TryGetValue(i, out t)) { sum += t; timed = true; }
                if (i != v.Current) continue;
                c.HasCurrent = true;
                c.Started = true;
                TimeSpan? soFar = SoFar(v, i, nowUtc);
                if (soFar.HasValue) { sum += soFar.Value; timed = true; }
            }
            if (c == null) return null;
            c.Total = 0;
            foreach (Item i in p.Items) if (i.Kind == Kinds.Step && v.Has(i)) c.Total++;
            c.Total -= c.Skipped;
            if (timed) c.Time = sum;
            c.NoTotal = c.HasCurrent && v.NoTotal;
            // A phase whose steps were all skipped is over.
            c.Progress = c.NoTotal ? 0 : c.Total > 0 ? Math.Min(1, (c.Done + c.Failed + part) / c.Total) : 1;
            return c;
        }

        // How long the step that runs now has run: its own time when the source saw it start, else the time since the
        // last step reported.
        static TimeSpan? SoFar(TsView v, Item i, DateTime nowUtc)
        {
            if (v.Known && !v.FromMessages)
            {
                TimeSpan? own = ItemClock.RunningTime(i, nowUtc);
                if (own.HasValue) return own;
            }
            if (v.LastReportUtc.HasValue && nowUtc > v.LastReportUtc.Value) return nowUtc - v.LastReportUtc.Value;
            return null;
        }

        // "1 of 6": the count of the phase strip.
        public static string CountText(TsPhase c)
        {
            if (c.Total == 0 && c.Skipped > 0) return TsWatch.SkippedTail(c.Skipped, c.Unreported).Substring(2);
            if (c.NoTotal) return c.Done.ToString(CultureInfo.InvariantCulture) + " done";
            return c.Done.ToString(CultureInfo.InvariantCulture) + " of " + c.Total.ToString(CultureInfo.InvariantCulture);
        }

        // "1 of 6 done, 1 skipped": the count of a group header, as the new layout's header says it.
        public static string DoneText(TsPhase c)
        {
            if (c.Total == 0 && c.Skipped > 0) return CountText(c);
            return CountText(c) + (c.NoTotal ? "" : " done") + TsWatch.SkippedTail(c.Skipped, c.Unreported);
        }

        // The state of the phase for its pill and its icon: the phase with the step that probably runs is in progress,
        // not waiting.
        public static State StateOf(TsPhase c, Phase p)
        {
            State st = p.State;
            if (c != null && c.HasCurrent && (st == State.Pending || st == State.Unknown)) return State.Installing;
            return st;
        }

        // The step that runs now while its own state still says waiting: 1 when there is one. The In progress tile counts
        // it, and the Waiting tile does not.
        public static int RunsUnseen(TsView v)
        {
            return IsRunsUnseen(v, v != null ? v.Current : null) ? 1 : 0;
        }

        public static bool IsRunsUnseen(TsView v, Item i)
        {
            if (v == null || i == null || i != v.Current) return false;
            return i.State == State.Pending || i.State == State.Unknown;
        }

        // The rows of a phase in the classic list. The steps that are known to be skipped are left out unless they were asked
        // for (the Show skipped line, the same choice as in the new layout), and hidden says how many. A failed step, a step
        // the run went past without a status message ("Not reported") and anything that is no step of the task sequence
        // stay rows.
        public static List<Item> Shown(TsView v, IList<Item> items, bool showSkipped, out int hidden)
        {
            hidden = 0;
            List<Item> l = new List<Item>();
            if (items == null) return l;
            foreach (Item i in items)
            {
                if (!showSkipped && IsHiddenStep(v, i)) { hidden++; continue; }
                l.Add(i);
            }
            return l;
        }

        static bool IsHiddenStep(TsView v, Item i)
        {
            return v != null && v.Is && i != null && i.Kind == Kinds.Step && v.Has(i) && TsWatch.KnownSkipped(i);
        }

        // How many steps the Show skipped line stands for in the whole task sequence: none, and the list has no such line.
        public static int HiddenSteps(TsView v)
        {
            if (v == null || !v.Is) return 0;
            int n = 0;
            foreach (Item i in v.Steps) if (IsHiddenStep(v, i)) n++;
            return n;
        }

        // The tiles' filters: what In progress and Waiting show.
        public static bool IsInProgress(TsView v, Item i)
        {
            return i != null && (States.IsActive(i.State) || IsRunsUnseen(v, i));
        }

        public static bool IsWaiting(TsView v, Item i)
        {
            return i != null && (i.State == State.Pending || i.State == State.Unknown) && !IsRunsUnseen(v, i);
        }

        // The Failed tile: the item that stands for the whole run is no row when a step of it failed (TsWatch.HidesRun),
        // so it is not counted beside that step.
        public static int FailedCount(Session s)
        {
            if (s == null) return 0;
            int n = s.Count(State.Failed);
            Item run = TsWatch.HidesRun(s) ? s.Find(SccmFeed.RunKey) : null;
            return run != null && run.State == State.Failed ? Math.Max(0, n - 1) : n;
        }

        // The first tile and the Progress tab. A session that is only a task sequence counts its steps as the status bar
        // does, without the skipped ones ("Steps", 38); any other counts the items the list shows ("Items", 45).
        public static string TileLabel(Session s, TsView v, AppLayout layout)
        {
            return WatchSummary.OnlyTs(s, v, layout) ? "Steps" : "Items";
        }

        public static int TileCount(Session s, TsView v, AppLayout layout)
        {
            return WatchSummary.OnlyTs(s, v, layout) ? v.Total : ItemCounts.Of(s, layout).Total;
        }
    }
}
