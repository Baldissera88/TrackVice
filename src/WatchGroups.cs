namespace TrackVice
{
    using System;
    using System.Collections.Generic;

    public sealed class WatchGroup
    {
        public string Key, PhaseKey, Name, Line;
        public bool Finished, Running, Bad;
        public int Done, Total;
        public readonly List<Item> Items = new List<Item>();
    }

    // The groups of the Watch list. Stub for now: the phases in order, all open, as the list was before.
    public static class WatchGroups
    {
        public const string RunningKey = "watch:running";

        public static List<WatchGroup> Build(Session s, DateTime nowUtc)
        {
            List<WatchGroup> l = new List<WatchGroup>();
            if (s == null) return l;
            foreach (Phase p in s.OrderedPhases)
            {
                WatchGroup g = new WatchGroup();
                g.Key = p.Key;
                g.PhaseKey = p.Key;
                g.Name = p.Name;
                g.Line = WatchHead.PhaseLine(p);
                g.Total = p.Items.Count;
                g.Items.AddRange(p.Items);
                l.Add(g);
            }
            return l;
        }

        public static bool OpenByDefault(WatchGroup g)
        {
            return true;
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

        public static string TargetOfPhase(List<WatchGroup> groups, string phaseKey)
        {
            if (groups == null) return null;
            foreach (WatchGroup g in groups) if (g.PhaseKey == phaseKey) return g.Key;
            return null;
        }

        public static string RowLine(string sub, string chip)
        {
            return sub;
        }
    }
}
