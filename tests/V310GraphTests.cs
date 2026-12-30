namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;

    // 3.1.0 Mobile, package A: reading the phone list and one phone from Graph, with synthetic fixtures (tests/fixtures/mobile).
    public static class V310GraphTests
    {
        const string Dev = V310FakeGraph.Beta + "/deviceManagement/managedDevices";
        static readonly DateTime Now = new DateTime(2026, 12, 20, 12, 30, 0, DateTimeKind.Utc);

        public static void Run()
        {
            ListPaging();
            ListFields();
            ListOdd();
            ListRefused();
            ListScopes();
            ListThrottled();
            ListShapes();
            ListFallbacks();
            ListCap();
            Modes();
            DetailFull();
            DetailPolicies();
            DetailPartsFail();
            DetailApps();
            DetailBatch();
            DetailNames();
            Parsers();
        }

        static GraphMobileSource Source(V310FakeGraph g)
        {
            GraphMobileSource s = new GraphMobileSource(g);
            s.Clock = delegate { return Now; };
            return s;
        }

        static V310FakeGraph TwoPages()
        {
            V310FakeGraph g = new V310FakeGraph();
            g.OnGet = delegate (string url)
            {
                if (url.Contains("PAGE2")) return V310FakeGraph.Json("devices-page2.json");
                return V310FakeGraph.Json("devices-page1.json");
            };
            return g;
        }

        static MobileDevice Find(MobileList l, string name)
        {
            foreach (MobileDevice d in l.Devices) if (d.Name == name) return d;
            return null;
        }

        static void ListPaging()
        {
            V310FakeGraph g = TwoPages();
            MobileList l = Source(g).ReadList();
            T.Eq(5, l.Devices.Count, "list: both pages are read");
            T.Eq(2, g.Gets.Count, "list: two reads for two pages");
            T.Check(g.Gets[0].Contains("$filter=") && g.Gets[0].Contains("operatingSystem%20eq%20%27iPadOS%27"), "list: filter for the three systems");
            T.Check(g.Gets[0].Contains("$top=999") && g.Gets[0].Contains("$select=id,deviceName"), "list: top and select");
            T.Check(g.Gets[0].StartsWith(Dev, StringComparison.Ordinal), "list: the beta managedDevices call");
            T.Check(l.Problems.Count == 0 && !l.Partial && !l.Throttled && !l.NoRole && !l.NeedsScope, "list: a clean read has no problems");
            T.Eq(Now, l.ReadUtc, "list: read time");
            T.Check(GraphMobileSource.ProbeUrl().Contains("$top=1"), "probe: one phone");
        }

        static void ListFields()
        {
            MobileList l = Source(TwoPages()).ReadList();
            MobileDevice a = Find(l, "CON-IPH-0142");
            T.Check(a != null && a.Platform == MobilePlatform.IOS && a.OsVersion == "18.2", "device: iPhone and OS version");
            T.Check(a.Upn == "anna.hansen@contoso.com" && a.UserName == "Anna Hansen" && a.Serial == "F2LXDEMO0001", "device: user and serial");
            T.Check(a.Owner == MobileOwner.Company && a.Mode == MobileMode.AppleAde && a.Profile == "Contoso iPhone ADE", "device: owner, mode, enrolment profile");
            T.Check(a.Supervised == true && a.Compliance == "compliant", "device: supervised and compliance as written");
            T.Eq(new DateTime(2026, 12, 20, 12, 2, 11, DateTimeKind.Utc), a.LastSyncUtc.Value, "device: last check-in");
            T.Eq(Now, a.ReadUtc, "device: read time");
            MobileDevice p = Find(l, "CON-AND-0031");
            T.Check(p.Mode == MobileMode.AeFullyManaged && p.Supervised == null && p.Profile == "", "device: Android fully managed, no supervision said");
            MobileDevice i = Find(l, "CON-IPD-0007");
            T.Check(i.Platform == MobilePlatform.IPadOS && i.UserId == "" && i.Upn == "" && i.Mode == MobileMode.AppleAde, "device: iPad without user");
            MobileDevice f = Find(l, "FAB-AND-0102");
            T.Check(f.Mode == MobileMode.AeWorkProfilePersonal && f.Owner == MobileOwner.Personal, "device: personal work profile");
            T.Check(f.LastSyncUtc == null, "device: a check-in of year 1 is no check-in");
            T.Eq("FAB-AND-0102", Find(l, "FAB-AND-0102").Name, "device: name");
            T.Eq(MobileMode.AppleUserEnrollment, Find(l, "FAB-IPH-0200").Mode, "device: Apple User Enrollment");
        }

        static void ListOdd()
        {
            V310FakeGraph g = new V310FakeGraph();
            g.OnGet = delegate (string url) { return V310FakeGraph.Json("devices-odd.json"); };
            MobileList l = Source(g).ReadList();
            T.Eq(2, l.Devices.Count, "odd: a Windows device, an entry without id and non-objects are left out");
            MobileDevice a = Find(l, "WOO-AND-0900");
            T.Check(a != null && a.Mode == MobileMode.Unknown && a.Owner == MobileOwner.Unknown, "odd: unknown enum values are Unknown");
            T.Eq("brandNewState", a.Compliance, "odd: a new compliance text is kept as written");
            T.Check(a.EnrolledUtc == null, "odd: a date that is not a date is none");
            T.Check(a.LastSyncUtc == null || a.LastSyncUtc.Value.Year <= 9000, "odd: a time far ahead is none or moved back");
            T.Eq("15", a.OsVersion, "odd: a number where text is expected");
            T.Check(a.Supervised == null, "odd: supervised that is not true or false");
            MobileDevice b = null;
            foreach (MobileDevice d in l.Devices) if (d.Serial == "NWDEMO0004") b = d;
            T.Check(b != null && b.Platform == MobilePlatform.IPadOS, "odd: an iPad that says iOS is an iPad");
            T.Check(b.Name.IndexOf('\u0007') < 0 && b.Name.IndexOf('\u202E') < 0, "odd: control characters and direction marks are taken out of names");
        }

        static void ListRefused()
        {
            V310FakeGraph g = new V310FakeGraph();
            g.OnGet = delegate (string url) { throw V310FakeGraph.Status(403, "Forbidden"); };
            MobileList l = Source(g).ReadList();
            T.Check(l.NoRole && !l.NeedsScope && l.Devices.Count == 0, "403: no role");
            T.Check(l.Problems.Count == 1 && l.Problems[0].Contains("Read Only Operator"), "403: one plain sentence naming a role");
            T.Check(!l.Throttled, "403: not throttled");
            g.OnGet = delegate (string url) { throw V310FakeGraph.Status(500, "Something broke in Intune."); };
            l = Source(g).ReadList();
            T.Check(!l.NoRole && !l.NeedsScope && l.Problems.Count == 1 && l.Problems[0].Contains("Something broke"), "500: the sentence of Graph");
        }

        static void ListScopes()
        {
            V310FakeGraph g = new V310FakeGraph();
            g.OnGet = delegate (string url) { throw V310FakeGraph.Status(403, "Application must have one of the following scopes: DeviceManagementManagedDevices.Read.All"); };
            MobileList l = Source(g).ReadList();
            T.Check(l.NeedsScope && !l.NoRole, "scope: a 403 that names scopes needs a scope");
            T.Check(l.Problems.Count == 1 && l.Problems[0].Contains("DeviceManagementManagedDevices.Read.All"), "scope: the sentence names the permission");
            g.OnGet = delegate (string url) { throw V310FakeGraph.Status(401, "Unauthorized"); };
            l = Source(g).ReadList();
            T.Check(l.NeedsScope && l.Problems[0].Contains("Sign in again"), "scope: 401 asks to sign in again");

            GraphClient gc = GraphClient.ForTest(delegate (string url, string token, out int status, out string retry)
            {
                status = 403; retry = null;
                return V310FakeGraph.Json("error-403.json");
            });
            gc.Scopes = "https://graph.microsoft.com/User.Read";
            l = new GraphMobileSource(gc).ReadList();
            T.Check(l.NeedsScope && !l.NoRole, "scope: a sign-in without the permission needs it, whatever Graph says");
            gc.Scopes = GraphClient.Scope;
            l = new GraphMobileSource(gc).ReadList();
            T.Check(l.NeedsScope && !l.NoRole, "scope: a 403 that says the scope is missing needs it even when it was asked for (no consent)");
            GraphClient plain = GraphClient.ForTest(delegate (string url, string token, out int status, out string retry)
            {
                status = 403; retry = null;
                return (Dictionary<string, object>)ImeJson.Parse("{\"error\":{\"code\":\"Forbidden\",\"message\":\"Forbidden\"}}");
            });
            plain.Scopes = GraphClient.Scope;
            l = new GraphMobileSource(plain).ReadList();
            T.Check(l.NoRole && !l.NeedsScope, "scope: a sign-in with the permission and a plain 403 has no role");
        }

        static void ListThrottled()
        {
            V310FakeGraph g = new V310FakeGraph();
            DateTime until = Now.AddSeconds(90);
            g.OnGet = delegate (string url)
            {
                if (url.Contains("PAGE2")) throw V310FakeGraph.Wait(until, 90);
                return V310FakeGraph.Json("devices-page1.json");
            };
            MobileList l = Source(g).ReadList();
            T.Check(l.Throttled && l.Partial, "429: throttled and partial");
            T.Eq(until, l.WaitUntilUtc, "429: when to read again");
            T.Eq(3, l.Devices.Count, "429: what was read is kept");
            T.Check(l.Problems.Count == 1 && l.Problems[0].Contains("asked to wait"), "429: one sentence");
            T.Check(!l.NoRole && !l.NeedsScope, "429: not a refusal");

            g.OnGet = delegate (string url)
            {
                GraphException e = new GraphException("Too many requests", 429);
                e.RetryAfter = TimeSpan.FromSeconds(20);
                throw e;
            };
            l = Source(g).ReadList();
            T.Check(l.Throttled && l.WaitUntilUtc == Now.AddSeconds(20), "429: a plain exception with Retry-After is a throttle too");
            g.OnGet = delegate (string url) { throw V310FakeGraph.Status(429, "Too many requests"); };
            l = Source(g).ReadList();
            T.Check(l.Throttled && l.WaitUntilUtc > Now, "429: without Retry-After a wait is still set");
        }

        static void ListShapes()
        {
            V310FakeGraph g = new V310FakeGraph();
            g.OnGet = delegate (string url) { return null; };
            MobileList l = Source(g).ReadList();
            T.Check(l.Devices.Count == 0 && l.Problems.Count == 1, "shape: no answer at all is one problem");
            g.OnGet = delegate (string url) { return new Dictionary<string, object>(); };
            l = Source(g).ReadList();
            T.Check(l.Devices.Count == 0 && l.Problems.Count == 1 && l.Problems[0].Contains("no list"), "shape: an answer without a list");
            g.OnGet = delegate (string url) { return (Dictionary<string, object>)ImeJson.Parse("{\"value\":[]}"); };
            l = Source(g).ReadList();
            T.Check(l.Devices.Count == 0 && l.Problems.Count == 0 && !l.Partial, "shape: an empty list is no problem");
            g.OnGet = delegate (string url) { return (Dictionary<string, object>)ImeJson.Parse("{\"value\":\"nope\"}"); };
            l = Source(g).ReadList();
            T.Check(l.Devices.Count == 0 && l.Problems.Count == 1, "shape: a list that is text");
            g.OnGet = delegate (string url) { throw new InvalidOperationException("boom"); };
            l = Source(g).ReadList();
            T.Check(l.Devices.Count == 0 && l.Problems.Count == 1, "shape: any other exception is a problem, not a throw");
        }

        static void ListFallbacks()
        {
            V310FakeGraph g = TwoPages();
            int n = 0;
            Func<string, Dictionary<string, object>> inner = g.OnGet;
            g.OnGet = delegate (string url)
            {
                n++;
                if (n == 1) throw V310FakeGraph.Status(400, "Could not find a property named 'joinType'.");
                return inner(url);
            };
            MobileList l = Source(g).ReadList();
            T.Eq(5, l.Devices.Count, "fallback: a bad property is read again without the uncertain ones");
            T.Check(g.Gets[0].Contains("enrollmentProfileName") && !g.Gets[1].Contains("enrollmentProfileName"), "fallback: the second read leaves them out");
            T.Check(l.Problems.Count == 0, "fallback: no problem once it worked");

            V310FakeGraph h = new V310FakeGraph();
            h.OnGet = delegate (string url)
            {
                if (url.Contains("%20or%20")) throw V310FakeGraph.Status(400, "Bad filter.");
                if (url.Contains("iPadOS")) return V310FakeGraph.Json("devices-page2.json");
                return V310FakeGraph.Json("devices-page2.json");
            };
            l = Source(h).ReadList();
            T.Eq(2, l.Devices.Count, "fallback: one read per system when 'or' is refused, same phones counted once");
            T.Eq(5, h.Gets.Count, "fallback: two refused reads and three single ones");

            V310FakeGraph k = new V310FakeGraph();
            k.OnGet = delegate (string url) { throw V310FakeGraph.Status(400, "Bad request."); };
            l = Source(k).ReadList();
            T.Check(l.Devices.Count == 0 && l.Problems.Count == 1 && !l.NoRole, "fallback: every read refused is one problem");
        }

        static void ListCap()
        {
            V310FakeGraph g = new V310FakeGraph();
            g.OnGet = delegate (string url)
            {
                Dictionary<string, object> d = V310FakeGraph.Json("devices-page2.json");
                d["@odata.nextLink"] = "https://graph.microsoft.com/beta/deviceManagement/managedDevices?$skiptoken=MORE";
                return d;
            };
            GraphMobileSource s = Source(g);
            s.MaxPages = 3;
            MobileList l = s.ReadList();
            T.Eq(3, g.Gets.Count, "cap: stops at the page cap");
            T.Check(l.Partial && l.Problems.Count == 1 && l.Problems[0].Contains("Showing the first"), "cap: partial with one sentence");
            T.Eq(2, l.Devices.Count, "cap: the same phone on every page counts once");

            g.OnGet = delegate (string url)
            {
                Dictionary<string, object> d = V310FakeGraph.Json("devices-page2.json");
                d["@odata.nextLink"] = "https://evil.example.com/steal";
                return d;
            };
            l = Source(g).ReadList();
            T.Check(l.Devices.Count == 2 && l.Partial && l.Problems.Count == 1, "link: a next link that leaves Graph is not followed, what was read is kept");
        }

        static void Modes()
        {
            T.Eq(MobileMode.AeFullyManaged, MobileModes.Of(MobilePlatform.Android, "androidEnterpriseFullyManaged", "", MobileOwner.Company), "mode: fully managed");
            T.Eq(MobileMode.AeDedicated, MobileModes.Of(MobilePlatform.Android, "AndroidEnterpriseDedicatedDevice", "", MobileOwner.Company), "mode: dedicated, any case");
            T.Eq(MobileMode.AeWorkProfileCorporate, MobileModes.Of(MobilePlatform.Android, "androidEnterpriseCorporateWorkProfile", "", MobileOwner.Company), "mode: corporate work profile");
            T.Eq(MobileMode.AeWorkProfilePersonal, MobileModes.Of(MobilePlatform.Android, "userEnrollment", "googleCloudDevicePolicyController", MobileOwner.Personal), "mode: personal work profile");
            T.Eq(MobileMode.AndroidDeviceAdmin, MobileModes.Of(MobilePlatform.Android, "userEnrollment", "mdm", MobileOwner.Personal, "android", "Phone"), "mode: device administrator");
            T.Eq(MobileMode.Unknown, MobileModes.Of(MobilePlatform.Android, "somethingNew", "other", MobileOwner.Unknown), "mode: unknown Android");
            T.Eq(MobileMode.AppleAde, MobileModes.Of(MobilePlatform.IOS, "appleBulkWithUser", "mdm", MobileOwner.Company), "mode: ADE with user");
            T.Eq(MobileMode.AppleAde, MobileModes.Of(MobilePlatform.IPadOS, "appleBulkWithoutUser", "mdm", MobileOwner.Company), "mode: ADE without user");
            T.Eq(MobileMode.AppleUserEnrollment, MobileModes.Of(MobilePlatform.IOS, "appleUserEnrollmentWithServiceAccount", "mdm", MobileOwner.Personal), "mode: user enrolment with service account");
            T.Eq(MobileMode.AppleDeviceEnrollment, MobileModes.Of(MobilePlatform.IOS, "userEnrollment", "mdm", MobileOwner.Personal), "mode: Company Portal");
            T.Eq(MobileMode.AppleDeviceEnrollment, MobileModes.Of(MobilePlatform.IOS, "deviceEnrollmentManager", "mdm", MobileOwner.Company), "mode: device enrolment manager");
            T.Eq(MobileMode.Unknown, MobileModes.Of(MobilePlatform.IOS, null, null, MobileOwner.Unknown), "mode: nothing said");
            T.Eq(MobileMode.Unknown, MobileModes.Of(MobilePlatform.IOS, "windowsAzureADJoin", "x", MobileOwner.Unknown), "mode: a value of another system");
            MobilePlatform pl;
            T.Check(MobileDevices.PlatformOf("iOS", "iPad7,5", out pl) && pl == MobilePlatform.IPadOS, "platform: iOS on an iPad model");
            T.Check(!MobileDevices.PlatformOf("macOS", "MacBook", out pl) && !MobileDevices.PlatformOf(null, null, out pl), "platform: not a phone");
        }

        // One phone with the answers of the fixtures.
        static V310FakeGraph Phone(bool userless)
        {
            V310FakeGraph g = new V310FakeGraph();
            g.OnGet = delegate (string url)
            {
                if (url.EndsWith("/deviceCompliancePolicyStates", StringComparison.Ordinal)) return V310FakeGraph.Json("compliance-states.json");
                if (url.EndsWith("/deviceConfigurationStates", StringComparison.Ordinal)) return V310FakeGraph.Json("config-states.json");
                if (url.Contains("/deviceCompliancePolicyStates/") && url.EndsWith("/settingStates", StringComparison.Ordinal)) return V310FakeGraph.Json("compliance-settings.json");
                if (url.Contains("/deviceConfigurationStates/") && url.EndsWith("/settingStates", StringComparison.Ordinal)) return V310FakeGraph.Json("config-settings.json");
                if (url.EndsWith("/mobileAppIntentAndStates", StringComparison.Ordinal)) return V310FakeGraph.Json("app-intent-states.json");
                if (url.Contains("/mobileAppIntentAndStates/")) return V310FakeGraph.Json("app-intent-state.json");
                if (url.EndsWith("$select=id,enrollmentProfileName", StringComparison.Ordinal)) return SetupJson.Obj("id", "x", "enrollmentProfileName", "Contoso iPhone ADE");
                throw V310FakeGraph.Status(404, "Not found: " + url);
            };
            g.OnPost = delegate (string url, string body)
            {
                if (url.EndsWith("/getConfigurationPoliciesReportForDevice", StringComparison.Ordinal)) return V310FakeGraph.Json("report-config.json");
                throw V310FakeGraph.Status(404, "Not found");
            };
            return g;
        }

        static MobileDevice Phone1(bool user)
        {
            MobileDevice d = new MobileDevice();
            d.Id = "00000000-0000-0000-0000-000000000a01";
            d.Name = "CON-IPH-0142";
            d.UserId = user ? "00000000-0000-0000-0000-0000000000b1" : "";
            return d;
        }

        static MobileApp App(MobileDetail d, string name)
        {
            foreach (MobileApp a in d.Apps) if (a.Name == name) return a;
            return null;
        }

        static MobilePolicy Pol(List<MobilePolicy> l, string name)
        {
            foreach (MobilePolicy p in l) if (p.Name == name) return p;
            return null;
        }

        static void DetailFull()
        {
            V310FakeGraph g = Phone(false);
            MobileDevice dev = Phone1(true);
            MobileDetail d = Source(g).ReadDetail(dev);
            T.Check(d.Problems.Count == 0 && !d.Partial, "detail: a clean read has no problems");
            T.Check(d.Device == dev && d.ReadUtc == Now, "detail: the device and the time");
            T.Eq(4, d.Apps.Count, "detail: four apps");
            MobileApp o = App(d, "Contoso Outlook");
            T.Check(o != null && o.State == MobileState.Failed && o.Code == null, "detail: failed app");
            T.Check(App(d, "Contoso Teams").State == MobileState.Pending && App(d, "Contoso Teams").Code == null, "detail: pending app, no code");
            T.Check(App(d, "Fabrikam Notes").Intent == MobileIntent.Available && App(d, "Contoso Portal").Intent == MobileIntent.Required, "detail: intent");
            T.Eq("Contoso iPhone ADE", d.EnrollmentProfile, "detail: the enrolment profile of the one phone");
            T.Eq(4, d.Compliance.Count, "detail: four compliance policies");
            T.Eq(6, d.Profiles.Count, "detail: five profile states plus the settings catalog profile of the report");
            MobilePolicy r = Pol(d.Profiles, "Contoso iOS restrictions");
            T.Check(r.State == MobilePolicyState.Error && r.Settings.Count == 2, "detail: the failed profile has its settings");
            T.Check(r.Settings[0].Name == "Block App Store" && r.Settings[0].Code == "0x87D1FDE8" && r.Settings[0].Text == "Needs a supervised device", "detail: the setting to blame");
            T.Check(Pol(d.Compliance, "Contoso Android baseline").Settings[0].Name == "Minimum OS version", "detail: the compliance setting to blame");
            T.Eq("", Pol(d.Compliance, "Contoso Android baseline").Settings[0].Code, "detail: error code 0 is none");
            T.Check(Pol(d.Profiles, "Contoso Wi-Fi").Settings.Count == 0, "detail: settings are not read for a profile that is fine");
            T.Check(g.Batches == 3 && g.InnerPosts == 1 && g.Posts.Count == 4, "detail: the batch of the phone, the report in a batch of its own, and the batch of the settings");
        }

        static void DetailPolicies()
        {
            MobileDetail d = Source(Phone(true)).ReadDetail(Phone1(true));
            T.Eq(MobilePolicyState.NotCompliant, Pol(d.Compliance, "Contoso Android baseline").State, "policy: nonCompliant compliance");
            T.Eq(MobilePolicyState.Ok, Pol(d.Compliance, "Contoso encryption").State, "policy: compliant");
            T.Eq(MobilePolicyState.Pending, Pol(d.Compliance, "Contoso grace policy").State, "policy: grace period");
            T.Eq(MobilePolicyState.Unknown, Pol(d.Compliance, "Contoso brand new state").State, "policy: a state that is not known is Unknown");
            T.Eq(MobilePolicyState.Error, Pol(d.Profiles, "Contoso email").State, "policy: nonCompliant profile is an error");
            T.Eq(MobilePolicyState.Conflict, Pol(d.Profiles, "Contoso VPN").State, "policy: conflict");
            T.Eq(MobilePolicyState.NotApplicable, Pol(d.Profiles, "Contoso passcode").State, "policy: not applicable");
            T.Eq(MobilePolicyKind.Compliance, d.Compliance[0].Kind, "policy: kind compliance");
            T.Eq(MobilePolicyKind.Profile, d.Profiles[0].Kind, "policy: kind profile");
            V310FakeGraph g = Phone(true);
            Func<string, Dictionary<string, object>> inner = g.OnGet;
            g.OnGet = delegate (string url)
            {
                if (url.EndsWith("/deviceCompliancePolicyStates", StringComparison.Ordinal))
                {
                    List<object> l = new List<object>();
                    for (int i = 0; i < 20; i++) l.Add(SetupJson.Obj("id", "p" + i, "displayName", "P" + i, "state", "nonCompliant"));
                    return SetupJson.Obj("value", l);
                }
                return inner(url);
            };
            GraphMobileSource s = Source(g);
            s.MaxSettingReads = 5;
            d = s.ReadDetail(Phone1(true));
            int reads = 0;
            foreach (string u in g.Gets) if (u.EndsWith("/settingStates", StringComparison.Ordinal)) reads++;
            T.Eq(5, reads, "policy: settings are read for at most MaxSettingReads policies");
        }

        static void DetailPartsFail()
        {
            V310FakeGraph g = Phone(true);
            Func<string, Dictionary<string, object>> inner = g.OnGet;
            g.OnGet = delegate (string url)
            {
                if (url.EndsWith("/deviceCompliancePolicyStates", StringComparison.Ordinal)) throw V310FakeGraph.Status(403, "Forbidden");
                return inner(url);
            };
            MobileDetail d = Source(g).ReadDetail(Phone1(true));
            T.Check(d.Partial && d.Problems.Count == 1, "part: one failed part is one line");
            T.Check(d.Problems[0].StartsWith("Compliance not read", StringComparison.Ordinal) && d.Problems[0].Contains("DeviceManagementConfiguration.Read.All"), "part: the line names the permission");
            T.Check(d.Compliance.Count == 0 && d.Apps.Count == 4 && d.Profiles.Count == 6, "part: the other parts are kept");

            g = Phone(true);
            inner = g.OnGet;
            DateTime until = Now.AddSeconds(45);
            g.OnGet = delegate (string url)
            {
                if (url.EndsWith("/deviceConfigurationStates", StringComparison.Ordinal)) throw V310FakeGraph.Wait(until, 45);
                return inner(url);
            };
            d = Source(g).ReadDetail(Phone1(true));
            T.Check(d.Problems.Count == 0 && Pol(d.Profiles, "Contoso iOS settings catalog") != null, "part: profile states throttled but the report answers: no line");
            Func<string, string, Dictionary<string, object>> post = g.OnPost;
            g.OnPost = delegate (string url, string body)
            {
                if (url.EndsWith("/getConfigurationPoliciesReportForDevice", StringComparison.Ordinal)) throw V310FakeGraph.Status(400, "Bad report.");
                return post(url, body);
            };
            d = Source(g).ReadDetail(Phone1(true));
            T.Check(d.Problems.Count == 1 && d.Problems[0].StartsWith("Configuration profiles not read", StringComparison.Ordinal) && d.Problems[0].Contains("asked to wait"), "part: a throttled part says so");

            V310FakeGraph all = new V310FakeGraph();
            all.OnGet = delegate (string url) { throw V310FakeGraph.Wait(until, 45); };
            all.OnPost = delegate (string url, string body) { throw V310FakeGraph.Wait(until, 45); };
            d = Source(all).ReadDetail(Phone1(true));
            T.Check(d.Partial && d.Problems.Count == 3, "part: everything throttled is three lines, no throw");
            foreach (string p in d.Problems) T.Check(p.Contains("asked to wait"), "part: line says Graph asked to wait: " + p);

            V310FakeGraph bad = new V310FakeGraph();
            bad.OnGet = delegate (string url) { throw new InvalidOperationException("boom"); };
            bad.OnPost = delegate (string url, string body) { throw new InvalidOperationException("boom"); };
            d = Source(bad).ReadDetail(Phone1(true));
            T.Check(d.Partial && d.Problems.Count >= 1, "part: any exception is a line, never thrown");

            d = Source(new V310FakeGraph()).ReadDetail(null);
            T.Check(d.Partial && d.Problems.Count == 1 && d.Apps.Count == 0, "part: no phone chosen");
            d = Source(new V310FakeGraph()).ReadDetail(new MobileDevice());
            T.Check(d.Problems.Count == 1, "part: a phone without id");
        }

        static void DetailApps()
        {
            V310FakeGraph g = Phone(true);
            Func<string, Dictionary<string, object>> get = g.OnGet;
            g.OnGet = delegate (string url)
            {
                if (url.Contains("mobileAppIntentAndStates")) throw V310FakeGraph.Status(403, "Forbidden");
                return get(url);
            };
            MobileDetail d = Source(g).ReadDetail(Phone1(true));
            T.Check(d.Problems.Count == 1 && d.Problems[0].Contains("DeviceManagementConfiguration.Read.All"), "apps: refused is one line naming the permission");

            GraphClient gc = GraphClient.ForTest(delegate (string url, string token, out int status, out string retry) { status = 403; retry = null; return V310FakeGraph.Json("error-403.json"); },
                delegate (string url, string token, string body, out int status, out string retry) { status = 403; retry = null; return V310FakeGraph.Json("error-403.json"); });
            gc.Scopes = GraphClient.ScriptScope;
            d = new GraphMobileSource(gc).ReadDetail(Phone1(true));
            bool apps = false;
            foreach (string p in d.Problems) if (p.StartsWith("App status not read: the sign-in needs DeviceManagementConfiguration.Read.All", StringComparison.Ordinal)) apps = true;
            T.Check(apps, "apps: a sign-in that never asked for the permission says so");

            g = Phone(true);
            g.OnGet = delegate (string url) { if (url.Contains("mobileAppIntentAndStates")) return SetupJson.Obj("odd", 1L); return Phone(true).OnGet(url); };
            d = Source(g).ReadDetail(Phone1(true));
            T.Check(d.Problems.Count == 1 && d.Problems[0].Contains("shape"), "apps: a shape that is not understood is one line");
        }

        static void DetailBatch()
        {
            V310FakeGraph g = Phone(true);
            g.BatchRefused = true;
            MobileDetail d = Source(g).ReadDetail(Phone1(true));
            T.Check(d.Problems.Count == 0 && d.Compliance.Count == 4 && d.Profiles.Count == 6, "batch: a refused batch is read call by call");
            T.Check(g.Batches >= 1, "batch: it was tried");
            g = Phone(true);
            Func<string, Dictionary<string, object>> inner = g.OnGet;
            g.OnGet = delegate (string url)
            {
                if (url.EndsWith("/deviceConfigurationStates", StringComparison.Ordinal)) throw V310FakeGraph.Wait(Now.AddSeconds(30), 30);
                return inner(url);
            };
            Func<string, string, Dictionary<string, object>> post = g.OnPost;
            g.OnPost = delegate (string url, string body)
            {
                if (url.EndsWith("/getConfigurationPoliciesReportForDevice", StringComparison.Ordinal)) throw V310FakeGraph.Status(404, "x");
                return post(url, body);
            };
            d = Source(g).ReadDetail(Phone1(true));
            T.Check(d.Compliance.Count == 4 && d.Problems.Count == 1, "batch: an inner 429 loses only its own part");
        }

        static void DetailNames()
        {
            V310FakeGraph g = Phone(true);
            Func<string, Dictionary<string, object>> get = g.OnGet;
            g.OnGet = delegate (string url)
            {
                if (url.Contains("/deviceAppManagement/mobileApps"))
                    return (Dictionary<string, object>)ImeJson.Parse("{\"value\":[{\"id\":\"00000000-0000-0000-0000-00000000f101\",\"displayName\":\"Contoso Mail\"},{\"id\":\"00000000-0000-0000-0000-00000000f102\",\"displayName\":\"Contoso Chat\\u0007\"}]}");
                if (url.Contains("/mobileAppIntentAndStates/"))
                    return (Dictionary<string, object>)ImeJson.Parse("{\"managedDeviceIdentifier\":\"00000000-0000-0000-0000-000000000a01\",\"mobileAppList\":[{\"applicationId\":\"00000000-0000-0000-0000-00000000f101\",\"installState\":1},{\"applicationId\":\"00000000-0000-0000-0000-00000000f102\",\"installState\":\"2\",\"errorCode\":\"0x87D12906\"},{\"applicationId\":\"00000000-0000-0000-0000-00000000f103\",\"installState\":-1}]}");
                return get(url);
            };
            GraphMobileSource s = Source(g);
            MobileDetail d = s.ReadDetail(Phone1(true));
            T.Eq("Contoso Mail", d.Apps[0].Name, "names: read from the app list when the answer has none");
            T.Eq("Contoso Chat", d.Apps[1].Name, "names: cleaned");
            T.Eq("00000000-0000-0000-0000-00000000f103", d.Apps[2].Name, "names: an app Intune does not name shows its id");
            s.ReadDetail(Phone1(true));
            int n = 0;
            foreach (string u in g.Gets) if (u.Contains("/deviceAppManagement/mobileApps")) n++;
            T.Eq(1, n, "names: read once per source");
            s.ForgetNames();
            s.ReadDetail(Phone1(true));
            n = 0;
            foreach (string u in g.Gets) if (u.Contains("/deviceAppManagement/mobileApps")) n++;
            T.Eq(2, n, "names: read again after ForgetNames");
            T.Check(g.Gets[g.Gets.Count - 1] != null && d.Apps[0].State == MobileState.Installed && d.Apps[1].State == MobileState.Failed && d.Apps[1].Code == 0x87D12906u, "names: numbers for the install state");
        }

        static void Parsers()
        {
            bool ok;
            int rows;
            long total;
            MobileState[] states = { MobileState.NotApplicable, MobileState.Unknown, MobileState.Installed, MobileState.Failed, MobileState.NotInstalled, MobileState.Failed, MobileState.Pending, MobileState.Unknown };
            long[] numbers = { -1, 0, 1, 2, 3, 4, 5, 99 };
            for (int i = 0; i < numbers.Length; i++)
            {
                T.Eq(states[i], MobileReports.AppState(numbers[i]), "app state: number " + numbers[i]);
                T.Eq(states[i], MobileReports.AppState(numbers[i].ToString()), "app state: number as text " + numbers[i]);
            }
            MobileTable t;
            T.Check(MobileTable.Parse((Dictionary<string, object>)ImeJson.Parse("{\"schema\":[\"PolicyId\",\"policystatus\"],\"values\":[[\"x1\",2],[],[null],\"junk\"]}"), out t) && t.Rows.Count == 3 && t.Index("PolicyStatus") == 1, "table: lower case keys, a schema of names, odd rows");
            T.Check(MobileTable.Parse((Dictionary<string, object>)ImeJson.Parse("{\"value\":[{\"PolicyId\":\"x1\",\"PolicyStatus\":2}]}"), out t) && t.Rows.Count == 1 && t.Index("PolicyStatus") == 1, "table: rows as objects");
            T.Check(!MobileTable.Parse(null, out t) && MobileTable.Parse((Dictionary<string, object>)ImeJson.Parse("{\"Schema\":[],\"Values\":[]}"), out t), "table: no answer is none, an empty one is a table");
            T.Eq(0x87D11388u, MobileText.Code("0x87D11388").Value, "code: hex");
            T.Eq(0x87D11388u, MobileText.Code(-2016341112L).Value, "code: signed decimal");
            T.Check(MobileText.Code("0") == null && MobileText.Code("nonsense") == null && MobileText.Code(null) == null && MobileText.Code(99999999999999L) == null, "code: none for zero, text and numbers out of range");
            List<MobilePolicy> c = MobileReports.ParseConfigReport(V310FakeGraph.Json("report-config.json"), out ok, out rows, out total);
            T.Check(ok && c.Count == 2 && c[0].State == MobilePolicyState.Ok, "config report: rows");
            c = MobileReports.ParseConfigReport(SetupJson.Obj("x", 1L), out ok, out rows, out total);
            T.Check(!ok && c.Count == 0, "config report: another shape");
            bool found;
            List<MobileApp> f = MobileReports.ParseAppIntentStates(SetupJson.Obj("id", "p1", "mobileAppList", SetupJson.List("junk", SetupJson.Obj("displayName", "Adatum App", "installState", "somethingNew"))), "p1", out ok, out found);
            T.Check(ok && found && f.Count == 1 && f[0].State == MobileState.Unknown, "apps: odd entries");
        }
    }
}
