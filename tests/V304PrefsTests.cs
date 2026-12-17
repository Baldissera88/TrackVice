namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;

    // 3.0.4, the seam: what Watch remembers, and the row sizes.
    public static class V304PrefsTests
    {
        public static void Run()
        {
            Defaults();
            Flags();
            RoundTrip();
            Order();
            Caps();
            BadNames();
            ReadOnly();
            Sizes();
            Seams();
        }

        static Dictionary<string, bool> D(params object[] kv)
        {
            Dictionary<string, bool> d = new Dictionary<string, bool>();
            for (int n = 0; n + 1 < kv.Length; n += 2) d[(string)kv[n]] = (bool)kv[n + 1];
            return d;
        }

        static void Defaults()
        {
            WatchPrefs p = new WatchPrefs(new MemorySettingStore());
            T.Check(!p.Compact && !p.TopFolded && !p.DetailsFolded, "prefs: comfortable, nothing folded by default");
            T.Eq(0, p.Folds("PC1").Count, "prefs: no folds by default");
        }

        static void Flags()
        {
            MemorySettingStore m = new MemorySettingStore();
            WatchPrefs p = new WatchPrefs(m);
            p.Compact = true; p.TopFolded = true; p.DetailsFolded = true;
            T.Eq("compact", m.Get(WatchPrefs.RowsKey), "prefs: rows saved as compact");
            WatchPrefs q = new WatchPrefs(m);
            T.Check(q.Compact && q.TopFolded && q.DetailsFolded, "prefs: flags read back");
            q.Compact = false;
            T.Eq("comfortable", m.Get(WatchPrefs.RowsKey), "prefs: rows saved as comfortable");
        }

        static void RoundTrip()
        {
            List<KeyValuePair<string, Dictionary<string, bool>>> l = new List<KeyValuePair<string, Dictionary<string, bool>>>();
            l.Add(new KeyValuePair<string, Dictionary<string, bool>>("PC1", D("watch:running", true, "esp:account", false)));
            l.Add(new KeyValuePair<string, Dictionary<string, bool>>("PC2", D("esp:device", true)));
            string text = WatchPrefs.Encode(l);
            T.Eq("PC1\twatch:running=1,esp:account=0\nPC2\tesp:device=1", text, "prefs: encoded form");
            List<KeyValuePair<string, Dictionary<string, bool>>> back = WatchPrefs.Decode(text);
            T.Eq(2, back.Count, "prefs: two devices decoded");
            T.Check(back[0].Key == "PC1" && back[0].Value["watch:running"] && !back[0].Value["esp:account"], "prefs: PC1 decoded");
            MemorySettingStore m = new MemorySettingStore();
            WatchPrefs p = new WatchPrefs(m);
            p.SetFolds("pc1", D("a", true, "b", false));
            Dictionary<string, bool> f = new WatchPrefs(m).Folds("PC1");
            T.Check(f.Count == 2 && f["a"] && !f["b"], "prefs: folds round trip, device name not case sensitive");
            T.Eq(0, new WatchPrefs(m).Folds("PC9").Count, "prefs: another device has none");
            p.SetFolds("PC1", D());
            T.Check(m.Get(WatchPrefs.GroupsKey) == null, "prefs: no choices removes the setting");
        }

        static void Order()
        {
            MemorySettingStore m = new MemorySettingStore();
            WatchPrefs p = new WatchPrefs(m);
            p.SetFolds("PC1", D("a", true));
            p.SetFolds("PC2", D("a", true));
            p.SetFolds("PC1", D("a", false));
            List<KeyValuePair<string, Dictionary<string, bool>>> l = WatchPrefs.Decode(m.Get(WatchPrefs.GroupsKey));
            T.Check(l.Count == 2 && l[0].Key == "PC1" && l[1].Key == "PC2", "prefs: newest device first");
        }

        static void Caps()
        {
            MemorySettingStore m = new MemorySettingStore();
            WatchPrefs p = new WatchPrefs(m);
            for (int n = 0; n < 30; n++) p.SetFolds("PC" + n, D("k", true));
            List<KeyValuePair<string, Dictionary<string, bool>>> l = WatchPrefs.Decode(m.Get(WatchPrefs.GroupsKey));
            T.Eq(WatchPrefs.MaxDevices, l.Count, "prefs: 20 devices kept");
            T.Eq("PC29", l[0].Key, "prefs: the newest device is kept");
            Dictionary<string, bool> many = new Dictionary<string, bool>();
            for (int n = 0; n < 100; n++) many["key" + n] = true;
            p.SetFolds("PCX", many);
            Dictionary<string, bool> f = p.Folds("PCX");
            T.Eq(WatchPrefs.MaxKeys, f.Count, "prefs: 40 keys kept per device");
            T.Check(f.ContainsKey("key99") && !f.ContainsKey("key0"), "prefs: the oldest keys are dropped");
            List<KeyValuePair<string, Dictionary<string, bool>>> big = new List<KeyValuePair<string, Dictionary<string, bool>>>();
            for (int d = 0; d < 20; d++)
            {
                Dictionary<string, bool> k = new Dictionary<string, bool>();
                for (int n = 0; n < 40; n++) k["a-rather-long-group-key-number-" + d + "-" + n] = true;
                big.Add(new KeyValuePair<string, Dictionary<string, bool>>("DEVICE" + d, k));
            }
            string text = WatchPrefs.Encode(big);
            T.Check(text.Length <= WatchPrefs.MaxChars, "prefs: 8000 characters at most (" + text.Length + ")");
            T.Check(text.StartsWith("DEVICE0\t", StringComparison.Ordinal), "prefs: over the limit the oldest devices go first");
        }

        static void BadNames()
        {
            List<KeyValuePair<string, Dictionary<string, bool>>> l = new List<KeyValuePair<string, Dictionary<string, bool>>>();
            l.Add(new KeyValuePair<string, Dictionary<string, bool>>("PC\t1\n", D("a=b,c\td", true)));
            string text = WatchPrefs.Encode(l);
            T.Eq("PC1\tabcd=1", text, "prefs: tab, newline, '=' and ',' are stripped");
            T.Eq(0, WatchPrefs.Decode("garbage\nPC1\tx=2\n\t\n").Count, "prefs: bad lines are skipped");
            T.Eq(0, WatchPrefs.Decode(null).Count, "prefs: null decodes to nothing");
        }

        static void ReadOnly()
        {
            MemorySettingStore m = new MemorySettingStore();
            WatchPrefs p = new WatchPrefs(m);
            p.ReadOnly = true;
            p.Compact = true;
            p.SetFolds("PC1", D("a", true));
            T.Check(m.Values.Count == 0, "prefs: a picture writes nothing");
            T.Check(p.Compact && p.Folds("PC1").Count == 1, "prefs: a picture still sees what it set");
        }

        static void Sizes()
        {
            T.Check(RowSizes.NewRow(false) == 60 && RowSizes.NewRow(true) == 32, "sizes: new row");
            T.Check(RowSizes.NewHead(false) == 40 && RowSizes.NewHead(true) == 32, "sizes: new head");
            T.Check(RowSizes.ClassicItem(false) == 56 && RowSizes.ClassicItem(true) == 32, "sizes: classic item");
            T.Check(RowSizes.ClassicPhase(false) == 48 && RowSizes.ClassicPhase(true) == 36, "sizes: classic phase");
            T.Check(RowSizes.ClassicGroup(false) == 36 && RowSizes.ClassicGroup(true) == 28, "sizes: classic group");
        }

        // The stubs compile and the builders give the sessions of the plan.
        static void Seams()
        {
            Session s = V304Data.UserCase();
            Phase acct = s.Phases.Find(delegate (Phase p) { return p.Key == Phases.AccountSetup; });
            T.Eq(18, acct.Items.Count, "data: Account setup has 18 items");
            int done = 0;
            foreach (Item i in acct.Items) if (i.State == State.Succeeded) done++;
            T.Eq(16, done, "data: 16 of 18 done");
            T.Eq(State.Installing, s.Find("esp:step:user:S-1-5-21-1:apps").State, "data: the ESP step is Installing");
            T.Check(V304Data.Done().Items.Count > 0 && V304Data.FailedOnly().Items.Count > 0, "data: Done and FailedOnly");
            List<WatchGroup> g = WatchGroups.Build(s, V304Data.Now);
            T.Eq(8, g.Count, "Still running and one group per phase");
            T.Check(WatchGroups.IsOpen(g[0], null), "stub: open by default");
            T.Eq("esp:account", WatchGroups.TargetOfPhase(g, Phases.AccountSetup), "stub: phase target");
            T.Check(WatchSummary.CurrentPhase(s) != null, "stub: current phase");
        }
    }
}
