namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text;

    // The seams between the night's four branches: what each new reader takes in, what each new writer puts out, and the
    // rules that hold across them.
    public static partial class NightTests
    {
        public static void Run()
        {
            FuzzFinds();
            Segments();
            Tenants();
            ScriptWrites();
            AsciiScripts();
            CheckInputs();
            AgentLinkChecks();
            MaskedErrors();
            ReceiverDiagnostics();
            ReleaseList();
        }

        // AppUpdate.ExpectedHash of 2.1.1, as released (git show v2.1.1:src/AppUpdate.cs): what clients in the field run
        // on the SHA256SUMS.txt of the next release.
        static string ExpectedHash211(string sums, string file)
        {
            foreach (string raw in (sums ?? "").Split('\n'))
            {
                string line = raw.Trim();
                int sp = line.IndexOf(' ');
                if (sp != 64 || !Hex211(line.Substring(0, 64))) continue;
                string name = line.Substring(sp).Trim().TrimStart('*');
                if (string.Equals(name, file, StringComparison.OrdinalIgnoreCase)) return line.Substring(0, 64).ToLowerInvariant();
            }
            return null;
        }

        static bool Hex211(string s)
        {
            foreach (char c in s) if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F'))) return false;
            return true;
        }

        // The list release.ps1 writes now: the sha256sum lines, then "# TrackVice <version>", LF, UTF-8 without a mark.
        static void ReleaseList()
        {
            string[] files = { "TrackVice.msi", "TrackVice.exe", "Install-TrackViceAgent.ps1", "Install-TrackViceAgent-Links.ps1", "Install-TrackViceAgent-Share.ps1", "New-TrackViceCustomer.ps1" };
            StringBuilder b = new StringBuilder();
            for (int i = 0; i < files.Length; i++) b.Append(new string((char)('a' + i), 64)).Append("  ").Append(files[i]).Append('\n');
            b.Append(ReleaseSignature.VersionLine("2.2.0")).Append('\n');
            string list = b.ToString();
            T.Eq("# TrackVice 2.2.0", ReleaseSignature.VersionLine("2.2.0"), "night: the version line is the one release.ps1 writes");
            for (int i = 0; i < files.Length; i++)
            {
                string want = new string((char)('a' + i), 64);
                T.Eq(want, ExpectedHash211(list, files[i]), "night: a 2.1.1 client still finds " + files[i] + " in the new list");
                T.Eq(want, ExpectedHash211(list.Replace("\n", "\r\n"), files[i]), "night: also with CRLF");
                T.Eq(want, AppUpdate.ExpectedHash(list, files[i]), "night: this version finds " + files[i]);
            }
            T.Eq(null, ExpectedHash211(list, "# TrackVice 2.2.0"), "night: the version line is no file to a 2.1.1 client");
            string ps = File.Exists("release.ps1") ? File.ReadAllText("release.ps1") : "";
            T.Check(ps.Contains("$sums += \"# TrackVice $version\"") && ps.Contains("($sums -join \"`n\")"), "night: release.ps1 writes that line, joined with LF");
            if (ReleaseSignature.PublicKeyHex == ReleaseSignature.Placeholder)
            {
                // With the placeholder this version behaves as 2.1.1: no signature asked, the list read as it is.
                T.Check(!ReleaseSignature.Configured, "night: the placeholder means no release key");
                AppUpdateInfo u = new AppUpdateInfo();
                u.Newer = true; u.SumsUrl = "x"; u.MsiUrl = "m"; u.ExeUrl = "e";
                T.Check(u.CanInstallWith(true) && u.CanInstallWith(false), "night: without a key an update installs without SHA256SUMS.txt.sig, as in 2.1.1");
                byte[] old = Encoding.UTF8.GetBytes(list.Replace(ReleaseSignature.VersionLine("2.2.0") + "\n", ""));
                T.Check(AppUpdate.SignedSums(old, null, "2.2.0").Contains("TrackVice.msi"), "night: without a key a list without the version line is taken, as in 2.1.1");
                byte[] bom = new byte[old.Length + 3];
                bom[0] = 0xEF; bom[1] = 0xBB; bom[2] = 0xBF;
                Buffer.BlockCopy(old, 0, bom, 3, old.Length);
                T.Eq(new string('a', 64), AppUpdate.ExpectedHash(AppUpdate.SignedSums(bom, null, "2.2.0"), "TrackVice.msi"), "night: and one with a byte order mark, as 2.1.1 read it");
            }
        }

        // Destinations.cs says Your own web server has agent updates and Collect diagnostics "through Hosted storage": the
        // request goes to Hosted storage like for an Azure customer, and the bundle fits the server's limit for logs/.
        static void ReceiverDiagnostics()
        {
            Destination d = DeviceDestinations.Find(DeviceDestinations.Receiver);
            T.Check(d.SelfUpdate && d.Diagnostics && d.UpdatesFrom == "Hosted storage", "night: the receiver promises updates and diagnostics through Hosted storage");
            Destination i = DeviceDestinations.Find(DeviceDestinations.IntuneStatus);
            T.Check(!i.SelfUpdate && !i.Diagnostics && !i.Agent && !i.CustomerCode, "night: Status through Intune promises neither");

            OwnStorage own = new OwnStorage();
            own.Account = "contosostore";
            own.BlobEndpoint = "https://contosostore.blob.core.windows.net/";
            own.AgentRead = "https://contosostore.blob.core.windows.net/" + Arm.AgentFiles + "?si=agent-read-1&sv=2022-11-02&sr=c&sig=r";
            own.AgentWrite = "https://contosostore.blob.core.windows.net/" + Arm.AgentFiles + "?si=agent-publish-1&sv=2022-11-02&sr=c&sig=w";
            CustomerCode c = new CustomerCode();
            c.Name = "Northwind";
            c.Upload = "https://receiver.northwind.example/northwind-tv?tvr=1&sig=" + new string('U', 43);
            c.Agent = own.AgentRead;
            List<UpdateCustomer> cs = new List<UpdateCustomer>();
            cs.Add(new UpdateCustomer("Northwind", "https://receiver.northwind.example/northwind-tv?tvr=1&sig=" + new string('V', 43), c.ToString(), ""));
            List<UpdateLocation> places = UpdateLocations.Derive(cs, own, DateTime.UtcNow);
            string problem;
            UpdateLocation p = DiagnosticsSupport.Place(places, "Northwind", out problem);
            T.Check(p != null && p.IsYourStorage, "night: a receiver customer's diagnostics request goes to Hosted storage: " + problem);
            foreach (UpdateLocation l in places)
                T.Check(l.ReadLink.IndexOf("tvr=1", StringComparison.Ordinal) < 0 && l.WriteLink.IndexOf("tvr=1", StringComparison.Ordinal) < 0, "night: the receiver is never an update place");
            T.Check(LogBundle.MaxBytes <= 64L * 1024 * 1024 && ReceiverLinks.LogsMax == "64m", "night: the largest bundle fits the receiver's limit for logs/");
        }

        // The wizard's error page shows and copies the message: never with a token.
        static void MaskedErrors()
        {
            SetupProblem p = SetupErrorMap.Explain(new SetupException("Azure said 403 for https://contoso.blob.core.windows.net/tv-x?sv=2022-11-02&sp=cw&sig=SECRETSIG0123456789abcdef%3D."), "add the customer");
            string all = p.What + " " + p.Why + " " + p.Do;
            T.Check(all.IndexOf("SECRETSIG", StringComparison.Ordinal) < 0, "night: the wizard's error text hides a token: " + all);
            p = SetupErrorMap.Explain(new System.Net.WebException("Could not reach https://receiver.example/x?tvr=1&sig=" + new string('T', 43)), "check");
            T.Check((p.Why ?? "").IndexOf(new string('T', 43), StringComparison.Ordinal) < 0, "night: a receiver token in a web error is hidden: " + p.Why);
        }

        // Check my setup knows the revocable agent links of n1, New agent links, and the own web server of n4.
        static void AgentLinkChecks()
        {
            DateTime now = new DateTime(2026, 11, 29, 12, 0, 0, DateTimeKind.Utc);
            CustomerCode c = new CustomerCode();
            c.Name = "Contoso";
            c.Upload = "https://contosostore.blob.core.windows.net/tv-contoso?sp=cw&sig=abc";
            c.Agent = "https://contosostore.blob.core.windows.net/trackvice-agent?si=agent-read-2&sv=2022-11-02&sr=c&sig=def";
            string code = c.ToString();
            OwnStorage own = new OwnStorage();
            own.Account = "contosostore";
            own.AgentRead = c.Agent;
            own.AgentWrite = "https://contosostore.blob.core.windows.net/trackvice-agent?si=agent-publish-2&sv=2022-11-02&sr=c&sig=ghi";
            own.ExpiresUtc = now.AddYears(4);
            CheckLine l = SetupCheck.AgentLinksLine(own, code, false, now);
            T.Check(l != null && l.Level == CheckLevel.Good, "night: policy-signed agent links are OK");
            l = SetupCheck.AgentLinksLine(own, code, true, now);
            T.Check(l.Level == CheckLevel.Bad && l.ActionId == SetupCheck.DoCustomerCode, "night: a script with the old agent link is to fix, from the customer code");
            own.AgentRead = "https://contosostore.blob.core.windows.net/trackvice-agent?sp=r&se=2031-01-01&sig=old";
            l = SetupCheck.AgentLinksLine(own, code, false, now);
            T.Check(l.Level == CheckLevel.Warn && l.ActionId == SetupCheck.DoAgentLinks, "night: plain agent links point to New agent links");
            own.ExpiresUtc = now.AddDays(10);
            T.Check(SetupCheck.AgentLinksLine(own, code, false, now).Title.Contains("stop soon"), "night: agent links that end soon are named");
            own.ExpiresUtc = now.AddDays(-1);
            T.Eq(CheckLevel.Bad, SetupCheck.AgentLinksLine(own, code, false, now).Level, "night: ended agent links are to fix");
            T.Check(SetupCheck.AgentLinksLine(null, code, false, now) == null && SetupCheck.AgentLinksLine(own, null, false, now) == null, "night: no line without Hosted storage or a code");

            string v = StaleScripts.Add("", new string[] { "Contoso", "Fabrikam", "contoso", " " });
            T.Check(StaleScripts.Has(v, "CONTOSO") && StaleScripts.Has(v, "Fabrikam") && StaleScripts.Parse(v).Count == 2, "night: stale scripts are kept once per customer");
            v = StaleScripts.Remove(v, "contoso");
            T.Check(!StaleScripts.Has(v, "Contoso") && StaleScripts.Has(v, "Fabrikam"), "night: a script put in Intune again is no longer named");

            Customer r = new Customer();
            r.Name = "Northwind";
            r.AgentLocation = "https://receiver.northwind.example/northwind-tv?tvr=1&sig=" + new string('V', 43);
            T.Check(SetupCheck.StorageLine(r, new List<StoreEntry>(), null).Title.StartsWith("Your own web server", StringComparison.Ordinal), "night: a receiver customer is named as such");
            l = SetupCheck.LinksLine("https://receiver.northwind.example/northwind-tv?tvr=1&sig=" + new string('U', 43), null, true, now);
            T.Check(l.Level == CheckLevel.Good && l.Title.Contains("no end date"), "night: a receiver code has no end date to warn about");
        }

        // Check my setup shows what devices wrote: cleaned, cut, and with a made-up time held to the store's.
        static void CheckInputs()
        {
            DateTime now = new DateTime(2026, 11, 29, 12, 0, 0, DateTimeKind.Utc);
            StoreEntry a = new StoreEntry();
            a.Name = "sessions/a.json.gz";
            a.ModifiedUtc = now.AddDays(-40);
            a.Meta["computer"] = "PC\u202Egpj.exe" + new string('x', 2000);
            a.Meta["updated"] = "2099-01-01T00:00:00Z";
            StoreEntry b = new StoreEntry();
            b.Name = "sessions/b.json.gz";
            b.ModifiedUtc = now.AddDays(-2);
            b.Meta["computer"] = "PC-B";
            List<StoreEntry> l = new List<StoreEntry>(new StoreEntry[] { a, b });
            CheckLine last = SetupCheck.LastLine(l, now);
            T.Check(last.Detail.StartsWith("PC-B", StringComparison.Ordinal), "night: a time in the future does not make a device the last one: " + last.Detail);
            l.Remove(b);
            last = SetupCheck.LastLine(l, now);
            T.Check(last.Detail.IndexOf('\u202E') < 0 && last.Detail.Length < Session.MaxName + 200, "night: a device name is cleaned and cut in Check my setup");
            string e = SetupCheck.Plain("Failed: https://x.blob.core.windows.net/c?sv=1&sig=SECRET1234567890abcdef \u202E and AccountKey=" + new string('A', 86) + "==");
            T.Check(e.IndexOf("SECRET", StringComparison.Ordinal) < 0 && e.IndexOf('\u202E') < 0 && e.IndexOf(new string('A', 86), StringComparison.Ordinal) < 0, "night: an error in Check my setup shows no secret: " + e);
        }

        static string NonAscii(string text)
        {
            for (int i = 0; i < (text ?? "").Length; i++)
            {
                char c = text[i];
                if (c > 0x7E || (c < 0x20 && c != '\t' && c != '\r' && c != '\n')) return "U+" + ((int)c).ToString("X4") + " at " + i;
            }
            return null;
        }

        // The Status through Intune detection script is uploaded without a byte order mark. That is right only while it
        // is plain ASCII: then Windows PowerShell 5.1 reads the same characters in any ANSI code page. It holds no customer
        // value, so nothing can make it otherwise; these checks keep it so. The agent scripts carry the mark and are ASCII too.
        static void AsciiScripts()
        {
            T.Eq(null, NonAscii(StatusScript.Text), "night: the status script is plain ASCII");
            T.Eq(null, StatusScript.Problem(StatusScript.Text), "night: and passes its own check");
            T.Check(StatusScript.Problem(StatusScript.Text + "\n# \u2019") != null, "night: the check refuses a typographic quote");
            T.Eq(null, NonAscii(AgentScriptTemplate.Text), "night: the customer-code script template is plain ASCII");
            foreach (string f in new string[] { "Install-TrackViceAgent.ps1", "Install-TrackViceAgent-Links.ps1", "Install-TrackViceAgent-Share.ps1", "New-TrackViceCustomer.ps1" })
            {
                string path = Path.Combine("agent", f);
                if (!File.Exists(path)) { T.Check(false, "night: missing " + path); continue; }
                string t = File.ReadAllText(path);
                T.Eq(null, NonAscii(t.TrimStart('\uFEFF')), "night: agent/" + f + " is plain ASCII");
            }
            string code = CustomerScript.For("TV1.abc");
            T.Eq(null, NonAscii(code), "night: a filled customer script is plain ASCII");
            bool refused = false;
            try { CustomerScript.For("TV1.ab\u00e9"); }
            catch (SetupException) { refused = true; }
            T.Check(refused, "night: a customer code with other letters is refused");
        }

        sealed class Plain : ICustomerProtector
        {
            public string Protect(string plain) { return "p:" + plain; }
            public string Unprotect(string stored) { return stored.Substring(2); }
        }

        static CustomerBook TenantBook()
        {
            CustomerBook b = new CustomerBook(new MemoryCustomerStorage(), new Plain());
            Customer a = new Customer(); a.Name = "Contoso"; a.Tenant = "11111111-1111-1111-1111-111111111111"; b.Add(a);
            Customer f = new Customer(); f.Name = "Fabrikam"; f.Tenant = "fabrikam.onmicrosoft.com"; b.Add(f);
            Customer w = new Customer(); w.Name = "Woodgrove"; b.Add(w);
            return b;
        }

        static string Gate(CustomerBook b, string customer, string tid, Func<string, bool> confirm)
        {
            try { TenantGate.Check(b, customer, tid, null, confirm); return null; }
            catch (SetupException ex) { return ex.Message; }
        }

        // The windows that write to Intune on their own (Add customer, Customer code, Status through Intune, Own web
        // server) use the wizard's tenant check: IDs compared, a domain never passes unchecked, a first tenant confirmed.
        static void Tenants()
        {
            CustomerBook b = TenantBook();
            const string Same = "11111111-1111-1111-1111-111111111111", Other = "22222222-2222-2222-2222-222222222222";
            int asked = 0;
            Func<string, bool> yes = delegate (string t) { asked++; return true; };
            Func<string, bool> no = delegate (string t) { asked++; return false; };
            T.Check(Gate(b, "Contoso", Same, no) == null && asked == 0, "night: the kept tenant passes without a question");
            string m = Gate(b, "Contoso", Other, yes);
            T.Check(m != null && m.StartsWith("Nothing was changed in Intune", StringComparison.Ordinal) && asked == 0, "night: another tenant is refused, never asked: " + m);
            m = Gate(b, "Fabrikam", Other, yes);
            T.Check(m != null && m.Contains("could not check") && asked == 0, "night: a kept domain that cannot be looked up blocks: " + m);
            T.Check(Gate(b, "Contoso", "not-a-guid", yes) != null && Gate(b, "Contoso", null, yes) != null, "night: an unread tenant blocks");
            asked = 0;
            T.Check(Gate(b, "Woodgrove", Other, no) != null && asked == 1, "night: a customer without a tenant is asked, and No stops");
            T.Check(Gate(b, "Woodgrove", Other, yes) == null && asked == 2, "night: Yes goes on");
            T.Check(Gate(b, "New customer", Other, null) != null, "night: no way to ask means no write");
            string q = TenantGate.Question("Woodgrove", Other, "Woodgrove Bank (woodgrove.onmicrosoft.com)", "admin@woodgrove.com");
            T.Check(q.Contains(Other) && q.Contains("Woodgrove Bank (woodgrove.onmicrosoft.com)") && q.Contains("admin@woodgrove.com") && q.Contains("No changes nothing"), "night: the question names the tenant, its ID and the account");
            T.Check(!TenantGate.Question("A\u202Eevil", Other, null, null).Contains("\u202E"), "night: the question has no bidi characters");
        }

        // Every script that holds a customer value is written with one byte order mark, through AgentScript.Save, and
        // only when the person asked for it.
        static void ScriptWrites()
        {
            if (!Directory.Exists("src")) { T.Check(false, "night: the tests run from the root of the repository"); return; }
            List<string> bad = new List<string>();
            foreach (string f in Directory.GetFiles("src", "*.cs"))
            {
                string[] lines = File.ReadAllLines(f);
                for (int i = 0; i < lines.Length; i++)
                {
                    string l = lines[i];
                    bool write = l.Contains("File.WriteAllText(") || l.Contains("File.WriteAllBytes(") || l.Contains("File.AppendAllText(");
                    bool script = l.Contains("Script") || l.Contains(".ps1");
                    if (write && script) bad.Add("written without AgentScript.Save at " + f + ":" + (i + 1));
                    if (l.Contains("SaveScript(AddCustomerUi.ScriptFolder)")) bad.Add("saved without being asked at " + f + ":" + (i + 1));
                }
            }
            T.Check(bad.Count == 0, "night: scripts: " + string.Join("; ", bad.ToArray()));
            string dir = Path.Combine(Path.GetTempPath(), "tv-night-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                string p = Path.Combine(dir, "a.ps1");
                AgentScript.Save(p, "\uFEFF$x = 'a'");
                byte[] b = File.ReadAllBytes(p);
                T.Check(b.Length > 3 && b[0] == 0xEF && b[1] == 0xBB && b[2] == 0xBF && b[3] == (byte)'$', "night: one byte order mark, never two");
            }
            finally { try { Directory.Delete(dir, true); } catch (Exception) { } }
        }

        // One rule for every ID put into a Graph or ARM path, in the new code too.
        static void Segments()
        {
            foreach (string bad in new string[] { "..", ".", "", " ", "\uD800x", new string('a', 1025) })
            {
                string v = bad;
                T.Check(IntuneStatusReader.StatesUrl(v).IndexOf("/" + GraphLinks.NotAnId + "/", StringComparison.Ordinal) > 0, "night: a status ID that climbs or breaks the link is not put in it");
                T.Check(ExpectedIntune.DeviceUrl(v).IndexOf("/managedDevices/" + GraphLinks.NotAnId, StringComparison.Ordinal) > 0, "night: a device ID from a session is checked as a segment");
                bool threw = false;
                try { IntuneScripts.Segment(v); }
                catch (SetupException) { threw = true; }
                T.Check(threw, "night: a write with such an ID stops");
            }
            T.Eq(GraphLinks.Segment("a/b c"), IntuneScripts.Segment("a/b c"), "night: both segment helpers give the same text");
        }

        // Found by running the fuzz targets with other seeds after the merge.
        static void FuzzFinds()
        {
            // A CMTrace time with the smallest bias there is: Math.Abs threw and stopped the reading of the log.
            T.Check(CmLog.Time("11-28-2026", "08:00:00.000-2147483648", TimeZoneInfo.Utc) == null, "night: a bias of int.MinValue is no time, not an exception");
            T.Check(CmLog.Time("11-28-2026", "08:00:00.000+060", TimeZoneInfo.Utc) != null, "night: a normal bias still reads");

            // A receiver link is taken only in its plain form: the text before "?" becomes the address of every file.
            string tok = new string('A', 43);
            T.Check(ReceiverStore.LinkProblem("https://receiver.contoso.com/contoso-tv?tvr=1&sig=" + tok) == null, "night: a plain receiver link is taken");
            T.Check(ReceiverStore.LinkProblem("https://receiver.contoso.com:8443/contoso-tv/?tvr=1&sig=" + tok) == null, "night: a port and a closing slash are fine");
            foreach (string bad in new string[] {
                "https://receiver.contoso.com/\\contoso-tv?tvr=1&sig=", "https://receiver.contoso.com////contoso-tv?tvr=1&sig=",
                "https://receiver.contoso.com/\u0000contoso-tv?tvr=1&sig=", "https://re\u0011ceiver.contoso.com/contoso-tv?tvr=1&sig=",
                "https://receiver.contosoé.com/contoso-tv?tvr=1&sig=", "https://receiver.contoso.com/contoso%2Dtv?tvr=1&sig=",
                "https://receiver.contoso.com/a/contoso-tv?tvr=1&sig=", "https://-receiver.contoso.com/contoso-tv?tvr=1&sig=" })
                T.Check(ReceiverStore.LinkProblem(bad + tok) != null, "night: a receiver link that is not plain is refused: " + bad);

            // Release files: this repository in its own spelling and a plain tag.
            string json = "\"browser_download_url\":\"https://github.com/Baldissera88/TrackVice/releases/download/v2.2.0/TrackVice.msi\"";
            T.Check(GitHubFiles.Assets(json, AppUpdate.Repo, new string[] { "TrackVice.msi" }).Count == 1, "night: a normal release asset is found");
            foreach (string tag in new string[] { "v..220", "..", "v2%2F", "v2 x", "-v2" })
                T.Check(GitHubFiles.Assets(json.Replace("v2.2.0", tag), AppUpdate.Repo, new string[] { "TrackVice.msi" }).Count == 0, "night: a release asset under tag " + tag + " is refused");
            T.Check(GitHubFiles.Assets(json.Replace("Baldissera88/TrackVice", "baldissera88/trackvice"), AppUpdate.Repo, new string[] { "TrackVice.msi" }).Count == 0, "night: another spelling of the repository is refused");
            T.Check(!GitHubFiles.AllowedUrl("https://-1e309x.githubusercontent.com/a"), "night: a host that is not a DNS name is not GitHub");
            T.Check(GitHubFiles.AllowedUrl("https://objects.githubusercontent.com/github-production-release-asset/1"), "night: GitHub's storage is still allowed");

            // An import preview never shows a token, also of a link written without "?".
            T.Check(CustomerRules.Where("https://contoso.blob.core.windows.net/tvsv=2022-11-02&sp=rl&sig=SECRETSIG0123456789%3D").IndexOf("SECRETSIG", StringComparison.Ordinal) < 0, "night: Where hides a token after a missing ?");
            T.Check(CustomerRules.Where("\\\\fs01\\trackvice1-02&sp=rl&sig=SECRETSIG0123456789%3D").IndexOf("SECRETSIG", StringComparison.Ordinal) < 0, "night: Where hides a token in a share path");
            T.Eq("\\\\fs01\\TrackVice$\\Uploads", CustomerRules.Where("\\\\fs01\\TrackVice$\\Uploads"), "night: a plain share path is shown as it is");

            // The attributes of a CMTrace line are masked as well; a clean line keeps its exact text.
            string line = "<![LOG[Install]LOG]!><time=\"11:58:48.000-060\" date=\"11-28-2026\" component=\"AppEnforce\" context=\"AccountKey=SECRETKEY0123456789abcdef==\" type=\"1\" thread=\"4\" file=\"\">";
            string m = Secrets.Mask(line);
            T.Check(m.IndexOf("SECRETKEY", StringComparison.Ordinal) < 0 && m.StartsWith("<![LOG[Install]LOG]!><time=", StringComparison.Ordinal), "night: a secret in a CMTrace attribute is masked: " + m);
            string clean = "<![LOG[Install]LOG]!><time=\"11:58:48.000-060\" date=\"11-28-2026\" component=\"AppEnforce\" context=\"NT AUTHORITY\\SYSTEM\" type=\"1\" thread=\"4\" file=\"\">";
            T.Check(ReferenceEquals(clean, Secrets.Mask(clean)) || Secrets.Mask(clean) == clean, "night: a clean CMTrace line is unchanged");
        }
    }
}
