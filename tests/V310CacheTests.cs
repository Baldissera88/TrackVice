namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;

    // 3.1.0 Mobile, package A: the memory cache of the phones page.
    public static class V310CacheTests
    {
        public static void Run()
        {
            ListAges();
            RefreshMinimum();
            DetailAges();
            Failures();
            ClearAll();
        }

        sealed class Inner : IMobileSource
        {
            public int Lists, Details;
            public MobileList Next;
            public bool Partial;
            public MobileList ReadList()
            {
                Lists++;
                if (Next != null) return Next;
                MobileList l = new MobileList();
                l.Devices.Add(Dev("a"));
                return l;
            }

            public MobileDetail ReadDetail(MobileDevice device)
            {
                Details++;
                MobileDetail d = new MobileDetail();
                d.Device = device;
                if (Partial) d.Problems.Add("Apps not read.");
                return d;
            }
        }

        static MobileDevice Dev(string id)
        {
            MobileDevice d = new MobileDevice();
            d.Id = id;
            d.Name = id;
            return d;
        }

        sealed class Clk
        {
            public DateTime Now = new DateTime(2026, 12, 20, 10, 0, 0, DateTimeKind.Utc);
            public void Add(double seconds) { Now = Now.AddSeconds(seconds); }
        }

        static MobileCache Make(Inner inner, Clk c)
        {
            MobileCache m = new MobileCache(inner);
            m.Clock = delegate { return c.Now; };
            return m;
        }

        static void ListAges()
        {
            Inner i = new Inner();
            Clk c = new Clk();
            MobileCache m = Make(i, c);
            T.Check(m.AgeOfList() == null, "cache: nothing kept at first");
            MobileList l1 = m.ReadList();
            T.Eq(1, i.Lists, "cache: first read goes to Intune");
            c.Add(299);
            T.Check(object.ReferenceEquals(l1, m.ReadList()) && i.Lists == 1, "cache: the list is kept for 5 minutes");
            T.Eq(299.0, m.AgeOfList().Value.TotalSeconds, "cache: age of the list");
            c.Add(2);
            MobileList l2 = m.ReadList();
            T.Check(i.Lists == 2 && !object.ReferenceEquals(l1, l2), "cache: after 5 minutes it is read again");
            T.Eq(0.0, m.AgeOfList().Value.TotalSeconds, "cache: the age starts again");
        }

        static void RefreshMinimum()
        {
            Inner i = new Inner();
            Clk c = new Clk();
            MobileCache m = Make(i, c);
            m.ReadList();
            c.Add(10);
            m.ReadList(true);
            T.Eq(1, i.Lists, "refresh: not sooner than 30 seconds");
            c.Add(21);
            m.ReadList(false);
            T.Eq(1, i.Lists, "refresh: an ordinary ask at 31 s is still kept");
            m.ReadList(true);
            T.Eq(2, i.Lists, "refresh: after 30 seconds Refresh reads again");
            c.Add(5);
            m.ReadList(true);
            T.Eq(2, i.Lists, "refresh: and the 30 seconds start again");
            T.Check(MobileCache.MinReread == TimeSpan.FromSeconds(30) && MobileCache.ListAge == TimeSpan.FromMinutes(5) && MobileCache.DetailAge == TimeSpan.FromMinutes(10), "cache: the three ages");
        }

        static void DetailAges()
        {
            Inner i = new Inner();
            Clk c = new Clk();
            MobileCache m = Make(i, c);
            MobileDevice a = Dev("a"), b = Dev("b");
            MobileDetail d1 = m.ReadDetail(a);
            m.ReadDetail(b);
            T.Eq(2, i.Details, "detail: one read per phone");
            T.Eq(2, m.DetailsKept, "detail: two kept");
            c.Add(599);
            T.Check(object.ReferenceEquals(d1, m.ReadDetail(a)) && i.Details == 2, "detail: kept for 10 minutes");
            T.Eq(599.0, m.AgeOfDetail("a").Value.TotalSeconds, "detail: age");
            c.Add(2);
            m.ReadDetail(a);
            T.Eq(3, i.Details, "detail: after 10 minutes read again");
            T.Eq(0.0, m.AgeOfDetail("a").Value.TotalSeconds, "detail: age restarts");
            m.ReadDetail(a, true);
            T.Eq(3, i.Details, "detail: Refresh within 30 s is kept");
            c.Add(31);
            m.ReadDetail(a, true);
            T.Eq(4, i.Details, "detail: Refresh after 30 s reads again");
            T.Check(m.AgeOfDetail("zzz") == null && m.AgeOfDetail(null) == null, "detail: no age for a phone not read");

            Inner p = new Inner();
            p.Partial = true;
            Clk c2 = new Clk();
            MobileCache m2 = Make(p, c2);
            m2.ReadDetail(a);
            c2.Add(20);
            m2.ReadDetail(a);
            T.Eq(1, p.Details, "detail: a partial one is not read again within 30 s");
            c2.Add(11);
            m2.ReadDetail(a);
            T.Eq(2, p.Details, "detail: a partial one is read again after 30 s, not kept for 10 minutes");
            T.Check(m2.ReadDetail(null) != null && p.Details == 3, "detail: no phone goes straight through");
        }

        static void Failures()
        {
            Inner i = new Inner();
            Clk c = new Clk();
            MobileCache m = Make(i, c);
            i.Next = new MobileList();
            i.Next.NoRole = true;
            i.Next.Problems.Add("No role.");
            m.ReadList();
            m.ReadList();
            T.Eq(2, i.Lists, "failure: a refusal is not kept");
            T.Check(m.AgeOfList() == null, "failure: nothing kept");
            i.Next = new MobileList();
            i.Next.Problems.Add("Odd.");
            m.ReadList();
            m.ReadList();
            T.Eq(4, i.Lists, "failure: an empty list with a problem is not kept");
            i.Next = null;
            MobileList good = m.ReadList();
            c.Add(31);
            i.Next = new MobileList();
            i.Next.Throttled = true;
            i.Next.WaitUntilUtc = c.Now.AddSeconds(60);
            MobileList got = m.ReadList(true);
            T.Check(object.ReferenceEquals(good.Devices, got.Devices), "failure: a throttle with nothing read gives back the phones that were kept");
            T.Check(got.Throttled && got.WaitUntilUtc == c.Now.AddSeconds(60), "failure: and says Graph asked to wait, until when, so the page shows it and reads again then");
            T.Check(!good.Throttled, "failure: the kept list itself is not marked as throttled");
            i.Next = new MobileList();
            i.Next.Devices.Add(Dev("a"));
            i.Next.Partial = true;
            i.Next.Throttled = true;
            c.Add(31);
            got = m.ReadList(true);
            T.Check(!object.ReferenceEquals(good, got) && got.Throttled, "failure: a throttle that read something is handed on");
        }

        static void ClearAll()
        {
            Inner i = new Inner();
            Clk c = new Clk();
            MobileCache m = Make(i, c);
            m.ReadList();
            m.ReadDetail(Dev("a"));
            m.Clear();
            T.Check(m.AgeOfList() == null && m.DetailsKept == 0 && m.AgeOfDetail("a") == null, "clear: everything is forgotten");
            m.ReadList();
            m.ReadDetail(Dev("a"));
            T.Check(i.Lists == 2 && i.Details == 2, "clear: the next ask reads again, even within 30 s");

            V310FakeGraph g = new V310FakeGraph();
            g.OnGet = delegate (string url)
            {
                if (url.Contains("/deviceAppManagement/mobileApps")) return (Dictionary<string, object>)ImeJson.Parse("{\"value\":[{\"id\":\"x1\",\"displayName\":\"Contoso App\"}]}");
                throw V310FakeGraph.Status(404, "no");
            };
            g.OnPost = delegate (string url, string body)
            {
                if (url.EndsWith("/retrieveDeviceAppInstallationStatusReport", StringComparison.Ordinal))
                    return (Dictionary<string, object>)ImeJson.Parse("{\"Schema\":[{\"Column\":\"ApplicationId\"}],\"Values\":[[\"x1\"]]}");
                throw V310FakeGraph.Status(404, "no");
            };
            MobileCache real = new MobileCache(new GraphMobileSource(g));
            MobileDevice d = Dev("p1");
            real.ReadDetail(d);
            real.Clear();
            real.ReadDetail(d);
            int n = 0;
            foreach (string u in g.Gets) if (u.Contains("/deviceAppManagement/mobileApps")) n++;
            T.Eq(2, n, "clear: the app names are forgotten too");
            IMobileSource asSource = m;
            T.Check(asSource.ReadList() != null, "cache: it is a source itself");
        }
    }
}
