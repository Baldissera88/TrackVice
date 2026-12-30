namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;

    // 3.1.6: what the Key Vault texts say about who reads what, the question before the setup is saved, the app the
    // vault sign-in uses, and customers whose secret this account may not read.
    public static class V316SecAppVaultTests
    {
        public static void Run()
        {
            Texts();
            SaveQuestion();
            App();
            Refused();
        }

        static void Texts()
        {
            T.Check(!VaultAddress.RoleText.Contains("on this vault"), "vault: the error no longer asks for the role on the vault");
            T.Check(VaultAddress.RoleText.Contains("on the secrets it reads") && VaultAddress.RoleText.Contains("update signature"), "vault: the error names the secrets and what the whole vault gives");
            T.Check(VaultAddress.ReadersText.Contains("viewer link") && VaultAddress.ReadersText.Contains("customer code") && VaultAddress.ReadersText.Contains("Key Vault Reader"), "vault: who reads a customer's secret and how to limit it");
            T.Check(VaultAddress.ReadersText.Contains("resource group") && VaultAddress.ReadersText.Contains("subscription"), "vault: a role from above counts too");
            T.Check(VaultAddress.RbacText.Contains("access policies") && VaultAddress.RbacText.Contains("reads them all"), "vault: access policies give no right per secret");
            T.Check(VaultSetup.RoleNote.Contains(VaultSetup.KeyName) && VaultSetup.RoleNote.Contains(VaultSetup.StorageName) && VaultSetup.RoleNote.Contains("private key") && VaultSetup.RoleNote.Contains("storage account key") && VaultSetup.RoleNote.Contains("SYSTEM"), "vault: the note says what the two secrets hold and what a reader can do");
            string ui = File.ReadAllText(Path.Combine("src", "Ui.CustomersVault.cs"));
            T.Check(ui.Contains("VaultAddress.ReadersText") && ui.Contains("VaultAddress.RbacText"), "vault: the section shows who can read");
        }

        static void SaveQuestion()
        {
            T.Check(VaultSetup.SaveWarning("contoso-vault.vault.azure.net", false, false, false) == null, "vault: nothing to save, nothing to ask");
            string all = VaultSetup.SaveWarning("contoso-vault.vault.azure.net", true, true, true);
            T.Check(all.Contains("contoso-vault.vault.azure.net") && all.Contains(VaultSetup.KeyName) && all.Contains(VaultSetup.StorageName), "vault: the question names the vault and both secrets");
            T.Check(all.Contains("private key of the update signature") && all.Contains("storage account key") && all.Contains("sign an agent update and put it where the devices get it") && all.Contains("SYSTEM"), "vault: the question says what a reader can do");
            T.Check(all.Contains("TrackVice cannot see who has that role") && all.Contains("Access control (IAM)") && all.Contains("access policies"), "vault: the question says where to look, and about access policies");
            string noKey = VaultSetup.SaveWarning("v", true, false, true);
            T.Check(noKey.Contains("without the storage account key") && !noKey.Contains("and put it where the devices get it"), "vault: without a kept storage key it does not say that the update can be put there");
            string storageOnly = VaultSetup.SaveWarning("v", true, true, false);
            T.Check(!storageOnly.Contains(VaultSetup.KeyName) && !storageOnly.Contains("sign an agent update"), "vault: without an update signature on this PC it does not speak of signing");
            string ui = File.ReadAllText(Path.Combine("src", "Ui.VaultSetup.cs"));
            int ask = ui.IndexOf("VaultSetup.SaveWarning(", StringComparison.Ordinal), save = ui.IndexOf("vs.Save(own, keys", StringComparison.Ordinal);
            T.Check(ask > 0 && save > ask && ui.Contains("MessageBoxDefaultButton.Button2) != DialogResult.OK)"), "vault: asked before the save, with Cancel as the default");
        }

        static void App()
        {
            T.Eq(GraphClient.DefaultClientId, VaultApp.ClientId, "vault: the sign-in app is the built-in one");
            string problem;
            VaultTarget t = VaultAddress.Parse("contoso-vault", out problem);
            T.Eq(GraphClient.DefaultClientId, new VaultSignIn(new HttpWeb(), t, VaultApp.ClientId, null).ClientId, "vault: a sign-in made with it uses the built-in app");
            foreach (string f in new string[] { "Ui.CustomersVault.cs", "Ui.VaultSetup.cs", "Ui.Offboard.cs" })
            {
                string s = File.ReadAllText(Path.Combine("src", f));
                int i = 0, n = 0;
                while ((i = s.IndexOf("new VaultSignIn(", i, StringComparison.Ordinal)) >= 0)
                {
                    int end = s.IndexOf(';', i);
                    string call = s.Substring(i, end - i);
                    T.Check(!call.Contains("GraphClientId") && (call.Contains("VaultApp.ClientId") || call.Contains(", null, null)")), "vault: " + f + " signs in with the vault's app, not a customer's: " + call);
                    i = end;
                    n++;
                }
                T.Check(n > 0, "vault: " + f + " has a vault sign-in");
            }
        }

        sealed class SomeRefused : IVaultHttp
        {
            public MemoryVault Inner;
            public List<string> No = new List<string>();

            public WebReply Send(string method, string url, string token, string json)
            {
                foreach (string name in No)
                    if (url.IndexOf("/secrets/" + name + "?", StringComparison.OrdinalIgnoreCase) >= 0) return new WebReply(403, "{\"error\":{\"code\":\"Forbidden\",\"message\":\"Caller is not authorized\"}}");
                return Inner.Send(method, url, token, json);
            }
        }

        static void Refused()
        {
            string problem;
            VaultTarget target = VaultAddress.Parse("contoso-vault", out problem);
            SomeRefused http = new SomeRefused();
            http.Inner = new MemoryVault();
            DateTime day = new DateTime(2026, 5, 4, 8, 0, 0, DateTimeKind.Utc);
            http.Inner.Add("tv-contoso", "Contoso", "{}", day);
            http.Inner.Add("tv-fabrikam", "Fabrikam", "{}", day);
            http.Inner.Add("tv-northwind", "Northwind", "{}", day);
            KeyVaultStore store = new KeyVaultStore(http, delegate { return "token"; }, target);
            int refused;
            T.Eq(3, store.GetAll(out refused).Count, "vault: every customer is read when nothing is refused");
            T.Eq(0, refused, "vault: none refused");

            http.No.Add("tv-fabrikam");
            List<VaultSecret> got = store.GetAll(out refused);
            T.Eq(2, got.Count, "vault: a customer whose secret may not be read is left out, the others are read");
            T.Eq(1, refused, "vault: and counted");
            foreach (VaultSecret s in got) T.Check(s.Name != "tv-fabrikam", "vault: the refused one is not in the list");
            T.Check(KeyVaultStore.RefusedText(1).Contains("1 customer was not read") && KeyVaultStore.RefusedText(2).Contains("2 customers were not read") && KeyVaultStore.RefusedText(0) == "", "vault: the status line says how many");

            http.No.Add("tv-contoso");
            http.No.Add("tv-northwind");
            try { store.GetAll(out refused); T.Check(false, "vault: all refused is an error"); }
            catch (VaultException ex) { T.Eq(VaultAddress.RoleText, ex.Message, "vault: all refused is the role error"); }
            T.Check(File.ReadAllText(Path.Combine("src", "Ui.CustomersVault.cs")).Contains("store.GetAll(out refused)"), "vault: Get customers reads this way");
        }
    }
}
