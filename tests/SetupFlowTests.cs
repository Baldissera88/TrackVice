namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.Text;
    using System.Threading;

    // The first-time experience and Set up a customer: every error says what happened and what to do next, and a run
    // done twice or opened again after it stopped makes nothing twice.
    public static class SetupFlowTests
    {
        public static void Run()
        {
            SignInProblems();
            ForgetSignIn();
        }

        // A sign-in that failed: the card has Retry (the same sign-in again), never "press Retry" without one, and keeps
        // all that Microsoft's answer says to do.
        static void SignInProblems()
        {
            SetupProblem c = SetupErrorMap.ExplainSignIn(SetupErrorMap.SignInCancelled, "sign in to Intune");
            T.Eq("The sign-in was not finished.", c.What, "a cancelled sign-in says it was not finished");
            T.Check(c.Do.Contains(SetupErrorMap.SignInRetry) && c.Do.Contains("Nothing was changed"), "a cancelled sign-in says Retry signs in again and nothing changed: " + c.Do);
            T.Check(!c.SignInAgain, "a cancelled sign-in offers Retry, not a jump to the Sign in step");

            SetupProblem empty = SetupErrorMap.ExplainSignIn("", "sign in to Azure");
            T.Eq("The sign-in was not finished.", empty.What, "a sign-in stopped with no message is not finished");
            T.Check(!empty.Why.Contains("TrackVice waits") && empty.Why.Length > 0, "a sign-in stopped with no message does not show what the footer said while it waited");

            string consent = SetupErrors.SignIn("consent_required", "AADSTS65001: consent", "Microsoft Graph Command Line Tools", "DeviceManagementScripts.ReadWrite.All");
            SetupProblem p = SetupErrorMap.ExplainSignIn(consent, "sign in to Intune");
            T.Eq("Could not sign in to Intune.", p.What, "a refused sign-in says what could not be done");
            T.Check(p.Why.StartsWith("The tenant has not given consent", StringComparison.Ordinal), "the reason is the first sentence: " + p.Why);
            T.Check(p.Do.Contains(SetupNeeds.ConsentWho) || p.Do.Contains("can give it"), "who can give consent is kept: " + p.Do);
            T.Check(p.Do.EndsWith(SetupErrorMap.SignInRetry, StringComparison.Ordinal), "the advice ends with Retry: " + p.Do);
            T.Check(!p.Do.Contains("then press Retry. Nothing is made twice"), "no generic text about a step that makes things");
            // The old map lost the advice for this message.
            SetupProblem old = SetupErrorMap.Explain(new SetupException(consent), "sign in to Intune");
            T.Check(!old.Do.Contains("can give it"), "the step map is not the one for sign-ins (kept as it was)");

            SetupProblem timeout = SetupErrorMap.ExplainSignIn(BrowserErrors.TimedOut(15, ""), "sign in to Intune");
            T.Check(timeout.Why.Contains("15 minutes") && timeout.Do.Contains("code"), "a timeout keeps the code hint: " + timeout.Do);

            SetupProblem net = SetupErrorMap.ExplainSignIn("Could not reach login.microsoftonline.com: the name could not be resolved", "sign in to Azure");
            T.Check(net.Do.StartsWith("Check the internet connection", StringComparison.Ordinal) && net.Do.EndsWith(SetupErrorMap.SignInRetry, StringComparison.Ordinal), "no network: check the connection, then Retry: " + net.Do);

            SetupProblem wrong = SetupErrorMap.ExplainSignIn("The Azure sign-in went to the tenant 11111111-1111-1111-1111-111111111111, not to the customer's tenant 22222222-2222-2222-2222-222222222222. Sign in again with an account of the customer's tenant, or a guest account there.", "sign in to the customer's Azure");
            T.Check(wrong.Why.Contains("went to the tenant") && wrong.Do.Contains("account of the customer's tenant"), "a wrong tenant says which and what to do: " + wrong.Text);

            SetupProblem key = SetupErrorMap.ExplainSignIn("Bad token sig=abcdef1234567890", "sign in to Intune");
            T.Check(!key.Text.Contains("abcdef1234567890"), "a link signature in a sign-in error is masked");
        }

        sealed class TokenWeb : IWeb
        {
            public int Codes;
            public WebReply Send(WebCall c)
            {
                if (c.Url.EndsWith("/devicecode"))
                {
                    Codes++;
                    return new WebReply(200, "{\"device_code\":\"dc\",\"user_code\":\"ABC123\",\"verification_uri\":\"https://login.example/device\",\"interval\":0,\"expires_in\":60}");
                }
                string payload = Convert.ToBase64String(Encoding.UTF8.GetBytes("{\"upn\":\"anna@contoso.example\"}")).Replace('+', '-').Replace('/', '_').TrimEnd('=');
                return new WebReply(200, "{\"access_token\":\"h." + payload + ".x\",\"refresh_token\":\"rt\",\"expires_in\":3600}");
            }
        }

        // An Azure sign-in that went to the wrong tenant is forgotten, so Retry asks for an account again.
        static void ForgetSignIn()
        {
            SignIns.Clear();
            TokenWeb w = new TokenWeb();
            const string scope = "https://management.azure.com/user_impersonation";
            WebSignIn s = SignIns.Get(w, Arm.ClientId, "contoso.onmicrosoft.com", scope);
            s.Wait(s.Start(), new ManualResetEvent(false));
            T.Check(SignIns.Get(w, Arm.ClientId, "contoso.onmicrosoft.com", scope).SignedIn, "a sign-in is kept for its tenant");
            T.Check(SignIns.Forget(s), "Forget drops it");
            T.Check(!SignIns.Get(w, Arm.ClientId, "contoso.onmicrosoft.com", scope).SignedIn, "after Forget the next sign-in starts new");
            T.Check(!SignIns.Forget(null), "Forget of nothing does nothing");
            SignIns.Clear();
        }
    }
}
