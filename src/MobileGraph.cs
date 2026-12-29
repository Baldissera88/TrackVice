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
    public sealed class GraphMobileSource : IMobileSource, IMobileSteps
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
        // What the requests go out through. With the real sign-in it never waits inside a request and never sends one twice:
        // a wait comes back at once, and the part says until when (see Unhurried).
        readonly IGraph net;
        Dictionary<string, string> appNames;
        DateTime namesRetryUtc = DateTime.MinValue;

        // Set at sign-out and at a customer switch: a read that is on its way sends nothing more for the customer that was left.
        volatile bool gone;

        public void Abandon()
        {
            gone = true;
        }

        public bool Abandoned { get { return gone; } }

        public GraphMobileSource(IGraph graph)
        {
            g = graph;
            GraphClient c = graph as GraphClient;
            net = c != null ? (IGraph)new Unhurried(c) : graph;
        }

        // The sign-in for the reads of one phone. A read of the Watch kind waits up to ten seconds inside the request when Graph
        // asks to, and sends it again by itself. Here the page shows the wait per part and reads again once, when the time
        // Graph gave is over, so the request is sent as a read that never waits inline: the wait comes back at once.
        sealed class Unhurried : IGraph
        {
            readonly GraphClient c;

            public Unhurried(GraphClient client)
            {
                c = client;
            }

            public Dictionary<string, object> Get(string url)
            {
                return c.Get(url, GraphPriority.Names);
            }

            public Dictionary<string, object> Post(string url, string body)
            {
                return c.Post(url, body, GraphPriority.Names);
            }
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
                        // The answer for a tenant without Intune is the same for every form of the request.
                        if (ex.Status == 400 && !ex.NotForTenant && !(ex is GraphWaitException) && l.Devices.Count == 0 && v < variants.Count - 1) continue;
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
                // The customer was left while the list was read: the pages that are left are not asked for.
                if (gone) { l.Partial = true; return; }
                if (pages >= MaxPages)
                {
                    l.Partial = true;
                    l.Problems.Add("Showing the first " + l.Devices.Count.ToString("N0", CultureInfo.InvariantCulture) + " phones and tablets, from " + MaxPages.ToString(CultureInfo.InvariantCulture) + " pages of the list. The rest is only in Intune.");
                    return;
                }
                l.Requests++;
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
                    l.DevicesRead++;
                    MobileDevice m = MobileDevices.Parse(d, now);
                    if (m != null && seen.Add(m.Id)) l.Devices.Add(m);
                }
                url = GraphLinks.Next(r);
            }
        }

        void ListFailed(MobileList l, GraphException ex, DateTime now)
        {
            if (l.Devices.Count > 0) l.Partial = true;
            l.Raw = ex.Raw;
            if (ex.NotForTenant)
            {
                l.NotForTenant = true;
                l.Problems.Add(GraphClientErrors.NotForTenant);
                return;
            }
            DateTime? until = WaitUntil(ex, now);
            if (until.HasValue)
            {
                l.Throttled = true;
                l.WaitUntilUtc = until.Value;
                l.WaitStatus = ex.Status;
                l.Partial = true;
                l.Problems.Add(WaitText(until.Value, ex.Status));
                return;
            }
            if (ex.Status == 401 || ex.Status == 403)
            {
                if (ex.Status == 403 && Has(ScopeDevices) != false && !LooksLikeScope(ex.Message))
                {
                    l.NoRole = true;
                    l.Problems.Add("Intune refused to show devices to your account. Ask for an Intune role that can read devices, apps and configuration, such as Read Only Operator. " + GraphClientErrors.Pim);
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

        // The reads of one phone, each a step of its own so that every part shows as soon as its answer is there:
        //   1. One batch: deviceCompliancePolicyStates and deviceConfigurationStates of the managed device
        //      (Configuration.Read.All), users/{user id}/mobileAppIntentAndStates/{device id} (the apps assigned to the phone
        //      and their state; Configuration.Read.All or ManagedDevices.Read.All; a phone without a user is asked for with an
        //      empty user id) and, when the list had no enrolment profile, managedDevices/{id}?$select=enrollmentProfileName.
        //   2. Only when the apps of the phone did not come: the list users/{user id}/mobileAppIntentAndStates, and the names
        //      of the apps once per sign-in.
        //   3. reports/getConfigurationPoliciesReportForDevice, alone: every profile, Settings catalog included, as a table.
        //      It is not in the batch. A batch answers when its slowest call has answered, and the report is the slowest and
        //      the least certain inside a batch (its table can come back as text), so in the batch it held back the three
        //      answers the person waits for. Graph counts every call of a batch against its limit, so the batch saved no quota.
        //   4. One batch with the settings of at most MaxSettingReads policies that are not fine.
        // A call that Microsoft Graph asks to wait for keeps the other answers: only its part waits, until the time Graph
        // gave, and that endpoint is not asked for any phone before then. Nothing is sent twice inside one step.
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
            // The whole batch was told to wait: the sign-in knows it already.
            public bool Told;
            // No answer came because the connection is gone: nothing more is sent for this phone.
            public bool Lost;
            // Nothing was sent: the endpoint waits for Microsoft Graph.
            public bool NotSent;
            // How long the request took, the number of calls in its batch (0: alone) and when it went out.
            public long Ms = -1;
            public int Batch;
            public DateTime AtUtc;
            public bool Ok { get { return Json != null && Status >= 200 && Status < 300; } }
        }

        // Where the read of one phone stands between two requests.
        sealed class Job : IMobileRound
        {
            public void NewRound()
            {
                Lost = false;
                LostWhy = null;
                Crash = null;
            }

            // The connection is gone: nothing more is sent for this phone.
            public bool Lost;
            public string LostWhy;
            // The whole read failed in a way nobody expected: the one line for the person.
            public string Crash;
            // The apps of the phone did not come: the list of its user is asked next. AppsWhy is what the first answer said.
            public bool AskUserList;
            public string AppsWhy;
            // The apps came without names: the names are read next.
            public List<MobileApp> RawApps;
            // The rows of the profiles report so far, and where its next page begins.
            public List<MobilePolicy> Rows = new List<MobilePolicy>();
            public int ReportSkip, ReportPage;
        }

        // The time until which each endpoint (by part) is not asked, because Microsoft Graph asked to wait for it.
        readonly Dictionary<string, DateTime> holds = new Dictionary<string, DateTime>();
        // The HTTP status of the answer behind each hold.
        readonly Dictionary<string, int> holdStatus = new Dictionary<string, int>();

        // The person pressed Refresh this during a wait: the next reads are sent now. False when they did so a moment ago.
        public bool TryNow()
        {
            GraphClient c = g as GraphClient;
            if (c != null && !c.TryNow()) return false;
            lock (holds) holds.Clear();
            return true;
        }

        bool Held(string key, out DateTime until)
        {
            lock (holds)
            {
                if (holds.TryGetValue(key, out until) && until > Clock()) return true;
                holds.Remove(key);
            }
            until = DateTime.MinValue;
            return false;
        }

        void Hold(string key, DateTime until, int status)
        {
            lock (holds)
            {
                DateTime have;
                if (!holds.TryGetValue(key, out have) || until > have) { holds[key] = until; holdStatus[key] = status; }
            }
        }

        int StatusOfHold(string key)
        {
            int s;
            lock (holds) return holdStatus.TryGetValue(key, out s) && s > 0 ? s : 429;
        }

        // The time until which an endpoint waits, or null: for tests and for the page.
        public DateTime? HeldUntil(string partKey)
        {
            DateTime t;
            return Held(partKey, out t) ? t : (DateTime?)null;
        }

        // Everything about one phone in one call: every step, one after the other. Nothing is waited for and nothing is asked
        // twice; a part Graph asked to wait for says so. The page reads in steps instead (MobileReader).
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
            MobileSteps.Begin(d, true, d.ReadUtc);
            for (int i = 0; i < MaxSteps && Step(d); i++) { }
            return d;
        }

        // More steps than a phone can need: three requests, the pages of the report and the settings.
        const int MaxSteps = ReportPages + 12;

        // Sends the next request the detail still needs (the parts that are Reading) and puts the answer in. False when nothing
        // was left to send. Never throws for an expected problem: the part says what could not be read.
        public bool Step(MobileDetail d)
        {
            if (gone || d == null || d.Device == null || string.IsNullOrEmpty(d.Device.Id)) return false;
            Job job = d.Job as Job;
            if (job == null) { job = new Job(); d.Job = job; }
            bool did;
            try
            {
                did = StepNow(d, d.Device, job);
                if (did) EndIfNothingLeft(d, job);
            }
            catch (Exception ex)
            {
                job.Crash = "The phone could not be read: " + Say(ex);
                foreach (MobilePart p in d.Parts.All) if (p.State == MobilePartState.Reading) { p.State = MobilePartState.Failed; p.Why = null; }
                did = false;
            }
            Settle(d, job);
            return did;
        }

        bool StepNow(MobileDetail d, MobileDevice device, Job job)
        {
            MobileParts ps = d.Parts;
            string root = "/deviceManagement/managedDevices/" + GraphLinks.Segment(device.Id);
            bool haveUser = !string.IsNullOrEmpty(device.UserId);
            if (job.Lost) { GiveUp(d, job); return false; }

            // 1. The batch of the answers the person waits for.
            List<BatchRequest> first = new List<BatchRequest>();
            if (Due(d, ps.Compliance, "Compliance", ScopeConfig, Req("compliance", root + "/deviceCompliancePolicyStates"))) first.Add(Req("compliance", root + "/deviceCompliancePolicyStates"));
            if (Due(d, ps.Profiles, "Configuration profiles", ScopeConfig, Req("profiles", root + "/deviceConfigurationStates"))) first.Add(Req("profiles", root + "/deviceConfigurationStates"));
            BatchRequest appsReq = Req("apps", AppsPath(haveUser ? device.UserId : NoUserId) + "/" + GraphLinks.Segment(device.Id));
            if (!job.AskUserList && job.RawApps == null && Due(d, ps.Apps, "Apps", NeedsApps, appsReq)) first.Add(appsReq);
            // The list of phones often has no enrolment profile; the read of one phone has it.
            if (ps.Device.State == MobilePartState.Reading)
            {
                BatchRequest devReq = Req("device", root + "?$select=id,enrollmentProfileName");
                if (!string.IsNullOrEmpty(device.Profile)) Done(ps.Device, false);
                else if (Due(d, ps.Device, ProfilePart, ScopeDevices, devReq)) first.Add(devReq);
            }
            if (first.Count > 0)
            {
                Dictionary<string, Part> got = Run(first);
                foreach (Part x in got.Values) if (x.Lost) { job.Lost = true; job.LostWhy = x.Message; }
                if (got.ContainsKey("compliance")) TakeCompliance(d, got["compliance"]);
                if (got.ContainsKey("profiles")) TakeProfiles(d, got["profiles"]);
                if (got.ContainsKey("apps")) TakeApps(d, device, job, got["apps"]);
                if (got.ContainsKey("device"))
                {
                    Part dev = got["device"];
                    Note(d, ProfilePart, dev, ScopeDevices, ps.Device);
                    if (dev.Ok) { d.EnrollmentProfile = MobileText.Of(dev.Json, "enrollmentProfileName"); Done(ps.Device, true); }
                    else NotRead(ps.Device, null, dev);
                }
                return true;
            }

            // 2. What the apps still need: the list of the user when the phone's own entry did not come, then the names.
            if (ps.Apps.State == MobilePartState.Reading && job.AskUserList)
            {
                job.AskUserList = false;
                BatchRequest listReq = Req("applist", AppsPath(device.UserId));
                if (!Due(d, ps.Apps, "Apps (list of the user)", NeedsApps, listReq)) return true;
                Part list = GetAlone(listReq);
                string listWhy;
                List<MobileApp> apps = AppsOf(list, device.Id, AppsScope(), out listWhy);
                Note(d, "Apps (list of the user)", list, NeedsApps, ps.Apps);
                // A user with many devices: the entry of this phone can be on a later page.
                for (int page = 1; page < MaxUserPages && apps == null && list.Ok; page++)
                {
                    string more = NextPath(list);
                    if (more == null) break;
                    list = GetAlone(Req("applist", more));
                    apps = AppsOf(list, device.Id, AppsScope(), out listWhy);
                    Note(d, "Apps (list of the user)", list, NeedsApps, ps.Apps);
                }
                if (list.Lost) { job.Lost = true; job.LostWhy = list.Message; }
                if (apps == null) NotRead(ps.Apps, list.Ok || list.Wait.HasValue ? listWhy : job.AppsWhy, list);
                else GotApps(d, job, apps);
                return true;
            }
            if (ps.Apps.State == MobilePartState.Reading && job.RawApps != null)
            {
                List<MobileApp> raw = job.RawApps;
                job.RawApps = null;
                PutApps(d, raw, AppNames(d));
                return true;
            }

            // 3. The report that adds the Settings catalog profiles, one page a step.
            if (ps.Catalog.State == MobilePartState.Reading)
            {
                BatchRequest rep = ReportReq(device.Id, job.ReportSkip);
                if (!Due(d, ps.Catalog, ReportPart, ScopeConfig, rep)) return true;
                TakeReport(d, job, GetReport(rep));
                return true;
            }

            // 4. The settings of the policies that are not fine.
            if (ps.Settings.State == MobilePartState.Reading) return ReadSettings(d, root);
            return false;
        }

        // True when the part is asked for now. A part whose endpoint waits for Microsoft Graph is not sent: it waits too.
        bool Due(MobileDetail d, MobilePart part, string name, string needs, BatchRequest r)
        {
            if (part.State != MobilePartState.Reading) return false;
            DateTime until;
            if (!Held(part.Key, out until)) return true;
            Part p = FromRequest(r);
            p.Status = StatusOfHold(part.Key);
            p.Wait = until;
            p.NotSent = true;
            Note(d, name, p, needs, part);
            // The name of the enrolment profile and the settings have no line of their own: they come with the read after the wait.
            bool silent = part.Key == MobileParts.DeviceKey || part.Key == MobileParts.SettingsKey;
            NotRead(part, silent ? null : Why(WhatOf(part), needs, p), p);
            return false;
        }

        // The words the line of a part that was not read begins with.
        static string WhatOf(MobilePart part)
        {
            switch (part.Key)
            {
                case MobileParts.ComplianceKey: return "Compliance";
                case MobileParts.ProfilesKey: return "Configuration profiles";
                case MobileParts.CatalogKey: return CatalogWhat;
                case MobileParts.AppsKey: return "App status";
                case MobileParts.SettingsKey: return "Setting details";
                default: return ProfilePart;
            }
        }

        const string CatalogWhat = "Settings catalog profiles";

        void Done(MobilePart part, bool read)
        {
            part.State = MobilePartState.Read;
            part.Why = null;
            part.WaitUntilUtc = null;
            if (read) part.ReadUtc = Clock();
        }

        // The part did not come: it waits (and its endpoint with it) when Graph asked to, else it failed. What was read of it
        // before stays in the detail.
        void NotRead(MobilePart part, string why, Part p)
        {
            part.Why = why;
            if (p != null && (p.Wait.HasValue || p.Status == 429))
            {
                DateTime until = p.Wait ?? Clock();
                part.State = MobilePartState.Waiting;
                part.WaitUntilUtc = until;
                part.WaitStatus = p.Status;
                Hold(part.Key, until, p.Status);
                return;
            }
            part.State = MobilePartState.Failed;
            part.WaitUntilUtc = null;
        }

        // The connection is gone: every part still asked for says so, and nothing is sent.
        void GiveUp(MobileDetail d, Job job)
        {
            MobileParts ps = d.Parts;
            if (ps.Apps.State == MobilePartState.Reading && job.RawApps != null)
            {
                List<MobileApp> raw = job.RawApps;
                job.RawApps = null;
                PutApps(d, raw, appNames);
            }
            foreach (MobilePart part in ps.All)
            {
                if (part.State != MobilePartState.Reading) continue;
                if (part == ps.Settings || part == ps.Device) { Done(part, false); continue; }
                Part p = new Part();
                p.Lost = true;
                p.NotSent = true;
                p.Message = job.LostWhy;
                if (part == ps.Catalog) { p.Method = "POST"; p.Url = "/deviceManagement/reports/" + ConfigReport; Note(d, ReportPart, p, ScopeConfig, part); }
                NotRead(part, part == ps.Apps && job.AppsWhy != null ? job.AppsWhy : Why(WhatOf(part), ScopeConfig, p), p);
            }
            job.AskUserList = false;
        }

        // The lines for the person and the time to read again, from how the parts stand.
        static void Settle(MobileDetail d, Job job)
        {
            MobileParts ps = d.Parts;
            d.Problems.Clear();
            if (job.Crash != null) d.Problems.Add(job.Crash);
            if (ps.Compliance.Why != null) d.Problems.Add(ps.Compliance.Why);
            // The report has every kind of profile, so it is enough when the states could not be read, but not the other way round.
            if (ps.Catalog.Why != null) d.Problems.Add(ps.Profiles.Why ?? ps.Catalog.Why);
            if (ps.Apps.Why != null) d.Problems.Add(ps.Apps.Why);
            if (ps.Settings.Why != null) d.Problems.Add(ps.Settings.Why);
            d.WaitUntilUtc = ps.WaitUntilUtc;
        }

        void TakeCompliance(MobileDetail d, Part c)
        {
            MobilePart part = d.Parts.Compliance;
            Note(d, "Compliance", c, ScopeConfig, part);
            if (!c.Ok) { NotRead(part, Why("Compliance", ScopeConfig, c), c); return; }
            bool ok;
            List<MobilePolicy> got = MobileReports.ParsePolicyStates(c.Json, MobilePolicyKind.Compliance, out ok);
            if (!ok) { NotRead(part, "Compliance not read: Intune's answer was in a shape TrackVice does not know.", null); return; }
            d.Compliance.Clear();
            d.Compliance.AddRange(got);
            Done(part, true);
        }

        void TakeProfiles(MobileDetail d, Part p)
        {
            MobilePart part = d.Parts.Profiles;
            Note(d, "Configuration profiles", p, ScopeConfig, part);
            if (!p.Ok) { NotRead(part, Why("Configuration profiles", ScopeConfig, p), p); return; }
            bool ok;
            List<MobilePolicy> got = MobileReports.ParsePolicyStates(p.Json, MobilePolicyKind.Profile, out ok);
            if (!ok) { NotRead(part, "Configuration profiles not read: Intune's answer was in a shape TrackVice does not know.", null); return; }
            d.FromStates.Clear();
            d.FromStates.AddRange(got);
            Merge(d);
            Done(part, true);
        }

        // The profiles of the phone: those of deviceConfigurationStates, and the rows of the report added (a profile in both
        // keeps the worst state).
        static void Merge(MobileDetail d)
        {
            d.Profiles.Clear();
            foreach (MobilePolicy p in d.FromStates) d.Profiles.Add(MobileDetail.CopyOf(p));
            foreach (MobilePolicy p in d.FromCatalog) MobileReports.AddWorst(d.Profiles, MobileDetail.CopyOf(p));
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

        // One page of the report into the profiles. The part stays Reading while there are more pages.
        void TakeReport(MobileDetail d, Job job, Part part)
        {
            MobilePart cat = d.Parts.Catalog;
            bool ok;
            int rows;
            long total;
            List<MobilePolicy> got = ReportRows(part, out ok, out rows, out total);
            Note(d, ReportPart, part, ScopeConfig, cat);
            if (part.Lost) { job.Lost = true; job.LostWhy = part.Message; }
            if (!ok)
            {
                bool wait = part.Wait.HasValue || part.Status == 429;
                NotRead(cat, job.ReportPage > 0 && wait ? CatalogWhat + " not read in full: " + WaitText(part.Wait ?? Clock(), part.Status) : Why(CatalogWhat, ScopeConfig, part), part);
                // After the wait the report goes on at the page that did not come; any other failure starts it anew.
                if (!wait) { job.Rows = new List<MobilePolicy>(); job.ReportSkip = 0; job.ReportPage = 0; }
                return;
            }
            job.Rows.AddRange(got);
            job.ReportSkip += rows;
            job.ReportPage++;
            bool complete = rows == 0 || (total >= 0 ? job.ReportSkip >= total : rows < ReportTop);
            bool capped = !complete && job.ReportPage >= ReportPages;
            // The rows show page by page the first time; a later read replaces what is shown only when it is whole.
            if (complete || capped || cat.ReadUtc == DateTime.MinValue)
            {
                d.FromCatalog.Clear();
                d.FromCatalog.AddRange(job.Rows);
                Merge(d);
            }
            if (!complete && !capped) return;
            int read = job.ReportSkip;
            job.Rows = new List<MobilePolicy>();
            job.ReportSkip = 0;
            job.ReportPage = 0;
            Done(cat, true);
            // What was read is shown; the line under the lists says that it is not all.
            if (capped) cat.Why = "Only the first " + read.ToString(CultureInfo.InvariantCulture) + " rows of the profiles report were read.";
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

        // The most lines kept for one phone: a phone left open for a day does not grow without end.
        const int MaxDiag = 60;

        // Records what a read did: the answer, how long it took and how it went out.
        void Note(MobileDetail d, string part, Part p, string needs, MobilePart of)
        {
            if (p == null) return;
            GraphClient c = g as GraphClient;
            // Said to the sign-in for the calls inside a batch: a call sent alone has told it already.
            if (c != null && !p.Alone && !p.Told && !p.NotSent)
            {
                if (p.Status == 403) c.NoteDenied();
                else if (p.Status == 429) c.NoteThrottled();
            }
            MobileDiagLine l = MobileDiag.Make(part, p.Method, p.Url, p.Status, p.Code, p.Message, p.Wait, needs);
            l.Ms = p.Ms;
            l.Batch = p.Batch;
            l.NotSent = p.NotSent;
            l.AtUtc = p.AtUtc;
            l.Again = of != null && of.Retried && !p.NotSent;
            d.Diag.Add(l);
            if (d.Diag.Count > MaxDiag) d.Diag.RemoveRange(0, d.Diag.Count - MaxDiag);
        }

        static BatchRequest Req(string id, string url)
        {
            BatchRequest r = new BatchRequest();
            r.Id = id;
            r.Url = url;
            return r;
        }

        // The calls in one batch. When the batch itself is refused, each call is sent alone. A call the batch gave no answer for
        // is sent alone too, except when Graph asked to wait: nothing is sent while it does. A call inside the batch that Graph
        // asks to wait for keeps the answers of the others, and does not make every reader of the sign-in wait: Graph judged
        // each call by itself and answered the rest.
        Dictionary<string, Part> Run(List<BatchRequest> reqs)
        {
            Dictionary<string, Part> res = new Dictionary<string, Part>();
            DateTime now = Clock();
            List<BatchAnswer> answers = null;
            long ms = -1;
            try
            {
                answers = GraphBatch.Run(net, reqs, true, false);
                ms = Elapsed(now);
            }
            catch (GraphWaitException w)
            {
                ms = Elapsed(now);
                foreach (BatchRequest r in reqs) { Part t = FromRequest(r); t.Status = w.Status > 0 ? w.Status : 429; t.Told = true; t.Wait = w.RetryAfterUtc; t.Code = w.Code; t.Batch = reqs.Count; t.Ms = ms; t.AtUtc = now; res[r.Id] = t; }
                return res;
            }
            catch (Exception ex)
            {
                if (ConnectionLoss.Is(ex))
                {
                    foreach (BatchRequest r in reqs) { Part t = LostPart(r, Say(ex)); t.Batch = reqs.Count; t.AtUtc = now; res[r.Id] = t; }
                    return res;
                }
                answers = null;
            }
            bool waiting = false;
            string gone = null;
            DateTime until = DateTime.MinValue;
            int waitStatus = 429;
            // Graph counts its wait from its answer.
            DateTime answered = Clock();
            foreach (BatchRequest r in reqs)
            {
                BatchAnswer a = null;
                if (answers != null) foreach (BatchAnswer x in answers) if (x.Id == r.Id) { a = x; break; }
                Part part;
                if (a == null || a.Status == 0)
                {
                    if (gone != null) part = LostPart(r, gone);
                    else if (waiting) { part = FromRequest(r); part.Status = waitStatus; part.Wait = until; part.NotSent = true; }
                    else part = GetAlone(r);
                }
                else
                {
                    part = FromRequest(r);
                    part.Status = a.Status;
                    part.Json = a.Json;
                    part.Batch = reqs.Count;
                    part.Ms = ms;
                    part.AtUtc = now;
                    if (a.Throttled) part.Wait = answered + a.RetryAfter.Value;
                    else if (!a.Ok) { part.Message = ErrorText(a.Json); part.Code = ErrorCode(a.Json); }
                    if (a.Ok && a.Json == null) part.Json = new Dictionary<string, object>();
                }
                if (part.Lost) gone = part.Message;
                // Only a call that was sent alone and told to wait stops the calls after it: a wait inside the batch is its own.
                if (part.Wait.HasValue && part.Alone) { waiting = true; waitStatus = part.Status; if (part.Wait.Value > until) until = part.Wait.Value; }
                res[r.Id] = part;
            }
            return res;
        }

        // True once the report did not come in a batch of its own and came (or was at least tried) alone: it is then asked
        // for alone for the rest of the sign-in, so no phone pays for two requests.
        bool reportAlone;

        // The profiles report, in a request of its own, but as a batch of one. Sent plainly, a wait Microsoft Graph asks for
        // on the report makes every reader of the sign-in wait (the gate of the sign-in), so the next phone would wait for a
        // report it does not need yet. Inside a batch the wait is the report's own: only its part and its endpoint wait.
        // When the batch of one does not carry the report (refused, not understood, no answer), it is asked for alone once,
        // and from then on always alone.
        Part GetReport(BatchRequest rep)
        {
            if (reportAlone) return GetAlone(rep);
            List<BatchRequest> one = new List<BatchRequest>();
            one.Add(rep);
            Part p = Run(one)[rep.Id];
            // The batch itself was refused and the report went out alone already.
            if (p.Alone) { if (!p.Lost) reportAlone = true; return p; }
            if (p.Lost || p.Wait.HasValue || p.Status == 429 || p.Status == 401 || p.Status == 403) return p;
            bool understood = false;
            if (p.Ok)
            {
                int rows;
                long total;
                MobileReports.ParseConfigReport(p.Json, out understood, out rows, out total);
            }
            if (understood) return p;
            reportAlone = true;
            return GetAlone(rep);
        }

        long Elapsed(DateTime since)
        {
            double ms = (Clock() - since).TotalMilliseconds;
            return ms < 0 ? 0 : (long)ms;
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
            part.AtUtc = Clock();
            try
            {
                part.Json = r.Method == "POST" ? net.Post(Beta + r.Url, r.Body) : net.Get(Beta + r.Url);
                part.Status = 200;
                if (part.Json == null) part.Json = new Dictionary<string, object>();
            }
            catch (GraphException ex)
            {
                if (ConnectionLoss.Is(ex)) { Part lost = LostPart(r, Say(ex)); lost.Alone = true; lost.AtUtc = part.AtUtc; lost.Ms = Elapsed(part.AtUtc); return lost; }
                part.Status = ex.Status == 0 ? 500 : ex.Status;
                part.Code = ex.Code;
                DateTime? until = WaitUntil(ex, Clock());
                if (until.HasValue) { part.Status = ex.Status > 0 ? ex.Status : 429; part.Wait = until; }
                else part.Message = Say(ex);
            }
            catch (Exception ex)
            {
                if (ConnectionLoss.Is(ex)) { Part lost = LostPart(r, Say(ex)); lost.Alone = true; lost.AtUtc = part.AtUtc; lost.Ms = Elapsed(part.AtUtc); return lost; }
                part.Status = 500;
                part.Message = Say(ex);
            }
            part.Ms = Elapsed(part.AtUtc);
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
            if (p.Wait.HasValue || p.Status == 429) {
                DateTime until = p.Wait ?? Clock();
                // A long wait is not read after by itself (MobileReader.MaxAutoWait): the person does it.
                if (p.Status != 504 && until - Clock() >= MobileReader.MaxAutoWait) return what + " not read: " + GraphClientErrors.WaitWords(p.Status) + " until " + until.ToLocalTime().ToString("HH:mm", CultureInfo.InvariantCulture) + ". Refresh this reads it now.";
                return what + " not read: " + WaitText(until, p.Status);
            }
            if (p.Status == 401 || p.Status == 403)
            {
                if (Has(scope) == false || LooksLikeScope(p.Message)) return what + " not read: the sign-in needs " + scope + ".";
                return what + " not read: Intune refused it (HTTP " + p.Status.ToString(CultureInfo.InvariantCulture) + "). The sign-in needs " + scope + " and the account an Intune role that can read it. " + GraphClientErrors.Pim;
            }
            if (p.Ok) return what + " not read: Intune's answer was in a shape TrackVice does not know.";
            string code = p.Code != null ? ", " + MobileDiag.SafeText(p.Code) : "";
            if (p.Status == 400 || p.Status == 404)
                return what + " not read: Intune " + (p.Status == 404 ? "did not find" : "refused") + " the request (HTTP " + p.Status.ToString(CultureInfo.InvariantCulture) + code + "). The endpoint is named under the lists.";
            return what + " not read: " + (p.Message ?? "HTTP " + p.Status.ToString(CultureInfo.InvariantCulture)) + (p.Message == null ? "." : "");
        }

        // The most pages of the list of a user that are looked through for one phone.
        const int MaxUserPages = 5;

        // The next page of an answer as a path of the beta, or null.
        static string NextPath(Part p)
        {
            string url;
            try { url = GraphLinks.Next(p.Json); }
            catch (GraphException) { return null; }
            return url != null && url.StartsWith(Beta + "/", StringComparison.OrdinalIgnoreCase) ? url.Substring(Beta.Length) : null;
        }

        const string NoAppList = "App status not read: Intune has no app list for this phone yet.";

        string AppsScope()
        {
            return Has(ScopeDevices) == true ? ScopeDevices : ScopeConfig;
        }

        // The apps of the phone. The answer of the batch is about this phone alone. Only when it did not come, and Graph did not
        // ask to wait, the list of the user is read in the next step and the entry of this phone taken.
        void TakeApps(MobileDetail d, MobileDevice device, Job job, Part primary)
        {
            MobilePart part = d.Parts.Apps;
            string why;
            List<MobileApp> apps = AppsOf(primary, device.Id, AppsScope(), out why);
            Note(d, "Apps", primary, NeedsApps, part);
            if (apps != null) { GotApps(d, job, apps); return; }
            bool refused = primary.Status == 401 || primary.Status == 403;
            bool wait = primary.Wait.HasValue || primary.Status == 429;
            if (!job.Lost && !refused && !wait && !string.IsNullOrEmpty(device.UserId))
            {
                job.AskUserList = true;
                job.AppsWhy = why;
                return;
            }
            NotRead(part, why, primary);
        }

        // The apps are there. When one has no name and the names of the sign-in are not read yet, they are read in the next step.
        void GotApps(MobileDetail d, Job job, List<MobileApp> apps)
        {
            bool nameless = false;
            foreach (MobileApp a in apps) if (a.Name.Length == 0) { nameless = true; break; }
            if (nameless && appNames == null && !job.Lost && Clock() >= namesRetryUtc) { job.RawApps = apps; return; }
            PutApps(d, apps, nameless ? appNames : null);
        }

        void PutApps(MobileDetail d, List<MobileApp> apps, Dictionary<string, string> names)
        {
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            d.Apps.Clear();
            foreach (MobileApp a in apps)
            {
                if (a.Name.Length == 0 && names != null && a.AppId.Length > 0 && names.ContainsKey(a.AppId)) a.Name = MobileText.Clean(names[a.AppId]);
                if (a.Name.Length == 0) a.Name = a.AppId;
                if (!seen.Add(a.AppId.Length > 0 ? a.AppId : a.Name)) continue;
                d.Apps.Add(a);
            }
            Done(d.Parts.Apps, true);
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
        // True when a request was sent.
        bool ReadSettings(MobileDetail d, string root)
        {
            MobilePart part = d.Parts.Settings;
            Dictionary<string, MobilePolicy> byId = new Dictionary<string, MobilePolicy>();
            List<BatchRequest> reqs = SettingRequests(d, root, byId);
            if (reqs.Count == 0) { Done(part, false); return false; }
            if (!Due(d, part, "Settings", ScopeConfig, reqs[0])) return false;
            Dictionary<string, Part> got = Run(reqs);
            string failed = null;
            Part firstFailed = null;
            int read = 0;
            foreach (BatchRequest r in reqs)
            {
                Part x = got[r.Id];
                MobilePolicy p = byId[r.Id];
                Note(d, "Settings", x, ScopeConfig, part);
                if (!x.Ok) { if (failed == null) { failed = Why("Setting details", ScopeConfig, x); firstFailed = x; } continue; }
                read++;
                p.Settings.AddRange(MobileReports.ParseSettingStates(x.Json, p.Kind));
            }
            Merge(d);
            bool waits = firstFailed != null && (firstFailed.Wait.HasValue || firstFailed.Status == 429);
            if (firstFailed != null && (read == 0 || waits)) NotRead(part, waits ? null : failed, firstFailed);
            else Done(part, true);
            return true;
        }

        List<BatchRequest> SettingRequests(MobileDetail d, string root, Dictionary<string, MobilePolicy> byId)
        {
            List<BatchRequest> reqs = new List<BatchRequest>();
            foreach (bool bad in new bool[] { true, false })
            {
                List<MobilePolicy> profiles = d.FromStates.FindAll(delegate (MobilePolicy p) { return Asks(p, bad); });
                List<MobilePolicy> compliance = d.Compliance.FindAll(delegate (MobilePolicy p) { return Asks(p, bad); });
                for (int i = 0; i < Math.Max(profiles.Count, compliance.Count); i++)
                {
                    if (i < profiles.Count) Want(reqs, byId, profiles[i], root + "/deviceConfigurationStates/");
                    if (i < compliance.Count) Want(reqs, byId, compliance[i], root + "/deviceCompliancePolicyStates/");
                }
            }
            return reqs;
        }

        // When only the settings are left to ask for and no policy needs them, the read is over: the caller need not come back
        // for a step that sends nothing.
        void EndIfNothingLeft(MobileDetail d, Job job)
        {
            MobileParts ps = d.Parts;
            if (ps.Settings.State != MobilePartState.Reading || job.Lost) return;
            foreach (MobilePart p in ps.All) if (p != ps.Settings && p.State == MobilePartState.Reading) return;
            string root = "/deviceManagement/managedDevices/" + GraphLinks.Segment(d.Device.Id);
            if (SettingRequests(d, root, new Dictionary<string, MobilePolicy>()).Count == 0) Done(ps.Settings, false);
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
                DateTime t0 = Clock();
                appNames = IntuneLookup.Names(net, "https://graph.microsoft.com/v1.0/deviceAppManagement/mobileApps?$select=id,displayName&$filter=" + Uri.EscapeDataString("isAssigned eq true"));
                MobileDiagLine line = MobileDiag.Make("App names", "GET", url, 200, null, null, null, ScopeApps);
                line.Ms = Elapsed(t0);
                line.AtUtc = t0;
                d.Diag.Add(line);
            }
            catch (GraphException ex)
            {
                namesRetryUtc = Clock().AddSeconds(60);
                DateTime? until = WaitUntil(ex, Clock());
                d.Diag.Add(MobileDiag.Make("App names", "GET", url, ex.Status == 0 ? (until.HasValue ? 429 : 500) : ex.Status, ex.Code, ex.Message, until, ScopeApps));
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
            if (ex.Status == 429 || ex.Status == 503 || ex.Status == 504) return nowUtc.AddSeconds(30);
            return null;
        }

        static string WaitText(DateTime untilUtc, int status)
        {
            return GraphClientErrors.WaitWords(status) + ". Reads again at " + untilUtc.ToLocalTime().ToString("HH:mm", CultureInfo.InvariantCulture) + ".";
        }

        static string Say(Exception ex)
        {
            string m = GraphClient.Sentence(GraphClient.Clean(ex.Message));
            return string.IsNullOrEmpty(m) ? "an unexpected error." : MobileText.Clean(m);
        }
    }
}
