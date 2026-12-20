namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;

    // 3.1.0 Mobile: what the review found. A phone read that a list refresh made stale, a phone called fine when a part of it
    // could not be read, and a section that said "none assigned" when it was not read.
    public static class V310ReviewTests
    {
        public static void Run()
        {
            Tickets();
        }

        static readonly DateTime Now = new DateTime(2026, 12, 20, 12, 0, 0, DateTimeKind.Utc);

        static MobileDevice Dev(string id, string compliance)
        {
            MobileDevice d = new MobileDevice();
            d.Id = id;
            d.Name = "CON-IPH-" + id;
            d.Platform = MobilePlatform.IOS;
            d.Compliance = compliance;
            d.EnrolledUtc = Now.AddDays(-60);
            d.LastSyncUtc = Now.AddHours(-2);
            return d;
        }

        static void Tickets()
        {
            MobileTickets t = new MobileTickets();
            int list = t.NewList();
            int phone = t.Detail();
            T.Check(t.ListCurrent(list) && t.DetailCurrent(phone), "tickets: both count at first");
            int list2 = t.NewList();
            T.Check(!t.ListCurrent(list) && t.ListCurrent(list2), "tickets: a new list read makes the older list read stale");
            T.Check(t.DetailCurrent(phone), "tickets: a new list read does not drop the read of an open phone");
            t.Cancel();
            T.Check(!t.ListCurrent(list2), "tickets: leaving the page drops the list read");
            T.Check(!t.DetailCurrent(phone), "tickets: leaving the page, a customer switch or a sign-out drops the phone read");
            T.Check(t.DetailCurrent(t.Detail()), "tickets: a phone read after that counts");
        }
    }
}
