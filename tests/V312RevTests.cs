namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text;

    // 3.1.2: what the parts do together. A new or renamed customer never takes what belongs to a customer that is there
    // but was not seen, and what cannot be read now is not deleted.
    public static class V312RevTests
    {
        sealed class Plain : ICustomerProtector
        {
            public string Protect(string plain) { return "p:" + plain; }
            public string Unprotect(string stored) { return stored.Substring(2); }
        }

        sealed class Storage : ICustomerStorage, ICustomerAside
        {
            public string Document, Aside;
            public bool FailRead;
            public string Read() { if (FailRead) throw new IOException("registry"); return Document; }
            public void Write(string document) { Document = document; }
            public void KeepAside(string document) { Aside = document; }
            public bool HasAside { get { return Aside != null; } }
        }

        // As the app keeps them: secrets are settings, and some cannot be decrypted now.
        sealed class OneStore : ISecretStore, ISettingStore
        {
            public readonly Dictionary<string, string> Raw = new Dictionary<string, string>();
            public bool Fail;
            public string Get(string name) { string v; return Raw.TryGetValue(name, out v) ? v : null; }
            public void Set(string name, string value) { if (value == null) Raw.Remove(name); else Raw[name] = value; }
            public string Load(string name) { string v = Get(name); return v == null || Fail ? "" : v.Substring(4); }
            public void Save(string name, string value) { Set(name, value == null ? null : "enc:" + value); }
        }

        static CustomerBook Open(Storage s, List<string> cleared)
        {
            CustomerBook b = new CustomerBook(s, new Plain());
            try { b.Load(); } catch (Exception) { }
            b.Added = cleared.Add;
            return b;
        }

        static Customer Make(string name)
        {
            Customer c = new Customer();
            c.Name = name;
            c.AgentLocation = @"\\server\" + name;
            return c;
        }

        public static void Run()
        {
            OtherWindow();
            NotRead();
            Undecrypted();
            LongDeployment();
            FolderReadBack();
        }

        static void OtherWindow()
        {
            Storage s = new Storage();
            List<string> none = new List<string>(), cleared = new List<string>();
            CustomerBook a = Open(s, none);
            a.Add(Make("Contoso"));
            a.Save();
            CustomerBook b = Open(s, cleared);
            // Added in the other window after this one read the list.
            a.Add(Make("Fabrikam"));
            a.Save();
            T.Check(b.NameProblem("fabrikam", null) != null && b.NameProblem("Fabrikam", b.Find("Contoso")) != null, "other window: its new customer has its name here too");
            b = Open(s, cleared);
            a.Add(Make("Woodgrove"));
            a.Save();
            bool threw = false;
            try { b.Add(Make("Woodgrove")); } catch (ArgumentException) { threw = true; }
            T.Check(threw && cleared.Count == 0, "other window: what is kept for its customer is not cleared by adding the name here");
            a.Add(Make("Northwind"));
            a.Save();
            threw = false;
            try { b.Rename("Contoso", "Northwind"); } catch (ArgumentException) { threw = true; }
            T.Check(threw && b.Find("Contoso") != null, "other window: no customer is renamed over it");
            a.Add(Make("Tailspin"));
            a.Save();
            ImportResult r = b.Import(a.Export(false));
            T.Check(r.Added == 0 && r.Updated == 5 && cleared.Count == 0, "other window: an import updates its customers");
            b.Add(Make("New"));
            T.Check(cleared.Count == 1 && cleared[0] == "New", "a new customer is still cleared of leftovers");
            b.Save();
            T.Eq(6, Open(s, none).Count, "other window: all customers are there");

            // A look at the names does not take a change of this window back, nor bring back what was removed or renamed here.
            b.Find("Contoso").Notes = "mine";
            b.Remove("Tailspin");
            b.Rename("New", "Newer");
            a = Open(s, none);
            a.Find("Contoso").Notes = "theirs";
            a.Find("Fabrikam").Notes = "theirs";
            a.Save();
            b.NameProblem("x", null);
            b.NameProblem("x", null);
            b.Save();
            a = Open(s, none);
            T.Check(a.Count == 5 && a.Find("Contoso").Notes == "mine" && a.Find("Fabrikam").Notes == "theirs" && a.Find("Tailspin") == null && a.Find("New") == null && a.Find("Newer") != null, "other window: looking twice keeps the changes of both");
            // Removed there while it is edited here: the edit stays.
            Customer edit = b.Find("Fabrikam").Copy();
            a.Remove("Fabrikam");
            a.Save();
            edit.Notes = "edited";
            b.Update("Fabrikam", edit);
            b.Save();
            T.Eq("edited", Open(s, none).Find("Fabrikam").Notes, "other window: an edit of a customer removed there is saved");
            // The customer in use was renamed there.
            b.SetCurrent("Contoso");
            b.Save();
            a = Open(s, none);
            a.Rename("Contoso", "Contoso A/S");
            a.Save();
            b.NameProblem("x", null);
            b.Save();
            T.Eq("Contoso A/S", Open(s, none).Current.Name, "other window: the customer in use stays in use under its new name");
        }

        static void NotRead()
        {
            Storage s = new Storage();
            List<string> none = new List<string>(), cleared = new List<string>();
            CustomerBook a = Open(s, none);
            T.Check(a.Read, "not read: an empty list is a list that was read");
            a.Add(Make("Contoso"));
            a.Save();
            s.FailRead = true;
            CustomerBook b = Open(s, cleared);
            b.Add(Make("Contoso"));
            T.Check(!b.Read && cleared.Count == 0, "not read: nothing is cleared for a name that may be there");
            s.FailRead = false;
            // A list that is broken: the customers are added again by hand, and find their codes.
            s.Document = "{ broken";
            b = Open(s, cleared);
            b.Add(Make("Contoso"));
            b.Save();
            b = Open(s, cleared);
            b.Add(Make("Fabrikam"));
            T.Check(b.Read && cleared.Count == 0, "broken: customers added again keep their codes");
        }

        static void Undecrypted()
        {
            string root = Path.Combine(Path.GetTempPath(), "tv312rev-" + Guid.NewGuid().ToString("N"));
            try
            {
                OneStore o = new OneStore();
                o.Save("CustomerCode.Contoso", "CODE");
                o.Save("GraphToken|Contoso", "RT");
                o.Fail = true;
                CustomerLocal.Rename(o, o, root, "Contoso", "Contoso A/S");
                o.Fail = false;
                T.Check(o.Load("CustomerCode.Contoso A/S") == "CODE" && o.Load("GraphToken|Contoso A/S") == "RT" && o.Raw.Count == 2, "undecrypted: a rename moves a customer code that cannot be decrypted now");
                CustomerLocal.Rename(o, o, root, "Contoso A/S", "Contoso");
                T.Check(o.Load("CustomerCode.Contoso") == "CODE" && o.Raw.Count == 2, "undecrypted: and one that can");

                string dir = Path.Combine(root, "References"), file = Path.Combine(dir, ReferenceStore.FileName("Contoso"));
                Directory.CreateDirectory(dir);
                File.WriteAllText(file, "{ not whole");
                CustomerLocal.Rename(o, o, root, "Contoso", "Other");
                T.Check(File.Exists(file), "undecrypted: a reference that cannot be read is not deleted by a rename");
            }
            finally { try { Directory.Delete(root, true); } catch (Exception) { } }
        }

        // The largest shape an agent writes: an app that is tried again for weeks, each time with the same long log line. It
        // compresses best of all real sessions, and must still open.
        static void LongDeployment()
        {
            Random rnd = new Random(1);
            StringBuilder line = new StringBuilder();
            for (int i = 0; i < 15000; i++) line.Append((char)('a' + rnd.Next(26)));
            Session s = new Session();
            DateTime t = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
            for (int i = 0; i < 1500; i++)
            {
                TEvent e = new TEvent();
                e.TimeUtc = t.AddSeconds(i * 1700 + rnd.Next(60));
                e.Seq = i;
                e.Source = "IME";
                e.Text = "The download failed. It is tried again.";
                e.Evidence = new Evidence(EvidenceKinds.LogLine, @"C:\ProgramData\Microsoft\IntuneManagementExtension\Logs\IntuneManagementExtension.log", rnd.Next(9000), line.ToString());
                s.Events.Add(e);
            }
            byte[] packed = AgentData.Pack(s);
            int json = Encoding.UTF8.GetByteCount(s.ToJson());
            T.Check(json > Session.FreeUnpackedBytes * 2 && json / packed.Length < Session.MaxUnpackRatio * 3 / 4, "long deployment: well below the limit (" + json / packed.Length + " times)");
            T.Eq(1500, AgentData.Unpack(packed).Events.Count, "long deployment: every event is read");

            // Many small entries: the most objects for its size.
            s = new Session();
            for (int k = 0; k < 200; k++)
            {
                Item it = new Item();
                it.Key = "win32:" + k;
                for (int i = 0; i < 400; i++) it.Info.Add(new Pair("k" + i, "1"));
                s.Items.Add(it);
            }
            for (int i = 0; i < 40000; i++) { TEvent e = new TEvent(); e.TimeUtc = t.AddSeconds(i); s.Events.Add(e); }
            T.Eq(40000, AgentData.Unpack(AgentData.Pack(s)).Events.Count, "long deployment: many small entries are read");
        }

        // What Windows can give back for the access list that was set: the flag that it was made with inheritance in mind, another
        // order, and generic rights beside the specific ones. The meaning counts, not the text.
        static void FolderReadBack()
        {
            foreach (string ok in new string[]
            {
                "D:PAI(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)(A;OICI;RC;;;S-1-3-4)",
                "D:PAI(A;OICI;0x120000;;;OW)(A;OICI;0x1f01ff;;;BA)(A;OICI;0x1f01ff;;;SY)",
                "D:PARAI(A;OICIIO;GA;;;SY)(A;;FA;;;SY)(A;OICIIO;GA;;;BA)(A;;FA;;;BA)(A;OICI;RC;;;OW)"
            }) T.Check(Admins(ok), "folder read back: accepted: " + ok);
            foreach (string no in new string[]
            {
                "D:A" + "I(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)",
                "D:PAI(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)(A;OICI;WD;;;OW)",
                "D:PAI(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)(A;CI;0x100002;;;BU)",
                "D:PAI(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)(A;OICIIO;GA;;;CO)"
            }) T.Check(!Admins(no), "folder read back: refused: " + no);
        }

        static bool Admins(string sddl)
        {
            System.Security.AccessControl.DirectorySecurity d = new System.Security.AccessControl.DirectorySecurity();
            d.SetSecurityDescriptorSddlForm(sddl.Replace(";OW)", ";S-1-3-4)"));
            // Mono does not take this from the text.
            d.SetAccessRuleProtection(sddl.StartsWith("D:P", StringComparison.Ordinal), false);
            return AdminFolderAcl.OnlyAdmins(d);
        }
    }
}
