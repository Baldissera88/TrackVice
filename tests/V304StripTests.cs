namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;

    // 3.0.4: the phase strip is one row and marks the phase of the head.
    public static class V304StripTests
    {
        public static void Run()
        {
            Session s = V304Data.UserCase();
            List<WatchSummary.StripCell> c = WatchSummary.Strip(s, V304Data.Now);
            T.Eq(7, c.Count, "strip: seven phases");
            int cur = 0; string curKey = null;
            foreach (WatchSummary.StripCell x in c) if (x.Current) { cur++; curKey = x.Key; }
            T.Eq(1, cur, "strip: one current phase");
            T.Eq(WatchSummary.CurrentPhase(s).Key, curKey, "strip: the current phase is the head phase");
            foreach (WatchSummary.StripCell x in c)
                if (x.Key == Phases.AccountSetup)
                {
                    T.Eq("16/18", x.Count, "strip: count");
                    T.Check(x.Tip.StartsWith("Account setup, 16 of 18", StringComparison.Ordinal), "strip: tip (" + x.Tip + ")");
                }
            int[] w = WatchSummary.StripWidths(7, 900, 6, 72);
            int sum = 0; foreach (int v in w) sum += v;
            T.Eq(900, sum + 6 * 6, "strip: seven cells fill 900 px in one row");
            T.Eq(0, WatchSummary.StripWidths(0, 900, 6, 72).Length, "strip: no cells");
            int[] n = WatchSummary.StripWidths(7, 300, 6, 72);
            T.Check(n[0] == 72, "strip: a cell is never under the minimum");
            T.Eq(0, WatchSummary.Strip(null, V304Data.Now).Count, "strip: no session");
        }
    }
}
