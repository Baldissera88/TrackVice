namespace TrackVice
{
    using System;
    using System.Collections.Generic;

    public static class OverviewKinds
    {
        public const string Agents = "agents", Sccm = "sccm";
    }

    // One place Overview reads devices from: the agent uploads of a customer, or the task sequence runs of an SCCM site.
    public interface IOverviewSource
    {
        string Customer { get; }
        string Kind { get; }
        // How often the list is read again at most.
        int RefreshSeconds { get; }
        List<RemoteDeployment> List(DateTime sinceUtc);
        // The whole session, or null when the source has none, as with SCCM runs.
        Session Load(RemoteDeployment d);
        // The catalog that opens a device of this source.
        IRemoteCatalog Catalog { get; }
    }

    // A source over a device list. The catalog is made on first use, on the reading thread, since connecting to an
    // SMS Provider can take a while.
    public sealed class CatalogSource : IOverviewSource, IOverviewRuns
    {
        readonly string customer, kind;
        readonly Func<IRemoteCatalog> make;
        readonly object gate = new object();
        volatile IRemoteCatalog catalog;

        public CatalogSource(string customer, string kind, Func<IRemoteCatalog> make)
        {
            this.customer = customer;
            this.kind = kind;
            this.make = make;
        }

        public CatalogSource(string customer, string kind, IRemoteCatalog catalog)
        {
            this.customer = customer;
            this.kind = kind;
            this.catalog = catalog;
        }

        public string Customer
        {
            get { return customer; }
        }

        public string Kind
        {
            get { return kind; }
        }

        public int RefreshSeconds
        {
            get { return kind == OverviewKinds.Sccm ? 300 : 60; }
        }

        public IRemoteCatalog Catalog
        {
            get
            {
                lock (gate)
                {
                    if (catalog == null && make != null) catalog = make();
                    return catalog;
                }
            }
        }

        // True when Catalog has to connect first, or waits for a read that connects: up to 45 seconds for an SMS Provider
        // that does not answer. Never waits itself. The window asks this before it uses Catalog.
        public bool MustConnect
        {
            get { return catalog == null && make != null; }
        }

        public List<RemoteDeployment> List(DateTime sinceUtc)
        {
            IRemoteCatalog c = Catalog;
            return c == null ? new List<RemoteDeployment>() : c.List(sinceUtc);
        }

        // Every run: an SCCM site is asked for earlier runs of a device too, and only as far back as OverviewCounts.SccmHistory.
        public List<RemoteDeployment> Runs(DateTime sinceUtc)
        {
            IRemoteCatalog c = Catalog;
            if (c == null) return new List<RemoteDeployment>();
            SccmCatalog sc = c as SccmCatalog;
            if (sc == null) return c.List(sinceUtc);
            bool was = sc.EarlierRuns;
            sc.EarlierRuns = true;
            try { return sc.List(sinceUtc); }
            finally { sc.EarlierRuns = was; }
        }

        public Session Load(RemoteDeployment d)
        {
            AgentCatalog a = Catalog as AgentCatalog;
            return a == null ? null : a.Load(d.Key);
        }
    }

    // A device on Overview: its row in a list, and its session when one was read.
    public sealed class OverviewDevice
    {
        public string Customer;
        public string Kind;
        public RemoteDeployment D;
        public Session S;
        public IOverviewSource Source;
        // The snapshot the device is shown from, for the expected times of its customer (DevicePercent).
        internal OverviewSnapshot In;
        // A newer deployment of the same device exists, so this one will never finish: the VM or PC was reset or reinstalled.
        public bool Replaced;
        // A newer deployment of the same device exists, finished or not: this one's agent is gone, so it is history.
        public bool Superseded;
        // The source could not be read now, so this row is from the last good read, at this time (null: read now).
        public DateTime? AsOfUtc;
        // A list from before this long is not a deployment that is still going on.
        public static readonly TimeSpan StaleRunning = TimeSpan.FromHours(12);

        // Intune or SCCM. A device with the agent in a task sequence is SCCM.
        public string Side
        {
            get { return Kind == OverviewKinds.Sccm ? DeviceSides.Sccm : DeviceSides.OfKind(S != null ? S.Kind : D.User); }
        }

        // The agent has not uploaded for longer than it ever waits.
        public bool Silent
        {
            get { return !Replaced && !Superseded && Kind == OverviewKinds.Agents && !States.IsFinal(D.State) && !D.EndUtc.HasValue && D.StateText != null && D.StateText.StartsWith("No upload for", StringComparison.Ordinal); }
        }

        public bool HasFailed
        {
            // The session, once read, is the truth: its verdicts can clear what an agent before 3.0.1 put in the list, such as a
            // script reported failed after it had succeeded.
            get { return S != null && S.Items.Count > 0 ? TsOutcome.HasFailure(S) : D.State == State.Failed; }
        }

        // Every item that is still open only waits for Intune to report what is already on the device (an Office channel
        // switch, an app that is installed): the verdicts InstalledWaiting and CspRetrying of the reconciler, and nothing
        // else open or failed. Without those verdicts (an older agent) it is never true.
        public bool Waiting
        {
            get { return WaitingItems().Count > 0; }
        }

        List<Item> WaitingItems()
        {
            List<Item> waits = new List<Item>();
            if (S == null || S.Items.Count == 0) return waits;
            foreach (Item i in S.Items)
            {
                if (IsWaitingVerdict(i.Verdict)) { waits.Add(i); continue; }
                if (States.IsComplete(i.State)) continue;
                waits.Clear();
                return waits;
            }
            return waits;
        }

        static bool IsWaitingVerdict(Verdict v)
        {
            return v != null && (v.Code == VerdictCodes.InstalledWaiting || v.Code == VerdictCodes.CspRetrying);
        }

        // The names of what it waits for, "Microsoft 365 Apps", or null when it waits for nothing.
        public string WaitsForIntune
        {
            get
            {
                List<Item> w = WaitingItems();
                if (w.Count == 0) return null;
                List<string> names = new List<string>();
                foreach (Item i in w) { string n = i.DisplayName; if (!string.IsNullOrEmpty(n) && !names.Contains(n)) names.Add(n); }
                return string.Join(", ", names.ToArray());
            }
        }

        // A waiting device is in Now while an ESP phase that holds a waiting item has not ended, and counts as finished after.
        bool InEsp(DateTime nowUtc)
        {
            bool esp = false;
            foreach (Item i in WaitingItems()) if ((i.PhaseKey ?? "").StartsWith("esp:", StringComparison.Ordinal)) esp = true;
            if (!esp) return false;
            string why;
            DateTime when;
            return !EspSteps.AccountOver(S, nowUtc, out why, out when);
        }

        // Deploying now: something runs, or it has just started and waits.
        public bool Running(DateTime nowUtc)
        {
            if (Replaced || Silent) return false;
            // A list from the last good read says nothing of a deployment that is long over.
            if (AsOfUtc.HasValue && nowUtc - AsOfUtc.Value > StaleRunning) return false;
            if (Waiting) return InEsp(nowUtc);
            if ((D.StateText ?? "").StartsWith("Off since", StringComparison.Ordinal)) return false;
            if (S != null && TsOutcome.Running(S, nowUtc)) return true;
            if (States.IsActive(D.State)) return true;
            return D.State == State.Pending && !D.EndUtc.HasValue && nowUtc - D.LastUtc < TimeSpan.FromMinutes(15);
        }

        // Done or failed, with nothing running any more.
        public bool Finished(DateTime nowUtc)
        {
            if (Replaced || Running(nowUtc) || Silent) return false;
            if (Waiting) return true;
            if (S != null && S.Items.Count > 0) return S.CountActive == 0 && (TsOutcome.HasFailure(S) || TsOutcome.CountSettled(S) == S.Items.Count);
            return D.State == State.Succeeded || D.State == State.Failed;
        }

        public DateTime EndUtc
        {
            get { return D.EndUtc ?? D.LastUtc; }
        }
    }

    // One source whose read failed, and why.
    public sealed class SourceProblem
    {
        public string Customer, Kind, Reason, Hint;
        // The source it came from, where Overview read it.
        public IOverviewSource Source;
        // The problem is with the list of older deployments, not the list of the week.
        public bool Older;
        // The list shown is the last good one, read at this time. Null when there was none to show.
        public DateTime? AsOfUtc;

        // The name Overview uses for the source: the customer, or what the source is without one.
        public string Name
        {
            get { return !string.IsNullOrEmpty(Customer) ? Customer : Kind == OverviewKinds.Sccm ? "SMS Provider" : "Storage"; }
        }

        // The same text the status line had before 3.0.1.
        public override string ToString()
        {
            return (string.IsNullOrEmpty(Customer) ? "" : Customer + ", ") + OverviewLoader.KindName(Kind) + (Older ? ", older deployments" : "") + ": " + Reason;
        }
    }

    public sealed class OverviewSnapshot
    {
        public readonly List<OverviewDevice> Devices = new List<OverviewDevice>();
        // The same problems as text, as before; Failed has them by source.
        public readonly List<string> Problems = new List<string>();
        // The sources that could not be read, one entry per problem (older deployments are a problem of their own).
        public readonly List<SourceProblem> Failed = new List<SourceProblem>();
        public readonly List<string> Customers = new List<string>();
        // Every run of every source, also older ones and repeats on one device, for the deployment counts. Empty when not read.
        public readonly List<OverviewDevice> Runs = new List<OverviewDevice>();
        public bool Agents, Sccm;
        public DateTime ReadUtc;
        // What DevicePercent worked out from the devices, by customer. Lock it to use it.
        internal readonly Dictionary<string, object> ItemTimes = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
        // Sources (customer names) whose last read lost the connection, and the oldest last good read among them
        // (DateTime.MinValue when none read yet). Their rows are the last ones read.
        public readonly List<string> Offline = new List<string>();
        public DateTime OldestGoodUtc = DateTime.MinValue;
        // Not read from the sources: the lists kept on this PC from the last time, shown while the first read runs.
        public bool KeptOnly;

        // "Showing what was read at 09:12. Reading…" for the kept lists.
        public string KeptStatus(DateTime nowUtc)
        {
            return "Showing what was read at " + SourceReach.When(ReadUtc, nowUtc) + ". Reading\u2026";
        }

        // The sources that were not reached, each with its last good read and when it is asked again (3.1.6).
        public readonly List<SourceReach> NotReached = new List<SourceReach>();

        // The entry of a customer, or null when all its sources were reached.
        public SourceReach NotReachedOf(string customer)
        {
            foreach (SourceReach r in NotReached)
                if (string.Equals(r.Customer ?? "", customer ?? "", StringComparison.OrdinalIgnoreCase)) return r;
            return null;
        }
    }

    // A source that did not answer: Overview shows what it read last, and asks it less often until it answers again.
    public sealed class SourceReach
    {
        public string Customer, Kind;
        // Null when it was never read in this window and no list was kept.
        public DateTime? LastGoodUtc;
        // When it is asked again by itself. Refresh asks at once.
        public DateTime NextTryUtc;

        // "Not reached, last seen 10:42. Asked again at 10:50."
        public string Text(DateTime nowUtc)
        {
            string seen = LastGoodUtc.HasValue ? "Not reached, last seen " + When(LastGoodUtc.Value, nowUtc) + "." : "Not reached yet.";
            if (NextTryUtc > nowUtc) seen += " Asked again at " + NextTryUtc.ToLocalTime().ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture) + ".";
            return seen;
        }

        // 10:42 for today, 27 Dec 10:42 for another day.
        public static string When(DateTime utc, DateTime nowUtc)
        {
            DateTime t = utc.ToLocalTime(), n = nowUtc.ToLocalTime();
            return t.ToString(t.Date == n.Date ? "HH:mm" : "d MMM HH:mm", System.Globalization.CultureInfo.InvariantCulture);
        }
    }

    // Runs pieces of work side by side, each on a thread of its own, and waits for each no longer than the time given.
    // What has not come back then goes on in the background, and its caller reads its answer later or drops it.
    public static class TimedRuns
    {
        // done[i] is true when work(i) came back within the time. Never throws for what the work throws: the work keeps it.
        public static bool[] Run(int count, int atOnce, TimeSpan each, Action<int> work)
        {
            bool[] done = new bool[count];
            int wave = Math.Max(1, atOnce);
            for (int from = 0; from < count; from += wave)
            {
                int to = Math.Min(count, from + wave);
                System.Threading.Thread[] threads = new System.Threading.Thread[to - from];
                System.Diagnostics.Stopwatch w = System.Diagnostics.Stopwatch.StartNew();
                for (int i = from; i < to; i++)
                {
                    int index = i;
                    System.Threading.Thread th = new System.Threading.Thread(delegate ()
                    {
                        try { work(index); }
                        catch (Exception) { }
                    });
                    th.IsBackground = true;
                    th.Name = "TrackVice list read";
                    threads[i - from] = th;
                    th.Start();
                }
                for (int i = from; i < to; i++)
                {
                    long left = (long)each.TotalMilliseconds - w.ElapsedMilliseconds;
                    done[i] = threads[i - from].Join((int)Math.Max(0, Math.Min(int.MaxValue, left)));
                }
            }
            return done;
        }
    }

    // Reads every source that is set up, off the UI thread. A list is read again only after its source's refresh time,
    // and a session only when the device uploaded since.
    public sealed class OverviewLoader
    {
        public const int MaxSessions = 150;
        public static readonly TimeSpan Window = TimeSpan.FromDays(7);

        // Devices hidden from the dashboard are left out of every list and count. Set to another list in the tests.
        public HiddenDevices Hidden = HiddenDevices.Shared;

        bool IsHidden(IOverviewSource src, RemoteDeployment d)
        {
            return Hidden != null && d != null && Hidden.Is(src.Customer, d.Device);
        }

        sealed class Listed
        {
            public DateTime ReadUtc;
            public List<RemoteDeployment> Rows;
            // Read from the disk after a start, not from the source.
            public bool Kept;
        }

        sealed class Loaded
        {
            public DateTime LastUtc;
            public string Stamp;
            public Session S;
            // When it was downloaded, from which source, and its size then.
            public DateTime ReadUtc;
            public IOverviewSource Src;
            public long Size;
            // The store's own version of the upload then (RemoteDeployment.StoreTag), or null.
            public string StoreTag;
        }

        // The listing's time and content value come from the device (or whoever holds its upload link): a device that
        // keeps them constant must not keep Overview on an old session. They stand for a download for this long at most.
        public static readonly TimeSpan TrustFor = TimeSpan.FromMinutes(10);
        // A heartbeat changes only the upload time inside the packed session: a few bytes. More is a real change.
        public const long SizeSlack = 256;

        // Whether the session read at readUtc (with its time, content value and size then) may stand for the upload the
        // listing shows now. Only for the same source and session name (the caller's key), never across sessions.
        public static bool MayReuse(DateTime readUtc, DateTime haveLast, string haveStamp, long haveSize, RemoteDeployment d, DateTime nowUtc)
        {
            if (d == null || nowUtc < readUtc || nowUtc - readUtc >= TrustFor) return false;
            if (d.Size > 0 && haveSize > 0 && Math.Abs(d.Size - haveSize) > SizeSlack) return false;
            if (haveLast == d.LastUtc) return true;
            return d.Stamp != null && haveStamp != null && string.Equals(d.Stamp, haveStamp, StringComparison.Ordinal);
        }

        // The store's own version of an upload (the ETag Azure or a receiver gives each write) is not the device's to
        // choose: while the listing shows the same one, the upload is the one that was read, for as long as it stays.
        // A finished deployment is then downloaded once, not every 10 minutes for as long as Overview is open.
        public static bool SameInStore(string haveTag, long haveSize, RemoteDeployment d)
        {
            if (d == null || string.IsNullOrEmpty(haveTag) || string.IsNullOrEmpty(d.StoreTag)) return false;
            if (d.Size > 0 && haveSize > 0 && d.Size != haveSize) return false;
            return string.Equals(haveTag, d.StoreTag, StringComparison.Ordinal);
        }

        // A session to read, and where it goes.
        sealed class Want
        {
            public string Key;
            public IOverviewSource Src;
            public RemoteDeployment D;
            public OverviewDevice O;
            public Exception Err;
        }

        // How many sessions are read at the same time: enough to hide the time each request takes, few enough for the
        // storage account, the share or the receiver.
        public const int Parallel = 4;

        readonly List<IOverviewSource> sources;
        // The last good list of each source, kept on disk. Null: only kept in memory.
        public OverviewListCache Cache;
        readonly Dictionary<IOverviewSource, DateTime> cacheSaved = new Dictionary<IOverviewSource, DateTime>();
        // A list is written to disk at most this often: the file only has to be recent.
        public static readonly TimeSpan CacheEvery = TimeSpan.FromMinutes(5);
        readonly Dictionary<IOverviewSource, Listed> lists = new Dictionary<IOverviewSource, Listed>();
        readonly Dictionary<IOverviewSource, Listed> runLists = new Dictionary<IOverviewSource, Listed>();
        readonly Dictionary<string, Loaded> sessions = new Dictionary<string, Loaded>();
        public int SessionReads;
        // Sessions that were not read again because the store still has the version read before (SameInStore).
        public int SessionsKept;

        // ---- sources that do not answer ----

        // How long one source may take for its lists before Overview goes on without it. Its answer is taken in the
        // next round when it comes later.
        public TimeSpan ListTimeout = TimeSpan.FromSeconds(20);
        // How many sources are asked at the same time.
        public const int ListParallel = 16;
        // After a lost connection a source is asked again after 2, 4, 8 and then every 15 minutes, until it answers.
        // Refresh asks at once.
        public static TimeSpan BackOff(int fails)
        {
            if (fails <= 0) return TimeSpan.Zero;
            return TimeSpan.FromMinutes(fails >= 4 ? 15 : Math.Pow(2, fails));
        }

        // One read of a source's lists, on a thread of its own.
        sealed class Fetch
        {
            public IOverviewSource Src;
            public bool WantList, WantRuns;
            public DateTime AtUtc, From, RunsFrom;
            public List<RemoteDeployment> Rows, RunRows;
            public Exception ListErr, RunsErr;
            public volatile bool Done;

            public void Go()
            {
                try
                {
                    if (WantList)
                    {
                        try { Rows = Src.List(From) ?? new List<RemoteDeployment>(); }
                        catch (Exception ex) { ListErr = ex; }
                    }
                    // A source that just failed is not asked a second time in the same round.
                    IOverviewRuns rs = Src as IOverviewRuns;
                    if (WantRuns && rs != null && ListErr == null)
                    {
                        try { RunRows = rs.Runs(RunsFrom) ?? new List<RemoteDeployment>(); }
                        catch (Exception ex) { RunsErr = ex; }
                    }
                }
                finally { Done = true; }
            }
        }

        sealed class Reach
        {
            public int Fails;
            public DateTime NextTryUtc = DateTime.MinValue;
            // A read that had not come back when its time was up. No other is started while it runs.
            public Fetch Late;
        }

        readonly Dictionary<IOverviewSource, Reach> reach = new Dictionary<IOverviewSource, Reach>();

        Reach ReachOf(IOverviewSource src)
        {
            Reach r;
            if (!reach.TryGetValue(src, out r)) reach[src] = r = new Reach();
            return r;
        }

        // How often each source was asked for its list, for the tests.
        public int ListReads;
        // How often a list of agent sessions is read, when Overview refreshes faster than the source's own RefreshSeconds.
        // SCCM keeps its own: its query is heavy. 0 keeps every source's own.
        public int ListSeconds;

        readonly Dictionary<IOverviewSource, ReadStatus> status = new Dictionary<IOverviewSource, ReadStatus>();
        readonly ReadStatus all;

        public OverviewLoader(IEnumerable<IOverviewSource> sources)
        {
            this.sources = new List<IOverviewSource>(sources ?? new IOverviewSource[0]);
            List<ReadStatus> parts = new List<ReadStatus>();
            foreach (IOverviewSource s in this.sources)
            {
                ReadStatus st = new ReadStatus(NameOf(s));
                status[s] = st;
                parts.Add(st);
            }
            all = ReadStatus.Combine("", parts);
        }

        static string NameOf(IOverviewSource s)
        {
            if (!string.IsNullOrEmpty(s.Customer)) return s.Customer;
            return s.Kind == OverviewKinds.Sccm ? "SMS Provider" : "Storage";
        }

        // How the last read of one source went: when it last worked, and whether it lost the connection.
        public ReadStatus StatusOf(IOverviewSource src)
        {
            ReadStatus st;
            return src != null && status.TryGetValue(src, out st) ? st : null;
        }

        // The same for every source together.
        public ReadStatus All
        {
            get { return all; }
        }

        public List<IOverviewSource> Sources
        {
            get { return new List<IOverviewSource>(sources); }
        }

        public static string KindName(string kind)
        {
            return kind == OverviewKinds.Sccm ? "task sequences in SCCM" : "devices with the agent";
        }

        // How a read problem is added: the text as before, and the source with its reason.
        // Where the time of a renewal of the customer's links on another PC is kept (LinkRotation.Seen). Set by the window.
        public static Func<ISecretStore> RotationSecrets;

        static void Reconcile(Session s, DateTime nowUtc)
        {
            try { Reconciler.Apply(s, nowUtc, null); }
            catch (Exception) { }
        }

        static SourceProblem AddProblem(OverviewSnapshot snap, IOverviewSource src, Exception ex, bool older)
        {
            SourceProblem p = new SourceProblem();
            p.Customer = src.Customer;
            p.Kind = src.Kind;
            p.Source = src;
            p.Older = older;
            p.Reason = Secrets.Mask(StorageReach.Message(ex.Message));
            p.Hint = OverviewModel.HintFor(p.Reason);
            // Azure refused the link (403, AuthenticationFailed): its policy may be gone after new links on another PC.
            if (src.Kind != OverviewKinds.Sccm)
            {
                ISecretStore st = null;
                try { st = RotationSecrets != null ? RotationSecrets() : null; }
                catch (Exception) { st = null; }
                string rot = LinkRotation.ForFailure(ex.Message, st, src.Customer);
                if (rot != null) p.Hint = rot + " " + LinkRotation.GetNewLinksTodo;
            }
            snap.Failed.Add(p);
            snap.Problems.Add(p.ToString());
            return p;
        }

        // The lists kept on this PC from the last time TrackVice ran, with no read of any source: something to show
        // at once while the first read runs. Null when nothing is kept. Its devices say when they were read (AsOfUtc).
        public OverviewSnapshot Kept(DateTime nowUtc)
        {
            if (Cache == null) return null;
            OverviewSnapshot snap = new OverviewSnapshot();
            snap.KeptOnly = true;
            DateTime oldest = DateTime.MaxValue;
            foreach (IOverviewSource src in sources)
            {
                DateTime at;
                List<RemoteDeployment> rows;
                try { rows = Cache.Load(src.Customer, src.Kind, nowUtc, out at); }
                catch (Exception) { continue; }
                if (rows == null) continue;
                if (src.Kind == OverviewKinds.Sccm) snap.Sccm = true; else snap.Agents = true;
                if (!string.IsNullOrEmpty(src.Customer) && !snap.Customers.Contains(src.Customer)) snap.Customers.Add(src.Customer);
                if (at < oldest) oldest = at;
                List<RemoteDeployment> sorted = new List<RemoteDeployment>(rows);
                sorted.Sort(delegate (RemoteDeployment a, RemoteDeployment b) { return b.LastUtc.CompareTo(a.LastUtc); });
                foreach (RemoteDeployment d in sorted)
                {
                    if (d == null || IsHidden(src, d)) continue;
                    OverviewDevice o = new OverviewDevice();
                    o.Customer = src.Customer;
                    o.Kind = src.Kind;
                    o.D = d;
                    o.Source = src;
                    o.AsOfUtc = at;
                    snap.Devices.Add(o);
                    snap.Runs.Add(o);
                }
            }
            if (snap.Devices.Count == 0) return null;
            snap.ReadUtc = oldest;
            OverviewModel.MarkReplaced(snap.Devices);
            return snap;
        }

        public OverviewSnapshot Read(DateTime nowUtc, bool force)
        {
            OverviewSnapshot snap = new OverviewSnapshot();
            snap.ReadUtc = nowUtc;
            HashSet<string> used = new HashSet<string>();
            List<Want> wants = new List<Want>();
            // Per source: a read was tried, and the first error of it. Settled in ReadStatus after the sessions are read.
            HashSet<IOverviewSource> tried = new HashSet<IOverviewSource>();
            Dictionary<IOverviewSource, Exception> errors = new Dictionary<IOverviewSource, Exception>();
            // The lists of every source that is due are read side by side, each no longer than ListTimeout, so a source
            // that does not answer delays no other. One that lost its connection is asked less often (BackOff).
            HashSet<IOverviewSource> listFailed = new HashSet<IOverviewSource>();
            List<Fetch> fetches = new List<Fetch>();
            foreach (IOverviewSource src in sources)
            {
                Reach rc = ReachOf(src);
                if (rc.Late != null)
                {
                    // Its last read is still out. When it has come back by now, its answer counts; else nothing new is started.
                    if (!rc.Late.Done) continue;
                    Fetch late = rc.Late;
                    rc.Late = null;
                    Take(late, snap, tried, errors, listFailed, late.AtUtc, nowUtc);
                }
                if (!force && nowUtc < rc.NextTryUtc && nowUtc >= rc.NextTryUtc - BackOff(4)) continue;
                Listed l0, r0;
                lists.TryGetValue(src, out l0);
                runLists.TryGetValue(src, out r0);
                int every = src.RefreshSeconds;
                if (ListSeconds > 0 && src.Kind != OverviewKinds.Sccm && ListSeconds < every) every = ListSeconds;
                Fetch f = new Fetch();
                f.Src = src;
                f.AtUtc = nowUtc;
                f.From = nowUtc - Window;
                f.RunsFrom = src.Kind == OverviewKinds.Sccm ? nowUtc - OverviewCounts.SccmHistory : DateTime.MinValue;
                // A little early, so a timer that fires on the second does not miss the read by a moment.
                f.WantList = force || l0 == null || nowUtc - l0.ReadUtc >= TimeSpan.FromSeconds(Math.Max(1, every - 2)) || nowUtc < l0.ReadUtc;
                f.WantRuns = src is IOverviewRuns && (force || r0 == null || nowUtc - r0.ReadUtc >= TimeSpan.FromSeconds(RunsRefresh(src)) || nowUtc < r0.ReadUtc);
                if (!f.WantList && !f.WantRuns) continue;
                BeginRead(src);
                fetches.Add(f);
            }
            // No time given: one after the other on this thread, as before 3.1.6.
            if (ListTimeout <= TimeSpan.Zero) foreach (Fetch f in fetches) f.Go();
            else if (fetches.Count > 0)
            {
                bool[] back = TimedRuns.Run(fetches.Count, ListParallel, ListTimeout, delegate (int i) { fetches[i].Go(); });
                for (int i = 0; i < fetches.Count; i++)
                {
                    // Done is set by the read itself: a read that ended just after its time still counts.
                    if (back[i] || fetches[i].Done) continue;
                    ReachOf(fetches[i].Src).Late = fetches[i];
                }
            }
            foreach (Fetch f in fetches)
            {
                if (ReachOf(f.Src).Late == f)
                {
                    tried.Add(f.Src);
                    if (f.WantList) ListReads++;
                    listFailed.Add(f.Src);
                    errors[f.Src] = new TimeoutException(NameOf(f.Src) + " did not answer within " + ((int)ListTimeout.TotalSeconds).ToString(System.Globalization.CultureInfo.InvariantCulture) + " seconds.");
                    continue;
                }
                Take(f, snap, tried, errors, listFailed, nowUtc, nowUtc);
            }
            foreach (IOverviewSource src in sources)
            {
                if (src.Kind == OverviewKinds.Sccm) snap.Sccm = true; else snap.Agents = true;
                if (!string.IsNullOrEmpty(src.Customer) && !snap.Customers.Contains(src.Customer)) snap.Customers.Add(src.Customer);
                Listed l;
                lists.TryGetValue(src, out l);
                DateTime? stale = null;
                ReadStatus rs0 = StatusOf(src);
                // Its list could not be read now, or it is not asked in this round because it did not answer before.
                if (listFailed.Contains(src) || (!tried.Contains(src) && rs0 != null && rs0.Offline))
                {
                    // The last good list stands in: from memory, or after a restart from the disk.
                    if (l == null && Cache != null)
                    {
                        DateTime at;
                        List<RemoteDeployment> kept = Cache.Load(src.Customer, src.Kind, nowUtc, out at);
                        if (kept != null)
                        {
                            l = new Listed();
                            l.ReadUtc = at;
                            l.Rows = kept;
                            l.Kept = true;
                            lists[src] = l;
                        }
                    }
                    if (l != null)
                    {
                        stale = l.ReadUtc;
                        foreach (SourceProblem sp in snap.Failed)
                            if (ReferenceEquals(sp.Source, src) && !sp.Older) sp.AsOfUtc = l.ReadUtc;
                    }
                }
                if (l == null) continue;
                List<RemoteDeployment> sorted = new List<RemoteDeployment>(l.Rows);
                sorted.Sort(delegate (RemoteDeployment a, RemoteDeployment b) { return b.LastUtc.CompareTo(a.LastUtc); });
                int n = 0;
                int first = snap.Devices.Count;
                foreach (RemoteDeployment d in sorted)
                {
                    if (IsHidden(src, d)) continue;
                    OverviewDevice o = new OverviewDevice();
                    o.Customer = src.Customer;
                    o.Kind = src.Kind;
                    o.D = d;
                    o.Source = src;
                    o.AsOfUtc = stale;
                    if (stale.HasValue && src.Kind == OverviewKinds.Agents && n++ < MaxSessions)
                    {
                        // The source cannot be read: the session read before stands in, however old, and nothing is asked for.
                        string skey = (src.Customer ?? "") + "|" + sources.IndexOf(src).ToString(System.Globalization.CultureInfo.InvariantCulture) + "|" + d.Key;
                        used.Add(skey);
                        Loaded kept;
                        if (d.Key != null && sessions.TryGetValue(skey, out kept) && ReferenceEquals(kept.Src, src)) o.S = kept.S;
                    }
                    else if (src.Kind == OverviewKinds.Agents && n++ < MaxSessions)
                    {
                        // Customer, source and session name: nothing read for one stands for another.
                        string key = (src.Customer ?? "") + "|" + sources.IndexOf(src).ToString(System.Globalization.CultureInfo.InvariantCulture) + "|" + d.Key;
                        used.Add(key);
                        Loaded have;
                        // Unchanged: the same time, or the same content where the store says it (only the summary of a
                        // heartbeat changed), from the same source, read not too long ago (MayReuse).
                        if (sessions.TryGetValue(key, out have) && ReferenceEquals(have.Src, src) && MayReuse(have.ReadUtc, have.LastUtc, have.Stamp, have.Size, d, nowUtc)) o.S = have.S;
                        else if (have != null && ReferenceEquals(have.Src, src) && SameInStore(have.StoreTag, have.Size, d))
                        {
                            o.S = have.S;
                            SessionsKept++;
                        }
                        else
                        {
                            Want w = new Want();
                            w.Key = key;
                            w.Src = src;
                            w.D = d;
                            w.O = o;
                            wants.Add(w);
                        }
                    }
                    snap.Devices.Add(o);
                }
                AddRuns(snap, src, snap.Devices.GetRange(first, snap.Devices.Count - first));
            }
            LoadAll(wants, nowUtc, errors);
            Settle(snap, tried, errors, nowUtc);
            List<string> drop = new List<string>();
            foreach (string k in sessions.Keys) if (!used.Contains(k)) drop.Add(k);
            foreach (string k in drop) sessions.Remove(k);
            OverviewModel.MarkReplaced(snap.Devices);
            return snap;
        }

        // Puts what one read of a source brought into the lists, and notes what failed. atUtc: when the read was started.
        void Take(Fetch f, OverviewSnapshot snap, HashSet<IOverviewSource> tried, Dictionary<IOverviewSource, Exception> errors, HashSet<IOverviewSource> listFailed, DateTime atUtc, DateTime nowUtc)
        {
            IOverviewSource src = f.Src;
            tried.Add(src);
            if (f.WantList)
            {
                ListReads++;
                if (f.ListErr == null && f.Rows != null)
                {
                    Listed l = new Listed();
                    l.ReadUtc = atUtc;
                    l.Rows = f.Rows;
                    lists[src] = l;
                    SaveList(src, l, nowUtc);
                    // The answer of this read counts, not the error of one before it that came back late in the same round.
                    errors.Remove(src);
                    listFailed.Remove(src);
                    snap.Failed.RemoveAll(delegate (SourceProblem sp) { return ReferenceEquals(sp.Source, src) && !sp.Older; });
                }
                else if (f.ListErr != null)
                {
                    errors[src] = f.ListErr;
                    listFailed.Add(src);
                    // A lost connection is said once, by the line above the page. Other errors keep their message.
                    if (!ConnectionLoss.Is(f.ListErr)) AddProblem(snap, src, f.ListErr, false);
                }
            }
            if (f.WantRuns)
            {
                if (f.RunsErr == null && f.RunRows != null)
                {
                    Listed l = new Listed();
                    l.ReadUtc = atUtc;
                    l.Rows = f.RunRows;
                    runLists[src] = l;
                }
                else if (f.RunsErr != null)
                {
                    if (!errors.ContainsKey(src)) errors[src] = f.RunsErr;
                    if (!ConnectionLoss.Is(f.RunsErr)) AddProblem(snap, src, f.RunsErr, true);
                }
            }
        }

        // Reads the sessions with a few at a time. A session that cannot be read is left out, as before, except when the
        // connection is lost: then the session read last time stays, and the source is marked offline.
        void LoadAll(List<Want> wants, DateTime nowUtc, Dictionary<IOverviewSource, Exception> errors)
        {
            SessionReads += wants.Count;
            // A source that lost its connection while its sessions are read is not asked for the rest of them: each
            // would wait for its own timeout.
            HashSet<IOverviewSource> lost = new HashSet<IOverviewSource>();
            Bounded.Run(wants.Count, Parallel, delegate (int i)
            {
                Want w = wants[i];
                lock (lost)
                {
                    if (lost.Contains(w.Src)) { w.Err = new TimeoutException(NameOf(w.Src) + " lost its connection."); return; }
                }
                try
                {
                    w.O.S = w.Src.Load(w.D);
                    // The verdicts are not saved: worked out again, so a device that only waits for Intune counts as such.
                    if (w.O.S != null) Reconcile(w.O.S, nowUtc);
                }
                catch (Exception ex)
                {
                    w.O.S = null;
                    w.Err = ex;
                    if (ConnectionLoss.Is(ex)) lock (lost) lost.Add(w.Src);
                }
            });
            foreach (Want w in wants)
            {
                if (w.Err != null && ConnectionLoss.Is(w.Err))
                {
                    if (!errors.ContainsKey(w.Src)) errors[w.Src] = w.Err;
                    Loaded old;
                    if (sessions.TryGetValue(w.Key, out old) && ReferenceEquals(old.Src, w.Src)) w.O.S = old.S;
                    continue;
                }
                if (w.O.S == null) continue;
                Loaded have = new Loaded();
                have.LastUtc = w.D.LastUtc;
                have.Stamp = w.D.Stamp;
                have.S = w.O.S;
                have.ReadUtc = nowUtc;
                have.Src = w.Src;
                have.Size = w.D.Size;
                have.StoreTag = w.D.StoreTag;
                sessions[w.Key] = have;
            }
        }

        void SaveList(IOverviewSource src, Listed l, DateTime nowUtc)
        {
            if (Cache == null) return;
            DateTime last;
            if (cacheSaved.TryGetValue(src, out last) && nowUtc - last < CacheEvery && nowUtc >= last) return;
            cacheSaved[src] = nowUtc;
            Cache.Save(src.Customer, src.Kind, l.Rows, l.ReadUtc);
        }

        void BeginRead(IOverviewSource src)
        {
            ReadStatus st = StatusOf(src);
            if (st != null) st.Begin();
        }

        // Every source that was read: good when nothing failed, else failed with the first error. The snapshot says which
        // sources are offline now. A source that was not due keeps its status.
        void Settle(OverviewSnapshot snap, HashSet<IOverviewSource> tried, Dictionary<IOverviewSource, Exception> errors, DateTime nowUtc)
        {
            foreach (IOverviewSource src in sources)
            {
                ReadStatus st = StatusOf(src);
                if (st == null) continue;
                Exception ex;
                Reach rc = ReachOf(src);
                if (errors.TryGetValue(src, out ex))
                {
                    st.Failed(ex, nowUtc);
                    if (ConnectionLoss.Is(ex))
                    {
                        rc.Fails++;
                        rc.NextTryUtc = nowUtc + BackOff(rc.Fails);
                    }
                    else
                    {
                        rc.Fails = 0;
                        rc.NextTryUtc = DateTime.MinValue;
                    }
                }
                else if (tried.Contains(src))
                {
                    st.Good(nowUtc);
                    rc.Fails = 0;
                    rc.NextTryUtc = DateTime.MinValue;
                }
                if (st.Offline && !snap.Offline.Contains(st.Name)) snap.Offline.Add(st.Name);
                if (st.Offline)
                {
                    SourceReach sr = snap.NotReachedOf(src.Customer);
                    Listed kept;
                    lists.TryGetValue(src, out kept);
                    DateTime? good = st.LastGoodUtc > DateTime.MinValue ? st.LastGoodUtc : kept != null ? (DateTime?)kept.ReadUtc : null;
                    if (sr == null)
                    {
                        sr = new SourceReach();
                        sr.Customer = src.Customer;
                        sr.Kind = src.Kind;
                        sr.LastGoodUtc = good;
                        sr.NextTryUtc = rc.NextTryUtc;
                        snap.NotReached.Add(sr);
                    }
                    else
                    {
                        // Two sources of one customer: the older last good read, and the sooner next try.
                        if (!good.HasValue || (sr.LastGoodUtc.HasValue && good.Value < sr.LastGoodUtc.Value)) sr.LastGoodUtc = good;
                        if (rc.NextTryUtc < sr.NextTryUtc) sr.NextTryUtc = rc.NextTryUtc;
                    }
                }
            }
            snap.OldestGoodUtc = all.OldestGoodUtc;
        }

        // Older runs are read less often than the week: the list is long and the numbers change slowly.
        static int RunsRefresh(IOverviewSource src)
        {
            return src.Kind == OverviewKinds.Sccm ? 900 : 300;
        }

        // Puts every run of the source in the snapshot. A run that is also in the week is the same object, so it keeps its
        // session. A source that cannot give older runs gives the devices it listed.
        void AddRuns(OverviewSnapshot snap, IOverviewSource src, List<OverviewDevice> own)
        {
            List<RemoteDeployment> rows = null;
            Listed rl;
            if (src is IOverviewRuns && runLists.TryGetValue(src, out rl)) rows = rl.Rows;
            if (rows == null)
            {
                snap.Runs.AddRange(own);
                return;
            }
            Dictionary<string, OverviewDevice> week = new Dictionary<string, OverviewDevice>();
            foreach (OverviewDevice o in own) if (o.D.Key != null) week[o.D.Key] = o;
            HashSet<string> seen = new HashSet<string>();
            foreach (RemoteDeployment d in rows)
            {
                if (IsHidden(src, d)) continue;
                OverviewDevice o;
                if (d.Key == null || !week.TryGetValue(d.Key, out o))
                {
                    o = new OverviewDevice();
                    o.Customer = src.Customer;
                    o.Kind = src.Kind;
                    o.D = d;
                    o.Source = src;
                }
                if (d.Key != null) seen.Add(d.Key);
                snap.Runs.Add(o);
            }
            foreach (OverviewDevice o in own) if (o.D.Key == null || !seen.Contains(o.D.Key)) snap.Runs.Add(o);
        }
    }

    // All customers or one, and Intune, SCCM or both.
    public sealed class OverviewFilter
    {
        public string Customer;
        public string Side = DeviceSides.Both;

        public bool Shows(OverviewDevice o)
        {
            if (!string.IsNullOrEmpty(Customer) && !string.Equals(Customer, o.Customer, StringComparison.OrdinalIgnoreCase)) return false;
            return DeviceSides.Matches(o.Side, Side);
        }
    }

    // A device deploying now: how far it is, the phase it is in and what it waits for.
    public sealed class NowRow
    {
        public OverviewDevice Dev;
        public double? Percent;
        public string Phase, WaitsFor;
        // The time left of the deployment, short: "~25 min left" or "longer than usual". Null when there is no estimate.
        public string Left;
        public bool Failed;
        // The device is from the last good read of its source, at this time: the source could not be read now.
        public DateTime? AsOfUtc;
        // When the estimate says it will be done, and whether it already takes longer than usual.
        public DateTime? FinishUtc;
        public bool Slow;
        // Without a percent: "Step 2", and "17 min so far".
        public string Step, SoFar;
    }

    public sealed class PeriodStats
    {
        public int Finished, Succeeded, Failed;
        public double AvgSeconds, MedianSeconds;
        public readonly List<OverviewDevice> FinishedDevices = new List<OverviewDevice>();
        public readonly List<OverviewDevice> FailedDevices = new List<OverviewDevice>();

        // The runs that started in the period, counted by CustomerReportBatch.Count as the new layout and the reports do.
        public CustomerReportBatch.Numbers Runs;

        // The share of the runs that ended well, or null when none ended.
        public double? SuccessRate
        {
            get { return Runs != null ? (Runs.Rate < 0 ? (double?)null : Runs.Rate) : Finished == 0 ? (double?)null : Succeeded * 100.0 / Finished; }
        }
    }

    // An app or step over the last 7 days, with the devices behind it.
    public sealed class StepStat
    {
        public string Name, Kind;
        public double AvgSeconds;
        public int Failed, Devices;
        public readonly List<OverviewDevice> On = new List<OverviewDevice>();
    }

    // A tile under Needs attention. Open, when set, runs on the UI thread when the tile is clicked; otherwise the
    // tile opens the list of its devices.
    public sealed class AttentionTile
    {
        public string Key;
        // 0 a note, 1 a warning, 2 an error.
        public int Level;
        public string Title, Text;
        public int Count;
        public string ActionText;
        public Action Open;
        // Lower comes first. The tiles Overview makes itself use 10 to 40.
        public int Order = 50;
        public readonly List<OverviewDevice> Devices = new List<OverviewDevice>();
    }

    public interface IAttentionProvider
    {
        // Called off the UI thread at each refresh of Overview. Return no tiles when there is nothing to show.
        IEnumerable<AttentionTile> Tiles();
    }

    // Other parts of TrackVice add their own tiles to Needs attention here, such as a newer version to publish.
    public static class OverviewAttention
    {
        sealed class FuncProvider : IAttentionProvider
        {
            public Func<IEnumerable<AttentionTile>> F;
            public IEnumerable<AttentionTile> Tiles() { return F(); }
        }

        static readonly List<IAttentionProvider> providers = new List<IAttentionProvider>();

        public static void Register(IAttentionProvider p)
        {
            if (p == null) return;
            lock (providers) if (!providers.Contains(p)) providers.Add(p);
        }

        public static IAttentionProvider Register(Func<IEnumerable<AttentionTile>> tiles)
        {
            if (tiles == null) return null;
            FuncProvider p = new FuncProvider();
            p.F = tiles;
            Register(p);
            return p;
        }

        public static void Unregister(IAttentionProvider p)
        {
            lock (providers) providers.Remove(p);
        }

        // The tiles of every provider. A provider that fails is left out.
        public static List<AttentionTile> Collect()
        {
            List<IAttentionProvider> all;
            lock (providers) all = new List<IAttentionProvider>(providers);
            List<AttentionTile> tiles = new List<AttentionTile>();
            foreach (IAttentionProvider p in all)
            {
                try
                {
                    IEnumerable<AttentionTile> t = p.Tiles();
                    if (t != null) foreach (AttentionTile x in t) if (x != null) tiles.Add(x);
                }
                catch (Exception) { }
            }
            return tiles;
        }
    }

    // Something not set up yet, with the button that sets it up.
    public sealed class SetupNeed
    {
        public string Id, Title, Text, ActionText;
        // Not needed to see devices (SCCM on a PC that uses Intune): shown, but not counted as missing.
        public bool Optional;
    }

    public sealed class OverviewData
    {
        public readonly List<NowRow> Now = new List<NowRow>();
        public readonly PeriodStats Today = new PeriodStats();
        public readonly PeriodStats Week = new PeriodStats();
        public readonly List<StepStat> Slowest = new List<StepStat>();
        public readonly List<StepStat> FailingMost = new List<StepStat>();
        public readonly List<AttentionTile> Attention = new List<AttentionTile>();
        public readonly List<OverviewDevice> Devices = new List<OverviewDevice>();
        public DeployCounts Counts = new DeployCounts();
        public bool HasAgents, HasSccm;
        // Set when a customer has more devices than are read in full: which numbers cover only the newest ones. Else null.
        public string NewestOnly;
        // The sources were read at least once (the snapshot came from a read, not from the settings).
        public bool Read;

        public bool HasSources
        {
            get { return HasAgents || HasSccm; }
        }
    }

    public static class OverviewModel
    {
        public const string Storage = "storage", Customer = "customer", Sccm = "sccm", ViewerLink = "viewer-link";
        public const int TopSteps = 5;

        public static OverviewData Build(OverviewSnapshot snap, OverviewFilter f, DateTime nowUtc, DateTime todayStartUtc, IEnumerable<AttentionTile> more)
        {
            OverviewData data = new OverviewData();
            if (f == null) f = new OverviewFilter();
            if (snap != null)
            {
                MarkReplaced(snap.Devices);
                data.HasAgents = snap.Agents;
                data.HasSccm = snap.Sccm;
                data.Read = snap.ReadUtc != default(DateTime);
                foreach (OverviewDevice o in snap.Devices) { o.In = snap; if (f.Shows(o)) data.Devices.Add(o); }
                DevicePercent.Latest = snap;
            }
            if (f.Side == DeviceSides.Intune) data.HasSccm = false;
            DateTime weekStart = nowUtc - OverviewLoader.Window;
            List<Session> weekSessions = new List<Session>();
            List<OverviewDevice> weekWithSession = new List<OverviewDevice>();
            // The finished deployments seen so far (and read now) give each running device its expected total and time left.
            DeploymentHistory finished = DevicePercent.History;
            if (snap != null) finished.Learn(snap.Devices, nowUtc);
            foreach (OverviewDevice o in data.Devices)
            {
                if (o.Running(nowUtc))
                {
                    // The same expected times as everywhere else, whatever the filter shows (DevicePercent).
                    ExpectedTimes own = o.S != null && o.S.Items.Count > 0 ? DevicePercent.For(snap, o, nowUtc) : null;
                    data.Now.Add(NowOf(o, own, nowUtc));
                }
                if (o.Finished(nowUtc))
                {
                    DateTime end = o.EndUtc;
                    if (end >= weekStart) Count(data.Week, o, nowUtc);
                    if (end >= todayStartUtc) Count(data.Today, o, nowUtc);
                }
                if (o.S != null && o.D.LastUtc >= weekStart)
                {
                    weekSessions.Add(o.S);
                    weekWithSession.Add(o);
                }
            }
            data.Now.Sort(delegate (NowRow a, NowRow b)
            {
                if (a.Failed != b.Failed) return a.Failed ? -1 : 1;
                return b.Dev.D.LastUtc.CompareTo(a.Dev.D.LastUtc);
            });
            if (snap != null)
            {
                List<BatchRow> runs = CustomerReportBatch.Rows(snap, f, TimeRange.Week.FromUtc(nowUtc), nowUtc, nowUtc);
                data.Week.Runs = CustomerReportBatch.Count(runs);
                data.Today.Runs = CustomerReportBatch.Count(runs.FindAll(delegate (BatchRow r) { return (r.StartUtc ?? r.Dev.D.LastUtc) >= todayStartUtc; }));
            }
            data.NewestOnly = NewestOnlyText(data.Devices);
            data.Counts = OverviewCounts.Build(snap, f, nowUtc, todayStartUtc);
            Average(data.Week, nowUtc);
            Average(data.Today, nowUtc);
            Steps(data, weekSessions, weekWithSession, nowUtc);
            Attention(data, nowUtc);
            NotRead(data, snap, f);
            data.Attention.AddRange(AgentVersions.Tiles(data, nowUtc, AgentVersions.PublishedNow(), AgentVersions.PlacesNow(), AgentVersions.RunningNow()));
            if (more != null) foreach (AttentionTile t in more) if (t != null) data.Attention.Add(t);
            data.Attention.Sort(delegate (AttentionTile a, AttentionTile b)
            {
                int c = a.Order.CompareTo(b.Order);
                return c != 0 ? c : b.Level.CompareTo(a.Level);
            });
            return data;
        }

        // The sessions of the newest MaxSessions devices of a customer are read; of older ones only the list is known.
        public static string NewestOnlyText(IEnumerable<OverviewDevice> devices)
        {
            Dictionary<string, int[]> n = new Dictionary<string, int[]>(StringComparer.OrdinalIgnoreCase);
            foreach (OverviewDevice o in devices)
            {
                if (o.Kind != OverviewKinds.Agents) continue;
                int[] c;
                if (!n.TryGetValue(o.Customer ?? "", out c)) n[o.Customer ?? ""] = c = new int[2];
                c[o.S != null ? 0 : 1]++;
            }
            List<string> names = new List<string>();
            foreach (KeyValuePair<string, int[]> k in n)
                if (k.Value[0] + k.Value[1] > OverviewLoader.MaxSessions && k.Value[1] > 0) names.Add(k.Key.Length == 0 ? "a customer with no name" : k.Key);
            if (names.Count == 0) return null;
            return "Only the newest " + OverviewLoader.MaxSessions + " devices of " + string.Join(", ", names.ToArray()) + " are read in full: the slowest and most failing steps, findings and percentages cover those, and older devices are counted from the list.";
        }

        public const string ReplacedText = "Replaced by a newer deployment";

        // A deployment that never finished, and that the same device started over after a reset or a reinstall, is not
        // an agent that stopped sending: the newer deployment is the device now. Same customer, and the same device name,
        // the same Intune, Entra or serial number, or a name the newer one lists as an earlier name of the device.
        public static void MarkReplaced(IList<OverviewDevice> devices)
        {
            if (devices == null) return;
            // Only devices that could be the same one are compared: comparing every pair took most of a refresh with
            // 2,000 devices. They are taken in list order, as before, so the first match is the same one.
            SameDeviceIndex index = new SameDeviceIndex(devices);
            foreach (OverviewDevice o in devices)
            {
                if (o.Kind != OverviewKinds.Agents || o.D == null) continue;
                bool finished = States.IsFinal(o.D.State) || o.D.EndUtc.HasValue;
                DateTime start = o.D.StartUtc ?? o.D.LastUtc;
                foreach (OverviewDevice p in index.Candidates(o))
                {
                    if (ReferenceEquals(p, o) || p.Kind != OverviewKinds.Agents || p.D == null) continue;
                    if (!string.Equals(p.Customer ?? "", o.Customer ?? "", StringComparison.OrdinalIgnoreCase)) continue;
                    if ((p.D.StartUtc ?? p.D.LastUtc) <= start || p.D.LastUtc <= o.D.LastUtc) continue;
                    if (!SameDevice(o, p)) continue;
                    o.Superseded = true;
                    if (finished) break;
                    o.Replaced = true;
                    string t = o.D.StateText ?? "";
                    if (!t.StartsWith(ReplacedText, StringComparison.Ordinal))
                    {
                        int dot = t.IndexOf(" \u00b7 ", StringComparison.Ordinal);
                        o.D.StateText = ReplacedText + (t.StartsWith("No upload for", StringComparison.Ordinal) && dot >= 0 ? t.Substring(dot) : t.Length > 0 ? " \u00b7 " + t : "");
                    }
                    break;
                }
            }
        }

        // The devices SameDevice could say yes to, by device name, Intune, Entra or serial number, or earlier names.
        sealed class SameDeviceIndex
        {
            readonly IList<OverviewDevice> all;
            readonly Dictionary<string, List<int>> byName = new Dictionary<string, List<int>>(StringComparer.OrdinalIgnoreCase);
            readonly Dictionary<string, List<int>> byId = new Dictionary<string, List<int>>(StringComparer.OrdinalIgnoreCase);
            readonly Dictionary<string, List<int>> byEarlier = new Dictionary<string, List<int>>(StringComparer.OrdinalIgnoreCase);
            static readonly string[] Ids = { DeviceFacts.IntuneId, DeviceFacts.EntraId, DeviceFacts.Serial };

            public SameDeviceIndex(IList<OverviewDevice> devices)
            {
                all = devices;
                for (int i = 0; i < devices.Count; i++)
                {
                    OverviewDevice p = devices[i];
                    if (p == null || p.Kind != OverviewKinds.Agents || p.D == null) continue;
                    if (!string.IsNullOrEmpty(p.D.Device)) Add(byName, p.D.Device, i);
                    if (p.S != null)
                        foreach (string k in Ids)
                        {
                            string y = p.S.GetInfo(k);
                            if (!string.IsNullOrEmpty(y)) Add(byId, k + "\u0001" + y, i);
                        }
                    if (!string.IsNullOrEmpty(p.D.Serial))
                        foreach (string n in p.D.Serial.Split(new char[] { ',', ';', '|' }, StringSplitOptions.RemoveEmptyEntries))
                            if (n.Trim().Length > 0) Add(byEarlier, n.Trim(), i);
                }
            }

            static void Add(Dictionary<string, List<int>> d, string key, int i)
            {
                List<int> l;
                if (!d.TryGetValue(key, out l)) d[key] = l = new List<int>();
                if (l.Count == 0 || l[l.Count - 1] != i) l.Add(i);
            }

            // In list order, each once.
            public List<OverviewDevice> Candidates(OverviewDevice o)
            {
                List<int> at = new List<int>();
                List<int> l;
                string name = o.D.Device;
                if (!string.IsNullOrEmpty(name))
                {
                    if (byName.TryGetValue(name, out l)) at.AddRange(l);
                    if (byEarlier.TryGetValue(name, out l)) at.AddRange(l);
                }
                if (o.S != null)
                    foreach (string k in Ids)
                    {
                        string x = o.S.GetInfo(k);
                        if (!string.IsNullOrEmpty(x) && byId.TryGetValue(k + "\u0001" + x, out l)) at.AddRange(l);
                    }
                at.Sort();
                List<OverviewDevice> r = new List<OverviewDevice>(at.Count);
                for (int k = 0; k < at.Count; k++) if (k == 0 || at[k] != at[k - 1]) r.Add(all[at[k]]);
                return r;
            }
        }

        static bool SameDevice(OverviewDevice a, OverviewDevice b)
        {
            if (!string.IsNullOrEmpty(a.D.Device) && string.Equals(a.D.Device, b.D.Device, StringComparison.OrdinalIgnoreCase)) return true;
            string[] ids = { DeviceFacts.IntuneId, DeviceFacts.EntraId, DeviceFacts.Serial };
            if (a.S != null && b.S != null)
                foreach (string k in ids)
                {
                    string x = a.S.GetInfo(k), y = b.S.GetInfo(k);
                    if (!string.IsNullOrEmpty(x) && string.Equals(x, y, StringComparison.OrdinalIgnoreCase)) return true;
                }
            if (!string.IsNullOrEmpty(a.D.Device) && !string.IsNullOrEmpty(b.D.Serial))
                foreach (string n in b.D.Serial.Split(new char[] { ',', ';', '|' }, StringSplitOptions.RemoveEmptyEntries))
                    if (string.Equals(n.Trim(), a.D.Device, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        public static NowRow NowOf(OverviewDevice o)
        {
            return NowOf(o, null, DateTime.UtcNow);
        }

        public static NowRow NowOf(OverviewDevice o, ExpectedTimes history, DateTime nowUtc)
        {
            NowRow r = new NowRow();
            r.Dev = o;
            r.Failed = o.HasFailed;
            r.AsOfUtc = o.AsOfUtc;
            Session s = o.S;
            if (s != null && s.Items.Count > 0)
            {
                DateTime at = DevicePercent.Clock(s, o.Kind == OverviewKinds.Agents, nowUtc);
                r.Percent = DevicePercent.Of(s, at, history);
                if (!r.Percent.HasValue)
                {
                    // Only the steps that have started are known: which one runs, and for how long the whole has.
                    r.Step = DevicePercent.StepText(s, at);
                    string sofar = OffTime.Elapsed(s, at);
                    if (sofar.Length > 0) r.SoFar = sofar + (r.Failed ? "" : " so far");
                }
                if (!r.Failed)
                {
                    DeploymentEstimate est = null;
                    try { est = DeploymentEstimate.Make(s, at, AutopilotFlow.BoxedTime(s, at), history); }
                    catch (Exception) { est = null; }
                    if (est != null) { r.Left = est.Brief; r.Slow = est.Over; if (!est.Over && !est.Rough) r.FinishUtc = est.FinishUtc; }
                }
                Item cur = null;
                foreach (Item i in s.Items)
                    if (States.IsActive(i.State) && i.Key != SccmFeed.RunKey && (cur == null || i.LastUtc > cur.LastUtc)) cur = i;
                if (cur == null)
                    foreach (Item i in s.Items)
                        if (i.State == State.Pending && i.Key != SccmFeed.RunKey) { cur = i; break; }
                string waits = o.Waiting ? o.WaitsForIntune : null;
                if (waits != null)
                {
                    // Nothing runs: what is on the device waits for Intune to say so.
                    foreach (Item i in s.Items)
                        if (i.Verdict != null && (i.Verdict.Code == VerdictCodes.InstalledWaiting || i.Verdict.Code == VerdictCodes.CspRetrying)) { Phase wp = s.FindPhase(i.PhaseKey); r.Phase = wp != null ? wp.Name : null; break; }
                    r.WaitsFor = "Waiting for Intune: " + waits;
                }
                else if (cur != null)
                {
                    Phase ph = s.FindPhase(cur.PhaseKey);
                    r.Phase = ph != null ? ph.Name : null;
                    // A task sequence step already says what it does, such as Apply Operating System.
                    bool step = (cur.PhaseKey ?? "").StartsWith("ts:", StringComparison.Ordinal);
                    r.WaitsFor = step ? cur.DisplayName : States.Label(cur.State) + " " + cur.DisplayName;
                }
            }
            else if (o.Kind == OverviewKinds.Sccm)
            {
                r.Phase = "Task sequence";
                string t = o.D.StateText ?? "";
                const string last = "Running, last step: ";
                r.WaitsFor = t.StartsWith(last, StringComparison.Ordinal) ? t.Substring(last.Length) : t;
            }
            else r.WaitsFor = o.D.StateText;
            return r;
        }

        static void Count(PeriodStats p, OverviewDevice o, DateTime nowUtc)
        {
            p.Finished++;
            p.FinishedDevices.Add(o);
            if (o.HasFailed)
            {
                p.Failed++;
                p.FailedDevices.Add(o);
            }
            else p.Succeeded++;
        }

        static void Average(PeriodStats p, DateTime nowUtc)
        {
            double sum = 0;
            int n = 0;
            List<double> all = new List<double>();
            foreach (OverviewDevice o in p.FinishedDevices)
            {
                double sec = 0;
                if (o.S != null)
                {
                    FleetRun run = FleetStats.RunOf(o.S, nowUtc);
                    sec = run.Seconds;
                }
                if (sec <= 0)
                {
                    TimeSpan? d = o.D.Duration(nowUtc);
                    sec = d.HasValue ? d.Value.TotalSeconds : 0;
                }
                if (sec <= 0) continue;
                sum += sec;
                n++;
                all.Add(sec);
            }
            p.AvgSeconds = n == 0 ? 0 : sum / n;
            all.Sort();
            p.MedianSeconds = n == 0 ? 0 : n % 2 == 1 ? all[n / 2] : (all[n / 2 - 1] + all[n / 2]) / 2;
        }

        static void Steps(OverviewData data, List<Session> sessions, List<OverviewDevice> devices, DateTime nowUtc)
        {
            if (sessions.Count == 0) return;
            FleetStats st = FleetStats.Build(sessions, nowUtc);
            List<FleetItem> slow = new List<FleetItem>();
            foreach (FleetItem i in st.Items) if (i.Timed > 0) slow.Add(i);
            slow.Sort(delegate (FleetItem a, FleetItem b) { return b.AvgSeconds.CompareTo(a.AvgSeconds); });
            List<FleetItem> fail = new List<FleetItem>();
            foreach (FleetItem i in st.Items) if (i.Failed > 0) fail.Add(i);
            fail.Sort(delegate (FleetItem a, FleetItem b)
            {
                int c = b.Failed.CompareTo(a.Failed);
                return c != 0 ? c : b.FailRate.CompareTo(a.FailRate);
            });
            for (int k = 0; k < slow.Count && k < TopSteps; k++) data.Slowest.Add(Stat(slow[k], devices, false));
            for (int k = 0; k < fail.Count && k < TopSteps; k++) data.FailingMost.Add(Stat(fail[k], devices, true));
        }

        static StepStat Stat(FleetItem f, List<OverviewDevice> devices, bool failedOnly)
        {
            StepStat s = new StepStat();
            s.Name = f.Name;
            s.Kind = f.Kind;
            s.AvgSeconds = f.AvgSeconds;
            s.Failed = f.Failed;
            s.Devices = f.Devices;
            foreach (OverviewDevice o in devices)
            {
                foreach (Item i in o.S.Items)
                {
                    if (i.Kind != f.Kind || !string.Equals(i.DisplayName, f.Name, StringComparison.OrdinalIgnoreCase)) continue;
                    if (failedOnly && i.State != State.Failed) continue;
                    s.On.Add(o);
                    break;
                }
            }
            return s;
        }

        // Findings that are not already a tile of their own: failures, no progress and silence have theirs.
        public static bool WorthActing(Finding f)
        {
            if (f == null || f.Severity < 1) return false;
            return f.Kind != FindingKinds.Failed && f.Kind != FindingKinds.NoUploads && f.Kind != FindingKinds.Stuck
                && f.Kind != FindingKinds.TaskSequence && f.Kind != FindingKinds.WentOn && f.Kind != FindingKinds.MdmErrors;
        }

        static void Attention(OverviewData data, DateTime nowUtc)
        {
            DateTime weekStart = nowUtc - OverviewLoader.Window;
            AttentionTile failed = Tile("failed", 2, 10, "Failed devices");
            AttentionTile stuck = Tile("stuck", 1, 20, "No progress");
            AttentionTile silent = Tile("silent", 1, 30, "Agents that stopped sending");
            AttentionTile findings = Tile("findings", 1, 40, "Findings to act on");
            foreach (OverviewDevice o in data.Devices)
            {
                if (o.D.LastUtc < weekStart) continue;
                if (o.HasFailed && !o.Superseded) failed.Devices.Add(o);
                if (o.Silent && nowUtc - o.D.LastUtc < TimeSpan.FromDays(2)) silent.Devices.Add(o);
                bool noProgress = o.Kind == OverviewKinds.Sccm && o.D.State == State.Unknown && (o.D.StateText ?? "").StartsWith("No status since", StringComparison.Ordinal);
                bool worth = false;
                if (o.S != null)
                    foreach (Finding f in o.S.Findings)
                    {
                        if (f.Kind == FindingKinds.Stuck && o.Running(nowUtc)) noProgress = true;
                        if (WorthActing(f)) worth = true;
                    }
                if (noProgress) stuck.Devices.Add(o);
                if (worth && !o.HasFailed) findings.Devices.Add(o);
            }
            Finish(failed, "failed in the last 7 days.", "Look at what failed first: the error is decoded on each device.");
            Finish(stuck, "running without anything new for a while.", "An install may hang, or the device waits for something it does not get.");
            Finish(silent, "stopped uploading in the middle of a deployment.", "The device is off, restarting, asleep or without network.");
            Finish(findings, "with findings such as retries, the ESP time limit or a slow download.", null);
            foreach (AttentionTile t in new AttentionTile[] { failed, stuck, silent, findings })
                if (t.Count > 0) data.Attention.Add(t);
        }

        static AttentionTile Tile(string key, int level, int order, string title)
        {
            AttentionTile t = new AttentionTile();
            t.Key = key;
            t.Level = level;
            t.Order = order;
            t.Title = title;
            t.ActionText = "Show the devices";
            return t;
        }

        static void Finish(AttentionTile t, string what, string hint)
        {
            t.Devices.Sort(delegate (OverviewDevice a, OverviewDevice b) { return b.D.LastUtc.CompareTo(a.D.LastUtc); });
            t.Count = t.Devices.Count;
            if (t.Count == 0) return;
            string names = t.Devices[0].D.Device + (t.Count > 1 ? " and " + (t.Count - 1) + " more" : "");
            t.Text = (t.Count == 1 ? "1 device " : t.Count + " devices ") + what + " " + names + "." + (hint != null ? " " + hint : "");
        }

        // What is missing to see devices on Overview. Under both sides, a side shows only when something of it is set up
        // or nothing is set up at all, so someone who uses only SCCM is not asked for Hosted storage.
        public static List<SetupNeed> SetupNeeds(bool storage, bool customer, bool sccm, string side)
        {
            return SetupNeeds(storage, customer, sccm, side, Features.HostedOffered(storage));
        }

        // hostedOffered false: Hosted storage is not asked for, since it is coming later; the first customer, made with
        // Set up a customer, brings its own storage.
        public static List<SetupNeed> SetupNeeds(bool storage, bool customer, bool sccm, string side, bool hostedOffered)
        {
            return SetupNeeds(storage, customer, sccm, side, hostedOffered, null);
        }

        // The facts of this PC (customers made with Set up a customer count), and the side shown.
        public static List<SetupNeed> SetupNeeds(SideFacts f, string side)
        {
            if (f == null) f = new SideFacts();
            return SetupNeeds(f.Storage, f.Customers, f.SccmServer, side, Features.HostedOffered(f.Storage), f.Unreadable);
        }

        // unreadable: customers set up here that have no viewer link on this PC, so Overview cannot read their devices.
        public static List<SetupNeed> SetupNeeds(bool storage, bool customer, bool sccm, string side, bool hostedOffered, string[] unreadable)
        {
            List<SetupNeed> l = new List<SetupNeed>();
            bool intuneAny = storage || customer;
            bool showIntune = side == DeviceSides.Intune || (side != DeviceSides.Sccm && (intuneAny || !sccm));
            bool showSccm = side == DeviceSides.Sccm || (side != DeviceSides.Intune && !intuneAny);
            if (showIntune)
            {
                if (!storage && hostedOffered) l.Add(Need(Storage, "Hosted storage", "One storage account in your Azure. Devices download TrackVice from it and upload what they see to it.", "Set up Hosted storage"));
                if (!customer) l.Add(Need(Customer, "A first customer", "A customer or your own tenant. TrackVice adds the platform script that installs the agent on new devices.", "Set up a customer"));
                if (unreadable != null && unreadable.Length > 0)
                    l.Add(Need(ViewerLink, unreadable.Length == 1 ? unreadable[0] + " has no viewer link on this PC" : unreadable.Length + " customers have no viewer link on this PC",
                        "Overview reads devices with the viewer link" + (unreadable.Length > 1 ? " (" + string.Join(", ", unreadable) + ")" : "") + ". Edit the customer and choose Get it from storage, or run Set up a customer again for it.", "Edit customer"));
            }
            if (showSccm && !sccm)
            {
                SetupNeed s = Need(Sccm, "Using SCCM? Connect your site", "Enter the SMS Provider of your site to see task sequences from their status messages.", "Connect SCCM");
                // Asked for on the SCCM side. Anywhere else it is a way in, not something that is missing.
                s.Optional = side != DeviceSides.Sccm;
                l.Add(s);
            }
            return l;
        }

        // "as read 09:12" for a device of a source that could not be read now, else null.
        public static string AsReadText(DateTime? asOfUtc)
        {
            return asOfUtc.HasValue ? "as read " + asOfUtc.Value.ToLocalTime().ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture) : null;
        }

        // What to do about a reason, when it is one the user can fix: a link that expired or was refused.
        public static string HintFor(string reason)
        {
            string r = (reason ?? "").ToLowerInvariant();
            if (r.Contains("expired") || r.Contains("403") || r.Contains("forbidden") || r.Contains("not authorized") || r.Contains("signature")) return "Edit the customer to renew the viewer link.";
            return null;
        }

        static string Sentence(string reason)
        {
            string r = (reason ?? "").Trim();
            if (r.Length == 0) return "no reason was given.";
            if (r.Length > 1 && char.IsUpper(r[0]) && char.IsLower(r[1])) r = char.ToLowerInvariant(r[0]) + r.Substring(1);
            return r.EndsWith(".", StringComparison.Ordinal) || r.EndsWith("!", StringComparison.Ordinal) || r.EndsWith("?", StringComparison.Ordinal) ? r : r + ".";
        }

        // One entry per source, the problem of its device list first.
        public static List<SourceProblem> Sources(IEnumerable<SourceProblem> problems)
        {
            List<SourceProblem> l = new List<SourceProblem>();
            if (problems == null) return l;
            foreach (SourceProblem p in problems)
            {
                if (p == null) continue;
                SourceProblem have = null;
                foreach (SourceProblem x in l) if (x.Kind == p.Kind && string.Equals(x.Name, p.Name, StringComparison.OrdinalIgnoreCase)) have = x;
                if (have == null) l.Add(p);
                else if (have.Older && !p.Older) l[l.IndexOf(have)] = p;
            }
            return l;
        }

        // The words after "Updated 09:30:07, read every 4 min." that say which source could not be read and why. Empty
        // when every source was read. One source: its name, the reason and what to do. More: how many, and which.
        public static string ProblemLine(List<SourceProblem> problems)
        {
            List<SourceProblem> l = Sources(problems);
            if (l.Count == 0) return "";
            if (l.Count == 1)
            {
                SourceProblem p = l[0];
                if (p.AsOfUtc.HasValue)
                    return p.Name + ": shown as read at " + p.AsOfUtc.Value.ToLocalTime().ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture) + "; the newest read failed: " + Sentence(p.Reason) + (string.IsNullOrEmpty(p.Hint) ? "" : " " + p.Hint);
                return p.Name + " (" + OverviewLoader.KindName(p.Kind) + ") could not be read: " + Sentence(p.Reason) + (string.IsNullOrEmpty(p.Hint) ? "" : " " + p.Hint);
            }
            List<string> names = new List<string>();
            List<string> shown = new List<string>();
            foreach (SourceProblem p in l)
            {
                names.Add(p.Name + " (" + (p.Kind == OverviewKinds.Sccm ? "SCCM" : "agent devices") + ")");
                if (p.AsOfUtc.HasValue) shown.Add(p.Name);
            }
            return l.Count + " could not be read: " + string.Join(", ", names.ToArray()) + "." + (shown.Count > 0 ? " Shown as last read: " + string.Join(", ", shown.ToArray()) + "." : "");
        }

        // The tiles of Needs attention for sources that could not be read, so a failed source is more than a count.
        static void NotRead(OverviewData data, OverviewSnapshot snap, OverviewFilter f)
        {
            if (snap == null) return;
            foreach (SourceProblem p in Sources(snap.Failed))
            {
                if (!string.IsNullOrEmpty(f.Customer) && !string.Equals(f.Customer, p.Customer, StringComparison.OrdinalIgnoreCase)) continue;
                if (!DeviceSides.Matches(p.Kind == OverviewKinds.Sccm ? DeviceSides.Sccm : DeviceSides.Intune, f.Side)) continue;
                AttentionTile t = new AttentionTile();
                t.Key = "notread:" + p.Name;
                t.Level = 1;
                t.Order = 5;
                t.Title = "Not read: " + p.Name;
                t.Count = 1;
                t.Text = char.ToUpperInvariant(Sentence(p.Reason)[0]) + Sentence(p.Reason).Substring(1) + (string.IsNullOrEmpty(p.Hint) ? "" : " " + p.Hint) +
                    (p.AsOfUtc.HasValue ? " The devices shown are as read at " + p.AsOfUtc.Value.ToLocalTime().ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture) + "." : " Its devices are not counted.");
                // A share or an SMS Provider of a customer that was not opened: the tile reads it (OverviewUnasked).
                if (!string.IsNullOrEmpty(p.Customer)) t.ActionText = OverviewUnasked.IsReason(p.Reason) ? OverviewUnasked.ReadNow : "Edit customer";
                data.Attention.Add(t);
            }
        }

        // The title of the empty Now tile when nothing is deploying. "Nothing set up yet" only when the facts say nothing is
        // set up on this side; a customer that exists but cannot be read, or was not read yet, is said as that.
        public static string EmptyTitle(string side, bool storage, bool customer, bool sccm, bool hasSources, bool read, int unreadable)
        {
            bool any = side == DeviceSides.Sccm ? sccm : side == DeviceSides.Intune ? storage || customer : storage || customer || sccm;
            if (!any) return side == DeviceSides.Sccm ? "No SCCM site yet" : side == DeviceSides.Intune ? "No devices with the agent yet" : "Nothing set up yet";
            if (!hasSources) return unreadable > 0 && side != DeviceSides.Sccm ? "No viewer link on this PC" : "Not read yet";
            return read ? "Nothing deploys right now" : "Not read yet";
        }

        // How many of the needs are missing: the optional ones are not counted.
        public static int Missing(List<SetupNeed> needs)
        {
            int n = 0;
            foreach (SetupNeed x in needs) if (!x.Optional) n++;
            return n;
        }

        static SetupNeed Need(string id, string title, string text, string action)
        {
            SetupNeed n = new SetupNeed();
            n.Id = id;
            n.Title = title;
            n.Text = text;
            n.ActionText = action;
            return n;
        }

        // 1 h 04 min, or a dash when there is nothing to show.
        public static string Time(double seconds)
        {
            return seconds <= 0 ? "-" : Txt.DurationShort(TimeSpan.FromSeconds(seconds));
        }

        public static string Rate(double? percent)
        {
            return percent.HasValue ? Math.Round(percent.Value).ToString(System.Globalization.CultureInfo.InvariantCulture) + " %" : "-";
        }
    }
}
