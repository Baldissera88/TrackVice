namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Net;
    using System.Text;

    // A fixed proxy with a bypass list, as netsh winhttp sets it for the whole device.
    public sealed class ListedProxy : IWebProxy
    {
        readonly string servers;
        readonly string[] bypass;

        public ListedProxy(string servers, string bypass)
        {
            this.servers = servers ?? "";
            List<string> l = new List<string>();
            foreach (string b in (bypass ?? "").Split(';', ' ', '\t'))
                if (b.Trim().Length > 0) l.Add(b.Trim());
            this.bypass = l.ToArray();
        }

        public ICredentials Credentials { get; set; }

        public string Servers
        {
            get { return servers; }
        }

        public Uri GetProxy(Uri destination)
        {
            if (destination == null || IsBypassed(destination)) return destination;
            Uri p = AgentProxy.ServerFor(servers, destination.Scheme);
            return p ?? destination;
        }

        public bool IsBypassed(Uri host)
        {
            if (host == null) return true;
            if (AgentProxy.ServerFor(servers, host.Scheme) == null) return true;
            string h = host.Host;
            foreach (string b in bypass)
            {
                if (b.Equals("<local>", StringComparison.OrdinalIgnoreCase)) { if (h.IndexOf('.') < 0) return true; continue; }
                if (AgentProxy.Wildcard(b, h)) return true;
            }
            return false;
        }
    }

    public static class AgentProxy
    {
        // Where netsh winhttp keeps the proxy of the device.
        public const string WinHttpKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Internet Settings\Connections";
        public const string WinHttpValue = "WinHttpSettings";
        const int MaxText = 4096;

        // The proxy servers and bypass list in a WinHttpSettings value: a header of three numbers (the size, a counter,
        // the flags) and then two texts, each after its length. Null when the value says direct or cannot be read.
        public static string ParseWinHttp(byte[] b, out string bypass)
        {
            bypass = null;
            if (b == null || b.Length < 16) return null;
            int flags = BitConverter.ToInt32(b, 8);
            // 1: direct, 2: a named proxy.
            if ((flags & 2) == 0) return null;
            int at = 12;
            string proxy = Text(b, ref at);
            string by = Text(b, ref at);
            if (string.IsNullOrEmpty(proxy) || proxy.Trim().Length == 0) return null;
            bypass = by;
            return proxy.Trim();
        }

        static string Text(byte[] b, ref int at)
        {
            if (at < 0 || at + 4 > b.Length) return null;
            int n = BitConverter.ToInt32(b, at);
            at += 4;
            if (n < 0 || n > MaxText || at + n > b.Length) { at = b.Length; return null; }
            string s = Encoding.ASCII.GetString(b, at, n);
            at += n;
            foreach (char c in s) if (c < ' ' || c > '~') return null;
            return s;
        }

        // The proxy for a scheme from a list such as "proxy:8080", "http=a:80;https=b:8443" or "http://proxy:3128".
        // Null when the list names none for it. A proxy with a user name or a path is refused.
        public static Uri ServerFor(string servers, string scheme)
        {
            string plain = null, named = null;
            foreach (string part in (servers ?? "").Split(';', ' ', '\t'))
            {
                string p = part.Trim();
                if (p.Length == 0) continue;
                int eq = p.IndexOf('=');
                if (eq > 0)
                {
                    if (string.Equals(p.Substring(0, eq), scheme, StringComparison.OrdinalIgnoreCase) && named == null) named = p.Substring(eq + 1);
                }
                else if (plain == null) plain = p;
            }
            string pick = named ?? plain;
            if (string.IsNullOrEmpty(pick)) return null;
            if (pick.IndexOf("://", StringComparison.Ordinal) < 0) pick = "http://" + pick;
            Uri u;
            if (!Uri.TryCreate(pick, UriKind.Absolute, out u) || u.Host.Length == 0 || u.UserInfo.Length > 0 || u.AbsolutePath.Trim('/').Length > 0 || u.Query.Length > 0) return null;
            if (u.Scheme != Uri.UriSchemeHttp && u.Scheme != Uri.UriSchemeHttps) return null;
            return new Uri(u.Scheme + "://" + u.Authority + "/");
        }

        // *.contoso.com, contoso.*, 10.* and the like, without regard to case.
        public static bool Wildcard(string pattern, string host)
        {
            string p = (pattern ?? "").Trim().ToLowerInvariant(), h = (host ?? "").ToLowerInvariant();
            int sch = p.IndexOf("://", StringComparison.Ordinal);
            if (sch >= 0) p = p.Substring(sch + 3);
            if (p.Length == 0) return false;
            return Match(p, 0, h, 0);
        }

        static bool Match(string p, int i, string h, int j)
        {
            while (i < p.Length)
            {
                if (p[i] == '*')
                {
                    for (int k = j; k <= h.Length; k++) if (Match(p, i + 1, h, k)) return true;
                    return false;
                }
                if (j >= h.Length || p[i] != h[j]) return false;
                i++;
                j++;
            }
            return j == h.Length;
        }

        // The machine-wide WinHTTP proxy of this device, or null.
        public static ListedProxy ReadWinHttp()
        {
            try
            {
                using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(WinHttpKey))
                {
                    byte[] v = k == null ? null : k.GetValue(WinHttpValue) as byte[];
                    string bypass;
                    string servers = ParseWinHttp(v, out bypass);
                    return servers == null ? null : new ListedProxy(servers, bypass);
                }
            }
            catch (Exception) { return null; }
        }
    }

    // The ways the agent's requests can go: the system's proxy first (WinINet, PAC and WPAD, as .NET reads them for
    // SYSTEM, as before 2.9), then the WinHTTP proxy of the device when it has one. Services that run as SYSTEM often
    // only have the WinHTTP one. After failures in a row the next way is tried; the one that works is kept.
    public sealed class ProxyChoice
    {
        // Network failures in a row before the next way is tried, so one lost packet does not change the way.
        public const int SwitchAfter = 2;

        // The choice every request of the agent follows (Http.Request). Null in the viewer: the system's proxy.
        public static ProxyChoice Active;

        readonly List<IWebProxy> ways = new List<IWebProxy>();
        readonly List<string> names = new List<string>();
        readonly Action<string> log;
        int current, failures, worked = -1;
        readonly object gate = new object();

        // winHttp: the device's WinHTTP proxy, or null. systemFor: what the system's proxy says for the upload host,
        // so the same proxy is not tried twice.
        public ProxyChoice(IWebProxy winHttp, Uri systemFor, Uri uploadHost, Action<string> log)
        {
            this.log = log ?? delegate (string s) { };
            ways.Add(null);
            names.Add(systemFor == null || uploadHost == null || systemFor == uploadHost ? "the system's proxy settings (direct for this host)" : "the system's proxy settings (" + systemFor.Authority + ")");
            if (winHttp != null)
            {
                winHttp.Credentials = CredentialCache.DefaultCredentials;
                Uri w = uploadHost == null ? null : winHttp.GetProxy(uploadHost);
                bool same = w != null && systemFor != null && w == systemFor;
                bool direct = w == null || w == uploadHost;
                if (!same && !direct)
                {
                    ways.Add(winHttp);
                    names.Add("the WinHTTP proxy of the device (" + w.Authority + ")");
                }
            }
        }

        // For the agent on a device: the system's proxy, and the WinHTTP one. Never throws.
        public static ProxyChoice ForDevice(string upload, Action<string> log)
        {
            Uri host = null, sys = null;
            try
            {
                if (Stores.IsUrl(upload))
                {
                    Uri u = new Uri(upload.Trim().Trim('"'));
                    host = new Uri(u.Scheme + "://" + u.Authority + "/");
                    IWebProxy p = WebRequest.GetSystemWebProxy();
                    sys = p == null ? null : p.GetProxy(host);
                }
            }
            catch (Exception) { }
            ListedProxy w = null;
            try { w = AgentProxy.ReadWinHttp(); } catch (Exception) { }
            return new ProxyChoice(w, sys, host, log);
        }

        public int Count
        {
            get { return ways.Count; }
        }

        // The proxy for the next request, or null for the system's.
        public IWebProxy Current
        {
            get { lock (gate) return ways[current]; }
        }

        public string CurrentName
        {
            get { lock (gate) return names[current]; }
        }

        public string Describe()
        {
            return "Requests go through " + names[0] + (ways.Count > 1 ? ", and through " + names[1] + " when that fails" : "") + ".";
        }

        public void Failed()
        {
            string say = null;
            lock (gate)
            {
                failures++;
                if (ways.Count > 1 && failures >= SwitchAfter)
                {
                    current = (current + 1) % ways.Count;
                    failures = 0;
                    say = "Uploads fail: trying " + names[current] + ".";
                }
            }
            if (say != null) log(say);
        }

        public void Worked()
        {
            string say = null;
            lock (gate)
            {
                failures = 0;
                if (worked != current)
                {
                    if (worked >= 0 || current != 0) say = "Uploads work through " + names[current] + ".";
                    worked = current;
                }
            }
            if (say != null) log(say);
        }
    }
}
