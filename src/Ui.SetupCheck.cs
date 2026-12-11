namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.Text;
    using System.Windows.Forms;

    // Check my setup: one page of green, amber and red lines for one customer, each with the one action that fixes it.
    // It only reads; the actions open the window that changes something, or ask first.
    sealed class SetupCheckDialog : GuideForm
    {
        public const string Shot = "setup-check";
        // What the main window opens after this one closed.
        public string After;
        readonly Customer customer;
        readonly ISecretStore secrets;
        readonly Func<ISessionStore> openStore;
        readonly string running;
        List<CheckLine> lines = new List<CheckLine>();
        WebSignIn graphIn;
        string graphText = "";
        ScriptCheck scriptCheck;
        bool checkedOnce;
        // --select live: the demo adds the live view lines of a customer with customer storage.
        bool liveDemo;

        public SetupCheckDialog(Theme t, Customer c, IWeb web, ISecretStore secrets, Func<ISessionStore> openStore, string running, bool isDemo)
            : base("Check my setup: " + c.Name, t, web, isDemo)
        {
            customer = c;
            this.secrets = secrets;
            this.openStore = openStore;
            this.running = running;
            Size = new Size(Dpi.S(820), Dpi.S(680));
            Add(body);
            Shown += delegate { if (!checkedOnce) RunChecks(); };
            Rebuild();
        }

        public static SetupCheckDialog ForLive(Theme t, Customer c)
        {
            Func<ISessionStore> open = delegate
            {
                if (Customer.Blank(c.AgentLocation)) return null;
                // The store the device lists use: it can list the uploads. WebContainer reads and writes single files only.
                return Stores.Open(c.AgentLocation);
            };
            return new SetupCheckDialog(t, c, YourStorageUi.Web, YourStorageUi.Secrets, open, YourStorageUi.RunningVersion, false);
        }

        // Contoso with made-up storage, devices and a script in Intune. --select clean shows a customer with nothing wrong.
        public static SetupCheckDialog ForDemo(Theme t, string select)
        {
            MemorySecrets sec = YourStorageUi.DemoSecrets();
            DemoCheckWeb w = new DemoCheckWeb(select != "clean");
            OwnStorage own = OwnStorage.Load(sec);
            AddCustomerRun r = new AddCustomerRun();
            r.Customer = "Contoso";
            r.MakeStorage(w, own, DateTime.UtcNow);
            r.MakeCode(own, AddCustomerUi.PublicKey(YourStorageUi.DemoKeys()));
            CustomerCodes.Save(sec, "Contoso", r.Code.ToString());
            Customer c = CustomerBook.Demo().Find("Contoso").Copy();
            c.AgentLocation = r.Viewer;
            DateTime now = DateTime.UtcNow;
            bool clean = select == "clean";
            Func<ISessionStore> store = delegate
            {
                DemoCheckStore s = new DemoCheckStore();
                s.Add("CONTOSO-LT0417", now.AddMinutes(-40), "2.1.1");
                s.Add("CONTOSO-LT0399", now.AddDays(-1), clean ? "2.1.1" : "2.0.4");
                s.Add("CONTOSO-LT0433", now.AddDays(-3), "2.1.1");
                return s;
            };
            SetupCheckDialog d = new SetupCheckDialog(t, c, w, sec, store, "2.1.1", true);
            d.liveDemo = select == "live";
            if (d.liveDemo) d.Shown += delegate { d.ScrollToEnd(); };
            d.SignInIntune();
            d.RunChecks();
            return d;
        }

        bool IntuneReady
        {
            get { return graphIn != null && graphIn.SignedIn; }
        }

        protected override void Build(List<Control> l)
        {
            l.Add(new SectionTitle(customer.Name));
            if (!checkedOnce)
            {
                l.Add(new StatusCard(StatusCard.Kinds.Waiting, "Checking…", "TrackVice reads the storage, the customer code and the published version. Nothing is changed."));
                return;
            }
            CheckLevel o = SetupCheck.Overall(lines);
            FlatButton again = SmallButton("Check again", delegate { RunChecks(); });
            StatusCard.Kinds k = o == CheckLevel.Good ? StatusCard.Kinds.Good : o == CheckLevel.Bad ? StatusCard.Kinds.Problem : o == CheckLevel.Warn ? StatusCard.Kinds.Waiting : StatusCard.Kinds.Note;
            l.Add(new StatusCard(k, SetupCheck.Headline(lines, customer.Name), "Each line says what to do. Checking reads only; nothing is changed.", again));
            foreach (CheckLine line in lines) l.Add(LineRow(line));
            FlatButton pc = SmallButton("Security check", delegate { if (demo) note.Say("Opens the Security check of this PC.", false); else { After = PcSecurity.DoPc; Close(); } });
            pc.Outline = true;
            l.Add(Row(Glyphs.Shield, "This PC", "The permissions of the TrackVice folders, the update key and the kept sign-ins, in the Security check of this PC.", pc));
        }

        SettingRow LineRow(CheckLine line)
        {
            Control action = null;
            if (line.ActionId.Length > 0)
            {
                CheckLine x = line;
                string text = line.ActionId == SetupCheck.DoSignIn && line.Id == SetupCheck.Script && pending != null ? PendingLabel : line.Action;
                FlatButton b = SmallButton(text, delegate { Act(x); });
                b.Primary = line.Level == CheckLevel.Bad;
                if (!b.Primary) b.Outline = true;
                b.AccessibleDescription = line.Title;
                action = b;
            }
            string glyph = line.Level == CheckLevel.Good ? Glyphs.Shield : Glyphs.Info;
            string desc = line.Id == SetupCheck.Script && graphText.Length > 0 && !IntuneReady ? graphText : line.Detail;
            SettingRow r = Row(glyph, SetupCheck.LevelText(line.Level) + " · " + line.Title, desc, action);
            r.Marked = line.Level == CheckLevel.Bad || line.Level == CheckLevel.Warn;
            r.AccessibleName = SetupCheck.LevelText(line.Level) + ": " + line.Title;
            r.AccessibleDescription = desc;
            return r;
        }

        // ---------- the checks ----------

        void RunChecks()
        {
            if (busy) return;
            List<CheckLine> got = new List<CheckLine>();
            ScriptCheck sc = null;
            bool signed = IntuneReady;
            WebSignIn g = graphIn;
            bool ownIn = OwnSignedIn;
            Arm ownArm = ownIn ? OwnArm() : null;
            Work("Checking " + customer.Name + "...", delegate
            {
                DateTime now = DateTime.UtcNow;
                List<StoreEntry> sessions = null;
                Exception storeError = null;
                ISessionStore store = null;
                try
                {
                    store = openStore();
                    if (store != null) sessions = store.List(AgentData.Prefix);
                }
                catch (Exception ex) { storeError = ex; }
                got.Add(SetupCheck.StorageLine(customer, sessions, storeError));
                if (Customer.Blank(customer.AgentLocation)) return;

                OwnStorage own = OwnStorage.Load(secrets);
                string code = CustomerCodes.Load(secrets, customer.Name);
                string upload = null;
                try { if (code != null) upload = CustomerCode.Parse(CustomerCodes.Checked(code)).Upload; }
                catch (Exception) { upload = null; }
                List<AccessPolicy> policies = null;
                string container = CustomerAccess.ContainerOf(own, upload);
                bool canRead = own != null && (own.KeyKept || ownIn);
                if (container != null && canRead)
                {
                    try { policies = ContainerAcl.Get(web, OwnWithKey(own), container, now); }
                    catch (Exception) { policies = null; }
                }
                got.Add(SetupCheck.LinksLine(upload, policies, canRead || container == null, now, container == null ? SetupCheck.LinkEnds.Load(secrets, customer.Name) : null));
                CheckLine agentLine = SetupCheck.AgentLinksLine(own, code, StaleScriptsUi.Has(customer.Name), now);
                if (agentLine != null) got.Add(agentLine);

                string published = null;
                Exception pubError = null;
                string agentRead = null;
                try { if (code != null) agentRead = CustomerCode.Parse(CustomerCodes.Checked(code)).Agent; }
                catch (Exception) { agentRead = null; }
                string agentAccount = StorageFinder.AccountOf(agentRead);
                if (agentAccount != null && (own == null || !string.Equals(agentAccount, own.Account, StringComparison.OrdinalIgnoreCase)))
                {
                    // The agents of this customer read their updates from its own storage account.
                    try { published = OwnPublish.Published(web, agentRead); }
                    catch (Exception ex) { pubError = ex; }
                }
                else if (own != null)
                {
                    try { published = OwnPublish.Published(web, own.AgentRead); }
                    catch (Exception ex) { pubError = ex; }
                }
                else pubError = new SetupException("Hosted storage is not set up on this PC");
                got.Add(SetupCheck.PublishedLine(published, running, pubError));
                got.Add(SetupCheck.AgentsLine(sessions, published, now));
                got.Add(SetupCheck.LastLine(sessions, now));
                string place = SetupCheck.PlaceOf(customer, container != null);
                CheckLine kept = SetupCheck.RetentionLine(place, sessions, place == SetupCheck.PlaceOwn && own != null ? own.RetentionDays : StorageSecurity.DefaultDays, now);
                if (kept != null) got.Add(kept);
                if (place == SetupCheck.PlaceOwn && own != null)
                {
                    SecurityCheck sec = null;
                    Exception secError = null;
                    if (ownArm != null)
                    {
                        try { sec = new StorageSecurity(ownArm).Read(StorageFinder.Locate(ownArm, own)); }
                        catch (Exception ex) { secError = ex; }
                    }
                    got.Add(SetupCheck.StorageSettingsLine(sec, own.RetentionDays, secError, ownArm != null));
                }

                Exception scriptError = null;
                if (signed)
                {
                    try { sc = new ScriptCheckApi(web, g.Token, GroupToken(g)).Check(AddCustomerRun.ScriptName); }
                    catch (Exception ex) { scriptError = ex; }
                }
                got.Add(SetupCheck.ScriptLine(signed, sc, scriptError));
                // How the devices get the agent: a line per way, with Add Intune or Add a task sequence when it is missing.
                got.AddRange(SetupCheck.WayLines(demo ? CustomerWaysUi.Demo().Find(customer.Name) : CustomerWaysUi.Find(customer.Name), demo || CustomerWaysUi.CanAdd(customer, secrets), customer.Name));
                if (liveDemo) got.AddRange(DemoLiveLines(now));
                else if (customer.LiveOn) got.AddRange(LiveLines(own, code, sessions, now));
            }, delegate
            {
                lines = got;
                scriptCheck = sc;
                checkedOnce = true;
            }, delegate { checkedOnce = true; });
        }

        // The live view lines: the page, agent/live.json and how many agents write it, read with the links this PC has.
        List<CheckLine> LiveLines(OwnStorage own, string code, List<StoreEntry> sessions, DateTime now)
        {
            List<CheckLine> l = new List<CheckLine>();
            LiveViewPlace place = LiveViewPlace.Of(code, own);
            if (!place.Usable) return l;
            byte[] page = LiveViewPage.Embedded();
            string pageUrl = null;
            try { pageUrl = secrets.Load(LiveViewService.PageSecret(customer.Name)); } catch (Exception) { }
            if (!string.IsNullOrEmpty(pageUrl) && page != null)
            {
                try
                {
                    string actual;
                    LivePageState st = LiveViewPage.Fetch(web, pageUrl, out actual);
                    l.Add(LiveViewCheck.PageLine(st.There, actual, st.Sha256, st.Version, LiveViewPage.Sha256(page), LiveViewPage.VersionOf(page), null));
                }
                catch (Exception ex) { l.Add(LiveViewCheck.PageLine(false, null, null, null, null, null, ex)); }
            }
            byte[] file = null;
            Exception err = null;
            try { file = LiveViewPage.ReadWithLink(web, place.AgentRead, LiveViewSettings.Name, LiveViewContract.MaxSettings); }
            catch (Exception ex) { err = ex; }
            l.Add(LiveViewCheck.SettingsLine(file, err, place.UpdateKey, place.AgentRead, place.Upload, now));
            l.Add(LiveViewCheck.StorageLine(null));
            l.Add(LiveViewCheck.CoverageLine(sessions, now));
            return l;
        }

        // The live view lines of the made-up Contoso with customer storage, as a full check with a sign-in shows them.
        static List<CheckLine> DemoLiveLines(DateTime now)
        {
            List<CheckLine> l = new List<CheckLine>();
            LiveViewContext x = LiveViewContext.ForDemo(true);
            DemoLiveWeb w = (DemoLiveWeb)x.Web;
            byte[] page = x.Page ?? new byte[0];
            string sha = LiveViewPage.Sha256(page);
            l.Add(LiveViewCheck.PageLine(true, sha, sha, LiveViewPage.VersionOf(page), sha, LiveViewPage.VersionOf(page), null));
            l.Add(LiveViewCheck.SettingsLine(w.Get(Arm.AgentFiles, LiveViewSettings.Name), null, x.Place.UpdateKey, x.Place.AgentRead, x.Place.Upload, now));
            LiveViewPolicies p = LiveViewAccess.Policies(w, x.DemoAccount.Own(), now);
            l.Add(LiveViewCheck.StorageLine(p));
            l.Add(LiveViewCheck.CleanupLine(true));
            l.Add(LiveViewCheck.FirewallLine(LiveViewAccess.FirewallText(Json("{\"properties\":{\"networkAcls\":{\"defaultAction\":\"Deny\"}}}"))));
            List<StoreEntry> sessions = new List<StoreEntry>();
            for (int i = 0; i < 40; i++)
            {
                StoreEntry e = new StoreEntry();
                e.Name = AgentData.Prefix + "demo" + i + ".json.gz";
                e.ModifiedUtc = now.AddHours(-i * 3);
                if (i >= 12) e.Meta[AgentData.LiveIdMeta] = LiveViewId.ItemId("demo" + i) + "00000000000000000000";
                sessions.Add(e);
            }
            l.Add(LiveViewCheck.CoverageLine(sessions, now));
            return l;
        }

        static Dictionary<string, object> Json(string s)
        {
            return ImeJson.Parse(s) as Dictionary<string, object>;
        }

        static Func<string> GroupToken(WebSignIn g)
        {
            WebSignIn x = g.For(IntuneScripts.GroupScope);
            if (!x.SignedIn && !x.Quiet()) return null;
            return x.Token;
        }

        // ---------- actions ----------

        void Act(CheckLine line)
        {
            if (busy) return;
            switch (line.ActionId)
            {
                case SetupCheck.DoSignIn:
                    if (line.Id == SetupCheck.Script) SignInIntune();
                    else
                    {
                        // The account key is not kept: a sign-in to Azure reads it for this check only.
                        SignInOwnThenCheck();
                    }
                    break;
                case SetupCheck.DoFixScript:
                    FixScript();
                    break;
                case SetupCheck.DoTest:
                    SetupWizardState s = new SetupWizardState();
                    s.Destination = SetupDestinations.Azure;
                    s.Customer = customer.Name;
                    s.Target = SetupWizard.TargetAutopilot;
                    note.Say(string.Join(" ", SetupWizard.TestSteps(s).ToArray()), false);
                    break;
                case SetupCheck.DoNewLinks:
                case SetupCheck.DoCustomerCode:
                    if (demo) { note.Say("Opens Customer code for " + customer.Name + ", with New links and Update the script in Intune.", false); break; }
                    CustomerCodeDialog.Open(this, theme, customer);
                    RunChecks();
                    break;
                case SetupCheck.DoSecurity:
                    if (demo) { note.Say("Opens Settings > Hosted storage and agents, where Check security is.", false); break; }
                    After = line.ActionId;
                    Close();
                    break;
                case SetupCheck.DoAddIntune:
                case SetupCheck.DoAddTs:
                    if (demo) { note.Say("Opens Set up a customer at " + (line.ActionId == SetupCheck.DoAddIntune ? "Intune" : "the task sequence") + " for " + customer.Name + ". What is there stays as it is.", false); break; }
                    if (!CustomerWaysUi.CanAdd(customer, secrets)) { note.Say(customer.Name + " has no customer code on this PC. Open Set up a customer to make one.", true); break; }
                    After = line.ActionId;
                    Close();
                    break;
                case LiveViewCheck.DoLiveView:
                case LiveViewCheck.DoPage:
                    if (demo) { note.Say("Opens Customers > Live view for " + customer.Name + ", which signs in to the customer's Azure to check and fix it.", false); break; }
                    After = LiveViewCheck.DoLiveView;
                    Close();
                    break;
                case SetupCheck.DoAgentLinks:
                    if (demo) { note.Say("Opens Settings > Hosted storage and agents, where New agent links is.", false); break; }
                    After = line.ActionId;
                    Close();
                    break;
                default:
                    After = line.ActionId;
                    Close();
                    break;
            }
        }

        void SignInIntune()
        {
            if (busy && pending != null) { ShowCode(pending); return; }
            if (busy) return;
            WebSignIn s = SignIns.Get(web, customer.GraphClientId, customer.Tenant, IntuneScripts.ScriptScope);
            graphIn = s;
            SignIn(s, delegate (string text) { graphText = text; }, null, delegate { if (!demo) BeginInvoke((MethodInvoker)delegate { RunChecks(); }); }, delegate { graphText = ""; graphIn = null; });
        }

        void SignInOwnThenCheck()
        {
            SignInOwn();
            note.Say("When the sign-in is done, choose Check again.", false);
        }

        void FixScript()
        {
            if (scriptCheck == null || !scriptCheck.CanFix || !IntuneReady) return;
            if (!demo && MessageBox.Show(this, scriptCheck.FixQuestion, "Check my setup", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            ScriptCheck c = scriptCheck;
            WebSignIn g = graphIn;
            Work("Changing the assignments in Intune...", delegate { new ScriptCheckApi(web, g.Token, null).Fix(c); }, delegate
            {
                note.Say("The script is now assigned only to " + string.Join(", ", c.KeepNames.ToArray()) + ". Exclusions are kept.", false);
                if (!demo) BeginInvoke((MethodInvoker)delegate { RunChecks(); });
            }, null);
        }
    }

    // Made-up devices for the demo of Check my setup.
    sealed class DemoCheckStore : ISessionStore
    {
        readonly List<StoreEntry> entries = new List<StoreEntry>();
        public string Title { get { return "demo"; } }
        public void Put(string name, byte[] data, Dictionary<string, string> meta) { }
        public byte[] Get(string name) { return null; }
        public List<StoreEntry> List(string prefix) { return new List<StoreEntry>(entries); }

        public void Add(string computer, DateTime updatedUtc, string version)
        {
            StoreEntry e = new StoreEntry();
            e.Name = AgentData.Prefix + computer.ToLowerInvariant() + ".json.gz";
            e.ModifiedUtc = updatedUtc;
            e.Meta["computer"] = computer;
            e.Meta["version"] = version;
            entries.Add(e);
        }
    }

    // The storage of the Contoso demo, a published version, and a platform script assigned to a group with an
    // exclusion. With users, the script is also assigned to All users, to show a line to fix.
    sealed class DemoCheckWeb : IWeb
    {
        const string ScriptId = "5e9b1c3d-7a2f-4b86-9d0e-3f4a5b6c7d8e", Group = "b3d1f6a2-5c8e-4e09-9a7b-1f2c3d4e5f60", Kiosk = "c7e2a9b4-1d3f-4a68-8b5c-6e0f1a2b3c4d";
        readonly IWeb inner = new DemoStorageWeb(true);
        readonly bool users;

        public DemoCheckWeb(bool users)
        {
            this.users = users;
        }

        public WebReply Send(WebCall c)
        {
            string u = c.Url;
            if (c.Method == "GET" && u.Contains("/" + Arm.AgentFiles + "/agent/latest.json"))
                return new WebReply(200, users ? "{\"version\":\"2.0.4\"}" : "{\"version\":\"2.1.1\"}");
            if (u.StartsWith(IntuneScripts.ScriptsUrl + "?$filter=", StringComparison.Ordinal))
                return new WebReply(200, "{\"value\":[{\"id\":\"" + ScriptId + "\",\"displayName\":\"" + AddCustomerRun.ScriptName + "\",\"runAsAccount\":\"system\",\"enforceSignatureCheck\":false,\"runAs32Bit\":false}]}");
            if (u.EndsWith("/" + ScriptId + "/assignments", StringComparison.Ordinal))
            {
                StringBuilder b = new StringBuilder("{\"value\":[");
                b.Append("{\"target\":{\"@odata.type\":\"#microsoft.graph.groupAssignmentTarget\",\"groupId\":\"" + Group + "\"}},");
                b.Append("{\"target\":{\"@odata.type\":\"#microsoft.graph.exclusionGroupAssignmentTarget\",\"groupId\":\"" + Kiosk + "\"}}");
                if (users) b.Append(",{\"target\":{\"@odata.type\":\"#microsoft.graph.allLicensedUsersAssignmentTarget\"}}");
                b.Append("]}");
                return new WebReply(200, b.ToString());
            }
            if (u.EndsWith("/groupAssignments", StringComparison.Ordinal)) return new WebReply(200, "{\"value\":[]}");
            if (u.StartsWith(ScriptCheckApi.GroupsUrl + Group, StringComparison.Ordinal))
                return u.Contains("$count") ? new WebReply(200, "0") : u.Contains("/members/") ? new WebReply(200, "{\"value\":[]}") : new WebReply(200, "{\"displayName\":\"" + AddCustomerRun.GroupName + "\",\"membershipRule\":\"" + AddCustomerRun.GroupRule.Replace("\"", "\\\"") + "\",\"groupTypes\":[\"DynamicMembership\"]}");
            if (u.StartsWith(ScriptCheckApi.GroupsUrl + Kiosk, StringComparison.Ordinal))
                return u.Contains("$count") ? new WebReply(200, "0") : u.Contains("/members/") ? new WebReply(200, "{\"value\":[]}") : new WebReply(200, "{\"displayName\":\"Kiosk devices\",\"membershipRule\":\"(device.deviceCategory -eq \\\"Kiosk\\\")\",\"groupTypes\":[\"DynamicMembership\"]}");
            if (u.StartsWith(IntuneScripts.ScriptsUrl + "/" + ScriptId + "/assign", StringComparison.Ordinal)) return new WebReply(204, "");
            return inner.Send(c);
        }
    }

    public sealed partial class MainForm
    {
        // Check my setup for a customer, then the window its last action asked for.
        void OpenSetupCheck(Customer c)
        {
            Telemetry.Count("check_setup");
            if (c == null)
            {
                Status("Choose a customer first: Check my setup looks at one customer.");
                return;
            }
            string after;
            using (SetupCheckDialog d = SetupCheckDialog.ForLive(theme, c))
            {
                d.ShowDialog(this);
                after = d.After;
            }
            switch (after)
            {
                case SetupCheck.DoWizard: OpenSetupWizard(); break;
                case SetupCheck.DoAddIntune: OpenSetupWizard(c, SetupWays.Intune); break;
                case SetupCheck.DoAddTs: OpenSetupWizard(c, SetupWays.TaskSequence); break;
                case SetupCheck.DoList:
                    if (CustomerUi.Book.Current != c) CustomerUi.Switch(c);
                    OpenRemote(RemoteDialog.Agents);
                    break;
                case SetupCheck.DoPublish:
                    using (PublishDialog p = PublishDialog.ForCustomer(theme)) p.ShowDialog(this);
                    break;
                case SetupCheck.DoAgentLinks:
                case SetupCheck.DoSecurity:
                    OpenSettings(SettingsCatalog.Storage, null);
                    break;
                case PcSecurity.DoPc:
                    OpenPcSecurity();
                    break;
                case LiveViewCheck.DoLiveView:
                    OpenLiveView(c);
                    break;
            }
        }
    }

    // The customers whose script in Intune has the agent link from before New agent links, kept in the settings of
    // this Windows account (StaleScripts).
    public static class StaleScriptsUi
    {
        public static bool Has(string customer)
        {
            return StaleScripts.Has(Prefs.Get(StaleScripts.Pref, ""), customer);
        }

        public static void Add(IEnumerable<string> customers)
        {
            Prefs.Set(StaleScripts.Pref, StaleScripts.Add(Prefs.Get(StaleScripts.Pref, ""), customers));
        }

        // The script of this customer was put in Intune from this PC with the code kept here.
        public static void Done(string customer)
        {
            if (Has(customer)) Prefs.Set(StaleScripts.Pref, StaleScripts.Remove(Prefs.Get(StaleScripts.Pref, ""), customer));
        }
    }
}
