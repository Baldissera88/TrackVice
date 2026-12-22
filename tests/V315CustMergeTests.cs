namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text;

    // 3.1.5: two customers that are probably one are merged only when nothing collides, and nothing kept is lost.
    public static class V315CustMergeTests
    {
        const string TidA = "11111111-1111-4111-8111-111111111111", TidB = "22222222-2222-4222-8222-222222222222";
        const string Share = @"\\FS01\TrackVice$\Northwind";

        // Like Windows: the same text is never encrypted to the same value twice.
        sealed class Protector : ICustomerProtector
        {
            static int n;
            public string Protect(string plain) { return (++n) + ":" + Convert.ToBase64String(Encoding.UTF8.GetBytes(plain)); }
            public string Unprotect(string stored) { return Encoding.UTF8.GetString(Convert.FromBase64String(stored.Substring(stored.IndexOf(':') + 1))); }
        }

        sealed class NoBackup : ICustomerStorage
        {
            public string Document;
            public string Read() { return Document; }
            public void Write(string document) { Document = document; }
        }

        static readonly Protector Win = new Protector();

        static CustomerBook Open(ICustomerStorage s)
        {
            CustomerBook b = new CustomerBook(s, Win);
            b.Load();
            return b;
        }

        static Customer C(string name, string tenant, string location, string server)
        {
            Customer c = new Customer();
            c.Name = name; c.Tenant = tenant ?? ""; c.AgentLocation = location ?? ""; c.SccmServer = server ?? "";
            return c;
        }

        static KeptFacts Kept(params string[] things)
        {
            KeptFacts k = new KeptFacts();
            k.Things.AddRange(things);
            return k;
        }

        public static void Run()
        {
            WhoStays();
            Collisions();
            Question();
            Apply();
            StopsHalfWay();
            NoBackupNoMerge();
            KeptMoves();
            KeptStays();
            SignIns();
            Undecrypted();
            Ways();
            From314();
            TwoWindows();
        }

        static void WhoStays()
        {
            Customer share = C("Northwind TS", TidA, Share, ""), bare = C("Default", "", "", "localhost");
            MergePlan p = CustomerMerge.Plan(bare, share, null, null, null);
            T.Check(p.Keep == share && p.Remove == bare, "stays: the one with storage");
            p = CustomerMerge.Plan(C("Alpha", TidA, "", ""), C("Beta", TidA, "", ""), null, Kept("the customer code"), null);
            T.Eq("Beta", p.Keep.Name, "stays: the one that holds what cannot be made again");
            p = CustomerMerge.Plan(C("Default", "", "", "CM01"), C("Zeta", "", "", "cm01"), null, null, null);
            T.Eq("Zeta", p.Keep.Name, "stays: not the one TrackVice named Default");
            p = CustomerMerge.Plan(C("Beta", TidA, "", ""), C("alpha", TidA, "", ""), null, null, null);
            T.Eq("alpha", p.Keep.Name, "stays: else the first by name");
            T.Check(!CustomerMerge.Plan(share, share, null, null, null).CanMerge && !CustomerMerge.Plan(share, null, null, null, null).CanMerge, "stays: one customer is not two");
        }

        static void Collisions()
        {
            Customer a = C("Northwind", TidA, "https://stnorthwind.blob.core.windows.net/trackvice?sig=a", ""), b = C("Northwind TS", TidA, Share, "CM01");
            MergePlan p = CustomerMerge.Plan(a, b, null, null, null);
            T.Check(!p.CanMerge && p.Collisions.Count == 1 && p.Collisions[0].Contains("FS01") && !p.Collisions[0].Contains("sig="), "collide: two places to upload to, told without a token");
            // No field collides, but both hold things of their own.
            a = C("Northwind", TidA, Share, "");
            b = C("Northwind TS", TidA, Share, "CM01");
            p = CustomerMerge.Plan(a, b, Kept("the customer code"), Kept("the reference deployment"), null);
            T.Check(!p.CanMerge && p.Collisions[0].Contains("the customer code") && p.Collisions[0].Contains("the reference deployment"), "collide: both keep things of their own");
            T.Check(CustomerMerge.Plan(a, b, Kept("the customer code"), null, null).CanMerge, "collide: one of them does not");
            // Live view belongs to a storage.
            a = C("Northwind", TidA, "https://stnorthwind.blob.core.windows.net/trackvice?sig=a", "");
            b = C("Northwind Intune", TidA, "", "");
            b.Live = LiveViewConfig.New("Northwind Intune");
            a.Live = LiveViewConfig.New("Northwind");
            T.Check(!CustomerMerge.Plan(a, b, null, null, null).CanMerge, "collide: two live view settings");
            a.Live = null;
            T.Check(!CustomerMerge.Plan(a, b, null, null, null).CanMerge, "collide: live view settings without their storage");
            // Days kept say what the storage does.
            a = C("Northwind", TidA, Share, "");
            b = C("Northwind TS", TidA, Share, "");
            a.KeepDays = 90;
            b.KeepDays = 365;
            T.Check(!CustomerMerge.Plan(a, b, null, null, null).CanMerge, "collide: one storage kept for two times");
            b.KeepDays = 90;
            T.Check(CustomerMerge.Plan(a, b, null, null, null).CanMerge, "collide: the same time is none");
            // The names Set up a customer chose.
            a.Names = new CustomerNames(); a.Names.StorageAccount = "stnorthwindtv01";
            b.Names = new CustomerNames(); b.Names.StorageAccount = "stnorthwindtv02";
            T.Check(!CustomerMerge.Plan(a, b, null, null, null).CanMerge, "collide: two storage account names");
            b.Names.StorageAccount = "";
            b.Names.GroupName = "NW Test devices";
            MergePlan names = CustomerMerge.Plan(a, b, null, null, null);
            T.Check(names.CanMerge && names.Result.Names.StorageAccount == "stnorthwindtv01" && names.Result.Names.GroupName == "NW Test devices", "collide: names that fill each other in are joined");
            // Sign-ins.
            KeptFacts sa = new KeptFacts(), sb = new KeptFacts();
            sa.SignIn = sb.SignIn = true;
            sa.SignInTenantId = TidA; sb.SignInTenantId = TidB;
            a = C("Northwind", "", Share, ""); b = C("Northwind TS", "", Share, "");
            T.Check(!CustomerMerge.Plan(a, b, sa, sb, null).CanMerge, "collide: two sign-ins to two tenants");
            sb.SignInTenantId = null;
            T.Check(!CustomerMerge.Plan(a, b, sa, sb, null).CanMerge, "collide: a sign-in whose tenant is not known");
            sb.SignInTenantId = TidA;
            p = CustomerMerge.Plan(a, b, sa, sb, null);
            T.Check(p.CanMerge && p.DropSignIn && !p.MoveSignIn, "collide: two sign-ins to one tenant: one stays");
            sa.SignIn = false;
            p = CustomerMerge.Plan(a, b, sa, sb, null);
            T.Check(p.CanMerge && p.MoveSignIn && !p.DropSignIn && p.Keep.Name == "Northwind", "collide: the only sign-in moves");
            // Downloads never turn on by a merge.
            a.AllowDownloads = true; a.DownloadsWithoutAsking = true;
            p = CustomerMerge.Plan(a, b, null, null, null);
            T.Check(p.CanMerge && !p.Result.AllowDownloads && !p.Result.DownloadsWithoutAsking, "collide: downloads stay off unless both had them on");
            T.Check(string.Join("\n", p.Joined.ToArray()).Contains("Downloads"), "collide: and the question says so");
            b.AllowDownloads = true;
            T.Check(CustomerMerge.Plan(a, b, null, null, null).Result.AllowDownloads, "collide: both on stays on");
        }

        static void Question()
        {
            Customer keep = C("Northwind", TidA, Share, ""), gone = C("Default", "", "", "localhost");
            gone.SccmSite = "NW1";
            gone.Notes = "The lab site";
            KeptFacts k = new KeptFacts();
            k.Hidden = 2;
            k.SignIn = true;
            MergePlan p = CustomerMerge.Plan(keep, gone, null, k, null);
            string q = p.Question;
            T.Check(p.CanMerge && q.StartsWith("Merge Default into Northwind?", StringComparison.Ordinal), "question: which goes into which");
            T.Check(q.Contains("Northwind stays, with everything it has."), "question: what stays");
            T.Check(q.Contains("From Default: the SCCM server localhost (site NW1)."), "question: the exact field that is joined");
            T.Check(q.Contains("From Default: its notes."), "question: the notes");
            T.Check(q.Contains("The Intune sign-in kept for Default is used for Northwind."), "question: the sign-in");
            T.Check(q.Contains("2 devices hidden from the dashboard for Default stay hidden for Northwind."), "question: the hidden devices");
            T.Check(q.Contains("Default is removed from your list") && q.Contains("backup"), "question: what goes, and that a backup is kept");
            MergePlan same = CustomerMerge.Plan(C("Northwind", TidA, Share, ""), C("Northwind 2", TidA, Share, ""), null, null, null);
            T.Check(same.CanMerge && same.Question.Contains("Northwind 2 has nothing that Northwind lacks."), "question: a twin with nothing of its own");
        }

        static void Apply()
        {
            MemoryCustomerStorage s = new MemoryCustomerStorage();
            CustomerBook b = new CustomerBook(s, Win);
            Customer keep = C("Northwind", TidA, Share, "");
            keep.Notes = "Copenhagen";
            b.Add(keep);
            Customer gone = C("Default", "", "", "localhost");
            gone.SccmSite = "NW1";
            b.Add(gone);
            b.Add(C("Contoso", TidB, "https://stcontoso.blob.core.windows.net/trackvice?sig=c", ""));
            b.SetCurrent("Default");
            b.Save();
            string before = s.Document;
            MergePlan p = CustomerMerge.Plan(b.Find("Northwind"), b.Find("Default"), null, null, null);
            List<string> moved = new List<string>();
            string done = CustomerMerge.Apply(b, p, delegate (string from, string to) { moved.Add(from + ">" + to); return null; });
            T.Eq("Merged Default into Northwind.", done, "apply: what was done");
            T.Eq("Default>Northwind", string.Join(",", moved.ToArray()), "apply: what is kept under the old name is moved once");
            T.Check(s.Backups.Count == 1 && s.Backups[0] == before, "apply: the list as it was is kept as a backup first");
            CustomerBook again = Open(s);
            T.Eq(2, again.Count, "apply: one customer fewer");
            Customer n = again.Find("Northwind");
            T.Check(again.Find("Default") == null && n != null, "apply: the removed one is gone, the other stays");
            T.Check(n.Tenant == TidA && n.AgentLocation == Share && n.SccmServer == "localhost" && n.SccmSite == "NW1" && n.Notes == "Copenhagen", "apply: it has what both had");
            T.Eq("Northwind", again.Current.Name, "apply: the one in use was merged away: the one that stays is in use");
            T.Eq("https://stcontoso.blob.core.windows.net/trackvice?sig=c", again.Find("Contoso").AgentLocation, "apply: another customer is not touched");
            // The backup can be read as a list of customers, with both in it.
            CustomerBook old = new CustomerBook(new MemoryCustomerStorage { Document = s.Backups[0] }, Win);
            old.Load();
            T.Check(old.Count == 3 && old.Find("Default").SccmServer == "localhost" && old.Find("Northwind").AgentLocation == Share, "apply: the backup holds the customers as they were, links too");
            // A plan that collides is never applied.
            MergePlan bad = CustomerMerge.Plan(again.Find("Northwind"), again.Find("Contoso"), null, null, null);
            bool threw = false;
            try { CustomerMerge.Apply(again, bad, null); }
            catch (InvalidOperationException) { threw = true; }
            T.Check(threw && Open(s).Count == 2 && s.Backups.Count == 1, "apply: two that collide are not merged, and nothing is written");
        }

        // What is kept could not all be moved: the customer stays in the list, so nothing is lost.
        static void StopsHalfWay()
        {
            MemoryCustomerStorage s = new MemoryCustomerStorage();
            CustomerBook b = new CustomerBook(s, Win);
            b.Add(C("Northwind", TidA, Share, ""));
            b.Add(C("Default", "", "", "localhost"));
            b.Save();
            MergePlan p = CustomerMerge.Plan(b.Find("Northwind"), b.Find("Default"), null, null, null);
            string done = CustomerMerge.Apply(b, p, delegate (string from, string to) { return "its hidden devices could not be moved."; });
            CustomerBook again = Open(s);
            T.Check(again.Find("Default") != null && again.Find("Northwind").SccmServer == "localhost", "half way: the removed one stays, the other has its fields");
            T.Check(done.Contains("Default stays in the list") && done.Contains("hidden devices"), "half way: it says so");
            // One that is not in the list any more.
            again.Remove("Default");
            bool threw = false;
            try { CustomerMerge.Apply(again, p, null); }
            catch (InvalidOperationException) { threw = true; }
            T.Check(threw, "half way: a customer that is gone is not merged");
        }

        static void NoBackupNoMerge()
        {
            NoBackup s = new NoBackup();
            CustomerBook b = new CustomerBook(s, Win);
            b.Add(C("Northwind", TidA, Share, ""));
            b.Add(C("Default", "", "", "localhost"));
            b.Save();
            string before = s.Document;
            bool threw = false, moved = false;
            try { CustomerMerge.Apply(b, CustomerMerge.Plan(b.Find("Northwind"), b.Find("Default"), null, null, null), delegate (string f, string t) { moved = true; return null; }); }
            catch (InvalidOperationException) { threw = true; }
            T.Check(threw && !moved && s.Document == before && b.Count == 2, "no backup: nothing is merged when the list cannot be kept first");
            // Nothing saved yet: no document to keep.
            T.Check(!new CustomerBook(new MemoryCustomerStorage(), Win).Backup(), "no backup: a list that was never saved has none");
        }

        static void Fill(MemorySecrets sec, MemorySettingStore set, string root, string customer, bool signIn)
        {
            foreach (string s in OffboardLocal.SecretNames(customer)) sec.Save(s, s + "=" + customer);
            set.Set("LiveNames.Written|" + customer, "w-" + customer);
            set.Set("LiveNames.Hash|" + customer, "h-" + customer);
            if (signIn)
            {
                sec.Save("GraphToken|" + customer, "RT-" + customer);
                set.Set("GraphScopes|" + customer, GraphClient.Scope);
                set.Set("GraphAccount|" + customer, "anna@northwind.example");
                set.Set("GraphTenantOf|" + customer, "northwind.example");
                set.Set("GraphTid|" + customer, TidA);
            }
            Dictionary<string, string> n = new Dictionary<string, string>();
            n["11111111-2222-3333-4444-555555555555"] = "Script of " + customer;
            NameCache c = new NameCache(Path.Combine(root, "Names"));
            foreach (string k in new string[] { customer, AgentNameCache.FileKey(customer), AgentSeenStore.FileKey(customer) }) c.Save(k, n, DateTime.UtcNow);
            Reference r = new Reference();
            r.Computer = "REF-" + customer;
            Refs(root).Set(customer, r);
        }

        static ReferenceStore Refs(string root) { return new ReferenceStore(new FolderReferenceFiles(Path.Combine(root, "References"))); }

        static bool Anything(MemorySecrets sec, MemorySettingStore set, string root, string customer)
        {
            foreach (string s in OffboardLocal.SecretNames(customer)) if (sec.Load(s) != null) return true;
            foreach (string s in OffboardLocal.SettingNames(customer)) if (set.Get(s) != null) return true;
            if (sec.Load("GraphToken|" + customer) != null) return true;
            DateTime at;
            NameCache c = new NameCache(Path.Combine(root, "Names"));
            foreach (string k in new string[] { customer, AgentNameCache.FileKey(customer), AgentSeenStore.FileKey(customer) }) if (c.Load(k, out at).Count > 0) return true;
            return Refs(root).Get(customer) != null;
        }

        // Everything kept for the removed one moves, as a rename moves it.
        static void KeptMoves()
        {
            string root = V312SecASignOutTests.Folder();
            try
            {
                MemorySecrets sec = new MemorySecrets();
                MemorySettingStore set = new MemorySettingStore();
                V312SecASignOutTests.Both both = new V312SecASignOutTests.Both(sec, set);
                Fill(sec, set, root, "Northwind TS", true);
                Fill(sec, set, root, "Contoso", true);
                CustomerWays ways = new CustomerWays();
                ways.RecordTs("Northwind TS", "Deploy Windows 11", "P0100231", "CM01", "P0100412", false);
                KeptFacts from = KeptFacts.Of("Northwind TS", sec, both, root, ways, null), to = KeptFacts.Of("Northwind", sec, both, root, ways, null);
                T.Check(from.Any && from.SignIn && from.SignInTenantId == TidA && from.Things.Contains("the customer code") && from.Things.Contains("the reference deployment"), "kept: what is kept under a name is found");
                T.Check(from.Things.Contains("what was set up for its devices (Intune, task sequence)"), "kept: the record of the task sequence counts");
                T.Check(!to.Any && !to.SignIn, "kept: a name with nothing");
                // The values before, to see that each one is there after.
                Dictionary<string, string> was = new Dictionary<string, string>();
                List<string> a = OffboardLocal.SecretNames("Northwind TS"), b = OffboardLocal.SecretNames("Northwind");
                for (int i = 0; i < a.Count; i++) was[b[i]] = sec.Load(a[i]);
                List<string> left = CustomerLocal.Join(sec, both, root, "Northwind TS", "Northwind", CustomerLocal.SignInMove.Move);
                T.Eq(0, left.Count, "moves: everything moved");
                T.Check(!Anything(sec, set, root, "Northwind TS"), "moves: nothing is left under the old name");
                bool all = true;
                foreach (KeyValuePair<string, string> kv in was) if (sec.Load(kv.Key) != kv.Value) all = false;
                T.Check(all && was.Count >= 7, "moves: every secret is under the name that stays, as it was");
                T.Check(set.Get("LiveNames.Written|Northwind") == "w-Northwind TS" && set.Get("LiveNames.Hash|Northwind") == "h-Northwind TS", "moves: the settings too");
                T.Check(sec.Load("GraphToken|Northwind") == "RT-Northwind TS" && set.Get("GraphTid|Northwind") == TidA && set.Get("GraphTenantOf|Northwind") == "northwind.example", "moves: the sign-in, with its tenant");
                DateTime at;
                T.Eq(1, new NameCache(Path.Combine(root, "Names")).Load("Northwind", out at).Count, "moves: the names read from Intune");
                T.Eq("REF-Northwind TS", Refs(root).Get("Northwind").Computer, "moves: the reference");
                T.Check(Anything(sec, set, root, "Contoso") && sec.Load("CustomerCode.Contoso") == "CustomerCode.Contoso=Contoso", "moves: another customer keeps its own");
                T.Check(ways.Join("Northwind TS", "Northwind") && ways.Find("Northwind TS") == null && ways.Find("Northwind").TsServer == "CM01", "moves: the record of its task sequence");
                // Again: nothing to move, nothing changes.
                T.Eq(0, CustomerLocal.Join(sec, both, root, "Northwind TS", "Northwind", CustomerLocal.SignInMove.Move).Count, "moves: a second time finds nothing");
                T.Check(sec.Load("CustomerCode.Northwind") == "CustomerCode.Northwind TS=Northwind TS", "moves: and takes nothing away");
            }
            finally { Directory.Delete(root, true); }
        }

        // The one that stays keeps what it has: a join never replaces or deletes a value under its name.
        static void KeptStays()
        {
            string root = V312SecASignOutTests.Folder();
            try
            {
                MemorySecrets sec = new MemorySecrets();
                MemorySettingStore set = new MemorySettingStore();
                V312SecASignOutTests.Both both = new V312SecASignOutTests.Both(sec, set);
                Fill(sec, set, root, "Northwind", true);
                // The other one has nothing: where a rename would put "nothing" over what is there, a join leaves it.
                List<string> left = CustomerLocal.Join(sec, both, root, "Default", "Northwind", CustomerLocal.SignInMove.Leave);
                T.Check(left.Count == 0 && sec.Load("CustomerCode.Northwind") == "CustomerCode.Northwind=Northwind" && sec.Load("GraphToken|Northwind") == "RT-Northwind", "stays: nothing of the one that stays is deleted");
                T.Eq("REF-Northwind", Refs(root).Get("Northwind").Computer, "stays: its reference too");
                // Both have a value: the one that stays keeps its own, the other keeps its own too, and it is told.
                Fill(sec, set, root, "Twin", false);
                left = CustomerLocal.Join(sec, both, root, "Twin", "Northwind", CustomerLocal.SignInMove.Leave);
                T.Check(left.Count > 0 && left.Contains("CustomerCode.Twin") && left.Contains("the reference deployment"), "stays: what both have is not moved, and it is told");
                T.Check(set.Get("LiveNames.Written|Northwind") == "w-Northwind" && set.Get("LiveNames.Written|Twin") == null, "stays: when the names file was written is bookkeeping: the one that stays keeps its own");
                T.Check(sec.Load("CustomerCode.Northwind") == "CustomerCode.Northwind=Northwind" && sec.Load("CustomerCode.Twin") == "CustomerCode.Twin=Twin", "stays: neither value is lost");
                T.Check(Refs(root).Get("Twin") != null && Refs(root).Get("Northwind").Computer == "REF-Northwind", "stays: neither reference is lost");
                // The same value under both names is one value.
                sec.Save("CustomerCode.Same", "CustomerCode.Northwind=Northwind");
                left = CustomerLocal.Join(sec, both, root, "Same", "Northwind", CustomerLocal.SignInMove.Leave);
                T.Check(left.Count == 0 && sec.Load("CustomerCode.Same") == null, "stays: the same value twice is kept once");
                // A name and itself, or no name: nothing happens.
                T.Eq(0, CustomerLocal.Join(sec, both, root, "northwind", "Northwind", CustomerLocal.SignInMove.Move).Count + CustomerLocal.Join(sec, both, root, "", "Northwind", CustomerLocal.SignInMove.Move).Count, "stays: a name is not joined with itself");
                T.Check(sec.Load("CustomerCode.Northwind") != null, "stays: and it keeps what it has");
            }
            finally { Directory.Delete(root, true); }
        }

        static void SignIns()
        {
            string root = V312SecASignOutTests.Folder();
            try
            {
                MemorySecrets sec = new MemorySecrets();
                MemorySettingStore set = new MemorySettingStore();
                V312SecASignOutTests.Both both = new V312SecASignOutTests.Both(sec, set);
                Fill(sec, set, root, "Northwind", true);
                Fill(sec, set, root, "Twin", true);
                foreach (string s in OffboardLocal.SecretNames("Twin")) sec.Save(s, null);
                Refs(root).Clear("Twin");
                // Both have a sign-in to the same tenant: the one of the customer that stays is kept, the other signed out.
                List<string> left = CustomerLocal.Join(sec, both, root, "Twin", "Northwind", CustomerLocal.SignInMove.Drop);
                T.Check(left.Count == 0 && sec.Load("GraphToken|Northwind") == "RT-Northwind" && sec.Load("GraphToken|Twin") == null && set.Get("GraphTid|Twin") == null, "sign-in: dropped for the removed one, kept for the other");
                // Move never puts a sign-in over one that is there.
                Fill(sec, set, root, "Third", true);
                foreach (string s in OffboardLocal.SecretNames("Third")) sec.Save(s, null);
                Refs(root).Clear("Third");
                left = CustomerLocal.Join(sec, both, root, "Third", "Northwind", CustomerLocal.SignInMove.Move);
                T.Check(left.Contains("GraphToken|Third") && sec.Load("GraphToken|Northwind") == "RT-Northwind" && sec.Load("GraphToken|Third") == "RT-Third", "sign-in: a move onto a kept sign-in changes neither");
                // Leave: a token stays where it is; what an earlier sign-in left without a token goes.
                left = CustomerLocal.Join(sec, both, root, "Third", "Other", CustomerLocal.SignInMove.Leave);
                T.Check(sec.Load("GraphToken|Third") == "RT-Third" && set.Get("GraphTid|Third") == TidA, "sign-in: left alone when the plan does not name it");
                set.Set("GraphTid|Stale", TidB);
                set.Set("GraphAccount|Stale", "old@contoso.example");
                CustomerLocal.Join(sec, both, root, "Stale", "Other", CustomerLocal.SignInMove.Leave);
                T.Check(set.Get("GraphTid|Stale") == null && set.Get("GraphAccount|Stale") == null, "sign-in: what is left of a sign-in without a token is cleared");
                // A sign-in in use is followed under the name that stays.
                MemorySecrets sec2 = new MemorySecrets();
                MemorySettingStore set2 = new MemorySettingStore();
                GraphClient g = GraphClient.Resume(null, "northwind.example", null, "RT1", "anna@northwind.example");
                SignInKeeper.Keep(sec2, set2, "Merge From", g);
                T.Check(V312SecASignOutTests.Answer(g, "RT2", "{}") && sec2.Load("GraphToken|Merge From") == "RT2", "sign-in: in use and kept");
                CustomerLocal.Join(sec2, new V312SecASignOutTests.Both(sec2, set2), root, "Merge From", "Merge To", CustomerLocal.SignInMove.Move);
                T.Check(sec2.Load("GraphToken|Merge To") == "RT2" && sec2.Load("GraphToken|Merge From") == null, "sign-in: moved");
                T.Check(V312SecASignOutTests.Answer(g, "RT3", "{}") && sec2.Load("GraphToken|Merge To") == "RT3" && sec2.Load("GraphToken|Merge From") == null, "sign-in: a later renewal is kept under the name that stays");
                SignInKeeper.Close("Merge To");
                T.Check(!g.SignedIn, "sign-in: signing out under the name that stays ends it");
            }
            finally { Directory.Delete(root, true); }
        }

        // One store for secrets and settings, as the registry is, where a value cannot be decrypted now.
        sealed class OneStore : ISecretStore, ISettingStore
        {
            public readonly Dictionary<string, string> Raw = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            public bool Fail;
            public string Load(string name) { string v; return !Fail && Raw.TryGetValue(name, out v) ? v : ""; }
            public void Save(string name, string value) { if (value == null) Raw.Remove(name); else Raw[name] = value; }
            public string Get(string name) { string v; return Raw.TryGetValue(name, out v) ? v : null; }
            public void Set(string name, string value) { Save(name, value); }
        }

        static void Undecrypted()
        {
            string root = V312SecASignOutTests.Folder();
            try
            {
                OneStore o = new OneStore();
                o.Save("CustomerCode.Default", "CODE");
                o.Save("GraphToken|Default", "RT");
                o.Fail = true;
                KeptFacts k = KeptFacts.Of("Default", o, o, root, null, null);
                T.Check(k.Any && k.SignIn && k.Things.Contains("the customer code"), "undecrypted: a code Windows cannot read now still counts as kept");
                List<string> left = CustomerLocal.Join(o, o, root, "Default", "Northwind", CustomerLocal.SignInMove.Move);
                o.Fail = false;
                T.Check(left.Count == 0 && o.Load("CustomerCode.Northwind") == "CODE" && o.Load("GraphToken|Northwind") == "RT" && o.Raw.Count == 2, "undecrypted: it is moved as it is stored");
                // A reference that cannot be read is not deleted.
                string dir = Path.Combine(root, "References"), file = Path.Combine(dir, ReferenceStore.FileName("Broken"));
                Directory.CreateDirectory(dir);
                File.WriteAllText(file, "{ not whole");
                CustomerLocal.Join(o, o, root, "Broken", "Northwind", CustomerLocal.SignInMove.Leave);
                T.Check(File.Exists(file), "undecrypted: a reference that cannot be read stays where it is");
            }
            finally { try { Directory.Delete(root, true); } catch (Exception) { } }
        }

        static void Ways()
        {
            CustomerWays w = new CustomerWays();
            w.RecordTs("Northwind", "Deploy Windows 11", "P0100231", "CM01", "P0100412", false);
            w.RecordTs("Northwind TS", "Deploy Windows 11 x64", "P0100777", "CM01", "P0100412", false);
            T.Check(!w.Join("Northwind TS", "Northwind") && w.Find("Northwind TS").TsId == "P0100777" && w.Find("Northwind").TsId == "P0100231", "ways: two records are both kept");
            T.Check(w.Join("Nobody", "Northwind") && w.Find("Northwind").TsId == "P0100231", "ways: no record, nothing to join");
            w.ForgetTs("Northwind TS", "P0100777");
            CustomerWay empty = w.Find("Northwind TS");
            empty.TsServer = "";
            T.Check(!CustomerMerge.Holds(empty) && w.Join("Northwind TS", "Northwind") && w.Find("Northwind TS") == null && w.Find("Northwind").TsId == "P0100231", "ways: a record that says nothing goes, the other stays");
            T.Check(!CustomerMerge.Holds(null), "ways: no record holds nothing");
        }

        // A customers document as 3.1.4 wrote it: read, merged, saved and read again, with nothing lost and no new format.
        static void From314()
        {
            string link = "1:" + Convert.ToBase64String(Encoding.UTF8.GetBytes("https://stcontoso.blob.core.windows.net/trackvice?sv=2024-11-04&sp=rl&sig=kept"));
            string share = "2:" + Convert.ToBase64String(Encoding.UTF8.GetBytes(Share));
            string doc = "{\"Kind\":\"TrackVice customers\",\"Version\":1,\"Current\":\"Default\",\"IncludesStorageLinks\":false,\"Customers\":["
                + "{\"Name\":\"Contoso\",\"Tenant\":\"contoso.onmicrosoft.com\",\"AgentLocationProtected\":\"" + link + "\",\"Notes\":\"Pilot\",\"AllowDownloads\":true,\"KeepDays\":90},"
                + "{\"Name\":\"Default\",\"SccmServer\":\"localhost\",\"SccmSite\":\"NW1\"},"
                + "{\"Name\":\"Northwind\",\"Tenant\":\"" + TidA + "\",\"AgentLocationProtected\":\"" + share + "\"},"
                + "{\"Name\":\"Northwind TS\",\"Tenant\":\"" + TidA + "\",\"AgentLocationProtected\":\"" + share + "\",\"SccmServer\":\"LOCALHOST\"}]}";
            MemoryCustomerStorage s = new MemoryCustomerStorage();
            s.Document = doc;
            CustomerBook b = Open(s);
            T.Eq(4, b.Count, "3.1.4: the document is read");
            List<CustomerPair> pairs = CustomerMatch.Duplicates(b.All, null, null);
            T.Eq(2, pairs.Count, "3.1.4: its customers that are probably one are found");
            T.Eq("Default and Northwind TS use the same SCCM server.", pairs[0].Line, "3.1.4: by the server");
            T.Eq("Northwind and Northwind TS use the same tenant and share.", pairs[1].Line, "3.1.4: by tenant and share");
            // Nothing is written by looking.
            T.Eq(doc, s.Document, "3.1.4: finding them writes nothing");
            MergePlan p = CustomerMerge.Plan(pairs[1].A, pairs[1].B, null, null, null);
            T.Check(p.CanMerge && p.Keep.Name == "Northwind", "3.1.4: the twins can be merged");
            CustomerMerge.Apply(b, p, null);
            p = CustomerMerge.Plan(b.Find("Northwind"), b.Find("Default"), null, null, null);
            T.Check(p.CanMerge && p.Keep.Name == "Northwind", "3.1.4: then Default");
            CustomerMerge.Apply(b, p, null);
            T.Check(s.Backups.Count == 2 && s.Backups[0] == doc, "3.1.4: the document of 3.1.4 is the first backup, as it was");
            CustomerBook again = Open(s);
            T.Eq("Contoso,Northwind", string.Join(",", again.All.ConvertAll(delegate (Customer c) { return c.Name; }).ToArray()), "3.1.4: three entries of one customer are one");
            Customer n = again.Find("Northwind");
            T.Check(n.Tenant == TidA && n.AgentLocation == Share && n.SccmServer.ToLowerInvariant() == "localhost" && n.SccmSite == "NW1", "3.1.4: with the tenant, the share and the site");
            Customer c2 = again.Find("Contoso");
            T.Check(c2.AgentLocation.EndsWith("sig=kept", StringComparison.Ordinal) && c2.Notes == "Pilot" && c2.AllowDownloads && c2.KeepDays == 90 && c2.Tenant == "contoso.onmicrosoft.com", "3.1.4: a customer that was not merged is as it was");
            T.Eq("Northwind", again.Current.Name, "3.1.4: the one in use was Default: now it is the customer it became");
            string written = System.Text.RegularExpressions.Regex.Replace(s.Document, "\"\\s*:\\s*", "\":");
            T.Check(written.Contains("\"Kind\":\"TrackVice customers\"") && written.Contains("\"Version\":1") && !written.Contains("sig=kept"), "3.1.4: the same kind of document, links still encrypted");
            // 3.1.4 reads what 3.1.5 wrote: only names it knows.
            foreach (string field in new string[] { "Name", "Tenant", "SccmServer", "SccmSite", "AgentLocationProtected", "Notes", "AllowDownloads", "KeepDays", "Kind", "Version", "Current", "IncludesStorageLinks", "Customers" })
                written = written.Replace("\"" + field + "\":", "");
            T.Check(written.IndexOf("\":", StringComparison.Ordinal) < 0, "3.1.4: no field that 3.1.4 does not know is written");
        }

        // Another TrackVice window that still has the merged customer does not bring it back when it saves.
        static void TwoWindows()
        {
            MemoryCustomerStorage s = new MemoryCustomerStorage();
            CustomerBook first = new CustomerBook(s, Win);
            first.Add(C("Northwind", TidA, Share, ""));
            first.Add(C("Default", "", "", "localhost"));
            first.Add(C("Contoso", TidB, "", ""));
            first.SetCurrent("Contoso");
            first.Save();
            CustomerBook a = Open(s), b = Open(s);
            b.SetCurrent("Default");
            CustomerMerge.Apply(a, CustomerMerge.Plan(a.Find("Northwind"), a.Find("Default"), null, null, null), null);
            // The other window changes another customer and saves.
            Customer edit = b.Find("Contoso").Copy();
            edit.Notes = "Changed in the other window";
            b.Update("Contoso", edit);
            b.Save();
            CustomerBook now = Open(s);
            T.Check(now.Find("Default") == null && now.Count == 2, "two windows: the merged customer does not come back");
            T.Check(now.Find("Northwind").SccmServer == "localhost" && now.Find("Northwind").AgentLocation == Share, "two windows: the one that stays keeps what the merge gave it");
            T.Eq("Changed in the other window", now.Find("Contoso").Notes, "two windows: and the other window's change is kept");
            T.Check(b.Find("Default") == null && b.Find("Northwind").SccmServer == "localhost", "two windows: the other window has the merged list after its save");
            // A window that only looks (a name check reads the list again) sees the merge too.
            CustomerBook c = Open(s);
            a.Rename("Northwind", "Northwind Traders");
            a.Save();
            T.Check(c.NameProblem("Northwind Traders", null) != null && c.Find("Default") == null, "two windows: a window that reads again sees it");
            // The other window had changed the merged customer itself: its change is not thrown away, so it stays there.
            MemoryCustomerStorage s2 = new MemoryCustomerStorage();
            first = new CustomerBook(s2, Win);
            first.Add(C("Northwind", TidA, Share, ""));
            first.Add(C("Default", "", "", "localhost"));
            first.Save();
            a = Open(s2);
            b = Open(s2);
            Customer changed = b.Find("Default").Copy();
            changed.Notes = "Typed in the other window";
            b.Update("Default", changed);
            CustomerMerge.Apply(a, CustomerMerge.Plan(a.Find("Northwind"), a.Find("Default"), null, null, null), null);
            b.Save();
            now = Open(s2);
            T.Check(now.Find("Default") != null && now.Find("Default").Notes == "Typed in the other window" && now.Find("Northwind").SccmServer == "localhost", "two windows: a customer changed in the other window meanwhile is kept with that change, and nothing is lost");
        }
    }
}
