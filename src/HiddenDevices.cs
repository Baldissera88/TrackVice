namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Runtime.Serialization;
    using System.Runtime.Serialization.Json;
    using System.Text;

    [DataContract(Name = "HiddenCustomer", Namespace = "")]
    public sealed class HiddenCustomerDoc
    {
        [DataMember(Order = 1)] public string Customer;
        [DataMember(Order = 2)] public List<string> Devices = new List<string>();
    }

    [DataContract(Name = "HiddenDevices", Namespace = "")]
    public sealed class HiddenDoc
    {
        [DataMember(Order = 1)] public string Kind = HiddenDevices.DocKind;
        [DataMember(Order = 2)] public int Version = 1;
        [DataMember(Order = 3)] public List<HiddenCustomerDoc> Customers = new List<HiddenCustomerDoc>();
    }

    // Devices hidden from the dashboard, per customer. Nothing is deleted: the device is left out of Overview, Devices,
    // Reports and the counts of the customer card, and Show again brings it back. Kept on this PC in
    // %LOCALAPPDATA%\TrackVice\hidden-devices.json; a missing or unreadable file means nothing is hidden.
    public sealed class HiddenDevices
    {
        public const string DocKind = "TrackVice hidden devices";
        public const int MaxPerCustomer = 20000;
        readonly string path;
        readonly object gate = new object();
        Dictionary<string, HashSet<string>> map;

        static HiddenDevices shared;

        // With no path the list lives in memory only, for the demo and the tests.
        public HiddenDevices(string path)
        {
            this.path = path;
        }

        public static string DefaultPath
        {
            get { return Path.Combine(LocalData.Root, "hidden-devices.json"); }
        }

        // The list of this PC, read when it is first used.
        public static HiddenDevices Shared
        {
            get { return shared ?? (shared = new HiddenDevices(DefaultPath)); }
            set { shared = value; }
        }

        void Ensure()
        {
            if (map != null) return;
            map = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrEmpty(path)) return;
            try
            {
                if (!File.Exists(path) || new FileInfo(path).Length > 8 * 1024 * 1024) return;
                HiddenDoc doc;
                using (FileStream f = File.OpenRead(path)) doc = (HiddenDoc)new DataContractJsonSerializer(typeof(HiddenDoc)).ReadObject(f);
                if (doc == null || doc.Kind != DocKind || doc.Customers == null) return;
                foreach (HiddenCustomerDoc c in doc.Customers)
                {
                    if (c == null || string.IsNullOrEmpty(c.Customer) || c.Devices == null) continue;
                    HashSet<string> s = SetOf(c.Customer, true);
                    foreach (string d in c.Devices) if (!string.IsNullOrEmpty(d) && s.Count < MaxPerCustomer) s.Add(d.Trim());
                }
            }
            catch (Exception) { map.Clear(); }
        }

        HashSet<string> SetOf(string customer, bool make)
        {
            string key = (customer ?? "").Trim();
            HashSet<string> s;
            if (map.TryGetValue(key, out s)) return s;
            if (!make) return null;
            s = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            map[key] = s;
            return s;
        }

        void Save()
        {
            if (string.IsNullOrEmpty(path)) return;
            try
            {
                HiddenDoc doc = new HiddenDoc();
                foreach (KeyValuePair<string, HashSet<string>> kv in map)
                {
                    if (kv.Value.Count == 0) continue;
                    HiddenCustomerDoc c = new HiddenCustomerDoc();
                    c.Customer = kv.Key;
                    c.Devices.AddRange(kv.Value);
                    c.Devices.Sort(StringComparer.OrdinalIgnoreCase);
                    doc.Customers.Add(c);
                }
                using (MemoryStream ms = new MemoryStream())
                {
                    new DataContractJsonSerializer(typeof(HiddenDoc)).WriteObject(ms, doc);
                    LocalFiles.Write(path, Encoding.UTF8.GetString(ms.ToArray()), new UTF8Encoding(false));
                }
            }
            catch (Exception) { }
        }

        public bool Is(string customer, string device)
        {
            if (string.IsNullOrEmpty(device)) return false;
            lock (gate)
            {
                Ensure();
                HashSet<string> s = SetOf(customer, false);
                return s != null && s.Contains(device.Trim());
            }
        }

        public int Count(string customer)
        {
            lock (gate)
            {
                Ensure();
                HashSet<string> s = SetOf(customer, false);
                return s == null ? 0 : s.Count;
            }
        }

        public int Count()
        {
            lock (gate)
            {
                Ensure();
                int n = 0;
                foreach (HashSet<string> s in map.Values) n += s.Count;
                return n;
            }
        }

        // Sorted by name.
        public List<string> Of(string customer)
        {
            lock (gate)
            {
                Ensure();
                HashSet<string> s = SetOf(customer, false);
                List<string> l = s == null ? new List<string>() : new List<string>(s);
                l.Sort(StringComparer.OrdinalIgnoreCase);
                return l;
            }
        }

        // Returns how many were new.
        public int Hide(string customer, IEnumerable<string> devices)
        {
            if (string.IsNullOrEmpty((customer ?? "").Trim()) || devices == null) return 0;
            lock (gate)
            {
                Ensure();
                HashSet<string> s = SetOf(customer, true);
                int n = 0;
                foreach (string d in devices)
                    if (!string.IsNullOrEmpty(d) && d.Trim().Length > 0 && s.Count < MaxPerCustomer && s.Add(d.Trim())) n++;
                if (n > 0) Save();
                return n;
            }
        }

        // Returns how many were hidden before.
        public int Show(string customer, IEnumerable<string> devices)
        {
            if (devices == null) return 0;
            lock (gate)
            {
                Ensure();
                HashSet<string> s = SetOf(customer, false);
                if (s == null) return 0;
                int n = 0;
                foreach (string d in devices) if (d != null && s.Remove(d.Trim())) n++;
                if (n > 0) Save();
                return n;
            }
        }

        // A renamed customer keeps its hidden devices. Returns how many moved.
        public int Rename(string from, string to)
        {
            string a = (from ?? "").Trim(), b = (to ?? "").Trim();
            if (a.Length == 0 || b.Length == 0 || string.Equals(a, b, StringComparison.Ordinal)) return 0;
            lock (gate)
            {
                Ensure();
                HashSet<string> old = SetOf(a, false);
                if (old == null || old.Count == 0) return 0;
                List<string> moving = new List<string>(old);
                map.Remove(a);
                HashSet<string> into = SetOf(b, true);
                foreach (string d in moving) if (into.Count < MaxPerCustomer) into.Add(d);
                Save();
                return moving.Count;
            }
        }

        // The devices of a list that are not hidden for the customer.
        public List<T> Without<T>(IList<T> rows, Func<T, string> customerOf, Func<T, string> deviceOf)
        {
            List<T> l = new List<T>();
            if (rows == null) return l;
            foreach (T r in rows) if (!Is(customerOf(r), deviceOf(r))) l.Add(r);
            return l;
        }
    }
}
