namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.IO;

    // What this PC keeps under a customer's name: its secrets (customer code, live view, publish link), its Intune sign-in,
    // and the files with names, device lists and the reference. It follows the customer when it gets another name, and a new
    // customer never finds what an earlier one with its name left.
    public static class CustomerLocal
    {
        static NameCache Names(string root) { return new NameCache(Path.Combine(root, "Names")); }
        static OverviewListCache Lists(string root) { return new OverviewListCache(Path.Combine(root, "OverviewLists")); }
        static ReferenceStore References(string root) { return new ReferenceStore(new FolderReferenceFiles(Path.Combine(root, "References"))); }

        // root: %LOCALAPPDATA%\TrackVice.
        public static void Rename(ISecretStore secrets, ISettingStore settings, string root, string from, string to)
        {
            string a = (from ?? "").Trim(), b = (to ?? "").Trim();
            // Settings and files do not tell capital letters apart: everything is under the new name already.
            if (a.Length == 0 || b.Length == 0 || string.Equals(a, b, StringComparison.OrdinalIgnoreCase)) return;
            SignInKeeper.Rename(secrets, settings, a, b, delegate
            {
                List<string> x = OffboardLocal.SecretNames(a), y = OffboardLocal.SecretNames(b);
                for (int i = 0; i < x.Count && i < y.Count; i++) MoveSecret(secrets, settings, x[i], y[i]);
                x = OffboardLocal.SettingNames(a);
                y = OffboardLocal.SettingNames(b);
                for (int i = 0; i < x.Count && i < y.Count; i++) Move(settings.Get, settings.Set, x[i], y[i]);
            });
            NameCache names = Names(root);
            names.Rename(a, b);
            names.Rename(AgentNameCache.FileKey(a), AgentNameCache.FileKey(b));
            names.Rename(AgentSeenStore.FileKey(a), AgentSeenStore.FileKey(b));
            Lists(root).Rename(a, b);
            try
            {
                ReferenceStore refs = References(root);
                Reference r = refs.Get(a);
                // One that cannot be read now stays where it is.
                refs.Clear(b);
                if (r != null)
                {
                    refs.Set(b, r);
                    if (refs.Get(b) != null) refs.Clear(a);
                }
            }
            catch (Exception) { }
        }

        // A secret that Windows cannot decrypt now is moved as it is stored: it can work again later. The app keeps secrets
        // and settings in one place, so settings gives the encrypted value.
        static void MoveSecret(ISecretStore secrets, ISettingStore settings, string from, string to)
        {
            string stored = string.IsNullOrEmpty(secrets.Load(from)) ? settings.Get(from) : null;
            if (string.IsNullOrEmpty(stored)) Move(secrets.Load, secrets.Save, from, to);
            else Move(settings.Get, settings.Set, from, to);
        }

        // The old value is deleted only when the new one can be read back, so a customer code is never lost on the way.
        static void Move(Func<string, string> load, Action<string, string> save, string from, string to)
        {
            string v = load(from);
            if (string.IsNullOrEmpty(v)) { save(to, null); save(from, null); return; }
            save(to, v);
            if (load(to) == v) save(from, null);
        }

        // Everything kept under the name is deleted.
        public static void Clear(ISecretStore secrets, ISettingStore settings, string root, string customer)
        {
            string n = (customer ?? "").Trim();
            if (n.Length == 0) return;
            SignInKeeper.Close(n);
            foreach (string s in OffboardLocal.SecretNames(n)) secrets.Save(s, null);
            foreach (string s in OffboardLocal.SettingNames(n)) settings.Set(s, null);
            ClearFiles(root, n);
        }

        public static void ClearFiles(string root, string customer)
        {
            SignInKeeper.DeleteNames(customer, Path.Combine(root, "Names"));
            Lists(root).Forget(customer);
            try { References(root).Clear(customer); }
            catch (Exception) { }
        }
    }
}
