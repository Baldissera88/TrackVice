namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.IO;
    using System.IO.Compression;
    using System.Text;

    // What the customer chose to share, from agent/live.json, and what the agent adds.
    public sealed class LiveViewOptions
    {
        public byte[] Salt;
        public string User = "hide", Device = "show";
        public bool Details;
        public string Org, SharedBy;
        public int LiveEverySec = LiveViewContract.DefaultInterval, UploadEverySec = 3;
        public string AgentVersion = "";
        // True while the agent sees nothing to do (UploadCadence idle).
        public bool Idle;
        // Times of the last session uploads, newest last.
        public List<DateTime> Uploads;
        // The customer's deployment history from live.json, as TrackVice uses it for this kind of deployment.
        public List<LiveViewHistory.Entry> History;

        public static LiveViewOptions From(LiveViewSettings s)
        {
            LiveViewOptions o = new LiveViewOptions();
            o.Salt = LiveViewId.Salt(s.Salt);
            o.User = s.User;
            o.Device = s.Device;
            o.Details = s.Details == "on";
            o.Org = s.Org;
            o.SharedBy = s.SharedBy;
            o.LiveEverySec = s.Interval;
            o.History = LiveViewHistory.Parse(s.History);
            return o;
        }
    }

    // One summary, ready to upload.
    public sealed class LiveViewDoc
    {
        public byte[] Json, Gzip;
        public Dictionary<string, string> Meta;
        public bool Truncated;
        public string State;
    }

    // The live summary of a session (trackvice.live/1): what the live view page shows, and nothing else. Pure: the same
    // session, options and time give the same bytes.
    public static class LiveViewSummary
    {
        sealed class Ctx
        {
            public Session S;
            public LiveViewOptions O;
            public DateTime Now;
            public List<string> Redact = new List<string>();
            // Texts of the session that stay on the device: event lines, evidence, command lines, item details and notes.
            // A finding that quotes one of them has it taken out.
            public List<string> Quoted;
            // Runs of four words from those texts, for the longer finding details, which quote them in part.
            public HashSet<string> Shingles;
            public string Device;
            public Dictionary<Item, string> Ids = new Dictionary<Item, string>();
        }

        public static string Iso(DateTime t)
        {
            DateTime u = t.Kind == DateTimeKind.Local ? t.ToUniversalTime() : t;
            if (u.Year < 2000) u = new DateTime(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            if (u.Year > 2100) u = new DateTime(2100, 12, 31, 23, 59, 59, DateTimeKind.Utc);
            return u.ToString("yyyy'-'MM'-'dd'T'HH':'mm':'ss'Z'", CultureInfo.InvariantCulture);
        }

        static string Iso(DateTime? t)
        {
            return t.HasValue ? Iso(t.Value) : null;
        }

        static int Clamp(long v, int min, int max)
        {
            return (int)Math.Max(min, Math.Min(max, v));
        }

        // ---- the parts ----

        public static string KindOf(Session s)
        {
            string k = s.Kind ?? "";
            if (k.Contains("Task sequence")) return "ts";
            if (k.Contains("Autopilot")) return "autopilot";
            if (k.Contains("SCCM")) return "sccm";
            if (k.Contains("Intune")) return "intune";
            return "none";
        }

        public static string ItemState(State s)
        {
            switch (s)
            {
                case State.Pending: return "waiting";
                case State.Downloading: return "downloading";
                case State.Installing: return "installing";
                case State.Detecting: return "detecting";
                case State.WaitingReboot: return "restart";
                case State.Succeeded: return "done";
                case State.Failed: return "failed";
                case State.Skipped: return "skipped";
                case State.NotApplicable: return "na";
                default: return "unknown";
            }
        }

        static string PhaseState(Phase p)
        {
            bool skipped = true;
            foreach (Item i in p.Items) if (i.State != State.Skipped && i.State != State.NotApplicable) skipped = false;
            if (skipped && p.Items.Count > 0) return "skipped";
            State st = p.State;
            if (st == State.Failed) return "failed";
            if (States.IsActive(st)) return "running";
            if (st == State.Succeeded || st == State.WaitingReboot) return "done";
            // Some done and the rest still to come, as in a task sequence that restarts between steps: under way.
            foreach (Item i in p.Items) if (i.State == State.Succeeded) return "running";
            return "waiting";
        }

        public static string PhaseKey(string key)
        {
            StringBuilder b = new StringBuilder();
            foreach (char c in (key ?? "").ToLowerInvariant())
            {
                if (b.Length >= 40) break;
                if ((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == ':' || c == '.' || c == '_' || c == '-') b.Append(c);
                else if (b.Length > 0 && b[b.Length - 1] != '-') b.Append('-');
            }
            string s = b.ToString().Trim('-');
            return s.Length > 0 ? s : "other";
        }

        public static string KindName(string kind)
        {
            return LiveViewContract.In(LiveViewContract.ItemKinds, kind) ? kind : "Other";
        }

        public static string Code(long? code)
        {
            if (!code.HasValue) return null;
            long c = code.Value;
            if (c < 0 || c > 0x7FFFFFFFL) return "0x" + ((uint)(c & 0xFFFFFFFFL)).ToString("X8", CultureInfo.InvariantCulture);
            return c.ToString(CultureInfo.InvariantCulture);
        }

        // "User · Required" from the known values only, never free text.
        static string Meta(Item i)
        {
            string who = i.Get(AppGroups.TargetKey) ?? i.Get("Context");
            if (who != AppGroups.User && who != AppGroups.Device) who = null;
            string why = AppGroups.AssignmentOf(i.Get(AppGroups.AssignmentKey));
            if (why != AppGroups.Required && why != AppGroups.Available) why = null;
            if (who == null && why == null) return null;
            if (who == null) return why;
            if (why == null) return who;
            return who + " · " + why;
        }

        static string Text(Ctx c, string s, int cap)
        {
            string t = LiveViewText.Clean(s, cap, c.Redact, false);
            return string.IsNullOrEmpty(t) ? null : t;
        }

        static string Free(Ctx c, string s, int cap)
        {
            if (s == null) return null;
            if (c.Quoted == null) c.Quoted = Quoted(c.S);
            string raw = s.Length > 16384 ? s.Substring(0, 16384) : s;
            foreach (string q in c.Quoted) if (raw.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) raw = Remove(raw, q);
            string t = LiveViewText.Clean(raw, cap, c.Redact, true);
            return string.IsNullOrEmpty(t) ? null : t;
        }

        // The finding details with every run of words that also stands in a text of the session taken out: details may
        // quote an event or a log line in part.
        static string Details(Ctx c, string s, int cap)
        {
            if (s == null) return null;
            if (c.Shingles == null)
            {
                if (c.Quoted == null) c.Quoted = Quoted(c.S);
                c.Shingles = new HashSet<string>(StringComparer.Ordinal);
                foreach (string q in c.Quoted)
                {
                    List<string> w = Words(q);
                    for (int i = 0; i + 4 <= w.Count && c.Shingles.Count < 200000; i++) c.Shingles.Add(w[i] + " " + w[i + 1] + " " + w[i + 2] + " " + w[i + 3]);
                }
            }
            string raw = s.Length > 4096 ? s.Substring(0, 4096) : s;
            string[] tokens = raw.Split(' ');
            List<string> norm = new List<string>();
            foreach (string t in tokens) norm.Add(Norm(t));
            bool[] drop = new bool[tokens.Length];
            for (int i = 0; i + 4 <= tokens.Length; i++)
                if (c.Shingles.Contains(norm[i] + " " + norm[i + 1] + " " + norm[i + 2] + " " + norm[i + 3]))
                    for (int k = i; k < i + 4; k++) drop[k] = true;
            StringBuilder b = new StringBuilder();
            for (int i = 0; i < tokens.Length; i++)
            {
                if (drop[i]) { if (i == 0 || !drop[i - 1]) b.Append(LiveViewText.Cut).Append(' '); continue; }
                b.Append(tokens[i]).Append(' ');
            }
            return Free(c, b.ToString(), cap);
        }

        static string Norm(string w)
        {
            return w.Trim('.', ',', ';', ':', '!', '?', '"', '\'', '(', ')', '[', ']').ToLowerInvariant();
        }

        static List<string> Words(string s)
        {
            List<string> l = new List<string>();
            foreach (string t in s.Split(new char[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)) l.Add(Norm(t));
            return l;
        }

        static string Remove(string s, string what)
        {
            StringBuilder b = new StringBuilder(s.Length);
            int from = 0;
            while (true)
            {
                int i = s.IndexOf(what, from, StringComparison.OrdinalIgnoreCase);
                if (i < 0) break;
                b.Append(s, from, i - from).Append(LiveViewText.Cut);
                from = i + what.Length;
            }
            return b.Append(s, from, s.Length - from).ToString();
        }

        // The texts a finding may quote, and their sentences, longest first; at most a few thousand.
        static List<string> Quoted(Session s)
        {
            HashSet<string> set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Action<string> add = delegate (string t)
            {
                if (string.IsNullOrEmpty(t) || set.Count >= 4000) return;
                string x = t.Trim();
                if (x.Length >= 12) set.Add(x.Length > 2000 ? x.Substring(0, 2000) : x);
                foreach (string part in x.Split(new string[] { ". ", ": ", "\n", "\r", " - " }, StringSplitOptions.RemoveEmptyEntries))
                    if (part.Trim().Length >= 16 && set.Count < 4000) set.Add(part.Trim());
            };
            for (int i = s.Events.Count - 1; i >= 0 && set.Count < 4000; i--)
            {
                add(s.Events[i].Text);
                if (s.Events[i].Evidence != null) add(s.Events[i].Evidence.Text);
            }
            foreach (Item i in s.Items)
            {
                foreach (Attempt a in i.Attempts) add(a.Command);
                foreach (Pair p in i.Info) add(p.Value);
            }
            foreach (string n in s.Notes) add(n);
            foreach (Pair p in s.Info) add(p.Value);
            List<string> l = new List<string>(set);
            l.Sort(delegate (string a, string b) { return b.Length.CompareTo(a.Length); });
            return l;
        }

        // Values of the session that are never shared, even inside another text.
        static void Collect(Ctx c)
        {
            Session s = c.S;
            foreach (string k in new string[] { DeviceFacts.User, DeviceFacts.SiteUser, DeviceFacts.Serial, DeviceFacts.Network, DeviceFacts.EntraId, DeviceFacts.IntuneId, "Tenant", "Tenant ID", "Tenant name" })
                Add(c, s.GetInfo(k));
            Add(c, s.User);
            // The account without its domain (CONTOSO\\anna.hansen), and the sign-in name without its domain.
            if (s.User != null && s.User.IndexOf('\\') >= 0) Add(c, s.User.Substring(s.User.LastIndexOf('\\') + 1));
            string upn = Who.Upn(s);
            if (upn != null) { Add(c, upn); int at = upn.IndexOf('@'); if (at > 1) Add(c, upn.Substring(0, at)); }
            if (c.O.User == "hide") Add(c, Who.Name(s));
            if (c.O.Device == "hash")
            {
                Add(c, s.Computer);
                string earlier = s.GetInfo("Earlier names");
                if (earlier != null) foreach (string n in earlier.Split(',')) Add(c, n.Trim());
            }
            // The longest first, so a value inside another is not left half.
            c.Redact.Sort(delegate (string a, string b) { return b.Length.CompareTo(a.Length); });
        }

        static void Add(Ctx c, string v)
        {
            if (!string.IsNullOrEmpty(v) && v.Trim().Length >= 2 && !c.Redact.Contains(v.Trim())) c.Redact.Add(v.Trim());
        }

        static string UserOf(Ctx c)
        {
            if (c.O.User != "first" && c.O.User != "full") return null;
            string n = Who.Name(c.S);
            if (string.IsNullOrEmpty(n) || n.IndexOf('@') >= 0 || n.IndexOf('\\') >= 0) return null;
            if (c.O.User == "first") n = n.Trim().Split(' ')[0];
            string t = LiveViewText.Clean(n, LiveViewContract.CapUser, null, false);
            return string.IsNullOrEmpty(t) || t.IndexOf('@') >= 0 ? null : t;
        }

        static string DeviceOf(Ctx c)
        {
            string name = c.S.Computer ?? "";
            if (c.O.Device == "hash") return LiveViewId.HashedName(c.O.Salt, name);
            string t = LiveViewText.Clean(name, LiveViewContract.CapDevice, null, false);
            return string.IsNullOrEmpty(t) ? "Device" : t;
        }

        // waiting, running, restarting, idle, done or failed.
        public static string StateOf(Session s, bool idle)
        {
            if (s.Items.Count == 0) return "waiting";
            if (OffTime.OffSince(s).HasValue) return "restarting";
            bool failed = TsOutcome.HasFailure(s);
            // Between two steps of a task sequence it still runs: no step has said that it was the last.
            if (s.CountActive > 0 || TsOutcome.Between(s)) return "running";
            if (!TimeLeft.StillRuns(s)) return failed ? "failed" : (idle && (KindOf(s) == "intune" || KindOf(s) == "sccm" || KindOf(s) == "none") ? "idle" : "done");
            if (idle) return "idle";
            return "waiting";
        }

        static DateTime LastNews(Session s, DateTime now)
        {
            DateTime m = DateTime.MinValue;
            foreach (Item i in s.Items) { if (i.LastUtc > m) m = i.LastUtc; if (i.StateUtc > m) m = i.StateUtc; }
            foreach (Finding f in s.Findings) if (f.TimeUtc > m) m = f.TimeUtc;
            if (m == DateTime.MinValue) m = s.SinceUtc > DateTime.MinValue ? s.SinceUtc : now;
            return m > now ? now : m;
        }

        // ---- build ----

        public static LiveViewDoc Build(Session s, LiveViewOptions o, string did, string sid, int seq, DateTime nowUtc)
        {
            Ctx c = new Ctx();
            c.S = s;
            c.O = o ?? new LiveViewOptions();
            c.Now = nowUtc;
            Collect(c);
            c.Device = DeviceOf(c);
            foreach (Item i in s.Items) c.Ids[i] = LiveViewId.ItemId(i.Key);

            string state = StateOf(s, c.O.Idle);
            int maxItems = LiveViewContract.MaxItems, maxFindings = LiveViewContract.MaxFindings;
            bool activity = true;
            for (int round = 0; ; round++)
            {
                bool truncated;
                Dictionary<string, string> meta;
                string json = Write(c, did, sid, seq, state, maxItems, maxFindings, activity, out truncated, out meta);
                byte[] bytes = new UTF8Encoding(false).GetBytes(json);
                if (bytes.Length <= LiveViewContract.MaxJson || round >= 3)
                {
                    LiveViewDoc d = new LiveViewDoc();
                    d.Json = bytes;
                    d.Gzip = Gzip(bytes);
                    d.Meta = meta;
                    d.Truncated = truncated;
                    d.State = state;
                    return d;
                }
                // Over the cap: the activity chart first, then items, then findings.
                if (round == 0) activity = false;
                else if (round == 1) maxItems = LiveViewContract.CutItems;
                else maxFindings = LiveViewContract.CutFindings;
            }
        }

        public static byte[] Gzip(byte[] data)
        {
            using (MemoryStream ms = new MemoryStream())
            {
                using (GZipStream gz = new GZipStream(ms, CompressionMode.Compress, true)) gz.Write(data, 0, data.Length);
                return ms.ToArray();
            }
        }

        // The items listed: all of them when they fit; else the current phase in full (running and failed first, at most
        // 200), from the other phases the failed, the running and the last 5 done; the rest counted in folded.
        public static List<Item> Select(Session s, int max, out bool truncated)
        {
            truncated = false;
            List<Item> all = new List<Item>(s.Items);
            all.Sort(delegate (Item a, Item b) { int x = a.Order.CompareTo(b.Order); return x != 0 ? x : a.FirstUtc.CompareTo(b.FirstUtc); });
            if (all.Count <= max) return all;
            truncated = true;
            string cur = CurrentPhase(s);
            List<Item> keep = new List<Item>();
            List<Item> inCur = all.FindAll(delegate (Item i) { return i.PhaseKey == cur; });
            inCur.Sort(delegate (Item a, Item b) { return Rank(a).CompareTo(Rank(b)); });
            for (int i = 0; i < inCur.Count && i < LiveViewContract.CurrentPhaseItems; i++) keep.Add(inCur[i]);
            Dictionary<string, List<Item>> done = new Dictionary<string, List<Item>>();
            foreach (Item i in all)
            {
                if (i.PhaseKey == cur) continue;
                if (i.State == State.Failed || States.IsActive(i.State)) { keep.Add(i); continue; }
                if (States.IsComplete(i.State))
                {
                    List<Item> l;
                    string k = i.PhaseKey ?? "";
                    if (!done.TryGetValue(k, out l)) done[k] = l = new List<Item>();
                    l.Add(i);
                }
            }
            foreach (List<Item> l in done.Values)
            {
                l.Sort(delegate (Item a, Item b) { return (b.EndUtc ?? b.LastUtc).CompareTo(a.EndUtc ?? a.LastUtc); });
                for (int i = 0; i < l.Count && i < LiveViewContract.KeepDoneOther; i++) keep.Add(l[i]);
            }
            // Still too many: the oldest done go first.
            if (keep.Count > max)
            {
                List<Item> doneKept = keep.FindAll(delegate (Item i) { return States.IsComplete(i.State) && !States.IsActive(i.State); });
                doneKept.Sort(delegate (Item a, Item b) { return (a.EndUtc ?? a.LastUtc).CompareTo(b.EndUtc ?? b.LastUtc); });
                foreach (Item d in doneKept) { if (keep.Count <= max) break; keep.Remove(d); }
                if (keep.Count > max) keep.RemoveRange(max, keep.Count - max);
            }
            HashSet<Item> set = new HashSet<Item>(keep);
            return all.FindAll(delegate (Item i) { return set.Contains(i); });
        }

        static int Rank(Item i)
        {
            if (States.IsActive(i.State)) return 0;
            if (i.State == State.Failed) return 1;
            if (i.State == State.Pending || i.State == State.Unknown) return 2;
            return 3;
        }

        static string CurrentPhase(Session s)
        {
            Item cur = Current(s);
            if (cur != null) return cur.PhaseKey;
            foreach (Phase p in s.OrderedPhases) if (!States.IsComplete(p.State) && p.State != State.Failed) return p.Key;
            return null;
        }

        static Item Current(Session s)
        {
            Item cur = null;
            foreach (Item i in s.Items)
                if (States.IsActive(i.State) && i.Key != SccmFeed.RunKey && (cur == null || i.LastUtc > cur.LastUtc)) cur = i;
            return cur;
        }

        static string Write(Ctx c, string did, string sid, int seq, string state, int maxItems, int maxFindings, bool withActivity, out bool truncated, out Dictionary<string, string> meta)
        {
            Session s = c.S;
            LiveViewOptions o = c.O;
            DateTime now = c.Now;
            LiveJson j = new LiveJson();
            j.Open();
            j.Prop("schema", LiveViewContract.Schema);
            j.Prop("did", did);
            j.Prop("sid", sid);
            j.Prop("seq", (long)Math.Max(1, seq));
            j.Prop("written", Iso(now));
            j.Key("agent").Open()
                .Prop("version", LiveViewText.Clean(o.AgentVersion ?? "", LiveViewContract.CapVersion))
                .Prop("uploadEverySec", (long)Clamp(o.UploadEverySec, 3, 600))
                .Prop("liveEverySec", (long)Clamp(o.LiveEverySec, 10, 120))
                .Close();
            string org = Text(c, o.Org, LiveViewContract.CapOrg), by = Text(c, o.SharedBy, LiveViewContract.CapSharedBy);
            j.Prop("org", org);
            j.Prop("sharedBy", by);
            j.Key("privacy").Open().Prop("user", LiveViewContract.In(LiveViewContract.UserModes, o.User) ? o.User : "hide")
                .Prop("device", o.Device == "hash" ? "hash" : "show").Prop("details", o.Details).Close();
            j.Prop("device", c.Device);
            string user = UserOf(c);
            j.Prop("user", user);
            string kind = KindOf(s);
            j.Prop("kind", kind);
            string profile = Text(c, s.GetInfo("Task sequence") ?? s.GetInfo("Autopilot profile"), LiveViewContract.CapProfile);
            j.Prop("profile", profile);
            j.Prop("os", Text(c, s.OsVersion, LiveViewContract.CapOs));
            j.Prop("state", state);
            DateTime? started = EnrollmentAnchor.Of(s) ?? s.FirstUtc;
            if (started.HasValue && started.Value > now) started = now;
            DateTime? ended = null;
            if (state == "done" || state == "failed")
            {
                ended = WallModel.Ended(s);
                if (!ended.HasValue)
                    foreach (Item i in s.Items) if (i.State == State.Failed) { DateTime t = i.EndUtc ?? i.LastUtc; if (!ended.HasValue || t > ended.Value) ended = t; }
                if (ended.HasValue && ended.Value > now) ended = now;
            }
            j.Prop("started", Iso(started));
            j.Prop("ended", Iso(ended));
            DateTime news = LastNews(s, now);
            j.Prop("lastNews", Iso(news));

            int total = s.Items.Count, done = 0, running = 0, waiting = 0, failed = 0, skipped = 0;
            foreach (Item i in s.Items)
            {
                State st = i.State;
                if (st == State.Succeeded) done++;
                else if (States.IsActive(st)) running++;
                else if (st == State.Failed) failed++;
                else if (st == State.Skipped || st == State.NotApplicable) skipped++;
                else waiting++;
            }
            // The percent and the time left as TrackVice shows them for this session: the same functions with the same
            // deployment history (from live.json).
            ExpectedTimes exp = LiveViewHistory.Expected(o.History, s);
            int pct = 0;
            try { pct = Clamp((long)OverallProgress.Percent(s, now, exp), 0, 100); }
            catch (Exception) { pct = 0; }
            if (state == "done") pct = 100;
            // 3.1.6: a task sequence of which only the steps that started are known has no total, so its percent says
            // nothing. The page of 3.1.6 then shows what is done and no percent. The percent stays in the summary, as an
            // older page must find one.
            bool noTotal = false;
            try { noTotal = state != "done" && !DevicePercent.Known(s, exp); }
            catch (Exception) { noTotal = false; }
            int max = LiveViewContract.MaxCount;
            j.Key("progress").Open().Prop("pct", (long)pct).Prop("total", (long)Clamp(total, 0, max)).Prop("done", (long)Clamp(done, 0, max))
                .Prop("running", (long)Clamp(running, 0, max)).Prop("waiting", (long)Clamp(waiting, 0, max)).Prop("failed", (long)Clamp(failed, 0, max)).Prop("skipped", (long)Clamp(skipped, 0, max));
            if (noTotal) j.Prop("noTotal", true);
            j.Close();

            DeploymentEstimate est = null;
            if (state == "running" || state == "waiting" || state == "restarting")
            {
                try { est = DeploymentEstimate.Make(s, now, AutopilotFlow.BoxedTime(s, now), exp); }
                catch (Exception) { est = null; }
            }
            long? leftSec = null;
            j.Key("eta");
            if (est == null) j.Null();
            else
            {
                int sec = LiveViewContract.MaxSeconds;
                leftSec = Clamp((long)est.Left.TotalSeconds, 0, sec);
                j.Open().Prop("leftSec", leftSec.Value)
                    .Prop("lowSec", (long)Clamp((long)(est.HasRange ? est.Low : est.Left).TotalSeconds, 0, sec))
                    .Prop("highSec", (long)Clamp((long)(est.HasRange ? est.High : est.Left).TotalSeconds, 0, sec))
                    .Prop("finish", Iso(est.FinishUtc))
                    .Prop("rough", est.Rough)
                    .Prop("usualSec", est.Usual > TimeSpan.Zero ? (long?)Clamp((long)est.Usual.TotalSeconds, 0, sec) : null)
                    .Prop("runs", (long)Clamp(est.Runs, 0, max))
                    .Prop("verdict", Verdict(est, started))
                    .Close();
            }
            int restarts = 0;
            foreach (Item i in s.Items) if ((i.Kind == Kinds.Restart || i.PhaseKey == Phases.Restarts) && i.State != State.Skipped && (i.StartUtc.HasValue || States.IsFinal(i.State))) restarts++;
            j.Key("restart");
            if (state != "restarting") j.Null();
            else
            {
                DateTime off = OffTime.OffSince(s) ?? now;
                j.Open().Prop("n", (long)Clamp(restarts + 1, 1, LiveViewContract.MaxRestarts)).Prop("of", (long?)null)
                    .Prop("started", Iso(off > now ? now : off))
                    .Prop("typicalSec", (long)Clamp((long)OverallProgress.DefaultFor(new Item { Kind = Kinds.Restart }), 10, 3600)).Close();
            }
            j.Prop("restarts", (long)Clamp(restarts, 0, LiveViewContract.MaxRestarts));
            j.Prop("refreshHintSec", (long)(state == "restarting" ? 15 : state == "idle" ? 300 : state == "done" || state == "failed" ? 60 : 30));

            // phases
            List<Phase> phases = new List<Phase>(s.OrderedPhases);
            string curPhase = null, curPhaseName = null;
            j.Key("phases").OpenList();
            List<string> segments = new List<string>();
            for (int n = 0; n < phases.Count && n < LiveViewContract.MaxPhases; n++)
            {
                Phase p = phases[n];
                string ps = PhaseState(p);
                int pd = 0;
                DateTime? ps0 = null, ps1 = null;
                bool allDone = true;
                foreach (Item i in p.Items)
                {
                    if (i.State == State.Succeeded) pd++;
                    if (!States.IsFinal(i.State) && i.State != State.WaitingReboot) allDone = false;
                    DateTime? t0 = i.StartUtc ?? (States.IsFinal(i.State) ? (DateTime?)i.FirstUtc : null);
                    if (t0.HasValue && (!ps0.HasValue || t0 < ps0)) ps0 = t0;
                    DateTime t1 = i.EndUtc ?? i.LastUtc;
                    if (!ps1.HasValue || t1 > ps1) ps1 = t1;
                }
                if (ps0.HasValue && ps0.Value > now) ps0 = now;
                if (ps1.HasValue && ps1.Value > now) ps1 = now;
                string name = Text(c, p.Name ?? Phases.Name(p.Key), LiveViewContract.CapPhaseName) ?? PhaseKey(p.Key);
                j.Open().Prop("key", PhaseKey(p.Key)).Prop("name", name)
                    .Prop("simple", LiveViewText.Clean(LiveViewWords.Phase(p.Key), LiveViewContract.CapSimple))
                    .Prop("state", ps).Prop("done", (long)Clamp(pd, 0, max)).Prop("total", (long)Clamp(p.Items.Count, 0, max))
                    .Prop("started", Iso(ps0)).Prop("ended", allDone ? Iso(ps1) : null).Close();
                if (segments.Count < LiveViewContract.MetaSegments)
                    segments.Add((ps == "done" ? "d" : ps == "running" ? "r" : ps == "failed" ? "f" : ps == "skipped" ? "s" : "w") + Clamp(p.Items.Count, 0, max).ToString(CultureInfo.InvariantCulture));
                if (curPhase == null && (ps == "running" || ps == "failed" || ps == "waiting")) { curPhase = p.Key; curPhaseName = name; }
            }
            j.CloseList();

            Item cur = Current(s);
            j.Key("current");
            if (cur == null) j.Null();
            else
            {
                j.Open().Prop("id", c.Ids[cur]).Prop("name", Text(c, cur.DisplayName, LiveViewContract.CapName) ?? "Item")
                    .Prop("state", ItemState(cur.State)).Prop("pct", cur.Percent.HasValue ? (long?)Clamp(cur.Percent.Value, 0, 100) : null)
                    .Prop("since", Iso(Min(cur.StartUtc ?? cur.StateUtc, now))).Close();
                if (cur.PhaseKey != null) { Phase cp = s.FindPhase(cur.PhaseKey); if (cp != null) { curPhase = cp.Key; curPhaseName = Text(c, cp.Name ?? Phases.Name(cp.Key), LiveViewContract.CapPhaseName); } }
            }

            bool cut;
            List<Item> items = Select(s, maxItems, out cut);
            truncated = cut || s.Phases.Count > LiveViewContract.MaxPhases;
            HashSet<Item> listed = new HashSet<Item>(items);
            j.Key("items").OpenList();
            foreach (Item i in items)
            {
                j.Open();
                // Only an item with a verdict has a chip; the others leave the key out, as agents before 3.0.1 do.
                string chip = Chip(i);
                if (chip != null) j.Prop("chip", chip);
                j.Prop("id", c.Ids[i]).Prop("phase", PhaseKey(i.PhaseKey)).Prop("name", Text(c, i.DisplayName, LiveViewContract.CapName) ?? "Item")
                    .Prop("kind", KindName(i.Kind)).Prop("meta", Meta(i)).Prop("state", ItemState(i.State))
                    .Prop("pct", i.Percent.HasValue && i.Verdict == null ? (long?)Clamp(i.Percent.Value, 0, 100) : null)
                    .Prop("started", Iso(Min(i.StartUtc, now))).Prop("ended", Iso(Min(i.EndUtc, now)))
                    .Prop("tries", (long)Clamp(Math.Max(i.Attempts.Count, i.StartUtc.HasValue ? 1 : 0), 0, LiveViewContract.MaxTries))
                    .Prop("code", LiveViewText.Cap(Code(i.ExitCode), LiveViewContract.CapCode)).Close();
            }
            j.CloseList();

            // folded: done items not listed, per phase
            Dictionary<string, int> fold = new Dictionary<string, int>();
            Dictionary<string, List<string>> foldKinds = new Dictionary<string, List<string>>();
            List<string> foldOrder = new List<string>();
            foreach (Item i in s.Items)
            {
                if (listed.Contains(i) || !States.IsComplete(i.State)) continue;
                string k = PhaseKey(i.PhaseKey);
                if (!fold.ContainsKey(k)) { if (foldOrder.Count >= LiveViewContract.MaxFolded) continue; fold[k] = 0; foldKinds[k] = new List<string>(); foldOrder.Add(k); }
                fold[k]++;
                string w = KindWord(i.Kind);
                if (w != null && !foldKinds[k].Contains(w) && foldKinds[k].Count < 3) foldKinds[k].Add(w);
            }
            j.Key("folded").Open();
            foreach (string k in foldOrder)
                j.Key(k).Open().Prop("done", (long)Clamp(fold[k], 0, max)).Prop("label", foldKinds[k].Count > 0 ? LiveViewText.Cap(string.Join(", ", foldKinds[k].ToArray()), LiveViewContract.CapFoldLabel) : null).Close();
            j.Close();

            List<Item> recent = s.Items.FindAll(delegate (Item i) { return i.State == State.Succeeded && i.Kind != Kinds.Restart; });
            recent.Sort(delegate (Item a, Item b) { return (b.EndUtc ?? b.LastUtc).CompareTo(a.EndUtc ?? a.LastUtc); });
            j.Key("recentDone").OpenList();
            for (int n = 0; n < recent.Count && n < LiveViewContract.MaxRecent; n++)
                j.Open().Prop("name", Text(c, recent[n].DisplayName, LiveViewContract.CapName) ?? "Item").Prop("ended", Iso(Min(recent[n].EndUtc ?? recent[n].LastUtc, now))).Close();
            j.CloseList();

            string reference = LiveViewText.Cap(LiveViewId.Reference(did, sid), LiveViewContract.CapReference);
            List<Finding> fs = new List<Finding>(s.Findings);
            fs.Sort(delegate (Finding a, Finding b) { int x = b.Severity.CompareTo(a.Severity); return x != 0 ? x : b.TimeUtc.CompareTo(a.TimeUtc); });
            if (fs.Count > maxFindings) { fs.RemoveRange(maxFindings, fs.Count - maxFindings); truncated = true; }
            string firstTodo = null;
            j.Key("findings").OpenList();
            foreach (Finding f in fs)
            {
                string sev = f.Severity >= 2 ? "error" : f.Severity == 1 ? "warning" : "info";
                Item fi = f.ItemKey != null ? s.Find(f.ItemKey) : null;
                string todo = Free(c, f.Hint, LiveViewContract.CapTodo);
                if (firstTodo == null && sev == "error") firstTodo = todo;
                j.Open().Prop("severity", sev).Prop("kind", LiveViewText.Clean(f.Kind ?? "", LiveViewContract.CapFindingKind))
                    .Prop("item", fi != null && c.Ids.ContainsKey(fi) ? c.Ids[fi] : null)
                    .Prop("title", Free(c, f.Title, LiveViewContract.CapTitle) ?? sev)
                    .Prop("happened", o.Details ? Details(c, f.Message, LiveViewContract.CapHappened) : null)
                    .Prop("todo", todo)
                    .Prop("simpleTodo", LiveViewText.Cap(LiveViewWords.Todo(f, reference), LiveViewContract.CapSimpleTodo))
                    .Prop("time", Iso(Min(f.TimeUtc, now))).Close();
            }
            j.CloseList();

            List<DateTime> ups = o.Uploads ?? new List<DateTime>();
            j.Key("uploads").OpenList();
            for (int n = Math.Max(0, ups.Count - LiveViewContract.MaxUploads); n < ups.Count; n++) j.Value(Iso(Min(ups[n], now)));
            j.CloseList();
            List<NetOutage> outs = s.Outages ?? new List<NetOutage>();
            j.Key("offline").OpenList();
            for (int n = Math.Max(0, outs.Count - LiveViewContract.MaxOffline); n < outs.Count; n++)
                j.Open().Prop("from", Iso(Min(outs[n].FromUtc, now))).Prop("to", outs[n].ToUtc > outs[n].FromUtc ? Iso(Min(outs[n].ToUtc, now)) : null).Close();
            j.CloseList();

            j.Key("activity");
            if (!withActivity) j.Null();
            else
            {
                int b = LiveViewContract.ActivityBucketSeconds, nb = LiveViewContract.MaxActivity;
                long nowTicks = now.Ticks;
                int[] counts = new int[nb];
                foreach (Item i in s.Items)
                {
                    if (i.State != State.Succeeded || !i.EndUtc.HasValue) continue;
                    double ago = (now - i.EndUtc.Value).TotalSeconds;
                    if (ago < 0 || ago >= (double)b * nb) continue;
                    int idx = nb - 1 - (int)(ago / b);
                    if (counts[idx] < 10000) counts[idx]++;
                }
                int startAt = 0;
                DateTime? first = started;
                if (first.HasValue)
                {
                    double since = (now - first.Value).TotalSeconds;
                    int used = Math.Max(1, Math.Min(nb, (int)Math.Ceiling(since / b)));
                    startAt = nb - used;
                }
                j.Open().Prop("bucketSec", (long)b).Key("done").OpenList();
                for (int n = startAt; n < nb; n++) j.Value((long)counts[n]);
                j.CloseList().Close();
                if (!withActivity) truncated = true;
            }
            if (!withActivity) truncated = true;

            string summary = null, simpleTodo = null;
            j.Key("result");
            if (state != "done" && state != "failed") j.Null();
            else
            {
                Item bad = null;
                foreach (Item i in s.Items) if (i.State == State.Failed && (bad == null || (i.EndUtc ?? i.LastUtc) < (bad.EndUtc ?? bad.LastUtc))) bad = i;
                TimeSpan took = started.HasValue && ended.HasValue ? ended.Value - started.Value : TimeSpan.Zero;
                if (state == "done") summary = "Finished" + (took > TimeSpan.Zero ? " in " + Txt.DurationShort(took) : "") + ".";
                else
                {
                    string bn = bad == null ? null : Text(c, bad.DisplayName, 70);
                    string bc = bad == null ? null : Code(bad.ExitCode);
                    summary = bn != null ? "Stopped at " + bn + (bc != null ? " (" + bc + ")" : "") + "." : "The deployment stopped.";
                    simpleTodo = LiveViewWords.Failed(reference);
                }
                j.Open().Prop("outcome", state).Prop("stoppedAtPct", state == "failed" ? (long?)pct : null)
                    .Prop("summary", LiveViewText.Cap(Free(c, summary, LiveViewContract.CapSummary) ?? "", LiveViewContract.CapSummary))
                    .Prop("simpleTodo", LiveViewText.Cap(simpleTodo, LiveViewContract.CapSimpleTodo)).Close();
            }
            j.Prop("reference", reference);
            j.Prop("truncated", truncated);
            j.Close();

            meta = MetaOf(c, did, sid, seq, state, pct, total, done, failed, running, started, ended, news, now, leftSec, curPhaseName, cur, firstTodo, segments, profile, user, org);
            // For the customer's list of devices, which reads only this.
            if (noTotal) meta["nt"] = "1";
            return j.ToString();
        }

        // On track, slower or much slower than the earlier deployments; null without history.
        // The chip of the reconciler's verdict ("Installed · Intune waiting", "Done"), or null. Pages before 3.0.1 ignore it and
        // show the state, which the verdict has set already.
        static string Chip(Item i)
        {
            Verdict v = WatchHead.VerdictOf(i);
            if (v == null || string.IsNullOrEmpty(v.Chip)) return null;
            string t = LiveViewText.Cap(LiveViewText.Clean(v.Chip, LiveViewContract.CapChip), LiveViewContract.CapChip);
            return string.IsNullOrEmpty(t) ? null : t;
        }

        static string Verdict(DeploymentEstimate est, DateTime? started)
        {
            if (est.Over) return "muchSlower";
            if (est.Runs <= 0 || est.Usual <= TimeSpan.Zero) return null;
            if (started.HasValue && (est.FinishUtc - started.Value).TotalSeconds > est.Usual.TotalSeconds * 1.25) return "slower";
            return "onTrack";
        }

        static string KindWord(string kind)
        {
            switch (kind)
            {
                case Kinds.Policy: return "policies";
                case Kinds.Certificate: return "certificates";
                case Kinds.Profile: return "profiles";
                case Kinds.Script: return "scripts";
                case Kinds.Update: return "updates";
                case Kinds.Step: return "steps";
                case Kinds.Restart: return "restarts";
                case Kinds.Content: return "downloads";
                case Kinds.Win32App:
                case Kinds.MsiApp:
                case Kinds.StoreApp:
                case Kinds.Office:
                case Kinds.Application: return "apps";
                case Kinds.Package: return "packages";
                default: return null;
            }
        }

        static DateTime? Min(DateTime? t, DateTime now)
        {
            if (!t.HasValue) return null;
            return t.Value > now ? now : t.Value;
        }

        static DateTime Min(DateTime t, DateTime now)
        {
            return t > now ? now : t;
        }

        // The row of the customer view, kept as the blob's metadata (escaped total at most 2 KiB).
        static Dictionary<string, string> MetaOf(Ctx c, string did, string sid, int seq, string state, int pct, int total, int done, int failed, int running,
            DateTime? started, DateTime? ended, DateTime news, DateTime now, long? left, string phase, Item cur, string todo, List<string> segments, string profile, string user, string org)
        {
            Dictionary<string, string> m = new Dictionary<string, string>();
            m["v"] = "1";
            m["sid"] = sid;
            m["n"] = LiveViewText.Cap(c.Device, LiveViewContract.MetaDevice);
            if (org != null) m["o"] = LiveViewText.Cap(org, LiveViewContract.MetaOrg);
            m["k"] = KindOf(c.S);
            m["s"] = state;
            m["p"] = pct.ToString(CultureInfo.InvariantCulture);
            int max = LiveViewContract.MaxCount;
            m["c"] = Clamp(done, 0, max) + "." + Clamp(total, 0, max) + "." + Clamp(failed, 0, max) + "." + Clamp(running, 0, max);
            m["t0"] = started.HasValue ? Iso(started.Value) : "-";
            m["t1"] = ended.HasValue ? Iso(ended.Value) : "-";
            m["tn"] = Iso(news);
            m["tw"] = Iso(now);
            m["l"] = left.HasValue ? left.Value.ToString(CultureInfo.InvariantCulture) : "-";
            if (phase != null) m["ph"] = LiveViewText.Cap(phase, LiveViewContract.MetaPhase);
            if (cur != null) { string cn = LiveViewText.Clean(cur.DisplayName, LiveViewContract.MetaCurrent, c.Redact, false); if (!string.IsNullOrEmpty(cn)) m["cu"] = cn; }
            string code = null;
            foreach (Item i in c.S.Items) if (i.State == State.Failed && i.ExitCode.HasValue) { code = Code(i.ExitCode); break; }
            m["cd"] = code ?? "-";
            m["sg"] = string.Join(".", segments.ToArray());
            if (profile != null) m["pr"] = LiveViewText.Cap(profile, LiveViewContract.MetaProfile);
            if (todo != null) m["td"] = LiveViewText.Cap(todo, LiveViewContract.MetaTodo);
            if (user != null) m["u"] = LiveViewText.Cap(user, LiveViewContract.MetaUser);
            m["a"] = LiveViewText.Clean(c.O.AgentVersion ?? "", LiveViewContract.MetaVersion);
            m["q"] = Math.Max(1, seq).ToString(CultureInfo.InvariantCulture);
            foreach (string k in new string[] { "td", "cu", "pr" })
                if (LiveViewText.MetaSize(m) > LiveViewContract.MaxMeta) m.Remove(k);
            return m;
        }
    }
}
