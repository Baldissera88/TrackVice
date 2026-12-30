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
        // What the last check found where this customer's agents read their updates, for Publish.
        PlaceLook placeLook;
        // The customer's script in Intune, as the last check found it.
        FoundScript foundScript;
        IUpdateKeyStore keys = YourStorageUi.Keys;
        bool checkedOnce;
        // The customers that use the same tenant, share or SCCM server as this one (3.1.5), as the last check found them.
        List<CustomerPair> samePairs = new List<CustomerPair>();
        List<MergePlan> samePlans = new List<MergePlan>();
        // --select same: the demo's list has a second customer on Contoso's tenant.
        CustomerBook demoBook;

        // The worst level of the lines once the check ran, else Unknown. Read by the Customers page for its cards.
        public CheckLevel Level
        {
            get { return checkedOnce ? SetupCheck.Overall(lines) : CheckLevel.Unknown; }
        }
        // --select live: the demo adds the live view lines of a customer with customer storage.
        bool liveDemo;
        // --select clean: the demo has nothing wrong, so no overlap either.
        bool cleanDemo;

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
            MemoryKeyStore dk = YourStorageUi.DemoKeys();
            // The versions follow this TrackVice, so the line reads "this PC runs" the version in the status bar.
            string run = SemVer.IsValid(YourStorageUi.RunningVersion) ? YourStorageUi.RunningVersion : "2.8.1";
            string older = SemVer.Compare("2.2.0", run) < 0 ? "2.2.0" : "1.0.0";
            DemoCheckWeb w = new DemoCheckWeb(select != "clean", dk, select == "clean" ? run : older);
            OwnStorage own = OwnStorage.Load(sec);
            AddCustomerRun r = new AddCustomerRun();
            r.Customer = "Contoso";
            r.MakeStorage(w, own, DateTime.UtcNow);
            r.MakeCode(own, AddCustomerUi.PublicKey(dk));
            // Contoso keeps its data in its own storage account (customer storage), as Set up a customer makes it.
            r.Code.Upload = OnCustomerStorage(r.Code.Upload);
            r.Code.Agent = OnCustomerStorage(r.Code.Agent);
            CustomerCodes.Save(sec, "Contoso", r.Code.ToString());
            Customer c = CustomerBook.Demo().Find("Contoso").Copy();
            c.AgentLocation = OnCustomerStorage(r.Viewer);
            DateTime now = DateTime.UtcNow;
            bool clean = select == "clean";
            Func<ISessionStore> store = delegate
            {
                DemoCheckStore s = new DemoCheckStore();
                s.Add("CONTOSO-LT0417", now.AddMinutes(-40), clean ? run : older);
                s.Add("CONTOSO-LT0399", now.AddDays(-1), clean ? run : older);
                s.Add("CONTOSO-LT0433", now.AddDays(-3), clean ? run : older);
                return s;
            };
            SetupCheckDialog d = new SetupCheckDialog(t, c, w, sec, store, run, true);
            d.keys = dk;
            d.cleanDemo = clean;
            d.liveDemo = select == "live";
            if (select == "same")
            {
                // A second customer on Contoso's tenant that only reads from Intune: the two can be merged.
                d.demoBook = CustomerBook.Demo();
                Customer twin = new Customer();
                twin.Name = "Contoso Intune";
                twin.Tenant = "contoso.onmicrosoft.com";
                d.demoBook.Add(twin);
                d.Shown += delegate { d.ScrollToEnd(); };
            }
            if (d.liveDemo) d.Shown += delegate { d.ScrollToEnd(); };
            d.SignInIntune();
            d.RunChecks();
            return d;
        }

        public const string DemoAccount = "stcontosotv01";

        // A link of the demo's Hosted storage moved to Contoso's own account: the same path and query on another host,
        // with the customer's container named as Set up a customer names it.
        static string OnCustomerStorage(string link)
        {
            if (string.IsNullOrEmpty(link)) return link;
            int scheme = link.IndexOf("://", StringComparison.Ordinal);
            int host = link.IndexOf('/', scheme + 3);
            if (scheme < 0 || host < 0) return link;
            string rest = link.Substring(host + 1);
            int q = rest.IndexOf('?');
            string container = q < 0 ? rest : rest.Substring(0, q), query = q < 0 ? "" : rest.Substring(q);
            if (container.StartsWith("tv-", StringComparison.Ordinal)) container = Arm.Sessions;
            return "https://" + DemoAccount + ".blob.core.windows.net/" + container + query;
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
                l.Add(new StatusCard(StatusCard.Kinds.Waiting, "Checking…", "TrackVice reads the storage, the customer code and the version for the devices. Nothing is changed."));
                return;
            }
            CheckLevel o = SetupCheck.Overall(lines);
            FlatButton again = SmallButton("Check again", delegate { RunChecks(); });
            StatusCard.Kinds k = o == CheckLevel.Good ? StatusCard.Kinds.Good : o == CheckLevel.Bad ? StatusCard.Kinds.Problem : o == CheckLevel.Warn ? StatusCard.Kinds.Waiting : StatusCard.Kinds.Note;
            List<CheckLine> safe = SetupCheck.SafeFixes(lines);
            if (safe.Count > 1)
            {
                FlatButton all = SmallButton("Fix all (" + safe.Count + ")", delegate { FixAll(); });
                all.Primary = true;
                all.AccessibleDescription = "Runs the fixes that need no choice, after one question";
                l.Add(new StatusCard(k, SetupCheck.Headline(lines, customer.Name), "Each line says what to do. Checking reads only; nothing is changed. Fix all runs the " + safe.Count + " fixes that need no choice, after one question.", again, all));
            }
            else l.Add(new StatusCard(k, SetupCheck.Headline(lines, customer.Name), "Each line says what to do. Checking reads only; nothing is changed.", again));
            foreach (CheckLine line in lines) l.Add(LineRow(line));
            // Quiet, and no part of the result above: another customer that is probably this one.
            for (int i = 0; i < samePairs.Count; i++)
            {
                CustomerPair pair = samePairs[i];
                MergePlan plan = i < samePlans.Count ? samePlans[i] : null;
                FlatButton open = SmallButton(SameCustomerUi.ButtonText(plan), delegate { OpenPair(pair); });
                open.Outline = true;
                open.AccessibleDescription = pair.Line;
                l.Add(Row(Glyphs.Info, pair.Line, plan != null && plan.CanMerge
                    ? "They are probably one customer. Merge shows what would be joined and asks first."
                    : "They are probably one customer, but they differ, so TrackVice keeps both. Open shows what differs.", open));
            }
            FlatButton pc = SmallButton("Security check", delegate { if (demo) note.Say("Opens the Security check of this PC.", false); else { After = PcSecurity.DoPc; Close(); } });
            pc.Outline = true;
            l.Add(Row(Glyphs.Shield, "This PC", "The permissions of the TrackVice folders, the update signature and the kept sign-ins, in the Security check of this PC.", pc));
        }

        void OpenPair(CustomerPair pair)
        {
            CustomerBook book = demo ? demoBook ?? CustomerBook.Demo() : CustomerUi.Book;
            string done = SameCustomerUi.Open(this, theme, book, pair);
            if (done == null) return;
            // Merged away: there is nothing left to check under this name.
            if (!demo && CustomerUi.Book.Find(customer.Name) == null) { Close(); return; }
            if (done.Length > 0) note.Say(done, false);
            RunChecks();
        }

        // Read with the other checks, away from the window: a domain that was not looked up yet may be asked for here, a few at most.
        void ReadPairs(CustomerBook book, CustomerWays ways, IWeb w, out List<CustomerPair> found, out List<MergePlan> plans)
        {
            found = new List<CustomerPair>();
            plans = new List<MergePlan>();
            try
            {
                int asked = 0;
                Func<string, string> idOf = delegate (string domain)
                {
                    string known = SetupCheck.TenantIds.Of(domain, null);
                    if (known != null || demo || asked >= 8) return known;
                    asked++;
                    return SetupCheck.TenantIds.Of(domain, delegate (string d) { return SetupWizard.TenantIdOf(w, d); });
                };
                CustomerLook look = demo ? SameCustomerUi.ForDemo(ways) : CustomerLook.From(new PrefsSettingStore(), ways, idOf);
                List<CustomerPair> all = CustomerMatch.Duplicates(book.All, look, demo ? null : SameCustomerUi.Separate());
                foreach (CustomerPair p in CustomerMatch.For(all, customer.Name))
                {
                    found.Add(p);
                    plans.Add(demo ? CustomerMerge.Plan(p.A, p.B, null, null, look) : SameCustomerUi.PlanFor(p));
                }
            }
            catch (Exception) { found = new List<CustomerPair>(); plans = new List<MergePlan>(); }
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
            List<CustomerPair> gotPairs = new List<CustomerPair>();
            List<MergePlan> gotPlans = new List<MergePlan>();
            ScriptCheck sc = null;
            PlaceLook foundPlace = null;
            FoundScript script = null;
            bool signed = IntuneReady;
            WebSignIn g = graphIn;
            bool ownIn = OwnSignedIn;
            Arm ownArm = ownIn ? OwnArm() : null;
            Work("Checking " + customer.Name + "...", delegate
            {
                DateTime now = DateTime.UtcNow;
                ReadPairs(demo ? demoBook ?? CustomerBook.Demo() : CustomerUi.Book, demo ? CustomerWaysUi.Demo() : CustomerWaysUi.Load(), web, out gotPairs, out gotPlans);
                if (Customer.Blank(customer.AgentLocation)) { got.Add(SetupCheck.StorageLine(customer, null, null)); return; }
                // What this PC keeps is read first, on one thread; the reads over the network then run together.
                ClockWatch w = new ClockWatch(web);
                OwnStorage own = OwnStorage.Load(secrets);
                string code = CustomerCodes.Load(secrets, customer.Name);
                bool stale = StaleScriptsUi.Has(customer.Name);
                DateTime? knownEnd = SetupCheck.LinkEnds.Load(secrets, customer.Name);
                string upload = null, agentRead = null;
                try { if (code != null) { CustomerCode cc = CustomerCode.Parse(CustomerCodes.Checked(code)); upload = cc.Upload; agentRead = cc.Agent; } }
                catch (Exception) { upload = null; agentRead = null; }
                string container = CustomerAccess.ContainerOf(own, upload);
                bool canRead = own != null && (own.KeyKept || ownIn);
                string place = SetupCheck.PlaceOf(customer, container != null);
                string agentAccount = StorageFinder.AccountOf(agentRead);
                string readLink = null, where = null;
                bool hosted = false;
                Exception pubError = null;
                if (agentAccount != null && (own == null || !string.Equals(agentAccount, own.Account, StringComparison.OrdinalIgnoreCase)))
                {
                    // The agents of this customer read their updates from its own storage account.
                    readLink = agentRead;
                    where = agentAccount;
                }
                else if (own != null) { readLink = own.AgentRead; where = own.Account; hosted = true; }
                else pubError = new SetupException("Hosted storage is not set up on this PC");
                string publicKey = PublicKeyHere();
                CustomerWay way = demo ? CustomerWaysUi.Demo().Find(customer.Name) : CustomerWaysUi.Find(customer.Name);
                bool canAdd = demo || CustomerWaysUi.CanAdd(customer, secrets);
                CustomerWays ways = demo ? (cleanDemo ? CustomerWaysUi.Demo() : DemoOverlapWays()) : CustomerWaysUi.Load();
                CustomerBook book = demo ? CustomerBook.Demo() : CustomerUi.Book;
                string pageUrl = null;
                if (customer.LiveOn && !liveDemo) { try { pageUrl = secrets.Load(LiveViewService.PageSecret(customer.Name)); } catch (Exception) { } }

                List<StoreEntry> sessions = null;
                ShareOldCount shareOld = null;
                Exception storeError = null;
                List<AccessPolicy> policies = null;
                SecurityCheck sec = null;
                Exception secError = null;
                PlaceLook look = null;
                CheckLine tenantLine = null, scriptLine = null, namedLine = null;
                List<ScriptOverlap> overlaps = new List<ScriptOverlap>();
                List<CheckLine> live = new List<CheckLine>();
                RetentionRules keptRules = null;
                Exception keptError = null;
                byte[] historyFile = null;
                Exception historyError = null;
                string keptAccount = place == SetupCheck.PlaceAzure ? StorageFinder.AccountOf(upload) : null;
                CheckWork.Run(!demo,
                    delegate
                    {
                        // A file share: uploads older than the customer's days kept are counted, and only counted
                        // (ShareCleanUp.Count reads the folders). Delete old uploads on the line deletes, after a question.
                        if (!demo && place == SetupCheck.PlaceShare)
                        {
                            try { shareOld = ShareCleanUp.Count(customer.AgentLocation.Trim(), Retention.SessionDays(customer), DateTime.UtcNow); }
                            catch (Exception) { shareOld = null; }
                        }
                        try
                        {
                            ISessionStore store = openStore();
                            if (store != null) sessions = store.List(AgentData.Prefix);
                        }
                        catch (Exception ex) { storeError = ex; }
                    },
                    delegate
                    {
                        // Both read with the Azure sign-in, one after the other.
                        if (container != null && canRead)
                        {
                            try { policies = ContainerAcl.Get(w, OwnWithKey(own), container, now); }
                            catch (Exception) { policies = null; }
                        }
                        if (place == SetupCheck.PlaceOwn && own != null && ownArm != null)
                        {
                            try { sec = new StorageSecurity(ownArm).Read(StorageFinder.Locate(ownArm, own)); }
                            catch (Exception ex) { secError = ex; }
                        }
                    },
                    delegate
                    {
                        if (readLink == null) return;
                        // What the devices get, against this TrackVice: an older version, a missing exe or another key.
                        try { look = AgentPlace.Look(new WebContainer(w, readLink), publicKey, running, where); look.Hosted = hosted; }
                        catch (Exception ex) { pubError = ex; }
                        if (demo) return;
                        try { historyFile = new WebContainer(w, readLink).Find(HistorySettings.Name, HistorySettings.MaxJson); }
                        catch (Exception ex) { historyError = ex; }
                    },
                    delegate
                    {
                        string title = CustomerNames.ScriptTitleOf(customer);
                        if (signed) tenantLine = TenantCheck(g, book, way, w);
                        // A sign-in to another tenant reads another tenant's Intune: those lines would not be true.
                        bool intune = signed && !SetupCheck.WrongTenant(tenantLine);
                        Exception scriptError = null;
                        ScriptCheckApi api = intune ? new ScriptCheckApi(w, g.Token, GroupToken(g)) : null;
                        if (api != null) api.Cache = new Dictionary<string, GroupFacts>(StringComparer.OrdinalIgnoreCase);
                        if (intune)
                        {
                            try { sc = api.CheckFor(customer.Name, SavedScriptId(g), title, out script); }
                            catch (Exception ex) { scriptError = ex; }
                        }
                        scriptLine = signed && !intune
                            ? CheckLine.Make(SetupCheck.Script, CheckLevel.Unknown, "The script in Intune", "Not checked: the sign-in is to another tenant.", "", "")
                            : SetupCheck.ScriptLine(signed, sc, scriptError, canAdd);
                        namedLine = SetupCheck.ScriptNameLine(script, customer.Name, title);
                        // Another customer's TrackVice script in the same tenant that reaches the same devices.
                        overlaps = Overlaps(intune ? g : null, ways, book, api, w);
                    },
                    delegate
                    {
                        // The lifecycle rules of the customer's storage, only with a sign-in to its Azure kept on this PC: the
                        // check never asks for one.
                        if (demo) { if (place == SetupCheck.PlaceAzure) keptRules = Retention.Read(DemoRules()); return; }
                        if (keptAccount == null) return;
                        try
                        {
                            WebSignIn s = SignIns.Get(w, Arm.ClientId, customer.Tenant, Arm.Scope);
                            if (!s.SignedIn && !s.Quiet()) return;
                            Arm arm = new Arm(w, s.Token);
                            AzureAccount a = OffboardStorage.Find(arm, keptAccount);
                            if (a == null) throw new SetupException("The storage account " + keptAccount + " is not in the subscriptions the kept sign-in sees.");
                            keptRules = Retention.Read(Retention.ReadRules(arm, a.Id));
                            // The policies of the customer's storage too, so the upload line is not judged by a saved end date.
                            try { policies = ContainerAcl.Get(w, AgentAccess.Account(a, arm.Key(a)), Arm.Sessions, now); }
                            catch (Exception) { policies = null; }
                        }
                        catch (Exception ex) { keptError = ex; }
                    },
                    delegate
                    {
                        if (liveDemo) live = DemoLiveLines(now);
                        else if (customer.LiveOn) live = LiveLines(own, code, pageUrl, now, w);
                    });

                got.Add(SetupCheck.StorageLine(customer, sessions, storeError));
                got.Add(SetupCheck.LinksLine(upload, policies, canRead || container == null, now, container == null ? knownEnd : null));
                if (policies != null && container == null)
                {
                    RotationLook rl = LinkRotation.Look(policies, upload);
                    if (rl.Renewed && rl.MadeUtc > DateTime.MinValue) { try { LinkRotation.Seen.Save(secrets, customer.Name, rl.MadeUtc); } catch (Exception) { } }
                }
                CheckLine agentLine = SetupCheck.AgentLinksLine(own, code, stale, now);
                if (agentLine != null) got.Add(agentLine);
                string published = look != null && look.Found != PlaceFound.Nothing ? look.Version : null;
                foundPlace = look;
                got.Add(SetupCheck.VersionLine(look, running, pubError));
                got.Add(SetupCheck.AgentsLine(sessions, published, now));
                got.Add(SetupCheck.LastLine(sessions, now));
                CheckLine stopped = SetupCheck.UploadsLine(sessions, now);
                if (stopped != null) got.Add(stopped);
                CheckLine clocks = SetupCheck.DeviceClockLine(sessions, now);
                if (clocks != null) got.Add(clocks);
                CheckLine kept = SetupCheck.RetentionLine(place, sessions, place == SetupCheck.PlaceOwn && own != null ? own.RetentionDays : place == SetupCheck.PlaceAzure || place == SetupCheck.PlaceShare ? Retention.SessionDays(customer) : StorageSecurity.DefaultDays, now, shareOld);
                if (kept != null) got.Add(kept);
                CheckLine rulesLine = SetupCheck.KeptRulesLine(customer, place, keptRules, keptError);
                if (rulesLine != null) got.Add(rulesLine);
                if (!demo && readLink != null)
                {
                    CheckLine histLine = SetupCheck.HistoryLine(place, hosted, historyFile, historyError, publicKey, upload, keptRules);
                    if (histLine != null) got.Add(histLine);
                }
                if (place == SetupCheck.PlaceOwn && own != null) got.Add(SetupCheck.StorageSettingsLine(sec, own.RetentionDays, secError, ownArm != null));
                if (tenantLine != null) got.Add(tenantLine);
                got.Add(scriptLine);
                if (namedLine != null) got.Add(namedLine);
                foreach (ScriptOverlap o in overlaps) got.Add(ScriptOverlaps.Line(o));
                // How the devices get the agent: a line per way, with Add Intune or Add a task sequence when it is missing.
                got.AddRange(SetupCheck.WayLines(way, canAdd, customer.Name));
                if (liveDemo || customer.LiveOn)
                {
                    got.AddRange(live);
                    if (!liveDemo && LiveViewPlace.Of(code, own).Usable) got.Add(LiveViewCheck.CoverageLine(sessions, now));
                }
                CheckLine pc = SetupCheck.PcClockLine(w.Offset);
                if (pc != null) got.Add(pc);
            }, delegate
            {
                lines = got;
                samePairs = gotPairs;
                samePlans = gotPlans;
                scriptCheck = sc;
                placeLook = foundPlace;
                foundScript = script;
                checkedOnce = true;
                SayKept();
            }, delegate { checkedOnce = true; keptSay = null; });
        }

        // The tenant line for the Intune sign-in: the tenant ID in its token against the one kept for the customer, or the
        // one this PC added its script in.
        CheckLine TenantCheck(WebSignIn g, CustomerBook book, CustomerWay way, IWeb w)
        {
            string tid = null;
            try { tid = AddCustomerRun.TenantOf(g.Token()); }
            catch (Exception) { tid = null; }
            string kept = (customer.Tenant ?? "").Trim();
            string keptTid = null;
            if (kept.Length > 0 && !string.Equals(kept, g.Tenant, StringComparison.OrdinalIgnoreCase) && GraphClient.IsGuid(tid))
                keptTid = SetupCheck.TenantIds.Of(kept, delegate (string d) { return SetupWizard.TenantIdOf(w, d); });
            Customer other = demo ? null : AddCustomerRun.OtherInTenant(book, customer.Name, tid);
            return SetupCheck.TenantLine(customer.Name, kept, g.Tenant, tid, keptTid, way == null ? "" : way.ScriptTenant, other == null ? null : other.Name);
        }

        // The live view lines: the page, agent/live.json and how many agents write it, read with the links this PC has.
        // The line of how many agents write it is added after the uploads are listed.
        List<CheckLine> LiveLines(OwnStorage own, string code, string pageUrl, DateTime now, IWeb web)
        {
            List<CheckLine> l = new List<CheckLine>();
            LiveViewPlace place = LiveViewPlace.Of(code, own);
            if (!place.Usable) return l;
            byte[] page = LiveViewPage.Embedded();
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

        // The rules the made-up customer storage has: what Set up a customer makes.
        static List<object> DemoRules()
        {
            return Retention.Merge(null, Retention.DefaultSessionDays, Retention.DefaultLiveDays, true);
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

        // The overlaps of this customer from what this PC recorded, checked in Intune when the sign-in is to that tenant.
        // api: the one the script was checked with, so a group read there is not read again.
        List<ScriptOverlap> Overlaps(WebSignIn g, CustomerWays ways, CustomerBook book, ScriptCheckApi api, IWeb web)
        {
            Func<string, string> tenantOf = delegate (string name) { Customer c = book == null ? null : book.Find(name); return c == null ? null : c.Tenant; };
            List<ScriptOverlap> l = ScriptOverlaps.For(ScriptOverlaps.Find(ways.All, tenantOf), customer.Name);
            if (g == null || demo || l.Count == 0) return l;
            string tenant;
            try { tenant = AddCustomerRun.TenantOf(g.Token()) ?? ""; }
            catch (Exception) { return l; }
            if (api == null) api = new ScriptCheckApi(web, g.Token, GroupToken(g));
            List<Dictionary<string, object>> scripts = null;
            try { scripts = new IntuneSetup(web, g.Token).ListScripts(); }
            catch (Exception) { scripts = null; }
            List<ScriptOverlap> kept = new List<ScriptOverlap>();
            foreach (ScriptOverlap o in l)
            {
                ScriptOverlap c = string.Equals(o.Tenant, tenant, StringComparison.OrdinalIgnoreCase)
                    ? ScriptOverlaps.Confirm(o, api.Assignments, delegate (string id) { GroupFacts f = api.Group(id); return f.Problem.Length > 0 ? null : f.Name; })
                    : o;
                if (c != null && string.Equals(o.Tenant, tenant, StringComparison.OrdinalIgnoreCase)) ScriptOverlaps.Name(c, scripts);
                if (c != null) kept.Add(c);
            }
            return kept;
        }

        // The demo: Contoso's script and the one of a made-up test customer in the same tenant both go to the same group.
        static CustomerWays DemoOverlapWays()
        {
            CustomerWays w = CustomerWaysUi.Demo();
            w.RecordIntune("Contoso Test", AddCustomerRun.GroupName, false, "8c2f4e6a-1b3d-4f5a-9e7c-0d2b4f6a8c1e", DemoWizardWeb.TenantId);
            return w;
        }

        // The script this PC added for the customer, when the sign-in is to the tenant it was added in.
        string SavedScriptId(WebSignIn g)
        {
            CustomerWay w = demo ? null : CustomerWaysUi.Find(customer.Name);
            if (w == null || w.ScriptId.Length == 0) return "";
            try { return string.Equals(w.ScriptTenant, AddCustomerRun.TenantOf(g.Token()) ?? "", StringComparison.OrdinalIgnoreCase) ? w.ScriptId : ""; }
            catch (Exception) { return ""; }
        }

        // Rename on the line about the old name: the name and description only, after a question.
        void RenameScript()
        {
            FoundScript f = foundScript;
            if (f == null || !IntuneReady) return;
            if (demo) { note.Say("Renames the platform script to " + CustomerNames.ScriptTitleOf(customer) + " and gives it a description for " + customer.Name + ". Its content and assignments stay.", false); return; }
            if (MessageBox.Show(this, SetupCheck.RenameQuestion(f, customer.Name, CustomerNames.ScriptTitleOf(customer)), "Check my setup", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            string name = CustomerNames.ScriptTitleOf(customer);
            Action job = RenameJob(f);
            Work("Renaming the script in Intune...", job, delegate
            {
                note.Say("The platform script is now called " + name + ". Its content and assignments are as they were.", false);
                BeginInvoke((MethodInvoker)delegate { RunChecks(); });
            }, null);
        }

        // The rename of the script in Intune: its name and description only.
        Action RenameJob(FoundScript f)
        {
            string upload = "";
            try { string code = CustomerCodes.Load(secrets, customer.Name); if (code != null) upload = CustomerCode.Parse(code).Upload; }
            catch (Exception) { upload = ""; }
            WebSignIn g = graphIn;
            string name = CustomerNames.ScriptTitleOf(customer);
            string desc = ScriptNames.Description(customer.Name, upload, running, DateTime.UtcNow);
            return delegate { new IntuneSetup(web, g.Token).RenameScript(f.Id, name, desc); };
        }

        // Delete old uploads, for a customer on a file share: counts again, asks with what would go (the default answer
        // is Cancel), and only then deletes, away from the window. Then the check runs again.
        void DeleteOldUploads()
        {
            if (busy || demo || Customer.Blank(customer.AgentLocation)) return;
            string share = customer.AgentLocation.Trim();
            int days = Retention.SessionDays(customer);
            string name = customer.Name;
            ShareOldCount old = null;
            Work("Counting the old uploads on the share...", delegate { old = ShareCleanUp.Count(share, days, DateTime.UtcNow); }, delegate
            {
                if (old == null || old.Uploads == 0) { note.Say("No upload on the share is older than " + days + " days. Nothing was deleted.", false); return; }
                if (MessageBox.Show(this, ShareCleanUp.Question(name, share, old, DateTime.UtcNow), ShareCleanUp.Button, MessageBoxButtons.OKCancel, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.OK)
                {
                    note.Say("Nothing was deleted.", false);
                    return;
                }
                ShareCleanResult r = null;
                Work("Deleting " + old.Uploads + (old.Uploads == 1 ? " old upload..." : " old uploads..."), delegate
                {
                    r = ShareCleanUp.Delete(share, old, delegate (int done, int all)
                    {
                        try { BeginInvoke((MethodInvoker)delegate { if (busy) note.Say("Deleting old uploads: " + done + " of " + all + "...", false); }); }
                        catch (Exception) { }
                    });
                }, delegate
                {
                    // The result stays under the lines when the check has run again.
                    string said = r == null ? "" : r.Text();
                    keptSay = said.Length > 0 ? said : "Nothing was deleted: the uploads were written again or are gone.";
                    keptSayBad = r != null && r.Failed > 0;
                    note.Say(keptSay, keptSayBad);
                    BeginInvoke((MethodInvoker)delegate { RunChecks(); });
                }, null);
            }, null);
        }

        // What an action did, said again after the check that follows it (a check clears the note when it ends).
        string keptSay;
        bool keptSayBad;

        void SayKept()
        {
            if (keptSay == null) return;
            string t = keptSay;
            keptSay = null;
            note.Say(t, keptSayBad);
        }

        // Fix all: the fixes that need no choice, after one question, one after the other. Then the check runs again.
        void FixAll()
        {
            if (busy) return;
            List<CheckLine> fixes = SetupCheck.SafeFixes(lines);
            if (fixes.Count == 0) return;
            List<string> names = new List<string>();
            foreach (CheckLine x in fixes) names.Add(x.Action);
            if (demo) { note.Say("Asks once, then runs " + string.Join(", ", names.ToArray()) + ", and checks again.", false); return; }
            if (MessageBox.Show(this, SetupCheck.FixAllQuestion(fixes), "Check my setup", MessageBoxButtons.OKCancel, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.OK) return;
            List<string> done = new List<string>(), failed = new List<string>();
            List<string> whats = new List<string>();
            List<Action> jobs = new List<Action>();
            foreach (CheckLine x in fixes)
            {
                string why = null;
                Action job = null;
                if (x.ActionId == SetupCheck.DoFixScript)
                {
                    ScriptCheck c = scriptCheck;
                    WebSignIn g = graphIn;
                    if (c == null || !c.CanFix || !IntuneReady) why = "sign in to Intune and check again";
                    else job = delegate { new ScriptCheckApi(web, g.Token, null).Fix(c); };
                }
                else if (x.ActionId == SetupCheck.DoRenameScript)
                {
                    if (foundScript == null || foundScript.Unsure || !IntuneReady) why = "sign in to Intune and check again";
                    else job = RenameJob(foundScript);
                }
                else if (x.ActionId == SetupCheck.DoPublish && x.Id == SetupCheck.Published) job = PublishJob(out why);
                else why = "use its own button";
                if (job == null) failed.Add(x.Action + " (" + why + ")");
                else { jobs.Add(job); whats.Add(x.Action); }
            }
            if (jobs.Count == 0) { note.Say(SetupCheck.FixAllResult(done, failed), true); return; }
            Work("Fixing " + jobs.Count + (jobs.Count == 1 ? " thing" : " things") + "...", delegate
            {
                for (int i = 0; i < jobs.Count; i++)
                {
                    try { jobs[i](); done.Add(whats[i]); }
                    catch (Exception ex) { failed.Add(whats[i] + " (" + SetupCheck.Plain(LaunchGuard.Hide(ex.Message) ?? "").TrimEnd('.') + ")"); }
                }
            }, delegate
            {
                note.Say(SetupCheck.FixAllResult(done, failed), failed.Count > 0);
                BeginInvoke((MethodInvoker)delegate { RunChecks(); });
            }, null);
        }

        // Publish for Fix all: only where this PC can write and nothing signed with another key is there. Null with why.
        Action PublishJob(out string why)
        {
            why = null;
            UpdateLocation place = UpdatePlacesUi.For(customer);
            if (place == null || place.IsFolder || !place.CanWrite || !place.CanRead) { why = "use Update\u2026 on its line"; return null; }
            if (placeLook == null || placeLook.Found == PlaceFound.OtherKey) { why = "it needs your choice"; return null; }
            byte[] exe;
            try { exe = System.IO.File.ReadAllBytes(Program.Location); }
            catch (Exception) { why = "TrackVice.exe could not be read"; return null; }
            string where = place.Short;
            IUpdateKeyStore k0 = keys;
            string version = running;
            return delegate
            {
                bool created;
                using (System.Security.Cryptography.RSACryptoServiceProvider k = UpdateKeys.LoadOrCreate(k0, out created))
                    AgentPlace.Ensure(new WebContainer(web, place.ReadLink), new WebContainer(web, place.WriteLink), exe, version, k, DateTime.UtcNow, false, where);
            };
        }

        string PublicKeyHere()
        {
            try
            {
                using (System.Security.Cryptography.RSACryptoServiceProvider k = UpdateKeys.Load(keys))
                    return k == null ? null : UpdateKeys.PublicKey(k);
            }
            catch (Exception) { return null; }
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
                case SetupCheck.DoDeleteOld:
                    DeleteOldUploads();
                    break;
                case SetupCheck.DoRenameScript:
                    RenameScript();
                    break;
                case SetupCheck.DoPublish:
                    if (line.Id == SetupCheck.Published) PublishHere();
                    else { After = line.ActionId; Close(); }
                    break;
                case ScriptOverlaps.DoOpenScripts:
                    bool own = line.Id == SetupCheck.Script;
                    if (demo) { note.Say(own ? "Opens the platform scripts in Intune, where you assign the script to a device group instead of users." : "Opens the platform scripts in Intune, where you remove one of the two scripts or change its assignment.", false); break; }
                    Open(SetupWizardRun.ScriptsLink);
                    note.Say(own ? "Assign the script to a device group and remove All users, then choose Check again." : "Remove one of the two TrackVice scripts, or assign it to another group, then choose Check again.", false);
                    break;
                case SetupCheck.DoSignInAgain:
                    // The kept sign-in is to another tenant: it is dropped, and a new one starts for this customer's tenant.
                    if (demo) { note.Say("Signs out of Intune and signs in again, to the tenant of " + customer.Name + ".", false); break; }
                    SignIns.Forget(graphIn);
                    graphIn = null;
                    graphText = "";
                    SignInIntune();
                    break;
                case SetupCheck.DoClock:
                    if (demo) { note.Say("Opens Date and time in Windows Settings, where Set time automatically and Sync now are.", false); break; }
                    try { System.Diagnostics.Process.Start(SetupCheck.ClockSettings); note.Say("Turn on Set time automatically and choose Sync now, then choose Check again.", false); }
                    catch (Exception) { note.Say("Open Settings > Time & language > Date & time, turn on Set time automatically and choose Sync now.", false); }
                    break;
                case SetupCheck.DoTest:
                    SetupWizardState s = new SetupWizardState();
                    s.Destination = SetupDestinations.Azure;
                    s.Customer = customer.Name;
                    s.Target = SetupWizard.TargetAutopilot;
                    note.Say(string.Join(" ", SetupWizard.TestSteps(s).ToArray()), false);
                    break;
                case SetupCheck.DoNewLinks:
                case SetupCheck.DoGetLinks:
                case SetupCheck.DoCustomerCode:
                    if (demo) { note.Say("Opens Customer code for " + customer.Name + ", with Make new links and Update the script in Intune.", false); break; }
                    CustomerCodeDialog.Open(this, theme, customer);
                    RunChecks();
                    break;
                case SetupCheck.DoSecurity:
                    if (demo) { note.Say("Opens Settings > Agents and updates, where Check security is.", false); break; }
                    After = line.ActionId;
                    Close();
                    break;
                case SetupCheck.DoAddAgent:
                    if (demo) { note.Say("Opens Set up a customer for " + customer.Name + ", to add storage and the agent.", false); break; }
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
                case SetupCheck.DoHistoryFix:
                case SetupCheck.DoKeepData:
                    if (demo) { note.Say("Opens Keep data for " + customer.Name + ", which signs in to the customer's Azure to read and set the lifecycle rules.", false); break; }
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
                    if (demo) { note.Say("Opens Settings > Agents and updates, where Make new agent links is.", false); break; }
                    After = line.ActionId;
                    Close();
                    break;
                default:
                    After = line.ActionId;
                    Close();
                    break;
            }
        }

        // Publish on the version line: this TrackVice goes to where this customer's agents read updates, with the links
        // this PC has. Latest.json signed with another key is replaced only after a question. A place this PC cannot
        // write to, or a folder, opens Publish agent update, which says what is missing.
        void PublishHere()
        {
            if (demo) { note.Say("Puts TrackVice " + running + " in " + (placeLook != null && placeLook.Where.Length > 0 ? placeLook.Where : "the update place of " + customer.Name) + ", signed by this PC.", false); return; }
            UpdateLocation place = UpdatePlacesUi.For(customer);
            if (place == null || place.IsFolder || !place.CanWrite || !place.CanRead) { After = SetupCheck.DoPublish; Close(); return; }
            bool replace = false;
            if (placeLook != null && placeLook.Found == PlaceFound.OtherKey)
            {
                // Hosted storage holds the agents of every customer: another key there is never replaced from here.
                if (place.IsYourStorage || !AgentPlace.MayReplace(placeLook)) { note.Say(AgentPlace.LineFor(placeLook), true); return; }
                if (MessageBox.Show(this, AgentPlace.AskReplace(AgentPlace.OtherKeyText(placeLook.Where, placeLook.Version), running, placeLook.Version), AgentPlace.AskTitle, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                replace = !place.IsYourStorage;
            }
            byte[] exe;
            try { exe = System.IO.File.ReadAllBytes(Program.Location); }
            catch (Exception ex) { note.Say("TrackVice.exe could not be read: " + ex.Message, true); return; }
            PlaceLook done = null;
            string where = place.Short;
            Work("Putting TrackVice " + running + " in " + where + "...", delegate
            {
                bool created;
                using (System.Security.Cryptography.RSACryptoServiceProvider k = UpdateKeys.LoadOrCreate(keys, out created))
                    done = AgentPlace.Ensure(new WebContainer(web, place.ReadLink), new WebContainer(web, place.WriteLink), exe, running, k, DateTime.UtcNow, replace, where);
            }, delegate
            {
                note.Say(done.Line, false);
                BeginInvoke((MethodInvoker)delegate { RunChecks(); });
            }, null);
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
        // agent/latest.json signed with the demo's update key: an older version, or the running one when clean.
        readonly string manifest, published;

        public DemoCheckWeb(bool users, IUpdateKeyStore keys, string published)
        {
            this.users = users;
            this.published = published;
            UpdateManifest m = new UpdateManifest();
            m.Version = published;
            m.Sha256 = new string('A', 64);
            m.Size = 1048576;
            m.Blob = UpdateManifest.BlobFor(m.Version);
            m.PublishedUtc = new DateTime(2026, 11, 2, 9, 0, 0, DateTimeKind.Utc);
            using (System.Security.Cryptography.RSACryptoServiceProvider k = UpdateKeys.Load(keys)) m.Sign(k);
            manifest = Encoding.UTF8.GetString(m.ToJson());
        }

        public WebReply Send(WebCall c)
        {
            string u = c.Url;
            if (c.Method == "GET" && u.Contains("/" + Arm.AgentFiles + "/agent/latest.json"))
                return new WebReply(200, manifest);
            if (c.Method == "HEAD" && u.Contains("/" + Arm.AgentFiles + "/agent/TrackVice-"))
            {
                WebReply r = new WebReply(200, "");
                r.Headers["Content-Length"] = "1048576";
                return r;
            }
            // The list Check my setup finds the customer's script in: with the old name in the demo with things to fix.
            if (u.StartsWith(IntuneScripts.ScriptsUrl + "?$select=", StringComparison.Ordinal))
                return new WebReply(200, "{\"value\":[{\"id\":\"" + ScriptId + "\",\"displayName\":\"" + (users ? AddCustomerRun.ScriptName : ScriptNames.Name("Contoso")) + "\",\"description\":\"" + (users ? IntuneScripts.Description : ScriptNames.Description("Contoso", "https://contosotrackvice.blob.core.windows.net/tv-contoso", published, new DateTime(2026, 11, 2))) + "\",\"fileName\":\"Install-TrackViceAgent-Contoso.ps1\"}]}");
            if (c.Method == "GET" && u.StartsWith(IntuneScripts.ScriptsUrl + "/" + ScriptId + "?$select=", StringComparison.Ordinal))
                return new WebReply(200, "{\"id\":\"" + ScriptId + "\",\"displayName\":\"" + (users ? AddCustomerRun.ScriptName : ScriptNames.Name("Contoso")) + "\",\"runAsAccount\":\"system\",\"enforceSignatureCheck\":false,\"runAs32Bit\":false}");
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
        // How the last Check my setup ended (the Customers page shows it on the card).
        CheckLevel lastSetupCheck = CheckLevel.Unknown;

        // Check my setup for a customer, then the window its last action asked for.
        void OpenSetupCheck(Customer c)
        {
            Telemetry.Count("check_setup");
            lastSetupCheck = CheckLevel.Unknown;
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
                lastSetupCheck = d.Level;
            }
            switch (after)
            {
                case SetupCheck.DoWizard: OpenSetupWizard(); break;
                case SetupCheck.DoKeepData: OpenKeepData(c); break;
                case SetupCheck.DoHistoryFix: OpenKeepData(c, true); break;
                case SetupCheck.DoAddAgent: OpenAddAgent(c); break;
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
