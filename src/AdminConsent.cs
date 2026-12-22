namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Text;

    // The message for the administrator of a customer's tenant who must approve the sign-in app once. It names the app and the
    // permissions, and holds a link that asks for the consent on behalf of the organization. Plain text, nothing secret in it.
    public static class AdminConsent
    {
        public const string CopyLabel = "Copy message to admin";
        public const string Copied = "The message to the administrator is copied. Send it by mail or chat. When it is approved, sign in again.";
        // Said beside a Sign in button before anything was tried.
        public const string FirstTime = "First time in this tenant? An administrator may have to approve the sign-in app once.";

        // The link an administrator opens: Microsoft's page for consent on behalf of the organization. The browser ends on
        // http://localhost, which shows no page: the consent is given by then. The address there says only that it was given
        // and in which tenant. It holds no sign-in code, so a picture of it can be sent on.
        public static string Link(string tenant, string clientId, string scopes)
        {
            string t = string.IsNullOrEmpty(tenant) ? "organizations" : tenant.Trim();
            string all = ((scopes ?? "").Trim() + " offline_access").Trim();
            StringBuilder b = new StringBuilder();
            b.Append("https://login.microsoftonline.com/").Append(Uri.EscapeDataString(t)).Append("/v2.0/adminconsent");
            b.Append("?client_id=").Append(Uri.EscapeDataString(clientId ?? ""));
            b.Append("&redirect_uri=").Append(Uri.EscapeDataString("http://localhost"));
            b.Append("&scope=").Append(Uri.EscapeDataString(all));
            b.Append("&state=trackvice");
            return b.ToString();
        }

        // The PowerShell line that gives the consent: sign in as the administrator and tick "Consent on behalf of your organization".
        public static string PowerShell(string tenant, string scopes)
        {
            string t = string.IsNullOrEmpty(tenant) || tenant.Trim().Equals("organizations", StringComparison.OrdinalIgnoreCase) ? "<your tenant>" : tenant.Trim();
            string[] names = SetupErrors.Permissions(scopes).Split(new string[] { ", " }, StringSplitOptions.RemoveEmptyEntries);
            return "Connect-MgGraph -TenantId " + t + " -Scopes \"" + string.Join("\",\"", names) + "\"";
        }

        // True when the scopes are the ones that follow phones and tablets: managed devices, apps and configuration.
        public static bool AsksForMobile(string scopes)
        {
            string s = scopes ?? "";
            foreach (string need in AppPermissions.MobileScopes())
                if (s.IndexOf(need, StringComparison.OrdinalIgnoreCase) < 0) return false;
            return true;
        }

        // What TrackVice is used for, in the first sentence of the message. Phones and tablets are named only when the scopes ask for them.
        public static string Purpose(string scopes)
        {
            if (IsAzure(scopes)) return "to follow Windows installations and Autopilot. TrackVice keeps the devices' progress in an Azure storage account.";
            if (IsVault(scopes)) return "to follow Windows installations and Autopilot. TrackVice keeps the list of customers in an Azure Key Vault.";
            if (AsksForMobile(scopes)) return "to follow Windows installations and Autopilot, and the status of phones and tablets, in your Intune. It only reads.";
            return "to follow Windows installations and Autopilot in your Intune.";
        }

        // True when the message asks for the approval of this sign-in app: a window that shows the message of a failed
        // sign-in with its own button does not show a second button for the same app beside Sign in.
        public static bool IsFor(string message, string clientId)
        {
            string id = string.IsNullOrEmpty(clientId) ? GraphClient.DefaultClientId : clientId.Trim();
            return !string.IsNullOrEmpty(message) && message.IndexOf("client_id=" + Uri.EscapeDataString(id) + "&", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        // The sign-ins to Azure itself and to a Key Vault are not Intune sign-ins: no Connect-MgGraph line gives their consent.
        public static bool IsAzure(string scopes)
        {
            return (scopes ?? "").IndexOf("https://management.", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public static bool IsVault(string scopes)
        {
            return (scopes ?? "").IndexOf("https://vault.", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        // One line per permission: what it is used for. Permissions that TrackVice does not know have no line.
        public static List<string> UsedFor(string scopes)
        {
            bool mobile = AsksForMobile(scopes);
            List<string> l = new List<string>();
            foreach (string name in SetupErrors.Permissions(scopes).Split(new string[] { ", " }, StringSplitOptions.RemoveEmptyEntries))
            {
                AppPermission p = AppPermissions.Find(name);
                if (p == null) continue;
                l.Add(p.Name + ": " + (mobile ? p.Used : p.UsedPlain));
            }
            return l;
        }

        // The text to send. tenant may be empty (the tenant of the account that signs in).
        public static string Message(string tenant, string clientId, string scopes)
        {
            string app = SetupErrors.AppName(clientId ?? "");
            string perms = SetupErrors.Permissions(scopes);
            StringBuilder b = new StringBuilder();
            b.AppendLine("Hello,");
            b.AppendLine();
            b.AppendLine("I use TrackVice " + Purpose(scopes) + " It signs in with Microsoft's app \"" + app + "\". Your tenant may ask an administrator to approve that app before users can sign in with it. Nothing is installed in your tenant, and no app is made there.");
            b.AppendLine();
            b.AppendLine("Please approve it once:");
            b.AppendLine("1. Open this link and sign in as a Global Administrator, Privileged Role Administrator or Cloud Application Administrator:");
            b.AppendLine(Link(tenant, clientId, scopes));
            b.AppendLine("2. On the page that lists the permissions, choose Accept. If it shows \"Consent on behalf of your organization\", tick that first.");
            b.AppendLine("3. The page that opens afterwards can show that localhost cannot be reached. That is expected: the approval is already given.");
            if (perms.Length > 0)
            {
                b.AppendLine();
                b.AppendLine("The permissions asked for: " + perms + ".");
                foreach (string line in UsedFor(scopes)) b.AppendLine("  " + line);
            }
            b.AppendLine();
            b.AppendLine("If you do not hold one of those roles all the time, activate it with PIM (Privileged Identity Management) first.");
            if (!IsAzure(scopes) && !IsVault(scopes))
            {
                b.AppendLine("Or approve it in PowerShell instead of the link:");
                b.AppendLine("  Install-Module Microsoft.Graph.Authentication -Scope CurrentUser   (only if the module is missing)");
                b.AppendLine("  " + PowerShell(tenant, scopes));
            }
            b.AppendLine();
            b.AppendLine("You can see the approval in the Microsoft Entra admin center, under Enterprise applications, \"" + app + "\", Permissions, and remove it there.");
            b.AppendLine();
            b.Append("Thank you.");
            return b.ToString();
        }

        // True when a sign-in error text means that an administrator has to approve the app: a consent error, or a browser
        // sign-in that was not finished (Microsoft shows the approval page there and does not send the browser back).
        public static bool Helps(string text)
        {
            string s = text ?? "";
            if (s.Length == 0) return false;
            int n = SetupErrors.Aadsts(s);
            if (n == 65001 || n == 90094 || n == 90095 || n == 65004) return true;
            return s.IndexOf("has not given consent", StringComparison.OrdinalIgnoreCase) >= 0
                || s.IndexOf("consent_required", StringComparison.OrdinalIgnoreCase) >= 0
                || s.IndexOf("administrator must approve", StringComparison.OrdinalIgnoreCase) >= 0
                || s.IndexOf("The sign-in was not finished in", StringComparison.Ordinal) >= 0;
        }
    }
}
