namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;

    // 3.1.6: the advice for sign-in errors, the permissions a new sign-in keeps, and the renewal after a refusal.
    public static class V316IntuneSignInTests
    {
        const string App = "7c1d2e3f-4a5b-4c6d-8e7f-0a1b2c3d4e5f";
        const string Tenant = "00000000-0000-0000-0000-0000000000c1";
        const string Devices = "https://graph.microsoft.com/beta/deviceManagement/managedDevices";

        public static void Run()
        {
            Advice();
            Panel();
            Consent();
            Renewal();
            Scopes();
            RoleActivated();
            Wiring();
        }

        // The browser sign-in gives a finished sentence, the sign-in with a code Microsoft's own text: the panel says the same.
        static string Said(int code)
        {
            string raw = "AADSTS" + code + ": Some text about the tenant and consent that expired.\r\nTrace ID: 1";
            string finished = BrowserErrors.Describe("x", raw, SetupErrors.AppName(GraphClient.DefaultClientId), "DeviceManagementManagedDevices.Read.All");
            string a = AadErrors.Panel(finished, "contoso.com", "", GraphClient.Scope), b = AadErrors.Panel(raw, "contoso.com", "", GraphClient.Scope);
            T.Eq(a, b, "advice " + code + ": the same after a browser and a code");
            T.Check(a.Contains("AADSTS" + code) && !a.Contains("Trace ID") && !a.Contains("Some text"), "advice " + code + ": a sentence of its own with the code: " + a);
            return a;
        }

        static void Advice()
        {
            string[] want =
            {
                "53003", "Conditional Access", "53000", "compliant device", "53001", "domain-joined", "53002", "approved apps", "530032", "security policy",
                "50076", "multifactor", "50079", "multifactor", "50074", "multifactor", "50158", "one more check", "65001", "has not given consent", "90094", "has not given consent",
                "65004", "declined", "70043", "at set times", "500011", "wrong tenant", "700016", "does not know", "90072", "not in this tenant", "50020", "not a user of this tenant",
                "50034", "does not know this account", "50105", "not assigned", "50173", "password was changed", "700082", "long time", "50126", "password is wrong", "50057", "disabled",
            };
            for (int i = 0; i < want.Length; i += 2)
            {
                string s = Said(int.Parse(want[i]));
                T.Check(s.Contains(want[i + 1]), "advice " + want[i] + ": says " + want[i + 1] + ": " + s);
                T.Check(!s.Contains("tenant in Settings (") && !s.Contains("was not found") && !s.Contains("code expired"), "advice " + want[i] + ": not the line for an unknown tenant or an old code: " + s);
            }
            foreach (int n in new int[] { 90002, 900023 }) T.Check(Said(n).StartsWith("The tenant in Settings (contoso.com) was not found.", StringComparison.Ordinal), "advice " + n + ": the tenant in Settings");
            T.Check(!AadErrors.Panel("AADSTS90002: Tenant not found.", "", "", GraphClient.Scope).Contains("in Settings ("), "advice 90002: no tenant in Settings, so it is not blamed");
        }

        static void Panel()
        {
            string late = BrowserErrors.TimedOut(5, App);
            T.Eq(late, AadErrors.Panel(late, "", App, GraphClient.Scope), "panel: not finished in time stays as it is");
            string admin = AadErrors.PanelWithAdmin(late, "", App, GraphClient.Scope);
            T.Check(admin.StartsWith("The sign-in was not finished", StringComparison.Ordinal) && admin.Contains("If Microsoft asked for an administrator's approval"), "panel: the approval is only one of the reasons: " + admin);
            string declined = AadErrors.PanelWithAdmin("AADSTS65004: declined", "", "", GraphClient.Scope);
            T.Check(declined.StartsWith("The consent was declined", StringComparison.Ordinal) && !declined.Contains("has not approved this yet"), "panel: declined is not 'not approved yet'");
            T.Check(AadErrors.Panel("The code expired. Start again.", "", "", "").StartsWith("The code expired before", StringComparison.Ordinal), "panel: an old code");
            T.Check(AadErrors.Panel("Could not reach login.microsoftonline.com: x", "", "", "").Contains("proxy"), "panel: no connection");
            T.Eq("The answer names another tenant.", AadErrors.Panel("The answer names another tenant.", "contoso.com", "", ""), "panel: a word is no reason");
        }

        static void Consent()
        {
            string ms = AadErrors.PanelWithAdmin("AADSTS65001: x", "", "", GraphClient.Scope), own = AadErrors.PanelWithAdmin("AADSTS65001: x", "", App, GraphClient.Scope);
            T.Check(ms.Contains("Copy message to admin") && !ms.Contains("Grant admin consent"), "consent: Microsoft's app is approved with the link: " + ms);
            T.Eq(ms.IndexOf("Copy message to admin", StringComparison.Ordinal), ms.LastIndexOf("Copy message to admin", StringComparison.Ordinal), "consent: said once");
            T.Check(own.Contains("Grant admin consent"), "consent: an app registration of one's own keeps the way in Entra");
        }

        static Dictionary<string, object> Answer(string error, string text)
        {
            return SetupJson.Obj("error", error, "error_description", text);
        }

        static void Renewal()
        {
            string m = TokenRenewal.Problem(Answer("invalid_grant", "AADSTS53003: Access has been blocked.\r\nTrace ID: 9\r\nCorrelation ID: 8"), 400, null, DateTime.UtcNow).Message;
            T.Check(m.StartsWith("Microsoft did not renew the sign-in. A Conditional Access policy", StringComparison.Ordinal) && !m.Contains("Trace ID") && !m.Contains("Sign in again"), "renewal: a policy is named, without Microsoft's IDs: " + m);
            foreach (string e in new string[] { "access_denied", "invalid_client", "unauthorized_client" }) T.Check(TokenRenewal.NeedsSignIn(Answer(e, "")), "renewal: " + e + " is remembered");
            GraphWaitException w = TokenRenewal.Problem(new Dictionary<string, object>(), 503, "900", DateTime.UtcNow) as GraphWaitException;
            T.Check(w != null && w.RetryAfter == TimeSpan.FromMinutes(15), "renewal: a wait of the sign-in service is kept as given");
        }

        static KeptSignIn Kept(string tenant, string client, string scopes)
        {
            MemorySecrets secrets = new MemorySecrets();
            MemorySettingStore settings = new MemorySettingStore();
            secrets.Save("GraphToken|Contoso", "r");
            settings.Set("GraphScopes|Contoso", scopes);
            settings.Set("GraphTenantOf|Contoso", tenant);
            settings.Set("GraphClient|Contoso", client);
            return KeptSignIn.Load(secrets, settings, "Contoso");
        }

        static void Scopes()
        {
            string mobile = MobileConsent.ScopesWith(GraphClient.Scope);
            string next = SignInScopes.Union(GraphClient.Scope + " " + GraphClient.ScriptScope, SignInScopes.Held(Kept(Tenant, null, mobile), Tenant, null));
            GraphClient g = GraphClient.Resume(null, Tenant, next, "r", null);
            T.Check(g.CanReadMobile && g.CanReadScripts, "scopes: a new sign-in asks for what the kept one had too: " + next);
            T.Eq(4, next.Split(' ').Length, "scopes: each permission once");
            T.Eq("", SignInScopes.Held(Kept(Tenant, null, mobile), "00000000-0000-0000-0000-0000000000c2", null), "scopes: another tenant gives nothing");
            T.Eq("", SignInScopes.Held(Kept(Tenant, null, mobile), Tenant, App), "scopes: another app gives nothing");
            T.Eq("", SignInScopes.Held(null, Tenant, null), "scopes: nothing kept");
            T.Eq(GraphClient.Scope, SignInScopes.Held(Kept(Tenant, null, GraphClient.Scope + " https://graph.microsoft.com/Group.ReadWrite.All https://management.azure.com/x.Read.All evil"), Tenant, null), "scopes: only read permissions of Graph are taken from the setting");
        }

        // A role activated in PIM is in the next access token: after a refusal the next read gets one.
        static void RoleActivated()
        {
            DateTime now = new DateTime(2026, 12, 29, 9, 0, 0, DateTimeKind.Utc);
            GraphClient g = GraphClient.Resume(null, null, null, "refresh", "ada@contoso.com");
            g.Gate.Clock = delegate { return now; };
            int renewed = 0;
            bool busy = false;
            g.SendForm = delegate (string url, string form, out int st, out string ra)
            {
                ra = null;
                if (busy) { st = 503; return new Dictionary<string, object>(); }
                renewed++;
                st = 200;
                return SetupJson.Obj("access_token", "t" + renewed);
            };
            g.Send = delegate (string url, string token, out int st, out string ra)
            {
                ra = null;
                st = token == "t1" ? 403 : 200;
                return st == 403 ? SetupJson.Obj("error", SetupJson.Obj("code", "Forbidden", "message", "x")) : new Dictionary<string, object>();
            };
            T.Check(Refused(g), "role: refused with the first token");
            T.Check(Refused(g) && renewed == 1, "role: within a minute the token is not renewed again");
            now = now.AddMinutes(1);
            busy = true;
            T.Check(Refused(g), "role: a busy sign-in service does not end the sign-in");
            busy = false;
            now = now.AddMinutes(2);
            T.Check(!Refused(g) && renewed == 2, "role: the next read has a new token and works");
            now = now.AddHours(0.5);
            T.Check(!Refused(g) && renewed == 2, "role: after a good read the token is used as before");

            // The person presses Refresh: no waiting for the minutes in between.
            now = now.AddHours(1);
            renewed = 0;
            g = GraphClient.Resume(null, null, null, "refresh", null);
            g.Gate.Clock = delegate { return now; };
            g.SendForm = delegate (string url, string form, out int st, out string ra) { ra = null; st = 200; renewed++; return SetupJson.Obj("access_token", "t1"); };
            g.Send = delegate (string url, string token, out int st, out string ra) { ra = null; st = 403; return new Dictionary<string, object>(); };
            for (int i = 0; i < 60; i++) { Refused(g); now = now.AddMinutes(1); }
            T.Check(renewed > 4 && renewed < 14, "role: while the refusals go on it is renewed less often: " + renewed + " times in an hour");
            int before = renewed;
            Refused(g);
            now = now.AddSeconds(31);
            g.TryNow();
            Refused(g);
            T.Check(renewed > before, "role: Refresh renews at once");
        }

        static bool Refused(GraphClient g)
        {
            try { g.Get(Devices); return false; }
            catch (GraphException) { return true; }
        }

        static void Wiring()
        {
            string main = File.ReadAllText(Path.Combine("src", "Ui.MainForm.cs")), dialog = File.ReadAllText(Path.Combine("src", "Ui.Remote.cs")), names = File.ReadAllText(Path.Combine("src", "Ui.Names.cs"));
            T.Check(main.Contains("intuneCatalog == null && graph != null && graph.SignedIn && graph.ExpiredText == null) intuneCatalog = IntuneStatusUi.For(graph);"), "kept: Autopilot in Intune uses the sign-in that is there");
            T.Check(main.Contains("if (d.Graph != null && d.Graph.SignedIn) { intuneCatalog = d.Catalog; graph = d.Graph; KeepSignIn(graph); }"), "cancel: only a sign-in that worked is taken");
            T.Check(dialog.Contains("GraphClient g = NewClient();\n            g.AskAccount = anotherAccount;\n            signing = g;") && !dialog.Contains("Graph = NewClient()"), "cancel: a sign-in under way does not take the place of the one in use");
            T.Check(dialog.Contains("SignInScopes.Held(KeptSignIn.Load("), "scopes: the window asks for what is kept");
            T.Check(names.Contains("if (d.Graph != null && d.Graph.SignedIn)") && !names.Contains("graph = null;\n                using (RemoteDialog"), "cancel: Names from Intune keeps the sign-in too");
        }
    }
}
