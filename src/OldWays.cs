namespace TrackVice
{
    using System.Collections.Generic;

    // The two older ways to add a customer, Add customer (Hosted storage) and New customer with links, stay in the
    // Advanced menu of Set up a customer only on a PC that has used them: a PC that never did sees Set up a customer only.
    public static class OldWays
    {
        // Add customer: Hosted storage is set up on this PC and it has customers.
        public static bool AddCustomerUsed(bool hostedSetUp, IList<Customer> customers)
        {
            return hostedSetUp && customers != null && customers.Count > 0;
        }

        // New customer with links: a customer with an agent location that Set up a customer did not name (it has no names).
        public static bool NewCustomerUsed(IList<Customer> customers)
        {
            if (customers == null) return false;
            foreach (Customer c in customers) if (c != null && c.Names == null && !Customer.Blank(c.AgentLocation)) return true;
            return false;
        }
    }
}
