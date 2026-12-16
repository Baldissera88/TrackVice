namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;

    // 3.0.1 package C, Overview: the setup card, the empty Now title, a source that could not be read, a device that waits for Intune.
    public static class V301OverviewTests
    {
        static Customer Made(string name, bool link, bool names, string tenant)
        {
            Customer c = new Customer();
            c.Name = name;
            if (link) c.AgentLocation = "https://contoso.blob.core.windows.net/trackvice?sp=rl&sig=AbCdEf";
            if (names) c.Names = new CustomerNames();
            if (tenant != null) c.Tenant = tenant;
            return c;
        }

        static bool Has(List<SetupNeed> l, string id)
        {
            foreach (SetupNeed n in l) if (n.Id == id) return true;
            return false;
        }

        public static void Run()
        {
            SetupFactsCustomerStorage();
            SetupFactsOtherWays();
            OverviewEmptyTitle();
        }

        static void SetupFactsCustomerStorage()
        {
            // Made with Set up a customer, code kept, no viewer link on this PC.
            List<Customer> book = new List<Customer>();
            book.Add(Made("Contoso", false, true, null));
            SetupFacts f = SetupFacts.Of(book, delegate (string who) { return who == "Contoso"; });
            T.Check(f.HasCustomer, "v301 setup: a customer from Set up a customer counts");
            T.Eq(1, f.UnreadableCustomers.Count, "v301 setup: it has no viewer link");
            T.Eq("Contoso", f.UnreadableCustomers[0], "v301 setup: the name");
            T.Eq(0, f.ReadableCustomers.Count, "v301 setup: none readable");
            SideFacts sf = new SideFacts();
            sf.Customers = f.HasCustomer;
            sf.Unreadable = f.UnreadableCustomers.ToArray();
            List<SetupNeed> needs = OverviewModel.SetupNeeds(sf, DeviceSides.Both);
            T.Check(!Has(needs, OverviewModel.Customer), "v301 setup: no A first customer");
            T.Check(Has(needs, OverviewModel.ViewerLink), "v301 setup: a viewer link is needed");
            int n = 0;
            foreach (SetupNeed x in needs) if (x.Id == OverviewModel.ViewerLink) { n++; T.Check(x.Title.StartsWith("Contoso has no viewer link", StringComparison.Ordinal) && x.ActionText == "Edit customer", "v301 setup: the card names the customer: " + x.Title); }
            T.Eq(1, n, "v301 setup: one viewer-link need");

            // Only the code kept, without names (a vault or import copy): the same.
            book[0] = Made("Contoso", false, false, null);
            f = SetupFacts.Of(book, delegate (string x) { return true; });
            T.Check(f.HasCustomer && f.UnreadableCustomers.Count == 1, "v301 setup: a kept code is enough");

            // With the link: nothing is missing.
            book[0] = Made("Contoso", true, true, null);
            f = SetupFacts.Of(book, delegate (string x) { return true; });
            sf = new SideFacts();
            sf.Customers = f.HasCustomer;
            sf.Unreadable = f.UnreadableCustomers.ToArray();
            T.Eq(1, f.ReadableCustomers.Count, "v301 setup: readable with a link");
            needs = OverviewModel.SetupNeeds(sf, DeviceSides.Intune);
            T.Check(!Has(needs, OverviewModel.Customer) && !Has(needs, OverviewModel.ViewerLink), "v301 setup: a customer with a link needs nothing");

            // An empty book asks for a first customer.
            f = SetupFacts.Of(new List<Customer>(), delegate (string x) { return false; });
            T.Check(!f.HasCustomer, "v301 setup: nobody in an empty book");
            needs = OverviewModel.SetupNeeds(new SideFacts(), DeviceSides.Intune);
            T.Check(Has(needs, OverviewModel.Customer) && !Has(needs, OverviewModel.ViewerLink), "v301 setup: an empty book asks for A first customer");

            // Two customers without a link.
            sf = new SideFacts();
            sf.Customers = true;
            sf.Unreadable = new string[] { "Contoso", "Fabrikam" };
            needs = OverviewModel.SetupNeeds(sf, DeviceSides.Both);
            bool two = false;
            foreach (SetupNeed x in needs) if (x.Id == OverviewModel.ViewerLink && x.Title.StartsWith("2 customers", StringComparison.Ordinal) && x.Text.Contains("Fabrikam")) two = true;
            T.Check(two, "v301 setup: two customers are one need");
        }

        static void SetupFactsOtherWays()
        {
            List<Customer> book = new List<Customer>();
            book.Add(Made("Fabrikam", false, false, "fabrikam.onmicrosoft.com"));
            SetupFacts f = SetupFacts.Of(book, delegate (string x) { return false; });
            T.Check(f.HasCustomer, "v301 setup: a tenant counts as before");
            T.Eq(0, f.UnreadableCustomers.Count, "v301 setup: a tenant only is not a missing viewer link");
            f = SetupFacts.Of(null, null);
            T.Check(!f.HasCustomer, "v301 setup: no book");
            // A code lookup that throws is no code.
            book[0] = Made("Northwind", false, false, null);
            f = SetupFacts.Of(book, delegate (string x) { throw new InvalidOperationException("locked"); });
            T.Check(!f.HasCustomer, "v301 setup: a failing code lookup is no code");
        }

        static void OverviewEmptyTitle()
        {
            string title = OverviewModel.EmptyTitle(DeviceSides.Both, false, true, false, false, false, 1);
            T.Check(title != "Nothing set up yet", "v301 empty: a customer without a viewer link is not 'Nothing set up yet' (" + title + ")");
            T.Eq("No viewer link on this PC", title, "v301 empty: says what is missing");
            T.Eq("Nothing set up yet", OverviewModel.EmptyTitle(DeviceSides.Both, false, false, false, false, false, 0), "v301 empty: nothing set up");
            T.Eq("Not read yet", OverviewModel.EmptyTitle(DeviceSides.Both, false, true, false, true, false, 0), "v301 empty: sources, no read yet");
            T.Eq("Nothing deploys right now", OverviewModel.EmptyTitle(DeviceSides.Both, false, true, false, true, true, 0), "v301 empty: read");
            T.Eq("No SCCM site yet", OverviewModel.EmptyTitle(DeviceSides.Sccm, false, true, false, false, false, 0), "v301 empty: SCCM side without a site");
            T.Eq("No devices with the agent yet", OverviewModel.EmptyTitle(DeviceSides.Intune, false, false, false, false, false, 0), "v301 empty: Intune side with nothing");
        }
    }
}
