namespace TrackVice
{
    using System;
    using System.Globalization;

    // The codes of the Microsoft sign-in service (AADSTS) in one short sentence with the next step, and what the sign-in panel
    // of a window says about an error. A code is matched by its number, never by a word in the text: Microsoft's texts and
    // TrackVice's own both hold words such as "tenant" and "consent".
    public static class AadErrors
    {
        // The sentence and the next step for the codes SetupErrors.SignIn has no text of its own for, or null.
        public static string More(int code, string app)
        {
            switch (code)
            {
                case 50034: return "Microsoft does not know this account in the tenant. Check the name you typed, or sign in with an account of the tenant.";
                case 50053: return "The account is locked, or Microsoft blocked the address this PC signs in from. Wait a while and try again, or ask an administrator to look at the sign-in logs.";
                case 50055: return "The password of the account has expired. Change it in the browser and sign in again.";
                case 50057: return "The account is disabled. Sign in with another account, or ask an administrator to enable it.";
                case 50126: return "The user name or the password is wrong. Sign in again.";
                case 50072: case 50074: case 50078: return "The tenant asks for multifactor authentication. Sign in again and finish it in the browser.";
                case 50158: return "The tenant asks for one more check at another sign-in service, and it was not finished. Sign in again and finish every step in the browser.";
                case 50173: return "The password was changed or the sign-in was withdrawn. Sign in again.";
                case 53001: return "A Conditional Access policy of the tenant needs a domain-joined device for this sign-in, and this PC is not one. Sign in from a PC that is, or ask an administrator to change the policy.";
                case 53002: return "A Conditional Access policy of the tenant allows only approved apps, and " + app + " is not one of them. An administrator can allow it in the policy.";
                case 53004: return "The tenant wants the account checked before multifactor authentication is set up. Ask an administrator to look at the sign-in logs of the Microsoft Entra admin center.";
                case 530032: return "A security policy of the tenant blocked this sign-in. An administrator can find it in the sign-in logs of the Microsoft Entra admin center.";
                case 70008: case 700082: return "The sign-in was not used for a long time and has ended. Sign in again.";
                case 70043: return "Conditional Access asks for a new sign-in at set times. Sign in again.";
                case 90072: return "The account is not in this tenant. Sign in with an account of the tenant, or ask an administrator to invite this one as a guest.";
                case 90095: return "The app needs an administrator's approval in this tenant. Send an administrator the text of \"" + AdminConsent.CopyLabel + "\", and sign in again when it is approved.";
                case 500011: return "The tenant does not know the Microsoft service this sign-in is for. The usual reason is the wrong tenant: check the tenant in Settings, then sign in again.";
                case 900023: return "The tenant is neither a tenant ID nor a domain Microsoft knows. Check it in Settings, or clear it to use the tenant of the account you sign in with.";
                default: return null;
            }
        }

        // The codes that mean that the tenant named in Settings does not exist.
        public static bool TenantNotFound(int code)
        {
            return code == 90002 || code == 900023;
        }

        const string CodeEnd = "Microsoft's code: AADSTS";

        // What the sign-in panel shows for an error of a sign-in. message is a finished sentence (the browser sign-in) or
        // Microsoft's own text (the sign-in with a code). tenant is the one in Settings, or empty.
        public static string Panel(string message, string tenant, string clientId, string scopes)
        {
            string m = Readable(message);
            int code = SetupErrors.Aadsts(m);
            // A sign-in that was not finished in time names a code only as an example: it is not the reason.
            if (m.StartsWith("The sign-in was not finished in", StringComparison.Ordinal)) return m;
            if (code > 0)
            {
                if (TenantNotFound(code) && !string.IsNullOrEmpty((tenant ?? "").Trim()))
                    return "The tenant in Settings (" + Txt.Short(tenant.Trim(), 80) + ") was not found. Correct it, or clear it to sign in to the tenant of your account. " + CodeEnd + code.ToString(CultureInfo.InvariantCulture) + ".";
                if (m.IndexOf(CodeEnd, StringComparison.Ordinal) >= 0) return m;
                return BrowserErrors.Describe(null, m, SetupErrors.AppName(string.IsNullOrEmpty(clientId) ? GraphClient.DefaultClientId : clientId), SetupErrors.Permissions(scopes));
            }
            if (m.StartsWith("The code expired", StringComparison.Ordinal)) return "The code expired before the sign-in was finished. Try again: you get a new code.";
            if (m == "The sign-in was declined." || m == "The sign-in was cancelled in the browser.") return "The sign-in was cancelled or declined in the browser. Try again when you are ready.";
            if (m.StartsWith("Could not reach", StringComparison.Ordinal)) return "TrackVice could not reach Microsoft's sign-in service. Check the internet connection and any proxy.\n\n" + m;
            return m.Length == 0 ? "The sign-in failed." : m;
        }

        public const string DiagCopied = "Diagnostics copied: Microsoft's answer with its trace ID, for an administrator. They hold no token.";
        public const string NotReadable = "The sign-in failed, and the answer of Microsoft's sign-in service was not a text TrackVice can show. Try again. Copy diagnostics has the answer.";

        // The text of an answer that came as JSON: its description, never the JSON itself.
        public static string Readable(string message)
        {
            string m = (message ?? "").Trim();
            if (!m.StartsWith("{", StringComparison.Ordinal) && !m.StartsWith("[", StringComparison.Ordinal) && !m.StartsWith("<", StringComparison.Ordinal)) return m;
            try
            {
                System.Collections.Generic.Dictionary<string, object> r = ImeJson.Parse(m) as System.Collections.Generic.Dictionary<string, object>;
                string text = Http.Str(r, "error_description");
                if (!string.IsNullOrEmpty(text) && !text.TrimStart().StartsWith("{", StringComparison.Ordinal)) return text.Trim();
            }
            catch (Exception) { }
            return NotReadable;
        }

        // What Copy diagnostics of a failed sign-in holds: which app and tenant were asked, and Microsoft's whole answer with
        // its trace ID, correlation ID and time, which is what an administrator looks up in the sign-in logs. No token: an
        // answer to a failed sign-in holds none, and anything that looks like one is taken out.
        public static string Diagnostics(string message, string tenant, string clientId, string scopes, DateTime atUtc)
        {
            System.Text.StringBuilder b = new System.Text.StringBuilder();
            b.Append("TrackVice diagnostics, sign-in to Intune\r\n");
            b.Append("At: ").Append(atUtc.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)).Append(" UTC\r\n");
            b.Append("App: ").Append(SetupErrors.AppName(string.IsNullOrEmpty(clientId) ? GraphClient.DefaultClientId : clientId)).Append("\r\n");
            string t = (tenant ?? "").Trim();
            b.Append("Tenant asked for: ").Append(t.Length > 0 ? Txt.Short(t, 80) : "the tenant of the account").Append("\r\n");
            b.Append("Permissions asked for: ").Append(SetupErrors.Permissions(scopes)).Append("\r\n");
            int code = SetupErrors.Aadsts(message);
            if (code > 0) b.Append("Microsoft's code: AADSTS").Append(code.ToString(CultureInfo.InvariantCulture)).Append("\r\n");
            b.Append("Microsoft's answer: ").Append(MobileDiag.NoTokens(Txt.Short((message ?? "").Trim(), 1500)));
            return b.ToString();
        }

        // The same, with the way to an administrator's approval where that is what is missing.
        public static string PanelWithAdmin(string message, string tenant, string clientId, string scopes)
        {
            string text = Panel(message, tenant, clientId, scopes);
            if (!AdminConsent.Helps(message) || text.IndexOf("\"" + AdminConsent.CopyLabel + "\"", StringComparison.Ordinal) >= 0) return text;
            string how = "press \"" + AdminConsent.CopyLabel + "\", send it to an administrator of the tenant, and try again when it is approved.";
            // Not finished in time, or declined by the person: the approval is only one of the reasons.
            bool maybe = SetupErrors.Aadsts(message) == 65004 || text.StartsWith("The sign-in was not finished in", StringComparison.Ordinal);
            return text + "\n\n" + (maybe ? "If Microsoft asked for an administrator's approval: " + how : char.ToUpperInvariant(how[0]) + how.Substring(1));
        }
    }
}
