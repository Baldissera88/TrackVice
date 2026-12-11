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
