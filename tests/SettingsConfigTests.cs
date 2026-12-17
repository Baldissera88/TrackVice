namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text.RegularExpressions;
    using System.Xml;

    // Settings in 2.9: the policies and the ADMX, locked settings, Reset of one setting, the changed list,
    // when a change is used, and the settings file.
    public static class SettingsConfigTests
    {
        public static void Run()
        {
            PoliciesMatchTheAdmx();
            PoliciesMatchTheCode();
            AdmlIsComplete();
            LockedSettings();
            ResetOneSetting();
            ChangedList();
            WhenChangesAreUsed();
            ExportImportRoundTrip();
            ImportChecksTheFile();
            ImportKeepsTheNamingOfThisPc();
        }

        const string Admx = "policy/TrackVice.admx", Adml = "policy/en-US/TrackVice.adml";
        const string Ns = "http://schemas.microsoft.com/GroupPolicy/2006/07/PolicyDefinitions";

        static XmlDocument Load(string path)
        {
            XmlDocument d = new XmlDocument();
            d.Load(path);
            return d;
        }

        static XmlNamespaceManager Names(XmlDocument d)
        {
            XmlNamespaceManager m = new XmlNamespaceManager(d.NameTable);
            m.AddNamespace("p", Ns);
            return m;
        }

        // Every policy the ADMX writes is one the app reads, and the other way round.
        static void PoliciesMatchTheAdmx()
        {
            if (!File.Exists(Admx) || !File.Exists(Adml)) { T.Check(false, "admx: the policy files are in policy/"); return; }
            XmlDocument x = Load(Admx);
            XmlNamespaceManager ns = Names(x);
            HashSet<string> inAdmx = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (XmlElement pol in x.SelectNodes("//p:policies/p:policy", ns))
            {
                string name = pol.GetAttribute("name");
                T.Eq(SettingsPolicy.AdmxKey, pol.GetAttribute("key"), "admx: " + name + " is under the TrackVice policy key");
                T.Eq("Machine", pol.GetAttribute("class"), "admx: " + name + " is a computer policy");
                List<string> values = new List<string>();
                if (pol.GetAttribute("valueName").Length > 0) values.Add(pol.GetAttribute("valueName"));
                foreach (XmlElement e in pol.SelectNodes("p:elements/*", ns)) if (e.GetAttribute("valueName").Length > 0) values.Add(e.GetAttribute("valueName"));
                T.Eq(1, values.Count, "admx: " + name + " writes one value");
                foreach (string v in values)
                {
                    T.Check(inAdmx.Add(v), "admx: " + v + " is written by one policy");
                    PolicyDef def = SettingsPolicy.Named(v);
                    T.Check(def != null, "admx: TrackVice reads " + v);
                    if (def == null) continue;
                    T.Eq(def.Name, v, "admx: the value name in the same case: " + v);
                    XmlElement sup = (XmlElement)pol.SelectSingleNode("p:supportedOn", ns);
                    T.Eq("SUPPORTED_TrackVice_" + def.Since.Replace('.', '_'), sup == null ? null : sup.GetAttribute("ref"), "admx: the version of " + v);
                    List<string> written = new List<string>();
                    if (def.Kind == "REG_DWORD")
                    {
                        XmlElement on = (XmlElement)pol.SelectSingleNode("p:enabledValue/p:decimal", ns), off = (XmlElement)pol.SelectSingleNode("p:disabledValue/p:decimal", ns);
                        T.Check(on != null && off != null, "admx: " + v + " writes a DWORD on and off");
                        if (on != null) written.Add(on.GetAttribute("value"));
                        if (off != null) written.Add(off.GetAttribute("value"));
                    }
                    else
                    {
                        foreach (XmlElement s in pol.SelectNodes("p:elements/p:enum/p:item/p:value/p:string", ns)) written.Add(s.InnerText);
                    }
                    T.Eq(string.Join("|", def.Values), string.Join("|", written.ToArray()), "admx: the values of " + v);
                }
            }
            foreach (PolicyDef p in SettingsPolicy.All) T.Check(inAdmx.Contains(p.Name), "admx: has a policy for " + p.Name);
            T.Check(inAdmx.Contains(RefreshModes.PolicyValue), "admx: Refresh is in the ADMX");
            foreach (XmlElement d in x.SelectNodes("//p:supportedOn/p:definitions/p:definition", ns))
            {
                string n = d.GetAttribute("name");
                T.Check(x.SelectSingleNode("//p:policy/p:supportedOn[@ref='" + n + "']", ns) != null, "admx: the version " + n + " is used");
            }
        }

        // Each value the ADMX writes is one the code takes as that policy, and the code reads no policy the list lacks.
        static void PoliciesMatchTheCode()
        {
            HashSet<string> ids = new HashSet<string>();
            foreach (PolicyDef p in SettingsPolicy.All)
            {
                T.Check(ids.Add(p.Setting), "policy: one policy per setting: " + p.Setting);
                T.Check(SettingsCatalog.Find(p.Setting) != null, "policy: " + p.Name + " fixes a setting in Settings");
                MemoryRegistry none = new MemoryRegistry();
                T.Check(SettingsPolicy.Lock(p.Setting, none) == null, "policy: nothing set, nothing locked: " + p.Name);
                foreach (string v in p.Values)
                {
                    MemoryRegistry reg = new MemoryRegistry();
                    if (p.Kind == "REG_DWORD") reg.Dword(SettingsPolicy.Key, p.Name, int.Parse(v));
                    else reg.Set(SettingsPolicy.Key, p.Name, "REG_SZ", v);
                    PolicyLock l = SettingsPolicy.Lock(p.Setting, reg);
                    // A DWORD 0 is the disabled policy: the user chooses.
                    bool expect = !(p.Kind == "REG_DWORD" && v == "0");
                    T.Eq(expect, l != null, "policy: the value " + v + " of " + p.Name + " is read by the app");
                }
            }
            // The code: every constant that names a policy value, and every read under the policy key, is in the list.
            HashSet<string> constants = new HashSet<string>();
            int reads = 0;
            foreach (string f in Directory.GetFiles("src", "*.cs"))
            {
                string text = File.ReadAllText(f);
                foreach (Match m in Regex.Matches(text, "PolicyValue\\s*=\\s*\"([^\"]+)\"")) constants.Add(m.Groups[1].Value);
                foreach (Match m in Regex.Matches(text, "PolicyKey\\s*,\\s*([A-Za-z_.]+)\\s*\\)"))
                {
                    reads++;
                    T.Check(m.Groups[1].Value.EndsWith("PolicyValue", StringComparison.Ordinal), "policy: " + Path.GetFileName(f) + " reads the policy key only with a known value: " + m.Groups[1].Value);
                }
                foreach (Match m in Regex.Matches(text, "Policies\\\\\\\\TrackVice\"")) T.Check(Regex.IsMatch(text, "PolicyKey\\s*=\\s*@?\"HKLM\\\\\\\\SOFTWARE\\\\\\\\Policies\\\\\\\\TrackVice\""), "policy: " + Path.GetFileName(f) + " names the policy key only as a constant");
            }
            T.Check(reads >= 4, "policy: the reads of the policy key are found: " + reads);
            foreach (string c in constants) T.Check(SettingsPolicy.Named(c) != null, "policy: " + c + " is in the list of policies");
            foreach (PolicyDef p in SettingsPolicy.All) T.Check(constants.Contains(p.Name), "policy: " + p.Name + " is read by the code");
        }

        static void AdmlIsComplete()
        {
            if (!File.Exists(Admx) || !File.Exists(Adml)) return;
            string x = File.ReadAllText(Admx);
            XmlDocument l = Load(Adml);
            XmlNamespaceManager ns = Names(l);
            HashSet<string> strings = new HashSet<string>(), shown = new HashSet<string>();
            foreach (XmlElement s in l.SelectNodes("//p:stringTable/p:string", ns))
            {
                T.Check(strings.Add(s.GetAttribute("id")), "adml: one string " + s.GetAttribute("id"));
                T.Check(s.InnerText.Trim().Length > 0, "adml: text for " + s.GetAttribute("id"));
            }
            foreach (Match m in Regex.Matches(x, "\\$\\(string\\.([A-Za-z0-9_]+)\\)")) T.Check(strings.Contains(m.Groups[1].Value), "adml: has the string " + m.Groups[1].Value);
            foreach (string id in strings) T.Check(x.Contains("$(string." + id + ")") || id == "TrackVice", "adml: the string " + id + " is used");
            XmlDocument xd = Load(Admx);
            XmlNamespaceManager xns = Names(xd);
            foreach (XmlElement p in l.SelectNodes("//p:presentationTable/p:presentation", ns)) shown.Add(p.GetAttribute("id"));
            foreach (XmlElement pol in xd.SelectNodes("//p:policies/p:policy", xns))
            {
                string pres = pol.GetAttribute("presentation");
                bool hasElements = pol.SelectSingleNode("p:elements/*", xns) != null;
                T.Eq(hasElements, pres.Length > 0, "adml: a policy with choices has a presentation: " + pol.GetAttribute("name"));
                if (pres.Length == 0) continue;
                string id = pres.Replace("$(presentation.", "").TrimEnd(')');
                T.Check(shown.Contains(id), "adml: the presentation " + id);
                foreach (XmlElement e in pol.SelectNodes("p:elements/*", xns))
                    T.Check(l.SelectSingleNode("//p:presentation[@id='" + id + "']/*[@refId='" + e.GetAttribute("id") + "']", ns) != null, "adml: the presentation of " + id + " shows " + e.GetAttribute("id"));
                string help = pol.GetAttribute("explainText").Replace("$(string.", "").TrimEnd(')');
                XmlNode h = l.SelectSingleNode("//p:string[@id='" + help + "']", ns);
                PolicyDef def = SettingsPolicy.Named(pol.GetAttribute("name"));
                T.Check(h != null && def != null && h.InnerText.Contains(def.Name + " (") && h.InnerText.Contains(@"HKLM\SOFTWARE\Policies\TrackVice"), "adml: the help of " + pol.GetAttribute("name") + " names its registry value");
            }
        }

        static void LockedSettings()
        {
            MemoryRegistry reg = new MemoryRegistry();
            T.Eq(0, SettingsPolicy.Locks(reg).Count, "lock: nothing set");
            reg.Set(SettingsPolicy.Key, RefreshModes.PolicyValue, "REG_SZ", "BatterySaver");
            PolicyLock l = SettingsPolicy.Lock("refresh", reg);
            T.Check(l != null && l.Value == "Battery saver", "lock: Refresh by policy shows its value");
            T.Eq("Locked: your organization has set it to Battery saver with the policy Refresh.", SettingsPolicy.Text(l), "lock: the text");
            reg.Set(SettingsPolicy.Key, RefreshModes.PolicyValue, "REG_SZ", "very fast");
            T.Check(SettingsPolicy.Lock("refresh", reg) == null, "lock: a stray value locks nothing, as the app ignores it");
            reg.Dword(SettingsPolicy.Key, RefreshModes.PolicyValue, 1);
            T.Eq("Fast", SettingsPolicy.Lock("refresh", reg).Value, "lock: Refresh as a DWORD");
            reg.Set(SettingsPolicy.Key, SignInMethod.PolicyValue, "REG_SZ", "devicecode");
            T.Eq("A code", SettingsPolicy.Lock("signinmethod", reg).Value, "lock: the sign-in method");
            reg.Dword(SettingsPolicy.Key, UpdateGate.PolicyValue, 1);
            reg.Dword(SettingsPolicy.Key, UsageData.PolicyValue, 1);
            T.Eq("Off", SettingsPolicy.Lock("updatecheck", reg).Value, "lock: the update check");
            T.Eq("Off", SettingsPolicy.Lock("usagedata", reg).Value, "lock: usage data");
            T.Eq(4, SettingsPolicy.Locks(reg).Count, "lock: four locked");
            T.Check(SettingsPolicy.Lock("theme", reg) == null, "lock: no policy for the theme");
            T.Check(SettingsPolicy.Lock("refresh", null) == null, "lock: no registry");
            // A user value under a lock is kept: Reset removes it, and the policy still decides.
            MemorySettingStore s = new MemorySettingStore();
            s.Set(RefreshModes.PrefName, "Fast");
            T.Check(SettingsCatalog.Find("refresh").Changed(s), "lock: the user's own value is still a change");
            bool byPolicy;
            T.Eq(RefreshMode.Fast, RefreshModes.Effective(reg, "Battery", out byPolicy), "lock: the policy wins");
            T.Check(byPolicy, "lock: by policy");
        }

        // Values that differ from every default, one per key, that the app takes.
        static Dictionary<string, string> Changed()
        {
            Dictionary<string, string> v = new Dictionary<string, string>();
            v["Theme"] = "Terminal";
            v["WatchOnStart"] = "0";
            v["Refresh"] = "Battery";
            v["Hours"] = "168";
            v["UseWmi"] = "0";
            v["UseEvents"] = "0";
            v["PollMs"] = "5000";
            v["StuckMinutes"] = "60";
            v[NamingPattern.StyleKey] = "custom";
            v[NamingPattern.PrefixKey] = "nw-";
            v[NamingPattern.SuffixKey] = "-é01";
            v[NamingPattern.TemplatesKey] = "ResourceGroup=rg-{customer}-{env}\nStorageAccount=st{customer}{nn}";
            v["SignInMethod"] = "DeviceCode";
            v["IntuneNames.Scripts"] = "0";
            v["IntuneNames.Apps"] = "1";
            v["IntuneNames.Remediations"] = "1";
            v["IntuneNames.Profiles"] = "1";
            v["Expected.Intune"] = "0";
            v["Expected.History"] = "0";
            v["SccmEarlierRuns"] = "1";
            v["LogVicePath"] = @"D:\Værktøjer\Log Vice\LogVice.exe";
            v["UpdateCheck"] = "0";
            v["Layout"] = "new";
            v["TimeRange"] = "30d";
            v["SidebarFolded"] = "1";
            v["WatchRows"] = "compact";
            return v;
        }

        static void ResetOneSetting()
        {
            Dictionary<string, string> v = Changed();
            foreach (SettingDef d in SettingsCatalog.All)
            {
                if (!d.Resettable) { T.Eq(0, SettingsCatalog.ResetOne(d.Id, new MemorySettingStore()), "reset one: nothing to reset on " + d.Id); continue; }
                MemorySettingStore s = new MemorySettingStore();
                foreach (KeyValuePair<string, string> kv in v) s.Set(kv.Key, kv.Value);
                s.Set("Customers", "{ }");
                s.Set(NamingPattern.DefaultKey, "classic");
                T.Check(d.Changed(s), "reset one: " + d.Id + " starts changed");
                T.Eq(d.Keys.Length, SettingsCatalog.ResetOne(d.Id, s), "reset one: the values of " + d.Id);
                T.Check(!d.Changed(s), "reset one: " + d.Id + " has its default");
                foreach (KeyValuePair<string, string> kv in v)
                    if (Array.IndexOf(d.Keys, kv.Key) < 0) T.Eq(kv.Value, s.Get(kv.Key), "reset one: " + d.Id + " leaves " + kv.Key);
                T.Eq("{ }", s.Get("Customers"), "reset one: the customers stay");
                T.Eq("classic", s.Get(NamingPattern.DefaultKey), "reset one: the naming default of this PC stays");
                T.Eq(0, SettingsCatalog.ResetOne(d.Id, s), "reset one: twice does nothing: " + d.Id);
            }
            T.Eq(0, SettingsCatalog.ResetOne("nothing-like-it", new MemorySettingStore()), "reset one: an unknown setting");
        }

        static void ChangedList()
        {
            MemorySettingStore s = new MemorySettingStore();
            T.Eq(0, SettingsCatalog.ChangedAll(s).Count, "changed: nothing at first");
            s.Set("Hours", "24");
            T.Eq(0, SettingsCatalog.ChangedAll(s).Count, "changed: the default saved is not a change");
            s.Set("LogVicePath", @"D:\Tools\LogVice.exe");
            s.Set("Theme", "Amber");
            s.Set("Hours", "72");
            s.Set("SccmServer", "cm01.contoso.com");
            List<SettingDef> l = SettingsCatalog.ChangedAll(s);
            List<string> ids = new List<string>();
            foreach (SettingDef d in l) ids.Add(d.Id);
            T.Eq("theme|history|logvice", string.Join("|", ids.ToArray()), "changed: in the order of Settings, without the customer's server");
            T.Eq("3 d", SettingValues.Now(SettingsCatalog.Find("history"), s), "changed: the value now");
            T.Eq("24 h", SettingValues.Default(SettingsCatalog.Find("history")), "changed: the default");
            T.Eq("Found by TrackVice", SettingValues.Default(SettingsCatalog.Find("logvice")), "changed: the LogVice default");
            T.Eq("Since install", SettingValues.Text("Hours", "0", "24"), "values: since install");
            T.Eq("7 d", SettingValues.Text("Hours", "168", "24"), "values: 7 days");
            T.Eq("6 h", SettingValues.Text("Hours", "6", "24"), "values: 6 hours");
            T.Eq("2 s", SettingValues.Text("PollMs", null, "2000"), "values: the poll default");
            T.Eq("15 min", SettingValues.Text("StuckMinutes", null, "15"), "values: minutes");
            T.Eq("Off", SettingValues.Text("UseWmi", "false", "1"), "values: an older false");
            T.Eq("On", SettingValues.Text("UseWmi", null, "1"), "values: on by default");
            T.Eq("Battery saver", SettingValues.Text("Refresh", "Battery", "Automatic"), "values: refresh");
            T.Eq("A code", SettingValues.Text("SignInMethod", "DeviceCode", "Browser"), "values: sign in with a code");
            s.Set(NamingPattern.StyleKey, "custom");
            s.Set(NamingPattern.PrefixKey, "nw-");
            T.Eq("Style: Custom; Prefix: nw-", SettingValues.Now(SettingsCatalog.Find("naming"), s), "values: only the saved parts of Naming");
            T.Check(SettingValues.Default(SettingsCatalog.Find("naming")).StartsWith("Style: The default of this PC", StringComparison.Ordinal), "values: the Naming default");
            T.Eq("", SettingValues.Now(SettingsCatalog.Find("customers"), s), "values: nothing for the customers");
            foreach (SettingDef d in SettingsCatalog.All)
                if (d.Resettable) T.Check(SettingValues.Default(d).Length > 0, "values: every default has words: " + d.Id);
        }

        static void WhenChangesAreUsed()
        {
            T.Eq(SettingApply.WhenClosed, SettingsCatalog.Applies("history"), "applies: history when Settings closes");
            T.Eq(SettingApply.WhenClosed, SettingsCatalog.Applies("wmi"), "applies: WMI when Settings closes");
            T.Eq(SettingApply.NextStart, SettingsCatalog.Applies("watchonstart"), "applies: Watch at the next start");
            foreach (string id in new string[] { "theme", "refresh", "interval", "stuck", "signinmethod", "logvice", "updatecheck", "names.apps", "expected.intune", "earlierruns", "naming" })
                T.Eq(SettingApply.Now, SettingsCatalog.Applies(id), "applies: at once: " + id);
            T.Eq(null, SettingsCatalog.ApplyText(SettingApply.Now), "applies: no words for at once");
            T.Check(SettingsCatalog.ApplyText(SettingApply.WhenClosed).Contains("close Settings"), "applies: the words for when Settings closes");
            // Nothing needs a restart of TrackVice.
            foreach (SettingDef d in SettingsCatalog.All)
            {
                string t = SettingsCatalog.ApplyText(SettingsCatalog.Applies(d.Id)) ?? "";
                T.Check(t.IndexOf("restart", StringComparison.OrdinalIgnoreCase) < 0, "applies: no restart for " + d.Id);
            }
        }

        static void ExportImportRoundTrip()
        {
            Dictionary<string, string> v = Changed();
            List<string> keys = SettingsTransfer.Keys();
            foreach (string k in keys) T.Check(v.ContainsKey(k), "file: the test covers " + k);
            T.Eq(v.Count, keys.Count, "file: every setting with a default is in the file");
            foreach (string k in new string[] { "Customers", "GraphTenant", "GraphClientId", "SccmServer", "SccmSite", "OwnStorage", "UsageData", "UsageId", NamingPattern.DefaultKey, SettingsCatalog.LastPagePref })
                T.Check(!keys.Contains(k), "file: never has " + k);

            MemorySettingStore a = new MemorySettingStore();
            foreach (KeyValuePair<string, string> kv in v) a.Set(kv.Key, kv.Value);
            a.Set("GraphToken|contoso", "made-up");
            a.Set("Customers", "{ \"Kind\": \"TrackVice customers\" }");
            string json = SettingsTransfer.Export(a, "2.9.0");
            T.Check(json.Contains("\"Kind\": \"TrackVice settings\"") || json.Contains("\"Kind\":\"TrackVice settings\""), "file: the kind");
            T.Check(!json.Contains("made-up") && !json.Contains("TrackVice customers"), "file: no sign-in and no customers");

            MemorySettingStore b = new MemorySettingStore();
            SettingsImport plan = SettingsTransfer.Plan(json, b);
            T.Eq(null, plan.Error, "file: read back");
            T.Eq(0, plan.Skipped.Count, "file: nothing skipped: " + string.Join(", ", plan.Skipped.ToArray()));
            T.Eq(v.Count, plan.Changes.Count, "file: every value changes on an empty PC");
            T.Eq(1, CountStarts(plan), "file: LogVice is named as a program TrackVice starts");
            T.Check(SettingsTransfer.Describe(plan).Contains("starts this program"), "file: the question says so");
            T.Eq(v.Count, SettingsTransfer.Apply(plan, b), "file: written");
            foreach (KeyValuePair<string, string> kv in v) T.Eq(kv.Value, b.Get(kv.Key), "file: no loss: " + kv.Key);
            foreach (SettingDef d in SettingsCatalog.All) T.Eq(d.Changed(a), d.Changed(b), "file: the same changes: " + d.Id);
            T.Eq(SettingsTransfer.Export(a, "2.9.0"), SettingsTransfer.Export(b, "2.9.0"), "file: the same file again");
            T.Eq(null, b.Get("GraphToken|contoso"), "file: no sign-in came along");

            SettingsImport again = SettingsTransfer.Plan(json, b);
            T.Eq(0, again.Changes.Count, "file: a second import changes nothing");
            T.Eq(v.Count, again.Same, "file: all the same");

            // The defaults come back too: a file from a PC with nothing changed resets what is changed here.
            string plain = SettingsTransfer.Export(new MemorySettingStore(), "2.9.0");
            SettingsImport back = SettingsTransfer.Plan(plain, b);
            SettingsTransfer.Apply(back, b);
            foreach (SettingDef d in SettingsCatalog.All) T.Check(!d.Changed(b), "file: defaults come back: " + d.Id);
            T.Eq(SettingsTransfer.Touched(plan).Count, SettingsTransfer.Touched(back).Count, "file: the settings it touched");

            // An older file without some values leaves those alone.
            MemorySettingStore c = new MemorySettingStore();
            c.Set("Theme", "Light");
            SettingsTransfer.Apply(SettingsTransfer.Plan("{\"Kind\":\"TrackVice settings\",\"Version\":1,\"Settings\":[{\"Name\":\"Hours\",\"Value\":\"72\"}]}", c), c);
            T.Eq("Light", c.Get("Theme"), "file: a value not in the file stays");
            T.Eq("72", c.Get("Hours"), "file: the value in the file");
        }

        static int CountStarts(SettingsImport p)
        {
            int n = 0;
            foreach (SettingChange c in p.Changes) if (c.StartsProgram) n++;
            return n;
        }

        static SettingsImport One(string name, string value)
        {
            string v = value == null ? "null" : "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n").Replace("\u0007", "\\u0007") + "\"";
            return SettingsTransfer.Plan("{\"Kind\":\"TrackVice settings\",\"Version\":1,\"Settings\":[{\"Name\":\"" + name + "\",\"Value\":" + v + "}]}", new MemorySettingStore());
        }

        static void ImportChecksTheFile()
        {
            T.Check(SettingsTransfer.Plan(null, new MemorySettingStore()).Error != null, "import: no text");
            T.Check(SettingsTransfer.Plan("not json", new MemorySettingStore()).Error != null, "import: not JSON");
            T.Check(SettingsTransfer.Plan("{\"Kind\":\"TrackVice customers\",\"Customers\":[]}", new MemorySettingStore()).Error != null, "import: a customers file is not a settings file");
            T.Check(SettingsTransfer.Plan("{\"Kind\":\"TrackVice settings\",\"Settings\":[]}" + new string(' ', SettingsTransfer.MaxDocument), new MemorySettingStore()).Error != null, "import: too big");
            SettingsImport dup = SettingsTransfer.Plan("{\"Kind\":\"TrackVice settings\",\"Settings\":[{\"Name\":\"Theme\",\"Value\":\"Light\"},{\"Name\":\"theme\",\"Value\":\"Dark\"}]}", new MemorySettingStore());
            T.Check(dup.Error != null && dup.Changes.Count == 0, "import: a value twice is refused");
            T.Eq(0, SettingsTransfer.Apply(dup, new MemorySettingStore()), "import: a refused file writes nothing");

            foreach (string k in new string[] { "Customers", "GraphToken|contoso", "OwnStorage", "UsageData", NamingPattern.DefaultKey, "SccmServer" })
            {
                SettingsImport p = One(k, "x");
                T.Eq(0, p.Changes.Count, "import: never " + k);
                T.Eq(1, p.Skipped.Count, "import: says it skipped " + k);
            }
            T.Eq(1, One("theme", "light").Changes.Count, "import: a name in another case");
            T.Eq("Light", One("theme", "light").Changes[0].To, "import: the theme as TrackVice writes it");
            T.Eq(0, One("Theme", "Neon").Changes.Count, "import: an unknown theme");
            T.Eq(0, One("Hours", "-5").Changes.Count, "import: hours below 0");
            T.Eq(0, One("Hours", "9999").Changes.Count, "import: hours above 30 days");
            T.Eq(0, One("PollMs", "10").Changes.Count, "import: too fast");
            T.Eq(0, One("UseWmi", "maybe").Changes.Count, "import: not a yes or no");
            T.Eq("1", One("UseWmi", "true").Changes[0].To, "import: an older true is 1");
            T.Eq("Battery", One("Refresh", "Battery saver").Changes[0].To, "import: refresh as the app writes it");
            T.Eq(0, One("Refresh", "Turbo").Changes.Count, "import: an unknown refresh");
            T.Eq("DeviceCode", One("SignInMethod", "devicecode").Changes[0].To, "import: the sign-in method");
            T.Eq(0, One("LogVicePath", @"\\fileserver\share\LogVice.exe").Changes.Count, "import: LogVice on a share is not taken");
            T.Eq(0, One("LogVicePath", @"D:\Tools\evil.cmd").Changes.Count, "import: not an exe");
            T.Eq(0, One("LogVicePath", "LogVice.exe").Changes.Count, "import: not a full path");
            T.Eq(1, One("LogVicePath", @"C:\Program Files\LogVice\LogVice.exe").Changes.Count, "import: a full path");
            T.Eq(0, One("Naming.Prefix", new string('a', 41)).Changes.Count, "import: a prefix too long");
            T.Eq(0, One("Naming.Style", "fancy").Changes.Count, "import: an unknown style");
            T.Eq(0, One("Theme", "Light\u0007").Changes.Count, "import: a control character");
            T.Eq(1, One(NamingPattern.TemplatesKey, "ResourceGroup=rg-{customer}\nEntraGroup=TrackVice").Changes.Count, "import: templates keep their lines");
            T.Eq(0, One("Hours", null).Changes.Count, "import: the default on a PC with the default is no change");
            SettingsImport skipped = One("Hours", "abc");
            T.Check(SettingsTransfer.Describe(skipped).Contains("Not imported"), "import: the question names what is not imported");
            T.Check(SettingsTransfer.Describe(SettingsTransfer.Plan("{\"Kind\":\"TrackVice settings\",\"Settings\":[]}", new MemorySettingStore())).Contains("the same"), "import: nothing to change");
            SettingsImport big = One(new string('Q', 500), "x");
            T.Check(big.Skipped.Count == 1 && big.Skipped[0].Length < 120, "import: a long unknown name is cut short");
        }

        // A PC that keeps the classic names gives classic to the next PC, and a PC with the same default keeps no value.
        static void ImportKeepsTheNamingOfThisPc()
        {
            MemorySettingStore old = new MemorySettingStore();
            old.Set(NamingPattern.DefaultKey, NamingPattern.Classic);
            string json = SettingsTransfer.Export(old, "2.9.0");
            MemorySettingStore fresh = new MemorySettingStore();
            fresh.Set(NamingPattern.DefaultKey, NamingPattern.Caf);
            SettingsTransfer.Apply(SettingsTransfer.Plan(json, fresh), fresh);
            T.Eq(NamingPattern.Classic, NamingPattern.Load(fresh, false).Style, "naming: the classic names come along");
            MemorySettingStore same = new MemorySettingStore();
            same.Set(NamingPattern.DefaultKey, NamingPattern.Classic);
            SettingsImport p = SettingsTransfer.Plan(json, same);
            T.Eq(0, p.Changes.Count, "naming: the same default is no change");
            T.Eq(null, same.Get(NamingPattern.StyleKey), "naming: no value kept");
            MemorySettingStore unknown = new MemorySettingStore();
            SettingsTransfer.Apply(SettingsTransfer.Plan(json, unknown), unknown);
            T.Eq(null, unknown.Get(NamingPattern.DefaultKey), "naming: the import does not decide the default of this PC");
            T.Eq(NamingPattern.Classic, NamingPattern.Load(unknown, false).Style, "naming: a PC that has not chosen yet gets classic");
        }
    }
}
