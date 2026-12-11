namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.Windows.Forms;

    // The three pages of Remove everything: the plan (read first, a switch per item), the confirmation (type the name,
    // and what is deleted in Azure and Intune), and the run (each step with its result, Retry and the report).
    abstract class OffboardForm : GuideForm
    {
        protected enum Step { Plan, Confirm, Run }

        protected OffboardPlan plan;
        protected Step step = Step.Plan;
        protected bool running;
        readonly Dictionary<string, Toggle> toggles = new Dictionary<string, Toggle>();
        protected readonly TextBox confirm;
        protected readonly FlatButton bRead, bNext, bBack, bRemove, bRetry, bCopyReport, bCopyScript;

        protected OffboardForm(string title, Theme t, IWeb web, bool isDemo) : base(title, t, web, isDemo)
        {
            Size = new Size(Dpi.S(900), Dpi.S(860));
            bRead = Button("Read what is there", delegate { Read(); });
            bRead.Primary = true;
            bNext = Button("Next", delegate { ToConfirm(); });
            bNext.Primary = true;
            bBack = Button("Back", delegate { step = Step.Plan; Rebuild(); });
            bRemove = Button("Remove", delegate { Remove(); });
            bRemove.Primary = true;
            bRetry = Button("Retry what failed", delegate { RunPlan(); });
            bRetry.Primary = true;
            bCopyReport = CopyButton("report", delegate { return plan == null ? "" : plan.Report(YourStorageUi.RunningVersion, DateTime.Now); });
            Kept(bCopyReport);
            bCopyScript = CopyButton("uninstall script", delegate { return OffboardDevices.UninstallScript; });
            Kept(bCopyScript);
            confirm = Field(240, false);
        }

        // The word to type before anything is removed.
        protected abstract string ConfirmWord { get; }

        // The rows above the plan: what it does, and the sign-ins.
        protected abstract void Header(List<Control> l);

        // Reads everything. Runs away from the window; changes nothing.
        protected abstract OffboardPlan ReadPlan();

        // After the run, in the window: what only the window can do, such as saving the customer list.
        protected virtual void AfterRun() { }

        // The rows under the results.
        protected virtual void Footer(List<Control> l) { }

        protected virtual bool ShowDevices
        {
            get { return true; }
        }

        protected override void Build(List<Control> l)
        {
            if (step == Step.Confirm) { BuildConfirm(l); return; }
            if (step == Step.Run) { BuildRun(l); return; }
            Header(l);
            bRead.Text = plan == null ? "Read what is there" : "Read again";
            bRead.AutoWidth();
            bRead.Width += Dpi.S(8);
            l.Add(Row(Glyphs2.Sync, plan == null ? "Read what is there" : "Read at " + plan.ReadUtc.ToLocalTime().ToString("HH:mm"), plan == null ? "Reads everything TrackVice made, live. Reading changes nothing." : "Read again after a sign-in, or when something changed.", bRead));
            if (plan == null) return;
            foreach (OffboardArea a in new OffboardArea[] { OffboardArea.Storage, OffboardArea.Intune, OffboardArea.Sccm, OffboardArea.Hosted, OffboardArea.ThisPc })
            {
                List<OffboardItem> items = plan.Ordered().FindAll(delegate (OffboardItem i) { return i.Area == a; });
                if (items.Count == 0) continue;
                l.Add(new SectionTitle(OffboardPlan.AreaName(a)));
                foreach (OffboardItem i in items) l.Add(ItemRow(i));
            }
            if (plan.Notes.Count > 0) l.Add(Row(Glyphs.Info, "Notes", string.Join("\n", plan.Notes.ToArray()), null));
            l.Add(new SectionTitle("Next"));
            int n = plan.Chosen().Count;
            bNext.Enabled = n > 0 && !busy;
            l.Add(Row(Glyphs.Shield, n == 0 ? "Nothing is ticked" : n + (n == 1 ? " step is ticked" : " steps are ticked"), "Next shows what is deleted in Azure and Intune, and asks you to type " + ConfirmWord + ". Nothing is changed before that.", bNext));
        }

        SettingRow ItemRow(OffboardItem i)
        {
            if (i.Absent) return Row(Glyphs.Info, "Not there: " + i.Title, i.Detail.TrimEnd('.') + ".", null);
            if (i.Manual) return Row(Glyphs2.Tools, "By hand: " + i.Title, i.Detail.TrimEnd('.') + ".", null);
            if (i.Refused != null)
            {
                return Row(Glyphs.Shield, "Kept: " + i.Title, i.Refused.TrimEnd('.') + ".", null);
            }
            Toggle t;
            if (!toggles.TryGetValue(i.Id, out t))
            {
                t = Kept(new Toggle());
                t.On = i.Checked;
                OffboardItem one = i;
                t.Changed += delegate { one.Checked = t.On; if (step == Step.Plan && !busy) RefreshNext(); };
                t.AccessibleName = i.Title;
                toggles[i.Id] = t;
            }
            SettingRow row = Row(i.Deletes ? Glyphs2.Reset : Glyphs2.Sync, i.Title, i.Detail, t);
            return row;
        }

        void RefreshNext()
        {
            // Only the count changes: the rows stay where they are.
            Rebuild();
        }

        void Read()
        {
            if (busy || running) return;
            OffboardPlan got = null;
            BeforeRead();
            Work("Reading what is there...", delegate { got = ReadPlan(); }, delegate
            {
                plan = got;
                toggles.Clear();
                note.Say("Read. Untick what should stay, then Next.", false);
            }, null);
        }

        // In the window, before the read starts: questions that need it, such as trusting an SCCM server.
        protected virtual void BeforeRead() { }

        void ToConfirm()
        {
            if (plan == null || busy) return;
            if (plan.Chosen().Count == 0) { note.Say("Tick at least one step.", true); return; }
            string missing = OffboardConfirm.Missing(plan);
            if (missing != null) { note.Say(missing, true); return; }
            step = Step.Confirm;
            confirm.Text = "";
            Rebuild();
            try { confirm.Focus(); } catch (Exception) { }
        }

        void BuildConfirm(List<Control> l)
        {
            l.Add(new SectionTitle("Confirm"));
            List<string> all = new List<string>();
            foreach (OffboardItem i in plan.Chosen()) all.Add("• " + i.Title);
            l.Add(Row(Glyphs.Info, "These steps run, in this order", string.Join("\n", all.ToArray()), null));
            List<string> del = OffboardConfirm.Summary(plan);
            if (del.Count > 0)
            {
                List<string> d = new List<string>();
                foreach (string s in del) d.Add("• " + s);
                l.Add(new StatusCard(StatusCard.Kinds.Problem, "Deleted in Azure, Intune and Configuration Manager", "This cannot be undone from TrackVice:\n" + string.Join("\n", d.ToArray())));
            }
            else l.Add(new StatusCard(StatusCard.Kinds.Note, "Nothing is deleted in Azure or Intune", "Links stop and settings change, but no account, container, script or group is deleted."));
            int kept = 0;
            foreach (OffboardItem i in plan.Items) if (i.Offered && !i.Checked) kept++;
            if (kept > 0) l.Add(Row(Glyphs.Shield, "Kept", kept + (kept == 1 ? " step is not ticked and stays as it is." : " steps are not ticked and stay as they are."), null));
            l.Add(Row(Glyphs2.Keyboard, "Type " + ConfirmWord + " to confirm", "Exactly as written here. Then Remove.", confirm));
            l.Add(Row(Glyphs.Shield, "Remove", "Each step runs on its own: one that fails does not stop the others, and Retry runs it again.", new ButtonStrip(bBack, bRemove)));
        }

        void Remove()
        {
            if (busy || running || plan == null) return;
            if (!OffboardConfirm.Matches(confirm.Text, ConfirmWord)) { note.Say("Type " + ConfirmWord + " exactly to confirm.", true); return; }
            step = Step.Run;
            RunPlan();
        }

        protected void RunPlan()
        {
            if (busy || plan == null) return;
            running = true;
            OffboardPlan p = plan;
            Work("Removing...", delegate
            {
                OffboardRunner.Run(p, delegate (OffboardItem i) { Ui(delegate { if (!IsDisposed) { note.Say(i.Title + ": " + OffboardPlan.StateWord(i.State).ToLowerInvariant() + ".", i.State == OffboardState.Failed); Rebuild(); } }); });
            }, delegate
            {
                running = false;
                AfterRun();
                note.Say(p.AnyFailed ? "Some steps did not work. Retry runs them again." : "Done.", p.AnyFailed);
                bClose.Primary = !p.AnyFailed;
                bClose.Invalidate();
            }, delegate { running = false; });
        }

        // A result as a sentence: one full stop at the end, none after a closing bracket that ends one.
        static string Sentence(string s)
        {
            string t = (s ?? "").Trim();
            if (t.EndsWith(".)", StringComparison.Ordinal)) return t;
            return t.TrimEnd('.') + ".";
        }

        void BuildRun(List<Control> l)
        {
            l.Add(new SectionTitle(running ? "Removing" : plan.AnyFailed ? "Done, with steps that failed" : "Done"));
            foreach (OffboardItem i in plan.Ordered())
            {
                if (!i.WillRun) continue;
                string glyph = i.State == OffboardState.Done ? Glyphs.Save : i.State == OffboardState.Failed ? Glyphs.Shield : Glyphs2.Clock;
                SettingRow r = Row(glyph, OffboardPlan.AreaName(i.Area) + ": " + i.Title, i.Result.Length > 0 ? Sentence(i.Result) : running ? "Waiting." : "", null);
                r.Value = i.State == OffboardState.Done ? "Done" : i.State == OffboardState.Failed ? "Failed" : i.State == OffboardState.Held ? "Waits" : running ? "…" : "";
                r.Good = i.State == OffboardState.Done;
                l.Add(r);
            }
            if (running) return;
            if (plan.AnyFailed) l.Add(Row(Glyphs2.Sync, "Retry", "Runs the steps that failed, and those that waited for them. Steps that are done are not run again.", bRetry));
            List<string> manual = new List<string>();
            foreach (OffboardItem i in plan.Ordered()) if (i.Manual) manual.Add("• " + i.Title + ". " + i.Detail.TrimEnd('.') + ".");
            if (manual.Count > 0) l.Add(Row(Glyphs2.Tools, "To do by hand", string.Join("\n", manual.ToArray()), null));
            if (ShowDevices) l.Add(Row(Glyphs2.Device, "Devices", OffboardDevices.Text, bCopyScript));
            l.Add(Row(Glyphs.Log, "Report", "Every step with its result, to keep or send. Links and keys are hidden.", bCopyReport));
            Footer(l);
        }
    }

    // Remove a customer: read what TrackVice made for it in storage, Intune and Configuration Manager, and what this PC
    // keeps, remove what is ticked after the name is typed, and forget the customer last.
    class OffboardDialog : OffboardForm
    {
        protected readonly Customer customer;
        protected readonly CustomerBook book;
        protected readonly ISecretStore secrets;
        readonly bool live;
        readonly OwnStorage own;
        readonly string container, account;
        readonly FlatButton bGraph, bArm;
        WebSignIn graphIn, armIn;
        string graphText = "", armText = "";
        // The demo: made-up answers, signed in everywhere.
        protected OffboardContext demoContext;
        bool forgotten;
        Customer before;

        public bool Removed
        {
            get { return forgotten; }
        }

        public OffboardDialog(Theme t, Customer c, CustomerBook book, IWeb web, ISecretStore secrets, bool isDemo) : base("Remove " + c.Name, t, web, isDemo)
        {
            customer = c;
            this.book = book;
            this.secrets = secrets;
            live = book == CustomerUi.Book;
            own = OwnStorage.Load(secrets);
            OffboardContext probe = new OffboardContext();
            probe.Customer = c;
            probe.Secrets = secrets;
            probe.Own = own;
            bool old;
            container = OffboardCustomer.Container(probe, out old);
            account = container == null ? OffboardCustomer.Account(probe) : null;
            bGraph = Button("Sign in", delegate { SignInGraph(); });
            bArm = Button("Sign in", delegate { SignInArm(); });
            Add(body);
            Rebuild();
            Shown += delegate
            {
                if (demo || !live) return;
                // Sign-ins this run already has are used at once.
                if (SignIns.Has(web, customer.GraphClientId, customer.Tenant, IntuneSetup.Scopes)) SignInGraph();
            };
        }

        protected override string ConfirmWord
        {
            get { return customer.Name; }
        }

        bool GraphSigned
        {
            get { return demoContext != null || (graphIn != null && graphIn.SignedIn); }
        }

        bool ArmSigned
        {
            get { return demoContext != null || (armIn != null && armIn.SignedIn); }
        }

        protected override void Header(List<Control> l)
        {
            l.Add(new SectionTitle("Remove " + customer.Name));
            l.Add(Row(Glyphs.Info, "What this does", "TrackVice first reads what it made for " + customer.Name + " and shows it, with a switch per item. Links stop first; data is deleted only where you tick it; an account, resource group or group is offered only when it holds nothing that is not TrackVice's. This PC forgets " + customer.Name + " last.", null));
            bGraph.Text = GraphSigned ? "Sign in again" : pending != null && graphIn != null && !graphIn.SignedIn ? PendingLabel : "Sign in";
            bGraph.AutoWidth();
            bGraph.Width += Dpi.S(8);
            l.Add(Row(Glyphs2.Sync, "Sign in to Intune", graphText.Length > 0 ? graphText : "To " + (customer.Tenant.Length > 0 ? customer.Tenant : "the tenant of the account you use") + ", with DeviceManagementScripts.ReadWrite.All and Group.ReadWrite.All. Without it, Intune is a list of steps by hand.", bGraph));
            if (account != null)
            {
                bArm.Text = ArmSigned ? "Sign in again" : pending != null && armIn != null && !armIn.SignedIn ? PendingLabel : "Sign in";
                bArm.AutoWidth();
                bArm.Width += Dpi.S(8);
                l.Add(Row(Glyphs2.Sync, "Sign in to the customer's Azure", armText.Length > 0 ? armText : "To " + (customer.Tenant.Length > 0 ? customer.Tenant : "the customer's tenant") + ", with Contributor on the storage account " + account + ".", bArm));
            }
            else if (container != null && own != null && !own.KeyKept) l.Add(OwnSignInRow(own, "The account key of " + own.Account + " is not kept on this PC. Sign in to read it for this removal; it is not kept."));
            if (!Customer.Blank(customer.SccmServer)) l.Add(Row(Glyphs2.Device, "Configuration Manager", "Read reaches " + customer.SccmServer + (customer.SccmSite.Length > 0 ? " (site " + customer.SccmSite + ")" : "") + " with your Windows account. When it cannot, the steps are listed to do in the console.", null));
        }

        void SignInGraph()
        {
            if (demoContext != null) return;
            if (busy && pending != null) { ShowCode(pending); return; }
            if (busy) return;
            WebSignIn s = SignIns.Get(web, customer.GraphClientId, customer.Tenant, IntuneSetup.Scopes);
            graphIn = s;
            SignIn(s, delegate (string text) { graphText = text; }, null, null, delegate { graphText = ""; graphIn = null; });
        }

        void SignInArm()
        {
            if (demoContext != null) return;
            if (busy && pending != null) { ShowCode(pending); return; }
            if (busy) return;
            WebSignIn s = SignIns.Get(web, Arm.ClientId, customer.Tenant, Arm.Scope);
            armIn = s;
            SignIn(s, delegate (string text) { armText = text; }, null, null, delegate { armText = ""; armIn = null; });
        }

        bool siteTrusted;

        protected override void BeforeRead()
        {
            if (demoContext != null || !live || Customer.Blank(customer.SccmServer)) return;
            siteTrusted = SccmTrustUi.Confirm(this, customer.SccmServer);
        }

        protected override OffboardPlan ReadPlan()
        {
            if (demoContext != null) return OffboardCustomer.Build(demoContext);
            OffboardContext x = new OffboardContext();
            x.Customer = customer;
            x.Book = book;
            x.Secrets = secrets;
            x.Settings = live ? (ISettingStore)new PrefsSettingStore() : new MemorySettingStore();
            x.Web = web;
            x.Way = live ? CustomerWaysUi.Find(customer.Name) : null;
            x.Own = own;
            if (own != null) x.OwnKeyed = delegate { return OwnWithKey(own); };
            if (graphIn != null && graphIn.SignedIn)
            {
                WebSignIn g = graphIn;
                x.Graph = g.Token;
                WebSignIn u = g.For(OffboardIntune.UsageScopes);
                bool usage = false;
                try { usage = u.SignedIn || u.Quiet(); }
                catch (Exception) { usage = false; }
                if (usage) x.GraphUsage = u.Token;
            }
            if (armIn != null && armIn.SignedIn) x.Azure = new Arm(web, armIn.Token);
            ReadSite(x);
            if (live)
            {
                IUpdateKeyStore keys = YourStorageUi.Keys;
                x.UpdateKey = delegate { return UpdateKeys.Load(keys); };
                Vault(x);
                x.ForgetExtra = delegate (string name)
                {
                    try { CustomerWaysUi.Remove(name); } catch (Exception) { }
                    try { new NameCache(NameCache.DefaultFolder).Delete(name); } catch (Exception) { }
                    try { new ReferenceStore(new FolderReferenceFiles()).Clear(name); } catch (Exception) { }
                    SignIns.ClearGraph();
                };
            }
            before = book.Current == null ? null : book.Current.Copy();
            return OffboardCustomer.Build(x);
        }

        // The site of the customer, when its server was trusted and answers within 45 seconds.
        void ReadSite(OffboardContext x)
        {
            if (Customer.Blank(customer.SccmServer)) return;
            if (!siteTrusted) { x.SiteProblem = "the server was not confirmed"; return; }
            try
            {
                string p = SccmServerName.Problem(customer.SccmServer);
                if (p != null) throw new SetupException(p);
                SccmWmi w = new SccmWmi(customer.SccmServer, customer.SccmSite ?? "");
                Exception err;
                if (!Guard.Run(delegate { w.Connect(); }, TimeSpan.FromSeconds(45), out err)) throw new TimeoutException(customer.SccmServer + " did not answer within 45 seconds.");
                if (err != null) throw err;
                x.Site = new SmsSiteWmi(w);
                x.SiteDelete = new SmsPackageDeleteWmi(w);
                x.Copies = new FolderCopies(FolderCopies.DefaultFolder());
            }
            catch (Exception ex) { x.Site = null; x.SiteProblem = ex.Message; }
        }

        // The Key Vault of Settings > Customers, with the sign-in it kept.
        void Vault(OffboardContext x)
        {
            ISettingStore settings = x.Settings;
            string problem;
            VaultTarget t = VaultAddress.Parse(settings.Get("VaultAddress") ?? "", out problem);
            if (t == null) return;
            x.Vault = t;
            x.VaultHttp = new VaultHttp(web);
            string rt = secrets.Load("VaultToken");
            if (string.IsNullOrEmpty(rt) || settings.Get("VaultLogin") != t.LoginHost) return;
            Customer cur = book.Current;
            VaultSignIn s = new VaultSignIn(web, t, cur != null && GraphClient.IsGuid(cur.GraphClientId) ? cur.GraphClientId : null, null);
            s.Resume(rt, settings.Get("VaultAccount"));
            x.VaultToken = s.Token;
        }

        protected override void AfterRun()
        {
            OffboardItem f = plan.Find("forget");
            if (f == null || f.State != OffboardState.Done || forgotten) return;
            forgotten = true;
            if (live)
            {
                book.Save();
                CustomerUi.Edited(before);
            }
        }

        // ---------- the demo ----------

        protected void UseDemo(OffboardContext x, DemoOffboardWeb w, string select)
        {
            demoContext = x;
            graphText = "Signed in as ada@fabrikam.com.";
            armText = "Signed in as ada@fabrikam.com.";
            Rebuild();
            if (select == null || select == "") return;
            BeginRead();
            if (select == "plan") return;
            OffboardItem a = plan.Find("storage-account");
            if (a != null) a.Checked = true;
            if (select == "confirm" || select == "result")
            {
                step = Step.Confirm;
                confirm.Text = customer.Name;
                Rebuild();
            }
            if (select == "result")
            {
                // One step fails, to show that the others go on and the last one waits for Retry.
                w.Fault = delegate (WebCall c) { return c.Method == "DELETE" && c.Url.Contains("/groups/") ? new WebReply(503, "{\"error\":{\"code\":\"ServiceUnavailable\",\"message\":\"The service is busy. Try again later.\"}}") : null; };
                step = Step.Run;
                RunPlan();
            }
        }

        void BeginRead()
        {
            plan = OffboardCustomer.Build(demoContext);
            Rebuild();
        }
    }
}
