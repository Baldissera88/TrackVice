namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;

    // One key figure of the new Overview: label, value and the small line that compares it. Level: 0 quiet, 1 good,
    // 2 warning, 3 bad (the same as KpiCell).
    public sealed class RangeKpi
    {
        public string Label, Value, Delta;
        public int Level;
        public bool Link;
        // A share from 0 to 100 for a ring beside the number, or null.
        public double? Ring;
    }

    // One bar of "By customer": done and failed as two shares that add up to 100 (both 0 when nothing finished).
    public sealed class CustomerBar
    {
        public string Name, Text;
        public int Done, Failed, OkPercent, BadPercent;
    }

    // One card of "Now": a device deploying, as text.
    public sealed class NowCardData
    {
        public string Name, Who, Step, Left, PercentText;
        public double Percent;
        public bool Failed, Slow;
        public OverviewDevice Dev;
    }

    // The numbers and words of the new Overview that follow the shared time range. No controls: the page only draws them.
    public static class OverviewRange
    {
        public const string Unnamed = "Unnamed";

        // "Monday 14 December \u00b7 Intune and SCCM \u00b7 every card follows Last 7 days". A customer filter goes after the date.
        public static string Head(DateTime nowLocal, string customer, string side, TimeRange r, CultureInfo culture)
        {
            if (culture == null) culture = CultureInfo.CurrentCulture;
            if (r == null) r = TimeRange.Default;
            List<string> parts = new List<string>();
            parts.Add(nowLocal.ToString("dddd d MMMM", culture));
            if (!string.IsNullOrEmpty(customer)) parts.Add(customer);
            parts.Add(side == DeviceSides.Intune ? "Intune" : side == DeviceSides.Sccm ? "SCCM" : "Intune and SCCM");
            parts.Add("every card follows " + r.Label);
            return string.Join(" \u00b7 ", parts.ToArray());
        }

        // The headline: "6 deploying" and, after it, "3 need attention". Level of the second part: 0 none, 1 warning, 2 error.
        public static void Title(bool hasSources, int deploying, int attention, int attentionLevel, out string first, out string second, out int level)
        {
            level = 0;
            if (!hasSources) { first = "Overview"; second = ""; return; }
            first = deploying == 0 ? "Nothing deploying" : deploying.ToString(CultureInfo.InvariantCulture) + " deploying";
            if (attention == 0) { second = "nothing needs you"; return; }
            second = attention.ToString(CultureInfo.InvariantCulture) + (attention == 1 ? " needs attention" : " need attention");
            level = attentionLevel >= 2 ? 2 : 1;
        }

        // How many things need attention, and their highest level: the tiles of level 1 (warning) and up. The Overview
        // headline and the top bar summary both count with this, so they always say the same number.
        public static int AttentionCount(OverviewData d, out int level)
        {
            level = 0;
            int n = 0;
            if (d == null || d.Attention == null) return 0;
            foreach (AttentionTile t in d.Attention) if (t.Level >= 1) { n++; level = Math.Max(level, t.Level); }
            return n;
        }

        // What the earlier span is called in a comparison: "the 7 days before".
        public static string Before(TimeRange r)
        {
            if (r == null) r = TimeRange.Default;
            if (r.Id == TimeRange.Today.Id) return "the period before";
            if (r.Id == TimeRange.Day.Id) return "the 24 hours before";
            if (r.Id == TimeRange.ThreeDays.Id) return "the 3 days before";
            if (r.Id == TimeRange.Week.Id) return "the 7 days before";
            if (r.Id == TimeRange.Month.Id) return "the 30 days before";
            if (r.Id == TimeRange.Quarter.Id) return "the 90 days before";
            return "the 12 months before";
        }

        // Done, done with failures and failed: what ended in the range.
        public static int Finished(CustomerReportBatch.Numbers n)
        {
            return n == null ? 0 : n.Done + n.WithFailures + n.Failed;
        }

        // The devices behind the finished runs: one device that deployed twice counts once.
        public static int FinishedDevices(RangeReport rep)
        {
            if (rep == null) return 0;
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (BatchRow r in rep.Rows)
            {
                if (!r.Finished) continue;
                string cust = r.Dev != null ? r.Dev.Customer : "";
                seen.Add((cust ?? "") + "|" + (r.Device ?? ""));
            }
            return seen.Count;
        }

        public static string Count(int n)
        {
            return n.ToString(CultureInfo.InvariantCulture);
        }

        // "\u22126 pts against the 7 days before". Empty when either span has no success rate. level: see RangeKpi.
        public static string RateDelta(CustomerReportBatch.Numbers now, CustomerReportBatch.Numbers before, TimeRange r, out int level)
        {
            level = 0;
            if (now == null || before == null || now.Rate < 0 || before.Rate < 0) return "";
            int diff = (int)Math.Round(now.Rate) - (int)Math.Round(before.Rate);
            if (diff == 0) return "Same as " + Before(r);
            level = diff >= 3 ? 1 : diff <= -10 ? 3 : diff <= -3 ? 2 : 0;
            return (diff > 0 ? "+" : "\u2212") + Math.Abs(diff) + " pts against " + Before(r);
        }

        // The same for the card, which says the runs too: "+22 pts vs before".
        static string ShortDelta(CustomerReportBatch.Numbers now, CustomerReportBatch.Numbers before)
        {
            int diff = (int)Math.Round(now.Rate) - (int)Math.Round(before.Rate);
            return diff == 0 ? "same as before" : (diff > 0 ? "+" : "\u2212") + Math.Abs(diff) + " pts vs before";
        }

        // "4 min faster" or "4 min slower". Empty when either span has no median time.
        public static string TimeDelta(CustomerReportBatch.Numbers now, CustomerReportBatch.Numbers before, TimeRange r, out int level)
        {
            level = 0;
            if (now == null || before == null || now.Median <= 0 || before.Median <= 0) return "";
            double diff = now.Median - before.Median;
            if (Math.Abs(diff) < 30) return "Same as " + Before(r);
            string span = OverviewModel.Time(Math.Abs(diff));
            if (diff < 0) { level = 1; return span + " faster"; }
            level = now.Median / before.Median >= 1.2 ? 2 : 0;
            return span + " slower";
        }

        // The four cards. Deploying now is current and not range-bound; the other three follow the range.
        public static List<RangeKpi> Kpis(OverviewData d, RangeReport rep, TimeRange r)
        {
            List<RangeKpi> l = new List<RangeKpi>();
            if (d == null || !d.HasSources) return l;
            if (r == null) r = TimeRange.Default;
            int failedNow = 0, slowNow = 0;
            foreach (NowRow n in d.Now) { if (n.Failed) failedNow++; else if (n.Slow) slowNow++; }
            RangeKpi k0 = new RangeKpi();
            k0.Label = "Deploying now";
            k0.Value = Count(d.Now.Count);
            k0.Link = d.Now.Count > 0;
            if (d.Now.Count == 0) k0.Delta = "Nothing running";
            else if (failedNow > 0) { k0.Delta = failedNow + " failed"; k0.Level = 3; }
            else if (slowNow > 0) { k0.Delta = slowNow + " slower than usual"; k0.Level = 2; }
            else { k0.Delta = "All on track"; k0.Level = 1; }
            l.Add(k0);

            CustomerReportBatch.Numbers now = rep != null ? rep.Now : null;
            CustomerReportBatch.Numbers before = rep != null ? rep.Before : null;
            int done = Finished(now);
            RangeKpi k1 = new RangeKpi();
            k1.Label = "Finished";
            k1.Value = Count(done);
            k1.Link = done > 0;
            int devices = FinishedDevices(rep);
            k1.Delta = done == 0 ? "Nothing finished" : "on " + devices + (devices == 1 ? " device" : " devices");
            l.Add(k1);

            RangeKpi k2 = new RangeKpi();
            k2.Label = "Success rate";
            k2.Value = now != null && now.Rate >= 0 ? OverviewModel.Rate(now.Rate) : "-";
            if (now != null && now.Rate >= 0) k2.Ring = now.Rate;
            k2.Link = now != null && now.Failed + now.WithFailures > 0;
            int lv;
            string rd = RateDelta(now, before, r, out lv);
            k2.Delta = done == 0 ? "Nothing finished" : now.RunsText + (rd.Length > 0 ? " \u00b7 " + ShortDelta(now, before) : "");
            k2.Level = lv;
            l.Add(k2);

            RangeKpi k3 = new RangeKpi();
            k3.Label = "Median time";
            k3.Value = now != null ? OverviewModel.Time(now.Median) : "-";
            string td = TimeDelta(now, before, r, out lv);
            k3.Delta = td.Length > 0 ? td : done == 0 ? "Nothing finished" : "";
            k3.Level = lv;
            l.Add(k3);
            return l;
        }

        // The last line of a device deploying now, the same in both layouts: "~25 min left", "Failed at 82 %", and without a
        // known total "Step 2, 17 min so far, total not known".
        public static string LeftText(NowRow n)
        {
            if (n.Percent.HasValue)
            {
                if (n.Failed) return "Failed at " + Math.Round(Math.Max(0, Math.Min(100, n.Percent.Value))).ToString("0", CultureInfo.InvariantCulture) + " %";
                return string.IsNullOrEmpty(n.Left) ? "Running" : n.Left;
            }
            List<string> l = new List<string>();
            if (!string.IsNullOrEmpty(n.Step)) l.Add(n.Failed ? "Failed at " + n.Step.ToLowerInvariant() : n.Step);
            else l.Add(n.Failed ? "Failed" : "Running");
            if (!string.IsNullOrEmpty(n.SoFar)) l.Add(n.SoFar);
            if (!n.Failed && !string.IsNullOrEmpty(n.Step)) l.Add(DevicePercent.NoTotalShort);
            return string.Join(", ", l.ToArray());
        }

        // The cards of Now: the first max devices deploying.
        public static List<NowCardData> Cards(OverviewData d, int max)
        {
            List<NowCardData> l = new List<NowCardData>();
            if (d == null) return l;
            for (int k = 0; k < d.Now.Count && l.Count < max; k++)
            {
                NowRow n = d.Now[k];
                NowCardData c = new NowCardData();
                c.Dev = n.Dev;
                c.Name = n.Dev.D.Device;
                List<string> who = new List<string>();
                if (!string.IsNullOrEmpty(n.Dev.Customer)) who.Add(n.Dev.Customer);
                string person = Who.Short(n.Dev.S) ?? n.Dev.D.EnrollUser;
                if (!string.IsNullOrEmpty(person)) who.Add(person);
                if (n.AsOfUtc.HasValue) who.Add(OverviewModel.AsReadText(n.AsOfUtc));
                c.Who = string.Join(" \u00b7 ", who.ToArray());
                List<string> step = new List<string>();
                if (!string.IsNullOrEmpty(n.Phase)) step.Add(n.Phase);
                if (!string.IsNullOrEmpty(n.WaitsFor)) step.Add(n.WaitsFor);
                c.Step = string.Join(" \u00b7 ", step.ToArray());
                c.Failed = n.Failed;
                c.Slow = n.Slow;
                c.Percent = n.Percent.HasValue ? Math.Max(0, Math.Min(100, n.Percent.Value)) : 0;
                c.PercentText = n.Percent.HasValue ? Math.Round(c.Percent).ToString("0", CultureInfo.InvariantCulture) + "%" : "\u2013";
                c.Left = LeftText(n);
                l.Add(c);
            }
            return l;
        }

        // The bars of By customer, the busiest first. more: how many customers did not fit in max.
        public static List<CustomerBar> ByCustomer(RangeReport rep, int max, out int more)
        {
            more = 0;
            List<CustomerBar> l = new List<CustomerBar>();
            if (rep == null) return l;
            List<RangeGroup> groups = rep.ByCustomer();
            groups.Sort(delegate (RangeGroup a, RangeGroup b)
            {
                int fa = Finished(a.N), fb = Finished(b.N);
                if (fa != fb) return fb.CompareTo(fa);
                int c = b.N.Devices.CompareTo(a.N.Devices);
                return c != 0 ? c : string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            });
            foreach (RangeGroup g in groups)
            {
                if (l.Count >= max) { more++; continue; }
                CustomerBar b = new CustomerBar();
                b.Name = string.IsNullOrEmpty(g.Name) ? Unnamed : g.Name;
                // The same split as the success rate, so the bar and the rate say one thing.
                b.Done = g.N.Success;
                b.Failed = g.N.Ended - g.N.Success;
                int total = b.Done + b.Failed;
                List<string> text = new List<string>();
                if (b.Done > 0) text.Add(b.Done + " done");
                if (b.Failed > g.N.Failed) text.Add((b.Failed - g.N.Failed) + " with failures");
                if (g.N.Failed > 0) text.Add(g.N.Failed + " failed");
                // Not all of them run: a run that stopped uploading or was left for a day has not ended either.
                if (g.N.Unfinished > 0) text.Add(g.N.Unfinished + " not ended");
                if (text.Count == 0) text.Add("nothing yet");
                b.Text = string.Join(" \u00b7 ", text.ToArray());
                if (total > 0)
                {
                    b.OkPercent = (int)Math.Round(b.Done * 100.0 / total);
                    b.BadPercent = 100 - b.OkPercent;
                }
                l.Add(b);
            }
            return l;
        }

        // The one line about numbers that are not complete (from older than 7 days), or empty.
        public static string PartialLine(RangeReport rep)
        {
            if (rep == null || !rep.Partial) return "";
            return string.IsNullOrEmpty(rep.PartialText) ? "These numbers are not complete: some data is older than the agents write history." : rep.PartialText;
        }
    }
}
