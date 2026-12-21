namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.IO;
    using System.Runtime.Serialization;
    using System.Runtime.Serialization.Json;
    using System.Text;

    [DataContract(Name = "Row", Namespace = "")]
    public sealed class ListRowDoc
    {
        [DataMember(Order = 1)] public string Device;
        [DataMember(Order = 2)] public string User;
        [DataMember(Order = 3)] public string Profile;
        [DataMember(Order = 4)] public string State;
        [DataMember(Order = 5)] public string StateText;
        [DataMember(Order = 6)] public DateTime? StartUtc;
        [DataMember(Order = 7)] public DateTime? EndUtc;
        [DataMember(Order = 8)] public DateTime LastUtc;
        [DataMember(Order = 9)] public string Detail;
        [DataMember(Order = 10)] public string Serial;
        [DataMember(Order = 11)] public string EnrollUser;
        [DataMember(Order = 12)] public string Version;
        [DataMember(Order = 13)] public string DeviceId;
        [DataMember(Order = 14)] public bool Replaced, Stopped;
    }

    [DataContract(Name = "OverviewList", Namespace = "")]
    public sealed class ListDoc
    {
        [DataMember(Order = 1)] public string Kind = OverviewListCache.DocKind;
        [DataMember(Order = 2)] public int Version = 1;
        [DataMember(Order = 3)] public DateTime ReadUtc;
        [DataMember(Order = 4)] public List<ListRowDoc> Rows = new List<ListRowDoc>();
    }

    // The last good device list of each source (customer and kind), kept on this PC so Overview can still count the
    // devices when the next read fails, also after a restart. It holds the rows of the list only: no viewer link, no key,
    // no name of an upload, no session. A list older than MaxAge is not used, and deleted at the next start.
    public sealed class OverviewListCache
    {
        public const string DocKind = "TrackVice overview list";
        public static readonly TimeSpan MaxAge = TimeSpan.FromDays(7);
        public const int MaxRows = 5000;
        public const long MaxFileBytes = 16L * 1024 * 1024;

        readonly string folder;

        public OverviewListCache(string folder)
        {
            this.folder = folder;
        }

        public static string DefaultFolder
        {
            get { return Path.Combine(LocalData.Root, "OverviewLists"); }
        }

        static string FileName(string customer, string kind)
        {
            string key = (customer ?? "").Trim().ToLowerInvariant() + "|" + (kind ?? "").Trim().ToLowerInvariant();
            StringBuilder b = new StringBuilder();
            foreach (char c in key) b.Append(char.IsLetterOrDigit(c) ? c : '_');
            int h = 17;
            foreach (char c in key) h = unchecked(h * 31 + c);
            return b + "-" + ((uint)h).ToString("x8", CultureInfo.InvariantCulture) + ".json";
        }

        string PathOf(string customer, string kind)
        {
            return Path.Combine(folder, FileName(customer, kind));
        }

        // Never throws: a list that cannot be kept is only not there next time.
        public void Save(string customer, string kind, List<RemoteDeployment> rows, DateTime readUtc)
        {
            try
            {
                ListDoc doc = new ListDoc();
                doc.ReadUtc = readUtc;
                foreach (RemoteDeployment d in rows ?? new List<RemoteDeployment>())
                {
                    if (doc.Rows.Count >= MaxRows) break;
                    ListRowDoc r = new ListRowDoc();
                    r.Device = d.Device;
                    r.User = d.User;
                    r.Profile = d.Profile;
                    r.State = d.State.ToString();
                    r.StateText = Secrets.Mask(d.StateText);
                    r.StartUtc = d.StartUtc;
                    r.EndUtc = d.EndUtc;
                    r.LastUtc = d.LastUtc;
                    r.Detail = Secrets.Mask(d.Detail);
                    r.Serial = d.Serial;
                    r.EnrollUser = d.EnrollUser;
                    r.Version = d.Version;
                    r.DeviceId = d.DeviceId;
                    r.Replaced = d.Replaced;
                    r.Stopped = d.Stopped;
                    doc.Rows.Add(r);
                }
                using (MemoryStream ms = new MemoryStream())
                {
                    new DataContractJsonSerializer(typeof(ListDoc)).WriteObject(ms, doc);
                    LocalFiles.Write(PathOf(customer, kind), Encoding.UTF8.GetString(ms.ToArray()), new UTF8Encoding(false));
                }
            }
            catch (Exception) { }
        }

        // The rows and when they were read, or null when nothing usable is kept. Rows come from a file, so each is made safe.
        public List<RemoteDeployment> Load(string customer, string kind, DateTime nowUtc, out DateTime readUtc)
        {
            readUtc = DateTime.MinValue;
            try
            {
                string path = PathOf(customer, kind);
                if (!File.Exists(path) || new FileInfo(path).Length > MaxFileBytes) return null;
                ListDoc doc;
                using (FileStream f = File.OpenRead(path)) doc = (ListDoc)new DataContractJsonSerializer(typeof(ListDoc)).ReadObject(f);
                if (doc == null || doc.Kind != DocKind || doc.Rows == null) return null;
                if (doc.ReadUtc > nowUtc.AddMinutes(5) || nowUtc - doc.ReadUtc > MaxAge) return null;
                List<RemoteDeployment> l = new List<RemoteDeployment>();
                foreach (ListRowDoc r in doc.Rows)
                {
                    if (r == null || l.Count >= MaxRows) continue;
                    State st = States.Parse(r.State);
                    RemoteDeployment d = new RemoteDeployment();
                    d.Device = r.Device;
                    d.User = r.User;
                    d.Profile = r.Profile;
                    d.State = st;
                    d.StateText = r.StateText;
                    d.StartUtc = r.StartUtc;
                    d.EndUtc = r.EndUtc;
                    d.LastUtc = r.LastUtc;
                    d.Detail = r.Detail;
                    d.Serial = r.Serial;
                    d.EnrollUser = r.EnrollUser;
                    d.Version = r.Version;
                    d.DeviceId = r.DeviceId;
                    d.Replaced = r.Replaced;
                    d.Stopped = r.Stopped;
                    if (d.LastUtc < nowUtc - MaxAge) continue;
                    l.Add(d.Clean());
                }
                readUtc = doc.ReadUtc;
                return l;
            }
            catch (Exception) { return null; }
        }

        // Takes the rows of some devices out of the kept lists of a customer. Returns how many rows went. With count set,
        // nothing is changed and the rows that would go are counted.
        public int RemoveDevices(string customer, IList<string> devices, bool count)
        {
            List<string> paths = new List<string>();
            foreach (string kind in new string[] { OverviewKinds.Agents, OverviewKinds.Sccm }) paths.Add(PathOf(customer, kind));
            return RemoveRows(paths, devices, count);
        }

        // The same for one device in the lists of every customer (Forget a device on this PC).
        public int RemoveEverywhere(string device, bool count)
        {
            string d = (device ?? "").Trim();
            if (d.Length == 0) return 0;
            try { return Directory.Exists(folder) ? RemoveRows(Directory.GetFiles(folder, "*.json"), new string[] { d }, count) : 0; }
            catch (Exception) { return 0; }
        }

        // Deletes the lists that are not used any more: older than MaxAge, or of a customer that is not in customers (null:
        // not known, so only the age counts). Returns how many files went.
        public int Tidy(ICollection<string> customers, DateTime nowUtc)
        {
            int n = 0;
            try
            {
                if (!Directory.Exists(folder)) return 0;
                HashSet<string> keep = null;
                if (customers != null)
                {
                    keep = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (string c in customers)
                        foreach (string kind in new string[] { OverviewKinds.Agents, OverviewKinds.Sccm }) keep.Add(FileName(c, kind));
                }
                foreach (string f in Directory.GetFiles(folder))
                {
                    try
                    {
                        if (nowUtc - File.GetLastWriteTimeUtc(f) <= MaxAge && (keep == null || keep.Contains(Path.GetFileName(f)))) continue;
                        File.Delete(f);
                        n++;
                    }
                    catch (Exception) { }
                }
            }
            catch (Exception) { }
            return n;
        }

        static int RemoveRows(IList<string> paths, IList<string> devices, bool count)
        {
            int n = 0;
            if (devices == null || devices.Count == 0) return 0;
            HashSet<string> names = new HashSet<string>(devices, StringComparer.OrdinalIgnoreCase);
            foreach (string path in paths)
            {
                try
                {
                    if (!File.Exists(path) || new FileInfo(path).Length > MaxFileBytes) continue;
                    ListDoc doc;
                    using (FileStream f = File.OpenRead(path)) doc = (ListDoc)new DataContractJsonSerializer(typeof(ListDoc)).ReadObject(f);
                    if (doc == null || doc.Kind != DocKind || doc.Rows == null) continue;
                    int gone = doc.Rows.RemoveAll(delegate (ListRowDoc r) { return r != null && r.Device != null && names.Contains(r.Device.Trim()); });
                    n += gone;
                    if (gone == 0 || count) continue;
                    using (MemoryStream ms = new MemoryStream())
                    {
                        new DataContractJsonSerializer(typeof(ListDoc)).WriteObject(ms, doc);
                        LocalFiles.Write(path, Encoding.UTF8.GetString(ms.ToArray()), new UTF8Encoding(false));
                    }
                }
                catch (Exception) { }
            }
            return n;
        }

        // The customer has another name: its lists go with it, in place of what was there.
        public void Rename(string from, string to)
        {
            foreach (string kind in new string[] { OverviewKinds.Agents, OverviewKinds.Sccm })
            {
                try
                {
                    string a = PathOf(from, kind), b = PathOf(to, kind);
                    if (string.Equals(a, b, StringComparison.OrdinalIgnoreCase)) continue;
                    File.Delete(b);
                    if (File.Exists(a)) File.Move(a, b);
                }
                catch (Exception) { }
            }
        }

        // Removes what is kept for a customer (every kind).
        public void Forget(string customer)
        {
            try
            {
                foreach (string kind in new string[] { OverviewKinds.Agents, OverviewKinds.Sccm })
                {
                    string p = PathOf(customer, kind);
                    if (File.Exists(p)) File.Delete(p);
                }
            }
            catch (Exception) { }
        }
    }
}
