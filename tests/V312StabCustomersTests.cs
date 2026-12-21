namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text;

    // 3.1.2: a storage link that cannot be decrypted now is kept, and two windows keep each other's customers.
    public static class V312StabCustomersTests
    {
        const string LinkA = "https://a.blob.core.windows.net/c?sv=1&sig=aaa", LinkB = "https://b.blob.core.windows.net/c?sv=1&sig=bbb";

        // Like Windows: the same text is never encrypted to the same value twice, and decrypting can fail.
        sealed class Protector : ICustomerProtector
        {
            public bool Fail;
            static int n;
            public string Protect(string plain) { return (++n) + ":" + Convert.ToBase64String(Encoding.UTF8.GetBytes(plain)); }
            public string Unprotect(string stored)
            {
                if (Fail) throw new InvalidOperationException("DPAPI");
                return Encoding.UTF8.GetString(Convert.FromBase64String(stored.Substring(stored.IndexOf(':') + 1)));
            }
        }

        sealed class Storage : ICustomerStorage, ICustomerAside
        {
            public string Document, Aside;
            public bool FailRead, FailWrite;
            public int Writes;
            public string Read() { if (FailRead) throw new IOException("registry"); return Document; }
            public void Write(string document) { if (FailWrite) return; Document = document; Writes++; }
            public void KeepAside(string document) { Aside = document; }
            public bool HasAside { get { return Aside != null; } }
        }

        static readonly Protector Win = new Protector();

        static CustomerBook Open(Storage s)
        {
            CustomerBook b = new CustomerBook(s, Win);
            b.Load();
            return b;
        }

        static Customer Make(string name, string link)
        {
            Customer c = new Customer();
            c.Name = name; c.AgentLocation = link;
            return c;
        }

        static Storage Two()
        {
            Storage s = new Storage();
            CustomerBook b = new CustomerBook(s, Win);
            b.Add(Make("Contoso", LinkA));
            b.Add(Make("Fabrikam", LinkB));
            b.Save();
            return s;
        }

        public static void Run()
        {
            Win.Fail = false;
            Undecrypted();
            TwoWindows();
            Unreadable();
        }

        static void Undecrypted()
        {
            Storage s = Two();
            Win.Fail = true;
            CustomerBook b = Open(s);
            T.Check(b.Find("Contoso").AgentLocation == "" && b.Find("Contoso").UnreadLink != null, "undecrypted: the link reads as empty, and what is stored is kept");
            b.SetCurrent("Fabrikam");
            b.Save();
            Customer edit = b.Find("Contoso").Copy();
            edit.Notes = "changed";
            b.Update("Contoso", edit);
            edit = Make("Fabrikam", "");
            b.Update("Fabrikam", edit);
            b.Save();
            Win.Fail = false;
            CustomerBook r = Open(s);
            T.Eq(LinkA, r.Find("Contoso").AgentLocation, "undecrypted: the link is there again when Windows can decrypt it");
            T.Eq(LinkB, r.Find("Fabrikam").AgentLocation, "undecrypted: also after other details were edited");
            T.Check(r.Find("Contoso").Notes == "changed" && r.Current.Name == "Fabrikam", "undecrypted: and the changes are saved");

            // A new link takes its place, and clearing that one clears it.
            Win.Fail = true;
            b = Open(s);
            b.Find("Contoso").AgentLocation = LinkB;
            b.Save();
            b.Find("Contoso").AgentLocation = "";
            b.Save();
            Win.Fail = false;
            r = Open(s);
            T.Check(r.Find("Contoso").AgentLocation == "" && r.Find("Fabrikam").AgentLocation == LinkB, "undecrypted: a link that was entered and cleared stays cleared");
            T.Check(!s.Document.Contains("sig=") && !b.Export(false).Contains("Protected"), "undecrypted: no link in plain text, and none in an export");
        }

        static void TwoWindows()
        {
            Storage s = Two();
            CustomerBook a = Open(s), b = Open(s);
            b.Add(Make("NewCustomer", LinkB));
            Customer e = b.Find("Fabrikam").Copy();
            e.Notes = "from B";
            b.Update("Fabrikam", e);
            b.Save();
            Customer shown = a.Find("Fabrikam");
            a.SetCurrent("Fabrikam");
            a.Save();
            CustomerBook r = Open(s);
            T.Eq(3, r.Count, "two windows: the customer added in the other one is kept");
            T.Eq(LinkB, r.Find("NewCustomer").AgentLocation, "two windows: with its link");
            T.Check(r.Find("Fabrikam").Notes == "from B" && r.Current.Name == "Fabrikam", "two windows: an edit there and a switch here are both kept");
            T.Check(a.Find("NewCustomer") != null && ReferenceEquals(shown, a.Find("Fabrikam")) && shown.Notes == "from B", "two windows: this window knows them, on the same objects");

            // Removed there, renamed there, and changed in both.
            b = Open(s);
            b.Remove("NewCustomer");
            b.Rename("Contoso", "Contoso A/S");
            b.Find("Fabrikam").Notes = "again B";
            b.Save();
            a.Find("Fabrikam").Notes = "again A";
            a.Save();
            r = Open(s);
            T.Check(r.Count == 2 && r.Find("NewCustomer") == null && r.Find("Contoso") == null && r.Find("Contoso A/S").AgentLocation == LinkA, "two windows: removed and renamed customers do not come back");
            T.Eq("again A", r.Find("Fabrikam").Notes, "two windows: changed in both, the last one saved counts");

            // The customer in use of the other window stays when this one only edits, and this window keeps its own.
            a = Open(s); b = Open(s);
            b.SetCurrent("Contoso A/S");
            b.Save();
            a.Find("Fabrikam").Notes = "x";
            a.Save();
            a.Find("Fabrikam").Notes = "y";
            a.Save();
            T.Check(Open(s).Current.Name == "Contoso A/S" && a.Current.Name == "Fabrikam", "two windows: an edit does not change the customer in use of the other window");
            // Switched to one that the other window removed.
            b.Remove("Fabrikam");
            b.Save();
            a.SetCurrent("Fabrikam");
            a.Save();
            T.Check(a.Find("Fabrikam") == null && a.Current == null && Open(s).Current.Name == "Contoso A/S", "two windows: a customer removed there is gone here too");
        }

        static void Unreadable()
        {
            Storage s = Two();
            string before = s.Document;
            s.FailRead = true;
            CustomerBook b = new CustomerBook(s, Win);
            try { b.Load(); } catch (IOException) { }
            b.Add(Make("New", LinkA));
            bool threw = false;
            try { b.Save(); } catch (IOException) { threw = true; }
            T.Check(threw && s.Document == before, "unreadable: nothing is written over customers that could not be read");
            s.FailRead = false;
            b.Save();
            T.Check(b.Count == 3 && Open(s).Count == 3, "unreadable: once they can be read, all are kept");

            s.Document = "{ broken";
            b = new CustomerBook(s, Win);
            try { b.Load(); } catch (InvalidDataException) { }
            b.Add(Make("New", LinkA));
            b.Save();
            T.Check(s.Aside == "{ broken" && Open(s).Count == 1, "broken: the old text is kept aside");

            // A write that Windows refused: the change is not taken back by the next save.
            s = Two();
            b = Open(s);
            b.Find("Contoso").Notes = "mine";
            s.FailWrite = true;
            b.Save();
            s.FailWrite = false;
            CustomerBook o = Open(s);
            o.Find("Fabrikam").Notes = "theirs";
            o.Save();
            b.Save();
            CustomerBook r = Open(s);
            T.Check(r.Find("Contoso").Notes == "mine" && r.Find("Fabrikam").Notes == "theirs", "a refused write: the change is saved the next time");
        }
    }
}
