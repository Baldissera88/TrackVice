namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;

    // Package P5: RangeReport (rows, history, the span before, partial numbers, per day and month), the CSV of a range
    // and the presets of the classic dialogs.
    public static class V30ReportsTests
    {
        static readonly DateTime Now = new DateTime(2026, 12, 15, 12, 0, 0, DateTimeKind.Utc);
        static int storeNo;

        sealed class MemStore : ISessionStore
        {
            readonly string title = "v30reports-" + (++storeNo);
            public readonly Dictionary<string, StoreEntry> Blobs = new Dictionary<string, StoreEntry>();
            public string Title { get { return title; } }
            public void Put(string name, byte[] data, Dictionary<string, string> meta)
            {
                StoreEntry e = new StoreEntry();
                e.Name = name;
                e.ModifiedUtc = DateTime.UtcNow;
                e.Size = data.Length;
                if (meta != null) foreach (KeyValuePair<string, string> kv in meta) e.Meta[kv.Key] = kv.Value;
                Blobs[name] = e;
            }
            public List<StoreEntry> List(string prefix)
            {
                List<StoreEntry> l = new List<StoreEntry>();
                foreach (StoreEntry e in Blobs.Values) if (e.Name.StartsWith(prefix, StringComparison.Ordinal)) l.Add(e);
                return l;
            }
            public byte[] Get(string name) { return new byte[0]; }
            public void Record(string id, string device, string profile, DateTime start, string result, string failedItem)
            {
                DeploymentRecord r = new DeploymentRecord();
                r.Id = id;
                r.Device = device;
                r.Kind = "Autopilot";
                r.Profile = profile;
                r.Result = result;
                r.StartUtc = start;
                r.EndUtc = start.AddMinutes(40);
                r.Seconds = 2400;
                r.Items = 10;
                r.Failed = result == ReportResult.Done ? 0 : 1;
                r.FailedItem = failedItem;
                Put(DeploymentRecord.BlobName(id), r.Json(), r.Meta());
            }
        }

        static OverviewDevice Dev(string customer, string name, string key, DateTime start, State st, string profile)
        {
            OverviewDevice o = new OverviewDevice();
            o.Customer = customer;
            o.Kind = OverviewKinds.Agents;
            o.D = new RemoteDeployment();
            o.D.Key = key;
            o.D.Device = name;
            o.D.Profile = profile;
            o.D.StartUtc = start;
            o.D.EndUtc = start.AddMinutes(30);
            o.D.LastUtc = start.AddMinutes(30);
            o.D.State = st;
            return o;
        }

        static List<IOverviewSource> Sources(MemStore contoso, MemStore fabrikam)
        {
            List<IOverviewSource> l = new List<IOverviewSource>();
            l.Add(new CatalogSource("Contoso", OverviewKinds.Agents, new AgentCatalog(contoso)));
            if (fabrikam != null) l.Add(new CatalogSource("Fabrikam", OverviewKinds.Agents, new AgentCatalog(fabrikam)));
            return l;
        }

        static OverviewSnapshot Snap()
        {
            OverviewSnapshot s = new OverviewSnapshot();
            s.ReadUtc = Now;
            s.Devices.Add(Dev("Contoso", "CONTOSO-LT0001", "sessions/aaaa1111.json.gz", Now.AddDays(-2), State.Succeeded, "Contoso user-driven"));
            s.Devices.Add(Dev("Contoso", "CONTOSO-LT0002", "sessions/bbbb2222.json.gz", Now.AddDays(-1), State.Failed, "Contoso user-driven"));
            s.Devices.Add(Dev("Fabrikam", "FAB-LT0001", "sessions/cccc3333.json.gz", Now.AddHours(-5), State.Succeeded, "Fabrikam self-deploying"));
            return s;
        }

        public static void Run()
        {
            Snapshot();
            History();
            Partial();
            Before();
            Days();
            Groups();
            Months();
            Csv();
            Presets();
            PageSource();
        }

        static void Snapshot()
        {
            HistoryCache.Clear();
            int reads = HistoryCache.Reads;
            RangeReport r = RangeReport.Build(Snap(), null, null, TimeRange.Week, Now, false);
            T.Eq(3, r.Rows.Count, "7 d: the snapshot rows");
            T.Eq(3, r.Now.Devices, "7 d: numbers");
            T.Eq(2, r.Now.Done, "7 d: done");
            T.Eq(1, r.Now.Failed, "7 d: failed");
            T.Check(!r.Partial && r.PartialText == null, "7 d: not partial");
            T.Check(r.Before == null, "7 d: no span before with no data");
            T.Eq(reads, HistoryCache.Reads, "7 d without history: no record read");
            RangeReport day = RangeReport.Build(Snap(), null, null, TimeRange.Day, Now, false);
            T.Eq(2, day.Rows.Count, "24 h: from 24 h back, the start included");
            OverviewFilter f = new OverviewFilter();
            f.Customer = "Contoso";
            T.Eq(2, RangeReport.Build(Snap(), null, f, TimeRange.Week, Now, false).Rows.Count, "customer filter");
            RangeReport none = RangeReport.Build(null, null, null, TimeRange.Month, Now, true);
            T.Check(none.Rows.Count == 0 && none.Now.Devices == 0, "no snapshot: empty report");
            T.Eq(Now.AddDays(-7), r.FromUtc, "from");
        }

        static MemStore ContosoStore()
        {
            MemStore c = new MemStore();
            c.Record("aaaa1111", "CONTOSO-LT0001", "Contoso user-driven", Now.AddDays(-2), ReportResult.Done, "");
            c.Record("old00001", "CONTOSO-LT0100", "Contoso user-driven", Now.AddDays(-12), ReportResult.Done, "");
            c.Record("old00002", "CONTOSO-LT0101", "Contoso kiosk", Now.AddDays(-20), ReportResult.Failed, "Contoso VPN Client");
            c.Record("old00003", "CONTOSO-LT0102", "Contoso kiosk", Now.AddDays(-25), ReportResult.Failed, "Contoso VPN Client");
            c.Record("far00004", "CONTOSO-LT0103", "Contoso user-driven", Now.AddDays(-200), ReportResult.Done, "");
            return c;
        }

        static void History()
        {
            HistoryCache.Clear();
            MemStore fab = new MemStore();
            fab.Record("fab00001", "FAB-LT0100", "Fabrikam self-deploying", Now.AddDays(-15), ReportResult.DoneWithFailures, "Fabrikam CRM");
            RangeReport r = RangeReport.Build(Snap(), Sources(ContosoStore(), fab), null, TimeRange.Month, Now, true);
            T.Eq(7, r.Rows.Count, "30 d: three listed and four from records");
            T.Eq(4, r.HistoryRows, "30 d: history rows");
            T.Eq(1, r.Rows.FindAll(delegate (BatchRow b) { return b.Device == "CONTOSO-LT0001"; }).Count, "30 d: a listed session is not counted twice");
            T.Check(r.Rows[0].StartUtc <= r.Rows[1].StartUtc, "oldest first");
            T.Eq(7, r.Now.Devices, "30 d: numbers over all rows");
            T.Eq(3, r.Now.Failed, "30 d: failed from list and records");
            T.Check(!r.Rows.Exists(delegate (BatchRow b) { return b.Device == "CONTOSO-LT0103"; }), "30 d: a record older than the range is left out");
            RangeReport year = RangeReport.Build(Snap(), Sources(ContosoStore(), fab), null, TimeRange.Year, Now, true);
            T.Check(year.Rows.Exists(delegate (BatchRow b) { return b.Device == "CONTOSO-LT0103"; }), "12 mo: the old record is in");
            RangeReport week = RangeReport.Build(Snap(), Sources(ContosoStore(), fab), null, TimeRange.Week, Now, true);
            T.Eq(3, week.Rows.Count, "7 d with history read: records add nothing inside the week");
            OverviewFilter f = new OverviewFilter();
            f.Customer = "Fabrikam";
            RangeReport one = RangeReport.Build(Snap(), Sources(ContosoStore(), fab), f, TimeRange.Month, Now, true);
            T.Eq(2, one.Rows.Count, "30 d, one customer: its listed device and its record");
            T.Eq("Fabrikam", RangeReport.CustomerOf(one.Rows[0]), "customer of a record row");
        }

        static void Partial()
        {
            HistoryCache.Clear();
            RangeReport r = RangeReport.Build(Snap(), Sources(ContosoStore(), new MemStore()), null, TimeRange.Month, Now, true);
            T.Check(r.Partial, "30 d: partial when a customer has no records");
            T.Eq(1, r.CustomersWithoutHistory.Count, "one customer without records");
            T.Eq("Fabrikam", r.CustomersWithoutHistory[0], "which one");
            T.Check(r.PartialText != null && r.PartialText.StartsWith("Older than 7 days: counted from history records, which agents 2.9.2 and newer write."), "line text");
            T.Check(r.PartialText.Contains("Fabrikam") && !r.PartialText.Contains("Contoso"), "the line names the customer without records");
            RangeReport w = RangeReport.Build(Snap(), Sources(ContosoStore(), new MemStore()), null, TimeRange.Week, Now, true);
            T.Check(!w.Partial && w.PartialText == null, "7 d is never partial");
            T.Eq(1, w.CustomersWithoutHistory.Count, "7 d still lists who has no records");
            MemStore fab = new MemStore();
            fab.Record("fab00001", "FAB-LT0100", "Fabrikam self-deploying", Now.AddDays(-15), ReportResult.Done, "");
            RangeReport ok = RangeReport.Build(Snap(), Sources(ContosoStore(), fab), null, TimeRange.Month, Now, true);
            T.Check(!ok.Partial && ok.PartialText == null && ok.CustomersWithoutHistory.Count == 0, "complete when every customer has records");
            RangeReport nohist = RangeReport.Build(Snap(), Sources(ContosoStore(), fab), null, TimeRange.Month, Now, false);
            T.Check(nohist.Partial && nohist.PartialText.Contains("not read"), "30 d without history is partial and says so");
            T.Check(nohist.Before == null, "no delta from a range that was not read");
            T.Eq("Older than 7 days: counted from history records, which agents 2.9.2 and newer write. No records from A, B and C, so older deployments of those customers are missing.",
                RangeReport.PartialLine(new string[] { "A", "B", "C" }), "line for three");
            T.Check(RangeReport.PartialLine(new string[] { "A", "B", "C", "D", "E" }).Contains("No records from A, B and 3 more,"), "line for five");
            T.Check(RangeReport.PartialLine(new string[] { "A" }).Contains("of that customer are missing"), "line for one");
            // A customer of another side: the filter keeps the customer count to the customers shown.
            OverviewFilter f = new OverviewFilter();
            f.Customer = "Contoso";
            RangeReport c = RangeReport.Build(Snap(), Sources(ContosoStore(), new MemStore()), f, TimeRange.Month, Now, true);
            T.Check(!c.Partial, "filtered to a customer that has records: not partial");
        }

        static void Before()
        {
            HistoryCache.Clear();
            MemStore c = new MemStore();
            c.Record("pre00001", "CONTOSO-LT0200", "Contoso user-driven", Now.AddDays(-9), ReportResult.Done, "");
            c.Record("pre00002", "CONTOSO-LT0201", "Contoso user-driven", Now.AddDays(-10), ReportResult.Failed, "Contoso VPN Client");
            RangeReport r = RangeReport.Build(Snap(), Sources(c, null), null, TimeRange.Week, Now, true);
            T.Check(r.Before != null, "7 d: the span before has data");
            T.Eq(2, r.Before.Devices, "7 d: before");
            T.Eq(1, r.Before.Failed, "7 d: before failed");
            T.Eq(3, r.Now.Devices, "7 d: now unchanged by the records of the span before");
            RangeReport none = RangeReport.Build(Snap(), Sources(new MemStore(), null), null, TimeRange.Week, Now, true);
            T.Check(none.Before == null, "no data in the span before: no Before");
            RangeReport miss = RangeReport.Build(Snap(), Sources(c, new MemStore()), null, TimeRange.Week, Now, true);
            T.Check(miss.Before != null, "a customer without records does not hide a delta of the last two weeks");
            RangeReport m = RangeReport.Build(Snap(), Sources(c, new MemStore()), null, TimeRange.Month, Now, true);
            T.Check(m.Before == null, "30 d with a customer without records: no delta");
            c.Record("pre00003", "CONTOSO-LT0202", "Contoso user-driven", Now.AddDays(-45), ReportResult.Done, "");
            HistoryCache.Clear();
            RangeReport m2 = RangeReport.Build(Snap(), Sources(c, null), null, TimeRange.Month, Now, true);
            T.Check(m2.Before != null && m2.Before.Devices == 1, "30 d, every customer has records: the 30 days before");
        }

        static void Days()
        {
            TimeZoneInfo tz = TimeZoneInfo.CreateCustomTimeZone("plus2", TimeSpan.FromHours(2), "plus2", "plus2");
            OverviewSnapshot s = new OverviewSnapshot();
            s.ReadUtc = Now;
            // 14 Dec 22:30 UTC is 15 Dec 00:30 locally; 12 Dec 21:59 UTC is 12 Dec 23:59.
            s.Devices.Add(Dev("Contoso", "A", "sessions/a.json.gz", new DateTime(2026, 12, 14, 22, 30, 0, DateTimeKind.Utc), State.Succeeded, "p"));
            s.Devices.Add(Dev("Contoso", "B", "sessions/b.json.gz", new DateTime(2026, 12, 12, 21, 59, 0, DateTimeKind.Utc), State.Failed, "p"));
            s.Devices.Add(Dev("Contoso", "C", "sessions/c.json.gz", new DateTime(2026, 12, 13, 8, 0, 0, DateTimeKind.Utc), State.Succeeded, "p"));
            RangeReport r = RangeReport.Build(s, null, null, TimeRange.ThreeDays, Now, false);
            List<DayCount> d = r.PerDay(tz);
            T.Eq(4, d.Count, "3 d: four local days, the first a part day");
            T.Eq(new DateTime(2026, 12, 12), d[0].Day, "first day");
            T.Eq(new DateTime(2026, 12, 15), d[3].Day, "last day");
            T.Eq(1, d[0].Failed, "21:59 UTC is still 12 Dec at +2 h");
            T.Eq(1, d[1].Done, "13 Dec");
            T.Eq(0, d[2].Done + d[2].Failed, "a day with nothing is listed");
            T.Eq(1, d[3].Done, "22:30 UTC is 15 Dec at +2 h");
            TimeZoneInfo utc = TimeZoneInfo.Utc;
            List<DayCount> u = r.PerDay(utc);
            T.Eq(1, u[3 - 1].Done, "in UTC the same run is 14 Dec");
            T.Eq(3, TimeRangeSum(r.PerDay(utc)), "every finished run is in a bar");
        }

        static int TimeRangeSum(List<DayCount> l)
        {
            int n = 0;
            foreach (DayCount d in l) n += d.Done + d.Failed;
            return n;
        }

        static void Groups()
        {
            HistoryCache.Clear();
            Session sess = new Session();
            sess.Computer = "CONTOSO-LT0002";
            Item it = new Item();
            it.Key = "vpn";
            it.Name = "Contoso VPN Client";
            it.Kind = Kinds.Win32App;
            it.PhaseKey = Phases.DeviceSetup;
            it.State = State.Failed;
            it.FirstUtc = Now.AddDays(-1);
            it.StartUtc = Now.AddDays(-1);
            it.LastUtc = Now.AddDays(-1).AddMinutes(5);
            it.EndUtc = Now.AddDays(-1).AddMinutes(5);
            sess.Items.Add(it);
            OverviewSnapshot snap = Snap();
            snap.Devices[1].S = sess;
            MemStore fab = new MemStore();
            fab.Record("fab00001", "FAB-LT0100", "Fabrikam self-deploying", Now.AddDays(-15), ReportResult.Failed, "Fabrikam CRM");
            fab.Record("fab00002", "FAB-LT0101", "Fabrikam self-deploying", Now.AddDays(-16), ReportResult.Failed, "Fabrikam CRM");
            RangeReport r = RangeReport.Build(snap, Sources(ContosoStore(), fab), null, TimeRange.Month, Now, true);
            List<RangeGroup> c = r.ByCustomer();
            T.Eq(2, c.Count, "two customers");
            T.Eq("Contoso", c[0].Name, "the customer with most devices first");
            T.Eq(5, c[0].N.Devices, "Contoso devices (two listed, three records)");
            T.Eq("Fabrikam", c[1].Name, "second");
            T.Eq(3, c[1].N.Devices, "Fabrikam devices (one listed, two records)");
            T.Eq("Fabrikam CRM", c[1].MostFailed, "most failed app from the history records");
            T.Eq("Contoso VPN Client", c[0].MostFailed, "most failed app from sessions and records");
            List<RangeGroup> p = r.ByProfile();
            T.Eq("Contoso user-driven", p[0].Name, "profile with most devices");
            T.Check(p.Exists(delegate (RangeGroup g) { return g.Name == "Contoso kiosk" && g.N.Failed == 2; }), "kiosk profile failed twice");
            List<FailedApp> apps = r.FailedApps();
            T.Eq("Contoso VPN Client", apps[0].Name, "apps that fail: the most failed first");
            T.Eq(3, apps[0].Failed, "one session and two records");
            T.Eq(2, apps[1].Failed, "Fabrikam CRM twice");
            T.Eq(1, r.SessionRows, "rows with a session");
            FleetStats st = r.Fleet();
            T.Eq(1, st.Items.Count, "fleet: items of the sessions");
            T.Eq(r.SessionRows + r.HistoryRows, st.Runs.Count, "fleet: a run for every session and record");
        }

        static void Months()
        {
            HistoryCache.Clear();
            RangeReport r = RangeReport.Build(Snap(), Sources(ContosoStore(), new MemStore()), null, TimeRange.Year, Now, true);
            List<MonthCount> m = r.PerMonth(TimeZoneInfo.Utc);
            T.Check(m.Count <= CustomerReportBatch.MaxMonths && m.Count >= 12, "12 mo: at most 13 months");
            T.Eq(new DateTime(2026, 12, 1), m[m.Count - 1].Month, "ends with this month");
            T.Eq(new DateTime(2025, 12, 1), m[0].Month, "starts a year back");
            int sum = 0;
            foreach (MonthCount c in m) sum += c.Done + c.Failed;
            T.Eq(r.Now.Done + r.Now.WithFailures + r.Now.Failed, sum, "every finished run is in a month");
            T.Eq(3, m[m.Count - 1].Done, "Dec: two listed runs and one record");
            T.Eq(2, m[m.Count - 2].Failed, "Nov: two failed records");
            T.Eq(1, RangeReport.Build(Snap(), null, null, TimeRange.Day, Now, false).PerMonth(TimeZoneInfo.Utc).Count, "24 h: one month");
        }

        static void Csv()
        {
            HistoryCache.Clear();
            RangeReport r = RangeReport.Build(Snap(), Sources(ContosoStore(), new MemStore()), null, TimeRange.Month, Now, true);
            string csv = DataExport.RangeCsv(r.Rows, Now);
            string[] lines = csv.Split(new string[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries);
            string head = DataExport.EnrollmentsCsv(new List<Session>(), new List<string>(), Now).TrimEnd();
            T.Eq(head, lines[0], "range CSV: the columns of the enrollments CSV");
            T.Eq(r.Rows.Count + 1, lines.Length, "range CSV: a line for every row");
            int cols = lines[0].Split(',').Length;
            bool same = true;
            foreach (string l in lines) if (l.Split(',').Length != cols) same = false;
            T.Check(same, "range CSV: every line has the same number of columns: " + string.Join(" / ", lines));
            T.Check(csv.Contains("old00002") && csv.Contains("Contoso VPN Client"), "range CSV: a history row has its ID and failed item");
            T.Eq(head + "\r\n", DataExport.RangeCsv(null, Now), "range CSV: no rows");
        }

        static string Src(string name)
        {
            string dir = AppDomain.CurrentDomain.BaseDirectory;
            for (int i = 0; i < 6; i++)
            {
                string p = Path.Combine(dir, "src", name);
                if (File.Exists(p)) return File.ReadAllText(p);
                dir = Path.GetFullPath(Path.Combine(dir, ".."));
            }
            return File.ReadAllText(Path.Combine("src", name));
        }

        static void Presets()
        {
            int[] stats = { 24, 168, 720, 2160, 8760 };
            T.Eq(1, TimeRange.Cover(TimeRange.ThreeDays.Hours, stats), "Statistics: 3 d shows 7 d");
            T.Eq(4, TimeRange.Cover(TimeRange.Year.Hours, stats), "Statistics: 12 mo");
            int[] days = { 24, 168, 720, 2160, 8760 };
            T.Eq(1, TimeRange.Cover(TimeRange.ThreeDays.Hours, days), "customer report: 3 d shows 7 days");
            T.Eq(0, TimeRange.Cover(TimeRange.Day.Hours, days), "customer report: 24 h shows Today");
            T.Eq(3, TimeRange.Cover(TimeRange.Quarter.Hours, days), "customer report: 90 d");
            string st = Src("Ui.Stats.cs"), cr = Src("Ui.CustomerReport.cs");
            T.Check(st.Contains("public int PresetHours = -1;") && st.Contains("TimeRange.Cover(PresetHours, SinceHours)"), "StatsDialog.PresetHours maps by Cover");
            T.Check(st.Contains("since.Selected = 1;"), "StatsDialog keeps its default of 7 d");
            T.Check(cr.Contains("PresetDays") && cr.Contains("TimeRange.Cover(value * 24, PeriodHours)"), "CustomerReportDialog.PresetDays maps by Cover");
            T.Check(cr.Contains("period.Selected = 1;"), "CustomerReportDialog keeps its default of 7 days");
            T.Check(cr.Contains("new CustomerReportDialog(theme, true, customer, CustomerReportUi.PreparedBy(), edge))"), "the classic Overview report still opens the dialog as before");
        }

        static void PageSource()
        {
            string p = Src("Ui.V3Reports.cs");
            T.Check(!p.Contains("Send every month"), "Reports: no 'Send every month' button in 3.0");
            T.Check(!p.Contains("Stores.Open") && !p.Contains("CustomerUi.Book.Current ="), "Reports page reads no storage itself and never changes the current customer");
            T.Check(p.Contains("Deactivate") && p.Contains("Partial"), "Reports page stops its work and shows partial data");
            T.Check(p.Contains("UsesTimeRange") && p.Contains("UsesCustomerFilter") && p.Contains("UsesSnapshot"), "Reports page uses range, customer and snapshot");
        }
    }
}
