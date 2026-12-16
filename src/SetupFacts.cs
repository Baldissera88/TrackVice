namespace TrackVice
{
    using System;
    using System.Collections.Generic;

    // What the Overview knows about the customers on this PC.
    public sealed class SetupFacts
    {
        // At least one customer is set up here, by any of the ways a customer comes about.
        public bool HasCustomer;
        // Customers with a viewer link on this PC: Overview can read their devices.
        public List<string> ReadableCustomers = new List<string>();
        // Customers made with Set up a customer (their code or their names are kept) that have no viewer link on this PC.
        public List<string> UnreadableCustomers = new List<string>();

        // A customer counts when it has a viewer link, a tenant, a kept customer code, or the names Set up a customer
        // chose. hasCode says whether the code of a customer is kept (the secret store); it may be null.
        public static SetupFacts Of(IEnumerable<Customer> customers, Func<string, bool> hasCode)
        {
            SetupFacts f = new SetupFacts();
            if (customers == null) return f;
            foreach (Customer c in customers)
            {
                if (c == null || string.IsNullOrEmpty(c.Name)) continue;
                bool link = !string.IsNullOrEmpty(c.AgentLocation);
                bool code = false;
                try { code = hasCode != null && hasCode(c.Name); }
                catch (Exception) { }
                bool made = code || c.Names != null;
                if (link) f.ReadableCustomers.Add(c.Name);
                else if (made) f.UnreadableCustomers.Add(c.Name);
                if (link || made || !string.IsNullOrEmpty(c.Tenant)) f.HasCustomer = true;
            }
            return f;
        }
    }
}
