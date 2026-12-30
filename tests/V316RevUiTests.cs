namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text;
    using System.Threading;

    // 3.1.6, the flows from the first start to a working customer, where the changes of several areas meet: the sign-ins
    // that are kept under the tenant of a customer, the quick look at Intune in Manage customers, the sign-in errors,
    // diagnostics, and the words a person reads on the way.
    public static class V316RevUiTests
    {
        const string TenantA = "0d4c1b2a-9e8f-4a6b-8c7d-1f2e3d4c5b6a", TenantB = "1e5d2c3b-0f9a-4b7c-9d8e-2a3f4e5d6c7b";
        const string DomainA = "contoso.onmicrosoft.com", DomainB = "fabrikam.onmicrosoft.com";

        // Signs in at once, and gives a token of the tenant in the address: a sign-in asked for a tenant belongs to it, and
        // one asked for no tenant goes to the home tenant of the account.
        sealed class TenantsWeb : IWeb
        {
            public string Home = TenantA;
            public string Refuse;
            public int Given;
            public WebReply Send(WebCall c)
            {
                if (c.Url.EndsWith("/devicecode", StringComparison.Ordinal)) return new WebReply(200, "{\"device_code\":\"dc\",\"user_code\":\"ABC123\",\"verification_uri\":\"https://microsoft.com/devicelogin\",\"interval\":0,\"expires_in\":60}");
                if (Refuse != null) return new WebReply(400, "{\"error\":\"invalid_grant\",\"error_description\":" + SetupJson.Write(Refuse) + "}");
                Given++;
                string tid = c.Url.Contains("/" + DomainA + "/") ? TenantA : c.Url.Contains("/" + DomainB + "/") ? TenantB : Home;
                string p = Convert.ToBase64String(Encoding.UTF8.GetBytes("{\"upn\":\"anna@contoso.example\",\"tid\":\"" + tid + "\"}")).Replace('+', '-').Replace('/', '_').TrimEnd('=');
                return new WebReply(200, "{\"access_token\":\"h." + p + ".t" + Given + "\",\"refresh_token\":\"r\",\"expires_in\":3600}");
            }
        }

        public static void Run()
        {
            QuickLook();
            AgainReplacesOne();
            UnknownCode();
            EveryCodeHasAStep();
            Diagnostics();
            LeftBehind();
            LongWait();
            Words();
            Wiring();
        }

        static WebSignIn SignedIn(IWeb w, string tenant, string scopes)
        {
            WebSignIn s = SignIns.Get(w, null, tenant, scopes);
            s.Wait(s.Start(), new ManualResetEvent(false));
            return s;
        }

        static CustomerWay Way(string name, string tenantId, string script)
        {
            CustomerWay x = new CustomerWay();
            x.Customer = name;
            x.Intune = true;
            x.ScriptId = script;
            x.ScriptTenant = tenantId;
            return x;
        }

        static string TenantOf(WebSignIn g)
        {
            return AddCustomerRun.TenantOf(g.HeldToken());
        }

        // Set up a customer keeps its sign-in under the tenant of the customer. The quick look in Manage customers finds it
        // there, and asks each sign-in only about the customers of its own tenant.
        static void QuickLook()
        {
            SignIns.Clear();
            try
            {
                TenantsWeb w = new TenantsWeb();
                List<CustomerWay> ways = new List<CustomerWay>();
                ways.Add(Way("Contoso", TenantA, "s-a"));
                ways.Add(Way("Fabrikam", TenantB, "s-b"));
                CustomerWay myself = Way("Adatum", TenantA, "s-c");
                myself.IntuneMyself = true;
                ways.Add(myself);
                T.Eq(0, SignIns.GraphHeld(w, IntuneSetup.Scopes).Count, "look: nobody signed in, nothing held");

                SignedIn(w, DomainA, IntuneSetup.Scopes);
                T.Check(!SignIns.Has(w, null, "", IntuneSetup.Scopes), "look: the sign-in of a known tenant is not kept under 'any tenant'");
                List<WebSignIn> held = SignIns.GraphHeld(w, IntuneSetup.Scopes);
                T.Eq(1, held.Count, "look: it is found all the same");
                List<LiveCheck> checks = CustomerWays.LiveChecks(ways, held, TenantOf);
                T.Check(checks.Count == 1 && checks[0].Tenant == TenantA && checks[0].Customers.Count == 1 && checks[0].Customers[0].Customer == "Contoso", "look: the customer of that tenant is checked, and only it");

                // A consultant with two customers in two tenants, signed in to both in this run.
                SignedIn(w, DomainB, IntuneSetup.Scopes);
                checks = CustomerWays.LiveChecks(ways, SignIns.GraphHeld(w, IntuneSetup.Scopes), TenantOf);
                T.Eq(2, checks.Count, "look: two tenants, two looks");
                foreach (LiveCheck c in checks)
                {
                    T.Eq(c.Tenant, TenantOf(c.SignIn), "look: " + c.Tenant + " is asked with the sign-in of that tenant");
                    foreach (CustomerWay x in c.Customers) T.Eq(c.Tenant, x.ScriptTenant, "look: " + x.Customer + " is asked about in its own tenant only");
                    T.Check(CustomerWays.IntuneThere(c.Customers[0], c.Tenant, c.Customers[0].ScriptId) == true, "look: the answer counts for " + c.Customers[0].Customer);
                }
                T.Check(CustomerWays.IntuneThere(ways[1], TenantA, "s-b") == null, "look: another tenant says nothing about a customer");

                // The same tenant under two names is asked once; a sign-in whose tenant cannot be read is left out.
                SignedIn(w, "", IntuneSetup.Scopes);
                T.Eq(3, SignIns.GraphHeld(w, IntuneSetup.Scopes).Count, "look: three sign-ins are held");
                T.Eq(2, CustomerWays.LiveChecks(ways, SignIns.GraphHeld(w, IntuneSetup.Scopes), TenantOf).Count, "look: a tenant is asked once");
                T.Eq(0, CustomerWays.LiveChecks(ways, SignIns.GraphHeld(w, IntuneSetup.Scopes), delegate (WebSignIn g) { throw new InvalidOperationException("x"); }).Count, "look: a token that cannot be read asks nothing");
                T.Eq(0, CustomerWays.LiveChecks(ways, SignIns.GraphHeld(w, IntuneSetup.Scopes), delegate (WebSignIn g) { return ""; }).Count, "look: no tenant, no look");

                // A sign-in that only reads (the Intune only way) cannot list scripts and is not used; nor is the Azure one.
                SignIns.Clear();
                SignedIn(w, DomainA, GraphClient.Scope);
                WebSignIn azure = SignIns.Get(w, Arm.ClientId, DomainA, Arm.Scope);
                azure.Wait(azure.Start(), new ManualResetEvent(false));
                T.Eq(0, SignIns.GraphHeld(w, IntuneSetup.Scopes).Count, "look: a read-only sign-in and the Azure sign-in are not taken for it");
                T.Eq(0, SignIns.GraphHeld(new TenantsWeb(), GraphClient.Scope).Count, "look: a sign-in of the demo is not one of the live window");
            }
            finally { SignIns.Clear(); }
        }

        // Sign in again for one customer's tenant: that sign-in goes, the other tenant's and the Azure one stay.
        static void AgainReplacesOne()
        {
            SignIns.Clear();
            try
            {
                TenantsWeb w = new TenantsWeb();
                WebSignIn a = SignedIn(w, DomainA, IntuneSetup.Scopes), b = SignedIn(w, DomainB, IntuneSetup.Scopes);
                WebSignIn azure = SignIns.Get(w, Arm.ClientId, DomainA, Arm.Scope);
                azure.Wait(azure.Start(), new ManualResetEvent(false));
                string tokenB = b.Token();
                WebSignIn again = SignIns.Again(w, null, DomainA, IntuneSetup.Scopes);
                T.Check(!again.SignedIn && !ReferenceEquals(again, a), "again: the sign-in of that tenant is a new one");
                T.Check(ReferenceEquals(b, SignIns.Get(w, null, DomainB, IntuneSetup.Scopes)) && b.SignedIn && b.Token() == tokenB, "again: the other customer's sign-in is the same as before");
                T.Check(SignIns.Get(w, Arm.ClientId, DomainA, Arm.Scope).SignedIn, "again: the Azure sign-in stays");
                List<WebSignIn> held = SignIns.GraphHeld(w, IntuneSetup.Scopes);
                T.Check(held.Count == 1 && TenantOf(held[0]) == TenantB, "again: until it has worked, only the other tenant can be looked at");
                again.Wait(again.Start(), new ManualResetEvent(false));
                T.Eq(2, SignIns.GraphHeld(w, IntuneSetup.Scopes).Count, "again: after it, both are there");
            }
            finally { SignIns.Clear(); }
        }

        const string Raw50199 = "AADSTS50199: For security reasons, user confirmation is required for this request. Please repeat the request allowing user interaction.\r\nTrace ID: 3f1c2b7a-5d4e-4f6a-9b8c-0a1b2c3d4e00\r\nCorrelation ID: 7e6d5c4b-3a2f-4e1d-8c9b-0f1e2d3c4b00\r\nTimestamp: 2026-12-29 09:14:02Z";

        // A code without a sentence of its own: a neutral text with Microsoft's first line and the code. Never the JSON.
        static void UnknownCode()
        {
            string app = SetupErrors.AppName(GraphClient.DefaultClientId);
            string finished = BrowserErrors.Describe("invalid_grant", Raw50199, app, "DeviceManagementManagedDevices.Read.All");
            string panel = AadErrors.Panel(Raw50199, "", "", GraphClient.Scope);
            T.Eq(finished, panel, "unknown: the same after a browser and a code");
            T.Eq(finished, AadErrors.Panel(finished, "", "", GraphClient.Scope), "unknown: a finished sentence stays as it is");
            T.Check(panel.StartsWith("Microsoft refused the sign-in.", StringComparison.Ordinal) && panel.EndsWith("Microsoft's code: AADSTS50199.", StringComparison.Ordinal), "unknown: neutral, and it ends with the code: " + panel);
            T.Check(panel.Contains("Microsoft says: For security reasons") && !panel.Contains("AADSTS50199:") && !panel.Contains("Trace ID") && !panel.Contains("Correlation"), "unknown: Microsoft's first line, without its IDs");
            T.Check(!panel.Contains("tenant in Settings") && !panel.Contains("consent"), "unknown: no advice that belongs to another code");
            T.Check(!AadErrors.PanelWithAdmin(Raw50199, "", "", GraphClient.Scope).Contains(AdminConsent.CopyLabel), "unknown: the message to the administrator is not offered as the cure");
            T.Check(BrowserErrors.Unknown(50199, "").Contains("Microsoft's code: AADSTS50199.") && !BrowserErrors.Unknown(50199, "").Contains("Microsoft says"), "unknown: no line of Microsoft, still the code");

            // The answer itself as JSON, HTML or a list is never the text of the panel.
            string json = "{\"error\":\"invalid_grant\",\"error_description\":\"AADSTS53003: Access has been blocked by Conditional Access policies.\\r\\nTrace ID: 1\",\"error_codes\":[53003]}";
            string fromJson = AadErrors.Panel(json, "", "", GraphClient.Scope);
            T.Check(fromJson.StartsWith("A Conditional Access policy", StringComparison.Ordinal) && !fromJson.Contains("{") && !fromJson.Contains("error_codes"), "json: its description is explained: " + fromJson);
            foreach (string bad in new string[] { "{\"error\":\"server_error\"}", "{not json", "[1,2]", "<html><body>Proxy</body></html>" })
                T.Eq(AadErrors.NotReadable, AadErrors.Panel(bad, "", "", GraphClient.Scope), "json: not shown: " + bad);
            T.Check(AadErrors.NotReadable.Contains("Copy diagnostics"), "json: the text names where the answer is");

            // The sign-in with a code in Set up a customer says the same sentence, not Microsoft's text with its IDs.
            SignIns.Clear();
            try
            {
                TenantsWeb w = new TenantsWeb();
                w.Refuse = Raw50199;
                WebSignIn s = SignIns.Get(w, null, DomainA, IntuneSetup.Scopes);
                string said = "";
                try { s.Wait(s.Start(), new ManualResetEvent(false)); }
                catch (SetupException ex) { said = ex.Message; }
                T.Check(said.StartsWith("Microsoft refused the sign-in.", StringComparison.Ordinal) && said.Contains("AADSTS50199") && !said.Contains("Trace ID"), "unknown: the code sign-in of the setup says it too: " + said);
                w.Refuse = "AADSTS53003: Access has been blocked.\r\nTrace ID: 1";
                said = "";
                try { s.Wait(s.Start(), new ManualResetEvent(false)); }
                catch (SetupException ex) { said = ex.Message; }
                T.Check(said.StartsWith("A Conditional Access policy", StringComparison.Ordinal), "known: a code with a sentence keeps it: " + said);
            }
            finally { SignIns.Clear(); }
        }

        // Each code that has a sentence says what to do next, in words that fit the code.
        static void EveryCodeHasAStep()
        {
            string[] want =
            {
                "65001", "Then sign in again", "90094", "Then sign in again", "50011", "or sign in with a code", "65004", "Sign in again and accept", "700016", "Check the Client ID",
                "7000218", "set Allow public client flows to Yes", "53003", "An administrator can find the policy", "53000", "Sign in from a PC that Intune reports as compliant", "50076", "Finish it in the browser",
                "50079", "Finish it in the browser", "50105", "An administrator can add the account", "70011", "add it under API permissions", "50020", "Sign in with an account of the tenant",
                "90002", "Check the tenant ID or domain", "50059", "Enter the tenant ID or domain", "50034", "Check the name you typed", "50053", "Wait a while and try again", "50055", "Change it in the browser",
                "50057", "Sign in with another account", "50126", "Sign in again", "50072", "Sign in again and finish it", "50074", "Sign in again and finish it", "50078", "Sign in again and finish it",
                "50158", "finish every step", "50173", "Sign in again", "53001", "Sign in from a PC that is", "53002", "An administrator can allow it", "53004", "Ask an administrator", "530032", "An administrator can find it",
                "70008", "Sign in again", "700082", "Sign in again", "70043", "Sign in again", "90072", "ask an administrator to invite", "90095", "Send an administrator", "500011", "check the tenant in Settings", "900023", "Check it in Settings",
            };
            string app = SetupErrors.AppName(GraphClient.DefaultClientId);
            for (int i = 0; i < want.Length; i += 2)
            {
                string s = SetupErrors.SignIn("x", "AADSTS" + want[i] + ": words about a tenant, consent and a code that expired.\r\nTrace ID: 1", app, "DeviceManagementManagedDevices.Read.All");
                T.Check(s != null && s.Contains(want[i + 1]), "step " + want[i] + ": says " + want[i + 1] + ": " + s);
                T.Check(s != null && s.EndsWith("Microsoft's code: AADSTS" + want[i] + ".", StringComparison.Ordinal) && !s.Contains("Trace ID") && !s.Contains("words about"), "step " + want[i] + ": ends with the code, without Microsoft's text");
            }
            // A missing device state is not a missing consent: the message to the administrator is not the cure there.
            foreach (int n in new int[] { 53000, 53001, 53003, 50076, 50126, 50057 })
                T.Check(!AadErrors.PanelWithAdmin("AADSTS" + n + ": x", "", "", GraphClient.Scope).Contains(AdminConsent.CopyLabel), "step " + n + ": Copy message to admin is not named as the way out");
            foreach (int n in new int[] { 65001, 90094, 90095 })
                T.Check(AadErrors.PanelWithAdmin("AADSTS" + n + ": x", "", "", GraphClient.Scope).Contains(AdminConsent.CopyLabel), "step " + n + ": Copy message to admin is the way out");
        }

        const string Jwt = "eyJ0eXAiOiJKV1QiLCJhbGciOiJSUzI1NiJ9.eyJhdWQiOiJodHRwczovL2dyYXBoLm1pY3Jvc29mdC5jb20ifQ.c2lnbmF0dXJlc2lnbmF0dXJl";

        static void Diagnostics()
        {
            // A failed sign-in: what an administrator needs to find it in the sign-in logs, and no token.
            DateTime at = new DateTime(2026, 12, 29, 9, 14, 2, DateTimeKind.Utc);
            string d = AadErrors.Diagnostics(Raw50199 + " " + Jwt + " refresh_token=0.AAAA-secret_value", DomainA, "", GraphClient.Scope, at);
            T.Check(d.Contains("Microsoft's code: AADSTS50199") && d.Contains("Trace ID: 3f1c2b7a-5d4e-4f6a-9b8c-0a1b2c3d4e00") && d.Contains("Correlation ID:") && d.Contains("Timestamp:"), "diagnostics: the code and Microsoft's IDs for the sign-in logs: " + d);
            T.Check(d.Contains("App: " + SignInText.GraphApp) && d.Contains("Tenant asked for: " + DomainA) && d.Contains("DeviceManagementManagedDevices.Read.All") && d.Contains("2026-12-29 09:14:02 UTC"), "diagnostics: which app, tenant and permissions, and when");
            T.Check(!d.Contains("eyJ0eXAi") && !d.Contains("secret_value") && d.Contains("{token}"), "diagnostics: no token");
            T.Check(AadErrors.Diagnostics("x", "", "", GraphClient.Scope, at).Contains("Tenant asked for: the tenant of the account"), "diagnostics: no tenant set is said so");
            T.Check(AadErrors.DiagCopied.Contains("trace ID") && AadErrors.DiagCopied.Contains("no token") && !AadErrors.DiagCopied.Contains("no device, user or ID"), "diagnostics: the line after the copy says what is in it");

            // A read that failed: the raw answer is in it, and a value named as a token is not.
            GraphException g = new GraphException("Access denied for ada@contoso.com " + Jwt, 403);
            g.Request = "https://graph.microsoft.com/beta/deviceManagement/autopilotEvents?$skiptoken=abc123secret";
            g.Code = "Forbidden";
            g.Raw = "{\"error\":{\"code\":\"Forbidden\",\"message\":\"user 6b1d3a5e-2f48-4c97-a0be-5d7e9f1c3a24 ada@contoso.com Bearer " + Jwt + " refresh_token=0.AAAA-secret_value\",\"access_token\":\"plainsecret123\"}}";
            string r = GraphClientDiag.Text("Autopilot in Intune", g, at);
            T.Check(r.Contains("HTTP 403") && r.Contains("/deviceManagement/autopilotEvents") && r.Contains("Raw answer:"), "read: the real answer is there: " + r);
            foreach (string secret in new string[] { "eyJ0eXAi", "secret_value", "plainsecret123", "abc123secret", "ada@contoso.com", "6b1d3a5e" })
                T.Check(!r.Contains(secret), "read: no token, user or ID: " + secret);
            T.Eq("The password of the account has expired.", MobileDiag.NoTokens("The password of the account has expired."), "tokens: a sentence about a password stays");
            T.Eq("code=AB12 refresh_token={token}&x=1", MobileDiag.NoTokens("code=AB12 refresh_token=0.AbCd-ef_gh&x=1"), "tokens: only the value of a named token goes");
        }

        // Signing in to another tenant halfway leaves a storage account in the first one: the person is told which.
        static void LeftBehind()
        {
            SetupWizardRun r = new SetupWizardRun(new SetupWizardState(), new TenantsWeb(), new MemorySecrets(), new MemoryKeyStore(), new CustomerBook(new MemoryCustomerStorage(), new PlainProtector()));
            r.Choose(SetupDestinations.Azure);
            r.State.StorageDone = true;
            r.State.StorageAccount = "stnorthwindtv01";
            r.State.StorageTenant = TenantA;
            T.Check(!r.SignedInElsewhere(TenantA) && r.LeftBehind == "", "left: the same tenant leaves nothing");
            T.Check(r.SignedInElsewhere(TenantB) && r.LeftBehind == "stnorthwindtv01", "left: the account made in the first tenant is named");
            string t = SetupWizardRun.LeftBehindText(r.LeftBehind);
            T.Check(t.Contains("stnorthwindtv01") && t.Contains("stays there") && t.Contains("delete it in the Azure portal"), "left: what it is and what to do with it: " + t);
            r.State.StorageTenant = TenantA;
            T.Check(r.SignedInElsewhere(TenantB) && r.LeftBehind == "", "left: a tenant that was only signed in to, with nothing made, leaves nothing");
        }

        // Microsoft Graph may ask to wait for up to a day: a time on another day is written with its day.
        static void LongWait()
        {
            DateTime now = new DateTime(2026, 12, 29, 14, 0, 0, DateTimeKind.Local);
            T.Eq("14:32", GraphClientErrors.At(now.AddMinutes(32), now), "wait: today, the hour is enough");
            T.Eq("30 Dec 13:00", GraphClientErrors.At(now.AddHours(23), now), "wait: tomorrow has its day");
            T.Eq("30 Dec 00:05", GraphClientErrors.At(now.Date.AddDays(1).AddMinutes(5), now), "wait: just after midnight is another day too");
            DateTime utc = DateTime.UtcNow, until = utc.AddHours(26);
            GraphWaitException w = new GraphWaitException("x", 429, until, TimeSpan.FromHours(26));
            string line = GraphClientErrors.WaitLine(w, null);
            T.Check(line.Contains("reads again at " + until.ToLocalTime().ToString("d MMM HH:mm", System.Globalization.CultureInfo.InvariantCulture) + ".") && line.Contains("Refresh tries now"), "wait: the line of the Autopilot list has the day and the way to try sooner: " + line);
            GraphGate gate = new GraphGate();
            DateTime t = new DateTime(2026, 12, 29, 9, 0, 0, DateTimeKind.Utc);
            gate.Clock = delegate { return t; };
            gate.Block(TimeSpan.FromHours(20), 429);
            string said = "";
            try { gate.Enter(GraphPriority.Names, TimeSpan.Zero); }
            catch (GraphWaitException ex) { said = ex.Message; }
            T.Check(said.Contains("reads again at " + GraphClientErrors.AtLocal(t.AddHours(20), t)) && said.Length > 0, "wait: a read that is held back says the same time: " + said);
        }

        sealed class PlainProtector : ICustomerProtector
        {
            public string Protect(string plain) { return plain; }
            public string Unprotect(string stored) { return stored; }
        }

        static void Words()
        {
            // The quick look can need an administrator once: said on the card that offers it.
            T.Check(FirstRun.LookText.Contains("an administrator may have to approve the sign-in once") && !FirstRun.LookText.Contains("is enough"), "first page: the approval is said where the look is offered: " + FirstRun.LookText);
            T.Check(FirstRun.LookText.Contains("Nothing is installed") && FirstRun.LookText.Contains("only reads") && FirstRun.LookText.Contains("3 minutes"), "first page: nothing installed, read-only, three minutes");
            T.Check(AdminConsent.FirstTime.Contains("administrator"), "sign-in panel: the first time in a tenant is said beside the button too");
            // Customer code is under More on the customer in both layouts since 3.1.6.
            T.Check(SetupPaths.CustomerCodeAgain.Contains("More > Customer code\u2026"), "done page: Customer code is named where it is: " + SetupPaths.CustomerCodeAgain);
            // Get started: a customer of every way counts, and none of them is red.
            foreach (string kind in new string[] { "storage", "share", "intune", "status" })
            {
                Customer c = new Customer();
                c.Name = "Contoso";
                if (kind == "storage") c.AgentLocation = "https://stcontosotv01.blob.core.windows.net/trackvice?sv=1&sig=made-up";
                if (kind == "share") c.AgentLocation = @"\\CM01\TrackViceStorage$";
                if (kind == "intune" || kind == "status") c.Tenant = TenantA;
                GetStartedState s = new GetStartedState();
                s.Take(c);
                foreach (bool hosted in new bool[] { false, true })
                {
                    s.HostedForNew = hosted;
                    List<GetStartedStep> steps = GetStarted.Steps(s);
                    GetStartedStep step = steps.Find(delegate (GetStartedStep x) { return x.Id == GetStarted.Customer; });
                    T.Check(step != null && step.IsDone, "get started: a customer with " + kind + " counts as set up" + (hosted ? " (Hosted offered)" : ""));
                    foreach (GetStartedStep x in steps) T.Check(x.Status != StepStatus.Attention, "get started: nothing is red for a healthy customer with " + kind + ": " + x.Id);
                }
            }
        }

        static void Wiring()
        {
            string customers = File.ReadAllText(Path.Combine("src", "Ui.Customers.cs")), remote = File.ReadAllText(Path.Combine("src", "Ui.Remote.cs")), wizard = File.ReadAllText(Path.Combine("src", "Ui.SetupWizard.cs")), ways = File.ReadAllText(Path.Combine("src", "Ui.SetupWays.cs"));
            T.Check(customers.Contains("CustomerWays.LiveChecks(ways.All, SignIns.GraphHeld(web, IntuneSetup.Scopes)") && !customers.Contains("SignIns.Has(web, null, \"\", IntuneSetup.Scopes)"), "look: Manage customers asks every sign-in that is held, not only the one without a tenant");
            T.Check(customers.Contains("one.SignIn.Token).ListScripts()") && customers.Contains("CustomerWays.IntuneThere(x, one.Tenant,"), "look: each tenant is read with its own sign-in");
            // Remove and Clean up moved under More: the same windows and questions as before.
            T.Check(customers.Contains("Menus.Add(m, \"Remove\\u2026\", delegate { Remove(c); });") && customers.Contains("new RemoveCustomerDialog(theme, c, book,") && customers.Contains("MessageBox.Show(this, \"Remove \" + c.Name + \"?"), "more: Remove still opens the window that asks first");
            T.Check(customers.Contains("Menus.Add(m, CleanUpTexts.CleanUp + \"\\u2026\", delegate { CleanChosen = c; CleanChosenMode = CleanMode.Clean; Close(); });"), "more: Clean up still opens its own window, which asks");
            T.Check(remote.Contains("signIn.Diag.Click") && remote.Contains("AadErrors.Diagnostics(ex.Message, tenantSet, g.ClientId, g.Scopes, DateTime.UtcNow)") && remote.Contains("Diag.Visible = m == Error && DiagText.Length > 0;"), "sign-in: a failed sign-in has Copy diagnostics");
            T.Check(wizard.Contains("note.Say(SetupWizardRun.LeftBehindText(run.LeftBehind), false);"), "left: the window says it");
            T.Check(!wizard.Contains("in Customers shows it again") && !ways.Contains("in Customers shows it again") && wizard.Contains("SetupPaths.CustomerCodeAgain") && ways.Contains("SetupPaths.CustomerCodeAgain"), "done page: no pointer to a button that moved");
        }
    }
}
