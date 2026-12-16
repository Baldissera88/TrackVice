namespace TrackVice
{
    using System;
    using System.Collections.Generic;

    // What the Overview knows about the customers on this PC. Stub.
    public sealed class SetupFacts
    {
        public bool HasCustomer;
        public List<string> ReadableCustomers = new List<string>();
        // Customers without a viewer link on this PC.
        public List<string> UnreadableCustomers = new List<string>();

        public static SetupFacts Of(IEnumerable<Customer> customers, Func<string, bool> hasCode)
        {
            return null;
        }
    }
}
