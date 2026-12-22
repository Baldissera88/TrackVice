namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;

    public static class V310GroupTests
    {
        static readonly DateTime Now = new DateTime(2026, 12, 20, 10, 0, 0, DateTimeKind.Utc);

        public static void Run()
        {
            Order();
            Sorting();
            Counts();
            Details();
            Empty();
        }

        static MobileDevice Dev(string name, MobilePlatform p, string compliance, double syncHoursAgo)
        {
            MobileDevice d = new MobileDevice();
            d.Id = name; d.Name = name; d.Platform = p; d.Compliance = compliance;
            d.LastSyncUtc = Now.AddHours(-syncHoursAgo);
            d.EnrolledUtc = Now.AddDays(-100);
            return d;
        }

        static List<MobileDevice> Mixed()
        {
            List<MobileDevice> l = new List<MobileDevice>();
            l.Add(Dev("Z-OK", MobilePlatform.Android, "compliant", 1));
            l.Add(Dev("A-OK", MobilePlatform.IOS, "compliant", 1));
            l.Add(Dev("BAD-NEW", MobilePlatform.Android, "noncompliant", 1));
            l.Add(Dev("BAD-OLD", MobilePlatform.IOS, "noncompliant", 30));
            l.Add(Dev("GRACE", MobilePlatform.IPadOS, "inGracePeriod", 2));
            l.Add(Dev("GONE-9", MobilePlatform.Android, "compliant", 24 * 9));
            l.Add(Dev("GONE-21", MobilePlatform.IOS, "compliant", 24 * 21));
            return l;
        }

        static void Order()
        {
            List<MobileGroupInfo> g = MobileGroups.Build(Mixed(), null, Now);
            T.Eq(4, g.Count, "groups: four groups");
            T.Check(g[0].Group == MobileGroup.Attention && g[1].Group == MobileGroup.Waiting && g[2].Group == MobileGroup.Quiet && g[3].Group == MobileGroup.Healthy, "groups: order is attention, waiting, not checked in, healthy");
            T.Eq("Needs attention", g[0].Name, "groups: the first name");
            T.Eq("Not checked in", g[2].Name, "groups: the third name");
            T.Eq("last check-in 9 to 21 days ago", g[2].Line, "groups: the not checked in line gives the range");
        }

        static void Sorting()
        {
            List<MobileGroupInfo> g = MobileGroups.Build(Mixed(), null, Now);
            T.Eq("BAD-NEW", g[0].Entries[0].Device.Name, "groups: the phone seen last is first in Needs attention (3.1.4: it is the one somebody can fix)");
            T.Eq("BAD-OLD", g[0].Entries[1].Device.Name, "groups: the phone seen longer ago is second");
            T.Eq("GONE-9", g[2].Entries[0].Device.Name, "groups: the phone that went silent last is first in Not checked in (3.1.4)");
            T.Eq("A-OK", g[3].Entries[0].Device.Name, "groups: healthy is by name");
            T.Eq("Z-OK", g[3].Entries[1].Device.Name, "groups: healthy is by name, second");
            List<MobileDevice> tie = new List<MobileDevice>();
            tie.Add(Dev("B", MobilePlatform.Android, "noncompliant", 5));
            tie.Add(Dev("A", MobilePlatform.Android, "noncompliant", 5));
            T.Eq("A", MobileGroups.Build(tie, null, Now)[0].Entries[0].Device.Name, "groups: the same time falls back to the name");
        }

        static void Counts()
        {
            List<MobileDevice> l = Mixed();
            List<MobileGroupInfo> g = MobileGroups.Build(l, null, Now);
            MobileCounts c = MobileGroups.Count(g, l);
            T.Eq(2, c.Attention, "counts: attention");
            T.Eq(1, c.Waiting, "counts: waiting");
            T.Eq(2, c.Quiet, "counts: not checked in");
            T.Eq(2, c.Healthy, "counts: healthy");
            T.Eq(7, c.Total, "counts: total");
            T.Eq(3, c.Android, "counts: Android");
            T.Eq(1, c.IPadOS, "counts: iPadOS");
            T.Eq(4, c.Apple, "counts: iOS and iPadOS together");
            T.Eq("Android 3 \u00b7 iOS 4", c.Platforms, "counts: the platform text");
            T.Eq(2, c.Of(MobileGroup.Quiet), "counts: Of a group");
            T.Eq(7, MobileGroups.Count(l, null, Now).Total, "counts: straight from the devices");
        }

        static void Details()
        {
            List<MobileDevice> l = new List<MobileDevice>();
            MobileDevice d = Dev("D1", MobilePlatform.IOS, "compliant", 1);
            l.Add(d);
            MobileDetail x = new MobileDetail();
            x.Device = d;
            MobileApp a = new MobileApp();
            a.Name = "Outlook"; a.State = MobileState.Failed; a.Intent = MobileIntent.Required;
            x.Apps.Add(a);
            Dictionary<string, MobileDetail> m = new Dictionary<string, MobileDetail>();
            T.Eq(MobileGroup.Healthy, MobileGroups.Build(l, m, Now)[0].Group, "groups: without detail the phone is healthy");
            m["D1"] = x;
            T.Eq(MobileGroup.Attention, MobileGroups.Build(l, m, Now)[0].Group, "groups: an opened phone is judged on its detail");
            T.Check(MobileGroups.Build(l, m, Now)[0].Entries[0].Verdict.HasDetail, "groups: the entry says it has detail");
        }

        static void Empty()
        {
            T.Eq(0, MobileGroups.Build(null, null, Now).Count, "groups: no list gives no groups");
            T.Eq(0, MobileGroups.Build(new List<MobileDevice>(), null, Now).Count, "groups: an empty list gives no groups");
            List<MobileDevice> l = new List<MobileDevice>();
            l.Add(null);
            T.Eq(0, MobileGroups.Build(l, null, Now).Count, "groups: a missing device is skipped");
            T.Eq(0, MobileGroups.Count(new List<MobileDevice>(), null, Now).Total, "counts: empty is zero");
        }
    }
}
