namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Text;

    // One kind of TrackVice Live policy: live-dev-1, live-dev-2 ... A stopped name is never used again, so a link signed
    // with it long ago cannot come back to life.
    public sealed class PolicyFamily
    {
        public readonly string Base, Permission;
        // Holds an Expiry: the page policy. The live policies hold only the permission.
        public readonly int ExpiryYears;

        public PolicyFamily(string baseName, string permission, int expiryYears)
        {
            Base = baseName;
            Permission = permission;
            ExpiryYears = expiryYears;
        }

        // n for base-n (1 to MaxGeneration, no leading zero), 0 for any other name.
        public int Generation(string id)
        {
            if (id == null || !id.StartsWith(Base + "-", StringComparison.Ordinal)) return 0;
            string n = id.Substring(Base.Length + 1);
            if (n.Length == 0 || n.Length > 7 || n[0] == '0') return 0;
            foreach (char c in n) if (c < '0' || c > '9') return 0;
            int g = int.Parse(n, CultureInfo.InvariantCulture);
            return g <= CustomerAccess.MaxGeneration ? g : 0;
        }

        public string Name(int gen)
        {
            return Base + "-" + gen.ToString(CultureInfo.InvariantCulture);
        }

        // The policy of this family in the list, or null.
        public AccessPolicy Find(List<AccessPolicy> l)
        {
            AccessPolicy best = null;
            foreach (AccessPolicy p in l) if (Generation(p.Id) > 0 && (best == null || Generation(p.Id) > Generation(best.Id))) best = p;
            return best;
        }

        public int Highest(List<AccessPolicy> l)
        {
            int g = 0;
            foreach (AccessPolicy p in l) g = Math.Max(g, Generation(p.Id));
            return g;
        }

        public AccessPolicy Make(int gen, DateTime nowUtc)
        {
            AccessPolicy p = new AccessPolicy();
            p.Id = Name(gen);
            p.Permission = Permission;
            if (ExpiryYears > 0) p.Expiry = SasLinks.Time(LiveViewSettings.Whole(nowUtc).AddYears(ExpiryYears));
            return p;
        }

        // The list with this family's policy replaced by the next generation, or added at generation 1 (or the one after
        // known, the highest this PC has seen, so a name removed by hand is not used again).
        public List<AccessPolicy> Next(List<AccessPolicy> have, DateTime nowUtc, int known, out string name)
        {
            List<AccessPolicy> l = new List<AccessPolicy>();
            int gen = known;
            foreach (AccessPolicy p in have)
            {
                int g = Generation(p.Id);
                if (g > 0) gen = Math.Max(gen, g);
                else l.Add(p);
            }
            gen = CustomerAccess.Next(gen);
            AccessPolicy n = Make(gen, nowUtc);
            name = n.Id;
            l.Add(n);
            return l;
        }

        // The list with this family's policy kept, or made at generation 1 when it has none.
        public List<AccessPolicy> Ensure(List<AccessPolicy> have, DateTime nowUtc, int known, out string name)
        {
            AccessPolicy p = Find(have);
            if (p != null)
            {
                name = p.Id;
                List<AccessPolicy> keep = new List<AccessPolicy>();
                foreach (AccessPolicy x in have) if (Generation(x.Id) == 0 || x == p) keep.Add(x);
                return keep;
            }
            return Next(have, nowUtc, known, out name);
        }
    }

    // The access policies of one container as read, with the time they were last changed for a conditional write.
    public sealed class AclRead
    {
        public List<AccessPolicy> Policies = new List<AccessPolicy>();
        public string LastModified;
    }

    // The account and key of a customer's storage while TrackVice signs or changes something. The key is only in memory.
    public sealed class LiveViewAccount
    {
        public string Name = "", BlobEndpoint = "", Key = "", Id = "";
        // The names TrackVice read from Intune for this customer (item key to name), for names.json. Null writes none.
        public Dictionary<string, string> Names;
        // Given the new write link for names.json each time it is written with the key, so the window can keep it.
        public Action<string> KeepNamesLink;

        public OwnStorage Own()
        {
            OwnStorage o = new OwnStorage();
            o.Account = Name;
            o.BlobEndpoint = BlobEndpoint;
            o.Key = Key;
            return o;
        }
    }

    // The current policy names on trackvice-live and trackvice-web.
    public sealed class LiveViewPolicies
    {
        public string Up, Dev, CustA, CustB, Page;
        public readonly List<string> Foreign = new List<string>();
        public readonly List<string> WebForeign = new List<string>();
        public bool LiveContainer = true, WebContainer = true;

        public bool Complete
        {
            get { return Up != null && Dev != null && CustA != null && CustB != null && Page != null; }
        }

        // The live policy names, for the state of the links made on this PC.
        public List<string> Names()
        {
            List<string> l = new List<string>();
            foreach (string n in new string[] { Up, Dev, CustA, CustB }) if (n != null) l.Add(n);
            return l;
        }
    }

    // The stored access policies of TrackVice Live. Every change reads all policies of the container, changes TrackVice's
    // and keeps the others as they are, and writes them back only if nobody changed them in between.
    public static class LiveViewAccess
    {
        public static readonly PolicyFamily Up = new PolicyFamily(LiveViewContract.Up, LiveViewContract.UpPerms, 0);
        public static readonly PolicyFamily Dev = new PolicyFamily(LiveViewContract.Dev, LiveViewContract.DevPerms, 0);
        public static readonly PolicyFamily CustA = new PolicyFamily(LiveViewContract.CustA, LiveViewContract.CustPerms, 0);
        public static readonly PolicyFamily CustB = new PolicyFamily(LiveViewContract.CustB, LiveViewContract.CustPerms, 0);
        public static readonly PolicyFamily Page = new PolicyFamily(LiveViewContract.Page, LiveViewContract.PagePerms, LiveViewContract.PageYears);
        public static readonly PolicyFamily[] Live = { Up, Dev, CustA, CustB };

        public const string Changed = "The access policies changed meanwhile. Try again.";

        // Only for the tests against the storage emulator on this PC: its address is not an Azure blob address.
        public static bool AllowLocalEndpoint;

        public static void RequireEndpoint(OwnStorage own)
        {
            if (AllowLocalEndpoint && own != null && (own.BlobEndpoint ?? "").StartsWith("https://127.0.0.1:", StringComparison.Ordinal)) return;
            StorageTrust.RequireEndpoint(own);
        }

        static string AclUrl(OwnStorage own, string container)
        {
            RequireEndpoint(own);
            return own.BlobEndpoint.TrimEnd('/') + "/" + container + "?restype=container&comp=acl";
        }

        public static bool IsLive(string id)
        {
            foreach (PolicyFamily f in Live) if (f.Generation(id) > 0) return true;
            return false;
        }

        public static AclRead Read(IWeb web, OwnStorage own, string container, DateTime nowUtc)
        {
            WebCall c = new WebCall();
            c.Url = AclUrl(own, container);
            SharedKey.Sign(c, own.Account, own.Key, nowUtc);
            WebReply r = web.Send(c);
            if (r.Status == 404) throw new SetupException("The container " + container + " is not in " + own.Account + ". Turn on live view again.", 404, r.Header("x-ms-error-code"));
            if (r.Status != 200) throw Fail(r, own, container, "read the access policies");
            AclRead a = new AclRead();
            try { a.Policies = ContainerAcl.Parse(r.Text); }
            catch (System.Xml.XmlException) { throw new SetupException("The access policies of the container " + container + " could not be read."); }
            a.LastModified = r.Header("Last-Modified");
            return a;
        }

        static SetupException Fail(WebReply r, OwnStorage own, string container, string doing)
        {
            string code = r.Header("x-ms-error-code") ?? "";
            string tail = " (HTTP " + r.Status + (code.Length > 0 ? ", " + code : "") + ").";
            if (r.Status == 403) return new SetupException("The storage account " + own.Account + " refused the account key" + tail + " The storage firewall may not let this PC in, or the key was rotated: sign in again.", 403, code);
            return new SetupException("Could not " + doing + " of the container " + container + tail, r.Status, code);
        }

        // Writes the whole list, only when it is as it was read. More than 5 is refused before anything is written.
        public static void Write(IWeb web, OwnStorage own, string container, List<AccessPolicy> list, string lastModified, List<AccessPolicy> before, DateTime nowUtc)
        {
            if (list.Count > ContainerAcl.Max)
            {
                List<string> foreign = new List<string>();
                foreach (AccessPolicy p in list) if (!IsLive(p.Id) && Page.Generation(p.Id) == 0) foreign.Add(p.Id);
                throw new SetupException("The container " + container + " has " + foreign.Count + " access policies that TrackVice did not make (" + string.Join(", ", foreign.ToArray()) + "). Azure allows " + ContainerAcl.Max + " in all, and TrackVice needs " + (list.Count - foreign.Count) + ". Remove some in the Azure portal.");
            }
            WebCall c = new WebCall();
            c.Method = "PUT";
            c.Url = AclUrl(own, container);
            if (list.Count > 0)
            {
                c.ContentType = "application/xml";
                c.Body = new UTF8Encoding(false).GetBytes(ContainerAcl.Xml(list));
            }
            if (!string.IsNullOrEmpty(lastModified)) c.Headers["If-Unmodified-Since"] = lastModified;
            SharedKey.Sign(c, own.Account, own.Key, nowUtc);
            WebReply r = web.Send(c);
            if (r.Status == 412) throw new SetupException(Changed, 412, r.Header("x-ms-error-code"));
            if (r.Status < 200 || r.Status > 299) throw Fail(r, own, container, "set the access policies");
        }

        // The names in use, read only.
        public static LiveViewPolicies Policies(IWeb web, OwnStorage own, DateTime nowUtc)
        {
            LiveViewPolicies p = new LiveViewPolicies();
            List<AccessPolicy> live = null, page = null;
            try { live = Read(web, own, LiveViewContract.LiveContainer, nowUtc).Policies; }
            catch (SetupException ex) { if (ex.Status != 404) throw; p.LiveContainer = false; }
            try { page = Read(web, own, LiveViewContract.WebContainer, nowUtc).Policies; }
            catch (SetupException ex) { if (ex.Status != 404) throw; p.WebContainer = false; }
            if (live != null)
            {
                AccessPolicy x;
                x = Up.Find(live); p.Up = x == null ? null : x.Id;
                x = Dev.Find(live); p.Dev = x == null ? null : x.Id;
                x = CustA.Find(live); p.CustA = x == null ? null : x.Id;
                x = CustB.Find(live); p.CustB = x == null ? null : x.Id;
                foreach (AccessPolicy a in live) if (!IsLive(a.Id)) p.Foreign.Add(a.Id);
            }
            if (page != null)
            {
                AccessPolicy x = Page.Find(page);
                p.Page = x == null ? null : x.Id;
                foreach (AccessPolicy a in page) if (Page.Generation(a.Id) == 0 && !IsLive(a.Id)) p.WebForeign.Add(a.Id);
            }
            return p;
        }

        // Read, change with f, write back if unchanged. Returns the names f chose.
        static T Change<T>(IWeb web, OwnStorage own, string container, DateTime nowUtc, Func<List<AccessPolicy>, KeyValuePair<List<AccessPolicy>, T>> f)
        {
            AclRead a = Read(web, own, container, nowUtc);
            KeyValuePair<List<AccessPolicy>, T> next = f(a.Policies);
            if (Same(a.Policies, next.Key)) return next.Value;
            Write(web, own, container, next.Key, a.LastModified, a.Policies, nowUtc);
            // If-Unmodified-Since has a resolution of one second: two PCs within the same second both pass it. The
            // policies read back must be the ones written, else someone changed them at the same moment.
            AclRead back = Read(web, own, container, nowUtc);
            if (!Equal(back.Policies, next.Key)) throw new SetupException(Changed, 412, "ConditionNotMet");
            return next.Value;
        }

        // The same policies, with the times compared as times (Azure writes them with fractions of a second).
        public static bool Equal(List<AccessPolicy> a, List<AccessPolicy> b)
        {
            if (a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++)
            {
                AccessPolicy x = a[i], y = null;
                foreach (AccessPolicy z in b) if (z.Id == x.Id) y = z;
                if (y == null || x.Permission != y.Permission || !SameTime(x.Start, y.Start) || !SameTime(x.Expiry, y.Expiry)) return false;
            }
            return true;
        }

        static bool SameTime(string a, string b)
        {
            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return string.IsNullOrEmpty(a) && string.IsNullOrEmpty(b);
            DateTime x, y;
            if (DateTime.TryParse(a, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out x)
                && DateTime.TryParse(b, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out y))
                return Math.Abs((x - y).TotalSeconds) < 1;
            return a == b;
        }

        // ---- the generations used, kept with the container ----

        // trackvice-live keeps the highest number used per family in its metadata (tvgen_live_dev ...), so a name is never
        // used again on this account, also after Turn off removed the policies and from another PC.
        public const string GenMeta = "tvgen_";
        static readonly Random rnd = new Random();

        static string MetaName(PolicyFamily f)
        {
            return GenMeta + f.Base.Replace('-', '_');
        }

        static string MetaUrl(OwnStorage own)
        {
            RequireEndpoint(own);
            return own.BlobEndpoint.TrimEnd('/') + "/" + LiveViewContract.LiveContainer + "?restype=container&comp=metadata";
        }

        // The container's metadata, names without x-ms-meta-. Null when there is none of TrackVice's (or no container).
        public static Dictionary<string, string> Metadata(IWeb web, OwnStorage own, DateTime nowUtc)
        {
            WebCall c = new WebCall();
            c.Url = MetaUrl(own);
            SharedKey.Sign(c, own.Account, own.Key, nowUtc);
            WebReply r = web.Send(c);
            if (r.Status == 404) return null;
            if (r.Status != 200) throw Fail(r, own, LiveViewContract.LiveContainer, "read the metadata");
            Dictionary<string, string> m = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<string, string> h in r.Headers)
                if (h.Key.StartsWith("x-ms-meta-", StringComparison.OrdinalIgnoreCase)) m[h.Key.Substring(10).ToLowerInvariant()] = h.Value;
            return m;
        }

        // The highest numbers used: what this PC knows, the container says, and the policies there have. When the
        // container has no record and is not new, numbers start at a random point, far from any used before.
        public static Dictionary<string, int> Generations(IWeb web, OwnStorage own, DateTime nowUtc, IDictionary<string, int> known, bool fresh)
        {
            Dictionary<string, int> g = new Dictionary<string, int>(StringComparer.Ordinal);
            Dictionary<string, string> m = null;
            try { m = Metadata(web, own, nowUtc); }
            catch (SetupException) { m = null; }
            bool recorded = false;
            foreach (PolicyFamily f in new PolicyFamily[] { Up, Dev, CustA, CustB, Page })
            {
                int n = Known(known, f);
                string v;
                int x;
                if (m != null && m.TryGetValue(MetaName(f), out v) && int.TryParse(v, NumberStyles.None, CultureInfo.InvariantCulture, out x) && x > 0 && x <= CustomerAccess.MaxGeneration)
                {
                    recorded = true;
                    n = Math.Max(n, x);
                }
                g[f.Base] = n;
            }
            if (!recorded && !fresh)
            {
                // No record: a family that has no policy now may have had one before. Its numbers start far away.
                LiveViewPolicies now = null;
                try { now = Policies(web, own, nowUtc); }
                catch (SetupException) { now = null; }
                foreach (PolicyFamily f in new PolicyFamily[] { Up, Dev, CustA, CustB, Page })
                {
                    string have = now == null ? null : f == Up ? now.Up : f == Dev ? now.Dev : f == CustA ? now.CustA : f == CustB ? now.CustB : now.Page;
                    if (g[f.Base] == 0 && have == null) g[f.Base] = rnd.Next(1000, CustomerAccess.MaxGeneration / 2);
                }
            }
            return g;
        }

        // Records the numbers of these names in the container's metadata, keeping the other metadata as it is.
        public static void Remember(IWeb web, OwnStorage own, DateTime nowUtc, params string[] names)
        {
            Dictionary<string, string> m = Metadata(web, own, nowUtc);
            if (m == null) return;
            bool changed = false;
            foreach (string n in names)
                foreach (PolicyFamily f in new PolicyFamily[] { Up, Dev, CustA, CustB, Page })
                {
                    int g = f.Generation(n);
                    if (g <= 0) continue;
                    string v;
                    int have;
                    if (m.TryGetValue(MetaName(f), out v) && int.TryParse(v, NumberStyles.None, CultureInfo.InvariantCulture, out have) && have >= g) continue;
                    m[MetaName(f)] = g.ToString(CultureInfo.InvariantCulture);
                    changed = true;
                }
            if (!changed) return;
            WebCall c = new WebCall();
            c.Method = "PUT";
            c.Url = MetaUrl(own);
            foreach (KeyValuePair<string, string> kv in m) c.Headers["x-ms-meta-" + kv.Key] = kv.Value;
            SharedKey.Sign(c, own.Account, own.Key, nowUtc);
            WebReply r = web.Send(c);
            if (r.Status != 200 && r.Status != 201) throw Fail(r, own, LiveViewContract.LiveContainer, "write the metadata");
        }

        static bool Same(List<AccessPolicy> a, List<AccessPolicy> b)
        {
            return ContainerAcl.Xml(a) == ContainerAcl.Xml(b);
        }

        // Setup: the four live policies on trackvice-live and the page policy on trackvice-web; those there already are
        // kept, so turning live view on again does not stop links. known: the highest generation per family this PC used.
        public static LiveViewPolicies Setup(IWeb web, OwnStorage own, DateTime nowUtc, IDictionary<string, int> known)
        {
            return Setup(web, own, nowUtc, known, false);
        }

        // fresh: trackvice-live was made a moment ago, so no link can have used any name on it.
        public static LiveViewPolicies Setup(IWeb web, OwnStorage own, DateTime nowUtc, IDictionary<string, int> known, bool fresh)
        {
            known = Generations(web, own, nowUtc, known, fresh);
            LiveViewPolicies res = new LiveViewPolicies();
            Change<int>(web, own, LiveViewContract.LiveContainer, nowUtc, delegate (List<AccessPolicy> have)
            {
                List<AccessPolicy> l = have;
                string n;
                l = Up.Ensure(l, nowUtc, Known(known, Up), out n); res.Up = n;
                l = Dev.Ensure(l, nowUtc, Known(known, Dev), out n); res.Dev = n;
                l = CustA.Ensure(l, nowUtc, Known(known, CustA), out n); res.CustA = n;
                l = CustB.Ensure(l, nowUtc, Known(known, CustB), out n); res.CustB = n;
                return new KeyValuePair<List<AccessPolicy>, int>(Ordered(l), 0);
            });
            res.Page = RenewPage(web, own, nowUtc, Known(known, Page));
            Remember(web, own, nowUtc, res.Up, res.Dev, res.CustA, res.CustB, res.Page);
            // The page shows names without the readers only as IDs: turning on does not fail for them.
            try { SyncReaders(web, own, nowUtc, res); }
            catch (SetupException) { }
            return res;
        }

        static int Known(IDictionary<string, int> known, PolicyFamily f)
        {
            int n;
            return known != null && known.TryGetValue(f.Base, out n) ? n : 0;
        }

        // Foreign policies first, then TrackVice's in a fixed order, so the same set gives the same XML.
        static List<AccessPolicy> Ordered(List<AccessPolicy> l)
        {
            List<AccessPolicy> r = new List<AccessPolicy>();
            foreach (AccessPolicy p in l) if (!IsLive(p.Id) && Page.Generation(p.Id) == 0) r.Add(p);
            foreach (PolicyFamily f in new PolicyFamily[] { Up, Dev, CustA, CustB, Page })
                foreach (AccessPolicy p in l) if (f.Generation(p.Id) > 0) r.Add(p);
            return r;
        }

        // The page policy with an Expiry 2 years from now, under the same name: the page links keep working.
        public static string RenewPage(IWeb web, OwnStorage own, DateTime nowUtc, int known)
        {
            return Change<string>(web, own, LiveViewContract.WebContainer, nowUtc, delegate (List<AccessPolicy> have)
            {
                AccessPolicy p = Page.Find(have);
                List<AccessPolicy> l = new List<AccessPolicy>();
                string name = p != null ? p.Id : Page.Name(Math.Max(1, known + (known > 0 ? 1 : 0)));
                foreach (AccessPolicy x in have) if (Page.Generation(x.Id) == 0) l.Add(x);
                AccessPolicy n = Page.Make(Page.Generation(name), nowUtc);
                l.Add(n);
                return new KeyValuePair<List<AccessPolicy>, string>(l, name);
            });
        }

        static string Replace(IWeb web, OwnStorage own, PolicyFamily f, DateTime nowUtc, int known)
        {
            Dictionary<string, int> local = new Dictionary<string, int>();
            local[f.Base] = known;
            int k = Known(Generations(web, own, nowUtc, local, false), f);
            string name = Change<string>(web, own, LiveViewContract.LiveContainer, nowUtc, delegate (List<AccessPolicy> have)
            {
                string n;
                List<AccessPolicy> l = f.Next(have, nowUtc, k, out n);
                return new KeyValuePair<List<AccessPolicy>, string>(Ordered(l), n);
            });
            Remember(web, own, nowUtc, name);
            // A stopped reader must not read names.json either: its copy on trackvice-web goes now.
            if (f != Up) SyncReaders(web, own, nowUtc, Policies(web, own, nowUtc));
            return name;
        }

        // Every device link stops; the new name signs the links made from now on.
        public static string StopDeviceLinks(IWeb web, OwnStorage own, DateTime nowUtc, int known)
        {
            return Replace(web, own, Dev, nowUtc, known);
        }

        // Only the customer link in that slot stops.
        public static string StopCustomerSlot(IWeb web, OwnStorage own, char slot, DateTime nowUtc, int known)
        {
            return Replace(web, own, slot == 'b' || slot == 'B' ? CustB : CustA, nowUtc, known);
        }

        // Every live link: device links and both customer slots, in one write.
        public static LiveViewPolicies StopAll(IWeb web, OwnStorage own, DateTime nowUtc, IDictionary<string, int> known)
        {
            known = Generations(web, own, nowUtc, known, false);
            LiveViewPolicies res = new LiveViewPolicies();
            Change<int>(web, own, LiveViewContract.LiveContainer, nowUtc, delegate (List<AccessPolicy> have)
            {
                string n;
                List<AccessPolicy> l = Dev.Next(have, nowUtc, Known(known, Dev), out n); res.Dev = n;
                l = CustA.Next(l, nowUtc, Known(known, CustA), out n); res.CustA = n;
                l = CustB.Next(l, nowUtc, Known(known, CustB), out n); res.CustB = n;
                AccessPolicy up = Up.Find(l);
                res.Up = up == null ? null : up.Id;
                return new KeyValuePair<List<AccessPolicy>, int>(Ordered(l), 0);
            });
            Remember(web, own, nowUtc, res.Dev, res.CustA, res.CustB);
            SyncReaders(web, own, nowUtc, res);
            return res;
        }

        // ---- the readers of names.json on trackvice-web ----

        // A stored access policy belongs to one container, so the device and customer policies of trackvice-live are
        // copied to trackvice-web under the same names, read only: a link's names signature (LiveViewSas.Names) then
        // works for exactly as long as the link itself, and stops with it. Never the upload policy. True when the web
        // container has exactly these readers; false when Azure's limit of 5 leaves no room (then stale ones still go).
        public static bool SyncReaders(IWeb web, OwnStorage own, DateTime nowUtc, LiveViewPolicies live)
        {
            List<string> want = new List<string>();
            if (live != null) foreach (string n in new string[] { live.Dev, live.CustA, live.CustB }) if (n != null && IsLive(n) && Up.Generation(n) == 0) want.Add(n);
            return Change<bool>(web, own, LiveViewContract.WebContainer, nowUtc, delegate (List<AccessPolicy> have)
            {
                List<AccessPolicy> keep = new List<AccessPolicy>();
                foreach (AccessPolicy p in have) if (!IsLive(p.Id) || (want.Contains(p.Id) && p.Permission == Reader)) keep.Add(p);
                List<AccessPolicy> all = new List<AccessPolicy>(keep);
                foreach (string n in want)
                    if (!keep.Exists(delegate (AccessPolicy p) { return p.Id == n; }))
                    {
                        AccessPolicy r = new AccessPolicy();
                        r.Id = n;
                        r.Permission = Reader;
                        all.Add(r);
                    }
                if (all.Count > ContainerAcl.Max) return new KeyValuePair<List<AccessPolicy>, bool>(Ordered(keep), false);
                return new KeyValuePair<List<AccessPolicy>, bool>(Ordered(all), true);
            });
        }

        // The readers' permission on trackvice-web: read, never list or write.
        public const string Reader = "r";

        // True when trackvice-web has a reader for this policy name.
        public static bool HasReader(IWeb web, OwnStorage own, string policy, DateTime nowUtc)
        {
            foreach (AccessPolicy p in Read(web, own, LiveViewContract.WebContainer, nowUtc).Policies) if (p.Id == policy && p.Permission == Reader) return true;
            return false;
        }

        // A new upload link name for the agents: the old link stops; agents get the new one with live.json.
        public static string RenewUpload(IWeb web, OwnStorage own, DateTime nowUtc, int known)
        {
            return Replace(web, own, Up, nowUtc, known);
        }

        // Turn off: every live and page policy goes; other policies stay. The containers and their data stay too.
        public static List<string> TurnOff(IWeb web, OwnStorage own, DateTime nowUtc)
        {
            List<string> gone = new List<string>();
            // The names in use are recorded first, so turning on again never brings them back.
            try
            {
                LiveViewPolicies p = Policies(web, own, nowUtc);
                if (p.LiveContainer) Remember(web, own, nowUtc, p.Up, p.Dev, p.CustA, p.CustB, p.Page);
            }
            catch (SetupException ex) { if (ex.Status != 404) throw; }
            foreach (string container in new string[] { LiveViewContract.LiveContainer, LiveViewContract.WebContainer })
            {
                try
                {
                    Change<int>(web, own, container, nowUtc, delegate (List<AccessPolicy> have)
                    {
                        List<AccessPolicy> keep = new List<AccessPolicy>();
                        foreach (AccessPolicy p in have)
                        {
                            if (IsLive(p.Id) || Page.Generation(p.Id) > 0) gone.Add(p.Id);
                            else keep.Add(p);
                        }
                        return new KeyValuePair<List<AccessPolicy>, int>(keep, 0);
                    });
                }
                catch (SetupException ex) { if (ex.Status != 404) throw; }
            }
            return gone;
        }

        // ---- the lifecycle rule ----

        public static Dictionary<string, object> CleanupRule()
        {
            return CleanupRule(LiveViewContract.KeepDays);
        }

        // days: 7 or 30, as chosen for the customer (Retention.LiveDays).
        public static Dictionary<string, object> CleanupRule(int days)
        {
            return SetupJson.Obj(
                "enabled", true,
                "name", LiveViewContract.RuleName,
                "type", "Lifecycle",
                "definition", SetupJson.Obj(
                    "actions", SetupJson.Obj("baseBlob", SetupJson.Obj("delete", SetupJson.Obj("daysAfterModificationGreaterThan", days))),
                    "filters", SetupJson.Obj(
                        "blobTypes", SetupJson.List("blockBlob"),
                        "prefixMatch", SetupJson.List(LiveViewContract.LiveContainer + "/"))));
        }

        // Adds trackvice-live-cleanup next to the rules the account has. One with the same name is replaced, others stay.
        public static void SetCleanup(Arm arm, string accountId)
        {
            SetCleanup(arm, accountId, LiveViewContract.KeepDays);
        }

        public static void SetCleanup(Arm arm, string accountId, int days)
        {
            string url = accountId + "/managementPolicies/default?api-version=" + Arm.StorageApi;
            List<object> rules = new List<object>();
            WebReply r = arm.Send("GET", url, null);
            if (r.Status == 200)
            {
                Dictionary<string, object> p = ImeJson.Get(r.Json, "properties") as Dictionary<string, object>;
                Dictionary<string, object> pol = ImeJson.Get(p, "policy") as Dictionary<string, object>;
                List<object> have = ImeJson.Get(pol, "rules") as List<object>;
                if (have != null)
                    foreach (object o in have)
                        if (!string.Equals(Http.Str(o as Dictionary<string, object>, "name"), LiveViewContract.RuleName, StringComparison.OrdinalIgnoreCase)) rules.Add(o);
            }
            else if (r.Status != 404) throw new SetupException("Azure could not read the lifecycle rules (HTTP " + r.Status + ").", r.Status, null);
            rules.Add(CleanupRule(Retention.CleanLive(days) > 0 ? days : LiveViewContract.KeepDays));
            r = arm.Send("PUT", url, SetupJson.Obj("properties", SetupJson.Obj("policy", SetupJson.Obj("rules", rules))));
            if (r.Status != 200 && r.Status != 201) throw new SetupException("Azure could not add the lifecycle rule " + LiveViewContract.RuleName + " (HTTP " + r.Status + "). Live view is not turned on without it, so no summary is kept longer than chosen.", r.Status, null);
        }

        // True when the account's lifecycle rules have trackvice-live-cleanup. Null when they could not be read.
        public static bool? HasCleanup(Arm arm, string accountId)
        {
            WebReply r = arm.Send("GET", accountId + "/managementPolicies/default?api-version=" + Arm.StorageApi, null);
            if (r.Status == 404) return false;
            if (r.Status != 200) return null;
            Dictionary<string, object> p = ImeJson.Get(r.Json, "properties") as Dictionary<string, object>;
            Dictionary<string, object> pol = ImeJson.Get(p, "policy") as Dictionary<string, object>;
            List<object> have = ImeJson.Get(pol, "rules") as List<object>;
            if (have != null)
                foreach (object o in have)
                    if (string.Equals(Http.Str(o as Dictionary<string, object>, "name"), LiveViewContract.RuleName, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        // ---- the storage firewall ----

        // A sentence when the account only lets some networks in, so a link works only from there. Null when it is open.
        public static string Firewall(Arm arm, string accountId)
        {
            WebReply r = arm.Send("GET", accountId + "?api-version=" + Arm.StorageApi, null);
            if (r.Status != 200) return null;
            return FirewallText(r.Json);
        }

        public static string FirewallText(Dictionary<string, object> account)
        {
            Dictionary<string, object> p = ImeJson.Get(account, "properties") as Dictionary<string, object>;
            string pna = Http.Str(p, "publicNetworkAccess");
            Dictionary<string, object> acl = ImeJson.Get(p, "networkAcls") as Dictionary<string, object>;
            string def = Http.Str(acl, "defaultAction");
            if (string.Equals(pna, "Disabled", StringComparison.OrdinalIgnoreCase) || string.Equals(def, "Deny", StringComparison.OrdinalIgnoreCase))
                return "Works only from networks the storage firewall allows.";
            return null;
        }
    }
}
