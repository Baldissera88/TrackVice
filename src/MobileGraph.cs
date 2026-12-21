namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;

    // How an Intune enrolment shows in the page. The enrolment values of Android Enterprise are to verify (beta, names may
    // differ): anything not known is Unknown, never an error.
    public static class MobileModes
    {
        // The part of the name Intune gives a phone with a personally owned work profile: "user_AndroidForWork_9/1/2026_10:31 AM".
        const string WorkProfileName = "_AndroidForWork_";

        public static MobileMode Of(MobilePlatform platform, string enrollmentType, string agent, MobileOwner owner)
        {
            return Of(platform, enrollmentType, agent, owner, "", "");
        }

        // deviceType tells a personally owned work profile (androidForWork) from device administrator (android): both have the
        // enrolment type userEnrollment and the agent mdm. Without deviceType the name Intune gave is used, and else nothing is said.
        public static MobileMode Of(MobilePlatform platform, string enrollmentType, string agent, MobileOwner owner, string deviceType, string name)
        {
            string e = MobileText.Norm(enrollmentType), a = MobileText.Norm(agent);
            if (platform == MobilePlatform.Android)
            {
                switch (e)
                {
                    case "androidenterprisefullymanaged": return MobileMode.AeFullyManaged;
                    case "androidenterprisededicateddevice": return MobileMode.AeDedicated;
                    case "androidenterprisecorporateworkprofile": return MobileMode.AeWorkProfileCorporate;
                }
                if (e.StartsWith("androidaosp", StringComparison.Ordinal)) return MobileMode.AndroidAosp;
                string dt = MobileText.Norm(deviceType);
                if (dt == "androidforwork" || (name ?? "").IndexOf(WorkProfileName, StringComparison.OrdinalIgnoreCase) >= 0) return MobileMode.AeWorkProfilePersonal;
                // The policy controller of Google is the agent of a personal work profile.
                if (a.StartsWith("google", StringComparison.Ordinal) && owner == MobileOwner.Personal) return MobileMode.AeWorkProfilePersonal;
                if (e == "userenrollment" && a != "mdm" && a != "easmdm" && owner == MobileOwner.Personal) return MobileMode.AeWorkProfilePersonal;
                if (dt == "android" && (a == "mdm" || a == "easmdm") && (e == "userenrollment" || e == "unknown" || e == "")) return MobileMode.AndroidDeviceAdmin;
                return MobileMode.Unknown;
            }
            switch (e)
            {
                case "applebulkwithuser":
                case "applebulkwithoutuser":
                case "appleacmebulkwithuser":
                case "appleacmebulkwithoutuser":
                    return MobileMode.AppleAde;
                case "appleuserenrollment":
                case "appleuserenrollmentwithserviceaccount":
                case "appleaccountdrivenuserenrollment":
                    return MobileMode.AppleUserEnrollment;
                case "userenrollment":
                case "deviceenrollmentmanager":
                    return MobileMode.AppleDeviceEnrollment;
                default:
                    return MobileMode.Unknown;
            }
        }
    }

    // One entry of the managedDevices list as a phone. Null for an entry that is not an Android or iOS/iPadOS device.
    public static class MobileDevices
    {
        public static bool PlatformOf(string os, string model, out MobilePlatform platform)
        {
            platform = MobilePlatform.Android;
            string o = MobileText.Norm(os);
            if (o.StartsWith("android", StringComparison.Ordinal)) return true;
            if (o.StartsWith("ipados", StringComparison.Ordinal)) { platform = MobilePlatform.IPadOS; return true; }
            if (o.StartsWith("ios", StringComparison.Ordinal) || o.StartsWith("iphone", StringComparison.Ordinal))
            {
                platform = (model ?? "").TrimStart().StartsWith("ipad", StringComparison.OrdinalIgnoreCase) ? MobilePlatform.IPadOS : MobilePlatform.IOS;
                return true;
            }
            return false;
        }

        public static MobileOwner OwnerOf(string raw)
        {
            string o = MobileText.Norm(raw);
            return o == "company" ? MobileOwner.Company : o == "personal" ? MobileOwner.Personal : MobileOwner.Unknown;
        }

        public static MobileDevice Parse(Dictionary<string, object> d, DateTime readUtc)
        {
            if (d == null) return null;
            string id = MobileText.Of(d, "id").Trim('{', '}');
            if (id.Length == 0) return null;
            string model = MobileText.Of(d, "model");
            MobilePlatform p;
            if (!PlatformOf(MobileText.Of(d, "operatingSystem"), model, out p)) return null;
            MobileDevice m = new MobileDevice();
            m.Id = id;
            m.Platform = p;
            m.Model = model;
            m.Maker = MobileText.Of(d, "manufacturer");
            m.Serial = MobileText.Of(d, "serialNumber");
            m.Name = MobileText.Of(d, "deviceName");
            if (m.Name.Length == 0) m.Name = m.Serial.Length > 0 ? m.Serial : id;
            m.OsVersion = MobileText.Of(d, "osVersion");
            m.UserId = MobileText.Of(d, "userId");
            m.Upn = MobileText.Of(d, "userPrincipalName");
            m.UserName = MobileText.Of(d, "userDisplayName");
            m.Owner = OwnerOf(MobileText.Of(d, "managedDeviceOwnerType"));
            m.EnrolledUtc = MobileText.Time(MobileText.Find(d, "enrolledDateTime"));
            m.LastSyncUtc = MobileText.Time(MobileText.Find(d, "lastSyncDateTime"));
            m.Compliance = MobileText.Of(d, "complianceState");
            m.Management = MobileText.Of(d, "managementState");
            m.Mode = MobileModes.Of(p, MobileText.Of(d, "deviceEnrollmentType"), MobileText.Of(d, "managementAgent"), m.Owner, MobileText.Of(d, "deviceType"), m.Name);
            m.Profile = MobileText.Of(d, "enrollmentProfileName");
            m.Supervised = MobileText.Bool(MobileText.Find(d, "isSupervised"));
            m.ReadUtc = readUtc;
            return m;
        }
    }

    // Reads phones and tablets from Microsoft Graph with the sign-in of the administrator. Read only. It never throws for an
    // expected problem: the answer says what could not be read.
    public sealed class GraphMobileSource : IMobileSource
    {
        public const string Beta = "https://graph.microsoft.com/beta";
        public const string DevicesUrl = Beta + "/deviceManagement/managedDevices";
        public const string ScopeDevices = "DeviceManagementManagedDevices.Read.All";
        public const string ScopeApps = "DeviceManagementApps.Read.All";
        public const string ScopeConfig = "DeviceManagementConfiguration.Read.All";

        const string Filter = "operatingSystem eq 'Android' or operatingSystem eq 'iOS' or operatingSystem eq 'iPadOS'";
        const string FullSelect = "id,deviceName,operatingSystem,osVersion,model,manufacturer,serialNumber,userId,userPrincipalName,userDisplayName,managedDeviceOwnerType,enrolledDateTime,lastSyncDateTime,complianceState,deviceEnrollmentType,managementAgent,deviceType,enrollmentProfileName,isSupervised,joinType,managementState";
        // Without the properties that exist only in some versions of the beta.
        const string SafeSelect = "id,deviceName,operatingSystem,osVersion,model,manufacturer,serialNumber,userId,userPrincipalName,userDisplayName,managedDeviceOwnerType,enrolledDateTime,lastSyncDateTime,complianceState,deviceEnrollmentType,managementAgent";
        public const int PageSize = 999;

        // The most pages of the list that are read. 60 pages are about 60,000 phones.
        public int MaxPages = 60;
        // The most policies per phone whose settings are read to name the one to blame.
        public int MaxSettingReads = 3;
        // The rows of the profiles report are read in pages of this size, and at most this many pages.
        public const int ReportTop = 50, ReportPages = 20;
        // A list that failed is tried again after this time.
        public static readonly TimeSpan ListRetry = TimeSpan.FromMinutes(1);
        public Func<DateTime> Clock = delegate { return DateTime.UtcNow; };
        public const string ConfigReport = "getConfigurationPoliciesReportForDevice";

        readonly IGraph g;
        Dictionary<string, string> appNames;
        DateTime namesRetryUtc = DateTime.MinValue;

        public GraphMobileSource(IGraph graph)
        {
            g = graph;
        }

        // One phone, to ask whether the account may read devices (the preflight probe). The status of the answer is what counts.
        public static string ProbeUrl()
        {
            return DevicesUrl + "?$filter=" + Uri.EscapeDataString(Filter) + "&$select=id&$top=1";
        }

        static string ListUrl(string filter, string select)
        {
            return DevicesUrl + "?$filter=" + Uri.EscapeDataString(filter) + "&$select=" + select + "&$top=" + PageSize.ToString(CultureInfo.InvariantCulture);
        }

        // The reads to try, in order: the three systems in one filter, the same without the properties that may not exist, and
        // the three systems one by one (in case Graph does not take "or"). A later one is used only when the first page of an
        // earlier one was refused as a bad request.
        static List<List<string>> Variants()
        {
            List<List<string>> v = new List<List<string>>();
            v.Add(new List<string>(new string[] { ListUrl(Filter, FullSelect) }));
            v.Add(new List<string>(new string[] { ListUrl(Filter, SafeSelect) }));
            List<string> each = new List<string>();
            foreach (string os in new string[] { "Android", "iOS", "iPadOS" }) each.Add(ListUrl("operatingSystem eq '" + os + "'", SafeSelect));
            v.Add(each);
            return v;
        }

        // ---------- the list ----------

        // How the problem line of a list that could not be read begins. WaitUntilUtc is then the time to try again.
        public const string ListFailedText = "The phones and tablets could not be read: ";

        public MobileList ReadList()
        {
            MobileList l = new MobileList();
            DateTime now = Clock();
            l.ReadUtc = now;
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int pages = 0;
            try
            {
                List<List<string>> variants = Variants();
                for (int v = 0; v < variants.Count; v++)
                {
                    try
                    {
                        foreach (string start in variants[v]) ReadPages(start, l, seen, ref pages, now);
                        break;
                    }
                    catch (GraphException ex)
                    {
                        if (ex.Status == 400 && !(ex is GraphWaitException) && l.Devices.Count == 0 && v < variants.Count - 1) continue;
                        throw;
                    }
                }
            }
            catch (GraphException ex)
            {
                ListFailed(l, ex, now);
            }
            catch (Exception ex)
            {
                l.Problems.Add(ListFailedText + Say(ex));
                l.WaitUntilUtc = now + ListRetry;
                if (l.Devices.Count > 0) l.Partial = true;
            }
            return l;
        }

        void ReadPages(string url, MobileList l, HashSet<string> seen, ref int pages, DateTime now)
        {
            while (url != null)
            {
                if (pages >= MaxPages)
                {
                    l.Partial = true;
                    l.Problems.Add("Only the first " + l.Devices.Count.ToString("N0", CultureInfo.InvariantCulture) + " phones and tablets were read. Search for the one you need.");
                    return;
                }
                Dictionary<string, object> r = g.Get(url);
                pages++;
                List<object> value = MobileText.Find(r, "value") as List<object>;
                if (value == null)
                {
                    if (pages == 1 && l.Devices.Count == 0) l.Problems.Add("Microsoft Graph's answer had no list of devices.");
                    else { l.Partial = true; l.Problems.Add(ListFailedText + "a page of the answer had no list of devices."); }
                    l.WaitUntilUtc = now + ListRetry;
                    return;
                }
                foreach (Dictionary<string, object> d in MobileText.Items(value))
                {
                    MobileDevice m = MobileDevices.Parse(d, now);
                    if (m != null && seen.Add(m.Id)) l.Devices.Add(m);
                }
                url = GraphLinks.Next(r);
            }
        }

        void ListFailed(MobileList l, GraphException ex, DateTime now)
        {
            if (l.Devices.Count > 0) l.Partial = true;
            DateTime? until = WaitUntil(ex, now);
            if (until.HasValue)
            {
                l.Throttled = true;
                l.WaitUntilUtc = until.Value;
                l.Partial = true;
                l.Problems.Add(WaitText(until.Value));
                return;
            }
            if (ex.Status == 401 || ex.Status == 403)
            {
                if (ex.Status == 403 && Has(ScopeDevices) != false && !LooksLikeScope(ex.Message))
                {
                    l.NoRole = true;
                    l.Problems.Add("Intune refused to show devices to your account. Ask for an Intune role that can read devices, apps and configuration, such as Read Only Operator.");
                }
                else
                {
                    l.NeedsScope = true;
                    l.Problems.Add(ex.Status == 401
                        ? "Microsoft Graph did not accept the sign-in. Sign in again."
                        : "The sign-in does not have the permission " + ScopeDevices + ". Sign in again to give it, or ask an administrator for consent.");
                }
                return;
            }
            l.Problems.Add(ListFailedText + Say(ex));
            l.WaitUntilUtc = now + ListRetry;
        }

        // ---------- one phone ----------

        // The reads of one phone:
        //   - deviceCompliancePolicyStates and deviceConfigurationStates of the managed device (Configuration.Read.All).
        //   - reports/getConfigurationPoliciesReportForDevice: every profile, Settings catalog included, as a table.
        //   - users/{user id}/mobileAppIntentAndStates/{device id}: the apps assigned to the phone and their state
        //     (Configuration.Read.All or ManagedDevices.Read.All). A phone without a user is asked for with an empty user id.
        //     When it does not answer, the list users/{user id}/mobileAppIntentAndStates is read and the entry of this phone taken.
        //   - managedDevices/{id}?$select=enrollmentProfileName, when the list had no enrolment profile.
        // The app install reports are not used: they are made for one app, not for all apps of one phone.
        const string NoUserId = "00000000-0000-0000-0000-000000000000";
        const string NeedsApps = ScopeConfig + " or " + ScopeDevices;

        static string AppsPath(string userId)
        {
            return "/users/" + GraphLinks.Segment(userId) + "/mobileAppIntentAndStates";
        }

        sealed class Part
        {
            public Dictionary<string, object> Json;
            public int Status;
            public string Message, Code, Method = "GET", Url;
            public DateTime? Wait;
            // Sent on its own, not in a batch.
            public bool Alone;
            // No answer came because the connection is gone: nothing more is sent for this phone.
            public bool Lost;
            public bool Ok { get { return Json != null && Status >= 200 && Status < 300; } }
        }

        public MobileDetail ReadDetail(MobileDevice device)
        {
            MobileDetail d = new MobileDetail();
            d.Device = device;
            d.ReadUtc = Clock();
            if (device == null || string.IsNullOrEmpty(device.Id))
            {
                d.Problems.Add("No phone was chosen.");
                return d;
            }
            try { Fill(d, device); }
            catch (Exception ex) { d.Problems.Add("The phone could not be read: " + Say(ex)); }
            return d;
        }

        // One batch for the phone: compliance, configuration profiles, the report of Settings catalog profiles and the apps. Then,
        // only for policies that are not fine, one more batch with the settings of at most MaxSettingReads of them.
        void Fill(MobileDetail d, MobileDevice device)
        {
            string root = "/deviceManagement/managedDevices/" + GraphLinks.Segment(device.Id);
            bool haveUser = !string.IsNullOrEmpty(device.UserId);
            List<BatchRequest> first = new List<BatchRequest>();
            first.Add(Req("compliance", root + "/deviceCompliancePolicyStates"));
            first.Add(Req("profiles", root + "/deviceConfigurationStates"));
            first.Add(ReportReq(device.Id, 0));
            first.Add(Req("apps", AppsPath(haveUser ? device.UserId : NoUserId) + "/" + GraphLinks.Segment(device.Id)));
            // The list of phones often has no enrolment profile; the read of one phone has it.
            if (string.IsNullOrEmpty(device.Profile)) first.Add(Req("device", root + "?$select=id,enrollmentProfileName"));
            Dictionary<string, Part> got = Run(first);
            bool lost = false;
            foreach (Part x in got.Values) lost = lost || x.Lost;

            Part c = got["compliance"];
            Note(d, "Compliance", c, ScopeConfig);
            if (c.Ok)
            {
                bool ok;
                d.Compliance.AddRange(MobileReports.ParsePolicyStates(c.Json, MobilePolicyKind.Compliance, out ok));
                if (!ok) d.Problems.Add("Compliance not read: Intune's answer was in a shape TrackVice does not know.");
            }
            else d.Problems.Add(Why("Compliance", ScopeConfig, c));

            Part p = got["profiles"];
            Note(d, "Configuration profiles", p, ScopeConfig);
            bool statesFailed = false;
            string statesWhy = null;
            if (p.Ok)
            {
                bool ok;
                d.Profiles.AddRange(MobileReports.ParsePolicyStates(p.Json, MobilePolicyKind.Profile, out ok));
                if (!ok) { statesFailed = true; statesWhy = "Configuration profiles not read: Intune's answer was in a shape TrackVice does not know."; }
            }
            else { statesFailed = true; statesWhy = Why("Configuration profiles", ScopeConfig, p); }

            // Settings catalog profiles are not in deviceConfigurationStates: the report of the device adds them. The report has
            // every kind of profile, so it is enough when the states could not be read, but not the other way round.
            string reportWhy = ReadProfilesReport(d, device, got["report"], ref lost);
            if (reportWhy != null) d.Problems.Add(statesFailed ? statesWhy : reportWhy);

            ReadApps(d, device, got["apps"], ref lost);
            if (got.ContainsKey("device"))
            {
                Note(d, ProfilePart, got["device"], ScopeDevices);
                if (got["device"].Ok) d.EnrollmentProfile = MobileText.Of(got["device"].Json, "enrollmentProfileName");
            }
            if (!lost) ReadSettings(d, root);
        }

        // The part of the diagnostics for the name of the enrolment profile. When it fails, only Copy diagnostics says so.
        public const string ProfilePart = "Enrolment profile";
        public const string ReportPart = "Profiles report";

        static BatchRequest ReportReq(string deviceId, int skip)
        {
            BatchRequest r = Req("report", "/deviceManagement/reports/" + ConfigReport);
            r.Method = "POST";
            r.Body = MobileReports.ConfigReportBody(deviceId, ReportTop, skip);
            return r;
        }

        // The rows of the report into the profiles, page after page. first is the answer the batch gave: when it holds no table
        // the report is sent alone, once. Null when everything was read, else the line for the person.
        string ReadProfilesReport(MobileDetail d, MobileDevice device, Part first, ref bool lost)
        {
            const string what = "Settings catalog profiles";
            Part part = first;
            int skip = 0;
            for (int page = 0; page < ReportPages; page++)
            {
                if (page > 0)
                {
                    if (d.WaitUntilUtc.HasValue) return what + " not read in full: " + WaitText(d.WaitUntilUtc.Value);
                    part = GetAlone(ReportReq(device.Id, skip));
                }
                bool ok;
                int rows;
                long total;
                List<MobilePolicy> got = ReportRows(part, out ok, out rows, out total);
                Note(d, ReportPart, part, ScopeConfig);
                bool refused = part.Status == 401 || part.Status == 403;
                if (!ok && !part.Alone && !part.Lost && !refused && !d.WaitUntilUtc.HasValue)
                {
                    part = GetAlone(ReportReq(device.Id, skip));
                    got = ReportRows(part, out ok, out rows, out total);
                    Note(d, ReportPart, part, ScopeConfig);
                }
                lost = lost || part.Lost;
                if (!ok) return Why(what, ScopeConfig, part);
                foreach (MobilePolicy p in got) MobileReports.AddWorst(d.Profiles, p);
                skip += rows;
                if (rows == 0 || (total >= 0 ? skip >= total : rows < ReportTop)) return null;
            }
            return "Only the first " + skip.ToString(CultureInfo.InvariantCulture) + " rows of the profiles report were read.";
        }

        static List<MobilePolicy> ReportRows(Part part, out bool ok, out int rows, out long total)
        {
            ok = false;
            rows = 0;
            total = -1;
            if (!part.Ok) return null;
            List<MobilePolicy> l = MobileReports.ParseConfigReport(part.Json, out ok, out rows, out total);
            if (!ok) part.Message = NotUnderstood;
            return l;
        }

        // For the diagnostics: Graph answered, but not in a shape that is known here.
        const string NotUnderstood = "Answer not understood.";

        // Records what a read did (always) and the wait it asked for (when it did).
        void Note(MobileDetail d, string part, Part p, string needs)
        {
            if (p == null) return;
            d.Diag.Add(MobileDiag.Make(part, p.Method, p.Url, p.Status, p.Code, p.Message, p.Wait, needs));
            if (p.Wait.HasValue && (!d.WaitUntilUtc.HasValue || p.Wait.Value > d.WaitUntilUtc.Value)) d.WaitUntilUtc = p.Wait;
        }

        static BatchRequest Req(string id, string url)
        {
            BatchRequest r = new BatchRequest();
            r.Id = id;
            r.Url = url;
            return r;
        }

        // The calls in one batch. When the batch itself is refused, each call is sent alone. A call the batch gave no answer for
        // is sent alone too, except when Graph asked to wait: nothing is sent while it does.
        Dictionary<string, Part> Run(List<BatchRequest> reqs)
        {
            Dictionary<string, Part> res = new Dictionary<string, Part>();
            DateTime now = Clock();
            List<BatchAnswer> answers = null;
            try { answers = GraphBatch.Run(g, reqs, true); }
            catch (GraphWaitException w)
            {
                foreach (BatchRequest r in reqs) { Part t = FromRequest(r); t.Status = 429; t.Wait = w.RetryAfterUtc; t.Code = w.Code; res[r.Id] = t; }
                return res;
            }
            catch (Exception ex)
            {
                if (ConnectionLoss.Is(ex))
                {
                    foreach (BatchRequest r in reqs) res[r.Id] = LostPart(r, Say(ex));
                    return res;
                }
                answers = null;
            }
            bool waiting = false;
            string gone = null;
            DateTime until = DateTime.MinValue;
            foreach (BatchRequest r in reqs)
            {
                BatchAnswer a = null;
                if (answers != null) foreach (BatchAnswer x in answers) if (x.Id == r.Id) { a = x; break; }
                Part part;
                if (a == null || a.Status == 0)
                {
                    if (gone != null) part = LostPart(r, gone);
                    else if (waiting) { part = FromRequest(r); part.Status = 429; part.Wait = until; }
                    else part = GetAlone(r);
                }
                else
                {
                    part = FromRequest(r);
                    part.Status = a.Status;
                    part.Json = a.Json;
                    if (a.Throttled) part.Wait = now + a.RetryAfter.Value;
                    else if (!a.Ok) { part.Message = ErrorText(a.Json); part.Code = ErrorCode(a.Json); }
                    if (a.Ok && a.Json == null) part.Json = new Dictionary<string, object>();
                }
                if (part.Lost) gone = part.Message;
                if (part.Wait.HasValue) { waiting = true; if (part.Wait.Value > until) until = part.Wait.Value; }
                res[r.Id] = part;
            }
            return res;
        }

        static Part FromRequest(BatchRequest r)
        {
            Part p = new Part();
            p.Method = r.Method;
            p.Url = r.Url;
            return p;
        }

        static Part LostPart(BatchRequest r, string why)
        {
            Part p = FromRequest(r);
            p.Lost = true;
            p.Message = why;
            return p;
        }

        Part GetAlone(BatchRequest r)
        {
            Part part = FromRequest(r);
            part.Alone = true;
            try
            {
                part.Json = r.Method == "POST" ? g.Post(Beta + r.Url, r.Body) : g.Get(Beta + r.Url);
                part.Status = 200;
                if (part.Json == null) part.Json = new Dictionary<string, object>();
            }
            catch (GraphException ex)
            {
                if (ConnectionLoss.Is(ex)) return LostPart(r, Say(ex));
                part.Status = ex.Status == 0 ? 500 : ex.Status;
                part.Code = ex.Code;
                DateTime? until = WaitUntil(ex, Clock());
                if (until.HasValue) { part.Status = 429; part.Wait = until; }
                else part.Message = Say(ex);
            }
            catch (Exception ex)
            {
                if (ConnectionLoss.Is(ex)) return LostPart(r, Say(ex));
                part.Status = 500;
                part.Message = Say(ex);
            }
            return part;
        }

        static string ErrorText(Dictionary<string, object> json)
        {
            Dictionary<string, object> e = MobileText.Find(json, "error") as Dictionary<string, object>;
            string m = MobileText.Of(e, "message");
            return m.Length == 0 ? null : GraphClient.Sentence(GraphClient.Clean(m));
        }

        static string ErrorCode(Dictionary<string, object> json)
        {
            Dictionary<string, object> e = MobileText.Find(json, "error") as Dictionary<string, object>;
            string c = MobileText.Of(e, "code");
            return c.Length == 0 ? null : c;
        }

        // The one line for a part that could not be read: what, and the permission when that is the reason. Intune's own words
        // are shown as they are, never explained. The full account (endpoint, code) is in the diagnostics under the lists.
        string Why(string what, string scope, Part p)
        {
            if (p.Wait.HasValue || p.Status == 429) return what + " not read: " + WaitText(p.Wait ?? Clock());
            if (p.Status == 401 || p.Status == 403)
            {
                if (Has(scope) == false || LooksLikeScope(p.Message)) return what + " not read: the sign-in needs " + scope + ".";
                return what + " not read: Intune refused it (HTTP " + p.Status.ToString(CultureInfo.InvariantCulture) + "). The sign-in needs " + scope + " and the account an Intune role that can read it.";
            }
            if (p.Ok) return what + " not read: Intune's answer was in a shape TrackVice does not know.";
            string code = p.Code != null ? ", " + MobileDiag.SafeText(p.Code) : "";
            if (p.Status == 400 || p.Status == 404)
                return what + " not read: Intune " + (p.Status == 404 ? "did not find" : "refused") + " the request (HTTP " + p.Status.ToString(CultureInfo.InvariantCulture) + code + "). The endpoint is named under the lists.";
            return what + " not read: " + (p.Message ?? "HTTP " + p.Status.ToString(CultureInfo.InvariantCulture)) + (p.Message == null ? "." : "");
        }

        const string NoAppList = "App status not read: Intune has no app list for this phone yet.";

        // The apps of the phone. The answer of the batch is about this phone alone. Only when it did not come, and Graph did not
        // ask to wait, the list of the user is read and the entry of this phone taken.
        void ReadApps(MobileDetail d, MobileDevice device, Part primary, ref bool lost)
        {
            string needs = Has(ScopeDevices) == true ? ScopeDevices : ScopeConfig;
            string why;
            List<MobileApp> apps = AppsOf(primary, device.Id, needs, out why);
            Note(d, "Apps", primary, NeedsApps);
            bool refused = primary.Status == 401 || primary.Status == 403;
            if (apps == null && !lost && !refused && !d.WaitUntilUtc.HasValue && !string.IsNullOrEmpty(device.UserId))
            {
                Part list = GetAlone(Req("applist", AppsPath(device.UserId)));
                string listWhy;
                apps = AppsOf(list, device.Id, needs, out listWhy);
                Note(d, "Apps (list of the user)", list, NeedsApps);
                lost = lost || list.Lost;
                if (list.Ok || list.Wait.HasValue) why = listWhy;
            }
            if (apps == null)
            {
                d.Problems.Add(why);
                return;
            }
            // A shared app name table, read once per sign-in.
            Dictionary<string, string> names = null;
            if (!lost) foreach (MobileApp a in apps) if (a.Name.Length == 0) { names = AppNames(d); break; }
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (MobileApp a in apps)
            {
                if (a.Name.Length == 0 && names != null && a.AppId.Length > 0 && names.ContainsKey(a.AppId)) a.Name = MobileText.Clean(names[a.AppId]);
                if (a.Name.Length == 0) a.Name = a.AppId;
                if (!seen.Add(a.AppId.Length > 0 ? a.AppId : a.Name)) continue;
                d.Apps.Add(a);
            }
        }

        // The apps an answer gives for the phone, or null and why there are none.
        List<MobileApp> AppsOf(Part part, string deviceId, string needs, out string why)
        {
            why = null;
            if (!part.Ok) { why = Why("App status", needs, part); return null; }
            bool understood, found;
            List<MobileApp> got = MobileReports.ParseAppIntentStates(part.Json, deviceId, out understood, out found);
            if (found) return got;
            why = understood ? NoAppList : Why("App status", needs, part);
            part.Message = understood ? "No entry for this phone." : NotUnderstood;
            return null;
        }

        // The settings of the policies that are not fine, to name the setting to blame. Reads at most MaxSettingReads (3), in
        // one batch. Those with a problem come first, a profile and a compliance policy in turn; then those that are pending.
        void ReadSettings(MobileDetail d, string root)
        {
            List<BatchRequest> reqs = new List<BatchRequest>();
            Dictionary<string, MobilePolicy> byId = new Dictionary<string, MobilePolicy>();
            foreach (bool bad in new bool[] { true, false })
            {
                List<MobilePolicy> profiles = d.Profiles.FindAll(delegate (MobilePolicy p) { return Asks(p, bad); });
                List<MobilePolicy> compliance = d.Compliance.FindAll(delegate (MobilePolicy p) { return Asks(p, bad); });
                for (int i = 0; i < Math.Max(profiles.Count, compliance.Count); i++)
                {
                    if (i < profiles.Count) Want(reqs, byId, profiles[i], root + "/deviceConfigurationStates/");
                    if (i < compliance.Count) Want(reqs, byId, compliance[i], root + "/deviceCompliancePolicyStates/");
                }
            }
            if (reqs.Count == 0) return;
            // Graph asked to wait during this read: the settings are not asked for now.
            if (d.WaitUntilUtc.HasValue && d.WaitUntilUtc.Value > Clock()) return;
            Dictionary<string, Part> got = Run(reqs);
            string failed = null;
            int read = 0;
            foreach (BatchRequest r in reqs)
            {
                Part part = got[r.Id];
                MobilePolicy p = byId[r.Id];
                Note(d, "Settings", part, ScopeConfig);
                if (!part.Ok) { if (failed == null) failed = Why("Setting details", ScopeConfig, part); continue; }
                read++;
                p.Settings.AddRange(MobileReports.ParseSettingStates(part.Json, p.Kind));
            }
            if (read == 0 && failed != null) d.Problems.Add(failed);
        }

        static bool Asks(MobilePolicy p, bool bad)
        {
            if (p.Id.Length == 0 || p.Settings.Count > 0 || p.FromReport) return false;
            if (bad) return p.State == MobilePolicyState.Error || p.State == MobilePolicyState.Conflict || p.State == MobilePolicyState.NotCompliant;
            return p.State == MobilePolicyState.Pending;
        }

        void Want(List<BatchRequest> reqs, Dictionary<string, MobilePolicy> byId, MobilePolicy p, string prefix)
        {
            if (reqs.Count >= MaxSettingReads) return;
            string id = "s" + reqs.Count.ToString(CultureInfo.InvariantCulture);
            reqs.Add(Req(id, prefix + GraphLinks.Segment(p.Id) + "/settingStates"));
            byId[id] = p;
        }

        // ---------- app names ----------

        // The names of the assigned apps, read once per sign-in and kept in this source. Null when they could not be read. The
        // read is noted in the diagnostics of the phone that caused it.
        Dictionary<string, string> AppNames(MobileDetail d)
        {
            if (appNames != null) return appNames;
            if (Clock() < namesRetryUtc) return null;
            const string url = "https://graph.microsoft.com/v1.0/deviceAppManagement/mobileApps?$select=id,displayName&$filter=isAssigned eq true";
            try
            {
                appNames = IntuneLookup.Names(g, "https://graph.microsoft.com/v1.0/deviceAppManagement/mobileApps?$select=id,displayName&$filter=" + Uri.EscapeDataString("isAssigned eq true"));
                d.Diag.Add(MobileDiag.Make("App names", "GET", url, 200, null, null, null, ScopeApps));
            }
            catch (GraphException ex)
            {
                namesRetryUtc = Clock().AddSeconds(60);
                DateTime? until = WaitUntil(ex, Clock());
                d.Diag.Add(MobileDiag.Make("App names", "GET", url, until.HasValue ? 429 : (ex.Status == 0 ? 500 : ex.Status), ex.Code, ex.Message, until, ScopeApps));
            }
            catch (Exception) { namesRetryUtc = Clock().AddSeconds(60); }
            return appNames;
        }

        // The names are read again the next time an app needs one (sign-out, customer switch).
        public void ForgetNames()
        {
            appNames = null;
            namesRetryUtc = DateTime.MinValue;
        }

        // ---------- helpers ----------

        // True or false when the sign-in says which permissions it asked for, null when it does not (a fake, or unknown).
        bool? Has(string scope)
        {
            GraphClient gc = g as GraphClient;
            if (gc == null || string.IsNullOrEmpty(gc.Scopes)) return null;
            return gc.Scopes.IndexOf(scope, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        static bool LooksLikeScope(string message)
        {
            if (string.IsNullOrEmpty(message)) return false;
            return message.IndexOf("scope", StringComparison.OrdinalIgnoreCase) >= 0 || message.IndexOf("AADSTS65001", StringComparison.OrdinalIgnoreCase) >= 0
                || message.IndexOf("insufficient privileges", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        static DateTime? WaitUntil(GraphException ex, DateTime nowUtc)
        {
            GraphWaitException w = ex as GraphWaitException;
            if (w != null) return w.RetryAfterUtc;
            if (ex.RetryAfter.HasValue) return nowUtc + ex.RetryAfter.Value;
            if (ex.Status == 429 || ex.Status == 503) return nowUtc.AddSeconds(30);
            return null;
        }

        static string WaitText(DateTime untilUtc)
        {
            return "Microsoft Graph asked to wait. Reads again at " + untilUtc.ToLocalTime().ToString("HH:mm", CultureInfo.InvariantCulture) + ".";
        }

        static string Say(Exception ex)
        {
            string m = GraphClient.Sentence(GraphClient.Clean(ex.Message));
            return string.IsNullOrEmpty(m) ? "an unexpected error." : MobileText.Clean(m);
        }
    }
}
