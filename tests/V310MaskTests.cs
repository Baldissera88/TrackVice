namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.Text.RegularExpressions;

    // The demo holds made-up data only: no real-looking tenant ID or GUID, and no e-mail outside the made-up domains.
    public static class V310MaskTests
    {
        static readonly Regex Guid = new Regex("[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}");
        static readonly Regex Mail = new Regex("[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\\.[A-Za-z]{2,}");
        static readonly string[] Domains = { "contoso.com", "fabrikam.com", "northwind.com", "adatum.com", "woodgrove.com" };

        public static void Run()
        {
            MobileDemo d = MobileDemo.Get(new DateTime(2026, 12, 20, 10, 0, 0, DateTimeKind.Utc));
            List<string> all = Texts(d);
            T.Check(all.Count > 1000, "mask: the demo text was collected");
            int guids = 0, mails = 0, badGuid = 0, badMail = 0;
            foreach (string s in all)
            {
                foreach (Match m in Guid.Matches(s)) { guids++; if (!m.Value.StartsWith("c0ffee", StringComparison.Ordinal)) badGuid++; }
                foreach (Match m in Mail.Matches(s))
                {
                    mails++;
                    string host = m.Value.Substring(m.Value.IndexOf('@') + 1).ToLowerInvariant();
                    if (Array.IndexOf(Domains, host) < 0) badMail++;
                }
            }
            T.Check(guids > 100, "mask: there are IDs to check");
            T.Eq(0, badGuid, "mask: every ID is built from the fixed seed prefix");
            T.Check(mails > 100, "mask: there are e-mail addresses to check");
            T.Eq(0, badMail, "mask: every e-mail address is in a made-up domain");
            T.Check(!all.Exists(delegate (string s) { return s.IndexOf("Daniel", StringComparison.OrdinalIgnoreCase) >= 0 || s.IndexOf("Baldissera", StringComparison.OrdinalIgnoreCase) >= 0 || s.IndexOf("Mansoft", StringComparison.OrdinalIgnoreCase) >= 0; }), "mask: no real person or company name");
            T.Check(!all.Exists(delegate (string s) { return s.IndexOf("Solr", StringComparison.OrdinalIgnoreCase) >= 0 || s.IndexOf("Lundbeck", StringComparison.OrdinalIgnoreCase) >= 0; }), "mask: no real customer name");
            T.Check(d.Devices.TrueForAll(delegate (MobileDevice x) { return x.Serial.Contains("DEMO"); }), "mask: every serial says DEMO");
            T.Check(d.Devices.TrueForAll(delegate (MobileDevice x) { return x.Name.StartsWith("CON-", StringComparison.Ordinal); }), "mask: every device name starts with CON-");
        }

        static List<string> Texts(MobileDemo d)
        {
            List<string> l = new List<string>();
            foreach (MobileDevice x in d.Devices)
            {
                l.AddRange(new string[] { x.Id, x.Name, x.OsVersion, x.Model, x.Maker, x.Serial, x.UserId, x.Upn, x.UserName, x.Compliance, x.Profile });
                MobileDetail det = d.Details[x.Id];
                foreach (MobileApp a in det.Apps) l.AddRange(new string[] { a.AppId, a.Name, a.Kind, a.Detail });
                foreach (MobilePolicy p in det.Profiles) Policy(l, p);
                foreach (MobilePolicy p in det.Compliance) Policy(l, p);
                l.AddRange(det.Problems);
                MobileVerdict v = MobileJudge.Judge(x, det, d.NowUtc);
                l.Add(v.Reason);
                l.Add(v.Worst);
            }
            l.RemoveAll(delegate (string s) { return s == null; });
            MobileErrors.ForgetUnknown();
            return l;
        }

        static void Policy(List<string> l, MobilePolicy p)
        {
            l.Add(p.Id);
            l.Add(p.Name);
            foreach (MobileSetting s in p.Settings) { l.Add(s.Name); l.Add(s.Code); l.Add(s.Text); }
        }
    }
}
