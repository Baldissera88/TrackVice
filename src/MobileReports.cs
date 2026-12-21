namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Text;

    // Small helpers every phone parser shares: text that came from Graph is cleaned, times are sane, keys are found without
    // regard to case.
    public static class MobileText
    {
        public static string Clean(string s)
        {
            if (s == null) return "";
            return Txt.Clean(s, Session.MaxName, false).Trim();
        }

        // The text of a JSON value (string, number or bool), cleaned, or "" when there is none.
        public static string Of(object v)
        {
            if (v == null) return "";
            if (v is Dictionary<string, object> || v is List<object>) return "";
            return Clean(ImeJson.Text(v));
        }

        public static string Of(Dictionary<string, object> d, string key)
        {
            return Of(Find(d, key));
        }

        // The value of a key, found without regard to case. Null when the key is not there.
        public static object Find(Dictionary<string, object> d, string key)
        {
            if (d == null || key == null) return null;
            object v;
            if (d.TryGetValue(key, out v)) return v;
            foreach (KeyValuePair<string, object> kv in d)
                if (string.Equals(kv.Key, key, StringComparison.OrdinalIgnoreCase)) return kv.Value;
            return null;
        }

        public static bool? Bool(object v)
        {
            if (v is bool) return (bool)v;
            string s = v as string;
            if (s == null) return null;
            if (string.Equals(s, "true", StringComparison.OrdinalIgnoreCase)) return true;
            if (string.Equals(s, "false", StringComparison.OrdinalIgnoreCase)) return false;
            return null;
        }

        // A time Graph wrote. Graph writes 0001-01-01 for "never", and a device may claim a time far ahead.
        public static DateTime? Time(object v)
        {
            string s = v as string;
            if (s == null)
            {
                long? n = ImeJson.Long(v);
                if (!n.HasValue) return null;
                s = n.Value.ToString(CultureInfo.InvariantCulture);
            }
            DateTime? t = ImeTime.Parse(s);
            if (!t.HasValue || t.Value.Year < 2000) return null;
            return Txt.Sane(t);
        }

        // A name with the characters that are not letters or digits taken out, in lower case, to compare names of columns and
        // values that Intune spells in several ways ("AppInstallState", "app install state").
        public static string Norm(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            StringBuilder b = new StringBuilder(s.Length);
            foreach (char c in s) if (char.IsLetterOrDigit(c)) b.Append(char.ToLowerInvariant(c));
            return b.ToString();
        }

        // An error code as the number Intune shows: "0x87D11388", or a signed decimal such as -2016661624. Zero is no error.
        public static uint? Code(object v)
        {
            if (v == null) return null;
            string s = v as string;
            long? n = s != null ? ImeCodes.Parse(s) : ImeJson.Long(v);
            if (!n.HasValue || n.Value == 0) return null;
            if (n.Value < int.MinValue || n.Value > uint.MaxValue) return null;
            return unchecked((uint)n.Value);
        }

        public static List<Dictionary<string, object>> Items(object v)
        {
            List<Dictionary<string, object>> l = new List<Dictionary<string, object>>();
            List<object> list = v as List<object>;
            if (list != null)
                foreach (object o in list)
                {
                    Dictionary<string, object> d = o as Dictionary<string, object>;
                    if (d != null) l.Add(d);
                }
            return l;
        }
    }

    // A report answer of Intune: { Schema: [{Column, PropertyType}], Values: [[...], ...] }, rows as arrays. Also read: schema
    // as plain names, rows as objects, and the OData shape { value: [ {...} ] }.
    public sealed class MobileTable
    {
        public readonly List<string> Columns = new List<string>();
        public readonly List<List<object>> Rows = new List<List<object>>();
        // TotalRowCount when the answer has it, else -1.
        public long Total = -1;

        // The first column that has one of these names (compared with MobileText.Norm), or -1.
        public int Index(params string[] names)
        {
            foreach (string n in names)
            {
                int i = Columns.IndexOf(MobileText.Norm(n));
                if (i >= 0) return i;
            }
            return -1;
        }

        public static object Cell(List<object> row, int index)
        {
            return row != null && index >= 0 && index < row.Count ? row[index] : null;
        }

        public static bool Parse(Dictionary<string, object> reply, out MobileTable table)
        {
            table = new MobileTable();
            if (reply == null) return false;
            // Some report answers come as { value: "<base64 of the table>" }.
            string packed = MobileText.Find(reply, "value") as string;
            if (packed != null && MobileText.Find(reply, "Values") == null) reply = GraphBatch.Unpack(packed) ?? reply;
            List<object> schema = MobileText.Find(reply, "Schema") as List<object>;
            List<object> values = MobileText.Find(reply, "Values") as List<object>;
            bool objects = false;
            if (values == null)
            {
                values = MobileText.Find(reply, "value") as List<object>;
                objects = true;
            }
            if (values == null) return false;
            long? total = ImeJson.Long(MobileText.Find(reply, "TotalRowCount"));
            if (total.HasValue) table.Total = total.Value;
            if (schema != null)
                foreach (object s in schema)
                {
                    Dictionary<string, object> d = s as Dictionary<string, object>;
                    string name = d != null
                        ? (MobileText.Of(d, "Column").Length > 0 ? MobileText.Of(d, "Column") : MobileText.Of(d, "ColumnName").Length > 0 ? MobileText.Of(d, "ColumnName") : MobileText.Of(d, "Name"))
                        : MobileText.Of(s);
                    table.Columns.Add(MobileText.Norm(name));
                }
            foreach (object o in values)
            {
                List<object> arr = o as List<object>;
                Dictionary<string, object> dict = o as Dictionary<string, object>;
                if (arr != null && !objects) table.Rows.Add(arr);
                else if (dict != null)
                {
                    // Rows as objects: the columns are the keys, in the order they first appear.
                    List<object> row = new List<object>();
                    foreach (KeyValuePair<string, object> kv in dict)
                    {
                        string c = MobileText.Norm(kv.Key);
                        int i = table.Columns.IndexOf(c);
                        if (i < 0) { table.Columns.Add(c); i = table.Columns.Count - 1; }
                        while (row.Count <= i) row.Add(null);
                        row[i] = kv.Value;
                    }
                    table.Rows.Add(row);
                }
                else if (arr != null) table.Rows.Add(arr);
            }
            return true;
        }
    }

    // Parsers for what Intune answers about one phone. Every parser is tolerant: a missing column or field leaves the value
    // empty, a different shape gives understood = false, and nothing here throws. Names and shapes marked "to verify" in
    // PLAN.md are tried by their documented name first, then by the spellings Intune is known to use.
    public static class MobileReports
    {
        // ----- apps -----

        // The install state as text or number (resultantAppState; -1 is not applicable).
        public static MobileState AppState(object v)
        {
            if (v == null) return MobileState.Unknown;
            string s = v as string;
            long? n = s == null ? ImeJson.Long(v) : null;
            if (s != null)
            {
                long parsed;
                if (long.TryParse(s.Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out parsed)) n = parsed;
            }
            if (n.HasValue)
            {
                switch (n.Value)
                {
                    case 1: return MobileState.Installed;
                    case 2: return MobileState.Failed;
                    case 3: return MobileState.NotInstalled;
                    case 4: return MobileState.Failed;
                    case 5: return MobileState.Pending;
                    case -1: return MobileState.NotApplicable;
                    default: return MobileState.Unknown;
                }
            }
            switch (MobileText.Norm(s))
            {
                case "installed":
                case "success":
                case "succeeded":
                    return MobileState.Installed;
                case "failed":
                case "installfailed":
                case "uninstallfailed":
                case "error":
                    return MobileState.Failed;
                case "pending":
                case "pendinginstall":
                case "installing":
                case "downloading":
                case "inprogress":
                case "queued":
                case "waitingforinstall":
                    return MobileState.Pending;
                case "notinstalled":
                case "uninstalled":
                    return MobileState.NotInstalled;
                case "notapplicable":
                    return MobileState.NotApplicable;
                default:
                    return MobileState.Unknown;
            }
        }

        public static MobileIntent AppIntent(string raw)
        {
            string n = MobileText.Norm(raw);
            if (n.IndexOf("uninstall", StringComparison.Ordinal) >= 0) return MobileIntent.Removal;
            // "requiredAndAvailableInstall" is required; "available", "notAvailable" and "exclude" are not.
            if (n.IndexOf("required", StringComparison.Ordinal) >= 0) return MobileIntent.Required;
            return n.IndexOf("available", StringComparison.Ordinal) >= 0 || n == "exclude" ? MobileIntent.Available : MobileIntent.Required;
        }

        // users/{id}/mobileAppIntentAndStates/{device id} is one entity, users/{id}/mobileAppIntentAndStates a list of them, one per
        // phone of the user: { managedDeviceIdentifier, mobileAppList: [...] }. Only an entry that names this phone counts.
        // understood is false when the answer is neither; found is false when no entry is about this phone, which is not the same
        // as a phone without apps.
        public static List<MobileApp> ParseAppIntentStates(Dictionary<string, object> reply, string deviceId, out bool understood, out bool found)
        {
            List<MobileApp> apps = new List<MobileApp>();
            understood = found = false;
            if (reply == null) return apps;
            string want = (deviceId ?? "").Trim('{', '}');
            List<Dictionary<string, object>> entries = new List<Dictionary<string, object>>();
            if (MobileText.Find(reply, "mobileAppList") is List<object>) entries.Add(reply);
            else
            {
                List<object> v = MobileText.Find(reply, "value") as List<object>;
                if (v == null) return apps;
                entries.AddRange(MobileText.Items(v));
            }
            understood = true;
            foreach (Dictionary<string, object> h in entries)
            {
                string who = MobileText.Of(h, "managedDeviceIdentifier");
                if (who.Length == 0) who = MobileText.Of(h, "id");
                if (!string.Equals(who.Trim('{', '}'), want, StringComparison.OrdinalIgnoreCase)) continue;
                List<object> l = MobileText.Find(h, "mobileAppList") as List<object>;
                if (l == null) continue;
                found = true;
                foreach (Dictionary<string, object> d in MobileText.Items(l))
                {
                    MobileApp a = new MobileApp();
                    a.AppId = MobileText.Of(d, "applicationId").Trim('{', '}');
                    a.Name = MobileText.Of(d, "displayName");
                    if (a.AppId.Length == 0 && a.Name.Length == 0) continue;
                    a.State = AppState(MobileText.Find(d, "installState"));
                    a.Detail = MobileText.Of(d, "installStateDetail");
                    a.Intent = AppIntent(MobileText.Of(d, "mobileAppIntent"));
                    a.Code = MobileText.Code(MobileText.Find(d, "errorCode"));
                    apps.Add(a);
                }
            }
            return apps;
        }

        // ----- states of configuration profiles and compliance policies -----

        // A word, or the number of complianceStatus that the profiles report writes. A value that is not known is Unknown: it is
        // never shown as fine or as "not applicable".
        public static MobilePolicyState PolicyState(object raw, MobilePolicyKind kind)
        {
            string text = raw as string ?? ImeJson.Text(raw);
            // Norm takes a minus sign away, and no negative number is a status.
            if (text != null && text.TrimStart().StartsWith("-", StringComparison.Ordinal)) return MobilePolicyState.Unknown;
            switch (MobileText.Norm(text))
            {
                case "2":
                case "3":
                case "compliant":
                case "remediated":
                case "succeeded":
                case "success":
                    return MobilePolicyState.Ok;
                case "5":
                case "error":
                case "failed":
                    return MobilePolicyState.Error;
                case "6":
                case "conflict":
                    return MobilePolicyState.Conflict;
                case "4":
                case "noncompliant":
                    return kind == MobilePolicyKind.Compliance ? MobilePolicyState.NotCompliant : MobilePolicyState.Error;
                case "0":
                case "ingraceperiod":
                case "pending":
                case "inprogress":
                case "unknown":
                    return MobilePolicyState.Pending;
                case "1":
                case "7":
                case "notapplicable":
                case "notassigned":
                    return MobilePolicyState.NotApplicable;
                default:
                    return MobilePolicyState.Unknown;
            }
        }

        // The worse of two states of one policy comes first in this order.
        static int Weight(MobilePolicyState s)
        {
            switch (s)
            {
                case MobilePolicyState.Error: return 6;
                case MobilePolicyState.NotCompliant: return 5;
                case MobilePolicyState.Conflict: return 4;
                case MobilePolicyState.Pending: return 3;
                case MobilePolicyState.Unknown: return 2;
                case MobilePolicyState.Ok: return 1;
                default: return 0;
            }
        }

        // Adds a profile. One that is there already (Intune gives one row per user) keeps the worst state.
        public static void AddWorst(List<MobilePolicy> list, MobilePolicy p)
        {
            foreach (MobilePolicy x in list)
            {
                bool same = p.Id.Length > 0 ? string.Equals(x.Id, p.Id, StringComparison.OrdinalIgnoreCase) : string.Equals(x.Name, p.Name, StringComparison.OrdinalIgnoreCase);
                if (!same) continue;
                if (Weight(p.State) > Weight(x.State))
                {
                    x.State = p.State;
                    x.LastUtc = p.LastUtc;
                    if (p.Settings.Count > 0) { x.Settings.Clear(); x.Settings.AddRange(p.Settings); }
                }
                return;
            }
            list.Add(p);
        }

        // deviceCompliancePolicyStates and deviceConfigurationStates: { value: [ { id, displayName, state, settingStates? } ] }.
        public static List<MobilePolicy> ParsePolicyStates(Dictionary<string, object> reply, MobilePolicyKind kind, out bool understood)
        {
            List<MobilePolicy> list = new List<MobilePolicy>();
            List<object> v = MobileText.Find(reply, "value") as List<object>;
            understood = v != null;
            if (v == null) return list;
            foreach (Dictionary<string, object> d in MobileText.Items(v))
            {
                MobilePolicy p = new MobilePolicy();
                p.Id = MobileText.Of(d, "id").Trim('{', '}');
                p.Name = MobileText.Of(d, "displayName");
                if (p.Name.Length == 0) p.Name = MobileText.Of(d, "policyName");
                if (p.Id.Length == 0 && p.Name.Length == 0) continue;
                p.Kind = kind;
                p.State = PolicyState(MobileText.Find(d, "state"), kind);
                p.LastUtc = MobileText.Time(MobileText.Find(d, "lastReportedDateTime")) ?? MobileText.Time(MobileText.Find(d, "lastModifiedDateTime"));
                List<object> inline = MobileText.Find(d, "settingStates") as List<object>;
                if (inline != null) p.Settings.AddRange(ParseSettings(inline, kind));
                if (kind == MobilePolicyKind.Profile) AddWorst(list, p);
                else list.Add(p);
            }
            return list;
        }

        // settingStates of one policy: { value: [ { setting, settingName, state, errorCode, errorDescription } ] }.
        public static List<MobileSetting> ParseSettingStates(Dictionary<string, object> reply, MobilePolicyKind kind)
        {
            return ParseSettings(MobileText.Find(reply, "value"), kind);
        }

        public const int MaxSettings = 200;

        static List<MobileSetting> ParseSettings(object list, MobilePolicyKind kind)
        {
            List<MobileSetting> l = new List<MobileSetting>();
            foreach (Dictionary<string, object> d in MobileText.Items(list))
            {
                if (l.Count >= MaxSettings) break;
                MobileSetting s = new MobileSetting();
                s.Name = MobileText.Of(d, "settingName");
                if (s.Name.Length == 0) s.Name = MobileText.Of(d, "setting");
                if (s.Name.Length == 0) s.Name = MobileText.Of(d, "instanceDisplayName");
                if (s.Name.Length == 0) continue;
                s.State = PolicyState(MobileText.Find(d, "state"), kind);
                s.Code = MobileText.Of(d, "errorCode");
                if (s.Code == "0") s.Code = "";
                s.Text = MobileText.Of(d, "errorDescription");
                l.Add(s);
            }
            return l;
        }

        // ----- all configuration profiles of a device, Settings catalog included: reports/getConfigurationPoliciesReportForDevice -----

        // rows: how many rows the answer had; total: how many Intune says there are, or -1. Both are for reading the next page.
        public static List<MobilePolicy> ParseConfigReport(Dictionary<string, object> reply, out bool understood, out int rows, out long total)
        {
            List<MobilePolicy> list = new List<MobilePolicy>();
            MobileTable t;
            understood = MobileTable.Parse(reply, out t);
            rows = t.Rows.Count;
            total = t.Total;
            if (!understood) return list;
            int id = t.Index("PolicyId", "ConfigurationPolicyId", "Id");
            int name = t.Index("PolicyName", "DisplayName", "ProfileName", "Name");
            int state = t.Index("PolicyStatus", "Status", "State", "PolicyState");
            int last = t.Index("PspdpuLastModifiedTimeUtc", "LastModifiedDateTime", "LastReportedDateTime", "LastModified");
            foreach (List<object> row in t.Rows)
            {
                MobilePolicy p = new MobilePolicy();
                p.Id = MobileText.Of(MobileTable.Cell(row, id)).Trim('{', '}');
                p.Name = MobileText.Of(MobileTable.Cell(row, name));
                if (p.Id.Length == 0 && p.Name.Length == 0) continue;
                p.Kind = MobilePolicyKind.Profile;
                p.FromReport = true;
                p.State = PolicyState(MobileTable.Cell(row, state), MobilePolicyKind.Profile);
                p.LastUtc = MobileText.Time(MobileTable.Cell(row, last));
                list.Add(p);
            }
            return list;
        }

        // ----- the body of the report call -----

        // The text of an OData string value: a quote is doubled.
        public static string Quote(string s)
        {
            return (s ?? "").Replace("'", "''");
        }

        // Every kind of profile (device configuration, Settings catalog, administrative templates and security baselines) of one
        // device. No orderBy: Graph refuses it here.
        public static string ConfigReportBody(string deviceId, int top, int skip)
        {
            List<string> kinds = new List<string>();
            foreach (string k in new string[] { "Microsoft.Management.Services.Api.DeviceConfiguration", "DeviceManagementConfigurationPolicy", "DeviceConfigurationAdmxPolicy", "Microsoft.Management.Services.Api.DeviceManagementIntent" })
                kinds.Add("(PolicyBaseTypeName eq '" + k + "')");
            string filter = "(" + string.Join(" or ", kinds.ToArray()) + ") and (IntuneDeviceId eq '" + Quote(deviceId) + "')";
            List<object> cols = new List<object>(new object[] { "PolicyId", "PolicyName", "PolicyStatus", "PspdpuLastModifiedTimeUtc" });
            return SetupJson.Write(SetupJson.Obj("filter", filter, "select", cols, "top", (long)top, "skip", (long)skip));
        }
    }
}
