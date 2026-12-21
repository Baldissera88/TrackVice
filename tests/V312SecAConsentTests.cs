namespace TrackVice.Tests
{
    using System;

    // 3.1.2: the link for the administrator asks for consent only, so no sign-in code of the administrator comes back.
    public static class V312SecAConsentTests
    {
        public static void Run()
        {
            string own = "6f1d3c2a-8b4e-4f7a-9c0d-2e5b7a1f3c94";
            foreach (string client in new string[] { GraphClient.DefaultClientId, own })
            {
                Uri u = new Uri(AdminConsent.Link("contoso.onmicrosoft.com", client, GraphClient.Scope));
                T.Eq("/contoso.onmicrosoft.com/v2.0/adminconsent", u.AbsolutePath, "consent: the address for consent of the organization");
                T.Check(!u.Query.Contains("response_type") && !u.Query.Contains("code") && !u.Query.Contains("prompt"), "consent: no sign-in code is asked for");
                T.Check(u.Query.Contains("client_id=" + client) && u.Query.Contains("redirect_uri=http%3A%2F%2Flocalhost&") && u.Query.Contains("state="), "consent: the app, the registered address and a state");
                T.Check(u.Query.Contains(Uri.EscapeDataString(GraphClient.Scope)), "consent: the permission");
            }
            string m = AdminConsent.Message("contoso.onmicrosoft.com", GraphClient.DefaultClientId, GraphClient.Scope);
            T.Check(m.Contains("localhost cannot be reached. That is expected") && m.Contains("Connect-MgGraph -TenantId contoso.onmicrosoft.com") && m.Contains("choose Accept"), "consent: the message still says what to expect and has the PowerShell way");
        }
    }
}
