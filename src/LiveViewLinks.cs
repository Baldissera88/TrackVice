namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;

    public enum LiveLinkState { Active, Expired, Stopped }

    // A live link made on this PC. Azure keeps policies, not links, so TrackVice keeps the list of what it handed out.
    public sealed class LiveLink
    {
        public string Id = "", Scope = "device", Did, Sid, Device, Slot, Policy = "", Note = "", Link = "";
        public DateTime CreatedUtc, ExpiresUtc;
        public bool Old;
        // What to tell about the page when the link was made. Not kept.
        public string PageWarning;

        public bool IsDevice
        {
            get { return Scope == "device"; }
        }

        // Active while its policy is on the container and it has not expired; policies: the names on the container now,
        // or null when they are not known (then only the time counts).
        public LiveLinkState StateAt(DateTime nowUtc, ICollection<string> policies)
        {
            if (policies != null && !policies.Contains(Policy)) return LiveLinkState.Stopped;
            return ExpiresUtc > nowUtc ? LiveLinkState.Active : LiveLinkState.Expired;
        }

        // When it stopped being active, for forgetting it 30 days later: its expiry, or when it was seen stopped.
        public DateTime? EndedUtc;

        public string ScopeText
        {
            get { return IsDevice ? (Device ?? "Device") : "All devices · slot " + (Slot ?? "a").ToUpperInvariant(); }
        }
    }

    // The links of one customer, kept encrypted for this Windows user with the other secrets.
    public sealed class LiveViewLinks
    {
        public readonly List<LiveLink> Links = new List<LiveLink>();
        // The highest policy number this PC used per family, so a name removed by hand is never used again.
        public readonly Dictionary<string, int> Generations = new Dictionary<string, int>(StringComparer.Ordinal);
        public const int MaxLinks = 500;

        public static string SecretName(string customer)
        {
            return "LiveLinks." + (customer ?? "").Trim();
        }

        public static LiveViewLinks Load(ISecretStore s, string customer)
        {
            string v = null;
            try { v = s.Load(SecretName(customer)); }
            catch (Exception) { v = null; }
            return Parse(v);
        }

        public void Save(ISecretStore s, string customer)
        {
            s.Save(SecretName(customer), ToJson());
        }

        public string ToJson()
        {
            LiveJson j = new LiveJson();
            j.Open().Key("gen").Open();
            foreach (KeyValuePair<string, int> kv in Generations) j.Prop(kv.Key, (long)kv.Value);
            j.Close().Key("links").OpenList();
            foreach (LiveLink l in Links)
            {
                j.Open().Prop("id", l.Id).Prop("scope", l.Scope).Prop("did", l.Did).Prop("sid", l.Sid).Prop("device", l.Device).Prop("slot", l.Slot)
                    .Prop("policy", l.Policy).Prop("created", LiveViewSettings.Time(l.CreatedUtc)).Prop("expires", LiveViewSettings.Time(l.ExpiresUtc))
                    .Prop("ended", l.EndedUtc.HasValue ? LiveViewSettings.Time(l.EndedUtc.Value) : null)
                    .Prop("note", l.Note).Prop("old", l.Old).Prop("link", l.Link).Close();
            }
            j.CloseList().Close();
            return j.ToString();
        }

        public static LiveViewLinks Parse(string json)
        {
            LiveViewLinks r = new LiveViewLinks();
            if (string.IsNullOrEmpty(json)) return r;
            Dictionary<string, object> d = ImeJson.Parse(json) as Dictionary<string, object>;
            if (d == null) return r;
            Dictionary<string, object> gen = ImeJson.Get(d, "gen") as Dictionary<string, object>;
            if (gen != null)
                foreach (KeyValuePair<string, object> kv in gen)
                {
                    long? n = ImeJson.Long(kv.Value);
                    if (n.HasValue && n.Value > 0 && n.Value <= CustomerAccess.MaxGeneration) r.Generations[kv.Key] = (int)n.Value;
                }
            List<object> links = ImeJson.Get(d, "links") as List<object>;
            if (links != null)
                foreach (object o in links)
                {
                    Dictionary<string, object> x = o as Dictionary<string, object>;
                    if (x == null || r.Links.Count >= MaxLinks) continue;
                    LiveLink l = new LiveLink();
                    l.Id = Str(x, "id") ?? "";
                    l.Scope = Str(x, "scope") == "customer" ? "customer" : "device";
                    l.Did = Str(x, "did");
                    l.Sid = Str(x, "sid");
                    l.Device = Str(x, "device");
                    l.Slot = Str(x, "slot");
                    l.Policy = Str(x, "policy") ?? "";
                    l.Note = Str(x, "note") ?? "";
                    l.Link = Str(x, "link") ?? "";
                    l.Old = ImeJson.Get(x, "old") is bool && (bool)ImeJson.Get(x, "old");
                    DateTime t;
                    if (LiveViewLink.TryTime(Str(x, "created"), out t)) l.CreatedUtc = t;
                    if (LiveViewLink.TryTime(Str(x, "expires"), out t)) l.ExpiresUtc = t;
                    if (LiveViewLink.TryTime(Str(x, "ended"), out t)) l.EndedUtc = t;
                    if (LiveViewContract.LinkId.IsMatch(l.Id)) r.Links.Add(l);
                }
            return r;
        }

        static string Str(Dictionary<string, object> d, string k)
        {
            return ImeJson.Get(d, k) as string;
        }

        public void Seen(string policy)
        {
            foreach (PolicyFamily f in new PolicyFamily[] { LiveViewAccess.Up, LiveViewAccess.Dev, LiveViewAccess.CustA, LiveViewAccess.CustB, LiveViewAccess.Page })
            {
                int g = f.Generation(policy);
                if (g <= 0) continue;
                int have;
                if (!Generations.TryGetValue(f.Base, out have) || g > have) Generations[f.Base] = g;
            }
        }

        public void Seen(LiveViewPolicies p)
        {
            if (p == null) return;
            foreach (string n in new string[] { p.Up, p.Dev, p.CustA, p.CustB, p.Page }) if (n != null) Seen(n);
        }

        public void Add(LiveLink l)
        {
            Links.RemoveAll(delegate (LiveLink x) { return x.Id == l.Id; });
            Links.Insert(0, l);
            if (Links.Count > MaxLinks) Links.RemoveRange(MaxLinks, Links.Count - MaxLinks);
            Seen(l.Policy);
        }

        public List<LiveLink> Active(DateTime nowUtc, ICollection<string> policies)
        {
            return Links.FindAll(delegate (LiveLink l) { return l.StateAt(nowUtc, policies) == LiveLinkState.Active; });
        }

        // The active links of one device, newest first.
        public List<LiveLink> ForDevice(string did, DateTime nowUtc, ICollection<string> policies)
        {
            return Links.FindAll(delegate (LiveLink l) { return l.IsDevice && l.Did == did && l.StateAt(nowUtc, policies) == LiveLinkState.Active; });
        }

        // The customer link in a slot that still works, or null.
        public LiveLink Slot(string slot, DateTime nowUtc, ICollection<string> policies)
        {
            foreach (LiveLink l in Links) if (!l.IsDevice && l.Slot == slot && l.StateAt(nowUtc, policies) == LiveLinkState.Active) return l;
            return null;
        }

        // Notes when each link ended, and forgets those that ended more than 30 days ago.
        public int Clean(DateTime nowUtc, ICollection<string> policies)
        {
            foreach (LiveLink l in Links)
            {
                LiveLinkState st = l.StateAt(nowUtc, policies);
                if (st == LiveLinkState.Active) { l.EndedUtc = null; continue; }
                if (!l.EndedUtc.HasValue) l.EndedUtc = st == LiveLinkState.Expired ? l.ExpiresUtc : nowUtc;
            }
            return Links.RemoveAll(delegate (LiveLink l) { return l.EndedUtc.HasValue && nowUtc - l.EndedUtc.Value > TimeSpan.FromDays(LiveViewContract.ForgetDays); });
        }

        // After Stop all device links: the device links the person ticked get the same ID and the same end, signed with
        // the new policy. sign: makes the q of a device link for (did, expiry). pageUrl: the page address.
        public List<LiveLink> Reissue(IEnumerable<string> ids, string newPolicy, string pageUrl, Func<string, DateTime, string> sign, DateTime nowUtc)
        {
            return Reissue(ids, newPolicy, pageUrl, sign, null, nowUtc);
        }

        // namesSign: the names.json signature for a new query, or null when trackvice-web has no reader for it.
        public List<LiveLink> Reissue(IEnumerable<string> ids, string newPolicy, string pageUrl, Func<string, DateTime, string> sign, Func<string, string> namesSign, DateTime nowUtc)
        {
            List<LiveLink> done = new List<LiveLink>();
            foreach (LiveLink l in Links)
            {
                if (!l.IsDevice || l.ExpiresUtc <= nowUtc) continue;
                bool want = false;
                foreach (string id in ids) if (id == l.Id) want = true;
                if (!want) continue;
                LiveViewFragment f = new LiveViewFragment();
                f.Scope = "d";
                f.Id = l.Id;
                f.Blob = LiveViewContract.BlobOf(l.Did);
                f.Query = sign(l.Did, l.ExpiresUtc);
                LiveViewFragment old;
                string why;
                old = LiveViewLink.Decode(l.Link, out why);
                f.View = old != null ? old.View : "s";
                f.Old = l.Old;
                if (namesSign != null) f.NamesSig = namesSign(f.Query);
                l.Policy = newPolicy;
                l.Link = LiveViewLink.Compose(pageUrl, LiveViewLink.Fragment(f));
                l.EndedUtc = null;
                done.Add(l);
            }
            Seen(newPolicy);
            return done;
        }

        public static string ShortDate(DateTime utc)
        {
            return utc.ToLocalTime().ToString("d MMM", CultureInfo.InvariantCulture);
        }

        public static string ShortTime(DateTime utc)
        {
            return utc.ToLocalTime().ToString("d MMM, HH:mm", CultureInfo.InvariantCulture);
        }
    }
}
