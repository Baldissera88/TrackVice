namespace TrackVice.Tests
{
    using System;

    // 3.1.5: the name of a tenant is offered as a customer's name only for the sign-in it was read with.
    public static class V315RevNameTests
    {
        const string A = "11111111-1111-4111-8111-111111111111", B = "22222222-2222-4222-8222-222222222222";

        public static void Run()
        {
            string contoso = "Contoso Ltd (contoso.onmicrosoft.com)";
            T.Eq(contoso, CustomerNameIdea.OfTenant(contoso, A, A.ToUpperInvariant()), "rev name: the name read with this sign-in is used");
            T.Eq("", CustomerNameIdea.OfTenant(contoso, A, B), "rev name: after a sign-in to another tenant it is not");
            T.Eq("", CustomerNameIdea.OfTenant(contoso, A, ""), "rev name: nor without a sign-in");
            T.Eq("", CustomerNameIdea.OfTenant(contoso, "", ""), "rev name: nor when it is not known where it was read");
            T.Eq("", CustomerNameIdea.OfTenant(null, A, A), "rev name: no name is no name");
            // What the name box then starts with is the account's own domain, never the other tenant's name.
            string kept = CustomerNameIdea.OfTenant(contoso, A, B);
            T.Eq("Fabrikam", CustomerNameIdea.For("", kept, "", "admin@fabrikam.example"), "rev name: the box falls back to the domain of the account that signed in");
            T.Eq("Contoso Ltd", CustomerNameIdea.For("", contoso, "", "admin@fabrikam.example"), "rev name: (the tenant's name wins when it is this tenant's)");
        }
    }
}
