namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;

    // The made-up phones of --demo mobile: Contoso, 150 devices (6 need attention, 3 wait, 10 have not checked in, 131 are healthy),
    // both platforms and every enrolment mode. Eight of those that have not checked in are silent for most of a year, and
    // Intune lists seven of them as not compliant: they are in Not checked in, not in Needs attention. Every time is counted back from one "now", so a picture made with the same "now"
    // is the same every time. IDs are built from fixed seeds and all start with c0ffee, so they cannot be mistaken for real ones.
    public sealed class MobileDemo
    {
        public const string Name = "mobile";
        public const string Domain = "contoso.com";

        public readonly List<MobileDevice> Devices = new List<MobileDevice>();
        public readonly Dictionary<string, MobileDetail> Details = new Dictionary<string, MobileDetail>();
        public DateTime NowUtc;

        public static bool Is(string demoName)
        {
            return demoName != null && demoName.Trim().Equals(Name, StringComparison.OrdinalIgnoreCase);
        }

        public static MobileDemo Get()
        {
            return Get(DateTime.UtcNow);
        }

        public static MobileDemo Get(DateTime nowUtc)
        {
            MobileDemo d = new MobileDemo();
            d.NowUtc = nowUtc;
            new MobileDemoBuilder(d).Build();
            return d;
        }

        public DemoMobileSource Source()
        {
            return new DemoMobileSource(this);
        }

        // One phone part by part, for pictures and tests (--select <state>):
        //   partwait     compliance and profiles are read, the apps wait for Microsoft Graph (read again in 3 minutes) and
        //                the Settings catalog profiles are still being read.
        //   partretried  the same, but the apps were told to wait a second time: the person reads again.
        //   partreading  compliance is there, the rest is being read.
        // full is what a whole read gave; it is not changed.
        public static MobileDetail PartState(MobileDetail full, string state, DateTime nowUtc)
        {
            if (full == null) return null;
            MobileDetail d = full.Copy();
            MobileParts ps = d.Parts;
            DateTime at = nowUtc.AddSeconds(-4);
            d.ReadUtc = at;
            d.Diag.Clear();
            d.Problems.Clear();
            foreach (MobilePart p in ps.All) { p.State = MobilePartState.Read; p.ReadUtc = at; p.Why = null; p.WaitUntilUtc = null; p.Retried = false; }
            Line(d, "Compliance", "GET", "/deviceManagement/managedDevices/x/deviceCompliancePolicyStates", 200, 3, 412, at, null);
            bool reading = state == "partreading";
            if (reading)
            {
                d.Profiles.Clear();
                Asked(ps.Profiles);
            }
            else Line(d, "Configuration profiles", "GET", "/deviceManagement/managedDevices/x/deviceConfigurationStates", 200, 3, 412, at, null);
            Asked(ps.Catalog);
            d.Apps.Clear();
            Asked(ps.Apps);
            if (reading) return d;
            DateTime until = nowUtc.AddMinutes(3);
            ps.Apps.State = MobilePartState.Waiting;
            ps.Apps.WaitUntilUtc = until;
            ps.Apps.Retried = state == "partretried";
            ps.Apps.Why = "App status not read: Microsoft Graph asked to wait. Reads again at " + until.ToLocalTime().ToString("HH:mm", CultureInfo.InvariantCulture) + ".";
            d.Problems.Add(ps.Apps.Why);
            d.WaitUntilUtc = until;
            Line(d, "Apps", "GET", "/users/x/mobileAppIntentAndStates/x", 429, 3, 412, at, until);
            return d;
        }

        static void Asked(MobilePart p)
        {
            p.State = MobilePartState.Reading;
            p.ReadUtc = DateTime.MinValue;
        }

        static void Line(MobileDetail d, string part, string method, string url, int status, int batch, long ms, DateTime at, DateTime? wait)
        {
            MobileDiagLine l = MobileDiag.Make(part, method, url.Replace("/x", "/" + Guid(1, 1)), status, status == 429 ? "TooManyRequests" : null, null, wait, GraphMobileSource.ScopeConfig);
            l.Batch = batch;
            l.Ms = ms;
            l.AtUtc = at;
            d.Diag.Add(l);
        }

        // A GUID from a fixed seed: kind says what it names (1 device, 2 user, 3 app, 4 policy), n numbers it.
        public static string Guid(int kind, int n)
        {
            return "c0ffee" + kind.ToString("x2", CultureInfo.InvariantCulture) + "-0000-4000-8000-" + n.ToString("x12", CultureInfo.InvariantCulture);
        }
    }

    // What the Mobile page reads from in the demo.
    public sealed class DemoMobileSource : IMobileSource
    {
        readonly MobileDemo data;
        // The time of a read. Null: the time the demo was made, so a test gets the same every time.
        public Func<DateTime> Clock;

        public DemoMobileSource(MobileDemo demo)
        {
            data = demo;
        }

        public MobileList ReadList()
        {
            MobileList l = new MobileList();
            l.Devices.AddRange(data.Devices);
            l.ReadUtc = Clock != null ? Clock() : data.NowUtc;
            return l;
        }

        public MobileDetail ReadDetail(MobileDevice device)
        {
            MobileDetail d;
            if (device != null && device.Id != null && data.Details.TryGetValue(device.Id, out d))
            {
                if (Clock != null) d.ReadUtc = Clock();
                return d;
            }
            MobileDetail none = new MobileDetail();
            none.Device = device;
            none.ReadUtc = data.NowUtc;
            none.Problems.Add("This device is not in the demo.");
            return none;
        }
    }

    sealed class MobileDemoBuilder
    {
        static readonly string[] First = { "Anna", "Jonas", "Maja", "Lars", "Sofie", "Mikkel", "Ida", "Emil", "Freja", "Oscar", "Laura", "Nikolaj", "Clara", "Magnus" };
        static readonly string[] Last = { "Hansen", "Berg", "Nielsen", "Jensen", "Pedersen", "Larsen", "Madsen", "Holm", "Dam", "Lund", "Friis", "Kjaer", "Moller", "Thorsen" };
        static readonly string[] AppleApps = { "Microsoft Outlook", "Microsoft Teams", "Microsoft Authenticator", "Company Portal", "Microsoft OneDrive", "Microsoft Edge", "Microsoft Word", "Microsoft Excel" };
        static readonly string[] AppleProfiles =
        {
            "Contoso iOS Wi-Fi", "Contoso iOS Email", "Contoso iOS Passcode", "Contoso iOS restrictions", "Contoso iOS VPN",
            "Contoso iOS Certificates", "Contoso iOS Home screen", "Contoso iOS Update policy", "Contoso iOS Defender"
        };
        static readonly string[] AndroidProfiles = { "Contoso Android Wi-Fi", "Contoso Android Passcode", "Contoso Android restrictions", "Contoso Android Email", "Contoso Android Certificates" };

        readonly MobileDemo demo;
        readonly DateTime now;
        int device, app, policy;

        public MobileDemoBuilder(MobileDemo d)
        {
            demo = d;
            now = d.NowUtc;
        }

        public void Build()
        {
            // 6 need attention.
            MobileDevice d = Add("CON-IPH-0142", MobilePlatform.IOS, "iPhone 15", "Apple", "18.2", MobileMode.AppleAde, 0, MobileOwner.Company, true, "Contoso iPhone ADE", Days(12), Hours(2), "compliant");
            MobileDetail x = Detail(d, 8, 9, 2);
            Set(x, "Microsoft Outlook", MobileState.Failed, 0x87D11388u, null, Hours(2));
            Set(x, "Microsoft Teams", MobileState.Pending, null, null, Hours(2));

            d = Add("CON-AND-0031", MobilePlatform.Android, "Pixel 8", "Google", "15", MobileMode.AeFullyManaged, 1, MobileOwner.Company, null, "Contoso Android fully managed", Days(80), Hours(5), "noncompliant");
            x = Detail(d, 8, 5, 2);
            Policy(x.Compliance[0], MobilePolicyState.NotCompliant, "Minimum OS version", null, null, Days(2));

            d = Add("CON-IPH-0066", MobilePlatform.IOS, "iPhone 13", "Apple", "17.6", MobileMode.AppleDeviceEnrollment, 2, MobileOwner.Company, false, "Contoso iPhone Company Portal", Days(140), Hours(1), "compliant");
            x = Detail(d, 8, 9, 2);
            Policy(x.Profiles[3], MobilePolicyState.Error, "Block App Store", "0x87D1FDE8", "Needs a supervised device.", Days(1));

            d = Add("CON-AND-0112", MobilePlatform.Android, "Galaxy S24", "Samsung", "14", MobileMode.AeWorkProfileCorporate, 3, MobileOwner.Company, null, "Contoso Android corporate work profile", Days(45), Hours(3), "compliant");
            x = Detail(d, 8, 5, 2);
            Set(x, "Microsoft Teams", MobileState.Failed, null, "appNotAvailableForDevice", Days(3));

            d = Add("CON-IPD-0003", MobilePlatform.IPadOS, "iPad (10th gen)", "Apple", "18.1", MobileMode.AppleAde, -1, MobileOwner.Company, true, "Contoso iPad ADE", Days(200), Hours(8), "compliant");
            x = Detail(d, 8, 9, 2);
            Set(x, "Company Portal", MobileState.Failed, 0x87D1313Cu, null, Hours(30));

            d = Add("CON-AND-0208", MobilePlatform.Android, "Galaxy XCover6 Pro", "Samsung", "13", MobileMode.AeWorkProfilePersonal, 4, MobileOwner.Personal, null, "", Days(20), Hours(6), "conflict");
            x = Detail(d, 8, 5, 2);
            Policy(x.Compliance[0], MobilePolicyState.Conflict, "Password complexity", null, null, Days(4));

            // 3 wait.
            d = Add("CON-IPD-0007", MobilePlatform.IPadOS, "iPad Air", "Apple", "18.1", MobileMode.AppleAde, -1, MobileOwner.Company, true, "Contoso iPad ADE", Mins(40), Mins(5), "unknown");
            x = Detail(d, 8, 9, 2);
            Set(x, "Microsoft Outlook", MobileState.Pending, null, null, Mins(35));
            Set(x, "Microsoft Teams", MobileState.Pending, null, null, Mins(35));

            d = Add("CON-AND-0215", MobilePlatform.Android, "Pixel 7", "Google", "14", MobileMode.AeDedicated, -1, MobileOwner.Company, null, "Contoso Android dedicated", Hours(3), Mins(20), "unknown");
            x = Detail(d, 7, 4, 2);
            Set(x, "Microsoft Edge", MobileState.Pending, null, null, Hours(3));
            Policy(x.Profiles[3], MobilePolicyState.Pending, null, null, null, Hours(3));

            d = Add("CON-IPH-0150", MobilePlatform.IOS, "iPhone 14", "Apple", "17.7", MobileMode.AppleUserEnrollment, 5, MobileOwner.Personal, false, "", Days(12), Hours(4), "inGracePeriod");
            x = Detail(d, 8, 4, 2);
            Policy(x.Compliance[0], MobilePolicyState.Pending, null, null, null, Days(1));

            // 2 have not checked in.
            d = Add("CON-AND-0019", MobilePlatform.Android, "Pixel 7", "Google", "13", MobileMode.AndroidDeviceAdmin, 6, MobileOwner.Company, null, "", Days(500), Days(9), "compliant");
            Detail(d, 8, 5, 2);
            d = Add("CON-IPH-0088", MobilePlatform.IOS, "iPhone 12", "Apple", "17.4", MobileMode.AppleDeviceEnrollment, 7, MobileOwner.Company, true, "Contoso iPhone Company Portal", Days(600), Days(21), "compliant");
            Detail(d, 8, 9, 2);

            // 8 are silent for most of a year: phones in a drawer. Intune lists seven of them as not compliant, because a phone
            // that does not check in for 30 days stops being compliant. They are in Not checked in.
            int[] silentDays = { 290, 301, 312, 318, 325, 331, 337, 45 };
            for (int i = 0; i < silentDays.Length; i++)
            {
                bool ios = i % 3 == 1;
                string name = (ios ? "CON-IPH-" : "CON-AND-") + (40 + i * 3).ToString("0000", CultureInfo.InvariantCulture);
                d = Add(name, ios ? MobilePlatform.IOS : MobilePlatform.Android, ios ? "iPhone 11" : (i % 2 == 0 ? "Galaxy A52" : "Pixel 6"), ios ? "Apple" : (i % 2 == 0 ? "Samsung" : "Google"),
                    ios ? "16.7" : "13", ios ? MobileMode.AppleDeviceEnrollment : MobileMode.AeFullyManaged, 8 + i, MobileOwner.Company, ios ? (bool?)false : null, "",
                    Days(silentDays[i] + 400), Days(silentDays[i]), i == 7 ? "compliant" : "noncompliant");
                x = Detail(d, 8, ios ? 9 : 5, 2);
                if (i != 7) Policy(x.Compliance[0], MobilePolicyState.NotCompliant, "Is active", null, null, Days(silentDays[i] - 30));
            }

            // 131 are healthy: 83 Android, 48 Apple (6 of them iPads).
            MobileMode[] android = { MobileMode.AeFullyManaged, MobileMode.AeWorkProfileCorporate, MobileMode.AeWorkProfilePersonal, MobileMode.AeDedicated, MobileMode.AndroidDeviceAdmin };
            string[] androidModel = { "Pixel 8", "Galaxy S24", "Galaxy XCover6 Pro", "Pixel 7" };
            string[] androidMaker = { "Google", "Samsung", "Samsung", "Google" };
            MobileMode[] apple = { MobileMode.AppleAde, MobileMode.AppleDeviceEnrollment, MobileMode.AppleUserEnrollment };
            for (int i = 0; i < 131; i++)
            {
                int n = 300 + i;
                int u = (i * 5 + 3) % 14 + (i / 14) % 3 * 14;
                long minutes = 5 + (i % 23) * 31;
                int days = 30 + (i * 7) % 380;
                if (i < 83)
                {
                    MobileMode m = android[i % 5];
                    MobileOwner o = m == MobileMode.AeWorkProfilePersonal ? MobileOwner.Personal : MobileOwner.Company;
                    d = Add("CON-AND-" + n.ToString("0000", CultureInfo.InvariantCulture), MobilePlatform.Android, androidModel[i % 4], androidMaker[i % 4], i % 3 == 0 ? "14" : "15", m,
                        m == MobileMode.AeDedicated ? -1 : u, o, null, m == MobileMode.AeFullyManaged ? "Contoso Android fully managed" : "", Days(days), Mins(minutes), "compliant");
                    Detail(d, 8, 5, 2);
                }
                else
                {
                    int j = i - 83;
                    bool pad = j % 8 == 7;
                    MobileMode m = apple[j % 3];
                    MobileOwner o = m == MobileMode.AppleUserEnrollment ? MobileOwner.Personal : MobileOwner.Company;
                    string prefix = pad ? "CON-IPD-" : "CON-IPH-";
                    d = Add(prefix + n.ToString("0000", CultureInfo.InvariantCulture), pad ? MobilePlatform.IPadOS : MobilePlatform.IOS, pad ? "iPad Air" : (j % 2 == 0 ? "iPhone 15" : "iPhone 14"), "Apple",
                        j % 4 == 0 ? "17.7" : "18.2", m, pad && m == MobileMode.AppleAde ? -1 : u, o, m == MobileMode.AppleUserEnrollment ? (bool?)null : true,
                        m == MobileMode.AppleAde ? "Contoso iPhone ADE" : "", Days(days), Mins(minutes), "compliant");
                    Detail(d, 8, 9, 2);
                }
            }
        }

        DateTime Mins(long m) { return now.AddMinutes(-m); }
        DateTime Hours(long h) { return now.AddHours(-h); }
        DateTime Days(long d) { return now.AddDays(-d); }

        // user < 0: no user.
        MobileDevice Add(string name, MobilePlatform p, string model, string maker, string os, MobileMode mode, int user, MobileOwner owner, bool? supervised, string profile, DateTime enrolled, DateTime last, string compliance)
        {
            device++;
            MobileDevice d = new MobileDevice();
            d.Id = MobileDemo.Guid(1, device);
            d.Name = name;
            d.Platform = p;
            d.OsVersion = os;
            d.Model = model;
            d.Maker = maker;
            d.Serial = (p == MobilePlatform.Android ? "R5CTDEMO" : "F2LXDEMO") + device.ToString("0000", CultureInfo.InvariantCulture);
            if (user >= 0)
            {
                string f = First[user % First.Length], l = Last[(user / First.Length + user) % Last.Length];
                d.UserId = MobileDemo.Guid(2, user + 1);
                d.UserName = f + " " + l;
                d.Upn = (f + "." + l).ToLowerInvariant() + "@" + MobileDemo.Domain;
            }
            d.Owner = owner;
            d.EnrolledUtc = enrolled;
            d.LastSyncUtc = last;
            d.Compliance = compliance;
            d.Mode = mode;
            d.Profile = profile.Length == 0 ? null : profile;
            d.Supervised = supervised;
            d.ReadUtc = now;
            demo.Devices.Add(d);
            return d;
        }

        // Every part fine: apps required and installed, profiles ok, two compliance policies ok.
        MobileDetail Detail(MobileDevice d, int apps, int profiles, int compliance)
        {
            MobileDetail x = new MobileDetail();
            x.Device = d;
            x.ReadUtc = now;
            string kind = d.Platform == MobilePlatform.Android ? "Managed Google Play app" : "iOS store app";
            for (int i = 0; i < apps && i < AppleApps.Length; i++)
            {
                app++;
                MobileApp a = new MobileApp();
                a.AppId = MobileDemo.Guid(3, app);
                a.Name = AppleApps[i];
                a.Kind = i < 2 ? "Microsoft 365 app" : kind;
                a.Intent = MobileIntent.Required;
                a.State = MobileState.Installed;
                a.LastUtc = d.LastSyncUtc;
                x.Apps.Add(a);
            }
            bool apple = d.Platform != MobilePlatform.Android;
            string[] names = apple ? AppleProfiles : AndroidProfiles;
            for (int i = 0; i < profiles && i < names.Length; i++) x.Profiles.Add(NewPolicy(names[i], MobilePolicyKind.Profile, d.LastSyncUtc));
            string[] comp = apple ? new string[] { "Contoso iOS compliance", "Contoso jailbreak check" } : new string[] { "Contoso Android compliance", "Contoso Play Integrity" };
            for (int i = 0; i < compliance && i < comp.Length; i++) x.Compliance.Add(NewPolicy(comp[i], MobilePolicyKind.Compliance, d.LastSyncUtc));
            demo.Details[d.Id] = x;
            return x;
        }

        MobilePolicy NewPolicy(string name, MobilePolicyKind kind, DateTime? last)
        {
            policy++;
            MobilePolicy p = new MobilePolicy();
            p.Id = MobileDemo.Guid(4, policy);
            p.Name = name;
            p.Kind = kind;
            p.State = MobilePolicyState.Ok;
            p.LastUtc = last;
            return p;
        }

        void Set(MobileDetail x, string name, MobileState state, uint? code, string detail, DateTime when)
        {
            foreach (MobileApp a in x.Apps)
            {
                if (a.Name != name) continue;
                a.State = state;
                a.Code = code;
                a.Detail = detail;
                a.LastUtc = when;
                return;
            }
        }

        // A policy goes wrong. setting is the setting to blame, or null.
        void Policy(MobilePolicy p, MobilePolicyState state, string setting, string code, string text, DateTime when)
        {
            p.State = state;
            p.LastUtc = when;
            if (setting == null) return;
            MobileSetting s = new MobileSetting();
            s.Name = setting;
            s.State = state;
            s.Code = code;
            s.Text = text;
            p.Settings.Add(s);
        }
    }
}
