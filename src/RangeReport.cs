namespace TrackVice
{
    using System;
    using System.Collections.Generic;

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

    // The rows and numbers of a time range. Phase 0: the snapshot only, no history records.
    public sealed class RangeReport
    {
        public TimeRange Range;
        public DateTime FromUtc, ToUtc, ReadUtc;
        public List<BatchRow> Rows = new List<BatchRow>();
        public CustomerReportBatch.Numbers Now, Before;
        public bool Partial;
        public string PartialText;
        public List<string> CustomersWithoutHistory = new List<string>();

        public static RangeReport Build(OverviewSnapshot snap, IList<IOverviewSource> sources, OverviewFilter f,
                                        TimeRange r, DateTime nowUtc, bool withHistory)
        {
            RangeReport rep = new RangeReport();
            rep.Range = r ?? TimeRange.Default;
            rep.FromUtc = rep.Range.FromUtc(nowUtc);
            rep.ToUtc = nowUtc;
            rep.ReadUtc = snap != null ? snap.ReadUtc : nowUtc;
            rep.Rows = CustomerReportBatch.Rows(snap, f, rep.FromUtc, nowUtc, nowUtc);
            rep.Now = CustomerReportBatch.Count(rep.Rows);
            return rep;
        }

        public List<RangeGroup> ByCustomer()
        {
            return Group(delegate (BatchRow r) { return r.Dev != null ? r.Dev.Customer : null; });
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
                g.MostFailed = "";
                res.Add(g);
            }
            res.Sort(delegate (RangeGroup a, RangeGroup b)
            {
                int c = b.N.Devices.CompareTo(a.N.Devices);
                return c != 0 ? c : string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            });
            return res;
        }

        // Finished runs per local day, oldest first.
        public List<DayCount> PerDay(TimeZoneInfo tz)
        {
            if (tz == null) tz = TimeZoneInfo.Local;
            SortedDictionary<DateTime, DayCount> map = new SortedDictionary<DateTime, DayCount>();
            foreach (BatchRow r in Rows)
            {
                if (!r.Finished || !r.StartUtc.HasValue) continue;
                DateTime day = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(r.StartUtc.Value, DateTimeKind.Utc), tz).Date;
                DayCount d;
                if (!map.TryGetValue(day, out d)) { d = new DayCount(); d.Day = day; map[day] = d; }
                if (r.Result == ReportResult.Failed) d.Failed++; else d.Done++;
            }
            return new List<DayCount>(map.Values);
        }
    }
}
