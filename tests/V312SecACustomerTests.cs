namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;

    // 3.1.2: a sign-in, the secrets and the names belong to one customer and one tenant.
    public static class V312SecACustomerTests
    {
        const string TidA = "11111111-aaaa-4aaa-8aaa-111111111111", TidB = "22222222-bbbb-4bbb-8bbb-222222222222";

        public static void Run()
        {
            Match();
            KeptWithTenant();
            Rename();
            NewWithAnOldName();
            Hints();
            AnotherTenant();
            LateNames();
        }

        static KeptSignIn Kept(string tenant, string account, string tid)
        {
            KeptSignIn k = new KeptSignIn();
            k.Token = "RT";
            k.Tenant = tenant;
            k.Account = account;
            k.TenantId = tid;
            return k;
        }

        // The public sign-in address as a table: contoso.com and contoso.onmicrosoft.com are one tenant.
        static string IdOf(string d)
        {
            if (d == "contoso.com" || d == "contoso.onmicrosoft.com") return TidA;
            if (d == "fabrikam.com") return TidB;
            return null;
        }

        static void Match()
        {
            string app = "6f1d3c2a-8b4e-4f7a-9c0d-2e5b7a1f3c94";
            T.Eq(TenantMatch.Same, Kept("contoso.com", null, null).Match(" Contoso.com ", "", null), "match: the same domain");
            T.Eq(TenantMatch.Same, Kept("organizations", "anna@contoso.com", null).Match("", null, null), "match: a customer without a tenant keeps its sign-in");
            T.Eq(TenantMatch.Same, Kept(TidA, null, null).Match("{" + TidA.ToUpperInvariant() + "}", "", null), "match: an ID in braces and capitals");
            T.Eq(TenantMatch.Unknown, Kept("contoso.com", null, null).Match(TidA, "", null), "match: a domain and an ID are not judged without asking");
            T.Eq(TenantMatch.Same, Kept("contoso.com", null, TidA).Match(TidA, "", null), "match: the ID of the sign-in tells it offline");
            T.Eq(TenantMatch.Same, Kept("contoso.com", null, null).Match(TidA, "", IdOf), "match: a domain and its ID are one tenant");
            T.Eq(TenantMatch.Same, Kept("contoso.com", null, null).Match("contoso.onmicrosoft.com", "", IdOf), "match: two domains of one tenant");
            T.Eq(TenantMatch.Other, Kept("contoso.com", null, null).Match("fabrikam.com", "", IdOf), "match: another tenant");
            T.Eq(TenantMatch.Other, Kept(TidA, null, null).Match(TidB, "", null), "match: another ID");
            T.Eq(TenantMatch.Unknown, Kept("contoso.com", null, null).Match("fabrikam.com", "", delegate { throw new Exception("offline"); }), "match: without an answer it is not known, so nothing is deleted");
            T.Eq(TenantMatch.Same, Kept("organizations", "anna@contoso.com", null).Match("contoso.com", "", null), "match: the tenant was filled in later, and the account is in it");
            T.Eq(TenantMatch.Same, Kept(null, "anna@contoso.com", null).Match(TidA, "", IdOf), "match: the same with an ID");
            T.Eq(TenantMatch.Other, Kept("organizations", "anna@contoso.com", null).Match("fabrikam.com", "", IdOf), "match: the account is in another tenant");
            T.Eq(TenantMatch.Unknown, Kept("organizations", "anna_contoso.com#EXT#@fabrikam.com", null).Match("contoso.com", "", IdOf), "match: a guest account tells nothing");
            T.Eq(TenantMatch.Other, Kept("contoso.com", null, null).Match("", "", IdOf), "match: the tenant was taken out");
            T.Eq(TenantMatch.Other, Kept("contoso.com", null, null).Match("contoso.com", app, null), "match: another app");
            KeptSignIn own = Kept("contoso.com", null, null);
            own.Client = app;
            T.Eq(TenantMatch.Same, own.Match("contoso.com", "{" + app.ToUpperInvariant() + "}", null), "match: the same own app");
        }

        static void KeptWithTenant()
        {
            MemorySecrets sec = new MemorySecrets();
            MemorySettingStore set = new MemorySettingStore();
            T.Check(KeptSignIn.Load(sec, set, "Contoso") == null, "kept: none");
            // As 3.1.1 kept it, without the ID of the tenant.
            sec.Save("GraphToken|Contoso", "RT1");
            set.Set("GraphTenantOf|Contoso", "organizations");
            set.Set("GraphScopes|Contoso", GraphClient.Scope);
            set.Set("GraphAccount|Contoso", "anna@contoso.com");
            KeptSignIn k = KeptSignIn.Load(sec, set, "Contoso");
            GraphClient g = k.Resume();
            T.Check(k.Match("", "", null) == TenantMatch.Same && g.RefreshToken == "RT1" && g.Account == "anna@contoso.com" && g.TenantId == null, "kept: a sign-in of an earlier version goes on working");
            SignInKeeper.Keep(sec, set, "Contoso", g);
            T.Check(V312SecASignOutTests.Answer(g, "RT2", "{\"tid\":\"" + TidA + "\"}") && set.Get("GraphTid|Contoso") == TidA, "kept: the next renewal notes the tenant");
            T.Check(!V312SecASignOutTests.Answer(g, "RT3", "{\"tid\":\"" + TidB + "\"}") && sec.Load("GraphToken|Contoso") == "RT2", "kept: a token of another tenant is refused");
            T.Eq(TidA, KeptSignIn.Load(sec, set, "Contoso").Resume().TenantId, "kept: and it is known after a restart");
            SignInKeeper.Close("Contoso");
        }

        static void Fill(MemorySecrets sec, ISettingStore set, string root, string customer)
        {
            foreach (string s in OffboardLocal.SecretNames(customer)) sec.Save(s, s + "=" + customer);
            foreach (string s in OffboardLocal.SettingNames(customer)) set.Set(s, customer);
            Dictionary<string, string> n = new Dictionary<string, string>();
            n["11111111-2222-3333-4444-555555555555"] = "Script of " + customer;
            NameCache c = new NameCache(Path.Combine(root, "Names"));
            foreach (string k in new string[] { customer, AgentNameCache.FileKey(customer), AgentSeenStore.FileKey(customer) }) c.Save(k, n, DateTime.UtcNow);
            Lists(root).Save(customer, OverviewKinds.Agents, Rows("PC-" + customer), DateTime.UtcNow);
            Reference r = new Reference();
            r.Computer = "REF-" + customer;
            Refs(root).Set(customer, r);
        }

        static OverviewListCache Lists(string root) { return new OverviewListCache(Path.Combine(root, "OverviewLists")); }
        static ReferenceStore Refs(string root) { return new ReferenceStore(new FolderReferenceFiles(Path.Combine(root, "References"))); }

        internal static List<RemoteDeployment> Rows(params string[] devices)
        {
            List<RemoteDeployment> l = new List<RemoteDeployment>();
            foreach (string d in devices)
            {
                RemoteDeployment r = new RemoteDeployment();
                r.Device = d;
                r.User = "anna@contoso.com";
                r.Serial = "SN-1";
                r.LastUtc = DateTime.UtcNow;
                l.Add(r);
            }
            return l;
        }

        static bool Anything(MemorySecrets sec, MemorySettingStore set, string root, string customer)
        {
            foreach (string s in OffboardLocal.SecretNames(customer)) if (sec.Load(s) != null) return true;
            foreach (string s in OffboardLocal.SettingNames(customer)) if (set.Get(s) != null) return true;
            DateTime at;
            NameCache c = new NameCache(Path.Combine(root, "Names"));
            foreach (string k in new string[] { customer, AgentNameCache.FileKey(customer), AgentSeenStore.FileKey(customer) }) if (c.Load(k, out at).Count > 0) return true;
            return Lists(root).Load(customer, OverviewKinds.Agents, DateTime.UtcNow, out at) != null || Refs(root).Get(customer) != null;
        }

        static void Rename()
        {
            string root = V312SecASignOutTests.Folder();
            try
            {
                MemorySecrets sec = new MemorySecrets();
                MemorySettingStore set = new MemorySettingStore();
                Fill(sec, set, root, "Contoso");
                Fill(sec, set, root, "Fabrikam");
                sec.Save("LiveLinks.Contoso Nordic", "left by an earlier one");
                sec.Save("LiveLinks.Contoso", null);
                V312SecASignOutTests.Both both = new V312SecASignOutTests.Both(sec, set);
                foreach (string p in SavedSignIns.Parts) set.Set(p + "Contoso", null);
                GraphClient g = GraphClient.Resume(null, "contoso.com", null, "RT1", "anna@contoso.com");
                SignInKeeper.Keep(sec, set, "Contoso", g);
                CustomerLocal.Rename(sec, both, root, "Contoso", " Contoso Nordic ");
                T.Check(!Anything(sec, set, root, "Contoso"), "rename: nothing is left under the old name");
                T.Check(sec.Load("CustomerCode.Contoso Nordic") == "CustomerCode.Contoso=Contoso" && sec.Load("LiveLinks.Contoso Nordic") == null, "rename: the customer code goes with it, and nothing older is taken over");
                T.Check(sec.Load("GraphToken|Contoso Nordic") == "RT1" && set.Get("GraphTenantOf|Contoso Nordic") == "contoso.com", "rename: the sign-in goes with it");
                T.Check(V312SecASignOutTests.Answer(g, "RT2", "{}") && sec.Load("GraphToken|Contoso Nordic") == "RT2" && sec.Load("GraphToken|Contoso") == null, "rename: a later renewal is kept under the new name");
                DateTime at;
                T.Eq(1, new NameCache(Path.Combine(root, "Names")).Load("Contoso Nordic", out at).Count, "rename: the names go with it");
                T.Eq("PC-Contoso", Lists(root).Load("Contoso Nordic", OverviewKinds.Agents, DateTime.UtcNow, out at)[0].Device, "rename: the device list goes with it");
                T.Eq("REF-Contoso", Refs(root).Get("Contoso Nordic").Computer, "rename: the reference goes with it");
                T.Check(Anything(sec, set, root, "Fabrikam"), "rename: another customer keeps its own");
                CustomerLocal.Rename(sec, both, root, "Contoso Nordic", "CONTOSO nordic");
                T.Check(sec.Load("CustomerCode.Contoso Nordic") != null && Refs(root).Get("Contoso Nordic") != null, "rename: only capital letters changed, nothing is lost");
                SignInKeeper.Close("Contoso Nordic");
                T.Check(!g.SignedIn, "rename: signing out under the new name ends it");
            }
            finally { Directory.Delete(root, true); }
        }

        static void NewWithAnOldName()
        {
            string root = V312SecASignOutTests.Folder();
            try
            {
                MemorySecrets sec = new MemorySecrets();
                MemorySettingStore set = new MemorySettingStore();
                Fill(sec, set, root, "Contoso");
                Fill(sec, set, root, "Fabrikam");
                CustomerBook b = new CustomerBook(new MemoryCustomerStorage(), null);
                b.Added = delegate (string name) { CustomerLocal.Clear(sec, set, root, name); };
                Customer c = new Customer();
                c.Name = "Contoso";
                b.Add(c);
                T.Check(!Anything(sec, set, root, "Contoso"), "new customer: nothing of an earlier one with the name");
                T.Check(Anything(sec, set, root, "Fabrikam"), "new customer: the others are not touched");
                sec.Save("CustomerCode.Contoso", "new");
                Customer d = c.Copy();
                d.Tenant = "contoso.com";
                b.Update("Contoso", d);
                T.Eq("new", sec.Load("CustomerCode.Contoso"), "new customer: a later change of it deletes nothing");
                T.Check(CustomerBook.Demo().Import(CustomerBook.Demo().Export(false)).Updated == 3, "new customer: a book without the check works as before");
            }
            finally { Directory.Delete(root, true); }
        }

        static void Hints()
        {
            Func<string, bool> opener = BrowserLogin.Opener;
            Func<string> policy = SignInMethod.PolicyReader;
            ISettingStore store = SignInMethod.Store;
            List<string> opened = new List<string>();
            try
            {
                SignInMethod.Store = new MemorySettingStore();
                SignInMethod.PolicyReader = delegate { return null; };
                BrowserLogin.Opener = delegate (string u) { opened.Add(u); return true; };
                SignInHints.Remember("graph", "anna@contoso.com");
                Stop(new GraphClient(null, null).Begin());
                T.Check(!opened[0].Contains("login_hint") && opened[0].Contains("prompt=select_account"), "hint: without a tenant the browser asks for the account: " + opened[0]);
                Stop(new GraphClient(null, "contoso.com").Begin());
                T.Check(opened[1].Contains("login_hint=anna") && !opened[1].Contains("prompt="), "hint: with a tenant the last account is offered as before");
                SignIns.ClearGraph();
                Stop(new GraphClient(null, "fabrikam.com").Begin());
                T.Check(!opened[2].Contains("login_hint"), "hint: another customer does not get the account of the one before");
                SignInHints.Remember("graph", "anna@contoso.com");
                SignIns.Clear();
                T.Check(SignInHints.Get("graph") == null, "hint: signing out forgets the account");
            }
            finally
            {
                BrowserLogin.Opener = opener;
                SignInMethod.PolicyReader = policy;
                SignInMethod.Store = store;
                SignInHints.Clear();
            }
        }

        static void Stop(DeviceCode d)
        {
            if (d.Browser != null) d.Browser.Dispose();
        }

        static void AnotherTenant()
        {
            MemorySettingStore set = new MemorySettingStore();
            GraphClient g = GraphClient.Resume(null, null, null, "RT", "ben@fabrikam.com");
            g.TenantId = TidB;
            T.Check(SignInKeeper.OtherTenantQuestion(set, "Contoso", "", g) == null, "tenant: the first sign-in asks nothing");
            set.Set("GraphTid|Contoso", TidA);
            set.Set("GraphAccount|Contoso", "anna@contoso.com");
            string q = SignInKeeper.OtherTenantQuestion(set, "Contoso", "", g);
            T.Check(q != null && q.Contains("ben@fabrikam.com") && q.Contains("anna@contoso.com") && q.Contains("Contoso"), "tenant: a sign-in to another tenant is asked about: " + q);
            T.Check(SignInKeeper.OtherTenantQuestion(set, "Contoso", "fabrikam.com", g) == null && SignInKeeper.TenantMoved(set, "Contoso", g), "tenant: with a tenant it is that tenant, and what was read before goes");
            g.TenantId = TidA.ToUpperInvariant();
            T.Check(SignInKeeper.OtherTenantQuestion(set, "Contoso", "", g) == null, "tenant: another account of the same tenant asks nothing");
            Customer a = new Customer(), b;
            a.Name = "Contoso";
            a.Tenant = "contoso.com";
            b = a.Copy();
            T.Check(!SignInKeeper.NamesOutdated(a, b, false), "names: the tenant did not change");
            b.Tenant = "fabrikam.com";
            T.Check(SignInKeeper.NamesOutdated(a, b, false) && !SignInKeeper.NamesOutdated(a, b, true), "names: the tenant changed and no sign-in tells whether it is the same");
            b.Name = "Fabrikam";
            T.Check(!SignInKeeper.NamesOutdated(a, b, false), "names: another customer has its own");
        }

        static void LateNames()
        {
            GraphClient a = GraphClient.Resume(null, null, null, "A", null), b = GraphClient.Resume(null, null, null, "B", null);
            T.Check(SignInKeeper.StillCurrent("Contoso", a, "Contoso", a), "late names: nothing changed");
            T.Check(!SignInKeeper.StillCurrent("Contoso", a, "Fabrikam", a), "late names: another customer in use, also with the same sign-in");
            T.Check(!SignInKeeper.StillCurrent("Contoso", a, "Contoso", b) && !SignInKeeper.StillCurrent("Contoso", a, "Contoso", null), "late names: another sign-in or none");
            a.Close();
            T.Check(!SignInKeeper.StillCurrent("Contoso", a, "Contoso", a), "late names: signed out while it ran");
            string ui = File.ReadAllText(Path.Combine("src", "Ui.Names.cs"));
            T.Check(ui.Contains("if (!SignInKeeper.StillCurrent(key, g, IntuneKey, graph)) return;") && ui.Contains("nameCache.Save(key, r.Names") && !ui.Contains("nameCache.Save(IntuneKey"), "late names: the window checks it before it keeps them");
        }
    }
}
