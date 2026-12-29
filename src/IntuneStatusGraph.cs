namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;

    // The status of one device as Intune returned it: the line the script wrote, and what Intune itself knows of the device.
    public sealed class StatusRecord
    {
        public DeviceStatus Status;
        // The line as it was read, already checked by StatusFormat.
        public string Raw;
        public string DeviceId, Device, Serial, User, Os;
        public DateTime? EnrolledUtc;
        // When the script ran: Intune's time for the run when it gives one, otherwise the time the device wrote.
        public DateTime WhenUtc;
    }

    // Turns a status into what the windows show: a row of the list, and the items of a session.
    public static class StatusView
    {
        public const string Source = "Intune, status from the device";
        public const string KeyPrefix = "status:";
        public const string PartsPhase = "intune:status";
        public const string PartsPhaseName = "Enrollment Status Page, as the device reports it";
        // What the Profile column says for a device that only has a status: where the row comes from.
        public const string RowSource = "Status from the device, hourly";
        // Intune runs the script every hour. After this long without a new status a device that was busy is no longer called busy.
        public static readonly TimeSpan Stale = TimeSpan.FromHours(3);

        static readonly string[] PartNames = { "Device preparation", "Device setup", "Account setup" };

        public static string PartName(int i)
        {
            return PartNames[i];
        }

        static State? PartState(char c)
        {
            switch (c)
            {
                case 'N': return State.Pending;
                case 'R': return State.Installing;
                case 'S': return State.Succeeded;
                case 'F': return State.Failed;
                default: return null;
            }
        }

        static bool DeviceDone(DeviceStatus s)
        {
            return s.Parts[1] == 'S' || (s.Completed && s.Parts[1] != 'R' && s.Parts[1] != 'F');
        }

        // Where the device is, in a few words.
        public static string Phase(DeviceStatus s)
        {
            for (int i = 0; i < 3; i++) if (s.Parts[i] == 'F') return PartNames[i] + " failed";
            for (int i = 0; i < 3; i++) if (s.Parts[i] == 'R') return PartNames[i];
            if (s.Parts[2] == 'S') return "Enrollment Status Page done";
            if (DeviceDone(s)) return "Device setup done, account setup not started";
            if (s.Parts[0] == 'S') return "Device preparation done";
            if (s.Parts == "XXX" || s.Parts == "NNN")
            {
                StatusCounts all = Everything(s);
                if (all.Running > 0) return "Installing apps";
                if (all.Total > 0) return "No Enrollment Status Page on the device";
            }
            return "Not started";
        }

        static StatusCounts Everything(DeviceStatus s)
        {
            StatusCounts c = s.EspApps;
            c.Done += s.OtherApps.Done;
            c.Running += s.OtherApps.Running;
            c.Waiting += s.OtherApps.Waiting;
            c.Failed += s.OtherApps.Failed;
            return c;
        }

        // One state for the whole device, for the list.
        public static State Overall(DeviceStatus s)
        {
            for (int i = 0; i < 3; i++) if (s.Parts[i] == 'F') return State.Failed;
            for (int i = 0; i < 3; i++) if (s.Parts[i] == 'R') return State.Installing;
            if (s.Parts[2] == 'S' || DeviceDone(s)) return State.Succeeded;
            if (s.Parts[0] == 'S') return State.Installing;
            StatusCounts all = Everything(s);
            if (all.Running > 0) return State.Installing;
            if (all.Failed > 0) return State.Failed;
            if (all.Done > 0 && all.Waiting == 0) return State.Succeeded;
            return all.Total > 0 ? State.Pending : State.Unknown;
        }

        // How much of what the ESP waits for is done, or null when it waits for nothing the script could count.
        public static int? Percent(DeviceStatus s)
        {
            StatusCounts c = s.EspApps;
            if (c.Total == 0) return null;
            return (int)Math.Round(100.0 * c.Done / c.Total);
        }

        static string N(int n, string one)
        {
            return n.ToString(CultureInfo.InvariantCulture) + " " + one + (n == 1 ? "" : "s");
        }

        public static string AppsText(StatusCounts c)
        {
            if (c.Total == 0) return "";
            string s = c.Done.ToString(CultureInfo.InvariantCulture) + " of " + N(c.Total, "app") + " done";
            if (c.Running > 0) s += ", " + c.Running.ToString(CultureInfo.InvariantCulture) + " running";
            if (c.Failed > 0) s += ", " + c.Failed.ToString(CultureInfo.InvariantCulture) + " failed";
            return s;
        }

        // The text of the row: where the device is, the apps the ESP waits for, what failed, and how old the status is.
        public static string Summary(DeviceStatus s, DateTime whenUtc, DateTime nowUtc)
        {
            List<string> parts = new List<string>();
            parts.Add(Phase(s));
            string apps = AppsText(s.EspApps);
            if (apps.Length > 0) parts.Add(apps);
            int otherFailed = s.OtherApps.Failed + s.Scripts.Failed;
            if (otherFailed > 0) parts.Add(N(s.OtherApps.Failed, "other app") + " and " + N(s.Scripts.Failed, "script") + " failed");
            parts.Add("device status " + Txt.Ago(whenUtc, nowUtc));
            return string.Join(" · ", parts.ToArray());
        }

        public static bool IsStale(StatusRecord r, DateTime nowUtc)
        {
            return nowUtc - r.WhenUtc > Stale;
        }

        // A row for a device that has a status but no Autopilot deployment in the list.
        public static RemoteDeployment ToDeployment(StatusRecord r, DateTime nowUtc)
        {
            RemoteDeployment d = new RemoteDeployment();
            d.Key = KeyPrefix + r.DeviceId;
            d.Device = string.IsNullOrEmpty(r.Device) ? (string.IsNullOrEmpty(r.Serial) ? r.DeviceId : r.Serial) : r.Device;
            d.Serial = r.Serial;
            d.User = r.User;
            d.EnrollUser = r.User;
            d.Profile = RowSource;
            d.State = Overall(r.Status);
            if (States.IsActive(d.State) && IsStale(r, nowUtc)) d.State = State.Unknown;
            d.StateText = Summary(r.Status, r.WhenUtc, nowUtc);
            d.StartUtc = r.EnrolledUtc;
            d.LastUtc = r.WhenUtc;
            if (!States.IsActive(d.State) && d.State != State.Unknown) d.EndUtc = r.WhenUtc;
            return d.Clean();
        }

        static Obs Base(StatusRecord r, string key, string name, string kind, string phase)
        {
            Obs o = new Obs();
            o.TimeUtc = r.WhenUtc;
            o.Source = "Device status";
            o.ItemKey = key;
            o.ItemName = name;
            o.ItemKind = kind;
            o.Origin = Origins.Intune;
            o.PhaseKey = phase;
            o.Evidence = new Evidence(EvidenceKinds.Graph, "deviceHealthScripts (" + StatusScript.Name + ") / deviceRunStates, device " + r.DeviceId, 0, r.Raw);
            o.AddInfo("Reported by", "The script " + StatusScript.Name + " on the device, " + Txt.Local(r.WhenUtc) + ". Intune runs it every hour, so this can be up to an hour old, and longer when the device was off.");
            return o;
        }

        static string StateWord(State s)
        {
            return s == State.Succeeded ? "done" : s == State.Installing ? "running" : s == State.Failed ? "failed" : "waiting";
        }

        // The items of a status. With parts, the three parts of the ESP are items too: left out when the deployment that
        // Intune itself reports is shown beside it, which has them already.
        public static Batch ToBatch(StatusRecord r, DateTime nowUtc, SnapshotDiff diff, bool parts)
        {
            Batch b = new Batch();
            DeviceStatus s = r.Status;
            b.Info.Add(new Pair("Status from the device", Txt.Local(r.WhenUtc) + ", " + Phase(s).ToLowerInvariant()));
            string esp = AppsText(s.EspApps);
            if (esp.Length > 0) b.Info.Add(new Pair("Apps the ESP waits for", esp));
            string other = AppsText(s.OtherApps);
            if (other.Length > 0) b.Info.Add(new Pair("Other apps", other));
            if (s.Scripts.Total > 0) b.Info.Add(new Pair("Platform scripts", s.Scripts.Done.ToString(CultureInfo.InvariantCulture) + " of " + s.Scripts.Total.ToString(CultureInfo.InvariantCulture) + " done" + (s.Scripts.Failed > 0 ? ", " + s.Scripts.Failed.ToString(CultureInfo.InvariantCulture) + " failed" : "")));
            if (parts)
            {
                b.Info.Add(new Pair("Source", "Intune (Microsoft Graph), status from the device"));
                b.Info.Add(new Pair("Device", r.Device));
                if (!string.IsNullOrEmpty(r.Serial)) b.Info.Add(new Pair("Serial number", r.Serial));
                if (!string.IsNullOrEmpty(r.User)) b.Info.Add(new Pair("User", r.User));
                if (!string.IsNullOrEmpty(r.Os)) b.Info.Add(new Pair("Windows", r.Os));
                if (r.EnrolledUtc.HasValue) b.Info.Add(new Pair("Enrolled in Intune", Txt.Local(r.EnrolledUtc.Value)));
                for (int i = 0; i < 3; i++)
                {
                    State? ps = PartState(s.Parts[i]);
                    if (!ps.HasValue || !diff.Changed("part:" + i, ps.Value.ToString())) continue;
                    Obs o = Base(r, KeyPrefix + "part:" + i, PartNames[i], Kinds.Enrollment, PartsPhase);
                    o.PhaseName = PartsPhaseName;
                    o.PhaseOrder = 31;
                    o.State = ps;
                    o.Text = PartNames[i] + ": " + (ps.Value == State.Pending ? "not started" : StateWord(ps.Value));
                    if (ps.Value == State.Failed) o.Severity = 2;
                    b.Obs.Add(o);
                }
            }
            foreach (StatusItem i in s.Items)
            {
                string sig = i.State + "|" + i.Code;
                if (!diff.Changed(i.Scope + ":" + i.IdText, sig)) continue;
                Obs o;
                string start = i.IdText.Substring(0, 8);
                if (i.Scope == StatusItem.Script)
                {
                    o = Base(r, MdmWatch.ScriptKey(i.IdText), MdmWatch.ScriptName(i.IdText), Kinds.Script, Phases.Scripts);
                }
                else
                {
                    bool tracked = i.Scope != StatusItem.Other;
                    o = Base(r, IntuneKeys.App(i.IdText), "App " + start, Kinds.Win32App, tracked ? "intune:esp-apps" : Phases.IntuneApps);
                    o.PhaseName = tracked ? "Apps the ESP waits for" : "Apps";
                    o.PhaseOrder = tracked ? 45 : 90;
                    o.AddInfo("Tracked by the ESP", tracked ? "Yes, in " + (i.Scope == StatusItem.Device ? "device setup" : "account setup") : "No");
                }
                o.WeakName = true;
                o.State = i.State;
                o.AddInfo("ID", i.IdText);
                if (i.Code.HasValue && i.Code.Value != 0) o.ExitCode = i.Code;
                o.Text = "Device status: " + StateWord(i.State) + (i.Code.HasValue && i.Code.Value != 0 ? ", " + Errors.Describe(i.Code.Value) : "");
                if (i.State == State.Failed) o.Severity = 2;
                b.Obs.Add(o);
            }
            if (s.Short && diff.Changed("short", "1"))
                b.Notes.Add("The script on the device stopped early, because the registry had more keys than it reads or it ran too long. Some apps or scripts may be missing.");
            if (s.Omitted > 0 && diff.Changed("omitted", s.Omitted.ToString(CultureInfo.InvariantCulture)))
                b.Notes.Add("The device has " + N(s.Omitted, "more item") + " than fit in the status Intune keeps (" + StatusFormat.MaxChars.ToString(CultureInfo.InvariantCulture) + " characters). Failed and running items are listed first; the counts in the header are complete.");
            if (IsStale(r, nowUtc) && States.IsActive(Overall(s)) && diff.Changed("stale", r.WhenUtc.Ticks.ToString(CultureInfo.InvariantCulture)))
                b.Notes.Add("The last status from the device is " + Txt.Ago(r.WhenUtc, nowUtc) + ". It may be off, restarting, or done: Intune only passes on a new status when the device has reported one.");
            return b;
        }
    }

    public sealed class StatusReadResult
    {
        public readonly List<StatusRecord> Records = new List<StatusRecord>();
        // The ID of the remediation in Intune, or null when there is none with the name.
        public string ScriptId;
        // Devices Intune returned, and those of them whose output was not a status.
        public int Devices, NotStatus;
        // Remediations with the name, and those whose script was not TrackVice's (or was not returned).
        public int Named, NotOurs;
        // Why nothing was read, or null.
        public string Problem;
        // The sign-in has no consent to read scripts, so nothing was asked. Not an error: most tenants do not use the remediation.
        public bool NoConsent;
        // The read itself failed (a wait, a time-out, a refusal): Problem says why.
        public bool ReadFailed;
        // More devices than were read.
        public bool Cut;
    }

    // Reads the output of the remediation "TrackVice status" for every device, through Microsoft Graph. Read-only.
    public static class IntuneStatusReader
    {
        public const string ScriptsUrl = "https://graph.microsoft.com/beta/deviceManagement/deviceHealthScripts";
        const string DeviceFields = "id,deviceName,serialNumber,userPrincipalName,enrolledDateTime,osVersion";
        public const int MaxPages = 200;
        public const int MaxDevices = 50000;

        public const int MaxCandidates = 10;

        // The remediation whose output is read: the one bound at setup when it is still there, else one with the name
        // TrackVice gives it. Never by the name alone: its detection script is read, and only TrackVice's own is taken,
        // so a remediation someone else named the same cannot put statuses in the list.
        public static string FindScript(IGraph g)
        {
            return FindScript(g, null, new StatusReadResult());
        }

        public static string FindScript(IGraph g, string boundId, StatusReadResult res)
        {
            List<string> candidates = new List<string>();
            if (GraphClient.IsGuid(boundId)) candidates.Add(boundId.Trim().ToLowerInvariant());
            foreach (KeyValuePair<string, string> kv in IntuneLookup.Names(g, IntuneLookup.RemediationsUrl))
                if (string.Equals(kv.Value.Trim(), StatusScript.Name, StringComparison.OrdinalIgnoreCase) && GraphClient.IsGuid(kv.Key))
                {
                    res.Named++;
                    string id = kv.Key.ToLowerInvariant();
                    if (!candidates.Contains(id)) candidates.Add(id);
                }
            for (int i = 0; i < candidates.Count && i < MaxCandidates; i++)
            {
                Dictionary<string, object> d;
                try { d = g.Get(ScriptsUrl + "/" + GraphLinks.Segment(candidates[i])); }
                catch (GraphException ex)
                {
                    // The bound one was deleted: the others are tried. Any other refusal stops the read.
                    if (ex.Status == 404) continue;
                    throw;
                }
                if (StatusScript.IsKnown(StatusScript.Decode(Http.Str(d, "detectionScriptContent")))) return candidates[i];
                res.NotOurs++;
            }
            return null;
        }

        public static string StatesUrl(string scriptId)
        {
            return ScriptsUrl + "/" + GraphLinks.Segment(scriptId) + "/deviceRunStates?$expand=" + Uri.EscapeDataString("managedDevice($select=" + DeviceFields + ")");
        }

        // The same without the $select inside $expand, for a Graph that refuses it. The device then comes with every field,
        // and only the ones above are read.
        public static string PlainStatesUrl(string scriptId)
        {
            return ScriptsUrl + "/" + GraphLinks.Segment(scriptId) + "/deviceRunStates?$expand=managedDevice";
        }

        public static StatusReadResult Read(IGraph g, DateTime nowUtc)
        {
            return Read(g, nowUtc, null);
        }

        public static StatusReadResult Read(IGraph g, DateTime nowUtc, string boundId)
        {
            StatusReadResult res = new StatusReadResult();
            try
            {
                res.ScriptId = FindScript(g, boundId, res);
                if (res.ScriptId == null)
                {
                    if (res.NotOurs > 0) res.Problem = "A remediation named " + StatusScript.Name + " is in the tenant, but its script is not the one of this TrackVice, or Intune did not return it, so its output is not read. Set it up again from TrackVice.";
                    return res;
                }
                // The newest status of every device: a device that was enrolled again is in Intune twice for a while.
                Dictionary<string, StatusRecord> newest = new Dictionary<string, StatusRecord>(StringComparer.OrdinalIgnoreCase);
                string url = StatesUrl(res.ScriptId);
                for (int page = 0; page < MaxPages && url != null && res.Devices < MaxDevices; page++)
                {
                    Dictionary<string, object> r;
                    try { r = g.Get(url); }
                    catch (GraphException ex)
                    {
                        if (page > 0 || ex.Status != 400) throw;
                        url = PlainStatesUrl(res.ScriptId);
                        r = g.Get(url);
                    }
                    List<object> list = ImeJson.Get(r, "value") as List<object>;
                    if (list != null)
                        foreach (object o in list)
                        {
                            Dictionary<string, object> d = o as Dictionary<string, object>;
                            if (d == null) continue;
                            if (++res.Devices > MaxDevices) break;
                            StatusRecord rec = ToRecord(d, nowUtc);
                            if (rec == null) { res.NotStatus++; continue; }
                            string k = string.IsNullOrEmpty(rec.Serial) ? "id:" + rec.DeviceId : "sn:" + rec.Serial;
                            StatusRecord old;
                            if (!newest.TryGetValue(k, out old) || rec.WhenUtc > old.WhenUtc) newest[k] = rec;
                        }
                    url = GraphLinks.Next(r);
                }
                if (url != null || res.Devices > MaxDevices)
                {
                    res.Cut = true;
                    res.Problem = "Only the first " + Math.Min(res.Devices, MaxDevices).ToString("N0", CultureInfo.InvariantCulture) + " device statuses were read. The rest show what Intune itself reports.";
                }
                res.Records.AddRange(newest.Values);
                res.Records.Sort(delegate (StatusRecord a, StatusRecord b) { return b.WhenUtc.CompareTo(a.WhenUtc); });
            }
            catch (GraphException ex)
            {
                res.ReadFailed = true;
                res.Problem = IntuneLookup.Problem("The device statuses", GraphClient.ScriptScope, ex);
            }
            catch (Exception ex)
            {
                // The statuses are an addition to the list: whatever goes wrong reading them, the list itself is still shown.
                if (ex is System.Threading.ThreadAbortException || ex is OutOfMemoryException) throw;
                res.Records.Clear();
                res.ReadFailed = true;
                res.Problem = "The device statuses could not be read: " + Txt.Short(ex.Message, 200);
            }
            return res;
        }

        // One device of the list, or null when its output is not a status or Intune does not say which device it is.
        // Everything here was written by a device or passed through one, so it is checked before it is used.
        public static StatusRecord ToRecord(Dictionary<string, object> runState, DateTime nowUtc)
        {
            Dictionary<string, object> md = ImeJson.Get(runState, "managedDevice") as Dictionary<string, object>;
            string id = (Http.Str(md, "id") ?? "").Trim();
            if (!GraphClient.IsGuid(id)) return null;
            string raw = Http.Str(runState, "preRemediationDetectionScriptOutput");
            DeviceStatus st = StatusFormat.Decode(raw);
            if (st == null) return null;
            StatusRecord r = new StatusRecord();
            r.Status = st;
            r.Raw = raw.Trim(' ', '\r', '\n', '\t');
            r.DeviceId = id.ToLowerInvariant();
            r.Device = Txt.Clean(GraphLinks.Reported(Http.Str(md, "deviceName"), 128), Session.MaxName, false);
            r.Serial = Txt.Clean(GraphLinks.Reported(Http.Str(md, "serialNumber"), 128), Session.MaxName, false);
            r.User = Txt.Clean(GraphLinks.Reported(Http.Str(md, "userPrincipalName"), 256), Session.MaxName, false);
            r.Os = Txt.Clean(GraphLinks.Reported(Http.Str(md, "osVersion"), 64), 64, false);
            r.EnrolledUtc = IntuneCatalog.Time(md, "enrolledDateTime");
            // The device's own clock can be wrong. Intune's time for the run is taken when it has one, and no time is in the future.
            DateTime when = IntuneCatalog.Time(runState, "lastStateUpdateDateTime") ?? st.TimeUtc;
            if (when > nowUtc) when = nowUtc;
            r.WhenUtc = Txt.Sane(when);
            if (r.EnrolledUtc.HasValue && r.EnrolledUtc.Value > r.WhenUtc) r.EnrolledUtc = null;
            return r;
        }
    }

    // The Autopilot deployments Intune lists, with the status the devices wrote themselves where there is one. A device
    // with a status and no deployment in the list gets a row of its own. Without the remediation in the tenant, or
    // without the permission to read it, this is the list it wraps and nothing more.
    public sealed class IntuneStatusCatalog : IRemoteCatalog
    {
        readonly IRemoteCatalog inner;
        readonly IGraph graph;
        readonly object gate = new object();
        StatusReadResult last;
        DateTime lastRead = DateTime.MinValue;
        // The statuses change once an hour at most, so they are read again no more often than this.
        public int CacheSeconds = 300;
        // The ID of the remediation that setup made for this customer, when this PC knows it.
        public string BoundId;
        public Func<DateTime> Clock = delegate { return DateTime.UtcNow; };

        public IntuneStatusCatalog(IRemoteCatalog inner, IGraph g)
        {
            this.inner = inner;
            graph = g;
        }

        // The Autopilot list of a sign-in, with the device statuses where the tenant has them.
        public static IntuneStatusCatalog For(IGraph g)
        {
            return new IntuneStatusCatalog(new IntuneCatalog(g), g);
        }

        // A few words for the status line when the statuses could not be read, or null. Silent without the consent to
        // read scripts and without the remediation: then the list is simply Intune's own, as before.
        public string Warning
        {
            get
            {
                StatusReadResult r = last;
                if (r == null || r.NoConsent || r.Problem == null) return null;
                if (r.Cut) return Txt.Short(r.Problem, 160);
                if (r.Records.Count > 0) return "device statuses of " + statusUtc.ToLocalTime().ToString("HH:mm", CultureInfo.InvariantCulture) + ", not read again: " + Txt.Short(r.Problem, 160);
                return "device statuses not read: " + Txt.Short(r.Problem, 160);
            }
        }

        // When the statuses that are shown were read.
        DateTime statusUtc = DateTime.MinValue;

        // The pages of the Autopilot list, or null when it is another list.
        public RemoteIntuneList Pages
        {
            get { IntuneCatalog c = inner as IntuneCatalog; return c == null ? null : c.Pages; }
        }

        public string Title
        {
            get { return inner.Title; }
        }

        public string Source
        {
            get
            {
                StatusReadResult r = last;
                string s = inner.Source;
                if (r != null && r.Records.Count > 0) s += " · status from " + r.Records.Count.ToString(CultureInfo.InvariantCulture) + (r.Records.Count == 1 ? " device" : " devices");
                return s;
            }
        }

        public int RefreshSeconds
        {
            get { return inner.RefreshSeconds; }
        }

        // What the last read found: for a line under the list.
        public StatusReadResult Last
        {
            get { return last; }
        }

        // One line that says what the statuses add, or why they are not there. Null before the first read.
        public string Note
        {
            get
            {
                StatusReadResult r = last;
                if (r == null) return null;
                if (r.Problem != null) return r.Problem;
                if (r.ScriptId == null) return "No remediation named " + StatusScript.Name + " in this tenant, so the list is what Intune itself reports.";
                string more = r.Named > 1 ? " Intune has " + r.Named.ToString(CultureInfo.InvariantCulture) + " remediations with that name: only the one with TrackVice's script is read; delete the others." : "";
                if (r.Records.Count == 0) return "The remediation " + StatusScript.Name + " is there, but no device has reported a status yet. Intune runs it every hour." + more;
                return "Status from " + r.Records.Count.ToString(CultureInfo.InvariantCulture) + (r.Records.Count == 1 ? " device" : " devices") + ", written by the remediation " + StatusScript.Name + " and read from Intune. Updated every hour." + more;
            }
        }

        StatusReadResult Statuses(DateTime nowUtc)
        {
            lock (gate)
            {
                if (last != null && nowUtc - lastRead < TimeSpan.FromSeconds(CacheSeconds) && nowUtc >= lastRead) return last;
                GraphClient c = graph as GraphClient;
                StatusReadResult r;
                if (c != null && !c.CanReadScripts)
                {
                    r = new StatusReadResult();
                    r.NoConsent = true;
                    r.Problem = "The device statuses were not read: this sign-in has no consent for " + LookupChoice.Permission(GraphClient.ScriptScope) + ".";
                }
                else r = IntuneStatusReader.Read(graph, nowUtc, BoundId);
                // A read that failed does not take away what was read before: the old statuses stay, with the reason.
                if (r.ReadFailed && r.Records.Count == 0 && last != null && last.Records.Count > 0)
                {
                    StatusReadResult both = new StatusReadResult();
                    both.Records.AddRange(last.Records);
                    both.ScriptId = last.ScriptId;
                    both.Devices = last.Devices;
                    both.NotStatus = last.NotStatus;
                    both.Named = last.Named;
                    both.NotOurs = last.NotOurs;
                    both.Problem = r.Problem;
                    both.ReadFailed = true;
                    r = both;
                }
                else statusUtc = nowUtc;
                last = r;
                lastRead = nowUtc;
                return r;
            }
        }

        // The status that belongs to a deployment: the same serial number, or the same name when there is no serial
        // number, and written after the deployment started, so the status of an earlier enrollment is not shown for a new one.
        public static StatusRecord Match(List<StatusRecord> records, RemoteDeployment d)
        {
            if (d == null) return null;
            foreach (StatusRecord r in records)
            {
                bool same = !string.IsNullOrEmpty(d.Serial) && !string.IsNullOrEmpty(r.Serial)
                    ? string.Equals(d.Serial, r.Serial, StringComparison.OrdinalIgnoreCase)
                    : !string.IsNullOrEmpty(d.Device) && string.Equals(d.Device, r.Device, StringComparison.OrdinalIgnoreCase);
                if (!same) continue;
                if (d.StartUtc.HasValue && r.WhenUtc < d.StartUtc.Value) continue;
                return r;
            }
            return null;
        }

        public List<RemoteDeployment> List(DateTime sinceUtc)
        {
            List<RemoteDeployment> list = inner.List(sinceUtc);
            DateTime now = Clock();
            StatusReadResult st = Statuses(now);
            if (st.Records.Count == 0) return list;
            HashSet<StatusRecord> used = new HashSet<StatusRecord>();
            foreach (RemoteDeployment d in list)
            {
                StatusRecord r = Match(st.Records, d);
                if (r == null) continue;
                used.Add(r);
                d.StateText = Txt.Clean((string.IsNullOrEmpty(d.StateText) ? "" : d.StateText + " · ") + StatusView.Summary(r.Status, r.WhenUtc, now), Session.MaxName, false);
                if (r.WhenUtc > d.LastUtc) d.LastUtc = r.WhenUtc;
            }
            foreach (StatusRecord r in st.Records)
            {
                if (used.Contains(r) || r.WhenUtc < sinceUtc) continue;
                list.Add(StatusView.ToDeployment(r, now));
            }
            list.Sort(IntuneCatalog.Order);
            return list;
        }

        public StatusRecord Find(RemoteDeployment d, DateTime nowUtc)
        {
            StatusReadResult st = Statuses(nowUtc);
            if (d.Key != null && d.Key.StartsWith(StatusView.KeyPrefix, StringComparison.Ordinal))
            {
                string id = d.Key.Substring(StatusView.KeyPrefix.Length);
                foreach (StatusRecord r in st.Records) if (string.Equals(r.DeviceId, id, StringComparison.OrdinalIgnoreCase)) return r;
                return null;
            }
            return Match(st.Records, d);
        }

        public static bool IsStatusOnly(RemoteDeployment d)
        {
            return d != null && d.Key != null && d.Key.StartsWith(StatusView.KeyPrefix, StringComparison.Ordinal);
        }

        public IRemoteFeed Open(RemoteDeployment d)
        {
            return new IntuneStatusFeed(IsStatusOnly(d) ? null : inner.Open(d), this, d);
        }
    }

    // Follows one device: the deployment Intune reports, when there is one, and the status the device wrote.
    public sealed class IntuneStatusFeed : IRemoteFeed
    {
        readonly IRemoteFeed inner;
        readonly IntuneStatusCatalog catalog;
        readonly RemoteDeployment deployment;
        readonly SnapshotDiff diff = new SnapshotDiff();
        bool said;

        public IntuneStatusFeed(IRemoteFeed inner, IntuneStatusCatalog catalog, RemoteDeployment d)
        {
            this.inner = inner;
            this.catalog = catalog;
            deployment = d;
        }

        public string Mode
        {
            get { return Modes.Intune; }
        }

        public int PollMs
        {
            get { return inner != null ? inner.PollMs : 60000; }
        }

        public Batch Read(DateTime nowUtc)
        {
            Batch b = inner != null ? inner.Read(nowUtc) : new Batch();
            StatusRecord r = catalog.Find(deployment, nowUtc);
            if (r == null)
            {
                if (inner == null) throw new GraphException("Intune no longer returns a status for this device.");
                return b;
            }
            Batch s = StatusView.ToBatch(r, nowUtc, diff, inner == null);
            b.Obs.AddRange(s.Obs);
            b.Info.AddRange(s.Info);
            b.Notes.AddRange(s.Notes);
            if (!said)
            {
                said = true;
                b.Notes.Add(inner == null
                    ? "This device is shown from the status it wrote itself: the remediation " + StatusScript.Name + " runs on it every hour, and TrackVice reads its one line of output from Intune. It shows which apps and scripts are done, running or failed, with error codes, but no log lines and nothing between two runs."
                    : "Items marked Device status come from the remediation " + StatusScript.Name + ", which runs on the device every hour. They can be up to an hour behind.");
            }
            return b;
        }
    }
}
