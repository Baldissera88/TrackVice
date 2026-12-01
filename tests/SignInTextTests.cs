namespace TrackVice.Tests
{
    using System;

    // Each device code sign-in says which app name Microsoft shows, and to approve only a sign-in started here.
    public static class SignInTextTests
    {
        public static void Run()
        {
            string azure = SignInText.For(Arm.ClientId);
            T.Eq("Microsoft will show the app name 'Microsoft Azure PowerShell'. That is expected: TrackVice uses Microsoft's own sign-in app for Azure, so your tenant needs no app registration. Only approve a sign-in you started here.", azure, "Sign-in text: Azure");
            T.Check(SignInText.For(null).Contains("'Microsoft Graph Command Line Tools'") && SignInText.For(GraphClient.DefaultClientId) == SignInText.For(null), "Sign-in text: Microsoft Graph, by default");
            string own = SignInText.For("{aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee}");
            T.Check(own.Contains("your own app registration") && own.Contains("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee") && own.EndsWith(SignInText.OnlyYours, StringComparison.Ordinal), "Sign-in text: an app registration of your own");
            T.Eq(SignInText.AzureApp, SignInText.AppName(Arm.ClientId.ToUpperInvariant()), "Sign-in text: the client ID in any case");
            DeviceCode d = new DeviceCode();
            d.UserCode = "GG9PRR88C";
            d.VerificationUri = "https://microsoft.com/devicelogin";
            string code = SignInText.Code(d, Arm.ClientId);
            T.Check(code.StartsWith("Open https://microsoft.com/devicelogin and enter the code GG9PRR88C.", StringComparison.Ordinal) && code.EndsWith(azure, StringComparison.Ordinal), "Sign-in text: with the code");
            // The sign-ins of the code: Azure as Azure PowerShell; Graph and the Key Vault, without a client ID of the customer, as Graph Command Line Tools.
            T.Eq(SignInText.AzureApp, SignInText.AppName(new WebSignIn(null, Arm.ClientId, "", Arm.Scope).ClientId), "Sign-in text: the Azure sign-in");
            T.Eq(SignInText.GraphApp, SignInText.AppName(new WebSignIn(null, null, "", GraphClient.Scope).ClientId), "Sign-in text: the Graph sign-in");
            T.Eq(SignInText.GraphApp, SignInText.AppName(new GraphClient(null, null).ClientId), "Sign-in text: the Intune list");
        }
    }
}
