namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;

    // 3.1.5: what setting up a customer needs from others, the request that holds it, and the wait for the first device.
    public static class V315SignAskTests
    {
        const string Sub = "11111111-2222-3333-4444-555555555555";

        sealed class Azure : IWeb
        {
            public readonly List<WebCall> Calls = new List<WebCall>();
            public string Provider = "Registered", RightsOn = "", Groups = "";

            public WebReply Send(WebCall c)
            {
                Calls.Add(c);
                string u = c.Url;
                if (u.Contains("/providers/Microsoft.Authorization/permissions"))
                {
                    bool yes = u.Contains("/resourcegroups/") ? RightsOn.Length > 0 && u.Contains("/resourcegroups/" + RightsOn + "/") : false;
                    return new WebReply(200, "{\"value\":[{\"actions\":[\"" + (yes ? "*" : "*/read") + "\"],\"notActions\":[]}]}");
                }
                if (u.Contains("/providers/Microsoft.Storage?api-version="))
                    return Provider == null ? Refused() : new WebReply(200, "{\"registrationState\":\"" + Provider + "\"}");
                if (u.Contains("/resourceGroups/rg-one/providers/Microsoft.Storage/storageAccounts?"))
                    return new WebReply(200, "{\"value\":[{\"id\":\"/subscriptions/" + Sub + "/resourceGroups/rg-one/providers/Microsoft.Storage/storageAccounts/contosotv\",\"name\":\"contosotv\",\"location\":\"westeurope\"}]}");
                if (u.Contains("/resourcegroups?")) return Groups == null ? Refused() : new WebReply(200, "{\"value\":[{\"name\":\"rg-one\",\"location\":\"westeurope\"},{\"name\":\"rg-two\",\"location\":\"westeurope\"}]}");
                if (u.Contains("checkNameAvailability")) return Refused();
                return Refused();
            }

            static WebReply Refused()
            {
                return new WebReply(403, "{\"error\":{\"code\":\"AuthorizationFailed\",\"message\":\"No.\"}}");
            }

            public Arm Arm()
            {
                Arm a = new Arm(this, delegate { return DemoWizardWeb.Token("user_impersonation"); });
                a.Pause = delegate { };
                return a;
            }
        }

        public static void Run()
        {
            Consent();
            Lines();
            Request();
            Preflight();
            GroupOnly();
            Waiting();
        }

        static void Consent()
        {
            string azure = AdminConsent.Message("contoso.onmicrosoft.com", Arm.ClientId, Arm.Scope);
            T.Check(azure.Contains(Arm.ClientId) && azure.Contains("Azure storage account"), "v315 consent: the Azure sign-in names its own app and why");
            T.Check(!azure.Contains("Connect-MgGraph"), "v315 consent: no Graph PowerShell line for Azure");
            string vault = AdminConsent.Message("", Arm.ClientId, "https://vault.azure.net/user_impersonation");
            T.Check(vault.Contains("Azure Key Vault") && !vault.Contains("Connect-MgGraph"), "v315 consent: the Key Vault sign-in");
            T.Check(AdminConsent.Message("", GraphClient.DefaultClientId, GraphClient.Scope).Contains("Connect-MgGraph"), "v315 consent: Intune keeps the PowerShell line");
            T.Check(AdminConsent.FirstTime.StartsWith("First time in this tenant?", StringComparison.Ordinal), "v315 consent: said before anything was tried");
        }

        static void Lines()
        {
            foreach (string d in new string[] { SetupDestinations.Azure, SetupDestinations.Share, SetupDestinations.Intune, SetupDestinations.Status })
                T.Check(SetupAsk.Lines(d).Count >= 2 && SetupAsk.Lines(d).Count <= 3, "v315 need: two or three lines for " + d);
            T.Check(SetupAsk.Lines(SetupDestinations.Azure).Contains(SetupAsk.AzureLine), "v315 need: the Azure role with its scope");
            T.Check(!string.Join(" ", SetupAsk.Lines(SetupDestinations.Intune).ToArray()).Contains("Azure"), "v315 need: Intune only needs nothing in Azure");
        }

        static PreflightLine Ready(string id)
        {
            PreflightLine p = new PreflightLine();
            p.Id = id;
            p.State = PreflightState.Ok;
            return p;
        }

        static void Request()
        {
            const string who = "ada@contoso.com", tenant = "contoso.onmicrosoft.com";
            string r = SetupAsk.Request(SetupDestinations.Azure, who, tenant, null);
            T.Check(r.Contains(AdminConsent.Link(tenant, GraphClient.DefaultClientId, IntuneSetup.Scopes)), "v315 request: the consent link");
            T.Check(r.Contains("Intune Administrator") && r.Contains("Contributor on the subscription"), "v315 request: both roles");
            T.Check(r.Contains("New-AzResourceGroup -Name rg-trackvice -Location westeurope"), "v315 request: the line that makes the group");
            T.Check(r.Contains("New-AzRoleAssignment -SignInName " + who + " -RoleDefinitionName Contributor -ResourceGroupName rg-trackvice"), "v315 request: the line that gives the role");
            T.Check(r.Contains(AdminConsent.Link(tenant, Arm.ClientId, Arm.Scope)), "v315 request: the Azure sign-in app too");

            r = SetupAsk.Request(SetupDestinations.Intune, "", "", null);
            T.Check(r.Contains("Read Only Operator") && !r.Contains("New-Az") && !r.Contains("Contributor"), "v315 request: Intune only");

            List<PreflightLine> known = new List<PreflightLine>();
            known.Add(Ready("consent"));
            known.Add(Ready("role"));
            r = SetupAsk.Request(SetupDestinations.Azure, who, tenant, known);
            T.Check(!r.Contains("Intune Administrator") && !r.Contains(IntuneSetup.Scopes.Split(' ')[0]) && r.Contains("New-AzRoleAssignment"), "v315 request: what is ready is left out");
            known.Add(Ready("storage"));
            known.Add(Ready("group"));
            T.Eq("", SetupAsk.Request(SetupDestinations.Azure, who, tenant, known), "v315 request: nothing missing");

            List<PreflightLine> l = SetupPreflight.Intune(DemoWizardWeb.Token("User.Read"), delegate { return 200; }, false);
            T.Check(SetupPreflight.Request(who, l, tenant).Contains("/" + tenant + "/v2.0/adminconsent"), "v315 request: a missing consent has its link");
        }

        static PreflightLine Find(List<PreflightLine> l, string id)
        {
            foreach (PreflightLine p in l) if (p.Id == id) return p;
            return null;
        }

        static void Preflight()
        {
            AzureSubscription s = new AzureSubscription();
            s.Id = Sub;
            s.Name = "Contoso";
            List<AzureSubscription> subs = new List<AzureSubscription>();
            subs.Add(s);
            List<string> groups = new List<string>(new string[] { "rg-one", "rg-two" });

            Azure web = new Azure();
            web.RightsOn = "rg-two";
            List<PreflightLine> l = SetupPreflight.Azure(web.Arm(), subs, s, groups);
            T.Eq(PreflightState.Ok, Find(l, "storage").State, "v315 preflight: a role on one group is enough");
            T.Eq("rg-two", Find(l, "storage").Group, "v315 preflight: and says which");
            T.Eq(PreflightState.Ok, Find(l, "provider").State, "v315 preflight: Microsoft.Storage registered");

            web = new Azure();
            web.Provider = "NotRegistered";
            l = SetupPreflight.Azure(web.Arm(), subs, s, groups);
            T.Eq(PreflightState.Missing, Find(l, "storage").State, "v315 preflight: no role anywhere");
            T.Check(Find(l, "storage").Ask.Contains("on a resource group that already exists"), "v315 preflight: both scopes named");
            T.Eq(PreflightState.Missing, Find(l, "provider").State, "v315 preflight: not registered");
            T.Check(SetupAsk.Request(SetupDestinations.Azure, "a@contoso.com", "", l).Contains("resource provider Microsoft.Storage registered"), "v315 preflight: it goes in the request");
            foreach (WebCall c in web.Calls) T.Eq("GET", c.Method, "v315 preflight: reads only");

            web = new Azure();
            web.Provider = null;
            T.Check(Find(SetupPreflight.Azure(web.Arm(), subs, s), "provider") == null, "v315 preflight: no right to read it, no line");
        }

        static void GroupOnly()
        {
            Azure web = new Azure();
            T.Check(web.Arm().NameProblemBeforeCreate(Sub, "contosotv") == null, "v315 group: a refused name check does not stop");
            List<AzureAccount> in1 = web.Arm().StorageAccountsInGroups(Sub);
            T.Check(in1 != null && in1.Count == 1 && in1[0].Name == "contosotv", "v315 group: accounts read per group");
            web.Groups = null;
            T.Check(web.Arm().StorageAccountsInGroups(Sub) == null, "v315 group: no group to read");

            StoragePlan p = new StoragePlan();
            SetupStorage.UseGroup(p, "rg-contoso");
            T.Check(p.ResourceGroup == "rg-contoso" && !p.NewGroup, "v315 group: the account goes in the group with the role");
            SetupStorage.UseGroup(p, null);
            T.Eq("rg-contoso", p.ResourceGroup, "v315 group: nothing to change");
        }

        static void Waiting()
        {
            T.Eq("Waiting for the first device\u2026", SetupWaiting.Title(TimeSpan.FromSeconds(30)), "v315 wait: just begun");
            T.Eq("Waiting for the first device\u2026 7 min so far", SetupWaiting.Title(TimeSpan.FromMinutes(7.5)), "v315 wait: minutes");
            T.Eq("Waiting for the first device\u2026 3 hours so far", SetupWaiting.Title(TimeSpan.FromMinutes(200)), "v315 wait: hours");
            T.Eq("Waiting for the first device\u2026 4 days so far", SetupWaiting.Title(TimeSpan.FromDays(4.2)), "v315 wait: days");
            T.Eq("Waiting for the first device\u2026", SetupWaiting.Title(TimeSpan.FromMinutes(-5)), "v315 wait: a clock set back");

            SetupWizardState s = new SetupWizardState();
            s.Customer = "Contoso";
            DateTime t0 = new DateTime(2026, 3, 1, 8, 0, 0, DateTimeKind.Utc);
            T.Eq(t0, s.WaitingSince(t0), "v315 wait: starts now");
            T.Eq(t0, s.WaitingSince(t0.AddMinutes(20)), "v315 wait: the start is kept");
            s.Customer = "Northwind";
            T.Eq(t0.AddHours(1), s.WaitingSince(t0.AddHours(1)), "v315 wait: another customer starts again");

            T.Check(SetupWaiting.Normal(s).Contains("Autopilot") && SetupWaiting.Normal(s).Contains("24 hours"), "v315 wait: what is normal with Intune");
            s.Way = SetupWays.TaskSequence;
            T.Check(SetupWaiting.Normal(s).Contains("task sequence"), "v315 wait: and with a task sequence");
            T.Check(SetupWaiting.Command("a\"b") == null, "v315 wait: no command for a code that cannot go on a line");
            T.Check((SetupWaiting.Command("TV1-abc") ?? "").StartsWith(".\\TrackVice.exe /agent-install", StringComparison.Ordinal), "v315 wait: the test command");
        }
    }
}
