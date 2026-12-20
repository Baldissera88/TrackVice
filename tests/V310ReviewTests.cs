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
            PartialNotFine();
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

        static void PartialNotFine()
        {
            MobileDevice d = Dev("1", "compliant");
            MobileDetail full = new MobileDetail();
            full.Device = d;
            MobileVerdict v = MobileJudge.Judge(d, full, Now);
            T.Eq("Everything is fine.", v.Reason, "partial: a phone read in full with nothing wrong is fine");

            MobileDetail part = new MobileDetail();
            part.Device = d;
            part.Problems.Add("App status not read: the sign-in needs DeviceManagementApps.Read.All.");
            v = MobileJudge.Judge(d, part, Now);
            T.Eq(MobileGroup.Healthy, v.Group, "partial: still Healthy, nothing wrong was found");
            T.Check(v.Reason.IndexOf("Everything is fine", StringComparison.Ordinal) < 0, "partial: a phone with a part not read is not called fine: " + v.Reason);
            T.Check(v.Reason.IndexOf("could not be read", StringComparison.Ordinal) >= 0, "partial: the reason says a part could not be read");

            MobileDetail none = new MobileDetail();
            none.Device = d;
            none.Problems.Add("The phone could not be read: an unexpected error.");
            v = MobileJudge.Judge(MobileDeviceNoCompliance(), none, Now);
            T.Check(v.Reason.IndexOf("could not be read", StringComparison.Ordinal) >= 0, "partial: also without a compliance result");

            MobileViewModel m = new MobileViewModel(null);
            MobileList l = new MobileList();
            l.Devices.Add(d);
            l.ReadUtc = Now;
            m.SetList(l, Now);
            m.SetDetail("1", part);
            T.Check(m.RowOf("1").Reason.IndexOf("Everything is fine", StringComparison.Ordinal) < 0, "partial: the row does not say fine either");
        }

        static MobileDevice MobileDeviceNoCompliance()
        {
            return Dev("2", "unknown");
        }
    }
}
