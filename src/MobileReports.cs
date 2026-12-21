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
        // ----- required apps: reports/retrieveDeviceAppInstallationStatusReport -----

        public static readonly string[] AppColumns =
        {
            "ApplicationId", "DisplayName", "AppInstallState", "InstallStateDetail", "ErrorCode", "HexErrorCode", "AppVersion", "LastModifiedDateTime", "AssignmentIntent", "AppType"
        };

        // The install state as text or number. The numbers are those Intune uses in its reports (to verify).
        public static MobileState AppState(object v)
        {
            if (v == null) return MobileState.Unknown;
            string s = v as string;
            long? n = s == null ? ImeJson.Long(v) : null;
            if (s != null)
            {
                long parsed;
                if (long.TryParse(s.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out parsed)) n = parsed;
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
                    case 7: return MobileState.NotApplicable;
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
            // "requiredAndAvailableInstall" is required; "available", "notAvailable" and "exclude" are not.
            if (n.IndexOf("required", StringComparison.Ordinal) >= 0) return MobileIntent.Required;
            return n.IndexOf("available", StringComparison.Ordinal) >= 0 || n == "exclude" ? MobileIntent.Available : MobileIntent.Required;
        }

        // The rows of the app status report for one device. understood is false when the answer has no rows array at all.
        public static List<MobileApp> ParseAppReport(Dictionary<string, object> reply, out bool understood, out long total)
        {
            List<MobileApp> apps = new List<MobileApp>();
            MobileTable t;
            understood = MobileTable.Parse(reply, out t);
            total = t.Total;
            if (!understood) return apps;
            int id = t.Index("ApplicationId", "AppId", "Id");
            int name = t.Index("ApplicationName", "DisplayName", "AppName", "Application", "Name");
            int state = t.Index("AppInstallState", "InstallState", "InstallStatus", "State");
            int detail = t.Index("InstallStateDetail", "AppInstallStateDetails", "InstallStateDetails", "AppInstallStateDetail");
            int hex = t.Index("HexErrorCode");
            int err = t.Index("ErrorCode");
            int intent = t.Index("AssignmentIntent", "Intent", "MobileAppIntent");
            int kind = t.Index("AppType", "ApplicationType", "Type");
            int last = t.Index("LastModifiedDateTime", "LastModified", "LastSyncDateTime");
            foreach (List<object> row in t.Rows)
            {
                MobileApp a = new MobileApp();
                a.AppId = MobileText.Of(MobileTable.Cell(row, id)).Trim('{', '}');
                a.Name = MobileText.Of(MobileTable.Cell(row, name));
                if (a.AppId.Length == 0 && a.Name.Length == 0) continue;
                a.State = AppState(MobileTable.Cell(row, state));
                a.Detail = MobileText.Of(MobileTable.Cell(row, detail));
                a.Code = MobileText.Code(MobileTable.Cell(row, hex)) ?? MobileText.Code(MobileTable.Cell(row, err));
                a.Intent = AppIntent(MobileText.Of(MobileTable.Cell(row, intent)));
                a.Kind = MobileText.Of(MobileTable.Cell(row, kind));
                a.LastUtc = MobileText.Time(MobileTable.Cell(row, last));
                apps.Add(a);
            }
            return apps;
        }

        // ----- apps, primary: users/{id}/mobileAppIntentAndStates (documented, beta) -----

        // The list of the user: { value: [ { managedDeviceIdentifier, mobileAppList: [...] } ] }. Only the entries of this phone
        // count. A user with other phones has their entries too; an entry without managedDeviceIdentifier is taken as this phone's
        // only when no entry names a device. understood is false when the answer is neither a list nor an entity.
        public static List<MobileApp> ParseAppIntentStates(Dictionary<string, object> reply, string deviceId, out bool understood)
        {
            understood = false;
            List<MobileApp> none = new List<MobileApp>();
            if (reply == null) return none;
            string want = (deviceId ?? "").Trim('{', '}');
            List<Dictionary<string, object>> entries = new List<Dictionary<string, object>>();
            if (MobileText.Find(reply, "mobileAppList") is List<object>) entries.Add(reply);
            else
            {
                List<object> v = MobileText.Find(reply, "value") as List<object>;
                if (v == null) return none;
                understood = true;
                foreach (Dictionary<string, object> h in MobileText.Items(v)) entries.Add(h);
            }
            bool anyNamed = false;
            foreach (Dictionary<string, object> h in entries) if (MobileText.Of(h, "managedDeviceIdentifier").Length > 0) anyNamed = true;
            Dictionary<string, object> pick = new Dictionary<string, object>();
            List<object> apps = new List<object>();
            foreach (Dictionary<string, object> h in entries)
            {
                string who = MobileText.Of(h, "managedDeviceIdentifier").Trim('{', '}');
                if (anyNamed && !string.Equals(who, want, StringComparison.OrdinalIgnoreCase)) continue;
                List<object> l = MobileText.Find(h, "mobileAppList") as List<object>;
                if (l != null) apps.AddRange(l);
            }
            pick["mobileAppList"] = apps;
            bool ok;
            List<MobileApp> r = ParseAppFallback(pick, out ok);
            understood = true;
            return r;
        }

        // ----- apps fallback: users/{id}/mobileAppIntentAndStates/{deviceId} (not verified) -----

        // One entity with mobileAppList, or a list of them. understood is false when neither is there.
        public static List<MobileApp> ParseAppFallback(Dictionary<string, object> reply, out bool understood)
        {
            List<MobileApp> apps = new List<MobileApp>();
            understood = false;
            if (reply == null) return apps;
            List<Dictionary<string, object>> holders = new List<Dictionary<string, object>>();
            if (MobileText.Find(reply, "mobileAppList") is List<object>) holders.Add(reply);
            else
            {
                List<object> v = MobileText.Find(reply, "value") as List<object>;
                if (v != null)
                    foreach (Dictionary<string, object> h in MobileText.Items(v))
                        if (MobileText.Find(h, "mobileAppList") is List<object>) holders.Add(h);
                if (v != null && holders.Count == 0) understood = v.Count == 0;
            }
            foreach (Dictionary<string, object> h in holders)
            {
                understood = true;
                foreach (Dictionary<string, object> d in MobileText.Items(MobileText.Find(h, "mobileAppList")))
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

        public static MobilePolicyState PolicyState(object raw, MobilePolicyKind kind)
        {
            if (raw == null) return MobilePolicyState.NotApplicable;
            switch (MobileText.Norm(raw as string ?? ImeJson.Text(raw)))
            {
                case "compliant":
                case "remediated":
                case "succeeded":
                case "success":
                    return MobilePolicyState.Ok;
                case "error":
                case "failed":
                    return MobilePolicyState.Error;
                case "conflict":
                    return MobilePolicyState.Conflict;
                case "noncompliant":
                    return kind == MobilePolicyKind.Compliance ? MobilePolicyState.NotCompliant : MobilePolicyState.Error;
                case "ingraceperiod":
                case "pending":
                case "inprogress":
                case "unknown":
                    return MobilePolicyState.Pending;
                default:
                    return MobilePolicyState.NotApplicable;
            }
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
                list.Add(p);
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

        public static List<MobilePolicy> ParseConfigReport(Dictionary<string, object> reply, out bool understood)
        {
            List<MobilePolicy> list = new List<MobilePolicy>();
            MobileTable t;
            understood = MobileTable.Parse(reply, out t);
            if (!understood) return list;
            int id = t.Index("PolicyId", "ConfigurationPolicyId", "Id");
            int name = t.Index("PolicyName", "DisplayName", "ProfileName", "Name");
            int state = t.Index("PolicyStatus", "Status", "State", "PolicyState");
            int last = t.Index("LastModifiedDateTime", "LastReportedDateTime", "LastModified");
            foreach (List<object> row in t.Rows)
            {
                MobilePolicy p = new MobilePolicy();
                p.Id = MobileText.Of(MobileTable.Cell(row, id)).Trim('{', '}');
                p.Name = MobileText.Of(MobileTable.Cell(row, name));
                if (p.Id.Length == 0 && p.Name.Length == 0) continue;
                p.Kind = MobilePolicyKind.Profile;
                p.State = PolicyState(MobileTable.Cell(row, state), MobilePolicyKind.Profile);
                p.LastUtc = MobileText.Time(MobileTable.Cell(row, last));
                list.Add(p);
            }
            return list;
        }

        // ----- the bodies of the report calls -----

        // The text of an OData string value: a quote is doubled.
        public static string Quote(string s)
        {
            return (s ?? "").Replace("'", "''");
        }

        public static string AppReportBody(string deviceId, int top)
        {
            List<object> cols = new List<object>();
            foreach (string c in AppColumns) cols.Add(c);
            return SetupJson.Write(SetupJson.Obj("filter", "(DeviceId eq '" + Quote(deviceId) + "')", "select", cols, "top", (long)top, "skip", 0L));
        }

        public static string ConfigReportBody(string deviceId, int top)
        {
            List<object> cols = new List<object>();
            foreach (string c in new string[] { "PolicyId", "PolicyName", "PolicyStatus", "LastModifiedDateTime" }) cols.Add(c);
            return SetupJson.Write(SetupJson.Obj("filter", "(DeviceId eq '" + Quote(deviceId) + "')", "select", cols, "top", (long)top, "skip", 0L));
        }
    }
}
