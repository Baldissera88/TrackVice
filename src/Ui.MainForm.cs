namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.Drawing.Imaging;
    using System.Globalization;
    using System.IO;
    using System.Runtime.InteropServices;
    using System.Text;
    using System.Threading;
    using System.Windows.Forms;

    public sealed partial class MainForm : Form
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        const int TabProgress = 0, TabTimeline = 1, TabGantt = 2, TabFindings = 3, TabSession = 4;

        Theme theme;
        Engine engine;
        bool busy, watching, loadedOnce;
        readonly StartOptions start;
        readonly BusyBar busyBar = new BusyBar();
        readonly System.Windows.Forms.Timer pollTimer = new System.Windows.Forms.Timer();
        readonly System.Windows.Forms.Timer clockTimer = new System.Windows.Forms.Timer();
        DateTime lastUpdate = DateTime.MinValue;
        CompactView compact;
        IRemoteCatalog intuneCatalog, sccmCatalog, agentCatalog;
        GraphClient graph;
        // The customer of the device being watched, for the status bar.
        string watchedCustomer;

        readonly List<IThemed> themed = new List<IThemed>();
        readonly Panel header = new Panel();
        readonly Label title = new Label();
        readonly Label subtitle = new Label();
        readonly FlowLayoutPanel toolbar = new FlowLayoutPanel();
        readonly Panel banner = new Panel();
        readonly Label bannerText = new Label();
        readonly FlowLayoutPanel chips = new FlowLayoutPanel();
        readonly PhaseRail rail = new PhaseRail();
        readonly TabStrip tabs = new TabStrip();
        readonly Panel content = new Panel();
        readonly Panel statusBar = new Panel();
        readonly Label statusLeft = new Label();
        readonly StatusSegments statusRight = new StatusSegments();
        readonly Control[] views = new Control[5];
        readonly GanttPage gantt = new GanttPage();
        readonly List<Control> plain = new List<Control>();

        FlatButton bWatch, bOpen, bDevices, bCustomers, bSave, bExport, bLogVice, bCompact, bTheme, bSettings, bAbout, bAdmin;
        OverallChip overall;
        // What items took on other devices of the customer or in the reference, for the overall percentage.
        ExpectedTimes expected;
        object expectedFor;
        StatChip cItems, cActive, cWaiting, cFailed, cFindings;
        string chipFilter;

        readonly ItemList list = new ItemList();
        readonly RichTextBox itemDetail = Detail();
        readonly FlatButton bItemLog = new FlatButton("Open in LogVice", Glyphs.Log);
        readonly FlatButton bItemCopy = new FlatButton("Copy details", Glyphs.Copy);
        readonly TextBox search = new TextBox();
        readonly System.Windows.Forms.Timer searchTimer = new System.Windows.Forms.Timer();
        // The timeline's own search: typing there filters the events only, not the items again.
        readonly System.Windows.Forms.Timer tlSearchTimer = new System.Windows.Forms.Timer();
        string shownSig;

        readonly Table<TEvent> timeline = new Table<TEvent>();
        readonly RichTextBox eventDetail = Detail();
        readonly TextBox tlSearch = new TextBox();
        readonly FlatButton bProblems = new FlatButton("Errors and warnings", null);
        readonly FlatButton bThisItem = new FlatButton("Selected item only", null);
        FlatButton bClearFilters, bExpandAll, bCollapseAll;
        Segmented rowSize;
        // The device the remembered folds of the list belong to, and whether a picture ignores them.
        string foldsFor;
        bool ignoreFolds;
        bool problemsOnly, thisItemOnly;
        int timelineCount = -1;

        readonly Table<Finding> findings = new Table<Finding>();
        Engine findingsOf;
        readonly RichTextBox findingDetail = Detail();
        // Under a finding: the Vice tools that help with it.
        readonly FlatButton bFindLog = new FlatButton("Open in LogVice", Glyphs.Log);
        readonly FlatButton bFindPolicy = new FlatButton("Policies in PolicyVice", Glyphs.Shield);
        readonly Panel findingFoot = new Panel();
        Finding shownFinding;
        readonly RichTextBox sessionView = Detail();

        public MainForm(StartOptions o)
        {
            start = o ?? new StartOptions();
            StartHistory();
            Safe.Reporter = delegate (Exception ex) { Status("That did not work: " + LaunchGuard.Message(ex)); };
            Safe.Status = delegate (string s) { Status(s); };
            // Notes, pins and hidden devices that could not be saved: said once in the status line (KeptFileProblems).
            KeptFileProblems.Say = delegate (string t)
            {
                try { if (IsHandleCreated && !IsDisposed) BeginInvoke((MethodInvoker)delegate { Status(t); }); }
                catch (Exception) { }
            };
            Text = "TrackVice";
            Icon = Program.AppIcon();
            Font = Fonts.Ui;
            KeyPreview = true;
            Draw.Follow(this, delegate { return theme; });
            StartPosition = FormStartPosition.CenterScreen;
            Size = new Size(Dpi.S(1320), Dpi.S(860));
            MinimumSize = new Size(Dpi.S(600), Dpi.S(400));
            if (start.Shot == null) LoadBounds();
            StartTrace.Mark("bounds");
            if (!start.Size.IsEmpty)
            {
                StartPosition = FormStartPosition.Manual;
                Location = new Point(0, 0);
                Size = start.Size;
            }
            BuildHeader();
            StartTrace.Mark("header");
            BuildNav();
            StartTrace.Mark("nav");
            BuildHeaderFold();
            BuildReference();
            BuildSupport();
            StartTrace.Mark("support");
            BuildViews();
            StartTrace.Mark("views");
            Controls.Add(content);
            Controls.Add(tabs);
            Controls.Add(rail);
            Controls.Add(chips);
            Controls.Add(banner);
            busyBar.Dock = DockStyle.Top;
            Controls.Add(busyBar);
            themed.Add(busyBar);
            Controls.Add(header);
            Controls.Add(statusBar);
            BuildShell();
            WireOffline();
            theme = Theme.Named(start.Theme ?? Theme.SavedName());
            ApplyTheme();
            StartTrace.Mark("theme");
            tabs.SelectedChanged += Safe.Wrap(delegate { ShowView(); });
            ShowView();
            pollTimer.Tick += Safe.Wrap(delegate { Poll(); });
            Finder.StuckAfter = TimeSpan.FromMinutes(Settings.StuckMinutes);
            CustomerUi.Switched += CustomerSwitched;
            if (StartTrace.On) Paint += delegate { StartTrace.Once("first paint"); };
            clockTimer.Interval = 1000;
            clockTimer.Tick += Safe.Wrap(delegate { Tick(); });
            clockTimer.Start();
            // Screenshots show usage data as a build that has it.
            Telemetry.ShotDemo = start.Shot != null;
            Shown += Safe.Wrap(delegate
            {
                StartTrace.Mark("shown");
                // The window is drawn before the rest of the start, so it does not stay blank while that runs.
                list.EmptyText = "Starting\u2026";
                busyBar.Running = true;
                DrawNow(this);
                StartTrace.Mark("drawn");
                try { if (start.Shot == null) RestoreIntune(); }
                catch (Exception) { }
                StartTrace.Mark("sign-in restored");
                // Sessions read for Statistics, Compare and reports note their items for the live view names file.
                if (start.Shot == null) AgentCatalog.Seen = delegate (Session x) { AgentSeen.Add(IntuneKey, x, DateTime.UtcNow); };
                // The sentence of a customer that is read from Intune says so when Status through Intune was set up for it here.
                if (start.Shot == null && start.Demo == null) CustomerCards.HasStatus = IntuneStatusUi.SetUpFor;
                TakeHistory();
                CheckYourStorage();
                Safe.Run(delegate { CheckCustomerStorages(); });
                StartTrace.Mark("storage checked");
                StartUpdateCheck();
                StartTrace.Mark("update check started");
                TidyLocalData();
                if (start.Remote != null && start.Pick != null)
                {
                    // --at (minutes) moves the demo site on, so a picture can show a later moment of a run.
                    if (start.At > 0) DemoSccm.AheadAtStart = start.At;
                    IRemoteCatalog c = RemoteDialog.DemoCatalog(start.Remote);
                    if (ShotNewerRun(c)) return;
                    foreach (RemoteDeployment d in c.List(DateTime.UtcNow.AddDays(-30)))
                        if (d.Device.IndexOf(start.Pick, StringComparison.OrdinalIgnoreCase) >= 0) { watchedCustomer = CustomerBook.Demo().Current.Name; Begin(Engine.ForRemote(c.Open(d), d), true); return; }
                }
                if (start.Wall && start.Shot == null) { Begin(Settings.NewLive(), true); OpenWall(start.Upload, false); return; }
                if (start.Remote != null && start.Shot == null) { Begin(Engine.ForDemo("autopilot"), true); OpenRemote(start.Remote, true); return; }
                if (start.Demo != null && ShotMdmDevice()) return;
                if (start.Demo != null) Begin(Engine.ForDemo(start.Demo), true);
                else if (start.File != null) BeginFile(start.File, Safe.Report);
                else if (start.Folder != null) Begin(Engine.ForFolder(start.Folder), false);
                else
                {
                    Engine live = Settings.NewLive();
                    StartTrace.Mark("live engine");
                    Begin(live, true);
                    StartTrace.Mark("reading started");
                    MaybeWelcome();
                    StartTrace.Mark("welcome");
                    MaybeOverview();
                }
                StartTrace.Mark("shown done");
            });
        }

        static int Hours
        {
            get { return Settings.Hours; }
        }

        // ---------- building ----------

        void BuildHeader()
        {
            header.Dock = DockStyle.Top;
            header.Height = Dpi.S(80);
            title.Text = "TrackVice";
            title.Font = Fonts.Title;
            title.AutoSize = true;
            title.Location = new Point(Dpi.S(54), Dpi.S(10));
            subtitle.AutoSize = true;
            subtitle.Font = Fonts.Small;
            subtitle.Location = new Point(Dpi.S(22), Dpi.S(38));
            toolbar.Dock = DockStyle.None;
            toolbar.AutoSize = true;
            // The default only grows: after a wide window the bar kept its width and lay over the title in a narrow one.
            toolbar.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            toolbar.WrapContents = false;
            toolbar.FlowDirection = FlowDirection.LeftToRight;
            toolbar.Padding = new Padding(0, Dpi.S(8), Dpi.S(12), 0);

            bWatch = Button("Watch", Glyphs.Watch, delegate { ToggleWatch(); });
            bOpen = Button("Open", Glyphs2.Folder, delegate { OpenMenu().Show(bOpen, new Point(0, bOpen.Height)); });
            bDevices = Button("Devices", Glyphs2.Apps, delegate { ShowDevicesMenu(); });
            bCustomers = Button("Customers", Glyphs2.People, delegate { ShowCustomersMenu(); });
            bSave = Button("Save", Glyphs.Save, delegate { SaveMenu().Show(bSave, new Point(0, bSave.Height)); });
            bExport = Button("Export", Glyphs.Export, delegate { ExportMenu().Show(bExport, new Point(0, bExport.Height)); });
            bLogVice = Button("Vice tools", Glyphs2.Tools, delegate { LogViceMenu().Show(bLogVice, new Point(0, bLogVice.Height)); });
            bCompact = Button("Compact", Glyphs2.Device, delegate { ToggleCompact(); });
            bTheme = Button("", Glyphs.Theme, delegate { CycleTheme(); });
            bSettings = Button("", Glyphs2.Settings, delegate { OpenSettings(); });
            bAbout = Button("", Glyphs2.Help, delegate { HelpMenu().Show(bAbout, new Point(bAbout.Width, bAbout.Height), ToolStripDropDownDirection.BelowLeft); });
            if (Fonts.Icons == null)
            {
                bTheme.Text = "Theme";
                bSettings.Text = "Settings";
                bAbout.Text = "Help";
            }
            Tip(bWatch, "Follow the device live, or pause (Ctrl+W)");
            Tip(bOpen, "Watch this device, open a saved session or a folder of logs, or play a demo (Ctrl+O)");
            Tip(bDevices, "Follow other devices: Intune / cloud for Autopilot and devices with the TrackVice agent, SCCM / on-premises for task sequences from your site (Ctrl+D)");
            Tip(bSave, "Save the session, or collect it with its logs in a zip (Ctrl+S)");
            Tip(bCustomers, "Customers: set one up, add Intune or a task sequence, check the setup, update the agents");
            Tip(bExport, "Export an HTML report or every event as CSV (Ctrl+E)");
            Tip(bLogVice, "The other Vice tools: the logs of this deployment in LogVice, and the policies of this PC in PolicyVice. One that is not on this PC is downloaded after you say yes.");
            Tip(bCompact, "A small window that stays on top, for OOBE and for watching over a shoulder (Ctrl+M)");
            Tip(bTheme, "Change the theme");
            Tip(bSettings, "Settings: history to read, how often to read, sources, LogVice (Ctrl+,)");
            Tip(bAbout, "Help: getting started, the welcome page, the guide, the command line, keyboard shortcuts and About TrackVice (F1)");
            foreach (FlatButton b in new FlatButton[] { bWatch, bOpen, bDevices, bCustomers, bSave, bExport, bLogVice, bCompact, bTheme, bSettings, bAbout })
            {
                b.Margin = new Padding(Dpi.S(2), 0, 0, 0);
                toolbar.Controls.Add(b);
            }
            header.Controls.Add(title);
            header.Controls.Add(subtitle);
            header.Controls.Add(toolbar);

            banner.Dock = DockStyle.Top;
            banner.Height = Dpi.S(44);
            banner.Padding = new Padding(Dpi.S(20), Dpi.S(6), Dpi.S(20), Dpi.S(6));
            banner.Visible = false;
            bannerText.Dock = DockStyle.Fill;
            bannerText.TextAlign = ContentAlignment.MiddleLeft;
            bannerText.Text = "TrackVice is not running as administrator. The ConfigMgr and Intune logs, the ESP keys and some event logs need administrator rights.";
            bAdmin = new FlatButton("Restart as administrator", Glyphs.Shield);
            bAdmin.Primary = true;
            bAdmin.Dock = DockStyle.Right;
            bAdmin.Click += Safe.Wrap(delegate { if (Program.RestartElevated()) Close(); else Status("TrackVice was not restarted as administrator."); });
            themed.Add(bAdmin);
            banner.Controls.Add(bannerText);
            banner.Controls.Add(bAdmin);

            chips.Dock = DockStyle.Top;
            chips.Height = Dpi.S(74);
            chips.Padding = new Padding(Dpi.S(18), Dpi.S(8), Dpi.S(18), Dpi.S(4));
            chips.WrapContents = false;
            overall = new OverallChip();
            overall.Margin = new Padding(0, 0, Dpi.S(10), Dpi.S(4));
            overall.Cursor = Cursors.Hand;
            overall.Click += Safe.Wrap(delegate { SetChip(null); });
            themed.Add(overall);
            chips.Controls.Add(overall);
            Tip(overall, "How far the deployment has come, counting the items TrackVice has seen. Click to show everything.");
            cItems = Chip("Items", 0, delegate { SetChip(null); });
            cActive = Chip("In progress", 0, delegate { SetChip("active"); });
            cWaiting = Chip("Waiting", 0, delegate { SetChip("waiting"); });
            cFailed = Chip("Failed", 2, delegate { SetChip("failed"); });
            cFindings = Chip("Findings", 1, delegate { tabs.Selected = TabFindings; });
            Tip(cActive, "Downloading, installing or detecting now");
            Tip(cWaiting, "Known, but not started yet");
            Tip(cFailed, "Failed items");
            Tip(cFindings, "Everything TrackVice found: failures, retries, restarts, time limits, and notes");

            rail.Dock = DockStyle.Top;
            rail.PhaseClicked += delegate (Phase p) { Safe.Run(delegate { tabs.Selected = TabProgress; rail.Selected = p.Key; list.SelectPhase(p.Key); list.Focus(); }); };
            themed.Add(rail);

            tabs.Dock = DockStyle.Top;
            tabs.AccessibleName = "Views";
            tabs.SetTabs("Progress", "Timeline", "Gantt", "Findings", "Session");
            themed.Add(tabs);

            content.Dock = DockStyle.Fill;
            content.Padding = new Padding(Dpi.S(16), Dpi.S(10), Dpi.S(16), Dpi.S(8));

            statusBar.Dock = DockStyle.Bottom;
            statusBar.Height = Dpi.S(30);
            statusBar.Padding = new Padding(Dpi.S(18), 0, Dpi.S(18), 0);
            statusLeft.Dock = DockStyle.Fill;
            statusLeft.Font = Fonts.Small;
            statusLeft.TextAlign = ContentAlignment.MiddleLeft;
            statusLeft.AutoEllipsis = true;
            statusRight.Dock = DockStyle.Right;
            themed.Add(statusRight);
            statusBar.Controls.Add(statusLeft);
            statusBar.Controls.Add(statusRight);
            BuildStatusBar();
        }

        void BuildViews()
        {
            // Progress
            Panel bar = FilterBar();
            FlowLayoutPanel fl = (FlowLayoutPanel)bar.Controls[0];
            search.Font = Fonts.Ui;
            searchTimer.Interval = 200;
            searchTimer.Tick += Safe.Wrap(delegate { searchTimer.Stop(); ApplyFilter(); });
            search.TextChanged += delegate { searchTimer.Stop(); searchTimer.Start(); };
            tlSearchTimer.Interval = 200;
            tlSearchTimer.Tick += Safe.Wrap(delegate { tlSearchTimer.Stop(); BindTimeline(true); });
            SearchField searchField = new SearchField(search);
            searchField.Width = Dpi.S(344);
            searchField.Placeholder = "Search items, IDs and command lines";
            searchField.Margin = new Padding(0, Dpi.S(2), Dpi.S(8), 0);
            themed.Add(searchField);
            fl.Controls.Add(searchField);
            bClearFilters = Small("Clear filters", delegate { search.Text = ""; SetChip(null); });
            fl.Controls.Add(bClearFilters);
            bExpandAll = Small("Expand all", delegate { list.ExpandAll(); });
            bCollapseAll = Small("Collapse all", delegate { list.CollapseAll(); });
            bExpandAll.Margin = new Padding(Dpi.S(12), Dpi.S(2), 0, 0);
            bCollapseAll.Margin = new Padding(Dpi.S(4), Dpi.S(2), 0, 0);
            fl.Controls.Add(bExpandAll);
            fl.Controls.Add(bCollapseAll);
            rowSize = new Segmented("Comfortable", "Compact");
            rowSize.Height = Dpi.S(28);
            rowSize.Margin = new Padding(Dpi.S(12), Dpi.S(1), 0, 0);
            rowSize.AccessibleName = "Row size";
            Tip(rowSize, "Row size");
            WatchPrefs wp = WatchPrefs.Current;
            list.Compact = wp != null && wp.Compact;
            rowSize.Selected = list.Compact ? 1 : 0;
            rowSize.Changed += delegate
            {
                list.Compact = rowSize.Selected == 1;
                if (WatchPrefs.Current != null) WatchPrefs.Current.Compact = list.Compact;
            };
            themed.Add(rowSize);
            fl.Controls.Add(rowSize);
            list.FoldsChanged += delegate { if (WatchPrefs.Current != null && foldsFor != null) WatchPrefs.Current.SetFolds(foldsFor, list.Chosen); };
            // The skipped steps of a task sequence: the same choice as in the new layout.
            if (start.ShowSkipped && start.Shot != null && wp != null) wp.ShowSkipped = true;
            list.ShowSkipped = wp != null && wp.ShowSkipped;
            list.SkippedToggled += delegate
            {
                Safe.Run(delegate
                {
                    list.ShowSkipped = !list.ShowSkipped;
                    if (WatchPrefs.Current != null) WatchPrefs.Current.ShowSkipped = list.ShowSkipped;
                    list.Rebuild();
                });
            };
            list.SelectionChanged += Safe.Wrap(delegate { ShowSelection(true); });
            list.SpinTick += delegate { rail.Tick(list.Spin); };
            list.MenuExtras = delegate (ContextMenuStrip m, Item it)
            {
                Menus.Add(m, "Open in LogVice", delegate { OpenItemLog(it); }).Enabled = it.LogFile != null;
                Menus.Add(m, "Show on the timeline", delegate { thisItemOnly = true; bThisItem.Checked = true; tabs.Selected = TabTimeline; BindTimeline(true); });
                AddDownloadItem(m, it);
            };
            themed.Add(list);
            Panel detailHost = new Panel();
            detailHost.Dock = DockStyle.Fill;
            Panel foot = new Panel();
            foot.Dock = DockStyle.Bottom;
            foot.Height = Dpi.S(52);
            foot.Padding = new Padding(Dpi.S(12), Dpi.S(10), Dpi.S(12), Dpi.S(10));
            foot.Tag = "card-foot";
            bItemLog.Dock = DockStyle.Right;
            bItemLog.Click += Safe.Wrap(delegate { OpenItemLog(list.SelectedItem); });
            bItemCopy.Dock = DockStyle.Left;
            bItemCopy.Click += Safe.Wrap(delegate { Menus.Copy(LaunchGuard.Hide(itemDetail.Text.Trim())); });
            Tip(bItemLog, "Open the newest log this item has a line in (Ctrl+L)");
            themed.Add(bItemLog);
            themed.Add(bItemCopy);
            foot.Controls.Add(bItemLog);
            foot.Controls.Add(bItemCopy);
            AddReportLinks(foot);
            BuildDetailFoot(foot);
            itemDetail.Dock = DockStyle.Fill;
            AttachItemView(detailHost);
            detailHost.Controls.Add(foot);
            plain.Add(foot);
            views[TabProgress] = Split(list, detailHost, bar);

            // Timeline
            Panel tbar = FilterBar();
            FlowLayoutPanel tfl = (FlowLayoutPanel)tbar.Controls[0];
            tlSearch.Width = Dpi.S(320);
            tlSearch.BorderStyle = BorderStyle.FixedSingle;
            tlSearch.Font = Fonts.Ui;
            tlSearch.Margin = new Padding(0, Dpi.S(6), Dpi.S(10), 0);
            Cue(tlSearch, "Search events");
            tlSearch.TextChanged += delegate { tlSearchTimer.Stop(); tlSearchTimer.Start(); };
            tfl.Controls.Add(tlSearch);
            bProblems.Compact = true;
            bProblems.AutoWidth();
            bProblems.Margin = new Padding(0, Dpi.S(2), Dpi.S(4), 0);
            bProblems.Click += Safe.Wrap(delegate { problemsOnly = !problemsOnly; bProblems.Checked = problemsOnly; BindTimeline(true); });
            bThisItem.Compact = true;
            bThisItem.AutoWidth();
            bThisItem.Margin = new Padding(0, Dpi.S(2), 0, 0);
            bThisItem.Click += Safe.Wrap(delegate { thisItemOnly = !thisItemOnly; bThisItem.Checked = thisItemOnly; BindTimeline(true); });
            themed.Add(bProblems);
            themed.Add(bThisItem);
            tfl.Controls.Add(bProblems);
            tfl.Controls.Add(bThisItem);
            timeline.Col("Time", 92, delegate (TEvent e) { return Txt.LocalTime(e.TimeUtc); }).Mono = true;
            timeline.Grid.Columns[0].DefaultCellStyle.Font = Fonts.Mono;
            timeline.Col("Source", 120, delegate (TEvent e) { return e.Source; });
            timeline.Col("Item", 220, delegate (TEvent e) { Item i = engine == null ? null : engine.S.Find(e.ItemKey); return i != null ? i.DisplayName : ""; }).Fill = true;
            timeline.Col("State", 104, delegate (TEvent e) { return e.StateName != null ? States.Label(e.State) : ""; });
            timeline.Col("Event", 420, delegate (TEvent e) { return e.Text; }).Fill = true;
            timeline.ForeColor = delegate (TEvent e) { return e.Severity >= 2 ? theme.ErrFg : e.Severity == 1 ? theme.WarnFg : Color.Empty; };
            timeline.SelectionChanged += delegate { ShowEvent(timeline.Current); };
            // In a narrow window the text of the event is what counts: the source and the state give it their room.
            timeline.Grid.SizeChanged += delegate { Safe.Run(delegate { FitTimeline(); }); };
            timeline.EmptyText = "No events match.";
            SecondaryViews.AttachTimeline(timeline, delegate { return theme; });
            timeline.MenuExtras = delegate (ContextMenuStrip m, TEvent e)
            {
                if (e.Evidence != null && e.Evidence.Text != null) Menus.Add(m, "Copy the raw line", delegate { Menus.Copy(LaunchGuard.Hide(e.Evidence.Text)); });
                if (e.Evidence != null && e.Evidence.IsLogFile) Menus.Add(m, "Open " + Txt.FileName(e.Evidence.Path) + " in LogVice", delegate { OpenEvidence(e.Evidence); });
                Item it = engine.S.Find(e.ItemKey);
                if (it != null) Menus.Add(m, "Go to " + Txt.Short(it.DisplayName, 40), delegate { GoTo(it.Key); });
            };
            themed.Add(timeline);
            views[TabTimeline] = Split(timeline.Grid, eventDetail, tbar);

            // Gantt
            gantt.ItemClicked += delegate (Item it) { Safe.Run(delegate { GoTo(it.Key); }); };
            themed.Add(gantt);
            views[TabGantt] = gantt;

            // Findings
            findings.Col("Severity", 80, delegate (Finding f) { return f.SeverityName; });
            findings.Col("Finding", 380, delegate (Finding f) { return f.Title; }).Fill = true;
            findings.Col("Kind", 150, delegate (Finding f) { return f.Kind; });
            findings.Col("Time", 92, delegate (Finding f) { return Txt.LocalTime(f.TimeUtc); });
            findings.ForeColor = delegate (Finding f) { return f.Severity >= 2 ? theme.ErrFg : f.Severity == 1 ? theme.WarnFg : Color.Empty; };
            SecondaryViews.AttachFindings(findings, delegate { return theme; });
            findings.SelectionChanged += delegate { ShowFinding(findings.Current); };
            findings.EmptyText = "Nothing needs attention right now.";
            findings.KeyOf = KeptRow.FindingKey;
            findings.MenuExtras = delegate (ContextMenuStrip m, Finding f)
            {
                if (f.ItemKey != null) Menus.Add(m, "Go to the item", delegate { GoTo(f.ItemKey); });
                if (f.Evidence != null && f.Evidence.IsLogFile) Menus.Add(m, "Open " + Txt.FileName(f.Evidence.Path) + " in LogVice", delegate { OpenEvidence(f.Evidence); });
            };
            findings.Grid.CellDoubleClick += delegate { Safe.Run(delegate { Finding f = findings.Current; if (f != null && f.ItemKey != null) GoTo(f.ItemKey); }); };
            themed.Add(findings);
            Panel findingHost = new Panel();
            findingHost.Dock = DockStyle.Fill;
            findingFoot.Dock = DockStyle.Bottom;
            findingFoot.Height = Dpi.S(52);
            findingFoot.Padding = new Padding(Dpi.S(12), Dpi.S(10), Dpi.S(12), Dpi.S(10));
            findingFoot.Tag = "card-foot";
            findingFoot.Visible = false;
            bFindLog.Primary = true;
            bFindLog.Dock = DockStyle.Right;
            bFindPolicy.Dock = DockStyle.Right;
            bFindLog.Click += Safe.Wrap(delegate { OpenFindingLog(shownFinding); });
            bFindPolicy.Click += Safe.Wrap(delegate { OpenFindingPolicy(shownFinding); });
            Tip(bFindLog, "Open what this finding is about in LogVice. Not on this PC yet: TrackVice asks, then downloads it.");
            Tip(bFindPolicy, "PolicyVice shows every MDM and Group Policy setting on the PC it runs on, and the ones in conflict or with an error. Not on this PC yet: TrackVice asks, then downloads it.");
            themed.Add(bFindLog);
            themed.Add(bFindPolicy);
            Panel findGap = new Panel();
            findGap.Width = Dpi.S(8);
            findGap.Dock = DockStyle.Right;
            findGap.Tag = "card-foot";
            bFindPolicy.Outline = true;
            findingFoot.Controls.Add(bFindPolicy);
            findingFoot.Controls.Add(findGap);
            findingFoot.Controls.Add(bFindLog);
            // Padded as the other details are: the card pads only a text box it holds itself.
            findingHost.Controls.Add(Padded(findingDetail));
            findingHost.Controls.Add(findingFoot);
            views[TabFindings] = Split(findings.Grid, findingHost, null);

            // Session
            Panel host = new Panel();
            host.Dock = DockStyle.Fill;
            host.Controls.Add(Card(sessionView));
            views[TabSession] = host;

            foreach (Control v in views)
            {
                v.Visible = false;
                content.Controls.Add(v);
            }
        }

        Panel FilterBar()
        {
            Panel p = new Panel();
            p.Dock = DockStyle.Top;
            p.Height = Dpi.S(42);
            p.Padding = new Padding(0, 0, 0, Dpi.S(8));
            FlowLayoutPanel fl = new FlowLayoutPanel();
            fl.Dock = DockStyle.Fill;
            fl.WrapContents = false;
            p.Controls.Add(fl);
            plain.Add(p);
            plain.Add(fl);
            return p;
        }

        FlatButton Small(string text, EventHandler click)
        {
            FlatButton b = new FlatButton(text, null);
            b.Compact = true;
            b.AutoWidth();
            b.Margin = new Padding(0, Dpi.S(2), 0, 0);
            b.Click += Safe.Wrap(click);
            themed.Add(b);
            return b;
        }

        Control Split(Control left, Control right, Control top)
        {
            Panel host = new Panel();
            host.Dock = DockStyle.Fill;
            SplitContainer sp = new SplitContainer();
            sp.Dock = DockStyle.Fill;
            sp.Orientation = Orientation.Vertical;
            sp.SplitterWidth = Dpi.S(10);
            sp.FixedPanel = FixedPanel.Panel2;
            sp.Panel1.Controls.Add(Card(left));
            sp.Panel2.Controls.Add(Card(right));
            host.Controls.Add(sp);
            if (top != null) host.Controls.Add(top);
            sp.Tag = false;
            host.Resize += delegate
            {
                try
                {
                    // In a narrow window the detail goes under the list instead of beside it.
                    bool narrow = host.Width < Dpi.S(720);
                    if (narrow != (sp.Orientation == Orientation.Horizontal))
                    {
                        sp.Orientation = narrow ? Orientation.Horizontal : Orientation.Vertical;
                        sp.Tag = false;
                    }
                    if (narrow)
                    {
                        int under = Math.Min(Dpi.S(260), Math.Max(Dpi.S(150), sp.Height * 45 / 100));
                        int dist = Math.Max(Dpi.S(70), sp.Height - under - sp.SplitterWidth);
                        if (dist < sp.Height - sp.SplitterWidth) sp.SplitterDistance = dist;
                        return;
                    }
                    int want = Math.Min(Dpi.S(470), Math.Max(Dpi.S(300), host.Width * 36 / 100));
                    if (sp.Width > want + Dpi.S(240) && Math.Abs(sp.Width - sp.SplitterDistance - sp.SplitterWidth - want) > Dpi.S(4) && !sp.Tag.Equals(true))
                        sp.SplitterDistance = sp.Width - want - sp.SplitterWidth;
                }
                catch (Exception) { }
            };
            sp.SplitterMoved += delegate { if (sp.Focused) sp.Tag = true; };
            return host;
        }

        // The text of a detail panel keeps a margin from the border of the card.
        static Control Padded(Control box)
        {
            Panel pad = new Panel();
            pad.Dock = DockStyle.Fill;
            pad.Padding = new Padding(Dpi.S(14), Dpi.S(10), Dpi.S(4), Dpi.S(6));
            pad.Tag = "card-foot";
            box.Dock = DockStyle.Fill;
            pad.Controls.Add(box);
            return pad;
        }

        Panel Card(Control inner)
        {
            Panel p = new Panel();
            p.Dock = DockStyle.Fill;
            p.Padding = new Padding(1);
            p.Tag = "card";
            inner.Dock = DockStyle.Fill;
            if (inner is RichTextBox) inner = Padded(inner);
            p.Controls.Add(inner);
            return p;
        }

        static RichTextBox Detail()
        {
            RichTextBox r = new RichTextBox();
            r.ReadOnly = true;
            r.BorderStyle = BorderStyle.None;
            r.DetectUrls = false;
            r.WordWrap = true;
            r.ScrollBars = RichTextBoxScrollBars.Vertical;
            return r;
        }

        FlatButton Button(string text, string glyph, EventHandler click)
        {
            FlatButton b = new FlatButton(text, glyph);
            b.Click += Safe.Wrap(click);
            themed.Add(b);
            return b;
        }

        StatChip Chip(string label, int tone, EventHandler click)
        {
            StatChip c = new StatChip(label, tone);
            c.Margin = new Padding(0, 0, Dpi.S(10), Dpi.S(4));
            c.Click += Safe.Wrap(click);
            themed.Add(c);
            chips.Controls.Add(c);
            return c;
        }

        readonly ToolTip tips = new ToolTip();

        void Tip(Control c, string text)
        {
            tips.SetToolTip(c, text);
            // A button with only an icon is named by its tooltip, for a screen reader.
            if (string.IsNullOrEmpty(c.Text) && string.IsNullOrEmpty(c.AccessibleName)) c.AccessibleName = AccessText.FromTip(text);
            if (string.IsNullOrEmpty(c.AccessibleDescription)) c.AccessibleDescription = text;
        }

        static void Cue(TextBox box, string text)
        {
            try { Draw.Cue(box, text); } catch (Exception) { }
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, string lParam);

        // ---------- theme ----------

        void CycleTheme()
        {
            string[] order = Palettes.Choices;
            string cur = Theme.SavedName();
            int i = Array.IndexOf(order, cur);
            string next = order[(i + 1) % order.Length];
            Prefs.Set("Theme", next);
            theme = Theme.Named(next);
            ApplyTheme();
            Status("Theme: " + (next == "System" ? "follow Windows (" + theme.Name + ")" : next));
        }

        void ApplyTheme()
        {
            Theme t = theme;
            BackColor = t.Bg;
            ForeColor = t.Text;
            foreach (Control c in new Control[] { header, toolbar, chips, content, statusBar })
            {
                c.BackColor = t.Bg;
                c.ForeColor = t.Text;
            }
            title.ForeColor = t.Text;
            subtitle.ForeColor = t.Text3;
            banner.BackColor = t.WarnBg;
            bannerText.ForeColor = t.Text;
            statusLeft.ForeColor = t.Text3;
            statusRight.ForeColor = t.Text3;
            foreach (Control v in views) Recolor(v, t);
            foreach (Control c in plain) c.BackColor = "card-foot".Equals(c.Tag) ? t.Card : t.Bg;
            foreach (TextBox b in new TextBox[] { search, tlSearch })
            {
                b.BackColor = t.Field;
                b.ForeColor = t.Text;
            }
            foreach (RichTextBox r in new RichTextBox[] { itemDetail, eventDetail, findingDetail, sessionView })
            {
                r.BackColor = t.Card;
                r.ForeColor = t.Text;
            }
            foreach (IThemed x in themed) x.ApplyTheme(t);
            Draw.Restyle(this, t);
            if (compact != null) compact.Retheme(t);
            shownSig = null;
            ShowSelection(false);
            ShowEvent(timeline.Current);
            ShowFinding(findings.Current);
            ShowSession();
            Invalidate(true);
        }

        void Recolor(Control c, Theme t)
        {
            if (c is SplitContainer)
            {
                c.BackColor = t.Bg;
                ((SplitContainer)c).Panel1.BackColor = t.Bg;
                ((SplitContainer)c).Panel2.BackColor = t.Bg;
            }
            else if (c is Panel && "card".Equals(c.Tag)) c.BackColor = t.Divider;
            else if (c is Panel && "card-foot".Equals(c.Tag)) c.BackColor = t.Card;
            else if (c is Panel || c is FlowLayoutPanel) c.BackColor = t.Bg;
            foreach (Control k in c.Controls) Recolor(k, t);
        }

        // ---------- engine ----------

        void Begin(Engine e, bool watch)
        {
            fileTicket++;
            HideWelcome();
            NoteOpened(e);
            pollTimer.Stop();
            if (engine != null) engine.Dispose();
            engine = e;
            NewWatchCadence(e);
            loadedOnce = false;
            watching = false;
            timelineCount = -1;
            shownSig = null;
            chipFilter = null;
            rail.Selected = null;
            banner.Visible = e.Mode == Modes.Live && !Program.IsAdmin && !WatchPageShown;
            list.EmptyText = e.Mode == Modes.Live
                ? "TrackVice found no deployment on this device in " + Settings.HoursText(Hours) + ".\n\nIt reads smsts.log, the ConfigMgr client logs, the Intune Management Extension logs, the ESP tracking keys and ConfigMgr client WMI. Start a deployment and it shows up here, or change History to read in Settings to look further back."
                : e.IsRemote ? "Reading this deployment\u2026" : "Nothing found.";
            rail.EmptyText = e.Mode == Modes.Live ? "Phases show up here as soon as a deployment starts." : "No phases.";
            StartTrace.Mark("begin: before bind");
            Bind();
            StartTrace.Mark("begin: bound");
            busyBar.Running = true;
            Telemetry.Count(UsageNames.ModeCounter(e.Mode));
            Status(e.Mode == Modes.Live ? "Reading this device…" : e.Mode == Modes.Demo ? "Starting the demo…" : "Reading…");
            if (start.At >= 0 && e.Mode == Modes.Demo)
            {
                e.Apply(e.DemoTo(start.At * 60));
                Loaded(e, null, true);
                return;
            }
            RunPoll(e, watch);
        }

        void RunPoll(Engine e, bool thenWatch)
        {
            busy = true;
            ThreadPool.QueueUserWorkItem(delegate
            {
                Batch b = null;
                Exception err = null;
                try { b = e.Poll(); }
                catch (Exception ex) { err = ex; }
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        Safe.Run(delegate
                        {
                            busy = false;
                            if (e != engine) return;
                            if (err == null) e.Apply(b);
                            AfterWatchRead(e, b, err);
                            Loaded(e, err, thenWatch);
                        });
                    });
                }
                catch (Exception) { }
            });
        }

        void Loaded(Engine e, Exception err, bool thenWatch)
        {
            busyBar.Running = false;
            if (intuneNames != null && err == null) e.AddNames(intuneNames);
            if (err == null) IntuneOnLoad(e);
            if (err == null) AgentNamesOnLoad(e);
            if (err == null && start.Shot == null) ReadExpectedFromIntune();
            // A lost connection to a remote device is said by the offline bar, not the status bar.
            bool lostRemote = err != null && e.IsRemote && ConnectionLoss.Is(err);
            if (err != null && !lostRemote) Status("Reading failed: " + LaunchGuard.Message(err));
            lastUpdate = DateTime.UtcNow;
            bool first = !loadedOnce;
            loadedOnce = true;
            if (first) StartTrace.Mark("read");
            Bind();
            if (first) StartTrace.Mark("bound");
            UpdateNewerRun(e);
            if (first)
            {
                bool auto = e.Mode != Modes.Live || Settings.WatchOnStart || (start.ResumeWatch && e.Mode == Modes.Live);
                if (thenWatch && auto && e.CanWatch && (start.Shot == null || (e.IsRemote && start.Pick != null)) && start.At < 0) SetWatching(true);
                else SetWatching(false);
                if (err != null && !lostRemote) Status("Reading failed: " + LaunchGuard.Message(err));
                else if (err == null) ShowSummary();
                if (err != null && e.IsRemote) list.EmptyText = "This deployment could not be read.\n\n" + LaunchGuard.Message(err);
                if (err != null) list.Rebuild();
                if (e.StartedBeforeHistory.HasValue)
                    Status("This deployment started " + Txt.Local(e.StartedBeforeHistory.Value) + ", before the history TrackVice reads, so older items show only their saved state. Settings > History to read > Since install reads everything.");
                SelectInteresting();
                WelcomeAfterLoad(e);
                OverviewAfterLoad(e);
                if (start.Shot != null) Shot();
                else if (start.Compact) ToggleCompact();
                if (StartTrace.On) Application.Idle += TraceIdle;
            }
        }

        // The first idle moment after the first reading: the window is usable.
        void TraceIdle(object sender, EventArgs e)
        {
            if (!StartTrace.Has("first paint")) return;
            Application.Idle -= TraceIdle;
            StartTrace.Mark("usable");
            StartTrace.Write();
        }

        // The summary in the status line follows the list while nothing else was said there since.
        string shownSummary;

        void ShowSummary()
        {
            if (!ShellStatusShown && engine == null) return;
            shownSummary = ShellStatusShown ? shellStatus : Summary();
            Status(shownSummary);
        }

        string Summary()
        {
            Session s = engine.S;
            if (s.Items.Count == 0) return engine.Mode == Modes.Live ? "No deployment activity found yet." : "Nothing found.";
            string text = WatchSummary.StatusCounts(s, engine.Now, engine.NewsStopped);
            if (engine.NewsStopped) text += " " + (engine.News.Newer != null ? OverviewModel.ReplacedText : IntuneNews.Since(engine.News.LastUtc, DateTime.UtcNow)) + ".";
            return text;
        }

        // On first load, select what most needs a look: a failure, else what is running.
        void SelectInteresting()
        {
            Session s = engine.S;
            if (start.Select != null && list.SelectByName(start.Select)) return;
            Item pick = null;
            foreach (Item i in s.Items) if (i.State == State.Failed) { pick = i; break; }
            if (pick == null) foreach (Item i in s.Items) if (States.IsActive(i.State)) { pick = i; break; }
            if (pick != null) list.SelectKey(pick.Key, true);
        }

        void Poll()
        {
            if (busy || !watching || engine == null || WatchPaused) return;
            if (!engine.CanWatch)
            {
                SetWatching(false);
                if (engine.Mode == Modes.Demo) Status("The demo has finished. Play it again from the Open menu.");
                return;
            }
            RunPoll(engine, false);
        }

        void SetWatching(bool on)
        {
            watching = on && engine != null && engine.CanWatch;
            bWatch.Checked = watching;
            bWatch.Text = watching ? "Watching" : "Watch";
            bWatch.Enabled = engine != null && (engine.CanWatch || watching);
            pollTimer.Interval = WatchIntervalMs;
            if (watching) pollTimer.Start(); else pollTimer.Stop();
            UpdateStatusRight();
        }

        void ToggleWatch()
        {
            if (engine == null) return;
            if (!engine.CanWatch)
            {
                Status(engine.Mode == Modes.File ? "A saved session does not change. Open > Watch this device to follow it live." : engine.Mode == Modes.Folder ? "A folder of logs is read once. Open > Watch this device to follow it live." : "The demo has finished.");
                return;
            }
            SetWatching(!watching);
            Status(!watching ? "Paused." : WatchEvery != null ? "Watching: TrackVice reads the device " + WatchEvery + "." : "Watching: TrackVice reads the device every " + (engine.PollIntervalMs / 1000.0).ToString("0.#", Inv) + " second" + (engine.PollIntervalMs == 1000 ? "" : "s") + ".");
        }

        void Tick()
        {
            if (engine == null) return;
            UpdateStatusRight();
            // Time passes for the expected apps too: a deployment that went quiet is done and gives up what never came.
            if (watching && start.Shot == null)
            {
                if (RefreshExpectedApps()) Bind();
                ReadExpectedFromIntune();
            }
            // Running items get their durations moved on even when nothing new arrived; not while the window is minimised.
            if (UiIdle.DrawClocks(watching, engine.S.CountActive, Visible, WindowState == FormWindowState.Minimized))
            {
                overall.Elapsed = Elapsed();
                RefreshEstimate();
                overall.Invalidate();
                rail.Invalidate();
                list.Invalidate();
                ShowSelection(false);
            }
            if (compact != null && !compact.IsDisposed) { compact.Expected = expected; compact.UpdateFrom(engine, watching); }
        }

        void UpdateStatusRight()
        {
            statusRight.Clear();
            if (engine == null) { statusRight.Add("TrackVice " + Program.Version, 100, false); FitStatus(); return; }
            if (engine.IsRemote && watchedCustomer != null) statusRight.Add("Customer: " + watchedCustomer, 20, false);
            if (engine.Mode == Modes.Demo) statusRight.Add("Demo data, " + engine.DemoSpeed.ToString("0", Inv) + "× speed", 30, false);
            else if (engine.Mode == Modes.Intune) statusRight.Add("Intune, read " + (WatchEvery ?? "every " + (engine.PollIntervalMs / 1000) + " s"), 30, false);
            else if (engine.Mode == Modes.Sccm) statusRight.Add("SCCM status messages, read " + (WatchEvery ?? "every " + (engine.PollIntervalMs / 1000) + " s"), 30, false);
            else if (engine.Mode == Modes.Agent && engine.Silent.HasValue) statusRight.Add("Agent, NO UPLOAD for " + Txt.DurationShort(engine.Silent.Value), 85, false);
            else if (engine.Mode == Modes.Agent) statusRight.Add((engine.LastUploadUtc.Year > 2000 ? "Agent, uploaded " + Txt.LocalTime(engine.LastUploadUtc) : "Agent") + (watching && WatchEvery != null ? ", read " + WatchEvery : ""), 30, false);
            else if (engine.Mode == Modes.File) statusRight.Add("Saved session", 30, false);
            else if (engine.Mode == Modes.Folder) statusRight.Add("Log folder", 30, false);
            if (engine.SourceCount > 0) statusRight.Add(engine.SourceCount + " source" + (engine.SourceCount == 1 ? "" : "s"), 40, false);
            if (watching) statusRight.Add("Watching · updated " + Txt.Ago(lastUpdate, DateTime.UtcNow), 80, true);
            else if (engine.Mode == Modes.Live || engine.IsRemote) statusRight.Add("Paused", 80, false);
            statusRight.Add("TrackVice " + Program.Version, 95, false);
            FitStatus();
        }

        string Elapsed()
        {
            DateTime? f = engine.S.FirstUtc;
            return f.HasValue ? OffTime.Elapsed(engine.S, engine.Now) : "";
        }

        // ---------- binding ----------

        void Bind()
        {
            if (start.Shot == null) FetchUnknownNames();
            if (start.Shot == null) ReadAgentNames(engine);
            RefreshExpectedApps();
            Session s = engine.S;
            BindReference();
            List<string> sub = new List<string>();
            if (engine.Mode == Modes.Demo) sub.Add("Demo data");
            else if (engine.Mode == Modes.Intune) sub.Add("Intune");
            else if (engine.Mode == Modes.Sccm) sub.Add("SCCM");
            else if (engine.Mode == Modes.Agent) sub.Add(AgentVersions.Header(s.AppVersion));
            sub.Add(s.Computer);
            if (s.Items.Count > 0) sub.Add(s.Kind);
            string profile = s.GetInfo("Task sequence") ?? s.GetInfo("Autopilot profile");
            if (profile != null) sub.Add(profile);
            if (HeaderUser(s) != null) sub.Add(HeaderUser(s));
            if (!string.IsNullOrEmpty(s.OsVersion)) sub.Add(s.OsVersion);
            DateTime? f = s.FirstUtc;
            if (f.HasValue) sub.Add("started " + Txt.Local(f.Value));
            subtitle.Text = string.Join(" · ", sub.ToArray());
            ShowHeaderDevice(s);

            // The apps by target: head, rail and list all read the same layout.
            AppLayout layout = AppPlace.Of(s, engine.Now);
            List<Phase> phases = new List<Phase>(layout.Phases);
            list.AppsLayout = layout;
            TsView tsNow = TsWatch.Of(s, engine.Now);
            list.Ts = tsNow.Is ? tsNow : null;
            if (WatchPrefs.Current != null) list.ShowSkipped = WatchPrefs.Current.ShowSkipped;
            // BindSupport sets the progress, from the expected times it makes again first.
            // The same rule as the new layout: an expected app that has not shown does not hold the deployment open.
            State os = WatchHead.Overall(s, engine.NewsStopped);
            overall.State = os;
            overall.StepsPassed = os == State.Succeeded ? TsOutcome.Passed(s) : 0;
            overall.Elapsed = Elapsed();
            overall.Invalidate();
            BindSupport();
            // A session that is only a task sequence counts its steps as the status bar does; the step that probably runs
            // is in progress, not waiting.
            cItems.Label = TsClassic.TileLabel(s, tsNow, layout);
            cItems.Count = TsClassic.TileCount(s, tsNow, layout);
            int unseen = TsClassic.RunsUnseen(tsNow);
            cActive.Count = AppPlace.VisibleActive(s) + unseen;
            // An app the device never showed after the deployment finished is not "waiting": it has its own group.
            int quiet = 0;
            foreach (Item ni in layout.NotSeen) if (ni.State == State.Pending || ni.State == State.Unknown) quiet++;
            // Nor is an app only offered in Company Portal, or a hidden registry duplicate.
            foreach (Item ni in layout.Available) if (ni.State == State.Pending || ni.State == State.Unknown) quiet++;
            foreach (Item ni in layout.Duplicates.Keys) if (ni.State == State.Pending || ni.State == State.Unknown) quiet++;
            cWaiting.Count = Math.Max(0, s.Count(State.Pending) + s.Count(State.Unknown) - quiet - unseen);
            cFailed.Count = TsClassic.FailedCount(s);
            int warn = 0;
            foreach (Finding x in s.Findings) if (x.Severity >= 1) warn++;
            // The number of the tab beside it; amber only when one of them is more than a note.
            cFindings.Count = s.Findings.Count;
            cFindings.Tone = warn > 0 ? 1 : 0;
            cItems.Selected = chipFilter == null && search.Text.Length == 0 && s.Items.Count > 0;
            bClearFilters.Enabled = chipFilter != null || search.Text.Length > 0;
            cActive.Selected = chipFilter == "active";
            cWaiting.Selected = chipFilter == "waiting";
            cFailed.Selected = chipFilter == "failed";
            foreach (StatChip c in new StatChip[] { cItems, cActive, cWaiting, cFailed, cFindings }) c.Invalidate();

            rail.AppsLayout = layout;
            rail.Ts = list.Ts;
            rail.SetData(phases, delegate { return engine.Now; });
            if (!string.IsNullOrEmpty(s.Computer) && !string.Equals(s.Computer, foldsFor, StringComparison.OrdinalIgnoreCase))
            {
                // Another device: its own folds (all open when it has none).
                foldsFor = s.Computer;
                if (!ignoreFolds) list.SetChosen(WatchPrefs.Current != null ? WatchPrefs.Current.Folds(s.Computer) : null);
            }
            list.SetData(phases, delegate { return engine.Now; });
            tabs.SetText(TabProgress, "Progress (" + TsClassic.TileCount(s, tsNow, layout) + ")");
            tabs.SetText(TabTimeline, "Timeline (" + s.Events.Count + ")");
            tabs.SetText(TabFindings, "Findings (" + s.Findings.Count + ")");
            findings.SetRows(new List<Finding>(s.Findings));
            if (findingsOf != engine)
            {
                // Another device: its first finding, not one that is gone from the device before.
                findingsOf = engine;
                if (findings.SelectedIsGone)
                {
                    findings.ForgetSelected();
                    if (findings.Rows.Count > 0) findings.Select(findings.Rows[0]);
                }
            }
            if (tabs.Selected == TabTimeline || timelineCount < 0) BindTimeline(false);
            if (tabs.Selected == TabSession) ShowSession();
            if (tabs.Selected == TabGantt) BindGantt();
            ShowSelection(false);
            if (compact != null && !compact.IsDisposed) { compact.Expected = expected; compact.UpdateFrom(engine, watching); }
            UpdateStatusRight();
            if (shownSummary != null && statusLeft.Text == shownSummary) ShowSummary();
            Text = (s.Items.Count > 0 && !engine.NewsStopped && !overall.HeroWords.NoPercent ? DevicePercent.Whole(overall.Progress).ToString(Inv) + " % · " : "") + s.Computer + " - TrackVice";
            UpdateRecent();
        }

        void SetChip(string f)
        {
            chipFilter = f;
            tabs.Selected = TabProgress;
            ApplyFilter();
        }

        void ApplyFilter()
        {
            string q = search.Text.Trim();
            string chip = chipFilter;
            if (q.Length == 0 && chip == null) list.Filter = null;
            else list.Filter = delegate (Item i)
            {
                if (chip == "active" && !TsClassic.IsInProgress(list.Ts, i)) return false;
                if (chip == "failed" && i.State != State.Failed) return false;
                if (chip == "waiting" && !TsClassic.IsWaiting(list.Ts, i)) return false;
                if (q.Length == 0) return true;
                if (Has(i.DisplayName, q) || Has(i.Key, q) || Has(i.Kind, q)) return true;
                foreach (Pair p in i.Info) if (Has(p.Value, q)) return true;
                return false;
            };
            // Bind rebuilds the list with the filter. The timeline does not follow the item search, only the selected
            // item when it shows that item's events.
            if (engine == null) { list.Rebuild(); return; }
            Bind();
            if (thisItemOnly) BindTimeline(true);
        }

        static bool Has(string s, string q)
        {
            return TextFind.Has(s, q);
        }

        void FitTimeline()
        {
            bool wide = timeline.Grid.Width >= Dpi.S(900);
            foreach (DataGridViewColumn c in timeline.Grid.Columns)
                if ((c.HeaderText == "Source" || c.HeaderText == "State") && c.Visible != wide) c.Visible = wide;
        }

        void BindTimeline(bool force)
        {
            if (engine == null) return;
            Session s = engine.S;
            if (!force && s.Events.Count == timelineCount) return;
            timelineCount = s.Events.Count;
            string q = tlSearch.Text.Trim();
            Item only = thisItemOnly ? list.SelectedItem : null;
            List<TEvent> rows = new List<TEvent>();
            for (int k = s.Events.Count - 1; k >= 0; k--)
            {
                TEvent e = s.Events[k];
                if (problemsOnly && e.Severity < 1) continue;
                if (thisItemOnly && (only == null || e.ItemKey != only.Key)) continue;
                if (q.Length > 0 && !Has(e.Text, q) && !Has(e.Source, q))
                {
                    Item i = s.Find(e.ItemKey);
                    if (i == null || !Has(i.DisplayName, q)) continue;
                }
                rows.Add(e);
            }
            timeline.SetRows(rows);
            timeline.EmptyText = thisItemOnly && only == null ? "Select an item on the Progress tab first." : "No events match.";
        }

        void ShowView()
        {
            for (int i = 0; i < views.Length; i++) views[i].Visible = i == tabs.Selected;
            if (tabs.Selected == TabTimeline) BindTimeline(false);
            if (tabs.Selected == TabSession) ShowSession();
            if (tabs.Selected == TabGantt) BindGantt();
        }

        void BindGantt()
        {
            if (engine != null) gantt.Chart.SetData(engine.S, engine.Now, watching || engine.S.CountActive > 0);
        }

        void GoTo(string key)
        {
            tabs.Selected = TabProgress;
            if (!list.SelectKey(key))
            {
                search.Text = "";
                chipFilter = null;
                ApplyFilter();
                list.SelectKey(key);
            }
            list.Focus();
        }

        void Status(string text)
        {
            statusLeft.Text = ShownPath.InText(text);
        }

        // ---------- detail panes ----------

        void Heading(RichTextBox r, string text)
        {
            r.SelectionFont = Fonts.Title;
            r.SelectionColor = theme.Text;
            r.AppendText(text + "\n");
        }

        void Section(RichTextBox r, string text)
        {
            r.SelectionFont = Fonts.UiSemibold;
            r.SelectionColor = theme.Text;
            r.AppendText("\n" + text + "\n");
        }

        void Field(RichTextBox r, string label, string value, bool mono)
        {
            if (string.IsNullOrEmpty(value)) return;
            r.SelectionFont = Fonts.Small;
            r.SelectionColor = theme.Text3;
            r.AppendText(label + "\n");
            r.SelectionFont = mono ? Fonts.Mono : Fonts.Ui;
            r.SelectionColor = theme.Text;
            r.AppendText(value + "\n");
        }

        void Line(RichTextBox r, string tag, Color tagColor, string text, Color textColor)
        {
            r.SelectionFont = Fonts.UiSemibold;
            r.SelectionColor = tagColor;
            r.AppendText(tag + "  ");
            r.SelectionFont = Fonts.Ui;
            r.SelectionColor = textColor.IsEmpty ? theme.Text : textColor;
            r.AppendText(text + "\n");
        }

        void Plain(RichTextBox r, string text, Color c, Font f)
        {
            r.SelectionFont = f ?? Fonts.Ui;
            r.SelectionColor = c.IsEmpty ? theme.Text : c;
            r.AppendText(text + "\n");
        }

        void Begin(RichTextBox r)
        {
            r.SuspendLayout();
            r.Clear();
            r.SelectionIndent = Dpi.S(12);
            r.SelectionRightIndent = Dpi.S(8);
            r.AppendText("\n");
        }

        void End(RichTextBox r)
        {
            r.SelectionStart = 0;
            r.ScrollToCaret();
            r.ResumeLayout();
        }

        Color Sev(int s)
        {
            return s >= 2 ? theme.ErrFg : s == 1 ? theme.WarnFg : theme.Text3;
        }

        // Re-renders the detail only when the selection or what it shows changed, so reading is not disturbed while watching.
        void ShowSelection(bool force)
        {
            if (engine == null) return;
            Item i = list.SelectedItem;
            Phase p = i == null ? list.SelectedPhase : null;
            if (p != null) rail.Selected = p.Key;
            else if (i != null) rail.Selected = i.PhaseKey;
            rail.Invalidate();
            string sig = i != null ? "i|" + i.Key + "|" + i.StateName + "|" + i.Events.Count + "|" + i.Percent + "|" + i.Name + "|" + engine.S.Findings.Count + "|" + DetailClock.Stamp(i, engine.Now) + "|" + (engine.NewsStopped ? Txt.Ago(i.LastUtc, DateTime.UtcNow) : "")
                : p != null ? "p|" + p.Key + "|" + p.Items.Count + "|" + p.Done + "|" + p.State : "none|" + engine.S.Items.Count;
            if (!force && sig == shownSig) return;
            shownSig = sig;
            bItemLog.Enabled = i != null && i.LogFile != null;
            bItemCopy.Enabled = i != null || p != null;
            if (thisItemOnly) BindTimeline(true);
            if (i != null) ShowItem(i);
            else if (p != null) ShowPhase(p);
            else ShowOverview();
        }

        // A required app the finished deployment did not show: why that can be, in plain words.
        void NotSeenReasons(RichTextBox r, Item i)
        {
            Plain(r, WatchHead.NotSeenLead(engine.S, i) + " Likely reasons:", Color.Empty, null);
            foreach (string why in WatchHead.NotSeenReasons(engine.S, i)) Plain(r, why, theme.Text2, null);
        }

        void ShowItem(Item i)
        {
            RichTextBox r = itemDetail;
            DateTime now = engine.Now;
            Begin(r);
            Heading(r, i.DisplayName);
            Phase ph = engine.S.FindPhase(i.PhaseKey);
            List<string> where = new List<string>();
            if (!string.IsNullOrEmpty(i.Kind)) where.Add(i.Kind);
            if (!string.IsNullOrEmpty(i.Origin)) where.Add(i.Origin);
            if (ph != null) where.Add(ph.Name);
            string nowText = TsWatch.NowText(list.Ts, i);
            Line(r, nowText ?? StateLook.StateText(i), nowText != null ? StateLook.Color(State.Installing, theme) : StateLook.Color(i, theme), string.Join(" · ", where.ToArray()), theme.Text3);

            foreach (Finding f in engine.S.Findings)
            {
                if (f.ItemKey != i.Key) continue;
                Section(r, f.Title);
                Plain(r, f.Message, Color.Empty, null);
                if (!string.IsNullOrEmpty(f.Hint)) Plain(r, f.Hint, theme.Text3, null);
            }

            bool explained = false;
            foreach (Finding f in engine.S.Findings) if (f.ItemKey == i.Key && (f.Severity >= 2 || f.Kind == FindingKinds.WentOn)) explained = true;
            bool notSeen = ExpectedApps.NotSeen(i);
            Section(r, States.IsActive(i.State) ? "Now" : notSeen ? AppPlace.NotSeenName : i.Expected ? "Not on the device yet" : "Result");
            if (notSeen) NotSeenReasons(r, i);
            else if (AppGroups.IsApp(i) && !i.Expected)
            {
                string target = AppPlace.TargetOf(engine.S, i);
                if (target != null) Field(r, "Assigned to", target == AppGroups.User ? "User" : "Device", false);
            }
            if (!explained && i.ExitCode.HasValue && i.ExitCode.Value != 0) Field(r, i.State == State.Failed ? "Error" : "Exit code", Errors.Describe(i.ExitCode.Value), false);
            string noNet = NetworkOutages.NearItem(engine.S, i);
            if (noNet != null) Plain(r, noNet, theme.WarnFg, null);
            Field(r, "Installer exit code", i.Get("Installer exit code"), true);
            // The same times and percent as the lists: no 100 % for an item that is not done, no "0 s", and how long it waits.
            if (ItemClock.ShowPercent(i)) Field(r, "Progress", i.Percent.Value + " %", false);
            if (i.StartUtc.HasValue) Field(r, "Started", Txt.Local(i.StartUtc.Value), false);
            if (i.EndUtc.HasValue) Field(r, "Ended", Txt.Local(i.EndUtc.Value), false);
            string took = ItemClock.ListTime(i, now);
            if (took.Length > 0) Field(r, States.IsActive(i.State) ? "Running for" : i.State == State.Pending || i.State == State.Unknown ? "Waiting for" : "Took", took, false);
            if (engine.NewsStopped && i.Origin == Origins.Intune && !States.IsFinal(i.State)) Plain(r, NewsLine(), theme.Text2, null);
            string unheard = TsWatch.IsTsItem(i) ? TsWatch.Unheard(TsWatch.Of(engine.S, now), i, now) : null;
            if (unheard != null) Plain(r, unheard, theme.Text2, null);
            else Field(r, DetailClock.LastLabel(engine.Mode), !i.Expected && i.LastUtc > DateTime.MinValue ? Txt.Local(i.LastUtc) + " (" + Txt.Ago(i.LastUtc, engine.NewsStopped ? DateTime.UtcNow : now) + ")" : null, false);

            if (i.Attempts.Count > 0)
            {
                Section(r, i.Attempts.Count == 1 ? "Attempt" : i.Attempts.Count + " attempts");
                foreach (Attempt a in i.Attempts)
                {
                    StringBuilder b = new StringBuilder();
                    b.Append(Txt.LocalTime(a.StartUtc));
                    if (a.EndUtc.HasValue) b.Append(" → ").Append(Txt.LocalTime(a.EndUtc.Value)).Append("  (").Append(Txt.Duration(a.EndUtc.Value - a.StartUtc)).Append(")");
                    b.Append("  ").Append(WatchHead.AttemptState(i, a));
                    if (a.ExitCode.HasValue) b.Append(", ").Append(Errors.Short(a.ExitCode));
                    if (a.Reboot) b.Append(", restart needed");
                    Verdict v = WatchHead.VerdictOf(i);
                    // A run the reconciler read as harmless is not drawn as a failure.
                    State shown = v != null && a == i.Current && v.State == State.Succeeded && a.State == State.Failed ? State.Unknown : a.State;
                    Line(r, "#" + a.Index, StateLook.Color(shown, theme), b.ToString(), Color.Empty);
                }
            }

            if (i.Info.Count > 0)
            {
                Section(r, "Details");
                foreach (Pair p in i.Info)
                {
                    if (p.Key == "Installer exit code") continue;
                    bool mono = p.Key == "Command line" || p.Key.EndsWith("ID") || p.Key == "Content path" || p.Key == "Cache folder";
                    Field(r, p.Key, p.Value, mono);
                }
            }

            Section(r, "Events" + (i.Events.Count > 40 ? " (newest 40 of " + i.Events.Count + ")" : ""));
            int from = Math.Max(0, i.Events.Count - 40);
            for (int k = i.Events.Count - 1; k >= from; k--)
            {
                TEvent e = i.Events[k];
                r.SelectionFont = Fonts.MonoSmall;
                r.SelectionColor = theme.Text3;
                r.AppendText(Txt.LocalTime(e.TimeUtc) + "  ");
                r.SelectionFont = Fonts.Small;
                r.SelectionColor = theme.Text3;
                r.AppendText((e.Source ?? "") + "  ");
                r.SelectionFont = Fonts.Ui;
                r.SelectionColor = e.Severity >= 2 ? theme.ErrFg : e.Severity == 1 ? theme.WarnFg : theme.Text;
                r.AppendText(Txt.Short(e.Text, 400) + "\n");
            }
            Evidence ev = i.LastEvidence;
            if (ev != null)
            {
                Section(r, "Evidence");
                Field(r, "Where", ev.Where, false);
                if (ev.Kind == EvidenceKinds.LogLine) Field(r, "Path", ev.Path, true);
                Field(r, "Raw", Txt.Short(ev.Text, 2000), true);
            }
            End(r);
            ShowItemCard(i, ph);
        }

        void ShowPhase(Phase p)
        {
            RichTextBox r = itemDetail;
            DateTime now = engine.Now;
            Begin(r);
            Heading(r, p.Name);
            TsPhase tp = TsClassic.Of(list.Ts, p, now);
            State st = TsClassic.StateOf(tp, p);
            Line(r, States.Label(st), StateLook.Color(st, theme), (tp != null ? TsClassic.DoneText(tp) : p.Done + " of " + p.Items.Count + " done") + (p.FailedCount > 0 ? ", " + p.FailedCount + " failed" : ""), theme.Text3);
            Section(r, "Time");
            // A phase of a task sequence that has not started has no time; a started one has the time of its steps.
            if (p.StartUtc.HasValue && (tp == null || tp.Started)) Field(r, "Started", Txt.Local(p.StartUtc.Value), false);
            if (p.EndUtc.HasValue && (tp == null || tp.Started)) Field(r, "Ended", Txt.Local(p.EndUtc.Value), false);
            Field(r, p.EndUtc.HasValue ? "Took" : "Running for", Txt.Duration(tp != null ? tp.Time : p.Duration(now)), false);
            if (p.Key == Phases.DeviceSetup || p.Key == Phases.AccountSetup) Field(r, "ESP time limit", engine.S.GetInfo("ESP time limit (min)") != null ? engine.S.GetInfo("ESP time limit (min)") + " min" : null, false);
            Section(r, "Items");
            foreach (Item i in p.Items)
            {
                string t = ItemClock.ListTime(i, now);
                Line(r, StateLook.StateText(i), StateLook.Color(i, theme), i.DisplayName + (t.Length > 0 ? "  ·  " + t : ""), Color.Empty);
            }
            End(r);
            ShowPhaseCard(p);
        }

        void ShowOverview()
        {
            Telemetry.Count("overview");
            RichTextBox r = itemDetail;
            Begin(r);
            Session s = engine.S;
            Heading(r, s.Items.Count == 0 ? "Waiting for a deployment" : s.Kind);
            if (s.Items.Count == 0)
            {
                Plain(r, engine.Mode == Modes.Live ? "TrackVice is watching this device. Items show up here as soon as a task sequence, an SCCM install, Autopilot or an Intune app starts." : "Nothing was found in what was read.", theme.Text2, null);
            }
            else
            {
                Plain(r, "Select an item or a phase to see what happened, with the log line behind each step.", theme.Text3, null);
                if (s.Findings.Count > 0)
                {
                    Section(r, "Needs attention");
                    foreach (Finding f in s.Findings) Line(r, f.SeverityName, Sev(f.Severity), f.Title, Color.Empty);
                }
            }
            End(r);
            ShowEmptyCard();
        }

        void ShowEvent(TEvent e)
        {
            RichTextBox r = eventDetail;
            Begin(r);
            if (e == null || engine == null)
            {
                Plain(r, "Select an event to see the line behind it.", theme.Text3, null);
                End(r);
                return;
            }
            Item it = engine.S.Find(e.ItemKey);
            Heading(r, it != null ? it.DisplayName : e.Source);
            Line(r, e.Severity >= 2 ? "Error" : e.Severity == 1 ? "Warning" : "Info", Sev(e.Severity), Txt.Local(e.TimeUtc) + " · " + e.Source, theme.Text3);
            Section(r, "Event");
            Plain(r, e.Text, Color.Empty, null);
            if (e.StateName != null) Field(r, "State after this", States.Label(e.State), false);
            if (e.Evidence != null)
            {
                Section(r, "Evidence");
                Field(r, "Where", e.Evidence.Where, false);
                if (e.Evidence.Kind != EvidenceKinds.EventRecord) Field(r, "Path", e.Evidence.Path, true);
                Field(r, "Raw", Txt.Short(e.Evidence.Text, 4000), true);
            }
            End(r);
        }

        void OpenFindingLog(Finding f)
        {
            if (bFindLog.Text == FindingTools.CollectLabel) { CollectDiagnostics(); return; }
            if (engine != null && engine.Mode == Modes.Agent && FindingTools.OpensPack(f, false, true, MdmPackInfo.Newest(engine.S, false))) { OpenMdmPack(f, false); return; }
            int line;
            string target = FindingTools.LogTarget(f, out line);
            if (target == null)
            {
                Item about = engine == null || f == null ? null : engine.S.Find(f.ItemKey);
                if (about != null && about.LogFile != null) OpenItemLog(about);
                return;
            }
            OpenInLogViceAt(line, null, target);
        }

        void ShowFinding(Finding f)
        {
            shownFinding = f;
            bool thisPc = engine != null && engine.Mode == Modes.Live;
            bool agent = engine != null && engine.Mode == Modes.Agent;
            // What the agent sent in its MDM pack, for a finding about MDM errors on a device with the agent.
            MdmPackEntry events = agent ? MdmPackInfo.Newest(engine.S, false) : null, snapshot = agent ? MdmPackInfo.Newest(engine.S, true) : null;
            string logLabel = engine == null ? null : FindingTools.LogLabel(f, thisPc, agent, events);
            // A finding about an item with a log of its own opens that log, at the item's newest line.
            Item about = engine == null || f == null ? null : engine.S.Find(f.ItemKey);
            if (logLabel == null && about != null && about.LogFile != null) logLabel = "Open in LogVice";
            // Visible of a child reads false while its panel is hidden, so the two answers are kept here.
            bool showLog = logLabel != null, showPolicy = engine != null && FindingTools.Policy(f);
            findingFoot.Visible = showLog || showPolicy;
            bFindLog.Visible = showLog;
            if (showLog) { bFindLog.Text = logLabel; bFindLog.AutoWidth(); bFindLog.Width += Dpi.S(8); }
            bFindPolicy.Visible = showPolicy;
            bFindPolicy.Text = FindingTools.PolicyLabel(thisPc, FindingTools.OpensPack(f, thisPc, agent, snapshot) ? snapshot : null);
            bFindPolicy.AutoWidth();
            bFindPolicy.Width += Dpi.S(8);
            RichTextBox r = findingDetail;
            Begin(r);
            if (f == null || engine == null)
            {
                Plain(r, engine != null && engine.S.Findings.Count == 0 ? "Nothing needs attention right now." : "Select a finding.", theme.Text3, null);
                End(r);
                return;
            }
            Heading(r, f.Title);
            Item it = engine.S.Find(f.ItemKey);
            Line(r, f.SeverityName, Sev(f.Severity), f.Kind + (it != null ? " · " + it.DisplayName : ""), theme.Text3);
            Section(r, "What happened");
            Plain(r, f.Message, Color.Empty, null);
            string hint = FindingTools.Hint(f, thisPc, agent, events, snapshot, agent && MdmPackInfo.IsOff(engine.S), engine.S.AppVersion);
            if (!string.IsNullOrEmpty(hint))
            {
                Section(r, "What to check");
                Plain(r, hint, Color.Empty, null);
            }
            if (f.Evidence != null)
            {
                Section(r, "Evidence");
                Field(r, "Where", f.Evidence.Where, false);
                Field(r, "Raw", Txt.Short(f.Evidence.Text, 2000), true);
            }
            if (it != null) Plain(r, "\nDouble-click the finding to go to the item.", theme.Text3, Fonts.Small);
            End(r);
        }

        void ShowSession()
        {
            if (engine == null) return;
            RichTextBox r = sessionView;
            Session s = engine.S;
            Begin(r);
            Heading(r, s.Computer);
            Line(r, engine.Mode == Modes.Live ? "This device" : engine.Mode == Modes.Demo ? "Demo" : engine.Mode == Modes.File ? "Saved session" : engine.Mode == Modes.Intune ? "Intune" : engine.Mode == Modes.Sccm ? "SCCM" : engine.Mode == Modes.Agent ? "Uploaded by the TrackVice agent" : "Log folder", theme.Accent, s.Kind, theme.Text3);
            if (s.ExpectedText != null)
            {
                Section(r, "Expected apps");
                Field(r, "Apps the deployment should bring", s.ExpectedText, false);
            }
            WriteSupport(r, s);
            Section(r, "Device");
            Field(r, "Windows", s.OsVersion, false);
            Field(r, "TrackVice runs as", engine.Mode == Modes.Live || engine.Mode == Modes.File ? s.User : null, false);
            Field(r, "Administrator", engine.Mode == Modes.Live ? (s.Elevated ? "Yes" : "No: some logs and keys may be missing") : null, false);
            if (engine.Mode == Modes.Live) Field(r, "History read", "Since " + Txt.Local(s.SinceUtc) + " (" + Settings.HoursText(Hours) + ")", false);
            if (engine.Mode == Modes.File) Field(r, "File", s.SourcePath, true);
            if (engine.Mode == Modes.Folder) Field(r, "Folder", s.SourcePath, true);
            foreach (Pair p in DeviceClock.FactsOf(s)) Field(r, p.Key, p.Value, false);
            if (engine.Mode == Modes.Agent) ShowAgentFacts(r, s);
            if (s.Info.Count > 0)
            {
                Section(r, "Deployment");
                foreach (Pair p in s.Info) if (p.Key != "Task sequence ended" && !DeviceFacts.Is(p.Key) && !DeviceClock.IsFact(p.Key) && !AgentVersions.IsKey(p.Key)) Field(r, p.Key, p.Value, p.Key.EndsWith("ID"));
            }
            List<string> src = engine.Sources;
            if (src.Count > 0)
            {
                Section(r, "Logs read (" + src.Count + ")");
                src.Sort(StringComparer.OrdinalIgnoreCase);
                foreach (string p in src) Plain(r, p, theme.Text2, Fonts.MonoSmall);
            }
            if (engine.Mode == Modes.Live)
            {
                Section(r, "Also read");
                Plain(r, "ESP tracking: " + EspWatch.Root, theme.Text2, Fonts.MonoSmall);
                Plain(r, "Win32 apps: " + ImeCollector.Win32AppsKey, theme.Text2, Fonts.MonoSmall);
                Plain(r, "Autopilot profile: " + AutopilotInfo.ProfileKey, theme.Text2, Fonts.MonoSmall);
                Plain(r, "ConfigMgr client WMI: root\\ccm\\ClientSDK (CCM_Application, CCM_Program, CCM_SoftwareUpdate)", theme.Text2, Fonts.MonoSmall);
                foreach (string[] ch in EventWatch.Channels) Plain(r, "Event log: " + ch[0] + (ch[2] == "errors" ? " (errors and warnings)" : ""), theme.Text2, Fonts.MonoSmall);
            }
            if (s.Notes.Count > 0)
            {
                Section(r, "Notes");
                foreach (string n in s.Notes) Plain(r, n, theme.WarnFg, null);
            }
            End(r);
        }

        // ---------- menus and actions ----------

        ContextMenuStrip OpenMenu()
        {
            ContextMenuStrip m = Menus.New(theme);
            Menus.Add(m, "Watch this device", delegate { Begin(Settings.NewLive(), true); });
            ToolStripMenuItem hist = new ToolStripMenuItem("History to read: " + Settings.HistoryLong[Settings.HistoryIndex].ToLowerInvariant());
            hist.ForeColor = theme.Text;
            hist.Padding = new Padding(Dpi.S(4), Dpi.S(3), Dpi.S(4), Dpi.S(3));
            m.Items.Add(hist);
            for (int k = 0; k < Settings.Histories.Length; k++)
            {
                int hh = Settings.Histories[k];
                ToolStripMenuItem sub = new ToolStripMenuItem(Settings.HistoryLong[k], null, Safe.Wrap(delegate
                {
                    Settings.Hours = hh;
                    if (engine != null && engine.Mode == Modes.Live) Begin(Settings.NewLive(), true);
                    else Status("TrackVice now reads " + Settings.HoursText(hh) + " when it watches this device.");
                }));
                sub.Checked = hh == Hours;
                sub.ForeColor = theme.Text;
                sub.BackColor = theme.Card;
                hist.DropDownItems.Add(sub);
            }
            hist.DropDown.BackColor = theme.Card;
            hist.DropDown.Renderer = m.Renderer;
            Menus.Separator(m);
            Menus.Add(m, "Open a saved session…  (Ctrl+O)", delegate { OpenSession(); });
            Menus.Add(m, "Open a folder of logs…", delegate { OpenFolder(); });
            Menus.Separator(m);
            Menus.Add(m, "Play the Autopilot demo", delegate { Begin(Engine.ForDemo("autopilot"), true); });
            Menus.Add(m, "Play the task sequence demo", delegate { Begin(Engine.ForDemo("osd"), true); });
            return m;
        }

        ContextMenuStrip SaveMenu()
        {
            ContextMenuStrip m = Menus.New(theme);
            Menus.Add(m, "Save the session…  (Ctrl+S)", delegate { SaveSession(); });
            Menus.Add(m, "Collect the session and its logs in a zip…", delegate { CollectBundle(); }).Enabled = engine != null && engine.Mode != Modes.Demo;
            return m;
        }

        ContextMenuStrip ExportMenu()
        {
            ContextMenuStrip m = Menus.New(theme);
            Menus.Add(m, "HTML report…  (Ctrl+E)", delegate { ExportHtml(); });
            Menus.Add(m, "Every event as CSV…", delegate { ExportCsv(); });
            Menus.Add(m, "Ready to ship report\u2026", delegate { ExportShip(); });
            Menus.Add(m, "Customer report (PDF)\u2026", delegate { ExportCustomerReport(); });
            return m;
        }

        ContextMenuStrip LogViceMenu()
        {
            ContextMenuStrip m = Menus.New(theme);
            bool shot = start.Shot != null;
            string logExe = shot ? null : LogViceLink.Find();
            string polExe = shot ? null : LogViceLink.Find(ToolGet.PolicyVice);
            Menus.Header(m, ToolsMenu.Heading("LogVice", shot ? "2.1.0" : ToolGet.VersionOf(logExe), shot || logExe != null), theme.Text3);
            if (engine != null && engine.Mode == Modes.Agent)
            {
                Menus.Add(m, "Logs from the device\u2026", delegate { FetchDeviceLogs(null, 0); });
                Menus.Add(m, "Collect diagnostics\u2026", delegate { CollectDiagnostics(); });
                if (Features.LiveView) Menus.Add(m, "Share live view\u2026", delegate { ShareLiveView(); });
                Menus.Separator(m);
            }
            Item sel = list.SelectedItem;
            if (sel != null && sel.LogFile != null) Menus.Add(m, "Log of " + Txt.Short(sel.DisplayName, 40) + "  (Ctrl+L)", delegate { OpenItemLog(sel); });
            List<string> smsts = new List<string>();
            foreach (string p in LiveCollector.SmstsPaths()) if (Exists(p)) smsts.Add(p);
            if (smsts.Count > 0) Menus.Add(m, "smsts.log", delegate { OpenInLogVice(smsts[smsts.Count - 1]); });
            string ccm = LiveCollector.CcmLogFolder;
            List<string> apps = new List<string>();
            foreach (string n in new string[] { "AppEnforce", "AppDiscovery", "AppIntentEval" }) { string p = Path.Combine(ccm, n + ".log"); if (Exists(p)) apps.Add(p); }
            if (apps.Count > 0) Menus.Add(m, "SCCM application logs", delegate { OpenInLogVice(apps.ToArray()); });
            List<string> sw = new List<string>();
            foreach (string n in new string[] { "execmgr", "CAS", "UpdatesDeployment", "UpdatesHandler" }) { string p = Path.Combine(ccm, n + ".log"); if (Exists(p)) sw.Add(p); }
            if (sw.Count > 0) Menus.Add(m, "SCCM package, content and update logs", delegate { OpenInLogVice(sw.ToArray()); });
            List<string> ime = new List<string>();
            foreach (string n in LogParser.ImeLogs) { string p = Path.Combine(LiveCollector.ImeLogFolder, n + ".log"); if (Exists(p)) ime.Add(p); }
            if (ime.Count > 0) Menus.Add(m, "Intune Management Extension logs", delegate { OpenInLogVice(ime.ToArray()); });
            Menus.Separator(m);
            Menus.Add(m, "Autopilot event log", delegate { OpenInLogVice(LogViceLink.Autopilot); });
            Menus.Add(m, "MDM event log", delegate { OpenInLogVice(LogViceLink.MdmAdmin); });
            Menus.Separator(m);
            // PolicyVice reads the PC it runs on. Not there yet: TrackVice asks, then downloads it, as it does for LogVice.
            Menus.Header(m, ToolsMenu.Heading("PolicyVice", shot ? "2.2.0" : ToolGet.VersionOf(polExe), shot || polExe != null), theme.Text3);
            Menus.Add(m, ToolsMenu.PolicyEntry(shot || polExe != null), delegate { OpenPolicyVice(); });
            return m;
        }

        static bool Exists(string p)
        {
            try { return File.Exists(p); } catch (Exception) { return false; }
        }

        void OpenItemLog(Item i)
        {
            if (i == null || i.LogFile == null) { Status("This item has no log line behind it."); return; }
            Evidence ev = null;
            for (int k = i.Events.Count - 1; k >= 0 && ev == null; k--) if (i.Events[k].Evidence != null && i.Events[k].Evidence.IsLogFile) ev = i.Events[k].Evidence;
            string file = ev != null && ev.Line > 0 && !string.IsNullOrEmpty(ev.Path) ? ev.Path : i.LogFile;
            int line = ev != null && ev.Line > 0 ? ev.Line : 0;
            if (engine != null && engine.Mode == Modes.Agent) { OpenFromDevice(new string[] { ev != null ? ev.Path : i.LogFile }, ev != null ? ev.Line : 0); return; }
            OpenInLogViceAt(line, i.DisplayName, file);
        }

        void OpenInLogVice(params string[] targets)
        {
            OpenInLogViceAt(0, null, targets);
        }

        const string OldLogViceHint = " LogVice 2.0 or later opens at the line; Settings > LogVice can download it.";

        // Opens the targets in LogVice, at the line when there is one file and a LogVice that knows how. "about" names the item the line belongs to.
        void OpenInLogViceAt(int line, string about, params string[] targets)
        {
            OpenInLogViceWith(new LogViceJump(line, null), about, targets);
        }

        // The same with a place to land of any kind: a line, or a time.
        void OpenInLogViceWith(LogViceJump jump, string about, params string[] targets)
        {
            int line = jump.Line;
            Telemetry.Count("open_logvice");
            if (targets == null || targets.Length == 0) return;
            if (engine != null && engine.Mode == Modes.Demo && !targets[0].StartsWith("evt:"))
            {
                Status("The demo has no real log files. Open a log on a real device, or a saved session from one.");
                return;
            }
            if (engine != null && engine.Mode == Modes.Agent && !openingDeviceCopy)
            {
                OpenFromDevice(targets, line);
                return;
            }
            // Only this device's own logs are opened as they are named. A saved session, a folder or another device
            // names its logs itself, so only files on a drive, files in the opened folder and event channels pass.
            if (engine == null || engine.Mode != Modes.Live)
            {
                List<string> refused = new List<string>();
                string inside = openingDeviceCopy ? DeviceLogs.Root : engine != null && engine.Mode == Modes.Folder ? engine.S.SourcePath : null;
                targets = LaunchGuard.LogTargets(targets, inside, refused);
                if (targets.Length == 0)
                {
                    Status("Not opened in LogVice: " + (refused.Count > 0 ? Txt.Short(refused[0], 120) : "the log") + " is not a file on a drive of this PC.");
                    return;
                }
            }
            string exe = LogViceLink.Find();
            if (exe == null) exe = GetLogVice();
            if (exe == null) return;
            try
            {
                LogViceLink.Open(exe, jump, targets);
                List<string> names = new List<string>();
                foreach (string t in targets) names.Add(t.StartsWith("evt:") ? t.Substring(4) : Txt.FileName(t));
                bool one = line > 0 && targets.Length == 1 && !targets[0].StartsWith("evt:");
                if (one && LogViceLink.CanJump(exe)) Status("Opened " + names[0] + " in LogVice at line " + line + ".");
                else if (one && about != null) Status("Opened " + names[0] + " in LogVice. The newest line about " + about + " is line " + line + "." + OldLogViceHint);
                else if (one) Status("Opened in LogVice: " + names[0] + "." + OldLogViceHint);
                else Status("Opened in LogVice: " + string.Join(", ", names.ToArray()));
            }
            catch (Exception ex) { Fail(ex); }
        }

        // ---------- logs a device with the agent uploaded ----------

        readonly Dictionary<string, DeviceLogCopy> deviceLogs = new Dictionary<string, DeviceLogCopy>(StringComparer.OrdinalIgnoreCase);
        bool fetchingLogs, openingDeviceCopy;

        void OpenEvidence(Evidence ev)
        {
            if (engine != null && engine.Mode == Modes.Agent) OpenFromDevice(new string[] { ev.Path }, ev.Line);
            else OpenInLogViceAt(ev.Line, null, ev.Path);
        }

        // Downloads the logs the device uploaded, in the background. Then opens the targets in LogVice, or the folder when there are none.
        void FetchDeviceLogs(string[] targets, int line)
        {
            Telemetry.Count("device_logs");
            Engine e = engine;
            AgentFeed feed = e == null ? null : e.Remote as AgentFeed;
            if (feed == null) { Status("Logs from the device are there for devices with the TrackVice agent. Open one from Devices > Devices with the TrackVice agent."); return; }
            string computer = e.S.Computer;
            if (fetchingLogs) { Status("The logs of " + computer + " are still downloading."); return; }
            fetchingLogs = true;
            Status("Downloading the logs of " + computer + "\u2026");
            bool shot = start.Shot != null;
            ThreadPool.QueueUserWorkItem(delegate
            {
                DeviceLogCopy c = null;
                Exception err = null;
                try { c = DeviceLogs.Download(new AgentCatalog(feed.Store), feed.Blob, computer, DeviceLogs.Root, DateTime.UtcNow); }
                catch (Exception ex) { err = ex; }
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        Safe.Run(delegate
                        {
                            fetchingLogs = false;
                            if (err != null) { Status("The logs of " + computer + " could not be downloaded: " + LaunchGuard.Message(err)); return; }
                            if (c == null) { Status(DeviceLogs.NotYet); return; }
                            deviceLogs[feed.Blob] = c;
                            if (e != engine) return;
                            if (targets != null) { OpenFromDevice(targets, line); return; }
                            string show = LaunchGuard.IsUnder(c.Folder, DeviceLogs.Root) ? LaunchGuard.ExplorerArgument(c.Folder) : null;
                            if (!shot && show != null) System.Diagnostics.Process.Start(LaunchGuard.ExplorerPath, show);
                            Status(c.Logs + " log file" + (c.Logs == 1 ? "" : "s") + " from " + computer + ", uploaded " + Txt.LocalTime(c.UploadedUtc) + ", are in " + c.Folder + ".");
                        });
                    });
                }
                catch (Exception) { }
            });
        }

        // Opens the device's own copy of a log in LogVice, downloading the device's logs first when this PC has none yet.
        void OpenFromDevice(string[] targets, int line)
        {
            AgentFeed feed = engine.Remote as AgentFeed;
            string computer = engine.S.Computer;
            DeviceLogCopy c;
            if (feed != null && !deviceLogs.TryGetValue(feed.Blob, out c)) { FetchDeviceLogs(targets, line); return; }
            if (feed == null || !deviceLogs.TryGetValue(feed.Blob, out c)) c = null;
            List<string> files = new List<string>();
            List<string> missing = new List<string>();
            foreach (string t in targets)
            {
                if (string.IsNullOrEmpty(t)) continue;
                string f = t.StartsWith("evt:") ? null : DeviceLogs.Map(c, t);
                if (f != null) files.Add(f);
                else missing.Add(t.StartsWith("evt:") ? t.Substring(4) : Txt.FileName(t));
            }
            if (files.Count == 0)
            {
                Status("The logs " + computer + " uploaded do not have " + string.Join(", ", missing.ToArray()) + ". The lines TrackVice read from it are in the evidence of each event.");
                return;
            }
            openingDeviceCopy = true;
            try { OpenInLogViceAt(files.Count == 1 ? line : 0, null, files.ToArray()); }
            finally { openingDeviceCopy = false; }
            string exe = LogViceLink.Find();
            if (exe == null) return;
            string what = files.Count == 1 ? Txt.FileName(targets[0]) : files.Count + " logs";
            bool at = line > 0 && files.Count == 1;
            bool jumped = at && LogViceLink.CanJump(exe);
            string text = "Opened " + what + " from " + computer + " in LogVice" + (jumped ? " at line " + line : "") + ", as uploaded " + Txt.LocalTime(c.UploadedUtc) + ".";
            if (at && !jumped) text += " The line is line " + line + "." + OldLogViceHint;
            if (missing.Count > 0) text += " Not in the upload: " + string.Join(", ", missing.ToArray()) + ".";
            Status(text);
        }

        void OpenSession()
        {
            using (OpenFileDialog d = new OpenFileDialog())
            {
                d.Filter = "TrackVice sessions (*.json)|*.json|All files (*.*)|*.*";
                d.Title = "Open a saved session";
                if (d.ShowDialog(this) != DialogResult.OK) return;
                BeginFile(d.FileName, delegate (Exception ex) { Fail(new Exception("This is not a TrackVice session: " + ex.Message)); });
            }
        }

        int fileTicket;

        // Reads a saved session away from the window's thread: one with thousands of items and events takes seconds. The
        // busy bar runs meanwhile; opening something else before it is read drops it.
        // A folder of logs, looked for away from the window's thread: on a share that is gone, Directory.Exists waits for
        // the network. A newer open drops this one.
        void BeginFolder(string dir, Action notThere)
        {
            int ticket = ++fileTicket;
            busyBar.Running = true;
            Status("Looking for " + dir + "\u2026");
            ThreadPool.QueueUserWorkItem(delegate
            {
                bool there = false;
                try { there = Directory.Exists(dir); }
                catch (Exception) { there = false; }
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        Safe.Run(delegate
                        {
                            if (ticket != fileTicket) return;
                            busyBar.Running = false;
                            if (!there) { Status(""); notThere(); return; }
                            Begin(Engine.ForFolder(dir), false);
                        });
                    });
                }
                catch (Exception) { }
            });
        }

        void BeginFile(string path, Action<Exception> failed)
        {
            int ticket = ++fileTicket;
            busyBar.Running = true;
            Status("Reading " + Txt.FileName(path) + "…");
            ThreadPool.QueueUserWorkItem(delegate
            {
                Engine e = null;
                Exception err = null;
                try { e = Engine.ForFile(path); }
                catch (Exception ex) { err = ex; }
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        Safe.Run(delegate
                        {
                            if (ticket != fileTicket)
                            {
                                if (e != null) e.Dispose();
                                return;
                            }
                            busyBar.Running = false;
                            if (err != null) { Status(""); failed(err); }
                            else Begin(e, false);
                        });
                    });
                }
                catch (Exception)
                {
                    if (e != null) e.Dispose();
                }
            });
        }

        void OpenFolder()
        {
            using (FolderBrowserDialog d = new FolderBrowserDialog())
            {
                d.Description = "Choose a folder of logs: a CCM Logs folder, the IME Logs folder, or a collected bundle. TrackVice reads every log it knows in it and in its subfolders.";
                d.ShowNewFolderButton = false;
                if (d.ShowDialog(this) != DialogResult.OK) return;
                Begin(Engine.ForFolder(d.SelectedPath), false);
            }
        }

        string FileStem
        {
            get { return "TrackVice-" + LaunchGuard.FileNamePart(engine.S.Computer) + "-" + DateTime.Now.ToString("yyyyMMdd-HHmm", Inv); }
        }

        void SaveSession()
        {
            Telemetry.Count("save_session");
            if (engine == null) return;
            using (SaveFileDialog d = new SaveFileDialog())
            {
                d.Filter = "TrackVice session (*.json)|*.json";
                d.FileName = FileStem + ".json";
                if (d.ShowDialog(this) != DialogResult.OK) return;
                engine.S.ClockUtc = engine.Now;
                engine.S.Save(d.FileName);
                Status("Saved " + d.FileName);
            }
        }

        void CollectBundle()
        {
            if (engine == null) return;
            using (SaveFileDialog d = new SaveFileDialog())
            {
                d.Filter = "Zip files (*.zip)|*.zip";
                d.FileName = FileStem + ".zip";
                if (d.ShowDialog(this) != DialogResult.OK) return;
                engine.S.ClockUtc = engine.Now;
                int n = Report.Bundle(Secrets.MaskedCopy(engine.S), d.FileName);
                Status("Saved " + d.FileName + " with the session and " + n + " log file" + (n == 1 ? "" : "s") + ".");
            }
        }

        void ExportHtml()
        {
            Telemetry.Count("export");
            if (engine == null) return;
            using (SaveFileDialog d = new SaveFileDialog())
            {
                d.Filter = "HTML report (*.html)|*.html";
                d.FileName = FileStem + ".html";
                if (d.ShowDialog(this) != DialogResult.OK) return;
                LocalFiles.Export(d.FileName, Report.Html(engine.S, engine.Now), Encoding.UTF8);
                Status("Saved " + d.FileName);
                OpenFile(d.FileName);
            }
        }

        void ExportCsv()
        {
            Telemetry.Count("export");
            if (engine == null) return;
            using (SaveFileDialog d = new SaveFileDialog())
            {
                d.Filter = "CSV (*.csv)|*.csv";
                d.FileName = FileStem + ".csv";
                if (d.ShowDialog(this) != DialogResult.OK) return;
                Report.Csv(engine.S, d.FileName);
                Status("Saved " + d.FileName);
            }
        }

        static void OpenFile(string path)
        {
            // Only the web page that was just saved is opened, never a file that Windows would run.
            if (!LaunchGuard.IsReportFile(path)) return;
            try
            {
                if (Program.IsAdmin) System.Diagnostics.Process.Start(LaunchGuard.ExplorerPath, "\"" + path + "\"");
                else System.Diagnostics.Process.Start(path);
            }
            catch (Exception) { }
        }

        void Fail(Exception ex)
        {
            MessageBox.Show(this, LaunchGuard.Message(ex), "TrackVice", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        void OpenRemote(string kind)
        {
            OpenRemote(kind, false);
        }

        // Lists deployments on other devices and watches the one picked. A demo list is never kept.
        void OpenRemote(string kind, bool demo)
        {
            OpenRemote(kind, demo, DeviceSides.Both);
        }

        // The list of devices with the agent, filtered to a side at first.
        void OpenAgents(string side)
        {
            OpenRemote(RemoteDialog.Agents, false, side);
        }

        void OpenRemote(string kind, bool demo, string side)
        {
            OpenRemote(kind, demo, side, -1);
        }

        // presetHours: the period the list starts with (the Devices page passes its range), -1 for the list's own default.
        void OpenRemote(string kind, bool demo, string side, int presetHours)
        {
            // The sign-in that was kept from the last start, or made on another page, is used here too: nobody signs in twice.
            if (!demo && kind == RemoteDialog.Intune && intuneCatalog == null && graph != null && graph.SignedIn && graph.ExpiredText == null) intuneCatalog = IntuneStatusUi.For(graph);
            IRemoteCatalog existing = demo ? null : kind == RemoteDialog.Intune ? intuneCatalog : kind == RemoteDialog.Agents ? agentCatalog : sccmCatalog;
            using (RemoteDialog d = new RemoteDialog(kind, theme, existing, graph, demo))
            {
                if (presetHours >= 0) d.PresetHours = presetHours;
                d.Side = side;
                d.Current = delegate { return graph; };
                d.ShowDialog(this);
                if (!demo && kind == RemoteDialog.Agents && d.Catalog != null) SetupSawList(d.Listed);
                if (!demo)
                {
                    if (kind == RemoteDialog.Intune && d.Catalog != null) SetupSawIntuneList();
                    if (kind == RemoteDialog.Intune)
                    {
                        // Only a sign-in that worked takes the place of the one in use.
                        if (d.Graph != null && d.Graph.SignedIn) { intuneCatalog = d.Catalog; graph = d.Graph; KeepSignIn(graph); }
                        if (intuneNames == null) LoadIntuneNames(false);
                    }
                    else if (kind == RemoteDialog.Agents) agentCatalog = d.Catalog;
                    else sccmCatalog = d.Catalog;
                }
                if (d.Picked == null || d.Catalog == null) return;
                watchedCustomer = demo ? null : CustomerUi.CurrentName;
                demoOpen = demo;
                Begin(Engine.ForRemote(d.Catalog.Open(d.Picked), d.Picked), true);
            }
        }

        // Lists and sign-ins of one customer are never used for another.
        void CustomerSwitched(object sender, CustomerSwitch e)
        {
            sccmCatalog = null;
            agentCatalog = null;
            ForgetMobile();
            if (e.KeepSignIn) { SignInKeeper.Use(IntuneKey, graph); return; }
            // A device that is watched goes on with its sign-in, but nothing of it is kept for the customer any more.
            if (graph != null) graph.Detach();
            intuneCatalog = null;
            graph = null;
            ForgetIntuneNames();
            if (SignInKeeper.NamesOutdated(e.From, e.To, KeptAccount != null)) DeleteKeptNames(IntuneKey);
            try { RestoreIntune(); }
            catch (Exception) { }
        }

        // Statistics over the uploads of the agents. Asks where they upload to first, if that is not known yet.
        void OpenStats(bool demo)
        {
            AgentCatalog c = demo ? new AgentCatalog(new DemoAgentStore()) : agentCatalog as AgentCatalog;
            if (c == null)
            {
                using (RemoteDialog r = new RemoteDialog(RemoteDialog.Agents, theme, null, null, false))
                {
                    r.NamesOnly = true;
                    r.ShowDialog(this);
                    if (r.Catalog != null) agentCatalog = r.Catalog;
                }
                c = agentCatalog as AgentCatalog;
                if (c == null) return;
            }
            using (StatsDialog d = new StatsDialog(theme, c, demo))
            {
                d.Side = StatsSide;
                d.ShowDialog(this);
                if (d.Picked == null) return;
                watchedCustomer = demo ? null : CustomerUi.CurrentName;
                demoOpen = demo;
                Begin(Engine.ForRemote(d.Catalog.Open(d.Picked), d.Picked), true);
            }
        }

        // The current session is A. B is another enrollment from the agents' uploads or a saved file.
        void CompareWith(bool agent)
        {
            Telemetry.Count("compare");
            if (engine == null) return;
            if (agent) agentCatalog = CompareDialog.FromAgent(this, theme, engine.S, engine.Now, agentCatalog, graph);
            else CompareDialog.FromFile(this, theme, engine.S, engine.Now);
        }

        void OpenSettings()
        {
            OpenSettings(null, null);
        }

        // A settings subject, and a setting on it to show, or the subject Settings was left on.
        void OpenSettings(string page, string setting)
        {
            Telemetry.Count("settings");
            if (NewLayout)
            {
                SettingDef found = setting != null ? SettingsCatalog.Find(setting) : null;
                ShowShellPage(ShellPages.Settings, ShellPages.SettingsState(page ?? (found != null ? found.Page : null), setting), true);
                return;
            }
            using (SettingsDialog d = new SettingsDialog(theme, page))
            {
                SettingDef def = setting != null ? SettingsCatalog.Find(setting) : null;
                if (def != null) d.ShowPage(def.Page, def.Id);
                d.LayoutNow = NewLayout ? LayoutChoice.New : LayoutChoice.Classic;
                WireSettings(d);
                d.ShowDialog(this);
                AfterSettings(d);
            }
        }

        // What a change in Settings does to the window, for the dialog and for the Settings page of the new layout.
        void WireSettings(SettingsDialog d)
        {
            d.ThemeChanged += delegate
            {
                theme = Theme.Named(Theme.SavedName());
                ApplyTheme();
            };
            d.IntervalChanged += delegate
            {
                if (engine != null && engine.Mode == Modes.Live)
                {
                    engine.PollIntervalMs = Settings.PollMs;
                    pollTimer.Interval = engine.PollIntervalMs;
                }
            };
            d.StuckChanged += delegate
            {
                Finder.StuckAfter = TimeSpan.FromMinutes(Settings.StuckMinutes);
                if (engine != null) { Finder.Run(engine.S, engine.Now, engine.Mode == Modes.Live || engine.Mode == Modes.Demo); Bind(); }
            };
            d.RowsChanged += delegate
            {
                bool c = WatchPrefs.Current != null && WatchPrefs.Current.Compact;
                list.Compact = c;
                rowSize.Selected = c ? 1 : 0;
            };
            d.SidebarChanged += delegate
            {
                view.Folded = Prefs.GetBool("SidebarFolded", false);
                FitSidebar();
            };
            // In the Settings page the layout changes at once, after the click; the classic dialog changes it when it closes.
            d.LayoutChanged += delegate
            {
                if (!d.Embedded || d.LayoutPicked == null) return;
                bool toNew = d.LayoutPicked == LayoutChoice.New;
                d.LayoutPicked = null;
                SetLayoutLater(toNew, true);
            };
        }

        // After Settings closes: the sign-out, a restart as administrator, reading the device again, and a new layout.
        void AfterSettings(SettingsDialog d)
        {
            if (DropSignIn()) Status("Signed out of Intune. The kept names are deleted.");
            if (d.RestartRequested)
            {
                // The Settings page may end the dialog after it asked: each request is acted on once.
                d.RestartRequested = false;
                if (Program.RestartElevated()) { Close(); return; }
                Status("TrackVice was not restarted as administrator.");
            }
            if (d.ReadAgain && engine != null && engine.Mode == Modes.Live)
            {
                d.ReadAgain = false;
                Begin(Settings.NewLive(), watching || Settings.WatchOnStart);
                Status("Reading " + Settings.HoursText(Hours) + "\u2026");
            }
            if (d.LayoutPicked != null)
            {
                SetLayoutLater(d.LayoutPicked == LayoutChoice.New, true);
                d.LayoutPicked = null;
            }
        }

        void About()
        {
            using (AboutDialog d = new AboutDialog(theme)) d.ShowDialog(this);
        }

        void ToggleCompact()
        {
            if (compact != null && !compact.IsDisposed)
            {
                compact.Close();
                compact = null;
                bCompact.Checked = false;
                return;
            }
            compact = new CompactView(theme);
            compact.FormClosed += delegate { bCompact.Checked = false; compact = null; };
            compact.FullView += delegate { Activate(); };
            bCompact.Checked = true;
            if (engine != null) { compact.Expected = expected; compact.UpdateFrom(engine, watching); }
            compact.Show();
        }

        // ---------- screenshots for the README (--shot) ----------

        // For a screenshot of the tools under a finding where the session has no MDM errors of its own.
        static Finding MadeUpMdmFinding()
        {
            Finding mf = new Finding();
            mf.Kind = FindingKinds.MdmErrors;
            mf.Severity = 1;
            mf.Title = "45 MDM errors in the event log";
            mf.Message = "The DeviceManagement Admin channel logged errors while applying policy. The first: Event 844: MDM PolicyManager: During Inbox found bad enrollment during merge. Requesting merge.";
            mf.Evidence = new Evidence(EvidenceKinds.EventRecord, "Microsoft-Windows-DeviceManagement-Enterprise-Diagnostics-Provider/Admin", 2, "MDM PolicyManager: During Inbox found bad enrollment during merge. Requesting merge. Deleting policies for the enrollment.");
            return mf;
        }

        bool shotStarted;

        void Shot()
        {
            // A device opened while the screenshot is set up loads later and must not start a second one.
            if (shotStarted) return;
            shotStarted = true;
            if (start.Rows == "compact" || start.Rows == "comfortable") { rowSize.Selected = start.Rows == "compact" ? 1 : 0; list.Compact = start.Rows == "compact"; }
            if (start.Groups == "auto" || start.Groups == "open" || start.Groups == "folded")
            {
                ignoreFolds = true;
                list.SetChosen(null);
                if (start.Groups == "open") list.ExpandAll();
                else if (start.Groups == "folded") list.CollapseAll();
            }
            if (start.Tab >= 0) tabs.Selected = start.Tab;
            if (start.Select != null)
            {
                if (start.Tab == TabFindings && start.Select == MdmShotSelect)
                {
                    if (!SelectMdmFinding()) ShowFinding(MadeUpMdmFinding());
                }
                else if (start.Tab == TabFindings) { foreach (Finding f in findings.Rows) if (f.Title.IndexOf(start.Select, StringComparison.OrdinalIgnoreCase) >= 0) { findings.Select(f); break; } }
                else if (start.Tab == TabTimeline) { foreach (TEvent e in timeline.Rows) if (e.Text != null && e.Text.IndexOf(start.Select, StringComparison.OrdinalIgnoreCase) >= 0) { timeline.Select(e); break; } }
                else list.SelectByName(start.Select);
            }
            if (start.Compact) ToggleCompact();
            Form page = null;
            SetupPaths.NewLayout = NewLayout;
            if (NewLayout && ShellPages.Is(start.Page))
            {
                // A page that fails to show still gives a picture and an exit, with the reason on stderr.
                try { ShotShell(); }
                catch (Exception ex) { Console.Error.WriteLine("Shot page failed: " + ex); }
            }
            else if (start.Page == "mobile" && start.IsMobileDemo) page = MobileDialog.ForShot(theme, MakeMobileHost(), start.Pick);
            else if (SettingsDialog.IsShotPage(start.Page)) page = SettingsDialog.ForShot(theme, start.Page, start.Select);
            else if (start.Page == "about") page = new AboutDialog(theme);
            else if (start.Page == "palette") ShotPalette();
            else if (start.Page == NotePage) page = ShotNote();
            else if (Array.IndexOf(WelcomePages, start.Page) >= 0) page = ShotWelcome();
            else if (Array.IndexOf(GetStartedPages, start.Page) >= 0) page = ShotGetStarted();
            else if (Array.IndexOf(OverviewPages, start.Page) >= 0) ShotOverview();
            else if (Array.IndexOf(DevicePages, start.Page) >= 0) page = ShotDevices();
            else if (start.Page == "tools-menu") { LogViceMenu().Show(bLogVice, new Point(0, bLogVice.Height)); }
            else if (start.Page == "devicelogs") { FetchDeviceLogs(null, 0); LogViceMenu().Show(bLogVice, new Point(0, bLogVice.Height)); }
            else if (start.Page != null && start.Page.StartsWith("diagnostics", StringComparison.Ordinal)) page = DiagnosticsDialog.ForShot(theme, start.Page);
            else if (start.Page == "downloads") page = ShotDownloads(false);
            else if (start.Page == "downloads-confirm") page = ShotDownloads(true);
            else if (start.Page == CleanUpDialog.Shot) page = CleanUpDialog.ForShot(theme, start.Select);
            else if (start.Page == HiddenDevicesDialog.Shot) page = HiddenDevicesDialog.ForShot(theme);
            else if (start.Page == "customers" && start.Select == "ways" || start.Page == "setup-wizard" && start.Select == "customers-ways") page = CustomerWaysUi.CustomersShot(theme);
            else if (start.Page == "customers" && start.Select == "same") page = SameDemo.CustomersShot(theme);
            else if (start.Page == "customers") page = new CustomersPage(theme, CustomerBook.Demo());
            else if (start.Page == "customerpassword") page = new CustomerPasswordDialog(theme, true);
            else if (start.Page == "keyvault") page = CustomersVaultUi.ForShot(theme);
            else if (start.Page == "vaultsetup") page = CustomersVaultUi.ForShot(theme, true);
            else if (start.Page == "publish-vault") page = PublishDialog.ForDemo(theme, start.Page);
            else if (start.Page == "customer") { CustomerBook cb = CustomerBook.Demo(); page = new CustomerEditor(theme, cb, cb.Find("Contoso")); }
            else if (start.Page == "customerlink") page = CustomerLinkDialog.ForShot(theme);
            else if (start.Page == LiveShareDialog.Shot) page = LiveShareDialog.ForShot(theme, start.Select);
            else if (start.Page == LiveViewCustomerDialog.Shot && start.Select == "stop") page = LiveViewCustomerDialog.StopShot(theme);
            else if (start.Page == LiveViewCustomerDialog.Shot) page = LiveViewCustomerDialog.ForShot(theme, start.Select);
            else if (start.Page == "intunestatus") page = IntuneStatusDialog.ForDemo(theme, start.Select);
            else if (start.Page == "receiver") page = ReceiverDialog.ForDemo(theme, start.Select);
            else if (start.Page == MergeCustomersDialog.Shot) page = MergeCustomersDialog.ForShot(theme, start.Select);
            else if (start.Page == "stats") { StatsDialog sd = new StatsDialog(theme, new AgentCatalog(new DemoAgentStore()), true); if (start.Tab >= 0) sd.Tab = start.Tab; if (DeviceSides.Parse(start.Select) != null) sd.Side = DeviceSides.Parse(start.Select); page = sd; }
            else if (start.Page == "compare") page = CompareDialog.ForDemo(theme);
            else if (start.Page == "refcompare") page = ReferenceUi.DemoCompareDialog(theme);
            else if (start.Page == "wall") { WallView wv = new WallView(theme, new AgentCatalog(new WallDemoStore()), true); wv.FiltersAtStart = start.Select == "filters"; if (start.Tab >= 0) wv.FilterIndex = start.Tab; page = wv; }
            else if (start.Page == "publish" || start.Page == "publish-none" || start.Page == "publish-link") page = PublishDialog.ForDemo(theme, start.Page);
            else if (start.Page == "customerreport") page = ShotCustomerReport();
            else if (start.Page == "names") page = new NamesDialog(theme, engine != null ? engine.S.Computer : null);
            else if (start.Page == "newcustomer") page = NewCustomerDialog.ForDemo(theme, start.Tab, start.Select == "share");
            else if (start.Page == "setup-wizard") page = SetupWizardDialog.ForShot(theme, start.Select);
            else if (start.Page == SetupCheckDialog.Shot) page = SetupCheckDialog.ForDemo(theme, start.Select);
            else if (start.Page == PcSecurityDialog.Shot) page = PcSecurityDialog.ForDemo(theme, start.Select);
            else if (start.Page == RemoveAllDialog.Shot) page = RemoveAllDialog.ForShot(theme, start.Select);
            else if (Array.IndexOf(AddCustomerUi.Pages, start.Page) >= 0) page = ShotAddCustomer();
            else if (start.Page == "readiness") { ReadinessDialog rd = new ReadinessDialog(theme, new DemoReadinessGraph(DateTime.UtcNow), null, true); rd.RunAtStart = true; page = rd; }
            else if (start.Page == "preflight") page = PreflightDialog.ForShot(theme, start.Select);
            else if (Array.IndexOf(UpdatePages, start.Page) >= 0) page = ShotUpdate();
            else if (Array.IndexOf(FeedbackPages, start.Page) >= 0) page = ShotFeedback();
            else if (Array.IndexOf(LogVicePages, start.Page) >= 0) page = ShotLogVice();
            else if (start.Page == "usage" || start.Page == "usage-ask") page = ShotUsage();
            else if (start.Remote != null && start.Pick == null)
            {
                bool sign = start.Select != null && start.Select.StartsWith("signin");
                RemoteDialog rd = new RemoteDialog(start.Remote, theme, null, null, !sign);
                if (sign) { string st = start.Select.Substring(6).TrimStart('-'); start.Select = null; rd.Shown += delegate { rd.PreviewSignIn(st); }; }
                rd.Shown += delegate { System.Windows.Forms.Timer st = new System.Windows.Forms.Timer(); st.Interval = 900; st.Tick += delegate { st.Stop(); if (start.Select != null) rd.SelectDevice(start.Select); }; st.Start(); };
                page = rd;
            }
            if (page != null)
            {
                page.StartPosition = FormStartPosition.Manual;
                page.Location = new Point(Left + 40, Top + 40);
                if (!start.Size.IsEmpty) page.Size = start.Size;
                page.Show(this);
            }
            // Keep the pointer out of the picture, so no row shows as hovered.
            try { Cursor.Position = new Point(Screen.PrimaryScreen.Bounds.Right - 2, Screen.PrimaryScreen.Bounds.Bottom - 2); } catch (Exception) { }
            gantt.Chart.ClearHover();
            System.Windows.Forms.Timer t = new System.Windows.Forms.Timer();
            t.Interval = 1500;
            t.Tick += delegate
            {
                t.Stop();
                try
                {
                    list.ClearHover();
                    list.Refresh();
                    if (overviewPage != null) { overviewPage.ClearHover(); Refresh(); }
                    gantt.Chart.ClearHover();
                    gantt.Chart.Refresh();
                    Form target = page != null ? page : start.Compact && compact != null ? (Form)compact : this;
                    Rectangle b = target.Bounds;
                    using (Bitmap bmp = new Bitmap(b.Width, b.Height))
                    {
                        using (Graphics g = Graphics.FromImage(bmp)) g.CopyFromScreen(b.Location, Point.Empty, b.Size);
                        bmp.Save(start.Shot, ImageFormat.Png);
                    }
                }
                catch (Exception ex) { Console.Error.WriteLine("Screenshot failed: " + ex.Message); }
                Close();
            };
            t.Start();
        }

        // ---------- window ----------

        // The keys of the new layout: the page first, then Ctrl+1 to Ctrl+7 and Ctrl+B. Classic has none of them.
        bool NewLayoutKey(Keys keyData)
        {
            if (activePage != null && activePage.HandleKey(keyData)) return true;
            switch (keyData)
            {
                case Keys.Control | Keys.D1: ShowShellPage(ShellPages.Overview, null, true); return true;
                case Keys.Control | Keys.D2: ShowShellPage(ShellPages.Watch, null, true); return true;
                case Keys.Control | Keys.D3: ShowShellPage(ShellPages.Devices, null, true); return true;
                case Keys.Control | Keys.D4: ShowShellPage(ShellPages.Customers, null, true); return true;
                case Keys.Control | Keys.D5: ShowShellPage(ShellPages.Reports, null, true); return true;
                case Keys.Control | Keys.D6: ShowShellPage(ShellPages.Settings, null, true); return true;
                case Keys.Control | Keys.D7: if (Features.Mobile) ShowShellPage(ShellPages.Mobile, null, true); return Features.Mobile;
                case Keys.Control | Keys.B: ToggleSidebar(); return true;
                case Keys.Control | Keys.D: ShowShellPage(ShellPages.Devices, null, true); return true;
                case Keys.Control | Keys.F:
                    if (activePage == null || activePage.Id == ShellPages.Watch) return false;
                    if (!activePage.FocusSearch()) topBar.Search.Focus();
                    return true;
                case Keys.F5:
                    if (activePage == null || activePage.Id == ShellPages.Watch) return false;
                    activePage.RefreshNow(true);
                    return true;
            }
            return false;
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            try
            {
                // The palette takes the keys while it is open, so no shortcut works on the window behind it.
                if (palette != null && palette.IsOpen) return PaletteKey(keyData) || base.ProcessCmdKey(ref msg, keyData);
                if (NewLayout && NewLayoutKey(keyData)) return true;
                switch (keyData)
                {
                    case Keys.F5: if (engine != null) { if (engine.Mode == Modes.Live) Begin(Settings.NewLive(), watching); else if (engine.Mode == Modes.Folder) Begin(Engine.ForFolder(engine.S.SourcePath), false); } return true;
                    case Keys.F1: About(); return true;
                    case Keys.Control | Keys.Oemcomma: OpenSettings(); return true;
                    case Keys.Control | Keys.W: ToggleWatch(); return true;
                    case Keys.Control | Keys.F: tabs.Selected = TabProgress; search.Focus(); search.SelectAll(); return true;
                    case Keys.Control | Keys.S: SaveSession(); return true;
                    case Keys.Control | Keys.O: OpenSession(); return true;
                    case Keys.Control | Keys.E: ExportHtml(); return true;
                    case Keys.Control | Keys.L: OpenItemLog(list.SelectedItem); return true;
                    case Keys.Control | Keys.M: ToggleCompact(); return true;
                    case Keys.Control | Keys.D: ShowDevicesMenu(); return true;
                    case Keys.Control | Keys.K: case Keys.Control | Keys.P: TogglePalette(); return true;
                    case Keys.Control | Keys.Tab: case Keys.Control | Keys.PageDown: if (tabs.Visible) { tabs.Cycle(true); return true; } break;
                    case Keys.Control | Keys.Shift | Keys.Tab: case Keys.Control | Keys.PageUp: if (tabs.Visible) { tabs.Cycle(false); return true; } break;
                    case Keys.Alt | Keys.Left: case Keys.BrowserBack: NavGo(false); return true;
                    case Keys.Alt | Keys.Right: case Keys.BrowserForward: NavGo(true); return true;
                    case Keys.Alt | Keys.Home: case Keys.BrowserHome: GoHome(true); return true;
                    case Keys.Escape:
                        if (search.Focused && search.Text.Length > 0) { search.Text = ""; return true; }
                        if (tlSearch.Focused && tlSearch.Text.Length > 0) { tlSearch.Text = ""; return true; }
                        break;
                }
            }
            catch (Exception ex)
            {
                Safe.Report(ex);
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        void LoadBounds()
        {
            string b = Prefs.Get("Bounds", null);
            if (b == null) return;
            string[] p = b.Split(',');
            int x, y, w, h;
            if (p.Length != 4 || !int.TryParse(p[0], out x) || !int.TryParse(p[1], out y) || !int.TryParse(p[2], out w) || !int.TryParse(p[3], out h)) return;
            Rectangle r = new Rectangle(x, y, w, h);
            foreach (Screen s in Screen.AllScreens)
            {
                if (!s.WorkingArea.IntersectsWith(r)) continue;
                StartPosition = FormStartPosition.Manual;
                Bounds = r;
                if (Prefs.Get("Maximized", "0") == "1") WindowState = FormWindowState.Maximized;
                return;
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (start.Shot == null)
            {
                Rectangle r = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
                Prefs.Set("Bounds", r.X + "," + r.Y + "," + r.Width + "," + r.Height);
                Prefs.Set("Maximized", WindowState == FormWindowState.Maximized ? "1" : "0");
            }
            pollTimer.Stop();
            clockTimer.Stop();
            historyIo.WaitSaved(3000);
            try { if (engine != null) engine.Dispose(); } catch (Exception) { }
            try { if (compact != null && !compact.IsDisposed) compact.Close(); } catch (Exception) { }
            base.OnFormClosing(e);
        }
    }

    sealed class MenuColors : ProfessionalColorTable
    {
        readonly Theme t;

        public MenuColors(Theme theme)
        {
            t = theme;
            UseSystemColors = false;
        }

        public override Color ToolStripDropDownBackground { get { return t.Card; } }
        public override Color MenuBorder { get { return t.Divider; } }
        public override Color MenuItemBorder { get { return t.Hover; } }
        public override Color MenuItemSelected { get { return t.Hover; } }
        public override Color MenuItemSelectedGradientBegin { get { return t.Hover; } }
        public override Color MenuItemSelectedGradientEnd { get { return t.Hover; } }
        public override Color ImageMarginGradientBegin { get { return t.Card; } }
        public override Color ImageMarginGradientMiddle { get { return t.Card; } }
        public override Color ImageMarginGradientEnd { get { return t.Card; } }
        public override Color SeparatorDark { get { return t.Divider; } }
        public override Color SeparatorLight { get { return t.Divider; } }
        public override Color CheckBackground { get { return t.AccentSoft; } }
        public override Color CheckSelectedBackground { get { return t.AccentSoft; } }
    }
}
