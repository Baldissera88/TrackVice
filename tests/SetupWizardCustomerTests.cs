namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.Text;

    // Set up a customer with Azure keeps the devices' data in a storage account in the customer's own Azure by default:
    // the choice, the name of the account, the flow from storage to customer code, the update location it gives
    // Publish agent update, and that nothing of such a customer goes to Your storage.
    public static partial class SetupWizardTests
    {
        const string CustomerAccount = "northwindtrackvice";

        static void CustomerStorage()
        {
            CustomerPlaceIsDefault();
            CustomerStorageNaming();
            CustomerStorageFlow();
            CustomerStorageAgain();
        }

        static void CustomerPlaceIsDefault()
        {
            Kit k = new Kit("azure");
            T.Eq(SetupWizard.PlaceCustomer, k.Run.State.Place, "customer storage: a new Azure setup keeps the data in the customer's own Azure");
            T.Check(SetupWizard.InCustomerAzure(k.Run.State), "customer storage: the run says so");
            T.Eq("intune", string.Join(" ", SetupWizard.SignIns(k.Run.State, false, false).ToArray()), "customer storage: the Sign in page asks for Intune only, which gives the tenant");
            T.Eq("azure intune", string.Join(" ", SetupWizard.SignIns("azure", false, false).ToArray()), "customer storage: Your storage still signs in to both");
            T.Check(SetupDestinations.Find("azure").Needs.Contains("the customer's or yours"), "customer storage: the Where page names both subscriptions");
            T.Check(SetupDestinations.Find("azure").Recommended, "customer storage: Azure stays recommended");

            // Where it resumes: the Storage step signs in to Azure itself, in the customer's tenant.
            SetupWizardState s = SetupWizardState.Parse(k.Run.State.Text());
            T.Eq(SetupWizard.PlaceCustomer, s.Place, "customer storage: the place is kept");
            T.Eq("signin", SetupWizard.Resume(s, Facts(true, true, false, false, false)), "customer storage: no sign-in yet, so the tenant comes from Sign in, even with Your storage saved");
            T.Eq("storage", SetupWizard.Resume(s, Facts(true, true, false, false, true)), "customer storage: signed in to Intune, Storage");
            s.StorageTenant = DemoWizardWeb.TenantId;
            T.Eq("storage", SetupWizard.Resume(s, Facts(false, false, false, false, false)), "customer storage: a tenant from before is enough to go to Storage");
            s.StorageDone = true;
            T.Eq("storage", SetupWizard.Resume(s, Facts(true, true, false, true, true)), "customer storage: links no longer held: Storage finds the account again");
            T.Check(!s.StorageDone, "customer storage: and it is not done");
            SetupWizard.Facts held = Facts(false, false, false, true, true);
            held.CustomerStorageHeld = true;
            s.StorageDone = true;
            T.Eq("customer", SetupWizard.Resume(s, held), "customer storage: links held: Customer, with no Azure sign-in needed");
            s.CustomerDone = true;
            s.Customer = "Northwind Traders";
            T.Eq("signin", SetupWizard.Resume(s, Facts(false, false, true, false, false)), "customer storage: a customer that is saved: Devices needs Intune only");
            T.Check(s.StorageDone, "customer storage: a saved customer has its storage done");

            // A state kept by 2.6.0 has no place: it goes on with Your storage, as it began.
            SetupWizardState old = SetupWizardState.Parse("{\"Destination\":\"azure\",\"Step\":\"storage\"}");
            T.Eq("", old.Place, "customer storage: a 2.6.0 state has no place");
            T.Check(!SetupWizard.InCustomerAzure(old), "customer storage: and is Your storage");
            T.Eq("customer", SetupWizard.Resume(old, Facts(true, true, false, false, false)), "customer storage: as before, with Your storage saved straight to Customer");
            T.Eq("", SetupWizardState.Parse("{\"Destination\":\"azure\",\"Place\":\"elsewhere\",\"StorageAccount\":\"NOT OK\",\"StorageTenant\":\"x\"}").Place, "customer storage: an unknown place is dropped");

            // The buttons and words.
            SetupWizardState c = State("azure", false, false, false);
            c.Place = SetupWizard.PlaceCustomer;
            T.Eq("Set up storage", SetupWizard.NextButton(c, "storage", true), "customer storage: Your storage saved is no reason to skip the customer's storage");
            T.Check(SetupWords.Next(c, SetupWizard.Storage, true).Contains("customer's subscription"), "customer storage: the words say where");
            T.Check(SetupWords.Next(c, SetupWizard.Customer, true).Contains("its own storage account"), "customer storage: and for the customer step");
            T.Eq("Northwind · the customer's own Azure", SetupWords.Context(c, "Northwind", "contosotrackvice", null), "customer storage: the top line, before the account is known");
            c.StorageAccount = CustomerAccount;
            T.Eq("Northwind · the customer's Azure, northwindtrackvice", SetupWords.Context(c, "Northwind", "contosotrackvice", null), "customer storage: the top line names the account, never Your storage");
            WizardGate g = new WizardGate();
            g.Step = SetupWizard.Storage;
            g.NeedsAzure = g.CustomerAzure = true;
            T.Eq("Sign in to the customer's Azure above.", SetupWizard.Blocked(g), "customer storage: the main button says why it waits");
            g.CustomerAzure = false;
            T.Eq("Sign in to Azure above.", SetupWizard.Blocked(g), "customer storage: Your storage without a sign-in too");

            // Your storage is the second choice, and the choice is made before the customer is added.
            k.Run.ChoosePlace(SetupWizard.PlaceYours);
            T.Check(!SetupWizard.InCustomerAzure(k.Run.State) && k.Run.State.Place == SetupWizard.PlaceYours, "customer storage: Your storage can be chosen");
            k.Run.ChoosePlace(SetupWizard.PlaceCustomer);
            T.Check(Throws(delegate { k.Run.ChoosePlace("billing"); }), "customer storage: an unknown place is refused");
            k.Run.Choose("share");
            T.Eq("", k.Run.State.Place, "customer storage: a file share has no place");
            k.Run.Choose("azure");
            T.Eq(SetupWizard.PlaceCustomer, k.Run.State.Place, "customer storage: back to Azure, the customer's own again");
        }

        static void CustomerStorageNaming()
        {
            T.Eq("northwind", SetupWizard.DomainLabel("Northwind Traders (northwind.onmicrosoft.com)"), "naming: the label of the tenant's domain");
            T.Eq("", SetupWizard.DomainLabel("Northwind Traders"), "naming: no domain, no label");
            T.Eq("northwind", SetupWizard.StorageHint("", "Northwind Traders (northwind.onmicrosoft.com)", "consultant@adatum.example", "consultant@adatum.example"), "naming: a guest account takes the customer's domain, not its own");
            T.Eq("northwind", SetupWizard.StorageHint("", null, "admin@northwind.onmicrosoft.com", ""), "naming: else the Intune account's domain");
            T.Eq("fabrikam", SetupWizard.StorageHint("", null, "", "admin@fabrikam.onmicrosoft.com"), "naming: else the Azure account's domain");
            T.Eq("nordvind", SetupWizard.StorageHint("Nørdvind", "Northwind Traders (northwind.onmicrosoft.com)", "", ""), "naming: a customer's name comes first, in plain letters");
            T.Eq("nordvindtrackvice", Arm.Suggest(SetupStorage.CustomerLabel("Nørdvind"), 0), "naming: Nørdvind's account");
            T.Eq(null, Arm.NameRule(Arm.Suggest(SetupStorage.CustomerLabel("Northwind Traders A/S of the North Sea"), 0)), "naming: a long name still gives a valid account name");

            // A new account, named after the customer, in rg-trackvice.
            Kit k = new Kit("azure");
            Arm a = k.Arm();
            StoragePlan p = SetupStorage.PlanForCustomer(a, a.Subscriptions(), null, k.Book.All, "northwind");
            T.Check(p.ForCustomer && p.NewAccount, "naming: nothing there, a new account");
            T.Eq(CustomerAccount, p.AccountName, "naming: named after the customer");
            T.Eq(StoragePlan.DefaultGroup, p.ResourceGroup, "naming: in rg-trackvice");
            T.Check(p.NewGroup && p.Subscription != null, "naming: a new group in the first subscription");
            T.Check(p.Headline.Contains("customer's Azure") && p.Headline.Contains(CustomerAccount), "naming: the headline says where");
            foreach (string line in p.Lines()) T.Check(!line.Contains("SAS") && !line.Contains("access polic") && !line.Contains("container"), "naming: no Azure internals: " + line);
            T.Eq(0, k.Web.Count("PUT", "") + k.Web.Count("PATCH", "") + k.Web.Count("DELETE", ""), "naming: finding changes nothing");

            // Your storage is never taken for the customer's account, even when it looks like one TrackVice made.
            Web w = new Web();
            OwnStorage own = OwnStorage.Load(YourStorageUi_DemoSecrets());
            IWeb listed = new Answer(w, "/providers/Microsoft.Storage/storageAccounts?", 200, "{\"value\":[" + AccountJson("contosotrackvice", "rg-trackvice") + "," + AccountJson("adatumlogs", "rg-x") + "]}");
            Arm b = new Arm(listed, delegate { return "t"; });
            p = SetupStorage.PlanForCustomer(b, b.Subscriptions(), own, new List<Customer>(), "northwind");
            T.Check(p.NewAccount && p.AccountName == CustomerAccount, "naming: Your storage in the customer's tenant is passed over");
            T.Check(!p.Accounts.Exists(delegate (AzureAccount x) { return x.Name == "contosotrackvice"; }), "naming: and not offered under Change");

            // The account with the customer's name is found, wherever it is.
            listed = new Answer(w, "/providers/Microsoft.Storage/storageAccounts?", 200, "{\"value\":[" + AccountJson("northwindtrackvice", "rg-data") + "," + AccountJson("othertrackvice", "rg-trackvice") + "]}");
            b = new Arm(listed, delegate { return "t"; });
            p = SetupStorage.PlanForCustomer(b, b.Subscriptions(), null, new List<Customer>(), "northwind");
            T.Check(p.Existing != null && p.Existing.Name == CustomerAccount && p.FoundWhy.Contains("name"), "naming: the customer's account is found by its name");

            // One used by another customer on this PC is not taken; the one this customer uses is.
            Customer other = new Customer();
            other.Name = "Adatum";
            other.AgentLocation = "https://othertrackvice.blob.core.windows.net/trackvice?sp=rl&sig=x";
            listed = new Answer(w, "/providers/Microsoft.Storage/storageAccounts?", 200, "{\"value\":[" + AccountJson("othertrackvice", "rg-trackvice") + "," + AccountJson("fabrikamlogs", "rg-x") + "]}");
            b = new Arm(listed, delegate { return "t"; });
            p = SetupStorage.PlanForCustomer(b, b.Subscriptions(), null, new List<Customer>(new Customer[] { other }), "fabrikam");
            T.Check(p.NewAccount && p.AccountName == "fabrikamtrackvice", "naming: another customer's account is left alone");
            p = SetupStorage.PlanForCustomer(b, b.Subscriptions(), null, new List<Customer>(new Customer[] { other }), "adatum");
            T.Check(p.Existing != null && p.Existing.Name == "othertrackvice" && p.FoundWhy.Contains("Adatum"), "naming: a customer's own account is found again");

            p = SetupStorage.PlanForCustomer(a, new List<AzureSubscription>(), null, null, "northwind");
            T.Check(p.Subscription == null && p.Problem().Contains("customer's tenant") && p.Problem().Contains("Contributor"), "naming: no subscription in the customer's tenant: ask the customer for Contributor");
        }

        static string AccountJson(string name, string group)
        {
            return "{\"id\":\"/subscriptions/" + DemoSetupWeb.Sub + "/resourceGroups/" + group + "/providers/Microsoft.Storage/storageAccounts/" + name + "\",\"name\":\"" + name
                + "\",\"location\":\"westeurope\",\"properties\":{\"primaryEndpoints\":{\"blob\":\"https://" + name + ".blob.core.windows.net/\"}}}";
        }

        // The whole path with Your storage saved on this PC as well: every write goes to the customer's account.
        static Kit CustomerKit(out Customer before)
        {
            Kit k = new Kit("azure");
            YourStorageSaved(k);
            before = new Customer();
            before.Name = "Contoso";
            before.AgentLocation = "https://contosotrackvice.blob.core.windows.net/tv-contoso?sp=rl&sig=x";
            k.Book.Add(before);
            return k;
        }

        static void CustomerStorageFlow()
        {
            Customer contoso;
            Kit k = CustomerKit(out contoso);
            Arm a = k.Arm();
            StoragePlan plan = SetupStorage.PlanForCustomer(a, a.Subscriptions(), OwnStorage.Load(k.Secrets), k.Book.All, "northwind");
            k.Run.RunCustomerStorage(a, plan, Exe, "2.2.0");
            SetupWizardState st = k.Run.State;
            T.Check(st.StorageDone && st.StorageAccount == CustomerAccount && SetupWizard.InCustomerAzure(st), "flow: the customer's storage is set up");
            T.Check(k.Run.HoldsCustomerStorage, "flow: the run holds its links for the customer step");
            T.Eq(1, k.Web.Count("PUT", "/storageAccounts/" + CustomerAccount + "?"), "flow: one account is made");
            T.Check(k.Web.Count("PUT", "/resourcegroups/" + StoragePlan.DefaultGroup) == 1, "flow: in rg-trackvice");
            T.Eq(1, k.Web.Count("PUT", "/blobServices/default/containers/" + Arm.Sessions + "?"), "flow: the container for the uploads");
            T.Eq(1, k.Web.Count("PUT", "/blobServices/default/containers/" + Arm.AgentFiles + "?"), "flow: and the one for TrackVice versions");
            T.Eq(1, k.Web.Count("PUT", "/managementPolicies/default"), "flow: the lifecycle rule");
            T.Check(k.Web.Calls.Exists(delegate (WebCall c) { return c.Method == "PUT" && c.Url.Contains(CustomerAccount + ".blob.core.windows.net/" + Arm.AgentFiles + "/agent/latest.json"); }), "flow: TrackVice is published in the customer's account");
            T.Check(k.Web.Calls.Exists(delegate (WebCall c) { return c.Method == "PUT" && c.Url.Contains(CustomerAccount + ".blob.core.windows.net/" + Arm.AgentFiles + "/agent/TrackVice-2.2.0.exe"); }), "flow: with its exe");
            T.Check(st.Made.Exists(delegate (SetupMade m) { return m.Title == "Storage account " + CustomerAccount && m.Link.StartsWith("https://portal.azure.com/") && m.Detail.Contains("customer's subscription"); }), "flow: the checklist links to the account");
            T.Check(st.Made.Exists(delegate (SetupMade m) { return m.Title == "TrackVice 2.2.0 published"; }), "flow: and says TrackVice is published");

            // The customer: its code holds the links of its own account only.
            T.Eq(CustomerSituation.New, k.Run.Situation("Northwind Traders"), "flow: a new name");
            T.Eq(null, k.Run.NameProblem("Northwind Traders"), "flow: no container name to clash with in Your storage");
            k.Run.RunCustomer("Northwind Traders", DemoWizardWeb.TenantId, null, false);
            T.Check(st.CustomerDone && k.Saves == 1, "flow: the customer is added and saved");
            CustomerCode code = CustomerCode.Parse(k.Run.Code);
            T.Eq(CustomerAccount, StorageFinder.AccountOf(code.Upload), "flow: the devices upload to the customer's account");
            T.Check(code.Upload.Contains("/" + Arm.Sessions + "?"), "flow: to its container trackvice");
            T.Eq(CustomerAccount, StorageFinder.AccountOf(code.Agent), "flow: and read TrackVice, settings and diagnostics requests from it");
            T.Check(code.Agent.Contains("/" + Arm.AgentFiles + "?"), "flow: from its container trackvice-agent");
            bool made;
            using (System.Security.Cryptography.RSACryptoServiceProvider key = UpdateKeys.LoadOrCreate(k.Keys, out made)) T.Eq(UpdateKeys.PublicKey(key), code.Key, "flow: signed with the update key of this PC");
            Customer nw = k.Book.Find("Northwind Traders");
            T.Eq(CustomerAccount, StorageFinder.AccountOf(nw.AgentLocation), "flow: the device list reads the customer's account");
            T.Eq(DemoWizardWeb.TenantId, nw.Tenant, "flow: with its tenant");
            string publish = k.Secrets.Load(UpdateLocations.PublishSecret("Northwind Traders"));
            T.Check(publish != null && StorageFinder.AccountOf(publish) == CustomerAccount && publish.Contains("/" + Arm.AgentFiles + "?"), "flow: the publish link is kept for Publish agent update");
            T.Check(k.Run.Script.Contains(k.Run.Code), "flow: the script holds the code");
            T.Check(st.Made.Exists(delegate (SetupMade m) { return m.Title == "Agent updates" && m.Detail.Contains(CustomerAccount); }), "flow: the checklist says where updates come from");

            // Nothing of this customer touched Your storage, and the customer there is as it was.
            T.Check(!k.Web.Calls.Exists(delegate (WebCall c) { return c.Url.IndexOf("contosotrackvice", StringComparison.OrdinalIgnoreCase) >= 0; }), "flow: no request at all to Your storage");
            foreach (WebCall c in k.Web.Calls)
                if (c.Method == "PUT" && c.Url.Contains(".blob.core.windows.net"))
                    T.Check(c.Url.StartsWith("https://" + CustomerAccount + ".blob.core.windows.net/", StringComparison.Ordinal), "flow: every blob written is in the customer's account: " + SasLinks.Masked(c.Url));
            T.Eq("https://contosotrackvice.blob.core.windows.net/tv-contoso?sp=rl&sig=x", k.Book.Find("Contoso").AgentLocation, "flow: a customer in Your storage is not changed");
            T.Eq(null, CustomerCodes.Load(k.Secrets, "Contoso"), "flow: and gets no code");
            T.Check(OwnStorage.Load(k.Secrets).Account == "contosotrackvice", "flow: Your storage stays as it was");

            // Publish agent update lists the customer's account as an update location of its own.
            List<UpdateCustomer> cs = new List<UpdateCustomer>();
            foreach (Customer c in k.Book.All)
                cs.Add(new UpdateCustomer(c.Name, c.AgentLocation, CustomerCodes.Load(k.Secrets, c.Name) ?? "", k.Secrets.Load(UpdateLocations.PublishSecret(c.Name)) ?? ""));
            List<UpdateLocation> places = UpdateLocations.Derive(cs, OwnStorage.Load(k.Secrets), Now);
            UpdateLocation mine = places.Find(delegate (UpdateLocation l) { return l.Has("Northwind Traders"); });
            T.Check(mine != null && !mine.IsYourStorage && mine.Account == CustomerAccount && mine.Container == Arm.AgentFiles, "locations: the customer's trackvice-agent is a location");
            T.Check(mine.Confirmed && mine.WithCode.Contains("Northwind Traders"), "locations: known from its customer code");
            T.Check(mine.CanWrite && StorageFinder.AccountOf(mine.WriteLink) == CustomerAccount, "locations: Publish can write there with the kept link");
            T.Check(mine.CanRead && StorageFinder.AccountOf(mine.ReadLink) == CustomerAccount, "locations: and read what is published");
            T.Eq(1, mine.Customers.Count, "locations: only this customer uses it");
            UpdateLocation yours = places.Find(delegate (UpdateLocation l) { return l.IsYourStorage; });
            T.Check(yours != null && !yours.Has("Northwind Traders"), "locations: Your storage is not this customer's place");
            T.Eq(mine.Short, CustomerAccount + "/" + Arm.AgentFiles, "locations: the row names the account and container");
            string why;
            UpdateLocation diag = DiagnosticsSupport.Place(places, "Northwind Traders", out why);
            T.Check(diag == mine, "locations: a Collect diagnostics request goes to the customer's account: " + why);
            T.Eq(null, SetupCheck.AgentLinksLine(OwnStorage.Load(k.Secrets), k.Run.Code, false, Now), "locations: Check my setup does not judge the customer by the agent links of Your storage");

            // Check my setup knows when the links end, though their access policy can only be read with the key.
            DateTime? end = SetupCheck.LinkEnds.Load(k.Secrets, "Northwind Traders");
            T.Check(end.HasValue && end.Value > Now.AddDays(700), "links: their end is kept on this PC: " + end);
            // A link signed with an access policy has no end of its own, as made when the policies can be set.
            string policyLink = "https://" + CustomerAccount + ".blob.core.windows.net/trackvice?sv=2022-11-02&si=upload&sr=c&sig=x";
            CheckLine links = SetupCheck.LinksLine(policyLink, null, true, Now, end);
            T.Check(links.Level == CheckLevel.Good && links.Detail.Contains(end.Value.ToString("d MMMM yyyy", System.Globalization.CultureInfo.InvariantCulture)), "links: Check my setup says until when they work: " + links.Detail);
            T.Eq(CheckLevel.Warn, SetupCheck.LinksLine(policyLink, null, true, end.Value.AddDays(-10), end).Level, "links: and warns before they stop");
            T.Eq(CheckLevel.Unknown, SetupCheck.LinksLine(policyLink, null, true, Now).Level, "links: without the kept end it cannot tell");
            T.Eq(null, SetupCheck.LinkEnds.Load(k.Secrets, "Contoso"), "links: nothing kept for another customer");

            CustomerStorageNewLinks(k);

            // What is kept between runs holds no secret.
            string kept = st.Text();
            foreach (string secret in new string[] { "tv1:", "sig=", "sv=", "eyJ", "AccountKey" })
                T.Check(kept.IndexOf(secret, StringComparison.OrdinalIgnoreCase) < 0, "flow: the kept state holds no secret: " + secret);
            T.Check(kept.Contains(CustomerAccount) && kept.Contains("\"Place\":\"customer\""), "flow: it holds the place and the account name");
        }

        // Check my setup > New links (Customer code) for such a customer: new links in its own account, never in Your storage.
        static void CustomerStorageNewLinks(Kit k)
        {
            OwnStorage own = OwnStorage.Load(k.Secrets);
            string old = k.Run.Code;
            T.Eq(CustomerAccount, CustomerStorageRenewal.AccountOf(old, own), "new links: the code is of the customer's own account");
            T.Eq(null, CustomerAccess.ContainerOf(own, CustomerCode.Parse(old).Upload), "new links: it has no container in Your storage");
            IWeb acl = new Answer(k.Web, "comp=acl", 200, "<?xml version=\"1.0\" encoding=\"utf-8\"?><SignedIdentifiers />");
            IWeb listed = new Answer(acl, "/providers/Microsoft.Storage/storageAccounts?", 200, "{\"value\":[" + AccountJson("adatumlogs", "rg-x") + "," + AccountJson(CustomerAccount, "rg-trackvice") + "]}");
            Arm b = new Arm(listed, delegate { return DemoWizardWeb.Token("user_impersonation"); });
            Recorder seen = new Recorder(listed);
            listed = seen;
            DateTime later = Now.AddDays(600);
            CustomerStorageRenewal r = CustomerStorageRenewal.Make(b, listed, own, old, later);
            T.Eq(CustomerAccount, r.Account, "new links: in the customer's account");
            CustomerCode c = r.Code;
            T.Check(c.Upload != CustomerCode.Parse(old).Upload && StorageFinder.AccountOf(c.Upload) == CustomerAccount && c.Upload.Contains("/" + Arm.Sessions + "?") && c.Upload.Contains("si="), "new links: a new upload link to its trackvice, signed with a policy");
            T.Check(StorageFinder.AccountOf(c.Agent) == CustomerAccount && c.Agent.Contains("/" + Arm.AgentFiles + "?") && c.Agent.Contains("si="), "new links: and a new read link to its trackvice-agent");
            T.Check(StorageFinder.AccountOf(r.Publish) == CustomerAccount && r.Publish.Contains("/" + Arm.AgentFiles + "?"), "new links: and a new publish link");
            T.Eq(CustomerCode.Parse(old).Key, c.Key, "new links: the update key stays");
            List<WebCall> made = seen.Calls;
            T.Check(!made.Exists(delegate (WebCall x) { return x.Url.IndexOf("contosotrackvice", StringComparison.OrdinalIgnoreCase) >= 0; }), "new links: nothing is sent to Your storage");
            int acls = 0;
            foreach (WebCall x in made) if (x.Method == "PUT" && x.Url.Contains("comp=acl")) { acls++; T.Check(x.Url.StartsWith("https://" + CustomerAccount + ".blob.core.windows.net/", StringComparison.Ordinal), "new links: policies set in the customer's account"); }
            T.Eq(2, acls, "new links: on trackvice and on trackvice-agent");
            r.Keep(k.Secrets, k.Book, "Northwind Traders");
            T.Eq(c.ToString(), CustomerCodes.Load(k.Secrets, "Northwind Traders"), "new links: the new code is kept");
            T.Eq(r.Publish, k.Secrets.Load(UpdateLocations.PublishSecret("Northwind Traders")), "new links: so is the publish link for Publish agent update");
            T.Eq(r.Links.Viewer, k.Book.Find("Northwind Traders").AgentLocation, "new links: the device list reads with the new viewer link");
            DateTime? end = SetupCheck.LinkEnds.Load(k.Secrets, "Northwind Traders");
            T.Check(end.HasValue && Math.Abs((end.Value - later.AddDays(AddCustomerRun.LinkDays)).TotalMinutes) < 1, "new links: the kept end is the new one: " + end);
            T.Eq("https://contosotrackvice.blob.core.windows.net/tv-contoso?sp=rl&sig=x", k.Book.Find("Contoso").AgentLocation, "new links: Your storage's customer is not changed");

            // A customer of Your storage is not renewed here, and an account the sign-in cannot see says so.
            CustomerCode yours = CustomerCode.Parse(old);
            yours.Upload = "https://contosotrackvice.blob.core.windows.net/tv-contoso?sp=cw&sig=x";
            T.Eq(null, CustomerStorageRenewal.AccountOf(yours.ToString(), own), "new links: a code in Your storage is not the customer's own");
            T.Check(Throws(delegate { CustomerStorageRenewal.Make(b, listed, own, yours.ToString(), later); }), "new links: and is refused");
            IWeb none = new Answer(acl, "/providers/Microsoft.Storage/storageAccounts?", 200, "{\"value\":[]}");
            SetupProblem p = SetupErrorMap.Explain(Catch(delegate { CustomerStorageRenewal.Make(new Arm(none, delegate { return "t"; }), none, own, c.ToString(), later); }), "make new links");
            T.Check(p != null && p.Why.Contains(CustomerAccount), "new links: an account that is not seen is named: " + (p == null ? "" : p.Text));
        }

        sealed class Recorder : IWeb
        {
            readonly IWeb inner;
            public readonly List<WebCall> Calls = new List<WebCall>();
            public Recorder(IWeb inner) { this.inner = inner; }
            public WebReply Send(WebCall c) { Calls.Add(c); return inner.Send(c); }
        }

        // Running the guide again for the customer finds its account and changes nothing of what its devices use.
        static void CustomerStorageAgain()
        {
            Customer contoso;
            Kit k = CustomerKit(out contoso);
            Arm a = k.Arm();
            k.Run.RunCustomerStorage(a, SetupStorage.PlanForCustomer(a, a.Subscriptions(), OwnStorage.Load(k.Secrets), k.Book.All, "northwind"), Exe, "2.2.0");
            k.Run.RunCustomer("Northwind Traders", DemoWizardWeb.TenantId, null, false);
            string code = k.Run.Code;
            int saves = k.Saves;

            // A new window: the account is now there.
            IWeb listed = new Answer(k.Web, "/providers/Microsoft.Storage/storageAccounts?", 200, "{\"value\":[" + AccountJson(CustomerAccount, "rg-trackvice") + "]}");
            Arm b = new Arm(listed, delegate { return DemoWizardWeb.Token("user_impersonation"); });
            b.Pause = delegate { };
            SetupWizardState kept = SetupWizardState.Parse(k.Run.State.Text());
            SetupWizardRun again = new SetupWizardRun(kept, listed, k.Secrets, k.Keys, k.Book);
            again.Now = delegate { return Now; };
            again.SaveBook = delegate { k.Saves++; };
            SetupWizard.Facts f = Facts(true, true, true, false, true);
            T.Eq("devices", SetupWizard.Resume(again.State, f), "again: a window opened again goes on at Devices, the storage done with the customer");
            again.StartOver();
            again.Choose("azure");
            StoragePlan p = SetupStorage.PlanForCustomer(b, b.Subscriptions(), OwnStorage.Load(k.Secrets), k.Book.All, "northwind");
            T.Check(p.Existing != null && p.Existing.Name == CustomerAccount, "again: the account is found");
            int accounts = k.Web.Count("PUT", "/storageAccounts/" + CustomerAccount + "?"), acl = k.Web.Count("PUT", "comp=acl");
            again.RunCustomerStorage(b, p, Exe, "2.2.0");
            T.Eq(accounts, k.Web.Count("PUT", "/storageAccounts/" + CustomerAccount + "?"), "again: no account is made");
            T.Eq(acl, k.Web.Count("PUT", "comp=acl"), "again: no new links, so the devices keep sending");
            T.Check(again.State.Made.Exists(delegate (SetupMade m) { return m.Title == "Customer code" && m.WasThere && m.Detail.Contains("Northwind Traders"); }), "again: and it says why");
            T.Eq(CustomerSituation.Reuse, again.Situation("northwind traders"), "again: the customer is reused");
            T.Check(Throws(delegate { again.RunCustomer("Fabrikam", "", null, false); }) && k.Book.Find("Fabrikam") == null, "again: another name cannot take over the account without new links");
            again.RunCustomer("northwind traders", "", null, false);
            T.Eq(code, again.Code, "again: the customer code is the same");
            T.Eq(saves, k.Saves, "again: the customer list is not changed");
            T.Eq("https://contosotrackvice.blob.core.windows.net/tv-contoso?sp=rl&sig=x", k.Book.Find("Contoso").AgentLocation, "again: Your storage's customer is not changed");

            // Your storage cannot be named as the customer's account.
            Kit y = new Kit("azure");
            YourStorageSaved(y);
            StoragePlan wrong = SetupStorage.PlanForCustomer(y.Arm(), y.Arm().Subscriptions(), null, y.Book.All, "northwind");
            wrong.Existing = null;
            wrong.AccountName = "contosotrackvice";
            int puts = y.Web.Count("PUT", "");
            SetupProblem pr = SetupErrorMap.Explain(Catch(delegate { y.Run.RunCustomerStorage(y.Arm(), wrong, Exe, "2.2.0"); }), "set up the storage");
            T.Check(pr != null && pr.Why.Contains("is Your storage") && !y.Run.State.StorageDone, "again: Your storage is refused as the customer's account");
            T.Eq(puts, y.Web.Count("PUT", ""), "again: and nothing is made");
            T.Check(Throws(delegate { y.Run.RunCustomer("Northwind Traders", "", null, false); }) && y.Book.Find("Northwind Traders") == null, "again: no customer without its storage");

            // Once the customer is added the place stays.
            T.Check(Throws(delegate { k.Run.ChoosePlace(SetupWizard.PlaceYours); }) && SetupWizard.InCustomerAzure(k.Run.State), "again: the place of an added customer is not changed");
        }
    }
}
