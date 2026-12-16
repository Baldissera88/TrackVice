namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Runtime.CompilerServices;

    // Compares what the sources said about an item and gives it one verdict. Runs in Finder.Run before the findings are made,
    // on the agent and again in the app. It decides from the attempts, events and Info of an item and never from the state it
    // set itself: the state it moved is put back first, so a second run gives the same result.
    public static class Reconciler
    {
        // What Set changed on an item, to put it back before the next pass.
        sealed class Moved
        {
            public State From, To;
            public int? Percent;
            public long? ExitCode;
        }

        static readonly ConditionalWeakTable<Item, Moved> moved = new ConditionalWeakTable<Item, Moved>();

        public static void Apply(Session s, DateTime nowUtc, List<Finding> list)
        {
            if (s == null) return;
            foreach (Item i in s.Items)
            {
                Restore(i);
                i.Verdict = null;
            }
            foreach (Item i in s.Items)
            {
                Verdict v = null;
                try { v = For(s, i, nowUtc); }
                catch (Exception) { v = null; }
                if (v == null) continue;
                Set(i, v);
                if (list != null) AddFinding(s, i, v, list);
            }
        }

        // The state before the last pass moved it, when nothing else has changed it since.
        static void Restore(Item i)
        {
            Moved m;
            if (!moved.TryGetValue(i, out m)) return;
            moved.Remove(i);
            if (i.State != m.To) return;
            i.State = m.From;
            i.Percent = m.Percent;
            i.ExitCode = m.ExitCode;
        }

        // The rule set of the item's kind, or null when no rule matches.
        public static Verdict For(Session s, Item i, DateTime nowUtc)
        {
            if (i == null) return null;
            switch (i.Kind)
            {
                case Kinds.Script:
                case RemediationKeys.Kind: return ScriptVerdict.Of(s, i, nowUtc);
                case Kinds.Office: return OfficeVerdict.Of(s, i, nowUtc);
                case Kinds.Win32App:
                case Kinds.StoreApp:
                case Kinds.MsiApp: return AppVerdict.Of(s, i, nowUtc);
                case Kinds.Restart: return RestartOver(s, i);
            }
            return null;
        }

        // A restart that never got its start of Windows, while the device has worked for a while after it: it is over. Without
        // this it runs for good, and the device never leaves Now. The time off stays as OffTime counts it.
        static Verdict RestartOver(Session s, Item i)
        {
            // Succeeded without an end: the agent closed it this way before it uploaded.
            if (!(States.IsActive(i.State) || i.State == State.Succeeded) || i.EndUtc.HasValue || !i.StartUtc.HasValue) return null;
            DateTime? back = OffTime.RunningAfter(s, i.StartUtc.Value);
            if (!back.HasValue) return null;
            Verdict v = new Verdict();
            v.Code = VerdictCodes.DoneWithNote;
            v.State = State.Succeeded;
            v.Chip = "Done";
            v.Sub = "finished: success \u00b7 note";
            v.Level = WatchHead.Good;
            v.What = "Windows was asked to restart at " + Txt.LocalTime(i.StartUtc.Value) + ". No start of Windows was logged after it, but the device was working again at " + Txt.LocalTime(back.Value) + ".";
            v.Why = "The restart may not have happened, or the System event log did not keep its start.";
            v.Todo = "Nothing is needed on this device.";
            return v;
        }

        // The moves a verdict may make: a proven success after a harmless report, an install that is only waited for, and an ESP
        // that is behind the source that owns the install. Nothing else changes a state.
        static bool Allowed(State from, State to)
        {
            if (from == State.Failed) return to == State.Succeeded;
            if (to == State.Pending) return States.IsActive(from);
            if (to == State.Succeeded) return States.IsActive(from) || from == State.Pending;
            return false;
        }

        // Applies a verdict to an item: the verdict itself, the state when the move is allowed, and the percent.
        public static void Set(Item i, Verdict v)
        {
            if (i == null || v == null) return;
            i.Verdict = v;
            State from = i.State;
            if (v.State != from && Allowed(from, v.State))
            {
                Moved m = new Moved();
                m.From = from;
                m.To = v.State;
                m.Percent = i.Percent;
                m.ExitCode = i.ExitCode;
                moved.Remove(i);
                moved.Add(i, m);
                i.State = v.State;
                if (v.State == State.Succeeded) i.ExitCode = SuccessExit(i);
            }
            if (i.State == State.Succeeded) i.Percent = 100;
            else if (!v.KeepPercent) i.Percent = null;
        }

        // The exit code of the newest attempt that succeeded, else 0.
        static long? SuccessExit(Item i)
        {
            for (int k = i.Attempts.Count - 1; k >= 0; k--)
                if (i.Attempts[k].State == State.Succeeded) return i.Attempts[k].ExitCode ?? 0;
            return 0;
        }

        // "Reported differently": what the sources said and why the item is not what the last one claimed. Items that stay
        // failed keep the finding the Finder makes for them; the agent's own script keeps its finding of ScriptRerun.
        static void AddFinding(Session s, Item i, Verdict v, List<Finding> list)
        {
            if (v.State == State.Failed) return;
            if (ScriptRerun.IsAgentRerun(s, i)) return;
            Finding f = new Finding();
            f.Kind = FindingKinds.Reconciled;
            f.Severity = v.Attention ? 1 : 0;
            f.ItemKey = i.Key;
            f.Title = i.DisplayName + (v.Code == VerdictCodes.WaitsForRestart ? " waits for a restart" : " was reported differently");
            f.Message = (v.What ?? "") + (string.IsNullOrEmpty(v.Why) ? "" : " " + v.Why);
            f.Hint = v.Todo;
            f.TimeUtc = i.EndUtc ?? i.LastUtc;
            f.Evidence = i.LastEvidence;
            list.Add(f);
        }
    }
}
