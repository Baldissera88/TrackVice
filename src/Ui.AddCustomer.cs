namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.Drawing;
    using System.Globalization;
    using System.IO;
    using System.Security.Cryptography;
    using System.Text;
    using System.Threading;
    using System.Windows.Forms;

    public static class AddCustomerUi
    {
        // Where Add customer saves the platform scripts.
        public static string ScriptFolder
        {
            get { return Path.Combine(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "TrackVice"), "Scripts"); }
        }

        public static readonly string[] Pages = { "addcustomer", "yourstorage", "yourstorage-settings", "customercode", "publishnote", "storagesecurity", "removecustomer", "appregistration" };
        public const string AgentDoc = "https://github.com/Baldissera88/TrackVice/blob/main/docs/AGENT.md";

        public static string PublicKey(IUpdateKeyStore keys)
        {
            try
            {
                using (RSACryptoServiceProvider k = UpdateKeys.Load(keys)) return k == null ? "" : UpdateKeys.PublicKey(k);
            }
            catch (Exception) { return ""; }
        }

        // Where to save a script that holds a customer code, asked each time. Null when the person cancels.
        public static string AskScriptPath(IWin32Window owner, string customer)
        {
            using (SaveFileDialog d = new SaveFileDialog())
            {
                try { Directory.CreateDirectory(ScriptFolder); d.InitialDirectory = ScriptFolder; }
                catch (Exception) { }
                d.FileName = AgentScript.FileName(customer);
                d.Filter = "PowerShell script (*.ps1)|*.ps1";
                d.Title = "Save the script (it holds the customer code)";
                return d.ShowDialog(owner) == DialogResult.OK ? d.FileName : null;
            }
        }

        // The tenant check before a window writes to Intune for a customer (TenantGate). Runs on the worker thread; the
        // question for a customer without a tenant is asked on the window's thread, after the tenant's name is read.
        public static void CheckTenant(Control owner, CustomerBook book, string customer, string tid, IWeb web, Func<string> token, string account, string title, bool demo)
        {
            // The demo signs in with made-up tokens that name no tenant.
            if (demo) return;
            TenantGate.Check(book, customer, tid, web, delegate (string t)
            {
                string name = SetupWizard.TenantName(web, token());
                bool yes = false;
                owner.Invoke((MethodInvoker)delegate
                {
                    yes = MessageBox.Show(owner, TenantGate.Question(customer, t, name, account), title, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
                });
                return yes;
            });
        }

        public static void OpenScript(string path)
        {
            // Notepad, so the script is shown and never run.
            try { Process.Start(LaunchGuard.NotepadPath, "\"" + path + "\""); }
            catch (Exception) { }
        }
    }

    // Add customer: name, sign in, Create. Hosted storage holds the uploads unless the customer's own Azure is chosen.
    sealed partial class AddCustomerDialog : GuideForm
    {
        static readonly string[] StepNames = { "Customer", "Sign in", "Create" };
        const int ResultPage = 3;

        readonly CustomerBook book;
        readonly bool live;
        readonly ISecretStore secrets;
        readonly IUpdateKeyStore keys;
        readonly string folder;
        readonly AddCustomerRun run = new AddCustomerRun();
        readonly StepRail rail = new StepRail(StepNames);
        readonly FlatButton bBack = new FlatButton("Back", null);
        readonly FlatButton bNext = new FlatButton("Next", null);
        readonly TextBox tName, tAlert, tTenant, tAccount, tSearch;
        readonly ComboBox cSub, cGroup, cRegion, cAccount;
        readonly Segmented sKind;
        readonly Toggle gScript, gZone;
        readonly ChoiceCard cYours, cTheirs;
        readonly FlatButton bMore;
        readonly FlatButton bGraph, bSkip, bArm, bSearch;
        // Step 1: the name of a customer that exists waits for Update or Choose another name.
        bool asking;
        string confirmed = "";
        // Step 3: the groups found for Assign to a group I choose, null before the first search.
        List<TenantGroup> found;
        string searchText = "";
        SettingRow planRow;
        OwnStorage own;
        WebSignIn graphIn, armIn;
        string graphText = "", armText = "";
        bool skipped;
        int page;
        Customer before;
        List<AzureSubscription> subs = new List<AzureSubscription>();
        List<AzureAccount> accounts = new List<AzureAccount>();
        bool filling;
        // What is ticked in the What you need box of step 1.
        readonly HashSet<string> ticks = new HashSet<string>();

        public AddCustomerDialog(Theme t, CustomerBook book, IWeb web, ISecretStore secrets, IUpdateKeyStore keys, string folder, bool isDemo) : base("Add customer", t, web, isDemo)
        {
            this.book = book;
            this.secrets = secrets;
            this.keys = keys;
            this.folder = folder;
            live = book == CustomerUi.Book;
            own = OwnStorage.Load(secrets);
            Size = new Size(Dpi.S(860), Dpi.S(720));

            tName = Field(300, false);
            tAlert = Field(360, true);
            tTenant = Field(300, false);
            tAccount = Field(220, true);
            tAccount.MaxLength = 24;
            tAccount.CharacterCasing = CharacterCasing.Lower;
            cSub = Combo(360, true);
            cGroup = Combo(260, false);
            cGroup.Text = "rg-trackvice";
            cRegion = Combo(200, false);
            foreach (string r in Arm.Regions) cRegion.Items.Add(r);
            cRegion.Text = Arm.DefaultRegion;
            cAccount = Combo(360, true);
            sKind = Kept(new Segmented("New account", "Existing account"));
            cYours = Kept(new ChoiceCard("Hosted storage (default)", ""));
            cTheirs = Kept(new ChoiceCard("Customer storage", "A storage account in the customer's own Azure, for this customer only. The customer owns the data and pays for it: usually less than 1 USD or EUR a month. Needs an account in their tenant with Contributor on a subscription or resource group. Devices still download TrackVice from Hosted storage."));
            List<ChoiceCard> group = new List<ChoiceCard>(new ChoiceCard[] { cYours, cTheirs });
            cYours.Group = cTheirs.Group = group;
            cYours.IsChosen = true;
            cYours.Chosen += delegate { Rebuild(); };
            cTheirs.Chosen += delegate { Rebuild(); };
            bMore = Button("More about this", delegate { Open(AddCustomerUi.AgentDoc); });
            gScript = Kept(new Toggle());
            gScript.On = true;
            gZone = Kept(new Toggle());
            bGraph = Button("Sign in", delegate { SignInIntune(); });
            bSkip = Button("Skip", delegate { if (busy) return; skipped = true; Next(); });
            bArm = Button("Sign in", delegate { SignInAzure(); });
            tSearch = Field(240, false);
            bSearch = Button("Search", delegate { SearchGroups(); });
            tSearch.KeyDown += delegate (object s, KeyEventArgs e)
            {
                if (e.KeyCode != Keys.Enter) return;
                e.Handled = e.SuppressKeyPress = true;
                SearchGroups();
            };
            tName.TextChanged += delegate { if (asking) { asking = false; Rebuild(); Nav(); } };
            gScript.Changed += delegate { run.AddScript = gScript.On; Rebuild(); };
            sKind.Changed += delegate { Rebuild(); Nav(); };
            cSub.SelectedIndexChanged += delegate { if (!filling) LoadSubscription(); };
            watch.Interval = 400;
            watch.Tick += delegate { WatchSubscription(); };
            watch.Start();
            FormClosed += delegate { watch.Stop(); watch.Dispose(); };
            cAccount.SelectedIndexChanged += delegate { if (!filling) Nav(); };

            Add(rail);
            Add(body);

            bClose.Text = "Cancel";
            bClose.Primary = false;
            bClose.ApplyTheme(t);
            bNext.Primary = true;
            bNext.Width = Math.Max(bNext.Width, Dpi.S(96));
            bNext.Dock = DockStyle.Right;
            bNext.Click += Safe.Wrap(delegate { Next(); });
            bBack.Width = Math.Max(bBack.Width, Dpi.S(96));
            bBack.Dock = DockStyle.Right;
            bBack.Click += Safe.Wrap(delegate { if (!busy && page > 0 && page < ResultPage) Go(page - 1); });
            Panel gap1 = new Panel(), gap2 = new Panel();
            gap1.Dock = gap2.Dock = DockStyle.Right;
            gap1.Width = gap2.Width = Dpi.S(8);
            // Docked right in this order: Cancel, Back, Next from left to right.
            footer.Controls.Add(gap1);
            footer.Controls.Add(bBack);
            footer.Controls.Add(gap2);
            footer.Controls.Add(bNext);
            note.BringToFront();
            foreach (Control c in footer.Controls) { IThemed th = c as IThemed; if (th != null) th.ApplyTheme(t); }
            Shown += delegate { if (page == 0) tName.Focus(); };
            Go(0);
        }

        public static AddCustomerDialog ForLive(Theme t)
        {
            return new AddCustomerDialog(t, CustomerUi.Book, YourStorageUi.Web, YourStorageUi.Secrets, YourStorageUi.Keys, AddCustomerUi.ScriptFolder, false);
        }

        // The demo, with made-up answers. tab picks the step; "own" picks the customer's own Azure.
        public static AddCustomerDialog ForDemo(Theme t, int tab, string select)
        {
            AddCustomerDialog d = new AddCustomerDialog(t, CustomerBook.Demo(), new DemoAddCustomerWeb(), YourStorageUi.DemoSecrets(), YourStorageUi.DemoKeys(), AddCustomerUi.ScriptFolder, true);
            d.tName.Text = "Northwind Traders";
            d.tAlert.Text = "https://northwind.example/workflows/trackvice-alerts";
            if (select == "own") { d.cYours.IsChosen = false; d.cTheirs.IsChosen = true; }
            // "exists": a customer that is there, with the question of step 1.
            if (select == "exists") { d.tName.Text = "Contoso"; d.Next(); }
            if (tab >= 1) d.Next();
            if (tab >= 1 && d.run.OwnAzure) { d.tAccount.Text = "northwindtrackvice"; d.SignInAzure(); }
            if (tab >= 2) { d.SignInIntune(); d.Next(); }
            // "group" and "none" pick the assignment of step 3.
            if (tab >= 2 && select == "group") { d.Choose(ScriptTarget.ChosenGroup); d.Pick("Autopilot test devices"); }
            if (tab >= 2 && select == "none") d.Choose(ScriptTarget.None);
            if (tab >= 3) d.Next();
            // "back": step 2, then Back to step 1, to show that its cards come back.
            if (select == "back") { d.Next(); d.Go(0); }
            d.note.Say("", false);
            return d;
        }

        // ---------- navigation ----------

        void Go(int p)
        {
            page = p;
            rail.Current = p;
            Rebuild();
            Nav();
        }

        protected override void Nav()
        {
            bool result = page == ResultPage;
            bBack.Visible = page > 0 && !result;
            bBack.Enabled = !busy;
            bClose.Visible = !result;
            bNext.Text = result ? "Close" : page == 2 ? "Create" : "Next";
            bNext.AutoWidth();
            bNext.Width = Math.Max(bNext.Width, Dpi.S(96));
            bNext.Enabled = !busy && CanLeave();
            bNext.Invalidate();
            bBack.Invalidate();
        }

        bool IntuneReady
        {
            get { return graphIn != null && graphIn.SignedIn; }
        }

        bool AzureReady
        {
            get { return armIn != null && armIn.SignedIn && cSub.SelectedItem is AzureSubscription && (sKind.Selected == 0 || cAccount.SelectedItem is AzureAccount); }
        }

        // Hosted storage keeps no account key, so Create reads it through an Azure sign-in.
        bool NeedOwnKey
        {
            get { return own != null && !own.KeyKept; }
        }

        bool CanLeave()
        {
            if (page == 0) return !asking;
            if (page == 1) return (IntuneReady || skipped) && (!run.OwnAzure || AzureReady) && (run.OwnAzure || !NeedOwnKey || OwnSignedIn);
            return true;
        }

        void Next()
        {
            if (busy) return;
            if (page == 0) { if (!TakeCustomer()) return; }
            else if (page == 1) { if (!TakeSignIn()) return; }
            else if (page == 2) { Create(); return; }
            else if (page == ResultPage) { DialogResult = DialogResult.OK; Close(); return; }
            note.Say("", false);
            Go(page + 1);
        }

        protected override void Build(List<Control> l)
        {
            switch (page)
            {
                case 0: BuildCustomer(l); break;
                case 1: BuildSignIn(l); break;
                case 2: BuildCreate(l); break;
                default: BuildResult(l); break;
            }
        }

        // ---------- 1. customer ----------

        void BuildCustomer(List<Control> l)
        {
            l.Add(new SectionTitle("1. Customer"));
            l.Add(Row(Glyphs.Info, "What this does", "Adds a customer in three steps. Devices of the customer upload to a private container in Hosted storage " + (own != null ? own.Account : "") + " and download TrackVice from it. Nothing is created until you press Create in step 3.", null));
            NeedsBox needs = new NeedsBox("What you need", SetupNeeds.BoxIntro, SetupNeeds.Checklist(cTheirs.IsChosen, NeedOwnKey), ticks, "Roles and consent as a table");
            needs.MoreClicked += delegate { Open(AddCustomerUi.AgentDoc + "#what-you-need"); };
            l.Add(needs);
            l.Add(Row(Glyphs2.Device, "Customer name", "Shown at the top of the device lists. For a customer that exists, TrackVice asks first: updating it makes new links, the old ones stop, and the script in Intune must be updated too.", tName));
            if (asking) l.Add(ExistsRow());
            l.Add(new SectionTitle("Where the device data goes"));
            cYours.Desc = YourChoiceText(own);
            l.Add(cYours);
            l.Add(cTheirs);
            l.Add(Row(Glyphs.Info, "What is uploaded", WhatIsUploaded, bMore));
            l.Add(Row(Glyphs.Shield, "Alert link (optional)", "A Teams workflow link. The agent posts to the channel when something fails and when a deployment is finished. Anyone with the link can post to the channel.", tAlert));
            l.Add(Row(Glyphs.Info, AutoZoneUi.Title, AutoZoneUi.Text, gZone));
        }

        // What the agent really uploads: the session (src/Model.cs Session, masked by Secrets.MaskedCopy) and the log zip.
        public const string WhatIsUploaded = "The device name and Windows version, the Autopilot profile and tenant, the apps, scripts, policies and task sequence steps with their states, error codes, command lines and script output, and the log lines and events behind them, which can hold user names. When something fails, when the device goes idle and at the end, also a zip of the device's logs. Passwords, keys and tokens that are recognised are masked, in the session and in the log files in the zip. No serial number is uploaded.";

        static string YourChoiceText(OwnStorage own)
        {
            string where = own == null ? "your Azure storage account" : "your Azure storage account " + own.Account + (own.Region.Length > 0 ? ", in " + own.Region : "");
            int days = own != null ? own.RetentionDays : StorageSecurity.DefaultDays;
            string delete = own != null && own.RuleDays > 0
                ? "Data is deleted after " + own.RuleDays + " days."
                : "Data is kept until it is deleted: Check security in Settings > Hosted storage and agents adds the rule that deletes it after " + days + " days.";
            return "The device data of this customer goes to a private container only for them in " + where + ". The devices can only add files there; only TrackVice on this PC can read them. " + delete + " You can stop it at any time with Remove customer.";
        }

        // The question for a name that exists, with its two answers.
        SettingRow ExistsRow()
        {
            Customer have = ExistingName.Find(book, run.Customer);
            string name = have != null ? have.Name : run.Customer;
            FlatButton update = SmallButton(ExistingName.UpdateButton(name), delegate
            {
                confirmed = name;
                asking = false;
                Next();
            });
            update.Primary = true;
            FlatButton another = SmallButton(ExistingName.ChooseAnother, delegate
            {
                asking = false;
                Rebuild();
                Nav();
                tName.Focus();
                tName.SelectAll();
            });
            return Row(Glyphs.Info, ExistingName.Title(name), ExistingName.Detail(name), new ButtonStrip(update, another));
        }

        bool TakeCustomer()
        {
            run.Customer = tName.Text.Trim();
            run.Alert = tAlert.Text.Trim();
            run.AutoTimeZone = gZone.On;
            run.OwnAzure = cTheirs.IsChosen;
            string p = run.Problem(book);
            if (p != null) { note.Say(p, true); return false; }
            if (ExistingName.MustAsk(book, run.Customer, confirmed))
            {
                asking = true;
                note.Say("", false);
                Rebuild();
                Nav();
                return false;
            }
            if (tAccount.Text.Length == 0) tAccount.Text = Arm.Suggest(run.Customer, 0);
            // A customer that exists signs in to its own tenant, not to the one of the account.
            Customer kept = ExistingName.Find(book, run.Customer);
            if (kept != null && tTenant.Text.Trim().Length == 0 && !string.IsNullOrEmpty(kept.Tenant)) tTenant.Text = kept.Tenant.Trim();
            return true;
        }

        // ---------- 2. sign in ----------

        void BuildSignIn(List<Control> l)
        {
            l.Add(new SectionTitle("2. Sign in"));
            l.Add(Row(Glyphs.Info, "What this does", "Signs in to the customer's tenant, so Create can add the device group and the platform script in Intune. Signing in changes nothing.", null));
            l.Add(Row(Glyphs.Shield, "Tenant", "Optional. The tenant ID or domain, such as contoso.onmicrosoft.com. Empty signs in to the tenant of the account you use.", tTenant));
            bGraph.Text = IntuneReady ? "Sign in again" : pending != null && armIn == null ? PendingLabel : "Sign in";
            l.Add(Row(Glyphs2.Sync, "Sign in to Intune", graphText.Length > 0 ? graphText : "In your browser, with DeviceManagementScripts.ReadWrite.All and Group.ReadWrite.All.", bGraph));
            if (!IntuneReady) l.Add(Row(Glyphs2.Help, "Skip: I add the script to Intune myself", "Create then makes the storage, the customer code and the script, and saves the script on this PC.", bSkip));
            if (!run.OwnAzure && NeedOwnKey)
            {
                l.Add(new SectionTitle("Hosted storage"));
                l.Add(OwnSignInRow(own, "The account key of " + own.Account + " is not kept on this PC. Sign in to your own Azure to read it for this customer; it is not kept."));
            }
            if (!run.OwnAzure) return;
            l.Add(new SectionTitle("Customer storage"));
            bArm.Text = armIn != null && armIn.SignedIn ? "Sign in again" : pending != null && armIn != null && !armIn.SignedIn ? PendingLabel : "Sign in";
            l.Add(Row(Glyphs2.Sync, "Sign in to Azure", armText.Length > 0 ? armText : "To the same tenant, to make the storage in the customer's subscription. Reads the subscriptions; nothing is changed.", bArm));
            if (armIn == null || !armIn.SignedIn || subs.Count == 0) return;
            AzureSubscription sub = cSub.SelectedItem as AzureSubscription;
            l.Add(Row(Glyphs2.Settings, "Subscription", sub != null ? "ID " + sub.Id : "", cSub));
            l.Add(Row(Glyphs2.Folder, "Account", "A new account just for TrackVice, or an existing one that gets the containers.", sKind));
            if (sKind.Selected == 0)
            {
                l.Add(Row(Glyphs2.Folder, "Resource group", "Pick one, or type a name to make a new group.", cGroup));
                l.Add(Row(Glyphs2.Apps, "Name", "3 to 24 lowercase letters and digits, unique in all of Azure.", tAccount));
                l.Add(Row(Glyphs.Info, "Region", "Where the customer's data is kept.", cRegion));
            }
            else l.Add(Row(Glyphs2.Folder, "Existing account", accounts.Count == 0 ? "This subscription has no storage accounts." : "Its settings are kept.", cAccount));
        }

        void SignInIntune()
        {
            if (busy && pending != null && armIn == null) { ShowCode(pending); return; }
            if (busy) return;
            if (armIn != null && !armIn.SignedIn) armIn = null;
            if (ownIn != null && !ownIn.SignedIn) ownIn = null;
            Customer have = book.Find(run.Customer);
            WebSignIn s = SignIns.Get(web, have != null ? have.GraphClientId : null, tTenant.Text, IntuneSetup.Scopes);
            graphIn = s;
            skipped = false;
            // Groups found in another tenant do not apply.
            found = null;
            run.Chosen = null;
            searchText = "";
            SignIn(s, delegate (string text) { graphText = text; }, null, delegate
            {
                graphText += " Create can add the group and the platform script.";
            }, delegate { graphText = ""; graphIn = null; });
        }

        void SignInAzure()
        {
            if (busy && pending != null && armIn != null) { ShowCode(pending); return; }
            if (busy) return;
            WebSignIn s = SignIns.Get(web, Arm.ClientId, tTenant.Text, Arm.Scope);
            armIn = s;
            subs = new List<AzureSubscription>();
            List<AzureSubscription> got = null;
            SignIn(s, delegate (string text) { armText = text; }, delegate { got = new Arm(web, s.Token).Subscriptions(); }, delegate
            {
                subs = got ?? new List<AzureSubscription>();
                if (subs.Count == 0) armText += " The account has no enabled subscriptions in this tenant.";
                filling = true;
                cSub.Items.Clear();
                foreach (AzureSubscription x in subs) cSub.Items.Add(x);
                filling = false;
                if (subs.Count > 0) cSub.SelectedIndex = 0;
            }, delegate { armText = ""; armIn = null; });
        }

        Arm ArmApi()
        {
            Arm a = new Arm(web, armIn.Token);
            if (demo) a.Pause = delegate { };
            return a;
        }

        readonly System.Windows.Forms.Timer watch = new System.Windows.Forms.Timer();
        string loadedSub = "";

        // Does not depend on the box raising its events: what the box shows is read when the window is free.
        void WatchSubscription()
        {
            if (busy || armIn == null || !armIn.SignedIn || subs.Count == 0) return;
            AzureSubscription s = cSub.SelectedItem as AzureSubscription;
            if (s == null || s.Id == loadedSub) return;
            LoadSubscription();
        }

        void LoadSubscription()
        {
            AzureSubscription s = cSub.SelectedItem as AzureSubscription;
            if (s == null || armIn == null || !armIn.SignedIn) return;
            if (busy) return;
            loadedSub = s.Id;
            List<KeyValuePair<string, string>> groups = null;
            List<AzureAccount> accts = null;
            Work("Reading " + s.Name + "...", delegate
            {
                Arm a = ArmApi();
                groups = a.ResourceGroups(s.Id);
                accts = a.StorageAccounts(s.Id);
            }, delegate
            {
                filling = true;
                string keep = cGroup.Text;
                cGroup.Items.Clear();
                foreach (KeyValuePair<string, string> g in groups) cGroup.Items.Add(g.Key);
                cGroup.Text = keep;
                accounts = accts;
                cAccount.Items.Clear();
                foreach (AzureAccount x in accts) cAccount.Items.Add(x);
                if (accts.Count > 0) cAccount.SelectedIndex = 0;
                filling = false;
            }, null);
        }

        bool TakeSignIn()
        {
            if (!CanLeave()) { note.Say(run.OwnAzure && !AzureReady ? "Sign in to the customer's Azure and pick the storage account." : !run.OwnAzure && NeedOwnKey && !OwnSignedIn ? "Sign in to Azure for Hosted storage." : "Sign in to Intune, or skip it.", true); return false; }
            run.Tenant = tTenant.Text.Trim();
            if (IntuneReady && run.Tenant.Length == 0)
            {
                try { run.Tenant = AddCustomerUi_Tenant(graphIn); }
                catch (Exception) { }
            }
            if (run.OwnAzure)
            {
                NewCustomerRun st = run.Storage ?? new NewCustomerRun();
                if (!st.StorageReady)
                {
                    st.Customer = run.Customer;
                    st.Subscription = (AzureSubscription)cSub.SelectedItem;
                    st.NewAccount = sKind.Selected == 0;
                    if (st.NewAccount)
                    {
                        string rule = Arm.NameRule(tAccount.Text.Trim());
                        if (rule != null) { note.Say(rule, true); return false; }
                        string g = (cGroup.Text ?? "").Trim();
                        if (g.Length == 0) { note.Say("Pick or enter a resource group.", true); return false; }
                        st.AccountName = tAccount.Text.Trim();
                        st.ResourceGroup = g;
                        st.NewGroup = !cGroup.Items.Contains(g);
                        string region = (cRegion.Text ?? "").Trim().ToLowerInvariant().Replace(" ", "");
                        st.Region = region.Length > 0 ? region : Arm.DefaultRegion;
                    }
                    else st.Account = (AzureAccount)cAccount.SelectedItem;
                }
                st.LinkDays = AddCustomerRun.LinkDays;
                run.Storage = st;
            }
            return true;
        }

        // The tenant the Intune sign-in went to: its ID from the token, else the domain of the account.
        static string AddCustomerUi_Tenant(WebSignIn s)
        {
            string t = AddCustomerRun.TenantOf(s.HeldToken());
            if (!string.IsNullOrEmpty(t)) return t;
            string a = s.Account ?? "";
            int at = a.IndexOf('@');
            return at > 0 ? a.Substring(at + 1) : "";
        }

        // ---------- 3. create ----------

        void BuildCreate(List<Control> l)
        {
            l.Add(new SectionTitle("3. Create"));
            planRow = Row(Glyphs.Info, "What Create makes", PlanText(), null);
            l.Add(planRow);
            if (IntuneReady)
            {
                l.Add(Row(Glyphs2.Apps, "Add the platform script " + ScriptNames.Shown(book, run.Customer), "System context, no signature check, 64-bit PowerShell. When a script with that name is there, TrackVice asks before it replaces its content.", gScript));
                if (run.AddScript) BuildAssign(l);
            }
            l.Add(Row(Glyphs.Save, "Saved on this PC", "The customer " + run.Customer + (run.Tenant.Length > 0 ? " with the tenant " + run.Tenant : "") + " and the viewer link, encrypted for your Windows account. The customer code, encrypted. The script in " + folder + ".", null));
        }

        void Create()
        {
            if (busy) return;
            own = OwnStorage.Load(secrets);
            if (own == null) { note.Say("Hosted storage is not set up. Set it up in Settings > Hosted storage and agents.", true); return; }
            string problem = run.CreateProblem(IntuneReady);
            if (problem != null) { note.Say(problem, true); return; }
            string key = AddCustomerUi.PublicKey(keys);
            bool intune = IntuneReady && run.AddScript;
            Arm arm = run.OwnAzure ? ArmApi() : null;
            IntuneSetup api = intune ? new IntuneSetup(web, graphIn.Token) : null;
            run.IntuneError = "";
            Work("Creating...", delegate
            {
                DateTime now = DateTime.UtcNow;
                string keyProblem = OwnPublish.KeyProblem(web, own, key);
                if (keyProblem != null) throw new SetupException(keyProblem);
                if (run.OwnAzure) run.SetUpOwnAzure(arm, now, delegate (string p) { Ui(delegate { note.Say(p, false); }); });
                else if (run.Upload.Length == 0 || run.Container != run.ContainerName) run.MakeStorage(web, OwnWithKey(own), now);
                run.MakeCode(own, key);
                if (api != null)
                {
                    try
                    {
                        string tid = api.Tenant();
                        AddCustomerUi.CheckTenant(this, book, run.Customer, tid, web, graphIn.Token, graphIn.Account, "Add customer", demo);
                        string tp = AddCustomerRun.TenantProblem(book, run.Customer, tid);
                        if (tp != null) throw new SetupException(tp);
                        Customer other = AddCustomerRun.OtherInTenant(book, run.Customer, tid);
                        if (other != null && !AskOtherTenant(other)) throw new SetupException("Nothing was changed in Intune: the sign-in is to the tenant of " + other.Name + ".");
                        run.ToIntune(api, AskReplace);
                    }
                    catch (Exception ex) { run.IntuneError = ex.Message; }
                }
            }, delegate
            {
                Save();
                if (!demo && run.IntuneDone && run.IntuneError.Length == 0) StaleScriptsUi.Done(run.Customer);
                rail.Current = ResultPage;
                page = ResultPage;
            }, null);
        }

        bool AskReplace()
        {
            if (demo) return true;
            bool yes = false;
            string q = "Intune in " + (run.Tenant.Length > 0 ? run.Tenant : "this tenant") + " has a platform script called " + ScriptNames.Shown(book, run.Customer) + " already.\n\nReplace its content with the script for " + run.Customer + "? No keeps its content. Either way it is assigned to the group.";
            Invoke((MethodInvoker)delegate { yes = MessageBox.Show(this, q, "Add customer", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes; });
            return yes;
        }

        bool AskOtherTenant(Customer other)
        {
            if (demo) return true;
            bool yes = false;
            string q = "The Intune sign-in is to the tenant of the customer " + other.Name + ".\n\nAdd the platform script for " + run.Customer + " to that tenant? Its devices would then upload to the container of " + run.Customer + ".";
            Invoke((MethodInvoker)delegate { yes = MessageBox.Show(this, q, "Add customer", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes; });
            return yes;
        }

        void Save()
        {
            if (before == null) before = book.Current == null ? null : book.Current.Copy();
            run.SaveTo(book);
            if (live)
            {
                book.Save();
                CustomerUi.Edited(before);
            }
            CustomerCodes.Save(secrets, run.Customer, run.Code.ToString());
            // A search for the account may have found its ID and region; the key stays unkept.
            if (NeedOwnKey) SaveOwn(own, secrets);
            // The script holds the customer code: it is written to a file only when Save the script is chosen.
        }

        // ---------- result ----------

        void BuildResult(List<Control> l)
        {
            l.Add(new SectionTitle("Done"));
            l.Add(Row(Glyphs2.Device, run.Customer, "Saved in TrackVice with the viewer link, encrypted for your Windows account. Choose it at the top of Devices > Devices with the TrackVice agent.", null));
            l.Add(Row(Glyphs.Save, "Made", string.Join("\n", run.Done.ToArray()), null));
            if (run.IntuneError.Length > 0)
                l.Add(Row(Glyphs.Info, "Not done in Intune", run.IntuneError + "\nAdd the saved script as a platform script yourself, or use Customer code > Update the script in Intune later.", null));
            else if (!run.IntuneDone)
                l.Add(Row(Glyphs.Info, "Intune", "Nothing was changed in Intune. Add the saved script as a platform script: system context, no signature check, 64-bit PowerShell, assigned to a group of Autopilot devices.", null));
            else if (run.Group == null)
                l.Add(Row(Glyphs.Info, "Not assigned", "The platform script " + ScriptNames.Shown(book, run.Customer) + " is in Intune without an assignment. Assign it to a group of devices in Intune. " + AssignHint, null));
            l.Add(new SectionTitle("Keep these like a password"));
            l.Add(Row(Glyphs.Shield, "Customer code", CustomerCodes.Masked(run.Code != null ? run.Code.ToString() : "") + "\nIt holds the link that uploads to the customer's container.", CopyButton("customer code", delegate { return run.Code.ToString(); })));
            FlatButton bSave = SmallButton("Save the script (holds the code)\u2026", delegate
            {
                string path = AddCustomerUi.AskScriptPath(this, run.Customer);
                if (path == null) return;
                try { run.ScriptPath = path; AgentScript.Save(path, run.Script); note.Say("Saved. The file holds the customer code: delete it when you no longer need it.", false); }
                catch (Exception ex) { note.Say("Not saved: " + ex.Message, true); }
                Rebuild();
            });
            List<Control> bs = new List<Control>();
            bs.Add(CopyButton("script", delegate { return run.Script; }));
            bs.Add(bSave);
            if (run.ScriptPath.Length > 0 && PathReach.ShowOpen(run.ScriptPath)) bs.Add(SmallButton("Open", delegate { AddCustomerUi.OpenScript(run.ScriptPath); }));
            l.Add(Row(Glyphs2.Code, "Platform script", (run.ScriptPath.Length > 0 ? "Saved as " + run.ScriptPath + ". " : "Not saved on this PC. ") + "It holds the customer code: delete a saved file when you no longer need it.", new ButtonStrip(bs.ToArray())));
            l.Add(new SectionTitle("Next step"));
            string device = run.IntuneDone && run.Target == ScriptTarget.ChosenGroup && run.Group != null ? "one device of " + run.Customer + " that is in " + run.Group.Name : "one device of " + run.Customer;
            l.Add(Row(Glyphs2.Sync, "Enroll a test device", "Enroll or reset " + device + " with Autopilot. It appears in Devices > Devices with the TrackVice agent during device setup.", null));
        }
    }

    // The words next to the tick for automatic time zone, in Add customer and Customer code.
    static class AutoZoneUi
    {
        public const string Title = "Turn on automatic time zone on new devices";
        public const string Text = "Off by default. When it is on, the agent turns on Set time zone automatically when it is installed: it changes this device setting and allows Windows to use the device's location to find the zone, then asks Windows to sync the clock. Where one time zone fits all devices, the Intune setting for the time zone is better: see the guide.";
    }

    // A customer's code later: copy it, change the alert link, and put the new script in Intune.
    sealed class CustomerCodeDialog : GuideForm
    {
        readonly ISecretStore secrets;
        readonly Customer customer;
        readonly CustomerBook book;
        readonly OwnStorage own;
        readonly string container;
        // The storage account in the customer's own Azure that the code uploads to, or null.
        readonly string theirs;
        WebSignIn armIn;
        string armText = "";
        readonly FlatButton bArm;
        string code;
        readonly TextBox tAlert;
        readonly Toggle gZone;
        readonly FlatButton bSave, bGraph, bUpdate, bCheck, bFix, bLinks, bRemove, bGet;
        WebSignIn graphIn;
        ScriptCheck checkResult;
        string checkText = "";
        string saveText = "", graphText = "", updateText = "", linksText = "";

        public CustomerCodeDialog(Theme t, Customer c, CustomerBook book, IWeb web, ISecretStore secrets, string folder, bool isDemo) : base("Customer code for " + c.Name, t, web, isDemo)
        {
            customer = c;
            this.book = book;
            own = OwnStorage.Load(secrets);
            this.secrets = secrets;
            code = CustomerCodes.Load(secrets, c.Name) ?? "";
            Size = new Size(Dpi.S(800), Dpi.S(620));
            tAlert = Field(360, true);
            gZone = Kept(new Toggle());
            try
            {
                CustomerCode parsed = CustomerCode.Parse(code);
                tAlert.Text = parsed.Alert ?? "";
                gZone.On = parsed.AutoTimeZone;
            }
            catch (Exception) { }
            bSave = Button("Save", delegate { SaveAlert(); });
            bGraph = Button("Sign in", delegate { SignInIntune(); });
            bUpdate = Button("Update", delegate { UpdateIntune(); });
            bUpdate.Primary = true;
            bCheck = Button("Check", delegate { CheckIntune(); });
            bFix = Button("Assign only to devices", delegate { FixAssignments(); });
            bLinks = Button("New links", delegate { NewLinks(); });
            bGet = Button("Get the new links", delegate { GetLinks(); });
            bRemove = Button("Remove customer\u2026", delegate { RemoveCustomer(); });
            string upload = null;
            try { upload = CustomerCode.Parse(code).Upload; }
            catch (Exception) { }
            container = CustomerAccess.ContainerOf(own, upload);
            theirs = container == null ? CustomerStorageRenewal.AccountOf(code, own) : null;
            bArm = Button("Sign in", delegate { SignInAzure(); });
            Add(body);
            Rebuild();
        }

        public static bool Has(string customer)
        {
            return CustomerCodes.Load(YourStorageUi.Secrets, customer) != null;
        }

        public static void Open(IWin32Window owner, Theme t, Customer c)
        {
            using (CustomerCodeDialog d = new CustomerCodeDialog(t, c, CustomerUi.Book, YourStorageUi.Web, YourStorageUi.Secrets, AddCustomerUi.ScriptFolder, YourStorageUi.Demo))
            {
                d.Shown += delegate { if (SignIns.Has(d.web, d.customer.GraphClientId, d.customer.Tenant, IntuneScripts.ScriptScope)) d.SignInIntune(); };
                d.ShowDialog(owner);
            }
        }

        // A made-up customer with a code, for screenshots.
        public static CustomerCodeDialog ForDemo(Theme t)
        {
            MemorySecrets sec = YourStorageUi.DemoSecrets();
            IWeb w = new DemoStorageWeb(true);
            OwnStorage own = OwnStorage.Load(sec);
            AddCustomerRun r = new AddCustomerRun();
            r.Customer = "Contoso";
            r.Alert = "https://contoso.example/workflows/trackvice-alerts";
            r.MakeStorage(w, own, DateTime.UtcNow);
            r.MakeCode(own, AddCustomerUi.PublicKey(YourStorageUi.DemoKeys()));
            CustomerCodes.Save(sec, "Contoso", r.Code.ToString());
            CustomerBook b = CustomerBook.Demo();
            CustomerCodeDialog d = new CustomerCodeDialog(t, b.Find("Contoso"), b, w, sec, AddCustomerUi.ScriptFolder, true);
            d.SignInIntune();
            return d;
        }

        protected override void Build(List<Control> l)
        {
            l.Add(new SectionTitle(customer.Name));
            if (code.Length == 0)
            {
                l.Add(Row(Glyphs.Info, "No customer code", "TrackVice has no customer code for this customer on this PC: it was added by hand, or set up on another PC. Without the code this PC cannot make new links or update the script in Intune. Set up a customer makes a customer with a code; this one can be removed afterwards.", null));
                return;
            }
            l.Add(Row(Glyphs.Shield, "Customer code", CustomerCodes.Masked(code) + "\nKeep it like a password: it holds the link that uploads to the customer's container.", CopyButton("customer code", delegate { return code; })));
            FlatButton bScript = SmallButton("Save the script (holds the code)\u2026", delegate
            {
                string path = AddCustomerUi.AskScriptPath(this, customer.Name);
                if (path == null) return;
                try { AgentScript.Save(path, CustomerScript.For(code)); note.Say("Saved. The file holds the customer code: delete it when you no longer need it.", false); }
                catch (Exception ex) { note.Say("Not saved: " + ex.Message, true); }
            });
            l.Add(Row(Glyphs2.Code, "Script for the devices", "Copy it, or save it to a file. A saved file holds the customer code: delete it when you no longer need it.", new ButtonStrip(CopyButton("script", delegate { return CustomerScript.For(code); }), bScript)));
            l.Add(Row(Glyphs.Shield, "Alert link", "A Teams workflow link, or empty for no alerts.", tAlert));
            l.Add(Row(Glyphs.Info, AutoZoneUi.Title, AutoZoneUi.Text, gZone));
            l.Add(Row(Glyphs.Save, "Save", saveText.Length > 0 ? saveText : "Makes a new customer code with the alert link and the time zone setting. Devices use it when the script runs again.", bSave));
            l.Add(new SectionTitle("Intune"));
            bGraph.Text = graphIn != null && graphIn.SignedIn ? "Sign in again" : pending != null ? PendingLabel : "Sign in";
            l.Add(Row(Glyphs2.Sync, "Sign in to Intune", graphText.Length > 0 ? graphText : "To " + (customer.Tenant.Length > 0 ? customer.Tenant : "the tenant of the account you use") + ", with DeviceManagementScripts.ReadWrite.All. Signing in changes nothing.", bGraph));
            bUpdate.Enabled = graphIn != null && graphIn.SignedIn;
            l.Add(Row(Glyphs2.Apps, "Update the script in Intune", updateText.Length > 0 ? updateText : "Puts the script for this customer code in the platform script " + ScriptNames.Shown(book ?? CustomerUi.Book, customer.Name) + ". Its assignments are kept.", bUpdate));
            bCheck.Enabled = graphIn != null && graphIn.SignedIn;
            l.Add(Row(Glyphs2.Apps, "Check the script in Intune", checkText.Length > 0 ? checkText : "Reads the platform script " + ScriptNames.Shown(book ?? CustomerUi.Book, customer.Name) + " and its assignments, and tells if it runs as System and only for devices. Changes nothing.", bCheck));
            if (checkResult != null && checkResult.CanFix)
            {
                bFix.Text = checkResult.FixButton;
                bFix.AutoWidth();
                l.Add(Row(Glyphs.Shield, "Assign only to a device group", "Removes: " + string.Join(", ", checkResult.RemoveNames.ToArray()) + ". Keeps: " + string.Join(", ", checkResult.KeepNames.ToArray()) + ". Asks first.", bFix));
            }
            l.Add(new SectionTitle("Links"));
            if (container != null)
            {
                if (!own.KeyKept) l.Add(OwnSignInRow(own, "The account key of " + own.Account + " is not kept on this PC. Sign in to read it for New links; it is not kept."));
                l.Add(Row(Glyphs2.Sync, "New links", linksText.Length > 0 ? linksText : "Replaces the access policies of " + container + " with new ones and signs a new upload link and viewer link, valid for 2 years. The old links stop within 30 seconds, so devices with the old customer code can no longer upload. Then update the script in Intune. " + RotationWords.Warning, bLinks));
                l.Add(Row(Glyphs2.Sync, "Get the new links", "If the links were renewed on another PC, this takes the ones that are in Azure now, for this PC. Nothing in Azure is changed.", bGet));
            }
            else if (theirs != null)
            {
                bool signed = armIn != null && armIn.SignedIn;
                bArm.Text = signed ? "Sign in again" : pending != null && armIn != null ? PendingLabel : "Sign in";
                l.Add(Row(Glyphs2.Sync, "Sign in to the customer's Azure", armText.Length > 0 ? armText : "To " + (customer.Tenant.Length > 0 ? customer.Tenant : "the tenant of the account you use") + ", with Storage Account Contributor on " + theirs + ". Signing in changes nothing.", bArm));
                bLinks.Enabled = signed;
                l.Add(Row(Glyphs2.Sync, "New links", linksText.Length > 0 ? linksText : "Replaces the access policies of trackvice and trackvice-agent in the customer's storage account " + theirs + " and signs new links, valid for 2 years. The old links stop within 30 seconds, so devices with the old customer code can no longer upload or find updates. Then update the script in Intune. " + RotationWords.Warning, bLinks));
                bGet.Enabled = signed;
                l.Add(Row(Glyphs2.Sync, "Get the new links", "If the links were renewed on another PC, this takes the ones that are in " + theirs + " now, and keeps them on this PC. Nothing in Azure is changed.", bGet));
            }
            else l.Add(Row(Glyphs.Info, "New links", "The data of " + customer.Name + " is not in Hosted storage, so TrackVice cannot make new links for it.", null));
            l.Add(Row(Glyphs.Shield, "Remove customer", "Stops every link of " + customer.Name + " at once and removes the customer from TrackVice. Deleting the container with its data is a separate choice.", bRemove));
        }

        void SignInAzure()
        {
            if (busy && pending != null) { ShowCode(pending); return; }
            if (busy) return;
            WebSignIn s = SignIns.Get(web, Arm.ClientId, customer.Tenant, Arm.Scope);
            armIn = s;
            SignIn(s, delegate (string text) { armText = text; }, null, null, delegate { armText = ""; armIn = null; });
        }

        // New links in the customer's own storage account, as Set up a customer signs them.
        void NewLinksTheirs()
        {
            if (busy || theirs == null) return;
            if (armIn == null || !armIn.SignedIn) { note.Say("Sign in to the customer's Azure first.", true); return; }
            if (!demo && MessageBox.Show(this, RotationWords.Ask(customer.Name, theirs) + " The old links stop within 30 seconds, also for devices that cannot upload or find updates until they get the new script.", "New links", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.OK) return;
            int grace = !demo && MessageBox.Show(this, RotationWords.GraceAsk, "New links", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes ? RotationWords.GraceDays : 0;
            string old = code;
            Arm arm = new Arm(web, armIn.Token);
            CustomerStorageRenewal r = null;
            byte[] exe = demo ? null : RunningExe();
            string version = YourStorageUi.RunningVersion;
            Work("Making new links...", delegate { r = CustomerStorageRenewal.Make(arm, web, own, old, DateTime.UtcNow, exe, version, demo ? null : YourStorageUi.Keys, grace); }, delegate
            {
                Customer before = book != null && book.Current != null ? book.Current.Copy() : null;
                r.Keep(secrets, book, customer.Name);
                code = r.Code.ToString();
                if (book == CustomerUi.Book) { book.Save(); CustomerUi.Edited(before); }
                linksText = "New links in " + r.Account + ", signed with the policies " + r.Links.UploadPolicy + " and " + r.Links.ViewerPolicy + (r.Publish.Length > 0 ? " and new agent links" : "") + ", valid until " + r.Links.ExpiresUtc.ToLocalTime().ToString("d MMMM yyyy") + ". They work within 30 seconds. The customer code is new.";
                if (r.OldLinksWithoutPolicy) linksText += " The old links were signed without a policy, so they keep working until they expire or the account key is rotated.";
                if (r.GraceDays > 0) linksText += " The links before keep working for " + r.GraceDays + " days.";
                linksText += " Update the script in Intune to give it to new devices. " + RotationWords.VaultOffer;
                if (!demo) StaleScriptsUi.Add(new string[] { customer.Name });
                if (r.PlaceLine.Length > 0) linksText += " " + r.PlaceLine;
                if (!demo && graphIn != null && graphIn.SignedIn) BeginInvoke((MethodInvoker)delegate { UpdateIntune(); });
            }, null);
        }

        // Takes the links that are on the account now (made by a renewal on another PC) for this PC. Nothing is written to Azure.
        void GetLinks()
        {
            if (busy) return;
            string old = code;
            if (theirs != null)
            {
                if (armIn == null || !armIn.SignedIn) { note.Say("Sign in to the customer's Azure first.", true); return; }
                Arm arm = new Arm(web, armIn.Token);
                CustomerStorageRenewal r = null;
                Work("Getting the new links...", delegate { r = CustomerStorageRenewal.GetExisting(arm, web, own, old, DateTime.UtcNow); }, delegate
                {
                    Customer before = book != null && book.Current != null ? book.Current.Copy() : null;
                    r.Keep(secrets, book, customer.Name);
                    code = r.Code.ToString();
                    if (book == CustomerUi.Book) { book.Save(); CustomerUi.Edited(before); }
                    if (!demo) StaleScriptsUi.Add(new string[] { customer.Name });
                    linksText = "Took the links of " + r.Account + " as they are, made " + r.MadeUtc.ToLocalTime().ToString("d MMMM yyyy HH:mm", CultureInfo.InvariantCulture) + ", valid until " + r.Links.ExpiresUtc.ToLocalTime().ToString("d MMMM yyyy", CultureInfo.InvariantCulture) + ". Nothing in Azure was changed. Update the script in Intune to give the code to new devices.";
                    if (!demo && graphIn != null && graphIn.SignedIn) BeginInvoke((MethodInvoker)delegate { UpdateIntune(); });
                }, null);
                return;
            }
            if (container == null) return;
            if (!own.KeyKept && !OwnSignedIn) { note.Say("Sign in to Azure first.", true); return; }
            CustomerRenewal h = null;
            Work("Getting the new links...", delegate { h = CustomerRenewal.GetExisting(web, OwnWithKey(own), old, DateTime.UtcNow); }, delegate
            {
                code = h.Code.ToString();
                CustomerCodes.Save(secrets, customer.Name, code);
                Customer c = customer.Copy();
                c.AgentLocation = h.Links.Viewer;
                if (book != null && book.Find(customer.Name) != null)
                {
                    Customer before = book.Current == null ? null : book.Current.Copy();
                    book.Update(customer.Name, c);
                    if (book == CustomerUi.Book) { book.Save(); CustomerUi.Edited(before); }
                }
                if (!demo) StaleScriptsUi.Add(new string[] { customer.Name });
                linksText = "Took the links that are in " + container + " now. Nothing in Azure was changed. Update the script in Intune to give the code to new devices.";
            }, null);
        }

        static byte[] RunningExe()
        {
            try { return File.ReadAllBytes(Program.Location); }
            catch (Exception) { return null; }
        }

        void NewLinks()
        {
            if (theirs != null) { NewLinksTheirs(); return; }
            if (busy || container == null) return;
            if (!own.KeyKept && !OwnSignedIn) { note.Say("Sign in to Azure first.", true); return; }
            if (!demo && MessageBox.Show(this, "Make new links for " + customer.Name + "? The old upload and viewer links stop within 30 seconds. " + RotationWords.Warning, "New links", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.OK) return;
            string old = code;
            CustomerRenewal r = null;
            Work("Making new links...", delegate { r = CustomerRenewal.Make(web, OwnWithKey(own), old, DateTime.UtcNow); }, delegate
            {
                code = r.Code.ToString();
                CustomerCodes.Save(secrets, customer.Name, code);
                Customer c = customer.Copy();
                c.AgentLocation = r.Links.Viewer;
                if (book != null && book.Find(customer.Name) != null)
                {
                    Customer before = book.Current == null ? null : book.Current.Copy();
                    book.Update(customer.Name, c);
                    if (book == CustomerUi.Book) { book.Save(); CustomerUi.Edited(before); }
                }
                linksText = "New links signed with the policies " + r.Links.UploadPolicy + " and " + r.Links.ViewerPolicy + ", valid until " + r.Links.ExpiresUtc.ToLocalTime().ToString("d MMMM yyyy") + ". They work within 30 seconds. The customer code is new.";
                if (r.OldLinksWithoutPolicy) linksText += " The old links were signed without a policy, so they keep working until they expire or the account key is rotated.";
                linksText += " Update the script in Intune to give it to new devices. " + RotationWords.VaultOffer;
                if (!demo) StaleScriptsUi.Add(new string[] { customer.Name });
                // Signed in to Intune already: offer the update at once, with its own question.
                if (!demo && graphIn != null && graphIn.SignedIn) BeginInvoke((MethodInvoker)delegate { UpdateIntune(); });
            }, null);
        }

        void RemoveCustomer()
        {
            if (busy) return;
            using (RemoveCustomerDialog d = new RemoveCustomerDialog(theme, customer, book ?? CustomerUi.Book, web, secrets, demo))
            {
                d.ShowDialog(this);
                if (d.Removed) Close();
            }
        }

        void SaveAlert()
        {
            CustomerCode c;
            try { c = CustomerCodeChange.WithSettings(code, tAlert.Text, gZone.On); }
            catch (Exception ex) { note.Say(ex.Message, true); return; }
            code = c.ToString();
            CustomerCodes.Save(secrets, customer.Name, code);
            saveText = "Saved a new customer code.";
            saveText += " Update the script in Intune to give it to new devices.";
            Rebuild();
        }

        void SignInIntune()
        {
            if (busy && pending != null) { ShowCode(pending); return; }
            if (busy) return;
            WebSignIn s = SignIns.Get(web, customer.GraphClientId, customer.Tenant, IntuneScripts.ScriptScope);
            graphIn = s;
            SignIn(s, delegate (string text) { graphText = text; }, null, null, delegate { graphText = ""; graphIn = null; });
        }

        // GroupMember.Read.All, for the groups the script is assigned to. Null when the sign-in has no token for it.
        Func<string> GroupToken()
        {
            WebSignIn g = graphIn.For(IntuneScripts.GroupScope);
            if (!g.SignedIn && !g.Quiet()) return null;
            return g.Token;
        }

        void CheckIntune()
        {
            if (busy || graphIn == null || !graphIn.SignedIn) return;
            WebSignIn root = graphIn;
            ScriptCheck r = null;
            CustomerBook b = book ?? CustomerUi.Book;
            string name = customer.Name;
            CustomerWay w = demo ? null : CustomerWaysUi.Find(name);
            Work("Reading the script in Intune...", delegate
            {
                ScriptCheckApi api = new ScriptCheckApi(web, root.Token, GroupToken());
                // The same lookup as Check my setup: the saved ID, the chosen title, the customer's name, the old name.
                string tid = "";
                try { tid = new IntuneSetup(web, root.Token).Tenant(); }
                catch (Exception) { tid = ""; }
                string saved = w != null && string.Equals(w.ScriptTenant, tid ?? "", StringComparison.OrdinalIgnoreCase) ? w.ScriptId : "";
                FoundScript found;
                r = api.CheckCustomerScript(b, name, saved, out found);
            }, delegate
            {
                checkResult = r;
                checkText = r.Text;
            }, delegate { checkResult = null; checkText = ""; });
        }

        void FixAssignments()
        {
            if (busy || graphIn == null || !graphIn.SignedIn || checkResult == null || !checkResult.CanFix) return;
            if (!demo && MessageBox.Show(this, checkResult.FixQuestion, "Customer code", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            WebSignIn root = graphIn;
            ScriptCheck c = checkResult;
            Work("Changing the assignments in Intune...", delegate { new ScriptCheckApi(web, root.Token, null).Fix(c); }, delegate
            {
                checkResult = null;
                checkText = "The platform script " + ScriptNames.Shown(book ?? CustomerUi.Book, customer.Name) + " is now assigned only to " + string.Join(", ", c.KeepNames.ToArray()) + ". Check again to see it.";
            }, null);
        }

        void UpdateIntune()
        {
            if (busy || graphIn == null || !graphIn.SignedIn) return;
            if (!demo && MessageBox.Show(this, "Replace the content of the platform script " + ScriptNames.Shown(book ?? CustomerUi.Book, customer.Name) + " in Intune" + (customer.Tenant.Length > 0 ? " in " + customer.Tenant : "") + (graphIn.Account != null ? ", signed in as " + graphIn.Account : "") + ", with the script for this customer code?", "Customer code", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            IntuneSetup api = new IntuneSetup(web, graphIn.Token);
            string c = code;
            CustomerBook b = book ?? CustomerUi.Book;
            string name = customer.Name;
            Work("Updating the script in Intune...", delegate
            {
                string tid = api.Tenant();
                AddCustomerUi.CheckTenant(this, b, name, tid, web, graphIn.Token, graphIn.Account, "Customer code", demo);
                string tp = AddCustomerRun.TenantProblem(b, name, tid);
                if (tp != null) throw new SetupException(tp);
                Customer other = AddCustomerRun.OtherInTenant(b, name, tid);
                if (other != null && !demo)
                {
                    bool yes = false;
                    string q = "The Intune sign-in is to the tenant of the customer " + other.Name + ".\n\nPut the script for " + name + " in that tenant? Its devices would then upload to the container of " + name + ".";
                    Invoke((MethodInvoker)delegate { yes = MessageBox.Show(this, q, "Customer code", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes; });
                    if (!yes) throw new SetupException("Nothing was changed in Intune: the sign-in is to the tenant of " + other.Name + ".");
                }
                CustomerWay w = demo ? null : CustomerWaysUi.Find(name);
                string saved = w != null && string.Equals(w.ScriptTenant, tid ?? "", StringComparison.OrdinalIgnoreCase) ? w.ScriptId : "";
                CustomerCodeChange.UpdateIntune(api, name, c, saved, CustomerNames.ScriptTitleOf(b, name));
            }, delegate
            {
                if (!demo) StaleScriptsUi.Done(name);
                updateText = "The platform script " + CustomerNames.ScriptTitleOf(book ?? CustomerUi.Book, name) + " has the new content, name and description. Devices that run it from now on get the new customer code.";
            }, null);
        }
    }

    public sealed partial class MainForm
    {
        PublishNote publishNote;

        void OpenAddCustomer(bool demo)
        {
            if (!demo) Telemetry.Count("add_customer");
            if (demo)
            {
                using (AddCustomerDialog d = AddCustomerDialog.ForDemo(theme, 0, null)) d.ShowDialog(this);
                return;
            }
            if (YourStorageUi.Load() == null && !Features.HostedOffered(false))
            {
                // Add customer needs Hosted storage, which is coming later: Set up a customer makes the customer with its own storage.
                Status("Add customer needs Hosted storage. " + Features.HostedLater + " Set up a customer keeps the data in the customer's own Azure.");
                OpenSetupWizard();
                return;
            }
            if (YourStorageUi.Load() == null)
            {
                using (YourStorageDialog s = YourStorageDialog.ForLive(theme)) s.ShowDialog(this);
                if (YourStorageUi.Load() == null) return;
            }
            using (AddCustomerDialog d = AddCustomerDialog.ForLive(theme)) d.ShowDialog(this);
        }

        // At start: when Hosted storage has an older TrackVice than this one, the status bar offers to publish it.
        void CheckYourStorage()
        {
            if (start.Shot != null) return;
            OwnStorage own = YourStorageUi.Load();
            if (own == null) return;
            string running = YourStorageUi.RunningVersion;
            IWeb w = YourStorageUi.Web;
            ISecretStore s = YourStorageUi.Secrets;
            Thread th = new Thread(delegate ()
            {
                string published = own.PublishedVersion;
                try
                {
                    published = OwnPublish.Published(w, own.AgentRead) ?? "";
                    if (published != own.PublishedVersion) { own.PublishedVersion = published; own.Save(s); }
                }
                catch (Exception) { }
                if (!OwnPublish.Needed(own, published, running)) return;
                try { BeginInvoke((MethodInvoker)delegate { ShowPublishNote(running); }); }
                catch (Exception) { }
            });
            th.IsBackground = true;
            th.Start();
        }

        void ShowPublishNote(string running)
        {
            if (publishNote == null)
            {
                publishNote = new PublishNote();
                publishNote.Dock = DockStyle.Right;
                publishNote.PublishClicked += Safe.Wrap(delegate
                {
                    publishNote.Say("Publishing TrackVice " + running + " to Hosted storage...", false);
                    YourStorageUi.PublishRunning(this, delegate (string msg, bool ok)
                    {
                        if (ok) publishNote.Visible = false;
                        else publishNote.Say(OwnPublish.Prompt(running), true);
                        Status(msg);
                    });
                });
                themed.Add(publishNote);
                statusBar.Controls.Add(publishNote);
                statusLeft.BringToFront();
                publishNote.ApplyTheme(theme);
            }
            publishNote.Say(OwnPublish.Prompt(running), true);
            publishNote.Visible = true;
            ShowPublishBanner(running);
            RegisterPublishTile();
        }

        Form ShotAddCustomer()
        {
            switch (start.Page)
            {
                case "addcustomer": return AddCustomerDialog.ForDemo(theme, start.Tab, start.Select);
                case "yourstorage": return YourStorageDialog.ForDemo(theme, start.Tab);
                case "yourstorage-settings":
                    // --select empty shows the section as it is before Hosted storage is set up.
                    if (start.Select == "empty") YourStorageUi.Secrets = new MemorySecrets();
                    else YourStorageUi.UseDemo();
                    SettingsDialog sd = new SettingsDialog(theme, SettingsCatalog.Storage);
                    // Scrolled to the Hosted storage section.
                    sd.Shown += delegate { sd.BeginInvoke((MethodInvoker)delegate { foreach (Control c in sd.Controls) { Panel p = c as Panel; if (p != null && p.AutoScroll) p.AutoScrollPosition = new Point(0, Dpi.S(start.Tab >= 0 ? start.Tab : 1500)); } }); };
                    return sd;
                case "customercode": return CustomerCodeDialog.ForDemo(theme);
                case "storagesecurity": return StorageSecurityDialog.ForDemo(theme);
                case "removecustomer": return RemoveCustomerDialog.ForDemo(theme, start.Select);
                case "appregistration": return AppRegistrationDialog.ForDemo(theme, start.Tab);
                default: ShowPublishNote(YourStorageUi.RunningVersion); if (start.Select == "tspackage") ShotTsPackageLine(); return null;
            }
        }
    }
}
