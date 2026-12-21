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
            return new GraphException("The sign-in has expired. Sign in again. (" + (Http.Str(answer, "error_description") ?? error ?? "no token") + ")");
        }
    }
}
