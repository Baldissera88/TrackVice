namespace TrackVice
{
    using System;
    using System.Collections.Generic;

    // What Clean up forgets on this PC for the devices of one customer: their recent devices, their rows in the kept
    // Overview list, the copies of their logs, and their place in the hidden list.
    public sealed class CleanLocalPc : ICleanLocal
    {
        readonly RecentStore recent;
        readonly OverviewListCache cache;
        readonly string logsRoot;
        readonly HiddenDevices hidden;

        // Any of them may be null: that part is then not touched.
        public CleanLocalPc(RecentStore recent, OverviewListCache cache, string logsRoot, HiddenDevices hidden)
        {
            this.recent = recent;
            this.cache = cache;
            this.logsRoot = logsRoot;
            this.hidden = hidden;
        }

        public CleanLocalCounts Count(string customer, IList<string> devices)
        {
            CleanLocalCounts c = new CleanLocalCounts();
            if (recent != null) c.Recent = recent.ForgetOf(customer, devices, true);
            if (cache != null) c.ListRows = cache.RemoveDevices(customer, devices, true);
            foreach (string d in devices)
            {
                c.LogCopies += LocalData.Plan(d, null, null, logsRoot).LogFolders.Count;
                if (hidden != null && hidden.Is(customer, d)) c.Hidden++;
            }
            return c;
        }

        public List<string> Forget(string customer, IList<string> devices)
        {
            List<string> left = new List<string>();
            if (recent != null) recent.ForgetOf(customer, devices, false);
            if (cache != null) cache.RemoveDevices(customer, devices, false);
            foreach (string d in devices)
            {
                ForgetPlan p = LocalData.Plan(d, null, null, logsRoot);
                foreach (string x in LocalData.Forget(p, null, null, logsRoot)) left.Add("Could not remove " + x + ".");
            }
            if (hidden != null) hidden.Show(customer, devices);
            return left;
        }
    }
}
