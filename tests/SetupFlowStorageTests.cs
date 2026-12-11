namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;

    // Set up a customer in the customer's own Azure, stopped half way and run again.
    public static partial class SetupWizardTests
    {
        public static void SetupFlowStorage()
        {
            CodeLostAfterSave();
            KeyAccessOffStops();
            ListFailsMakesNothing();
            NameKeptWhenLaterPartFails();
            ScriptKeptWhenAssignFails();
        }

        // The platform script was added and its assignment failed: Retry assigns the script this wizard added, without
        // asking whether to replace a script it did not add, and adds no second one.
        static void ScriptKeptWhenAssignFails()
        {
            Kit b = new Kit("azure");
            b.Run.RunStorage(b.Arm(), b.Plan(), Exe, "2.2.0");
            b.Run.RunCustomer("Woodgrove", "", null, false);
            b.Run.ConfirmTenant(DemoWizardWeb.TenantId);
            b.Web.Status = 500;
            b.Web.Only = "/assign";
            T.Check(Throws(delegate { b.Run.RunDevices(SetupWizard.TargetAutopilot, null, b.Intune(), delegate { return false; }, null); }), "assign fails: the step stops");
            T.Eq(DemoAddCustomerWeb.ScriptId, b.Run.State.ScriptId, "assign fails: the script added is kept as this wizard's own");
            T.Eq(DemoWizardWeb.TenantId, b.Run.State.ScriptTenant, "assign fails: with its tenant");
            T.Check(!b.Run.State.DevicesDone, "assign fails: the step is not done");
            Predicate<WebCall> create = delegate (WebCall c) { return c.Method == "POST" && c.Url == IntuneScripts.ScriptsUrl; };
            int creates = b.Web.Calls.FindAll(create).Count;
            T.Eq(1, creates, "assign fails: one script was added");
            b.Web.Status = 0;
            bool asked = false;
            SetupWizardRun again = new SetupWizardRun(SetupWizardState.Parse(b.Run.State.Text()), b.Web, b.Secrets, b.Keys, b.Book);
            again.Now = delegate { return Now; };
            again.SaveBook = delegate { b.Saves++; };
            again.SignedTenantId = DemoWizardWeb.TenantId;
            again.RunDevices(SetupWizard.TargetAutopilot, null, b.Intune(), delegate { asked = true; return false; }, null);
            T.Check(!asked, "assign fails: Retry does not ask about the wizard's own script");
            T.Eq(creates, b.Web.Calls.FindAll(create).Count, "assign fails: no second script");
            T.Check(again.State.DevicesDone && b.Web.Assigned == DemoAddCustomerWeb.GroupId, "assign fails: Retry assigns it");
        }

        sealed class FailPut : IWeb
        {
            readonly IWeb inner;
            public string Part;
            public FailPut(IWeb inner) { this.inner = inner; }
            public WebReply Send(WebCall c) { return Part != null && c.Method == "PUT" && c.Url.Contains(Part) ? new WebReply(500, "") : inner.Send(c); }
        }

        // The account was made, then publishing TrackVice to it failed. The name typed on the Names card is kept at once,
        // so the run opened again finds the account by it and makes no second one, also with a name no style gives.
        static void NameKeptWhenLaterPartFails()
        {
            Kit k = new Kit("azure");
            FailPut w = new FailPut(k.Web);
            w.Part = "/agent/latest.json";
            Arm b = new Arm(w, delegate { return DemoWizardWeb.Token("user_impersonation"); });
            b.Pause = delegate { };
            SetupWizardRun run = new SetupWizardRun(new SetupWizardState(), w, k.Secrets, k.Keys, k.Book);
            run.Now = delegate { return Now; };
            run.Choose("azure");
            StoragePlan p = SetupStorage.PlanForCustomer(b, b.Subscriptions(), null, k.Book.All, "northwind", NamingPattern.Of(NamingPattern.Caf), null);
            p.Names.Edit(NameKind.StorageAccount, "nwlogsx");
            p.Names.Edit(NameKind.ResourceGroup, "nw-rg");
            T.Eq(null, p.Problem(), "kept name: the typed names are fine");
            T.Check(Throws(delegate { run.RunCustomerStorage(b, p, Exe, "2.2.0"); }), "kept name: publishing fails after the account is made");
            T.Eq(1, k.Web.Count("PUT", "/storageAccounts/nwlogsx?"), "kept name: the account was made");
            T.Check(!run.State.StorageDone, "kept name: the storage is not done");
            T.Eq("nwlogsx", run.State.StorageAccount, "kept name: its name is in the state");
            T.Eq("nwlogsx", NamePlan.Kept(run.State.Names, NameKind.StorageAccount), "kept name: and on the kept Names");

            // Opened again: a new window on the kept state, and the account is listed now.
            SetupWizardState kept = SetupWizardState.Parse(run.State.Text());
            IWeb listed = new Answer(k.Web, "/providers/Microsoft.Storage/storageAccounts?", 200, "{\"value\":[" + AccountJson("nwlogsx", "nw-rg") + "]}");
            Arm c = new Arm(listed, delegate { return DemoWizardWeb.Token("user_impersonation"); });
            c.Pause = delegate { };
            StoragePlan again = SetupStorage.PlanForCustomer(c, c.Subscriptions(), null, k.Book.All, "northwind", NamingPattern.Of(NamingPattern.Caf), kept.Names);
            T.Check(again.Existing != null && again.Existing.Name == "nwlogsx", "kept name: the run opened again finds the account it made");
            SetupWizardRun second = new SetupWizardRun(kept, listed, k.Secrets, k.Keys, k.Book);
            second.Now = delegate { return Now; };
            second.RunCustomerStorage(c, again, Exe, "2.2.0");
            T.Eq(1, k.Web.Count("PUT", "/storageAccounts/nwlogsx?"), "kept name: no second account");
            T.Check(second.State.StorageDone && second.State.StorageAccount == "nwlogsx", "kept name: the storage is done");
        }

        sealed class Busy : IWeb
        {
            readonly IWeb inner;
            public bool Fail = true;
            public Busy(IWeb inner) { this.inner = inner; }
            public WebReply Send(WebCall c)
            {
                if (Fail && c.Method == "GET" && c.Url.Contains("/providers/Microsoft.Storage/storageAccounts?"))
                    return new WebReply(503, "{\"error\":{\"code\":\"ServerBusy\",\"message\":\"The server is busy.\"}}");
                return inner.Send(c);
            }
        }

        // The storage accounts of the customer's subscription could not be read (Azure busy) on a run opened again: no
        // second account is made next to the one an earlier run made. Retry reads them again and finds it.
        static void ListFailsMakesNothing()
        {
            Kit k = new Kit("azure");
            IWeb listed = new Answer(k.Web, "/providers/Microsoft.Storage/storageAccounts?", 200, "{\"value\":[" + AccountJson(CustomerAccount, "rg-trackvice") + "]}");
            Busy w = new Busy(listed);
            Arm b = new Arm(w, delegate { return DemoWizardWeb.Token("user_impersonation"); });
            b.Pause = delegate { };
            SetupWizardRun run = new SetupWizardRun(new SetupWizardState(), w, k.Secrets, k.Keys, k.Book);
            run.Now = delegate { return Now; };
            run.Choose("azure");
            StoragePlan p = SetupStorage.PlanForCustomer(b, b.Subscriptions(), null, k.Book.All, "northwind", NamingPattern.Of(NamingPattern.Classic), null);
            T.Check(p.NewAccount && p.LookAgain, "list fails: the plan says to look again");
            string why = p.Problem();
            T.Check(why != null && why.Contains("could not read the storage accounts") && why.Contains("second one") && why.Contains("Retry"), "list fails: the problem says what and what to do: " + why);
            int puts = k.Web.Count("PUT", "");
            T.Check(Throws(delegate { run.RunCustomerStorage(b, p, Exe, "2.2.0"); }), "list fails: Set up storage stops");
            T.Eq(puts, k.Web.Count("PUT", ""), "list fails: nothing is made");
            SetupProblem pr = SetupErrorMap.Explain(new SetupException(why), "set up the storage");
            T.Check(pr.Do.Contains("Retry"), "list fails: the card says Retry: " + pr.Do);

            w.Fail = false;
            StoragePlan again = SetupStorage.PlanForCustomer(b, b.Subscriptions(), null, k.Book.All, "northwind", NamingPattern.Of(NamingPattern.Classic), null);
            T.Check(!again.LookAgain && again.Existing != null && again.Existing.Name == CustomerAccount, "list fails: read again, the account is found and used");
        }

        sealed class Switch : IWeb
        {
            readonly IWeb inner;
            public string List;
            public Switch(IWeb inner) { this.inner = inner; }
            public WebReply Send(WebCall c) { return List != null && c.Url.Contains("/providers/Microsoft.Storage/storageAccounts?") ? new WebReply(200, List) : inner.Send(c); }
        }

        // An account that is there with account key access off is not used for links that cannot work; turned on in the
        // portal, Retry goes on with the same plan.
        static void KeyAccessOffStops()
        {
            Kit k = new Kit("azure");
            Switch w = new Switch(k.Web);
            string off = AccountJson(CustomerAccount, "rg-trackvice").Replace("\"properties\":{", "\"properties\":{\"allowSharedKeyAccess\":false,");
            w.List = "{\"value\":[" + off + "]}";
            Arm b = new Arm(w, delegate { return DemoWizardWeb.Token("user_impersonation"); });
            b.Pause = delegate { };
            SetupWizardRun run = new SetupWizardRun(new SetupWizardState(), w, k.Secrets, k.Keys, k.Book);
            run.Now = delegate { return Now; };
            run.Choose("azure");
            StoragePlan p = SetupStorage.PlanForCustomer(b, b.Subscriptions(), null, k.Book.All, "northwind");
            T.Check(p.Existing != null && p.Existing.SharedKeyOff, "key off: the account is found, with key access off");
            int puts = k.Web.Count("PUT", "");
            SetupProblem pr = SetupErrorMap.Explain(Catch(delegate { run.RunCustomerStorage(b, p, Exe, "2.2.0"); }), "set up the storage");
            T.Check(pr != null && pr.Why.Contains("does not allow storage account key access") && pr.Do.Contains("Allow storage account key access") && pr.Do.Contains("Nothing was changed"), "key off: says what and where to turn on: " + (pr == null ? "" : pr.Text));
            T.Eq(puts, k.Web.Count("PUT", ""), "key off: nothing is made");
            T.Check(!run.State.StorageDone && !run.HoldsCustomerStorage, "key off: the storage is not done");

            w.List = "{\"value\":[" + AccountJson(CustomerAccount, "rg-trackvice") + "]}";
            run.RunCustomerStorage(b, p, Exe, "2.2.0");
            T.Check(run.State.StorageDone && run.HoldsCustomerStorage && !p.Existing.SharedKeyOff, "key off: turned on, Retry with the same plan goes on");
            string made = SetupWizardRun.KeyAccessOff("x", true);
            T.Check(made.Contains("were made and stay") && !made.Contains("Nothing was changed"), "key off on a new account: says what was made");
        }

        // The customer was saved to the list, and the run stopped before its customer code was kept. Opened again, the
        // Storage step finds the account by the customer's name and makes links; the Customer step then gives the same
        // customer its code, and does not ask to replace "other storage" it does not have.
        static void CodeLostAfterSave()
        {
            Customer contoso;
            Kit k = CustomerKit(out contoso);
            Arm a = k.Arm();
            k.Run.RunCustomerStorage(a, SetupStorage.PlanForCustomer(a, a.Subscriptions(), OwnStorage.Load(k.Secrets), k.Book.All, "northwind"), Exe, "2.2.0");
            k.Run.RunCustomer("Northwind Traders", DemoWizardWeb.TenantId, null, false);
            // As if the code had not been kept.
            k.Secrets.Save("CustomerCode.Northwind Traders", null);
            T.Eq(null, CustomerCodes.Load(k.Secrets, "Northwind Traders"), "half way: the code is gone");

            IWeb listed = new Answer(k.Web, "/providers/Microsoft.Storage/storageAccounts?", 200, "{\"value\":[" + AccountJson(CustomerAccount, "rg-trackvice") + "]}");
            Arm b = new Arm(listed, delegate { return DemoWizardWeb.Token("user_impersonation"); });
            b.Pause = delegate { };
            SetupWizardState kept = SetupWizardState.Parse(k.Run.State.Text());
            SetupWizardRun again = new SetupWizardRun(kept, listed, k.Secrets, k.Keys, k.Book);
            again.Now = delegate { return Now; };
            again.SaveBook = delegate { k.Saves++; };
            // No code on this PC: the customer is not saved, so the run goes back to Storage.
            T.Eq("storage", SetupWizard.Resume(again.State, Facts(true, true, false, true, true)), "half way: opened again at Storage");
            StoragePlan p = SetupStorage.PlanForCustomer(b, b.Subscriptions(), OwnStorage.Load(k.Secrets), k.Book.All, "northwind");
            T.Check(p.Existing != null && p.Existing.Name == CustomerAccount, "half way: the account is found");
            int accounts = k.Web.Count("PUT", "/storageAccounts/" + CustomerAccount + "?");
            again.RunCustomerStorage(b, p, Exe, "2.2.0");
            T.Eq(accounts, k.Web.Count("PUT", "/storageAccounts/" + CustomerAccount + "?"), "half way: no second account");
            T.Eq(CustomerSituation.Reuse, again.Situation("Northwind Traders"), "half way: the customer reads this account, so it is reused, not replaced");
            again.RunCustomer("Northwind Traders", "", null, false);
            T.Check(again.Code != null && StorageFinder.AccountOf(CustomerCode.Parse(again.Code).Upload) == CustomerAccount, "half way: the customer gets its code for the account");
            T.Eq(1, CountNamed(k.Book, "Northwind Traders"), "half way: still one customer of that name");

            // A customer that reads another account is still asked about.
            Customer other = k.Book.Find("Northwind Traders").Copy();
            other.AgentLocation = "https://adatumlogs.blob.core.windows.net/trackvice?sp=rl&sig=x";
            k.Book.Update("Northwind Traders", other);
            k.Secrets.Save("CustomerCode.Northwind Traders", null);
            T.Eq(CustomerSituation.Update, again.Situation("Northwind Traders"), "half way: another account is still an update that asks first");
        }

        static int CountNamed(CustomerBook b, string name)
        {
            int n = 0;
            foreach (Customer c in b.All) if (string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase)) n++;
            return n;
        }
    }
}
