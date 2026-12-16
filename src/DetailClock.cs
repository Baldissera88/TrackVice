namespace TrackVice
{
    using System;

    // The detail pane is drawn again only when what it shows changes, so reading is not disturbed. The times it shows of
    // a running item change with the clock: they are part of what it shows, so the pane and the list agree.
    public static class DetailClock
    {
        // The words the pane shows that move with the clock, for its signature. Empty for an item that neither runs nor waits.
        public static string Stamp(Item i, DateTime nowUtc)
        {
            if (i == null) return "";
            bool waits = i.Verdict != null && (i.State == State.Pending || i.State == State.Unknown);
            if (!States.IsActive(i.State) && !waits) return "";
            return ItemClock.ListTime(i, nowUtc) + "|" + (i.LastUtc > DateTime.MinValue ? Txt.Ago(i.LastUtc, nowUtc) : "");
        }

        // What the pane calls the time an item was last heard of. A deployment read from Intune hears of nothing between the
        // reports of the device to Intune.
        public static string LastLabel(string mode)
        {
            return mode == Modes.Intune ? "Last news from Intune" : "Last heard of";
        }
    }
}
