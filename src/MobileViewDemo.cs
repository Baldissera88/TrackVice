namespace TrackVice
{
    using System;
    using System.Collections.Generic;

    // SEAM: a small set of made-up phones (Contoso) for the pictures of the Mobile page, until the demo of package B is wired
    // in MobileSeam.DemoSource. A phone with a failing app or profile is also listed as not compliant, because the page reads the
    // details ahead only for the phones that the list already puts under Waiting or Needs attention. No real names, tenants or serials.
    public sealed class MobileViewDemo : IMobileSource
    {
        readonly DateTime now;
        readonly List<MobileDevice> devices = new List<MobileDevice>();
        readonly Dictionary<string, MobileDetail> details = new Dictionary<string, MobileDetail>();

        public MobileViewDemo() : this(DateTime.UtcNow) { }

        public MobileViewDemo(DateTime nowUtc)
        {
            now = nowUtc;
            Build();
        }

        MobileDevice Add(string name, MobilePlatform p, string model, string os, string user, MobileMode mode, MobileOwner owner, string compliance, double syncMinutesAgo, double enrolledMinutesAgo, string profile)
        {
            MobileDevice d = new MobileDevice();
            int n = devices.Count + 1;
            d.Id = "00000000-0000-4000-8000-" + (100000000000L + n).ToString();
            d.Name = name;
            d.Platform = p;
            d.Model = model;
            d.Maker = p == MobilePlatform.Android ? (model.StartsWith("Pixel", StringComparison.Ordinal) ? "Google" : "Samsung") : "Apple";
            d.OsVersion = os;
            d.UserName = user;
            d.Upn = user == null ? null : user.ToLowerInvariant().Replace(' ', '.').Replace("\u00f8", "o").Replace("\u00e6", "ae") + "@contoso.com";
            d.UserId = user == null ? null : "00000000-0000-4000-9000-" + (200000000000L + n).ToString();
            d.Serial = (p == MobilePlatform.Android ? "R5CT" : "F2LX") + "DEMO" + n.ToString("0000");
            d.Owner = owner;
            d.Mode = mode;
            d.Compliance = compliance;
            d.Profile = profile;
            d.Supervised = p == MobilePlatform.Android ? (bool?)null : mode == MobileMode.AppleAde;
            d.LastSyncUtc = syncMinutesAgo < 0 ? (DateTime?)null : now.AddMinutes(-syncMinutesAgo);
            d.EnrolledUtc = now.AddMinutes(-enrolledMinutesAgo);
            d.ReadUtc = now;
            devices.Add(d);
            MobileDetail x = new MobileDetail();
            x.Device = d;
            x.ReadUtc = now;
            details[d.Id] = x;
            // The apps and profiles most phones have.
            x.Apps.Add(App("Microsoft Outlook", MobileState.Installed, null, null));
            x.Apps.Add(App("Microsoft Teams", MobileState.Installed, null, null));
            x.Apps.Add(App("Microsoft Authenticator", MobileState.Installed, null, null));
            x.Apps.Add(App(p == MobilePlatform.Android ? "Intune Company Portal" : "Company Portal", MobileState.Installed, null, null));
            x.Profiles.Add(Pol("Contoso Wi-Fi", MobilePolicyKind.Profile, MobilePolicyState.Ok, null, null, null));
            x.Profiles.Add(Pol("Contoso VPN", MobilePolicyKind.Profile, MobilePolicyState.Ok, null, null, null));
            x.Profiles.Add(Pol(p == MobilePlatform.Android ? "Contoso Android restrictions" : "Contoso iOS restrictions", MobilePolicyKind.Profile, MobilePolicyState.Ok, null, null, null));
            x.Compliance.Add(Pol("Contoso " + (p == MobilePlatform.Android ? "Android" : "iOS") + " baseline", MobilePolicyKind.Compliance, MobilePolicyState.Ok, null, null, null));
            return d;
        }

        static MobileApp App(string name, MobileState s, uint? code, string detail)
        {
            MobileApp a = new MobileApp();
            a.AppId = "00000000-0000-4000-a000-" + (300000000000L + Math.Abs(name.GetHashCode() % 1000000)).ToString();
            a.Name = name;
            a.Intent = MobileIntent.Required;
            a.State = s;
            a.Code = code;
            a.Detail = detail;
            return a;
        }

        static MobilePolicy Pol(string name, MobilePolicyKind kind, MobilePolicyState s, string setting, string code, string text)
        {
            MobilePolicy p = new MobilePolicy();
            p.Id = "00000000-0000-4000-b000-" + (400000000000L + Math.Abs(name.GetHashCode() % 1000000)).ToString();
            p.Name = name;
            p.Kind = kind;
            p.State = s;
            if (setting != null)
            {
                MobileSetting st = new MobileSetting();
                st.Name = setting;
                st.State = s;
                st.Code = code;
                st.Text = text;
                p.Settings.Add(st);
            }
            return p;
        }

        void Set(MobileDevice d, MobileApp replace, MobilePolicy policy)
        {
            MobileDetail x = details[d.Id];
            if (replace != null)
            {
                int at = x.Apps.FindIndex(delegate (MobileApp a) { return a.Name == replace.Name; });
                if (at >= 0) x.Apps[at] = replace; else x.Apps.Add(replace);
            }
            if (policy != null)
            {
                List<MobilePolicy> l = policy.Kind == MobilePolicyKind.Compliance ? x.Compliance : x.Profiles;
                int at = l.FindIndex(delegate (MobilePolicy p) { return p.Name == policy.Name; });
                if (at >= 0) l[at] = policy; else l.Add(policy);
            }
        }

        void Build()
        {
            MobilePlatform A = MobilePlatform.Android, I = MobilePlatform.IOS, P = MobilePlatform.IPadOS;
            MobileOwner C = MobileOwner.Company, B = MobileOwner.Personal;
            // Needs attention.
            MobileDevice d = Add("CON-IPH-0142", I, "iPhone 15", "18.2", "Anna Hansen", MobileMode.AppleAde, C, "noncompliant", 120, 60 * 24 * 12, "Contoso iPhone ADE");
            Set(d, App("Microsoft Outlook", MobileState.Failed, 0x87D11388u, null), null);
            Set(d, App("Microsoft Teams", MobileState.Pending, null, null), null);
            d = Add("CON-AND-0031", A, "Pixel 8", "15", "Jonas Berg", MobileMode.AeFullyManaged, C, "noncompliant", 300, 60 * 24 * 90, "Contoso Fully managed");
            Set(d, null, Pol("Contoso Android baseline", MobilePolicyKind.Compliance, MobilePolicyState.NotCompliant, "Minimum OS version", null, "needs Android 15 or later"));
            d = Add("CON-IPH-0077", I, "iPhone 14", "17.6", "Maja Nielsen", MobileMode.AppleAde, C, "error", 60 * 6, 60 * 24 * 40, "Contoso iPhone ADE");
            Set(d, null, Pol("Contoso iOS restrictions", MobilePolicyKind.Profile, MobilePolicyState.Error, "Block App Store", "0x87D1FDE8", "needs a supervised device"));
            d = Add("CON-AND-0058", A, "Galaxy S23", "14", "Lars Dahl", MobileMode.AeWorkProfileCorporate, C, "noncompliant", 60 * 3, 60 * 24 * 60, null);
            Set(d, App("Contoso Expenses", MobileState.Failed, null, "The app is not available in the country of the device"), null);
            d = Add("CON-IPD-0019", P, "iPad (10th generation)", "18.1", null, MobileMode.AppleAde, C, "conflict", 60 * 8, 60 * 24 * 25, "Contoso iPad shared");
            Set(d, null, Pol("Contoso iPad passcode", MobilePolicyKind.Profile, MobilePolicyState.Conflict, "Passcode length", null, "two profiles disagree"));
            d = Add("CON-AND-0063", A, "Pixel 7a", "14", "Sofie Moller", MobileMode.AeWorkProfilePersonal, B, "noncompliant", 60 * 11, 60 * 24 * 70, null);
            d.Serial = null;
            Set(d, null, Pol("Contoso Android baseline", MobilePolicyKind.Compliance, MobilePolicyState.NotCompliant, "Device encryption", null, "storage is not encrypted"));
            // Waiting.
            d = Add("CON-IPD-0007", P, "iPad Air", "18.1", null, MobileMode.AppleAde, C, "compliant", 20, 40, "Contoso iPad shared");
            Set(d, App("Microsoft Teams", MobileState.Pending, null, null), null);
            Set(d, App("Microsoft Outlook", MobileState.Pending, null, null), null);
            d = Add("CON-AND-0044", A, "Galaxy A54", "14", "Karen Winther", MobileMode.AeDedicated, C, "ingraceperiod", 60 * 2, 60 * 24 * 14, "Contoso Dedicated");
            d = Add("CON-IPH-0150", I, "iPhone 15 Pro", "18.2", "Peter Holm", MobileMode.AppleDeviceEnrollment, C, "compliant", 25, 60 * 3, null);
            Set(d, App("Microsoft Authenticator", MobileState.Pending, null, null), null);
            // Not checked in.
            Add("CON-IPH-0090", I, "iPhone 13", "17.4", "Ida Krogh", MobileMode.AppleAde, C, "compliant", 60 * 24 * 9, 60 * 24 * 200, "Contoso iPhone ADE");
            Add("CON-AND-0012", A, "Pixel 7", "13", "Mikkel Bruun", MobileMode.AndroidDeviceAdmin, C, "compliant", 60 * 24 * 21, 60 * 24 * 400, null);
            // Healthy.
            string[] users = { "Emil Sand", "Freja Lund", "Oskar Dam", "Clara Vind", "Viktor Rask", "Nanna Fog", "Tobias Holt", "Alma Bro", "Noah Vester", "Liva Strand" };
            string[] models = { "iPhone 15", "Pixel 8", "iPhone 14", "Galaxy S24", "iPhone 15 Pro", "Pixel 8a", "iPhone 13", "Galaxy A55", "iPad Air", "iPhone 12" };
            MobileMode[] modes = { MobileMode.AppleAde, MobileMode.AeFullyManaged, MobileMode.AppleUserEnrollment, MobileMode.AeWorkProfileCorporate, MobileMode.AppleAde, MobileMode.AeFullyManaged, MobileMode.AppleDeviceEnrollment, MobileMode.AeDedicated, MobileMode.AppleAde, MobileMode.AppleUserEnrollment };
            for (int i = 0; i < users.Length; i++)
            {
                MobilePlatform p = models[i].StartsWith("iPad", StringComparison.Ordinal) ? P : models[i].StartsWith("iPhone", StringComparison.Ordinal) ? I : A;
                MobileOwner o = modes[i] == MobileMode.AppleUserEnrollment ? B : C;
                Add("CON-" + (p == A ? "AND" : p == P ? "IPD" : "IPH") + "-" + (200 + i * 7).ToString("0000"), p, models[i], p == A ? "15" : "18.2", users[i], modes[i], o, "compliant", 30 + i * 47, 60 * 24 * (50 + i * 13), null);
            }
        }

        public MobileList ReadList()
        {
            MobileList l = new MobileList();
            l.ReadUtc = now;
            l.Devices.AddRange(devices);
            return l;
        }

        public MobileDetail ReadDetail(MobileDevice device)
        {
            MobileDetail d;
            if (device != null && device.Id != null && details.TryGetValue(device.Id, out d)) return d;
            MobileDetail none = new MobileDetail();
            none.Device = device;
            none.ReadUtc = now;
            return none;
        }
    }
}
