namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;

    // Third security pass: abuse scenarios across the product (a user on the device, a stolen device secret, a hostile
    // tenant, a colleague or a file sent in, the network) and the code new in 2.2.1.
    public static class ThirdPassTests
    {
        public static void Run()
        {
            StorageGoneNeedsAzure();
            VaultChangesAsked();
            ShortShareNames();
        }

        // Azure Resource Manager as the test wants it; every Blob name is missing in DNS.
        sealed class ArmWeb : IWeb
        {
            public int Status = 404;
            public string Code = "ResourceNotFound";

            public WebReply Send(WebCall c)
            {
                string host = new Uri(c.Url).Host;
                if (host == "management.azure.com") return new WebReply(Status, Status == 200 ? "{\"name\":\"mansoft2026\"}" : "{\"error\":{\"code\":\"" + Code + "\",\"message\":\"x\"}}");
                if (host.EndsWith(".blob.core.windows.net", StringComparison.Ordinal)) throw new SetupException("Could not reach " + host + ": The remote name could not be resolved: '" + host + "'");
                return new WebReply(200, "{}");
            }
        }

        static OwnStorage Saved()
        {
            AzureAccount a = new AzureAccount();
            a.Name = "mansoft2026";
            a.BlobEndpoint = "https://mansoft2026.blob.core.windows.net/";
            a.Location = "westeurope";
            a.Id = Arm.AccountId("2f6c1e8a-4b3d-4e5f-9a7c-1d2e3f4a5b6c", "rg-trackvice", "mansoft2026");
            return OwnStorage.Make(a, Convert.ToBase64String(new byte[64]), "Mansoft", DateTime.UtcNow);
        }

        sealed class NoProtect : ICustomerProtector
        {
            public string Protect(string plain) { return plain; }
            public string Unprotect(string stored) { return stored; }
        }

        static string CodeWith(string upload, string agent, string alert)
        {
            CustomerCode c = new CustomerCode();
            c.Name = "Contoso";
            c.Upload = upload;
            c.Agent = agent;
            c.Key = VaultCustomerTests.UpdateKey();
            c.Alert = alert;
            return c.ToString();
        }

        // D: a colleague who may set one secret in the shared vault changes where this PC connects (a share opened with the
        // Windows sign-in) or where the customer's devices upload (the kept code goes into the customer's script).
        static void VaultChangesAsked()
        {
            const string up = "https://contosoagents.blob.core.windows.net/tv-contoso?si=upload&sv=2022-11-02&sr=c&sig=AAAA";
            const string agent = "https://contosoagents.blob.core.windows.net/trackvice-agent?sp=r&sig=BBBB";
            CustomerBook book = new CustomerBook(new MemoryCustomerStorage(), new NoProtect());
            Customer c = new Customer();
            c.Name = "Contoso";
            c.AgentLocation = "https://contosoagents.blob.core.windows.net/tv-contoso?sp=rl&sig=CCCC";
            book.Add(c);
            MemorySecrets codes = new MemorySecrets();
            CustomerCodes.Save(codes, "Contoso", CodeWith(up, agent, null));
            string key = VaultCustomerTests.UpdateKey();

            Customer same = c.Copy();
            VaultSecret s = new VaultSecret();
            s.Name = VaultCustomers.SecretName("Contoso");
            s.Value = VaultCustomers.ToValue(same, CodeWith(up.Replace("AAAA", "DDDD"), agent, null));
            T.Eq(0, VaultCustomers.Changes(book, new VaultSecret[] { s }, codes, key).Count, "Third pass vault: a new token for the same places asks nothing");

            Customer share = c.Copy();
            share.AgentLocation = @"\\evil.example\loot";
            s.Value = VaultCustomers.ToValue(share, null);
            List<string> l = VaultCustomers.Changes(book, new VaultSecret[] { s }, codes, key);
            T.Check(l.Count == 1 && l[0].Contains("evil.example"), "Third pass vault: a share the vault points to is asked about: " + string.Join(" / ", l.ToArray()));

            s.Value = VaultCustomers.ToValue(same, CodeWith("https://attacker.blob.core.windows.net/loot?sv=2022-11-02&sr=c&sig=EEEE", agent, "https://attacker.example/hook?sig=FFFF"));
            l = VaultCustomers.Changes(book, new VaultSecret[] { s }, codes, key);
            string all = string.Join(" / ", l.ToArray());
            T.Check(l.Count == 2 && all.Contains("devices upload to https://attacker.blob.core.windows.net/loot") && all.Contains("alerts to https://attacker.example/hook") && all.IndexOf("EEEE", StringComparison.Ordinal) < 0 && all.IndexOf("FFFF", StringComparison.Ordinal) < 0,
                "Third pass vault: a customer code that sends the devices elsewhere is asked about, without its tokens: " + all);

            VaultSecret other = new VaultSecret();
            other.Name = VaultCustomers.SecretName("Fabrikam");
            other.Value = s.Value;
            T.Eq(0, VaultCustomers.Changes(book, new VaultSecret[] { other }, codes, key).Count, "Third pass vault: a secret that holds another customer is not read at all");
            T.Check(VaultCustomers.Changes(book, new VaultSecret[] { s }, codes, "another-key").Count == 0, "Third pass vault: a code that is not kept is not asked about");
        }

        // D/A: a share by a name without a domain is looked up on the local network where DNS cannot find it (LLMNR, NetBIOS):
        // whoever answers gets the sign-in of this PC or of a device. Check my setup says so.
        static void ShortShareNames()
        {
            T.Eq("FS01", ShareStorage.ShortServer(@"\\FS01\TrackVice$\Contoso"), "Third pass share: a short server name is found");
            T.Eq("fs01", ShareStorage.ShortServer(@"\\fs01\TrackVice"), "Third pass share: the name as written");
            T.Check(ShareStorage.ShortServer(@"\\fs01.contoso.local\TrackVice") == null, "Third pass share: a full name is fine");
            T.Check(ShareStorage.ShortServer(@"\\10.1.2.3\TrackVice") == null, "Third pass share: an IP address is fine");
            T.Check(ShareStorage.ShortServer(@"C:\TrackVice") == null && ShareStorage.ShortServer("https://x.blob.core.windows.net/c") == null && ShareStorage.ShortServer(null) == null, "Third pass share: not a share");
            Customer c = new Customer();
            c.Name = "Contoso";
            c.AgentLocation = @"\\FS01\TrackVice$\Contoso";
            CheckLine l = SetupCheck.StorageLine(c, new List<StoreEntry>(), null);
            T.Check(l.Level == CheckLevel.Warn && l.Title.StartsWith("The file share", StringComparison.Ordinal) && l.Detail.Contains("without its domain") && l.Detail.Contains("fs01.contoso.local"), "Third pass share: Check my setup warns about a short name: " + l.Detail);
            c.AgentLocation = @"\\fs01.contoso.local\TrackVice$\Contoso";
            T.Eq(CheckLevel.Good, SetupCheck.StorageLine(c, new List<StoreEntry>(), null).Level, "Third pass share: a full name is good");
        }

        // E: a DNS answer (filter, private endpoint, spoofed reply) or a 404 that is about the sign-in and not the account
        // must never make the wizard forget a healthy storage account and its key.
        static void StorageGoneNeedsAzure()
        {
            IWeb before = StorageReach.ControlWeb;
            HttpWeb real = before as HttpWeb;
            T.Check(real != null && real.TimeoutMs <= 10000 && new HttpWeb().TimeoutMs == 300000, "Third pass storage: the control lookup gives up within seconds, the setup calls keep their time");
            try
            {
                ArmWeb w = new ArmWeb();
                StorageReach.ControlWeb = w;
                StorageReach.Reset();
                OwnStorage own = Saved();
                Arm arm = new Arm(w, delegate { return "token"; });

                StorageCheck c = StorageReach.Check(own, w, null, null);
                T.Check(c.Gone && !c.Confirmed, "Third pass storage: DNS alone is not a confirmed loss");
                T.Check(c.Headline.StartsWith("DNS cannot find", StringComparison.Ordinal), "Third pass storage: DNS alone does not say 'no longer in Azure': " + c.Headline);

                foreach (string code in new string[] { "SubscriptionNotFound", "InvalidAuthenticationTokenTenant", "NotFound", "" })
                {
                    w.Code = code;
                    c = StorageReach.Check(own, w, arm, null);
                    T.Check(!c.Confirmed && !c.AzureSaid, "Third pass storage: a 404 with code '" + code + "' is not a deleted account");
                }
                w.Code = "ResourceGroupNotFound";
                T.Check(StorageReach.Check(own, w, arm, null).Confirmed, "Third pass storage: a deleted resource group is a deleted account");
                w.Code = "ResourceNotFound";
                T.Check(StorageReach.Check(own, w, arm, null).Confirmed, "Third pass storage: a deleted account");

                MemorySecrets sec = new MemorySecrets();
                own.Save(sec);
                SetupWizardRun run = new SetupWizardRun(new SetupWizardState(), w, sec, new MemoryKeyStore(), null);
                StorageCheck dns = run.CheckStorage(null);
                T.Check(!run.ForgetStorage(dns) && run.Own != null && run.Own.KeyKept, "Third pass storage: the wizard keeps the storage and its key on DNS alone");
                T.Check(!run.ForgetStorage(null) && run.Own != null, "Third pass storage: no check, nothing forgotten");
                StorageCheck other = new StorageCheck();
                other.Health = StorageHealth.Gone;
                other.AzureSaid = true;
                other.Account = "someoneelse";
                T.Check(!run.ForgetStorage(other) && run.Own != null, "Third pass storage: a check of another account forgets nothing");
                w.Status = 200;
                StorageCheck ok = run.CheckStorage(arm);
                T.Check(ok.Health == StorageHealth.Ok && !run.ForgetStorage(ok) && run.Own != null, "Third pass storage: Azure says it is there: kept");
                w.Status = 404;
                StorageCheck sure = run.CheckStorage(arm);
                T.Check(sure.Confirmed && run.ForgetStorage(sure) && run.Own == null, "Third pass storage: forgotten only after Azure said it is gone");
            }
            finally
            {
                StorageReach.ControlWeb = before;
                StorageReach.Reset();
            }
        }
    }
}
