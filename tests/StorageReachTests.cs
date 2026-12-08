namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;

    // A storage account that was deleted in Azure: the wizard checks the saved one before it trusts it, and every place
    // that reaches storage says the account does not exist instead of blaming the connection, unless the network is down.
    public static class StorageReachTests
    {
        public static void Run()
        {
            IWeb before = StorageReach.ControlWeb;
            try
            {
                Words();
                Explain();
                ErrorMap();
                Check();
                Wizard();
                CheckLine();
            }
            finally
            {
                StorageReach.ControlWeb = before;
                StorageReach.Reset();
            }
        }

        const string Host = "adatum2026.blob.core.windows.net";
        const string Dns = "Could not reach " + Host + ": The remote name could not be resolved: '" + Host + "'";

        sealed class Plain : ICustomerProtector
        {
            public string Protect(string plain) { return plain; }
            public string Unprotect(string stored) { return stored; }
        }

        // The network as the test wants it: names that are gone, whether the sign-in service is there, and Azure's answer.
        sealed class FakeWeb : IWeb
        {
            public bool Network = true;
            public readonly HashSet<string> Gone = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            public int ArmStatus = 200;
            public readonly List<WebCall> Calls = new List<WebCall>();

            public WebReply Send(WebCall c)
            {
                Calls.Add(c);
                string host = new Uri(c.Url).Host;
                if (!Network) throw new SetupException("Could not reach " + host + ": The remote name could not be resolved: '" + host + "'");
                if (Gone.Contains(host)) throw new SetupException("Could not reach " + host + ": The remote name could not be resolved: '" + host + "'");
                if (host == "management.azure.com") return new WebReply(ArmStatus, ArmStatus == 404 ? "{\"error\":{\"code\":\"ResourceNotFound\",\"message\":\"Not found.\"}}" : "{\"name\":\"adatum2026\"}");
                if (c.Method == "HEAD") return new WebReply(400, "");
                return new WebReply(200, "{}");
            }
        }

        static void Words()
        {
            T.Check(StorageReach.NameNotFound(Dns), "Storage words: a name DNS cannot find (Windows)");
            T.Check(StorageReach.NameNotFound("Could not reach x: No such host is known"), "Storage words: a name DNS cannot find (other wording)");
            T.Check(!StorageReach.NameNotFound("Could not reach x: The operation has timed out"), "Storage words: a timeout is not a missing name");
            T.Eq(Host, StorageReach.HostIn(Dns), "Storage words: the host of the message");
            T.Eq(Host, StorageReach.HostIn("The remote name could not be resolved: '" + Host + "'"), "Storage words: the quoted host");
            T.Check(StorageReach.IsStorageHost(Host, null) && !StorageReach.IsStorageHost("login.microsoftonline.com", null), "Storage words: Blob hosts only");
            T.Check(StorageReach.IsStorageHost("files.contoso.example", new string[] { "https://files.contoso.example/tv-contoso?sv=x" }), "Storage words: the customer's own storage host");
            T.Check(!StorageReach.IsStorageHost(".blob.core.windows.net", null), "Storage words: not the suffix alone");
            T.Eq("adatum2026", StorageReach.AccountOf(Host), "Storage words: the account");
        }

        static void Explain()
        {
            FakeWeb up = new FakeWeb();
            string s = StorageReach.Explain(Dns, null, up);
            T.Check(s != null && s.StartsWith("The storage account adatum2026 does not exist", StringComparison.Ordinal) && s.IndexOf("internet connection", StringComparison.OrdinalIgnoreCase) < 0, "Storage explain: the account does not exist: " + s);
            T.Check(up.Calls.Count == 1 && up.Calls[0].Url == StorageReach.ControlUrl, "Storage explain: one lookup of Microsoft's sign-in service tells the network works");
            FakeWeb down = new FakeWeb();
            down.Network = false;
            T.Check(StorageReach.Explain(Dns, null, down) == null, "Storage explain: when the sign-in service cannot be found either, it is the network");
            T.Check(StorageReach.Explain("Could not reach graph.microsoft.com: The remote name could not be resolved: 'graph.microsoft.com'", null, up) == null, "Storage explain: not for hosts that are not storage");
            T.Check(StorageReach.Explain("Could not reach " + Host + ": The operation has timed out", null, up) == null, "Storage explain: not for a timeout");
            T.Eq("Could not reach x: timed out", StorageReach.Message("Could not reach x: timed out"), "Storage explain: other messages are kept");
            T.Eq("No customer on this PC uses it.", StorageReach.CustomersLine(new List<string>()), "Storage explain: no customers");
            T.Eq("Adatum and Contoso used it: each needs a new customer code after the storage is set up again.", StorageReach.CustomersLine(new List<string> { "Adatum", "Contoso" }), "Storage explain: the customers that need a new code");
        }

        // The message of the owner's screenshot, through the wizard's error map.
        static void ErrorMap()
        {
            FakeWeb up = new FakeWeb();
            StorageReach.ControlWeb = up;
            StorageReach.Reset();
            SetupProblem p = SetupErrorMap.Explain(new SetupException(Dns), "add Adatum");
            T.Check(p.StorageGone && p.Why.Contains("does not exist") && p.Text.IndexOf("internet connection", StringComparison.OrdinalIgnoreCase) < 0, "Storage error map: the wizard says the account does not exist: " + p.Text);
            T.Check(p.Do.Contains("set up the storage again") && p.Do.Contains("new customer code"), "Storage error map: and what to do");
            FakeWeb down = new FakeWeb();
            down.Network = false;
            StorageReach.ControlWeb = down;
            StorageReach.Reset();
            p = SetupErrorMap.Explain(new SetupException(Dns), "add Adatum");
            T.Check(!p.StorageGone && p.Do.StartsWith("Check the internet connection", StringComparison.Ordinal), "Storage error map: no network is still the network");
            StorageReach.ControlWeb = up;
            StorageReach.Reset();
        }

        static OwnStorage Saved()
        {
            AzureAccount a = new AzureAccount();
            a.Name = "adatum2026";
            a.BlobEndpoint = "https://" + Host + "/";
            a.Location = "westeurope";
            a.Id = Arm.AccountId("2f6c1e8a-4b3d-4e5f-9a7c-1d2e3f4a5b6c", "rg-trackvice", "adatum2026");
            return OwnStorage.Make(a, Convert.ToBase64String(new byte[64]), "Adatum", DateTime.UtcNow);
        }

        static List<Customer> Customers()
        {
            Customer m = new Customer();
            m.Name = "Adatum";
            m.AgentLocation = "https://" + Host + "/tv-adatum?sv=2023-01-03&sig=x";
            Customer o = new Customer();
            o.Name = "Other";
            o.AgentLocation = "https://othertrackvice.blob.core.windows.net/tv-other?sig=y";
            return new List<Customer> { m, o };
        }

        static void Check()
        {
            OwnStorage own = Saved();
            FakeWeb w = new FakeWeb();
            Arm arm = new Arm(w, delegate { return "token"; });
            StorageCheck c = StorageReach.Check(own, w, arm, Customers());
            T.Check(c.Health == StorageHealth.Ok, "Storage check: Azure has it");
            w.ArmStatus = 404;
            c = StorageReach.Check(own, w, arm, Customers());
            T.Check(c.Gone && c.AzureSaid && c.Headline == "The storage account adatum2026 is no longer in Azure.", "Storage check: Azure says it is gone");
            T.Check(c.Customers.Count == 1 && c.Customers[0] == "Adatum", "Storage check: the customers that used it");
            bool keySent = false;
            foreach (WebCall x in w.Calls) if (x.Url.Contains("sig=") || x.Headers.ContainsKey("x-ms-version")) keySent = true;
            T.Check(!keySent, "Storage check: no link or key is sent to check");

            FakeWeb dns = new FakeWeb();
            dns.Gone.Add(Host);
            c = StorageReach.Check(own, dns, null, Customers());
            T.Check(c.Gone && !c.AzureSaid && c.Why.StartsWith("DNS cannot find " + Host, StringComparison.Ordinal), "Storage check: without a sign-in, DNS says it is gone");
            FakeWeb fine = new FakeWeb();
            T.Check(StorageReach.Check(own, fine, null, null).Health == StorageHealth.Ok, "Storage check: the name is found");
            FakeWeb off = new FakeWeb();
            off.Network = false;
            c = StorageReach.Check(own, off, null, null);
            T.Check(c.Health == StorageHealth.Unreachable && c.Why.Contains("internet connection"), "Storage check: no network is not a deleted account");
            T.Check(StorageReach.Check(null, fine, null, null).Health == StorageHealth.NotChecked, "Storage check: nothing saved, nothing to check");
        }

        static void Wizard()
        {
            FakeWeb w = new FakeWeb();
            w.Gone.Add(Host);
            MemorySecrets sec = new MemorySecrets();
            Saved().Save(sec);
            CustomerBook book = new CustomerBook(new MemoryCustomerStorage(), new Plain());
            foreach (Customer c in Customers()) book.Add(c);
            SetupWizardRun run = new SetupWizardRun(new SetupWizardState(), w, sec, new MemoryKeyStore(), book);
            run.Choose(SetupDestinations.Azure);
            // Hosted storage is the second choice of the Storage step; the customer's own Azure is the default.
            run.ChoosePlace(SetupWizard.PlaceYours);
            SetupWizard.Facts f = new SetupWizard.Facts();
            f.StorageSaved = true;
            f.KeyKept = true;
            SetupWizard.Resume(run.State, f);
            T.Check(run.State.StorageDone, "Storage wizard: a saved storage counts as done until it is checked");
            StorageCheck check = run.CheckStorage(null);
            T.Check(check.Gone && !check.Confirmed && run.State.StorageDone, "Storage wizard: DNS alone does not take the Storage step back");
            T.Check(!run.ForgetStorage(check) && run.Own != null, "Storage wizard: DNS alone does not forget the saved storage");
            w.ArmStatus = 404;
            check = run.CheckStorage(new Arm(w, delegate { return "token"; }));
            T.Check(check.Confirmed && !run.State.StorageDone, "Storage wizard: Azure's answer takes the Storage step back");
            string forget = SetupWizardRun.ForgetText(run.Own, check);
            T.Check(forget.Contains("adatum2026") && forget.Contains("account key") && forget.Contains("Nothing in Azure is changed") && forget.Contains("Adatum used it"), "Storage wizard: the question names what is forgotten and who needs a new code");
            T.Check(run.ForgetStorage(check), "Storage wizard: forgotten after Azure said so");
            T.Check(run.Own == null, "Storage wizard: Set up storage again forgets the saved storage");
            f.StorageSaved = false;
            f.AzureSignedIn = true;
            T.Eq(SetupWizard.Storage, SetupWizard.Resume(run.State, f), "Storage wizard: and the Storage step opens to find or make one");
            T.Eq(2, book.All.Count, "Storage wizard: the customers stay");
        }

        static void CheckLine()
        {
            StorageReach.ControlWeb = new FakeWeb();
            StorageReach.Reset();
            Customer c = Customers()[0];
            CheckLine l = SetupCheck.StorageLine(c, null, new StoreException(Dns));
            T.Check(l.Level == CheckLevel.Bad && l.Title == "The storage account is gone" && l.ActionId == SetupCheck.DoWizard && l.Action == "Set up storage again", "Check my setup: the storage account is gone, with the way to set it up again");
            T.Check(l.Detail.Contains("does not exist") && l.Detail.Contains("new customer code"), "Check my setup: what it means for the customer");
            l = SetupCheck.StorageLine(c, null, new StoreException("Could not reach " + Host + ": The operation has timed out"));
            T.Check(l.Title == "Hosted storage cannot be read", "Check my setup: other failures as before");
        }
    }
}
