namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.Drawing;
    using System.Threading;
    using System.Windows.Forms;

    // Signs in to Intune or connects to SCCM, lists the deployments on other devices, and lets you pick one to watch.
    public sealed partial class RemoteDialog : Form
    {
        public const string Intune = "intune", Sccm = "sccm", Agents = "agents";
        public IRemoteCatalog Catalog;
        public RemoteDeployment Picked;
        // The sign-in in use: the one the window was opened with until a new one has worked. A sign-in that is cancelled or fails
        // never takes its place.
        public GraphClient Graph;
        // The sign-in of the customer in use, after a switch in this window.
        public Func<GraphClient> Current;
        // The sign-in that is under way, and the list from before Use another account.
        GraphClient signing;
        IRemoteCatalog before;
        // Opened only to sign in: the dialog closes as soon as that is done.
        public bool NamesOnly;
        // Permissions this sign-in asks for besides the usual ones, such as those of the check before enrollment.
        public List<string> MoreScopes;

        Theme theme;
        readonly ManualResetEvent cancel = new ManualResetEvent(false);
        readonly List<IThemed> themed = new List<IThemed>();
        readonly Panel head = new Panel();
        readonly Label title = new Label();
        readonly Label desc = new Label();
        readonly FlowLayoutPanel connect = new FlowLayoutPanel();
        readonly FlowLayoutPanel bar = new FlowLayoutPanel();
        readonly Panel card = new Panel();
        readonly Table<RemoteDeployment> table = new Table<RemoteDeployment>();
        readonly Panel footer = new Panel();
        readonly Label status = new Label();
        // Takes the place of the status line for a text that does not fit on it, so a reason and its next step are never cut.
        readonly Label longStatus = new Label();
        readonly FlatButton bWatch = new FlatButton("Watch this device", Glyphs.Watch);
        readonly FlatButton bClose = new FlatButton("Close", null);
        readonly FlatButton bRefresh = new FlatButton("Refresh", Glyphs2.Sync);
        // Shown only when the list was cut, and when a read failed.
        readonly FlatButton bMore = new FlatButton("Load more", null);
        readonly FlatButton bDiag = new FlatButton("Copy diagnostics", null);
        string diagText = "";
        readonly TextBox search = new TextBox();
        readonly Segmented since = new Segmented("24 h", "3 d", "7 d", "30 d", "All");
        readonly System.Windows.Forms.Timer typing = new System.Windows.Forms.Timer();
        // 0: everything the storage still keeps (30 days to a year, as chosen for the customer), at most a year back.
        static readonly int[] SinceHours = { 24, 72, 168, 720, 0 };
        List<RemoteDeployment> all = new List<RemoteDeployment>();
        bool loading;
        // Set by the new layout only: the period the list starts with, in hours (the smallest choice that covers it, and
        // All when none does). -1 keeps the classic start, 3 days.
        public int PresetHours = -1;
        bool presetting;
        // Whether the last read lost the connection. The rows of the last good read stay on screen.
        readonly ReadStatus readState = new ReadStatus("");
        EventHandler networkBack;
        // When the list is read again: RefreshCadence by source, faster while a device deploys, paused while hidden.
        readonly RefreshTimer refresher;

        // Intune
        FlatButton bSignIn;
        Label codeText;
        DeviceCode code;
        SignInPanel signIn;
        ManualResetEvent attempt;
        readonly bool isDemo;
        // SCCM
        TextBox server, site;
        FlatButton bConnect;

        public RemoteDialog(string kind, Theme t, IRemoteCatalog existing, GraphClient graph, bool demo)
        {
            theme = t;
            isDemo = demo;
            Catalog = existing;
            Graph = graph;
            Text = kind == Intune ? "Autopilot in Intune" : kind == Agents ? "Devices with the TrackVice agent" : "Task sequences in SCCM";
            Icon = Program.AppIcon();
            Font = Fonts.Ui;
            KeyPreview = true;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MinimizeBox = false;
            Size = new Size(Dpi.S(1180), Dpi.S(720));
            MinimumSize = new Size(Dpi.S(900), Dpi.S(480));
            DialogFit.Keep(this);

            head.Dock = DockStyle.Top;
            head.Height = Dpi.S(78);
            head.Padding = new Padding(Dpi.S(24), Dpi.S(14), Dpi.S(24), 0);
            title.Text = Text;
            title.Font = Fonts.Title;
            title.AutoSize = true;
            title.Location = new Point(Dpi.S(22), Dpi.S(12));
            desc.AutoSize = false;
            desc.Location = new Point(Dpi.S(24), Dpi.S(44));
            desc.Size = new Size(Dpi.S(1000), Dpi.S(34));
            // As wide as the window, so that the text goes on a second line in a narrow one and is not cut off.
            head.Resize += delegate { desc.Width = Math.Max(Dpi.S(200), head.ClientSize.Width - Dpi.S(48)); };
            desc.Font = Fonts.Small;
            desc.Text = kind == Intune
                ? "Autopilot deployments as Intune reports them, read-only through Microsoft Graph. Intune only knows what the devices have reported, so it lags behind the device and has no log lines."
                : kind == Agents ? "Devices that run the TrackVice agent upload their whole session while they deploy: every app, policy and step, with the log lines behind them. This lists what they have uploaded."
                : "Task sequences from the status messages each step sends to the site, read-only through the SMS Provider with your Windows account.";
            head.Controls.Add(title);
            head.Controls.Add(desc);
            BuildCustomers(kind);

            connect.Dock = DockStyle.Top;
            connect.Height = Dpi.S(48);
            connect.Padding = new Padding(Dpi.S(22), Dpi.S(6), Dpi.S(22), 0);
            connect.WrapContents = false;
            if (kind == Intune) BuildIntune(); else if (kind == Agents) BuildAgents(); else BuildSccm();

            bar.Dock = DockStyle.Top;
            bar.Height = Dpi.S(46);
            bar.Padding = new Padding(Dpi.S(22), Dpi.S(6), Dpi.S(22), 0);
            bar.WrapContents = false;
            search.Width = Dpi.S(260);
            search.BorderStyle = BorderStyle.FixedSingle;
            search.Margin = new Padding(0, Dpi.S(5), Dpi.S(12), 0);
            // Filtered when typing pauses, not on every letter: with thousands of devices each filter takes a moment.
            typing.Interval = 150;
            typing.Tick += Safe.Wrap(delegate { typing.Stop(); Bind(); });
            search.TextChanged += delegate { typing.Stop(); typing.Start(); };
            since.Selected = 1;
            since.Margin = new Padding(0, 0, Dpi.S(12), 0);
            since.Changed += Safe.Wrap(delegate { if (!presetting) LoadList(); });
            themed.Add(since);
            bRefresh.Compact = true;
            bRefresh.AutoWidth();
            bRefresh.Margin = new Padding(0, Dpi.S(2), 0, 0);
            bRefresh.Click += Safe.Wrap(delegate { LoadNow(); });
            themed.Add(bRefresh);
            bar.Controls.Add(search);
            bar.Controls.Add(since);
            bar.Controls.Add(bRefresh);
            foreach (FlatButton b in new FlatButton[] { bMore, bDiag })
            {
                b.Compact = true;
                b.AutoWidth();
                b.Margin = new Padding(Dpi.S(8), Dpi.S(2), 0, 0);
                b.Visible = false;
                themed.Add(b);
                bar.Controls.Add(b);
            }
            bMore.Click += Safe.Wrap(delegate { RemoteIntuneList p = Pages; if (p != null && !loading) { p.More(); LoadList(); } });
            bDiag.Click += Safe.Wrap(delegate { if (diagText.Length > 0 && Menus.Copy(diagText)) Status("Diagnostics copied. They hold no device, user or ID."); });
            if (kind == Sccm) BuildEarlierRuns();
            if (kind == Agents) BuildSideFilter();

            Col(kind, "Device", delegate (RemoteDeployment d) { return d.Device; });
            Col(kind, "State", delegate (RemoteDeployment d) { return d.StateText; });
            if (kind == Intune)
            {
                Col(kind, "User", delegate (RemoteDeployment d) { return d.User; });
                Col(kind, "Profile", delegate (RemoteDeployment d) { return d.Profile; });
            }
            else if (kind == Agents)
            {
                Col(kind, "Deployment", delegate (RemoteDeployment d) { return d.User; });
                Col(kind, "Profile or task sequence", delegate (RemoteDeployment d) { return d.Profile; });
                Col(kind, "Agent", delegate (RemoteDeployment d) { return AgentVersions.Cell(d.Version, AgentVersions.PublishedNow()); }).SortKey = delegate (RemoteDeployment d) { return AgentVersions.SortKey(d.Version); };
            }
            else
            {
                Col(kind, "Task sequence", delegate (RemoteDeployment d) { return d.Profile; });
                Col(kind, "Deployment", delegate (RemoteDeployment d) { return d.User; });
            }
            AddSupportColumns(kind);
            Col(kind, "Started", delegate (RemoteDeployment d) { return d.StartUtc.HasValue ? Txt.Local(d.StartUtc.Value).Substring(0, 16) : ""; });
            Col(kind, "Duration", delegate (RemoteDeployment d) { return Txt.Duration(d.Duration(DateTime.UtcNow)); });
            Col(kind, RemoteColumns.LastHeader(kind), delegate (RemoteDeployment d) { return Txt.Ago(d.LastUtc, DateTime.UtcNow); });
            table.ForeColor = delegate (RemoteDeployment d) { return d.State == State.Failed ? theme.ErrFg : States.IsActive(d.State) ? theme.Accent : d.State == State.Unknown ? theme.Text3 : Color.Empty; };
            table.EmptyText = kind == Intune ? "Sign in to list the Autopilot deployments in Intune." : kind == Agents ? "Enter where the agents upload to, and connect.\n\nThat is the SAS link of the storage container, with Read and List, or a folder." : "Connect to the SMS Provider to list task sequences.";
            table.SelectionChanged += delegate { bWatch.Enabled = table.Current != null; };
            table.Grid.CellDoubleClick += delegate { Safe.Run(Pick); };
            themed.Add(table);
            card.Dock = DockStyle.Fill;
            card.Padding = new Padding(Dpi.S(24), Dpi.S(4), Dpi.S(24), Dpi.S(4));
            Panel border = new Panel();
            border.Dock = DockStyle.Fill;
            border.Padding = new Padding(1);
            border.Tag = "border";
            table.Grid.Dock = DockStyle.Fill;
            border.Controls.Add(table.Grid);
            if (kind == Intune)
            {
                signIn = new SignInPanel();
                signIn.ClientId = Prefs.Get("GraphClientId", "") ?? "";
                signIn.Dock = DockStyle.Fill;
                signIn.Visible = existing == null && !demo;
                signIn.Main.Click += Safe.Wrap(delegate { SignIn(false, false); });
                signIn.CodeInstead.Click += Safe.Wrap(delegate { if (signIn.Mode == SignInPanel.Browser) { GraphClient w = signing; if (w != null) w.UseCode(); } else SignIn(true, false); });
                signIn.Another.Click += Safe.Wrap(delegate { if (signIn.Mode == SignInPanel.Browser) { GraphClient w = signing; if (w != null) w.UseAnotherAccount(); } else SignIn(false, true); });
                signIn.Copy.Click += Safe.Wrap(delegate { if (code != null) { Menus.Copy(code.UserCode); signIn.Copied(); } });
                signIn.Diag.Click += Safe.Wrap(delegate { if (signIn.DiagText.Length > 0 && Menus.Copy(signIn.DiagText)) Status(AadErrors.DiagCopied); });
                signIn.Open.Click += Safe.Wrap(delegate { OpenSignIn(); });
                signIn.Cancel.Click += Safe.Wrap(delegate { CancelSignIn(); });
                signIn.Admin.Click += Safe.Wrap(delegate
                {
                    GraphClient g = NewClient();
                    if (AdminCopy.Copy(g.Tenant, g.ClientId, g.Scopes)) Status(AdminConsent.Copied);
                });
                themed.Add(signIn);
                border.Controls.Add(signIn);
                signIn.BringToFront();
                connect.Visible = !signIn.Visible;
                bar.Visible = !signIn.Visible;
            }
            card.Controls.Add(border);

            footer.Dock = DockStyle.Bottom;
            footer.Height = Dpi.S(60);
            footer.Padding = new Padding(Dpi.S(24), Dpi.S(14), Dpi.S(24), Dpi.S(14));
            status.Dock = DockStyle.Fill;
            status.TextAlign = ContentAlignment.MiddleLeft;
            status.AutoEllipsis = true;
            bWatch.Primary = true;
            bWatch.Dock = DockStyle.Right;
            bWatch.Enabled = false;
            bWatch.Click += Safe.Wrap(delegate { Pick(); });
            bClose.Dock = DockStyle.Right;
            bClose.Click += delegate { Close(); };
            Panel gap = new Panel();
            gap.Dock = DockStyle.Right;
            gap.Width = Dpi.S(8);
            themed.Add(bWatch);
            themed.Add(bClose);
            footer.Controls.Add(status);
            footer.Controls.Add(bClose);
            footer.Controls.Add(gap);
            footer.Controls.Add(bWatch);

            longStatus.Dock = DockStyle.Bottom;
            longStatus.AutoSize = false;
            longStatus.Visible = false;
            longStatus.Padding = new Padding(Dpi.S(24), Dpi.S(4), Dpi.S(24), 0);
            footer.Resize += delegate { FitStatus(); };

            Controls.Add(card);
            Controls.Add(longStatus);
            Controls.Add(bar);
            Controls.Add(connect);
            Controls.Add(head);
            Controls.Add(footer);
            ApplyTheme(t);
            refresher = new RefreshTimer(this, RefreshKind.List, Modes.Agent, delegate { if (Catalog != null && !loading) LoadList(); });
            Draw.Follow(this, delegate { return theme; });
            HandleCreated += delegate
            {
                try { Draw.Cue(search, kind == Agents ? "Search devices and profiles" : "Search devices, users and profiles"); } catch (Exception) { }
            };
            if (demo)
            {
                // The hint on what to enter gives way to the demo note, so the row fits.
                foreach (Control c in connect.Controls) { c.Enabled = false; if ("quiet".Equals(c.Tag)) c.Visible = false; }
                Label note = new Label();
                note.AutoSize = true;
                note.Margin = new Padding(Dpi.S(12), Dpi.S(9), 0, 0);
                note.Text = kind != Intune ? "Demo data: made-up devices." : "Demo data: made-up devices, no sign-in needed.";
                note.Tag = "quiet";
                connect.Controls.Add(note);
                ApplyTheme(t);
            }
            Shown += Safe.Wrap(delegate
            {
                if (PresetHours > 0)
                {
                    presetting = true;
                    try { since.Selected = TimeRange.Cover(PresetHours, SinceHours); }
                    finally { presetting = false; }
                }
                if (Catalog != null) Connected();
                else if (demo) { Catalog = DemoCatalog(kind); Connected(); }
            });
            // The network is back: read the list again, now and not at the next tick.
            networkBack = delegate { Ui(delegate { if (Catalog != null && !loading) LoadList(); }); };
            NetworkWatch watch = NetworkWatch.Shared;
            if (watch != null) watch.Back += networkBack;
            FormClosed += delegate
            {
                cancel.Set();
                if (attempt != null) attempt.Set();
                // Closed while another account was to sign in: the list and its sign-in stay as they were.
                if (Catalog == null && before != null) Catalog = before;
                typing.Stop();
                refresher.Dispose();
                NetworkWatch w = NetworkWatch.Shared;
                if (w != null) w.Back -= networkBack;
                if (watch != null && watch != w) watch.Back -= networkBack;
            };
        }

        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, string lParam);

        static IRemoteCatalog DemoSccmCatalog()
        {
            SccmCatalog c = new SccmCatalog(new DemoSccm(DateTime.UtcNow, true), "Demo site");
            c.Dmtf = delegate (DateTime t) { return t.ToString("yyyyMMddHHmmss", System.Globalization.CultureInfo.InvariantCulture) + ".000000+000"; };
            return c;
        }

        public static IRemoteCatalog DemoCatalog(string kind)
        {
            if (kind == Agents) return new AgentCatalog(new DemoAgentStore());
            return kind == Intune ? (IRemoteCatalog)IntuneStatusCatalog.For(new DemoGraph(DateTime.UtcNow)) : DemoSccmCatalog();
        }

        void BuildIntune()
        {
            codeText = new Label();
            codeText.AutoSize = true;
            codeText.Margin = new Padding(0, Dpi.S(9), Dpi.S(12), 0);
            codeText.Text = "Signed in to Intune, read-only.";
            bSignIn = new FlatButton("Use another account", Glyphs.Shield);
            bSignIn.Compact = true;
            bSignIn.AutoWidth();
            bSignIn.Margin = new Padding(0, Dpi.S(2), 0, 0);
            bSignIn.Click += Safe.Wrap(delegate { SwitchAccount(); });
            themed.Add(bSignIn);
            connect.Controls.Add(codeText);
            connect.Controls.Add(bSignIn);
        }

        void BuildSccm()
        {
            Label l1 = new Label();
            l1.Text = "SMS Provider";
            l1.AutoSize = true;
            l1.Margin = new Padding(0, Dpi.S(9), Dpi.S(8), 0);
            server = new TextBox();
            server.Width = Dpi.S(240);
            server.BorderStyle = BorderStyle.FixedSingle;
            server.Margin = new Padding(0, Dpi.S(6), Dpi.S(16), 0);
            server.Text = Prefs.Get("SccmServer", "");
            Label l2 = new Label();
            l2.Text = "Site code";
            l2.AutoSize = true;
            l2.Margin = new Padding(0, Dpi.S(9), Dpi.S(8), 0);
            site = new TextBox();
            site.Width = Dpi.S(70);
            site.BorderStyle = BorderStyle.FixedSingle;
            site.Margin = new Padding(0, Dpi.S(6), Dpi.S(16), 0);
            site.CharacterCasing = CharacterCasing.Upper;
            site.MaxLength = 3;
            site.Text = Prefs.Get("SccmSite", "");
            bConnect = new FlatButton("Connect", Glyphs2.Sync);
            bConnect.Primary = true;
            bConnect.Click += Safe.Wrap(delegate { ConnectSccm(); });
            themed.Add(bConnect);
            Label hint = new Label();
            hint.Text = "Site code is optional.";
            hint.AutoSize = true;
            hint.Margin = new Padding(Dpi.S(12), Dpi.S(9), 0, 0);
            hint.Tag = "quiet";
            connect.Controls.Add(l1);
            connect.Controls.Add(server);
            connect.Controls.Add(l2);
            connect.Controls.Add(site);
            connect.Controls.Add(bConnect);
            connect.Controls.Add(hint);
            server.KeyDown += delegate (object s, KeyEventArgs e) { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Safe.Run(ConnectSccm); } };
            site.KeyDown += delegate (object s, KeyEventArgs e) { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Safe.Run(ConnectSccm); } };
        }

        public void ApplyTheme(Theme t)
        {
            theme = t;
            BackColor = t.Bg;
            ForeColor = t.Text;
            foreach (Control c in new Control[] { head, connect, bar, card, footer, longStatus }) { c.BackColor = t.Bg; c.ForeColor = t.Text; }
            foreach (Control c in card.Controls) if ("border".Equals(c.Tag)) c.BackColor = t.Divider;
            title.ForeColor = t.Text;
            desc.ForeColor = t.Text3;
            status.ForeColor = t.Text3;
            foreach (Control c in connect.Controls)
            {
                Label l = c as Label;
                if (l != null) l.ForeColor = "quiet".Equals(l.Tag) || l == codeText ? t.Text3 : t.Text2;
                TextBox b = c as TextBox;
                if (b != null) { b.BackColor = t.Field; b.ForeColor = t.Text; }
            }
            search.BackColor = t.Field;
            search.ForeColor = t.Text;
            ThemeEarlierRuns(t);
            foreach (IThemed x in themed) x.ApplyTheme(t);
            Draw.Restyle(this, t);
        }

        // Shows a state of the sign-in panel without signing in, for screenshots.
        public void PreviewSignIn(string state)
        {
            if (signIn == null) return;
            refresher.Stop();
            Catalog = null;
            ShowSignIn(true);
            if (state == "code") { signIn.ShowCode("GG9PRR88C", "https://login.microsoft.com/device", DateTime.UtcNow.AddMinutes(15)); signIn.Opened(true, true); }
            else if (state == "browser") signIn.ShowBrowser("https://login.microsoftonline.com/organizations/oauth2/v2.0/authorize", DateTime.UtcNow.AddMinutes(3));
            else if (state == "error") signIn.ShowError(AadErrors.PanelWithAdmin("AADSTS65001: The user or administrator has not consented to use the application.", "", "", GraphClient.Scope), AadErrors.Diagnostics("AADSTS65001: The user or administrator has not consented to use the application.", "", "", GraphClient.Scope, DateTime.UtcNow));
            else if (state == "error-policy") signIn.ShowError(AadErrors.PanelWithAdmin("AADSTS53003: Access has been blocked by Conditional Access policies.", "", "", GraphClient.Scope), AadErrors.Diagnostics("AADSTS53003: Access has been blocked by Conditional Access policies.", "", "", GraphClient.Scope, DateTime.UtcNow));
            else if (state == "error-tenant") signIn.ShowError(AadErrors.PanelWithAdmin("AADSTS90002: Tenant 'contoso.example' not found.", "contoso.example", "", GraphClient.Scope), AadErrors.Diagnostics("AADSTS90002: Tenant 'contoso.example' not found.", "contoso.example", "", GraphClient.Scope, DateTime.UtcNow));
            else if (state == "error-unknown") signIn.ShowError(AadErrors.PanelWithAdmin("AADSTS50199: For security reasons, user confirmation is required for this request. Please repeat the request allowing user interaction.\r\nTrace ID: 3f1c2b7a-5d4e-4f6a-9b8c-0a1b2c3d4e00\r\nCorrelation ID: 7e6d5c4b-3a2f-4e1d-8c9b-0f1e2d3c4b00\r\nTimestamp: 2026-12-29 09:14:02Z", "", "", GraphClient.Scope), "TrackVice diagnostics, sign-in to Intune");
            else if (state == "list-cut")
            {
                // The list when Intune has more pages than were read, with both buttons that show only then or after a failure.
                all = DemoCatalog(Intune).List(DateTime.UtcNow.AddDays(-30));
                ShowSignIn(false);
                Bind();
                bMore.Visible = bDiag.Visible = true;
                Status("Page 30 of the list could not be read, so older rows may be out of date or missing. Microsoft Graph asked to wait. Read on at 14:32. " + all.Count + " deployments in this period");
            }
            else if (state == "working") signIn.Show(SignInPanel.Working);
            else signIn.Show(SignInPanel.Start);
        }

        void Status(string s)
        {
            said = s ?? "";
            FitStatus();
        }

        string said = "";

        void FitStatus()
        {
            // The line has the room left of the buttons, which are docked in the footer.
            int room = footer.Width - footer.Padding.Horizontal - bWatch.Width - bClose.Width - Dpi.S(24);
            bool fits = room < Dpi.S(80) || Draw.Measure(said, status.Font).Width <= room;
            status.Text = fits ? said : "";
            longStatus.Text = fits ? "" : said;
            if (!fits) longStatus.Height = Draw.WrapHeight(said, longStatus.Font, footer.Width - Dpi.S(56)) + Dpi.S(8);
            longStatus.Visible = !fits;
        }

        void Ui(MethodInvoker m)
        {
            try { if (!IsDisposed) BeginInvoke((MethodInvoker)delegate { Safe.Run(delegate { m(); }); }); }
            catch (Exception) { }
        }

        // ---------- Intune ----------

        void ShowSignIn(bool show)
        {
            if (signIn == null) return;
            signIn.Visible = show;
            connect.Visible = !show;
            bar.Visible = !show;
            if (show) signIn.BringToFront();
        }

        // Back to the sign-in panel, to sign in with a different account.
        void SwitchAccount()
        {
            if (isDemo) return;
            refresher.Stop();
            if (Catalog != null) before = Catalog;
            Catalog = null;
            all = new List<RemoteDeployment>();
            Bind();
            signIn.Show(SignInPanel.Start);
            ShowSignIn(true);
            Status(Graph != null && Graph.SignedIn && Graph.ExpiredText == null ? "The sign-in in use stays until another account has signed in." : "");
        }

        void CancelSignIn()
        {
            if (attempt != null) attempt.Set();
            code = null;
            signing = null;
            signIn.Show(SignInPanel.Start);
            Status("");
            // Use another account was cancelled: back to the list, with the sign-in that is still good.
            if (before != null && Graph != null && Graph.SignedIn && Graph.ExpiredText == null)
            {
                Catalog = before;
                before = null;
                ShowSignIn(false);
                Connected();
            }
        }

        // The sign-in this window makes, with every permission it asks for: the message to the administrator names them.
        GraphClient NewClient()
        {
            GraphClient g = new GraphClient(Prefs.Get("GraphClientId", null), Prefs.Get("GraphTenant", null));
            g.Scopes += NamesDialog.ExtraScopes();
            if (MoreScopes != null) foreach (string s in MoreScopes) if (!NamesDialog.Has(g, s)) g.Scopes += " " + s;
            // This sign-in takes the place of the one that is kept, so it asks for what that one had too.
            if (!isDemo) g.Scopes = SignInScopes.Union(g.Scopes, SignInScopes.Held(KeptSignIn.Load(new PrefsSecrets(), new PrefsSettingStore(), CustomerUi.CurrentName ?? CustomerBook.DefaultName), Prefs.Get("GraphTenant", null), Prefs.Get("GraphClientId", null)));
            return g;
        }

        // Signs in with the browser, or with a code when that is chosen or the browser cannot be used: the code is copied and
        // the page opened. Then it waits until the person has signed in. useCode: sign in with a code this time.
        // anotherAccount: the browser asks which account to use.
        void SignIn(bool useCode, bool anotherAccount)
        {
            GraphClient g = NewClient();
            g.AskAccount = anotherAccount;
            signing = g;
            ManualResetEvent mine = new ManualResetEvent(false);
            attempt = mine;
            signIn.Show(SignInPanel.Working);
            Status("");
            Thread th = new Thread(delegate ()
            {
                try
                {
                    Action<DeviceCode> show = delegate (DeviceCode c)
                    {
                        Ui(delegate
                        {
                            if (attempt != mine || mine.WaitOne(0)) return;
                            code = c;
                            signIn.ClientId = g.ClientId;
                            if (c.IsBrowser) signIn.ShowBrowser(c.VerificationUri, DateTime.UtcNow.AddSeconds(c.ExpiresIn));
                            else
                            {
                                signIn.ShowCode(c.UserCode, c.VerificationUri, DateTime.UtcNow.AddSeconds(c.ExpiresIn));
                                OpenSignIn();
                                if (!string.IsNullOrEmpty(c.Notice)) Status(c.Notice);
                            }
                        });
                    };
                    g.CodeShown = show;
                    // The demo never opens a browser.
                    DeviceCode d = useCode || isDemo ? g.Start() : g.Begin();
                    if (mine.WaitOne(0)) { if (d.Browser != null) d.Browser.Dispose(); return; }
                    show(d);
                    g.Wait(d, mine);
                    Ui(delegate
                    {
                        if (attempt != mine) return;
                        WindowFront.Bring(this);
                        string ask = isDemo ? null : SignInKeeper.OtherTenantQuestion(new PrefsSettingStore(), CustomerUi.CurrentName ?? CustomerBook.DefaultName, Prefs.Get("GraphTenant", ""), g);
                        if (ask != null && MessageBox.Show(this, ask, "Another tenant", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                        {
                            g.Close();
                            signing = null;
                            signIn.Show(SignInPanel.Start);
                            Status("Not signed in: the account is in another tenant.");
                            return;
                        }
                        Graph = g;
                        signing = null;
                        before = null;
                        Catalog = IntuneStatusUi.For(g);
                        CustomerUi.Remember(delegate (Customer cu) { cu.Tenant = Prefs.Get("GraphTenant", ""); cu.GraphClientId = Prefs.Get("GraphClientId", ""); });
                        ShowSignIn(false);
                        Connected();
                    });
                }
                catch (OperationCanceledException) { }
                catch (Exception ex)
                {
                    Ui(delegate
                    {
                        if (attempt != mine) return;
                        string tenantSet = Prefs.Get("GraphTenant", "");
                        signIn.ShowError(AadErrors.PanelWithAdmin(ex.Message, tenantSet, g.ClientId, g.Scopes), AadErrors.Diagnostics(ex.Message, tenantSet, g.ClientId, g.Scopes, DateTime.UtcNow));
                    });
                }
            });
            th.IsBackground = true;
            th.Start();
        }

        void OpenSignIn()
        {
            if (code == null) return;
            if (code.IsBrowser) { GraphClient w = signing; if (w != null) w.Reopen(); return; }
            bool copied = Menus.Copy(code.UserCode);
            bool opened = true;
            try { opened = LaunchGuard.OpenWeb(code.VerificationUri); }
            catch (Exception) { opened = false; }
            signIn.Opened(opened, copied);
        }

        // ---------- SCCM ----------

        void BuildAgents()
        {
            Label l1 = new Label();
            l1.Text = "Upload location";
            l1.AutoSize = true;
            l1.Margin = new Padding(0, Dpi.S(9), Dpi.S(8), 0);
            server = new TextBox();
            server.Width = Dpi.S(470);
            server.BorderStyle = BorderStyle.FixedSingle;
            server.Margin = new Padding(0, Dpi.S(6), Dpi.S(16), 0);
            server.Text = isDemo ? "" : Secret.Load("AgentStore");
            bConnect = new FlatButton("Connect", Glyphs2.Sync);
            bConnect.Primary = true;
            bConnect.Click += Safe.Wrap(delegate { ConnectAgents(); });
            themed.Add(bConnect);
            Label hint = new Label();
            hint.Text = "A container SAS link with Read and List, or a folder.";
            hint.AutoSize = true;
            hint.Margin = new Padding(Dpi.S(12), Dpi.S(9), 0, 0);
            hint.Tag = "quiet";
            connect.Controls.Add(l1);
            connect.Controls.Add(server);
            connect.Controls.Add(bConnect);
            connect.Controls.Add(hint);
            server.KeyDown += delegate (object s, KeyEventArgs e) { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Safe.Run(ConnectAgents); } };
        }

        void ConnectAgents()
        {
            string where = server.Text.Trim();
            if (where.Length == 0)
            {
                Status("Enter where the agents upload to: the SAS link of the storage container, or a folder.");
                server.Focus();
                return;
            }
            bConnect.Enabled = false;
            Status("Connecting\u2026");
            int my = gen;
            Thread th = new Thread(delegate ()
            {
                try
                {
                    ISessionStore st = Stores.Open(where);
                    st.List(AgentData.Prefix);
                    Ui(delegate
                    {
                        if (my != gen) return;
                        Secret.Save("AgentStore", where);
                        if (!isDemo) CustomerUi.Remember(delegate (Customer cu) { cu.AgentLocation = where; });
                        bConnect.Enabled = true;
                        Catalog = new AgentCatalog(st);
                        Connected();
                    });
                }
                catch (Exception ex)
                {
                    Ui(delegate
                    {
                        if (my != gen) return;
                        bConnect.Enabled = true;
                        Status("Could not connect: " + ex.Message);
                    });
                }
            });
            th.IsBackground = true;
            th.Start();
        }

        void ConnectSccm()
        {
            string srv = server.Text.Trim();
            string sc = site.Text.Trim();
            if (srv.Length == 0)
            {
                Status("Enter the server that runs the SMS Provider, usually the site server.");
                server.Focus();
                return;
            }
            if (!SccmTrustUi.Confirm(this, srv)) { Status("Not connected to " + srv + "."); return; }
            bConnect.Enabled = false;
            Status("Connecting to " + srv + "…");
            int my = gen;
            Thread th = new Thread(delegate ()
            {
                try
                {
                    SccmWmi w = new SccmWmi(srv, sc);
                    Exception err;
                    if (!Guard.Run(delegate { w.Connect(); }, TimeSpan.FromSeconds(45), out err))
                        throw err ?? new TimeoutException(srv + " did not answer within 45 seconds.");
                    Ui(delegate
                    {
                        if (my != gen) return;
                        Prefs.Set("SccmServer", srv);
                        CustomerUi.Remember(delegate (Customer cu) { cu.SccmServer = srv; cu.SccmSite = w.SiteCode ?? ""; });
                        Prefs.Set("SccmSite", w.SiteCode);
                        site.Text = w.SiteCode;
                        bConnect.Enabled = true;
                        Catalog = new SccmCatalog(w, srv);
                        Connected();
                    });
                }
                catch (Exception ex)
                {
                    Ui(delegate
                    {
                        if (my != gen) return;
                        bConnect.Enabled = true;
                        Status("Could not connect: " + Explain(ex));
                    });
                }
            });
            th.IsBackground = true;
            th.Start();
        }

        static string Explain(Exception ex)
        {
            string m = ex.Message.Trim();
            if (ex is UnauthorizedAccessException || m.IndexOf("Access is denied", StringComparison.OrdinalIgnoreCase) >= 0)
                return "access denied. Your account needs a ConfigMgr role, and DCOM and WMI access to the SMS Provider.";
            if (m.IndexOf("RPC server is unavailable", StringComparison.OrdinalIgnoreCase) >= 0)
                return "the RPC server is unavailable. Check the server name, and that the firewall lets WMI through to the SMS Provider.";
            if (m.IndexOf("Invalid namespace", StringComparison.OrdinalIgnoreCase) >= 0)
                return "that server has no SMS Provider for this site code. Check both.";
            return m;
        }

        // ---------- the list ----------

        void Connected()
        {
            if (NamesOnly) { Close(); return; }
            if (codeText != null)
            {
                codeText.Text = Graph == null || string.IsNullOrEmpty(Graph.Account) ? "Signed in to Intune, read-only." : "Signed in as " + Graph.Account + ", read-only.";
                bSignIn.Text = "Use another account";
                bSignIn.AutoWidth();
            }
            table.EmptyText = "No deployments in this period.";
            // How often depends on the source and on whether something deploys: RefreshTimer.
            refresher.Cadence.Source = RefreshTimer.SourceOf(Catalog);
            refresher.Start();
            LoadList();
        }

        // The pages of the Autopilot list, or null for another list.
        RemoteIntuneList Pages
        {
            get { IntuneStatusCatalog c = Catalog as IntuneStatusCatalog; return c == null ? null : c.Pages; }
        }

        // Refresh and F5: the person asks, so the whole list is read, also before the end of a wait Graph asked for.
        void LoadNow()
        {
            if (Catalog == null || loading) return;
            RemoteIntuneList p = Pages;
            if (p != null)
            {
                if (!isDemo && Graph != null && !Graph.TryNow()) { Status(GraphClientErrors.TooSoon); return; }
                p.Ask();
                refresher.Cadence.Lift();
                // It stands still after an answer that would only repeat itself.
                refresher.Start();
            }
            LoadList();
        }

        // What a failed read of the Autopilot list says and does. True when it took care of the line.
        bool IntuneFailed(IRemoteCatalog c, Exception err)
        {
            if (Pages == null) return false;
            diagText = GraphClientDiag.Text(c.Title, err, DateTime.UtcNow);
            bDiag.Visible = true;
            GraphException g = err as GraphException;
            // The same answer would come every time: nothing is read until the person asks.
            if (g != null && g.NotForTenant) { refresher.Stop(); Status(g.Message + " Then press Refresh."); return true; }
            if (Graph != null && Graph.ExpiredText != null)
            {
                refresher.Stop();
                if (all.Count == 0) { signIn.ShowError(Graph.ExpiredText); ShowSignIn(true); Status(""); }
                else
                {
                    bSignIn.Text = "Sign in again";
                    bSignIn.AutoWidth();
                    Status(Graph.ExpiredText + " The rows are from the last good read.");
                }
                return true;
            }
            GraphWaitException w = err as GraphWaitException;
            if (w != null) { Status(GraphClientErrors.WaitLine(w, Graph == null ? null : Graph.SharedLimitText)); return true; }
            return false;
        }

        void LoadList()
        {
            if (Catalog == null || loading) return;
            loading = true;
            refresher.Reading();
            bRefresh.Enabled = false;
            IRemoteCatalog c = Catalog;
            int hours = SinceHours[Math.Max(0, Math.Min(SinceHours.Length - 1, since.Selected))];
            DateTime from = hours <= 0 ? DateTime.UtcNow - OverviewCounts.SccmHistory : DateTime.UtcNow.AddHours(-hours);
            Status("Reading " + c.Title + "…");
            readState.Begin();
            EarlierRunsTo(c);
            Thread th = new Thread(delegate ()
            {
                List<RemoteDeployment> l = null;
                Exception err = null;
                string problem = null;
                try { l = c.List(from); }
                catch (Exception ex) { err = ex; }
                // Worked out here, away from the window: explaining a storage name that could not be found asks the network.
                if (err != null)
                {
                    try { problem = "Reading failed: " + (c is SccmCatalog ? Explain(err) : StorageReach.Message(err.Message)); }
                    catch (Exception) { problem = "Reading failed: " + LaunchGuard.Message(err); }
                }
                Ui(delegate
                {
                    loading = false;
                    bRefresh.Enabled = true;
                    bool deploying = false;
                    if (l != null) foreach (RemoteDeployment d in l) if (States.IsActive(d.State)) { deploying = true; break; }
                    refresher.Deploying = deploying;
                    RemoteIntuneList pages = c == Catalog ? Pages : null;
                    // A page that failed counts for the time of the next read, though the rows of the others are shown.
                    refresher.Done(false, err ?? (pages != null ? pages.Failed : null));
                    // The customer was changed while this was read: read the new one instead.
                    if (c != Catalog) { if (Catalog != null) LoadList(); return; }
                    if (err != null)
                    {
                        // No connection: the rows of the last good read stay, and the line says when that was.
                        readState.Failed(err, DateTime.UtcNow);
                        string line = OfflineText.Line(readState, DateTime.UtcNow, null);
                        if (line != null || !IntuneFailed(c, err)) Status(line ?? problem);
                        return;
                    }
                    readState.Good(DateTime.UtcNow);
                    all = l;
                    Bind();
                    int running = 0, failed = 0;
                    foreach (RemoteDeployment d in l) { if (States.IsActive(d.State)) running++; if (d.State == State.Failed) failed++; }
                    Status(c.Source + " · " + l.Count + " deployment" + (l.Count == 1 ? "" : "s") + ", " + running + " running, " + failed + " failed · updated " + DateTime.Now.ToString("HH:mm:ss") + ", read " + refresher.Text);
                    IntuneStatusCatalog sc = c as IntuneStatusCatalog;
                    string count = l.Count + " deployment" + (l.Count == 1 ? "" : "s");
                    if (sc != null && sc.Warning != null) Status(c.Source + " · " + count + " · " + sc.Warning);
                    string note = pages == null ? null : pages.Note;
                    if (note != null) Status(char.ToUpperInvariant(note[0]) + note.Substring(1) + ". " + count + " in this period, " + running + " running, " + failed + " failed · " + c.Source + (sc.Warning != null ? " · " + sc.Warning : ""));
                    bMore.Visible = pages != null && pages.Cut;
                    bDiag.Visible = pages != null && pages.Failed != null;
                    if (bDiag.Visible) diagText = GraphClientDiag.Text(c.Title, pages.Failed, DateTime.UtcNow);
                    NoteEarlierRuns(c);
                });
            });
            th.IsBackground = true;
            th.Start();
        }

        void Bind()
        {
            string q = search.Text.Trim();
            string keep = table.Current != null ? table.Current.Key : null;
            List<RemoteDeployment> rows = new List<RemoteDeployment>();
            foreach (RemoteDeployment d in all)
            {
                if (q.Length > 0 && !Has(d.Device, q) && !Has(d.User, q) && !Has(d.Profile, q) && !Has(d.Serial, q) && !Has(d.StateText, q) && !HasNote(d, q) && !Has(d.Version, q)) continue;
                if (!SideShows(d)) continue;
                rows.Add(d);
            }
            table.SetRows(rows);
            if (keep != null) foreach (RemoteDeployment d in rows) if (d.Key == keep) { table.Select(d); break; }
            bWatch.Enabled = table.Current != null;
        }

        static bool Has(string s, string q)
        {
            return TextFind.Has(s, q);
        }

        void Pick()
        {
            RemoteDeployment d = table.Current;
            if (d == null || Catalog == null) return;
            Picked = d;
            DialogResult = DialogResult.OK;
            Close();
        }

        // The text of the main button, when the list is used to pick a device for something else.
        public void PickText(string text)
        {
            bWatch.Text = text;
        }

        // Selects the first deployment whose device matches, for screenshots.
        public void SelectDevice(string name)
        {
            foreach (RemoteDeployment d in table.Rows) if (Has(d.Device, name)) { table.Select(d); return; }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape) { Close(); return true; }
            if (keyData == Keys.F5) { Safe.Run(LoadNow); return true; }
            if (keyData == Keys.Enter && table.Grid.Focused) { Safe.Run(Pick); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }
    }

    // The sign-in for Intune, in the middle of the list: one button to start, then the code, large, with what to do next.
    public sealed class SignInPanel : FlatControl
    {
        public const int Start = 0, Working = 1, Code = 2, Error = 3, Browser = 4;
        public readonly FlatButton Main = new FlatButton("Sign in with Microsoft", Glyphs.Shield);
        public readonly FlatButton Copy = new FlatButton("Copy the code", Glyphs.Copy);
        public readonly FlatButton Open = new FlatButton("Open the sign-in page", null);
        public readonly FlatButton Cancel = new FlatButton("Cancel", null);
        // Sign in with a code, and sign in with another account: on the first screen they start that sign-in, and
        // while the browser waits they change the sign-in that waits.
        public readonly FlatButton CodeInstead = new FlatButton("Sign in with a code instead", null);
        public readonly FlatButton Another = new FlatButton("Use another account", null);
        // Copy message to admin: in every state of the panel, from before the first try.
        public readonly FlatButton Admin = new FlatButton(AdminConsent.CopyLabel, null);
        // Copy diagnostics: after a sign-in that failed, Microsoft's whole answer for an administrator. Empty: no button.
        public readonly FlatButton Diag = new FlatButton("Copy diagnostics", null);
        public string DiagText = "";
        int mode;

        public int Mode
        {
            get { return mode; }
        }
        string code = "", url = "", error = "", hint = "";
        DateTime expires, copiedAt;
        float spin;
        readonly System.Windows.Forms.Timer anim = new System.Windows.Forms.Timer();
        Font codeFont;

        public SignInPanel()
        {
            Main.Primary = true;
            Main.Height = Dpi.S(38);
            Main.Width += Dpi.S(24);
            Copy.Primary = true;
            CodeInstead.Compact = true;
            CodeInstead.AutoWidth();
            CodeInstead.Width += Dpi.S(8);
            Another.Compact = true;
            Another.AutoWidth();
            Another.Width += Dpi.S(8);
            Admin.Compact = true;
            Admin.AutoWidth();
            Admin.Width += Dpi.S(8);
            Diag.Compact = true;
            Diag.AutoWidth();
            Diag.Width += Dpi.S(8);
            foreach (FlatButton b in new FlatButton[] { Main, Copy, Open, Cancel, CodeInstead, Another, Admin, Diag }) Controls.Add(b);
            anim.Interval = 60;
            anim.Tick += delegate
            {
                spin = (spin + 14) % 360;
                if (Visible && (mode == Working || mode == Code || mode == Browser)) Invalidate();
            };
            anim.Start();
            Show(Start);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { anim.Dispose(); if (codeFont != null) codeFont.Dispose(); }
            base.Dispose(disposing);
        }

        public override void ApplyTheme(Theme t)
        {
            base.ApplyTheme(t);
            BackColor = t.Card;
            foreach (Control c in Controls) { IThemed x = c as IThemed; if (x != null) x.ApplyTheme(t); }
        }

        public void Show(int m)
        {
            mode = m;
            Main.Text = m == Error ? "Try again" : "Sign in with Microsoft";
            Main.AutoWidth();
            Main.Width += Dpi.S(24);
            Main.Visible = m == Start || m == Error;
            Copy.Visible = m == Code;
            Open.Visible = m == Code || m == Browser;
            Open.Text = m == Browser ? "Open the browser again" : "Open the sign-in page";
            Open.AutoWidth();
            Open.Width += Dpi.S(8);
            CodeInstead.Visible = Another.Visible = m == Start || m == Error || m == Browser;
            Cancel.Visible = m == Code || m == Working || m == Browser;
            Admin.Visible = true;
            Diag.Visible = m == Error && DiagText.Length > 0;
            Place();
            Invalidate();
        }

        // The client ID of the sign-in, for the app name Microsoft shows. Empty: Microsoft Graph Command Line Tools.
        public string ClientId = "";

        public void ShowCode(string userCode, string page, DateTime expiresUtc)
        {
            code = userCode ?? "";
            url = page ?? "";
            expires = expiresUtc;
            hint = "";
            Show(Code);
        }

        // The sign-in waits in the browser.
        public void ShowBrowser(string page, DateTime expiresUtc)
        {
            code = "";
            url = page ?? "";
            expires = expiresUtc;
            hint = "";
            Show(Browser);
        }

        public void ShowError(string message)
        {
            ShowError(message, "");
        }

        // diagnostics: what Copy diagnostics gives, or empty for an error that has nothing more to tell.
        public void ShowError(string message, string diagnostics)
        {
            error = message ?? "";
            DiagText = diagnostics ?? "";
            Show(Error);
        }

        // After the code was copied and the page opened (or not).
        public void Opened(bool opened, bool copied)
        {
            if (opened && copied) hint = "Your browser has opened the sign-in page, and the code is copied. Paste it there with Ctrl+V and sign in.";
            else if (opened) hint = "Your browser has opened the sign-in page. Type the code there and sign in.";
            else hint = "Open " + url + " in a browser, enter the code and sign in.";
            if (copied) copiedAt = DateTime.UtcNow;
            Place();
            Invalidate();
        }

        public void Copied()
        {
            copiedAt = DateTime.UtcNow;
            Invalidate();
        }

        int ColW
        {
            get { return Math.Min(Dpi.S(560), Math.Max(Dpi.S(240), Width - Dpi.S(48))); }
        }

        Font CodeFont
        {
            get
            {
                if (codeFont == null) codeFont = new Font(Fonts.Mono.FontFamily, 26f, FontStyle.Bold);
                return codeFont;
            }
        }

        string Lead
        {
            get
            {
                if (mode == Code) return (hint.Length > 0 ? hint : "Enter this code on the sign-in page.") + "\n" + SignInText.For(ClientId);
                if (mode == Browser) return SignInText.Browser(ClientId);
                if (mode == Working) return "Starting the sign-in\u2026";
                if (mode == Error) return error;
                return "TrackVice reads the Autopilot deployment status from Intune. It is read-only: it cannot change devices, apps or policies. The sign-in is kept encrypted for your Windows account until you sign out in Settings. " + SignInText.App(ClientId);
            }
        }

        string Heading
        {
            get { return mode == Code ? "Enter this code to sign in" : mode == Browser ? "Sign in in your browser" : mode == Error ? "The sign-in did not work" : mode == Working ? "One moment" : "Sign in to see Autopilot deployments"; }
        }

        const string Small1 = "Use an account that can read devices in Intune. " + AdminConsent.FirstTime + " It asks for read access (DeviceManagementManagedDevices.Read.All).";

        // Heights of the parts, so painting and button placement agree.
        void Measure(out int top, out int leadH, out int codeY, out int buttonsY, out int footY)
        {
            int w = ColW;
            leadH = Draw.WrapHeight(Lead, Fonts.Ui, w);
            int markH = mode == Code || mode == Working || mode == Browser ? 0 : Dpi.S(56) + Dpi.S(14);
            int headH = Fonts.Title.Height + Dpi.S(8);
            int codeH = mode == Code ? Dpi.S(76) + Dpi.S(18) : 0;
            int btnH = mode == Working ? 0 : mode == Start || mode == Error ? Dpi.S(38) + Dpi.S(8) + Another.Height + Dpi.S(18) + (mode == Error && DiagText.Length > 0 ? Diag.Height + Dpi.S(8) : 0) : Dpi.S(38) + Dpi.S(18);
            // Under the waiting line and Cancel: Copy message to admin.
            int footH = mode == Start ? Draw.WrapHeight(Small1, Fonts.Small, w) : mode == Code || mode == Working || mode == Browser ? Dpi.S(56) + Cancel.Height + Dpi.S(8) : 0;
            int total = markH + headH + leadH + Dpi.S(18) + codeH + btnH + footH;
            top = Math.Max(Dpi.S(16), (Height - total) / 2);
            int y = top + markH + headH + leadH + Dpi.S(18);
            codeY = y;
            y += codeH;
            buttonsY = y;
            y += btnH;
            footY = y;
        }

        void Place()
        {
            if (Width <= 0) return;
            int top, leadH, codeY, buttonsY, footY;
            Measure(out top, out leadH, out codeY, out buttonsY, out footY);
            int cx = Width / 2;
            if (mode == Start || mode == Error)
            {
                Main.Location = new Point(cx - Main.Width / 2, buttonsY);
                int y = buttonsY + Main.Height + Dpi.S(8), gap = Dpi.S(10), w = Another.Width + gap + CodeInstead.Width + gap + Admin.Width;
                Another.Location = new Point(cx - w / 2, y);
                CodeInstead.Location = new Point(Another.Right + gap, y);
                Admin.Location = new Point(CodeInstead.Right + gap, y);
                // On a line of its own, so the row above stays as wide as it is without it.
                if (Diag.Visible) Diag.Location = new Point(cx - Diag.Width / 2, y + Another.Height + Dpi.S(8));
            }
            if (mode == Browser)
            {
                int gap = Dpi.S(10), w = Open.Width + gap + Another.Width + gap + CodeInstead.Width;
                Open.Location = new Point(cx - w / 2, buttonsY + Dpi.S(3));
                Another.Location = new Point(Open.Right + gap, buttonsY + Dpi.S(3));
                CodeInstead.Location = new Point(Another.Right + gap, buttonsY + Dpi.S(3));
            }
            if (mode == Code)
            {
                int gap = Dpi.S(10), w = Copy.Width + gap + Open.Width;
                Copy.Location = new Point(cx - w / 2, buttonsY + Dpi.S(3));
                Open.Location = new Point(Copy.Right + gap, buttonsY + Dpi.S(3));
            }
            if (mode == Code || mode == Working || mode == Browser)
            {
                Cancel.Location = new Point(cx - Cancel.Width / 2, footY + Dpi.S(28));
                Admin.Location = new Point(cx - Admin.Width / 2, Cancel.Bottom + Dpi.S(8));
            }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            Place();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(T.Card);
            int top, leadH, codeY, buttonsY, footY;
            Measure(out top, out leadH, out codeY, out buttonsY, out footY);
            int w = ColW, x = (Width - w) / 2, y = top;
            TextFormatFlags center = TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
            if (mode == Start || mode == Error)
            {
                int m = Dpi.S(56);
                Draw.Mark(g, new RectangleF(Width / 2f - m / 2f, y, m, m));
                y += m + Dpi.S(14);
            }
            TextRenderer.DrawText(g, Heading, Fonts.Title, new Rectangle(x, y, w, Fonts.Title.Height + 2), mode == Error ? T.ErrFg : T.Text, center);
            y += Fonts.Title.Height + Dpi.S(8);
            TextRenderer.DrawText(g, Lead, Fonts.Ui, new Rectangle(x, y, w, leadH + 2), T.Text2, center | TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl);
            if (mode == Code)
            {
                Size cs = TextRenderer.MeasureText(code, CodeFont, Size.Empty, TextFormatFlags.NoPadding);
                int bw = Math.Min(w, cs.Width + Dpi.S(72)), bh = Dpi.S(76);
                RectangleF box = new RectangleF(Width / 2f - bw / 2f, codeY, bw, bh);
                Shapes.Fill(g, box, Dpi.S(10), T.AccentSoft);
                Shapes.Stroke(g, box, Dpi.S(10), T.Accent, 1.5f);
                TextRenderer.DrawText(g, code, CodeFont, Rectangle.Round(box), T.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
            }
            if (mode == Start) TextRenderer.DrawText(g, Small1, Fonts.Small, new Rectangle(x, footY, w, Height - footY), T.Text3, center | TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl);
            if (mode == Code || mode == Working || mode == Browser)
            {
                string wait;
                if (mode == Working) wait = "Contacting Microsoft";
                else if (mode == Browser) wait = "Waiting for you to sign in, in the browser";
                else
                {
                    double left = (expires - DateTime.UtcNow).TotalMinutes;
                    wait = (DateTime.UtcNow - copiedAt).TotalSeconds < 4 ? "Code copied" : "Waiting for you to sign in \u00b7 the code works for " + Math.Max(1, (int)Math.Ceiling(left)) + " more min";
                }
                Size ws = TextRenderer.MeasureText(wait, Fonts.Ui, Size.Empty, TextFormatFlags.NoPadding);
                int ic = Dpi.S(16), tw = ic + Dpi.S(8) + ws.Width, sx = Width / 2 - tw / 2;
                int sy = mode == Working ? buttonsY : footY;
                StateLook.Icon(g, State.Installing, new RectangleF(sx, sy + 1, ic, ic), T, spin);
                TextRenderer.DrawText(g, wait, Fonts.Ui, new Point(sx + ic + Dpi.S(8), sy), T.Text3, TextFormatFlags.NoPadding);
            }
        }
    }
}
