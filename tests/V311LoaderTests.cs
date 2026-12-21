namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;

    // 3.1.1: the loader is gentle: the phone that was opened is read alone, the read ahead is one phone after the other with a
    // pause, it ends at the first wait Graph asks for, and a wait is waited for once.
    public static class V311LoaderTests
    {
        static readonly DateTime Now = V310ViewData.Now;

        public static void Run()
        {
            OpenOne();
            ReadAheadIsSequential();
            ReadAheadStops();
            OnlyAttentionAndWaiting();
            AutoRetry();
            AutoRetryLimits();
            CacheRetry();
        }

        static double Seconds(List<TimeSpan> l)
        {
            double t = 0;
            foreach (TimeSpan s in l) t += s.TotalSeconds;
            return t;
        }

        static MobileLoader Loader(IMobileSource src, List<TimeSpan> sleeps)
        {
            MobileLoader l = new MobileLoader(src, new MobileVerdicts());
            l.Now = delegate { return Now; };
            l.Sleep = delegate (TimeSpan t) { sleeps.Add(t); };
            return l;
        }

        static void OpenOne()
        {
            V310ViewData.Source src = new V310ViewData.Source();
            List<TimeSpan> sleeps = new List<TimeSpan>();
            MobileLoader l = Loader(src, sleeps);
            MobileDevice d = V310ViewData.List().Devices[0];
            MobileDetail det = l.ReadOne(d);
            T.Check(det != null && src.Read.Count == 1 && src.Read[0] == d.Id, "open: opening a phone reads that phone and no other");
            T.Eq(0, sleeps.Count, "open: no pause for one phone");
            T.Eq(10, MobileLoader.PrefetchMax, "open: the read ahead is at most 10 phones");
            T.Check(MobileLoader.PrefetchPause >= TimeSpan.FromSeconds(1), "open: the pause is at least a second");
        }

        static void ReadAheadIsSequential()
        {
            V310ViewData.Source src = new V310ViewData.Source();
            int active = 0, most = 0;
            src.Detail = delegate (MobileDevice d)
            {
                active++;
                if (active > most) most = active;
                MobileDetail x = new MobileDetail();
                x.Device = d;
                x.ReadUtc = Now;
                active--;
                return x;
            };
            List<TimeSpan> sleeps = new List<TimeSpan>();
            MobileLoader l = Loader(src, sleeps);
            l.Run();
            T.Eq(4, src.Read.Count, "ahead: the four phones that are waiting or need attention are read");
            T.Eq(1, most, "ahead: never two reads at the same time");
            T.Check(Seconds(sleeps) >= 3.0 - 0.001, "ahead: at least one second between phones (3 pauses for 4 phones), slept " + Seconds(sleeps));
            foreach (TimeSpan t in sleeps) T.Check(t <= TimeSpan.FromMilliseconds(250), "ahead: the pause is slept in short steps so Cancel is noticed");
        }

        static void ReadAheadStops()
        {
            V310ViewData.Source src = new V310ViewData.Source();
            int n = 0;
            src.Detail = delegate (MobileDevice d)
            {
                MobileDetail x = new MobileDetail();
                x.Device = d;
                x.ReadUtc = Now;
                n++;
                if (n == 2) x.WaitUntilUtc = Now.AddSeconds(30);
                return x;
            };
            List<TimeSpan> sleeps = new List<TimeSpan>();
            MobileLoader l = Loader(src, sleeps);
            int got = 0;
            l.DetailRead = delegate (string id, MobileDetail d) { got++; };
            l.Run();
            T.Check(src.Read.Count == 2 && l.StoppedByThrottle, "stop: the first wait ends the read ahead");
            T.Eq(2, got, "stop: the phone that waited is still handed over");

            // The gate is blocked: nothing is read.
            src = new V310ViewData.Source();
            l = Loader(src, sleeps);
            l.ThrottledUntilUtc = delegate { return Now.AddMinutes(1); };
            l.Run();
            T.Check(src.Read.Count == 0 && l.StoppedByThrottle, "stop: while the gate waits no phone is read");

            // Cancel during a pause.
            src = new V310ViewData.Source();
            l = Loader(src, new List<TimeSpan>());
            l.Sleep = delegate (TimeSpan t) { l.Cancel(); };
            l.Run();
            T.Eq(1, src.Read.Count, "stop: Cancel during the pause stops before the next phone");
        }

        static void OnlyAttentionAndWaiting()
        {
            MobileList big = new MobileList();
            for (int i = 0; i < 30; i++) big.Devices.Add(V310ViewData.Phone("h" + i, "CON-H-" + i, MobilePlatform.Android, "Pixel 8", "Anna Hansen", "compliant", 2, 90));
            big.Devices.Add(V310ViewData.Phone("q1", "CON-Q-1", MobilePlatform.Android, "Pixel 8", "Anna Hansen", "compliant", 24 * 20, 90));
            big.Devices.Add(V310ViewData.Phone("w1", "CON-W-1", MobilePlatform.Android, "Pixel 8", "Anna Hansen", "ingraceperiod", 2, 90));
            big.Devices.Add(V310ViewData.Phone("a1", "CON-A-1", MobilePlatform.Android, "Pixel 8", "Anna Hansen", "noncompliant", 2, 90));
            List<MobileDevice> order = MobileLoader.PrefetchOrder(big, new MobileVerdicts(), Now, MobileLoader.PrefetchMax);
            T.Eq("w1,a1", string.Join(",", order.ConvertAll(delegate (MobileDevice d) { return d.Id; }).ToArray()), "ahead: healthy and not-checked-in phones are not read ahead");
        }

        // A source whose first read waits and whose second gives a result.
        sealed class WaitThenOk : IMobileSource
        {
            public int Reads;
            public int WaitReads = 1;
            public TimeSpan Wait = TimeSpan.FromSeconds(20);
            public MobileList ReadList() { return V310ViewData.List(); }

            public MobileDetail ReadDetail(MobileDevice d)
            {
                Reads++;
                MobileDetail x = new MobileDetail();
                x.Device = d;
                x.ReadUtc = Now;
                if (Reads <= WaitReads)
                {
                    x.WaitUntilUtc = Now + Wait;
                    x.Problems.Add("Compliance not read: Microsoft Graph asked to wait. Reads again at 15:00.");
                }
                else x.Compliance.Add(V310ViewData.Policy("Contoso baseline", MobilePolicyKind.Compliance, MobilePolicyState.Ok, null));
                return x;
            }
        }

        static void AutoRetry()
        {
            WaitThenOk src = new WaitThenOk();
            List<TimeSpan> sleeps = new List<TimeSpan>();
            MobileLoader l = Loader(src, sleeps);
            string said = null;
            DateTime at = DateTime.MinValue;
            l.DetailWaiting = delegate (string id, DateTime until) { said = id; at = until; };
            MobileDevice d = V310ViewData.List().Devices[0];
            MobileDetail det = l.ReadOne(d);
            T.Check(said == d.Id && at == Now.AddSeconds(20), "retry: the page is told which phone waits and until when");
            T.Check(Seconds(sleeps) >= 20.0 && Seconds(sleeps) <= 22.0, "retry: the wait is waited for, " + Seconds(sleeps) + " s");
            T.Eq(2, src.Reads, "retry: the phone is read again once");
            T.Check(det.Compliance.Count == 1 && det.Problems.Count == 0, "retry: the result of the second read is what is shown");
        }

        static void AutoRetryLimits()
        {
            // Waits twice: the second answer is the result, there is no third read.
            WaitThenOk src = new WaitThenOk();
            src.WaitReads = 5;
            List<TimeSpan> sleeps = new List<TimeSpan>();
            MobileLoader l = Loader(src, sleeps);
            MobileDetail det = l.ReadOne(V310ViewData.List().Devices[0]);
            T.Eq(2, src.Reads, "retry limit: one automatic read only");
            T.Check(MobileLoader.SaysWait(det), "retry limit: a second wait is shown as the result");

            // A wait that is too long is not waited for here.
            src = new WaitThenOk();
            src.Wait = TimeSpan.FromMinutes(10);
            sleeps = new List<TimeSpan>();
            l = Loader(src, sleeps);
            det = l.ReadOne(V310ViewData.List().Devices[0]);
            T.Check(src.Reads == 1 && sleeps.Count == 0 && MobileLoader.SaysWait(det), "retry limit: a wait over two minutes is shown, not waited for");

            // Cancel while waiting.
            src = new WaitThenOk();
            sleeps = new List<TimeSpan>();
            l = Loader(src, sleeps);
            l.Sleep = delegate (TimeSpan t) { l.Cancel(); };
            l.ReadOne(V310ViewData.List().Devices[0]);
            T.Eq(1, src.Reads, "retry limit: Cancel during the wait means no second read");

            // No wait, no retry.
            V310ViewData.Source plain = new V310ViewData.Source();
            sleeps = new List<TimeSpan>();
            l = Loader(plain, sleeps);
            l.ReadOne(V310ViewData.List().Devices[0]);
            T.Check(plain.Read.Count == 1 && sleeps.Count == 0, "retry limit: a read without a wait is read once");
        }

        static void CacheRetry()
        {
            // The automatic second read passes the 30-second minimum of the cache, because the first read only waited.
            WaitThenOk inner = new WaitThenOk();
            MobileCache cache = new MobileCache(inner);
            DateTime clock = Now;
            cache.Clock = delegate { return clock; };
            MobileLoader l = new MobileLoader(cache, new MobileVerdicts());
            l.Now = delegate { return Now; };
            l.Sleep = delegate (TimeSpan t) { clock = clock.Add(t); };
            MobileDetail det = l.ReadOne(V310ViewData.List().Devices[0]);
            T.Eq(2, inner.Reads, "cache: the second read reaches Graph although the first was a moment ago");
            T.Check(det.Compliance.Count == 1, "cache: and its result is kept and shown");
            MobileDetail again = cache.ReadDetail(V310ViewData.List().Devices[0]);
            T.Check(inner.Reads == 2 && again.Compliance.Count == 1, "cache: the good read is kept: no third read");
            T.Check(cache.IsFresh(V310ViewData.List().Devices[0].Id), "cache: IsFresh knows a kept phone");
            T.Check(!cache.IsFresh("nobody"), "cache: IsFresh is false for a phone not read");
        }
    }
}
