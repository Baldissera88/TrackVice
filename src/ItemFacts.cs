namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Text;

    public sealed class ItemFact
    {
        public string Label, Value;
    }

    // The facts under the title of the detail panel: started, ended, took, type, phase, source, id, exit code, tries.
    public static class ItemFacts
    {
        public const int MaxRows = 11;

        static void Add(List<ItemFact> l, string label, string value)
        {
            if (string.IsNullOrEmpty(value) || l.Count >= MaxRows) return;
            ItemFact f = new ItemFact();
            f.Label = label;
            f.Value = value;
            l.Add(f);
        }

        public static List<ItemFact> Of(Session s, Item i, DateTime nowUtc, string mode)
        {
            List<ItemFact> l = new List<ItemFact>();
            if (i == null) return l;
            bool final = States.IsFinal(i.State);
            DateTime? start = i.StartUtc;
            if (start.HasValue && !i.Expected) Add(l, "Started", Txt.Local(start.Value));
            DateTime? end = i.EndUtc ?? (final && i.LastUtc > DateTime.MinValue && start.HasValue ? (DateTime?)i.LastUtc : null);
            // A step of a task sequence known from status messages only says when it ended: its time is counted from the end
            // of the step before it.
            TsView ts = TsWatch.IsTsItem(i) ? TsWatch.Of(s, nowUtc) : null;
            bool tsStep = ts != null && ts.Has(i);
            if (!end.HasValue && tsStep) end = TsWatch.EndedAt(ts, i);
            if (end.HasValue) Add(l, "Ended", Txt.Local(end.Value));
            Add(l, TsOutcome.ClockInfo, i.Get(TsOutcome.ClockInfo));
            string time = ItemClock.ListTime(i, nowUtc);
            TimeSpan? tsTook = tsStep && ts.FromMessages ? TsWatch.TookOf(ts, i) : null;
            if (tsTook.HasValue) Add(l, "Took", Txt.Duration(tsTook) + " (since the step before it)");
            else if (!string.IsNullOrEmpty(time))
            {
                string label = final ? "Took" : (i.State == State.Pending || i.State == State.Unknown ? "Waiting for" : "Running for");
                Add(l, label, time);
            }
            Add(l, "Type", ExpectedApps.KindText(i));
            AppLayout layout = AppPlace.Of(s, nowUtc);
            string phase = null;
            if (layout.NotSeen.Contains(i)) phase = AppPlace.NotSeenName;
            else if (layout.Available.Contains(i)) phase = AppPlace.AvailableName;
            else
            {
                Phase vp = layout.ViewOf(i);
                if (vp != null) phase = vp.Name;
                else
                {
                    Phase p = string.IsNullOrEmpty(i.PhaseKey) || s == null ? null : s.FindPhase(i.PhaseKey);
                    if (p != null) phase = p.Name;
                }
            }
            Add(l, "Phase", phase);
            if (tsStep) Add(l, "In group", i.Get(TsWatch.PathKey));
            if (AppGroups.IsApp(i))
            {
                string target = layout.Target.ContainsKey(i) ? layout.Target[i] : null;
                string word = AppPlace.SourceOf(s, i), from = AppPlace.SourceText(word);
                if (target != null && from != null) Add(l, "Assigned to", target + " (from " + from + ")");
                if (layout.AfterSetup.Contains(i))
                {
                    Phase rp = layout.Real(layout.PhaseOf[i]);
                    string why = "Installed after " + (rp != null ? rp.Name : "setup") + " ended";
                    if (i.PhaseKey == Phases.AccountSetup) why += "; the ESP tracked it in Account setup";
                    Add(l, "Note", why);
                }
                foreach (KeyValuePair<Item, Item> d in layout.Duplicates)
                    if (d.Value == i) Add(l, "Also seen as", d.Key.DisplayName + " (" + States.Label(d.Key.State) + ", MDM registry)");
            }
            string log = null;
            string lf = i.LogFile;
            if (!string.IsNullOrEmpty(lf)) log = Txt.FileName(lf);
            string src = string.IsNullOrEmpty(i.Origin) ? log : (string.IsNullOrEmpty(log) ? i.Origin : i.Origin + " \u00b7 " + log);
            Add(l, "Source", src);
            string id = i.Get("ID");
            if (string.IsNullOrEmpty(id) && !string.IsNullOrEmpty(i.Key) && i.Key.Length > 8)
            {
                Guid g;
                if (Guid.TryParse(i.Key, out g)) id = i.Key;
            }
            Add(l, "ID", id);
            if (i.ExitCode.HasValue) Add(l, "Exit code", Errors.Short(i.ExitCode));
            if (i.Attempts != null && i.Attempts.Count > 1) Add(l, "Tries", i.Attempts.Count.ToString(CultureInfo.InvariantCulture));
            // A step that is only known from the task sequence has not been heard of.
            bool unheard = tsStep && !TsWatch.HasReported(i);
            if (i.LastUtc > DateTime.MinValue && !i.Expected && !unheard && (!final || !end.HasValue || i.LastUtc != end.Value))
                Add(l, DetailClock.LastLabel(mode), Txt.Ago(i.LastUtc, nowUtc));
            return l;
        }

        public static string AsText(List<ItemFact> f)
        {
            StringBuilder b = new StringBuilder();
            if (f != null) foreach (ItemFact x in f) b.Append(x.Label).Append(": ").Append(x.Value).Append("\r\n");
            return b.ToString();
        }
    }
}
