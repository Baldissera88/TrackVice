namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;

    // Made-up storage for pictures of Clean up: Contoso with a dozen old test devices and a few real ones.
    public sealed class DemoCleanStore : ICleanStore
    {
        readonly Dictionary<string, Dictionary<string, Dictionary<string, string>>> blobs = new Dictionary<string, Dictionary<string, Dictionary<string, string>>>();
        readonly DateTime now;
        // Names that fail to delete, to show a result with a step that failed.
        public readonly HashSet<string> Failing = new HashSet<string>();

        public DemoCleanStore(DateTime nowUtc)
        {
            now = nowUtc;
            string[] names = { "CONTOSO-TEST-01", "CONTOSO-TEST-02", "CONTOSO-TEST-03", "CONTOSO-TEST-04", "CONTOSO-TEST-05", "CONTOSO-TEST-06",
                "CONTOSO-TEST-07", "CONTOSO-TEST-08", "CONTOSO-VM-0001", "CONTOSO-VM-0002", "CONTOSO-VM-0003", "CONTOSO-VM-0004" };
            for (int i = 0; i < names.Length; i++) Device(names[i], i + 1, 20 + i * 3);
            Device("CONTOSO-LT0417", 21, 3);
            Device("CONTOSO-LT0433", 22, 1);
            Device("CONTOSO-LT0451", 23, 0);
        }

        void Put(string container, string name, params string[] meta)
        {
            Dictionary<string, Dictionary<string, string>> c;
            if (!blobs.TryGetValue(container, out c)) blobs[container] = c = new Dictionary<string, Dictionary<string, string>>();
            Dictionary<string, string> m = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i + 1 < meta.Length; i += 2) m[meta[i]] = meta[i + 1];
            c[name] = m;
        }

        void Device(string name, int n, int daysAgo)
        {
            string id = name.ToLowerInvariant();
            string at = (daysAgo == 0 ? now.AddMinutes(-12) : now.AddDays(-daysAgo)).ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
            bool active = daysAgo == 0;
            string did = n.ToString("x32", CultureInfo.InvariantCulture);
            Put(Arm.Sessions, "sessions/" + id + ".json.gz", "computer", name, "updated", at, "items", "26", "done", active ? "20" : "26", "failed", "0", "active", active ? "1" : "0", "liveid", did);
            Put(Arm.Sessions, "logs/" + id + ".zip");
            Put(Arm.Sessions, "history/" + id + ".json", "computer", name);
            Put(LiveViewContract.LiveContainer, "d/" + did + ".json");
            if (n % 3 == 0) Put(Arm.AgentFiles, "agent/requests/" + id + ".json");
        }

        public void Check() { }

        public List<StoreEntry> List(string container, string prefix)
        {
            List<StoreEntry> l = new List<StoreEntry>();
            Dictionary<string, Dictionary<string, string>> c;
            if (!blobs.TryGetValue(container, out c)) return l;
            foreach (KeyValuePair<string, Dictionary<string, string>> kv in c)
            {
                if (!kv.Key.StartsWith(prefix, StringComparison.Ordinal)) continue;
                StoreEntry e = new StoreEntry();
                e.Name = kv.Key;
                e.ModifiedUtc = now.AddDays(-30);
                string upd;
                DateTime t;
                if (kv.Value.TryGetValue("updated", out upd) && DateTime.TryParse(upd, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out t)) e.ModifiedUtc = t;
                foreach (KeyValuePair<string, string> m in kv.Value) e.Meta[m.Key] = m.Value;
                l.Add(e);
            }
            return l;
        }

        public bool Delete(string container, string name)
        {
            if (Failing.Contains(name)) throw new CleanStoreException("Azure could not delete " + name + " (HTTP 409, LeaseIdMissing).", 409, "LeaseIdMissing");
            Dictionary<string, Dictionary<string, string>> c;
            return blobs.TryGetValue(container, out c) && c.Remove(name);
        }
    }

    // What this PC keeps in the demo: a few recent devices and rows.
    public sealed class DemoCleanLocal : ICleanLocal
    {
        public CleanLocalCounts Count(string customer, IList<string> devices)
        {
            CleanLocalCounts c = new CleanLocalCounts();
            c.Recent = Math.Min(devices.Count, 4);
            c.ListRows = devices.Count;
            c.LogCopies = Math.Min(devices.Count, 2);
            return c;
        }

        public List<string> Forget(string customer, IList<string> devices)
        {
            return new List<string>();
        }
    }
}
