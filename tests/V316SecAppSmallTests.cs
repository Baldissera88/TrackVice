namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;

    // 3.1.6: the smaller hardening: quotes on a PowerShell line, the listing of a share, the password of a customers
    // file, the settings of a new storage account and the hash in the build log.
    public static class V316SecAppSmallTests
    {
        public static void Run()
        {
            Quotes();
            Listing();
            Password();
            Account();
            Workflow();
        }

        static void Quotes()
        {
            T.Eq("anna@contoso.com", SetupPreflight.PsArg("anna@contoso.com"), "ps: a plain account stays as it is");
            T.Eq("'o''neil@contoso.com'", SetupPreflight.PsArg("o'neil@contoso.com"), "ps: the plain quote is doubled");
            foreach (char q in new char[] { '\u2018', '\u2019', '\u201A', '\u201B' })
            {
                string evil = "a" + q + "; Remove-AzResourceGroup -Name rg -Force #@contoso.com";
                string arg = SetupPreflight.PsArg(evil);
                T.Check(arg.StartsWith("'", StringComparison.Ordinal) && arg.EndsWith("'", StringComparison.Ordinal), "ps: quoted");
                string inner = arg.Substring(1, arg.Length - 2);
                T.Check(inner.Contains(new string(q, 2)) && !inner.Replace(new string(q, 2), "").Contains(q.ToString()), "ps: the typographic quote U+" + ((int)q).ToString("X4") + " is doubled, so it does not end the value");
            }
            T.Eq("'ab cd'", SetupPreflight.PsArg("ab\r\n cd"), "ps: a line break is left out");
            T.Eq("''", SetupPreflight.PsArg(""), "ps: empty is an empty value");
        }

        static void Listing()
        {
            string root = Path.Combine(Path.GetTempPath(), "tv316-" + Guid.NewGuid().ToString("N"));
            int was = FolderStore.MaxListed;
            try
            {
                Directory.CreateDirectory(Path.Combine(root, "sessions"));
                for (int i = 0; i < 12; i++) File.WriteAllText(Path.Combine(root, "sessions", "s" + i + ".json"), "{}");
                File.WriteAllText(Path.Combine(root, "sessions", "s0.json.meta"), "device=CONTOSO-LT0417");
                FolderStore store = new FolderStore(root);
                T.Eq(12, store.List("sessions/").Count, "list: everything under the cap, the .meta file is not an entry");
                FolderStore.MaxListed = 5;
                T.Eq(5, store.List("sessions/").Count, "list: a share with too many files stops at the cap");
                T.Eq(250000, was, "list: the cap is the one of a container");
                T.Eq(AzureStore.MaxListed, was, "list: the same as AzureStore");
            }
            finally
            {
                FolderStore.MaxListed = was;
                try { Directory.Delete(root, true); } catch (Exception) { }
            }
        }

        static void Password()
        {
            T.Eq(12, CustomerFile.MinPassword, "file: a new file needs 12 characters");
            T.Check(CustomerFile.PasswordProblem("Contoso2026") != null && CustomerFile.PasswordProblem("Contoso-2026") == null, "file: 11 is refused, 12 is taken");
            bool refused = false;
            try { CustomerFile.Seal("{}", "12345678", 1000); } catch (ArgumentException) { refused = true; }
            T.Check(refused, "file: no new file with 8 characters");
            // A file of 3.1.5 or earlier with an 8 character password still opens.
            const string json = "{\"Kind\":\"TrackVice customers\"}";
            byte[] old = CustomerFile.SealAny(json, "12345678", 200000);
            T.Eq(json, CustomerFile.Open(old, "12345678"), "file: an older file with a short password opens");
            T.Check(File.ReadAllText(Path.Combine("src", "Ui.CustomerPassword.cs")).Contains("\"At least \" + CustomerFile.MinPassword + \" characters."), "file: the window says the number");
        }

        static void Account()
        {
            Dictionary<string, object> body = Arm.AccountBody("westeurope");
            Dictionary<string, object> p = (Dictionary<string, object>)body["properties"];
            T.Check(p.ContainsKey("allowCrossTenantReplication") && Equals(false, p["allowCrossTenantReplication"]), "account: no replication to another tenant");
            T.Check(Equals(false, p["allowBlobPublicAccess"]) && Equals(true, p["supportsHttpsTrafficOnly"]) && Equals("TLS1_2", p["minimumTlsVersion"]), "account: the other settings are as before");
        }

        static void Workflow()
        {
            string y = File.ReadAllText(Path.Combine(".github", "workflows", "build.yml"));
            // package.sh runs build.sh and makes the MSI. The hash is printed once, after the build and before the artifact is kept.
            int build = y.IndexOf("./package.sh", StringComparison.Ordinal), hash = y.IndexOf("          sha256sum TrackVice.exe", StringComparison.Ordinal);
            int keep = y.IndexOf("Keep TrackVice.exe as an artifact", StringComparison.Ordinal);
            T.Check(build > 0 && hash > build && keep > hash, "workflow: the hash of the built exe is printed in the log");
            T.Check(File.ReadAllText("package.sh").Contains("./build.sh"), "workflow: package.sh builds the exe with build.sh");
            T.Check(System.Text.RegularExpressions.Regex.Matches(y, "(?m)^ +run: sha256sum TrackVice\\.exe\\s*$").Count == 0, "workflow: one step prints the hash, not two");
        }
    }
}
