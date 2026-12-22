namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.Windows.Forms;

    // One line of plain text on a page of the guide: who the setup is for and where its data goes (at the top), or what
    // happens next (at the bottom).
    sealed class WizardLine : FlatControl, IMeasured
    {
        readonly string lead;
        readonly bool top;

        public WizardLine(string lead, string text, bool top)
        {
            this.lead = lead ?? "";
            Text = text ?? "";
            this.top = top;
            TabStop = false;
            SetStyle(ControlStyles.Selectable, false);
            AccessibleRole = AccessibleRole.StaticText;
            AccessibleName = (this.lead.Length > 0 ? this.lead + " " : "") + Text;
        }

        int LeadW()
        {
            return lead.Length == 0 ? 0 : Draw.Measure(lead, Fonts.UiSemibold).Width + Dpi.S(6);
        }

        public int Measure(int width)
        {
            int w = Math.Max(Dpi.S(80), width - Dpi.S(4) - LeadW());
            return Math.Max(Fonts.UiSemibold.Height, Draw.WrapHeight(Text, top ? Fonts.UiSemibold : Fonts.Ui, w)) + Dpi.S(top ? 6 : 12);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(T.Bg);
            int y = top ? Dpi.S(2) : Dpi.S(8);
            int lw = LeadW();
            if (lw > 0) Draw.Text(g, lead, Fonts.UiSemibold, new Rectangle(Dpi.S(2), y, lw, Fonts.UiSemibold.Height + 2), top ? T.Text2 : T.Text, Draw.Line);
            Draw.Text(g, Text, top ? Fonts.UiSemibold : Fonts.Ui, new Rectangle(Dpi.S(2) + lw, y, Math.Max(Dpi.S(80), Width - Dpi.S(4) - lw), Height - y), top ? T.Accent : T.Text2, Draw.Wrap);
        }
    }

    // What each customer's devices have, as recorded on this PC (CustomerWays), kept in the settings of this Windows account.
    public static class CustomerWaysUi
    {
        // The demo's ways, for the Customers page and Check my setup in screenshots.
        public static CustomerWays DemoWays;

        public static CustomerWays Load()
        {
            if (DemoWays != null) return DemoWays;
            try { return CustomerWays.Parse(Prefs.Get(CustomerWays.Pref, "")); }
            catch (Exception) { return new CustomerWays(); }
        }

        static void Save(CustomerWays w)
        {
            if (w == DemoWays) return;
            try { Prefs.Set(CustomerWays.Pref, w.Text()); }
            catch (Exception) { }
        }

        public static CustomerWay Find(string customer)
        {
            return Load().Find(customer);
        }

        public static void Record(SetupWizardState s)
        {
            CustomerWays w = Load();
            w.Record(s);
            Save(w);
        }

        public static void RecordTs(string customer, string name, string id, string server, string packageId)
        {
            CustomerWays w = Load();
            w.RecordTs(customer, name, id, server, packageId, false);
            Save(w);
        }

        public static void RecordSource(string customer, string folder)
        {
            CustomerWays w = Load();
            w.RecordSource(customer, folder);
            Save(w);
        }

        public static void ForgetTs(string customer, string sequenceId)
        {
            CustomerWays w = Load();
            w.ForgetTs(customer, sequenceId);
            Save(w);
        }

        public static void Rename(string from, string to)
        {
            CustomerWays w = Load();
            w.Rename(from, to);
            Save(w);
            HiddenDevices.Shared.Rename(from, to);
            CustomerLocal.Rename(new PrefsSecrets(), new PrefsSettingStore(), LocalData.Root, from, to);
            // What is in memory is read again from the files.
            MainForm.agentNames.Clear();
            MainForm.AgentSeen.Clear();
        }

        public static void Remove(string customer)
        {
            CustomerWays w = Load();
            w.Remove(customer);
            Save(w);
        }

        // Two customers were merged: the record of the removed one goes to the one that stays. False when both have one.
        public static bool Join(string from, string to)
        {
            CustomerWays w = Load();
            bool ok = w.Join(from, to);
            if (ok) Save(w);
            return ok;
        }

        // Add Intune and Add a task sequence work for a customer with an agent: a file share, or a customer code on this PC.
        public static bool CanAdd(Customer c, ISecretStore secrets)
        {
            if (c == null || Customer.Blank(c.AgentLocation)) return false;
            if (ShareStorage.KindOf(c.AgentLocation) == SharePathKind.Unc) return true;
            return secrets != null && CustomerCodes.Load(secrets, c.Name) != null;
        }

        public static CustomerWays Demo()
        {
            CustomerWays w = new CustomerWays();
            w.RecordIntune("Contoso", AddCustomerRun.GroupName, false, DemoAddCustomerWeb.ScriptId, DemoWizardWeb.TenantId);
            w.RecordTs("Contoso", "Windows 11 24H2 Standard", "P0100231", "cm01.contoso.com", "P0100412", false);
            w.RecordTs("N\u00f8rdvindTrackVice", "Deploy Windows 11 x64 Enterprise", "P0100231", "NV-SCCM", "P0100412", false);
            return w;
        }

        // Customers in the demo with each kind of row: both ways, a task sequence only, and nothing set up yet.
        public static Form CustomersShot(Theme t)
        {
            CustomerBook b = CustomerBook.Demo();
            Customer c = new Customer();
            c.Name = "N\u00f8rdvindTrackVice";
            c.AgentLocation = SetupWizardDialog.DemoShareUnc;
            c.SccmServer = "NV-SCCM";
            b.Add(c);
            DemoWays = Demo();
            return new CustomersPage(t, b);
        }
    }

    // The Devices step of Set up a customer for a destination with the agent: one question, "How are your devices
    // installed?", and the sub-steps of the answer. The task sequence part works inside this window with the logic of
    // the task sequence window (TsAgentSetup): connect, the package, the task sequence, the steps, Undo.
    sealed partial class SetupWizardDialog
    {
        // The task sequence sub-step: the connection and what it read.
        TextBox tServer, tTsSource;
        ComboBox cTsSeq;
        FlatButton bTsConnect, bTsUndo, bTsByHand, bTsNaa;
        readonly List<Toggle> tsGroups = new List<Toggle>();
        Toggle tsReplace;
        TsAgentSetup tsSetup;
        TsAgentState tsState;
        string tsConnectText = "", tsBoot = "", tsPlan = "", tsLast = "";
        int tsHandMade;
        bool tsLastBad, tsFilling;
        TsCopy tsCopy;
        // The demo's site: "new" has no package yet, "made" has it and the task sequences.
        string tsDemo = "";

        bool UsesWays
        {
            get { return run.HasAgent && run.Work == null && SetupDestinations.Find(Dest) != null; }
        }

        string TsSub
        {
            get { return UsesWays && !state.DevicesDone ? SetupWays.Current(state) : null; }
        }

        bool TsConnected
        {
            get { return tsSetup != null && tsState != null; }
        }

        bool TsHasPackage
        {
            get { return TsConnected && tsState.Package != null; }
        }

        bool TsPackageCurrent
        {
            get { return TsConnected && SetupWays.PackageCurrent(tsState, tsSetup, run.TsTarget()); }
        }

        void MakeTsControls()
        {
            if (tServer != null) return;
            tServer = Field(240, false);
            tServer.AccessibleName = "SMS Provider server";
            tServer.TextChanged += delegate { Nav(); };
            tServer.KeyDown += delegate (object s, KeyEventArgs e)
            {
                if (e.KeyCode != Keys.Enter) return;
                e.Handled = e.SuppressKeyPress = true;
                if (bNext.Enabled && !busy) Next();
            };
            tTsSource = Field(360, true);
            tTsSource.AccessibleName = "Source folder of the package";
            tTsSource.TextChanged += delegate { if (!tsFilling) Nav(); };
            cTsSeq = Combo(360, true);
            cTsSeq.AccessibleName = "Task sequence";
            cTsSeq.SelectedIndexChanged += Safe.Wrap(delegate { if (!tsFilling) TsPick(false); });
            bTsConnect = Button("Connect", delegate { TsConnect(); });
            bTsUndo = Button("Undo", delegate { TsUndo(); });
            bTsByHand = Button("I add the steps by hand", delegate { TsByHand(); });
            bTsNaa = Button("Copy", delegate
            {
                try { note.Say(Menus.Copy(string.Join("\r\n", ShareStorage.NetworkAccessLines(state.Share, null).ToArray())) ? "Copied. Replace DOMAIN\\NetworkAccessAccount with the account, then run it on the file server as administrator." : "It could not be copied.", false); }
                catch (ArgumentException ex) { note.Say(ex.Message, true); }
            });
            string server = state.TsServer.Length > 0 ? state.TsServer : demo ? TsAgentDialog.DemoServer : Prefs.Get(SccmTrust.ServerPref, "");
            tServer.Text = server;
        }

        // Opens the guide at the Devices step of a customer that exists, to add Intune or a task sequence.
        public static SetupWizardDialog ForAdd(Theme t, Customer c, string way)
        {
            SetupWizardState s = SetupWizardRun.ForAdd(c, way, CustomerWaysUi.Find(c.Name), CustomerCodes.Load(YourStorageUi.Secrets, c.Name) != null);
            if (s.TsServer.Length == 0) s.TsServer = SetupWays.CleanServer(Prefs.Get(SccmTrust.ServerPref, ""));
            return new SetupWizardDialog(t, s, CustomerUi.Book, YourStorageUi.Web, YourStorageUi.Secrets, YourStorageUi.Keys, AddCustomerUi.ScriptFolder, false);
        }

        // ---------- the page ----------

        void BuildWays(List<Control> l)
        {
            MakeTsControls();
            string who = state.Customer.Length > 0 ? state.Customer : "the customer";
            if (state.AddOnly)
            {
                string adding = SetupWays.Current(state) == SetupWays.TaskSequence ? "a task sequence" : "Intune";
                l.Add(new SectionTitle(state.DevicesDone ? "Devices of " + who : "Add " + adding + " for " + who));
                string other = state.Way != SetupWays.Both ? "" : SetupWays.Current(state) == SetupWays.TaskSequence ? " Intune, set up before, stays as it is." : " The task sequence set up before stays as it is.";
                l.Add(Row(Glyphs.Info, "What this does", SetupWays.Happens(SetupWays.Current(state) ?? state.Way, who) + other, null));
            }
            else
            {
                l.Add(new SectionTitle("How are your devices installed?"));
                List<ChoiceCard> group = new List<ChoiceCard>();
                foreach (string way in SetupWays.All)
                {
                    string id = way;
                    ChoiceCard c = new ChoiceCard(SetupWays.Title(way), "Needs: " + SetupWays.Needs(way, Dest) + "\n" + SetupWays.Happens(way, state.Customer));
                    c.IsChosen = state.Way == way;
                    c.Group = group;
                    c.Chosen += delegate { ChooseWay(id); };
                    group.Add(c);
                    l.Add(c);
                }
            }
            string warn = SetupWays.Warning(Dest, state.Way);
            if (warn != null && !state.IntuneDone)
            {
                if (SetupWays.NeedsShareOk(state))
                {
                    FlatButton go = SmallButton("Go on with Intune", delegate { state.ShareIntuneOk = true; SaveState(); Later(); });
                    go.Primary = true;
                    List<Control> b = new List<Control>();
                    b.Add(go);
                    if (!state.AddOnly) b.Add(SmallButton("Task sequence only", delegate { ChooseWay(SetupWays.TaskSequence); }));
                    l.Add(new StatusCard(StatusCard.Kinds.Waiting, "Devices on the internet cannot reach a file share", warn + " Go on with Intune for devices that are on your network during setup, such as Hybrid Autopilot in the office.", b.ToArray()));
                }
                else l.Add(Row(Glyphs.Info, "File share and Intune", "For devices on your network during setup. " + warn, null));
            }
            if (state.Way == SetupWays.Later) return;
            List<string> subs = SetupWays.SubSteps(state.Way);
            if (subs.Count == 0) return;
            if (subs.Count > 1 && !state.AddOnly)
            {
                // Both: the two parts, each with its own done mark.
                l.Add(new SectionTitle("Two parts"));
                for (int i = 0; i < subs.Count; i++)
                {
                    bool done = SetupWays.SubDone(state, subs[i]);
                    bool now = SetupWays.Current(state) == subs[i];
                    SettingRow r = Row(done ? Glyphs.Shield : Glyphs.Info, (i + 1) + ". " + (subs[i] == SetupWays.Intune ? "Intune" : "Task sequence"),
                        subs[i] == SetupWays.Intune ? "The script in Intune, for Autopilot devices." : "Two steps in a task sequence, for devices installed by SCCM.", null);
                    r.Value = done ? "\u2713 Done" : now ? "Now" : "Next";
                    r.Good = done;
                    l.Add(r);
                }
            }
            foreach (string sub in subs)
            {
                bool done = SetupWays.SubDone(state, sub);
                bool now = SetupWays.Current(state) == sub;
                if (sub == SetupWays.Intune)
                {
                    if (done) { if (HasNotes(SetupWizard.Devices)) { l.Add(new SectionTitle("Intune \u00b7 done")); AddMadeRows(l, SetupWizard.Devices); } }
                    else if (now) BuildIntunePart(l);
                }
                else
                {
                    if (done) { if (HasNotes(SetupWizardRun.NotesTs)) { l.Add(new SectionTitle("Task sequence \u00b7 done")); AddMadeRows(l, SetupWizardRun.NotesTs); TsUndoRow(l); } }
                    else if (now) BuildTsPart(l);
                }
            }
        }

        bool HasNotes(string step)
        {
            return state.Made.Exists(delegate (SetupMade m) { return m.Step == step; });
        }

        void ChooseWay(string way)
        {
            if (busy) return;
            try { run.ChooseWay(way); }
            catch (SetupException ex) { note.Say(ex.Message, true); return; }
            problem = null;
            SaveState();
            Later();
        }

        // The Intune part: which devices, the sign-in, and what it makes.
        void BuildIntunePart(List<Control> l)
        {
            l.Add(new SectionTitle("Intune: which devices?"));
            List<ChoiceCard> group = new List<ChoiceCard>();
            foreach (string[] x in Targets)
            {
                string id = x[0];
                if (id == SetupWizard.TargetTaskSequence) continue;
                string desc = x[2];
                if (id == SetupWizard.TargetAutopilot) desc = "The default. " + desc;
                ChoiceCard c = new ChoiceCard(id == SetupWizard.TargetGroup ? "A group you pick" : x[1], desc);
                c.IsChosen = state.Target == id;
                c.Group = group;
                c.Chosen += delegate { state.Target = id; SaveState(); Later(); };
                group.Add(c);
                l.Add(c);
            }
            string t = state.Target;
            if (SetupWizard.UsesIntune(t))
            {
                if (!IntuneReady)
                {
                    bGraph.Text = pending != null && graphIn != null ? "Copy code and open" : "Sign in";
                    bGraph.AutoWidth();
                    bGraph.Width += Dpi.S(8);
                    bGraph.Primary = true;
                    l.Add(Row(Glyphs2.Sync, "Sign in to the customer's Intune", graphText.Length > 0 ? graphText : "An Intune Administrator of " + (state.Customer.Length > 0 ? state.Customer : "the customer") + "'s tenant. Signing in changes nothing.", bGraph));
                }
                else if (t == SetupWizard.TargetGroup)
                {
                    l.Add(Row(Glyphs.Search, "Find the group", searchText.Length > 0 ? searchText : "A word of the group's name, or empty for the first groups.", new ButtonStrip(tSearch, bSearch)));
                    if (found != null)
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
                l.Add(Row(Glyphs.Info, "What this makes in Intune", IntunePlan(), null));
                DeviceNamesCard(l);
            }
            else ScriptRow(l, "The script", "Add it in Intune as a platform script: system context, no signature check, 64-bit PowerShell. Next marks Intune as done.");
        }

        // The task sequence part: connect, the package, the task sequence, the steps.
        void BuildTsPart(List<Control> l)
        {
            TsAgentTarget target = run.TsTarget();
            DeviceNamesCard(l);
            l.Add(new SectionTitle("Task sequence"));
            if (!TsConnected)
            {
                bTsConnect.Primary = false;
                bTsConnect.Outline = true;
                l.Add(Row(Glyphs2.Device, "SMS Provider", tsConnectText.Length > 0 ? tsConnectText : "The server of the SMS Provider, usually the site server. Connecting reads the packages and task sequences; it changes nothing.", new ButtonStrip(tServer)));
                TsCommandRow(l, target);
                TsByHandRow(l, target);
                return;
            }
            l.Add(Row(Glyphs2.Device, "SMS Provider", tsConnectText, null));

            // 1. The package.
            string pkgState = !TsHasPackage
                ? "Not on the site yet. TrackVice makes it, copies itself into the source folder and sends it to the distribution points you tick."
                : TsPackageCurrent ? "Package " + tsState.Package.PackageId + " with TrackVice " + tsState.PackageVersion + ". Nothing to do."
                : "Package " + tsState.Package.PackageId + " has TrackVice " + (tsState.PackageVersion ?? "(version unknown)") + ". Update puts this TrackVice " + tsState.RunningVersion + (target.IsShare ? "" : " and the file with the customer code") + " in it.";
            SettingRow pkg = Row(Glyphs.Save, "1. Package " + TsAgentPackage.Name, pkgState, null);
            if (TsPackageCurrent) { pkg.Value = "\u2713 Ready"; pkg.Good = true; }
            l.Add(pkg);
            if (!TsPackageCurrent)
            {
                tTsSource.Enabled = !TsHasPackage;
                string srcWarn = TsAgentSetup.UploadsInSource(tTsSource.Text, null, target.IsShare ? target.Share : "");
                string srcProblem = tTsSource.Text.Trim().Length > 0 ? TsAgentSetup.CheckSource(tTsSource.Text.Trim()) : null;
                string srcText = TsHasPackage ? "Where the package has its files. The window Add the agent to a task sequence (More on the customer's card, or Ctrl+K) can move it." : "A folder of its own that the site server can read, never the upload share: devices write there, and their files would go to every distribution point.";
                l.Add(Row(Glyphs2.Folder, "Source folder", srcText + (srcProblem != null ? "\n" + srcProblem : "") + (srcWarn != null ? "\n" + srcWarn : ""), tTsSource));
                for (int i = 0; i < tsState.Groups.Count && i < tsGroups.Count; i++)
                    l.Add(Row(Glyphs2.Device, tsState.Groups[i].Name, "Distribution point group, " + tsState.Groups[i].Members + (tsState.Groups[i].Members == 1 ? " distribution point" : " distribution points") + ". Tick it to send the package there.", tsGroups[i]));
                if (tsState.Groups.Count == 0) l.Add(Row(Glyphs.Info, "Distribution points", "The site has no distribution point groups. Send the package to the distribution points in the SCCM console after it is made.", null));
            }
            if (target.IsShare)
                l.Add(Row(Glyphs.Info, "Windows PE", ShareStorage.NetworkAccessText + "\n" + string.Join("\n", SafeNaa().ToArray()), bTsNaa));
            else
                l.Add(Row(Glyphs.Shield, tsSetup.UseCodeFile ? "Customer code in the package" : "Customer code in the command line", tsSetup.UseCodeFile
                    ? "The steps read the code from a file in the package. " + TsAgentPackage.ExposureText
                    : "As chosen in Add the agent to a task sequence: " + TsAgentPlan.CodeInCommandLineChosen, null));

            // 2. The task sequence and its steps.
            l.Add(Row(Glyphs2.Apps, "2. Task sequence", tsState.Sequences.Count > 0 ? "The two steps go into this one." : "The site has no task sequences.", cTsSeq));
            if (TsChosen() != null)
            {
                if (tsBoot.Length > 0) l.Add(Row(Glyphs.Info, "Boot image", tsBoot, null));
                List<string> plain = SetupWays.PlainSteps();
                string words = "";
                for (int i = 0; i < plain.Count; i++) words += (i > 0 ? "\n" : "") + (i < 2 ? (i + 1) + ". " : "") + plain[i];
                l.Add(Row(Glyphs.Info, "What it adds", words, null));
                if (tsPlan.Length > 0) l.Add(Row(Glyphs2.Code, "In " + TsChosen().Name, tsPlan + (target.Problem != null ? "\n" + target.Problem : ""), null));
                if (tsHandMade > 0 || (tsReplace != null && tsReplace.On))
                {
                    if (tsReplace == null)
                    {
                        tsReplace = Kept(new Toggle());
                        tsReplace.Changed += delegate { if (tsSetup != null) tsSetup.ReplaceHandMade = tsReplace.On; TsPick(true); };
                    }
                    l.Add(Row(Glyphs.Shield, "Replace hand-made steps", "A step made by hand already starts the agent. Off: it is left, and no second one is added there. On: TrackVice sets it to its own step, after you confirm.", tsReplace));
                }
            }
            TsCommandRow(l, target);
            TsUndoRow(l);
            if (tsLast.Length > 0) l.Add(Row(tsLastBad ? Glyphs.Shield : Glyphs.Info, tsLastBad ? "Not done" : "Last result", tsLast, null));
        }

        // The exact command of the steps; a customer code is masked on screen and copied whole.
        void TsCommandRow(List<Control> l, TsAgentTarget target)
        {
            string cmd = target.Problem == null ? target.Command(!target.IsShare && (tsSetup == null || tsSetup.UseCodeFile)) : null;
            if (cmd == null) return;
            string code = target.IsShare ? null : target.Code;
            string shown = code != null && code.Length > 0 ? cmd.Replace(code, CustomerCodes.Masked(code)) : cmd;
            string fileNote = !target.IsShare && (tsSetup == null || tsSetup.UseCodeFile) ? "\nThe file with the code is in the package; the command names only the file." : "";
            SettingRow r = Row(Glyphs2.Code, "The exact command", "Run Command Line, with the package " + TsAgentPackage.Name + ", after Partition Disk and after Setup Windows and ConfigMgr, Continue on error ticked:\n" + shown + fileNote, CopyButton("command", delegate { return cmd; }));
            r.MonoDesc = true;
            l.Add(r);
        }

        void TsByHandRow(List<Control> l, TsAgentTarget target)
        {
            if (target.Problem != null) { l.Add(Row(Glyphs.Info, "Not possible yet", target.Problem, null)); return; }
            bTsByHand.Outline = true;
            // The whole by-hand way from this page: the files for the package, then the steps. No other window is needed.
            FlatButton save = SmallButton(TsByHandFiles.Button, delegate { TsSaveFiles(target); });
            l.Add(Row(Glyphs2.Help, TsByHandFiles.Title, TsByHandFiles.RowText(target.IsShare), save));
            l.Add(Row(Glyphs2.Help, "The steps are in the task sequence", "Choose this when you have added them in the SCCM console: the task sequence is then marked done here.", bTsByHand));
        }

        void TsSaveFiles(TsAgentTarget target)
        {
            if (busy) return;
            if (demo) { note.Say("Save the package files asks for a folder and puts TrackVice.exe" + (target.IsShare ? "" : " and the file with the customer code") + " there.", false); return; }
            using (FolderBrowserDialog d = new FolderBrowserDialog())
            {
                d.Description = "A folder for the package source: TrackVice.exe" + (target.IsShare ? "" : " and the file with the customer code") + " are saved there.";
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try { note.Say(TsByHandFiles.Said(TsByHandFiles.Save(new FileSys(Program.Location), d.SelectedPath, target), d.SelectedPath), false); }
                catch (SetupException ex) { note.Say(ex.Message, true); }
            }
        }

        void TsUndoRow(List<Control> l)
        {
            if (tsCopy == null || tsSetup == null) return;
            bTsUndo.Enabled = !busy;
            l.Add(Row(Glyphs.Save, "Undo", "Puts back the task sequence as it was on " + tsCopy.Time.ToString("d MMMM yyyy HH:mm") + ". The copy is in " + tsSetup.Copies.Folder + ".", bTsUndo));
        }

        List<string> SafeNaa()
        {
            try { return ShareStorage.NetworkAccessLines(state.Share, null); }
            catch (ArgumentException) { return new List<string>(); }
        }

        SmsTaskSequence TsChosen()
        {
            int i = cTsSeq == null ? -1 : cTsSeq.SelectedIndex;
            return tsState != null && i >= 0 && i < tsState.Sequences.Count ? tsState.Sequences[i] : null;
        }

        List<SmsDpGroup> TsChosenGroups()
        {
            List<SmsDpGroup> l = new List<SmsDpGroup>();
            for (int i = 0; tsState != null && i < tsGroups.Count && i < tsState.Groups.Count; i++)
                if (tsGroups[i].On) l.Add(tsState.Groups[i]);
            return l;
        }

        // What the main button of the Devices step depends on with ways.
        void WayGate(WizardGate g)
        {
            g.UsesWays = true;
            g.Way = state.Way;
            g.Sub = TsSub;
            g.NeedsShareOk = SetupWays.NeedsShareOk(state);
            if (g.Sub == SetupWays.Intune)
            {
                g.NeedsGroup = state.Target == SetupWizard.TargetGroup && chosen == null;
                g.NeedsIntune = SetupWizard.UsesIntune(state.Target) && !IntuneReady;
            }
            if (g.Sub == SetupWays.TaskSequence)
            {
                MakeTsControls();
                g.TsServer = tServer.Text;
                g.TsConnected = TsConnected;
                g.TsHasPackage = TsHasPackage;
                g.TsPackageCurrent = TsPackageCurrent;
                g.TsSource = tTsSource.Text;
                g.TsUploadShare = Dest == SetupDestinations.Share ? state.Share : "";
                g.TsChosen = TsChosen() != null;
                g.TsProblem = run.TsTarget().Problem;
            }
        }

        string WayButton()
        {
            if (TsSub == SetupWays.TaskSequence) return SetupWays.TsButton(TsConnected, TsHasPackage, TsPackageCurrent);
            return SetupWizard.NextButton(state, SetupWizard.Devices, run.Own != null);
        }

        // Whether the Sign in step asks for Intune: the way installs with Intune and the choice under it writes there.
        bool IntuneLater()
        {
            if (UsesWays && SetupWays.Known(state.Way)) return (state.Way == SetupWays.Intune || state.Way == SetupWays.Both) && !state.IntuneDone && SetupWizard.UsesIntune(state.Target);
            return SetupWizard.UsesIntune(state.Target);
        }

        string ContextText()
        {
            OwnStorage own = run.Own;
            Customer c = state.Customer.Length > 0 ? book.Find(state.Customer) : null;
            return SetupWords.Context(state, state.Step == SetupWizard.Customer ? tName.Text : "", own != null ? own.Account : "", c, OwnOrg);
        }

        string NextText(string step)
        {
            if (step == SetupWizard.Devices && TsSub == SetupWays.TaskSequence)
            {
                SmsTaskSequence q = TsChosen();
                return SetupWords.TsNext(state, TsConnected, TsHasPackage, TsPackageCurrent, q != null ? q.Name : "");
            }
            string n = SetupWords.Next(state, step, run.Own != null, Dest == SetupDestinations.Azure && OwnOrg);
            // "Next: you name the customer." reads "You name the customer." after the words What happens next.
            if (n.StartsWith("Next: ", StringComparison.Ordinal)) n = char.ToUpperInvariant(n[6]) + n.Substring(7);
            return n;
        }

        // ---------- the main button ----------

        void TakeWays()
        {
            if (state.DevicesDone) { Go(SetupWizard.Done); return; }
            string sub = SetupWays.Current(state);
            if (sub == SetupWays.Intune) { TakeIntune(); return; }
            if (sub == SetupWays.TaskSequence)
            {
                if (!TsConnected) TsConnect();
                else if (!TsPackageCurrent) TsPackage();
                else TsSteps();
                return;
            }
            // Later: the customer is usable as it is.
            SaveState();
            Go(SetupWizard.Done);
        }

        // After a sub-step: the next one on this page, or the last page.
        void AfterSub()
        {
            if (live) CustomerWaysUi.Record(state);
            SaveState();
            if (state.DevicesDone) Go(SetupWizard.Done);
            else { Rebuild(); Nav(); ScrollToTop(); }
        }

        void TakeIntune()
        {
            string t = state.Target;
            if (!SetupWizard.UsesIntune(t))
            {
                try { run.RunDevices(t, null, null, null, null); }
                catch (Exception ex) { problem = SetupErrorMap.Explain(ex, "save the devices step"); retry = null; Rebuild(); note.Say(problem.What, true); return; }
                AfterSub();
                return;
            }
            if (!IntuneReady) { note.Say("Sign in to the customer's Intune first.", true); return; }
            run.SignedTenantId = SignedTenantId();
            if (run.NeedsTenantConfirm(state.Customer)) { AskTenant(state.Customer, TakeIntune); return; }
            IntuneSetup api = new IntuneSetup(web, graphIn.Token);
            TenantGroup pick = chosen;
            beforeEdit = book.Current == null ? null : book.Current.Copy();
            Func<string> token = graphIn.Token;
            Step("Adding the agent to Intune...", "add the agent to Intune",
                delegate { run.RunDevices(t, pick, api, token, AskReplace, AskOtherTenant); }, delegate
                {
                    if (live) StaleScriptsUi.Done(state.Customer);
                    AfterSub();
                });
        }

        bool TsConfirm(string question)
        {
            if (demo) return true;
            bool ok = false;
            Invoke((MethodInvoker)delegate
            {
                ok = MessageBox.Show(this, question, "Set up a customer: task sequence", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) == DialogResult.OK;
            });
            return ok;
        }

        void TsConnect()
        {
            if (busy) return;
            string server = tServer.Text.Trim();
            string p = SccmServerName.Problem(server);
            if (server.Length == 0 || p != null) { note.Say(p ?? "Type the name of the SMS Provider server.", true); return; }
            // Never to a server that was not confirmed on this PC (the same question as everywhere else).
            if (!demo && !SccmTrustUi.Confirm(this, server)) { note.Say("Not connected to " + server + ".", false); return; }
            string siteCode = demo ? "" : string.Equals(server, Prefs.Get(SccmTrust.ServerPref, ""), StringComparison.OrdinalIgnoreCase) ? Prefs.Get("SccmSite", "") : "";
            Customer c = book.Find(state.Customer);
            if (c != null && string.Equals(c.SccmServer, server, StringComparison.OrdinalIgnoreCase) && !Customer.Blank(c.SccmSite)) siteCode = c.SccmSite;
            string remembered = state.TsSource.Length > 0 ? state.TsSource : demo ? "" : Prefs.Get("TsAgentSource", "");
            bool useFile = demo || Prefs.Get("TsAgentCodeFile", "1") != "0";
            TsAgentSetup made = null;
            TsAgentState read = null;
            Step("Connecting to " + server + "...", "connect to the SMS Provider", delegate
            {
                made = demo ? DemoTsSetup() : TsAgentSetup.ConnectWmi(server, siteCode, Program.Location, Program.Version, TsConfirm, useFile);
                read = made.Read(remembered);
            }, delegate
            {
                tsSetup = made;
                tsState = read;
                state.TsServer = SetupWays.CleanServer(server);
                tsConnectText = "Connected to " + made.Site.Name + ".";
                TsFill(remembered);
                Nav();
            });
        }

        // Fills the page from what was read: the source folder, the groups, the task sequences.
        void TsFill(string remembered)
        {
            tsFilling = true;
            try
            {
                string share = Dest == SetupDestinations.Share ? state.Share : "";
                tTsSource.Text = SetupWays.SuggestSource(tsState.Package != null ? tsState.Package.SourcePath : null, remembered, tServer.Text, share);
                tsGroups.Clear();
                foreach (SmsDpGroup g in tsState.Groups)
                {
                    Toggle tg = Kept(new Toggle());
                    tg.Changed += delegate { if (!tsFilling) Nav(); };
                    tsGroups.Add(tg);
                }
                if (tsGroups.Count == 1) tsGroups[0].On = true;
                cTsSeq.Items.Clear();
                int pick = -1;
                for (int i = 0; i < tsState.Sequences.Count; i++)
                {
                    SmsTaskSequence q = tsState.Sequences[i];
                    cTsSeq.Items.Add(q.Name);
                    if (state.TsSequenceId.Length > 0 && string.Equals(q.PackageId, state.TsSequenceId, StringComparison.OrdinalIgnoreCase)) pick = i;
                }
                if (pick < 0 && demo) pick = cTsSeq.Items.IndexOf(DemoSequence);
                cTsSeq.SelectedIndex = pick;
            }
            finally { tsFilling = false; }
            TsPick(true);
        }

        const string DemoSequence = "Windows 11 24H2 Standard";

        // Reads what the page says about the chosen task sequence: its boot image, the plan, the copy for Undo.
        void TsDescribe(string id)
        {
            string boot = "", plan = "";
            TsCopy c = null;
            int hand = 0;
            if (id != null && tsSetup != null)
            {
                try { boot = tsSetup.BootImageText(id); }
                catch (Exception ex) { boot = TsAgentPackage.Why(ex, "read the boot image"); }
                TsAgentTarget target = run.TsTarget();
                if (target.Problem == null)
                {
                    try { TsAgentPlan tp = tsSetup.PlanSteps(id, TsHasPackage ? tsState.Package.PackageId : TsAgentPackage.Name, target); plan = tp.Text(); hand = tp.HandMade; }
                    catch (FormatException ex) { plan = "TrackVice could not read this task sequence: " + ex.Message; }
                    catch (Exception ex) { plan = TsAgentPackage.Why(ex, "read the task sequence"); }
                }
                c = tsSetup.LastCopy(id);
            }
            tsBoot = boot;
            tsPlan = plan;
            tsHandMade = hand;
            tsCopy = c;
        }

        void TsPick(bool quiet)
        {
            SmsTaskSequence q = TsChosen();
            if (q == null || tsSetup == null) { tsBoot = tsPlan = ""; tsCopy = null; Rebuild(); Nav(); return; }
            if (quiet && !busy) { TsDescribe(q.PackageId); Rebuild(); Nav(); return; }
            Work("Reading " + q.Name + "...", delegate { TsDescribe(q.PackageId); }, delegate { Nav(); }, null);
        }

        void TsPackage()
        {
            if (busy || !TsConnected) return;
            string src = tTsSource.Text.Trim();
            List<SmsDpGroup> groups = TsChosenGroups();
            SmsTaskSequence q = TsChosen();
            TsResult r = null;
            TsAgentState read = null;
            TsAgentSetup setup = tsSetup;
            TsAgentState st = tsState;
            Step(TsHasPackage ? "Updating the package..." : "Making the package...", "make the package", delegate
            {
                r = run.RunTsPackage(setup, st, src, groups);
                if (r.Done) read = setup.Read(src);
            }, delegate
            {
                tsLast = r.Text ?? "";
                tsLastBad = !r.Done;
                if (read != null)
                {
                    tsState = read;
                    if (live) Prefs.Set("TsAgentSource", src);
                }
                if (q != null) TsDescribe(q.PackageId);
                note.Say(r.Done ? "The package is ready. Next: pick the task sequence and add the steps." : r.Text, !r.Done);
                Rebuild();
                Nav();
            });
        }

        void TsSteps()
        {
            if (busy || !TsConnected) return;
            SmsTaskSequence q = TsChosen();
            if (q == null) { note.Say("Pick the task sequence.", true); return; }
            TsResult r = null;
            TsAgentSetup setup = tsSetup;
            string pkg = tsState.Package.PackageId;
            string server = SetupWays.CleanServer(tServer.Text);
            Step("Changing " + q.Name + "...", "add the steps to the task sequence", delegate
            {
                r = run.RunTsSteps(setup, pkg, q, server);
                TsDescribe(q.PackageId);
            }, delegate
            {
                tsLast = r.Text ?? "";
                tsLastBad = !r.Done;
                if (!r.Done) { note.Say(r.Text, true); Rebuild(); Nav(); return; }
                AfterSub();
            });
        }

        void TsUndo()
        {
            SmsTaskSequence q = TsChosen();
            if (busy || tsSetup == null || q == null) return;
            TsResult r = null;
            TsAgentSetup setup = tsSetup;
            Step("Putting " + q.Name + " back...", "put the task sequence back", delegate
            {
                r = setup.Undo(q.PackageId, q.Name);
                TsDescribe(q.PackageId);
            }, delegate
            {
                tsLast = r.Text ?? "";
                tsLastBad = !r.Done;
                if (r.Done)
                {
                    run.TsUndone();
                    if (live) CustomerWaysUi.ForgetTs(state.Customer, q.PackageId);
                    SaveState();
                    if (state.Step == SetupWizard.Done) { Go(SetupWizard.Devices); return; }
                }
                note.Say(r.Done ? "The task sequence is as it was before." : r.Text, !r.Done);
                Rebuild();
                Nav();
            });
        }

        void TsByHand()
        {
            if (busy) return;
            try { run.TsByHand(); }
            catch (SetupException ex) { note.Say(ex.Message, true); return; }
            AfterSub();
        }

        // ---------- the last page ----------

        // One checklist per way, with its done marks, then what to keep.
        void DoneWays(List<Control> l)
        {
            string who = state.Customer;
            foreach (string sub in SetupWays.SubSteps(state.Way))
            {
                if (!HasNotes(sub == SetupWays.Intune ? SetupWizard.Devices : SetupWizardRun.NotesTs))
                {
                    // Set up before this run (Customers > Add ...): it stays as it was.
                    l.Add(Row(Glyphs.Shield, sub == SetupWays.Intune ? "Intune" : "Task sequence", "Set up before. It stays as it is.", null));
                    continue;
                }
                if (sub == SetupWays.Intune)
                {
                    l.Add(new SectionTitle("Intune"));
                    AddMadeRows(l, SetupWizard.Devices);
                }
                else
                {
                    l.Add(new SectionTitle("Task sequence"));
                    AddMadeRows(l, SetupWizardRun.NotesTs);
                    if (state.TsPackageId.Length == 0) TsCommandRow(l, run.TsTarget());
                    if (Dest == SetupDestinations.Share && state.TsPackageId.Length > 0)
                        l.Add(Row(Glyphs.Info, "Windows PE", ShareStorage.NetworkAccessText + "\n" + string.Join("\n", SafeNaa().ToArray()), bTsNaa));
                    TsUndoRow(l);
                }
            }
            if (state.Way == SetupWays.Later)
            {
                l.Add(new SectionTitle("Devices"));
                AddMadeRows(l, SetupWizardRun.NotesLater);
            }
            l.Add(new SectionTitle("Keep"));
            string code = run.Code;
            if (Dest == SetupDestinations.Azure && code != null)
                l.Add(Row(Glyphs.Shield, "Customer code", CustomerCodes.Masked(code) + "\nOne line that tells the devices where to upload. Keep it like a password.", CopyButton("customer code", delegate { return code; })));
            bool intune = state.Way == SetupWays.Intune || state.Way == SetupWays.Both;
            string more = Dest == SetupDestinations.Share ? "" : " Customer code\u2026 in Customers shows it again.";
            ScriptRow(l, "Script for the devices", intune && SetupWizard.UsesIntune(state.Target)
                ? "It is in Intune already. Copy it only to run it by hand on a test PC." + more
                : intune ? "Add it to Intune as a platform script (system context, 64-bit), or run it by hand on a test PC." + more
                : "Not needed for a task sequence. Copy it to run it by hand on a test PC." + more);
            if (!state.AddOnly)
            {
                l.Add(new SectionTitle("Storage and customer"));
                AddMadeRows(l, SetupWizard.Storage);
                AddMadeRows(l, SetupWizard.Customer);
            }
            if (state.Way != SetupWays.Both)
            {
                bool hasIntune = state.Way == SetupWays.Intune;
                l.Add(Row(Glyphs2.Apps, hasIntune ? "Task sequence too?" : state.Way == SetupWays.Later ? "When you are ready" : "Intune too?",
                    "Customers shows how the devices of " + who + " are set up, with " + (state.Way == SetupWays.Later ? "Add Intune and Add a task sequence" : hasIntune ? "Add a task sequence" : "Add Intune") + ". Nothing made here is made twice.", null));
            }
            FlatButton another = SmallButton("Set up another customer", delegate { StartOver(); });
            l.Add(Row(Glyphs2.Apps, "Another customer", "Starts again at the first step." + (Dest == SetupDestinations.Azure ? (CustomerPlace ? " Each customer gets a storage account of its own." : " " + SetupWizard.AnotherHosted) : ""), another));
        }

        // ---------- demo ----------

        public const string DemoShareUnc = "\\\\NV-SCCM\\TrackViceStorage$";

        static string DemoWay(string sel)
        {
            switch (sel)
            {
                case "ts": case "devices-ts": case "devices-ts-new": case "devices-ts-connect": case "share-ts": case "share-ts-new": case "share-ts-done": return SetupWays.TaskSequence;
                case "devices-both": case "done-both": return SetupWays.Both;
                case "devices-later": case "done-later": return SetupWays.Later;
                case "share-devices-intune": return SetupWays.Intune;
                default: return null;
            }
        }

        // The demo's share customer gets the name of a file share once it is saved.
        void DemoShareName()
        {
            Customer c = book.Find(state.Customer);
            if (c != null)
            {
                Customer x = c.Copy();
                x.AgentLocation = DemoShareUnc;
                x.SccmServer = "NV-SCCM";
                book.Update(c.Name, x);
            }
            string temp = state.Share;
            foreach (SetupMade m in state.Made)
            {
                m.Title = m.Title.Replace(temp, DemoShareUnc);
                m.Detail = m.Detail.Replace(temp, DemoShareUnc);
            }
            state.Share = DemoShareUnc;
            state.TsServer = "NV-SCCM";
            if (tServer != null) tServer.Text = "NV-SCCM";
            Rebuild();
            Nav();
        }

        // Customers > Add Intune or Add a task sequence for a file share customer that has the other way already.
        static SetupWizardDialog ForDemoAdd(Theme t, string sel, DemoWizardWeb w, MemorySecrets sec, MemoryKeyStore k)
        {
            CustomerBook b = CustomerBook.Demo();
            Customer c = new Customer();
            c.Name = "N\u00f8rdvindTrackVice";
            c.AgentLocation = DemoShareUnc;
            c.SccmServer = "NV-SCCM";
            b.Add(c);
            bool ts = sel.StartsWith("add-ts", StringComparison.Ordinal);
            CustomerWays ways = new CustomerWays();
            if (ts) ways.RecordIntune(c.Name, AddCustomerRun.GroupName, false, DemoAddCustomerWeb.ScriptId, DemoWizardWeb.TenantId);
            else ways.RecordTs(c.Name, "Deploy Windows 11 x64 Enterprise", "P0100231", "NV-SCCM", "P0100412", false);
            SetupWizardState st = SetupWizardRun.ForAdd(b.Find(c.Name), ts ? SetupWays.TaskSequence : SetupWays.Intune, ways.Find(c.Name), false);
            SetupWizardDialog d = new SetupWizardDialog(t, st, b, w, sec, k, AddCustomerUi.ScriptFolder, true);
            if (ts && sel != "add-ts-connect") d.DemoTs(sel == "add-ts-done" ? "done" : "steps");
            d.note.Say("", false);
            d.Nav();
            return d;
        }

        // For a screenshot of the task sequence part: the page scrolled to it once the window shows.
        void ShotScrollTo(string title)
        {
            Shown += delegate
            {
                System.Windows.Forms.Timer t = new System.Windows.Forms.Timer();
                t.Interval = 400;
                t.Tick += delegate
                {
                    t.Stop();
                    t.Dispose();
                    foreach (Control c in Controls)
                    {
                        Panel p = c as Panel;
                        if (p == null || !p.AutoScroll) continue;
                        Control hit = Find(p, title);
                        if (hit == null) continue;
                        int y = hit.Top;
                        for (Control x = hit.Parent; x != null && x != p; x = x.Parent) y += x.Top;
                        p.AutoScrollPosition = new Point(0, Math.Max(0, y - p.AutoScrollPosition.Y - Dpi.S(8)));
                    }
                };
                t.Start();
            };
        }

        static Control Find(Control root, string title)
        {
            foreach (Control c in root.Controls)
            {
                if (c is SectionTitle && c.Text == title) return c;
                Control d = Find(c, title);
                if (d != null) return d;
            }
            return null;
        }

        // The made-up site of the tests (MemorySmsSite): "new" without the package, else with it.
        TsAgentSetup DemoTsSetup()
        {
            bool made = tsDemo != "new";
            MemorySmsSite s = MemorySmsSite.Demo(made, TsAgentDialog.DemoSource);
            MemoryFiles f = new MemoryFiles();
            f.RunningVersion = TsAgentDialog.DemoVersion;
            f.Folders[TsAgentDialog.DemoSource] = new List<string>(new string[] { FileSys.ExeName });
            if (made)
            {
                f.Versions[FileSys.ExeIn(TsAgentDialog.DemoSource)] = TsAgentDialog.DemoVersion;
                string code = run.TsTarget().Code;
                if (code != null && TsAgentPackage.SafeCode(code)) f.Folders[TsAgentDialog.DemoSource].Add(TsAgentPackage.CodeFileName(code));
            }
            TsAgentSetup setup = new TsAgentSetup(s, f, new MemoryCopies(), TsAgentDialog.DemoVersion, delegate { return true; });
            setup.UseCodeFile = true;
            return setup;
        }

        // The demo walks the task sequence part as a person would: connect, make the package, and (done) add the steps.
        void DemoTs(string until)
        {
            if (SetupWays.Current(state) != SetupWays.TaskSequence) return;
            tsDemo = until == "new" ? "new" : "made";
            TakeWays();
            if (until == "connect" || until == "new") return;
            if (!TsPackageCurrent) TakeWays();
            if (until == "steps") return;
            TakeWays();
        }
    }
}
