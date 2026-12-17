namespace TrackVice.Tests
{
    using System;

    // 3.0.4, package B: the line under an item name, without "finished: success" when the chip says Done.
    public static class V304RowLineTests
    {
        public static void Run()
        {
            T.Eq("Script", WatchGroups.RowLine("Script \u00b7 finished: success", "Done"), "plain success is dropped");
            T.Eq("Script \u00b7 note", WatchGroups.RowLine("Script \u00b7 finished: success \u00b7 note", "Done"), "a note stays");
            T.Eq("Win32 app \u00b7 needs a restart", WatchGroups.RowLine("Win32 app \u00b7 needs a restart", "Done"), "other words stay");
            T.Eq("Script \u00b7 finished: success", WatchGroups.RowLine("Script \u00b7 finished: success", "Failed"), "only for the Done chip");
            T.Eq("Script \u00b7 finished: failed", WatchGroups.RowLine("Script \u00b7 finished: failed", "Done"), "failed words stay");
            T.Eq("", WatchGroups.RowLine("finished: success", "Done"), "nothing left");
            T.Eq(null, WatchGroups.RowLine(null, "Done"), "null stays null");
            T.Eq("Enrollment", WatchGroups.RowLine("Enrollment", "Done"), "nothing to drop");
            Item i = new Item();
            i.Key = "k"; i.Name = "Domain controller check"; i.Kind = Kinds.Script; i.State = State.Succeeded;
            i.FirstUtc = i.LastUtc = i.StateUtc = V304Data.Now;
            WatchHead.ItemRow row = WatchHead.Row(i, V304Data.Now);
            T.Eq("Done", row.Chip, "the chip of a finished item");
            T.Check(WatchGroups.RowLine(row.Sub, row.Chip).IndexOf("finished: success", StringComparison.Ordinal) < 0, "a real row has no finished: success");
            T.Check(row.Sub.IndexOf("finished: success", StringComparison.Ordinal) >= 0, "WatchHead.Sub itself is unchanged");
        }
    }
}
