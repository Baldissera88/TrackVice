namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.IO;
    using System.Net;
    using System.Text;
    using System.Threading;

    // One deployment on another device, as a remote source lists it.
    public sealed class RemoteDeployment
    {
        public string Key;
        public string Device;
        public string User;
        public string Profile;
        public State State;
        public string StateText;
        public DateTime? StartUtc;
        public DateTime? EndUtc;
        public DateTime LastUtc;
        public string Detail;
        public string Serial;
        // The user who enrolls or signed in, where the source knows it: "Anna Hansen (anna.hansen@contoso.com)".
        public string EnrollUser;
        // The TrackVice version of the agent that uploaded, for devices with the agent.
        public string Version;
        // The device's ID in Intune, where the source gives it: with the serial number it says two deployments are one device.
        public string DeviceId;
        // A newer deployment of the same device exists and this one never ended: it will not finish.
        public bool Replaced;
        // What the source says of the content of the upload (StoreVersion.Content), so an unchanged one is not read again.
        public string Stamp;
        // The size of the upload as the listing says it, or 0.
        public long Size;
        // The version the store itself gives each write of the upload (an ETag of Azure or a receiver), or null: a
        // folder has none of its own. The device cannot choose it, so the same one means the same upload.
        public string StoreTag;

        // The source has had no news of it for long, or a newer deployment replaced it: its time stops at the last news.
        public bool Stopped;

        public TimeSpan? Duration(DateTime nowUtc)
        {
            if (!StartUtc.HasValue) return null;
            if (Stopped && !EndUtc.HasValue && LastUtc <= StartUtc.Value) return null;
            DateTime e = EndUtc ?? (States.IsFinal(State) || Stopped ? LastUtc : nowUtc);
            return e < StartUtc.Value ? TimeSpan.Zero : e - StartUtc.Value;
        }

        // A row comes from what a device uploaded or reported, so its texts and times are made safe to show and to count
        // with, as Session does for a whole session. The key is kept as it is: it names the upload to read.
        public RemoteDeployment Clean()
        {
            Device = Txt.Clean(Device, Session.MaxName, false);
            User = Txt.Clean(User, Session.MaxName, false);
            Profile = Txt.Clean(Profile, Session.MaxName, false);
            StateText = Txt.Clean(StateText, Session.MaxName, false);
            Detail = Txt.Clean(Detail, Session.MaxName, false);
            Serial = Txt.Clean(Serial, Session.MaxName, false);
            EnrollUser = Txt.Clean(EnrollUser, Session.MaxName, false);
            Version = Txt.Clean(Version, 64, false);
            DeviceId = Txt.Clean(DeviceId, 64, false);
            StartUtc = Txt.Sane(StartUtc);
            EndUtc = Txt.Sane(EndUtc);
            LastUtc = Txt.Sane(LastUtc);
            return this;
        }
    }

    // Lists deployments on other devices: Autopilot in Intune, or task sequences in SCCM.
    public interface IRemoteCatalog
    {
        string Title { get; }
        string Source { get; }
        List<RemoteDeployment> List(DateTime sinceUtc);
        IRemoteFeed Open(RemoteDeployment d);
        int RefreshSeconds { get; }
    }

    // Follows one deployment on another device. Each read returns only what changed since the last one.
    public interface IRemoteFeed
    {
        string Mode { get; }
        Batch Read(DateTime nowUtc);
        int PollMs { get; }
    }

    // Names that are only in Intune: a device knows its platform scripts by ID alone.
    public static class IntuneNames
    {
        public const string ScriptsUrl = "https://graph.microsoft.com/beta/deviceManagement/deviceManagementScripts?$select=id,displayName";

        public static Dictionary<string, string> Scripts(IGraph g)
        {
            Dictionary<string, string> names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            string url = ScriptsUrl;
            for (int page = 0; page < 50 && url != null; page++)
            {
                Dictionary<string, object> r = g.Get(url);
                List<object> list = ImeJson.Get(r, "value") as List<object>;
                if (list != null)
                    foreach (object o in list)
                    {
                        Dictionary<string, object> d = o as Dictionary<string, object>;
                        string id = Http.Str(d, "id"), name = Http.Str(d, "displayName");
                        if (!string.IsNullOrEmpty(id) && !string.IsNullOrEmpty(name)) names[id] = name;
                    }
                url = GraphLinks.Next(r);
            }
            // Not in use by the window (IntuneLookup reads the names there and says when a list was cut).
            return names;
        }
    }

    // Turns snapshots of states into observations, so a state read again unchanged adds nothing to the timeline.
    public sealed class SnapshotDiff
    {
        readonly Dictionary<string, string> last = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public bool Changed(string key, string signature)
        {
            string old;
            if (last.TryGetValue(key, out old) && old == signature) return false;
            last[key] = signature;
            return true;
        }
    }

    // ---------- Microsoft Graph ----------

    public sealed class DeviceCode
    {
        public string Code;
        public string UserCode;
        public string VerificationUri;
        public int Interval = 5;
        public int ExpiresIn = 900;
        // Set for a sign-in in the browser: the code is then not used, and VerificationUri is the address that was opened.
        public BrowserLogin Browser;
        // Why this is a code when the browser was meant, or null.
        public string Notice;

        public bool IsBrowser
        {
            get { return Browser != null; }
        }
    }

    public class GraphException : Exception
    {
        public readonly int Status;
        // Graph asked to wait this long (HTTP 429 or 503 with Retry-After), already cut to a sensible length.
        public TimeSpan? RetryAfter;
        // The code Graph put in the error ("Forbidden", "BadRequest", ...), or null when the answer had none.
        public string Code;
        // The address that was read and Graph's message as it came, for Copy diagnostics. Never shown as the main text.
        public string Request, Raw;
        // Intune does not serve the tenant (no licence, or the wrong tenant): the same request gets the same answer every time.
        public bool NotForTenant;

        public GraphException(string message) : base(message) { }

        public GraphException(string message, int status) : base(message)
        {
            Status = status;
        }
    }

    public interface IGraph
    {
        Dictionary<string, object> Get(string url);
        // Asks Graph something with a JSON body ($batch and the report calls). It never changes anything in the tenant:
        // only reads use it. It goes through the same throttle state and sign-in renewal as Get.
        Dictionary<string, object> Post(string url, string body);
    }

    // Read-only Microsoft Graph sign-in with the device code flow, the same way PolicyVice signs in. The access token is
    // kept in memory and renewed with the refresh token, which the window keeps encrypted per customer until Sign out.
    public sealed class GraphClient : IGraph
    {
        // Microsoft Graph Command Line Tools, the app Microsoft Graph PowerShell signs in with.
        public const string DefaultClientId = "14d82eec-204b-4c2f-b7e8-296a70dab67e";
        public const string Scope = "https://graph.microsoft.com/DeviceManagementManagedDevices.Read.All";
        // Reading the names of platform scripts needs a permission of its own.
        public const string ScriptScope = "https://graph.microsoft.com/DeviceManagementScripts.Read.All";
        public string Scopes = Scope;

        public bool CanReadScripts
        {
            get { return Scopes.IndexOf(ScriptScope, StringComparison.OrdinalIgnoreCase) >= 0; }
        }

        // The permissions the Mobile page reads with, besides the one for managed devices.
        public const string MobileAppsScope = "https://graph.microsoft.com/DeviceManagementApps.Read.All";
        public const string MobileConfigScope = "https://graph.microsoft.com/DeviceManagementConfiguration.Read.All";
        public const string MobileServiceScope = "https://graph.microsoft.com/DeviceManagementServiceConfig.Read.All";

        // True when the sign-in has the permissions that app and profile status of phones and tablets needs.
        public bool CanReadMobile
        {
            get
            {
                return Scopes.IndexOf(Scope, StringComparison.OrdinalIgnoreCase) >= 0
                    && Scopes.IndexOf(MobileAppsScope, StringComparison.OrdinalIgnoreCase) >= 0
                    && Scopes.IndexOf(MobileConfigScope, StringComparison.OrdinalIgnoreCase) >= 0;
            }
        }

        public readonly string ClientId;
        public readonly string Tenant;
        string access, refresh;
        DateTime expires;
        bool closed;
        // Why Microsoft refused to renew this sign-in, or null. A new sign-in is needed then, except when the refusal came from
        // where this PC is (another network), so it is asked again, but not at every read.
        string expiredWhy;
        int expiredAt;
        public int ExpiredRetryMs = 5 * 60 * 1000;
        readonly object gate = new object();
        public string Account;
        // The ID of the tenant the token is for, once it is known. A sign-in stays in one tenant.
        public string TenantId;

        public GraphClient(string clientId, string tenant)
        {
            ClientId = IsGuid(clientId) ? clientId.Trim('{', '}') : DefaultClientId;
            Tenant = string.IsNullOrEmpty(tenant) ? "organizations" : tenant.Trim();
        }

        public bool SignedIn
        {
            get { return access != null || refresh != null; }
        }

        // The message of a sign-in that has ended (see TokenRenewal), or null while it is good.
        public string ExpiredText
        {
            get { lock (gate) return expiredWhy; }
        }

        // Raised with the new refresh token whenever Microsoft hands out one, so a kept sign-in stays current.
        public Action<string> TokenChanged;

        public string RefreshToken
        {
            get { lock (gate) return refresh; }
        }

        // Hands the refresh token to save now and at every renewal, until Detach or Close.
        public void Follow(Action<string> save)
        {
            lock (gate)
            {
                if (closed) return;
                TokenChanged = save;
                if (!string.IsNullOrEmpty(refresh)) save(refresh);
            }
        }

        // The sign-in goes on working, for a device that is still watched, but its new tokens are not kept any more.
        public void Detach()
        {
            lock (gate) TokenChanged = null;
        }

        // Signed out: the tokens are gone, and a renewal that is under way is refused when its answer comes. Take holds the
        // same lock while it saves a token, so nothing is written after this returns.
        public void Close()
        {
            lock (gate)
            {
                closed = true;
                access = refresh = null;
                TokenChanged = null;
            }
            browser.Cancel();
        }

        // A sign-in kept from an earlier start. The first call to Graph gets a fresh access token with it.
        public static GraphClient Resume(string clientId, string tenant, string scopes, string refreshToken, string account)
        {
            GraphClient g = new GraphClient(clientId, tenant);
            if (!string.IsNullOrEmpty(scopes)) g.Scopes = scopes;
            g.refresh = refreshToken;
            g.Account = account;
            return g;
        }

        // The only place the access token is sent: it is a token for Microsoft Graph, and a link Graph returns, such as
        // @odata.nextLink, is followed only when it points there too.
        public const string GraphHost = "graph.microsoft.com";

        public static bool IsGraphUrl(string url)
        {
            Uri u;
            return !string.IsNullOrEmpty(url) && Uri.TryCreate(url, UriKind.Absolute, out u) && u.Scheme == Uri.UriSchemeHttps
                && string.Equals(u.Host, GraphHost, StringComparison.OrdinalIgnoreCase) && u.IsDefaultPort && string.IsNullOrEmpty(u.UserInfo);
        }

        public const string DefaultVerificationUri = "https://microsoft.com/devicelogin";

        // The sign-in page the window opens in the browser: an https page of Microsoft, else the usual one.
        public static string SafeVerificationUri(string url)
        {
            Uri u;
            if (string.IsNullOrEmpty(url) || !Uri.TryCreate(url, UriKind.Absolute, out u) || u.Scheme != Uri.UriSchemeHttps || !u.IsDefaultPort
                || !string.IsNullOrEmpty(u.UserInfo)) return DefaultVerificationUri;
            string h = u.Host.ToLowerInvariant();
            foreach (string d in new string[] { "microsoft.com", "microsoftonline.com", "microsoftonline.us", "microsoft.us", "chinacloudapi.cn", "microsoftonline.cn" })
                if (h == d || h.EndsWith("." + d, StringComparison.Ordinal))
                    // The window hands the page to Windows: only a sign-in page LaunchGuard opens is taken.
                    return LaunchGuard.IsWebLink(u.AbsoluteUri) ? u.AbsoluteUri : DefaultVerificationUri;
            return DefaultVerificationUri;
        }

        public static bool IsGuid(string s)
        {
            Guid g;
            return !string.IsNullOrEmpty(s) && Guid.TryParse(s.Trim('{', '}'), out g);
        }

        string Authority
        {
            get { return "https://login.microsoftonline.com/" + Uri.EscapeDataString(Tenant) + "/oauth2/v2.0/"; }
        }

        readonly BrowserAuth browser = new BrowserAuth();

        public Action<DeviceCode> CodeShown
        {
            get { return browser.CodeShown; }
            set { browser.CodeShown = value; }
        }

        public string LoginHint
        {
            get { return browser.LoginHint; }
            set { browser.LoginHint = value; }
        }

        // The browser asks which account to use, even when it could sign in by itself.
        public bool AskAccount
        {
            get { return browser.SelectAccountFirst; }
            set { browser.SelectAccountFirst = value; }
        }

        // Signs in with the browser when the setting says so, else with a code. Check IsBrowser of the answer.
        public DeviceCode Begin()
        {
            browser.Kind = "graph";
            return browser.Begin(null, Tenant, ClientId, Scopes, Start);
        }

        public bool UseCode() { return browser.UseCode(); }
        public bool UseAnotherAccount() { return browser.UseAnotherAccount(); }
        public bool Reopen() { return browser.Reopen(); }
        public void CancelBrowser() { browser.Cancel(); }

        BrowserHost Host()
        {
            BrowserHost h = new BrowserHost();
            h.Post = delegate (string url, string form) { return Http.Post(url, form); };
            h.Take = Take;
            h.StartCode = Start;
            h.WaitCode = Wait;
            h.Fail = delegate (string m) { return new GraphException(m); };
            h.App = SetupErrors.AppName(ClientId);
            h.Perms = SetupErrors.Permissions(Scopes);
            return h;
        }

        public DeviceCode Start()
        {
            Dictionary<string, object> r = Http.Post(Authority + "devicecode", "client_id=" + Uri.EscapeDataString(ClientId) + "&scope=" + Uri.EscapeDataString(Scopes + " offline_access"));
            string err = Http.Str(r, "error_description") ?? Http.Str(r, "error");
            if (err != null) throw new GraphException(err);
            DeviceCode d = new DeviceCode();
            d.Code = Http.Str(r, "device_code");
            d.UserCode = Http.Str(r, "user_code");
            d.VerificationUri = SafeVerificationUri(Http.Str(r, "verification_uri"));
            long? i = ImeJson.Long(ImeJson.Get(r, "interval"));
            long? e = ImeJson.Long(ImeJson.Get(r, "expires_in"));
            // A wait the answer made huge would never end, or overflow the date it is added to.
            if (i.HasValue && i.Value > 0) d.Interval = (int)Math.Min(i.Value, WebLinks.MaxInterval);
            if (e.HasValue && e.Value > 0) d.ExpiresIn = (int)Math.Min(e.Value, WebLinks.MaxExpires);
            if (string.IsNullOrEmpty(d.Code) || string.IsNullOrEmpty(d.UserCode)) throw new GraphException("The sign-in service did not return a code.");
            return d;
        }

        // Waits until the user has signed in on the sign-in page.
        public void Wait(DeviceCode d, WaitHandle cancel)
        {
            if (d.Browser != null)
            {
                browser.Wait(d, cancel, Host());
                SignInHints.Remember("graph", Account);
                return;
            }
            DateTime until = DateTime.UtcNow.AddSeconds(Math.Max(1, Math.Min(d.ExpiresIn, WebLinks.MaxExpires)));
            int interval = Math.Max(0, Math.Min(d.Interval, WebLinks.MaxInterval));
            while (DateTime.UtcNow < until)
            {
                if (cancel.WaitOne(TimeSpan.FromSeconds(interval))) throw new OperationCanceledException();
                Dictionary<string, object> r = Http.Post(Authority + "token",
                    "grant_type=urn%3Aietf%3Aparams%3Aoauth%3Agrant-type%3Adevice_code&client_id=" + Uri.EscapeDataString(ClientId) + "&device_code=" + Uri.EscapeDataString(d.Code));
                if (Take(r)) return;
                string err = Http.Str(r, "error");
                if (err == "authorization_pending") continue;
                if (err == "slow_down") { interval = Math.Min(interval + 5, WebLinks.MaxInterval); continue; }
                if (err == "expired_token") throw new GraphException("The code expired. Start again.");
                if (err == "authorization_declined" || err == "access_denied") throw new GraphException("The sign-in was declined.");
                throw new GraphException(Http.Str(r, "error_description") ?? err ?? "The sign-in failed.");
            }
            throw new GraphException("The code expired. Start again.");
        }

        bool Take(Dictionary<string, object> r)
        {
            string token = Http.Str(r, "access_token");
            if (string.IsNullOrEmpty(token)) return false;
            lock (gate)
            {
                if (closed) return false;
                string tid = AddCustomerRun.TenantOf(token);
                if (!GraphClient.IsGuid(tid)) tid = null;
                if (tid != null && TenantId != null && !string.Equals(tid, TenantId, StringComparison.OrdinalIgnoreCase)) return false;
                if (tid != null) TenantId = tid;
                access = token;
                denied = false;
                renewedUtc = Gate.Clock();
                expiredWhy = null;
                if (Account == null) Account = AccountFrom(token);
                string rt = Http.Str(r, "refresh_token");
                if (!string.IsNullOrEmpty(rt) && rt != refresh)
                {
                    refresh = rt;
                    Action<string> changed = TokenChanged;
                    if (changed != null) { try { changed(rt); } catch (Exception) { } }
                }
                long? e = ImeJson.Long(ImeJson.Get(r, "expires_in"));
                // A lifetime the answer made huge or negative would overflow the date, or keep a token past its end.
                expires = DateTime.UtcNow.AddSeconds(Math.Max(0, Math.Min(e ?? 3600, 86400)) - 120);
            }
            return true;
        }

        // The account name from the token, for the window. The token is not checked here; Graph checks it.
        static string AccountFrom(string jwt)
        {
            try
            {
                string[] parts = jwt.Split('.');
                if (parts.Length < 2) return null;
                string p = parts[1].Replace('-', '+').Replace('_', '/');
                while (p.Length % 4 != 0) p += "=";
                Dictionary<string, object> c = ImeJson.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(p))) as Dictionary<string, object>;
                return Http.Str(c, "upn") ?? Http.Str(c, "unique_name") ?? Http.Str(c, "preferred_username");
            }
            catch (Exception) { return null; }
        }

        void Renew()
        {
            string rt;
            lock (gate)
            {
                if (closed) throw new GraphException("Signed out. Sign in again.");
                if (expiredWhy != null && unchecked(Environment.TickCount - expiredAt) < ExpiredRetryMs) throw new GraphException(expiredWhy);
                rt = refresh;
            }
            if (rt == null) throw new GraphException("The sign-in has expired. Sign in again.");
            int status;
            string retry;
            Dictionary<string, object> r = SendForm(Authority + "token",
                "grant_type=refresh_token&client_id=" + Uri.EscapeDataString(ClientId) + "&refresh_token=" + Uri.EscapeDataString(rt) + "&scope=" + Uri.EscapeDataString(Scopes + " offline_access"), out status, out retry);
            if (Take(r)) return;
            lock (gate) if (closed) throw new GraphException("Signed out. Sign in again.");
            GraphException problem = TokenRenewal.Problem(r, status, retry, DateTime.UtcNow, SetupErrors.AppName(ClientId), SetupErrors.Permissions(Scopes));
            // A busy service is no refusal. Another thread may have renewed the sign-in meanwhile.
            if (!(problem is GraphWaitException) && TokenRenewal.NeedsSignIn(r)) 
                lock (gate) if (rt == refresh) { expiredWhy = problem.Message; expiredAt = Environment.TickCount; }
            throw problem;
        }

        // ---------- a role that came or went ----------

        // The roles of the account travel in the access token, which lives about an hour. After a refusal (HTTP 403) the next read
        // gets a new token first, so a role that was just activated in PIM counts within minutes. While the refusals go on, the
        // token is renewed less and less often, unless the person asks.
        bool denied;
        int deniedInRow;
        DateTime renewedUtc = DateTime.MinValue;
        public static readonly TimeSpan DeniedFirst = TimeSpan.FromMinutes(1), DeniedMost = TimeSpan.FromMinutes(10);

        // A read was refused with HTTP 403. A batch tells it here for the calls inside it.
        public void NoteDenied()
        {
            lock (gate) denied = true;
        }

        bool RenewAfterDenied()
        {
            lock (gate)
            {
                if (!denied || refresh == null || expiredWhy != null) return false;
                double min = Math.Min(DeniedMost.TotalMinutes, DeniedFirst.TotalMinutes * Math.Pow(2, Math.Min(deniedInRow, 10)));
                if (renewedUtc != DateTime.MinValue && Gate.Clock() - renewedUtc < TimeSpan.FromMinutes(min)) return false;
                deniedInRow++;
                return true;
            }
        }

        // The person pressed Refresh: a wait Graph asked for does not hold this read back, and after a refusal it gets a new
        // access token first. Not more than once in 30 seconds. False when it was pressed again too soon.
        public bool TryNow()
        {
            if (!Gate.Lift()) return false;
            lock (gate)
            {
                deniedInRow = 0;
                if (denied && Gate.Clock() - renewedUtc >= GraphGate.LiftEvery) renewedUtc = DateTime.MinValue;
            }
            return true;
        }

        // ---------- how often Graph asked to wait ----------

        readonly List<DateTime> waits = new List<DateTime>();
        // Throttled answers in a row, for a wait Graph gives no time for.
        int waitsInRow;

        // Graph answered HTTP 429. A batch tells it here for the calls inside it.
        public void NoteThrottled()
        {
            lock (waits)
            {
                DateTime now = Gate.Clock();
                waits.RemoveAll(delegate (DateTime t) { return now - t >= TimeSpan.FromHours(1) || t > now; });
                waits.Add(now);
            }
        }

        // One sentence when the default sign-in app was told to wait three times within an hour, else null: its request limit is
        // shared with everything else that signs in with it.
        public string SharedLimitText
        {
            get
            {
                if (!string.Equals(ClientId, DefaultClientId, StringComparison.OrdinalIgnoreCase)) return null;
                lock (waits)
                {
                    DateTime now = Gate.Clock();
                    return waits.FindAll(delegate (DateTime t) { return now - t < TimeSpan.FromHours(1); }).Count >= 3 ? GraphClientErrors.SharedLimit : null;
                }
            }
        }

        public Dictionary<string, object> Get(string url)
        {
            return Get(url, GraphPriority.Watch);
        }

        // One throttle state for every read on this sign-in (see GraphGate).
        public readonly GraphGate Gate = new GraphGate();

        // How a read is sent; tests put a fake Graph here.
        public delegate Dictionary<string, object> Sender(string url, string token, out int status, out string retryAfter);
        public Sender Send = Http.Get;

        // How a call with a body is sent; tests put a fake Graph here.
        public delegate Dictionary<string, object> BodySender(string url, string token, string body, out int status, out string retryAfter);
        public BodySender SendBody = Http.PostJson;

        // How the sign-in is renewed; tests put a fake sign-in service here.
        public delegate Dictionary<string, object> FormSender(string url, string form, out int status, out string retryAfter);
        public FormSender SendForm = Http.Post;

        // A signed-in client that sends its reads to send. For tests.
        internal static GraphClient ForTest(Sender send)
        {
            return ForTest(send, null);
        }

        internal static GraphClient ForTest(Sender send, BodySender sendBody)
        {
            GraphClient g = new GraphClient(null, null);
            g.access = "test";
            g.expires = DateTime.MaxValue;
            g.Send = send;
            if (sendBody != null) g.SendBody = sendBody;
            return g;
        }

        public Dictionary<string, object> Post(string url, string body)
        {
            return Post(url, body, GraphPriority.Watch);
        }

        public Dictionary<string, object> Post(string url, string body, GraphPriority priority)
        {
            return Call(url, body ?? "{}", true, priority);
        }

        public Dictionary<string, object> Get(string url, GraphPriority priority)
        {
            return Call(url, null, false, priority);
        }

        Dictionary<string, object> Dispatch(string url, string body, bool post, out int status, out string retry)
        {
            return post ? SendBody(url, access, body, out status, out retry) : Send(url, access, out status, out retry);
        }

        Dictionary<string, object> Call(string url, string body, bool post, GraphPriority priority)
        {
            if (!IsGraphUrl(url)) throw new GraphException("TrackVice only sends the sign-in to " + GraphHost + ", not to " + Txt.Short(url, 120) + ".");
            if (access == null && refresh == null) throw new GraphException("Not signed in.");
            Gate.Enter(priority, MaxInlineWait);
            if (access == null || DateTime.UtcNow > expires) Renew();
            else if (RenewAfterDenied())
            {
                // The token in hand is still good when the sign-in service is busy.
                try { Renew(); }
                catch (GraphWaitException) { }
            }
            int status;
            string retry;
            Dictionary<string, object> r = Dispatch(url, body, post, out status, out retry);
            if (status == 401)
            {
                Renew();
                r = Dispatch(url, body, post, out status, out retry);
            }
            // Throttled: every reader of this sign-in waits (Gate). A short wait is waited here, once, by a Watch read; a
            // longer one, and any wait of a Names read, goes back to the caller, who reads again later.
            TimeSpan? wait = Waits(status, retry);
            if (wait.HasValue && wait.Value <= MaxInlineWait && priority == GraphPriority.Watch)
            {
                Throttles++;
                Gate.Sleep(wait.Value);
                r = Dispatch(url, body, post, out status, out retry);
                wait = Waits(status, retry);
            }
            string err = Error(url, r, status);
            if (err != null)
            {
                string code = ErrorCode(r), raw = RawMessage(r);
                if (wait.HasValue)
                {
                    Throttles++;
                    string specific = Sentence(err);
                    if (specific != null && IsGeneric(specific)) specific = null;
                    GraphWaitException w = new GraphWaitException((status == 504 ? GraphClientErrors.WaitWords(504) : "Microsoft Graph asked TrackVice to wait") + " (HTTP " + status + ")." + (specific != null ? " " + specific : ""), status, Gate.Clock().Add(wait.Value), wait.Value);
                    w.Code = code;
                    w.Request = url;
                    w.Raw = raw;
                    throw w;
                }
                GraphException ge = new GraphException(err, status);
                ge.Code = code;
                ge.Request = url;
                ge.Raw = raw;
                ge.NotForTenant = GraphClientErrors.IsNotForTenant(raw);
                if (status == 403) NoteDenied();
                throw ge;
            }
            return r;
        }

        // The wait an answer asks for, or null. Every reader of this sign-in then waits.
        TimeSpan? Waits(int status, string retry)
        {
            TimeSpan? w = TrackVice.RetryAfter.ForGraph(status, retry, Gate.Clock(), waitsInRow);
            if (!w.HasValue) { waitsInRow = 0; return null; }
            waitsInRow++;
            if (status == 429) NoteThrottled();
            Gate.Block(w.Value, status);
            return w;
        }

        static string RawMessage(Dictionary<string, object> r)
        {
            return Http.Str(ImeJson.Get(r, "error") as Dictionary<string, object>, "message");
        }

        static string ErrorCode(Dictionary<string, object> r)
        {
            Dictionary<string, object> e = ImeJson.Get(r, "error") as Dictionary<string, object>;
            return e == null ? null : Http.Str(e, "code");
        }

        // Graph's catch-all text for a throttled read says nothing the status does not.
        internal static bool IsGeneric(string s)
        {
            string t = (s ?? "").Trim().TrimEnd('.').Trim();
            return t.Length == 0 || t.Equals("An error has occurred", StringComparison.OrdinalIgnoreCase);
        }

        // The message as a sentence: a full stop is added when it has no end mark. Null stays null.
        public static string Sentence(string msg)
        {
            if (string.IsNullOrEmpty(msg)) return msg;
            string m = msg.Trim();
            if (m.Length == 0) return m;
            char c = m[m.Length - 1];
            return c == '.' || c == '!' || c == '?' ? m : m + ".";
        }

        // The longest wait for Graph inside one read; a longer one is left to the refresh to wait for.
        public static readonly TimeSpan MaxInlineWait = TimeSpan.FromSeconds(10);
        // How often Graph has asked this sign-in to wait.
        public int Throttles;

        string Error(string url, Dictionary<string, object> r, int status)
        {
            Dictionary<string, object> e = ImeJson.Get(r, "error") as Dictionary<string, object>;
            if (e == null) return status == 403 ? GraphClientErrors.Denied(url, null, Scopes) : status >= 400 ? "Microsoft Graph answered HTTP " + status + "." : null;
            string code = Http.Str(e, "code"), msg = Http.Str(e, "message");
            if (status == 403 || code == "Forbidden" || code == "Authorization_RequestDenied")
                return GraphClientErrors.Denied(url, msg, Scopes);
            if (GraphClientErrors.IsNotForTenant(msg)) return GraphClientErrors.NotForTenant;
            msg = Clean(msg);
            return !string.IsNullOrEmpty(msg) ? msg : code ?? "Microsoft Graph answered HTTP " + status + ".";
        }

        // Intune puts its own JSON in the message, ending with an operation ID and a time: only the sentence is kept.
        public static string Clean(string msg)
        {
            if (string.IsNullOrEmpty(msg)) return msg;
            string m = msg.Trim();
            if (m.StartsWith("{"))
            {
                try
                {
                    Dictionary<string, object> inner = ImeJson.Parse(m) as Dictionary<string, object>;
                    string s = Http.Str(inner, "Message") ?? Http.Str(inner, "message");
                    if (!string.IsNullOrEmpty(s)) m = s;
                }
                catch (Exception) { }
            }
            // JSON that is not understood is no text for a person: Copy diagnostics has it.
            if (m.StartsWith("{")) return "";
            int op = m.IndexOf(" - Operation ID", StringComparison.OrdinalIgnoreCase);
            if (op > 0) m = m.Substring(0, op);
            return Txt.Short(m.Trim(), 200);
        }
    }

    public static class Http
    {
        // The most of an answer of Microsoft Graph or the sign-in service that is read. A page of a list is far smaller.
        public const int MaxReply = 32 * 1024 * 1024;

        // The text to its end, or null when it holds more than max characters.
        public static string ReadCapped(TextReader r, int max)
        {
            StringBuilder b = new StringBuilder();
            char[] buf = new char[8192];
            int n;
            while ((n = r.Read(buf, 0, buf.Length)) > 0)
            {
                if (b.Length + n > max) return null;
                b.Append(buf, 0, n);
            }
            return b.ToString();
        }

        public static string Str(Dictionary<string, object> d, string key)
        {
            if (d == null) return null;
            object v = ImeJson.Get(d, key);
            return v == null ? null : Convert.ToString(v, CultureInfo.InvariantCulture);
        }

        public static HttpWebRequest Request(string url)
        {
            // TLS 1.2 only of what .NET Framework 4.5 offers: SSL 3.0, TLS 1.0 and 1.1 are taken out.
            NetSafety.UseStrongTls();
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            // A token, a signed link or an alert link goes with most requests: a redirect would hand it to another host.
            // A caller that may follow one says so itself (HttpWeb.Send), and only for a call without a token.
            req.AllowAutoRedirect = false;
            req.Timeout = 60000;
            req.ReadWriteTimeout = 60000;
            req.UserAgent = "TrackVice/" + Program.Version;
            Tune(req);
            try
            {
                req.Proxy = WebRequest.GetSystemWebProxy();
                req.Proxy.Credentials = CredentialCache.DefaultCredentials;
            }
            catch (Exception) { }
            // The agent on a device may have moved to the WinHTTP proxy after the system's failed (ProxyChoice).
            ProxyChoice choice = ProxyChoice.Active;
            IWebProxy other = choice == null ? null : choice.Current;
            if (other != null) req.Proxy = other;
            return req;
        }

        // How many connections to one host are kept open: the viewer reads a few sessions at the same time (Overview).
        public const int ConnectionsPerHost = 8;

        // Connections are kept open and reused (keep-alive is on by default), with room for a few reads at once. Small
        // requests are sent at once instead of waiting for more to send (Nagle), and a body is sent without first asking
        // whether the server wants it (Expect: 100-continue), which saves a round trip.
        public static void Tune(HttpWebRequest req)
        {
            try
            {
                req.KeepAlive = true;
                ServicePoint sp = req.ServicePoint;
                if (sp.ConnectionLimit < ConnectionsPerHost) sp.ConnectionLimit = ConnectionsPerHost;
                sp.Expect100Continue = false;
                sp.UseNagleAlgorithm = false;
            }
            catch (Exception) { }
        }

        public static Dictionary<string, object> Post(string url, string form)
        {
            int status;
            string retry;
            return Post(url, form, out status, out retry);
        }

        public static Dictionary<string, object> Post(string url, string form, out int status, out string retryAfter)
        {
            HttpWebRequest req = Request(url);
            req.Method = "POST";
            req.ContentType = "application/x-www-form-urlencoded";
            byte[] body = Encoding.UTF8.GetBytes(form);
            req.ContentLength = body.Length;
            using (Stream s = req.GetRequestStream()) s.Write(body, 0, body.Length);
            return Send(req, out status, out retryAfter);
        }

        // A call with a JSON body and the token. For $batch and the report calls, which only read.
        public static Dictionary<string, object> PostJson(string url, string token, string json, out int status, out string retryAfter)
        {
            HttpWebRequest req = Request(url);
            req.Method = "POST";
            req.Accept = "application/json";
            req.ContentType = "application/json";
            req.Headers[HttpRequestHeader.Authorization] = "Bearer " + token;
            byte[] body = Encoding.UTF8.GetBytes(json ?? "{}");
            req.ContentLength = body.Length;
            using (Stream st = req.GetRequestStream()) st.Write(body, 0, body.Length);
            return Send(req, out status, out retryAfter);
        }

        public static Dictionary<string, object> Get(string url, string token, out int status)
        {
            string retry;
            return Get(url, token, out status, out retry);
        }

        // retryAfter: the Retry-After header of the answer, as it came, or null.
        public static Dictionary<string, object> Get(string url, string token, out int status, out string retryAfter)
        {
            HttpWebRequest req = Request(url);
            req.Method = "GET";
            req.Accept = "application/json";
            req.Headers[HttpRequestHeader.Authorization] = "Bearer " + token;
            return Send(req, out status, out retryAfter);
        }

        // Returns the JSON body also for error responses, which carry the error code.
        static Dictionary<string, object> Send(HttpWebRequest req, out int status, out string retryAfter)
        {
            HttpWebResponse resp;
            try { resp = (HttpWebResponse)req.GetResponse(); }
            catch (WebException ex)
            {
                resp = ex.Response as HttpWebResponse;
                if (resp == null) throw new GraphException("Could not reach " + req.RequestUri.Host + ": " + ex.Message);
            }
            using (resp)
            using (StreamReader r = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
            {
                status = (int)resp.StatusCode;
                retryAfter = resp.Headers["Retry-After"];
                string text = ReadCapped(r, MaxReply);
                if (text == null) throw new GraphException("The answer from " + req.RequestUri.Host + " is larger than " + (MaxReply / 1048576) + " MB. It was not read.", status);
                Dictionary<string, object> d = text.Trim().Length == 0 ? null : ImeJson.Parse(text) as Dictionary<string, object>;
                if (d == null)
                {
                    // 401 and a throttled answer may come without JSON: the caller looks at the status.
                    if (status == 401 || status == 429 || status == 503 || status == 504) return new Dictionary<string, object>();
                    throw new GraphException("Unexpected answer from " + req.RequestUri.Host + " (HTTP " + status + ").", status);
                }
                return d;
            }
        }
    }

    // ---------- Autopilot in Intune ----------

    // Autopilot deployments from Intune: GET beta/deviceManagement/autopilotEvents, and per deployment its
    // policyStatusDetails (apps and policies the device reported). This is what Intune's Autopilot deployments
    // report shows. It is a beta API and only as current as the device's last report to Intune.
    public sealed class IntuneCatalog : IRemoteCatalog
    {
        public const string EventsUrl = "https://graph.microsoft.com/beta/deviceManagement/autopilotEvents";
        // The fields TrackVice reads of a deployment, in the list and the device view: the list asks only for these.
        public static readonly string[] Fields =
        {
            "id", "deviceId", "deviceSerialNumber", "managedDeviceName", "userPrincipalName", "windowsAutopilotDeploymentProfileDisplayName",
            "windows10EnrollmentCompletionPageConfigurationDisplayName", "enrollmentType", "osVersion", "enrollmentState",
            "deploymentState", "deviceSetupStatus", "accountSetupStatus", "deploymentStartDateTime", "enrollmentStartDateTime",
            "deploymentEndDateTime", "eventDateTime", "deviceRegisteredDateTime", "deviceSetupDuration", "accountSetupDuration",
            "deploymentDuration", "deploymentTotalDuration", "enrollmentFailureDetails",
        };

        // Set when Graph refused $select on autopilotEvents once: from then on the whole records are read.
        public static volatile bool SelectRefused;

        public static string ListUrl
        {
            get { return SelectRefused ? EventsUrl : EventsUrl + "?$select=" + string.Join(",", Fields); }
        }

        // The first page of the list, with $select, and without when Graph does not take it (HTTP 400).
        public static Dictionary<string, object> FirstPage(IGraph g)
        {
            if (SelectRefused) return g.Get(EventsUrl);
            try { return g.Get(ListUrl); }
            catch (GraphException ex)
            {
                if (ex.Status != 400) throw;
                SelectRefused = true;
                return g.Get(EventsUrl);
            }
        }

        // Every page of the list, at most maxPages.
        public static List<Dictionary<string, object>> All(IGraph g, int maxPages)
        {
            bool cut;
            return All(g, maxPages, out cut);
        }

        // cut: there are more pages than were read.
        public static List<Dictionary<string, object>> All(IGraph g, int maxPages, out bool cut)
        {
            cut = false;
            List<Dictionary<string, object>> l = new List<Dictionary<string, object>>();
            Dictionary<string, object> r = FirstPage(g);
            for (int pages = 1; r != null; pages++)
            {
                List<object> value = ImeJson.Get(r, "value") as List<object>;
                if (value != null) foreach (object o in value) { Dictionary<string, object> e = o as Dictionary<string, object>; if (e != null) l.Add(e); }
                string next = GraphLinks.Next(r);
                if (string.IsNullOrEmpty(next)) break;
                if (pages >= maxPages) { cut = true; break; }
                r = g.Get(next);
            }
            return l;
        }

        readonly IGraph graph;
        readonly Dictionary<string, Dictionary<string, object>> raw = new Dictionary<string, Dictionary<string, object>>(StringComparer.OrdinalIgnoreCase);
        public int MaxPages = RemoteIntuneList.PagesAtOnce;
        public Func<DateTime> Clock = delegate { return DateTime.UtcNow; };
        // What was read of the list, and what to say about it (RemoteIntuneList.Note).
        public readonly RemoteIntuneList Pages;

        public IntuneCatalog(IGraph g)
        {
            graph = g;
            Pages = new RemoteIntuneList(g);
        }

        public string Title
        {
            get { return "Autopilot in Intune"; }
        }

        public string Source
        {
            get { GraphClient c = graph as GraphClient; return c != null && c.Account != null ? "Signed in as " + c.Account : "Microsoft Graph"; }
        }

        public int RefreshSeconds
        {
            get { return 60; }
        }

        public List<RemoteDeployment> List(DateTime sinceUtc)
        {
            List<RemoteDeployment> list = new List<RemoteDeployment>();
            Pages.MaxPages = MaxPages;
            Pages.Clock = Clock;
            foreach (Dictionary<string, object> e in Pages.Read())
            {
                RemoteDeployment d = ToDeployment(e);
                if (d == null) continue;
                DateTime when = d.StartUtc ?? d.LastUtc;
                if (when < sinceUtc) continue;
                lock (raw) raw[d.Key] = e;
                list.Add(d);
            }
            // A device that was reset or reinstalled shows its latest try; an older one that never ended is marked replaced.
            List<RemoteDeployment> result = IntuneNews.Shape(list, Clock());
            result.Sort(Order);
            return result;
        }

        // Running first, then newest first.
        public static int Order(RemoteDeployment a, RemoteDeployment b)
        {
            bool ra = States.IsActive(a.State), rb = States.IsActive(b.State);
            if (ra != rb) return ra ? -1 : 1;
            return (b.StartUtc ?? b.LastUtc).CompareTo(a.StartUtc ?? a.LastUtc);
        }

        public IRemoteFeed Open(RemoteDeployment d)
        {
            Dictionary<string, object> seed;
            lock (raw) raw.TryGetValue(d.Key, out seed);
            return new IntuneFeed(graph, d.Key, seed);
        }

        public static RemoteDeployment ToDeployment(Dictionary<string, object> e)
        {
            string id = Http.Str(e, "id");
            if (string.IsNullOrEmpty(id)) return null;
            RemoteDeployment d = new RemoteDeployment();
            d.Key = id;
            d.Serial = Http.Str(e, "deviceSerialNumber");
            d.DeviceId = Http.Str(e, "deviceId");
            if (d.DeviceId != null && (!GraphClient.IsGuid(d.DeviceId) || d.DeviceId.Trim('{', '}') == Guid.Empty.ToString())) d.DeviceId = null;
            d.Device = Name(Http.Str(e, "managedDeviceName"), d.Serial, id);
            d.User = Http.Str(e, "userPrincipalName");
            d.EnrollUser = d.User;
            d.Profile = Http.Str(e, "windowsAutopilotDeploymentProfileDisplayName");
            string st = Http.Str(e, "deploymentState");
            d.State = DeploymentState(st);
            d.StateText = DeploymentText(st);
            d.StartUtc = Time(e, "deploymentStartDateTime") ?? Time(e, "enrollmentStartDateTime");
            d.EndUtc = Time(e, "deploymentEndDateTime");
            DateTime last = IntuneNews.Last(e, null, DateTime.MaxValue);
            d.LastUtc = last.Year > 2000 ? last : DateTime.UtcNow;
            d.Detail = Http.Str(e, "enrollmentFailureDetails");
            return d.Clean();
        }

        // The name to show: the name in Intune, and until Intune has one, the serial number. A GUID is not a name: Intune
        // puts one there before the device is registered.
        public static string Name(string managedName, string serial, string id)
        {
            string n = (managedName ?? "").Trim();
            if (n.Length > 0 && !GraphClient.IsGuid(n)) return n;
            string sn = (serial ?? "").Trim();
            if (sn.Length > 0) return "Serial " + sn;
            return n.Length > 0 ? n : id;
        }

        // Graph sends 0001-01-01 for times it does not have.
        public static DateTime? Time(Dictionary<string, object> e, string key)
        {
            string s = Http.Str(e, key);
            DateTime t;
            if (string.IsNullOrEmpty(s) || !DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out t)) return null;
            return t.Year < 2000 ? (DateTime?)null : DateTime.SpecifyKind(t, DateTimeKind.Utc);
        }

        public static State DeploymentState(string s)
        {
            switch ((s ?? "").ToLowerInvariant())
            {
                case "success": case "successonretry": return State.Succeeded;
                case "successwithtimeout": return State.Succeeded;
                case "inprogress": return State.Installing;
                case "failure": return State.Failed;
                case "notattempted": return State.Pending;
                case "disabled": return State.Skipped;
                default: return State.Unknown;
            }
        }

        public static string DeploymentText(string s)
        {
            switch ((s ?? "").ToLowerInvariant())
            {
                case "success": return "Succeeded";
                case "successonretry": return "Succeeded on a retry";
                case "successwithtimeout": return "Succeeded, the ESP timed out";
                case "inprogress": return "In progress";
                case "failure": return "Failed";
                case "notattempted": return "Not started";
                case "disabled": return "Turned off";
                default: return "Unknown";
            }
        }

        // complianceStatus: unknown, compliant, installed, notCompliant, notInstalled, error.
        public static State PolicyState(string s)
        {
            switch ((s ?? "").ToLowerInvariant())
            {
                case "installed": case "compliant": return State.Succeeded;
                case "error": return State.Failed;
                case "notinstalled": case "notcompliant": return State.Pending;
                default: return State.Unknown;
            }
        }
    }

    public sealed class IntuneFeed : IRemoteFeed
    {
        const string AutopilotPhase = "intune:autopilot";
        readonly IGraph graph;
        readonly string id;
        readonly SnapshotDiff diff = new SnapshotDiff();
        bool first = true;

        Dictionary<string, object> last;
        readonly HashSet<string> said = new HashSet<string>();
        // When the record last changed while it was watched, and how it looked then.
        string signature;
        DateTime changedUtc = DateTime.MinValue;
        // The newer deployment of the same device, once found, and when the list is looked through again for one.
        RemoteDeployment newer;
        DateTime lookAgainUtc = DateTime.MinValue;

        public IntuneFeed(IGraph g, string eventId) : this(g, eventId, null) { }

        // seed is the deployment as the list returned it, shown when Intune will not return it on its own.
        public IntuneFeed(IGraph g, string eventId, Dictionary<string, object> seed)
        {
            graph = g;
            id = eventId;
            last = seed;
        }

        // The deployment by its ID, or from the list when Graph does not answer for a single one.
        Dictionary<string, object> ReadEvent(out string problem)
        {
            problem = null;
            try
            {
                Dictionary<string, object> e = graph.Get(IntuneCatalog.EventsUrl + "/" + GraphLinks.Segment(id));
                if (!string.IsNullOrEmpty(Http.Str(e, "id"))) return e;
                problem = "Intune returned no deployment for this ID.";
            }
            catch (GraphException ex)
            {
                problem = ex.Message;
                // Throttled: the whole list would only make it worse.
                if (ex.RetryAfter.HasValue) throw;
            }
            // The whole list is read for one record at most every few minutes; in between the record as last read is shown.
            if (last != null && nowForList < listAgainUtc) return null;
            listAgainUtc = nowForList + ListAgainEvery;
            ListReads++;
            try
            {
                bool cut;
                foreach (Dictionary<string, object> x in IntuneCatalog.All(graph, RemoteIntuneList.PagesAtOnce, out cut))
                    if (string.Equals(Http.Str(x, "id"), id, StringComparison.OrdinalIgnoreCase)) return x;
                if (cut) problem = (problem ?? "") + " It is not in the first " + RemoteIntuneList.PagesAtOnce + " pages of the list either.";
            }
            catch (GraphException ex) { problem = ex.Message; }
            return null;
        }

        // How often the whole list is read when Graph will not return the one deployment.
        public static readonly TimeSpan ListAgainEvery = TimeSpan.FromMinutes(2);
        DateTime listAgainUtc = DateTime.MinValue, nowForList;
        // How often the whole list was read for this deployment.
        public int ListReads;

        public string Mode
        {
            get { return Modes.Intune; }
        }

        // The watched record is read every 30 s; RefreshCadence reads it less often when Intune has no news.
        public int PollMs
        {
            get { return 30000; }
        }

        public Batch Read(DateTime nowUtc)
        {
            nowForList = nowUtc;
            string problem;
            Dictionary<string, object> e = ReadEvent(out problem);
            bool stale = e == null;
            if (e == null) e = last;
            if (e == null) throw new GraphException("Intune did not return this deployment. " + (problem ?? ""));
            last = e;
            List<Dictionary<string, object>> details = new List<Dictionary<string, object>>();
            string detailProblem = null;
            try
            {
                string url = IntuneCatalog.EventsUrl + "/" + GraphLinks.Segment(id) + "/policyStatusDetails";
                int pages = 0;
                while (!string.IsNullOrEmpty(url) && pages++ < 20)
                {
                    Dictionary<string, object> r = graph.Get(url);
                    List<object> value = ImeJson.Get(r, "value") as List<object>;
                    if (value != null) foreach (object o in value) { Dictionary<string, object> x = o as Dictionary<string, object>; if (x != null) details.Add(x); }
                    url = GraphLinks.Next(r);
                }
            }
            catch (GraphException ex) { detailProblem = ex.Message; }
            if (!stale)
            {
                string sig = IntuneNews.Signature(e);
                if (signature != null && sig != signature) changedUtc = nowUtc;
                signature = sig;
            }
            RemoteNews news = News(e, details, nowUtc);
            Batch b = Map(e, details, nowUtc, diff, news);
            if (first)
            {
                b.Notes.Add("This deployment is read from Intune with Microsoft Graph. It is only as current as the device's last report to Intune, and it has no log lines. Run TrackVice on the device itself to see every step as it happens.");
                first = false;
            }
            if (stale && said.Add("stale")) b.Notes.Add("Intune did not answer for this deployment just now, so it is shown as the list had it. " + (problem ?? ""));
            if (detailProblem != null && said.Add("details")) b.Notes.Add("The apps and policies of this deployment could not be read from Intune: " + detailProblem);
            else if (detailProblem == null && details.Count == 0 && said.Add("nodetails")) b.Notes.Add("Intune has no app or policy status for this deployment. It keeps that detail for a limited time, and only for what the Enrollment Status Page tracked.");
            return b;
        }

        // The last news, whether the deployment has gone quiet, and a newer deployment of the same device. The list is looked
        // through for a newer one on the first read and then, while the deployment is quiet, every few minutes: a device
        // that starts again leaves its old record in progress, and that one goes quiet.
        RemoteNews News(Dictionary<string, object> e, List<Dictionary<string, object>> details, DateTime nowUtc)
        {
            RemoteNews n = new RemoteNews();
            DateTime l = IntuneNews.Last(e, details, nowUtc);
            n.LastUtc = changedUtc > l ? changedUtc : l;
            RemoteDeployment d = IntuneCatalog.ToDeployment(e);
            if (d == null) return n;
            bool ended = States.IsFinal(d.State) || d.EndUtc.HasValue;
            n.Quiet = !ended && IntuneNews.IsQuiet(d.State, n.LastUtc, nowUtc);
            if (newer == null && !ended && (lookAgainUtc == DateTime.MinValue || (n.Quiet && nowUtc >= lookAgainUtc)))
            {
                lookAgainUtc = nowUtc + IntuneNews.LookForNewerEvery;
                newer = FindNewer(d);
            }
            if (!ended) n.Newer = newer;
            return n;
        }

        RemoteDeployment FindNewer(RemoteDeployment d)
        {
            if (string.IsNullOrEmpty(d.Serial) && string.IsNullOrEmpty(d.DeviceId)) return null;
            List<RemoteDeployment> all = new List<RemoteDeployment>();
            try
            {
                ListReads++;
                foreach (Dictionary<string, object> e in IntuneCatalog.All(graph, 50))
                {
                    RemoteDeployment x = IntuneCatalog.ToDeployment(e);
                    if (x != null) all.Add(x);
                }
            }
            catch (GraphException) { return null; }
            return IntuneNews.NewerOf(d, all);
        }

        public static Batch Map(Dictionary<string, object> e, List<Dictionary<string, object>> details, DateTime nowUtc, SnapshotDiff diff)
        {
            return Map(e, details, nowUtc, diff, null);
        }

        // Turns one Autopilot event and its policy details into observations. Shared by the live feed, the demo and the tests.
        public static Batch Map(Dictionary<string, object> e, List<Dictionary<string, object>> details, DateTime nowUtc, SnapshotDiff diff, RemoteNews news)
        {
            Batch b = new Batch();
            b.News = news;
            RemoteDeployment d = IntuneCatalog.ToDeployment(e);
            if (d == null) return b;
            b.Info.Add(new Pair("Source", "Intune (Microsoft Graph)"));
            b.Info.Add(new Pair("Device", d.Device));
            if (!string.IsNullOrEmpty(d.Serial)) b.Info.Add(new Pair("Serial number", d.Serial));
            if (!string.IsNullOrEmpty(d.User)) b.Info.Add(new Pair("User", d.User));
            if (!string.IsNullOrEmpty(d.Profile)) b.Info.Add(new Pair("Autopilot profile", d.Profile));
            string esp = Http.Str(e, "windows10EnrollmentCompletionPageConfigurationDisplayName");
            if (!string.IsNullOrEmpty(esp)) b.Info.Add(new Pair("ESP profile", esp));
            string type = Http.Str(e, "enrollmentType");
            if (!string.IsNullOrEmpty(type)) b.Info.Add(new Pair("Enrollment type", Txt.SplitCamel(type)));
            string os = Http.Str(e, "osVersion");
            if (!string.IsNullOrEmpty(os)) b.Info.Add(new Pair("Windows", os));
            b.Info.Add(new Pair("Deployment state", d.StateText));
            if (string.Equals(Http.Str(e, "deploymentState"), "successWithTimeout", StringComparison.OrdinalIgnoreCase)) b.Info.Add(new Pair("ESP time limit", "Reached: Intune reports success with timeout"));
            if (!string.IsNullOrEmpty(d.Detail)) b.Info.Add(new Pair("Failure details", d.Detail));
            DateTime? reg = IntuneCatalog.Time(e, "deviceRegisteredDateTime");
            if (reg.HasValue) b.Info.Add(new Pair("Registered with Autopilot", Txt.Local(reg.Value)));
            b.Info.Add(new Pair("Last report to Intune", Txt.Local(d.LastUtc)));

            DateTime start = d.StartUtc ?? d.LastUtc;
            TimeSpan? devDur = Dur(Http.Str(e, "deviceSetupDuration"));
            TimeSpan? accDur = Dur(Http.Str(e, "accountSetupDuration"));
            string devS = Http.Str(e, "deviceSetupStatus"), accS = Http.Str(e, "accountSetupStatus");
            string depS = Http.Str(e, "deploymentState") ?? "unknown";
            Part dev = Part.Of(devS), acc = Part.Of(accS);
            bool ended = States.IsFinal(d.State) || d.EndUtc.HasValue;
            // Account setup comes after device setup. Intune often calls it in progress from the start: until device setup
            // has ended, and without a time of its own, it waits.
            if (acc != null && acc.State == State.Installing && !accDur.HasValue && dev != null && !States.IsFinal(dev.State) && !ended)
                acc = new Part(State.Pending, "waits for device setup to end");
            // A deployment that ended with a part Intune still calls in progress: what became of that part is not known.
            if (ended)
            {
                if (dev != null && States.IsActive(dev.State) && !devDur.HasValue) dev = new Part(State.Unknown, "Intune did not say how it ended");
                if (acc != null && States.IsActive(acc.State) && !accDur.HasValue) acc = new Part(State.Unknown, "Intune did not say how it ended");
            }
            Phase(b, diff, "intune:devicesetup", "Device setup", dev, start, devDur, d.LastUtc);
            DateTime accStart = devDur.HasValue ? start + devDur.Value : start;
            Phase(b, diff, "intune:accountsetup", "Account setup", acc, accStart, accDur, d.LastUtc);
            // The deployment as a whole is the phase, not an item beside its parts that says the same. It is an item only
            // when the parts do not tell it: Intune gave no parts, or the deployment ended in a way the parts do not show.
            bool failedPart = (dev != null && dev.State == State.Failed) || (acc != null && acc.State == State.Failed);
            bool shown = (dev == null || dev.State == State.Unknown) && (acc == null || acc.State == State.Unknown);
            if (d.State == State.Failed && !failedPart) shown = true;
            if (ended && d.State == State.Succeeded && !((dev == null || States.IsComplete(dev.State)) && (acc == null || States.IsComplete(acc.State)))) shown = true;
            if (ended && d.State != State.Failed && d.State != State.Succeeded) shown = true;
            if (!string.IsNullOrEmpty(d.Detail) && !failedPart) shown = true;
            if (shown)
            {
                TimeSpan? total = Dur(Http.Str(e, "deploymentTotalDuration")) ?? Dur(Http.Str(e, "deploymentDuration"));
                if (!total.HasValue && d.EndUtc.HasValue && d.EndUtc.Value > start) total = d.EndUtc.Value - start;
                Phase(b, diff, "intune:deployment", "Autopilot deployment", Part.Of(depS) ?? new Part(State.Unknown, "unknown"), start, total, d.LastUtc, true);
            }
            if (!string.IsNullOrEmpty(d.Detail) && diff.Changed("detail", d.Detail))
            {
                string key = dev != null && dev.State == State.Failed ? "intune:devicesetup" : acc != null && acc.State == State.Failed ? "intune:accountsetup" : "intune:deployment";
                string name = key == "intune:devicesetup" ? "Device setup" : key == "intune:accountsetup" ? "Account setup" : "Autopilot deployment";
                Obs o = Base(d.LastUtc, key, name, Kinds.Enrollment, AutopilotPhase);
                o.PhaseName = "Autopilot";
                o.PhaseOrder = 30;
                o.Severity = 2;
                o.State = State.Failed;
                o.Text = d.Detail;
                b.Obs.Add(o);
            }

                foreach (Dictionary<string, object> x in details)
            {
                string pid = Http.Str(x, "id");
                if (string.IsNullOrEmpty(pid)) continue;
                string ptype = (Http.Str(x, "policyType") ?? "").ToLowerInvariant();
                string cs = Http.Str(x, "complianceStatus");
                long? err = ImeJson.Long(ImeJson.Get(x, "errorCode"));
                bool tracked = string.Equals(Http.Str(x, "trackedOnEnrollmentStatus"), "true", StringComparison.OrdinalIgnoreCase);
                DateTime when = IntuneCatalog.Time(x, "lastReportedDateTime") ?? d.LastUtc;
                State st = IntuneCatalog.PolicyState(cs);
                if (err.HasValue && err.Value != 0 && st != State.Succeeded) st = State.Failed;
                string sig = st + "|" + err + "|" + when.Ticks;
                if (!diff.Changed("p:" + pid, sig)) continue;
                bool app = ptype == "application" || ptype == "appmodel";
                Obs o = Base(when, "intune:" + pid.ToLowerInvariant(), Http.Str(x, "displayName") ?? pid, app ? Kinds.Win32App : Kinds.Policy, app ? Phases.IntuneApps : "intune:policies");
                o.PhaseName = app ? (tracked ? "Apps the ESP waits for" : "Apps") : (tracked ? "Policies the ESP waits for" : "Policies");
                o.PhaseOrder = app ? (tracked ? 45 : 90) : (tracked ? 44 : 91);
                o.PhaseKey = app ? (tracked ? "intune:esp-apps" : Phases.IntuneApps) : (tracked ? "intune:esp-policies" : "intune:policies");
                o.State = st;
                if (err.HasValue && err.Value != 0) o.ExitCode = err;
                o.AddInfo("ID", pid.ToLowerInvariant());
                o.AddInfo("Policy type", Txt.SplitCamel(Http.Str(x, "policyType")));
                o.AddInfo("Tracked by the ESP", tracked ? "Yes" : "No");
                o.AddInfo("Status in Intune", Txt.SplitCamel(cs));
                o.Text = "Intune: " + Txt.SplitCamel(cs ?? "unknown").ToLowerInvariant() + (err.HasValue && err.Value != 0 ? ", " + Errors.Describe(err.Value) : "");
                if (st == State.Failed) o.Severity = 2;
                o.Evidence = new Evidence(EvidenceKinds.Graph, "autopilotEvents/" + Http.Str(e, "id") + "/policyStatusDetails/" + pid, 0, Raw(x));
                b.Obs.Add(o);
            }
            return b;
        }

        // A part of the deployment as Intune gives it: its state, and the words for it.
        sealed class Part
        {
            public readonly State State;
            public readonly string Words;

            public Part(State st, string words)
            {
                State = st;
                Words = words;
            }

            public static Part Of(string status)
            {
                if (string.IsNullOrEmpty(status)) return null;
                return new Part(IntuneCatalog.DeploymentState(status), IntuneCatalog.DeploymentText(status).ToLowerInvariant());
            }
        }

        static void Phase(Batch b, SnapshotDiff diff, string key, string name, Part part, DateTime start, TimeSpan? dur, DateTime last)
        {
            Phase(b, diff, key, name, part, start, dur, last, false);
        }

        static void Phase(Batch b, SnapshotDiff diff, string key, string name, Part part, DateTime start, TimeSpan? dur, DateTime last, bool always)
        {
            if (part == null) return;
            State st = part.State;
            if (st == State.Unknown && !dur.HasValue && !always && part.Words == "unknown") return;
            string sig = st + "|" + part.Words + "|" + (dur.HasValue ? dur.Value.Ticks : 0);
            if (!diff.Changed(key, sig)) return;
            // A start observation first, so the item has its real start and duration.
            if (st != State.Pending && st != State.Skipped && st != State.Unknown)
            {
                Obs s = Base(start, key, name, Kinds.Enrollment, AutopilotPhase);
                s.PhaseName = "Autopilot";
                s.PhaseOrder = 30;
                s.State = State.Installing;
                s.Text = name + " started";
                if (diff.Changed(key + ":start", start.Ticks.ToString(CultureInfo.InvariantCulture))) b.Obs.Add(s);
            }
            Obs o = Base(st == State.Installing || st == State.Pending || st == State.Unknown ? last : dur.HasValue ? start + dur.Value : last, key, name, Kinds.Enrollment, AutopilotPhase);
            o.PhaseName = "Autopilot";
            o.PhaseOrder = 30;
            o.State = st;
            o.Text = name + ": " + part.Words + (dur.HasValue && st != State.Installing ? " after " + Txt.Duration(dur) : "");
            if (st == State.Failed) o.Severity = 2;
            b.Obs.Add(o);
        }

        static Obs Base(DateTime t, string key, string name, string kind, string phase)
        {
            Obs o = new Obs();
            o.TimeUtc = t;
            o.Source = "Intune";
            o.ItemKey = key;
            o.ItemName = name;
            o.ItemKind = kind;
            o.Origin = Origins.Intune;
            o.PhaseKey = phase;
            return o;
        }

        // No deployment takes longer; a longer duration is not taken, so adding it to a time cannot leave the calendar.
        public static readonly TimeSpan MaxDuration = TimeSpan.FromDays(365);

        // ISO 8601 durations as Graph writes them: PT1H2M3.5S, P1DT2H.
        public static TimeSpan? Dur(string s)
        {
            if (string.IsNullOrEmpty(s)) return null;
            try
            {
                TimeSpan t = System.Xml.XmlConvert.ToTimeSpan(s);
                return t > TimeSpan.Zero && t <= MaxDuration ? (TimeSpan?)t : null;
            }
            catch (Exception) { return null; }
        }

        static string Raw(Dictionary<string, object> x)
        {
            StringBuilder b = new StringBuilder();
            foreach (KeyValuePair<string, object> kv in x)
            {
                if (kv.Key.StartsWith("@")) continue;
                if (b.Length > 0) b.Append(", ");
                b.Append(kv.Key).Append('=').Append(Convert.ToString(kv.Value, CultureInfo.InvariantCulture));
            }
            return b.ToString();
        }
    }
}
