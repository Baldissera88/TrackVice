namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Security.Cryptography;
    using System.Text;

    // Where the agent keeps what the live view needs over a restart: the registry for an installed agent, the state
    // file of a task sequence, or memory.
    public interface ILiveViewStore
    {
        string Get(string name);
        void Set(string name, string value);
    }

    public sealed class MemoryLiveViewStore : ILiveViewStore
    {
        public readonly Dictionary<string, string> Values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public string Get(string name) { string v; return Values.TryGetValue(name, out v) ? v : null; }
        public void Set(string name, string value) { if (value == null) Values.Remove(name); else Values[name] = value; }
    }

    // The agent's side of the live view: reads agent/live.json, and writes the live summary of its session to
    // trackvice-live/d/<did>.json on its own cadence, after the session upload and never in its way.
    public sealed class LiveViewWriter
    {
        // The names under the agent's registry key (and in the task sequence state).
        public const string RegJson = "LiveJson", RegDid = "LiveDid", RegSession = "LiveSessionId", RegETag = "LiveETag", RegSeq = "LiveSeq",
            RegLegacy = "LiveLegacy", RegPublished = "LivePublished", RegSource = "LiveSource", RegLast = "LiveLast", RegYielded = "LiveYielded";
        // Under HKLM\SOFTWARE\TrackVice\Live, for every agent on the device (installed and task sequence): which session
        // owns the device's summary, "<session> <start>". The newest local session owns it; the storage never decides.
        public const string RegOwner = "LiveOwner";
        public const string OwnerKey = @"SOFTWARE\TrackVice\Live";
        // After someone else wrote the device's summary: wait, then take it back.
        public const int TakeBackSeconds = 300;
        public static readonly string[] RegValues = { RegJson, RegDid, RegSession, RegETag, RegSeq, RegLegacy, RegPublished, RegSource, RegLast, RegYielded };

        readonly IWeb web;
        readonly ILiveViewStore store;
        readonly string sid, liveSid;
        readonly IDeviceIdSource ids;
        readonly Action<string> log;
        public string UpdateKey, AgentRead, SessionUpload, AgentVersion = "";
        // Where the owner of the device's summary is kept, shared by every agent on the device. Null: the agent's own store.
        readonly ILiveViewStore owner;
        readonly DateTime startedUtc;
        // agent/live.json from the place the agent reads updates from; null when it is not there. Throws when it cannot be read.
        public Func<byte[]> ReadSettings;
        public Random Jitter = new Random();

        LiveViewSettings settings;
        DateTime newest = DateTime.MinValue;
        DateTime nextRead = DateTime.MinValue;
        string did, sidDid, source;
        string etag;
        int seq;
        bool legacy;
        public bool Yielded { get; private set; }
        // Refused (403) or the container is gone: no write until live.json was read again, then one try.
        bool stopped;
        DateTime nextTry = DateTime.MinValue;
        int failures;
        DateTime lastWrite = DateTime.MinValue;
        string lastSignature;
        string told;
        public int Puts, Writes, Tampered;
        public string LastResult;
        public DateTime? LastResultUtc;

        // sessionIsOld: the session was started by an older agent (the registry had its ID, but no live marker for it).
        public LiveViewWriter(IWeb web, ILiveViewStore store, string sessionId, IDeviceIdSource ids, bool sessionIsOld, Action<string> log)
            : this(web, store, null, sessionId, DateTime.UtcNow, ids, sessionIsOld, log)
        {
        }

        // owner: where the device's owner session is kept (HKLM\SOFTWARE\TrackVice\Live for agents on Windows).
        // started: when this session started; a newer session on the device takes the summary over, an older one never.
        public LiveViewWriter(IWeb web, ILiveViewStore store, ILiveViewStore owner, string sessionId, DateTime startedUtc, IDeviceIdSource ids, bool sessionIsOld, Action<string> log)
        {
            this.web = web;
            this.store = store ?? new MemoryLiveViewStore();
            this.owner = owner ?? this.store;
            this.startedUtc = startedUtc;
            sid = sessionId ?? "";
            liveSid = LiveSid(sid);
            this.ids = ids;
            this.log = log ?? delegate (string s) { };
            if (this.store.Get(RegSession) == sid)
            {
                // The same session after a restart of the agent: carry on where it was.
                etag = this.store.Get(RegETag);
                int n;
                seq = int.TryParse(this.store.Get(RegSeq), NumberStyles.None, CultureInfo.InvariantCulture, out n) ? n : 0;
                legacy = this.store.Get(RegLegacy) == "1";
                Yielded = this.store.Get(RegYielded) == "1";
            }
            else
            {
                legacy = sessionIsOld;
                this.store.Set(RegSession, sid);
                this.store.Set(RegETag, null);
                this.store.Set(RegSeq, null);
                this.store.Set(RegDid, null);
                this.store.Set(RegYielded, null);
                this.store.Set(RegLegacy, legacy ? "1" : "0");
            }
            Claim();
            DateTime p;
            if (DateTime.TryParse(this.store.Get(RegPublished), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out p)) newest = DateTime.SpecifyKind(p, DateTimeKind.Utc);
        }

        // Takes the device's summary for this session unless a newer session of the device has it.
        void Claim()
        {
            string have = owner.Get(RegOwner);
            string mine = sid + " " + LiveViewSettings.Time(startedUtc);
            if (have == mine) return;
            if (!string.IsNullOrEmpty(have))
            {
                string[] p = have.Split(' ');
                DateTime t;
                if (p.Length == 2 && p[0] != sid && LiveViewLink.TryTime(p[1], out t) && t > startedUtc) return;
            }
            owner.Set(RegOwner, mine);
        }

        // False when a newer local session owns the device's summary: then this one stops writing it for good.
        bool Owner()
        {
            string have = owner.Get(RegOwner) ?? "";
            if (have.Length == 0 || have.StartsWith(sid + " ", StringComparison.Ordinal)) return true;
            if (!Yielded)
            {
                Yielded = true;
                store.Set(RegYielded, "1");
                Say("Live view moved to a newer deployment on this device");
            }
            return false;
        }

        // The session ID as the summary has it: a task sequence agent started with /id has its own text, which becomes a hash.
        public static string LiveSid(string sid)
        {
            if (LiveViewContract.Sid.IsMatch(sid ?? "")) return sid;
            using (SHA256 h = SHA256.Create())
            {
                byte[] d = h.ComputeHash(Encoding.UTF8.GetBytes(sid ?? ""));
                StringBuilder b = new StringBuilder("ts-");
                for (int i = 0; i < 10; i++) b.Append(d[i].ToString("x2"));
                return b.ToString();
            }
        }

        public bool On
        {
            get { return settings != null && settings.On; }
        }

        public LiveViewSettings Settings
        {
            get { return settings; }
        }

        public string Did
        {
            get { return did; }
        }

        public string Source
        {
            get { return source; }
        }

        public bool Legacy
        {
            get { return legacy; }
        }

        void Say(string text)
        {
            if (text == told) return;
            told = text;
            log(text);
        }

        // ---- agent/live.json ----

        // The kept document from the last run, checked again, so a restart does not wait for the network.
        public void LoadKept(DateTime nowUtc)
        {
            string kept = store.Get(RegJson);
            if (string.IsNullOrEmpty(kept)) return;
            LiveViewSettings s;
            string why = LiveViewSettings.Refuse(Encoding.UTF8.GetBytes(kept), UpdateKey, DateTime.MinValue, AgentRead, SessionUpload, nowUtc, out s);
            if (why == null) Take(s);
        }

        // Reads live.json at the start and then every 10 minutes. True when it was read now.
        public bool CheckSettings(DateTime nowUtc, bool force)
        {
            if (ReadSettings == null || string.IsNullOrEmpty(UpdateKey)) return false;
            if (!force && nowUtc < nextRead) return false;
            nextRead = nowUtc.AddSeconds(LiveViewContract.SettingsEverySeconds);
            byte[] raw;
            try { raw = ReadSettings(); }
            catch (Exception ex)
            {
                Say("Live view: " + LiveViewSettings.Name + " could not be read: " + ex.Message);
                return false;
            }
            if (raw == null)
            {
                if (settings != null) Say("Live view: " + LiveViewSettings.Name + " is not there any more, so the agent stops writing the live view.");
                settings = null;
                store.Set(RegJson, null);
                return true;
            }
            LiveViewSettings s;
            string why = LiveViewSettings.Refuse(raw, UpdateKey, newest, AgentRead, SessionUpload, nowUtc, out s);
            if (why != null)
            {
                Say("Live view: " + why);
                return true;
            }
            bool wasOn = On;
            string oldUpload = settings != null ? settings.Upload : null;
            Take(s);
            store.Set(RegJson, Encoding.UTF8.GetString(raw));
            store.Set(RegPublished, LiveViewSettings.Time(s.PublishedUtc));
            if (!s.On) { if (wasOn) Say("Live view is turned off for this customer: the agent stops writing it."); }
            else if (!wasOn) Say("Live view is on: the agent writes the live view of this deployment.");
            // A new link, or the old one read again after a refusal: one more try.
            if (stopped || oldUpload != s.Upload) { stopped = false; failures = 0; nextTry = DateTime.MinValue; }
            return true;
        }

        void Take(LiveViewSettings s)
        {
            settings = s;
            if (s.PublishedUtc > newest) newest = s.PublishedUtc;
            if (!s.On) return;
            byte[] salt = LiveViewId.Salt(s.Salt);
            string d;
            string src;
            d = LiveViewId.Derive(salt, ids, liveSid, out src);
            did = d;
            source = src;
            sidDid = LiveViewId.ForSession(salt, liveSid);
            store.Set(RegDid, did);
            store.Set(RegSource, source);
        }

        // ---- writing ----

        bool Active(string state)
        {
            return state == "waiting" || state == "running" || state == "restarting";
        }

        // One step of the agent's loop, after the session upload. sessionFailing: the session upload fails now; the live
        // view then waits too, so a dead network gets no extra requests. True when a summary was written.
        public bool Tick(Session s, DateTime nowUtc, bool idle, bool sessionFailing, List<DateTime> uploads)
        {
            CheckSettings(nowUtc, false);
            if (!On || Yielded || stopped || did == null) return false;
            if (!Owner()) return false;
            if (sessionFailing) return false;
            if (nowUtc < nextTry) return false;
            string state = LiveViewSummary.StateOf(s, idle);
            string sig = AgentData.Signature(s) + "|" + state;
            TimeSpan since = nowUtc - lastWrite;
            bool due = lastWrite == DateTime.MinValue
                || (sig != lastSignature && since >= TimeSpan.FromSeconds(settings.Interval))
                || (Active(state) && since >= TimeSpan.FromSeconds(LiveViewContract.ActiveBeatSeconds))
                || since >= TimeSpan.FromSeconds(LiveViewContract.IdleBeatSeconds);
            if (!due) return false;
            return Write(s, nowUtc, idle, uploads, sig);
        }

        // The last write when the agent ends the session: up to 3 tries within 2 minutes, never longer.
        public bool Final(Session s, DateTime nowUtc, bool idle, List<DateTime> uploads, Func<DateTime> clock)
        {
            if (!On || Yielded || stopped || did == null || !Owner()) return false;
            DateTime until = nowUtc.AddSeconds(LiveViewContract.FinalSeconds);
            for (int i = 0; i < LiveViewContract.FinalTries; i++)
            {
                DateTime now = clock != null ? clock() : nowUtc;
                if (now > until) break;
                nextTry = DateTime.MinValue;
                if (Write(s, now, idle, uploads, null)) return true;
                if (Yielded || stopped) return false;
            }
            return false;
        }

        LiveViewDoc Make(Session s, DateTime nowUtc, bool idle, List<DateTime> uploads, string forDid, int n)
        {
            LiveViewOptions o = LiveViewOptions.From(settings);
            o.AgentVersion = AgentVersion;
            o.Idle = idle;
            o.Uploads = uploads;
            o.UploadEverySec = 3;
            return LiveViewSummary.Build(s, o, forDid, liveSid, n, nowUtc);
        }

        bool Write(Session s, DateTime nowUtc, bool idle, List<DateTime> uploads, string sig)
        {
            int next = seq + 1;
            LiveViewDoc doc;
            try { doc = Make(s, nowUtc, idle, uploads, did, next); }
            catch (Exception ex)
            {
                Say("Live view: the summary could not be made: " + ex.Message);
                Back(nowUtc, LiveViewContract.OtherBackoffSeconds);
                return false;
            }
            Puts++;
            LiveViewPut r = LiveViewUploader.Put(web, settings.Upload, did, doc.Gzip, doc.Meta, etag);
            Result(r, nowUtc);
            if (r.Ok)
            {
                etag = r.ETag;
                seq = next;
                store.Set(RegETag, etag);
                store.Set(RegSeq, seq.ToString(CultureInfo.InvariantCulture));
                lastWrite = nowUtc;
                lastSignature = sig ?? lastSignature;
                failures = 0;
                nextTry = DateTime.MinValue;
                Writes++;
                if (Writes == 1) Say("Live view: the first summary is written (" + source + ").");
                if (legacy) WriteLegacy(s, nowUtc, idle, uploads, next);
                return true;
            }
            if (r.Status == 412)
            {
                // Someone else wrote this device's summary: not another session of this device (that is decided above,
                // on the device), so a stale writer or someone with the customer's upload link. The summary is
                // device-reported and not trusted anyway; this agent takes it back after a wait, and never gives up.
                Tampered++;
                Say("Live view: the device's summary was written by someone else (another writer, or someone with the upload link). The agent writes it again in " + (TakeBackSeconds / 60) + " minutes.");
                etag = null;
                store.Set(RegETag, null);
                Back(nowUtc, TakeBackSeconds);
                return false;
            }
            if (r.Status == 403 || (r.Status == 404 && r.ErrorCode == "ContainerNotFound"))
            {
                stopped = true;
                // One more try after the next read of live.json.
                Say("Live view: the storage refused the live link (" + r.Error + "). The link may have expired or its access policy was removed. The agent stops writing the live view and tries again after it reads " + LiveViewSettings.Name + " again.");
                return false;
            }
            if (r.Status == 0 || r.Status >= 500 || r.Status == 429)
            {
                int i = Math.Min(failures, LiveViewContract.BackoffSeconds.Length - 1);
                failures++;
                Back(nowUtc, LiveViewContract.BackoffSeconds[i]);
                // The storage asked to wait: never sooner than it asked.
                if (r.RetryAfter.HasValue && nowUtc + r.RetryAfter.Value > nextTry)
                    nextTry = nowUtc.Add(r.RetryAfter.Value).AddSeconds(Jitter.NextDouble() * 0.2 * r.RetryAfter.Value.TotalSeconds);
                if (r.Status == 429 || r.Status == 503) Say("Live view: the storage asks to wait (" + r.Error + "). The agent writes the live view again later.");
                return false;
            }
            Say("Live view: the write was refused (" + r.Error + ").");
            Back(nowUtc, LiveViewContract.OtherBackoffSeconds);
            return false;
        }

        // The session-form blob of a session an older agent started: the link made while the agent was older reads it.
        void WriteLegacy(Session s, DateTime nowUtc, bool idle, List<DateTime> uploads, int n)
        {
            try
            {
                LiveViewDoc doc = Make(s, nowUtc, idle, uploads, sidDid, n);
                doc.Meta["al"] = "1";
                Puts++;
                LiveViewPut r = LiveViewUploader.Put(web, settings.Upload, sidDid, doc.Gzip, doc.Meta, null);
                if (!r.Ok) Say("Live view: the copy for links made while the agent was older was not written (" + r.Error + ").");
            }
            catch (Exception ex) { Say("Live view: the copy for older links could not be made: " + ex.Message); }
        }

        // The wait after a failure, with 20 % either way so many devices do not come back at the same second.
        void Back(DateTime nowUtc, int seconds)
        {
            double f = 0.8 + Jitter.NextDouble() * 0.4;
            nextTry = nowUtc.AddSeconds(seconds * f);
        }

        public DateTime NextTry
        {
            get { return nextTry; }
        }

        public bool Stopped
        {
            get { return stopped; }
        }

        void Result(LiveViewPut r, DateTime nowUtc)
        {
            LastResult = r.Ok ? "written" : r.Error ?? ("HTTP " + r.Status);
            LastResultUtc = nowUtc;
            store.Set(RegLast, LastResult + " " + LiveViewSettings.Time(nowUtc));
        }
    }
}
