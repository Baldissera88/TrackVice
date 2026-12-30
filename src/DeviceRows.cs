namespace TrackVice
{
    using System;
    using System.Collections.Generic;

    // The four chips over the Devices page.
    public static class DeviceChips
    {
        public const string All = "all", Deploying = "deploying", Failed = "failed", Older = "older";
        public static readonly string[] Ids = { All, Deploying, Failed, Older };

        // Unknown or empty -> All.
        public static string Parse(string id)
        {
            if (id != null)
            {
                string s = id.Trim();
                foreach (string c in Ids) if (string.Equals(c, s, StringComparison.OrdinalIgnoreCase)) return c;
            }
            return All;
        }

        public static string Label(string id)
        {
            switch (id)
            {
                case Deploying: return "Deploying";
                case Failed: return "Failed";
                case Older: return "Older agent";
                default: return "All";
            }
        }
    }

    public sealed class DeviceCounts
    {
        public int All, Deploying, Failed, Older;

        public int Of(string chip)
        {
            switch (chip)
            {
                case DeviceChips.Deploying: return Deploying;
                case DeviceChips.Failed: return Failed;
                case DeviceChips.Older: return Older;
                default: return All;
            }
        }
    }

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

        // The devices in a range. Inside the snapshot window (7 days) these are the snapshot devices that were seen in the
        // range. Beyond it, the rows of the range lists (no sessions) are added where the snapshot does not have the same
        // deployment. A device that a newer deployment replaced is history and is left out. Newest first.
        public static List<FoundDevice> Build(OverviewSnapshot snap, List<OverviewDevice> rangeList, OverviewFilter filter, TimeRange range, DateTime nowUtc)
        {
            if (range == null) range = TimeRange.Default;
            if (filter == null) filter = new OverviewFilter();
            DateTime from = range.FromUtc(nowUtc);
            List<OverviewDevice> all = new List<OverviewDevice>();
            HashSet<string> have = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (snap != null)
                foreach (OverviewDevice o in snap.Devices)
                {
                    if (o == null || o.D == null) continue;
                    o.In = snap;
                    all.Add(o);
                    have.Add(KeyOf(o));
                }
            if (!range.InSnapshot && rangeList != null)
                foreach (OverviewDevice o in rangeList)
                {
                    if (o == null || o.D == null) continue;
                    if (!have.Add(KeyOf(o))) continue;
                    all.Add(o);
                }
            OverviewModel.MarkReplaced(all);
            List<FoundDevice> rows = new List<FoundDevice>();
            foreach (OverviewDevice o in all)
            {
                if (o.Superseded || o.Replaced) continue;
                if (o.D.LastUtc < from) continue;
                if (!filter.Shows(o)) continue;
                rows.Add(FoundDevice.Of(o));
            }
            rows.Sort(delegate (FoundDevice a, FoundDevice b)
            {
                int c = b.LastUtc.CompareTo(a.LastUtc);
                return c != 0 ? c : string.Compare(a.Device, b.Device, StringComparison.OrdinalIgnoreCase);
            });
            return rows;
        }

        static string KeyOf(OverviewDevice o)
        {
            string k = !string.IsNullOrEmpty(o.D.Key) ? o.D.Key : o.D.Device ?? "";
            return (o.Kind ?? "") + "|" + (o.Customer ?? "") + "|" + k;
        }

        // What the row is doing now: "deploying", "failed", "done", "quiet" (the agent stopped sending) or "other".
        public const string Deploying = "deploying", Failed = "failed", Done = "done", Quiet = "quiet", Other = "other";

        public static string StateOf(FoundDevice f, DateTime nowUtc)
        {
            if (f == null) return Other;
            OverviewDevice o = f.Loaded;
            if (o == null)
            {
                if (f.State == State.Failed) return Failed;
                if (States.IsActive(f.State)) return Deploying;
                return f.State == State.Succeeded ? Done : Other;
            }
            if (o.Running(nowUtc)) return Deploying;
            if (o.Silent) return Quiet;
            if (o.HasFailed) return Failed;
            if (o.Finished(nowUtc)) return Done;
            return Other;
        }

        // Failed counts a device that still runs with a failed step too, so the chip finds every device with a failure.
        public static bool HasFailed(FoundDevice f)
        {
            if (f == null) return false;
            return f.Loaded != null ? f.Loaded.HasFailed && !f.Loaded.Replaced : f.State == State.Failed;
        }

        // The words in the State column: "Deploying 88 %", "Failed", "Done", "Stopped sending", or the source's own text.
        public static string StateLabel(FoundDevice f, DateTime nowUtc)
        {
            switch (StateOf(f, nowUtc))
            {
                case Deploying:
                    OverviewDevice o = f.Loaded;
                    if (o != null && o.S != null && o.S.Items.Count > 0)
                    {
                        try
                        {
                            int? p = DevicePercent.Of(o, nowUtc);
                            string how = p.HasValue ? p.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) + " %" : DevicePercent.StepText(o.S, nowUtc).ToLowerInvariant();
                            int failed = TsOutcome.Failing(o.S);
                            return (p.HasValue || how.Length == 0 ? "Deploying " + how : "Deploying, " + how).TrimEnd() + (failed > 0 ? ", " + failed.ToString(System.Globalization.CultureInfo.InvariantCulture) + " failed" : "");
                        }
                        catch (Exception) { }
                    }
                    return "Deploying";
                case Failed: return "Failed";
                case Done: return "Done";
                case Quiet: return "Stopped sending";
                default:
                    return string.IsNullOrEmpty(f.StateText) ? "Waiting" : f.StateText;
            }
        }

        public static bool IsOlder(FoundDevice f, string published)
        {
            return f != null && AgentVersions.Older(f.AgentVersion, published);
        }

        public static DeviceCounts Counts(List<FoundDevice> rows, string published, DateTime nowUtc)
        {
            DeviceCounts c = new DeviceCounts();
            if (rows == null) return c;
            foreach (FoundDevice f in rows)
            {
                if (f == null) continue;
                c.All++;
                if (StateOf(f, nowUtc) == Deploying) c.Deploying++;
                if (HasFailed(f)) c.Failed++;
                if (IsOlder(f, published)) c.Older++;
            }
            return c;
        }

        // The rows a chip shows, in the same order.
        public static List<FoundDevice> ForChip(List<FoundDevice> rows, string chip, string published, DateTime nowUtc)
        {
            chip = DeviceChips.Parse(chip);
            List<FoundDevice> l = new List<FoundDevice>();
            if (rows == null) return l;
            foreach (FoundDevice f in rows)
            {
                if (f == null) continue;
                bool ok = chip == DeviceChips.All
                    || (chip == DeviceChips.Deploying && StateOf(f, nowUtc) == Deploying)
                    || (chip == DeviceChips.Failed && HasFailed(f))
                    || (chip == DeviceChips.Older && IsOlder(f, published));
                if (ok) l.Add(f);
            }
            return l;
        }

        // Every word of the query must be found (device, serial number, user, profile, customer, note).
        public static List<FoundDevice> Search(List<FoundDevice> rows, string query)
        {
            List<FoundDevice> l = new List<FoundDevice>();
            if (rows == null) return l;
            foreach (FoundDevice f in rows) if (f != null && DeviceSearch.Matches(f, query)) l.Add(f);
            return l;
        }

        // Made-up devices for pictures and tests of the page: the Overview demo, and a few more that only a list knows.
        public static OverviewSnapshot Demo(DateTime nowUtc)
        {
            OverviewSnapshot snap = new OverviewLoader(OverviewDemo.Sources(nowUtc)).Read(nowUtc, true);
            string[][] more =
            {
                new string[] { "Northwind", "NW-PC0021", "Succeeded", "-2", "2.9.0", "Task sequence · Windows 11 24H2" },
                new string[] { "Northwind", "NW-PC0019", "Succeeded", "-3", "2.9.0", "Task sequence · Windows 11 24H2" },
                new string[] { "Adatum", "ADATUM-LT009", "Failed", "-5", "2.8.1", "Autopilot · Adatum standard" },
                new string[] { "Woodgrove", "WG-KIOSK03", "Succeeded", "-26", "2.9.0", "Self-deploying · Woodgrove kiosk" },
                new string[] { "Woodgrove", "WG-KIOSK07", "Installing", "-0.1", "2.8.2", "Self-deploying · Woodgrove kiosk" },
            };
            foreach (string[] m in more)
            {
                RemoteDeployment d = new RemoteDeployment();
                d.Key = "demo/" + m[1];
                d.Device = m[1];
                d.State = (State)Enum.Parse(typeof(State), m[2]);
                d.StateText = States.Label(d.State);
                d.LastUtc = nowUtc.AddHours(double.Parse(m[3], System.Globalization.CultureInfo.InvariantCulture));
                d.StartUtc = d.LastUtc.AddMinutes(-40);
                d.Version = m[4];
                d.Profile = m[5];
                d.User = "Autopilot";
                OverviewDevice o = new OverviewDevice();
                o.Customer = m[0];
                o.Kind = OverviewKinds.Agents;
                o.D = d;
                snap.Devices.Add(o);
                if (!snap.Customers.Contains(m[0])) snap.Customers.Add(m[0]);
            }
            return snap;
        }

        // "in the last 3 days", "today", "in the last 12 months".
        // The line of an empty Devices list. A PC with nothing set up says the one next step.
        public static string EmptyText(OverviewSnapshot snap, bool filtered, TimeRange range)
        {
            if (snap == null) return "Reading the devices\u2026";
            if (filtered) return "No device matches.";
            if (!snap.Agents && !snap.Sccm) return NothingSetUp + " " + IntuneHint;
            return "No devices " + RangeText(range) + "." + RangeHint(range);
        }

        public const string NothingSetUp = "Nothing set up yet. Choose Set up a customer on the Customers page.";
        // This list holds devices with the agent and task sequences of a site. A customer that only reads from Intune has
        // its devices in the Intune list, so the empty page says where that is.
        public const string IntuneHint = "To read the devices Intune is setting up, with nothing installed, choose Intune list\u2026 above.";

        // The next step under an empty range: when a device shows, and where older ones are. Nothing for the longest range.
        public static string RangeHint(TimeRange range)
        {
            if (range == null) range = TimeRange.Default;
            string wait = " A device shows here a few minutes after its setup starts.";
            return range == TimeRange.Year ? wait : wait + " For older ones, choose a longer range at the top right.";
        }

        public static string RangeText(TimeRange r)
        {
            if (r == null) r = TimeRange.Default;
            if (r == TimeRange.Today) return "today";
            string l = r.Label;
            return "in the " + char.ToLowerInvariant(l[0]) + l.Substring(1);
        }

        // "48 in the last 3 days", "1 today".
        public static string Subtitle(int count, TimeRange r)
        {
            return count.ToString(System.Globalization.CultureInfo.InvariantCulture) + " " + RangeText(r);
        }

        // The page state kept in the Back list: "chip=failed" and, when typed, ";q=text". Semicolons in the text are dropped.
        public static string SaveState(string chip, string query)
        {
            chip = DeviceChips.Parse(chip);
            string q = (query ?? "").Trim().Replace(";", " ");
            if (chip == DeviceChips.All && q.Length == 0) return null;
            return "chip=" + chip + (q.Length > 0 ? ";q=" + q : "");
        }

        public static void ParseState(string state, out string chip, out string query)
        {
            chip = DeviceChips.All;
            query = "";
            if (string.IsNullOrEmpty(state)) return;
            foreach (string part in state.Split(';'))
            {
                int eq = part.IndexOf('=');
                if (eq <= 0) continue;
                string k = part.Substring(0, eq).Trim(), v = part.Substring(eq + 1);
                if (k == "chip") chip = DeviceChips.Parse(v);
                else if (k == "q") query = v.Trim();
            }
        }
    }

    // The device lists of the sources for a range beyond the snapshot window (lists only, no sessions). Read again only
    // after the source's list cadence, one entry per source and range id, all dropped when the set of sources changes.
    // A source that cannot be read keeps the rows of its last good read.
    public sealed class RangeListCache
    {
        // Why lists could not be read, as the Overview says it: "Contoso, devices with the agent: Sign in again." A lost
        // connection is left out (the offline line says it). Empty when every failure was a lost connection.
        public static string FailedReasons(IEnumerable<KeyValuePair<IOverviewSource, Exception>> failed)
        {
            List<string> l = new List<string>();
            if (failed == null) return "";
            foreach (KeyValuePair<IOverviewSource, Exception> f in failed)
            {
                if (f.Value == null || ConnectionLoss.Is(f.Value)) continue;
                string who = f.Key == null ? "" : (string.IsNullOrEmpty(f.Key.Customer) ? "" : f.Key.Customer + ", ") + OverviewLoader.KindName(f.Key.Kind) + ": ";
                string t = who + StorageReach.Message(f.Value.Message);
                if (!l.Contains(t)) l.Add(t);
            }
            return string.Join("; ", l.ToArray());
        }

        // The end of the Devices note: " 1 list could not be read: <reason>. The rows of the last read stay."
        public static string FailedNote(int failures, string reasons)
        {
            if (failures <= 0) return "";
            string n = " " + failures + (failures == 1 ? " list" : " lists") + " could not be read";
            if (string.IsNullOrEmpty(reasons)) return n + ", so the rows of the last read stay.";
            return n + ": " + reasons.Trim().TrimEnd('.') + ". The rows of the last read stay.";
        }

        sealed class Entry
        {
            public List<OverviewDevice> Rows;
            public DateTime ReadUtc;
        }

        public sealed class Result
        {
            public readonly List<OverviewDevice> Rows = new List<OverviewDevice>();
            // The sources that could not be read, and why.
            public readonly List<KeyValuePair<IOverviewSource, Exception>> Failed = new List<KeyValuePair<IOverviewSource, Exception>>();
            // How many lists were read from the source now, and how many came from the cache.
            public int Read, Reused;
            public bool AnyGood { get { return Read + Reused > 0; } }
        }

        readonly object gate = new object();
        readonly Dictionary<string, Entry> entries = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
        string signature;

        // Devices hidden from the dashboard are left out of the rows, also of rows kept from before they were hidden.
        // Set to another list in the tests.
        public HiddenDevices Hidden = HiddenDevices.Shared;

        void AddShown(List<OverviewDevice> to, List<OverviewDevice> rows)
        {
            if (rows == null) return;
            foreach (OverviewDevice o in rows)
            {
                if (o != null && Hidden != null && o.D != null && Hidden.Is(o.Customer, o.D.Device)) continue;
                to.Add(o);
            }
        }

        public static string Signature(IList<IOverviewSource> sources)
        {
            System.Text.StringBuilder b = new System.Text.StringBuilder();
            if (sources != null)
                foreach (IOverviewSource s in sources) if (s != null) b.Append(s.Customer ?? "").Append('|').Append(s.Kind ?? "").Append(';');
            return b.ToString();
        }

        public int Count
        {
            get { lock (gate) return entries.Count; }
        }

        public void Clear()
        {
            lock (gate) { entries.Clear(); signature = null; }
        }

        // Reads what is due. Call it off the UI thread: a list read can take long.
        public Result Read(IList<IOverviewSource> sources, TimeRange range, DateTime nowUtc, bool force)
        {
            Result r = new Result();
            if (sources == null) return r;
            if (range == null) range = TimeRange.Default;
            string sig = Signature(sources);
            lock (gate)
            {
                if (sig != signature) { entries.Clear(); signature = sig; }
            }
            DateTime from = range.FromUtc(nowUtc);
            // What is due is read side by side, each source no longer than ListTimeout (3.1.6): one that does not answer
            // delays no other. Its rows of the last read stay, and its answer is kept for the next read when it comes late.
            List<IOverviewSource> due = new List<IOverviewSource>();
            List<string> dueKeys = new List<string>();
            List<Entry> before = new List<Entry>();
            // In the order of the sources, as before: what was reused, and the place of each read.
            List<object> order = new List<object>();
            foreach (IOverviewSource src in sources)
            {
                if (src == null) continue;
                string key = range.Id + "|" + (src.Customer ?? "") + "|" + (src.Kind ?? "");
                Entry e;
                bool out_;
                lock (gate)
                {
                    entries.TryGetValue(key, out e);
                    out_ = busy.Contains(key);
                }
                int every = Math.Max(1, src.RefreshSeconds - 2);
                if (!force && e != null && nowUtc - e.ReadUtc < TimeSpan.FromSeconds(every))
                {
                    r.Reused++;
                    order.Add(e);
                    continue;
                }
                if (out_)
                {
                    // Its last read has not come back yet: no second one is started.
                    r.Failed.Add(new KeyValuePair<IOverviewSource, Exception>(src, new TimeoutException(NotAnswered(src))));
                    if (e != null) order.Add(e);
                    continue;
                }
                lock (gate) busy.Add(key);
                order.Add(due.Count);
                due.Add(src);
                dueKeys.Add(key);
                before.Add(e);
            }
            Entry[] got = new Entry[due.Count];
            Exception[] failed = new Exception[due.Count];
            Action<int> read = delegate (int i)
            {
                IOverviewSource src = due[i];
                try
                {
                    List<RemoteDeployment> l = src.List(from) ?? new List<RemoteDeployment>();
                    Entry n = new Entry();
                    n.ReadUtc = nowUtc;
                    n.Rows = new List<OverviewDevice>(l.Count);
                    foreach (RemoteDeployment d in l)
                    {
                        if (d == null) continue;
                        OverviewDevice o = new OverviewDevice();
                        o.Customer = src.Customer;
                        o.Kind = src.Kind;
                        o.D = d;
                        o.Source = src;
                        n.Rows.Add(o);
                    }
                    lock (gate)
                    {
                        // The sources changed while this read was out: its rows belong to no list any more.
                        if (signature == sig) entries[dueKeys[i]] = n;
                        got[i] = n;
                    }
                }
                catch (Exception ex) { lock (gate) failed[i] = ex; }
                finally { lock (gate) busy.Remove(dueKeys[i]); }
            };
            bool[] back = new bool[due.Count];
            if (ListTimeout <= TimeSpan.Zero || due.Count == 0)
            {
                for (int i = 0; i < due.Count; i++) { read(i); back[i] = true; }
            }
            else back = TimedRuns.Run(due.Count, OverviewLoader.ListParallel, ListTimeout, read);
            foreach (object at in order)
            {
                Entry kept = at as Entry;
                if (kept != null) { AddShown(r.Rows, kept.Rows); continue; }
                int i = (int)at;
                Entry n;
                Exception ex;
                lock (gate) { n = got[i]; ex = failed[i]; }
                if (n != null)
                {
                    r.Read++;
                    AddShown(r.Rows, n.Rows);
                    continue;
                }
                if (ex == null && !back[i]) ex = new TimeoutException(NotAnswered(due[i]));
                r.Failed.Add(new KeyValuePair<IOverviewSource, Exception>(due[i], ex ?? new TimeoutException(NotAnswered(due[i]))));
                if (before[i] != null) AddShown(r.Rows, before[i].Rows);
            }
            return r;
        }

        // How long one source may take for its list before the others are shown without it.
        public TimeSpan ListTimeout = TimeSpan.FromSeconds(20);
        // The lists that are being read now, by their key.
        readonly HashSet<string> busy = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        static string NotAnswered(IOverviewSource src)
        {
            string name = !string.IsNullOrEmpty(src.Customer) ? src.Customer : src.Kind == OverviewKinds.Sccm ? "SMS Provider" : "Storage";
            return name + " did not answer in time.";
        }

        // The rows kept now for a range, without reading.
        // Whether the lists of a range were read (some may have failed), so Rows means the range and not nothing yet.
        public bool Has(TimeRange range)
        {
            if (range == null) range = TimeRange.Default;
            string prefix = range.Id + "|";
            lock (gate)
                foreach (string k in entries.Keys)
                    if (k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        public List<OverviewDevice> Rows(TimeRange range)
        {
            List<OverviewDevice> l = new List<OverviewDevice>();
            if (range == null) range = TimeRange.Default;
            string prefix = range.Id + "|";
            lock (gate)
                foreach (KeyValuePair<string, Entry> kv in entries)
                    if (kv.Key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) AddShown(l, kv.Value.Rows);
            return l;
        }
    }
}
