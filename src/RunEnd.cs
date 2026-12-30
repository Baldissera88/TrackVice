namespace TrackVice
{
    using System;
    using System.Collections.Generic;

    // When a deployment ended, for its time in the head card, the Compact window and the reports: one answer for all of
    // them. A deployment that is over stops its clock at the last thing that ended.
    public static class RunEnd
    {
        // A deployment with something left that has said nothing for this long is not going on any more.
        public static readonly TimeSpan NoNews = TimeSpan.FromHours(24);

        static bool Waits(Item i)
        {
            return !i.Expected && (i.State == State.Pending || i.State == State.Unknown);
        }

        // Nothing runs, and nothing that waits will still come: something failed and stopped it, the task sequence has a
        // result (its own steps wait for nothing after that), or everything is done.
        public static bool Over(Session s)
        {
            if (s == null || s.Items.Count == 0 || s.CountActive > 0) return false;
            if (TsOutcome.HasFailure(s)) return true;
            if (TsOutcome.Between(s)) return false;
            bool result = TsOutcome.Succeeded(s);
            foreach (Item i in s.Items)
                if (Waits(i) && !(result && (i.PhaseKey ?? "").StartsWith("ts:", StringComparison.Ordinal))) return false;
            return true;
        }

        // It is not over, and it has said nothing for a day: it stopped being followed, or it will not finish.
        public static bool Left(Session s, DateTime nowUtc)
        {
            if (s == null || s.Items.Count == 0 || Over(s)) return false;
            DateTime last = DateTime.MinValue;
            foreach (Item i in s.Items) if (!i.Expected && i.LastUtc > last) last = i.LastUtc;
            return last.Year > 2000 && nowUtc - last > NoNews;
        }

        // Policies and profiles are applied again for as long as the device lives, and a restart next week is not part of the
        // deployment: they set the end only when there is nothing else. The same items Statistics times.
        static bool Times(Item i)
        {
            return !i.Expected && i.Kind != Kinds.Policy && i.Kind != Kinds.Profile && i.Kind != Kinds.Restart && i.PhaseKey != Phases.Restarts && i.PhaseKey != Phases.Policies;
        }

        // The end of the last thing that ended or was heard of, or null.
        public static DateTime? LastUtc(Session s)
        {
            DateTime? a = null, b = null;
            if (s == null) return null;
            foreach (Item i in s.Items)
            {
                if (i.Expected) continue;
                DateTime start = GanttLayout.BarStart(i), e = i.EndUtc ?? i.LastUtc;
                if (e < start) e = start;
                if (e.Year <= 2000) continue;
                if (b == null || e > b.Value) b = e;
                if (Times(i) && (a == null || e > a.Value)) a = e;
            }
            return a ?? b;
        }

        // The end of a deployment that is over or left, else now.
        public static DateTime Of(Session s, DateTime nowUtc)
        {
            if (!Over(s) && !Left(s, nowUtc)) return nowUtc;
            DateTime? l = LastUtc(s);
            return l.HasValue && l.Value < nowUtc ? l.Value : nowUtc;
        }
    }
}
