namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Security.Cryptography;

    // What the plan of one customer may use. A sign-in or site that is null is not there: its part of the plan says what
    // to do instead.
    public sealed class OffboardContext
    {
        public Customer Customer;
        public CustomerBook Book;
        public ISecretStore Secrets;
        public ISettingStore Settings;
        public IWeb Web;
        public CustomerWay Way;
        // Hosted storage, and Hosted storage with its account key (throws when the key needs a sign-in that is not there).
        public OwnStorage Own;
        public Func<OwnStorage> OwnKeyed;
        // Microsoft Graph in the customer's tenant, and a token that may also read profiles and apps.
        public Func<string> Graph, GraphUsage;
        // Azure Resource Manager in the customer's tenant, and its token, so each step checks the tenant of the sign-in.
        public Arm Azure;
        public Func<string> AzureToken;
        // The Azure token of Hosted storage (your own Azure), when signed in.
        public Func<string> OwnToken;
        public ISmsSite Site;
        public ISmsPackageDelete SiteDelete;
        public ITsCopies Copies;
        public string SiteProblem;
        public Func<RSACryptoServiceProvider> UpdateKey;
        // The Key Vault of Settings > Customers, when one is set, and its sign-in when it is there.
        public VaultTarget Vault;
        public IVaultHttp VaultHttp;
        public Func<string> VaultToken;
        // Whose sign-in each part needs, for the page: an account or tenant. Empty: read from the customer.
        public string OwnWho = "", AzureWho = "", GraphWho = "", VaultWho = "";
        // The Configuration Manager site was not tried, because its server was not confirmed: a connection is missing.
        public bool SiteNotConfirmed;
        // What only the window can forget: the customer list of ways, names and reference files.
        public Action<string> ForgetExtra;
        public Func<DateTime> Now = delegate { return DateTime.UtcNow; };
    }

    // Reads everything TrackVice made for one customer and makes the plan. Reading changes nothing.
    public static class OffboardCustomer
    {
        public const int OrderVault = 80, OrderForget = 90;

        // The storage of the customer: Hosted storage (container), the customer's own account, or another place.
        public static string Container(OffboardContext x, out bool oldLinks)
        {
            string upload = UploadOf(x);
            string c = CustomerAccess.ContainerOf(x.Own, upload) ?? CustomerAccess.ContainerOf(x.Own, x.Customer.AgentLocation);
            oldLinks = c != null && !CustomerAccess.UsesPolicy(upload ?? x.Customer.AgentLocation);
            return c;
        }

        static string UploadOf(OffboardContext x)
        {
            string code = CustomerCodes.Load(x.Secrets, x.Customer.Name);
            try { if (code != null) return CustomerCode.Parse(code).Upload; }
            catch (Exception) { }
            return null;
        }

        // The names Set up a customer chose for the customer, or an empty set.
        static CustomerNames NamesOf(OffboardContext x)
        {
            return x.Customer != null && x.Customer.Names != null ? x.Customer.Names : new CustomerNames();
        }

        static string Named(string s)
        {
            return string.IsNullOrEmpty(s) || s.Trim().Length == 0 ? null : s.Trim();
        }

        public static string Account(OffboardContext x)
        {
            // The account recorded for the customer first, unless it is Hosted storage itself.
            string named = Named(NamesOf(x).StorageAccount);
            if (named != null && (x.Own == null || !string.Equals(named, x.Own.Account, StringComparison.OrdinalIgnoreCase))) return named.ToLowerInvariant();
            string code = CustomerCodes.Load(x.Secrets, x.Customer.Name);
            string a = code != null ? CustomerStorageRenewal.AccountOf(code, x.Own) : null;
            if (a != null) return a;
            // Without a code: the viewer link to the container trackvice of an account that is not Hosted storage.
            string v = StorageFinder.AccountOf(x.Customer.AgentLocation);
            Uri u;
            if (v != null && (x.Own == null || !string.Equals(v, x.Own.Account, StringComparison.OrdinalIgnoreCase))
                && Uri.TryCreate(x.Customer.AgentLocation, UriKind.Absolute, out u) && u.AbsolutePath.Trim('/') == Arm.Sessions) return v;
            return null;
        }

        // Whose sign-in: what the window gave, else the account kept for the customer, else its tenant.
        public static string Who(OffboardContext x, OffboardNeed need)
        {
            Customer c = x.Customer;
            string tenant = c != null && !Customer.Blank(c.Tenant) ? c.Tenant : "";
            switch (need)
            {
                case OffboardNeed.Azure:
                    return First(x.AzureWho, tenant);
                case OffboardNeed.Intune:
                    string kept = x.Settings != null && c != null ? x.Settings.Get("GraphAccount|" + c.Name.Trim()) : null;
                    return First(x.GraphWho, kept, tenant);
                case OffboardNeed.Vault:
                    string va = x.Settings != null ? x.Settings.Get("VaultAccount") : null;
                    return First(x.VaultWho, va, x.Vault != null ? x.Vault.Display : "");
                case OffboardNeed.Sccm:
                    return c != null && !Customer.Blank(c.SccmServer) ? c.SccmServer : x.Way != null ? x.Way.TsServer : "";
                default: return "";
            }
        }

        // Hosted storage: the account kept from a sign-in, its tenant, or the storage account.
        public static string OwnWho(OffboardContext x)
        {
            return First(x.OwnWho, x.Own != null ? x.Own.Tenant : "", x.Own != null ? x.Own.Account : "");
        }

        static string First(params string[] l)
        {
            foreach (string s in l) if (!string.IsNullOrEmpty(s) && s.Trim().Length > 0) return s.Trim();
            return "";
        }

        static void Uses(List<OffboardItem> l, OffboardNeed need, string who)
        {
            foreach (OffboardItem i in l) if (i.Offered && i.Need == OffboardNeed.None) i.Uses(need, who, false);
        }

        public static OffboardPlan Build(OffboardContext x)
        {
            OffboardPlan p = new OffboardPlan();
            p.Name = x.Customer.Name;
            p.ReadUtc = x.Now();
            Storage(x, p);
            Intune(x, p);
            // Each sign-in is checked before every step that uses it, against the tenant it was read in.
            string cn = x.Customer.Name, ct = x.Customer.Tenant;
            if (x.Graph != null) p.Tenants[OffboardNeed.Intune] = OffboardTenant.Of("Intune", x.Graph, true, cn, ct);
            bool old;
            if (Container(x, out old) != null) { if (x.OwnToken != null) p.Tenants[OffboardNeed.Azure] = OffboardTenant.Of("Azure", x.OwnToken, false, cn, ct); }
            else if (x.Azure != null && x.AzureToken != null) p.Tenants[OffboardNeed.Azure] = OffboardTenant.Of("Azure", x.AzureToken, true, cn, ct);
            Sccm(x, p);
            ThisPc(x, p);
            return p;
        }

        static void Guard(OffboardPlan p, OffboardArea area, string what, Action read)
        {
            try { read(); }
            catch (Exception ex)
            {
                string m = Secrets.Mask(LaunchGuard.Hide(ex.Message) ?? ex.Message);
                p.Add(OffboardItem.Hand(area, area == OffboardArea.Intune ? 20 : area == OffboardArea.Sccm ? 30 : 10, "read-" + area, what + " could not be read", m.TrimEnd('.') + ". Read again, or remove it by hand"));
                p.Notes.Add(what + " could not be read: " + m);
            }
        }

        static void Storage(OffboardContext x, OffboardPlan p)
        {
            string name = x.Customer.Name;
            bool oldLinks;
            string container = Container(x, out oldLinks);
            if (container != null)
            {
                Guard(p, OffboardArea.Storage, "Hosted storage", delegate
                {
                    // The account key when it is kept, or read for this removal with the Azure sign-in.
                    string who = OwnWho(x);
                    bool keyKept = x.Own != null && x.Own.KeyKept;
                    OwnStorage withKey = null;
                    bool missing = false;
                    if (keyKept) withKey = x.Own;
                    else if (x.OwnKeyed == null) missing = true;
                    else
                    {
                        try { withKey = x.OwnKeyed(); }
                        catch (Exception ex)
                        {
                            if (!OffboardSignIn.IsSignInError(ex)) throw;
                            missing = true;
                        }
                    }
                    string w = who;
                    Func<OwnStorage> keyed = x.OwnKeyed ?? delegate { if (x.Own != null && x.Own.KeyKept) return x.Own; throw OffboardSignIn.Missing(OffboardNeed.Azure, w); };
                    List<OffboardItem> l = OffboardStorage.PlanHosted(x.Web, x.Own, withKey, container, oldLinks, name, keyed, x.Now);
                    if (!keyKept) foreach (OffboardItem i in l) if (i.Offered) i.Uses(OffboardNeed.Azure, who, missing);
                    p.AddRange(l);
                    if (missing) p.Notes.Add("The account key of Hosted storage is not kept on this PC: sign in to Azure to read it for this removal. It is not kept.");
                });
                return;
            }
            string account = Account(x);
            if (account != null)
            {
                string who = Who(x, OffboardNeed.Azure);
                if (x.Azure == null)
                {
                    p.Add(OffboardItem.Wait(OffboardArea.Storage, 10, "storage-signin", "Stop every link of " + name + " in the storage account " + account,
                        "After the sign-in TrackVice reads " + account + " and shows its links, live view and data, each with its own switch", true, OffboardNeed.Azure, who));
                    return;
                }
                Guard(p, OffboardArea.Storage, "The storage account " + account, delegate
                {
                    List<OffboardItem> l = OffboardStorage.PlanCustomer(x.Azure, x.Web, account, name, x.Customer.Live, false, x.UpdateKey, x.Now, Named(NamesOf(x).ResourceGroup));
                    Uses(l, OffboardNeed.Azure, who);
                    p.AddRange(l);
                });
                return;
            }
            string where = Customer.Blank(x.Customer.AgentLocation) ? "" : CustomerRules.Where(x.Customer.AgentLocation);
            if (where.Length == 0) p.Add(OffboardItem.Gone(OffboardArea.Storage, 10, "storage", "Storage", name + " has no place for uploads"));
            else p.Add(OffboardItem.Hand(OffboardArea.Storage, 10, "storage", "Uploads to " + where, "TrackVice did not make this place, so it cannot stop its links. Delete the folder or change its access yourself"));
        }

        static void Intune(OffboardContext x, OffboardPlan p)
        {
            Customer c = x.Customer;
            string who = Who(x, OffboardNeed.Intune);
            if (x.Graph == null)
            {
                bool used = x.Way == null || x.Way.Intune || x.Way.ScriptId.Length > 0 || !Customer.Blank(c.Tenant);
                if (used) p.Add(OffboardItem.Wait(OffboardArea.Intune, 20, "intune-signin", "Remove what TrackVice added in Intune for " + c.Name,
                    "After the sign-in TrackVice reads the platform script, remediation and group it added, each with its own switch", true, OffboardNeed.Intune, who));
                return;
            }
            Guard(p, OffboardArea.Intune, "Intune", delegate
            {
                string tid = AddCustomerRun.TenantOf(x.Graph());
                OffboardIntune api = new OffboardIntune(x.Web, x.Graph, x.GraphUsage);
                OffboardIntune.TenantInfo org = api.Organization();
                string actual = org != null ? org.Id : tid;
                string tp = AddCustomerRun.TenantProblem(x.Book, c.Name, actual);
                if (tp != null)
                {
                    p.Add(OffboardItem.No(OffboardArea.Intune, 20, "intune-tenant", "Intune", tp));
                    return;
                }
                string wide = OffboardIntune.TenantRefusal(c, org, tid);
                if (wide == null)
                {
                    Customer other = AddCustomerRun.OtherInTenant(x.Book, c.Name, actual);
                    wide = other != null ? "The customer " + other.Name + " on this PC uses the same tenant, and with it the same group and any script with the old name " + ScriptNames.Legacy + ". Those stay" : OffboardIntune.SharedTenant(x.Book, c);
                }
                string saved = x.Way != null && x.Way.ScriptId.Length > 0 && (x.Way.ScriptTenant.Length == 0 || actual == null || string.Equals(x.Way.ScriptTenant, actual, StringComparison.OrdinalIgnoreCase)) ? x.Way.ScriptId : null;
                // The group recorded for the customer: by ID only in the tenant it was recorded for.
                CustomerNames names = NamesOf(x);
                string gid = Named(names.GroupId) != null && GraphClient.IsGuid(names.GroupId) ? names.GroupId.Trim() : x.Way != null && x.Way.IntuneGroupId.Length > 0 && (x.Way.ScriptTenant.Length == 0 || actual == null || string.Equals(x.Way.ScriptTenant, actual, StringComparison.OrdinalIgnoreCase)) ? x.Way.IntuneGroupId : null;
                string gname = Named(names.GroupName) ?? (x.Way != null && !x.Way.IntuneMyself && x.Way.IntuneGroup.Length > 0 ? x.Way.IntuneGroup : null);
                List<OffboardItem> l = api.Plan(c.Name, saved, wide, gid, gname, Named(names.ScriptTitle));
                Uses(l, OffboardNeed.Intune, who);
                p.AddRange(l);
            });
        }

        static void Sccm(OffboardContext x, OffboardPlan p)
        {
            Customer c = x.Customer;
            bool ts = x.Way != null && x.Way.Ts;
            if (Customer.Blank(c.SccmServer) && !ts && x.Site == null) return;
            if (x.Site == null && x.SiteNotConfirmed)
            {
                p.Add(OffboardItem.Wait(OffboardArea.Sccm, 30, "sccm-signin", "Remove the steps and package TrackVice added in Configuration Manager",
                    "TrackVice reaches the server with your Windows account once you confirm it. Then it reads the task sequences and the package, each with its own switch", true, OffboardNeed.Sccm, Who(x, OffboardNeed.Sccm)));
                return;
            }
            if (x.Site == null)
            {
                p.AddRange(OffboardSccm.Manual(!Customer.Blank(c.SccmServer) ? c.SccmServer : x.Way != null ? x.Way.TsServer : "", c.SccmSite, x.SiteProblem, x.Way != null ? x.Way.TsPackageId : null, x.Way != null ? x.Way.TsName : null));
                return;
            }
            Guard(p, OffboardArea.Sccm, "The site " + x.Site.Name, delegate
            {
                p.AddRange(OffboardSccm.Plan(x.Site, x.SiteDelete, x.Copies, delegate { return x.Now().ToLocalTime(); }));
            });
        }

        static void ThisPc(OffboardContext x, OffboardPlan p)
        {
            string name = x.Customer.Name;
            if (x.Vault != null)
            {
                string secret = VaultCustomers.SecretName(name);
                string vwho = Who(x, OffboardNeed.Vault);
                if (x.VaultToken == null)
                    p.Add(OffboardItem.Wait(OffboardArea.ThisPc, OrderVault, "vault", "Delete the secret " + secret + " in the Key Vault " + x.Vault.Display,
                        "After the sign-in TrackVice checks that the secret is there. " + OffboardVault.Why, false, OffboardNeed.Vault, vwho));
                else
                {
                    VaultSecret have = null;
                    string err = null;
                    try { have = new KeyVaultStore(x.VaultHttp, x.VaultToken, x.Vault).Get(secret); }
                    catch (Exception ex) { err = ex.Message; }
                    if (err != null) p.Add(OffboardItem.Hand(OffboardArea.ThisPc, OrderVault, "vault", "Secret " + secret + " in the Key Vault", err.TrimEnd('.') + ". Delete it in the Azure portal if you want it gone"));
                    else if (have == null) p.Add(OffboardItem.Gone(OffboardArea.ThisPc, OrderVault, "vault", "Secret " + secret + " in the Key Vault", "The vault " + x.Vault.Display + " has none"));
                    else
                    {
                        VaultTarget t = x.Vault;
                        IVaultHttp h = x.VaultHttp;
                        Func<string> tok = x.VaultToken;
                        OffboardItem d = OffboardItem.Do(OffboardArea.ThisPc, OrderVault, "vault", "Delete the secret " + secret + " in the Key Vault " + t.Display, OffboardVault.Why, false, delegate { return OffboardVault.Delete(h, tok, t, name); });
                        d.Deletes = true;
                        d.Uses(OffboardNeed.Vault, vwho, false);
                        p.Add(d);
                    }
                }
            }
            CustomerBook book = x.Book;
            ISecretStore sec = x.Secrets;
            ISettingStore set = x.Settings;
            Action<string> extra = x.ForgetExtra;
            OffboardItem f = OffboardItem.Do(OffboardArea.ThisPc, OrderForget, "forget", "Forget " + name + " on this PC",
                "The customer, its customer code, links, live view links, the write link of the agent files, kept Intune sign-in, names and reference. Done last, and only when every step above worked, so a retry still has what it needs.", true,
                delegate { return OffboardLocal.Forget(book, sec, set, name, extra); });
            f.AfterAll = true;
            p.Add(f);
        }
    }
}
