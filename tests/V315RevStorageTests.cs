namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;

    // 3.1.5: the Storage step with an Azure role on one resource group only, from the first look to the sentence the
    // person reads, through Change and back.
    public static class V315RevStorageTests
    {
        const string Sub = "11111111-2222-4333-8444-555555555555";

        // Azure as an account sees it that has Contributor on the resource group rg-contoso-shared and nothing else.
        sealed class GroupOnlyAzure : IWeb
        {
            public readonly List<WebCall> Calls = new List<WebCall>();
            public string RightsOn = "rg-contoso-shared";

            public WebReply Send(WebCall c)
            {
                Calls.Add(c);
                string u = c.Url;
                if (c.Method != "GET" && !(c.Method == "POST" && u.Contains("checkNameAvailability"))) return Refused();
                if (u.Contains("/providers/Microsoft.Authorization/permissions"))
                {
                    bool yes = RightsOn.Length > 0 && u.IndexOf("/resourcegroups/" + RightsOn + "/", StringComparison.OrdinalIgnoreCase) >= 0;
                    return new WebReply(200, "{\"value\":[{\"actions\":[\"" + (yes ? "*" : "*/read") + "\"],\"notActions\":[]}]}");
                }
                if (u.Contains("/providers/Microsoft.Storage?api-version=")) return new WebReply(200, "{\"registrationState\":\"Registered\"}");
                if (u.IndexOf("/resourcegroups?", StringComparison.OrdinalIgnoreCase) >= 0)
                    return new WebReply(200, "{\"value\":[{\"name\":\"rg-intune\",\"location\":\"westeurope\"},{\"name\":\"rg-contoso-shared\",\"location\":\"northeurope\"}]}");
                if (u.IndexOf("/resourceGroups/", StringComparison.OrdinalIgnoreCase) >= 0 && u.Contains("/providers/Microsoft.Storage/storageAccounts?")) return new WebReply(200, "{\"value\":[]}");
                return Refused();
            }

            static WebReply Refused()
            {
                return new WebReply(403, "{\"error\":{\"code\":\"AuthorizationFailed\",\"message\":\"The client does not have authorization to perform this action over the scope.\"}}");
            }

            public Arm Arm()
            {
                Arm a = new Arm(this, delegate { return DemoWizardWeb.Token("user_impersonation"); });
                a.Pause = delegate { };
                return a;
            }
        }

        static List<AzureSubscription> Subs()
        {
            AzureSubscription s = new AzureSubscription();
            s.Id = Sub;
            s.Name = "Contoso Production";
            return new List<AzureSubscription>(new AzureSubscription[] { s });
        }

        static PreflightLine Find(List<PreflightLine> l, string id)
        {
            foreach (PreflightLine p in l) if (p.Id == id) return p;
            return null;
        }

        public static void Run()
        {
            foreach (string style in new string[] { NamingPattern.Caf, NamingPattern.Classic }) GroupOnly(style);
            WholeSubscription();
            NoRole();
        }

        static void GroupOnly(string style)
        {
            string t = "rev storage (" + style + "): ";
            GroupOnlyAzure web = new GroupOnlyAzure();
            Arm arm = web.Arm();
            List<AzureSubscription> subs = Subs();
            StoragePlan p = SetupStorage.PlanForCustomer(arm, subs, null, new List<Customer>(), "Contoso", NamingPattern.Of(style), new List<SetupName>());
            T.Check(p.NewAccount && p.Subscription != null && !p.LookAgain, t + "the accounts are read through the group, so a new account is planned");
            string first = p.ResourceGroup;
            T.Check(first != "rg-contoso-shared" && p.NewGroup, t + "before the check the plan would make a group of its own");
            List<PreflightLine> lines = SetupStorage.Checked(arm, subs, p);
            PreflightLine storage = Find(lines, "storage");
            T.Check(storage != null && storage.State == PreflightState.Ok && storage.Group == "rg-contoso-shared", t + "the check finds the group with the role");
            T.Check(!SetupPreflight.AnyMissing(lines), t + "and nothing is marked missing");

            // The one sentence names the group that will be used, and does not call it new.
            T.Check(StorageSummary.Folded(p, false), t + "the step shows the one sentence");
            string said = StorageSummary.Sentence(p);
            T.Check(said.Contains("in the resource group rg-contoso-shared,") && !said.Contains("(new)") && !said.Contains(first), t + "the sentence names the group TrackVice will use: " + said);
            T.Check(p.Problem() == null, t + "nothing stops Set up storage");
            T.Check(p.ResourceGroup == "rg-contoso-shared" && !p.NewGroup, t + "after the names are taken the account still goes in that group, and no group is made");
            T.Eq("rg-contoso-shared", p.Names.Name(NameKind.ResourceGroup), t + "the Names card under Change shows the same group");
            T.Check(StorageSummary.Sentence(p).Contains("rg-contoso-shared"), t + "and the sentence still does");

            // Change, another region, Done: the group stays the one with the role.
            p.Region = "swedencentral";
            p.SyncNames();
            p.Names.Resuggest(p.NameContext());
            p.TakeNames();
            T.Check(p.ResourceGroup == "rg-contoso-shared" && !p.NewGroup, t + "another region does not put a new group in its place");
            T.Check(StorageSummary.Sentence(p).StartsWith("In Azure, Sweden Central: ", StringComparison.Ordinal), t + "the sentence follows the region");

            // The names kept for the next run of this setup hold the group too.
            List<SetupName> kept = new List<SetupName>();
            p.Names.Keep(kept);
            T.Eq("rg-contoso-shared", NamePlan.Kept(kept, NameKind.ResourceGroup), t + "a setup that is opened again finds the same group");

            // A second look (the subscription chosen again in Change) ends the same way.
            SetupStorage.NamesFrom(arm, p, p.Customer);
            lines = SetupStorage.Checked(arm, subs, p);
            T.Check(p.ResourceGroup == "rg-contoso-shared" && !p.NewGroup && StorageSummary.Sentence(p).Contains("rg-contoso-shared"), t + "reading the subscription again ends with the same group");
            foreach (WebCall c in web.Calls) T.Check(c.Method == "GET" || c.Url.Contains("checkNameAvailability"), t + "all of this only reads: " + c.Method + " " + c.Url);
        }

        // An account with a role on the whole subscription is planned as before: a group of its own, marked new.
        static void WholeSubscription()
        {
            DemoWizardWeb web = new DemoWizardWeb();
            Arm arm = new Arm(web, delegate { return DemoWizardWeb.Token("user_impersonation"); });
            arm.Pause = delegate { };
            List<AzureSubscription> subs = arm.Subscriptions();
            StoragePlan p = SetupStorage.PlanForCustomer(arm, subs, null, new List<Customer>(), "Contoso", NamingPattern.Of(NamingPattern.Caf), new List<SetupName>());
            string group = p.ResourceGroup;
            bool wasNew = p.NewGroup;
            List<PreflightLine> lines = SetupStorage.Checked(arm, subs, p);
            T.Check(Find(lines, "storage").Group.Length == 0 && p.ResourceGroup == group && p.NewGroup == wasNew, "rev storage: a role on the subscription changes nothing in the plan");
            if (p.NewAccount && p.NewGroup) T.Check(StorageSummary.Sentence(p).Contains(group + " (new)"), "rev storage: and the sentence says the group is new");
        }

        // No role anywhere: the plan is not moved to a group, and the line is Missing with both scopes named.
        static void NoRole()
        {
            GroupOnlyAzure web = new GroupOnlyAzure();
            web.RightsOn = "";
            Arm arm = web.Arm();
            List<AzureSubscription> subs = Subs();
            StoragePlan p = SetupStorage.PlanForCustomer(arm, subs, null, new List<Customer>(), "Contoso", NamingPattern.Of(NamingPattern.Caf), new List<SetupName>());
            string group = p.ResourceGroup;
            List<PreflightLine> lines = SetupStorage.Checked(arm, subs, p);
            PreflightLine storage = Find(lines, "storage");
            T.Check(storage.State == PreflightState.Missing && storage.Ask.Contains("on a resource group that already exists") && p.ResourceGroup == group, "rev storage: no role, no group chosen, and the line says what to ask for");
            string request = SetupAsk.Request(SetupDestinations.Azure, "anna@contoso.com", "contoso.onmicrosoft.com", lines);
            T.Check(request.Contains("New-AzRoleAssignment -SignInName anna@contoso.com -RoleDefinitionName Contributor -ResourceGroupName " + StoragePlan.DefaultGroup), "rev storage: the request holds the line that gives the role on a group");
        }
    }
}
