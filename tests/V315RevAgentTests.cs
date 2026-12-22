namespace TrackVice.Tests
{
    using System;

    // 3.1.5: Add the agent and the setup of another customer that is not finished.
    public static class V315RevAgentTests
    {
        static Customer C(string name)
        {
            Customer c = new Customer();
            c.Name = name;
            c.Tenant = "tailspintoys.onmicrosoft.com";
            return c;
        }

        static SetupWizardState Kept(string customer, bool saved)
        {
            SetupWizardState s = new SetupWizardState();
            s.Destination = SetupDestinations.Azure;
            s.Place = SetupWizard.PlaceCustomer;
            s.Customer = customer;
            s.StorageDone = true;
            s.CustomerDone = saved;
            s.Step = saved ? SetupWizard.Devices : SetupWizard.Customer;
            return s;
        }

        public static void Run()
        {
            Customer t = C("Tailspin Toys");
            T.Check(AddAgent.Replaces(t, null) == null && AddAgent.Replaces(t, new SetupWizardState()) == null, "rev agent: no setup kept, nothing to ask");
            T.Check(AddAgent.Replaces(t, Kept("tailspin toys", false)) == null, "rev agent: its own setup goes on, nothing to ask");

            string q = AddAgent.Replaces(t, Kept("Contoso", false));
            T.Check(q != null && q.Contains("The setup of Contoso is not finished") && q.Contains("not saved in your list yet") && q.Contains("Add the agent for Tailspin Toys"), "rev agent: another customer's setup that is not saved is named before it is replaced");
            q = AddAgent.Replaces(t, Kept("Contoso", true));
            T.Check(q != null && q.Contains("Contoso is saved and stays in your list") && !q.Contains("not saved"), "rev agent: one that is saved is said to stay");
            q = AddAgent.Replaces(t, Kept("", false));
            T.Check(q != null && q.StartsWith("A setup that was started is not finished", StringComparison.Ordinal), "rev agent: a setup without a name yet");

            SetupWizardState done = Kept("Contoso", true);
            done.DevicesDone = true;
            done.FirstDeviceSeen = true;
            T.Check(SetupWizard.Finished(done) && AddAgent.Replaces(t, done) == null, "rev agent: a finished setup is not asked about");
            SetupWizardState add = Kept("Contoso", true);
            add.AddOnly = true;
            T.Check(AddAgent.Replaces(t, add) == null, "rev agent: Add Intune of another customer is never kept, so nothing to ask");

            // What the window opens with is as before: a fresh setup for this customer, or its own going on.
            bool fresh;
            SetupWizardState own = Kept("Tailspin Toys", false);
            T.Check(ReferenceEquals(own, AddAgent.For(t, own, DateTime.UtcNow, out fresh)) && !fresh, "rev agent: its own setup is the one that opens");
            SetupWizardState s = AddAgent.For(t, Kept("Contoso", false), DateTime.UtcNow, out fresh);
            T.Check(fresh && s.Customer == "Tailspin Toys" && s.Tenant == "tailspintoys.onmicrosoft.com" && !s.StorageDone, "rev agent: after Yes, a new setup for this customer");
        }
    }
}
