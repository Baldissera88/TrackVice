namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;

    // What to read from Intune. Each lookup needs a read permission of its own, so each is optional.
    public sealed class LookupChoice
    {
        public bool Scripts, Apps, Remediations, Profiles;

        public const string AppScope = "https://graph.microsoft.com/DeviceManagementApps.Read.All";
        public const string ConfigScope = "https://graph.microsoft.com/DeviceManagementConfiguration.Read.All";

        public bool Any
        {
            get { return Scripts || Apps || Remediations || Profiles; }
        }

        // The scopes the ticked lookups need, besides the one every Intune sign-in asks for.
        public List<string> Scopes()
        {
            List<string> l = new List<string>();
            if (Scripts || Remediations) l.Add(GraphClient.ScriptScope);
            if (Apps) l.Add(AppScope);
            if (Profiles) l.Add(ConfigScope);
            return l;
        }

        public static string Permission(string scope)
        {
            int i = scope.LastIndexOf('/');
            return i >= 0 ? scope.Substring(i + 1) : scope;
        }
    }

    // How one part of a run went: read, skipped because Graph asked to wait (read again at RetryAtUtc), or a problem.
    public sealed class PartResult
    {
        public bool Read, Skipped;
        public DateTime RetryAtUtc;
        public string Problem;
    }

    // What one run of the lookups found. A lookup that failed adds a problem and leaves the others alone.
    public sealed class LookupResult
    {
        public const string PartScripts = "scripts", PartApps = "apps", PartRemediations = "remediations", PartProfiles = "profiles";

        public readonly Dictionary<string, string> Names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public readonly List<Obs> Profiles = new List<Obs>();
        public readonly List<string> Problems = new List<string>();
        public readonly Dictionary<string, PartResult> Parts = new Dictionary<string, PartResult>();
        public int Scripts = -1, Apps = -1, Remediations = -1;
        public string DeviceNote;
        public bool ProfilesRead;

        public PartResult Part(string key)
        {
            PartResult p;
            if (!Parts.TryGetValue(key, out p)) { p = new PartResult(); Parts[key] = p; }
            return p;
        }

        public bool AnySkipped
        {
            get
            {
                foreach (PartResult p in Parts.Values) if (p.Skipped) return true;
                return false;
            }
        }

        // The earliest time a skipped part may be read again, or null.
        public DateTime? RetryAtUtc
        {
            get
            {
                DateTime? at = null;
                foreach (PartResult p in Parts.Values) if (p.Skipped && (!at.HasValue || p.RetryAtUtc < at.Value)) at = p.RetryAtUtc;
                return at;
            }
        }

        // A choice of only the skipped parts, for the read that follows.
        public LookupChoice SkippedChoice()
        {
            LookupChoice c = new LookupChoice();
            c.Scripts = Skipped(PartScripts);
            c.Apps = Skipped(PartApps);
            c.Remediations = Skipped(PartRemediations);
            c.Profiles = Skipped(PartProfiles);
            return c;
        }

        bool Skipped(string key)
        {
            PartResult p;
            return Parts.TryGetValue(key, out p) && p.Skipped;
        }

        // One short line for the status bar.
        public string Summary()
        {
            List<string> parts = new List<string>();
            if (Scripts >= 0) parts.Add(Count(Scripts, "script name"));
            if (Apps >= 0) parts.Add(Count(Apps, "app name"));
            if (Remediations >= 0) parts.Add(Count(Remediations, "remediation name"));
            if (ProfilesRead) parts.Add(Count(Profiles.Count, "configuration profile") + " for this device");
            string s = parts.Count > 0 ? "Read from Intune: " + string.Join(", ", parts.ToArray()) + "." : "";
            // A message from Graph may have no end mark: each part becomes its own sentence.
            List<string> all = new List<string>();
            all.Add(s);
            all.Add(DeviceNote);
            all.AddRange(Problems);
            all.Add(ReadAgain());
            return Txt.Sentences(all.ToArray());
        }

        // "Configuration profile names will be read again at 09:31." Null when nothing was skipped.
        public string ReadAgain()
        {
            DateTime? at = RetryAtUtc;
            if (!at.HasValue) return null;
            List<string> what = new List<string>();
            if (Skipped(PartScripts)) what.Add("script names");
            if (Skipped(PartApps)) what.Add("app names");
            if (Skipped(PartRemediations)) what.Add("remediation names");
            if (Skipped(PartProfiles)) what.Add("configuration profile names");
            string list = what.Count == 1 ? what[0] : string.Join(", ", what.GetRange(0, what.Count - 1).ToArray()) + " and " + what[what.Count - 1];
            return char.ToUpperInvariant(list[0]) + list.Substring(1) + " will be read again at " + at.Value.ToLocalTime().ToString("HH:mm", CultureInfo.InvariantCulture) + ".";
        }

        static string Count(int n, string what)
        {
            return n.ToString(CultureInfo.InvariantCulture) + " " + what + (n == 1 ? "" : "s");
        }
    }

    // When the skipped parts of a run are read again: at the time Graph named, with a little jitter, and at most three
    // times per part per hour.
    public sealed class NamesRetry
    {
        public const int MaxPerHour = 3;
        readonly Dictionary<string, List<DateTime>> tries = new Dictionary<string, List<DateTime>>();

        // The parts of the result that may be read again, and how long to wait. Null when none may.
        public LookupChoice Next(LookupResult r, DateTime nowUtc, out TimeSpan delay)
        {
            delay = TimeSpan.Zero;
            DateTime? at = r.RetryAtUtc;
            if (!at.HasValue) return null;
            LookupChoice c = new LookupChoice();
            c.Scripts = Take(r, LookupResult.PartScripts, nowUtc);
            c.Apps = Take(r, LookupResult.PartApps, nowUtc);
            c.Remediations = Take(r, LookupResult.PartRemediations, nowUtc);
            c.Profiles = Take(r, LookupResult.PartProfiles, nowUtc);
            if (!c.Any) return null;
            delay = at.Value > nowUtc ? at.Value - nowUtc : TimeSpan.Zero;
            return c;
        }

        bool Take(LookupResult r, string key, DateTime nowUtc)
        {
            PartResult p;
            if (!r.Parts.TryGetValue(key, out p) || !p.Skipped) return false;
            List<DateTime> l;
            if (!tries.TryGetValue(key, out l)) { l = new List<DateTime>(); tries[key] = l; }
            l.RemoveAll(delegate (DateTime t) { return nowUtc - t >= TimeSpan.FromHours(1); });
            if (l.Count >= MaxPerHour) return false;
            l.Add(nowUtc);
            return true;
        }

        // A part read well starts again.
        public void Done(string key)
        {
            tries.Remove(key);
        }
    }

    // Where a list from Microsoft Graph may go on. The sign-in token is sent with every page, so the link to the next
    // page is followed only when it stays on Microsoft Graph over HTTPS.
    public static class GraphLinks
    {
        public const string Host = "graph.microsoft.com";

        public static bool Trusted(string url)
        {
            Uri u;
            if (string.IsNullOrEmpty(url) || !Uri.TryCreate(url, UriKind.Absolute, out u)) return false;
            return u.Scheme == Uri.UriSchemeHttps && u.IsDefaultPort && u.UserInfo.Length == 0 && string.Equals(u.Host, Host, StringComparison.OrdinalIgnoreCase);
        }

        // A value read from Graph or a device (an ID, a user name) as one part of the path of a Graph address. "." and ".."
        // are not escaped by Uri.EscapeDataString, and the address would then go one level up, to another object of
        // Graph, with the same token, for a read or a write. Such a value names no object, so it becomes one that is not
        // there.
        public const string NotAnId = "-not-an-id-";

        public static string Segment(string value)
        {
            // Half a character outside the basic plane, or a very long text, makes EscapeDataString throw; neither is an ID.
            string v = value ?? "";
            if (v.Trim().Trim('.').Length == 0 || v.Length > 1024) return NotAnId;
            try { return Uri.EscapeDataString(v); }
            catch (UriFormatException) { return NotAnId; }
        }

        // The link to the next page, or null when there is none. A link that leaves Microsoft Graph stops the read.
        public static string Next(Dictionary<string, object> r)
        {
            string url = Http.Str(r, "@odata.nextLink");
            if (string.IsNullOrEmpty(url)) return null;
            if (!Trusted(url)) throw new GraphException("Microsoft Graph gave a link to the next page that does not point to " + Host + ", so it was not followed.");
            return url;
        }

        // A serial number, device name or user name a device reported about itself, before Intune is asked about it:
        // trimmed, and null when it is empty, too long or has control characters.
        public static string Reported(string value, int max)
        {
            string v = (value ?? "").Trim();
            if (v.Length == 0 || v.Length > max) return null;
            foreach (char c in v) if (char.IsControl(c) || c == '\u2028' || c == '\u2029') return null;
            return v;
        }
    }

    // Reads names and configuration profile states from Intune through Microsoft Graph. Read-only.
    public static class IntuneLookup
    {
        public const string AppsUrl = "https://graph.microsoft.com/beta/deviceAppManagement/mobileApps?$select=id,displayName";
        public const string RemediationsUrl = "https://graph.microsoft.com/beta/deviceManagement/deviceHealthScripts?$select=id,displayName";
        public const string DevicesUrl = "https://graph.microsoft.com/beta/deviceManagement/managedDevices";
        // Finding a device by name needs nothing of the beta. The profile states of a device are in the beta only.
        public const string FindDevicesUrl = "https://graph.microsoft.com/v1.0/deviceManagement/managedDevices";
        public const string ProfilePhase = "intune:profiles";
        public const string ProfilePhaseName = "Configuration profiles";
        const int MaxPages = 200;

        // Names and profiles are background reads: on a GraphClient they go with the Names priority, so they never take
        // the wait of the reads the user watches.
        static Dictionary<string, object> Read(IGraph g, string url)
        {
            GraphClient gc = g as GraphClient;
            return gc != null ? gc.Get(url, GraphPriority.Names) : g.Get(url);
        }

        // Graph asked to wait: when, or null for any other error.
        static DateTime? WaitUntil(Exception ex, DateTime nowUtc)
        {
            GraphWaitException w = ex as GraphWaitException;
            if (w != null) return w.RetryAfterUtc;
            GraphException ge = ex as GraphException;
            if (ge != null && ge.RetryAfter.HasValue) return nowUtc + ge.RetryAfter.Value;
            return null;
        }

        public static LookupResult Run(IGraph g, LookupChoice c, string deviceName, DateTime nowUtc)
        {
            LookupResult r = new LookupResult();
            DateTime? waitUntil = null;
            if (c.Scripts) Part(r, LookupResult.PartScripts, "Script names", GraphClient.ScriptScope, ref waitUntil, nowUtc, delegate
            {
                // Read with Names, which follows a next page only on Microsoft Graph.
                r.Scripts = Merge(r, "script names", Named(g, IntuneNames.ScriptsUrl));
            });
            if (c.Apps) Part(r, LookupResult.PartApps, "App names", LookupChoice.AppScope, ref waitUntil, nowUtc, delegate
            {
                r.Apps = Merge(r, "app names", Named(g, AppsUrl));
            });
            if (c.Remediations) Part(r, LookupResult.PartRemediations, "Remediation names", GraphClient.ScriptScope, ref waitUntil, nowUtc, delegate
            {
                r.Remediations = Merge(r, "remediation names", Named(g, RemediationsUrl));
            });
            if (c.Profiles)
            {
                deviceName = GraphLinks.Reported(deviceName, 128);
                if (string.IsNullOrEmpty(deviceName)) r.DeviceNote = "The device has no name yet, so its configuration profiles were not read.";
                else Part(r, LookupResult.PartProfiles, "Configuration profiles", LookupChoice.ConfigScope, ref waitUntil, nowUtc, delegate
                {
                    string note;
                    string id = FindDevice(g, deviceName, out note);
                    r.DeviceNote = note;
                    if (id != null)
                    {
                        r.Profiles.AddRange(Profiles(g, id, nowUtc));
                        r.ProfilesRead = true;
                    }
                });
            }
            return r;
        }

        // One part. After Graph has asked to wait, the parts that follow are skipped with the same time, without asking
        // Graph again. A part that Graph asked to wait for is skipped, not a problem: it is read again later.
        static void Part(LookupResult r, string key, string what, string scope, ref DateTime? waitUntil, DateTime nowUtc, Action read)
        {
            PartResult p = r.Part(key);
            if (waitUntil.HasValue) { p.Skipped = true; p.RetryAtUtc = waitUntil.Value; return; }
            try { read(); p.Read = true; }
            catch (Exception ex)
            {
                DateTime? at = WaitUntil(ex, nowUtc);
                if (at.HasValue)
                {
                    waitUntil = at;
                    p.Skipped = true;
                    p.RetryAtUtc = at.Value;
                    return;
                }
                p.Problem = Problem(what, scope, ex);
                r.Problems.Add(p.Problem);
            }
        }

        static int Merge(LookupResult into, string what, NameList found)
        {
            foreach (KeyValuePair<string, string> kv in found.Names) into.Names[kv.Key] = kv.Value;
            if (found.Cut) into.Problems.Add("Only the first " + found.Names.Count.ToString("N0", CultureInfo.InvariantCulture) + " " + what + " were read.");
            return found.Names.Count;
        }

        // The names of a list, and whether it has more pages than were read.
        sealed class NameList
        {
            public Dictionary<string, string> Names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            public bool Cut;
        }

        // A refusal names the permission that is missing; other errors keep Graph's own message.
        public static string Problem(string what, string scope, Exception ex)
        {
            GraphException ge = ex as GraphException;
            if (ge != null && ge.Status == 403)
                return what + " were not read: access denied. The sign-in needs consent for " + LookupChoice.Permission(scope) + ", and the account an Intune role that can read them.";
            if (ge != null && ge.Status >= 500)
                return what + " were not read: Intune answered with an error (" + GraphClient.Clean(ex.Message) + "). It is usually a passing problem on the Intune side; they are read again later.";
            return what + " were not read: " + GraphClient.Sentence(GraphClient.Clean(ex.Message));
        }

        // The type of every app in the tenant, id to the Graph type without its prefix and in lower case ("win32lobapp",
        // "officesuiteapp"). The same list as the app names; the type comes with each entry.
        public static Dictionary<string, string> AppTypes(IGraph g)
        {
            Dictionary<string, string> types = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            string url = AppsUrl;
            for (int page = 0; page < MaxPages && url != null; page++)
            {
                Dictionary<string, object> r = Read(g, url);
                foreach (Dictionary<string, object> d in Values(r))
                {
                    string id = Http.Str(d, "id"), type = Http.Str(d, "@odata.type");
                    if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(type)) continue;
                    int dot = type.LastIndexOf('.');
                    types[id.Trim('{', '}')] = (dot >= 0 ? type.Substring(dot + 1) : type.TrimStart('#')).ToLowerInvariant();
                }
                url = GraphLinks.Next(r);
            }
            return types;
        }

        // Every id and displayName in a list, page by page.
        public static Dictionary<string, string> Names(IGraph g, string url)
        {
            return Named(g, url).Names;
        }

        static NameList Named(IGraph g, string url)
        {
            NameList all = new NameList();
            Dictionary<string, string> names = all.Names;
            for (int page = 0; page < MaxPages && url != null; page++)
            {
                Dictionary<string, object> r = Read(g, url);
                foreach (Dictionary<string, object> d in Values(r))
                {
                    string id = Http.Str(d, "id"), name = Http.Str(d, "displayName");
                    if (!string.IsNullOrEmpty(id) && !string.IsNullOrEmpty(name)) names[id.Trim('{', '}')] = name;
                }
                url = GraphLinks.Next(r);
            }
            all.Cut = url != null;
            return all;
        }

        static List<Dictionary<string, object>> Values(Dictionary<string, object> r)
        {
            List<Dictionary<string, object>> l = new List<Dictionary<string, object>>();
            List<object> list = ImeJson.Get(r, "value") as List<object>;
            if (list != null)
                foreach (object o in list)
                {
                    Dictionary<string, object> d = o as Dictionary<string, object>;
                    if (d != null) l.Add(d);
                }
            return l;
        }

        public static string DeviceUrl(string deviceName)
        {
            string filter = "deviceName eq '" + deviceName.Replace("'", "''") + "'";
            return FindDevicesUrl + "?$filter=" + Uri.EscapeDataString(filter) + "&$select=id,deviceName,lastSyncDateTime";
        }

        // The Intune ID of the device with this name. Device names are not unique in Intune, so with more than
        // one match the device that synced last is taken, and the note says so.
        public static string FindDevice(IGraph g, string deviceName, out string note)
        {
            note = null;
            List<Dictionary<string, object>> found = new List<Dictionary<string, object>>();
            string url = DeviceUrl(deviceName);
            for (int page = 0; page < MaxPages && url != null; page++)
            {
                Dictionary<string, object> r = Read(g, url);
                found.AddRange(Values(r));
                url = GraphLinks.Next(r);
            }
            if (found.Count == 0)
            {
                note = "Intune has no device named " + deviceName + ", so no configuration profiles were read.";
                return null;
            }
            Dictionary<string, object> best = null;
            DateTime bestSync = DateTime.MinValue;
            foreach (Dictionary<string, object> d in found)
            {
                DateTime? sync = ImeTime.Parse(Http.Str(d, "lastSyncDateTime"));
                DateTime s = sync ?? DateTime.MinValue;
                if (best == null || s > bestSync) { best = d; bestSync = s; }
            }
            if (found.Count > 1)
                note = "Intune has " + found.Count.ToString(CultureInfo.InvariantCulture) + " devices named " + deviceName + ". The profiles are from the one that synced last" + (bestSync > DateTime.MinValue ? ", " + Txt.Local(bestSync) : "") + ".";
            return Http.Str(best, "id");
        }

        public static string ProfilesUrl(string deviceId)
        {
            return DevicesUrl + "/" + GraphLinks.Segment(deviceId) + "/deviceConfigurationStates";
        }

        public static string ProfileKey(string id)
        {
            return "intuneprofile:" + (id ?? "").ToLowerInvariant();
        }

        // One observation per configuration profile, with the state Intune last recorded for the device.
        public static List<Obs> Profiles(IGraph g, string deviceId, DateTime nowUtc)
        {
            List<Obs> list = new List<Obs>();
            string url = ProfilesUrl(deviceId);
            for (int page = 0; page < MaxPages && url != null; page++)
            {
                Dictionary<string, object> r = Read(g, url);
                foreach (Dictionary<string, object> d in Values(r))
                {
                    string id = Http.Str(d, "id");
                    if (string.IsNullOrEmpty(id)) continue;
                    string name = Http.Str(d, "displayName");
                    string raw = Http.Str(d, "state") ?? "unknown";
                    string label;
                    State st = ProfileState(raw, out label);
                    Obs o = new Obs();
                    o.TimeUtc = nowUtc;
                    o.Source = "Intune";
                    o.ItemKey = ProfileKey(id);
                    o.ItemName = string.IsNullOrEmpty(name) ? "Configuration profile " + (id.Length >= 8 ? id.Substring(0, 8) : id) : name;
                    o.WeakName = string.IsNullOrEmpty(name);
                    o.ItemKind = Kinds.Profile;
                    o.Origin = Origins.Intune;
                    o.PhaseKey = ProfilePhase;
                    o.PhaseName = ProfilePhaseName;
                    o.PhaseOrder = 94;
                    o.State = st;
                    if (st == State.Failed) o.Severity = 2;
                    o.Text = "Intune reports: " + label;
                    o.AddInfo("ID", id.ToLowerInvariant());
                    o.AddInfo("State in Intune", label);
                    o.AddInfo("Reported by", "Intune, read " + Txt.Local(nowUtc) + ". This is what the device last reported to Intune.");
                    o.AddInfo("Platform", Http.Str(d, "platformType"));
                    o.AddInfo("Settings", Http.Str(d, "settingCount"));
                    o.AddInfo("Version", Http.Str(d, "version"));
                    o.Evidence = new Evidence(EvidenceKinds.Graph, ProfilesUrl(deviceId), 0, "displayName = " + name + ", state = " + raw);
                    list.Add(o);
                }
                url = GraphLinks.Next(r);
            }
            return list;
        }

        // complianceStatus in Graph: unknown, notApplicable, compliant, remediated, nonCompliant, error, conflict, notAssigned.
        public static State ProfileState(string raw, out string label)
        {
            switch ((raw ?? "").ToLowerInvariant())
            {
                case "compliant":
                case "remediated": label = "Succeeded"; return State.Succeeded;
                case "error":
                case "noncompliant": label = "Error"; return State.Failed;
                case "conflict": label = "Conflict"; return State.Failed;
                case "notapplicable": label = "Not applicable"; return State.NotApplicable;
                case "notassigned": label = "Not assigned"; return State.NotApplicable;
                default: label = "Pending"; return State.Pending;
            }
        }

        // Applies profiles to a session and keeps them, so they are applied again after a new upload from the device.
        public static void ApplyProfiles(Engine e, List<Obs> profiles)
        {
            if (e == null || profiles == null || profiles.Count == 0) return;
            HashSet<string> keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Obs o in profiles) keys.Add(o.ItemKey);
            e.Kept.RemoveAll(delegate (Obs o) { return keys.Contains(o.ItemKey); });
            e.Kept.AddRange(profiles);
            Batch b = new Batch();
            b.Obs.AddRange(profiles);
            e.Apply(b);
        }

        // A name a device gave an item when it knew only its ID: the ID itself, or a label with the start of it.
        public static bool WeakName(Item i, string id)
        {
            if (string.IsNullOrEmpty(i.Name) || string.IsNullOrEmpty(id)) return true;
            if (string.Equals(i.Name, id, StringComparison.OrdinalIgnoreCase) || i.Name == i.Key) return true;
            string start = id.Length >= 8 ? id.Substring(0, 8) : id;
            return i.Name.IndexOf(start, StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }
}
