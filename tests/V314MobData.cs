namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;

    // Made-up answers (Contoso) for the 3.1.4 Mobile tests: a scripted Microsoft Graph with a clock that the test moves, so
    // nothing here sleeps and nothing depends on the time of day.
    public sealed class V314MobData
    {
        public static readonly DateTime Start = new DateTime(2026, 12, 21, 14, 0, 0, DateTimeKind.Utc);
        public const string User = "00000000-0000-0000-0000-0000000000b1";
        public const string Report = "/getConfigurationPoliciesReportForDevice", Apps = "/mobileAppIntentAndStates", Compliance = "/deviceCompliancePolicyStates", Profiles = "/deviceConfigurationStates";

        public readonly V310FakeGraph Graph = new V310FakeGraph();
        public readonly GraphMobileSource Source;
        public readonly MobileReader Reader;
        public DateTime Clock = Start;
        // How long each call takes on the made-up clock.
        public int CallMs;
        // Calls whose address has one of these words are told to wait this many seconds, every time.
        public readonly Dictionary<string, int> WaitFor = new Dictionary<string, int>();
        // The same, but only the next time.
        public readonly Dictionary<string, int> WaitOnce = new Dictionary<string, int>();
        // The addresses asked, in order: inner calls of a batch and calls sent alone (not the batch itself).
        public readonly List<string> Asked = new List<string>();
        // The bodies of the profiles reports asked for.
        public readonly List<string> Reports = new List<string>();

        public V314MobData()
        {
            Graph.OnGet = delegate (string url) { Before(url); return Answer(url); };
            Graph.OnPost = delegate (string url, string body) { Reports.Add(body ?? ""); Before(url); return Table(1, "p9|Contoso catalog baseline|2"); };
            Source = new GraphMobileSource(Graph);
            Source.Clock = delegate { return Clock; };
            Reader = new MobileReader(Source);
            Reader.Manual = true;
            Reader.Clock = delegate { return Clock; };
        }

        // True: the connection is gone, and every call fails the way a lost connection does.
        public bool Down;

        void Before(string url)
        {
            Asked.Add(url);
            Clock = Clock.AddMilliseconds(CallMs);
            if (Down) throw new GraphException("Could not reach graph.microsoft.com: the operation has timed out.");
            foreach (KeyValuePair<string, int> k in WaitFor) if (url.Contains(k.Key)) throw V310FakeGraph.Wait(Clock.AddSeconds(k.Value), k.Value);
            foreach (KeyValuePair<string, int> k in new Dictionary<string, int>(WaitOnce))
            {
                if (!url.Contains(k.Key)) continue;
                WaitOnce.Remove(k.Key);
                throw V310FakeGraph.Wait(Clock.AddSeconds(k.Value), k.Value);
            }
        }

        static Dictionary<string, object> Answer(string url)
        {
            if (url.Contains(Apps + "/"))
            {
                string id = url.Substring(url.LastIndexOf('/') + 1);
                return (Dictionary<string, object>)ImeJson.Parse("{\"managedDeviceIdentifier\":\"" + id + "\",\"mobileAppList\":[{\"applicationId\":\"a1\",\"displayName\":\"Contoso Mail\",\"mobileAppIntent\":\"requiredInstall\",\"installState\":\"installed\"},{\"applicationId\":\"a2\",\"displayName\":\"Contoso Notes\",\"mobileAppIntent\":\"requiredInstall\",\"installState\":\"installed\"}]}");
            }
            if (url.Contains(Compliance)) return (Dictionary<string, object>)ImeJson.Parse("{\"value\":[{\"id\":\"c1\",\"displayName\":\"Contoso iOS compliance\",\"state\":\"compliant\"}]}");
            if (url.Contains(Profiles)) return (Dictionary<string, object>)ImeJson.Parse("{\"value\":[{\"id\":\"p1\",\"displayName\":\"Contoso iOS Wi-Fi\",\"state\":\"compliant\"}]}");
            return SetupJson.Obj("value", new List<object>());
        }

        // A table with the rows "id|name|status".
        public static Dictionary<string, object> Table(long total, params string[] rows)
        {
            List<object> v = new List<object>();
            foreach (string r in rows)
            {
                string[] p = r.Split('|');
                v.Add(SetupJson.List(p[0], p[1], long.Parse(p[2]), "2026-12-21T09:00:00Z"));
            }
            Dictionary<string, object> d = SetupJson.Obj("Schema", SetupJson.List(SetupJson.Obj("Column", "PolicyId"), SetupJson.Obj("Column", "PolicyName"), SetupJson.Obj("Column", "PolicyStatus"), SetupJson.Obj("Column", "PspdpuLastModifiedTimeUtc")), "Values", v);
            d["TotalRowCount"] = total;
            return d;
        }

        // A phone that has an enrolment profile in the list, so the batch of a phone holds three calls.
        public static MobileDevice Phone(string id, string name)
        {
            MobileDevice d = new MobileDevice();
            d.Id = "00000000-0000-0000-0000-000000000" + id;
            d.Name = name; d.UserId = User; d.Platform = MobilePlatform.IOS; d.Compliance = "compliant"; d.Profile = "Contoso iPhone ADE";
            d.Model = "iPhone 15"; d.OsVersion = "18.2"; d.UserName = "Anna Hansen"; d.Upn = "anna.hansen@contoso.com";
            d.EnrolledUtc = Start.AddDays(-90); d.LastSyncUtc = Start.AddHours(-1);
            return d;
        }

        public int Count(string part)
        {
            return Asked.FindAll(delegate (string u) { return u.Contains(part); }).Count;
        }

        // How often the phone with this id was asked for anything.
        public int CountFor(MobileDevice d)
        {
            return Asked.FindAll(delegate (string u) { return u.Contains(d.Id); }).Count + Reports.FindAll(delegate (string b) { return b.Contains(d.Id); }).Count;
        }

        // A page model that holds these phones.
        public static MobileViewModel Model(DateTime now, params MobileDevice[] phones)
        {
            MobileViewModel m = new MobileViewModel(null);
            m.Local = delegate (DateTime utc) { return utc; };
            MobileList l = new MobileList();
            l.ReadUtc = now;
            l.Devices.AddRange(phones);
            m.SetList(l, now);
            return m;
        }

        public static MobileSection Section(MobileDetailView v, string key)
        {
            return v.Sections.Find(delegate (MobileSection s) { return s.Key == key; });
        }
    }
}
