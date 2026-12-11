namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Text;
    using System.Text.RegularExpressions;

    // One assignment of a remediation: who gets it, whether the remediation script runs, and when.
    public sealed class HealthAssignment
    {
        public ScriptAssignment Target = new ScriptAssignment();
        // An assignment filter on the target: its ID and "include" or "exclude". Empty when there is none.
        public string FilterId = "", FilterType = "";
        public bool RunRemediation;
        // Hourly, Daily or RunOnce, with the fields of each.
        public string Schedule = Hourly;
        public int Interval = 1;
        public bool UseUtc;
        public string Time = "", Date = "";

        public const string Hourly = "deviceHealthScriptHourlySchedule", Daily = "deviceHealthScriptDailySchedule", Once = "deviceHealthScriptRunOnceSchedule";
    }

    // Adds the remediation "TrackVice status" to Intune and assigns it, every hour, detection only. This is the whole
    // setup of the destination "Intune only": nothing is made outside Intune and nothing secret goes to a device.
    public sealed class StatusSetup
    {
        public const string Url = IntuneStatusReader.ScriptsUrl;
        // Reading and changing remediations is part of the same permission as platform scripts.
        public const string Scope = IntuneScripts.ScriptScope;

        static readonly Regex RxTime = new Regex(@"^\d{2}:\d{2}(:\d{2}(\.\d{1,7})?)?$", RegexOptions.CultureInvariant);
        static readonly Regex RxDate = new Regex(@"^\d{4}-\d{2}-\d{2}$", RegexOptions.CultureInvariant);

        readonly IWeb web;
        readonly Func<string> token;

        public StatusSetup(IWeb web, Func<string> token)
        {
            this.web = web;
            this.token = token;
        }

        WebReply Send(string method, string url, object body)
        {
            return web.Send(WebCall.Json(method, url, token(), body == null ? null : SetupJson.Write(body)));
        }

        static SetupException Fail(WebReply r, string doing)
        {
            // Without the licence for Remediations Intune refuses with a text of its own; it is passed on with what it means.
            SetupException e = IntuneSetup.Fail(r, doing);
            string low = (e.Message ?? "").ToLowerInvariant();
            if (low.Contains("licens") || low.Contains("proactive") || low.Contains("endpoint analytics"))
                return new SetupException(e.Message + " Remediations need Windows Enterprise E3 or E5 (also in Microsoft 365 F3, E3 and E5), Education A3 or A5, or Windows VDA for the users of the devices, and an Intune administrator must have confirmed the licence once under Devices > Scripts and remediations.", r.Status, "");
            return e;
        }

        static List<Dictionary<string, object>> Values(WebReply r)
        {
            List<Dictionary<string, object>> l = new List<Dictionary<string, object>>();
            List<object> v = ImeJson.Get(r.Json, "value") as List<object>;
            if (v != null) foreach (object o in v) { Dictionary<string, object> d = o as Dictionary<string, object>; if (d != null) l.Add(d); }
            return l;
        }

        // The ID of the remediation with this name, or null.
        public string Find(string name)
        {
            string url = Url + "?$select=id,displayName";
            for (int page = 0; page < 20 && !string.IsNullOrEmpty(url); page++)
            {
                WebReply r = Send("GET", url, null);
                if (r.Status != 200) throw Fail(r, "read the remediations");
                foreach (Dictionary<string, object> d in Values(r))
                {
                    string id = Http.Str(d, "id");
                    if (string.Equals((Http.Str(d, "displayName") ?? "").Trim(), name, StringComparison.OrdinalIgnoreCase) && GraphClient.IsGuid(id)) return id;
                }
                url = IntuneSetup.NextLink(r.Json);
            }
            return null;
        }

        // The remediation as Intune takes it: detection only, as SYSTEM, 64-bit, no signature check.
        public static Dictionary<string, object> Body(string name, string script)
        {
            string problem = StatusScript.Problem(script);
            if (problem != null) throw new SetupException(problem + " It was not sent to Intune.");
            return SetupJson.Obj(
                "@odata.type", "#microsoft.graph.deviceHealthScript",
                "displayName", name,
                "description", StatusScript.Description,
                "publisher", StatusScript.Publisher,
                "runAsAccount", "system",
                "enforceSignatureCheck", false,
                "runAs32Bit", false,
                "detectionScriptContent", Convert.ToBase64String(new UTF8Encoding(false).GetBytes(script)),
                "remediationScriptContent", "",
                "roleScopeTagIds", SetupJson.List("0"));
        }

        public string Create(string name, string script)
        {
            WebReply r = Send("POST", Url, Body(name, script));
            if (r.Status != 201 && r.Status != 200) throw Fail(r, "add the remediation " + name);
            string id = Http.Str(r.Json, "id");
            if (!GraphClient.IsGuid(id)) throw new SetupException("Microsoft Graph did not return the ID of the new remediation.");
            return id;
        }

        // New content for a remediation that is there. Its scope tags are left as they are.
        public void Update(string id, string name, string script)
        {
            Dictionary<string, object> body = Body(name, script);
            body.Remove("roleScopeTagIds");
            WebReply r = Send("PATCH", Url + "/" + IntuneScripts.Segment(id), body);
            if (r.Status != 200 && r.Status != 204) throw Fail(r, "change the remediation " + name);
        }

        // The detection script of a remediation that is there, or null when Intune does not return it.
        public string DetectionScript(string id)
        {
            bool remediation;
            return Scripts(id, out remediation);
        }

        // Its detection script, or null when Intune does not return it whole; remediation: it has a remediation script.
        public string Scripts(string id, out bool remediation)
        {
            WebReply r = Send("GET", Url + "/" + IntuneScripts.Segment(id), null);
            if (r.Status != 200) throw Fail(r, "read the remediation");
            remediation = StatusScript.Decode(Http.Str(r.Json, "remediationScriptContent")).Trim().Length > 0
                || (Http.Str(r.Json, "remediationScriptContent") ?? "").Length > StatusScript.MaxBytes * 2;
            string b64 = Http.Str(r.Json, "detectionScriptContent");
            if (string.IsNullOrEmpty(b64) || b64.Length > StatusScript.MaxBytes * 2) return null;
            string text = StatusScript.Decode(b64);
            return text.Length == 0 ? null : text;
        }

        // Every remediation with this name, the IDs Intune lists, in its order.
        public List<string> FindAll(string name)
        {
            List<string> ids = new List<string>();
            string url = Url + "?$select=id,displayName";
            for (int page = 0; page < 20 && !string.IsNullOrEmpty(url); page++)
            {
                WebReply r = Send("GET", url, null);
                if (r.Status != 200) throw Fail(r, "read the remediations");
                foreach (Dictionary<string, object> d in Values(r))
                {
                    string id = Http.Str(d, "id");
                    if (string.Equals((Http.Str(d, "displayName") ?? "").Trim(), name, StringComparison.OrdinalIgnoreCase) && GraphClient.IsGuid(id)) ids.Add(id.ToLowerInvariant());
                }
                url = IntuneSetup.NextLink(r.Json);
            }
            return ids;
        }

        // True when the text is the script of this TrackVice, whatever the line ends.
        public static bool IsOurs(string script)
        {
            return StatusScript.IsKnown(script);
        }

        // Every assignment the remediation has. One that TrackVice does not know how to send back as it is gives an
        // error, because the assign action replaces them all.
        public List<HealthAssignment> Assignments(string id)
        {
            List<HealthAssignment> l = new List<HealthAssignment>();
            string url = Url + "/" + IntuneScripts.Segment(id) + "/assignments";
            for (int page = 0; page < 20 && !string.IsNullOrEmpty(url); page++)
            {
                WebReply r = Send("GET", url, null);
                if (r.Status != 200) throw Fail(r, "read the assignments of the remediation");
                foreach (Dictionary<string, object> d in Values(r)) l.Add(Parse(d));
                url = IntuneSetup.NextLink(r.Json);
            }
            return l;
        }

        static string TypeName(string odata)
        {
            string t = (odata ?? "").Trim();
            int dot = t.LastIndexOf('.');
            return dot >= 0 ? t.Substring(dot + 1) : t.TrimStart('#');
        }

        public static HealthAssignment Parse(Dictionary<string, object> assignment)
        {
            HealthAssignment a = new HealthAssignment();
            Dictionary<string, object> t = ImeJson.Get(assignment, "target") as Dictionary<string, object>;
            if (t == null) throw new SetupException("The remediation has an assignment without a target. Change its assignments in Intune.");
            a.Target = ScriptChecker.Parse(t);
            string type = TypeName(a.Target.OdataType);
            bool known = type == "groupAssignmentTarget" || type == "exclusionGroupAssignmentTarget" || type == "allDevicesAssignmentTarget" || type == "allLicensedUsersAssignmentTarget";
            bool group = a.Target.Kind == TargetKind.Group || a.Target.Kind == TargetKind.Exclusion;
            if (!known || (group && !GraphClient.IsGuid(a.Target.GroupId)))
                throw new SetupException("The remediation " + StatusScript.Name + " has an assignment TrackVice cannot keep (" + (type.Length > 0 ? Txt.Short(type, 80) : "no type") + "). Change its assignments in Intune.");
            string filter = Http.Str(t, "deviceAndAppManagementAssignmentFilterId") ?? "";
            string filterType = (Http.Str(t, "deviceAndAppManagementAssignmentFilterType") ?? "").Trim();
            if (GraphClient.IsGuid(filter) && (filterType == "include" || filterType == "exclude"))
            {
                a.FilterId = filter;
                a.FilterType = filterType;
            }
            else if (filter.Length > 0 && filterType.Length > 0 && filterType != "none")
                throw new SetupException("The remediation " + StatusScript.Name + " has an assignment with a filter TrackVice cannot keep. Change its assignments in Intune.");
            a.RunRemediation = string.Equals(Http.Str(assignment, "runRemediationScript"), "true", StringComparison.OrdinalIgnoreCase);
            Dictionary<string, object> s = ImeJson.Get(assignment, "runSchedule") as Dictionary<string, object>;
            string st = TypeName(Http.Str(s, "@odata.type"));
            if (s == null || st.Length == 0)
            {
                // No schedule is what Intune keeps for "daily" made in old versions of the portal. It is sent back as none.
                a.Schedule = "";
                return a;
            }
            if (st != HealthAssignment.Hourly && st != HealthAssignment.Daily && st != HealthAssignment.Once)
                throw new SetupException("The remediation " + StatusScript.Name + " has an assignment with a schedule TrackVice cannot keep (" + Txt.Short(st, 80) + "). Change its assignments in Intune.");
            a.Schedule = st;
            long interval = ImeJson.Long(ImeJson.Get(s, "interval")) ?? 1;
            a.Interval = (int)Math.Max(1, Math.Min(365, interval));
            a.UseUtc = string.Equals(Http.Str(s, "useUtc"), "true", StringComparison.OrdinalIgnoreCase);
            string time = (Http.Str(s, "time") ?? "").Trim(), date = (Http.Str(s, "date") ?? "").Trim();
            if (RxTime.IsMatch(time)) a.Time = time;
            if (RxDate.IsMatch(date)) a.Date = date;
            return a;
        }

        public static HealthAssignment Hourly(string groupId)
        {
            HealthAssignment a = new HealthAssignment();
            a.Target.GroupId = groupId;
            a.Target.Kind = TargetKind.Group;
            return a;
        }

        public static Dictionary<string, object> AssignBody(List<HealthAssignment> keep)
        {
            List<object> l = new List<object>();
            foreach (HealthAssignment a in keep)
            {
                Dictionary<string, object> t;
                if (a.Target.Kind == TargetKind.AllDevices) t = SetupJson.Obj("@odata.type", "#microsoft.graph.allDevicesAssignmentTarget");
                else if (a.Target.Kind == TargetKind.AllUsers) t = SetupJson.Obj("@odata.type", "#microsoft.graph.allLicensedUsersAssignmentTarget");
                else t = SetupJson.Obj("@odata.type", a.Target.Kind == TargetKind.Exclusion ? "#microsoft.graph.exclusionGroupAssignmentTarget" : "#microsoft.graph.groupAssignmentTarget", "groupId", a.Target.GroupId);
                if (a.FilterId.Length > 0)
                {
                    t["deviceAndAppManagementAssignmentFilterId"] = a.FilterId;
                    t["deviceAndAppManagementAssignmentFilterType"] = a.FilterType;
                }
                Dictionary<string, object> one = SetupJson.Obj("target", t, "runRemediationScript", a.RunRemediation);
                if (a.Schedule.Length > 0)
                {
                    Dictionary<string, object> s = SetupJson.Obj("@odata.type", "#microsoft.graph." + a.Schedule, "interval", a.Interval);
                    if (a.Schedule != HealthAssignment.Hourly)
                    {
                        s["useUtc"] = a.UseUtc;
                        if (a.Time.Length > 0) s["time"] = a.Time;
                    }
                    if (a.Schedule == HealthAssignment.Once && a.Date.Length > 0) s["date"] = a.Date;
                    one["runSchedule"] = s;
                }
                l.Add(one);
            }
            return SetupJson.Obj("deviceHealthScriptAssignments", l);
        }

        public void Assign(string id, List<HealthAssignment> assignments)
        {
            WebReply r = Send("POST", Url + "/" + IntuneScripts.Segment(id) + "/assign", AssignBody(assignments));
            if (r.Status != 204 && r.Status != 200) throw Fail(r, "assign the remediation");
        }
    }

    // What "Status through Intune" chose and made for one customer. Nothing is sent before Run.
    public sealed class StatusSetupRun
    {
        public ScriptTarget Target = ScriptTarget.NewGroup;
        public TenantGroup Chosen;
        public DirectoryGroup Group;
        public bool GroupReused, Existed, Replaced, Assigned, Finished;
        public string ScriptId = "";
        // The group made for ScriptTarget.NewGroup, as the Names card of Set up a customer chose it. Empty: AddCustomerRun.GroupName.
        public string GroupName = "";
        public readonly List<string> Done = new List<string>();

        public string GroupToMake
        {
            get { return string.IsNullOrEmpty((GroupName ?? "").Trim()) ? AddCustomerRun.GroupName : GroupName.Trim(); }
        }

        // What keeps Run from starting, or null.
        public string Problem()
        {
            if (Target == ScriptTarget.ChosenGroup && (Chosen == null || string.IsNullOrEmpty(Chosen.Id))) return "Search for the group and pick it, or choose another assignment.";
            return null;
        }

        // Exactly what will be made.
        public List<string> Plan()
        {
            List<string> l = new List<string>();
            string what = "In Intune: the remediation " + StatusScript.Name + " (detection script only, system context, 64-bit, no signature check)";
            if (Target == ScriptTarget.NewGroup)
            {
                l.Add("In Intune: the dynamic device group " + GroupToMake + ", or the one with that name.");
                l.Add(what + ", assigned to that group, every hour.");
            }
            else if (Target == ScriptTarget.ChosenGroup) l.Add(what + (Chosen != null ? ", assigned to the group " + Chosen.Name : ", assigned to the group you pick") + ", every hour. No group is made.");
            else l.Add(what + ", not assigned. You assign it in Intune: schedule Hourly, every 1 hour.");
            l.Add("Nothing outside Intune: no storage, no link and no key on the devices. The script reads the registry and writes one line Intune keeps.");
            return l;
        }

        // The group and the remediation. One that is there gets new content only when replace says yes, and keeps every
        // assignment it has: the group is added to them.
        public void Run(IntuneSetup api, StatusSetup status, Func<bool> replace)
        {
            string p = Problem();
            if (p != null) throw new SetupException(p);
            if (Target == ScriptTarget.NewGroup)
            {
                string rule;
                Group = api.FindGroup(GroupToMake, out rule);
                GroupReused = Group != null;
                if (Group == null) Group = api.CreateGroup(GroupToMake, AddCustomerRun.GroupRule);
                if (GroupReused && !string.Equals((rule ?? "").Trim(), AddCustomerRun.GroupRule, StringComparison.OrdinalIgnoreCase))
                    Done.Add("Group " + GroupToMake + ", there already. It is not the dynamic group TrackVice makes (" + (string.IsNullOrEmpty(rule) ? "members are assigned" : "rule " + Txt.Short(rule.Trim(), 200)) + "): check who can change its members in Intune");
                else Done.Add("Group " + GroupToMake + (GroupReused ? ", there already" : ", dynamic"));
            }
            else if (Target == ScriptTarget.ChosenGroup) Group = Chosen.ToDirectoryGroup();

            string script = StatusScript.Text;
            // With more than one of the name, the one that has this script is taken; otherwise the first.
            List<string> named = status.FindAll(StatusScript.Name);
            ScriptId = named.Count > 0 ? named[0] : "";
            if (named.Count > 1)
            {
                foreach (string id in named) if (StatusSetup.IsOurs(status.DetectionScript(id))) { ScriptId = id; break; }
                Done.Add("Intune has " + named.Count.ToString(CultureInfo.InvariantCulture) + " remediations named " + StatusScript.Name + ". TrackVice uses " + ScriptId + "; delete the others in Intune");
            }
            Existed = ScriptId.Length > 0;
            if (!Existed)
            {
                ScriptId = status.Create(StatusScript.Name, script);
                Done.Add("Remediation " + StatusScript.Name);
            }
            else if (replace())
            {
                status.Update(ScriptId, StatusScript.Name, script);
                Replaced = true;
                Done.Add("Remediation " + StatusScript.Name + ", script replaced with version " + StatusScript.Version.ToString(CultureInfo.InvariantCulture));
            }
            else Done.Add("Remediation " + StatusScript.Name + ", there already, script kept");

            if (Group != null && Existed && !Replaced)
            {
                // A remediation with this name that someone else made can hold any script, and it would run as System on
                // every device of the group. It is assigned only when its script is this one.
                // Fail closed: assigned only when its script was read whole and is this one, and it has no remediation script.
                bool remediation;
                string theirs = status.Scripts(ScriptId, out remediation);
                if (theirs == null)
                    throw new SetupException("Intune did not return the script of the remediation " + StatusScript.Name + ", so TrackVice cannot check that it is its own. Nothing was assigned. Run again and choose to replace the script, or check it in Intune.");
                if (!StatusSetup.IsOurs(theirs))
                    throw new SetupException("The remediation " + StatusScript.Name + " in Intune has another script: an older TrackVice, or one changed by someone. Nothing was assigned. Run again and choose to replace the script, or check it in Intune.");
                if (remediation)
                    throw new SetupException("The remediation " + StatusScript.Name + " in Intune has a remediation script, which TrackVice never adds. Nothing was assigned. Run again and choose to replace the script, or check it in Intune.");
            }
            if (Group != null)
            {
                if (!GraphClient.IsGuid(Group.Id)) throw new SetupException("The group has no ID Intune can be given.");
                List<HealthAssignment> have = Existed ? status.Assignments(ScriptId) : new List<HealthAssignment>();
                bool there = false;
                foreach (HealthAssignment a in have)
                    if (a.Target.Kind == TargetKind.Group && string.Equals(a.Target.GroupId, Group.Id, StringComparison.OrdinalIgnoreCase)) there = true;
                if (!there)
                {
                    have.Add(StatusSetup.Hourly(Group.Id));
                    status.Assign(ScriptId, have);
                    Assigned = true;
                    Done.Add("Assigned to " + Group.Name + ", every hour");
                }
                else Done.Add("Assigned to " + Group.Name + " already");
            }
            else Done.Add("Not assigned. Assign it in Intune, schedule Hourly");
            Finished = true;
        }

        // What happens next, in the words of the result page.
        public static string Next
        {
            get { return "Devices pick the remediation up at their next restart or within 8 hours, and during Autopilot a few minutes into device setup. Then the script runs every hour. Choose the customer at the top, then Devices > Intune / cloud > Autopilot in Intune. Test with one device before you rely on it: Intune may pass new statuses on less often than every hour."; }
        }
    }
}

namespace TrackVice
{
    using System.Collections.Generic;

    // The answers of a made-up tenant for Status through Intune, for the demo and screenshots: no remediation yet, then
    // the one made. Sign-in and groups are those of the Add customer demo.
    public sealed class DemoStatusWeb : IWeb
    {
        public const string MadeId = "d3a1c0de-5e7a-4c1d-9b2e-00000000a001";
        readonly IWeb inner = new DemoAddCustomerWeb();
        bool made;
        public readonly List<WebCall> Calls = new List<WebCall>();

        public WebReply Send(WebCall c)
        {
            Calls.Add(c);
            string u = c.Url;
            if (u.StartsWith(StatusSetup.Url, System.StringComparison.Ordinal))
            {
                if (c.Method == "GET" && u.Contains("?$select="))
                    return new WebReply(200, made ? "{\"value\":[{\"id\":\"" + MadeId + "\",\"displayName\":\"" + StatusScript.Name + "\"}]}" : "{\"value\":[]}");
                if (c.Method == "GET" && u.EndsWith("/assignments", System.StringComparison.Ordinal)) return new WebReply(200, "{\"value\":[]}");
                if (c.Method == "POST" && u.EndsWith("/assign", System.StringComparison.Ordinal)) return new WebReply(204, "");
                if (c.Method == "POST" && u == StatusSetup.Url) { made = true; return new WebReply(201, "{\"id\":\"" + MadeId + "\"}"); }
                if (c.Method == "PATCH") return new WebReply(204, "");
                if (c.Method == "GET" && u.EndsWith("/" + MadeId, System.StringComparison.Ordinal))
                    return new WebReply(200, "{\"id\":\"" + MadeId + "\",\"detectionScriptContent\":\"" + System.Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(StatusScript.Text)) + "\"}");
            }
            return inner.Send(c);
        }
    }
}
