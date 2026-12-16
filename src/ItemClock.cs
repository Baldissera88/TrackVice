namespace TrackVice
{
    using System;
    using System.Globalization;

    // The running and waiting times and the percent of an item, worked out at render time. The only place the lists, the head
    // card and the details ask for the words of an item's time, so they agree.
    public static class ItemClock
    {
        // A running time under this, for an item that started more than MinWall ago, is a bad off span: the wall time shows.
        static readonly TimeSpan MinWall = TimeSpan.FromSeconds(60);

        // How long an item that is active has run, without the time the device was off. Never 0 s for an item that has run for
        // minutes: when the time off swallows all of it, the time on the wall clock shows.
        public static TimeSpan? RunningTime(Item i, DateTime nowUtc)
        {
            if (i == null) return null;
            TimeSpan? d = i.Duration(nowUtc);
            if (!d.HasValue || !i.StartUtc.HasValue || i.Kind == Kinds.Restart) return d;
            DateTime end = i.EndUtc ?? (States.IsFinal(i.State) ? i.LastUtc : nowUtc);
            TimeSpan wall = end - i.StartUtc.Value;
            if (d.Value < TimeSpan.FromSeconds(1) && wall > MinWall) return wall;
            return d;
        }

        // "2 min", "11 h 02 min": how long an item has run or took. Null when it has no start.
        public static string Running(Item i, DateTime nowUtc)
        {
            TimeSpan? d = RunningTime(i, nowUtc);
            return d.HasValue ? Txt.DurationShort(d) : null;
        }

        // The same with seconds: "3 min 12 s".
        public static string RunningLong(Item i, DateTime nowUtc)
        {
            TimeSpan? d = RunningTime(i, nowUtc);
            return d.HasValue ? Txt.Duration(d) : null;
        }

        // When an item that waits began to wait: what the verdict says, else its last attempt, else its start.
        public static DateTime? WaitingSince(Item i, Verdict v)
        {
            if (i == null || i.Expected) return null;
            if (v != null && v.WaitingSinceUtc.HasValue) return v.WaitingSinceUtc;
            Attempt a = i.Current;
            if (a != null) return a.StartUtc;
            if (i.StartUtc.HasValue) return i.StartUtc;
            return v != null && i.FirstUtc > DateTime.MinValue ? (DateTime?)i.FirstUtc : null;
        }

        // How long an item has waited, on the wall clock: the time is how long someone has waited, off or not.
        public static TimeSpan? WaitingFor(Item i, Verdict v, DateTime nowUtc)
        {
            if (i == null || i.State != State.Pending && i.State != State.Unknown) return null;
            DateTime? since = WaitingSince(i, v);
            if (!since.HasValue || nowUtc <= since.Value) return null;
            return nowUtc - since.Value;
        }

        // "waiting 11 h 02 min", or "waiting 11 h 02 min (device off 33 min of it)". Null for an item that does not wait, or
        // has nothing to count from.
        public static string Waiting(Item i, Verdict v, DateTime nowUtc)
        {
            TimeSpan? wait = WaitingFor(i, v, nowUtc);
            if (!wait.HasValue) return null;
            string t = "waiting " + Txt.DurationShort(wait);
            if (i.Off != null)
            {
                TimeSpan off = i.Off.Within(nowUtc - wait.Value, nowUtc);
                if (off >= TimeSpan.FromMinutes(1)) t += " (device off " + Txt.DurationShort(off) + " of it)";
            }
            return t;
        }

        // Only an item with a verdict or a start of its own counts its waiting.
        static bool Counts(Item i)
        {
            return i.Verdict != null || i.StartUtc.HasValue;
        }

        // The time of an item for a list cell, short: how long it ran or took, how long it waits, or null.
        public static string TimeText(Item i, DateTime nowUtc)
        {
            if (i == null || i.Expected) return null;
            if (i.State == State.Pending || i.State == State.Unknown)
            {
                TimeSpan? w = Counts(i) ? WaitingFor(i, i.Verdict, nowUtc) : null;
                return w.HasValue ? Txt.DurationShort(w) : null;
            }
            return Running(i, nowUtc);
        }

        // The same with seconds, for the lists of the classic layout: "3 min 12 s". Empty when there is nothing to show.
        public static string ListTime(Item i, DateTime nowUtc)
        {
            if (i == null || i.Expected) return "";
            if (i.State == State.Pending || i.State == State.Unknown)
            {
                TimeSpan? w = Counts(i) ? WaitingFor(i, i.Verdict, nowUtc) : null;
                return w.HasValue ? Txt.Duration(w) : "";
            }
            return RunningLong(i, nowUtc) ?? "";
        }

        // Progress is shown for a download, and for an install that is under way. Never with a verdict, and never 100 % for an
        // item that is not complete: a figure that stays at 100 for hours is not progress.
        public static bool ShowPercent(Item i)
        {
            if (i == null || !i.Percent.HasValue || i.Verdict != null) return false;
            int p = i.Percent.Value;
            return (i.State == State.Downloading || i.State == State.Installing) && p > 0 && p < 100;
        }

        // " 42 %" for the chip and the lists, or "".
        public static string ChipPercent(Item i)
        {
            return ShowPercent(i) ? i.Percent.Value.ToString(CultureInfo.InvariantCulture) + " %" : "";
        }
    }
}
