namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.Globalization;
    using System.IO;
    using System.Net;
    using System.Text;
    using System.Threading;

    // The parts of an Application Insights connection string that TrackVice uses.
    public sealed class ConnectionInfo
    {
        public const string DefaultEndpoint = "https://dc.services.visualstudio.com/";
        public string InstrumentationKey, IngestionEndpoint;

        // Null when the text has no usable instrumentation key or names an endpoint that is not HTTPS.
        public static ConnectionInfo Parse(string text)
        {
            if (string.IsNullOrEmpty(text)) return null;
            string key = null, endpoint = null;
            foreach (string part in text.Split(';'))
            {
                int eq = part.IndexOf('=');
                if (eq <= 0) continue;
                string name = part.Substring(0, eq).Trim();
                string value = part.Substring(eq + 1).Trim();
                if (string.Equals(name, "InstrumentationKey", StringComparison.OrdinalIgnoreCase)) key = value;
                else if (string.Equals(name, "IngestionEndpoint", StringComparison.OrdinalIgnoreCase)) endpoint = value;
            }
            Guid g;
            if (key == null || !Guid.TryParse(key, out g)) return null;
            if (string.IsNullOrEmpty(endpoint)) endpoint = DefaultEndpoint;
            if (!endpoint.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) return null;
            if (!endpoint.EndsWith("/", StringComparison.Ordinal)) endpoint += "/";
            ConnectionInfo c = new ConnectionInfo();
            c.InstrumentationKey = g.ToString();
            c.IngestionEndpoint = endpoint;
            return c;
        }

        public string TrackUrl
        {
            get { return IngestionEndpoint + "v2/track"; }
        }

        public string EnvelopeName
        {
            get { return "Microsoft.ApplicationInsights." + InstrumentationKey.Replace("-", "") + ".Event"; }
        }
    }

    // What usage data says about the device. Nothing here names a person, a PC or an organisation.
    public sealed class UsageEnvironment
    {
        public string Version = "", WindowsBuild = "", WindowsVersion = "", DotNetRelease = "", Theme = "", Language = "", InstallType = "";
        // TrackVice: how many customers are saved (a range), the kinds of place they send to, and how devices were set up.
        public string Customers = "", Destinations = "", Ways = "";

        public static UsageEnvironment Read(IRegSource reg, string theme, string installType)
        {
            UsageEnvironment e = new UsageEnvironment();
            e.Version = Program.Version;
            const string nt = @"HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion";
            e.WindowsBuild = UsageJson.Reg(reg, nt, "CurrentBuild") ?? "";
            e.WindowsVersion = UsageJson.Reg(reg, nt, "DisplayVersion") ?? UsageJson.Reg(reg, nt, "ReleaseId") ?? "";
            e.DotNetRelease = UsageJson.Reg(reg, @"HKLM\SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full", "Release") ?? "";
            e.Theme = theme ?? "";
            e.Language = CultureInfo.CurrentUICulture.Name;
            e.InstallType = installType ?? "";
            return e;
        }
    }

    // The fixed lists: what can be counted, and every name that can appear in a message.
    public static class UsageNames
    {
        public static readonly string[] Counters =
        {
            "starts", "follow_this_pc", "watch_agent", "watch_intune", "watch_sccm", "open_session", "save_session", "demo",
            "overview", "wall", "compare", "export", "open_logvice", "open_policyvice", "collect_diagnostics", "device_logs",
            "wizard_start", "wizard_done", "add_customer", "check_setup", "ts_agent", "update_installed", "settings"
        };

        // What is counted when TrackVice starts to follow something, by the way it follows. Null: not counted.
        public static string ModeCounter(string mode)
        {
            switch (mode)
            {
                case "Live": return "follow_this_pc";
                case "Agent": return "watch_agent";
                case "Intune": return "watch_intune";
                case "SCCM": return "watch_sccm";
                case "File":
                case "Folder": return "open_session";
                case "Demo": return "demo";
                default: return null;
            }
        }

        // The properties of an event. The last two are only on a Crash.
        public static readonly string[] Properties =
        {
            "version", "day", "windowsBuild", "windowsVersion", "dotnetRelease", "theme", "uiLanguage", "installType",
            "customers", "destinations", "ways", "exception", "frames"
        };

        public static readonly string[] Tags =
        {
            "ai.user.id", "ai.session.id", "ai.application.ver", "ai.device.osVersion", "ai.cloud.roleInstance", "ai.location.ip", "ai.internal.sdkVersion"
        };

        public static bool IsCounter(string name)
        {
            return name != null && Array.IndexOf(Counters, name) >= 0;
        }

        // How many customers are saved, as a range: never the number itself, and never a name.
        public static string Range(int n)
        {
            if (n <= 0) return "0";
            if (n == 1) return "1";
            if (n <= 5) return "2-5";
            if (n <= 20) return "6-20";
            return "21+";
        }

        // The kinds of place the saved customers send to, as fixed words in a fixed order. No address, no name.
        public static readonly string[] DestinationWords = { "azure", "share", "web", "intune" };
        public static readonly string[] WayWords = { "intune", "ts" };

        public static string Words(string[] allowed, IEnumerable<string> have)
        {
            List<string> l = new List<string>();
            foreach (string w in allowed)
                foreach (string h in have ?? new string[0])
                    if (h == w && !l.Contains(w)) l.Add(w);
            return string.Join(",", l.ToArray());
        }
    }

    // Builds the messages in the Application Insights format. Nothing but the fixed names can get in.
    public static class UsageJson
    {
        public const string NoIp = "0.0.0.0";

        public static string Reg(IRegSource reg, string path, string name)
        {
            RegValue v = reg == null ? null : reg.Get(path, name);
            return v == null ? null : v.Data;
        }

        public static string Quote(string s)
        {
            StringBuilder b = new StringBuilder("\"");
            foreach (char c in s ?? "")
            {
                if (c == '"' || c == '\\') b.Append('\\').Append(c);
                else if (c < ' ') b.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                else b.Append(c);
            }
            return b.Append('"').ToString();
        }

        static string Clean(string s, int max)
        {
            if (s == null) return "";
            StringBuilder b = new StringBuilder();
            foreach (char c in s)
            {
                if (b.Length >= max) break;
                bool ok = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '.' || c == '_' || c == '-' || c == '+' || c == '<' || c == '>' || c == '`' || c == '$' || c == '|' || c == ',';
                b.Append(ok ? c : '_');
            }
            return b.ToString();
        }

        public static string Envelope(ConnectionInfo ci, string eventName, DateTime utc, string installId, string day, UsageEnvironment env,
            List<KeyValuePair<string, string>> extra, List<KeyValuePair<string, int>> measurements)
        {
            List<KeyValuePair<string, string>> props = new List<KeyValuePair<string, string>>();
            props.Add(new KeyValuePair<string, string>("version", env.Version));
            props.Add(new KeyValuePair<string, string>("day", day));
            props.Add(new KeyValuePair<string, string>("windowsBuild", env.WindowsBuild));
            props.Add(new KeyValuePair<string, string>("windowsVersion", env.WindowsVersion));
            props.Add(new KeyValuePair<string, string>("dotnetRelease", env.DotNetRelease));
            props.Add(new KeyValuePair<string, string>("theme", env.Theme));
            props.Add(new KeyValuePair<string, string>("uiLanguage", env.Language));
            props.Add(new KeyValuePair<string, string>("installType", env.InstallType));
            props.Add(new KeyValuePair<string, string>("customers", env.Customers));
            props.Add(new KeyValuePair<string, string>("destinations", env.Destinations));
            props.Add(new KeyValuePair<string, string>("ways", env.Ways));
            if (extra != null) props.AddRange(extra);
            string build = env.WindowsBuild.Length > 0 ? "10.0." + Clean(env.WindowsBuild, 12) : "unknown";

            StringBuilder b = new StringBuilder();
            b.Append("{\"name\":").Append(UsageJson.Quote(ci.EnvelopeName));
            b.Append(",\"time\":").Append(UsageJson.Quote(utc.ToString("yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'", CultureInfo.InvariantCulture)));
            b.Append(",\"iKey\":").Append(UsageJson.Quote(ci.InstrumentationKey));
            b.Append(",\"tags\":{");
            b.Append("\"ai.user.id\":").Append(UsageJson.Quote(installId));
            b.Append(",\"ai.session.id\":").Append(UsageJson.Quote(installId + "_" + day));
            b.Append(",\"ai.application.ver\":").Append(UsageJson.Quote(Clean(env.Version, 32)));
            b.Append(",\"ai.device.osVersion\":").Append(UsageJson.Quote(build));
            b.Append(",\"ai.cloud.roleInstance\":\"TrackVice\"");
            b.Append(",\"ai.location.ip\":").Append(UsageJson.Quote(NoIp));
            b.Append(",\"ai.internal.sdkVersion\":").Append(UsageJson.Quote("trackvice:" + Clean(env.Version, 32)));
            b.Append("},\"data\":{\"baseType\":\"EventData\",\"baseData\":{\"ver\":2,\"name\":").Append(UsageJson.Quote(eventName));
            b.Append(",\"properties\":{");
            bool first = true;
            foreach (KeyValuePair<string, string> p in props)
            {
                if (Array.IndexOf(UsageNames.Properties, p.Key) < 0) continue;
                if (!first) b.Append(',');
                first = false;
                b.Append(UsageJson.Quote(p.Key)).Append(':').Append(UsageJson.Quote(Clean(p.Value, 400)));
            }
            b.Append("},\"measurements\":{");
            first = true;
            if (measurements != null)
                foreach (KeyValuePair<string, int> m in measurements)
                {
                    if (!UsageNames.IsCounter(m.Key)) continue;
                    if (!first) b.Append(',');
                    first = false;
                    b.Append(UsageJson.Quote(m.Key)).Append(':').Append(m.Value.ToString(CultureInfo.InvariantCulture));
                }
            b.Append("}}}}");
            return b.ToString();
        }

        public static string Array_(List<string> envelopes)
        {
            return "[" + string.Join(",", envelopes.ToArray()) + "]";
        }

        // The same JSON with line breaks and two spaces of indent, for people to read.
        public static string Pretty(string json)
        {
            StringBuilder b = new StringBuilder();
            int depth = 0;
            bool inString = false;
            for (int i = 0; i < json.Length; i++)
            {
                char c = json[i];
                if (inString)
                {
                    b.Append(c);
                    if (c == '\\' && i + 1 < json.Length) b.Append(json[++i]);
                    else if (c == '"') inString = false;
                    continue;
                }
                switch (c)
                {
                    case '"': inString = true; b.Append(c); break;
                    case '{':
                    case '[':
                        b.Append(c);
                        if (i + 1 < json.Length && (json[i + 1] == '}' || json[i + 1] == ']')) { b.Append(json[++i]); break; }
                        depth++;
                        b.Append("\r\n").Append(' ', depth * 2);
                        break;
                    case '}':
                    case ']':
                        depth = Math.Max(0, depth - 1);
                        b.Append("\r\n").Append(' ', depth * 2).Append(c);
                        break;
                    case ',': b.Append(",\r\n").Append(' ', depth * 2); break;
                    case ':': b.Append(": "); break;
                    default: b.Append(c); break;
                }
            }
            return b.ToString();
        }
    }

    // Anonymous usage data: the choice, the install ID, the counters of the day and the crash that is waiting to be sent.
    // Everything is kept in a settings store, so tests can use memory instead of the registry.
    public sealed class UsageData
    {
        public const string StateKey = "UsageData", IdKey = "UsageId", DayKey = "UsageDay", CountsKey = "UsageCounts",
            PendingKey = "UsagePending", CrashKey = "UsagePendingCrash";
        public const string PolicyKey = @"HKLM\SOFTWARE\Policies\TrackVice", PolicyValue = "DisableUsageData";
        public const int KeepDays = 7;
        public const string SampleId = "00000000-0000-0000-0000-000000000000";
        static readonly TimeSpan WriteEvery = TimeSpan.FromMinutes(1);

        readonly ISettingStore store;
        readonly IRegSource reg;
        readonly ConnectionInfo info;
        readonly Func<DateTime> clock;
        readonly object sync = new object();
        readonly Dictionary<string, int> counts = new Dictionary<string, int>();
        string day;
        bool dirty, loaded;
        DateTime written = DateTime.MinValue;

        // Sends a body to a URL. True when it was accepted.
        public Func<string, string, bool> Post;
        public Func<UsageEnvironment> Env;

        public UsageData(ISettingStore store, IRegSource reg, ConnectionInfo info, Func<DateTime> clock)
        {
            this.store = store;
            this.reg = reg;
            this.info = info;
            this.clock = clock ?? delegate { return DateTime.Now; };
        }

        public bool Available
        {
            get { return info != null; }
        }

        public ConnectionInfo Info
        {
            get { return info; }
        }

        public bool PolicyOff
        {
            get
            {
                long n;
                string v = UsageJson.Reg(reg, PolicyKey, PolicyValue);
                return v != null && long.TryParse(v.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out n) && n != 0;
            }
        }

        public bool IsOn
        {
            get { return Available && !PolicyOff && store.Get(StateKey) == "on"; }
        }

        // Never asked, and it can be asked.
        public bool NeedsQuestion
        {
            get { return Available && !PolicyOff && string.IsNullOrEmpty(store.Get(StateKey)); }
        }

        public string InstallId
        {
            get { return store.Get(IdKey); }
        }

        string Today()
        {
            return clock().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }

        public void SetOn(bool on)
        {
            lock (sync)
            {
                if (on)
                {
                    if (!Available || PolicyOff) return;
                    store.Set(StateKey, "on");
                    if (string.IsNullOrEmpty(store.Get(IdKey))) store.Set(IdKey, Guid.NewGuid().ToString());
                    EnsureLoaded();
                    Write();
                }
                else
                {
                    store.Set(StateKey, "off");
                    foreach (string k in new string[] { IdKey, DayKey, CountsKey, PendingKey, CrashKey }) store.Set(k, null);
                    counts.Clear();
                    day = null;
                    dirty = false;
                    loaded = true;
                }
            }
        }

        // Reads the day and its counts. A day that has passed goes to the list of days waiting to be sent.
        public void Load()
        {
            lock (sync)
            {
                counts.Clear();
                day = store.Get(DayKey);
                foreach (KeyValuePair<string, int> kv in DecodeCounts(store.Get(CountsKey))) counts[kv.Key] = kv.Value;
                loaded = true;
                Roll();
                DropOld(Today());
            }
        }

        void EnsureLoaded()
        {
            if (!loaded) Load();
        }

        void Roll()
        {
            string today = Today();
            if (day == today) return;
            if (day != null && counts.Count > 0) AddPending(day, counts);
            counts.Clear();
            day = today;
            DropOld(today);
            Write();
        }

        public void Count(string name)
        {
            if (!UsageNames.IsCounter(name)) return;
            lock (sync)
            {
                if (!IsOn) return;
                EnsureLoaded();
                Roll();
                int n;
                counts.TryGetValue(name, out n);
                counts[name] = n + 1;
                dirty = true;
                if (clock() - written >= WriteEvery) Write();
            }
        }

        public int Counted(string name)
        {
            lock (sync)
            {
                int n;
                counts.TryGetValue(name, out n);
                return n;
            }
        }

        void Write()
        {
            store.Set(DayKey, day);
            store.Set(CountsKey, EncodeCounts(counts));
            dirty = false;
            written = clock();
        }

        public void Flush()
        {
            lock (sync) { if (dirty) Write(); }
        }

        // ---------- counts as text ----------

        public static string EncodeCounts(IDictionary<string, int> c)
        {
            List<string> l = new List<string>();
            foreach (KeyValuePair<string, int> kv in c) if (UsageNames.IsCounter(kv.Key) && kv.Value > 0) l.Add(kv.Key + "=" + kv.Value.ToString(CultureInfo.InvariantCulture));
            return string.Join(";", l.ToArray());
        }

        public static List<KeyValuePair<string, int>> DecodeCounts(string text)
        {
            List<KeyValuePair<string, int>> l = new List<KeyValuePair<string, int>>();
            if (string.IsNullOrEmpty(text)) return l;
            foreach (string part in text.Split(';'))
            {
                int eq = part.IndexOf('=');
                int n;
                if (eq <= 0 || !int.TryParse(part.Substring(eq + 1), NumberStyles.None, CultureInfo.InvariantCulture, out n)) continue;
                string name = part.Substring(0, eq);
                if (UsageNames.IsCounter(name) && n > 0) l.Add(new KeyValuePair<string, int>(name, n));
            }
            return l;
        }

        // ---------- days waiting to be sent ----------

        sealed class Pending
        {
            public string Day;
            public Dictionary<string, int> Counts = new Dictionary<string, int>();
        }

        List<Pending> ReadPending()
        {
            List<Pending> l = new List<Pending>();
            string text = store.Get(PendingKey);
            if (string.IsNullOrEmpty(text)) return l;
            foreach (string entry in text.Split('|'))
            {
                int colon = entry.IndexOf(':');
                DateTime d;
                if (colon <= 0 || !DateTime.TryParseExact(entry.Substring(0, colon), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d)) continue;
                Pending p = new Pending();
                p.Day = entry.Substring(0, colon);
                foreach (KeyValuePair<string, int> kv in DecodeCounts(entry.Substring(colon + 1))) p.Counts[kv.Key] = kv.Value;
                if (p.Counts.Count > 0) l.Add(p);
            }
            return l;
        }

        void WritePending(List<Pending> l)
        {
            List<string> parts = new List<string>();
            foreach (Pending p in l) parts.Add(p.Day + ":" + EncodeCounts(p.Counts));
            store.Set(PendingKey, parts.Count == 0 ? null : string.Join("|", parts.ToArray()));
        }

        void AddPending(string forDay, Dictionary<string, int> c)
        {
            List<Pending> l = ReadPending();
            Pending found = null;
            foreach (Pending p in l) if (p.Day == forDay) found = p;
            if (found == null)
            {
                found = new Pending();
                found.Day = forDay;
                l.Add(found);
            }
            foreach (KeyValuePair<string, int> kv in c)
            {
                int n;
                found.Counts.TryGetValue(kv.Key, out n);
                found.Counts[kv.Key] = n + kv.Value;
            }
            l.Sort(delegate (Pending a, Pending b) { return string.CompareOrdinal(a.Day, b.Day); });
            WritePending(l);
        }

        void DropOld(string today)
        {
            DateTime t;
            if (!DateTime.TryParseExact(today, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out t)) return;
            string cutoff = t.AddDays(-KeepDays).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            List<Pending> l = ReadPending();
            int before = l.Count;
            l.RemoveAll(delegate (Pending p) { return string.CompareOrdinal(p.Day, cutoff) < 0; });
            if (l.Count != before) WritePending(l);
        }

        // The days that wait to be sent, oldest first, as text for tests.
        public List<string> PendingDays()
        {
            lock (sync)
            {
                List<string> d = new List<string>();
                foreach (Pending p in ReadPending()) d.Add(p.Day);
                return d;
            }
        }

        // ---------- crashes ----------

        // The type of the exception and up to 8 frames of TrackVice. No message, no file paths, no line text.
        public static string CrashText(Exception ex)
        {
            if (ex == null) return null;
            StringBuilder sb = new StringBuilder(Clean(ex.GetType().FullName));
            int n = 0;
            try
            {
                StackFrame[] frames = new StackTrace(ex, false).GetFrames();
                if (frames != null)
                    foreach (StackFrame f in frames)
                    {
                        System.Reflection.MethodBase m = f.GetMethod();
                        if (m == null || m.DeclaringType == null) continue;
                        string type = m.DeclaringType.FullName;
                        if (type == null || !type.StartsWith("TrackVice.", StringComparison.Ordinal)) continue;
                        sb.Append('|').Append(Clean(type.Replace('+', '.') + "." + m.Name));
                        if (++n >= 8) break;
                    }
            }
            catch (Exception) { }
            return sb.ToString();
        }

        static string Clean(string s)
        {
            StringBuilder b = new StringBuilder();
            foreach (char c in s ?? "")
            {
                if (b.Length >= 120) break;
                bool ok = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '.' || c == '_' || c == '<' || c == '>' || c == '`' || c == '$' || c == '-';
                b.Append(ok ? c : '_');
            }
            return b.ToString();
        }

        public void RecordCrash(Exception ex)
        {
            lock (sync)
            {
                if (!IsOn) return;
                string text = CrashText(ex);
                if (text != null) store.Set(CrashKey, text);
                if (dirty) Write();
            }
        }

        // ---------- messages ----------

        UsageEnvironment Environment_()
        {
            UsageEnvironment e = Env != null ? Env() : null;
            return e ?? new UsageEnvironment();
        }

        static List<KeyValuePair<string, int>> Pairs(Dictionary<string, int> c)
        {
            List<KeyValuePair<string, int>> l = new List<KeyValuePair<string, int>>();
            foreach (string name in UsageNames.Counters) { int n; if (c.TryGetValue(name, out n) && n > 0) l.Add(new KeyValuePair<string, int>(name, n)); }
            return l;
        }

        string EnvelopeFor(Pending p, string id, DateTime utc, UsageEnvironment env)
        {
            return UsageJson.Envelope(info, "DailyUsage", utc, id, p.Day, env, null, Pairs(p.Counts));
        }

        string CrashEnvelope(string crash, string id, DateTime utc, UsageEnvironment env)
        {
            string[] parts = crash.Split('|');
            List<KeyValuePair<string, string>> extra = new List<KeyValuePair<string, string>>();
            extra.Add(new KeyValuePair<string, string>("exception", parts[0]));
            string[] frames = new string[parts.Length - 1];
            Array.Copy(parts, 1, frames, 0, frames.Length);
            extra.Add(new KeyValuePair<string, string>("frames", string.Join(",", frames)));
            return UsageJson.Envelope(info, "Crash", utc, id, Today(), env, extra, null);
        }

        // The next message as it will be sent, pretty printed: the oldest day waiting, or else today so far, and a crash if one waits.
        public string Preview(DateTime utc, out string id, out bool today)
        {
            lock (sync)
            {
                EnsureLoaded();
                id = store.Get(IdKey);
                if (string.IsNullOrEmpty(id)) id = SampleId;
                List<Pending> l = ReadPending();
                today = l.Count == 0;
                Pending p;
                if (l.Count > 0) p = l[0];
                else
                {
                    p = new Pending();
                    p.Day = day ?? Today();
                    foreach (KeyValuePair<string, int> kv in counts) p.Counts[kv.Key] = kv.Value;
                }
                UsageEnvironment env = Environment_();
                List<string> all = new List<string>();
                all.Add(EnvelopeFor(p, id, utc, env));
                string crash = store.Get(CrashKey);
                if (!string.IsNullOrEmpty(crash)) all.Add(CrashEnvelope(crash, id, utc, env));
                return UsageJson.Pretty(UsageJson.Array_(all));
            }
        }

        // Sends the days that wait and the crash. True when nothing is left to send.
        public bool SendPending(DateTime utc)
        {
            List<Pending> sent;
            string crash, body;
            lock (sync)
            {
                if (!IsOn || Post == null) return false;
                EnsureLoaded();
                Roll();
                string id = store.Get(IdKey);
                if (string.IsNullOrEmpty(id)) { id = Guid.NewGuid().ToString(); store.Set(IdKey, id); }
                sent = ReadPending();
                crash = store.Get(CrashKey);
                if (sent.Count == 0 && string.IsNullOrEmpty(crash)) return true;
                UsageEnvironment env = Environment_();
                List<string> all = new List<string>();
                foreach (Pending p in sent) all.Add(EnvelopeFor(p, id, utc, env));
                if (!string.IsNullOrEmpty(crash)) all.Add(CrashEnvelope(crash, id, utc, env));
                body = UsageJson.Array_(all);
            }
            bool ok;
            try { ok = Post(info.TrackUrl, body); }
            catch (Exception) { ok = false; }
            if (!ok) return false;
            lock (sync)
            {
                if (!IsOn) return true;
                List<Pending> now = ReadPending();
                foreach (Pending p in sent) now.RemoveAll(delegate (Pending q) { return q.Day == p.Day; });
                WritePending(now);
                if (!string.IsNullOrEmpty(crash) && store.Get(CrashKey) == crash) store.Set(CrashKey, null);
            }
            return true;
        }
    }

    // The words about usage data, so the start page, Settings and the What is sent page say the same.
    public static class UsageText
    {
        public const string Title = "Help shape TrackVice";
        public const string Why = "TrackVice is made by one person. Anonymous usage data shows how many people use it, on which versions and Windows builds, and which features matter most, so new versions go where they help.";
        public const string What = "Once a day TrackVice sends the version, the Windows build, which features you used and how often, how many customers are saved as a range (such as 2-5), the kinds of place they send to (Azure, file share, web server, Intune only), and the type of a crash. Never the name of a customer, device, user, tenant or storage account, never an address, a serial number or a line of a log. Only from the TrackVice window on your PC: the agent on a device sends nothing.";
        public const string Off = "You can turn it off at any time in Settings > Data and privacy.";
        public const string Question = Why + " " + What + " " + Off;
        public const string Setting = "Helps decide what comes next in TrackVice: how many people use it, on which versions and Windows builds, and which features matter most. Nothing that identifies you, a customer or a device.";
        public const string SettingMore = What + " It is off until you turn it on. Administrators can turn it off for everyone with the DWORD DisableUsageData = 1 under HKLM\\SOFTWARE\\Policies\\TrackVice. Show, on the row What is sent, has the exact message.";
        public const string Short = "Usage data is off until you turn it on under Settings > Data and privacy. Then TrackVice sends the version, the Windows build, which features you used and the type of a crash, once a day. Never names, addresses or log text.";
    }
}

namespace TrackVice
{
    using System;

    // Facts about the saved customers, turned into fixed words before they can reach a message.
    public static class UsageFacts
    {
        // The kind of place a customer's devices send to: one of UsageNames.DestinationWords. Never the address itself.
        public static string Destination(string location)
        {
            if (string.IsNullOrEmpty(location)) return "intune";
            if (location.StartsWith("\\\\", StringComparison.Ordinal)) return "share";
            Uri u;
            if (Uri.TryCreate(location, UriKind.Absolute, out u) && u.Host.EndsWith(".blob.core.windows.net", StringComparison.OrdinalIgnoreCase)) return "azure";
            return "web";
        }
    }
}
