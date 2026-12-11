namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;

    // What TrackVice put in a customer's Intune, read live: the platform script TrackVice agent (by its name and the ID
    // this PC saved) with its assignments, the remediation TrackVice status (only when its script is TrackVice's), and
    // the group TrackVice - Autopilot devices, offered for deletion only when TrackVice made it and it is empty or only
    // TrackVice uses it.
    public sealed class OffboardIntune
    {
        // The extra permissions to see what else is assigned to the group. Without them a group with members is kept.
        public const string UsageScopes = LookupChoice.ConfigScope + " " + LookupChoice.AppScope;
        public const string GroupMarkDescription = "Devices registered with Windows Autopilot. Made by TrackVice for the TrackVice agent.";
        public const string GroupMarkNickname = "trackvice-autopilot-devices";
        public const int MaxMemberPages = 10;

        // Where TrackVice looks for other things assigned to the group: the URL and the name field.
        static readonly string[][] UsageLists =
        {
            new string[] { "https://graph.microsoft.com/beta/deviceManagement/deviceConfigurations?$select=id,displayName&$expand=assignments", "displayName", "configuration profile" },
            new string[] { "https://graph.microsoft.com/beta/deviceManagement/configurationPolicies?$select=id,name&$expand=assignments", "name", "settings catalog profile" },
            new string[] { "https://graph.microsoft.com/beta/deviceManagement/deviceCompliancePolicies?$select=id,displayName&$expand=assignments", "displayName", "compliance policy" },
            new string[] { "https://graph.microsoft.com/beta/deviceManagement/groupPolicyConfigurations?$select=id,displayName&$expand=assignments", "displayName", "administrative template" },
            new string[] { "https://graph.microsoft.com/beta/deviceAppManagement/mobileApps?$select=id,displayName&$expand=assignments", "displayName", "app" },
        };

        readonly IWeb web;
        readonly Func<string> token;
        // A token with UsageScopes, or null when the sign-in has none.
        readonly Func<string> usage;

        public OffboardIntune(IWeb web, Func<string> token, Func<string> usageToken)
        {
            this.web = web;
            this.token = token;
            usage = usageToken;
        }

        WebReply Get(string url, Func<string> t)
        {
            return web.Send(WebCall.Json("GET", url, t(), null));
        }

        WebReply Send(string method, string url, object body)
        {
            return web.Send(WebCall.Json(method, url, token(), body == null ? null : SetupJson.Write(body)));
        }

        static List<Dictionary<string, object>> Values(Dictionary<string, object> j)
        {
            List<Dictionary<string, object>> l = new List<Dictionary<string, object>>();
            List<object> v = ImeJson.Get(j, "value") as List<object>;
            if (v != null) foreach (object o in v) { Dictionary<string, object> d = o as Dictionary<string, object>; if (d != null) l.Add(d); }
            return l;
        }

        List<Dictionary<string, object>> All(string url, Func<string> t, string doing)
        {
            List<Dictionary<string, object>> l = new List<Dictionary<string, object>>();
            for (int page = 0; page < 20 && !string.IsNullOrEmpty(url); page++)
            {
                WebReply r = Get(url, t);
                if (r.Status != 200) throw IntuneSetup.Fail(r, doing);
                l.AddRange(Values(r.Json));
                url = IntuneSetup.NextLink(r.Json);
            }
            return l;
        }

        // ---------- what is there ----------

        public sealed class Script
        {
            public string Id = "", Name = "", FileName = "", Description = "";
            public bool SavedId;
            // Found by the old name only: nothing says it is this customer's.
            public bool Unsure;
            public readonly List<ScriptAssignment> Assignments = new List<ScriptAssignment>();
            public readonly List<string> Targets = new List<string>();
        }

        public sealed class Group
        {
            public string Id = "", Name = "", Description = "", Nickname = "", Rule = "";
            public int Members = -1;
            public bool MoreMembers;
            // The things that are not TrackVice's and are assigned to the group; null when that could not be read.
            public List<string> UsedBy;
            // The IDs of TrackVice's own scripts, left out when the users are read again.
            public ICollection<string> Ours;

            public bool MadeByTrackVice
            {
                get
                {
                    return string.Equals(Nickname, GroupMarkNickname, StringComparison.OrdinalIgnoreCase)
                        && string.Equals((Description ?? "").Trim(), GroupMarkDescription, StringComparison.Ordinal)
                        && string.Equals((Rule ?? "").Trim(), AddCustomerRun.GroupRule, StringComparison.OrdinalIgnoreCase);
                }
            }

            public string MembersText
            {
                get
                {
                    if (Members < 0) return "members not known";
                    return (MoreMembers ? "more than " : "") + Members.ToString(CultureInfo.InvariantCulture) + (Members == 1 && !MoreMembers ? " member" : " members");
                }
            }
        }

        // The platform script of this customer, found as Check my setup finds it (ScriptNames.Pick): the ID this PC
        // saved, its name "TrackVice agent · <customer>", its description, or the old name "TrackVice agent".
        public List<Script> Scripts(string customer, string savedId)
        {
            return Scripts(customer, savedId, null);
        }

        // title: the name Set up a customer chose for the script (Customer.Names.ScriptTitle), looked for after the saved ID.
        // A script found by it that carries no TrackVice mark is shown as unsure and not ticked.
        public List<Script> Scripts(string customer, string savedId, string title)
        {
            List<Script> l = new List<Script>();
            List<Dictionary<string, object>> all = All(IntuneScripts.ScriptsUrl + "?$select=id,displayName,description,fileName", token, "read the platform scripts");
            FoundScript f = ScriptNames.Pick(all, customer, savedId, string.IsNullOrEmpty(title) || title.Trim().Length == 0 ? null : title.Trim());
            if (f != null && !ScriptNames.IsTrackVice(f.Name, f.Description)) f.Unsure = true;
            if (f != null)
            {
                Script s = new Script();
                s.Id = f.Id;
                s.Name = f.Name.Trim();
                s.FileName = f.FileName;
                s.Description = f.Description;
                s.SavedId = !string.IsNullOrEmpty(savedId) && string.Equals(f.Id, savedId, StringComparison.OrdinalIgnoreCase);
                s.Unsure = f.Unsure;
                l.Add(s);
            }
            foreach (Script s in l)
            {
                WebReply r = Get(IntuneScripts.ScriptsUrl + "/" + IntuneScripts.Segment(s.Id) + "/assignments", token);
                if (r.Status != 200) throw IntuneSetup.Fail(r, "read the assignments of the platform script " + s.Name);
                foreach (Dictionary<string, object> a in Values(r.Json))
                {
                    Dictionary<string, object> t = ImeJson.Get(a, "target") as Dictionary<string, object>;
                    if (t == null) continue;
                    ScriptAssignment sa = ScriptChecker.Parse(t);
                    s.Assignments.Add(sa);
                    s.Targets.Add(TargetText(sa));
                }
            }
            return l;
        }

        string TargetText(ScriptAssignment a)
        {
            if (a.Kind == TargetKind.AllDevices) return "All devices";
            if (a.Kind == TargetKind.AllUsers) return "All users";
            string name = GroupName(a.GroupId);
            return a.Kind == TargetKind.Exclusion ? name + " (excluded)" : name;
        }

        // The name of a group, or its ID when it cannot be read.
        public string GroupName(string id)
        {
            if (string.IsNullOrEmpty(id)) return "a group";
            try
            {
                WebReply r = Get(IntuneSetup.GroupsUrl + "/" + IntuneScripts.Segment(id) + "?$select=id,displayName", token);
                if (r.Status == 200) return Http.Str(r.Json, "displayName") ?? id;
            }
            catch (Exception) { }
            return id;
        }

        // The group recorded for the customer (its ID, then its name, as Set up a customer saved them), else the group
        // with the fixed name TrackVice - Autopilot devices: with its marks, members and other users, or null.
        public Group FindGroup(ICollection<string> ourIds)
        {
            return FindGroup(ourIds, null, null, null);
        }

        // assigned: the groups TrackVice's script and remediation are assigned to. When the recorded group and the
        // names find nothing (the group was renamed in Entra ID, or the status setup recorded nothing), the first of them
        // that carries TrackVice's marks is the one.
        public Group FindGroup(ICollection<string> ourIds, string groupId, string groupName, ICollection<string> assigned)
        {
            const string select = "$select=id,displayName,description,mailNickname,membershipRule,groupTypes";
            Group g = null;
            if (GraphClient.IsGuid(groupId))
            {
                WebReply r = Get(IntuneSetup.GroupsUrl + "/" + IntuneScripts.Segment(groupId.Trim()) + "?" + select, token);
                if (r.Status == 200) g = GroupOf(r.Json);
                else if (r.Status != 404) throw IntuneSetup.Fail(r, "read the group " + (string.IsNullOrEmpty(groupName) ? groupId : groupName));
            }
            List<string> names = new List<string>();
            if (!string.IsNullOrEmpty(groupName) && groupName.Trim().Length > 0) names.Add(groupName.Trim());
            if (!names.Exists(delegate (string n) { return string.Equals(n, AddCustomerRun.GroupName, StringComparison.OrdinalIgnoreCase); })) names.Add(AddCustomerRun.GroupName);
            foreach (string name in names)
            {
                if (g != null) break;
                string url = IntuneSetup.GroupsUrl + "?$filter=" + Uri.EscapeDataString("displayName eq '" + name.Replace("'", "''") + "'") + "&" + select;
                WebReply r = Get(url, token);
                if (r.Status != 200) throw IntuneSetup.Fail(r, "read the groups");
                foreach (Dictionary<string, object> d in Values(r.Json))
                {
                    if (!string.Equals(Http.Str(d, "displayName"), name, StringComparison.OrdinalIgnoreCase)) continue;
                    g = GroupOf(d);
                    if (g != null) break;
                }
            }
            if (g == null && assigned != null)
                foreach (string id in assigned)
                {
                    if (!GraphClient.IsGuid(id) || string.Equals(id, groupId, StringComparison.OrdinalIgnoreCase)) continue;
                    WebReply r = Get(IntuneSetup.GroupsUrl + "/" + IntuneScripts.Segment(id) + "?" + select, token);
                    if (r.Status != 200) continue;
                    Group c = GroupOf(r.Json);
                    if (c != null && c.MadeByTrackVice) { g = c; break; }
                }
            if (g == null) return null;
            g.Ours = ourIds;
            CountMembers(g);
            g.UsedBy = UsedBy(g.Id, ourIds);
            return g;
        }

        static Group GroupOf(Dictionary<string, object> d)
        {
            if (d == null || string.IsNullOrEmpty(Http.Str(d, "id"))) return null;
            Group g = new Group();
            g.Id = Http.Str(d, "id");
            g.Name = Http.Str(d, "displayName") ?? "";
            g.Description = Http.Str(d, "description") ?? "";
            g.Nickname = Http.Str(d, "mailNickname") ?? "";
            g.Rule = Http.Str(d, "membershipRule") ?? "";
            return g;
        }

        // The groups the remediation is assigned to; none when they cannot be read.
        List<string> RemediationGroups(string id)
        {
            List<string> l = new List<string>();
            try
            {
                WebReply r = Get(IntuneStatusReader.ScriptsUrl + "/" + IntuneScripts.Segment(id) + "/assignments", token);
                if (r.Status != 200) return l;
                foreach (Dictionary<string, object> a in Values(r.Json))
                {
                    Dictionary<string, object> t = ImeJson.Get(a, "target") as Dictionary<string, object>;
                    if (t == null) continue;
                    ScriptAssignment sa = ScriptChecker.Parse(t);
                    if (sa.Kind == TargetKind.Group && !string.IsNullOrEmpty(sa.GroupId)) l.Add(sa.GroupId);
                }
            }
            catch (Exception) { }
            return l;
        }

        void CountMembers(Group g)
        {
            string url = IntuneSetup.GroupsUrl + "/" + IntuneScripts.Segment(g.Id) + "/members?$select=id&$top=999";
            int n = 0;
            for (int page = 0; !string.IsNullOrEmpty(url); page++)
            {
                if (page >= MaxMemberPages) { g.MoreMembers = true; break; }
                WebReply r = Get(url, token);
                if (r.Status != 200) { g.Members = -1; return; }
                n += Values(r.Json).Count;
                url = IntuneSetup.NextLink(r.Json);
            }
            g.Members = n;
        }

        // What else is assigned to the group: platform scripts and remediations (with the sign-in), and profiles,
        // compliance policies and apps (with the usage token). TrackVice's own are left out. Null when a list could not
        // be read, since then TrackVice cannot say nothing else uses it.
        List<string> UsedBy(string groupId, ICollection<string> ourIds)
        {
            List<string> l = new List<string>();
            bool known = true;
            known &= Scan(IntuneScripts.ScriptsUrl + "?$select=id,displayName&$expand=assignments", "displayName", "platform script", groupId, ourIds, token, l);
            known &= Scan(IntuneStatusReader.ScriptsUrl + "?$select=id,displayName&$expand=assignments", "displayName", "remediation", groupId, ourIds, token, l);
            if (usage == null) known = false;
            else foreach (string[] u in UsageLists) known &= Scan(u[0], u[1], u[2], groupId, ourIds, usage, l);
            return known ? l : null;
        }

        bool Scan(string url, string nameField, string kind, string groupId, ICollection<string> ourIds, Func<string> t, List<string> found)
        {
            List<Dictionary<string, object>> items;
            try { items = All(url, t, "read the " + kind + "s"); }
            catch (Exception) { return false; }
            foreach (Dictionary<string, object> d in items)
            {
                string id = Http.Str(d, "id") ?? "";
                if (ourIds != null && ourIds.Contains(id.ToLowerInvariant())) continue;
                List<object> asg = ImeJson.Get(d, "assignments") as List<object>;
                if (asg == null) continue;
                foreach (object o in asg)
                {
                    Dictionary<string, object> t2 = ImeJson.Get(o as Dictionary<string, object>, "target") as Dictionary<string, object>;
                    if (string.Equals(Http.Str(t2, "groupId"), groupId, StringComparison.OrdinalIgnoreCase))
                    {
                        found.Add(kind + " " + (Http.Str(d, nameField) ?? id));
                        break;
                    }
                }
            }
            return true;
        }

        // ---------- the tenant ----------

        public sealed class TenantInfo
        {
            public string Id = "";
            public readonly List<string> Domains = new List<string>();
        }

        public const string OrganizationUrl = "https://graph.microsoft.com/v1.0/organization?$select=id,verifiedDomains";

        // The tenant of the sign-in with its verified domains, or null when it cannot be read.
        public TenantInfo Organization()
        {
            try
            {
                WebReply r = Get(OrganizationUrl, token);
                if (r.Status != 200) return null;
                List<Dictionary<string, object>> v = Values(r.Json);
                if (v.Count != 1) return null;
                TenantInfo t = new TenantInfo();
                t.Id = Http.Str(v[0], "id") ?? "";
                List<object> ds = ImeJson.Get(v[0], "verifiedDomains") as List<object>;
                if (ds != null) foreach (object o in ds) { string n = Http.Str(o as Dictionary<string, object>, "name"); if (!string.IsNullOrEmpty(n)) t.Domains.Add(n.Trim()); }
                return GraphClient.IsGuid(t.Id) ? t : null;
            }
            catch (Exception) { return null; }
        }

        // Null when the sign-in is known to be to the customer's tenant; else why tenant-wide items (the remediation, the
        // group, a script with the old name) stay. tid: the tenant ID in the token, or null.
        public static string TenantRefusal(Customer c, TenantInfo t, string tid)
        {
            string want = (c.Tenant ?? "").Trim();
            string have = t != null ? t.Id : (tid ?? "");
            if (want.Length == 0) return "No tenant is recorded for " + c.Name + " on this PC, so TrackVice cannot tell that this sign-in is to its tenant. The remediation, the group and a script with the old name are shared by the whole tenant and stay";
            if (GraphClient.IsGuid(want))
            {
                if (GraphClient.IsGuid(have) && string.Equals(want, have, StringComparison.OrdinalIgnoreCase)) return null;
                if (!GraphClient.IsGuid(have)) return "TrackVice could not read which tenant this sign-in is to, so the tenant-wide items stay";
                return "The sign-in is to the tenant " + have + ", not " + c.Name + "'s tenant " + want + ". The tenant-wide items stay";
            }
            if (t == null) return "TrackVice could not read the domains of the tenant of this sign-in to match " + want + ", so the tenant-wide items stay";
            foreach (string d in t.Domains) if (string.Equals(d, want, StringComparison.OrdinalIgnoreCase)) return null;
            return "The sign-in is to a tenant without the domain " + want + ", which is " + c.Name + "'s. The tenant-wide items stay";
        }

        // ---------- changes ----------

        public string Unassign(Script s)
        {
            WebReply r = Send("POST", IntuneScripts.ScriptsUrl + "/" + IntuneScripts.Segment(s.Id) + "/assign", SetupJson.Obj("deviceManagementScriptAssignments", SetupJson.List()));
            if (r.Status == 404) return "The platform script " + s.Name + " is not in Intune any more";
            if (r.Status != 200 && r.Status != 204) throw IntuneSetup.Fail(r, "remove the assignments of the platform script " + s.Name);
            return "Removed every assignment of the platform script " + s.Name + ": devices no longer get it";
        }

        public string DeleteScript(Script s)
        {
            WebReply r = Send("DELETE", IntuneScripts.ScriptsUrl + "/" + IntuneScripts.Segment(s.Id), null);
            if (r.Status == 404) return "The platform script " + s.Name + " was deleted already";
            if (r.Status != 200 && r.Status != 204) throw IntuneSetup.Fail(r, "delete the platform script " + s.Name);
            return "Deleted the platform script " + s.Name + " with its assignments";
        }

        public string DeleteRemediation(string id)
        {
            WebReply r = Send("DELETE", IntuneStatusReader.ScriptsUrl + "/" + IntuneScripts.Segment(id), null);
            if (r.Status == 404) return "The remediation " + StatusScript.Name + " was deleted already";
            if (r.Status != 200 && r.Status != 204) throw IntuneSetup.Fail(r, "delete the remediation " + StatusScript.Name);
            return "Deleted the remediation " + StatusScript.Name + " with its assignments";
        }

        // Reads the group again just before: it must still carry TrackVice's marks.
        public string DeleteGroup(Group g)
        {
            WebReply r = Get(IntuneSetup.GroupsUrl + "/" + IntuneScripts.Segment(g.Id) + "?$select=id,displayName,description,mailNickname,membershipRule", token);
            if (r.Status == 404) return "The group " + g.Name + " was deleted already";
            if (r.Status != 200) throw IntuneSetup.Fail(r, "read the group " + g.Name);
            Group now = new Group();
            now.Description = Http.Str(r.Json, "description") ?? "";
            now.Nickname = Http.Str(r.Json, "mailNickname") ?? "";
            now.Rule = Http.Str(r.Json, "membershipRule") ?? "";
            now.Id = g.Id;
            now.Name = g.Name;
            CountMembers(now);
            now.UsedBy = UsedBy(g.Id, g.Ours);
            string no = GroupRefusal(now, null);
            if (no != null) throw new SetupException(no.TrimEnd('.') + ". It changed since it was read, so it was not deleted.");
            r = Send("DELETE", IntuneSetup.GroupsUrl + "/" + IntuneScripts.Segment(g.Id), null);
            if (r.Status == 404) return "The group " + g.Name + " was deleted already";
            if (r.Status != 200 && r.Status != 204) throw IntuneSetup.Fail(r, "delete the group " + g.Name);
            return "Deleted the group " + g.Name + ". Entra ID keeps a deleted group for 30 days";
        }

        // ---------- the plan ----------

        // The refusal for the group, or null when it may be deleted.
        public static string GroupRefusal(Group g, string sharedWith)
        {
            if (!g.MadeByTrackVice) return "TrackVice did not make this group, or it was changed (its description, mail nickname or rule differ from what TrackVice sets). A group someone else made is never deleted";
            if (sharedWith != null) return sharedWith;
            if (g.UsedBy != null && g.UsedBy.Count > 0) return "It is also assigned to " + string.Join(", ", g.UsedBy.ToArray()) + ". Those would lose their devices";
            if (g.UsedBy == null) return "It has " + g.MembersText + ", and TrackVice could not read every script, profile, policy and app to be sure nothing else is assigned to it. Delete it in Intune when you know it is only TrackVice's";
            if (g.Members < 0) return "Its members could not be read";
            return null;
        }

        // The Intune items for the customer. savedScriptId: the ID this PC saved; sharedWith: why nothing tenant-wide is
        // deleted (the remediation, the group, a script with the old name): the tenant is not known to be the customer's, or
        // another customer on this PC uses the same tenant, or null.
        public List<OffboardItem> Plan(string customer, string savedScriptId, string sharedWith)
        {
            return Plan(customer, savedScriptId, sharedWith, null, null, null);
        }

        public List<OffboardItem> Plan(string customer, string savedScriptId, string sharedWith, string groupId, string groupName)
        {
            return Plan(customer, savedScriptId, sharedWith, groupId, groupName, null);
        }

        // groupId, groupName: the group recorded for the customer, which may have another name than the fixed one.
        public List<OffboardItem> Plan(string customer, string savedScriptId, string sharedWith, string groupId, string groupName, string scriptTitle)
        {
            List<OffboardItem> l = new List<OffboardItem>();
            List<Script> scripts = Scripts(customer, savedScriptId, scriptTitle);
            StatusSetup status = new StatusSetup(web, token);
            List<string> rem = new List<string>();
            List<string> foreignRem = new List<string>();
            foreach (string id in status.FindAll(StatusScript.Name))
            {
                string text = null;
                try { text = status.DetectionScript(id); }
                catch (Exception) { text = null; }
                if (StatusSetup.IsOurs(text)) rem.Add(id);
                else foreignRem.Add(id);
            }
            HashSet<string> ours = new HashSet<string>();
            foreach (Script s in scripts) ours.Add(s.Id.ToLowerInvariant());
            foreach (string id in rem) ours.Add(id.ToLowerInvariant());
            List<string> assigned = new List<string>();
            foreach (Script s in scripts)
                foreach (ScriptAssignment a in s.Assignments)
                    if (a.Kind == TargetKind.Group && !string.IsNullOrEmpty(a.GroupId) && !assigned.Contains(a.GroupId)) assigned.Add(a.GroupId);
            foreach (string id in rem) foreach (string gid in RemediationGroups(id)) if (!assigned.Contains(gid)) assigned.Add(gid);
            Group g = FindGroup(ours, groupId, groupName, assigned);

            if (scripts.Count == 0) l.Add(Nothing("intune-script", 20, "Platform script " + ScriptNames.Name(customer), "Not in Intune"));
            foreach (Script s in scripts)
            {
                Script one = s;
                string where = s.Targets.Count == 0 ? "not assigned" : "assigned to " + string.Join(", ", s.Targets.ToArray());
                string detail = "File " + (s.FileName.Length > 0 ? s.FileName : "not named") + ", " + where + (s.SavedId ? ". The ID this PC saved when it added it" : "") + (s.Unsure ? ". Found by its old name only: nothing in it says it is " + customer + "'s, so it is not ticked" : "") + ".";
                // A script with the old name serves every customer of the tenant; one named for this customer is only its own.
                if (sharedWith != null && string.Equals(s.Name, ScriptNames.Legacy, StringComparison.OrdinalIgnoreCase))
                {
                    l.Add(OffboardItem.No(OffboardArea.Intune, 20, "intune-script-" + s.Id, "Platform script " + s.Name, sharedWith));
                    continue;
                }
                if (s.Assignments.Count > 0)
                    l.Add(OffboardItem.Do(OffboardArea.Intune, 20, "intune-assign-" + s.Id, "Remove the assignments of " + s.Name, "Now " + where + ". Devices stop getting the script.", !s.Unsure, delegate { return Unassign(one); }));
                OffboardItem del = OffboardItem.Do(OffboardArea.Intune, 21, "intune-script-" + s.Id, "Delete the platform script " + s.Name, detail, !s.Unsure, delegate { return DeleteScript(one); });
                del.Deletes = true;
                l.Add(del);
            }
            foreach (string id in rem)
            {
                string one = id;
                if (sharedWith != null) { l.Add(OffboardItem.No(OffboardArea.Intune, 22, "intune-rem-" + id, "Remediation " + StatusScript.Name, sharedWith)); continue; }
                OffboardItem d = OffboardItem.Do(OffboardArea.Intune, 22, "intune-rem-" + id, "Delete the remediation " + StatusScript.Name, "Its detection script is the one TrackVice writes. Deleting it removes its assignments.", true, delegate { return DeleteRemediation(one); });
                d.Deletes = true;
                l.Add(d);
            }
            foreach (string id in foreignRem)
                l.Add(OffboardItem.No(OffboardArea.Intune, 22, "intune-rem-" + id, "Remediation " + StatusScript.Name, "Its script is not the one TrackVice writes, so it is someone else's"));
            if (g == null) l.Add(Nothing("intune-group", 23, "Group " + (!string.IsNullOrEmpty(groupName) && groupName.Trim().Length > 0 ? groupName.Trim() : AddCustomerRun.GroupName), "Not in Entra ID"));
            else
            {
                Group one = g;
                string refusal = GroupRefusal(g, sharedWith);
                string title = "Delete the group " + g.Name;
                string detail = "Made by TrackVice, dynamic, " + g.MembersText + (g.UsedBy != null ? ", nothing else assigned to it" : "") + ". Devices only leave the group; nothing on them changes.";
                if (refusal != null) l.Add(OffboardItem.No(OffboardArea.Intune, 23, "intune-group", "Group " + g.Name + " (" + g.MembersText + ")", refusal));
                else
                {
                    OffboardItem d = OffboardItem.Do(OffboardArea.Intune, 23, "intune-group", title, detail, true, delegate { return DeleteGroup(one); });
                    d.Deletes = true;
                    l.Add(d);
                }
            }
            return l;
        }

        // A line for something TrackVice looked for and did not find: nothing to do.
        public static OffboardItem Nothing(string id, int order, string title, string why)
        {
            return OffboardItem.Gone(OffboardArea.Intune, order, id, title, why);
        }

        // Why nothing may be deleted in this tenant for the customer: another customer on this PC has the same tenant.
        public static string SharedTenant(CustomerBook book, Customer c)
        {
            if (book == null || c == null || Customer.Blank(c.Tenant)) return null;
            List<string> others = new List<string>();
            foreach (Customer o in book.All)
                if (!string.Equals(o.Name, c.Name, StringComparison.OrdinalIgnoreCase) && string.Equals((o.Tenant ?? "").Trim(), c.Tenant.Trim(), StringComparison.OrdinalIgnoreCase)) others.Add(o.Name);
            if (others.Count == 0) return null;
            return "The customer" + (others.Count == 1 ? " " : "s ") + string.Join(", ", others.ToArray()) + " on this PC use" + (others.Count == 1 ? "s" : "") + " the same tenant, and with it the same group and any script with the old name " + ScriptNames.Legacy + ". Those stay";
        }
    }
}
