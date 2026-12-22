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

        // Your own web server gets TrackVice and its updates to the devices from Hosted storage, so its window cannot go
        // on without it: it is offered only on a PC where Hosted storage is set up (3.1.5).
        public static bool ReceiverOffered(bool hostedSetUp)
        {
            return hostedSetUp;
        }

        // Whether the first page of Set up a customer shows its Advanced row. Its menu always holds the task sequence agent
        // and Publish agent update, which every PC also has in the Customers menu, on a customer's card and in the search.
        // The row shows when the menu holds more than those two: Hosted storage, Add customer, New customer with links
        // or Your own web server.
        public static bool AdvancedShown(bool hostedOffered, bool hostedSetUp, IList<Customer> customers)
        {
            return hostedOffered || AddCustomerUsed(hostedOffered && hostedSetUp, customers) || NewCustomerUsed(customers) || ReceiverOffered(hostedSetUp);
        }
    }
}
