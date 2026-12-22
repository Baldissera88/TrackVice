namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.Windows.Forms;

    // The body of Watch in the new layout: the head card, the phase cards, and under them the items on the left and what
    // happened and what to do on the right. The other views (Timeline, Gantt, Findings, Session) are the classic ones,
    // shown in the same place.
    public sealed class V3WatchView : Panel, IThemed
    {
        public readonly V3WatchTop TopBar = new V3WatchTop();
        public readonly V3Frame Frame = new V3Frame();
        public readonly V3WatchTabs Tabs = new V3WatchTabs();
        public readonly V3ItemList List = new V3ItemList();
        public readonly V3ItemDetails Details = new V3ItemDetails();
        public readonly Panel ClassicHost = new Panel();
        readonly Panel area = new Panel();
        Theme theme = Theme.Light();

        public V3WatchView()
        {
            AutoScroll = true;
            DoubleBuffered = true;
            AccessibleName = "Watch";
            ThemedScroll.Attach(this, delegate { return theme; });
            area.Dock = DockStyle.Fill;
            ClassicHost.Dock = DockStyle.Fill;
            ClassicHost.Visible = false;
            List.Dock = DockStyle.Fill;
            area.Controls.Add(List);
            area.Controls.Add(ClassicHost);
            Tabs.Dock = DockStyle.Top;
            Frame.Controls.Add(area);
            Frame.Controls.Add(Tabs);
            Frame.Padding = new Padding(1);
            Controls.Add(TopBar);
            Controls.Add(Frame);
            Controls.Add(Details);
            Resize += delegate { Lay(); };
            Tabs.SelectedChanged += delegate { Lay(); };
        }

        public bool ItemsShown { get { return Tabs.Selected == 0; } }

        public void Lay()
        {
            int pad = Dpi.S(24);
            int avail = ClientSize.Width;
            int w = Math.Max(Dpi.S(320), Math.Min(Dpi.S(1600), avail - pad * 2));
            int gap = Dpi.S(16);
            int x = Math.Max(pad, (avail - w) / 2);
            int y = pad;
            // The page itself scrolls in a small window: the controls are placed where it is scrolled to.
            int off = AutoScrollPosition.Y;
            SuspendLayout();
            int th = TopBar.Measure(w);
            TopBar.SetBounds(x, y + off, w, th);
            y += th + gap;
            bool items = ItemsShown;
            Details.Visible = items;
            int view = Math.Max(Dpi.S(320), ClientSize.Height - y - pad);
            bool two = w >= Dpi.S(900);
            int total;
            if (!items)
            {
                Frame.SetBounds(x, y + off, w, view);
                total = y + view + pad;
            }
            else if (two)
            {
                int right = Details.Folded ? V3ItemDetails.FoldedWidth : 0;
                int left = right > 0 ? w - right - gap : (w - gap) * 58 / 100;
                Frame.SetBounds(x, y + off, left, view);
                Details.SetBounds(x + left + gap, y + off, w - left - gap, Details.Folded ? view : Math.Min(view, Math.Max(Dpi.S(200), Details.Measure(w - left - gap))));
                total = y + view + pad;
            }
            else
            {
                int lh = Dpi.S(380);
                Frame.SetBounds(x, y + off, w, lh);
                y += lh + gap;
                int dh = Details.Measure(w);
                Details.SetBounds(x, y + off, w, dh);
                total = y + dh + pad;
            }
            AutoScrollMinSize = new Size(0, total);
            ResumeLayout(true);
        }

        public void ApplyTheme(Theme t)
        {
            theme = t;
            BackColor = t.Bg;
            TopBar.ApplyTheme(t);
            Frame.Th = t;
            Frame.BackColor = t.Card;
            Tabs.ApplyTheme(t);
            List.ApplyTheme(t);
            Details.ApplyTheme(t);
            area.BackColor = t.Card;
            ClassicHost.BackColor = t.Bg;
            Invalidate(true);
        }
    }

    // Watch in the new layout: the head with the crumb, the facts and Watch or Pause, then the card, the phases, the
    // items and their details. It reads the same engine and session as the classic device view, which stays as it is.
    public sealed class V3WatchPage : ShellPage
    {
        // What the window gives the page. The page reads nothing from a device itself.
        public Func<V3WatchState> Source;
        public Action ToggleWatch, CopyTicket, ShareLive, CollectDiagnostics, OpenIntune;
        public Action<Control> ShowToolsMenu;
        public Action<string> SelectItem, OpenItemLog, CopyText;
        public Func<string> SelectedItem;
        public Func<int> GetTab;
        public Action<int> SetTab;
        // Subscribes (true) or unsubscribes (false) the handler to the classic view tabs.
        public Action<bool, EventHandler> TabEvents;
        // The classic views (Timeline, Gantt, Findings, Session), and the call that gives them back to the window.
        public Func<Control> Classic;
        public Action RestoreClassic;

        readonly V3WatchHead head = new V3WatchHead();
        readonly V3WatchView view = new V3WatchView();
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        readonly EventHandler tabHandler;
        string lastSig, selectedKey, wantItem;
        bool active, hosted;
        int wantTab = -1;
        V3WatchState last;
        // A picture with --groups auto ignores what is remembered.
        bool ignoreFolds, autoOpening;
        // The row was chosen by the user: a refresh keeps it, also when its group is folded.
        bool userPicked;
        // The groups of the list as built last, and the device whose remembered folds the list holds.
        List<WatchGroup> groups = new List<WatchGroup>();
        string foldsFor;
        // The step of a task sequence that was chosen for the person because it runs: the chosen row follows the step that
        // runs while it still stands there.
        string followed;
        TsView tsView;
        readonly Dictionary<int, V3ItemList.Entry> lineBefore = new Dictionary<int, V3ItemList.Entry>();

        static WatchPrefs Prefs
        {
            get { return WatchPrefs.Current ?? (WatchPrefs.Current = new WatchPrefs(new MemorySettingStore())); }
        }

        public V3WatchPage()
        {
            AccessibleName = "Watch";
            tabHandler = Safe.Wrap(delegate { ExternalTabChanged(); });
            view.Dock = DockStyle.Fill;
            Controls.Add(view);
            timer.Interval = 1000;
            timer.Tick += Safe.Wrap(delegate { Refresh(false); });
            head.WatchClicked += Safe.Wrap(delegate { if (ToggleWatch != null) ToggleWatch(); Refresh(true); });
            view.TopBar.bTicket.Click += Safe.Wrap(delegate { if (CopyTicket != null) CopyTicket(); });
            view.TopBar.bShare.Click += Safe.Wrap(delegate { if (ShareLive != null) ShareLive(); });
            view.TopBar.bDiag.Click += Safe.Wrap(delegate { if (CollectDiagnostics != null) CollectDiagnostics(); });
            view.TopBar.bLogs.Click += Safe.Wrap(delegate { if (ShowToolsMenu != null) ShowToolsMenu(view.TopBar.bLogs); });
            view.Tabs.SelectedChanged += Safe.Wrap(delegate { if (SetTab != null) SetTab(view.Tabs.Selected); ShowTab(); });
            view.TopBar.PhaseClicked += delegate (string key) { Safe.Run(delegate { JumpToPhase(key); }); };
            view.TopBar.FoldToggled += delegate { Safe.Run(delegate { Prefs.TopFolded = !Prefs.TopFolded; view.TopBar.Folded = Prefs.TopFolded; view.Lay(); }); };
            view.Details.FoldToggled += delegate { Safe.Run(delegate { Prefs.DetailsFolded = !Prefs.DetailsFolded; view.Details.Folded = Prefs.DetailsFolded; view.Lay(); }); };
            view.List.FoldsChanged += delegate { Safe.Run(delegate { if (!autoOpening && last != null && last.Computer != null) Prefs.SetFolds(last.Computer, view.List.Chosen); }); };
            view.Tabs.RowsChanged += delegate (bool compact) { Safe.Run(delegate { Prefs.Compact = compact; view.List.Compact = compact; view.Tabs.Compact = compact; view.Lay(); }); };
            view.Tabs.ExpandAllClicked += delegate { Safe.Run(delegate { view.List.ExpandAll(); }); };
            view.Tabs.CollapseAllClicked += delegate { Safe.Run(delegate { view.List.CollapseAll(); }); };
            view.List.SelectionChanged += delegate (string key) { Safe.Run(delegate { Picked(key); }); };
            view.List.LinkClicked += delegate { Safe.Run(delegate { Prefs.ShowSkipped = !Prefs.ShowSkipped; lastSig = null; Refresh(true); }); };
            view.Details.bCopy.Click += Safe.Wrap(delegate
            {
                WatchHead.Explain e = view.Details.Info;
                if (e == null || CopyText == null) return;
                CopyText(e.Title + "\r\n" + (string.IsNullOrEmpty(e.Where) ? "" : e.Where + "\r\n") + FactsText() + (string.IsNullOrEmpty(e.What) ? "" : "What happened: " + e.What + "\r\n") + (string.IsNullOrEmpty(e.Todo) ? "" : "What to do: " + e.Todo));
            });
            view.Details.bIntune.Click += Safe.Wrap(delegate { if (OpenIntune != null) OpenIntune(); });
            view.Details.bLog.Click += Safe.Wrap(delegate { if (OpenItemLog != null && selectedKey != null) OpenItemLog(selectedKey); });
        }

        // The facts of the panel as "Label: value" lines, each ending a line; "" without facts.
        string FactsText()
        {
            string t = view.Details.Facts != null ? ItemFacts.AsText(view.Details.Facts) : "";
            if (string.IsNullOrEmpty(t)) return "";
            return t.EndsWith("\n", StringComparison.Ordinal) ? t : t + "\r\n";
        }

        public override string Id { get { return ShellPages.Watch; } }
        public override string Title { get { return "Watch"; } }
        public override Control Head { get { return head; } }
        public override bool UsesTimeRange { get { return false; } }
        public override bool UsesCustomerFilter { get { return false; } }

        // ---------- lifecycle ----------

        public override void Activate(ShellContext ctx, string state)
        {
            base.Activate(ctx, state);
            active = true;
            Parse(state);
            if (TabEvents != null) TabEvents(true, tabHandler);
            timer.Start();
            lastSig = null;
            Refresh(true);
            if (wantTab >= 0 && SetTab != null) { SetTab(wantTab); view.Tabs.Follow(wantTab); }
            ExternalTabChanged();
        }

        public override void Deactivate()
        {
            active = false;
            timer.Stop();
            if (TabEvents != null) TabEvents(false, tabHandler);
            GiveBack();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                timer.Stop();
                timer.Dispose();
                GiveBack();
            }
            base.Dispose(disposing);
        }

        // The classic views go back to the window, so the classic layout has them.
        void GiveBack()
        {
            if (!hosted) return;
            hosted = false;
            Control c = Classic != null ? Classic() : null;
            if (c != null && c.Parent == view.ClassicHost) view.ClassicHost.Controls.Remove(c);
            if (RestoreClassic != null) RestoreClassic();
        }

        public override void RefreshNow(bool force) { if (active) Refresh(true); }

        public override string SaveState()
        {
            return "tab=" + view.Tabs.Selected + (selectedKey != null ? ";item=" + selectedKey : "");
        }

        void Parse(string state)
        {
            wantTab = -1;
            wantItem = null;
            if (string.IsNullOrEmpty(state)) return;
            foreach (string part in state.Split(';'))
            {
                int eq = part.IndexOf('=');
                if (eq < 0) continue;
                string k = part.Substring(0, eq), v = part.Substring(eq + 1);
                int n;
                if (k == "tab" && int.TryParse(v, out n) && n >= 0 && n <= 4) wantTab = n;
                else if (k == "item" && v.Length > 0) wantItem = v;
            }
        }

        // ---------- reading ----------

        void Refresh(bool force)
        {
            V3WatchState w = Source != null ? Source() : null;
            last = w;
            DateTime now = DateTime.UtcNow;
            head.Set(w, now);
            string sig = WatchHead.Signature(w);
            bool running = w != null && w.S != null && w.S.CountActive > 0;
            if (!force && sig == lastSig && !running) return;
            lastSig = sig;
            Build(w);
        }

        void Build(V3WatchState w)
        {
            view.TopBar.Set(w);
            view.TopBar.Folded = Prefs.TopFolded;
            view.Details.Folded = Prefs.DetailsFolded;
            view.List.Compact = view.Tabs.Compact = Prefs.Compact;
            if (w == null || w.S == null)
            {
                view.List.EmptyText = "Nothing to show yet.";
                view.List.SetEntries(null, null);
                view.Tabs.SetTexts("Items", "Timeline", "Gantt", "Findings", "Session");
                view.Details.Set(null, false, false);
                view.Lay();
                return;
            }
            Session s = w.S;
            DateTime clock = w.NowUtc;
            // The remembered folds are read once per device: what the user does after that lives in the list.
            // A device without a name has no remembered folds, and does not keep those of the device shown before it.
            string foldsOf = WatchPrefs.FoldsKey(w.Computer);
            if (!ignoreFolds && !string.Equals(foldsFor, foldsOf, StringComparison.Ordinal))
            {
                view.List.SetChosen(foldsOf.Length > 0 ? Prefs.Folds(foldsOf) : null);
                foldsFor = foldsOf;
            }
            // A task sequence is one list in its own order, with its skipped steps behind a line unless they were asked for.
            bool showSkipped = Prefs.ShowSkipped;
            groups = WatchGroups.Build(s, clock, showSkipped);
            tsView = TsWatch.Of(s, clock);
            TsView ts = tsView;
            AppLayout layout = AppPlace.Of(s, clock);
            List<V3ItemList.Entry> entries = new List<V3ItemList.Entry>();
            Item firstFailed = null, firstActive = null, first = null;
            Dictionary<string, bool> inOpen = new Dictionary<string, bool>();
            Dictionary<string, bool> rowKeys = new Dictionary<string, bool>();
            foreach (WatchGroup g in groups)
            {
                V3ItemList.Entry h = new V3ItemList.Entry();
                h.Phase = g.Name;
                h.PhaseKey = g.PhaseKey;
                h.PhaseLine = g.Line;
                h.Group = g;
                h.GroupKey = g.Key;
                entries.Add(h);
                bool visible = WatchGroups.IsOpen(g, view.List.Chosen);
                List<Item> shown = new List<Item>();
                if (g.Rows == null) shown.AddRange(g.Items);
                else
                {
                    foreach (TsRow tr in g.Rows)
                    {
                        if (tr.Kind == TsRow.Step) { shown.Add(tr.Item); continue; }
                        // The name of a nested group, or the line of the hidden skipped steps: it stands before the next item.
                        V3ItemList.Entry ln = new V3ItemList.Entry();
                        ln.Phase = g.Name;
                        ln.GroupKey = g.Key;
                        ln.LineText = tr.Text;
                        ln.LinkText = tr.Kind == TsRow.Hidden ? TsWatch.ShowSkipped : null;
                        ln.Indent = tr.Indent;
                        lineBefore[shown.Count] = ln;
                    }
                }
                for (int n = 0; n <= shown.Count; n++)
                {
                    V3ItemList.Entry before;
                    if (lineBefore.TryGetValue(n, out before)) entries.Add(before);
                    if (n == shown.Count) break;
                    Item i = shown[n];
                    V3ItemList.Entry en = new V3ItemList.Entry();
                    en.Phase = g.Name;
                    en.PhaseKey = g.Ts ? g.PhaseKey : i.PhaseKey;
                    en.GroupKey = g.Key;
                    if (g.Ts) en.Row = TsWatch.Row(ts, i, clock, layout);
                    else
                    {
                        en.Row = WatchHead.Row(i, clock, layout);
                        en.Row.Sub = RowSub(s, i, en.Row);
                    }
                    if (layout.Available.Contains(i)) en.Row.Sub = ExpectedApps.KindText(i) + " \u00b7 available in Company Portal";
                    entries.Add(en);
                    rowKeys[i.Key] = true;
                    if (!visible) continue;
                    if (first == null) first = i;
                    if (firstFailed == null && i.State == State.Failed) firstFailed = i;
                    if (firstActive == null && States.IsActive(i.State)) firstActive = i;
                    inOpen[i.Key] = true;
                }
                lineBefore.Clear();
            }
            if (showSkipped && ts.Is && ts.SkippedSteps > 0)
            {
                // At the end of the list: the way back.
                V3ItemList.Entry ln = new V3ItemList.Entry();
                ln.LineText = TsWatch.ShownText;
                ln.LinkText = TsWatch.HideSkipped;
                entries.Add(ln);
            }
            // The step that runs now (or probably does) is the row to look at: it is chosen, and the choice follows it from
            // step to step until the user picks a row.
            string curKey = ts.Is && ts.Current != null && inOpen.ContainsKey(ts.Current.Key) ? ts.Current.Key : null;
            // Never from under a person who reads another row, moved the keys to a header, or scrolled the row out of sight.
            bool wasInSight = view.List.InSight(selectedKey), hadRow = selectedKey != null;
            bool follow = TsWatch.Follows(userPicked, wantItem != null, selectedKey, followed, curKey, view.List.KeysOnRow, wasInSight);
            string want = wantItem;
            bool wantFixed = want != null;
            wantItem = null;
            if (want == null) want = selectedKey;
            if (want == null && SelectedItem != null) want = SelectedItem();
            if (follow) want = curKey;
            // A row that is not in the list (a hidden skipped step, the item that stands for the whole task sequence) cannot be chosen.
            if (want != null && !rowKeys.ContainsKey(want)) want = null;
            // A choice nobody asked for must sit in a group that is open: the details never show a hidden row.
            bool kept = userPicked && want != null && want == selectedKey && s.Find(want) != null;
            if (!kept) userPicked = false;
            if (want != null && !wantFixed && !kept && !inOpen.ContainsKey(want) && s.Find(want) != null && first != null) want = null;
            if (want == null || s.Find(want) == null) want = firstFailed != null ? firstFailed.Key : curKey != null ? curKey : firstActive != null ? firstActive.Key : first != null ? first.Key : null;
            view.List.EmptyText = s.Items.Count == 0 ? "Items show up here as soon as a deployment starts." : ts.Is ? "The task sequence has started. Its steps show here as they report." : "No items.";
            // The row that was chosen for the person because it runs is the one to follow from.
            if (!userPicked && !wantFixed && want != null && want == curKey) followed = want;
            else if (want != followed) followed = null;
            bool changed = want != selectedKey;
            view.List.SetEntries(entries, want);
            // Every group is folded and nothing asked for a row: the last group opens, so the details show a row that is in sight.
            if (want == null && groups.Count > 0)
            {
                WatchGroup lastGroup = groups[groups.Count - 1];
                Item firstRow = null;
                foreach (Item i in lastGroup.Items) if (rowKeys.ContainsKey(i.Key)) { firstRow = i; break; }
                if (firstRow != null)
                {
                    want = firstRow.Key;
                    autoOpening = true;
                    try { view.List.OpenGroup(lastGroup.Key, false); }
                    finally { autoOpening = false; }
                    view.List.SetEntries(entries, want);
                }
            }
            selectedKey = want;
            if (want != null) view.List.Select(want, false);
            view.TopBar.SelectedPhase = want != null ? view.List.PhaseOf(want) : null;
            view.Tabs.SetTexts(WatchSummary.ListTab(s, clock), "Timeline " + s.Events.Count, "Gantt", "Findings " + s.Findings.Count, "Session");
            ShowDetails(w);
            view.Lay();
            if (changed && TsWatch.MayScroll(ts.Is, wantFixed, hadRow, wasInSight)) view.List.ScrollToSelected();
        }

        // The line under the name: the ESP step Apps says what it waits for, and "finished: success" is left out of Done rows.
        static string RowSub(Session s, Item i, WatchHead.ItemRow row)
        {
            if (AppGroups.IsAppsStep(i) && !States.IsComplete(i.State))
            {
                Phase p = s.Phases.Find(delegate (Phase x) { return x.Key == i.PhaseKey; });
                string t = AppGroups.StepText(p, i);
                if (t != null) return "ESP \u00b7 " + t;
            }
            return WatchGroups.RowLine(row.Sub, row.Chip);
        }

        // A click on a phase of the strip: its group opens and shows, and its first failed or first item is chosen.
        void JumpToPhase(string phaseKey)
        {
            view.Tabs.Selected = 0;
            string target = WatchGroups.TargetOfPhase(groups, phaseKey);
            if (target != null) view.List.SelectGroup(target);
            view.List.FocusList();
        }

        void ShowDetails(V3WatchState w)
        {
            if (w == null || w.S == null || selectedKey == null) { view.Details.Set(null, false, false); return; }
            Item i = w.S.Find(selectedKey);
            if (i == null) { view.Details.Set(null, false, false); return; }
            WatchHead.Explain e = WatchHead.Of(w.S, i, w.NowUtc);
            // A step of a task sequence: why it is "probably" the one that runs, and how long it took when only its end is known.
            string more = TsWatch.Explain(tsView, i, w.NowUtc, e.What);
            if (more != null) e.What = more;
            view.Details.Set(e, ItemFacts.Of(w.S, i, w.NowUtc, w.Mode), w.IntuneKnown, i.LogFile != null);
        }

        void Picked(string key)
        {
            selectedKey = key;
            userPicked = key != null;
            if (SelectItem != null) SelectItem(key);
            view.TopBar.SelectedPhase = view.List.PhaseOf(key);
            ShowDetails(last);
            view.Lay();
            RaiseStateChanged();
        }

        // ---------- the views ----------

        // A classic view changed the tab (a finding or an event went to its item, for example): this page follows.
        void ExternalTabChanged()
        {
            int t = GetTab != null ? GetTab() : 0;
            view.Tabs.Follow(t);
            if (t == 0 && SelectedItem != null)
            {
                string k = SelectedItem();
                if (k != null && k != selectedKey) { selectedKey = k; userPicked = true; view.List.Select(k, true); view.TopBar.SelectedPhase = view.List.PhaseOf(k); ShowDetails(last); }
            }
            ShowTab();
            RaiseStateChanged();
        }

        // The items are shown by this page; any other view is the classic one, in the same place.
        void ShowTab()
        {
            bool items = view.Tabs.Selected == 0;
            Control c = Classic != null ? Classic() : null;
            if (!items && c != null)
            {
                if (c.Parent != view.ClassicHost) view.ClassicHost.Controls.Add(c);
                hosted = true;
                c.Dock = DockStyle.Fill;
                c.Visible = true;
                view.ClassicHost.Visible = true;
                view.List.Visible = false;
            }
            else
            {
                view.ClassicHost.Visible = false;
                if (c != null && c.Parent == view.ClassicHost) c.Visible = false;
                view.List.Visible = true;
            }
            view.Lay();
        }

        // ---------- look and pictures ----------

        public override void ApplyTheme(Theme t)
        {
            base.ApplyTheme(t);
            head.ApplyTheme(t);
            view.ApplyTheme(t);
        }

        public override bool HandleKey(Keys keyData) { return false; }

        // Made-up data comes from the window: Source reads the demo device the picture was asked for.
        public override void Shot(ShotRequest r)
        {
            active = true;
            Prefs.ReadOnly = true;
            if (r != null)
            {
                if (r.Rows == "compact" || r.Rows == "comfortable") Prefs.Compact = r.Rows == "compact";
                if (r.ShowSkipped) Prefs.ShowSkipped = true;
                if (r.TopFolded) Prefs.TopFolded = true;
                if (r.DetailsFolded) Prefs.DetailsFolded = true;
                ignoreFolds = r.Groups == "auto" || r.Groups == "open" || r.Groups == "folded";
                if (ignoreFolds) view.List.SetChosen(null);
            }
            if (r != null && r.Tab > 0 && SetTab != null) { SetTab(r.Tab); view.Tabs.Follow(r.Tab); }
            if (r != null && !string.IsNullOrEmpty(r.Select)) wantItem = FindItem(r.Select);
            lastSig = null;
            Refresh(true);
            if (r != null && r.Groups == "open") view.List.ExpandAll();
            else if (r != null && r.Groups == "folded") view.List.CollapseAll();
            ExternalTabChanged();
            view.Lay();
        }

        string FindItem(string text)
        {
            V3WatchState w = Source != null ? Source() : null;
            if (w == null || w.S == null) return null;
            foreach (Item i in w.S.Items) if (i.DisplayName.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0) return i.Key;
            return null;
        }
    }

    public sealed partial class MainForm
    {
        // The window's side of the new Watch: what it reads from the engine and the hero card, and the calls it makes.
        V3WatchState V3WatchSnapshot()
        {
            if (engine == null) return null;
            Session s = engine.S;
            V3WatchState w = new V3WatchState();
            w.S = s;
            w.Mode = engine.Mode;
            string mode = null;
            if (engine.Mode == Modes.Demo) mode = "Demo data";
            else if (engine.Mode == Modes.Intune) mode = "Intune";
            else if (engine.Mode == Modes.Sccm) mode = "SCCM";
            else if (engine.Mode == Modes.Agent) mode = AgentVersions.Header(s.AppVersion);
            else if (engine.Mode == Modes.File) mode = "Saved session";
            else if (engine.Mode == Modes.Folder) mode = "Log folder";
            w.ModeText = mode;
            w.Customer = watchedCustomer;
            w.Computer = s.Computer;
            w.Watching = watching;
            w.CanWatch = engine.CanWatch;
            w.NewsStopped = engine.NewsStopped;
            w.LastUpdateUtc = lastUpdate > DateTime.MinValue ? (DateTime?)lastUpdate : null;
            w.NowUtc = engine.Now;
            w.Overall = WatchHead.Overall(s, engine.NewsStopped);
            w.Progress = overall.Progress;
            w.Elapsed = overall.Elapsed;
            w.Words = overall.HeroWords;
            w.IntuneKnown = supportIntune;
            w.DiagShown = supportDiag;
            w.LiveShown = supportLive;
            string profile = s.GetInfo("Task sequence") ?? s.GetInfo("Autopilot profile");
            w.Facts = WatchHead.Facts(mode, watchedCustomer != null && mode != null, s.Items.Count > 0 ? s.Kind : null, profile, HeaderUser(s), s.OsVersion, s.FirstUtc);
            return w;
        }

        IShellPage MakeWatchPage()
        {
            V3WatchPage p = new V3WatchPage();
            p.Source = delegate { return V3WatchSnapshot(); };
            p.ToggleWatch = delegate { ToggleWatch(); };
            p.CopyTicket = delegate { CopyTicket(); };
            p.ShareLive = delegate { ShareLiveView(); };
            p.CollectDiagnostics = delegate { CollectDiagnostics(); };
            p.OpenIntune = delegate { OpenInIntune(); };
            p.ShowToolsMenu = delegate (Control anchor) { LogViceMenu().Show(anchor, new Point(0, anchor.Height)); };
            p.SelectItem = delegate (string key) { list.SelectKey(key); };
            p.SelectedItem = delegate { return list.SelectedItem != null ? list.SelectedItem.Key : null; };
            p.OpenItemLog = delegate (string key) { if (engine != null) OpenItemLog(engine.S.Find(key)); };
            p.CopyText = delegate (string text) { if (Menus.Copy(LaunchGuard.Hide(text))) Status("The details are on the clipboard."); };
            p.GetTab = delegate { return tabs.Selected; };
            p.SetTab = delegate (int i) { if (tabs.Selected != i) tabs.Selected = i; };
            p.TabEvents = delegate (bool on, EventHandler h) { if (on) tabs.SelectedChanged += h; else tabs.SelectedChanged -= h; };
            p.Classic = delegate { return content; };
            p.RestoreClassic = delegate
            {
                if (content.Parent != this) Controls.Add(content);
                content.Dock = DockStyle.Fill;
                Controls.SetChildIndex(content, 0);
            };
            return p;
        }
    }
}
