namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;

    // 3.1.1 made the loader gentle (a read ahead of at most 10 phones, one after the other). 3.1.4 takes the read ahead away:
    // the loader reads the list and nothing else, and a phone is read when the person opens it (MobileReader, see the
    // V314Mob tests for its steps, its one read after a wait and its order). What is left here is that rule and the cache.
    public static class V311LoaderTests
    {
        static readonly DateTime Now = V310ViewData.Now;

        public static void Run()
        {
            NoReadAhead();
            OpenOne();
            CacheKeeps();
        }

        static void NoReadAhead()
        {
            V310ViewData.Source src = new V310ViewData.Source();
            MobileLoader l = new MobileLoader(src);
            int lists = 0;
            bool done = false;
            l.ListRead = delegate (MobileList x) { lists++; };
            l.Done = delegate { done = true; };
            l.Run();
            T.Check(lists == 1 && done, "open: the list is read once");
            T.Eq(0, src.Read.Count, "open: no phone is read ahead, although some need attention and some wait");
            MobileList big = new MobileList();
            for (int i = 0; i < 30; i++) big.Devices.Add(V310ViewData.Phone("a" + i, "CON-A-" + i, MobilePlatform.Android, "Pixel 8", "Anna Hansen", "noncompliant", 2, 90));
            src = new V310ViewData.Source();
            src.Answer = big;
            new MobileLoader(src).Run();
            T.Eq(0, src.Read.Count, "open: nor with thirty phones that are not compliant");
        }

        static void OpenOne()
        {
            V310ViewData.Source src = new V310ViewData.Source();
            MobileReader r = new MobileReader(src);
            r.Manual = true;
            r.Clock = delegate { return Now; };
            MobileDevice d = V310ViewData.List().Devices[0];
            MobileDetail det = null;
            bool ended = false;
            r.Ask(d, false, delegate (MobileDetail x) { det = x; }, delegate (bool ok) { ended = ok; });
            r.Drain();
            T.Check(det != null && ended && src.Read.Count == 1 && src.Read[0] == d.Id, "open: opening a phone reads that phone and no other");
            r.Ask(d, false, delegate (MobileDetail x) { det = x; }, null);
            r.Drain();
            T.Eq(1, src.Read.Count, "open: opening it again a moment later reads nothing");
        }

        // A source whose first read waits and whose second gives a result.
        sealed class WaitThenOk : IMobileSource
        {
            public int Reads;
            public MobileList ReadList() { return V310ViewData.List(); }

            public MobileDetail ReadDetail(MobileDevice d)
            {
                Reads++;
                MobileDetail x = new MobileDetail();
                x.Device = d;
                x.ReadUtc = Now;
                if (Reads <= 1)
                {
                    x.WaitUntilUtc = Now.AddSeconds(20);
                    x.Problems.Add("Compliance not read: Microsoft Graph asked to wait. Reads again at 15:00.");
                }
                else x.Compliance.Add(V310ViewData.Policy("Contoso baseline", MobilePolicyKind.Compliance, MobilePolicyState.Ok, null));
                return x;
            }
        }

        static void CacheKeeps()
        {
            // A read that only waited may be read again as soon as it is asked for anew; a good read is kept.
            WaitThenOk inner = new WaitThenOk();
            MobileCache cache = new MobileCache(inner);
            DateTime clock = Now;
            cache.Clock = delegate { return clock; };
            MobileDevice d = V310ViewData.List().Devices[0];
            cache.ReadDetail(d, false);
            clock = clock.AddSeconds(21);
            MobileDetail det = cache.ReadDetail(d, true);
            T.Eq(2, inner.Reads, "cache: the second read reaches Graph although the first was a moment ago");
            T.Check(det.Compliance.Count == 1, "cache: and its result is kept and shown");
            MobileDetail again = cache.ReadDetail(d);
            T.Check(inner.Reads == 2 && again.Compliance.Count == 1, "cache: the good read is kept: no third read");
            T.Check(cache.IsFresh(d.Id), "cache: IsFresh knows a kept phone");
            T.Check(!cache.IsFresh("nobody"), "cache: IsFresh is false for a phone not read");
        }
    }
}
