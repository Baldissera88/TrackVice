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

        // E: a DNS answer (filter, private endpoint, spoofed reply) or a 404 that is about the sign-in and not the account
        // must never make the wizard forget a healthy storage account and its key.
        static void StorageGoneNeedsAzure()
        {
            IWeb before = StorageReach.ControlWeb;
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
