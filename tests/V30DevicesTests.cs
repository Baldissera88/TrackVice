namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;

    public static class V30DevicesTests
    {
        static readonly DateTime Now = new DateTime(2026, 12, 15, 12, 0, 0, DateTimeKind.Utc);

        sealed class FakeSource : IOverviewSource
        {
            readonly string customer, kind;
            public List<RemoteDeployment> Rows = new List<RemoteDeployment>();
            public int Reads;
            public DateTime LastFrom;
            public Exception Fail;
            public int Every = 60;

            public FakeSource(string customer, string kind) { this.customer = customer; this.kind = kind; }
            public string Customer { get { return customer; } }
            public string Kind { get { return kind; } }
            public int RefreshSeconds { get { return Every; } }
            public IRemoteCatalog Catalog { get { return null; } }
            public Session Load(RemoteDeployment d) { return null; }

            public List<RemoteDeployment> List(DateTime sinceUtc)
            {
                Reads++;
                LastFrom = sinceUtc;
                if (Fail != null) throw Fail;
                return new List<RemoteDeployment>(Rows);
            }
        }

        static RemoteDeployment Dep(string key, string device, State state, DateTime last, string version)
        {
            RemoteDeployment d = new RemoteDeployment();
            d.Key = key;
            d.Device = device;
            d.State = state;
            d.StateText = states(state);
            d.LastUtc = last;
            d.StartUtc = last.AddMinutes(-20);
            d.Version = version;
            d.User = "Autopilot";
            return d;
        }

        static string states(State s) { return States.Label(s); }

        static OverviewDevice Dev(string customer, RemoteDeployment d, string kind)
        {
            OverviewDevice o = new OverviewDevice();
            o.Customer = customer;
            o.Kind = kind;
            o.D = d;
            return o;
        }

        static FoundDevice Dev(string customer, string name)
        {
            FoundDevice f = new FoundDevice();
            f.Customer = customer;
            f.Device = name;
            f.Id = name;
            f.Source = RecentSources.Agent;
            return f;
        }

        static List<string> Names(List<FoundDevice> rows)
        {
            List<string> l = new List<string>();
            foreach (FoundDevice f in rows) l.Add(f.Device);
            return l;
        }

        static string Join(List<FoundDevice> rows) { return string.Join(",", Names(rows).ToArray()); }

        public static void Run()
        {
            PerCustomerTests();
            BuildInSnapshotTests();
            BuildBeyondTests();
            ReplacedAndFilterTests();
            CountsAndChipsTests();
            LabelsAndStateTests();
            CacheTests();
            SourceChecks();
        }

        static void PerCustomerTests()
        {
            List<FoundDevice> rows = new List<FoundDevice>();
            rows.Add(Dev("Contoso", "A1"));
            rows.Add(Dev("Contoso", "A2"));
            rows.Add(Dev("Fabrikam", "B1"));
            rows.Add(Dev("contoso", "A3"));
            rows.Add(Dev(null, "X1"));
            rows.Add(null);
            Dictionary<string, int> d = DeviceRows.PerCustomer(rows);
            T.Eq(3, d["Contoso"], "per customer: Contoso (any case)");
            T.Eq(1, d["Fabrikam"], "per customer: Fabrikam");
            T.Eq(1, d[""], "per customer: no customer under empty name");
            T.Eq(3, d.Count, "per customer: three keys");
            T.Eq(0, DeviceRows.PerCustomer(null).Count, "per customer: null list is empty");
            T.Eq(0, DeviceRows.PerCustomer(new List<FoundDevice>()).Count, "per customer: empty list is empty");
        }

        static OverviewSnapshot Snap()
        {
            OverviewSnapshot s = new OverviewSnapshot();
            s.Agents = true;
            s.ReadUtc = Now;
            s.Devices.Add(Dev("Contoso", Dep("c1", "CONTOSO-LT0417", State.Installing, Now.AddMinutes(-1), "2.9.0"), OverviewKinds.Agents));
            s.Devices.Add(Dev("Contoso", Dep("c2", "CONTOSO-LT0433", State.Failed, Now.AddMinutes(-3), "2.9.0"), OverviewKinds.Agents));
            s.Devices.Add(Dev("Fabrikam", Dep("f1", "FAB-PC117", State.Installing, Now.AddMinutes(-2), "2.8.2"), OverviewKinds.Agents));
            s.Devices.Add(Dev("Northwind", Dep("n1", "NW-PC0021", State.Succeeded, Now.AddHours(-2), "2.9.0"), OverviewKinds.Agents));
            s.Devices.Add(Dev("Northwind", Dep("n2", "NW-PC0019", State.Succeeded, Now.AddHours(-30), "2.9.0"), OverviewKinds.Agents));
            s.Devices.Add(Dev("Adatum", Dep("a1", "ADATUM-LT009", State.Failed, Now.AddDays(-5), "2.8.1"), OverviewKinds.Agents));
            return s;
        }

        static void BuildInSnapshotTests()
        {
            OverviewSnapshot snap = Snap();
            List<OverviewDevice> lists = new List<OverviewDevice>();
            lists.Add(Dev("Woodgrove", Dep("w1", "WG-KIOSK03", State.Succeeded, Now.AddHours(-1), "2.9.0"), OverviewKinds.Agents));
            OverviewFilter all = new OverviewFilter();
            List<FoundDevice> r24 = DeviceRows.Build(snap, lists, all, TimeRange.Day, Now);
            T.Eq("CONTOSO-LT0417,FAB-PC117,CONTOSO-LT0433,NW-PC0021", Join(r24), "build 24 h: newest first, from the snapshot only");
            List<FoundDevice> r3 = DeviceRows.Build(snap, lists, all, TimeRange.ThreeDays, Now);
            T.Eq(5, r3.Count, "build 3 d: includes the device seen 30 h ago");
            List<FoundDevice> r7 = DeviceRows.Build(snap, lists, all, TimeRange.Week, Now);
            T.Eq(6, r7.Count, "build 7 d: includes the device seen 5 days ago");
            T.Check(!Names(r7).Contains("WG-KIOSK03"), "build 7 d: range lists are not used inside the snapshot window");
            T.Eq(0, DeviceRows.Build(null, null, all, TimeRange.Week, Now).Count, "build: no snapshot gives no rows");
            T.Eq(6, DeviceRows.Build(snap, null, null, null, Now).Count, "build: null filter and range use the defaults");
            // Today starts at local midnight.
            DateTime from = TimeRange.Today.FromUtc(Now);
            OverviewSnapshot td = new OverviewSnapshot();
            td.Devices.Add(Dev("Contoso", Dep("t1", "T-IN", State.Succeeded, from.AddMinutes(1), "2.9.0"), OverviewKinds.Agents));
            td.Devices.Add(Dev("Contoso", Dep("t2", "T-OUT", State.Succeeded, from.AddMinutes(-1), "2.9.0"), OverviewKinds.Agents));
            T.Eq("T-IN", Join(DeviceRows.Build(td, null, all, TimeRange.Today, Now)), "build today: from local midnight");
        }

        static void BuildBeyondTests()
        {
            OverviewSnapshot snap = Snap();
            List<OverviewDevice> lists = new List<OverviewDevice>();
            lists.Add(Dev("Woodgrove", Dep("w1", "WG-KIOSK03", State.Succeeded, Now.AddDays(-12), "2.9.0"), OverviewKinds.Agents));
            // The same deployment as one in the snapshot: the snapshot one stays, once.
            lists.Add(Dev("Northwind", Dep("n2", "NW-PC0019", State.Succeeded, Now.AddHours(-30), "2.9.0"), OverviewKinds.Agents));
            lists.Add(Dev("Contoso", Dep("old1", "CONTOSO-PC204", State.Succeeded, Now.AddDays(-40), "2.9.0"), OverviewKinds.Agents));
            List<FoundDevice> r30 = DeviceRows.Build(snap, lists, new OverviewFilter(), TimeRange.Month, Now);
            T.Eq(7, r30.Count, "build 30 d: snapshot devices plus list rows, no duplicate");
            T.Check(Names(r30).Contains("WG-KIOSK03"), "build 30 d: list row beyond the snapshot window is shown");
            T.Check(!Names(r30).Contains("CONTOSO-PC204"), "build 30 d: a row older than the range is left out");
            int n = 0;
            foreach (FoundDevice f in r30) if (f.Device == "NW-PC0019") n++;
            T.Eq(1, n, "build 30 d: same key from list and snapshot counts once");
            T.Eq("WG-KIOSK03", r30[r30.Count - 1].Device, "build 30 d: oldest last");
            List<FoundDevice> r12 = DeviceRows.Build(snap, lists, new OverviewFilter(), TimeRange.Year, Now);
            T.Eq(8, r12.Count, "build 12 mo: everything in the lists");
            T.Check(r12[0].Loaded != null, "build: rows carry the device they came from");
        }

        static void ReplacedAndFilterTests()
        {
            OverviewSnapshot snap = new OverviewSnapshot();
            // An unfinished deployment that the same device started over: only the newer one is shown.
            snap.Devices.Add(Dev("Contoso", Dep("o1", "CONTOSO-LT1", State.Installing, Now.AddHours(-5), "2.9.0"), OverviewKinds.Agents));
            snap.Devices.Add(Dev("Contoso", Dep("o2", "CONTOSO-LT1", State.Installing, Now.AddMinutes(-2), "2.9.0"), OverviewKinds.Agents));
            snap.Devices.Add(Dev("Fabrikam", Dep("s1", "FAB-SCCM1", State.Succeeded, Now.AddHours(-1), null), OverviewKinds.Sccm));
            snap.Devices.Add(Dev("Fabrikam", Dep("a1", "FAB-AG1", State.Succeeded, Now.AddHours(-2), "2.9.0"), OverviewKinds.Agents));
            List<FoundDevice> rows = DeviceRows.Build(snap, null, new OverviewFilter(), TimeRange.Week, Now);
            T.Eq(3, rows.Count, "replaced: the older deployment of a reinstalled device is left out");
            T.Check(rows[0].Id == "o2", "replaced: the newer one stays");
            OverviewFilter cu = new OverviewFilter();
            cu.Customer = "fabrikam";
            T.Eq("FAB-SCCM1,FAB-AG1", Join(DeviceRows.Build(snap, null, cu, TimeRange.Week, Now)), "filter: customer, any case");
            OverviewFilter side = new OverviewFilter();
            side.Side = DeviceSides.Sccm;
            T.Eq("FAB-SCCM1", Join(DeviceRows.Build(snap, null, side, TimeRange.Week, Now)), "filter: side SCCM");
            // The replaced mark is also applied to rows that come from the range lists.
            List<OverviewDevice> lists = new List<OverviewDevice>();
            lists.Add(Dev("Woodgrove", Dep("x1", "WG-1", State.Installing, Now.AddDays(-20), "2.9.0"), OverviewKinds.Agents));
            lists.Add(Dev("Woodgrove", Dep("x2", "WG-1", State.Succeeded, Now.AddDays(-10), "2.9.0"), OverviewKinds.Agents));
            List<FoundDevice> r = DeviceRows.Build(new OverviewSnapshot(), lists, new OverviewFilter(), TimeRange.Month, Now);
            T.Eq(1, r.Count, "replaced: MarkReplaced runs over list rows too");
            T.Eq("x2", r.Count > 0 ? r[0].Id : "", "replaced: the newest list row stays");
        }

        static void CountsAndChipsTests()
        {
            List<FoundDevice> rows = DeviceRows.Build(Snap(), null, new OverviewFilter(), TimeRange.Week, Now);
            DeviceCounts c = DeviceRows.Counts(rows, "2.9.0", Now);
            T.Eq(6, c.All, "counts: all");
            T.Eq(2, c.Deploying, "counts: deploying");
            T.Eq(2, c.Failed, "counts: failed");
            T.Eq(2, c.Older, "counts: older agent (2.8.2 and 2.8.1 against 2.9.0)");
            T.Eq(2, c.Of(DeviceChips.Failed), "counts: Of(chip)");
            T.Eq(6, c.Of("nonsense"), "counts: unknown chip is all");
            DeviceCounts none = DeviceRows.Counts(rows, "", Now);
            T.Eq(0, none.Older, "counts: no published version, nobody is older");
            T.Eq(0, DeviceRows.Counts(null, "2.9.0", Now).All, "counts: null list");
            T.Eq("CONTOSO-LT0417,FAB-PC117", Join(DeviceRows.ForChip(rows, DeviceChips.Deploying, "2.9.0", Now)), "chip deploying");
            T.Eq("CONTOSO-LT0433,ADATUM-LT009", Join(DeviceRows.ForChip(rows, DeviceChips.Failed, "2.9.0", Now)), "chip failed");
            T.Eq("FAB-PC117,ADATUM-LT009", Join(DeviceRows.ForChip(rows, DeviceChips.Older, "2.9.0", Now)), "chip older agent");
            T.Eq(6, DeviceRows.ForChip(rows, null, "2.9.0", Now).Count, "chip null is all");
            T.Eq("CONTOSO-LT0417,CONTOSO-LT0433", Join(DeviceRows.Search(rows, "contoso lt04")), "search: every word must be found");
            T.Eq("FAB-PC117", Join(DeviceRows.Search(rows, "fabrikam")), "search: customer");
            T.Eq(6, DeviceRows.Search(rows, "  ").Count, "search: empty shows all");
            T.Eq(DeviceChips.Failed, DeviceChips.Parse(" FAILED "), "chip parse: trims, any case");
            T.Eq(DeviceChips.All, DeviceChips.Parse("x"), "chip parse: unknown is all");
            T.Eq("Older agent", DeviceChips.Label(DeviceChips.Older), "chip label");
        }

        static void LabelsAndStateTests()
        {
            List<FoundDevice> rows = DeviceRows.Build(Snap(), null, new OverviewFilter(), TimeRange.Week, Now);
            Dictionary<string, FoundDevice> by = new Dictionary<string, FoundDevice>();
            foreach (FoundDevice f in rows) by[f.Device] = f;
            T.Eq("Deploying", DeviceRows.StateLabel(by["CONTOSO-LT0417"], Now), "label: deploying without a session has no percent");
            T.Eq("Failed", DeviceRows.StateLabel(by["CONTOSO-LT0433"], Now), "label: failed");
            T.Eq("Done", DeviceRows.StateLabel(by["NW-PC0021"], Now), "label: done");
            OverviewDevice quiet = Dev("Contoso", Dep("q1", "Q", State.Installing, Now.AddHours(-3), "2.9.0"), OverviewKinds.Agents);
            quiet.D.StateText = "No upload for 3 h";
            T.Eq("Stopped sending", DeviceRows.StateLabel(FoundDevice.Of(quiet), Now), "label: no upload for long");
            T.Eq(DeviceRows.Quiet, DeviceRows.StateOf(FoundDevice.Of(quiet), Now), "state: quiet");
            FoundDevice plain = Dev("Contoso", "P");
            plain.State = State.Failed;
            T.Eq(DeviceRows.Failed, DeviceRows.StateOf(plain, Now), "state: row without a device, from its state");
            plain.State = State.Unknown;
            plain.StateText = "";
            T.Eq("Waiting", DeviceRows.StateLabel(plain, Now), "label: nothing known");
            T.Eq(DeviceRows.Other, DeviceRows.StateOf(null, Now), "state: null");
            T.Eq("48 in the last 3 days", DeviceRows.Subtitle(48, TimeRange.ThreeDays), "subtitle 3 d");
            T.Eq("1 today", DeviceRows.Subtitle(1, TimeRange.Today), "subtitle today");
            T.Eq("5 in the last 12 months", DeviceRows.Subtitle(5, TimeRange.Year), "subtitle 12 mo");
            T.Eq("5 in the last 24 hours", DeviceRows.Subtitle(5, TimeRange.Day), "subtitle 24 h");
            // State kept in the Back list.
            T.Check(DeviceRows.SaveState("all", "") == null, "state: nothing to keep");
            T.Eq("chip=failed", DeviceRows.SaveState("failed", null), "state: chip");
            T.Eq("chip=all;q=lt04 x", DeviceRows.SaveState("all", " lt04;x "), "state: query, semicolons dropped");
            string chip, q;
            DeviceRows.ParseState("chip=deploying;q=fab", out chip, out q);
            T.Eq("deploying", chip, "state parse: chip");
            T.Eq("fab", q, "state parse: query");
            DeviceRows.ParseState("junk;chip=;q", out chip, out q);
            T.Eq("all", chip, "state parse: bad input gives all");
            T.Eq("", q, "state parse: bad input gives no query");
            DeviceRows.ParseState(null, out chip, out q);
            T.Eq("all", chip, "state parse: null");
        }

        static void CacheTests()
        {
            FakeSource a = new FakeSource("Contoso", OverviewKinds.Agents), s = new FakeSource("Contoso", OverviewKinds.Sccm);
            s.Every = 300;
            a.Rows.Add(Dep("a1", "A-1", State.Succeeded, Now.AddDays(-10), "2.9.0"));
            s.Rows.Add(Dep("s1", "S-1", State.Succeeded, Now.AddDays(-12), null));
            List<IOverviewSource> src = new List<IOverviewSource>();
            src.Add(a);
            src.Add(s);
            RangeListCache c = new RangeListCache();
            RangeListCache.Result r = c.Read(src, TimeRange.Month, Now, false);
            T.Eq(2, r.Rows.Count, "cache: first read gets both lists");
            T.Eq(2, r.Read, "cache: two lists read");
            T.Check(r.Rows[0].Source == a && r.Rows[0].Customer == "Contoso" && r.Rows[0].Kind == OverviewKinds.Agents, "cache: rows carry customer, kind and source");
            T.Check(a.LastFrom == TimeRange.Month.FromUtc(Now), "cache: the list is asked from the start of the range");
            r = c.Read(src, TimeRange.Month, Now.AddSeconds(30), false);
            T.Eq(0, r.Read, "cache: not read again inside the cadence");
            T.Eq(2, r.Reused, "cache: both reused");
            T.Eq(2, r.Rows.Count, "cache: reused rows are returned");
            T.Eq(1, a.Reads, "cache: agent list read once");
            r = c.Read(src, TimeRange.Month, Now.AddSeconds(61), false);
            T.Eq(2, a.Reads, "cache: agent list read again after 60 s");
            T.Eq(1, s.Reads, "cache: SCCM list has its own, longer cadence");
            T.Eq(1, r.Read, "cache: only the due list is read");
            r = c.Read(src, TimeRange.Month, Now.AddSeconds(62), true);
            T.Eq(2, r.Read, "cache: force reads all");
            // Separate per range id.
            r = c.Read(src, TimeRange.Quarter, Now.AddSeconds(62), false);
            T.Eq(2, r.Read, "cache: another range is read on its own");
            T.Eq(2, c.Rows(TimeRange.Quarter).Count, "cache: rows for the range");
            T.Eq(0, c.Rows(TimeRange.Year).Count, "cache: no rows for a range not read");
            T.Eq(4, c.Count, "cache: one entry per source and range");
            // A failed read keeps the last good rows and says why.
            a.Fail = new InvalidOperationException("no");
            r = c.Read(src, TimeRange.Month, Now.AddSeconds(200), false);
            T.Eq(1, r.Failed.Count, "cache: failure is reported");
            T.Check(r.Failed.Count > 0 && r.Failed[0].Key == a, "cache: failure names the source");
            T.Eq(2, r.Rows.Count, "cache: failed list keeps its old rows");
            T.Check(r.AnyGood, "cache: the other list still counts as read");
            // Never read and failing: no rows, no entry.
            FakeSource b = new FakeSource("Fabrikam", OverviewKinds.Agents);
            b.Fail = new InvalidOperationException("no");
            List<IOverviewSource> one = new List<IOverviewSource>();
            one.Add(b);
            RangeListCache c2 = new RangeListCache();
            r = c2.Read(one, TimeRange.Month, Now, false);
            T.Eq(0, r.Rows.Count, "cache: nothing yet, nothing shown");
            T.Check(!r.AnyGood, "cache: nothing was read");
            b.Fail = null;
            r = c2.Read(one, TimeRange.Month, Now.AddSeconds(1), false);
            T.Eq(1, b.Reads - 1, "cache: a failed list is tried again at the next call");
            // The set of sources changed: everything dropped.
            List<IOverviewSource> changed = new List<IOverviewSource>();
            changed.Add(a);
            a.Fail = null;
            int before = a.Reads;
            c.Read(changed, TimeRange.Month, Now.AddSeconds(201), false);
            T.Eq(before + 1, a.Reads, "cache: new set of sources reads again");
            T.Eq(1, c.Count, "cache: old entries were dropped with the old signature");
            T.Eq("Contoso|agents;Contoso|sccm;", RangeListCache.Signature(src), "cache: signature");
            c.Clear();
            T.Eq(0, c.Count, "cache: clear");
            T.Eq(0, c.Read(null, TimeRange.Month, Now, false).Rows.Count, "cache: null sources");
        }

        static string Src(string file)
        {
            string dir = AppDomain.CurrentDomain.BaseDirectory;
            for (int i = 0; i < 6; i++)
            {
                string p = Path.Combine(dir, "src", file);
                if (File.Exists(p)) return File.ReadAllText(p);
                dir = Path.GetFullPath(Path.Combine(dir, ".."));
            }
            return "";
        }

        static void SourceChecks()
        {
            string remote = Src("Ui.Remote.cs");
            T.Check(remote.Contains("public int PresetHours = -1;"), "source: RemoteDialog.PresetHours defaults to none");
            T.Check(remote.Contains("TimeRange.Cover(PresetHours, SinceHours)"), "source: the preset maps by Cover");
            T.Check(remote.Contains("since.Selected = 1;"), "source: the classic default stays 3 d");
            T.Check(remote.Contains("PresetHours > 0"), "source: the preset applies only when set");
            int load = remote.IndexOf("void LoadList()", StringComparison.Ordinal);
            int bind = remote.IndexOf("void Bind()", StringComparison.Ordinal);
            string body = load >= 0 && bind > load ? remote.Substring(load, bind - load) : "";
            T.Check(body.Contains("readState.Begin()") && body.Contains("readState.Failed(err") && body.Contains("readState.Good("), "source: LoadList sets the read status");
            int fail = body.IndexOf("readState.Failed(err", StringComparison.Ordinal);
            int keep = body.IndexOf("all = l;", StringComparison.Ordinal);
            T.Check(fail > 0 && keep > fail, "source: on an error the list returns before all is replaced");
            T.Check(body.Contains("OfflineText.Line(readState"), "source: the offline line is the status text");
            T.Check(remote.Contains("watch.Back += networkBack") && remote.Contains("w.Back -= networkBack"), "source: the Back event is subscribed and unsubscribed");
            int closed = remote.IndexOf("FormClosed += delegate", StringComparison.Ordinal);
            T.Check(closed > 0 && remote.IndexOf("Back -= networkBack", closed, StringComparison.Ordinal) > closed, "source: Back is unsubscribed in FormClosed");
            T.Check(Src("Ui.Overview.cs").Contains("class DeviceListPage"), "source: DeviceListPage stays in Ui.Overview.cs");
            string page = Src("Ui.V3Devices.cs");
            T.Check(page.Contains("class V3DevicesPage : ShellPage"), "source: the page is a ShellPage");
            T.Check(!page.Contains(".List(") && !page.Contains("Stores.Open") && !page.Contains("ConnectSccm(") && !page.Contains(".History("), "source: the page reads no storage or list itself");
            T.Check(!page.Contains("CustomerUi.Book.Current ="), "source: the page never changes the customer in use");
            T.Check(!page.Contains("SetLayout("), "source: the page never switches the layout");
            T.Check(page.Contains("ThreadPool.QueueUserWorkItem") && page.Contains("req != lastReq"), "source: range lists are read off the UI thread and stale results dropped");
            int deact = page.IndexOf("public override void Deactivate()", StringComparison.Ordinal);
            string dbody = deact >= 0 ? page.Substring(deact, Math.Min(300, page.Length - deact)) : "";
            T.Check(dbody.Contains("tick.Stop()") && dbody.Contains("typing.Stop()"), "source: Deactivate stops the page timers");
            T.Check(page.Contains("public override void Shot(ShotRequest r)"), "source: the page has a Shot");
            T.Check(!page.Contains("ViewState") || !page.Contains("RangeChanged +="), "source: the page does not subscribe to ViewState events");
            T.Check(page.Contains("public override bool UsesTimeRange { get { return true; } }") && page.Contains("public override bool UsesCustomerFilter { get { return true; } }") && page.Contains("public override bool UsesSnapshot { get { return true; } }"), "source: range, customer and snapshot are used");
            T.Check(page.Contains("RemoteDialog.Intune") && page.Contains("RemoteDialog.Sccm") && page.Contains("RemoteDialog.Agents") && page.Contains("OpenRemote(kind, false, DeviceSides.Both, hours);")
                && System.IO.File.ReadAllText("src/Ui.MainForm.cs").Contains("if (presetHours >= 0) d.PresetHours = presetHours;"), "source: the three list buttons open the classic dialog with the range as preset");
            T.Check(page.Contains("OpenRecentList(\"\")"), "source: Recent devices opens the classic recent list");
            T.Check(Src("Ui.Overview.cs").Contains("DeviceListPage") && !Src("Ui.Overview.cs").Contains("V3Devices"), "source: the classic list page does not know the new page");
        }
    }
}
