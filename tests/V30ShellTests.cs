namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;

    public static class V30ShellTests
    {
        public static void Run()
        {
            Ranges();
            Layout();
            Nav();
            Pages();
            Contract();
            Settings();
        }

        static void Ranges()
        {
            string[] ids = { "today", "24h", "3d", "7d", "30d", "90d", "12mo" };
            foreach (string id in ids) T.Eq(id, TimeRange.Parse(id).Id, "range parse " + id);
            T.Eq("7d", TimeRange.Parse("nonsense").Id, "unknown range is 7 d");
            T.Eq("7d", TimeRange.Parse(null).Id, "null range is 7 d");
            T.Eq("30d", TimeRange.Parse(" 30D ").Id, "range parse trims and ignores case");
            T.Eq("7d", TimeRange.Default.Id, "default range");
            T.Eq(7, TimeRange.Day == TimeRange.All[1] ? 7 : 0, "Day is second");
            T.Eq(TimeRange.Today, TimeRange.All[0], "Today is first");
            DateTime now = new DateTime(2026, 12, 14, 10, 30, 0, DateTimeKind.Utc);
            T.Eq(now.AddHours(-168), TimeRange.Week.FromUtc(now), "7 d from");
            T.Eq(now.AddHours(-336), TimeRange.Week.PreviousFromUtc(now), "7 d previous from");
            T.Eq(now.AddHours(-24), TimeRange.Day.FromUtc(now), "24 h from");
            T.Eq(now.AddHours(-8760), TimeRange.Year.FromUtc(now), "12 mo from");
            T.Check(TimeRange.Week.InSnapshot, "7 d is in the snapshot");
            T.Check(TimeRange.Today.InSnapshot && TimeRange.Day.InSnapshot && TimeRange.ThreeDays.InSnapshot, "short ranges are in the snapshot");
            T.Check(!TimeRange.Month.InSnapshot && !TimeRange.Year.InSnapshot, "long ranges are not");
            // Today starts at local midnight.
            TimeZoneInfo tz = TimeZoneInfo.CreateCustomTimeZone("t", TimeSpan.FromHours(2), "t", "t");
            T.Eq(new DateTime(2026, 12, 13, 22, 0, 0, DateTimeKind.Utc), TimeRange.Today.FromUtc(now, tz).ToUniversalTime(), "Today starts at local midnight");
            DateTime from = TimeRange.Today.FromUtc(now, tz);
            T.Eq(from - (now - from), TimeRange.Today.PreviousFromUtc(now, tz), "Today previous span is as long");
            // Cover against the three classic arrays.
            int[] list = { 24, 72, 168, 720, 0 };
            int[] stats = { 24, 168, 720, 2160, 8760 };
            int[] days = { 24, 168, 720, 2160, 8760 };
            T.Eq(1, TimeRange.Cover(72, list), "3 d in the device list");
            T.Eq(1, TimeRange.Cover(72, stats), "3 d in Statistics is 7 d");
            T.Eq(1, TimeRange.Cover(72, days), "3 d in the customer report is 7 days");
            T.Eq(4, TimeRange.Cover(2160, list), "90 d in the device list is All");
            T.Eq(4, TimeRange.Cover(8760, list), "12 mo in the device list is All");
            T.Eq(4, TimeRange.Cover(8760, stats), "12 mo in Statistics");
            T.Eq(0, TimeRange.Cover(24, stats), "24 h in Statistics");
            T.Eq(4, TimeRange.Cover(99999, stats), "nothing covers: the largest");
            T.Eq(0, TimeRange.Cover(5, null), "no choices");
            ViewState v = new ViewState();
            int n = 0;
            v.RangeChanged += delegate { n++; };
            v.SetRange(TimeRange.Week);
            T.Eq(0, n, "same range raises nothing");
            v.SetRange(TimeRange.Month);
            T.Eq(1, n, "range change raises once");
            T.Eq("30d", v.Range.Id, "range set");
            int c = 0;
            v.CustomerChanged += delegate { c++; };
            v.SetCustomer("");
            T.Eq(0, c, "empty customer is still all");
            v.SetCustomer("Contoso");
            v.SetCustomer("Contoso");
            T.Eq(1, c, "customer change raises once");
            T.Eq("Contoso", v.Filter(null).Customer, "filter customer");
            T.Eq(DeviceSides.Both, v.Filter(null).Side, "filter side default");
            v.SetCustomer(null);
            T.Check(v.Filter("x").Customer == null && v.Filter("x").Side == "x", "filter all customers");
        }

        static void Layout()
        {
            T.Eq("classic", LayoutChoice.Resolve(null, null, null, false), "default layout");
            T.Eq("new", LayoutChoice.Resolve(null, "new", null, false), "saved choice");
            T.Eq("new", LayoutChoice.Resolve(null, "classic", "new", false), "cli over pref");
            T.Eq("classic", LayoutChoice.Resolve("classic", "new", "new", false), "policy over cli without shot");
            T.Eq("new", LayoutChoice.Resolve("classic", "classic", "new", true), "shot with cli wins over policy");
            T.Eq("classic", LayoutChoice.Resolve("new", null, "classic", true), "shot with classic wins over policy");
            T.Eq("new", LayoutChoice.Resolve("NEW", "classic", null, false), "policy over pref");
            T.Eq("classic", LayoutChoice.Resolve("x", "y", "z", true), "bad values are classic");
            T.Eq("classic", LayoutChoice.Resolve(null, null, "new", true) == "new" ? "classic" : "bad", "shot without policy");
            T.Check(LayoutChoice.CanSwitch(null) && LayoutChoice.CanSwitch("") && LayoutChoice.CanSwitch("x"), "can switch without a valid policy");
            T.Check(!LayoutChoice.CanSwitch("New") && !LayoutChoice.CanSwitch("classic"), "a policy locks the choice");
            T.Check(LayoutChoice.FromPolicy(null) == null, "null registry");
            string key = SettingsPolicy.Key;
            string[] bad = { null, "", "x", "  " };
            foreach (string b in bad)
            {
                MemoryRegistry r = new MemoryRegistry();
                if (b != null) r.Sz(key, LayoutChoice.PolicyValue, b);
                T.Check(LayoutChoice.FromPolicy(r) == null, "policy value '" + b + "' is ignored");
            }
            string[,] good = { { "Classic", "classic" }, { "new", "new" }, { "NEW", "new" }, { " New ", "new" } };
            for (int i = 0; i < good.GetLength(0); i++)
            {
                MemoryRegistry r = new MemoryRegistry();
                r.Sz(key, LayoutChoice.PolicyValue, good[i, 0]);
                T.Eq(good[i, 1], LayoutChoice.FromPolicy(r), "policy value " + good[i, 0]);
            }
        }

        static NavEntry Page(string id) { return NavEntry.ForPage(id, id, null); }

        static void Nav()
        {
            NavEntry e = NavEntry.ForPage("devices", "Devices", "chip=failed");
            T.Eq("page|devices", e.Key, "page key");
            T.Eq("chip=failed", e.State, "page state");
            NavHistory h = new NavHistory();
            h.Visit(NavEntry.ForOverview());
            h.Visit(NavEntry.ForPage("devices", "Devices", "chip=all"));
            h.Visit(NavEntry.ForPage("devices", "Devices", "chip=failed"));
            T.Eq(2, h.Count, "visiting a page again replaces it");
            T.Eq("chip=failed", h.Current.State, "replaced state");
            h.Visit(NavEntry.ForDevice(null, "PC1"));
            h.Visit(Page("reports"));
            // Entries: overview, devices, device, reports. Current: reports.
            h.RemoveKind(NavEntry.Page);
            T.Eq(2, h.Count, "RemoveKind drops pages");
            T.Eq(NavEntry.Device, h.Current.Kind, "position moves to the nearest entry before");
            T.Check(h.CanBack && !h.CanForward, "back and forward after RemoveKind");
            NavHistory g = new NavHistory();
            g.Visit(NavEntry.ForOverview());
            g.Visit(Page("a"));
            g.Visit(NavEntry.ForDevice(null, "PC2"));
            g.Back();
            g.Back();
            g.Visit(Page("b"));
            T.Eq(2, g.Count, "a new visit drops what was ahead");
            g.Back();
            g.Forward();
            g.RemoveKind(NavEntry.Page);
            T.Eq(1, g.Count, "only overview is left");
            T.Eq(NavEntry.Overview, g.Current.Kind, "current is overview");
            NavHistory k = new NavHistory();
            k.Visit(Page("a"));
            k.RemoveKind(NavEntry.Page);
            T.Eq(0, k.Count, "empty after removing all");
            T.Check(k.Current == null && !k.CanBack, "no current when empty");
            NavHistory m = new NavHistory();
            m.Visit(NavEntry.ForOverview());
            m.Visit(Page("a"));
            m.Visit(NavEntry.ForDevice(null, "PC3"));
            m.Back();
            m.Back();
            T.Eq(NavEntry.Overview, m.Current.Kind, "at overview");
            m.RemoveKind(NavEntry.Page);
            T.Eq(NavEntry.Overview, m.Current.Kind, "position stays on the same entry");
            T.Check(m.CanForward, "forward still has the device");
        }

        static void Pages()
        {
            foreach (string id in ShellPages.All) T.Check(ShellPages.Is(id), "page id " + id);
            T.Check(!ShellPages.Is("x") && !ShellPages.Is(null) && !ShellPages.Is("Overview"), "unknown page ids");
            T.Eq(6, ShellPages.All.Length, "six pages");
            T.Eq("overview", ShellPages.ClassicPlaceOf(ShellPages.Overview), "overview place");
            T.Eq("device", ShellPages.ClassicPlaceOf(ShellPages.Watch), "watch place");
            T.Eq("overview", ShellPages.ClassicPlaceOf(ShellPages.Settings), "settings place");
            T.Eq("overview", ShellPages.ClassicPlaceOf(ShellPages.Reports), "reports place");
            T.Eq(ShellPages.Overview, ShellPages.NewPageOf("overview"), "overview page");
            T.Eq(ShellPages.Watch, ShellPages.NewPageOf("device"), "device page");
            T.Eq(ShellPages.Devices, ShellPages.NewPageOf("list"), "list page");
        }

        // Source checks of the contract.
        static void Contract()
        {
            string[] files = { "Ui.V3Overview.cs", "Ui.V3Watch.cs", "Ui.V3Devices.cs", "Ui.V3Customers.cs", "Ui.V3Reports.cs", "Ui.V3Settings.cs" };
            string[] makes = { "MakeOverviewPage", "MakeWatchPage", "MakeDevicesPage", "MakeCustomersPage", "MakeReportsPage", "MakeSettingsPage" };
            for (int i = 0; i < files.Length; i++)
            {
                string s = System.IO.File.ReadAllText("src/" + files[i]);
                T.Check(s.Contains("IShellPage " + makes[i] + "()"), files[i] + " has " + makes[i]);
            }
            string c = System.IO.File.ReadAllText("src/Ui.ShellContract.cs");
            foreach (string m in new string[] { "void Activate(", "void Deactivate()", "void RangeChanged(", "void CustomerChanged(", "void SnapshotChanged()",
                "void RefreshNow(", "string SaveState()", "bool HandleKey(", "bool FocusSearch()", "void Shot(", "event EventHandler StateChanged" })
                T.Check(c.Contains(m), "contract has " + m);
            string h = System.IO.File.ReadAllText("tests/Harness.cs");
            T.Check(h.Contains("StartsWith(\"v30\")") && h.Contains("V30Groups.RunAll();"), "harness runs the v30 groups");
            // RangeReport stub: snapshot rows, grouped.
            RangeReport rr = RangeReport.Build(null, null, null, TimeRange.Week, DateTime.UtcNow, false);
            T.Check(rr.Rows.Count == 0 && rr.Now != null && !rr.Partial, "RangeReport of nothing");
            T.Check(rr.ByCustomer().Count == 0 && rr.ByProfile().Count == 0 && rr.PerDay(null).Count == 0, "RangeReport groups of nothing");
            // Offline stubs.
            T.Check(ConnectionLoss.Is(new System.Net.WebException("x", System.Net.WebExceptionStatus.ConnectFailure)), "connect failure is a loss");
            T.Check(!ConnectionLoss.Is(new Exception("x")) && !ConnectionLoss.Is(null), "other errors are not");
            ReadStatus rs = new ReadStatus("Contoso storage");
            int changed = 0;
            rs.Changed += delegate { changed++; };
            DateTime t = new DateTime(2026, 12, 14, 9, 42, 0, DateTimeKind.Utc);
            T.Check(OfflineText.Line(rs, t, TimeZoneInfo.Utc) == null, "online has no line");
            rs.Good(t);
            rs.Failed(new System.Net.WebException("x", System.Net.WebExceptionStatus.Timeout), t.AddMinutes(5));
            T.Check(rs.Offline && changed == 1, "offline after a lost connection");
            T.Eq("No connection – showing what was read at 09:42", OfflineText.Line(rs, t.AddMinutes(6), TimeZoneInfo.Utc), "offline line");
            T.Eq("No connection – showing what was read on 14 Dec at 09:42", OfflineText.Line(rs, t.AddDays(1), TimeZoneInfo.Utc), "offline line on another day");
            rs.Good(t.AddMinutes(10));
            T.Check(!rs.Offline && changed == 2, "back online");
        }
    
        static void Settings()
        {
            T.Eq("appearance", SettingsCatalog.Pages[1].Id, "Appearance is after General");
            T.Eq("Appearance", SettingsCatalog.Page("appearance").Title, "Appearance title");
            string[] ids = { "layout", "timerange", "sidebar" };
            string[] keys = { "Layout", "TimeRange", "SidebarFolded" };
            string[] defs = { "classic", "7d", "0" };
            for (int i = 0; i < ids.Length; i++)
            {
                SettingDef d = SettingsCatalog.Find(ids[i]);
                T.Check(d != null && d.Page == "appearance" && d.Resettable, ids[i] + " is a resettable setting of Appearance");
                T.Eq(keys[i], d.Keys[0], ids[i] + " key");
                T.Eq(defs[i], d.Defaults[0], ids[i] + " default");
                MemorySettingStore st = new MemorySettingStore();
                T.Check(!d.Changed(st), ids[i] + " starts at its default");
                st.Set(keys[i], i == 0 ? "new" : i == 1 ? "30d" : "1");
                T.Check(d.Changed(st), ids[i] + " changed");
                T.Eq(1, SettingsCatalog.ChangedAll(st).Count, ids[i] + " is in the changed list");
                T.Eq(1, SettingsCatalog.ResetOne(ids[i], st), ids[i] + " reset");
            }
            T.Eq(SettingApply.WhenClosed, SettingsCatalog.Applies("layout"), "layout is used when Settings closes");
            T.Eq(SettingApply.Now, SettingsCatalog.Applies("timerange"), "time range is used at once");
            bool found = false;
            foreach (SettingDef d in SettingsCatalog.Search("layout")) if (d.Id == "layout") found = true;
            T.Check(found, "Search finds the layout");
            T.Eq("Last 30 days", SettingValues.Text("TimeRange", "30d", "7d"), "time range in words");
            T.Eq("New", SettingValues.Text("Layout", "new", "classic"), "layout in words");
            string why;
            T.Eq("new", SettingsTransfer.Check("Layout", " NEW ", out why), "import takes new");
            T.Check(SettingsTransfer.Check("Layout", "wide", out why) == null && why != null, "import skips a bad layout");
            T.Eq("90d", SettingsTransfer.Check("TimeRange", "90D", out why), "import takes a range");
            T.Check(SettingsTransfer.Check("TimeRange", "5y", out why) == null, "import skips a bad range");
            // The policy.
            MemoryRegistry r = new MemoryRegistry();
            T.Check(SettingsPolicy.Lock("layout", r) == null, "no policy, no lock");
            r.Sz(SettingsPolicy.Key, "Layout", "New");
            PolicyLock l = SettingsPolicy.Lock("layout", r);
            T.Check(l != null && l.Value == "New", "policy New locks the layout");
            r.Sz(SettingsPolicy.Key, "Layout", "bad");
            T.Check(SettingsPolicy.Lock("layout", r) == null, "a bad policy value is ignored");
            T.Eq("3.0", SettingsPolicy.Named("Layout").Since, "policy since 3.0");
            string admx = System.IO.File.ReadAllText("policy/TrackVice.admx");
            T.Check(admx.Contains("name=\"Layout\"") && admx.Contains("SUPPORTED_TrackVice_3_0") && admx.Contains("revision=\"1.1\""), "ADMX has the Layout policy");
            // Source checks.
            string pages = System.IO.File.ReadAllText("src/Ui.Pages.cs");
            T.Check(pages.Contains("public bool Embedded") && pages.Contains("public void EmbedIn(Control host)") && pages.Contains("public void EndEmbedded()") && pages.Contains("event EventHandler LeaveRequested"), "PageForm has the embedded members");
            T.Check(pages.Contains("if (embedded) RaiseLeaveRequested();"), "Esc while embedded leaves the page and never closes");
            string ov = System.IO.File.ReadAllText("src/Ui.Overview.cs");
            T.Check(ov.Contains("event EventHandler TryNewLayout") && ov.Contains("public bool TryShown") && ov.Contains("\"Try the new UI\""), "the Overview page has the Try button");
            string cli = System.IO.File.ReadAllText("src/Program.cs");
            T.Check(cli.Contains("\"--layout\"") && cli.Contains("\"--range\"") && cli.Contains("\"--customer\"") && cli.Contains("\"--fold\"") && cli.Contains("\"--offline\""), "Program parses the layout options");
            T.Check(pages.Contains("--layout new|classic") && System.IO.File.ReadAllText("docs/REFERENCE.md").Contains("--layout new|classic"), "--layout is documented");
        }
    }
}
