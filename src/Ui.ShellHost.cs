namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.Threading;
    using System.Windows.Forms;

    // The new layout: one window, one set of state, two chromes. The classic header is hidden and the sidebar and top
    // bar show. Nothing else moves, so the engine, watching, the Overview read, the history and the timers stay as they are.
    public sealed partial class MainForm
    {
        ViewState view;
        ShellSidebar sidebar;
        ShellTopBar topBar;
        ShellContext shellCtx;
        // The layout a policy fixes ("classic" or "new"), or null.
        string layoutPolicy;
        readonly Dictionary<string, IShellPage> shellPages = new Dictionary<string, IShellPage>();
        // Every control that fills the window as a page: the classic pages and the views of the new ones.
        readonly List<Control> inWindowPages = new List<Control>();
        // The page of the new layout that is shown, or null in the classic layout.
        IShellPage activePage;
        readonly ReportCache reportCache = new ReportCache();

        bool NewLayout { get { return view != null && view.NewLayout; } }

        // A page of the new layout that uses the Overview read is on screen, so the read goes on.
        bool SnapshotPageVisible
        {
            get { return NewLayout && activePage != null && activePage.UsesSnapshot && (activePage.View == null || activePage.View.Visible); }
        }

        // The sidebar and the top bar are made hidden, and shown only when the layout choice says new.
        void BuildShell()
        {
            view = new ViewState();
            view.Range = TimeRange.Parse(start.Range ?? Prefs.Get("TimeRange", null));
            view.Folded = start.Fold || Prefs.GetBool("SidebarFolded", false);
            try { using (LiveRegistry reg = new LiveRegistry()) layoutPolicy = LayoutChoice.FromPolicy(reg); }
            catch (Exception) { layoutPolicy = null; }
            if (!string.IsNullOrEmpty(start.Customer)) view.SetCustomer(start.Customer);
            sidebar = new ShellSidebar();
            sidebar.Visible = false;
            topBar = new ShellTopBar(view, delegate { return theme; });
            topBar.Search.Click += Safe.Wrap(delegate { OpenPalette(""); });
            topBar.Back.Click += Safe.Wrap(delegate { NavGo(false); });
            topBar.Forward.Click += Safe.Wrap(delegate { NavGo(true); });
            // Added last, so they are docked first: the sidebar on the full height, the top bar right of it.
            Controls.Add(topBar);
            Controls.Add(sidebar);
            themed.Add(sidebar);
            themed.Add(topBar);
            sidebar.Picked += delegate (string id) { Safe.Run(delegate { SidebarPicked(id); }); };
            view.RangeChanged += delegate
            {
                if (activePage != null && activePage.UsesTimeRange) Safe.Run(delegate { activePage.RangeChanged(view.Range); });
            };
            view.CustomerChanged += delegate
            {
                UpdateShellSummary();
                if (activePage != null && activePage.UsesCustomerFilter) Safe.Run(delegate { activePage.CustomerChanged(view.Customer); });
            };
            Resize += delegate { FitSidebar(); };
            shellCtx = new ShellContext();
            shellCtx.View = view;
            shellCtx.Theme = delegate { return theme; };
            shellCtx.Snapshot = delegate { return overviewSnap; };
            shellCtx.Sources = delegate { string sig; return SharedSources(out sig); };
            shellCtx.Go = delegate (string id, string state) { ShowShellPage(id, state, true); };
            shellCtx.Status = delegate (string text) { Status(text); };
            shellCtx.Problem = delegate (string key, string text) { ProblemStatus(key, text); };
            shellCtx.ReadSnapshot = delegate (bool force) { RefreshOverview(force); };
            shellCtx.Report = delegate (OverviewFilter f, Action<RangeReport> done) { ReportFor(f, done); };
            shellCtx.RangeLists = new RangeListCache();
            shellCtx.IsDemo = delegate { return overviewDemo || start.Shot != null; };
            // The offline bar of the window follows the page shown in the new layout.
            shellLayoutOn = delegate { return NewLayout; };
            shellConnection = delegate { return activePage != null ? PageConnection(activePage) : null; };
            shellRetry = delegate { return activePage != null && RetryPage(activePage); };
            string choice = LayoutChoice.Resolve(layoutPolicy, Prefs.Get(LayoutChoice.PrefKey, null), start.Layout, start.Shot != null);
            if (choice == LayoutChoice.New) ShowNewChrome(true);
        }

        // Only the chrome: the header goes, the sidebar and the top bar come. What fills the window is not touched.
        void ShowNewChrome(bool toNew)
        {
            view.NewLayout = toNew;
            AboutDialog.LayoutKeys = toNew;
            header.Visible = !toNew;
            sidebar.Visible = toNew;
            topBar.Visible = toNew;
            if (toNew) FitSidebar();
        }

        // Narrower than 1000 px, the sidebar folds by itself. Wider, it follows the saved choice.
        void FitSidebar()
        {
            if (sidebar == null || !NewLayout) return;
            sidebar.Folded = ShellFold.ShouldFold(ClientSize.Width, view.Folded, Dpi.Scale, openedNarrow);
        }

        // Ctrl+B opened the sidebar in a narrow window (this session only; the saved choice is for wide windows).
        bool openedNarrow;

        // Ctrl+B and Fold to icons work at every width: in a narrow window they open or close the folded sidebar for
        // this session, in a wide one they change the saved choice.
        void ToggleSidebar()
        {
            if (ShellFold.IsNarrow(ClientSize.Width, Dpi.Scale)) openedNarrow = !openedNarrow;
            else
            {
                view.Folded = !sidebar.Folded;
                Prefs.SetBool("SidebarFolded", view.Folded);
            }
            FitSidebar();
        }

        void SidebarPicked(string id)
        {
            if (ShellPages.Is(id)) { ShowShellPage(id, null, true); return; }
            Rectangle r = sidebar.BoundsOf(id);
            Point at = new Point(r.Right + Dpi.S(4), r.Top);
            if (id == ShellSidebar.Tools) LogViceMenu().Show(sidebar, at);
            else if (id == ShellSidebar.Help) HelpMenu().Show(sidebar, at);
            else if (id == ShellSidebar.Fold) ToggleSidebar();
        }

        // ---------- switching ----------

        // Always through BeginInvoke from a page or a settings handler, never on the stack of one.
        void SetLayoutLater(bool toNew, bool save)
        {
            try { BeginInvoke((MethodInvoker)delegate { Safe.Run(delegate { SetLayout(toNew, save); }); }); }
            catch (Exception) { }
        }

        // Switches the layout without a restart. The engine, watching, the Overview read, the history, the customer in use
        // and the timers are the same in both, so nothing is read again.
        void SetLayout(bool toNew, bool save)
        {
            if (!LayoutChoice.CanSwitch(layoutPolicy)) return;
            if (save) Prefs.Set(LayoutChoice.PrefKey, toNew ? LayoutChoice.New : LayoutChoice.Classic);
            if (toNew == NewLayout) return;
            bool wasOverview = OverviewVisible, wasList = ListVisible;
            string wasPage = activePage != null ? activePage.Id : null;
            SaveActiveState();
            SuspendLayout();
            try
            {
                DeactivateActive();
                ShowNewChrome(toNew);
                foreach (Control c in inWindowPages) if (c != listPage || !wasList) c.Visible = false;
            }
            finally { ResumeLayout(true); }
            if (toNew)
            {
                if (wasOverview) GoHome(false);
                else if (wasList) SyncShell();
                else ShowShellPage(ShellPages.Watch, null, false);
            }
            else
            {
                nav.RemoveKind(NavEntry.Page);
                if (wasPage == ShellPages.Watch) { RestoreDeviceView(); UpdateNav(); }
                else if (wasList) UpdateNav();
                else GoHome(wasPage != ShellPages.Overview);
            }
            ApplyShellTheme();
            UpdateOfflineBar();
            if (shownSummary != null && statusLeft.Text == shownSummary) ShowSummary();
            Invalidate(true);
        }

        void ApplyShellTheme()
        {
            sidebar.ApplyTheme(theme);
            topBar.ApplyTheme(theme);
        }

        // ---------- places ----------

        // The page of the new layout that the window shows now. The classic list page marks Devices, and the device view Watch.
        string ShellPlace()
        {
            if (activePage != null) return activePage.Id;
            if (ListVisible) return ShellPages.Devices;
            return ShellPages.Watch;
        }

        IShellPage PageFor(string id)
        {
            IShellPage p;
            if (shellPages.TryGetValue(id, out p)) return p;
            switch (id)
            {
                case ShellPages.Overview: p = MakeOverviewPage(); break;
                case ShellPages.Watch: p = MakeWatchPage(); break;
                case ShellPages.Devices: p = MakeDevicesPage(); break;
                case ShellPages.Customers: p = MakeCustomersPage(); break;
                case ShellPages.Reports: p = MakeReportsPage(); break;
                case ShellPages.Settings: p = MakeSettingsPage(); break;
                case ShellPages.Mobile: p = MakeMobilePage(); break;
                default: return null;
            }
            if (p == null) return null;
            shellPages[id] = p;
            themed.Add(p);
            Control v = p.View;
            if (v != null)
            {
                v.Visible = false;
                Controls.Add(v);
                Controls.SetChildIndex(v, 0);
                inWindowPages.Add(v);
            }
            Control h = p.Head;
            if (h != null)
            {
                h.Dock = DockStyle.Top;
                h.Visible = false;
                Controls.Add(h);
                // Docked after the top bar and before the classic header.
                Controls.SetChildIndex(h, Controls.GetChildIndex(header) + 1);
            }
            IShellPage page = p;
            p.StateChanged += delegate { if (page == activePage) SaveActiveState(); };
            p.ApplyTheme(theme);
            return p;
        }

        void SaveActiveState()
        {
            NavEntry e = nav.Current;
            if (activePage == null || e == null || e.Kind != NavEntry.Page || e.PageId != activePage.Id) return;
            try { e.State = activePage.SaveState(); }
            catch (Exception) { }
        }

        void DeactivateActive()
        {
            IShellPage p = activePage;
            if (p == null) return;
            activePage = null;
            try { p.Deactivate(); }
            catch (Exception ex) { Safe.Report(ex); }
            if (p.Head != null) p.Head.Visible = false;
        }

        // Shows a page of the new layout. record: Back goes here. In the classic layout every page is the Overview or the device.
        void ShowShellPage(string id, string state, bool record)
        {
            if (!ShellPages.Is(id)) return;
            if (!NewLayout)
            {
                if (id == ShellPages.Watch) RestoreDeviceView();
                else GoHome(record);
                return;
            }
            IShellPage p = PageFor(id);
            if (p == null) return;
            SaveActiveState();
            DeactivateActive();
            activePage = p;
            if (p.Head != null) p.Head.Visible = true;
            if (id == ShellPages.Watch) ShowWatchPage(p);
            else ShowPage(p.View, p.Title);
            Safe.Run(delegate { p.Activate(shellCtx, state); });
            if (record && !navigating) RecordPage(p);
            UpdateNav();
            UpdateOfflineBar();
            if (p.UsesSnapshot)
            {
                if (!overviewDemo && DateTime.UtcNow - overviewReadUtc > OverviewStale) RefreshOverview(false);
                else if (overviewSnap != null) Safe.Run(delegate { p.SnapshotChanged(); });
            }
        }

        bool WatchPageShown
        {
            get { return NewLayout && activePage != null && activePage.Id == ShellPages.Watch; }
        }

        // Watch in the new layout: its own view in place of the classic chips, rail, tabs and banner. Watching goes on
        // (or starts again when a page paused it), and the classic views come back when the classic layout does.
        void ShowWatchPage(IShellPage p)
        {
            if (welcome != null) welcome.Visible = false;
            HideClassicDeviceControls();
            Control v = p.View;
            foreach (Control c in inWindowPages) if (c != v) c.Visible = false;
            if (v != null)
            {
                v.Visible = true;
                v.BringToFront();
            }
            deviceViewHidden = true;
            if (pausedForPage && engine != null) SetWatching(true);
            pausedForPage = false;
            if (engine != null) Bind();
            Invalidate(true);
        }

        // The classic controls of the device view, hidden under the new Watch.
        void HideClassicDeviceControls()
        {
            foreach (Control c in new Control[] { chips, rail, tabs, banner }) c.Visible = false;
            // The content panel is shown by Watch itself when it hosts a classic view.
            if (content.Parent == this) content.Visible = false;
            if (setupBar != null) setupBar.Visible = false;
        }

        // ---------- offline ----------

        ReadStatus combined, combinedOwn, combinedSnap;

        // The page's own status, with the Overview read's when the page shows the snapshot. Watch: the watched device.
        ReadStatus PageConnection(IShellPage p)
        {
            if (p.Id == ShellPages.Watch) return engine != null && engine.IsRemote && !demoOpen ? watchStatus : null;
            ReadStatus own = null;
            try { own = p.Connection; }
            catch (Exception) { }
            ReadStatus snap = p.UsesSnapshot && overviewLoader != null && !overviewDemo ? overviewLoader.All : null;
            if (snap == null || own == null) return own ?? snap;
            if (combined == null || combinedOwn != own || combinedSnap != snap)
            {
                combined = ReadStatus.Combine("", new ReadStatus[] { own, snap });
                combinedOwn = own;
                combinedSnap = snap;
            }
            return combined;
        }

        // Retry on the offline bar, or the network is back: the page reads again, and so does the Overview read it uses.
        bool RetryPage(IShellPage p)
        {
            if (p.Id == ShellPages.Watch)
            {
                if (engine == null || !engine.IsRemote || demoOpen || !watchStatus.Offline || busy) return false;
                watchStatus.Begin();
                RunPoll(engine, false);
                p.RefreshNow(true);
                return true;
            }
            p.RefreshNow(true);
            if (p.UsesSnapshot && overviewLoader != null && !overviewDemo && overviewLoader.All.Offline && !overviewLoading) RefreshOverview(true);
            return true;
        }

        // ---------- sources ----------

        readonly SourceCache sourceCache = new SourceCache();

        // The customers' sources, the same objects for as long as the customers and their places do not change, so a
        // page that reads past the snapshot does not connect again on each read.
        List<IOverviewSource> SharedSources(out string sig)
        {
            List<IOverviewSource> fresh = OverviewSources(out sig);
            return sourceCache.Get(fresh, sig);
        }

        void RecordPage(IShellPage p)
        {
            if (p.Id == ShellPages.Overview) nav.Visit(NavEntry.ForOverview());
            else if (p.Id == ShellPages.Watch)
            {
                NavEntry c = nav.Current;
                if (engine != null && (c == null || c.Kind != NavEntry.Device || !c.IsShowing(engine)))
                {
                    NavEntry n = NavEntry.ForDevice(TargetOf(engine), engine.S.Computer);
                    n.Shows(engine);
                    nav.Visit(n);
                }
            }
            else nav.Visit(NavEntry.ForPage(p.Id, p.Title, p.SaveState()));
        }

        // After the sidebar, the top bar and Back and Forward follow what is shown.
        void SyncShell()
        {
            if (sidebar == null || !NewLayout) return;
            sidebar.Selected = ShellPlace();
            sidebar.WatchSub = engine != null && engine.Mode != Modes.Live && !string.IsNullOrEmpty(engine.S.Computer) ? engine.S.Computer : "";
            topBar.Back.Enabled = nav.CanBack;
            topBar.Forward.Enabled = nav.CanForward;
            IShellPage p = activePage;
            bool range = p != null && p.UsesTimeRange, customer = p != null && p.UsesCustomerFilter;
            string place = ShellPlace();
            string why = place == ShellPages.Settings ? "Settings do not use the " : "This page shows one device, so it has no ";
            if (place == ShellPages.Devices && p == null) why = "This list is not filtered by the ";
            topBar.SetUses(range, customer, why + "time range", why + "customer filter");
            UpdateShellSummary();
        }

        // "6 deploying" and "3 need attention", for the customer of the filter.
        void UpdateShellSummary()
        {
            if (topBar == null || !NewLayout) return;
            string a = "", b = "";
            OverviewSnapshot snap = overviewSnap;
            if (snap != null)
            {
                try
                {
                    OverviewData d = OverviewModel.Build(snap, view.Filter(null), DateTime.UtcNow, DateTime.Today.ToUniversalTime(), extraTiles);
                    int level;
                    ShellSummary.Texts(d.Now.Count, OverviewRange.AttentionCount(d, out level), out a, out b);
                }
                catch (Exception) { }
            }
            topBar.SetSummary(a, b);
            shellStatus = ShellSummary.StatusLine(a, b);
            if (statusLeft.Text == shownSummary || (shownSummary == null && ShellStatusShown)) ShowSummary();
        }

        // The read problems in the status line, per place, so a later good read can take its own line away.
        readonly Dictionary<string, string> shownProblems = new Dictionary<string, string>();

        // text: what could not be read, said in the status line. null: the place was read; if its problem is still
        // the line, the summary comes back.
        // The names problem (Graph asked to wait, read again later) gives way to every other problem, which needs the user.
        const string NamesProblemKey = "names";

        void ProblemStatus(string key, string text)
        {
            string old;
            shownProblems.TryGetValue(key, out old);
            if (text != null)
            {
                shownProblems[key] = ShownPath.InText(text);
                if (key == NamesProblemKey)
                {
                    foreach (KeyValuePair<string, string> kv in shownProblems)
                        if (kv.Key != NamesProblemKey && statusLeft.Text == kv.Value) return;
                }
                Status(text);
                return;
            }
            shownProblems.Remove(key);
            if (old != null && statusLeft.Text == old)
            {
                // What was waiting behind it comes back before the summary.
                string names;
                if (key != NamesProblemKey && shownProblems.TryGetValue(NamesProblemKey, out names)) Status(names);
                else ShowSummary();
            }
        }

        // The status line text of a new layout page that is not Watch: the same numbers as the top bar.
        string shellStatus = "";

        bool ShellStatusShown
        {
            get { return NewLayout && activePage != null && activePage.Id != ShellPages.Watch; }
        }

        // A new read of the snapshot: the page that uses it, and the summary.
        void NotifySnapshot()
        {
            if (!NewLayout) return;
            UpdateShellSummary();
            IShellPage p = activePage;
            // The new Overview says when it was read and how many could not be; a sign-in or permission problem goes
            // to the status line, as on the classic Overview (a lost connection is the offline line instead).
            IShellPage ov;
            V3OverviewPage v3 = shellPages.TryGetValue(ShellPages.Overview, out ov) ? ov as V3OverviewPage : null;
            if (v3 != null && !overviewDemo) v3.StatusText = SnapshotStatusText();
            OverviewSnapshot snap = overviewSnap;
            if (snap != null && !overviewDemo) ProblemStatus("overview", snap.Problems.Count > 0 && SnapshotPageVisible ? SnapshotProblemsText(snap) : null);
            if (p != null && p.UsesSnapshot) Safe.Run(delegate { p.SnapshotChanged(); });
        }

        // ---------- the report cache ----------

        // One RangeReport per range, customer, side and snapshot, shared by the pages. Built off the UI thread.
        void ReportFor(OverviewFilter f, Action<RangeReport> done)
        {
            OverviewSnapshot snap = overviewSnap;
            TimeRange r = view.Range;
            DateTime now = DateTime.UtcNow;
            string key = ReportCache.Key(r, f, snap != null ? snap.ReadUtc : DateTime.MinValue, DateTime.Today);
            RangeReport hit;
            if (reportCache.TryGet(key, out hit)) { if (done != null) done(hit); return; }
            if (!reportCache.Wait(key, done)) return;
            string sig;
            List<IOverviewSource> sources = SharedSources(out sig);
            // History records also give the span before (the deltas), so they are read for every range but in a demo.
            bool history = !overviewDemo && start.Shot == null;
            OverviewFilter copy = new OverviewFilter();
            copy.Customer = f != null ? f.Customer : null;
            copy.Side = f != null ? f.Side : DeviceSides.Both;
            ThreadPool.QueueUserWorkItem(delegate
            {
                RangeReport rep;
                try { rep = RangeReport.Build(snap, sources, copy, r, now, history); }
                catch (Exception)
                {
                    rep = new RangeReport();
                    rep.Range = r;
                    rep.FromUtc = r.FromUtc(now);
                    rep.ToUtc = now;
                    rep.Now = CustomerReportBatch.Count(new List<BatchRow>());
                }
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        Safe.Run(delegate { foreach (Action<RangeReport> cb in reportCache.Finish(key, rep)) cb(rep); });
                    });
                }
                catch (Exception) { }
            });
        }

        // ---------- screenshots ----------

        // --layout new --page overview|watch|devices|customers|reports|settings: the window itself, with made-up data.
        void ShotShell()
        {
            DateTime now = DateTime.UtcNow;
            overviewDemo = true;
            // --select empty: a PC with nothing set up and no device, to check the empty states of the pages.
            bool empty = start.Select == "empty";
            if (start.Page != ShellPages.Watch)
            {
                recentStore = empty ? new RecentStore(null) : OverviewDemo.Recent(now);
                shotFacts = new SideFacts();
                if (!empty) shotFacts.Storage = shotFacts.Customers = shotFacts.SccmServer = true;
                overviewSnap = new OverviewLoader(empty ? null : OverviewDemo.Sources(now)).Read(now, true);
                if (start.Select == OverviewDemo.NotReachedSelect) OverviewDemo.MarkNotReached(overviewSnap, now);
                overviewReadUtc = now;
            }
            if (!NewLayout) SetLayout(true, false);
            ShowShellPage(start.Page, null, true);
            IShellPage p = activePage;
            if (p != null)
            {
                ShotRequest r = new ShotRequest();
                // Mobile: --pick names the phone and --select a state of the page or of that phone; both come as "pick|state".
                r.Select = start.Page == ShellPages.Mobile && start.Pick != null ? (start.Select != null ? start.Pick + "|" + start.Select : start.Pick) : start.Select;
                r.Tab = start.Tab;
                r.Offline = start.Offline;
                r.Rows = start.Rows;
                r.ShowSkipped = start.ShowSkipped;
                r.Groups = start.Groups;
                r.TopFolded = start.TopFolded;
                r.DetailsFolded = start.DetailsFolded;
                p.Shot(r);
            }
            ActiveControl = null;
        }
    }
}
