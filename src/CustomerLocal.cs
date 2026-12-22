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

        // The reference deployment kept for a customer, or null.
        public static Reference ReferenceOf(string root, string customer)
        {
            return References(root).Get(customer);
        }

        public enum SignInMove { Leave, Move, Drop }

        // Two customers became one: what is kept under from goes to to, as Rename moves it, with one difference: nothing
        // that to has is replaced or deleted. A value moves only where to has none, and is deleted under from only when it
        // can be read back under to. signIn: Move takes the kept sign-in along, Drop signs it out because to has its own,
        // Leave does not touch it. Returns the names of what is still kept under from because to has its own (empty: all moved).
        public static List<string> Join(ISecretStore secrets, ISettingStore settings, string root, string from, string to, SignInMove signIn)
        {
            List<string> left = new List<string>();
            string a = (from ?? "").Trim(), b = (to ?? "").Trim();
            if (a.Length == 0 || b.Length == 0 || string.Equals(a, b, StringComparison.OrdinalIgnoreCase)) return left;
            List<string> x = OffboardLocal.SecretNames(a), y = OffboardLocal.SecretNames(b);
            for (int i = 0; i < x.Count && i < y.Count; i++)
                if (!JoinSecret(secrets, settings, x[i], y[i])) left.Add(x[i]);
            List<string> parts = new List<string>();
            foreach (string part in SavedSignIns.Parts) parts.Add(part + a);
            x = OffboardLocal.SettingNames(a);
            y = OffboardLocal.SettingNames(b);
            for (int i = 0; i < x.Count && i < y.Count; i++)
            {
                if (parts.Contains(x[i])) continue;
                // When the live view names were last written, and what they were: the ones of to say that of its own file,
                // so they stay, and the ones of from go.
                if (!JoinValue(settings.Get, settings.Set, x[i], y[i])) settings.Set(x[i], null);
            }
            string namesFolder = Path.Combine(root, "Names");
            if (signIn == SignInMove.Move)
            {
                // Only when to has no sign-in of its own: every part moves together, and the sign-in in use is followed
                // under the new name.
                bool free = string.IsNullOrEmpty(settings.Get("GraphToken|" + b)) && string.IsNullOrEmpty(secrets.Load("GraphToken|" + b));
                bool any = !string.IsNullOrEmpty(settings.Get("GraphToken|" + a)) || !string.IsNullOrEmpty(secrets.Load("GraphToken|" + a));
                if (!any) { foreach (string part in SavedSignIns.Parts) settings.Set(part + a, null); }
                else if (!free) left.Add("GraphToken|" + a);
                else
                    SignInKeeper.Rename(secrets, settings, a, b, delegate
                    {
                        foreach (string part in SavedSignIns.Parts)
                        {
                            if (part == "GraphToken|") MoveSecret(secrets, settings, part + a, part + b);
                            else Move(settings.Get, settings.Set, part + a, part + b);
                        }
                    });
            }
            else if (signIn == SignInMove.Drop) SignInKeeper.Forget(settings, a, namesFolder);
            else if (string.IsNullOrEmpty(settings.Get("GraphToken|" + a)) && string.IsNullOrEmpty(secrets.Load("GraphToken|" + a)))
            {
                // No sign-in is kept under the old name: what is left of an earlier one (its account, its tenant) goes.
                foreach (string part in SavedSignIns.Parts) settings.Set(part + a, null);
            }
            // The files: names read from Intune and from the storage, the device lists, the reference. What to has stays.
            NameCache names = Names(root);
            JoinFile(names, a, b);
            JoinFile(names, AgentNameCache.FileKey(a), AgentNameCache.FileKey(b));
            JoinFile(names, AgentSeenStore.FileKey(a), AgentSeenStore.FileKey(b));
            // The device lists are read again: the ones of from are of a customer that is gone.
            Lists(root).Forget(a);
            try
            {
                ReferenceStore refs = References(root);
                Reference r = refs.Get(a);
                if (r != null)
                {
                    if (refs.Get(b) != null) left.Add("the reference deployment");
                    else
                    {
                        refs.Set(b, r);
                        if (refs.Get(b) != null) refs.Clear(a);
                        else left.Add("the reference deployment");
                    }
                }
            }
            catch (Exception) { left.Add("the reference deployment"); }
            return left;
        }

        static void JoinFile(NameCache names, string from, string to)
        {
            DateTime read;
            Dictionary<string, string> there = null;
            try { there = names.Load(to, out read); }
            catch (Exception) { there = null; }
            if (there == null || there.Count == 0) names.Rename(from, to);
            else names.Delete(from);
        }

        // True when nothing is left under from.
        static bool JoinSecret(ISecretStore secrets, ISettingStore settings, string from, string to)
        {
            string value = secrets.Load(from);
            bool raw = string.IsNullOrEmpty(value) && !string.IsNullOrEmpty(settings.Get(from));
            if (raw) return JoinValue(settings.Get, settings.Set, from, to);
            // to holds a value that Windows cannot read now: it is kept, and never written over with the one of from.
            if (string.IsNullOrEmpty(secrets.Load(to)) && !string.IsNullOrEmpty(settings.Get(to))) return string.IsNullOrEmpty(value);
            return JoinValue(secrets.Load, secrets.Save, from, to);
        }

        static bool JoinValue(Func<string, string> load, Action<string, string> save, string from, string to)
        {
            string v = load(from);
            if (string.IsNullOrEmpty(v)) return true;
            string have = load(to);
            if (!string.IsNullOrEmpty(have)) { if (have == v) { save(from, null); return true; } return false; }
            save(to, v);
            if (load(to) != v) return false;
            save(from, null);
            return true;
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
