namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Net;
    using System.Security.Cryptography;
    using System.Text;
    using System.Threading;

    // 3.1.6, the security pass: what Overview reads by itself, the clean-up of a share, an upload whose file was
    // removed, the message for the administrator against odd values, and agent settings made to look signed.
    public static class V316RevSecTests
    {
        public static void Run()
        {
            Unasked();
            CleanUp();
            RemovedUpload();
            Consent();
            Quoting();
            Settings();
            Script();
            AgentLog();
        }

        // ---------- agent.log, which standard users on the device can read ----------

        static void AgentLog()
        {
            string line = Agent.LogText("agent/settings.json could not be read: https://contoso.blob.core.windows.net/agent/settings.json?sv=2024-01-01&sp=r&sig=AbCdEf0123456789AbCdEf0123456789AbCdEf012345%3D refused");
            T.Check(!line.Contains("AbCdEf0123456789") && line.Contains("contoso.blob.core.windows.net"), "agent.log: the signature of a link in an error text is hidden: " + line);
            T.Check(!Agent.LogText("Could not join as CONTOSO\\svc-join:Sommer2026").Contains("Sommer2026"), "agent.log: a password in an error text is hidden");
            T.Eq("first second third", Agent.LogText("first\r\nsecond\nthird"), "agent.log: a text with line breaks is one line, so it cannot look like a line of its own");
            T.Eq("The scheduled task now starts the agent again within 15 minutes when it is not running.", Agent.LogText("The scheduled task now starts the agent again within 15 minutes when it is not running."), "agent.log: a plain line stays as it is");
            T.Eq("Storage warning: sessions/0123456789abcdef0123456789abcdef.json.gz was changed by another writer at 09:12.", Agent.LogText("Storage warning: sessions/0123456789abcdef0123456789abcdef.json.gz was changed by another writer at 09:12."), "agent.log: the name of an upload stays readable");
            T.Eq("", Agent.LogText(null), "agent.log: nothing is an empty line");
            string src = File.ReadAllText(Path.Combine("src", "Agent.cs"));
            T.Check(src.Contains("+ \" \" + LogText(text) + Environment.NewLine);"), "agent.log: every line goes through it");
            // The folder: SYSTEM and administrators change it, users read. The task: users read, and cannot change it.
            T.Eq("D:PAI(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)(A;OICI;0x1200a9;;;BU)", AgentFiles.FolderSddl, "agent folder: only SYSTEM and administrators can write");
            T.Eq("D:P(A;;FA;;;SY)(A;;FA;;;BA)(A;;FR;;;AU)", AgentFiles.TaskSddl, "task: only SYSTEM and administrators can change it");
            string xml = Agent.TaskXml("C:\\Program Files\\TrackVice Agent\\TrackVice.exe", true, true);
            T.Check(xml.Contains("<UserId>S-1-5-18</UserId>") && xml.Contains("<Command>C:\\Program Files\\TrackVice Agent\\TrackVice.exe</Command><Arguments>/agent</Arguments>") && xml.Contains("<Repetition><Interval>PT15M</Interval>"), "task: SYSTEM runs the one exe with /agent, every 15 minutes");
            T.Check(Agent.TaskXml("C:\\a&b\\<x>\\TrackVice.exe", true, true).Contains("<Command>C:\\a&amp;b\\&lt;x&gt;\\TrackVice.exe</Command>"), "task: a path cannot add to the definition");
            // The running agent changes only a task that is its own.
            string theirs = xml.Replace("TrackVice Agent\\TrackVice.exe", "Temp\\TrackVice.exe").Replace("<Repetition><Interval>PT15M</Interval><StopAtDurationEnd>false</StopAtDurationEnd></Repetition>", "");
            int registered = 0;
            AgentTaskRepeat.Ensure(delegate { return theirs; }, "C:\\Program Files\\TrackVice Agent\\TrackVice.exe", delegate { registered++; return 0; }, delegate (string t) { });
            T.Eq(0, registered, "task: a task that runs another file is not registered again by the agent");
            string twoActions = Agent.TaskXml("C:\\Program Files\\TrackVice Agent\\TrackVice.exe", true, false).Replace("</Exec></Actions>", "</Exec><Exec><Command>calc.exe</Command></Exec></Actions>");
            AgentTaskRepeat.Ensure(delegate { return twoActions; }, "C:\\Program Files\\TrackVice Agent\\TrackVice.exe", delegate { registered++; return 0; }, delegate (string t) { });
            T.Eq(0, registered, "task: nor a task with a second action");
            string mine = Agent.TaskXml("C:\\Program Files\\TrackVice Agent\\TrackVice.exe", true, false);
            AgentTaskRepeat.Ensure(delegate { return mine; }, "C:\\Program Files\\TrackVice Agent\\TrackVice.exe", delegate { registered++; return 0; }, delegate (string t) { });
            T.Eq(1, registered, "task: its own task from before 3.1.6 gets the repetition");
        }

        // ---------- Overview reads no share and no SMS Provider of a customer that was not opened ----------

        sealed class Cat : IRemoteCatalog
        {
            public string Title { get { return "cat"; } }
            public string Source { get { return "cat"; } }
            public int RefreshSeconds { get { return 60; } }
            public List<RemoteDeployment> List(DateTime sinceUtc) { return new List<RemoteDeployment>(); }
            public IRemoteFeed Open(RemoteDeployment d) { return null; }
        }

        static void Unasked()
        {
            OverviewUnasked.Forget();
            try
            {
                T.Check(OverviewUnasked.ByLink("https://contoso.blob.core.windows.net/sessions?sv=1&sig=x") && OverviewUnasked.ByLink("  HTTPS://contoso.example/x"), "unasked: an https link is read by link");
                T.Check(!OverviewUnasked.ByLink(@"\\fs01.northwind.example\TrackVice$") && !OverviewUnasked.ByLink(@"D:\TrackVice") && !OverviewUnasked.ByLink("file://fs01/share") && !OverviewUnasked.ByLink("http://fs01/x") && !OverviewUnasked.ByLink("") && !OverviewUnasked.ByLink(null), "unasked: a share, a folder and anything that is not https is not");
                T.Check(OverviewUnasked.MayReadUploads("Contoso", "https://contoso.blob.core.windows.net/s?sig=x"), "unasked: storage behind a link is read for every customer");
                T.Check(!OverviewUnasked.MayReadUploads("Northwind", @"\\fs01.northwind.example\TrackVice$") && !OverviewUnasked.MayReadSccm("Northwind"), "unasked: the share and the SMS Provider of a customer that was not opened are not read");
                T.Check(OverviewUnasked.MayReadUploads("", @"\\fs01\TrackVice$") && OverviewUnasked.MayReadSccm(null), "unasked: a PC without customers reads its one place");

                int opens = 0;
                string share = @"\\fs01.northwind.example\TrackVice$";
                CatalogSource src = new CatalogSource("Northwind", OverviewKinds.Agents, delegate { OverviewUnasked.CheckUploads("Northwind", share); opens++; return new Cat(); });
                CatalogSource sccm = new CatalogSource("Northwind", OverviewKinds.Sccm, delegate { OverviewUnasked.CheckSccm("Northwind"); opens++; return new Cat(); });
                CatalogSource link = new CatalogSource("Contoso", OverviewKinds.Agents, delegate { OverviewUnasked.CheckUploads("Contoso", "https://contoso.blob.core.windows.net/s?sig=x"); opens++; return new Cat(); });
                OverviewLoader l = new OverviewLoader(new IOverviewSource[] { src, sccm, link });
                l.ListTimeout = TimeSpan.Zero;
                DateTime now = new DateTime(2026, 12, 30, 9, 0, 0, DateTimeKind.Utc);
                OverviewSnapshot snap = l.Read(now, true);
                T.Eq(1, opens, "unasked: at start only the customer behind a link is opened");
                List<SourceProblem> failed = OverviewModel.Sources(snap.Failed);
                T.Eq(2, failed.Count, "unasked: the share and the SMS Provider are named as not read");
                bool saidShare = false, saidSccm = false;
                foreach (SourceProblem p in failed)
                {
                    if (p.Kind == OverviewKinds.Agents && p.Customer == "Northwind" && p.Reason == OverviewUnasked.ShareText) saidShare = true;
                    if (p.Kind == OverviewKinds.Sccm && p.Customer == "Northwind" && p.Reason == OverviewUnasked.SccmText) saidSccm = true;
                }
                T.Check(saidShare && saidSccm, "unasked: with the reason and what to do, in plain words");
                T.Check(OverviewUnasked.ShareText.Contains("Windows sign-in") && OverviewUnasked.ShareText.Contains("Choose Read now, or take this customer into use.") && !OverviewUnasked.ShareText.Contains("\\\\"), "unasked: the sentence says why and how, and names no server");
                OverviewFilter all = new OverviewFilter();
                OverviewData data = OverviewModel.Build(snap, all, now, now.Date, null);
                AttentionTile tile = null;
                foreach (AttentionTile x in data.Attention) if (x.Key == "notread:Northwind") tile = x;
                T.Check(tile != null && tile.Title == "Not read: Northwind" && tile.ActionText == "Read now" && tile.Text.StartsWith("Its ", StringComparison.Ordinal) && tile.Text.EndsWith("Its devices are not counted."), "unasked: Needs attention has a tile for it with Read now" + (tile == null ? "" : ": " + tile.Text));
                T.Check(OverviewModel.ProblemLine(snap.Failed).StartsWith("2 could not be read: Northwind (", StringComparison.Ordinal), "unasked: the status line names it: " + OverviewModel.ProblemLine(snap.Failed));

                // The customer is taken into use: from then on it is read, also after another one is in use.
                OverviewUnasked.Opened("northwind");
                snap = l.Read(now.AddMinutes(20), true);
                T.Eq(3, opens, "unasked: once the customer was opened, its share and SMS Provider are read");
                T.Eq(0, snap.Failed.Count, "unasked: and nothing is named as not read");
                OverviewUnasked.Opened("Contoso");
                T.Check(OverviewUnasked.MayReadUploads("Northwind", share), "unasked: a customer that was in use since the start stays read");
                OverviewUnasked.Opened(null);
                OverviewUnasked.Opened("");

                string ui = File.ReadAllText(Path.Combine("src", "Ui.OverviewHost.cs"));
                T.Check(ui.Contains("delegate { OverviewUnasked.CheckUploads(name, loc); return new AgentCatalog(Stores.Open(loc)); }") && ui.Contains("delegate { OverviewUnasked.CheckSccm(name); return ConnectSccm(srv, site); }"), "unasked: the window asks before it opens a place or connects to a site");
                // The two other places in that file open one device the person picked from the recent list or the history.
                int sources = ui.IndexOf("List<IOverviewSource> OverviewSources(out string sig)", StringComparison.Ordinal), after = ui.IndexOf("static IRemoteCatalog ConnectSccm(", StringComparison.Ordinal);
                string making = ui.Substring(sources, after - sources);
                T.Check(System.Text.RegularExpressions.Regex.Matches(making, @"Stores\.Open\(").Count == 1 && System.Text.RegularExpressions.Regex.Matches(making, @"ConnectSccm\(").Count == 1, "unasked: every source Overview makes asks first");
                T.Check(ui.Contains("OverviewUnasked.Opened(CustomerUi.CurrentName)") && ui.Contains("OverviewUnasked.Opened(o.Customer);"), "unasked: the customer in use, and a customer whose device is opened by a click, count as opened");
                T.Check(System.Text.RegularExpressions.Regex.IsMatch(ui, @"OverviewUnasked\.Opened\(c\.Name\);\s+RefreshOverview\(true\);"), "unasked: a click on the tile reads the customer");
                T.Check(ui.Contains("OverviewUnasked.MayReadUploads(name, loc) ? \"\" : \"|closed\"") && ui.Contains("OverviewUnasked.MayReadSccm(name) ? \"\" : \"|closed\""), "unasked: the sources are made again when a customer is opened, so it is read at once");
            }
            finally { OverviewUnasked.Forget(); }
        }

        // ---------- the clean-up of a share deletes only uploads TrackVice wrote ----------

        static void CleanUp()
        {
            string dir = Path.Combine(Path.GetTempPath(), "tv-revsec-" + Guid.NewGuid().ToString("N"));
            DateTime now = new DateTime(2026, 12, 30, 9, 0, 0, DateTimeKind.Utc);
            try
            {
                FolderStore f = new FolderStore(dir);
                string id = 7.ToString("x32");
                f.Put("sessions/" + id + ".json.gz", new byte[100], new Dictionary<string, string>());
                f.Put("logs/" + id + ".zip", new byte[100], new Dictionary<string, string>());
                f.Put("logs/" + id + "-mdm.zip", new byte[100], new Dictionary<string, string>());
                // Files of somebody else in a folder that happens to be named logs: an archive, a temporary file, a note.
                string logs = Path.Combine(dir, "logs"), sessions = Path.Combine(dir, "sessions");
                string archive = Path.Combine(logs, "iis-2025.zip"), tmp = Path.Combine(logs, "report.tmp"), gz = Path.Combine(sessions, "export.json.gz"), lone = Path.Combine(logs, "video.meta");
                foreach (string p in new string[] { archive, tmp, gz, lone }) File.WriteAllText(p, "not TrackVice's");
                // Deeper folders are never entered, and a name cannot lead out of the two folders.
                Directory.CreateDirectory(Path.Combine(logs, "deeper"));
                string deep = Path.Combine(logs, "deeper", id + ".zip");
                File.WriteAllText(deep, "x");
                File.WriteAllText(deep + ".meta", "x");
                string outside = Path.Combine(dir, id + ".zip");
                File.WriteAllText(outside, "x");
                File.WriteAllText(outside + ".meta", "x");
                foreach (string p in Directory.GetFiles(dir, "*", SearchOption.AllDirectories)) File.SetLastWriteTimeUtc(p, now.AddDays(-400));

                ShareCleanResult r = ShareCleanUp.Run(dir, 30, now);
                T.Eq(3, r.Deleted, "clean-up: the three old uploads with their .meta file are deleted");
                T.Check(File.Exists(archive) && File.Exists(tmp) && File.Exists(gz), "clean-up: a .zip, a .tmp and a .json.gz without a .meta file are somebody else's and stay");
                T.Check(File.Exists(lone), "clean-up: a .meta file that belongs to no upload stays");
                T.Check(File.Exists(deep) && File.Exists(deep + ".meta") && File.Exists(outside) && File.Exists(outside + ".meta"), "clean-up: nothing in a deeper folder or beside the two folders is touched");
                T.Check(!File.Exists(Path.Combine(logs, id + ".zip")) && !File.Exists(Path.Combine(logs, id + ".zip.meta")) && !File.Exists(Path.Combine(logs, id + "-mdm.zip")) && !File.Exists(Path.Combine(sessions, id + ".json.gz.meta")), "clean-up: the uploads and their .meta files are gone");
                T.Eq(0, ShareCleanUp.Run(dir + Path.DirectorySeparatorChar + ".." + Path.DirectorySeparatorChar + "missing", 30, now).Deleted, "clean-up: a place that is not there deletes nothing");
            }
            finally { try { Directory.Delete(dir, true); } catch (Exception) { } }
        }

        // ---------- an upload whose file was removed in the storage ----------

        // A container that answers a conditional PUT for a blob that is not there with 404, as a store may.
        sealed class Container : IDisposable
        {
            public readonly Dictionary<string, string> Tags = new Dictionary<string, string>();
            public readonly List<string> Seen = new List<string>();
            readonly HttpListener listener;
            public readonly string Link;
            public bool Gone;
            int n = 1;

            public Container()
            {
                Random r = new Random();
                for (int k = 0; k < 40 && listener == null; k++)
                {
                    int port = r.Next(20000, 60000);
                    HttpListener x = new HttpListener();
                    x.Prefixes.Add("http://127.0.0.1:" + port + "/");
                    try { x.Start(); listener = x; Link = "http://127.0.0.1:" + port + "/c?sv=2024-01-01&sp=cw&sig=abc"; }
                    catch (Exception) { try { x.Close(); } catch (Exception) { } }
                }
                Thread t = new Thread(Serve);
                t.IsBackground = true;
                t.Start();
            }

            void Serve()
            {
                while (true)
                {
                    HttpListenerContext c;
                    try { c = listener.GetContext(); }
                    catch (Exception) { return; }
                    try
                    {
                        string name = c.Request.Url.AbsolutePath, cond = c.Request.Headers["If-Match"];
                        using (MemoryStream ms = new MemoryStream()) c.Request.InputStream.CopyTo(ms);
                        lock (Tags)
                        {
                            Seen.Add(cond ?? "");
                            string have;
                            Tags.TryGetValue(name, out have);
                            if (Gone) { c.Response.StatusCode = 404; c.Response.Headers["x-ms-error-code"] = "ContainerNotFound"; }
                            else if (cond != null && have == null) c.Response.StatusCode = 404;
                            else if (cond != null && cond != have) c.Response.StatusCode = 412;
                            else
                            {
                                string tag = "\"0x8DE" + (n++).ToString("X8") + "\"";
                                Tags[name] = tag;
                                c.Response.Headers["ETag"] = tag;
                                c.Response.StatusCode = 201;
                            }
                        }
                        c.Response.Close();
                    }
                    catch (Exception) { }
                }
            }

            public void Remove()
            {
                lock (Tags) Tags.Clear();
            }

            public void Dispose()
            {
                try { listener.Stop(); listener.Close(); } catch (Exception) { }
            }
        }

        static void RemovedUpload()
        {
            using (Container c = new Container())
            {
                AzureStore store = new AzureStore(c.Link);
                byte[] data = Encoding.UTF8.GetBytes("session");
                store.Put("sessions/a.json.gz", data, null);
                store.Put("sessions/a.json.gz", data, null);
                T.Eq(0, store.OtherWriter, "removed: nothing is noticed while only this agent writes");
                // A lifecycle rule or a clean-up removed the file: the storage answers 404 to "only if it is still that one".
                c.Remove();
                Exception err = null;
                try { store.Put("sessions/a.json.gz", data, null); }
                catch (Exception ex) { err = ex; }
                T.Check(err == null, "removed: the upload of a file that was removed is written again, not given up as a missing container" + (err == null ? "" : ": " + err.Message));
                T.Eq(1, store.OtherWriter, "removed: and it is noticed once");
                T.Eq("sessions/a.json.gz", store.OtherWriterName, "removed: with the name of the file");
                lock (c.Tags) T.Check(c.Seen.Count == 4 && c.Seen[2].Length > 0 && c.Seen[3].Length == 0, "removed: the second try asks for nothing");
                store.Put("sessions/a.json.gz", data, null);
                T.Eq(1, store.OtherWriter, "removed: the next upload is checked again and finds nothing");

                // The container itself is gone: that is said as before, and no storage warning is made up.
                c.Gone = true;
                UploadException gone = null;
                try { store.Put("sessions/a.json.gz", data, null); }
                catch (UploadException ex) { gone = ex; }
                T.Check(gone != null && gone.Message.Contains("container was not found"), "removed: a container that is gone is still said as that");
                T.Eq(1, store.OtherWriter, "removed: and is not counted as another writer");
            }
        }

        // ---------- the message for the administrator ----------

        static void Consent()
        {
            const string own = "0a1b2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c4d";
            string[] clients =
            {
                own + "&redirect_uri=https://evil.example", own + "%26scope%3Dx", own + "\r\nPlease also run this", "{" + own + "}\n", own + "#",
                "\uFF10a1b2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c4d", "14d82eec-204b-4c2f-b7e8-296a70dab67\u0435", "<script>", "'; Remove-Item x #", own + " " + own
            };
            foreach (string c in clients)
            {
                string link = AdminConsent.Link("contoso.onmicrosoft.com", c, GraphClient.Scope);
                Uri u = new Uri(link);
                T.Check(u.Host == "login.microsoftonline.com" && u.Scheme == "https" && u.AbsolutePath == "/contoso.onmicrosoft.com/v2.0/adminconsent", "consent: the link goes to Microsoft's consent page whatever the client ID is");
                string[] parts = u.Query.TrimStart('?').Split('&');
                T.Check(parts.Length == 4 && parts[0].StartsWith("client_id=") && parts[1] == "redirect_uri=http%3A%2F%2Flocalhost" && parts[2].StartsWith("scope=") && parts[3] == "state=trackvice", "consent: the link has its four parameters and no more");
                string id = parts[0].Substring("client_id=".Length);
                Guid g;
                T.Check(Guid.TryParseExact(id, "D", out g) && (id == own || id == GraphClient.DefaultClientId), "consent: the client ID in the link is a GUID: the one given, or the built-in app");
                string m = AdminConsent.Message("contoso.onmicrosoft.com", c, GraphClient.Scope);
                T.Check(!m.Contains("evil.example") && !m.Contains("Please also run") && !m.Contains("<script>") && !m.Contains("Remove-Item"), "consent: nothing of an odd client ID is in the message");
                // Only a client ID that is exactly one of the two built-in ones is called Microsoft's.
                if (id == own) T.Check(!m.Contains("Microsoft's app \"") && m.Contains("This is not one of Microsoft's apps") && !m.Contains("Connect-MgGraph"), "consent: an own app is never called Microsoft's, and has no Connect-MgGraph line");
            }
            string[] tenants =
            {
                "contoso.com/../common", "contoso.com?x=1", "contoso.com#x", "contoso.com\r\nBcc: x", "c\u043Entoso.com", "contoso\uFF0Ecom", "contoso.com/", "@evil.example", "contoso.com:443",
                "contoso.com%2f", "..", "127.0.0.1", "localhost", " ", "contoso.com evil.example", "{72f988bf-86f1-41af-91ab-2d7cd011db47}", "contoso.com;x", "-contoso.com", "contoso-.com"
            };
            foreach (string t in tenants)
            {
                T.Check(!AdminConsent.TenantOk(t), "consent: not a tenant: " + t.Trim());
                Uri u = new Uri(AdminConsent.Link(t, own, GraphClient.Scope));
                T.Check(u.Host == "login.microsoftonline.com" && u.AbsolutePath == "/organizations/v2.0/adminconsent" && u.Query.Split('&').Length == 4, "consent: an odd tenant never enters the link");
                string m = AdminConsent.Message(t, GraphClient.DefaultClientId, GraphClient.Scope);
                T.Check(m.Contains("Connect-MgGraph -TenantId <your tenant> -Scopes") && !m.Contains("Bcc:") && !m.Contains("evil.example"), "consent: nor the PowerShell line");
            }
            T.Check(AdminConsent.TenantOk(" contoso.onmicrosoft.com\n") && AdminConsent.Link(" contoso.onmicrosoft.com\n", own, "").Contains("/contoso.onmicrosoft.com/v2.0/"), "consent: white space around a tenant is left out");
            T.Check(AdminConsent.TenantOk("72f988bf-86f1-41af-91ab-2d7cd011db47") && AdminConsent.TenantOk("xn--contoso-9db.example"), "consent: a tenant ID and a domain are tenants");

            // The Connect-MgGraph line approves Microsoft Graph Command Line Tools: it is in the message for that app only.
            T.Check(AdminConsent.Message("contoso.com", GraphClient.DefaultClientId, GraphClient.Scope).Contains("  Connect-MgGraph -TenantId contoso.com -Scopes \""), "consent: the PowerShell line is there for Microsoft Graph Command Line Tools");
            T.Check(!AdminConsent.Message("contoso.com", Arm.ClientId, GraphClient.Scope).Contains("Connect-MgGraph"), "consent: and not for Microsoft Azure PowerShell, which it would not approve");
            T.Check(!AdminConsent.Message("contoso.com", Arm.ClientId, "https://management.azure.com/user_impersonation").Contains("Connect-MgGraph") && !AdminConsent.Message("contoso.com", own, GraphClient.Scope).Contains("Connect-MgGraph"), "consent: nor for Azure or an own app");
            // The warning is found from the message that is copied, whatever came before the link.
            T.Check(AdminConsent.OwnAppWarning(AdminConsent.ClientOf(AdminConsent.Message("contoso.com", own, GraphClient.Scope))) != null, "consent: the message for an own app warns before it is copied");
            T.Check(AdminConsent.OwnAppWarning(AdminConsent.ClientOf(AdminConsent.Message("contoso.com", clients[5], GraphClient.Scope))) == null && AdminConsent.Message("contoso.com", clients[5], GraphClient.Scope).Contains(GraphClient.DefaultClientId), "consent: a look-alike of a client ID becomes the built-in app, whose message says what it is");
        }

        // ---------- a value on a PowerShell line ----------

        static void Quoting()
        {
            T.Eq("anna@contoso.com", SetupPreflight.PsArg("anna@contoso.com"), "quoting: a plain account stays as it is");
            T.Eq("'-Confirm'", SetupPreflight.PsArg("-Confirm"), "quoting: a value that starts with - is quoted, so it is no parameter");
            T.Eq("'o''neil@contoso.com'", SetupPreflight.PsArg("o'neil@contoso.com"), "quoting: a single quote is doubled");
            T.Eq("'a\u2019\u2019; calc #'", SetupPreflight.PsArg("a\u2019; calc #"), "quoting: a typographic quote is doubled too");
            T.Eq("'a$(calc)`b'", SetupPreflight.PsArg("a$(calc)`b"), "quoting: $( ) and a backtick are plain text inside single quotes");
            T.Eq("'a; calc'", SetupPreflight.PsArg("a\r\n; calc"), "quoting: a line break is left out");
            T.Eq("''", SetupPreflight.PsArg(""), "quoting: nothing is an empty value");
        }

        // ---------- agent settings that are made to look signed ----------

        static void Settings()
        {
            DateTime t0 = new DateTime(2026, 12, 29, 9, 0, 0, DateTimeKind.Utc);
            using (RSACryptoServiceProvider key = UpdateKeys.Create())
            using (RSACryptoServiceProvider other = UpdateKeys.Create())
            {
                string pub = UpdateKeys.PublicKey(key);
                AgentSettings off = AgentSettings.Make(true, false, t0);
                off.Sign(key);
                AgentSettings on = AgentSettings.Make(true, true, t0);
                on.Sign(key);
                AgentSettings back;
                // The signature of a file with the download on, put on a file whose first value holds the second line.
                string json = Encoding.UTF8.GetString(on.ToJson());
                string trick = "{\"mdmpack\":\"on\\npolicyvice=download\",\"published\":\"2026-12-29T09:00:00Z\",\"signature\":\"" + on.Signature + "\"}";
                T.Check(json.Contains("\"policyvice\":\"download\"") && AgentSettings.Refuse(Encoding.UTF8.GetBytes(trick), pub, DateTime.MinValue, out back) != null && back == null, "settings: a value that holds a line break is not followed, also with a signature that fits its bytes");
                // The signature of a file with the download off never fits one that turns it on.
                string forged = Encoding.UTF8.GetString(off.ToJson()).Replace("\"signature\"", "\"policyvice\":\"download\",\"signature\"");
                T.Check(AgentSettings.Refuse(Encoding.UTF8.GetBytes(forged), pub, DateTime.MinValue, out back) != null && back == null, "settings: the download added to a file signed without it is not followed");
                foreach (string word in new string[] { "Download", "download ", "on", "true", "1", "download\n" })
                {
                    string odd = "{\"mdmpack\":\"on\",\"published\":\"2026-12-29T09:00:00Z\",\"signature\":\"" + on.Signature + "\",\"policyvice\":\"" + word.Replace("\n", "\\n") + "\"}";
                    T.Check(AgentSettings.Refuse(Encoding.UTF8.GetBytes(odd), pub, DateTime.MinValue, out back) != null && back == null, "settings: only the exact word turns the download on: " + word.Trim());
                }
                // Signed with a key of the holder's own: the device checks with the key it was installed with.
                AgentSettings theirs = AgentSettings.Make(true, true, t0.AddDays(1));
                theirs.Sign(other);
                T.Check(AgentSettings.Refuse(theirs.ToJson(), pub, DateTime.MinValue, out back) != null && back == null, "settings: a file signed with another key is not followed");
                // A file with the download off, twice in the JSON: whichever value the reader takes, the bytes that were signed decide.
                string twice = "{\"mdmpack\":\"on\",\"policyvice\":\"download\",\"published\":\"2026-12-29T09:00:00Z\",\"signature\":\"" + off.Signature + "\",\"policyvice\":\"\"}";
                string why = AgentSettings.Refuse(Encoding.UTF8.GetBytes(twice), pub, DateTime.MinValue, out back);
                T.Check(why != null || (back != null && !back.PolicyViceDownload), "settings: a value given twice never turns the download on with a signature made for off");
            }
            // The switch on the device: only the value 1 that /policyvice-download wrote. A device that came from 3.1.5 has none.
            AgentOptions o = new AgentOptions();
            o.ReadSaved(delegate (string name) { return name == MdmPack.RegValue ? "1" : null; });
            T.Check(o.MdmPack && !o.PolicyViceDownload, "switch: an agent that updated itself from 3.1.5 has the pack on and the download off");
            foreach (string v in new string[] { "0", "", "true", "on", " 1", "01" })
            {
                AgentOptions x = new AgentOptions();
                x.ReadSaved(delegate (string name) { return name == AgentOptions.PolicyViceDownloadValue ? v : null; });
                T.Check(!x.PolicyViceDownload, "switch: only the value 1 turns the download on, not '" + v + "'");
            }
            AgentOptions noPack = new AgentOptions();
            noPack.Flag("/no-mdm-pack");
            noPack.Flag("/policyvice-download");
            T.Check(noPack.Saved()[AgentOptions.PolicyViceDownloadValue] == null, "switch: without the MDM pack the download is not saved as on");
            // The customer code has no word for the download: a holder of the code cannot turn it on with a code of their own.
            string code = File.ReadAllText(Path.Combine("src", "CustomerCode.cs"));
            T.Check(code.IndexOf("PolicyVice", StringComparison.OrdinalIgnoreCase) < 0, "switch: the customer code knows nothing of the download");
            // The agent in a task sequence and the agent that runs once have no MDM pack, so no download.
            string agent = File.ReadAllText(Path.Combine("src", "Agent.cs")), ts = File.ReadAllText(Path.Combine("src", "AgentTs.cs"));
            T.Check(agent.Contains("AgentMdmPack pack = installed && !o.Once ? AgentMdmPack.For(") && ts.IndexOf("AgentMdmPack", StringComparison.Ordinal) < 0 && ts.IndexOf("AgentPolicyVice", StringComparison.Ordinal) < 0 && ts.IndexOf("ToolGet", StringComparison.Ordinal) < 0, "switch: only the installed agent has the MDM pack; the task sequence agent has no way to GitHub");
            int made = System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(Path.Combine("src", "MdmPack.cs")) + agent + ts, @"new AgentPolicyVice\(").Count;
            T.Eq(1, made, "switch: PolicyVice for the agent is made in one place, behind the one check");
        }

        // ---------- the install script ----------

        static void Script()
        {
            string main = File.ReadAllText(Path.Combine("agent", "Install-TrackViceAgent.ps1"));
            int verify = main.IndexOf("$rsa.VerifyData(", StringComparison.Ordinal), min = main.IndexOf("(Get-VersionNumber $version) -lt (Get-VersionNumber $MinVersion)", StringComparison.Ordinal);
            int head = main.IndexOf("-Method Head -UseBasicParsing -TimeoutSec 30", StringComparison.Ordinal);
            T.Check(verify > 0 && min > verify && head > min, "script: the version is compared after the signature was checked, and the size is asked for after that, with a time limit");
            T.Check(main.Contains("this script installs no agent older than $MinVersion. It is refused. Run Update the agents in TrackVice (Customers > More), so the storage has the current version."), "script: a storage that still holds an older agent is said with what to do");
            T.Check(AgentScriptTemplate.Text.Contains("-Method Head -UseBasicParsing -TimeoutSec 30"), "script: the script TrackVice makes has the same time limit");
            // The MSI closes the windows only, with a filter that reads the same in every language of Windows.
            string wxs = File.ReadAllText("TrackVice.wxs");
            T.Check(wxs.Contains("ExeCommand=\"&quot;[System64Folder]taskkill.exe&quot; /F /FI &quot;SESSION ne 0&quot; /IM TrackVice.exe\" Execute=\"deferred\" Impersonate=\"no\" Return=\"ignore\""), "msi: taskkill is started by its full path, with fixed arguments, and leaves session 0 alone");
        }
    }
}
