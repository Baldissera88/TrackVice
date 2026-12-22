namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Runtime.Serialization;
    using System.Runtime.Serialization.Json;
    using System.Text;

    // The connection details of one customer: an Intune tenant, where its agents upload to and an SCCM site.
    public sealed class Customer
    {
        public string Name = "";
        // The SAS link of the storage container or a folder. It is a credential.
        public string AgentLocation = "";
        // The encrypted link as it is stored, when Windows could not decrypt it now. It is written back as it is for as
        // long as no other link is entered: it can work again later, such as after a password reset.
        internal string UnreadLink;
        public string Tenant = "";
        public string GraphClientId = "";
        public string SccmServer = "";
        public string SccmSite = "";
        public string Notes = "";
        // Allows the Download item for scripts and app details. Off until it is turned on for this customer.
        public bool AllowDownloads;
        // Download without the question first. Off means TrackVice asks before each download.
        public bool DownloadsWithoutAsking;
        // TrackVice Live for this customer: on or off, the salt and what viewers see. Null when it was never turned on.
        public LiveViewConfig Live;
        // The names Set up a customer chose (CustomerNames), or null for the names of 2.8.1.
        public CustomerNames Names;
        // How long sessions and logs (30, 90, 180 or 365) and Live view summaries (7 or 30) are kept in the customer's
        // storage. 0: never chosen, so 30 and 7 days as before 2.9.2 (Retention).
        public int KeepDays, LiveKeepDays;

        public Customer Copy()
        {
            Customer c = (Customer)MemberwiseClone();
            c.Live = Live == null ? null : Live.Copy();
            c.Names = Names == null ? null : Names.Copy();
            return c;
        }

        public bool LiveOn
        {
            get { return Live != null && Live.On; }
        }

        public bool IsEmpty
        {
            get { return Blank(AgentLocation) && Blank(Tenant) && Blank(GraphClientId) && Blank(SccmServer) && Blank(SccmSite) && Blank(Notes); }
        }

        // True when a Graph sign-in made for a may be used for b. An empty tenant means the tenant of
        // whichever account signs in, so it is never taken to be the same.
        public static bool SameSignIn(Customer a, Customer b)
        {
            if (a == null || b == null) return false;
            if (Blank(a.Tenant) || Blank(b.Tenant)) return false;
            return string.Equals(a.Tenant.Trim(), b.Tenant.Trim(), StringComparison.OrdinalIgnoreCase)
                && string.Equals(Norm(a.GraphClientId), Norm(b.GraphClientId), StringComparison.OrdinalIgnoreCase);
        }

        static string Norm(string s)
        {
            return (s ?? "").Trim().Trim('{', '}');
        }

        internal static bool Blank(string s)
        {
            return string.IsNullOrEmpty(s) || s.Trim().Length == 0;
        }

        internal void Fix()
        {
            Name = (Name ?? "").Trim();
            AgentLocation = (AgentLocation ?? "").Trim();
            Tenant = (Tenant ?? "").Trim();
            GraphClientId = (GraphClientId ?? "").Trim();
            SccmServer = (SccmServer ?? "").Trim();
            SccmSite = (SccmSite ?? "").Trim().ToUpperInvariant();
            Notes = Notes ?? "";
            KeepDays = Retention.CleanSession(KeepDays);
            LiveKeepDays = Retention.CleanLive(LiveKeepDays);
        }
    }

    // Where the customer document of this Windows user is kept.
    public interface ICustomerStorage
    {
        // Null when nothing has been saved yet.
        string Read();
        void Write(string document);
    }

    // A storage that can keep a document that is no list of customers under another name before it is written over.
    public interface ICustomerAside
    {
        void KeepAside(string document);
        // A document was kept aside: there may be customers whose names are not in the list any more.
        bool HasAside { get; }
    }

    // A storage that can keep a copy of the customers document as it is, before two customers are merged. The copy holds
    // what the document holds, encrypted the same way.
    public interface ICustomerBackup
    {
        void Backup(string document);
    }

    // Encrypts the credential parts of a customer before they are stored.
    public interface ICustomerProtector
    {
        string Protect(string plain);
        string Unprotect(string stored);
    }

    public sealed class MemoryCustomerStorage : ICustomerStorage, ICustomerBackup
    {
        public string Document;
        public readonly List<string> Backups = new List<string>();

        public void Backup(string document) { Backups.Add(document); }

        public string Read() { return Document; }
        public void Write(string document) { Document = document; }
    }

    // Windows DPAPI for the current user: only this user on this computer can read it back.
    public sealed class DpapiProtector : ICustomerProtector
    {
        public string Protect(string plain)
        {
            byte[] enc = System.Security.Cryptography.ProtectedData.Protect(Encoding.UTF8.GetBytes(plain ?? ""), null, System.Security.Cryptography.DataProtectionScope.CurrentUser);
            return Convert.ToBase64String(enc);
        }

        public string Unprotect(string stored)
        {
            byte[] plain = System.Security.Cryptography.ProtectedData.Unprotect(Convert.FromBase64String(stored), null, System.Security.Cryptography.DataProtectionScope.CurrentUser);
            return Encoding.UTF8.GetString(plain);
        }
    }

    // What a value from a customers file, a Key Vault secret or a customer code may look like. Such a file can come from
    // anyone, and TrackVice connects to what it names with the Windows account and the sign-ins of the person using it.
    public static class CustomerRules
    {
        public const int MaxName = 80, MaxNotes = 4000, MaxLocation = 4096, MaxCustomers = 2000;
        // Characters in a document that is read as an import.
        public const int MaxDocument = 4 * 1024 * 1024;

        // Control characters, the characters that turn the reading direction and so show a text as another one, the
        // ones that are not seen at all, so two names look the same, and half of a character outside the basic plane.
        public static bool Odd(string s)
        {
            if (s == null) return false;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (OddChar(c)) return true;
                if (char.IsHighSurrogate(c) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1]))
                {
                    if (Txt.UnseenPair(c, s[i + 1])) return true;
                    i++;
                }
                else if (char.IsSurrogate(c)) return true;
            }
            return false;
        }

        static bool OddChar(char c)
        {
            return char.IsControl(c) || c == '\u2028' || c == '\u2029' || Txt.Unseen(c);
        }

        // The text without its odd characters. lines keeps tabs and line breaks.
        public static string Strip(string s, bool lines, int max)
        {
            StringBuilder b = new StringBuilder();
            if (s == null) return "";
            for (int i = 0; i < s.Length && b.Length < max; i++)
            {
                char c = s[i];
                if (lines && (c == '\r' || c == '\n' || c == '\t')) { b.Append(c); continue; }
                if (OddChar(c)) continue;
                if (char.IsHighSurrogate(c) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1]))
                {
                    char low = s[++i];
                    if (!Txt.UnseenPair(c, low) && b.Length + 2 <= max) b.Append(c).Append(low);
                    continue;
                }
                if (char.IsSurrogate(c)) continue;
                b.Append(c);
            }
            return b.ToString();
        }

        public static bool NameOk(string s)
        {
            return !Customer.Blank(s) && s.Trim().Length <= MaxName && !Odd(s);
        }

        // A tenant ID or a domain.
        public static bool TenantOk(string s)
        {
            return HostLike(s, false);
        }

        public static bool ClientIdOk(string s)
        {
            Guid g;
            return !string.IsNullOrEmpty(s) && Guid.TryParse(s.Trim().Trim('{', '}'), out g);
        }

        // A computer name, a DNS name or an IPv4 address: nothing that reads as a path or a WMI namespace.
        public static bool ServerOk(string s)
        {
            return HostLike(s, true);
        }

        static bool HostLike(string s, bool underscore)
        {
            if (string.IsNullOrEmpty(s) || s.Length > 253) return false;
            foreach (char c in s)
            {
                bool ok = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '.' || c == '-' || (underscore && c == '_');
                if (!ok) return false;
            }
            return s[0] != '.' && s[0] != '-';
        }

        // A site code is three letters or digits. It becomes part of a WMI namespace.
        public static bool SiteOk(string s)
        {
            if (string.IsNullOrEmpty(s) || s.Length != 3) return false;
            foreach (char c in s) if (!((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9'))) return false;
            return true;
        }

        // An https address without a user name in it, or a full folder path: a share or a drive.
        public static bool LocationOk(string s)
        {
            if (string.IsNullOrEmpty(s) || s.Length > MaxLocation || Odd(s)) return false;
            if (s.IndexOf("://", StringComparison.Ordinal) >= 0 || s.StartsWith("http", StringComparison.OrdinalIgnoreCase)) return HttpsOk(s);
            // \\server\share. Not \\?\ or \\.\, which reach devices, pipes and other paths the dialog does not show as such.
            if (s.StartsWith(@"\\", StringComparison.Ordinal)) return s.Length > 2 && s[2] != '\\' && s[2] != '?' && s[2] != '.';
            return s.Length >= 3 && ((s[0] >= 'a' && s[0] <= 'z') || (s[0] >= 'A' && s[0] <= 'Z')) && s[1] == ':' && s[2] == '\\';
        }

        // A well-formed https address: no other scheme, no user name or password before the host, no spaces.
        public static bool HttpsOk(string s)
        {
            if (string.IsNullOrEmpty(s) || s.Length > MaxLocation || Odd(s)) return false;
            if (!s.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) return false;
            foreach (char c in s) if (char.IsWhiteSpace(c) || c == '\\' || c == '"' || c == '\'' || c == '<' || c == '>' || c == '`') return false;
            int end = s.IndexOfAny(new char[] { '/', '?', '#' }, 8);
            string authority = end < 0 ? s.Substring(8) : s.Substring(8, end - 8);
            if (authority.Length == 0 || authority.IndexOf('@') >= 0) return false;
            Uri u;
            if (!Uri.TryCreate(s, UriKind.Absolute, out u)) return false;
            return u.Scheme == Uri.UriSchemeHttps && u.Host.Length > 0 && u.UserInfo.Length == 0;
        }

        // Where a location points, without the SAS token: safe to show.
        public static string Where(string location)
        {
            string s = location ?? "";
            if (!s.StartsWith("http", StringComparison.OrdinalIgnoreCase)) return ShareMask.Text(s);
            int q = s.IndexOfAny(new char[] { '?', '#', '&' });
            // A link written without its "?" still has no token shown: what is left is masked as any shared text.
            return ShareMask.Text(q >= 0 ? s.Substring(0, q) : s);
        }

        // Notes are free text: line breaks stay, other control characters go, and a very long text is cut.
        public static string CleanNotes(string s)
        {
            return string.IsNullOrEmpty(s) ? "" : Strip(s, true, MaxNotes);
        }
    }

    [DataContract(Name = "Customer", Namespace = "")]
    sealed class CustomerRecord
    {
        [DataMember(Order = 1)] public string Name;
        [DataMember(Order = 2, EmitDefaultValue = false)] public string Tenant;
        [DataMember(Order = 3, EmitDefaultValue = false)] public string GraphClientId;
        [DataMember(Order = 4, EmitDefaultValue = false)] public string SccmServer;
        [DataMember(Order = 5, EmitDefaultValue = false)] public string SccmSite;
        [DataMember(Order = 6, EmitDefaultValue = false)] public string AgentLocation;
        [DataMember(Order = 7, EmitDefaultValue = false)] public string AgentLocationProtected;
        [DataMember(Order = 8, EmitDefaultValue = false)] public string Notes;
        [DataMember(Order = 9, EmitDefaultValue = false)] public bool AllowDownloads;
        [DataMember(Order = 10, EmitDefaultValue = false)] public bool DownloadsWithoutAsking;
        [DataMember(Order = 11, EmitDefaultValue = false)] public LiveViewConfig Live;
        [DataMember(Order = 12, EmitDefaultValue = false)] public CustomerNames Names;
        [DataMember(Order = 13, EmitDefaultValue = false)] public int KeepDays;
        [DataMember(Order = 14, EmitDefaultValue = false)] public int LiveKeepDays;
    }

    [DataContract(Name = "Customers", Namespace = "")]
    sealed class CustomerDocument
    {
        [DataMember(Order = 1)] public string Kind;
        [DataMember(Order = 2)] public int Version;
        [DataMember(Order = 3, EmitDefaultValue = false)] public string Current;
        [DataMember(Order = 4, EmitDefaultValue = false)] public string Note;
        [DataMember(Order = 5)] public bool IncludesStorageLinks;
        [DataMember(Order = 6)] public List<CustomerRecord> Customers;
    }

    public sealed class ImportResult
    {
        public int Added, Updated;
        public bool HadLinks;
        // Values the file had that were left out because they are not what such a value looks like.
        public int Ignored;
        // What TrackVice would connect to that it does not connect to now, one line each, without any SAS token.
        public List<string> Connections = new List<string>();
    }

    // The saved customers of this Windows user, and which one is in use.
    public sealed class CustomerBook
    {
        public const string DefaultName = "Default";
        const string DocKind = "TrackVice customers";
        readonly ICustomerStorage storage;
        readonly ICustomerProtector protector;
        readonly List<Customer> list = new List<Customer>();
        string current;
        // The document as it was last read or written here, and what each customer and the one in use were then. Save
        // tells from them what was changed in this window, and what another TrackVice window changed.
        string known, knownCurrent, storedCurrent;
        readonly Dictionary<string, string> knownCustomers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public CustomerBook(ICustomerStorage storage, ICustomerProtector protector)
        {
            this.storage = storage;
            this.protector = protector;
        }

        // Sorted by name.
        public List<Customer> All
        {
            get
            {
                List<Customer> l = new List<Customer>(list);
                l.Sort(delegate (Customer a, Customer b) { return string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase); });
                return l;
            }
        }

        public int Count
        {
            get { return list.Count; }
        }

        public Customer Current
        {
            get { return Find(current); }
        }

        public void SetCurrent(string name)
        {
            Customer c = Find(name);
            current = c == null ? null : c.Name;
        }

        public Customer Find(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            string n = name.Trim();
            foreach (Customer c in list) if (string.Equals(c.Name, n, StringComparison.OrdinalIgnoreCase)) return c;
            return null;
        }

        // Null when the name can be used, otherwise what is wrong with it.
        public string NameProblem(string name, Customer except)
        {
            string n = (name ?? "").Trim();
            // A customer that another TrackVice window added has its name too.
            Sync();
            if (n.Length == 0) return "Enter a name for the customer.";
            if (n.Length > 80) return "The name is too long. Use at most 80 characters.";
            Customer other = Find(n);
            if (other != null && other != except) return "There is already a customer called " + other.Name + ".";
            return null;
        }

        // Told the name of each new customer, before anything is kept for it. Not told when the customers kept on this PC
        // could not be read: then a customer by that name may be there, and what is kept for it must stay.
        public Action<string> Added;

        // True when the list holds the customers kept on this PC, and not nothing because they could not be read.
        public bool Read { get; private set; }

        // Takes over what another TrackVice window saved since this one last read or wrote. Nothing is written, and what was
        // changed here and not saved stays. False when the customers kept on this PC cannot be read.
        bool Sync()
        {
            string there;
            try { there = storage.Read(); }
            catch (Exception) { return false; }
            if (string.IsNullOrEmpty(there) || there == known) return true;
            CustomerDocument other;
            try { other = Parse(there); }
            catch (InvalidDataException) { return false; }
            Merge(other);
            // From here on the other window's document is what changes are told from.
            known = there;
            knownCustomers.Clear();
            foreach (Customer t in Stored(other)) knownCustomers[t.Name] = Text(t);
            Read = true;
            return true;
        }

        bool NothingAside
        {
            get
            {
                ICustomerAside a = storage as ICustomerAside;
                try { return a == null || !a.HasAside; }
                catch (Exception) { return false; }
            }
        }

        public Customer Add(Customer details)
        {
            Customer c = details.Copy();
            c.Fix();
            string p = NameProblem(c.Name, null);
            if (p != null) throw new ArgumentException(p);
            bool isNew = Added != null && Sync() && NothingAside;
            list.Add(c);
            if (Current == null) current = c.Name;
            if (isNew) Added(c.Name);
            return c;
        }

        public void Rename(string oldName, string newName)
        {
            Customer c = Find(oldName);
            if (c == null) throw new ArgumentException("There is no customer called " + oldName + ".");
            string p = NameProblem(newName, c);
            if (p != null) throw new ArgumentException(p);
            if (!list.Contains(c)) list.Add(c);
            bool wasCurrent = current != null && string.Equals(current, c.Name, StringComparison.OrdinalIgnoreCase);
            c.Name = newName.Trim();
            if (wasCurrent) current = c.Name;
        }

        // Replaces every detail of the customer called name, its name too.
        public Customer Update(string name, Customer details)
        {
            Customer c = Find(name);
            if (c == null) throw new ArgumentException("There is no customer called " + name + ".");
            Customer d = details.Copy();
            d.Fix();
            string p = NameProblem(d.Name, c);
            if (p != null) throw new ArgumentException(p);
            // Removed in another window since: it is changed here, so it stays, as at Save.
            if (!list.Contains(c)) list.Add(c);
            bool wasCurrent = current != null && string.Equals(current, c.Name, StringComparison.OrdinalIgnoreCase);
            string unread = d.AgentLocation.Length > 0 ? null : d.UnreadLink ?? c.UnreadLink;
            Take(c, d);
            c.UnreadLink = unread;
            if (wasCurrent) current = c.Name;
            return c;
        }

        // Every detail of d, on the same object: the windows that show c keep it.
        static void Take(Customer c, Customer d)
        {
            c.Name = d.Name;
            c.AgentLocation = d.AgentLocation;
            c.UnreadLink = d.UnreadLink;
            c.Tenant = d.Tenant;
            c.GraphClientId = d.GraphClientId;
            c.SccmServer = d.SccmServer;
            c.SccmSite = d.SccmSite;
            c.Notes = d.Notes;
            c.AllowDownloads = d.AllowDownloads;
            c.DownloadsWithoutAsking = d.DownloadsWithoutAsking;
            c.Live = d.Live == null ? null : d.Live.Copy();
            c.Names = CustomerNames.Checked(d.Names);
            c.KeepDays = d.KeepDays;
            c.LiveKeepDays = d.LiveKeepDays;
        }

        // Keeps the customers document as it is saved now as a backup. False when the storage keeps none, the document
        // cannot be read or the copy cannot be written: then nothing that needs a backup is done.
        public bool Backup()
        {
            ICustomerBackup b = storage as ICustomerBackup;
            if (b == null) return false;
            try
            {
                string doc = storage.Read();
                if (string.IsNullOrEmpty(doc)) return false;
                b.Backup(doc);
                return true;
            }
            catch (Exception) { return false; }
        }

        // Takes over what another TrackVice window saved since, as Save does, without writing. False when the customers
        // kept on this PC cannot be read now.
        public bool Refresh()
        {
            return Sync();
        }

        // True when the last Save put the list where it is kept. False when Windows refused the write.
        public bool Saved { get; private set; }

        // True when the two hold the same in every detail that is saved.
        public static bool Same(Customer a, Customer b)
        {
            if (a == null || b == null) return a == b;
            Customer x = a.Copy(), y = b.Copy();
            x.Fix();
            y.Fix();
            return Text(x) == Text(y);
        }

        public bool Remove(string name)
        {
            Customer c = Find(name);
            if (c == null) return false;
            list.Remove(c);
            if (current != null && string.Equals(current, c.Name, StringComparison.OrdinalIgnoreCase)) current = null;
            return true;
        }

        // Reads the saved document. False when nothing was saved yet.
        public bool Load()
        {
            list.Clear();
            current = null;
            known = knownCurrent = storedCurrent = null;
            knownCustomers.Clear();
            Read = false;
            string doc = storage.Read();
            if (string.IsNullOrEmpty(doc)) { Read = true; return false; }
            CustomerDocument d = Parse(doc);
            list.AddRange(Stored(d));
            SetCurrent(d.Current);
            Remember(doc, current);
            return true;
        }

        // The customers of a saved document.
        List<Customer> Stored(CustomerDocument d)
        {
            List<Customer> l = new List<Customer>();
            HashSet<string> names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (d.Customers == null) return l;
            foreach (CustomerRecord r in d.Customers)
            {
                Customer c = FromRecord(r);
                if (r != null && !string.IsNullOrEmpty(r.AgentLocationProtected))
                {
                    try { c.AgentLocation = protector.Unprotect(r.AgentLocationProtected); }
                    catch (Exception)
                    {
                        c.AgentLocation = "";
                        c.UnreadLink = r.AgentLocationProtected;
                    }
                }
                if (c.Name.Length == 0 || !names.Add(c.Name)) continue;
                l.Add(c);
            }
            return l;
        }

        // The document is read again first, so customers that another TrackVice window added, changed or removed since are
        // taken over; a customer changed in both windows is saved as it is here. Throws when the document cannot be read:
        // nothing is written over what is not known.
        public void Save()
        {
            Saved = false;
            using (DataLock.Enter("customers", 2000))
            {
                string wanted = current;
                bool chosen = !string.Equals(current, knownCurrent, StringComparison.OrdinalIgnoreCase);
                string there = storage.Read();
                if (!string.IsNullOrEmpty(there) && there != known)
                {
                    CustomerDocument other = null;
                    try { other = Parse(there); }
                    catch (InvalidDataException) { }
                    if (other != null) Merge(other);
                    else
                    {
                        ICustomerAside aside = storage as ICustomerAside;
                        if (aside != null) aside.KeepAside(there);
                    }
                }
                // The one in use of the other window stays in the document when this window did not choose another one.
                Customer use = Current;
                if (!chosen || (wanted != null && Find(wanted) == null)) use = Find(storedCurrent) ?? use;
                CustomerDocument d = NewDocument();
                d.Current = use == null ? null : use.Name;
                foreach (Customer c in All)
                {
                    CustomerRecord r = ToRecord(c);
                    if (c.AgentLocation.Length > 0) r.AgentLocationProtected = protector.Protect(c.AgentLocation);
                    else r.AgentLocationProtected = Empty(c.UnreadLink);
                    d.Customers.Add(r);
                }
                string doc = Write(d);
                storage.Write(doc);
                // Windows may refuse the write: then what was changed here still counts as changed at the next save.
                if (storage.Read() != doc) return;
                foreach (Customer c in list) if (c.AgentLocation.Length > 0) c.UnreadLink = null;
                Remember(doc, d.Current);
                Saved = true;
            }
        }

        void Remember(string doc, string stored)
        {
            known = doc;
            Read = true;
            storedCurrent = stored;
            knownCurrent = current;
            knownCustomers.Clear();
            foreach (Customer c in list) knownCustomers[c.Name] = Text(c);
        }

        // Everything that is saved of a customer, to see whether it changed. It holds the link: it stays in memory.
        static string Text(Customer c)
        {
            CustomerDocument d = NewDocument();
            CustomerRecord r = ToRecord(c);
            r.AgentLocation = Empty(c.AgentLocation);
            r.AgentLocationProtected = c.AgentLocation.Length > 0 ? null : Empty(c.UnreadLink);
            d.Customers.Add(r);
            return Write(d);
        }

        void Merge(CustomerDocument other)
        {
            Dictionary<string, Customer> theirs = new Dictionary<string, Customer>(StringComparer.OrdinalIgnoreCase);
            foreach (Customer t in Stored(other)) theirs[t.Name] = t;
            foreach (Customer c in new List<Customer>(list))
            {
                string was;
                // Added, renamed or changed here.
                if (!knownCustomers.TryGetValue(c.Name, out was) || was != Text(c)) continue;
                Customer t;
                if (theirs.TryGetValue(c.Name, out t)) Take(c, t);
                // The name in use is kept: Save then knows that this window did not choose another customer.
                else list.Remove(c);
            }
            foreach (Customer t in theirs.Values)
                if (Find(t.Name) == null && !knownCustomers.ContainsKey(t.Name)) list.Add(t);
            storedCurrent = other.Current;
        }

        // On first run, the single set of values TrackVice kept before becomes the customer Default.
        public bool Migrate(Customer legacy)
        {
            if (storage.Read() != null || list.Count > 0) return false;
            if (legacy == null || legacy.IsEmpty)
            {
                Save();
                return false;
            }
            Customer c = legacy.Copy();
            c.Name = DefaultName;
            Add(c);
            current = c.Name;
            Save();
            return true;
        }

        // The storage links are credentials, so they are only written when asked for.
        public string Export(bool includeLinks)
        {
            CustomerDocument d = NewDocument();
            d.IncludesStorageLinks = includeLinks;
            d.Note = includeLinks
                ? "This file holds the storage links of the agents. Anyone who has it can read what the agents uploaded."
                : "The storage links of the agents are left out. Export with Include the storage links to keep them.";
            foreach (Customer c in All)
            {
                CustomerRecord r = ToRecord(c);
                if (includeLinks && c.AgentLocation.Length > 0) r.AgentLocation = c.AgentLocation;
                d.Customers.Add(r);
            }
            return Write(d);
        }

        // Adds the customers of an export. A customer with a name that exists already gets the details
        // the file has; an empty value in the file leaves the saved one as it is. The file may come from anyone:
        // a value that is not what it should be is left out, and a file never turns downloads on.
        public ImportResult Import(string json)
        {
            if (json != null && json.Length > CustomerRules.MaxDocument) throw new InvalidDataException("This customers file is too large.");
            CustomerDocument d = Parse(json);
            // Customers another window added are updated by the file, not added once more.
            Sync();
            ImportResult res = new ImportResult();
            if (d.Customers == null) return res;
            if (d.Customers.Count > CustomerRules.MaxCustomers) throw new InvalidDataException("This customers file has too many customers.");
            foreach (CustomerRecord r in d.Customers)
            {
                if (r == null || !CustomerRules.NameOk(r.Name)) continue;
                Customer c = FromRecord(r);
                if (c.Name.Length == 0 || c.Name.Length > CustomerRules.MaxName) continue;
                // A file never turns downloads on. It is turned on in Settings on this PC.
                c.AllowDownloads = false;
                c.DownloadsWithoutAsking = false;
                if (c.AgentLocation.Length > 0 && !CustomerRules.LocationOk(c.AgentLocation)) { c.AgentLocation = ""; res.Ignored++; }
                if (c.Tenant.Length > 0 && !CustomerRules.TenantOk(c.Tenant)) { c.Tenant = ""; res.Ignored++; }
                if (c.GraphClientId.Length > 0 && !CustomerRules.ClientIdOk(c.GraphClientId)) { c.GraphClientId = ""; res.Ignored++; }
                if (c.SccmServer.Length > 0 && !CustomerRules.ServerOk(c.SccmServer)) { c.SccmServer = ""; res.Ignored++; }
                if (c.SccmSite.Length > 0 && !CustomerRules.SiteOk(c.SccmSite)) { c.SccmSite = ""; res.Ignored++; }
                c.Notes = CustomerRules.CleanNotes(c.Notes);
                if (c.AgentLocation.Length > 0) res.HadLinks = true;
                Customer have = Find(c.Name);
                Connection(res, c.Name, "agent uploads read from", have == null ? "" : have.AgentLocation, c.AgentLocation, true);
                Connection(res, c.Name, "Intune tenant", have == null ? "" : have.Tenant, c.Tenant, false);
                Connection(res, c.Name, "sign-in with the app", have == null ? "" : have.GraphClientId, c.GraphClientId, false);
                Connection(res, c.Name, "SCCM server", have == null ? "" : have.SccmServer, c.SccmServer, false);
                if (have == null)
                {
                    Add(c);
                    res.Added++;
                    continue;
                }
                if (c.AgentLocation.Length > 0) have.AgentLocation = c.AgentLocation;
                if (c.Tenant.Length > 0) have.Tenant = c.Tenant;
                if (c.GraphClientId.Length > 0) have.GraphClientId = c.GraphClientId;
                if (c.SccmServer.Length > 0) have.SccmServer = c.SccmServer;
                if (c.SccmSite.Length > 0) have.SccmSite = c.SccmSite;
                if (c.Notes.Length > 0) have.Notes = c.Notes;
                // The live view settings follow the file only where this PC has none: they say what is in the storage.
                if (c.Live != null && have.Live == null) have.Live = c.Live;
                // So do the days kept: they say what the rules in the customer's storage do.
                if (c.KeepDays > 0 && have.KeepDays == 0) have.KeepDays = c.KeepDays;
                if (c.LiveKeepDays > 0 && have.LiveKeepDays == 0) have.LiveKeepDays = c.LiveKeepDays;
                // The names fill in what this PC does not know: the ones here win.
                have.Names = CustomerNames.Fill(have.Names, c.Names);
                res.Updated++;
            }
            return res;
        }

        // What Import would do with this file, without doing it: the counts, and in Connections every place the
        // customers would connect to that they do not connect to now. Ask before importing when there are any.
        public ImportResult Preview(string json)
        {
            Sync();
            CustomerBook scratch = new CustomerBook(new MemoryCustomerStorage(), new PlainProtector());
            foreach (Customer c in list) scratch.list.Add(c.Copy());
            scratch.current = current;
            return scratch.Import(json);
        }

        static void Connection(ImportResult res, string customer, string what, string now, string next, bool link)
        {
            if (string.IsNullOrEmpty(next) || string.Equals(now ?? "", next, StringComparison.OrdinalIgnoreCase)) return;
            string show = link ? CustomerRules.Where(next) : next;
            string was = string.IsNullOrEmpty(now) ? "" : link ? CustomerRules.Where(now) : now;
            string line = customer + ": " + what + " " + show;
            if (was.Length > 0) line += string.Equals(was, show, StringComparison.OrdinalIgnoreCase) ? " (another link to the same place)" : " (now " + was + ")";
            res.Connections.Add(line);
        }

        // Made-up customers for the demo and for screenshots.
        public static CustomerBook Demo()
        {
            CustomerBook b = new CustomerBook(new MemoryCustomerStorage(), new PlainProtector());
            Customer a = new Customer();
            a.Name = "Contoso";
            a.Tenant = "contoso.onmicrosoft.com";
            a.AgentLocation = "https://contosoagents.blob.core.windows.net/trackvice?sv=2024-11-04&sp=rl&sig=demo";
            a.SccmServer = "CM01.contoso.com";
            a.SccmSite = "CTO";
            a.Notes = "Autopilot pre-provisioning in the Copenhagen office.";
            b.Add(a);
            Customer f = new Customer();
            f.Name = "Fabrikam";
            f.Tenant = "fabrikam.onmicrosoft.com";
            f.GraphClientId = "6f1d3c2a-8b4e-4f7a-9c0d-2e5b7a1f3c94";
            f.AgentLocation = @"\\FS01\TrackVice$\Uploads";
            b.Add(f);
            Customer w = new Customer();
            w.Name = "Woodgrove Bank";
            w.SccmServer = "SCCM.woodgrove.local";
            w.SccmSite = "WGB";
            b.Add(w);
            b.SetCurrent("Contoso");
            return b;
        }

        sealed class PlainProtector : ICustomerProtector
        {
            public string Protect(string plain) { return plain; }
            public string Unprotect(string stored) { return stored; }
        }

        static CustomerDocument NewDocument()
        {
            CustomerDocument d = new CustomerDocument();
            d.Kind = DocKind;
            d.Version = 1;
            d.Customers = new List<CustomerRecord>();
            return d;
        }

        static CustomerRecord ToRecord(Customer c)
        {
            CustomerRecord r = new CustomerRecord();
            r.Name = c.Name;
            r.Tenant = Empty(c.Tenant);
            r.GraphClientId = Empty(c.GraphClientId);
            r.SccmServer = Empty(c.SccmServer);
            r.SccmSite = Empty(c.SccmSite);
            r.Notes = Empty(c.Notes);
            r.AllowDownloads = c.AllowDownloads;
            r.DownloadsWithoutAsking = c.DownloadsWithoutAsking;
            r.Live = c.Live == null ? null : c.Live.Copy();
            r.Names = CustomerNames.Checked(c.Names);
            r.KeepDays = Retention.CleanSession(c.KeepDays);
            r.LiveKeepDays = Retention.CleanLive(c.LiveKeepDays);
            return r;
        }

        static Customer FromRecord(CustomerRecord r)
        {
            Customer c = new Customer();
            if (r != null)
            {
                c.Name = r.Name;
                c.Tenant = r.Tenant;
                c.GraphClientId = r.GraphClientId;
                c.SccmServer = r.SccmServer;
                c.SccmSite = r.SccmSite;
                c.AgentLocation = r.AgentLocation;
                c.Notes = r.Notes;
                c.AllowDownloads = r.AllowDownloads;
                c.DownloadsWithoutAsking = r.DownloadsWithoutAsking;
                c.Live = LiveViewConfig.Checked(r.Live);
                c.Names = CustomerNames.Checked(r.Names);
                c.KeepDays = r.KeepDays;
                c.LiveKeepDays = r.LiveKeepDays;
            }
            c.Fix();
            return c;
        }

        static string Empty(string s)
        {
            return string.IsNullOrEmpty(s) ? null : s;
        }

        static DataContractJsonSerializer Serializer()
        {
            return new DataContractJsonSerializer(typeof(CustomerDocument));
        }

        static string Write(CustomerDocument d)
        {
            using (MemoryStream ms = new MemoryStream())
            {
                using (System.Xml.XmlDictionaryWriter w = JsonReaderWriterFactory.CreateJsonWriter(ms, Encoding.UTF8, false, true))
                {
                    Serializer().WriteObject(w, d);
                    w.Flush();
                }
                return Encoding.UTF8.GetString(ms.ToArray());
            }
        }

        // The names of every customer in a customers file, read the way Import reads them (a record without a name is
        // an empty name), or null when the text is not a customers file. A check of what a file holds must use this and
        // not another reader of JSON: two readers can disagree on a member that is there twice or in another case.
        public static List<string> NamesIn(string json)
        {
            if (json != null && json.Length > CustomerRules.MaxDocument) return null;
            CustomerDocument d;
            try { d = Parse(json); }
            catch (InvalidDataException) { return null; }
            List<string> names = new List<string>();
            if (d.Customers == null) return names;
            foreach (CustomerRecord r in d.Customers) names.Add(r == null ? "" : FromRecord(r).Name);
            return names;
        }

        static CustomerDocument Parse(string json)
        {
            CustomerDocument d;
            try
            {
                using (MemoryStream ms = new MemoryStream(Encoding.UTF8.GetBytes(json ?? "")))
                    d = (CustomerDocument)Serializer().ReadObject(ms);
            }
            catch (Exception) { d = null; }
            if (d == null || d.Kind != DocKind) throw new InvalidDataException("This is not a list of TrackVice customers.");
            return d;
        }
    }
}
