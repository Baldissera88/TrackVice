namespace TrackVice.Tests
{
    using System;

    // 3.0.4: the one line of the folded top.
    public static class V304FoldLineTests
    {
        static HeroText Words(params string[] leads)
        {
            HeroText h = new HeroText();
            h.Leads = leads;
            return h;
        }

        public static void Run()
        {
            Session s = V304Data.UserCase();
            T.Eq("96 % \u00b7 Account setup \u00b7 ~5 min left", WatchSummary.FoldLine(s, State.Installing, 0.96, Words("About 5 min left", "~5 min left"), "40 min"), "fold: running with an estimate");
            T.Eq("96 % \u00b7 Account setup", WatchSummary.FoldLine(s, State.Installing, 0.96, Words(), "40 min"), "fold: running without an estimate");
            T.Eq("96 % \u00b7 Waiting for the next item", WatchSummary.FoldLine(V304Data.Done(), State.Pending, 0.96, Words(), "1 min"), "fold: pending");
            T.Eq("Failed \u00b7 Fabrikam VPN Client", WatchSummary.FoldLine(V304Data.FailedOnly(), State.Failed, 0.9, Words(), "20 min"), "fold: failed");
            T.Eq("Done \u00b7 40 min", WatchSummary.FoldLine(V304Data.Done(), State.Succeeded, 1, Words(), "40 min"), "fold: done");
            HeroText n = Words("Replaced by a newer one");
            n.NoNumber = true; n.StateWords = "Replaced";
            T.Eq("Replaced \u00b7 Replaced by a newer one", WatchSummary.FoldLine(s, State.Installing, 0.5, n, ""), "fold: no number");
            T.Eq("Nothing to watch yet", WatchSummary.FoldLine(null, State.Unknown, 0, null, ""), "fold: no session");
        }
    }
}
