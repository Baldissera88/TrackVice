namespace TrackVice
{
    using System;
    using System.Collections.Generic;

    // The words of the head and the cells of the phase strip. Stub for now.
    public static class WatchSummary
    {
        public sealed class StripCell
        {
            public string Key, Name, Count, Tip;
            public int Level;
            public double Percent;
            public bool Current;
        }

        public static Phase CurrentPhase(Session s)
        {
            if (s == null) return null;
            foreach (Phase p in s.OrderedPhases) if (p.State == State.Installing) return p;
            return null;
        }

        public static List<Item> OpenItems(Session s, Phase p)
        {
            List<Item> l = new List<Item>();
            if (p == null) return l;
            foreach (Item i in p.Items) if (i.State != State.Succeeded) l.Add(i);
            return l;
        }

        public static string WaitingFor(Session s, Phase p, int max)
        {
            return "";
        }

        public static string HeadTitle(Session s, State overall)
        {
            return WatchHead.Title(s, overall);
        }

        public static string FoldLine(Session s, State overall, double progress, HeroText words, string elapsed)
        {
            return HeadTitle(s, overall);
        }

        public static List<StripCell> Strip(Session s, DateTime nowUtc)
        {
            return new List<StripCell>();
        }

        public static int[] StripWidths(int n, int room, int gap, int min)
        {
            if (n <= 0) return new int[0];
            int w = Math.Max(min, (room - gap * (n - 1)) / n);
            int[] r = new int[n];
            for (int k = 0; k < n; k++) r[k] = w;
            return r;
        }
    }
}
