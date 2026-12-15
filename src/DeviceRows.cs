namespace TrackVice
{
    using System;
    using System.Collections.Generic;

    // The rows of the Devices page and the numbers over them (new layout). No UI types.
    public static class DeviceRows
    {
        // Devices per customer name (case-insensitive). A row with no customer counts under "". Null rows are skipped.
        public static Dictionary<string, int> PerCustomer(List<FoundDevice> rows)
        {
            Dictionary<string, int> d = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            if (rows == null) return d;
            foreach (FoundDevice f in rows)
            {
                if (f == null) continue;
                string c = f.Customer ?? "";
                int n;
                d.TryGetValue(c, out n);
                d[c] = n + 1;
            }
            return d;
        }
    }
}
