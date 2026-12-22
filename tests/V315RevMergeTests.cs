namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text;

    // 3.1.5: a merge of two customers when things go wrong half way: another window, a list that is not saved, a secret
    // that cannot be read, customers that differ by case or a slash only.
    public static class V315RevMergeTests
    {
        const string Tid = "11111111-1111-4111-8111-111111111111";
        const string Share = @"\\FS01\TrackVice$\Northwind";
        const string Link = "https://stnorthwindtv01.blob.core.windows.net/trackvice?sv=2024-11-04&sp=rl&sig=made-up";

        sealed class Protector : ICustomerProtector
        {
            static int n;
            public string Protect(string plain) { return (++n) + ":" + Convert.ToBase64String(Encoding.UTF8.GetBytes(plain)); }
            public string Unprotect(string stored) { return Encoding.UTF8.GetString(Convert.FromBase64String(stored.Substring(stored.IndexOf(':') + 1))); }
        }

        // A list that Windows stops writing after a number of writes: it refuses without a word, or throws.
        sealed class Stubborn : ICustomerStorage, ICustomerBackup
        {
            public string Document;
            public int WritesLeft = int.MaxValue;
            public bool Throws;
            public readonly List<string> Backups = new List<string>();
            public void Backup(string document) { Backups.Add(document); }
            public string Read() { return Document; }
            public void Write(string document)
            {
                if (WritesLeft <= 0) { if (Throws) throw new UnauthorizedAccessException("Access to the registry key is denied."); return; }
                WritesLeft--;
                Document = document;
            }
        }

        // One store for secrets and settings, as the registry is, where chosen values cannot be decrypted now.
        sealed class OneStore : ISecretStore, ISettingStore
        {
            public readonly Dictionary<string, string> Raw = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            public readonly HashSet<string> Unreadable = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            public string Load(string name) { string v; return !Unreadable.Contains(name) && Raw.TryGetValue(name, out v) ? v : ""; }
            public void Save(string name, string value) { if (value == null) Raw.Remove(name); else Raw[name] = value; }
            public string Get(string name) { string v; return Raw.TryGetValue(name, out v) ? v : null; }
            public void Set(string name, string value) { Save(name, value); }
        }

        static readonly Protector Win = new Protector();

        static Customer C(string name, string tenant, string location, string server)
        {
            Customer c = new Customer();
            c.Name = name; c.Tenant = tenant ?? ""; c.AgentLocation = location ?? ""; c.SccmServer = server ?? "";
            return c;
        }

        static CustomerBook Open(ICustomerStorage s)
        {
            CustomerBook b = new CustomerBook(s, Win);
            b.Load();
            return b;
        }

        static CustomerBook Two(ICustomerStorage s)
        {
            CustomerBook b = new CustomerBook(s, Win);
            b.Add(C("Northwind", Tid, "", ""));
            b.Add(C("Northwind TS", Tid, Share, "CM01"));
            b.Add(C("Contoso", "contoso.onmicrosoft.com", "", ""));
            b.Save();
            return b;
        }

        static string Try(CustomerBook b, MergePlan p, Func<string, string, string> move)
        {
            try { CustomerMerge.Apply(b, p, move); return null; }
            catch (InvalidOperationException ex) { return ex.Message; }
            catch (UnauthorizedAccessException ex) { return ex.Message; }
        }

        public static void Run()
        {
            OtherWindowChangedTheRemoved();
            OtherWindowChangedTheKept();
            OtherWindowRenamedTheKept();
            RenamedHere();
            NotSaved();
            NotSavedAtTheEnd();
            WriteThrows();
            UnreadableSecretOfTheKept();
            UnreadLinks();
            CaseAndSlash();
            InUse();
            SignedOutIsSaid();
            UseExisting();
            UseAsItIsNow();
        }

        // Use Northwind while another window changes Northwind: what that window saved is not written over.
        static void UseAsItIsNow()
        {
            MemoryCustomerStorage s = new MemoryCustomerStorage();
            CustomerBook b = new CustomerBook(s, Win);
            b.Add(C("Northwind", Tid, "", ""));
            b.Save();
            CustomerBook other = Open(s);
            Customer typed = C("Northwind Traders", Tid, "", "NW-CM02");
            // The question stands; the other window gives Northwind its storage and a note.
            Customer n = other.Find("Northwind").Copy();
            n.AgentLocation = Link;
            n.Notes = "Copenhagen";
            other.Update("Northwind", n);
            other.Save();
            string said;
            T.Check(CustomerMerge.Use(b, "Northwind", typed, null, out said) && said == "Added what you entered to Northwind.", "rev use now: what was typed is added");
            b.Save();
            Customer now = Open(s).Find("Northwind");
            T.Check(now.AgentLocation == Link && now.Notes == "Copenhagen" && now.SccmServer == "NW-CM02", "rev use now: with what the other window saved meanwhile");
            // The other window gives it another server: what was typed now differs, and nothing is changed.
            Customer typed2 = C("Northwind Traders", Tid, "", "NW-CM03");
            T.Check(!CustomerMerge.Use(b, "Northwind", typed2, null, out said) && said.Contains("NW-CM03") && said.Contains("Nothing was changed"), "rev use now: a customer that now differs is not changed");
            T.Eq("NW-CM02", b.Find("Northwind").SccmServer, "rev use now: its server stays");
            // Removed in the other window.
            other = Open(s);
            other.Remove("Northwind");
            other.Save();
            T.Check(!CustomerMerge.Use(b, "Northwind", typed, null, out said) && said.Contains("not in the list any more"), "rev use now: a customer removed meanwhile is not brought back");
            b.Save();
            T.Check(Open(s).Find("Northwind") == null, "rev use now: and the list stays without it");
            // Nothing to add.
            b = new CustomerBook(new MemoryCustomerStorage(), Win);
            b.Add(C("Contoso", Tid, "", "CM01"));
            b.Save();
            T.Check(CustomerMerge.Use(b, "Contoso", C("Contoso Ltd", Tid, "", "cm01"), null, out said) && said.Contains("has it all already"), "rev use now: nothing to add says so");
        }

        // Another window gave the customer that goes a storage link after the question was put: it is not merged away.
        static void OtherWindowChangedTheRemoved()
        {
            MemoryCustomerStorage s = new MemoryCustomerStorage();
            CustomerBook b = Two(s);
            b.Find("Northwind").AgentLocation = Share;
            b.Save();
            CustomerBook other = Open(s);
            // Northwind keeps a customer code, so it stays and Northwind TS goes.
            KeptFacts code = new KeptFacts();
            code.Things.Add("the customer code");
            MergePlan p = CustomerMerge.Plan(b.Find("Northwind"), b.Find("Northwind TS"), code, null, null);
            T.Check(p.CanMerge && p.Remove.Name == "Northwind TS", "rev merge: the plan removes Northwind TS");
            Customer ts = other.Find("Northwind TS").Copy();
            ts.Notes = "The task sequence of the Aarhus site";
            ts.SccmSite = "AAR";
            other.Update("Northwind TS", ts);
            other.Save();
            bool moved = false;
            string said = Try(b, p, delegate (string f, string t) { moved = true; return null; });
            CustomerBook now = Open(s);
            T.Check(said != null && said.Contains("changed") && !moved, "rev merge: a customer changed in another window is not merged");
            T.Check(now.Find("Northwind TS") != null && now.Find("Northwind TS").Notes == "The task sequence of the Aarhus site" && now.Find("Northwind TS").SccmSite == "AAR", "rev merge: and what the other window wrote is there");
            T.Check(now.Find("Northwind").SccmServer == "" && s.Backups.Count == 0, "rev merge: the one that stays was not filled, and nothing was written");
        }

        static void OtherWindowChangedTheKept()
        {
            MemoryCustomerStorage s = new MemoryCustomerStorage();
            CustomerBook b = Two(s);
            CustomerBook other = Open(s);
            MergePlan p = CustomerMerge.Plan(b.Find("Northwind"), b.Find("Northwind TS"), null, null, null);
            T.Check(p.CanMerge && p.Keep.Name == "Northwind TS", "rev merge: the one with storage stays");
            Customer k = other.Find("Northwind TS").Copy();
            k.AgentLocation = Link;
            other.Update("Northwind TS", k);
            other.Save();
            string said = Try(b, p, null);
            Customer now = Open(s).Find("Northwind TS");
            T.Check(said != null && now.AgentLocation == Link, "rev merge: the link the other window saved is not written over with the one of the plan");
            T.Check(Open(s).Find("Northwind") != null, "rev merge: and the other customer is still there");
        }

        static void OtherWindowRenamedTheKept()
        {
            MemoryCustomerStorage s = new MemoryCustomerStorage();
            CustomerBook b = Two(s);
            CustomerBook other = Open(s);
            MergePlan p = CustomerMerge.Plan(b.Find("Northwind"), b.Find("Northwind TS"), null, null, null);
            other.Rename("Northwind TS", "Northwind Traders");
            other.Save();
            string said = Try(b, p, null);
            CustomerBook now = Open(s);
            T.Check(said != null && now.Find("Northwind TS") == null && now.Find("Northwind Traders") != null && now.Find("Northwind") != null && now.Count == 3, "rev merge: a customer renamed in another window does not come back under its old name");
        }

        // The one that stays is renamed in this window after the plan was made.
        static void RenamedHere()
        {
            MemoryCustomerStorage s = new MemoryCustomerStorage();
            CustomerBook b = Two(s);
            MergePlan p = CustomerMerge.Plan(b.Find("Northwind"), b.Find("Northwind TS"), null, null, null);
            b.Rename("Northwind TS", "Northwind Traders");
            b.Save();
            List<string> moves = new List<string>();
            string said = Try(b, p, delegate (string f, string t) { moves.Add(f + ">" + t); return null; });
            CustomerBook now = Open(s);
            T.Check(said != null && moves.Count == 0 && now.Count == 3 && now.Find("Northwind Traders").AgentLocation == Share && now.Find("Northwind") != null, "rev merge: a customer renamed since the question is not merged under a name the question did not show");
        }

        // Windows does not save the list: nothing kept is moved, and nothing is removed.
        static void NotSaved()
        {
            Stubborn s = new Stubborn();
            CustomerBook b = Two(s);
            string before = s.Document;
            s.WritesLeft = 0;
            bool moved = false;
            MergePlan p = CustomerMerge.Plan(b.Find("Northwind"), b.Find("Northwind TS"), null, null, null);
            string said = Try(b, p, delegate (string f, string t) { moved = true; return null; });
            T.Check(said != null && said.Contains("did not save") && !moved, "rev merge: a list that is not saved stops the merge before anything kept moves");
            T.Check(s.Document == before && b.Count == 3 && b.Find("Northwind") != null, "rev merge: and both are in the list");
            T.Check(b.Find("Northwind TS").Tenant == Tid && b.Find("Northwind").AgentLocation == "", "rev merge: the window shows them as they were");
            // When Windows saves again, a save of something else writes no half merge.
            s.WritesLeft = int.MaxValue;
            b.Find("Contoso").Notes = "Pilot";
            b.Save();
            CustomerBook now = Open(s);
            T.Check(now.Count == 3 && now.Find("Northwind").SccmServer == "" && now.Find("Northwind TS").SccmServer == "CM01", "rev merge: a later save writes no half merge");
        }

        static void NotSavedAtTheEnd()
        {
            Stubborn s = new Stubborn();
            CustomerBook b = Two(s);
            b.Find("Northwind").Notes = "Copenhagen";
            b.Save();
            MergePlan p = CustomerMerge.Plan(b.Find("Northwind"), b.Find("Northwind TS"), null, null, null);
            s.WritesLeft = 1;
            string done = CustomerMerge.Apply(b, p, delegate (string f, string t) { return null; });
            CustomerBook now = Open(s);
            T.Check(done.Contains("did not save") && !done.StartsWith("Merged Northwind into Northwind TS.", StringComparison.Ordinal), "rev merge: a removal that is not saved is not called done");
            T.Check(now.Find("Northwind") != null && now.Find("Northwind TS").Notes == "Copenhagen", "rev merge: on this PC the removed one is still there, and the other has its fields");
        }

        static void WriteThrows()
        {
            Stubborn s = new Stubborn();
            CustomerBook b = Two(s);
            b.Find("Northwind").Notes = "Copenhagen";
            b.Save();
            string before = s.Document;
            s.WritesLeft = 0;
            s.Throws = true;
            bool moved = false;
            MergePlan p = CustomerMerge.Plan(b.Find("Northwind"), b.Find("Northwind TS"), null, null, null);
            string said = Try(b, p, delegate (string f, string t) { moved = true; return null; });
            T.Check(said != null && !moved && s.Document == before && b.Count == 3 && b.Find("Northwind TS").Notes == "", "rev merge: a write that throws leaves the list and the window as they were");
            T.Eq(1, s.Backups.Count, "rev merge: the backup was made before the write was tried");
        }

        // The customer that stays holds a code that Windows cannot decrypt now: the code of the other never replaces it.
        static void UnreadableSecretOfTheKept()
        {
            string root = V312SecASignOutTests.Folder();
            try
            {
                OneStore o = new OneStore();
                o.Save("CustomerCode.Northwind", "ENCRYPTED-BY-ANOTHER-KEY");
                o.Unreadable.Add("CustomerCode.Northwind");
                o.Save("CustomerCode.Twin", "TV1-twin");
                o.Save(UpdateLocations.PublishSecret("Twin"), "https://sttwin.blob.core.windows.net/agent?sig=made-up");
                List<string> left = CustomerLocal.Join(o, o, root, "Twin", "Northwind", CustomerLocal.SignInMove.Leave);
                T.Eq("ENCRYPTED-BY-ANOTHER-KEY", o.Get("CustomerCode.Northwind"), "rev join: a code that cannot be read now is not written over");
                T.Eq("TV1-twin", o.Get("CustomerCode.Twin"), "rev join: and the other one's code stays where it is");
                T.Check(left.Contains("CustomerCode.Twin"), "rev join: it is told as not moved");
                T.Eq("https://sttwin.blob.core.windows.net/agent?sig=made-up", o.Load(UpdateLocations.PublishSecret("Northwind")), "rev join: what the one that stays lacks still moves");
                // And the plan: both hold a code, so the two are not merged at all.
                KeptFacts a = KeptFacts.Of("Northwind", o, o, root, null, null), b = KeptFacts.Of("Twin", o, o, root, null, null);
                T.Check(a.Any && b.Any && !CustomerMerge.Plan(C("Northwind", Tid, "", ""), C("Twin", Tid, "", ""), a, b, null).CanMerge, "rev join: two that both keep a code are not merged");
                // A kept sign-in that cannot be read is not replaced by a move either.
                o.Save("GraphToken|Northwind", "ENCRYPTED-TOKEN");
                o.Unreadable.Add("GraphToken|Northwind");
                o.Save("GraphToken|Twin", "RT-twin");
                left = CustomerLocal.Join(o, o, root, "Twin", "Northwind", CustomerLocal.SignInMove.Move);
                T.Check(o.Get("GraphToken|Northwind") == "ENCRYPTED-TOKEN" && o.Get("GraphToken|Twin") == "RT-twin" && left.Contains("GraphToken|Twin"), "rev join: a kept sign-in that cannot be read is not replaced");
            }
            finally { try { Directory.Delete(root, true); } catch (Exception) { } }
        }

        // A storage link Windows cannot decrypt now, on either side.
        static void UnreadLinks()
        {
            Customer a = C("Northwind", Tid, "", ""), b = C("Northwind TS", Tid, Share, "");
            a.UnreadLink = "1:xxxx";
            T.Check(!CustomerMerge.Plan(a, b, null, null, null).CanMerge, "rev merge: a link that cannot be read is never joined with another place");
            Customer c = C("Twin", Tid, "", "CM01");
            c.UnreadLink = "1:yyyy";
            T.Check(!CustomerMerge.Plan(C("Northwind", Tid, Share, ""), c, null, null, null).CanMerge, "rev merge: a customer with a link that cannot be read is not removed");
            // The one that stays has the unreadable link, the other only a server: merged, and the link stays as it is stored.
            MemoryCustomerStorage s = new MemoryCustomerStorage();
            CustomerBook book = new CustomerBook(s, Win);
            book.Add(a);
            book.Add(C("Default", "", "", "CM01"));
            book.Save();
            T.Check(s.Document.Contains("1:xxxx"), "rev merge: the unread link is in the document");
            MergePlan p = CustomerMerge.Plan(book.Find("Northwind"), book.Find("Default"), null, null, null);
            T.Check(p.CanMerge && p.Keep.Name == "Northwind", "rev merge: the one with the kept link stays");
            CustomerMerge.Apply(book, p, null);
            T.Check(s.Document.Contains("1:xxxx") && Open(s).Find("Northwind").SccmServer == "CM01" && Open(s).Count == 1, "rev merge: its link is saved as it was stored");
        }

        static void CaseAndSlash()
        {
            Customer a = C("Northwind", "Northwind.OnMicrosoft.com ", @"\\FS01\TrackVice$\Northwind\", "CM01.northwind.example."), b = C("Northwind TS", " northwind.onmicrosoft.com", @"\\fs01\trackvice$\northwind", "cm01.NORTHWIND.example");
            SameCustomer same = CustomerMatch.Compare(a, b, null);
            T.Check(same != null && same.Tenant && same.Share && same.Sccm, "rev case: case, spaces, a slash or a dot at the end are the same tenant, share and server");
            MergePlan p = CustomerMerge.Plan(a, b, null, null, null);
            T.Check(p.CanMerge && p.Keep.Name == "Northwind", "rev case: they merge");
            T.Check(p.Result.AgentLocation == a.AgentLocation && p.Result.Tenant == a.Tenant && p.Result.SccmServer == a.SccmServer, "rev case: and the one that stays keeps each value as it was written");
            // Two links that differ at all are two places: one may give other rights than the other.
            Customer x = C("Northwind", Tid, Link, ""), y = C("Northwind 2", Tid, Link + "/", "");
            T.Check(!CustomerMerge.Plan(x, y, null, null, null).CanMerge, "rev case: two links that differ by a slash are not joined");
            y.AgentLocation = Link.Replace("stnorthwindtv01", "STNORTHWINDTV01");
            MergePlan links = CustomerMerge.Plan(x, y, null, null, null);
            T.Check(!links.CanMerge && string.Join(" ", links.Collisions.ToArray()).IndexOf("sig=", StringComparison.Ordinal) < 0, "rev case: nor two that differ by case, and no token is shown");
            // Names that differ by case only are one customer: no plan.
            T.Check(!CustomerMerge.Plan(C("Northwind", Tid, "", ""), C("NORTHWIND", Tid, "", ""), null, null, null).CanMerge, "rev case: one name in two spellings is one customer");
            // What is kept under a name is never joined onto itself.
            OneStore o = new OneStore();
            o.Save("CustomerCode.Northwind", "TV1-n");
            string root = V312SecASignOutTests.Folder();
            try
            {
                CustomerLocal.Join(o, o, root, "NORTHWIND", "Northwind", CustomerLocal.SignInMove.Drop);
                T.Eq("TV1-n", o.Get("CustomerCode.Northwind"), "rev case: the same name in another case is not joined onto itself");
            }
            finally { try { Directory.Delete(root, true); } catch (Exception) { } }
        }

        static void InUse()
        {
            // The one that stays is in use: it stays in use. The one that goes is in use: the other is.
            MemoryCustomerStorage s = new MemoryCustomerStorage();
            CustomerBook b = Two(s);
            b.SetCurrent("Northwind TS");
            b.Save();
            CustomerMerge.Apply(b, CustomerMerge.Plan(b.Find("Northwind"), b.Find("Northwind TS"), null, null, null), null);
            T.Check(Open(s).Current != null && Open(s).Current.Name == "Northwind TS", "rev use: the one in use stays in use");
            s = new MemoryCustomerStorage();
            b = Two(s);
            b.SetCurrent("Contoso");
            b.Save();
            CustomerMerge.Apply(b, CustomerMerge.Plan(b.Find("Northwind"), b.Find("Northwind TS"), null, null, null), null);
            T.Eq("Contoso", Open(s).Current.Name, "rev use: a third customer in use stays in use");
            // Another window chose the one that goes after the plan: this window's merge still leaves a customer in use.
            s = new MemoryCustomerStorage();
            b = Two(s);
            b.SetCurrent("Contoso");
            b.Save();
            CustomerBook other = Open(s);
            MergePlan p = CustomerMerge.Plan(b.Find("Northwind"), b.Find("Northwind TS"), null, null, null);
            other.SetCurrent("Northwind");
            other.Save();
            CustomerMerge.Apply(b, p, null);
            CustomerBook now = Open(s);
            T.Check(now.Find("Northwind") == null && now.Current != null, "rev use: the list still has one in use when another window had chosen the one that went");
        }

        static void SignedOutIsSaid()
        {
            KeptFacts a = new KeptFacts(), b = new KeptFacts();
            a.SignIn = b.SignIn = true;
            a.SignInTenantId = b.SignInTenantId = Tid;
            a.SignInAccount = "anna@northwind.example";
            b.SignInAccount = "admin@northwind.example";
            MergePlan p = CustomerMerge.Plan(C("Northwind", Tid, Share, ""), C("Northwind TS", Tid, Share, "CM01"), a, b, null);
            string all = string.Join("\n", p.Joined.ToArray());
            T.Check(p.CanMerge && p.DropSignIn, "rev sign-in: two sign-ins to one tenant: one goes");
            T.Check(all.Contains("signed out on this PC") && all.Contains("Northwind TS (admin@northwind.example)") && all.Contains("Northwind (anna@northwind.example)"), "rev sign-in: the question says which one is signed out, with both accounts");
            T.Check(p.Question.Contains("signed out on this PC"), "rev sign-in: it is in the question");
            // The account is read from what is kept.
            OneStore o = new OneStore();
            o.Save("GraphToken|Northwind", "RT");
            o.Save("GraphAccount|Northwind", "anna@northwind.example");
            o.Save("GraphTid|Northwind", Tid);
            KeptFacts k = KeptFacts.Of("Northwind", o, o, null, null, null);
            T.Check(k.SignIn && k.SignInAccount == "anna@northwind.example" && k.SignInTenantId == Tid, "rev sign-in: the account of a kept sign-in is known");
            T.Check(CustomerMerge.SignedOutLine("A", "B", "", "").IndexOf("()", StringComparison.Ordinal) < 0, "rev sign-in: no empty brackets when the account is not known");
        }

        // Use Northwind, where a customer is added by hand: nothing Northwind has is replaced.
        static void UseExisting()
        {
            Customer have = C("Northwind", "northwind.onmicrosoft.com", Link, "");
            have.Notes = "Copenhagen";
            have.AllowDownloads = true;
            have.KeepDays = 90;
            have.Live = LiveViewConfig.New("Northwind");
            Customer typed = C("Northwind Traders", "NORTHWIND.onmicrosoft.com", "", "NW-CM02");
            typed.SccmSite = "nw2";
            JoinPlan j = CustomerMerge.Join(have, typed, null, false);
            T.Check(!j.Collides && j.Result.Name == "Northwind" && j.Result.AgentLocation == Link && j.Result.Tenant == "northwind.onmicrosoft.com" && j.Result.Notes == "Copenhagen", "rev use: what the customer has stays");
            T.Check(j.Result.AllowDownloads && j.Result.KeepDays == 90 && j.Result.Live != null, "rev use: its switches, days and live view too");
            T.Check(j.Result.SccmServer == "NW-CM02" && j.Result.SccmSite == "NW2", "rev use: and it gets what it lacked");
            // Another place to send progress to is never taken over.
            typed.AgentLocation = Share;
            T.Check(CustomerMerge.Join(have, typed, null, false).Collides, "rev use: another place for the devices collides");
            // The existing object is not touched by making the plan.
            T.Check(have.SccmServer == "" && have.SccmSite == "", "rev use: the plan changes nothing by itself");
        }
    }
}
