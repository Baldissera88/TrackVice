namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Text;

    public sealed class RangeGroup
    {
        public string Name;
        public CustomerReportBatch.Numbers N;
        public string MostFailed;
    }

    public sealed class DayCount
    {
        public DateTime Day;
        public int Done, Failed;
    }

    public sealed class MonthCount
    {
        // The first day of the month, local time.
        public DateTime Month;
        public int Done, Failed;
    }

    // An app, script or step that failed in the range: on how many devices, and how many of the devices that were read.
    public sealed class FailedApp
    {
        public string Name, Kind;
        public int Failed;
        // Devices whose session was read and that had the item. 0 for a name that only the history records give.
        public int Of;
        public string FailedOn;
    }

    // The rows and numbers of a time range: the snapshot's runs, and for a range beyond the snapshot the history records
    // (agents 2.9.2 and newer write them). Never says a number is complete when a customer gave no records.
    public sealed class RangeReport
    {
        public TimeRange Range;
        public DateTime FromUtc, ToUtc, ReadUtc;
        public List<BatchRow> Rows = new List<BatchRow>();
        public CustomerReportBatch.Numbers Now, Before;
        public bool Partial;
        public string PartialText;
        public List<string> CustomersWithoutHistory = new List<string>();
        // Rows that came from history records, and rows that have their session (the items are counted over those).
        public int HistoryRows, SessionRows;

        // Runs off the UI thread. History records are read when the range is beyond the snapshot, and for the span before
        // it (the delta); the records are cached by HistoryCache for 10 minutes.
        public static RangeReport Build(OverviewSnapshot snap, IList<IOverviewSource> sources, OverviewFilter f,
                                        TimeRange r, DateTime nowUtc, bool withHistory)
        {
            RangeReport rep = new RangeReport();
            rep.Range = r ?? TimeRange.Default;
            rep.FromUtc = rep.Range.FromUtc(nowUtc);
            rep.ToUtc = nowUtc;
            rep.ReadUtc = snap != null ? snap.ReadUtc : nowUtc;
            rep.Rows = CustomerReportBatch.Rows(snap, f, rep.FromUtc, nowUtc, nowUtc);
            DateTime prevFrom = rep.Range.PreviousFromUtc(nowUtc);
            List<BatchRow> before = CustomerReportBatch.Rows(snap, f, prevFrom, rep.FromUtc, nowUtc);

            bool beyond = !rep.Range.InSnapshot;
            if (withHistory && snap != null && sources != null)
            {
                List<DeploymentRecord> records = Records(sources, f, rep.CustomersWithoutHistory);
                if (beyond) rep.HistoryRows = CustomerReportBatch.AddHistory(rep.Rows, records, rep.FromUtc, nowUtc);
                CustomerReportBatch.AddHistory(before, records, prevFrom, rep.FromUtc);
            }
            rep.Now = CustomerReportBatch.Count(rep.Rows);
            foreach (BatchRow row in rep.Rows) if (row.S != null && row.S.Items.Count > 0) rep.SessionRows++;

            // Past the week the numbers are only as complete as the records are.
            if (beyond && snap != null)
            {
                if (!withHistory || sources == null)
                {
                    rep.Partial = true;
                    rep.PartialText = "Older than 7 days: history records were not read, so only the deployments that are still listed are counted.";
                }
                else if (rep.CustomersWithoutHistory.Count > 0)
                {
                    rep.Partial = true;
                    rep.PartialText = PartialLine(rep.CustomersWithoutHistory);
                }
            }

            // A delta needs a span with data that is as complete as this one. With customers without records, a span
            // that starts more than two weeks back is not.
            bool beforeOk = before.Count > 0;
            if (beforeOk && (!withHistory || sources == null) && beyond) beforeOk = false;
            if (beforeOk && rep.CustomersWithoutHistory.Count > 0 && nowUtc - prevFrom > OverviewLoader.Window + OverviewLoader.Window) beforeOk = false;
            rep.Before = beforeOk ? CustomerReportBatch.Count(before) : null;
            return rep;
        }

        // The history records of the agent sources the filter shows, and the customers that gave none at all.
        static List<DeploymentRecord> Records(IList<IOverviewSource> sources, OverviewFilter f, List<string> without)
        {
            List<DeploymentRecord> all = new List<DeploymentRecord>();
            Dictionary<string, int> perCustomer = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            List<string> order = new List<string>();
            foreach (IOverviewSource src in sources)
            {
                if (src == null || src.Kind != OverviewKinds.Agents) continue;
                if (f != null && !string.IsNullOrEmpty(f.Customer) && !string.Equals(f.Customer, src.Customer, StringComparison.OrdinalIgnoreCase)) continue;
                string name = src.Customer ?? "";
                if (!perCustomer.ContainsKey(name)) { perCustomer[name] = 0; order.Add(name); }
                AgentCatalog c;
                try { c = src.Catalog as AgentCatalog; }
                catch (Exception) { continue; }
                if (c == null) continue;
                List<DeploymentRecord> l;
                try { l = c.History(DateTime.MinValue, src.Customer); }
                catch (Exception) { continue; }
                perCustomer[name] += l.Count;
                all.AddRange(DeploymentRecords.OfSide(l, f == null ? DeviceSides.Both : f.Side));
            }
            foreach (string n in order) if (perCustomer[n] == 0) without.Add(n);
            return all;
        }

        // "Older than 7 days: counted from history records, which agents 2.9.2 and newer write. No records from Contoso
        // and Fabrikam, so older deployments of theirs are missing."
        public static string PartialLine(IList<string> customers)
        {
            StringBuilder b = new StringBuilder("Older than 7 days: counted from history records, which agents 2.9.2 and newer write. ");
            int n = customers.Count;
            List<string> names = new List<string>();
            foreach (string c in customers) names.Add(string.IsNullOrEmpty(c) ? "a customer with no name" : c);
            b.Append("No records from ");
            if (n <= 3) b.Append(Join(names, n));
            else b.Append(names[0]).Append(", ").Append(names[1]).Append(" and ").Append(n - 2).Append(" more");
            b.Append(n == 1 ? ", so older deployments of that customer are missing." : ", so older deployments of those customers are missing.");
            return b.ToString();
        }

        static string Join(List<string> names, int count)
        {
            StringBuilder b = new StringBuilder();
            for (int i = 0; i < count && i < names.Count; i++)
            {
                if (i > 0) b.Append(i == count - 1 ? " and " : ", ");
                b.Append(names[i]);
            }
            return b.ToString();
        }

        // The customer of a row: its device's, or the history record's.
        public static string CustomerOf(BatchRow r)
        {
            if (r.Dev != null && !string.IsNullOrEmpty(r.Dev.Customer)) return r.Dev.Customer;
            return r.Customer ?? "";
        }

        public List<RangeGroup> ByCustomer()
        {
            return Group(CustomerOf);
        }

        public List<RangeGroup> ByProfile()
        {
            return Group(delegate (BatchRow r) { return r.Profile; });
        }

        List<RangeGroup> Group(Func<BatchRow, string> key)
        {
            Dictionary<string, List<BatchRow>> map = new Dictionary<string, List<BatchRow>>(StringComparer.OrdinalIgnoreCase);
            List<string> order = new List<string>();
            foreach (BatchRow r in Rows)
            {
                string k = key(r) ?? "";
                List<BatchRow> l;
                if (!map.TryGetValue(k, out l)) { l = new List<BatchRow>(); map[k] = l; order.Add(k); }
                l.Add(r);
            }
            List<RangeGroup> res = new List<RangeGroup>();
            foreach (string k in order)
            {
                RangeGroup g = new RangeGroup();
                g.Name = k;
                g.N = CustomerReportBatch.Count(map[k]);
                List<FailedApp> apps = FailedOf(map[k], ToUtc);
                g.MostFailed = apps.Count > 0 ? apps[0].Name : "";
                res.Add(g);
            }
            res.Sort(delegate (RangeGroup a, RangeGroup b)
            {
                int c = b.N.Devices.CompareTo(a.N.Devices);
                return c != 0 ? c : string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            });
            return res;
        }

        // The items that failed in the range, most devices first: from the sessions that were read (FleetStats, as
        // Statistics counts) and from the failed item of each history record.
        public List<FailedApp> FailedApps()
        {
            return FailedOf(Rows, ToUtc);
        }

        static List<FailedApp> FailedOf(List<BatchRow> rows, DateTime nowUtc)
        {
            Dictionary<string, FailedApp> map = new Dictionary<string, FailedApp>(StringComparer.OrdinalIgnoreCase);
            List<Session> sessions = new List<Session>();
            foreach (BatchRow r in rows) if (r.S != null && r.S.Items.Count > 0) sessions.Add(r.S);
            if (sessions.Count > 0)
            {
                FleetStats st = FleetStats.Build(sessions, nowUtc);
                foreach (FleetItem it in st.Items)
                {
                    if (it.Failed <= 0 || string.IsNullOrEmpty(it.Name)) continue;
                    FailedApp a = new FailedApp();
                    a.Name = it.Name;
                    a.Kind = it.Kind;
                    a.Failed = it.Failed;
                    a.Of = it.Devices;
                    a.FailedOn = it.FailedOn;
                    map[a.Name] = a;
                }
            }
            foreach (BatchRow r in rows)
            {
                if (!r.FromHistory || string.IsNullOrEmpty(r.FailedItem)) continue;
                if (r.Result != ReportResult.Failed && r.Result != ReportResult.DoneWithFailures) continue;
                FailedApp a;
                if (!map.TryGetValue(r.FailedItem, out a))
                {
                    a = new FailedApp();
                    a.Name = r.FailedItem;
                    a.Kind = "";
                    a.FailedOn = r.Device;
                    map[a.Name] = a;
                }
                a.Failed++;
            }
            List<FailedApp> l = new List<FailedApp>(map.Values);
            l.Sort(delegate (FailedApp x, FailedApp y)
            {
                int c = y.Failed.CompareTo(x.Failed);
                return c != 0 ? c : string.Compare(x.Name, y.Name, StringComparison.OrdinalIgnoreCase);
            });
            return l;
        }

        // Statistics over the range, as the Statistics dialog works them out: the sessions that were read, plus the runs
        // of the history records. The items table is the sessions' own.
        public FleetStats Fleet()
        {
            List<Session> sessions = new List<Session>();
            List<DeploymentRecord> records = new List<DeploymentRecord>();
            foreach (BatchRow r in Rows)
            {
                if (r.S != null && r.S.Items.Count > 0) sessions.Add(r.S);
                else if (r.FromHistory) records.Add(RecordOf(r));
            }
            FleetStats st = FleetStats.Build(sessions, ToUtc);
            st.AddHistory(records);
            return st;
        }

        static DeploymentRecord RecordOf(BatchRow r)
        {
            DeploymentRecord d = new DeploymentRecord();
            d.Id = r.RecordKey != null ? r.RecordKey.Split('|')[0] : "";
            d.Device = r.Device ?? "";
            d.Customer = r.Customer ?? "";
            d.Kind = r.Kind ?? "";
            d.Profile = r.Profile ?? "";
            d.Result = r.Result;
            d.StartUtc = r.StartUtc;
            d.EndUtc = r.EndUtc;
            d.Seconds = r.Seconds;
            d.Items = r.Items;
            d.Failed = r.FailedItems;
            d.FailedItem = r.FailedItem ?? "";
            d.ErrorCode = r.ErrorCode ?? "";
            return d;
        }

        static DateTime LocalDay(DateTime utc, TimeZoneInfo tz)
        {
            return TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), tz).Date;
        }

        // Finished runs per local day, oldest first, every day from the day of the start to the day of the end of the
        // range (the first may be a part day), also those with none.
        public List<DayCount> PerDay(TimeZoneInfo tz)
        {
            if (tz == null) tz = TimeZoneInfo.Local;
            DateTime first = LocalDay(FromUtc, tz), last = LocalDay(ToUtc, tz);
            SortedDictionary<DateTime, DayCount> map = new SortedDictionary<DateTime, DayCount>();
            for (DateTime d = first; d <= last; d = d.AddDays(1))
            {
                DayCount c = new DayCount();
                c.Day = d;
                map[d] = c;
            }
            foreach (BatchRow r in Rows)
            {
                if (!r.Finished || !r.StartUtc.HasValue) continue;
                DateTime day = LocalDay(r.StartUtc.Value, tz);
                DayCount d;
                if (!map.TryGetValue(day, out d)) { d = new DayCount(); d.Day = day; map[day] = d; }
                if (r.Result == ReportResult.Failed) d.Failed++; else d.Done++;
            }
            return new List<DayCount>(map.Values);
        }

        // Finished runs per local month, oldest first, at most CustomerReportBatch.MaxMonths, ending with the month of
        // the end of the range.
        public List<MonthCount> PerMonth(TimeZoneInfo tz)
        {
            if (tz == null) tz = TimeZoneInfo.Local;
            DateTime last = LocalDay(ToUtc, tz);
            DateTime lastMonth = new DateTime(last.Year, last.Month, 1);
            DateTime first = LocalDay(FromUtc, tz);
            DateTime firstMonth = new DateTime(first.Year, first.Month, 1);
            int bars = (lastMonth.Year - firstMonth.Year) * 12 + lastMonth.Month - firstMonth.Month + 1;
            if (bars > CustomerReportBatch.MaxMonths) { bars = CustomerReportBatch.MaxMonths; firstMonth = lastMonth.AddMonths(-(bars - 1)); }
            if (bars < 1) bars = 1;
            List<MonthCount> l = new List<MonthCount>();
            for (int i = 0; i < bars; i++)
            {
                MonthCount m = new MonthCount();
                m.Month = firstMonth.AddMonths(i);
                l.Add(m);
            }
            foreach (BatchRow r in Rows)
            {
                if (!r.Finished || !r.StartUtc.HasValue) continue;
                int k = CustomerReportBatch.Bucket(LocalDay(r.StartUtc.Value, tz), firstMonth, lastMonth, true, bars);
                if (k < 0) continue;
                if (r.Result == ReportResult.Failed) l[k].Failed++; else l[k].Done++;
            }
            return l;
        }

        public static string DayLabel(DateTime d)
        {
            return d.ToString("d MMM", CultureInfo.InvariantCulture);
        }
    }
}
