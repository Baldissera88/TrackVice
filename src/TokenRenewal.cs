namespace TrackVice
{
    using System;
    using System.Collections.Generic;

    // What an answer of the sign-in service without a token means when a sign-in is renewed.
    public static class TokenRenewal
    {
        static readonly TimeSpan NoTime = TimeSpan.FromSeconds(60);

        // A service that is busy or down is asked again later (GraphWaitException): the sign-in is still good. Every other
        // answer, such as invalid_grant and interaction_required, needs a new sign-in.
        public static GraphException Problem(Dictionary<string, object> answer, int status, string retryAfter, DateTime nowUtc)
        {
            return Problem(answer, status, retryAfter, nowUtc, SetupErrors.AppName(GraphClient.DefaultClientId), "");
        }

        // app and perms: what the sign-in is with and the permissions it asks for, for the sentence.
        public static GraphException Problem(Dictionary<string, object> answer, int status, string retryAfter, DateTime nowUtc, string app, string perms)
        {
            string error = Http.Str(answer, "error");
            bool busy = status == 429 || status >= 500 || error == "temporarily_unavailable" || error == "server_error";
            if (busy)
            {
                TimeSpan wait = RetryAfter.ForGraph(status, retryAfter, nowUtc, 0) ?? NoTime;
                return new GraphWaitException("The Microsoft sign-in service is busy (HTTP " + status + "). TrackVice tries again later. You are still signed in.", status, nowUtc.Add(wait), wait);
            }
            string text = Http.Str(answer, "error_description");
            // A refusal that a new sign-in from the same place would meet again (a policy, an approval, the account) says what
            // it is and what to do. Only the reasons of Known end with a plain new sign-in.
            string why = IsKnown(text) ? null : SetupErrors.SignIn(error, text, app, perms);
            if (why != null) return new GraphException("Microsoft did not renew the sign-in. " + why);
            return new GraphException("The sign-in has expired. Sign in again. (" + Reason(text ?? error ?? "no token") + ")");
        }

        // True when only a new sign-in helps: the same refresh token gets the same answer every time.
        public static bool NeedsSignIn(Dictionary<string, object> answer)
        {
            string error = Http.Str(answer, "error");
            return error == "invalid_grant" || error == "interaction_required" || error == "login_required" || error == "consent_required"
                || error == "access_denied" || error == "invalid_client" || error == "unauthorized_client";
        }

        static readonly string[] Known =
        {
            "AADSTS70043", "Conditional Access asks for a new sign-in at set times",
            "AADSTS700082", "it was not used for a long time",
            "AADSTS70008", "it was not used for a long time",
            "AADSTS50173", "the password was changed or the sign-in was withdrawn",
            "AADSTS50076", "the tenant asks for multi-factor authentication",
            "AADSTS50079", "the tenant asks for multi-factor authentication",
            "AADSTS50078", "the tenant asks for multi-factor authentication"
        };

        static bool IsKnown(string description)
        {
            for (int i = 0; i < Known.Length; i += 2) if ((description ?? "").StartsWith(Known[i] + ":", StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        // The common reasons in few words, with Microsoft's code to look up. Of every other text the first line stays: the rest
        // is trace and correlation IDs.
        public static string Reason(string description)
        {
            string d = description ?? "";
            for (int i = 0; i + 1 < Known.Length; i += 2)
                if (d.StartsWith(Known[i] + ":", StringComparison.OrdinalIgnoreCase)) return Known[i] + ": " + Known[i + 1];
            return BrowserErrors.Line(d);
        }
    }
}
