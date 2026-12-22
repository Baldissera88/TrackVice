namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;

    public static class V310DemoTests
    {
        static readonly DateTime Now = new DateTime(2026, 12, 20, 10, 0, 0, DateTimeKind.Utc);

        public static void Run()
        {
            Numbers();
            Variety();
            Detail();
            Stable();
            Source();
        }

        static void Numbers()
        {
            MobileDemo d = MobileDemo.Get(Now);
            T.Eq(150, d.Devices.Count, "demo: 150 devices");
            List<MobileGroupInfo> g = MobileGroups.Build(d.Devices, d.Details, Now);
            MobileCounts c = MobileGroups.Count(g, d.Devices);
            T.Eq(6, c.Attention, "demo: 6 need attention");
            T.Eq(3, c.Waiting, "demo: 3 wait");
            T.Eq(10, c.Quiet, "demo: 10 have not checked in (3.1.4: 8 of them silent for most of a year, 7 listed as not compliant)");
            T.Eq(131, c.Healthy, "demo: 131 are healthy");
            T.Eq(93, c.Android, "demo: 93 Android");
            T.Eq(57, c.Apple, "demo: 57 iOS and iPadOS");
            // With list data only, the compliance problems still show; the app and profile problems do not.
            MobileCounts list = MobileGroups.Count(d.Devices, null, Now);
            T.Check(list.Attention >= 1 && list.Attention < 6, "demo: list data alone sees fewer problems");
        }

        static void Variety()
        {
            MobileDemo d = MobileDemo.Get(Now);
            HashSet<MobileMode> modes = new HashSet<MobileMode>();
            HashSet<string> names = new HashSet<string>();
            HashSet<string> ids = new HashSet<string>();
            int noUser = 0, ipads = 0;
            foreach (MobileDevice x in d.Devices)
            {
                modes.Add(x.Mode);
                names.Add(x.Name);
                ids.Add(x.Id);
                if (x.Upn == null) noUser++;
                if (x.Platform == MobilePlatform.IPadOS) ipads++;
            }
            T.Eq(8, modes.Count, "demo: every mode is there");
            T.Check(!modes.Contains(MobileMode.Unknown), "demo: no device has an unknown mode");
            T.Eq(150, names.Count, "demo: device names are unique");
            T.Eq(150, ids.Count, "demo: device IDs are unique");
            T.Check(noUser > 0 && ipads > 0, "demo: some tablets and some phones without a user");
            T.Check(d.Devices.Exists(delegate (MobileDevice x) { return x.Name == "CON-IPH-0142" && x.Upn == "anna.hansen@contoso.com"; }), "demo: the example phone and user");
            T.Check(d.Devices.Exists(delegate (MobileDevice x) { return x.Serial == "F2LXDEMO0001"; }), "demo: serials follow F2LXDEMO0001");
            T.Check(d.Devices.TrueForAll(delegate (MobileDevice x) { return x.Owner != MobileOwner.Unknown; }), "demo: every owner is known");
        }

        static void Detail()
        {
            MobileDemo d = MobileDemo.Get(Now);
            MobileDevice p = d.Devices.Find(delegate (MobileDevice x) { return x.Name == "CON-IPH-0142"; });
            MobileDetail x1 = d.Details[p.Id];
            int failed = 0, pending = 0, installed = 0;
            foreach (MobileApp a in x1.Apps)
            {
                if (a.State == MobileState.Failed) failed++;
                else if (a.State == MobileState.Pending) pending++;
                else if (a.State == MobileState.Installed) installed++;
            }
            T.Check(failed == 1 && pending == 1 && installed == 6, "demo: one failed, one pending, six installed apps");
            T.Eq(9, x1.Profiles.Count, "demo: nine profiles");
            T.Eq(2, x1.Compliance.Count, "demo: two compliance policies");
            MobileVerdict v = MobileJudge.Judge(p, x1, Now);
            T.Check(v.Reason.StartsWith("Microsoft Outlook failed. The device was busy", StringComparison.Ordinal), "demo: the failed app reads in plain words");
            MobileDevice q = d.Devices.Find(delegate (MobileDevice x) { return x.Name == "CON-IPH-0066"; });
            T.Check(MobileJudge.Judge(q, d.Details[q.Id], Now).Reason.Contains("Setting: Block App Store."), "demo: a profile error names the setting");
            MobileDevice r = d.Devices.Find(delegate (MobileDevice x) { return x.Name == "CON-AND-0031"; });
            T.Eq("Not compliant: Minimum OS version.", MobileJudge.Judge(r, d.Details[r.Id], Now).Reason, "demo: compliance names the failing setting");
            MobileDevice s = d.Devices.Find(delegate (MobileDevice x) { return x.Name == "CON-AND-0112"; });
            T.Check(!MobileErrors.ForApp(d.Details[s.Id].Apps.Find(delegate (MobileApp a) { return a.State == MobileState.Failed; }), s.Platform).Explained, "demo: an unverified Android failure shows as raw");
            MobileErrors.ForgetUnknown();
            T.Check(d.Devices.TrueForAll(delegate (MobileDevice x) { return d.Details.ContainsKey(x.Id); }), "demo: every phone has a detail");
        }

        static void Stable()
        {
            MobileDemo a = MobileDemo.Get(Now), b = MobileDemo.Get(Now);
            bool same = a.Devices.Count == b.Devices.Count;
            for (int i = 0; same && i < a.Devices.Count; i++)
            {
                MobileDevice x = a.Devices[i], y = b.Devices[i];
                same = x.Id == y.Id && x.Name == y.Name && x.Serial == y.Serial && x.Upn == y.Upn && x.LastSyncUtc == y.LastSyncUtc && x.Mode == y.Mode;
            }
            T.Check(same, "demo: two builds with the same time are the same");
            T.Eq("c0ffee01-0000-4000-8000-000000000001", a.Devices[0].Id, "demo: the first ID is built from its seed");
            T.Check(MobileDemo.Get().Devices.Count == 150, "demo: Get() without a time works");
        }

        static void Source()
        {
            MobileDemo d = MobileDemo.Get(Now);
            IMobileSource src = d.Source();
            MobileList l = src.ReadList();
            T.Eq(150, l.Devices.Count, "source: the list has every phone");
            T.Check(!l.Throttled && !l.NoRole && !l.NeedsScope && l.Problems.Count == 0, "source: the list has no problems");
            MobileDetail x = src.ReadDetail(l.Devices[0]);
            T.Check(x.Device == l.Devices[0] && !x.Partial, "source: a detail is whole");
            MobileDetail none = src.ReadDetail(new MobileDevice());
            T.Check(none.Partial && none.Problems[0] == "This device is not in the demo.", "source: a phone not in the demo gives one problem line");
            T.Check(src.ReadDetail(null).Partial, "source: no device is safe");
            T.Check(Demo.Mobile("MOBILE") != null && Demo.Mobile("osd") == null, "demo: Demo.Mobile only answers to mobile");
        }
    }
}
