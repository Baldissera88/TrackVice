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
        // Azure Resource Manager in the customer's tenant.
        public Arm Azure;
        public ISmsSite Site;
        public ISmsPackageDelete SiteDelete;
        public ITsCopies Copies;
        public string SiteProblem;
        public Func<RSACryptoServiceProvider> UpdateKey;
        // The Key Vault of Settings > Customers, when one is set, and its sign-in when it is there.
        public VaultTarget Vault;
        public IVaultHttp VaultHttp;
        public Func<string> VaultToken;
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

        public static string Account(OffboardContext x)
        {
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

        public static OffboardPlan Build(OffboardContext x)
        {
            OffboardPlan p = new OffboardPlan();
            p.Name = x.Customer.Name;
            p.ReadUtc = x.Now();
            Storage(x, p);
            Intune(x, p);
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
                    OwnStorage withKey = null;
                    try { withKey = x.OwnKeyed != null ? x.OwnKeyed() : null; }
                    catch (Exception) { withKey = null; }
                    Func<OwnStorage> keyed = x.OwnKeyed ?? delegate { throw new SetupException("Sign in to Azure first: the account key of Hosted storage is not kept on this PC."); };
                    p.AddRange(OffboardStorage.PlanHosted(x.Web, x.Own, withKey, container, oldLinks, name, keyed, x.Now));
                    if (withKey == null) p.Notes.Add("The account key of Hosted storage is not kept on this PC: sign in to Azure to read the size of " + container + ".");
                });
                return;
            }
            string account = Account(x);
            if (account != null)
            {
                if (x.Azure == null)
                {
                    p.Add(OffboardItem.Hand(OffboardArea.Storage, 10, "storage-signin", "Storage account " + account, "Sign in to the customer's Azure above and read again: TrackVice then stops the links and shows what is in the account"));
                    return;
                }
                Guard(p, OffboardArea.Storage, "The storage account " + account, delegate
                {
                    p.AddRange(OffboardStorage.PlanCustomer(x.Azure, x.Web, account, name, x.Customer.Live, false, x.UpdateKey, x.Now));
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
            if (x.Graph == null)
            {
                bool used = x.Way == null || x.Way.Intune || x.Way.ScriptId.Length > 0 || !Customer.Blank(c.Tenant);
                if (used) p.Add(OffboardItem.Hand(OffboardArea.Intune, 20, "intune-signin", "Intune of " + c.Name, "Sign in to Intune above and read again, to see the platform script, remediation and group TrackVice added"));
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
                p.AddRange(api.Plan(c.Name, saved, wide));
            });
        }

        static void Sccm(OffboardContext x, OffboardPlan p)
        {
            Customer c = x.Customer;
            bool ts = x.Way != null && x.Way.Ts;
            if (Customer.Blank(c.SccmServer) && !ts && x.Site == null) return;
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
                if (x.VaultToken == null)
                    p.Add(OffboardItem.Hand(OffboardArea.ThisPc, OrderVault, "vault", "Secret " + secret + " in the Key Vault " + x.Vault.Display, "Sign in to the Key Vault in Settings > Customers and read again, or delete the secret in the Azure portal. " + OffboardVault.Why));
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
                        p.Add(d);
                    }
                }
            }
            CustomerBook book = x.Book;
            ISecretStore sec = x.Secrets;
            ISettingStore set = x.Settings;
            Action<string> extra = x.ForgetExtra;
            OffboardItem f = OffboardItem.Do(OffboardArea.ThisPc, OrderForget, "forget", "Forget " + name + " on this PC",
                "The customer, its customer code, links, live view links, publish link, kept Intune sign-in, names and reference. Done last, and only when every step above worked, so a retry still has what it needs.", true,
                delegate { return OffboardLocal.Forget(book, sec, set, name, extra); });
            f.AfterAll = true;
            p.Add(f);
        }
    }
}
