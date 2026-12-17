namespace TrackVice
{
    using System;
    using System.Collections.Generic;

    public sealed class WatchGroup
    {
        public string Key, PhaseKey, Name, Line;
        public bool Finished, Running, Bad;
        // A calm group: Text3 header, no bar, never Bad (Not on the device, Available).
        public bool Quiet;
        public int Done, Total;
        public readonly List<Item> Items = new List<Item>();
        // For Still running: the view phase key of each item that has one (a click on a phase goes to its open items).
        public readonly Dictionary<Item, string> ItemPhase = new Dictionary<Item, string>();
    }

    // The groups of the Watch list: "Still running" first (failed items first), then one group per phase with its finished items.
    public static class WatchGroups
    {
        public const string RunningKey = "watch:running";

        public static List<WatchGroup> Build(Session s, DateTime nowUtc)
        {
            List<WatchGroup> l = new List<WatchGroup>();
            if (s == null) return l;
            // The same layout as the head and the strip, so the three always count the same items.
            AppLayout layout = AppPlace.Of(s, nowUtc);
            List<Phase> phases = layout.Phases;
            // Not complete: failed, active, pending, expected. The rank keeps the kinds apart; the phase order stays inside one.
            List<KeyValuePair<int, Item>> open = new List<KeyValuePair<int, Item>>();
            foreach (Phase p in phases)
                foreach (Item i in p.Items)
                    if (!States.IsComplete(i.State)) open.Add(new KeyValuePair<int, Item>(Rank(i), i));
            // An expected app the device has not shown, while the deployment still runs and the app does not hold it open.
            foreach (Item i in layout.Waiting) open.Add(new KeyValuePair<int, Item>(3, i));
            if (open.Count > 0)
            {
                List<KeyValuePair<int, Item>> sorted = new List<KeyValuePair<int, Item>>();
                for (int rank = 0; rank <= 3; rank++)
                {
                    List<KeyValuePair<int, Item>> part = open.FindAll(delegate (KeyValuePair<int, Item> k) { return k.Key == rank; });
                    if (rank == 0) part = StableByLast(part);
                    sorted.AddRange(part);
                }
                WatchGroup g = new WatchGroup();
                g.Key = RunningKey;
                g.Running = true;
                int failed = 0;
                foreach (KeyValuePair<int, Item> k in sorted)
                {
                    g.Items.Add(k.Value);
                    string vk;
                    if (layout.PhaseOf.TryGetValue(k.Value, out vk)) g.ItemPhase[k.Value] = vk;
                    if (k.Value.State == State.Failed) failed++;
                }
                g.Bad = failed > 0;
                g.Name = failed == g.Items.Count ? "Failed" : "Still running";
                g.Total = g.Items.Count;
                g.Line = g.Items.Count + (g.Items.Count == 1 ? " item" : " items") + (failed > 0 ? " \u00b7 " + failed + " failed" : "");
                l.Add(g);
            }
            foreach (Phase p in phases)
            {
                WatchGroup g = new WatchGroup();
                g.Key = p.Key;
                g.PhaseKey = p.Key;
                g.Name = p.Name;
                foreach (Item i in p.Items) if (States.IsComplete(i.State)) g.Items.Add(i);
                if (g.Items.Count == 0) continue;
                g.Total = p.Items.Count;
                g.Done = p.Done;
                int failed = p.FailedCount, left = g.Total - g.Done - failed;
                g.Finished = g.Done == g.Total;
                g.Bad = failed > 0;
                int notSeen = layout.NotSeenIn(p.Key);
                string tail = notSeen > 0 ? " \u00b7 " + notSeen + " not seen" : "";
                if (g.Finished)
                {
                    string d = Txt.DurationShort(layout.Duration(p, nowUtc));
                    g.Line = "\u2713 " + g.Done + " of " + g.Total + (d.Length > 0 ? " \u00b7 " + d : "") + tail;
                }
                else
                {
                    g.Line = g.Done + " of " + g.Total + " done";
                    if (failed > 0) g.Line += " \u00b7 " + failed + " failed";
                    if (left > 0) g.Line += " \u00b7 " + left + " still running";
                    g.Line += tail;
                }
                l.Add(g);
            }
            if (layout.NotSeen.Count > 0)
            {
                WatchGroup g = new WatchGroup();
                g.Key = AppPlace.NotSeenKey;
                g.Name = AppPlace.NotSeenName;
                g.Quiet = true;
                g.Items.AddRange(layout.NotSeen);
                g.Total = g.Items.Count;
                g.Line = Apps(g.Items.Count) + " \u00b7 required, not seen";
                l.Add(g);
            }
            if (layout.Available.Count > 0)
            {
                WatchGroup g = new WatchGroup();
                g.Key = AppPlace.AvailableKey;
                g.Name = AppPlace.AvailableName;
                g.Quiet = true;
                g.Items.AddRange(layout.Available);
                g.Total = g.Items.Count;
                g.Line = Apps(g.Items.Count) + " \u00b7 in Company Portal";
                l.Add(g);
            }
            return l;
        }

        static string Apps(int n)
        {
            return n + (n == 1 ? " app" : " apps");
        }

        static int Rank(Item i)
        {
            if (i.State == State.Failed) return 0;
            if (States.IsActive(i.State)) return 1;
            if (i.Expected) return 3;
            return 2;
        }

        // Oldest first; equal times keep their order.
        static List<KeyValuePair<int, Item>> StableByLast(List<KeyValuePair<int, Item>> l)
        {
            List<KeyValuePair<int, Item>> r = new List<KeyValuePair<int, Item>>();
            foreach (KeyValuePair<int, Item> k in l)
            {
                int at = r.Count;
                while (at > 0 && r[at - 1].Value.LastUtc > k.Value.LastUtc) at--;
                r.Insert(at, k);
            }
            return r;
        }

        // Running groups and unfinished phases are open; a finished phase is one folded line.
        public static bool OpenByDefault(WatchGroup g)
        {
            // Available is folded: nothing waits for it. Not on the device is open: it is the one thing to look at.
            if (g != null && g.Key == AppPlace.AvailableKey) return false;
            return g == null || !g.Finished;
        }

        public static bool IsOpen(WatchGroup g, IDictionary<string, bool> chosen)
        {
            bool v;
            if (g != null && chosen != null && g.Key != null && chosen.TryGetValue(g.Key, out v)) return v;
            return OpenByDefault(g);
        }

        public static string GroupOf(List<WatchGroup> groups, string itemKey)
        {
            if (groups == null || itemKey == null) return null;
            foreach (WatchGroup g in groups) foreach (Item i in g.Items) if (i.Key == itemKey) return g.Key;
            return null;
        }

        // The group a click on a phase goes to: the phase's own group, or Still running when its items are all open there.
        public static string TargetOfPhase(List<WatchGroup> groups, string phaseKey)
        {
            if (groups == null || phaseKey == null) return null;
            foreach (WatchGroup g in groups) if (g.PhaseKey == phaseKey) return g.Key;
            foreach (WatchGroup g in groups)
                if (g.Running)
                    foreach (Item i in g.Items)
                    {
                        string vk;
                        if (g.ItemPhase.TryGetValue(i, out vk) ? vk == phaseKey : i.PhaseKey == phaseKey) return g.Key;
                    }
            return null;
        }

        // The line under the name: "finished: success" is left out when the chip already says Done.
        public static string RowLine(string sub, string chip)
        {
            if (string.IsNullOrEmpty(sub) || chip != "Done") return sub;
            List<string> keep = new List<string>();
            foreach (string part in sub.Split(new string[] { " \u00b7 " }, StringSplitOptions.None))
                if (part != "finished: success") keep.Add(part);
            return string.Join(" \u00b7 ", keep.ToArray());
        }
    }
}
