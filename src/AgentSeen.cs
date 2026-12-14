namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;

    // The scripts, remediations and apps that the customer's agent uploads named by ID, with the time of the newest
    // upload that had each, as TrackVice on this PC read them (a device it opened, Statistics, Compare, reports). The
    // live view names file holds only these, from the last 7 days. Kept per customer next to the names.
    public sealed class AgentSeenStore
    {
        public const int MaxKeys = 5000;
        public static readonly TimeSpan Keep = TimeSpan.FromDays(LiveViewNames.SeenDays);
        // A key seen again is written again only when this much newer, so each upload does not write the file.
        public static readonly TimeSpan Step = TimeSpan.FromHours(1);

        readonly NameCache disk;
        readonly Dictionary<string, Dictionary<string, DateTime>> mem = new Dictionary<string, Dictionary<string, DateTime>>(StringComparer.OrdinalIgnoreCase);
        readonly object gate = new object();

        public AgentSeenStore(string folder)
        {
            disk = new NameCache(folder);
        }

        public static string FileKey(string customer)
        {
            return (string.IsNullOrEmpty(customer) ? "Default" : customer.Trim()) + " agent seen";
        }

        // The item keys with an Intune ID in a session.
        public static List<string> Keys(Session s)
        {
            List<string> l = new List<string>();
            if (s == null) return l;
            foreach (Item i in s.Items)
            {
                string kind;
                if (AgentNames.IdOf(i.Key, out kind) != null && !l.Contains(i.Key)) l.Add(i.Key);
            }
            return l;
        }

        Dictionary<string, DateTime> Of(string customer)
        {
            string k = FileKey(customer);
            Dictionary<string, DateTime> d;
            if (mem.TryGetValue(k, out d)) return d;
            d = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
            DateTime read;
            foreach (KeyValuePair<string, string> kv in disk.Load(k, out read))
            {
                string kind;
                DateTime t;
                if (AgentNames.IdOf(kv.Key, out kind) != null && DateTime.TryParse(kv.Value, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out t))
                    d[kv.Key] = DateTime.SpecifyKind(t, DateTimeKind.Utc);
            }
            mem[k] = d;
            return d;
        }

        // Notes the keys of a session as seen at its upload time. True when the file changed.
        public bool Add(string customer, Session s, DateTime nowUtc)
        {
            if (s == null) return false;
            DateTime when = s.SavedUtc.Year > 2000 && s.SavedUtc <= nowUtc.AddMinutes(10) ? s.SavedUtc : nowUtc;
            if (nowUtc - when >= Keep) return false;
            List<string> keys = Keys(s);
            if (keys.Count == 0) return false;
            lock (gate)
            {
                Dictionary<string, DateTime> d = Of(customer);
                bool changed = false;
                foreach (string k in keys)
                {
                    DateTime old;
                    if (d.TryGetValue(k, out old) && when - old < Step) continue;
                    if (old > when) continue;
                    d[k] = when;
                    changed = true;
                }
                if (!changed) return false;
                Prune(d, nowUtc);
                Save(customer, d);
                return true;
            }
        }

        static void Prune(Dictionary<string, DateTime> d, DateTime nowUtc)
        {
            List<KeyValuePair<string, DateTime>> l = new List<KeyValuePair<string, DateTime>>(d);
            l.Sort(delegate (KeyValuePair<string, DateTime> a, KeyValuePair<string, DateTime> b) { return b.Value.CompareTo(a.Value); });
            d.Clear();
            foreach (KeyValuePair<string, DateTime> kv in l)
                if (nowUtc - kv.Value < Keep && d.Count < MaxKeys) d[kv.Key] = kv.Value;
        }

        void Save(string customer, Dictionary<string, DateTime> d)
        {
            Dictionary<string, string> text = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<string, DateTime> kv in d) text[kv.Key] = kv.Value.ToString("o", CultureInfo.InvariantCulture);
            disk.Delete(FileKey(customer));
            if (text.Count > 0) disk.Save(FileKey(customer), text, DateTime.UtcNow);
        }

        // The keys seen in the last 7 days, with when.
        public Dictionary<string, DateTime> Get(string customer, DateTime nowUtc)
        {
            lock (gate)
            {
                Dictionary<string, DateTime> r = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
                foreach (KeyValuePair<string, DateTime> kv in Of(customer)) if (nowUtc - kv.Value < Keep) r[kv.Key] = kv.Value;
                return r;
            }
        }

        // Delete kept names: the files are gone, so what is in memory goes too and is not written back.
        public void Clear()
        {
            lock (gate) mem.Clear();
        }

        public void Forget(string customer)
        {
            lock (gate)
            {
                mem.Remove(FileKey(customer));
                disk.Delete(FileKey(customer));
            }
        }
    }
}
