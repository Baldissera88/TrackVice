namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;

    // 3.1.5: the same tenant, share or SCCM server is probably the same customer. Made-up names only.
    public static class V315CustMatchTests
    {
        const string TidA = "11111111-1111-4111-8111-111111111111", TidB = "22222222-2222-4222-8222-222222222222";

        public static void Run()
        {
            Keys();
            Tenants();
            Find();
            Pairs();
            Separate();
            Placeholder();
            Join();
            Names();
            Doors();
        }

        static Customer C(string name, string tenant, string location, string server)
        {
            Customer c = new Customer();
            c.Name = name; c.Tenant = tenant ?? ""; c.AgentLocation = location ?? ""; c.SccmServer = server ?? "";
            return c;
        }

        static CustomerLook Look(MemorySettingStore set, CustomerWays ways, Func<string, string> idOf)
        {
            return CustomerLook.From(set ?? new MemorySettingStore(), ways, idOf);
        }

        static void Keys()
        {
            T.Eq(@"\\fs01\trackvice$\northwind", CustomerMatch.ShareKey(@"\\FS01\TrackVice$\Northwind\"), "share: capitals and the slash at the end do not count");
            T.Eq(CustomerMatch.ShareKey(@"\\fs01\TrackVice$\Northwind"), CustomerMatch.ShareKey("\"\\\\FS01\\trackvice$\\northwind\\\\\""), "share: quotes and two slashes at the end");
            T.Eq("", CustomerMatch.ShareKey("https://stnorthwind.blob.core.windows.net/trackvice?sig=x"), "share: a link is no share");
            T.Eq("", CustomerMatch.ShareKey(""), "share: nothing");
            T.Eq("cm01.northwind.example", CustomerMatch.ServerKey(" CM01.Northwind.example. "), "server: capitals, spaces and the last dot do not count");
        }

        static void Tenants()
        {
            T.Check(CustomerMatch.SameTenant(C("A", TidA, null, null), C("B", "{" + TidA.ToUpperInvariant() + "}", null, null), null), "tenant: the same ID, written differently");
            T.Check(!CustomerMatch.SameTenant(C("A", TidA, null, null), C("B", TidB, null, null), null), "tenant: two IDs");
            T.Check(CustomerMatch.SameTenant(C("A", "Northwind.onmicrosoft.com", null, null), C("B", "northwind.onmicrosoft.com", null, null), null), "tenant: the same domain");
            T.Check(!CustomerMatch.SameTenant(C("A", "", null, null), C("B", "", null, null), null), "tenant: two customers without a tenant are not the same");
            T.Check(!CustomerMatch.SameTenant(C("A", "organizations", null, null), C("B", "organizations", null, null), null), "tenant: 'organizations' names no tenant");
            // A domain and an ID: only what is known decides.
            T.Check(!CustomerMatch.SameTenant(C("A", "northwind.example", null, null), C("B", TidA, null, null), Look(null, null, null)), "tenant: a domain that is not looked up matches no ID");
            CustomerLook known = Look(null, null, delegate (string d) { return d == "northwind.example" ? TidA : null; });
            T.Check(CustomerMatch.SameTenant(C("A", "northwind.example", null, null), C("B", TidA, null, null), known), "tenant: a domain and its ID");
            T.Check(!CustomerMatch.SameTenant(C("A", "northwind.example", null, null), C("B", TidB, null, null), known), "tenant: a domain and another ID");
            CustomerLook throws = Look(null, null, delegate (string d) { throw new InvalidOperationException("offline"); });
            T.Check(!CustomerMatch.SameTenant(C("A", "northwind.example", null, null), C("B", TidA, null, null), throws), "tenant: a lookup that fails matches nothing");
            // The sign-in kept for a customer says which tenant its domain is.
            MemorySettingStore set = new MemorySettingStore();
            set.Set("GraphTid|Northwind", TidA);
            set.Set("GraphTenantOf|Northwind", "northwind.example");
            T.Eq(TidA, CustomerTenants.IdOf(C("Northwind", "Northwind.example", null, null), set, null), "tenant: the kept sign-in was made for this domain");
            T.Check(CustomerMatch.SameTenant(C("Northwind", "northwind.example", null, null), C("B", TidA, null, null), Look(set, null, null)), "tenant: found by the kept sign-in, without the network");
            set.Set("GraphTenantOf|Northwind", "other.example");
            T.Check(CustomerTenants.IdOf(C("Northwind", "northwind.example", null, null), set, null) == null, "tenant: a sign-in kept for another tenant says nothing");
            // A customer without a tenant is in the tenant its kept sign-in went to.
            set.Set("GraphTid|Default", TidB);
            T.Eq(TidB, CustomerTenants.IdOf(C("Default", "", null, null), set, null), "tenant: no tenant, a kept sign-in");
            T.Check(CustomerTenants.IdOf(C("Nobody", "", null, null), set, null) == null, "tenant: no tenant, no sign-in");
            set.Set("GraphTid|Odd", "not-an-id");
            T.Check(CustomerTenants.IdOf(C("Odd", "", null, null), set, null) == null, "tenant: a kept value that is no ID is not used");
        }

        static void Find()
        {
            List<Customer> all = new List<Customer>();
            all.Add(C("Northwind", TidA, "https://stnorthwind.blob.core.windows.net/trackvice?sig=a", ""));
            all.Add(C("Contoso", TidB, @"\\FS01\TrackVice$\Contoso", "CM01.contoso.example"));
            all.Add(C("Fabrikam", "", "", ""));
            SameCustomer s = CustomerMatch.Find(all, C("", TidA, "", ""), null, null);
            T.Check(s != null && s.Existing.Name == "Northwind" && s.Tenant && !s.Share && !s.Sccm, "find: by the tenant");
            T.Eq("This is Northwind's tenant.", s.Title, "find: the sentence");
            T.Eq("Use Northwind", s.UseText, "find: the default button");
            T.Eq("Make a separate one", SameCustomer.SeparateText, "find: the other button");
            s = CustomerMatch.Find(all, C("", "", @"\\fs01\trackvice$\contoso\", ""), null, null);
            T.Check(s != null && s.Existing.Name == "Contoso" && s.Share && !s.Tenant, "find: by the share, whatever the capitals");
            T.Eq("This is Contoso's share.", s.Title, "find: the sentence for a share");
            s = CustomerMatch.Find(all, C("", "", "", "cm01.CONTOSO.example"), null, null);
            T.Check(s != null && s.Existing.Name == "Contoso" && s.Sccm, "find: by the SMS Provider");
            T.Eq("This is Contoso's SCCM server.", s.Title, "find: the sentence for a server");
            s = CustomerMatch.Find(all, C("", TidB, @"\\FS01\TrackVice$\Contoso", "CM01.contoso.example"), null, null);
            T.Eq("This is Contoso's tenant, share and SCCM server.", s.Title, "find: all three");
            T.Check(CustomerMatch.Find(all, C("", "33333333-3333-4333-8333-333333333333", @"\\FS02\Other", "CM09"), null, null) == null, "find: nothing in common");
            T.Check(CustomerMatch.Find(all, C("", "", "", ""), null, null) == null, "find: a customer with nothing matches nothing, not even one with nothing");
            T.Check(CustomerMatch.Find(all, C("Northwind", TidA, "", ""), "northwind", null) == null, "find: a customer is not its own twin");
            // The one with the most in common, then the first by name.
            all.Add(C("Contoso Test", TidB, "", ""));
            s = CustomerMatch.Find(all, C("", TidB, @"\\FS01\TrackVice$\Contoso", ""), null, null);
            T.Eq("Contoso", s.Existing.Name, "find: the one with the most in common");
            all.Add(C("Alpine", TidB, "", ""));
            s = CustomerMatch.Find(all, C("", TidB, "", ""), null, null);
            T.Eq("Alpine", s.Existing.Name, "find: then the first by name");
            // The server a task sequence was added on counts as the customer's server.
            CustomerWays ways = new CustomerWays();
            ways.RecordTs("Fabrikam", "Deploy Windows 11", "P0100231", "FAB-CM01", "P0100412", false);
            s = CustomerMatch.Find(all, C("", "", "", "fab-cm01"), null, Look(null, ways, null));
            T.Check(s != null && s.Existing.Name == "Fabrikam" && s.Sccm, "find: by the server of its task sequence");
            T.Check(CustomerMatch.Find(null, C("", TidA, "", ""), null, null) == null && CustomerMatch.Find(all, null, null, null) == null, "find: nothing to look in, nothing to look for");
        }

        static void Pairs()
        {
            List<Customer> all = new List<Customer>();
            all.Add(C("Northwind TS", TidA, @"\\FS01\TrackVice$\Northwind", ""));
            all.Add(C("Northwind", TidA, @"\\fs01\trackvice$\northwind\", ""));
            all.Add(C("Default", "", "", "localhost"));
            all.Add(C("Contoso", TidB, "", ""));
            CustomerWays ways = new CustomerWays();
            ways.RecordTs("Northwind", "Deploy Windows 11", "P0100231", "LOCALHOST", "P0100412", false);
            List<CustomerPair> p = CustomerMatch.Duplicates(all, Look(null, ways, null), null);
            T.Eq(2, p.Count, "pairs: two pairs among four customers");
            T.Eq("Default and Northwind use the same SCCM server.", p[0].Line, "pairs: by the server of a task sequence");
            T.Eq("Northwind and Northwind TS use the same tenant and share.", p[1].Line, "pairs: the line, by name");
            T.Eq(2, CustomerMatch.For(p, "northwind").Count, "pairs: the ones a customer is part of");
            T.Eq(0, CustomerMatch.For(p, "Contoso").Count, "pairs: a customer alone in its tenant has none");
            T.Eq(0, CustomerMatch.Duplicates(new List<Customer>(), null, null).Count + CustomerMatch.Duplicates(null, null, null).Count, "pairs: no customers");
            SeparateCustomers sep = new SeparateCustomers();
            sep.Add("NORTHWIND ts", "Northwind");
            p = CustomerMatch.Duplicates(all, Look(null, ways, null), sep);
            T.Check(p.Count == 1 && p[0].A.Name == "Default", "pairs: two that the person said are two customers are not shown again");
        }

        static void Separate()
        {
            SeparateCustomers s = new SeparateCustomers();
            s.Add("Northwind Test", "Northwind");
            s.Add("Northwind", "northwind TEST");
            s.Add("Contoso", "Fabrikam");
            s.Add("", "Fabrikam");
            SeparateCustomers again = SeparateCustomers.Parse(s.Text());
            T.Check(again.Has("northwind", "Northwind Test") && again.Has("Fabrikam", "Contoso") && !again.Has("Northwind", "Contoso"), "separate: kept and read back, in any order and case");
            T.Eq(s.Text(), again.Text(), "separate: the same text again");
            again.Forget("NORTHWIND");
            T.Check(!again.Has("Northwind", "Northwind Test") && again.Has("Contoso", "Fabrikam"), "separate: a customer that is gone takes its pairs with it");
            T.Check(!SeparateCustomers.Parse("no pair\rtoo\nmany\nparts\r\n\r").Has("too", "many"), "separate: a text that is no list is an empty list");
            T.Eq("", SeparateCustomers.Parse(null).Text(), "separate: nothing kept");
        }

        static void Placeholder()
        {
            List<Customer> all = new List<Customer>();
            all.Add(C("Default", "", "", "localhost"));
            all.Add(C("Contoso", TidB, "", ""));
            SameCustomer s = CustomerMatch.Placeholder(all, null);
            T.Check(s != null && s.Placeholder && s.Existing.Name == "Default", "default: the customer Connect SCCM made is offered");
            T.Eq("Default holds only an SCCM server so far.", s.Title, "default: the sentence");
            T.Check(s.Detail.Contains("localhost") && s.Detail.Contains("Make a separate one"), "default: it says which server, and that it may be another customer's");
            all[0].Tenant = TidA;
            T.Check(CustomerMatch.Placeholder(all, null) == null, "default: one with a tenant is a customer of its own");
            all[0].Tenant = "";
            all[0].AgentLocation = @"\\FS01\x";
            T.Check(CustomerMatch.Placeholder(all, null) == null, "default: one with storage is a customer of its own");
            all[0].AgentLocation = "";
            MemorySettingStore set = new MemorySettingStore();
            set.Set("GraphTid|Default", TidA);
            T.Check(CustomerMatch.Placeholder(all, Look(set, null, null)) == null, "default: one with a kept sign-in is found by its tenant instead");
            all[0].SccmServer = "";
            T.Check(CustomerMatch.Placeholder(all, null) == null, "default: an empty Default is not offered");
            all[0].Name = "Site";
            all[0].SccmServer = "localhost";
            T.Check(CustomerMatch.Placeholder(all, null) == null, "default: only the name TrackVice gave");
        }

        // Use Northwind: what was entered is added to it, and nothing it has is written over.
        static void Join()
        {
            Customer have = C("Northwind", TidA, "", "");
            have.Notes = "Copenhagen";
            Customer add = C("New", TidA, @"\\FS01\TrackVice$\Northwind", "CM01");
            add.SccmSite = "nw1";
            add.Notes = "Autopilot pilot";
            JoinPlan p = CustomerMerge.Join(have, add, null, false);
            T.Check(!p.Collides, "join: one has what the other lacks");
            T.Check(p.Result.Name == "Northwind" && p.Result.Tenant == TidA && p.Result.AgentLocation == @"\\FS01\TrackVice$\Northwind" && p.Result.SccmServer == "CM01" && p.Result.SccmSite == "NW1", "join: the empty fields are filled");
            T.Eq("Copenhagen\nAutopilot pilot", p.Result.Notes, "join: both notes are kept");
            T.Check(have.AgentLocation == "" && have.Notes == "Copenhagen", "join: the plan changes nothing by itself");
            T.Eq(3, p.Fills.Count, "join: what is filled is told: the share, the server, the notes");
            T.Check(p.FillsText.StartsWith("where its devices send their progress: ", StringComparison.Ordinal) && p.FillsText.Contains("; the SCCM server CM01 (site NW1); its notes, after the notes of Northwind"), "join: and reads as part of a sentence: " + p.FillsText);

            // A field that differs is never written over.
            have = C("Northwind", TidA, @"\\FS01\TrackVice$\Northwind", "CM01");
            add = C("New", TidB, @"\\FS02\Other", "CM02");
            p = CustomerMerge.Join(have, add, null, false);
            T.Check(p.Collides && p.Differs.Count == 3, "join: another tenant, share and server collide");
            T.Check(p.Result.Tenant == TidA && p.Result.AgentLocation == @"\\FS01\TrackVice$\Northwind" && p.Result.SccmServer == "CM01", "join: and nothing of the one that is there changes");
            T.Check(p.Differs[1].Contains("FS01") && p.Differs[1].Contains("FS02"), "join: it says what differs");

            // The same thing written differently is no difference.
            add = C("New", "{" + TidA.ToUpperInvariant() + "}", @"\\fs01\trackvice$\northwind\", "cm01.");
            T.Check(!CustomerMerge.Join(have, add, null, false).Collides, "join: the same tenant, share and server, written differently");
            have = C("Northwind", "northwind.example", "", "");
            add = C("New", TidA, "", "");
            T.Check(CustomerMerge.Join(have, add, null, false).Collides, "join: a domain and an ID that are not known to be the same collide");
            T.Check(!CustomerMerge.Join(have, add, Look(null, null, delegate (string d) { return TidA; }), false).Collides, "join: and do not when they are");
            T.Eq("northwind.example", CustomerMerge.Join(have, add, Look(null, null, delegate (string d) { return TidA; }), false).Result.Tenant, "join: the tenant stays as it is written");

            // Two links to one container can give other rights: only the very same link is the same.
            have = C("Northwind", "", "https://st.blob.core.windows.net/trackvice?sig=one", "");
            T.Check(CustomerMerge.Join(have, C("New", "", "https://st.blob.core.windows.net/trackvice?sig=two", ""), null, false).Collides, "join: two links to one place collide");
            T.Check(!CustomerMerge.Join(have, C("New", "", "https://st.blob.core.windows.net/trackvice?sig=one", ""), null, false).Collides, "join: the same link does not");
            JoinPlan link = CustomerMerge.Join(have, C("New", "", "https://other.blob.core.windows.net/trackvice?sig=two", ""), null, false);
            T.Check(link.Collides && !link.Differs[0].Contains("sig="), "join: what differs is told without a token");

            // A link Windows cannot read now is never taken to be empty.
            have = C("Northwind", "", "", "");
            have.UnreadLink = "encrypted";
            T.Check(CustomerMerge.Join(have, C("New", "", @"\\FS01\x", ""), null, false).Collides, "join: an unreadable link is not written over");
            T.Check(!CustomerMerge.Join(have, C("New", TidA, "", ""), null, false).Collides, "join: but a tenant can still be added");

            // Site codes, app registrations, names.
            have = C("Northwind", "", "", "CM01");
            have.SccmSite = "NW1";
            add = C("New", "", "", "cm01");
            add.SccmSite = "NW2";
            T.Check(CustomerMerge.Join(have, add, null, false).Collides, "join: one server, two site codes");
            have.GraphClientId = "6f1d3c2a-8b4e-4f7a-9c0d-2e5b7a1f3c94";
            add.SccmSite = "";
            add.GraphClientId = "{6F1D3C2A-8B4E-4F7A-9C0D-2E5B7A1F3C94}";
            T.Check(!CustomerMerge.Join(have, add, null, false).Collides, "join: the same app registration");
            add.GraphClientId = "7a1d3c2a-8b4e-4f7a-9c0d-2e5b7a1f3c94";
            T.Check(CustomerMerge.Join(have, add, null, false).Collides, "join: two app registrations");
            // Adding never touches the switches of the one that is there.
            have = C("Northwind", TidA, "", "");
            have.AllowDownloads = true;
            have.DownloadsWithoutAsking = true;
            p = CustomerMerge.Join(have, C("New", TidA, "", "CM01"), null, false);
            T.Check(p.Result.AllowDownloads && p.Result.DownloadsWithoutAsking && p.Notes.Count == 0, "join: downloads stay as they are when a customer is only added");
        }

        static void Names()
        {
            T.Eq("Northwind Traders", CustomerNameIdea.DisplayName("Northwind Traders (northwind.onmicrosoft.com)"), "name: the tenant's name without its domain");
            T.Eq("Northwind Traders", CustomerNameIdea.DisplayName(" Northwind Traders "), "name: a tenant without a domain shown");
            T.Eq("Northwind (Nordic) A/S", CustomerNameIdea.DisplayName("Northwind (Nordic) A/S (northwind.example)"), "name: brackets in the name stay");
            T.Eq("", CustomerNameIdea.DisplayName(null), "name: nothing read");
            T.Eq("", CustomerNameIdea.DisplayName(new string('x', 200) + " (x.example)").Length > CustomerRules.MaxName ? "long" : "", "name: never longer than a name may be");
            T.Eq("Northwind\u202eTraders".Replace("\u202e", ""), CustomerNameIdea.DisplayName("Northwind\u202eTraders (x.example)"), "name: no characters that turn the text around");
            T.Eq("Kept", CustomerNameIdea.For(" Kept ", "Northwind Traders (northwind.example)", "northwind", "anna@northwind.example"), "name: the name of this setup first");
            T.Eq("Northwind Traders", CustomerNameIdea.For("", "Northwind Traders (northwind.example)", "northwind", "anna@northwind.example"), "name: then the tenant's display name");
            T.Eq("Northwind", CustomerNameIdea.For("", null, "northwind", "guest@contoso.example"), "name: then the tenant's domain, right for a guest too");
            T.Eq("Contoso", CustomerNameIdea.For("", null, "", "anna@contoso.example"), "name: then the account's domain");
            T.Eq("", CustomerNameIdea.For("", null, "", ""), "name: nothing known, nothing filled in");
        }

        // No dead doors: Your own web server needs Hosted storage on this PC.
        static void Doors()
        {
            T.Check(!OldWays.ReceiverOffered(false) && OldWays.ReceiverOffered(true), "doors: own web server only where Hosted storage is set up");
            List<Customer> none = new List<Customer>(), made = new List<Customer>(), links = new List<Customer>();
            Customer wizard = C("Northwind", TidA, "https://st.blob.core.windows.net/trackvice?sig=a", "");
            wizard.Names = new CustomerNames();
            wizard.Names.StorageAccount = "stnorthwindtv01";
            made.Add(wizard);
            links.Add(C("Old", TidB, "https://old.blob.core.windows.net/c?sig=a", ""));
            T.Check(!OldWays.AdvancedShown(false, false, none) && !OldWays.AdvancedShown(false, false, made), "doors: a PC without Hosted storage and older ways has no Advanced row");
            T.Check(OldWays.AdvancedShown(false, true, made) && OldWays.AdvancedShown(true, false, none), "doors: a PC with Hosted storage keeps it");
            T.Check(OldWays.AdvancedShown(false, false, links), "doors: a PC with a customer of New customer with links keeps it");
        }
    }
}
