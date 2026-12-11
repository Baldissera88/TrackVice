namespace TrackVice
{
    using System;
    using System.Runtime.Serialization;

    // The names Set up a customer chose for what it made for a customer: kept with the customer, in the export and in the
    // Key Vault, so that a later run, Publish agent update, Check my setup and Remove everything use and find them.
    // Empty fields: the names of 2.8.1 (rg-trackvice, <customer>trackvice, TrackVice agent · <customer>,
    // TrackVice - Autopilot devices).
    [DataContract(Name = "Names", Namespace = "")]
    public sealed class CustomerNames
    {
        [DataMember(Order = 1, EmitDefaultValue = false)] public string ResourceGroup = "";
        [DataMember(Order = 2, EmitDefaultValue = false)] public string StorageAccount = "";
        [DataMember(Order = 3, EmitDefaultValue = false)] public string ScriptTitle = "";
        [DataMember(Order = 4, EmitDefaultValue = false)] public string GroupName = "";
        [DataMember(Order = 5, EmitDefaultValue = false)] public string GroupId = "";

        public bool IsEmpty
        {
            get { return ResourceGroup.Length == 0 && StorageAccount.Length == 0 && ScriptTitle.Length == 0 && GroupName.Length == 0 && GroupId.Length == 0; }
        }

        public static bool Same(CustomerNames a, CustomerNames b)
        {
            if (a == null || a.IsEmpty) return b == null || b.IsEmpty;
            if (b == null) return false;
            return a.ResourceGroup == b.ResourceGroup && a.StorageAccount == b.StorageAccount && a.ScriptTitle == b.ScriptTitle && a.GroupName == b.GroupName && a.GroupId == b.GroupId;
        }

        public CustomerNames Copy()
        {
            return (CustomerNames)MemberwiseClone();
        }

        public string Get(NameKind kind)
        {
            switch (kind)
            {
                case NameKind.ResourceGroup: return ResourceGroup;
                case NameKind.StorageAccount: return StorageAccount;
                case NameKind.IntuneScript: return ScriptTitle;
                case NameKind.EntraGroup: return GroupName;
            }
            return "";
        }

        // Sets a name; one that breaks the rules of its kind is not kept.
        public void Set(NameKind kind, string name)
        {
            string v = (name ?? "").Trim();
            if (v.Length > 0 && Naming.Problem(kind, v) != null) return;
            switch (kind)
            {
                case NameKind.ResourceGroup: ResourceGroup = v; break;
                case NameKind.StorageAccount: StorageAccount = v.ToLowerInvariant(); break;
                case NameKind.IntuneScript: ScriptTitle = v; break;
                case NameKind.EntraGroup: GroupName = v; break;
            }
        }

        // A copy with only what such a name may look like, or null when nothing is left. From a file or a vault too.
        public static CustomerNames Checked(CustomerNames n)
        {
            if (n == null) return null;
            CustomerNames c = new CustomerNames();
            c.Set(NameKind.ResourceGroup, n.ResourceGroup);
            c.Set(NameKind.StorageAccount, n.StorageAccount);
            c.Set(NameKind.IntuneScript, n.ScriptTitle);
            c.Set(NameKind.EntraGroup, n.GroupName);
            c.GroupId = GraphClient.IsGuid(n.GroupId) ? n.GroupId.Trim() : "";
            return c.IsEmpty ? null : c;
        }

        // Fills what this one lacks from other: names on this PC win.
        public static CustomerNames Fill(CustomerNames mine, CustomerNames other)
        {
            if (other == null) return mine;
            CustomerNames m = mine == null ? new CustomerNames() : mine.Copy();
            if (m.ResourceGroup.Length == 0) m.ResourceGroup = other.ResourceGroup;
            if (m.StorageAccount.Length == 0) m.StorageAccount = other.StorageAccount;
            if (m.ScriptTitle.Length == 0) m.ScriptTitle = other.ScriptTitle;
            if (m.GroupName.Length == 0) { m.GroupName = other.GroupName; m.GroupId = other.GroupId; }
            return m.IsEmpty ? null : m;
        }

        // The title of the customer's platform script: the chosen one, else TrackVice agent · <customer>.
        public static string ScriptTitleOf(Customer c)
        {
            if (c == null) return "";
            return c.Names != null && c.Names.ScriptTitle.Length > 0 ? c.Names.ScriptTitle : ScriptNames.Name(c.Name);
        }

        // The title for a customer by name in a book, or TrackVice agent · <customer>.
        public static string ScriptTitleOf(CustomerBook book, string customer)
        {
            Customer c = book != null ? book.Find(customer) : null;
            return c != null ? ScriptTitleOf(c) : ScriptNames.Name(customer);
        }
    }
}
