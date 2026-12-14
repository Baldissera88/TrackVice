namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Text.RegularExpressions;

    // What one read of names from Intune for agent sessions found, by item key: script:<id>, remediation:<id> and
    // intune:<id> (apps). Kinds that could not be read are in Problems, and those Intune refused (403) in Refused.
    public sealed class AgentNameRead
    {
        public readonly Dictionary<string, string> ByKey = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public readonly List<string> Problems = new List<string>();
        public readonly List<string> Refused = new List<string>();
    }

    // A device that the TrackVice agent reads knows its platform scripts and remediations, and some apps, by ID only.
    // When the window has an Intune sign-in for the customer that already has the permission, their names are read
    // from Intune in the background, without asking for another sign-in. Names are text from the tenant: they are
    // cleaned and capped, and only replace a name that is the ID or the label made from it. The ID stays in the details.
    public static class AgentNames
    {
        public const string Scripts = "script", Remediations = "remediation", Apps = "app";
        static readonly Regex Space = new Regex(@"\s+", RegexOptions.Compiled);
        public const int MaxNames = 5000;
        public const int MaxName = 200;
        // Names are read again after this long, and a kind Intune refused is not asked again before it.
        public static readonly TimeSpan Fresh = TimeSpan.FromHours(12);
        // An ID without a name asks again after this long, at most.
        public static readonly TimeSpan Retry = TimeSpan.FromMinutes(15);

        // What a sign-in with these scopes can read without asking for more: script and remediation names with
        // DeviceManagementScripts.Read.All, app names with DeviceManagementApps.Read.All. Never configuration profiles.
        public static LookupChoice Possible(string scopes)
        {
            LookupChoice c = new LookupChoice();
            string s = " " + (scopes ?? "") + " ";
            bool scripts = Has(s, GraphClient.ScriptScope) || Has(s, IntuneScripts.ScriptScope);
            c.Scripts = scripts;
            c.Remediations = scripts;
            c.Apps = Has(s, LookupChoice.AppScope);
            return c;
        }

        static bool Has(string scopes, string scope)
        {
            return scopes.IndexOf(" " + scope + " ", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public static string KeyOf(string kind, string id)
        {
            string g = (id ?? "").Trim().Trim('{', '}').ToLowerInvariant();
            if (kind == Scripts) return MdmWatch.ScriptKey(g);
            if (kind == Remediations) return RemediationKeys.Key(g);
            return IntuneKeys.App(g);
        }

        // The kind and the ID of an item key this class makes, or null.
        public static string IdOf(string key, out string kind)
        {
            kind = null;
            string k = key ?? "";
            string[] prefixes = { "script:", "remediation:", "intune:" };
            string[] kinds = { Scripts, Remediations, Apps };
            for (int i = 0; i < prefixes.Length; i++)
            {
                if (!k.StartsWith(prefixes[i], StringComparison.Ordinal)) continue;
                string id = k.Substring(prefixes[i].Length);
                if (!GraphClient.IsGuid(id) || id.Length != 36) return null;
                kind = kinds[i];
                return id;
            }
            return null;
        }

        // A name from the tenant as plain text: one line, no control or hidden characters, capped. Null when nothing is left.
        public static string Clean(string name)
        {
            if (name == null) return null;
            string t = Txt.Clean(Space.Replace(name.Length > 4096 ? name.Substring(0, 4096) : name, " "), MaxName, false);
            t = Space.Replace(t ?? "", " ").Trim();
            return t.Length == 0 ? null : t;
        }

        // Reads the names this choice allows, one kind at a time: a kind that fails (403 or anything else) is left out
        // and the others still come.
        public static AgentNameRead Read(IGraph g, LookupChoice c)
        {
            AgentNameRead r = new AgentNameRead();
            if (c == null) return r;
            if (c.Scripts) One(g, r, Scripts, IntuneNames.ScriptsUrl, "Script names", GraphClient.ScriptScope);
            if (c.Remediations) One(g, r, Remediations, IntuneLookup.RemediationsUrl, "Remediation names", GraphClient.ScriptScope);
            if (c.Apps) One(g, r, Apps, IntuneLookup.AppsUrl, "App names", LookupChoice.AppScope);
            return r;
        }

        static void One(IGraph g, AgentNameRead r, string kind, string url, string what, string scope)
        {
            Dictionary<string, string> found;
            try { found = IntuneLookup.Names(g, url); }
            catch (Exception ex)
            {
                GraphException ge = ex as GraphException;
                if (ge != null && ge.Status == 403) r.Refused.Add(kind);
                r.Problems.Add(IntuneLookup.Problem(what, scope, ex));
                return;
            }
            foreach (KeyValuePair<string, string> kv in found)
            {
                if (r.ByKey.Count >= MaxNames) break;
                if (!GraphClient.IsGuid(kv.Key) || kv.Key.Trim('{', '}').Length != 36) continue;
                string n = Clean(kv.Value);
                if (n != null) r.ByKey[KeyOf(kind, kv.Key)] = n;
            }
        }

        // ID to name, for Tracker.AddNames: it puts a name only on an item whose name is the ID or the label made from it.
        public static Dictionary<string, string> ById(Dictionary<string, string> byKey)
        {
            Dictionary<string, string> d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (byKey == null) return d;
            foreach (KeyValuePair<string, string> kv in byKey)
            {
                string kind;
                string id = IdOf(kv.Key, out kind);
                string n = Clean(kv.Value);
                if (id != null && n != null) d[id] = n;
            }
            return d;
        }

        // The customer key of an agent session: the customer it was opened for, or Default as IntuneKey has it.
        public static string SessionCustomer(string watched)
        {
            return string.IsNullOrEmpty(watched) || watched.Trim().Length == 0 ? "Default" : watched.Trim();
        }

        // True when two customer keys are the same customer, as the caches key them.
        public static bool SameCustomer(string a, string b)
        {
            return string.Equals(SessionCustomer(a), SessionCustomer(b), StringComparison.OrdinalIgnoreCase);
        }

        // True when names are worth reading now: never read, read longer ago than Fresh, or the session shows an ID
        // without a name and the last try is longer ago than Retry.
        public static bool Due(DateTime nowUtc, DateTime readUtc, DateTime triedUtc, bool unknown)
        {
            if (nowUtc - triedUtc < Retry) return false;
            if (readUtc == DateTime.MinValue || nowUtc - readUtc >= Fresh) return true;
            return unknown;
        }

        // True when the session has an item that still shows only an ID these names do not cover.
        public static bool Unknown(Session s, Dictionary<string, string> byKey)
        {
            if (s == null) return false;
            Dictionary<string, string> ids = ById(byKey);
            return NameCache.Unknown(s, ids).Count > 0;
        }
    }

    // The names read for agent sessions, per customer (and so per tenant), in memory and in a file next to the other
    // names TrackVice keeps (%LOCALAPPDATA%\TrackVice\Names), so they are there at once the next time.
    public sealed class AgentNameCache
    {
        sealed class Entry
        {
            public Dictionary<string, string> Names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            public DateTime ReadUtc = DateTime.MinValue, TriedUtc = DateTime.MinValue;
            public bool Busy;
            public readonly Dictionary<string, DateTime> Refused = new Dictionary<string, DateTime>(StringComparer.Ordinal);
        }

        readonly NameCache disk;
        readonly Dictionary<string, Entry> mem = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
        readonly object gate = new object();

        public AgentNameCache(string folder)
        {
            disk = new NameCache(folder);
        }

        // The name of the file for a customer, apart from the names Names from Intune keeps.
        public static string FileKey(string customer)
        {
            return (string.IsNullOrEmpty(customer) ? "Default" : customer.Trim()) + " agent names";
        }

        Entry Of(string customer)
        {
            string k = FileKey(customer);
            Entry e;
            if (mem.TryGetValue(k, out e)) return e;
            e = new Entry();
            DateTime read;
            Dictionary<string, string> kept = disk.Load(k, out read);
            foreach (KeyValuePair<string, string> kv in kept)
            {
                string kind;
                string n = AgentNames.Clean(kv.Value);
                if (AgentNames.IdOf(kv.Key, out kind) != null && n != null && e.Names.Count < AgentNames.MaxNames) e.Names[kv.Key] = n;
            }
            e.ReadUtc = e.Names.Count > 0 ? read : DateTime.MinValue;
            mem[k] = e;
            return e;
        }

        // The names kept for the customer, by item key. A copy.
        public Dictionary<string, string> Get(string customer)
        {
            lock (gate) return new Dictionary<string, string>(Of(customer).Names, StringComparer.OrdinalIgnoreCase);
        }

        public DateTime ReadUtc(string customer)
        {
            lock (gate) return Of(customer).ReadUtc;
        }

        // What may be read now for the customer, or null when nothing is due. A choice that is returned marks a read
        // as started; Store or Failed ends it.
        public LookupChoice Start(string customer, LookupChoice possible, Session s, DateTime nowUtc)
        {
            if (possible == null || !possible.Any) return null;
            lock (gate)
            {
                Entry e = Of(customer);
                // Cheap checks first: this runs each time the window draws the session.
                if (e.Busy || nowUtc - e.TriedUtc < AgentNames.Retry) return null;
                if (!AgentNames.Due(nowUtc, e.ReadUtc, e.TriedUtc, AgentNames.Unknown(s, e.Names))) return null;
                LookupChoice c = new LookupChoice();
                c.Scripts = possible.Scripts && !Refused(e, AgentNames.Scripts, nowUtc);
                c.Remediations = possible.Remediations && !Refused(e, AgentNames.Remediations, nowUtc);
                c.Apps = possible.Apps && !Refused(e, AgentNames.Apps, nowUtc);
                if (!c.Any) return null;
                e.Busy = true;
                e.TriedUtc = nowUtc;
                return c;
            }
        }

        static bool Refused(Entry e, string kind, DateTime nowUtc)
        {
            DateTime t;
            return e.Refused.TryGetValue(kind, out t) && nowUtc - t < AgentNames.Fresh;
        }

        // Keeps what a read found. Returns the names that are new or changed, by item key.
        public Dictionary<string, string> Store(string customer, AgentNameRead r, DateTime nowUtc)
        {
            Dictionary<string, string> changed = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            lock (gate)
            {
                Entry e = Of(customer);
                // A read that was not started on this entry, or whose customer was forgotten meanwhile (Sign out,
                // Offboard, Delete kept names): dropped, so it never writes the file again.
                if (!e.Busy) return changed;
                e.Busy = false;
                if (r == null) return changed;
                foreach (string kind in r.Refused) e.Refused[kind] = nowUtc;
                foreach (KeyValuePair<string, string> kv in r.ByKey)
                {
                    string kind;
                    string n = AgentNames.Clean(kv.Value);
                    if (n == null || AgentNames.IdOf(kv.Key, out kind) == null) continue;
                    string old;
                    if (e.Names.TryGetValue(kv.Key, out old) && old == n) continue;
                    if (old == null && e.Names.Count >= AgentNames.MaxNames) continue;
                    e.Names[kv.Key] = n;
                    changed[kv.Key] = n;
                }
                if (r.ByKey.Count > 0 || r.Problems.Count == 0) e.ReadUtc = nowUtc;
                if (r.ByKey.Count > 0) disk.Save(FileKey(customer), e.Names, e.ReadUtc);
            }
            return changed;
        }

        public void Failed(string customer)
        {
            lock (gate) Of(customer).Busy = false;
        }

        // Sign out or Offboard: the names of the customer go, from memory and from the file.
        public void Forget(string customer)
        {
            lock (gate)
            {
                mem.Remove(FileKey(customer));
                disk.Delete(FileKey(customer));
            }
        }

        public void Clear()
        {
            lock (gate) mem.Clear();
        }
    }
}
