namespace TrackVice
{
    using System;
    using System.Collections.Generic;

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
            Close(key);
            foreach (string p in SavedSignIns.Parts) settings.Set(p + key, null);
            DeleteNames(key, namesFolder);
            SignIns.Clear();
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
