namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;

    // Made-up Intune and SCCM data for the demo and the tests. It answers the same calls as Microsoft Graph and the
    // SMS Provider, and goes through the same code, so the remote views can be tried without a tenant or a site.
    // The running deployments move on while the demo is open.
    public sealed class DemoGraph : IGraph
    {
        readonly DateTime t0;
        readonly DateTime opened = DateTime.UtcNow;
        public double Speed = 10;

        public DemoGraph(DateTime nowUtc)
        {
            t0 = nowUtc;
        }

        // Minutes into the demo: starts at 0 and moves at Speed while it runs.
        double Elapsed
        {
            get { return (DateTime.UtcNow - opened).TotalMinutes * Speed; }
        }

        static string Iso(DateTime t)
        {
            return t.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
        }

        static string Dur(TimeSpan t)
        {
            return System.Xml.XmlConvert.ToString(t);
        }

        static Dictionary<string, object> D(params object[] kv)
        {
            Dictionary<string, object> d = new Dictionary<string, object>(StringComparer.Ordinal);
            for (int i = 0; i + 1 < kv.Length; i += 2) d[(string)kv[i]] = kv[i + 1];
            return d;
        }

        Dictionary<string, object> Event(string id, string device, string serial, string user, double startMinAgo, string state, string dev, double devMin, string acc, double accMin, string failure)
        {
            DateTime start = t0.AddMinutes(-startMinAgo);
            DateTime? end = state == "inProgress" ? (DateTime?)null : start.AddMinutes(devMin + accMin);
            return D("id", id, "managedDeviceName", device, "deviceSerialNumber", serial, "userPrincipalName", user,
                "windowsAutopilotDeploymentProfileDisplayName", "Contoso standard user-driven",
                "windows10EnrollmentCompletionPageConfigurationDisplayName", "Contoso ESP - block until required apps",
                "enrollmentType", "azureADJoinedWithAutopilotProfile", "osVersion", "10.0.26100.7171",
                "deploymentState", state, "deviceSetupStatus", dev, "accountSetupStatus", acc,
                "deviceSetupDuration", devMin > 0 ? Dur(TimeSpan.FromMinutes(devMin)) : "PT0S",
                "accountSetupDuration", accMin > 0 ? Dur(TimeSpan.FromMinutes(accMin)) : "PT0S",
                "deploymentStartDateTime", Iso(start), "deploymentEndDateTime", end.HasValue ? Iso(end.Value) : "0001-01-01T00:00:00Z",
                "eventDateTime", Iso(end ?? t0.AddMinutes(-1)), "deviceRegisteredDateTime", Iso(start.AddDays(-12)),
                "enrollmentFailureDetails", failure ?? "");
        }

        List<Dictionary<string, object>> Events()
        {
            double e = Elapsed;
            List<Dictionary<string, object>> l = new List<Dictionary<string, object>>();
            // The one running now: device setup is done, account setup runs and finishes while the demo plays.
            bool accDone = e > 9;
            l.Add(Event("a1f0c3e2-0001-4b7e-9d2a-000000000421", "CONTOSO-LT0421", "5CG4321ABC", "mads.jensen@contoso.com", 31 - e,
                accDone ? "success" : "inProgress", "success", 19, accDone ? "success" : "inProgress", accDone ? 21 : 0, null));
            l.Add(Event("a1f0c3e2-0002-4b7e-9d2a-000000000422", "CONTOSO-LT0422", "5CG4321ABD", "sofie.lund@contoso.com", 7 - e,
                "inProgress", e > 14 ? "success" : "inProgress", e > 14 ? 21 : 0, e > 14 ? "inProgress" : "notAttempted", 0, null));
            l.Add(Event("a1f0c3e2-0003-4b7e-9d2a-000000000417", "CONTOSO-LT0417", "5CG4321AB1", "anna.hansen@contoso.com", 95, "successWithTimeout", "success", 24, "successWithTimeout", 60, null));
            l.Add(Event("a1f0c3e2-0004-4b7e-9d2a-000000000399", "CONTOSO-LT0399", "5CG4321AA7", "peter.nielsen@contoso.com", 180, "failure", "failure", 41, "notAttempted", 0,
                "Device setup failed: the Win32 app Contoso VPN Client 5.2 returned error 0x80070643 (fatal error during installation)."));
            l.Add(Event("a1f0c3e2-0005-4b7e-9d2a-000000000388", "CONTOSO-LT0388", "5CG4321AA2", "lars.berg@contoso.com", 26 * 60, "success", "success", 18, "success", 14, null));
            l.Add(Event("a1f0c3e2-0006-4b7e-9d2a-000000000371", "CONTOSO-LT0371", "5CG4321A99", "maria.holm@contoso.com", 50 * 60, "success", "success", 22, "success", 11, null));
            l.Add(Event("a1f0c3e2-0007-4b7e-9d2a-000000000366", "CONTOSO-LT0366", "5CG4321A90", "jonas.krogh@contoso.com", 75 * 60, "successOnRetry", "success", 35, "success", 12, null));
            // Intune has said nothing of this one since it started five hours ago: it stays in progress, with account setup
            // in progress too, as Intune shows it.
            Dictionary<string, object> quiet = Event("a1f0c3e2-0008-4b7e-9d2a-000000000450", "CONTOSO-LT0450", "5CG4321AD0", "emma.dahl@contoso.com", 302, "inProgress", "inProgress", 0, "inProgress", 0, null);
            quiet["eventDateTime"] = quiet["deploymentStartDateTime"];
            quiet["deviceId"] = "d0000000-0000-4000-8000-000000000450";
            l.Add(quiet);
            // A VM reinstalled after five hours: the old record stays in progress for ever, and the new one has no name yet.
            Dictionary<string, object> old = Event("a1f0c3e2-0009-4b7e-9d2a-000000000455", "CONTOSO-VM0455", "4062-8647-3301-0455", "test.user@contoso.com", 330, "inProgress", "inProgress", 0, "inProgress", 0, null);
            old["eventDateTime"] = Iso(t0.AddMinutes(-326));
            // It never finished enrolling, so Intune has no device ID for either record: the serial number links them.
            old["deviceId"] = "00000000-0000-0000-0000-000000000000";
            l.Add(old);
            Dictionary<string, object> again = Event("a1f0c3e2-0010-4b7e-9d2a-000000000456", "", "4062-8647-3301-0455", "test.user@contoso.com", 12 - e, "inProgress", "inProgress", 0, "inProgress", 0, null);
            again["deviceId"] = "00000000-0000-0000-0000-000000000000";
            l.Add(again);
            return l;
        }

        List<Dictionary<string, object>> Details(string id)
        {
            double e = Elapsed;
            List<Dictionary<string, object>> l = new List<Dictionary<string, object>>();
            Dictionary<string, object> ev = null;
            foreach (Dictionary<string, object> x in Events()) if ((string)x["id"] == id) ev = x;
            if (ev == null) return l;
            DateTime start = IntuneCatalog.Time(ev, "deploymentStartDateTime") ?? t0;
            Action<string, string, string, string, double, long, bool> add = delegate (string pid, string name, string type, string status, double min, long err, bool tracked)
            {
                l.Add(D("id", pid, "displayName", name, "policyType", type, "complianceStatus", status, "trackedOnEnrollmentStatus", tracked,
                    "lastReportedDateTime", Iso(start.AddMinutes(min)), "errorCode", err));
            };
            if (id.EndsWith("0421"))
            {
                add("c0000001-0000-4000-8000-000000000001", "Contoso security baseline", "configurationPolicy", "compliant", 3, 0, true);
                add("c0000001-0000-4000-8000-000000000002", "Wi-Fi Contoso Corp", "configurationPolicy", "compliant", 4, 0, true);
                add("c0000001-0000-4000-8000-000000000003", "Contoso device certificate", "configurationPolicy", "compliant", 5, 0, true);
                add("3f8a2c1e-5b6d-4a7e-9c21-7d4e5f6a8b01", "Microsoft 365 Apps for enterprise", "application", "installed", 17, 0, true);
                add("a1c47e92-0d3b-4f5e-8a6c-2b9d1e4f7a02", "Contoso VPN Client 5.2", "application", "installed", 18, 0, true);
                add("e7b1d4f8-3c6a-4e2d-a9b5-8f0c1d3e6a07", "Company Portal", "application", "installed", 19, 0, true);
                add("9b3e5f71-2a4c-4d8e-b6f0-1c7a3e5d9f04", "Microsoft Teams", "application", e > 4 ? "installed" : "notInstalled", e > 4 ? 26 : 20, 0, true);
                add("4d7f1a3c-8e2b-4c6d-9a5f-0b3e7d1c5a05", "Adobe Acrobat Reader", "application", e > 9 ? "installed" : "notInstalled", e > 9 ? 40 : 20, 0, true);
                add("c5e8a2d6-1f4b-4a9c-8d3e-6b0f2a7c4e06", "Contoso Timesheet", "application", "notInstalled", 20, 0, false);
                add("c0000001-0000-4000-8000-000000000009", "Edge settings", "configurationPolicy", "compliant", 21, 0, false);
            }
            else if (id.EndsWith("0399"))
            {
                add("c0000001-0000-4000-8000-000000000001", "Contoso security baseline", "configurationPolicy", "compliant", 3, 0, true);
                add("3f8a2c1e-5b6d-4a7e-9c21-7d4e5f6a8b01", "Microsoft 365 Apps for enterprise", "application", "installed", 22, 0, true);
                add("a1c47e92-0d3b-4f5e-8a6c-2b9d1e4f7a02", "Contoso VPN Client 5.2", "application", "error", 40, unchecked((int)0x80070643), true);
                add("e7b1d4f8-3c6a-4e2d-a9b5-8f0c1d3e6a07", "Company Portal", "application", "notInstalled", 40, 0, true);
            }
            else
            {
                add("c0000001-0000-4000-8000-000000000001", "Contoso security baseline", "configurationPolicy", "compliant", 3, 0, true);
                add("3f8a2c1e-5b6d-4a7e-9c21-7d4e5f6a8b01", "Microsoft 365 Apps for enterprise", "application", "installed", 18, 0, true);
                add("9b3e5f71-2a4c-4d8e-b6f0-1c7a3e5d9f04", "Microsoft Teams", "application", "installed", 28, 0, true);
                if (id.EndsWith("0417")) add("4d7f1a3c-8e2b-4c6d-9a5f-0b3e7d1c5a05", "Adobe Acrobat Reader", "application", "notInstalled", 84, 0, true);
            }
            return l;
        }

        // The remediation TrackVice status, as a tenant that set up Status through Intune has it.
        public const string StatusScriptId = "d3a1c0de-5e7a-4c1d-9b2e-00000000a001";

        static DeviceStatus Status(DateTime t, string parts, bool completed)
        {
            DeviceStatus st = new DeviceStatus();
            st.TimeUtc = t;
            st.Parts = parts;
            st.Completed = completed;
            return st;
        }

        static void Add(DeviceStatus st, char scope, string id, State state, long? code)
        {
            StatusItem i = new StatusItem();
            i.Scope = scope;
            i.Id = new Guid(id);
            i.State = state;
            i.Code = code;
            st.Items.Add(i);
            if (scope == StatusItem.Device) st.DeviceApps.Add(state);
            else if (scope == StatusItem.User) st.UserApps.Add(state);
            else if (scope == StatusItem.Other) st.OtherApps.Add(state);
            else st.Scripts.Add(state);
        }

        // What the devices of the demo wrote. Intune runs the script every hour, so a status is up to an hour old.
        List<object> RunStates()
        {
            double e = Elapsed;
            List<object> l = new List<object>();
            Action<string, string, string, DeviceStatus, double> add = delegate (string id, string device, string serial, DeviceStatus st, double minAgo)
            {
                DateTime when = t0.AddMinutes(-minAgo);
                st.TimeUtc = when;
                l.Add(D("id", StatusScriptId + ":" + id, "detectionState", "success", "lastStateUpdateDateTime", Iso(when),
                    "preRemediationDetectionScriptOutput", StatusFormat.Encode(st) + "\r\n",
                    "managedDevice", D("id", id, "deviceName", device, "serialNumber", serial, "userPrincipalName", "", "osVersion", "10.0.26100.7171", "enrolledDateTime", Iso(t0.AddMinutes(-minAgo - 30)))));
            };
            // CONTOSO-LT0421: account setup runs. Teams is done, Acrobat runs, Timesheet waits.
            DeviceStatus a = Status(t0, e > 9 ? "SSS" : "SSR", true);
            Add(a, StatusItem.Device, "3f8a2c1e-5b6d-4a7e-9c21-7d4e5f6a8b01", State.Succeeded, null);
            Add(a, StatusItem.Device, "a1c47e92-0d3b-4f5e-8a6c-2b9d1e4f7a02", State.Succeeded, null);
            Add(a, StatusItem.Device, "e7b1d4f8-3c6a-4e2d-a9b5-8f0c1d3e6a07", State.Succeeded, null);
            Add(a, StatusItem.User, "9b3e5f71-2a4c-4d8e-b6f0-1c7a3e5d9f04", State.Succeeded, null);
            Add(a, StatusItem.User, "4d7f1a3c-8e2b-4c6d-9a5f-0b3e7d1c5a05", e > 9 ? State.Succeeded : State.Installing, null);
            Add(a, StatusItem.Other, "c5e8a2d6-1f4b-4a9c-8d3e-6b0f2a7c4e06", State.Pending, null);
            Add(a, StatusItem.Script, "6a2f9c10-3b4d-4e5f-8a6b-7c8d9e0f1a21", State.Succeeded, null);
            Add(a, StatusItem.Script, "7b3e0d21-4c5e-4f60-9b7c-8d9e0f1a2b32", State.Succeeded, null);
            add("b2000000-0000-4000-8000-000000000421", "CONTOSO-LT0421", "5CG4321ABC", a, 12);
            // CONTOSO-LT0399: the VPN client failed in device setup.
            DeviceStatus f = Status(t0, "SFN", false);
            Add(f, StatusItem.Device, "a1c47e92-0d3b-4f5e-8a6c-2b9d1e4f7a02", State.Failed, unchecked((int)0x80070643));
            Add(f, StatusItem.Device, "3f8a2c1e-5b6d-4a7e-9c21-7d4e5f6a8b01", State.Succeeded, null);
            Add(f, StatusItem.Device, "e7b1d4f8-3c6a-4e2d-a9b5-8f0c1d3e6a07", State.Pending, null);
            Add(f, StatusItem.Script, "6a2f9c10-3b4d-4e5f-8a6b-7c8d9e0f1a21", State.Succeeded, null);
            add("b2000000-0000-4000-8000-000000000399", "CONTOSO-LT0399", "5CG4321AA7", f, 140);
            // CONTOSO-LT0433: reset by a technician, so no new Autopilot deployment in the list. Only its status says how it goes.
            DeviceStatus r = Status(t0, "SRN", false);
            Add(r, StatusItem.Device, "3f8a2c1e-5b6d-4a7e-9c21-7d4e5f6a8b01", State.Succeeded, null);
            Add(r, StatusItem.Device, "a1c47e92-0d3b-4f5e-8a6c-2b9d1e4f7a02", State.Succeeded, null);
            Add(r, StatusItem.Device, "e7b1d4f8-3c6a-4e2d-a9b5-8f0c1d3e6a07", e > 6 ? State.Succeeded : State.Installing, null);
            Add(r, StatusItem.Other, "c5e8a2d6-1f4b-4a9c-8d3e-6b0f2a7c4e06", State.Failed, 1603);
            Add(r, StatusItem.Script, "6a2f9c10-3b4d-4e5f-8a6b-7c8d9e0f1a21", State.Succeeded, null);
            Add(r, StatusItem.Script, "7b3e0d21-4c5e-4f60-9b7c-8d9e0f1a2b32", State.Failed, 1);
            add("b2000000-0000-4000-8000-000000000433", "CONTOSO-LT0433", "5CG4321AC3", r, 25);
            return l;
        }

        public Dictionary<string, object> Post(string url, string body) { throw new GraphException("POST is not expected here."); }
        public Dictionary<string, object> Get(string url)
        {
            if (url.StartsWith(IntuneLookup.RemediationsUrl, StringComparison.Ordinal))
                return D("value", new List<object> { D("id", StatusScriptId, "displayName", StatusScript.Name) });
            if (url.StartsWith(IntuneStatusReader.ScriptsUrl + "/" + StatusScriptId + "/deviceRunStates", StringComparison.Ordinal))
                return D("value", RunStates());
            if (url == IntuneStatusReader.ScriptsUrl + "/" + StatusScriptId)
                return D("id", StatusScriptId, "displayName", StatusScript.Name, "detectionScriptContent", Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(StatusScript.Text)));
            string events = IntuneCatalog.EventsUrl;
            if (url == events || url.StartsWith(events + "?", StringComparison.Ordinal))
            {
                List<object> v = new List<object>();
                foreach (Dictionary<string, object> x in Events()) v.Add(x);
                return D("value", v);
            }
            string rest = url.Substring(events.Length + 1);
            int slash = rest.IndexOf('/');
            string id = Uri.UnescapeDataString(slash < 0 ? rest : rest.Substring(0, slash));
            if (slash < 0)
            {
                foreach (Dictionary<string, object> x in Events()) if ((string)x["id"] == id) return x;
                throw new GraphException("Not found", 404);
            }
            List<object> d = new List<object>();
            foreach (Dictionary<string, object> x in Details(id)) d.Add(x);
            return D("value", d);
        }
    }

    public sealed partial class DemoSccm : ISccmQuery
    {
        readonly DateTime t0;
        readonly DateTime opened = DateTime.UtcNow;
        public double Speed = 10;
        readonly List<Dictionary<string, object>> all = new List<Dictionary<string, object>>();

        readonly bool longRun;
        // Minutes the demo's clock is ahead: the runs are that much further on. A picture sets AheadAtStart (--at, in minutes).
        public double Ahead;
        public static double AheadAtStart;

        public DemoSccm(DateTime nowUtc) : this(nowUtc, false)
        {
        }

        // withLongRun adds a device in the middle of a long task sequence with nested groups (see RunLong).
        public DemoSccm(DateTime nowUtc, bool withLongRun)
        {
            t0 = nowUtc;
            longRun = withLongRun;
            Ahead = AheadAtStart;
            if (longRun) RunLong();
            Run(16777301, "P0120006", "P0100231", 23, true, false);
            Run(16777288, "P0120006", "P0100231", 80, true, false);
            Run(16777290, "P0120006", "P0100231", 140, true, true);
            Run(16777245, "P0120006", "P0100231", 26 * 60, true, false);
            // An earlier run on the same device that failed, so the list has a run to hide.
            Run(16777245, "P0120006", "P0100231", 29 * 60, true, true);
        }

        static readonly string[][] Steps =
        {
            new string[] { "Partition Disk 0 - UEFI", "Prepare disk", "0.6" },
            new string[] { "Apply Operating System", "Install Windows", "7.8" },
            new string[] { "Apply Windows Settings", "Install Windows", "0.2" },
            new string[] { "Apply Device Drivers - Dell Latitude 7450", "Install Windows", "3.4" },
            new string[] { "Setup Windows and Configuration Manager", "Install Windows", "8.1" },
            new string[] { "Install Microsoft 365 Apps", "Applications", "12.1" },
            new string[] { "Install Language Pack da-DK", "Applications", "0.8" },
            new string[] { "Install Language Pack fr-FR", "Applications", "0" },
            new string[] { "Install Software Updates", "Updates", "17.2" },
            new string[] { "Restart Computer", "Updates", "3.4" },
            new string[] { "Install Applications", "Applications", "24.8" },
        };

        void Row(long res, string adv, string pkg, DateTime t, long msg, string name, string action, int step, string group, long exit, string output)
        {
            Dictionary<string, object> r = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            r["ResourceID"] = res;
            r["AdvertisementID"] = adv;
            r["PackageID"] = pkg;
            r["ExecutionTime"] = t;
            r["LastStatusMsgID"] = msg;
            r["LastStatusMsgName"] = name;
            r["ActionName"] = action;
            r["Step"] = (long)step;
            r["GroupName"] = group;
            r["ExitCode"] = exit;
            r["ActionOutput"] = output;
            all.Add(r);
        }

        void Run(long res, string adv, string pkg, double startMinAgo, bool finish, bool fail)
        {
            DateTime t = t0.AddMinutes(-startMinAgo);
            Row(res, adv, pkg, t, 11140, "The task sequence execution engine started execution of a task sequence.", "", 0, "", 0, null);
            for (int i = 0; i < Steps.Length; i++)
            {
                double min = double.Parse(Steps[i][2], CultureInfo.InvariantCulture);
                if (min == 0)
                {
                    Row(res, adv, pkg, t, 11130, "The task sequence execution engine skipped the action because the condition was evaluated to be false.", Steps[i][0], i + 1, Steps[i][1], 0, null);
                    continue;
                }
                t = t.AddMinutes(min);
                if (fail && i == Steps.Length - 1)
                {
                    Row(res, adv, pkg, t, 11135, "The task sequence execution engine failed executing an action.", Steps[i][0], i + 1, Steps[i][1], unchecked((uint)0x87D00324),
                        "Install Policy for ScopeId_7E3A/Application_3d4e failed: the application was not detected after installation completed (0x87D00324)");
                    Row(res, adv, pkg, t.AddSeconds(2), 11171, "The task sequence execution engine failed execution of a task sequence.", "", 0, "", unchecked((uint)0x87D00324), null);
                    return;
                }
                Row(res, adv, pkg, t, 11134, "The task sequence execution engine successfully completed an action.", Steps[i][0], i + 1, Steps[i][1], 0, null);
                if (Steps[i][0] == "Restart Computer") Row(res, adv, pkg, t.AddSeconds(5), 11144, "The task sequence execution engine performed a reboot.", "", 0, "", 0, null);
            }
            if (finish) Row(res, adv, pkg, t.AddSeconds(4), 11143, "The task sequence execution engine successfully completed the task sequence.", "", 0, "", 0, null);
        }

        // Rows up to the demo's clock, so the running task sequence moves on while the demo is open.
        DateTime Clock
        {
            get { return t0.AddMinutes(Ahead + (DateTime.UtcNow - opened).TotalMinutes * Speed); }
        }

        public List<Dictionary<string, object>> Query(string wql)
        {
            List<Dictionary<string, object>> r = new List<Dictionary<string, object>>();
            if (wql.Contains("FROM SMS_R_System"))
            {
                string[][] names = { new string[] { "16777301", "CONTOSO-PC121" }, new string[] { "16777288", "CONTOSO-PC118" }, new string[] { "16777290", "CONTOSO-PC117" }, new string[] { "16777245", "CONTOSO-PC109" } };
                List<string[]> shown = new List<string[]>(names);
                if (longRun) shown.Add(new string[] { LongResource.ToString(CultureInfo.InvariantCulture), LongDevice });
                foreach (string[] n in shown)
                {
                    Dictionary<string, object> x = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
                    x["ResourceID"] = long.Parse(n[0], CultureInfo.InvariantCulture);
                    x["Name"] = n[1];
                    r.Add(x);
                }
                return r;
            }
            if (wql.Contains("FROM SMS_TaskSequencePackage"))
            {
                // A query for one package gets that package: the reader takes the first row.
                bool wantLong = wql.Contains("'" + LongPackageId + "'"), wantShort = wql.Contains("'P0100231'");
                bool every = !wantLong && !wantShort;
                if (every || wantShort)
                {
                    Dictionary<string, object> x = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
                    x["PackageID"] = "P0100231";
                    x["Name"] = "Windows 11 24H2 Standard";
                    r.Add(x);
                }
                if (longRun && (every || wantLong))
                {
                    Dictionary<string, object> y = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
                    y["PackageID"] = LongPackageId;
                    y["Name"] = LongName;
                    r.Add(y);
                }
                return r;
            }
            long only = 0;
            int i = wql.IndexOf("ResourceID = ", StringComparison.Ordinal);
            if (i >= 0)
            {
                string tail = wql.Substring(i + 13);
                int sp = tail.IndexOf(' ');
                only = long.Parse(sp < 0 ? tail : tail.Substring(0, sp), CultureInfo.InvariantCulture);
            }
            DateTime now = Clock;
            foreach (Dictionary<string, object> x in all)
            {
                if (only != 0 && (long)x["ResourceID"] != only) continue;
                if ((DateTime)x["ExecutionTime"] > now) continue;
                r.Add(new Dictionary<string, object>(x, StringComparer.OrdinalIgnoreCase));
            }
            return r;
        }
    }
}
