namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.Windows.Forms;

    // Status through Intune for one customer: what it is, the sign-in, where the remediation is assigned, and the run.
    // Nothing is sent to Intune before Add to Intune is pressed.
    sealed class IntuneStatusDialog : GuideForm
    {
        readonly Customer customer;
        readonly CustomerBook book;
        readonly StatusSetupRun run = new StatusSetupRun();
        readonly FlatButton bGraph, bRun, bSearch;
        readonly TextBox tSearch;
        WebSignIn graphIn;
        List<TenantGroup> found;
        string graphText = "", searchText = "", resultText = "";
        SettingRow searchRow;

        public IntuneStatusDialog(Theme t, Customer c, CustomerBook book, IWeb web, bool isDemo) : base("Status through Intune", t, web, isDemo)
        {
            customer = c;
            this.book = book;
            Size = new Size(Dpi.S(800), Dpi.S(660));
            bGraph = Button("Sign in", delegate { SignInIntune(); });
            bRun = Button("Add to Intune", delegate { RunSetup(); });
            bRun.Primary = true;
            tSearch = Field(220, false);
            bSearch = Button("Search", delegate { SearchGroups(); });
            tSearch.KeyDown += delegate (object s, KeyEventArgs e) { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; SearchGroups(); } };
            Add(body);
            Rebuild();
        }

        public static void Open(IWin32Window owner, Theme t, Customer c)
        {
            using (IntuneStatusDialog d = new IntuneStatusDialog(t, c, CustomerUi.Book, YourStorageUi.Web, false))
            {
                d.Shown += delegate { if (SignIns.Has(d.web, d.customer.GraphClientId, d.customer.Tenant, IntuneSetup.Scopes)) d.SignInIntune(); };
                d.ShowDialog(owner);
            }
        }

        // A made-up tenant, for screenshots. select: "done" runs the setup, "group" shows the group search.
        public static IntuneStatusDialog ForDemo(Theme t, string select)
        {
            CustomerBook b = CustomerBook.Demo();
            IntuneStatusDialog d = new IntuneStatusDialog(t, b.Find("Contoso"), b, new DemoStatusWeb(), true);
            if (select == "start") return d;
            d.SignInIntune();
            if (select == "group") d.Choose(ScriptTarget.ChosenGroup);
            if (select == "done") d.RunSetup();
            // The result is at the end: a screenshot shows it.
            if (select == "done" || select == "group") d.Shown += delegate { d.BeginInvoke((MethodInvoker)delegate { foreach (Control c in d.Controls) { Panel p = c as Panel; if (p != null && p.AutoScroll) p.AutoScrollPosition = new Point(0, Dpi.S(select == "done" ? 5000 : 420)); } }); };
            return d;
        }

        bool IntuneReady
        {
            get { return graphIn != null && graphIn.SignedIn; }
        }

        protected override void Build(List<Control> l)
        {
            Destination what = DeviceDestinations.Find(DeviceDestinations.IntuneStatus);
            l.Add(new SectionTitle(customer.Name));
            l.Add(Row(Glyphs.Info, "What it does", what.Summary + " No storage, and nothing secret on the devices: the script only reads the registry and writes one line Intune keeps.", null));
            l.Add(Row(Glyphs2.Apps, "What you get", string.Join(". ", what.Gives.ToArray()) + ".", null));
            l.Add(Row(Glyphs.Info, "What you do not get", string.Join(". ", what.Missing.ToArray()) + ".", null));
            l.Add(Row(Glyphs.Shield, "Licence", "Remediations need " + what.Needs[0].Substring(what.Needs[0].IndexOf(':') + 1).Trim() + " for the users of the devices. Without it Intune refuses the remediation, and TrackVice says so.", null));

            l.Add(new SectionTitle("Intune"));
            bGraph.Text = IntuneReady ? "Sign in again" : pending != null ? PendingLabel : "Sign in";
            l.Add(Row(Glyphs2.Sync, "Sign in to Intune", graphText.Length > 0 ? graphText : "To " + (customer.Tenant.Length > 0 ? customer.Tenant : "the tenant of the account you use") + ", with DeviceManagementScripts.ReadWrite.All and Group.ReadWrite.All. Signing in changes nothing.", bGraph));

            l.Add(new SectionTitle("Assign to"));
            List<ChoiceCard> cards = new List<ChoiceCard>();
            l.Add(Card(cards, ScriptTarget.NewGroup, "The group " + AddCustomerRun.GroupName + " (default)", "Every Autopilot device. The dynamic device group the agent uses too, made when it is not there."));
            l.Add(Card(cards, ScriptTarget.ChosenGroup, "A group I choose", "A security group in the tenant, such as a small group of test devices."));
            if (run.Target == ScriptTarget.ChosenGroup)
            {
                ButtonStrip s = new ButtonStrip(tSearch, bSearch);
                s.Fit();
                bSearch.Enabled = IntuneReady;
                searchRow = Row(Glyphs.Search, "Find the group", SearchDesc(), s);
                l.Add(searchRow);
                if (found != null) l.Add(new GroupTable(found, run.Chosen, Picked));
            }
            l.Add(Card(cards, ScriptTarget.None, "Do not assign: I assign it in Intune myself", "Schedule it Hourly, every 1 hour, detection script only."));

            l.Add(new SectionTitle("Add"));
            bRun.Enabled = IntuneReady && !run.Finished;
            l.Add(Row(Glyphs2.Apps, run.Finished ? "Added" : "Add to Intune", resultText.Length > 0 ? resultText : string.Join("\n", run.Plan().ToArray()), bRun));
        }

        ChoiceCard Card(List<ChoiceCard> cards, ScriptTarget target, string title, string desc)
        {
            ChoiceCard c = new ChoiceCard(title, desc);
            c.Group = cards;
            cards.Add(c);
            c.IsChosen = run.Target == target;
            c.Chosen += delegate { if (run.Target != target) BeginInvoke((MethodInvoker)delegate { Choose(target); }); };
            return c;
        }

        void Choose(ScriptTarget t)
        {
            if (busy || run.Finished) return;
            run.Target = t;
            note.Say("", false);
            if (t == ScriptTarget.ChosenGroup && found == null && IntuneReady) { SearchGroups(); return; }
            Rebuild();
        }

        string SearchDesc()
        {
            if (!IntuneReady) return "Sign in first.";
            string chosen = run.Chosen != null ? "Picked: " + run.Chosen.Name + " (" + run.Chosen.Members.ToLowerInvariant() + ")." : "Pick a group in the list.";
            return (searchText.Length > 0 ? searchText + " " : "") + chosen;
        }

        void SearchGroups()
        {
            if (busy || !IntuneReady) return;
            string q = tSearch.Text.Trim();
            List<TenantGroup> got = null;
            WebSignIn s = graphIn;
            Work("Searching the groups...", delegate { got = GroupSearch.Find(web, s.Token, q); }, delegate
            {
                found = got;
                if (got.Count == 0) searchText = q.Length > 0 ? "No security group has the word " + q + " in its name." : "The tenant has no security groups.";
                else if (got.Count >= GroupSearch.Max) searchText = "The first " + GroupSearch.Max + " groups" + (q.Length > 0 ? " with " + q : "") + ". Enter a word of the name to find others.";
                else searchText = got.Count + (got.Count == 1 ? " group" : " groups") + (q.Length > 0 ? " with " + q + "." : ".");
            }, null);
        }

        void Picked(TenantGroup g)
        {
            if (g == null) return;
            run.Chosen = g;
            note.Say("", false);
            if (searchRow != null) { searchRow.Desc = SearchDesc(); searchRow.Invalidate(); }
            Rebuild();
        }

        void SignInIntune()
        {
            if (busy && pending != null) { ShowCode(pending); return; }
            if (busy) return;
            WebSignIn s = SignIns.Get(web, customer.GraphClientId, customer.Tenant, IntuneSetup.Scopes);
            graphIn = s;
            SignIn(s, delegate (string text) { graphText = text; }, null, null, delegate { graphText = ""; graphIn = null; });
        }

        void RunSetup()
        {
            if (busy || !IntuneReady || run.Finished) return;
            string p = run.Problem();
            if (p != null) { note.Say(p, true); return; }
            IntuneSetup api = new IntuneSetup(web, graphIn.Token);
            StatusSetup status = new StatusSetup(web, graphIn.Token);
            CustomerBook b = book ?? CustomerUi.Book;
            string name = customer.Name;
            Work("Adding the remediation to Intune...", delegate
            {
                // The same check as Add customer: the sign-in must be to this customer's tenant.
                string tid = api.Tenant();
                AddCustomerUi.CheckTenant(this, b, name, tid, web, graphIn.Token, graphIn.Account, "Status through Intune", demo);
                string tp = AddCustomerRun.TenantProblem(b, name, tid);
                if (tp != null) throw new SetupException(tp);
                run.Run(api, status, delegate
                {
                    if (demo) return true;
                    bool yes = false;
                    string q = "The remediation " + StatusScript.Name + " is already in Intune.\n\nReplace its script with the one of this TrackVice? Its assignments are kept.";
                    Invoke((MethodInvoker)delegate { yes = MessageBox.Show(this, q, "Status through Intune", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes; });
                    return yes;
                });
            }, delegate
            {
                // The device list reads the statuses with the permission of Names from Intune > Remediations.
                if (!demo) IntuneStatusUi.Enable(customer.Name, run.ScriptId);
                resultText = string.Join(".\n", run.Done.ToArray()) + ".\n" + StatusSetupRun.Next + " The list asks for DeviceManagementScripts.Read.All at the next sign-in, to read them.";
            }, delegate { if (run.Done.Count > 0) resultText = "Done before the error: " + string.Join(". ", run.Done.ToArray()) + "."; });
        }
    }

    // What the windows do around Status through Intune, in one place: the setup and the list stay in step.
    public static class IntuneStatusUi
    {
        static string Key(string customer)
        {
            return "IntuneStatus.Id." + (customer ?? "").Trim().ToLowerInvariant();
        }

        // After a setup: the list binds to the remediation that was made or checked, and the next Intune sign-in of the
        // list asks for the permission to read it (Names from Intune > Remediations).
        public static void Enable(string customer, string scriptId)
        {
            if (GraphClient.IsGuid(scriptId) && !string.IsNullOrEmpty(customer)) Prefs.Set(Key(customer), scriptId.Trim().ToLowerInvariant());
            LookupChoice c = NamesDialog.Saved();
            c.Remediations = true;
            NamesDialog.Save(c);
        }

        // True when Status through Intune was set up for the customer from this PC.
        public static bool SetUpFor(string customer)
        {
            try { return GraphClient.IsGuid(Prefs.Get(Key(customer), "")); }
            catch (Exception) { return false; }
        }

        // The Autopilot list of a sign-in, bound to the remediation set up for the customer in use, when there is one.
        public static IntuneStatusCatalog For(IGraph g)
        {
            IntuneStatusCatalog c = IntuneStatusCatalog.For(g);
            Customer cur = CustomerUi.Book.Current;
            if (cur != null)
            {
                string id = Prefs.Get(Key(cur.Name), "");
                if (GraphClient.IsGuid(id)) c.BoundId = id;
            }
            return c;
        }
    }
}
