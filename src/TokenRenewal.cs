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
            string error = Http.Str(answer, "error");
            bool busy = status == 429 || status >= 500 || error == "temporarily_unavailable" || error == "server_error";
            if (busy)
            {
                TimeSpan wait = RetryAfter.Of(status, retryAfter, nowUtc) ?? NoTime;
                return new GraphWaitException("The Microsoft sign-in service is busy (HTTP " + status + "). TrackVice tries again later. You are still signed in.", status, nowUtc.Add(wait), wait);
            }
            return new GraphException("The sign-in has expired. Sign in again. (" + Reason(Http.Str(answer, "error_description") ?? error ?? "no token") + ")");
        }

        // True when only a new sign-in helps: the same refresh token gets the same answer every time.
        public static bool NeedsSignIn(Dictionary<string, object> answer)
        {
            string error = Http.Str(answer, "error");
            return error == "invalid_grant" || error == "interaction_required" || error == "login_required" || error == "consent_required";
        }

        // The common reasons in few words, with Microsoft's code to look up. Every other text stays as Microsoft wrote it.
        public static string Reason(string description)
        {
            string d = description ?? "";
            string[] known =
            {
                "AADSTS70043", "Conditional Access asks for a new sign-in at set times",
                "AADSTS700082", "it was not used for a long time",
                "AADSTS50173", "the password was changed or the sign-in was withdrawn",
                "AADSTS50076", "the tenant asks for multi-factor authentication",
                "AADSTS50079", "the tenant asks for multi-factor authentication"
            };
            for (int i = 0; i + 1 < known.Length; i += 2)
                if (d.StartsWith(known[i] + ":", StringComparison.OrdinalIgnoreCase)) return known[i] + ": " + known[i + 1];
            return d;
        }
    }
}
