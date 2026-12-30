namespace TrackVice
{
    using System;
    using System.Globalization;

    // What a refusal of Microsoft Graph means, by the address that was read: the permission the read needs and what the
    // account's role must be able to read. And the few answers that have a plain meaning of their own.
    public static class GraphClientErrors
    {
        // Part of an address, the permission that reads it, and what it holds. The first match counts, so the longer ones are first.
        static readonly string[] Reads =
        {
            "/mobileappintentandstates", "DeviceManagementManagedDevices.Read.All", "devices and apps",
            "/devicecompliancepolicystates", "DeviceManagementConfiguration.Read.All", "configuration",
            "/deviceconfigurationstates", "DeviceManagementConfiguration.Read.All", "configuration",
            "/devicemanagement/reports", "DeviceManagementConfiguration.Read.All", "configuration",
            "/devicemanagement/deviceconfigurations", "DeviceManagementConfiguration.Read.All", "configuration",
            "/devicemanagement/configurationpolicies", "DeviceManagementConfiguration.Read.All", "configuration",
            "/devicemanagement/assignmentfilters", "DeviceManagementConfiguration.Read.All", "filters",
            "/devicemanagement/devicemanagementscripts", "DeviceManagementScripts.Read.All", "scripts",
            "/devicemanagement/devicehealthscripts", "DeviceManagementScripts.Read.All", "remediations",
            "/devicemanagement/windowsautopilot", "DeviceManagementServiceConfig.Read.All", "Autopilot devices and profiles",
            "/devicemanagement/deviceenrollmentconfigurations", "DeviceManagementServiceConfig.Read.All", "enrollment settings",
            "/deviceappmanagement/", "DeviceManagementApps.Read.All", "apps",
            "/devicemanagement/manageddevices", "DeviceManagementManagedDevices.Read.All", "devices",
            "/devicemanagement/autopilotevents", "DeviceManagementManagedDevices.Read.All", "devices",
        };

        static int Find(string url)
        {
            string u = (url ?? "").ToLowerInvariant();
            int q = u.IndexOf('?');
            if (q >= 0) u = u.Substring(0, q);
            for (int i = 0; i + 2 < Reads.Length; i += 3) if (u.IndexOf(Reads[i], StringComparison.Ordinal) >= 0) return i;
            return -1;
        }

        // The permission an address needs, or null when it is not known here.
        public static string Permission(string url)
        {
            int i = Find(url);
            return i < 0 ? null : Reads[i + 1];
        }

        public const string Pim = "If you use PIM, activate the role first, then read again.";

        // The sentence for HTTP 403. scopes are the permissions the sign-in asked for (null when not known); said is Graph's own
        // message, shown only when it says something and is a sentence, never as JSON.
        public static string Denied(string url, string said, string scopes)
        {
            int i = Find(url);
            string words = Said(said);
            string tail = words == null ? "" : " (Microsoft said: " + words + ")";
            if (i < 0) return "Access denied (HTTP 403). This read needs a permission or a role that the sign-in or the account does not have." + tail;
            string permission = Reads[i + 1];
            bool lacks = (scopes != null && scopes.IndexOf(permission, StringComparison.OrdinalIgnoreCase) < 0)
                || (words != null && words.IndexOf("scope", StringComparison.OrdinalIgnoreCase) >= 0);
            if (lacks) return "Access denied (HTTP 403). This read needs the permission " + permission + ", and the sign-in does not have it. Sign in again to give it, or ask an administrator for consent." + tail;
            return "Access denied (HTTP 403). The account needs an Intune role that can read " + Reads[i + 2] + ", such as Read Only Operator, and the sign-in the permission " + permission + ". " + Pim + tail;
        }

        // Graph's message as a sentence, or null when it says nothing the status does not.
        static string Said(string message)
        {
            string m = GraphClient.Clean(message);
            if (string.IsNullOrEmpty(m) || GraphClient.IsGeneric(m) || m.Equals("Forbidden", StringComparison.OrdinalIgnoreCase)) return null;
            return GraphClient.Sentence(m);
        }

        // Intune's answer for a tenant that has no Intune: "Request not applicable to target tenant."
        public static bool IsNotForTenant(string message)
        {
            return (message ?? "").IndexOf("not applicable to target tenant", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public const string NotForTenant = "Intune does not serve this tenant: it has no active Intune licence, or this is not the customer's tenant. Check the tenant in Settings.";

        // How a wait begins, by the real status: a gateway that gave up is not a request to wait.
        public static string WaitWords(int status)
        {
            return status == 504 ? "Microsoft Graph did not answer in time" : "Microsoft Graph asked to wait";
        }

        // The time a wait ends, as a person reads it: the hour when it is today, with the day when it is not. A wait can be
        // as long as a day, and "at 14:32" alone would then be read as today.
        public static string At(DateTime local, DateTime nowLocal)
        {
            return local.ToString(local.Date == nowLocal.Date ? "HH:mm" : "d MMM HH:mm", CultureInfo.InvariantCulture);
        }

        public static string AtLocal(DateTime utc, DateTime nowUtc)
        {
            return At(utc.ToLocalTime(), nowUtc.ToLocalTime());
        }

        // The line of a list while Graph's wait runs: until when, that TrackVice reads again by itself, and the way to try sooner.
        public static string WaitLine(GraphWaitException w, string shared)
        {
            return WaitWords(w.Status) + " (HTTP " + w.Status.ToString(CultureInfo.InvariantCulture) + "). TrackVice reads again at " + AtLocal(w.RetryAfterUtc, DateTime.UtcNow)
                + ". Refresh tries now." + (shared == null ? "" : " " + shared);
        }

        public const string TooSoon = "Refresh was tried during Microsoft Graph's wait a moment ago. Try again in half a minute.";

        public const string SharedLimit = "This sign-in uses Microsoft Graph Command Line Tools, and Microsoft counts its requests together with those of every Graph PowerShell script in the tenant. An app registration of your own, set in Settings, has a limit of its own.";
    }

    // The last read that failed, for Copy diagnostics of the Autopilot list: what was asked, the real answer and Graph's own
    // words, without IDs, users or tokens.
    public static class GraphClientDiag
    {
        public static string Text(string what, Exception error, DateTime atUtc)
        {
            GraphException g = error as GraphException;
            System.Text.StringBuilder b = new System.Text.StringBuilder();
            b.Append("TrackVice diagnostics, ").Append(what).Append("\r\n");
            b.Append("At: ").Append(atUtc.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)).Append(" UTC\r\n");
            if (g != null && !string.IsNullOrEmpty(g.Request)) b.Append("Request: ").Append(MobileDiag.SafePath(g.Request)).Append("\r\n");
            if (g != null && g.Status > 0) b.Append("Answer: HTTP ").Append(g.Status.ToString(CultureInfo.InvariantCulture)).Append(string.IsNullOrEmpty(g.Code) ? "" : ", " + MobileDiag.SafeText(g.Code)).Append("\r\n");
            if (g != null && g.RetryAfter.HasValue) b.Append("Asked to wait: ").Append(((long)g.RetryAfter.Value.TotalSeconds).ToString(CultureInfo.InvariantCulture)).Append(" s\r\n");
            b.Append("Message: ").Append(MobileDiag.SafeText(error == null ? "" : error.Message)).Append("\r\n");
            if (g != null && !string.IsNullOrEmpty(g.Raw)) b.Append("Raw answer: ").Append(MobileDiag.SafeLong(g.Raw, 1000)).Append("\r\n");
            return b.ToString().TrimEnd('\r', '\n');
        }
    }
}
