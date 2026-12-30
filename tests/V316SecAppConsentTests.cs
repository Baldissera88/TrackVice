namespace TrackVice.Tests
{
    using System;
    using System.IO;

    // 3.1.6: the message for the customer's administrator names an app as Microsoft's only when it is one of the two
    // built in, and nothing from a customers file or a vault can put an odd tenant or client ID into its link.
    public static class V316SecAppConsentTests
    {
        const string Own = "6f1d3c2a-8b4e-4f7a-9c0d-2e5b7a1f3c94";

        public static void Run()
        {
            Apps();
            Message();
            Tenants();
            Window();
            Covers();
        }

        static void Apps()
        {
            T.Check(AdminConsent.IsMicrosoftApp(GraphClient.DefaultClientId), "consent: Microsoft Graph Command Line Tools is Microsoft's");
            T.Check(AdminConsent.IsMicrosoftApp(Arm.ClientId.ToUpperInvariant()), "consent: Azure PowerShell is Microsoft's, in any case");
            T.Check(AdminConsent.IsMicrosoftApp("{" + GraphClient.DefaultClientId + "}"), "consent: braces do not matter");
            T.Check(!AdminConsent.IsMicrosoftApp(Own), "consent: another client ID is not Microsoft's");
            T.Check(!AdminConsent.IsMicrosoftApp("") && !AdminConsent.IsMicrosoftApp(null), "consent: no client ID is not called Microsoft's");
            T.Eq(GraphClient.DefaultClientId, AdminConsent.LinkClient("not a guid&client_id=x"), "consent: text that is no GUID falls back to the built-in app, as the sign-in does");
            T.Eq(Own, AdminConsent.LinkClient(Own.ToUpperInvariant().Replace("-", "")), "consent: a client ID is written in one form");
        }

        static void Message()
        {
            string ms = AdminConsent.Message("contoso.onmicrosoft.com", GraphClient.DefaultClientId, GraphClient.Scope);
            T.Check(ms.Contains("Microsoft's app \"Microsoft Graph Command Line Tools\"") && ms.Contains("no app is made there"), "consent: the built-in app is named as Microsoft's");
            T.Check(ms.Contains("Connect-MgGraph"), "consent: the built-in app keeps the PowerShell line");

            string own = AdminConsent.Message("contoso.onmicrosoft.com", Own, GraphClient.Scope);
            T.Check(!own.Contains("Microsoft's app \""), "consent: another client ID is never called Microsoft's app");
            T.Check(!own.Contains("no app is made") && !own.Contains("Nothing is installed"), "consent: no promise about the tenant for another client ID");
            T.Check(own.Contains("client ID " + Own) && own.Contains("This is not one of Microsoft's apps"), "consent: the client ID is shown and said not to be Microsoft's");
            T.Check(own.Contains("App registrations") && own.Contains("do not approve, and tell me"), "consent: the administrator is told to find the app first");
            T.Check(own.Contains("client_id=" + Own + "&"), "consent: the link is for that client ID");
            T.Check(!own.Contains("Connect-MgGraph"), "consent: no Connect-MgGraph line, which would approve Microsoft's app instead");
            T.Check(own.IndexOf("Before you approve", StringComparison.Ordinal) < own.IndexOf("https://login.microsoftonline.com/", StringComparison.Ordinal), "consent: the warning stands before the link");
            T.Eq(Own, AdminConsent.ClientOf(own), "consent: the client ID is read back from the message");
            T.Eq(GraphClient.DefaultClientId, AdminConsent.ClientOf(ms), "consent: and from the built-in one");
            T.Eq("", AdminConsent.ClientOf("no link here"), "consent: a text without a link has none");
            T.Check(AdminConsent.IsFor(own, Own) && !AdminConsent.IsFor(own, GraphClient.DefaultClientId), "consent: IsFor still tells the apps apart");

            // A customers file accepts any GUID as the client ID: the message for it is the careful one.
            Customer c = new Customer();
            c.GraphClientId = "{" + Own.ToUpperInvariant() + "}";
            T.Check(CustomerRules.ClientIdOk(c.GraphClientId), "consent: the file rule takes this client ID");
            string fromFile = AdminConsent.Message("contoso.com", c.GraphClientId, GraphClient.Scope);
            T.Check(!fromFile.Contains("Microsoft's app \"") && fromFile.Contains("client_id=" + Own + "&"), "consent: a client ID from a file is named as an app registration");
        }

        static void Tenants()
        {
            T.Check(AdminConsent.TenantOk("contoso.onmicrosoft.com") && AdminConsent.TenantOk("6f1a2b3c-4d5e-4f60-8a71-92b3c4d5e6f7") && AdminConsent.TenantOk("contoso.com"), "consent: a domain and a tenant ID are tenants");
            foreach (string bad in new string[] { "", null, "contoso", "organizations/../common", "contoso.com/oauth2", "contoso.com?x=1", "contoso.com#", "con toso.com", "contoso..com", "-contoso.com", "contoso-.com", "10.0.0.1", "contoso.com@evil.example", "evil.example\\contoso", "contoso.com:8080", "c\u043entoso.com", "{6f1a2b3c-4d5e-4f60-8a71-92b3c4d5e6f7}" })
            {
                T.Check(!AdminConsent.TenantOk(bad), "consent: not a tenant: " + bad);
                string link = AdminConsent.Link(bad, GraphClient.DefaultClientId, GraphClient.Scope);
                T.Check(link.StartsWith("https://login.microsoftonline.com/organizations/v2.0/adminconsent?client_id=", StringComparison.Ordinal), "consent: the link uses organizations for: " + bad);
                T.Check(AdminConsent.PowerShell(bad, GraphClient.Scope).StartsWith("Connect-MgGraph -TenantId <your tenant> ", StringComparison.Ordinal), "consent: the PowerShell line has no odd tenant: " + bad);
            }
            Uri u = new Uri(AdminConsent.Link("contoso.onmicrosoft.com", "x&redirect_uri=https://evil.example", GraphClient.Scope));
            T.Eq("login.microsoftonline.com", u.Host, "consent: the host is fixed");
            T.Check(u.Query.Contains("client_id=" + GraphClient.DefaultClientId + "&") && !u.Query.Contains("evil"), "consent: text that is no client ID never enters the link");
            T.Check(u.Query.Contains("redirect_uri=http%3A%2F%2Flocalhost&"), "consent: the redirect is localhost");
        }

        static void Window()
        {
            T.Check(AdminConsent.OwnAppWarning(GraphClient.DefaultClientId) == null && AdminConsent.OwnAppWarning(Arm.ClientId) == null && AdminConsent.OwnAppWarning("") == null, "consent: no warning for the built-in apps");
            string w = AdminConsent.OwnAppWarning(Own);
            T.Check(w != null && w.Contains(Own) && w.Contains("customers file") && w.Contains("Key Vault"), "consent: the window warns with the client ID and where it can come from");
            string ui = File.ReadAllText(Path.Combine("src", "Ui.BrowserSignIn.cs"));
            T.Check(ui.Contains("AdminConsent.OwnAppWarning(AdminConsent.ClientOf(message))") && ui.Contains("return CopyText(AdminConsent.Message("), "consent: every copy goes through the warning");
            T.Check(File.ReadAllText(Path.Combine("src", "Ui.SetupWizard.cs")).Contains("AdminCopy.CopyText(text)"), "consent: the setup card copies through the warning");
            T.Check(File.ReadAllText(Path.Combine("src", "Ui.MobileDialog.cs")).Contains("AdminCopy.CopyText(text)"), "consent: the phones page copies through the warning");
        }

        static void Covers()
        {
            string ms = AdminConsent.Message("", GraphClient.DefaultClientId, GraphClient.Scope);
            T.Check(ms.Contains("What the approval covers") && ms.Contains("not to TrackVice alone") && ms.Contains("every user in your tenant") && ms.Contains("Microsoft Graph PowerShell"), "consent: says what the approval of Microsoft's app covers");
            T.Check(ms.Contains("app registration in your own tenant instead"), "consent: offers the customer's own app");
            string az = AdminConsent.Message("", Arm.ClientId, Arm.Scope);
            T.Check(az.Contains("Azure PowerShell signs in with the same app"), "consent: the Azure app is named with its own tool");
            T.Check(AdminConsent.Message("", "6f1d3c2a-8b4e-4f7a-9c0d-2e5b7a1f3c94", GraphClient.Scope).Contains("Assignment required"), "consent: an own app can be limited to named users");
            T.Check(SettingsCatalog.Find("signin").More == AdminConsent.KeptText && AdminConsent.KeptText.Contains("every permission the tenant has approved for that app"), "consent: Settings says what the kept sign-in is worth");
            T.Check(SettingsCatalog.Find("appreg").More.StartsWith(AdminConsent.SharedAppText, StringComparison.Ordinal), "consent: Settings says what the approval of the shared app means");
        }
    }
}
