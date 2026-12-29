namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;

    // 3.1.3: a sign-in that Microsoft will not renew.
    public static class V313ExpiredTests
    {
        const string Frequency = "AADSTS70043: The refresh token has expired or is invalid due to sign-in frequency checks by conditional access. Trace ID: 1";

        static Dictionary<string, object> Answer(string error, string text)
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["error"] = error;
            d["error_description"] = text;
            return d;
        }

        public static void Run()
        {
            string m = TokenRenewal.Problem(Answer("invalid_grant", Frequency), 400, null, DateTime.UtcNow).Message;
            T.Eq("The sign-in has expired. Sign in again. (AADSTS70043: Conditional Access asks for a new sign-in at set times)", m, "expired: short reason with the code");
            T.Check(TokenRenewal.Problem(Answer("invalid_grant", "AADSTS65001: No consent."), 400, null, DateTime.UtcNow).Message.Contains("has not given consent"), "expired: a missing consent says so");
            T.Eq("The sign-in has expired. Sign in again. (AADSTS99999: Something new.)", TokenRenewal.Problem(Answer("invalid_grant", "AADSTS99999: Something new.\r\nTrace ID: 1"), 400, null, DateTime.UtcNow).Message, "expired: other reasons stay in Microsoft's words");
            T.Check(!TokenRenewal.NeedsSignIn(Answer("temporarily_unavailable", "")) && !TokenRenewal.NeedsSignIn(new Dictionary<string, object>()), "expired: a busy service or an empty answer is not the end");
            Client("invalid_grant", 400, 1, true);
            Client("temporarily_unavailable", 503, 2, false);
            Page();
            string shell = File.ReadAllText(Path.Combine("src", "Ui.Shell.cs"));
            T.Check(shell.Contains("Customer.SizeChanged += delegate { Place(); };") && shell.Contains("Range.SizeChanged += delegate { Place(); };"), "top bar: placed again when a button gets wider");
            string dialog = File.ReadAllText(Path.Combine("src", "Ui.MobileDialog.cs"));
            T.Check(dialog.Contains("|| graph.ExpiredText != null) MobileSignInDialog();") && dialog.Contains("MobileConsent.Missing(GraphClient.Scope)"), "Sign in again: a new sign-in with every permission of the page");
        }

        // Two reads with a refresh token only: how often the sign-in service is asked, and whether the sign-in counts as ended.
        static void Client(string error, int code, int asked, bool ended)
        {
            GraphClient g = GraphClient.Resume(null, null, null, "refresh", "ada@contoso.com");
            int calls = 0;
            g.SendForm = delegate (string url, string form, out int st, out string ra) { calls++; st = code; ra = null; return Answer(error, Frequency); };
            for (int i = 0; i < 2; i++)
            {
                try { g.Get("https://graph.microsoft.com/beta/deviceManagement/managedDevices"); T.Check(false, "expired: the read fails"); }
                catch (GraphException) { }
            }
            T.Eq(asked, calls, "expired: times the service was asked after " + error);
            T.Eq(ended, g.ExpiredText != null, "expired: ended after " + error);
            // The refusal was for where the PC was: a later try that works takes the note away.
            g.ExpiredRetryMs = 0;
            g.SendForm = delegate (string url, string form, out int st, out string ra) { st = 200; ra = null; Dictionary<string, object> d = new Dictionary<string, object>(); d["access_token"] = "new"; return d; };
            g.Send = delegate (string url, string token, out int st, out string ra) { st = 200; ra = null; return new Dictionary<string, object>(); };
            g.Get("https://graph.microsoft.com/beta/deviceManagement/managedDevices");
            T.Check(g.ExpiredText == null, "expired: good again after a renewal that works");
        }

        static void Page()
        {
            MobileViewModel m = new MobileViewModel(new MobileVerdicts());
            m.ExpiredText = "The sign-in has expired. Sign in again. (x)";
            MobileStateCard c = m.Card();
            T.Check(c != null && c.Kind == MobilePageKind.Expired && c.Buttons.Count == 1 && c.Buttons[0] == MobileButtons.SignInAgain, "expired: the card has Sign in again");
            MobileList l = new MobileList();
            MobileDevice d = new MobileDevice();
            d.Id = "a"; d.Name = "CON-IPH-0001";
            l.Devices.Add(d);
            m.SetList(l, DateTime.UtcNow);
            T.Eq(MobilePageKind.Ready, m.Kind, "expired: phones already read stay");
        }
    }
}
