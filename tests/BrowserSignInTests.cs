namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Net.Sockets;
    using System.Text;
    using System.Threading;

    public static class BrowserSignInTests
    {
        // RFC 7636, appendix B.
        const string RfcVerifier = "dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk";
        const string RfcChallenge = "E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM";
        const string Client = "6b0f2a1c-3d4e-4f50-8a6b-7c8d9e0f1a2b";
        const string Tenant = "contoso.onmicrosoft.com";
        const string Scope = "https://graph.microsoft.com/DeviceManagementScripts.ReadWrite.All";

        sealed class FakeWeb : IWeb
        {
            public readonly List<WebCall> Calls = new List<WebCall>();
            public string TokenAnswer;

            public WebReply Send(WebCall c)
            {
                Calls.Add(c);
                string body = c.Body == null ? "" : Encoding.UTF8.GetString(c.Body);
                if (c.Url.EndsWith("/devicecode"))
                    return new WebReply(200, "{\"device_code\":\"dc\",\"user_code\":\"ABC123\",\"verification_uri\":\"https://microsoft.com/devicelogin\",\"interval\":0,\"expires_in\":60}");
                if (body.Contains("grant_type=authorization_code") && TokenAnswer != null) return new WebReply(400, TokenAnswer);
                string payload = Convert.ToBase64String(Encoding.UTF8.GetBytes("{\"upn\":\"anna@contoso.example\"}")).Replace('+', '-').Replace('/', '_').TrimEnd('=');
                return new WebReply(200, "{\"access_token\":\"h." + payload + ".x\",\"refresh_token\":\"rt1\",\"expires_in\":3600}");
            }

            public WebCall Last(string part)
            {
                for (int i = Calls.Count - 1; i >= 0; i--) if (Encoding.UTF8.GetString(Calls[i].Body ?? new byte[0]).Contains(part)) return Calls[i];
                return null;
            }
        }

        public static void Run()
        {
            Pkce();
            Url();
            Parsing();
            Page();
            Errors();
            Method();
            PolicyFiles();
            Flow();
            Fallbacks();
        }

        static void Pkce()
        {
            T.Eq(RfcChallenge, TrackVice.Pkce.Challenge(RfcVerifier), "pkce: the RFC 7636 test vector");
            T.Check(TrackVice.Pkce.ValidVerifier(RfcVerifier), "pkce: the vector is a valid verifier");
            string v = TrackVice.Pkce.NewVerifier();
            T.Check(TrackVice.Pkce.ValidVerifier(v) && v.Length == 43, "pkce: a new verifier is 43 allowed characters");
            T.Check(v != TrackVice.Pkce.NewVerifier(), "pkce: two verifiers differ");
            T.Check(!TrackVice.Pkce.ValidVerifier("short") && !TrackVice.Pkce.ValidVerifier(new string('a', 129)) && !TrackVice.Pkce.ValidVerifier(new string('a', 42) + "+"), "pkce: bad verifiers are refused");
            T.Check(TrackVice.Pkce.Challenge(v).IndexOfAny(new char[] { '+', '/', '=' }) < 0, "pkce: the challenge is base64url without padding");
        }

        static BrowserRequest Req()
        {
            BrowserRequest r = new BrowserRequest();
            r.Tenant = Tenant;
            r.ClientId = Client;
            r.Scopes = Scope + " offline_access";
            r.RedirectUri = "http://localhost:50123/";
            r.State = "st-1_x";
            r.CodeChallenge = RfcChallenge;
            return r;
        }

        static void Url()
        {
            string u = AuthorizeUrl.Build(Req());
            T.Eq("https://login.microsoftonline.com/contoso.onmicrosoft.com/oauth2/v2.0/authorize?client_id=" + Client
                + "&response_type=code&redirect_uri=http%3A%2F%2Flocalhost%3A50123%2F&response_mode=query"
                + "&scope=https%3A%2F%2Fgraph.microsoft.com%2FDeviceManagementScripts.ReadWrite.All%20offline_access"
                + "&state=st-1_x&code_challenge=" + RfcChallenge + "&code_challenge_method=S256", u, "url: the whole address");
            T.Check(!u.Contains("prompt=") && !u.Contains("login_hint") && !u.Contains("nonce"), "url: no prompt, hint or nonce by default, so single sign-on can happen");
            BrowserRequest r = Req();
            r.LoginHint = "o'brien+x@contoso.example";
            r.SelectAccount = true;
            r.Scopes = "openid " + r.Scopes;
            r.Nonce = "n1";
            r.DomainHint = "contoso.com";
            u = AuthorizeUrl.Build(r);
            T.Check(u.Contains("&login_hint=o%27brien%2Bx%40contoso.example"), "url: the hint is escaped");
            T.Check(u.EndsWith("&prompt=select_account"), "url: another account asks which");
            T.Check(u.Contains("&nonce=n1") && u.Contains("&domain_hint=contoso.com"), "url: nonce with openid, and the domain hint");
            r = Req();
            r.LoginHint = "bad hint@x&prompt=none";
            T.Check(!AuthorizeUrl.Build(r).Contains("login_hint"), "url: a hint with spaces or & is left out");
            r.Tenant = "a b/../c";
            T.Check(AuthorizeUrl.Build(r).StartsWith("https://login.microsoftonline.com/a%20b%2F..%2Fc/oauth2/v2.0/authorize?"), "url: the tenant is escaped");
            T.Check(LaunchGuard.IsWebLink(AuthorizeUrl.Build(Req())), "url: LaunchGuard opens it");
            T.Eq("grant_type=authorization_code&client_id=" + Client + "&code=a%2Bb&redirect_uri=http%3A%2F%2Flocalhost%3A1%2F&code_verifier=" + RfcVerifier + "&scope=s%20offline_access",
                AuthorizeUrl.TokenForm(Client, "a+b", "http://localhost:1/", RfcVerifier, "s offline_access"), "url: the token form");
        }

        static void Parsing()
        {
            LoopbackAnswer a = Loopback.Parse("GET /?code=abc%2Bdef&state=S1&session_state=zz HTTP/1.1", "S1");
            T.Check(a.Kind == LoopbackKind.Answer && a.Code == "abc+def" && a.Error == null, "parse: a code");
            a = Loopback.Parse("GET /?error=access_denied&error_description=AADSTS65004%3A+User+declined.&state=S1 HTTP/1.1", "S1");
            T.Check(a.Kind == LoopbackKind.Answer && a.Error == "access_denied" && a.ErrorDescription == "AADSTS65004: User declined.", "parse: an error with its text");
            T.Eq(LoopbackKind.BadState, Loopback.Parse("GET /?code=abc&state=OTHER HTTP/1.1", "S1").Kind, "parse: another state fails");
            T.Eq(LoopbackKind.BadState, Loopback.Parse("GET /?code=abc HTTP/1.1", "S1").Kind, "parse: no state fails");
            T.Eq(LoopbackKind.BadState, Loopback.Parse("GET /?error=x&state= HTTP/1.1", "S1").Kind, "parse: an empty state fails");
            foreach (string junk in new string[] { "GET /favicon.ico HTTP/1.1", "GET / HTTP/1.1", "GET /? HTTP/1.1", "GET /?foo=1 HTTP/1.1", "POST /?code=a&state=S1 HTTP/1.1",
                "GET /x?code=a&state=S1 HTTP/1.1", "GET /?code=a&state=S1", "GET /?code=a&state=S1 FTP/1.0", "GET ?code=a&state=S1 HTTP/1.1", "", null,
                "GET /?code=a&code=b&state=S1 HTTP/1.1", "GET http://x/?code=a&state=S1 HTTP/1.1", "GET /?code=&state=S1 HTTP/1.1" })
                T.Eq(LoopbackKind.Ignore, Loopback.Parse(junk, "S1").Kind, "parse: ignored: " + (junk ?? "null"));
            T.Eq(LoopbackKind.Ignore, Loopback.Parse("GET /?code=" + new string('a', Loopback.MaxValue + 1) + "&state=S1 HTTP/1.1", "S1").Kind, "parse: a value that is too long is ignored");
            T.Eq(LoopbackKind.Ignore, Loopback.Parse("GET /?x=" + new string('a', Loopback.MaxTarget) + " HTTP/1.1", "S1").Kind, "parse: a line that is too long is ignored");
            T.Eq("GET / HTTP/1.1", Loopback.FirstLine("GET / HTTP/1.1\r\nHost: x\r\n\r\n"), "parse: the first line");
            T.Check(Loopback.FirstLine("GET / HTTP/1.1") == null, "parse: no line end, no line");
        }

        static void Page()
        {
            string ok = BrowserPage.Html("TrackVice", true, null);
            T.Check(ok.Contains("Signed in.") && ok.Contains("You can close this tab and go back to TrackVice."), "page: the answer");
            T.Check(ok.Contains("Content-Security-Policy") && ok.Contains("default-src 'none'"), "page: a policy in the page");
            T.Check(!ok.Contains("<script") && !ok.Contains("http://") && !ok.Contains("https://") && !ok.Contains("src="), "page: no script and nothing from outside");
            string bad = BrowserPage.Html("Track<Vice>", false, "<script>alert(1)</script> & \"x\" 'y'");
            T.Check(!bad.Contains("<script>") && bad.Contains("&lt;script&gt;alert(1)&lt;/script&gt; &amp; &quot;x&quot; &#39;y&#39;"), "page: the text is escaped");
            T.Check(bad.Contains("Track&lt;Vice&gt;") && !bad.Contains("Track<Vice>"), "page: the app name is escaped");
            T.Check(BrowserPage.Html("TrackVice", false, new string('x', 2000)).Length < 2800, "page: a long text is cut");
            string resp = Encoding.UTF8.GetString(BrowserPage.Response(200, ok));
            T.Check(resp.StartsWith("HTTP/1.1 200 OK\r\n") && resp.Contains("Content-Security-Policy: ") && resp.Contains("Cache-Control: no-store") && resp.Contains("Content-Length: " + Encoding.UTF8.GetByteCount(ok)), "page: the headers");
        }

        static void Errors()
        {
            string app = "Microsoft Graph Command Line Tools";
            string e = BrowserErrors.Describe("invalid_request", "AADSTS50011: The redirect URI 'http://localhost:5/' does not match.\r\nTrace ID: 1", app, "X.Read");
            T.Check(e.Contains("redirect URI http://localhost") && e.Contains("with a code") && !e.Contains("Trace ID"), "errors: 50011 says the redirect URI is missing: " + e);
            T.Check(BrowserErrors.Describe("consent_required", "AADSTS65001: no consent", app, "X.Read").Contains("has not given consent"), "errors: 65001 asks an administrator");
            T.Check(BrowserErrors.Describe("access_denied", "AADSTS53003: blocked by Conditional Access", app, "").Contains("Conditional Access"), "errors: 53003 is Conditional Access");
            T.Check(BrowserErrors.Describe("interaction_required", "AADSTS50076: MFA", app, "").Contains("multifactor") && BrowserErrors.Describe("x", "AADSTS50079: MFA", app, "").Contains("Finish it in the browser"), "errors: 50076 and 50079 say to finish MFA");
            T.Check(BrowserErrors.Describe("unauthorized_client", "AADSTS700016: not found", "the app registration 1", "").Contains("does not know"), "errors: 700016 says the app is not in the tenant");
            T.Eq("The sign-in was cancelled in the browser.", BrowserErrors.Describe("access_denied", "The user cancelled.", app, ""), "errors: access_denied is a cancel");
            T.Eq("Something odd.", BrowserErrors.Describe("x", "Something odd.\nTrace ID: 3", app, ""), "errors: another text keeps its first line");
            T.Eq("The sign-in failed.", BrowserErrors.Describe(null, null, app, ""), "errors: nothing known");
            T.Check(BrowserErrors.IsRedirectMismatch("x", "AADSTS50011: ...") && !BrowserErrors.IsRedirectMismatch("x", "AADSTS65001"), "errors: the redirect mismatch is found");
            T.Check(!BrowserErrors.TimedOut(3, GraphClient.DefaultClientId).Contains("AADSTS50011"), "errors: timeout of a Microsoft app");
            T.Check(BrowserErrors.TimedOut(3, Client).Contains("AADSTS50011") && BrowserErrors.TimedOut(3, Client).Contains("http://localhost") && BrowserErrors.TimedOut(3, Client).Contains("sign in with a code"), "errors: timeout of an own app names the missing redirect and offers the code");
        }

        static void Method()
        {
            T.Eq("Browser", SignInMethod.Normalize(" browser "), "method: any case");
            T.Eq("DeviceCode", SignInMethod.Normalize("DEVICECODE"), "method: device code");
            T.Check(SignInMethod.Normalize("Code") == null && SignInMethod.Normalize("") == null && SignInMethod.Normalize(null) == null, "method: anything else is nothing");
            T.Eq("Browser", SignInMethod.Resolve(null, null), "method: the browser is the default");
            T.Eq("DeviceCode", SignInMethod.Resolve(null, "DeviceCode"), "method: the user's choice");
            T.Eq("Browser", SignInMethod.Resolve("Browser", "DeviceCode"), "method: the policy wins over the user");
            T.Eq("DeviceCode", SignInMethod.Resolve("DeviceCode", "Browser"), "method: the policy wins both ways");
            T.Eq("DeviceCode", SignInMethod.Resolve("junk", "DeviceCode"), "method: a bad policy value is not used");
            MemoryRegistry reg = new MemoryRegistry();
            T.Check(SignInMethod.FromPolicy(reg) == null, "method: no policy");
            reg.Sz(SignInMethod.PolicyKey, SignInMethod.PolicyValue, "DeviceCode");
            T.Eq("DeviceCode", SignInMethod.FromPolicy(reg), "method: the policy is read under HKLM\\SOFTWARE\\Policies\\TrackVice");
            reg.Sz(SignInMethod.PolicyKey, SignInMethod.PolicyValue, "browser");
            T.Eq("Browser", SignInMethod.FromPolicy(reg), "method: the policy in any case");
            reg.Sz(SignInMethod.PolicyKey, SignInMethod.PolicyValue, "Pigeon");
            T.Check(SignInMethod.FromPolicy(reg) == null, "method: a policy value that is not known is none");
            T.Eq(@"HKLM\SOFTWARE\Policies\TrackVice", SignInMethod.PolicyKey, "method: the policy key");

            Func<string> oldReader = SignInMethod.PolicyReader;
            ISettingStore oldStore = SignInMethod.Store;
            try
            {
                MemorySettingStore st = new MemorySettingStore();
                SignInMethod.Store = st;
                SignInMethod.PolicyReader = delegate { return null; };
                T.Eq("Browser", SignInMethod.Current, "method: current default");
                SignInMethod.SetUser("DeviceCode");
                T.Eq("DeviceCode", st.Get("SignInMethod"), "method: the choice is saved");
                T.Eq("DeviceCode", SignInMethod.Current, "method: current is the choice");
                SignInMethod.SetUser("Browser");
                T.Check(st.Get("SignInMethod") == null, "method: the default is not saved");
                SignInMethod.SetUser("DeviceCode");
                SignInMethod.PolicyReader = delegate { return "Browser"; };
                T.Check(SignInMethod.Locked && SignInMethod.Current == "Browser", "method: the policy locks it");
                SignInMethod.PolicyReader = delegate { throw new InvalidOperationException("no"); };
                T.Check(!SignInMethod.Locked && SignInMethod.Current == "DeviceCode", "method: a failing reader means no policy");
                SignInMethod.PolicyReader = delegate { return null; };
                SignInMethod.SetUser("Browser");
                T.Check(SignInMethod.UseBrowser(null) && SignInMethod.UseBrowser("LOGIN.MICROSOFTONLINE.COM"), "method: the browser is used for the public login");
                T.Check(!SignInMethod.UseBrowser("login.microsoftonline.us") && !SignInMethod.UseBrowser("login.partner.microsoftonline.cn"), "method: another cloud keeps the code");
                SignInMethod.SetUser("DeviceCode");
                T.Check(!SignInMethod.UseBrowser(null), "method: the code when chosen");
            }
            finally { SignInMethod.PolicyReader = oldReader; SignInMethod.Store = oldStore; }
        }

        static void PolicyFiles()
        {
            string admx = "policy/TrackVice.admx", adml = "policy/en-US/TrackVice.adml";
            if (!File.Exists(admx) || !File.Exists(adml)) { T.Check(false, "policy files: the ADMX and ADML are in policy/"); return; }
            string x = File.ReadAllText(admx), l = File.ReadAllText(adml);
            T.Check(x.Contains("key=\"Software\\Policies\\TrackVice\"") && x.Contains("valueName=\"" + SignInMethod.PolicyValue + "\""), "policy files: the ADMX sets the value the program reads");
            T.Check(x.Contains("<string>" + SignInMethod.Browser + "</string>") && x.Contains("<string>" + SignInMethod.DeviceCode + "</string>"), "policy files: the two values");
            T.Check(x.Contains("SUPPORTED_TrackVice_2_3"), "policy files: supported on 2.3.0");
            System.Xml.XmlDocument doc = new System.Xml.XmlDocument();
            doc.LoadXml(l);
            int missing = 0;
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(x, "\\$\\(string\\.([A-Za-z0-9_]+)\\)"))
                if (l.IndexOf("<string id=\"" + m.Groups[1].Value + "\"", StringComparison.Ordinal) < 0) missing++;
            T.Eq(0, missing, "policy files: every string of the ADMX is in the ADML");
            T.Check(l.Contains("<presentation id=\"SignInMethod\">") && l.Contains("refId=\"SignInMethod\""), "policy files: the presentation");
        }

        // ---------- the whole flow, with a browser that is a small program ----------

        static string Param(string url, string name)
        {
            int q = url.IndexOf('?');
            foreach (string pair in url.Substring(q + 1).Split('&'))
            {
                int eq = pair.IndexOf('=');
                if (pair.Substring(0, eq) == name) return TrackVice.Pkce.Unescape(pair.Substring(eq + 1));
            }
            return null;
        }

        static string Fetch(string redirect, string pathAndQuery)
        {
            Uri u = new Uri(redirect);
            using (TcpClient c = new TcpClient())
            {
                c.Connect("127.0.0.1", u.Port);
                c.ReceiveTimeout = 5000;
                byte[] req = Encoding.ASCII.GetBytes("GET " + pathAndQuery + " HTTP/1.1\r\nHost: localhost:" + u.Port + "\r\n\r\n");
                c.GetStream().Write(req, 0, req.Length);
                StringBuilder b = new StringBuilder();
                byte[] buf = new byte[4096];
                int n;
                try { while ((n = c.GetStream().Read(buf, 0, buf.Length)) > 0) b.Append(Encoding.UTF8.GetString(buf, 0, n)); }
                catch (IOException) { }
                return b.ToString();
            }
        }

        // The browser: it takes the address and, after a moment, sends what the callback does.
        static Func<string, bool> Browser(Func<string, string, string> targets, List<string> opened, List<string> answers)
        {
            return delegate (string url)
            {
                if (opened != null) opened.Add(url);
                string redirect = Param(url, "redirect_uri"), state = Param(url, "state");
                Thread th = new Thread(delegate ()
                {
                    try
                    {
                        Thread.Sleep(60);
                        // The icon of the page first: it is not the answer.
                        string junk = Fetch(redirect, "/favicon.ico");
                        if (answers != null) answers.Add(junk);
                        string t = targets(redirect, state);
                        if (t != null) { string r = Fetch(redirect, t); if (answers != null) answers.Add(r); }
                    }
                    catch (Exception) { }
                });
                th.IsBackground = true;
                th.Start();
                return true;
            };
        }

        static void Flow()
        {
            Func<string, bool> oldOpener = BrowserLogin.Opener;
            Func<string> oldReader = SignInMethod.PolicyReader;
            ISettingStore oldStore = SignInMethod.Store;
            int oldTimeout = BrowserLogin.DefaultTimeoutSeconds;
            SignInHints.Clear();
            try
            {
                SignInMethod.Store = new MemorySettingStore();
                SignInMethod.PolicyReader = delegate { return null; };

                // A good sign-in.
                FakeWeb w = new FakeWeb();
                List<string> opened = new List<string>(), answers = new List<string>();
                BrowserLogin.Opener = Browser(delegate (string redirect, string state) { return "/?code=CODE%2B1&state=" + state + "&session_state=s"; }, opened, answers);
                WebSignIn s = new WebSignIn(w, Client, Tenant, Scope);
                s.LoginHint = "anna@contoso.example";
                DeviceCode d = s.Begin();
                T.Check(d.IsBrowser && d.UserCode == null && d.VerificationUri == opened[0], "flow: the browser got the address");
                string url = opened[0];
                T.Check(url.StartsWith("https://login.microsoftonline.com/" + Tenant + "/oauth2/v2.0/authorize?client_id=" + Client + "&response_type=code&redirect_uri=http%3A%2F%2Flocalhost%3A"), "flow: the address is the tenant's authorize page");
                T.Check(Param(url, "redirect_uri").StartsWith("http://localhost:") && Param(url, "redirect_uri").EndsWith("/"), "flow: the redirect is localhost with a port");
                T.Eq(Scope + " offline_access", Param(url, "scope"), "flow: the scopes and offline_access");
                T.Eq("anna@contoso.example", Param(url, "login_hint"), "flow: the hint");
                T.Check(Param(url, "state").Length >= 24 && Param(url, "code_challenge_method") == "S256", "flow: a state and S256");
                s.Wait(d, new ManualResetEvent(false));
                T.Check(s.SignedIn && s.Account == "anna@contoso.example", "flow: signed in as the account in the token");
                WebCall tok = w.Last("grant_type=authorization_code");
                string form = Encoding.UTF8.GetString(tok.Body);
                T.Check(tok.Url == "https://login.microsoftonline.com/" + Tenant + "/oauth2/v2.0/token", "flow: the code goes to the login host: " + tok.Url);
                T.Check(form.Contains("&code=CODE%2B1&") && form.Contains("client_id=" + Client) && form.Contains("redirect_uri=" + TrackVice.Pkce.Escape(Param(url, "redirect_uri"))), "flow: the form has the code, the client and the same redirect");
                string verifier = null;
                foreach (string pair in form.Split('&')) if (pair.StartsWith("code_verifier=")) verifier = pair.Substring(14);
                T.Check(verifier != null && TrackVice.Pkce.Challenge(verifier) == Param(url, "code_challenge"), "flow: the verifier matches the challenge");
                // The fake browser notes its answer on its own thread, a moment after the sign-in has it.
                for (int waited = 0; waited < 100 && answers.Count < 2; waited++) Thread.Sleep(20);
                T.Check(answers.Count == 2 && answers[0].StartsWith("HTTP/1.1 404") && answers[1].StartsWith("HTTP/1.1 200") && answers[1].Contains("You can close this tab"), "flow: the icon is ignored, the answer gets the page");
                T.Eq("anna@contoso.example", SignInHints.Get("graph"), "flow: the account is kept as a hint");
                T.Check(s.Token().StartsWith("h."), "flow: the token is there");
                try { Fetch(Param(url, "redirect_uri"), "/?code=x"); T.Check(false, "flow: the listener is closed"); }
                catch (SocketException) { T.Check(true, "flow: the listener is closed"); }

                // The state is wrong.
                answers.Clear();
                string good = null, back = null;
                Func<string, bool> evil = Browser(delegate (string r, string st) { back = r; good = "/?code=C&state=" + st; return "/?code=EVIL&state=other"; }, null, answers);
                BrowserLogin.Opener = evil;
                w = new FakeWeb();
                s = new WebSignIn(w, Client, Tenant, Scope);
                d = s.Begin();
                string msg = null;
                bool early = false;
                Thread later = new Thread(delegate ()
                {
                    for (int i = 0; i < 100 && answers.Count < 2; i++) Thread.Sleep(20);
                    early = s.SignedIn || w.Last("grant_type=authorization_code") != null;
                    try { Fetch(back, good); } catch (Exception) { }
                });
                later.IsBackground = true;
                later.Start();
                s.Wait(d, new ManualResetEvent(false));
                T.Check(!early, "flow: nothing is redeemed after a wrong state, and the sign-in still waits");
                T.Check(s.SignedIn && Encoding.UTF8.GetString(w.Last("grant_type=authorization_code").Body).Contains("&code=C&"), "flow: the right answer after it signs in");
                // The fake browser notes its answer on its own thread, a moment after the sign-in has it.
                for (int waited = 0; waited < 100 && answers.Count < 2; waited++) Thread.Sleep(20);
                T.Check(answers.Count == 2 && answers[1].StartsWith("HTTP/1.1 400") && answers[1].Contains("The sign-in did not work"), "flow: the browser shows an error page");

                // The person cancelled in the browser.
                BrowserLogin.Opener = Browser(delegate (string r, string st) { return "/?error=access_denied&error_description=AADSTS65004%3A%20declined&state=" + st; }, null, null);
                s = new WebSignIn(new FakeWeb(), Client, Tenant, Scope);
                d = s.Begin();
                msg = null;
                try { s.Wait(d, new ManualResetEvent(false)); } catch (SetupException ex) { msg = ex.Message; }
                T.Check(msg != null && msg.Contains("declined in the browser"), "flow: a refusal says what it is: " + msg);

                // Redeeming fails.
                w = new FakeWeb();
                w.TokenAnswer = "{\"error\":\"invalid_grant\",\"error_description\":\"AADSTS53003: Blocked by Conditional Access.\\r\\nTrace ID: 9\"}";
                BrowserLogin.Opener = Browser(delegate (string r, string st) { return "/?code=C&state=" + st; }, null, null);
                s = new WebSignIn(w, Client, Tenant, Scope);
                d = s.Begin();
                msg = null;
                try { s.Wait(d, new ManualResetEvent(false)); } catch (SetupException ex) { msg = ex.Message; }
                T.Check(msg != null && msg.Contains("Conditional Access") && !s.SignedIn, "flow: a refused code says why: " + msg);

                // Cancel closes the listener at once.
                BrowserLogin.Opener = delegate (string u) { return true; };
                s = new WebSignIn(new FakeWeb(), Client, Tenant, Scope);
                d = s.Begin();
                string redirect2 = d.Browser.RedirectUri;
                ManualResetEvent cancel = new ManualResetEvent(false);
                Thread stopper = new Thread(delegate () { Thread.Sleep(150); cancel.Set(); });
                stopper.Start();
                DateTime t0 = DateTime.UtcNow;
                bool cancelled = false;
                try { s.Wait(d, cancel); } catch (OperationCanceledException) { cancelled = true; }
                T.Check(cancelled && (DateTime.UtcNow - t0).TotalSeconds < 3, "flow: Cancel ends the wait at once");
                try { Fetch(redirect2, "/"); T.Check(false, "flow: the listener is closed after Cancel"); }
                catch (SocketException) { T.Check(true, "flow: the listener is closed after Cancel"); }

                // Time runs out.
                BrowserLogin.DefaultTimeoutSeconds = 1;
                s = new WebSignIn(new FakeWeb(), Client, Tenant, Scope);
                d = s.Begin();
                msg = null;
                try { s.Wait(d, new ManualResetEvent(false)); } catch (SetupException ex) { msg = ex.Message; }
                T.Check(msg != null && msg.Contains("not finished") && msg.Contains("code") && msg.Contains("AADSTS50011"), "flow: a timeout of an own app names the redirect: " + msg);
                BrowserLogin.DefaultTimeoutSeconds = oldTimeout;

                // Another account starts again with a choice of account.
                opened.Clear();
                BrowserLogin.Opener = delegate (string u)
                {
                    opened.Add(u);
                    if (opened.Count == 2)
                    {
                        string redirect = Param(u, "redirect_uri"), state = Param(u, "state");
                        Thread th = new Thread(delegate () { try { Thread.Sleep(60); Fetch(redirect, "/?code=C2&state=" + state); } catch (Exception) { } });
                        th.IsBackground = true;
                        th.Start();
                    }
                    return true;
                };
                s = new WebSignIn(new FakeWeb(), Client, Tenant, Scope);
                d = s.Begin();
                Thread other = new Thread(delegate () { Thread.Sleep(100); s.UseAnotherAccount(); });
                other.Start();
                s.Wait(d, new ManualResetEvent(false));
                T.Check(opened.Count == 2 && Param(opened[0], "prompt") == null && Param(opened[1], "prompt") == "select_account" && s.SignedIn, "flow: Use another account asks which account");
                T.Check(Param(opened[0], "redirect_uri") != Param(opened[1], "redirect_uri") || Param(opened[0], "state") != Param(opened[1], "state"), "flow: the second sign-in has its own state");

                // The same flow for the Key Vault and for Graph.
                BrowserLogin.Opener = Browser(delegate (string r, string st) { return "/?code=V&state=" + st; }, opened, null);
                opened.Clear();
                VaultTarget vt = VaultAddress.Parse("contoso-vault", out msg);
                VaultSignIn vs = new VaultSignIn(new FakeWeb(), vt, null, null);
                d = vs.Begin();
                vs.Wait(d, new ManualResetEvent(false));
                T.Check(d.IsBrowser && vs.SignedIn && opened[0].StartsWith("https://login.microsoftonline.com/organizations/oauth2/v2.0/authorize?") && Param(opened[0], "scope") == "https://vault.azure.net/user_impersonation offline_access", "flow: the Key Vault signs in with the browser");
                VaultTarget gov = VaultAddress.Parse("https://contoso-vault.vault.usgovcloudapi.net", out msg);
                DeviceCode gd = new VaultSignIn(new FakeWeb { }, gov, null, null).Begin();
                T.Check(gd.Browser == null && gd.UserCode == "ABC123" && string.IsNullOrEmpty(gd.Notice), "flow: another cloud keeps the code");
            }
            finally
            {
                BrowserLogin.Opener = oldOpener;
                BrowserLogin.DefaultTimeoutSeconds = oldTimeout;
                SignInMethod.PolicyReader = oldReader;
                SignInMethod.Store = oldStore;
                SignInHints.Clear();
            }
        }

        static void Fallbacks()
        {
            Func<string, bool> oldOpener = BrowserLogin.Opener;
            Func<System.Net.Sockets.TcpListener> oldListen = BrowserLogin.Listen;
            Func<string> oldReader = SignInMethod.PolicyReader;
            ISettingStore oldStore = SignInMethod.Store;
            try
            {
                SignInMethod.Store = new MemorySettingStore();
                SignInMethod.PolicyReader = delegate { return null; };

                // The browser cannot be started.
                BrowserLogin.Opener = delegate (string u) { return false; };
                WebSignIn s = new WebSignIn(new FakeWeb(), Client, Tenant, Scope);
                DeviceCode d = s.Begin();
                T.Check(!d.IsBrowser && d.UserCode == "ABC123" && d.Notice.Contains("could not start the browser"), "fallback: no browser, so a code, with the reason");
                T.Check(SignInText.Code(d, Client).StartsWith(d.Notice) && SignInText.Code(d, Client).Contains("ABC123"), "fallback: the text says why and shows the code");
                BrowserLogin.Opener = delegate (string u) { throw new InvalidOperationException("no"); };
                T.Check(!s.Begin().IsBrowser, "fallback: a browser that throws gives a code");

                // The listener cannot be opened.
                BrowserLogin.Opener = delegate (string u) { return true; };
                BrowserLogin.Listen = delegate { throw new SocketException(); };
                d = s.Begin();
                T.Check(!d.IsBrowser && d.Notice.Contains("could not open a sign-in on this PC"), "fallback: no listener, so a code");
                BrowserLogin.Listen = oldListen;

                // The policy asks for a code: nothing is opened.
                int opens = 0;
                BrowserLogin.Opener = delegate (string u) { opens++; return true; };
                SignInMethod.PolicyReader = delegate { return "DeviceCode"; };
                d = s.Begin();
                T.Check(!d.IsBrowser && opens == 0 && string.IsNullOrEmpty(d.Notice), "fallback: the policy DeviceCode never opens the browser");
                SignInMethod.PolicyReader = delegate { return null; };
                SignInMethod.SetUser("DeviceCode");
                d = s.Begin();
                T.Check(!d.IsBrowser && opens == 0, "fallback: the user's choice A code never opens the browser");
                SignInMethod.SetUser("Browser");

                // Microsoft says the redirect is missing: a code takes over, and the window is told.
                BrowserLogin.Opener = Browser(delegate (string r, string st) { return "/?error=invalid_request&error_description=AADSTS50011%3A%20The%20redirect%20URI%20does%20not%20match.&state=" + st; }, null, null);
                FakeWeb w = new FakeWeb();
                s = new WebSignIn(w, "7c1d2e3f-4a5b-4c6d-8e7f-0a1b2c3d4e5f", Tenant, Scope);
                DeviceCode shown = null;
                s.CodeShown = delegate (DeviceCode c) { shown = c; };
                d = s.Begin();
                T.Check(d.IsBrowser, "fallback: it starts in the browser");
                s.Wait(d, new ManualResetEvent(false));
                T.Check(shown != null && !shown.IsBrowser && shown.Notice.Contains("AADSTS50011") && shown.Notice.Contains("Mobile and desktop applications"), "fallback: the window gets the code and the reason");
                T.Check(s.SignedIn, "fallback: and the code signs in");

                // The person asks for a code.
                BrowserLogin.Opener = delegate (string u) { return true; };
                s = new WebSignIn(new FakeWeb(), Client, Tenant, Scope);
                shown = null;
                s.CodeShown = delegate (DeviceCode c) { shown = c; };
                d = s.Begin();
                Thread sw = new Thread(delegate () { Thread.Sleep(100); s.UseCode(); });
                sw.Start();
                s.Wait(d, new ManualResetEvent(false));
                T.Check(shown != null && shown.UserCode == "ABC123" && string.IsNullOrEmpty(shown.Notice) && s.SignedIn, "fallback: Sign in with a code instead");
                T.Check(!s.UseCode() && !s.UseAnotherAccount(), "fallback: nothing waits afterwards");
            }
            finally
            {
                BrowserLogin.Opener = oldOpener;
                BrowserLogin.Listen = oldListen;
                SignInMethod.PolicyReader = oldReader;
                SignInMethod.Store = oldStore;
            }
        }
    }
}
