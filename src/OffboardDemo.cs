namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Text;
    using System.Text.RegularExpressions;

    // Made-up answers of Microsoft Graph, Azure Resource Manager and Azure Storage for Remove everything: the dry run of
    // the demo, the screenshots and the tests. What a call deletes is gone from the next answer, so running twice finds
    // nothing left to do.
    public sealed class DemoOffboardWeb : IWeb
    {
        public const string SubOwn = DemoStorageWeb.Sub, SubCustomer = "2e8b4d17-6a3c-4f95-8b02-c1d7e9f4a365";
        public const string ScriptId = "5e9b1c3d-7a2f-4b86-9d0e-3f4a5b6c7d8e", OtherScriptId = "0c4f2a6e-91d3-4b7a-8e25-6f1d3b9a7c40";
        public const string RemediationId = "a7c3e1f9-4b2d-4c86-9e0a-1d5f3b7c9e21", GroupId = "9d4e2b71-3c5a-4f86-b0e1-7a2c4d6f8b13", OtherGroupId = "3f8a1c6d-2b7e-4d95-a0c4-8e1f5b2d7a69";
        public const string HostedAccount = "contosotrackvice", CustomerAccount = "fabrikamtrackvice";

        readonly IWeb inner = new DemoStorageWeb(true);
        public readonly List<WebCall> Calls = new List<WebCall>();
        public readonly HashSet<string> Deleted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public bool Unassigned;
        public string TenantId = "4a7d2c91-6e3b-4f58-8d1a-0b9c5e2f7a34", TenantDomain = "fabrikam.onmicrosoft.com";
        // The script has the name of 2.8.1, TrackVice agent · Fabrikam, instead of the old one.
        public bool CustomerName;
        public int Members = 37;
        // The name of the group in Entra ID: Set up a customer may have given it another name than the fixed one.
        public string GroupDisplay = AddCustomerRun.GroupName;
        // The group was made by someone else (no TrackVice marks), or something else is assigned to it.
        public bool ForeignGroup, GroupUsedElsewhere;
        // The resource group of the customer's account also holds a key vault; the Hosted account a container backups.
        public bool GroupHasOthers = true, HostedHasForeign = true, CustomerHasForeign;
        // The resource group of the customer's account: rg-trackvice, or a CAF name such as rg-trackvice-fabrikam-weu.
        public string CustomerGroup = "rg-trackvice";
        // The resource group carries the tag createdBy TrackVice, as one Set up a customer makes does.
        public bool GroupTagged = true;
        // The name of the platform script when Set up a customer chose one.
        public string ScriptTitle = "";

        string GroupFor(string sub)
        {
            return sub == SubCustomer ? CustomerGroup : "rg-trackvice";
        }
        // Answers a call before the rest when it returns a reply; for failures in tests.
        public Func<WebCall, WebReply> Fault;
        readonly Dictionary<string, List<AccessPolicy>> acl = new Dictionary<string, List<AccessPolicy>>(StringComparer.OrdinalIgnoreCase);

        public DemoOffboardWeb()
        {
            Policies(CustomerAccount, Arm.Sessions, "upload-2", "cw", "viewer-2", "rl");
            Policies(CustomerAccount, Arm.AgentFiles, "agent-read-2", "r", "agent-publish-2", "cw");
            Policies(CustomerAccount, LiveViewContract.LiveContainer, LiveViewContract.Up + "-1", "cw", LiveViewContract.Dev + "-3", "r", LiveViewContract.CustA + "-1", "rl");
            Policies(CustomerAccount, LiveViewContract.WebContainer, LiveViewContract.Page + "-1", "r");
            Policies(HostedAccount, Arm.AgentFiles, "agent-read", "r", "agent-publish", "cw");
            Policies(HostedAccount, "tv-contoso", "upload", "cw", "viewer", "rl");
            Policies(HostedAccount, "tv-woodgrove-bank", "upload-3", "cw", "viewer-3", "rl", "backup-reader", "rl");
            Policies(HostedAccount, "backups", "nightly", "cw");
        }

        void Policies(string account, string container, params string[] pairs)
        {
            List<AccessPolicy> l = new List<AccessPolicy>();
            for (int i = 0; i + 1 < pairs.Length; i += 2)
            {
                AccessPolicy p = new AccessPolicy();
                p.Id = pairs[i];
                p.Permission = pairs[i + 1];
                p.Start = "2026-11-16T08:45:00Z";
                p.Expiry = "2028-11-15T09:00:00Z";
                l.Add(p);
            }
            acl[account + "/" + container] = l;
        }

        // Containers with their blobs and bytes.
        string[][] Containers(string account)
        {
            if (account == HostedAccount)
            {
                List<string[]> l = new List<string[]>();
                l.Add(new string[] { Arm.AgentFiles, "4", "26214400" });
                l.Add(new string[] { "tv-contoso", "1840", "641728512" });
                l.Add(new string[] { "tv-woodgrove-bank", "220", "78643200" });
                if (HostedHasForeign) l.Add(new string[] { "backups", "12", "3328599654" });
                return l.ToArray();
            }
            List<string[]> c = new List<string[]>();
            c.Add(new string[] { Arm.Sessions, "2310", "1503238553" });
            c.Add(new string[] { Arm.AgentFiles, "3", "18874368" });
            c.Add(new string[] { LiveViewContract.LiveContainer, "40", "2097152" });
            c.Add(new string[] { LiveViewContract.WebContainer, "1", "184320" });
            if (CustomerHasForeign) c.Add(new string[] { "invoices", "88", "52428800" });
            return c.ToArray();
        }

        string AccountId(string sub, string name)
        {
            return "/subscriptions/" + sub + "/resourceGroups/" + GroupFor(sub) + "/providers/Microsoft.Storage/storageAccounts/" + name;
        }

        string Account(string sub, string name)
        {
            return "{\"id\":\"" + AccountId(sub, name) + "\",\"name\":\"" + name + "\",\"location\":\"westeurope\",\"kind\":\"StorageV2\",\"tags\":{\"createdBy\":\"TrackVice\"},\"properties\":{\"provisioningState\":\"Succeeded\",\"allowSharedKeyAccess\":true,\"primaryEndpoints\":{\"blob\":\"https://" + name + ".blob.core.windows.net/\"}}}";
        }

        static WebReply Json(string s) { return new WebReply(200, s); }

        static string Values(IEnumerable<string> items)
        {
            return "{\"value\":[" + string.Join(",", new List<string>(items).ToArray()) + "]}";
        }

        static string B64(string s)
        {
            return Convert.ToBase64String(Encoding.UTF8.GetBytes(s));
        }

        string GroupJson()
        {
            string desc = ForeignGroup ? "Autopilot devices of the Copenhagen office." : OffboardIntune.GroupMarkDescription;
            string nick = ForeignGroup ? "autopilot-cph" : OffboardIntune.GroupMarkNickname;
            return "{\"id\":\"" + GroupId + "\",\"displayName\":" + SetupJson.Write(GroupDisplay) + ",\"description\":\"" + desc + "\",\"mailNickname\":\"" + nick + "\",\"membershipRule\":" + SetupJson.Write(AddCustomerRun.GroupRule) + ",\"groupTypes\":[\"DynamicMembership\"]}";
        }

        public WebReply Send(WebCall c)
        {
            Calls.Add(c);
            if (Fault != null)
            {
                WebReply f = Fault(c);
                if (f != null) return f;
            }
            string u = c.Url ?? "";
            if (u.StartsWith("https://graph.microsoft.com/", StringComparison.OrdinalIgnoreCase)) return Graph(c, u);
            if (u.StartsWith(Arm.Base + "/", StringComparison.OrdinalIgnoreCase) && !u.Contains("/oauth2/")) { WebReply a = Azure(c, u); if (a != null) return a; }
            Match m = Regex.Match(u, "^https://([a-z0-9]+)\\.blob\\.core\\.windows\\.net/([a-z0-9-]+)(/[^?]*)?(\\?.*)?$");
            if (m.Success && (m.Groups[1].Value == HostedAccount || m.Groups[1].Value == CustomerAccount)) return Blob(c, m.Groups[1].Value, m.Groups[2].Value, m.Groups[3].Value, m.Groups[4].Value);
            return inner.Send(c);
        }

        // ---------- Graph ----------

        WebReply Graph(WebCall c, string u)
        {
            string scripts = IntuneScripts.ScriptsUrl, rems = IntuneStatusReader.ScriptsUrl;
            if (c.Method == "DELETE")
            {
                string id = u.Substring(u.LastIndexOf('/') + 1);
                if (Deleted.Contains(id)) return new WebReply(404, "{\"error\":{\"code\":\"ResourceNotFound\",\"message\":\"Not found.\"}}");
                Deleted.Add(id);
                return new WebReply(204, "");
            }
            if (u.StartsWith(OffboardIntune.OrganizationUrl.Substring(0, OffboardIntune.OrganizationUrl.IndexOf('?'))))
                return Json("{\"value\":[{\"id\":\"" + TenantId + "\",\"verifiedDomains\":[{\"name\":\"" + TenantDomain + "\"},{\"name\":\"fabrikam.com\"}]}]}");
            if (c.Method == "POST" && u.EndsWith("/assign")) { Unassigned = true; return new WebReply(204, ""); }
            if (u.StartsWith(scripts + "?"))
            {
                List<string> l = new List<string>();
                bool expand = u.Contains("expand=assignments");
                if (!Deleted.Contains(ScriptId))
                    l.Add("{\"id\":\"" + ScriptId + "\",\"displayName\":" + SetupJson.Write(ScriptTitle.Length > 0 ? ScriptTitle : CustomerName ? ScriptNames.Name("Fabrikam") : AddCustomerRun.ScriptName) + ",\"description\":" + SetupJson.Write(IntuneScripts.Description) + ",\"fileName\":\"Install-TrackViceAgent-Fabrikam.ps1\"" + (expand ? ",\"assignments\":[" + (Unassigned ? "" : "{\"target\":{\"@odata.type\":\"#microsoft.graph.groupAssignmentTarget\",\"groupId\":\"" + GroupId + "\"}}") + "]" : "") + "}");
                l.Add("{\"id\":\"" + OtherScriptId + "\",\"displayName\":\"Set wallpaper\",\"description\":\"\",\"fileName\":\"Set-Wallpaper.ps1\"" + (expand ? ",\"assignments\":[{\"target\":{\"@odata.type\":\"#microsoft.graph.groupAssignmentTarget\",\"groupId\":\"" + (GroupUsedElsewhere ? GroupId : OtherGroupId) + "\"}}]" : "") + "}");
                return Json(Values(l));
            }
            if (u.StartsWith(scripts + "/" + ScriptId + "/assignments"))
                return Json(Values(Unassigned || Deleted.Contains(ScriptId) ? new string[0] : new string[] { "{\"id\":\"a1\",\"target\":{\"@odata.type\":\"#microsoft.graph.groupAssignmentTarget\",\"groupId\":\"" + GroupId + "\"}}", "{\"id\":\"a2\",\"target\":{\"@odata.type\":\"#microsoft.graph.exclusionGroupAssignmentTarget\",\"groupId\":\"" + OtherGroupId + "\"}}" }));
            if (u.StartsWith(rems + "?"))
            {
                bool expand = u.Contains("expand=assignments");
                if (Deleted.Contains(RemediationId)) return Json(Values(new string[0]));
                return Json(Values(new string[] { "{\"id\":\"" + RemediationId + "\",\"displayName\":\"" + StatusScript.Name + "\"" + (expand ? ",\"assignments\":[{\"target\":{\"@odata.type\":\"#microsoft.graph.groupAssignmentTarget\",\"groupId\":\"" + GroupId + "\"}}]" : "") + "}" }));
            }
            if (u.StartsWith(rems + "/" + RemediationId))
                return Deleted.Contains(RemediationId) ? new WebReply(404, "") : Json("{\"id\":\"" + RemediationId + "\",\"displayName\":\"" + StatusScript.Name + "\",\"detectionScriptContent\":\"" + B64(StatusScript.Text) + "\",\"remediationScriptContent\":\"\"}");
            if (u.StartsWith(IntuneSetup.GroupsUrl + "?$filter="))
            {
                bool named = Uri.UnescapeDataString(u).IndexOf("'" + GroupDisplay.Replace("'", "''") + "'", StringComparison.OrdinalIgnoreCase) >= 0;
                return Json(Values(Deleted.Contains(GroupId) || !named ? new string[0] : new string[] { GroupJson() }));
            }
            if (u.StartsWith(IntuneSetup.GroupsUrl + "/" + GroupId + "/members"))
            {
                List<string> l = new List<string>();
                for (int i = 0; i < Members; i++) l.Add("{\"id\":\"" + i.ToString("x8", CultureInfo.InvariantCulture) + "-0000-4000-8000-000000000000\"}");
                return Json(Values(l));
            }
            if (u.StartsWith(IntuneSetup.GroupsUrl + "/" + GroupId)) return Deleted.Contains(GroupId) ? new WebReply(404, "") : Json(GroupJson());
            if (u.StartsWith(IntuneSetup.GroupsUrl + "/" + OtherGroupId)) return Json("{\"id\":\"" + OtherGroupId + "\",\"displayName\":\"Kiosk devices\"}");
            if (u.Contains("$expand=assignments")) return Json(Values(new string[0]));
            return inner.Send(c);
        }

        // ---------- Azure Resource Manager ----------

        WebReply Azure(WebCall c, string u)
        {
            string path = u.Substring(Arm.Base.Length);
            int q = path.IndexOf('?');
            string p = q >= 0 ? path.Substring(0, q) : path;
            if (p == "/subscriptions")
                return Json("{\"value\":[{\"subscriptionId\":\"" + SubOwn + "\",\"displayName\":\"Contoso Production\",\"state\":\"Enabled\"},{\"subscriptionId\":\"" + SubCustomer + "\",\"displayName\":\"Fabrikam IT\",\"state\":\"Enabled\"}]}");
            Match m = Regex.Match(p, "^/subscriptions/([^/]+)/providers/Microsoft\\.Storage/storageAccounts$", RegexOptions.IgnoreCase);
            if (m.Success)
            {
                string sub = m.Groups[1].Value;
                string name = sub == SubOwn ? HostedAccount : sub == SubCustomer ? CustomerAccount : null;
                return Json(Values(name == null || Deleted.Contains(name) ? new string[0] : new string[] { Account(sub, name) }));
            }
            m = Regex.Match(p, "^/subscriptions/([^/]+)/resourceGroups/([^/]+)(/resources)?$", RegexOptions.IgnoreCase);
            if (m.Success && !string.Equals(m.Groups[2].Value, GroupFor(m.Groups[1].Value), StringComparison.OrdinalIgnoreCase)) return new WebReply(404, "{\"error\":{\"code\":\"ResourceGroupNotFound\"}}");
            if (m.Success)
            {
                string sub = m.Groups[1].Value;
                string acct = sub == SubOwn ? HostedAccount : CustomerAccount;
                if (Deleted.Contains("rg/" + sub)) return new WebReply(404, "{\"error\":{\"code\":\"ResourceGroupNotFound\"}}");
                if (c.Method == "DELETE") { Deleted.Add("rg/" + sub); Deleted.Add(acct); return new WebReply(202, ""); }
                if (m.Groups[3].Value.Length == 0) return Json("{\"name\":\"" + GroupFor(sub) + "\",\"location\":\"westeurope\"" + (GroupTagged ? ",\"tags\":{\"createdBy\":\"TrackVice\"}" : "") + "}");
                List<string> l = new List<string>();
                if (!Deleted.Contains(acct)) l.Add("{\"id\":\"" + AccountId(sub, acct) + "\",\"name\":\"" + acct + "\",\"type\":\"Microsoft.Storage/storageAccounts\"}");
                if (sub == SubCustomer && GroupHasOthers) l.Add("{\"id\":\"/subscriptions/" + sub + "/resourceGroups/" + GroupFor(sub) + "/providers/Microsoft.KeyVault/vaults/kv-fabrikam-ops\",\"name\":\"kv-fabrikam-ops\",\"type\":\"Microsoft.KeyVault/vaults\"}");
                return Json(Values(l));
            }
            m = Regex.Match(p, "^/subscriptions/([^/]+)/resourceGroups/([^/]+)/providers/Microsoft\\.Storage/storageAccounts/([a-z0-9]+)(/.*)?$", RegexOptions.IgnoreCase);
            if (!m.Success) return null;
            if (!string.Equals(m.Groups[2].Value, GroupFor(m.Groups[1].Value), StringComparison.OrdinalIgnoreCase)) return new WebReply(404, "{\"error\":{\"code\":\"ResourceNotFound\"}}");
            string an = m.Groups[3].Value.ToLowerInvariant(), rest = m.Groups[4].Value;
            if (Deleted.Contains(an)) return new WebReply(404, "{\"error\":{\"code\":\"ResourceNotFound\",\"message\":\"The storage account was not found.\"}}");
            if (rest.Length == 0)
            {
                if (c.Method == "DELETE") { Deleted.Add(an); return new WebReply(200, ""); }
                return Json(Account(m.Groups[1].Value, an));
            }
            if (rest == "/listKeys") return Json("{\"keys\":[{\"keyName\":\"key1\",\"value\":\"" + B64("made-up key for the TrackVice demo, not a real one") + "\",\"permissions\":\"FULL\"}]}");
            if (rest == "/blobServices/default/containers")
            {
                List<string> l = new List<string>();
                foreach (string[] x in Containers(an)) if (!Deleted.Contains(an + "/" + x[0])) l.Add("{\"name\":\"" + x[0] + "\"}");
                return Json(Values(l));
            }
            if (rest == "/fileServices/default/shares" || rest == "/queueServices/default/queues" || rest == "/tableServices/default/tables") return Json(Values(new string[0]));
            return null;
        }

        // ---------- Blob service ----------

        WebReply Blob(WebCall c, string account, string container, string blob, string query)
        {
            string key = account + "/" + container;
            if (Deleted.Contains(account) || Deleted.Contains(key)) return new WebReply(404, "");
            if (query.Contains("comp=acl"))
            {
                List<AccessPolicy> have;
                if (!acl.TryGetValue(key, out have)) have = new List<AccessPolicy>();
                if (c.Method == "PUT")
                {
                    acl[key] = c.Body == null ? new List<AccessPolicy>() : ContainerAcl.Parse(Encoding.UTF8.GetString(c.Body));
                    return new WebReply(200, "");
                }
                WebReply r = new WebReply(200, ContainerAcl.Xml(have));
                r.Headers["Last-Modified"] = "Mon, 16 Nov 2026 08:45:00 GMT";
                return r;
            }
            if (query.Contains("comp=list"))
            {
                foreach (string[] x in Containers(account))
                {
                    if (x[0] != container) continue;
                    int n = int.Parse(x[1], CultureInfo.InvariantCulture);
                    long bytes = long.Parse(x[2], CultureInfo.InvariantCulture);
                    StringBuilder b = new StringBuilder("<?xml version=\"1.0\" encoding=\"utf-8\"?><EnumerationResults><Blobs>");
                    for (int i = 0; i < n; i++) b.Append("<Blob><Name>b").Append(i).Append("</Name><Properties><Content-Length>").Append(i == 0 ? bytes - (bytes / n) * (n - 1) : bytes / n).Append("</Content-Length></Properties></Blob>");
                    return Json(b.Append("</Blobs><NextMarker /></EnumerationResults>").ToString());
                }
                return new WebReply(404, "");
            }
            if (query.Contains("comp=metadata")) return new WebReply(200, "");
            if (query.Contains("restype=container") && c.Method == "DELETE")
            {
                Deleted.Add(key);
                return new WebReply(202, "");
            }
            if (c.Method == "PUT") return new WebReply(201, "");
            if (c.Method == "DELETE") return new WebReply(202, "");
            return new WebReply(404, "");
        }
    }

    // A Key Vault in memory that also deletes, for the dry run.
    public sealed class DemoOffboardVault : IVaultHttp
    {
        public readonly MemoryVault Vault = new MemoryVault();

        public WebReply Send(string method, string url, string token, string json)
        {
            if (method == "DELETE")
            {
                Uri u = new Uri(url);
                string name = Uri.UnescapeDataString(u.AbsolutePath.Substring("/secrets/".Length));
                if (!Vault.Secrets.Remove(name)) return new WebReply(404, "{\"error\":{\"code\":\"SecretNotFound\"}}");
                return new WebReply(200, "{}");
            }
            return Vault.Send(method, url, token, json);
        }
    }

    // The made-up customer Fabrikam with its own storage, Intune, a site and a Key Vault, as the dry run reads it.
    public static class OffboardDemo
    {
        public const string Customer = "Fabrikam";

        public static OffboardContext Context(DemoOffboardWeb web, CustomerBook book, MemorySecrets secrets, MemorySettingStore settings, MemorySmsSite site, IUpdateKeyStore keys)
        {
            Customer c = book.Find(Customer);
            if (c == null)
            {
                c = new Customer();
                c.Name = Customer;
                book.Add(c);
            }
            c = c.Copy();
            c.Tenant = "fabrikam.onmicrosoft.com";
            c.AgentLocation = "https://" + DemoOffboardWeb.CustomerAccount + ".blob.core.windows.net/trackvice?si=viewer-2&sv=2022-11-02&sr=c&sig=demo";
            c.SccmServer = "CM01.fabrikam.com";
            c.SccmSite = "FAB";
            c.Live = LiveViewConfig.New("Fabrikam");
            c.Live.On = true;
            book.Update(Customer, c);
            CustomerCode code = new CustomerCode();
            code.Name = Customer;
            code.Upload = "https://" + DemoOffboardWeb.CustomerAccount + ".blob.core.windows.net/trackvice?si=upload-2&sv=2022-11-02&sr=c&sig=demo";
            code.Agent = "https://" + DemoOffboardWeb.CustomerAccount + ".blob.core.windows.net/trackvice-agent?si=agent-read-2&sv=2022-11-02&sr=c&sig=demo";
            bool created;
            using (System.Security.Cryptography.RSACryptoServiceProvider k = UpdateKeys.LoadOrCreate(keys, out created)) code.Key = UpdateKeys.PublicKey(k);
            CustomerCodes.Save(secrets, Customer, code.ToString());
            secrets.Save(UpdateLocations.PublishSecret(Customer), "https://" + DemoOffboardWeb.CustomerAccount + ".blob.core.windows.net/trackvice-agent?si=agent-publish-2&sig=demo");
            secrets.Save(LiveViewLinks.SecretName(Customer), "{}");
            settings.Set(SavedSignIns.Token + Customer, "demo");
            settings.Set("GraphAccount|" + Customer, "ada@fabrikam.com");
            // The steps TrackVice adds, in one task sequence of the site.
            TsAgentSetup ts = new TsAgentSetup(site, new MemoryFiles(), new MemoryCopies(), "2.8.1", delegate { return true; });
            try { ts.AddSteps("P0100231", "Windows 11 24H2 Standard", "P0100412", TsAgentTarget.ForCode(Customer, code.ToString())); }
            catch (Exception) { }
            OffboardContext x = new OffboardContext();
            x.Customer = book.Find(Customer);
            x.Book = book;
            x.Secrets = secrets;
            x.Settings = settings;
            x.Web = web;
            x.Way = new CustomerWay();
            x.Way.Customer = Customer;
            x.Way.Intune = true;
            x.Way.ScriptId = DemoOffboardWeb.ScriptId;
            x.Way.Ts = true;
            x.Way.TsServer = c.SccmServer;
            x.Site = site;
            x.SiteDelete = new MemoryPackageDelete(site);
            x.Copies = new MemoryCopies();
            x.UpdateKey = delegate { bool made; return UpdateKeys.LoadOrCreate(keys, out made); };
            return x;
        }

        public static MemorySmsSite Site()
        {
            MemorySmsSite s = MemorySmsSite.Demo(true, "\\\\cm01.fabrikam.com\\Sources$\\TrackVice\\Agent");
            s.Title = "site FAB on CM01.fabrikam.com";
            return s;
        }

        // Signed in everywhere: Graph, Azure and the Key Vault, with made-up tokens.
        public static void SignedIn(OffboardContext x, DemoOffboardVault vault)
        {
            SignIn(x, OffboardNeed.Intune);
            SignIn(x, OffboardNeed.Azure);
            if (vault != null)
            {
                UseVault(x, vault);
                SignIn(x, OffboardNeed.Vault);
            }
        }

        // The Key Vault of Settings > Customers with the customer's secret in it, not signed in yet.
        public static void UseVault(OffboardContext x, DemoOffboardVault vault)
        {
            string p;
            x.Vault = VaultAddress.Parse("fabrikam-vault", out p);
            vault.Vault.Host = x.Vault.Host;
            vault.Vault.Add(VaultCustomers.SecretName(Customer), Customer, "{}", new DateTime(2026, 11, 12, 13, 5, 0, DateTimeKind.Utc));
            x.VaultHttp = vault;
        }

        static string TenantOf(OffboardContext x)
        {
            DemoOffboardWeb w = x.Web as DemoOffboardWeb;
            return w != null ? w.TenantId : "4a7d2c91-6e3b-4f58-8d1a-0b9c5e2f7a34";
        }

        // A made-up token that names its tenant as a real one does (the claim tid), unsigned.
        public static string Token(string tenantId)
        {
            string body = "{\"tid\":\"" + tenantId + "\",\"demo\":true}";
            return "eyJhbGciOiJub25lIn0." + Convert.ToBase64String(Encoding.UTF8.GetBytes(body)).TrimEnd('=').Replace('+', '-').Replace('/', '_') + ".";
        }

        // One sign-in, with a made-up token.
        public static void SignIn(OffboardContext x, OffboardNeed need)
        {
            switch (need)
            {
                case OffboardNeed.Intune:
                    string g = Token(TenantOf(x));
                    x.Graph = delegate { return g; };
                    x.GraphUsage = x.Graph;
                    break;
                case OffboardNeed.Azure:
                    string a = Token(TenantOf(x));
                    x.AzureToken = delegate { return a; };
                    Arm arm = new Arm(x.Web, x.AzureToken);
                    arm.Pause = delegate { };
                    x.Azure = arm;
                    break;
                case OffboardNeed.Vault:
                    if (x.Vault != null) x.VaultToken = delegate { return "demo-vault-token"; };
                    break;
            }
        }
    }
}
