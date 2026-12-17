namespace TrackVice
{
    using System;
    using System.Collections.Generic;

    // The words of the head and the cells of the phase strip. No UI types: the controls only draw what this returns.
    public static class WatchSummary
    {
        public sealed class StripCell
        {
            public string Key, Name, Count, Tip;
            public int Level;
            // Required apps of this phase that the device has not shown.
            public int NotSeen;
            public double Percent;
            public bool Current;
        }

        const int NameMax = 40;

        // The phase that runs now: the first (in phase order) that is Installing, else the first with an item that is not done.
        public static Phase CurrentPhase(Session s)
        {
            return s == null ? null : CurrentPhase(s, AppPlace.Of(s, DateTime.UtcNow));
        }

        // The same on a layout: the phase is one of the layout's own (view) phases.
        public static Phase CurrentPhase(Session s, AppLayout l)
        {
            if (s == null || l == null) return null;
            foreach (Phase p in l.Phases) if (p.State == State.Installing) return p;
            foreach (Phase p in l.Phases) if (OpenItems(s, p).Count > 0) return p;
            return null;
        }

        static bool Counts(Session s, Item i, bool holds)
        {
            return !i.Expected || holds;
        }

        // The items of the phase that are not done: failed first, then active, then the rest. An expected app that has not
        // shown is left out when it does not hold the deployment open.
        public static List<Item> OpenItems(Session s, Phase p)
        {
            List<Item> l = new List<Item>();
            if (p == null) return l;
            bool holds = s != null && ExpectedApps.HoldsOpen(s);
            foreach (Item i in p.Items) if (Counts(s, i, holds) && !States.IsComplete(i.State) && i.State == State.Failed) l.Add(i);
            foreach (Item i in p.Items) if (Counts(s, i, holds) && !States.IsComplete(i.State) && States.IsActive(i.State)) l.Add(i);
            foreach (Item i in p.Items) if (Counts(s, i, holds) && !States.IsComplete(i.State) && i.State != State.Failed && !States.IsActive(i.State)) l.Add(i);
            return l;
        }

        static string Cut(string t)
        {
            if (t == null) return "";
            return t.Length <= NameMax ? t : t.Substring(0, NameMax - 1).TrimEnd() + "\u2026";
        }

        // "A, B" or "A, B and 3 more". Real items only; an ESP step is named only when nothing else is open. "" when nothing is open.
        public static string WaitingFor(Session s, Phase p, int max)
        {
            List<Item> open = new List<Item>();
            foreach (Item i in OpenItems(s, p)) if (i.State != State.Failed) open.Add(i);
            List<Item> real = new List<Item>();
            foreach (Item i in open) if (i.Kind != Kinds.Esp) real.Add(i);
            if (real.Count == 0) real = open;
            if (real.Count == 0 || max < 1) return "";
            int show = Math.Min(max, real.Count);
            List<string> names = new List<string>();
            for (int k = 0; k < show; k++) names.Add(Cut(ExpectedApps.TitleOf(real[k])));
            if (real.Count <= show) return string.Join(", ", names.ToArray());
            int more = real.Count - show;
            return string.Join(", ", names.ToArray()) + " and " + more + " more";
        }

        // "1 failed: A" or "2 failed: A, B" or "3 failed: A, B and 1 more". "" when nothing failed in the phase.
        public static string FailedPart(Session s, Phase p, int max)
        {
            List<Item> bad = new List<Item>();
            foreach (Item i in OpenItems(s, p)) if (i.State == State.Failed) bad.Add(i);
            if (bad.Count == 0 || max < 1) return "";
            int show = Math.Min(max, bad.Count);
            List<string> names = new List<string>();
            for (int k = 0; k < show; k++) names.Add(Cut(ExpectedApps.TitleOf(bad[k])));
            string t = bad.Count + " failed: " + string.Join(", ", names.ToArray());
            if (bad.Count > show) t += " and " + (bad.Count - show) + " more";
            return t;
        }

        // Every item of the phase, as the phase strip and the group header count them, so the three always agree.
        static void Count(Session s, Phase p, out int done, out int total)
        {
            done = p.Done;
            total = p.Items.Count;
        }

        // The title of the head while it runs: the phase, its count and what it waits for.
        public static string HeadTitle(Session s, State overall)
        {
            return HeadTitle(s, overall, 2, 2);
        }

        // The same with at most failMax failed and waitMax waiting names.
        public static string HeadTitle(Session s, State overall, int failMax, int waitMax)
        {
            if (overall != State.Installing) return WatchHead.Title(s, overall);
            Phase p = CurrentPhase(s);
            if (p == null)
            {
                foreach (Item i in s.Items) if (States.IsActive(i.State) && !i.Expected) return ExpectedApps.TitleOf(i);
                return "Deploying";
            }
            int done, total;
            Count(s, p, out done, out total);
            string t = p.Name + " \u00b7 " + done + " of " + total;
            string f = FailedPart(s, p, failMax);
            if (f.Length > 0) t += " \u00b7 " + f;
            string w = WaitingFor(s, p, waitMax);
            if (w.Length > 0) t += " \u00b7 waiting for: " + w;
            return t;
        }

        // The head title in at most maxLines lines: two waiting names, then one ("A and 3 more"), then one failed name, then
        // cut with an ellipsis. lines tells how many lines a text takes.
        public static string FitTitle(Session s, State overall, Func<string, int> lines, int maxLines)
        {
            List<string> tries = new List<string>();
            if (overall == State.Installing && s != null)
            {
                tries.Add(HeadTitle(s, overall, 2, 2));
                tries.Add(HeadTitle(s, overall, 2, 1));
                tries.Add(HeadTitle(s, overall, 1, 1));
            }
            else tries.Add(WatchHead.Title(s, overall));
            return FitLines(tries, lines, maxLines);
        }

        // The first text that fits in maxLines lines, else the last one cut with an ellipsis.
        public static string FitLines(List<string> tries, Func<string, int> lines, int maxLines)
        {
            if (tries == null || tries.Count == 0) return "";
            foreach (string t in tries) if (string.IsNullOrEmpty(t) || lines(t) <= maxLines) return t;
            return RowFit.Ellipsis(tries[tries.Count - 1], maxLines, lines);
        }

        // The one line of the folded top: "96 % \u00b7 Account setup \u00b7 ~5 min left".
        public static string FoldLine(Session s, State overall, double progress, HeroText words, string elapsed)
        {
            if (s == null) return "Nothing to watch yet";
            string lead = words != null && words.Leads.Length > 0 ? words.Leads[words.Leads.Length - 1] : "";
            if (words != null && words.NoNumber)
            {
                string sw = words.StateWords ?? "";
                if (sw.Length == 0) return lead.Length > 0 ? lead : "No news yet";
                return lead.Length > 0 ? sw + " \u00b7 " + lead : sw;
            }
            string pct = (int)Math.Round(Math.Max(0, Math.Min(1, progress)) * 100) + " %";
            if (overall == State.Failed)
            {
                Item f = WatchHead.FirstFailed(s);
                return f != null ? "Failed \u00b7 " + Cut(ExpectedApps.TitleOf(f)) : "Failed";
            }
            if (overall == State.Succeeded) return string.IsNullOrEmpty(elapsed) ? "Done" : "Done \u00b7 " + elapsed;
            if (overall == State.Installing)
            {
                Phase p = CurrentPhase(s);
                string t = pct + " \u00b7 " + (p != null ? p.Name : HeadTitle(s, overall));
                if (lead.Length > 0) t += " \u00b7 " + lead;
                return t;
            }
            return pct + " \u00b7 " + WatchHead.Title(s, overall);
        }

        // One cell per phase, in phase order.
        public static List<StripCell> Strip(Session s, DateTime nowUtc)
        {
            List<StripCell> l = new List<StripCell>();
            if (s == null) return l;
            AppLayout layout = AppPlace.Of(s, nowUtc);
            Phase cur = CurrentPhase(s, layout);
            foreach (WatchHead.PhaseCard c in WatchHead.Phases(s, nowUtc, layout))
            {
                StripCell x = new StripCell();
                x.Key = c.Key;
                x.Name = c.Name;
                int sp = c.Sub.IndexOf(" \u00b7 ", StringComparison.Ordinal);
                string cnt = sp >= 0 ? c.Sub.Substring(0, sp) : c.Sub;
                int of = cnt.IndexOf(" of ", StringComparison.Ordinal);
                x.Count = of > 0 ? cnt.Substring(0, of) + "/" + cnt.Substring(of + 4) : cnt;
                x.Tip = c.Name + ", " + c.Sub;
                x.Level = c.Level;
                x.Percent = c.Percent;
                x.Current = cur != null && cur.Key == c.Key;
                x.NotSeen = layout.NotSeenIn(c.Key);
                l.Add(x);
            }
            return l;
        }

        // The widths of n cells in one row: equal, the rest to the last cell, never under min.
        public static int[] StripWidths(int n, int room, int gap, int min)
        {
            if (n <= 0) return new int[0];
            int w = Math.Max(min, (room - gap * (n - 1)) / n);
            int[] r = new int[n];
            for (int k = 0; k < n; k++) r[k] = w;
            int rest = room - (w * n + gap * (n - 1));
            if (rest > 0) r[n - 1] += rest;
            return r;
        }
    }
}
