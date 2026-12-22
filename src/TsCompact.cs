namespace TrackVice
{
    using System;
    using System.Globalization;

    // What the small Compact window says of a task sequence: the same step, numbers and time as the main window.
    public sealed class TsCompactLine
    {
        // The step the card shows.
        public Item Item;
        // The line above the name: "STEP 15 OF 38  ·  CONFIGURE WINDOWS".
        public string Phase;
        // "Probably now  ·  37 s" for the step that runs. Null: the usual words of the item's state.
        public string StateText;
        // The line under the state. Null: the last thing the item said.
        public string Last;
        // The step runs now, seen or worked out: the card shows it as running.
        public bool Running;
    }

    public static class TsCompact
    {
        const string Dot = "  \u00b7  ";

        // The card for a session with a task sequence, or null when the usual pick is right: no task sequence, or the task
        // sequence is over and something else is still installing.
        public static TsCompactLine Of(Session s, TsView v, DateTime nowUtc)
        {
            if (s == null || v == null || !v.Is || v.Steps.Count == 0) return null;
            TsCompactLine c = new TsCompactLine();
            if (v.Current != null)
            {
                Item i = v.Current;
                c.Item = i;
                c.Running = true;
                c.Phase = Head(TsWatch.StepOf(v), v, i);
                string time = TsWatch.ListTime(v, i, nowUtc);
                c.StateText = (v.Known ? TsWatch.NowChip : TsWatch.ProbablyChip) + (string.IsNullOrEmpty(time) ? "" : Dot + time);
                if (!v.Known) c.Last = "Next after the last step that reported";
                else if (!States.IsActive(i.State))
                {
                    int apps;
                    v.Apps.TryGetValue(i, out apps);
                    c.Last = "Installing its applications, " + apps.ToString(CultureInfo.InvariantCulture) + " done";
                }
                return c;
            }
            // Something that is no step still runs: the usual pick says it.
            foreach (Item i in s.Items) if (States.IsActive(i.State) && i != v.Run) return null;
            Item pick = null;
            foreach (Item i in v.Steps) if (i.State == State.Failed) { pick = i; break; }
            if (pick == null) pick = v.Last;
            if (pick == null) return null;
            c.Item = pick;
            c.Phase = Head(pick.State == State.Failed ? "Step " + Ordinal(v, pick).ToString(CultureInfo.InvariantCulture) + (v.HasPlan ? " of " + v.Total.ToString(CultureInfo.InvariantCulture) : "") : TsWatch.Short(v), v, pick);
            if (pick.State != State.Failed && !v.Ended) c.Last = "The last step that reported";
            return c;
        }

        static string Head(string lead, TsView v, Item i)
        {
            TsGroup g;
            string name = v.GroupOf.TryGetValue(i, out g) && g != null ? g.Name : null;
            string t = string.IsNullOrEmpty(name) ? lead : lead + Dot + name;
            return t.ToUpperInvariant();
        }

        // The number of a step as the headline counts: skipped steps have none.
        public static int Ordinal(TsView v, Item step)
        {
            int n = 0;
            foreach (Item i in v.Steps)
            {
                bool skipped = i.State == State.Skipped || i.State == State.NotApplicable;
                if (!skipped) n++;
                if (i == step) return Math.Max(1, n);
            }
            return Math.Max(1, n);
        }

        // "CONFIGURE WINDOWS  ·  1 OF 6": the phase line of an item that is no pick of Of, counted without skipped steps
        // when the phase holds steps of the task sequence.
        public static string PhaseLine(TsView v, Phase ph, DateTime nowUtc)
        {
            if (ph == null) return "";
            TsPhase tp = TsClassic.Of(v, ph, nowUtc);
            string count = tp != null ? TsClassic.CountText(tp) : ph.Done.ToString(CultureInfo.InvariantCulture) + " of " + ph.Items.Count.ToString(CultureInfo.InvariantCulture);
            return ph.Name.ToUpperInvariant() + Dot + count;
        }

        // The share of a phase that is done, for its segment of the strip: the bar of the main window for a phase of the
        // task sequence.
        public static float Fraction(TsView v, Phase ph, DateTime nowUtc)
        {
            TsPhase tp = TsClassic.Of(v, ph, nowUtc);
            if (tp != null) return (float)tp.Progress;
            return ph.Items.Count == 0 ? 0f : (float)ph.Done / ph.Items.Count;
        }

        // The last line of the window. A session that is only a task sequence counts its steps as the status bar does
        // ("14 of 38 steps done, 7 skipped."); null for any other, which counts its items.
        public static string Counts(Session s, TsView v, AppLayout layout, bool stopped)
        {
            if (!WatchSummary.OnlyTs(s, v, layout)) return null;
            return TsWatch.CountsShort(v, stopped);
        }
    }
}
