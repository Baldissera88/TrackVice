namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;

    // How an Intune enrolment shows in the page. The enrolment values of Android Enterprise are to verify (beta, names may
    // differ): anything not known is Unknown, never an error.
    public static class MobileModes
    {
        public static MobileMode Of(MobilePlatform platform, string enrollmentType, string agent, MobileOwner owner)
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
                // The policy controller of Google is the agent of a personal work profile.
                if (a.StartsWith("google", StringComparison.Ordinal) && owner == MobileOwner.Personal) return MobileMode.AeWorkProfilePersonal;
                if (e == "userenrollment" && a != "mdm" && a != "easmdm" && owner == MobileOwner.Personal) return MobileMode.AeWorkProfilePersonal;
                if ((a == "mdm" || a == "easmdm") && (e == "userenrollment" || e == "unknown" || e == "")) return MobileMode.AndroidDeviceAdmin;
                return MobileMode.Unknown;
            }
            switch (e)
            {
                case "applebulkwithuser":
                case "applebulkwithoutuser":
                    return MobileMode.AppleAde;
                case "appleuserenrollment":
                case "appleuserenrollmentwithserviceaccount":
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
            m.Mode = MobileModes.Of(p, MobileText.Of(d, "deviceEnrollmentType"), MobileText.Of(d, "managementAgent"), m.Owner);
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
        const string FullSelect = "id,deviceName,operatingSystem,osVersion,model,manufacturer,serialNumber,userId,userPrincipalName,userDisplayName,managedDeviceOwnerType,enrolledDateTime,lastSyncDateTime,complianceState,deviceEnrollmentType,managementAgent,enrollmentProfileName,isSupervised,joinType,managementState";
        // Without the properties that exist only in some versions of the beta.
        const string SafeSelect = "id,deviceName,operatingSystem,osVersion,model,manufacturer,serialNumber,userId,userPrincipalName,userDisplayName,managedDeviceOwnerType,enrolledDateTime,lastSyncDateTime,complianceState,deviceEnrollmentType,managementAgent";
        public const int PageSize = 999;

        // The most pages of the list that are read. 60 pages are about 60,000 phones.
        public int MaxPages = 60;
        // The most policies per phone whose settings are read to name the one to blame.
        public int MaxSettingReads = 8;
        public int AppRows = 500;
        public Func<DateTime> Clock = delegate { return DateTime.UtcNow; };
        // The report that lists the apps of a device; other names are tried in this order, then the apps fallback.
        public static string[] AppReports = { "retrieveDeviceAppInstallationStatusReport" };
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
                l.Problems.Add("The phones and tablets could not be read: " + Say(ex));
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
                    else l.Partial = true;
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
            l.Problems.Add("The phones and tablets could not be read: " + Say(ex));
        }

        // ---------- one phone ----------

        sealed class Part
        {
            public Dictionary<string, object> Json;
            public int Status;
            public string Message;
            public DateTime? Wait;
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

        void Fill(MobileDetail d, MobileDevice device)
        {
            string root = "/deviceManagement/managedDevices/" + GraphLinks.Segment(device.Id);
            List<BatchRequest> first = new List<BatchRequest>();
            first.Add(Req("compliance", root + "/deviceCompliancePolicyStates"));
            first.Add(Req("profiles", root + "/deviceConfigurationStates"));
            Dictionary<string, Part> got = Run(first);

            Part c = got["compliance"];
            if (c.Ok)
            {
                bool ok;
                d.Compliance.AddRange(MobileReports.ParsePolicyStates(c.Json, MobilePolicyKind.Compliance, out ok));
                if (!ok) d.Problems.Add("Compliance not read: Intune's answer was in a shape TrackVice does not know.");
            }
            else d.Problems.Add(Why("Compliance", ScopeConfig, c));

            Part p = got["profiles"];
            bool statesFailed = false;
            string statesWhy = null;
            if (p.Ok)
            {
                bool ok;
                d.Profiles.AddRange(MobileReports.ParsePolicyStates(p.Json, MobilePolicyKind.Profile, out ok));
                if (!ok) { statesFailed = true; statesWhy = "Configuration profiles not read: Intune's answer was in a shape TrackVice does not know."; }
            }
            else { statesFailed = true; statesWhy = Why("Configuration profiles", ScopeConfig, p); }

            // Settings catalog profiles are not in deviceConfigurationStates: the report of the device adds them.
            bool reportOk = MergeConfigReport(d, device);
            if (statesFailed && !reportOk) d.Problems.Add(statesWhy);

            ReadApps(d, device);
            ReadSettings(d, root);
        }

        static BatchRequest Req(string id, string url)
        {
            BatchRequest r = new BatchRequest();
            r.Id = id;
            r.Url = url;
            return r;
        }

        // The calls in one batch. When the batch itself is refused, each call is sent alone. A call the batch gave no answer for
        // is sent alone too.
        Dictionary<string, Part> Run(List<BatchRequest> reqs)
        {
            Dictionary<string, Part> res = new Dictionary<string, Part>();
            DateTime now = Clock();
            List<BatchAnswer> answers = null;
            try { answers = GraphBatch.Run(g, reqs, true); }
            catch (GraphWaitException w)
            {
                foreach (BatchRequest r in reqs) { Part t = new Part(); t.Status = 429; t.Wait = w.RetryAfterUtc; res[r.Id] = t; }
                return res;
            }
            catch (GraphException) { answers = null; }
            catch (Exception) { answers = null; }
            foreach (BatchRequest r in reqs)
            {
                BatchAnswer a = null;
                if (answers != null) foreach (BatchAnswer x in answers) if (x.Id == r.Id) { a = x; break; }
                Part part = new Part();
                if (a == null || a.Status == 0) part = GetAlone(r);
                else
                {
                    part.Status = a.Status;
                    part.Json = a.Json;
                    if (a.Throttled) part.Wait = now + a.RetryAfter.Value;
                    else if (!a.Ok) part.Message = ErrorText(a.Json);
                    if (a.Ok && a.Json == null) part.Json = new Dictionary<string, object>();
                }
                res[r.Id] = part;
            }
            return res;
        }

        Part GetAlone(BatchRequest r)
        {
            Part part = new Part();
            try
            {
                part.Json = g.Get(Beta + r.Url);
                part.Status = 200;
                if (part.Json == null) part.Json = new Dictionary<string, object>();
            }
            catch (GraphException ex)
            {
                part.Status = ex.Status == 0 ? 500 : ex.Status;
                DateTime? until = WaitUntil(ex, Clock());
                if (until.HasValue) { part.Status = 429; part.Wait = until; }
                else part.Message = Say(ex);
            }
            catch (Exception ex)
            {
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

        // The one line for a part that could not be read: what, and the permission when that is the reason. Intune's own words
        // are shown as they are, never explained.
        string Why(string what, string scope, Part p)
        {
            if (p.Wait.HasValue || p.Status == 429) return what + " not read: " + WaitText(p.Wait ?? Clock());
            if (p.Status == 401 || p.Status == 403)
            {
                if (Has(scope) == false || LooksLikeScope(p.Message)) return what + " not read: the sign-in needs " + scope + ".";
                return what + " not read: Intune refused it (HTTP " + p.Status.ToString(CultureInfo.InvariantCulture) + "). The sign-in needs " + scope + " and the account an Intune role that can read it.";
            }
            if (p.Ok) return what + " not read: Intune's answer was in a shape TrackVice does not know.";
            return what + " not read: " + (p.Message ?? "HTTP " + p.Status.ToString(CultureInfo.InvariantCulture)) + (p.Message == null ? "." : "");
        }

        bool MergeConfigReport(MobileDetail d, MobileDevice device)
        {
            try
            {
                Dictionary<string, object> r = g.Post(Beta + "/deviceManagement/reports/" + ConfigReport, MobileReports.ConfigReportBody(device.Id, AppRows));
                bool ok;
                List<MobilePolicy> rows = MobileReports.ParseConfigReport(r, out ok);
                if (!ok) return false;
                foreach (MobilePolicy np in rows)
                {
                    MobilePolicy have = null;
                    foreach (MobilePolicy x in d.Profiles)
                        if ((np.Id.Length > 0 && string.Equals(x.Id, np.Id, StringComparison.OrdinalIgnoreCase)) || (np.Id.Length == 0 && string.Equals(x.Name, np.Name, StringComparison.OrdinalIgnoreCase))) { have = x; break; }
                    if (have == null) d.Profiles.Add(np);
                }
                return true;
            }
            catch (Exception) { return false; }
        }

        void ReadApps(MobileDetail d, MobileDevice device)
        {
            string firstWhy = null;
            List<MobileApp> apps = null;
            long total = -1;
            foreach (string name in AppReports)
            {
                try
                {
                    Dictionary<string, object> r = g.Post(Beta + "/deviceManagement/reports/" + name, MobileReports.AppReportBody(device.Id, AppRows));
                    bool ok;
                    List<MobileApp> got = MobileReports.ParseAppReport(r, out ok, out total);
                    if (ok) { apps = got; break; }
                    if (firstWhy == null) firstWhy = "App status not read: Intune's answer was in a shape TrackVice does not know.";
                }
                catch (GraphException ex)
                {
                    if (firstWhy == null) firstWhy = Why("App status", ScopeApps, FromException(ex));
                }
                catch (Exception ex)
                {
                    if (firstWhy == null) firstWhy = "App status not read: " + Say(ex);
                }
            }
            if (apps == null)
            {
                // The old endpoint answers for a phone with a user only.
                if (device.UserId.Length > 0)
                {
                    try
                    {
                        Dictionary<string, object> r = g.Get(Beta + "/users/" + GraphLinks.Segment(device.UserId) + "/mobileAppIntentAndStates/" + GraphLinks.Segment(device.Id));
                        bool ok;
                        List<MobileApp> got = MobileReports.ParseAppFallback(r, out ok);
                        if (ok) apps = got;
                    }
                    catch (Exception) { }
                }
                if (apps == null)
                {
                    d.Problems.Add(firstWhy ?? "App status not read.");
                    return;
                }
            }
            Dictionary<string, string> names = null;
            foreach (MobileApp a in apps) if (a.Name.Length == 0) { names = AppNames(); break; }
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (MobileApp a in apps)
            {
                if (a.Name.Length == 0 && names != null && a.AppId.Length > 0 && names.ContainsKey(a.AppId)) a.Name = MobileText.Clean(names[a.AppId]);
                if (a.Name.Length == 0) a.Name = a.AppId;
                if (!seen.Add(a.AppId.Length > 0 ? a.AppId : a.Name)) continue;
                d.Apps.Add(a);
            }
            if (total > apps.Count) d.Problems.Add("Only the first " + apps.Count.ToString(CultureInfo.InvariantCulture) + " of " + total.ToString(CultureInfo.InvariantCulture) + " apps were read.");
        }

        static Part FromException(GraphException ex)
        {
            Part p = new Part();
            p.Status = ex.Status == 0 ? 500 : ex.Status;
            DateTime? until = WaitUntil(ex, DateTime.UtcNow);
            if (until.HasValue) { p.Status = 429; p.Wait = until; }
            p.Message = Say(ex);
            return p;
        }

        // The settings of the policies that are not fine, to name the setting to blame. Reads at most MaxSettingReads.
        void ReadSettings(MobileDetail d, string root)
        {
            List<BatchRequest> reqs = new List<BatchRequest>();
            Dictionary<string, MobilePolicy> byId = new Dictionary<string, MobilePolicy>();
            foreach (MobilePolicy p in d.Compliance) Want(reqs, byId, p, root + "/deviceCompliancePolicyStates/");
            foreach (MobilePolicy p in d.Profiles) Want(reqs, byId, p, root + "/deviceConfigurationStates/");
            if (reqs.Count == 0) return;
            Dictionary<string, Part> got = Run(reqs);
            string failed = null;
            int read = 0;
            foreach (BatchRequest r in reqs)
            {
                Part part = got[r.Id];
                MobilePolicy p = byId[r.Id];
                if (!part.Ok) { if (failed == null) failed = Why("Setting details", ScopeConfig, part); continue; }
                read++;
                p.Settings.AddRange(MobileReports.ParseSettingStates(part.Json, p.Kind));
            }
            if (read == 0 && failed != null) d.Problems.Add(failed);
        }

        void Want(List<BatchRequest> reqs, Dictionary<string, MobilePolicy> byId, MobilePolicy p, string prefix)
        {
            if (reqs.Count >= MaxSettingReads || p.Id.Length == 0 || p.Settings.Count > 0) return;
            if (p.State == MobilePolicyState.Ok || p.State == MobilePolicyState.NotApplicable) return;
            string id = "s" + reqs.Count.ToString(CultureInfo.InvariantCulture);
            reqs.Add(Req(id, prefix + GraphLinks.Segment(p.Id) + "/settingStates"));
            byId[id] = p;
        }

        // ---------- app names ----------

        // The names of the assigned apps, read once and kept in this source. Null when they could not be read.
        Dictionary<string, string> AppNames()
        {
            if (appNames != null) return appNames;
            if (Clock() < namesRetryUtc) return null;
            try
            {
                appNames = IntuneLookup.Names(g, "https://graph.microsoft.com/v1.0/deviceAppManagement/mobileApps?$select=id,displayName&$filter=" + Uri.EscapeDataString("isAssigned eq true"));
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
