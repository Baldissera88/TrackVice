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

        // What an approval of Microsoft's shared app means, and what the kept sign-in is worth: said in Settings beside the
        // choice of an app registration of the customer's own.
        public const string SharedAppText = "An administrator's approval for Microsoft Graph Command Line Tools is given to Microsoft's shared app, not to TrackVice alone: afterwards every user of the tenant can use that app, which Microsoft Graph PowerShell signs in with, with the approved permissions without being asked. They are delegated, so nobody can do more than the roles of the own account allow. For a customer's tenant an app registration of the customer's own is the better choice: it has only the permissions TrackVice uses, and the customer can limit it to named users with Assignment required.";
        public const string KeptText = "The kept sign-in belongs to your account and the sign-in app, not to the permissions TrackVice asks for. Whoever gets hold of it can ask for every permission the tenant has approved for that app, for as long as it is valid. It is kept encrypted for your Windows account and is deleted by Sign out. With an app registration of the customer's own it reaches no further than the permissions of that app.";

        // The link an administrator opens: Microsoft's page for consent on behalf of the organization. The browser ends on
        // http://localhost, which shows no page: the consent is given by then. The address there says only that it was given
        // and in which tenant. It holds no sign-in code, so a picture of it can be sent on.
        public static string Link(string tenant, string clientId, string scopes)
        {
            string t = LinkTenant(tenant);
            string all = ((scopes ?? "").Trim() + " offline_access").Trim();
            StringBuilder b = new StringBuilder();
            b.Append("https://login.microsoftonline.com/").Append(Uri.EscapeDataString(t)).Append("/v2.0/adminconsent");
            b.Append("?client_id=").Append(Uri.EscapeDataString(LinkClient(clientId)));
            b.Append("&redirect_uri=").Append(Uri.EscapeDataString("http://localhost"));
            b.Append("&scope=").Append(Uri.EscapeDataString(all));
            b.Append("&state=trackvice");
            return b.ToString();
        }

        // ---------- what may go into the link ----------

        // True for the two public sign-in apps of Microsoft that TrackVice has built in: Microsoft Graph Command Line Tools
        // and Microsoft Azure PowerShell. Every other client ID is an app registration somebody made, and only its ID is
        // known here: not who owns it.
        public static bool IsMicrosoftApp(string clientId)
        {
            string id = CleanClient(clientId);
            return string.Equals(id, GraphClient.DefaultClientId, StringComparison.OrdinalIgnoreCase)
                || string.Equals(id, Arm.ClientId, StringComparison.OrdinalIgnoreCase);
        }

        // The client ID as 8-4-4-4-12 in lower case, or "" when the text is not a GUID.
        public static string CleanClient(string clientId)
        {
            Guid g;
            string s = (clientId ?? "").Trim();
            if (s.Length == 0 || !Guid.TryParse(s.Trim('{', '}'), out g)) return "";
            return g.ToString("D");
        }

        // The client ID of the link: the one given when it is a GUID, else the built-in app, which is what the sign-in
        // itself falls back to (GraphClient).
        public static string LinkClient(string clientId)
        {
            string id = CleanClient(clientId);
            return id.Length > 0 ? id : GraphClient.DefaultClientId;
        }

        // A tenant that may stand in a link: a tenant ID (GUID) or a domain such as contoso.onmicrosoft.com.
        public static bool TenantOk(string tenant)
        {
            string s = (tenant ?? "").Trim();
            if (s.Length == 0 || s.Length > 253) return false;
            Guid g;
            if (Guid.TryParseExact(s, "D", out g)) return true;
            string[] labels = s.Split('.');
            if (labels.Length < 2) return false;
            foreach (string l in labels)
            {
                if (l.Length == 0 || l.Length > 63 || l[0] == '-' || l[l.Length - 1] == '-') return false;
                foreach (char c in l)
                    if (!((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '-')) return false;
            }
            // The last part of a domain is never a number: that would be an IP address.
            string last = labels[labels.Length - 1];
            foreach (char c in last) if (c < '0' || c > '9') return true;
            return false;
        }

        // The tenant part of the link. Anything that is not a tenant ID or a domain becomes "organizations": the tenant of
        // the administrator who opens the link, so an odd value from a customers file or a vault never ends up in it.
        public static string LinkTenant(string tenant)
        {
            return TenantOk(tenant) ? tenant.Trim() : "organizations";
        }

        // The client ID in the link of a message made by Message, or "" when there is none.
        public static string ClientOf(string message)
        {
            string m = message ?? "";
            int i = m.IndexOf("/v2.0/adminconsent?client_id=", StringComparison.Ordinal);
            if (i < 0) return "";
            i += "/v2.0/adminconsent?client_id=".Length;
            int j = m.IndexOf('&', i);
            return j < 0 ? "" : CleanClient(m.Substring(i, j - i));
        }

        // Said in the window before the message is copied when the sign-in app is not one of Microsoft's two. Null for those.
        public static string OwnAppWarning(string clientId)
        {
            string id = CleanClient(clientId);
            if (id.Length == 0 || IsMicrosoftApp(id)) return null;
            return "This sign-in does not use one of Microsoft's two sign-in apps. It uses the app registration with client ID " + id
                + ", as it is set in Settings or for the customer.\n\nThe message asks the customer's administrator to approve that app. Send it only when you know that this client ID is the customer's own app registration: a client ID that came with a customers file or from a Key Vault can belong to somebody else.";
        }

        // The PowerShell line that gives the consent: sign in as the administrator and tick "Consent on behalf of your organization".
        public static string PowerShell(string tenant, string scopes)
        {
            string t = TenantOk(tenant) ? tenant.Trim() : "<your tenant>";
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
            string id = LinkClient(clientId);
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

        // What the approval covers, for one of Microsoft's two apps: it is given to Microsoft's app, which is not TrackVice's alone.
        public static string Covers(string clientId)
        {
            string tool = string.Equals(CleanClient(clientId), Arm.ClientId, StringComparison.OrdinalIgnoreCase) ? "Azure PowerShell" : "Microsoft Graph PowerShell";
            return "What the approval covers: it is given to Microsoft's app, not to TrackVice alone. " + tool + " signs in with the same app, so after the approval every user in your tenant can use that app with these permissions without being asked. The permissions are delegated: nobody can do more through the app than the roles of the own account allow. If you would rather approve an app that only TrackVice uses, tell me: TrackVice can sign in with an app registration in your own tenant instead.";
        }

        // The text to send. tenant may be empty (the tenant of the account that signs in). Only the two built-in client IDs
        // are called Microsoft's app. Any other client ID is named by its ID, as an app registration the administrator must
        // find in the own tenant before approving, and the message then makes no promise about what is in the tenant.
        public static string Message(string tenant, string clientId, string scopes)
        {
            string id = LinkClient(clientId);
            bool microsoft = IsMicrosoftApp(id);
            string app = SetupErrors.AppName(id);
            string perms = SetupErrors.Permissions(scopes);
            StringBuilder b = new StringBuilder();
            b.AppendLine("Hello,");
            b.AppendLine();
            if (microsoft)
                b.AppendLine("I use TrackVice " + Purpose(scopes) + " It signs in with Microsoft's app \"" + app + "\". Your tenant may ask an administrator to approve that app before users can sign in with it. Nothing is installed in your tenant, and no app is made there.");
            else
            {
                b.AppendLine("I use TrackVice " + Purpose(scopes) + " It signs in with an app registration that should be in your own tenant, with the client ID " + id + ". This is not one of Microsoft's apps. Your tenant may ask an administrator to approve that app before users can sign in with it.");
                b.AppendLine();
                b.AppendLine("Before you approve: open the Microsoft Entra admin center, App registrations, All applications, and search for the client ID " + id + ". Approve only when the app is there and is yours. If it is not there, do not approve, and tell me.");
            }
            b.AppendLine();
            b.AppendLine("Please approve it once:");
            b.AppendLine("1. Open this link and sign in as a Global Administrator, Privileged Role Administrator or Cloud Application Administrator:");
            b.AppendLine(Link(tenant, id, scopes));
            b.AppendLine("2. On the page that lists the permissions, choose Accept. If it shows \"Consent on behalf of your organization\", tick that first.");
            b.AppendLine("3. The page that opens afterwards can show that localhost cannot be reached. That is expected: the approval is already given.");
            if (perms.Length > 0)
            {
                b.AppendLine();
                b.AppendLine("The permissions asked for: " + perms + ".");
                foreach (string line in UsedFor(scopes)) b.AppendLine("  " + line);
            }
            b.AppendLine();
            if (microsoft) b.AppendLine(Covers(id));
            else b.AppendLine("What the approval covers: users in your tenant can then sign in to that app with these permissions without being asked. The permissions are delegated: nobody can do more through the app than the roles of the own account allow. In Enterprise applications you can limit the app to named users with \"Assignment required\".");
            b.AppendLine();
            b.AppendLine("If you do not hold one of those roles all the time, activate it with PIM (Privileged Identity Management) first.");
            // Connect-MgGraph signs in with Microsoft Graph Command Line Tools: the line approves that app and no other.
            if (string.Equals(id, GraphClient.DefaultClientId, StringComparison.OrdinalIgnoreCase) && !IsAzure(scopes) && !IsVault(scopes))
            {
                b.AppendLine("Or approve it in PowerShell instead of the link:");
                b.AppendLine("  Install-Module Microsoft.Graph.Authentication -Scope CurrentUser   (only if the module is missing)");
                b.AppendLine("  " + PowerShell(tenant, scopes));
            }
            b.AppendLine();
            if (microsoft) b.AppendLine("You can see the approval in the Microsoft Entra admin center, under Enterprise applications, \"" + app + "\", Permissions, and remove it there.");
            else b.AppendLine("You can see the approval in the Microsoft Entra admin center, under Enterprise applications (search for the client ID), Permissions, and remove it there.");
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
