namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.Text;
    using System.Text.RegularExpressions;

    // A receiver of the customer's own: links, the rules of the nginx configuration, old and new agents, hostile listings.
    public static class ReceiverStoreTests
    {
        const string Up = "UPupUPupUPupUPupUPupUPupUPupUPupUPupUPupUPu", Rd = "RDrdRDrdRDrdRDrdRDrdRDrdRDrdRDrdRDrdRDrdRDr";
        const string Base = "https://tv.contoso.example/tv-contoso";
        static readonly DateTime Now = new DateTime(2026, 11, 28, 23, 0, 0, DateTimeKind.Utc);

        // Answers as the nginx configuration of ReceiverLinks.Nginx does: PUT with the upload token and GET with the viewer
        // token, under <folder>/sessions/ and <folder>/logs/, a folder list for the viewer, 403 for everything else.
        sealed class FakeReceiver : IReceiverHttp
        {
            public readonly Dictionary<string, byte[]> Files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            public readonly Dictionary<string, DateTime> Times = new Dictionary<string, DateTime>(StringComparer.Ordinal);
            public readonly List<string> Asked = new List<string>();
            public DateTime Clock = Now;
            public string Listing;
            public int Redirect;
            static readonly Regex File = new Regex("^/tv-contoso/(sessions|logs)/[A-Za-z0-9_][A-Za-z0-9._-]{0,200}$");
            static readonly Regex Dir = new Regex("^/tv-contoso/(sessions|logs)/$");

            public ReceiverReply Send(string method, string url, byte[] body, long maxBytes)
            {
                Asked.Add(method + " " + url);
                ReceiverReply r = new ReceiverReply();
                if (Redirect != 0) { r.Status = Redirect; return r; }
                Uri u = new Uri(url);
                string path = Uri.UnescapeDataString(u.AbsolutePath);
                string sig = null;
                foreach (string p in u.Query.TrimStart('?').Split('&')) if (p.StartsWith("sig=")) sig = p.Substring(4);
                string role = method == "PUT" && sig == Up ? "upload" : method == "GET" && sig == Rd ? "read" : "deny";
                if (u.Host != "tv.contoso.example") { r.Status = 404; return r; }
                if (File.IsMatch(u.AbsolutePath))
                {
                    if (role == "deny") { r.Status = 403; return r; }
                    if (method == "PUT") { Files[path] = body; Times[path] = Clock; r.Status = 201; return r; }
                    byte[] b;
                    if (!Files.TryGetValue(path, out b)) { r.Status = 404; return r; }
                    if (b.Length > maxBytes) throw new StoreException("too large");
                    r.Status = 200; r.Body = b; return r;
                }
                if (Dir.IsMatch(u.AbsolutePath))
                {
                    if (role != "read") { r.Status = 403; return r; }
                    if (Listing != null) { r.Status = 200; r.Body = Encoding.UTF8.GetBytes(Listing); return r; }
                    StringBuilder j = new StringBuilder("[");
                    foreach (KeyValuePair<string, byte[]> f in Files)
                    {
                        if (!f.Key.StartsWith(path, StringComparison.Ordinal) || f.Key.Substring(path.Length).IndexOf('/') >= 0) continue;
                        if (j.Length > 1) j.Append(',');
                        j.Append("{\"name\":\"").Append(f.Key.Substring(path.Length)).Append("\",\"type\":\"file\",\"mtime\":\"").Append(Times[f.Key].ToString("r")).Append("\",\"size\":").Append(f.Value.Length).Append('}');
                    }
                    j.Append(']');
                    if (j.Length == 2 && !HasDir(path)) { r.Status = 404; return r; }
                    r.Status = 200; r.Body = Encoding.UTF8.GetBytes(j.ToString()); return r;
                }
                r.Status = 403;
                return r;
            }

            bool HasDir(string path)
            {
                foreach (string k in Files.Keys) if (k.StartsWith(path, StringComparison.Ordinal)) return true;
                return false;
            }

            public int Count(string start)
            {
                int n = 0;
                foreach (string a in Asked) if (a.StartsWith(start, StringComparison.Ordinal)) n++;
                return n;
            }
        }

        public static void Run()
        {
            Links();
            Routing();
            Names();
            NewAgent();
            OldAgent();
            Tokens();
            Hostile();
            Meta();
            Setup();
            Check();
            Customer();
            Destinations();
        }

        static void Links()
        {
            string good = Base + "?tvr=1&sig=" + Up;
            T.Eq(null, ReceiverStore.LinkProblem(good), "receiver link: a good one");
            T.Check(ReceiverStore.LinkProblem("https://tv.contoso.example:8443/tv-contoso?tvr=1&sig=" + Up) == null, "receiver link: a port is fine");
            string[] bad =
            {
                "http://tv.contoso.example/tv-contoso?tvr=1&sig=" + Up,
                "https://user:pw@tv.contoso.example/tv-contoso?tvr=1&sig=" + Up,
                "https://tv.contoso.example/tv-contoso/sessions?tvr=1&sig=" + Up,
                "https://tv.contoso.example/?tvr=1&sig=" + Up,
                "https://tv.contoso.example/TV?tvr=1&sig=" + Up,
                "https://tv.contoso.example/tv-contoso?sig=" + Up,
                "https://tv.contoso.example/tv-contoso?tvr=1",
                "https://tv.contoso.example/tv-contoso?tvr=1&sig=short",
                "https://tv.contoso.example/tv-contoso?tvr=1&sig=" + Up + "&sig=" + Rd,
                "https://tv.contoso.example/tv-contoso?tvr=1&tvr=1&sig=" + Up,
                "https://tv.contoso.example/tv-contoso?tvr=1&sig=" + Up + "&x=1",
                "https://tv.contoso.example/tv-contoso?tvr=1&sig=" + Up.Substring(1) + "%",
                "https://tv.contoso.example/tv-contoso?tvr=1&sig=" + Up + "#frag",
                "",
                null,
            };
            foreach (string b in bad) T.Check(ReceiverStore.LinkProblem(b) != null, "receiver link refused: " + b);
            bool threw = false;
            try { new ReceiverStore("https://tv.contoso.example/x?tvr=1&sig=" + Up, new FakeReceiver()); }
            catch (StoreException) { threw = true; }
            T.Check(threw, "receiver link: a store is not made from a bad link");
            T.Check(ReceiverStore.IsReceiver(good) && !ReceiverStore.IsReceiver("https://a.blob.core.windows.net/c?sv=1&sp=cw&sig=x") && !ReceiverStore.IsReceiver("https://a.example/c?xtvr=1"), "receiver link: told apart from an Azure link");
        }

        static void Routing()
        {
            T.Check(Stores.Open(Base + "?tvr=1&sig=" + Up) is ReceiverStore, "receiver: Stores.Open takes a receiver link");
            T.Check(Stores.Open("https://contoso.blob.core.windows.net/tv-contoso?sv=2022-11-02&sp=cw&sig=abc") is AzureStore, "receiver: an Azure link is Azure as before");
            ReceiverStore s = new ReceiverStore(Base + "?tvr=1&sig=" + Up, new FakeReceiver());
            T.Eq("https://tv.contoso.example/tv-contoso", s.Title, "receiver: the title has no token");
        }

        static void Names()
        {
            ReceiverStore s = new ReceiverStore(Base + "?tvr=1&sig=" + Up, new FakeReceiver());
            T.Eq(Base + "/sessions/a%3Fb%23c%25d.json.gz?tvr=1&sig=" + Up, s.UrlOf("sessions/a?b#c%d.json.gz"), "receiver: a name is escaped and cannot cut the token off");
            foreach (string n in new string[] { "../x", "sessions/../x", "a\\b", "", "sessions//x" })
            {
                bool threw = false;
                try { s.UrlOf(n); } catch (StoreException) { threw = true; }
                T.Check(threw, "receiver: a name that leaves the folder is refused (" + n + ")");
            }
        }

        static Session Sample(string computer)
        {
            Session s = new Session();
            s.Computer = computer;
            s.AppVersion = "2.2.0";
            return s;
        }

        static void NewAgent()
        {
            FakeReceiver srv = new FakeReceiver();
            ReceiverStore device = new ReceiverStore(Base + "?tvr=1&sig=" + Up, srv);
            ReceiverStore viewer = new ReceiverStore(Base + "?tvr=1&sig=" + Rd, srv);
            Session s = Sample("CONTOSO-LT0500");
            device.Put(AgentData.BlobName("abc123"), AgentData.Pack(s), AgentData.Summary(s, Now, false));
            T.Check(srv.Files.ContainsKey("/tv-contoso/sessions/abc123.json.gz") && srv.Files.ContainsKey("/tv-contoso/sessions/abc123.json.gz.meta"), "receiver: a new agent puts the session and its summary");
            List<StoreEntry> l = viewer.List(AgentData.Prefix);
            T.Eq(1, l.Count, "receiver: the viewer lists the session, not the summary file");
            T.Eq("CONTOSO-LT0500", l[0].Meta["computer"], "receiver: the summary comes with it");
            T.Eq(Now, l[0].ModifiedUtc, "receiver: with the time of the server");
            int gets = srv.Count("GET");
            viewer.List(AgentData.Prefix);
            T.Eq(gets + 1, srv.Count("GET"), "receiver: an unchanged summary is not read again, only the folder");
            List<RemoteDeployment> rows = new AgentCatalog(viewer).List(Now.AddDays(-1));
            T.Check(rows.Count == 1 && rows[0].Device == "CONTOSO-LT0500", "receiver: the agent list shows the device");
            T.Check(AgentData.Unpack(viewer.Get(l[0].Name)).Computer == "CONTOSO-LT0500", "receiver: the viewer reads the session");
            T.Eq(0, viewer.List(LogBundle.Prefix).Count, "receiver: a folder that is not there yet is empty");
        }

        // Agents of 2.0.x to 2.1.1 see an https link and upload as to Azure: the same PUT, no .meta.
        static void OldAgent()
        {
            FakeReceiver srv = new FakeReceiver();
            AzureStore old = new AzureStore(Base + "?tvr=1&sig=" + Up);
            string url = old.UrlOf(AgentData.BlobName("old1"));
            T.Eq(Base + "/sessions/old1.json.gz?tvr=1&sig=" + Up, url, "receiver: an old agent puts to the same address");
            Session s = Sample("CONTOSO-OLD1");
            srv.Send("PUT", url, AgentData.Pack(s), 4096);
            ReceiverStore viewer = new ReceiverStore(Base + "?tvr=1&sig=" + Rd, srv);
            List<StoreEntry> l = viewer.List(AgentData.Prefix);
            T.Check(l.Count == 1 && l[0].Meta.ContainsKey("computer") && l[0].Meta["computer"] == "CONTOSO-OLD1", "receiver: without a .meta the viewer reads the session for its summary");
            int gets = srv.Count("GET");
            viewer.List(AgentData.Prefix);
            T.Eq(gets + 1, srv.Count("GET"), "receiver: and not again while it is unchanged");
            srv.Clock = Now.AddMinutes(1);
            srv.Send("PUT", url, AgentData.Pack(Sample("CONTOSO-OLD1B")), 4096);
            T.Eq("CONTOSO-OLD1B", viewer.List(AgentData.Prefix)[0].Meta["computer"], "receiver: read again when it changed");
            for (int i = 0; i < ReceiverStore.MaxSummariesRead + 10; i++)
                srv.Send("PUT", Base + "/sessions/many" + i + ".json.gz?tvr=1&sig=" + Up, AgentData.Pack(Sample("PC" + i)), 4096);
            gets = srv.Count("GET");
            List<StoreEntry> many = viewer.List(AgentData.Prefix);
            T.Check(srv.Count("GET") - gets <= ReceiverStore.MaxSummariesRead + 1, "receiver: at most " + ReceiverStore.MaxSummariesRead + " sessions are read for their summary per list");
            T.Eq(ReceiverStore.MaxSummariesRead + 11, many.Count, "receiver: every session is listed all the same");
        }

        static void Tokens()
        {
            FakeReceiver srv = new FakeReceiver();
            ReceiverStore device = new ReceiverStore(Base + "?tvr=1&sig=" + Up, srv);
            ReceiverStore viewer = new ReceiverStore(Base + "?tvr=1&sig=" + Rd, srv);
            device.Put("sessions/d1.json.gz", new byte[] { 1, 2, 3 }, null);
            bool a = false, b = false, c = false, d = false;
            try { device.Get("sessions/d1.json.gz"); } catch (StoreException) { a = true; }
            try { device.List(AgentData.Prefix); } catch (StoreException) { b = true; }
            try { viewer.Put("sessions/v1.json.gz", new byte[] { 1 }, null); } catch (StoreException) { c = true; }
            try { device.Put("agent/latest.json", new byte[] { 1 }, null); } catch (StoreException) { d = true; }
            T.Check(a, "receiver: the upload token cannot read");
            T.Check(b, "receiver: the upload token cannot list");
            T.Check(c, "receiver: the viewer token cannot write");
            T.Check(d, "receiver: the upload token cannot write outside sessions and logs");
            srv.Redirect = 302;
            bool r = false;
            try { viewer.Get("sessions/d1.json.gz"); } catch (StoreException e) { r = e.Message.Contains("redirect"); }
            T.Check(r, "receiver: a redirect is an error, not followed with the token");
        }

        static void Hostile()
        {
            string[] listings =
            {
                "not json",
                "{\"name\":\"x\"}",
                "[1,2,3]",
            };
            foreach (string j in listings)
            {
                bool threw = false;
                List<StoreEntry> got = null;
                try { got = ReceiverStore.ParseListing(Encoding.UTF8.GetBytes(j), "sessions"); }
                catch (StoreException) { threw = true; }
                T.Check(threw || (got != null && got.Count == 0), "receiver list: odd answers give nothing (" + j + ")");
            }
            List<StoreEntry> l = ReceiverStore.ParseListing(Encoding.UTF8.GetBytes(
                "[{\"name\":\"..\",\"type\":\"file\"},{\"name\":\"a/b\",\"type\":\"file\"},{\"name\":\"sub\",\"type\":\"directory\"},{\"name\":\"bad\\u0001\",\"type\":\"file\"},"
                + "{\"name\":\"ok.json.gz\",\"type\":\"file\",\"mtime\":\"Sat, 28 Nov 2026 22:00:00 GMT\",\"size\":-5},{\"name\":\"t.json.gz\",\"type\":\"file\",\"mtime\":\"yesterday\",\"size\":10}]"), "sessions");
            T.Eq(2, l.Count, "receiver list: only plain file names are taken");
            foreach (string cut in new string[] { "[{\"name\":\"a.json.gz\",\"type\":\"file\"}", "[{\"name\":\"a.json.gz\",\"type\":\"file\"}] trailing", new string('[', 5000) })
            {
                bool threw = false;
                try { ReceiverStore.ParseListing(Encoding.UTF8.GetBytes(cut), "sessions"); } catch (StoreException) { threw = true; }
                T.Check(threw, "receiver list: a cut-off, trailing or too deep answer is refused, not taken in part");
            }
            T.Check(l[0].Name == "sessions/ok.json.gz" && l[0].Size == 0 && l[0].ModifiedUtc == new DateTime(2026, 11, 28, 22, 0, 0, DateTimeKind.Utc), "receiver list: a size below zero is 0, the time is read");
            // What nginx 1.24 with autoindex_format json wrote for the configuration of ReceiverLinks.Nginx, as it was.
            List<StoreEntry> real = ReceiverStore.ParseListing(Encoding.UTF8.GetBytes("[\n{ \"name\":\"abc.json.gz\", \"type\":\"file\", \"mtime\":\"Sat, 28 Nov 2026 21:35:51 GMT\", \"size\":6 },\n{ \"name\":\"abc.json.gz.meta\", \"type\":\"file\", \"mtime\":\"Sat, 28 Nov 2026 21:35:51 GMT\", \"size\":6 }\n]\n"), "sessions");
            T.Check(real.Count == 2 && real[0].Name == "sessions/abc.json.gz" && real[0].Size == 6 && real[0].ModifiedUtc == new DateTime(2026, 11, 28, 21, 35, 51, DateTimeKind.Utc), "receiver list: the answer of a real nginx");
            StringBuilder big = new StringBuilder("[");
            for (int i = 0; i < ReceiverStore.MaxListed + 5; i++) { if (i > 0) big.Append(','); big.Append("{\"name\":\"f" + i + "\",\"type\":\"file\"}"); }
            big.Append(']');
            T.Eq(ReceiverStore.MaxListed, ReceiverStore.ParseListing(Encoding.UTF8.GetBytes(big.ToString()), "sessions").Count, "receiver list: capped");
            FakeReceiver evil = new FakeReceiver();
            evil.Listing = "[{\"name\":\"@evil.example\",\"type\":\"file\",\"size\":5},{\"name\":\"%2F%2Fevil.example\",\"type\":\"file\"},{\"name\":\"x?sig=1#\",\"type\":\"file\"},{\"name\":\"a.json.gz\",\"type\":\"file\",\"size\":5}]";
            ReceiverStore ev = new ReceiverStore(Base + "?tvr=1&sig=" + Rd, evil);
            foreach (StoreEntry e in ev.List(AgentData.Prefix)) { try { ev.Get(e.Name); } catch (StoreException) { } }
            foreach (string asked in evil.Asked)
            {
                string url = asked.Substring(asked.IndexOf(' ') + 1);
                Uri u = new Uri(url);
                T.Check(u.Host == "tv.contoso.example" && u.AbsolutePath.StartsWith("/tv-contoso/sessions/") && u.Query == "?tvr=1&sig=" + Rd, "receiver: the viewer token goes only to the link's server and folder (" + url + ")");
            }
            FakeReceiver srv = new FakeReceiver();
            srv.Listing = "[{\"name\":\"x.json.gz\",\"type\":\"file\",\"size\":99999999999}]";
            ReceiverStore viewer = new ReceiverStore(Base + "?tvr=1&sig=" + Rd, srv);
            List<StoreEntry> one = viewer.List(AgentData.Prefix);
            T.Check(one.Count == 1 && one[0].Meta.Count == 0 && srv.Count("GET") == 1, "receiver list: a session larger than the bound is not read for its summary");
        }

        static void Meta()
        {
            StringBuilder b = new StringBuilder("computer=PC%201\nbad key=1\n=x\nnoequals\n");
            for (int i = 0; i < 100; i++) b.Append("k" + i + "=v\n");
            Dictionary<string, string> m = ReceiverStore.ParseMeta(Encoding.UTF8.GetBytes(b.ToString()));
            T.Eq("PC 1", m["computer"], "receiver meta: values are unescaped");
            T.Check(!m.ContainsKey("bad key") && m.Count <= 64, "receiver meta: odd keys left out, at most 64");
            T.Eq(0, ReceiverStore.ParseMeta(new byte[Stores.MaxMeta + 1]).Count, "receiver meta: a large file is not read");
            FakeReceiver srv = new FakeReceiver();
            ReceiverStore device = new ReceiverStore(Base + "?tvr=1&sig=" + Up, srv);
            Dictionary<string, string> meta = new Dictionary<string, string>();
            meta["computer"] = "PC\nfake=1";
            meta["evil key\n"] = "x";
            device.Put("sessions/m1.json.gz", new byte[] { 1 }, meta);
            string text = Encoding.UTF8.GetString(srv.Files["/tv-contoso/sessions/m1.json.gz.meta"]);
            T.Eq("computer=PC%0Afake%3D1\n", text, "receiver meta: one line per value, escaped, odd keys left out");
        }

        static void Setup()
        {
            ReceiverLinks l = ReceiverLinks.Make("TV.Contoso.example", "tv-contoso");
            T.Check(l.UploadToken.Length == 43 && l.ViewerToken.Length == 43 && l.UploadToken != l.ViewerToken, "receiver setup: two different tokens of 43 characters");
            T.Eq(null, ReceiverStore.LinkProblem(l.Upload), "receiver setup: the upload link is a receiver link");
            T.Eq(null, ReceiverStore.LinkProblem(l.Viewer), "receiver setup: the viewer link is a receiver link");
            T.Check(l.Upload.StartsWith("https://tv.contoso.example/tv-contoso?tvr=1&sig="), "receiver setup: lower case server");
            CustomerCode c = new CustomerCode();
            c.Upload = l.Upload;
            c.Agent = "https://contosoagents.blob.core.windows.net/trackvice-agent?sp=r&sig=x";
            T.Check(c.Problem() == null || !c.Problem().Contains("upload"), "receiver setup: a customer code takes the upload link");
            foreach (string s in new string[] { "", "tv", "tv.contoso.example:0", "tv.contoso.example:99999", "-tv.contoso.example", "tv_contoso.example", "tv.contoso.example/x", "tv.contoso.example;evil" })
                T.Check(ReceiverLinks.ServerProblem(s) != null, "receiver setup: server refused (" + s + ")");
            T.Eq(null, ReceiverLinks.ServerProblem("tv.contoso.example:8443"), "receiver setup: a port is fine");
            string cfg = l.Nginx("/srv/trackvice");
            T.Check(cfg.Contains("\"~^" + l.UploadToken + "$\" upload;") && cfg.Contains("\"~^" + l.ViewerToken + "$\" read;") && cfg.Contains("\"PUT:upload\" upload;") && cfg.Contains("\"GET:read\" read;"), "receiver nginx: each token for one method");
            foreach (string line in cfg.Split('\n')) if (line.Trim().StartsWith("\"")) T.Check(line.Trim().IndexOf('"', 1) <= 50, "receiver nginx: map keys short enough for the default map_hash_bucket_size");
            T.Check(cfg.Contains("default deny;") && cfg.Contains("location / { return 403; }"), "receiver nginx: everything else refused");
            T.Check(cfg.Contains("dav_methods PUT;") && !cfg.Contains("DELETE") && !cfg.Contains("MKCOL"), "receiver nginx: PUT only, no delete");
            T.Check(cfg.Contains("limit_except GET PUT { deny all; }"), "receiver nginx: only GET and PUT on files");
            T.Check(cfg.Contains("ssl_protocols TLSv1.2 TLSv1.3;") && cfg.Contains("client_max_body_size 64m;") && cfg.Contains("client_max_body_size 32m;") && cfg.Contains("client_max_body_size 1k;"), "receiver nginx: TLS 1.2 or later, 32 MB for sessions, 64 MB for logs, 1 KB elsewhere");
            T.Check(cfg.IndexOf("/sessions/[A-Za-z0-9_]") < cfg.IndexOf("client_max_body_size 32m;") && cfg.IndexOf("client_max_body_size 32m;") < cfg.IndexOf("/logs/[A-Za-z0-9_]"), "receiver nginx: the 32 MB cap is in the sessions location");
            string q = ReceiverLinks.QuotaCommands("/srv/trackvice-data", 20);
            T.Check(q.Contains("fallocate -l 20G /srv/trackvice-data.img") && q.Contains("loop,nosuid,nodev,noexec") && q.Contains("mount /srv/trackvice-data"), "receiver quota: a fixed-size filesystem, nothing in it runs");
            bool qbad = false;
            try { ReceiverLinks.QuotaCommands("/srv/x; rm -rf /", 20); } catch (StoreException) { qbad = true; }
            T.Check(qbad, "receiver quota: no odd characters in the commands");
            T.Check(l.DockerCompose().Contains("driver_opts: { type: none, o: bind, device: /srv/trackvice-data }"), "receiver docker: says how to cap the volume");
            T.Check(LogBundle.MaxBytes < 64L * 1024 * 1024, "receiver nginx: 64 MB is above what an agent sends");
            T.Check(Regex.IsMatch(cfg, @"log_format trackvice_tv_contoso '"), "receiver nginx: its own log format");
            T.Check(!Regex.IsMatch(cfg, @"log_format trackvice_\w+ '[^']*\$(request|args|query_string|request_uri|arg_sig|http_referer)\b"), "receiver nginx: the token is not logged");
            T.Check(cfg.Contains("error_log /var/log/nginx/trackvice-error.log emerg;") && !cfg.Contains(" crit;") && !l.DockerNginx().Contains(" crit;"), "receiver nginx: the error log, which writes the request line (a full disk is an alert), keeps only emergencies");
            T.Check(cfg.Contains("Strict-Transport-Security") && cfg.Contains("ssl_session_tickets off;"), "receiver nginx: HSTS, no session tickets");
            T.Check(cfg.Contains("client_body_timeout 30s;") && cfg.Contains("client_header_timeout 15s;"), "receiver nginx: slow senders are cut off");
            T.Check(cfg.Contains("limit_req zone=trackvice_req_tv_contoso burst=200 nodelay;") && cfg.Contains("limit_conn trackvice_conn_tv_contoso 50;"), "receiver nginx: rate and connection limits");
            T.Check(cfg.Contains("disable_symlinks on;") && cfg.Contains("autoindex off;"), "receiver nginx: no symlinks, no listing outside the two folders");
            T.Check(cfg.Contains("location = /healthz { access_log off; return 204; }"), "receiver nginx: a health check without a token");
            T.Check(!Regex.IsMatch(cfg, @"location[^{]*\{[^}]*add_header"), "receiver nginx: no add_header in a location, which would drop the server ones");
            bool rel = false;
            try { l.Nginx("srv/trackvice"); } catch (StoreException) { rel = true; }
            T.Check(rel, "receiver nginx: the folder on the server must be a full path");
            string dc = l.DockerCompose();
            T.Check(dc.Contains("image: " + ReceiverLinks.DockerImage) && Regex.IsMatch(ReceiverLinks.DockerImage, @":\d+\.\d+\.\d+-alpine$"), "receiver docker: a pinned image");
            T.Check(dc.Contains("read_only: true") && dc.Contains("user: \"101:101\"") && dc.Contains("cap_drop: [ALL]") && dc.Contains("no-new-privileges:true"), "receiver docker: read-only root, no root, no capabilities");
            T.Check(dc.Contains("trackvice-data:/srv/trackvice") && dc.Contains("volumes:\n  trackvice-data:"), "receiver docker: a named volume");
            T.Check(dc.Contains("healthcheck:") && dc.Contains("http://127.0.0.1:8081/healthz"), "receiver docker: a health check on the loopback");
            T.Check(dc.Contains("entrypoint: [\"chown\", \"101:101\", \"/srv/trackvice\"]") && dc.Contains("cap_add: [CHOWN]") && dc.Contains("network_mode: none") && dc.Contains("condition: service_completed_successfully"), "receiver docker: the volume is given to user 101 once, with no network and only CHOWN");
            T.Check(l.DockerNginx().Contains("listen 127.0.0.1:8081;"), "receiver docker: the health port listens on the loopback only");
            T.Check(dc.Contains("\"443:8443\"") && !dc.Contains(l.UploadToken), "receiver docker: port 443 outside, no token in the compose file");
            string dig = "sha256:" + new string('a', 64);
            string pinned = l.DockerCompose(dig);
            T.Eq(2, Regex.Matches(pinned, Regex.Escape("image: " + ReceiverLinks.DockerImage + "@" + dig)).Count, "receiver docker: pinned by tag and digest in both services");
            T.Check(dc.Contains("docker inspect --format '{{index .RepoDigests 0}}'"), "receiver docker: without a digest, says how to pin one");
            foreach (string bd in new string[] { "sha256:" + new string('A', 64), "sha256:" + new string('a', 63), "md5:" + new string('a', 64), "sha256:" + new string('a', 63) + "\n" })
            {
                bool bt = false;
                try { l.DockerCompose(bd); } catch (StoreException) { bt = true; }
                T.Check(bt, "receiver docker: a digest that is not one is refused");
            }
            string dn = l.DockerNginx();
            T.Check(dn.Contains("pid /tmp/nginx.pid;") && dn.Contains("client_body_temp_path /tmp/client_body;") && dn.Contains("listen 8443 ssl;") && dn.Contains("root /srv/trackvice;") && dn.Contains("/etc/nginx/certs/fullchain.pem"), "receiver docker: nginx.conf for a read-only container");
            T.Check(dn.Contains("\"~^" + l.UploadToken + "$\" upload;") && !dn.Contains("\nuser "), "receiver docker: the same rules, no user line");
            T.Check(cfg.Contains("if ($trackvice_tv_contoso != read) { return 403; }"), "receiver nginx: the list is for the viewer token only");
            bool threw = false;
            try { l.Nginx("/srv; include /etc/passwd"); } catch (StoreException) { threw = true; }
            T.Check(threw, "receiver nginx: a root with odd characters is refused");
            T.Check(ReceiverLinks.NewToken() != ReceiverLinks.NewToken(), "receiver setup: tokens are random");
        }

        static ReceiverLinks LinksFor(FakeReceiver srv)
        {
            ReceiverLinks l = new ReceiverLinks();
            l.Server = "tv.contoso.example";
            l.Folder = "tv-contoso";
            l.UploadToken = Up;
            l.ViewerToken = Rd;
            return l;
        }

        // A server where both tokens may do everything: the check must say so.
        sealed class OpenReceiver : IReceiverHttp
        {
            readonly Dictionary<string, byte[]> files = new Dictionary<string, byte[]>();
            public ReceiverReply Send(string method, string url, byte[] body, long maxBytes)
            {
                ReceiverReply r = new ReceiverReply();
                string path = new Uri(url).AbsolutePath;
                if (method == "PUT") { files[path] = body; r.Status = 201; return r; }
                if (path.EndsWith("/")) { r.Status = 200; r.Body = Encoding.UTF8.GetBytes("[]"); return r; }
                byte[] b;
                r.Status = files.TryGetValue(path, out b) ? 200 : 404;
                if (b != null) r.Body = b;
                return r;
            }
        }

        static void Check()
        {
            FakeReceiver srv = new FakeReceiver();
            List<ReceiverCheckLine> ok = ReceiverCheck.Run(LinksFor(srv), srv, Now);
            T.Check(ReceiverCheck.AllOk(ok), "receiver check: a server set up as TrackVice writes it passes");
            T.Eq(6, ok.Count, "receiver check: six lines");
            List<ReceiverCheckLine> open = ReceiverCheck.Run(LinksFor(srv), new OpenReceiver(), Now);
            T.Check(!ReceiverCheck.AllOk(open), "receiver check: a server where the upload token can read fails");
            T.Check(open.Exists(delegate (ReceiverCheckLine x) { return !x.Ok && x.Text.Contains("can READ"); }), "receiver check: and says what is wrong");
            srv.Redirect = 301;
            T.Check(!ReceiverCheck.AllOk(ReceiverCheck.Run(LinksFor(srv), srv, Now)), "receiver check: a server that redirects fails");
        }

        static void Customer()
        {
            T.Eq("tv-contoso-a-s", ReceiverCustomerRun.FolderFor("Contoso A/S"), "receiver customer: folder from the name");
            T.Eq("tv-customer", ReceiverCustomerRun.FolderFor("Æ"), "receiver customer: a name without letters a-z");
            T.Check(ReceiverStore.FolderOk(ReceiverCustomerRun.FolderFor(new string('x', 200))), "receiver customer: a long name gives a valid folder");
            CustomerBook book = CustomerBook.Demo();
            ReceiverCustomerRun r = new ReceiverCustomerRun();
            T.Check(r.Problem(book) != null, "receiver customer: a name is needed");
            r.Customer = "Northwind Traders";
            r.Server = "tv.northwind.example";
            r.Folder = ReceiverCustomerRun.FolderFor(r.Customer);
            T.Eq(null, r.Problem(book), "receiver customer: complete");
            r.MakeLinks(book);
            string first = r.Links.UploadToken;
            r.MakeLinks(book);
            T.Eq(first, r.Links.UploadToken, "receiver customer: pressing again keeps the tokens");
            T.Eq(r.Links.Upload, r.Run.Upload, "receiver customer: the upload link goes into the customer code");
            T.Eq(r.Links.Viewer, r.Run.Viewer, "receiver customer: the viewer link is what the customer keeps");
            T.Check(r.Nginx.Contains(r.Links.UploadToken), "receiver customer: the configuration has the tokens");
            using (System.Security.Cryptography.RSACryptoServiceProvider k = UpdateKeys.Create())
            {
                AzureAccount a = new AzureAccount();
                a.Name = "contosotrackvice";
                a.BlobEndpoint = "https://contosotrackvice.blob.core.windows.net/";
                OwnStorage own = OwnStorage.Make(a, Convert.ToBase64String(new byte[64]), "Contoso Production", Now);
                r.Run.MakeCode(own, UpdateKeys.PublicKey(k));
            }
            T.Eq(r.Links.Upload, r.Run.Code.Upload, "receiver customer: the code uploads to the receiver");
            T.Check(r.Run.Code.Agent.StartsWith("https://contosotrackvice.blob.core.windows.net/"), "receiver customer: TrackVice and its updates still come from Hosted storage");
            T.Check(Stores.Open(r.Run.Code.Upload) is ReceiverStore, "receiver customer: a new agent opens it as a receiver");
            Customer saved = r.Run.SaveTo(book);
            T.Eq(r.Links.Viewer, saved.AgentLocation, "receiver customer: the customer keeps the viewer link");
            r.Server = "bad server";
            T.Check(r.Problem(book) != null, "receiver customer: a bad server is refused");
        }

        static void Destinations()
        {
            List<UpdateCustomer> cs = new List<UpdateCustomer>();
            cs.Add(new UpdateCustomer("Northwind", Base + "?tvr=1&sig=" + Rd, "", ""));
            List<UpdateLocation> places = UpdateLocations.Derive(cs, null, Now);
            foreach (UpdateLocation u in places) T.Check(u.Key.IndexOf("tv.contoso.example", StringComparison.OrdinalIgnoreCase) < 0, "receiver: a viewer link of a receiver is never taken for an update location");

            Destination d = DeviceDestinations.Find(DeviceDestinations.Receiver);
            T.Check(d != null && d.Available && d.Agent, "destinations: the receiver is offered and runs the agent");
            T.Check(d != null && d.SecretOnDevice.Contains("cannot read"), "destinations: says the device token cannot read");
        }
    }
}
