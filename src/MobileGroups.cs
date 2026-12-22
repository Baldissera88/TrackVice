namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;

    // One phone with its verdict.
    public sealed class MobileEntry
    {
        public MobileDevice Device;
        public MobileVerdict Verdict;
    }

    // One group of the Mobile list.
    public sealed class MobileGroupInfo
    {
        public MobileGroup Group;
        public string Name, Line;
        public readonly List<MobileEntry> Entries = new List<MobileEntry>();

        public int Count
        {
            get { return Entries.Count; }
        }
    }

    // The numbers on the chips.
    public sealed class MobileCounts
    {
        public int Attention, Waiting, Quiet, Healthy, Total, Android, IOS, IPadOS;

        public int Of(MobileGroup g)
        {
            switch (g)
            {
                case MobileGroup.Attention: return Attention;
                case MobileGroup.Waiting: return Waiting;
                case MobileGroup.Quiet: return Quiet;
                default: return Healthy;
            }
        }

        // iPhones and iPads together, as the page shows "Android 88 . iOS 54".
        public int Apple
        {
            get { return IOS + IPadOS; }
        }

        public string Platforms
        {
            get { return "Android " + Android + " \u00b7 iOS " + Apple; }
        }
    }

    // The groups of the Mobile list, in the order shown: Needs attention, Waiting, Not checked in, Healthy. Inside Needs
    // attention and Not checked in the phone seen last comes first, inside Waiting the oldest wait; Healthy is by name.
    public static class MobileGroups
    {
        public static string NameOf(MobileGroup g)
        {
            switch (g)
            {
                case MobileGroup.Attention: return "Needs attention";
                case MobileGroup.Waiting: return "Waiting";
                case MobileGroup.Quiet: return "Not checked in";
                default: return "Healthy";
            }
        }

        // details: opened phones by device Id (null or missing = list data only).
        public static List<MobileGroupInfo> Build(List<MobileDevice> devices, Dictionary<string, MobileDetail> details, DateTime nowUtc)
        {
            MobileGroupInfo[] all = new MobileGroupInfo[4];
            for (int i = 0; i < 4; i++)
            {
                all[i] = new MobileGroupInfo();
                all[i].Group = (MobileGroup)i;
                all[i].Name = NameOf((MobileGroup)i);
            }
            if (devices != null)
            {
                foreach (MobileDevice d in devices)
                {
                    if (d == null) continue;
                    MobileDetail det = null;
                    if (details != null && d.Id != null) details.TryGetValue(d.Id, out det);
                    MobileEntry e = new MobileEntry();
                    e.Device = d;
                    e.Verdict = MobileJudge.Judge(d, det, nowUtc);
                    all[(int)e.Verdict.Group].Entries.Add(e);
                }
            }
            List<MobileGroupInfo> l = new List<MobileGroupInfo>();
            foreach (MobileGroupInfo g in all)
            {
                g.Entries.Sort(Compare);
                g.Line = LineOf(g, nowUtc);
                if (g.Count > 0) l.Add(g);
            }
            return l;
        }

        // Needs attention and Not checked in: the phone seen last comes first (it is the one somebody can fix). Waiting: the
        // oldest wait first. A phone without a time comes last; then by name.
        static int Compare(MobileEntry a, MobileEntry b)
        {
            MobileGroup g = a.Verdict.Group;
            if (g == MobileGroup.Attention || g == MobileGroup.Quiet)
            {
                int c = Seen(b.Device).CompareTo(Seen(a.Device));
                if (c != 0) return c;
            }
            else if (g == MobileGroup.Waiting)
            {
                bool ha = a.Verdict.SinceUtc.HasValue, hb = b.Verdict.SinceUtc.HasValue;
                if (ha && hb)
                {
                    int c = a.Verdict.SinceUtc.Value.CompareTo(b.Verdict.SinceUtc.Value);
                    if (c != 0) return c;
                }
                else if (ha != hb) return ha ? -1 : 1;
            }
            return string.Compare(a.Device.Name ?? "", b.Device.Name ?? "", StringComparison.OrdinalIgnoreCase);
        }

        // When the phone last checked in, or the earliest time when Intune does not say.
        public static DateTime Seen(MobileDevice d)
        {
            return d != null && d.LastSyncUtc.HasValue ? d.LastSyncUtc.Value : DateTime.MinValue;
        }

        // ", 226 not compliant in Intune": how many of the phones in Not checked in Intune also lists as not compliant.
        public static string SilentTail(int notCompliant)
        {
            return notCompliant > 0 ? ", " + notCompliant.ToString("N0", CultureInfo.InvariantCulture) + " not compliant in Intune" : "";
        }

        static string LineOf(MobileGroupInfo g, DateTime nowUtc)
        {
            if (g.Count == 0) return "";
            if (g.Group == MobileGroup.Healthy)
            {
                List<MobileVerdict> l = new List<MobileVerdict>();
                foreach (MobileEntry e in g.Entries) l.Add(e.Verdict);
                return HealthyLine(l);
            }
            if (g.Group == MobileGroup.Quiet)
            {
                int lo = int.MaxValue, hi = -1;
                foreach (MobileEntry e in g.Entries)
                {
                    int d = MobileAge.Days(e.Device.LastSyncUtc, nowUtc);
                    if (d < 0) continue;
                    if (d < lo) lo = d;
                    if (d > hi) hi = d;
                }
                int nc = 0;
                foreach (MobileEntry e in g.Entries) if (e.Verdict.SilentNotCompliant) nc++;
                if (hi < 0) return "no check-in time known";
                return (lo == hi ? "last check-in " + lo + " days ago" : "last check-in " + lo + " to " + hi + " days ago") + SilentTail(nc);
            }
            return "";
        }

        // "125 not opened, 2 not read lately, 3 partly read": how many of Healthy were not judged on everything.
        public static string HealthyLine(List<MobileVerdict> verdicts)
        {
            int unopened = 0, old = 0, partly = 0;
            foreach (MobileVerdict v in verdicts)
            {
                if (v.Stale) old++;
                else if (!v.HasDetail) unopened++;
                else if (v.Partial) partly++;
            }
            List<string> l = new List<string>();
            if (unopened > 0) l.Add(unopened.ToString("N0", CultureInfo.InvariantCulture) + " not opened");
            if (old > 0) l.Add(old.ToString("N0", CultureInfo.InvariantCulture) + " not read lately");
            if (partly > 0) l.Add(partly.ToString("N0", CultureInfo.InvariantCulture) + " partly read");
            return string.Join(", ", l.ToArray());
        }

        public static MobileCounts Count(List<MobileGroupInfo> groups, List<MobileDevice> devices)
        {
            MobileCounts c = new MobileCounts();
            if (groups != null)
            {
                foreach (MobileGroupInfo g in groups)
                {
                    switch (g.Group)
                    {
                        case MobileGroup.Attention: c.Attention = g.Count; break;
                        case MobileGroup.Waiting: c.Waiting = g.Count; break;
                        case MobileGroup.Quiet: c.Quiet = g.Count; break;
                        default: c.Healthy = g.Count; break;
                    }
                }
            }
            c.Total = c.Attention + c.Waiting + c.Quiet + c.Healthy;
            if (devices != null)
            {
                foreach (MobileDevice d in devices)
                {
                    if (d == null) continue;
                    if (d.Platform == MobilePlatform.Android) c.Android++;
                    else if (d.Platform == MobilePlatform.IPadOS) c.IPadOS++;
                    else c.IOS++;
                }
            }
            return c;
        }

        // Counts straight from the devices.
        public static MobileCounts Count(List<MobileDevice> devices, Dictionary<string, MobileDetail> details, DateTime nowUtc)
        {
            return Count(Build(devices, details, nowUtc), devices);
        }
    }
}
