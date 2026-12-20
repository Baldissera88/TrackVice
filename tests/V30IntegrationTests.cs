namespace TrackVice.Tests
{
    using System;
    using System.Text.RegularExpressions;

    // The pages of 3.0 wired into the window: what the shell does with them, and that classic stays as 2.9.2.
    public static class V30IntegrationTests
    {
        public static void Run()
        {
            Classic();
            Sources();
            Wiring();
            CustomerCounts();
            Checks();
            StatsOffline();
            LayoutSetting();
            Columns();
            Review();
        }

        // Found in the review: the top bar and the Overview headline count the same things, the status line follows
        // the page in the new layout, Reports leaves Alt+Left and Alt+Right to Back and Forward, and the Customers
        // cards keep their label and buttons in a 1320 px window.
        static void Review()
        {
            OverviewData d = new OverviewData();
            foreach (int lv in new int[] { 0, 1, 2, 1 })
            {
                AttentionTile t = new AttentionTile();
                t.Level = lv;
                d.Attention.Add(t);
            }
            int level;
            T.Eq(3, OverviewRange.AttentionCount(d, out level), "a note is not counted as needing attention");
            T.Eq(2, level, "the highest level");
            T.Eq(0, OverviewRange.AttentionCount(null, out level), "no data: nothing");
            string host = Src("Ui.ShellHost.cs"), ov = Src("Ui.V3Overview.cs");
            T.Check(host.Contains("ShellSummary.Texts(d.Now.Count, OverviewRange.AttentionCount(d, out level), out a, out b);"), "the top bar counts with AttentionCount");
            T.Check(ov.Contains("int attn = OverviewRange.AttentionCount(data, out level);"), "the Overview headline counts with AttentionCount");

            T.Eq("6 deploying, 3 need attention.", ShellSummary.StatusLine("6 deploying", "3 need attention"), "status line with attention");
            T.Eq("None deploying.", ShellSummary.StatusLine("None deploying", ""), "status line without attention");
            T.Eq("", ShellSummary.StatusLine("", ""), "status line before the first read");
            string mf = Src("Ui.MainForm.cs");
            T.Check(mf.Contains("shownSummary = ShellStatusShown ? shellStatus : Summary();"), "a new layout page other than Watch shows its own summary in the status line");
            T.Check(host.Contains("get { return NewLayout && activePage != null && activePage.Id != ShellPages.Watch; }"), "Watch and classic keep the device summary");

            const int Ctrl = 0x20000, Shift = 0x10000, Alt = 0x40000;
            T.Eq(0, ReportTabKeys.Step(Alt | 0x25), "Alt+Left is Back, not a tab");
            T.Eq(0, ReportTabKeys.Step(Alt | 0x27), "Alt+Right is Forward, not a tab");
            T.Eq(1, ReportTabKeys.Step(Ctrl | 0x09), "Ctrl+Tab: next tab");
            T.Eq(-1, ReportTabKeys.Step(Ctrl | Shift | 0x09), "Ctrl+Shift+Tab: tab before");
            T.Eq(1, ReportTabKeys.Step(Ctrl | 0x22), "Ctrl+PageDown: next tab");
            T.Eq(-1, ReportTabKeys.Step(Ctrl | 0x21), "Ctrl+PageUp: tab before");
            T.Eq(0, ReportTabKeys.Step(0x09), "Tab alone moves the focus");
            T.Check(!Src("Ui.V3Reports.cs").Contains("!= Keys.Alt) return false;"), "Reports does not take the Alt keys");

            T.Eq("Devices, 7 d", CustomerCards.DevicesLabelShort(TimeRange.Week), "short devices label");
            T.Eq("Devices, 12 mo", CustomerCards.DevicesLabelShort(TimeRange.Year), "short devices label for 12 months");
            T.Eq("Devices, today", CustomerCards.DevicesLabelShort(TimeRange.Today), "short devices label for today");
            string cu = Src("Ui.V3Customers.cs");
            T.Check(cu.Contains("label = Card.DevicesLabelShort;"), "a narrow tile uses the short label");
            T.Check(cu.Contains("FitButtons(bs, inner, gap);"), "the card buttons take the compact padding before they wrap");
            string sh = Src("Ui.Shell.cs");
            T.Check(sh.Contains("AccessibilityNotifyClients(AccessibleEvents.Focus, cursor);") && sh.Contains("a.FocusedItem = delegate { return cursor; };"), "a screen reader hears the sidebar item the arrow keys are on");
            T.Check(host.Contains("if (v3 != null && !overviewDemo) v3.StatusText = SnapshotStatusText();"), "the new Overview says when it was read and how many could not be");
            OverviewSnapshot snap = new OverviewLoader(new IOverviewSource[] { new FailingSource(new GraphException("Sign in to Intune again.", 401)) }).Read(DateTime.UtcNow, true);
            T.Eq(1, snap.Problems.Count, "an expired sign-in is a problem with its reason");
            T.Eq(0, snap.Offline.Count, "an expired sign-in is not offline");

            // Devices past 7 days says why a list failed; a lost connection is the offline line, not a reason.
            var failed = new System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<IOverviewSource, Exception>>();
            failed.Add(new System.Collections.Generic.KeyValuePair<IOverviewSource, Exception>(new FailingSource(null), new GraphException("Sign in to Intune again.", 401)));
            failed.Add(new System.Collections.Generic.KeyValuePair<IOverviewSource, Exception>(new FailingSource(null), new System.Net.WebException("down", System.Net.WebExceptionStatus.ConnectFailure)));
            string why = RangeListCache.FailedReasons(failed);
            T.Check(why.StartsWith("Contoso, devices with the agent: ", StringComparison.Ordinal) && why.Contains("Sign in to Intune again"), "the reason names the customer and the sign-in: " + why);
            T.Check(!why.Contains("down"), "a lost connection is not a reason");
            T.Eq(" 2 lists could not be read: " + why.TrimEnd('.') + ". The rows of the last read stay.", RangeListCache.FailedNote(2, why), "the note says the reason");
            T.Eq(" 1 list could not be read, so the rows of the last read stay.", RangeListCache.FailedNote(1, ""), "offline only: no reason");
            T.Eq("", RangeListCache.FailedNote(0, "x"), "nothing failed");
            string dv = Src("Ui.V3Devices.cs");
            T.Check(dv.Contains("Ctx.Problem(\"devices\", listReasons.Length > 0 ? \"Devices could not read \" + listReasons : null);"), "Devices puts the reason in the status line and takes it away after a good read");

            // The status line of a read problem goes back to the summary once a later read works.
            T.Check(host.Contains("shownProblems.Remove(key);") && host.Contains("if (old != null && statusLeft.Text == old)") && host.Contains("else ShowSummary();"), "a good read clears its own problem line");
            T.Check(host.Contains("ProblemStatus(\"overview\", snap.Problems.Count > 0 && SnapshotPageVisible ? SnapshotProblemsText(snap) : null);"), "the new layout clears the Overview problem line");
            T.Check(Src("Ui.OverviewHost.cs").Contains("ProblemStatus(\"overview\", overviewSnap.Problems.Count > 0 ? SnapshotProblemsText(overviewSnap) : null);"), "classic clears the Overview problem line");

            // Ctrl+B at every width: in a narrow window it opens the folded sidebar for the session.
            T.Eq(true, ShellFold.ShouldFold(900, false, 1.0, false), "narrow: folded");
            T.Eq(false, ShellFold.ShouldFold(900, false, 1.0, true), "narrow, opened with Ctrl+B: open");
            T.Eq(false, ShellFold.ShouldFold(900, true, 1.0, true), "narrow, opened with Ctrl+B, saved fold: open");
            T.Eq(true, ShellFold.ShouldFold(1400, true, 1.0, true), "wide: the saved choice");
            T.Eq(false, ShellFold.ShouldFold(1400, false, 1.0, true), "wide, not saved: open");
            T.Check(host.Contains("if (ShellFold.IsNarrow(ClientSize.Width, Dpi.Scale)) openedNarrow = !openedNarrow;"), "Ctrl+B in a narrow window toggles the session choice");

            // Ctrl+D: the Devices menu in classic, the Devices page in the new layout, and the shortcut list says so.
            string pg = Src("Ui.Pages.cs");
            T.Check(pg.Contains("\"Ctrl+D\", LayoutKeys ? \"The Devices page"), "the shortcut list says what Ctrl+D does in each layout");
            T.Check(mf.Contains("case Keys.Control | Keys.D: ShowDevicesMenu(); return true;"), "classic Ctrl+D is the Devices menu");
            T.Check(mf.Contains("case Keys.Control | Keys.D: ShowShellPage(ShellPages.Devices, null, true); return true;"), "new layout Ctrl+D is the Devices page");

            // An imported or reset layout is used at once, unless a policy fixes it.
            T.Eq(LayoutChoice.New, LayoutChoice.Picked(LayoutChoice.Classic, "new"), "import new while classic shows: switch");
            T.Eq(null, LayoutChoice.Picked(LayoutChoice.New, "New"), "import new while new shows: nothing");
            T.Eq(LayoutChoice.Classic, LayoutChoice.Picked(LayoutChoice.New, null), "reset while new shows: back to classic");
            T.Eq(null, LayoutChoice.Picked(null, "nonsense"), "an unknown value is classic");
            string st = Src("Ui.Settings.cs");
            T.Check(st.Contains("if (layout && !locks.ContainsKey(\"layout\"))") && st.Contains("LayoutPicked = LayoutChoice.Picked(LayoutNow, store.Get(LayoutChoice.PrefKey));"), "import and reset pick the layout unless a policy locks it");
        }

        // Statistics keeps what it showed when the connection is lost, says when it was read, and reads again when the
        // network is back. The static event is left when the window closes.
        static void StatsOffline()
        {
            string st = Src("Ui.Stats.cs");
            T.Check(st.Contains("readState.Begin();") && st.Contains("readState.Good(DateTime.UtcNow);") && st.Contains("readState.Failed(ex, DateTime.UtcNow);"), "Statistics keeps a read status");
            T.Check(st.Contains("Status(line ?? \"Reading failed: \" + ex.Message);"), "Statistics says the offline line for a lost connection");
            T.Check(st.Contains("if (watch != null) watch.Back += networkBack;") && st.Contains("if (w != null) w.Back -= networkBack;"), "Statistics joins and leaves NetworkWatch.Back");
            int fail = st.IndexOf("readState.Failed(ex", StringComparison.Ordinal);
            int keep = st.IndexOf("readSessions = sessions;", StringComparison.Ordinal);
            T.Check(fail > keep, "a failed read does not replace what was read");
        }

        // Check my setup and Check all put their result on the cards.
        static void Checks()
        {
            DateTime t = new DateTime(2026, 12, 15, 10, 42, 0);
            T.Eq("Checked 10:42: all good.", CustomerCards.CheckedText(CheckLevel.Good, t), "checked good");
            T.Eq("Checked 10:42: something ends soon.", CustomerCards.CheckedText(CheckLevel.Warn, t), "checked warn");
            T.Eq("Checked 10:42: something to fix.", CustomerCards.CheckedText(CheckLevel.Bad, t), "checked bad");
            T.Eq("Checked 10:42.", CustomerCards.CheckedText(CheckLevel.Unknown, t), "closed before the check ended");
            T.Eq("Checked 3 customers: 2 all good, 1 to fix.", CustomerCards.CheckSummary(new CheckLevel[] { CheckLevel.Good, CheckLevel.Bad, CheckLevel.Good }), "summary");
            T.Eq("Checked 1 customer: 1 not checked.", CustomerCards.CheckSummary(new CheckLevel[] { CheckLevel.Unknown }), "summary of one not checked");
            T.Eq("Checked 0 customers.", CustomerCards.CheckSummary(new CheckLevel[0]), "summary of none");
            string sc = Src("Ui.SetupCheck.cs"), cust = Src("Ui.V3Customers.cs");
            T.Check(sc.Contains("public CheckLevel Level") && sc.Contains("lastSetupCheck = d.Level;"), "the setup check gives its level");
            T.Check(cust.Contains("host.Status(CustomerCards.CheckSummary(levels));"), "Check all says the summary");
        }

        sealed class ListSource : IOverviewSource
        {
            readonly string customer;
            public readonly System.Collections.Generic.List<RemoteDeployment> Rows = new System.Collections.Generic.List<RemoteDeployment>();
            public ListSource(string customer) { this.customer = customer; }
            public string Customer { get { return customer; } }
            public string Kind { get { return OverviewKinds.Agents; } }
            public int RefreshSeconds { get { return 60; } }
            public IRemoteCatalog Catalog { get { return null; } }
            public System.Collections.Generic.List<RemoteDeployment> List(DateTime sinceUtc) { return new System.Collections.Generic.List<RemoteDeployment>(Rows); }
            public Session Load(RemoteDeployment d) { return null; }
        }

        static RemoteDeployment Dep(string key, string device, DateTime last)
        {
            RemoteDeployment d = new RemoteDeployment();
            d.Key = key;
            d.Device = device;
            d.State = State.Succeeded;
            d.LastUtc = last;
            d.StartUtc = last.AddMinutes(-30);
            return d;
        }

        // The Customers card counts devices as the Devices page does, also beyond 7 days, from the same range lists.
        static void CustomerCounts()
        {
            DateTime now = new DateTime(2026, 12, 15, 10, 0, 0, DateTimeKind.Utc);
            OverviewSnapshot snap = new OverviewSnapshot();
            snap.ReadUtc = now;
            OverviewDevice o = new OverviewDevice();
            o.Customer = "Contoso";
            o.Kind = OverviewKinds.Agents;
            o.D = Dep("c1", "CONTOSO-LT0433", now.AddDays(-1));
            snap.Devices.Add(o);
            ListSource contoso = new ListSource("Contoso"), fabrikam = new ListSource("Fabrikam");
            contoso.Rows.Add(Dep("c1", "CONTOSO-LT0433", now.AddDays(-1)));
            contoso.Rows.Add(Dep("c2", "CONTOSO-PC117", now.AddDays(-12)));
            fabrikam.Rows.Add(Dep("f1", "FAB-LT0015", now.AddDays(-20)));
            fabrikam.Rows.Add(Dep("f2", "FAB-LT0016", now.AddDays(-40)));
            var sources = new System.Collections.Generic.List<IOverviewSource> { contoso, fabrikam };
            RangeListCache lists = new RangeListCache();
            T.Check(!lists.Has(TimeRange.Month), "nothing read: the cache has no range");
            lists.Read(sources, TimeRange.Month, now, false);
            T.Check(lists.Has(TimeRange.Month) && !lists.Has(TimeRange.Quarter), "the cache knows which ranges it read");
            var counts = CustomerCards.CountForRange(snap, lists.Rows(TimeRange.Month), TimeRange.Month, now);
            int c, f;
            counts.TryGetValue("Contoso", out c);
            counts.TryGetValue("Fabrikam", out f);
            T.Eq(2, c, "30 d: Contoso has the snapshot device and the listed one, each once");
            T.Eq(1, f, "30 d: Fabrikam has the device listed in the range only");
            int rows = DeviceRows.Build(snap, lists.Rows(TimeRange.Month), null, TimeRange.Month, now).Count;
            T.Eq(rows, c + f, "the cards add up to the Devices page");
            var week = CustomerCards.CountForRange(snap, null, TimeRange.Week, now);
            T.Check(week.ContainsKey("Contoso") && week["Contoso"] == 1 && !week.ContainsKey("Fabrikam"), "7 d: the snapshot only");
            string cust = Src("Ui.V3Customers.cs"), dev = Src("Ui.V3Devices.cs");
            T.Check(cust.Contains("RangeListCache lists = Ctx != null ? Ctx.RangeLists : null;") && dev.Contains("return Ctx != null && Ctx.RangeLists != null ? Ctx.RangeLists : cache;"), "Devices and Customers share the window's range lists");
            T.Check(Src("Ui.ShellHost.cs").Contains("shellCtx.RangeLists = new RangeListCache();"), "the window makes one range list cache");
        }

        sealed class FailingSource : IOverviewSource
        {
            readonly Exception ex;
            public FailingSource(Exception ex) { this.ex = ex ?? new Exception("not read"); }
            public string Customer { get { return "Contoso"; } }
            public string Kind { get { return OverviewKinds.Agents; } }
            public int RefreshSeconds { get { return 60; } }
            public IRemoteCatalog Catalog { get { return null; } }
            public System.Collections.Generic.List<RemoteDeployment> List(DateTime sinceUtc) { throw ex; }
            public Session Load(RemoteDeployment d) { return null; }
        }

        sealed class FakeSource : IOverviewSource
        {
            public string Customer { get { return "Contoso"; } }
            public string Kind { get { return OverviewKinds.Agents; } }
            public int RefreshSeconds { get { return 60; } }
            public IRemoteCatalog Catalog { get { return null; } }
            public System.Collections.Generic.List<RemoteDeployment> List(DateTime sinceUtc) { return new System.Collections.Generic.List<RemoteDeployment>(); }
            public Session Load(RemoteDeployment d) { return null; }
        }

        // ctx.Sources gives the same objects until the customers or their places change.
        static void Sources()
        {
            SourceCache c = new SourceCache();
            var a = new System.Collections.Generic.List<IOverviewSource> { new FakeSource() };
            var b = new System.Collections.Generic.List<IOverviewSource> { new FakeSource() };
            var d = new System.Collections.Generic.List<IOverviewSource> { new FakeSource() };
            T.Check(ReferenceEquals(a, c.Get(a, "Contoso|a|1;")), "the first list is kept");
            T.Check(ReferenceEquals(a, c.Get(b, "Contoso|a|1;")), "the same signature gives the same sources");
            T.Check(ReferenceEquals(d, c.Get(d, "Contoso|a|2;")), "a new signature gives the new sources");
            T.Check(c.Get(null, "") != null, "no sources is an empty list");
            string host = Src("Ui.ShellHost.cs"), oh = Src("Ui.OverviewHost.cs");
            T.Check(host.Contains("shellCtx.Sources = delegate { string sig; return SharedSources(out sig); };"), "pages get the shared sources");
            T.Check(oh.Contains("List<IOverviewSource> sources = SharedSources(out sig);"), "the Overview read uses the shared sources");
        }

        static void Wiring()
        {
            string host = Src("Ui.ShellHost.cs"), oh = Src("Ui.OverviewHost.cs"), mf = Src("Ui.MainForm.cs");
            // Offline bar of the new layout (P7 hooks).
            T.Check(host.Contains("shellLayoutOn = delegate { return NewLayout; };"), "the offline bar knows the layout");
            T.Check(host.Contains("shellConnection = delegate { return activePage != null ? PageConnection(activePage) : null; };"), "the offline bar follows the page");
            T.Check(host.Contains("shellRetry = delegate { return activePage != null && RetryPage(activePage); };"), "Retry reads the page again");
            T.Check(Regex.IsMatch(host, @"p\.Activate\(shellCtx, state\); \}\);[\s\S]{0,200}UpdateOfflineBar\(\);"), "showing a page updates the offline bar");
            T.Check(host.Contains("ReadStatus.Combine(\"\", new ReadStatus[] { own, snap })"), "a page's status is joined with the Overview read's");
            T.Check(host.Contains("if (p.Id == ShellPages.Watch) return engine != null && engine.IsRemote && !demoOpen ? watchStatus : null;"), "Watch shows the watched device's status");
            // Watch hides the classic controls in the new layout and gives them back in classic.
            T.Check(host.Contains("if (id == ShellPages.Watch) ShowWatchPage(p);"), "Watch shows its own view");
            int w = host.IndexOf("void ShowWatchPage(", StringComparison.Ordinal);
            string body = host.Substring(w, host.IndexOf("void HideClassicDeviceControls()", StringComparison.Ordinal) - w);
            T.Check(body.Contains("HideClassicDeviceControls();") && !body.Contains("SetWatching(false)"), "Watch hides the classic controls and does not pause watching");
            T.Check(host.Contains("foreach (Control c in new Control[] { chips, rail, tabs, banner }) c.Visible = false;"), "chips, rail, tabs and banner are hidden");
            T.Check(host.Contains("if (wasPage == ShellPages.Watch) { RestoreDeviceView(); UpdateNav(); }"), "back to classic from Watch brings the device view back");
            T.Check(oh.Contains("bool was = PageVisible || deviceViewHidden;"), "the device view comes back after Watch hid it");
            T.Check(Regex.IsMatch(oh, @"void ShowDeviceView\(\)\s*\{\s*// The new layout shows the device on Watch.\s*if \(NewLayout\)"), "the device view of the new layout is Watch");
            T.Check(oh.Contains("if (PageVisible && !NewLayout)"), "opening a device in the new layout does not show the classic controls");
            T.Check(mf.Contains("&& !Program.IsAdmin && !WatchPageShown;"), "the banner stays hidden under the new Watch");
            T.Check(Src("Ui.Welcome.cs").Contains("if (WatchPageShown) { HideClassicDeviceControls(); return; }"), "leaving the welcome keeps Watch as it is");
            T.Check(oh.Contains("activePage.View != null && activePage.Id != ShellPages.Watch) PageTitle("), "Watch keeps the device in the window title");
            // The range report is built with history, cached per range, filter and snapshot.
            T.Check(host.Contains("bool history = !overviewDemo && start.Shot == null;") && host.Contains("RangeReport.Build(snap, sources, copy, r, now, history)"), "ctx.Report reads history records");
            T.Check(host.Contains("ReportCache.Key(r, f, snap != null ? snap.ReadUtc : DateTime.MinValue, DateTime.Today)"), "one report per range, filter and snapshot");
            // Pictures.
            T.Check(Regex.IsMatch(host, @"void ShotShell\(\)[\s\S]*?p\.Shot\(r\);"), "the shell pictures call page.Shot");
            // Settings: one copy of what the window does around Settings.
            string set = Src("Ui.V3Settings.cs");
            T.Check(set.Contains("return new V3SettingsPage(WireSettings, AfterSettings);") && !set.Contains("void SettingsPageWire") && !set.Contains("void SettingsPageAfter"), "the Settings page uses WireSettings and AfterSettings");
            T.Check(Regex.IsMatch(mf, @"d\.LayoutChanged \+= delegate\s*\{\s*if \(!d\.Embedded \|\| d\.LayoutPicked == null\) return;[\s\S]{0,200}SetLayoutLater\(toNew, true\);"), "the Settings page switches the layout after the click, classic when it closes");
            T.Check(mf.Contains("d.RestartRequested = false;") && mf.Contains("d.ReadAgain = false;"), "AfterSettings acts on each request once");
            // One OpenRemote.
            string dev = Src("Ui.V3Devices.cs");
            T.Check(dev.Contains("OpenRemote(kind, false, DeviceSides.Both, hours);") && !dev.Contains("new RemoteDialog("), "the Devices page opens lists through OpenRemote");
            T.Check(mf.Contains("OpenRemote(kind, demo, side, -1);") && mf.Contains("if (presetHours >= 0) d.PresetHours = presetHours;"), "classic lists keep their own period");
            // The Overview read runs while a page that shows it is visible.
            T.Check(Src("Ui.Refresh.cs").Contains("if (!(OverviewVisible || SnapshotPageVisible) || !WindowShown"), "the read goes on when the window comes back on a snapshot page");
            T.Check(oh.Contains("if ((OverviewVisible || SnapshotPageVisible) && WindowShown) RefreshOverview(false);"), "the timer reads on snapshot pages");
            T.Check(oh.Contains("if (overviewPage == null && !NewLayout) return;"), "RefreshOverview runs in the new layout");
            // A lost connection is said by the offline bar.
            T.Check(mf.Contains("bool lostRemote = err != null && e.IsRemote && ConnectionLoss.Is(err);"), "no Reading failed text for a lost connection");
        }

        static string Src(string f) { return System.IO.File.ReadAllText("src/" + f).Replace("\r\n", "\n"); }

        // Classic pictures differ from 2.9.2 only by the Try button, the Appearance subject and the palette entries.
        static void Classic()
        {
            string ov = Src("Ui.Overview.cs");
            T.Check(ov.Contains("Control[] items = { bCustomer, side, searchField, bSearch, bRefresh, bThisPc, bReport };"), "the classic Overview toolbar has the 2.9.2 items");
            T.Check(ov.Contains("col.Controls.Add(bTryNew);"), "Try the new UI sits at the top right of the page");
            T.Check(Regex.IsMatch(ov, @"int tw = bTryNew\.Visible \? bTryNew\.Width \+ Dpi\.S\(16\) : 0;(\s*if \(versionChip != null\)[^\n]*)?\s*int hh = headline\.Measure\(w - tw\);"), "the headline leaves room for the Try button");
            string pages = Src("Ui.Pages.cs");
            int keys = pages.IndexOf("if (LayoutKeys)", StringComparison.Ordinal);
            T.Check(keys > 0 && pages.IndexOf("Ctrl+1 to Ctrl+6", StringComparison.Ordinal) > keys, "the new layout keys are listed only in the new layout");
            T.Check(Src("Ui.ShellHost.cs").Contains("AboutDialog.LayoutKeys = toNew;"), "the layout sets which keys the shortcuts list");
        }

        static void LayoutSetting()
        {
            T.Eq("The window changes when you close Settings, or at once on the Settings page.", SettingsCatalog.ApplyTextOf("layout"), "the layout row says when it is used");
            T.Check(!SettingsCatalog.ApplyTextOf("layout").Contains("read again"), "the layout does not read the device again");
            T.Check(!SettingsCatalog.ReadsAgain("layout") && SettingsCatalog.ReadsAgain("history") && SettingsCatalog.ReadsAgain("wmi") && !SettingsCatalog.ReadsAgain("theme"), "only device settings read again");
            foreach (SettingDef d in SettingsCatalog.All)
                if (d.Id != "layout") T.Eq(SettingsCatalog.ApplyText(SettingsCatalog.Applies(d.Id)), SettingsCatalog.ApplyTextOf(d.Id), "classic words unchanged: " + d.Id);
            string dlg = Src("Ui.Settings.cs");
            T.Check(dlg.Contains("if (SettingsCatalog.ReadsAgain(d.Id)) ReadAgain = true;"), "Reset of the layout does not read the device again");
        }

        // The Devices page columns: wide enough for every column at 1320 px and 125 %, and in a 900 px window (about
        // 768 px for the table) Agent goes first, so Last seen and a whole State label stay.
        static void Columns()
        {
            ColumnFit.Spec[] specs = {
                new ColumnFit.Spec(120, 160, 1, 0, 1), new ColumnFit.Spec(135, 170, 2, 0, 0), new ColumnFit.Spec(100, 120, 2, 3, 0),
                new ColumnFit.Spec(190, 260, 2, 0, 3), new ColumnFit.Spec(72, 110, 3, 1, 0), new ColumnFit.Spec(120, 130, 2, 2, 0) };
            ColumnFit.Plan wide = ColumnFit.Fit(specs, 1000);
            bool all = true;
            foreach (bool h in wide.Hidden) if (h) all = false;
            T.Check(all, "1320 px: every column of the Devices page shows");
            ColumnFit.Plan p = ColumnFit.Fit(specs, 766);
            T.Check(p.Hidden[4] && !p.Hidden[5] && !p.Hidden[2], "900 px: Agent hides first, Last seen and Customer stay");
            T.Check(p.Widths[1] >= 135, "900 px: the State label is whole");
            string dev = Src("Ui.V3Devices.cs");
            T.Check(dev.Contains("Col(\"State\", 135, 170, 2, 0, 0,") && dev.Contains("Col(\"Device\", 120, 160, 1, 0, 1,") && dev.Contains("Col(\"Agent\", 70, 110, 3, 1, 0,") && dev.Contains("Col(\"Last seen\", 120, 130, 2, 2, 0,"), "the page uses these columns");
        }
    }
}
