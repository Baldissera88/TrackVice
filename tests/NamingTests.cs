namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;

    public static class NamingTests
    {
        public static void Run()
        {
            Rules();
            Normalizing();
            Styles();
            Custom();
            Alternatives();
            Defaults();
            Persistence();
            Availability();
            Catalog();
        }

        static NamingContext Ctx(string customer, string region, string env)
        {
            NamingContext c = new NamingContext();
            c.Customer = customer;
            c.Region = region;
            c.Environment = env;
            return c;
        }

        static void Valid(NameKind k, string name)
        {
            T.Eq(null, Naming.Problem(k, name), "naming: " + k + " '" + name + "' is valid");
        }

        static void Invalid(NameKind k, string name)
        {
            T.Check(Naming.Problem(k, name) != null, "naming: " + k + " '" + name + "' is not valid");
        }

        static void Rules()
        {
            foreach (string s in new[] { "abc", "contosotrackvice", "st0123456789012345678901", "stcontosotv01", "a1b" }) Valid(NameKind.StorageAccount, s);
            foreach (string s in new[] { "", "ab", "st01234567890123456789012", "Contoso", "st-contoso", "st_contoso", "stæble", "st contoso", null }) Invalid(NameKind.StorageAccount, s);
            T.Check(Naming.Problem(NameKind.StorageAccount, "ab").Contains("3 to 24"), "naming: storage length reason");
            T.Check(Naming.Problem(NameKind.StorageAccount, "ABC").Contains("lowercase"), "naming: storage case reason");

            foreach (string s in new[] { "rg-trackvice", "a", "RG_Test.(1)", "rg-trackvice-contoso-weu", "rg-kø", new string('r', 90) }) Valid(NameKind.ResourceGroup, s);
            foreach (string s in new[] { "", "rg.", "rg trackvice", "rg/x", "rg#1", new string('r', 91), "rg*" }) Invalid(NameKind.ResourceGroup, s);
            T.Check(Naming.Problem(NameKind.ResourceGroup, "rg.").Contains("period"), "naming: resource group period reason");

            foreach (string s in new[] { "trackvice", "trackvice-agent", "trackvice-live", "trackvice-web", "abc", "a-b-c", "123", new string('c', 63) }) Valid(NameKind.Container, s);
            foreach (string s in new[] { "ab", "-abc", "abc-", "a--b", "TrackVice", "track_vice", "track vice", new string('c', 64), "" }) Invalid(NameKind.Container, s);
            T.Check(Naming.Problem(NameKind.Container, "a--b").Contains("two hyphens"), "naming: container double hyphen reason");

            foreach (string s in new[] { "tv-contoso", "A", "Secret-1", new string('s', 127) }) Valid(NameKind.KeyVaultSecret, s);
            foreach (string s in new[] { "", "tv_contoso", "tv contoso", "tv.x", new string('s', 128), "tv-æ" }) Invalid(NameKind.KeyVaultSecret, s);

            foreach (NameKind k in new[] { NameKind.IntuneScript, NameKind.EntraGroup, NameKind.Remediation })
            {
                Valid(k, "TrackVice agent · Contoso");
                Valid(k, "TrackVice - Autopilot devices");
                Valid(k, "Kø & Søn (prod)");
                Valid(k, new string('x', 256));
                Invalid(k, "");
                Invalid(k, "   ");
                Invalid(k, " leading");
                Invalid(k, "a\tb");
                Invalid(k, "a\nb");
                Invalid(k, new string('x', 257));
            }
            Valid(NameKind.SccmPackage, "TrackVice agent");
            Invalid(NameKind.SccmPackage, new string('p', 51));

            // Every name the app makes today passes its own rules.
            foreach (string c in Naming.Containers) Valid(NameKind.Container, c);
            Valid(NameKind.ResourceGroup, StoragePlan.DefaultGroup);
            Valid(NameKind.StorageAccount, Arm.Suggest("Contoso", 0));
            T.Eq(Arm.NameRule("Abc") == null, Naming.Problem(NameKind.StorageAccount, "Abc") == null, "naming: same storage rule as Arm.NameRule");
        }

        static void Normalizing()
        {
            T.Eq("blaabaerkoebenhavn", Naming.Normalize(NameKind.StorageAccount, "Blåbær København"), "naming: storage æøå");
            T.Eq("aeoeaa", Naming.Normalize(NameKind.StorageAccount, "ÆØÅ"), "naming: storage capital æøå");
            T.Eq("mullerstrasse", Naming.Normalize(NameKind.StorageAccount, "Müllerstraße").Replace("ue", "u"), "naming: storage umlaut and ß");
            T.Eq("cafe", Naming.Normalize(NameKind.StorageAccount, "Café"), "naming: accents dropped");
            T.Eq(24, Naming.Normalize(NameKind.StorageAccount, new string('a', 40)).Length, "naming: storage clamp");
            T.Eq("", Naming.Normalize(NameKind.StorageAccount, null), "naming: null normalizes to empty");
            T.Eq("rg-koege-kommune", Naming.Normalize(NameKind.ResourceGroup, "  rg Køge  Kommune "), "naming: resource group spaces and æøå");
            T.Eq("rg-x", Naming.Normalize(NameKind.ResourceGroup, "rg-x..."), "naming: resource group no trailing period");
            T.Eq(90, Naming.Normalize(NameKind.ResourceGroup, new string('r', 120)).Length, "naming: resource group clamp");
            T.Eq("fk-distribution", Naming.Normalize(NameKind.Container, "--FK  Distribution--"), "naming: container hyphens");
            T.Eq(null, Naming.Problem(NameKind.Container, Naming.Normalize(NameKind.Container, "a -- b")), "naming: normalized container is valid");
            T.Eq("Fabrikam-Oest", Naming.Normalize(NameKind.KeyVaultSecret, "Fabrikam Øst"), "naming: secret");
            T.Eq("Kø & Søn", Naming.Normalize(NameKind.IntuneScript, "  Kø \t &  Søn "), "naming: display names keep æøå and collapse spaces");
            T.Eq(50, Naming.Normalize(NameKind.SccmPackage, new string('p', 80)).Length, "naming: package clamp");
            foreach (string raw in new[] { "Blåbær København A/S", "   ", "x", "!!!", new string('ø', 100), "Fabrikam (Test) Ltd." })
                foreach (NameKind k in new[] { NameKind.ResourceGroup, NameKind.KeyVaultSecret })
                {
                    string n = Naming.Normalize(k, raw);
                    T.Check(n.Length == 0 || Naming.Problem(k, n) == null, "naming: normalized " + k + " of '" + raw + "' is valid or empty");
                }
        }

        static void Styles()
        {
            NamingPattern caf = NamingPattern.Of("caf"), classic = NamingPattern.Of("classic");
            NamingContext c = Ctx("Contoso", "westeurope", "");
            T.Eq("rg-trackvice-contoso-weu", Naming.Suggest(NameKind.ResourceGroup, c, caf), "naming: caf resource group");
            T.Eq("rg-trackvice-contoso-prod-neu", Naming.Suggest(NameKind.ResourceGroup, Ctx("Contoso", "northeurope", "Prod"), caf), "naming: caf resource group with env");
            T.Eq("rg-trackvice-contoso-weu", Naming.Suggest(NameKind.ResourceGroup, Ctx("Contoso", "", null), caf), "naming: caf default region");
            T.Eq("stcontosotv01", Naming.Suggest(NameKind.StorageAccount, c, caf), "naming: caf storage");
            T.Eq("stkoegekommunetv01", Naming.Suggest(NameKind.StorageAccount, Ctx("Køge Kommune", "", ""), caf), "naming: caf storage æøå");
            string longName = Naming.Suggest(NameKind.StorageAccount, Ctx("Fabrikam International Holdings", "", ""), caf);
            T.Eq("stfabrikaminternatiotv01", longName, "naming: caf storage keeps tv01 when the customer is long");
            T.Eq(null, Naming.Problem(NameKind.StorageAccount, longName), "naming: long caf storage valid");
            T.Eq("trackvice", Naming.Suggest(NameKind.Container, c, caf), "naming: caf container fixed");
            T.Eq("TrackVice agent · Contoso", Naming.Suggest(NameKind.IntuneScript, c, caf), "naming: caf script");
            T.Eq("TrackVice - Autopilot devices", Naming.Suggest(NameKind.EntraGroup, c, caf), "naming: caf group");
            T.Eq("weu", Naming.RegionCode("West Europe"), "naming: region code from display name");
            T.Eq("sdc", Naming.RegionCode("swedencentral"), "naming: region sweden");
            T.Eq("brazilsouth", Naming.RegionCode("brazilsouth"), "naming: unknown region kept");

            T.Eq("rg-trackvice", Naming.Suggest(NameKind.ResourceGroup, c, classic), "naming: classic resource group");
            T.Eq("contosotrackvice", Naming.Suggest(NameKind.StorageAccount, c, classic), "naming: classic storage");
            T.Eq(Arm.Suggest("Køge Kommune", 0), Naming.Suggest(NameKind.StorageAccount, Ctx("Køge Kommune", "", ""), classic), "naming: classic storage as Arm.Suggest");
            T.Eq(ScriptNames.Name("Contoso"), Naming.Suggest(NameKind.IntuneScript, c, classic), "naming: classic script");
            T.Eq(AddCustomerRun.GroupName, Naming.Suggest(NameKind.EntraGroup, c, classic), "naming: classic group");
            T.Eq(ScriptNames.Legacy, Naming.Suggest(NameKind.IntuneScript, Ctx("", "", ""), caf), "naming: script without a customer");

            foreach (NamingPattern p in new[] { caf, classic, NamingPattern.Of("custom") })
            {
                T.Eq("trackvice", Naming.Suggest(NameKind.Container, c, p), "naming: container fixed in " + p.Style);
                T.Eq(VaultCustomers.SecretName("Contoso"), Naming.Suggest(NameKind.KeyVaultSecret, c, p), "naming: secret fixed in " + p.Style);
                T.Eq(StatusScript.Name, Naming.Suggest(NameKind.Remediation, c, p), "naming: remediation fixed in " + p.Style);
                T.Eq(TsAgentPackage.Name, Naming.Suggest(NameKind.SccmPackage, c, p), "naming: package fixed in " + p.Style);
                T.Eq(Naming.Suggest(NameKind.StorageAccount, c, p), Naming.Suggest(NameKind.StorageAccount, c, p), "naming: deterministic in " + p.Style);
                foreach (NameKind k in Enum.GetValues(typeof(NameKind)))
                    foreach (string cust in new[] { "Contoso", "Blåbær København A/S", "", "x", new string('Z', 200), "ab--cd..", "Fabrikam (Test)" })
                    {
                        string s = Naming.Suggest(k, Ctx(cust, "germanywestcentral", "test"), p);
                        T.Eq(null, Naming.Problem(k, s), "naming: " + p.Style + " " + k + " for '" + cust + "' is valid: " + s);
                    }
            }
            NamingContext own = Ctx("", "", "");
            own.OwnOrganization = true;
            T.Eq("storgtv01", Naming.Suggest(NameKind.StorageAccount, own, caf), "naming: own organization without a name");
            T.Check(Naming.IsFixed(NameKind.Container) && !Naming.IsFixed(NameKind.StorageAccount), "naming: fixed kinds");
            T.Check(Naming.FixedReason(NameKind.Container) != null, "naming: fixed reason");
            T.Eq(4, Naming.Containers.Length, "naming: four fixed containers");
        }

        static void Custom()
        {
            NamingPattern p = NamingPattern.Of("custom");
            NamingContext c = Ctx("Contoso", "westeurope", "prod");
            T.Eq("rg-trackvice-contoso-prod-weu", Naming.Suggest(NameKind.ResourceGroup, c, p), "naming: custom starts with caf templates");
            p.Templates[NameKind.ResourceGroup] = "{customer}-{env}-tv-{region}-rg";
            p.Templates[NameKind.StorageAccount] = "{customer}{env}{nn}";
            p.Templates[NameKind.IntuneScript] = "Agent for {customer} ({env})";
            p.Templates[NameKind.EntraGroup] = "SG-{customer}-Autopilot";
            T.Eq("contoso-prod-tv-weu-rg", Naming.Suggest(NameKind.ResourceGroup, c, p), "naming: custom resource group");
            T.Eq("contosoprod01", Naming.Suggest(NameKind.StorageAccount, c, p), "naming: custom storage");
            T.Eq("Agent for Contoso (prod)", Naming.Suggest(NameKind.IntuneScript, c, p), "naming: custom script");
            T.Eq("SG-Contoso-Autopilot", Naming.Suggest(NameKind.EntraGroup, c, p), "naming: custom group");
            p.Prefix = "x";
            p.Suffix = "-z";
            T.Eq("xcontoso-prod-tv-weu-rg-z", Naming.Suggest(NameKind.ResourceGroup, c, p), "naming: prefix and suffix");
            T.Eq("xcontosoprod01z", Naming.Suggest(NameKind.StorageAccount, c, p), "naming: prefix and suffix normalized in storage");
            T.Eq("trackvice", Naming.Suggest(NameKind.Container, c, p), "naming: custom does not touch containers");
            p.Templates[NameKind.ResourceGroup] = "  ";
            T.Eq("xrg-trackvice-contoso-prod-weu-z", Naming.Suggest(NameKind.ResourceGroup, c, p), "naming: empty template uses the default");
            p.Prefix = "";
            p.Suffix = "";
            p.Templates[NameKind.ResourceGroup] = "rg-{customer}-{env}";
            T.Eq("rg-contoso", Naming.Suggest(NameKind.ResourceGroup, Ctx("Contoso", "", ""), p), "naming: empty env token takes its hyphen");
            p.Templates[NameKind.StorageAccount] = "{CUSTOMER}tv";
            T.Eq("contosotv", Naming.Suggest(NameKind.StorageAccount, c, p), "naming: tokens ignore case");
        }

        static void Alternatives()
        {
            NamingContext c = Ctx("Contoso", "westeurope", "");
            List<string> a = Naming.Alternatives(NameKind.StorageAccount, c, NamingPattern.Of("caf"), 3);
            T.Eq("stcontosotv02,stcontosotv03,stcontosotv04", string.Join(",", a.ToArray()), "naming: caf storage alternatives");
            a = Naming.Alternatives(NameKind.StorageAccount, c, NamingPattern.Of("classic"), 2);
            T.Eq("contosotrackvice1,contosotrackvice2", string.Join(",", a.ToArray()), "naming: classic storage alternatives as before");
            a = Naming.Alternatives(NameKind.ResourceGroup, c, NamingPattern.Of("caf"), 2);
            T.Eq("rg-trackvice-contoso-weu-02,rg-trackvice-contoso-weu-03", string.Join(",", a.ToArray()), "naming: resource group alternatives");
            a = Naming.Alternatives(NameKind.EntraGroup, c, NamingPattern.Of("caf"), 1);
            T.Eq("TrackVice - Autopilot devices 02", a[0], "naming: group alternative");
            T.Eq(0, Naming.Alternatives(NameKind.Container, c, NamingPattern.Of("caf"), 5).Count, "naming: no container alternatives");
            a = Naming.Alternatives(NameKind.StorageAccount, Ctx(new string('q', 40), "", ""), NamingPattern.Of("caf"), 5);
            T.Eq(5, a.Count, "naming: long customer gets alternatives");
            foreach (string s in a) T.Check(s.Length == 24 && s.EndsWith("tv0" + s[23]) && Naming.Problem(NameKind.StorageAccount, s) == null, "naming: long alternative fits " + s);
            a = Naming.Alternatives(NameKind.StorageAccount, c, NamingPattern.Of("caf"), 20);
            T.Eq(20, new HashSet<string>(a).Count, "naming: alternatives differ");

            FakeNameAvailability f = new FakeNameAvailability();
            f.Taken.Add("stcontosotv01");
            f.Taken.Add("stcontosotv02");
            T.Eq("stcontosotv03", Naming.FirstFree(NameKind.StorageAccount, c, NamingPattern.Of("caf"), f, 5), "naming: first free");
            T.Eq("stcontosotv01", Naming.FirstFree(NameKind.StorageAccount, c, NamingPattern.Of("caf"), null, 5), "naming: first free without a check");
        }

        static void Defaults()
        {
            MemorySettingStore fresh = new MemorySettingStore();
            T.Eq("caf", NamingPattern.Load(fresh, false).Style, "naming: new install defaults to caf");
            T.Eq("caf", NamingPattern.Load(fresh, true).Style, "naming: the default stays once decided");
            MemorySettingStore old = new MemorySettingStore();
            T.Eq("classic", NamingPattern.Load(old, true).Style, "naming: existing install defaults to classic");
            T.Eq("classic", NamingPattern.Load(old, false).Style, "naming: classic stays");
            T.Eq(null, old.Get(NamingPattern.StyleKey), "naming: the default is not a saved choice");

            ISettingStore keepStore = NamingPattern.Store;
            Func<bool> keepExisting = NamingPattern.ExistingInstall;
            try
            {
                NamingPattern.Store = new MemorySettingStore();
                NamingPattern.ExistingInstall = delegate { return true; };
                T.Eq("classic", NamingPattern.Load().Style, "naming: Load() asks whether the install is existing");
                int asked = 0;
                NamingPattern.ExistingInstall = delegate { asked++; return false; };
                T.Eq("classic", NamingPattern.Load().Style, "naming: Load() keeps the decided default");
                T.Eq(0, asked, "naming: not asked again");
                NamingPattern.Store = null;
                T.Eq("caf", NamingPattern.Load().Style, "naming: no store is a new install");
                NamingPattern.Of("custom").Save();
            }
            finally
            {
                NamingPattern.Store = keepStore;
                NamingPattern.ExistingInstall = keepExisting;
            }
        }

        static void Persistence()
        {
            MemorySettingStore s = new MemorySettingStore();
            NamingPattern p = NamingPattern.Load(s, true);
            p.Style = "custom";
            p.Prefix = "acme-";
            p.Suffix = "";
            p.Templates[NameKind.ResourceGroup] = "rg-{customer}-{env}";
            p.Templates[NameKind.EntraGroup] = "SG {customer}\r\nline";
            p.Save(s);
            NamingPattern q = NamingPattern.Load(s, false);
            T.Eq("custom", q.Style, "naming: style saved");
            T.Eq("acme-", q.Prefix, "naming: prefix saved");
            T.Eq("", q.Suffix, "naming: suffix saved");
            T.Eq("rg-{customer}-{env}", q.Templates[NameKind.ResourceGroup], "naming: template saved");
            T.Eq("SG {customer} line", q.Templates[NameKind.EntraGroup], "naming: no line breaks in a template");
            T.Eq(NamingPattern.DefaultTemplates()[NameKind.StorageAccount], q.Templates[NameKind.StorageAccount], "naming: untouched template is default");
            T.Check(s.Get(NamingPattern.TemplatesKey).IndexOf("StorageAccount", StringComparison.Ordinal) < 0, "naming: only changed templates kept");

            q.Style = "classic";
            q.Prefix = "";
            q.Templates = NamingPattern.DefaultTemplates();
            q.Save(s);
            T.Eq(null, s.Get(NamingPattern.StyleKey), "naming: picking the default saves nothing");
            T.Eq(null, s.Get(NamingPattern.PrefixKey), "naming: empty prefix removed");
            T.Eq(null, s.Get(NamingPattern.TemplatesKey), "naming: default templates removed");
            T.Check(!SettingsCatalog.Find("naming").Changed(s), "naming: not changed at the default");

            s.Set(NamingPattern.StyleKey, "caf");
            T.Check(SettingsCatalog.Find("naming").Changed(s), "naming: changed mark");
            SettingsCatalog.Find("naming").Reset(s);
            T.Eq("classic", NamingPattern.Load(s, false).Style, "naming: reset goes back to this PC's default");

            s.Set(NamingPattern.StyleKey, "weird");
            s.Set(NamingPattern.TemplatesKey, "Nonsense=x\nContainer=evil\n=y\nStorageAccount={customer}x");
            NamingPattern w = NamingPattern.Load(s, false);
            T.Eq("classic", w.Style, "naming: unknown style ignored");
            T.Eq("trackvice", Naming.Suggest(NameKind.Container, Ctx("C", "", ""), w), "naming: container template cannot be saved");
            T.Eq("{customer}x", w.Templates[NameKind.StorageAccount], "naming: known template read");
            NamingPattern copy = w.Copy();
            copy.Templates[NameKind.StorageAccount] = "changed";
            T.Eq("{customer}x", w.Templates[NameKind.StorageAccount], "naming: copy is separate");
        }

        static void Availability()
        {
            FakeNameAvailability f = new FakeNameAvailability();
            f.Taken.Add("StorageAccount:stcontosotv01");
            f.There.Add("rg-trackvice");
            T.Eq(NameState.Taken, f.Check(NameKind.StorageAccount, "stcontosotv01").State, "naming: fake taken");
            T.Eq(NameState.Exists, f.Check(NameKind.ResourceGroup, "rg-trackvice").State, "naming: fake exists");
            T.Eq(NameState.Free, f.Check(NameKind.ResourceGroup, "rg-other").State, "naming: fake free");
            T.Eq(NameState.Taken, f.Check(NameKind.StorageAccount, "Bad Name").State, "naming: invalid name is taken");

            CloudNameAvailability none = new CloudNameAvailability(null, null, null);
            T.Eq(NameState.Unknown, none.Check(NameKind.StorageAccount, "stcontosotv01").State, "naming: no sign-in is unknown");
            T.Eq(NameState.Taken, none.Check(NameKind.StorageAccount, "x").State, "naming: rules first");
        }

        static void Catalog()
        {
            T.Eq("naming", SettingsCatalog.Search("naming")[0].Id, "naming: settings search finds naming");
            T.Check(SettingsCatalog.Search("resource group name").Exists(delegate (SettingDef d) { return d.Id == "naming"; }), "naming: settings search finds resource group name");
            T.Check(SettingsCatalog.Search("storage account name").Exists(delegate (SettingDef d) { return d.Id == "naming"; }), "naming: settings search finds storage account name");
            T.Check(SettingsCatalog.Search("caf").Exists(delegate (SettingDef d) { return d.Id == "naming"; }), "naming: settings search finds caf");
        }
    }
}
