namespace TrackVice
{
    using System;
    using System.Collections.Generic;

    // Two customers whose TrackVice platform scripts are assigned to the same devices in one tenant. A device then runs
    // both scripts; the first installs the agent and the second leaves it, so one customer's devices show up at the other.
    public sealed class ScriptOverlap
    {
        public string Customer = "", Other = "", Tenant = "", Where = "";
        // The platform scripts of Customer and Other, when this PC knows them.
        public string ScriptId = "", OtherScriptId = "";
        // Their names in Intune: TrackVice agent · <customer>, or what Intune says when it was read.
        public string ScriptName = "", OtherScriptName = "";
        // Checked against the assignments in Intune just now, not only taken from what this PC recorded.
        public bool Live;

        public string Text
        {
            get { return Customer + " and " + Other + " both send their agent to the same devices (" + Where + "). Remove one script or change its group" + Scripts + "."; }
        }

        string Scripts
        {
            get
            {
                if (ScriptName.Length == 0 || OtherScriptName.Length == 0) return "";
                if (string.Equals(ScriptName, OtherScriptName, StringComparison.OrdinalIgnoreCase)) return " (both scripts are called " + ScriptName + ")";
                return " (" + ScriptName + " or " + OtherScriptName + ")";
            }
        }
    }

    // Finds the overlaps from what this PC recorded when it set up each customer (CustomerWays: tenant, script and
    // group), and checks them against the assignments in Intune when there is a sign-in to that tenant.
    public static class ScriptOverlaps
    {
        public const string Id = "overlap", DoOpenScripts = "openscripts";
        public const string OpenScripts = "Open the scripts in Intune";

        // Every pair of customers whose recorded scripts are in the same tenant and assigned to the same group. A script
        // shared by both (the same ID) is one script, not two that compete, and is not an overlap here. tenantOf gives a
        // customer's tenant when the record has none (a setup before the record kept it); it may be null.
        public static List<ScriptOverlap> Find(IList<CustomerWay> ways, Func<string, string> tenantOf)
        {
            List<ScriptOverlap> l = new List<ScriptOverlap>();
            if (ways == null) return l;
            List<CustomerWay> scripts = new List<CustomerWay>();
            foreach (CustomerWay x in ways)
                if (x != null && x.Intune && !x.IntuneMyself && x.Customer.Length > 0 && Tenant(x, tenantOf).Length > 0) scripts.Add(x);
            for (int i = 0; i < scripts.Count; i++)
                for (int j = i + 1; j < scripts.Count; j++)
                {
                    CustomerWay a = scripts[i], b = scripts[j];
                    string ta = Tenant(a, tenantOf), tb = Tenant(b, tenantOf);
                    if (!string.Equals(ta, tb, StringComparison.OrdinalIgnoreCase)) continue;
                    if (string.Equals(a.Customer, b.Customer, StringComparison.OrdinalIgnoreCase)) continue;
                    if (a.ScriptId.Length > 0 && string.Equals(a.ScriptId, b.ScriptId, StringComparison.OrdinalIgnoreCase)) continue;
                    string ga = GroupOf(a), gb = GroupOf(b);
                    // By the group's ID when both records have it (2.8.1), otherwise by the name this PC recorded.
                    if (a.IntuneGroupId.Length > 0 && b.IntuneGroupId.Length > 0)
                    {
                        if (!string.Equals(a.IntuneGroupId, b.IntuneGroupId, StringComparison.OrdinalIgnoreCase)) continue;
                    }
                    else if (!string.Equals(Norm(ga), Norm(gb), StringComparison.Ordinal)) continue;
                    ScriptOverlap o = new ScriptOverlap();
                    o.Customer = a.Customer;
                    o.Other = b.Customer;
                    o.Tenant = ta;
                    o.Where = "the group " + ga;
                    o.ScriptId = a.ScriptId;
                    o.OtherScriptId = b.ScriptId;
                    o.ScriptName = ScriptNames.Name(a.Customer);
                    o.OtherScriptName = ScriptNames.Name(b.Customer);
                    l.Add(o);
                }
            return l;
        }

        // The overlaps of one customer, each turned so that it names that customer first.
        public static List<ScriptOverlap> For(IList<ScriptOverlap> all, string customer)
        {
            List<ScriptOverlap> l = new List<ScriptOverlap>();
            if (all == null) return l;
            foreach (ScriptOverlap o in all)
            {
                if (string.Equals(o.Customer, customer, StringComparison.OrdinalIgnoreCase)) l.Add(o);
                else if (string.Equals(o.Other, customer, StringComparison.OrdinalIgnoreCase)) l.Add(Turned(o));
            }
            return l;
        }

        static ScriptOverlap Turned(ScriptOverlap o)
        {
            ScriptOverlap t = new ScriptOverlap();
            t.Customer = o.Other;
            t.Other = o.Customer;
            t.Tenant = o.Tenant;
            t.Where = o.Where;
            t.ScriptId = o.OtherScriptId;
            t.OtherScriptId = o.ScriptId;
            t.ScriptName = o.OtherScriptName;
            t.OtherScriptName = o.ScriptName;
            t.Live = o.Live;
            return t;
        }

        // The devices both assignment lists reach, in words: the group both include (that neither excludes), All devices,
        // or All users (a script assigned to users runs on every device they sign in to). Null when they reach different
        // devices as far as the assignments show. name gives a group's display name from its ID.
        public static string Shared(IList<ScriptAssignment> a, IList<ScriptAssignment> b, Func<string, string> name)
        {
            if (a == null || b == null) return null;
            List<string> excluded = new List<string>();
            foreach (ScriptAssignment x in a) if (x.Kind == TargetKind.Exclusion && x.GroupId.Length > 0) excluded.Add(x.GroupId.ToLowerInvariant());
            foreach (ScriptAssignment x in b) if (x.Kind == TargetKind.Exclusion && x.GroupId.Length > 0) excluded.Add(x.GroupId.ToLowerInvariant());
            string everyA = Everyone(a), everyB = Everyone(b);
            if (everyA != null && everyB != null) return everyA == everyB ? everyA : everyA + " and " + everyB;
            foreach (ScriptAssignment x in a)
            {
                if (x.Kind != TargetKind.Group || x.GroupId.Length == 0 || excluded.Contains(x.GroupId.ToLowerInvariant())) continue;
                foreach (ScriptAssignment y in b)
                    if (y.Kind == TargetKind.Group && string.Equals(x.GroupId, y.GroupId, StringComparison.OrdinalIgnoreCase)) return "the group " + NameOf(x.GroupId, name);
            }
            // All devices or All users on one side reaches the groups of the other, unless that side excludes them.
            if (everyA != null || everyB != null)
            {
                IList<ScriptAssignment> groups = everyA != null ? b : a;
                foreach (ScriptAssignment x in groups)
                    if (x.Kind == TargetKind.Group && x.GroupId.Length > 0 && !excluded.Contains(x.GroupId.ToLowerInvariant()))
                        return "the group " + NameOf(x.GroupId, name) + " and " + (everyA ?? everyB);
            }
            return null;
        }

        static string Everyone(IList<ScriptAssignment> l)
        {
            foreach (ScriptAssignment x in l) if (x.Kind == TargetKind.AllDevices) return ScriptChecker.AllDevicesName;
            foreach (ScriptAssignment x in l) if (x.Kind == TargetKind.AllUsers) return ScriptChecker.AllUsersName;
            return null;
        }

        static string NameOf(string id, Func<string, string> name)
        {
            string n = null;
            if (name != null)
            {
                try { n = name(id); }
                catch (Exception) { n = null; }
            }
            return string.IsNullOrEmpty(n) ? id : n;
        }

        // The overlap as Intune has it now: null when one of the scripts is gone (missing true) or they reach different
        // devices, otherwise o with the shared target named. assignments reads a script's assignments; it throws a
        // SetupException with status 404 when the script is not there any more.
        public static ScriptOverlap Confirm(ScriptOverlap o, Func<string, List<ScriptAssignment>> assignments, Func<string, string> name)
        {
            if (o == null || o.ScriptId.Length == 0 || o.OtherScriptId.Length == 0 || assignments == null) return o;
            List<ScriptAssignment> a, b;
            try
            {
                a = assignments(o.ScriptId);
                b = assignments(o.OtherScriptId);
            }
            catch (SetupException ex)
            {
                if (ex.Status == 404) return null;
                return o;
            }
            string where = Shared(a, b, name);
            if (where == null) return null;
            o.Where = where;
            o.Live = true;
            return o;
        }

        // Takes the names the two scripts have in Intune from the list of the tenant's platform scripts (id, displayName).
        public static void Name(ScriptOverlap o, IList<Dictionary<string, object>> scripts)
        {
            if (o == null || scripts == null) return;
            foreach (Dictionary<string, object> d in scripts)
            {
                string id = Http.Str(d, "id") ?? "", n = Http.Str(d, "displayName") ?? "";
                if (n.Length == 0) continue;
                if (o.ScriptId.Length > 0 && string.Equals(id, o.ScriptId, StringComparison.OrdinalIgnoreCase)) o.ScriptName = n;
                if (o.OtherScriptId.Length > 0 && string.Equals(id, o.OtherScriptId, StringComparison.OrdinalIgnoreCase)) o.OtherScriptName = n;
            }
        }

        public static CheckLine Line(ScriptOverlap o)
        {
            return CheckLine.Make(Id, CheckLevel.Bad, "Two customers' scripts reach the same devices", o.Text + " A device runs both scripts and sends to the customer whose script ran first.", OpenScripts, DoOpenScripts);
        }

        // The words for a customer's row on the Customers page.
        public static string RowText(ScriptOverlap o)
        {
            return "Warning: " + o.Text;
        }

        static string Tenant(CustomerWay x, Func<string, string> tenantOf)
        {
            if (x.ScriptTenant.Length > 0) return x.ScriptTenant;
            if (tenantOf == null) return "";
            string t = null;
            try { t = tenantOf(x.Customer); }
            catch (Exception) { t = null; }
            return GraphClient.IsGuid(t) ? t.Trim() : "";
        }

        static string GroupOf(CustomerWay x)
        {
            return x.IntuneGroup.Length > 0 ? x.IntuneGroup : AddCustomerRun.GroupName;
        }

        static string Norm(string s)
        {
            return string.Join(" ", (s ?? "").Trim().ToLowerInvariant().Split(new char[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries));
        }
    }
}
