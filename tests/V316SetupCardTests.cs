namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;

    // 3.1.6: the Customers page of the new layout says when a customer is not finished and offers the ways that are
    // missing, and Manage customers never cuts a button off.
    public static class V316SetupCardTests
    {
        static readonly DateTime Now = new DateTime(2026, 12, 29, 10, 0, 0, DateTimeKind.Utc);

        static Customer C(string name, string location)
        {
            Customer c = new Customer();
            c.Name = name;
            c.AgentLocation = location;
            return c;
        }

        static CustomerCard One(Customer c, int? devices, CustomerWays ways, bool canAdd, OverviewSnapshot snap)
        {
            Dictionary<string, int> n = null;
            if (devices.HasValue) { n = new Dictionary<string, int>(); n[c.Name] = devices.Value; }
            List<Customer> l = new List<Customer>(new Customer[] { c });
            List<CustomerCard> k = CustomerCards.Build(l, snap ?? new OverviewSnapshot(), n, TimeRange.Week, "3.1.6", null, null, Now);
            CustomerCards.TakeWays(k, l, snap, delegate (Customer x) { return ways.Find(x.Name); }, delegate { return canAdd; });
            return k[0];
        }

        public static void Run()
        {
            Customer azure = C("Tailspin Toys", "https://sttailspintv01.blob.core.windows.net/trackvice?sig=x"), share = C("Adatum", @"\\FS01\TrackVice$\Adatum");
            CustomerWays none = new CustomerWays();
            CustomerCard k = One(azure, 0, none, true, null);
            T.Check(k.State == "Not finished" && k.Unfinished && k.Note.StartsWith("Not set up yet", StringComparison.Ordinal), "cards: storage and nothing assigned is not all good: " + k.State);
            T.Check(k.Action == CardAction.AddIntune && k.ActionText == "Add Intune", "cards: and Add Intune is its button");
            k = One(share, 0, none, true, null);
            T.Check(k.Unfinished && k.Action == CardAction.AddTs && k.ActionText == "Add a task sequence", "cards: a share starts with a task sequence");
            k = One(azure, 0, none, false, null);
            T.Check(k.Unfinished && k.Action != CardAction.AddIntune && k.Note.Contains("customer code is not on this PC"), "cards: no button that would only say no");
            k = One(azure, null, none, true, null);
            T.Check(k.State == "Not checked" && !k.Unfinished, "cards: before the devices are read nothing is claimed: " + k.State);

            CustomerWays ways = new CustomerWays();
            ways.RecordIntune("Tailspin Toys", AddCustomerRun.GroupName, false, "", "");
            k = One(azure, 0, ways, true, null);
            T.Check(k.State == "All good" && !k.Unfinished, "cards: a recorded way is set up, also before the first device");
            ways = new CustomerWays();
            ways.RecordTs("Tailspin Toys", "", "", "", "", true);
            T.Check(!One(azure, 0, ways, true, null).Unfinished, "cards: a task sequence too");
            T.Check(One(azure, 4, none, true, null).State == "All good", "cards: devices that send prove it is set up, by another PC or by hand");
            OverviewSnapshot snap = new OverviewSnapshot();
            OverviewDevice o = new OverviewDevice();
            o.Customer = "tailspin toys";
            o.D = new RemoteDeployment();
            o.D.LastUtc = Now.AddDays(-5);
            snap.Devices.Add(o);
            T.Check(!One(azure, 0, none, true, snap).Unfinished, "cards: also a device outside the range chosen at the top");
            Customer read = C("Woodgrove", "");
            read.Tenant = "woodgrove.onmicrosoft.com";
            k = One(read, 0, none, true, null);
            T.Check(k.State == "All good" && k.Action == CardAction.AddAgent, "cards: a customer that is read from Intune stays as it was");

            // To fix, not finished, then the names.
            List<Customer> all = new List<Customer>(new Customer[] { C("Alpha", "https://a.blob.core.windows.net/t?sig=x"), C("Zulu", "https://z.blob.core.windows.net/t?sig=x") });
            Dictionary<string, int> n2 = new Dictionary<string, int>();
            n2["Alpha"] = 3;
            n2["Zulu"] = 0;
            List<CustomerCard> cards = CustomerCards.Build(all, new OverviewSnapshot(), n2, TimeRange.Week, null, null, null, Now);
            CustomerCards.TakeWays(cards, all, null, delegate { return null; }, delegate { return true; });
            T.Check(cards[0].Name == "Zulu", "cards: what is not finished comes before what is good");

            string v3 = File.ReadAllText("src/Ui.V3Customers.cs");
            T.Check(v3.Contains("CustomerCards.TakeWays(cards, customers, snap, WayOf(), CanAddWay());"), "page: the cards take the recorded ways");
            T.Check(v3.Contains("CustomerCards.AddIntuneText + \"\\u2026\"") && v3.Contains("CustomerCards.AddTsText + \"\\u2026\""), "page: More has the ways that are missing");
            T.Check(v3.Contains("h.AddWay = delegate (Customer c, string way) { OpenSetupWizard(c, way); };"), "page: both open the guide at that part");

            // Manage customers: at most Use, Check my setup, Edit and More beside the ways; the rest is in the menu.
            string m = File.ReadAllText("src/Ui.Customers.cs");
            int at = m.IndexOf("void MoreMenu(", StringComparison.Ordinal);
            string menu = m.Substring(at, m.IndexOf("CustomerWays ways = new CustomerWays();", at, StringComparison.Ordinal) - at);
            foreach (string s in new string[] { "Customer code", "Intune status", "Keep data", "CleanUpTexts.CleanUp", "CleanUpTexts.Hide", "CleanUpTexts.Hidden", "Remove" })
                T.Check(menu.Contains(s), "manage: More has " + s);
            T.Check(!m.Contains("buttons.Add(SmallButton(\"Remove") && !m.Contains("buttons.Add(SmallButton(\"Intune status"), "manage: and they are not on the row too");
            T.Check(m.Contains("r.WrapAccessory = true;") && File.ReadAllText("src/Ui.Pages.cs").Contains("strip.WrapTo("), "manage: buttons go on a next line instead of being cut off");
        }
    }
}
