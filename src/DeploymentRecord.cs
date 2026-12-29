namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Text;
    using System.Text.RegularExpressions;

    // One small record of a finished deployment, kept 13 months in history/<session>.json next to the sessions, so
    // Statistics and reports reach back further than the sessions and logs are kept. It holds only the device name, the
    // customer (the tenant the device knows; TrackVice shows the customer it reads it for), the kind, the profile or task
    // sequence, start, end, duration, result, the number of items, the failed item's name, ID and error code, and the
    // agent version: no log lines, command lines, script output or user names. The whole record is also the blob's
    // metadata, so one listing reads every record without downloading them.
    public sealed class DeploymentRecord
    {
        public const string Prefix = Retention.HistoryPrefix;
        public const string Format = "1";
        public const int MaxText = 200;
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        static readonly Regex SafeId = new Regex("^[A-Za-z0-9._:{}-]{1,128}$", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
        static readonly Regex SidRx = new Regex("^[A-Za-z0-9._-]{1,80}$", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));

        public string Id = "", Device = "", Customer = "", Kind = "", Profile = "", Result = "", FailedItem = "", FailedId = "", ErrorCode = "", AgentVersion = "";
        // The start of the run in the blob's name (yyyyMMddHHmmss) for a record of one run of a session that is used again
        // (a task sequence keeps the session ID of the device, so each new run would replace the record before). Empty for
        // a record per session.
        public string Run = "";
        public DateTime? StartUtc, EndUtc;
        public double Seconds;
        public int Items, Failed;

        // The keys of the metadata and of the JSON. Nothing else is read or written.
        public static readonly string[] Keys = { "v", "computer", "customer", "kind", "profile", "started", "ended", "seconds", "result", "items", "failed", "faileditem", "failedid", "error", "version" };

        public static string BlobName(string sessionId)
        {
            return Prefix + sessionId + ".json";
        }

        // The blob of one run: history/<session>~<start>.json.
        public static string BlobName(string sessionId, DateTime startUtc)
        {
            return Prefix + sessionId + RunMark + RunStamp(startUtc) + ".json";
        }

        public const char RunMark = '~';
        static readonly Regex RunRx = new Regex("^[0-9]{14}$", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));

        public static string RunStamp(DateTime t)
        {
            return t.ToUniversalTime().ToString("yyyyMMddHHmmss", Inv);
        }

        // The run stamp of a history blob's name, or "" for a record per session.
        public static string RunOf(string blob)
        {
            if (string.IsNullOrEmpty(blob) || !blob.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase) || !blob.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) return "";
            string n = blob.Substring(Prefix.Length, blob.Length - Prefix.Length - ".json".Length);
            int k = n.LastIndexOf(RunMark);
            if (k < 0) return "";
            string stamp = n.Substring(k + 1);
            return Match(RunRx, stamp) ? stamp : "";
        }

        // The session ID of a session blob such as sessions/<id>.json.gz, or of a history blob; null for other names.
        public static string IdOf(string blob)
        {
            if (string.IsNullOrEmpty(blob)) return null;
            string n = blob;
            if (n.StartsWith(AgentData.Prefix, StringComparison.OrdinalIgnoreCase) && n.EndsWith(".json.gz", StringComparison.OrdinalIgnoreCase))
                n = n.Substring(AgentData.Prefix.Length, n.Length - AgentData.Prefix.Length - ".json.gz".Length);
            else if (n.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase) && n.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            {
                string run = RunOf(n);
                n = n.Substring(Prefix.Length, n.Length - Prefix.Length - ".json".Length);
                if (run.Length > 0) n = n.Substring(0, n.Length - run.Length - 1);
            }
            else return null;
            return Match(SidRx, n) ? n.ToLowerInvariant() : null;
        }

        static bool Match(Regex rx, string s)
        {
            try { return rx.IsMatch(s ?? ""); }
            catch (RegexMatchTimeoutException) { return false; }
        }

        // "Autopilot", "Task sequence", or the kind the session says.
        public static string KindOf(Session s)
        {
            string k = s == null ? "" : s.Kind ?? "";
            if (k.IndexOf("Task sequence", StringComparison.OrdinalIgnoreCase) >= 0) return "Task sequence";
            if (k.IndexOf("Autopilot", StringComparison.OrdinalIgnoreCase) >= 0) return "Autopilot";
            return k;
        }

        // The record of a session whose deployment ended, or null while it runs. last: the agent's last upload, which
        // records an unfinished deployment as Not finished.
        public static DeploymentRecord Of(Session s, string sessionId, DateTime nowUtc, bool last)
        {
            if (s == null || s.Items.Count == 0 || !Match(SidRx, sessionId)) return null;
            string result = CustomerReport.ResultOf(s);
            if (result == ReportResult.None) return null;
            if (result == ReportResult.Running)
            {
                if (!last) return null;
                result = ReportResult.NotFinished;
            }
            // The user's names never go into a record, also where an app or profile is named after the user.
            List<string> redact = new List<string>();
            foreach (string u in new string[] { Who.Upn(s), Who.Name(s), s.User })
                if (!string.IsNullOrEmpty(u)) { redact.Add(u); int at = u.IndexOf('@'); if (at > 1) redact.Add(u.Substring(0, at)); }
            DeploymentRecord r = new DeploymentRecord();
            r.Id = sessionId.ToLowerInvariant();
            r.Device = Txt.Clean(s.Computer ?? "", MaxText, false) ?? "";
            r.Customer = Text(s.GetInfo("Tenant"), redact);
            r.Kind = Text(KindOf(s), redact);
            r.Profile = Text(s.GetInfo("Task sequence") ?? s.GetInfo("Autopilot profile"), redact);
            r.Result = result;
            r.StartUtc = s.FirstUtc;
            DateTime end = CustomerReport.End(s, nowUtc);
            r.EndUtc = r.StartUtc.HasValue && end >= r.StartUtc.Value ? end : (DateTime?)null;
            TimeSpan? total = CustomerReport.Total(s, nowUtc);
            r.Seconds = total.HasValue ? Math.Round(total.Value.TotalSeconds) : 0;
            Item failed = null, passed = null;
            foreach (Item i in s.Items)
            {
                if (i.Expected || i.Key == SccmFeed.RunKey) continue;
                r.Items++;
                if (i.State != State.Failed) continue;
                // A step the task sequence went past is no failed item of the record, only the item named when nothing else failed.
                if (TsOutcome.WentOn(s, i)) { if (passed == null) passed = i; continue; }
                r.Failed++;
                if (failed == null || (i.EndUtc ?? i.LastUtc) < (failed.EndUtc ?? failed.LastUtc)) failed = i;
            }
            if (failed == null) failed = passed;
            if (failed != null)
            {
                r.FailedItem = Text(failed.DisplayName, redact);
                r.FailedId = Match(SafeId, failed.Key) && !Mentions(failed.Key, redact) ? failed.Key : "";
                r.ErrorCode = failed.ExitCode.HasValue && failed.ExitCode.Value != 0 ? Code(failed.ExitCode.Value) : "";
            }
            r.AgentVersion = SemVer.IsValid(s.AppVersion) ? s.AppVersion : "";
            return r;
        }

        // True when an ID holds a part of the user's names, such as anna or hansen in drive-map-for-anna-hansen.
        static bool Mentions(string id, IList<string> redact)
        {
            string l = (id ?? "").ToLowerInvariant();
            foreach (string full in redact)
            {
                // The name, not the domain of a sign-in name: contoso-vpn is not the user's.
                string r = (full ?? "");
                if (r.IndexOf('@') > 0) r = r.Substring(0, r.IndexOf('@'));
                foreach (string part in r.ToLowerInvariant().Split(new char[] { ' ', '.', '@', '\\', '_', '-' }, StringSplitOptions.RemoveEmptyEntries))
                    if (part.Length >= 3 && l.Contains(part)) return true;
            }
            return false;
        }

        static string Text(string s, IList<string> redact)
        {
            return LiveViewText.Clean(s ?? "", MaxText, redact, false) ?? "";
        }

        // 0x80070643, or the number for a value outside 32 bits.
        public static string Code(long code)
        {
            if (code < int.MinValue || code > uint.MaxValue) return code.ToString(Inv);
            return "0x" + unchecked((uint)code).ToString("X8", Inv);
        }

        // What changes when the record changes, so the agent writes it again only then.
        public string Signature
        {
            get { return Result + "|" + Items + "|" + Failed + "|" + Time(EndUtc) + "|" + FailedId + "|" + AgentVersion; }
        }

        static string Time(DateTime? t)
        {
            return t.HasValue ? t.Value.ToUniversalTime().ToString("yyyy'-'MM'-'dd'T'HH':'mm':'ss'Z'", Inv) : "";
        }

        // Azure keeps at most 8 KB of metadata per blob, names and values together, and the store sends each value
        // URI-escaped (a character outside ASCII up to 9 bytes). Each text is cut to MaxMetaBytes escaped, so the whole
        // record stays far below the limit (MaxMetaTotal) whatever the names hold.
        public const int MaxMetaBytes = 600, MaxMetaTotal = 4096;

        public static string Fit(string s, int maxEscaped)
        {
            if (string.IsNullOrEmpty(s) || Uri.EscapeDataString(s).Length <= maxEscaped) return s ?? "";
            string cut = LiveViewText.Cut;
            int n = s.Length;
            while (n > 0)
            {
                n--;
                if (n > 0 && char.IsLowSurrogate(s[n]) && char.IsHighSurrogate(s[n - 1])) n--;
                string t = s.Substring(0, n).TrimEnd() + cut;
                if (Uri.EscapeDataString(t).Length <= maxEscaped) return t;
            }
            return "";
        }

        // The escaped size of the metadata as the store sends it: names and values.
        public static int MetaBytes(Dictionary<string, string> m)
        {
            int n = 0;
            foreach (KeyValuePair<string, string> kv in m) n += kv.Key.Length + Uri.EscapeDataString(kv.Value ?? "").Length;
            return n;
        }

        public Dictionary<string, string> Meta()
        {
            Dictionary<string, string> m = new Dictionary<string, string>();
            m["v"] = Format;
            m["computer"] = Fit(Device, MaxMetaBytes);
            m["customer"] = Fit(Customer, MaxMetaBytes);
            m["kind"] = Fit(Kind, MaxMetaBytes);
            m["profile"] = Fit(Profile, MaxMetaBytes);
            m["started"] = Time(StartUtc);
            m["ended"] = Time(EndUtc);
            m["seconds"] = Seconds.ToString("0", Inv);
            m["result"] = Result;
            m["items"] = Items.ToString(Inv);
            m["failed"] = Failed.ToString(Inv);
            m["faileditem"] = Fit(FailedItem, MaxMetaBytes);
            m["failedid"] = FailedId;
            m["error"] = ErrorCode;
            m["version"] = AgentVersion;
            return m;
        }

        public byte[] Json()
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            foreach (KeyValuePair<string, string> kv in Meta()) d[kv.Key] = kv.Value;
            return new UTF8Encoding(false).GetBytes(SetupJson.Write(d));
        }

        // A record as the store lists it. Anyone with the upload link can write one, so every value is cleaned as the
        // list cleans the summary of a session. Null for a name or record that is not one TrackVice writes.
        public static DeploymentRecord FromEntry(StoreEntry e)
        {
            if (e == null || e.Name == null || !Stores.SafeName(e.Name)) return null;
            string id = IdOf(e.Name);
            if (id == null || !e.Name.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase)) return null;
            DeploymentRecord r = new DeploymentRecord();
            r.Id = id;
            r.Run = RunOf(e.Name);
            r.Device = Str(e, "computer");
            if (r.Device.Length == 0) return null;
            r.Customer = Str(e, "customer");
            r.Kind = Str(e, "kind");
            r.Profile = Str(e, "profile");
            r.Result = ResultText(Str(e, "result"));
            r.StartUtc = TimeOf(e, "started");
            r.EndUtc = TimeOf(e, "ended");
            if (!r.StartUtc.HasValue) return null;
            if (r.EndUtc.HasValue && r.EndUtc.Value < r.StartUtc.Value) r.EndUtc = null;
            double sec;
            string v;
            if (e.Meta.TryGetValue("seconds", out v) && double.TryParse(v, NumberStyles.Float, Inv, out sec) && sec > 0 && sec < 3650.0 * 86400) r.Seconds = Math.Round(sec);
            r.Items = Int(e, "items");
            r.Failed = Math.Min(Int(e, "failed"), r.Items);
            r.FailedItem = Str(e, "faileditem");
            string fid = Str(e, "failedid");
            r.FailedId = Match(SafeId, fid) ? fid : "";
            string code = Str(e, "error");
            r.ErrorCode = Regex.IsMatch(code, "^(0x[0-9A-Fa-f]{1,16}|-?[0-9]{1,20})$") ? code : "";
            string ver = Str(e, "version");
            r.AgentVersion = SemVer.IsValid(ver) ? ver : "";
            return r;
        }

        // Only the results TrackVice writes; anything else reads as Not finished.
        static string ResultText(string s)
        {
            foreach (string r in new string[] { ReportResult.Done, ReportResult.DoneWithFailures, ReportResult.Failed, ReportResult.NotFinished })
                if (string.Equals(s, r, StringComparison.Ordinal)) return r;
            return ReportResult.NotFinished;
        }

        static string Str(StoreEntry e, string key)
        {
            string v;
            if (!e.Meta.TryGetValue(key, out v) || v == null) return "";
            return Txt.Clean(AgentData.ListText(v) ?? "", MaxText, false) ?? "";
        }

        static int Int(StoreEntry e, string key)
        {
            string v;
            int n;
            return e.Meta.TryGetValue(key, out v) && int.TryParse(v, NumberStyles.Integer, Inv, out n) && n > 0 ? Math.Min(n, 100000) : 0;
        }

        static DateTime? TimeOf(StoreEntry e, string key)
        {
            string v;
            DateTime t;
            if (!e.Meta.TryGetValue(key, out v) || !DateTime.TryParse(v, Inv, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out t)) return null;
            if (t.Year < 2001 || t.Year > 2200) return null;
            return DateTime.SpecifyKind(t, DateTimeKind.Utc);
        }

        public DeploymentRecord Copy()
        {
            return (DeploymentRecord)MemberwiseClone();
        }

        public bool Finished
        {
            get { return Result == ReportResult.Done || Result == ReportResult.DoneWithFailures || Result == ReportResult.Failed; }
        }
    }

    // The history records of each store, listed at most every Keep. The whole list is kept (every record of 13 months)
    // and filtered by the time asked, so 30 days and 12 months read the same listing.
    public static class HistoryCache
    {
        public static TimeSpan Keep = TimeSpan.FromMinutes(10);
        public const int MaxStores = 64;
        sealed class Listed { public List<DeploymentRecord> All; public DateTime ReadUtc; }
        static readonly Dictionary<string, Listed> lists = new Dictionary<string, Listed>(StringComparer.OrdinalIgnoreCase);
        static readonly object gate = new object();
        public static int Reads;

        public static List<DeploymentRecord> Get(ISessionStore store, DateTime sinceUtc, string customer, DateTime nowUtc)
        {
            if (store == null) return new List<DeploymentRecord>();
            string key = store.GetType().Name + "|" + (store.Title ?? "");
            Listed l;
            lock (gate)
            {
                if (!lists.TryGetValue(key, out l) || nowUtc - l.ReadUtc >= Keep || nowUtc < l.ReadUtc) l = null;
            }
            if (l == null)
            {
                l = new Listed();
                l.All = DeploymentRecords.List(store, DateTime.MinValue, null);
                l.ReadUtc = nowUtc;
                lock (gate)
                {
                    Reads++;
                    if (lists.Count >= MaxStores) lists.Clear();
                    lists[key] = l;
                }
            }
            List<DeploymentRecord> r = new List<DeploymentRecord>();
            foreach (DeploymentRecord d in l.All)
            {
                if (!d.StartUtc.HasValue || d.StartUtc.Value < sinceUtc) continue;
                DeploymentRecord c = d.Copy();
                if (!string.IsNullOrEmpty(customer)) c.Customer = customer;
                r.Add(c);
            }
            return r;
        }

        public static void Clear()
        {
            lock (gate) lists.Clear();
        }
    }

    // Reading, merging and deleting the history records.
    public static class DeploymentRecords
    {
        // The most records one listing gives: a year of a large customer.
        public const int MaxRecords = 100000;

        // The records of a store that started at or after sinceUtc, newest first. customer, when given, is put in each
        // record: the store is that customer's.
        public static List<DeploymentRecord> List(ISessionStore store, DateTime sinceUtc, string customer)
        {
            List<DeploymentRecord> l = new List<DeploymentRecord>();
            if (store == null) return l;
            List<StoreEntry> entries;
            try { entries = store.List(DeploymentRecord.Prefix); }
            catch (StoreMissingException) { return l; }
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (StoreEntry e in entries)
            {
                if (l.Count >= MaxRecords) break;
                DeploymentRecord r = DeploymentRecord.FromEntry(e);
                if (r == null || r.StartUtc.Value < sinceUtc || !seen.Add(r.Id + "|" + r.Run)) continue;
                if (!string.IsNullOrEmpty(customer)) r.Customer = customer;
                l.Add(r);
            }
            l.Sort(delegate (DeploymentRecord a, DeploymentRecord b) { return b.StartUtc.Value.CompareTo(a.StartUtc.Value); });
            return l;
        }

        // The session IDs of upload names, to leave out the records of sessions that were read.
        public static HashSet<string> Ids(IEnumerable<string> blobs)
        {
            HashSet<string> s = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (blobs == null) return s;
            foreach (string b in blobs)
            {
                string id = DeploymentRecord.IdOf(b);
                if (id != null) s.Add(id);
            }
            return s;
        }

        // The records whose session is not among those read: each deployment counts once.
        public static List<DeploymentRecord> Without(IEnumerable<DeploymentRecord> records, HashSet<string> sessionIds)
        {
            List<DeploymentRecord> l = new List<DeploymentRecord>();
            if (records == null) return l;
            foreach (DeploymentRecord r in records)
                if (r != null && (sessionIds == null || !sessionIds.Contains(r.Id))) l.Add(r);
            return l;
        }

        // How far before the start of a session that was read a record of one run may start and still be that run.
        public static readonly TimeSpan SameRun = TimeSpan.FromMinutes(5);

        // The session IDs of upload names with the start of each session read, to leave out only the records of the runs
        // that were read. A session read without a start is given null.
        public static Dictionary<string, DateTime?> Starts(IList<string> blobs, IList<DateTime?> starts)
        {
            Dictionary<string, DateTime?> d = new Dictionary<string, DateTime?>(StringComparer.OrdinalIgnoreCase);
            if (blobs == null) return d;
            for (int i = 0; i < blobs.Count; i++)
            {
                string id = DeploymentRecord.IdOf(blobs[i]);
                if (id == null) continue;
                DateTime? t = starts != null && i < starts.Count ? starts[i] : null;
                DateTime? have;
                if (d.TryGetValue(id, out have)) d[id] = !have.HasValue || !t.HasValue ? null : (t.Value < have.Value ? t : have);
                else d[id] = t;
            }
            return d;
        }

        // True when a record is of a session that was read: a record per session by its ID, a record of one run when
        // it started with the session read or later. An earlier run of a task sequence on the same device is not.
        public static bool Covered(DeploymentRecord r, Dictionary<string, DateTime?> sessions)
        {
            DateTime? t;
            if (r == null || sessions == null || !sessions.TryGetValue(r.Id, out t)) return false;
            if (string.IsNullOrEmpty(r.Run) || !t.HasValue || !r.StartUtc.HasValue) return true;
            return r.StartUtc.Value >= t.Value - SameRun;
        }

        public static List<DeploymentRecord> NotRead(IEnumerable<DeploymentRecord> records, Dictionary<string, DateTime?> sessions)
        {
            List<DeploymentRecord> l = new List<DeploymentRecord>();
            if (records == null) return l;
            foreach (DeploymentRecord r in records)
                if (r != null && !Covered(r, sessions)) l.Add(r);
            return l;
        }

        // The records of a side (DeviceSides), as Statistics and the report filter them. A record of another kind (no side
        // known) only shows under both.
        public static List<DeploymentRecord> OfSide(IEnumerable<DeploymentRecord> records, string side)
        {
            List<DeploymentRecord> l = new List<DeploymentRecord>();
            if (records == null) return l;
            foreach (DeploymentRecord r in records)
                if (r != null && DeviceSides.Matches(DeviceSides.OfKind(r.Kind), side)) l.Add(r);
            return l;
        }

        // The history records of the agent sources the filter shows (its customer and side), since a time, each with the
        // customer of its source. A source that cannot be read gives none.
        public static List<DeploymentRecord> For(IEnumerable<IOverviewSource> sources, OverviewFilter f, DateTime sinceUtc)
        {
            List<DeploymentRecord> l = new List<DeploymentRecord>();
            if (sources == null) return l;
            foreach (IOverviewSource src in sources)
            {
                if (src == null || src.Kind != OverviewKinds.Agents) continue;
                if (f != null && !string.IsNullOrEmpty(f.Customer) && !string.Equals(f.Customer, src.Customer, StringComparison.OrdinalIgnoreCase)) continue;
                AgentCatalog c;
                try { c = src.Catalog as AgentCatalog; }
                catch (Exception) { continue; }
                if (c == null) continue;
                l.AddRange(OfSide(c.History(sinceUtc, src.Customer), f == null ? DeviceSides.Both : f.Side));
            }
            return l;
        }

        // The run Statistics shows for a record.
        public static FleetRun RunOf(DeploymentRecord r)
        {
            FleetRun f = new FleetRun();
            f.Computer = r.Device;
            f.Kind = r.Kind;
            f.Profile = r.Profile;
            f.StartUtc = r.StartUtc;
            f.EndUtc = r.EndUtc;
            f.Items = r.Items;
            f.Failed = r.Failed;
            f.Done = r.Finished ? Math.Max(0, r.Items - r.Failed) : 0;
            f.Running = r.Finished ? 0 : 1;
            f.Seconds = r.Finished ? r.Seconds : 0;
            f.FromHistory = true;
            if (r.FailedItem.Length > 0) f.Slowest = "Failed: " + r.FailedItem + (r.ErrorCode.Length > 0 ? " (" + r.ErrorCode + ")" : "");
            return f;
        }

        // The row of the report over many devices for a record. It has no session, so no page of its own, and no user.
        public static BatchRow RowOf(DeploymentRecord r)
        {
            BatchRow b = new BatchRow();
            b.Device = r.Device;
            b.User = "";
            b.Profile = r.Profile;
            b.Result = r.Result;
            b.StartUtc = r.StartUtc;
            b.EndUtc = r.EndUtc;
            b.Seconds = r.Seconds;
            b.OnlyWentOn = r.Result == ReportResult.DoneWithFailures && r.Failed == 0;
            b.FromHistory = true;
            b.RecordKey = r.Id + "|" + r.Run;
            return b;
        }

        // ---------- deleting ----------

        // Deletes every record in a container with a link that has Delete and List (dl). Returns how many were deleted.
        public static int DeleteAll(IWeb web, string containerLink)
        {
            int q = (containerLink ?? "").IndexOf('?');
            if (q < 0 || !containerLink.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) throw new SetupException("The link has no access token.");
            string container = containerLink.Substring(0, q).TrimEnd('/'), sas = containerLink.Substring(q + 1);
            int n = 0;
            string marker = null;
            for (int page = 0; page < 1000; page++)
            {
                WebCall c = new WebCall();
                c.Url = container + "?restype=container&comp=list&prefix=" + Uri.EscapeDataString(DeploymentRecord.Prefix) + (marker != null ? "&marker=" + Uri.EscapeDataString(marker) : "") + "&" + sas;
                c.Headers["x-ms-version"] = SasLinks.Version;
                WebReply r = web.Send(c);
                if (r.Status == 404) return n;
                if (r.Status != 200) throw new SetupException("The history records could not be listed (HTTP " + r.Status + ").", r.Status, r.Header("x-ms-error-code"));
                System.Xml.XmlDocument doc = new System.Xml.XmlDocument();
                doc.XmlResolver = null;
                try { doc.LoadXml(r.Text ?? ""); }
                catch (System.Xml.XmlException) { throw new SetupException("The storage answered the listing with something that is not a listing."); }
                foreach (System.Xml.XmlNode b in doc.SelectNodes("/EnumerationResults/Blobs/Blob/Name"))
                {
                    string name = b.InnerText;
                    if (!name.StartsWith(DeploymentRecord.Prefix, StringComparison.Ordinal) || !Stores.SafeName(name)) continue;
                    StringBuilder u = new StringBuilder(container);
                    foreach (string part in name.Split('/')) u.Append('/').Append(Uri.EscapeDataString(part));
                    WebCall d = new WebCall();
                    d.Method = "DELETE";
                    d.Url = u.Append('?').Append(sas).ToString();
                    d.Headers["x-ms-version"] = SasLinks.Version;
                    WebReply dr = web.Send(d);
                    if (dr.Status == 202 || dr.Status == 200) n++;
                    else if (dr.Status != 404) throw new SetupException("The history record " + name + " could not be deleted (HTTP " + dr.Status + ").", dr.Status, dr.Header("x-ms-error-code"));
                }
                System.Xml.XmlNode next = doc.SelectSingleNode("/EnumerationResults/NextMarker");
                if (next == null || next.InnerText.Length == 0) return n;
                marker = next.InnerText;
            }
            return n;
        }
    }

    // Writes the history record of the agent's deployment with the upload link it has, once the deployment is done and
    // again when the record changes (something new ran and ended). It never stands in the way of the session upload:
    // a refused write (a receiver that only takes sessions/ and logs/, or a link without Write) is tried a few times,
    // spaced out, and then left alone.
    public sealed class HistoryWriter
    {
        public const int MaxTries = 4;
        readonly ISessionStore store;
        readonly string sid;
        readonly Action<string> log;
        // A record per run (the task sequence agent), named by its start once and kept so.
        readonly bool perRun;
        string written, seen, name;
        int fails;
        DateTime nextTry = DateTime.MinValue;
        public int Writes;
        public bool Off;
        // Whether the storage has a rule that deletes the records (HistoryGate). Null: always, as in tests.
        public Func<DateTime, bool> Allowed;
        // A record that is still to be written: the last try failed or is waiting.
        public bool Pending;

        public HistoryWriter(ISessionStore store, string sessionId, Action<string> log) : this(store, sessionId, log, false) { }

        // perRun: the session ID is used again by the next run on the device (a task sequence), so each run has its own
        // record, history/<session>~<start>.json, and a new run never replaces the record of an earlier one.
        public HistoryWriter(ISessionStore store, string sessionId, Action<string> log, bool perRun)
        {
            this.store = store;
            sid = sessionId;
            this.log = log;
            this.perRun = perRun;
        }

        public string Name
        {
            get { return name; }
        }

        // done: the deployment is done (the agent counts down to its end). last: the agent's last upload.
        public bool Cycle(Session s, bool done, bool last, DateTime nowUtc)
        {
            if (Off || store == null || (!done && !last)) return false;
            if (!last && nowUtc < nextTry) return false;
            if (Allowed != null && !Allowed(nowUtc)) { Pending = false; return false; }
            // Built again only when the session changed: the agent calls this every few seconds for two days.
            string sig = s == null ? "" : AgentData.Signature(s) + "|" + last;
            if (sig == seen) return false;
            DeploymentRecord r;
            try { r = DeploymentRecord.Of(s, sid, nowUtc, last); }
            catch (Exception) { seen = sig; return false; }
            if (r == null || r.Signature == written) { seen = sig; Pending = false; return false; }
            if (name == null) name = perRun && r.StartUtc.HasValue ? DeploymentRecord.BlobName(r.Id, r.StartUtc.Value) : DeploymentRecord.BlobName(r.Id);
            try
            {
                store.Put(name, r.Json(), r.Meta());
                written = r.Signature;
                seen = sig;
                Writes++;
                fails = 0;
                Pending = false;
                if (Writes == 1 && log != null) log("History record written: " + r.Result + ", " + r.Items + " items.");
                return true;
            }
            catch (Exception ex)
            {
                // No network, a busy or failing storage: tried again later, never given up for it. Only a refusal
                // (a receiver that only takes sessions/ and logs/, a link without Write) counts towards leaving it out.
                bool passing = IsPassing(ex);
                Pending = true;
                if (!passing) fails++;
                nextTry = nowUtc.AddMinutes(passing ? 10 : Math.Min(60, 5 * fails));
                if (fails >= MaxTries)
                {
                    Off = true;
                    Pending = false;
                    if (log != null) log("The history record could not be written, so it is left out: " + ex.Message);
                }
                return false;
            }
        }

        // The task sequence agent writes on its last upload only: a write that failed is tried again a few times,
        // spaced out, before the agent ends. Returns true when the record was written (or there was nothing to write).
        public bool Flush(Session s, Func<DateTime> now, int tries, Action<TimeSpan> sleep)
        {
            for (int i = 0; i < tries && Pending && !Off; i++)
            {
                if (sleep != null) sleep(TimeSpan.FromSeconds(Math.Min(60, 15 * (i + 1))));
                seen = null;
                Cycle(s, true, true, now());
            }
            return !Pending;
        }

        static bool IsPassing(Exception ex)
        {
            UploadException u = ex as UploadException;
            return u != null && (u.Kind == UploadFault.Network || u.Kind == UploadFault.Throttled || u.Kind == UploadFault.Server);
        }
    }
}
