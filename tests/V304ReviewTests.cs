namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;

    // 3.0.4 review: the head title in two lines at most, the row size kept on the Items tab row, the strip counts as the head.
    public static class V304ReviewTests
    {
        public static void Run()
        {
            TwoLines();
            Tools();
            StripCount();
            Settings();
        }

        // A made-up measure: one line per 40 characters.
        static int Lines(string t) { return (t.Length + 39) / 40; }

        static Session Busy()
        {
            Session s = V304Data.UserCase();
            foreach (Item i in s.Items) if (i.Key == "app:portal") { i.Name = "Contoso Timesheet"; i.State = State.Failed; }
            V304Data.Add(s, "app:acro", "Adobe Acrobat Reader", Kinds.Win32App, Phases.AccountSetup, State.Installing, 5, null);
            V304Data.Add(s, "app:b", "Contoso B", Kinds.Win32App, Phases.AccountSetup, State.Installing, 5, null);
            V304Data.Add(s, "app:c", "Contoso C", Kinds.Win32App, Phases.AccountSetup, State.Pending, 5, null);
            s.Rebuild();
            return s;
        }

        static void TwoLines()
        {
            Session s = Busy();
            string full = WatchSummary.HeadTitle(s, State.Installing);
            T.Check(full.EndsWith("waiting for: Adobe Acrobat Reader, Contoso B and 1 more", StringComparison.Ordinal), "fit: full title (" + full + ")");
            T.Eq(full, WatchSummary.FitTitle(s, State.Installing, Lines, 9), "fit: the full title when it fits");
            string one = WatchSummary.FitTitle(s, State.Installing, delegate (string t) { return t.Length > full.Length - 5 ? 3 : 2; }, 2);
            T.Check(one.EndsWith("waiting for: Adobe Acrobat Reader and 2 more", StringComparison.Ordinal), "fit: one waiting name and N more (" + one + ")");
            string cut = WatchSummary.FitTitle(s, State.Installing, Lines, 2);
            T.Check(Lines(cut) <= 2, "fit: never over two lines (" + cut + ")");
            T.Check(cut.EndsWith("\u2026", StringComparison.Ordinal) && cut.StartsWith("Account setup \u00b7 ", StringComparison.Ordinal), "fit: cut with an ellipsis (" + cut + ")");
            T.Eq("Fabrikam VPN Client failed", WatchSummary.FitTitle(V304Data.FailedOnly(), State.Failed, Lines, 2), "fit: other states keep their title");
            T.Eq("", WatchSummary.FitLines(new List<string>(), Lines, 2), "fit: nothing to fit");
        }

        static void Tools()
        {
            // seg 200, toggle 110, expand 90, collapse 100, gap 6: all 402, toggle + both 312, both 196.
            T.Eq("2,1", Plan(500), "tools: the switch and both buttons");
            T.Eq("1,1", Plan(320), "tools: the small row-size button and both buttons");
            T.Eq("1,0", Plan(200), "tools: the row size stays as one small button");
            T.Eq("1,0", Plan(121), "tools: 1280 wide keeps the row size");
            T.Eq("0,0", Plan(100), "tools: nothing when even the button does not fit");
            T.Eq("0,0", Plan(-1), "tools: not on the Items tab");
        }

        static string Plan(int room)
        {
            int[] p = WatchTools.Plan(room, 200, 110, 90, 100, 6);
            return p[0] + "," + p[1];
        }

        static void StripCount()
        {
            Session s = V304Data.UserCase();
            // 3.0.5: an app that has not shown and does not hold the deployment open is not counted (it is "waiting" outside the
            // phases); the head, the strip and the group agree on that.
            Item x = V304Data.Add(s, "app:later", "Contoso Later", Kinds.Win32App, Phases.AccountSetup, State.Pending, 1, null);
            x.Expected = true;
            s.Rebuild();
            T.Check(!ExpectedApps.HoldsOpen(s), "strip: the app does not hold the deployment open");
            string head = WatchSummary.HeadTitle(s, State.Installing);
            foreach (WatchSummary.StripCell c in WatchSummary.Strip(s, V304Data.Now))
                if (c.Key == Phases.AccountSetup)
                {
                    string[] parts = c.Count.Split('/');
                    T.Check(head.StartsWith("Account setup \u00b7 " + parts[0] + " of " + parts[1], StringComparison.Ordinal), "strip: the count of the strip is the count of the head (" + c.Count + " / " + head + ")");
                    T.Eq("16/18", c.Count, "strip: the app that has not shown does not count (3.0.5)");
                    T.Check(c.Tip.StartsWith("Account setup, " + parts[0] + " of " + parts[1], StringComparison.Ordinal), "strip: the tip has the same count (" + c.Tip + ")");
                }
        }

        static void Settings()
        {
            SettingDef d = SettingsCatalog.Find("watchrows");
            T.Check(d != null && d.Page == SettingsCatalog.Appearance && d.Resettable, "settings: the row size is on Appearance");
            T.Eq(WatchPrefs.RowsKey, d.Keys[0], "settings: the row size key");
            MemorySettingStore st = new MemorySettingStore();
            WatchPrefs p = new WatchPrefs(st);
            T.Check(!d.Changed(st), "settings: comfortable is the default");
            p.Compact = true;
            T.Check(d.Changed(st), "settings: compact is a change");
        }
    }
}
