namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;

    // A TrackVice platform script found in Intune.
    public sealed class FoundScript
    {
        public string Id = "", Name = "", Description = "", FileName = "";
        // Found by its old name only, without anything that says it is this customer's: its content may be another's.
        public bool Unsure;
    }

    // The name and description of the platform script TrackVice adds for a customer: "TrackVice agent · <customer>", so
    // that two customers in one tenant can be told apart. No agent version is in the name: the script installs whatever
    // is published. Scripts from before 2.8.1 are called "TrackVice agent" and are still found.
    public static class ScriptNames
    {
        public const string Legacy = AddCustomerRun.ScriptName;
        public const string Separator = " · ";
        public const string DescriptionStart = "Installs the TrackVice agent during enrollment";
        // Intune keeps up to 1500 characters of a description; TrackVice stays well under it.
        public const int MaxDescription = 1000, MaxCustomer = 120;

        static string Clean(string customer)
        {
            string c = (customer ?? "").Trim();
            if (c.Length > MaxCustomer) c = c.Substring(0, MaxCustomer).Trim();
            return c;
        }

        // The name of the customer's platform script as it is in Intune: the chosen title, else TrackVice agent · <customer>.
        // Texts name the script with this, never with the fixed old name.
        public static string Shown(CustomerBook book, string customer)
        {
            return CustomerNames.ScriptTitleOf(book, customer);
        }

        public static string Name(string customer)
        {
            string c = Clean(customer);
            return c.Length == 0 ? Legacy : Legacy + Separator + c;
        }

        // "Installs the TrackVice agent during enrollment for <customer>. It uploads to the storage account <account>
        // (container <container>) until 48 hours after the deployment, then removes itself. It installs the version
        // published there. Made by TrackVice <version> on <d MMM yyyy>." upload is the upload link of the customer code;
        // only its account and container are named, never its token.
        public static string Description(string customer, string upload, string version, DateTime whenUtc)
        {
            string c = Clean(customer);
            string where = Where(upload);
            string s = DescriptionStart + (c.Length > 0 ? " for " + c : "") + ". It uploads to " + where + " until 48 hours after the deployment, then removes itself. It installs the version published there. Made by TrackVice " + (version ?? "") + " on " + whenUtc.ToString("d MMM yyyy", CultureInfo.InvariantCulture) + ".";
            return s.Length > MaxDescription ? s.Substring(0, MaxDescription) : s;
        }

        static string Where(string upload)
        {
            string account = StorageFinder.AccountOf(upload);
            Uri u;
            if (account != null && Uri.TryCreate((upload ?? "").Trim(), UriKind.Absolute, out u))
            {
                string container = u.AbsolutePath.Trim('/').Split('/')[0];
                return "the storage account " + account + (container.Length > 0 ? " (container " + container + ")" : "");
            }
            if (Uri.TryCreate((upload ?? "").Trim(), UriKind.Absolute, out u) && u.Scheme == Uri.UriSchemeHttps) return u.Host;
            string p = (upload ?? "").Trim();
            return p.StartsWith(@"\\", StringComparison.Ordinal) && p.IndexOf('?') < 0 ? p : "the place in its customer code";
        }

        // A script TrackVice made: its name, or its description.
        public static bool IsTrackVice(string name, string description)
        {
            string n = (name ?? "").Trim();
            if (string.Equals(n, Legacy, StringComparison.OrdinalIgnoreCase)) return true;
            if (n.StartsWith(Legacy + Separator, StringComparison.OrdinalIgnoreCase)) return true;
            return (description ?? "").StartsWith(DescriptionStart, StringComparison.Ordinal);
        }

        // The name or the description is not the one of 2.8.1 for this customer.
        public static bool Outdated(FoundScript s, string customer)
        {
            return Outdated(s, customer, Name(customer));
        }

        // The same with the name the script should have, such as one chosen in Set up a customer.
        public static bool Outdated(FoundScript s, string customer, string name)
        {
            if (s == null) return false;
            if (!string.Equals(s.Name, string.IsNullOrEmpty(name) ? Name(customer) : name, StringComparison.Ordinal)) return true;
            string c = Clean(customer);
            return !(s.Description ?? "").StartsWith(DescriptionStart + " for " + c + ".", StringComparison.Ordinal);
        }

        // The script of this customer among the platform scripts of the tenant (id, displayName, description, fileName):
        // the one this PC added (savedId), the one with its name, one whose description names it, then one with the old
        // name whose file is this customer's, then one with the old name and no file name to tell (Unsure, as before
        // 2.8.1). An old-named script whose file is another customer's is that customer's, and is never taken. Null when
        // there is none.
        public static FoundScript Pick(IList<Dictionary<string, object>> scripts, string customer, string savedId)
        {
            return Pick(scripts, customer, savedId, null);
        }

        // title: the name chosen for the customer's script in Set up a customer (Customer.Names), found by it too.
        public static FoundScript Pick(IList<Dictionary<string, object>> scripts, string customer, string savedId, string title)
        {
            List<FoundScript> l = new List<FoundScript>();
            foreach (Dictionary<string, object> d in scripts)
            {
                FoundScript f = new FoundScript();
                f.Id = Http.Str(d, "id") ?? "";
                f.Name = Http.Str(d, "displayName") ?? "";
                f.Description = Http.Str(d, "description") ?? "";
                f.FileName = Http.Str(d, "fileName") ?? "";
                if (f.Id.Length > 0) l.Add(f);
            }
            string id = (savedId ?? "").Trim();
            string c = Clean(customer);
            string file = AgentScript.FileName(c);
            if (id.Length > 0) foreach (FoundScript f in l) if (string.Equals(f.Id, id, StringComparison.OrdinalIgnoreCase) && IsTrackVice(f.Name, f.Description)) return f;
            // A chosen title can be any name, also one of a script someone else made: by it alone, only one TrackVice made.
            string t = string.IsNullOrEmpty(title) ? "" : title.Trim();
            if (t.Length > 0) foreach (FoundScript f in l) if (string.Equals(f.Name, t, StringComparison.OrdinalIgnoreCase) && IsTrackVice(f.Name, f.Description)) return f;
            foreach (FoundScript f in l) if (string.Equals(f.Name, Name(c), StringComparison.OrdinalIgnoreCase)) return f;
            foreach (FoundScript f in l) if (c.Length > 0 && f.Description.StartsWith(DescriptionStart + " for " + c + ".", StringComparison.Ordinal)) return f;
            foreach (FoundScript f in l) if (string.Equals(f.Name, Legacy, StringComparison.OrdinalIgnoreCase) && string.Equals(f.FileName, file, StringComparison.OrdinalIgnoreCase)) return f;
            // The chosen title on a script without TrackVice's marks: shown, but unsure, so its content is never replaced.
            if (t.Length > 0)
                foreach (FoundScript f in l)
                    if (string.Equals(f.Name, t, StringComparison.OrdinalIgnoreCase))
                    {
                        f.Unsure = true;
                        return f;
                    }
            foreach (FoundScript f in l)
                if (string.Equals(f.Name, Legacy, StringComparison.OrdinalIgnoreCase) && !OthersFile(f.FileName, file) && !NamesOther(f.Description, c))
                {
                    f.Unsure = true;
                    return f;
                }
            return null;
        }

        // A file name of the script of another customer: Install-TrackViceAgent-<other>.ps1.
        static bool OthersFile(string fileName, string mine)
        {
            string f = (fileName ?? "").Trim();
            if (f.Length == 0 || string.Equals(f, mine, StringComparison.OrdinalIgnoreCase)) return false;
            return f.StartsWith("Install-TrackViceAgent-", StringComparison.OrdinalIgnoreCase);
        }

        static bool NamesOther(string description, string customer)
        {
            string d = description ?? "";
            return d.StartsWith(DescriptionStart + " for ", StringComparison.Ordinal) && !d.StartsWith(DescriptionStart + " for " + customer + ".", StringComparison.Ordinal);
        }

        public static string RunningVersion()
        {
            object[] a = typeof(ScriptNames).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false);
            return a.Length > 0 ? ((System.Reflection.AssemblyInformationalVersionAttribute)a[0]).InformationalVersion : typeof(ScriptNames).Assembly.GetName().Version.ToString();
        }
    }
}
