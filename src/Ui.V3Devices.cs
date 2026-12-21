namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.Threading;
    using System.Windows.Forms;

    public sealed partial class MainForm
    {
        IShellPage MakeDevicesPage()
        {
            V3DevicesPage p = new V3DevicesPage();
            p.OpenDevice += delegate (FoundDevice f) { Safe.Run(delegate { OpenFound(f); }); };
            p.OpenList += delegate (string kind, int hours) { Safe.Run(delegate { OpenRemoteList(kind, hours); }); };
            p.OpenRecent += delegate { Safe.Run(delegate { OpenRecentList(""); }); };
            p.OpenCleanUp += delegate (string action, string customer)
            {
                Safe.Run(delegate
                {
                    // The customer chosen on the page, else the one in use.
                    Customer c = string.IsNullOrEmpty(customer) ? CustomerUi.Book.Current : CustomerUi.Book.Find(customer);
                    if (action == CleanUpTexts.ActionHidden) OpenHiddenDevices(c);
                    else OpenCleanUp(c, action == CleanUpTexts.ActionHide ? CleanMode.Hide : CleanMode.Clean);
                });
            };
            return p;
        }

        // The classic list of one source, opened over the new layout with the period of the page.
        void OpenRemoteList(string kind, int hours)
        {
            OpenRemote(kind, false, DeviceSides.Both, hours);
        }
    }

    // A round-cornered choice with a count, for the chips over the table: "Failed 5".
    public sealed class V3Chip : FlatControl
    {
        public readonly string ChipId;
        string label = "";
        int count;
        bool on;
        // 0 plain, 1 error colour, 2 warning colour.
        public int Tone;

        public V3Chip(string id, string label, int tone)
        {
            ChipId = id;
            this.label = label;
            Tone = tone;
            Cursor = Cursors.Hand;
            TabStop = true;
            Height = Dpi.S(30);
            AccessibleRole = AccessibleRole.RadioButton;
            Fit();
        }

        public int Count
        {
            get { return count; }
            set { if (value == count) return; count = value; Fit(); Invalidate(); }
        }

        public bool Checked
        {
            get { return on; }
            set { if (value == on) return; on = value; AccessibleName = Caption; Invalidate(); if (IsHandleCreated) AccessibilityNotifyClients(AccessibleEvents.StateChange, -1); }
        }

        public string Caption
        {
            get { return label + " " + count.ToString(System.Globalization.CultureInfo.InvariantCulture); }
        }

        void Fit()
        {
            AccessibleName = Caption;
            Width = Draw.Measure(Caption, Fonts.UiSemibold).Width + Dpi.S(28);
        }

        protected override AccessibleObject CreateAccessibilityInstance()
        {
            PaintedAccessible a = new PaintedAccessible(this, AccessibleRole.RadioButton);
            a.States = delegate { return on ? AccessibleStates.Checked : AccessibleStates.None; };
            a.ActName = "Show";
            a.Act = delegate { OnClick(EventArgs.Empty); };
            return a;
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) { OnClick(EventArgs.Empty); e.Handled = true; }
            base.OnKeyDown(e);
        }

        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : T.Bg);
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            float rad = Height / 2f / Math.Max(0.01f, Theme.CornerScale);
            Color back = on ? T.AccentSoft : hover ? T.Hover : T.Bg;
            Shapes.Fill(g, r, rad, back);
            Shapes.Stroke(g, r, rad, on ? T.Accent : T.FieldStroke, 1f);
            Color fg = Tone == 1 ? T.ErrFg : Tone == 2 ? T.WarnFg : T.Text2;
            if (on && Tone == 0) fg = T.Text;
            fg = Theme.Readable(fg, back);
            Draw.Text(g, Caption, on ? Fonts.UiSemibold : Fonts.Ui, new Rectangle(0, 0, Width, Height), fg, Draw.Line | TextFormatFlags.HorizontalCenter);
            if (Focused && ShowFocusCues) Shapes.Stroke(g, new RectangleF(1.5f, 1.5f, Width - 3.5f, Height - 3.5f), rad, T.Accent, 2f);
        }
    }

    // Devices in the new layout: every device seen in the shared range, as a table over chips.
    public sealed class V3DevicesPage : ShellPage
    {
        public event Action<FoundDevice> OpenDevice;
        // The classic list of one source (RemoteDialog.Intune, Sccm, Agents) with this many hours as its period.
        public event Action<string, int> OpenList;
        public event EventHandler OpenRecent;
        // Clean up devices, Hide from the dashboard or Hidden devices (CleanUpTexts.Action...), and the customer chosen on the page.
        public event Action<string, string> OpenCleanUp;

        readonly Panel head = new Panel();
        readonly Label title = new Label();
        readonly Label sub = new Label();
        readonly List<V3Chip> chips = new List<V3Chip>();
        readonly FlowLayoutPanel bar = new FlowLayoutPanel();
        readonly TextBox search = new TextBox();
        readonly FlatButton bIntune = new FlatButton("Intune list…", null);
        readonly FlatButton bSccm = new FlatButton("SCCM list…", null);
        readonly FlatButton bAgents = new FlatButton("Agents list…", null);
        readonly FlatButton bRecent = new FlatButton("Recent devices", null);
        readonly FlatButton bClean = new FlatButton("Clean up\u2026", null);
        ContextMenuStrip cleanMenu;
        readonly Label note = new Label();
        readonly Panel card = new Panel();
        readonly Table<FoundDevice> table = new Table<FoundDevice>();
        readonly System.Windows.Forms.Timer typing = new System.Windows.Forms.Timer();
        readonly System.Windows.Forms.Timer tick = new System.Windows.Forms.Timer();
        readonly RangeListCache cache = new RangeListCache();

        // The window's cache, shared with the Customers page; the page's own when it has none.
        RangeListCache Lists
        {
            get { return Ctx != null && Ctx.RangeLists != null ? Ctx.RangeLists : cache; }
        }
        readonly ReadStatus status = new ReadStatus("Devices");
        readonly Dictionary<FoundDevice, string> labels = new Dictionary<FoundDevice, string>();
        readonly List<ColumnFit.Spec> specs = new List<ColumnFit.Spec>();
        bool fittingColumns, active, reading, readOnce, noteOn;
        int lastReq, listFailures;
        string listReasons = "";
        string chip = DeviceChips.All;
        List<FoundDevice> rows = new List<FoundDevice>();
        // Made-up data for pictures: no snapshot, no lists, no network.
        OverviewSnapshot demo;
        string demoPublished;
        DateTime demoNow;

        public V3DevicesPage()
        {
            Theme = Theme.Light();
            AccessibleName = "Devices";
            Padding = new Padding(Dpi.S(24), Dpi.S(16), Dpi.S(24), Dpi.S(12));

            title.Text = "Devices";
            title.Font = Fonts.Display;
            title.AutoSize = true;
            sub.Font = Fonts.Heading;
            sub.AutoSize = true;
            head.Dock = DockStyle.Top;
            head.Controls.Add(title);
            head.Controls.Add(sub);
            chips.Add(new V3Chip(DeviceChips.All, DeviceChips.Label(DeviceChips.All), 0));
            chips.Add(new V3Chip(DeviceChips.Deploying, DeviceChips.Label(DeviceChips.Deploying), 0));
            chips.Add(new V3Chip(DeviceChips.Failed, DeviceChips.Label(DeviceChips.Failed), 1));
            chips.Add(new V3Chip(DeviceChips.Older, DeviceChips.Label(DeviceChips.Older), 2));
            foreach (V3Chip c in chips)
            {
                V3Chip self = c;
                c.Click += Safe.Wrap(delegate { SetChip(self.ChipId); });
                head.Controls.Add(c);
            }
            head.Resize += delegate { LayoutHead(); };

            bar.Dock = DockStyle.Top;
            bar.WrapContents = true;
            bar.Padding = new Padding(0, Dpi.S(4), 0, 0);
            search.Width = Dpi.S(300);
            search.BorderStyle = BorderStyle.FixedSingle;
            search.Font = Fonts.Ui;
            search.Margin = new Padding(0, Dpi.S(4), Dpi.S(12), Dpi.S(4));
            bar.Controls.Add(search);
            foreach (FlatButton b in new FlatButton[] { bIntune, bSccm, bAgents, bRecent, bClean })
            {
                b.Compact = true;
                b.Outline = true;
                b.AutoWidth();
                b.Margin = new Padding(0, Dpi.S(3), Dpi.S(6), Dpi.S(3));
                bar.Controls.Add(b);
            }
            bar.Resize += delegate { FitBar(); };

            note.Dock = DockStyle.Top;
            note.Font = Fonts.Small;
            note.AutoSize = false;
            note.Height = 0;
            note.Visible = false;
            note.TextAlign = ContentAlignment.MiddleLeft;

            // Device and state first, then the rest. State takes its preferred width after Device and is never narrower
            // than its widest label. In a narrow window Agent goes first, then Last seen, then Customer.
            Col("Device", 120, 160, 1, 0, 1, delegate (FoundDevice f) { return f.Device; });
            Col("State", 135, 170, 2, 0, 0, delegate (FoundDevice f) { return Label(f); });
            Col("Customer", 80, 120, 2, 3, 0, delegate (FoundDevice f) { return f.Customer; });
            Col("Profile or task sequence", 150, 260, 2, 0, 3, delegate (FoundDevice f) { return f.Profile; });
            Col("Agent", 70, 110, 3, 1, 0, delegate (FoundDevice f) { return AgentVersions.Cell(f.AgentVersion, AgentVersions.PublishedNow()); })
                .SortKey = delegate (FoundDevice f) { return AgentVersions.SortKey(f.AgentVersion); };
            Column<FoundDevice> seen = Col("Last seen", 120, 130, 2, 2, 0, delegate (FoundDevice f) { return f.LastUtc.Year > 2000 ? Txt.Ago(f.LastUtc, Now) : ""; });
            seen.SortKey = delegate (FoundDevice f) { return (Now - f.LastUtc).TotalSeconds.ToString("0", System.Globalization.CultureInfo.InvariantCulture); };
            seen.Right = true;
            table.Grid.Columns[0].DefaultCellStyle.Font = Fonts.UiSemibold;
            table.Grid.ColumnWidthChanged += delegate (object s, DataGridViewColumnEventArgs e)
            {
                if (fittingColumns || e.Column.Index >= specs.Count) return;
                specs[e.Column.Index].Fixed = e.Column.Width;
                FitColumns();
            };
            table.Grid.Resize += delegate { FitColumns(); };
            // A scroll bar that comes or goes changes the room: fit again.
            table.Grid.ClientSizeChanged += delegate { FitColumns(); };
            table.Grid.CellPainting += PaintCell;
            table.Grid.CellFormatting += delegate (object s, DataGridViewCellFormattingEventArgs e)
            {
                // A quiet warning colour for an agent that is older than the one this PC publishes.
                if (e.RowIndex < 0 || e.RowIndex >= table.Rows.Count || e.ColumnIndex != 4) return;
                if (DeviceRows.IsOlder(table.Rows[e.RowIndex], AgentVersions.PublishedNow()))
                    e.CellStyle.ForeColor = Theme.Readable(Theme.WarnFg, Theme.Card);
            };
            table.Grid.CellDoubleClick += delegate (object s, DataGridViewCellEventArgs e) { if (e.RowIndex >= 0) Safe.Run(OpenCurrent); };
            table.Grid.KeyDown += delegate (object s, KeyEventArgs e) { if (e.KeyCode == Keys.Enter) { e.Handled = true; Safe.Run(OpenCurrent); } };
            table.KeyOf = delegate (FoundDevice f) { return f.Key; };
            table.MenuExtras = delegate (ContextMenuStrip m, FoundDevice f) { Menus.Add(m, "Open", delegate { OpenCurrent(); }); };
            card.Dock = DockStyle.Fill;
            card.Padding = new Padding(1);
            card.Controls.Add(table.Grid);

            Controls.Add(card);
            Controls.Add(note);
            Controls.Add(bar);
            Controls.Add(head);

            typing.Interval = 200;
            typing.Tick += Safe.Wrap(delegate { typing.Stop(); RebindOther(); RaiseStateChanged(); });
            search.TextChanged += delegate { typing.Stop(); typing.Start(); };
            search.KeyDown += delegate (object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Down) { e.Handled = true; table.Grid.Focus(); }
                else if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; typing.Stop(); Rebind(); if (table.Rows.Count > 0) { table.Select(table.Rows[0]); OpenCurrent(); } }
            };
            HandleCreated += delegate { try { Draw.Cue(search, "Search devices: name, serial number, user, profile or task sequence"); } catch (Exception) { } };
            bIntune.Click += Safe.Wrap(delegate { OpenSource(RemoteDialog.Intune); });
            bSccm.Click += Safe.Wrap(delegate { OpenSource(RemoteDialog.Sccm); });
            bAgents.Click += Safe.Wrap(delegate { OpenSource(RemoteDialog.Agents); });
            bRecent.Click += Safe.Wrap(delegate { if (OpenRecent != null) OpenRecent(this, EventArgs.Empty); });
            bClean.Click += Safe.Wrap(delegate { ShowCleanMenu(); });
            // Ages in the table and the older lists move on while the page is open. Stopped in Deactivate.
            tick.Interval = 30000;
            tick.Tick += Safe.Wrap(delegate { OnTick(); });
            Resize += delegate { LayoutHead(); FitBar(); FitNote(); };
            ApplyTheme(Theme);
            chips[0].Checked = true;
            LayoutHead();
        }

        DateTime Now
        {
            get { return demo != null ? demoNow : DateTime.UtcNow; }
        }

        Column<FoundDevice> Col(string header, int min, int pref, int priority, int hideOrder, int grow, Func<FoundDevice, string> text)
        {
            Column<FoundDevice> c = table.Col(header, pref, text);
            int h = TextRenderer.MeasureText(header, Fonts.UiSemibold).Width + Dpi.S(28);
            specs.Add(new ColumnFit.Spec(Math.Max(Dpi.S(min), h), Math.Max(Dpi.S(pref), h), priority, hideOrder, grow));
            return c;
        }

        void FitColumns()
        {
            if (fittingColumns || table.Grid.ClientSize.Width <= 0) return;
            int room = table.Grid.ClientSize.Width - 1;
            bool bar = false;
            foreach (Control c in table.Grid.Controls) if (c is VScrollBar && c.Visible) { room -= c.Width; bar = true; }
            // The scroll bar may not be there yet when the rows were just set: leave room for it when the rows need it.
            if (!bar && table.Grid.RowCount * table.Grid.RowTemplate.Height + table.Grid.ColumnHeadersHeight > table.Grid.ClientSize.Height) room -= SystemInformation.VerticalScrollBarWidth;
            ColumnFit.Plan p = ColumnFit.Fit(specs.ToArray(), room);
            fittingColumns = true;
            try
            {
                for (int i = 0; i < specs.Count && i < table.Grid.Columns.Count; i++)
                {
                    DataGridViewColumn col = table.Grid.Columns[i];
                    col.MinimumWidth = Math.Min(specs[i].Min, Dpi.S(40));
                    if (col.Visible == p.Hidden[i]) col.Visible = !p.Hidden[i];
                    if (!p.Hidden[i] && col.Width != p.Widths[i]) col.Width = p.Widths[i];
                }
            }
            finally { fittingColumns = false; }
        }

        // Clean up, Hide and Hidden devices for the customer chosen on the page (or the one in use).
        void ShowCleanMenu()
        {
            if (cleanMenu != null) cleanMenu.Dispose();
            cleanMenu = Menus.New(Theme ?? Theme.Light());
            string customer = Ctx != null && Ctx.View != null ? Ctx.View.Customer : null;
            string who = string.IsNullOrEmpty(customer) ? "" : " of " + customer;
            Menus.Add(cleanMenu, CleanUpTexts.CleanUp + who + "\u2026", delegate { if (OpenCleanUp != null) OpenCleanUp(CleanUpTexts.ActionClean, customer); });
            Menus.Add(cleanMenu, CleanUpTexts.Hide + who + "\u2026", delegate { if (OpenCleanUp != null) OpenCleanUp(CleanUpTexts.ActionHide, customer); });
            Menus.Add(cleanMenu, CleanUpTexts.Hidden + who + "\u2026", delegate { if (OpenCleanUp != null) OpenCleanUp(CleanUpTexts.ActionHidden, customer); });
            cleanMenu.Show(bClean, new Point(0, bClean.Height));
        }

        // The title and subtitle on the left, the chips on the right; in a narrow window the chips go to a second row.
        void LayoutHead()
        {
            int w = Math.Max(Dpi.S(200), ClientSize.Width - Padding.Horizontal);
            int row = Math.Max(title.Height, Dpi.S(34));
            title.Location = new Point(0, (row - title.Height) / 2);
            sub.Location = new Point(title.Right + Dpi.S(10), title.Top + Math.Max(0, title.Height - sub.Height - Dpi.S(3)));
            int chipsW = 0;
            foreach (V3Chip c in chips) chipsW += c.Width + Dpi.S(8);
            chipsW -= Dpi.S(8);
            bool same = sub.Right + Dpi.S(24) + chipsW <= w;
            int x = same ? w - chipsW : 0;
            int y = same ? (row - chips[0].Height) / 2 : row + Dpi.S(6);
            foreach (V3Chip c in chips)
            {
                c.Location = new Point(x, y);
                x += c.Width + Dpi.S(8);
            }
            int h = same ? row : row + Dpi.S(6) + chips[0].Height;
            head.Height = h + Dpi.S(6);
        }

        void FitBar()
        {
            int w = Math.Max(Dpi.S(200), bar.ClientSize.Width);
            if (w <= 0) return;
            int rowH = Dpi.S(40);
            int x = 0, rows = 1;
            foreach (Control c in bar.Controls)
            {
                int cw = c.Width + c.Margin.Horizontal;
                if (x > 0 && x + cw > w) { rows++; x = 0; }
                x += cw;
            }
            int h = rows * rowH + bar.Padding.Vertical;
            if (bar.Height != h) bar.Height = h;
        }

        void FitNote()
        {
            if (note.Text.Length == 0 || !noteOn) return;
            int w = Math.Max(Dpi.S(200), ClientSize.Width - Padding.Horizontal);
            int text = TextRenderer.MeasureText(note.Text, note.Font, new Size(w, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding).Height;
            int h = Math.Max(note.Font.Height, text) + Dpi.S(10);
            if (note.Height != h) note.Height = h;
        }

        public override void ApplyTheme(Theme t)
        {
            base.ApplyTheme(t);
            Theme.CornerScale = t.Corners;
            head.BackColor = t.Bg;
            bar.BackColor = t.Bg;
            card.BackColor = t.Divider;
            title.ForeColor = t.Text;
            title.BackColor = t.Bg;
            sub.ForeColor = t.Text3;
            sub.BackColor = t.Bg;
            note.ForeColor = t.Text3;
            note.BackColor = t.Bg;
            search.BackColor = t.Field;
            search.ForeColor = t.Text;
            foreach (V3Chip c in chips) c.ApplyTheme(t);
            foreach (FlatButton b in new FlatButton[] { bIntune, bSccm, bAgents, bRecent, bClean }) b.ApplyTheme(t);
            table.ApplyTheme(t);
            table.Grid.Invalidate();
        }

        // ---------- the page contract ----------

        public override string Id { get { return ShellPages.Devices; } }
        public override string Title { get { return "Devices"; } }
        public override bool UsesTimeRange { get { return true; } }
        public override bool UsesCustomerFilter { get { return true; } }
        public override bool UsesSnapshot { get { return true; } }
        public override ReadStatus Connection { get { return status; } }

        public override void Activate(ShellContext ctx, string state)
        {
            base.Activate(ctx, state);
            string c, q;
            DeviceRows.ParseState(state, out c, out q);
            active = true;
            SetChipQuiet(c);
            typing.Stop();
            if (search.Text != q) search.Text = q;
            typing.Stop();
            RebindOther();
            if (ctx != null && ctx.Snapshot != null && ctx.Snapshot() == null && ctx.ReadSnapshot != null) ctx.ReadSnapshot(false);
            ReadRange(false);
            tick.Start();
        }

        public override void Deactivate()
        {
            active = false;
            tick.Stop();
            typing.Stop();
            lastReq++;
            reading = false;
        }

        public override void RangeChanged(TimeRange r)
        {
            RebindOther();
            ReadRange(true);
        }

        public override void CustomerChanged(string customer)
        {
            RebindOther();
        }

        public override void SnapshotChanged()
        {
            Rebind();
        }

        public override void RefreshNow(bool force)
        {
            if (Ctx != null && Ctx.ReadSnapshot != null && demo == null) Ctx.ReadSnapshot(force);
            ReadRange(force);
        }

        public override string SaveState()
        {
            return DeviceRows.SaveState(chip, search.Text);
        }

        public override bool HandleKey(Keys keyData)
        {
            if (keyData == Keys.Escape && search.Text.Length > 0)
            {
                search.Text = "";
                return true;
            }
            return false;
        }

        public override bool FocusSearch()
        {
            search.Focus();
            search.SelectAll();
            return true;
        }

        public override void Shot(ShotRequest r)
        {
            demoNow = DateTime.UtcNow;
            demoPublished = "2.9.0";
            // --select empty: no device yet.
            bool none = r != null && r.Select == "empty";
            if (none) { demo = new OverviewSnapshot(); demo.ReadUtc = demoNow; } else demo = DeviceRows.Demo(demoNow);
            SetChipQuiet(DeviceChips.Parse(none ? null : r != null ? r.Select : null));
            if (r != null && r.Offline)
            {
                // The shell shows the offline line from this: last good read at 10:42 today.
                DateTime good = TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(DateTime.Now.Date.AddHours(10).AddMinutes(42), DateTimeKind.Unspecified), TimeZoneInfo.Local);
                status.Good(good);
                status.Failed(new System.Net.WebException("No connection", System.Net.WebExceptionStatus.ConnectFailure), demoNow);
            }
            Rebind();
        }

        // ---------- reading ----------

        void OnTick()
        {
            if (!active) return;
            Form f = FindForm();
            if (f == null || !f.Visible || f.WindowState == FormWindowState.Minimized) return;
            table.Grid.Invalidate();
            ReadRange(false);
        }

        // Beyond the 7 days of the snapshot the page reads the device list of every source for the range, off the UI
        // thread. The cache reads a list again only after its own cadence, so a tick is cheap.
        void ReadRange(bool force)
        {
            if (Ctx == null || Ctx.View == null || demo != null) return;
            TimeRange range = Ctx.View.Range;
            if (range.InSnapshot || Ctx.Sources == null) { reading = false; FinishNote(); return; }
            if (reading && !force) return;
            List<IOverviewSource> sources = Ctx.Sources();
            int req = ++lastReq;
            reading = true;
            status.Begin();
            FinishNote();
            ThreadPool.QueueUserWorkItem(delegate
            {
                RangeListCache.Result res = null;
                Exception boom = null;
                try { res = Lists.Read(sources, range, DateTime.UtcNow, force); }
                catch (Exception ex) { boom = ex; }
                try
                {
                    BeginInvoke((MethodInvoker)delegate { Safe.Run(delegate { ReadDone(req, res, boom); }); });
                }
                catch (Exception) { }
            });
        }

        void ReadDone(int req, RangeListCache.Result res, Exception boom)
        {
            if (req != lastReq || IsDisposed) return;
            reading = false;
            readOnce = true;
            DateTime now = DateTime.UtcNow;
            Exception loss = boom != null && ConnectionLoss.Is(boom) ? boom : null;
            listFailures = boom != null ? 1 : 0;
            listReasons = boom != null ? RangeListCache.FailedReasons(new KeyValuePair<IOverviewSource, Exception>[] { new KeyValuePair<IOverviewSource, Exception>(null, boom) }) : "";
            if (res != null)
            {
                listFailures = res.Failed.Count;
                listReasons = RangeListCache.FailedReasons(res.Failed);
                foreach (KeyValuePair<IOverviewSource, Exception> f in res.Failed)
                    if (loss == null && ConnectionLoss.Is(f.Value)) loss = f.Value;
            }
            if (loss != null) status.Failed(loss, now);
            else status.Good(now);
            // A sign-in or permission problem goes to the status line too, as on Overview.
            if (Ctx != null && Ctx.Problem != null) Ctx.Problem("devices", listReasons.Length > 0 ? "Devices could not read " + listReasons : null);
            Rebind();
        }

        // ---------- the rows ----------

        string Label(FoundDevice f)
        {
            string s;
            if (labels.TryGetValue(f, out s)) return s;
            return DeviceRows.StateLabel(f, Now);
        }

        string Published
        {
            get { return demo != null ? demoPublished : AgentVersions.PublishedNow(); }
        }

        // Other rows were asked for (search, chip, customer, time range): when the selected one is not among them, the first is.
        void RebindOther()
        {
            Rebind();
            if (!table.SelectedIsGone) return;
            table.ForgetSelected();
            if (table.Rows.Count > 0) table.Select(table.Rows[0]);
        }

        void Rebind()
        {
            TimeRange range = Ctx != null && Ctx.View != null ? Ctx.View.Range : TimeRange.Default;
            OverviewSnapshot snap = demo != null ? demo : Ctx != null && Ctx.Snapshot != null ? Ctx.Snapshot() : null;
            string customer = Ctx != null && Ctx.View != null ? Ctx.View.Customer : null;
            OverviewFilter filter = new OverviewFilter();
            filter.Customer = customer;
            DateTime now = Now;
            rows = DeviceRows.Build(snap, demo != null ? null : Lists.Rows(range), filter, range, now);
            // Hidden devices are left out of the list and its counts.
            rows = HiddenDevices.Shared.Without(rows, delegate (FoundDevice f) { return f.Customer; }, delegate (FoundDevice f) { return f.Device; });
            labels.Clear();
            foreach (FoundDevice f in rows) labels[f] = DeviceRows.StateLabel(f, now);
            DeviceCounts counts = DeviceRows.Counts(rows, Published, now);
            foreach (V3Chip c in chips) c.Count = counts.Of(c.ChipId);
            sub.Text = DeviceRows.Subtitle(counts.All, range);
            string q = search.Text.Trim();
            List<FoundDevice> shown = DeviceRows.Search(DeviceRows.ForChip(rows, chip, Published, now), q);
            table.EmptyText = DeviceRows.EmptyText(snap, q.Length > 0 || chip != DeviceChips.All, range);
            table.SetRows(shown);
            FitColumns();
            if (shown.Count > 0 && table.Current == null && !table.SelectedIsGone) table.Select(shown[0]);
            FinishNote();
            LayoutHead();
        }

        // The line under the buttons. Past 7 days the numbers come from lists, so the page says so.
        void FinishNote()
        {
            TimeRange range = Ctx != null && Ctx.View != null ? Ctx.View.Range : TimeRange.Default;
            string t = null;
            if (!range.InSnapshot && demo == null)
            {
                t = "Older than 7 days: these rows come from the device list of each source, not from the whole session.";
                if (reading && !readOnce) t += " Reading the lists…";
                else if (listFailures > 0) t += RangeListCache.FailedNote(listFailures, listReasons);
            }
            else if (!range.InSnapshot && demo != null)
                t = "Older than 7 days: these rows come from the device list of each source, not from the whole session.";
            if (t == null) { noteOn = false; note.Visible = false; note.Height = 0; return; }
            note.Text = t;
            noteOn = true;
            note.Visible = true;
            FitNote();
        }

        void SetChip(string id)
        {
            SetChipQuiet(id);
            RebindOther();
            RaiseStateChanged();
        }

        void SetChipQuiet(string id)
        {
            chip = DeviceChips.Parse(id);
            foreach (V3Chip c in chips) c.Checked = c.ChipId == chip;
        }

        void OpenCurrent()
        {
            FoundDevice f = table.Current;
            if (f != null && OpenDevice != null) OpenDevice(f);
        }

        void OpenSource(string kind)
        {
            TimeRange r = Ctx != null && Ctx.View != null ? Ctx.View.Range : TimeRange.Default;
            if (OpenList != null) OpenList(kind, r.Hours);
        }

        // ---------- painting the State column as a pill ----------

        void PaintCell(object sender, DataGridViewCellPaintingEventArgs e)
        {
            if (e.RowIndex < 0 || e.ColumnIndex != 1 || e.RowIndex >= table.Rows.Count) return;
            FoundDevice f = table.Rows[e.RowIndex];
            bool selected = (e.State & DataGridViewElementStates.Selected) != 0;
            Graphics g = e.Graphics;
            // The cell's own colours, so a selected row and the row under the mouse look as the other cells do.
            if (selected) { using (SolidBrush back = new SolidBrush(e.CellStyle.SelectionBackColor)) g.FillRectangle(back, e.CellBounds); }
            else e.PaintBackground(e.CellBounds, false);
            string text = Label(f);
            string kind = DeviceRows.StateOf(f, Now);
            Color bg, fg;
            Colors(kind, out bg, out fg);
            if (selected) bg = Theme.Mix(bg, Theme.Card, 0.5f);
            Size ts = Draw.Measure(text, Fonts.Small);
            int h = Dpi.S(22), dot = Dpi.S(7), padX = Dpi.S(10), gap = Dpi.S(6);
            int w = Math.Min(e.CellBounds.Width - Dpi.S(12), padX * 2 + dot + gap + ts.Width);
            if (w < Dpi.S(30)) { e.Handled = true; return; }
            Rectangle pill = new Rectangle(e.CellBounds.X + Dpi.S(6), e.CellBounds.Y + (e.CellBounds.Height - h) / 2, w, h);
            Region keep = g.Clip;
            g.SetClip(e.CellBounds);
            Shapes.Fill(g, new RectangleF(pill.X, pill.Y, pill.Width - 1, pill.Height - 1), h / 2f / Math.Max(0.01f, Theme.CornerScale), bg);
            using (SolidBrush b = new SolidBrush(fg))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.FillEllipse(b, pill.X + padX, pill.Y + (h - dot) / 2, dot, dot);
            }
            Draw.Text(g, text, Fonts.Small, new Rectangle(pill.X + padX + dot + gap, pill.Y, Math.Max(0, pill.Width - padX * 2 - dot - gap + Dpi.S(2)), h), fg, Draw.Line);
            g.Clip = keep;
            e.Paint(e.CellBounds, DataGridViewPaintParts.Border);
            e.Handled = true;
        }

        void Colors(string kind, out Color bg, out Color fg)
        {
            Theme t = Theme;
            switch (kind)
            {
                case DeviceRows.Deploying: bg = t.AccentSoft; fg = t.Accent; break;
                case DeviceRows.Failed: bg = t.ErrBg; fg = t.ErrFg; break;
                case DeviceRows.Done: bg = Theme.Mix(t.OkFg, t.Card, 0.84f); fg = t.OkFg; break;
                case DeviceRows.Quiet: bg = t.WarnBg; fg = t.WarnFg; break;
                default: bg = Theme.Mix(t.Text3, t.Card, 0.85f); fg = t.Text2; break;
            }
            fg = Theme.Readable(fg, bg);
        }
    }
}
