namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.IO;
    using System.Net;
    using System.Net.Sockets;
    using System.Security.Cryptography;
    using System.Text;
    using System.Threading;

    // Browser sign-in: the authorization code flow with PKCE, in the browser of this PC, with a redirect to this PC only.
    // On a PC joined to Entra ID, the browser signs in with the PC's own sign-in, so there is often nothing to type.
    // The sign-in with a code stays as the other way.

    // ---------- how to sign in: the setting and the policy ----------

    public static class SignInMethod
    {
        public const string Browser = "Browser", DeviceCode = "DeviceCode";
        // The setting of this Windows user, and the policy of the administrators under HKLM.
        public const string SettingName = "SignInMethod";
        public const string PolicyKey = @"HKLM\SOFTWARE\Policies\TrackVice";
        public const string PolicyValue = "SignInMethod";
        // The only login host the browser sign-in is used with: the one TrackVice opens in a browser (see LaunchGuard).
        public const string PublicLogin = "login.microsoftonline.com";

        // Where the user's choice is kept. Set at the start of the program; tests use memory.
        public static ISettingStore Store;
        // Reads the policy. Replaced in tests.
        public static Func<string> PolicyReader = ReadLivePolicy;

        // Browser or DeviceCode (any case) for a value, else null.
        public static string Normalize(string value)
        {
            string v = (value ?? "").Trim();
            if (string.Equals(v, Browser, StringComparison.OrdinalIgnoreCase)) return Browser;
            if (string.Equals(v, DeviceCode, StringComparison.OrdinalIgnoreCase)) return DeviceCode;
            return null;
        }

        // The policy value of a registry: Browser, DeviceCode, or null when it is not set or is not one of the two.
        public static string FromPolicy(IRegSource reg)
        {
            if (reg == null) return null;
            RegValue v = reg.Get(PolicyKey, PolicyValue);
            return v == null ? null : Normalize(v.Data);
        }

        static string ReadLivePolicy()
        {
            try
            {
                using (LiveRegistry reg = new LiveRegistry()) return FromPolicy(reg);
            }
            catch (Exception) { return null; }
        }

        public static string Policy
        {
            get
            {
                try
                {
                    Func<string> r = PolicyReader;
                    return r == null ? null : Normalize(r());
                }
                catch (Exception) { return null; }
            }
        }

        // True when the administrators have chosen: the choice in Settings is then fixed.
        public static bool Locked
        {
            get { return Policy != null; }
        }

        // The choice of the user, or null when none is saved.
        public static string User
        {
            get
            {
                ISettingStore s = Store;
                return s == null ? null : Normalize(s.Get(SettingName));
            }
        }

        public static void SetUser(string method)
        {
            ISettingStore s = Store;
            if (s == null) return;
            // The default is not written, so it can change later.
            s.Set(SettingName, Normalize(method) == DeviceCode ? DeviceCode : null);
        }

        // The policy when there is one, else the user's choice, else the browser.
        public static string Resolve(string policy, string user)
        {
            return Normalize(policy) ?? Normalize(user) ?? Browser;
        }

        public static string Current
        {
            get { return Resolve(Policy, User); }
        }

        // True when this sign-in is made in the browser: it is the method, and the login host is the public one. Another
        // cloud keeps the sign-in with a code, as its apps and their redirect addresses are not known here.
        public static bool UseBrowser(string loginHost)
        {
            return Current == Browser && string.Equals(loginHost ?? PublicLogin, PublicLogin, StringComparison.OrdinalIgnoreCase);
        }

        public const string LocalhostHelp = "A client ID of your own needs the redirect URI http://localhost under Mobile and desktop applications in its app registration (Authentication), for the browser sign-in. Without it, sign in with a code.";
    }

    // The account of the last sign-in of each kind, so the browser can offer it at once. Kept in memory only.
    public static class SignInHints
    {
        static readonly Dictionary<string, string> last = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public static void Remember(string kind, string account)
        {
            if (string.IsNullOrEmpty(kind) || !Pkce.IsHint(account)) return;
            lock (last) last[kind] = account;
        }

        public static string Get(string kind)
        {
            string a;
            lock (last) return last.TryGetValue(kind ?? "", out a) ? a : null;
        }

        // One kind is not offered any more: the person asked to sign in again, maybe with another account.
        public static void Forget(string kind)
        {
            lock (last) last.Remove(kind ?? "");
        }

        public static void Clear()
        {
            lock (last) last.Clear();
        }
    }

    // ---------- PKCE and the address of the sign-in ----------

    public static class Pkce
    {
        // A random text of 43 characters from A-Z a-z 0-9 - _ (32 bytes), within the 43 to 128 of RFC 7636.
        public static string NewVerifier()
        {
            return RandomToken(32);
        }

        public static string RandomToken(int bytes)
        {
            byte[] b = new byte[Math.Max(16, bytes)];
            using (RNGCryptoServiceProvider rng = new RNGCryptoServiceProvider()) rng.GetBytes(b);
            return Base64Url(b);
        }

        public static string Base64Url(byte[] data)
        {
            return Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }

        // BASE64URL(SHA256(ASCII(verifier))).
        public static string Challenge(string verifier)
        {
            using (SHA256 sha = SHA256.Create()) return Base64Url(sha.ComputeHash(Encoding.ASCII.GetBytes(verifier ?? "")));
        }

        public static bool ValidVerifier(string v)
        {
            if (v == null || v.Length < 43 || v.Length > 128) return false;
            foreach (char c in v)
            {
                bool ok = (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '-' || c == '.' || c == '_' || c == '~';
                if (!ok) return false;
            }
            return true;
        }

        // A user name that is safe to put in the address of the sign-in: one line, no spaces, not too long.
        public static bool IsHint(string s)
        {
            if (string.IsNullOrEmpty(s) || s.Length > 256) return false;
            foreach (char c in s) if (c <= ' ' || c > '~') return false;
            return s.IndexOf('@') > 0;
        }

        // Percent-encodes everything but the unreserved characters of RFC 3986.
        public static string Escape(string s)
        {
            StringBuilder b = new StringBuilder();
            foreach (byte x in Encoding.UTF8.GetBytes(s ?? ""))
            {
                char c = (char)x;
                bool plain = (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '-' || c == '.' || c == '_' || c == '~';
                if (plain) b.Append(c);
                else b.Append('%').Append(x.ToString("X2", CultureInfo.InvariantCulture));
            }
            return b.ToString();
        }

        // The reverse, for a query: + is a space, and a bad escape stays as it is.
        public static string Unescape(string s)
        {
            List<byte> bytes = new List<byte>();
            s = s ?? "";
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '+') bytes.Add((byte)' ');
                else if (c == '%' && i + 2 < s.Length + 0 && Hex(s[i + 1]) >= 0 && Hex(s[i + 2]) >= 0)
                {
                    bytes.Add((byte)(Hex(s[i + 1]) * 16 + Hex(s[i + 2])));
                    i += 2;
                }
                else bytes.AddRange(Encoding.UTF8.GetBytes(c.ToString()));
            }
            return Encoding.UTF8.GetString(bytes.ToArray());
        }

        static int Hex(char c)
        {
            if (c >= '0' && c <= '9') return c - '0';
            if (c >= 'a' && c <= 'f') return c - 'a' + 10;
            if (c >= 'A' && c <= 'F') return c - 'A' + 10;
            return -1;
        }
    }

    // What the address of a browser sign-in is made of.
    public sealed class BrowserRequest
    {
        public string Host = SignInMethod.PublicLogin;
        public string Tenant = "organizations";
        public string ClientId, Scopes, RedirectUri, State, Nonce, CodeChallenge, LoginHint, DomainHint;
        // Asks which account to use, even when the browser could sign in by itself.
        public bool SelectAccount;
    }

    public static class AuthorizeUrl
    {
        public static string Authority(string host, string tenant)
        {
            return "https://" + host + "/" + Pkce.Escape(string.IsNullOrEmpty(tenant) ? "organizations" : tenant) + "/oauth2/v2.0/";
        }

        public static string Build(BrowserRequest r)
        {
            StringBuilder b = new StringBuilder(Authority(r.Host, r.Tenant));
            b.Append("authorize?client_id=").Append(Pkce.Escape(r.ClientId));
            b.Append("&response_type=code");
            b.Append("&redirect_uri=").Append(Pkce.Escape(r.RedirectUri));
            b.Append("&response_mode=query");
            b.Append("&scope=").Append(Pkce.Escape(r.Scopes));
            b.Append("&state=").Append(Pkce.Escape(r.State));
            b.Append("&code_challenge=").Append(Pkce.Escape(r.CodeChallenge));
            b.Append("&code_challenge_method=S256");
            if (HasOpenId(r.Scopes) && !string.IsNullOrEmpty(r.Nonce)) b.Append("&nonce=").Append(Pkce.Escape(r.Nonce));
            if (Pkce.IsHint(r.LoginHint)) b.Append("&login_hint=").Append(Pkce.Escape(r.LoginHint));
            if (!string.IsNullOrEmpty(r.DomainHint) && Pkce.IsHint("x@" + r.DomainHint)) b.Append("&domain_hint=").Append(Pkce.Escape(r.DomainHint));
            if (r.SelectAccount) b.Append("&prompt=select_account");
            return b.ToString();
        }

        static bool HasOpenId(string scopes)
        {
            foreach (string s in (scopes ?? "").Split(' ')) if (s == "openid") return true;
            return false;
        }

        // The form that gives the code back for the tokens.
        public static string TokenForm(string clientId, string code, string redirectUri, string verifier, string scopes)
        {
            return "grant_type=authorization_code&client_id=" + Pkce.Escape(clientId) + "&code=" + Pkce.Escape(code)
                + "&redirect_uri=" + Pkce.Escape(redirectUri) + "&code_verifier=" + Pkce.Escape(verifier) + "&scope=" + Pkce.Escape(scopes);
        }
    }

    // ---------- what the browser sends back ----------

    public enum LoopbackKind { Ignore, Answer, BadState }

    public sealed class LoopbackAnswer
    {
        public LoopbackKind Kind;
        public string Code, Error, ErrorDescription;
    }

    public static class Loopback
    {
        // The most of a request that is read, and of one value in it.
        public const int MaxRequest = 16 * 1024, MaxTarget = 8 * 1024, MaxValue = 4096;

        // Reads the request line and the lines after it (the headers) from text that was received; the first line.
        public static string FirstLine(string head)
        {
            if (head == null) return null;
            int i = head.IndexOf("\r\n", StringComparison.Ordinal);
            if (i < 0) i = head.IndexOf('\n');
            return i < 0 ? null : head.Substring(0, i);
        }

        // What a request line is: an answer of the sign-in, one for a wrong state, or something else to ignore (the icon
        // of the page, an empty address, another method, too long a line). Only GET / with a query is looked at.
        public static LoopbackAnswer Parse(string requestLine, string state)
        {
            LoopbackAnswer none = new LoopbackAnswer();
            none.Kind = LoopbackKind.Ignore;
            if (string.IsNullOrEmpty(requestLine) || requestLine.Length > MaxTarget + 32) return none;
            string[] parts = requestLine.Split(' ');
            if (parts.Length != 3 || parts[0] != "GET" || !parts[2].StartsWith("HTTP/1.", StringComparison.Ordinal)) return none;
            string target = parts[1];
            if (target.Length == 0 || target.Length > MaxTarget || target[0] != '/') return none;
            int q = target.IndexOf('?');
            if (q < 0 || target.Substring(0, q) != "/") return none;
            string query = target.Substring(q + 1);
            int hash = query.IndexOf('#');
            if (hash >= 0) query = query.Substring(0, hash);
            if (query.Length == 0) return none;
            Dictionary<string, string> v = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (string pair in query.Split('&'))
            {
                if (pair.Length == 0) continue;
                int eq = pair.IndexOf('=');
                string k = Pkce.Unescape(eq < 0 ? pair : pair.Substring(0, eq));
                string val = eq < 0 ? "" : pair.Substring(eq + 1);
                if (val.Length > MaxValue) return none;
                val = Pkce.Unescape(val);
                if (v.ContainsKey(k)) return none;
                v[k] = val;
            }
            bool has = v.ContainsKey("code") || v.ContainsKey("error") || v.ContainsKey("state");
            if (!has) return none;
            string got;
            if (!v.TryGetValue("state", out got) || !Same(got, state))
            {
                LoopbackAnswer bad = new LoopbackAnswer();
                bad.Kind = LoopbackKind.BadState;
                return bad;
            }
            LoopbackAnswer a = new LoopbackAnswer();
            string x;
            if (v.TryGetValue("error", out x) && x.Length > 0)
            {
                a.Kind = LoopbackKind.Answer;
                a.Error = x;
                v.TryGetValue("error_description", out a.ErrorDescription);
                return a;
            }
            if (v.TryGetValue("code", out x) && x.Length > 0)
            {
                a.Kind = LoopbackKind.Answer;
                a.Code = x;
                return a;
            }
            return none;
        }

        static bool Same(string a, string b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            int diff = 0;
            for (int i = 0; i < a.Length; i++) diff |= a[i] ^ b[i];
            return diff == 0;
        }
    }

    // The small page the browser shows when the sign-in came back. No script and nothing from outside.
    public static class BrowserPage
    {
        public const string Csp = "default-src 'none'; style-src 'unsafe-inline'; base-uri 'none'; form-action 'none'";

        public static string Escape(string s)
        {
            StringBuilder b = new StringBuilder();
            foreach (char c in s ?? "")
            {
                if (c == '&') b.Append("&amp;");
                else if (c == '<') b.Append("&lt;");
                else if (c == '>') b.Append("&gt;");
                else if (c == '"') b.Append("&quot;");
                else if (c == '\'') b.Append("&#39;");
                else if (c < ' ' && c != '\t') b.Append(' ');
                else b.Append(c);
            }
            return b.ToString();
        }

        // ok: the sign-in worked. Otherwise message says in plain words what went wrong.
        public static string Html(string app, bool ok, string message)
        {
            string name = Escape(string.IsNullOrEmpty(app) ? "TrackVice" : app);
            string head = ok ? "Signed in" : "The sign-in did not work";
            string text = ok ? "You can close this tab and go back to " + name + "." : Escape(Txt.Short(message ?? "", 400));
            string color = ok ? "#005fb8" : "#b3261e";
            return "<!DOCTYPE html>\n<html lang=\"en\"><head><meta charset=\"utf-8\">"
                + "<meta http-equiv=\"Content-Security-Policy\" content=\"" + Csp + "\">"
                + "<meta name=\"referrer\" content=\"no-referrer\">"
                + "<title>" + name + "</title>"
                + "<style>body{margin:0;background:#f3f3f3;color:#1b1b1b;font:16px/1.5 'Segoe UI',Arial,sans-serif}"
                + "main{max-width:30em;margin:15vh auto;background:#fff;border:1px solid #d6d6d6;border-radius:8px;padding:28px 32px}"
                + "h1{margin:0 0 8px;font-size:22px;font-weight:600;color:" + color + "}p{margin:0;color:#444}</style></head>"
                + "<body><main><h1>" + head + ".</h1><p>" + (ok ? "Signed in. " : "") + text + "</p></main></body></html>";
        }

        // The whole answer of the little server: status line, headers and the page.
        public static byte[] Response(int status, string html)
        {
            byte[] body = Encoding.UTF8.GetBytes(html ?? "");
            string reason = status == 200 ? "OK" : status == 400 ? "Bad Request" : "Not Found";
            string head = "HTTP/1.1 " + status + " " + reason + "\r\n"
                + "Content-Type: text/html; charset=utf-8\r\n"
                + "Content-Length: " + body.Length + "\r\n"
                + "Cache-Control: no-store\r\n"
                + "Content-Security-Policy: " + Csp + "\r\n"
                + "X-Content-Type-Options: nosniff\r\n"
                + "Referrer-Policy: no-referrer\r\n"
                + "Connection: close\r\n\r\n";
            byte[] h = Encoding.ASCII.GetBytes(head);
            byte[] all = new byte[h.Length + body.Length];
            Buffer.BlockCopy(h, 0, all, 0, h.Length);
            Buffer.BlockCopy(body, 0, all, h.Length, body.Length);
            return all;
        }
    }

    // ---------- the errors, in plain words ----------

    public static class BrowserErrors
    {
        public const string CodeHelp = "You can sign in with a code instead.";

        // The first line of Microsoft's text: the rest is trace and correlation IDs.
        public static string Line(string description)
        {
            string d = (description ?? "").Trim();
            int i = d.IndexOfAny(new char[] { '\r', '\n' });
            if (i >= 0) d = d.Substring(0, i).Trim();
            return Txt.Short(WebLinks.Plain(d, 400) ?? "", 300);
        }

        // What a refused sign-in means. error and description are the answer of Microsoft.
        public static string Describe(string error, string description, string app, string perms)
        {
            string known = SetupErrors.SignIn(error, description, app, perms);
            if (known != null) return known;
            if (string.Equals(error, "access_denied", StringComparison.OrdinalIgnoreCase)) return "The sign-in was cancelled in the browser.";
            string line = Line(description);
            int code = SetupErrors.Aadsts(line);
            if (code > 0) return Unknown(code, line);
            if (line.Length == 0) line = error ?? "";
            return line.Length == 0 ? "The sign-in failed." : line;
        }

        // A code TrackVice has no sentence for: said as it is, with Microsoft's own first line and the code to look up or send.
        public static string Unknown(int code, string line)
        {
            string n = code.ToString(CultureInfo.InvariantCulture);
            string said = (line ?? "").Trim();
            if (said.StartsWith("AADSTS" + n, StringComparison.Ordinal)) said = said.Substring(6 + n.Length).TrimStart(':', ' ');
            if (said.Length > 0 && ".!?".IndexOf(said[said.Length - 1]) < 0) said += ".";
            return "Microsoft refused the sign-in." + (said.Length > 0 ? " Microsoft says: " + said : "") + " TrackVice has no advice of its own for this code; an administrator can look it up in the sign-in logs of the Microsoft Entra admin center. Microsoft's code: AADSTS" + n + ".";
        }

        // The text when no answer came back in time. Microsoft shows a redirect URI mismatch (AADSTS50011) in the browser and
        // does not send the browser back, so for an app registration of your own the missing redirect is the likely cause.
        public static string TimedOut(int minutes, string clientId)
        {
            string own = SetupErrors.AppName(clientId ?? "").StartsWith("the app registration", StringComparison.Ordinal)
                ? " If the browser showed AADSTS50011, the app registration has no redirect URI http://localhost under Mobile and desktop applications (Authentication). Add it, or sign in with a code." : "";
            return "The sign-in was not finished in " + minutes + " minutes. Try again. " + BrowserErrors.CodeHelp + own
                + " If the browser said that an administrator must approve the app, an administrator of the tenant can give consent once.";
        }

        // True when the app registration has no redirect URI for the browser. The sign-in with a code does not need one.
        public static bool IsRedirectMismatch(string error, string description)
        {
            return SetupErrors.Aadsts(description) == 50011;
        }
    }

    // ---------- the sign-in in the browser ----------

    public enum BrowserOutcome { Answer, Cancelled, Timeout, SwitchToCode, AnotherAccount }

    // One sign-in in the browser: a listener on this PC, the address to open and what comes back.
    public sealed class BrowserLogin : IDisposable
    {
        // Starts the sign-in page in the browser: true when it was handed to Windows. Replaced in tests and in the demo.
        public static Func<string, bool> Opener = delegate (string url) { return LaunchGuard.OpenWeb(url); };
        // Opens the listener on this PC only, on a port that Windows picks. Replaced in tests.
        public static Func<TcpListener> Listen = delegate
        {
            TcpListener l = new TcpListener(IPAddress.Loopback, 0);
            l.Start(4);
            return l;
        };
        public static int DefaultTimeoutSeconds = 180;

        public readonly string Url, RedirectUri, State, Verifier;
        public readonly BrowserRequest Request;
        public int TimeoutSeconds = DefaultTimeoutSeconds;
        public string Code, Error, ErrorDescription;
        // The name of the app in the page the browser shows at the end.
        public string AppName = "TrackVice";
        TcpListener listener;
        readonly ManualResetEvent stop = new ManualResetEvent(false);
        BrowserOutcome why = BrowserOutcome.Cancelled;
        readonly object gate = new object();

        // Opens the listener and makes the address. It throws when the listener cannot be opened.
        public BrowserLogin(BrowserRequest r)
        {
            Request = r;
            listener = Listen();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            RedirectUri = "http://localhost:" + port.ToString(CultureInfo.InvariantCulture) + "/";
            State = Pkce.RandomToken(24);
            Verifier = Pkce.NewVerifier();
            r.RedirectUri = RedirectUri;
            r.State = State;
            r.Nonce = Pkce.RandomToken(16);
            r.CodeChallenge = Pkce.Challenge(Verifier);
            Url = AuthorizeUrl.Build(r);
        }

        // Hands the address to the browser. False when it could not be started.
        public bool OpenBrowser()
        {
            try
            {
                Func<string, bool> o = Opener;
                return o != null && o(Url);
            }
            catch (Exception) { return false; }
        }

        // Ends the wait from another thread, with the outcome that says why.
        public void Interrupt(BrowserOutcome reason)
        {
            lock (gate) why = reason;
            stop.Set();
        }

        // Waits for the answer of the browser, for cancel, for Interrupt or for the time to run out. The listener is
        // closed before it returns, so it is open only as long as the sign-in is.
        public BrowserOutcome Wait(WaitHandle cancel)
        {
            try
            {
                DateTime until = DateTime.UtcNow.AddSeconds(Math.Max(1, TimeoutSeconds));
                WaitHandle[] handles = new WaitHandle[] { cancel, stop };
                while (true)
                {
                    if (DateTime.UtcNow >= until) return BrowserOutcome.Timeout;
                    int i = WaitHandle.WaitAny(handles, 40);
                    if (i == 0) return BrowserOutcome.Cancelled;
                    if (i == 1) { lock (gate) return why; }
                    TcpListener l = listener;
                    if (l == null || !l.Pending()) continue;
                    BrowserOutcome? done = Serve(l);
                    if (done.HasValue) return done.Value;
                }
            }
            finally { Dispose(); }
        }

        // Answers one connection. Null to go on waiting.
        BrowserOutcome? Serve(TcpListener l)
        {
            TcpClient c = null;
            try
            {
                c = l.AcceptTcpClient();
                c.ReceiveTimeout = 2000;
                c.SendTimeout = 2000;
                string head = ReadHead(c.GetStream());
                LoopbackAnswer a = Loopback.Parse(Loopback.FirstLine(head), State);
                if (a.Kind == LoopbackKind.Ignore)
                {
                    Send(c, 404, "<!DOCTYPE html><title>TrackVice</title>");
                    return null;
                }
                // Any page or program on this PC can send this, so it does not end the sign-in: the right answer may still come.
                if (a.Kind == LoopbackKind.BadState)
                {
                    Send(c, 400, BrowserPage.Html(AppName, false, "The answer did not belong to this sign-in. " + AppName + " still waits for the right one: go on in the other tab, or start the sign-in again."));
                    return null;
                }
                if (a.Error != null)
                {
                    Error = a.Error;
                    ErrorDescription = a.ErrorDescription;
                    Send(c, 200, BrowserPage.Html(AppName, false, BrowserErrors.Describe(a.Error, a.ErrorDescription, AppName, "")));
                }
                else
                {
                    Code = a.Code;
                    Send(c, 200, BrowserPage.Html(AppName, true, null));
                }
                return BrowserOutcome.Answer;
            }
            catch (Exception) { return null; }
            finally { if (c != null) { try { c.Close(); } catch (Exception) { } } }
        }

        // Reads up to the end of the headers, but no more than MaxRequest bytes. A connection that sends nothing, or too
        // much, gives what was read, which then is not taken as an answer.
        static string ReadHead(Stream s)
        {
            byte[] buf = new byte[Loopback.MaxRequest];
            int n = 0;
            while (n < buf.Length)
            {
                int r;
                try { r = s.Read(buf, n, buf.Length - n); }
                catch (IOException) { break; }
                if (r <= 0) break;
                n += r;
                string text = Encoding.ASCII.GetString(buf, 0, n);
                if (text.IndexOf("\r\n\r\n", StringComparison.Ordinal) >= 0 || text.IndexOf("\n\n", StringComparison.Ordinal) >= 0) return text;
            }
            // Too long, or not finished: no complete line to read.
            return n >= buf.Length ? "" : Encoding.ASCII.GetString(buf, 0, n);
        }

        static void Send(TcpClient c, int status, string html)
        {
            try
            {
                byte[] b = BrowserPage.Response(status, html);
                NetworkStream s = c.GetStream();
                s.Write(b, 0, b.Length);
                s.Flush();
                c.Client.Shutdown(SocketShutdown.Send);
            }
            catch (Exception) { }
        }

        public void Dispose()
        {
            TcpListener l;
            lock (gate) { l = listener; listener = null; }
            if (l != null) { try { l.Stop(); } catch (Exception) { } }
        }
    }

    // ---------- the part every sign-in shares ----------

    // What a sign-in gives for the browser flow: how it asks Microsoft, and how it says what happened.
    public sealed class BrowserHost
    {
        // Sends a form to the token address of the login host and returns the JSON answer.
        public Func<string, string, Dictionary<string, object>> Post;
        // Takes tokens out of an answer. False when it holds none.
        public Func<Dictionary<string, object>, bool> Take;
        // A new sign-in with a code, for when the browser cannot be used.
        public Func<DeviceCode> StartCode;
        // Waits for a sign-in with a code.
        public Action<DeviceCode, WaitHandle> WaitCode;
        // The exception that says why the sign-in failed.
        public Func<string, Exception> Fail;
        // The name of the app, and the permissions it asks for, for the error texts.
        public string App, Perms;
    }

    // Starts and waits for a browser sign-in, and changes to a code when it must. One per sign-in object.
    public sealed class BrowserAuth
    {
        public string LoginHint, DomainHint;
        // Asks which account to use at the first sign-in too (Use another account).
        public bool SelectAccountFirst;
        // Called with the code when the sign-in changes to a code, so the window can show it.
        public Action<DeviceCode> CodeShown;
        readonly object gate = new object();
        BrowserLogin current;
        string kind = "graph";
        string host = SignInMethod.PublicLogin, tenant = "organizations", clientId, scopes;

        public string Kind
        {
            get { return kind; }
            set { kind = value ?? "graph"; }
        }

        // The sign-in to start: a browser sign-in when the setting allows it, else the code. A code that is started
        // because the browser cannot be used says why in Notice.
        public DeviceCode Begin(string loginHost, string tenantId, string client, string scopeList, Func<DeviceCode> startCode)
        {
            host = string.IsNullOrEmpty(loginHost) ? SignInMethod.PublicLogin : loginHost;
            tenant = string.IsNullOrEmpty(tenantId) ? "organizations" : tenantId;
            clientId = client;
            scopes = scopeList;
            if (!SignInMethod.UseBrowser(host)) return startCode();
            string problem;
            DeviceCode d = StartBrowser(SelectAccountFirst, out problem);
            if (d != null) return d;
            DeviceCode c = startCode();
            c.Notice = problem;
            return c;
        }

        static bool AnyTenant(string t)
        {
            return string.Equals(t, "organizations", StringComparison.OrdinalIgnoreCase) || string.Equals(t, "common", StringComparison.OrdinalIgnoreCase);
        }

        DeviceCode StartBrowser(bool selectAccount, out string problem)
        {
            problem = null;
            BrowserRequest r = new BrowserRequest();
            r.Host = host;
            r.Tenant = tenant;
            r.ClientId = clientId;
            r.Scopes = scopes + " offline_access";
            // Without a tenant the account decides whose devices are read, so the last account is not offered: it may be the one
            // of another customer. The browser asks instead.
            bool open = kind == "graph" && AnyTenant(tenant);
            r.LoginHint = LoginHint ?? (open ? null : SignInHints.Get(kind));
            r.DomainHint = DomainHint;
            r.SelectAccount = selectAccount || open;
            BrowserLogin login;
            try { login = new BrowserLogin(r); }
            catch (Exception)
            {
                problem = "TrackVice could not open a sign-in on this PC. Signing in with a code instead.";
                return null;
            }
            login.AppName = "TrackVice";
            if (!login.OpenBrowser())
            {
                login.Dispose();
                problem = "TrackVice could not start the browser. Signing in with a code instead.";
                return null;
            }
            lock (gate) current = login;
            DeviceCode d = new DeviceCode();
            d.Browser = login;
            d.VerificationUri = login.Url;
            d.ExpiresIn = login.TimeoutSeconds;
            return d;
        }

        // Opens the sign-in page again, as the person asked for it.
        public bool Reopen()
        {
            BrowserLogin l;
            lock (gate) l = current;
            return l != null && l.OpenBrowser();
        }

        // Stops the browser sign-in at once.
        public void Cancel()
        {
            BrowserLogin l;
            lock (gate) l = current;
            if (l != null) l.Interrupt(BrowserOutcome.Cancelled);
        }

        // Changes to the sign-in with a code. False when no browser sign-in waits.
        public bool UseCode()
        {
            BrowserLogin l;
            lock (gate) l = current;
            if (l == null) return false;
            l.Interrupt(BrowserOutcome.SwitchToCode);
            return true;
        }

        // Starts the browser sign-in again and asks which account to use.
        public bool UseAnotherAccount()
        {
            BrowserLogin l;
            lock (gate) l = current;
            if (l == null) return false;
            l.Interrupt(BrowserOutcome.AnotherAccount);
            return true;
        }

        public void Wait(DeviceCode d, WaitHandle cancel, BrowserHost h)
        {
            BrowserLogin login = d.Browser;
            while (true)
            {
                BrowserOutcome o = login.Wait(cancel);
                lock (gate) if (ReferenceEquals(current, login)) current = null;
                switch (o)
                {
                    case BrowserOutcome.Cancelled:
                        throw new OperationCanceledException();
                    case BrowserOutcome.Timeout:
                        throw h.Fail(BrowserErrors.TimedOut(Math.Max(1, login.TimeoutSeconds / 60), clientId));
                    case BrowserOutcome.SwitchToCode:
                        ToCode(h, cancel, null);
                        return;
                    case BrowserOutcome.AnotherAccount:
                        string problem;
                        DeviceCode again = StartBrowser(true, out problem);
                        if (again == null) { ToCode(h, cancel, problem); return; }
                        d.Browser = again.Browser;
                        d.VerificationUri = again.VerificationUri;
                        login = again.Browser;
                        continue;
                }
                // An answer.
                if (login.Error != null)
                {
                    if (BrowserErrors.IsRedirectMismatch(login.Error, login.ErrorDescription))
                    {
                        ToCode(h, cancel, "The app registration has no redirect URI http://localhost for the browser sign-in (AADSTS50011). Signing in with a code instead. To use the browser, add it under Mobile and desktop applications.");
                        return;
                    }
                    throw h.Fail(BrowserErrors.Describe(login.Error, login.ErrorDescription, h.App, h.Perms));
                }
                Dictionary<string, object> r = h.Post(AuthorizeUrl.Authority(host, tenant) + "token",
                    AuthorizeUrl.TokenForm(clientId, login.Code, login.RedirectUri, login.Verifier, scopes + " offline_access"));
                if (h.Take(r)) return;
                string err = Http.Str(r, "error"), text = Http.Str(r, "error_description");
                if (BrowserErrors.IsRedirectMismatch(err, text))
                {
                    ToCode(h, cancel, "The app registration has no redirect URI http://localhost for the browser sign-in (AADSTS50011). Signing in with a code instead. To use the browser, add it under Mobile and desktop applications.");
                    return;
                }
                throw h.Fail(BrowserErrors.Describe(err, text, h.App, h.Perms));
            }
        }

        void ToCode(BrowserHost h, WaitHandle cancel, string notice)
        {
            DeviceCode c = h.StartCode();
            c.Notice = notice;
            Action<DeviceCode> shown = CodeShown;
            if (shown != null) shown(c);
            h.WaitCode(c, cancel);
        }
    }
}
