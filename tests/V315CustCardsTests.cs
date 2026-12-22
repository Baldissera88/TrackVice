namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;

    // 3.1.5: a customer that is only read from Intune is not a problem, and its main button adds the agent.
    public static class V315CustCardsTests
    {
        static readonly DateTime Now = new DateTime(2026, 12, 22, 10, 0, 0, DateTimeKind.Utc);
        const string Tid = "11111111-1111-4111-8111-111111111111";

        public static void Run()
        {
            Card();
            Check();
            State();
        }

        static CustomerCard One(Customer c, int? devices)
        {
            List<Customer> l = new List<Customer>();
            l.Add(c);
            Dictionary<string, int> counts = null;
            if (devices.HasValue) { counts = new Dictionary<string, int>(); counts[c.Name] = devices.Value; }
            return CustomerCards.Build(l, new OverviewSnapshot(), counts, TimeRange.Week, "3.1.5", null, null, Now)[0];
        }

        static void Card()
        {
            Customer c = new Customer();
            c.Name = "Tailspin Toys";
            c.Tenant = Tid;
            CustomerCard k = One(c, 0);
            T.Eq("All good", k.State, "intune only: nothing to fix");
            T.Eq(0, k.ToFix, "intune only: counted as nothing to fix");
            T.Eq("Read from Intune. Nothing is installed.", k.Note, "intune only: the card says what it is");
            T.Check(!k.NoteIsProblem && k.IntuneOnly, "intune only: the note is no problem");
            T.Check(k.Action == CardAction.AddAgent && k.ActionText == "Add the agent", "intune only: the main button adds the agent");
            T.Eq("Read from Intune", k.Store, "intune only: the line under the name");
            T.Check(!k.HasStorage && !k.IsShare && k.Live == CustomerCards.Nothing && k.Keep == CustomerCards.Nothing, "intune only: no storage, so no live view and no days kept to state");
            // The note does not depend on whether devices were counted.
            T.Eq("Read from Intune. Nothing is installed.", One(c, null).Note, "intune only: the same before devices are counted");
            // A customer added by hand with a name only reads from Intune too, with the account that signs in.
            Customer bare = new Customer();
            bare.Name = "Bare";
            k = One(bare, 0);
            T.Check(k.State == "All good" && k.Action == CardAction.AddAgent && k.IntuneOnly, "name only: the same card");
            // Sorting: it is not among the ones to fix.
            List<Customer> two = new List<Customer>();
            two.Add(c);
            Customer broken = new Customer();
            broken.Name = "Zeta";
            broken.UnreadLink = "encrypted";
            two.Add(broken);
            List<CustomerCard> cards = CustomerCards.Build(two, null, null, TimeRange.Week, null, null, null, Now);
            T.Check(cards[0].Name == "Zeta" && cards[0].ToFix == 1 && cards[1].Name == "Tailspin Toys", "intune only: sorted after the ones to fix");
            // A link Windows cannot read now is still the thing to fix, with Edit.
            T.Check(cards[0].Action == CardAction.Edit && cards[0].Note.Contains("could not decrypt") && !cards[0].IntuneOnly && cards[0].Store == "No storage set", "unreadable link: still to fix, and not called Intune only");
            // Only an SCCM server: no agent either, so the main button offers it; the line says SCCM.
            Customer sccm = new Customer();
            sccm.Name = "Woodgrove";
            sccm.SccmServer = "SCCM.woodgrove.example";
            k = One(sccm, 0);
            T.Check(k.Action == CardAction.AddAgent && !k.IntuneOnly && k.State == "All good" && k.Store.StartsWith("SCCM", StringComparison.Ordinal), "SCCM only: Add the agent, and it is not called Intune only");
            T.Check(k.Note.StartsWith("No devices seen", StringComparison.Ordinal), "SCCM only: its note is as before");
            // Customers with storage are as before.
            Customer azure = new Customer();
            azure.Name = "Contoso";
            azure.AgentLocation = "https://stcontosotv01.blob.core.windows.net/trackvice?sig=a";
            k = One(azure, 3);
            T.Check(k.Action == CardAction.SetUpLive && !k.IntuneOnly && k.Store == "Customer storage · stcontosotv01", "storage: as before");
            Customer share = new Customer();
            share.Name = "Adatum";
            share.AgentLocation = @"\\FS01\TrackVice$\Adatum";
            k = One(share, 3);
            T.Check(k.Action == CardAction.OpenShare && k.Note.StartsWith("File share", StringComparison.Ordinal), "share: as before");
            T.Check(CustomerCards.IntuneOnly(c) && !CustomerCards.IntuneOnly(azure) && !CustomerCards.IntuneOnly(sccm) && !CustomerCards.IntuneOnly(broken) && !CustomerCards.IntuneOnly(null), "intune only: no storage, no unreadable link, no SCCM server");
        }

        static void Check()
        {
            Customer c = new Customer();
            c.Name = "Tailspin Toys";
            c.Tenant = Tid;
            CheckLine l = SetupCheck.StorageLine(c, null, null);
            T.Eq(CheckLevel.Good, l.Level, "check: reading from Intune only is good");
            T.Eq("Read from Intune. Nothing is installed.", l.Title, "check: the same words as the card");
            T.Check(l.Action == "Add the agent" && l.ActionId == SetupCheck.DoAddAgent, "check: its button adds the agent");
            List<CheckLine> lines = new List<CheckLine>();
            lines.Add(l);
            T.Eq(CheckLevel.Good, SetupCheck.Overall(lines), "check: so the customer is all good");
            T.Eq("Tailspin Toys is set up well.", SetupCheck.Headline(lines, c.Name), "check: and the headline says so");
            Customer broken = new Customer();
            broken.Name = "Zeta";
            broken.UnreadLink = "encrypted";
            l = SetupCheck.StorageLine(broken, null, null);
            T.Check(l.Level == CheckLevel.Bad && l.Title.Contains("cannot be read") && l.ActionId == "", "check: a link Windows cannot read is not called Intune only");
        }

        static SetupWizard.Facts Facts(bool customer, bool intune)
        {
            SetupWizard.Facts f = new SetupWizard.Facts();
            f.CustomerSaved = customer;
            f.IntuneSignedIn = intune;
            return f;
        }

        // Add the agent opens Set up a customer for that customer, at the step it needs.
        static void State()
        {
            Customer c = new Customer();
            c.Name = "Tailspin Toys";
            c.Tenant = "tailspintoys.onmicrosoft.com";
            T.Check(AddAgent.Offered(c), "add the agent: offered without storage");
            bool fresh;
            SetupWizardState s = AddAgent.For(c, null, Now, out fresh);
            T.Check(fresh && s.Destination == SetupDestinations.Azure && s.Place == SetupWizard.PlaceCustomer, "add the agent: customer storage is chosen");
            T.Check(s.Customer == "Tailspin Toys" && s.Tenant == "tailspintoys.onmicrosoft.com" && !s.AddOnly && !s.CustomerDone && !s.StorageDone, "add the agent: for that customer, with its tenant, nothing done yet");
            T.Check(s.HasStarted && !SetupWizard.Finished(s), "add the agent: a setup that has started");
            T.Eq(SetupWizard.SignIn, SetupWizard.Resume(SetupWizardState.Parse(s.Text()), Facts(true, false)), "add the agent: opens at Sign in without a sign-in");
            T.Eq(SetupWizard.Storage, SetupWizard.Resume(SetupWizardState.Parse(s.Text()), Facts(true, true)), "add the agent: and at Storage with one");
            T.Eq("Tailspin Toys", SetupWizardState.Parse(s.Text()).Customer, "add the agent: the name is kept with the setup");
            // A setup of this customer that was started goes on; one of another customer is replaced.
            SetupWizardState kept = SetupWizardState.Parse(s.Text());
            kept.StorageAccount = "sttailspintv01";
            kept.Customer = "tailspin toys";
            SetupWizardState again = AddAgent.For(c, kept, Now, out fresh);
            T.Check(!fresh && ReferenceEquals(again, kept) && again.StorageAccount == "sttailspintv01", "add the agent: a setup of this customer goes on where it stopped");
            kept.Customer = "Contoso";
            again = AddAgent.For(c, kept, Now, out fresh);
            T.Check(fresh && again.Customer == "Tailspin Toys" && again.StorageAccount == "", "add the agent: a setup of another customer is not used");
            kept.Customer = "Tailspin Toys";
            kept.AddOnly = true;
            T.Check(AddAgent.For(c, kept, Now, out fresh) != kept && fresh, "add the agent: a run that only added a way is not used");
            kept.AddOnly = false;
            kept.Destination = SetupDestinations.Intune;
            T.Check(AddAgent.For(c, kept, Now, out fresh) != kept && fresh, "add the agent: a setup without an agent is not the one to go on with");
            // Not for a customer that has storage.
            Customer has = new Customer();
            has.Name = "Contoso";
            has.AgentLocation = @"\\FS01\x";
            bool threw = false;
            try { AddAgent.For(has, null, Now, out fresh); }
            catch (SetupException) { threw = true; }
            T.Check(threw && !AddAgent.Offered(has) && !AddAgent.Offered(null), "add the agent: not for a customer with storage");
            Customer unread = new Customer();
            unread.Name = "Zeta";
            unread.UnreadLink = "encrypted";
            T.Check(!AddAgent.Offered(unread), "add the agent: not over a link Windows cannot read now");
        }
    }
}
