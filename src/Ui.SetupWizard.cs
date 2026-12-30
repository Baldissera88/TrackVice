namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.Drawing.Drawing2D;
    using System.Globalization;
    using System.IO;
    using System.Text;
    using System.Threading;
    using System.Windows.Forms;

    // The steps at the top of Set up a customer: a tick for a step that is done, the number for one that is not.
    sealed class WizardRail : FlatControl, IMeasured
    {
        List<string> names = new List<string>();
        List<bool> done = new List<bool>();
        int current;

        public WizardRail()
        {
            TabStop = false;
            SetStyle(ControlStyles.Selectable, false);
            Height = Dpi.S(58);
        }

        public void Set(List<string> names, List<bool> done, int current)
        {
            this.names = names;
            this.done = done;
            this.current = current;
            Invalidate();
        }

        public int Measure(int width)
        {
            return Height;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(T.Bg);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int n = names.Count;
            if (n == 0) return;
            float slot = Width / (float)n;
            int d = Dpi.S(26);
            int cy = Dpi.S(4) + d / 2;
            using (Pen line = new Pen(T.Divider, Math.Max(1f, Dpi.S(1.5f))))
                for (int i = 0; i + 1 < n; i++)
                    g.DrawLine(line, slot * i + slot / 2 + d / 2 + Dpi.S(4), cy, slot * (i + 1) + slot / 2 - d / 2 - Dpi.S(4), cy);
            for (int i = 0; i < n; i++)
            {
                float cx = slot * i + slot / 2;
                RectangleF c = new RectangleF(cx - d / 2f, cy - d / 2f, d, d);
                bool ok = i < done.Count && done[i] && i != current;
                Color fill = i == current ? T.Accent : ok ? T.AccentSoft : T.Field;
                Color fg = i == current ? T.OnAccent : ok ? T.Accent : T.Text3;
                using (SolidBrush b = new SolidBrush(fill)) g.FillEllipse(b, c);
                if (i != current && !ok) using (Pen p = new Pen(T.FieldStroke, 1f)) g.DrawEllipse(p, c);
                if (ok)
                {
                    // A tick drawn with lines, so it shows without the icon font.
                    using (Pen p = new Pen(fg, Math.Max(1.5f, Dpi.S(2f))))
                    {
                        p.StartCap = p.EndCap = LineCap.Round;
                        g.DrawLines(p, new PointF[] { new PointF(cx - d * 0.22f, cy + d * 0.02f), new PointF(cx - d * 0.05f, cy + d * 0.18f), new PointF(cx + d * 0.24f, cy - d * 0.16f) });
                    }
                }
                else Draw.Text(g, (i + 1).ToString(CultureInfo.InvariantCulture), Fonts.SmallSemibold, Rectangle.Round(c), fg, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
                Rectangle lr = new Rectangle((int)(slot * i), cy + d / 2 + Dpi.S(4), (int)slot, Fonts.Small.Height + 2);
                Draw.Text(g, names[i], i == current ? Fonts.SmallSemibold : Fonts.Small, lr, i == current ? T.Text : T.Text2, Draw.Line | TextFormatFlags.HorizontalCenter);
            }
        }
    }

    // A card that stands out: a failure with what to do, a wait, or a success. Its buttons sit under the text.
    sealed class StatusCard : Panel, IThemed, IMeasured
    {
        public enum Kinds { Problem, Waiting, Good, Note }
        Theme theme = Theme.Light();
        public Kinds Kind;
        public string Title, Desc;
        readonly ButtonStrip buttons;

        public StatusCard(Kinds kind, string title, string desc, params Control[] actions)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Kind = kind;
            Title = title ?? "";
            Desc = desc ?? "";
            AccessibleRole = kind == Kinds.Problem ? AccessibleRole.Alert : AccessibleRole.StaticText;
            AccessibleName = Title;
            AccessibleDescription = Desc;
            if (actions != null && actions.Length > 0)
            {
                foreach (Control c in actions) { FlatButton b = c as FlatButton; if (b != null && !b.Primary) b.Outline = true; }
                buttons = new ButtonStrip(actions);
                Controls.Add(buttons);
            }
        }

        int TextW(int width)
        {
            return Math.Max(Dpi.S(80), width - Dpi.S(40) - Dpi.S(20));
        }

        public int Measure(int width)
        {
            int h = Dpi.S(14) + Fonts.UiSemibold.Height + Dpi.S(4) + Draw.WrapHeight(Desc, Fonts.Ui, TextW(width)) + Dpi.S(14);
            if (buttons != null) h += buttons.Height + Dpi.S(6);
            return h;
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (buttons == null) return;
            buttons.Location = new Point(Dpi.S(40), Height - Dpi.S(14) - buttons.Height);
        }

        Color Tone
        {
            get { return Kind == Kinds.Problem ? theme.ErrFg : Kind == Kinds.Good ? theme.OkFg : Kind == Kinds.Waiting ? theme.Accent : theme.Text2; }
        }

        Color Fill
        {
            get { return Kind == Kinds.Problem ? theme.ErrBg : Theme.Mix(theme.Card, Tone, theme.IsDark ? 0.10f : 0.06f); }
        }

        public void ApplyTheme(Theme t)
        {
            theme = t;
            BackColor = t.Bg;
            if (buttons != null)
            {
                buttons.ApplyTheme(t);
                buttons.BackColor = Fill;
            }
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(theme.Bg);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (GraphicsPath p = Round(r, Dpi.S(7)))
            {
                using (SolidBrush b = new SolidBrush(Fill)) g.FillPath(b, p);
                using (Pen pen = new Pen(Theme.Mix(theme.Divider, Tone, 0.55f), 1f)) g.DrawPath(pen, p);
            }
            int d = Dpi.S(12);
            int cy = Dpi.S(14) + Fonts.UiSemibold.Height / 2;
            using (SolidBrush b = new SolidBrush(Tone)) g.FillEllipse(b, Dpi.S(16), cy - d / 2, d, d);
            int x = Dpi.S(40), w = TextW(Width);
            Draw.Text(g, Title, Fonts.UiSemibold, new Rectangle(x, Dpi.S(14), w, Fonts.UiSemibold.Height + 2), theme.Text, Draw.Line);
            int y = Dpi.S(14) + Fonts.UiSemibold.Height + Dpi.S(4);
            Draw.Text(g, Desc, Fonts.Ui, new Rectangle(x, y, w, Draw.WrapHeight(Desc, Fonts.Ui, w) + 2), theme.Text2, Draw.Wrap);
        }

        static GraphicsPath Round(RectangleF r, float rad)
        {
            GraphicsPath p = new GraphicsPath();
            float d = rad * 2;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }
    }

    // Set up a customer: one guided window from "where do devices send their progress" to the first device. The work is
    // done by SetupWizardRun with the logic the separate windows use; this window shows one step at a time.
    sealed partial class SetupWizardDialog : GuideForm
    {
        // What the main window opens after this one closed: a window under Advanced, or the device list.
        public const string OpenAgents = "agents", OpenIntune = "intune";
        public string After;

        // The customer of this setup, for the device list that opens after it.
        public string CustomerName
        {
            get { return state.Customer; }
        }

        readonly CustomerBook book;
        readonly ISecretStore secrets;
        readonly bool live;
        readonly SetupWizardState state;
        readonly SetupWizardRun run;
        readonly WizardRail rail = new WizardRail();
        readonly FlatButton bBack = new FlatButton("Back", null);
        readonly FlatButton bNext = new FlatButton("Next", null);
        // The cards are made anew for each page: the page throws away the cards it no longer shows.
        string where = SetupDestinations.Azure;
        static readonly string[][] Targets =
        {
            new string[] { SetupWizard.TargetAutopilot, "All Autopilot devices", "TrackVice makes the group " + AddCustomerRun.GroupName + " with every Autopilot device in it, or uses it when it is there. Only devices enrolled in the last 24 hours install the agent; older ones are left alone." },
            new string[] { SetupWizard.TargetGroup, "A group you pick", "Such as a few test devices. Search for it by a word of its name." },
            new string[] { SetupWizard.TargetTaskSequence, "I use a task sequence (SCCM)", "Add one step to the task sequence. Nothing is changed in Intune." },
            new string[] { SetupWizard.TargetNone, "I add the script myself", "Copy the script, or save it to a file, and add it to Intune yourself or run it on a test PC." },
        };
        readonly TextBox tName, tTenant, tShare, tAccount, tSearch;
        readonly ComboBox cSub, cRegion, cGroup;
        // How long the customer's storage keeps sessions and logs, and Live view summaries (Retention).
        readonly Segmented sKeep, sKeepLive;
        readonly FlatButton bArm, bGraph, bSkipIntune, bChange, bSearch, bAdvanced, bTenant;
        // Phones and tablets (3.1): also ask the Intune sign-in for the permissions of the Mobile page. Off by default, kept only for this window.
        readonly Toggle gMobile;
        // The last Intune sign-in of this window asked for the permissions of the Mobile page.
        bool mobileSignIn;

        bool MobileAsked
        {
            get { return mobileSignIn; }
        }
        WebSignIn armIn, graphIn;
        string armText = "", graphText = "";
        List<AzureSubscription> subs;
        List<PreflightLine> azureLines, intuneLines;
        // Hosted storage, and the storage account in the customer's own Azure with what the account may do there.
        StoragePlan plan, cplan;
        List<PreflightLine> storageLines;
        // The check of the saved storage in this window, or null before it ran.
        StorageCheck storageCheck;
        // Set up storage again was pressed before Azure confirmed the account is gone: it goes on after the check.
        bool againAfterCheck;
        bool changing, tenantOpen;
        // A customer of that name with other storage waits for Update or Choose another name.
        bool asking;
        // The name the question above is about: a question about another name no longer stands.
        string askingFor = "";
        // Whether the tenant box is on the Customer page, so its text counts.
        bool tenantBoxShown;
        // The reason last shown in the footer for a disabled main button, so it goes when the button is enabled again.
        string blockedShown;
        string confirmed = "";
        // The name whose kept tenant was checked against the sign-in.
        string tenantChecked = "";
        List<TenantGroup> found;
        TenantGroup chosen;
        string searchText = "";
        SetupProblem problem;
        Action retry;
        bool signInFailed;
        string signInDoing = "";
        // The message for the administrator of the tenant, for the sign-in that ran last.
        string signInAdmin = "";
        // The sign-in that failed, so the problem card's Retry starts it again.
        Action signInRetry;
        // Done: the first device, polled while the page shows.
        readonly System.Windows.Forms.Timer poll = new System.Windows.Forms.Timer();
        bool polling;
        string pollText = "";
        // The step of the last Rebuild, to scroll to the top when it changes.
        string shown = "";
        // True when the window opened on a setup that was started before.
        bool resumed;
        bool closeAsked;

        public SetupWizardDialog(Theme t, SetupWizardState state, CustomerBook book, IWeb web, ISecretStore secrets, IUpdateKeyStore keys, string folder, bool isDemo)
            : base("Set up a customer", t, web, isDemo)
        {
            this.book = book;
            this.secrets = secrets;
            this.state = state;
            live = !isDemo && book == CustomerUi.Book;
            audience = isDemo ? null : Prefs.Get(GettingStarted.AudiencePref, null);
            run = new SetupWizardRun(state, web, secrets, keys, book);
            run.ScriptFolder = isDemo ? null : folder;
            // The script for a share pins the SHA-256 of this TrackVice.exe, the one the wizard copies there.
            run.RunningExe = Exe;
            run.SaveBook = delegate { SaveBook(); };
            run.Progress = delegate (string p) { Ui(delegate { note.Say(p, false); }); };
            Size = new Size(Dpi.S(860), Dpi.S(720));

            tName = Field(300, false);
            tTenant = Field(300, false);
            tShare = Field(360, false);
            tAccount = Field(220, true);
            tAccount.MaxLength = 24;
            tAccount.CharacterCasing = CharacterCasing.Lower;
            tSearch = Field(220, false);
            cSub = Combo(320, true);
            cRegion = Combo(200, false);
            foreach (string r in Arm.Regions) cRegion.Items.Add(r);
            cGroup = Combo(220, false);
            run.TakeKeptDays();
            sKeep = Kept(new Segmented("30 days", "90 days", "180 days", "1 year"));
            sKeep.Selected = Math.Max(0, Array.IndexOf(Retention.SessionChoices, state.SessionDays));
            sKeep.AccessibleName = "Keep sessions and logs";
            sKeep.Changed += Safe.Wrap(delegate { state.KeepDays = Retention.SessionChoices[sKeep.Selected]; if (cplan != null) { cplan.RetentionDays = state.SessionDays; RefreshPlanRow(cplan); } });
            sKeepLive = Kept(new Segmented("7 days", "30 days"));
            sKeepLive.Selected = Math.Max(0, Array.IndexOf(Retention.LiveChoices, state.LiveDays));
            sKeepLive.AccessibleName = "Keep Live view summaries";
            sKeepLive.Changed += Safe.Wrap(delegate { state.LiveKeepDays = Retention.LiveChoices[sKeepLive.Selected]; });
            bArm = Button("Sign in", delegate { SignInAzure(); });
            bGraph = Button("Sign in", delegate { SignInIntune(); });
            gMobile = Kept(new Toggle());
            gMobile.AccessibleName = MobilePageText.ToggleTitle;
            gMobile.Changed += delegate { if (!IntuneReady) return; Rebuild(); Nav(); };
            bSkipIntune = Button("Skip: I use a task sequence", delegate { SkipIntune(); });
            bChange = Button("Change", delegate { changing = !changing; if (!changing) TakeChanges(); Rebuild(); Nav(); });
            bSearch = Button("Search", delegate { SearchGroups(); });
            bTenant = Button("Other tenant", delegate { tenantOpen = true; Rebuild(); tTenant.Focus(); });
            bAdvanced = Button("Advanced ▾", delegate { AdvancedMenu(); });
            tName.AccessibleName = "Customer name";
            tTenant.AccessibleName = "Customer's tenant";
            tShare.AccessibleName = "Path of the file share";
            tSearch.AccessibleName = "Search for a group";
            cSub.AccessibleName = "Subscription";
            cRegion.AccessibleName = "Region";
            cGroup.AccessibleName = "Resource group";
            rail.AccessibleRole = AccessibleRole.StaticText;
            // Enter in a box does what the main button does.
            foreach (TextBox box in new TextBox[] { tName, tTenant, tShare, tAccount })
                box.KeyDown += delegate (object s, KeyEventArgs e)
                {
                    if (e.KeyCode != Keys.Enter) return;
                    e.Handled = e.SuppressKeyPress = true;
                    if (bNext.Enabled && !busy) Next();
                };
            tSearch.KeyDown += delegate (object s, KeyEventArgs e)
            {
                if (e.KeyCode != Keys.Enter) return;
                e.Handled = e.SuppressKeyPress = true;
                SearchGroups();
            };
            // A question about the name stands only for that name: another name drops it, with its card.
            tName.TextChanged += delegate
            {
                bool drop = asking || (confirmFor.Length > 0 && state.Step == SetupWizard.Customer);
                if (drop) { asking = false; confirmFor = ""; confirmThen = null; Rebuild(); }
                Nav();
            };
            tTenant.TextChanged += delegate { Nav(); };
            tShare.TextChanged += delegate { Nav(); };
            cSub.SelectedIndexChanged += delegate { if (!filling) SubscriptionChanged(); };

            Add(rail);
            Add(body);

            bClose.Text = "Close";
            bClose.Primary = false;
            bClose.ApplyTheme(t);
            bNext.Primary = true;
            bNext.Dock = DockStyle.Right;
            bNext.Click += Safe.Wrap(delegate { Next(); });
            bBack.Width = Math.Max(bBack.Width, Dpi.S(96));
            bBack.Dock = DockStyle.Right;
            bBack.Click += Safe.Wrap(delegate { Back(); });
            Panel gap1 = new Panel(), gap2 = new Panel();
            gap1.Dock = gap2.Dock = DockStyle.Right;
            gap1.Width = gap2.Width = Dpi.S(8);
            footer.Controls.Add(gap1);
            footer.Controls.Add(bBack);
            footer.Controls.Add(gap2);
            footer.Controls.Add(bNext);
            note.BringToFront();
            foreach (Control c in footer.Controls) { IThemed th = c as IThemed; if (th != null) th.ApplyTheme(t); }

            poll.Interval = 15000;
            poll.Tick += delegate { Poll(); };
            FormClosed += delegate { poll.Stop(); poll.Dispose(); SaveState(); };
            FormClosing += delegate (object sender, FormClosingEventArgs e)
            {
                if (!busy || demo) return;
                // The first time, it says to wait; asked again, it closes and the step finishes on its own.
                if (!closeAsked)
                {
                    closeAsked = true;
                    e.Cancel = true;
                    note.Say("Still working. Close again to leave anyway: the step finishes on its own, and the next time this window checks what was made.", true);
                    return;
                }
                e.Cancel = MessageBox.Show(this, "Close while TrackVice is still working? The step finishes on its own. Nothing is made twice when you open Set up a customer again.", "Set up a customer", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes;
            };

            // A sign-in made earlier in this run of TrackVice is used again by a setup that goes on. A new setup starts
            // without one: it may be the account of another customer, and the storage would be made in that tenant.
            bool picked = state.HasStarted && PickGraph();
            if (state.HasStarted) PickArm();
            // The MDM pack setting of Publish agent update goes to the customer's storage with its first agent/settings.json.
            if (live) run.MdmPackOn = Prefs.Get(PublishDialog.MdmPref, "1") != "0";
            // A setup kept with Hosted storage, on a PC where Hosted storage is not offered, goes on with customer storage.
            string switched = run.SettleHostedPlace();
            if (switched != null) SaveState();
            string open = SetupWizard.Resume(state, Facts());
            // Whose tenant that sign-in is, is shown before anything is made with it, when this setup cannot tell itself.
            if (picked && !state.AddOnly && !state.CustomerDone && KnownTenant().Length == 0 && state.StorageTenant.Length == 0
                && (open == SetupWizard.Storage || open == SetupWizard.Customer) && SetupWizard.Steps(state).Contains(SetupWizard.SignIn)) open = state.Step = SetupWizard.SignIn;
            resumed = state.HasStarted && open != SetupWizard.Where && !state.AddOnly;
            if (state.Customer.Length > 0) tName.Text = state.Customer;
            if (state.Share.Length > 0) tShare.Text = state.Share;
            if (state.Destination.Length > 0) where = state.Destination;
            Go(open);
            if (switched != null) note.Say(switched, false);
        }

        bool filling;

        // ---------- opening ----------

        // One Set up a customer at a time, also across TrackVice windows: two would write the same place and make the
        // same things at once.
        static Mutex one;
        static bool openHere;

        // Null when one is open already.
        public static SetupWizardDialog ForLive(Theme t)
        {
            return ForLive(t, null);
        }

        // make opens another run than the kept one, such as Add Intune from Customers. Null when one is open already.
        public static SetupWizardDialog ForLive(Theme t, Func<SetupWizardDialog> make)
        {
            if (openHere) return null;
            bool mine = false;
            try
            {
                if (one == null) one = new Mutex(false, @"Local\TrackVice.SetupWizard");
                mine = one.WaitOne(0);
            }
            catch (AbandonedMutexException) { mine = true; }
            catch (Exception) { mine = true; }
            if (!mine) return null;
            openHere = true;
            SetupWizardDialog d;
            try { d = make != null ? make() : OpenWith(t); }
            catch (Exception)
            {
                openHere = false;
                try { one.ReleaseMutex(); }
                catch (Exception) { }
                throw;
            }
            d.FormClosed += delegate
            {
                openHere = false;
                try { one.ReleaseMutex(); }
                catch (Exception) { }
            };
            return d;
        }

        static SetupWizardDialog OpenWith(Theme t)
        {
            SetupWizardState s = SetupWizardState.Parse(Prefs.Get(SetupWizard.StatePref, ""));
            // A setup that is finished, or whose customer was removed, is not shown again: the next one starts with
            // customer storage chosen. Hosted storage and the customers stay.
            s = SetupWizard.Opening(s, delegate (string name) { return CustomerUi.Book.Find(name) != null; });
            return new SetupWizardDialog(t, s, CustomerUi.Book, YourStorageUi.Web, YourStorageUi.Secrets, YourStorageUi.Keys, AddCustomerUi.ScriptFolder, false);
        }

        // The wizard with made-up answers: --page setup-wizard --select <step>. Nothing on this PC or online is used.
        public static SetupWizardDialog ForDemo(Theme t, string select)
        {
            string sel = select ?? "where";
            DemoWizardWeb w = new DemoWizardWeb();
            if (sel == "error") w.Fail = "storage";
            if (sel == "roles") w.Fail = "roles";
            if (sel == "storage-gone") w.Fail = "gone";
            // The Names card: a storage account name that is taken in Azure, and a resource group that is there.
            if (sel == "names-taken") w.TakenAccounts.Add(DemoTakenName);
            if (sel == "names-reused") w.Groups.Add("rg-trackvice-northwind-weu");
            MemorySecrets sec = new MemorySecrets();
            if (sel == "storage-gone")
            {
                // Saved on this PC, then deleted in Azure: the wizard finds out before it trusts it.
                AzureAccount gone = new AzureAccount();
                gone.Name = "northwindtrackvice";
                gone.BlobEndpoint = "https://northwindtrackvice.blob.core.windows.net/";
                gone.Location = "westeurope";
                gone.Id = Arm.AccountId("2f6c1e8a-4b3d-4e5f-9a7c-1d2e3f4a5b6c", "rg-trackvice", "northwindtrackvice");
                OwnStorage.Make(gone, Convert.ToBase64String(new byte[64]), "2f6c1e8a-4b3d-4e5f-9a7c-1d2e3f4a5b6c", DateTime.UtcNow).Save(sec);
            }
            MemoryKeyStore k = new MemoryKeyStore();
            SignIns.Clear();
            SetupWizardState s = new SetupWizardState();
            SetupWizardDialog d = new SetupWizardDialog(t, s, CustomerBook.Demo(), w, sec, k, AddCustomerUi.ScriptFolder, true);
            // The Storage step for your own organization, as "My own organization" on the welcome page gives it.
            if (sel == "storage-own") d.audience = GettingStarted.Own;
            string dest = sel == "share" || sel.StartsWith("share-", StringComparison.Ordinal) ? SetupDestinations.Share
                : sel == "intune" || sel.StartsWith("intune-", StringComparison.Ordinal) ? SetupDestinations.Intune
                : sel == "status" || sel.StartsWith("status-", StringComparison.Ordinal) ? SetupDestinations.Status : SetupDestinations.Azure;
            if (sel == "where") return d;
            if (sel == "where-plain") return ForDemoPlain(d);
            // The Where page with another choice made: where-share, where-intune, where-status.
            if (sel.StartsWith("where-", StringComparison.Ordinal)) { d.where = sel == "where-status" ? SetupDestinations.Status : sel.Substring(6); d.Rebuild(); d.Nav(); return d; }
            if (sel == "add-agent") { d.Dispose(); return ForDemoAgent(t); }
            if (sel.StartsWith("add-", StringComparison.Ordinal))
            {
                d.Dispose();
                return ForDemoAdd(t, sel, w, sec, k);
            }
            if (sel == "resume")
            {
                // Closed at Devices and opened again: a new window on the state that was kept.
                d.DemoTo(SetupDestinations.Azure, SetupWizard.Devices);
                SetupWizardState kept = SetupWizardState.Parse(d.state.Text());
                SetupWizardDialog again = new SetupWizardDialog(t, kept, d.book, w, sec, k, AddCustomerUi.ScriptFolder, true);
                d.Dispose();
                again.note.Say("", false);
                return again;
            }
            d.DemoTo(dest, Steps(sel));
            d.note.Say("", false);
            // The Customer step of a share with no name yet, and as reported with a name and a tenant ID: the footer
            // says why the main button is disabled, or nothing when it can be pressed.
            if (sel == "share-customer-empty") d.tName.Text = "";
            if (sel == "share-customer-tenant") { d.tName.Text = "N\u00f8rdvindTrackVice"; d.tTenant.Text = "187a735c-5a24-4194-932b-d8363c7c5c41"; }
            if (sel == "devices-ts" || sel == "share-ts" || sel == "devices-ts-new" || sel == "devices-ts-connect") d.ShotScrollTo("Task sequence");
            if (sel == "devices-both") d.ShotScrollTo("Two parts");
            if (sel.StartsWith("names", StringComparison.Ordinal)) d.DemoNames(sel);
            if (sel == "share-devices-intune") d.ShotScrollTo("How are your devices installed?");
            // The Intune sign-in that waited for an administrator's approval and timed out: the card with Retry and the message to copy.
            // The Sign in page before anyone signed in.
            if (sel == "signin-new") { d.graphText = ""; d.graphIn = null; d.intuneLines = null; d.Rebuild(); }
            if (sel == "intune-consent")
            {
                d.graphText = ""; d.graphIn = null; d.intuneLines = null;
                d.problem = SetupErrorMap.ExplainSignIn(BrowserErrors.TimedOut(3, GraphClient.DefaultClientId), "sign in to Intune", AdminConsent.Message("contoso.onmicrosoft.com", GraphClient.DefaultClientId, GraphClient.Scope));
                d.retry = delegate { };
                d.Rebuild();
            }
            d.Nav();
            return d;
        }

        static string Steps(string sel)
        {
            switch (sel)
            {
                case "signin": case "signin-new": case "roles": case "intune": case "intune-consent": case "status": return SetupWizard.SignIn;
                case "names": case "names-taken": case "names-reused":
                case "storage": case "storage-own": case "storage-change": case "error": case "share": case "share-checked": case "storage-gone": case "storage-yours": case "storage-signin": return SetupWizard.Storage;
                case "customer": case "exists": case "clash": case "confirm": case "share-customer": case "share-customer-empty": case "share-customer-tenant": case "intune-customer": return SetupWizard.Customer;
                case "sametenant": case "share-same": case "suggested": case "intune-suggested": return SetupWizard.Customer;
                case "devices": case "group": case "ts": case "none": case "share-devices": case "status-devices":
                case "devices-ts": case "devices-ts-new": case "devices-ts-connect": case "devices-both": case "devices-later":
                case "share-devices-intune": case "share-ts": case "share-ts-new": return SetupWizard.Devices;
                default: return SetupWizard.Done;
            }
        }

        // Walks the demo to a step, pressing the buttons a person would.
        void DemoTo(string dest, string step)
        {
            where = dest;
            Next();
            if (step == SetupWizard.Where) return;
            // Hosted storage, as 2.6.0 had it by default: the page of Hosted storage and the one of a deleted account.
            // Shown as on a PC that has Hosted storage, where it can still be chosen.
            if (startSelect == "storage-yours" || startSelect == "storage-gone") { run.HostedOffered = true; run.ChoosePlace(SetupWizard.PlaceYours); Go(SetupWizard.Resume(state, Facts())); }
            // The screenshot of the share step shows a UNC path; the later steps need a folder that this PC can write to.
            if (dest == SetupDestinations.Share) tShare.Text = step == SetupWizard.Storage ? @"\\fs01\TrackVice\Northwind" : DemoShare();
            if (startSelect == "share-checked") CheckShareNow();
            if (state.Step == SetupWizard.SignIn)
            {
                if (SetupWizard.SignIns(state, run.Own != null, run.Own != null && run.Own.KeyKept).Contains("azure")) SignInAzure();
                SignInIntune();
                if (step == SetupWizard.SignIn) return;
                Next();
            }
            if (state.Step == SetupWizard.Storage)
            {
                // The customer's own Azure: the Storage step signs in to Azure in the customer's tenant.
                if (CustomerPlace && !AzureReady && startSelect != "storage-signin") SignInAzure();
                if (step == SetupWizard.Storage)
                {
                    if (startSelect == "storage-change") { changing = true; Rebuild(); Nav(); }
                    if (startSelect == "error") Next();
                    return;
                }
                Next();
            }
            if (state.Step == SetupWizard.Customer)
            {
                bool exists = startSelect == "exists" || startSelect == "clash";
                if (startSelect == "exists") { Customer c = book.Find("Contoso").Copy(); c.Tenant = ""; book.Update("Contoso", c); }
                // --select suggested: the name the window fills in by itself stays. sametenant, share-same: a customer of the
                // list has the tenant of the sign-in, or the share.
                if (startSelect != "suggested" && startSelect != "intune-suggested") tName.Text = exists ? "Contoso" : dest == SetupDestinations.Share ? "N\u00f8rdvindTrackVice" : "Northwind Traders";
                if (startSelect == "sametenant" || startSelect == "share-same") DemoSame();
                if (step == SetupWizard.Customer)
                {
                    if (exists) Next();
                    if (startSelect == "confirm") Next();
                    return;
                }
                Next();
                DemoConfirm();
            }
            // A file share in the demo is a temporary folder until the customer is saved; from then on it has the name of a
            // file share, so the steps and the top line read as they would.
            if (dest == SetupDestinations.Share && state.CustomerDone) DemoShareName();
            if (state.Step == SetupWizard.Devices)
            {
                if (startSelect == "group") { Choose(SetupWizard.TargetGroup); tSearch.Text = "Autopilot"; SearchGroups(); if (found != null && found.Count > 1) chosen = found[1]; Rebuild(); Nav(); }
                if (startSelect == "none") Choose(SetupWizard.TargetNone);
                string way = DemoWay(startSelect);
                if (way != null && way != state.Way) ChooseWay(way);
                if (way == SetupWays.Both) { Next(); DemoConfirm(); }
                string until = startSelect.EndsWith("-connect", StringComparison.Ordinal) || startSelect == "ts" || startSelect == "share-devices" ? null
                    : startSelect.EndsWith("-new", StringComparison.Ordinal) ? "new" : step == SetupWizard.Devices ? "steps" : "done";
                if (until != null) DemoTs(until);
                if (step == SetupWizard.Devices || state.Step != SetupWizard.Devices) { if (step != SetupWizard.Devices) DemoAfterDone(); return; }
                Next();
                DemoConfirm();
            }
            DemoAfterDone();
        }

        void DemoAfterDone()
        {
            if (startSelect == "done-seen") { state.FirstDeviceSeen = true; state.FirstDevice = "NORTHWIND-PC01"; Rebuild(); Nav(); }
        }

        static string startSelect = "";

        // The demo answers the tenant question with Yes, as a person who checked it would.
        void DemoConfirm()
        {
            if (confirmFor.Length == 0) return;
            run.ConfirmTenant(run.SignedTenantId);
            Action then = confirmThen;
            confirmFor = "";
            confirmThen = null;
            if (then != null) then();
        }

        // A new folder for each demo, so a key of an earlier demo is not in it. It goes when the window closes.
        string DemoShare()
        {
            string dir = Path.Combine(Path.GetTempPath(), "TrackVice-demo-share-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            FormClosed += delegate { try { Directory.Delete(dir, true); } catch (Exception) { } };
            return dir;
        }

        public static SetupWizardDialog ForShot(Theme t, string select)
        {
            startSelect = select ?? "";
            try { return ForDemo(t, select); }
            finally { startSelect = ""; }
        }

        void Choose(string target)
        {
            state.Target = target;
            Rebuild();
            Nav();
        }

        // ---------- state ----------

        SetupWizard.Facts Facts()
        {
            SetupWizard.Facts f = new SetupWizard.Facts();
            OwnStorage own = run.Own;
            f.StorageSaved = own != null;
            f.KeyKept = own != null && own.KeyKept;
            f.ShareThere = state.Share.Length > 0;
            Customer c = state.Customer.Length > 0 ? book.Find(state.Customer) : null;
            if (c != null)
            {
                if (state.Destination == SetupDestinations.Azure) f.CustomerSaved = CustomerCodes.Load(secrets, c.Name) != null;
                else if (state.Destination == SetupDestinations.Share) f.CustomerSaved = string.Equals(ShareStorage.Normalize(c.AgentLocation), state.Share, StringComparison.OrdinalIgnoreCase);
                else f.CustomerSaved = true;
            }
            f.AzureSignedIn = AzureReady;
            f.IntuneSignedIn = IntuneReady;
            f.CustomerStorageHeld = run.HoldsCustomerStorage;
            return f;
        }

        void SaveState()
        {
            // A run that adds a way from Customers is not kept: it would replace a setup that is not finished, and the
            // record of the ways (CustomerWays) says what is there when it is opened again.
            if (!live || state.AddOnly) return;
            try { Prefs.Set(SetupWizard.StatePref, state.HasStarted ? state.Text() : null); }
            catch (Exception) { }
        }

        Customer beforeEdit;

        // Called from a running step: the list is saved, and the main window told, on the window's thread.
        void SaveBook()
        {
            if (!live) return;
            if (InvokeRequired && !IsDisposed)
            {
                try { Invoke((MethodInvoker)delegate { SaveBook(); }); return; }
                catch (Exception) { }
            }
            book.Save();
            if (!InvokeRequired) CustomerUi.Edited(beforeEdit);
        }

        // Signed in to Azure in the tenant the storage needs: the customer's for its own storage, your own for Hosted storage.
        bool AzureReady
        {
            get
            {
                if (armIn == null || !armIn.SignedIn) return false;
                string want = ArmTenant();
                // A sign-in without a tenant went to the tenant of the account: that is the one it is for.
                return SameTenant(armIn.Tenant, want) || (GraphClient.IsGuid(want) && string.Equals(ArmSignedTenantId(), want, StringComparison.OrdinalIgnoreCase));
            }
        }

        // The tenant ID the Azure sign-in went to, or empty. The token held now: nothing asks the network here.
        string ArmSignedTenantId()
        {
            if (armIn == null || !armIn.SignedIn) return "";
            try { return AddCustomerRun.TenantOf(armIn.HeldToken()) ?? ""; }
            catch (Exception) { return ""; }
        }

        bool CustomerPlace
        {
            get { return SetupWizard.InCustomerAzure(state); }
        }

        // The tenant of the Azure sign-in: for the customer's own storage the tenant of the Intune sign-in, else the one
        // the storage was made in, else the one typed; empty for Hosted storage (the tenant of the account).
        string ArmTenant()
        {
            if (!CustomerPlace) return "";
            string tid = SignedTenantId();
            if (tid.Length > 0) return tid;
            if (state.StorageTenant.Length > 0) return state.StorageTenant;
            return WantedTenant();
        }

        // The tenant the list has for the customer of this run, or empty.
        string KnownTenant()
        {
            return SetupWizard.KnownTenant(state, book);
        }

        // The tenant to sign in to: the one typed, else the one of the customer. Empty: the tenant of the account.
        string WantedTenant()
        {
            string typed = tTenant.Text.Trim();
            return typed.Length > 0 ? typed : KnownTenant();
        }

        // Takes an Intune sign-in made earlier in this run of TrackVice, when it is known to fit the tenant of this setup.
        bool PickGraph()
        {
            string known = KnownTenant();
            if (known.Length == 0) known = state.StorageTenant;
            string gs = state.Destination == SetupDestinations.Intune ? GraphClient.Scope : IntuneSetup.Scopes;
            foreach (string t in known.Length > 0 ? new string[] { known, "" } : new string[] { "" })
            {
                if (!SignIns.Has(web, null, t, gs)) continue;
                WebSignIn g = SignIns.Get(web, null, t, gs);
                if (!g.SignedIn) continue;
                string tid = "";
                try { tid = AddCustomerRun.TenantOf(g.HeldToken()) ?? ""; }
                catch (Exception) { tid = ""; }
                if (t.Length == 0 && !SetupWizard.FitsTenant(known, tid, g.Account)) continue;
                graphIn = g;
                lastTenant = tid;
                graphText = SetupWords.SignedIn(g.Account, "", tid);
                return true;
            }
            return false;
        }

        static bool SameTenant(string a, string b)
        {
            string x = (a ?? "").Trim(), y = (b ?? "").Trim();
            if (x.Length == 0) x = "organizations";
            if (y.Length == 0) y = "organizations";
            return string.Equals(x, y, StringComparison.OrdinalIgnoreCase);
        }

        // Takes a sign-in to Azure made earlier in this run of TrackVice for the tenant the storage needs.
        void PickArm()
        {
            if (AzureReady) return;
            string t = ArmTenant();
            // No tenant is known yet: an earlier sign-in may be of another customer, so the person signs in.
            if (CustomerPlace && t.Length == 0) return;
            if (!SignIns.Has(web, Arm.ClientId, t, Arm.Scope)) return;
            WebSignIn a = SignIns.Get(web, Arm.ClientId, t, Arm.Scope);
            if (!a.SignedIn) return;
            armIn = a;
            subs = null;
            armText = "Signed in" + (string.IsNullOrEmpty(a.Account) ? "." : " as " + a.Account + ".");
        }

        bool IntuneReady
        {
            get { return graphIn != null && graphIn.SignedIn; }
        }

        string Dest
        {
            get { return state.Destination; }
        }

        // ---------- navigation ----------

        void Go(string step)
        {
            if (step != state.Step) { resumed = false; confirmFor = ""; confirmThen = null; asking = false; }
            state.Step = step;
            problem = null;
            deniedStorage = false;
            retry = null;
            if (step != SetupWizard.Done) poll.Stop();
            Rebuild();
            Nav();
            SaveState();
            if (step == SetupWizard.Storage && Dest == SetupDestinations.Azure) LookForStorage();
            // The saved storage is checked before it is trusted: the account may have been deleted in Azure since.
            if ((step == SetupWizard.Customer || step == SetupWizard.Devices) && Dest == SetupDestinations.Azure && !CustomerPlace && run.Own != null && storageCheck == null) CheckStorage();
            if (step == SetupWizard.Done) StartPolling();
            if (step == SetupWizard.Customer && tName.Text.Trim().Length == 0) tName.Text = SuggestedName();
            if (step == SetupWizard.Customer) { ReadTenantName(); LearnTenants(); }
            BeginInvokeSafe(FocusStep);
        }

        // The keyboard starts where the step needs it: in the box to fill in, else on the main button.
        void FocusStep()
        {
            if (IsDisposed || busy) return;
            if (state.Step == SetupWizard.Customer && tName.CanFocus) { tName.Focus(); tName.SelectAll(); return; }
            if (state.Step == SetupWizard.Storage && Dest == SetupDestinations.Share && tShare.CanFocus) { tShare.Focus(); return; }
            if (bNext.Enabled && bNext.CanFocus) bNext.Focus();
        }

        void Back()
        {
            if (busy) return;
            string b = SetupWizard.Back(state, state.Step);
            if (b == null) return;
            note.Say("", false);
            asking = false;
            Go(b);
        }

        protected override void Nav()
        {
            string step = state.Step;
            List<string> steps = Dest.Length > 0 ? SetupWizard.Steps(state) : SetupWizard.Steps(ChosenWhere());
            List<string> names = new List<string>();
            List<bool> ok = new List<bool>();
            foreach (string s in steps)
            {
                names.Add(SetupWizard.Title(s, Dest.Length > 0 ? Dest : ChosenWhere()));
                ok.Add(s == SetupWizard.SignIn ? steps.IndexOf(step) > steps.IndexOf(s) : SetupWizard.IsDone(state, s));
            }
            rail.Set(names, ok, Math.Max(0, steps.IndexOf(step)));
            int at = Math.Max(0, steps.IndexOf(step));
            rail.AccessibleName = "Step " + (at + 1) + " of " + steps.Count + ": " + names[at];
            bBack.Visible = SetupWizard.Back(state, step) != null && step != SetupWizard.Done;
            bBack.Enabled = !busy;
            bNext.Text = step == SetupWizard.Done ? "Close" : step == SetupWizard.Devices && UsesWays ? WayButton() : SetupWizard.NextButton(state, step, run.Own != null);
            bNext.AutoWidth();
            bNext.Width = Math.Max(bNext.Width, Dpi.S(96));
            DropStaleQuestions();
            string why = SetupWizard.Blocked(Gate());
            bNext.Enabled = why == null;
            SayBlocked(why);
            bClose.Visible = step != SetupWizard.Done;
            bNext.Invalidate();
            bBack.Invalidate();
        }

        string ChosenWhere()
        {
            return SetupDestinations.Find(where) != null ? where : SetupDestinations.Azure;
        }

        List<string> NeededSignIns()
        {
            OwnStorage own = run.Own;
            List<string> l = SetupWizard.SignIns(state, own != null, own != null && own.KeyKept);
            return l;
        }

        bool CanLeave()
        {
            return SetupWizard.Blocked(Gate()) == null;
        }

        // What the main button depends on, read from the page. Nothing here asks the network.
        WizardGate Gate()
        {
            WizardGate g = new WizardGate();
            string step = state.Step;
            g.Step = step;
            g.Busy = busy;
            g.Question = (asking && step == SetupWizard.Customer) || (confirmFor.Length > 0 && (step == SetupWizard.SignIn || step == SetupWizard.Customer || step == SetupWizard.Devices)) || SameAsked;
            string typed = tTenant.Text.Trim();
            g.OtherTenant = step == SetupWizard.SignIn && IntuneReady && typed.Length > 0 && !SameTenant(typed, graphIn.Tenant) && !string.Equals(typed, SignedTenantId(), StringComparison.OrdinalIgnoreCase);
            g.OwnOrg = OwnOrg;
            g.Name = tName.Text;
            g.Tenant = tenantBoxShown ? tTenant.Text : "";
            g.IsShare = Dest == SetupDestinations.Share;
            g.Share = tShare.Text;
            if (step == SetupWizard.SignIn)
                foreach (string s in NeededSignIns())
                {
                    if (s == "azure" && !AzureReady) g.NeedsAzure = true;
                    if (s == "intune" && !IntuneReady && (Dest == SetupDestinations.Intune || IntuneLater())) g.NeedsIntune = true;
                }
            if (step == SetupWizard.Storage && !g.IsShare && CustomerPlace)
            {
                g.CustomerAzure = true;
                g.NeedsAzure = !state.StorageDone && !AzureReady;
                g.StorageReady = state.StorageDone || (cplan != null && cplan.Subscription != null);
                g.NamesProblem = StorageNamesProblem();
            }
            else if (step == SetupWizard.Storage && !g.IsShare)
            {
                OwnStorage own = run.Own;
                g.StorageGone = own != null && storageCheck != null && storageCheck.Confirmed;
                g.NeedsAzure = own == null && !AzureReady;
                g.StorageReady = own != null || (plan != null && plan.Subscription != null);
            }
            if (step == SetupWizard.Devices && UsesWays) WayGate(g);
            else if (step == SetupWizard.Devices && !(state.DevicesDone && !SetupWizard.UsesIntune(state.Target)))
            {
                g.NeedsGroup = state.Target == SetupWizard.TargetGroup && chosen == null;
                g.NeedsIntune = SetupWizard.UsesIntune(state.Target) && !IntuneReady;
            }
            if (step == SetupWizard.Devices) g.NamesProblem = DeviceNamesProblem();
            return g;
        }

        // A question left from another step or about another name has no card on this page: it is dropped, and the
        // page drawn again, so it can never keep the main button disabled unseen.
        void DropStaleQuestions()
        {
            string step = state.Step;
            bool drop = false;
            if (asking && !SetupWizard.QuestionStands(step, SetupWizard.Customer, askingFor, tName.Text)) { asking = false; drop = true; }
            if (confirmFor.Length > 0 && !SetupWizard.QuestionStands(step, confirmOn, confirmFor, step == SetupWizard.Customer ? tName.Text : state.Customer))
            {
                confirmFor = "";
                confirmThen = null;
                drop = true;
            }
            // The card about a customer with the same tenant comes and goes with the name typed: the box keeps the keyboard.
            bool same = SameStale(), typing = same && tName.Focused;
            int caret = typing ? tName.SelectionStart : 0;
            if (same) drop = true;
            if (drop) Rebuild();
            if (typing && tName.CanFocus) { tName.Focus(); tName.SelectionStart = Math.Min(caret, tName.TextLength); tName.SelectionLength = 0; }
        }

        // The footer says, in one sentence, why the main button is disabled; the sentence goes when the button is enabled.
        // While a step runs, the step's own words ("Adding Contoso...") say it, else the general one.
        void SayBlocked(string why)
        {
            if (why == null)
            {
                if (blockedShown != null && note.Text == blockedShown) note.Say("", false);
                blockedShown = null;
                return;
            }
            if (busy && note.Text.Length > 0 && note.Text != blockedShown) return;
            if (note.Text == why) { blockedShown = why; return; }
            note.Say(why, false);
            blockedShown = why;
        }

        void Next()
        {
            if (busy) return;
            note.Say("", false);
            switch (state.Step)
            {
                case SetupWizard.Where:
                    {
                        string id = ChosenWhere();
                        bool other = state.Destination.Length > 0 && state.Destination != id;
                        run.Choose(id);
                        if (other) { plan = cplan = null; storageLines = intuneLines = azureLines = null; asking = false; }
                        resumed = false;
                        string to = SetupWizard.Resume(state, Facts());
                        Go(to == SetupWizard.Where ? SetupWizard.Next(Dest, SetupWizard.Where) : to);
                        return;
                    }
                case SetupWizard.SignIn:
                    if (!CanLeave()) { note.Say("Sign in first: each Sign in button opens your browser.", true); return; }
                    LeaveSignIn();
                    return;
                case SetupWizard.Storage:
                    if (Dest == SetupDestinations.Share) TakeShare();
                    else TakeStorage();
                    return;
                case SetupWizard.Customer:
                    TakeCustomer();
                    return;
                case SetupWizard.Devices:
                    if (UsesWays) TakeWays();
                    else TakeDevices();
                    return;
                default:
                    DialogResult = DialogResult.OK;
                    Close();
                    return;
            }
        }

        // A customer that is in the list already (Add the agent): the sign-in is compared with its tenant here, before the
        // Storage step can make anything. A customer without a tenant asks whether this is the one.
        void LeaveSignIn()
        {
            string name = state.Customer;
            if (IntuneReady && !state.CustomerDone && name.Length > 0 && book.Find(name) != null)
            {
                string tid = SignedTenantId();
                run.SignedTenantId = tid;
                if (run.NeedsTenantConfirm(name)) { AskTenant(name, LeaveSignIn); return; }
                if (KnownTenant().Length > 0 && !string.Equals(tenantChecked, name, StringComparison.OrdinalIgnoreCase))
                {
                    Step("Checking the tenant of " + name + "...", "use this sign-in for " + name, delegate { run.CheckSignIn(tid); }, delegate
                    {
                        tenantChecked = name;
                        Go(SetupWizard.Next(Dest, SetupWizard.SignIn));
                    });
                    return;
                }
            }
            if (Dest == SetupDestinations.Intune && IntuneReady && (state.Tenant.Length == 0 || KnownTenant().Length == 0)) state.Tenant = SignedTenant();
            Go(SetupWizard.Next(Dest, SetupWizard.SignIn));
        }

        // The last failure was Azure refusing to make the storage: its card has the request for the role.
        bool deniedStorage;

        // Runs the work of a step away from the window. A failure becomes a card with what happened, why, what to do and Retry.
        void Step(string doing, string what, Action job, Action done)
        {
            Exception caught = null;
            SetupProblem explained = null;
            bool explainedThere = false;
            Action again = null;
            again = delegate { Step(doing, what, job, done); };
            retry = again;
            deniedStorage = false;
            Work(doing, delegate
            {
                try { job(); }
                catch (Exception ex)
                {
                    caught = ex;
                    // Explained here, away from the window: explaining a storage name that could not be found asks the network.
                    try { explained = SetupErrorMap.Explain(ex, what); explainedThere = true; }
                    catch (Exception) { }
                    throw;
                }
            }, delegate
            {
                problem = null;
                retry = null;
                if (done != null) done();
                SaveState();
            }, delegate
            {
                // The customer's update place holds latest.json signed with another update key: asked once, then run again.
                if (AgentPlace.IsOtherKey(caught) && !run.ReplaceOtherKey && AskReplaceOtherKey(caught.Message))
                {
                    run.ReplaceOtherKey = true;
                    BeginInvoke((MethodInvoker)delegate { again(); });
                    return;
                }
                // Not explained again here when the work thread did: that may ask the network, on the window's thread.
                problem = explainedThere ? explained : SetupErrorMap.Explain(caught, what);
                deniedStorage = state.Step == SetupWizard.Storage && CustomerPlace && SetupPreflight.MarkDenied(storageLines, caught);
                retry = again;
                SaveState();
            });
        }

        bool AskReplaceOtherKey(string found)
        {
            if (demo) return false;
            string q = AgentPlace.AskReplace(found, Version(), run.OtherKeyPlace != null ? run.OtherKeyPlace.Version : "");
            return MessageBox.Show(this, q, AgentPlace.AskTitle, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
        }

        protected override void AfterFinish()
        {
            closeAsked = false;
            if (signInFailed)
            {
                signInFailed = false;
                // The error of the sign-in itself, not what the footer said while it waited (empty: it was cancelled).
                problem = SetupErrorMap.ExplainSignIn(lastError ?? "", signInDoing, signInAdmin);
                retry = signInRetry;
                Rebuild();
            }
            if (problem != null) note.Say(problem.What, true);
            // The main button is disabled: its reason is what the footer says, the problem stays in its card above.
            if (!bNext.Enabled) { blockedShown = null; SayBlocked(SetupWizard.Blocked(Gate())); }
            if (shown != state.Step) { shown = state.Step; ScrollToTop(); }
        }

        void ScrollToTop()
        {
            foreach (Control c in Controls) { Panel p = c as Panel; if (p != null && p.AutoScroll) p.AutoScrollPosition = new Point(0, 0); }
        }

        // ---------- pages ----------

        protected override void Build(List<Control> l)
        {
            string step = state.Step;
            if (problem != null) l.Add(ProblemCard());
            if (confirmFor.Length > 0 && (step == SetupWizard.SignIn || step == SetupWizard.Customer || step == SetupWizard.Devices)) l.Add(TenantCard());
            if (resumed)
            {
                FlatButton over = SmallButton("Start over", delegate { StartOver(); });
                l.Add(new StatusCard(StatusCard.Kinds.Note, "Welcome back", (state.Customer.Length > 0 ? "You were setting up " + state.Customer + ". " : "") + "This continues where you stopped. What was made is kept, and each step shows it.", over));
            }
            // Who this is for and where its devices' progress goes, at the top of every step after the first.
            if (step != SetupWizard.Where) l.Insert(0, new WizardLine("", ContextText(), true));
            switch (step)
            {
                case SetupWizard.Where: BuildWhere(l); break;
                case SetupWizard.SignIn: BuildSignIn(l); break;
                case SetupWizard.Storage: if (Dest == SetupDestinations.Share) BuildShare(l); else BuildStorage(l); break;
                case SetupWizard.Customer: BuildCustomer(l); break;
                case SetupWizard.Devices: BuildDevices(l); break;
                default: BuildDone(l); break;
            }
            // What happens next, in one sentence, at the bottom of every step.
            if (Dest.Length > 0) l.Add(new WizardLine("What happens next:", NextText(step), false));
            foreach (Control c in l) { SettingRow r = c as SettingRow; if (r != null) Outlined(r.Accessory); }
            if (shown != step && !busy) { shown = step; BeginInvokeSafe(ScrollToTop); }
            // A page longer than the window makes the window higher, as far as the screen allows.
            BeginInvokeSafe(GrowToFit);
        }

        // A button on a card has a border, so it reads as a button and not as text. The main one is filled already.
        static void Outlined(Control c)
        {
            FlatButton b = c as FlatButton;
            if (b != null) { b.Outline = !b.Primary; return; }
            if (c is ButtonStrip) foreach (Control k in c.Controls) Outlined(k);
        }

        // Rebuilds after the click that asked for it, since the page throws away the card that was clicked.
        void Later()
        {
            if (!IsHandleCreated) { Rebuild(); Nav(); return; }
            BeginInvokeSafe(delegate { Rebuild(); Nav(); });
        }

        void BeginInvokeSafe(Action a)
        {
            if (!IsHandleCreated) return;
            try { BeginInvoke((MethodInvoker)delegate { a(); }); }
            catch (Exception) { }
        }

        StatusCard ProblemCard()
        {
            List<Control> b = new List<Control>();
            if (problem.SignInAgain)
            {
                FlatButton again = SmallButton("Sign in again", delegate { SignInAgain(); });
                again.Primary = true;
                b.Add(again);
            }
            else if (retry != null)
            {
                FlatButton r = SmallButton("Retry", delegate { Action a = retry; if (a != null && !busy) a(); });
                r.Primary = !problem.StorageGone;
                b.Add(r);
            }
            if (problem.Admin.Length > 0)
            {
                string text = problem.Admin;
                FlatButton copy = SmallButton(AdminConsent.CopyLabel, delegate { AdminCopy.CopyText(text); note.Say(AdminConsent.Copied, false); });
                b.Add(copy);
            }
            if (deniedStorage) b.Add(RequestButton(OwnOrg ? SetupAsk.OwnButtonLabel : SetupAsk.ButtonLabel));
            if (problem.StorageGone && Dest == SetupDestinations.Azure)
            {
                FlatButton again = SmallButton("Set up storage again", delegate { StorageAgain(); });
                again.Primary = true;
                b.Insert(0, again);
            }
            return new StatusCard(StatusCard.Kinds.Problem, problem.What, (problem.Why + "\n" + problem.Do).Trim(), b.ToArray());
        }

        void SignInAgain()
        {
            if (busy) return;
            DropSignIns();
            askGraph = askArm = true;
            // A run without a Sign in step stays where it is, as the step would be hidden: a file share, and a run that only
            // adds Intune or a task sequence to a customer.
            if (!SetupWizard.Steps(state).Contains(SetupWizard.SignIn)) { problem = null; retry = null; Rebuild(); Nav(); return; }
            Go(SetupWizard.SignIn);
        }

        // The next sign-in asks which account to use: the one before was to be replaced, and it may not have worked yet.
        bool askGraph, askArm;
        // The tenant ID of the last Intune sign-in that worked here.
        string lastTenant = "";

        // Both sign-ins of this window go, with what was read with them.
        void DropSignIns()
        {
            SignIns.Clear();
            tenantChecked = "";
            armIn = null;
            graphIn = null;
            armText = graphText = "";
            azureLines = intuneLines = null;
            subs = null;
            chosen = null;
            found = null;
            searchText = "";
            confirmFor = "";
            confirmThen = null;
            run.SignedTenantId = "";
        }

        // 1. Where
        void BuildWhere(List<Control> l)
        {
            l.Add(new SectionTitle("Where should devices send their progress?"));
            l.Add(new WizardLine("", "With Azure or a file share, a small program, the TrackVice agent, runs on each new device. The two Intune choices install none.", false));
            List<ChoiceCard> group = new List<ChoiceCard>();
            foreach (ISetupDestination d in SetupDestinations.All)
            {
                ChoiceCard c = new ChoiceCard(d.Title + (d.Recommended ? " (recommended)" : ""), "You get: " + d.Gives);
                string id = d.Id;
                c.IsChosen = ChosenWhere() == id;
                c.Group = group;
                c.Chosen += delegate { if (where == id) return; where = id; ShowChosen(id); };
                group.Add(c);
                l.Add(c);
                if (!c.IsChosen) continue;
                // What is needed from others, said before the first sign-in, with one request that holds it all.
                SettingRow needs = Row(Glyphs.Shield, "You need", string.Join("\n", SetupAsk.Lines(id).ToArray()), RequestButton(SetupAsk.Label(OwnOrg)));
                needs.WrapAccessory = true;
                l.Add(needs);
            }
            if (!AdvancedShown()) return;
            l.Add(new SectionTitle("Advanced"));
            l.Add(Row(Glyphs2.Settings, "Other ways to set up", AdvancedText(), bAdvanced));
        }

        // The Where page again for another choice, with the keys still on it.
        void ShowChosen(string id)
        {
            BeginInvokeSafe(delegate
            {
                Rebuild();
                Nav();
                foreach (Control x in body.Controls)
                {
                    ChoiceCard c = x as ChoiceCard;
                    if (c != null && c.IsChosen) c.Focus();
                }
            });
        }

        // The request to the customer for what is still missing, with what was checked so far.
        FlatButton RequestButton(string label)
        {
            FlatButton b = SmallButton(label, delegate
            {
                string text = CustomerRequest();
                if (text.Length == 0) { note.Say("Nothing is missing: what your account can do is all ready.", false); return; }
                if (Menus.Copy(text)) note.Say(OwnOrg ? SetupAsk.OwnCopied : SetupAsk.Copied, false);
            });
            b.AutoWidth();
            b.Width += Dpi.S(8);
            return b;
        }

        string CustomerRequest()
        {
            string dest = state.Step == SetupWizard.Where ? ChosenWhere() : Dest;
            List<PreflightLine> known = new List<PreflightLine>();
            // Checked for the same choice only: a sign-in that reads devices says nothing about adding scripts.
            if (dest == state.Destination)
            {
                if (intuneLines != null) known.AddRange(intuneLines);
                if (storageLines != null) known.AddRange(storageLines);
                else if (azureLines != null) known.AddRange(azureLines);
            }
            string account = graphIn != null && graphIn.SignedIn ? graphIn.Account : armIn != null && armIn.SignedIn ? armIn.Account : "";
            string tenant = tTenant.Text.Trim().Length > 0 ? tTenant.Text.Trim() : state.Tenant.Length > 0 ? state.Tenant : SignedTenant();
            return SetupAsk.Request(dest, account, tenant, known);
        }

        // Copy message to admin, beside a Sign in button, with the permissions that sign-in asks for.
        FlatButton AdminButton(string tenant, string clientId, string scopes)
        {
            FlatButton b = SmallButton(AdminConsent.CopyLabel, delegate { AdminCopy.Copy(tenant, clientId, scopes); note.Say(AdminConsent.Copied, false); });
            b.AutoWidth();
            b.Width += Dpi.S(8);
            return b;
        }

        // The buttons of a sign-in row: the message for the administrator until the sign-in has worked, then the rest.
        // The card of a sign-in that did not work has the button for that app already: it is on the page once.
        ButtonStrip SignInStrip(bool ready, string clientId, FlatButton admin, params Control[] rest)
        {
            List<Control> all = new List<Control>();
            bool onCard = problem != null && AdminConsent.IsFor(problem.Admin, clientId);
            if (!ready && !onCard) all.Add(admin);
            else admin.Dispose();
            all.AddRange(rest);
            return new ButtonStrip(all.ToArray());
        }

        protected override bool AdminAfterFailure
        {
            get { return false; }
        }

        void StartOver()
        {
            if (busy) return;
            run.StartOver();
            // The next customer has another tenant: nothing of this one's sign-ins, tenant or site goes along.
            DropSignIns();
            lastTenant = "";
            askGraph = askArm = true;
            tTenant.Text = tShare.Text = tSearch.Text = "";
            tenantOpen = mobileSignIn = changing = false;
            sameSeparate = "";
            shareProbe = null;
            devNames = null;
            tsSetup = null;
            tsState = null;
            tsCopy = null;
            tsConnectText = tsBoot = tsPlan = tsLast = "";
            tsHandMade = 0;
            resumed = false;
            plan = cplan = null;
            sKeep.Selected = Math.Max(0, Array.IndexOf(Retention.SessionChoices, state.SessionDays));
            sKeepLive.Selected = Math.Max(0, Array.IndexOf(Retention.LiveChoices, state.LiveDays));
            // Setting the choices back is not choosing them.
            state.KeepDays = state.LiveKeepDays = 0;
            storageLines = null;
            tenantLabel = "";
            tenantFull = tenantNameOf = "";
            suggested = "";
            asking = false;
            confirmed = "";
            chosen = null;
            found = null;
            tName.Text = "";
            pollText = "";
            where = SetupDestinations.Azure;
            Go(SetupWizard.Where);
        }

        void AdvancedMenu()
        {
            ContextMenuStrip m = Menus.New(theme);
            // A PC that never set up Hosted storage does not see it, and the two older ways to add a customer show only on a PC that used them.
            List<Customer> saved = new List<Customer>();
            try { saved = CustomerUi.Book.All; } catch (Exception) { }
            bool hostedSet = false;
            try { hostedSet = YourStorageUi.Load() != null; } catch (Exception) { }
            if (run.HostedOffered) Menus.Add(m, "Hosted storage…", delegate { Advanced("yourstorage"); });
            if (OldWays.AddCustomerUsed(run.HostedOffered && hostedSet, saved)) Menus.Add(m, "Add customer…", delegate { Advanced("addcustomer"); });
            if (OldWays.NewCustomerUsed(saved)) Menus.Add(m, "New customer with links…", delegate { Advanced("newcustomer"); });
            Menus.Add(m, "Agent in a task sequence…", delegate { Advanced("tsagent"); });
            if (ReceiverOffered()) Menus.Add(m, "Your own web server…", delegate { Advanced("receiver"); });
            Menus.Add(m, "Update the agents…", delegate { Advanced("publish"); });
            m.Show(bAdvanced, new Point(0, bAdvanced.Height));
        }

        void Advanced(string id)
        {
            After = id;
            Close();
        }

        // 2. Sign in
        void BuildSignIn(List<Control> l)
        {
            l.Add(new SectionTitle("Sign in"));
            List<string> need = NeededSignIns();
            // Once a sign-in has worked, what the account can do takes the room.
            if (problem == null && azureLines == null && intuneLines == null) l.Add(Row(Glyphs.Info, "How signing in works", need.Count > 1
                ? "Microsoft asks twice, once for Azure and once for Intune. Each button opens your browser. Signing in changes nothing. " + AdminConsent.FirstTime
                : "The button opens your browser to sign in. Signing in changes nothing. " + AdminConsent.FirstTime, null));
            if (need.Contains("azure"))
            {
                bArm.Text = AzureReady ? "Sign in again" : pending != null && armIn != null && !armIn.SignedIn ? PendingLabel : "Sign in";
                bArm.AutoWidth();
                bArm.Width += Dpi.S(8);
                bArm.Primary = !AzureReady;
                SettingRow azure = Row(Glyphs2.Sync, "1. Your Azure", armText.Length > 0 ? armText : "For the storage account that keeps the uploads. An account with Contributor on a subscription. " + SignInText.For(Arm.ClientId), SignInStrip(AzureReady, Arm.ClientId, AdminButton(ArmTenant(), Arm.ClientId, Arm.Scope), bArm));
                azure.WrapAccessory = true;
                l.Add(azure);
            }
            if (need.Contains("intune"))
            {
                bool azureFirst = need.Contains("azure") && !AzureReady;
                bGraph.Text = IntuneReady ? "Sign in again" : pending != null && graphIn != null && !graphIn.SignedIn ? PendingLabel : "Sign in";
                bGraph.AutoWidth();
                bGraph.Width += Dpi.S(8);
                bGraph.Primary = !IntuneReady && !azureFirst;
                string who = Dest == SetupDestinations.Intune ? "To read the customer's Autopilot devices."
                    : "To add the " + (run.HasAgent ? "agent" : "remediation") + " to the customer's Intune. An Intune Administrator, in the customer's tenant.";
                who = SetupWords.For(who, OwnOrg);
                string tenant = WantedTenant();
                string second = need.Contains("azure") ? "This is a second sign-in, under another app name, because Intune and Azure are two separate Microsoft apps. " : "";
                string desc = graphText.Length > 0 ? graphText : second + who + (tenant.Length > 0 ? " Tenant: " + tenant + "." : "") + " " + SignInText.For(null);
                string scopes = Dest == SetupDestinations.Intune ? MobileWizard.ReadScopes(GraphClient.Scope, Features.Mobile && gMobile.On) : IntuneSetup.Scopes;
                FlatButton admin = AdminButton(tenant, null, scopes);
                // Other tenant stays when signed in: it is how a sign-in that went to the wrong tenant is put right.
                ButtonStrip strip = tenantOpen ? SignInStrip(IntuneReady, null, admin, bGraph) : SignInStrip(IntuneReady, null, admin, bGraph, bTenant);
                SettingRow intune = Row(Glyphs2.Sync, (need.Contains("azure") ? "2. " : "") + SetupWords.For("The customer's Intune", OwnOrg), desc, strip);
                intune.WrapAccessory = true;
                l.Add(intune);
                if (Features.Mobile && Dest == SetupDestinations.Intune)
                    l.Add(Row(Glyphs2.Device, MobilePageText.ToggleTitle, MobilePageText.ToggleText + (IntuneReady && gMobile.On && !MobileAsked ? " Choose Sign in again to ask for them." : ""), gMobile));
                if (tenantOpen) l.Add(TenantRow());
                if (Dest == SetupDestinations.Azure && !IntuneReady)
                    l.Add(Row(Glyphs2.Help, "No Intune here?", "For task sequences in SCCM, skip this. Nothing is changed in Intune then.", bSkipIntune));
            }
            if (azureLines != null || intuneLines != null)
            {
                l.Add(new SectionTitle("What your account can do"));
                List<PreflightLine> all = new List<PreflightLine>();
                if (azureLines != null) all.AddRange(azureLines);
                if (intuneLines != null) all.AddRange(intuneLines);
                foreach (PreflightLine p in all) l.Add(PreflightRow(p));
                if (SetupPreflight.AnyMissing(all))
                {
                    string account = intuneLines != null && graphIn != null ? graphIn.Account : armIn != null ? armIn.Account : "";
                    string req = SetupPreflight.Request(account, all);
                    l.Add(new StatusCard(StatusCard.Kinds.Problem, "Something is missing", SetupPreflight.MissingText(Dest, all),
                        CopyButtonText("Copy request", "request", req)));
                }
            }
        }

        // The tenant to sign in to, opened by Other tenant.
        SettingRow TenantRow()
        {
            string known = KnownTenant();
            return Row(Glyphs.Shield, "Tenant", SetupWords.For("The customer's domain, such as contoso.onmicrosoft.com, when your account is a guest there.", OwnOrg)
                + (IntuneReady ? " Then choose Sign in again." : known.Length > 0 ? " Empty: " + known + ", the one in your list." : " Empty: the tenant of your account."), tTenant);
        }

        // The Intune sign-in of the Devices step, with the same buttons as on the Sign in step: the message for the
        // administrator, and another tenant.
        void IntuneSignInRows(List<Control> l, string text)
        {
            bGraph.Text = pending != null && graphIn != null ? PendingLabel : "Sign in";
            bGraph.AutoWidth();
            bGraph.Width += Dpi.S(8);
            bGraph.Primary = true;
            FlatButton admin = AdminButton(WantedTenant(), null, IntuneSetup.Scopes);
            SettingRow r = Row(Glyphs2.Sync, SetupWords.For("Sign in to the customer's Intune", OwnOrg), graphText.Length > 0 ? graphText : SetupWords.For(text, OwnOrg) + " Signing in changes nothing. " + AdminConsent.FirstTime,
                tenantOpen ? SignInStrip(false, null, admin, bGraph) : SignInStrip(false, null, admin, bGraph, bTenant));
            r.WrapAccessory = true;
            l.Add(r);
            if (tenantOpen) l.Add(TenantRow());
        }

        // The search for a group and what it found, right under the choice that needs it.
        void GroupRows(List<Control> l)
        {
            l.Add(Row(Glyphs.Search, "Find the group", searchText.Length > 0 ? searchText : "A word of the group's name, or empty for the first groups.", new ButtonStrip(tSearch, bSearch)));
            if (found == null) return;
            foreach (TenantGroup g in found)
            {
                if (l.Count > 60) break;
                TenantGroup pick = g;
                ChoiceCard c = new ChoiceCard(g.Name, g.Members);
                c.IsChosen = chosen != null && chosen.Id == g.Id;
                c.Chosen += delegate { chosen = pick; Later(); };
                l.Add(c);
            }
        }

        // A choice under "which devices": the page is drawn again, and the search box gets the keyboard, which also
        // brings it into view on a small screen.
        void PickTarget(string id)
        {
            state.Target = id;
            SaveState();
            Later();
            if (id == SetupWizard.TargetGroup) BeginInvokeSafe(delegate { if (IntuneReady && state.Step == SetupWizard.Devices && tSearch.CanFocus) tSearch.Focus(); });
        }

        FlatButton CopyButtonText(string label, string what, string text)
        {
            FlatButton b = CopyButton(what, delegate { return text; });
            b.Text = label;
            b.AutoWidth();
            b.Width += Dpi.S(8);
            return b;
        }

        SettingRow PreflightRow(PreflightLine p)
        {
            string desc = p.Detail;
            if (p.State == PreflightState.Missing && p.Ask.Length > 0) desc += "\nAsk for " + p.Ask + "." + (p.Who.Length > 0 ? " " + p.Who + (p.Who.EndsWith(".", StringComparison.Ordinal) ? "" : " can give it.") : "");
            SettingRow r = Row(p.State == PreflightState.Ok ? Glyphs.Shield : Glyphs.Info, p.Title, desc, null);
            r.Value = SetupPreflight.StateText(p.State);
            r.Marked = p.State == PreflightState.Missing;
            return r;
        }

        void SkipIntune()
        {
            run.ChooseWay(SetupWays.TaskSequence);
            intuneLines = null;
            Rebuild();
            Nav();
            if (CanLeave()) Next();
        }

        void SignInAzure()
        {
            if (busy && pending != null && armIn != null && !armIn.SignedIn) { ShowCode(pending); return; }
            if (busy) return;
            bool customer = CustomerPlace;
            string want = ArmTenant();
            // Signed in already, the button reads Sign in again: the token goes and the browser asks for the account.
            bool again = AzureReady || askArm;
            askArm = again;
            WebSignIn s = again ? SignIns.Again(web, Arm.ClientId, want, Arm.Scope) : SignIns.Get(web, Arm.ClientId, want, Arm.Scope);
            armIn = s;
            if (again) { armText = ""; azureLines = null; subs = null; }
            problem = null;
            List<AzureSubscription> got = null;
            List<PreflightLine> lines = null;
            string tid = "";
            signInDoing = customer ? "sign in to " + SetupWords.Whose(OwnOrg) + " Azure" : "sign in to Azure";
            signInRetry = SignInAzure;
            signInAdmin = AdminConsent.Message(s.Tenant, s.ClientId, s.Scopes);
            SignIn(s, delegate (string text) { armText = text; }, delegate
            {
                Arm a = ArmApi();
                if (customer)
                {
                    // The storage goes in the tenant of the customer: a sign-in that landed in another tenant is not used.
                    tid = AddCustomerRun.TenantOf(s.Token()) ?? "";
                    if (GraphClient.IsGuid(want) && !string.Equals(tid, want, StringComparison.OrdinalIgnoreCase))
                    {
                        // Not kept: Retry would use the same account again without asking.
                        SignIns.Forget(s);
                        throw new SetupException("The Azure sign-in went to the tenant " + (tid.Length > 0 ? tid : "that could not be read") + ", not to the customer's tenant " + want + ". Sign in again with an account of the customer's tenant, or a guest account there.");
                    }
                    try { run.CheckSignIn(tid); }
                    catch (SetupException) { SignIns.Forget(s); throw; }
                }
                got = a.Subscriptions();
                if (!customer) lines = SetupPreflight.Azure(a, got, got.Count > 0 ? got[0] : null);
            }, delegate
            {
                askArm = false;
                subs = got;
                if (customer)
                {
                    if (GraphClient.IsGuid(tid)) state.StorageTenant = tid;
                    cplan = null;
                    SaveState();
                }
                else
                {
                    azureLines = lines;
                    plan = null;
                }
                if (state.Step == SetupWizard.Storage) LookForStorage();
            }, delegate { armText = ""; armIn = null; askArm = again || CustomerPlace; signInFailed = true; });
        }

        void SignInIntune()
        {
            if (busy && pending != null && graphIn != null && !graphIn.SignedIn) { ShowCode(pending); return; }
            if (busy) return;
            bool read = Dest == SetupDestinations.Intune;
            bool mobileAsked = read && Features.Mobile && gMobile.On;
            mobileSignIn = mobileAsked;
            string scopes = read ? MobileWizard.ReadScopes(GraphClient.Scope, mobileAsked) : IntuneSetup.Scopes;
            // Signed in already, the button reads Sign in again. The kept token is forgotten, since a role given in the
            // meantime is only in a new one, and the browser asks for the account, since it may have been the wrong one.
            bool again = IntuneReady || askGraph;
            askGraph = again;
            if (again && graphIn != null) SignIns.Forget(graphIn);
            WebSignIn s = again ? SignIns.Again(web, null, WantedTenant(), scopes) : SignIns.Get(web, null, WantedTenant(), scopes);
            graphIn = s;
            if (again) { graphText = ""; intuneLines = null; }
            tenantChecked = "";
            problem = null;
            found = null;
            chosen = null;
            List<PreflightLine> lines = null;
            bool makesGroup = state.Target == SetupWizard.TargetAutopilot || state.Target.Length == 0;
            signInDoing = "sign in to Intune";
            signInRetry = SignInIntune;
            signInAdmin = AdminConsent.Message(s.Tenant, s.ClientId, s.Scopes);
            string named = null;
            SignIn(s, delegate (string text) { graphText = text; }, delegate
            {
                string token = s.Token();
                named = SetupWizard.TenantName(web, token);
                Func<int> probe = delegate { return web.Send(WebCall.Json("GET", read ? SetupWizard.DevicesProbe : SetupWizard.ScriptsProbe, token, null)).Status; };
                lines = read ? MobileWizard.Lines(mobileAsked, token, probe) : SetupPreflight.Intune(token, probe, makesGroup);
            }, delegate
            {
                askGraph = false;
                intuneLines = lines;
                string tid = SignedTenantId();
                if (!string.IsNullOrEmpty(named)) { tenantFull = named; tenantLabel = SetupWizard.DomainLabel(named); tenantNameOf = tid; }
                graphText = SetupWords.SignedIn(s.Account, named, tid);
                MovedTenant(tid);
            }, delegate { graphText = ""; graphIn = null; signInFailed = true; });
        }

        // Signed in to another tenant than before: what was read and made in the earlier one is not this customer's.
        void MovedTenant(string tid)
        {
            bool moved = lastTenant.Length > 0 && !string.Equals(lastTenant, tid, StringComparison.OrdinalIgnoreCase);
            lastTenant = tid;
            if (run.SignedInElsewhere(tid))
            {
                moved = true;
                if (run.LeftBehind.Length > 0) note.Say(SetupWizardRun.LeftBehindText(run.LeftBehind), false);
            }
            if (moved)
            {
                cplan = null;
                storageLines = null;
                // The name this window filled in was that tenant's; one the person typed stays.
                if (!state.CustomerDone && tName.Text.Trim() == suggested) tName.Text = "";
            }
            if (CustomerPlace && !AzureReady) { armIn = null; armText = ""; }
        }

        // The tenant of the Intune sign-in, as the customer keeps it: the tenant that was typed, else the tenant ID of the
        // token. The domain of the account is used only when the token does not say: for a guest it is another tenant.
        string SignedTenant()
        {
            if (!IntuneReady) return "";
            // The tenant this sign-in was asked for, not what the box holds now.
            if (!SameTenant(graphIn.Tenant, "") && !SameTenant(graphIn.Tenant, "common")) return graphIn.Tenant;
            string tid = SignedTenantId();
            return tid.Length > 0 ? tid : SetupWizard.DomainOf(graphIn.Account);
        }

        string SignedTenantId()
        {
            if (!IntuneReady) return "";
            // The token held now: renewing it would ask the network on the window's thread, and the tenant does not change.
            try { return AddCustomerRun.TenantOf(graphIn.HeldToken()) ?? ""; }
            catch (Exception) { return ""; }
        }

        Arm ArmApi()
        {
            Arm a = new Arm(web, armIn.Token);
            if (demo) a.Pause = delegate { };
            return a;
        }

        // 3. Storage
        void BuildStorage(List<Control> l)
        {
            l.Add(new SectionTitle("Where the devices' data is kept"));
            if (!state.CustomerDone) AddPlaceCards(l);
            if (CustomerPlace) { BuildCustomerStorage(l); return; }
            OwnStorage own = run.Own;
            if (own != null && storageCheck != null && storageCheck.Gone && !storageCheck.Confirmed)
            {
                FlatButton ask = SmallButton(AzureReady ? "Ask Azure" : "Sign in to Azure", delegate { StorageAgain(); });
                FlatButton look = SmallButton("Look again", delegate { storageCheck = null; StorageReach.Reset(); CheckStorage(); });
                l.Add(new StatusCard(StatusCard.Kinds.Problem, "DNS cannot find the storage account " + own.Account, storageCheck.Why + "\n\nTrackVice forgets the saved storage only when Azure says the account is gone: a DNS filter, a private endpoint or a wrong DNS answer can hide a healthy account. Sign in to Azure to ask, or Look again.\n" + storageCheck.CustomersLine, ask, look));
                AddMadeRows(l, SetupWizard.Storage);
                return;
            }
            if (own != null && storageCheck != null && storageCheck.Confirmed)
            {
                FlatButton again = SmallButton("Set up storage again", delegate { StorageAgain(); });
                again.Primary = true;
                FlatButton look = SmallButton("Look again", delegate { storageCheck = null; StorageReach.Reset(); CheckStorage(); });
                l.Add(new StatusCard(StatusCard.Kinds.Problem, storageCheck.Headline, storageCheck.Why + "\n\nSet up storage again finds or makes a storage account. Look again checks once more, for example after a restore in the Azure portal.\n" + storageCheck.CustomersLine, again, look));
                return;
            }
            if (own != null)
            {
                string checkedText = storageCheck == null ? "" : storageCheck.Health == StorageHealth.Ok ? " Checked just now: it is there." : storageCheck.Health == StorageHealth.Unreachable ? " Could not be checked: " + storageCheck.Why : "";
                l.Add(Row(Glyphs2.Folder, "Hosted storage is set up", "Storage account " + own.Account + (own.Region.Length > 0 ? " in " + own.Region : "") + ". Every customer uses it, each with a private space of its own." + checkedText, null));
                AddMadeRows(l, SetupWizard.Storage);
                return;
            }
            if (!AzureReady)
            {
                ArmButton();
                SettingRow yours = Row(Glyphs2.Sync, "Sign in to your Azure", armText.Length > 0 ? armText : "For the storage account in your own subscription. An account with Contributor on a subscription. " + SignInText.For(Arm.ClientId), SignInStrip(false, Arm.ClientId, AdminButton(ArmTenant(), Arm.ClientId, Arm.Scope), bArm));
                yours.WrapAccessory = true;
                l.Add(yours);
                return;
            }
            if (plan == null)
            {
                l.Add(Row(Glyphs2.Sync, "Looking for Hosted storage", busy ? "Reading your subscriptions..." : "Not read yet.", busy ? null : SmallButton("Look again", delegate { FindStorage(); })));
                return;
            }
            if (plan.Subscription == null)
            {
                l.Add(new StatusCard(StatusCard.Kinds.Problem, "No Azure subscription", plan.Problem()));
                return;
            }
            PlanRows(l, plan);
            AddMadeRows(l, SetupWizard.Storage);
        }

        // The plan of the storage with Change, and the boxes Change opens.
        // The row at the top of the Storage step, kept so the names typed below show in it at once.
        SettingRow planRow;

        static string PlanText(StoragePlan p)
        {
            return string.Join("\n", p.Lines().ToArray()) + (p.FoundWhy.Length > 0 ? "\n" + p.FoundWhy : "");
        }

        void RefreshPlanRow(StoragePlan p)
        {
            if (planRow == null || planRow.IsDisposed || p == null) return;
            string title = p.Headline, text = PlanText(p);
            if (planRow.Title == title && planRow.Desc == text) return;
            planRow.Title = title;
            planRow.Desc = text;
            planRow.Invalidate();
            Relayout();
        }

        void PlanRows(List<Control> l, StoragePlan p)
        {
            bChange.Text = changing ? StorageSummary.DoneButton : "Change";
            bChange.AutoWidth();
            bChange.Width += Dpi.S(8);
            planRow = Row(Glyphs2.Folder, p.Headline, PlanText(p), bChange);
            l.Add(planRow);
            if (!changing) return;
            FillChange();
            l.Add(Row(Glyphs2.Settings, "Subscription", p.ForCustomer && !p.OwnOrganization ? "The customer's subscription where the storage account is." : "Where the storage account is.", cSub));
            l.Add(Row(Glyphs2.Apps, "Storage account", "Pick one that is there, or type a new name: 3 to 24 lowercase letters and digits.", cAccountBox()));
            if (p.Existing == null)
            {
                l.Add(Row(Glyphs2.Folder, "Resource group", "Pick one, or type a new name.", cGroup));
                l.Add(Row(Glyphs.Info, "Region", p.ForCustomer && !p.OwnOrganization ? "Where the customer's data is kept." : "Where the data is kept.", cRegion));
            }
        }

        void ArmButton()
        {
            bArm.Text = AzureReady ? "Sign in again" : pending != null && armIn != null && !armIn.SignedIn ? PendingLabel : "Sign in";
            bArm.AutoWidth();
            bArm.Width += Dpi.S(8);
            bArm.Primary = !AzureReady;
        }

        // The customer is the organization of the person setting up: the same tenant as Hosted storage, or "My own
        // organization" on the welcome page (SetupWords.OwnOrganization). The Storage step and the top line then name
        // no customer.
        bool OwnOrg
        {
            get
            {
                string tid = SignedTenantId();
                if (tid.Length == 0) tid = state.ConfirmedTenant.Length > 0 ? state.ConfirmedTenant : state.StorageTenant;
                OwnStorage own = run.Own;
                return SetupWords.OwnOrganization(tid, own != null ? own.Tenant : "", audience);
            }
        }

        // Prefs GettingStarted.AudiencePref, read when the window opens; the demo sets it for --select storage-own.
        string audience;

        // The two places for the data of an Azure customer. Customer storage comes first and is the default.
        void AddPlaceCards(List<Control> l)
        {
            List<ChoiceCard> group = new List<ChoiceCard>();
            bool ownOrg = OwnOrg;
            bool offered = run.HostedOffered;
            string[] t = SetupWords.PlaceCard(SetupWizard.PlaceCustomer, ownOrg), y = SetupWords.PlaceCard(SetupWizard.PlaceYours, ownOrg, offered);
            ChoiceCard theirs = new ChoiceCard(t[0], t[1]);
            ChoiceCard yours = new ChoiceCard(y[0], y[1]);
            theirs.IsChosen = CustomerPlace;
            yours.IsChosen = !CustomerPlace;
            theirs.Group = yours.Group = group;
            group.Add(theirs);
            group.Add(yours);
            theirs.Chosen += delegate { ChoosePlace(SetupWizard.PlaceCustomer); };
            yours.Chosen += delegate { ChoosePlace(SetupWizard.PlaceYours); };
            l.Add(theirs);
            // A PC that never set up Hosted storage is not shown it at all.
            if (offered) l.Add(yours);
        }

        void ChoosePlace(string place)
        {
            if (busy || state.Place == place) return;
            try { run.ChoosePlace(place); }
            catch (SetupException ex) { note.Say(ex.Message, true); return; }
            problem = null;
            retry = null;
            changing = false;
            SaveState();
            // The card that was clicked is thrown away by the new page, so the page is drawn after the click.
            if (!IsHandleCreated) { LookForStorage(); Rebuild(); Nav(); return; }
            BeginInvokeSafe(delegate { LookForStorage(); Rebuild(); Nav(); });
        }

        // Finds what the chosen place has, when the sign-in it needs is there: the account in the customer's Azure, or
        // Hosted storage, which is checked before it is trusted.
        void LookForStorage()
        {
            if (busy || state.Step != SetupWizard.Storage || Dest != SetupDestinations.Azure) return;
            PickArm();
            if (CustomerPlace)
            {
                if (!state.StorageDone && cplan == null && AzureReady) FindCustomerStorage();
                return;
            }
            if (run.Own == null && plan == null && AzureReady) FindStorage();
            else if (run.Own != null && storageCheck == null) CheckStorage();
        }

        // The storage in the customer's own Azure: sign in to its tenant, the account found or made, and what the account
        // may do there.
        void BuildCustomerStorage(List<Control> l)
        {
            if (state.StorageDone)
            {
                l.Add(Row(Glyphs2.Folder, OwnOrg ? "Your organization's storage is set up" : "Customer storage is set up", "Storage account " + state.StorageAccount + " in " + SetupWords.Whose(OwnOrg) + " Azure. Its devices send their progress there and download TrackVice from there.", null));
                AddMadeRows(l, SetupWizard.Storage);
                if (run.LinksInUse && !busy)
                {
                    FlatButton make = SmallButton("Make new links…", delegate { MakeNewLinks(); });
                    l.Add(Row(Glyphs2.Sync, "Make new links", "Only when the old links must stop, for example after a leak. " + RotationWords.Warning, make));
                }
                return;
            }
            if (!AzureReady)
            {
                ArmButton();
                string tenant = ArmTenant();
                bool ownOrg = OwnOrg;
                string where = SignedTenantId().Length > 0 ? "In " + (ownOrg ? "your organization's" : "the customer's") + " tenant " + tenant + ", the one of the Intune sign-in. " : tenant.Length > 0 ? "In the tenant " + tenant + ". " : "In the tenant of the account you use; type the customer's tenant below when your account is a guest there. ";
                SettingRow need = Row(Glyphs.Shield, "You need", ownOrg ? OwnRole : CustomerRole, ownOrg ? null : RequestButton(SetupAsk.ButtonLabel));
                need.WrapAccessory = true;
                l.Add(need);
                // Intune was the first sign-in: why Microsoft asks again.
                string again = IntuneReady ? "This is a second sign-in: Intune and Azure are two separate Microsoft apps, and the storage is in Azure. " : "";
                SettingRow sign = Row(Glyphs2.Sync, ownOrg ? "Sign in to your organization's Azure" : "Sign in to the customer's Azure", armText.Length > 0 ? armText : again + where + SignInText.For(Arm.ClientId) + " " + AdminConsent.FirstTime, SignInStrip(false, Arm.ClientId, AdminButton(tenant, Arm.ClientId, Arm.Scope), bArm));
                sign.WrapAccessory = true;
                l.Add(sign);
                if (SignedTenantId().Length == 0) l.Add(Row(Glyphs.Shield, "Tenant", (ownOrg ? "Your" : "The customer's") + " domain, such as contoso.onmicrosoft.com, or its tenant ID. Empty: " + (KnownTenant().Length > 0 ? KnownTenant() + ", the one in your list." : "the tenant of your account."), tTenant));
                AddMadeRows(l, SetupWizard.Storage);
                return;
            }
            if (cplan == null)
            {
                l.Add(Row(Glyphs2.Sync, "Looking for the storage in " + SetupWords.Whose(OwnOrg) + " Azure", busy ? "Reading " + SetupWords.Whose(OwnOrg) + " subscriptions..." : "Not read yet.", busy ? null : SmallButton("Look again", delegate { FindCustomerStorage(); })));
                return;
            }
            if (cplan.Subscription == null)
            {
                l.Add(new StatusCard(StatusCard.Kinds.Problem, "No Azure subscription in " + SetupWords.Whose(OwnOrg) + " tenant", cplan.Problem() + "\n" + NoSubscriptionText(OwnOrg, run.HostedOffered), SmallButton("Look again", delegate { FindCustomerStorage(); })));
                return;
            }
            cplan.OwnOrganization = OwnOrg;
            cplan.RetentionDays = state.SessionDays;
            if (StorageSummary.Folded(cplan, changing))
            {
                // The default is one sentence: what will be made. Change opens the settings as they always were.
                bChange.Text = StorageSummary.ChangeButton;
                bChange.AutoWidth();
                bChange.Width += Dpi.S(8);
                planRow = null;
                l.Add(Row(Glyphs2.Folder, StorageSummary.Title(cplan), StorageSummary.Sentence(cplan) + (cplan.FoundWhy.Length > 0 ? "\n" + cplan.FoundWhy : ""), bChange));
            }
            else
            {
                PlanRows(l, cplan);
                l.Add(Row(Glyphs2.Clock, "Keep sessions and logs", "How long each device's session and logs are kept. The device list and reports reach back as far. " + Retention.UserNote, sKeep));
                l.Add(Row(Glyphs2.Clock, "Keep Live view summaries", "Used once live view is turned on for the customer.", sKeepLive));
                StorageNames(l);
            }
            if (storageLines != null)
                foreach (PreflightLine p in storageLines)
                    if (p.Id == "storage" || p.Id == "provider") l.Add(PreflightRow(p));
            if (storageLines != null && SetupPreflight.AnyMissing(storageLines) && !(deniedStorage && problem != null))
            {
                string label = OwnOrg ? "Copy request" : SetupAsk.ButtonLabel;
                FlatButton ask = OwnOrg ? CopyButtonText(label, "request", SetupPreflight.Request(armIn != null ? armIn.Account : "", storageLines, state.StorageTenant)) : RequestButton(label);
                l.Add(new StatusCard(StatusCard.Kinds.Problem, OwnOrg ? "Ask for the role" : "Ask the customer for the role", "Ask for what is marked Missing" + (run.HostedOffered ? ", or choose Hosted storage above" : "") + ". " + label + " puts a message with what to do on the clipboard.", ask));
            }
            AddMadeRows(l, SetupWizard.Storage);
        }

        public const string CustomerRole = "The Azure role Contributor on the subscription, or on a resource group that already exists, for an account in the customer's tenant or a guest account there. For a storage account that is there, Storage Account Contributor on it is enough.";
        public const string OwnRole = "The Azure role Contributor on the subscription, or on a resource group that already exists, for an account in your tenant. For a storage account that is there, Storage Account Contributor on it is enough.";
        public const string OwnNoSubscription = "If your organization has no Azure subscription, make one in the Azure portal (pay as you go), or choose Hosted storage above.";
        public const string NoSubscription = "If the customer has no Azure subscription, they can make one in the Azure portal (pay as you go), or choose Hosted storage above.";

        // Without "or choose Hosted storage above" while Hosted storage is not offered.
        static string NoSubscriptionText(bool ownOrg, bool hostedOffered)
        {
            string t = ownOrg ? OwnNoSubscription : NoSubscription;
            return hostedOffered ? t : t.Replace(", or choose Hosted storage above.", ".");
        }

        void FindCustomerStorage()
        {
            if (busy || !AzureReady) return;
            StoragePlan got = null;
            List<PreflightLine> lines = null;
            string found = null;
            string name = state.Customer.Length > 0 ? state.Customer : tName.Text.Trim();
            WebSignIn graph = IntuneReady ? graphIn : null;
            string intuneAccount = graph != null ? graph.Account : "", azureAccount = armIn.Account;
            OwnStorage own = run.Own;
            List<Customer> all = new List<Customer>(book.All);
            string whose = SetupWords.Whose(OwnOrg);
            NamingPattern pattern = NamingStyle;
            run.FillNamesFromCustomer();
            string tenantOfGraph = SignedTenantId();
            List<SetupName> kept = new List<SetupName>(state.Names);
            Step("Looking for the storage in " + whose + " Azure...", "look for the storage in " + whose + " Azure", delegate
            {
                Arm a = ArmApi();
                List<AzureSubscription> s = a.Subscriptions();
                string tenantName = null;
                if (SetupStorage.CustomerLabel(name).Length == 0 && graph != null)
                {
                    try { tenantName = SetupWizard.TenantName(web, graph.Token()); }
                    catch (Exception) { tenantName = null; }
                }
                got = SetupStorage.PlanForCustomer(a, s, own, all, SetupWizard.StorageHint(name, tenantName, intuneAccount, azureAccount), pattern, kept);
                lines = SetupStorage.Checked(a, s, got);
                found = tenantName;
            }, delegate
            {
                cplan = got; subs = got.Subscriptions; storageLines = lines; changing = false;
                // On the window's thread, and only for the sign-in the name was read with.
                if (found != null && ReferenceEquals(graph, graphIn)) { tenantLabel = SetupWizard.DomainLabel(found); tenantFull = found; tenantNameOf = tenantOfGraph; }
            });
        }

        // The label of the customer's domain, read from its tenant, for the name of the customer.
        string tenantLabel = "";

        ComboBox accountBox;

        ComboBox cAccountBox()
        {
            if (accountBox == null)
            {
                accountBox = Combo(220, false);
                accountBox.SelectedIndexChanged += delegate { if (!filling) TakeChanges(); };
                accountBox.Leave += delegate { if (!filling) TakeChanges(); };
            }
            return accountBox;
        }

        // The plan of the place chosen: the customer's own Azure or Hosted storage.
        StoragePlan ActivePlan
        {
            get { return CustomerPlace ? cplan : plan; }
        }

        void FillChange()
        {
            StoragePlan plan = ActivePlan;
            if (plan == null) return;
            filling = true;
            cSub.Items.Clear();
            foreach (AzureSubscription s in plan.Subscriptions) cSub.Items.Add(s);
            if (plan.Subscription != null) cSub.SelectedItem = plan.Subscription;
            ComboBox a = cAccountBox();
            a.Items.Clear();
            foreach (AzureAccount x in plan.Accounts) a.Items.Add(x.Name);
            a.Text = plan.Existing != null ? plan.Existing.Name : plan.AccountName;
            cGroup.Items.Clear();
            foreach (string g in plan.Groups) cGroup.Items.Add(g);
            cGroup.Text = plan.ResourceGroup;
            cRegion.Text = plan.Region;
            filling = false;
        }

        // Reads the boxes of Change into the plan.
        void TakeChanges()
        {
            StoragePlan plan = ActivePlan;
            if (plan == null || plan.Ready || accountBox == null) return;
            string name = (accountBox.Text ?? "").Trim().ToLowerInvariant();
            AzureAccount there = null;
            foreach (AzureAccount x in plan.Accounts) if (string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase)) there = x;
            if (there != null)
            {
                plan.Existing = there;
                plan.ResourceGroup = there.ResourceGroup ?? "";
                plan.NewGroup = false;
                plan.FoundWhy = "";
            }
            else
            {
                plan.Existing = null;
                plan.AccountName = name;
                string g = (cGroup.Text ?? "").Trim();
                if (g.Length > 0) plan.ResourceGroup = g;
                bool known = false;
                foreach (string x in plan.Groups) if (string.Equals(x, plan.ResourceGroup, StringComparison.OrdinalIgnoreCase)) known = true;
                plan.NewGroup = !known;
                string region = (cRegion.Text ?? "").Trim().ToLowerInvariant().Replace(" ", "");
                bool otherRegion = region.Length > 0 && region != plan.Region;
                if (region.Length > 0) plan.Region = region;
                if (plan.Names != null && otherRegion)
                {
                    // A name with the region in it, such as the CAF resource group, follows the region unless it was typed.
                    plan.SyncNames();
                    plan.Names.Resuggest(plan.NameContext());
                    plan.TakeNames();
                }
            }
            plan.SyncNames();
        }

        void SubscriptionChanged()
        {
            AzureSubscription s = cSub.SelectedItem as AzureSubscription;
            StoragePlan p = ActivePlan;
            if (s == null || p == null || p.Subscription == s || busy) return;
            p.Subscription = s;
            string account = armIn != null ? armIn.Account : "";
            string yours = run.Own != null ? run.Own.Account : "";
            List<PreflightLine> lines = null;
            Step("Reading " + s.Name + "...", "read the subscription", delegate
            {
                Arm a = ArmApi();
                try { p.Accounts = a.StorageAccounts(s.Id); }
                catch (SetupException ex)
                {
                    List<AzureAccount> inGroups = ex.Status == 403 ? a.StorageAccountsInGroups(s.Id) : null;
                    if (inGroups == null) throw;
                    p.Accounts = inGroups;
                }
                p.ReadErrors.Remove(s.Id ?? "");
                if (p.ForCustomer)
                {
                    // Hosted storage is never offered as the customer's account.
                    p.Accounts.RemoveAll(delegate (AzureAccount x) { return string.Equals(x.Name, yours, StringComparison.OrdinalIgnoreCase); });
                    SetupStorage.NamesFrom(a, p, p.Customer);
                    lines = SetupStorage.Checked(a, p.Subscriptions, p);
                }
                else SetupStorage.Names(a, p, account);
            }, delegate { if (p.ForCustomer) storageLines = lines; FillChange(); });
        }

        void FindStorage()
        {
            if (busy || !AzureReady) return;
            StoragePlan got = null;
            List<AzureSubscription> have = subs;
            string account = armIn.Account;
            OwnStorage own = run.Own;
            Step("Looking for Hosted storage...", "look for Hosted storage", delegate
            {
                Arm a = ArmApi();
                List<AzureSubscription> s = have ?? a.Subscriptions();
                got = SetupStorage.Plan(a, s, own, book.All, account);
            }, delegate { plan = got; changing = false; });
        }

        // Is the saved storage still there? Azure is asked when signed in, else DNS. Gone: back to the Storage step.
        void CheckStorage()
        {
            if (busy || run.Own == null) return;
            StorageCheck got = null;
            Arm arm = AzureReady ? ArmApi() : null;
            Step("Checking Hosted storage...", "check Hosted storage", delegate { got = run.CheckStorage(arm); }, delegate
            {
                storageCheck = got;
                bool again = againAfterCheck;
                againAfterCheck = false;
                if (again && got != null && got.Confirmed) { StorageAgain(); return; }
                if (got != null && got.Gone && state.Step != SetupWizard.Storage) { Go(SetupWizard.Storage); return; }
                Rebuild();
                Nav();
            });
        }

        // Forgets the saved storage on this PC after a question that names what is forgotten, then finds or makes one.
        void StorageAgain()
        {
            if (busy) return;
            OwnStorage own = run.Own;
            if (own != null && (storageCheck == null || !storageCheck.Confirmed))
            {
                // Only Azure Resource Manager may say the account is gone: sign in, or ask it now, then come back here.
                storageCheck = null;
                problem = null;
                retry = null;
                if (!AzureReady) { Go(SetupWizard.SignIn); note.Say("Sign in to Azure: TrackVice asks Azure whether the storage account is gone before it forgets it.", false); return; }
                againAfterCheck = true;
                CheckStorage();
                return;
            }
            if (own != null)
            {
                string q = SetupWizardRun.ForgetText(own, storageCheck) + "\n\nForget it and set up storage again?";
                bool yes = demo || MessageBox.Show(this, q, "Set up storage again", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
                if (!yes) return;
                if (!run.ForgetStorage(storageCheck)) { Rebuild(); Nav(); return; }
            }
            storageCheck = null;
            plan = null;
            problem = null;
            retry = null;
            SaveState();
            if (!AzureReady) { Go(SetupWizard.SignIn); return; }
            Go(SetupWizard.Storage);
        }

        void TakeStorage()
        {
            if (CustomerPlace) { TakeCustomerStorage(); return; }
            OwnStorage own = run.Own;
            if (own != null && storageCheck != null && storageCheck.Confirmed) { Rebuild(); Nav(); return; }
            if (own != null)
            {
                run.RunStorage(null, null, null, null);
                Go(SetupWizard.Next(Dest, SetupWizard.Storage));
                return;
            }
            if (plan == null) { FindStorage(); return; }
            if (changing) { TakeChanges(); changing = false; }
            string p = plan.Problem();
            if (p != null) { problem = SetupErrorMap.Explain(new SetupException(p), "set up the storage"); retry = null; Rebuild(); note.Say(problem.What, true); return; }
            Arm arm = ArmApi();
            StoragePlan pl = plan;
            byte[] exe = Exe();
            string version = Version();
            Step("Setting up the storage. This takes about a minute...", "set up the storage", delegate { run.RunStorage(arm, pl, exe, version); }, delegate
            {
                Go(SetupWizard.Next(Dest, SetupWizard.Storage));
            });
        }

        // New links for an account in use, behind the warning; then the Storage step runs again.
        void MakeNewLinks()
        {
            if (busy || !run.LinksInUse) return;
            string who = state.Customer.Length > 0 ? state.Customer : "this customer";
            if (!demo && MessageBox.Show(this, RotationWords.Ask(who, state.StorageAccount), "Make new links", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.OK) return;
            if (!run.MakeNewLinksInstead()) return;
            SaveState();
            TakeCustomerStorage();
        }

        void TakeCustomerStorage()
        {
            if (state.StorageDone) { Go(SetupWizard.Next(Dest, SetupWizard.Storage)); return; }
            if (!AzureReady) { SignInAzure(); return; }
            if (cplan == null) { FindCustomerStorage(); return; }
            if (changing) { TakeChanges(); changing = false; }
            string p = cplan.Problem();
            if (p != null)
            {
                problem = SetupErrorMap.Explain(new SetupException(p), "set up the storage");
                // The accounts could not be read: Retry reads them again, and nothing is made before that.
                retry = cplan.LookAgain ? (Action)delegate { cplan = null; FindCustomerStorage(); } : null;
                Rebuild();
                note.Say(problem.What, true);
                return;
            }
            // The tenant the storage is made in is the one of this Azure sign-in: the run compares it with the customer's.
            string inTenant = ArmSignedTenantId();
            if (GraphClient.IsGuid(inTenant)) state.StorageTenant = inTenant;
            run.SignedTenantId = SignedTenantId();
            Arm arm = ArmApi();
            StoragePlan pl = cplan;
            byte[] exe = Exe();
            string version = Version();
            string whose = SetupWords.Whose(OwnOrg);
            Step("Setting up the storage in " + whose + " Azure. This takes about a minute...", "set up the storage in " + whose + " Azure", delegate { run.RunCustomerStorage(arm, pl, exe, version); }, delegate
            {
                Go(SetupWizard.Next(Dest, SetupWizard.Storage));
            });
        }

        byte[] Exe()
        {
            if (demo) return Encoding.ASCII.GetBytes("MZ TrackVice demo");
            try { return File.ReadAllBytes(Program.Location); }
            catch (Exception) { return null; }
        }

        string Version()
        {
            return demo ? Program.Version : YourStorageUi.RunningVersion;
        }

        // 3. File share
        void BuildShare(List<Control> l)
        {
            l.Add(new SectionTitle("File share"));
            l.Add(Row(Glyphs.Info, "What this is", "A folder on a file server. Devices copy TrackVice from it and write their progress to it, as their computer account. They must reach it during setup.", null));
            l.Add(Row(Glyphs2.Folder, "Path", "Such as " + ShareStorage.Example + ". TrackVice writes a test file to check it.", tShare));
            ShareCheckRow(l);
            FlatButton perms = CopyButton("commands for the path above", delegate
            {
                string path = tShare.Text.Trim();
                return ShareStorage.PathProblem(path) == null ? ShareStorage.IcaclsText(ShareStorage.Normalize(path)) : "";
            });
            perms.Text = "Copy commands";
            perms.AutoWidth();
            perms.Width += Dpi.S(8);
            l.Add(Row(Glyphs.Shield, "Permissions", "Devices may add files there, not read them. Copy the commands for this path and run them on the file server as an administrator.", perms));
            AddMadeRows(l, SetupWizard.Storage);
        }

        void ShareAgain()
        {
            string path = state.Share;
            byte[] exe = Exe();
            string version = Version();
            Step("Checking the share...", "use the share", delegate { run.RunShare(path, exe, version); }, delegate { Rebuild(); Nav(); });
        }

        void TakeShare()
        {
            string path = tShare.Text.Trim();
            byte[] exe = Exe();
            string version = Version();
            Step("Checking the share...", "use the share", delegate { run.RunShare(path, exe, version); }, delegate
            {
                tShare.Text = state.Share;
                Go(SetupWizard.Next(Dest, SetupWizard.Storage));
            });
        }

        // 4. Customer
        void BuildCustomer(List<Control> l)
        {
            l.Add(new SectionTitle("Customer"));
            SameCard(l);
            l.Add(Row(Glyphs2.Device, "Name", "Shown at the top of the device lists. For your own organization, use its name.", tName));
            VaultNameRow(l);
            string signed = run.UsesSignedTenant ? SignedTenant() : "";
            if (signed.Length > 0)
            {
                // By name when it could be read: nobody knows a tenant by its ID.
                string named = tenantFull.Length > 0 && string.Equals(tenantNameOf, SignedTenantId(), StringComparison.OrdinalIgnoreCase) ? tenantFull : "";
                SettingRow t = Row(Glyphs.Shield, "Tenant", (named.Length > 0 ? named + "\nTenant ID: " + SignedTenantId() + "\n" : "") + "The one you signed in to" + (string.IsNullOrEmpty(graphIn.Account) ? "." : ", as " + graphIn.Account + "."), null);
                if (named.Length == 0) t.Value = signed;
                l.Add(t);
            }
            else if (state.Tenant.Length > 0)
            {
                SettingRow t = Row(Glyphs.Shield, "Tenant", "From the earlier sign-in.", null);
                t.Value = state.Tenant;
                l.Add(t);
            }
            else l.Add(Row(Glyphs.Shield, "Tenant (optional)", (OwnOrg ? "Your" : "The customer's") + " domain, such as contoso.onmicrosoft.com, or its tenant ID. TrackVice fills it in when you sign in to Intune.", tTenant));
            tenantBoxShown = signed.Length == 0 && state.Tenant.Length == 0;
            if (asking)
            {
                Customer have = book.Find(tName.Text.Trim());
                string name = have != null ? have.Name : tName.Text.Trim();
                FlatButton update = SmallButton("Update " + name, delegate { confirmed = name; asking = false; Next(); });
                update.Primary = true;
                FlatButton another = SmallButton("Choose another name", delegate { asking = false; Rebuild(); Nav(); tName.Focus(); tName.SelectAll(); });
                l.Add(new StatusCard(StatusCard.Kinds.Note, name + " is in your list already", "Its devices send their progress somewhere else. Update moves it here: devices with the old script stop sending until they get the new one.", update, another));
            }
            else
            {
                string n = tName.Text.Trim();
                if (n.Length > 0 && book.Find(n) != null && run.Situation(n) == CustomerSituation.Reuse)
                    l.Add(new StatusCard(StatusCard.Kinds.Note, book.Find(n).Name + " is in your list", Dest == SetupDestinations.Azure && state.CustomerDone ? "Its customer code is kept. Nothing new is made." : "TrackVice uses it and fills in what is missing."));
            }
            l.Add(Row(Glyphs.Info, "What this makes", CustomerPlan(), null));
            AddMadeRows(l, SetupWizard.Customer);
        }

        string CustomerPlan()
        {
            if (Dest == SetupDestinations.Intune) return "The customer in your list, with its tenant. Nothing is installed and nothing is changed in Intune.";
            if (!run.HasAgent) return "The customer in your list, with its tenant.";
            if (Dest == SetupDestinations.Share) return "The customer in your list, reading the share, and the script for its devices, saved on this PC.";
            if (CustomerPlace) return SetupMakes.InCustomerAzure(state.StorageAccount);
            OwnStorage own = run.Own;
            return SetupMakes.InHosted(own != null ? own.Account : "");
        }

        string SuggestedName()
        {
            // The name of the tenant, read with the sign-in; else the domain of the customer's tenant, read for its
            // storage, which is right for a guest account too; else the domain of the account.
            DropOtherTenantName();
            suggested = CustomerNameIdea.For(state.Customer, tenantFull, tenantLabel, IntuneReady ? graphIn.Account : "");
            return suggested;
        }

        void TakeCustomer()
        {
            string name = tName.Text.Trim();
            string p = run.NameProblem(name);
            if (p != null) { note.Say(p, true); return; }
            // A share writes nothing to Intune: an Intune sign-in made earlier in this TrackVice says nothing about the
            // customer's tenant there, so it is not used and asks no question. The tenant box is what counts.
            bool fromSignIn = run.UsesSignedTenant;
            string tenant = fromSignIn ? SignedTenant() : "";
            Customer kept = book.Find(name);
            run.SignedTenantId = fromSignIn ? SignedTenantId() : "";
            if (run.NeedsTenantConfirm(name)) { AskTenant(name, TakeCustomer); return; }
            if (kept != null && !Customer.Blank(kept.Tenant) && run.SignedTenantId.Length > 0 && !string.Equals(tenantChecked, name, StringComparison.OrdinalIgnoreCase))
            {
                // Before any question: a customer of another tenant is refused at once.
                Step("Checking the tenant of " + kept.Name + "...", "add " + kept.Name, delegate { run.CheckTenant(name); }, delegate
                {
                    tenantChecked = name;
                    BeginInvokeSafe(TakeCustomer);
                    if (!IsHandleCreated) TakeCustomer();
                });
                return;
            }
            if (run.Situation(name) == CustomerSituation.Update && !string.Equals(confirmed, name, StringComparison.OrdinalIgnoreCase))
            {
                Customer have = book.Find(name);
                if (!(state.CustomerDone && have != null && string.Equals(state.Customer, have.Name, StringComparison.OrdinalIgnoreCase)))
                {
                    asking = true;
                    askingFor = name;
                    Rebuild();
                    Nav();
                    return;
                }
            }
            if (tenant.Length == 0) tenant = state.Tenant.Length > 0 ? state.Tenant : tTenant.Text.Trim();
            bool update = string.Equals(confirmed, name, StringComparison.OrdinalIgnoreCase);
            OwnStorage own = run.Own;
            Arm arm = own != null && !own.KeyKept && AzureReady ? ArmApi() : null;
            beforeEdit = book.Current == null ? null : book.Current.Copy();
            Step("Adding " + name + "...", "add " + name, delegate { run.RunCustomer(name, tenant, arm, update); }, delegate
            {
                tName.Text = state.Customer;
                Go(SetupWizard.Next(Dest, SetupWizard.Customer));
            });
        }

        // ---------- the tenant of a customer that has none ----------

        // The question shown above the step: the signed-in tenant by name and ID, before anything is written for it.
        string confirmFor = "", confirmName = "", confirmOn = "";
        Action confirmThen;

        void AskTenant(string name, Action then)
        {
            WebSignIn signIn = graphIn;
            string got = null;
            Step("Reading the tenant you signed in to...", "read the tenant", delegate { got = SetupWizard.TenantName(web, signIn.Token()); }, delegate
            {
                confirmFor = name;
                confirmOn = state.Step;
                confirmName = got ?? "";
                confirmThen = then;
                problem = null;
                Rebuild();
                Nav();
            });
        }

        StatusCard TenantCard()
        {
            string tid = run.SignedTenantId;
            string who = confirmName.Length > 0 ? confirmName : "a tenant whose name your account may not read";
            FlatButton yes = SmallButton("Yes, it is", delegate
            {
                run.ConfirmTenant(tid);
                Action then = confirmThen;
                confirmFor = "";
                confirmThen = null;
                SaveState();
                Rebuild();
                if (then != null) then();
            });
            yes.Primary = true;
            FlatButton again = SmallButton("Sign in again", delegate { confirmFor = ""; SignInAgain(); });
            return new StatusCard(StatusCard.Kinds.Waiting, "Is this the tenant of " + confirmFor + "?",
                "You signed in to " + who + ", tenant ID " + tid + (graphIn != null && !string.IsNullOrEmpty(graphIn.Account) ? ", as " + graphIn.Account : "") + ". "
                + confirmFor + " has no tenant yet. " + (Dest == SetupDestinations.Share ? "Its script, with the path of the share, goes to this tenant, and its admins can read it." : "Its script, with its customer code, goes to this tenant, and its admins can read it."), yes, again);
        }

        // 5. Devices
        void BuildDevices(List<Control> l)
        {
            if (UsesWays) { BuildWays(l); return; }
            l.Add(new SectionTitle(run.HasAgent ? "Which devices get the agent?" : "Which devices report their status?"));
            List<ChoiceCard> group = new List<ChoiceCard>();
            foreach (string[] x in Targets)
            {
                string id = x[0];
                if (Dest == SetupDestinations.Share && SetupWizard.UsesIntune(id)) continue;
                if (run.Work != null && !SetupWizard.UsesIntune(id)) continue;
                ChoiceCard c = new ChoiceCard(x[1], run.HasAgent ? x[2] : x[2].Replace("Only devices enrolled in the last 24 hours install the agent; older ones are left alone.", "Each of them reports its status."));
                c.IsChosen = state.Target == id;
                c.Group = group;
                c.Chosen += delegate { PickTarget(id); };
                group.Add(c);
                l.Add(c);
                if (id == SetupWizard.TargetGroup && state.Target == id && IntuneReady) GroupRows(l);
            }
            string t = state.Target;
            if (SetupWizard.UsesIntune(t))
            {
                if (!IntuneReady)
                {
                    IntuneSignInRows(l, run.HasAgent ? "To add the script." : "To add the remediation.");
                }
                l.Add(Row(Glyphs.Info, "What this makes in Intune", run.Work != null ? run.Work.Plan(state) : IntunePlan(), null));
                DeviceNamesCard(l);
            }
            else if (t == SetupWizard.TargetTaskSequence)
            {
                string cmd = run.TaskSequenceCommand();
                if (cmd != null)
                {
                    string code = Dest == SetupDestinations.Azure ? run.Code : null;
                    bool hasCode = code != null && code.Length > 0;
                    if (hasCode)
                    {
                        // The choice of the task sequence window: the code in a file in the package, or in the command line.
                        FlatButton pkg = SmallButton("Agent in a task sequence\u2026", delegate { Advanced("tsagent"); });
                        l.Add(Row(Glyphs.Shield, "Customer code in the package (recommended)", "Agent in a task sequence puts the code in a file in a package for Windows PE and adds the steps. " + TsAgentPackage.ExposureText, pkg));
                    }
                    string shownCmd = hasCode ? cmd.Replace(code, CustomerCodes.Masked(code)) : cmd;
                    SettingRow r = Row(Glyphs2.Code, hasCode ? "Or: the code in the command line" : "Run Command Line step", shownCmd + (hasCode ? "\nThe customer code is then in smsts.log, which users of the device can read. Copy puts the whole command, with the code, on the clipboard." : ""), CopyButton("command", delegate { return cmd; }));
                    r.MonoDesc = true;
                    l.Add(r);
                    l.Add(Row(Glyphs.Info, "Where", "After Partition Disk, and again after Setup Windows and ConfigMgr.", null));
                }
            }
            else
            {
                ScriptRow(l, "The script", "In Intune: a platform script, system context, no signature check, 64-bit PowerShell.");
            }
            AddMadeRows(l, SetupWizard.Devices);
        }

        // The script with Copy, and Save the script only when asked: the file holds the customer code.
        void ScriptRow(List<Control> l, string title, string what)
        {
            string script = run.LoadScript();
            if (script.Length == 0)
            {
                if (run.ScriptProblem.Length > 0)
                {
                    FlatButton back = SmallButton(Dest == SetupDestinations.Share ? "Use this share again" : "Back to Customer", delegate
                    {
                        run.ScriptProblem = "";
                        // Adding a way from Customers has no File share step: the share is checked and TrackVice copied again here.
                        if (state.AddOnly && Dest == SetupDestinations.Share) { ShareAgain(); return; }
                        Go(Dest == SetupDestinations.Share ? SetupWizard.Storage : SetupWizard.Customer);
                    });
                    back.Primary = true;
                    l.Add(new StatusCard(StatusCard.Kinds.Problem, "The script cannot be made", run.ScriptProblem, back));
                }
                return;
            }
            bool hasCode = Dest != SetupDestinations.Share;
            FlatButton save = SmallButton(hasCode ? "Save the script (holds the code)\u2026" : "Save the script\u2026", delegate { SaveScript(); });
            save.AccessibleDescription = hasCode ? "The file holds the customer code. Delete it after you have added it to Intune." : "The file holds the share path and no secret.";
            List<Control> buttons = new List<Control>();
            buttons.Add(CopyButton("script", delegate { return script; }));
            buttons.Add(save);
            if (state.ScriptPath.Length > 0 && PathReach.ShowOpen(state.ScriptPath)) buttons.Add(SmallButton("Open", delegate { AddCustomerUi.OpenScript(state.ScriptPath); }));
            string where = state.ScriptPath.Length > 0 ? "Saved as " + state.ScriptPath + "." : "Not saved on this PC.";
            string warn = hasCode ? " A saved script holds the customer code: delete the file when you no longer need it." : "";
            l.Add(Row(Glyphs2.Code, title, what + "\n" + where + warn, new ButtonStrip(buttons.ToArray())));
        }

        void SaveScript()
        {
            if (demo) { note.Say("Save the script asks where to save the file, which holds the customer code.", false); return; }
            using (SaveFileDialog d = new SaveFileDialog())
            {
                try { Directory.CreateDirectory(AddCustomerUi.ScriptFolder); d.InitialDirectory = AddCustomerUi.ScriptFolder; }
                catch (Exception) { }
                d.FileName = AgentScript.FileName(state.Customer);
                d.Filter = "PowerShell script (*.ps1)|*.ps1";
                d.Title = "Save the script (it holds the customer code)";
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    run.SaveScriptTo(d.FileName);
                    note.Say("Saved. The file holds the customer code: delete it when you no longer need it.", false);
                }
                catch (Exception ex) { note.Say("Not saved: " + ex.Message, true); }
            }
            SaveState();
            Rebuild();
        }

        string IntunePlan()
        {
            NamePlan names = DeviceNames();
            string script = "The script in Intune " + (names.Has(NameKind.IntuneScript) ? names.Name(NameKind.IntuneScript) : ScriptNames.Name(state.Customer)) + " (under Platform scripts), which installs the agent";
            if (state.Target == SetupWizard.TargetGroup)
                return script + ", assigned to " + (chosen != null ? chosen.Name : "the group you pick") + ". If a script of that name is there, TrackVice asks before it replaces its content.";
            return "The group " + (names.Has(NameKind.EntraGroup) ? names.Name(NameKind.EntraGroup) : AddCustomerRun.GroupName) + ", or the one that is there.\n" + script + ", assigned to that group. If a script of that name is there, TrackVice asks before it replaces its content.";
        }

        void SearchGroups()
        {
            if (busy || !IntuneReady) return;
            string q = tSearch.Text.Trim();
            List<TenantGroup> got = null;
            WebSignIn g = graphIn;
            Step("Searching the groups...", "search the groups", delegate { got = GroupSearch.Find(web, g.Token, q); }, delegate
            {
                found = got;
                if (got.Count == 0) searchText = q.Length > 0 ? "No security group has " + q + " in its name." : "The tenant has no security groups.";
                else if (got.Count >= GroupSearch.Max) searchText = "The first " + GroupSearch.Max + " groups. Type a word of the name to find others.";
                else searchText = got.Count + (got.Count == 1 ? " group" : " groups") + (q.Length > 0 ? " with " + q : "") + ". Pick one.";
            });
        }

        void TakeDevices()
        {
            string t = state.Target;
            if (!SetupWizard.UsesIntune(t))
            {
                try { run.RunDevices(t, null, null, null, null); }
                catch (Exception ex) { problem = SetupErrorMap.Explain(ex, "save the devices step"); retry = null; Rebuild(); note.Say(problem.What, true); return; }
                SaveState();
                Go(SetupWizard.Done);
                return;
            }
            if (!IntuneReady) { note.Say(SetupWords.For("Sign in to the customer's Intune first.", OwnOrg), true); return; }
            run.SignedTenantId = SignedTenantId();
            if (run.NeedsTenantConfirm(state.Customer)) { AskTenant(state.Customer, TakeDevices); return; }
            IntuneSetup api = new IntuneSetup(web, graphIn.Token);
            TenantGroup pick = chosen;
            beforeEdit = book.Current == null ? null : book.Current.Copy();
            Func<string> token = graphIn.Token;
            bool status = Dest == SetupDestinations.Status;
            Step(status ? "Adding the remediation to Intune..." : "Adding the agent to Intune...", status ? "add the remediation to Intune" : "add the agent to Intune",
                delegate { run.RunDevices(t, pick, api, token, AskReplace, AskOtherTenant); }, delegate
                {
                    // The device list then asks Intune for the remediation's reports and reads this one first, as Intune status... does.
                    if (status && live) IntuneStatusUi.Enable(state.Customer, state.ScriptId);
                    if (!status && live) StaleScriptsUi.Done(state.Customer);
                    Go(SetupWizard.Done);
                });
        }

        bool AskReplace()
        {
            if (demo) return true;
            bool yes = false;
            string q = Dest == SetupDestinations.Status
                ? "Intune has a remediation called " + StatusScript.Name + " already.\n\nReplace its script with this version of TrackVice's? No keeps it. Its other assignments are kept either way."
                : "Intune has a TrackVice platform script for " + state.Customer + " already (" + ScriptNames.Name(state.Customer) + ", or the older name " + AddCustomerRun.ScriptName + ").\n\nReplace its content with the script for " + state.Customer + "? No keeps its content. Either way it is assigned, and it gets the name " + ScriptNames.Name(state.Customer) + " when it is surely this customer's.";
            Invoke((MethodInvoker)delegate { yes = MessageBox.Show(this, q, "Set up a customer", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes; });
            return yes;
        }

        bool AskOtherTenant(Customer other)
        {
            if (demo) return false;
            bool yes = false;
            string q = "The Intune sign-in is to the tenant of the customer " + other.Name + ".\n\nAdd the script for " + state.Customer + " to that tenant? Its devices would then upload to " + state.Customer + ".";
            Invoke((MethodInvoker)delegate { yes = MessageBox.Show(this, q, "Set up a customer", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes; });
            return yes;
        }

        // 6. Done
        void BuildDone(List<Control> l)
        {
            bool intuneOnly = !run.HasAgent;
            if (intuneOnly)
            {
                FlatButton list = SmallButton("Open Autopilot in Intune", delegate { After = OpenIntune; Close(); });
                list.Primary = true;
                string next = run.Work != null ? run.Work.Next + " " : "";
                l.Add(new StatusCard(StatusCard.Kinds.Good, state.Customer + " is set up", next + "Choose " + state.Customer + " at the top, then open Autopilot in Intune to see its devices.", list));
                if (Features.Mobile && Dest == SetupDestinations.Intune)
                    l.Add(Row(Glyphs2.Device, MobileWizard.Summary(mobileSignIn), mobileSignIn ? "Open " + SetupPaths.Phones + " for the phones and tablets of " + state.Customer + ". It only reads." : "The sign-in did not ask for it. Open " + SetupPaths.Phones + ": it asks the first time.", null));
            }
            else if (state.FirstDeviceSeen)
            {
                FlatButton list = SmallButton("Open the device list", delegate { After = OpenAgents; Close(); });
                list.Primary = true;
                l.Add(new StatusCard(StatusCard.Kinds.Good, "The first device is here" + (state.FirstDevice.Length > 0 ? ": " + state.FirstDevice : ""), state.Customer + " is set up. Every new device shows up in the device list during its setup.", list));
            }
            else
            {
                FlatButton waitList = SmallButton("Open the device list", delegate { After = OpenAgents; Close(); });
                DateTime now = DateTime.UtcNow;
                // The picture shows a wait of some minutes.
                TimeSpan waited = now - (demo ? now.AddMinutes(-7) : state.WaitingSince(now));
                l.Add(new StatusCard(StatusCard.Kinds.Waiting, SetupWaiting.Title(waited), SetupWaiting.Normal(state) + "\n" + (pollText.Length > 0 ? pollText : string.Format(CultureInfo.InvariantCulture, SetupWaiting.Turns, state.Customer)),
                    SmallButton("Check now", delegate { Poll(); }), waitList));
                string test = run.Code != null ? SetupWaiting.Command(run.Code) : null;
                if (test != null) l.Add(Row(Glyphs2.Code, "Try it now", SetupWaiting.WhereToRun, CopyButtonText(SetupWaiting.CopyLabel, "test command", test)));
            }
            if (Features.Mobile && !(intuneOnly && Dest == SetupDestinations.Intune))
                l.Add(Row(Glyphs2.Device, "Phones and tablets", "Open " + SetupPaths.Phones + ". It asks for its own sign-in the first time, and it only reads.", null));
            List<string> steps = SetupWizard.TestSteps(state);
            const string first = "Test on one device first";
            if (steps.Count > 0 && steps[0].StartsWith(first, StringComparison.Ordinal))
            {
                string why = steps[0].Substring(first.Length).TrimStart(':', ' ');
                if (why.Length > 0) why = char.ToUpperInvariant(why[0]) + why.Substring(1);
                FlatButton guide = Dest == SetupDestinations.Status ? SmallButton("Open the guide", delegate { Open(StatusDestination.GuideLink); }) : null;
                l.Add(guide != null ? new StatusCard(StatusCard.Kinds.Waiting, first, why, guide) : new StatusCard(StatusCard.Kinds.Waiting, first, why));
                steps.RemoveAt(0);
            }
            l.Add(new SectionTitle("Test with one device"));
            StringBuilder b = new StringBuilder();
            for (int i = 0; i < steps.Count; i++) b.Append(i > 0 ? "\n" : "").Append((i + 1).ToString(CultureInfo.InvariantCulture) + ". " + steps[i]);
            l.Add(Row(Glyphs2.Device, "Steps", b.ToString(), null));

            if (!intuneOnly && UsesWays)
            {
                DoneWays(l);
                return;
            }
            if (!intuneOnly)
            {
                l.Add(new SectionTitle("Keep"));
                string code = run.Code;
                if (Dest == SetupDestinations.Azure && code != null)
                    l.Add(Row(Glyphs.Shield, "Customer code", CustomerCodes.Masked(code) + "\nOne line that tells the devices where to upload. Keep it like a password.", CopyButton("customer code", delegate { return code; })));
                if (Dest == SetupDestinations.Share && (state.Target == SetupWizard.TargetTaskSequence || demo || Prefs.Get("SccmServer", "").Length > 0))
                {
                    // A file share customer in SCCM: the exact step, and the window that adds both steps for it.
                    string cmd = run.TaskSequenceCommand();
                    if (cmd != null)
                    {
                        string who = state.Customer, share = state.Share;
                        FlatButton tsOpen = SmallButton("Agent in a task sequence\u2026", delegate
                        {
                            if (demo) { note.Say("Opens Agent in a task sequence for " + who + ", with the share " + share + ".", false); return; }
                            TsAgentDialog.Open(this, theme, TsAgentTarget.ForShare(who, share, null));
                        });
                        l.Add(Row(Glyphs2.Code, "Task sequence", "Run Command Line, after Partition Disk and after Setup Windows and ConfigMgr, with a package that holds TrackVice.exe:\n" + cmd + "\nAgent in a task sequence makes the package and both steps on the site, after you confirm. In Windows PE the upload runs as the network access account: it needs the same right on the share as Domain Computers.",
                            new ButtonStrip(CopyButton("command", delegate { return cmd; }), tsOpen)));
                    }
                }
                else if (state.Target == SetupWizard.TargetTaskSequence)
                {
                    string cmd = run.TaskSequenceCommand();
                    if (cmd != null) l.Add(Row(Glyphs2.Code, "Task sequence step", "Run Command Line, after Partition Disk and after Setup Windows and ConfigMgr." + (Dest == SetupDestinations.Azure ? " This command puts the customer code in smsts.log; the task sequence window (Ctrl+K: Agent in a task sequence) keeps it in the package instead." : ""), CopyButton("command", delegate { return cmd; })));
                }
                ScriptRow(l, "Script for the devices", state.Target == SetupWizard.TargetAutopilot || state.Target == SetupWizard.TargetGroup
                    ? "It is in Intune already. Copy it only to run it by hand on a test PC." + " " + SetupPaths.CustomerCodeAgain
                    : state.Target == SetupWizard.TargetTaskSequence
                        ? "Not needed for the task sequence. Copy it to run it by hand on a test PC." + " " + SetupPaths.CustomerCodeAgain
                        : "Add it to Intune as a platform script (system context, 64-bit), or run it by hand on a test PC." + " " + SetupPaths.CustomerCodeAgain);
            }
            l.Add(new SectionTitle("What was made"));
            AddMadeRows(l, null);
            FlatButton another = SmallButton("Set up another customer", delegate { StartOver(); });
            l.Add(Row(Glyphs2.Apps, "Another customer", "Starts again at the first step." + (Dest == SetupDestinations.Azure ? (CustomerPlace ? " Each customer gets a storage account of its own." : " " + SetupWizard.AnotherHosted) : ""), another));
        }

        // The checklist of what a step made, or of all steps.
        void AddMadeRows(List<Control> l, string step)
        {
            foreach (SetupMade m in state.Made)
            {
                if (step != null && m.Step != step) continue;
                string link = m.Link;
                FlatButton open = null;
                if (link.Length > 0) open = SmallButton("Open", delegate { Open(link); });
                SettingRow r = Row(m.WasThere ? Glyphs.Info : Glyphs.Save, m.Title, m.Detail, open);
                if (open == null) { r.Value = m.WasThere ? "\u2713 Was there" : "\u2713 Made"; r.Good = true; }
                l.Add(r);
            }
        }

        void StartPolling()
        {
            if (!run.HasAgent || state.FirstDeviceSeen) return;
            if (demo) return;
            poll.Start();
            Poll();
        }

        // Looks once for the first upload of the customer, away from the window.
        void Poll()
        {
            if (polling || state.FirstDeviceSeen || state.Step != SetupWizard.Done) return;
            if (demo) { pollText = "Nothing yet. Checked " + DateTime.Now.ToString("HH:mm", CultureInfo.CurrentCulture) + "."; Rebuild(); return; }
            ISessionStore store = Store();
            if (store == null) { pollText = "TrackVice cannot read the uploads of " + state.Customer + " from this PC. Open the device list instead."; Rebuild(); return; }
            polling = true;
            DateTime since = state.StartedUtc;
            Thread th = new Thread(delegate ()
            {
                StoreEntry first = null;
                string name = "", err = "";
                try
                {
                    first = SetupWizard.FirstDevice(store, since);
                    if (first != null) name = SetupWizard.DeviceName(first);
                }
                catch (Exception ex) { err = ex.Message; }
                Ui(delegate
                {
                    polling = false;
                    if (IsDisposed) return;
                    if (first != null)
                    {
                        state.FirstDeviceSeen = true;
                        state.FirstDevice = name;
                        poll.Stop();
                        if (live)
                        {
                            if (FirstRun.Arms(Prefs.GetBool(GettingStarted.UploadPref, false))) Prefs.Set(FirstRun.WhatNextArmedPref, "1");
                            Prefs.Set(GettingStarted.UploadPref, "1");
                        }
                        SaveState();
                    }
                    else pollText = err.Length > 0 ? "Could not look: " + err + " TrackVice tries again in 15 seconds." : "Nothing yet. Checked at " + DateTime.Now.ToString("HH:mm", CultureInfo.CurrentCulture) + ", again every 15 seconds.";
                    Rebuild();
                    Nav();
                });
            });
            th.IsBackground = true;
            th.Start();
        }

        ISessionStore Store()
        {
            Customer c = book.Find(state.Customer);
            if (c == null || Customer.Blank(c.AgentLocation)) return null;
            try
            {
                if (Dest == SetupDestinations.Share) return new FolderStore(state.Share);
                // Looking for the first device lists the uploads, which WebContainer cannot.
                return Stores.Open(c.AgentLocation);
            }
            catch (Exception) { return null; }
        }
    }

    public sealed partial class MainForm
    {
        // Set up a customer: the guided window. Afterwards the window it asked for opens: an Advanced one or a device list.
        void OpenSetupWizard()
        {
            OpenSetupWizard(null, null);
        }

        // With a customer and a way: Customers > Add Intune or Add a task sequence, at that sub-step for that customer.
        void OpenSetupWizard(Customer add, string way)
        {
            if (add == null) OpenSetupWizard((Func<SetupWizardDialog>)null);
            else if (way == AddAgent.Way) OpenAddAgent(add);
            else OpenSetupWizard(delegate { return SetupWizardDialog.ForAdd(theme, add, way); });
        }

        // make opens another run than the kept one: a way added to a customer, or Add the agent for one.
        void OpenSetupWizard(Func<SetupWizardDialog> make)
        {
            Telemetry.Count("wizard_start");
            string after, name;
            SetupWizardDialog open;
            // The window sends the person to pages by the names of the layout in use.
            SetupPaths.NewLayout = NewLayout;
            try { open = make == null ? SetupWizardDialog.ForLive(theme) : SetupWizardDialog.ForLive(theme, make); }
            catch (SetupException ex) { Status(ex.Message); return; }
            if (open == null) { Status(SetupWizard.OpenAlready); return; }
            using (SetupWizardDialog d = open)
            {
                d.ShowDialog(this);
                after = d.After;
                name = d.CustomerName;
            }
            if (!string.IsNullOrEmpty(name)) Telemetry.Count("wizard_done");
            if (after == SetupWizardDialog.OpenAgents || after == SetupWizardDialog.OpenIntune)
            {
                // The device list shows the customer that was just set up.
                Customer c = CustomerUi.Book.Find(name ?? "");
                if (c != null && CustomerUi.Book.Current != c) CustomerUi.Switch(c);
            }
            UpdateSetupBar();
            switch (after)
            {
                case "yourstorage":
                    if (YourStorageUi.Load() != null) OpenSettings(SettingsCatalog.Storage, null);
                    else using (YourStorageDialog s = YourStorageDialog.ForLive(theme)) s.ShowDialog(this);
                    break;
                case "addcustomer": OpenAddCustomer(false); break;
                case "newcustomer": OpenNewCustomer(false); break;
                case "tsagent": OpenTsAgent(); break;
                case "receiver": ReceiverDialog.Open(this, theme); break;
                case "publish":
                    if (YourStorageUi.Load() == null)
                    {
                        // Customers with their own storage account or a share: Publish agent update lists each place.
                        bool setUp;
                        using (PublishDialog p = PublishDialog.ForCustomer(theme)) { p.ShowDialog(this); setUp = p.WantsSetUp; }
                        if (setUp) using (YourStorageDialog s = YourStorageDialog.ForLive(theme)) s.ShowDialog(this);
                        break;
                    }
                    Status("Putting TrackVice " + YourStorageUi.RunningVersion + " in Hosted storage...");
                    YourStorageUi.PublishRunning(this, delegate (string msg, bool ok) { Status(msg); });
                    break;
                case SetupWizardDialog.OpenAgents: OpenRemote(RemoteDialog.Agents); break;
                case SetupWizardDialog.OpenIntune: OpenRemote(RemoteDialog.Intune); break;
            }
        }
    }
}
