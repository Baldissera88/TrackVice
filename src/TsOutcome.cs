namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;

    // How a task sequence ended, by the word of the task sequence itself: its result decides about the run, not a single
    // step. A step with Continue on error that failed does not make a run fail that SCCM says succeeded. The step stays a
    // failed step in every list, and says that the task sequence went on.
    public static class TsOutcome
    {
        public const string ResultInfo = "Task sequence result", EndedInfo = "Task sequence ended", ContinueInfo = "Continue on error";
        // The words of a failed step the task sequence went past.
        public const string Chip = "Failed, went on";
        // Set on a step whose own time is wrong because the clock of the device was changed while it ran.
        public const string ClockInfo = "Time not known";

        public static bool Succeeded(Session s)
        {
            return s != null && (s.GetInfo(ResultInfo) ?? "").StartsWith("Succeeded", StringComparison.Ordinal);
        }

        public static bool Failed(Session s)
        {
            return s != null && (s.GetInfo(ResultInfo) ?? "").StartsWith("Failed", StringComparison.Ordinal);
        }

        public static DateTime? EndedUtc(Session s)
        {
            DateTime t;
            string v = s == null ? null : s.GetInfo(EndedInfo);
            if (v != null && DateTime.TryParse(v, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out t)) return t;
            return null;
        }

        // Between two steps of a task sequence read from smsts.log: a step was seen, none runs now, nothing failed that
        // stops it, and the log has no line that says the task sequence ended. That is no end: the next step, or a
        // restart with the next step after it, is what usually follows. It lasts as long as the agent's own rule waits
        // for a next step (TsAgent.QuietMinutes); after that a log without an end line is read as before.
        // A task sequence read from status messages has its own item for the whole run, and is not asked here.
        public static readonly TimeSpan BetweenFor = TimeSpan.FromMinutes(30);
        public const string BetweenText = "Waiting for the next step";

        public static bool Between(Session s, DateTime nowUtc)
        {
            if (s == null || Succeeded(s) || Failed(s)) return false;
            DateTime last = DateTime.MinValue;
            bool step = false;
            foreach (Item i in s.Items)
            {
                if (i.Key == SccmFeed.RunKey) return false;
                if (i.Expected || i.Kind != Kinds.Step || !IsTsPhase(i.PhaseKey)) continue;
                if (States.IsActive(i.State)) return false;
                step = true;
                DateTime t = i.EndUtc ?? i.LastUtc;
                if (t > last) last = t;
            }
            if (!step || Failing(s) > 0) return false;
            return nowUtc - last < BetweenFor;
        }

        public static bool Between(Session s)
        {
            return Between(s, DateTime.UtcNow);
        }

        // Something runs, or the task sequence is between two steps.
        public static bool Running(Session s, DateTime nowUtc)
        {
            return s != null && (s.CountActive > 0 || Between(s, nowUtc));
        }

        // The step that ended last, for "last: ..." between two steps.
        public static Item LastStep(Session s)
        {
            Item last = null;
            if (s != null)
                foreach (Item i in s.Items)
                {
                    if (i.Expected || i.Key == SccmFeed.RunKey || i.Kind != Kinds.Step || !IsTsPhase(i.PhaseKey)) continue;
                    if (last == null || (i.EndUtc ?? i.LastUtc) >= (last.EndUtc ?? last.LastUtc)) last = i;
                }
            return last;
        }

        static bool IsTsPhase(string key)
        {
            return key != null && key.StartsWith("ts:", StringComparison.OrdinalIgnoreCase);
        }

        // An application, package or update that the SCCM client installed while the task sequence ran: AppEnforce.log and
        // execmgr.log name it on their own, beside the step that installed it.
        static bool InRun(Session s, Item i)
        {
            if (i.PhaseKey != Phases.SccmApps && i.PhaseKey != Phases.SccmPackages && i.PhaseKey != Phases.SccmUpdates) return false;
            DateTime? to = EndedUtc(s);
            if (!to.HasValue) return false;
            DateTime end = i.EndUtc ?? i.StateUtc;
            if (end > to.Value) return false;
            foreach (Item x in s.Items)
                if (IsTsPhase(x.PhaseKey) && x.FirstUtc.Year > 2000 && x.FirstUtc <= (i.StartUtc ?? i.FirstUtc)) return true;
            return false;
        }

        // The item failed and the task sequence went on: the run succeeded all the same, or the step is known to have Continue
        // on error (its log line, or the task sequence as the site has it).
        public static bool WentOn(Session s, Item i)
        {
            if (s == null || i == null || i.State != State.Failed || i.Key == SccmFeed.RunKey) return false;
            bool ts = IsTsPhase(i.PhaseKey);
            if (ts && i.Get(ContinueInfo) != null) return true;
            return Succeeded(s) && (ts || InRun(s, i));
        }

        // The failed items that count as a failure of the deployment: without the steps the task sequence went past.
        public static int Failing(Session s)
        {
            int n = 0;
            if (s != null) foreach (Item i in s.Items) if (i.State == State.Failed && !WentOn(s, i)) n++;
            return n;
        }

        public static int Passed(Session s)
        {
            int n = 0;
            if (s != null) foreach (Item i in s.Items) if (WentOn(s, i)) n++;
            return n;
        }

        // Something failed that the deployment did not go past, or the task sequence says that it failed.
        public static bool HasFailure(Session s)
        {
            return Failed(s) || Failing(s) > 0;
        }

        // Done, or failed and passed: nothing more will happen to it, and it is no failure of the deployment.
        public static bool Settled(Session s, Item i)
        {
            return States.IsComplete(i.State) || WentOn(s, i);
        }

        public static int CountSettled(Session s)
        {
            return s == null ? 0 : s.CountComplete + Passed(s);
        }

        // "1 step failed and the task sequence went on", or "" when there is none.
        public static string PassedText(Session s)
        {
            int n = Passed(s);
            if (n == 0) return "";
            bool steps = true;
            foreach (Item i in s.Items) if (WentOn(s, i) && i.Kind != Kinds.Step) steps = false;
            string what = steps ? (n == 1 ? "step" : "steps") : (n == 1 ? "item" : "items");
            return n.ToString(CultureInfo.InvariantCulture) + " " + what + " failed and the task sequence went on";
        }

        // Puts the answer of WentOn on each item, for the texts that only have the item. Run after changes, with the finder.
        public static void Mark(Session s)
        {
            if (s != null) foreach (Item i in s.Items) i.WentOn = WentOn(s, i);
        }

        // Once the task sequence has a result no step of it still runs. A step can be left running when the clock of the device
        // was put back while it ran: its end then has an earlier time than its start, and the later start won. The end the
        // log has decides; without one, the result does. A step that began after the result belongs to a new run, and is left.
        public static void Close(Session s)
        {
            if (s == null || (!Succeeded(s) && !Failed(s))) return;
            DateTime? ended = EndedUtc(s);
            foreach (Item i in s.Items)
            {
                if (!IsTsPhase(i.PhaseKey) || i.Kind != Kinds.Step || i.Key == SccmFeed.RunKey || !States.IsActive(i.State)) continue;
                DateTime began = i.Current != null ? i.Current.StartUtc : i.StateUtc;
                TEvent end = null;
                int starts = 0;
                foreach (TEvent e in i.Events)
                {
                    if (States.IsActive(e.State)) starts++;
                    if ((e.State == State.Succeeded || e.State == State.Failed) && (end == null || e.TimeUtc >= end.TimeUtc)) end = e;
                }
                bool after = ended.HasValue && began > ended.Value;
                if (end != null && starts <= 1)
                {
                    i.State = end.State;
                    i.StateUtc = end.TimeUtc;
                    i.EndUtc = end.TimeUtc;
                    if (end.TimeUtc < began)
                    {
                        // Its start and its end were read from two different clocks.
                        i.StartUtc = null;
                        i.Set(ClockInfo, "The clock of the device was put back while this step ran");
                    }
                }
                else if (!after)
                {
                    i.State = Succeeded(s) ? State.Succeeded : State.Unknown;
                    if (ended.HasValue) { i.StateUtc = ended.Value; if (Succeeded(s)) i.EndUtc = ended.Value; }
                }
                else continue;
                if (i.State == State.Succeeded) i.Percent = 100;
                Attempt a = i.Current;
                if (a != null) { a.State = i.State; if (i.EndUtc.HasValue) a.EndUtc = i.EndUtc; }
            }
        }
    }
}
