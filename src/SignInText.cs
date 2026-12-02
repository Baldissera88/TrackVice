namespace TrackVice
{
    using System;

    // What a device code sign-in says before the browser opens: which app name Microsoft shows, why that is expected, and
    // to approve only a sign-in started here. One text for every sign-in of TrackVice, by the app it signs in as.
    public static class SignInText
    {
        public const string AzureApp = "Microsoft Azure PowerShell";
        public const string GraphApp = "Microsoft Graph Command Line Tools";
        public const string OnlyYours = "Only approve a sign-in you started here.";

        // The name Microsoft shows for the app of a client ID, or null for an app registration of your own.
        public static string AppName(string clientId)
        {
            string id = (clientId ?? "").Trim().Trim('{', '}');
            if (string.Equals(id, Arm.ClientId, StringComparison.OrdinalIgnoreCase)) return AzureApp;
            if (id.Length == 0 || string.Equals(id, GraphClient.DefaultClientId, StringComparison.OrdinalIgnoreCase)) return GraphApp;
            return null;
        }

        // The app line: "Microsoft will show the app name 'Microsoft Azure PowerShell'. That is expected: ..."
        public static string App(string clientId)
        {
            string name = AppName(clientId);
            if (name == AzureApp)
                return "Microsoft will show the app name '" + AzureApp + "'. That is expected: TrackVice uses Microsoft's own sign-in app for Azure, so your tenant needs no app registration.";
            if (name == GraphApp)
                return "Microsoft will show the app name '" + GraphApp + "'. That is expected: TrackVice uses Microsoft's own sign-in app, the one Microsoft Graph PowerShell uses, so your tenant needs no app registration.";
            return "Microsoft will show the name of your own app registration, client ID " + (clientId ?? "").Trim().Trim('{', '}') + ", as it is set in Settings or for the customer.";
        }

        // Both lines, for the text beside a Sign in button or a code.
        public static string For(string clientId)
        {
            return App(clientId) + " " + OnlyYours;
        }

        // What the window says while the browser sign-in waits.
        public static string Browser(string clientId)
        {
            return "TrackVice opened your browser to sign in. On a PC joined to Entra ID this is often one click, with no password or code. TrackVice waits for the sign-in. " + For(clientId);
        }

        // The text that goes with a code: where to enter it, then what Microsoft will show.
        public static string Code(DeviceCode d, string clientId)
        {
            if (d.Browser != null) return Browser(clientId);
            string why = string.IsNullOrEmpty(d.Notice) ? "" : d.Notice + " ";
            return why + "Open " + d.VerificationUri + " and enter the code " + d.UserCode + ". TrackVice waits for the sign-in. " + For(clientId);
        }
    }
}
