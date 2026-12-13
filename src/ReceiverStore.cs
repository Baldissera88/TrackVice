namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.IO;
    using System.Net;
    using System.Security.Cryptography;
    using System.Text;

    // One answer of a receiver: the status and at most the bytes that were allowed.
    public sealed class ReceiverReply
    {
        public int Status;
        public byte[] Body = new byte[0];
        // The ETag of the answer, cleaned (StoreVersion), or null.
        public string ETag;
    }

    // A receiver HTTP that can ask for a file only when it changed (If-None-Match). nginx answers 304 for a static file.
    public interface IReceiverConditional
    {
        ReceiverReply GetIfNoneMatch(string url, string etag, long maxBytes);
    }

    // The HTTP of a receiver, so tests can answer in its place.
    public interface IReceiverHttp
    {
        // maxBytes: the most of the answer that is read. A larger answer is a StoreException.
        ReceiverReply Send(string method, string url, byte[] body, long maxBytes);
    }

    // A web server of the customer's own that takes the uploads, instead of Azure Blob storage. It knows four things:
    //
    //   PUT  /<folder>/<name>?tvr=1&sig=<upload token>   stores the file           (devices)
    //   GET  /<folder>/<name>?tvr=1&sig=<viewer token>   returns it                (the viewer)
    //   GET  /<folder>/<dir>/?tvr=1&sig=<viewer token>   lists a folder as JSON     (the viewer)
    //   anything else, or a token for the other use       403
    //
    // The list is what nginx writes with autoindex_format json: [{"name":"...","type":"file","mtime":"<RFC 1123>","size":123}].
    // The upload token can only add and overwrite files; it cannot read, list or delete. docs/WITHOUT-AZURE.md has an nginx
    // configuration that does exactly this. A link has the same shape as a container SAS link, so agents of 2.0.x to 2.1.1
    // upload to it too: they PUT the session to the same address, and the summary they send as x-ms-meta headers is lost.
    // Newer agents put the summary beside the session, as <name>.meta, the way a folder keeps it.
    public sealed class ReceiverStore : ISessionStore, ICappedStore, IConditionalStore
    {
        public const string Marker = "tvr=1";
        public const string MetaSuffix = ".meta";
        // The most one folder listing may be, and the most entries taken from it.
        public const long MaxListing = 32L * 1024 * 1024;
        public const int MaxListed = 100000;
        // A session of an older agent has no .meta: the viewer reads the session itself, at most this many per listing.
        public const int MaxSummariesRead = 25;
        public const long MaxSummarySource = 32L * 1024 * 1024;

        readonly string folder;
        readonly string query;
        readonly IReceiverHttp http;
        // Summaries already read, by name, size and time, so an unchanged session is not read again.
        readonly Dictionary<string, KeyValuePair<string, Dictionary<string, string>>> metaCache = new Dictionary<string, KeyValuePair<string, Dictionary<string, string>>>(StringComparer.Ordinal);

        public ReceiverStore(string url) : this(url, new ReceiverWeb()) { }

        public ReceiverStore(string url, IReceiverHttp http)
        {
            string problem = LinkProblem(url);
            if (problem != null) throw new StoreException(problem);
            string u = url.Trim();
            int q = u.IndexOf('?');
            folder = u.Substring(0, q).TrimEnd('/');
            query = Marker + "&sig=" + TokenOf(u);
            this.http = http;
        }

        // True for a link of a receiver: an https link with tvr=1 in it.
        public static bool IsReceiver(string link)
        {
            if (string.IsNullOrEmpty(link)) return false;
            int q = link.IndexOf('?');
            if (q < 0) return false;
            foreach (string p in link.Substring(q + 1).Split('&')) if (p == Marker) return true;
            return false;
        }

        static string TokenOf(string link)
        {
            int q = link.IndexOf('?');
            if (q < 0) return null;
            foreach (string p in link.Substring(q + 1).Split('&'))
                if (p.StartsWith("sig=", StringComparison.Ordinal)) return p.Substring(4);
            return null;
        }

        public static bool TokenOk(string t)
        {
            if (t == null || t.Length < 32 || t.Length > 128) return false;
            foreach (char c in t) if (!(c >= 'A' && c <= 'Z' || c >= 'a' && c <= 'z' || c >= '0' && c <= '9' || c == '-' || c == '_')) return false;
            return true;
        }

        // Null when the link is one this store takes: https, no user name in it, one folder, and exactly tvr=1 and a token.
        public static string LinkProblem(string link)
        {
            string u = (link ?? "").Trim();
            Uri uri;
            if (!u.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) return "The receiver link must be an https address.";
            int q0 = u.IndexOfAny(new char[] { '?', '#' });
            // The text before "?" is taken as it is written (it becomes the address of every file), so it must already be
            // the plain form: https://server[:port]/folder with nothing a parser would rewrite (\, //, %, control characters).
            if (q0 > 0 && !PlainBase.IsMatch(u.Substring(0, q0)))
                return "The receiver link must point at one folder: https://<server>/<folder>?tvr=1&sig=<token>";
            try
            {
                if (!Uri.TryCreate(u, UriKind.Absolute, out uri) || uri.Scheme != Uri.UriSchemeHttps) return "The receiver link must be an https address.";
            }
            catch (UriFormatException) { return "The receiver link must be an https address."; }
            if (uri.UserInfo.Length > 0) return "The receiver link must not hold a user name or password.";
            if (u.IndexOf('#') >= 0) return "The receiver link must not have a # part.";
            int q = u.IndexOf('?');
            if (q < 0) return "The receiver link has no token.";
            string path = uri.AbsolutePath.Trim('/');
            if (path.Length == 0 || path.IndexOf('/') >= 0 || !FolderOk(path) || !PlainBase.IsMatch(u.Substring(0, q)))
                return "The receiver link must point at one folder: https://<server>/<folder>?tvr=1&sig=<token>";
            string[] parts = u.Substring(q + 1).Split('&');
            int marker = 0, sig = 0;
            foreach (string p in parts)
            {
                if (p == Marker) marker++;
                else if (p.StartsWith("sig=", StringComparison.Ordinal)) sig++;
                else return "The receiver link has more in it than tvr=1 and sig=.";
            }
            if (marker != 1 || sig != 1) return "The receiver link needs tvr=1 and one sig= token.";
            if (!TokenOk(TokenOf(u))) return "The token of the receiver link is not one TrackVice made: 32 to 128 letters, digits, - and _.";
            return null;
        }

        static readonly System.Text.RegularExpressions.Regex PlainBase = new System.Text.RegularExpressions.Regex(
            @"\A[Hh][Tt][Tt][Pp][Ss]://(?:[A-Za-z0-9](?:[A-Za-z0-9-]{0,61}[A-Za-z0-9])?(?:\.[A-Za-z0-9](?:[A-Za-z0-9-]{0,61}[A-Za-z0-9])?)*|\[[0-9A-Fa-f:.]+\])(?::[0-9]{1,5})?/[a-z0-9-]{3,63}/?\z",
            System.Text.RegularExpressions.RegexOptions.CultureInvariant);

        // A folder name: lower case letters, digits and -, 3 to 63 of them, as an Azure container.
        public static bool FolderOk(string f)
        {
            if (f == null || f.Length < 3 || f.Length > 63 || f[0] == '-' || f[f.Length - 1] == '-') return false;
            foreach (char c in f) if (!(c >= 'a' && c <= 'z' || c >= '0' && c <= '9' || c == '-')) return false;
            return true;
        }

        public string Title
        {
            get { return folder; }
        }

        // The address of a file. Every part of the name is escaped, so it cannot cut the token off or leave the folder.
        public string UrlOf(string name)
        {
            Stores.CheckName(name);
            StringBuilder b = new StringBuilder(folder);
            foreach (string part in name.Split('/')) b.Append('/').Append(Uri.EscapeDataString(part));
            return b.Append('?').Append(query).ToString();
        }

        string DirUrl(string dir)
        {
            StringBuilder b = new StringBuilder(folder);
            if (dir.Length > 0) foreach (string part in dir.Split('/')) b.Append('/').Append(Uri.EscapeDataString(part));
            return b.Append("/?").Append(query).ToString();
        }

        string Host
        {
            get { return new Uri(folder).Host; }
        }

        StoreException Refused(int status, string what)
        {
            // The same texts as before 2.9, with the kind the agent's retries go by: a refused token stops them, a busy
            // receiver is waited for.
            StoreException e = RefusedText(status, what);
            UploadFault kind = status == 401 || status == 403 ? UploadFault.Refused : status == 429 || status == 503 ? UploadFault.Throttled : status >= 500 || status == 408 ? UploadFault.Server : UploadFault.Other;
            return new UploadException(kind, e.Message, status, null, kind == UploadFault.Throttled ? RetryAfter.Of(status, null, DateTime.UtcNow) : null);
        }

        StoreException RefusedText(int status, string what)
        {
            if (status == 401 || status == 403) return new StoreException("The receiver " + Host + " refused the link (HTTP " + status + "). The token may be the one for the other use, or it was changed on the server.");
            if (status == 429) return new StoreException("The receiver " + Host + " is busy: too many requests from this address. TrackVice tries again later; raise rate= in the nginx configuration for many devices behind one address.");
            if (status >= 300 && status < 400) return new StoreException("The receiver " + Host + " answered with a redirect (HTTP " + status + "). TrackVice does not follow it with the token.");
            return new StoreException("The receiver " + Host + " answered HTTP " + status + " to " + what + ".");
        }

        public void Put(string name, byte[] data, Dictionary<string, string> meta)
        {
            ReceiverReply r = http.Send("PUT", UrlOf(name), data ?? new byte[0], 4096);
            if (r.Status < 200 || r.Status > 299) throw Refused(r.Status, "the upload");
            if (meta == null || meta.Count == 0 || name.EndsWith(MetaSuffix, StringComparison.OrdinalIgnoreCase)) return;
            StringBuilder sb = new StringBuilder();
            foreach (KeyValuePair<string, string> kv in meta)
                if (MetaKeyOk(kv.Key)) sb.Append(kv.Key).Append('=').Append(Uri.EscapeDataString(kv.Value ?? "")).Append('\n');
            ReceiverReply m = http.Send("PUT", UrlOf(name + MetaSuffix), Encoding.UTF8.GetBytes(sb.ToString()), 4096);
            if (m.Status < 200 || m.Status > 299) throw Refused(m.Status, "the upload of the summary");
        }

        static bool MetaKeyOk(string k)
        {
            if (string.IsNullOrEmpty(k) || k.Length > 64) return false;
            foreach (char c in k) if (!(c >= 'a' && c <= 'z' || c >= 'A' && c <= 'Z' || c >= '0' && c <= '9' || c == '_' || c == '-')) return false;
            return true;
        }

        public byte[] Get(string name)
        {
            return Get(name, Stores.MaxDownload);
        }

        public byte[] Get(string name, long maxBytes)
        {
            long max = Math.Min(Math.Max(0, maxBytes), Stores.MaxDownload);
            ReceiverReply r = http.Send("GET", UrlOf(name), null, max);
            if (r.Status == 404) throw new StoreMissingException("That file is not on the receiver " + Host + ".");
            if (r.Status != 200) throw Refused(r.Status, "a read");
            return r.Body;
        }

        // With If-None-Match where the HTTP can send it; otherwise the whole file, which the feed compares itself.
        public byte[] GetIfChanged(string name, long maxBytes, ref string version)
        {
            IReceiverConditional c = http as IReceiverConditional;
            if (c == null) return Get(name, maxBytes);
            long max = Math.Min(Math.Max(0, maxBytes), Stores.MaxDownload);
            ReceiverReply r = c.GetIfNoneMatch(UrlOf(name), StoreVersion.Clean(version), max);
            if (r.Status == 304 && version != null) return null;
            if (r.Status == 404) throw new StoreMissingException("That file is not on the receiver " + Host + ".");
            if (r.Status != 200) throw Refused(r.Status, "a read");
            version = r.ETag;
            return r.Body;
        }

        // The files of one folder whose names start with the prefix. A folder that is not there yet is empty.
        public List<StoreEntry> List(string prefix)
        {
            string p = prefix ?? "";
            int slash = p.LastIndexOf('/');
            string dir = slash >= 0 ? p.Substring(0, slash) : "";
            string start = slash >= 0 ? p.Substring(slash + 1) : p;
            if (dir.Length > 0) Stores.CheckName(dir);
            ReceiverReply r = http.Send("GET", DirUrl(dir), null, MaxListing);
            if (r.Status == 404) return new List<StoreEntry>();
            if (r.Status != 200) throw Refused(r.Status, "the list");
            List<StoreEntry> files = ParseListing(r.Body, dir);
            Dictionary<string, StoreEntry> metas = new Dictionary<string, StoreEntry>(StringComparer.Ordinal);
            List<StoreEntry> l = new List<StoreEntry>();
            foreach (StoreEntry e in files)
            {
                string leaf = e.Name.Substring(dir.Length == 0 ? 0 : dir.Length + 1);
                if (!leaf.StartsWith(start, StringComparison.Ordinal)) continue;
                if (e.Name.EndsWith(MetaSuffix, StringComparison.OrdinalIgnoreCase)) metas[e.Name.Substring(0, e.Name.Length - MetaSuffix.Length)] = e;
                else l.Add(e);
            }
            // The newest first, so the summaries read in place of a missing .meta are those of the devices that matter now.
            l.Sort(delegate (StoreEntry a, StoreEntry b) { return b.ModifiedUtc.CompareTo(a.ModifiedUtc); });
            int read = 0;
            HashSet<string> keep = new HashSet<string>(StringComparer.Ordinal);
            foreach (StoreEntry e in l)
            {
                StoreEntry m;
                Dictionary<string, string> meta = null;
                string stamp;
                if (metas.TryGetValue(e.Name, out m))
                {
                    stamp = "m|" + m.Size.ToString(CultureInfo.InvariantCulture) + "|" + m.ModifiedUtc.Ticks.ToString(CultureInfo.InvariantCulture);
                    meta = Cached(e.Name, stamp);
                    if (meta == null && m.Size <= Stores.MaxMeta)
                    {
                        try { meta = ParseMeta(Get(m.Name, Stores.MaxMeta)); }
                        catch (StoreException) { meta = null; }
                        if (meta != null) metaCache[e.Name] = new KeyValuePair<string, Dictionary<string, string>>(stamp, meta);
                    }
                }
                else if (e.Name.EndsWith(".json.gz", StringComparison.OrdinalIgnoreCase))
                {
                    stamp = "s|" + e.Size.ToString(CultureInfo.InvariantCulture) + "|" + e.ModifiedUtc.Ticks.ToString(CultureInfo.InvariantCulture);
                    meta = Cached(e.Name, stamp);
                    if (meta == null && read < MaxSummariesRead && e.Size <= MaxSummarySource)
                    {
                        read++;
                        try { meta = AgentData.Summary(AgentData.Unpack(Get(e.Name, MaxSummarySource)), e.ModifiedUtc, false); }
                        catch (StoreException) { meta = null; }
                        if (meta != null) metaCache[e.Name] = new KeyValuePair<string, Dictionary<string, string>>(stamp, meta);
                    }
                }
                if (meta != null) foreach (KeyValuePair<string, string> kv in meta) e.Meta[kv.Key] = kv.Value;
                keep.Add(e.Name);
            }
            // Summaries of files that are gone are dropped, so the cache stays the size of the folder.
            List<string> gone = new List<string>();
            foreach (string k in metaCache.Keys) if (!keep.Contains(k) && k.StartsWith(dir, StringComparison.Ordinal)) gone.Add(k);
            foreach (string k in gone) metaCache.Remove(k);
            return l;
        }

        Dictionary<string, string> Cached(string name, string stamp)
        {
            KeyValuePair<string, Dictionary<string, string>> c;
            return metaCache.TryGetValue(name, out c) && c.Key == stamp ? c.Value : null;
        }

        // The lines key=value of a .meta file, as FolderStore writes them. At most 64 of them.
        public static Dictionary<string, string> ParseMeta(byte[] data)
        {
            Dictionary<string, string> d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (data == null || data.Length > Stores.MaxMeta) return d;
            foreach (string line in Encoding.UTF8.GetString(data).Split('\n'))
            {
                if (d.Count >= 64) break;
                int eq = line.IndexOf('=');
                if (eq < 1) continue;
                string k = line.Substring(0, eq), v = line.Substring(eq + 1).TrimEnd('\r');
                if (!MetaKeyOk(k)) continue;
                try { d[k] = Uri.UnescapeDataString(v); }
                catch (UriFormatException) { d[k] = v; }
            }
            return d;
        }

        // A folder listing of nginx (autoindex_format json). Only files with a name TrackVice could have written are taken.
        public static List<StoreEntry> ParseListing(byte[] body, string dir)
        {
            List<StoreEntry> l = new List<StoreEntry>();
            if (body == null || body.Length == 0) return l;
            if (body.Length > MaxListing) throw new StoreException(Stores.TooLarge("The list of the receiver", MaxListing));
            List<object> items;
            bool complete = false;
            try { items = ImeJson.Parse(Encoding.UTF8.GetString(body).TrimStart('\uFEFF'), out complete) as List<object>; }
            catch (Exception) { throw new StoreException("The receiver did not answer with a list of files."); }
            // Only a whole, well-formed list: a cut-off or malformed answer gives nothing, not a part.
            if (items == null || !complete) throw new StoreException("The receiver did not answer with a list of files.");
            foreach (object o in items)
            {
                if (l.Count >= MaxListed) break;
                Dictionary<string, object> d = o as Dictionary<string, object>;
                if (d == null || !string.Equals(Http.Str(d, "type"), "file", StringComparison.Ordinal)) continue;
                string name = Http.Str(d, "name");
                if (string.IsNullOrEmpty(name) || name.Length > 255 || name.IndexOf('/') >= 0) continue;
                string full = dir.Length > 0 ? dir + "/" + name : name;
                if (!Stores.SafeName(full)) continue;
                StoreEntry e = new StoreEntry();
                e.Name = full;
                long? size = ImeJson.Long(ImeJson.Get(d, "size"));
                e.Size = size.HasValue && size.Value >= 0 ? size.Value : 0;
                DateTime t;
                string mt = Http.Str(d, "mtime");
                if (mt != null && DateTime.TryParseExact(mt, "r", CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out t))
                    e.ModifiedUtc = Txt.Sane(DateTime.SpecifyKind(t, DateTimeKind.Utc));
                l.Add(e);
            }
            return l;
        }
    }

    // The HTTP of a receiver over the network: TLS 1.2, no redirects, answers read up to a bound.
    public sealed class ReceiverWeb : IReceiverHttp, IReceiverConditional
    {
        public ReceiverReply Send(string method, string url, byte[] body, long maxBytes)
        {
            return Send(method, url, body, maxBytes, null);
        }

        public ReceiverReply GetIfNoneMatch(string url, string etag, long maxBytes)
        {
            return Send("GET", url, null, maxBytes, StoreVersion.Clean(etag));
        }

        ReceiverReply Send(string method, string url, byte[] body, long maxBytes, string ifNoneMatch)
        {
            HttpWebRequest req = Http.Request(url);
            req.Method = method;
            if (ifNoneMatch != null) req.Headers[HttpRequestHeader.IfNoneMatch] = ifNoneMatch;
            // The token is in the address: an answer that sends it elsewhere is returned as it is, never followed.
            req.AllowAutoRedirect = false;
            req.Timeout = 300000;
            req.ReadWriteTimeout = 300000;
            if (body != null)
            {
                req.ContentType = "application/octet-stream";
                req.ContentLength = body.Length;
            }
            HttpWebResponse resp;
            try
            {
                if (body != null) using (Stream s = req.GetRequestStream()) s.Write(body, 0, body.Length);
                resp = (HttpWebResponse)req.GetResponse();
            }
            catch (WebException ex)
            {
                resp = ex.Response as HttpWebResponse;
                if (resp == null) throw new StoreException("Could not reach " + req.RequestUri.Host + ": " + ex.Message);
            }
            catch (IOException ex) { throw new StoreException("Could not reach " + req.RequestUri.Host + ": " + ex.Message); }
            using (resp)
            {
                ReceiverReply r = new ReceiverReply();
                r.Status = (int)resp.StatusCode;
                r.ETag = StoreVersion.Clean(resp.Headers[HttpResponseHeader.ETag]);
                if (r.Status != 200) return r;
                string tooLarge = Stores.TooLarge("The answer of the receiver", maxBytes);
                if (resp.ContentLength > maxBytes) throw new StoreException(tooLarge);
                using (Stream s = resp.GetResponseStream()) r.Body = Stores.ReadCapped(s, maxBytes, tooLarge);
                return r;
            }
        }
    }

    // The links and the server configuration of a receiver for one customer.
    public sealed class ReceiverLinks
    {
        public string Server = "", Folder = "", UploadToken = "", ViewerToken = "";

        public string Upload
        {
            get { return Base + "?" + ReceiverStore.Marker + "&sig=" + UploadToken; }
        }

        public string Viewer
        {
            get { return Base + "?" + ReceiverStore.Marker + "&sig=" + ViewerToken; }
        }

        string Base
        {
            get { return "https://" + Server + "/" + Folder; }
        }

        // A token: 32 random bytes as base64url, 43 characters.
        public static string NewToken()
        {
            byte[] b = new byte[32];
            using (RNGCryptoServiceProvider rng = new RNGCryptoServiceProvider()) rng.GetBytes(b);
            return Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }

        // Null when the name is a server name TrackVice puts in a link and a configuration: a host name, or one with a port.
        public static string ServerProblem(string server)
        {
            string s = (server ?? "").Trim();
            if (s.Length == 0 || s.Length > 253) return "Enter the name of the server, such as trackvice.contoso.com.";
            int colon = s.LastIndexOf(':');
            string host = colon > 0 ? s.Substring(0, colon) : s;
            if (colon > 0)
            {
                int port;
                if (!int.TryParse(s.Substring(colon + 1), NumberStyles.None, CultureInfo.InvariantCulture, out port) || port < 1 || port > 65535) return "The port after : is not a number from 1 to 65535.";
            }
            foreach (string label in host.Split('.'))
            {
                if (label.Length == 0 || label.Length > 63 || label[0] == '-' || label[label.Length - 1] == '-') return "That is not a server name.";
                foreach (char c in label) if (!(c >= 'a' && c <= 'z' || c >= 'A' && c <= 'Z' || c >= '0' && c <= '9' || c == '-')) return "That is not a server name.";
            }
            if (host.IndexOf('.') < 0) return "Use the full name of the server, with its domain, as on its certificate.";
            return null;
        }

        public static ReceiverLinks Make(string server, string folder)
        {
            string p = ServerProblem(server);
            if (p != null) throw new StoreException(p);
            string f = (folder ?? "").Trim();
            if (!ReceiverStore.FolderOk(f)) throw new StoreException("The folder name must be 3 to 63 lower case letters, digits and -.");
            ReceiverLinks l = new ReceiverLinks();
            l.Server = server.Trim().ToLowerInvariant();
            l.Folder = f;
            l.UploadToken = NewToken();
            l.ViewerToken = NewToken();
            return l;
        }

        public const string DockerImage = "nginxinc/nginx-unprivileged:1.26.2-alpine";
        public const int DockerPort = 8443, HealthPort = 8081;
        // The most one PUT may be: a packed session (128 MB of JSON at most, a few MB in practice), and a log bundle (60 MB).
        public const string SessionsMax = "32m", LogsMax = "64m";
        public const int DefaultQuotaGb = 20;

        // Shell lines for the server: a filesystem of a fixed size for the files, so an upload token that was copied off
        // a device can fill that and nothing else. nosuid, nodev and noexec: nothing in it runs.
        public static string QuotaCommands(string dir, int gb)
        {
            string d = SafePath(dir, "/srv/trackvice");
            int size = Math.Max(1, Math.Min(10000, gb));
            StringBuilder b = new StringBuilder();
            b.Append("# A filesystem of ").Append(size).Append(" GB for the TrackVice files, mounted at ").Append(d).Append(" (run as root, once).\n");
            b.Append("fallocate -l ").Append(size).Append("G ").Append(d).Append(".img\n");
            b.Append("mkfs.ext4 -q -F ").Append(d).Append(".img\n");
            b.Append("mkdir -p ").Append(d).Append("\n");
            b.Append("echo '").Append(d).Append(".img ").Append(d).Append(" ext4 loop,nosuid,nodev,noexec 0 2' >> /etc/fstab\n");
            b.Append("mount ").Append(d).Append("\n");
            return b.ToString();
        }

        static string SafePath(string p, string fallback)
        {
            string r = string.IsNullOrWhiteSpace(p) ? fallback : p.Trim();
            foreach (char c in r) if (!(c >= 'a' && c <= 'z' || c >= 'A' && c <= 'Z' || c >= '0' && c <= '9' || c == '/' || c == '-' || c == '_' || c == '.')) throw new StoreException("The folder on the server may only hold letters, digits and / - _ .");
            if (r.IndexOf("..", StringComparison.Ordinal) >= 0 || !r.StartsWith("/", StringComparison.Ordinal)) throw new StoreException("The folder on the server must be a full path, without ..");
            return r;
        }

        string Id
        {
            get { return Folder.Replace('-', '_'); }
        }

        // An nginx configuration for this folder, for /etc/nginx/conf.d/. It needs only modules of the standard nginx
        // packages (dav, autoindex, map, limit_req). Keep it like a password: it holds both tokens.
        public string Nginx(string root)
        {
            return Http(SafePath(root, "/srv/trackvice"), "/etc/ssl/trackvice", "/var/log/nginx/trackvice.log", "/var/log/nginx/trackvice-error.log", null);
        }

        // The whole nginx.conf for the container of DockerCompose: no user, temporary files in /tmp, logs to the console.
        public string DockerNginx()
        {
            StringBuilder b = new StringBuilder();
            b.Append("# TrackVice receiver in a container. Keep this file like a password: it holds both tokens.\n");
            b.Append("worker_processes 1;\n");
            b.Append("pid /tmp/nginx.pid;\n");
            b.Append("error_log /dev/stderr emerg;\n");
            b.Append("events { worker_connections 1024; }\n\n");
            b.Append("http {\n");
            b.Append("    client_body_temp_path /tmp/client_body;\n");
            b.Append("    proxy_temp_path /tmp/proxy;\n");
            b.Append("    fastcgi_temp_path /tmp/fastcgi;\n");
            b.Append("    uwsgi_temp_path /tmp/uwsgi;\n");
            b.Append("    scgi_temp_path /tmp/scgi;\n");
            b.Append("    default_type application/octet-stream;\n\n");
            foreach (string line in Http("/srv/trackvice", "/etc/nginx/certs", "/dev/stdout", "/dev/stderr", DockerPort.ToString(CultureInfo.InvariantCulture)).TrimEnd('\n').Split('\n'))
                b.Append(line.Length > 0 ? "    " + line : "").Append('\n');
            b.Append("\n    # Only for the health check of the container, on its own loopback: never published.\n");
            b.Append("    server {\n");
            b.Append("        listen 127.0.0.1:").Append(HealthPort).Append(";\n");
            b.Append("        access_log off;\n");
            b.Append("        location = /healthz { return 204; }\n");
            b.Append("        location / { return 404; }\n");
            b.Append("    }\n");
            b.Append("}\n");
            return b.ToString();
        }

        // docker-compose.yml for DockerNginx: a pinned image that runs as a user without rights, a read-only root, the files
        // in a named volume, the certificate from ./certs, and a health check.
        public string DockerCompose()
        {
            return DockerCompose(null);
        }

        // True for an image digest as Docker writes it: sha256: and 64 lower case hex digits.
        public static bool DigestOk(string d)
        {
            if (d == null || d.Length != 71 || !d.StartsWith("sha256:", StringComparison.Ordinal)) return false;
            for (int i = 7; i < d.Length; i++) if (!(d[i] >= '0' && d[i] <= '9' || d[i] >= 'a' && d[i] <= 'f')) return false;
            return true;
        }

        // With a digest the image is pinned by it as well as by its tag, so the registry cannot change what runs.
        public string DockerCompose(string digest)
        {
            if (digest != null && !DigestOk(digest)) throw new StoreException("That is not an image digest: sha256: and 64 hex digits.");
            string image = DockerImage + (digest != null ? "@" + digest : "");
            int colon = Server.LastIndexOf(':');
            string port = colon > 0 ? Server.Substring(colon + 1) : "443";
            StringBuilder b = new StringBuilder();
            b.Append("# TrackVice receiver for ").Append(Folder).Append(". Put nginx.conf beside this file and the certificate in ./certs\n");
            b.Append("# (fullchain.pem and privkey.pem, readable by user 101), then: docker compose up -d\n");
            if (digest == null)
            {
                b.Append("# Pin the image by its digest too, so the registry cannot change what runs. On the server, once:\n");
                b.Append("#   docker pull ").Append(DockerImage).Append("\n");
                b.Append("#   docker inspect --format '{{index .RepoDigests 0}}' ").Append(DockerImage).Append("\n");
                b.Append("# and write the @sha256:... it prints after the tag in both image: lines below.\n");
            }
            b.Append("services:\n");
            b.Append("  # Once, before nginx: a new volume belongs to root, and nginx runs as user 101.\n");
            b.Append("  trackvice-volume:\n");
            b.Append("    image: ").Append(image).Append("\n");
            b.Append("    user: \"0:0\"\n");
            b.Append("    read_only: true\n");
            b.Append("    cap_drop: [ALL]\n");
            b.Append("    cap_add: [CHOWN]\n");
            b.Append("    network_mode: none\n");
            b.Append("    entrypoint: [\"chown\", \"101:101\", \"/srv/trackvice\"]\n");
            b.Append("    volumes:\n");
            b.Append("      - trackvice-data:/srv/trackvice\n");
            b.Append("  trackvice:\n");
            b.Append("    image: ").Append(image).Append("\n");
            b.Append("    restart: unless-stopped\n");
            b.Append("    depends_on:\n");
            b.Append("      trackvice-volume:\n");
            b.Append("        condition: service_completed_successfully\n");
            b.Append("    user: \"101:101\"\n");
            b.Append("    read_only: true\n");
            b.Append("    cap_drop: [ALL]\n");
            b.Append("    security_opt: [\"no-new-privileges:true\"]\n");
            b.Append("    tmpfs: [\"/tmp:size=128m,mode=1777\"]\n");
            b.Append("    ports: [\"").Append(port).Append(":").Append(DockerPort).Append("\"]\n");
            b.Append("    volumes:\n");
            b.Append("      - ./nginx.conf:/etc/nginx/nginx.conf:ro\n");
            b.Append("      - ./certs:/etc/nginx/certs:ro\n");
            b.Append("      - trackvice-data:/srv/trackvice\n");
            b.Append("    healthcheck:\n");
            b.Append("      test: [\"CMD\", \"wget\", \"-q\", \"-O\", \"/dev/null\", \"http://127.0.0.1:").Append(HealthPort).Append("/healthz\"]\n");
            b.Append("      interval: 30s\n");
            b.Append("      timeout: 5s\n");
            b.Append("      retries: 3\n");
            b.Append("volumes:\n");
            b.Append("  trackvice-data:\n");
            b.Append("    # A named volume can fill the whole disk of the host. To cap it, make a filesystem of a fixed size\n");
            b.Append("    # (TrackVice shows the commands; mounted at /srv/trackvice-data) and use it here instead:\n");
            b.Append("    # driver_opts: { type: none, o: bind, device: /srv/trackvice-data }\n");
            return b.ToString();
        }

        string Http(string root, string certs, string accessLog, string errorLog, string listen)
        {
            string host = Server;
            int colon = host.LastIndexOf(':');
            string name = colon > 0 ? host.Substring(0, colon) : host;
            string port = listen ?? (colon > 0 ? host.Substring(colon + 1) : "443");
            string v = "$trackvice_" + Id;
            StringBuilder b = new StringBuilder();
            b.Append("# TrackVice receiver for the folder ").Append(Folder).Append(". Keep this file like a password: it holds both tokens.\n");
            b.Append("# Devices can only PUT files under ").Append(Folder).Append("/sessions/ and ").Append(Folder).Append("/logs/; the viewer can only GET and list them.\n");
            // Two maps with short keys, so nginx needs no larger map_hash_bucket_size: the token gives the role, and the
            // method with the role gives what is allowed.
            b.Append("map $arg_sig $trackvice_role_").Append(Id).Append(" {\n");
            b.Append("    default none;\n");
            // As regular expressions: nginx compares plain map keys without case, and a token must match exactly.
            b.Append("    \"~^").Append(UploadToken).Append("$\" upload;\n");
            b.Append("    \"~^").Append(ViewerToken).Append("$\" read;\n");
            b.Append("}\n");
            b.Append("map \"$request_method:$trackvice_role_").Append(Id).Append("\" ").Append(v).Append(" {\n");
            b.Append("    default deny;\n");
            b.Append("    \"PUT:upload\" upload;\n");
            b.Append("    \"GET:read\" read;\n");
            b.Append("}\n\n");
            b.Append("# The token is in the address: it is left out of the access log, and the error log keeps only emergencies,\n");
            b.Append("# because nginx writes the whole request line in error lines (a full disk is logged as alert). Watch the disk instead.\n");
            b.Append("log_format trackvice_").Append(Id).Append(" '$remote_addr [$time_local] \"$request_method $uri\" $status $body_bytes_sent';\n");
            b.Append("# Per address: many devices behind one office address upload every few seconds, so this is generous.\n");
            b.Append("limit_req_zone $binary_remote_addr zone=trackvice_req_").Append(Id).Append(":10m rate=30r/s;\n");
            b.Append("limit_conn_zone $binary_remote_addr zone=trackvice_conn_").Append(Id).Append(":10m;\n\n");
            b.Append("server {\n");
            b.Append("    listen ").Append(port).Append(" ssl;\n");
            b.Append("    server_name ").Append(name).Append(";\n");
            b.Append("    ssl_certificate     ").Append(certs).Append("/fullchain.pem;\n");
            b.Append("    ssl_certificate_key ").Append(certs).Append("/privkey.pem;\n");
            b.Append("    ssl_protocols TLSv1.2 TLSv1.3;\n");
            b.Append("    ssl_prefer_server_ciphers off;\n");
            b.Append("    ssl_session_tickets off;\n");
            b.Append("    access_log ").Append(accessLog).Append(" trackvice_").Append(Id).Append(";\n");
            b.Append("    error_log ").Append(errorLog).Append(" emerg;\n");
            b.Append("    server_tokens off;\n");
            b.Append("    root ").Append(root).Append(";\n");
            b.Append("    disable_symlinks on;\n");
            b.Append("    autoindex off;\n");
            b.Append("    # A session is at most a few MB packed, a log bundle at most 60 MB. Slow senders are cut off.\n");
            b.Append("    client_max_body_size 1k;\n");
            b.Append("    client_body_timeout 30s;\n");
            b.Append("    client_header_timeout 15s;\n");
            b.Append("    send_timeout 30s;\n");
            b.Append("    keepalive_timeout 30s;\n");
            b.Append("    limit_req zone=trackvice_req_").Append(Id).Append(" burst=200 nodelay;\n");
            b.Append("    limit_conn trackvice_conn_").Append(Id).Append(" 50;\n");
            b.Append("    limit_req_status 429;\n");
            b.Append("    limit_conn_status 429;\n");
            b.Append("    add_header Strict-Transport-Security \"max-age=31536000\" always;\n");
            b.Append("    add_header Cache-Control no-store always;\n");
            b.Append("    add_header X-Content-Type-Options nosniff always;\n\n");
            b.Append("    # A session, its summary or a log bundle: PUT with the upload token, GET with the viewer token.\n");
            foreach (string[] place in new string[][] { new string[] { "sessions", SessionsMax }, new string[] { "logs", LogsMax } })
            {
                b.Append("    location ~ \"^/").Append(Folder).Append("/").Append(place[0]).Append("/[A-Za-z0-9_][A-Za-z0-9._-]{0,200}$\" {\n");
                b.Append("        if (").Append(v).Append(" = deny) { return 403; }\n");
                b.Append("        limit_except GET PUT { deny all; }\n");
                b.Append("        client_max_body_size ").Append(place[1]).Append(";\n");
                b.Append("        dav_methods PUT;\n");
                b.Append("        create_full_put_path on;\n");
                b.Append("        dav_access user:rw;\n");
                b.Append("    }\n\n");
            }
            b.Append("    # The list of a folder, for the viewer only.\n");
            b.Append("    location ~ \"^/").Append(Folder).Append("/(sessions|logs)/$\" {\n");
            b.Append("        if (").Append(v).Append(" != read) { return 403; }\n");
            b.Append("        autoindex on;\n");
            b.Append("        autoindex_format json;\n");
            b.Append("    }\n\n");
            b.Append("    # For a health check: no token, nothing in it.\n");
            b.Append("    location = /healthz { access_log off; return 204; }\n\n");
            b.Append("    location / { return 403; }\n");
            b.Append("}\n");
            return b.ToString();
        }
    }
}

namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Text;

    // One check of a receiver, as the setup shows it.
    public sealed class ReceiverCheckLine
    {
        public bool Ok;
        public string Text = "";
    }

    // Checks a receiver with its two links: the viewer can list, the upload token can write and cannot read or list.
    // It writes one small file, logs/trackvice-check.txt, and reads it back.
    public static class ReceiverCheck
    {
        public const string ProbeName = "logs/trackvice-check.txt";

        static ReceiverCheckLine L(bool ok, string text)
        {
            ReceiverCheckLine l = new ReceiverCheckLine();
            l.Ok = ok;
            l.Text = text;
            return l;
        }

        public static List<ReceiverCheckLine> Run(ReceiverLinks links, IReceiverHttp http, DateTime nowUtc)
        {
            List<ReceiverCheckLine> l = new List<ReceiverCheckLine>();
            ReceiverStore device = new ReceiverStore(links.Upload, http);
            ReceiverStore viewer = new ReceiverStore(links.Viewer, http);
            byte[] probe = Encoding.UTF8.GetBytes("TrackVice check " + nowUtc.ToString("o", System.Globalization.CultureInfo.InvariantCulture));
            try { device.Put(ProbeName, probe, null); l.Add(L(true, "The upload token can write.")); }
            catch (StoreException e) { l.Add(L(false, "The upload token cannot write: " + e.Message)); }
            try
            {
                byte[] back = viewer.Get(ProbeName, 4096);
                l.Add(L(Encoding.UTF8.GetString(back) == Encoding.UTF8.GetString(probe), "The viewer token reads what was written."));
            }
            catch (StoreException e) { l.Add(L(false, "The viewer token cannot read: " + e.Message)); }
            try { viewer.List(LogBundle.Prefix); l.Add(L(true, "The viewer token can list.")); }
            catch (StoreException e) { l.Add(L(false, "The viewer token cannot list: " + e.Message)); }
            bool read = true, list = true, write = true;
            try { device.Get(ProbeName, 4096); } catch (StoreException) { read = false; }
            try { device.List(LogBundle.Prefix); } catch (StoreException) { list = false; }
            try { viewer.Put(ProbeName, probe, null); } catch (StoreException) { write = false; }
            l.Add(L(!read, read ? "The upload token can READ: fix the server before devices get it." : "The upload token cannot read."));
            l.Add(L(!list, list ? "The upload token can LIST: fix the server before devices get it." : "The upload token cannot list."));
            l.Add(L(!write, write ? "The viewer token can WRITE: fix the server." : "The viewer token cannot write."));
            return l;
        }

        public static bool AllOk(List<ReceiverCheckLine> l)
        {
            foreach (ReceiverCheckLine x in l) if (!x.Ok) return false;
            return l.Count > 0;
        }
    }

    // A new customer whose devices upload to a receiver of their own. The customer code, the platform script in Intune and
    // saving the customer are those of Add customer; only the links come from the receiver. TrackVice itself, its updates
    // and diagnostics requests still come from Hosted storage.
    public sealed class ReceiverCustomerRun
    {
        public string Server = "", Folder = "", Root = "/srv/trackvice";
        public ReceiverLinks Links;
        public readonly AddCustomerRun Run = new AddCustomerRun();

        public ReceiverCustomerRun()
        {
            // No container in Hosted storage is made or checked for it.
            Run.OwnAzure = true;
        }

        public string Customer
        {
            get { return Run.Customer; }
            set { Run.Customer = value ?? ""; }
        }

        // The folder name a customer gets unless one is typed: tv- and the name, as its container would be.
        public static string FolderFor(string customer)
        {
            StringBuilder b = new StringBuilder("tv-");
            foreach (char c in (customer ?? "").Trim().ToLowerInvariant())
            {
                if (c >= 'a' && c <= 'z' || c >= '0' && c <= '9') b.Append(c);
                else if (b[b.Length - 1] != '-') b.Append('-');
            }
            string f = b.ToString().TrimEnd('-');
            if (f.Length > 63) f = f.Substring(0, 63).TrimEnd('-');
            return f.Length < 3 ? "tv-customer" : f;
        }

        public string Problem(CustomerBook book)
        {
            if ((Customer ?? "").Trim().Length == 0) return "Enter the name of the customer.";
            string p = Run.Problem(book);
            if (p != null) return p;
            p = ReceiverLinks.ServerProblem(Server);
            if (p != null) return p;
            if (!ReceiverStore.FolderOk((Folder ?? "").Trim())) return "The folder name must be 3 to 63 lower case letters, digits and -.";
            return null;
        }

        // The tokens, once: pressing again keeps them, so a configuration already on the server stays right.
        public void MakeLinks(CustomerBook book)
        {
            string p = Problem(book);
            if (p != null) throw new StoreException(p);
            if (Links != null && Links.Server == Server.Trim().ToLowerInvariant() && Links.Folder == Folder.Trim()) return;
            Links = ReceiverLinks.Make(Server, Folder);
            Run.Upload = Links.Upload;
            Run.Viewer = Links.Viewer;
            Run.Container = Links.Folder;
        }

        public string Nginx
        {
            get { return Links == null ? "" : Links.Nginx(Root); }
        }
    }
}

namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Text;

    // A receiver in memory that keeps the rules of the nginx configuration, for the demo and screenshots.
    public sealed class DemoReceiver : IReceiverHttp
    {
        readonly Dictionary<string, byte[]> files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        public string UploadToken = "", ViewerToken = "";

        public ReceiverReply Send(string method, string url, byte[] body, long maxBytes)
        {
            ReceiverReply r = new ReceiverReply();
            Uri u = new Uri(url);
            string sig = null;
            foreach (string p in u.Query.TrimStart('?').Split('&')) if (p.StartsWith("sig=", StringComparison.Ordinal)) sig = p.Substring(4);
            string path = u.AbsolutePath;
            string[] parts = path.Trim('/').Split('/');
            bool inFolders = parts.Length >= 2 && (parts[1] == "sessions" || parts[1] == "logs");
            if (!inFolders) { r.Status = 403; return r; }
            if (path.EndsWith("/", StringComparison.Ordinal))
            {
                if (method != "GET" || sig != ViewerToken) { r.Status = 403; return r; }
                StringBuilder j = new StringBuilder("[");
                foreach (KeyValuePair<string, byte[]> f in files)
                {
                    if (!f.Key.StartsWith(path, StringComparison.Ordinal)) continue;
                    if (j.Length > 1) j.Append(',');
                    j.Append("{\"name\":\"").Append(f.Key.Substring(path.Length)).Append("\",\"type\":\"file\",\"mtime\":\"").Append(DateTime.UtcNow.ToString("r")).Append("\",\"size\":").Append(f.Value.Length).Append('}');
                }
                r.Status = 200;
                r.Body = Encoding.UTF8.GetBytes(j.Append(']').ToString());
                return r;
            }
            if (method == "PUT" && sig == UploadToken) { files[path] = body ?? new byte[0]; r.Status = 201; return r; }
            if (method == "GET" && sig == ViewerToken)
            {
                byte[] b;
                if (!files.TryGetValue(path, out b)) { r.Status = 404; return r; }
                r.Status = 200;
                r.Body = b;
                return r;
            }
            r.Status = 403;
            return r;
        }
    }
}
