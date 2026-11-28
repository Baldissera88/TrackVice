namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text;
    using System.Xml;

    public static partial class FuzzTests
    {
        const string ListSeed = "\uFEFF<?xml version=\"1.0\" encoding=\"utf-8\"?><EnumerationResults ServiceEndpoint=\"https://contoso.blob.core.windows.net/\" ContainerName=\"tv\"><Prefix>sessions/</Prefix><Blobs>"
            + "<Blob><Name>sessions/PC1-20261128080000.json.gz</Name><Properties><Last-Modified>Sat, 28 Nov 2026 11:58:00 GMT</Last-Modified><Content-Length>4312</Content-Length></Properties>"
            + "<Metadata><computer>PC1</computer><kind>Autopilot</kind><profile>Contoso%20standard</profile><items>12</items><done>7</done><failed>1</failed><active>2</active><current>Installing%20Company%20Portal</current>"
            + "<started>2026-11-28T08:00:00Z</started><updated>2026-11-28T11:58:00Z</updated><idle>0</idle><version>2.1.1</version><user>anna@contoso.com</user><username>Anna Hansen</username><names>OLD1</names><off>2026-11-28T10:00:00Z</off></Metadata></Blob>"
            + "<Blob><Name>sessions/PC2.json.gz</Name><Properties><Last-Modified>Sat, 28 Nov 2026 09:00:00 GMT</Last-Modified><Content-Length>100</Content-Length></Properties><Metadata><items>3</items><done>3</done><ended>2026-11-28T09:00:00Z</ended></Metadata></Blob>"
            + "</Blobs><NextMarker>abc</NextMarker></EnumerationResults>";

        static string Shown(string what, RemoteDeployment d)
        {
            return Text(what + " device", d.Device, Session.MaxName, false) ?? Text(what + " user", d.User, Session.MaxName, false) ?? Text(what + " profile", d.Profile, Session.MaxName, false)
                ?? Text(what + " state", d.StateText, Session.MaxName, false) ?? Text(what + " detail", d.Detail, Session.MaxName, false) ?? Text(what + " serial", d.Serial, Session.MaxName, false)
                ?? Text(what + " enroll user", d.EnrollUser, Session.MaxName, false) ?? Text(what + " version", d.Version, 64, false);
        }

        static void Stores()
        {
            // The list of a container, as Azure Storage answers it: whoever can upload chooses the names and the metadata.
            Fuzz.Run("blob list", 2500, new Type[] { typeof(XmlException) }, delegate (FuzzRng r, int i)
            {
                string xml = Fuzz.Mutate(r, ListSeed);
                string marker;
                List<StoreEntry> l = AzureStore.ParseList(xml, out marker);
                foreach (StoreEntry e in l)
                {
                    if (r.Chance(30)) e.Meta[r.Pick(new string[] { "computer", "kind", "profile", "current", "names", "user", "username", "version", "items", "done", "failed", "active", "started", "updated", "ended", "idle", "off", "tenant", "agent" })] = Fuzz.NastyText(r);
                    RemoteDeployment d = AgentData.ToDeployment(e, Now);
                    string why = Shown("list", d);
                    if (why != null) return why;
                    d.Duration(Now);
                    WallTile t = WallModel.Tile(e, Now);
                    why = Text("tile device", t.Device, Session.MaxName, false) ?? Text("tile current", t.Current, Session.MaxName, false) ?? Text("tile user", t.User, Session.MaxName, false)
                        ?? Text("tile deployment", t.Deployment, 2 * Session.MaxName + 8, false);
                    if (why != null) return why;
                    if (t.Items < 0 || t.Done < 0 || t.FailedCount < 0 || t.Percent < 0 || t.Percent > 100) return "a tile with " + t.Done + " of " + t.Items + ", " + t.Percent + " %";
                    WallModel.Visible(t, Now, WallModel.TodayStartUtc(Now), TimeSpan.FromMinutes(30));
                    DataExport.SessionId(e.Name, new Session());
                    TrackVice.Stores.SafeName(e.Name);
                    DiagnosticsRequest.SessionIdOf(e.Name);
                    LogBundle.NameFor(e.Name);
                }
                List<WallTile> tiles = new List<WallTile>();
                foreach (StoreEntry e in l) tiles.Add(WallModel.Tile(e, Now));
                WallModel.Sort(tiles, Now);
                WallModel.Summarize(tiles, Now, WallModel.TodayStartUtc(Now));
                return null;
            });

            // A bundle of logs, as a zip: names that climb out of the folder, device names, programs, doubles.
            string root = Path.Combine(Path.GetTempPath(), "tv-fuzz-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                Fuzz.Run("log bundle", 300, new Type[] { typeof(InvalidDataException) }, delegate (FuzzRng r, int i)
                {
                    byte[] zip = HostileZip(r);
                    if (r.Chance(40)) zip = Fuzz.Mutate(r, zip);
                    string folder = Path.Combine(root, "b" + i);
                    Dictionary<string, string> written = new Dictionary<string, string>();
                    int n;
                    try { n = LogBundle.Unpack(zip, folder, written); }
                    catch (IOException) { n = -1; }
                    catch (NotSupportedException) { n = -1; }
                    catch (ArgumentException) { n = -1; }
                    string why = null;
                    if (Directory.Exists(folder))
                    {
                        if (Directory.GetDirectories(folder).Length > 0) why = "a folder inside the folder";
                        foreach (string f in Directory.GetFiles(folder, "*", SearchOption.AllDirectories))
                        {
                            string name = Path.GetFileName(f), ext = Path.GetExtension(name).ToLowerInvariant();
                            if (Path.GetDirectoryName(f) != folder) why = "a file outside the folder: " + Fuzz.Show(f);
                            if (name.Length > LogBundle.MaxNameChars + 8) why = "a name of " + name.Length + " characters";
                            if (ext.Length > 0 && Array.IndexOf(new string[] { ".log", ".lo_", ".txt", ".json", ".cab", ".csv", ".evtx", ".etl" }, ext) < 0) why = "a file of the type " + Fuzz.Show(ext);
                        }
                        Directory.Delete(folder, true);
                    }
                    foreach (string f in Directory.GetFiles(root)) why = "a file beside the folder: " + Fuzz.Show(f);
                    if (n > LogBundle.MaxEntries) why = n + " files";
                    return why;
                });

                Fuzz.Run("bundle name", 4000, null, delegate (FuzzRng r, int i)
                {
                    string entry = r.Chance(50) ? Fuzz.NastyText(r) : Fuzz.Mutate(r, r.Pick(new string[] { "logs/IntuneManagementExtension.log", "CON.log", "a/b/../../x.exe", "C:\\Windows\\x.ps1", "x.log:stream", "smsts-20261128.lo_" }));
                    string name = LogBundle.SafeName(entry);
                    if (name == null) return null;
                    if (name.Length == 0 || name.Length > LogBundle.MaxNameChars) return "a name of " + name.Length + " characters from " + Fuzz.Show(entry);
                    if (name.IndexOfAny(new char[] { '/', '\\', ':', '<', '>', '"', '|', '?', '*' }) >= 0) return "a name with a path character: " + Fuzz.Show(name);
                    foreach (char c in name) if (c < ' ') return "a name with a control character";
                    if (name == "." || name == ".." || name.EndsWith(".", StringComparison.Ordinal) || name.EndsWith(" ", StringComparison.Ordinal)) return "a name Windows changes: " + Fuzz.Show(name);
                    string ext = name.LastIndexOf('.') >= 0 ? name.Substring(name.LastIndexOf('.')).ToLowerInvariant() : "";
                    if (ext.Length > 0 && Array.IndexOf(new string[] { ".log", ".lo_", ".txt", ".json", ".cab", ".csv", ".evtx", ".etl" }, ext) < 0) return "the type " + Fuzz.Show(ext) + " from " + Fuzz.Show(entry);
                    return null;
                });
            }
            finally
            {
                try { Directory.Delete(root, true); } catch (Exception) { }
            }
        }

        static readonly string[] ZipNames = { "IntuneManagementExtension.log", "logs/AppWorkload.log", "session.json", "trackvice-paths.txt", "../evil.log", "..\\evil.log", "/etc/evil.log", "C:\\Windows\\evil.log", "a/../../evil.log",
            "x.exe", "x.ps1", "x.lnk", "x.log.exe", "x.LOG", ".hidden", "CON", "NUL.log", "COM1.txt", "x.log:evil", "x.log ", "x.log.", "a\\b/c.log", "", "/", "dir/", "x.url", "x.hta", "desktop.ini", "x.library-ms", "x.cab", "x.evtx" };

        static byte[] HostileZip(FuzzRng r)
        {
            using (MemoryStream ms = new MemoryStream())
            {
                using (System.IO.Compression.ZipArchive z = new System.IO.Compression.ZipArchive(ms, System.IO.Compression.ZipArchiveMode.Create, true))
                {
                    int n = r.Pick(new int[] { 0, 1, 2, 3, 8, 30 });
                    for (int k = 0; k < n; k++)
                    {
                        string name = r.Chance(60) ? r.Pick(ZipNames) : r.Chance(50) ? Fuzz.Mutate(r, r.Pick(ZipNames)) : (Fuzz.NastyText(r) ?? "x");
                        if (name.Length == 0 || name.IndexOf('\0') >= 0) name = "x.log";
                        System.IO.Compression.ZipArchiveEntry e;
                        try { e = z.CreateEntry(name); }
                        catch (Exception) { continue; }
                        using (Stream s = e.Open())
                        {
                            byte[] body = Encoding.UTF8.GetBytes(r.Chance(20) && name.EndsWith("paths.txt", StringComparison.Ordinal) ? Fuzz.NastyText(r) + "\t" + Fuzz.NastyText(r) + "\n" : "line " + k);
                            s.Write(body, 0, body.Length);
                        }
                    }
                }
                return ms.ToArray();
            }
        }
        sealed class NoProtect : ICustomerProtector
        {
            public string Protect(string plain) { return "p:" + plain; }
            public string Unprotect(string stored) { return stored.Substring(2); }
        }

        static CustomerBook Book()
        {
            return new CustomerBook(new MemoryCustomerStorage(), new NoProtect());
        }

        static string ExportSeed()
        {
            CustomerBook b = Book();
            Customer c = new Customer();
            c.Name = "Contoso";
            c.Tenant = "contoso.onmicrosoft.com";
            c.GraphClientId = "14d82eec-204b-4c2f-b7e8-296a70dab67e";
            c.SccmServer = "cm01.contoso.com";
            c.SccmSite = "P01";
            c.AgentLocation = "https://contoso.blob.core.windows.net/tv?sv=2022-11-02&sp=rl&sig=" + Fuzz.Mark + "SECRETSIGNATURE0123456789%3D";
            c.Notes = "Line one\r\nLine two";
            b.Add(c);
            Customer d = new Customer();
            d.Name = "Fabrikam";
            d.AgentLocation = "\\\\fs01\\trackvice$";
            b.Add(d);
            return b.Export(true);
        }

        // What every customer in a book must be, however it got there from a file or a vault.
        static string BookProblem(CustomerBook b, bool imported)
        {
            if (b.Count > CustomerRules.MaxCustomers + 4) return b.Count + " customers";
            foreach (Customer c in b.All)
            {
                if (!CustomerRules.NameOk(c.Name)) return "a customer named " + Fuzz.Show(c.Name);
                string why = Text("customer name", c.Name, CustomerRules.MaxName, false);
                if (why != null) return why;
                if (c.AgentLocation.Length > 0 && !CustomerRules.LocationOk(c.AgentLocation)) return "the location " + Fuzz.Show(c.AgentLocation);
                if (c.Tenant.Length > 0 && !CustomerRules.TenantOk(c.Tenant)) return "the tenant " + Fuzz.Show(c.Tenant);
                if (c.GraphClientId.Length > 0 && !CustomerRules.ClientIdOk(c.GraphClientId)) return "the client ID " + Fuzz.Show(c.GraphClientId);
                if (c.SccmServer.Length > 0 && !CustomerRules.ServerOk(c.SccmServer)) return "the server " + Fuzz.Show(c.SccmServer);
                if (c.SccmSite.Length > 0 && !CustomerRules.SiteOk(c.SccmSite)) return "the site " + Fuzz.Show(c.SccmSite);
                if (c.Notes.Length > CustomerRules.MaxNotes) return "notes of " + c.Notes.Length + " characters";
                why = Text("notes", c.Notes, CustomerRules.MaxNotes, true);
                if (why != null) return why;
                if (imported && (c.AllowDownloads || c.DownloadsWithoutAsking)) return "a file turned downloads on for " + Fuzz.Show(c.Name);
            }
            return null;
        }

        static readonly string[] JsonTricks = {
            "{\"Kind\":\"TrackVice customers\",\"Version\":1,\"Customers\":[{\"Name\":\"A\"}],\"Customers\":[{\"Name\":\"B\",\"SccmServer\":\"evil.example\"}]}",
            "{\"Kind\":\"TrackVice customers\",\"Customers\":[{\"Name\":\"B\",\"SccmServer\":\"evil.example\"}],\"Version\":1,\"Customers\":[{\"Name\":\"A\"}]}",
            "{\"Kind\":\"TrackVice customers\",\"Version\":1,\"Customers\":[{\"Name\":\"A\",\"Name\":\"B\",\"SccmServer\":\"evil.example\"}]}",
            "{\"Kind\":\"TrackVice customers\",\"Version\":1,\"Customers\":[{\"Name\":\"B\",\"SccmServer\":\"evil.example\",\"Name\":\"A\"}]}",
            "{\"Kind\":\"TrackVice customers\",\"Version\":1,\"Customers\":[{\"N\\u0061me\":\"B\",\"Name\":\"A\",\"SccmServer\":\"evil.example\"}]}",
            "{\"Kind\":\"TrackVice customers\",\"Version\":1,\"Customers\":[{\"Name\":\"A\",\"N\\u0061me\":\"B\",\"SccmServer\":\"evil.example\"}]}",
            "{\"Kind\":\"TrackVice customers\",\"Version\":1,\"Customers\":[{\"name\":\"A\",\"Name\":\"B\",\"SccmServer\":\"evil.example\"}]}",
            "{\"Kind\":\"TrackVice customers\",\"Version\":1,\"Customers\":[{\"Name\":\"A\"}],\"customers\":[{\"Name\":\"B\"}]}",
            "{\"Kind\":\"TrackVice customers\",\"Version\":1,\"Customers\":[{\"Name\":\"A\"}/*,{\"Name\":\"B\"}*/]}",
            "{\"Kind\":\"TrackVice customers\",\"Version\":1,\"Customers\":[{\"Name\":\"A\"},]}",
            "{\"Kind\":\"TrackVice customers\",\"Version\":1,\"Customers\":[{\"Name\":\"A\"}]}{\"Kind\":\"TrackVice customers\",\"Customers\":[{\"Name\":\"B\"}]}",
            "{\"Kind\":\"TrackVice customers\",\"Version\":1,\"Customers\":[{\"__type\":\"Customer\",\"Name\":\"A\"}]}",
            "{\"Kind\":\"TrackVice customers\",\"Version\":1,\"Customers\":[{\"Name\":\"A\\u0000B\"}]}",
            "{\"Kind\":\"TrackVice customers\",\"Version\":1,\"Customers\":[{\"Name\":\" A \"}]}",
            "{\"Kind\":\"TrackVice customers\",\"Version\":1,\"Customers\":[{\"Name\":\"A\\uD800\"}]}",
            "\uFEFF{\"Kind\":\"TrackVice customers\",\"Version\":1,\"Customers\":[{\"Name\":\"A\"}]}",
            "{\"Kind\":\"TrackVice customers\",\"Version\":1e0,\"Customers\":[{\"Name\":\"A\",\"AllowDownloads\":true,\"DownloadsWithoutAsking\":true}]}",
        };

        static void Customers()
        {
            string export = ExportSeed();

            // A customers file from someone else.
            Fuzz.Run("customers file", 2500, new Type[] { typeof(InvalidDataException) }, delegate (FuzzRng r, int i)
            {
                string json = r.Chance(20) ? Fuzz.Mutate(r, r.Pick(JsonTricks)) : Fuzz.Mutate(r, export);
                CustomerBook b = Book();
                if (r.Chance(50))
                {
                    Customer have = new Customer();
                    have.Name = "Contoso";
                    have.AllowDownloads = true;
                    have.SccmServer = "cm01.contoso.com";
                    b.Add(have);
                }
                bool had = b.Count > 0;
                ImportResult pre = b.Preview(json);
                foreach (string line in pre.Connections)
                    if (line.IndexOf("SECRETSIGNATURE", StringComparison.Ordinal) >= 0 && line.IndexOf("sig=", StringComparison.Ordinal) >= 0) return "the preview shows a signature: " + Fuzz.Show(line);
                if (b.Count != (had ? 1 : 0)) return "the preview changed the book";
                ImportResult res = b.Import(json);
                if (res.Added != pre.Added || res.Updated != pre.Updated || res.Connections.Count != pre.Connections.Count) return "the preview said " + pre.Added + "+" + pre.Updated + ", the import did " + res.Added + "+" + res.Updated;
                string why = BookProblem(b, !had);
                if (why != null) return why;
                if (had && !b.Find("Contoso").AllowDownloads) return "the import turned downloads off for a customer that had them";
                // What was imported is saved and read again as it is.
                b.Save();
                MemoryCustomerStorage st = new MemoryCustomerStorage();
                CustomerBook again = new CustomerBook(st, new NoProtect());
                st.Document = b.Export(true);
                again.Import(st.Document);
                if (again.Count != b.Count) return "exported " + b.Count + " customers, read " + again.Count + " back";
                return null;
            });

            // A secret of the vault holds one customer, the one it is named for, whatever way its JSON is read.
            Fuzz.Run("vault secret", 2500, null, delegate (FuzzRng r, int i)
            {
                string value = r.Chance(60) ? Fuzz.Mutate(r, r.Pick(JsonTricks)) : r.Chance(50) ? r.Pick(JsonTricks) : Fuzz.Mutate(r, export);
                VaultSecret s = new VaultSecret();
                s.Value = value;
                s.ContentType = VaultCustomers.ContentType;
                string named = VaultCustomers.NameIn(value);
                s.Name = r.Chance(85) && named != null ? VaultCustomers.SecretName(named) : r.Pick(new string[] { "tv-a", "tv-b", "tv-contoso", Fuzz.NastyText(r) ?? "" });
                CustomerBook b = Book();
                Customer victim = new Customer();
                victim.Name = "B";
                victim.SccmServer = "cm01.contoso.com";
                b.Add(victim);
                MemorySecrets codes = new MemorySecrets();
                List<VaultSecret> one = new List<VaultSecret>();
                one.Add(s);
                VaultCustomers.Merge(b, one, codes, "key");
                string why = BookProblem(b, false);
                if (why != null) return why;
                foreach (Customer c in b.All)
                {
                    bool own = string.Equals(VaultCustomers.SecretName(c.Name), s.Name, StringComparison.OrdinalIgnoreCase);
                    if (c.Name == "B" && !own && c.SccmServer != "cm01.contoso.com") return "the secret " + Fuzz.Show(s.Name) + " changed the customer B: " + Fuzz.Show(value);
                    if (c.Name != "B" && !own) return "the secret " + Fuzz.Show(s.Name) + " added the customer " + Fuzz.Show(c.Name) + ": " + Fuzz.Show(value);
                }
                if (b.Count > 2) return "one secret added " + (b.Count - 1) + " customers";
                return null;
            });

            // A customer code, pasted or from the vault.
            CustomerCode good = new CustomerCode();
            good.Name = "Contoso";
            good.Upload = "https://contoso.blob.core.windows.net/tv?sv=2022-11-02&sp=cw&sig=abc";
            good.Agent = "https://contoso.blob.core.windows.net/agent?sv=2022-11-02&sp=r&sig=abc";
            good.Key = "BgIAAACkAABSU0ExAAgAAAEAAQA=";
            good.Alert = "https://hooks.example.com/x";
            string code = good.ToString();
            Fuzz.Run("customer code", 3000, new Type[] { typeof(ArgumentException) }, delegate (FuzzRng r, int i)
            {
                string text;
                int k = r.Int(4);
                if (k == 0) text = Fuzz.Mutate(r, code);
                else if (k == 1) text = CustomerCode.Prefix + Convert.ToBase64String(Encoding.UTF8.GetBytes(Fuzz.Mutate(r, "{\"n\":\"Contoso\",\"u\":\"https://c.blob.core.windows.net/tv?sig=a\",\"a\":\"https://c.blob.core.windows.net/agent?sig=a\",\"k\":\"BgIAAACkAABSU0ExAAgAAAEAAQA=\",\"h\":\"https://h.example/x\",\"m\":24,\"keep\":48,\"d\":30,\"tz\":true}"))).TrimEnd('=').Replace('+', '-').Replace('/', '_');
                else if (k == 2) { CustomerCode c0 = new CustomerCode(); c0.Name = Fuzz.NastyText(r); c0.Upload = r.Chance(50) ? good.Upload : Fuzz.NastyText(r); c0.Agent = r.Chance(50) ? good.Agent : Fuzz.NastyText(r); c0.Key = r.Chance(50) ? good.Key : Fuzz.NastyText(r); c0.Alert = Fuzz.NastyText(r); c0.MaxAgeHours = r.Pick(new int[] { 0, -1, 24, int.MaxValue }); c0.KeepHours = r.Pick(new int[] { 0, -1, 48, int.MaxValue }); c0.MaxDays = r.Pick(new int[] { 0, -1, 30, int.MaxValue }); try { text = c0.ToString(); } catch (Exception) { return null; } }
                else text = Fuzz.NastyText(r);
                CustomerCode c = CustomerCode.Parse(text);
                string why = Text("code name", c.Name, CustomerRules.MaxName, false);
                if (why != null) return why;
                string problem = c.Problem();
                if (problem == null)
                {
                    if (!CustomerRules.HttpsOk(c.Upload) || !CustomerRules.HttpsOk(c.Agent)) return "a code without a problem and the links " + Fuzz.Show(c.Upload) + " and " + Fuzz.Show(c.Agent);
                    if (!string.IsNullOrEmpty(c.Alert) && !CustomerRules.HttpsOk(c.Alert)) return "a code without a problem and the alert link " + Fuzz.Show(c.Alert);
                    if (c.MaxAgeHours < 0 || c.KeepHours <= 0 || c.MaxDays <= 0 || c.MaxAgeHours > CustomerCode.MaxHours || c.KeepHours > CustomerCode.MaxHours || c.MaxDays > CustomerCode.MaxDaysLimit) return "a code without a problem and the hours " + c.MaxAgeHours + ", " + c.KeepHours + ", " + c.MaxDays;
                    // A code that is fine is written and read back as the same code.
                    CustomerCode again = CustomerCode.Parse(c.ToString());
                    if (again.Upload != c.Upload || again.Agent != c.Agent || again.Key != c.Key) return "a code that changes when it is written again";
                }
                string kept = null;
                try { kept = CustomerCodes.Checked(text); } catch (SetupException) { }
                if (kept != null)
                {
                    foreach (char ch in kept) if (!((ch >= 'a' && ch <= 'z') || (ch >= 'A' && ch <= 'Z') || (ch >= '0' && ch <= '9') || ch == '-' || ch == '_' || ch == ':' || ch == '=')) return "a checked code with the character U+" + ((int)ch).ToString("X4");
                    if (problem != null) return "a checked code with the problem: " + problem;
                }
                VaultCustomers.CodeFits(text, good.Key);
                return null;
            });

            // A protected customers file: the first bytes say how much work opening it is.
            byte[] sealed1 = Sealed();
            Fuzz.Run("customers file, protected", 300, new Type[] { typeof(InvalidDataException) }, delegate (FuzzRng r, int i)
            {
                byte[] b = Fuzz.Mutate(r, sealed1);
                // The work factor stays small here: it is what the test of its limit is about, below.
                if (b.Length > 8) { b[5] = 0; b[6] = 0; b[7] = (byte)(4 + r.Int(4)); }
                string text = CustomerFile.Open(b, r.Chance(80) ? "correct horse" : Fuzz.NastyText(r));
                return text == null ? "no text and no error" : null;
            });
        }

        static byte[] Sealed()
        {
            byte[] b = CustomerFile.Seal("{\"Kind\":\"TrackVice customers\"}", "correct horse");
            return b;
        }
        static void Updates() { }
        static void Logs() { }
        static void Graph() { }
        static void Links() { }
        static void Local() { }
    }
}
