namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.Linq;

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
            Host();
            Cache();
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
            T.Eq(Features.Mobile ? 7 : 6, ShellPages.All.Length, "six pages, seven with Mobile");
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
            T.Check(rr.ByCustomer().Count == 0 && rr.ByProfile().Count == 0, "RangeReport groups of nothing");
            // PerDay lists every local day of the range (7 d: 7 or 8 days, the first a part day), each empty.
            List<DayCount> days = rr.PerDay(TimeZoneInfo.Utc);
            int sum = 0;
            foreach (DayCount dc in days) sum += dc.Done + dc.Failed;
            T.Check((days.Count == 7 || days.Count == 8) && sum == 0, "RangeReport days of nothing are listed and empty");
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
    
        static string Src(string f) { return System.IO.File.ReadAllText("src/" + f).Replace("\r\n", "\n"); }

        static int Count(string text, string find)
        {
            int n = 0, i = 0;
            while ((i = text.IndexOf(find, i, StringComparison.Ordinal)) >= 0) { n++; i += find.Length; }
            return n;
        }

        // Source checks of the shell: the window code is not in the test build, so its rules are read from the text.
        static void Host()
        {
            string host = Src("Ui.ShellHost.cs"), oh = Src("Ui.OverviewHost.cs"), mf = Src("Ui.MainForm.cs"), pal = Src("Ui.CommandPalette.cs");
            // Pages: ShowPage hides every registered page.
            T.Check(oh.Contains("foreach (Control c in inWindowPages) if (c != p) c.Visible = false;"), "ShowPage hides every registered page");
            T.Check(oh.Contains("foreach (Control c in inWindowPages) c.Visible = false;"), "HidePages hides every registered page");
            T.Check(oh.Contains("inWindowPages.Add(page);"), "a classic page is registered when it is made");
            T.Check(host.Contains("inWindowPages.Add(v);"), "the view of a new page is registered when it is made");
            T.Check(oh.Contains("if (NewLayout) { ShowShellPage(ShellPages.Overview, null, record); return; }"), "Home goes to the Overview page in the new layout");
            T.Check(oh.Contains("else if (e.Kind == NavEntry.Page) ShowShellPage(e.PageId, e.State, false);"), "Back and Forward show a page again with its state");
            T.Check(oh.Contains("SaveActiveState();\n                nav.Visit(n);"), "the state of the page is kept before a device is opened");
            // Switching: SetLayout is called only through BeginInvoke from page and settings handlers.
            int direct = 0;
            foreach (string f in System.IO.Directory.GetFiles("src", "Ui.*.cs"))
            {
                string t = System.IO.File.ReadAllText(f);
                foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(t, @"(?<![\w])SetLayout\("))
                {
                    string name = System.IO.Path.GetFileName(f);
                    if (name == "Ui.ShellHost.cs") continue;
                    direct++;
                    T.Check(false, name + " calls SetLayout directly");
                }
            }
            T.Eq(0, direct, "no file but the shell calls SetLayout");
            T.Check(host.Contains("BeginInvoke((MethodInvoker)delegate { Safe.Run(delegate { SetLayout(toNew, save); }); });"), "SetLayoutLater goes through BeginInvoke");
            T.Check(Count(host, "SetLayout(") == 3 && host.Contains("void SetLayout(bool toNew, bool save)") && host.Contains("if (!NewLayout) SetLayout(true, false);"), "SetLayout is only called by the shell itself (a screenshot) and SetLayoutLater");
            T.Check(oh.Contains("SetLayoutLater(true, true)") && mf.Contains("SetLayoutLater(d.LayoutPicked == LayoutChoice.New, true)") && pal.Contains("SetLayoutLater(!NewLayout, true)"), "Try, Settings and the palette switch later");
            T.Check(host.Contains("if (!LayoutChoice.CanSwitch(layoutPolicy)) return;"), "a policy stops the switch");
            T.Check(host.Contains("nav.RemoveKind(NavEntry.Page);"), "leaving the new layout drops its page entries from Back and Forward");
            T.Check(host.Contains("LayoutChoice.Resolve(layoutPolicy, Prefs.Get(LayoutChoice.PrefKey, null), start.Layout, start.Shot != null)"), "the layout is chosen by policy, saved choice and --layout");
            T.Check(oh.Contains("p.TryShown = LayoutChoice.CanSwitch(layoutPolicy);"), "a policy hides Try the new UI");
            T.Check(pal.Contains("if (LayoutChoice.CanSwitch(layoutPolicy))"), "a policy leaves the switch entries out of the palette");
            // Keys.
            T.Check(mf.Contains("if (NewLayout && NewLayoutKey(keyData)) return true;"), "the new layout keys run only in the new layout");
            T.Eq(1, Count(mf, "activePage.HandleKey(keyData)"), "HandleKey is called in one place");
            int at = mf.IndexOf("bool NewLayoutKey(Keys keyData)", StringComparison.Ordinal), end = mf.IndexOf("protected override bool ProcessCmdKey", StringComparison.Ordinal);
            string keys = mf.Substring(at, end - at);
            T.Check(keys.Contains("activePage.HandleKey(keyData)"), "the page gets the key first");
            foreach (string k in new string[] { "Keys.D1", "Keys.D2", "Keys.D3", "Keys.D4", "Keys.D5", "Keys.D6", "Keys.Control | Keys.B" })
            {
                T.Check(keys.Contains(k), "the new layout has " + k);
                T.Eq(1, Count(mf, k), k + " is only in the new layout keys");
            }
            T.Check(Count(mf, "if (activePage == null || activePage.Id == ShellPages.Watch) return false;") == 2, "Ctrl+F and F5 on Watch are the classic ones");
            // Constructor: the classic children are added in the same order, and the shell is added after them.
            int c0 = mf.IndexOf("Controls.Add(content);", StringComparison.Ordinal), c1 = mf.IndexOf("Controls.Add(statusBar);", StringComparison.Ordinal);
            T.Check(c0 > 0 && c1 > c0, "the constructor adds the classic children");
            string seq = string.Join(",", System.Text.RegularExpressions.Regex.Matches(mf.Substring(c0, c1 - c0 + 30), @"Controls\.Add\((\w+)\)").Cast<System.Text.RegularExpressions.Match>().Select(m => m.Groups[1].Value).ToArray());
            T.Eq("content,tabs,rail,chips,banner,busyBar,header,statusBar", seq, "the classic children are added in the same order");
            T.Check(mf.IndexOf("BuildShell();", StringComparison.Ordinal) > c1 && mf.IndexOf("WireOffline();", StringComparison.Ordinal) > mf.IndexOf("BuildShell();", StringComparison.Ordinal), "BuildShell and WireOffline come after the classic children");
            T.Check(host.Contains("Controls.Add(topBar);\n            Controls.Add(sidebar);"), "the top bar and the sidebar are added last, so they are docked first");
            T.Check(host.Contains("header.Visible = !toNew;") && host.Contains("sidebar.Visible = toNew;") && host.Contains("topBar.Visible = toNew;"), "the chrome toggles the header, the sidebar and the top bar only");
            // The page host.
            T.Check(host.Contains("p.Activate(shellCtx, state)") && host.Contains("p.Deactivate()"), "pages are activated and deactivated");
            T.Check(host.Contains("IShellPage MakeOverviewPage") == false && host.Contains("MakeOverviewPage()") && host.Contains("MakeSettingsPage()"), "the host calls every Make*Page");
            T.Check(oh.Contains("(OverviewVisible || SnapshotPageVisible) && WindowShown") && oh.Contains("if (overviewPage == null && !NewLayout) return;"), "the Overview read goes on while a page that uses it is shown");
            T.Check(oh.Contains("NotifySnapshot();"), "a new read reaches the page");
            // Every page class implements Shot.
            foreach (string f in System.IO.Directory.GetFiles("src", "Ui.*.cs"))
            {
                string t = System.IO.File.ReadAllText(f);
                System.Text.RegularExpressions.MatchCollection ms = System.Text.RegularExpressions.Regex.Matches(t, @"class (\w+)\s*:\s*(?:ShellPage|IShellPage)");
                for (int i = 0; i < ms.Count; i++)
                {
                    string name = ms[i].Groups[1].Value;
                    if (name == "PlaceholderPage") continue;
                    int to = i + 1 < ms.Count ? ms[i + 1].Index : t.Length;
                    T.Check(t.Substring(ms[i].Index, to - ms[i].Index).Contains("void Shot("), name + " implements Shot");
                }
            }
            // Sidebar, top bar, settings.
            string sh = Src("Ui.Shell.cs");
            T.Check(sh.Contains("PaintedAccessible") && sh.Contains("AccessibleName = \"Main\"") && sh.Contains("Keys.Up") && sh.Contains("Keys.Down") && sh.Contains("Keys.Enter"), "the sidebar has an accessible name and the arrow keys");
            T.Check(sh.Contains("new HeaderSearch()") && sh.Contains("class RangeButton") && sh.Contains("class CustomerButton"), "the top bar has the search, the customer and the range");
            T.Check(sh.Contains("foreach (TimeRange r in TimeRange.All)") && sh.Contains("view.SetRange(pick)"), "the range button lists every range");
            T.Check(!sh.Contains("CustomerUi.Book.Current ="), "the customer filter never changes the customer in use");
            T.Check(!sh.Contains("Prefs.Set(\"TimeRange\""), "a range change at the top is for this session only");
            T.Check(Src("Ui.SettingsAppearance.cs").Contains("Prefs.Set(\"TimeRange\", pick.Id)"), "the setting saves the start range");
            T.Check(Src("Ui.SettingsAppearance.cs").Contains("segLayout") && Src("Ui.SettingsAppearance.cs").Contains("locks.TryGetValue(\"layout\""), "the layout row follows a policy");
            T.Check(Src("Ui.Settings.cs").Contains("case SettingsCatalog.Appearance: BuildAppearance(l); break;") && Src("Ui.Settings.cs").Contains("public event EventHandler ThemeChanged, IntervalChanged, StuckChanged, LayoutChanged, SidebarChanged;"), "Settings has the Appearance subject and LayoutChanged");
            T.Check(mf.Contains("void AfterSettings(SettingsDialog d)") && mf.Contains("void WireSettings(SettingsDialog d)") && mf.Contains("d.ShowDialog(this);\n                AfterSettings(d);"), "the classic Settings dialog uses WireSettings and AfterSettings");
            T.Check(mf.Contains("ShowShellPage(ShellPages.Settings, ShellPages.SettingsState("), "OpenSettings goes to the Settings page in the new layout");
            T.Check(host.Contains("ShotShell()") && mf.Contains("if (NewLayout && ShellPages.Is(start.Page))") && mf.Contains("try { ShotShell(); }"), "--layout new --page shows the page");
            T.Check(host.Contains("r.Offline = start.Offline;") && host.Contains("start.Pick) : start.Select;"), "the shot request carries --select, --tab and --offline");
        }

        static void Cache()
        {
            T.Eq(false, ShellFold.ShouldFold(1000, false, 1.0), "1000 px is wide enough");
            T.Eq(true, ShellFold.ShouldFold(999, false, 1.0), "999 px folds");
            T.Eq(true, ShellFold.ShouldFold(1400, true, 1.0), "the saved fold in a wide window");
            T.Eq(true, ShellFold.ShouldFold(1100, false, 1.25), "125 % scale folds at 1250 px");
            T.Eq(false, ShellFold.ShouldFold(1250, false, 1.25), "125 % scale at 1250 px");
            string a, b;
            ShellSummary.Texts(6, 3, out a, out b);
            T.Eq("6 deploying", a, "summary deploying");
            T.Eq("3 need attention", b, "summary attention");
            ShellSummary.Texts(0, 1, out a, out b);
            T.Eq("None deploying", a, "summary none deploying");
            T.Eq("1 needs attention", b, "summary one");
            ShellSummary.Texts(2, 0, out a, out b);
            T.Eq("", b, "no attention, no second part");
            Dictionary<string, string> st = ShellPages.ParseState("tab=customers;chip=failed;bad;=x");
            T.Eq("customers", st["tab"], "state tab");
            T.Eq("failed", st["CHIP"], "state keys ignore case");
            T.Eq(2, st.Count, "bad parts are skipped");
            T.Eq(0, ShellPages.ParseState(null).Count, "no state");
            T.Eq("page=appearance;setting=layout", ShellPages.SettingsState("appearance", "layout"), "settings state");
            T.Eq("setting=layout", ShellPages.SettingsState(null, "layout"), "settings state without a page");
            T.Eq(null, ShellPages.SettingsState(null, ""), "settings state of nothing");
            // The report cache: one build per range, customer, side and snapshot.
            OverviewFilter f = new OverviewFilter();
            f.Customer = "Contoso";
            DateTime read = new DateTime(2026, 12, 14, 9, 0, 0, DateTimeKind.Utc);
            string k1 = ReportCache.Key(TimeRange.Week, f, read, DateTime.Today);
            string k2 = ReportCache.Key(TimeRange.Month, f, read, DateTime.Today);
            f.Customer = "contoso";
            T.Eq(k1, ReportCache.Key(TimeRange.Week, f, read, DateTime.Today), "the key ignores the case of the customer");
            T.Check(k1 != k2, "another range, another key");
            T.Check(k1 != ReportCache.Key(TimeRange.Week, f, read.AddSeconds(1), DateTime.Today), "another snapshot, another key");
            f.Side = "sccm";
            T.Check(k1 != ReportCache.Key(TimeRange.Week, f, read, DateTime.Today), "another side, another key");
            T.Check(ReportCache.Key(TimeRange.Today, null, read, new DateTime(2026, 12, 14)) != ReportCache.Key(TimeRange.Today, null, read, new DateTime(2026, 12, 15)), "Today is another report the next day");
            T.Eq(ReportCache.Key(TimeRange.Week, null, read, new DateTime(2026, 12, 14)), ReportCache.Key(TimeRange.Week, null, read, new DateTime(2026, 12, 15)), "other ranges do not care about the day");
            ReportCache c = new ReportCache();
            int calls = 0;
            RangeReport rep = new RangeReport();
            T.Check(c.Wait("k", delegate { calls++; }), "the first asker builds");
            T.Check(!c.Wait("k", delegate { calls++; }), "the second asker waits");
            List<Action<RangeReport>> waiters = c.Finish("k", rep);
            T.Eq(2, waiters.Count, "both are called");
            foreach (Action<RangeReport> w in waiters) w(rep);
            T.Eq(2, calls, "both callbacks ran");
            RangeReport got;
            T.Check(c.TryGet("k", out got) && got == rep, "the report is kept");
            T.Check(c.Wait("k2", null), "another key builds");
            for (int i = 0; i < 12; i++) { c.Wait("x" + i, null); c.Finish("x" + i, new RangeReport()); }
            T.Eq(ReportCache.Max, c.Count, "the newest eight are kept");
            T.Check(!c.TryGet("k", out got), "the oldest is dropped");
            c.Clear();
            T.Eq(0, c.Count, "cleared");
        }
    }
}
