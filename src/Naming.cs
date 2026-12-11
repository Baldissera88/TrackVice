namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Text;

    // The things Set up a customer names.
    public enum NameKind { ResourceGroup, StorageAccount, Container, IntuneScript, EntraGroup, Remediation, SccmPackage, KeyVaultSecret }

    // What a name is made from.
    public sealed class NamingContext
    {
        public string Customer;
        // An Azure region such as westeurope. Empty uses Arm.DefaultRegion.
        public string Region;
        // Such as prod or test. Empty leaves it out.
        public string Environment;
        // The customer is the organization of the person setting up.
        public bool OwnOrganization;
    }

    // The naming style: "caf", "classic" or "custom", with the prefix, suffix and templates of "custom".
    // Kept under HKCU\Software\TrackVice as Naming.Style, Naming.Prefix, Naming.Suffix and Naming.Templates. A PC that had
    // a customer or Hosted storage before 2.8.2 gets "classic" as its default, so its names stay the same; a new one "caf".
    public sealed class NamingPattern
    {
        public const string Caf = "caf", Classic = "classic", Custom = "custom";
        public static readonly string[] Styles = { Caf, Classic, Custom };
        public const string StyleKey = "Naming.Style", PrefixKey = "Naming.Prefix", SuffixKey = "Naming.Suffix", TemplatesKey = "Naming.Templates";
        // The default chosen the first time naming was read on this PC. Reset does not remove it.
        public const string DefaultKey = "Naming.Default";
        public static readonly string[] Keys = { StyleKey, PrefixKey, SuffixKey, TemplatesKey };

        public string Style;
        public string Prefix, Suffix;
        public Dictionary<NameKind, string> Templates = new Dictionary<NameKind, string>();

        // Where Load() and Save() keep the pattern, and whether this PC set up a customer or Hosted storage before.
        // The app sets both when it starts; without them Load() gives the default of a new install and Save() keeps nothing.
        public static ISettingStore Store;
        public static Func<bool> ExistingInstall;

        // A PC that used TrackVice before naming styles came: customers in the list, Hosted storage, a Key Vault for the
        // customers (whose customers may live only there), or a Set up a customer kept half way. It keeps the classic names.
        public static bool LooksExisting(int customers, bool hostedStorage, bool keyVault, bool keptSetup)
        {
            return customers > 0 || hostedStorage || keyVault || keptSetup;
        }

        public NamingPattern()
        {
            Style = Caf;
            Prefix = "";
            Suffix = "";
            foreach (KeyValuePair<NameKind, string> kv in DefaultTemplates()) Templates[kv.Key] = kv.Value;
        }

        public static NamingPattern Of(string style)
        {
            NamingPattern p = new NamingPattern();
            p.Style = Known(style) ?? Caf;
            return p;
        }

        // The templates "custom" starts with: the CAF names.
        public static Dictionary<NameKind, string> DefaultTemplates()
        {
            Dictionary<NameKind, string> d = new Dictionary<NameKind, string>();
            d[NameKind.ResourceGroup] = "rg-trackvice-{customer}-{env}-{region}";
            d[NameKind.StorageAccount] = "st{customer}tv{nn}";
            d[NameKind.IntuneScript] = ScriptNames.Legacy + ScriptNames.Separator + "{customer}";
            d[NameKind.EntraGroup] = AddCustomerRun.GroupName;
            return d;
        }

        // The kinds a custom template can name. The others are fixed (Naming.IsFixed).
        public static readonly NameKind[] Editable = { NameKind.ResourceGroup, NameKind.StorageAccount, NameKind.IntuneScript, NameKind.EntraGroup };

        static string Known(string style)
        {
            string s = (style ?? "").Trim().ToLowerInvariant();
            return Array.IndexOf(Styles, s) >= 0 ? s : null;
        }

        // The default on this PC: decided once, the first time, and kept.
        public static string DefaultStyle(ISettingStore s, bool existingInstall)
        {
            string d = s == null ? null : Known(s.Get(DefaultKey));
            if (d != null) return d;
            d = existingInstall ? Classic : Caf;
            if (s != null) s.Set(DefaultKey, d);
            return d;
        }

        public static NamingPattern Load()
        {
            bool existing = false;
            if (Store != null && ExistingInstall != null && Known(Store.Get(DefaultKey)) == null)
            {
                try { existing = ExistingInstall(); } catch (Exception) { }
            }
            return Load(Store, existing);
        }

        public static NamingPattern Load(ISettingStore s, bool existingInstall)
        {
            NamingPattern p = new NamingPattern();
            p.Style = DefaultStyle(s, existingInstall);
            if (s == null) return p;
            p.Style = Known(s.Get(StyleKey)) ?? p.Style;
            p.Prefix = Clip(s.Get(PrefixKey), 40);
            p.Suffix = Clip(s.Get(SuffixKey), 40);
            foreach (KeyValuePair<NameKind, string> kv in ReadTemplates(s.Get(TemplatesKey))) p.Templates[kv.Key] = kv.Value;
            return p;
        }

        public void Save()
        {
            Save(Store);
        }

        // Writes only what differs from the default, so the default of this PC and of the templates apply otherwise.
        public void Save(ISettingStore s)
        {
            if (s == null) return;
            string def = DefaultStyle(s, false);
            string style = Known(Style) ?? def;
            s.Set(StyleKey, style == def ? null : style);
            s.Set(PrefixKey, string.IsNullOrEmpty(Prefix) ? null : Clip(Prefix, 40));
            s.Set(SuffixKey, string.IsNullOrEmpty(Suffix) ? null : Clip(Suffix, 40));
            string t = WriteTemplates(Templates);
            s.Set(TemplatesKey, t.Length == 0 ? null : t);
        }

        static string Clip(string v, int max)
        {
            string s = v ?? "";
            return s.Length > max ? s.Substring(0, max) : s;
        }

        // Kind=template lines, only the ones that differ from the default.
        public static string WriteTemplates(Dictionary<NameKind, string> t)
        {
            StringBuilder b = new StringBuilder();
            if (t == null) return "";
            Dictionary<NameKind, string> def = DefaultTemplates();
            foreach (NameKind k in Editable)
            {
                string v;
                if (!t.TryGetValue(k, out v) || v == null) continue;
                v = v.Replace("\r", "").Replace("\n", " ");
                if (v == def[k]) continue;
                if (b.Length > 0) b.Append('\n');
                b.Append(k.ToString()).Append('=').Append(Clip(v, 200));
            }
            return b.ToString();
        }

        public static Dictionary<NameKind, string> ReadTemplates(string text)
        {
            Dictionary<NameKind, string> d = new Dictionary<NameKind, string>();
            foreach (string line in (text ?? "").Split('\n'))
            {
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                NameKind k;
                if (!Enum.TryParse(line.Substring(0, eq).Trim(), false, out k) || Array.IndexOf(Editable, k) < 0) continue;
                d[k] = Clip(line.Substring(eq + 1), 200);
            }
            return d;
        }

        public NamingPattern Copy()
        {
            NamingPattern p = new NamingPattern();
            p.Style = Style;
            p.Prefix = Prefix;
            p.Suffix = Suffix;
            p.Templates = new Dictionary<NameKind, string>(Templates);
            return p;
        }
    }

    public static class Naming
    {
        public const int MaxStorage = 24, MinStorage = 3, MaxGroup = 90, MaxContainer = 63, MinContainer = 3, MaxSecret = 127,
            MaxDisplayName = 256, MaxPackage = 50;

        // The containers the agents and the live page use. They are part of the agent contract and never change.
        public static readonly string[] Containers = { Arm.Sessions, Arm.AgentFiles, LiveViewContract.LiveContainer, LiveViewContract.WebContainer };

        // CAF style short region codes.
        static readonly string[,] RegionCodes =
        {
            { "westeurope", "weu" }, { "northeurope", "neu" }, { "swedencentral", "sdc" }, { "norwayeast", "nwe" },
            { "germanywestcentral", "gwc" }, { "francecentral", "frc" }, { "uksouth", "uks" }, { "ukwest", "ukw" },
            { "switzerlandnorth", "szn" }, { "eastus", "eus" }, { "eastus2", "eus2" }, { "centralus", "cus" },
            { "westus", "wus" }, { "westus2", "wus2" }, { "westus3", "wus3" }, { "canadacentral", "cnc" },
            { "australiaeast", "aue" }, { "southeastasia", "sea" }, { "japaneast", "jpe" }, { "denmarkeast", "dne" },
        };

        public static string RegionCode(string region)
        {
            string r = Slug(string.IsNullOrEmpty((region ?? "").Trim()) ? Arm.DefaultRegion : region, true);
            for (int i = 0; i < RegionCodes.GetLength(0); i++) if (RegionCodes[i, 0] == r) return RegionCodes[i, 1];
            return r;
        }

        // Names TrackVice never changes: the agents, offboarding and the vault find them by these names.
        public static bool IsFixed(NameKind kind)
        {
            return kind == NameKind.Container || kind == NameKind.KeyVaultSecret || kind == NameKind.Remediation || kind == NameKind.SccmPackage;
        }

        public static string FixedReason(NameKind kind)
        {
            switch (kind)
            {
                case NameKind.Container: return "The agents upload to these containers by name, so they keep their names.";
                case NameKind.KeyVaultSecret: return "Each customer in the vault is a secret named after it, so other PCs find it.";
                case NameKind.Remediation: return "TrackVice finds its remediation by this name.";
                case NameKind.SccmPackage: return "TrackVice finds its task sequence package by this name.";
            }
            return null;
        }

        public static string Suggest(NameKind kind, NamingContext ctx, NamingPattern p)
        {
            return Make(kind, ctx, p, 1);
        }

        // n is 1 for the suggestion, 2 and up for the alternatives.
        static string Make(NameKind kind, NamingContext ctx, NamingPattern p, int n)
        {
            NamingContext c = ctx ?? new NamingContext();
            string customer = (c.Customer ?? "").Trim();
            if (IsFixed(kind)) return n == 1 ? Fixed(kind, customer) : null;
            string style = p == null ? NamingPattern.Caf : (p.Style ?? NamingPattern.Caf);
            if (style == NamingPattern.Classic) return ClassicName(kind, customer, n);
            string template;
            string prefix = "", suffix = "";
            if (style == NamingPattern.Custom && p != null)
            {
                if (p.Templates == null || !p.Templates.TryGetValue(kind, out template) || string.IsNullOrEmpty((template ?? "").Trim()))
                    template = NamingPattern.DefaultTemplates()[kind];
                prefix = p.Prefix ?? "";
                suffix = p.Suffix ?? "";
            }
            else template = CafTemplate(kind);
            return Render(kind, prefix + template + suffix, c, n);
        }

        static string CafTemplate(NameKind kind)
        {
            switch (kind)
            {
                case NameKind.ResourceGroup: return "rg-trackvice-{customer}-{env}-{region}";
                case NameKind.StorageAccount: return "st{customer}tv{nn}";
                // CAF names Azure resources only: Intune and Entra ID keep TrackVice's names.
                case NameKind.IntuneScript: return ScriptNames.Legacy + ScriptNames.Separator + "{customer}";
                case NameKind.EntraGroup: return AddCustomerRun.GroupName;
            }
            return "";
        }

        static string Fixed(NameKind kind, string customer)
        {
            switch (kind)
            {
                case NameKind.Container: return Arm.Sessions;
                case NameKind.KeyVaultSecret: return VaultCustomers.SecretName(customer);
                case NameKind.Remediation: return StatusScript.Name;
                case NameKind.SccmPackage: return TsAgentPackage.Name;
            }
            return "";
        }

        // Today's names, as TrackVice 2.8.1 made them.
        static string ClassicName(NameKind kind, string customer, int n)
        {
            switch (kind)
            {
                case NameKind.ResourceGroup: return n == 1 ? StoragePlan.DefaultGroup : StoragePlan.DefaultGroup + "-" + Two(n);
                case NameKind.StorageAccount: return Arm.Suggest(customer, n - 1);
                case NameKind.IntuneScript: return n == 1 ? ScriptNames.Name(customer) : ScriptNames.Name(customer) + " " + Two(n);
                case NameKind.EntraGroup: return n == 1 ? AddCustomerRun.GroupName : AddCustomerRun.GroupName + " " + Two(n);
            }
            return "";
        }

        static string Two(int n)
        {
            return n.ToString("00", CultureInfo.InvariantCulture);
        }

        static bool Azure(NameKind kind)
        {
            return kind == NameKind.ResourceGroup || kind == NameKind.StorageAccount || kind == NameKind.Container || kind == NameKind.KeyVaultSecret;
        }

        public static int MaxLength(NameKind kind)
        {
            switch (kind)
            {
                case NameKind.ResourceGroup: return MaxGroup;
                case NameKind.StorageAccount: return MaxStorage;
                case NameKind.Container: return MaxContainer;
                case NameKind.KeyVaultSecret: return MaxSecret;
                case NameKind.SccmPackage: return MaxPackage;
            }
            return MaxDisplayName;
        }

        // Fills in {customer} {region} {env} {nn}. The customer is cut so the whole name fits; an empty token takes the
        // separator next to it along. A template without {nn} gets the number at the end for the alternatives.
        static string Render(NameKind kind, string template, NamingContext c, int n)
        {
            string t = template ?? "";
            bool hasNn = t.IndexOf("{nn}", StringComparison.OrdinalIgnoreCase) >= 0;
            string region = RegionCode(c.Region);
            string env = Slug(c.Environment, false);
            string customer = (c.Customer ?? "").Trim();
            string cust = kind == NameKind.StorageAccount ? Slug(customer, true) : Azure(kind) ? Slug(customer, false) : Display(customer);
            if (cust.Length == 0 && kind == NameKind.StorageAccount) cust = c.OwnOrganization ? "org" : "agents";
            string nn = Two(n);
            string empty = Normalize(kind, Fill(t, "", region, env, hasNn ? nn : ""));
            int room = Math.Max(1, MaxLength(kind) - empty.Length - (hasNn ? 0 : n > 1 ? 3 : 0));
            if (cust.Length > room) cust = cust.Substring(0, room).TrimEnd('-', ' ', '.');
            string s = Fill(t, cust, region, env, hasNn ? nn : "");
            if (!hasNn && n > 1) s += (Azure(kind) ? "-" : " ") + nn;
            return Normalize(kind, s);
        }

        static string Fill(string t, string customer, string region, string env, string nn)
        {
            string s = Replace(t, "{customer}", customer);
            s = Replace(s, "{region}", region);
            s = Replace(s, "{env}", env);
            s = Replace(s, "{nn}", nn);
            // An empty token leaves two separators or one at an end.
            while (s.Contains("--")) s = s.Replace("--", "-");
            while (s.Contains("__")) s = s.Replace("__", "_");
            while (s.Contains("  ")) s = s.Replace("  ", " ");
            s = s.Trim().Trim('-', '_').Trim();
            if (s.EndsWith(ScriptNames.Separator.TrimEnd(), StringComparison.Ordinal)) s = s.Substring(0, s.Length - ScriptNames.Separator.TrimEnd().Length).TrimEnd();
            return s;
        }

        static string Replace(string s, string token, string value)
        {
            int i;
            while ((i = s.IndexOf(token, StringComparison.OrdinalIgnoreCase)) >= 0) s = s.Substring(0, i) + value + s.Substring(i + token.Length);
            return s;
        }

        // Letters such as æ ø å written in ASCII: ae oe aa, and accents dropped.
        public static string Ascii(string raw)
        {
            StringBuilder b = new StringBuilder();
            foreach (char ch in (raw ?? "").Normalize(NormalizationForm.FormC))
            {
                switch (ch)
                {
                    case 'æ': b.Append("ae"); continue;
                    case 'Æ': b.Append("Ae"); continue;
                    case 'ø': b.Append("oe"); continue;
                    case 'Ø': b.Append("Oe"); continue;
                    case 'å': b.Append("aa"); continue;
                    case 'Å': b.Append("Aa"); continue;
                    case 'ä': b.Append("ae"); continue;
                    case 'Ä': b.Append("Ae"); continue;
                    case 'ö': b.Append("oe"); continue;
                    case 'Ö': b.Append("Oe"); continue;
                    case 'ü': b.Append("ue"); continue;
                    case 'Ü': b.Append("Ue"); continue;
                    case 'ß': b.Append("ss"); continue;
                }
                foreach (char d in ch.ToString().Normalize(NormalizationForm.FormD))
                    if (CharUnicodeInfo.GetUnicodeCategory(d) != UnicodeCategory.NonSpacingMark) b.Append(d);
            }
            return b.ToString();
        }

        // Lowercase ASCII letters and digits, with hyphens between words unless compact.
        static string Slug(string raw, bool compact)
        {
            StringBuilder b = new StringBuilder();
            bool dash = false;
            foreach (char ch in Ascii(raw).ToLowerInvariant())
            {
                if ((ch >= 'a' && ch <= 'z') || (ch >= '0' && ch <= '9')) { b.Append(ch); dash = false; }
                else if (!compact && !dash && b.Length > 0) { b.Append('-'); dash = true; }
            }
            return b.ToString().TrimEnd('-');
        }

        static string Display(string raw)
        {
            StringBuilder b = new StringBuilder();
            foreach (char ch in (raw ?? "")) b.Append(char.IsControl(ch) ? ' ' : ch);
            string s = b.ToString().Trim();
            while (s.Contains("  ")) s = s.Replace("  ", " ");
            return s;
        }

        public static string Normalize(NameKind kind, string raw)
        {
            string s;
            switch (kind)
            {
                case NameKind.StorageAccount:
                    s = Slug(raw, true);
                    return s.Length > MaxStorage ? s.Substring(0, MaxStorage) : s;
                case NameKind.Container:
                    s = Slug(raw, false);
                    if (s.Length > MaxContainer) s = s.Substring(0, MaxContainer).TrimEnd('-');
                    return s;
                case NameKind.ResourceGroup:
                {
                    StringBuilder b = new StringBuilder();
                    foreach (char ch in Ascii(raw).Trim().ToLowerInvariant())
                    {
                        if ((ch >= 'a' && ch <= 'z') || (ch >= '0' && ch <= '9') || ch == '-' || ch == '_' || ch == '.' || ch == '(' || ch == ')') b.Append(ch);
                        else if (char.IsWhiteSpace(ch) && b.Length > 0 && b[b.Length - 1] != '-') b.Append('-');
                    }
                    s = b.ToString();
                    if (s.Length > MaxGroup) s = s.Substring(0, MaxGroup);
                    return s.TrimEnd('.', '-');
                }
                case NameKind.KeyVaultSecret:
                {
                    StringBuilder b = new StringBuilder();
                    foreach (char ch in Ascii(raw).Trim())
                    {
                        if ((ch >= 'a' && ch <= 'z') || (ch >= 'A' && ch <= 'Z') || (ch >= '0' && ch <= '9')) b.Append(ch);
                        else if ((ch == '-' || char.IsWhiteSpace(ch) || ch == '_' || ch == '.') && b.Length > 0 && b[b.Length - 1] != '-') b.Append('-');
                    }
                    s = b.ToString();
                    if (s.Length > MaxSecret) s = s.Substring(0, MaxSecret);
                    return s.TrimEnd('-');
                }
                default:
                    s = Display(raw);
                    int max = MaxLength(kind);
                    return s.Length > max ? s.Substring(0, max).TrimEnd() : s;
            }
        }

        static string What(NameKind kind)
        {
            switch (kind)
            {
                case NameKind.ResourceGroup: return "A resource group name";
                case NameKind.StorageAccount: return "A storage account name";
                case NameKind.Container: return "A container name";
                case NameKind.IntuneScript: return "A platform script name";
                case NameKind.EntraGroup: return "A group name";
                case NameKind.Remediation: return "A remediation name";
                case NameKind.SccmPackage: return "A package name";
                case NameKind.KeyVaultSecret: return "A secret name";
            }
            return "A name";
        }

        public static string Problem(NameKind kind, string name)
        {
            string n = name ?? "";
            string what = What(kind);
            switch (kind)
            {
                case NameKind.StorageAccount:
                    if (n.Length < MinStorage || n.Length > MaxStorage) return what + " has 3 to 24 characters.";
                    foreach (char ch in n) if (!((ch >= 'a' && ch <= 'z') || (ch >= '0' && ch <= '9'))) return what + " has only lowercase letters and digits.";
                    return null;
                case NameKind.ResourceGroup:
                    if (n.Length < 1 || n.Length > MaxGroup) return what + " has 1 to 90 characters.";
                    foreach (char ch in n)
                        if (!(char.IsLetterOrDigit(ch) || ch == '-' || ch == '_' || ch == '.' || ch == '(' || ch == ')'))
                            return what + " has only letters, digits, hyphens, underscores, periods and parentheses.";
                    if (n.EndsWith(".", StringComparison.Ordinal)) return what + " cannot end with a period.";
                    return null;
                case NameKind.Container:
                    if (n.Length < MinContainer || n.Length > MaxContainer) return what + " has 3 to 63 characters.";
                    foreach (char ch in n) if (!((ch >= 'a' && ch <= 'z') || (ch >= '0' && ch <= '9') || ch == '-')) return what + " has only lowercase letters, digits and hyphens.";
                    if (n[0] == '-' || n[n.Length - 1] == '-') return what + " starts and ends with a letter or digit.";
                    if (n.Contains("--")) return what + " cannot have two hyphens in a row.";
                    return null;
                case NameKind.KeyVaultSecret:
                    if (n.Length < 1 || n.Length > MaxSecret) return what + " has 1 to 127 characters.";
                    foreach (char ch in n) if (!((ch >= 'a' && ch <= 'z') || (ch >= 'A' && ch <= 'Z') || (ch >= '0' && ch <= '9') || ch == '-')) return what + " has only letters, digits and hyphens.";
                    return null;
                default:
                {
                    int max = MaxLength(kind);
                    if (n.Trim().Length == 0) return what + " cannot be empty.";
                    if (n.Length > max) return what + " has at most " + max + " characters.";
                    if (n != n.Trim()) return what + " cannot start or end with a space.";
                    foreach (char ch in n) if (char.IsControl(ch)) return what + " cannot have tabs or line breaks.";
                    return null;
                }
            }
        }

        // The next names to try when the suggestion is taken: 02, 03 and on. Fixed names have none.
        public static List<string> Alternatives(NameKind kind, NamingContext ctx, NamingPattern p, int n)
        {
            List<string> l = new List<string>();
            if (IsFixed(kind)) return l;
            string first = Suggest(kind, ctx, p);
            for (int i = 2; l.Count < n && i < 100; i++)
            {
                string s = Make(kind, ctx, p, i);
                if (string.IsNullOrEmpty(s) || s == first || l.Contains(s) || Problem(kind, s) != null) continue;
                l.Add(s);
            }
            return l;
        }

        // The suggestion, or the first alternative that is not taken. Unknown counts as free: the step that makes it says.
        public static string FirstFree(NameKind kind, NamingContext ctx, NamingPattern p, INameAvailability check, int tries)
        {
            string s = Suggest(kind, ctx, p);
            if (check == null || IsFixed(kind) || check.Check(kind, s).State != NameState.Taken) return s;
            foreach (string a in Alternatives(kind, ctx, p, tries)) if (check.Check(kind, a).State != NameState.Taken) return a;
            return s;
        }
    }

    public enum NameState { Free, Exists, Taken, Unknown }

    // The answer of an availability check. Exists: there is one with this name that TrackVice can use, such as a resource
    // group, a platform script or a group. Taken: the name cannot be used for a new one. Unknown: not checked or not readable.
    public sealed class NameCheck
    {
        public NameState State;
        public string Reason;

        public static NameCheck Of(NameState s, string reason)
        {
            NameCheck c = new NameCheck();
            c.State = s;
            c.Reason = reason;
            return c;
        }
    }

    // Whether a name is free: storage accounts in all of Azure, resource groups in the subscription, scripts and groups in the tenant.
    public interface INameAvailability
    {
        NameCheck Check(NameKind kind, string name);
    }

    // Asks Azure Resource Manager and Microsoft Graph with the sign-ins of Set up a customer. Either can be null.
    public sealed class CloudNameAvailability : INameAvailability
    {
        readonly Arm arm;
        readonly string subscription;
        readonly IntuneSetup intune;
        readonly IWeb graphWeb;
        readonly Func<string> graphToken;

        public CloudNameAvailability(Arm arm, string subscription, IntuneSetup intune) : this(arm, subscription, intune, null, null)
        {
        }

        // graphWeb and graphToken read remediations; without them remediations are not checked.
        public CloudNameAvailability(Arm arm, string subscription, IntuneSetup intune, IWeb graphWeb, Func<string> graphToken)
        {
            this.arm = arm;
            this.subscription = subscription;
            this.intune = intune;
            this.graphWeb = graphWeb;
            this.graphToken = graphToken;
        }

        public NameCheck Check(NameKind kind, string name)
        {
            string rule = Naming.Problem(kind, name);
            if (rule != null) return NameCheck.Of(NameState.Taken, rule);
            try
            {
                switch (kind)
                {
                    case NameKind.StorageAccount:
                        if (arm == null || string.IsNullOrEmpty(subscription)) break;
                        string p = arm.NameProblem(subscription, name);
                        return p == null ? NameCheck.Of(NameState.Free, null) : NameCheck.Of(NameState.Taken, p);
                    case NameKind.ResourceGroup:
                    {
                        if (arm == null || string.IsNullOrEmpty(subscription)) break;
                        WebReply r = arm.Send("GET", "/subscriptions/" + Uri.EscapeDataString(subscription) + "/resourcegroups/" + Uri.EscapeDataString(name) + "?api-version=" + Arm.GroupApi, null);
                        if (r.Status == 204 || r.Status == 200) return NameCheck.Of(NameState.Exists, "The resource group " + name + " is there already in this subscription. TrackVice puts the storage account in it.");
                        if (r.Status == 404) return NameCheck.Of(NameState.Free, null);
                        return NameCheck.Of(NameState.Unknown, "Azure did not say whether the resource group is there (HTTP " + r.Status + ").");
                    }
                    case NameKind.IntuneScript:
                        if (intune == null) break;
                        return intune.FindScript(name) == null ? NameCheck.Of(NameState.Free, null)
                            : NameCheck.Of(NameState.Exists, "A platform script named " + name + " is in Intune already.");
                    case NameKind.EntraGroup:
                        if (intune == null) break;
                        return intune.FindGroup(name) == null ? NameCheck.Of(NameState.Free, null)
                            : NameCheck.Of(NameState.Exists, "A group named " + name + " is in Entra ID already.");
                    case NameKind.Remediation:
                        if (graphWeb == null || graphToken == null) break;
                        return RemediationThere(name) ? NameCheck.Of(NameState.Exists, "A remediation named " + name + " is in Intune already.") : NameCheck.Of(NameState.Free, null);
                }
            }
            catch (SetupException ex) { return NameCheck.Of(NameState.Unknown, ex.Message); }
            catch (Exception ex) { return NameCheck.Of(NameState.Unknown, "The check did not finish: " + ex.Message); }
            return NameCheck.Of(NameState.Unknown, null);
        }

        bool RemediationThere(string name)
        {
            string url = IntuneLookup.RemediationsUrl;
            for (int page = 0; page < 20 && !string.IsNullOrEmpty(url); page++)
            {
                WebReply r = graphWeb.Send(WebCall.Json("GET", url, graphToken(), null));
                if (r.Status != 200) throw IntuneSetup.Fail(r, "read the remediations");
                List<object> v = ImeJson.Get(r.Json, "value") as List<object>;
                if (v != null)
                    foreach (object o in v)
                        if (string.Equals(Http.Str(o as Dictionary<string, object>, "displayName"), name, StringComparison.OrdinalIgnoreCase)) return true;
                url = IntuneSetup.NextLink(r.Json);
            }
            return false;
        }
    }

    // For tests and the demo: names set as taken or there already.
    public sealed class FakeNameAvailability : INameAvailability
    {
        public readonly HashSet<string> Taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public readonly HashSet<string> There = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public readonly List<string> Asked = new List<string>();

        public NameCheck Check(NameKind kind, string name)
        {
            Asked.Add(kind + ":" + name);
            string rule = Naming.Problem(kind, name);
            if (rule != null) return NameCheck.Of(NameState.Taken, rule);
            if (Taken.Contains(kind + ":" + name) || Taken.Contains(name)) return NameCheck.Of(NameState.Taken, "The name " + name + " is taken.");
            if (There.Contains(kind + ":" + name) || There.Contains(name)) return NameCheck.Of(NameState.Exists, name + " is there already.");
            return NameCheck.Of(NameState.Free, null);
        }
    }
}
