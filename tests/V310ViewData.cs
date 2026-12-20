namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;

    // Made-up phones for the view tests (Contoso data only), and a source that serves them.
    public static class V310ViewData
    {
        public static readonly DateTime Now = new DateTime(2026, 12, 20, 14, 0, 0, DateTimeKind.Utc);

        public static MobileDevice Phone(string id, string name, MobilePlatform p, string model, string user, string compliance, double syncHoursAgo, double enrolledDaysAgo)
        {
            MobileDevice d = new MobileDevice();
            d.Id = id;
            d.Name = name;
            d.Platform = p;
            d.Model = model;
            d.Maker = p == MobilePlatform.Android ? "Google" : "Apple";
            d.OsVersion = p == MobilePlatform.Android ? "15" : "18.2";
            d.UserName = user;
            d.Upn = user == null ? null : user.Replace(' ', '.').ToLowerInvariant() + "@contoso.com";
            d.Serial = "F2LXDEMO" + id;
            d.Compliance = compliance;
            d.LastSyncUtc = syncHoursAgo < 0 ? (DateTime?)null : Now.AddHours(-syncHoursAgo);
            d.EnrolledUtc = Now.AddDays(-enrolledDaysAgo);
            d.Owner = MobileOwner.Company;
            d.Mode = p == MobilePlatform.Android ? MobileMode.AeFullyManaged : MobileMode.AppleAde;
            d.ReadUtc = Now;
            return d;
        }

        // 2 attention (non-compliant), 2 waiting (grace period, new), 2 not checked in, 3 healthy.
        public static MobileList List()
        {
            MobileList l = new MobileList();
            l.ReadUtc = Now;
            l.Devices.Add(Phone("1", "CON-IPH-0142", MobilePlatform.IOS, "iPhone 15", "Anna Hansen", "noncompliant", 2, 30));
            l.Devices.Add(Phone("2", "CON-AND-0031", MobilePlatform.Android, "Pixel 8", "Jonas Berg", "noncompliant", 5, 90));
            l.Devices.Add(Phone("3", "CON-IPD-0007", MobilePlatform.IPadOS, "iPad Air", null, "compliant", 0.5, 0.03));
            l.Devices.Add(Phone("4", "CON-AND-0044", MobilePlatform.Android, "Galaxy A54", "Maja Nielsen", "ingraceperiod", 3, 40));
            l.Devices.Add(Phone("5", "CON-IPH-0090", MobilePlatform.IOS, "iPhone 13", "Lars Dahl", "compliant", 24 * 9, 200));
            l.Devices.Add(Phone("6", "CON-AND-0012", MobilePlatform.Android, "Pixel 7", "Sofie Moller", "compliant", 24 * 21, 300));
            l.Devices.Add(Phone("7", "CON-IPH-0001", MobilePlatform.IOS, "iPhone 14", "Karen Winther", "compliant", 1, 120));
            l.Devices.Add(Phone("8", "CON-AND-0002", MobilePlatform.Android, "Galaxy S23", "Peter Holm", "compliant", 4, 120));
            l.Devices.Add(Phone("9", "CON-IPH-0003", MobilePlatform.IOS, "iPhone 15 Pro", "Ida Krogh", "compliant", 6, 120));
            return l;
        }

        public static MobileApp App(string name, MobileState s, uint? code)
        {
            MobileApp a = new MobileApp();
            a.AppId = "app-" + name;
            a.Name = name;
            a.Intent = MobileIntent.Required;
            a.State = s;
            a.Code = code;
            return a;
        }

        public static MobilePolicy Policy(string name, MobilePolicyKind kind, MobilePolicyState s, string setting)
        {
            MobilePolicy p = new MobilePolicy();
            p.Id = "pol-" + name;
            p.Name = name;
            p.Kind = kind;
            p.State = s;
            if (setting != null)
            {
                MobileSetting st = new MobileSetting();
                st.Name = setting;
                st.State = s;
                st.Code = "0x87D1FDE8";
                st.Text = "needs a supervised device";
                p.Settings.Add(st);
            }
            return p;
        }

        public sealed class Source : IMobileSource
        {
            public MobileList Answer = List();
            public readonly List<string> Read = new List<string>();
            public Func<MobileDevice, MobileDetail> Detail;
            public bool Throws;

            public MobileList ReadList()
            {
                if (Throws) throw new InvalidOperationException("boom");
                return Answer;
            }

            public MobileDetail ReadDetail(MobileDevice d)
            {
                Read.Add(d.Id);
                if (Detail != null) return Detail(d);
                MobileDetail x = new MobileDetail();
                x.Device = d;
                x.ReadUtc = Now;
                return x;
            }
        }
    }
}
