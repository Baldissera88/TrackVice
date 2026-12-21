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
            SectionsNotRead();
            WindowsCodesNotExplained();
            DetailKeptWhileWaiting();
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
            T.Check(v.Reason.IndexOf("Partly read", StringComparison.Ordinal) >= 0, "partial: the reason says a part could not be read");

            MobileDetail none = new MobileDetail();
            none.Device = d;
            none.Problems.Add("The phone could not be read: an unexpected error.");
            v = MobileJudge.Judge(MobileDeviceNoCompliance(), none, Now);
            T.Check(v.Reason.IndexOf("Partly read", StringComparison.Ordinal) >= 0, "partial: also without a compliance result");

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

        static MobileSection Section(MobileDetailView v, string key)
        {
            foreach (MobileSection s in v.Sections) if (s.Key == key) return s;
            return null;
        }

        sealed class Waits : IMobileSource
        {
            public bool Wait;
            public int Reads;
            public MobileList ReadList() { return new MobileList(); }
            public MobileDetail ReadDetail(MobileDevice device)
            {
                Reads++;
                MobileDetail d = new MobileDetail();
                d.Device = device;
                if (Wait)
                {
                    d.Problems.Add("Compliance not read: Microsoft Graph asked to wait. Reads again at 12:05.");
                    d.Problems.Add("App status not read: Microsoft Graph asked to wait. Reads again at 12:05.");
                    return d;
                }
                MobileApp a = new MobileApp();
                a.AppId = "app1";
                a.Name = "Contoso Outlook";
                a.State = MobileState.Installed;
                d.Apps.Add(a);
                return d;
            }
        }

        static void DetailKeptWhileWaiting()
        {
            Waits w = new Waits();
            DateTime now = Now;
            MobileCache c = new MobileCache(w);
            c.Clock = delegate { return now; };
            MobileDevice d = Dev("1", "compliant");
            MobileDetail good = c.ReadDetail(d, false);
            now = now.AddSeconds(31);
            w.Wait = true;
            MobileDetail got = c.ReadDetail(d, true);
            T.Eq(2, w.Reads, "wait: Refresh this asked Graph again");
            T.Check(object.ReferenceEquals(good.Apps[0], got.Apps[0]) && got.Apps.Count == 1 && got.ReadUtc == good.ReadUtc, "wait: a throttled read of a phone keeps what was read before");
            now = now.AddSeconds(31);
            T.Check(object.ReferenceEquals(good.Apps[0], c.ReadDetail(d, true).Apps[0]), "wait: and the next one too, while Graph still asks to wait");
            MobileDevice other = Dev("2", "compliant");
            MobileDetail first = c.ReadDetail(other, false);
            T.Check(first.Problems.Count == 2 && first.Apps.Count == 0, "wait: a phone with nothing kept shows that it was not read");
            w.Wait = false;
            now = now.AddSeconds(31);
            T.Eq(1, c.ReadDetail(d, true).Apps.Count, "wait: after the wait it reads again");
        }

        static void WindowsCodesNotExplained()
        {
            MobileApp a = new MobileApp();
            a.Name = "Contoso Outlook";
            a.State = MobileState.Failed;
            foreach (uint code in new uint[] { 0x87D00607, 0x87D30065, 0x87D00324, 1603 })
            {
                a.Code = code;
                MobileErrorText t = MobileErrors.ForApp(a, MobilePlatform.IOS);
                T.Check(!t.Explained && t.Plain.IndexOf("see Intune", StringComparison.Ordinal) >= 0, "codes: a Windows agent code on a phone is not explained: " + MobileErrors.Hex(code) + " " + t.Plain);
            }
            a.Code = 0x80070005;
            T.Check(MobileErrors.ForApp(a, MobilePlatform.Android).Explained, "codes: a shared Win32 HRESULT is still explained");
            a.Code = 0x87D11388;
            T.Check(MobileErrors.ForApp(a, MobilePlatform.IOS).Explained, "codes: a confirmed phone code is still explained");
            a.Code = 0x87D1041C;
            MobileErrorText x = MobileErrors.ForApp(a, MobilePlatform.Android);
            T.Check(x.Explained && x.Plain.IndexOf("detection rule", StringComparison.Ordinal) < 0, "codes: the phone table wins over the Windows words for the same code");
            MobileSetting s = new MobileSetting();
            s.Code = "0x87D00213";
            T.Check(!MobileErrors.ForSetting(s, MobilePlatform.IOS).Explained, "codes: a ConfigMgr code on a phone setting is not explained");
        }

        static void SectionsNotRead()
        {
            MobileViewModel m = new MobileViewModel(null);
            MobileList l = new MobileList();
            l.Devices.Add(Dev("1", "compliant"));
            l.Devices.Add(Dev("2", "compliant"));
            l.Devices.Add(Dev("3", "compliant"));
            l.ReadUtc = Now;
            m.SetList(l, Now);

            MobileDetail apps = new MobileDetail();
            apps.Problems.Add("App status not read: the sign-in needs DeviceManagementApps.Read.All.");
            MobilePolicy p = new MobilePolicy();
            p.Id = "p1";
            p.Name = "Contoso iOS restrictions";
            p.State = MobilePolicyState.Ok;
            apps.Profiles.Add(p);
            m.SetDetail("1", apps);
            MobileDetailView v = m.Detail("1");
            T.Eq(MobileViewModel.NotReadText, Section(v, "apps").Empty, "sections: apps not read do not say none are assigned");
            T.Check(Section(v, "apps").Open, "sections: a section not read is open, so it is seen");
            T.Eq("No compliance policies are assigned.", Section(v, "compliance").Empty, "sections: a part that was read keeps its own words");
            T.Eq(1, Section(v, "profiles").Items.Count, "sections: profiles read are listed");
            T.Check(m.CopyDetails("1").IndexOf("No required apps are assigned", StringComparison.Ordinal) < 0, "sections: Copy details does not claim no apps either");

            MobileDetail all = new MobileDetail();
            all.Problems.Add("The phone could not be read: an unexpected error.");
            m.SetDetail("2", all);
            v = m.Detail("2");
            foreach (string k in new string[] { "apps", "profiles", "compliance" })
                T.Eq(MobileViewModel.NotReadText, Section(v, k).Empty, "sections: a phone not read at all says so in " + k);

            MobileDetail cfg = new MobileDetail();
            cfg.Problems.Add("Configuration profiles not read: Microsoft Graph asked to wait. Reads again at 12:05.");
            cfg.Problems.Add("Compliance not read: Microsoft Graph asked to wait. Reads again at 12:05.");
            m.SetDetail("3", cfg);
            v = m.Detail("3");
            T.Eq(MobileViewModel.NotReadText, Section(v, "profiles").Empty, "sections: profiles not read");
            T.Eq(MobileViewModel.NotReadText, Section(v, "compliance").Empty, "sections: compliance not read");
            T.Eq("No required apps are assigned.", Section(v, "apps").Empty, "sections: apps read and empty say none are assigned");
        }
    }
}
