namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Text;

    // One device in the storage of a customer, as the uploads show it.
    public sealed class CleanDevice
    {
        public string Name = "";
        public DateTime LastSeenUtc;
        // How many sessions of it are in the storage.
        public int Deployments;
        public string State = "";

        public bool Active(DateTime nowUtc)
        {
            return LastSeenUtc > nowUtc - CleanUp.ActiveFor;
        }
    }

    // What a store of TrackVice's blobs can do for Clean up. The real one signs a short link with the account key
    // (AzureCleanStore); the tests have a fake.
    public interface ICleanStore
    {
        // Throws CleanStoreException when the store refuses, before anything is listed or deleted.
        void Check();
        // The blobs under a prefix, with their metadata.
        List<StoreEntry> List(string container, string prefix);
        // True when the blob was deleted, false when it was not there any more.
        bool Delete(string container, string name);
    }

    public sealed class CleanStoreException : Exception
    {
        public readonly int Status;
        public readonly string Code;

        public CleanStoreException(string message, int status, string code) : base(message)
        {
            Status = status;
            Code = code ?? "";
        }

        // Azure said no to the link: it is refused, expired, or the network does not let this PC in.
        public bool Refused
        {
            get { return Status == 401 || Status == 403; }
        }
    }

    // Where the blobs of a customer are: customer storage has three containers, Hosted storage has one for the customer.
    public sealed class CleanTarget
    {
        public string Where = "";
        public bool Hosted;
        // Null: not there for this customer.
        public string Sessions, Agent, Live;

        public static CleanTarget CustomerStorage(string account)
        {
            CleanTarget t = new CleanTarget();
            t.Where = account;
            t.Sessions = Arm.Sessions;
            t.Agent = Arm.AgentFiles;
            t.Live = LiveViewContract.LiveContainer;
            return t;
        }

        // The customer's container in Hosted storage. It has sessions, logs and history only.
        public static CleanTarget HostedStorage(string container)
        {
            CleanTarget t = new CleanTarget();
            t.Where = "Hosted storage";
            t.Hosted = true;
            t.Sessions = container;
            return t;
        }
    }

    // The names of Clean up in menus, buttons and the command palette (Clean up devices / Hide from the dashboard / Show again).
    public static class CleanUpTexts
    {
        public const string CleanUp = "Clean up devices", Hide = "Hide from the dashboard", Hidden = "Hidden devices", ShowAgain = "Show again";
        public const string ActionClean = "clean", ActionHide = "hide", ActionHidden = "hidden";
        // Words the command palette also finds them by.
        public const string CleanUpWords = "clean up delete remove old test data devices tidy sessions logs pattern", HideWords = "hide devices dashboard overview test hidden show again";
        public const string HiddenWords = "hidden devices show again hide";
    }

    public static class CleanKinds
    {
        public const string Sessions = "sessions", Logs = "logs", Live = "live", Requests = "requests", History = "history", Local = "local";
    }

    public enum CleanState { Waiting, Done, Failed }

    public sealed class CleanBlob
    {
        public string Container = "", Name = "";
    }

    // One kind of data to delete, with the blobs found and what happened to them.
    public sealed class CleanStep
    {
        public string Kind = "", Title = "", Detail = "";
        public bool Selected = true;
        // What the plan found, and what is still to delete.
        public int Found;
        public readonly List<CleanBlob> Remaining = new List<CleanBlob>();
        public int Deleted;
        public CleanState State = CleanState.Waiting;
        public readonly List<string> Problems = new List<string>();

        // True for a step that has run and has nothing left.
        public bool Finished
        {
            get { return State == CleanState.Done; }
        }

        public string Count
        {
            get { return Found.ToString(CultureInfo.InvariantCulture); }
        }

        // "deleted 12 of 14" for the result page.
        public string Result
        {
            get
            {
                if (State == CleanState.Waiting) return "Not run yet.";
                if (Kind == CleanKinds.Local) return State == CleanState.Done ? "Forgot " + Found + (Found == 1 ? " entry." : " entries.") : "Forgot " + Deleted + " of " + Found + " entries. " + (Problems.Count > 0 ? Problems[0] : "");
                string s = "Deleted " + Deleted + " of " + Found + ".";
                if (Problems.Count > 0) s += " " + Problems[0];
                if (Problems.Count > 1) s += " " + (Problems.Count - 1) + " more failed.";
                return s;
            }
        }
    }

    // What this PC keeps for the devices: recent devices, the Overview list, local copies of logs.
    public sealed class CleanLocalCounts
    {
        public int Recent, ListRows, LogCopies, Hidden;

        public int Total
        {
            get { return Recent + ListRows + LogCopies + Hidden; }
        }

        public string Text()
        {
            List<string> l = new List<string>();
            if (Recent > 0) l.Add(Recent + (Recent == 1 ? " recent device" : " recent devices"));
            if (ListRows > 0) l.Add(ListRows + (ListRows == 1 ? " row" : " rows") + " of the Overview list");
            if (LogCopies > 0) l.Add(LogCopies + (LogCopies == 1 ? " local copy" : " local copies") + " of logs");
            if (Hidden > 0) l.Add(Hidden + " hidden");
            return l.Count == 0 ? "Nothing is kept on this PC for these devices." : string.Join(", ", l.ToArray()) + ".";
        }

        // The line of the plan: "Forgets 4 recent devices, 9 rows of the Overview list."
        public string Forgets()
        {
            string t = Text();
            return Recent + ListRows + LogCopies + Hidden == 0 ? t : "Forgets " + t;
        }
    }

    // What this PC forgets. The window gives the real one; the tests give their own.
    public interface ICleanLocal
    {
        CleanLocalCounts Count(string customer, IList<string> devices);
        // Returns what could not be removed, one line each.
        List<string> Forget(string customer, IList<string> devices);
    }

    // Everything the storage holds for a customer that Clean up can pick from, read once.
    public sealed class CleanInventory
    {
        public CleanTarget Target;
        public List<StoreEntry> Sessions = new List<StoreEntry>(), Logs = new List<StoreEntry>(), History = new List<StoreEntry>();
        public List<StoreEntry> Live = new List<StoreEntry>(), Requests = new List<StoreEntry>();
        // A kind that could not be read, with why.
        public readonly List<string> Problems = new List<string>();

        public static CleanInventory Read(ICleanStore store, CleanTarget t)
        {
            CleanInventory inv = new CleanInventory();
            inv.Target = t;
            store.Check();
            inv.Sessions = Of(store, t.Sessions, AgentData.Prefix);
            inv.Logs = Of(store, t.Sessions, LogBundle.Prefix);
            inv.History = Of(store, t.Sessions, DeploymentRecord.Prefix);
            if (t.Live != null) inv.Live = Of(store, t.Live, LiveViewContract.BlobPrefix);
            if (t.Agent != null) inv.Requests = Of(store, t.Agent, DiagnosticsRequest.Folder);
            return inv;
        }

        static List<StoreEntry> Of(ICleanStore store, string container, string prefix)
        {
            List<StoreEntry> l = store.List(container, prefix);
            return l ?? new List<StoreEntry>();
        }

        // The devices in the sessions, newest first. A session without a computer name is not a device of its own.
        public List<CleanDevice> Devices(DateTime nowUtc)
        {
            Dictionary<string, CleanDevice> by = new Dictionary<string, CleanDevice>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, DateTime> newest = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
            foreach (StoreEntry e in Sessions)
            {
                if (!CleanUp.IsSession(e.Name)) continue;
                string name = CleanUp.ComputerOf(e);
                if (name.Length == 0) continue;
                CleanDevice d;
                if (!by.TryGetValue(name, out d))
                {
                    d = new CleanDevice();
                    d.Name = name;
                    by[name] = d;
                    newest[name] = DateTime.MinValue;
                }
                d.Deployments++;
                if (e.ModifiedUtc >= newest[name])
                {
                    newest[name] = e.ModifiedUtc;
                    d.LastSeenUtc = e.ModifiedUtc;
                    d.State = CleanUp.StateOf(e);
                }
            }
            List<CleanDevice> l = new List<CleanDevice>(by.Values);
            l.Sort(delegate (CleanDevice a, CleanDevice b)
            {
                int c = b.LastSeenUtc.CompareTo(a.LastSeenUtc);
                return c != 0 ? c : string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            });
            return l;
        }
    }

    // How devices are picked: ticked in the list, last seen before a date, or a name with * in it.
    public sealed class CleanPick
    {
        public readonly HashSet<string> Names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public DateTime? Before;
        public string Pattern = "";

        // The devices that match, and the ones a rule matched but are left out because they are still deploying.
        public void Resolve(IList<CleanDevice> all, DateTime nowUtc, List<CleanDevice> picked, List<CleanDevice> refused)
        {
            string pattern = (Pattern ?? "").Trim();
            foreach (CleanDevice d in all)
            {
                bool hand = Names.Contains(d.Name);
                bool rule = (Before.HasValue && d.LastSeenUtc < Before.Value) || (pattern.Length > 0 && CleanUp.Like(d.Name, pattern));
                if (!hand && !rule) continue;
                // A device that uploaded in the last hour is deleted only when it was ticked by hand.
                if (!hand && d.Active(nowUtc)) { if (refused != null) refused.Add(d); continue; }
                picked.Add(d);
            }
        }
    }

    // The plan: what Clean up found for the picked devices, per kind, before anything is deleted.
    public sealed class CleanUpPlan
    {
        public string Customer = "";
        public CleanTarget Target;
        public readonly List<string> Devices = new List<string>();
        public readonly List<CleanStep> Steps = new List<CleanStep>();
        public CleanStep Local;
        public CleanLocalCounts LocalCounts = new CleanLocalCounts();
        // Set when the store refused the link: nothing more is tried until Retry.
        public string Blocked = "";

        public CleanStep Step(string kind)
        {
            foreach (CleanStep s in Steps) if (s.Kind == kind) return s;
            return null;
        }

        public int Chosen
        {
            get
            {
                int n = 0;
                foreach (CleanStep s in Steps) if (s.Selected && s.Found > 0) n++;
                return n;
            }
        }

        public bool AnyFailed
        {
            get
            {
                foreach (CleanStep s in Steps) if (s.State == CleanState.Failed) return true;
                return false;
            }
        }

        public string DeleteButton
        {
            get { return "Delete " + Devices.Count + (Devices.Count == 1 ? " device's data" : " devices' data"); }
        }

        public static CleanUpPlan Build(CleanInventory inv, string customer, IList<CleanDevice> devices, ICleanLocal local, bool includeHistory)
        {
            CleanUpPlan p = new CleanUpPlan();
            p.Customer = customer;
            p.Target = inv.Target;
            HashSet<string> names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (CleanDevice d in devices) if (names.Add(d.Name)) p.Devices.Add(d.Name);
            string sessions = inv.Target.Sessions;

            // Sessions, and from them the IDs that name the logs, the requests and the live summaries.
            CleanStep s = New(CleanKinds.Sessions, "Sessions", "The saved deployment of each device.");
            HashSet<string> ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            HashSet<string> live = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (StoreEntry e in inv.Sessions)
            {
                if (!CleanUp.IsSession(e.Name) || !names.Contains(CleanUp.ComputerOf(e))) continue;
                ids.Add(CleanUp.IdOf(e.Name));
                string did;
                if (e.Meta.TryGetValue(AgentData.LiveIdMeta, out did) && LiveViewContract.Did.IsMatch(did)) live.Add(did.ToLowerInvariant());
                Add(s, sessions, e.Name);
            }
            // The sessions come last, so a device is still listed while its other data is deleted and a retry finds it.
            CleanStep logs = New(CleanKinds.Logs, "Logs", "The log zips and diagnostics bundles of the devices.");
            foreach (StoreEntry e in inv.Logs)
                if (CleanUp.IsLog(e.Name) && CleanUp.OfSession(e.Name, ids)) Add(logs, sessions, e.Name);
            CleanStep lv = New(CleanKinds.Live, "Live view summaries", "The short summaries the agents write for live view.");
            if (inv.Target.Live != null)
                foreach (StoreEntry e in inv.Live)
                {
                    string did = CleanUp.DidOf(e.Name);
                    if (did != null && live.Contains(did)) Add(lv, inv.Target.Live, e.Name);
                }
            CleanStep rq = New(CleanKinds.Requests, "Diagnostics requests", "The requests for diagnostics sent to the devices.");
            if (inv.Target.Agent != null)
            {
                HashSet<string> wanted = new HashSet<string>(StringComparer.Ordinal);
                foreach (string id in ids) wanted.Add(DiagnosticsRequest.NameFor(id));
                foreach (StoreEntry e in inv.Requests)
                    if (wanted.Contains(e.Name)) Add(rq, inv.Target.Agent, e.Name);
            }
            CleanStep hist = New(CleanKinds.History, "History records", "One small record per finished deployment. They feed the reports that reach back 13 months.");
            hist.Selected = includeHistory;
            foreach (StoreEntry e in inv.History)
                if (CleanUp.IsHistory(e.Name) && names.Contains(CleanUp.ComputerOf(e))) Add(hist, sessions, e.Name);

            p.Steps.Add(logs);
            p.Steps.Add(lv);
            p.Steps.Add(rq);
            p.Steps.Add(s);
            p.Steps.Add(hist);
            foreach (CleanStep x in p.Steps) x.Found = x.Remaining.Count;
            if (local != null) p.LocalCounts = local.Count(customer, p.Devices) ?? new CleanLocalCounts();
            p.Local = New(CleanKinds.Local, "Forget on this PC", p.LocalCounts.Text());
            p.Local.Found = p.LocalCounts.Total;
            return p;
        }

        static CleanStep New(string kind, string title, string detail)
        {
            CleanStep s = new CleanStep();
            s.Kind = kind;
            s.Title = title;
            s.Detail = detail;
            return s;
        }

        static void Add(CleanStep s, string container, string name)
        {
            if (!Stores.SafeName(name)) return;
            CleanBlob b = new CleanBlob();
            b.Container = container;
            b.Name = name;
            s.Remaining.Add(b);
        }

        // "9 logs, 2 diagnostics requests and 9 sessions" for the confirm page.
        public string Summary()
        {
            List<string> l = new List<string>();
            foreach (CleanStep s in Steps)
                if (s.Selected && s.Found > 0) l.Add(s.Found + " " + s.Title.ToLowerInvariant());
            if (l.Count == 0) return "Nothing.";
            if (l.Count == 1) return l[0] + ".";
            return string.Join(", ", l.GetRange(0, l.Count - 1).ToArray()) + " and " + l[l.Count - 1] + ".";
        }
    }

    // Deletes what the plan found, step by step. A blob that cannot be deleted does not stop the others, and a
    // refused link stops everything: nothing is deleted with a link Azure does not accept.
    public static class CleanUpRun
    {
        // Runs the steps that are ticked and not done. Safe to call again: Retry is the same call.
        public static void Run(CleanUpPlan plan, ICleanStore store, ICleanLocal local, Action<CleanStep> progress)
        {
            plan.Blocked = "";
            try { store.Check(); }
            catch (CleanStoreException ex) { Block(plan, ex); return; }
            foreach (CleanStep s in plan.Steps)
            {
                if (!s.Selected || s.Finished || s.Found == 0) continue;
                RunStep(plan, s, store, progress);
                if (plan.Blocked.Length > 0) break;
            }
            if (plan.Blocked.Length == 0) RunLocal(plan, local, progress);
        }

        // Retry of one step.
        public static void Retry(CleanUpPlan plan, string kind, ICleanStore store, ICleanLocal local, Action<CleanStep> progress)
        {
            if (kind == CleanKinds.Local) { RunLocal(plan, local, progress); return; }
            CleanStep s = plan.Step(kind);
            if (s == null || s.Finished) return;
            plan.Blocked = "";
            try { store.Check(); }
            catch (CleanStoreException ex) { Block(plan, ex); return; }
            RunStep(plan, s, store, progress);
        }

        static void Block(CleanUpPlan plan, CleanStoreException ex)
        {
            plan.Blocked = CleanText.Refused(plan.Target, ex);
            foreach (CleanStep s in plan.Steps)
            {
                if (!s.Selected || s.Finished || s.Found == 0) continue;
                s.State = CleanState.Failed;
                s.Problems.Clear();
                s.Problems.Add("Not tried. " + plan.Blocked);
            }
        }

        static void RunStep(CleanUpPlan plan, CleanStep s, ICleanStore store, Action<CleanStep> progress)
        {
            s.Problems.Clear();
            List<CleanBlob> left = new List<CleanBlob>();
            Dictionary<string, int> reasons = new Dictionary<string, int>();
            List<string> order = new List<string>();
            for (int i = 0; i < s.Remaining.Count; i++)
            {
                CleanBlob b = s.Remaining[i];
                try
                {
                    store.Delete(b.Container, b.Name);
                    s.Deleted++;
                }
                catch (CleanStoreException ex)
                {
                    if (ex.Refused)
                    {
                        // Refused or expired: the rest of this step and of the later ones is not tried.
                        for (int k = i; k < s.Remaining.Count; k++) left.Add(s.Remaining[k]);
                        Block(plan, ex);
                        s.Problems.Clear();
                        s.Problems.Add(plan.Blocked);
                        s.Remaining.Clear();
                        s.Remaining.AddRange(left);
                        s.State = CleanState.Failed;
                        if (progress != null) progress(s);
                        return;
                    }
                    left.Add(b);
                    string why = ex.Message;
                    int n;
                    if (!reasons.TryGetValue(why, out n)) order.Add(why);
                    reasons[why] = n + 1;
                }
            }
            s.Remaining.Clear();
            s.Remaining.AddRange(left);
            foreach (string why in order) s.Problems.Add(reasons[why] == 1 ? why : why + " (" + reasons[why] + " blobs)");
            s.State = left.Count == 0 ? CleanState.Done : CleanState.Failed;
            if (progress != null) progress(s);
        }

        static void RunLocal(CleanUpPlan plan, ICleanLocal local, Action<CleanStep> progress)
        {
            CleanStep s = plan.Local;
            if (s == null) return;
            s.Problems.Clear();
            if (local == null || s.Found == 0) { s.State = CleanState.Done; if (progress != null) progress(s); return; }
            List<string> left;
            try { left = local.Forget(plan.Customer, plan.Devices); }
            catch (Exception ex) { left = new List<string>(); left.Add(ex.Message); }
            s.Deleted = left.Count == 0 ? s.Found : Math.Max(0, s.Found - left.Count);
            foreach (string x in left) s.Problems.Add(x);
            s.State = left.Count == 0 ? CleanState.Done : CleanState.Failed;
            if (progress != null) progress(s);
        }
    }

    // The texts of Clean up. Short and plain: what happened, then the one next step.
    public static class CleanText
    {
        public static string Refused(CleanTarget t, CleanStoreException ex)
        {
            string where = t != null && !t.Hosted ? "the storage account " + t.Where : "Hosted storage";
            if (ex != null && string.Equals(ex.Code, "AuthenticationFailed", StringComparison.OrdinalIgnoreCase) && ex.Message.IndexOf("expired", StringComparison.OrdinalIgnoreCase) >= 0)
                return "The link for " + where + " has expired. Nothing was deleted. Choose Sign in, then Retry.";
            if (ex != null && ex.Status == 401)
                return "Azure did not accept the sign-in for " + where + ". Nothing more was deleted. Choose Sign in, then Retry.";
            string net = ex != null && string.Equals(ex.Code, "AuthorizationFailure", StringComparison.OrdinalIgnoreCase)
                ? " The storage account may only let some networks in: add this PC under Networking of the account in the Azure portal." : "";
            return "Azure refused the link for " + where + ". Nothing more was deleted. Sign in with an account that has Storage Account Contributor on it, then choose Retry." + net;
        }

        public static string Plural(int n, string one, string many)
        {
            return n.ToString(CultureInfo.InvariantCulture) + " " + (n == 1 ? one : many);
        }
    }

    // The rules for what is TrackVice's: only blobs with the names and types TrackVice writes are ever listed for a delete.
    public static class CleanUp
    {
        // A device that uploaded in this time is still deploying.
        public static readonly TimeSpan ActiveFor = TimeSpan.FromHours(1);
        public const string ConfirmHint = "Type the customer name exactly as shown.";

        // "CONTOSO-*", "*-62132", "*LT0*". Case is ignored. * is any text, ? any one character. Without a * the name must
        // be the same. An empty pattern matches nothing.
        public static bool Like(string name, string pattern)
        {
            string p = (pattern ?? "").Trim();
            if (p.Length == 0 || string.IsNullOrEmpty(name)) return false;
            return Match(name.ToLowerInvariant(), 0, p.ToLowerInvariant(), 0);
        }

        static bool Match(string s, int i, string p, int j)
        {
            int star = -1, mark = 0;
            while (i < s.Length)
            {
                if (j < p.Length && (p[j] == '?' || p[j] == s[i])) { i++; j++; }
                else if (j < p.Length && p[j] == '*') { star = j++; mark = i; }
                else if (star >= 0) { j = star + 1; i = ++mark; }
                else return false;
            }
            while (j < p.Length && p[j] == '*') j++;
            return j == p.Length;
        }

        public static string ComputerOf(StoreEntry e)
        {
            string c;
            if (e == null) return "";
            if (e.Meta.TryGetValue("computer", out c) && c != null && c.Trim().Length > 0) return c.Trim();
            // A session or record that lost its metadata is named from its blob name, as Overview does.
            string n = e.Name ?? "";
            int slash = n.LastIndexOf('/');
            if (slash >= 0) n = n.Substring(slash + 1);
            foreach (string ext in new string[] { ".json.gz", ".json" })
                if (n.EndsWith(ext, StringComparison.Ordinal)) { n = n.Substring(0, n.Length - ext.Length); break; }
            return AgentData.ListText(n) ?? "";
        }

        public static string StateOf(StoreEntry e)
        {
            int items = Num(e, "items"), done = Num(e, "done"), failed = Num(e, "failed"), active = Num(e, "active");
            if (items == 0) return "Not started";
            if (active > 0) return "Deploying";
            if (failed > 0) return failed + " failed";
            return done >= items ? "Done" : "Waiting";
        }

        static int Num(StoreEntry e, string key)
        {
            string v;
            int n;
            return e.Meta.TryGetValue(key, out v) && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out n) ? n : 0;
        }

        public static bool IsSession(string name)
        {
            return name != null && Stores.SafeName(name) && name.StartsWith(AgentData.Prefix, StringComparison.Ordinal) && name.EndsWith(".json.gz", StringComparison.Ordinal)
                && name.IndexOf('/', AgentData.Prefix.Length) < 0;
        }

        public static bool IsLog(string name)
        {
            return name != null && Stores.SafeName(name) && name.StartsWith(LogBundle.Prefix, StringComparison.Ordinal) && name.EndsWith(".zip", StringComparison.Ordinal)
                && name.IndexOf('/', LogBundle.Prefix.Length) < 0;
        }

        public static bool IsHistory(string name)
        {
            return name != null && Stores.SafeName(name) && name.StartsWith(DeploymentRecord.Prefix, StringComparison.Ordinal) && name.EndsWith(".json", StringComparison.Ordinal)
                && name.IndexOf('/', DeploymentRecord.Prefix.Length) < 0;
        }

        // The session ID of "sessions/<id>.json.gz".
        public static string IdOf(string sessionBlob)
        {
            string n = sessionBlob.Substring(AgentData.Prefix.Length);
            return n.Substring(0, n.Length - ".json.gz".Length);
        }

        // Whether "logs/<id>.zip" or "logs/<id>-diagnostics-<request>.zip" belongs to one of the sessions. The whole ID
        // must be the same: the logs of CONTOSO-10 are never taken for those of CONTOSO-1.
        public static bool OfSession(string logBlob, HashSet<string> ids)
        {
            string n = logBlob.Substring(LogBundle.Prefix.Length);
            n = n.Substring(0, n.Length - ".zip".Length);
            if (ids.Contains(n)) return true;
            int k = n.IndexOf("-diagnostics-", StringComparison.Ordinal);
            while (k > 0)
            {
                if (ids.Contains(n.Substring(0, k))) return true;
                k = n.IndexOf("-diagnostics-", k + 1, StringComparison.Ordinal);
            }
            return false;
        }

        // The ID of "d/<did>.json", or null for any other name.
        public static string DidOf(string liveBlob)
        {
            if (liveBlob == null || !LiveViewContract.BlobName.IsMatch(liveBlob)) return null;
            return liveBlob.Substring(LiveViewContract.BlobPrefix.Length, 32);
        }

        // True when what was typed is the customer name, as written: same letters, same case, no spaces around it.
        public static bool Confirms(string typed, string customer)
        {
            return !string.IsNullOrEmpty(customer) && typed != null && string.Equals(typed.Trim(), customer, StringComparison.Ordinal);
        }
    }

    // Deletes with a link signed with the account key, valid for two hours, and nothing else: List and Delete on the
    // containers of TrackVice. It never uses a link that was saved.
    public sealed class AzureCleanStore : ICleanStore
    {
        public static readonly TimeSpan Valid = TimeSpan.FromHours(2);
        readonly IWeb web;
        readonly OwnStorage storage;
        readonly Func<DateTime> now;
        readonly DateTime until;
        readonly Dictionary<string, string> links = new Dictionary<string, string>();

        // The container Check reads: the customer's own trackvice, or its container in Hosted storage.
        readonly string checks;

        public AzureCleanStore(IWeb web, OwnStorage withKey, Func<DateTime> now) : this(web, withKey, now, null) { }

        public AzureCleanStore(IWeb web, OwnStorage withKey, Func<DateTime> now, string sessions)
        {
            checks = string.IsNullOrEmpty(sessions) ? Arm.Sessions : sessions;
            this.web = web;
            storage = withKey;
            this.now = now ?? delegate { return DateTime.UtcNow; };
            until = this.now().Add(Valid);
        }

        string Link(string container)
        {
            string l;
            if (!links.TryGetValue(container, out l))
            {
                if (!OffboardStorage.OursCustomer(container) && !OffboardStorage.OursHosted(container))
                    throw new CleanStoreException("TrackVice does not delete in the container " + container + ".", 403, "");
                DateTime n = now();
                if (n > until) throw new CleanStoreException("The link has expired.", 403, "AuthenticationFailed");
                l = SasLinks.Container(storage.BlobEndpoint, storage.Account, container, "dl", n.AddMinutes(-5), until, storage.Key);
                links[container] = l;
            }
            return l;
        }

        static string Base(string link)
        {
            return link.Substring(0, link.IndexOf('?')).TrimEnd('/');
        }

        static string Sas(string link)
        {
            return link.Substring(link.IndexOf('?') + 1);
        }

        static CleanStoreException Fail(WebReply r, string doing)
        {
            string code = r.Header("x-ms-error-code") ?? "";
            string text = r.Status == 403 || r.Status == 401
                ? "Azure refused the link" + (code.Length > 0 ? " (" + code + ")" : "") + "."
                : "Azure could not " + doing + " (HTTP " + r.Status + (code.Length > 0 ? ", " + code : "") + ").";
            return new CleanStoreException(text, r.Status, code);
        }

        public void Check()
        {
            string link = Link(checks);
            WebCall c = new WebCall();
            c.Url = Base(link) + "?restype=container&comp=list&maxresults=1&" + Sas(link);
            c.Headers["x-ms-version"] = SasLinks.Version;
            WebReply r = web.Send(c);
            // The container may not be there yet: that is not a refusal.
            if (r.Status != 200 && r.Status != 404) throw Fail(r, "read the container " + checks);
        }

        public List<StoreEntry> List(string container, string prefix)
        {
            string link = Link(container);
            List<StoreEntry> all = new List<StoreEntry>();
            string marker = null;
            for (int page = 0; page < 200; page++)
            {
                WebCall c = new WebCall();
                c.Url = Base(link) + "?restype=container&comp=list&include=metadata&prefix=" + Uri.EscapeDataString(prefix) + (marker != null ? "&marker=" + Uri.EscapeDataString(marker) : "") + "&" + Sas(link);
                c.Headers["x-ms-version"] = SasLinks.Version;
                WebReply r = web.Send(c);
                if (r.Status == 404) return all;
                if (r.Status != 200) throw Fail(r, "list " + prefix + " in " + container);
                try { all.AddRange(AzureStore.ParseList(r.Text ?? "", out marker)); }
                catch (System.Xml.XmlException) { throw new CleanStoreException("The storage answered the listing with something that is not a listing.", r.Status, ""); }
                if (string.IsNullOrEmpty(marker)) break;
            }
            return all;
        }

        public bool Delete(string container, string name)
        {
            if (!Stores.SafeName(name)) throw new CleanStoreException(name + " is not a name TrackVice deletes.", 400, "");
            string link = Link(container);
            StringBuilder u = new StringBuilder(Base(link));
            foreach (string part in name.Split('/')) u.Append('/').Append(Uri.EscapeDataString(part));
            WebCall d = new WebCall();
            d.Method = "DELETE";
            d.Url = u.Append('?').Append(Sas(link)).ToString();
            d.Headers["x-ms-version"] = SasLinks.Version;
            WebReply r = web.Send(d);
            if (r.Status == 202 || r.Status == 200) return true;
            if (r.Status == 404) return false;
            throw Fail(r, "delete " + name);
        }
    }
}
