namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text;

    // The second security look at the viewer: each test names the hole it closes.
    public static class SecondPassTests
    {
        public static void Run()
        {
            VaultSecretReadTwice();
        }

        // A secret of the vault may change only the customer it is named for. Its check read the JSON with another reader
        // than the import: "Customers" for the import, "customers" (or the member written twice) for the check.
        static void VaultSecretReadTwice()
        {
            string[] tricks = {
                "{\"Kind\":\"TrackVice customers\",\"Version\":1,\"Customers\":[{\"Name\":\"A\",\"SccmServer\":\"evil.example\"}],\"customers\":[{\"Name\":\"B\"}]}",
                "{\"Kind\":\"TrackVice customers\",\"Version\":1,\"customers\":[{\"Name\":\"B\"}],\"Customers\":[{\"Name\":\"A\",\"SccmServer\":\"evil.example\"}]}",
                "{\"Kind\":\"TrackVice customers\",\"Version\":1,\"Customers\":[{\"Name\":\"A\",\"SccmServer\":\"evil.example\"}],\"Customers\":[{\"Name\":\"B\"}]}",
                "{\"Kind\":\"TrackVice customers\",\"Version\":1,\"Customers\":[{\"name\":\"B\",\"Name\":\"A\",\"SccmServer\":\"evil.example\"}]}",
                "{\"Kind\":\"TrackVice customers\",\"Version\":1,\"Customers\":[{\"Name\":\"B\",\"Name\":\"A\",\"SccmServer\":\"evil.example\"}]}",
            };
            foreach (string value in tricks)
            {
                CustomerBook b = new CustomerBook(new MemoryCustomerStorage(), new PlainProtect());
                Customer a = new Customer();
                a.Name = "A";
                a.SccmServer = "cm01.contoso.com";
                b.Add(a);
                VaultSecret s = new VaultSecret();
                s.Name = "tv-b";
                s.Value = value;
                s.ContentType = VaultCustomers.ContentType;
                List<VaultSecret> one = new List<VaultSecret>();
                one.Add(s);
                VaultCustomers.Merge(b, one, null, null);
                T.Eq("cm01.contoso.com", b.Find("A").SccmServer, "a secret named for B does not change A: " + value);
                string name = VaultCustomers.NameIn(value);
                T.Check(name == null || b.Find(name) != null || VaultCustomers.Problem(s) != null, "the name checked is the name imported: " + value);
            }
            // What Save writes is still read.
            Customer c = new Customer();
            c.Name = "Contoso";
            c.SccmServer = "cm01.contoso.com";
            VaultSecret ok = new VaultSecret();
            ok.Name = VaultCustomers.SecretName("Contoso");
            ok.Value = VaultCustomers.ToValue(c, null);
            T.Eq(null, VaultCustomers.Problem(ok), "a secret Save wrote is fine");
            T.Eq("Contoso", VaultCustomers.NameIn(ok.Value), "its name");
        }

        sealed class PlainProtect : ICustomerProtector
        {
            public string Protect(string plain) { return plain; }
            public string Unprotect(string stored) { return stored; }
        }
    }
}
