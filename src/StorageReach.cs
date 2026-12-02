namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Text;

    public enum StorageHealth { NotChecked, Ok, Gone, Unreachable }

    // What a check of the saved storage found.
    public sealed class StorageCheck
    {
        public StorageHealth Health = StorageHealth.NotChecked;
        public string Account = "", Host = "";
        // Azure itself said the account is not there, rather than DNS.
        public bool AzureSaid;
        // Why, in a sentence: the words for the window.
        public string Why = "";
        // The customers on this PC whose devices upload to it: they need a new customer code once it is set up again.
        public readonly List<string> Customers = new List<string>();

        public bool Gone
        {
            get { return Health == StorageHealth.Gone; }
        }

        // Gone, and Azure Resource Manager said so for the saved account. Only this may make TrackVice forget the storage
        // on its own question: a name DNS cannot find can be a DNS filter, a private endpoint or a spoofed answer.
        public bool Confirmed
        {
            get { return Gone && AzureSaid; }
        }

        // "The storage account mansoft2026 is no longer in Azure."
        public string Headline
        {
            get { return AzureSaid ? StorageReach.GoneHeadline(Account) : "DNS cannot find the storage account " + Account + ": it may be gone."; }
        }

        // "Northwind and Contoso used it: each needs a new customer code after the storage is set up again."
        public string CustomersLine
        {
            get { return StorageReach.CustomersLine(Customers); }
        }
    }

    // A storage account whose name DNS cannot find is not there any more, unless DNS finds nothing at all: then it is the
    // network. One place says which, for the setup wizard, Check my setup, Your storage, Publish and the device lists.
    public static class StorageReach
    {
        // Looked up to tell a missing storage account from a missing network: Microsoft's sign-in service is always there.
        public const string ControlUrl = "https://login.microsoftonline.com/common/v2.0/.well-known/openid-configuration";
        public const string ControlHost = "login.microsoftonline.com";
        static readonly string[] Suffixes = { ".blob.core.windows.net", ".blob.core.usgovcloudapi.net", ".blob.core.chinacloudapi.cn" };
        static readonly string[] NotFoundWords = { "could not be resolved", "no such host", "name or service not known", "nameresolutionfailure", "name resolution", "no address associated", "nodename nor servname" };

        // How the control lookup is sent. The window uses the real network; the tests answer in its place.
        // Short: the error texts that ask it can be made on the window's thread, and a network that drops packets must not
        // hold the window for minutes.
        public static IWeb ControlWeb = new HttpWeb { TimeoutMs = 8000 };
        static readonly object gate = new object();
        static bool lastControl;
        static DateTime lastControlUtc = DateTime.MinValue;
        // A control lookup is good for this long, so a list of many errors does not ask Microsoft for each one.
        public static readonly TimeSpan ControlKept = TimeSpan.FromSeconds(60);

        // True when the message says that a host name was not found in DNS.
        public static bool NameNotFound(string message)
        {
            string m = (message ?? "").ToLowerInvariant();
            foreach (string w in NotFoundWords) if (m.IndexOf(w, StringComparison.Ordinal) >= 0) return true;
            return false;
        }

        // The host of "Could not reach HOST: ...", or of the quoted name in "could not be resolved: 'HOST'", or null.
        public static string HostIn(string message)
        {
            string m = message ?? "";
            const string reach = "Could not reach ";
            int i = m.IndexOf(reach, StringComparison.OrdinalIgnoreCase);
            if (i >= 0)
            {
                int s = i + reach.Length, e = m.IndexOf(':', s);
                if (e > s) return Clean(m.Substring(s, e - s));
            }
            int q = m.IndexOf("resolved: '", StringComparison.OrdinalIgnoreCase);
            if (q >= 0)
            {
                int s = q + "resolved: '".Length, e = m.IndexOf('\'', s);
                if (e > s) return Clean(m.Substring(s, e - s));
            }
            return null;
        }

        static string Clean(string host)
        {
            string h = (host ?? "").Trim().TrimEnd('.').ToLowerInvariant();
            if (h.Length == 0 || h.Length > 253 || h.IndexOf(' ') >= 0) return null;
            return h;
        }

        // A host of Azure Blob storage, or one of the hosts given, such as the storage of a customer.
        public static bool IsStorageHost(string host, IEnumerable<string> known)
        {
            string h = Clean(host);
            if (h == null) return false;
            foreach (string s in Suffixes) if (h.EndsWith(s, StringComparison.Ordinal) && h.Length > s.Length) return true;
            if (known != null)
                foreach (string k in known)
                {
                    string x = HostOfLink(k) ?? Clean(k);
                    if (x != null && x == h) return true;
                }
            return false;
        }

        // The host of a link, or null.
        public static string HostOfLink(string link)
        {
            Uri u;
            return !string.IsNullOrEmpty(link) && Uri.TryCreate(link.Trim(), UriKind.Absolute, out u) && (u.Scheme == Uri.UriSchemeHttps || u.Scheme == Uri.UriSchemeHttp) ? Clean(u.Host) : null;
        }

        // The storage account of a Blob host: mansoft2026 of mansoft2026.blob.core.windows.net.
        public static string AccountOf(string host)
        {
            string h = Clean(host) ?? "";
            int dot = h.IndexOf('.');
            return dot > 0 ? h.Substring(0, dot) : h;
        }

        // True when this PC reaches Microsoft's sign-in service: any answer counts.
        public static bool ControlReachable(IWeb web)
        {
            if (web == null) return false;
            try
            {
                WebCall c = new WebCall();
                c.Url = ControlUrl;
                web.Send(c);
                return true;
            }
            catch (Exception) { return false; }
        }

        static bool ControlNow()
        {
            lock (gate)
            {
                DateTime now = DateTime.UtcNow;
                if (lastControlUtc != DateTime.MinValue && now - lastControlUtc < ControlKept && now >= lastControlUtc) return lastControl;
                lastControl = ControlReachable(ControlWeb);
                lastControlUtc = now;
                return lastControl;
            }
        }

        // Forgets the last control lookup: for the tests, and for Look again.
        public static void Reset()
        {
            lock (gate) lastControlUtc = DateTime.MinValue;
        }

        public static string GoneHeadline(string account)
        {
            return "The storage account " + account + " is no longer in Azure.";
        }

        // The sentence for a storage host DNS cannot find while the network works, or null when the message is about
        // something else, or the network is the problem: then the caller's own words about the connection are right.
        public static string Explain(string message)
        {
            return Explain(message, null, null);
        }

        public static string Explain(string message, IEnumerable<string> known, IWeb web)
        {
            string host = HostIn(message);
            if (host == null || !NameNotFound(message) || !IsStorageHost(host, known)) return null;
            bool control = web != null ? ControlReachable(web) : ControlNow();
            if (!control) return null;
            return "The storage account " + AccountOf(host) + " does not exist: " + Detail(host);
        }

        // "DNS cannot find mansoft2026.blob.core.windows.net, but it finds Microsoft's sign-in service, so the network works.
        // The account may have been deleted in Azure, or its name is wrong."
        public static string Detail(string host)
        {
            return "DNS cannot find " + host + ", but it finds Microsoft's sign-in service, so the network works. The account may have been deleted in Azure, or its name is wrong.";
        }

        // The same, for a failure that should be told: the message, or the storage sentence in its place.
        public static string Message(string message)
        {
            return Explain(message) ?? message;
        }

        public static string CustomersLine(List<string> customers)
        {
            if (customers == null || customers.Count == 0) return "No customer on this PC uses it.";
            StringBuilder b = new StringBuilder();
            for (int i = 0; i < customers.Count; i++)
            {
                if (i > 0) b.Append(i == customers.Count - 1 ? " and " : ", ");
                b.Append(customers[i]);
            }
            return b + (customers.Count == 1 ? " used it and needs" : " used it: each needs") + " a new customer code after the storage is set up again.";
        }

        // The codes of a 404 that say the account (or its resource group) is not there. SubscriptionNotFound and others
        // can also mean a sign-in to another tenant or account without access: they say nothing about the account.
        public static bool GoneCode(WebReply r)
        {
            if (r == null || r.Status != 404) return false;
            Dictionary<string, object> e = null;
            try { e = ImeJson.Get(r.Json, "error") as Dictionary<string, object>; }
            catch (Exception) { e = null; }
            string code = Http.Str(e, "code") ?? "";
            return code == "ResourceNotFound" || code == "ResourceGroupNotFound";
        }

        // Is the saved storage still there? Azure Resource Manager is asked when there is a sign-in and the account's ID is
        // known: it says for certain. Otherwise DNS: a HEAD to the account's Blob address, without a link or key, and the
        // control lookup to tell a missing account from a missing network.
        public static StorageCheck Check(OwnStorage own, IWeb web, Arm arm, IEnumerable<Customer> customers)
        {
            StorageCheck c = new StorageCheck();
            if (own == null) return c;
            c.Account = own.Account;
            c.Host = HostOfLink(own.BlobEndpoint) ?? (own.Account + ".blob.core.windows.net");
            foreach (UsedAccount u in StorageFinder.Used(customers ?? new List<Customer>()))
                if (string.Equals(u.Name, own.Account, StringComparison.OrdinalIgnoreCase)) c.Customers.AddRange(u.Customers);
            if (arm != null && !string.IsNullOrEmpty(own.Id))
            {
                try
                {
                    WebReply r = arm.Send("GET", own.Id + "?api-version=" + Arm.StorageApi, null);
                    if (r.Status == 200)
                    {
                        c.Health = StorageHealth.Ok;
                        return c;
                    }
                    if (r.Status == 404 && GoneCode(r))
                    {
                        c.Health = StorageHealth.Gone;
                        c.AzureSaid = true;
                        c.Why = "Azure has no storage account " + own.Account + " in its subscription any more: it was deleted or moved.";
                        return c;
                    }
                }
                catch (Exception) { }
            }
            try
            {
                WebCall h = new WebCall();
                h.Method = "HEAD";
                h.Url = "https://" + c.Host + "/";
                web.Send(h);
                c.Health = StorageHealth.Ok;
                return c;
            }
            catch (Exception ex)
            {
                if (Explain(ex.Message, new string[] { c.Host }, web) != null)
                {
                    c.Health = StorageHealth.Gone;
                    c.Why = Detail(c.Host);
                }
                else
                {
                    c.Health = StorageHealth.Unreachable;
                    c.Why = "TrackVice could not reach " + c.Host + ": " + Txt.Short(ex.Message, 300) + " Check the internet connection and the proxy.";
                }
                return c;
            }
        }
    }
}
