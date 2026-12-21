namespace TrackVice.Tests
{
    using System;

    // 3.0.6: the message for the administrator of a tenant that asks for approval of the sign-in app.
    public static class V306AdminTests
    {
        const string Scope = "https://graph.microsoft.com/DeviceManagementManagedDevices.Read.All";

        public static void Run()
        {
            LinkParts();
            MessageParts();
            Detection();
            ProblemGetsMessage();
            TimeoutText();
            NoMessageForOtherErrors();
        }

        static void LinkParts()
        {
            string l = AdminConsent.Link("contoso.onmicrosoft.com", GraphClient.DefaultClientId, Scope);
            T.Check(l.StartsWith("https://login.microsoftonline.com/contoso.onmicrosoft.com/v2.0/adminconsent?", StringComparison.Ordinal), "link goes to the tenant");
            T.Check(l.IndexOf("client_id=" + GraphClient.DefaultClientId, StringComparison.Ordinal) >= 0, "link names the app");
            T.Check(l.IndexOf("response_type", StringComparison.Ordinal) < 0 && l.IndexOf("/authorize", StringComparison.Ordinal) < 0, "link asks for consent only, not for a sign-in code");
            T.Check(l.IndexOf("redirect_uri=http%3A%2F%2Flocalhost", StringComparison.Ordinal) >= 0, "link returns to localhost");
            T.Check(l.IndexOf("DeviceManagementManagedDevices.Read.All", StringComparison.Ordinal) >= 0, "link holds the permission");
            T.Check(l.IndexOf("offline_access", StringComparison.Ordinal) >= 0, "link holds offline_access");
            T.Check(AdminConsent.Link("", GraphClient.DefaultClientId, Scope).Contains("/organizations/v2.0/adminconsent?"), "empty tenant uses organizations");
        }

        static void MessageParts()
        {
            string m = AdminConsent.Message("fabrikam.onmicrosoft.com", GraphClient.DefaultClientId, Scope);
            T.Check(m.Contains("Microsoft Graph Command Line Tools"), "message names the app");
            T.Check(m.Contains("Consent on behalf of your organization"), "message says what to tick");
            T.Check(m.Contains("DeviceManagementManagedDevices.Read.All"), "message lists the permission");
            T.Check(m.Contains("fabrikam.onmicrosoft.com"), "message link holds the tenant");
            T.Check(m.Contains("localhost"), "message explains localhost");
            T.Check(m.IndexOf("token", StringComparison.OrdinalIgnoreCase) < 0, "message holds no token word");
            T.Check(m.Contains("PIM"), "message names PIM");
            T.Check(m.Contains("Connect-MgGraph -TenantId fabrikam.onmicrosoft.com -Scopes \"DeviceManagementManagedDevices.Read.All\""), "message holds the PowerShell line");
            T.Eq("Connect-MgGraph -TenantId <your tenant> -Scopes \"A.Read\",\"B.Read\"", AdminConsent.PowerShell("", "https://graph.microsoft.com/A.Read https://graph.microsoft.com/B.Read"), "PowerShell line for two scopes");
        }

        static void Detection()
        {
            T.Check(AdminConsent.Helps("AADSTS65001: The user or administrator has not consented"), "65001");
            T.Check(AdminConsent.Helps("AADSTS90094: Admin consent is required"), "90094");
            T.Check(AdminConsent.Helps("AADSTS90095: needs admin"), "90095");
            T.Check(AdminConsent.Helps(BrowserErrors.TimedOut(3, GraphClient.DefaultClientId)), "browser timeout");
            T.Check(AdminConsent.Helps(SetupErrors.SignIn("consent_required", "", "App", "X.Read.All")), "known consent text");
            T.Check(!AdminConsent.Helps(""), "empty");
            T.Check(!AdminConsent.Helps(null), "null");
            T.Check(!AdminConsent.Helps("Could not reach login.microsoftonline.com."), "network");
            T.Check(!AdminConsent.Helps("AADSTS50011: redirect"), "redirect mismatch");
        }

        static void ProblemGetsMessage()
        {
            string admin = AdminConsent.Message("", GraphClient.DefaultClientId, Scope);
            SetupProblem p = SetupErrorMap.ExplainSignIn(BrowserErrors.TimedOut(3, GraphClient.DefaultClientId), "sign in to Intune", admin);
            T.Eq(admin, p.Admin, "timeout carries the admin message");
            T.Check(p.Do.Contains(AdminConsent.CopyLabel), "advice names the button");
            SetupProblem c = SetupErrorMap.ExplainSignIn("AADSTS65001: The user has not consented.", "sign in to Intune", admin);
            T.Eq(admin, c.Admin, "consent error carries the admin message");
        }

        static void TimeoutText()
        {
            string t = BrowserErrors.TimedOut(3, GraphClient.DefaultClientId);
            T.Check(t.Contains("administrator must approve"), "timeout text names the approval");
            T.Check(t.Contains("administrator of the tenant"), "timeout text says who");
        }

        static void NoMessageForOtherErrors()
        {
            string admin = AdminConsent.Message("", GraphClient.DefaultClientId, Scope);
            SetupProblem p = SetupErrorMap.ExplainSignIn("Could not reach login.microsoftonline.com.", "sign in to Intune", admin);
            T.Eq("", p.Admin, "network error has no admin message");
            SetupProblem q = SetupErrorMap.ExplainSignIn("AADSTS65001: x", "sign in to Intune");
            T.Eq("", q.Admin, "no message without one given");
        }
    }
}
