namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.IO;

    // What is known about the customers without asking anyone: the tenant ID of each (from its record, a kept sign-in or
    // a domain looked up earlier) and the SCCM server its task sequence steps were added on.
    public sealed class CustomerLook
    {
        // The tenant ID of a customer, or null when it is not known now. Never asks the network unless the caller's
        // function does.
        public Func<Customer, string> TenantIdOf;
        // The server recorded for the customer's task sequence (CustomerWay.TsServer), or null.
        public Func<string, string> TsServerOf;

        // From what this PC keeps. idOfDomain turns a domain into its tenant ID, or returns null when it cannot tell now;
        // pass one that only looks in what was read before when this runs on the window's thread.
        public static CustomerLook From(ISettingStore settings, CustomerWays ways, Func<string, string> idOfDomain)
        {
            CustomerLook l = new CustomerLook();
            l.TenantIdOf = delegate (Customer c) { return CustomerTenants.IdOf(c, settings, idOfDomain); };
            l.TsServerOf = delegate (string name)
            {
                CustomerWay w = ways == null ? null : ways.Find(name);
                return w == null ? null : w.TsServer;
            };
            return l;
        }
    }

    public static class CustomerTenants
    {
        static string Guid(string s)
        {
            return GraphClient.IsGuid(s) ? s.Trim().Trim('{', '}').ToLowerInvariant() : null;
        }

        // The tenant ID of a customer: the one it is kept with, the one of a domain (idOfDomain, which may return null), or
        // the tenant of the sign-in kept for it when that sign-in was made for the tenant the customer has now. A customer
        // without a tenant is in the tenant its kept sign-in went to. Null when none of these says.
        public static string IdOf(Customer c, ISettingStore settings, Func<string, string> idOfDomain)
        {
            if (c == null) return null;
            string t = KeptSignIn.Norm(c.Tenant);
            string id = Guid(t);
            if (id != null) return id;
            string keptTid = null, keptFor = null;
            if (settings != null && !Customer.Blank(c.Name))
            {
                try
                {
                    keptTid = Guid(settings.Get("GraphTid|" + c.Name.Trim()));
                    keptFor = KeptSignIn.Norm(settings.Get("GraphTenantOf|" + c.Name.Trim()));
                }
                catch (Exception) { keptTid = null; }
            }
            if (t.Length == 0) return keptTid;
            if (idOfDomain != null)
            {
                try { id = Guid(idOfDomain(t)); }
                catch (Exception) { id = null; }
                if (id != null) return id;
            }
            return keptTid != null && keptFor == t ? keptTid : null;
        }
    }

    // What two customers have in common.
    public sealed class SameCustomer
    {
        public Customer Existing;
        public bool Tenant, Share, Sccm;
        // Nothing in common is known: Existing is the customer TrackVice named Default when an SCCM server was connected
        // before there was a customer, and it holds nothing but that server.
        public bool Placeholder;

        public int Count
        {
            get { return (Tenant ? 1 : 0) + (Share ? 1 : 0) + (Sccm ? 1 : 0); }
        }

        // "tenant", "tenant and share", "tenant, share and SCCM server".
        public string What
        {
            get
            {
                List<string> l = new List<string>();
                if (Tenant) l.Add("tenant");
                if (Share) l.Add("share");
                if (Sccm) l.Add("SCCM server");
                return CustomerMatch.List(l);
            }
        }

        // "This is Northwind's tenant."
        public string Title
        {
            get { return Placeholder ? Name + " holds only an SCCM server so far." : "This is " + Name + "'s " + What + "."; }
        }

        string Name
        {
            get { return Existing == null ? "" : Txt.Clean(Existing.Name, 100, false); }
        }

        public string UseText
        {
            get { return "Use " + Name; }
        }

        public const string SeparateText = "Make a separate one";

        // Under the title, where a customer is added.
        public string Detail
        {
            get
            {
                if (Placeholder)
                    return "TrackVice made " + Name + " when you connected to " + (Existing.SccmServer ?? "").Trim() + ", before there was a customer. If that site belongs to this customer, use "
                        + Name + ": what you set up here is added to it, and Edit gives it its name. Make a separate one when the site is another customer's.";
                return Name + " is in your list already. Use it, and what you set up here is added to " + Name
                    + ". Make a separate one only when they really are two customers, such as test and production.";
            }
        }
    }

    // Two customers of the list that probably are one.
    public sealed class CustomerPair
    {
        public Customer A, B;
        public bool Tenant, Share, Sccm;

        // "Northwind and Northwind TS use the same tenant and share."
        public string Line
        {
            get
            {
                SameCustomer s = new SameCustomer();
                s.Tenant = Tenant; s.Share = Share; s.Sccm = Sccm;
                return Txt.Clean(A.Name, 100, false) + " and " + Txt.Clean(B.Name, 100, false) + " use the same " + s.What + ".";
            }
        }

        // How the pair is remembered when the person said they are two customers.
        public string Key
        {
            get { return SeparateCustomers.KeyOf(A.Name, B.Name); }
        }
    }

    // Finds a customer that has the same tenant, file share or SCCM server. Only compares what is kept: no network.
    public static class CustomerMatch
    {
        // "a", "a and b", "a, b and c".
        public static string List(IList<string> parts)
        {
            if (parts == null || parts.Count == 0) return "";
            if (parts.Count == 1) return parts[0];
            string[] head = new string[parts.Count - 1];
            for (int i = 0; i < head.Length; i++) head[i] = parts[i];
            return string.Join(", ", head) + " and " + parts[parts.Count - 1];
        }

        // A share or folder path, in small letters and without the slash at its end. Empty for a link or nothing.
        public static string ShareKey(string location)
        {
            string s = ShareStorage.Normalize(location);
            if (s.Length == 0 || s.StartsWith("http", StringComparison.OrdinalIgnoreCase) || s.IndexOf("://", StringComparison.Ordinal) >= 0) return "";
            return s.Replace('/', '\\').ToLowerInvariant();
        }

        // A server name in small letters, without the dot at its end.
        public static string ServerKey(string server)
        {
            return (server ?? "").Trim().TrimEnd('.').ToLowerInvariant();
        }

        // True when both are known to be in one tenant: the same tenant ID, or the same domain as it is written.
        public static bool SameTenant(Customer a, Customer b, CustomerLook look)
        {
            if (a == null || b == null) return false;
            string ia = Id(a, look), ib = Id(b, look);
            if (ia != null && ib != null) return ia == ib;
            string ta = KeptSignIn.Norm(a.Tenant), tb = KeptSignIn.Norm(b.Tenant);
            return ta.Length > 0 && ta == tb;
        }

        static string Id(Customer c, CustomerLook look)
        {
            string t = KeptSignIn.Norm(c.Tenant);
            if (GraphClient.IsGuid(t)) return t;
            if (look == null || look.TenantIdOf == null) return null;
            string id;
            try { id = look.TenantIdOf(c); }
            catch (Exception) { id = null; }
            return GraphClient.IsGuid(id) ? id.Trim().Trim('{', '}').ToLowerInvariant() : null;
        }

        static bool SameShare(Customer a, Customer b)
        {
            string x = ShareKey(a.AgentLocation);
            return x.Length > 0 && x == ShareKey(b.AgentLocation);
        }

        // The servers a customer is known with: its SMS Provider and the server of its task sequence steps.
        static List<string> Servers(Customer c, CustomerLook look)
        {
            List<string> l = new List<string>();
            string s = ServerKey(c.SccmServer);
            if (s.Length > 0) l.Add(s);
            if (look != null && look.TsServerOf != null && !Customer.Blank(c.Name))
            {
                string t;
                try { t = ServerKey(look.TsServerOf(c.Name)); }
                catch (Exception) { t = ""; }
                if (t.Length > 0 && !l.Contains(t)) l.Add(t);
            }
            return l;
        }

        static bool SameServer(Customer a, Customer b, CustomerLook look)
        {
            List<string> x = Servers(a, look), y = Servers(b, look);
            foreach (string s in x) if (y.Contains(s)) return true;
            return false;
        }

        // What a and b have in common, or null when nothing.
        public static SameCustomer Compare(Customer a, Customer b, CustomerLook look)
        {
            if (a == null || b == null) return null;
            SameCustomer s = new SameCustomer();
            s.Existing = b;
            s.Tenant = SameTenant(a, b, look);
            s.Share = SameShare(a, b);
            s.Sccm = SameServer(a, b, look);
            return s.Count == 0 ? null : s;
        }

        // The customer of the list that the new one probably is: the one with the most in common, then by name. The
        // customer called except (the new one's own name) is left out. Null when none has anything in common.
        public static SameCustomer Find(IList<Customer> all, Customer candidate, string except, CustomerLook look)
        {
            if (all == null || candidate == null) return null;
            string skip = (except ?? "").Trim();
            SameCustomer best = null;
            foreach (Customer c in all)
            {
                if (c == null || Customer.Blank(c.Name)) continue;
                if (skip.Length > 0 && string.Equals(c.Name, skip, StringComparison.OrdinalIgnoreCase)) continue;
                SameCustomer s = Compare(candidate, c, look);
                if (s == null) continue;
                if (best == null || s.Count > best.Count
                    || (s.Count == best.Count && string.Compare(c.Name, best.Existing.Name, StringComparison.OrdinalIgnoreCase) < 0)) best = s;
            }
            return best;
        }

        // The customer called Default that holds nothing but an SCCM server: the one Connect SCCM made before there was a
        // customer. Offered where a customer is set up and nothing else is known to be the same, so the site and the new
        // customer do not become two entries. Null when there is none, or when it has a tenant, storage or an app of its own.
        public static SameCustomer Placeholder(IList<Customer> all, CustomerLook look)
        {
            if (all == null) return null;
            foreach (Customer c in all)
            {
                if (c == null || !string.Equals(c.Name, CustomerBook.DefaultName, StringComparison.OrdinalIgnoreCase)) continue;
                if (Customer.Blank(c.SccmServer) || !Customer.Blank(c.Tenant) || !Customer.Blank(c.AgentLocation) || c.UnreadLink != null || !Customer.Blank(c.GraphClientId)) return null;
                // A sign-in kept for it says which tenant it reads: then it is found by that tenant, or it is another one's.
                if (look != null && look.TenantIdOf != null)
                {
                    string id;
                    try { id = look.TenantIdOf(c); }
                    catch (Exception) { id = null; }
                    if (id != null) return null;
                }
                SameCustomer s = new SameCustomer();
                s.Existing = c;
                s.Placeholder = true;
                return s;
            }
            return null;
        }

        // Every two customers of the list that have something in common, by name. separate: the pairs the person said
        // are two customers; they are left out.
        public static List<CustomerPair> Duplicates(IList<Customer> all, CustomerLook look, SeparateCustomers separate)
        {
            List<CustomerPair> l = new List<CustomerPair>();
            if (all == null) return l;
            List<Customer> sorted = new List<Customer>();
            foreach (Customer c in all) if (c != null && !Customer.Blank(c.Name)) sorted.Add(c);
            sorted.Sort(delegate (Customer a, Customer b) { return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase); });
            for (int i = 0; i < sorted.Count; i++)
                for (int j = i + 1; j < sorted.Count; j++)
                {
                    SameCustomer s = Compare(sorted[i], sorted[j], look);
                    if (s == null) continue;
                    if (separate != null && separate.Has(sorted[i].Name, sorted[j].Name)) continue;
                    CustomerPair p = new CustomerPair();
                    p.A = sorted[i]; p.B = sorted[j];
                    p.Tenant = s.Tenant; p.Share = s.Share; p.Sccm = s.Sccm;
                    l.Add(p);
                }
            return l;
        }

        // The pairs one customer is part of.
        public static List<CustomerPair> For(List<CustomerPair> pairs, string customer)
        {
            List<CustomerPair> l = new List<CustomerPair>();
            if (pairs == null) return l;
            foreach (CustomerPair p in pairs)
                if (string.Equals(p.A.Name, customer, StringComparison.OrdinalIgnoreCase) || string.Equals(p.B.Name, customer, StringComparison.OrdinalIgnoreCase)) l.Add(p);
            return l;
        }
    }

    // The pairs of customers the person said are two customers (test and production in one tenant), kept as one setting of
    // this Windows account. Names only.
    public sealed class SeparateCustomers
    {
        public const string Pref = "Customers.Separate";
        public const int Max = 400;
        readonly List<string> keys = new List<string>();

        public static string KeyOf(string a, string b)
        {
            string x = (a ?? "").Trim().ToLowerInvariant(), y = (b ?? "").Trim().ToLowerInvariant();
            return string.CompareOrdinal(x, y) <= 0 ? x + "\n" + y : y + "\n" + x;
        }

        public static SeparateCustomers Parse(string text)
        {
            SeparateCustomers s = new SeparateCustomers();
            if (string.IsNullOrEmpty(text) || text.Length > 256 * 1024) return s;
            foreach (string line in text.Split('\r'))
            {
                string k = line.Trim('\r', ' ');
                int at = k.IndexOf('\n');
                if (at <= 0 || at == k.Length - 1 || k.IndexOf('\n', at + 1) >= 0) continue;
                if (CustomerRules.Odd(k.Replace("\n", "")) || s.keys.Contains(k) || s.keys.Count >= Max) continue;
                s.keys.Add(k);
            }
            return s;
        }

        public string Text()
        {
            return string.Join("\r", keys.ToArray());
        }

        public bool Has(string a, string b)
        {
            return keys.Contains(KeyOf(a, b));
        }

        public void Add(string a, string b)
        {
            string k = KeyOf(a, b);
            if (Customer.Blank(a) || Customer.Blank(b) || keys.Contains(k) || keys.Count >= Max) return;
            keys.Add(k);
        }

        // A customer that is gone takes its pairs with it: a new customer of that name is compared again.
        public void Forget(string customer)
        {
            string n = (customer ?? "").Trim().ToLowerInvariant();
            keys.RemoveAll(delegate (string k)
            {
                int at = k.IndexOf('\n');
                return k.Substring(0, at) == n || k.Substring(at + 1) == n;
            });
        }
    }

    // Adds what a new customer would have had to one that exists: empty fields are filled, and a field that differs is
    // never written over.
    public sealed class JoinPlan
    {
        // What is filled in, in words, and what differs, in words.
        public List<string> Fills = new List<string>(), Differs = new List<string>();
        // What stays as it is although the two differ, in words (downloads).
        public List<string> Notes = new List<string>();
        // The customer as it would be saved.
        public Customer Result;

        public bool Collides
        {
            get { return Differs.Count > 0; }
        }

        // What is filled in, inside a sentence: "the SCCM server NW-CM02; its notes".
        public string FillsText
        {
            get
            {
                List<string> l = new List<string>();
                foreach (string f in Fills) l.Add(f.Length == 0 ? f : char.ToLowerInvariant(f[0]) + f.Substring(1));
                return string.Join("; ", l.ToArray());
            }
        }
    }

    // What is kept on this PC under a customer's name, as far as joining two customers needs to know.
    public sealed class KeptFacts
    {
        // The things that cannot be made again and belong to one customer: its code, links and secrets, its record of
        // Intune and the task sequence, its reference. In words, for the question before a merge.
        public List<string> Things = new List<string>();
        public bool SignIn;
        public string SignInTenantId;
        // The account of the kept sign-in, or empty when it is not known.
        public string SignInAccount = "";
        public int Hidden;

        public bool Any
        {
            get { return Things.Count > 0; }
        }

        public static KeptFacts Of(string customer, ISecretStore secrets, ISettingStore settings, string root, CustomerWays ways, HiddenDevices hidden)
        {
            KeptFacts k = new KeptFacts();
            string n = (customer ?? "").Trim();
            if (n.Length == 0) return k;
            Dictionary<string, string> words = new Dictionary<string, string>(StringComparer.Ordinal);
            words["CustomerCode." + n] = "the customer code";
            words[LiveViewLinks.SecretName(n)] = "the live view links";
            words[LiveViewService.UploadSecret(n)] = "the live view upload link";
            words[LiveViewService.PageSecret(n)] = "the live view page";
            words[LiveViewService.NamesSecret(n)] = "the live view names";
            words[UpdateLocations.PublishSecret(n)] = "the write link of the agent files";
            words["CustomerLinksEnd." + n] = "the end date of the links";
            foreach (string s in OffboardLocal.SecretNames(n))
            {
                if (!Has(secrets, settings, s)) continue;
                string w;
                if (!words.TryGetValue(s, out w)) w = "a kept secret";
                if (!k.Things.Contains(w)) k.Things.Add(w);
            }
            if (settings != null)
            {
                string token = null;
                try { token = settings.Get("GraphToken|" + n); }
                catch (Exception) { token = null; }
                bool tokenKept = !string.IsNullOrEmpty(token);
                if (!tokenKept && secrets != null)
                {
                    try { tokenKept = !string.IsNullOrEmpty(secrets.Load("GraphToken|" + n)); }
                    catch (Exception) { tokenKept = true; }
                }
                k.SignIn = tokenKept;
                string tid = null;
                try { tid = settings.Get("GraphTid|" + n); }
                catch (Exception) { tid = null; }
                k.SignInTenantId = GraphClient.IsGuid(tid) ? tid.Trim().Trim('{', '}').ToLowerInvariant() : null;
                string account = null;
                try { account = settings.Get("GraphAccount|" + n); }
                catch (Exception) { account = null; }
                k.SignInAccount = Txt.Clean(account ?? "", 120, false).Trim();
            }
            CustomerWay way = ways == null ? null : ways.Find(n);
            if (CustomerMerge.Holds(way)) k.Things.Add("what was set up for its devices (Intune, task sequence)");
            if (root != null)
            {
                try { if (CustomerLocal.ReferenceOf(root, n) != null) k.Things.Add("the reference deployment"); }
                catch (Exception) { k.Things.Add("the reference deployment"); }
            }
            if (hidden != null)
            {
                try { k.Hidden = hidden.Count(n); }
                catch (Exception) { k.Hidden = 0; }
            }
            return k;
        }

        // Kept and readable, or kept and not readable now: both count.
        static bool Has(ISecretStore secrets, ISettingStore settings, string name)
        {
            try { if (secrets != null && !string.IsNullOrEmpty(secrets.Load(name))) return true; }
            catch (Exception) { return true; }
            try { return settings != null && !string.IsNullOrEmpty(settings.Get(name)); }
            catch (Exception) { return true; }
        }
    }

    // Two customers of the list become one. Nothing is decided here without the person: Plan says what would be joined and
    // what stands in the way, Apply does it after the question.
    public sealed class MergePlan
    {
        public Customer Keep, Remove;
        // The two as they were when the plan was made: Apply does nothing when either was changed since.
        public Customer KeepWas, RemoveWas;
        // The customer as it is saved under the name that stays.
        public Customer Result;
        // Every line of the question: what goes where.
        public List<string> Joined = new List<string>();
        // Why these two are not merged. Empty: they can be.
        public List<string> Collisions = new List<string>();
        public KeptFacts KeptOfKeep = new KeptFacts(), KeptOfRemove = new KeptFacts();
        // The sign-in kept for the removed one is used for the one that stays, or it is dropped because that one has its own.
        public bool MoveSignIn, DropSignIn;

        public bool CanMerge
        {
            get { return Collisions.Count == 0 && Keep != null && Remove != null; }
        }

        // The question before anything is changed.
        public string Question
        {
            get
            {
                string keep = Txt.Clean(Keep.Name, 100, false), gone = Txt.Clean(Remove.Name, 100, false);
                System.Text.StringBuilder b = new System.Text.StringBuilder();
                b.Append("Merge " + gone + " into " + keep + "?\n\n");
                foreach (string j in Joined) b.Append("\u2022 " + j + "\n");
                b.Append("\n" + gone + " is removed from your list. Nothing is changed in Intune, in Azure, on a share or on a site. The list of customers as it is now is kept as a backup on this PC.");
                return b.ToString();
            }
        }
    }

    public static class CustomerMerge
    {
        // A record of ways that says something.
        public static bool Holds(CustomerWay w)
        {
            return w != null && (w.Intune || w.Ts || !Customer.Blank(w.ScriptId) || !Customer.Blank(w.TsServer) || !Customer.Blank(w.TsSource) || !Customer.Blank(w.TsPackageId));
        }

        static string Name(Customer c)
        {
            return Txt.Clean(c.Name, 100, false);
        }

        static string Show(string location)
        {
            return CustomerRules.Where(location);
        }

        // What incoming adds to have. Nothing of have is replaced: where both have a value and the values differ, the
        // plan collides and says what differs. look tells whether two tenants written differently are one.
        // merging: incoming is a customer of the list, so its switches count too; else it is one that is only being added.
        public static JoinPlan Join(Customer have, Customer incoming, CustomerLook look, bool merging)
        {
            JoinPlan p = new JoinPlan();
            Customer r = have.Copy();
            p.Result = r;
            string a = Name(have), b = merging ? Name(incoming) : "the new one";

            // Tenant.
            if (!Customer.Blank(incoming.Tenant))
            {
                if (Customer.Blank(have.Tenant)) { r.Tenant = incoming.Tenant.Trim(); p.Fills.Add("The tenant " + r.Tenant); }
                else if (!CustomerMatch.SameTenant(have, incoming, look))
                    p.Differs.Add("The tenant: " + a + " has " + have.Tenant.Trim() + ", " + b + " has " + incoming.Tenant.Trim() + ", and TrackVice cannot tell that they are the same.");
            }
            // The app registration.
            string ca = NormId(have.GraphClientId), cb = NormId(incoming.GraphClientId);
            if (cb.Length > 0)
            {
                if (ca.Length == 0) { r.GraphClientId = incoming.GraphClientId.Trim(); p.Fills.Add("The app registration " + r.GraphClientId); }
                else if (ca != cb) p.Differs.Add("The app registration: " + a + " signs in with " + have.GraphClientId.Trim() + ", " + b + " with " + incoming.GraphClientId.Trim() + ".");
            }
            // Where the agents upload to.
            if (have.UnreadLink != null && !Customer.Blank(incoming.AgentLocation))
                p.Differs.Add("Windows cannot read the saved storage link of " + a + " now, so TrackVice cannot tell whether it is the same place.");
            else if (incoming.UnreadLink != null)
                p.Differs.Add("Windows cannot read the saved storage link of " + b + " now. It stays with " + b + ".");
            else if (!Customer.Blank(incoming.AgentLocation))
            {
                if (Customer.Blank(have.AgentLocation)) { r.AgentLocation = incoming.AgentLocation.Trim(); p.Fills.Add("Where its devices send their progress: " + Show(r.AgentLocation)); }
                else if (!SamePlace(have.AgentLocation, incoming.AgentLocation))
                    p.Differs.Add("Where devices send their progress: " + a + " has " + Show(have.AgentLocation) + ", " + b + " has " + Show(incoming.AgentLocation) + ".");
            }
            // The SCCM site.
            string sa = CustomerMatch.ServerKey(have.SccmServer), sb = CustomerMatch.ServerKey(incoming.SccmServer);
            string siteA = (have.SccmSite ?? "").Trim().ToUpperInvariant(), siteB = (incoming.SccmSite ?? "").Trim().ToUpperInvariant();
            if (sb.Length > 0)
            {
                if (sa.Length == 0)
                {
                    if (siteA.Length > 0 && siteB.Length > 0 && siteA != siteB)
                        p.Differs.Add("The SCCM site: " + a + " has the site code " + siteA + ", " + b + " has " + siteB + ".");
                    else
                    {
                        r.SccmServer = incoming.SccmServer.Trim();
                        if (siteA.Length == 0) r.SccmSite = siteB;
                        p.Fills.Add("The SCCM server " + r.SccmServer + (r.SccmSite.Length > 0 ? " (site " + r.SccmSite + ")" : ""));
                    }
                }
                else if (sa != sb) p.Differs.Add("The SCCM server: " + a + " has " + have.SccmServer.Trim() + ", " + b + " has " + incoming.SccmServer.Trim() + ".");
                else if (siteA.Length > 0 && siteB.Length > 0 && siteA != siteB) p.Differs.Add("The SCCM site: " + a + " has the site code " + siteA + ", " + b + " has " + siteB + ".");
                else if (siteA.Length == 0 && siteB.Length > 0) { r.SccmSite = siteB; p.Fills.Add("The site code " + siteB); }
            }
            else if (siteB.Length > 0 && siteA.Length > 0 && siteA != siteB) p.Differs.Add("The SCCM site: " + a + " has the site code " + siteA + ", " + b + " has " + siteB + ".");
            else if (siteB.Length > 0 && siteA.Length == 0) { r.SccmSite = siteB; p.Fills.Add("The site code " + siteB); }
            // Notes: both are kept.
            string na = (have.Notes ?? "").Trim(), nb = (incoming.Notes ?? "").Trim();
            if (nb.Length > 0 && na != nb)
            {
                string joined = na.Length == 0 ? nb : na + "\n" + nb;
                if (joined.Length > CustomerRules.MaxNotes) p.Differs.Add("The notes of both are too long to keep together.");
                else { r.Notes = joined; p.Fills.Add(na.Length == 0 ? "Its notes" : "Its notes, after the notes of " + a); }
            }
            // The names Set up a customer chose.
            if (incoming.Names != null && !incoming.Names.IsEmpty)
            {
                if (have.Names == null || have.Names.IsEmpty) { r.Names = incoming.Names.Copy(); p.Fills.Add("The names Set up a customer chose"); }
                else
                {
                    string d = NamesDiffer(have.Names, incoming.Names);
                    if (d != null) p.Differs.Add("The names Set up a customer chose: " + d + ".");
                    else r.Names = CustomerNames.Fill(have.Names, incoming.Names);
                }
            }
            // Live view says what is in the storage: it comes with the storage, or not at all.
            if (incoming.Live != null)
            {
                bool sameStore = !Customer.Blank(have.AgentLocation) && !Customer.Blank(incoming.AgentLocation) && SamePlace(have.AgentLocation, incoming.AgentLocation);
                if (have.Live != null) p.Differs.Add("Live view: both have live view settings.");
                else if (!Customer.Blank(have.AgentLocation) && !sameStore) p.Differs.Add("Live view: its settings belong to the storage of " + b + ".");
                else { r.Live = incoming.Live.Copy(); p.Fills.Add("Its live view settings"); }
            }
            // How long data is kept says what the rules in the storage do: it comes with the storage too.
            if (incoming.KeepDays != 0 || incoming.LiveKeepDays != 0)
            {
                bool bothStore = !Customer.Blank(have.AgentLocation) && !Customer.Blank(incoming.AgentLocation);
                if (Customer.Blank(have.AgentLocation) && have.KeepDays == 0 && have.LiveKeepDays == 0)
                {
                    r.KeepDays = incoming.KeepDays;
                    r.LiveKeepDays = incoming.LiveKeepDays;
                }
                else if (bothStore && (Retention.CleanSession(have.KeepDays) != Retention.CleanSession(incoming.KeepDays) || Retention.CleanLive(have.LiveKeepDays) != Retention.CleanLive(incoming.LiveKeepDays)))
                    p.Differs.Add("How long data is kept: " + a + " and " + b + " keep it for another time.");
            }
            // Downloads stay off unless both had them on: joining never turns them on for devices that had them off.
            // A customer that is only being added has no say: what is there stays.
            if (merging)
            {
                bool on = have.AllowDownloads && incoming.AllowDownloads;
                if (have.AllowDownloads != incoming.AllowDownloads) p.Notes.Add("Downloads of scripts and app details are off after this: only one of the two had them on.");
                r.AllowDownloads = on;
                r.DownloadsWithoutAsking = on && have.DownloadsWithoutAsking && incoming.DownloadsWithoutAsking;
            }
            return p;
        }

        // Use <customer>, where a customer is added by hand: what was typed is added to the one that is there, as it is
        // now. The list is read again first, so what another TrackVice window saved while the question stood is kept: when
        // the customer is gone, or now differs from what was typed, nothing is changed and said says why. True when the
        // customer has what was typed (said: what was done).
        public static bool Use(CustomerBook book, string existing, Customer typed, CustomerLook look, out string said)
        {
            said = "";
            if (book == null || typed == null) return false;
            if (!book.Refresh()) { said = "The list of customers cannot be read now. Nothing was changed."; return false; }
            Customer have = book.Find(existing);
            if (have == null) { said = (existing ?? "").Trim() + " is not in the list any more. Nothing was changed."; return false; }
            JoinPlan join = Join(have, typed, look, false);
            if (join.Collides) { said = have.Name + " was changed since you were asked, and now differs from what you entered: " + join.Differs[0] + " Nothing was changed."; return false; }
            if (join.Fills.Count == 0) { said = have.Name + " has it all already. Nothing was changed."; return true; }
            Customer filled = join.Result.Copy();
            filled.Name = have.Name;
            book.Update(have.Name, filled);
            said = "Added what you entered to " + have.Name + ".";
            return true;
        }

        static string NormId(string s)
        {
            return (s ?? "").Trim().Trim('{', '}').ToLowerInvariant();
        }

        // The same share, or the very same link. Two links to one container can give other rights: they are not the same.
        static bool SamePlace(string a, string b)
        {
            string x = CustomerMatch.ShareKey(a), y = CustomerMatch.ShareKey(b);
            if (x.Length > 0 || y.Length > 0) return x == y;
            return string.Equals((a ?? "").Trim(), (b ?? "").Trim(), StringComparison.Ordinal);
        }

        static string NamesDiffer(CustomerNames a, CustomerNames b)
        {
            foreach (NameKind k in new NameKind[] { NameKind.ResourceGroup, NameKind.StorageAccount, NameKind.IntuneScript, NameKind.EntraGroup })
            {
                string x = a.Get(k), y = b.Get(k);
                if (x.Length > 0 && y.Length > 0 && !string.Equals(x, y, StringComparison.OrdinalIgnoreCase)) return x + " and " + y;
            }
            if (!Customer.Blank(a.GroupId) && !Customer.Blank(b.GroupId) && !string.Equals(a.GroupId.Trim(), b.GroupId.Trim(), StringComparison.OrdinalIgnoreCase)) return "two device groups";
            return null;
        }

        // Which of the two keeps its name: the one that holds what cannot be made again, then the one with storage, then
        // the one that is not the customer TrackVice named Default, then the first by name.
        public static bool FirstStays(Customer a, Customer b, KeptFacts ka, KeptFacts kb)
        {
            if (ka.Any != kb.Any) return ka.Any;
            bool sa = !Customer.Blank(a.AgentLocation) || a.UnreadLink != null, sb = !Customer.Blank(b.AgentLocation) || b.UnreadLink != null;
            if (sa != sb) return sa;
            bool da = string.Equals(a.Name, CustomerBook.DefaultName, StringComparison.OrdinalIgnoreCase), db = string.Equals(b.Name, CustomerBook.DefaultName, StringComparison.OrdinalIgnoreCase);
            if (da != db) return db;
            return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase) <= 0;
        }

        // What merging a and b would do. ka and kb: what this PC keeps under each name. They merge only when no field
        // differs and at most one of them holds kept things of its own, so nothing has to be chosen and nothing is lost.
        public static MergePlan Plan(Customer a, Customer b, KeptFacts ka, KeptFacts kb, CustomerLook look)
        {
            MergePlan p = new MergePlan();
            if (a == null || b == null || string.Equals(a.Name, b.Name, StringComparison.OrdinalIgnoreCase))
            {
                p.Collisions.Add("Choose two customers.");
                return p;
            }
            ka = ka ?? new KeptFacts();
            kb = kb ?? new KeptFacts();
            bool first = FirstStays(a, b, ka, kb);
            p.Keep = first ? a : b;
            p.Remove = first ? b : a;
            p.KeptOfKeep = first ? ka : kb;
            p.KeptOfRemove = first ? kb : ka;
            p.KeepWas = p.Keep.Copy();
            p.RemoveWas = p.Remove.Copy();
            string keep = Name(p.Keep), gone = Name(p.Remove);

            JoinPlan j = Join(p.Keep, p.Remove, look, true);
            p.Result = j.Result;
            p.Collisions.AddRange(j.Differs);
            foreach (string f in j.Fills) p.Joined.Add("From " + gone + ": " + char.ToLowerInvariant(f[0]) + f.Substring(1) + ".");
            p.Joined.AddRange(j.Notes);

            if (ka.Any && kb.Any)
                p.Collisions.Add("Both have things kept on this PC that belong to one customer: " + Name(a) + " has " + CustomerMatch.List(ka.Things) + ", " + Name(b) + " has " + CustomerMatch.List(kb.Things) + ".");
            else if (p.KeptOfRemove.Any)
                p.Joined.Add("Kept on this PC for " + gone + " and moved to " + keep + ": " + CustomerMatch.List(p.KeptOfRemove.Things) + ".");

            if (p.KeptOfRemove.SignIn)
            {
                if (!p.KeptOfKeep.SignIn)
                {
                    p.MoveSignIn = true;
                    p.Joined.Add("The Intune sign-in kept for " + gone + " is used for " + keep + ".");
                }
                else if (p.KeptOfKeep.SignInTenantId != null && p.KeptOfKeep.SignInTenantId == p.KeptOfRemove.SignInTenantId)
                {
                    p.DropSignIn = true;
                    p.Joined.Add(SignedOutLine(keep, gone, p.KeptOfKeep.SignInAccount, p.KeptOfRemove.SignInAccount));
                }
                else p.Collisions.Add("Both have an Intune sign-in kept, and TrackVice cannot tell that they are to the same tenant.");
            }
            if (p.KeptOfRemove.Hidden > 0)
                p.Joined.Add(p.KeptOfRemove.Hidden.ToString(CultureInfo.InvariantCulture) + (p.KeptOfRemove.Hidden == 1 ? " device" : " devices") + " hidden from the dashboard for " + gone + " stay hidden for " + keep + ".");
            if (p.Joined.Count == 0 && p.Collisions.Count == 0)
                p.Joined.Add(gone + " has nothing that " + keep + " lacks.");
            if (p.Collisions.Count == 0) p.Joined.Insert(0, keep + " stays, with everything it has.");
            return p;
        }

        // Both keep an Intune sign-in to one tenant: only one can stay. Said with the accounts, so it is seen when the
        // one that goes is another account than the one that stays.
        public static string SignedOutLine(string keep, string gone, string keepAccount, string goneAccount)
        {
            string a = string.IsNullOrEmpty(keepAccount) ? "" : " (" + keepAccount + ")", b = string.IsNullOrEmpty(goneAccount) ? "" : " (" + goneAccount + ")";
            return "The Intune sign-in kept for " + gone + b + " is signed out on this PC: both have one to the same tenant, and the one of " + keep + a
                + " stays. Nothing changes in the tenant; to use the other account again, sign in again.";
        }

        // Does what the plan says, in an order that loses nothing when it stops half way: the list as it is is kept as a
        // backup, the customer that stays gets the fields, what is kept under the other name moves, and only then the
        // other one is removed. moveKept moves what is kept under a name (CustomerLocal.Join, the ways, the hidden
        // devices) and returns null, or what could not be moved. Returns what was done, for the status line.
        public static string Apply(CustomerBook book, MergePlan p, Func<string, string, string> moveKept)
        {
            if (book == null || p == null || !p.CanMerge) throw new InvalidOperationException("These two customers cannot be merged.");
            Customer keep = book.Find(p.Keep.Name), gone = book.Find(p.Remove.Name);
            if (keep == null || gone == null) throw new InvalidOperationException("One of the two customers is not in the list any more.");
            // What another TrackVice window saved since is read first: the plan was made for the two as they were then,
            // and it is not carried out for two that are different now.
            const string changed = "One of the two customers was changed since this was asked, here or in another TrackVice window. Nothing was merged. Close this window and open it again.";
            if (!book.Refresh()) throw new InvalidOperationException("The list of customers cannot be read now, so nothing was merged.");
            if (book.Find(p.Keep.Name) != keep || book.Find(p.Remove.Name) != gone) throw new InvalidOperationException(changed);
            if (p.KeepWas != null && !CustomerBook.Same(keep, p.KeepWas) || p.RemoveWas != null && !CustomerBook.Same(gone, p.RemoveWas)) throw new InvalidOperationException(changed);
            if (!book.Backup()) throw new InvalidOperationException("The list of customers could not be kept as a backup, so nothing was merged.");
            bool goneInUse = book.Current == gone;
            Customer before = keep.Copy();
            Customer d = p.Result.Copy();
            d.Name = keep.Name;
            bool saved;
            try
            {
                book.Update(keep.Name, d);
                book.Save();
                saved = book.Saved;
            }
            catch (Exception)
            {
                // Not saved: the customer that stays is here as it was, so a later save does not write half a merge.
                try { if (book.Find(keep.Name) != null) book.Update(keep.Name, before); } catch (Exception) { }
                throw;
            }
            if (!saved)
            {
                try { if (book.Find(keep.Name) != null) book.Update(keep.Name, before); } catch (Exception) { }
                throw new InvalidOperationException("Windows did not save the list of customers, so nothing was merged.");
            }
            if (book.Find(keep.Name) == null) throw new InvalidOperationException(keep.Name + " was removed in another TrackVice window. Nothing was merged.");
            string left = moveKept == null ? null : moveKept(gone.Name, keep.Name);
            if (left != null)
                return "Added what " + gone.Name + " has to " + keep.Name + ". " + gone.Name + " stays in the list: " + left;
            string goneName = gone.Name;
            book.Remove(goneName);
            if (goneInUse) book.SetCurrent(keep.Name);
            book.Save();
            if (!book.Saved)
                return "Merged " + goneName + " into " + keep.Name + " in this window, but Windows did not save the list of customers. " + goneName + " is in the list again when TrackVice starts, until the list is saved.";
            return "Merged " + goneName + " into " + keep.Name + ".";
        }
    }

    // The name the Customer step of Set up a customer starts with, ready to accept or change.
    public static class CustomerNameIdea
    {
        // "Northwind Traders (northwind.onmicrosoft.com)", as SetupWizard.TenantName gives it, is "Northwind Traders".
        // Empty when the name cannot be a customer's name.
        public static string DisplayName(string tenantName)
        {
            string t = (tenantName ?? "").Trim();
            int close = t.LastIndexOf(')'), open = t.LastIndexOf(" (", StringComparison.Ordinal);
            if (open > 0 && close == t.Length - 1) t = t.Substring(0, open);
            t = CustomerRules.Strip(t, false, CustomerRules.MaxName).Trim();
            return CustomerRules.NameOk(t) ? t : "";
        }

        // A tenant name that was read belongs to the tenant it was read from. For another sign-in it says nothing:
        // empty then, so that the name of one customer's tenant is never offered for another.
        public static string OfTenant(string name, string readFromTenantId, string tenantIdNow)
        {
            if (string.IsNullOrEmpty(name)) return "";
            string was = KeptSignIn.Norm(readFromTenantId), now = KeptSignIn.Norm(tenantIdNow);
            return was.Length > 0 && was == now ? name : "";
        }

        // The first that is known: the name of this setup, the tenant's display name, the first label of the tenant's
        // domain, the first label of the account's domain.
        public static string For(string kept, string tenantName, string domainLabel, string account)
        {
            if (!Customer.Blank(kept)) return kept.Trim();
            string d = DisplayName(tenantName);
            if (d.Length > 0) return d;
            string org = !Customer.Blank(domainLabel) ? domainLabel.Trim() : SetupWizard.OrganizationOf(account);
            return org.Length == 0 ? "" : char.ToUpperInvariant(org[0]) + org.Substring(1);
        }
    }
}
