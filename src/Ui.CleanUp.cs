namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.Windows.Forms;

    // Hidden is only a way to ask for the list of hidden devices (OpenCleanUp opens that window).
    public enum CleanMode { Clean, Hide, Hidden }

    // Clean up devices and Hide from the dashboard: pick devices (a list, a date, a name with *), see what is found, type
    // the customer name, delete, and see a result with Retry per step. Hide uses the same picker and deletes nothing.
    sealed class CleanUpDialog : GuideForm
    {
        public const string Shot = "cleanup";
        enum Pg { Pick, Plan, Confirm, Result }

        Pg pg = Pg.Pick;
        readonly Customer customer;
        readonly CleanMode mode;
        readonly ISecretStore secrets;
        readonly Func<List<CleanDevice>> known;
        readonly HiddenDevices hiddenStore;
        OwnStorage own;
        string hostedContainer, account;
        ICleanStore demoStore;
        ICleanLocal localPc;
        WebSignIn armIn;
        string armText = "";
        readonly FlatButton bArm, bRead, bAll, bNone, bPrimary, bBack;
        readonly TextBox tPattern, tConfirm;
        readonly DateTimePicker tBefore;
        readonly Table<CleanDevice> table = new Table<CleanDevice>();
        readonly Panel tableHost;
        readonly Dictionary<string, Toggle> toggles = new Dictionary<string, Toggle>();
        CleanInventory inv;
        List<CleanDevice> devices = new List<CleanDevice>();
        readonly HashSet<string> hand = new HashSet<string>(StringComparer.OrdinalIgnoreCase), off = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        List<CleanDevice> picked = new List<CleanDevice>(), leftOut = new List<CleanDevice>();
        CleanUpPlan plan;
        bool running, read;

        // No device counts as still deploying: hiding is safe on one that is.
        static readonly DateTime NoActive = DateTime.MaxValue;

        CleanUpDialog(Theme t, Customer c, CleanMode mode, IWeb web, ISecretStore secrets, HiddenDevices hidden, Func<List<CleanDevice>> known, bool isDemo)
            : base(mode == CleanMode.Clean ? "Clean up " + c.Name : "Hide devices of " + c.Name, t, web, isDemo)
        {
            customer = c;
            this.mode = mode;
            this.secrets = secrets;
            this.known = known;
            hiddenStore = hidden ?? HiddenDevices.Shared;
            Size = new Size(Dpi.S(900), Dpi.S(820));
            bArm = Button("Sign in", delegate { SignInAzure(null); });
            bRead = Button("Read the devices", delegate { ReadDevices(); });
            bRead.Primary = true;
            bAll = Button("Tick all", delegate { TickAll(true); });
            bNone = Button("Untick all", delegate { TickAll(false); });
            tPattern = Field(260, false);
            tPattern.TextChanged += delegate { if (pg == Pg.Pick) Repick(); };
            tBefore = new DateTimePicker();
            tBefore.Format = DateTimePickerFormat.Short;
            tBefore.ShowCheckBox = true;
            tBefore.Checked = false;
            tBefore.Width = Dpi.S(150);
            tBefore.Value = DateTime.Today.AddDays(-30);
            tBefore.ValueChanged += delegate { if (pg == Pg.Pick) Repick(); };
            Kept(tBefore);
            tConfirm = Field(260, false);
            tConfirm.TextChanged += delegate { Nav(); };
            table.Col("Pick", 56, delegate (CleanDevice d) { return IsPicked(d) ? "✓" : ""; });
            Column<CleanDevice> name = table.Col("Device", 260, delegate (CleanDevice d) { return d.Name; });
            name.Fill = true;
            table.Col("Last seen", 140, delegate (CleanDevice d) { return Txt.Ago(d.LastSeenUtc, DateTime.UtcNow); });
            table.Col("Sessions", 80, delegate (CleanDevice d) { return d.Deployments.ToString(); });
            table.Col("State", 140, delegate (CleanDevice d) { return d.State; });
            table.ApplyTheme(t);
            table.Grid.CellClick += delegate (object s, DataGridViewCellEventArgs e)
            {
                if (e.RowIndex >= 0 && e.RowIndex < table.Rows.Count) TogglePick(table.Rows[e.RowIndex]);
            };
            table.Grid.KeyDown += delegate (object s, KeyEventArgs e)
            {
                CleanDevice d = table.Current;
                if (e.KeyCode == Keys.Space && d != null) { e.Handled = true; e.SuppressKeyPress = true; TogglePick(d); }
            };
            tableHost = Kept(new Panel());
            tableHost.Height = Dpi.S(340);
            table.Grid.Dock = DockStyle.Fill;
            tableHost.Controls.Add(table.Grid);
            // The footer, from the right: the main button, Close, Back. A control added later sits further right.
            footer.Controls.Remove(bClose);
            bBack = AddFooterButton("Back", false, delegate { Back(); });
            Panel gap = new Panel();
            gap.Width = Dpi.S(8);
            gap.Dock = DockStyle.Right;
            footer.Controls.Add(gap);
            bClose.Primary = false;
            bClose.Dock = DockStyle.Right;
            footer.Controls.Add(bClose);
            bPrimary = AddFooterButton("Next", true, delegate { Primary(); });
            Add(body);
            if (!isDemo) FindTarget();
            if (mode == CleanMode.Hide) LoadKnown();
            Rebuild();
            Nav();
        }

        // ---------- opening ----------

        public static void Open(IWin32Window owner, Theme t, Customer c, CleanMode mode, Func<List<CleanDevice>> known)
        {
            if (c == null) return;
            using (CleanUpDialog d = new CleanUpDialog(t, c, mode, YourStorageUi.Web, YourStorageUi.Secrets, HiddenDevices.Shared, known, false))
            {
                d.localPc = new CleanLocalPc(RecentStore.Current ?? new RecentStore(RecentStore.DefaultPath), new OverviewListCache(OverviewListCache.DefaultFolder), DeviceLogs.Root, HiddenDevices.Shared);
                d.ShowDialog(owner);
            }
        }

        // --page cleanup --select pick|plan|confirm|result (and the same for hide with hide-pick|hide-result).
        public static CleanUpDialog ForShot(Theme t, string select)
        {
            DateTime now = DateTime.UtcNow;
            bool hide = select != null && select.StartsWith("hide");
            Customer c = new Customer();
            c.Name = "Contoso";
            HiddenDevices h = new HiddenDevices(null);
            DemoCleanStore store = new DemoCleanStore(now);
            CleanUpDialog d = new CleanUpDialog(t, c, hide ? CleanMode.Hide : CleanMode.Clean, null, null, h, delegate { return new CleanInventory { Target = CleanTarget.CustomerStorage("stcontosotv01"), Sessions = store.List(Arm.Sessions, AgentData.Prefix) }.Devices(now); }, true);
            d.demoStore = store;
            d.localPc = new DemoCleanLocal();
            d.account = "stcontosotv01";
            if (hide) { d.LoadKnown(); }
            else d.ReadDevices();
            string s = (select ?? "pick").Replace("hide-", "");
            d.tPattern.Text = "CONTOSO-TEST-*";
            if (s == "pick") { d.Rebuild(); d.Nav(); return d; }
            d.hand.Add("CONTOSO-LT0451");
            d.Repick();
            d.Primary();
            if (hide) return d;
            if (s == "plan") return d;
            d.Primary();
            d.tConfirm.Text = c.Name;
            d.Rebuild();
            if (s == "confirm") return d;
            store.Failing.Add("logs/contoso-test-03.zip");
            d.Primary();
            return d;
        }

        // ---------- the storage of the customer ----------

        void FindTarget()
        {
            try
            {
                own = OwnStorage.Load(secrets);
                OffboardContext probe = new OffboardContext();
                probe.Customer = customer;
                probe.Secrets = secrets;
                probe.Own = own;
                bool old;
                hostedContainer = OffboardCustomer.Container(probe, out old);
                account = hostedContainer == null ? OffboardCustomer.Account(probe) : null;
            }
            catch (Exception) { hostedContainer = null; account = null; }
        }

        bool HasStorage
        {
            get { return demo || hostedContainer != null || account != null; }
        }

        CleanTarget Target()
        {
            return hostedContainer != null ? CleanTarget.HostedStorage(hostedContainer) : CleanTarget.CustomerStorage(account);
        }

        string Where
        {
            get { return hostedContainer != null ? "Hosted storage" : "the storage account " + account; }
        }

        bool Signed
        {
            get
            {
                if (demo) return true;
                if (hostedContainer != null) return own != null && (own.KeyKept || OwnSignedIn);
                return armIn != null && armIn.SignedIn;
            }
        }

        // The store with a link signed for this run. Called in a running step, so a Retry after a new sign-in gets a new link.
        ICleanStore MakeStore()
        {
            if (demoStore != null) return demoStore;
            Func<DateTime> clock = delegate { return DateTime.UtcNow; };
            if (hostedContainer != null) return new AzureCleanStore(web, OwnWithKey(own), clock);
            Arm arm = new Arm(web, delegate
            {
                WebSignIn s = armIn;
                if (s == null) throw new SetupException("Sign in to Azure first.", 401, OffboardSignIn.Code);
                return s.Token();
            });
            AzureAccount a = OffboardStorage.Find(arm, account);
            if (a == null) throw new SetupException("The storage account " + account + " is not in the subscriptions your account sees in this tenant. Sign in with an account that has Storage Account Contributor on it.");
            if (a.SharedKeyOff) throw new SetupException("Key access is off for " + account + ", so TrackVice cannot make the link it deletes with. Turn on Allow storage account key access for the clean up, or delete the blobs in the Azure portal.");
            OwnStorage o = OwnStorage.Make(a, arm.Key(a), "", DateTime.UtcNow);
            return new AzureCleanStore(web, o, clock);
        }

        void SignInAzure(Action then)
        {
            if (busy && pending != null) { ShowCode(pending); return; }
            if (busy) return;
            if (hostedContainer != null) { SignInOwn(); return; }
            WebSignIn s = SignIns.Get(web, Arm.ClientId, customer.Tenant, Arm.Scope);
            armIn = s;
            SignIn(s, delegate (string text) { armText = text; }, null, then == null ? null : (Action)delegate { BeginInvoke((MethodInvoker)delegate { then(); }); }, delegate { armText = ""; armIn = null; });
        }

        protected override void OwnSignedInNow()
        {
            Rebuild();
            Nav();
        }

        // ---------- reading ----------

        void ReadDevices()
        {
            if (busy) return;
            if (!Signed) { SignInAzure(delegate { ReadDevices(); }); return; }
            CleanInventory got = null;
            Work("Reading the devices in " + Where + "...", delegate { got = CleanInventory.Read(MakeStore(), Target()); }, delegate
            {
                inv = got;
                read = true;
                devices = inv.Devices(DateTime.UtcNow);
                note.Say(devices.Count == 0 ? "There are no devices in " + Where + "." : "Read " + devices.Count + (devices.Count == 1 ? " device." : " devices."), false);
                Repick();
            }, null);
        }

        // Hide needs no sign-in: it lists the devices Overview and the recent list know.
        void LoadKnown()
        {
            devices = known != null ? known() : new List<CleanDevice>();
            read = true;
            foreach (string h in hiddenStore.Of(customer.Name)) hand.Remove(h);
            devices.RemoveAll(delegate (CleanDevice d) { return hiddenStore.Is(customer.Name, d.Name); });
            Repick();
        }

        // ---------- the pick ----------

        bool IsPicked(CleanDevice d)
        {
            foreach (CleanDevice p in picked) if (string.Equals(p.Name, d.Name, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        void Recompute()
        {
            CleanPick p = new CleanPick();
            foreach (string h in hand) p.Names.Add(h);
            p.Pattern = tPattern.Text;
            if (tBefore.Checked) p.Before = DateTime.SpecifyKind(tBefore.Value.Date, DateTimeKind.Local).ToUniversalTime();
            picked = new List<CleanDevice>();
            leftOut = new List<CleanDevice>();
                        p.Resolve(devices, mode == CleanMode.Clean ? DateTime.UtcNow : NoActive, picked, leftOut);
            picked.RemoveAll(delegate (CleanDevice d) { return off.Contains(d.Name); });
            leftOut.RemoveAll(delegate (CleanDevice d) { return off.Contains(d.Name); });
        }

        void TogglePick(CleanDevice d)
        {
            if (pg != Pg.Pick || busy) return;
            if (IsPicked(d)) { hand.Remove(d.Name); off.Add(d.Name); }
            else { off.Remove(d.Name); hand.Add(d.Name); }
            Repick();
        }

        void TickAll(bool on)
        {
            if (pg != Pg.Pick || busy) return;
            hand.Clear();
            off.Clear();
            if (on) foreach (CleanDevice d in devices) hand.Add(d.Name);
            else foreach (CleanDevice d in devices) off.Add(d.Name);
            Repick();
        }

        // The list and the footer, without building the page again, so the box being typed in keeps the focus.
        void Repick()
        {
            Recompute();
            table.SetRows(devices);
            table.Grid.Invalidate();
            string text = picked.Count + (picked.Count == 1 ? " device is picked." : " devices are picked.");
            if (leftOut.Count > 0) text += " " + leftOut.Count + (leftOut.Count == 1 ? " is" : " are") + " left out because " + (leftOut.Count == 1 ? "it is" : "they are") + " still deploying. Tick by hand to include.";
            if (pg == Pg.Pick) note.Say(text, false);
            Nav();
        }

        // ---------- the footer ----------

        protected override void Nav()
        {
            if (bPrimary == null) return;
            bool result = pg == Pg.Result;
            bPrimary.Visible = !result;
            bBack.Visible = pg == Pg.Plan || pg == Pg.Confirm;
            bClose.Primary = result;
            bClose.Invalidate();
            bool on = !busy && !running;
            switch (pg)
            {
                case Pg.Pick:
                    bPrimary.Text = mode == CleanMode.Hide ? "Hide " + picked.Count + (picked.Count == 1 ? " device" : " devices") : "Next";
                    on = on && read && picked.Count > 0;
                    break;
                case Pg.Plan:
                    bPrimary.Text = "Next";
                    on = on && plan != null && (plan.Chosen > 0 || plan.LocalCounts.Total > 0);
                    break;
                case Pg.Confirm:
                    bPrimary.Text = plan != null ? plan.DeleteButton : "Delete";
                    on = on && plan != null;
                    break;
            }
            bPrimary.AutoWidth();
            bPrimary.Width = Math.Max(bPrimary.Width + Dpi.S(8), Dpi.S(160));
            bPrimary.Enabled = on;
            bBack.Enabled = !busy && !running;
            bClose.Enabled = !running;
        }

        void Primary()
        {
            if (busy || running) return;
            switch (pg)
            {
                case Pg.Pick:
                    if (picked.Count == 0) return;
                    if (mode == CleanMode.Hide) { DoHide(); return; }
                    plan = CleanUpPlan.Build(inv, customer.Name, picked, localPc, false);
                    toggles.Clear();
                    pg = Pg.Plan;
                    note.Say("Nothing is deleted yet. Untick what should stay, then Next.", false);
                    break;
                case Pg.Plan:
                    pg = Pg.Confirm;
                    tConfirm.Text = "";
                    note.Say("", false);
                    break;
                case Pg.Confirm:
                    if (!CleanUp.Confirms(tConfirm.Text, customer.Name)) { note.Say("Type " + customer.Name + " exactly as shown to confirm.", true); return; }
                    pg = Pg.Result;
                    RunAll(null);
                    break;
            }
            Rebuild();
            Nav();
            if (pg == Pg.Confirm) { try { tConfirm.Focus(); } catch (Exception) { } }
        }

        void Back()
        {
            if (busy || running) return;
            if (pg == Pg.Confirm) pg = Pg.Plan;
            else if (pg == Pg.Plan) pg = Pg.Pick;
            note.Say("", false);
            Rebuild();
            if (pg == Pg.Pick) Repick();
            Nav();
        }

        // ---------- hide ----------

        void DoHide()
        {
            List<string> names = new List<string>();
            foreach (CleanDevice d in picked) names.Add(d.Name);
            hiddenStore.Hide(customer.Name, names);
            pg = Pg.Result;
            note.Say("Hidden " + names.Count + (names.Count == 1 ? " device." : " devices."), false);
            Rebuild();
            Nav();
        }

        // ---------- deleting ----------

        // kind: Retry of one step; null runs everything that is ticked.
        void RunAll(string kind)
        {
            if (running) return;
            running = true;
            CleanUpPlan p = plan;
            Work("Deleting...", delegate
            {
                ICleanStore store = null;
                try { store = MakeStore(); }
                catch (SetupException ex)
                {
                    // Not signed in or not allowed to read the key: nothing is tried, and the steps wait for Retry.
                    p.Blocked = ex.Message + " Choose Sign in, then Retry.";
                    foreach (CleanStep s in p.Steps) if (s.Selected && !s.Finished && s.Found > 0) { s.State = CleanState.Failed; s.Problems.Clear(); s.Problems.Add("Not tried. " + p.Blocked); }
                    return;
                }
                Action<CleanStep> progress = delegate (CleanStep s) { Ui(delegate { if (!IsDisposed) { note.Say(s.Title + ": " + s.Result, s.State == CleanState.Failed); Rebuild(); } }); };
                if (kind == null) CleanUpRun.Run(p, store, localPc, progress);
                else CleanUpRun.Retry(p, kind, store, localPc, progress);
            }, delegate
            {
                running = false;
                note.Say(p.AnyFailed || (p.Local != null && p.Local.State == CleanState.Failed) ? "Some steps did not finish. Retry runs them again." : "Done. " + p.Devices.Count + (p.Devices.Count == 1 ? " device was cleaned up." : " devices were cleaned up."), p.AnyFailed);
                Nav();
            }, delegate { running = false; Nav(); });
        }

        // ---------- the pages ----------

        protected override void Build(List<Control> l)
        {
            if (pg == Pg.Plan) { BuildPlan(l); return; }
            if (pg == Pg.Confirm) { BuildConfirm(l); return; }
            if (pg == Pg.Result) { BuildResult(l); return; }
            BuildPick(l);
        }

        void BuildPick(List<Control> l)
        {
            if (mode == CleanMode.Hide)
            {
                l.Add(new SectionTitle("Hide from the dashboard · " + customer.Name));
                l.Add(new StatusCard(StatusCard.Kinds.Note, "Nothing is deleted", "Hidden devices are left out of Overview, Devices, Reports and the counts of " + customer.Name + ". They stay in the storage. Hidden devices in the More menu of the customer card shows them again."));
            }
            else
            {
                l.Add(new SectionTitle("Clean up · " + customer.Name));
                if (!HasStorage)
                {
                    l.Add(new StatusCard(StatusCard.Kinds.Note, "Clean up needs storage that Set up a customer made", "The data of " + customer.Name + " is not in customer storage or Hosted storage. For a file share or your own web server, delete the files there. Hide from the dashboard still works."));
                    return;
                }
                l.Add(Row(Glyphs.Info, "What it deletes", "The sessions, logs, live view summaries and diagnostics requests of the devices you pick, in " + Where + ". Only what TrackVice made for them. History records stay unless you tick them in the next step.", null));
                if (!demo && !read)
                {
                    bool signed = Signed;
                    if (hostedContainer != null && own != null && !own.KeyKept) l.Add(OwnSignInRow(own, "The account key of Hosted storage is not kept on this PC. Sign in to read it for this clean up. It is not kept."));
                    else if (hostedContainer == null)
                    {
                        bArm.Text = signed ? "Signed in" : pending != null && armIn != null ? PendingLabel : "Sign in";
                        bArm.Enabled = !signed;
                        bArm.AutoWidth();
                        l.Add(Row(Glyphs2.Sync, "Sign in to the customer's Azure", armText.Length > 0 ? armText : "Needs Storage Account Contributor on " + account + ". TrackVice makes a link for two hours and uses only that.", bArm));
                    }
                    bRead.Enabled = !busy;
                    bRead.AutoWidth();
                    bRead.Width += Dpi.S(8);
                    l.Add(Row(Glyphs2.Sync, "Read the devices", "Lists the devices in " + Where + ". Reading changes nothing.", bRead));
                    return;
                }
            }
            if (devices.Count == 0)
            {
                l.Add(new StatusCard(StatusCard.Kinds.Note, "No devices", mode == CleanMode.Hide ? "Overview knows no device of " + customer.Name + " that is not hidden already." : "There are no devices in " + Where + "."));
                return;
            }
            l.Add(Row(Glyphs2.Keyboard, "Name like", "Use * for any text: CONTOSO-* or *-0417. Case is ignored. Matching devices are ticked.", tPattern));
            l.Add(Row(Glyphs2.Clock, "Last seen before", "Tick the box, then choose a date. Devices not seen since are ticked.", tBefore));
            l.Add(Row(Glyphs2.Device, "Devices", "Click a row or press Space to tick or untick it. The ticked ones are the ones " + (mode == CleanMode.Clean ? "that are cleaned up." : "that are hidden."), new ButtonStrip(bAll, bNone)));
            l.Add(tableHost);
            Recompute();
            table.SetRows(devices);
        }

        void BuildPlan(List<Control> l)
        {
            l.Add(new SectionTitle("Clean up · " + customer.Name));
            l.Add(Row(Glyphs.Info, "What was found", plan.Devices.Count + (plan.Devices.Count == 1 ? " device" : " devices") + " in " + Where + ". Nothing is deleted before you confirm. Untick a line to keep it.", null));
            foreach (CleanStep s in plan.Steps)
            {
                if (s.Found == 0) { l.Add(Row(Glyphs.Info, s.Title + " · none found", s.Detail, null)); continue; }
                CleanStep one = s;
                Toggle t;
                if (!toggles.TryGetValue(s.Kind, out t))
                {
                    t = Kept(new Toggle());
                    t.On = s.Selected;
                    t.AccessibleName = s.Title;
                    t.Changed += delegate { one.Selected = toggles[one.Kind].On; Nav(); };
                    toggles[s.Kind] = t;
                }
                l.Add(Row(Glyphs2.Reset, s.Title + " · " + s.Found, s.Detail, t));
            }
            l.Add(new SectionTitle("On this PC"));
            l.Add(Row(Glyphs2.Device, "Forget on this PC", plan.LocalCounts.Text() + " Nothing of these devices stays in the recent devices, the Overview list or the local copies of logs.", null));
            if (leftOut.Count > 0) l.Add(Row(Glyphs.Shield, "Left out: still deploying", NameList(leftOut) + " uploaded in the last hour. Go back and tick them by hand to include them.", null));
        }

        static string NameList(List<CleanDevice> l)
        {
            List<string> names = new List<string>();
            for (int i = 0; i < l.Count && i < 6; i++) names.Add(l[i].Name);
            return string.Join(", ", names.ToArray()) + (l.Count > 6 ? " and " + (l.Count - 6) + " more" : "");
        }

        void BuildConfirm(List<Control> l)
        {
            l.Add(new SectionTitle("Confirm"));
            List<CleanDevice> active = new List<CleanDevice>();
            foreach (CleanDevice d in picked) if (d.Active(DateTime.UtcNow)) active.Add(d);
            l.Add(new StatusCard(StatusCard.Kinds.Problem, "This cannot be undone from TrackVice",
                "Deletes the data of " + plan.Devices.Count + (plan.Devices.Count == 1 ? " device" : " devices") + " in " + Where + ": " + plan.Summary() + (plan.Step(CleanKinds.History).Selected ? "" : " History records stay.")
                + (plan.LocalCounts.Total > 0 ? " It also forgets the devices on this PC." : "") + " Nothing else in the account is touched."));
            l.Add(Row(Glyphs2.Device, "Devices", NameList(picked), null));
            if (active.Count > 0) l.Add(Row(Glyphs.Shield, "Still deploying", NameList(active) + (active.Count == 1 ? " uploaded" : " uploaded") + " in the last hour. You ticked " + (active.Count == 1 ? "it" : "them") + " by hand, so " + (active.Count == 1 ? "it is" : "they are") + " deleted too.", null));
            l.Add(Row(Glyphs2.Keyboard, "Type " + customer.Name + " to confirm", "Exactly as written here. Then " + plan.DeleteButton + ".", tConfirm));
        }

        void BuildResult(List<Control> l)
        {
            if (mode == CleanMode.Hide)
            {
                l.Add(new SectionTitle("Done"));
                l.Add(new StatusCard(StatusCard.Kinds.Good, "Hidden " + picked.Count + (picked.Count == 1 ? " device" : " devices"),
                    "They are left out of Overview, Devices, Reports and the counts of " + customer.Name + ". Nothing was deleted. To show them again, choose Hidden devices in the More menu of the customer card."));
                return;
            }
            bool failed = plan.AnyFailed || (plan.Local != null && plan.Local.State == CleanState.Failed);
            l.Add(new SectionTitle(running ? "Deleting" : failed ? "Done, with steps that failed" : "Done"));
            if (plan.Blocked.Length > 0)
            {
                FlatButton again = Button("Sign in", delegate { SignInAzure(null); });
                again.Enabled = !running;
                l.Add(new StatusCard(StatusCard.Kinds.Problem, "Nothing more was deleted", plan.Blocked, again));
            }
            foreach (CleanStep s in plan.Steps)
            {
                if (!s.Selected || s.Found == 0) continue;
                l.Add(StepRow(s));
            }
            if (plan.Local != null && plan.Local.Found > 0) l.Add(StepRow(plan.Local));
            if (!running && failed) l.Add(Row(Glyphs2.Sync, "Retry", "Each failed line has its own Retry. Lines that are done are not run again.", null));
        }

        SettingRow StepRow(CleanStep s)
        {
            CleanStep one = s;
            Control right = null;
            if (!running && s.State == CleanState.Failed) right = SmallButton("Retry", delegate { Retry(one); });
            SettingRow r = Row(s.State == CleanState.Done ? Glyphs.Save : s.State == CleanState.Failed ? Glyphs.Shield : Glyphs2.Clock, s.Title, s.State == CleanState.Waiting ? (running ? "Waiting." : "Not run.") : s.Result, right);
            r.Value = s.State == CleanState.Done ? "Done" : s.State == CleanState.Failed ? "Failed" : "";
            r.Good = s.State == CleanState.Done;
            return r;
        }

        void Retry(CleanStep s)
        {
            if (busy || running) return;
            RunAll(s.Kind);
            Rebuild();
            Nav();
        }

        protected override void AfterFinish()
        {
            Nav();
        }
    }

    // Hidden devices of a customer, with Show again.
    sealed class HiddenDevicesDialog : GuideForm
    {
        public const string Shot = "hidden";
        readonly Customer customer;
        readonly HiddenDevices store;

        HiddenDevicesDialog(Theme t, Customer c, HiddenDevices store, bool isDemo) : base("Hidden devices of " + c.Name, t, null, isDemo)
        {
            customer = c;
            this.store = store ?? HiddenDevices.Shared;
            Size = new Size(Dpi.S(720), Dpi.S(560));
            Add(body);
            Rebuild();
        }

        public static void Open(IWin32Window owner, Theme t, Customer c)
        {
            if (c == null) return;
            using (HiddenDevicesDialog d = new HiddenDevicesDialog(t, c, HiddenDevices.Shared, false)) d.ShowDialog(owner);
        }

        public static HiddenDevicesDialog ForShot(Theme t)
        {
            Customer c = new Customer();
            c.Name = "Contoso";
            HiddenDevices h = new HiddenDevices(null);
            h.Hide("Contoso", new string[] { "CONTOSO-TEST-01", "CONTOSO-TEST-02", "CONTOSO-TEST-03", "CONTOSO-VM-0001" });
            return new HiddenDevicesDialog(t, c, h, true);
        }

        protected override void Build(List<Control> l)
        {
            List<string> names = store.Of(customer.Name);
            l.Add(new SectionTitle("Hidden devices · " + customer.Name));
            if (names.Count == 0)
            {
                l.Add(new StatusCard(StatusCard.Kinds.Note, "Nothing is hidden", "Hide from the dashboard on the customer card hides devices that you do not want to see. They are listed here, and Show again brings them back."));
                return;
            }
            FlatButton all = Button("Show all again", delegate { store.Show(customer.Name, store.Of(customer.Name)); note.Say("All devices are shown again.", false); Rebuild(); });
            l.Add(new StatusCard(StatusCard.Kinds.Note, names.Count + (names.Count == 1 ? " device is hidden" : " devices are hidden"), "They are left out of Overview, Devices, Reports and the counts of " + customer.Name + ". Nothing was deleted.", all));
            foreach (string n in names)
            {
                string one = n;
                l.Add(Row(Glyphs2.Device, n, "Hidden.", SmallButton("Show again", delegate { store.Show(customer.Name, new string[] { one }); note.Say(one + " is shown again.", false); Rebuild(); })));
            }
        }
    }

    public sealed partial class MainForm
    {
        // The devices Overview and the recent list know for a customer, for Hide from the dashboard.
        List<CleanDevice> KnownDevices(string customer)
        {
            Dictionary<string, CleanDevice> by = new Dictionary<string, CleanDevice>(StringComparer.OrdinalIgnoreCase);
            OverviewSnapshot snap = overviewSnap;
            if (snap != null)
                foreach (OverviewDevice o in snap.Devices)
                {
                    if (o == null || o.D == null || string.IsNullOrEmpty(o.D.Device) || !string.Equals(o.Customer ?? "", customer, StringComparison.OrdinalIgnoreCase)) continue;
                    Add(by, o.D.Device, o.D.LastUtc, o.D.StateText);
                }
            foreach (RecentDevice r in Recent.All)
                if (string.Equals(r.Customer ?? "", customer, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(r.Device)) Add(by, r.Device, r.LastSeenUtc, r.StateText);
            List<CleanDevice> l = new List<CleanDevice>(by.Values);
            l.Sort(delegate (CleanDevice a, CleanDevice b) { return b.LastSeenUtc.CompareTo(a.LastSeenUtc); });
            return l;
        }

        static void Add(Dictionary<string, CleanDevice> by, string name, DateTime lastUtc, string state)
        {
            CleanDevice d;
            if (!by.TryGetValue(name, out d)) { d = new CleanDevice(); d.Name = name; by[name] = d; }
            d.Deployments++;
            if (lastUtc >= d.LastSeenUtc) { d.LastSeenUtc = lastUtc; d.State = state ?? ""; }
        }

        // The customer of the command or the button: the one in use when none is named.
        void OpenCleanUp(Customer c, CleanMode mode)
        {
            if (c == null) c = CustomerUi.Book.Current;
            if (mode == CleanMode.Hidden) { OpenHiddenDevices(c); return; }
            if (c == null) { Status("Choose a customer first: Clean up works on the devices of one customer."); return; }
            string name = c.Name;
            CleanUpDialog.Open(this, theme, c, mode, delegate { return KnownDevices(name); });
            ForgetOverviewAfterClean();
        }

        void OpenHiddenDevices(Customer c)
        {
            if (c == null) c = CustomerUi.Book.Current;
            if (c == null) { Status("Choose a customer first."); return; }
            HiddenDevicesDialog.Open(this, theme, c);
            ForgetOverviewAfterClean();
        }

        // Overview reads again, so hidden and deleted devices are gone from it.
        void ForgetOverviewAfterClean()
        {
            try { RefreshOverview(true); } catch (Exception) { }
        }
    }
}
