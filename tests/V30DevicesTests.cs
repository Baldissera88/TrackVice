namespace TrackVice.Tests
{
    using System.Collections.Generic;

    public static class V30DevicesTests
    {
        static FoundDevice Dev(string customer, string name)
        {
            FoundDevice f = new FoundDevice();
            f.Customer = customer;
            f.Device = name;
            f.Id = name;
            f.Source = RecentSources.Agent;
            return f;
        }

        public static void Run()
        {
            PerCustomerTests();
        }

        static void PerCustomerTests()
        {
            List<FoundDevice> rows = new List<FoundDevice>();
            rows.Add(Dev("Contoso", "A1"));
            rows.Add(Dev("Contoso", "A2"));
            rows.Add(Dev("Fabrikam", "B1"));
            rows.Add(Dev("contoso", "A3"));
            rows.Add(Dev(null, "X1"));
            rows.Add(null);
            Dictionary<string, int> d = DeviceRows.PerCustomer(rows);
            T.Eq(3, d["Contoso"], "per customer: Contoso (any case)");
            T.Eq(1, d["Fabrikam"], "per customer: Fabrikam");
            T.Eq(1, d[""], "per customer: no customer under empty name");
            T.Eq(3, d.Count, "per customer: three keys");
            T.Eq(0, DeviceRows.PerCustomer(null).Count, "per customer: null list is empty");
            T.Eq(0, DeviceRows.PerCustomer(new List<FoundDevice>()).Count, "per customer: empty list is empty");
        }
    }
}
