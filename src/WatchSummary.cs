namespace TrackVice
{
    using System;
    using System.Globalization;
    using System.Collections.Generic;

    // The words of the head and the cells of the phase strip. No UI types: the controls only draw what this returns.
    // The items of a deployment, counted one way everywhere: the head card, the tab, the tiles, the status bar, the Compact
    // window, the lists and the wall. Not counted: apps that are only expected or only offered in Company Portal, a second
    // entry of the same app, and the entry that stands for a whole task sequence.
    public sealed class ItemCounts
    {
        public int Total, Done, Failed, Active, Waiting;

        public static ItemCounts Of(Session s, AppLayout layout)
        {
            ItemCounts c = new ItemCounts();
            if (s == null) return c;
            foreach (Item i in s.Items)
            {
                if (i.Expected || layout.Available.Contains(i) || layout.Duplicates.ContainsKey(i) || i == layout.HiddenRun) continue;
                c.Total++;
                if (States.IsComplete(i.State)) c.Done++;
                else if (i.State == State.Failed) c.Failed++;
                else if (States.IsActive(i.State)) c.Active++;
                else c.Waiting++;
            }
            return c;
        }

        public static ItemCounts Of(Session s)
        {
            return Of(s, AppPlace.Of(s, DateTime.UtcNow));
        }

        // "23 of 26 done", "20 of 26 done, 2 failed".
        public string DoneText
        {
            get
            {
                return Done.ToString(CultureInfo.InvariantCulture) + " of " + Total.ToString(CultureInfo.InvariantCulture) + " done" + (Failed > 0 ? ", " + Failed.ToString(CultureInfo.InvariantCulture) + " failed" : "");
            }
        }
    }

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
            // A task sequence: the group of the step that runs, which a parent group with a later step would hide.
            TsView ts = TsWatch.Of(s, DateTime.UtcNow);
            if (ts.Is && ts.Current != null)
            {
                Phase cp = l.ViewOf(ts.Current);
                if (cp != null) return cp;
            }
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
            // A task sequence says which step: "Step 19 of 43 \u00b7 Dynamically Apply Drivers".
            TsView ts = TsWatch.Of(s, DateTime.UtcNow);
            if (ts.Is && (ts.Steps.Count > 0 || ts.Run != null) && OnlyTsRuns(s, ts)) return TsWatch.Title(ts, failMax);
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

        // True when what runs is the task sequence: no item outside it is active or failed. Then the head names the step.
        static bool OnlyTsRuns(Session s, TsView ts)
        {
            foreach (Item i in s.Items)
            {
                if (i.Expected || ts.Has(i) || i == ts.Run) continue;
                if (States.IsActive(i.State) || i.State == State.Failed) return ts.Current != null;
            }
            return true;
        }

        // True when the session is a task sequence and nothing else: every item the lists show is one of its steps, or an
        // application one of its steps installed. Then every count is of steps, without the skipped ones, as the headline is.
        public static bool OnlyTs(Session s, TsView ts, AppLayout layout)
        {
            if (s == null || ts == null || !ts.Is || ts.Steps.Count == 0) return false;
            foreach (Item i in s.Items)
            {
                if (i.Expected || i == ts.Run) continue;
                if (layout != null && (layout.Available.Contains(i) || layout.Duplicates.ContainsKey(i))) continue;
                if (!ts.Has(i)) return false;
            }
            return true;
        }

        // The tab of the list: "Steps 38" for a session that is only a task sequence, the number its headline counts to,
        // else "Items 45".
        public static string ListTab(Session s, DateTime nowUtc)
        {
            if (s == null) return "Items";
            TsView ts = TsWatch.Of(s, nowUtc);
            if (OnlyTs(s, ts, AppPlace.Of(s, nowUtc))) return "Steps " + ts.Total.ToString(CultureInfo.InvariantCulture);
            return "Items " + ItemCounts.Of(s).Total.ToString(CultureInfo.InvariantCulture);
        }

        // The counts of the status bar. A session that is only a task sequence counts its steps as the headline does
        // ("Task sequence: 14 of 38 steps done, 7 skipped.", and for a run that failed "9 of 12 steps done, 1 failed, 2 skipped,
        // 2 not run."); any other counts the items the lists show.
        public static string StatusCounts(Session s, DateTime nowUtc, bool newsStopped)
        {
            if (s == null) return "";
            TsView ts = TsWatch.Of(s, nowUtc);
            if (OnlyTs(s, ts, AppPlace.Of(s, nowUtc)))
            {
                return s.Kind + ": " + TsWatch.CountsShort(ts, WatchHead.Overall(s, newsStopped) == State.Failed);
            }
            ItemCounts c = ItemCounts.Of(s);
            return s.Kind + ": " + c.Total + (c.Total == 1 ? " item, " : " items, ") + c.Done + " done, " + c.Active + " in progress, " + c.Failed + " failed.";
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
            string pct = DevicePercent.Whole(progress) + " %";
            if (words != null && words.NoPercent && overall != State.Failed && overall != State.Succeeded)
                return HeadTitle(s, overall) + (string.IsNullOrEmpty(elapsed) ? "" : " \u00b7 " + elapsed) + " \u00b7 " + DevicePercent.NoTotalShort;
            if (overall == State.Failed)
            {
                Item f = WatchHead.FirstFailed(s);
                return f != null ? "Failed \u00b7 " + Cut(ExpectedApps.TitleOf(f)) : "Failed";
            }
            if (overall == State.Succeeded) return string.IsNullOrEmpty(elapsed) ? "Done" : "Done \u00b7 " + elapsed;
            if (overall == State.Installing)
            {
                Phase p = CurrentPhase(s);
                TsView ts = TsWatch.Of(s, DateTime.UtcNow);
                string t = pct + " \u00b7 " + (ts.Is && OnlyTsRuns(s, ts) ? TsWatch.Short(ts) : p != null ? p.Name : HeadTitle(s, overall));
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
            TsView ts = TsWatch.Of(s, nowUtc);
            bool tsDone = false;
            foreach (WatchHead.PhaseCard c in WatchHead.Phases(s, nowUtc, layout))
            {
                // A task sequence has one cell per top group, as the list has one group: nested groups count in their top group.
                if (ts.Is && IsTsCard(layout, ts, c.Key))
                {
                    if (!tsDone) TsCells(l, ts);
                    tsDone = true;
                    continue;
                }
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

        static bool IsTsCard(AppLayout layout, TsView ts, string key)
        {
            Phase p = layout.View(key);
            if (p == null) return false;
            foreach (Item i in p.Items) if (ts.Has(i)) return true;
            return false;
        }

        static void TsCells(List<StripCell> l, TsView ts)
        {
            Dictionary<string, StripCell> by = new Dictionary<string, StripCell>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, int[]> counts = new Dictionary<string, int[]>(StringComparer.OrdinalIgnoreCase);
            HashSet<string> open = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (TsGroup g in ts.Groups)
            {
                StripCell x;
                if (!by.TryGetValue(g.BaseKey, out x))
                {
                    x = new StripCell();
                    x.Key = g.BaseKey;
                    x.Name = g.Name;
                    by[g.BaseKey] = x;
                    counts[g.BaseKey] = new int[7];
                    l.Add(x);
                }
                int[] n = counts[g.BaseKey];
                // Without the skipped steps, as the headline and the group headers count.
                n[0] += g.Done;
                n[1] += g.Steps.Count - g.Skipped;
                n[2] += g.Failed;
                n[3] += g.HasCurrent ? 1 : 0;
                n[4] += g.Skipped;
                n[5] += g.Unreported;
                n[6] += g.WentOn;
                if (g.NoTotal) open.Add(g.BaseKey);
            }
            foreach (KeyValuePair<string, StripCell> k in by)
            {
                int[] n = counts[k.Key];
                StripCell x = k.Value;
                // A group whose steps were all skipped or went by without a message has nothing to count to: it says which,
                // as its header in the list does, and never "0/0".
                bool none = n[1] == 0 && n[4] > 0;
                x.Count = none ? TsWatch.SkippedTail(n[4], n[5]).Substring(2) : n[0] + "/" + n[1];
                x.Current = n[3] > 0;
                bool left = false;
                foreach (TsGroup g in ts.Groups) if (string.Equals(g.BaseKey, k.Key, StringComparison.OrdinalIgnoreCase) && g.Left > 0) left = true;
                x.Level = n[2] > n[6] ? WatchHead.Bad : n[2] > 0 ? WatchHead.Warn : !left && n[0] > 0 ? WatchHead.Good : x.Current ? WatchHead.Running : WatchHead.Quiet;
                // The step that runs counts for a part, as a running item does in a phase.
                x.Percent = n[1] == 0 ? (left ? 0 : 100) : Math.Round((n[0] + n[2] + (x.Current ? 0.35 : 0)) * 100.0 / n[1]);
                x.Tip = x.Name + ", " + (none ? x.Count : n[0] + " of " + n[1] + (n[2] > 0 ? " \u00b7 " + n[2] + " failed" : ""));
                if (open.Contains(k.Key))
                {
                    // Only the steps that have started are known: how many are done, and no bar towards a total.
                    x.Count = n[0].ToString(CultureInfo.InvariantCulture) + " done";
                    x.Percent = 0;
                    x.Tip = x.Name + ", " + x.Count + (n[2] > 0 ? " \u00b7 " + n[2] + " failed" : "") + ", " + DevicePercent.NoTotalShort;
                }
            }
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

        // The widths of the cells when each has a width it needs to show its name whole (need). While every name fits in an
        // equal share the cells are equal, as before. Else the room goes where it is needed: a short name gives what it does
        // not use to a long one, the cell at keep (the phase that runs; -1 for none) is cut last, and the longest names are
        // cut to the same width. Never under min.
        public static int[] StripWidths(int[] need, int room, int gap, int min, int keep)
        {
            int n = need == null ? 0 : need.Length;
            int[] eq = StripWidths(n, room, gap, min);
            if (n == 0) return eq;
            bool fits = true;
            for (int k = 0; k < n; k++) if (need[k] > eq[k]) { fits = false; break; }
            int avail = room - gap * (n - 1);
            if (fits || avail <= n * min) return eq;
            int[] want = new int[n];
            long sum = 0;
            for (int k = 0; k < n; k++) { want[k] = Math.Max(min, need[k]); sum += want[k]; }
            int[] w = new int[n];
            if (sum <= avail)
            {
                // Everything fits: what is left over is shared.
                int spare = (int)(avail - sum);
                for (int k = 0; k < n; k++) w[k] = want[k] + spare / n;
                w[n - 1] += spare % n;
                return w;
            }
            // The phase that runs keeps its name when the others still get their least.
            int left = avail, others = n;
            bool kept = keep >= 0 && keep < n && want[keep] <= avail - (n - 1) * min;
            if (kept) { w[keep] = want[keep]; left -= want[keep]; others--; }
            // The largest width at which the others fit when no cell is wider than it.
            int lo = min, hi = left;
            while (lo < hi)
            {
                int mid = (lo + hi + 1) / 2;
                long total = 0;
                for (int k = 0; k < n; k++) if (!(kept && k == keep)) total += Math.Min(want[k], mid);
                if (total <= left) lo = mid; else hi = mid - 1;
            }
            int used = 0;
            for (int k = 0; k < n; k++)
            {
                if (kept && k == keep) continue;
                w[k] = Math.Min(want[k], lo);
                used += w[k];
            }
            // The few pixels the rounding left go to the cells that were cut.
            int rest2 = left - used;
            for (int k = 0; k < n && rest2 > 0; k++)
            {
                if ((kept && k == keep) || w[k] >= want[k]) continue;
                w[k]++;
                rest2--;
            }
            if (rest2 > 0 && others > 0) w[n - 1] += rest2;
            return w;
        }
    }
}
