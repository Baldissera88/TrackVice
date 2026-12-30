namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text;
    using System.Threading;

    // 3.1.6: Sign in again really signs in again, the next customer starts without the last one's sign-in, and Add the
    // agent makes nothing in another tenant than the customer's.
    public static class V316SetupSignInTests
    {
        const string Tenant = "contoso.onmicrosoft.com", Other = "0d4c1b2a-9e8f-4a6b-8c7d-1f2e3d4c5b6a";
        const string Scope = "https://graph.microsoft.com/DeviceManagementScripts.ReadWrite.All";

        sealed class CodeWeb : IWeb
        {
            public int Given;
            public WebReply Send(WebCall c)
            {
                if (c.Url.EndsWith("/devicecode", StringComparison.Ordinal)) return new WebReply(200, "{\"device_code\":\"dc\",\"user_code\":\"ABC123\",\"verification_uri\":\"https://microsoft.com/devicelogin\",\"interval\":0,\"expires_in\":60}");
                Given++;
                string p = Convert.ToBase64String(Encoding.UTF8.GetBytes("{\"upn\":\"anna@contoso.example\"}")).Replace('+', '-').Replace('/', '_').TrimEnd('=');
                return new WebReply(200, "{\"access_token\":\"h." + p + ".t" + Given + "\",\"refresh_token\":\"r\",\"expires_in\":3600}");
            }
        }

        sealed class Plain : ICustomerProtector
        {
            public string Protect(string plain) { return plain; }
            public string Unprotect(string stored) { return stored; }
        }

        // Answers for the domain of the customer, and counts what would change something.
        sealed class TenantWeb : IWeb
        {
            public string Domain, Tid;
            public bool Down;
            public int Changes;
            public WebReply Send(WebCall c)
            {
                if (c.Method != "GET") { Changes++; return new WebReply(500, "{}"); }
                if (Down) return new WebReply(503, "");
                if (c.Url == string.Format(SetupWizard.OpenIdUrl, Domain)) return new WebReply(200, "{\"issuer\":\"https://login.microsoftonline.com/" + Tid + "/v2.0\"}");
                return new WebReply(404, "{}");
            }
        }

        public static void Run()
        {
            Again();
            AsksForTheAccount();
            Known();
            BeforeStorage();
            Moved();
            CleanStart();
            Words();
            Wiring();
        }

        static void Again()
        {
            SignIns.Clear();
            CodeWeb w = new CodeWeb();
            WebSignIn a = SignIns.Get(w, null, Tenant, Scope);
            a.Wait(a.Start(), new ManualResetEvent(false));
            string first = a.Token();
            WebSignIn azure = SignIns.Get(w, Arm.ClientId, Tenant, Arm.Scope);
            azure.Wait(azure.Start(), new ManualResetEvent(false));
            T.Check(SignIns.Get(w, null, Tenant, Scope).SignedIn, "again: signed in at first");
            WebSignIn b = SignIns.Again(w, null, Tenant, Scope);
            T.Check(!b.SignedIn && b.AskAccount && !ReferenceEquals(a, b), "again: a new sign-in that is not signed in and asks for the account");
            T.Check(!b.Quiet(), "again: the old refresh token is not used for it");
            T.Check(ReferenceEquals(b, SignIns.Get(w, null, Tenant, Scope)), "again: Retry goes on with the new one, never the kept token");
            b.Wait(b.Start(), new ManualResetEvent(false));
            T.Check(b.SignedIn && b.Token() != first, "again: another token than before");
            T.Check(SignIns.Get(w, Arm.ClientId, Tenant, Arm.Scope).SignedIn, "again: the Azure sign-in is another one and stays");
            SignIns.Clear();
        }

        static void AsksForTheAccount()
        {
            Func<string, bool> opener = BrowserLogin.Opener;
            Func<string> reader = SignInMethod.PolicyReader;
            ISettingStore store = SignInMethod.Store;
            SignIns.Clear();
            try
            {
                SignInMethod.Store = new MemorySettingStore();
                SignInMethod.PolicyReader = delegate { return null; };
                string url = "";
                BrowserLogin.Opener = delegate (string u) { url = u; return true; };
                SignInHints.Remember("graph", "anna@contoso.example");
                SignInHints.Remember("azure", "azure@contoso.example");
                CodeWeb w = new CodeWeb();
                WebSignIn s = SignIns.Get(w, null, Tenant, Scope);
                s.Begin();
                T.Check(url.Contains("login_hint=") && !url.Contains("prompt=select_account"), "account: the first sign-in to a known tenant offers the last account");
                s.CancelBrowser();
                s = SignIns.Again(w, null, Tenant, Scope);
                s.Begin();
                T.Check(url.Contains("prompt=select_account"), "account: Sign in again asks which account: " + url);
                T.Check(!url.Contains("login_hint="), "account: and does not point at the last one");
                s.CancelBrowser();
                T.Eq("azure@contoso.example", SignInHints.Get("azure"), "account: the Azure account is still offered");
            }
            finally
            {
                BrowserLogin.Opener = opener;
                SignInMethod.PolicyReader = reader;
                SignInMethod.Store = store;
                SignIns.Clear();
            }
        }

        static CustomerBook Book(string tenant)
        {
            CustomerBook b = new CustomerBook(new MemoryCustomerStorage(), new Plain());
            Customer c = new Customer();
            c.Name = "Tailspin Toys";
            c.Tenant = tenant;
            b.Add(c);
            return b;
        }

        static SetupWizardRun ForAgent(CustomerBook b, IWeb w)
        {
            bool fresh;
            return new SetupWizardRun(AddAgent.For(b.Find("Tailspin Toys"), null, DateTime.UtcNow, out fresh), w, new MemorySecrets(), new MemoryKeyStore(), b);
        }

        static SetupException Fails(Action a)
        {
            try { a(); return null; }
            catch (SetupException ex) { return ex; }
        }

        static void Known()
        {
            CustomerBook b = Book("tailspintoys.onmicrosoft.com");
            TenantWeb w = new TenantWeb();
            w.Domain = "tailspintoys.onmicrosoft.com";
            w.Tid = Other;
            SetupWizardRun r = ForAgent(b, w);
            T.Eq("tailspintoys.onmicrosoft.com", SetupWizard.KnownTenant(r.State, b), "known: the tenant of the customer in the list");
            T.Eq("", SetupWizard.KnownTenant(new SetupWizardState(), b), "known: a new customer has none yet");
            T.Eq(null, Fails(delegate { r.CheckSignIn(Other); }), "known: the customer's tenant goes on");
            SetupException ex = Fails(delegate { r.CheckSignIn(DemoWizardWeb.TenantId); });
            T.Check(ex != null && ex.Code == SetupWizard.WrongTenant && ex.Message.Contains("Tailspin Toys is in the tenant tailspintoys.onmicrosoft.com") && ex.Message.Contains("Nothing was made"), "known: another tenant is refused: " + (ex == null ? "" : ex.Message));
            T.Check(!ex.Message.Contains("another name"), "known: no advice to give another name, as the customer is chosen");
            T.Check(SetupErrorMap.Explain(ex, "use this sign-in").SignInAgain, "known: the card offers Sign in again");
            T.Check(Fails(delegate { r.CheckSignIn(""); }) != null, "known: a tenant that cannot be read is refused too");
            w.Down = true;
            T.Check(Fails(delegate { r.CheckSignIn(Other); }) != null, "known: a domain that cannot be looked up is no match");
            T.Eq(null, Fails(delegate { ForAgent(Book(""), w).CheckSignIn(Other); }), "known: a customer without a tenant is not compared here");
            T.Check(ForAgent(Book(""), w).NeedsTenantConfirm("Tailspin Toys") == false, "known: no sign-in, no question");
            T.Check(SetupWizard.QuestionStands(SetupWizard.SignIn, SetupWizard.SignIn, "Tailspin Toys", "Tailspin Toys"), "known: the question whose tenant this is can be asked on Sign in");

            // A sign-in made earlier is shown only when it is known to fit.
            T.Check(SetupWizard.FitsTenant("", Other, "x@y.z"), "fits: nothing known, nothing to compare");
            T.Check(SetupWizard.FitsTenant(Other.ToUpperInvariant(), Other, "x@y.z") && !SetupWizard.FitsTenant(Other, DemoWizardWeb.TenantId, "x@y.z"), "fits: by tenant ID");
            T.Check(SetupWizard.FitsTenant("contoso.com", Other, "anna@Contoso.com") && !SetupWizard.FitsTenant("contoso.com", Other, "anna@fabrikam.com"), "fits: by the account's own domain");
            T.Check(!SetupWizard.FitsTenant("contoso.com", Other, "anna_x#EXT#@contoso.com"), "fits: a guest account proves nothing");
        }

        static void BeforeStorage()
        {
            CustomerBook b = Book(Other);
            TenantWeb w = new TenantWeb();
            SetupWizardRun r = ForAgent(b, w);
            StoragePlan p = new StoragePlan();
            p.ForCustomer = true;
            p.Subscription = new AzureSubscription();
            p.Subscription.Id = "4f6c2e1a-0000-4000-8000-000000000001";
            p.Subscription.Name = "Northwind Production";
            p.AccountName = "sttailspintv01";
            p.ResourceGroup = "rg-trackvice-tailspin-weu";
            p.Region = "westeurope";
            p.NewGroup = true;
            T.Eq(null, p.Problem(), "storage: the plan itself is fine");
            r.State.StorageTenant = DemoWizardWeb.TenantId;
            SetupException ex = Fails(delegate { r.RunCustomerStorage(new Arm(w, delegate { return "t"; }), p, null, "3.1.6"); });
            T.Check(ex != null && ex.Code == SetupWizard.WrongTenant, "storage: refused in another tenant than the customer's");
            T.Eq(0, w.Changes, "storage: and nothing was asked to be made in Azure");
            T.Check(!r.State.StorageDone, "storage: the step is not done");
        }

        static void Moved()
        {
            SetupWizardRun r = new SetupWizardRun(new SetupWizardState(), new TenantWeb(), new MemorySecrets(), new MemoryKeyStore(), new CustomerBook(new MemoryCustomerStorage(), new Plain()));
            r.Choose(SetupDestinations.Azure);
            r.State.StorageDone = true;
            r.State.StorageAccount = "stnorthwindtv01";
            r.State.StorageTenant = DemoWizardWeb.TenantId;
            r.State.Note(SetupWizard.Storage, "Storage account stnorthwindtv01", "", "", false);
            T.Check(!r.SignedInElsewhere(DemoWizardWeb.TenantId) && r.State.StorageDone, "moved: the same tenant keeps the storage");
            T.Check(!r.SignedInElsewhere("") && r.State.StorageDone, "moved: an unknown one changes nothing");
            T.Check(r.SignedInElsewhere(Other), "moved: another tenant starts the Storage step again");
            T.Check(!r.State.StorageDone && r.State.StorageTenant == "" && r.State.StorageAccount == "" && r.State.Made.Count == 0, "moved: nothing of the first tenant is taken along");
            r.State.CustomerDone = r.State.StorageDone = true;
            r.State.StorageTenant = Other;
            T.Check(!r.SignedInElsewhere(DemoWizardWeb.TenantId) && r.State.StorageDone, "moved: a customer that is saved stays as it was made");
        }

        static void CleanStart()
        {
            SetupWizardRun r = new SetupWizardRun(new SetupWizardState(), new TenantWeb(), new MemorySecrets(), new MemoryKeyStore(), new CustomerBook(new MemoryCustomerStorage(), new Plain()));
            r.Choose(SetupDestinations.Azure);
            r.State.Customer = "Contoso";
            r.State.Tenant = r.State.ConfirmedTenant = r.State.StorageTenant = Other;
            r.State.KeepDays = 365;
            r.SignedTenantId = Other;
            r.StartOver();
            T.Check(r.SignedTenantId == "" && r.State.Tenant == "" && r.State.StorageTenant == "" && r.State.ConfirmedTenant == "" && r.State.KeepDays == 0, "clean: no tenant and no choice of the last customer");
            r.Choose(SetupDestinations.Azure);
            T.Eq(SetupWizard.SignIn, SetupWizard.Resume(r.State, new SetupWizard.Facts()), "clean: without its sign-ins the next customer opens on Sign in");
        }

        static void Words()
        {
            string s = SetupWords.SignedIn("admin@northwind.example", "Northwind Traders (northwind.onmicrosoft.com)", Other);
            T.Check(s.Contains("Signed in as admin@northwind.example.") && s.Contains("Tenant: Northwind Traders (northwind.onmicrosoft.com)") && s.Contains("Tenant ID: " + Other) && s.Contains("Choose Sign in again"), "words: account, tenant by name, ID, and how to change it");
            T.Check(!SetupWords.SignedIn("a@b.c", "", "").Contains("Tenant"), "words: no tenant is claimed when it is not known");
            WizardGate g = new WizardGate();
            g.Step = SetupWizard.SignIn;
            T.Eq(null, SetupWizard.Blocked(g), "gate: signed in goes on");
            g.OtherTenant = true;
            T.Check((SetupWizard.Blocked(g) ?? "").Contains("Sign in again"), "gate: another tenant typed since needs its own sign-in");
            g.OtherTenant = false;
            g.Question = true;
            T.Eq(SetupWizard.AnswerAbove, SetupWizard.Blocked(g), "gate: a question is answered first");
        }

        static void Wiring()
        {
            string ui = File.ReadAllText("src/Ui.SetupWizard.cs");
            T.Check(ui.Contains("bool again = IntuneReady || askGraph;") && ui.Contains("SignIns.Again(web, null, WantedTenant(), scopes)"), "window: the Intune button signs in again");
            T.Check(ui.Contains("bool again = AzureReady || askArm;") && ui.Contains("SignIns.Again(web, Arm.ClientId, want, Arm.Scope)"), "window: and so does the Azure one");
            T.Check(ui.Contains("SignInStrip(IntuneReady, null, admin, bGraph, bTenant)"), "window: Other tenant stays when signed in");
            int at = ui.IndexOf("void StartOver()", StringComparison.Ordinal);
            string over = ui.Substring(at, 900);
            T.Check(over.Contains("DropSignIns();") && over.Contains("tTenant.Text = tShare.Text"), "window: Set up another customer drops both sign-ins and the tenant");
            T.Check(ui.Contains("bool picked = state.HasStarted && PickGraph();"), "window: a new setup takes no sign-in of an earlier one");
            T.Check(ui.Contains("LeaveSignIn();") && ui.Contains("run.CheckSignIn(tid);"), "window: the tenant is checked when Sign in is left");
            // Add Intune for a customer: its run has no Sign in step, so Sign in again stays on Devices.
            T.Check(ui.Contains("if (!SetupWizard.Steps(state).Contains(SetupWizard.SignIn))"), "window: the steps of the run decide, not those of the destination");
            SetupWizardState add = new SetupWizardState();
            add.Destination = SetupDestinations.Azure;
            add.AddOnly = true;
            T.Check(!SetupWizard.Steps(add).Contains(SetupWizard.SignIn), "add only: no Sign in step to jump to");
        }
    }
}
