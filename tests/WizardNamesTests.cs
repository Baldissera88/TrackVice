namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;

    // The Names cards of Set up a customer: the names flow into what is made, a bad or taken name stops Next, a taken
    // name gets a free one, what is there is reused, the classic style makes the names of 2.8.1, and a second run finds
    // what the first one made.
    public static partial class SetupWizardTests
    {
        static void NamesCards()
        {
            NamesRules();
            NamesTaken();
            NamesStorageFlow();
            NamesStorageReuse();
            NamesClassic();
            NamesDevicesFlow();
            NamesStatusGroup();
            NamesKept();
        }

        static NamingContext Ctx(string customer)
        {
            NamingContext c = new NamingContext();
            c.Customer = customer;
            c.Region = "westeurope";
            return c;
        }

        static NamingPattern Caf()
        {
            return NamingPattern.Of(NamingPattern.Caf);
        }

        static void NamesRules()
        {
            NamePlan p = NamePlan.ForStorage(Ctx("northwind"), Caf());
            T.Eq(3, p.Rows.Count, "names: resource group, storage account, containers");
            T.Eq(Naming.Suggest(NameKind.ResourceGroup, Ctx("northwind"), Caf()), p.Name(NameKind.ResourceGroup), "names: the suggestion of Naming");
            T.Eq("stnorthwindtv01", p.Name(NameKind.StorageAccount), "names: the CAF storage account");
            NameRow c = p.Row(NameKind.Container);
            T.Check(c.Fixed && c.Value.Contains(Arm.Sessions) && c.Value.Contains(Arm.AgentFiles), "names: the containers are shown, read-only");
            T.Check(!p.Edit(NameKind.Container, "mine"), "names: and cannot be edited");
            T.Eq(Arm.Sessions, p.Name(NameKind.Container), "names: the uploads container keeps its name");
            T.Eq(null, p.Problem(), "names: the suggestions pass");

            T.Check(p.Edit(NameKind.StorageAccount, "North_Wind"), "names: an edit");
            T.Check(p.Problem() != null && p.Problem().StartsWith("Storage account: "), "names: a bad name is a problem (" + p.Problem() + ")");
            T.Check(p.Row(NameKind.StorageAccount).Line.Contains("lowercase"), "names: the line under it says why");
            WizardGate g = new WizardGate();
            g.Step = SetupWizard.Storage;
            g.CustomerAzure = true;
            g.StorageReady = true;
            g.NamesProblem = p.Problem();
            T.Eq(p.Problem(), SetupWizard.Blocked(g), "names: it blocks Next on the Storage step");
            g.Step = SetupWizard.Devices;
            T.Eq(p.Problem(), SetupWizard.Blocked(g), "names: and on the Devices step");
            g.NamesProblem = "";
            T.Eq(null, SetupWizard.Blocked(g), "names: nothing else blocks it");
            p.Edit(NameKind.StorageAccount, "northwindtv");
            T.Eq(null, p.Problem(), "names: a good edit passes");
            T.Check(p.Row(NameKind.StorageAccount).Line.StartsWith("Your name. Suggested: stnorthwindtv01."), "names: an edit says so, with the suggestion");
            p.Edit(NameKind.ResourceGroup, "");
            T.Check(p.Problem() != null && p.Problem().StartsWith("Resource group: "), "names: an empty resource group stops Next");

            NamePlan d = NamePlan.ForDevices(Ctx("Northwind Traders"), Caf(), true, true, false, true, true);
            T.Eq(ScriptNames.Name("Northwind Traders"), d.Name(NameKind.IntuneScript), "names: the platform script");
            T.Eq(AddCustomerRun.GroupName, d.Name(NameKind.EntraGroup), "names: the Entra group");
            T.Check(d.Row(NameKind.SccmPackage).Fixed && d.Name(NameKind.SccmPackage) == TsAgentPackage.Name, "names: the SCCM package, fixed");
            T.Check(d.Row(NameKind.KeyVaultSecret).Fixed && d.Name(NameKind.KeyVaultSecret) == VaultCustomers.SecretName("Northwind Traders"), "names: the Key Vault secret, fixed");
            d.Edit(NameKind.IntuneScript, "TrackVice\tagent");
            T.Check(d.Problem() != null && d.Problem().StartsWith("Intune platform script: "), "names: a tab in a script name stops Next");
            T.Eq(NamePlan.Kept(null, NameKind.IntuneScript), null, "names: nothing kept, nothing found");
        }

        static void NamesTaken()
        {
            FakeNameAvailability f = new FakeNameAvailability();
            f.Taken.Add("stnorthwindtv01");
            f.There.Add("rg-trackvice-northwind-weu");
            NamePlan p = NamePlan.ForStorage(Ctx("northwind"), Caf());
            p.CheckAll(f);
            NameRow st = p.Row(NameKind.StorageAccount);
            T.Check(st.Taken, "taken: the storage account name is taken");
            T.Eq("stnorthwindtv02", st.Alternatives.Count > 0 ? st.Alternatives[0] : "", "taken: Naming.Alternatives offers the next one");
            T.Check(p.Problem() != null && p.Problem().Contains("is taken") && p.Problem().Contains("stnorthwindtv02"), "taken: Next is blocked and says what to use");
            T.Check(st.Line.Contains("Free: stnorthwindtv02"), "taken: the line offers it");
            NameRow rg = p.Row(NameKind.ResourceGroup);
            T.Check(rg.Exists && rg.Line.StartsWith(NameRow.ReuseText), "taken: a resource group that is there will be reused");
            T.Check(p.UseAlternative(NameKind.StorageAccount), "taken: Use takes the alternative");
            T.Eq("stnorthwindtv02", p.Name(NameKind.StorageAccount), "taken: in the box");
            T.Eq(null, p.Problem(), "taken: not checked yet, so nothing stops Next");
            p.CheckAll(f);
            T.Check(!p.Row(NameKind.StorageAccount).Taken && p.Row(NameKind.StorageAccount).State == NameState.Free, "taken: the alternative is free");

            // A typed name that is taken gets its own numbered names.
            p.Edit(NameKind.StorageAccount, "northwindtrackvice");
            f.Taken.Add("northwindtrackvice");
            p.CheckAll(f);
            T.Eq("northwindtrackvice02", p.Row(NameKind.StorageAccount).Alternatives[0], "taken: a typed name gets a number");
            // An answer for a name that was changed since is dropped.
            p.Edit(NameKind.StorageAccount, "northwindother");
            p.Take(NameKind.StorageAccount, "northwindtrackvice", NameCheck.Of(NameState.Taken, "x"), null);
            T.Check(!p.Row(NameKind.StorageAccount).Taken, "taken: a late answer for an old name is dropped");
            // A check that fails is not a reason to stop.
            p.CheckAll(new Throwing());
            T.Eq(null, p.Problem(), "taken: a check that fails does not block Next");
        }

        sealed class Throwing : INameAvailability
        {
            public NameCheck Check(NameKind kind, string name) { throw new InvalidOperationException("offline"); }
        }

        // The names of the card are the ones the storage account and its resource group are made with.
        static void NamesStorageFlow()
        {
            Kit k = new Kit("azure");
            Arm a = k.Arm();
            StoragePlan plan = SetupStorage.PlanForCustomer(a, a.Subscriptions(), null, k.Book.All, "northwind", Caf(), k.Run.State.Names);
            T.Check(plan.Names != null && plan.NewAccount, "storage flow: a new account has a Names card");
            T.Eq("stnorthwindtv01", plan.AccountName, "storage flow: the CAF name");
            T.Eq("rg-trackvice-northwind-weu", plan.ResourceGroup, "storage flow: the CAF resource group");
            plan.Names.Edit(NameKind.StorageAccount, "nwtrackvicedata");
            plan.Names.Edit(NameKind.ResourceGroup, "rg-northwind-tv");
            plan.Names.Edit(NameKind.StorageAccount, "NW_bad");
            T.Check(plan.Problem() != null && plan.Problem().StartsWith("Storage account"), "storage flow: the plan refuses a bad name");
            T.Check(Throws(delegate { k.Run.RunCustomerStorage(a, plan, Exe, "2.8.2"); }), "storage flow: and nothing is made with it");
            T.Eq(0, k.Web.Count("PUT", "/storageAccounts/"), "storage flow: nothing was made");
            plan.Names.Edit(NameKind.StorageAccount, "nwtrackvicedata");
            k.Run.RunCustomerStorage(a, plan, Exe, "2.8.2");
            T.Eq(1, k.Web.Count("PUT", "/resourcegroups/rg-northwind-tv?"), "storage flow: the resource group of the card is made");
            T.Eq(1, k.Web.Count("PUT", "/resourceGroups/rg-northwind-tv/providers/Microsoft.Storage/storageAccounts/nwtrackvicedata?"), "storage flow: the account of the card, in it");
            T.Eq(0, k.Web.Count("PUT", "/storageAccounts/stnorthwindtv01"), "storage flow: not the suggestion");
            T.Eq("nwtrackvicedata", k.Run.State.StorageAccount, "storage flow: the state names it");
            T.Eq("nwtrackvicedata", NamePlan.Kept(k.Run.State.Names, NameKind.StorageAccount), "storage flow: the names are kept");
            T.Eq("rg-northwind-tv", NamePlan.Kept(k.Run.State.Names, NameKind.ResourceGroup), "storage flow: both");
            T.Eq(1, k.Web.Count("PUT", "/blobServices/default/containers/" + Arm.Sessions + "?"), "storage flow: the containers keep their names");

            // Run again (a window opened again): the kept name finds the account, wherever it is.
            Web w = new Web();
            IWeb listed = new Answer(w, "/providers/Microsoft.Storage/storageAccounts?", 200, "{\"value\":[" + AccountJson("nwtrackvicedata", "rg-northwind-tv") + "]}");
            Arm b = new Arm(listed, delegate { return "t"; });
            StoragePlan again = SetupStorage.PlanForCustomer(b, b.Subscriptions(), null, new List<Customer>(), "northwind", Caf(), k.Run.State.Names);
            T.Check(again.Existing != null && again.Existing.Name == "nwtrackvicedata", "storage flow: a second run finds the account it made");
            // A CAF account is found as well when nothing is kept: its resource group looks like TrackVice's.
            listed = new Answer(w, "/providers/Microsoft.Storage/storageAccounts?", 200, "{\"value\":[" + AccountJson("stnorthwindtv01", "rg-data") + "]}");
            b = new Arm(listed, delegate { return "t"; });
            again = SetupStorage.PlanForCustomer(b, b.Subscriptions(), null, new List<Customer>(), "northwind", Caf(), null);
            T.Check(again.Existing != null && again.Existing.Name == "stnorthwindtv01", "storage flow: the account with the CAF name is found by its name");
            listed = new Answer(w, "/providers/Microsoft.Storage/storageAccounts?", 200, "{\"value\":[" + AccountJson("northwinddata", "rg-trackvice-northwind-weu") + "]}");
            b = new Arm(listed, delegate { return "t"; });
            again = SetupStorage.PlanForCustomer(b, b.Subscriptions(), null, new List<Customer>(), "northwind", Caf(), null);
            T.Check(again.Existing != null && again.Existing.Name == "northwinddata", "storage flow: and one in a CAF resource group");
            // An old one is found with the CAF style too.
            listed = new Answer(w, "/providers/Microsoft.Storage/storageAccounts?", 200, "{\"value\":[" + AccountJson(CustomerAccount, "rg-trackvice") + "]}");
            b = new Arm(listed, delegate { return "t"; });
            again = SetupStorage.PlanForCustomer(b, b.Subscriptions(), null, new List<Customer>(), "northwind", Caf(), null);
            T.Check(again.Existing != null && again.Existing.Name == CustomerAccount, "storage flow: an account of 2.8.1 is still found");
        }

        // What is there wins over the suggestion, and the card says it is reused.
        static void NamesStorageReuse()
        {
            Web w = new Web();
            IWeb listed = new Answer(w, "/providers/Microsoft.Storage/storageAccounts?", 200, "{\"value\":[" + AccountJson(CustomerAccount, "rg-data") + "]}");
            Arm b = new Arm(listed, delegate { return "t"; });
            StoragePlan p = SetupStorage.PlanForCustomer(b, b.Subscriptions(), null, new List<Customer>(), "northwind", Caf(), null);
            T.Check(p.Existing != null && p.Names != null, "reuse: the account there has a Names card");
            NameRow st = p.Names.Row(NameKind.StorageAccount), rg = p.Names.Row(NameKind.ResourceGroup);
            T.Check(st.Reused && st.Value == CustomerAccount && st.Line.StartsWith(NameRow.ReuseText), "reuse: the storage account is reused, not the CAF name");
            T.Check(rg.Reused && rg.Value == "rg-data", "reuse: with its resource group");
            T.Check(!p.Names.Edit(NameKind.StorageAccount, "other"), "reuse: a reused name is not edited");
            T.Eq(null, p.Problem(), "reuse: nothing to fix");

            // A resource group of the suggestion that is there: the new account goes in it.
            IWeb groups = new Answer(w, "/resourcegroups?", 200, "{\"value\":[{\"name\":\"rg-trackvice-northwind-weu\",\"location\":\"westeurope\"}]}");
            Arm c = new Arm(groups, delegate { return "t"; });
            Kit k = new Kit("azure");
            p = SetupStorage.PlanForCustomer(c, c.Subscriptions(), null, k.Book.All, "northwind", Caf(), null);
            T.Check(p.NewAccount && !p.NewGroup && p.ResourceGroup == "rg-trackvice-northwind-weu", "reuse: the resource group there is used");
            T.Check(p.Names.Row(NameKind.ResourceGroup).Exists && p.Names.Row(NameKind.ResourceGroup).Line.StartsWith(NameRow.ReuseText), "reuse: the card says it is reused");
            p.Names.Edit(NameKind.ResourceGroup, "rg-new");
            p.TakeNames();
            T.Check(p.NewGroup && p.ResourceGroup == "rg-new", "reuse: another name makes a new group");
        }

        // The classic style makes the names TrackVice 2.8.1 made, byte for byte.
        static void NamesClassic()
        {
            NamingPattern classic = NamingPattern.Of(NamingPattern.Classic);
            Kit k = new Kit("azure");
            Arm a = k.Arm();
            StoragePlan old = SetupStorage.PlanForCustomer(a, a.Subscriptions(), null, k.Book.All, "northwind");
            StoragePlan now = SetupStorage.PlanForCustomer(a, a.Subscriptions(), null, k.Book.All, "northwind", classic, null);
            T.Eq(CustomerAccount, old.AccountName, "classic: 2.8.1 named the account so");
            T.Eq(old.AccountName, now.AccountName, "classic: the same storage account");
            T.Eq(StoragePlan.DefaultGroup, now.ResourceGroup, "classic: rg-trackvice");
            T.Eq(old.ResourceGroup, now.ResourceGroup, "classic: the same resource group");
            T.Eq(old.Region, now.Region, "classic: the same region");
            foreach (string c in new string[] { "Nørdvind", "Northwind Traders A/S of the North Sea", "", "Æble" })
            {
                string label = SetupStorage.CustomerLabel(c);
                T.Eq(Arm.Suggest(label, 0), Naming.Suggest(NameKind.StorageAccount, Ctx(label), classic), "classic: the account of " + c);
                T.Eq(Arm.Suggest(label, 1), Naming.Alternatives(NameKind.StorageAccount, Ctx(label), classic, 1)[0], "classic: and the next one");
                T.Eq(ScriptNames.Name(c), Naming.Suggest(NameKind.IntuneScript, Ctx(c), classic), "classic: the script of " + c);
            }
            T.Eq(AddCustomerRun.GroupName, Naming.Suggest(NameKind.EntraGroup, Ctx("Northwind"), classic), "classic: the group");
            NamePlan d = NamePlan.ForDevices(Ctx("Northwind Traders"), classic, true, true, true, true, false);
            T.Eq(StatusScript.Name, d.Name(NameKind.Remediation), "classic: the remediation");
            T.Eq(TsAgentPackage.Name, d.Name(NameKind.SccmPackage), "classic: the package");

            // A taken first name gives the next one, as 2.8.1 did, and the card says why.
            Web w = new Web();
            w.Inner.TakenAccounts.Add(CustomerAccount);
            Arm b = new Arm(w, delegate { return "t"; });
            b.Pause = delegate { };
            now = SetupStorage.PlanForCustomer(b, b.Subscriptions(), null, new List<Customer>(), "northwind", classic, null);
            T.Eq("northwindtrackvice1", now.AccountName, "classic: the next free name, as before");
            T.Check(now.Names.Row(NameKind.StorageAccount).Line.StartsWith(CustomerAccount + " is taken"), "classic: the card says the first one is taken");
            T.Eq(null, now.Problem(), "classic: and Next is not blocked");

            // The wizard run with the classic names makes the same calls as without a card.
            Kit k1 = new Kit("azure"), k2 = new Kit("azure");
            k1.Run.RunCustomerStorage(k1.Arm(), SetupStorage.PlanForCustomer(k1.Arm(), k1.Arm().Subscriptions(), null, k1.Book.All, "northwind"), Exe, "2.8.2");
            k2.Run.RunCustomerStorage(k2.Arm(), SetupStorage.PlanForCustomer(k2.Arm(), k2.Arm().Subscriptions(), null, k2.Book.All, "northwind", classic, null), Exe, "2.8.2");
            T.Eq(Urls(k1.Web, "PUT"), Urls(k2.Web, "PUT"), "classic: the same resources are made");
        }

        static string Urls(Web w, string method)
        {
            List<string> l = new List<string>();
            foreach (WebCall c in w.Calls) if (c.Method == method && !c.Url.Contains("blob.core.windows.net")) l.Add(c.Url);
            return string.Join("\n", l.ToArray());
        }

        // Intune: a web that keeps the groups and scripts by name, so a second run finds what the first made.
        sealed class NamedIntune : IWeb
        {
            public readonly Web Inner = new Web();
            public readonly Dictionary<string, string> Groups = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            public readonly List<string[]> Scripts = new List<string[]>();
            public readonly List<WebCall> Calls = new List<WebCall>();

            public WebReply Send(WebCall c)
            {
                Calls.Add(c);
                string u = c.Url;
                if (u.StartsWith(IntuneSetup.GroupsUrl + "?$filter=") && c.Method == "GET")
                {
                    string f = Uri.UnescapeDataString(u);
                    foreach (KeyValuePair<string, string> g in Groups)
                        if (f.Contains("'" + g.Key.Replace("'", "''") + "'"))
                            return new WebReply(200, "{\"value\":[{\"id\":\"" + g.Value + "\",\"displayName\":" + SetupJson.Write(g.Key) + ",\"membershipRule\":" + SetupJson.Write(AddCustomerRun.GroupRule) + "}]}");
                    return new WebReply(200, "{\"value\":[]}");
                }
                if (u == IntuneSetup.GroupsUrl && c.Method == "POST")
                {
                    string name = Http.Str(ImeJson.Parse(c.Text) as Dictionary<string, object>, "displayName");
                    string id = "9a" + Groups.Count.ToString("000000") + "-1b2c-4d3e-8f4a-5b6c7d8e9f00";
                    Groups[name] = id;
                    return new WebReply(201, "{\"id\":\"" + id + "\"}");
                }
                if (u.StartsWith(IntuneScripts.ScriptsUrl + "?$select"))
                {
                    List<string> v = new List<string>();
                    foreach (string[] s in Scripts) v.Add("{\"id\":\"" + s[0] + "\",\"displayName\":" + SetupJson.Write(s[1]) + ",\"description\":" + SetupJson.Write(s[2]) + ",\"fileName\":" + SetupJson.Write(s[3]) + "}");
                    return new WebReply(200, "{\"value\":[" + string.Join(",", v.ToArray()) + "]}");
                }
                if (u == IntuneScripts.ScriptsUrl && c.Method == "POST")
                {
                    Dictionary<string, object> d = ImeJson.Parse(c.Text) as Dictionary<string, object>;
                    string id = "5c" + Scripts.Count.ToString("000000") + "-2d3e-4f5a-8b6c-7d8e9f0a1b2c";
                    Scripts.Add(new string[] { id, Http.Str(d, "displayName"), Http.Str(d, "description") ?? "", Http.Str(d, "fileName") ?? "" });
                    return new WebReply(201, "{\"id\":\"" + id + "\"}");
                }
                if (u.StartsWith(IntuneScripts.ScriptsUrl + "/") && c.Method == "PATCH")
                {
                    Dictionary<string, object> d = ImeJson.Parse(c.Text) as Dictionary<string, object>;
                    foreach (string[] s in Scripts)
                        if (u.Contains(s[0]))
                        {
                            if (Http.Str(d, "displayName") != null) s[1] = Http.Str(d, "displayName");
                            if (Http.Str(d, "description") != null) s[2] = Http.Str(d, "description");
                        }
                    return new WebReply(204, "");
                }
                if (u.EndsWith("/assignments")) return new WebReply(200, "{\"value\":[]}");
                if (u.EndsWith("/assign") && c.Method == "POST") return new WebReply(204, "");
                return Inner.Send(c);
            }

            public int Posts(string url)
            {
                return Calls.FindAll(delegate (WebCall c) { return c.Method == "POST" && c.Url == url; }).Count;
            }
        }

        static string IntuneToken()
        {
            return DemoWizardWeb.Token("DeviceManagementScripts.ReadWrite.All Group.ReadWrite.All", SetupPreflight.IntuneAdmin);
        }

        // The platform script and the group get the names of the Devices card; a second run finds them.
        static void NamesDevicesFlow()
        {
            NamedIntune web = new NamedIntune();
            Kit k = new Kit("azure");
            k.Run.RunStorage(k.Arm(), k.Plan(), Exe, "2.8.2");
            k.Run.RunCustomer("Northwind Traders", DemoWizardWeb.TenantId, null, false);
            SetupWizardRun run = new SetupWizardRun(k.Run.State, web, k.Secrets, k.Keys, k.Book);
            run.Now = delegate { return Now; };
            IntuneSetup api = new IntuneSetup(web, IntuneToken);

            NamePlan names = NamePlan.ForDevices(Ctx("Northwind Traders"), Caf(), true, true, false, false, false);
            run.DeviceNames = names;
            names.Edit(NameKind.IntuneScript, "Northwind · TrackVice");
            names.Edit(NameKind.EntraGroup, "");
            T.Check(Throws(delegate { run.RunDevices(SetupWizard.TargetAutopilot, null, api, null, null); }), "devices flow: an empty group name stops the step");
            T.Eq(0, web.Posts(IntuneSetup.GroupsUrl) + web.Posts(IntuneScripts.ScriptsUrl), "devices flow: and nothing is made");
            names.Edit(NameKind.EntraGroup, "Northwind Autopilot devices");
            run.RunDevices(SetupWizard.TargetAutopilot, null, api, null, null);
            T.Check(web.Groups.ContainsKey("Northwind Autopilot devices") && web.Groups.Count == 1, "devices flow: the group of the card is made");
            T.Check(web.Scripts.Count == 1 && web.Scripts[0][1] == "Northwind · TrackVice", "devices flow: the platform script of the card is made");
            T.Eq("Northwind Autopilot devices", run.State.GroupName, "devices flow: the state names the group");
            T.Eq("Northwind · TrackVice", NamePlan.Kept(run.State.Names, NameKind.IntuneScript), "devices flow: the names are kept");
            T.Check(run.State.Made.Exists(delegate (SetupMade m) { return m.Title == "Platform script Northwind · TrackVice"; }), "devices flow: the checklist names it");

            // A second run, without the card (opened again): the kept names, nothing made twice, nothing renamed.
            SetupWizardState kept = SetupWizardState.Parse(run.State.Text());
            SetupWizardRun again = new SetupWizardRun(kept, web, k.Secrets, k.Keys, k.Book);
            again.Now = delegate { return Now; };
            again.RunDevices(SetupWizard.TargetAutopilot, null, api, delegate { return false; }, null);
            T.Eq(1, web.Posts(IntuneSetup.GroupsUrl), "devices flow: again: the group is found by its name");
            T.Eq(1, web.Posts(IntuneScripts.ScriptsUrl), "devices flow: again: the script is found");
            T.Eq("Northwind \u00b7 TrackVice", web.Scripts[0][1], "devices flow: again: the script this guide made gets its content again and keeps its name");

            // The card of a second run shows the script as reused: its name wins, and the run asks for no name.
            NamePlan card = NamePlan.ForDevices(Ctx("Northwind Traders"), Caf(), true, true, false, false, false);
            card.Restore(kept.Names);
            T.Eq("Northwind Autopilot devices", card.Name(NameKind.EntraGroup), "devices flow: the card shows the kept group name");
            FoundScript f = api.FindScriptFor("Northwind Traders", kept.ScriptId);
            card.Reuse(NameKind.IntuneScript, f.Name, "This customer's script in Intune.");
            T.Check(card.Row(NameKind.IntuneScript).Reused && card.Row(NameKind.IntuneScript).Line.StartsWith(NameRow.ReuseText), "devices flow: already exists, will be reused");
            FakeNameAvailability there = new FakeNameAvailability();
            there.There.Add("Northwind Autopilot devices");
            card.CheckAll(there);
            T.Check(card.Row(NameKind.EntraGroup).Exists, "devices flow: the group there is reused too");
            again.DeviceNames = card;
            again.RunDevices(SetupWizard.TargetAutopilot, null, api, delegate { return false; }, null);
            T.Check(web.Posts(IntuneScripts.ScriptsUrl) == 1 && web.Posts(IntuneSetup.GroupsUrl) == 1, "devices flow: still one of each");

            // Classic: the names of 2.8.1.
            NamedIntune w2 = new NamedIntune();
            Kit k2 = new Kit("azure");
            k2.Run.RunStorage(k2.Arm(), k2.Plan(), Exe, "2.8.2");
            k2.Run.RunCustomer("Fabrikam", DemoWizardWeb.TenantId, null, false);
            SetupWizardRun cr = new SetupWizardRun(k2.Run.State, w2, k2.Secrets, k2.Keys, k2.Book);
            cr.DeviceNames = NamePlan.ForDevices(Ctx("Fabrikam"), NamingPattern.Of(NamingPattern.Classic), true, true, false, false, false);
            cr.RunDevices(SetupWizard.TargetAutopilot, null, new IntuneSetup(w2, IntuneToken), null, null);
            T.Check(w2.Groups.ContainsKey(AddCustomerRun.GroupName) && w2.Scripts[0][1] == ScriptNames.Name("Fabrikam"), "devices flow: classic makes the names of 2.8.1");
            NamedIntune w3 = new NamedIntune();
            Kit k3 = new Kit("azure");
            k3.Run.RunStorage(k3.Arm(), k3.Plan(), Exe, "2.8.2");
            k3.Run.RunCustomer("Fabrikam", DemoWizardWeb.TenantId, null, false);
            SetupWizardRun plain = new SetupWizardRun(k3.Run.State, w3, k3.Secrets, k3.Keys, k3.Book);
            plain.RunDevices(SetupWizard.TargetAutopilot, null, new IntuneSetup(w3, IntuneToken), null, null);
            T.Check(w3.Groups.ContainsKey(AddCustomerRun.GroupName) && w3.Scripts[0][1] == w2.Scripts[0][1], "devices flow: as without a card");
        }

        // Status through Intune: the group of the card is made and assigned.
        static void NamesStatusGroup()
        {
            NamedIntune web = new NamedIntune();
            CustomerBook book = new CustomerBook(new MemoryCustomerStorage(), new Plain());
            SetupWizardRun run = new SetupWizardRun(new SetupWizardState(), web, new MemorySecrets(), new MemoryKeyStore(), book);
            run.Now = delegate { return Now; };
            run.Choose(SetupDestinations.Status);
            run.RunCustomer("Northwind Traders", "northwind.onmicrosoft.com", null, false);
            NamePlan names = NamePlan.ForDevices(Ctx("Northwind Traders"), Caf(), false, true, true, false, false);
            T.Check(names.Row(NameKind.Remediation).Fixed, "status: the remediation keeps its name");
            names.Edit(NameKind.EntraGroup, "Northwind status devices");
            run.DeviceNames = names;
            T.Check(run.Work.Plan(run.State).Contains(AddCustomerRun.GroupName), "status: before, the plan names the default group");
            run.RunDevices(SetupWizard.TargetAutopilot, null, new IntuneSetup(web, IntuneToken), IntuneToken, delegate { return false; }, null);
            T.Check(web.Groups.ContainsKey("Northwind status devices") && web.Groups.Count == 1, "status: the group of the card is made");
            T.Check(run.Work.Plan(run.State).Contains("Northwind status devices"), "status: and the plan names it");
            T.Check(run.State.Made.Exists(delegate (SetupMade m) { return m.Title == "Device group Northwind status devices"; }), "status: the checklist names it");
        }

        // The names in the state: kept as text, cleaned when read, and gone with Start over.
        static void NamesKept()
        {
            SetupWizardState s = new SetupWizardState();
            s.Destination = SetupDestinations.Azure;
            NamePlan p = NamePlan.ForStorage(Ctx("northwind"), Caf());
            p.Keep(s.Names);
            T.Eq(2, s.Names.Count, "kept: two names, the containers are fixed");
            SetupWizardState back = SetupWizardState.Parse(s.Text());
            T.Eq("stnorthwindtv01", NamePlan.Kept(back.Names, NameKind.StorageAccount), "kept: read back");
            string bad = s.Text().Replace("stnorthwindtv01", "NOT a name").Replace("\"ResourceGroup\"", "\"Nothing\"");
            back = SetupWizardState.Parse(bad);
            T.Eq(0, back.Names.Count, "kept: names that break the rules or of no kind are dropped");
            back = SetupWizardState.Parse("{\"Destination\":\"azure\",\"Names\":[{\"Kind\":\"Container\",\"Name\":\"other\"},{\"Kind\":\"EntraGroup\",\"Name\":\"TV devices\"}]}");
            T.Check(back.Names.Count == 1 && NamePlan.Kept(back.Names, NameKind.EntraGroup) == "TV devices", "kept: a fixed name is never kept");
            T.Eq(0, SetupWizardState.Parse("{\"Destination\":\"azure\"}").Names.Count, "kept: a state of 2.8.1 has none");
            Kit k = new Kit("azure");
            p.Keep(k.Run.State.Names);
            k.Run.StartOver();
            T.Eq(0, k.Run.State.Names.Count, "kept: Start over forgets them");
            p.Keep(k.Run.State.Names);
            k.Run.Choose(SetupDestinations.Share);
            T.Eq(0, k.Run.State.Names.Count, "kept: so does another destination");

            NamePlan r = NamePlan.ForStorage(Ctx("northwind"), Caf());
            List<SetupName> kept = new List<SetupName>();
            SetupName n = new SetupName();
            n.Kind = "StorageAccount";
            n.Name = "nwkept";
            kept.Add(n);
            r.Restore(kept);
            T.Eq("nwkept", r.Name(NameKind.StorageAccount), "kept: restored into the card");
            r.Resuggest(Ctx("northwind"));
            T.Eq("nwkept", r.Name(NameKind.StorageAccount), "kept: a new suggestion keeps a typed name");
            NamingContext north = Ctx("northwind");
            north.Region = "northeurope";
            r.Resuggest(north);
            T.Eq("rg-trackvice-northwind-neu", r.Name(NameKind.ResourceGroup), "kept: another region renames the resource group that was not typed");
        }
    }
}
