namespace TrackVice
{
    using System;
    using System.Collections.Generic;

    public enum TenantMatch { Same, Other, Unknown }

    // A sign-in kept from an earlier start, and whether it still belongs to the customer: the same app and the same tenant.
    public sealed class KeptSignIn
    {
        public string Token = "", Client, Tenant, Scopes, Account, TenantId;

        // Null when none is kept for the customer.
        public static KeptSignIn Load(ISecretStore secrets, ISettingStore settings, string key)
        {
            KeptSignIn k = new KeptSignIn();
            k.Token = secrets.Load("GraphToken|" + key);
            if (string.IsNullOrEmpty(k.Token)) return null;
            k.Client = settings.Get("GraphClient|" + key);
            k.Tenant = settings.Get("GraphTenantOf|" + key);
            k.Scopes = settings.Get("GraphScopes|" + key);
            k.Account = settings.Get("GraphAccount|" + key);
            k.TenantId = settings.Get("GraphTid|" + key);
            if (!GraphClient.IsGuid(k.TenantId)) k.TenantId = null;
            return k;
        }

        public GraphClient Resume()
        {
            GraphClient g = GraphClient.Resume(Client, Tenant, Scopes, Token, Account);
            g.TenantId = TenantId;
            return g;
        }

        // Small letters, no braces; empty for "the tenant of the account that signs in".
        internal static string Norm(string tenant)
        {
            string t = (tenant ?? "").Trim().Trim('{', '}').ToLowerInvariant();
            return t == "organizations" || t == "common" ? "" : t;
        }

        static string App(string client)
        {
            return GraphClient.IsGuid(client) ? client.Trim().Trim('{', '}').ToLowerInvariant() : GraphClient.DefaultClientId;
        }

        // Whether this sign-in may be used for a customer with this tenant and app. A domain and a tenant ID can name the same
        // tenant: idOf looks up the ID of a domain (null: not now), and without an answer it is Unknown, never Other.
        public TenantMatch Match(string tenant, string client, Func<string, string> idOf)
        {
            if (App(client) != App(Client)) return TenantMatch.Other;
            string want = Norm(tenant), have = Norm(Tenant);
            if (want == have) return TenantMatch.Same;
            // The customer takes any tenant now, and this sign-in was asked for one: it is not known to be meant.
            if (want.Length == 0) return TenantMatch.Other;
            // Signed in without naming a tenant: that is the home tenant of the account, and a domain belongs to one tenant.
            string home = "";
            if (have.Length == 0)
            {
                string a = (Account ?? "").Trim().ToLowerInvariant();
                int at = a.LastIndexOf('@');
                if (at > 0 && a.IndexOf('#') < 0) home = a.Substring(at + 1);
                if (home == want) return TenantMatch.Same;
            }
            string wantId = Id(want, idOf), haveId = TenantId ?? Id(have.Length > 0 ? have : home, idOf);
            if (wantId == null || haveId == null) return TenantMatch.Unknown;
            return string.Equals(wantId, haveId, StringComparison.OrdinalIgnoreCase) ? TenantMatch.Same : TenantMatch.Other;
        }

        static string Id(string tenant, Func<string, string> idOf)
        {
            if (tenant.Length == 0) return null;
            if (GraphClient.IsGuid(tenant)) return tenant;
            string id = null;
            try { id = idOf == null ? null : idOf(tenant); }
            catch (Exception) { id = null; }
            return GraphClient.IsGuid(id) ? id.Trim('{', '}') : null;
        }
    }

    // The sign-ins TrackVice keeps for this Windows user, and the one way to sign out. A kept Intune sign-in is stored under
    // the customer's name (SavedSignIns.Parts); while it is in use, each new token is written there. Signing out first closes
    // every sign-in that is in use, so a read that still runs cannot renew it and write it back, and then deletes what is kept.
    public static class SignInKeeper
    {
        public const string VaultToken = "VaultToken", VaultLogin = "VaultLogin", VaultAccount = "VaultAccount";
        public static readonly string[] VaultParts = { VaultToken, VaultLogin, VaultAccount };

        static readonly object gate = new object();
        // The sign-ins in use per customer name. Weak: a list or a watched device that has ended is not kept alive by this.
        static readonly Dictionary<string, List<WeakReference>> used = new Dictionary<string, List<WeakReference>>(StringComparer.OrdinalIgnoreCase);
        static readonly List<WeakReference> vaults = new List<WeakReference>();

        // Notes that a sign-in is used for a customer, so signing out of that customer ends it.
        public static void Use(string key, GraphClient g)
        {
            if (g == null) return;
            lock (gate)
            {
                List<WeakReference> l;
                if (!used.TryGetValue(key ?? "", out l)) used[key ?? ""] = l = new List<WeakReference>();
                l.RemoveAll(delegate (WeakReference w) { return !w.IsAlive; });
                foreach (WeakReference w in l) if (ReferenceEquals(w.Target, g)) return;
                l.Add(new WeakReference(g));
            }
        }

        static List<GraphClient> Of(string key)
        {
            List<GraphClient> r = new List<GraphClient>();
            lock (gate)
            {
                foreach (KeyValuePair<string, List<WeakReference>> kv in used)
                {
                    if (key != null && !string.Equals(kv.Key, key, StringComparison.OrdinalIgnoreCase)) continue;
                    foreach (WeakReference w in kv.Value)
                    {
                        GraphClient g = w.Target as GraphClient;
                        if (g != null && !r.Contains(g)) r.Add(g);
                    }
                }
            }
            return r;
        }

        // Keeps the sign-in for the customer and follows its new tokens. Only the newest sign-in of a customer is followed.
        public static void Keep(ISecretStore secrets, ISettingStore settings, string key, GraphClient g)
        {
            if (g == null || !g.SignedIn) return;
            foreach (GraphClient old in Of(key)) if (!ReferenceEquals(old, g)) old.Detach();
            Use(key, g);
            g.Follow(delegate (string rt) { Save(secrets, settings, key, g, rt); });
        }

        static void Save(ISecretStore secrets, ISettingStore settings, string key, GraphClient g, string rt)
        {
            secrets.Save("GraphToken|" + key, rt);
            settings.Set("GraphScopes|" + key, g.Scopes);
            settings.Set("GraphAccount|" + key, g.Account);
            settings.Set("GraphClient|" + key, g.ClientId);
            settings.Set("GraphTenantOf|" + key, g.Tenant);
            if (g.TenantId != null) settings.Set("GraphTid|" + key, g.TenantId);
        }

        // True when the customer was signed in to another tenant before: what was read there does not belong to this sign-in.
        public static bool TenantMoved(ISettingStore settings, string key, GraphClient g)
        {
            string before = settings.Get("GraphTid|" + key);
            return g != null && g.TenantId != null && GraphClient.IsGuid(before) && !string.Equals(before, g.TenantId, StringComparison.OrdinalIgnoreCase);
        }

        // For a customer without a tenant, a new sign-in in another tenant than before is used only when the person says so.
        // The question to ask, or null when there is nothing to ask.
        public static string OtherTenantQuestion(ISettingStore settings, string key, string customerTenant, GraphClient g)
        {
            if (KeptSignIn.Norm(customerTenant).Length > 0 || !TenantMoved(settings, key, g)) return null;
            string was = settings.Get("GraphAccount|" + key);
            return (string.IsNullOrEmpty(g.Account) ? "This account" : g.Account) + " is in another tenant than the one used for " + key + " so far" + (string.IsNullOrEmpty(was) ? "" : " (" + was + ")")
                + ".\n\nUse the new tenant for " + key + " from now on? Choose No if it belongs to another customer: add that customer first, then sign in for it.";
        }

        // True when what was read for readKey with the sign-in readBy is for the customer and the sign-in in use now. A read
        // can take long: the customer may be another one when it ends, or signed out.
        public static bool StillCurrent(string readKey, GraphClient readBy, string nowKey, GraphClient now)
        {
            return readBy != null && ReferenceEquals(readBy, now) && readBy.SignedIn && string.Equals(readKey, nowKey, StringComparison.OrdinalIgnoreCase);
        }

        // True when names read from Intune under this customer's name may be of another tenant: its tenant was changed, and no
        // kept sign-in is there to tell. They are read again after the next sign-in.
        public static bool NamesOutdated(Customer from, Customer to, bool signInKept)
        {
            return from != null && to != null && !signInKept && string.Equals(from.Name, to.Name, StringComparison.OrdinalIgnoreCase)
                && KeptSignIn.Norm(from.Tenant) != KeptSignIn.Norm(to.Tenant);
        }

        // The customer has another name: its sign-in in use is followed under the new one. move changes what is kept.
        public static void Rename(ISecretStore secrets, ISettingStore settings, string from, string to, Action move)
        {
            GraphClient followed = null;
            List<GraphClient> live = Of(from);
            foreach (GraphClient g in live)
            {
                if (g.TokenChanged != null) followed = g;
                g.Detach();
            }
            move();
            lock (gate) used.Remove(from);
            foreach (GraphClient g in live) Use(to, g);
            if (followed != null) Keep(secrets, settings, to, followed);
        }

        // Ends every sign-in in use for the customer: no token is left in memory and none is written any more.
        public static void Close(string key)
        {
            foreach (GraphClient g in Of(key ?? "")) g.Close();
            lock (gate) used.Remove(key ?? "");
        }

        // Signs out of Intune for one customer: the sign-in in use, all that is kept of it, and the names read with it.
        public static void SignOut(ISettingStore settings, string key, string namesFolder)
        {
            Forget(settings, key, namesFolder);
            SignIns.Clear();
        }

        // The same for a kept sign-in that does not belong to the customer any more.
        public static void Forget(ISettingStore settings, string key, string namesFolder)
        {
            Close(key);
            foreach (string p in SavedSignIns.Parts) settings.Set(p + key, null);
            DeleteNames(key, namesFolder);
        }

        // The files with names read from the customer's Intune.
        public static void DeleteNames(string key, string namesFolder)
        {
            NameCache names = new NameCache(namesFolder);
            names.Delete(key);
            names.Delete(AgentNameCache.FileKey(key));
            names.Delete(AgentSeenStore.FileKey(key));
        }

        // Sign out everywhere: every customer's Intune sign-in, the Key Vault sign-in and every names file. valueNames: the
        // names of all settings kept now. Returns how many settings were deleted.
        public static int SignOutAll(ISettingStore settings, IEnumerable<string> valueNames, string namesFolder)
        {
            CloseAll();
            int n = 0;
            List<string> all = SavedSignIns.Values(valueNames);
            foreach (string p in VaultParts) all.Add(p);
            foreach (string v in all)
            {
                if (!string.IsNullOrEmpty(settings.Get(v))) n++;
                settings.Set(v, null);
            }
            new NameCache(namesFolder).DeleteAll();
            SignIns.Clear();
            return n;
        }

        // Ends every sign-in in use, of every customer and of the Key Vault.
        public static void CloseAll()
        {
            foreach (GraphClient g in Of(null)) g.Close();
            lock (gate) used.Clear();
            CloseVault();
        }

        // ---------- the Key Vault ----------

        // Follows the new tokens of a Key Vault sign-in, until SignOutVault.
        public static void FollowVault(VaultSignIn s, Action<string> save)
        {
            if (s == null) return;
            lock (gate)
            {
                vaults.RemoveAll(delegate (WeakReference w) { return !w.IsAlive; });
                vaults.Add(new WeakReference(s));
            }
            s.TokenChanged = save;
        }

        static void CloseVault()
        {
            List<VaultSignIn> l = new List<VaultSignIn>();
            lock (gate)
            {
                foreach (WeakReference w in vaults) { VaultSignIn s = w.Target as VaultSignIn; if (s != null) l.Add(s); }
                vaults.Clear();
            }
            foreach (VaultSignIn s in l) s.Close();
        }

        public static void SignOutVault(ISettingStore settings)
        {
            CloseVault();
            foreach (string p in VaultParts) settings.Set(p, null);
        }
    }
}
